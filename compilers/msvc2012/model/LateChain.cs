using System;
using System.Collections.Generic;
using System.Linq;
using E = model.FgDoEarlyLateFlowOptsOnce;

namespace model;

/// <summary>FgDoLateFlowOpts 100b3550: rounds until one changes nothing, at most 17; then jumps that came from a way out behind a call that does not come back become ordinary ones</summary>
public static class FgDoLateFlowOpts {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) => go(m, (int)m.arg[1]);
    public static void go(Mem m, int how) {
        m.w32(m.tls + 0xdc60, 0); m.w32(m.tls + 0xdc64, 0); m.w32(m.tls + 0xdc68, 0); if (how != 0) Schedule.initialize(m); int n = 0; while (Late.once(m, how) && ++n < 0x11) { }
        if (m.T(0xdc60) == 0) return; var end = m.blocks().Last().end;
        for (Tu x = m.blocks().First().first.next, nx; x != end; x = nx) {
            nx = x.next; if (!E.always(x) || !E.marked(x) || x.op != 0x547) continue; m.hit("late flow: a marked jump becomes an ordinary one"); x.op = 0x103; x.bd &= ~8L;
            var p = x.prev; while (!p.no && !p.instr && p.kind != 0x1a) p = p.prev; if (p.kind == 0x11 && !E.always(p) && !E.marked(p)) E.around(p);
        }
    }
}
/// <summary>dop2_CodegenUpdate 10092120: behind dop2_GlobalRegAlloc (only without optimization the registers are given here): places on the stack, the frame, prologue and epilogue</summary>
public static class dop2_CodegenUpdate {
    public static IEnumerable<string> check(Mem a, Mem b) => MdmInsertEntryExit.check(a, b);
    /// <summary>StkSetStackAlignment 10092af0: a variable that asks for it by itself (+0xb bit 4), or an unnamed vector of 32 bytes (bit 2), raises the alignment of the frame above 16</summary>
    internal static void align(Mem m) {
        long F = m.func, had = Math.Max(m.u32(F + 0x4c), 0x10), want = 0x10; m.w32(F + 0x4c, had); long[] whole = [m.glob(0x103f3398), m.glob(0x103f339c), m.glob(0x103f33a0)];
        foreach (var v in m.symbols()) if (v.cls is >= 3 and <= 6 && v.@base == v && ((v.bb & 0x10) != 0 || m.u32(v.p + 4) == 0 && (whole.Contains(v.type) || (v.type >> 12 & 0x1f) is >= 0xc and <= 0xe && (v.type & 0xfff) <= 0x10) && (v.bb & 4) != 0)) want = Math.Max(want, 1L << (int)(v.align - 1));
        if (had < want) { m.hit("the frame is aligned to more than 16 bytes"); m.w8(F + 0x5c, m.u8(F + 0x5c) | 1); m.w32(F + 0x4c, want); }
        if ((m.u8(F + 0x5c) & 1) == 0 || (m.u32(m.u32(F) + 0x20) & 0x400) != 0) { m.w8(F + 0x5c, m.u8(F + 0x5c) & ~1L); m.w32(F + 0x4c, 0x10); }
    }
    public static void run(Mem m) {
        long F = m.func; void line() => m.w32(m.tls + 0xdcbc, 0); line(); if (m.T(0xf6d8) != 0 || m.glob(0x103e785c) == 0) throw new NotImplementedException("the simple register allocator");
        if (!Chain2.optimizing(m)) NColor.run(m); line(); align(m); MdmInsertEntryExit.bases(m); line(); if ((m.u32(F + 0xe4) & 0xa00000) != 0 && (m.u32(F + 0xe4) & 0x80000) == 0) RgnMdInitializeUWHelper.run(m);
        if (Chain2.optimizing(m)) MdmInitParamShadowUsage.run(m); line(); StkStackAlloc.go(m); line(); MdmCalculateFrameInfo.run(m); line(); MdmInsertEntryExit.run(m); line();
    }
}
/// <summary>dop2_PostCodegenFlowOpts 10091c10: behind the register allocator</summary>
public static class dop2_PostCodegenFlowOpts {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) {
        m.w32(m.tls + 0xdca8, 0); m.w32(m.tls + 0xdcbc, 0); if (Chain2.optimizing(m)) { FgSimpleBranchPredict.run(m); FlowGraph.one(m); }
        if ((m.u8(m.func + 0xe6) & 1) == 0) FgDoLateFlowOpts.go(m, 0); m.w32(m.tls + 0xdcbc, 0);
    }
}
/// <summary>dop2_CodegenFinish 10091c90: final lowering, the late optimizer, early exits</summary>
public static class dop2_CodegenFinish {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) {
        if (m.T(0x1073c) != 0) throw new NotImplementedException("dop2_CodegenFinish with a profile"); m.w32(m.tls + 0xdcbc, 0); LoFinalLower.run(m); m.w32(m.tls + 0xdcbc, 0);
        if (Chain2.optimizing(m)) {
            FlowGraph.build(m); FlowGraph.reach(m); LateGlobalOptimize.run(m); FlowGraph.one(m); m.w32(m.tls + 0xdcbc, 0);
            if ((m.u32(m.T(0x850) + 0x394) & 0x4000000) == 0) MdmEarlyExits.run(m); m.w32(m.tls + 0xdcbc, 0); MdmAvoidRetypeFaults.run(m); m.w32(m.tls + 0xdcbc, 0);
        }
        m.w32(m.tls + 0xdd28, 0);
    }
}
/// <summary>dop2_FinalFlowOpts 100486d0: behind the stack frame</summary>
public static class dop2_FinalFlowOpts {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) {
        if (m.T(0x1073c) != 0) throw new NotImplementedException("dop2_FinalFlowOpts with a profile"); m.w32(m.tls + 0xdcbc, 0); FgDoLateFlowOpts.go(m, 2); m.w32(m.tls + 0xdcbc, 0); bool plain = (m.u32(m.func + 0xe4) & 0x4a00000) == 0;
        if (plain) FgCodeMotion.run(m); MdmOptimizeProlog.run(m); m.w32(m.tls + 0xdcbc, 0); if (plain) FgCoalesceLabels.run(m); m.w32(m.tls + 0xdcbc, 0); FgRemoveAllDeadCodeAfterBranchOrReturn.run(m); m.w32(m.tls + 0xdcbc, 0);
    }
}
/// <summary>dop2_PreEncode 10092050: clean-up, scheduler, the last pass over the instructions</summary>
public static class dop2_PreEncode {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) {
        if (Chain2.optimizing(m)) {
            m.w32(m.tls + 0xdcbc, 0); MscClean.run(m); m.w32(m.tls + 0xdcbc, 0);
            if ((m.u32(m.func + 0xe4) & 0x4a00000) == 0 && (m.u32(m.T(0x850) + 0x394) & 0x4000000) == 0) { Schedule.run(m); m.w32(m.tls + 0xdcbc, 0); }
        }
        m.w32(m.tls + 0xdcbc, 0); LoFinalRunAtEnd.run(m); m.w32(m.tls + 0xdcbc, 0);
    }
}
static class Chain2 { internal static bool optimizing(Mem m) => m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0; }
