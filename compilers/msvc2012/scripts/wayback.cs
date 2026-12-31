namespace scripts;

/// <summary>wayback OUT @LIST [FOLDER]: TEST SET, ranking only.  The reader's own text (from the bytes, or ADDR.cpp of a folder) beside the known source at the end of GlobalOptimize: for every statement of the source's optimized list that our text does not end with, the pass that took it away, or "text" when it was never there; and our statements the source has not.
/// Functions with the right bytes are the control: what differs there as well does not matter.  Result {addr, size, rows, lost [[pass, line]], extra [line]}</summary>
public static class wayback {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            if (rcfix.truth(a) is not { } d || !on(d["F"])) { res["err"] = "no source"; return res; } string t = from != "" ? new rcread.Src(read($"{from}/{a}.cpp")).text() : rcread.start(a); var r = rcbatch.run([(0L, t, va, size)], game.flags(a))[0L]; res["rows"] = r is null ? 1 << 20 : rcread.dist(r); if (r is not { ok: true }) { res["err"] = "text"; return res; }
            var X = new List<string>(); var L = rcfix.passes(d, rcname.expand(t), X); res["lost"] = Val.Of(new Lst<Val>(L.Select(q => Val.Of(new Lst<Val>([Val.Of(q.pass), Val.Of(q.line)]))))); res["extra"] = Val.Of(new Lst<Val>(X.Select(x => Val.Of(x))));
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200) + (env("PV_STACK") == "1" ? e.StackTrace : ""); } return res;
    }
    public static void main(Lst<string> argv) {
        string from = argv.Count > 2 ? System.IO.Path.GetFullPath(argv[2]).Replace('\\', '/') : ""; var A = read(argv[1].TrimStart('@')).Words().Where(a => from == "" || System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.wayback.f", A.Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var G = R.Where(o => o.Has("lost")).ToList(); print($"{A.Count} functions, {G.Count} compared, exact {G.Count(o => (long)o["rows"] == 0)}; errors {string.Join("; ", R.Where(o => o.Has("err")).GroupBy(o => o.Str("err").Cut(0, 60)).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Count()} {g.Key}"))}");
        foreach (var g in G.SelectMany(o => o["lost"].As<Lst<Val>>()!.Select(q => (a: o.Str("addr"), p: (string)q[0]))).GroupBy(q => q.p).OrderByDescending(g => g.Select(q => q.a).Distinct().Count())) print($"{g.Select(q => q.a).Distinct().Count(),4} functions {g.Count(),5} lines  {g.Key}");
    }
}
