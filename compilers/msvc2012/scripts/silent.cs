using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>silent OUT @LIST FOLDER HT.json: TEST SET, measurement only.  The texts of a folder whose calculations are right: every step of the search is applied alone and the list in front of the register allocator compared with the one of the known source (tlist of `hidden truth`): how many steps bring the list
/// nearer, although most of them change nothing in the finished code.  Says whether the needed forms are among the steps at all</summary>
public static class silent {
    static readonly System.Text.RegularExpressions.Regex V = new(@"v\d+(\+\d+)?"), S = new(@"\bs-?\d+"), K = new(@"&?k[0-9a-f]+");
    static string gen(string l) => l.StartsWith("18 ") ? "18" : K.Replace(S.Replace(V.Replace(l, "v"), "s"), "k");
    static int apart(List<string> a, Dictionary<string, int> B) { var A = a.GroupBy(gen).ToDictionary(g => g.Key, g => g.Count()); return A.Sum(q => Math.Max(0, q.Value - B.GetValueOrDefault(q.Key))) + B.Sum(q => Math.Max(0, q.Value - A.GetValueOrDefault(q.Key))); }
    /// <summary>the tuples of the known source in front of the register allocator, by shape; and how many a text's list has too many or too few against them</summary>
    internal static Dictionary<string, int>? truth(rctruth.Whole W) => prelist.list(System.IO.File.ReadAllText(W.file), W.flags + ["/w"], W.name)?.Select(gen).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
    internal static int? far(string t, IEnumerable<string> fl, Dictionary<string, int> B) => prelist.list(t, fl, "rt_fn") is { } L ? apart(L, B) : null;
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]); var B = H[2].As<Lst<Val>>()!.Select(x => gen((string)x!)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count()); var clock = System.Diagnostics.Stopwatch.StartNew();
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); string at = s.text(); int d0 = apart(prelist.list(at, fl, "rt_fn")!, B); res["was"] = (long)d0; var W = new rcplace.Work(va, size, fl, at); W.judge([at]); var S0 = W.known[at]!; var T = rcread.places(s, va, size, fl, W.ask, true, false).DistinctBy(t => t.text).ToList(); foreach (var p in T.Chunk(240)) W.judge(p.Select(t => t.text));
            T = T.Where(t => W.known.GetValueOrDefault(t.text) is { } q && q.all <= S0.all).ToList(); var R = new Lst<Val>(); int n = 0; foreach (var t in T.OrderBy(t => t.name, StringComparer.Ordinal).Select((t, i) => (t, i)).OrderBy(q => q.i % 7).Select(q => q.t)) { if (clock.Elapsed.TotalSeconds > 200) break; if (prelist.list(t.text, fl, "rt_fn") is not { } L) continue; n++; R.Add(Val.Of(new Lst<Val> { t.name, (long)apart(L, B), W.known[t.text]!.code == S0.code ? 1L : 0L, W.known[t.text]!.rows })); }
            res["steps"] = (long)T.Count; res["asked"] = (long)n; res["rows"] = S0.rows; res["all"] = Val.Of(R);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        var D = Json.loads(read(argv[3])).As<Lst<Val>>()!.Select(x => x.As<Obj>()!).Where(o => o.Has("tlist")).ToDictionary(o => o.Str("addr")); var A = read(argv[1].TrimStart('@')).Words().Where(D.ContainsKey).ToList(); string from = System.IO.Path.GetFullPath(argv[2]);
        var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.silent.f", A.Select(a => (object?)new Lst<Val> { a, from, D[a]["tlist"] }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(R));
    }
}
