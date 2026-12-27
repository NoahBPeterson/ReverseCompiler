namespace scripts;

/// <summary>best TAGS ADDR [full]: the best stored text of a function with its differing rows</summary>
public static class best {
    public static void main(Lst<string> argv) {
        string a = argv[1]; Obj? B = null;
        foreach (var t in argv[0].SplitBy(","))
            foreach (var l in lines(rcpath.in_project(t.StartsWith("rcbench", StringComparison.Ordinal) ? $"runs/{t}.jsonl" : $"runs/low/{t}.jsonl")))
                if (l.Cut(0, 60).Contains(a)) {
                    var q = Json.loads(l).As<Obj>()!; q["rows"] = q.Get("rows", q.Get("best_rows")); q["flags"] = on(q.Get("flags")) ? q["flags"] : q.Get("best_flags");
                    if (q["addr"] == a && on(q.Get("text")) && (B is null || q["rows"] < B["rows"])) B = q;
                }
        string s = B!.Str("text"); long va = int64(a, 16), n = rctruth.size_of(a)!.Value;
        var r = rcbatch.run([(0, s, va, n)], new(B.List("flags").Select(f => (string)f)))[0];
        print("rows", r.ok == true ? r.rows : null, B["flags"]);
        foreach (var d in r.diff) print(F("  G %s\n  O %s", new Lst<string>(d.G.Select(x => F("%x %s %s", x.addr, x.mn, x.ops))).Cut(0, 8), new Lst<string>(d.O.Select(x => $"{x.mn} {x.ops}")).Cut(0, 8)));
        long i = s.Index("rt_fn("); i = s.RIndex("\n", 0, i); print(argv.Contains("full") ? s.Cut(i) : s.Cut(i, i + 3500));
    }
}
