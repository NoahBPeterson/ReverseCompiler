namespace scripts;

/// <summary>loops N SEED: random functions with counted loops: first text as it is / every counted loop with its index back / the same,
/// start addresses first; and whether a pointer starts from a scaled value without a base in the bytes</summary>
public static class loops {
    static readonly Rx SCALED = re.compile(@"^lea \w+, \[\w+\*[248]\]$");
    /// <summary>[address, size] -> ["loop" | "noplace", address, size, rows as it is, with index, with addresses first, mark], None: no such loop</summary>
    public static object? f(Val h) {
        long va = (long)h[0], size = (long)h[1]; string a = hex(va), t0; Lst<string> P;
        try {
            t0 = rcread.start(a, new() { ["cnt"] = "0" });
            if (!t0.Contains("do {")) return null;
            P = rcloop.places(new rcread.Src(t0));
            if (P.Count == 0) return new Tup("noplace", a, size, 0, 0, 0, false);
        }
        catch (Exception) { return null; }
        string undo(bool first) {
            var s = new rcread.Src(t0);
            foreach (var x in P) {
                rcread.Src? o;
                try { o = rcloop.counted(x, first)(s); } catch (Exception) { o = null; }
                if (o is not null) s = o;
            }
            return s.text();
        }
        Lst<string> T = [t0, undo(false), undo(true)]; Dict<Val, rccmp.Res> X;
        try { X = rcbatch.run(new(set(T).Select(x => ((Val)x, x, va, size))), game.flags(a)); } catch (Exception) { return null; }
        var fn = new rcfn.Fn(va, size);
        return new Tup("loop", a, size, rcread.dist(X[T[0]]), rcread.dist(X[T[1]]), rcread.dist(X[T[2]]), any(fn.ins, x => SCALED.Is(x.text)));
    }
    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        double t0 = time();
        var A = game.pick(int64(argv[0]), int64(argv[1]), 40, 900);
        var R = Pool.map("scripts.loops.f", A.Select(x => (object?)new Tup(x.va, x.size)), 2).Where(r => !r.IsNone).ToLst();
        Json.dump(R, rcpath.in_project("runs/low/main_loops.json"));
        print(A.Count, F("functions, %d s, do loops without a place %d", (long)(time() - t0), R.Count(r => r[0] == "noplace")));
        foreach (var (nm, Q) in new[] { ("marked", R.Where(r => r[0] == "loop" && (bool)r[6]).ToLst()), ("other", R.Where(r => r[0] == "loop" && !(bool)r[6]).ToLst()) }) {
            long low(Val r) => min((long)r[4], (long)r[5]);
            print(F("%-7s %d  exact: as it is %d, index %d, index with addresses first %d, any %d", nm, Q.Count, Q.Count(r => r[3] == 0), Q.Count(r => r[4] == 0), Q.Count(r => r[5] == 0), Q.Count(r => r[3] == 0 || r[4] == 0 || r[5] == 0)));
            print(F("     fewer rows with index %d, more %d, same %d", Q.Count(r => low(r) < (long)r[3]), Q.Count(r => low(r) > (long)r[3]), Q.Count(r => low(r) == (long)r[3])));
            print("     lost", Q.Where(r => r[3] == 0 && r[4] != 0).Select(r => new Tup(r[1], r[2], r[3], r[4], r[5])).ToLst().Cut(0, 12));
        }
    }
}
