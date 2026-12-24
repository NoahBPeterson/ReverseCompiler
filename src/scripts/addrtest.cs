namespace scripts;

/// <summary>addrtest N SEED [MIN MAX]: variables that hold `x + C` (an address): named (as now) against written at every use, each also with the named
/// pointers the kept order calls for (rcsched.locks)</summary>
public static class addrtest {
    static readonly Rx ADR = re.compile(@"^(v\d+) = \(P\)\(\(s8\)(?:[av]\d+|v\d+\.o) \+ -?\d+i64\);$");

    public static void main(Lst<string> argv) {
        long N = int64(argv[0]), SEED = int64(argv[1]); var (LO, HI) = argv.Count > 3 ? (int64(argv[2]), int64(argv[3])) : (24L, 900L);
        var R = new Lst<Tup>(); double t0 = time();
        foreach (var (va, z) in game.pick(N, SEED, LO, HI)) {
            string a = hex(va); rcread.Src s;
            try { s = new rcread.Src(rcread.start(a)); } catch (Exception) { continue; }
            var V = s.body.Select(ln => ADR.match(ln)).Where(m => m is not null).Select(m => m!.g(1)).ToLst();
            var (o, k) = (s, 0L);
            foreach (var v in V) {
                var q = rcread.inline(v)(o);
                if (q is not null) (o, k) = (q, k + 1);
            }
            if (k == 0) continue;
            var fl = game.flags(a);
            var r = rcbatch.run([(0, s.text(), va, z), (1, o.text(), va, z)], fl);
            Lst<long> d = [rcread.dist(r[0]), rcread.dist(r[1])];
            Lst<long?> e = new(zip(d, new[] { s, o }).Select(q => q.a is 0 or 1 << 20 ? q.a : rcsched.settle(q.b, va, z, fl, 3, A: (x, y) => rcsched.locks(x, y)).Item1));
            R.Add(new(a, z, d[0], d[1], e[0], e[1], k));
        }
        Json.dump(R, rcpath.in_project("runs/low/addrtest.json"));
        long n = R.Count;
        print(n, "of", N, F("functions, %.0f s", time() - t0));
        print(F("exact: named %d, written out %d | with locks: named %d, written out %d, either %d", R.Count(r => r[2] == 0), R.Count(r => r[3] == 0), R.Count(r => r[4] == 0), R.Count(r => r[5] == 0), R.Count(r => r[4] == 0 || r[5] == 0)));
        print(F("rows: written out fewer %d, more %d, same %d", R.Count(r => r[5] < r[4]), R.Count(r => r[5] > r[4]), R.Count(r => r[5] == r[4])));
        print("only named exact:", R.Where(r => r[4] == 0 && on(r[5])).Select(r => r.Cut(null, 6)).ToLst().Cut(null, 12)); print("only written out exact:", R.Where(r => r[5] == 0 && on(r[4])).Select(r => r.Cut(null, 6)).ToLst().Cut(null, 12));
    }
}
