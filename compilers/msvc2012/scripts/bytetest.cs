namespace scripts;

/// <summary>bytetest N SEED [OPTION=byte]: random functions whose first text the byte rule changes: rows with and without</summary>
public static class bytetest {
    /// <summary>(address, size, option) -> (address, size, rows with, rows without), None when the text stays the same</summary>
    public static object? f(Val h) {
        long va = (long)h[0], size = (long)h[1]; string a = hex(va);
        try {
            var T = new Lst<string>();
            foreach (var o in new[] { new Obj(), new Obj { [(string)h[2]] = "0" } }) T.Add(rcread.start(a, o));
            if (T[0] == T[1]) return null;
            var X = rcbatch.run(new(enumerate(T).Select(q => ((Val)q.i, q.x, va, size))), game.flags(a));
            return new Tup(a, size, rcread.dist(X[0]), rcread.dist(X[1]));
        }
        catch (Exception) { return null; }
    }

    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        string OPT = argv.Count > 2 ? argv[2] : "byte";
        var A = game.pick(int64(argv[0]), int64(argv[1]));
        var R = Pool.map("scripts.bytetest.f", A.Select(x => (object?)new Tup(x.va, x.size, OPT)), 2).Where(r => on(r)).Select(r => new Tup(r[0], r[1], r[2], r[3])).ToLst();
        print(A.Count, "changed", R.Count, "exact with", R.Count(r => r[2] == 0), "without", R.Count(r => r[3] == 0), "fewer", R.Count(r => r[2] < r[3]), "more", R.Count(r => r[2] > r[3]));
        print("lost", R.Where(r => r[3] == 0 && on(r[2])).ToLst()); print("more", R.Where(r => r[2] > r[3]).ToLst().Cut(null, 12));
    }
}
