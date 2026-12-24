namespace scripts;

/// <summary>clus FILE MAXROWS [TOP]: groups of the differences of near first texts, by single difference (each function counts once per form)</summary>
public static class clus {
    /// <summary>a row of a first-text run (first, firstx): address, size, differing rows (null: no text), error, differences (kind, rows of the game, our rows)</summary>
    public readonly record struct Text(string a, long size, long? n, string? err, Lst<(string tag, Lst<string> g, Lst<string> o)> d);
    static Lst<string> strs(Val v) => new(v.As<Lst<Val>>()!.Select(x => (string)x));
    /// <summary>the rows of runs/low/NAME.json</summary>
    public static Lst<Text> load(string name) => new(Json.load(rcpath.in_project($"runs/low/{name}.json")).As<Lst<Val>>()!.Select(r =>
        new Text((string)r[0], (long)r[1], r[2].IsNone ? null : (long)r[2], r[3].As<string>(), new(r[4].As<Lst<Val>>()!.Select(x => ((string)x[0], strs(x[1]), strs(x[2])))))));

    public static void main(Lst<string> argv) {
        var R = load(argv[0]); long M = int64(argv[1]), top = argv.Count > 2 ? int64(argv[2]) : 40;
        var G = new Dict<(string, string, string), Lst<(long n, string a, long s)>>(() => []); var W = new Dict<string, (Lst<(string, string, string)> k, Lst<(long n, string a, long s)> v)>();
        foreach (var (a, size, n, err, d) in R) {
            if (!on(n) || n > M) continue;
            var ks = new Set<(string, string, string)>();
            foreach (var (tag, g, o) in d) ks.Add((tag, "; ".Join(g.Select(rownorm.norm)), "; ".Join(o.Select(rownorm.norm))));
            foreach (var k in ks) G[k].Add((n!.Value, a, size));
            var w = sorted(ks);
            W.SetDefault(repr(w), (w, [])).v.Add((n!.Value, a, size));
        }
        print("functions", W.Values.Sum(q => q.v.Count), "forms", G.Count, "whole signatures", W.Count);
        string names(Lst<(long n, string a, long s)> v) => " ".Join(sorted(v).Cut(0, 3).Select(q => q.a));
        foreach (var (k, v) in sorted(G.Items, x => -x.v.Count).Cut(0, top)) print(v.Count, "|", k.Item1.Cut(0, 3), "|", k.Item2.Cut(0, 90), "|", k.Item3.Cut(0, 90), "|", names(v));
        print("---- whole");
        foreach (var (k, v) in sorted(W.Values, x => -x.v.Count).Cut(0, top))
            print(v.Count, "|", " ## ".Join(k.Select(x => $"{x.Item1.Cut(0, 3)}: {x.Item2.Cut(0, 60)} -> {x.Item3.Cut(0, 60)}")).Cut(0, 230), "|", names(v));
    }
}
