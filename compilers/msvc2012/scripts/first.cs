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

    /// <summary>RCT_alt="unshare loads": this alternative of the search applied to every text (all alternatives of that name, one after another)</summary>
    static string alt(string t) {
        string w = env("RCT_alt") ?? "";
        if (w == "") return t;
        var s = new rcread.Src(t);
        foreach (var (_, n, f) in rcread.alternatives(s)) if (n == w || w.EndsWith('*') && n.StartsWith(w[..^1])) s = f(s) ?? s;
        return s.text();
    }

    static readonly Rx SET = re.compile(@"^\s*v\d+ = .*;$"), CUT = re.compile(@"^\s*(if|else|\}|return|goto|for|while|do|switch|case|default|\w+:)");
    /// <summary>experiments with a barrier for GoptSingleUseCopyProp 1010c770 (`__assume(1);`, tuple 0x58d). RCT_bar=var: behind every assignment to a variable; end: at the end of every straight run with an assignment;
    /// entry: only at the end of the first run</summary>
    static string bars(string t) {
        string m = env("RCT_bar") ?? "";
        if (m == "") return t;
        var L = new Lst<string>(t.Split('\n')); var o = new Lst<string>();
        int fn = L.FindIndex(x => x.Contains(" rt_fn(")); bool set = false, done = false;
        foreach (var (i, l) in enumerate(L)) {
            bool on = i > fn + 1 && fn >= 0;
            if (on && m != "var" && set && !done && CUT.Has(l)) { o.Add("    __assume(1);"); set = false; done = m == "entry"; }
            o.Add(l);
            if (!on) continue;
            if (SET.Has(l)) { if (m == "var") o.Add("    __assume(1);"); else set = true; }
        }
        return string.Join("\n", o);
    }

    static readonly Rx SUM = re.compile(@"(\*\((?:volatile )?\w+\*\))\((\(s8\)[av]\d+) \+ (\d+)i64\)");
    /// <summary>RCT_memb=1: every `*(T*)((s8)p + 32i64)` of the finished text as a member access, `*(T*)&((Z&lt;32&gt;*)(s8)p)->f`: the offset gets the mark of a member (rcil2c.mark) and the sum is a pointer</summary>
    static string members(string t) {
        if (env("RCT_memb") != "1") return t;
        string u = SUM.sub(@"\1&((Z<\3>*)\2)->f", t);
        if (u == t || u.Contains("struct Z ")) return u;
        int i = u.IndexOf("extern \"C\"");
        return u[..i] + "template<int N> struct Z { char p[N]; char f; };\n" + u[i..];
    }

    /// <summary>[[address, size], ..] -> [[address, size, rows, error, difference], ..], {address: whole}</summary>
    public static object? f(Val H) {
        var T = new Dict<string, (Lst<string> fl, Lst<(string a, string t, long va, long size)> B)>();
        var o = new Lst<Tup>(); var SK = new Dict<string, object?>();
        foreach (var h in H.As<Lst<Val>>()!) {
            long va = (long)h[0], size = (long)h[1]; string a = hex(va);
            try {
                string t = env("RC_FROM") is { Length: > 0 } from && System.IO.Path.Combine(rcpath.in_project(from), a + ".cpp") is var file && System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : text0(a);   // RC_FROM: go on from the texts of an earlier search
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
                string t1 = t; if (SWEEP > 0 && rcread.dist(r) is > 0 and < 1 << 20) { t1 = rcread.sweep(new rcread.Src(t), va, size, fl, SWEEP).s.text(); r = rccmp.compile_and_compare(t1, fl, va, size, "rt_fn"); } if (COPIES) (t1, r, _) = rccopy2.best(t1, va, size, fl, r); if (INLINER) (t1, r, _) = rcinl2.best(t1, va, size, fl, r);           // the inliner asked once (only with RC_INLW=1: about 7 s for a function of 1,400 bytes)
                (t1, r) = rcobjs.best(t1, va, size, fl, r); if (SWEEP > 0) { string to = rcpath.in_project(env("RC_SWEEPDIR") ?? "runs/low/sweep"); System.IO.Directory.CreateDirectory(to); System.IO.File.WriteAllText($"{to}/{a}.cpp", t1); }                                    // the allocator asked once (RC_OBJS=0: not)
                var d = new Lst<object?>(r.diff.Cut(0, 400).Select(x => (object?)new Lst<object?> { x.tag, new Lst<string>(x.G.Select(i => str(i))).Cut(0, 12), new Lst<string>(x.O.Select(i => str(i))).Cut(0, 12) }));
                SK[a] = whole(r);
                o.Add(row(a, size, rcread.dist(r), (r.err ?? "").Cut(0, 160), d));
            }
        }
        return new Lst<object?> { o, SK };
    }
    /// <summary>the first text of a function</summary>
    public static string text0(string a) => alt(bars(members(rcread.start(a))));
    /// <summary>RC_SWEEP=SECONDS: every step tried and all that help put together (rcread.sweep); the texts go to the folder RC_SWEEPDIR, else runs/low/sweep</summary>
    static readonly double SWEEP = double.Parse(env("RC_SWEEP") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
    static readonly bool INLINER = env("RC_INLW") is "1", COPIES = env("RC_COPYW") is "1";      // RC_COPYW=1: copies and repeated expressions asked, up to 3 times 8 s
    static Tup row(string a, long size, long? rows, string err, Lst<object?> d) => new(a, size, rows, err, Val.Of(d));

    public static void main(Lst<string> argv) {
        long lo = argv.Count > 4 ? int64(argv[3]) : 24, hi = argv.Count > 4 ? int64(argv[4]) : 900;
        var A = argv[0].StartsWith("@") ? File.ReadAllLines(argv[0][1..]).Select(l => l.Trim()).Where(l => l != "").Select(l => (va: int64(l, 16), size: rctruth.size_of(l) ?? 0)).ToLst() : game.pick(int64(argv[0]), int64(argv[1]), lo, hi);
        if (A.Count > 20) heavy.turn();                                              // one heavy run at a time over all copies
        double t0 = time();
        var R = new Lst<Val>(); var K = new Dict<string, Val>();
        foreach (var z in Pool.map("scripts.first.f", game.chunks(A, SWEEP > 0 ? 1 : COPIES || INLINER ? 2 : 40), game.procs)) {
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
