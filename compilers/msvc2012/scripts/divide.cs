namespace scripts;

/// <summary>divide OUT @LIST FOLDER TO [nearer]: the frame variables of every text divided into separate objects where the frame stays right (rcplace.divided); the new texts go to the folder TO.  Differing lines before and after; no known source is used</summary>
public static class divide {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1], to = (string)H[2]; bool nearer = (string)H[3] == "nearer"; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            string p = System.IO.Path.Combine(from, a + ".cpp"); if (!System.IO.File.Exists(p)) return null; var s = new rcread.Src(System.IO.File.ReadAllText(p)); long va = Convert.ToInt64(a[2..], 16), size = rctruth.size_of(a) ?? 0; var fl = rcread.L0_flags(a)[0]; var clock = System.Diagnostics.Stopwatch.StartNew();
            res["rows"] = rcread.dist(rcbatch.run([(0L, s.text(), va, size)], fl)[0L]); if (rcplace.divided(s, va, size, fl, nearer) is not { } d) return res; res["to"] = rcread.dist(rcbatch.run([(0L, d.s.text(), va, size)], fl)[0L]); res["log"] = string.Join(", ", d.log); res["secs"] = clock.Elapsed.TotalSeconds; System.IO.File.WriteAllText(System.IO.Path.Combine(to, a + ".cpp"), d.s.text());
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = read(argv[1].TrimStart('@')).Words().Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[2]), to = System.IO.Path.GetFullPath(argv[3]); System.IO.Directory.CreateDirectory(to); string how = argv.Count > 4 ? argv[4] : ""; var all = new Lst<Val>();
        foreach (var z in Pool.map("scripts.divide.f", S.Select(x => (object?)new Lst<object?>([x, from, to, how])), game.procs)) if (z.As<Obj>() is { } o) all.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(all));
        var G = all.Select(o => o.As<Obj>()!).Where(o => o.Has("to")).ToList(); long d(Obj o) => (long)o["to"] - (long)o["rows"]; print($"{all.Count} texts, errors {all.Count(o => o.As<Obj>()!.Has("err"))}, divided {G.Count}: nearer {G.Count(o => d(o) < 0)}, same {G.Count(o => d(o) == 0)}, further {G.Count(o => d(o) > 0)}; lines {G.Sum(o => (long)o["rows"])} -> {G.Sum(o => (long)o["to"])}; exact {G.Count(o => (long)o["to"] == 0)}, before {G.Count(o => (long)o["rows"] == 0)}");
        foreach (var o in G.OrderBy(d).Take(12)) print($"   {o["addr"]} {o["size"]} B: {o["rows"]} -> {o["to"]}  {o["log"]}");
    }
}
