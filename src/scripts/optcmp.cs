namespace scripts;

/// <summary>optcmp OPT=VALUE[,OPT=VALUE..] ADDR..|@LIST.json|N SEED [MIN MAX] [text=1]: the first text with these options against the default: rows of both, for the functions
/// whose text changes.  One process, no lock: for looking; opttest measures</summary>
public static class optcmp {
    public static void main(Lst<string> argv) {
        var O = new Obj(argv[0].SplitBy(",").Select(x => x.Partition("=")).Select(q => (q.Item1, (Val)q.Item3)));
        var R = new Lst<string>(argv.Cut(1).Where(x => x != "text=1")); bool TX = argv.Contains("text=1");
        Lst<string> A;
        if (R[0].StartsWith("0x", StringComparison.Ordinal) || R[0][0] == '@') A = flat(R.Select(a => a[0] == '@' ? Json.load(a.Cut(1)).As<Lst<Val>>()!.Select(x => (string)x) : (IEnumerable<string>)[a]));
        else A = new((R.Count > 3 ? game.pick(int64(R[0]), int64(R[1]), int64(R[2]), int64(R[3])) : game.pick(int64(R[0]), int64(R[1]))).Select(f => hex(f.va)));
        var S = new Lst<(string a, long? z, long x, long y)>(); double t0 = time();
        foreach (var a in A) {
            long z = rctruth.size_of(a)!.Value;
            string x, y;
            try { x = rcread.start(a); y = rcread.start(a, O); }
            catch (rcfn.Unsupported) { continue; }
            catch (Exception e) { print(a, errname(e), e.Message.Cut(0, 120)); continue; }
            if (x == y) continue;
            var r = rcbatch.run([(0, x, int64(a, 16), z), (1, y, int64(a, 16), z)], game.flags(a));
            long d0 = rcread.dist(r[0]), d1 = rcread.dist(r[1]); S.Add((a, z, d0, d1));
            if (A.Count < 60 || TX) print(a, z, "default", d0, "with", argv[0], d1, r[0].err ?? "", r[1].err ?? "");
            if (TX) print("\n".Join(x.SplitBy("\n").Cut(8)));
        }
        print(F("%d functions, %d texts change, %.0f s; exact: default %d, with the options %d; default has fewer rows %d, more %d", A.Count, S.Count, time() - t0, S.Count(s => s.x == 0),
            S.Count(s => s.y == 0), S.Count(s => s.x < s.y), S.Count(s => s.x > s.y)));
        print("exact only by default:", S.Where(s => s.x == 0 && s.y != 0).ToLst().Cut(0, 14)); print("exact only with the options:", S.Where(s => s.y == 0 && s.x != 0).ToLst().Cut(0, 14));
        if (A.Count >= 60) Json.dump(S, rcpath.in_project($"runs/low/optcmp_{argv[0].Replace("=", "").Replace(",", "_")}.json"));   // all changed functions
    }
}
