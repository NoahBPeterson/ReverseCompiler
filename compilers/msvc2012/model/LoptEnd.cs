using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>the test at the end of the loop asks for another counter: LoptLinearFunctionTestReplace 1015a9c0. When `i &lt; n` can be asked as `p &lt; a + n * 4`, the old counter is not needed any more</summary>
public sealed class EndTest(Mem m, Lp l) {
    const long COPY = 0x510, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, END = 0xffffffff; readonly LoptCalc calc = new(m, l); readonly Reduce made = new(m); readonly Values V = new(m); readonly Tu none = m.tu(0); static readonly long[] MIRROR = [0, 1, 2, 4, 3, 6, 5];
    long entry(Sy v) => m.u32(v.p + 0x1c); static long mark(Tu x) => x.m.u8(x.p + 0x25); static bool signed(long type) => (type >> 12 & 0x1f) == 1; Tu end => m.tu(m.T(0xde54)); Tu leaf(Sy v, long type) => V.leaf(v, type);
    void at(long line) { m.line = line; if (line != 0) m.w32(m.tls + 0xdcb0, line + m.u32(m.func + 0x48)); } IEnumerable<Tu> defs(Sy v) => LoptCalcDefUse.cells(m, m.u32(v.p + 0x5c)); IEnumerable<Tu> uses(Sy v) => LoptCalcDefUse.cells(m, m.u32(v.p + 0x60));
    sealed record One(Sy u, Tu k, long op);

    public void all() {
        m.w32(m.tls + 0xde54, l.pad.end.p); var top = l.before.first.next; while (!top.no && !top.instr) top = top.next; long line = top.no ? 0 : top.line; foreach (long f in new[] { 0xddc0L, 0xddc4, 0xddc8, 0xddcc }) m.w32(m.tls + f, 0); m.w32(m.tls + 0xddd0, END); m.w32(m.tls + 0xddd4, END);
        LoptFindCandidates.at(l, 2); if (m.T(0xddc0) == 0) return; while (m.T(0xddc0) is var c && c != 0) { m.w32(m.tls + 0xddc0, m.u32(c)); var x = m.tu(m.u32(c + 4)); if (x.user().kind != 0x11) continue; at(x.line); test(x); }
        if (m.T(0xddd0) == END) return; for (long p = m.T(0xddd0); p != END; p = m.u32(p + 0x34)) { at(line); start(m.sy(p)); } LoptOptimizeLandingPadPhase1.at(l);
    }
    /// <summary>the value of a new variable is calculated at the end of the block in front</summary>
    void start(Sy s) { long e = entry(s), t = m.u32(e + 8), op = LoptGenExpression.translate(m.u32(e + 4)); var a = m.tu(m.u32(e + 0xc)); var p = LoptGenExpression.of(m, a, end, t, false); var x = a.next.no ? m.tmp(op, t, end, p) : m.tmp(op, t, end, p, LoptGenExpression.of(m, a.next, end, t, false)); m.ins(COPY, t, leaf(s, t), end, m.copy(x.dst)); }

    // ---------------------------------------------------------------- which counter is the best one to ask for?
    /// <summary>LoptRegionConstRequiresReg 1015d3f0</summary>
    bool register(Tu o) => o.kind != 7 && !(o.kind == 3 && o.sym.cls is 7 or 8) && !(Counters.variable(o) && (m.u8(o.sym.p + 0x3a) & 6) == 2);
    IEnumerable<(Sy u, long op, Tu k)> from(Sy s) { for (long c = m.u32(s.p + 0x3c); c != 0; c = m.u32(c)) { var u = m.sy(m.u32(c + 8)); long e = entry(u); if (e == 0) continue; long op = m.u32(e + 4); var a = m.tu(m.u32(e + 0xc)); if (op is 0x539 or 0x53b && Counters.variable(a) && a.sym == s) yield return (u, LoptGenExpression.translate(op), a.next); } }
    /// <summary>LoptDerivationDepth 1015b400</summary>
    int depth(Sy u, Tu k, int d) { if (register(k)) return -1; int best = uses(u).Any(x => mark(x) != 4) ? d : -1; foreach (var (w, _, j) in from(u)) best = Math.Max(best, depth(w, j, d + 1)); return best; }
    /// <summary>LoptBoundOk 101a8d60: does `x op k` stay inside the type?</summary>
    bool fits(long op, Tu x, long T, Tu k) {
        x = calc.constant(x); k = calc.constant(k); if (!Leaves.compatible(m, x.type, T) || !Leaves.compatible(m, k.type, T)) return false; bool number(Tu o) => o.kind == 7; bool ok(Tu o) => o.kind is 3 or 4 or 7; int n = (int)(T & 0xfff) * 8;
        System.Numerics.BigInteger big(long v) => signed(T) || n >= 64 && false ? v : unchecked((ulong)v) & (n >= 64 ? ulong.MaxValue : (1UL << n) - 1); bool inside(System.Numerics.BigInteger v) => signed(T) ? v >= -(System.Numerics.BigInteger.One << n - 1) && v < System.Numerics.BigInteger.One << n - 1 : v.Sign >= 0 && v < System.Numerics.BigInteger.One << n;
        if (op is ADD or SUB) return ok(x) && ok(k) && (!(number(x) && number(k)) || inside(op == ADD ? big(x.val) + big(k.val) : big(x.val) - big(k.val))); if (op == MUL) return number(x) && number(k) && inside(big(x.val) + 1) && inside((big(x.val) + 1) * big(k.val)); return true;
    }
    /// <summary>LoptFindNextIV 1015b470; the constant is worked out as far as the block in front allows (LoptCalcRegionConstantValue 1015afd0), a variable that holds one counts too</summary>
    One? next(Sy s, ref Tu bound, long T, ref bool up, ref bool down) {
        int best = -1; One? r = null; Tu to = none;
        foreach (var (u, op, k) in from(s).ToList()) {
            int d = depth(u, k, 1); if (d <= best) continue; if (k.kind == 7 && k.val < 0 && k.cls == 1 && (op == MUL || op == ADD && !signed(T))) up = down = true;
            if (up) { if (!fits(op, bound, T, k)) continue; if (signed(T) != signed(u.type)) { if (!fits(op, bound, u.type, k)) continue; if (calc.first(leaf(u, u.type)).kind != 7) continue; } }
            if (down) { var st = calc.first(leaf(s, s.type)); if (!Counters.stays(st) || !fits(op, st, T, k)) continue; }
            var x = calc.binary(bound, m.copy(calc.constant(k)), op); if (x.op != COPY) continue; to = m.copy(x.src); best = d; r = new(u, k, op);
        }
        if (r is not null) bound = m.copy(to); return r;
    }

    // ---------------------------------------------------------------- the test itself
    /// <summary>LoptReInitRC 101a6260: a value that is there already, but is not calculated in front of this loop</summary>
    void again(Tu r) { if (l.pad.list().Any(x => x.instr && x.srcs().Concat(x.dsts()).Any(o => o.meets(r)))) return; var t = LoptGenExpression.of(m, r, end, r.type, false); m.ins(COPY, r.type, m.copy(r), end, m.copy(t)); }
    /// <summary>LoptLftrMakeRC 101a6210</summary>
    Tu constant(long op, Tu x, long T, Tu k) { var r = made.make(op, x, T, k); if (r.sym.p != m.T(0xddd4)) again(r); return r; }
    /// <summary>LoptLFTRCmp 1015ab80</summary>
    void test(Tu x) {
        calc.clear(); bool left = Counters.counter(x.src); Tu iv = left ? x.src : x.src.next, bound = left ? x.src.next : x.src, step = none, P = none; var s = iv.sym; long op0 = 0;
        foreach (var d in defs(s)) { if (mark(d) != 4) return; P = d.prev; if (mark(P) != 4 || P.op is not (ADD or SUB)) return; if (step.no) { step = P.src.next; op0 = P.op; } else if (P.op != op0 || step.cmp(P.src.next) != 0) return; } if (step.no) return;
        var (up, down, v) = calc.direction(step, P); if (calc.overflow(x, iv, bound, up, down, v)) return; var chain = new List<One>(); { var b = bound; for (var w = s; next(w, ref b, x.type, ref up, ref down) is { } r; w = r.u) chain.Add(r); } if (chain.Count == 0) return; m.hit("the end test asks for another counter");
        foreach (var (u, k, op) in chain) {
            long T = x.type; if (signed(u.type)) { var st = calc.first(m.use(leaf(u, u.type))); if (st.kind == 7 && st.val < 0) T = u.type; } T = T & ~0xfffL | u.type & 0xfff; var to = constant(op, bound, T, k); iv = x.replace(iv, leaf(u, T)); bound = x.replace(bound, to);
            step = op == MUL ? constant(MUL, step, step.type, k) : m.copy(step);
            if (op == MUL && k.kind == 7 && (k.size == 4 ? (int)k.val < 0 : k.val < 0)) { var br = x.user(); br.cc = br.cc & ~0x1fL | MIRROR[br.cc & 0x1f]; T = u.type; if (x.cls == 2 && signed(T) && (br.cc & 0x1f) == 6 && calc.constant(bound) is { kind: 7, val: 0 }) { x.type = T; iv.type = T; bound.type = T; } }
            if (!l.pad.list().Any(y => y.instr && y.dsts().Any(o => o.meets(iv)))) {
                m.w32(m.tls + 0xde08, m.T(0xddb4)); new Sweep(m) { running = m.members(m.T(0xddb4)).ToHashSet() }.copies(x); if (x.srcs().Any(o => Counters.variable(o) && o.sym == u) && !defs(u).Any(d => calc.dominates(d, x))) made.regen(l, iv, step, T, op0, s, false);
            }
            new Sweep(m).rehash(x, false, false, false, false);
        }
        calc.clear();
    }
}

public static class LoptLinearFunctionTestReplace {
    public static void run(Mem m) => new EndTest(m, new Lp(m, m.arg[0])).all();
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}
