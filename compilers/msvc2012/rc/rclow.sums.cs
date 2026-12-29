/// <summary>rclow: what the form of a sum or difference with a constant says about the variables around it</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many steps stepped() gave a second variable, how many statements inlined() moved to the load they read</summary>
        public long steps2, inlines;
        /// <summary>`add r,-C` that changes a variable in place (C not 1 or 128).  BuildAddr 10062950 makes the two-operand `sub` of variable - constant when the result goes into the same variable, and a `lea` when it goes
        /// into another one; LoFinalLower prints `lea r,[r-C]` as `add r,-C`.  So the difference went into a variable of its own, the uses behind it read that one, and the old variable took its value afterwards (`t = p - 1; f(*t); p = t;`, the
        /// same as `f(p[-1]); --p;`).  casts() has the same for a conversion behind a null test.  Option step2: "0" off</summary>
        void stepped() {
            steps2 = 0; if (opts.Get("step2") == "0") return; scan(); bool any = false;
            foreach (long i in order.ToList()) {
                var S = B[i].S;
                for (int p = 0; p < S.Count; p++) {
                    var s = S[p];
                    if (s.kind != "def" || !s.d.IsInt || !s.alt.IsNone || s.k < 0 || s.k >= ins.Count || ins[s.k] is not { mn: "add" } x || x.ops[0].k != "r" || x.ops[1] is not { k: "i" }) continue;
                    long v = s.dw; if (s.e is not { op: "b" } e || e.i != ADD && e.i != SUB || e.a[0] is not { op: "r" } r || r.i != v || e.a[1] is not { op: "c" } c) continue;
                    long by = e.i == ADD ? (long)(Int)c.x : -(long)(Int)c.x; if (by is >= -1 or -128 || dfn.Get(v, []).Count < 2 && !pweb.Contains(v)) continue;
                    // the readers behind it in this block, up to the next value of the variable
                    var U = new List<N>(); int q = p + 1; bool ends = false; for (; q < S.Count && !ends; q++) { U.AddRange(S[q].nodes().Where(n => n.op == "r" && n.i == v)); if (S[q].kind == "def" && S[q].d.IsInt && S[q].dw == v) ends = true; }
                    if (U.Count == 0 && !ends && S.Skip(p + 1).All(t => t.kind == "br") && aside(i, p, s, v, r.T)) { steps2++; any = true; scan(); break; }
                    if (U.Count == 0) continue; bool on_ = !ends && livein(v, i); if (!on_ && !ends && U.Count < 2) continue;
                    long w = @new((cls[v], size[v])); foreach (var n in U) n.x = w; s.d = w; steps2++; any = true;
                    if (on_) S.Insert(S.Count > 0 && S[^1].kind is "br" or "sw" or "ret" ? S.Count - 1 : S.Count, new St("def", v, new N("r", [], r.T, w), S[^1].k));
                }
            }
            if (any) scan();
        }
        /// <summary>`if (c) v = v - C;` without a use in the arm: every read the difference reaches gets a variable that holds v on the other way (`t = c ? v - C : v`).  The block in front of the arm has to stand on every way to these reads, and no value set behind it may reach them.
        /// One variable in the source gives the same `add r,-C` when it still is a copy of a parameter there (the copy is put in first): both forms are possible then, and both give the same code</summary>
        bool aside(long i, int p, St s, long v, Ty T) {
            if (B[i].pred.Count != 1) return false; var P = B[B[i].pred[0]]; if (P.S.Count == 0 || P.S[^1].kind != "br" || goes(P.id).Count != 2) return false; long J = goes(P.id).First(b => b != i); if (goes(i).Count != 1 || goes(i)[0] != J) return false;
            var U = reached(v, s, new Set<Id>(dfn.Get(v, []).Where(d => !ReferenceEquals(d.Item3, s)).Select(d => new Id(d.Item3)))); if (U.Count == 0) return false;
            var free = new HashSet<long>(); var W = new Stack<long>(); if (order[0] != P.id) W.Push(order[0]); while (W.Count > 0) { long j = W.Pop(); if (j != P.id && B.Has(j) && free.Add(j)) foreach (long n in goes(j)) W.Push(n); }
            var R = use.Get(v, []).Where(u => U.Has((u.Item1, u.Item2))).ToList(); if (R.Count == 0 || R.Any(u => u.Item1 == i || u.Item1 == P.id || free.Contains(u.Item1))) return false;
            // and no other value of v that is set behind the block in front gets there: it would be lost
            var uses = R.Select(u => u.Item4).ToHashSet(ReferenceEqualityComparer.Instance);
            foreach (var (b, _, d) in dfn.Get(v, []).Select(d => (d.Item1, d.Item2, d.Item3)).Where(d => !ReferenceEquals(d.Item3, s) && d.Item1 != P.id).ToList()) {
                var seen = new HashSet<long>(); var T9 = new Stack<(long, int)>(); T9.Push((b, B[b].S.FindIndex(x => ReferenceEquals(x, d)) + 1));
                while (T9.Count > 0) {
                    var (j, from) = T9.Pop(); bool set = false;
                    for (int q = from; q < B[j].S.Count && !set; q++) { var x = B[j].S[q]; if (x.nodes().Any(n => uses.Contains(n))) return false; set = x.kind == "def" && x.d.IsInt && x.dw == v; }
                    if (!set) foreach (long n in goes(j)) if (n != P.id && B.Has(n) && seen.Add(n)) T9.Push((n, 0));
                }
            }
            long w = @new((cls[v], size[v])); foreach (var u in R) u.Item4.x = w; s.d = w; P.S.Insert((int)P.S.Count - 1, new St("def", w, new N("r", [], T, v), P.S[^1].k)); return true;
        }
        /// <summary>`mov r,[p]; .. add p,1; .. sub r,C`: a `sub` in the register of its operand is variable - constant where the variable has a link to its definition (BuildAddr 10062950: without one it is a `lea`, printed as `add r,-C` when both
        /// registers are one).  A value the source had put into a variable of its own, because something changes p before it is read, has none: GoptSingleUseCopyProp 1010c770 could not move it.  So the load stood in the expression, and the
        /// statement that uses it in front of the ones that change p.  Option inl1: "0" off</summary>
        void inlined() {
            inlines = 0; if (opts.Get("inl1") == "0") return; scan(); bool any = false;
            foreach (long i in order) {
                var S = B[i].S;
                for (int p = 0; p < S.Count; p++) {
                    var s = S[p]; if (s.kind != "def" || !s.d.IsInt || !s.alt.IsNone || s.k < 0 || s.k >= ins.Count || s.e is null || !s.e.walk().Any(n => n.op == "m") || s.e.walk().Any(n => n.op is "call" or "in" or "vol")) continue;
                    long v = s.dw; if (dfn.Get(v, []).Count != 1 || use.Get(v, []) is not { Count: 1 } U || U[0].Item1 != i || pweb.Contains(v)) continue; int q = (int)U[0].Item2; if (q < p + 2 || q >= S.Count) continue;
                    var x = ins[s.k]; if (x.ops.Count == 0 || x.ops[0].k != "r") continue; string r = x.ops[0].reg!; long k = s.k + 1, end = B0[blk[s.k]].end; while (k < end && !reads(ins[k]).Has(r) && !written(ins[k]).Contains(r)) k++;
                    if (k >= end || ins[k] is not { mn: "sub" } y || y.ops[0].k != "r" || y.ops[0].reg != r || y.ops[1].k != "i" || y.ops[1].val is < 2 or 128) continue;
                    var t = S[q]; var sum = t.nodes().FirstOrDefault(n => n.op == "b" && n.i is ADD or SUB && n.a[0] is { op: "r" } a && a.isi && a.i == v && n.a[1] is { op: "c" }); if (sum is null || t.kind is not ("def" or "store") || effect(t.e!)) continue;
                    var between = S.Skip(p + 1).Take(q - p - 1).ToList(); if (between.Any(b => b.kind != "def" || !b.d.IsInt || !b.alt.IsNone || b.nodes().Any(n => n.op is "call" or "in" or "vol" || n.op == "m" && t.kind == "store"))) continue;
                    var W = between.Select(b => b.dw).ToHashSet(); if (t.nodes().Any(n => n.op == "r" && n.isi && W.Contains(n.i)) || t.kind == "def" && (W.Contains(t.dw) || between.Any(b => b.nodes().Any(n => n.op == "r" && n.isi && n.i == t.dw)))) continue;
                    sum.a[0] = s.e; S.RemoveAt(q); S[p] = t; inlines++; any = true; scan();
                }
            }
            if (any) scan();
        }
        /// <summary>is variable v read behind block i before it gets another value?</summary>
        bool livein(long v, long i) {
            var seen = new HashSet<long>(); var T = new Stack<long>(goes(i));
            while (T.Count > 0) {
                long j = T.Pop(); if (!seen.Add(j) || !B.Has(j)) continue; bool set = false;
                foreach (var s in B[j].S) { if (s.nodes().Any(n => n.op == "r" && n.isi && n.i == v)) return true; if (s.kind == "def" && s.d.IsInt && s.dw == v) { set = true; break; } }
                if (!set) foreach (long n in goes(j)) T.Push(n);
            }
            return false;
        }
    }
}
