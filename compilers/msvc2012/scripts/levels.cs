namespace scripts;

/// <summary>levels PROJECT[,PROJECT ..] N SEED OUT MIN MAX [kinds=own,lib]: how much of the way back works from each stage, on functions of the other projects (rcext; their sources are here).  Every function's own source file is
/// compiled with the lists taken on the way; then the text is made from
///   A  the first list, in front of GlobalOptimize (1009c270): only the printer is needed (rcil2c)
///   B  the list behind GlobalOptimize: the optimizer has to be undone as well (rcun)
///   C  the bytes: everything (the reader's first text, no search, no debug records)
/// and compiled with the project's flags.  runs/low/OUT.json: [project:address, size, {stage: [rows, wrong places, instructions, error]}]; a place = a stretch of differing lines, at least three equal lines between two of them</summary>
public static class levels {
    static readonly (long a, long b)[] CL = [(24, 200), (200, 400), (400, 700), (700, 1000), (1000, 2000), (2000, 4000), (4000, 1 << 30)];
    const int GAP = 3;
    static Lst<Val> score(Lst<string> x, Lst<string> y) {
        long rows = 0, places = 0, last = -100;
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(x, y, autojunk: false).get_opcodes()) {
            if (tag == "equal") continue;
            rows += Math.Max(i2 - i1, j2 - j1); if (i1 - last >= GAP) places++; last = i2;
        }
        return [rows, places, x.Count, ""];
    }
    static readonly System.Text.RegularExpressions.Regex NUM = new(@"\b(V|G|H|T|L|@)\d+", System.Text.RegularExpressions.RegexOptions.Compiled);
    /// <summary>two lists of one point against each other, the variables' numbers left out: [stretches that differ, variables of one list that are two in the other, [[lines of the true list, lines of the other] ..]]</summary>
    static Lst<Val> lists(rcil.Fun T, rcil.Fun M) {
        var x = new rcprint.Canon(T).lines; var y = new rcprint.Canon(M).lines; string bare(string l) => NUM.Replace(l.Replace("!", ""), "$1");
        var H = new Lst<Val>(); var to = new Dictionary<string, string>(); var back = new Dictionary<string, string>(); long split = 0;
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(new Lst<string>(x.Select(bare)), new Lst<string>(y.Select(bare)), autojunk: false).get_opcodes()) {
            if (tag != "equal") { H.Add(Val.Of(new Lst<Val> { Val.Of(new Lst<Val>(x.Cut(i1, i2).Take(12).Select(l => (Val)l.Cut(0, 260)))), Val.Of(new Lst<Val>(y.Cut(j1, j2).Take(12).Select(l => (Val)l.Cut(0, 260)))) })); continue; }
            for (long k = 0; k < i2 - i1; k++) foreach (var (a, b) in NUM.Matches(x[i1 + k]).Zip(NUM.Matches(y[j1 + k]))) {
                if (a.Value[0] is 'L' or '@' or 'G') continue;
                if (!to.TryAdd(a.Value, b.Value) && to[a.Value] != b.Value || !back.TryAdd(b.Value, a.Value) && back[b.Value] != a.Value) { split++; to[a.Value] = b.Value; back[b.Value] = a.Value; }
            }
        }
        return [H.Count, split, Val.Of(new Lst<Val>(H.Take(60)))];
    }
    static Lst<Val> none(string why) => [Val.None, Val.None, Val.None, why.Cut(0, 160)];

    /// <summary>the program to read from: "game" or an outside project</summary>
    internal static void turn(string project) { if (project == "game") { if (rcpe.EXT is not null) rcext.use(null); } else if (rcpe.EXT is null || (rcpe.EXT.name, rcpe.EXT.rec) != (project, false)) rcext.use(project, false); }
    internal static long size(string project, long a) => project == "game" ? rctruth.size_of(hex(a)) ?? 0 : rcext.info(a)!.size;
    /// <summary>bytes in which the program's function and the one the file's own compile gives differ, without the fields the linker fills (a callee known by its name alone has no address to compare); -1: the name is not in the object</summary>
    static long own(long a, rcext.Truth t) {
        var r = rccl.compile_text(t.text!, t.flags! + ["/w"], want_obj: true); if (!on(r.obj) || rcprint.codebytes(new rccoff.Obj(r.obj!), t.name!) is not { } C) return -1;
        long z = size("game", a); byte[] g = rcpe.image().read(a, z).b, c = C.code.b; if (c.Length < z) return z - c.Length; var skip = new HashSet<long>(C.rel.SelectMany(q => Enumerable.Range(0, q.typ == 1 ? 8 : 4).Select(k => q.o + k)));
        return Enumerable.Range(0, (int)z).Count(k => g[k] != c[k] && !skip.Contains(k));
    }
    internal static Dict<long, rcext.Truth> truths(string project, Lst<Val> A) {
        if (project != "game") return rcext.truths(project, A); var o = new Dict<long, rcext.Truth>();
        foreach (long a in A) {
            var t = o[a] = new rcext.Truth();
            if (Val.Of(rctruth.verified(hex(a))).As<Obj>() is { } v && on(v)) (t.text, t.name, t.flags, t.rows) = (v.Str("text"), v.Str("name"), new(((Val)v["flags"]).As<Lst<Val>>()!.Select(x => (string)x).Where(x => x != "/w")), 0);
            else if (rctruth.whole(hex(a)) is { } W) {                                                    // a whole file with headers of its own; its compile has to give the program's code
                (t.text, t.name, t.flags) = (System.IO.File.ReadAllText(W.file), W.name, W.flags); t.rows = own(a, t);
                if (t.rows != 0) { t.err = $"the file's own compile differs, bytes {t.rows}"; continue; }
            } else { t.err = "no source"; continue; }
            foreach (var ((_, pt), F) in rcil0.capture(t.text, t.flags + ["/w"], points: ["GlobalOptimize:enter", "GlobalOptimize:leave"], only: n => n == t.name).at.Items) if (pt.EndsWith("enter")) t.first = F; else t.opt = F;
        }
        return o;
    }

    /// <summary>[project, [address of functions of one source file]]</summary>
    static string named(string t) => env("RC_name_guess") == "1" ? rcname.mark(t) : t; static readonly bool text2 = env("RC_name_show") == "1";
    public static object? f(Val q) {
        string project = (string)q[0]; var A = q[1].As<Lst<Val>>()!; var o = new Lst<Tup>();
        turn(project);
        Dict<long, rcext.Truth> T; rccoff.Obj? obj = null;
        try {
            T = truths(project, A);
            if (T.Values.FirstOrDefault(t => t.text is not null) is { } t0) { var r = rccl.compile_text(t0.text!, t0.flags! + ["/w"], want_obj: true); if (on(r.obj)) obj = new(r.obj!); }
        } catch (Exception e) { return new Lst<Tup>(A.Select(a => new Tup(project + ":" + hex((long)a), 0L, Val.Of(new Obj([("err", errname(e) + " " + e.Message.Cut(0, 120))]))))); }
        foreach (var (a, t) in T.Items) {
            long z = size(project, a); var d = new Obj(); var row = new Tup(project + ":" + hex(a), z, Val.Of(d)); o.Add(row);
            if (t.first is null || t.opt is null || obj is null) { d["err"] = ("no list " + t.err).Cut(0, 160); continue; }
            if (t.rows != 0) { d["err"] = $"the source's own compile differs, rows {t.rows}"; continue; }
            if (rcprint.codebytes(obj, t.name!) is not { } own) { d["err"] = "no code"; continue; }
            var mine = rcprint.dis(own);
            if (t.first.rows.Any(q => q.op is 0x579 or 0x57d)) d["eh"] = 1L;
            rcil.Fun? mineopt = null;
            void told(string k, string text) {
                var u = rcil0.capture(text, t.flags! + ["/w"], points: ["GlobalOptimize:enter", "GlobalOptimize:leave"], only: n => n == "rt_fn").at;
                foreach (var ((_, pt), F) in u.Items) { bool one = pt.EndsWith("enter"); d[k + (one ? "f" : "o")] = Val.Of(lists(one ? t.first! : t.opt!, F)); if (!one && k == "C") mineopt = F; }
            }
            void stage(string k, Func<string> make) {
                try {
                    string text = rctu.known(make(), a); var (c, said) = rcprint.objcode(text, t.flags! + ["/w"], "rt_fn"); if (c is not null) told(k, text);      // RC_KNOWN: callees of the same file in front (rctu)
                    d[k] = Val.Of(c is null ? none("does not compile: " + (said.Lines().FirstOrDefault(x => x.Contains("error")) ?? said).Cut(-110)) : rcprint.same_code(own, c) ? new Lst<Val> { 0L, 0L, mine.Count, "" } : score(mine, rcprint.dis(c)));
                } catch (Exception e) { d[k] = Val.Of(none(errname(e) + " " + e.Message.Cut(0, 120))); }
            }
            // RC_LVFORMS=1: the printer checks itself: every form (rcil2c.FORMS) is compiled and the one whose first list is nearest to the list it was printed from is kept (forward check, no source involved)
            string formed() {
                string best = named(new rcil2c.Printer(t.first).text()); if (env("RC_LVFORMS") != "1") return best; var want = new Lst<string>(new rcprint.Canon(t.first!).lines.Select(l => NUM.Replace(l.Replace("!", ""), "$1"))); long top = long.MaxValue;
                foreach (string fm in rcil2c.FORMS) {
                    string x; try { x = named(new rcil2c.Printer(t.first!, form: fm).text()); } catch (Exception) { continue; }
                    var G = rcil0.capture(x, t.flags! + ["/w"], point: "GlobalOptimize:enter", only: n => n == "rt_fn").funcs.Get("rt_fn"); if (G is null) continue;
                    var got = new Lst<string>(new rcprint.Canon(G).lines.Select(l => NUM.Replace(l.Replace("!", ""), "$1"))); long dl = 0;
                    foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(want, got, autojunk: false).get_opcodes()) if (tag != "equal") dl += Math.Max(i2 - i1, j2 - j1);
                    if (dl < top) (top, best) = (dl, x);
                }
                return best;
            }
            stage("A", formed);
            if (Environment.GetEnvironmentVariable("RC_LVONLY") == "A") continue;
            stage("B", () => named(new rcil2c.Printer(rcun.undo(t.opt)).text()));
            try {
                string text = rcread.start(hex(a)); var r = rcbatch.run([((Val)0L, text, a, z)], project == "game" ? game.flags(hex(a)) : rcpe.EXT!.flags)[0L]; if (r.O is not null) told("C", text);
                var low = rclow.lift(hex(a)); d["L"] = Val.Of(lists(t.opt, low)); if (mineopt is not null) d["P"] = Val.Of(lists(low, mineopt));      // the lifted list against the true one; what became of it in the text
                if (r.G is null || r.O is null) d["C"] = Val.Of(none((r.err ?? "no comparison").Cut(-150)));
                else if (rcread.dist(r) == 0) d["C"] = Val.Of(new Lst<Val> { 0L, 0L, mine.Count, "" });
                else { var s = score(new(r.G.Select(g => g.key)), new(r.O.Select(g => g.key))); s[0] = rcread.dist(r); d["C"] = Val.Of(s); }
            } catch (Exception e) { d["C"] = Val.Of(none(errname(e) + " " + e.Message.Cut(0, 120))); }
        }
        return o;
    }

    public static void table(Lst<Val> R) {
        var had = R.Where(r => !r[2].As<Obj>()!.Has("err")).ToLst();
        print($"{R.Count} functions, {had.Count} with lists that belong to the bytes; others: " + string.Join("; ", R.Where(r => r[2].As<Obj>()!.Has("err")).GroupBy(r => r[2].As<Obj>()!.Str("err").Cut(0, 40)).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}")));
        print(F("%-12s %5s", "bytes", "n"), string.Join("  ", "ABC".Select(k => F("%-34s", $"{k}: exact, no text, median places"))));
        foreach (var (lo, hi) in CL.Append((24, 1 << 30))) {
            var Q = had.Where(r => lo <= (long)r[1] && (long)r[1] < hi).ToList(); if (Q.Count == 0) continue;
            print(F("%-12s %5d", hi == 1 << 30 ? $"{lo}+" : $"{lo}-{hi}", Q.Count), string.Join("  ", "ABC".Select(k => {
                var S = Q.Select(r => r[2].As<Obj>()![k.ToString()].As<Lst<Val>>()!).ToList(); var ok = S.Where(s => !s[1].IsNone).Select(s => (long)s[1]).OrderBy(x => x).ToList();
                return F("%-34s", $"{ok.Count(x => x == 0),4} = {100.0 * ok.Count(x => x == 0) / S.Count:0.0} %, {S.Count - ok.Count}, {(ok.Count > 0 ? ok[ok.Count / 2] : 0)}");
            })));
        }
    }

    /// <summary>levels show PROJECT:ADDR A|B [text]: the differing lines (function's own | of the text), with the text on request</summary>
    static void show(string which, string k, bool text) {
        var w = which.SplitBy(":"); turn(w[0]); long a = int64(w[1], 16); var t = truths(w[0], [(Val)a])[a];
        string s = new rcil2c.Printer(k == "A" ? t.first! : rcun.undo(t.opt!)).text(); s = named(s); if (text) print(text2 ? rcname.expand(s) : s);
        var r = rccl.compile_text(t.text!, t.flags! + ["/w"], want_obj: true); var own = rcprint.codebytes(new rccoff.Obj(r.obj!), t.name!)!;
        var (c, said) = rcprint.objcode(s, t.flags! + ["/w"], "rt_fn"); if (c is null) { print(said); return; }
        var x = rcprint.dis(own); var y = rcprint.dis(c);
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(x, y, autojunk: false).get_opcodes()) if (tag != "equal") print($"  @{i1}  " + "; ".Join(x.Cut(i1, i2)) + "   |   " + "; ".Join(y.Cut(j1, j2)));
    }

    /// <summary>[project, address, text]: the lists of a text the full reader found against the true ones -> [project:address, size, {Sf, So}]</summary>
    public static object? g(Val q) {
        string project = (string)q[0], text = (string)q[2]; long a = int64((string)q[1], 16); var d = new Obj(); turn(project);
        try {
            var t = truths(project, [(Val)a])[a]; if (t.first is null || t.opt is null || t.rows != 0) d["err"] = "no list";
            else foreach (var ((_, pt), F) in rcil0.capture(text, t.flags! + ["/w"], points: ["GlobalOptimize:enter", "GlobalOptimize:leave"], only: n => n == "rt_fn").at.Items) { bool one = pt.EndsWith("enter"); d[one ? "Sf" : "So"] = Val.Of(lists(one ? t.first : t.opt, F)); }
        } catch (Exception e) { d["err"] = errname(e) + " " + e.Message.Cut(0, 120); }
        return new Tup(project + ":" + hex(a), size(project, a), Val.Of(d));
    }
    /// <summary>[project, address, text or none]: which routines act on the true source (the printed first list, when it is the same list) and on the reader's text: {routine: [calls, calls]} where one side has none</summary>
    public static object? h(Val q) {
        string project = (string)q[0]; long a = int64((string)q[1], 16); var d = new Obj(); turn(project);
        try {
            var t = truths(project, [(Val)a])[a]; if (t.first is null || t.rows != 0) { d["err"] = "no list"; return new Tup(project + ":" + hex(a), 0L, Val.Of(d)); }
            string A = new rcil2c.Printer(t.first).text(), C = q[2].IsStr ? (string)q[2] : rcread.start(hex(a)); var x = rcfire.fire(A, t.flags! + ["/w"], max_hits: 400); var y = rcfire.fire(C, t.flags! + ["/w"], max_hits: 400);
            var o = new Obj(); foreach (string k in x.stat.Keys.Concat(y.stat.Keys).Distinct()) { long m = x.stat.Get(k)?.calls ?? 0, n = y.stat.Get(k)?.calls ?? 0; o[k] = Val.Of(new Lst<Val> { m, n }); } d["fire"] = Val.Of(o);
        } catch (Exception e) { d["err"] = errname(e) + " " + e.Message.Cut(0, 120); }
        return new Tup(project + ":" + hex(a), size(project, a), Val.Of(d));
    }
    /// <summary>[project, address, stages, seconds]: the sweep (rcread.sweep) from the text of the true first list (A), of the true optimized list (B) and from the bytes (C): {stage: [rows before, rows after, steps, text]}.  What the search can mend tells where the loss sits</summary>
    public static object? w(Val q) {
        string project = (string)q[0], stages = (string)q[2]; long a = int64((string)q[1], 16); var d = new Obj(); turn(project); long z = size(project, a);
        try {
            var t = truths(project, [(Val)a])[a]; if (t.first is null || t.opt is null || t.rows != 0) { d["err"] = "no list"; return new Tup(project + ":" + hex(a), z, Val.Of(d)); }
            var fl = project == "game" ? game.flags(hex(a)) : rcpe.EXT!.flags;
            foreach (char k in stages) try {
                string text = k == 'A' ? new rcil2c.Printer(t.first).text() : k == 'B' ? new rcil2c.Printer(rcun.undo(t.opt)).text() : rcread.start(hex(a)); var r = rcbatch.run([((Val)0L, text, a, z)], fl)[0L]; long r0 = rcread.dist(r); if (r0 >= 1 << 20) { d[k.ToString()] = Val.Of(new Lst<Val> { r0, r0, "", text }); continue; }
                var x = r0 == 0 ? (s: new rcread.Src(text), rows: 0L, log: new List<string>(), n: 0) : rcread.sweep(new rcread.Src(text), a, z, fl, (long)q[3]); d[k.ToString()] = Val.Of(new Lst<Val> { r0, x.rows, string.Join("; ", x.log), x.s.text() });
            } catch (Exception e) when (e is not SystemExit) { d[k + "err"] = errname(e) + " " + e.Message.Cut(0, 120); }
        } catch (Exception e) { d["err"] = errname(e) + " " + e.Message.Cut(0, 120); }
        return new Tup(project + ":" + hex(a), z, Val.Of(d));
    }
    /// <summary>[address, text, seconds, what was changed]: an exact text with one wrong decision written into it: does the search undo it? [address, what, rows before, rows after, steps]</summary>
    public static object? u(Val q) {
        long a = int64((string)q[0], 16), z = size("game", a); string text = (string)q[1]; var fl = game.flags(hex(a));
        try { var r0 = rcread.dist(rcbatch.run([((Val)0L, text, a, z)], fl)[0L]); var x = rcread.sweep(new rcread.Src(text), a, z, fl, (long)q[2]); return new Tup((string)q[0], (string)q[3], r0, x.rows, string.Join("; ", x.log), (long)q[4]); }
        catch (Exception e) when (e is not SystemExit) { return new Tup((string)q[0], (string)q[3], Val.None, Val.None, errname(e) + " " + e.Message.Cut(0, 120) + e.StackTrace.Cut(0, 400), (long)q[4]); }
    }
    /// <summary>[address, texts]: [rows, wrong operations, decisions, values by depth 0 to 3] of every text</summary>
    public static object? see(Val q) {
        long a = int64((string)q[0], 16), z = size("game", a); var fl = game.flags(hex(a)); var T = q[1].As<Lst<Val>>()!; var R = rcbatch.run(new(T.Select((t, i) => ((Val)(long)i, (string)t, a, z))), fl); var o = new Lst<Val>();
        for (long i = 0; i < T.Count; i++) o.Add(R.TryGet(i, out var r) && r is not null && rcread.dist(r) is < 1 << 20 and var d ? Val.Of(new Lst<Val>(new[] { d, rcread.skeleton(r), rcread.decisions(r) }.Concat(rcread.values(r)).Select(x => (Val)x))) : Val.None); return new Tup((string)q[0], Val.Of(o));
    }
    /// <summary>[address, texts, names]: text 0 has every wrong decision, text i the i-th put right: which step of the search gives the same code as text i? [name, rows, the step or None, its place among the steps that lower the rows]</summary>
    public static object? offer(Val q) {
        long a = int64((string)q[0], 16), z = size("game", a); var fl = game.flags(hex(a)); var T = q[1].As<Lst<Val>>()!; var N = q[2].As<Lst<Val>>()!; var had = rcread.offered(new rcread.Src((string)T[0]), a, z, fl); var o = new Lst<Val>();
        var R = rcbatch.run(new(T.Select((t, i) => ((Val)(long)i, (string)t, a, z))), fl); string code(rccmp.Res r) => r.O is null ? "" : string.Join("\n", r.O.Select(g => g.mn + " " + g.key)); long r0 = rcread.dist(R[0L]); var L = had.Where(h => h.rows < r0).Select(h => h.rows).Order().ToList();
        for (int i = 0; i < T.Count; i++) { if (!R.TryGet((long)i, out var r) || r is null || rcread.dist(r) >= 1 << 20) continue; string c = code(r); long d = rcread.dist(r); var h = had.Where(x => x.code == c).Select(x => x.name).FirstOrDefault(); o.Add(Val.Of(new Lst<Val> { (string)N[i], d, h is null ? Val.None : (Val)h, L.Count(x => x < d), L.Count })); }
        return new Tup((string)q[0], r0, Val.Of(o));
    }
    /// <summary>[address, text]: [address, rows, operations with two sides in both, turned round]</summary>
    public static object? sides(Val q) { long a = int64((string)q[0], 16), z = size("game", a); var r = rcbatch.run([((Val)0L, (string)q[1], a, z)], game.flags(hex(a)))[0L]; long d = rcread.dist(r); if (d >= 1 << 20) return new Tup((string)q[0], Val.None, 0L, 0L); var (n, k) = rcread.sides(r); return new Tup((string)q[0], d, n, k); }
    /// <summary>[address, text, blocks]: rows and turned sides of the text with 0, 1, .. blocks of 32 unused variables in front</summary>
    public static object? pads(Val q) {
        long a = int64((string)q[0], 16), z = size("game", a); var t = new rcread.Src((string)q[1]); int n = (int)(long)q[2]; var T = new List<(Val, string, long, long)> { (0L, t.text(), a, z) }; for (int k = 1; k <= n; k++) T.Add(((long)k, rcalt.padded(t, k)!.text(), a, z));
        var R = rcbatch.run(new(T), game.flags(hex(a))); var o = new Lst<Val>(); for (long k = 0; k <= n; k++) o.Add(R.TryGet(k, out var r) && r is not null && rcread.dist(r) is < 1 << 20 and var d ? Val.Of(new Lst<Val> { d, rcread.sides(r).other }) : Val.None); return new Tup((string)q[0], Val.Of(o));
    }
    /// <summary>[address, text]: rows of the text, and with every float constant as a variable: [rows, [name, rows] ..]</summary>
    public static object? lits(Val q) {
        long a = int64((string)q[0], 16), z = size("game", a); var t = new rcread.Src((string)q[1]); var V = rcalt.variables(t, a, z).Select(v => (v.name, s: v.f(t))).Where(v => v.s is not null).ToList(); { var u = t; foreach (var v in rcalt.variables(t, a, z).Where(v => !v.name.Contains(" at use "))) u = v.f(u) ?? u; V.Add(("all of them", u)); }
        var T = new List<(Val, string, long, long)> { (0L, t.text(), a, z) }; for (int i = 0; i < V.Count; i++) T.Add(((long)i + 1, V[i].s!.text(), a, z)); var R = rcbatch.run(new(T), game.flags(hex(a))); long d(long k) => R.TryGet(k, out var r) && r is not null ? rcread.dist(r) : 1 << 20;
        return new Tup((string)q[0], z, d(0), Val.Of(new Lst<Val>(V.Select((v, i) => Val.Of(new Lst<Val> { v.name, d(i + 1) })))));
    }
    public static void main(Lst<string> argv) {
        if (argv[0] == "lits") {                                                                      // levels lits FILE.jsonl|FOLDER OUT: float constants as variables
            var J = argv[1].EndsWith(".jsonl") ? new Lst<object?>(System.IO.File.ReadLines(argv[1]).Where(l => l.Trim() != "").Select(l => { var r = Json.loads(l).As<Obj>()!; return (object?)new Tup(r.Str("addr"), r.Str("text")); })) : new Lst<object?>(System.IO.Directory.GetFiles(argv[1], "0x*.cpp").Select(f => (object?)new Tup(System.IO.Path.GetFileNameWithoutExtension(f), System.IO.File.ReadAllText(f))));
            var Q = Pool.map("scripts.levels.lits", J, game.procs).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[2]}.json")); print($"{Q.Count} texts"); return;
        }
        if (argv[0] == "pads") {                                                                      // levels pads FOLDER OUT BLOCKS: rows of every open text ADDR.cpp with 0 .. BLOCKS blocks of unused variables
            var J = new Lst<object?>(System.IO.Directory.GetFiles(argv[1], "0x*.cpp").Select(f => (object?)new Tup(System.IO.Path.GetFileNameWithoutExtension(f), System.IO.File.ReadAllText(f), int64(argv[3])))); var Q = Pool.map("scripts.levels.pads", J, game.procs).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[2]}.json")); print($"{Q.Count} texts"); return;
        }
        if (argv[0] == "steps") {                                                                     // levels steps ADDR FILE.cpp: every step the sweep would try on the text, with the rows
            long a = int64(argv[1], 16), z = size("game", a); foreach (var (n, r, _) in rcread.offered(new rcread.Src(System.IO.File.ReadAllText(argv[2])), a, z, game.flags(hex(a))).OrderBy(x => x.rows)) print(r, n); return;
        }
        if (argv[0] == "sides") {                                                                     // levels sides FOLDER: texts ADDR.cpp of a folder: operations whose two sides stand the other way round
            var J = new Lst<object?>(System.IO.Directory.GetFiles(argv[1], "0x*.cpp").Select(f => (object?)new Tup(System.IO.Path.GetFileNameWithoutExtension(f), System.IO.File.ReadAllText(f)))); var Q = Pool.map("scripts.levels.sides", J, game.procs).Where(q => !q[1].IsNone && (long)q[1] > 0).ToList();
            print($"{Q.Count} open texts, {Q.Count(q => (long)q[3] > 0)} with sides turned round, {Q.Sum(q => (long)q[2])} operations, {Q.Sum(q => (long)q[3])} turned"); foreach (var q in Q.OrderBy(q => (long)q[1]).Take(60)) print((string)q[0], (long)q[1], (long)q[2], (long)q[3]); return;
        }
        if (argv[0] == "offer") {                                                                     // levels offer FILE.jsonl OUT: which right steps the search offers
            var J = new Lst<object?>(System.IO.File.ReadLines(rcpath.in_project($"runs/low/{argv[1]}.jsonl")).Where(l => l.Trim() != "").Select(l => { var r = Json.loads(l).As<Obj>()!; return (object?)new Tup(r.Str("addr"), r["texts"], r["what"]); }));
            var Q = Pool.map("scripts.levels.offer", J, game.procs).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[2]}.json")); print($"{Q.Count} functions"); return;
        }
        if (argv[0] == "see") {                                                                       // levels see FILE.jsonl OUT: {addr, texts} per line: rows, wrong operations, decisions and values of every text
            var J = new Lst<object?>(System.IO.File.ReadLines(rcpath.in_project($"runs/low/{argv[1]}.jsonl")).Where(l => l.Trim() != "").Select(l => { var r = Json.loads(l).As<Obj>()!; return (object?)new Tup(r.Str("addr"), r["texts"]); }));
            var Q = Pool.map("scripts.levels.see", J, game.procs).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[2]}.json")); print($"{Q.Count} functions"); return;
        }
        if (argv[0] == "mend") {                                                                      // levels mend FILE.jsonl OUT SECONDS: {addr, text, what, base} per line
            var J = new Lst<object?>(System.IO.File.ReadLines(rcpath.in_project($"runs/low/{argv[1]}.jsonl")).Where(l => l.Trim() != "").Select(l => { var r = Json.loads(l).As<Obj>()!; return (object?)new Tup(r.Str("addr"), r.Str("text"), int64(argv[3]), r.Str("what"), (long)r["base"]); }));
            var Q = Pool.map("scripts.levels.u", J, game.procs).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[2]}.json")); print($"{Q.Count} texts"); return;
        }
        if (argv[0] == "sweep") {                                                                     // levels sweep PROJECT @FILE OUT STAGES SECONDS: the search from the true lists and from the bytes
            turn(argv[1]); var J = new Lst<object?>(System.IO.File.ReadLines(argv[2][1..]).Where(l => l.Trim() != "").Select(l => (object?)new Tup(argv[1], l.Trim().SplitBy(" ")[0].Replace(argv[1] + ":", ""), argv[4], int64(argv[5]))));
            var Q = Pool.map("scripts.levels.w", J, game.procs).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[3]}.json")); print($"{Q.Count} functions"); return;
        }
        if (argv[0] == "fire") {                                                                      // levels fire PROJECT @FILE|N OUT: the routines that act on the true source and on the first text
            var J = new Lst<object?>(System.IO.File.ReadLines(argv[2]).Where(l => l.Trim() != "").Select(l => (object?)new Tup(argv[1], l.Trim(), Val.None))); turn(argv[1]);
            var Q = Pool.map("scripts.levels.h", J, game.procs).ToLst(); Json.dump(Q, rcpath.in_project($"runs/low/{argv[3]}.json")); print($"{Q.Count} functions"); return;
        }
        if (argv[0] == "texts") {                                                                     // levels texts PROJECT FILE.jsonl OUT: the lists of the full reader's texts
            var J = new Lst<object?>(); var rows = new Dictionary<string, Val>(); foreach (string l in System.IO.File.ReadLines(rcpath.in_project($"runs/low/{argv[2]}.jsonl"))) { var r = Json.loads(l).As<Obj>()!; if (!r.Get("text").IsStr) continue; J.Add(new Tup(argv[1], r.Str("addr"), r.Str("text"))); rows[argv[1] + ":" + r.Str("addr")] = r["rows"]; }
            turn(argv[1]); var Q = Pool.map("scripts.levels.g", J, game.procs).ToLst(); foreach (var x in Q) if (rows.TryGetValue((string)x[0], out var n)) x[2].As<Obj>()!["rows"] = n;
            Json.dump(Q, rcpath.in_project($"runs/low/{argv[3]}.json")); print($"{Q.Count} texts"); return;
        }
        if (argv[0] == "show") { show(argv[1], argv[2], argv.Contains("text")); return; }
        if (argv[0] == "list") {                                                                      // levels list PROJECT:ADDR: the true first list, a line for each instruction, and the list of the text printed from it
            var w = argv[1].SplitBy(":"); turn(w[0]); long a = int64(w[1], 16); var t = truths(w[0], [(Val)a])[a]; string s = named(new rcil2c.Printer(t.first!).text()); print("TRUE"); foreach (string l in new rcprint.Canon(t.first!).lines) print(l);
            foreach (var ((_, pt), F) in rcil0.capture(s, t.flags! + ["/w"], points: ["GlobalOptimize:enter"], only: n => n == "rt_fn").at.Items) { print("OURS " + pt); foreach (string l in new rcprint.Canon(F).lines) print(l); } return;
        }
        if (argv[0] == "rows") {                                                                      // levels rows PROJECT:ADDR [text]: the true first list (or that of our text) as it is: number, operation, results, operands, in the order of the list
            if (argv[1].EndsWith(".cpp")) { foreach (var (k, G) in rcil0.capture(read(argv[1]), ["/c", "/O2", "/GS-", "/w"], points: ["GlobalOptimize:enter"]).at.Items) { print("== " + k); raw(G); } return; }
            var w = argv[1].SplitBy(":"); turn(w[0]); long a = int64(w[1], 16); var t = truths(w[0], [(Val)a])[a]; var F = t.first!;
            if (argv.Contains("text")) F = rcil0.capture(named(new rcil2c.Printer(t.first!).text()), t.flags! + ["/w"], points: ["GlobalOptimize:enter"], only: n => n == "rt_fn").at.Items.First().v;
            raw(F); return;
            void raw(rcil.Fun F) {
            var made = new Dict<long, long>(); foreach (var r in F.rows) foreach (var o in r.dst ?? []) if (o.k == 1 && on(o.sym)) made[o.sym!.Value] = r.i!.Value;
            string leaf(rcil.Leaf o) => o.k switch { 1 => on(o.sym) && made.TryGet(o.sym!.Value, out long d) ? "t" + d : "t?", 2 => "v" + o.sym, 3 => "&v" + o.sym, 5 or 6 => $"{(o.k == 6 ? "mem" : "sum")}{o.size}({(on(o.msym) ? "&v" + o.msym + "," : "")}{(on(o.@base) ? "p" + o.@base : "")},{(on(o.index) ? "p" + o.index + "<<" + o.scale : "")},{o.disp})", 7 => "#" + o.val, 4 => "L" + o.label, _ => "k" + o.k };
            foreach (var r in F.rows) print($"{r.i,5} {r.op:x} {r.ty >> 12 & 0x1f}/{r.ty & 0xfff}  {string.Join(" ", (r.dst ?? []).Select(leaf))} <- {string.Join(", ", (r.src ?? []).Select(leaf))}"); }
        }
        if (argv[0] == "one") {                                                                       // levels one PROJECT:ADDR KEYS: the lists' differences of one function
            var w = argv[1].SplitBy(":"); foreach (var r in (Lst<Tup>)f(Val.Of(new Tup(w[0], Val.Of(new Lst<Val> { int64(w[1], 16) }))))!) foreach (var (k, v) in r[2].As<Obj>()!.Items) {
                if (v.As<Lst<Val>>() is not { } L) { print(k, v); continue; }
                print(k, L[0], L.Count > 1 ? L[1] : ""); if (argv.Count > 2 && argv[2].Contains(k) && L.Count == 3) foreach (var h in L[2].As<Lst<Val>>()!) { print("  --"); foreach (var x in h[0].As<Lst<Val>>()!) print("   T " + x); foreach (var x in h[1].As<Lst<Val>>()!) print("   M " + x); }
            }
            return;
        }
        if (argv[0] == "table") { table(new(argv.Cut(1).SelectMany(n => Json.loads(read(rcpath.in_project($"runs/low/{n}.json"))).As<Lst<Val>>()!))); return; }
        var A = argv.Where(x => !x.Contains('=')).ToLst(); var kinds = (argv.FirstOrDefault(x => x.StartsWith("kinds="))?[6..] ?? "own,lib").SplitBy(","); var (lo, hi) = (int64(A[4]), int64(A[5])); var C = new Lst<object?>();
        foreach (var p in A[0].SplitBy(",")) {
            if (A[1].StartsWith("@")) { foreach (string l in System.IO.File.ReadLines(A[1][1..])) if (l.Trim() != "") C.Add(new Tup(p, Val.Of(new Lst<Val> { int64(l.Trim().SplitBy(" ")[0].Replace(p + ":", ""), 16) }))); continue; }
            if (p == "game") {                                                                        // game: the known functions of t42c to t42f
                var K = "cdef".SelectMany(c => rcprint.sample("t42" + c)).Distinct().Where(a => rctruth.size_of(a) is long n && lo <= n && n <= hi).ToLst(); new Rand(int64(A[2])).shuffle(K); foreach (string a in K.Cut(0, int64(A[1]))) C.Add(new Tup(p, Val.Of(new Lst<Val> { int64(a, 16) }))); continue;
            }
            rcext.use(p, false); var L = rcext.functions(p, kinds).Where(x => lo <= x.Item2 && x.Item2 <= hi).Select(x => x.Item1).ToLst(); new Rand(int64(A[2])).shuffle(L);
            foreach (var g in L.Cut(0, int64(A[1])).GroupBy(a => rcext.info(a)!.obj)) C.Add(new Tup(p, Val.Of(new Lst<Val>(g.Select(a => (Val)a)))));
        }
        rcext.use(null); heavy.turn(); double t0 = time();
        var R = flat(Pool.map("scripts.levels.f", C, game.procs).Select(c => c.As<Lst<Val>>()!)); Json.dump(R, rcpath.in_project($"runs/low/{A[3]}.json"));
        print($"{A[0]} {A[4]}..{A[5]} seed {A[2]}: {time() - t0:0} s"); table(R);
    }
}
