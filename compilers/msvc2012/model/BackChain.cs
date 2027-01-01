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
        // the late steps with the choice of BackLate: the old sequence, and where its replay does not give the list back, another input of LateGlobalOptimize that does
        BackLate.back(m);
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
        // Pull any RestoreCallees bare `[rsp/rbp+off] -> calleeReg` restore scheduled before the exit 0x597
        // marker in the same block back after 0x597 (before tailLabel / MdmEarlyExits inserts a label in front of 0x597)
        // so FrameBack strips it instead of emitting a duplicate restore.
        static bool isPhys(Tu o) => !o.no && o.kind == 1 && !o.phys.no && o.sym == o.phys;
        if (hasTailRet) {
            var exitMk0 = m.list().LastOrDefault(t => t.kind == 0x16 && t.op == 0x597);
            if (exitMk0 is { no: false }) {
                var preRestores = new List<Tu>();
                for (var t = exitMk0.prev; !t.no && t.kind is not (0x1a or 0x17); t = t.prev) {
                    if (!t.instr) continue;
                    if (t.kind is 0xe or 0xf or 0x11 or 0x13) break;
                    if ((t.op == m.vex(0x7e) || t.op == m.vex(0x141) || t.op == 0x13b) &&
                        isPhys(t.dst) && Saved.kept(m, Saved.full(t.dst.phys).id) &&
                        !t.src.no && t.src.kind == 6 && isPhys(t.src.@base) && t.src.@base.phys.id is 5 or 6 &&
                        t.src.index.no && t.src.msym.no) {
                        preRestores.Add(t);
                    }
                }
                foreach (var r in preRestores) { r.cut(); r.after(exitMk0); }
            }
        }
        // If there are duplicated epilogues earlier in the function, turn them into jumps to the exit epilogue
        if (marks.Count > 1) {
            var exitMark = m.list().LastOrDefault(t => t.kind == 0x16 && t.op == 0x597);
            if (exitMark is { no: false }) {
                // Mirror of LgoTrackZero on `return nullptr` (`test rax, rax; je @L3; ...; <epilog>; L3: <epilog>`):
                // if L3 is right before exitMark and every jump to L3 is `test rax, rax; je @L3`, restore `mov rax, 0`
                // after L3 and place tailLabel after `mov rax, 0` so earlier epilogues jump to tailLabel while L3 keeps
                // `mov rax, 0` until LateGlobalOptimize deletes it again and FinalFlowOpts re-duplicates the epilogue.
                if (tailLabel is null && exitMark.prev.kind == 0x1a) {
                    var l3 = exitMark.prev;
                    var jmpsToL3 = m.list().Where(t => t.instr && t.kind == 0x11 && t.label() == l3).ToList();
                    if (jmpsToL3.Count > 0 && jmpsToL3.All(j =>
                            (j.cc & 0x1f) == 1 &&
                            j.prev is { no: false, op: 0x2a4 } tst &&
                            !tst.src.no && tst.src.kind == 1 && !tst.src.phys.no && tst.src.phys.@base.id == 1 &&
                            !tst.src.next.no && tst.src.next.kind == 1 && tst.src.next.phys == tst.src.phys)) {
                        var tst0 = jmpsToL3[0].prev;
                        var z = m.ins(0x13b, tst0.src.type, Phys.leaf(m, tst0.src.phys, tst0.src.type), exitMark, m.num(tst0.src.type, 0));
                        z.line = exitMark.line;
                        tailLabel = m.label(new Bl(m, 0));
                        tailLabel.before(exitMark);
                    }
                }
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
                    // If this duplicated epilogue sits in a lone fallthrough block after `test reg, reg; jne @next`
                    // where `reg` is the return register (al/ax/eax/rax), restore the redundant `mov reg, 0` that
                    // LgoTrackZero deleted so PostCodegenFlowOpts does not invert `jne @next; jmp @tail` before
                    // LateGlobalOptimize deletes `mov reg, 0` again and TailDup re-duplicates the epilogue.
                    var prevT = jmp.prev;
                    while (!prevT.no && prevT.kind is 0x19 or 0x1a) prevT = prevT.prev;
                    if (!prevT.no && prevT.kind == 0x11 && (prevT.cc & 0x1f) == 2 &&
                        prevT.prev is { no: false, op: 0x2a4 } tst &&
                        !tst.src.no && tst.src.kind == 1 && !tst.src.phys.no && tst.src.phys.@base.id == 1 &&
                        !tst.src.next.no && tst.src.next.kind == 1 && tst.src.next.phys == tst.src.phys) {
                        var z = m.ins(0x13b, tst.src.type, Phys.leaf(m, tst.src.phys, tst.src.type), jmp, m.num(tst.src.type, 0));
                        z.line = mk.line;
                    }
                    for (var t = mk; ;) {
                        var nx = t.next;
                        t.remove();
                        if (t == epEnd) break;
                        t = nx;
                    }
                }
            }
        }
        // Undo MdmEarlyExits (Exits.cs): if a [test, jcc -> ret] pair was hoisted in front of the prologue (before 0x595),
        // move [test, jcc] back right after 0x595 and retarget jcc to the label before the exit 0x597 marker.
        var prologMark = m.list().FirstOrDefault(t => t.kind == 0x16 && t.op == 0x595);
        if (prologMark is { no: false }) {
            var entry = m.list().First(t => t.kind == 0x17);
            var firstInstr = entry.next;
            while (!firstInstr.no && !firstInstr.instr && firstInstr != prologMark) firstInstr = firstInstr.next;
            if (!firstInstr.no && firstInstr != prologMark && firstInstr.next is { no: false, kind: 0x11 } jcc &&
                !FgDoEarlyLateFlowOptsOnce.always(jcc) && jcc != prologMark) {
                var goal = jcc.label();
                var exitMk = m.list().LastOrDefault(t => t.kind == 0x16 && t.op == 0x597);
                if (!goal.no && exitMk is { no: false } && goal.next.op is 0x82 or 0x212) {
                    var epLbl = exitMk.prev.kind == 0x1a ? exitMk.prev : m.label(exitMk.prev, new Bl(m, 0));
                    FgDoEarlyLateFlowOptsOnce.move(jcc, epLbl);
                    if (m.u32(goal.p + 0x30) == 0) goal.remove();
                    firstInstr.cut();
                    jcc.cut();
                    jcc.after(prologMark);
                    firstInstr.after(prologMark);
                }
            }
            // Ensure no non-prologue body instruction was scheduled before the 0x595 prologue-end marker
            for (var t = entry.next; !t.no && t != prologMark; t = t.next) {
                if (!t.instr) continue;
                bool isPrologOp = t.op == m.vex(0x7e) || t.op == m.vex(0x141) || t.op is 0x81 or 0x1fd or 0x29e or 0x114 or 0x13b;
                if (!isPrologOp) { prologMark.cut(); prologMark.before(t); break; }
            }
        }
        // Hoist any body instructions scheduled between the exit 0x597 marker and 0x82 (ret) back before 0x597,
        // so FrameBack only strips true epilogue instructions (callee-save restores, stack release, pop, cookie, ret).
        bool cookie = (m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(m.func + 0x68) != 0;
        bool isEpilogInstr(Tu t) {
            if (t.op is 0x82 or 0x80 or 0x1d4) return true;
            if (t.op is 3 or 0x114 or 0x13b && isPhys(t.dst) && t.dst.phys.id == 5) return true;
            if ((t.op == m.vex(0x7e) || t.op == m.vex(0x141) || t.op == 0x13b) &&
                isPhys(t.dst) && !t.src.no && t.src.kind == 6 && isPhys(t.src.@base) && t.src.@base.phys.id is 5 or 6) return true;
            if (cookie && (t.op is 0x18 or 0x2b5 || t.op == 0x13b && isPhys(t.dst) && t.dst.phys.id == 2)) return true;
            return false;
        }
        if (hasTailRet) {
            var exitMk = m.list().LastOrDefault(t => t.kind == 0x16 && t.op == 0x597);
            if (exitMk is { no: false }) {
                var hoisted = new List<Tu>();
                for (var t = exitMk.next; !t.no && t != exit; t = t.next) {
                    if (t.instr && !isEpilogInstr(t)) hoisted.Add(t);
                }
                foreach (var h in hoisted) { h.cut(); h.before(exitMk); }
            }
        }
        // Rebuild basic blocks; ensure the last block starts at the exit epilogue (0x597 or first epilogue instr before 0x82)
        // so FrameBack only strips the epilogue and never walks into body instructions.
        FgBuildFlowGraph.run(m);
        var bls = m.blocks().ToList();
        if (bls.Count >= 2 && bls[^1].first == exit.prev && exit.prev.prev.op == 0x82) {
            var epBlockStart = bls[^1].first;
            var epStart = exit.prev.prev; // 0x82
            for (var t = epStart.prev; !t.no && t != bls[^2].first; t = t.prev) {
                if (t.kind == 0x16 && t.op == 0x597) { epStart = t; break; }
                if (t.kind is 0x19 or 0x1a) break;
                if (t.instr && !isEpilogInstr(t)) break;
                if (t.instr) epStart = t;
            }
            epBlockStart.cut();
            epBlockStart.before(epStart);
            m.w32(bls[^2].p + 0x20, epBlockStart.p);
        } else if (bls.Count >= 1 && exit.prev.op == 0x82) {
            var epStart = exit.prev;
            for (var t = epStart.prev; !t.no && t != bls[^1].first; t = t.prev) {
                if (t.kind == 0x16 && t.op == 0x597) { epStart = t; break; }
                if (t.kind is 0x19 or 0x1a) break;
                if (t.instr && !isEpilogInstr(t)) break;
                if (t.instr) epStart = t;
            }
            if (epStart.prev != bls[^1].first && epStart.prev.instr) {
                var k = m.make(0x19, 0x591, 0); k.before(epStart);
                var n = new Bl(m, m.alloc(0xe0));
                var lastBl = bls[^1];
                m.w32(n.p, 0); m.w32(n.p + 4, lastBl.p); m.w32(lastBl.p, n.p);
                m.w32(m.u32(m.func + 8) + 4, n.p);
                m.w32(n.p + 0x1c, k.p); m.w32(n.p + 0x20, exit.p); m.w32(lastBl.p + 0x20, k.p);
                m.w32(n.p + 0xb8, m.u32(lastBl.p + 0xb8) + 1);
                m.w32(k.p + 0x28, n.p);
                m.way(lastBl, n);
            }
        }
    }

    /// <summary>Undo ToBytes steps 3..8 (back to post-GlobalRegAlloc state).</summary>
    public static void undoFromFrame(Mem m) {
        undoTail(m);
        normalizeEpilogs(m);
        // Record callee-saved registers that were saved in the prologue (not shrink-wrapped) before FrameBack strips them,
        // and pin them in B[1] with a 0x577 mark right after 0x595 so ShrinkWrap does not shrink-wrap them on re-run
        // (LateSsa removes this 0x577 automatically before MdmEarlyExits).
        var prologSaved = new List<Sy>();
        int minHomeSlot = 4;
        var prologMark = m.list().FirstOrDefault(t => t.kind == 0x16 && t.op == 0x595);
        if (prologMark is { no: false }) {
            bool rspMoved = false;
            for (var t = m.list().First(x => x.kind == 0x17).next; !t.no && t != prologMark; t = t.next) {
                if (!t.instr) continue;
                Sy? r = null;
                if (t.op is 0x81 or 0x1fd && !t.src.no && t.src.kind == 1 && !t.src.phys.no && t.src.sym == t.src.phys) {
                    r = t.src.phys;
                    rspMoved = true;
                } else if ((t.op == m.vex(0x7e) || t.op == m.vex(0x141) || t.op == 0x13b) &&
                    !t.src.no && t.src.kind == 1 && !t.src.phys.no && t.src.sym == t.src.phys &&
                    !t.dst.no && t.dst.kind == 6 && !t.dst.@base.no && t.dst.@base.kind == 1 && !t.dst.@base.phys.no && t.dst.@base.phys.id is 5 or 6) {
                    r = t.src.phys;
                    if (!rspMoved && t.dst.@base.phys.id == 5 && t.dst.index.no && t.dst.disp is 8 or 16 or 24 or 32 && Saved.kept(m, Saved.full(r).id)) {
                        int slot = (int)(t.dst.disp / 8) - 1;
                        if (slot < minHomeSlot) minHomeSlot = slot;
                    }
                } else if (t.op is 0x29e or 3 or 0x114 && !t.dst.no && t.dst.kind == 1 && !t.dst.phys.no && t.dst.phys.id == 5) {
                    rspMoved = true;
                }
                if (r is { no: false } && Saved.kept(m, Saved.full(r).id) && !prologSaved.Any(s => s.p == r.p)) prologSaved.Add(r);
            }
        }
        bool noShrinkWrap = m.u32(m.func + 0xac) == 0;
        FrameBack.back(m);
        var skippedParams = new List<Tu>();
        if (noShrinkWrap && minHomeSlot is > 0 and < 4) {
            var ps = MdmInitParamShadowUsage.parameters(m).ToArray();
            for (int i = 0; i < minHomeSlot && i < ps.Length; i++) {
                if (!ps[i].sym.no && ps[i].sym.@base.cls == 5) skippedParams.Add(ps[i]);
            }
        }
        if ((prologSaved.Count > 0 || skippedParams.Count > 0) && prologMark is { no: false }) {
            var pin = m.make(0x14, 0x577, m.glob(0x103fa7b8));
            pin.bd |= 1; pin.line = prologMark.line;
            foreach (var r in prologSaved) pin.appendDst(Phys.leaf(m, r, r.type));
            foreach (var sp in skippedParams) {
                var u = m.make(2, 0x4fc, sp.type);
                u.sym = sp.sym;
                pin.append(u);
            }
            pin.after(prologMark);
        }
    }

    /// <summary>Undo ToBytes steps 2..8 (back to pre-GlobalRegAlloc state).</summary>
    public static void undoFromReg(Mem m) {
        undoFromFrame(m);
        FgBuildFlowGraph.run(m);
        FgLoopRecog.run(m);
        // Ensure the last block in m.blocks() is an empty exit block ([0x19; 0x18]) as expected by FgEarlyTailDup
        var exit = m.list().Last(t => t.kind == 0x18);
        var lastBl = m.blocks().Last();
        var lastT = Airlock.last(lastBl);
        if (!lastT.no && lastT.instr) {
            var k = m.make(0x19, 0x591, 0); k.before(exit);
            var n = new Bl(m, m.alloc(0xe0));
            m.w32(n.p, 0); m.w32(n.p + 4, lastBl.p); m.w32(lastBl.p, n.p);
            m.w32(m.u32(m.func + 8) + 4, n.p);
            m.w32(n.p + 0x1c, k.p); m.w32(n.p + 0x20, exit.p); m.w32(lastBl.p + 0x20, k.p);
            m.w32(n.p + 0xb8, m.u32(lastBl.p + 0xb8) + 1);
            m.w32(k.p + 0x28, n.p);
            m.way(lastBl, n);
        }
        RegistersBack.back(m);
    }

    /// <summary>Undo ToBytes steps 0..8 (all the way back to pre-Codegen IR).</summary>
    public static void undoAll(Mem m) {
        undoFromReg(m);
        // Drop any skipped-home-slot formal-param srcs added to the 0x577 pin in undoFromFrame so they do not
        // prevent regToParam re-binding or keep formal params live through Codegen + Globregs.
        var pm = m.list().FirstOrDefault(t => t.kind == 0x16 && t.op == 0x595);
        if (pm is { no: false } && !pm.next.no && pm.next.kind == 0x14 && pm.next.op == 0x577) {
            foreach (var s in pm.next.srcs().ToList()) if (s.kind == 2) pm.next.drop(s);
            if (pm.next.dst.no && pm.next.src.no) pm.next.remove();
        }
        // Lower any Globregs 0x518/0x519 explicit moves emitted by RegistersBack back to machine moves before PeepsBack/CodegenBack
        var L = new Lowering(m);
        foreach (var t in m.list()) {
            if (!t.instr) continue;
            if (t.op == 0x518 && !t.src.no) t.op = L.move(t.src);
            else if (t.op == 0x519 && !t.dst.no) t.op = L.move(t.dst);
        }
        PeepsBack.back(m);
        CodegenBack.back(m);
        // After CodegenBack, re-bind any undefined cls==3/4 temp holding a formal parameter register (rcx/rdx/r8/r9 or xmm0..3)
        // back to its cls==5 formal parameter symbol p_i on IR/LEA instructions (which Lower will re-lower),
        // so LoProcessFormalParams + Globregs promote p_i cleanly instead of leaving p_i unused in memory.
        {
            var defined = new HashSet<long>();
            var usedSyms = new HashSet<long>();
            foreach (var x in m.list()) if (x.instr) {
                foreach (var d in x.dsts()) if (d.kind is 1 or 2) defined.Add(d.sym.@base.p);
                foreach (var o in x.srcs()) if (o.kind is 1 or 2) usedSyms.Add(o.sym.@base.p);
            }
            var ent = m.list().First(t => t.kind == 0x17);
            int[] wholeRegs = [2, 3, 9, 0xa], realRegs = [0x140, 0x141, 0x142, 0x143];
            var regToParam = new Dictionary<long, Sy>();
            int pi = 0;
            for (var p = m.tu(m.u32(ent.p + 0x2c)); !p.no && pi < 4; p = p.next, pi++) {
                if (p.sym.no || p.sym.@base.cls != 5 || usedSyms.Contains(p.sym.@base.p) || defined.Contains(p.sym.@base.p)) continue;
                var R = L.low(p.cls == 5 ? realRegs[pi] : wholeRegs[pi], p.size);
                regToParam[R.@base.id] = p.sym;
            }
            if (regToParam.Count > 0) {
                var replaced = new HashSet<long>();
                foreach (var x in m.list()) if (x.instr && (x.op >= 0x4f5 || x.op == 0x114)) {
                    bool hasTopMem = !x.dst.no && x.dst.kind is 2 or 6 || x.srcs().Any(s => (s.fl & 0x80) == 0 && s.kind is 2 or 6);
                    foreach (var o in x.srcs().ToList()) {
                        bool attached = (o.fl & 0x80) != 0;
                        if (!attached && hasTopMem) continue;
                        if (o.kind == 1 && o.sym.cls is 3 or 4 && o.sym == o.sym.@base && !defined.Contains(o.sym.p) && !o.phys.no &&
                            regToParam.TryGetValue(o.phys.@base.id, out var ps) && o.size == ps.size && o.cls == (ps.type >> 12 & 0x1f)) {
                            if (o.sym.cls == 3) replaced.Add(o.sym.p);
                            o.kind = 2;
                            o.op = 0x4fc;
                            o.sym = ps;
                            o.phys = m.sy(0);
                            if (!attached) hasTopMem = true;
                        }
                    }
                }
                var stillUsed = new HashSet<long>();
                foreach (var x in m.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) if (o.kind is 1 or 2) stillUsed.Add(o.sym.@base.p);
                foreach (var sp in replaced) if (!stillUsed.Contains(sp)) m.free(m.sy(sp));
            }
        }
        // Undo MdmAdjustRegParams (Frame.cs:81) calling m.exposed(v) on register parameters:
        // if no operand in the function takes &p (kind 3) or an LEA referencing p (kind 5), clear b9 & 2 so Globregs does not treat p as address-taken.
        var addrTaken = new HashSet<long>();
        foreach (var x in m.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) {
            if (o.kind == 3 && !o.sym.no) addrTaken.Add(o.sym.@base.p);
            else if (o.kind == 5 && !o.msym.no) addrTaken.Add(o.msym.@base.p);
        }
        var entry = m.list().First(t => t.kind == 0x17);
        for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) {
            if (p.sym.no || p.sym.@base.cls != 5) continue;
            var b = p.sym.@base;
            if (!addrTaken.Contains(b.p)) {
                for (var s = b; !s.no; s = s.part) s.b9 &= ~2L;
            }
        }
        // If the function returns a value in a register (TLS+0x116b4 != 0) but NColor coalesced away all
        // explicit `MOV physRetReg <- val` instructions, emit `RETURN (0x528) <- physRetReg` before exit
        // so Lower.result restores TLS+0x116b4 and LateSsa/Globregs keep the return value live at exit.
        long retIdx = m.T(0x116b4);
        if (retIdx != 0 && !m.list().Any(t => t.instr && t.op == 0x528)) {
            long fe = m.u32(m.func), rk = m.u8(fe + 0x3b) & 0x1f, rn = m.u16(fe + 0x44) & 0xfff;
            if (rn > 0 && rk != 8 && !(rk is 6 or 7 && rn is not (1 or 2 or 4 or 8))) {
                long retType = (rk << 12) | rn;
                var exit = m.list().LastOrDefault(t => t.kind == 0x18);
                if (exit is { no: false }) {
                    var ret = m.make(0xf, 0x528, retType);
                    ret.bd |= 1;
                    ret.line = exit.line;
                    ret.append(Phys.leaf(m, Saved.register(m, retIdx), retType));
                    ret.before(exit);
                }
            }
        }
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

/// <summary>Full regalloc + frame + tail + encode backward chain (ToBytes steps 2..8 -> bytes).</summary>
public static class RegToBytesBack {
    public const long at = 0x1016a620;
    public const string until = BytesFromRegisters.until;
    public const bool only = true, chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b);
    public static void run(Mem m) {
        ToBytes.from(m, 2, 9);
        BackChain.undoFromReg(m);
        ToBytes.from(m, 2);
    }
}

/// <summary>Full post-lower + regalloc + frame + tail + encode backward chain (ToBytes steps 1..8 -> bytes).</summary>
public static class PostLowerToBytesBack {
    public const long at = BytesFromMachineCode.at;
    public const string until = BytesFromMachineCode.until;
    public const bool only = true, chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b);
    public static void run(Mem m) {
        ToBytes.from(m, 1, 9);
        BackChain.undoFromReg(m);
        var L = new Lowering(m);
        foreach (var t in m.list()) {
            if (!t.instr) continue;
            if (t.op == 0x518 && !t.src.no) t.op = L.move(t.src);
            else if (t.op == 0x519 && !t.dst.no) t.op = L.move(t.dst);
        }
        PeepsBack.back(m);
        ToBytes.from(m, 1);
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
