using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>ordertry OUT @LIST FOLDER [show]: the scheduler (Schedule 100bf7e0) asked backwards for every text of a folder (ADDR.cpp): what stays open per stretch, which of its answers could be written into the text and how many rows each of them leaves.
/// Result runs/low/OUT.json {addr, size, rows, best, open, tries: [name, rows], unwritten: [what, line a, line b]}</summary>
public static class ordertry {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; long va = Convert.ToInt64(a, 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            var fl = game.flags(a); string t = new rcread.Src(read($"{from}/{a}.cpp")).text(); var r = rcbatch.run([((Val)0L, t, va, size)], fl)[0L]; long d = rcread.dist(r); res["rows"] = d; if (d == 0 || r.ok != true) return res;
            var s0 = new rcread.Src(t); var open = rcback.open(t, fl, r, va); res["open"] = Val.Of(new Lst<Val>(open.Select(x => (Val)x)));
            if (rcback.order(t, fl, r, va) is { } S) {
                var U = new Lst<Val>(); foreach (var z in S) foreach (var c in z.any.Concat(z.all).Concat(z.before)) if (rcback.write(s0, c) is null) U.Add(Val.Of(new Lst<Val> { c.what, line(s0, c.a.line), line(s0, c.b.line) })); res["unwritten"] = Val.Of(U);
            }
            var T = rcback.steps(t, fl, va, r); var R = rcbatch.run(new(T.Select((x, i) => ((Val)(long)i, x.text, va, size))), fl); var V = new Lst<Val>(); for (int i = 0; i < T.Count; i++) V.Add(Val.Of(new Lst<Val> { T[i].name, rcread.dist(R[(long)i]) }));
            res["tries"] = Val.Of(V); res["best"] = T.Count == 0 ? d : Math.Min(d, range(T.Count).Min(i => rcread.dist(R[i])));
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    static string line(rcread.Src s, long l) => l - 2 - s.decl.Count is var i && i >= 0 && i < s.body.Count ? $"{i}: {s.body[i]}" : $"line {l}";
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[2]); bool show = argv.Count > 3; var R = new Lst<Val>();
        foreach (var z in Pool.map("scripts.ordertry.f", A.Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs)) if (z.As<Obj>() is { } o) {
            R.Add(Val.Of(o)); if (!show) continue; print($"== {o.Str("addr")} {(long)o["size"]} B rows {(o.Has("rows") ? (long)o["rows"] : -1)} best {(o.Has("best") ? (long)o["best"] : -1)} {(o.Has("err") ? o.Str("err") : "")}");
            foreach (string k in new[] { "open", "unwritten", "tries" }) if (o.Has(k)) foreach (var x in o[k].As<Lst<Val>>()!) print($"   {k}: {Json.dumps(x).Cut(0, 230)}");
        }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(R)); print($"{R.Count} texts");
    }
}
