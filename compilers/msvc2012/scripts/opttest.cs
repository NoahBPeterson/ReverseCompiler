namespace scripts;

/// <summary>opttest N SEED OPT,OPT.. [out=NAME] [lo=BYTES] [hi=BYTES]: random functions whose first text a rule (switched off with OPT=0; OPT:VALUE sets another value) changes: rows with / without</summary>
public static class opttest {
    /// <summary>[address, size, [options]] -> [[option, address, size, rows with, rows without], ..]</summary>
    public static object? f(Val h) {
        long va = (long)h[0], size = (long)h[1]; var OPT = new Lst<string>(h[2].As<Lst<Val>>()!.Select(k => (string)k)); string a = hex(va);
        string? t(Obj o) { try { return rcread.start(a, o); } catch (Exception) { return null; } }
        var T = new Dict<string, string?> { [""] = t(new()) };
        foreach (var k in OPT) { var q = k.SplitBy(":"); T[k] = t(new() { [q[0]] = q.Count > 1 ? q[1] : "0" }); }
        var J = new Set<string>(T.Items.Where(q => q.k != "" && q.v != T[""] && on(q.v)).Select(q => q.v!));
        if (on(T[""])) J.Add(T[""]!);
        if (J.Count < 2) return new Lst<Val>();
        Dict<Val, rccmp.Res> X;
        try { X = rcbatch.run(new(J.Select(x => ((Val)x, x, va, size))), game.flags(a)); } catch (Exception) { return new Lst<Val>(); }
        long d(string? x) => on(x) ? rcread.dist(X[x!]) : 1 << 20;
        return new Lst<Tup>(OPT.Where(k => T[k] != T[""]).Select(k => new Tup(k, a, size, d(T[""]), d(T[k]))));
    }
    public static void main(Lst<string> argv) {
        var OPT = argv.Count > 2 ? argv[2].SplitBy(",") : [];
        heavy.turn();                                                                // one heavy run at a time over all copies
        double t0 = time();
        long arg(string k, long d) => argv.FirstOrDefault(x => x.StartsWith(k + "=")) is string z ? int64(z.Cut(k.Length + 1)) : d;
        var A = game.pick(int64(argv[0]), int64(argv[1]), arg("lo", 24), arg("hi", 900)); var K = Val.Of(new Lst<Val>(OPT.Select(k => (Val)k)));
        var R = flat(Pool.map("scripts.opttest.f", A.Select(f => (object?)new Tup(f.va, f.size, K)), game.procs).Select(q => q.As<Lst<Val>>()!));
        print(A.Count, F("functions, %d s", (long)(time() - t0)));
        string o = next(argv.Cut(3).Where(x => x.StartsWith("out=")).Select(x => x.Cut(4)), "main_opttest");
        Json.dump(R, rcpath.in_project($"runs/low/{o}.json"));
        foreach (var k in OPT) {
            var Q = R.Where(r => r[0] == k).ToLst();
            print(F("%-8s changed %d  exact with %d without %d  fewer %d more %d", k, Q.Count, Q.Count(r => r[3] == 0), Q.Count(r => r[4] == 0), Q.Count(r => r[3] < r[4]), Q.Count(r => r[3] > r[4])));
            Lst<Val> tail(Func<Val, bool> w) => new(Q.Where(w).Select(r => Val.Of(r.As<Lst<Val>>()!.Cut(1))));
            print("   lost", tail(r => r[4] == 0 && r[3] != 0).Cut(0, 10)); print("   more", tail(r => r[3] > r[4]).Cut(0, 14));
        }
    }
}
