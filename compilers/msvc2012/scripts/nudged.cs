using model;
namespace scripts;

/// <summary>nudged OUT @LIST FOLDER [SECONDS]: texts whose calculations are right and whose registers are not: how many wrong decisions go when single calculations stand a few places earlier or later in the list in front of the register allocator (ColorWhy.nudge)?  From the bytes alone.  Result {addr, rows, was, now, moves}</summary>
public static class nudged {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; double secs = (long)H[2]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string t = new rcread.Src(read($"{from}/{a}.cpp")).text(); var fl = game.flags(a); var r = rcbatch.run([(0L, t, va, size)], fl)[0L]; if (r is not { ok: true } || r.G is null || r.O is null) { res["err"] = "text"; return res; } res["rows"] = r.rows; if (r.rows == 0) return res;
            if (rchidden.nudge(t, fl, r, secs) is not { } q) { res["err"] = "no answer"; return res; } var (w, n) = q; res["left"] = w.left; res["was"] = (long)n.before; res["now"] = (long)n.after; res["cost"] = w.cost0; res["tried"] = (long)w.tried; res["secs"] = w.spentnudge;
            res["taken"] = Val.Of(new Lst<Val>(n.taken.Select(x => (Val)$"line {x.line} {(x.up ? "in front of" : "behind")} {x.other}: {x.wrong} wrong, cost {x.cost:0.00}"))); res["single"] = (long)w.nudges.Count; res["best"] = w.nudges.Count == 0 ? (long)n.before : (long)w.nudges.Min(x => x.wrong);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); } return res;
    }
    public static void main(Lst<string> argv) {
        string from = System.IO.Path.GetFullPath(argv[2]).Replace('\\', '/'); long secs = argv.Count > 3 ? int64(argv[3]) : 60; var A = read(argv[1].TrimStart('@')).Words().Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.nudged.f", A.Select(a => (object?)new Lst<Val> { a, from, secs }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(o); print($"{o["addr"]} {o["size"]} B rows {o.Get("rows")}: wrong {o.Get("was")} -> {o.Get("now")} (one move {o.Get("best")}), cost {o.Get("cost"):0.00}, {o.Get("tried")} moves in {o.Get("secs"):0} s {o.Get("err")} {(o.Has("taken") ? string.Join(" ; ", o["taken"].As<Lst<Val>>()!) : "")}"); }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o))))); var T = R.Where(o => o.Has("was") && (long)o["was"]! > 0).ToList(); print($"{A.Count} texts, {T.Count} with a wrong decision: {T.Sum(o => (long)o["was"]!)} -> {T.Sum(o => (long)o["now"]!)}, none left in {T.Count(o => (long)o["now"]! == 0)}");
    }
}
