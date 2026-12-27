namespace scripts;

/// <summary>firstx PROJECT|all N SEED OUT [rec=0|1|both] [kinds=own,lib,gen] [MIN MAX]: first for the other projects (rcext): the lifter's first
/// text of N random functions per project. rec=0 (default 1): without debug records
/// (both: two runs, the second to OUT_norec). Result: one list as first writes it, the address
/// column "project:0x..", so that clus and missclass read it</summary>
public static class firstx {
    static readonly (long a, long b)[] CL = [(24, 32), (32, 60), (60, 120), (120, 300), (300, 901)];
    /// <summary>[project, rec, [[address, size], ..]] -> [[address, size, rows, error, difference], ..]</summary>
    public static object? f(Val q) {
        string project = (string)q[0]; bool rec = (bool)q[1];
        if (rcpe.EXT is null || (rcpe.EXT.name, rcpe.EXT.rec) != (project, rec)) rcext.use(project, rec);
        var o = new Lst<Tup>(); var B = new Lst<(Val, string, long va, long size)>();
        foreach (var h in q[2].As<Lst<Val>>()!) {
            long va = (long)h[0], size = (long)h[1]; string a = hex(va);
            try { B.Add((a, rcread.start(a), va, size)); }
            catch (Exception e) { o.Add(row(project + ":" + a, size, null, $"{errname(e)}: {e.Message.Cut(0, 80)}", [])); }
        }
        Dict<Val, rccmp.Res> X; string why = "";
        try { X = rcbatch.run(B, new(rcpe.EXT!.flags)); }
        catch (Exception e) { X = new(); why = $"{errname(e)}: {e.Message.Cut(0, 80)}"; }
        foreach (var (k, t, va, size) in B) {
            string a = project + ":" + (string)k;
            if (!X.TryGet(k, out var r) || r is null) { o.Add(row(a, size, null, "no result " + why, [])); continue; }
            var d = new Lst<object?>(r.diff.Cut(0, 14).Select(x => (object?)new Lst<object?> { x.tag, new Lst<string>(x.G.Select(i => str(i))).Cut(0, 12), new Lst<string>(x.O.Select(i => str(i))).Cut(0, 12) }));
            o.Add(row(a, size, rcread.dist(r), (r.err ?? "").Cut(0, 160), d));
        }
        return o;
    }
    static Tup row(string a, long size, long? rows, string err, Lst<object?> d) => new(a, size, rows, err, Val.Of(d));

    static void table(Lst<Val> R) {
        var G = new Dict<string, Lst<Val>>(() => []);
        foreach (var r in R) G[((string)r[0]).SplitBy(":")[0]].Add(r);
        print(F("%-12s %6s %7s", "project", "n", "exact"), " ".Join(CL.Select(c => F("%14s", $"{c.a}-{c.b}"))), "  no text");
        var L = list(G.Items);
        if (G.Count > 1) L.Add(("all", R));
        foreach (var (p, Q) in L) {
            var S = CL.Select(c => Q.Where(r => c.a <= (long)r[1] && (long)r[1] < c.b).ToLst());
            print(F("%-12s %6d %6.1f%%", p, Q.Count, 100.0 * Q.Count(r => r[2] == 0) / Q.Count),
                " ".Join(S.Select(s => F("%14s", s.Count > 0 ? F("%.0f%% of %d", 100.0 * s.Count(r => r[2] == 0) / s.Count, s.Count) : "-"))), $"  {Q.Count(r => r[2].IsNone)}");
        }
    }
    public static void main(Lst<string> argv) {
        var A = argv.Where(x => !x.Contains('=')).ToLst(); var O = dict(argv.Where(x => x.Contains('=')).Select(x => x.SplitBy("=")).Select(x => (x[0], x[1])));
        bool rec = O.Get("rec", "1") != "0"; var kinds = O.Get("kinds", "own,lib,gen").SplitBy(",");
        var PS = A[0] == "all" ? rcext.PROJECTS : A[0].SplitBy(","); var (lo, hi) = A.Count > 5 ? (int64(A[4]), int64(A[5])) : (24, 900);
        (string, bool)[] recs = O.Get("rec") == "both" ? [("", true), ("_norec", false)] : [("", rec)];
        var P = new Dict<string, Lst<(long va, long size)>>();
        foreach (var p in PS) {
            var L = rcext.functions(p, kinds).Where(x => lo <= x.Item2 && x.Item2 <= hi).Select(x => (x.Item1, x.Item2)).ToLst();
            new Rand(int64(A[2])).shuffle(L); P[p] = L.Cut(0, int64(A[1]));
        }
        rcext.use(null);
        if (P.Values.Sum(L => L.Count) > 100) heavy.turn();
        foreach (var (tag, used) in recs) {
            double t0 = time(); var C = P.Items.SelectMany(q => game.chunks(q.v, 40).Select(c => (object?)new Tup(q.k, used, Val.Of(c)))).ToLst();
            var R = flat(Pool.map("scripts.firstx.f", C, 2).Select(c => c.As<Lst<Val>>()!));
            Json.dump(R, rcpath.in_project($"runs/low/{A[3] + tag}.json"));
            print(F("%d functions %.0f s, debug records %s", R.Count, time() - t0, used ? "used" : "withheld")); table(R);
            print("errors:", new Counter<string>(R.Where(r => r[2].IsNone || (long)r[2] >= 1 << 20).Select(r => (r[3].As<string>() ?? "").Cut(0, 70))).MostCommon(12));
        }
    }
}
