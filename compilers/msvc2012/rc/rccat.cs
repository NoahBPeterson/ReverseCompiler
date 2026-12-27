/// <summary>rccat: what the bytes -> source reader (rcdec) writes differently from a known source, place by place.
/// 
/// For a matched function the reader's candidate and the true source (the submitted match) are both compiled.  The
/// candidate's instructions are aligned with the game's (rccmp); inside every differing run a second alignment on the
/// instruction SHAPES (registers blanked) splits the rows into
/// 
///     reg      the same instruction with other registers            (register allocation decided differently)
///     frame    the same instruction with another stack offset        (frame layout)
///     target   the same jump to another place
///     stream   the instruction stream itself differs                 (the source makes the compiler emit other code)
/// 
/// For every stream place the source lines of both sides are listed: the candidate's from its own listing, the truth's
/// from the truth's listing, whose instructions are the game's one to one.  That pair (what the reader wrote / what a
/// source that gives the game's code has there) is the reader's defect at that place; places are grouped by the
/// mnemonics on both sides.
/// 
///     rc rccat run SAMPLE [--procs 2] [--only A,B]     reads runs/rcbench_SAMPLE.jsonl
///     rc rccat report SAMPLE [SAMPLE ...] [--top 30] [--ex 2]
///     rc rccat show SAMPLE ADDR
/// Results: runs/cat_SAMPLE.jsonl</summary>
public static partial class rccat {
    const string DOC = """
        rccat: what the bytes -> source reader (rcdec) writes differently from a known source, place by place.

        For a matched function the reader's candidate and the true source (the submitted match) are both compiled.  The
        candidate's instructions are aligned with the game's (rccmp); inside every differing run a second alignment on the
        instruction SHAPES (registers blanked) splits the rows into

            reg      the same instruction with other registers            (register allocation decided differently)
            frame    the same instruction with another stack offset        (frame layout)
            target   the same jump to another place
            stream   the instruction stream itself differs                 (the source makes the compiler emit other code)

        For every stream place the source lines of both sides are listed: the candidate's from its own listing, the truth's
        from the truth's listing, whose instructions are the game's one to one.  That pair (what the reader wrote / what a
        source that gives the game's code has there) is the reader's defect at that place; places are grouped by the
        mnemonics on both sides.

            rc rccat run SAMPLE [--procs 2] [--only A,B]     reads runs/rcbench_SAMPLE.jsonl
            rc rccat report SAMPLE [SAMPLE ...] [--top 30] [--ex 2]
            rc rccat show SAMPLE ADDR
        Results: runs/cat_SAMPLE.jsonl

        """;
    public static readonly string OUT = rcpath.in_project("runs");

    /// <summary>the instruction with its registers blanked (width and class kept), stack offsets kept</summary>
    // rccat.py:42
    public static string shape_reg(rccmp.GI g) {
        static string f(M m) {
            string n = m.g(1);
            if (n.Cut(1, 3) == "mm") return "X";
            var (b, c) = rcwhy.NAME2[n];
            return b == 5 ? n : "R" + c;
        }
        return rcwhy.REG_RE.sub(f, g.key);
    }

    public const string CALLEE = @"(?:rbx|rbp|rsi|rdi|r1[2-5]|xmm(?:[6-9]|1[0-5]))";
    public static readonly Rx SAVE = re.compile(
        @"^(?:push \w+|pop \w+|(?:sub|add) rsp, \S+|mov (?:rax|r11), rsp|mov rsp, r11|lea (?:rsp|r11|rbp), .*|" +
        @"(?:mov|movaps|movups|movdqa|movsd|movss) \w+ ptr \[(?:rsp|rax|r11|rbp)[^\]]*\], " + CALLEE + @"|" +
        @"(?:mov|movaps|movups|movdqa|movsd|movss) " + CALLEE + @", \w+ ptr \[(?:rsp|rax|r11|rbp)[^\]]*\])$");

    /// <summary>a row of a stream place: 'save' (prologue / epilogue: which callee-saved registers the function uses and
    /// where it saves them - a consequence of register allocation), 'pad' (alignment), or 'code'</summary>
    // rccat.py:60
    public static string rowclass(rccmp.GI g) {
        if (g.mn is "nop" or "int3") return "pad";
        if (SAVE.match($"{g.mn} {g.ops}") is not null) return "save";
        return "code";
    }

    /// <summary>-> (instruction list with listing lines, obj, decorated name, None) or (None, None, None, error)</summary>
    // rccat.py:70
    public static (rccmp.IL? ins, rccoff.Obj? obj, string? nm, string? err) compiled(string text, Lst<string> flags, long va, string? hint) {
        var r = rccl.compile_text(text, [.. flags.Where(f => f != "/w"), "/w"], want_obj: true);
        if (r.rc != 0 || !on(r.obj)) return (null, null, null, (r.@out ?? "").Cut(-300));
        string? nm = on(hint) ? rccl.pick(r.funcs, hint!) : null;
        if (!on(nm)) return (null, null, null, "function not in the listing");
        var obj = new rccoff.Obj(r.obj!);
        return (rccmp.ours(r.funcs[nm!], obj, nm!, va), obj, nm, null);
    }

    // rccat.py:82
    public static string? srcline(Lst<string> lines, long? n) {
        if (!on(n) || n < 1 || n > lines.Count) return null;
        return lines[n!.Value - 1].Strip();
    }

    // rccat.py:88
    public static Obj one(string addr, Obj? opts) {
        long va = int64(addr, 16);
        long? size = (pdbfull.get(addr) ?? new()).Opt("size") ?? rctruth.size_of(addr);
        var fl = rcstage.flags_of(addr);
        string? T = rcstage.truth_source(addr);
        Obj row = new([("addr", addr), ("size", size)]);
        if (!on(T)) {
            row["status"] = "no truth";
            return row;
        }
        string C = rcstage.candidate(addr, opts);
        var G = rccmp.game(va, size!.Value);
        var (OT, objT, nmT, errT) = compiled(T!, fl, va, rcbase.target_name(addr, T!));
        if (OT is null) {
            row["status"] = "truth does not build";
            row["err"] = errT;
            return row;
        }
        if (rccmp.compare(G, OT, objT).rows != 0) {
            row["status"] = "truth does not reproduce the game here";
            return row;
        }
        var (O, obj, nm, err) = compiled(C, fl, va, F("FUN_%x", va));
        if (O is null) {
            row["status"] = "candidate does not build";
            row["err"] = err;
            return row;
        }
        var res = rccmp.compare(G, O, obj);
        Dict<Id, long> gi = new(enumerate(G).Select(q => (new Id(q.x), q.i)));
        Dict<Id, long> oi = new(enumerate(O).Select(q => (new Id(q.x), q.i)));
        Lst<string> Tl = T!.SplitBy("\n"), Cl = C.SplitBy("\n");
        Lst<long?> tline = OT.Count == G.Count ? new(OT.Select(x => x.line)) : new Lst<long?> { null } * G.Count;
        Counter<string> n = new();
        Lst<(Obj p, Lst<string> shapes)> places = [];
        Lst<string> code_g = [], code_o = [];
        foreach (var (tag, gs, os_) in res.diff) {
            if (tag == "target") {
                n["target"] += 1;
                continue;
            }
            Lst<string> sa = new(gs.Select(rcwhy.shape)), sb = new(os_.Select(rcwhy.shape));
            var sm = new SequenceMatcher<string>(sa, sb, autojunk: false);
            foreach (var (t2, i1, i2, j1, j2) in sm.get_opcodes()) {
                if (t2 == "equal") {
                    foreach (var i in range(i2 - i1)) {
                        var (g, o) = (gs[i1 + i], os_[j1 + i]);
                        n[shape_reg(g) == shape_reg(o) ? "reg" : "frame"] += 1;
                    }
                    continue;
                }
                Lst<rccmp.GI> ga = gs.Cut(i1, i2), oa = os_.Cut(j1, j2);
                Counter<string> cg = new(ga.Select(rowclass)), co = new(oa.Select(rowclass));
                foreach (string c in new[] { "save", "pad" }) n[c] += max(cg[c], co[c]);
                code_g.Extend(ga.Where(g => rowclass(g) == "code").Select(rcwhy.shape));
                code_o.Extend(oa.Where(o => rowclass(o) == "code").Select(rcwhy.shape));
                if (cg["code"] == 0 && co["code"] == 0) continue;
                ga = new(ga.Where(g => rowclass(g) == "code"));
                oa = new(oa.Where(o => rowclass(o) == "code"));
                // source lines: of the rows themselves, else of the neighbours on that side
                Lst<long> gl = sorted(set(ga.Select(g => tline[gi[new Id(g)]]).Where(x => on(x)).Select(x => x!.Value)));
                Lst<long> ol = sorted(set(oa.Where(o => on(o.line)).Select(o => o.line!.Value)));
                if (!on(ga)) {
                    long? k = i1 > 0 ? gi[new Id(gs[i1 - 1])] : on(gs) ? gi[new Id(gs[0L])] : null;
                    gl = k is not null && on(tline[k.Value]) ? [tline[k.Value]!.Value] : [];
                }
                if (!on(oa)) {
                    long? k = j1 > 0 ? oi[new Id(os_[j1 - 1])] : on(os_) ? oi[new Id(os_[0L])] : null;
                    ol = k is not null && on(O[k.Value].line) ? [O[k.Value].line!.Value] : [];
                }
                static Val texts(IEnumerable<string?> s) => Val.Of(new Lst<Val>(s.Select(x => (Val)x)));
                static Val numbers(Lst<long> s) => Val.Of(new Lst<Val>(s.Select(x => (Val)x)));
                Lst<string> gsh = new(ga.Select(rcwhy.shape)), osh = new(oa.Select(rcwhy.shape));
                places.Add((new([
                    ("g", texts(ga.Cut(null, 14).Select(g => $"{g.mn} {g.ops}"))), ("o", texts(oa.Cut(null, 14).Select(o => $"{o.mn} {o.ops}"))),
                    ("sig", F("%s | %s", " ".Join(ga.Cut(null, 7).Select(g => g.mn)), " ".Join(oa.Cut(null, 7).Select(o => o.mn)))),
                    ("gs", texts(gsh)), ("os", texts(osh)),
                    ("tl", numbers(gl.Cut(null, 6))), ("cl", numbers(ol.Cut(null, 6))),
                    ("ts", texts(gl.Cut(null, 6).Select(x => srcline(Tl, x)))), ("cs", texts(ol.Cut(null, 6).Select(x => srcline(Cl, x))))]), gsh + osh));
            }
        }
        // code rows of the stream places: the same instruction on both sides at another position has MOVED (statement
        // order or the scheduler); the rest exists on one side only
        Counter<string> mg = new(code_g), mo = new(code_o);
        long moved = sum(mg.Keys, x => min(mg[x], mo[x]));
        n["moved"] = moved;
        n["only_game"] = code_g.Count - moved;
        n["only_ours"] = code_o.Count - moved;
        var mv = set(mg.Keys.Where(mo.Has));
        foreach (var (p, shapes) in places) p["moved"] = on(shapes) && all(shapes, mv.Has);
        row.Update([("status", "ok"), ("rows", res.rows), ("ng", G.Count), ("no", O.Count), ("n", Val.Of(new Obj(n.Items.Where(q => q.v != 0).Select(q => (q.k, (Val)q.v))))),
            ("places", Val.Of(new Lst<Val>(places.Select(q => Val.Of(q.p))))), ("lines_ok", OT.Count == G.Count)]);
        return row;
    }

    // rccat.py:175
    public static Val _job(Val a) {
        string addr = (string)a[0];
        double t0 = time();
        Obj row;
        try {
            row = one(addr, a[1].As<Obj>());
        } catch (Exception ex) when (ex is not SystemExit) {
            row = new([("addr", addr), ("status", "error"), ("err", F("%s: %s", errname(ex), ex.Message.Cut(null, 160))),
                ("tb", (ex.StackTrace ?? "").Cut(-500))]);
        }
        row["bench_rows"] = a[2];
        row["secs"] = round(time() - t0, 1);
        return Val.Of(row);
    }

    static IEnumerable<Obj> rows_in(string p) => read(p).Split('\n').Where(l => on(l.Strip())).Select(l => Json.loads(l).As<Obj>()!);

    // rccat.py:188
    public static Lst<Obj> run(string sample, long procs = 2, Set<string>? only = null) {
        Lst<Tup> jobs = [];
        foreach (var r in rows_in(path(OUT, F("rcbench_%s.jsonl", sample)))) {
            if (r["status"] != "ok" || r["best_rows"] == 0 || on(only) && !only!.Has(r.Str("addr"))) continue;
            jobs.Add(new(r["addr"], on(r.Get("best_opts")) ? r["best_opts"] : Val.Of(new Obj()), r["best_rows"]));
        }
        double t0 = time();
        Lst<Obj> rows = new((procs > 1 && jobs.Count > 1 ? Pool.map("rccat._job", jobs.Cast<object?>(), procs) : jobs.Select(j => _job(j))).Select(v => v.As<Obj>()!));
        if (!on(only)) save(path(OUT, F("cat_%s.jsonl", sample)), "\n".Join(rows.Select(r => Json.dumps(r))) + "\n");
        foreach (var r in rows)
            print(F("%s %-8s rows %s %s", r["addr"], r.Get("status"), r.Get("rows"), on(r.Get("n")) ? r["n"] : r.StrOr("err", "")!.Cut(-80)));
        print(F("%.0f s", time() - t0));
        report(rows);
        return rows;
    }

    // rccat.py:214
    public static Lst<Obj> load(IEnumerable<string> samples) {
        Lst<Obj> rows = [];
        foreach (string s in samples) rows.Extend(rows_in(path(OUT, F("cat_%s.jsonl", s))));
        return rows;
    }

    static string joined(Val s) => "; ".Join(s.As<Lst<Val>>()!.Select(x => (string)x));
    static string source(Val s) => " // ".Join(s.As<Lst<Val>>()!.Select(x => on(x) ? (string)x : "?"));

    // rccat.py:222
    public static void report(Lst<Obj> rows, long top = 30, long ex = 2) {
        Lst<Obj> ok = new(rows.Where(r => r.Get("status") == "ok"));
        Counter<string> c = new();
        foreach (var r in ok)
            foreach (var (k, v) in r.Sub("n").Items) c[k] += (long)v;
        long tot = sum(c.Values);
        print(F("functions %d (compared %d; %s)", rows.Count, ok.Count, new Dict<Val, long>(new Counter<Val>(
            rows.Where(r => r.Get("status") != "ok").Select(r => r.Get("status"))).Items)));
        print(F("differing rows %d over %d game instructions: %s",
            tot, sum(ok, r => r.Long("ng")), ", ".Join(c.MostCommon().Select(q => F("%s %d (%.0f %%)", q.k, q.n, 100.0 * q.n / max(1, tot))))));
        Counter<string> only = new();
        foreach (var r in ok) only["+".Join(sorted(r.Sub("n").Items.Where(q => on(q.v)).Select(q => q.k)))] += 1;
        print(F("functions by the kinds they have: %s", ", ".Join(only.MostCommon().Select(q => F("%s %d", q.k, q.n)))));
        Dict<string, Lst<(string a, Obj p)>> sig = new(() => []);
        long nm = 0;
        foreach (var r in ok)
            foreach (var q in r.List("places")) {
                var p = q.As<Obj>()!;
                if (on(p.Get("moved"))) {
                    nm += 1;
                    continue;
                }
                sig[p.Str("sig")].Add((r.Str("addr"), p));
            }
        print(F("code places that are not just moved: %d in %d groups (moved only: %d); the largest:",
            sum(sig.Values, v => v.Count), sig.Count, nm));
        foreach (var (s, v) in sorted(sig.Items, q => -(long)q.v.Count).Cut(null, top)) {
            print(F("%4d  in %2d functions  [%s]", v.Count, set(v.Select(q => q.a)).Count, s));
            foreach (var (a, p) in v.Cut(null, ex)) {
                string blank = " ".Times(a.Length);
                print(F("        %s game: %s", a, joined(p["g"]).Cut(null, 150)));
                print(F("        %s ours: %s", blank, joined(p["o"]).Cut(null, 150)));
                print(F("        %s true: %s", blank, source(p["ts"]).Cut(null, 170)));
                print(F("        %s cand: %s", blank, source(p["cs"]).Cut(null, 170)));
            }
        }
    }

    // rccat.py:257
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(2);
        }

        string? opt(string k, string? d = null) => argv.Contains(k) ? argv[argv.Index(k) + 1] : d;
        if (argv[0L] == "run") run(argv[1L], int64(opt("--procs", "2")!), on(opt("--only")) ? set(opt("--only")!.SplitBy(",")) : null);
        else if (argv[0L] == "report") {
            Lst<string> names = new(argv.Cut(1).Where(a => !a.StartsWith("--") && a != opt("--top") && a != opt("--ex")));
            report(load(names), int64(opt("--top", "30")!), int64(opt("--ex", "2")!));
        } else if (argv[0L] == "show") {
            foreach (var r in load([argv[1L]]))
                if (r["addr"] == argv[2L]) {
                    print(r["addr"], r.Get("status"), r.Get("rows"), r.Get("n"));
                    foreach (var q in on(r.Get("places")) ? r.List("places") : []) {
                        var p = q.As<Obj>()!;
                        print(F("  [%s]", p["sig"]));
                        print(F("     game: %s", joined(p["g"])));
                        print(F("     ours: %s", joined(p["o"])));
                        print(F("     true: %s", source(p["ts"])));
                        print(F("     cand: %s", source(p["cs"])));
                    }
                }
        }
    }
}
