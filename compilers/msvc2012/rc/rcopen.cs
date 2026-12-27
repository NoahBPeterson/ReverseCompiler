/// <summary>rcopen: which of the compiler's decisions does the reader still read wrongly?
/// 
/// T = the compiler's own optimized list printed as text (rcfix, compiles exactly), L = the reader's best text.  The places
/// where the two differ are put into T one at a time:
///   harmless   the code stays exact, both spellings are preimages
///   found      the code changes, and the reader's search repairs it from there: the alternative exists
///   open       the code changes and no alternative repairs it: the decision whose compiler routine has to be read next
/// Each wrong decision is looked at alone, so the ranking does not depend on how many others a function has.  The output
/// ranks what to read; no rule is taken from it.
/// 
///   rcopen run TAG[,TAG] ADDR|SAMPLE.. [out=NAME] [secs=5] [procs=2]     (TAG = rcread result files)
///   rcopen show NAME [open|found] [n=N]</summary>
public static partial class rcopen {
    public static readonly string LOW = rcpath.in_project("runs/low");
    public static readonly string FIX = rcpath.in_project("runs/fix/GlobalOptimize_leave");
    public static readonly Rx VAR = re.compile(@"\bv\d+\b");
    public static readonly Set<string> NUM = ["s1", "u1", "s2", "u2", "s4", "u4", "s8", "u8", "P", "PC", "f4", "f8"];

    static readonly Rx PLACE = re.compile(@"0x[0-9a-f]+|\[rip[^\]]*\]"), WORD = re.compile(@"^\w+$");

    /// <summary>names the comparison cannot resolve (from the true source) are replaced by the game's addresses</summary>
    // rcopen.py:35
    public static string named(string text, string addr, Lst<string> flags) {
        long va = int64(addr, 16), size = rctruth.size_of(addr)!.Value;
        var c = rccl.compile_text(text, flags, want_obj: true);
        if (c.rc != 0) return text;
        string nm = c.funcs.Has("rt_fn") ? "rt_fn" : next(c.funcs.Keys.Where(k => k.Contains("rt_fn")));
        var obj = new rccoff.Obj(c.obj!);
        var (O, G) = (rccmp.ours(c.funcs[nm], obj, nm, va), rccmp.game(va, size));
        string key(rccmp.GI i) => PLACE.sub("#", (i.mn ?? "") + " " + (i.ops ?? ""));
        var S = new SequenceMatcher<string>(new Lst<string>(G.Select(key)), new Lst<string>(O.Select(key)), autojunk: false);
        Dict<string, Set<(long, bool)>> M = new();
        foreach (var (t, i1, i2, j1, j2) in S.get_opcodes()) {
            if (t != "equal") continue;
            foreach (var (g, o) in zip(G.Cut(i1, i2), O.Cut(j1, j2)))
                foreach (var (_, _, ty, sym, add) in o.relocs)
                    if (sym is not null && rccmp._sym_addr(sym) is null && on(g.target)) {
                        bool imp = sym.name.StartsWith("__imp_");
                        M.SetDefault(imp ? sym.name.Cut(6) : sym.name, () => []).Add((ty == 4 ? g.target!.Value : g.target!.Value - add, imp || g.mn is "call" or "jmp"));
                    }
        }
        foreach (var (n, T) in M.Items)
            if (T.Count == 1 && WORD.match(n) is not null) {
                var (v, code) = next(T);
                text = re.sub($@"\b{re.escape(n)}\b", F("%s_%x", code ? "FUN" : "DAT", v), text);
            }
        return text;
    }

    static readonly Rx START = re.compile(@"\brt_fn\("), SCOPE = re.compile(@"^\s*\{((?: [\w ]+\*?[ \w]*(?:\[\d+\])?;)+)\s*$"),
        LOCAL = re.compile(@"^(?:__declspec\(align\(\d+\)\) )*(?!return\b|goto\b)[A-Za-z_][\w ]*\*? ?v\d+(\[\d+\])?;$");

    /// <summary>the text without inner scopes: their variables are declared at the top</summary>
    // rcopen.py:61
    public static string flat(string t) {
        var L = t.SplitBy("\n");
        long k = next(enumerate(L).Where(q => START.search(q.x) is not null && !q.x.RStrip().EndsWith(";"))).i;
        Lst<string> @out = [], top = []; Lst<long> st = [];
        foreach (var l in L.Cut(k + 2)) {
            var m = SCOPE.match(l);
            if (m is not null) {
                top.Extend(m.g(1).SplitBy(";").Where(x => on(x.Strip())).Select(x => "    " + x.Strip() + ";"));
                st.Add(1);
                continue;
            }
            string q = l.Strip();
            if (LOCAL.match(q) is not null) {
                top.Add("    " + q);
                continue;
            }
            if (q.StartsWith("}") && on(st) && st.Pop() != 0) {
                if (q == "}") continue;
                st.Add(1);
            }
            if (q.EndsWith("{")) st.Add(0);
            @out.Add(l);
        }
        return "\n".Join(L.Cut(null, k + 2) + top + @out);
    }

    static readonly Rx CAST = re.compile(@"\((?:s8|u8|P|PC|s4|u4|s2|u2|s1|u1|f4|f8)\)"), SUFFIX = re.compile(@"(\d)(?:i64|ui64|u|f)\b"), LOOSE = re.compile(@"[() ]");

    // rcopen.py:86
    public static string norm(string l, bool keep = false) {
        l = CAST.sub("", l);
        l = SUFFIX.sub(@"\1", l);
        if (!keep) l = VAR.sub("v", l);
        return LOOSE.sub("", l);
    }

    // rcopen.py:94
    public static (long, long) balance(Lst<string> X) {
        long d = 0, lo = 0;
        foreach (char c in "".Join(X)) {
            d += (c == '{' ? 1 : 0) - (c == '}' ? 1 : 0);
            lo = min(lo, d);
        }
        return (d, lo);
    }

    /// <summary>[a0, a1, b0, b1] of the pieces that differ, grown until the braces agree, and the pairs of equal lines</summary>
    // rcopen.py:102
    public static (Lst<(long a0, long a1, long b0, long b1)>, Lst<(long, long)>) hunks(Lst<string> A, Lst<string> B, Func<string, string> key) {
        var S = new SequenceMatcher<string>(new Lst<string>(A.Select(key)), new Lst<string>(B.Select(key)), autojunk: false);
        Lst<(long a0, long a1, long b0, long b1)> H = new(S.get_opcodes().Where(q => q.tag != "equal").Select(q => (q.i1, q.i2, q.j1, q.j2))), @out = [];
        while (on(H)) {
            var h = H.Pop(0);
            while (balance(A.Cut(h.a0, h.a1)) != balance(B.Cut(h.b0, h.b1)) && on(H)) {
                var n = H.Pop(0);
                h = (h.a0, n.a1, h.b0, n.b1);
            }
            @out.Add(h);
        }
        return (@out, new(S.get_opcodes().Where(q => q.tag == "equal").SelectMany(q => range(q.i2 - q.i1).Select(k => (q.i1 + k, q.j1 + k)))));
    }

    /// <summary>T and L of one function, L's lines written with T's names and types</summary>
    // rcopen.py:116
    public partial class Pair {
        public rcread.Src T, L;
        public Dict<string, string> ren = new(), extra = new(), st = new();
        public Dict<string, (string, string)> sub = new();
        public Lst<string> B, add = [];
        public Lst<(long a0, long a1, long b0, long b1)> H;
        public bool inc;
        static readonly Rx TEMP = re.compile(@"\bt(\d+)\b"), LABEL = re.compile(@"\bL(\d+)\b(?=[:;]| *$)", re.M), TAG = re.compile(@"^(?:struct|union) (\w+)"),
            DECL = re.compile(@"^extern ""C"" (__declspec\(\w+\) )?(.*?) (\w+)(\[\]|\(.*\))?;"), NAME = re.compile(@"\b([av]\d+)\b"), SET = re.compile(@"^([av]\d+) = (.*);$"),
            RETURN = re.compile(@"^return (.*);$"), OWN = re.compile(@"^(?:extern ""C"" )?(.*?) ?rt_fn\("), GOTO = re.compile(@"\bgoto (L\d+);");

        // rcopen.py:118
        public Pair(string T, string L) {
            T = TEMP.sub(m => F("v%d", int64(m.g(1)) + 500), T);
            L = LABEL.sub(m => F("L%d", int64(m.g(1)) + 500), flat(L));
            (this.T, this.L) = (new rcread.Src(T), new rcread.Src(L));
            Lst<string> A = this.T.body, B = this.L.body;
            var (_, eq) = hunks(A, B, l => norm(l));
            Counter<(string, string)> vote = new();
            foreach (var (i, k) in eq) {
                Lst<string> x = VAR.findall(A[i]), y = VAR.findall(B[k]);
                if (x.Count == y.Count) vote.Add(zip(y, x));
            }
            Set<string> used = [];
            foreach (var ((y, x), _) in vote.MostCommon())
                if (!ren.Has(y) && !used.Has(x) && fits(y, x)) {
                    ren[y] = x;
                    used.Add(x);
                }
            heads();
            this.B = new(B.Select(fix));
            (H, _) = hunks(A, this.B, l => norm(l, true));
            foreach (var d in this.L.decl) {
                string v = VAR.findall(d)[-1];
                if (!ren.Has(v)) extra[other(v)] = types(d.Cut(null, d.RIndex(v))) + other(v) + d.Cut(d.RIndex(v) + v.Length);
            }
        }

        // rcopen.py:144
        public static string other(string v) => F("v%d", int64(v.Cut(1)) + 1000);

        static bool isnum(string? t) => t is not null && NUM.Has(t);

        // rcopen.py:147
        public bool fits(string y, string x) {
            var (p, q) = (L.type(y), T.type(x));
            if (p.Item2 || q.Item2) return p == q;
            if (p.Item1 == q.Item1) return true;
            return isnum(p.Item1) && isnum(q.Item1) && (p.Item1 is "f4" or "f8") == (q.Item1 is "f4" or "f8") &&
                re.search($@"&{y}\b", "\n".Join(L.body)) is null;
        }

        /// <summary>what L's lines need in front of T, and how L's names are spelled there</summary>
        // rcopen.py:157
        public void heads() {
            Lst<string> a = T.head.Cut(null, -1), b = L.head.Cut(null, -1), add = [];
            (st, sub) = (new(), new());
            Dict<string, (string, string)> fa = new();
            foreach (var l in a) {
                var m = DECL.match(l);
                if (m is not null) fa[m.g(3)] = (m.g(2), m[4] ?? "");
            }
            foreach (var l in b) {
                var m = TAG.match(l);
                if (m is not null && !a.Contains(l) && any(a, x => re.match($@"^(?:struct|union) {m.g(1)}\b", x) is not null)) st[m.g(1)] = "L" + m.g(1);
            }
            foreach (var l in b) {
                var m = DECL.match(l);
                if (a.Contains(l) || l.StartsWith("typedef", "//", "#include")) continue;
                if (m is null) {
                    if (l.StartsWith("template") && any(a, x => x.Cut(0, 30) == l.Cut(0, 30))) continue;
                    add.Add(types(l));
                    continue;
                }
                string ty = m.g(2), nm = m.g(3), tail = m[4] ?? "";
                if (!fa.Has(nm)) add.Add(types(l));
                else if (tail.StartsWith("(")) {
                    if (fa[nm] != (ty, tail)) sub[nm] = ("call", F("((%s(*)%s)%s)", ty, tail, nm));
                } else if (fa[nm] != (ty, tail)) sub[nm] = ("data", on(tail) ? F("((%s*)&%s)", ty, nm) : F("(*(%s*)&%s)", types(ty), nm));
            }
            this.add = add;
            inc = any(b, l => l.StartsWith("#include")) && !any(a, l => l.StartsWith("#include"));
        }

        // rcopen.py:191
        public string types(string l) {
            foreach (var (k, v) in st.Items) l = re.sub($@"\b{k}\b", v, l);
            return l;
        }

        /// <summary>a line of L in T's names</summary>
        // rcopen.py:196
        public string fix(string l) {
            Dict<string, string> pt = L.formals(), tt = T.formals();
            foreach (var (nm, (kind, s)) in sub.Items) l = re.sub(kind == "call" ? $@"\b{nm}\(" : $@"\b{nm}\b", _ => s + (kind == "call" ? "(" : ""), l);
            string line = types(l);

            string one(M m) {
                string v = m.g(1); string? p, q, x;
                if (v.At(0) == 'a') (p, q, x) = (pt.Get(v), tt.Get(v), v);
                else {
                    x = ren.Get(v);
                    if (x is null) return other(v);
                    (p, q) = (L.type(v).Item1, T.type(x).Item1);
                }
                if (p == q || q is null || line.StartsAt(" = ", m.end(1)) || !isnum(p) || !isnum(q)) return x;
                return F("((%s)%s)", p, x);
            }
            l = NAME.sub(one, line);
            var m = SET.match(l);
            if (m is not null) {
                string? q = m.g(1).At(0) == 'v' ? T.type(m.g(1)).Item1 : tt.Get(m.g(1));
                if (isnum(q)) l = F("%s = (%s)(%s);", m[1], q, m[2]);
            }
            m = RETURN.match(l);
            var r = OWN.search(T.head[-1]);
            if (m is not null && r is not null) l = r.g(1) == "void" ? "return;" : isnum(r.g(1)) ? F("return (%s)(%s);", r[1], m[1]) : l;
            return l;
        }

        /// <summary>T with the places `on` spelled as in L</summary>
        // rcopen.py:226
        public rcread.Src make(Set<long> on) {
            var s = T.copy();
            Lst<string> b = []; long i = 0;
            foreach (var (k, h) in enumerate(H))
                if (on.Has(k)) {
                    b.Extend(T.body.Cut(i, h.a0) + B.Cut(h.b0, h.b1));
                    i = h.a1;
                }
            s.body = b + T.body.Cut(i);
            s.head = (inc ? new Lst<string> { "#include <intrin.h>" } : []) + s.head.Cut(null, -1) + (on.Count > 0 ? add : []) + s.head.Cut(-1);
            string t = "\n".Join(s.body);
            s.decl.Extend(extra.Items.Where(q => re.search($@"\b{q.k}\b", t) is not null).Select(q => q.v));
            return s;
        }

        /// <summary>place k with the other places it needs: every variable that is read must be written somewhere</summary>
        // rcopen.py:240
        public Set<long> close(long k) {
            Set<long> on = [k];
            foreach (long _ in range(12)) {
                var s = make(on);
                string t = "\n".Join(s.body);
                Set<string> miss = [];
                foreach (var v in set(VAR.findall(t))) {
                    var ty = s.type(v);
                    if (re.search($@"\b{v} = |&{v}\b", t) is null && isnum(ty.Item1) && !ty.Item2) miss.Add(v);
                }
                var @new = on.Copy();
                var lab = set(GOTO.findall(t).Where(x => re.search($"^{x}:", t, re.M) is null));
                foreach (var (n, h) in enumerate(H)) {
                    if (on.Has(n)) continue;
                    foreach (var x in lab)
                        if (any(B.Cut(h.b0, h.b1), l => l.StartsWith(x + ":")) || any(T.body.Cut(h.a0, h.a1), l => re.search($@"\bgoto {x};", l) is not null)) @new.Add(n);
                    foreach (var v in miss) {
                        var w = re.compile($@"\b{v}\b");
                        if (any(int64(v.Cut(1)) > 1000 ? B.Cut(h.b0, h.b1) : T.body.Cut(h.a0, h.a1), l => w.search(l) is not null)) @new.Add(n);
                    }
                }
                if (@new == on) break;
                on = @new;
            }
            return on;
        }
    }

    static long? rows(rccmp.Res r) => r.ok == true ? r.rows : null;
    static readonly Rx INNER = re.compile(@"^\s*\{ \w+ ", re.M);

    // rcopen.py:268
    public static Obj place(string addr, string L, double secs = 5.0) {
        Obj r = new([("addr", addr)]);
        long va = int64(addr, 16), n = rctruth.size_of(addr)!.Value;
        string T = Json.obj(FIX + "/" + addr + ".json").Str("text");
        var F_ = rcread.L0_flags(addr);
        foreach (var f in F_) T = named(T, addr, f);

        rccmp.Res once_(string t, Lst<string> f) => rcbatch.run([(0, t, va, n)], f)[0];
        bool zero(string t, Lst<string> f) => rows(once_(t, f)) == 0;
        if (INNER.search(T) is not null) {
            string q = flat(T);
            bool scopes = !any(F_, f => zero(q, f));
            r["scopes"] = scopes;
            if (!scopes) T = q;
        }
        var p = new Pair(T, L);
        var fl = next(F_.Where(f => zero(p.make([]).text(), f)).Select(f => (Lst<string>?)f), null);
        if (fl is null) {
            var q = once_(p.make([]).text(), F_[0]);
            r["err"] = F("T is not exact here: %s %s", rows(q), errors(q, -90));
            return r;
        }
        Lst<Set<long>> G = [];
        foreach (long k in range(p.H.Count)) {
            var g = p.close(k);
            if (!G.Contains(g)) G.Add(g);
        }
        var Q = on(G) ? rcbatch.run(new(enumerate(G).Select(q => ((Val)q.i, p.make(q.x).text(), va, n))), fl) : new();
        Set<long> ok = [];
        Lst<Obj> places = [];
        r["places"] = Val.Of(places);
        foreach (var (k, g) in enumerate(G))
            if (rows(Q[k]) == 0 && zero(p.make(ok | g).text(), fl)) ok |= g;
        foreach (var (k, g) in enumerate(G)) {
            if (g <= ok) {
                places.Add(new([("kind", "harmless")]));
                continue;
            }
            if (any(G, h => !(h <= ok) && h < g)) continue;                            // a smaller group inside is looked at on its own
            var S = sorted(g);
            Lst<string> x = new(S.SelectMany(m => p.T.body.Cut(p.H[m].a0, p.H[m].a1)));
            Lst<string> y = new(S.SelectMany(m => p.B.Cut(p.H[m].b0, p.H[m].b1)));
            Obj q = new([("kind", "open"), ("rows", rows(Q[k])), ("T", Val.Of(x)), ("L", Val.Of(y))]);
            if (Q[k].ok == true) {
                var (b, o, _) = rcread.search(new rcread.Src(p.make(g).text()), va, n, fl, secs: secs);
                q["best"] = b;
                if (b == 0) (q["kind"], q["log"]) = ("found", Val.Of(o.log.Copy()));
            } else q["err"] = Val.Of(errors(Q[k], -100));
            places.Add(q);
        }
        return r;
    }
    /// <summary>end of the first error line of the compiler</summary>
    static Lst<string> errors(rccmp.Res q, long end) => new Lst<string>((q.err ?? "").SplitBy("\n").Where(l => l.Contains("error")).Select(l => l.Cut(end))).Cut(null, 1);

    // rcopen.py:320
    public static Obj _job(Val q) {
        string a = (string)q[0], L = (string)q[1]; double secs = (double)q[2];
        try {
            return place(a, L, secs);
        } catch (Exception e) when (e is not SystemExit) {
            return new([("addr", a), ("err", F("%s\n%s: %s\n", e.StackTrace, errname(e), e.Message).Cut(-400))]);
        }
    }

    // rcopen.py:329
    public static void show(IEnumerable<Obj> P, string kind, long? n = null) {
        long N = 0;
        foreach (var r in P) {
            if (on(r.Get("err"))) print("==", r["addr"], "ERR", r.Str("err").Cut(-200).Replace("\n", " "));
            foreach (var v in r.TryGet("places", out var places) ? places.As<Lst<Val>>()! : []) {
                var q = v.As<Obj>()!;
                if (q.Str("kind") != kind || kind == "harmless") continue;
                N += 1;
                if (on(n) && N > n) return;
                print("==", r["addr"], q["kind"], "rows", q.Get("rows"), "best", q.Get("best"), on(q.Get("log")) ? q["log"] : on(q.Get("err")) ? q["err"] : "");
                foreach (var l in rcprint.texts(q["T"]).Cut(null, 12)) print("     T  " + l.Cut(null, 150));
                foreach (var l in rcprint.texts(q["L"]).Cut(null, 12)) print("     L  " + l.Cut(null, 150));
            }
        }
    }

    static readonly Rx OPTION = re.compile(@"^\w+=");

    // rcopen.py:347
    public static void main(Lst<string> argv) {
        Dict<string, string> o = new(argv.Where(x => OPTION.match(x) is not null).Select(x => x.SplitBy("=", 1)).Select(x => (x[0], x[1])));
        Lst<string> A = new(argv.Where(x => OPTION.match(x) is null));
        if (A[0] == "show") {
            show(new Lst<Obj>(lines(LOW + F("/open_%s.jsonl", A[1])).Select(l => Json.loads(l).As<Obj>()!)), A.Count > 2 ? A[2] : "open", int64(o.Get("n", "0")));
            return;
        }
        Dict<string, Obj> R = new();
        foreach (var t in A[1].SplitBy(","))
            foreach (var l in lines(LOW + "/" + t + ".jsonl")) {
                var q = Json.loads(l).As<Obj>()!;
                R[q.Str("addr")] = q;
            }
        Lst<(string, string, double)> W = [];
        foreach (var x in A.Cut(2))
            foreach (var a in x.StartsWith("0x") ? [x] : rcprint.sample(x)) {
                if (!R.Has(a) || R[a].Get("rows") is var n && !n.IsNone && n == 0 || !on(R[a].Get("text")) || !File.Exists(FIX + "/" + a + ".json")) continue;
                if (Json.obj(FIX + "/" + a + ".json").Get("code") is var c && c.IsBool && (bool)c) W.Add((a, R[a].Str("text"), float64(o.Get("secs", "5"))));
            }
        Counter<string> C = new();
        using (var f = writer(LOW + F("/open_%s.jsonl", o.Get("out", "last"))))
            foreach (var v in Pool.map("rcopen._job", W.Select(w => (object?)w), int64(o.Get("procs", "2")))) {
                var r = v.As<Obj>()!;
                f.WriteLine(Json.dumps(r));
                f.Flush();
                C["functions"] += 1;
                C["not usable"] += r.Has("err") ? 1 : 0;
                Set<string> K = [];
                foreach (var q in r.TryGet("places", out var places) ? places.As<Lst<Val>>()! : []) {
                    var d = q.As<Obj>()!; string kind = d.Str("kind");
                    C[kind != "open" || !d["rows"].IsNone ? kind : "does not compile alone"] += 1;
                    K.Add(kind);
                }
                C["functions with nothing open"] += !r.Has("err") && !K.Has("open") ? 1 : 0;
            }
        print(C);
    }
}
