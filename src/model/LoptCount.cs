using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>what the loop optimizer calculates on trial: it writes instructions into a list of its own (between the block marks TLS+0xdde4 and +0xdde8), lets the known values and the expression optimizer work on them, and looks at what is left</summary>
public sealed class LoptCalc(Mem m, Lp l) {
    readonly Tu none = m.tu(0); Tu top => m.tu(m.T(0xdde4)); Tu end => m.tu(m.T(0xdde8)); static bool whole(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4;
    HashSet<long> atPad(long f) => m.members(m.u32(l.pad.p + f)).ToHashSet();
    /// <summary>LoptCalcClear 10160ba0</summary>
    public void clear() { for (var x = top.next; x != end;) { var n = x.next; x.cut(); x = n; } }

    /// <summary>LoptGetInitValue 101597f0: the value a counter has in front of the loop: what `iv` is read as at the start of the block in front</summary>
    public Tu initial(Tu iv) {
        var mark = m.make(0x19, 0x591, 0); var x = m.ins(0x510, iv.type, m.copy(iv), none, m.copy(iv)); mark.next = x; x.prev = mark; m.w32(m.tls + 0xde08, m.u32(l.pad.p + 0x50));
        new Sweep(m) { running = atPad(0x50) }.copies(x); return m.copy(x.src);
    }
    /// <summary>LoptCalcRegionConstantValue 1015afd0: the constant behind something that stays the same in the loop, when there is one</summary>
    public Tu constant(Tu p) {
        if (p.kind is 3 or 7 or 8) return p; clear(); long type = p.type; var t = LoptGenExpression.of(m, m.copy(p), end, type, false); m.tmp(0x510, type, end, t); m.w32(m.tls + 0xde08, m.emptySet(9)); var S = new Sweep(m) { running = atPad(0x50) };
        for (var x = top.next; x != end; x = x.next) if (x.instr) { S.copies(x); S.follow(x); } m.w32(m.tls + 0xde44, 0); settle(end.prev); var z = end.prev; m.free(z.dst.sym); return m.copy(z.src);
    }
    /// <summary>the last target loses its definition link, then the expression optimizer goes over the tree</summary>
    void settle(Tu x) { var v = x.dst.sym; if (v.@base.part.no) v.def = none; else m.defines(v, none); new SingleUse(m).optimize(x); }
    /// <summary>LoptChangeLeafType 10160e20: a leaf gets another type; a part of a variable that is read then is known wherever the variable was, a counter stays the variable it is</summary>
    public void retype(Tu o, long type) {
        if (o.type == type) return; if (!Counters.variable(o)) { m.recast(o, type); return; } var v = o.sym; m.recast(o, type); var w = o.sym; if (w == v) return; long marks = m.u8(v.p + 0x3a); if ((marks & 1) != 0) { o.sym = v; return; }
        if ((marks & 2) != 0) { m.w8(w.p + 0x3a, m.u8(w.p + 0x3a) | 2); m.put(m.T(0xdd94), w.id); } foreach (long f in new[] { 0xde14L, 0xde28, 0xde1c, 0xde20, 0xde18, 0xde2c }) if (m.T(f) != 0 && m.has(m.T(f), v.id)) m.put(m.T(f), w.id);
    }
    /// <summary>DisamCalcBinary 1008b100: `p - q`, worked out in one type; conversions count for nothing, and the variables `kept` names are not touched</summary>
    public Tu distance(Tu p, Tu q, Func<Tu, bool> kept) {
        clear(); long T = p.type; Tu a = m.copy(p), b = m.copy(q); retype(b, T); var (f, _, _) = again(m.tmp(0x52d, T, end, a, b).dst.sym); clear(); for (var y = f; !y.no;) { var n = y.next; y.before(end); y = n; } var x = end.prev; long same(long t) => t & ~0x1ffffL | T & 0x1ffff;
        for (var y = top.next; y != x; y = y.next) { foreach (var o in y.srcs()) if (o.kind == 2 && o.sym.def.no && kept(o)) o.fl |= 0x100; foreach (var o in y.srcs().Concat(y.dsts()).ToList()) if (o.kind == 7) m.recast(o, T); else if (o.cls != 5) o.type = same(o.type); if (y.cls != 5) y.type = same(y.type); }
        for (var y = top.next; y != end;) {                                                                            // DisamRemoveConvert 1008b3c0
            var n = y.next; if (y.op == 0x514 && y.dst.cls != 5 && y.src.cls != 5) { if (!Ssa.once(y.src)) y.op = 0x510; else if (Ssa.once(y.dst)) { Tu d = y.dst, s = y.src.sym.def.dst; for (var z = y; z != end; z = z.next) foreach (var o in z.srcs().ToList()) if (Ssa.once(o) && o.sym == d.sym) z.replace(o, m.copy(s)); y.cut(); } } y = n;
        }
        settle(x); x = end.prev; if (x.op == 0x52d && x.src.kind == 7 && x.src.next is { kind: 3 } at && at.sym.off >= x.src.val && at.sym.off - x.src.val is var e && e == (int)e) { var v = m.part(at.sym.@base, e, 0x6000, 0); x.drop(x.src); x.op = 0x516; x.src.sym = v; }
        for (var y = top.next; y != end; y = y.next) foreach (var o in y.srcs()) if (o.kind == 2) o.fl &= ~0x100L; return x;
    }
    /// <summary>LoptCalcBinary 10160c60: `p op q`, worked out as far as it goes; the last instruction of the list comes back</summary>
    public Tu binary(Tu p, Tu q, long op) {
        clear(); Tu a = m.copy(p), b = m.copy(q); bool A = a.cls is 6 or 7, B = b.cls is 6 or 7; if (A && B) { long t = 0x2000 | a.size; retype(a, t); retype(b, t); } else if (A) retype(a, b.type); else retype(b, a.type);
        var (f, _, _) = again(m.tmp(op, a.type, end, a, b).dst.sym); clear(); for (var y = f; !y.no;) { var n = y.next; y.before(end); y = n; } var x = end.prev; foreach (var o in x.srcs().ToList()) retype(o, x.type); settle(x); x = end.prev;
        if (x.op == 0x52d && x.src.kind == 7 && x.src.next is { kind: 3 } at && at.sym.off >= x.src.val && at.sym.off - x.src.val is var d && d == (int)d) { var v = m.part(at.sym.@base, d, 0x6000, 0); x.drop(x.src); x.op = 0x516; x.src.sym = v; }
        return x;
    }
    /// <summary>what stands in the list now</summary>
    public IEnumerable<Tu> list() { for (var x = top.next; x != end; x = x.next) yield return x; }
    /// <summary>LoptCalcDirectionAndStep 1015af40</summary>
    public (bool up, bool down, Tu step) direction(Tu step, Tu P) {
        if (step.no || !Counters.stays(step)) return (true, true, none); var v = constant(step); if (v.kind != 7) return (true, true, v); long c = P.op == 0x52d ? -v.val : v.val; return (c > 0, c < 0, v);
    }
    /// <summary>GoptInstrDominates 1015a960</summary>
    public bool dominates(Tu a, Tu b) { for (var x = a; !x.no && x.kind != 0x19; x = x.next) if (x == b) return true; Bl A = m.blockOf(a), B = m.blockOf(b); return A != B && B.under(A); }
    /// <summary>LoptFinishLoopCount 10159870: how often does the loop run, whose test compares the counter with `limit`? The counter has to be set in one place, on every pass, by adding a constant</summary>
    public Tu count(Tu iv, Tu cmp, Tu limit, Tu branch, out bool runsOver) {
        runsOver = false; var D = LoptCalcDefUse.cells(m, m.u32(iv.sym.p + 0x5c)).Take(2).ToList(); if (D.Count != 1) return none; var A = D[0]; if (!l.tail.under(m.blockOf(A))) return none;
        var P = A.prev; if (P.op is not (0x52c or 0x52d)) return none; if (!(Counters.counter(P.src) && Counters.stays(P.src.next))) { if (P.op != 0x52c || !Counters.stays(P.src) || !Counters.counter(P.src.next)) return none; P.swap(); }
        bool before = dominates(cmp, P); if (P.dst.cmp(A.src) != 0 || A.dst.cmp(P.src) != 0) return none; var step = m.copy(P.src.next); if (step.kind != 7) return none; var raw = m.copy(step); if (P.op == 0x52d) step.val = unchecked(-step.val);
        var start = initial(iv); if (start.no || !whole(start.type) || !Leaves.compatible(m, start.type, limit.type) || start.size > 8 || limit.size > 8 || step.size > 8) return none;
        var (up, down, v) = direction(raw, P); runsOver = overflow(cmp, iv, limit, up, down, v); return length(start, limit, step, before, branch);
    }
    static readonly long[] MIRROR = [0, 1, 2, 4, 3, 6, 5], INVERSE = [0, 2, 1, 6, 5, 4, 3];
    /// <summary>LoptGetIVInitialValue 10158e50, LoptGetInitInfo 10158e70: what the loop's list of start values says (+0x3c), otherwise what is known in front of the loop</summary>
    public Tu first(Tu iv) { foreach (var x in LoptCalcDefUse.cells(m, m.u32(l.p + 0x3c))) if (Counters.variable(x.dst) && x.dst.sym == iv.sym) return x.src; return initial(iv); }
    /// <summary>GoptIntCmpEval 101012c0 for less (3) and greater (4)</summary>
    static bool compare(long a, long b, bool signed, long size, long cc) {
        long cut(long v) => size switch { 1 => signed ? unchecked((sbyte)v) : v & 0xff, 2 => signed ? unchecked((short)v) : v & 0xffff, 4 => signed ? unchecked((int)v) : v & 0xffffffff, _ => v }; a = cut(a); b = cut(b);
        int c = signed || size < 8 ? a.CompareTo(b) : unchecked((ulong)a).CompareTo(unchecked((ulong)b)); return cc == 3 ? c < 0 : c > 0;
    }
    /// <summary>LoptOverflowIV 1015b100: may the counter run over the end of its type before the loop ends?</summary>
    public bool overflow(Tu cmp, Tu iv, Tu limit, bool up, bool down, Tu step) {
        if (up == down) return up; var br = cmp.user(); long cc = br.cc & 0x1f; if (Counters.counter(cmp.src.next)) cc = MIRROR[cc]; if (new Bl(m, m.u32(br.label().p + 0x28)).loop != l) cc = INVERSE[cc];
        if (up && cc is 6 or 4 || down && cc is 3 or 5) return true; if (cc is not (1 or 2)) return false; if (step.no || step.kind != 7) return true;
        var s = first(iv); if (!Counters.stays(s) || !Counters.stays(limit)) return true; s = constant(s); if (s.kind != 7) return true; long a = s.val; var e = constant(limit); if (e.kind != 7) return true; long b = e.val, k = step.val;
        if (k != 1 && k != -1 && b % k != a % k) return true; return !(up && compare(a, b, cmp.cls == 1, cmp.size, 3) || down && compare(a, b, cmp.cls == 1, cmp.size, 4));
    }
    /// <summary>type_aryth 10163160 for whole numbers and pointers: the wider one, at equal width the unsigned one</summary>
    long common(long a, long b) => common(m, a, b); internal static long common(Mem m, long a, long b) {
        long A = a >> 12 & 0x1f, B = b >> 12 & 0x1f, n = a & 0xfff, k = b & 0xfff; bool p = A is 3 or 4, q = B is 3 or 4; if (p && q) return 0x1000 | Math.Max(n, k); if (p) return a; if (q || a == b) return b; if (A == 5 || B == 5) throw new NotImplementedException("type_aryth: real numbers");
        return k < n || k == n && (A == 2 || (m.u8(m.T(0x850) + 0x388) & 4) != 0 && A is not (6 or 7)) ? a : b;
    }
    /// <summary>LoptFoldCmp 10162820: is `a cc b` known? 1, 0, or nothing</summary>
    long? known(Tu a, Tu b, long cc) {
        clear(); a = m.copy(a); b = m.copy(b); long INT = m.glob(0x103e7908); var c = m.tmp(0x53d, common(a.type, b.type), end, a, b); var r = c.dst; r.type = m.glob(0x103f3870); r.sym.type = r.type; r.sym.size = r.type & 0xfff;
        var q = m.tmp(0x552, INT, end, m.copy(c.dst), m.num(INT, 1), m.num(INT, 0)); q.kind = 0x10; m.w8(q.p + 0x3c, cc); new ConstFold(m).fold(c, new Bl(m, 0)); var z = end.prev; long? v = z.op == 0x510 && z.src.kind == 7 ? z.src.val : null; clear(); return v;
    }
    /// <summary>SduReplicatePureTree 1008cdc0: the calculation behind a temporary once more, with temporaries of its own; what a later operand needs stands in front of what an earlier one needs</summary>
    (Tu first, Tu last, Tu leaf) again(Sy v) => again(m, v); internal static (Tu first, Tu last, Tu leaf) again(Mem m, Sy v) {
        var none = m.tu(0); var y = new Expr(m).clone(v.def); y.next = none; y.prev = none; Tu first = y, leaf = none;
        for (var o = y.src; !o.no;) { var n = o.next; if (Ssa.once(o)) { var (f, z, e) = again(m, o.sym); if (e.type != o.type) { e.sym = m.part(e.sym, 0, o.type, o.size); e.type = o.type; } y.replace(o, e); z.next = first; first.prev = z; first = f; } o = n; }
        foreach (var d in y.dsts()) if (Ssa.once(d)) { var old = d.sym; var s = m.temp(d.type); d.sym = s; m.w32(d.p + 0x28, s.p); s.def = y; if (old.@base == v.@base) { leaf = m.copy(d); if (leaf.type != v.type) { leaf.type = v.type; leaf.sym = m.part(leaf.sym, 0, v.type, v.type & 0xfff); } } }
        return (first, y, leaf);
    }
    /// <summary>the end of both calculators: the calculation is written once more and simplified</summary>
    Tu simplified(Tu x) {
        var (f, z, _) = again(x.dst.sym); clear(); for (var y = f; !y.no;) { var n = y.next; y.before(end); y = n; } var last = end.prev; var d = m.make(2, 0x4fc, last.dst.type); d.sym = last.dst.sym; d.sym.def = none; last.dst.fl &= ~0x40L; last.replaceDst(last.dst, d); new SingleUse(m).optimize(last); return end.prev;
    }
    /// <summary>LoptCountCalculator 1008b4c0: (b - a) / step, rounded up or down as the test asks. From signed to unsigned of the same width nothing is converted, the value is only read with the other type (RdrAddCvts 10149ae0)</summary>
    Tu passes(Tu a, Tu b, Tu step, long off, long T, bool strict, bool before, bool both, bool open) {
        clear(); bool plain = !open && !strict && !before && !both && off == 0 && a.kind == 7; Tu c(Tu o) => m.copy(o); var x = m.tmp(0x52d, T, end, c(b), c(a)); if (strict) x = m.tmp(0x52d, T, end, c(x.dst), m.num(T, 1)); if (before || both) x = m.tmp(0x52c, T, end, c(x.dst), c(step)); if (off != 0) x = m.tmp(0x52c, T, end, c(x.dst), m.num(T, off));
        var r = x.dst; void to(long type) { if (type == r.type) return; if ((type & 0xfff) == r.size && whole(type) && whole(r.type)) { r = c(r); r.type = type; } else r = m.tmp(0x514, type, end, c(r)).dst; T = type; } if ((T >> 12 & 0x1f) == 1) to(0x2000 | T & 0xfff); if (plain) r = m.tmp(0x52c, T, end, c(r), c(step)).dst; r = m.tmp(0x534, T, end, c(r), c(step)).dst; if (!plain && !open) r = m.tmp(0x52c, T, end, c(r), m.num(T, 1)).dst;
        long U = m.glob(0x103e7904); if (T != U) to((T & 0xfff) < 5 || !whole(T) ? U : 0x2000 | T & 0xfff); if (open) r = m.tmp(0x52c, U, end, c(r), m.num(U, 1)).dst; return simplified(end.prev);
    }
    /// <summary>LoptCountLimitCalculator 101abb40: the value the counter has behind n - 1 passes</summary>
    Tu reached(Tu a, Tu step, Tu n, long T, bool strict, bool before, bool both, bool turned) {
        clear(); Tu c(Tu o) => m.copy(o); n = c(n); m.recast(n, T); var x = m.tmp(0x52d, T, end, n, m.num(T, 1)); x = m.tmp(0x52e, T, end, c(x.dst), c(step)); x = m.tmp(0x52c, T, end, c(x.dst), c(a)); x = m.tmp(0x52d, T, end, c(x.dst), c(step));
        if (strict) x = m.tmp(turned ? 0x52d : 0x52c, T, end, c(x.dst), m.num(T, 1)); if (!both && !before) x = m.tmp(0x52c, T, end, c(x.dst), c(step)); return simplified(x);
    }
    /// <summary>LoptCalcLoopLength 10162900: the number of passes as a constant or a variable. A loop without a test in front has one only when it is a known constant</summary>
    Tu length(Tu start, Tu limit, Tu step, bool before, Tu branch) {
        bool open = (branch.bd & 0x80) == 0; long cc = branch.cc & 0x1f, S = step.type, T = common(common(start.type, limit.type), step.type); long fix(long v) => Expr.fix(T, v); Tu a, b; bool wide = (T >> 12 & 0x1f) == 2;
        if (start.kind == 3 && limit.kind == 3 && start.sym.@base == limit.sym.@base) { a = m.num(T, start.sym.off); b = m.num(T, limit.sym.off); if (wide && unchecked((ulong)b.val >= (ulong)a.val) != step.val >= 0) return none; } else { a = m.copy(start); b = m.copy(limit); }
        bool both = a.kind == 7 && b.kind == 7; clear(); if (!before && both) a.val = fix(unchecked(a.val + step.val)); if ((before || both) && known(a, b, cc) == 0) { b = m.copy(a); cc = 2; before = true; }
        long bits = (S & 0xfff) * 8, most = bits >= 64 ? long.MaxValue : (1L << (int)bits - 1) - 1, least = (S >> 12 & 0x1f) == 2 ? 0 : unchecked(-most - 1); if ((S >> 12 & 0x1f) == 2) most = bits >= 64 ? -1 : (1L << (int)bits) - 1;
        long? r1 = known(b, a, cc is 3 or 6 ? 5 : 3); long half = (T & 0xfff) >= 8 ? long.MaxValue : (1L << (int)((T & 0xfff) * 8) - 1) - 1; long? r2 = (T >> 12 & 0x1f) == 1 ? known(step, m.num(T, 0), 3) : known(step, m.num(T, half), 4); bool? r3 = r1 is null || r2 is null ? null : r1 != r2; bool strict = cc is 2 or 3 or 4, edge = false, turned = false;
        if (r3 is not null) known(m.num(m.glob(0x103e7908), r1!.Value), m.num(m.glob(0x103e7908), r2!.Value), 2);
        if (cc is 3 or 5) { if (cc == 5 && b.kind == 7 && b.val == most) return none; if (!both) { if (step.val <= 0) return none; } else if (r3 == true) { if (known(m.num(b.type, fix(unchecked(b.val - least))), step, cc) == 1) edge = true; b.val = least; cc = 6; strict = false; } }
        else if (cc is 4 or 6) { if (cc == 6 && b.kind == 7 && b.val == least) return none; if (!both) { if (step.val >= 0) return none; } else if (r3 == true) { if (known(m.num(b.type, fix(unchecked(most - b.val))), step, cc) == 1) edge = true; b.val = most; cc = 5; strict = false; } }
        else if (cc != 2) return none;
        if (r2 == 1) { step.val = fix(unchecked(-step.val)); (a, b) = (b, a); cc = MIRROR[cc]; turned = true; } long by = step.val; m.recast(a, T); m.recast(b, T); m.recast(step, T);
        var x = passes(a, b, step, 0, T, strict, before, both, open); Tu res; if (x.op == 0x510) res = x.src; else { var W = new Sweep(m); for (var y = top.next; y != end; y = y.next) if (y.op != 0x510) W.rehash(y, true, false, false, false); end.prev.cut(); res = end.prev.dst; } res = m.copy(res);
        if (res.kind == 7 ? r3 is null || open && res.val == 0 : open) return none;                       // over the end of the type and back to 0: an unsigned test says nothing about the number of passes
        if (res.kind == 7 && (res.val == 1 && open || res.val == 0)) return res;
        if (cc == 2 && by != 1) return res.kind == 7 && passes(a, b, step, unchecked(1 - by), T, strict, before, both, open).src is { kind: 7 } y2 && y2.val == res.val ? res : none;
        if (edge || by == 1 && strict || res.kind != 7 || b.kind == 3) return res; if (turned) { step.val = fix(unchecked(-step.val)); (a, b) = (b, a); cc = MIRROR[cc]; }
        var top2 = reached(a, step, m.num(res.type, res.val + 1), T, strict, before, both, turned); return top2.src.kind == 7 && known(b, m.copy(top2.src), cc) == 1 ? res : none;
    }
}

/// <summary>LoptGenExpression 100cd090: a leaf with the value of `x` in the given type; what is needed is calculated in front of `at`</summary>
public static class LoptGenExpression {
    static bool whole(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4; static bool signed(long type) => (type >> 12 & 0x1f) == 1;
    /// <summary>LoptTranslateOpcode 1015e3c0: add, sub, mul and convert have numbers of their own for the values the loop optimizer makes</summary>
    public static long translate(long op) => op switch { 0x52c => 0x539, 0x52d => 0x53a, 0x52e => 0x53b, 0x514 => 0x53c, 0x539 => 0x52c, 0x53a => 0x52d, 0x53b => 0x52e, 0x53c => 0x514, < 0x53a => 0x53b, _ => 0x514 };
    public static Tu of(Mem m, Tu x, Tu at, long type, bool all) {
        if (x.no) return x; var last = m.tu(0); bool v = x.kind is 1 or 2; long e = v ? m.u32(x.sym.p + 0x1c) : 0;
        if (v && e == 0 && (m.u8(x.sym.p + 0x3a) & 0x80) != 0) for (long c = m.T(0xde80 + (x.sym.@base.id & 0x1f) * 4); c != 0; c = m.u32(c + 8)) if (m.u32(c) == x.sym.@base.p) { e = m.u32(c + 4); break; }                    // LoptSearchScalarReplaceHash 101b4160
        if (e != 0) {
            if (calculated(m, x, m.u32(e + 4), e, all) is var op && op != 0) {
                long t = m.u32(e + 8), U = type; var a = m.tu(m.u32(e + 0xc)); var b = a.next; if (!Leaves.compatible(m, type, t) || whole(type) && Expr.signed(op) && signed(type) != signed(t)) U = t; if (op == 0x514 && a.size != (t & 0xfff)) U = a.type;
                var p = of(m, a, at, U, all); var q = of(m, b, at, U, all); last = q.no ? m.tmp(op, U, at, p) : m.tmp(op, U, at, p, q); x = last.dst;
            }
        } else if (x.kind is 5 or 6) {
            long g = m.u32(x.sym.p + 0x1c), t = m.u32(g + 8); var a = m.tu(m.u32(g + 0xc)); long set = x.aset, near = m.u8(x.p + 0x3c); var b = of(m, a, at, a.type, all); var y = m.ea(6, m.u32(g + 4), Leaves.compatible(m, type, t) ? type : t, null, b, m.tu(0), x.disp, 1); y.aset = set; m.w8(y.p + 0x3c, near); x = y;
        } else if (x.type != type && (v || x.kind == 7) && Leaves.compatible(m, type, x.type)) { x = m.copy(x); m.recast(x, type); }
        if (x.type == type) return x; if (last.no || last.op != 0x514) { last = m.tmp(0x514, type, at, m.copy(x)); return last.dst; } m.recast(x, type); last.type = type; return x;
    }
    /// <summary>is the value of `x` calculated anew, and with which operation? 0: the variable itself will do</summary>
    static long calculated(Mem m, Tu x, long op, long e, bool all) {
        bool there = m.has(m.T(0xde28), x.sym.id); if (op == 0x512 && !there || op is 0x51a or 0x552 or 0x553) return 0; if (op is >= 0x539 and <= 0x53c) return translate(op);
        if (!all && m.has(m.T(0xde18), x.sym.id) && (m.u8(x.sym.p + 0x3a) & 2) == 0) return 0; if (there) for (long c = m.u32(x.sym.p + 0x44); c != 0; c = m.u32(c)) if (m.has(m.T(0xde28), m.sy(m.u32(c + 4)).id)) return 0;              // GoptGetAvailbleAssign 101a9760
        for (var o = m.tu(m.u32(e + 0xc)); !o.no; o = o.next) if (Ssa.once(o) || o.kind is 5 or 6 && (Ssa.once(o.@base) || Ssa.once(o.index))) return 0; return op;
    }
}

/// <summary>LoptCalcLoopCount 1015d1e0: a loop that is only left at its bottom, by the test of a counter against something that stays the same: loop +0x28 = the number of passes, +0x2c = the test. A loop that runs at most once loses its test and its way back</summary>
public static class LoptCalcLoopCount {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static bool at(Lp l) {
        var m = l.m; var none = m.tu(0); Tu cmp = none, count = none; var exits = GoptCalcLoopDataFlow.exits(l).ToList(); Bl head = l.head, bottom = l.tail; bool once = false;
        if (exits.Count == 1 && exits[0] == bottom && head.from().Count() == 2 && head.from().All(a => a.from == l.pad || a.from == bottom)) {                                       // LoptHasContinue 1015b890
            var br = bottom.list().LastOrDefault(x => x.instr) ?? none; if (!br.no && br.kind == 0x11 && br.src.next is { no: false } f && Ssa.once(f) && f.next.no && f.sym.def is var c && c.op == 0x53d && c.cls is >= 1 and <= 4) cmp = c;                    // LoptLoopTailCompare 101014c0
            if (!cmp.no) {
                bool left = Counters.counter(cmp.src) && Counters.stays(cmp.src.next), right = !left && Counters.counter(cmp.src.next) && Counters.stays(cmp.src);
                if (right) { m.hit("count: the test is turned round"); cmp.swap(); br.cc = br.cc & ~0x1fL | (br.cc & 0x1f) switch { 3 => 4L, 4 => 3, 5 => 6, 6 => 5, var k => k }; }
                if (left || right) {
                    var iv = cmp.src; var limit = m.copy(iv.next); if (Counters.stays(limit) && limit.cls is >= 1 and <= 4) { count = new LoptCalc(m, l).count(iv, cmp, limit, br, out bool over);
                        if (!count.no && count.kind == 7 && count.val is 0 or 1) { m.hit("count: runs once"); once = true; count = none; cmp.remove(); br.unhook(); br.remove(); m.cut(bottom, head); m.w32(l.p + 0x24, 0); }
                        if (!count.no) { m.hit(count.kind == 7 ? "count: a constant" : "count: a variable"); if (iv.size < 8 && LoptConsistentTypes.of(l, iv) && !over) m.put(m.T(0xdda4), iv.sym.id); } }
                }
            }
        }
        m.w32(l.p + 0x28, count.no ? 0 : m.use(count).p); if (!once) m.w32(l.p + 0x2c, cmp.p); return !once;
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        string leaf(Mem m) { var o = m.tu(m.u32(a.arg[0] + 0x28)); return o.no ? "none" : $"kind {o.kind} type {o.type:x} {(o.kind == 7 ? o.val.ToString() : o.kind == 2 ? $"variable {o.sym.id}" : "")}"; } if (leaf(a) != leaf(b)) yield return $"count: model {leaf(a)}, real {leaf(b)}";
        if ((a.u32(a.arg[0] + 0x2c) == 0) != (b.u32(a.arg[0] + 0x2c) == 0)) yield return "test"; foreach (string s in Counters.sets(a, b, 0xdda4)) yield return s; foreach (string s in Flow.compare(a, b)) yield return s;
        foreach (string s in LoptInsertIVUpdates.free(a, b)) yield return s;
    }
}

/// <summary>LoptConsistentTypes 1019ca10: do all uses of the counter, and of what is calculated from it in the loop, agree about signed and unsigned?</summary>
public static class LoptConsistentTypes {
    public static bool of(Lp l, Tu iv) {
        var m = iv.m; var L = new List<Sy> { iv.sym }; static bool signed(long type) => (type >> 12 & 0x1f) == 1; void join(Sy v) { if (!L.Contains(v)) L.Add(v); }
        for (int i = 0; i < L.Count; i++) {
            foreach (var x in LoptCalcDefUse.cells(m, m.u32(L[i].p + 0x60)).ToList()) {
                if (x.op is 0x510 or 0x516 or 0x52c or 0x52d or 0x52e) {
                    if (x.dst.kind != 2) continue; foreach (var o in x.srcs()) { if (signed(o.type) != signed(x.dst.type)) return false; if (o.kind != 2) continue; if (signed(o.type) != signed(o.sym.type)) return false; join(o.sym); } if (x.op != 0x52e) join(x.dst.sym);
                } else if (x.op == 0x514 && x.src.kind == 2 && x.src.sym == L[i] && signed(x.src.type) != signed(iv.type)) return false;
                if (L.Count > 16) return false;
            }
        }
        return true;
    }
}
