using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>second OUT @LIST FOLDER: reach of the steps of rcplace.second (a value that has several registers in the program becomes several variables) over a list of texts: in how many functions there is such a step, in how many one of them makes the taught allocator better, and what the best one brings.  From the bytes
/// alone; every step is tried by itself, nothing is kept</summary>
public static class second {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]); var clock = System.Diagnostics.Stopwatch.StartNew();
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); string at = s.text(); var r0 = rcbatch.run([(0L, at, va, size)], fl)[0L]; if (r0 is not { ok: true }) { res["err"] = "text"; return res; } res["rows"] = r0.rows;
            if (rcplace.verdict(at, fl, r0) is not { } V) { res["err"] = "no verdict"; return res; } res["wrong"] = (long)V.wrong; var T = rcplace.second(s, va, size, fl).DistinctBy(t => t.text).ToList(); res["steps"] = (long)T.Count; if (T.Count == 0) return res;
            var R = rcbatch.run(new(T.Select((t, i) => ((Val)(long)i, t.text, va, size))), fl); var L = new Lst<Val>(); int better = 0; for (int i = 0; i < T.Count && clock.Elapsed.TotalSeconds < 45; i++) { if (R.TryGet((long)i, out var r) && r is { ok: true } && rcplace.verdict(T[i].text, fl, r) is { } v) { L.Add(Val.Of(new Lst<Val> { T[i].name, (long)v.wrong, r.rows, (long)Math.Round(1000 * (v.cost - V.cost)) })); if (v.cost < V.cost - 1e-9) better++; } else L.Add(Val.Of(new Lst<Val> { T[i].name, -1L, 0L, 0L })); }
            res["better"] = (long)better; res["all"] = Val.Of(L);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); string from = System.IO.Path.GetFullPath(argv[2]); A = A.Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList();
        var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.second.f", A.Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(R));
        var O = R.Select(x => x.As<Obj>()!).ToList(); long n(Obj o, string k) => o.Has(k) ? (long)o[k] : 0; print($"{O.Count} texts, no verdict {O.Count(o => o.Has("err"))}; with such a step {O.Count(o => n(o, "steps") > 0)} ({O.Sum(o => n(o, "steps"))} steps); one makes it better in {O.Count(o => n(o, "better") > 0)} ({O.Sum(o => n(o, "better"))} steps)");
    }
}
