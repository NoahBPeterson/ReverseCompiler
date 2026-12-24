namespace scripts;

/// <summary>altcount FILE.jsonl MIN MAX [N] : how many single changes the best text of a missed function offers, how many of them lie at the
/// rows that differ, and how long the compiler needs for one text</summary>
public static class altcount {
    public static void main(Lst<string> argv) {
        long lo = int64(argv[1]), hi = int64(argv[2]), top = argv.Count > 3 ? int64(argv[3]) : 30;
        var R = lines(argv[0]).Select(l => Json.loads(l).As<Obj>()!).Where(r => on(r.Get("rows")) && lo <= r.Long("size") && r.Long("size") < hi && on(r.Get("text"))).ToLst().Cut(0, top);
        Lst<long> A = [], N = []; Lst<double> T = [];
        var kinds = new Counter<string>();
        foreach (var r in R) {
            long va = int64(r.Str("addr"), 16), size = r.Long("size");
            var fl = left.flags(r);
            var s = new rcread.Src(r.Str("text"));
            var H = rcread.hot(s, va, size, fl);
            long near = 0, n = 0;
            var X = new Lst<(Val, string, long, long)>();
            foreach (var (kind, name, f) in rcread.alternatives(s)) {
                var o = f(s);
                if (o is null) continue;
                n++;
                kinds[kind]++;
                long d = rcread.reach(s, o, H);
                near += d <= 1 ? 1 : 0;
                if (X.Count < 40) X.Add((o.text(), o.text(), va, size));
            }
            double t = time();
            rcbatch.run(X, fl);
            t = (time() - t) / max(X.Count, 1) * 1000;
            A.Add(n);
            N.Add(near);
            T.Add(t);
            print(r["addr"], size, "rows", r["rows"], "changes", n, "near", near, F("ms per text %.0f", t));
        }
        A.Sort(); N.Sort(); T.Sort();
        print("median changes", A[A.Count / 2], "near", N[N.Count / 2], "ms", F("%.0f", T[T.Count / 2]), "| more than 200:", A.Count(a => a > 200), "of", A.Count,
            "| near more than 200:", N.Count(a => a > 200));
        print(kinds.MostCommon(24));
    }
}
