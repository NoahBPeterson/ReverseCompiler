using System; using System.Linq; using System.Collections.Generic;
namespace scripts;
/// <summary>judged OUT @LIST FOLDER: the taught allocator (ColorWhy.taught) asked about every text of a folder: wrong decisions with their reasons, or why there is no answer.  On texts whose code is known to be right every wrong decision
/// is a fault of the judge</summary>
public static class judged {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string p = System.IO.Path.Combine(from, a + ".cpp"); if (!System.IO.File.Exists(p)) return null; string t = read(p); var fl = game.flags(a); if (!rcbatch.run([(0L, t, va, size)], fl).TryGet(0L, out var r) || r!.ok != true) { res["left"] = "does not compile"; return res; }
            res["rows"] = r.rows; if (rcplace.misplaced(r) is { } mp) { res["frame"] = (long)mp.wrong; res["places"] = Val.Of(new Lst<object?>(mp.pairs.Where(q => q.ours != q.theirs).Select(q => (object?)$"{q.ours}>{q.theirs}x{q.n}"))); } if (r.rows == 0) { res["left"] = "exact"; return res; } var w = rchidden.ask(t, fl, r.G!, r.O!, 30, true, r.obj, r.name); if (w is null) { res["left"] = "no answer"; return res; } res["left"] = w.left; res["wrong"] = (long)w.wrongs.Count; res["of"] = (long)w.decisions;
            res["why"] = Val.Of(new Lst<object?>(w.wrongs.Select(x => (object?)$"{x.name}|{x.got}|{x.goal}|{x.why.Cut(0, 200)}|{string.Join(",", x.lines.Take(6))}"))); res["no"] = Val.Of(new Lst<Val>(w.wrongs.Select(x => (Val)x.no)));
        } catch (Exception e) when (e is not SystemExit) { res["left"] = "error " + errname(e) + ": " + e.Message.Cut(0, 120); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = read(argv[1].TrimStart('@')).Words().Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[2]); var all = new Lst<Val>();
        foreach (var z in Pool.map("scripts.judged.f", S.Select(x => (object?)new Lst<object?>([x, from])), game.procs)) if (z.As<Obj>() is { } o) all.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(all));
        var G = all.Select(o => o.As<Obj>()!).ToList(); foreach (var g in G.GroupBy(o => o.Has("left") ? $"{o["left"]}" : "?").OrderByDescending(g => g.Count())) print($"{g.Count(),4} {g.Key}"); var A = G.Where(o => o.Has("wrong")).ToList();
        print($"asked {A.Count}: without a wrong decision {A.Count(o => (long)o["wrong"] == 0)}, wrong {A.Sum(o => (long)o["wrong"])} of {A.Sum(o => (long)o["of"])}");
    }
}
