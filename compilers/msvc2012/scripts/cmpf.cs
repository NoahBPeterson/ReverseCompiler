namespace scripts;

/// <summary>cmpf OLD NEW: two result files of `first` compared: exact, gained, lost, rows, by size class</summary>
public static class cmpf {
    static Dict<string, Val> rows(string n) => Json.load(rcpath.in_project($"runs/low/{n}.json")).As<Lst<Val>>()!.ToDict(x => (string)x[0], x => x);
    static bool ex(Val x) => x[2] == 0;
    static long f(Val x) => x[2].IsNone ? 1 << 20 : (long)x[2];
    public static void main(Lst<string> argv) {
        var A = rows(argv[0]); var B = rows(argv[1]);
        var K = new Lst<string>(A.Keys.Where(k => B.Has(k)));
        print(K.Count, "exact before", K.Count(k => ex(A[k])), "now", K.Count(k => ex(B[k])), F("= %.1f %%", 100.0 * K.Count(k => ex(B[k])) / max(1, K.Count)));
        var lost = sorted(K.Where(k => ex(A[k]) && !ex(B[k])).Select(k => (f(B[k]), k, (long)B[k][1], (on(B[k][3]) ? (string)B[k][3] : "").Cut(0, 50))));
        print("gained", K.Count(k => ex(B[k]) && !ex(A[k])), "lost", lost.Count, lost.Cut(0, 50));
        var W = sorted(K.Where(k => f(B[k]) > f(A[k]) && !ex(A[k])).Select(k => (f(A[k]), f(B[k]), k)), t => t.Item1 - t.Item2);
        print("fewer rows", K.Count(k => f(B[k]) < f(A[k])), "more", K.Count(k => f(B[k]) > f(A[k])), W.Cut(0, 16));
        foreach (var (lo, hi) in game.SIZES) {
            var Q = K.Where(k => lo <= (long)A[k][1] && (long)A[k][1] < hi).ToLst();
            if (Q.Count > 0) print(F("%d-%d: %d functions, %.1f -> %.1f %%", lo, hi, Q.Count, 100.0 * Q.Count(k => ex(A[k])) / Q.Count, 100.0 * Q.Count(k => ex(B[k])) / Q.Count));
        }
    }
}
