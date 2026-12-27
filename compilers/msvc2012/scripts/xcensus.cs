namespace scripts;

/// <summary>xcensus OUT MAXROWS MAXN SEED EXTFILE ..: the misses of 1..MAXROWS rows (or, MAXROWS negative, all others) of EXTFILE: statements of the
/// first list, true source against first text, per function -> runs/low/OUT.json [[project:addr, size, rows, [[true ..], [ours ..]] ..]]</summary>
public static class xcensus {
    static readonly Rx LOCAL = re.compile(@"\b([LTX])\d+(?=:|\b)");
    /// <summary>names of locals by order of appearance do not count</summary>
    static Lst<string> anon(Lst<string> L) => new(L.Select(x => LOCAL.sub(@"\1", x)));

    public static void main(Lst<string> argv) {
        string o = argv[0]; long M = int64(argv[1]), N = int64(argv[2]), seed = int64(argv[3]);
        var R = argv.Cut(4).SelectMany(clus.load).Where(r => r.n is long n && n != 0 && (M > 0 ? 0 < n && n <= M : -M < n && n < 1 << 20)).ToLst();
        new Rand(seed).shuffle(R); R = R.Cut(0, N);
        if (R.Count > 100) heavy.turn();
        var G = new Dict<string, Lst<clus.Text>>(() => []); double t0 = time(); var X = new Lst<Tup>();
        foreach (var r in R) G[r.a.SplitBy(":")[0]].Add(r);
        foreach (var (p, all) in G.Items) {
            var P = rcext.use(p)!; var Q = all.Where(r => rcext.info(r.a.SplitBy(":")[1])!.kind != "funclet").ToLst();
            Dict<long, rcext.Truth> T;
            try { T = rcext.truths(p, Q.Select(r => (Val)r.a.SplitBy(":")[1]), points: ["GlobalOptimize:enter"], check: false); }
            catch (Exception e) { print(p, errname(e), e.Message.Cut(0, 200)); continue; }
            foreach (var r in Q) {
                long a = int64(r.a.SplitBy(":")[1], 16); var first = T[a].first;
                if (first is null) { X.Add(new(r.a, r.size, r.n, Val.None, T[a].err.Cut(-100))); continue; }
                var O = xmiss.ours(rcread.start(hex(a)), P.flags, a);
                Lst<string> A = new rcil0.Stmts(first).text(), B = O is not null ? new rcil0.Stmts(O).text() : [];
                var D = new SequenceMatcher<string>(anon(A), anon(B)).get_opcodes().Where(q => q.tag != "equal").Select(q => new Tup(Val.Of(A.Cut(q.i1, q.i2)), Val.Of(B.Cut(q.j1, q.j2)))).ToLst();
                X.Add(new(r.a, r.size, r.n, Val.Of(D), rcext.info(a)!.name));
            }
            print(p, Q.Count, F("%.0f s", time() - t0));
        }
        Json.dump(X, rcpath.in_project($"runs/low/{o}.json"));
    }
}
