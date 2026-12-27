namespace scripts;

/// <summary>nearlist N TAG[,TAG]: the functions of stored runs whose best text differs in at most N rows</summary>
public static class nearlist {
    public static void main(Lst<string> argv) {
        string P = rcpath.in_project("runs/");
        var best = new Dict<string, long>();
        foreach (var t in argv[1].SplitBy(",")) {
            string p = P + "low/" + t + ".jsonl";
            if (!File.Exists(p)) p = P + t + ".jsonl";
            foreach (var l in lines(p)) {
                var r = Json.loads(l).As<Obj>()!; Val n = r.Has("rows") ? r["rows"] : r.Get("best_rows"); string a = r.Str("addr");
                if (n.IsNone || !on(r.Get("text"))) continue;
                best[a] = min(best.Get(a, 9999), (long)n);
            }
        }
        long N = int64(argv[0]); var A = sorted(best.Items.Where(q => 0 < q.v && q.v <= N).Select(q => (q.v, q.k)));
        print(" ".Join(A.Select(q => q.k))); warn(str(A.Count));
    }
}
