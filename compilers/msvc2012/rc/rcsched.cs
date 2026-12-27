/// <summary>rcsched: statement exchanges called for by the scheduler's order (inverts the tie rule and the static priority of
/// SchComputeStaticPriority 100e65c0 / SchAddToReadyList 100e5ea0: among nodes of one priority the earlier position wins).
///
/// The game's instruction list is paired with ours (rcord.pair). Where the game has a in front of b and we have b in front
/// of a, and both can be in either order, the statement of a has to stand in front of the statement of b. Only these
/// exchanges are proposed, over any distance the data flow permits (rcmem.clash).</summary>
public static partial class rcsched {
    /// <summary>line i to the place of line j, over everything between them</summary>
    // rcsched.py:14
    public static Alt moved(long i, long j) => s => {
        var B = s.body;
        if (!(0 <= i && i < B.Count && 0 <= j && j < B.Count) || i == j) return null;
        long lo = min(i, j), hi = max(i, j);
        if (!all(B.Cut(lo, hi + 1), rcread.simple)) return null;
        var ctx = rcmem.of(s);
        var o = s.copy();
        long d = j > i ? 1 : -1;
        long k = i;
        while (k != j) {
            if (rcmem.clash(o.body[k], o.body[k + d], ctx)) return null;
            (o.body[k], o.body[k + d]) = (o.body[k + d], o.body[k]);
            k += d;
        }
        return o;
    };

    public static readonly Rx MEM = re.compile(@"(byte|word|dword|qword|xmmword) ptr \[(\w+)(?: \+ [a-z]\w*(?:\*\d)?)?(?: \+ (0x[0-9a-f]+|\d+))?\]");
    public static readonly Dict<string, string> SIZE = new([("byte", "1"), ("word", "2"), ("dword", "4"), ("qword", "8"), ("xmmword", "8")]);
    public static readonly Rx ACC = re.compile(@"\*\((?:volatile )?(\w+)\*\)(?:\(s8\)[av]\d+|\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*?(?: \+ (\d+)i64)?\))");
    public static readonly Dict<string, string> NB = new([("P", "8"), ("__m128", "8")]);
    static readonly Rx NODIGIT = re.compile(@"\D");
    /// <summary>the size of the type T as text: NB.get(T) or its digits</summary>
    static string sized(string T) => NB.Get(T) is string z && on(z) ? z : NODIGIT.sub("", T);

    /// <summary>(store?, size, offset) -> body lines, in text order</summary>
    // rcsched.py:42
    public static Dict<(bool, string, long), Lst<long>> places(Src s) {
        Dict<(bool, string, long), Lst<long>> P = new();
        foreach (var (i, ln) in enumerate(s.body)) {
            long eq = ln.Find(" = ");
            foreach (var m in ACC.finditer(ln)) {
                string T = m.g(1);
                string z = sized(T);
                bool st = m.start() == 0 && eq > 0;
                P.SetDefault((st, z, on(m[2]) ? int64(m.g(2)) : 0), () => []).Add(i);
            }
        }
        return P;
    }

    /// <summary>(store?, size, offset) of the memory operand of an instruction, None = none that counts</summary>
    static (bool, string, long)? operand(rccmp.GI x) {
        string t = rcord.txt(x);
        var m = MEM.search(t);
        if (m is null || m[2] is "rsp" or "rip") return null;
        bool st = t.SplitBy("[")[0].CountOf(",") == 0 && !t.StartsWith("cmp", "test");
        return (st, SIZE[m.g(1)], int64(on(m[3]) ? m.g(3) : "0", 0));
    }
    /// <summary>instruction index -> what the n-th operand of its kind stands for: the n-th entry of P under the same (store?, size, offset)</summary>
    static Dict<long, long> numbered(Dict<(bool, string, long), Lst<long>> P, Lst<rccmp.GI> O) {
        Dict<(bool, string, long), long> n = new(); Dict<long, long> @out = new();
        foreach (var (k, x) in enumerate(O)) {
            if (operand(x) is not (bool, string, long) q) continue;
            var L = P.Get(q);
            if (on(L)) {
                long i = n.Get(q, 0);
                n[q] = i + 1;
                if (i < L.Count) @out[k] = L[i];
            }
        }
        return @out;
    }

    /// <summary>instruction index -> body line. The listing's line numbers do not do: the line records of a block stand between the
    /// instructions by position, and the scheduler moves the instructions over them (14227c720: the store of line 5 is
    /// printed below line 7). The memory operand's offset, size and direction name the statement instead.</summary>
    // rcsched.py:55
    public static Dict<long, long> lined(Src s, Lst<rccmp.GI> O) => numbered(places(s), O);

    /// <summary>the instructions without the ones that only fill up</summary>
    static Lst<rccmp.GI> real(Lst<rccmp.GI> L) => new(L.Where(x => !rcord.txt(x).StartsWith("nop")));

    /// <summary>[(line of a, line of b)]: the game has a before b, we have b before a</summary>
    // rcsched.py:76
    public static Lst<(long, long)> wants(Src s, rccmp.Res r) {
        var (G, O) = (real(r.G!), real(r.O!));
        var M = rcord.pair(G, O);
        long @base = "\n".Join(s.head).SplitBy("\n").Count + 1 + s.decl.Count + 1;
        Lst<(long, long)> @out = [];
        // first by the memory operand (sure), then by the listing's line (a hint only)
        foreach (var at in new[] { lined(s, O), dict(enumerate(O).Where(q => on(q.x.line) && q.x.line >= @base).Select(q => (q.i, q.x.line!.Value - @base))) }) @out.Extend(turned(M, at));
        return once(@out);
    }

    /// <summary>pairs of lines whose instructions stand the other way round in the game</summary>
    // rcsched.py:89
    public static Lst<(long, long)> turned(Dict<long, long> M, Dict<long, long> at) {
        Lst<(long, long)> @out = [];
        var I = sorted(M).Where(x => at.Has(M[x])).ToLst();
        foreach (var (x, y) in zip(I, I.Cut(1)))
            if (M[x] > M[y]) {
                if (at[M[x]] != at[M[y]]) @out.Add((at[M[x]], at[M[y]]));
                foreach (long z in I)                         // the first one the late one was passed by
                    if (z < x && M[z] > M[y] && at[M[z]] != at[M[y]]) {
                        @out.Add((at[M[z]], at[M[y]]));
                        break;
                    }
            }
        return @out;
    }

    public static readonly Rx PLACE = re.compile(@"^\*\((\w+)\*\)(\(s8\)[av]\d+|\(\(s8\)[av]\d+ \+ \d+i64\)|\w+) = (.*)$");

    /// <summary>the stores of these lines keep their order: volatile operands are never proved apart (DagChkMemrefDefs 100e1450)</summary>
    // rcsched.py:107
    public static Alt chained(Lst<long> L) => s => {
        var o = s.copy();
        long n = 0;
        foreach (long i in L) {
            var m = 0 <= i && i < o.body.Count ? PLACE.match(o.body[i]) : null;
            if (m is not null) {
                o.body[i] = $"*(volatile {m.g(1)}*){m.g(2)} = {m.g(3)}";
                n += 1;
            }
        }
        return n != 0 ? o : null;
    };

    public static readonly Rx CAST = re.compile(@"\((?:[suf]\d|P)\)");
    public static readonly Rx WORD = re.compile(@"[\w.]+(?:\[[^\]]*\])?");
    public static readonly Rx FLAT = re.compile(@"^\(\(s8\)([av]\d+) \+ (\d+)i64\)$");
    static readonly Rx THROUGH = re.compile(@"\*\((?:volatile )?(\w+)\*\)"), OFFSET = re.compile(@" \+ (\d+)i64\)$");

    /// <summary>[(line, start, end, store?, size, offset, variable or None)] of the addresses behind `*(T*)`</summary>
    // rcsched.py:126
    public static Lst<(long, long, long, bool, string, long, string?)> accesses(Src s) {
        Lst<(long, long, long, bool, string, long, string?)> @out = [];
        foreach (var (i, ln) in enumerate(s.body))
            foreach (var m in THROUGH.finditer(ln)) {
                long a = m.end(), p = a;
                while (CAST.match(ln, p) is M q) p = q.end();
                if (p < ln.Length && ln.At(p) == '(') {
                    long n = 0, q = p;
                    for (; q < ln.Length; q++) {
                        n += (ln.At(q) == '(' ? 1 : 0) - (ln.At(q) == ')' ? 1 : 0);
                        if (n == 0) break;
                    }
                    p = q < ln.Length ? q + 1 : ln.Length;
                } else {
                    var w = WORD.match(ln, p);
                    p = w is not null ? w.end() : p;
                }
                string x = ln.Cut(a, p);
                var c = OFFSET.search(x);
                var f = FLAT.match(x);
                string T = m.g(1);
                @out.Add((i, a, p, m.start() == 0 && ln.Cut(p, p + 3) == " = ", sized(T), c is not null ? int64(c.g(1)) : 0, f?.g(1)));
            }
        return @out;
    }

    /// <summary>instruction index of the list L -> access (index into accesses(s)): the n-th memory operand with this direction, size and
    /// offset is the n-th access with them</summary>
    // rcsched.py:153
    public static (Lst<(long, long, long, bool, string, long, string?)>, Dict<long, long>) met(Src s, Lst<rccmp.GI> L) {
        var A = accesses(s); Dict<(bool, string, long), Lst<long>> P = new();
        foreach (var (j, (_, _, _, st, z, c, _)) in enumerate(A)) P.SetDefault((st, z, c), () => []).Add(j);
        return (A, numbered(P, L));
    }

    /// <summary>[(access x, access y)]: the text and the game have x in front of y, the compiler let y pass</summary>
    // rcsched.py:174
    public static (Lst<(long, long, long, bool, string, long, string?)>, Lst<(long, long)>) passed(Src s, rccmp.Res r) {
        var (G, O) = (real(r.G!), real(r.O!));
        var M = rcord.pair(G, O);
        var (A, at) = met(s, O);
        var I = sorted(M).Where(g => at.Has(M[g])).ToLst();
        Lst<(long, long)> @out = [];
        foreach (var (p, x) in enumerate(I))
            foreach (long y in I.Cut(p + 1, p + 13))
                if (M[x] > M[y] && at[M[x]] < at[M[y]]) @out.Add((at[M[x]], at[M[y]]));
        return (A, once(@out));
    }

    /// <summary>the address of access j has a named pointer of its own: GetShapeAndOffset 10055b00 stops at a named variable, the access gets a
    /// base number of its own and keeps its place among the others (rc_passes 37)</summary>
    // rcsched.py:189
    public static Alt held(long j) => s => {
        var A = accesses(s);
        if (j >= A.Count || A[j].Item6 == 0 && !s.body[A[j].Item1].Cut(A[j].Item2, A[j].Item3).Contains('+')) return null;                     // a plain copy is replaced before MapPointsAtSets
        var (i, a, b) = (A[j].Item1, A[j].Item2, A[j].Item3);
        var o = s.copy();
        string x = s.body[i].Cut(a, b);
        string w = o.@new();
        o.decl.Add($"P {w};");
        o.body[i] = s.body[i].Replace(x, "(s8)" + w);
        o.body.Insert(i, $"{w} = (P){x};");
        return o;
    };

    /// <summary>the accesses of neighbouring statements to one object go through one named pointer to it (a member's constructor or copy)</summary>
    // rcsched.py:207
    public static Alt heldrun(long j, long n = 64) => s => {
        var A = accesses(s);
        if (j >= A.Count || A[j].Item7 is null) return null;
        long i = A[j].Item1; string v = A[j].Item7!;
        Dict<long, Lst<long>> L = new();
        foreach (var t in A)
            if (t.Item7 == v && abs(t.Item6 - A[j].Item6) < n && t.Item4 == A[j].Item4) L.SetDefault(t.Item1, () => []).Add(t.Item6);
        long lo = i, hi = i;
        while (L.Has(lo - 1) && rcread.simple(s.body[lo - 1])) lo -= 1;
        while (L.Has(hi + 1) && rcread.simple(s.body[hi + 1])) hi += 1;
        long c = min(range(lo, hi + 1).SelectMany(q => L[q]));
        if (lo == hi || any(range(lo, hi + 1), q => s.body[q].StartsWith(v + " = "))) return null;
        var o = s.copy();
        string w = o.@new();
        o.decl.Add($"P {w};");

        string rep(M m) {
            long x = int64(m.g(1));
            return !(c <= x && x < c + n) ? m.g(0) : x > c ? $"((s8){w} + {x - c}i64)" : "(s8)" + w;
        }
        var rx = re.compile($@"\(\(s8\){v} \+ (\d+)i64\)");
        foreach (long q in range(lo, hi + 1)) o.body[q] = rx.sub(rep, o.body[q]);
        o.body.Insert(lo, $"{w} = (P)((s8){v} + {c}i64);");
        return o;
    };

    // rcsched.py:240
    public static Alt every(Lst<Alt> F) => s => {
        var o = s; long n = 0;
        foreach (var g in F) {
            var q = g(o);
            if (q is not null) (o, n) = (q, n + 1);
        }
        return n > 1 ? o : null;
    };

    public static readonly Rx HELD = re.compile(@"^(v\d+) = \(P\)\(\(s8\)([av]\d+) \+ (-?\d+)i64\);$");

    /// <summary>v holds `p + C`: the accesses through v (or only the one-th of them) are written through p, v stays for its other uses.  The
    /// base number is p's again and the scheduler may exchange them with p's other accesses</summary>
    // rcsched.py:254
    public static Alt freed(string v, long? one = null) => s => {
        var D = range(s.body.Count).Where(i => s.body[i].StartsWith(v + " = ")).ToLst();
        var m = D.Count == 1 ? HELD.match(s.body[D[0]]) : null;
        if (m is null) return null;
        string p = m.g(2); long c = int64(m.g(3));
        if (any(s.body.Cut(D[0] + 1), ln => ln.StartsWith(p + " = "))) return null;
        var rx = re.compile($@"\(\(s8\){v} \+ (\d+)i64\)|(?:\(s8\))?\b{v}\b");
        var o = s.copy(); long n = 0;
        foreach (var (i, x, y, _, _, _, _) in sorted(accesses(s), t => (-t.Item1, -t.Item2))) {
            string q = s.body[i].Cut(x, y);
            var g = rx.fullmatch(q);
            if (g is null) continue;
            n += 1;
            if (one is null || n == one) {
                long w = c + (on(g[1]) ? int64(g.g(1)) : 0);
                string b = o.body[i];
                o.body[i] = b.Cut(null, x) + (w != 0 ? $"((s8){p} + {w}i64)" : "(s8)" + p) + b.Cut(y);
            }
        }
        if (o.text() == s.text()) return null;
        var name = re.compile($@"\b{v}\b");
        if (!any(enumerate(o.body), q => q.i != D[0] && name.Has(q.x))) {
            o.body.Del(D[0]);
            o.decl = new(o.decl.Where(d => !name.Has(d)));
        }
        return o;
    };

    /// <summary>named pointers for the accesses the compiler let pass although the game kept them</summary>
    // rcsched.py:286
    public static Lst<(string, string, Alt)> locks(Src s, rccmp.Res r, long most = 10) {
        var (A, W) = passed(s, r);
        Lst<(string, string, Alt)> M = []; Dict<long, long> n = new();
        foreach (string v in once(s.body.Select(ln => HELD.match(ln)).Where(m => m is not null).Select(m => m!.g(1)))) M.Add(("lock", $"accesses through {v} without it", freed(v)));
        if (!on(W)) return M;
        foreach (var (x, y) in W) {
            n[x] = n.Get(x, 0) + 1;
            n[y] = n.Get(y, 0) + 1;
        }
        var J = sorted(n, j => (-n[j], j)).Cut(null, most);
        foreach (long j in J) {
            string nm = $"{s.body[A[j].Item1].Cut(A[j].Item2, A[j].Item3)} of line {A[j].Item1}";
            M.Add(("lock", "pointer to " + nm, held(j)));
            M.Add(("lock", "pointer to the object around " + nm, heldrun(j)));
            M.Add(("lock", "pointer to the 16 bytes around " + nm, heldrun(j, 16)));
        }
        foreach (var (T, nm) in new[] { (sorted(W.Select(q => q.Item1).ToSet(), true), "earlier"), (sorted(W.Select(q => q.Item2).ToSet(), true), "later") })
            M.Add(("lock", $"pointers to all {nm} ones", every(new(T.Select(held)))));
        return M;
    }

    // rcsched.py:308
    public static Lst<(string, string, Alt)> alternatives(Src s, rccmp.Res r, long most = 8) {
        var M = locks(s, r);
        var W = wants(s, r);
        var over = W.Where(q => q.Item1 < q.Item2).ToLst();   // the text has the game's order, the scheduler let b overtake a
        if (on(over)) {
            var A = sorted(over.SelectMany(p => new[] { p.Item1, p.Item2 }).ToSet());
            M.Add(("sched", "chain " + repr(A), chained(A)));
            long lo = A[0], hi = A[-1];
            M.Add(("sched", $"chain {lo}..{hi}", chained(range(lo, hi + 1).ToLst())));
            foreach (var (l, h) in rcread.runs(s))
                if (l <= A[0] && A[0] < h) M.Add(("sched", $"chain run {l}", chained(range(l, h).ToLst())));
        }
        foreach (var (a, b) in W.Cut(null, most))
            if (a > b) {                                      // a stands behind b: a up, or b down
                M.Add(("sched", $"line {a} in front of {b}", moved(a, b)));
                M.Add(("sched", $"line {b} behind {a}", moved(b, a)));
            }
        return M;
    }

    /// <summary>changes of the order as long as they help -> (rows, Src, compiles); A = the producer of the changes (alternatives, locks)</summary>
    // rcsched.py:327
    public static (long?, Src, long) settle(Src s, long va, long size, Lst<string> flags, long rounds = 6, rccmp.Res? r = null, Func<Src, rccmp.Res, Lst<(string, string, Alt)>>? A = null) {
        A ??= (x, q) => alternatives(x, q);
        long n = 0;
        if (r is null) {
            r = rcbatch.run([(0, s.text(), va, size)], list(flags))[0];
            n = 1;
        }
        if (r.ok != true) return (null, s, n);
        long d0 = rcread.dist(r);
        Set<string> seen = [s.text()];
        foreach (long _ in range(rounds)) {
            if (d0 == 0) break;
            Lst<Src> C = []; Lst<(string, Alt)> F = [];
            foreach (var (_, nm, f) in A(s, r)) {
                var o = f(s);
                if (o is not null && !seen.Has(o.text())) {
                    seen.Add(o.text());
                    o.log = s.log + new Lst<string> { nm };
                    C.Add(o);
                    F.Add((nm, f));
                }
            }
            if (!on(C)) break;
            var R = rcbatch.run(new(enumerate(C).Select(q => ((Val)q.i, q.x.text(), va, size))), flags);
            n += C.Count;
            var D = sorted(R.Select(i => (rcread.dist(R[i]), (long)i)));
            var up = D.Where(q => q.Item1 < d0).Select(q => q.Item2).ToLst();
            if (!on(up)) break;
            var (d, best) = D[0];
            if (d != 0 && up.Count > 1) {                     // what helps on its own together
                Lst<Src> J = []; var o = s; long k = 0;
                foreach (long x in up.Cut(null, 8)) {
                    var q = F[x].Item2(o);
                    if (q is not null) {
                        q.log = o.log + new Lst<string> { F[x].Item1 };
                        (o, k) = (q, k + 1);
                        if (k > 1 && !seen.Has(o.text())) {
                            seen.Add(o.text());
                            J.Add(o);
                        }
                    }
                }
                if (on(J)) {
                    var Q = rcbatch.run(new(enumerate(J).Select(q => ((Val)q.i, q.x.text(), va, size))), flags);
                    n += J.Count;
                    var (e, x) = min(Q.Select(i => (rcread.dist(Q[i]), (long)i)));
                    if (e < d) {
                        (d0, s, r) = (e, J[x], Q[x]);
                        continue;
                    }
                }
            }
            (d0, s, r) = (d, C[best], R[best]);
        }
        return (d0, s, n);
    }
}
