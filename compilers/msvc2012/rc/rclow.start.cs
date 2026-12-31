/// <summary>rclow: the start value of a counter that comes out of the register of a constant</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many counters freshstart() set in front of their loop</summary>
        public long starts0;
        /// <summary>`for (..) { for (i = 0; i &lt; n; i++) .. }` beside other uses of 0: CmdIdentifyImmedCandidates 10067bc0 (GrgRewriteImmedAsReg 10188c00) puts a constant with several users into one register for the whole function, `i = 0` becomes a copy
        /// of it, and NColCombineLifetimes 101475b0 joins the two where they do not meet.  Then no instruction stands in front of the inner loop: the register is set at the start of the function and once more behind the loop, for the next turn.
        /// The lifter reads one variable with two far start values.  The sign: from outside the loop only settings with one and the same constant reach its head, and at least two of them (one of them behind the loop, in the loop around it).
        /// The counter is set in front of the loop, in front of its entry test; the far settings go when nothing reads them any more.  Option strt: "0" off, "1" at least two settings (default), "2" a single setting in another block too</summary>
        void freshstart() {
            starts0 = 0; string how = opts.Get("strt") is { IsNone: false } f ? (string)f : env("RC_STRT") ?? "1"; if (how == "0") return; scan();
            var P = new Dictionary<long, List<long>>(); foreach (long i in order) foreach (long n in goes(i)) { if (!P.TryGetValue(n, out var L)) P[n] = L = []; L.Add(i); }
            var at = new Dictionary<long, int>(); foreach (long i in order) at[i] = at.Count; bool any = false;
            foreach (long h in order.ToList()) {
                if (!P.TryGetValue(h, out var IN)) continue; var body = new HashSet<long> { h }; var W = new Stack<long>(IN.Where(b => at[b] >= at[h])); if (W.Count == 0) continue;
                bool whole = true; while (W.Count > 0) { long b = W.Pop(); if (!body.Add(b)) continue; if (at[b] < at[h]) { whole = false; break; } foreach (long p in P.GetValueOrDefault(b) ?? []) W.Push(p); } if (!whole) continue;    // a way into the middle: no loop of its own
                var E = IN.Where(b => !body.Contains(b)).ToList(); if (E.Count != 1) continue; var e = B[E[0]];
                foreach (long v in body.SelectMany(b => B[b].S).Where(s => s.kind == "def" && s.d.IsInt && s.alt.IsNone && s.e is { op: "b" } x && x.a[0] is { op: "r" } r && r.isi && r.i == s.dw && s.e.T.c != 5).Select(s => s.dw).Distinct().ToList()) {
                    if (pweb.Contains(v) || !first(v, h)) continue; var D = new List<(long b, St s)>(); if (!before(v, e.id, D) || D.Count == 0 || D.Any(d => body.Contains(d.b) || d.s.e is not { op: "c" } || d.s.d is { IsNone: true } || !d.s.x.IsNone)) continue;
                    var c = D[0].s.e!; if (D.Any(d => (Int)d.s.e!.x != (Int)c.x || d.s.e.T != c.T) || D.Any(d => d.b == e.id) || D.Count < 2 && how != "2") continue;
                    int q = e.S.Count > 0 && e.S[^1].kind is "br" or "sw" ? (int)e.S.Count - 1 : (int)e.S.Count; if (q < e.S.Count && e.S[q].nodes().Any(n => n.op == "r" && n.isi && n.i == v)) continue;
                    e.S.Insert(q, new St("def", v, c.copy(), q > 0 ? e.S[q - 1].k : e.S.Count > q ? e.S[q].k : -1)); starts0++; any = true;
                    foreach (var (b, s) in D) if (!readbehind(v, b, s)) B[b].S.Remove(s); scan();
                }
            }
            // `v = 0; if (n > 0) { v = 0; do ..`: the variable holds the constant already.  GoptOptimizeInstr 1005a7a0 gives the second setting the number of the first; written twice the variable has two lives for the allocator.  Only from one block to the next: a far second setting is an instruction of its own in the bytes and stays
            if (how != "3") foreach (long i in order) for (int p = 0; p < B[i].S.Count; p++) {
                var s = B[i].S[p]; if (!plainset(s)) continue; long v = s.dw; if (pweb.Contains(v)) continue; var D = new List<(long b, St s)>();
                var q = B[i].S.Take(p).LastOrDefault(t => t.kind == "def" && t.d.IsInt && t.dw == v); if (q is not null) D.Add((i, q)); else if (i == order[0] || !P.TryGetValue(i, out var L)) continue; else if (!L.All(b => before(v, b, D))) continue;
                if (D.Count != 1 || D[0].b != i && !(L1(i) is { } u && u == D[0].b) || D.Any(d => ReferenceEquals(d.s, s) || !plainset(d.s) || (Int)d.s.e!.x != (Int)s.e!.x || d.s.e.T != s.e.T)) continue; B[i].S.RemoveAt(p--); starts0++; any = true;
            }
            long? L1(long i) => P.TryGetValue(i, out var L) && L.Distinct().Count() == 1 ? L[0] : null;
            static bool plainset(St s) => s.kind == "def" && s.d.IsInt && s.alt.IsNone && s.x.IsNone && s.e is { op: "c" };
            if (any) scan();
            // is v read in block i and behind it before it is set?
            bool first(long v, long i) { foreach (var s in B[i].S) { if (s.nodes().Any(n => n.op == "r" && n.isi && n.i == v)) return true; if (s.kind == "def" && s.d.IsInt && s.dw == v) return false; } return livein(v, i); }
            // the settings of v that reach the end of block i; false: the start of the function reaches it as well
            bool before(long v, long i, List<(long, St)> D) {
                var seen = new HashSet<long>(); var T = new Stack<long>(); T.Push(i);
                while (T.Count > 0) {
                    long b = T.Pop(); if (!seen.Add(b)) continue; var s = B[b].S.LastOrDefault(s => s.kind == "def" && s.d.IsInt && s.dw == v); if (s is not null) { D.Add((b, s)); continue; }
                    if (b == order[0] || !P.TryGetValue(b, out var L)) return false; foreach (long p in L) T.Push(p);
                }
                return true;
            }
            bool readbehind(long v, long b, St s) { int k = B[b].S.FindIndex(x => ReferenceEquals(x, s)) + 1; for (; k < B[b].S.Count; k++) { var x = B[b].S[k]; if (x.nodes().Any(n => n.op == "r" && n.isi && n.i == v)) return true; if (x.kind == "def" && x.d.IsInt && x.dw == v) return false; } return livein(v, b); }
        }
    }
}
