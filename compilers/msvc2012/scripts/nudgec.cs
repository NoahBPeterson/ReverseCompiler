using model;
namespace scripts;

/// <summary>nudgec OUT @LIST FOLDER [SECONDS] [SAVE]: the moves of the allocator's model written as C++ (rc/rcnudge.cs), compiled and judged: how many wrong registers does the best text have, and does it keep the calculations?  SAVE: folder for the best texts.  From the bytes alone</summary>
public static class nudgec {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1], to = (string)H[3]; double secs = (long)H[2]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string t = new rcread.Src(read($"{from}/{a}.cpp")).text(); var fl = game.flags(a); var r = rcbatch.run([(0L, t, va, size)], fl)[0L]; if (r is not { ok: true } || r.G is null || r.O is null) { res["err"] = "text"; return res; } res["rows"] = r.rows; if (r.rows == 0) return res;
            var clock = System.Diagnostics.Stopwatch.StartNew(); var T = rcnudge.texts(t, fl, r, secs); res["asked"] = clock.Elapsed.TotalSeconds; res["texts"] = (long)T.Count; var R = rcbatch.run(new(T.Select((x, k) => ((Val)(long)k, x.text, va, size)).Append(((Val)(-1L), t, va, size))), fl);
            var L = new List<(string text, rccmp.Res r)> { (t, r) }; foreach (var (k, x) in T.Select((x, k) => ((long)k, x))) if (R.TryGet(k, out var q) && q is { ok: true }) L.Add((x.text, q)); res["good"] = (long)L.Count - 1; var V = rcplace.verdicts(L, fl, () => false); var v0 = V.GetValueOrDefault(t); res["was"] = v0 is null ? -1L : (long)v0.wrong; res["cost0"] = v0?.cost ?? -1.0;
            var N = T.ToDictionary(x => x.text, x => x.name); var A = L.Skip(1).Where(x => V.GetValueOrDefault(x.text) is not null).Select(x => (n: N[x.text], x.text, x.r, v: V[x.text]!)).OrderBy(x => x.r.rows == 0 ? 0 : 1).ThenBy(x => x.v.cost).ToList(); if (A.Count == 0) return res; var b = A[0];
            res["now"] = (long)b.v.wrong; res["cost"] = b.v.cost; res["rows1"] = b.r.rows; res["by"] = b.n; res["min"] = A.Min(x => x.r.rows); res["minby"] = A.OrderBy(x => x.r.rows).First().n; res["less"] = (long)A.Count(x => v0 is not null && x.v.cost < v0.cost - 0.1); res["secs"] = clock.Elapsed.TotalSeconds;
            res["list"] = Val.Of(new Lst<Val>(A.Take(6).Select(x => (Val)$"{x.v.wrong} wrong, cost {x.v.cost:0.00}, {x.r.rows} rows: {x.n}"))); if (to != "") System.IO.File.WriteAllText($"{to}/{a}.cpp", b.text);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); } return res;
    }
    public static void main(Lst<string> argv) {
        string full(string p) => System.IO.Path.GetFullPath(p).Replace('\\', '/'); string from = full(argv[2]), to = argv.Count > 4 ? full(argv[4]) : ""; if (to != "") System.IO.Directory.CreateDirectory(to); long secs = argv.Count > 3 ? int64(argv[3]) : 20; var A = read(argv[1].TrimStart('@')).Words().Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.nudgec.f", A.Select(a => (object?)new Lst<Val> { a, from, secs, to }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(o); print($"{o["addr"]} {o["size"]} B: wrong {o.Get("was")} -> {o.Get("now")}, rows {o.Get("rows")} -> {o.Get("rows1")} (least {o.Get("min")}), {o.Get("good")} of {o.Get("texts")} texts compile, {o.Get("less")} better, {o.Get("secs"):0} s; {o.Get("by")} {o.Get("err")}"); }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o))))); var T = R.Where(o => o.Has("now")).ToList(); print($"{A.Count} texts, {T.Count} with a written move: wrong {T.Sum(o => (long)o["was"]!)} -> {T.Sum(o => Math.Min((long)o["was"]!, (long)o["now"]!))}, none left in {T.Count(o => (long)o["now"]! == 0)}, exact {T.Count(o => (long)o["min"]! == 0)}");
    }
}
