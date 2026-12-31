namespace scripts;

/// <summary>kindlist OUT @LIST FOLDER [SECONDS]: TEST SET, ranking only.  Every step the search has, applied alone to texts whose calculations are right: does the list in front of the register allocator (NColor 10066390) come nearer to the known source's, and what do the lines say?  By kind of step: how many lead to the source, how many away from it.
/// It tells which decisions the finished code leaves open most often (a step that changes the list and no byte), and in which order they are worth asking.  Result {addr, size, was, steps [[kind, name, distance, lines]]}</summary>
public static class kindlist {
    static readonly System.Text.RegularExpressions.Regex NUMS = new(@"\b[av]\d+[\w.]*|0x\w+|-?\b\d+(?:u?i64|u)?\b|FUN_\w+|DAT_\w+", System.Text.RegularExpressions.RegexOptions.Compiled);
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; double secs = (long)H[2]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]); var clock = System.Diagnostics.Stopwatch.StartNew();
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); if (rctruth.whole(a) is not { } T0 || silent.truth(T0) is not { } B) { res["err"] = "no source"; return res; } string at = s.text(); var W = new rcplace.Work(va, size, fl, at); W.judge([at]); if (W.known[at] is not { } S) { res["err"] = "text"; return res; }
            if (silent.far(at, fl, B) is not { } d) { res["err"] = "no list"; return res; } res["was"] = (long)d; res["rows"] = S.rows; res["all"] = (long)S.all; var K = new Dictionary<string, string>(); foreach (var (kind, name, _) in rcread.alternatives(s).Concat(rcvars.alternatives(s))) K.TryAdd(name, kind);
            var T = rcread.places(s, va, size, fl, W.ask, true, false).DistinctBy(t => t.text).ToList(); foreach (var part in T.Chunk(240)) W.judge(part.Select(t => t.text)); var o = new Lst<Val>(); long left = 0;
            foreach (var t in T.Select((t, i) => (t, i)).OrderBy(q => q.i % 13).Select(q => q.t)) {
                if (W.known.GetValueOrDefault(t.text) is not { } q || q.all > S.all) continue; if (clock.Elapsed.TotalSeconds > secs) { left++; continue; } if (silent.far(t.text, fl, B) is not { } e) continue; o.Add(Val.Of(new Lst<Val>([Val.Of(K.GetValueOrDefault(t.name) ?? t.name.Split(' ')[0]), Val.Of(t.name.Cut(0, 120)), (Val)(long)e, (Val)q.rows])));
            }
            res["steps"] = Val.Of(o); res["left"] = left; res["secs"] = (long)clock.Elapsed.TotalSeconds;
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        string from = System.IO.Path.GetFullPath(argv[2]).Replace('\\', '/'); long secs = argv.Count > 3 ? int64(argv[3]) : 60; var A = read(argv[1].TrimStart('@')).Words().Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.kindlist.f", A.Select(a => (object?)new Lst<Val> { a, from, secs }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var G = R.Where(o => o.Has("steps")).ToList(); var L = G.SelectMany(o => o["steps"].As<Lst<Val>>()!.Select(q => (a: o.Str("addr"), kind: (string)q[0], name: (string)q[1], gain: (long)o["was"] - (long)q[2], same: (long)q[3] == (long)o["rows"]))).ToList();
        print($"{A.Count} texts, {G.Count} asked, {L.Count} steps, {G.Sum(o => (long)o["left"])} not asked for time; steps that lead to the source {L.Count(q => q.gain > 0)}, of these without any other line {L.Count(q => q.gain > 0 && q.same)}; away from it {L.Count(q => q.gain < 0)}"); print("texts with a nearer one | nearer | further | same | gain sum of the best per text | kind");
        foreach (var g in L.GroupBy(q => q.kind).OrderByDescending(g => g.Where(q => q.gain > 0).Select(q => q.a).Distinct().Count())) print($"{g.Where(q => q.gain > 0).Select(q => q.a).Distinct().Count(),4} {g.Count(q => q.gain > 0),5} {g.Count(q => q.gain < 0),5} {g.Count(q => q.gain == 0),5} {g.GroupBy(q => q.a).Sum(h => Math.Max(0, h.Max(q => q.gain))),5}  {g.Key}  e.g. {NUMS.Replace(g.OrderByDescending(q => q.gain).First().name, "#").Cut(0, 70)}");
    }
}
