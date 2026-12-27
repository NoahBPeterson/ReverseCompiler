using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>End-to-end chained backward passes across EmitFunction (ToBytes steps 0..8):
///   Codegen (0) -> PostLower (1) -> GlobalRegAlloc (2) -> CodegenUpdate/Frame (3)
///   -> PostCodegenFlowOpts (4) -> CodegenFinish (5) -> FinalFlowOpts (6) -> PreEncode (7) -> EncodeAndRelated (8) -> Bytes.
/// Each chain runs forward, runs every backward step in reverse order, then re-runs forward and verifies byte-for-byte.</summary>
public static class BackChain {
    /// <summary>Undo ToBytes steps 4..8 (EncodeAndRelated + PreEncode + FinalFlowOpts + CodegenFinish + PostCodegenFlowOpts).</summary>
    public static void undoTail(Mem m) {
        EncodeBack.back(m);
        LoFinalRunAtEndBack.back(m);
        ScheduleBack.back(m);
        MscCleanBack.back(m);
        MdmOptimizePrologBack.back(m);
        LateGlobalOptimizeBack.back(m);
    }

    /// <summary>Normalize epilogues after undoTail so FrameBack sees the single exit.prev == 0x82 epilogue expected after dop2_CodegenUpdate.</summary>
    static void normalizeEpilogs(Mem m) {
        var exit = m.list().Last(t => t.kind == 0x18);
        // Find all 0x597 epilogue markers
        var marks = m.list().Where(t => t.kind == 0x16 && t.op == 0x597).ToList();
        var lastInstr = exit.prev;
        while (!lastInstr.no && !lastInstr.instr) lastInstr = lastInstr.prev;
        bool hasTailRet = !lastInstr.no && lastInstr.op is 0x82 or 0x212;
        Tu? tailLabel = null;
        if (!hasTailRet && marks.Count > 0) {
            // Move the last 0x597..ret epilogue to right before exit, leaving a jmp to it
            var lastMark = marks[^1];
            var epEnd = lastMark.next;
            while (!epEnd.no && epEnd != exit && epEnd.kind != 0xf && epEnd.kind != 0x1a && epEnd.kind != 0x19) epEnd = epEnd.next;
            if (!epEnd.no && epEnd.kind == 0xf) {
                var lbl = m.label(new Bl(m, 0));
                lbl.before(exit);
                tailLabel = lbl;
                var jmp = m.make(0x11, 0x103, 0); jmp.bd |= 1; jmp.line = lastMark.line;
                var lr = m.make(4, 0x506, 0); m.w32(lr.p + 0x24, m.u32(lbl.p + 0x2c));
                jmp.append(lr);
                jmp.before(lastMark);
                Flow.hook(jmp, lbl);
                for (var t = lastMark; ;) {
                    var nx = t.next;
                    t.cut();
                    t.before(exit);
                    if (t == epEnd) break;
                    t = nx;
                }
                marks.RemoveAt(marks.Count - 1);
                lastInstr = epEnd;
                hasTailRet = true;
            }
        }
        if (hasTailRet) {
            lastInstr.op = 0x82;
            // Remove any stray non-instruction markers between lastInstr and exit (e.g. 0x54e/0x19)
            for (var t = lastInstr.next; !t.no && t != exit;) {
                var nx = t.next;
                if (t.kind is 0x16 or 0x19) t.remove();
                t = nx;
            }
        }
        // If there are duplicated epilogues earlier in the function, turn them into jumps to the exit epilogue
        if (marks.Count > 0) {
            var exitMark = m.list().LastOrDefault(t => t.kind == 0x16 && t.op == 0x597);
            if (exitMark is { no: false }) {
                if (tailLabel is null) {
                    if (exitMark.prev.kind == 0x1a) tailLabel = exitMark.prev;
                    else { tailLabel = m.label(new Bl(m, 0)); tailLabel.before(exitMark); }
                }
                foreach (var mk in marks) {
                    if (mk == exitMark) continue;
                    var epEnd = mk.next;
                    while (!epEnd.no && epEnd != exit && epEnd.kind != 0xf && epEnd.kind != 0x1a && epEnd.kind != 0x19) epEnd = epEnd.next;
                    if (epEnd.no || epEnd.kind != 0xf) continue;
                    var jmp = m.make(0x11, 0x103, 0); jmp.bd |= 1; jmp.line = mk.line;
                    var lr = m.make(4, 0x506, 0); m.w32(lr.p + 0x24, m.u32(tailLabel.p + 0x2c));
                    jmp.append(lr);
                    jmp.before(mk);
                    Flow.hook(jmp, tailLabel);
                    for (var t = mk; ;) {
                        var nx = t.next;
                        t.remove();
                        if (t == epEnd) break;
                        t = nx;
                    }
                }
            }
        }
        // Rebuild basic blocks; if FgBuildFlowGraph created an empty block between 0x82 and exit (0x18), merge it back
        FgBuildFlowGraph.run(m);
        var bls = m.blocks().ToList();
        if (bls.Count >= 2 && bls[^1].first == exit.prev && exit.prev.prev.op == 0x82) {
            m.w32(bls[^2].p, 0);
            m.w32(bls[^2].p + 0x20, exit.p);
            exit.prev.remove();
        }
    }

    /// <summary>Undo ToBytes steps 3..8 (back to post-GlobalRegAlloc state).</summary>
    public static void undoFromFrame(Mem m) {
        undoTail(m);
        normalizeEpilogs(m);
        FrameBack.back(m);
    }

    /// <summary>Undo ToBytes steps 0..8 (all the way back to pre-Codegen IR).</summary>
    public static void undoAll(Mem m) {
        undoFromFrame(m);
        var exit = m.list().Last(t => t.kind == 0x18);
        if (exit.prev.kind != 0x1a) {
            var exitLbl = m.label(new Bl(m, 0));
            exitLbl.before(exit);
        }
        FgBuildFlowGraph.run(m);
        FgLoopRecog.run(m);
        RegistersBack.back(m);
        PeepsBack.back(m);
        CodegenBack.back(m);
    }
}

/// <summary>Full tail + frame backward chain (ToBytes steps 3..8 -> bytes).</summary>
public static class FrameToBytesBack {
    public const long at = BytesFromRegisters.at;
    public const string until = BytesFromRegisters.until;
    public const bool only = true, chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b);
    public static void run(Mem m) {
        ToBytes.from(m, 3, 9);
        BackChain.undoFromFrame(m);
        ToBytes.from(m, 3);
    }
}

/// <summary>Full 9-pass backend backward chain (ToBytes steps 0..8 -> bytes):
/// runs Codegen..EncodeAndRelated forward, reverses all 9 passes back to pre-Codegen IR, re-runs forward to bytes, and compares byte-for-byte.</summary>
public static class CodegenToBytesBack {
    public const long at = BytesFromLowering.at;
    public const string until = BytesFromLowering.until;
    public const bool only = true, chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b);
    public static void run(Mem m) {
        ToBytes.from(m, 0, 9);
        BackChain.undoAll(m);
        ToBytes.from(m, 0);
    }
}
