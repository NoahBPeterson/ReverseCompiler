namespace scripts;

/// <summary>lphase OUT @first2:MIN:MAX:N | ADDR..: what the loop phase does to the reader's first text (the printed list should be left alone by it):
/// per function the Lopt routines that change the list, with the lines they take away and put in</summary>
public static class lphase {
    static readonly Rx SKIP = re.compile(@"memset|freemem|InDPStub|BvAlloc|HshInit|GoptList|security|IsHuge|WorthIt|WorthGlob|SearchCmovs|GrInit|Sbv|DPLoop|Barriers");
    /// <summary>every element as often as it counts</summary>
    static IEnumerable<string> elements(Counter<string> c) => c.Items.SelectMany(q => Enumerable.Repeat(q.k, (int)q.v));
    /// <summary>[address, rows] -> [address, rows, [[routine, lines gone, new lines], ..]], None in the last place: no loop</summary>
    public static object? f(Val q) {
        string a = (string)q[0]; Val rows = q[1];
        try {
            string text = rcread.start(a);
            if (!text.Contains("do {") && !text.Contains("while (")) return new Tup(a, rows, Val.None);
            var (p1, n1) = rcfork.callees("GlobalOptimize"); var (p2, n2) = rcfork.callees("LoptOptimizeLoop"); var names = n1.Copy(); names.Update(n2);
            var pts = once(p1 + p2).Where(x => !SKIP.Has(x));
            var S = rcfork.steps(text, game.flags(a), "rt_fn", routines: pts).Select(s => (w: names.Get(s.Item1, s.Item1), s.Item2)).ToLst();
            var cnt = S.Select(s => new Counter<string>(new rcprint.Canon(s.Item2).lines.Select(rcfix.bare))).ToLst();
            var o = new Lst<Tup>();
            foreach (var i in range(cnt.Count - 1)) {
                Counter<string> lost = cnt[i] - cnt[i + 1], @new = cnt[i + 1] - cnt[i];
                string w = S[i + 1].w;
                if ((on(lost) || on(@new)) && (w.StartsWith("Lopt") || w.Contains("Loop"))) o.Add(new(w, Val.Of(sorted(elements(lost))), Val.Of(sorted(elements(@new)))));
            }
            return new Tup(a, rows, Val.Of(o));
        }
        catch (Exception e) { return new Tup(a, rows, Val.Of(new Lst<Tup> { new("bug", Val.Of(new Lst<string> { $"{errname(e)}: {e.Message.Cut(0, 120)}" }), Val.Of(new Lst<string>())) })); }
    }
    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        string o = argv[0]; var X = argv.Cut(1);
        var R = clus.load("first2").ToDict(r => r.a, r => r.n);
        if (X[0].StartsWith("@")) {
            var q = X[0].Cut(1).SplitBy(":"); X = R.Items.Where(x => x.v is not null && int64(q[1]) <= x.v && x.v <= int64(q[2])).Select(x => x.k).ToLst();
            if (q.Count > 3) X = X.Cut(0, int64(q[3]));
        }
        double t0 = time(); var n = new Counter<(string, bool)>(); var fn = new Counter<(string, bool)>(); var ex = new Dict<string, Lst<(long r, string a)>>(() => []); var K = new Lst<Val>();
        foreach (var z in Pool.map("scripts.lphase.f", X.Select(a => (object?)new Tup(a, R.Get(a))), 2)) {
            if (z[2].IsNone) continue;
            K.Add(z); string a = (string)z[0]; bool ok = z[1] == 0; var L = z[2].As<Lst<Val>>()!;
            n[(L.Count > 0 ? "changed" : "left alone", ok)]++;
            foreach (var w in once(L.Select(x => (string)x[0]))) { fn[(w, ok)]++; ex[w].Add((z[1].IsNone ? 999 : (long)z[1], a)); }
        }
        Json.dump(K, rcpath.in_project($"runs/low/{o}.json"));
        print(F("%d of %d functions have a loop, %.0f s", K.Count, X.Count, time() - t0));
        foreach (var k in new[] { "changed", "left alone" }) print(F("%-11s exact %4d  not exact %4d", k, n[(k, true)], n[(k, false)]));
        foreach (var w in sorted(once(fn.Keys.Select(q => q.Item1)), w => -fn[(w, true)] - fn[(w, false)]))
            print(F("%4d exact %4d not  %-32s %s", fn[(w, true)], fn[(w, false)], w, " ".Join(sorted(ex[w]).Where(q => q.r != 0).Select(q => q.a)).Cut(0, 58)));
    }
}
