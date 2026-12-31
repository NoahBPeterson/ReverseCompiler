using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>asked OUT @LIST FOLDER: measurement only.  What the models of copies (rc/rccopy2.cs) and of the inliner (rc/rcinl2.cs) propose for the texts of a folder: how many texts, how many of them the other steps of the second level do not
/// offer, and the differing lines of the best one.  Counts only, no text is changed</summary>
public static class asked {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = (long)H[2]; var res = new Obj([("addr", a), ("size", size)]);
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); var W = new rcplace.Work(va, size, fl, s.text()); W.judge([s.text()]); var S0 = W.known[s.text()]!; res["rows"] = S0.rows; if (S0.rows == 0) return res;
            var T = rcplace.asked2(s, va, size, fl); foreach (var k in new[] { "copies", "inliner" }) res[k] = (long)T.Count(t => t.name.StartsWith(k)); if (T.Count == 0) return res;
            var O = rcread.places(s, va, size, fl, W.ask, true, false).Select(t => t.text).ToHashSet(); T = T.Where(t => !O.Contains(t.text)).DistinctBy(t => t.text).ToList(); res["new"] = (long)T.Count;
            W.judge(T.Select(t => t.text)); var B = T.Where(t => W.known.GetValueOrDefault(t.text) is not null).OrderBy(t => W.known[t.text]!.rows).FirstOrDefault(); if (B.text is null) return res; res["best"] = W.known[B.text]!.rows; res["by"] = B.name;
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        string from = System.IO.Path.GetFullPath(argv[2]).Replace('\\', '/'); var A = read(argv[1].TrimStart('@')).Words().Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new Lst<Val>();
        foreach (var z in Pool.map("scripts.asked.f", A.Select(a => (object?)new Lst<Val> { a, from, rctruth.size(a) }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(Val.Of(o)); print(string.Join(" ", o.Select(k => k + "=" + o[k]))); }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(Val.Of(R)));
    }
}
