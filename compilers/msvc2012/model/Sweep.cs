namespace model;

/// <summary>GoptOptimizeBlock 1005a0d0: one block of a sweep. It walks the list once with the set of values that are known at each place, puts known values in the place of operands, calculates, leaves out what is known already and notes what every
/// instruction makes and ends. Sweep 1 (TLS+0xde59) passes values on and shares comparisons only, sweep 2 (TLS+0xde58) shares everything</summary>
public static class GoptOptimizeBlock {
    public static void run(Mem m) => new Sweep(m).block(new(m, m.arg[0]));
    public static IEnumerable<string> check(Mem a, Mem b) => Sweep.compare(a, b).Concat(Values.check(a, b)).Concat(Flow.compare(a, b));
}

/// <summary>On a variable of the table: +0x18 0 (one with a definition link is no value), +0x44 the copies into it, +0x48 what ends when it is written, +0x4c the copies and facts that name it, +0x50 the number of the instruction that ended it last.
/// `avail` (T+0xde08) holds the numbers of the values that are known here, `touched` (T+0xde0c) what was ended in the block, `reach` (T+0xde10, sweep 2) the copies that may have been the last ones to set a variable</summary>
public sealed class Sweep {
    const long PLACE = 0x4fe, ARGUMENT = 0x50d, COPY = 0x510, LOAD = 0x512, CONVERT = 0x514, KEPT = 0x51a, STRUCT = 0x524, ADD = 0x52c, SUB = 0x52d, DIV = 0x534, MOD = 0x535, COMPARE = 0x53d, BIT = 0x53e, EQ = 0x53f, GE = 0x544, CALL = 0x545, SWITCH = 0x550, SELECT = 0x552;
    /// <summary>the byte at +0x25 of an instruction: made for the sweep (a copy, a fact), too cheap to be shared, ends what a variable of the source ends, never looked at</summary>
    const long ARTIFICIAL = 1, FACT = 2, CHEAP = 3, SOURCE = 0xe, ASIDE = 0x12;
    /// <summary>on a variable at +0x3a: 1 induction variable; on a copy of the table at +0x3b: made by the sweep itself</summary>
    const long INDUCTION = 1, HELPER = 1;
    readonly Mem m; readonly Values V; readonly ConstFold folder; readonly Tu none; readonly bool second, first;
    HashSet<long> avail = [], reach = []; HashSet<long>? touched; long stamp; Bl b;

    public Sweep(Mem m) {
        this.m = m; V = new(m); folder = new(m); none = m.tu(0); b = new(m, 0); second = flag(0xde58) != 0; first = flag(0xde59) != 0; stamp = m.T(0xde4c);
        if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code");
    }
    long flag(long off) => m.u8(m.tls + off); static long K(long t) => t >> 12 & 0x1f; static bool whole(long t) => K(t) is >= 1 and <= 4; static bool obj(long t) => K(t) is 6 or 7;
    static bool variable(Tu a) => a.kind is 1 or 2; static bool single(Tu a) => variable(a) && !a.sym.def.no; static bool constant(Tu a) => a.kind is 7 or 8;
    long mark(Tu x) => m.u8(x.p + 0x25); long entry(Sy v) => m.u32(v.p + 0x1c); long made(Sy v) => m.u32(entry(v) + 4); long marks(Sy v) => m.u8(v.p + 0x3a);
    /// <summary>GoptIsSymAvail 10156d20</summary>
    bool known(Sy v) => v.def.no && avail.Contains(v.id);
    /// <summary>a list of cells, read before anything is put in front of it</summary>
    List<Sy> cells(long head, long who) { var L = new List<Sy>(); for (long c = head; c != 0; c = m.u32(c)) L.Add(m.sy(m.u32(c + who))); return L; }
    List<Sy> readers(Sy v) => cells(m.u32(v.p + 0x3c), 8); List<Sy> copiesInto(Sy v) => cells(m.u32(v.p + 0x44), 4);
    static bool overlap(Sy a, Sy b) => a.off < b.off + b.size && b.off < a.off + a.size;
    IEnumerable<Sy> parts(Sy v) { for (var y = v.@base; !y.no; y = y.part) if (y != v && overlap(y, v)) yield return y; }
    /// <summary>a nameless local variable of the front end</summary>
    bool nameless(Sy v) { long f = m.u32(v.@base.p + 4); return f != 0 && m.u8(f + 0x34) == 1 && (m.u8(f + 0x3f) >> 1 & 7) == 1 && m.u32(f + 4) == 0; }

    // ---------------------------------------------------------------- the walk
    public void block(Bl at) {
        b = at; if (b.dead) return; long set(long o) => m.u32(b.p + o); HashSet<long> of(long s) => [.. m.members(s)];
        var P = b.from().Select(w => w.from).ToList();
        if (P.Count > 0 && (b.fl & 0x100000) == 0) {
            var A = of(m.u32(P[0].p + 0x54)); var R = of(m.u32(P[0].p + 0x68)); foreach (var p in P.Skip(1)) { A.IntersectWith(m.members(m.u32(p.p + 0x54))); R.UnionWith(m.members(m.u32(p.p + 0x68))); } m.fill(set(0x50), A); m.fill(set(0x64), R);
        }
        avail = of(set(0x50)); reach = of(set(0x64)); touched = of(set(0x4c)); m.w32(m.tls + 0xde08, set(0x54)); m.w32(m.tls + 0xde10, set(0x68)); m.w32(m.tls + 0xde0c, set(0x4c));
        void store() { m.fill(set(0x54), avail); m.fill(set(0x68), reach); m.fill(set(0x4c), touched!); if (V.stale) V.union(); }
        bool seen = false;
        for (var x = b.first.next; !x.no && x != b.end; x = folder.next) {
            folder.next = x.next; if (!x.instr) continue; m.line = x.line; seen |= x.kind == 0xc; instruction(x); if (b.dead) { m.hit("the block itself is gone"); m.w8(m.tls + 0xde50, 1); store(); return; }
        }
        store(); if (flag(0xde5d) != 0) { new SameTest(m, this).look(b); if (V.stale) V.union(); } if (flag(0xde5e) != 0) returns();
        if (seen) { var x = b.first.next; while (!x.no && x.kind is not (0xc or 0x19)) x = x.next; if (x.no || x.kind == 0x19) { m.hit("nothing left in the block"); m.w8(m.tls + 0xde50, 1); } } m.w32(m.tls + 0xde0c, 0);
    }
    /// <summary>GoptOptimizeInstr 1005a7a0</summary>
    void instruction(Tu x) {
        bool sharing() => second || first && x.op == COMPARE; bool listed() => m.T(0xde44) is var c && c != 0 && m.u32(c + 4) == x.p;
        if (sharing()) { x = shared(x); if (x.no) return; names(x); }
        if (x.op == COMPARE) { x = folder.fold(x, b); if (x.no) return; enter(x); if (!second && flag(0xdde0) == 0) range(x); }
        if (copies(x) || listed()) {
            if (listed()) m.w32(m.tls + 0xde44, m.u32(m.T(0xde44))); x = folder.fold(x, b); if (x.no) return; enter(x, join: flag(0xde60) != 0); if (sharing()) { x = shared(x); if (x.no) return; }
        }
        if (x.op == SWITCH) { x = folder.fold(x, b); if (x.no) return; enter(x); }
        if (number(x)) enter(x); update(x, false);
    }
    /// <summary>two reads of one address with different alias numbers are different places. A place that is not known takes the number of a known one with the same address and size, unless that one may be changed by many more (31 values) than its own</summary>
    bool number(Tu x) {
        bool changed = false; long tied(long n) => m.members(m.u32(m.T(0xe298) + n * 4)).Count();
        foreach (var a in x.dsts().Concat(x.srcs()).Where(a => a.kind == 6).ToList()) {
            if (avail.Contains(a.sym.id) || !m.places().TryGetValue(a.@base.sym.id, out var S)) continue;
            foreach (long n in S.Order()) {
                if (!avail.Contains(n)) continue; var M = m.symbols().First(v => v.id == n && v.cls != 0x10); long e = entry(M), other = m.u32(m.tu(m.u32(e + 0xc)).next.p + 0x28);
                if (((m.u32(e + 8) ^ a.type) & 0xfff) != 0 || tied(other) - tied(a.aset) >= 0x1f) continue; m.hit("the number of a known place"); a.aset = other; changed = true; break;
            }
        }
        return changed;
    }

    // ---------------------------------------------------------------- sharing
    /// <summary>GoptCommonSubExpression 101565b0: what is known already is not calculated again</summary>
    Tu shared(Tu x) {
        if (x.cls == 5 && !Num.allowed(m, 0xd)) return x; var d = x.dst;
        if (x.op == COPY) {
            var s = x.src; if (d.kind != 6 || !variable(s) || entry(s.sym) == 0 || !known(s.sym) || made(s.sym) != LOAD || d.cmp(V.operands(entry(s.sym))[0]) != 0 || x.effect(true)) return x;
            m.hit("a store of what is there"); x.remove(); return none;
        }
        if (x.op is not (COMPARE or SELECT)) {
            if (d.no || !variable(d) || entry(d.sym) == 0 || !known(d.sym) || x.effect(true) || !d.next.no) return x;
            if (mark(x) == CHEAP) { m.hit("shared: too cheap"); x.bd |= 0x10; return x; } m.hit("shared"); unlist(x); x.remove(); return none;
        }
        if (x.op == SELECT && variable(d) && entry(d.sym) != 0 && known(d.sym)) { if (x.effect(true) || !d.next.no) return x; m.hit("shared: a select"); x.remove(); return none; }
        long f = m.u32(x.p + 0x2c); if (f == 0) return x; int r = holds(m.sy(f)); if (r == 3) return x;
        Tu q, u, by; if (x.op == SELECT) (q, u, by) = (x.src.sym.def, x, none); else { q = x; u = x.user(out by); } m.hit("a fact decides " + (u.kind == 0x11 ? "a branch" : "a select"));
        var c = folder.decide(q, u, by, r == 1, b); if (!c.no) V.assign(c, true); return c;
    }
    void unlist(Tu x) { for (long at = m.tls + 0xde44; m.u32(at) != 0; at = m.u32(at)) if (m.u32(m.u32(at) + 4) == x.p) { m.w32(at, m.u32(m.u32(at))); return; } }
    static readonly long[][] TRUE = [[EQ], [0x540, 0x542, 0x541], [0x541], [0x542], [0x543, 0x541, EQ], [GE, 0x542, EQ]], FALSE = [[0x540, 0x542, 0x541], [EQ], [GE, 0x542, EQ], [0x543, 0x541, EQ], [0x542], [0x541]];
    /// <summary>GoptDetermineCondition 100a3fc0: do the known facts say yes (1), no (2) or nothing (3) to the fact F?</summary>
    int holds(Sy F) {
        if (avail.Contains(F.id)) return 1; long e = entry(F), op = m.u32(e + 4) - EQ, type = m.u32(e + 8); var L = V.operands(e).ToArray(); bool any(long[] O) => O.Any(o => V.look(o, type, L) is { no: false } G && avail.Contains(G.id));
        return any(TRUE[op]) ? 1 : any(FALSE[op]) ? 2 : 3;
    }

    // ---------------------------------------------------------------- further names for a value
    /// <summary>GoptRehashValue 101568c0. Behind the copy `v = w` every known value that is calculated from w is one that is calculated from v too; and an operation whose operand is known to have been copied into d is the same operation with d.
    /// Those that are not known yet get a copy behind the instruction</summary>
    void names(Tu x) {
        if ((x.bd & 0x20) != 0 || obj(x.type)) return; var d = x.dst;
        if (x.op == COPY) {
            var w = x.src; if (!variable(d) || single(d) || !variable(w)) return;
            foreach (var E in readers(w.sym)) {
                if ((m.u8(E.p + 0x3b) & HELPER) != 0 || entry(E) == 0 || made(E) is COPY or PLACE or KEPT or SELECT || !known(E)) continue; var O = V.operands(entry(E)); Tu p = O[0], q = O.Count > 1 ? O[1] : none;
                bool one = p.cmp(w) == 0, two = !q.no && q.cmp(w) == 0; if (!one && !two) continue; m.hit("a value of the copy's source"); another(x, E, one ? d : p, two ? d : q);
            }
            return;
        }
        if (d.no || !variable(d) || entry(d.sym) == 0 || x.op == 0x553) return; int n = V.operands(entry(d.sym)).Count; var a = x.src; if (n > 2) return;
        if (n == 1) { if (variable(a)) copied(x, d.sym, a, a, a.next); return; } if (a.cmp(a.next) == 0) { if (variable(a)) copied(x, d.sym, a, a, a); return; }
        if (variable(a)) copied(x, d.sym, a, a, a.next); a = x.src; if (variable(a.next)) copied(x, d.sym, a.next, a, a.next);
    }
    /// <summary>the value E with other operands: known from here on. The copy is no copy of the source: the sweep steps over it and it is not in the list of copies of its target</summary>
    Tu another(Tu x, Sy E, Tu p, Tu q) {
        long op = made(E), type = m.u32(entry(E) + 8); var N = V.any(op, type, p, q); V.enlist(N); if (known(N) || N == E) return none;
        var c = m.ins(COPY, type, V.leaf(N, type), none, V.leaf(E, type)); c.after(x); if (op is >= EQ and <= GE) m.w8(c.p + 0x25, ARTIFICIAL); c.bd |= 0x20; V.assign(c, false); return c;
    }
    /// <summary>GoptRehashExpr 10156b40: `old` was copied into another variable or into memory, and the copy is still good</summary>
    void copied(Tu x, Sy E, Tu old, Tu p, Tu q) {
        foreach (var A in readers(old.sym)) {
            if ((m.u8(A.p + 0x3b) & HELPER) != 0 || entry(A) == 0 || made(A) != COPY || !known(A)) continue; var O = V.operands(entry(A)); Tu d = O[0], s = O[1];
            if (old.cmp(s) != 0 || d.cmp(s) == 0 || x.op == CONVERT && s.type != old.type) continue; m.hit("an operand has another name"); var c = another(x, E, old == p ? d : p, old == q ? d : q); if (!c.no) folder.next = c;
        }
    }

    // ---------------------------------------------------------------- entering an instruction whose operands have changed
    /// <summary>GoptRehashMemRefs 100cf160: every place in memory gets the variable for its address</summary>
    public void places(Tu x) {
        foreach (var a in x.srcs().Concat(x.dsts()).Where(a => a.kind is 5 or 6).ToList()) { var M = V.enter(PLACE, a.type, a.@base, m.num(m.glob(0x103e7930), a.aset)); if (a.sym == M) continue; a.sym = M; V.reads(a.@base.sym, M); V.based(a.@base.sym, M); }
    }
    /// <summary>GoptRebuildHashTable: an instruction enters its value again, temporaries and copies into temporaries too</summary>
    public void again(Tu x) => enter(x, also: true, ends: false, kept: true); public void done() { if (V.stale) V.union(); }
    /// <summary>GoptRehashLexicalHelper 100a5840. also: temporaries too; join: a copy right behind the instruction becomes the first one; ends: what was known from the old variable is not known any more; kept: a copy into a temporary becomes a value of its own</summary>
    void enter(Tu x, bool also = false, bool join = false, bool ends = true, bool kept = false) {
        places(x); long INT = m.glob(0x103e7930);
        if (x.kind == 0x12 && x.shares() && !x.dst.no && !x.dst.effectOfSetting()) set(V.enter(x.op, x.type, V.arguments(x, INT)), x, x.type, join); if (x.kind is 0xd or 0xe or 0x12 or 0x15) V.address(x); if (x.kind != 0xc || x.op == ARGUMENT) return;
        if (x.op == COPY && kept && single(x.dst)) {
            var o = x.dst.sym.@base; var u = x.user(out var r); long t = r.type; var y = V.leaf(V.enter(KEPT, x.type, V.part(x.src)), x.type); var E = y.sym; x.replaceDst(x.dst, y); var w = u.replace(r, y); m.recast(w, t);
            if (w.sym != E) { m.hit("a part of a kept value"); m.w32(w.sym.p + 0x1c, m.u32(E.p + 0x1c)); } if (m.u32(o.p + 0x3c) == 0 && m.u32(o.p + 0x48) == 0) m.free(o); V.assign(x, true); V.enlist(w.sym); m.hit("a kept value"); return;
        }
        if (x.op == COPY) { V.assign(x, true); return; } if (x.op == BIT) { if (m.u32(x.p + 0x2c) == 0) m.w32(x.p + 0x2c, V.enter(BIT, x.type, x.src, x.src.next).p); return; } if (x.effect(true)) return;
        if (x.op == COMPARE) {
            var (p, q) = (x.src, x.src.next); var u = x.user(); long cc = u.kind == 0x10 ? m.u8(u.p + 0x3c) : u.cc & 0x1f; if (m.u32(x.p + 0x2c) != 0) { m.w32(x.p + 0x2c, V.fact(EQ + cc - 1, x.type, p, q).p); return; }
            if (u.effect(true)) return; cc = m.u8(u.p + 0x3c); m.w32(u.p + 0x2c, V.fact(EQ + cc - 1, x.type, p, q).p); var s = u.src.next;
            set(V.enter(u.op, u.type, V.part(p), V.part(q), V.part(s), V.part(s.next), m.num(INT, cc), m.num(INT, x.type)), u, u.type, join); return;
        }
        var d = x.dst; if (single(d) && !also) return; if (x.op == SUB && d.cls == 1 && x.src.next.kind == 7) { var c = x.src.next; c.val = unchecked(-c.val); convert(c, x.type); x.op = ADD; }
        long type = d.type; Tu a = V.part(x.src), z = a.no ? a : V.part(x.src.next); var old = d.sym; set(V.any(x.op, type, a, z), x, type, join);
        if (ends && x.dst.sym != old && m.u32(old.p + 0x48) != 0) expression(old, m.sy(0));
    }
    /// <summary>GoptRehashDst 100a6410: `x` sets the variable `v` of its value; the variable it set before gets a copy behind it</summary>
    void set(Sy v, Tu x, long type, bool join) {
        V.enlist(v); var d = x.dst; var T = d.sym; if (T == v) return; var y = V.leaf(v, type); if ((T.ba & 0x40) != 0) { y.bd |= 0x80; v.ba |= 0x40; }
        if (single(d)) {
            var old = T.@base; var u = x.user(out var r); long t = r.type; x.replaceDst(d, y); m.recast(u.replace(r, y), t); if (m.u32(old.p + 0x3c) == 0 && m.u32(old.p + 0x48) == 0) m.free(old); m.hit("a temporary becomes a value"); return;
        }
        if (m.T(0xdd94) is var R && R != 0 && !m.has(m.T(0xdd8c), v.id) && ((marks(T) & 2) != 0 && (marks(v) & 2) == 0 || still(d))) { m.hit("a constant of the loop"); if (flag(0xdde0) != 0) m.w16(v.p + 0x3a, m.u16(v.p + 0x3a) | 2); m.put(R, v.id); }
        var n = x.next; Tu s = y, at = x; if (join && n.op == COPY && variable(n.dst) && d.cmp(n.src) == 0 && !n.dst.effectOfSetting()) { m.hit("the copy behind it goes first"); n.replace(n.src, y); V.assign(n, true); s = n.dst; at = n; }
        var c = m.ins(COPY, type, d, none, s); c.after(at); x.replaceDst(d, y); V.assign(c, true); folder.next = x.next; (d, s) = (c.dst, c.src);
        if (variable(d) && d.sym.cls == 3 && !single(d) && variable(s) && s.sym.cls == 3 && !single(s) && (d.sym.@base.bb & 4) != 0) s.sym.@base.bb |= 4; if (x.op is >= EQ and <= GE) m.w8(c.p + 0x25, ARTIFICIAL);
        if (variable(d) && entry(d.sym) != 0 && m.has(m.u32(d.sym.p + 0x48), v.id) && x.srcs().Any(a => variable(a) && a.sym == d.sym)) { m.hit("a variable that is calculated from itself"); m.w8(c.p + 0x25, SOURCE); }
    }
    /// <summary>LoptIsRegionConstant 10111530: is the operand the same on every round of the loop that is worked on? T+0xde14 holds the variables that are written in it, T+0xde28 the compiler's own variables that are known to stay: while the block in front of a loop is worked on, that is the running set of the values that are available, so it changes with every instruction</summary>
    bool still(Tu a) => a.kind is 3 or 4 or 7 or 8 || a.kind == 2 && ((marks(a.sym) & 2) != 0 || a.sym.def.no && !m.has(m.T(0xde14), a.sym.id) && (a.sym.cls != 3 || (m.T(0xde28) == m.T(0xde08) ? avail.Contains(a.sym.id) : m.has(m.T(0xde28), a.sym.id))));
    /// <summary>GoptConvertConstant 10192ca0: a whole number in another type; one that is cut says so (0x10000). For a real type it is the number itself</summary>
    Tu convert(Tu c, long type) {
        if (whole(type)) { long v = Expr.fix(type, c.val); if (v != c.val) { c.val = v; c.fl |= 0x10000; } c.type = type; return c; }
        m.hit("a whole number becomes a real one"); double r = c.cls == 1 ? unchecked((int)c.val) : unchecked((uint)c.val); var x = m.make(8, 0x4f9, type); Num.real(x, r); m.w16(x.p + 0x2e, 4); return x;
    }

    // ---------------------------------------------------------------- passing values on
    /// <summary>GoptCopyPropagation 1005aca0: every operand whose value is known in another place is read from there. Is anything changed?</summary>
    public bool copies(Tu x) {
        bool changed = false; long asked = m.u32(m.T(0x850) + 0x398);
        for (var a = x.src; !a.no;) {
            var after = a.next; var v = value(x, a); if (v.no || v.kind == 6 && single(v.@base)) { a = after; continue; } changed = true;
            if ((a.fl & 0x80) != 0 && v.kind == 3) {                                                                      // the address of an object: the operand is the object now, or a part of it
                var o = x.srcs().Concat(x.dsts()).First(z => z.kind is 5 or 6 && (z.@base == a || z.index == a)); long type = o.type;
                if (o.kind == 6) { v.kind = 2; v.op = m.reads(v.sym); var B = v.sym.@base; long off = v.sym.off - B.off, n = type & 0xfff; if (n == 0) n = B.size - off; v.sym = m.part(B, off, type, n); m.hit("a place is an object"); }
                v.type = type; v.fl = v.fl & ~0x2100L | o.fl & 0x2100; if (x.srcs().Contains(o)) { x.replace(o, v); a = x.src; } else { x.replaceDst(o, v); a = after; }
            } else {
                if ((asked & 0x4000) != 0 && v.kind is 2 or 6) throw new NotImplementedException("MscAvoidGlobalRefetching"); if ((asked & 0x78000000) != 0 && x.op == CALL) throw new NotImplementedException("get_import_helper");
                bool kept = variable(a) && (nameless(a.sym) || a.sym.cls == 3 && !single(a) && (a.sym.@base.bb & 4) != 0);
                long type = a.type; if (v.kind == 7) v = convert(v, type); if (m.T(0xde24) != 0 && v.kind == 2 && a.kind == 2 && m.has(m.T(0xde20), a.sym.id)) m.put(m.T(0xde20), v.sym.id); var y = x.replace(a, v); y.type = type; if (kept && variable(y) && y.sym.cls == 3 && !single(y)) y.sym.@base.bb |= 4; if ((y.fl & 0x80) != 0) { places(x); a = x.src; } else a = y.next;
            }
            if (x.op == LOAD && x.src is var s && s.kind != 6 && (constant(s) || (s.fl & 0x100) == 0)) {
                m.hit("a load becomes a copy"); x.op = COPY; var T = x.dst.sym; if (variable(s) && s.sym != T && entry(T) != 0 && V.operands(entry(T))[0] is { kind: 6 } o) { V.reads(s.sym, o.sym); if ((s.sym.b9 & 2) != 0) m.w8(m.tls + 0xde67, 1); }
            }
        }
        if (!changed || x.op == COMPARE) return changed;
        if (x.op is ARGUMENT or STRUCT) { var u = x.user(); if (u.kind == 0x12 && (m.T(0xde44) == 0 || m.u32(m.T(0xde44) + 4) != u.p)) { long c = m.alloc(8); m.w32(c, m.T(0xde44)); m.w32(c + 4, u.p); m.w32(m.tls + 0xde44, c); } }
        else if (x.op == CALL) { if (!x.effect(true)) foreach (var d in x.dsts().Where(d => d.kind == 0xb).ToList()) x.drop(d); } else if (x.op == SUB && x.dst.cls == 1 && x.src.next.kind == 7) enter(x, also: true, ends: false);
        return true;
    }
    /// <summary>GoptFindCopyValue 1005b2e0: the last known copies into the variable of the operand, or into a part that holds it</summary>
    Tu value(Tu x, Tu a) {
        var s = a.kind is 1 or 2 or 6 ? a.sym : m.sy(0); if (s.no || x.op == 0x577 || a.effect(true) || (a.bd & 8) != 0 || mark(x) == ASIDE) return none;
        for (var y = s.@base; !y.no; y = y.part) {
            if (y.off > s.off || s.off + s.size > y.off + y.size) continue;
            foreach (var A in copiesInto(y)) { if (!known(A)) continue; var v = V.operands(entry(A))[1]; if (v.effect(true) || v.kind == 2 && v.sym.@base == y.@base && (v.sym == y || overlap(v.sym, y))) return none; var r = fits(x, a, s, y, v); if (!r.no) return r; }
        }
        long f = m.u32(s.@base.p + 4); if (f != 0 && (m.u8(f + 0x20) & 0x80) != 0 && initial(f, s, a.type) is { no: false } i) return fits(x, a, s, s, i); return none;
    }
    /// <summary>GoptFindCopyInitValue 1012d020: the initializer of a constant object</summary>
    Tu initial(long f, Sy s, long type) => Contents.value(m, s, type, true);
    /// <summary>GoptCanCopyValue 1010f280: may `v`, the last value of `o`, stand in the place of the operand `a`, which reads `s` (all or a part of o)? Then the operand to write comes back</summary>
    Tu fits(Tu x, Tu a, Sy s, Sy o, Tu v) {
        bool inside = (a.fl & 0x80) != 0, given = x.op == COMPARE && x.srcs().Any(z => z.cmp(v) == 0), yes = false;                 // the comparison reads the value already
        if (!given) {
            if (flag(0xde5f) != 0 && variable(v) && m.has(m.T(0xdd8c), v.sym.id) && (variable(a) && m.has(m.T(0xdda0), a.sym.id) || m.u32(v.sym.p + 0x5c) == 0)) { m.hit("not: an induction variable stays"); return none; }
            if (obj(a.type) && constant(v)) return none;
            if (variable(a) && a.sym.cls == 3 && obj(a.type)) yes = true;
            else {
                if (x.op == COPY) { if (obj(x.type)) { if (x.dst.meets(v)) return none; } else yes = x.dst.cmp(v) == 0 || again(x, v); }
                if (!yes && variable(v) && v.sym.cls == 3 && !temporary(x, a, s, o, v)) return none;
            }
        }
        if (!yes) {
            if (v.kind is 5 or 6 && (!obj(v.type) || !obj(a.type) || inside || v.size != a.size)) return none;
            if (!given && variable(v) && v.sym.cls == 7 && s.cls != 7 && !nameless(s)) { m.hit("not: a global stays in its variable"); return none; }
            if (v.type != a.type) { if (!(whole(v.type) && whole(a.type)) && !obj(whole(v.type) ? a.type : v.type)) return none; if (v.size < a.size) return none; }
            if (inside && (constant(v) || v.kind == 4)) return none; if (v.kind == 7 && (a.cls == 5 && v.size > 4 || obj(a.type))) return none;
            if (mark(x) == FACT && constant(v) && (constant(x.src) || constant(x.src.next))) return none;
        }
        if (single(v)) { if (v.kind == 1 && !v.phys.no && v.phys.cls == 1) return none; m.hit("a temporary is read twice"); twice(v.sym); }
        if ((v.fl & 0x40) != 0) v = m.copy(v);
        if (variable(v)) {
            if ((marks(v.sym) & INDUCTION) == 0) v.sym = m.part(v.sym, s.off - o.off, s.type, s.size);
            if (v.sym.cls == 3 && variable(a) && a.sym.cls == 3 && (a.sym.bb & 4) != 0) v.sym.bb |= 4;
        } else if (v.kind == 7) { if (s.off != o.off) { int n = (int)(s.off - o.off) * 8; v.val = K(s.type) == 1 ? Expr.sar(v.val, n) : Expr.right(v.val, n); m.hit("a part of a constant"); } } else if (v.kind is 3 or 4 && a.size != v.size) return none;
        return v;
    }
    /// <summary>GoptIsRedundantStore 10156870: the store of what was read from there</summary>
    bool again(Tu x, Tu v) => x.dst.kind == 6 && variable(v) && entry(v.sym) != 0 && known(v.sym) && made(v.sym) == LOAD && x.dst.cmp(V.operands(entry(v.sym))[0]) == 0;
    /// <summary>a value the compiler has in a variable of its own instead of a variable of the source: that only pays when the variable goes</summary>
    bool temporary(Tu x, Tu a, Sy s, Sy o, Tu v) {
        var T = v.sym; bool swept = flag(0xde5b) != 0; if (swept && variable(a) && a.sym.cls == 3 && (marks(a.sym) & 0x81) == 0 && ((a.sym.bb ^ T.bb) & 4) == 0) return true;
        if (swept && variable(a) && nameless(a.sym) && T.def.no && GrgIdentifyCandidates.register(m, v.type)) {
            if (V.stale) V.union(); if (m.T(0xe2a4) != 0 && !m.has(m.T(0xe2a4), T.id) && !parts(s).Prepend(s).Any(y => m.has(m.u32(y.p + 0x48), T.id))) return true;
        }
        long u = marks(T); if ((u & INDUCTION) != 0 && s.off > o.off) return false; bool ends = m.has(m.u32(s.p + 0x48), T.id);
        if (((u & 0x83) == 0 || ends) && !(a.kind == 6 && GrgIdentifyCandidates.register(m, a.type)) && (entry(s) == 0 || made(s) != LOAD)) {
            if (x.op != COMPARE || (a.fl & 0x80) != 0) return false; var u2 = x.user(); long cc = u2.kind == 0x10 ? m.u8(u2.p + 0x3c) : u2.cc & 0x1f; var F = a == x.src ? V.look(EQ + cc - 1, x.type, v, a.next) : V.look(EQ + cc - 1, x.type, x.src, v);
            if (F.no || holds(F) == 3) return false; m.hit("a comparison whose result will be known"); return true;
        }
        return true;
    }
    /// <summary>GoptChangeSDSUtoSDMU 1016c660: a temporary gets a second reader, so it is a variable from now on</summary>
    void twice(Sy v) { foreach (var E in readers(v)) if (entry(E) != 0 && V.operands(entry(E)).FirstOrDefault(z => z.kind == 1 && z.sym == v) is { } z) { z.kind = 2; z.op = 0x4fc; } var x = v.def; x.user(out var r); V.plain(x, r); }

    // ---------------------------------------------------------------- what an instruction makes and ends
    void end(long set) { foreach (long n in m.members(set)) { avail.Remove(n); touched?.Add(n); } }
    void end(Sy v) { avail.Remove(v.id); touched?.Add(v.id); }
    /// <summary>GoptKillExpr 10055e90: all values that are calculated from `v`, once for every instruction, and those of the parts that overlap it</summary>
    void expression(Sy v, Sy of) {
        if (m.u32(v.p + 0x50) == stamp) return; if (m.u32(v.p + 0x48) != 0) { end(m.u32(v.p + 0x48)); m.w32(v.p + 0x50, stamp); } if (v.@base != of) foreach (var y in parts(v).ToList()) expression(y, v.@base);
    }
    /// <summary>GoptKillAssigns 101a6420: only the copies and facts that name it</summary>
    void assignments(Sy v, Sy of) { end(m.u32(v.p + 0x4c)); if (v.@base != of) foreach (var y in parts(v).ToList()) assignments(y, v.@base); }
    /// <summary>GoptIsCompromisedExpression 100592b0, sweep 2: the value variable that is set may hold something else here because another copy into it gets this far</summary>
    bool compromised(Tu x) {
        if (!second || x.dst.no || !variable(x.dst) || entry(x.dst.sym) == 0) return false; var v = x.dst.sym; var L = copiesInto(v); if (L.Count == 0 || L.Count == 1 && made(v) is KEPT or COPY) return false;
        return x.op == COPY ? reach.Contains(v.id) || L.Any(A => A.p != m.u32(x.p + 0x2c) && reach.Contains(A.id)) : L.Any(A => reach.Contains(A.id));
    }
    /// <summary>for the loop phase: the running set, and GoptUpdateAvail(x, 0)</summary>
    public HashSet<long> running { get => avail; set => avail = value; }
    public void follow(Tu x) => update(x, false);
    /// <summary>GoptUpdateAvail(x, 1): only what ends</summary>
    public void end(Tu x) => update(x, true);
    /// <summary>GoptRehashLexicalHelper(x, ..) from outside a sweep</summary>
    public void rehash(Tu x, bool also, bool join, bool ends, bool kept) { enter(x, also, join, ends, kept); if (V.stale) V.union(); }
    /// <summary>GoptUpdateAvail 10059380</summary>
    void update(Tu x, bool only) {
        m.w32(m.tls + 0xde4c, ++stamp); long k = mark(x); if (k == ASIDE) return; bool make = !only && flag(0xde5a) == 0; Sy to = m.sy(0), from = to; bool had = false, had2 = false;
        if (x.op == COPY && k != ARTIFICIAL) {                                                                             // `*p = v`, `v = *p`: the address counts as known while the instruction runs
            if (x.dst.kind == 6 && !single(x.dst.@base)) { to = x.dst.@base.sym; had = known(to); if (make) avail.Add(to.id); } if (x.src.kind == 6 && !single(x.src.@base)) { from = x.src.@base.sym; had2 = known(from); if (make) avail.Add(from.id); }
        }
        foreach (var d in x.dsts().ToList()) {
            if (d.kind == 0xb) end(m.u32(m.T(0xe298) + m.u32(d.p + 0x24) * 4)); else if (d.kind == 6) { if (k != ARTIFICIAL) { end(m.u32(m.T(0xe298) + d.aset * 4)); expression(d.sym, m.sy(0)); } if (make) avail.Add(d.sym.id); }
            if (!variable(d) || k == ARTIFICIAL) continue; var v = d.sym;
            if (entry(v) == 0 || (marks(v) & INDUCTION) != 0 || k == SOURCE || compromised(x)) expression(v, m.sy(0)); else assignments(v, m.sy(0));
            if (v.cls is 7 or 8 || (v.b9 & 2) != 0) end(m.u32(m.T(0xe294) + V.index(v.@base) * 4));
            if (second && entry(v) != 0) { var w = x.dst.sym; foreach (var A in copiesInto(w)) reach.Remove(A.id); reach.Remove(w.id); long A2 = m.u32(x.p + 0x2c); reach.Add(A2 == 0 ? w.id : m.sy(A2).id); }
        }
        if (make) foreach (var s in x.srcs()) if (s.kind == 6 && !s.sym.no) avail.Add(s.sym.id);
        bool good = true;
        if (!x.dst.no) {
            if (!variable(x.dst) || entry(x.dst.sym) == 0) { if (!to.no) { if (!known(to)) good = false; else if (!had) end(to); } }
            else if ((marks(x.dst.sym) & INDUCTION) == 0 && make && (k != ARTIFICIAL || variable(x.src) && entry(x.src.sym) != 0 && known(x.src.sym))) avail.Add(x.dst.sym.id);
        }
        if (!x.src.no && !from.no) { if (!known(from)) good = false; else if (!had2) end(from); }
        if (x.op == COPY && good && make && m.u32(x.p + 0x2c) is var A3 && A3 != 0) avail.Add(m.sy(A3).id);
        if ((x.kind == 0x14 || x.op == 0x548) && x.op is < 0x57f or > 0x585) handler(x.op);
        if (second && x.op is DIV or MOD) partner(x, make);
    }
    /// <summary>marks of exception regions: whoever comes in from outside knows nothing (sweep 2), or no copies of the compiler's own variables (sweep 1)</summary>
    void handler(long op) {
        bool leaves = op is 0x548 or 0x587 or 0x589; if (!leaves && op is not (0x56f or 0x570 or 0x571 or 0x573 or 0x575 or 0x576 or 0x57e or 0x586)) return;
        m.hit("an exception region"); if (second || leaves && (m.u8(m.func + 0xe8) & 2) != 0) avail.Clear(); else avail.ExceptWith(m.members(m.T(0xe2ac)));
    }
    /// <summary>sweep 2: a division leaves the remainder too, and the other way round: the partner stands behind it as a value of its own</summary>
    void partner(Tu x, bool make) {
        long unit = m.T(0xdd24); if (unit != 0 && (m.u32(unit + 0x5c) & 0x8000000) != 0 || !variable(x.dst) || entry(x.dst.sym) == 0 || !whole(x.type) || mark(x) is CHEAP or ASIDE || special(x) || x.srcs().Any(single)) return;
        long op = x.op == DIV ? MOD : DIV; var F = V.enter(op, x.type, x.src, x.src.next); V.enlist(F); m.ins(op, x.type, V.leaf(F, x.type), none, x.src, x.src.next).after(x); if (make) avail.Add(F.id); m.hit("the partner of a division");
    }
    /// <summary>LoSpecialDivRem 1014d4a0: divisions that become shifts: by a power of two without a sign, by 2 with one; the remainder by 2 with a sign</summary>
    bool special(Tu x) {
        var c = x.src.next; if (c.kind != 7) return false; long n = Math.Abs(c.val); bool small = m.T(0xdd08) == 0 && m.T(0x1073c) == 2; if (x.op == DIV && x.cls == 2) return n > 0 && (n & n - 1) == 0; return x.cls == 1 && !small && n == 2;
    }

    // ---------------------------------------------------------------- two tests of a range
    /// <summary>GoptRangeCmpFold 10155b40: `if (x &lt; low || x &gt; high)` becomes one test without a sign, `x - low &gt; high - low`</summary>
    void range(Tu x) {
        if (m.T(0x1073c) == 1 || x.op != COMPARE || !single(x.dst)) return; Tu c = x.src, v = c.next; bool turned = c.kind == 7; if (!turned) { (c, v) = (v, c); if (c.kind != 7) return; }
        var u = x.user(); if (u.no || u.kind != 0x11 || u.label().no) return; var y = u; do { y = y.next; while (!y.no && !y.instr && y.kind != 0x1a) y = y.next; if (y.no) return; } while (y.op is >= EQ and <= GE);
        if (y.op != COMPARE || y.type != x.type || !single(y.dst)) return; Tu c2 = y.src, v2 = c2.next; bool turned2 = c2.kind == 7; if (!turned2) { (c2, v2) = (v2, c2); if (c2.kind != 7) return; } if (v2.cmp(v) != 0) return;
        for (var z = x.next; z != y; z = z.next) if (z.instr && z.dsts().Any(d => m.touches(d, v))) return;                    // ItfKilledInRange
        var w = y.user(); if (w.no || w.kind != 0x11 || w.label() != u.label()) return; static long cc(Tu j, bool t) => t ? SameTest.TURNED[j.cc & 0x1f] : j.cc & 0x1f; long r = cc(u, turned), r2 = cc(w, turned2), low, high;
        if (r is 3 or 5 && r2 is 4 or 6) { low = r == 5 ? c.val + 1 : c.val; high = r2 == 6 ? c2.val - 1 : c2.val; } else if (r is 4 or 6 && r2 is 3 or 5) { high = r == 6 ? c.val - 1 : c.val; low = r2 == 5 ? c2.val + 1 : c2.val; } else return;
        if (high < low) return; m.hit("a range"); var s = m.tmp(SUB, v.type, x, v, m.num(v.type, low)); x.replace(v, s.dst); c.val = unchecked(high - low); if (turned) x.swap(); x.type = 0x2000 | x.size; u.cc = u.cc & 0xe4 | 4;
        m.cut(m.blockOf(w), m.blockOf(u.label())); y.remove(); w.unhook(); w.remove(); enter(x, ends: false); enter(s, ends: false);
    }
    /// <summary>for the test at the end of a way (GoptConstantFoldCompareBlk): the result of the comparison `t` with the known values, for the condition of its reader</summary>
    public bool? outcome(Tu t, long cc, long type) {
        Tu p = t.src, q = p.next; if (folder.known(t, p, q, cc) is bool r) return r; if (p.kind != 7 || !q.no && q.kind != 7) return null; return ConstFold.holds(cc, type & 0xfff | (t.cls == 1 ? 0x1000 : 0x2000), p.val, q.no ? 0 : q.val);
    }
    /// <summary>GoptConstantReturnBlk 101c3140, sweep 2: does the function return a constant on every way? TLS+0xde5e says so until one is found that does not</summary>
    void returns() {
        Tu back(Tu x) { x = x.prev; while (!x.no && !x.instr && x.kind is not (0x19 or 0x1a)) x = x.prev; return x.no || x.kind == 0x19 ? none : x; }
        var r = back(b.end); if (r.kind == 0x11 && m.u32(r.p + 0x3c) == 0 && r.op != 0x54d) r = back(r); if (r.no || r.kind != 0xf || r.src.no || constant(r.src)) return; var v = r.src; void not() => m.w8(m.tls + 0xde5e, 0);
        if (obj(v.type)) { not(); return; } for (var x = b.first; x != r; x = x.next) if (x.instr && x.dsts().Any(d => m.touches(d, v))) { not(); return; }
        foreach (var w in b.from().ToList()) { avail = [.. m.members(m.u32(w.from.p + 0x54))]; var t = m.ins(COPY, v.type, m.reg(v.type, m.temp(v.type)), none, v); if (!copies(t) || !constant(t.src)) { not(); return; } }
    }

    // ---------------------------------------------------------------- comparison
    public static IEnumerable<string> compare(Mem a, Mem b) {
        string names(HashSet<long> S) => string.Join(' ', S.Order().Take(12)); string set(Mem m, long s) => string.Join(' ', m.members(s));
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) if (!x.dead) foreach (long at in new[] { 0x4cL, 0x50, 0x54, 0x64, 0x68 }) { var (P, Q) = (a.members(a.u32(x.p + at)).ToHashSet(), b.members(b.u32(y.p + at)).ToHashSet()); if (!P.SetEquals(Q)) yield return $"block {x.id} +{at:x}: only model {names([.. P.Except(Q)])}, only real {names([.. Q.Except(P)])}"; }
        foreach (long f in new[] { 0xde48L, 0xde4c }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f)}, real {b.T(f)}"; foreach (long f in new[] { 0xde5eL, 0xde67 }) if (a.u8(a.tls + f) != b.u8(b.tls + f)) yield return $"T+{f:x}: model {a.u8(a.tls + f)}, real {b.u8(b.tls + f)}";
        foreach (long f in new[] { 0xdd94L, 0xde20 }) if (b.T(f) != 0 && (f != 0xde20 || b.T(0xde24) != 0) && !a.members(a.T(f)).ToHashSet().SetEquals(b.members(b.T(f)))) yield return $"set T+{f:x} (phase {b.T(0xde48)}): model {set(a, a.T(f))}, real {set(b, b.T(f))}";
        string work(Mem m) { var L = new List<string>(); for (long c = m.T(0xde44); c != 0; c = m.u32(c)) L.Add($"{m.tu(m.u32(c + 4)).op:x}"); return string.Join(' ', L); } if (work(a) != work(b)) yield return $"work list: model {work(a)}, real {work(b)}";
        var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id);
        foreach (var v in a.symbols()) if (v.cls != 0x10 && B.TryGetValue(v.id, out var w)) { string facts(Mem m, Sy s) => $"stamp {m.u32(s.p + 0x50)} flags {s.b9:x} {s.ba:x} {s.bb:x} {(s.def.no ? "" : "set once")} size {s.size} at {s.off}"; if (facts(a, v) != facts(b, w)) yield return $"symbol {v.id} c{v.cls}: model {facts(a, v)}, real {facts(b, w)}"; }
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr && y.instr && (a.u8(x.p + 0x25) != b.u8(y.p + 0x25) || x.bd != y.bd)) yield return $"marks of {x.op:x}: model {a.u8(x.p + 0x25):x} {x.bd:x}, real {b.u8(y.p + 0x25):x} {y.bd:x}";
    }
}
