namespace scripts;

/// <summary>symdiff OUT @LIST: TEST SET, analysis of letter A.  For functions whose first list (GlobalOptimize:enter) prints the same lines from the known source and from our text printed from that list (rcil2c.Printer of the true first list), and whose code still differs: the symbol records of both lists side by side, matched by the
/// order in which the canonical lines name them.  Counts which fields and which bytes of the front end's record differ (kind, a name or none, size, class, flags), by functions.  Result {addr, size, diffs [[name, field, true, ours]]}</summary>
public static class symdiff {
    static readonly string[] FIELDS = ["kind", "size", "cls", "tsize", "f9", "f31", "fl", "lt", "deflink", "vow", "off"];
    static object? get(rcil.Sym s, string f) => f switch { "kind" => s.kind, "size" => s.size, "cls" => s.cls, "tsize" => s.tsize, "f9" => s.f9, "f31" => s.f31, "fl" => s.fl, "lt" => s.lt, "deflink" => s.deflink, "vow" => s.vow, "off" => s.off, _ => null };
    public static object? f(Val H) {
        string a = (string)H[0]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            if (rcfix.truth(a, "first") is not { } d || d["F"].As<rcil.Fun>() is not { } T) { res["err"] = "no true list"; return res; } var fl = d["flags"].As<Lst<string>>()!;
            string text = rctu.known(new rcil2c.Printer(T).text(), int64(a, 16)); /* RC_KNOWN: callees of the same file in front (rctu) */ var M = rcil0.capture(text, fl.Concat(["/w"]), point: "GlobalOptimize:enter", only: n => n == "rt_fn").funcs.Get("rt_fn"); if (M is null) { res["err"] = "no list of ours"; return res; }
            var ct = new rcprint.Canon(T); var cm = new rcprint.Canon(M); if (!ct.lines.SequenceEqual(cm.lines)) { res["err"] = "lines differ"; return res; }
            var bt = new Dictionary<string, long>(); foreach (var (k, v) in ct.names.Items) bt.TryAdd(v, k); var bm = new Dictionary<string, long>(); foreach (var (k, v) in cm.names.Items) bm.TryAdd(v, k); var D = new Lst<Val>();
            foreach (var (nm, kt) in bt) {
                if (!bm.TryGetValue(nm, out long km) || !T.syms.Has(kt) || !M.syms.Has(km)) continue; var x = T.syms[kt]; var y = M.syms[km];
                foreach (string f0 in FIELDS) { var p = get(x, f0); var q = get(y, f0); if (!Equals(p, q)) D.Add(Val.Of(new Lst<Val>([Val.Of(nm), Val.Of(f0), Val.Of($"{p}"), Val.Of($"{q}")]))); }
                if (string.IsNullOrEmpty(x.name) != string.IsNullOrEmpty(y.name) || (x.name ?? "").StartsWith('$') != (y.name ?? "").StartsWith('$')) D.Add(Val.Of(new Lst<Val>([Val.Of(nm), Val.Of("named"), Val.Of(x.name ?? ""), Val.Of(y.name ?? "")])));
                if (x.hex is { } hx && y.hex is { } hy) for (int i = 0; i + 1 < Math.Min(hx.Length, hy.Length); i += 2) if (hx.Substring(i, 2) != hy.Substring(i, 2) && i / 2 is not (>= 0 and < 8)) D.Add(Val.Of(new Lst<Val>([Val.Of(nm), Val.Of($"+0x{i / 2:x}"), Val.Of(hx.Substring(i, 2)), Val.Of(hy.Substring(i, 2))])));
            }
            res["diffs"] = Val.Of(D); res["syms"] = (long)bt.Count;
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.symdiff.f", A.Select(a => (object?)new Lst<Val> { a }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var G = R.Where(o => o.Has("diffs")).ToList(); print($"{A.Count} functions, {G.Count} with equal lines, {G.Count(o => o["diffs"].As<Lst<Val>>()!.Count == 0)} of them without a difference in the records; errors {string.Join("; ", R.Where(o => o.Has("err")).GroupBy(o => o.Str("err").Cut(0, 50)).Select(g => $"{g.Count()} {g.Key}"))}");
        foreach (var g in G.SelectMany(o => o["diffs"].As<Lst<Val>>()!.Select(q => (a: o.Str("addr"), f: (string)q[1], v: $"{q[2]} -> {q[3]}"))).GroupBy(q => q.f).OrderByDescending(g => g.Select(q => q.a).Distinct().Count()).Take(30))
            print($"{g.Select(q => q.a).Distinct().Count(),4} functions {g.Count(),5} symbols  {g.Key}: {string.Join(", ", g.GroupBy(q => q.v).OrderByDescending(h => h.Count()).Take(4).Select(h => $"{h.Key} ({h.Count()})"))}");
    }
}
