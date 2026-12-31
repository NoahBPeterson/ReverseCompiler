namespace scripts;

/// <summary>layouts OUT @LIST N [SECONDS]: N 0: the first text against the best over all open points of the lifter (rcread.lifted); else the first text under each of the first N ways to cut the local area (rcframe.fit), compiled: differing rows and how many places of the frame differ.  From the bytes alone; the texts go to runs/low/ly_OUT/ADDR_k.cpp</summary>
public static class layouts {
    static readonly System.Text.RegularExpressions.Regex AT = new(@"\[(rsp|rbp|r11)( [+-] (0x[0-9a-f]+|\d+))?[\]| ]");
    /// <summary>places of the frame that only one side names</summary>
    internal static long places(IEnumerable<rccmp.GI> O, IEnumerable<rccmp.GI> G) {
        var C = new Dictionary<string, int>(); void of(IEnumerable<rccmp.GI> L, int d) { foreach (var g in L) if (AT.Match(g.ops) is { Success: true } m) C[m.Value] = C.GetValueOrDefault(m.Value) + d; } of(O, 1); of(G, -1); return C.Values.Sum(Math.Abs);
    }
    public static object? f(Val H) {
        string a = (string)H[0], to = (string)H[3]; long n = (long)H[1]; double end = time() + (long)H[2]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]); var L = new Lst<Val>(); var had = new HashSet<string>();
        try {
            var fl = game.flags(a); long va = Convert.ToInt64(a[2..], 16), size = game.functions().First(z => z.va == va).size; double t0 = time();
            if (n == 0) { string t1 = rcread.start(a); L.Add((Val)$"start {rcread.dist(rcbatch.run([(0L, t1, va, size)], fl)[0L]!)}"); var (W, _, dflt) = rcread.lifted(a); if (W.Count > 0) { L.Add((Val)$"lifted {W[0].r} {string.Join(" ", W[0].q.Items.Where(q => !dflt.Has(q.k) || q.v != dflt[q.k]).Select(q => q.k + "=" + q.v))}"); System.IO.File.WriteAllText($"{to}/{a}_l.cpp", W[0].t); } }
            for (int k = 0; k < n && (k < 1 || time() < end); k++) {
                string t; try { var o = new Obj(); if (k > 0) o["fit"] = str(k); t = rcread.start(a, o); } catch (Exception e) when (e is not SystemExit) { L.Add((Val)$"{k} {errname(e)}"); continue; }
                if (!had.Add(t)) { if (k > 6 && had.Count == 1) break; continue; } var r = rccmp.compile_and_compare(t, fl, va, size, "rt_fn"); if (r.ok != true) { L.Add((Val)$"{k} -1 -1"); continue; }
                L.Add((Val)$"{k} {rcread.dist(rcbatch.run([(0L, t, va, size)], fl)[0L]!)} {places(r.O!, r.G!)}"); System.IO.File.WriteAllText($"{to}/{a}_{k}.cpp", t);
            }
            res["sec"] = round(time() - t0, 1);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } res["cuts"] = Val.Of(L); return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).Distinct().ToList(); string to = rcpath.in_project($"runs/low/ly_{argv[0]}"); System.IO.Directory.CreateDirectory(to); var R = new Lst<Val>();
        foreach (var z in Pool.map("scripts.layouts.f", A.Select(a => (object?)new Lst<Val> { a, int64(argv[2]), argv.Count > 3 ? int64(argv[3]) : 60L, to }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(Val.Of(o)); System.IO.File.AppendAllText(rcpath.in_project($"runs/low/{argv[0]}.jsonl"), Json.dumps(Val.Of(o)) + "\n"); }
        Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json"));
    }
}
