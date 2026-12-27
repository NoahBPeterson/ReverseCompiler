using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>GoptOptimizeExpressionRange 10162290: the expression optimizer over the instructions a .. b, then copies into temporaries are passed on or taken back</summary>
public static class GoptOptimizeExpressionRange {
    public static void run(Mem m) => at(m, m.tu(m.arg[0]), m.tu(m.arg[1]));
    public static void at(Mem m, Tu a, Tu b) {
        var stop = b.next; for (var x = a; x != stop;) { var n = x.next; m.line = x.line; if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(m.func + 0x48)); if (x.instr && m.u8(x.p + 0x25) != 2) new SingleUse(m).optimize(x); x = n; }
        for (var x = a; x != b.next;) { var n = x.next; if (x.op == 0x510 && Ssa.once(x.dst) && !GoptLocalCopyPropagation.forward(m, x)) GoptLocalCopyPropagation.reverse(m, x); x = n; }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
}

/// <summary>LoptSaveInitInfo 1015dd10: the start values of the counters are kept in a list of the loop (+0x3c; cells: +0 next, +4 a copy of the instruction)</summary>
public static class LoptSaveInitInfo {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) { var m = l.m; foreach (var x in l.pad.list()) if (x.op == 0x510 && Counters.counter(x.dst)) { long c = m.alloc(8); m.w32(c, m.u32(l.p + 0x3c)); m.w32(c + 4, new Expr(m).clone(x).p); m.w32(l.p + 0x3c, c); } }
    static string row(Mem m, long l) { var L = new List<string>(); foreach (var x in LoptCalcDefUse.cells(m, m.u32(l + 0x3c)).Take(200)) L.Add($"{x.dst.sym.id}={(x.src.kind == 7 ? "#" + x.src.val : x.src.kind is 1 or 2 ? x.src.sym.id.ToString() : "k" + x.src.kind)}"); return string.Join(" ", L); }
    public static IEnumerable<string> check(Mem a, Mem b) { if (row(a, a.arg[0]) != row(b, a.arg[0])) yield return $"start values: model {row(a, a.arg[0])}, real {row(b, a.arg[0])}"; }
}

/// <summary>LoptEliminateInductionVariables 1015edb0: a sweep over the loop, the steps are marked again, then dead stores until no counter that only steps itself is left</summary>
public static class LoptEliminateInductionVariables {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; if (!m.members(m.T(0xdd8c)).Any()) return; m.w8(m.tls + 0xde58, 0); m.w8(m.tls + 0xde60, 1);
        foreach (var b in GoptUpdateDataFlow.body(l)) {
            new Sweep(m).block(b);
            for (var x = b.first.next; x != b.end;) { var n = x.next; if (x.op is 0x52c or 0x52d && Counters.counter(x.src) && Counters.stays(x.src.next) && n.op == 0x510 && m.u8(n.p + 0x25) != 0xe && x.dst.cmp(n.src) == 0 && n.dst.cmp(x.src) == 0) { m.w8(x.p + 0x25, 4); m.w8(n.p + 0x25, 4); n = n.next; } else if (m.u8(x.p + 0x25) == 4) m.w8(x.p + 0x25, 0); x = n; }
        }
        m.w8(m.tls + 0xde60, 0); do { m.w8(m.tls + 0xde63, 0); LoptDeadStores.at(l, 3); } while (m.u8(m.tls + 0xde63) != 0);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(LoptInsertIVUpdates.free(a, b)).Concat(Counters.sets(a, b, 0xdd8c));
}

/// <summary>LoptOptimizeSinkPad 10158e20: a sweep over the block behind the loop</summary>
public static class LoptOptimizeSinkPad {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) { var m = l.m; m.w8(m.tls + 0xde58, 0); m.w8(m.tls + 0xde60, 0); new Sweep(m).block(l.sink); }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b);
}

/// <summary>LoptOptimizeLandingPadPhase1 10163290: the start values in front of the loop are worked out: known values are put in, then the expression optimizer</summary>
public static class LoptOptimizeLandingPadPhase1 {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) { var m = l.m; range(l, l.pad.first, l.pad.end); }
    /// <summary>also LoptOptimizeLandingPadRange 101a65e0</summary>
    public static void range(Lp l, Tu a, Tu b) {
        var m = l.m; long set = m.emptySet(9); m.fill(set, m.members(m.u32(l.pad.p + 0x50)).ToList()); m.w32(m.tls + 0xde08, set); var S = new Sweep(m) { running = m.members(set).ToHashSet() };
        for (var x = a; x != b; x = x.next) if (x.instr) { S.copies(x); S.follow(x); m.w32(m.tls + 0xde44, 0); } m.fill(set, S.running); GoptOptimizeExpressionRange.at(m, a, b);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
}

/// <summary>LoptOptimizeLandingPadPhase2 1015bb20: constants are folded in the block in front of the loop, its values entered again, then a sweep over it</summary>
public static class LoptOptimizeLandingPadPhase2 {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; var b = l.pad; var f = new ConstFold(m);
        for (var x = b.first.next; !x.no && x != b.end; x = f.next) { f.next = x.next; if (x.kind is 0xc or 0x12 || x.op == 0x550 && x.src.kind == 7) f.fold(x, b); }                    // GoptSimpleConstantFoldBlock 1015b970
        var S = new Sweep(m); for (var x = b.first.next; x != b.end;) { var n = x.next; if (x.instr) S.rehash(x, true, false, false, false); x = n; }                    // GoptRehashLexicalBlock 1015b940
        m.w8(m.tls + 0xde58, 0); m.w8(m.tls + 0xde60, 0); new Sweep(m).block(b);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b);
}
