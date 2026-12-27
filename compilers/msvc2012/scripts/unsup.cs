namespace scripts;

/// <summary>unsup N MIN MAX SEED: random game functions of a size range -> text or the reason why there is none (no compile)</summary>
public static class unsup {
    /// <summary>address -> (address, why there is no text or "", seconds)</summary>
    public static object? job(Val a) {
        double t = time();
        try { rclow.text((string)a, new Obj()); return new Tup(a, "", time() - t); }
        catch (Exception e) { return new Tup(a, F("%s: %s", errname(e), e.Message.Cut(null, 70)), time() - t); }
    }

    public static void main(Lst<string> argv) {
        var (n, lo, hi, seed) = (int64(argv[0]), int64(argv[1]), int64(argv[2]), int64(argv[3]));
        var D = Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions").Select(d => d.As<Obj>()!);
        var H = new Set<string>();
        foreach (var w in new[] { "*h97*", "*v42*" })                                // the samples nobody looks at stay out
            foreach (var f in Directory.EnumerateFiles(rcpath.in_project("runs"), w))
                try { foreach (var l in lines(f)) H.Update(re.findall("0x14[0-9a-f]{7}", l.Cut(null, 200))); } catch (Exception) { }
        var W = sorted(D.Where(d => lo <= d.Long("size") && d.Long("size") < hi && d.Get("kind") != "thunk").Select(d => d["address"].IsStr ? d.Str("address") : hex(d.Long("address"))));
        W = W.Where(a => !H.Has(a)).ToLst(); W = new Rand(seed).sample(W, n);
        var R = Pool.map("scripts.unsup.job", W.Select(a => (object?)a), 2).Select(r => (a: (string)r[0], r: (string)r[1], t: (double)r[2])).ToLst();
        static string kind(string r) => re.sub(@"0x[0-9a-f]+|\d+", "#", r);
        var C = new Counter<string>(R.Where(q => q.r != "").Select(q => kind(q.r)));
        print(n, "functions, no text", sum(C.Values), F("%.1f %%", 100.0 * sum(C.Values) / n), "median s", sorted(R.Select(q => q.t))[fdiv(n, 2)]);
        var ex_ = new Dict<string, Lst<string>>();
        foreach (var (a, r, _) in R) if (r != "") ex_.SetDefault(kind(r), () => []).Add(a);
        foreach (var (k, c) in C.MostCommon(40)) print(F("%4d %-80s %s", c, k, " ".Join(ex_[k].Cut(null, 3))));
        Json.dump(R.Select(q => new Tup(q.a, q.r)).ToLst(), rcpath.in_project($"runs/low/unsup_{lo}_{hi}_{seed}.json"));
    }
}
