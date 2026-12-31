using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>stuck OUT @LIST FOLDER: why the search over places (rcplace.solve) stops.  Every step is applied alone to the text it ended with: for each place that is still wrong, how many steps take it away, how many new wrong places the best of them makes, and its name.  A place no step takes away lacks a source form;
/// one that a step takes away at the price of others is a matter of the search.  From the bytes alone</summary>
public static class stuck {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); string at = s.text(); var W = new rcplace.Work(va, size, fl, at); W.judge([at]); if (W.known[at] is not { } S) { res["err"] = "no answer"; return res; } res["rows"] = S.rows; res["places"] = (long)S.all; if (S.all == 0) return res;
            var A = new rcrun.Against(va, size, at); var r = rcbatch.run([(0L, at, va, size)], fl)[0L]!; var kind = new Dictionary<string, string>(); foreach (var c in A.cuts(r.obj!, r.name!)!) kind.TryAdd(c.id, (A.starts(c) ? "" : "(follows) ") + A.kind(c));
            var T = rcread.places(s, va, size, fl, W.ask, true, true).DistinctBy(t => t.text).ToList(); W.judge(T.Select(t => t.text)); res["steps"] = (long)T.Count; res["changed"] = (long)T.Count(t => W.known.GetValueOrDefault(t.text) is { } q && q.code != S.code); var L = new Lst<Val>();
            foreach (var (id, n) in S.cuts) {
                int k = 0, best = 1 << 20, gone = 0; string name = ""; var clean = new List<string>(); foreach (var t in T) if (W.known.GetValueOrDefault(t.text) is { } q && q.cuts.GetValueOrDefault(id) < n) { k++; int made = q.cuts.Sum(c => Math.Max(0, c.Value - S.cuts.GetValueOrDefault(c.Key))), g = S.cuts.Sum(c => Math.Max(0, c.Value - q.cuts.GetValueOrDefault(c.Key))); if (made - g < best) (best, gone, name) = (made - g, g, t.name); if (made < g && clean.Count < 40) clean.Add(t.name); }
                L.Add(Val.Of(new Lst<Val> { kind.GetValueOrDefault(id, "?"), (long)n, (long)k, k == 0 ? 0L : (long)best, (long)gone, name, id, string.Join(" ~ ", clean) }));
            }
            res["all"] = Val.Of(L);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); string from = System.IO.Path.GetFullPath(argv[2]); A = A.Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList();
        var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.stuck.f", A.Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(R)); print($"{R.Count} texts");
    }
}
