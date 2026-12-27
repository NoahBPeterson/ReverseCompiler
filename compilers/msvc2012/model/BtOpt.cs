namespace model;

/// <summary>btopt 10102b70: several tests of one variable against constants, one block behind the other and leading to only two places, become one test.
/// The way: which values of the variable lead where (BTComputeSATs), then the first of three forms that fits: a base with free bits, a constant step, ranges and bit masks. The old blocks lose their way in and go with the next rebuild</summary>
public sealed class BtOpt(Mem m) {
    public const long at = 0x10102b70; const long COMPARE = 0x53d, BIT = 0x53e, BRANCH = 0x546, GOTO = 0x547, CONVERT = 0x514, ADD = 0x52c, SUB = 0x52d, AND = 0x531, EQ = 1, NE = 2, LT = 3, GT = 4, LE = 5, GE = 6;
    /// <summary>a group: the first and the last block, the two places it leads to (the one with the lower number first), the variable with its type, a conversion in front of the first test, how many instructions the tests are</summary>
    sealed class Group { public Bl first, last, low, high; public Sy v; public long type, cost; public Tu widened; public bool found; public Group(Mem m, Bl b) { first = last = low = high = b; v = m.sy(0); widened = m.tu(0); } }
    Sy v = m.sy(0); long type; Tu widened = m.tu(0), start = m.tu(0);
    static Tu before(Tu x) { for (x = x.prev; !x.no && x.kind != 0x19; x = x.prev) if (x.instr) return x; return x.m.tu(0); }                          // FindPrevInstrBB 10103200
    static bool single(Tu a) => a.kind is 1 or 2 && !a.sym.def.no; static long K(long t) => t >> 12 & 0x1f;

    public static void run(Mem m) {
        for (var b = m.blocks().First(); !b.no;) { var p = new BtOpt(m); var g = p.group(b); b = g.last.next; if (g.found) { m.hit("a group of tests"); p.write(g); } }
        if (m.torn()) { GoptRebuildFlowGraph.again(m); GdfInitFlowGraph.init(m, 1); }
    }
    /// <summary>BtIdentifyGroup 10102c20: the longest run of blocks from `b` on, each nothing but a test, that leads to exactly two places outside</summary>
    Group group(Bl b) {
        var g = new Group(m, b); if (check(b) < 0) return g; long n = 2, goals = 2, tests = 1; var seen = new HashSet<long>(); Bl? top = null, second = null;
        void goal(Bl t) { if (top is null || t.id > top.id) (second, top) = (top, t); else if (t.id < top.id && (second is null || t.id > second.id)) second = t; } foreach (var a in b.to()) { goal(a.to); seen.Add(a.to.id - b.id); }
        int k = 0; for (var x = b.next; !x.no && k++ <= 0x7e; x = x.next) {
            if (x.id - b.id is < 0 or > 0x80 || check(x) is var i && i < 0) break; if (i > 1) tests++; n += i; foreach (var a in x.to()) { goal(a.to); if (seen.Add(a.to.id - b.id)) goals++; }
            if (!x.from().Any() || x.from().Any(a => a.from.id < b.id || a.from.id > x.id)) break; if (--goals == 2) { g.last = x; g.low = second!; g.high = top!; g.v = v; g.type = type; g.cost = n; g.widened = widened; g.found = tests > 1; }
        }
        return g;
    }
    /// <summary>BtCheckBlock 10102e80: how many instructions the test in the block is, -1 when it is something else</summary>
    long check(Bl b) {
        var W = b.to().ToList(); if (W.Count is 0 or > 2 || W.Any(a => a.to.id <= b.id)) return -1; bool first = v.no;
        if (W.Count == 1) { if (first) return -1; long n = 0; for (var x = b.first.next; x != b.end; x = x.next) if (x.op is GOTO or 0x103) n = 1; else if (x.instr) return -1; return n; }
        var J = before(b.end); if (J.no || J.op != BRANCH) return -1; if (m.T(0x1073c) == 2) throw new NotImplementedException("BtCheckBlock with a profile"); var C = before(J); if (C.no || C.op != COMPARE || C.src.type != C.src.next.type || C.dst.no || !single(C.dst) || C.user() != J) return -1;
        var a = C.src; if (a.next.kind != 7) { if (a.kind != 7) return -1; a = a.next; } var top = C; long cost = 2;
        if (a.kind != 2) {                                                                       // `v - c > n` without sign: a range
            if (a.kind != 1 || a.sym.cls != 3 || K(C.type) != 2 || (J.cc & 0x1f) != GT) return -1; var S = before(C); if (S.no || S.op != SUB || S.src.kind != 2 || S.src.next.kind != 7 || S.src.type != S.src.next.type || S.dst.no || !single(S.dst) || S.user() != C || S.dst.sym != a.sym) return -1;
            a = S.src; top = S; cost = 3;
        }
        var c = before(top); if (!c.no && c.op == CONVERT) {
            if (!widened.no) return -1; long f = c.src.type, t = c.dst.type;
            if (c.src.kind == 2 && c.dst.kind == 2 && c.user() == top && (t == f || (f & 0xfff) < (t & 0xfff) && (K(t) != 2 || K(f) != 1))) { widened = c; top = c; } else if (!first) return -1;
        }
        if (first) { v = a.sym; type = a.type; start = top.prev; return cost; } if (!before(top).no) return -1; if (a.sym == v) return a.type == type ? cost : -1; if (widened.no) return -1;
        if (a.sym == widened.src.sym) return a.type == widened.src.type ? cost : -1; if (a.sym != widened.dst.sym || v != widened.src.sym || type != widened.src.type) return -1; v = widened.dst.sym; type = widened.dst.type; return cost;
    }

    // ---------------------------------------------------------------- which values lead where. A range carries the weight of the first test that sent it: 0x80 less its place in the group
    sealed class Range { public long lo, hi, w; public Range? next; }
    bool natural; long min, max, mask; readonly Range?[] ranges = new Range?[0x100]; readonly long[] goal = new long[2]; readonly Range?[] tail = new Range?[2]; Range[][] S = [[], []];
    bool less(long a, long b) => natural ? under(a, b) : a < b; bool upto(long a, long b) => !less(b, a); static bool under(long a, long b) => unchecked((ulong)a < (ulong)b);
    static long one(long n) => n is >= 0 and < 64 ? 1L << (int)n : 0; static bool power(long x) => x != 0 && (x & unchecked(x - 1)) == 0; static int top(long x) => 63 - System.Numerics.BitOperations.LeadingZeroCount(unchecked((ulong)x));

    /// <summary>BtAddInterval 10042f90: a range goes to the list of its goal; what touches or overlaps becomes one range with the greater weight. The compiler goes on where it stopped for this goal the last time</summary>
    void add(int k, long lo, long hi, long w) { unchecked {
        if (less(hi, lo)) return; if (w < 0) w = 0; long t = goal[k]; if (ranges[t] is null) { ranges[t] = tail[k] = new() { lo = lo, hi = hi, w = w }; return; }
        var prev = tail[k]; var p = prev is null ? ranges[t] : prev.next; if (lo != min) while (p is not null && less(p.hi, lo - 1)) { prev = p; p = p.next; }
        if (p is null) { tail[k] = prev!.next = new() { lo = lo, hi = hi, w = w }; return; } bool behind = false; if (less(p.lo, lo)) lo = p.lo; Range? last = null;
        if (hi == max) { for (; p is not null; p = p.next) w = Math.Max(w, p.w); } else { for (; p is not null && upto(p.lo, hi + 1); last = p, p = p.next) w = Math.Max(w, p.w); if (last is not null && less(hi, last.hi)) { behind = true; hi = last.hi; } }
        var n = new Range { lo = lo, hi = hi, w = w, next = p }; if (prev is null) ranges[t] = n; else prev.next = n; tail[k] = behind ? prev : n;
    } }
    /// <summary>BTComputeSATs 10042900 with BtSplitSatByEQ 10042df0, ..ByLT 100426b0, ..ByLE 100427e0, ..ByJA 100421e0</summary>
    void values(Group g) { unchecked {
        long b0 = g.first.id, n = g.last.id - b0 + 2; int bits = (int)(g.type & 0xfff) * 8; natural = K(g.type) == 2; bool signed = K(g.type) == 1; min = signed ? -one(bits - 1) : 0; max = Expr.fix(g.type, signed ? one(bits - 1) - 1 : -1); mask = one(bits) - 1;
        ranges[0] = new() { lo = min, hi = max, w = 0x80 }; int i = 0; for (var x = g.first; x != g.last.next; x = x.next, i++) {
            var W = x.to().Select(a => a.to.id - b0).ToList(); long far = W.Max(), w = b0 - x.id + 0x80; far = far == g.high.id - b0 ? n : far == g.low.id - b0 ? n - 1 : far; tail[0] = tail[1] = null;
            if (W.Count == 1) { goal[0] = far; goal[1] = 0; for (var r = ranges[i]; r is not null; r = r.next) add(0, r.lo, r.hi, w); ranges[i] = null; continue; }
            var J = x.end.prev; var C = J.prev; var a = C.src; bool turned = a.next.kind != 7; var c = turned ? a : a.next; a = turned ? a.next : a; long cc = J.cc & 0x1f; void to(bool yes) { goal[0] = yes ? far : i + 1; goal[1] = yes ? i + 1 : far; }
            if (a.kind == 2) {
                if (turned) cc = cc switch { LT => GT, GT => LT, LE => GE, GE => LE, _ => cc }; to(cc is EQ or LT or LE); long k = c.val;
                for (var r = ranges[i]; r is not null; r = r.next) {
                    if (cc is EQ or NE) { if (less(k, r.lo) || less(r.hi, k)) { add(1, r.lo, r.hi, w); continue; } add(0, k, k, w); bool l = less(r.lo, k), h = less(k, r.hi); if (l) add(1, r.lo, k - 1, w); if (h) add(1, k + 1, r.hi, w); continue; }
                    long end = cc is LT or GE ? k - 1 : k; bool all = cc is LT or GE ? less(r.hi, k) : upto(r.hi, k), none = cc is LT or GE ? !less(r.lo, k) : !upto(r.lo, k);          // up to `end` to the first goal, the rest to the second
                    if (all) add(0, r.lo, r.hi, w); else if (none) add(1, r.lo, r.hi, w); else { add(0, r.lo, end, w); add(1, end + 1, r.hi, w); }
                }
            } else {
                m.hit("a range test in a group"); to(true); long lo = C.prev.src.next.val, hi = lo + c.val;                                                                              // outside of lo..hi to the first goal
                for (var r = ranges[i]; r is not null; r = r.next) {
                    if (less(r.hi, lo) || less(hi, r.lo)) { add(0, r.lo, r.hi, w); continue; } long p = r.lo; if (less(p, lo)) { add(0, p, lo - 1, w); p = lo; }
                    if (less(hi, r.hi)) { add(1, p, hi, w); add(0, hi + 1, r.hi, w); } else add(1, p, r.hi, w);
                }
            }
            ranges[i] = null;
        }
        static Range[] flat(Range? r) { var L = new List<Range>(); for (; r is not null; r = r.next) L.Add(r); return [.. L]; } S = [flat(ranges[n - 1]), flat(ranges[n])];
    } }

    // ---------------------------------------------------------------- the three forms
    long based, bitsOff, missing, step;
    /// <summary>BtSunflowerCheck 10044390: the values of one goal are a base with some bits free, or all but one of them: 0/1 the goal, 2/3 the goal with one value missing, -1 no</summary>
    int free() { unchecked {
        for (int s = 0; s < 2; s++) {
            var A = S[s]; if (A.Length < 2) return -1; long N = A.Sum(r => r.hi - r.lo + 1); if (N == 2) { if (pair(A[0].lo, A[1].lo) || pair(A[1].lo, A[0].lo)) return s; continue; }
            if (!power(N) && !power(N + 1)) continue; long b = (A.FirstOrDefault(r => upto(0, r.lo)) ?? A[0]).lo, bits = 0;
            foreach (var r in A) { long d = r.lo - b & mask, e = r.hi - b & mask, z = d ^ e; if (z != 0) e = one(top(z) + 1) - 1 | d; bits |= e; }
            bits &= mask; if (bits == -1) continue; long P = one(System.Numerics.BitOperations.PopCount(unchecked((ulong)bits))); if (under(N + 1, P)) continue; based = b; bitsOff = bits ^ mask; if (P == N) return s;
            foreach (var r in S[1 - s]) { long d = r.lo - b & mask, e = r.hi - b & mask; if (under(e, d) ? gap(0, e) || gap(d, mask) : gap(d, e)) return s + 2; } throw new Exception("btopt: no value is missing");
        }
        return -1;
    } }
    /// <summary>BtIsSunflowerOffsetAtFirstArg 10042610</summary>
    bool pair(long p, long q) { long d = unchecked(q - p) & mask; if (!power(d)) return false; based = p; bitsOff = ~d & mask; return true; }
    /// <summary>BtFindMissingFloret 10042350: a value of the pattern between a and b</summary>
    bool gap(long a, long b) {
        if (a == b) { if ((bitsOff & a) != 0) return false; missing = unchecked(based + a) & mask; return true; } long t = bitsOff & b; if (t != 0) b |= one(top(t)) - 1; long c = ~bitsOff & b; if (under(c, a)) return false; missing = unchecked(based + c) & mask; return true;
    }
    /// <summary>BtCheckArithmeticSeries 10043900: more than two single values with the same distance, a power of two</summary>
    int series() { unchecked {
        for (int s = 0; s < 2; s++) { var A = S[s]; if (A.Length < 3) continue; long d = A[1].lo - A[0].lo; if ((d - 1 & d) != 0 || A.Any(r => r.lo != r.hi) || Enumerable.Range(1, A.Length - 1).Any(k => A[k].lo - A[k - 1].lo != d)) continue; step = d; return s; } return -1;
    } }
    readonly int[][] choice = [[], []];
    /// <summary>BtOptimalSplit 100436f0 with getIntervalCost 100438c0: what the ranges of a goal cost when neighbours within 64 values may share one bit test, and from which range on the one that ends here is shared</summary>
    long price(int s) {
        long cost(Range r) => r.lo == r.hi || r.lo == min || r.hi == max ? 2 : 3; var A = S[s]; var C = choice[s] = [.. Enumerable.Range(0, A.Length)]; if (A.Length <= 2) return A.Sum(cost);
        var P = new long[A.Length + 1]; int j = 0; for (int i = 0; i < A.Length; i++) { while (j <= i && !under(unchecked(A[i].hi - A[j].lo), 0x40)) j++; long c = P[i] + cost(A[i]); if (j <= i && P[j] + 5 < c) { P[i + 1] = P[j] + 5; C[i] = j; } else P[i + 1] = c; } return P[^1];
    }
    /// <summary>a part of the third form: a range, or a bit mask with what is taken from the variable first</summary>
    sealed record Part(bool bits, long a, long b, long w);
    /// <summary>BtCodeGenBasedOnMatch 10043370, from the last range to the first, then sorted by weight as the C library's qsort does it</summary>
    List<Part> parts(int s) { unchecked {
        var L = new List<Part>(); var A = S[s]; for (int i = A.Length - 1; i >= 0; i--) {
            int j = choice[s][i]; if (j == i) { L.Add(new(false, A[i].lo, A[i].hi, A[i].w)); continue; } m.hit("a bit mask"); long shift = 63 - A[i].hi, bits = 0, w = 0, lo = A[j].lo;
            for (int k = i; k >= j; k--) { long p = A[k].lo + shift & 0xffff, q = A[k].hi + shift & 0xffff; bits |= p == q ? one(p) : one(q + 1) - one(p); w = Math.Max(w, A[k].w); }
            if (upto(0, lo) && less(A[i].hi, 0x40)) L.Add(new(true, (long)(unchecked((ulong)bits) >> (int)shift), 0, w)); else { m.hit("a bit mask with a base"); L.Add(new(true, (long)(unchecked((ulong)bits) >> (int)(shift + lo)), -lo, w)); } i = j;
        }
        Sort.quick(L, (a, b) => b.w.CompareTo(a.w)); return L;
    } }

    // ---------------------------------------------------------------- writing. Every new block goes in front of `here`, the branch leads to a goal that is not the next block
    Bl here = new(m, 0), yes = new(m, 0), no = new(m, 0); Group G = null!;
    Tu name(long t) { var a = m.make(2, G.v.cls is 3 or 4 or 5 or 6 ? 0x4fc : 0x4fd, t); a.sym = G.v; return a; }
    /// <summary>MakeBlock, InsertBefore and FgInsertBlock 10045860: a new block in front of another one</summary>
    Bl block(Bl x) {
        var k = m.make(0x19, 0x591, 0); k.before(x.first); var n = new Bl(m, m.alloc(0xe0)); long pv = x.prev.p; m.w32(n.p, x.p); m.w32(n.p + 4, pv); m.w32(pv == 0 ? m.u32(m.func + 8) : pv, n.p); m.w32(x.p + 4, n.p);
        m.w32(n.p + 0x20, x.first.p); m.w16(n.p + 0xbe, 0); m.w32(n.p + 0x1c, k.p); m.w32(n.p + 0xb8, 0xffffffff); m.w16(n.p + 0xc0, 0xffff); m.w32(k.p + 0x28, n.p); if (pv != 0) m.w32(pv + 0x20, k.p); return n;
    }
    /// <summary>BtGetBlkLabel 10044760</summary>
    Tu label(Bl b) { var l = b.first.next; if (l.kind == 0x1a) return l; l = m.label(b.first, b); l.line = b.first.line; return l; }
    Tu behind(Tu x, Tu at) { x.after(at); return x; }
    Tu calc(long op, long t, Tu at, Tu a, Tu b) => behind(m.tmp(op, t, m.tu(0), a, b), at);
    /// <summary>MakeTmpCompare 10163110 and MakeBranch 10111740</summary>
    Tu compare(long op, long t, Tu at, Tu a, Tu b) { var f = m.temp(0x9000); var r = m.reg(0x9000, f); m.w32(r.p + 0x28, f.p); var x = behind(m.ins(op, t, r, m.tu(0), a, b), at); f.def = x; return x; }
    Tu branch(long cc, Tu to, Tu c) { var x = m.jump(to, c); x.op = BRANCH; x.cc = x.cc & ~0x1fL | cc; x.src.next = m.use(c.dst); m.w32(x.p + 0x3c, 1); return x; }

    /// <summary>BtCodeGen 10043d60</summary>
    void write(Group g) {
        G = g; values(g); var next = g.last.next; long T = g.type, U = 0x2000 | g.type & 0xfff; Bl? kept = null; if (g.low != next) { kept = g.last.to().First().to; g.cost--; next = g.last; }          // the last block is only a jump: it stays for its goal
        int f = -1, s = -1, r = -1; if (S[0].Length > 0 && S[1].Length > 0 && (f = free()) < 0 && (s = series()) < 0) { long p = price(0), q = price(1); if (p >= g.cost && q >= g.cost) { m.hit("a group stays"); return; } r = q < p ? 1 : 0; }
        m.w8(m.tls + 0xde50, 1); if (!g.widened.no) { m.hit("a conversion in front of a group"); g.widened.remove(); g.widened.after(start); start = g.widened; }
        if (S[1].Length == 0) { m.hit("a group always leads to the first goal"); m.jump(label(g.low), start); return; } if (S[0].Length == 0) { m.hit("a group always leads to the second goal"); m.jump(label(g.high), start); return; }
        if (kept is not null) { m.hit("a group ends in a jump"); if (kept == g.low) g.low = next; else if (kept == g.high) g.high = next; }
        if (f >= 0) {                                                                            // ((v - base) & ~free) == 0
            m.hit($"base with free bits {f}"); var a = name(T); Bl at = next, one = g.low, two = g.high;
            if (f > 1) { var n = block(next); var c = compare(COMPARE, T, n.first, a, m.num(T, missing)); bool own = next == g.low; branch(f != (own ? 2 : 3) ? 2 : 1, label(own ? g.high : g.low), c); one = at = n; if (f != 2) two = g.low; }
            here = block(at); var x = calc(ADD, U, here.first, a, m.num(T, unchecked(-based))); x = calc(AND, U, x, x.dst, m.num(U, bitsOff)); x = compare(COMPARE, U, x, x.dst, m.num(T, 0));
            if (at == one) branch(f != 1 ? 2 : 1, label(two), x); else branch(f != 0 ? 2 : 1, label(one), x);
        } else if (s >= 0) {                                                                     // w = v - first; w <= last - first && (w & step - 1) == 0
            m.hit("a constant step"); here = block(next); var a = name(T); var w = m.variable(T); (yes, no) = s == 0 ? (g.low, g.high) : (g.high, g.low); var A = S[s];
            var x = behind(m.ins(SUB, T, w, m.tu(0), a, m.num(T, A[0].lo)), here.first); x = compare(COMPARE, U, x, x.dst, m.num(U, unchecked(A[^1].lo - A[0].lo))); x = branch(GT, label(no), x);
            x = calc(AND, T, x, w, m.num(T, unchecked(step - 1))); x = compare(COMPARE, T, x, x.dst, m.num(T, 0)); if (next == yes) branch(NE, label(no), x); else branch(EQ, label(yes), x);
        } else {
            m.hit("ranges and masks"); var L = parts(r); (yes, no) = r == 0 ? (g.low, g.high) : (g.high, g.low); here = g.low.id < g.high.id ? g.low : g.high; for (int k = L.Count - 1; k >= 0; k--) part(L[k], T, U);
        }
        m.jump(label(here), start);
    }
    /// <summary>BtCreateBlk 10043560: one part of the third form</summary>
    void part(Part p, long T, long U) {
        var goal = yes; if (p.bits) test(BIT, LT, p.a, p.b, T, U); else if (p.a == p.b) test(COMPARE, EQ, p.a, 0, T, U); else if (p.a != min && p.b != max) test(SUB, LE, p.a, p.b, T, U);
        else { if (p.b != max) { test(COMPARE, LE, p.b, 0, T, U); yes = here; } if (p.a != min) test(COMPARE, GE, p.a, 0, T, U); }
        yes = goal; no = here;
    }
    /// <summary>BtCreateCmpJccBlk 10043a10</summary>
    void test(long op, long cc, long a, long b, long T, long U) {
        Tu to; if (here == yes) { to = label(no); cc = cc switch { EQ => NE, LT => GE, GT => LE, LE => GT, GE => LT, _ => EQ }; } else to = label(yes); var n = block(here); var w = name(T); Tu x;
        if (op == SUB) { x = calc(SUB, T, n.first, w, m.num(T, a)); x = compare(COMPARE, U, x, x.dst, m.num(U, unchecked(b - a))); } else if (op == COMPARE) x = compare(COMPARE, T, n.first, w, m.num(T, a));
        else {
            x = n.first; if (b != 0) { var y = m.variable(T); x = behind(m.ins(SUB, T, y, m.tu(0), w, m.num(T, unchecked(-b))), x); w = x.dst; } x = compare(COMPARE, U, x, w, m.num(U, top(a))); x = branch(GT, label(no), x);
            long t = m.glob(a >>> 32 == 0 && (U & 0xfff) <= 4 ? 0x103e7914 : 0x103e7918); if (t != U) { m.hit("a bit mask of another width"); var y = m.variable(t); x = behind(m.ins(CONVERT, t, y, m.tu(0), w), x); w = y; } x = compare(BIT, t, x, m.num(t, a), w);
        }
        branch(cc, to, x); here = n;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
}
/// <summary>the C library's qsort (up to 8 entries: the greatest goes to the end, again and again), because equal entries keep no order in it</summary>
static class Sort {
    public static void quick<X>(List<X> L, Comparison<X> c) {
        void swap(int a, int b) => (L[a], L[b]) = (L[b], L[a]); var open = new Stack<(int, int)>(); if (L.Count > 1) open.Push((0, L.Count - 1));
        while (open.Count > 0) {
            var (lo, hi) = open.Pop(); while (true) {
                if (hi - lo + 1 <= 8) { for (; hi > lo; hi--) { int t = lo; for (int p = lo + 1; p <= hi; p++) if (c(L[p], L[t]) > 0) t = p; swap(t, hi); } break; }
                int mid = lo + (hi - lo + 1) / 2; if (c(L[lo], L[mid]) > 0) swap(lo, mid); if (c(L[lo], L[hi]) > 0) swap(lo, hi); if (c(L[mid], L[hi]) > 0) swap(mid, hi); int l = lo, h = hi;
                while (true) { if (mid > l) do l++; while (l < mid && c(L[l], L[mid]) <= 0); if (mid <= l) do l++; while (l <= hi && c(L[l], L[mid]) <= 0); do h--; while (h > mid && c(L[h], L[mid]) > 0); if (h < l) break; swap(l, h); if (mid == h) mid = l; }
                h++; if (mid < h) do h--; while (h > mid && c(L[h], L[mid]) == 0); if (mid >= h) do h--; while (h > lo && c(L[h], L[mid]) == 0);
                if (h - lo >= hi - l) { if (lo < h) open.Push((lo, h)); if (l < hi) { lo = l; continue; } } else { if (l < hi) open.Push((l, hi)); if (lo < h) { hi = h; continue; } } break;
            }
        }
    }
}
