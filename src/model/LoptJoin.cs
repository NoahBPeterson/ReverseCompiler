using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>two counters of a loop that are stepped alike become one: LoptCombineInductionVariables 1015f1c0</summary>
public sealed class Join(Mem m, Lp l) {
    const long COPY = 0x510, ADD = 0x52c, SUB = 0x52d, NEG = 0x516; readonly Values V = new(m); readonly LoptCalc calc = new(m, l); readonly Reduce lists = new(m); readonly Tu none = m.tu(0);
    static long mark(Tu x) => x.m.u8(x.p + 0x25); long entry(Sy v) => m.u32(v.p + 0x1c); Tu end => m.tu(m.T(0xde54));
    Tu pop(long f) { long c = m.T(f); if (c == 0) return none; m.w32(m.tls + f, m.u32(c)); return m.tu(m.u32(c + 4)); } void push(long f, Tu x) { long c = m.alloc(8); m.w32(c, m.T(f)); m.w32(c + 4, x.p); m.w32(m.tls + f, c); } const long STACK = 0xddc0, ASIDE = 0xddc4;
    /// <summary>IVCombineData 1015f460: a start value `iv = ..` with what is known about its counter</summary>
    sealed class One { public Tu start = null!, P = null!; public Sy iv = null!; public Bl b = null!; public bool again, live, gone; public int uses; }
    One one(Tu c) { var v = c.dst.sym; var d = m.tu(m.u32(m.u32(v.p + 0x5c) + 4)); var P = d.prev; return new One { start = c, iv = v, P = P, b = m.blockOf(P), again = (d.src.fl & 0x4000) == 0, live = Counters.parts(v).Any(y => Counters.overlap(y, v) && m.has(m.T(0xde20), y.id)), uses = LoptCalcDefUse.cells(m, m.u32(v.p + 0x60)).Count() }; }
    public bool all() {
        foreach (long f in new[] { 0xddc0L, 0xddc4, 0xddc8, 0xddcc }) m.w32(m.tls + f, 0); m.w32(m.tls + 0xddd0, 0xffffffff); m.w32(m.tls + 0xddd4, 0xffffffff); bool any = false; LoptFindCandidates.at(l, 4); calc.clear();
        for (Tu c; !(c = pop(STACK)).no;) {
            var A = one(c); for (Tu d; !(d = pop(STACK)).no;) {
                var B = one(d); bool alike = Leaves.compatible(m, c.type, d.type) && A.P.src.next.cmp(B.P.src.next) == 0 && A.P.op == B.P.op && A.b == B.b && !(A.live && B.live) && !(A.again && B.again), done = false;
                if (alike) {
                    if ((B.uses < A.uses || A.live || A.again) && m.T(0xdd88) != B.iv.id) done = both(A, B, false); else if (m.T(0xdd88) != A.iv.id) done = both(B, A, true); if (A.gone || B.gone) { any = true; if (A.gone) break; }
                }
                if (!done) push(ASIDE, d);
            }
            for (Tu d; !(d = pop(ASIDE)).no;) push(STACK, d);
        }
        calc.clear(); foreach (var x in l.pad.list().ToList()) if (mark(x) is 9 or 0x10) x.remove(); return any;
    }
    /// <summary>LoptCombineInductionVariables 10159a80</summary>
    bool both(One X, One Y, bool turned) => common(X, Y, turned) || constant(X, Y, turned);
    /// <summary>LoptCombineInductionVariablesCommonBase 10159ab0: two pointers into different objects that are stepped by the same index become that index, when the way back to it is a plain copy</summary>
    bool common(One X, One Y, bool turned) {
        var b = shared(calc.binary(Y.start.src, X.start.src, SUB), Y.start.dst, X.start.dst, Y.P); if (b.no || X.live || Y.live || X.again || Y.again) return false; var (U, W) = turned ? (Y.start, X.start) : (X.start, Y.start);
        var t = calc.binary(U.src, b.src, SUB); var (opU, dU) = (t.op, m.copy(t.src)); t = calc.binary(W.src, b.src, SUB); var (opW, dW) = (t.op, m.copy(t.src));
        if (opU is COPY or NEG && opW is COPY or NEG) {
            if (opU == COPY) { replace(U, b, dU, null); X.gone = true; } if (opW == COPY) { replace(W, b, dW, null); Y.gone = true; } m.hit("counters joined over their common index"); for (Tu c; !(c = pop(STACK)).no;) push(ASIDE, c);
        }
        if (!X.gone && !Y.gone) push(ASIDE, W); return true;
    }
    /// <summary>LoptGetCommonBase 10159c60: the start value of the counter that `y` and `x` are made of, `d` = y - x. A counter that is no longer there is made again</summary>
    Tu shared(Tu d, Tu y, Tu x, Tu step) {
        bool address(Tu o) => o.kind is 3 or 4; Tu b; if (d.op == NEG) { if (!address(d.src) || !depends(x, y)) return none; b = y; }
        else { if (d.op == COPY ? !address(d.src) : d.op != SUB || !address(d.src) || !address(d.src.next)) return none; var c = ancestor(y, x); if (c.no) return none; b = without(c, y, d.src); }
        if (b.sym.no) return none; if (m.u32(b.sym.p + 0x5c) == 0) return lists.regen(l, b, step.src.next, b.type, step.op, y.sym, true);
        for (var t = l.pad.first.next; t != l.pad.end; t = t.next) if (t.op == COPY && b.cmp(t.dst) == 0) return t; return none;
    }
    /// <summary>LoptFindCommonBase 10158230: the first value on the way back of `p` (always the first operand) that is on the way back of `q` too</summary>
    Tu ancestor(Tu p, Tu q) {
        IEnumerable<Tu> way(Tu o) { while (!o.no && o.kind is 1 or 2) { yield return o; long e = entry(o.sym); o = e == 0 ? none : m.tu(m.u32(e + 0xc)); } }
        var Q = way(q).Select(o => o.sym.id).ToHashSet(); return way(p).FirstOrDefault(o => Q.Contains(o.sym.id)) ?? none;
    }
    /// <summary>LoptBuildNewCommonBase 10158100: the calculation of `y` from `c` on, without the part `d`</summary>
    Tu without(Tu c, Tu y, Tu d) {
        if (c.cmp(y) == 0) return c; long e = entry(y.sym), T = m.u32(e + 8); var a = m.tu(m.u32(e + 0xc)); var r = without(c, a, d); var s = a.next; if (!s.no && d.cmp(s) == 0) return r; Tu with;
        if (s.no) with = none; else if (d.kind == 3 && s.kind == 3 && s.sym.@base == d.sym.@base) with = m.num(T, s.sym.off - d.sym.off);
        else if (depends(s, d)) { var E = V.enter(SUB, T, V.part(s), V.part(d)); with = V.leaf(E, T); m.w16(E.p + 0x3a, m.u16(E.p + 0x3a) | 2); m.put(m.T(0xdd94), E.id); } else with = s;
        return lists.make(LoptGenExpression.translate(m.u32(e + 4)), r, T, with);
    }
    /// <summary>HshDependsOn 101adca0</summary>
    bool depends(Tu x, Tu y) { if (x.cmp(y) == 0) return true; if (x.kind is not (1 or 2 or 5 or 6) || entry(x.sym) is var e && e == 0) return false; for (var o = m.tu(m.u32(e + 0xc)); !o.no; o = o.next) if (depends(o, y)) return true; return false; }
    /// <summary>LoptCombineInductionVariablesConstantDiff 10159d70: Y is always X + k</summary>
    bool constant(One X, One Y, bool turned) {
        var k = difference(Y.start.src, X.start.src, mark(Y.start) == 0x10, mark(X.start) == 0x10); if (k.no || Y.live || Y.again || between(Y.start.dst, X.P, Y.P)) return false;
        m.hit("counters joined"); replace(Y.start, X.start, k, X); Y.gone = true; if (turned) for (var x = X.start; !x.no; x = pop(STACK)) push(ASIDE, x); return true;
    }
    /// <summary>LoptCombineInterf 1015a080, ItfUseOrDefInRange 10160b40: is the counter used between the two steps?</summary>
    bool between(Tu iv, Tu a, Tu b) {
        bool first = calc.dominates(a, b); Tu x = (first ? a : b).next.next, to = first ? b : a; for (; !x.no && x != to; x = x.next) if (x.instr && x.srcs().Concat(x.dsts()).Any(o => o.meets(iv))) return true; return false;
    }
    /// <summary>LoptIsTreeRegionConstant 101595a0</summary>
    bool stays(Tu o) => Counters.stays(o) || Ssa.once(o) && !o.sym.def.src.no && o.sym.def.srcs().All(stays);
    /// <summary>LoptDiffToConst 10159e10: a leaf with p - q, when that is the same in every pass; what has to be calculated for it goes to the end of the block in front</summary>
    Tu difference(Tu p, Tu q, bool openP, bool openQ) {
        var t = calc.binary(p, q, SUB); if (t.op == COPY && Counters.stays(t.src)) return m.copy(t.src); void keep(Sy v) { m.w8(v.p + 0x3a, m.u8(v.p + 0x3a) | 6); m.put(m.T(0xdd94), v.id); m.put(m.T(0xde28), v.id); }
        if (t.op is ADD or SUB && (openP || Counters.stays(t.src)) && (openQ || Counters.stays(t.src.next))) {
            if (t.op == SUB && t.src.next.kind == 7) { t.op = ADD; t.src.next.val = Expr.fix(t.src.next.type, unchecked(-t.src.next.val)); } if ((openP || openQ) && !V.look(t.op, t.type, V.part(t.src), V.part(t.src.next)).no) return none;
            var x = new Expr(m).clone(t); var E = V.enter(t.op, t.type, V.part(x.src), V.part(x.src.next)); V.enlist(E); if (V.stale) V.union(); var old = x.dst; m.free(old.sym); old.fl &= ~0x40L; var r = x.replaceDst(old, V.leaf(E, t.type)); m.hit("counters: a difference is calculated"); m.moveTree(x, end); keep(E); return m.copy(r);
        }
        if (t.src.no || !t.srcs().All(stays)) return none; var before = end.prev; var y = new Expr(m).clone(t); m.moveTree(y, end); var S = new Sweep(m); var res = y.dst;
        for (var x = before.next; x != end;) { var n = x.next; S.rehash(x, true, false, false, false); if (Counters.variable(x.dst) && entry(x.dst.sym) != 0) keep(x.dst.sym); else { res = y.src; break; } if (n == end) res = x.dst; x = n; } return m.copy(res);
    }
    /// <summary>LoptReplaceInductionVariable 1015daa0: every read of the counter that goes reads the other one plus `k`; its steps go</summary>
    void replace(Tu U, Tu W, Tu k, One? stay) {
        Sy x = U.dst.sym, y = W.dst.sym; if (x == y) return; var S = new Sweep(m); Tu take(long f) { long c = m.u32(x.p + f); if (c == 0) return none; m.w32(x.p + f, m.u32(c)); return m.tu(m.u32(c + 4)); }
        for (Tu t; !(t = take(0x60)).no;) {
            if (mark(t) == 4) { t.remove(); continue; } bool nothing = k.kind == 7 && k.val == 0; void used(Tu z) { lists.push(y, 0x60, z); if (stay is not null) stay.uses++; if (t.op != 0x50d) return; var call = t.user(); if (!call.no) S.rehash(call, false, false, false, false); }
            foreach (var o in t.srcs().ToList()) {
                if (!Counters.variable(o) || o.sym != x) continue; Tu c; if (nothing) { c = m.copy(W.dst); calc.retype(c, o.type); t.replace(o, c); S.rehash(t, false, false, false, false); used(t); continue; }
                long type = o.cls is 6 or 7 ? 0x2000 | o.size : o.type; Tu a = m.copy(W.dst), b = m.copy(k); calc.retype(a, type); calc.retype(b, type); var n = Counters.made(V, ADD, type, t, a, b); if (V.stale) V.union(); n.line = t.line; m.put(m.T(0xdd8c), n.dst.sym.id);
                c = m.copy(n.dst); calc.retype(c, o.type); t.replace(o, c); S.rehash(t, false, false, false, false); used(n);
            }
        }
        for (Tu t; !(t = take(0x5c)).no;) t.remove(); if (entry(x) != 0 && (m.u8(x.p + 0x3a) & 1) != 0 && !l.pad.list().Any(p => p.instr && p.srcs().Any(o => Counters.variable(o) && o.sym == x))) U.remove();
    }
}

public static class LoptCombineInductionVariables {
    public const long at = 0x1015f1c0; public static void run(Mem m) => new Join(m, new Lp(m, m.arg[0])).all();
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}
