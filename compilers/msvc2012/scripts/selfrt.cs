namespace scripts;

/// <summary>selfrt N SEED NAME [MIN MAX] | selfrt truth NAME SAMPLE.. | selfrt text NAME RESULTS.jsonl: round trip of the lifted list, no known source needed: bytes -> the optimizer's list as the lifter sees it -> text -> real compiler -> the optimizer's list it made of that text (GlobalOptimize:leave).
/// With `text` the texts are the final ones of a result file (oneall), the first list is that of the reading each started from.
/// With `truth` the second list is that of the true source, for the known functions of the samples.  A line only one of the two has is a place where the compiler changed what the text says, or where the text says something else than the list: an inverse that is missing.  Stored with the rows against the bytes in runs/low/NAME.jsonl</summary>
public static class selfrt {
    static readonly Rx ARG = re.compile(@"a\d+$");
    /// <summary>the reader's final texts (results of oneall or bench): the list of the reading each text started from against the list the compiler makes of the text</summary>
    public static object? h(Val H) {
        var o = new Lst<object?>();
        foreach (var q in H.As<Lst<Val>>()!) {
            var r = q.As<Obj>()!; string a = r.Str("addr"); long size = r.Long("size"), rows = r.Long("rows");
            try {
                var how = r.Get("how").As<Obj>() ?? new Obj();
                var up = new Obj(how.Items.Where(x => !rclow.PRINT.Contains(x.k) && !(x.k is "known" or "idx" or "whole" or "loopix" or "lock" or "root") && !ARG.Is(x.k)));
                var A = new rcprint.Canon(new rclow.Lift(a, up).F()).lines;
                var fl = new Lst<string>(r.Get("flags").As<Lst<Val>>()!.Select(x => (string)x));
                var F = rcil0.capture(r.Str("text"), fl, point: "GlobalOptimize:leave", only: n => n == "rt_fn").funcs;
                if (F.Count == 0) { o.Add(new Obj { { "addr", a }, { "size", size }, { "err", "no list" } }); continue; }
                o.Add(new Obj { { "addr", a }, { "size", size }, { "rows", rows }, { "lifted", Val.Of(A) }, { "made", Val.Of(new rcprint.Canon(F.Values.First()).lines) } });
            }
            catch (Exception e) { o.Add(new Obj { { "addr", a }, { "size", size }, { "err", $"{errname(e)}: {e.Message.Cut(0, 80)}" } }); }
        }
        return o;
    }
    public static object? f(Val H) => both(H, false);
    public static object? g(Val H) => both(H, true);
    static object? both(Val H, bool truth) {
        var o = new Lst<object?>(); var T = new Dict<string, (Lst<string> fl, Lst<(string a, string t, long va, long size, Lst<string> A)> B)>();
        foreach (var h in H.As<Lst<Val>>()!) {
            long va = (long)h[0], size = (long)h[1]; string a = hex(va);
            try {
                if (rceh.owner(a) != a) continue;
                var L0 = new rclow.Lift(a, new Obj());                                // the reader's first text (rcread.start): every open point at its first value
                var X = rclow.axes(L0);
                var q = dict(X.Items.Select(x => (x.k, x.v[0])));
                var up = new Obj(q.Items.Where(x => x.v is not (null or "") && !rclow.PRINT.Contains(x.k) && !(x.k is "known" or "idx" or "whole") && !re.compile(@"a\d+$").Is(x.k)).Select(x => (x.k, (Val)x.v)));
                var A = new rcprint.Canon((up.Count > 0 ? new rclow.Lift(a, up, dec: L0.dec) : L0).F()).lines;
                string t = rcread.made(a, q, X, L0);
                var fl = game.flags(a);
                T.SetDefault(string.Join("\n", fl), (fl, [])).B.Add((a, t, va, size, A));
            }
            catch (Exception e) { o.Add(new Obj { { "addr", a }, { "size", size }, { "err", $"{errname(e)}: {e.Message.Cut(0, 80)}" } }); }
        }
        foreach (var (fl, B) in T.Values) {
            var X = rcbatch.run(new(B.Select(b => ((Val)b.a, b.t, b.va, b.size))), fl);
            foreach (var (a, t, va, size, A) in B) {
                if (!X.TryGet(a, out var r) || r is null) { o.Add(new Obj { { "addr", a }, { "size", size }, { "err", "no result" } }); continue; }
                try {
                    var K = truth ? rcprint.truth_cap(a) ?? throw new KeyError(a) : null;
                    var F = (K is null ? rcil0.capture(t, fl, point: "GlobalOptimize:leave", only: n => n == "rt_fn") : rcil0.capture(K.text, K.flags, point: "GlobalOptimize:leave", only: n => n == K.name)).funcs;
                    if (F.Count == 0) { o.Add(new Obj { { "addr", a }, { "size", size }, { "err", "no list" } }); continue; }
                    var C = new rcprint.Canon(F.Values.First()).lines;
                    o.Add(new Obj { { "addr", a }, { "size", size }, { "rows", rcread.dist(r) }, { "lifted", Val.Of(A) }, { "made", Val.Of(C) } });
                }
                catch (Exception e) { o.Add(new Obj { { "addr", a }, { "size", size }, { "err", $"{errname(e)}: {e.Message.Cut(0, 80)}" } }); }
            }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        bool truth = argv[0] == "truth";
        if (argv[0] == "text") {
            heavy.turn();
            var Q = new Lst<Val>(lines(argv[2]).Select(l => Json.loads(l)).Where(r => r.As<Obj>()!.Get("text").IsStr && r.As<Obj>()!.Get("rows").IsInt));
            using var w = writer(rcpath.in_project($"runs/low/{argv[1]}.jsonl"), more: false, crlf: false); long k = 0, e = 0; double t1 = time();
            var parts = new Lst<object?>(); for (int i = 0; i < Q.Count; i += 6) parts.Add(Val.Of(Q.Cut(i, i + 6)));
            foreach (var z in Pool.map("scripts.selfrt.h", parts, game.procs))
                foreach (var r in z.As<Lst<Val>>()!) { k++; if (r.As<Obj>()!.Has("err")) e++; w.WriteLine(Json.dumps(r)); }
            print(k, "texts,", e, "without a list", F("%.0f s", time() - t1));
            return;
        }
        if (!truth) heavy.turn();
        double t0 = time();
        var A = truth ? new(argv.Cut(2).SelectMany(n => rcprint.sample(n)).Select(a => (int64(a, 16), rctruth.size_of(a) ?? 0)))
            : game.pick(int64(argv[0]), int64(argv[1]), argv.Count > 4 ? int64(argv[3]) : 24, argv.Count > 4 ? int64(argv[4]) : 900);
        using var file = writer(rcpath.in_project($"runs/low/{(truth ? argv[1] : argv[2])}.jsonl"), more: false, crlf: false);
        long n = 0, bad = 0;
        foreach (var z in Pool.map(truth ? "scripts.selfrt.g" : "scripts.selfrt.f", game.chunks(A, 10), game.procs))
            foreach (var r in z.As<Lst<Val>>()!) { n++; if (r.As<Obj>()!.Has("err")) bad++; file.WriteLine(Json.dumps(r)); }
        print(n, "functions,", bad, "without a list", F("%.0f s", time() - t0));
    }
}
