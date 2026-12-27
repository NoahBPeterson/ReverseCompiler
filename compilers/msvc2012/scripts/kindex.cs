namespace scripts;

/// <summary>kindex KIND [N]: solved functions whose last chain uses KIND, shortest chains first</summary>
public static class kindex {
    public static void main(Lst<string> argv) {
        var seen = new Dict<string, Obj>();
        foreach (var p in "abcde".Select(c => $"rcbench_g41{c}_nr2.jsonl").Concat(new[] { "r13p", "long1", "fit1", "mem1", "starts1", "vol1" }.Select(p => $"low/{p}.jsonl")))
            try {
                foreach (var l in lines(rcpath.in_project("runs/") + p)) {
                    var r = Json.loads(l).As<Obj>()!;
                    if (r.Get("rows", r.Get("best_rows")) == 0 && on(r.Get("log"))) seen[r.Str("addr")] = r;
                }
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        string K = argv[0]; long n = argv.Count > 1 ? int64(argv[1]) : 12;
        Lst<string> last(Obj r) => new(r["log"][-1][2].As<Lst<Val>>()!.Select(x => (string)x));
        var Q = seen.Items.Where(q => last(q.v).Any(x => x.StartsWith(K, StringComparison.Ordinal))).Select(q => (len(last(q.v)), on(q.v.Get("low")) ? q.v.Long("low") : 0, q.k, q.v["size"], last(q.v), q.v.Get("how"))).ToLst();
        foreach (var q in sorted(Q, q => (q.Item1, q.Item2, q.k)).Cut(null, n)) print(q.k, q.Item4, "low", q.Item2, q.Item6, " ; ".Join(q.Item5.Select(x => x.Cut(null, 70))));
    }
}
