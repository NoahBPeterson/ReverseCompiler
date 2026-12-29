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
    internal static Dict<long, rcext.Truth> truths(string project, Lst<Val> A) {
        if (project != "game") return rcext.truths(project, A); var o = new Dict<long, rcext.Truth>();
        foreach (long a in A) {
            var t = o[a] = new rcext.Truth(); if (Val.Of(rctruth.verified(hex(a))).As<Obj>() is not { } v || !on(v)) { t.err = "no source"; continue; }
            (t.text, t.name, t.flags, t.rows) = (v.Str("text"), v.Str("name"), new(((Val)v["flags"]).As<Lst<Val>>()!.Select(x => (string)x).Where(x => x != "/w")), 0);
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
                    string text = make(); var (c, said) = rcprint.objcode(text, t.flags! + ["/w"], "rt_fn"); if (c is not null) told(k, text);
                    d[k] = Val.Of(c is null ? none("does not compile: " + (said.Lines().FirstOrDefault(x => x.Contains("error")) ?? said).Cut(-110)) : rcprint.same_code(own, c) ? new Lst<Val> { 0L, 0L, mine.Count, "" } : score(mine, rcprint.dis(c)));
                } catch (Exception e) { d[k] = Val.Of(none(errname(e) + " " + e.Message.Cut(0, 120))); }
            }
            stage("A", () => named(new rcil2c.Printer(t.first).text()));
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
    public static void main(Lst<string> argv) {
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
