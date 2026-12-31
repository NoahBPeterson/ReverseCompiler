namespace scripts;
using model;

/// <summary>colorcause OUT @LIST FOLDER [SECONDS]: the texts of a folder (ADDR.cpp): which single hidden property of the list in front of the register allocator gives the registers of the machine code (ColorWhy.cause)?  A question from the bytes alone</summary>
public static class colorcause {
    public static object? f(Val H) {
        string a = (string)H[0], file = (string)H[1]; double secs = (long)H[2]; long va = Convert.ToInt64(a[2..], 16); var res = new Obj([("addr", a)]);
        try {
            string t = read(file); var fl = game.flags(a); var r = rccmp.compile_and_compare(t, fl, va, rctruth.size(a), "rt_fn"); if (r.ok != true) { res["err"] = "text"; return res; } res["rows"] = r.rows; if (r.rows == 0) return res;
            var w = rcobjs.cause(t, fl, r.G!, r.O!, secs); if (w is null) { res["err"] = "no answer"; return res; } res["left"] = w.left; res["wrong"] = w.wrong; res["was"] = w.was; res["full"] = w.full; res["tried"] = w.tried; res["badly"] = Val.Of(new Lst<Val>(w.badly.Select(x => Val.Of(x)))); res["secs"] = (long)w.spent;
            res["causes"] = Val.Of(new Lst<Val>(w.causes.OrderBy(c => c.wrong).ThenByDescending(c => c.weight).Take(400).Select(c => Val.Of(new Lst<Val> { c.kind, c.what, (long)c.weight, (long)c.wrong }))));
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); long secs = argv.Count > 3 ? long.Parse(argv[3]) : 60; var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.colorcause.f", A.Where(a => System.IO.File.Exists($"{argv[2]}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, System.IO.Path.GetFullPath($"{argv[2]}/{a}.cpp"), secs }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o))))); print($"{R.Count} texts asked");
    }
}
