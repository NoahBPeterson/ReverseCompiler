namespace scripts;

/// <summary>kindtry OUT KIND @LIST FOLDER: every step of one kind applied alone to the text of a folder and compiled: differing lines before and after.  Says for a new kind of step in how many functions it is offered and in how many it brings the text nearer, before the search uses it</summary>
public static class kindtry {
    public static object? f(Val H) {
        string a = (string)H[0], kind = (string)H[1], from = (string)H[2]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            string p = System.IO.Path.Combine(from, a + ".cpp"); if (!System.IO.File.Exists(p)) return null; var s = new rcread.Src(System.IO.File.ReadAllText(p)); long va = Convert.ToInt64(a[2..], 16), size = rctruth.size_of(a) ?? 0; var fl = rcread.L0_flags(a)[0];
            var T = new List<(string n, string t)> { ("", s.text()) }; foreach (var (_, n, g) in rcread.alternatives(s).Where(q => q.Item1 == kind && (env("RC_KTNAME") is not { Length: > 0 } rx || System.Text.RegularExpressions.Regex.IsMatch(q.Item2, rx)))) if (g(s) is { } c && c.text() is var t && T.All(q => q.t != t)) T.Add((n, t)); if (T.Count < 2) return null;
            if (env("RC_KTSAVE") is { Length: > 0 } to) { int no = 0; foreach (var (n, y) in T) System.IO.File.WriteAllText(System.IO.Path.Combine(to, $"{a}_{no++}_{System.Text.RegularExpressions.Regex.Replace(n, @"[^\w.#]", "_").Cut(0, 90)}.cpp"), y); }
            var R = rcbatch.run(new(T.Select((q, i) => ((Val)(long)i, q.t, va, size))), fl); res["rows"] = rcread.dist(R[0L]); res["steps"] = Val.Of(new Lst<Val>(T.Skip(1).Select((q, i) => Val.Of(new Lst<Val>([Val.Of(q.n), rcread.dist(R[(long)i + 1])])))));
            if (env("RC_KTLIST") == "1" && rctruth.whole(a) is { } W && silent.truth(W) is { } B) res["lists"] = Val.Of(new Lst<Val>(T.Select(q => (Val)(long)(silent.far(q.t, fl, B) ?? -1))));      // distance of the list in front of NColor from the known source's: the text itself, then each step (measurement only)
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = read(argv[2].TrimStart('@')).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[3]); var all = new Lst<Val>();
        foreach (var z in Pool.map("scripts.kindtry.f", S.Select(x => (object?)new Lst<object?>([x, argv[1], from])), game.procs)) if (z.As<Obj>() is { } o) all.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(all));
        var G = all.Select(o => o.As<Obj>()!).Where(o => o.Has("steps")).ToList(); long d(Obj o) => o["steps"].As<Lst<Val>>()!.Min(q => (long)q[1]) - (long)o["rows"];
        print($"{S.Count} texts, offered in {G.Count}, errors {all.Count - G.Count}; the best step: nearer in {G.Count(o => d(o) < 0)}, same {G.Count(o => d(o) == 0)}, further {G.Count(o => d(o) > 0)}; exact {G.Count(o => d(o) + (long)o["rows"] == 0 && (long)o["rows"] > 0)}");
        var D = G.Where(o => o.Has("lists")).Select(o => o["lists"].As<Lst<Val>>()!.Select(q => (long)q).ToList()).Where(q => q[0] >= 0).ToList(); if (D.Count > 0) print($"list against the known source's, {D.Count} texts, {D.Sum(q => q.Count - 1)} steps: nearer {D.Sum(q => q.Skip(1).Count(x => x >= 0 && x < q[0]))}, same {D.Sum(q => q.Skip(1).Count(x => x == q[0]))}, further {D.Sum(q => q.Skip(1).Count(x => x > q[0]))}; texts with a nearer step {D.Count(q => q.Skip(1).Any(x => x >= 0 && x < q[0]))}; sum of distances {D.Sum(q => q[0])} -> {D.Sum(q => q.Where(x => x >= 0).Min())} with the best one, {D.Sum(q => q[^1] >= 0 ? q[^1] : q[0])} with the last (all)");
        foreach (var o in G.OrderBy(d).Take(14)) { var b = o["steps"].As<Lst<Val>>()!.OrderBy(q => (long)q[1]).First(); print($"   {o["addr"]} {o["size"]} B: {o["rows"]} -> {b[1]}  {b[0]}"); }
    }
}
