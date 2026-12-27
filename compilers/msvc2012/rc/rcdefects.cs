/// <summary>rcdefects: what still differs in the non-exact functions of a benchmark sample, grouped into classes.
///
/// Works on any function (no true source needed; for matched functions rccat gives more: the true source line at each
/// place).  For every non-exact function of the result files the best candidate is produced again (rcdec with the stored
/// options), compiled with the stored flags and aligned with the game's instructions.  Every differing run is recorded
/// with a kind and a signature, and the report counts rows and functions per signature, largest first.
///
///     kinds   reg       same instructions, only register names differ           (register allocation)
///             frame     same instructions, only stack offsets / frame size differ (frame layout)
///             target    same jumps or calls, only the target differs             (a consequence of other differences)
///             operand   same mnemonics, another operand shape                    (width, addressing mode, constant)
///             stream    other instructions                                        (the source makes other code)
///     signature   the mnemonics on both sides with the operands reduced to their class: r8 r16 r32 r64 xmm,
///                 [stk] for a stack slot, [mem] for other memory, imm, sym for a relocated target
///
///     rc rcdefects run SAMPLE[,SAMPLE...] [--procs 2]     -> runs/defects_&lt;first sample>.jsonl
///     rc rcdefects report SAMPLE [--top 40] [--kind stream] [--ex 2]
///     rc rcdefects show SAMPLE ADDR                      the candidate text and its differing places</summary>
public static partial class rcdefects {
    const string DOC = """
        rcdefects: what still differs in the non-exact functions of a benchmark sample, grouped into classes.

        Works on any function (no true source needed; for matched functions rccat gives more: the true source line at each
        place).  For every non-exact function of the result files the best candidate is produced again (rcdec with the stored
        options), compiled with the stored flags and aligned with the game's instructions.  Every differing run is recorded
        with a kind and a signature, and the report counts rows and functions per signature, largest first.

            kinds   reg       same instructions, only register names differ           (register allocation)
                    frame     same instructions, only stack offsets / frame size differ (frame layout)
                    target    same jumps or calls, only the target differs             (a consequence of other differences)
                    operand   same mnemonics, another operand shape                    (width, addressing mode, constant)
                    stream    other instructions                                        (the source makes other code)
            signature   the mnemonics on both sides with the operands reduced to their class: r8 r16 r32 r64 xmm,
                        [stk] for a stack slot, [mem] for other memory, imm, sym for a relocated target

            rc rcdefects run SAMPLE[,SAMPLE...] [--procs 2]     -> runs/defects_<first sample>.jsonl
            rc rcdefects report SAMPLE [--top 40] [--kind stream] [--ex 2]
            rc rcdefects show SAMPLE ADDR                      the candidate text and its differing places

        """;
    public static readonly string OUT = rcpath.in_project("runs");

    public static readonly Lst<string> R64 = "rax rbx rcx rdx rsi rdi rbp rsp r8 r9 r10 r11 r12 r13 r14 r15".Words();
    public static readonly Lst<string> R32 = "eax ebx ecx edx esi edi ebp esp r8d r9d r10d r11d r12d r13d r14d r15d".Words();
    public static readonly Lst<string> R16 = "ax bx cx dx si di bp sp r8w r9w r10w r11w r12w r13w r14w r15w".Words();
    public static readonly Lst<string> R8 = "al bl cl dl sil dil bpl spl r8b r9b r10b r11b r12b r13b r14b r15b ah bh ch dh".Words();
    public static readonly Dict<string, string> REGCLASS = new([.. R64.Select(r => (r, "r64")), .. R32.Select(r => (r, "r32")), .. R16.Select(r => (r, "r16")), .. R8.Select(r => (r, "r8"))]);
    static readonly Rx _TOK = re.compile(@"[A-Za-z_?@$][A-Za-z0-9_?@$.]*|0x[0-9a-fA-F]+|\d+");

    /// <summary>the operand text with every operand reduced to its class</summary>
    // rcdefects.py:42
    public static string opclass(string ops) {
        Lst<string> @out = [];
        foreach (string o in on(ops) ? ops.SplitBy(",").Select(x => x.Strip()) : []) {
            var m = re.search(@"\[(.*)\]", o);
            if (m is not null) {
                string inner = m.g(1);
                string sz = o.Contains("ptr") ? o.SplitBy("ptr")[0].Strip() + " " : "";
                if (re.search(@"\brsp\b", inner) is not null) @out.Add(sz + "[stk]");
                else if (re.search(@"\brip\b", inner) is not null || !_TOK.findall(inner).Any(t => REGCLASS.Has(t))) @out.Add(sz + "[glob]");
                else {
                    long n = _TOK.findall(inner).LongCount(t => REGCLASS.Has(t));
                    string sc = inner.Contains('*') ? "*" : "";
                    @out.Add(sz + F("[mem%d%s]", n, sc));
                }
                continue;
            }
            if (REGCLASS.Has(o)) @out.Add(REGCLASS[o]);
            else if (re.fullmatch(@"[xy]mm\d+", o) is not null) @out.Add("xmm");
            else if (re.fullmatch(@"-?(0x[0-9a-fA-F]+|\d+)", o) is not null) @out.Add("imm");
            else @out.Add("sym");
        }
        return ", ".Join(@out);
    }

    // rcdefects.py:70
    public static string _blank(string text, string what) {
        if (what == "reg") return _TOK.sub(m => REGCLASS.Get(m.g(0), re.fullmatch(@"[xy]mm\d+", m.g(0)) is not null ? "xmm" : m.g(0)), text);
        if (what == "frame") {
            string t = re.sub(@"\[rsp[^\]]*\]", "[stk]", text);
            return re.sub(@"^(sub|add) rsp, .*$", @"\1 rsp, N", t);
        }
        return text;
    }

    /// <summary>kind of one differing run (game instructions, ours)</summary>
    // rcdefects.py:80
    public static string kind_of(Lst<rccmp.GI> G, Lst<rccmp.GI> O) {
        Lst<string> gt = new(G.Select(g => F("%s %s", g.mn, g.ops)));
        Lst<string> ot = new(O.Select(o => F("%s %s", o.mn, o.ops)));
        if (!G.Select(g => g.mn).SequenceEqual(O.Select(o => o.mn))) return "stream";
        if (G.All(g => g.mn.StartsWith("j") || g.mn == "call")) return "target";
        if (gt.Select(t => _blank(t, "frame")).SequenceEqual(ot.Select(t => _blank(t, "frame")))) return "frame";
        if (gt.Select(t => _blank(t, "reg")).SequenceEqual(ot.Select(t => _blank(t, "reg")))) return "reg";
        if (gt.Select(t => _blank(_blank(t, "frame"), "reg")).SequenceEqual(ot.Select(t => _blank(_blank(t, "frame"), "reg")))) return "reg+frame";
        return "operand";
    }

    static Val texts(IEnumerable<string> s) => Val.Of(new Lst<Val>(s.Select(t => (Val)t)));

    // rcdefects.py:97
    public static Obj _job(Val x) {
        var r = x.As<Obj>()!;
        string a = r.Str("addr");
        Obj o = new((r.Get("best_opts").As<Obj>() ?? new()).Items);
        if (o.Has("flip")) o["flip"] = Val.Of(new Lst<Val>(o.List("flip").Select(f => (Val)new Tup([.. f.As<Lst<Val>>()!]))));
        string text; rccmp.Res res;
        try {
            text = rcdec.decompile(a, o).Item1;
            res = rccmp.compile_and_compare(text, r.Str("flags").Words(), int64(a, 16), r.Long("size"));
        } catch (Exception e) when (e is not SystemExit) {
            return new([("addr", a), ("size", r["size"]), ("err", F("%s %s", errname(e), e.Message))]);
        }
        if (!on(res.ok)) return new([("addr", a), ("size", r["size"]), ("err", "nobuild")]);
        Lst<Val> runs = [];
        foreach (var (_, G, O) in res.diff)
            runs.Add(Val.Of(new Obj([("kind", kind_of(G, O)),
                ("g", texts(G.Select(g => F("%s %s", g.mn, g.ops)))), ("o", texts(O.Select(q => F("%s %s", q.mn, q.ops)))),
                ("sg", texts(G.Select(g => F("%s %s", g.mn, opclass(g.ops))))),
                ("so", texts(O.Select(q => F("%s %s", q.mn, opclass(q.ops))))),
                ("at", on(G) ? F("%#x", G[0].addr) : null)])));
        return new([("addr", a), ("size", r["size"]), ("rows", res.rows), ("n", r.Get("n")), ("runs", Val.Of(runs)), ("text", text)]);
    }

    static Lst<Obj> objects(string p) => new(read(p).SplitBy("\n").Where(l => on(l.Strip())).Select(l => Json.loads(l).As<Obj>()!));

    // rcdefects.py:121
    public static void run(Lst<string> samples, long procs = 2) {
        Lst<Obj> R = [];
        foreach (string s in samples) R.Extend(objects(path(OUT, F("rcbench_%s.jsonl", s))));
        R = new(R.Where(r => r["status"] == "ok" && r.Long("best_rows") > 0));
        string @out = path(OUT, F("defects_%s.jsonl", samples[0]));
        using (var f = writer(@out))
            foreach (var d in Pool.map("rcdefects._job", R, procs)) f.WriteLine(Json.dumps(d));
        print(F("functions %d -> %s", R.Count, @out.Replace('/', '\\')));
    }

    // rcdefects.py:134
    public static Lst<Obj> load(string sample) => objects(path(OUT, F("defects_%s.jsonl", sample)));

    // rcdefects.py:139
    public static void report(string sample, long top = 40, string? kind = null, long ex = 2) {
        Lst<Obj> D = new(load(sample).Where(d => d.Has("runs")));
        IEnumerable<Obj> runs(Obj d) => d.List("runs").Select(r => r.As<Obj>()!);
        string five(Obj r, string k) => " ; ".Join(r.List(k).Cut(null, 5).Select(t => (string)t));
        Counter<string> kr = [], kf = [];
        foreach (var d in D) {
            Set<string> seen = [];
            foreach (var r in runs(d)) {
                long n = max(r.List("g").Count, r.List("o").Count);
                kr[r.Str("kind")] += n;
                seen.Add(r.Str("kind"));
            }
            foreach (string k in seen) kf[k] += 1;
        }
        print(F("%d non-exact functions, %d differing rows", D.Count, sum(kr.Values)));
        foreach (var (k, n) in kr.MostCommon()) print(F("  %-10s %6d rows in %4d functions", k, n, kf[k]));
        var mix = new Counter<string>(D.Select(d => " + ".Join(sorted(set(runs(d).Select(r => r.Str("kind")))))));
        print("functions by the kinds they still have: " + "; ".Join(mix.MostCommon(8).Select(kv => F("%s: %d", kv.k, kv.n))));
        Counter<(string, string, string)> sig = [];
        Dict<(string, string, string), Set<string>> fns = new(() => []);
        Dict<(string, string, string), Lst<(string, string, string)>> exa = new(() => []);
        foreach (var d in D)
            foreach (var r in runs(d)) {
                if (on(kind) && r.Str("kind") != kind) continue;
                var key = (r.Str("kind"), five(r, "sg"), five(r, "so"));
                sig[key] += max(r.List("g").Count, r.List("o").Count);
                fns[key].Add(d.Str("addr"));
                if (exa[key].Count < ex) exa[key].Add((d.Str("addr"), five(r, "g").Cut(null, 110), five(r, "o").Cut(null, 110)));
            }
        print("signatures (rows, functions): game | ours");
        string or(string t) => on(t) ? t : "-";
        foreach (var (key, n) in sorted(sig.Items, key: kv => (-(long)fns[kv.k].Count, -kv.v)).Cut(null, top)) {
            print(F("%4d rows %3d fn  %-8s %s  |  %s", n, fns[key].Count, key.Item1, or(key.Item2.Cut(null, 90)), or(key.Item3.Cut(null, 90))));
            foreach (var (a, g, o) in exa[key]) print(F("        %s  %s  |  %s", a, or(g), or(o)));
        }
    }

    // rcdefects.py:174
    public static void show(string sample, string addr) {
        foreach (var d in load(sample))
            if (d["addr"] == addr) {
                print(on(d.Get("text")) ? d["text"] : d.Get("err"));
                foreach (var q in d.Has("runs") ? d.List("runs") : []) {
                    var r = q.As<Obj>()!;
                    print(F("-- %s at %s", r["kind"], r["at"]));
                    foreach (var t in r.List("g")) print("   game  " + (string)t);
                    foreach (var t in r.List("o")) print("   ours  " + (string)t);
                }
                return;
            }
        print("not in the result file (exact, or not in the sample)");
    }

    // rcdefects.py:188
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Contains(k) ? argv[argv.Index(k) + 1] : null;
        if (argv.Count >= 2 && argv[0] == "run") run(argv[1].SplitBy(","), int64(opt("--procs") ?? "2"));
        else if (argv.Count >= 2 && argv[0] == "report") report(argv[1], int64(opt("--top") ?? "40"), opt("--kind"), int64(opt("--ex") ?? "2"));
        else if (argv.Count >= 3 && argv[0] == "show") show(argv[1], argv[2]);
        else print(DOC);
    }
}
