namespace scripts;

/// <summary>onestep NAME OUT [kinds=part,keep,..] [max=ROWS] [n=N] [each=TEXTS] [seed=S]: the misses of a sample (runs/low/NAME.json, made by `first`): every single step of the search is applied alone to the first text, no search.
/// Counted per kind of step: functions that become exact by one step of that kind, and by no other kind.  A ranking of the decisions the first text gets wrong; where a rule comes from is the compiler's code, not this list.
/// runs/low/OUT.json: [address, size, rows, texts, best, [[kind, name, rows] ..] (exact ones and the best)]</summary>
public static class onestep {
    /// <summary>OS_ALL=1: every step that brings the text nearer is noted, not only the best three</summary>
    static readonly bool ALL = env("OS_ALL") is "1";
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16), each = (long)H[2]; var kinds = ((string)H[3]!).Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        try {
            var s = new rcread.Src(rcread.start(a)); var fl = game.flags(a); string text = s.text(); long d = rcread.dist(rcbatch.run([((Val)0L, text, va, size)], fl)[0L]);
            var seen = new HashSet<string> { text }; var T = new List<(string kind, string nam, string text)>();
            foreach (var (kind, nam, g) in rcvars.alternatives(s) + rcread.alternatives(s)) {
                if (kinds.Count > 0 && !kinds.Contains(kind)) continue; string? t; try { t = g(s)?.text(); } catch (Exception e) when (e is not SystemExit) { continue; }
                if (t is not null && seen.Add(t)) T.Add((kind, nam, t));
            }
            // the kinds take turns, so that none is cut off as a whole
            var L = T.GroupBy(x => x.kind).SelectMany(g => g.Select((x, i) => (i, x))).OrderBy(x => x.i).Select(x => x.x).Take((int)each).ToList(); var W = new Lst<Val>(); long best = d;
            var R = rcbatch.run(new(L.Select((x, i) => ((Val)(long)i, x.text, va, size))), fl); var E = L.Select((x, i) => (x.kind, x.nam, rows: rcread.dist(R[(long)i]))).ToList();
            if (E.Count > 0) { best = Math.Min(d, E.Min(x => x.rows)); foreach (var x in E.Where(x => x.rows < d).OrderBy(x => x.rows).Take(ALL ? 400 : best == 0 ? 40 : 3)) if (ALL || best > 0 || x.rows == 0) W.Add(Val.Of(new Lst<Val>([x.kind, x.nam, x.rows]))); }
            return new Lst<Val>([a, size, d, (long)L.Count, best, Val.Of(W), ""]);
        } catch (Exception e) { return new Lst<Val>([a, size, 1 << 20, 0, 1 << 20, Val.Of(new Lst<Val>()), errname(e) + ": " + e.Message.Cut(0, 120)]); }
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); long most = long.Parse(opt("max") ?? "12"), each = long.Parse(opt("each") ?? "80"); var A = new List<(uint, object?)>(); uint seed = uint.Parse(opt("seed") ?? "7");
        foreach (var z in Json.loads(read(rcpath.in_project($"runs/low/{W[0]}.json"))).As<Lst<Val>>()!) if (z[2].IsInt && (long)z[2] is > 0 and var d && d <= most) { uint h = unchecked(seed * 2654435761u); foreach (char c in (string)z[0]!) h = unchecked((h ^ c) * 16777619u); h ^= h >> 15; A.Add((h, new Lst<Val>([z[0], z[1], each, opt("kinds") ?? ""]))); }
        long all = A.Count; var B = A.OrderBy(x => x.Item1).Select(x => x.Item2).ToList(); if (opt("n") is { } n) B = B.Take(int.Parse(n)).ToList();
        var R = new List<Lst<Val>>(); foreach (var z in Pool.map("scripts.onestep.f", B, game.procs)) if (z.As<Lst<Val>>() is { } o) R.Add(o);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{W[1]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var K = R.Where(o => (string)o[6]! == "" && (long)o[2] > 0).ToList(); print($"{W[0]}: {all} misses of at most {most} rows, {K.Count} asked, texts {K.Sum(o => (long)o[3])}; exact by one step {K.Count(o => (long)o[4] == 0)}, nearer {K.Count(o => (long)o[4] > 0 && (long)o[4] < (long)o[2])}");
        var X = K.Where(o => (long)o[4] == 0).Select(o => o[5].As<Lst<Val>>()!.Select(w => (string)w[0]!).Distinct().ToList()).ToList();
        foreach (var g in X.SelectMany(l => l).GroupBy(k => k).OrderByDescending(g => g.Count()).Take(24)) print($"  {g.Count(),4} {g.Key,-10} only {X.Count(l => l.Count == 1 && l[0] == g.Key)}");
    }
}
