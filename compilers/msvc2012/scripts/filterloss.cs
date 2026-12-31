using System; using System.Linq; using System.Collections.Generic;
namespace scripts;
/// <summary>filterloss OUT @LIST FOLDER: level 1 asks only the steps at the places of the wrong calculations (rcread.places).  Here every step there is gets judged on the text of FOLDER, and the ones that take wrong calculations away are compared with the ones level 1 would have asked: what the choice of steps loses</summary>
public static class filterloss {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string p = System.IO.Path.Combine(from, a + ".cpp"); if (!System.IO.File.Exists(p)) return null; var s = new rcread.Src(read(p)); string t = s.text(); var fl = game.flags(a); var W = new rcplace.Work(va, size, fl, t); W.judge([t]); if (W.known[t] is not { } S) { res["err"] = "no judgement"; return res; }
            res["all"] = (long)S.all; res["rows"] = S.rows; if (S.all == 0) return res; var F = rcread.places(s, va, size, fl, W.ask).Select(q => q.text).ToHashSet(); var A = rcread.places(s, va, size, fl, W.ask, true).DistinctBy(q => q.text).ToList(); res["offered"] = (long)F.Count; res["steps"] = (long)A.Count;
            W.judge(A.Select(q => q.text)); var G = A.Where(q => W.known.GetValueOrDefault(q.text) is { } k && k.all < S.all).OrderBy(q => W.known[q.text]!.all).ThenBy(q => W.known[q.text]!.rows).ToList(); res["better"] = (long)G.Count; res["missed"] = (long)G.Count(q => !F.Contains(q.text));
            res["best"] = Val.Of(new Lst<object?>(G.Take(6).Select(q => (object?)$"{(F.Contains(q.text) ? "offered" : "MISSED ")} {S.all} -> {W.known[q.text]!.all} rows {W.known[q.text]!.rows}: {q.name.Cut(0, 90)}")));
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 120); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = read(argv[1].TrimStart('@')).Words().Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[2]); var all = new Lst<Val>();
        foreach (var z in Pool.map("scripts.filterloss.f", S.Select(x => (object?)new Lst<object?>([x, from])), game.procs)) if (z.As<Obj>() is { } o) { all.Add(Val.Of(o)); print($"{o.Str("addr")} {o["size"]} B: {(o.Has("err") ? o["err"] : $"{o["all"]} wrong; {(o.Has("steps") ? $"{o["steps"]} steps, {o["offered"]} offered; better {o["better"]}, of these not offered {o["missed"]}" : "")}")}"); if (o.Has("best")) foreach (var b in o["best"].As<Lst<Val>>()!) print("    " + b); }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(all));
    }
}
