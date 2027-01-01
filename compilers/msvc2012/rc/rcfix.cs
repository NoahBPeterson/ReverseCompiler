/// <summary>rcfix: stage B of the reverse compiler: the fixed-point test (what it does: DOC)</summary>
public static partial class rcfix {
    const string DOC = @"rcfix: stage B of the reverse compiler: the fixed-point test.

The optimizer is many-to-one: many first lists give one optimized list, and the reverse compiler needs only one of them.
So the list the compiler has at a later point (default: at the return of GlobalOptimize) is printed as C++ and compiled;
where the compiler comes to the same list and the same code again, that list is its own source and no inverse is needed.
Where it does not, the first pass whose results part names a routine that is not idempotent: only those need an inverse.

  rc rcfix rt SAMPLE.. [--point P] [--n N]    P: opt (GlobalOptimize:leave), first (GlobalOptimize:enter) or ROUTINE:leave
  rc rcfix table SAMPLE.. [--point P]
  rc rcfix show ADDR [--point P]
  rc rcfix cmp SAMPLE.. [--point P]           what changed between the last two runs
  rc rcfix passes SAMPLE.. | ADDR..           which pass takes a wanted line away (or that the text never gave it)
";
    public static readonly string OUT = rcpath.in_project("runs/fix");
    public static readonly Dict<string, string> POINTS = new([("opt", "GlobalOptimize:leave"), ("first", "GlobalOptimize:enter")]);

    /// <summary>what truth keeps in a file</summary>
    public sealed class Truth {
        public string addr = "", name = "";
        public Lst<string> flags = [], ins = [];
        public rcprint.Code? code;
        public rcil.Fun? F;
        internal Obj obj() => new([("addr", addr), ("flags", Val.Of(flags)), ("name", name), ("code", Val.Of(code)), ("ins", Val.Of(ins)), ("F", Val.Of(F))]);
    }

    // rcfix.py:34
    public static (string pt, string dir) where(string point) => (POINTS.Get(point, point), $"{OUT}/{re.sub(@"\W+", "_", POINTS.Get(point, point))}");

    /// <summary>the true source's capture at the point: {"F", "flags", "name", "code", ...} (cached)</summary>
    // rcfix.py:38
    public static Obj? truth(string addr, string point = "opt", bool force = false) {
        var (pt, d) = where(point);
        string p = $"{d}/{addr}.il0";
        if (!force && !FRESH && rcprint.stored<Truth>(p) is { } old) return old.obj();
        var b = rcprint.truth_cap(addr);
        if (b is null || b.F is null || !on(b.ins)) return null;
        if (!b.coded) (b.code, _) = rcprint.objcode(b.text, b.flags, b.name!);
        var F = rcil0.capture(b.text, b.flags, point: pt, only: n => n == b.name).funcs.Get(b.name!);
        var r = new Truth { addr = addr, flags = b.flags, name = b.name!, code = b.code, ins = b.ins!, F = F };
        if (!FRESH) rcprint.store(p, r);
        return r.obj();
    }
    /// <summary>RC_TRUTHFRESH=1: the true lists are compiled anew and not stored (a question asked of a patched compiler, RC_CLPATCH, must not land in the cache)</summary>
    static readonly bool FRESH = env("RC_TRUTHFRESH") == "1";

    /// <summary>the list to print: the compiler's changes up to the point undone</summary>
    // rcfix.py:56
    public static rcil.Fun source(rcil.Fun F, string point) => point == "opt" ? rcun.undo(F) : F;

    /// <summary>symbol -> rows that define it, symbol -> rows that read it (a store through it reads it)</summary>
    // rcfix.py:61
    public static (Dict<long, Lst<long>> D, Dict<long, Lst<long>> U) table(rcil.Fun F) {
        Dict<long, Lst<long>> D = new(() => []), U = new(() => []);

        void walk(rcil.Leaf x, long i, bool d) {
            if (on(x.sym)) (d && x.k is 1 or 2 ? D : U)[x.sym!.Value].Add(i);
        }
        foreach (var (i, r) in enumerate(F.rows))
            if ((r.fl & 1) != 0) {
                foreach (var x in r.src ?? []) walk(x, i, false);
                foreach (var x in r.dst ?? []) walk(x, i, true);
            }
        return (D, U);
    }

    static readonly Rx GLOBAL = re.compile(@"\b[PG]\d+"), LOCAL = re.compile(@"\b[VL]\d+");
    /// <summary>a statement without the numbers of variables, labels, globals and pointers</summary>
    static string shape(string x) => GLOBAL.sub(m => m.g().Cut(0, 1), bare(x));

    /// <summary>[(definition without numbers, symbol)] of the scalar variables with one definition and one use</summary>
    // rcfix.py:81
    public static Lst<(string x, long s)> singles(rcil.Fun F) {
        var (D, U) = table(F);
        var c = new rcprint.Canon(F); Lst<(string, long)> @out = [];
        foreach (var (x, (_, _, r)) in zip(c.lines, c.@out)) {
            var d = r is not null && on(r.dst) ? r.dst![0] : null;
            long? s = d is { k: 1 or 2 } ? d.sym : null;
            var q = s is long v ? F.syms.Get(v) : null;
            if (q?.kind is 3 or 4 && D[s!.Value].Count == 1 && U[s.Value].Count == 1 && d!.cls is 1 or 2 or 5 && d.size is 1 or 2 or 4 or 8) @out.Add((shape(x), s.Value));
        }
        return @out;
    }

    /// <summary>[(definition without numbers, ("row", number))] of the values that go into a variable, or a part of one, are read once
    /// and are replaced in the same block: `x = x &amp; C; x = x | D`</summary>
    // rcfix.py:94
    public static Lst<(string x, Tup s)> pairs(rcil.Fun F) {
        var c = new rcprint.Canon(F); Lst<(string, Tup)> @out = [];
        Dict<long?, Lst<long>> open_ = new(); Dict<long?, long> made = new();
        Dict<long, string> text = new();
        foreach (var (x, (_, _, r)) in zip(c.lines, c.@out)) if (r is not null) text[r.i!.Value] = shape(x);

        void read(rcil.Leaf x) {
            if (on(x.sym) && x.k != 3 && open_.Get(x.sym) is { } o) o[1] += 1;
        }
        foreach (var r in F.rows) {
            if (r.kind == 0x19) open_ = new();
            if ((r.fl & 1) == 0) continue;
            foreach (var x in r.src ?? []) read(x);
            foreach (var x in r.dst ?? []) {
                if (x.k == 6) {
                    read(x);
                    continue;
                }
                long? s = x.sym;
                if (open_.Get(s) is { } o && o[1] == 1 && text.Has(o[0])) @out.Add((text[o[0]], new Tup("row", o[0])));
                open_.Pop(s, null!);
                var q = on(r.src) ? r.src![0] : null;
                long? op = r.op == 0x510 && q?.k == 1 ? made.TryGet(q.sym, out long m) ? m : null : r.op;
                made[s] = r.op;
                if (x.k == 2 && x.cls is 1 or 2 or 5 && x.size is 1 or 2 or 4 or 8 && op is not (null or 0x545 or 0x510 or 0x511)) open_[s] = [r.i!.Value, 0];
            }
        }
        return @out;
    }

    /// <summary>variables of the list F with one definition and one use that the list G, compiled from its text, no longer has.
    /// GoptSingleUseCopyProp moves such a value to its use, but its candidates are collected once, before its first run:
    /// where the variable had a second reading or definition then, or did not exist yet, it stays</summary>
    // rcfix.py:133
    public static Set<Val> lost(rcil.Fun F, rcil.Fun G) {
        Counter<string> have = new(singles(G).Select(q => q.x)); Set<Val> @out = [];
        foreach (var (x, s) in singles(F))
            if (have[x] != 0) have[x] -= 1;
            else @out.Add(s);
        have = new(pairs(G).Select(q => q.x));
        foreach (var (x, s) in pairs(F))
            if (have[x] != 0) have[x] -= 1;
            else @out.Add(s);
        return @out;
    }

    /// <summary>one round trip; after the optimizer every form of the flow is tried, the first that gives the code is kept,
    /// else the one with the fewest different instructions; values the compiler moved to their only use are kept apart in a
    /// second text</summary>
    // rcfix.py:152
    public static Obj? trip(string addr, string point = "opt") {
        var d = truth(addr, point);
        if (d is null || !on(d["F"])) return null;
        Obj? best = null; Set<string> seen = [];

        static (bool, long) rank(Obj r) => (on(r.Get("code")), -r.Long("rows", 1 << 20));
        foreach (var form in point != "first" ? rcil2c.FORMS : rcil2c.FORMS.Cut(null, 1)) {
            Set<Val> keep = []; Obj? r = null;
            foreach (var _ in range(4)) {
                r = one_form(addr, d, point, form, seen, keep);
                if (r is null) break;
                var G = r.Pop("list", Val.None).As<rcil.Fun>();
                if (best is null || rank(r).CompareTo(rank(best)) > 0) best = r;
                var more = G is not null && point == "opt" && !on(r.Get("code")) ? lost(d["F"].As<rcil.Fun>()!, G) - keep : [];
                if (!on(more)) break;
                keep = keep | more;
            }
            if (best is not null && (on(best.Get("code")) || r is not null && on(r.Get("unsup")))) break;
        }
        return best;
    }

    /// <summary>the lines of a difference without its head lines</summary>
    static Lst<string> changes(Lst<string> a, Lst<string> b) => new(difflib.unified_diff(a, b, lineterm: "", n: 0).Where(x => !x.StartsWith("---", "+++", "@@")));

    // rcfix.py:182
    public static Obj? one_form(string addr, Obj d, string point, string form, Set<string> seen, Set<Val>? keep = null) {
        var (pt, _) = where(point);
        var F = d["F"].As<rcil.Fun>()!; var flags = d["flags"].As<Lst<string>>()!; var own = d["code"].As<rcprint.Code>();
        Obj res = new([("addr", addr), ("nstm", new rcprint.Canon(F).lines.Count), ("form", form)]);
        string text;
        try {
            var R = on(keep) ? new(F.rows.Select(r => keep!.Has(new Tup("row", r.i)) ? r with { keep = 1 } : r)) : F.rows;
            var S = source(F with { rows = R, keep = keep }, point);
            if (on(keep)) {
                S = S with { keep = keep };
                res["keep"] = keep!.Count;
            }
            text = new rcil2c.Printer(S, form: form).text();
        } catch (rcil2c.Unsupported e) {
            res["unsup"] = e.Message;
            return res;
        }
        if (seen.Has(text)) return null;
        seen.Add(text);
        res["text"] = text;
        var c = rcil0.capture(text, flags, point: pt);
        var G = c.funcs.Get("rt_fn");
        if (G is null) {
            Lst<string> @out = new((c.@out ?? "").Lines().Where(x => x.Contains("error")));
            res["err"] = (on(@out) ? @out[0] : (c.@out ?? "").Cut(-200)).Cut(-200);
            return res;
        }
        res["list"] = Val.Of(G);
        var (A, B) = (new rcprint.Canon(F).lines, new rcprint.Canon(G).lines);
        res["stm"] = A == B;
        if (A != B) res["diff"] = Val.Of(changes(A, B).Cut(0, 60));
        var (code, _) = rcprint.objcode(text, flags, "rt_fn");
        res["code"] = rcprint.same_code(own, code);
        if (!on(res["code"]) && code is not null && own is not null) {
            var dl = changes(rcprint.dis(own), rcprint.dis(code));
            (res["rows"], res["asm"]) = (dl.Count, Val.Of(dl.Cut(0, 30)));
        }
        return res;
    }

    /// <summary>a statement without the numbers of variables / labels and without 0x512, the wrapper the optimizer puts around
    /// loads while it works (Canonicalize .. CleanUp)</summary>
    // rcfix.py:218
    public static string bare(string x) {
        while (x.Contains("op_512(")) {
            long i = x.Index("op_512(");
            long j = i + 7, n = 1;
            while (j < x.Length && n != 0) {
                n += x[(int)j] switch { '(' => 1, ')' => -1, _ => 0 };
                j += 1;
            }
            x = x.Cut(null, i) + x.Cut(i + 7, j - 1) + x.Cut(j);
        }
        return LOCAL.sub(m => m.g().Cut(0, 1), x);
    }

    static readonly Rx SKIP = re.compile("memset|freemem|InDPStub|BvAlloc|HshInit|GoptList|security|IsHuge|WorthIt|WorthGlob|SearchCmovs|GrInit");
    /// <summary>for every line of the wanted (optimized) list that the printed text does not end with: the pass that took it away.
    /// -> [(pass or "text", wanted line, [new lines of that step])]</summary>
    // rcfix.py:231
    public static Lst<(string pass, string line, Lst<string> news)> passes(string addr) {
        var d = truth(addr, "opt");
        var r = Json.obj($"{where("opt").dir}/{addr}.json");
        if (!on(r.Get("text")) || on(r.Get("err"))) return [];
        return passes(d!, r.Str("text"));
    }
    /// <summary>the same for any text (scripts/wayback.cs: the reader's own); extra: the lines the text ends with and the wanted list has not</summary>
    internal static Lst<(string pass, string line, Lst<string> news)> passes(Obj d, string text, List<string>? extra = null) {
        var want = new rcprint.Canon(d["F"].As<rcil.Fun>()!).lines;
        var (pts, names) = rcfork.callees("GlobalOptimize");
        Lst<(string w, rcil.Fun F)> S = new(rcfork.steps(text, d["flags"].As<Lst<string>>()!, "rt_fn", list(pts.Where(x => !SKIP.Has(x)))).Select(q => (names.Get(q.Item1, q.Item1), q.Item2)));
        Lst<Counter<string>> cnt = new(S.Select(q => new Counter<string>(new rcprint.Canon(q.F).lines.Select(bare))));
        if (!on(cnt)) return [];
        Counter<string> need = new(want.Select(bare)); if (extra is not null) foreach (var (w, n) in (cnt[-1] - need).Items) for (long k = 0; k < n; k++) extra.Add(w); Lst<(string, string, Lst<string>)> @out = [];
        foreach (var (w, n) in need.Items) {
            if (cnt[-1][w] >= n) continue;
            long i = cnt.Count - 1;
            while (i >= 0 && cnt[i][w] < n) i--;
            if (i < 0) @out.Add(("text", w, list(cnt[0] - need).Cut(null, 3)));
            else @out.Add((S[i + 1].w, w, list(cnt[i + 1] - cnt[i]).Cut(null, 3)));
        }
        return @out;
    }

    // rcfix.py:261
    public static Tup one_passes(Val addr) {
        try {
            return new(addr, Val.Of(passes((string)addr)));
        } catch (Exception e) {
            return new(addr, Val.Of(new Lst<(string, string, Lst<string>)>([("bug", F("%s: %s", errname(e), e.Message.Cut(0, 120)), [])])));
        }
    }

    // rcfix.py:268
    public static void cmd_passes(Lst<string> a) {
        var (names, _, _) = args(a);
        Lst<string> A = [];
        string dr = where("opt").dir;
        foreach (var nm in names) {
            if (nm.StartsWith("0x")) {
                A.Add(nm);
                continue;
            }
            foreach (var q in rcprint.sample(nm)) if (File.Exists($"{dr}/{q}.json") && on(Json.obj($"{dr}/{q}.json").Get("diff"))) A.Add(q);
        }
        Counter<string> fn = new(), ln = new(); double t0 = time();
        using (var h = writer($"{dr}/passes.txt"))
            foreach (var v in Pool.map("rcfix.one_passes", A, scripts.game.procs)) {
                Set<string> seen = [];
                foreach (var q in v[1].As<Lst<Val>>()!) {
                    string w = (string)q[0];
                    h.WriteLine(F("%s | %s | %s | %s", v[0], w, q[1], " ;; ".Join(rcprint.texts(q[2]))));
                    ln[w] += 1;
                    seen.Add(w);
                }
                foreach (var w in seen) fn[w] += 1;
                h.Flush();
            }
        print(F("%d functions, %.0f s", A.Count, time() - t0));
        foreach (var (w, n) in fn.MostCommon(40)) print(F("%4d functions %5d lines  %s", n, ln[w], w));
    }

    // rcfix.py:293
    public static Obj? one(Val a) {
        string addr = (string)a[0], point = (string)a[1];
        try {
            return trip(addr, point);
        } catch (Exception e) {                                          // a printer bug must not stop the run
            return new([("addr", addr), ("bug", F("%s: %s", errname(e), e.Message.Cut(0, 160)))]);
        }
    }

    // rcfix.py:301
    public static (Lst<string> names, string point, long? n) args(Lst<string> a) {
        string point = "opt"; long? n = null; Lst<string> names = [];
        for (long i = 0; i < a.Count; i++) {
            if (a[i] == "--point") point = a[++i];
            else if (a[i] == "--n") n = int64(a[++i]);
            else names.Add(a[i]);
        }
        return (names, point, n);
    }

    // rcfix.py:314
    public static void cmd_rt(Lst<string> a) {
        var (names, point, n) = args(a);
        var (_, dr) = where(point);
        Directory.CreateDirectory(dr);
        var (run, t0) = (strftime("%m-%d %H:%M:%S"), time());
        using (var h = writer($"{dr}/hist.jsonl", more: true))
            foreach (var nm in names)
                foreach (var v in Pool.map("rcfix.one", rcprint.sample(nm).Cut(null, n).Select(x => new Tup(x, point)), scripts.game.procs))
                    if (v.As<Obj>() is { } r) {
                        save($"{dr}/{r.Str("addr")}.json", Json.dumps(r));
                        h.WriteLine(Json.dumps(new Obj([("run", run), ("s", nm), ("a", r["addr"]), ("r", "".Join(new[] { "stm", "code" }.Select(k => on(r.Get(k)) ? k.Cut(0, 1) : "-")))])));
                    }
        print(F("done, %.0f s", time() - t0));
        flush();
        cmd_table(a);
        cmd_cmp(a);
    }

    // rcfix.py:331
    public static void cmd_cmp(Lst<string> a) {
        var (names, point, _) = args(a);
        Dict<string, Dict<string, string>> runs = new();
        foreach (var l in lines($"{where(point).dir}/hist.jsonl")) {
            var d = Json.loads(l).As<Obj>()!;
            if (names.Contains(d.Str("s"))) runs.SetDefault(d.Str("run"), () => new())[d.Str("a")] = d.Str("r");
        }
        if (runs.Count < 2) return;
        var y = runs.PopItem().Item2;
        Dict<string, string> x = new();
        foreach (var d in runs.Values) x.Update(d);
        foreach (var (k, w) in new[] { (1, "code"), (0, "list") })
            foreach (var (nm, f) in new (string, Func<char, char, bool>)[] { ("lost", (p, q) => p != '-' && q == '-'), ("gained", (p, q) => p == '-' && q != '-') }) {
                Lst<string> z = new(y.Where(q => x.Has(q) && f(x[q][k], y[q][k])));
                print(F("%s %s %d: %s", w, nm, z.Count, " ".Join(z.Cut(null, 14))));
            }
    }

    static readonly Rx ERR = re.compile("^.*?error");
    // rcfix.py:350
    public static void cmd_table(Lst<string> a) {
        var (names, point, _) = args(a);
        Counter<string> tot = new(), why = new(); Dict<string, string> ex = new();
        foreach (var nm in names) {
            Counter<string> c = new();
            foreach (var q in rcprint.sample(nm)) {
                string p = $"{where(point).dir}/{q}.json";
                if (!File.Exists(p)) continue;
                var r = Json.obj(p);
                c["n"] += 1;
                foreach (var k in new[] { "unsup", "err", "bug" })
                    if (on(r.Get(k))) {
                        c[k] += 1;
                        string w = k + ": " + ERR.sub("error", r.Str(k)).Cut(0, 110);
                        why[w] += 1;
                        ex.SetDefault(w, q);
                    }
                bool stm = on(r.Get("stm")), code = on(r.Get("code"));
                c["stm"] += int64(stm);
                c["code"] += int64(code);
                c["code_not_stm"] += int64(code && !stm);
                c["stm_not_code"] += int64(stm && !code);
            }
            foreach (var (k, m) in c.Items) tot[k] += m;
            print(nm, new Dict<string, long>(c));
        }
        print("total", new Dict<string, long>(tot));
        foreach (var (w, n) in why.MostCommon(40)) print(F("%4d  %s  e.g. %s", n, w, ex[w]));
    }

    // rcfix.py:378
    public static void cmd_show(Lst<string> a) {
        var (names, point, _) = args(a);
        var d = truth(names[0], point);
        print("\n".Join(new rcprint.Canon(d!["F"].As<rcil.Fun>()!).lines));
        var r = trip(names[0], point)!;
        print(r.Get("text", ""));
        foreach (var k in new[] { "unsup", "err", "stm", "code", "rows" }) if (r.Has(k)) print(k, "=", r[k]);
        print("\n".Join(r.TryGet("diff", out var q) ? rcprint.texts(q) : []));
        print("\n".Join(r.TryGet("asm", out q) ? rcprint.texts(q) : []));
    }

    public static void main(Lst<string> argv) {
        if (!on(argv)) print(DOC);
        else new Dict<string, Action<Lst<string>>>([("rt", cmd_rt), ("table", cmd_table), ("show", cmd_show), ("cmp", cmd_cmp), ("passes", cmd_passes)])[argv[0]](argv.Cut(1));
    }
}
