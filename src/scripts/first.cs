namespace scripts;

/// <summary>first N SEED OUT [MIN MAX]: the lifter's first text of N random functions of the game: rows, shape of the difference</summary>
public static class first {
    static readonly Rx REG = re.compile(@"\b(?:r(?:[abcd]x|[sd]i|bp|8|9|1[0-5])[dwb]?|e(?:[abcd]x|[sd]i|bp)|[abcd][xlh]|[sd]il?|bpl?|xmm\d+)\b"),
        STACK = re.compile(@"\[r[sb]p[^\]]*\]"), RIP = re.compile(@"\[rip[^\]]*\]"), SCALED = re.compile(@"\bR \+ R\*\d");

    /// <summary>an instruction without registers, frame offsets and targets</summary>
    public static string norm(rccmp.GI x) {
        string m = x.mn, y = x.ops;
        if (m[0] == 'j' || m == "call" || m.Contains("nop")) return m.Contains("nop") ? "nop" : m;
        y = STACK.sub("[S]", y); y = RIP.sub("[G]", y);
        return m + " " + SCALED.sub("R + R", REG.sub("R", y));
    }

    /// <summary>over the whole function: instructions only the game has / only ours has, registers, frame and order left out</summary>
    public static Lst<object?> whole(rccmp.Res r) {
        var g = new Counter<string>(r.diff.SelectMany(x => x.G).Select(norm));
        var o = new Counter<string>(r.diff.SelectMany(x => x.O).Select(norm));
        return [dict((g - o).MostCommon(60)), dict((o - g).MostCommon(60)), (g - o).Values.Sum(), (o - g).Values.Sum()];
    }

    /// <summary>[[address, size], ..] -> [[address, size, rows, error, difference], ..], {address: whole}</summary>
    public static object? f(Val H) {
        var T = new Dict<string, (Lst<string> fl, Lst<(string a, string t, long va, long size)> B)>();
        var o = new Lst<Tup>(); var SK = new Dict<string, object?>();
        foreach (var h in H.As<Lst<Val>>()!) {
            long va = (long)h[0], size = (long)h[1]; string a = hex(va);
            try {
                string t = rcread.start(a);
                var fl = game.flags(a);
                T.SetDefault(string.Join("\n", fl), (fl, [])).B.Add((a, t, va, size));
            }
            catch (Exception e) { o.Add(row(a, size, null, $"{errname(e)}: {e.Message.Cut(0, 80)}", [])); }
        }
        foreach (var (fl, B) in T.Values) {
            Dict<Val, rccmp.Res> X;
            try { X = rcbatch.run(new(B.Select(b => ((Val)b.a, b.t, b.va, b.size))), fl); } catch (Exception e) { X = new(); warn($"first: a batch of {B.Count} functions has no result: {errname(e)}: {e.Message.Cut(0, 200)} {(e.StackTrace ?? "").Split('\n')[0].Trim()}"); }
            foreach (var (a, t, va, size) in B) {
                if (!X.TryGet(a, out var r) || r is null) { o.Add(row(a, size, null, "no result", [])); continue; }
                var d = new Lst<object?>(r.diff.Cut(0, 14).Select(x => (object?)new Lst<object?> { x.tag, new Lst<string>(x.G.Select(i => str(i))).Cut(0, 12), new Lst<string>(x.O.Select(i => str(i))).Cut(0, 12) }));
                SK[a] = whole(r);
                o.Add(row(a, size, rcread.dist(r), (r.err ?? "").Cut(0, 160), d));
            }
        }
        return new Lst<object?> { o, SK };
    }
    static Tup row(string a, long size, long? rows, string err, Lst<object?> d) => new(a, size, rows, err, Val.Of(d));

    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        long lo = argv.Count > 4 ? int64(argv[3]) : 24, hi = argv.Count > 4 ? int64(argv[4]) : 900;
        var A = game.pick(int64(argv[0]), int64(argv[1]), lo, hi);
        double t0 = time();
        var R = new Lst<Val>(); var K = new Dict<string, Val>();
        foreach (var z in Pool.map("scripts.first.f", game.chunks(A, 40), game.procs)) {
            R.AddRange(z[0].As<Lst<Val>>()!);
            foreach (var (k, v) in z[1].As<Obj>()!.Items) K[k] = v;
        }
        Json.dump(K, rcpath.in_project($"runs/low/{argv[2]}_skel.json"));
        Json.dump(R, rcpath.in_project($"runs/low/{argv[2]}.json"));
        long n = R.Count; var D = new Counter<string>(R.Select(r => game.rowclass(r[2].IsNone ? null : (long)r[2])));
        print(n, F("functions %.0f s", time() - t0), sorted(D.Items, q => q.k).ToDict(q => q.k, q => F("%d (%.1f %%)", q.v, 100.0 * q.v / n)));
        foreach (var (a, b) in game.SIZES) {
            var Q = R.Where(r => a <= (long)r[1] && (long)r[1] < b).ToLst();
            if (Q.Count > 0) print(a, b, Q.Count, F("exact %.1f %%", 100.0 * Q.Count(r => r[2] == 0) / Q.Count));
        }
    }
}
