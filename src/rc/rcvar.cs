using System.Numerics;
using static rclow;
/// <summary>rcvar: one variable or two, a value held or read again (rules on the lifted statement list, methods of rclow.Lift)
///
/// pcopy   a parameter whose register is written again: the copy made at the entry is the parameter, the register a new variable
/// stay    a value made in front of a store is not carried behind it when the store changes a place the value was read from
/// reread  loads of a place that is updated from its own old value are written again (GoptOptimizeBlock shares them itself)
/// field   a variable that always equals a place in memory is that place
/// swaps   an argument register that only helps to exchange two others carries no argument
/// tags    an argument that comes out of a byte register is an object of one byte
/// hcopy   the value of a parameter with its address taken, used behind a call out of a register, is a variable
/// indvar  an address that moves with an index is the optimizer's (strength reduction): the source has the index only
/// truth4  width of a returned comparison: 4 bytes (`return a == b;` of a bool function) or 1 byte</summary>
public static partial class rcvar {
    public const long SHL = 0x530;

    public static readonly Set<string> LOW = ["rcx", "rdx", "r8", "r9", "r10", "r11"];

    /// <summary>is x, what a read names (the number of a variable, or a register that nothing set), one of the variables L</summary>
    internal static bool isin(Val x, Lst<long> L) => x.IsInt && L.Contains((long)x);
    /// <summary>the entry of d for x, what a read names; null: there is none</summary>
    internal static V? at<V>(Dict<long, V> d, Val x) where V : class => x.IsInt ? d.Get((long)x) : null;
    /// <summary>the number d holds for k, null: none</summary>
    internal static long? opt(Dict<long, long> d, long k) => d.TryGet(k, out long v) ? v : null;
    /// <summary>a place without base and index</summary>
    internal static bool none(Lst<rclow.N?> a) => a.Count == 2 && a[0] is null && a[1] is null;
}
public static partial class rclow {
    // rcvar.py:20
    public partial class Lift {
        public long pcopies, hcopies, rereads, fields, indvars, truths;

        // rcvar.py:21
        public bool on(string k) => opts.Get(k) != "0";

        // ---- parameters
        /// <summary>NCol: a parameter starts as `sym &lt;- register`.  `mov s, p` at the entry with p written again later and s never:
        /// s is the parameter, p a variable that starts with its value</summary>
        // rcvar.py:25
        public void pcopy() {
            pcopies = 0;
            if (!on("pcopy")) return;
            scan();
            long f = order[0];
            if (Py.on(B[f].pred)) return;
            foreach (var s in list(B[f].S)) {
                if (s.kind != "def" || s.e!.op != "r" || !rcvar.isin(s.e.x, pweb) || rcvar.isin(s.d, pweb)) continue;
                long P = s.e.i, C_ = s.dw;
                var D = dfn.Get(P, []);
                if (!Py.on(D) || dfn[C_].Count != 1 || rcvar.opt(size, P) != rcvar.opt(size, C_) ||
                        any(D, t => t.Item1 == f && t.Item2 < dfn[C_][0].Item2 || t.Item3.e!.op == "r" && (t.Item3.e.x == P || t.Item3.e.x == C_))) continue;
                var kill = set(D.Select(t => new Id(t.Item3)));
                var ok = holds([new Id(s)], kill);
                var U = list(use.Get(C_, []).Where(u => ok.Has((u.Item1, u.Item2))));
                if (!Py.on(U) && opts.Get("pcopy") != "all") {    // the old value is only needed behind the update: `old = a;`
                    pcopies += 1;
                    continue;
                }
                long n = pweb.Index(P);
                foreach (var (i, p, q, m) in use.Get(P, []))
                    if (ok.Has((i, p)) && !ReferenceEquals(q, s)) m.x = C_;
                pweb[n] = C_;
                (s.d, s.e.x) = (P, C_);
                pcopies += 1;
                scan();
                if (!reaches(s, P)) {
                    drop(s);
                    scan();
                }
            }
        }

        /// <summary>does any reader of w see the value the statement s gives it</summary>
        // rcvar.py:61
        public bool reaches(rclow.St s, long w) {
            var D = set(dfn.Get(w, []).Where(t => !ReferenceEquals(t.Item3, s)).Select(t => new Id(t.Item3)));
            var U = set(use.Get(w, []).Select(u => new Id(u.Item3)));
            long i0 = next(order.Where(i => any(B[i].S, q => ReferenceEquals(q, s))));
            var S = B[i0].S;
            Lst<(long, long)> todo = [(i0, next(enumerate(S).Where(t => ReferenceEquals(t.x, s))).i + 1)];
            Set<long> seen = [];
            while (Py.on(todo)) {
                var (i, p) = todo.Pop();
                bool broke = false;
                foreach (var q in B[i].S.Cut(p)) {
                    if (U.Has(new Id(q))) return true;
                    if (D.Has(new Id(q))) { broke = true; break; }
                }
                if (!broke)
                    foreach (long t in B[i].succ)
                        if (!seen.Has(t)) {
                            seen.Add(t);
                            todo.Add((t, 0));
                        }
            }
            return false;
        }

        /// <summary>a parameter whose address is taken lives in its home cell; its value still used out of a register behind a call is a
        /// variable set from it at the entry (nothing known about the cell outlives the call: GoptFindCopyValue)</summary>
        // rcvar.py:82
        public void hcopy() {
            hcopies = 0;
            if (!on("hcopy")) return;
            var b = B[order[0]];
            foreach (var s in list(b.S)) {
                if (s.kind != "store" || s.dn.op != "m" || !rcvar.none(s.dn.a) || s.dn.mem.va is not null || s.dn.mem.so is not long so || !homed.Has(so)) continue;
                long n = fdiv(so, 8) - 1;
                if (n >= pweb.Count || s.e!.op != "r" || s.e.x != pweb[n] || Py.on(dfn.Get(pweb[n]))) continue;
                long P = s.e.i, at = next(enumerate(b.S).Where(t => ReferenceEquals(t.x, s))).i;
                var U = list(use.Get(P, []).Where(u => !ReferenceEquals(u.Item3, s)));
                long C_ = next(enumerate(b.S).Where(t => t.i > at && any(t.x.trees(), effect)).Select(t => t.i), (long)b.S.Count);
                if (!any(U, u => u.Item1 != order[0] || u.Item2 >= C_)) continue;
                long K = @new((cls.Get(P, 0), size[P]));
                foreach (var u in U) u.Item4.x = K;
                var q = new St("def", K, new N("r", [], s.e.T, P), s.k);
                b.S[at] = q;
                hcopies += 1;
                scan();
            }
        }

        // ---- places
        /// <summary>the place in memory a variable with one definition was loaded from, or None</summary>
        // rcvar.py:110
        public rclow.N? origin(Val w) {
            var D = rcvar.at(dfn, w) ?? [];
            if (D.Count != 1 || rcvar.isin(w, pweb)) return null;
            var e = D[0].Item3.e!;
            while (e.op == "cv") e = e.a[0]!;
            return e.op == "m" ? e : null;
        }

        /// <summary>is s a store to a place that a variable in the compound value e was loaded from (`mov d,s; op d; ..; inc s`: the
        /// two-address update takes the last life of s, so e was made before it)</summary>
        // rcvar.py:120
        public bool kept_in(rclow.N e, rclow.St s) {
            if (s.kind != "store" || s.dn.op != "m" || e.op is "r" or "cv" or "c" or "m" || !on("stay")) return false;
            var w = set(e.walk().Where(n => n.op == "r").Select(n => n.x));
            foreach (var r in w) {
                var m = origin(r);
                if (m is not null && repr(m.a) == repr(s.dn.a) && m.x == s.dn.x) return true;
            }
            return false;
        }

        /// <summary>ids of the statements that end what is known about the place m</summary>
        // rcvar.py:132
        public Set<Id> stands(rclow.N m, Set<Id>? extra = null) {
            var rg = set(m.walk().Where(n => n.op == "r").Select(n => n.x));
            Set<Id> @out = [];
            foreach (long i in order)
                foreach (var s in B[i].S)
                    if (s.kind == "store" && (s.dn.op != "m" || alias(s.dn, m)) || s.kind == "def" && rg.Has(s.d) ||
                            any(s.trees(), effect))
                        @out.Add(new Id(s));
            return @out - (extra ?? []);
        }

        /// <summary>`x->n = x->n + 1` with other readers of the old value in front of it: every reader has its own load</summary>
        // rcvar.py:143
        public void reread() {
            rereads = 0;
            if (!on("reread")) return;
            foreach (long w in list(dfn.Keys)) {
                var m = origin(w);
                if (m is null || rcvar.none(m.a) && m.mem.va is null) continue;
                var (i0, p0, s0) = dfn[w][0];
                var U = use.Get(w, []);
                if (opts.Get("reread") == "near" && any(U, u => u.Item1 != i0)) continue;
                if (U.Count < 2 || !any(U, u => u.Item3.kind == "store" && u.Item3.dn.op == "m" && repr(u.Item3.dn.a) == repr(m.a) && u.Item3.dn.x == m.x &&
                        any(u.Item3.e!.walk(), t => ReferenceEquals(u.Item4, t)))) continue;
                var ok = holds([new Id(s0)], stands(m, [new Id(s0)]));
                if (!all(U, u => ok.Has((u.Item1, u.Item2)))) continue;
                foreach (var (_, _, q, n) in U) {
                    long c = n.T.c;
                    n.set(s0.e!.copy());
                    if (c is 1 or 2 && n.T.c is 0 or 1 or 2) n.T = (c, n.T.n);
                }
                foreach (var (_, _, q, _) in U)
                    foreach (var t in q.trees()) tidy(t);
                drop(s0);
                rereads += 1;
                scan();
            }
        }

        /// <summary>does the instruction of a definition only copy a register that got the computed value (`lea ecx, [r8-1]; mov r8d, ecx`)</summary>
        // rcvar.py:174
        public bool bycopy(rclow.St s) {
            var x = ins[s.k];
            return !(s.e!.op is "r" or "c") && x.mn == "mov" && x.ops[0].k == "r" && x.ops[1].k == "r";
        }

        /// <summary>a variable set by loads of one place and by values that are stored there at once: the place itself; the register that
        /// carries it round a loop is the compiler's (partial availability)</summary>
        // rcvar.py:179
        public void field() {
            fields = 0;
            if (!on("field")) return;
            foreach (var (w, D) in list(dfn.Items)) {
                if (D.Count < 2 || pweb.Contains(w)) continue;
                var L = list(D.Where(t => t.Item3.e!.op == "m"));
                var O = list(D.Where(t => t.Item3.e!.op != "m"));
                if (!Py.on(L) || !Py.on(O) || set(L.Select(t => repr(t.Item3.e!.a) + repr(t.Item3.e.x))).Count != 1) continue;
                if (opts.Get("field") != "all" && !any(O, t => bycopy(t.Item3))) continue;    // updated in place: a variable of the source is that as well
                var m = L[0].Item3.e!;
                if (m.T.n != rcvar.opt(size, w) || m.a[0] is null && m.mem.va is null) continue;
                Lst<(long, rclow.St, rclow.St)> P = []; bool bad = false;
                foreach (var (i, p, s) in O) {
                    var S = B[i].S;
                    var q = p + 1 < S.Count ? S[p + 1] : null;
                    if (q is null || q.kind != "store" || q.dn.op != "m" || repr(q.dn.a) != repr(m.a) || q.dn.x != m.x || q.dn.T.n != m.T.n ||
                            q.e!.op != "r" || q.e.x != w || effect(s.e!)) {
                        bad = true;
                        break;
                    }
                    P.Add((i, s, q));
                }
                if (bad) continue;
                var st = set(P.Select(t => new Id(t.Item3)));
                var gen = set(L.Select(t => new Id(t.Item3))) | st;
                var kill = stands(m, gen) | set(O.Select(t => new Id(t.Item3)));
                var ok = holds(gen, kill);
                var U = list(use.Get(w, []).Where(u => !st.Has(new Id(u.Item3))));
                if (!all(U, u => ok.Has((u.Item1, u.Item2)))) continue;
                foreach (var (_, _, q, n) in U) {
                    long c = n.T.c;
                    n.set(m.copy());
                    if (c is 1 or 2 && n.T.c is 0 or 1 or 2) n.T = (c, n.T.n);
                }
                foreach (var (_, s, q) in P) {
                    q.e = s.e;
                    drop(s);
                }
                foreach (var (_, _, s) in L) drop(s);
                foreach (var u in U)
                    foreach (var t in u.Item3.trees()) tidy(t);
                fields += 1;
                scan();
            }
        }

        // ---- loops
        /// <summary>bytes the value e moves by when the variable x grows by one; None when e is not linear in x</summary>
        // rcvar.py:232
        public BigInteger? scaled(rclow.N e, Val x) {
            if (e.op == "r") return e.x == x ? 1 : 0;
            if (e.op == "c") return 0;
            if (e.op == "cv") return scaled(e.a[0]!, x);
            if (e.op == "b" && (e.x == 0x52C || e.x == 0x52D || e.x == 0x52E || e.x == rcvar.SHL)) {
                var (l, r) = (scaled(e.a[0]!, x), scaled(e.a[1]!, x));
                if (l is null || r is null) return null;
                if (e.x == 0x52C || e.x == 0x52D) return e.x == 0x52C ? l + r : l - r;
                Int? k = e.a[1]!.op == "c" && !e.a[1]!.x.IsNone ? (Int)e.a[1]!.x : null;
                return l == 0 && r == 0 ? 0 : k is not null && r == 0 ? l * (e.x == 0x52E ? (BigInteger)k.Value : k < 0 ? throw new ValueError("negative shift count") : BigInteger.One << (int)k.Value) : null;
            }
            if (e.op == "ea" && e.a[1] is not null) {
                var (l, r) = (e.a[0] is not null ? scaled(e.a[0]!, x) : 0, scaled(e.a[1]!, x));
                return l is null || r is null ? null : l + (r.Value << (int)e.mem.s);
            }
            return !any(e.walk(), n => n.op == "r" && n.x == x) && !effect(e) && all(e.walk(), n => n.op != "m") ? 0 : null;
        }

        /// <summary>an address that starts at i * S + K and moves by S wherever i moves by one is the optimizer's own (LoptStrengthReduce):
        /// the source has the index only</summary>
        // rcvar.py:253
        public void indvar() {
            indvars = 0;
            if (!on("indvar")) return;
            // (block, position, statement, constant) of the only `w = w + constant`, and the other definitions
            ((long, long, rclow.St, Int)?, Lst<(long, long, rclow.St)>) step(Val w) {
                var D = rcvar.at(dfn, w) ?? [];
                var U = list(D.Where(t => t.Item3.e!.op == "b" && t.Item3.e.x == 0x52C && t.Item3.e.a[0]!.op == "r" &&
                    t.Item3.e.a[0]!.x == w && t.Item3.e.a[1]!.op == "c" && t.Item3.e.a[1]!.x.Truth).Select(t => (t.Item1, t.Item2, t.Item3, (Int)t.Item3.e!.a[1]!.x)));
                return U.Count == 1 ? (U[0], list(D.Where(d => !ReferenceEquals(d.Item3, U[0].Item3)))) : (null, D);
            }
            var LP = fn.eh is not null ? loops(order.ToDict(i => i, goes)).Item1 : new();
            var own = set(LP.Values.Where(barred).SelectMany(L => L));    // loops the optimizer leaves alone
            foreach (long w in list(dfn.Keys)) {
                var (u_, O) = step(w);
                if (u_ is null || O.Count != 1 || pweb.Contains(w) || own.Has(u_.Value.Item1)) continue;
                var u = u_.Value;
                var e0 = O[0].Item3.e!;
                if (e0.op is "c" or "r" or "m") continue;
                foreach (var q in list(B[u.Item1].S.Where(s => s.kind == "def" && !ReferenceEquals(s, u.Item3)))) {
                    var (v_, V) = step(q.d);
                    if (v_ is null) continue;
                    long i = q.dw;
                    if (!ReferenceEquals(v_.Value.Item3, q) || V.Count > 1 || pweb.Contains(i) && Py.on(V) || !Py.on(V) && !pweb.Contains(i)) continue;
                    var v = v_.Value;
                    Val x = !Py.on(V) ? i : V[0].Item3.e!.op == "r" ? V[0].Item3.e!.x : default;
                    var k = !x.IsNone ? scaled(e0, x) : null;
                    if (k is null || k == 0 || k * v.Item4 != u.Item4 || x != i && Py.on(rcvar.at(dfn, x))) continue;
                    if (any(e0.walk(), n => n.op == "r" && n.x != x && (rcvar.at(dfn, n.x) ?? []).Count > (rcvar.isin(n.x, pweb) ? 0 : 1))) continue;
                    bool lastu = u.Item2 > v.Item2;                // in step again behind the second of the two updates
                    var (last, first) = lastu ? (u, v) : (v, u);
                    Set<Id> gen = [new Id(last.Item3), new Id(O[0].Item3)], kill = [new Id(first.Item3)];
                    if (Py.on(V)) {
                        var st = holds([new Id(V[0].Item3)], [new Id(q)]);
                        if (!st.Has((O[0].Item1, O[0].Item2))) {    // the index is set behind the address
                            if (V[0].Item1 != O[0].Item1) continue;
                            gen = [new Id(last.Item3), new Id(V[0].Item3)];
                            kill.Add(new Id(O[0].Item3));
                        }
                    }
                    var ok = holds(gen, kill);
                    var R = list(use.Get(w, []).Where(r => !ReferenceEquals(r.Item3, u.Item3)));
                    if (!Py.on(R) || !all(R, r => ok.Has((r.Item1, r.Item2)))) continue;
                    foreach (var (_, _, z, n) in R) {
                        var c = e0.copy();
                        foreach (var y in c.walk())
                            if (y.op == "r" && y.x == x) y.x = i;
                        n.set(c);
                        foreach (var y in z.trees()) tidy(y);
                    }
                    drop(u.Item3);
                    drop(O[0].Item3);
                    indvars += 1;
                    scan();
                    break;
                }
            }
        }

        // ---- calls
        /// <summary>index of the last instruction in lo..k-1 that writes the register r, or None</summary>
        // rcvar.py:314
        public long? lastwrite(string r, long k, long lo) {
            for (long j = k - 1; j >= lo; j--)
                if (written(ins[j]).Contains(r)) return j;
            return null;
        }

        /// <summary>is the argument register j at the call k only the stopover of a parameter on its way to a lower argument
        /// (`mov r8,rdx; mov rdx,rcx; mov rcx,r8`)?  Were it an argument as well, the parameter could not stay in it: its
        /// register is still needed behind the copy into the argument (NColDeterminePhysregAvail)</summary>
        // rcvar.py:321
        public bool swapped(long k, long j) {
            string r = rcfn.ARG_G[j]; long lo = B0[blk[k]].start;
            if (lastwrite(r, k, lo) is not long d) return false;
            var x = ins[d];
            if (x.mn != "mov" || x.ops[1].k != "r" || !rcfn.ARG_G.Contains(x.ops[1].reg!) || x.ops[0].w != 64) return false;
            string p = x.ops[1].reg!;
            if (lastwrite(p, d, lo) is not null || had[blk[k]].Has(p)) return false;    // no parameter any more
            var c = next(range(d + 1, k).Where(q => ins[q].mn == "mov" && ins[q].ops[0].k == "r" && rcfn.ARG_G.Cut(null, j).Contains(ins[q].ops[0].reg!) &&
                ins[q].ops[1].k == "r" && ins[q].ops[1].reg == r).Select(q => (long?)q), null);
            return c is not null && any(range(d + 1, c.Value + 1), q => written(ins[q]).Contains(p));
        }

        /// <summary>{argument: constant} of the arguments copied out of a byte register that holds a constant: `Tag()` or a class
        /// with one byte (a plain byte constant is set in the argument register itself)</summary>
        // rcvar.py:337
        public Dict<long, long> tagged(long k, Lst<(Val, (long, long))> L) {
            Dict<long, long> @out = new();
            if (!on("tags")) return @out;
            long lo = B0[blk[k]].start;
            foreach (var (i, r) in enumerate(rcfn.ARG_G.Cut(null, L.Count))) {
                if (L[i].Item1 != r) continue;
                if (lastwrite(r, k, lo) is not long d) continue;
                var x = ins[d];
                if (x.mn != "movzx" || x.ops[1].k != "r" || x.ops[1].w != 8 || x.ops[1].reg == r) continue;
                if (lastwrite(x.ops[1].reg!, d, lo) is not long q) continue;
                var y = ins[q];
                if (y.mn == "xor" && y.ops[1].k == "r" && y.ops[1].reg == y.ops[0].reg) @out[i] = 0;
                else if (y.mn == "mov" && y.ops[1].k == "i" && y.ops[0].w == 8) @out[i] = y.ops[1].val & 255;
            }
            return @out;
        }

        // ---- truth values
        /// <summary>`return a == b;` of a bool function makes a 4-byte 0 / 1 (xor r,r in front of the comparison, so the operands
        /// of the comparison keep out of rax; a comparison with 0 uses that register), a comparison turned into a byte at once
        /// (`? true : false`, an assignment to a bool) does not</summary>
        // rcvar.py:362
        public void truth4() {
            truths = 0;
            if (!on("truth")) return;
            foreach (long i in order)
                foreach (var s in B[i].S)
                    if (s.kind == "ret" && s.e is not null && s.e.op == "bool" && s.e.T.n == 1 && s.e.a[0]!.op == "cmp" && wide4(s.k)) {
                        s.e = new N("cv", [new N("sel", [s.e.a[0], rclow.C(1, 4), rclow.C(0, 4)], (1, 4), s.e.x)], s.e.T);
                        truths += 1;
                    }
        }

        // rcvar.py:376
        public bool wide4(long k) {
            var b = B0[blk[k]];
            if (lastwrite("rax", min(k, b.end), b.start) is not long j || !ins[j].mn.StartsWith("set")) return false;
            if (next(range(j - 1, b.start - 1, -1).Where(q => ins[q].mn is "cmp" or "test" || ins[q].mn.StartsWith("comis", "ucomis")).Select(q => (long?)q), null) is not long c) return false;
            var x = ins[c];
            var R = reads(x);
            if (R.Has("rax")) {
                var y = lastwrite("rax", c, b.start) is long d ? ins[d] : null;
                return y is not null && y.mn == "xor" && x.mn == "cmp" && x.ops[0].k == "m" && x.ops[1].k == "r" &&
                    x.ops[1].reg == "rax" && y.ops[1].k == "r" && y.ops[1].reg == "rax" && x.ops[0].@base != "rax";
            }
            foreach (string r in R & rcvar.LOW) {
                if (lastwrite(r, c, b.start) is long d) {
                    var y = ins[d];
                    if (y.mn is "mov" or "movzx" or "movsx" or "movsxd" or "lea" && (y.ops[1].k == "m" || y.ops[1].k == "r" && y.ops[1].reg == "rax") &&
                            !any(range(d, c), q => written(ins[q]).Contains("rax") || reads(ins[q]).Has("rax") && q > d)) return true;
                } else if (Py.on(b.pred)) {
                    var Q = list(b.pred.Select(p => (B0[p], lastwrite(r, B0[p].end, B0[p].start))));
                    if (all(Q, t => t.Item2 is long q && ins[q].mn == "mov" && ins[q].ops[1].k == "r" && ins[q].ops[1].reg == "rax")) return true;
                }
            }
            return false;
        }
    }
}
