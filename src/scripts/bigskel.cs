namespace scripts;

/// <summary>bigskel OUT [MIN MAX [N]]: for the misses of a first-text run (first writes OUT_skel.json): instructions left when registers, frame offsets and order are
/// ignored over the whole function, and which of them are too many / missing, counted once per function.</summary>
public static class bigskel {
    /// <summary>statistics.median of whole numbers: the middle one as it is, the mean of the two middle ones as a float</summary>
    static Val median(IEnumerable<long> s) {
        var a = sorted(s); long n = a.Count;
        if (n == 0) throw new ValueError("no median for empty data");
        return n % 2 == 1 ? (Val)a[n / 2] : (a[n / 2 - 1] + a[n / 2]) / 2.0;
    }
    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        var R = clus.load(argv[0]);
        var K = Json.obj(W + argv[0] + "_skel.json");
        var (lo, hi) = argv.Count > 2 ? (int64(argv[1]), int64(argv[2])) : (0, 1 << 30);
        var T = new Lst<(long left, long rows, long size, string a)>(); Counter<string>[] C = [new(), new()]; var ex = new Dict<(long, string), Lst<string>>(() => []);
        foreach (var (a, size, rows, err, d) in R) {
            if (!on(rows) || !(lo <= size && size <= hi) || !K.Has(a)) continue;
            var k = K[a];
            T.Add((max((long)k[2], (long)k[3]), rows!.Value, size, a));
            foreach (var j in range(2))
                foreach (var x in k[j].As<Obj>()!) { C[j][x]++; ex[(j, x)].Add(a); }
        }
        long n = T.Count;
        print(n, "misses; rows median", median(T.Select(t => t.rows)), "| without registers, frame, order median", median(T.Select(t => t.left)),
            "| share of the instructions", round(Py.median(T.Select(t => t.left / (t.size / 4.2))), 3));
        var b = new Counter<string>(T.Select(t => t.left == 0 ? "0" : t.left < 4 ? "1-3" : t.left < 11 ? "4-10" : t.left < 26 ? "11-25" : t.left < 61 ? "26-60" : "more"));
        print(b); print("nearest", sorted(T).Cut(0, 14));
        foreach (var (j, nm) in new[] { (0L, "only in the game"), (1L, "only in ours") }) {
            print("==", nm);
            foreach (var (k, c) in C[j].MostCommon(argv.Count > 3 ? int64(argv[3]) : 34)) print(F("  %3d %-46s %s", c, k.Cut(0, 46), " ".Join(ex[(j, k)].Cut(0, 3))));
        }
    }
}
