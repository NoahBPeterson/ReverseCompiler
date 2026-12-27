namespace scripts;

/// <summary>ehrun funs|pieces|both N SEED OUT [OLD]: first text of N random functions with exception tables (24-900 B, catch pieces left out)
/// or of N random pieces, compiled and compared -> runs/low/OUT_funs.json, OUT_pieces.json (format of first); OLD: exact before / after, lost ones</summary>
public static class ehrun {
    /// <summary>the rows of first.f without the shapes</summary>
    public static object? f(Val H) => ((Lst<object?>)first.f(H)!)[0];

    static Lst<(long va, long size)> sample(string kind, long n, long seed) {
        var P = Json.obj(rcpath.in_project("data/eh_owners.json"));
        var A = dict(Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions").Select(f => (int64((string)f.As<Obj>()!["address"], 16), f.As<Obj>()!.Long("size"))));
        Lst<(long va, long size)> L;
        if (kind == "pieces") L = P.Select(a => int64(a, 16)).Where(A.Has).Select(a => (a, A[a])).ToLst();
        else L = sorted(set(P.Values.SelectMany(q => q.As<Lst<Val>>()!).Select(x => int64((string)x[0], 16)))).Where(v => 24 <= A[v] && A[v] <= 900).Select(v => (v, A[v])).ToLst();
        L.Sort(); new Rand(seed).shuffle(L);
        return L.Cut(0, n);
    }

    static void report(Lst<Val> R, Lst<Val>? O = null) {
        long n = R.Count; var D = new Counter<string>(R.Select(r => game.rowclass(r[2].IsNone ? null : (long)r[2])));
        print(n, sorted(D.Items, q => q.k).ToDict(q => q.k, q => F("%d (%.1f %%)", q.v, 100.0 * q.v / max(1, n))));
        if (on(O)) {
            var W = O!.ToDict(r => (string)r[0], r => r); var Q = R.Where(r => W.Has((string)r[0])).Select(r => (a: W[(string)r[0]], b: r)).ToLst();
            static long z(Val r) => r[2].IsNone ? 1 << 20 : (long)r[2];
            print("both runs", Q.Count, "exact before", Q.Count(q => z(q.a) == 0), "after", Q.Count(q => z(q.b) == 0),
                "fewer", Q.Count(q => z(q.b) < z(q.a)), "more", Q.Count(q => z(q.b) > z(q.a)));
            print("  lost", Q.Where(q => z(q.a) == 0 && z(q.b) != 0).Select(q => new Tup(q.b[0], q.b[1], z(q.b))).ToLst().Cut(null, 20)); print("  more", Q.Where(q => z(q.b) > z(q.a)).Select(q => new Tup(q.b[0], q.b[1], z(q.a), z(q.b))).ToLst().Cut(null, 20));
        }
    }

    public static void main(Lst<string> argv) {
        heavy.turn();
        string kind = argv[0], @out = argv[3]; long n = int64(argv[1]), seed = int64(argv[2]);
        double t0 = time();
        foreach (var k in kind == "both" ? new[] { "funs", "pieces" } : [kind]) {
            var A = sample(k, k == "funs" || kind != "both" ? n : fdiv(n * 3, 4), seed);
            var R = flat(Pool.map("scripts.ehrun.f", game.chunks(A, 20), 2).Select(c => c.As<Lst<Val>>()!));
            Json.dump(R, rcpath.in_project($"runs/low/{@out}_{k}.json"));
            var O = argv.Count > 4 ? Json.load(rcpath.in_project($"runs/low/{argv[4]}_{k}.json")).As<Lst<Val>>() : null;
            print(k, F("%.0f s", time() - t0)); report(R, O);
        }
    }
}
