/// <summary>rclow: a loop counter that ran down to 0 and is read behind its loop</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many readers spent() gave the constant 0</summary>
        public long spents;
        /// <summary>`dec r; jne back`, and r is read behind the loop.  A loop that counts to a fixed number of rounds gets a counter of the compiler that runs down to 0; behind the loop its register is known to hold 0, and CleanSsaMdSubstConst 1013f7e0
        /// (CleanSsaProveDef1EqLeaf 1013f8b0) reads a constant of the source out of it: `*p = 0` becomes `mov [p],r`, an argument 4 becomes `lea edx,[r+4]`, the `xor r,r` of a zero that took the same register goes (probes z5: e4, e9).
        /// The source has the constant there; read as the counter, the loop would need a variable that lives on.  The 400 big functions have 173 such loops; a reader behind one was found in 13 functions (scan of the bytes, some of the hits are false).  Option spnt: "0" off</summary>
        void spent() {
            spents = 0; if ((opts.Get("spnt") is { IsNone: false } f ? (string)f : env("RC_SPNT") ?? "1") == "0") return; scan();
            var P = new Dictionary<long, List<long>>(); foreach (long i in order) foreach (long n in goes(i)) { if (!P.TryGetValue(n, out var L)) P[n] = L = []; L.Add(i); }
            static N open(N n) { while (n is { op: "cv" } && n.a[0] is { } m && m.T.c != 5 && n.T.c != 5) n = m; return n; }
            foreach (long i in order.ToList()) {
                var b = B[i]; if (b.S.Count < 2 || b.S[^1] is not { kind: "br" } j || j.e is not { op: "cmp" } c || c.i is not (1 or 2) || c.a[1] is not { op: "c" } z || z.x != 0 || b.next is null || open(c.a[0]!) is not { op: "r", isi: true } r) continue;
                long v = r.i, back = c.i == 2 ? (long)j.x : b.next.Value, exit = c.i == 2 ? b.next.Value : (long)j.x; if (back == exit || pweb.Contains(v)) continue;
                var d = b.S.LastOrDefault(s => s.kind == "def" && s.d.IsInt && s.dw == v); if (d?.e is not { } e || open(e) is not { op: "b" } q || open(q.a[0]!) is not { op: "r", isi: true } u || u.i != v || q.a[1] is not { op: "c" } one || !(q.i == ADD && one.x == -1 || q.i == SUB && one.x == 1)) continue;
                var body = new HashSet<long> { i }; var W = new Stack<long>(); W.Push(i); bool loop = back == i; while (W.Count > 0) { long n = W.Pop(); if (n == back) { loop = true; continue; } foreach (long p in P.GetValueOrDefault(n) ?? []) if (body.Add(p)) W.Push(p); } if (!loop || body.Contains(exit) && !only(exit)) continue;
                var seen = new HashSet<long>(); var T = new Stack<long>(); T.Push(exit); var R = new List<N>();
                while (T.Count > 0) {
                    long n = T.Pop(); if (!seen.Add(n) || n == back) continue; bool set = false;
                    foreach (var s in B[n].S) { var here = s.nodes().Where(m => m.op == "r" && m.isi && m.i == v).ToList(); if (here.Count > 0 && from(n, s)) R.AddRange(here); if (s.kind == "def" && s.d.IsInt && s.dw == v) { set = true; break; } }
                    if (!set) foreach (long m in goes(n)) T.Push(m);
                }
                foreach (var n in R) { n.set(new N("c", null, (n.T.c == 0 ? 1 : n.T.c, n.T.n), 0)); spents++; }
                if (R.Count > 0) scan();
                bool only(long n) => (P.GetValueOrDefault(n) ?? []).All(p => p == i);
                // does nothing but this decrement reach statement s of block n?
                bool from(long n, St s) {
                    var S = B[n].S; for (int k = S.FindIndex(x => ReferenceEquals(x, s)) - 1; k >= 0; k--) if (S[k].kind == "def" && S[k].d.IsInt && S[k].dw == v) return false;
                    var done = new HashSet<long>(); var U = new Stack<long>(P.GetValueOrDefault(n) ?? []); if (U.Count == 0) return false;
                    while (U.Count > 0) { long m = U.Pop(); if (!done.Add(m)) continue; var g = B[m].S.LastOrDefault(x => x.kind == "def" && x.d.IsInt && x.dw == v); if (g is not null) { if (!ReferenceEquals(g, d)) return false; continue; } if (!P.TryGetValue(m, out var L)) return false; foreach (long p in L) U.Push(p); }
                    return true;
                }
            }
        }
    }
}
