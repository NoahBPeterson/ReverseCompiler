namespace scripts;

/// <summary>locktest @LIST.json|ADDR.. [old]: first text -> named pointers (rcsched.locks) as long as they help: rows before and after.
/// old = with the former volatile chains only</summary>
public static class locktest {
    /// <summary>rcsched.alternatives without those of locks, which stand in front</summary>
    static Lst<(string, string, Alt)> chains(rcread.Src s, rccmp.Res r) => rcsched.alternatives(s, r).Cut(rcsched.locks(s, r).Count);

    public static void main(Lst<string> argv) {
        var A = argv.Where(a => a != "old").SelectMany(a => a[0] == '@' ? Json.load(a.Cut(1)).As<Lst<Val>>()!.Select(x => (string)x) : [a]).ToLst();
        bool OLD = argv.Contains("old");
        long n = 0, ex = 0, better = 0; double t0 = time(); var K = new Dict<string, long>();
        foreach (var a in A) {
            long z; long? r0, d; rcread.Src o; long k;
            try {
                long va = int64(a, 16); z = rctruth.size_of(a) ?? throw new TypeError("no size"); var fl = game.flags(a);
                var s = new rcread.Src(rcread.start(a)); var r = rcbatch.run([(0, s.text(), va, z)], fl)[0]; r0 = r.ok == true ? r.rows : null;
                (d, o, k) = rcsched.settle(s, va, z, fl, A: OLD ? chains : null);
            }
            catch (Exception e) { print(a, errname(e), e.Message.Cut(null, 100)); continue; }
            n += 1; ex += d == 0 ? 1 : 0; better += d is not null && r0 is not null && d < r0 ? 1 : 0;
            foreach (var q in o.log) { var w = q.SplitBy(" "); string key = w[0] + " " + " ".Join(w.Cut(1, 4)).Cut(null, 12); K[key] = K.Get(key, 0) + 1; }
            print(a, z, r0, "->", d, k, "|", "; ".Join(o.log).Cut(null, 150)); flush();
        }
        print(n, "functions, exact", ex, "fewer rows", better, F("%.0f s", time() - t0), K);
    }
}
