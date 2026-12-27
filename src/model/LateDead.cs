using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>The end of the late optimizer: instructions whose results nobody reads (LgoInitValueTable 1007c220, LgoClearCodeVisited 1007c500, LgoDeadCode 1007bb90, LgoDelete 1007c520)</summary>
public static class LgoDeadCode {
    // LateGlobalOptimize 1007bac0 marks in LgoDeadCode, then removes in LgoDelete.
    // This model does both, so compare only after the second routine returns.
    public const string until = "LgoDelete:leave";
    public const bool chain = true;
    static readonly HashSet<long> SPECIAL = [0x18, 0x1f, 0x59, 0x82, 0xe7, 0xe8, 0xe9, 0xea, 0xf8, 0xf9, 0xfa, 0xfc, 0xfd, 0x10e, 0x116, 0x135, 0x16a, 0x170, 0x171, 0x1a8, 0x1d7, 0x1d8, 0x1d9, 0x1da, 0x1db, 0x1dc, 0x204, 0x205, 0x206, 0x207, 0x20a, 0x20d, 0x212,
        0x22f, 0x230, 0x286, 0x29a, 0x29b, 0x2ae, 0x2af, 0x2b0, 0x2b1, 0x2c4, 0x2c5, 0x2c6, 0x2c7, 0x2c8, 0x2c9, 0x2ca, 0x2cb, 0x2cc, 0x318, 0x3db, 0x4e8, 0x4f0, 0x4f2, 0x4f3, 0x51b];
    static long number(Tu o) => o.m.u32(o.p + 0x14) >> 2; static long what(Tu o) => o.m.u32(o.p + 0x14) & 3;
    /// <summary>a machine register or a whole variable of the function that lives nowhere else</summary>
    static bool own(Tu o) => o.kind == 1 || o.kind == 2 && o.sym.@base.part.no && o.sym.cls is >= 3 and <= 6 && !((o.sym.b9 & 2) != 0 && (o.sym.ba & 0x80) != 0);
    /// <summary>LmdIsSpecialInstr 1007bed0</summary>
    static bool special(Tu x) {
        var m = x.m; if (SPECIAL.Contains(x.op)) return true;
        foreach (var o in x.srcs().Concat(x.dsts())) {
            if (o.kind == 1) { long r = o.phys.@base.id; if (r != 0x161 && (m.u32(m.at(0x10001a40 + 4 * r)) & 2) != 0 || m.T(0x1073c) == 1 && r is 0xb or 0xc or 0xd) return true; continue; }
            if (o.kind is 2 or 6 && (o.fl & 0x100) != 0) return true; if (o.kind == 2 && (m.u8(m.func + 0xe8) & 0x40) != 0 && new Lowering(m).user(m.T(0x115b4)) is { no: false } back && o.sym.@base == back) return true;
        }
        return false;
    }
    /// <summary>VtInit + LgoInitValueTable: number of readers and the writer per definition; LgoClearCodeVisited: no instruction is marked</summary>
    static (Dictionary<long, int> readers, Dictionary<long, Tu> writer) table(Mem m) {
        var R = new Dictionary<long, int>(); var W = new Dictionary<long, Tu>();
        foreach (var x in m.list()) {
            if (x.kind == 0x17) { for (var p = m.tu(m.u32(x.p + 0x2c)); !p.no; p = p.next) if (Ssa.operand(p) && own(p)) W[number(p)] = x; }
            else if (Ssa.takes(x)) {
                foreach (var o in x.srcs()) if (Ssa.operand(o) && what(o) == 0 && Ssa.link(o) is { no: false } d) { m.w32(o.p + 0x14, number(d) << 2); R[number(d)] = R.GetValueOrDefault(number(d)) + 1; }
                foreach (var d in x.dsts()) if (Ssa.operand(d) && own(d)) W[number(d)] = x;
            }
        }
        foreach (var x in m.list()) m.w8(x.p + 0x24, 0); return (R, W);
    }
    public static void run(Mem m) {
        var (R, W) = table(m); var work = new Stack<Tu>(); var kept = new[] { m.u32(m.func + 0x78), m.u32(m.func + 0x7c), m.u32(m.func + 0x80), m.u32(m.func + 0x84) };
        // LgoCanDeleteTup 1007c0f0
        bool deletable(Tu x) => x.dsts().All(d => d.kind is 1 or 2 && own(d) && Ssa.operand(d) && number(d) != 0 && (d.fl & 0x2100) == 0 && !(d.kind == 1 && kept.Contains(d.phys.p)) && R.GetValueOrDefault(number(d)) == 0);
        foreach (var x in m.list()) {
            if (x.kind == 0x15 && x.op == 0x555) break; if (!Ssa.takes(x) || x.kind is 0xe or 0xf or 0x11 || special(x) || x.effect(false)) continue;
            if (deletable(x)) work.Push(x);
        }
        while (work.Count > 0) {        // LgoMarkTreeVisited 101a7e70
            var x = work.Pop(); if (m.u8(x.p + 0x24) != 0) continue; m.w8(x.p + 0x24, 1); m.hit("late: an instruction nobody needs");
            foreach (var o in x.srcs()) {
                if (!Ssa.operand(o) || what(o) != 0 || Ssa.link(o) is not { no: false } d) continue; if (number(o) != 0) R[number(o)] = R.GetValueOrDefault(number(o)) - 1;
                if (o.kind is 5 or 6 || R.GetValueOrDefault(number(o)) != 0 || what(d) != 2 || !Ssa.operand(d) || !own(d)) continue;
                if (W[number(o)] is var w && deletable(w)) { m.hit("late: needed only by a deleted one"); work.Push(w); }
            }
        }
        // LgoDelete
        foreach (var x in m.list().Skip(1).ToList()) if (x != m.last && m.u8(x.p + 0x24) != 0) x.remove();
    }
}
/// <summary>SsaPeeps 1007ce80</summary>
public static class SsaPeeps {
    public static void run(Mem m) {
        m.w32(m.tls + 0x11cc4, 1); foreach (var b in m.blocks()) for (var x = b.first.next; !x.no && x != b.end; x = x.next) if (x.instr) m.w32(x.p + 0x2c, b.p);       // SsaSetContainingBlocks 100867a0
        SsaPeepIterations.run(m); PpSsaCombineStores.run(m); CleanSsa.run(m); PpSsaDeadStores.run(m);
    }
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (string s in Flow.compare(a, b)) yield return s; foreach (string s in Uses.check(a, b)) yield return s; }
}
/// <summary>LateGlobalOptimize 1007bac0</summary>
public static class LateGlobalOptimize {
    public static void run(Mem m) {
        m.w32(m.tls + 0xed08, 0); LgoTrackZero.run(m); LmdBegin.run(m); m.w32(m.tls + 0xed24, 1); m.w32(m.tls + 0xdcbc, 0);
        (m.arg[1], m.arg[2], m.arg[3], m.arg[4], m.arg[6]) = (0, 1, 1, 0, 0); SsaOptimize.run(m); SsaPrunePhis.run(m); LgoOptimizeBackward.run(m); SsaPeeps.run(m); LgoDeadCode.run(m); SsaOptimizeEnd.run(m); LmdEnd.run(m);
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        // 1 and 0x100000 are marks of a walk; FgFreeExistingGraph throws the graph away right behind this pass
        foreach (var b1 in a.blocks().Concat(b.blocks())) b1.fl &= ~0x100001L; return Flow.compare(a, b);
    }
}
