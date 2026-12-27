using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoptBuildAddressModes 10161000: a stepped address the loop optimizer made goes away again when all its uses can calculate it themselves in an address [a + i * 4 + c]</summary>
public sealed class AddressForms(Mem m, Lp l) {
    const long COPY = 0x510, COPYV = 0x511, LOAD = 0x512, ARG = 0x50d, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, LEA = 0x51e, CMP = 0x53d, BASE = 0x4fe, BOTH = 0x4ff, INDEX = 0x501, STACK = 0xddc0, ASIDE = 0xddc4;
    readonly LoptCalc calc = new(m, l); readonly Reduce lists = new(m); readonly Values V = new(m); readonly Tu none = m.tu(0); long entry(Sy v) => m.u32(v.p + 0x1c); long marks(Sy v) => m.u16(v.p + 0x3a); static long mark(Tu x) => x.m.u8(x.p + 0x25); static bool signed(long t) => (t >> 12 & 0x1f) == 1;
    Tu pop(long f) { long c = m.T(f); if (c == 0) return none; m.w32(m.tls + f, m.u32(c)); return m.tu(m.u32(c + 4)); } void push(long f, Tu x) { long c = m.alloc(8); m.w32(c, m.T(f)); m.w32(c + 4, x.p); m.w32(m.tls + f, c); }
    IEnumerable<Tu> uses(Sy v) => LoptCalcDefUse.cells(m, m.u32(v.p + 0x60)); bool into(Sy v) => m.has(m.T(0xde18), v.id); static bool reads(Tu x, Sy v) => x.instr && x.srcs().Any(o => Counters.variable(o) && o.sym == v);
    Tu made(long op, long type, Tu at, params Tu[] src) { var x = Counters.made(V, op, type, at, src); if (V.stale) V.union(); return x; }

    public void all() {
        foreach (long f in new[] { 0xddc0L, 0xddc4, 0xddc8, 0xddcc }) m.w32(m.tls + f, 0); m.w32(m.tls + 0xddd0, 0xffffffff); m.w32(m.tls + 0xddd4, 0xffffffff); calc.clear(); LoptFindCandidates.at(l, 6);
        bool again = false; for (Tu c; !(c = pop(STACK)).no;) again = one(c, again); for (Tu t; !(t = pop(ASIDE)).no;) plain(t); LoptDeadStores.at(l, 1); calc.clear();
    }
    /// <summary>LoptGetRegionConstantValue 101596a0</summary>
    Tu value(Tu k) { if (k.kind is 3 or 4 or 7 or 8) return k; foreach (var x in l.pad.list()) if (x.op == COPY && x.dst.cmp(k) == 0) return x.src.kind is 3 or 4 or 7 or 8 ? x.src : k; return k; }
    /// <summary>LoptGetCanonIV 101a69a0: x = y * f + o</summary>
    bool canonical(Sy x) {
        long e = entry(x); if (m.u32(e + 4) is not (0x539 or 0x53a)) return false; var a = m.tu(m.u32(e + 0xc)); if (!Counters.counter(a) || entry(a.sym) is var g && (g == 0 || m.u32(g + 4) != 0x53b)) return false; var y = m.tu(m.u32(entry(a.sym) + 0xc)); if (!Counters.variable(y) || entry(y.sym) != 0) return false; var f = y.next;
        if (!into(y.sym) || !uses(y.sym).Any() || f is not { kind: 7, val: 1 or 2 or 4 or 8 }) return false; var o = calc.constant(a.next); if (!Counters.variable(o)) return o.kind is 3 or 4 or 7; if (!Ssa.once(o)) return true; var d = o.sym.def; if (d.op != ADD) return false; Tu p = d.src, q = p.next; return p.kind <= 4 && q.kind == 7 || p.kind == 7 && q.kind <= 4;
    }
    /// <summary>one stepped address: can every use take it? Then do it. The answer: is the next candidate the counter this one came from</summary>
    bool one(Tu C, bool again) {
        var x = C.dst.sym; long e = entry(x), op = LoptGenExpression.translate(m.u32(e + 4)); var s = m.tu(m.u32(e + 0xc)); var S = s.sym; var k = value(s.next); bool canon = !(uses(S).Any() && into(S)); if (canon && !canonical(x)) return again; bool isX(Tu o) => Counters.variable(o) && o.sym == x;
        bool ok = true; Tu copy = none, cmp = none; long cmpCell = 0; bool ours = (marks(S) & 1) != 0;
        for (long c = m.u32(x.p + 0x60); c != 0 && ok; c = m.u32(c)) {
            var u = m.tu(m.u32(c + 4)); if (mark(u) == 4) continue;
            if (u.op is COPY or ARG && isX(u.src)) { if (!copy.no || ours || u.dst.kind == 6 && isX(u.dst.index)) ok = false; else copy = u; continue; }
            if (u.op == CMP) {
                if (Counters.stays(u.src.next)) { var W = value(u.src.next); if (W.kind == 7 && k.kind == 7 && foldable(u, W, k, op)) continue; if (op == ADD && W.kind == 3 && k.kind == 3 && W.sym.@base == k.sym.@base) continue; }
                if (isX(u.src)) { if (!cmp.no) { if (again) { shifted(u, x, c); continue; } ok = false; } else if (ours) ok = false; else { cmp = u; cmpCell = c; } continue; }
            }
            if (u.cls is 6 or 7) { ok = false; break; } lea(u, x); foreach (var o in u.srcs().ToList()) if (isX(o)) { if ((o.fl & 0x80) == 0) ok = false; else ok &= fold(u, holder(u, o), o, op, s, k, false); }
        }
        if (ok && !cmp.no && !(!copy.no && cmp.prev == copy && copy.src.cmp(cmp.src) == 0)) { if (!again) ok = false; else { shifted(cmp, x, cmpCell); cmp = none; } }
        if (!ok) { foreach (var u in uses(x).ToList()) if (u.op == LEA) unlea(u); return again; } m.hit("a stepped address goes back into its uses");
        for (long c; (c = m.u32(x.p + 0x60)) != 0;) {
            m.w32(x.p + 0x60, m.u32(c)); var u = m.tu(m.u32(c + 4)); if (mark(u) == 4) { var n = u.next; lists.take(x, 0x5c, n); n.remove(); u.remove(); continue; }
            if (u == copy) { var n = made(op, u.type, u, m.copy(s), m.copy(k)); u.replace(u.src, m.copy(n.dst)); lists.push(S, 0x60, n); push(ASIDE, u); continue; }
            if (u == cmp) { var o = m.copy(copy.dst); u.replace(u.src, o); if (Counters.counter(o)) lists.push(o.sym, 0x60, u); push(ASIDE, u); continue; }
            if (u.op == CMP && isX(u.src)) { var t = m.copy(s); if (signed(u.type) != signed(s.type)) t.type = u.type & 0x1f000 | s.type & 0xfff; compare(u, value(u.src.next), k, op, t); continue; }
            foreach (var o in u.srcs().ToList()) if (isX(o)) fold(u, holder(u, o), o, op, s, k, true); push(ASIDE, u);
        }
        if (!l.pad.list().Any(p => reads(p, x))) { foreach (var o in C.srcs().ToList()) if (Ssa.once(o)) m.unused(o); C.remove(); } if (Counters.variable(k) && ((marks(k.sym) & 2) != 0 || m.has(m.T(0xde1c), k.sym.id))) start(k); if (!canon) return false; push(STACK, start(s)); return true;
    }
    /// <summary>LoptReInitIV 101a62d0, LoptReInitRC 101a6260: the first instruction in front of the loop that names it, or its value calculated there</summary>
    Tu start(Tu s) { foreach (var x in l.pad.list()) if (x.instr && x.srcs().Concat(x.dsts()).Any(o => Counters.variable(o) && o.sym == s.sym)) return x; var end = m.tu(m.T(0xde54)); var t = LoptGenExpression.of(m, m.copy(s), end, s.type, false); return m.ins(COPY, s.type, m.copy(s), end, m.copy(t)); }

    // ---------------------------------------------------------------- into an address
    static Tu holder(Tu u, Tu r) => u.srcs().Concat(u.dsts()).First(o => o.kind is 5 or 6 && (o.@base == r || o.index == r)); static long scale(Tu M) => M.fl & 0xf; static void scale(Tu M, long s) => M.fl = M.fl & ~0xfL | s;
    static long log(long f) => f switch { 1 => 0, 2 => 1, 4 => 2, 8 => 3, _ => -1 };
    /// <summary>LoptFoldIntoAddressMode 101a07c0: does `r = s op k` go into the address M that has r as base or index?</summary>
    bool fold(Tu u, Tu M, Tu r, long op, Tu s, Tu k, bool really) {
        bool number = k.kind == 7, address = k.kind == 3, index = !M.index.no && M.index.sym == r.sym; void leaf(Tu with) { u.replace(r, m.copy(with)); } void use() { if (!uses(s.sym).Any(y => y == u)) lists.push(s.sym, 0x60, u); }
        if (M.op == BASE) {
            if (op == ADD && Counters.variable(k)) { if (!really) return true; leaf(k); var i = m.use(m.copy(s)); i.fl |= 0x80; var last = u.src; while (!last.next.no) last = last.next; last.next = i; M.index = i; M.op = BOTH; scale(M, 0); use(); return true; }
            if (op == ADD && number) { if (really) { leaf(s); M.disp += unchecked((int)k.val); use(); } return true; } if (op == ADD && address) { if (!M.msym.no) return false; if (really) { leaf(s); M.msym = k.sym; use(); } return true; }
            if (op == MUL && number && log(k.val) >= 0) { if (really) { leaf(s); M.index = M.@base; M.@base = none; scale(M, log(k.val)); M.op = INDEX; use(); } return true; } return false;
        }
        if (M.op != BOTH) return false; if (op == ADD && number) { if (really) { leaf(s); M.disp += unchecked((int)(index ? k.val << (int)scale(M) : k.val)); use(); } return true; }
        if (op == ADD && address) { if (!M.msym.no || index && scale(M) != 0) return false; if (really) { leaf(s); M.msym = k.sym; use(); } return true; }
        if (op == MUL && number) { if (!index && scale(M) != 0 || log(k.val << (int)scale(M)) is var g && g < 0) return false; if (really) { long f = log(k.val << (int)scale(M)); if (!index) (M.@base, M.index) = (M.index, M.@base); leaf(s); scale(M, f); use(); } return true; } return false;
    }
    /// <summary>LoptRewriteAddAsLEA 100e82f0, LoptFoldToEa 100e8380: an 8-byte sum with the stepped address is an address itself</summary>
    void lea(Tu t, Sy x) {
        if (t.op != ADD || t.size != 8) return; var r = t.srcs().FirstOrDefault(o => Counters.variable(o) && o.sym == x && (o.fl & 0x80) == 0); if (r is null) return; var o = t.src == r ? r.next : t.src; bool number = o.kind == 7 && o.val == (int)o.val; if (!Counters.variable(o) && o.kind != 3 && !number) return;
        Tu i = m.copy(r), b = m.copy(o); var M = Counters.variable(o) ? m.ea(5, BOTH, t.type, null, b, i, 0, 1) : o.kind == 3 ? m.ea(5, BASE, t.type, o.sym, i, none, 0, 1) : m.ea(5, BASE, t.type, null, i, none, o.val, 1); t.op = LEA; t.drop(r); t.replace(o, M);
    }
    /// <summary>LoptUndoOplea 1019fb70 for one instruction</summary>
    void unlea(Tu t) { var e = calculated(t, t.src); t.replace(t.src, e); t.op = COPY; }

    // ---------------------------------------------------------------- back to plain instructions
    /// <summary>LoptGenAddressModeExpression 1019fbe0: the value of an address, calculated in front of `t`: first symbol + distance, then base + that, index * factor, and the sum of both</summary>
    Tu calculated(Tu t, Tu M) {
        long T = M.op == BASE ? M.@base.type : M.index.type; Tu c = none; void moved(Tu old, Tu to) { if (old.kind != 2) return; for (long z = m.u32(old.sym.p + 0x60); z != 0; z = m.u32(z)) if (m.u32(z + 4) == t.p) { m.w32(z + 4, to.p); return; } }
        Tu calc2(long op, Tu a, Tu b) { var x = made(op, T, t, m.copy(a), m.copy(b)); moved(a, x); moved(b, x); return x.dst; }
        if (!M.msym.no) { c = m.make(3, m.addresses(M.msym), m.T(0xdca0)); c.sym = M.msym; } if (M.disp != 0) { var n = m.num(T, M.disp); if (c.no) c = n; else { var x = made(ADD, T, t, c, n); m.w16(x.dst.sym.p + 0x3a, marks(x.dst.sym) | 2); m.put(m.T(0xdd94), x.dst.sym.id); c = x.dst; } }
        if (M.op == BASE) return m.copy(c.no ? M.@base : calc2(ADD, M.@base, c)); var i = M.index; if (M.op == BOTH) { var b = c.no ? M.@base : calc2(ADD, M.@base, c); if (scale(M) != 0) i = calc2(MUL, i, m.num(T, 1L << (int)scale(M))); return m.copy(calc2(ADD, i, b)); }
        if (scale(M) != 0) i = calc2(MUL, i, m.num(T, 1L << (int)scale(M))); return m.copy(c.no ? i : calc2(ADD, i, c));
    }
    void plain(Tu t) {
        bool address(Tu M) => !M.no && M.kind == 6 && (!M.@base.no && Counters.counter(M.@base) || !M.index.no && Counters.counter(M.index)); void simple(Tu M) {
            var e = calculated(t, M); foreach (var r in new[] { M.@base, M.index }) if (!r.no) t.drop(r); e.fl |= 0xc0; e.next = none; M.op = BASE; M.@base = e; M.index = none; M.msym = m.sy(0); M.disp = 0; scale(M, 0); var last = t.src; if (last.no) t.src = e; else { while (!last.next.no) last = last.next; last.next = e; }
        }
        if (t.op is ARG or COPY or COPYV) { if (address(t.dst)) simple(t.dst); if (address(t.src)) simple(t.src); } else if (t.op is LOAD or CMP) { if (address(t.src)) simple(t.src); } else if (t.op == LEA) unlea(t); else throw new Exception($"LoptBuildAddressModes: assertion, {t.op:x}"); new Sweep(m).rehash(t, false, false, false, false);
    }

    // ---------------------------------------------------------------- comparisons
    long condition(Tu cmp) { var u = cmp.user(); return u.kind == 0x11 ? u.cc & 0x1f : m.u8(u.p + 0x3c); }
    /// <summary>LoptCompareFoldable 101b1760: may `s op k cond W` be asked as `s cond W'`?</summary>
    bool foldable(Tu u, Tu W, Tu k, long op) {
        long cond = condition(u); bool order = cond is >= 3 and <= 6; if (!signed(u.type) && signed(u.src.type) && order) return false; if (op == MUL) return W.val % k.val == 0 || order; if (op != ADD) return false; if (!order) return true;
        long d = Expr.fix(W.type, unchecked(W.val - k.val)); bool less(long a, long b) => signed(W.type) ? a < b : unchecked((ulong)a < (ulong)b); return k.val <= 0 ? less(W.val, d) : less(d, W.val);
    }
    /// <summary>LoptCompareFold 101af1d0</summary>
    void compare(Tu u, Tu W, Tu k, long op, Tu s) {
        long n(Tu o) => o.kind == 3 ? o.sym.off : o.val; long v; if (op == ADD) v = unchecked(n(W) - n(k)); else { v = n(W) / n(k); if (n(W) % n(k) != 0) { long cond = condition(u); bool minus = (n(W) < 0) != (n(k) < 0); if (cond is >= 3 and <= 5) { if (minus) v--; } else if (!minus && v > 0) v++; } }
        var old = u.src.next; u.replace(old, m.num(old.type, Expr.fix(old.type, v))); u.replace(u.src, s); u.type = s.type & 0x1f000 | u.type & 0xfff; if (!uses(s.sym).Any(y => y == u)) lists.push(s.sym, 0x60, u);
    }
    /// <summary>LoptRewriteUnfoldableCmp 101c2e60: the compared value becomes a sum with 0, which can be an address</summary>
    void shifted(Tu u, Sy x, long cell) { var n = made(ADD, u.src.type, u, m.copy(u.src), m.num(0x2004, 0)); u.replace(u.src, m.copy(n.dst)); m.w32(cell + 4, n.p); lea(n, x); }
}

public static class LoptBuildAddressModes {
    public static void run(Mem m) => new AddressForms(m, new Lp(m, m.arg[0])).all();
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}
