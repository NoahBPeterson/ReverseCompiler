namespace scripts;

/// <summary>backproof FOLDER SAMPLE..: the texts the way back printed (`BACK_TEXT=FOLDER rc prove BytesToCText SAMPLE.. deep=1`, also FullToCText, ListToCText) are
/// compiled with the real compiler and compared with the bytes of the function they came from. out=NAME writes runs/low/NAME.json, show=N prints N of each kind.
/// A folder named `control` is filled here with the texts printed from the compiler's own first list: the check of the check.</summary>
public static class backproof {
    public static Obj f(Val a) {
        var q = a.As<Lst<Val>>()!; string to = (string)q[0], addr = (string)q[1]; var res = new Obj([("addr", addr)]);
        try {
            var d = rcprint.truth_cap(addr); if (d?.name is null) { res["is"] = "no source"; return res; }
            if (!d.coded) { (d.code, _) = rcprint.objcode(d.text, d.flags, d.name); d.coded = true; }
            res["size"] = d.ins?.Count ?? 0; string at = System.IO.Path.Combine(to, model.BackProof.file(d.name));
            if (System.IO.Path.GetFileName(to) == "control") { try { System.IO.File.WriteAllText(at + ".cpp", new rcil2c.Printer(d.F!).text()); } catch (Exception e) { System.IO.File.WriteAllText(at + ".err", e.Message); } }
            if (!System.IO.File.Exists(at + ".cpp")) { res["is"] = "no text"; res["why"] = System.IO.File.Exists(at + ".err") ? System.IO.File.ReadAllText(at + ".err").Cut(0, 160) : "nothing written"; return res; }
            var (code, said) = rcprint.objcode(System.IO.File.ReadAllText(at + ".cpp"), d.flags, "rt_fn");
            if (code is null) { res["is"] = "does not compile"; res["why"] = ((said ?? "").Lines().Where(x => x.Contains("error")).FirstOrDefault() ?? (said ?? "").Cut(0, 160)).Cut(-160); return res; }
            bool same = rcprint.same_code(d.code, code); res["is"] = same ? "same bytes" : "other bytes";
            if (!same) res["rows"] = apart(rcprint.dis(d.code!), rcprint.dis(code));
        } catch (Exception e) { res["is"] = "fault of the check"; res["why"] = e.Message.Cut(0, 160); }
        return res;
    }

    /// <summary>lines of either side that stand on one side only (a multiset difference, the order does not count)</summary>
    static long apart(Lst<string> x, Lst<string> y) { var n = new Dictionary<string, int>(); foreach (var l in x) n[l] = n.GetValueOrDefault(l) + 1; foreach (var l in y) n[l] = n.GetValueOrDefault(l) - 1; return n.Values.Sum(v => (long)Math.Abs(v)); }

    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); string to = System.IO.Path.GetFullPath(W[0]); int show = int.Parse(opt("show") ?? "0");
        var S = W.Skip(1).SelectMany(n => rcprint.sample(n)).Distinct().ToList(); var all = new List<Obj>();
        foreach (var r in Pool.map("scripts.backproof.f", S.Select(a => (object?)new Lst<Val>([to, a])), scripts.game.procs)) if (r.As<Obj>() is { } o) all.Add(o);
        var had = all.Where(o => o.Str("is") != "no source").ToList();
        print($"{had.Count} functions with a source; " + string.Join(", ", had.GroupBy(o => o.Str("is")).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
        foreach (var g in had.Where(o => o.Str("is") != "same bytes").GroupBy(o => o.Str("is"))) foreach (var o in g.Take(show)) print($"  {o.Str("addr")} {g.Key}: {(o.Has("why") ? o.Str("why") : o.Has("rows") ? $"{o["rows"]} rows apart" : "")}");
        if (opt("out") is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
