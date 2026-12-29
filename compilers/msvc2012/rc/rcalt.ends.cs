/// <summary>Shared ends: the text gets back what the late flow pass joined.
///
/// FgTryTailMerge 100b6d60 joins the end of an arm with the end of the way that falls into its target (any order the dependences allow, at most 30 tuples, no smallest length),
/// FgDoCommonTailMerge 100b4e10 the ends of two jumps to one label, FgDoCommonHeadMerge 10177ff0 what that one refuses for its length.  All run behind the register allocator: it still saw every copy.
/// The lifter finds the joined code once and reaches it with `goto`.  A loop never lies in a joined end: its back jump has a target of its own (FgMdInstrsMatch 100b53a0 wants the same target).
///
/// unmerged(text): every `goto` gets the statements it leads to, as long as that takes no loop and stays small; `if (c) goto E; rest E:` becomes `if (!c) { rest }`; a jump out of a loop
/// over statements that stand in front of it as well, or over a test whose outcome its own condition decides, becomes `break`.  What does not fit stays a `goto`.</summary>
public static partial class rcalt {
    static readonly Rx GOLINE = re.compile(@"^goto (L\d+);$"), LABLINE = re.compile(@"^(L\d+): ;$"), GOES = re.compile(@"\bgoto (L\d+);"), BREAKS = re.compile(@"^(break|continue);$");
    static readonly Rx VOIDS = re.compile(@"\bvoid rt_fn\(");
    /// <summary>most statements in one copy; most lines the text may grow</summary>
    const long COPY = 16, GROW = 80;
    static readonly bool INTO = env("RC_INTO") != "0";

    sealed class Ends {
        readonly Src s; readonly Tree t; readonly bool isvoid, fresh, once, every;
        public readonly Lst<string> extra = [];
        long nl, nv, copies;
        /// <summary>the lists and places from the root down to a node</summary>
        sealed class Way(Lst<(Lst<Nd> L, int i)> p, string name) { public Lst<(Lst<Nd> L, int i)> p = p; public string name = name; public Nd node(long k) => p[k].L[p[k].i]; }

        public Ends(Src s, string how) {
            this.s = s; fresh = how != "same"; once = how == "fold"; every = how is "all" or "same"; t = tree(s); isvoid = VOIDS.Has(s.head[-1L]);
            string all = "\n".Join(s.body) + "\n" + "\n".Join(s.decl);
            nl = maxOr(re.findall(@"\bL(\d+)\b", all).Select(x => int64(x)), 0); nv = maxOr(re.findall(@"\bv(\d+)\b", all).Select(x => int64(x)), 0);
        }
        static bool loop(Nd n) => isloop(n) || !n.line && n.h.StartsWith("switch");
        static bool label(Nd n) => n.line && LABLINE.Is(n.h);

        (Lst<Way> labels, Lst<Way> gotos) find() {
            Lst<Way> A = [], G = [];
            void go(Lst<Nd> L, Lst<(Lst<Nd>, int)> up) {
                for (int i = 0; i < L.Count; i++) {
                    var n = L[i]; Lst<(Lst<Nd>, int)> p = [.. up, (L, i)];
                    if (n.line) {
                        if (LABLINE.match(n.h) is M a) A.Add(new(p, a.g(1))); else if (GOLINE.match(n.h) is M g) G.Add(new(p, g.g(1)));
                        continue;
                    }
                    go(n.b!, p); if (n.e is not null) go(n.e, p);
                }
            }
            go(t, []);
            return (A, G);
        }
        static long count(IEnumerable<Nd> L) => L.Sum(n => n.line ? 1 : 1 + count(n.b!) + (n.e is null ? 0 : count(n.e)));
        static bool has(IEnumerable<Nd> L, Func<Nd, bool> f) => L.Any(n => f(n) || !n.line && (has(n.b!, f) || n.e is not null && has(n.e, f)));

        /// <summary>may the statements stand a second time: no loop, no label, not too many</summary>
        static bool copyable(Lst<Nd> S) => count(S) <= COPY && !has(S, n => loop(n) || label(n) || n.line && n.h.Contains("while (") || n.h.StartsWith("case ") || n.h.StartsWith("default:"));

        /// <summary>proof in the text that the statements were joined behind the register allocator: two or more values, each made on two or more ways in front of them, are read by them alone (arguments that
        /// were already in their registers, an address each copy had for itself).  One such value is the result of `?:` or of an expanded function with several returns, and without any the jump can be an early
        /// return of an expanded function: then the statements stood there once</summary>
        bool joined(Lst<Nd> S) {
            if (every) return true;
            var W = lines(t); var M = lines(S); string mine = "\n".Join(M); long n = 0;
            foreach (string v in VNAME.findall(mine).ToSet()) {
                long made = W.Count(x => defines(x, v)) - M.Count(x => defines(x, v));
                if (made < 2 || M.Any(x => defines(x, v))) continue;
                long read(Lst<string> L) => L.Sum(x => VNAME.findall(x).Count(y => y == v)) - L.Count(x => defines(x, v));
                if (read(W) == read(M)) n++;
            }
            return n >= 2;
        }

        static readonly Rx SELECTOR = re.compile(@"^\(*(?:\([suf]\d\))?(\w+)\)* (?:==|!=|<=|>=|<|>) \(?(?:\([suf]\d\))?\(*-?\d\w*\)*$");
        /// <summary>jumps into another arm that the source has as well: `if (A && B) .. else E` with something to calculate between A and B (the label begins the other arm of an `if` around the jump), and two cases of one `switch` with the same
        /// statements, reached through a tree of comparisons (jump and label both hang on tests of one variable against numbers)</summary>
        static bool shorted(Way a, Way g, int d) {
            if (a.p.Count == d + 2 && a.p[^1].i == 0 && ReferenceEquals(a.p[d].L, g.p[d].L) && a.p[d].i == g.p[d].i) return true;
            string? v(Nd n) => isif(n) && SELECTOR.match(plain(cond(n)).Item1) is M m ? m.g(1) : null;
            return g.p.Count > 1 && v(g.node(g.p.Count - 2)) is string own && range(0, a.p.Count - 1).Any(k => v(a.node(k)) == own);
        }

        /// <summary>a second copy; variables that live in these statements only get names of their own (locals of a function that was expanded twice)</summary>
        Lst<Nd> copied(Lst<Nd> S) {
            copies++;
            var o = new Lst<Nd>(S.Select(n => n.deepcopy()));
            if (!fresh) return o;
            string all = "\n".Join(lines(t)), mine = "\n".Join(lines(S)); var N = new Dict<string, string>();
            foreach (string v in VNAME.findall(mine).ToSet()) {
                if (VNAME.findall(all).Count(x => x == v) != VNAME.findall(mine).Count(x => x == v)) continue;
                string? d = s.decl.Concat(extra).FirstOrDefault(x => word(v).Has(x));
                if (d is null) continue;
                N[v] = $"v{++nv}"; extra.Add(word(v).sub(N[v], d));
            }
            if (N.Count > 0) rename(o, N);
            return o;
        }
        static void rename(Lst<Nd> L, Dict<string, string> N) {
            foreach (var n in L) {
                foreach (var (a, b) in N.Items) n.h = word(a).sub(b, n.h);
                if (n.line) continue;
                foreach (var (a, b) in N.Items) n.z = word(a).sub(b, n.z!);
                rename(n.b!, N); if (n.e is not null) rename(n.e, N);
            }
        }

        /// <summary>the statements behind H[h] go to the end of every way that leaves H[h]; from: how many</summary>
        bool push(Lst<Nd> H, int h, int n) {
            var A = H[h];
            if (!isif(A) || n == 0) return false;
            var R = new Lst<Nd>(H.Skip(h + 1).Take(n));
            if (has(R, label)) return false;
            bool a = falls(A.b!), b = A.e is null || falls(A.e);
            if (!a && !b || a && b && (once || !copyable(R) || !joined(R))) return false;
            if (a && b) A.b!.AddRange(copied(R)); else if (a) A.b!.AddRange(R);
            if (b) { A.e ??= []; A.e.AddRange(R); }
            H.RemoveRange(h + 1, n);
            return true;
        }
        /// <summary>empty arms go</summary>
        static void tidy(Lst<Nd> L) {
            for (int i = L.Count - 1; i >= 0; i--) {
                var n = L[i];
                if (n.line) continue;
                tidy(n.b!); if (n.e is not null) tidy(n.e);
                if (!isif(n)) continue;
                if (n.e is { Count: 0 }) n.e = null;
                if (n.b!.Count == 0 && n.e is not null) { n.h = iff(deny(cond(n))); n.b = n.e; n.e = null; }
                else if (n.b.Count == 0 && !CALL.Has(n.h)) L.RemoveAt(i);
            }
        }
        /// <summary>a condition without its outer negation: (text, is it the plain form)</summary>
        static (string, bool) plain(string c) {
            bool yes = true;
            for (; ; ) {
                if (c.StartsWith("!(") && match(c, 1) == c.Length - 1) { c = c.Cut(2, -1); yes = !yes; }
                else if (c.StartsWith('(') && match(c, 0) == c.Length - 1) c = c.Cut(1, -1);
                else break;
            }
            long d = 0;
            for (int i = 0; i + 4 < c.Length; i++) {
                if (c[i] == '(') d++; else if (c[i] == ')') d--;
                else if (d == 0 && c.Substring(i, 4) == " != ") return (c[..i] + " == " + c[(i + 4)..], !yes);
            }
            return (c, yes);
        }

        bool step() {
            var (A, G) = find();
            var used = GOES.findall("\n".Join(lines(t))).ToSet();                          // also `} else goto L;`
            foreach (var a in A) if (!used.Has(a.name)) { var (L, i) = a.p[-1L]; L.RemoveAt(i); return true; }
            var at = A.ToDict(a => a.name, a => a);
            foreach (int pass in once ? new[] { 0 } : new[] { 0, 1 })
                foreach (var g in G) {
                    if (!at.TryGet(g.name, out var a)) continue;
                    long d = 0;
                    while (d + 1 < a.p.Count && d + 1 < g.p.Count && a.p[d].i == g.p[d].i && ReferenceEquals(a.p[d + 1].L, g.p[d + 1].L)) d++;
                    var (X, q) = g.p[d]; int p = a.p[d].i; var (Y, i) = g.p[-1L];
                    bool here = a.p.Count == d + 1;                                        // the label stands in the list both share
                    var inner = range(d, g.p.Count - 1).Select(k => g.node(k)).ToLst();     // the blocks between that list and the goto
                    if (pass == 0) {
                        if (!here || p <= q) continue;
                        if (g.p.Count == d + 1) { if (p == q + 1) { X.RemoveAt(q); return true; } continue; }
                        if (!inner.Any(loop)) {
                            if (p > q + 1) { if (push(X, q, p - q - 1)) return true; continue; }
                            long k = next(range(g.p.Count - 2, d, -1).Where(k => g.p[k].i < g.p[k].L.Count - 1), -1);
                            if (i < Y.Count - 1) continue;
                            if (k < 0) { Y.RemoveAt(i); tidy(t); return true; }
                            if (push(g.p[k].L, g.p[k].i, g.p[k].L.Count - g.p[k].i - 1)) return true;
                            continue;
                        }
                        // out of a loop
                        long l = next(range(g.p.Count - 2, d - 1, -1).Where(k => loop(g.node(k))), -1);
                        if (!isloop(g.node(l)) || range(d, l).Any(k => loop(g.node(k)) || k > d && g.p[k].i < g.p[k].L.Count - 1) || l > d && g.p[l].i < g.p[l].L.Count - 1) continue;
                        var S = new Lst<Nd>(X.Skip(q + 1).Take(p - q - 1));
                        int n = S.Count;
                        if (n <= i && range(n).All(k => Y[i - n + k] == S[k])) { Y[i] = "break;"; Y.RemoveRange(i - n, n); return true; }
                        if (n == 1 && isif(S[0]) && S[0].e is null && i == 0 && isif(g.node(g.p.Count - 2)) && ReferenceEquals(g.node(g.p.Count - 2).b, Y)) {
                            var (c1, y1) = plain(cond(g.node(g.p.Count - 2))); var (c2, y2) = plain(cond(S[0]));
                            if (c1 == c2 && y1 != y2) { Y[i] = "break;"; return true; }
                        }
                        continue;
                    }
                    // the statements behind the label once more at the goto
                    var (Z, z) = a.p[-1L]; var T = new Lst<Nd>();
                    int j = z + 1;
                    for (; j < Z.Count && !label(Z[j]); j++) { T.Add(Z[j]); if (Z[j].line && JUMP.Is(Z[j].h)) break; }
                    if (T.Count == 0 && j >= Z.Count || !copyable(T) || i < Y.Count - 1) continue;
                    Nd? lp(Way w) => range(w.p.Count - 2, -1, -1).Select(k => w.node(k)).FirstOrDefault(loop);
                    // a jump into an arm that does not hold it: `?:` and the returns of an expanded function only jump to the end of a block around them, so the ends were joined
                    bool into = INTO && (!here || d > 0 && a.p[d - 1].L[a.p[d - 1].i].h.StartsWith("switch") && X.Skip(Math.Min(p, q)).Take(Math.Abs(p - q)).Any(n => n.line && (n.h.StartsWith("case ") || n.h.StartsWith("default:")))) && !shorted(a, g, (int)d);
                    if (into) { string iv = env("RC_INTO") ?? "2"; if (z == 0 && a.p.Count > 1 && isif(a.node(a.p.Count - 2)) || iv != "1" && !has(T, n => n.line && CALL.Has(n.h)) || iv == "3" && has(T, n => !n.line) || !ReferenceEquals(lp(a), lp(g))) into = false; }
                    if (!into && !joined(T)) continue;
                    if (has(T, n => n.line && BREAKS.Is(n.h)) && !ReferenceEquals(lp(a), lp(g))) continue;
                    if (p < q && !(into && !falls(T))) continue;                           // back
                    var C = copied(T);
                    if (falls(T)) {
                        if (j < Z.Count) C.Add(new Nd($"goto {LABLINE.match(Z[j].h)!.g(1)};"));
                        else if (a.p.Count == 1) { if (!isvoid) continue; C.Add(new Nd("return;")); }
                        else {
                            var (O, o) = a.p[-2L];
                            if (loop(O[o])) continue;
                            if (o + 1 < O.Count && label(O[o + 1])) C.Add(new Nd($"goto {LABLINE.match(O[o + 1].h)!.g(1)};"));
                            else { string L = $"L{++nl}"; C.Add(new Nd($"goto {L};")); O.Insert(o + 1, new Nd($"{L}: ;")); Y.RemoveAt(i); Y.InsertRange(i, C); return true; }
                        }
                    }
                    Y.RemoveAt(i); Y.InsertRange(i, C);
                    return true;
                }
            return false;
        }
        public Src run() {
            long n0 = s.body.Count;
            for (int k = 0; k < 200; k++) { if (!step()) break; if (count(t) > n0 + GROW) return s; }
            if (copies == 0 && !once) return s;
            if (extra.Count > 0) { var o = s.copy(); o.decl.AddRange(extra); return made(o, t); }
            return made(s, t);
        }
    }
    /// <summary>the text with every shared end written where it is reached.  how: "1" the copies get variables of their own, "same" the same variables, "fold" no copies: only jumps that a block can say</summary>
    public static Src unmerged(Src s, string how = "1") => new Ends(s, how).run();
}
