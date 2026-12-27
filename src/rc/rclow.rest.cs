/// <summary>the rest loop of an unrolled or vectorized loop (rcfn.Fn.unroll) in the form the source had</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>LurClassifyDo 100869c0 takes only a loop that counts up to its limit, and what the later passes make of the rest loop hides that: the limit test became a down counter, and a pointer that steps through the
        /// array starts at the address of one member (LurTryStrengthReduceVar 1004a8c0).  Both go back.  And a loop of unknown length that only copies is unrolled for its float instructions alone (LurDetermineDoUnrollAmount
        /// 10086ac0: as many loads as stores and no float: no), so its copies of 4 bytes, which go through general registers, are floats</summary>
        void rest() {
            if (fn.unrolls == 0 || opts.Get("unr") == "0") return;
            scan();
            foreach (long l in order.ToLst()) {
                if (B[l].S.Count == 0 || B[l].S[-1] is not { kind: "br" } br || !br.x.IsInt || order.Index((long)br.x) is var hi && hi > order.Index(l)) continue;
                var In = set(order.Cut(order.Index((long)br.x), order.Index(l) + 1));
                signed(br);
                counted(br, In);
                foreach (long p in dfn.Keys.ToLst()) unbiased(p, In);
                var N = In.SelectMany(i => B[i].S).ToLst();
                if (!N.Any(s => s.nodes().Any(n => n.T.c == 5))) {
                    long loads = N.Sum(s => s.trees().SelectMany(t => t.walk()).Count(n => n.op == "m")), stores = N.Count(s => s.kind == "store");
                    if (loads == 2 * stores || loads == stores)
                        foreach (var s in N) if (s.kind == "store" && s.dn is { op: "m" } d && s.e is { op: "m" } e && d.T.n == 4 && e.T.n == 4) (d.T, e.T) = ((5, 4), (5, 4));
                }
                scan();
            }
        }
        /// <summary>the tests in front of an unrolled loop that its rest test asks again (Fn.unroll)</summary>
        void asked() {
            if (opts.Get("unr") == "0") return;
            foreach (long i in fn.twice) {
                if (!B.Has(i) || B[i].S.Count == 0 || B[i].S[-1] is not { kind: "br" } br || !br.x.IsInt) continue;
                long t = (long)br.x;
                B[i].S.Pop();
                B[i].succ = new(B[i].succ.Where(x => x != t));
                B[t].pred = new(B[t].pred.Where(x => x != i));
            }
        }
        /// <summary>what the index 0 leaves of a start `i * 72`, when the constants have gone to their readers</summary>
        void starts() {
            if (fn.unrolls == 0 || opts.Get("unr") == "0") return;
            foreach (long i in order) foreach (var s in B[i].S) if (s.kind == "def" && s.e is { op: not "c" } e0 && number(e0) is Int v0) s.e = C(v0, e0.T.n);     // what the index 0 leaves of a start `i * 72`
            settle();
        }
        /// <summary>the value of a sum or product of constants</summary>
        static Int? number(N n) {
            if (n.op == "c") return n.x.IsInt ? (Int)n.x : null;
            if (n.op == "cv") return number(n.a[0]!);
            if (n.op == "ea" && n.mem.va is null && n.mem.so is null) {
                Int v = n.mem.d;
                if (n.a[0] is N p) { if (number(p) is not Int q) return null; v += q; }
                if (n.a[1] is N p1) { if (number(p1) is not Int q1) return null; v += q1 << (int)n.mem.s; }
                return v;
            }
            if (n.op != "b" || n.i is not (ADD or SUB or MUL or SHL) || number(n.a[0]!) is not Int a || number(n.a[1]!) is not Int b) return null;
            return n.i == ADD ? a + b : n.i == SUB ? a - b : n.i == MUL ? a * b : a << (int)b;
        }
        /// <summary>`i &lt; n` of 8 bytes, signed, with a limit that is the zero extension of a byte or word: n is signed (its extension needs no instruction, because it is never negative)</summary>
        void signed(St br) {
            if (br.e is not { op: "cmp", T: { c: 1, n: 8 } } t || t.a[1] is not { op: "cv" } v || v.a[0] is not { op: "r", T: { n: 4 } } r || v.T.c != 2) return;
            var D = dfn.Get(r.i, []);
            if (D.Count == 0 || D.Any(q => q.Item3.e is not { op: "cv" } e || e.a[0]!.T.n >= 4 || e.a[0]!.T.c != 2)) return;
            foreach (var q in D) q.Item3.e!.T = (1, 4);
            cls[r.i] = 1;
            foreach (var (_, _, s, n) in use.Get(r.i, []).ToLst()) {
                n.T = (1, n.T.n);
                foreach (var m in s.nodes()) if (m.op == "cv" && ReferenceEquals(m.a[0], n) && m.T.n == 8) m.T = (1, 8);
            }
            scan();
        }
        /// <summary>`c = n - i0; do { ..; c--; } while (c != 0)` as `i = i0; do { ..; i++; } while (i &lt; n)`</summary>
        void counted(St br, Set<long> In) {
            if (br.e is not { op: "cmp" } t || t.i != 2 || t.a[0] is not { op: "r" } v || t.a[1] is not { op: "c" } z || z.x.Truth) return;
            long c = v.i; var D = dfn.Get(c, []); if (D.Count != 2 || use.Get(c, []).Count != 2) return;
            var (d0, d1) = In.Has(D[0].Item1) ? (D[1], D[0]) : (D[0], D[1]);
            if (In.Has(d0.Item1) || !In.Has(d1.Item1) || !steps(d1.Item3, c, out Int by) || by != -1) return;
            var e = d0.Item3.e!; while (e.op == "cv") e = e.a[0]!;
            Int i0 = 0; if (e.op == "b" && e.i is ADD or SUB && e.a[1] is { op: "c" } k) (i0, e) = (e.i == SUB ? (Int)k.x : -(Int)k.x, e.a[0]!);
            while (e.op == "cv") e = e.a[0]!;
            if (e.op != "r" || dfn.Get(e.i, []).Any(q => In.Has(q.Item1))) return;
            long n = e.i, z0 = size[n], sign = 0;
            foreach (long i in order) if (!In.Has(i) && B[i].S.Count > 0 && B[i].S[-1] is { kind: "br" } g && g.e is { op: "cmp" } q && q.walk().Any(x => x.op == "r" && x.i == n)) sign = q.i is 1 or 2 ? 2 : q.T.c;
            if (sign is not (1 or 2)) sign = cls.Get(n, 0) == 2 ? 2 : 1;
            long w = @new((sign, z0)); N r() => new("r", null, (sign, z0), w);
            (d0.Item3.d, d0.Item3.e) = (w, C(i0, z0));
            (d1.Item3.d, d1.Item3.e) = (w, rclow.B(ADD, r(), C(1, z0), z0, sign));
            br.e = new N("cmp", [r(), new N("r", null, (sign, z0), n)], (sign, z0), 3);
            scan();
        }
        static bool steps(St s, long w, out Int by) {
            by = 0;
            if (s.e is not { op: "b" } e || e.i is not (ADD or SUB) || e.a[0] is not { op: "r" } r || r.i != w || e.a[1] is not { op: "c" } k) return false;
            by = e.i == SUB ? -(Int)k.x : (Int)k.x;
            return true;
        }
        /// <summary>`p2 = p + C` in front of the loop, p used nowhere else: p2 starts at p, and what reads it adds C</summary>
        void unbiased(long p, Set<long> In) {
            var D = dfn.Get(p, []); if (D.Count != 2 || size.Get(p, 0) != 8) return;
            var (d0, d1) = In.Has(D[0].Item1) ? (D[1], D[0]) : (D[0], D[1]);
            if (In.Has(d0.Item1) || !In.Has(d1.Item1) || !steps(d1.Item3, p, out _)) return;
            var e = d0.Item3.e!; Int c; N b;
            if (e.op == "b" && e.i == ADD && e.a[1] is { op: "c" } k && e.a[0] is { op: "r" } r) (c, b) = ((Int)k.x, r);
            else if (e.op == "ea" && e.a[0] is { op: "r" } q && e.a[1] is null && e.mem.va is null && e.mem.so is null) (c, b) = (e.mem.d, q);
            else return;
            if (c == 0 || use.Get(b.i, []).Any(u => !ReferenceEquals(u.Item3, d0.Item3) && order.Index(u.Item1) > order.Index(d0.Item1))) return;
            var U0 = use.Get(b.i, []); var D1 = dfn.Get(b.i, []);
            if (!pweb.Contains(b.i) && D1.Count == 1 && U0.Count == 1) { D1[0].Item3.d = p; drop(d0.Item3); }       // the pointer itself: it stands in front of the guard
            else d0.Item3.e = new N("r", null, (1, 8), b.i);
            foreach (var (_, _, s, n) in use.Get(p, []).ToLst()) {
                if (ReferenceEquals(s, d1.Item3)) continue;
                bool done = false;
                foreach (var m in s.nodes().ToLst())
                    if (!done && m.op is "m" or "ea" && ReferenceEquals(m.a[0], n)) { m.x = new Mem(m.mem.s, m.mem.d + (long)c, m.mem.va, m.mem.so); done = true; }
                if (!done) n.set(rclow.B(ADD, new N("r", null, n.T, p), C(c, 8), 8, 1));
                foreach (var t in s.trees()) tidy(t);
            }
            scan();
            // `lea v,[p2 - C]` in the loop computes the start again: the source had it in a variable (`T* v = p; if (v) ..`), and what it reads it reads through that
            foreach (var (_, _, s, n) in use.Get(p, []).ToLst()) {
                if (s.kind != "def" || !ReferenceEquals(s.e, n) || dfn.Get(s.dw, []).Count != 1) continue;
                own1.Add(s.dw);
                var ok = holds([new Id(s)], [new Id(d1.Item3)]);
                foreach (var (i, j, q, m) in use[p]) if (!ReferenceEquals(q, s) && !ReferenceEquals(q, d1.Item3) && ok.Has((i, j))) m.x = s.d;
                scan();
                nested(s.dw, c, In);
                return;
            }
            nested(p, c, In);
        }
        /// <summary>which member address the stepped pointer sits on says how the source reached the members.  LoptStrengthReduce 1015e900 takes the addresses of a round from the last one in the loop to the first
        /// (LoptFindCandidates 1010e7f0 pushes, LoptGetCandidate pops) and appends their starts to the landing pad; an address of an address (q + X, then + m) is found one round later, so its start stands behind the
        /// others; LoptCombineInductionVariables 1015f1c0 begins at the end of the landing pad, and with equal uses the next start absorbs the one in hand: the second address found in the LAST round stays.  All members read
        /// through one pointer: the second member address.  Any other one: the object two member addresses before it was reached through a pointer of its own (a nested object with a copy constructor)</summary>
        void nested(long v, Int c, Set<long> In) {
            if (opts.Get("unr") == "f") return;
            var M = new Lst<(long, long, St, N, long)>();
            foreach (long i in order) if (In.Has(i)) foreach (var (j, s) in enumerate(B[i].S))
                foreach (var m in s.nodes()) if (m.op == "m" && m.a[0] is { op: "r" } r && r.i == v && m.a[1] is null && m.mem.va is null && m.mem.so is null) M.Add((i, j, s, m, m.mem.d));
            var A = once(M.Select(y => y.Item5).Where(d => d != 0)).ToLst(); long at = A.Index((long)c);
            if (at < 2) return;
            long X = A[at - 2]; var K = M.Where(y => y.Item5 == X || y.Item5 == A[at - 1] || y.Item5 == A[at]).ToLst(); long b = K[0].Item1;
            if (K.Any(y => y.Item1 != b) || X > A[at - 1] || A[at - 1] > A[at]) return;
            long x = @new((1, 8)); own1.Add(x);
            foreach (var (_, _, _, m, d) in K) { m.a[0]!.x = x; m.x = new Mem(m.mem.s, d - X, null, null); }
            B[b].S.Insert(K.Select(y => y.Item2).Min(), new St("def", x, rclow.B(ADD, new N("r", null, (1, 8), v), C(X, 8), 8, 1), K[0].Item3.k));
            scan();
        }
        /// <summary>variables that stay though they are only copies</summary>
        readonly Set<long> own1 = [];
    }
}
