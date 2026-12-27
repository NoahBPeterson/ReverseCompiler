namespace scripts;

/// <summary>optlist FILE.json[:KEY] OPT,OPT.. [out=NAME] [all]: opttest over the addresses of a file under runs/low (a list, or the list KEY of an object; [address, n] counts as address);
/// OPT=0, or OPT:VALUE.  all: every changed function with its rows with / without</summary>
public static class optlist {
    public static void main(Lst<string> argv) {
        var q = argv[0].SplitBy(":"); var D = Json.load(rcpath.in_project("runs/low/" + q[0] + (q[0].EndsWith(".json") ? "" : ".json")));
        var L = (q.Count > 1 ? D.As<Obj>()![q[1]] : D).As<Lst<Val>>()!.Select(x => x.IsStr ? (string)x : (string)x[0]).ToLst();
        var S = game.functions().ToDict(f => f.va, f => f.size);
        var OPT = argv[1].SplitBy(","); var K = Val.Of(new Lst<Val>(OPT.Select(k => (Val)k)));
        heavy.turn();
        double t0 = time();
        var R = flat(Pool.map("scripts.opttest.f", L.Where(a => S.Has(int64(a, 16))).Select(a => (object?)new Tup(int64(a, 16), S[int64(a, 16)], K)), game.procs).Select(r => r.As<Lst<Val>>()!));
        print(L.Count, F("functions, %d s", (long)(time() - t0)));
        string o = next(argv.Cut(2).Where(x => x.StartsWith("out=")).Select(x => x.Cut(4)), "chk2_optlist");
        Json.dump(R, rcpath.in_project($"runs/low/{o}.json"));
        foreach (var k in OPT) {
            var Q = R.Where(r => r[0] == k).ToLst();
            print(F("%-8s changed %d  exact with %d without %d  fewer %d more %d   rows %d / %d", k, Q.Count, Q.Count(r => r[3] == 0), Q.Count(r => r[4] == 0), Q.Count(r => r[3] < r[4]), Q.Count(r => r[3] > r[4]),
                Q.Where(r => (long)r[3] < 1 << 20 && (long)r[4] < 1 << 20).Sum(r => (long)r[3]), Q.Where(r => (long)r[3] < 1 << 20 && (long)r[4] < 1 << 20).Sum(r => (long)r[4])));
            if (argv.Contains("all")) print("  ", " ".Join(Q.Select(r => $"{(string)r[1]} {(long)r[3]}/{(long)r[4]}")));
            else print("   more", " ".Join(Q.Where(r => r[3] > r[4]).Select(r => $"{(string)r[1]} {(long)r[3]}/{(long)r[4]}")));
        }
    }
}
