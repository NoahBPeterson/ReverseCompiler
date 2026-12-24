namespace scripts;

/// <summary>cmpb OLDTAG NEWTAG SAMPLE..: two benchmark runs of the whole reader, function by function</summary>
public static class cmpb {
    static bool ex(Obj? r) => r is not null && r["status"].In("ok", "thunk") && r.Get("best_rows") == 0;
    static Lst<Obj> rows(string s, string tag) => new(lines(rcpath.in_project($"runs/rcbench_{s}_{tag}.jsonl")).Where(l => l.Strip() != "").Select(l => Json.loads(l).As<Obj>()!));
    public static void main(Lst<string> argv) {
        string o = argv[0], n = argv[1]; long t0 = 0, t1 = 0, t2 = 0;
        foreach (var s in argv.Cut(2)) {
            var A = rows(s, o).ToDict(r => r.Str("addr"), r => r); var B = new Lst<Obj>(rows(s, n).Where(r => A.Has(r.Str("addr"))));
            Obj a(Obj r) => A[r.Str("addr")];
            long x = B.Count(r => ex(a(r))), y = B.Count(ex); t0 += B.Count; t1 += x; t2 += y;
            print("==", s, B.Count, "exact", x, "->", y, " at the first text", B.Count(r => r.Get("first_rows") == 0), F(" sec %.0f", B.Sum(r => on(r.Get("sec")) ? (double)r["sec"] : 0.0)));
            print("   lost  ", " ".Join(B.Where(r => ex(a(r)) && !ex(r)).Select(r => $"{r["addr"]}:{str(r.Get("best_rows"))}")));
            print("   gained", " ".Join(B.Where(r => ex(r) && !ex(a(r))).Select(r => $"{r["addr"]}({str(a(r).Get("best_rows"))})")));
            print("   left  ", " ".Join(sorted(B, r => r.Get("best_rows").IsNone ? 9999 : (long)r.Get("best_rows")).Where(r => !ex(r)).Select(r =>
                $"{r["addr"]}:{str(r.Get("best_rows"))}/{str(a(r).Get("best_rows"))}{(r["status"] == "ok" ? "" : $"[{r["status"]} {str(r.Get("why")).Cut(0, 40)}]")}")));
        }
        print("all", new Lst<long> { t0, t1, t2 });
    }
}
