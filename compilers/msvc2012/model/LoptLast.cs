using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoptHoistFinalValues 10157220: the value a counter has behind the loop is calculated in front of it: start + passes * step</summary>
public static class LoptHoistFinalValues {
    const long COPY = 0x510, ADD = 0x52c, MUL = 0x52e;
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; if (m.u32(l.p + 0x28) == 0) return; foreach (long f in new[] { 0xddc0L, 0xddc4, 0xddc8, 0xddcc }) m.w32(m.tls + f, 0); m.w32(m.tls + 0xddd0, 0xffffffff); m.w32(m.tls + 0xddd4, 0xffffffff); var end = l.pad.end; m.w32(m.tls + 0xde54, end.p);
        var cmp = m.tu(m.u32(l.p + 0x2c)); var V = new Values(m); var calc = new LoptCalc(m, l); static long mark(Tu x) => x.m.u8(x.p + 0x25); bool any = false; var C = m.members(m.T(0xdd8c)).ToHashSet(); bool live(Sy v) => Counters.parts(v).Any(y => Counters.overlap(y, v) && m.has(m.T(0xde20), y.id));
        foreach (var s in m.symbols().Where(s => s.cls != 0x10 && C.Contains(s.id)).OrderBy(s => s.id).ToList()) {
            var D = LoptCalcDefUse.cells(m, m.u32(s.p + 0x5c)).Take(2).ToList(); var U = LoptCalcDefUse.cells(m, m.u32(s.p + 0x60)).Take(3).ToList(); if (D.Count != 1 || U.Count == 0 || U.Count > 2) continue; var d = D[0]; if (d.op != COPY || mark(d) != 4 || !live(s) || !calc.dominates(d, cmp)) continue;
            var u = U.FirstOrDefault(x => mark(x) == 4 && x.op == ADD); if (u is null || U.Count == 2 && !U.Contains(cmp) || U.Count == 1 && s.id == m.T(0xdd88)) continue; m.hit("a final value is calculated in front of the loop, " + U.Count);
            long T = d.type; Tu me() => V.leaf(s, T); var c = passes(l, T, V); var k = m.copy(u.src.next); calc.retype(k, T); var p = m.tmp(MUL, T, end, m.copy(c), k); var a = m.tmp(ADD, T, end, me(), m.copy(p.dst)); var z = m.ins(COPY, T, me(), end, m.copy(a.dst)); any = true;
            if (U.Count == 2) { m.w32(m.tls + 0xddfc, z.p); continue; } if (Ssa.once(d.src)) { var v = d.src.sym; m.defines(v, m.tu(0)); foreach (var o in new[] { d.src, u.dst }) { o.kind = 2; o.op = 0x4fc; } } d.remove(); m.w8(u.p + 0x25, 0); u.cut(); u.before(end);
        }
        if (any) LoptOptimizeLandingPadPhase1.at(l);
    }
    /// <summary>LoptConvertLoopCount 10157670: the number of passes in the type of the counter. To a type that is not wider no instruction is made, the variable is read with that type (RdrAddCvts 10149ae0)</summary>
    public static Tu passes(Lp l, long T, Values V) { var m = l.m; long U = m.T(0xde00); return fitted(m, V.leaf(LoptCountedLoop.temporary(l, U, V), U), T, l.pad.end); }
    /// <summary>RdrAddCvts 10149ae0 for whole numbers and addresses: `a` in the type T</summary>
    public static Tu fitted(Mem m, Tu a, long T, Tu at) {
        if (a.type == T) return a; if (a.kind == 7) return m.num(T, a.val); long s = T & 0xfff; if (s == a.size || s < a.size && m.T(0xdcd8) == 0) { a = m.copy(a); m.recast(a, T); return a; } return m.tmp(0x514, T, at, m.copy(a)).dst;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}

/// <summary>LoptSaveSubsumeInductionVariableInfo 10159710: the steps of the counters are kept in a list of the loop (+0x30), for the loop around it</summary>
public static class LoptSaveSubsumeInductionVariableInfo {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; if (m.u32(l.p + 0x28) == 0) return; var cmp = m.tu(m.u32(l.p + 0x2c)); var calc = new LoptCalc(m, l); static long mark(Tu x) => x.m.u8(x.p + 0x25);
        foreach (var x in l.pad.list()) {
            if (x.op != 0x510 || !Counters.counter(x.dst) || LoptCalcDefUse.cells(m, m.u32(x.dst.sym.p + 0x5c)).Take(2).ToList() is not { Count: 1 } D || mark(D[0]) != 4) continue; var P = D[0].prev; if (P.op is not (0x52c or 0x52d) || mark(P) != 4 || !calc.dominates(P, cmp)) continue;
            var c = new Expr(m).clone(P); var k = c.src.next; var v = k.kind is 3 or 4 or 7 or 8 ? k : l.pad.list().FirstOrDefault(y => y.op == 0x510 && y.dst.cmp(k) == 0)?.src is { kind: 3 or 4 or 7 or 8 } n ? n : k; if (v != k) c.replace(k, m.copy(v)); long z = m.alloc(8); m.w32(z, m.u32(l.p + 0x30)); m.w32(z + 4, c.p); m.w32(l.p + 0x30, z);
        }
    }
    static string row(Mem m, long l) => string.Join(" ", LoptCalcDefUse.cells(m, m.u32(l + 0x30)).Take(100).Select(x => $"{x.op:x}:{x.src.sym.id},{(x.src.next.kind == 7 ? "#" + x.src.next.val : "k" + x.src.next.kind)}"));
    public static IEnumerable<string> check(Mem a, Mem b) { if (row(a, a.arg[0]) != row(b, a.arg[0])) yield return $"steps: model {row(a, a.arg[0])}, real {row(b, a.arg[0])}"; }
}

/// <summary>LoptRemoveEmptyLoop 101844c0: a loop that does nothing but step its counters goes away</summary>
public static class LoptRemoveEmptyLoop {
    const long COPY = 0x510, CMP = 0x53d;
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static bool at(Lp l) {
        var m = l.m; if (!m.members(m.T(0xdd8c)).Any()) return false; static long mark(Tu x) => x.m.u8(x.p + 0x25); bool live(Tu o) => Counters.variable(o) && Counters.parts(o.sym).Any(y => Counters.overlap(y, o.sym) && m.has(m.T(0xde20), y.id)); var kept = m.tu(m.T(0xddfc)); var list = GoptUpdateDataFlow.body(l).SelectMany(b => b.list()).Where(x => x.instr).ToList(); int i = 0; bool empty = true;
        for (; i < list.Count && mark(list[i]) is 1 or 2 or 4 or 0x12; i++) { var x = list[i]; if (x.dst.no || !live(x.dst)) continue; if (kept.no) return false; if (x.op != COPY || x.dst.cmp(kept.dst) != 0) { empty = false; break; } }
        if (empty && i < list.Count && list[i] is var c && c.op == CMP && Counters.counter(c.src) && Counters.stays(c.src.next)) {
            var br = list[^1]; empty = br.kind == 0x11 && m.blockOf(br) == l.tail && c.user() == br && m.blockOf(c) is var B && list.Skip(i + 1).Take(list.Count - i - 2).All(x => mark(x) == 4 && !live(x.dst));
            if (empty) {
                m.hit("an empty loop goes"); foreach (var a in l.tail.to().ToList()) if (a.to == l.head) a.remove(); var v = c.src.sym; foreach (long f in new[] { 0x60L, 0x5c }) if (LoptCalcDefUse.cells(m, m.u32(v.p + f)).FirstOrDefault(y => y != c) is { } y) y.remove(); c.remove(); br.unhook(); br.remove(); m.w8(m.tls + 0xde50, 1);
                foreach (var x in l.tail.next.list()) if (mark(x) == 1 && Counters.variable(x.dst) && x.dst.sym == v) m.w8(x.p + 0x25, 0); foreach (long f in new[] { 0x28L, 0x2c, 0x30 }) m.w32(l.p + f, 0); foreach (var x in l.head.list()) if (x.kind == 0x1a) { long n = m.u32(x.p + 0x2c); m.w16(n + 0x47, m.u16(n + 0x47) & ~4L); break; } return true;
            }
        }
        if (!kept.no) { foreach (var o in kept.srcs().ToList()) if (Ssa.once(o)) m.unused(o); kept.remove(); } return false;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}

/// <summary>LoptTerm 1015bed0 with HshRemoveInductionVariables 1015c000: what the loop optimizer knew about the loop is forgotten; the variables it made stay as ordinary variables without a value</summary>
public static class LoptTerm {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; for (long i = 0; i < 101; i++) for (long at = m.tls + 0xe0f0 + i * 4, e = m.u32(at); e != 0; e = m.u32(at)) { if (m.u32(e + 4) is >= 0x539 and <= 0x53c) { m.w32(at, m.u32(e)); var v = owner(m, e); if (!v.no) { m.w32(v.p + 0x1c, 0); unread(m, v); } } else at = e; }
        var by = m.symbols().Where(s => s.cls != 0x10).ToDictionary(s => s.id); foreach (long n in m.members(m.T(0xdd94))) if (by.TryGetValue(n, out var s)) m.w16(s.p + 0x3a, m.u16(s.p + 0x3a) & ~6L); foreach (long n in m.members(m.T(0xdd8c))) if (by.TryGetValue(n, out var s)) { m.w32(s.p + 0x5c, 0); m.w32(s.p + 0x60, 0); }
        foreach (long f in new[] { 0xdd8cL, 0xdda4, 0xdd94, 0xdd98, 0xddac, 0xddb8, 0xdd9c, 0xdda0, 0xdda8, 0xddb0, 0xddb4, 0xddbc, 0xdd90 }) m.fill(m.T(f), []); m.w32(m.tls + 0xde70, 0xffffffff); m.w32(m.tls + 0xddf8, 0); m.w8(m.tls + 0xdde0, 0);
    }
    static Sy owner(Mem m, long e) => m.symbols().FirstOrDefault(s => s.cls != 0x10 && m.u32(s.p + 0x1c) == e) is { } v ? v : m.sy(0);
    /// <summary>the cells of what it was calculated from leave the lists of their operands (+0x3c)</summary>
    static void unread(Mem m, Sy v) { for (long c = m.u32(v.p + 0x40); c != 0; c = m.u32(c + 4)) { long x = m.u32(c + 0xc); for (long at = x + 0x3c, z = m.u32(at); z != 0; at = z, z = m.u32(z)) if (z == c) { m.w32(at, m.u32(c)); break; } } m.w32(v.p + 0x40, 0); }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b).Concat(Counters.sets(a, b, 0xdd8c, 0xdda4, 0xdd94, 0xdd98, 0xdd9c, 0xdda0, 0xddb0, 0xddb4));
}

/// <summary>LoptBlockMoveInit 10158ea0: a loop that only fills or copies a block gives the block to one intrinsic in front of it (0xad fill, 0xac move). An intrinsic an inner loop has become goes the same way out of the loop around it</summary>
public static class LoptBlockMoveInit {
    const long COPY = 0x510, ADD = 0x52c, LOAD = 0x512, ARGUMENT = 0x50d, OBJECT = 0x524, MOVE = 0xac, FILL = 0xad;
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; if (m.u32(l.p + 0x28) == 0) return; foreach (long f in new[] { 0xddc0L, 0xddc4, 0xddc8, 0xddcc }) m.w32(m.tls + f, 0); m.w32(m.tls + 0xddd0, 0xffffffff); m.w32(m.tls + 0xddd4, 0xffffffff); LoptFindCandidates.at(l, 3); long ax = 1, ay = 1;
        while (m.T(0xddc0) is var c && c != 0) { m.w32(m.tls + 0xddc0, m.u32(c)); var x = m.tu(m.u32(c + 4)); m.line = x.line; if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(m.func + 0x48)); block(l, x, ref ax, ref ay); }
    }
    /// <summary>LoptFindIncrementAddSub 10157b10: the calculation of the one step of the counter</summary>
    static Tu step(Mem m, Sy v) { var D = LoptCalcDefUse.cells(m, m.u32(v.p + 0x5c)).Take(2).ToList(); if (D.Count != 1 || D[0].op != COPY) return m.tu(0); var P = D[0].prev; return P.op is ADD or 0x52d && P.dst.cmp(D[0].src) == 0 && D[0].dst.cmp(P.src) == 0 ? P : m.tu(0); }
    /// <summary>LoptGetRegionConstantValue 101596a0: the constant the block in front of the loop has put into the variable `k`</summary>
    static Tu value(Lp l, Tu k) => k.kind is 7 or 8 ? k : l.pad.list().FirstOrDefault(y => y.op == COPY && y.dst.cmp(k) == 0)?.src is { kind: 7 or 8 } n ? n : k;
    /// <summary>LoptGetArg 101ad850: what the argument number `k` of an intrinsic is made from; LoptFindSymSet 101b0c80: the alias set in a row of operands</summary>
    public static Tu arg(Tu x, int k) => x.srcs().ElementAt(k - 1).sym.def.src;
    public static Tu set(IEnumerable<Tu> row) => row.First(a => a.kind == 0xb);
    static void block(Lp l, Tu C, ref long ax, ref long ay) {
        var m = l.m; var calc = new LoptCalc(m, l); var none = m.tu(0); bool all(Bl b) => GoptCalcLoopDataFlow.exits(l).All(e => e.under(b)); if (!all(m.blockOf(C))) return;
        Tu X, Y = none, L = none, to, from, what = none; long T, size, sx, sy, over = 0, vol = 0, other; bool copy = C.op == COPY, fill; static long log(long n) { long k = 0; while ((n >>= 1) != 0) k++; return k + 1; }
        if (copy) {
            X = C.dst; to = from = X.@base; T = other = X.type; size = T & 0xfff; sx = sy = X.aset; ax = m.u8(X.p + 0x3c); if (step(m, to.sym).no) return;
            if (fill = Counters.stays(C.src)) what = C.src; else { if (C.cls is 6 or 7) Y = C.src; else { L = C.prev; Y = L.src; } from = Y.@base; other = Y.type; sy = Y.aset; ay = m.u8(Y.p + 0x3c); }
        } else {
            var S = C.srcs().ToList(); to = from = arg(C, 1); fill = m.u16(C.p + 0x48) == FILL; var n = value(l, arg(C, 3)); var t = S.First(a => a.kind == 7); T = m.u32(t.p + 0x28); vol = t.fl >> 13 & 1; if (n.kind != 7) return; size = n.val; X = set(C.dsts()); sx = sy = m.u32(X.p + 0x24); over = m.u8(C.p + 0x4a);
            bool made(int k) => k + 1 < S.Count && S[k].kind is 1 or 2 && !S[k].sym.def.no; if (made(3)) ax = log(m.u32(arg(C, 4).p + 0x28)); other = to.type; if (step(m, to.sym).no) return;
            if (fill) what = arg(C, 2); else { from = arg(C, 2); Y = set(S); sy = m.u32(Y.p + 0x24); if (made(4)) ay = log(m.u32(arg(C, 5).p + 0x28)); other = from.type; }
        }
        var p = step(m, to.sym); var q = step(m, from.sym); if (q.no || !Leaves.compatible(m, copy ? T : to.type, other)) return; Tu a = value(l, p.src.next), b = value(l, q.src.next); var B = m.blockOf(p);
        if (a.cmp(b) != 0 || p.op != q.op || B != m.blockOf(q) || a.kind != 7 || !all(B) || !calc.dominates(C, p) || !calc.dominates(C, q) || touched(l, X, Y, C, ref over) || Math.Abs(a.val) != size || p.op != ADD || a.val <= 0) return;
        m.hit((copy ? "a loop" : "an intrinsic of an inner loop") + (fill ? " becomes a fill" : " becomes a move")); var end = l.pad.end; var N = make(l, to, sx, ax, fill ? what : from, sy, ay, T, vol, length(l, size), end, fill); m.w8(N.p + 0x4a, over); var R = new Reduce(m);
        if (copy) { if (!L.no) { R.take(from.sym, 0x60, L); L.cut(); } R.take(to.sym, 0x60, C); }
        else { var D = C.srcs().Take(3).Select(o => o.sym.def).ToList(); D[2].cut(); if (!fill) R.take(from.sym, 0x60, D[1]); D[1].cut(); R.take(to.sym, 0x60, D[0]); D[0].cut(); }
        C.cut();
    }
    /// <summary>LoptCalcBlockLength 10157cc0: passes * size, always unsigned 8 bytes</summary>
    static Tu length(Lp l, long size) {
        var m = l.m; long U = m.T(0xde00), I = m.glob(0x103e7904); var n = m.tu(m.u32(l.p + 0x28)); if (n.kind == 7) return m.num(U, unchecked(n.val * size)); var c = LoptHoistFinalValues.passes(l, U, new Values(m)); bool two = size > 0 && (size & size - 1) == 0; long k = 0; while (two && 1L << (int)k != size) k++;
        return m.tmp(two ? 0x530 : 0x52e, U, l.pad.end, m.copy(c), m.num(I, two ? k : size)).dst;
    }
    /// <summary>LoptGenerateBlockMoveInit 10157e20: the arguments in the order alignments, length, value or source, destination, and the intrinsic. LoptAppendBlockMoveInitType 10157dd0: its last constant is the type of one element</summary>
    static Tu make(Lp l, Tu to, long sx, long ax, Tu from, long sy, long ay, long T, long vol, Tu len, Tu at, bool fill) {
        var m = l.m; long P = m.T(0xdca0), V = fill ? T : P, I = m.glob(0x103e7908); Tu fit(Tu a, long type) => LoptHoistFinalValues.fitted(m, a, type, at); Tu arg(Tu a, Tu where) => m.tmp(ARGUMENT, a.type, where, m.copy(a)); len = fit(len, m.T(0xde00)); from = fit(from, V); to = fit(to, P); var n = arg(len, at); Tu s;
        if ((V >> 12 & 0x1f) is 6 or 7) { var t = m.temp(V); var r = m.reg(V, t); m.w32(r.p + 0x28, t.p); s = m.make(0xd, OBJECT, V); s.bd = 1; s.dst = m.use(r); s.src = m.use(m.copy(from)); s.line = m.line; s.before(at); t.def = s; } else s = arg(from, at);
        var d = arg(to, at); var N = m.make(0x12, 0x553, I); N.bd = 1; m.w16(N.p + 0x48, fill ? FILL : MOVE); N.line = m.line; foreach (var o in new[] { d, s, n }) N.append(m.copy(o.dst)); N.before(at); var x = arg(m.num(I, 1L << (int)(ax - 1)), n); N.append(m.copy(x.dst));
        Tu alias(long k) { var y = m.make(0xb, 0x50c, m.glob(0x103f3874)); m.w32(y.p + 0x24, k); foreach (long f in new[] { 0xec00L, 0xebf8 }) if (m.T(f) != 0) m.put(m.T(f), k); return y; }
        if (!fill) { var y = arg(m.num(I, 1L << (int)(ay - 1)), x); N.append(m.copy(y.dst)); var z = m.use(alias(sy)); var last = N.srcs().Last(); last.next = z; } N.dst = m.use(alias(sx)); var k = N.append(m.num(I, T)); if (vol != 0) k.fl |= 0x2000; return N;
    }
    /// <summary>LoptCheckBlockMoveInitInterf 10158520. The parts of one object are not told apart here (TLS+0xec7c), only the source of a move is looked at both ways: when the parts alone keep it off the destination, the move is marked "may overlap"</summary>
    static bool touched(Lp l, Tu X, Tu Y, Tu C, ref long over) {
        var m = l.m; long parts = m.u8(m.tls + 0xec7c); void apart(long v) => m.w8(m.tls + 0xec7c, v); apart(0);
        try {
            foreach (var x in GoptUpdateDataFlow.body(l).SelectMany(b => b.list()).Where(x => x.instr)) {
                foreach (var o in x.srcs()) {
                    if (!Y.no && o == Y && o.kind == 6) { if (o.meets(X)) over = 1; apart(parts); if (o.meets(X)) return true; apart(0); } else if (o.meets(X)) return true;
                    if (!Y.no && x != C && o.kind is 1 or 2 && m.u32(o.sym.p + 0x1c) is var e && e != 0 && m.u32(e + 4) == LOAD && o.meets(C.src)) return true;
                }
                if (x != C) foreach (var o in x.dsts()) if (o.meets(X) || !Y.no && o.meets(Y)) return true;
            }
            return false;
        } finally { apart(parts); }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}

/// <summary>LoptSubsumeInductionVariables 1015b9e0: `row += 40` behind an inner loop of 10 steps of 4 becomes `row = x`, the pointer the inner loop has moved</summary>
public static class LoptSubsumeInductionVariables {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; if (l.child.no) return; var lists = new Reduce(m); Tu value(Tu k) => k.kind == 7 ? k : l.pad.list().FirstOrDefault(y => y.op == 0x510 && y.dst.cmp(k) == 0)?.src is { kind: 7 } n ? n : k;
        foreach (var c in l.child.row()) {
            if (m.u32(c.p + 0x30) == 0) continue; m.w32(m.tls + 0xddc0, 0); LoptFindCandidates.at(c, 5); var count = m.tu(m.u32(c.p + 0x28));
            while (m.T(0xddc0) is var z && z != 0) {
                m.w32(m.tls + 0xddc0, m.u32(z)); var x = m.tu(m.u32(z + 4)); var y = x.src.sym; var P = LoptFindCandidates.noted(c, x.dst); var d = LoptCalcDefUse.cells(m, m.u32(y.p + 0x5c)).First(); var Q = d.prev; if (d.op != 0x510 || Q.op != P.op || Q.dst.cmp(d.src) != 0 || d.dst.cmp(Q.src) != 0) continue;
                Tu a = P.src.next, b = value(Q.src.next); if (a.kind != 7 || b.kind != 7 || count.no || count.kind != 7 || unchecked(count.val * a.val) != b.val) continue; m.hit("the outer step is what the inner loop has moved"); d.replace(d.src, m.copy(x.dst)); lists.take(y, 0x60, Q); Q.remove(); new Sweep(m).rehash(d, false, false, false, false);
            }
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}

/// <summary>LoptCleanUpLoop 10102030: constants go back from variables into the loop, the marks of the steps go, values are entered again</summary>
public static class LoptCleanUpLoop {
    const long COPY = 0x510, CMP = 0x53d;
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; guard(l); if (!m.members(m.T(0xdd8c)).Any()) return; var S = new Sweep(m) { running = [] }; long set = m.emptySet(9); m.w32(m.tls + 0xde08, set);
        foreach (var x in l.pad.list().ToList()) if (x.op == COPY && Counters.stays(x.dst)) { if (x.src.kind == 7) S.follow(x); else m.put(m.u32(l.p + 0x34), x.dst.sym.id); } var body = GoptUpdateDataFlow.body(l).ToList();
        foreach (var x in body.SelectMany(b => b.list()).ToList()) if (x.instr) S.end(x); foreach (var b in body) { foreach (var x in b.list().ToList()) if (x.instr) S.copies(x); m.w32(m.tls + 0xde44, 0); } var V = new Values(m);
        foreach (var x in body.SelectMany(b => b.list()).ToList()) {
            if (x.op == COPY && Counters.variable(x.dst) && Counters.variable(x.src) && (m.u8(x.src.sym.p + 0x3a) & 1) != 0) { var d = x.dst.sym; if ((m.u8(d.p + 0x3a) & 1) != 0) d.bb |= 4; else if (m.u32(d.p + 0x1c) != 0) { V.reads(x.src.sym, d); if (V.stale) V.union(); } }
            if (m.u8(x.p + 0x25) == 4) { S.rehash(x, true, false, false, false); m.w8(x.p + 0x25, 0); } else if (x.op == COPY && m.u32(x.p + 0x2c) == 0) S.rehash(x, true, false, false, false);
        }
    }
    /// <summary>a 64-bit constant in the test in front of the loop is read from the variable that holds it for the loop's own test</summary>
    static void guard(Lp l) {
        var m = l.m; Tu test(Bl b) { var x = b.end.prev; if (x.kind != 0x11 || m.u32(x.p + 0x3c) == 0 && x.op != 0x54d || x.src.no || !Ssa.once(x.src.next)) return m.tu(0); var c = x.src.next.sym.def; return c.op == CMP ? c : m.tu(0); }
        if (l.before.no || (l.before.end.prev.bd & 8) != 0) return; Tu G = test(l.before), H = test(l.tail); if (G.no || H.no || !Leaves.compatible(m, G.type, 0x1008)) return; var by = m.symbols().Where(s => s.cls != 0x10).ToDictionary(s => s.id);
        foreach (var o in G.srcs().ToList()) if (o.kind == 7 && o.val != 0) foreach (long n in m.members(m.u32(l.before.p + 0x54))) {
            long e = by.TryGetValue(n, out var A) ? m.u32(A.p + 0x1c) : 0; if (e == 0 || m.u32(e + 4) != COPY) continue; var y = m.tu(m.u32(e + 0xc)); if (!Counters.variable(y) || y.next.kind != 7 || y.next.val != o.val || !m.has(m.T(0xde18), y.sym.id) || !H.srcs().Any(h => Counters.variable(h) && h.sym == y.sym)) continue;
            m.hit("the guard reads the loop's variable"); var r = m.copy(y); G.replace(o, r); r.bd |= 8; new Sweep(m).rehash(G, false, false, false, false); return;
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b);
}
