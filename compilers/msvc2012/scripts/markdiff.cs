namespace scripts;

/// <summary>markdiff OUT @LIST: TEST SET, analysis of letter A.  Functions whose first list (GlobalOptimize:enter) prints the same lines from the known source and from our text printed from that list: for every variable, matched by its canonical name, how many of its leaves carry the union mark (leaf flag 0x40000, RdrSetUnionAccess 100b8920) in each list,
/// and our text's name for it.  Result {addr, size, marks [[canonical name, source, ours, uses, our name]]}</summary>
public static class markdiff {
    const long MARK = 0x40000;
    static Dictionary<string, (int marked, int all)> count(rcil.Fun F, rcprint.Canon c) {
        var D = new Dictionary<string, (int, int)>();
        foreach (var r in F.rows) { if ((r.fl & 1) == 0) continue; foreach (var o in (r.src ?? []).Concat(r.dst ?? [])) { long? s = o.sym ?? o.msym; if (s is not long sv) continue; long k = c.key(sv); if (!c.names.Has(k)) continue; string n = c.names[k]; var (m, a) = D.GetValueOrDefault(n); D[n] = (m + (((o.lfl ?? 0) & MARK) != 0 ? 1 : 0), a + 1); } }
        return D;
    }
    public static object? f(Val H) {
        string a = (string)H[0]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            if (rcfix.truth(a, "first") is not { } d || d["F"].As<rcil.Fun>() is not { } T) { res["err"] = "no true list"; return res; } var fl = d["flags"].As<Lst<string>>()!;
            string text = new rcil2c.Printer(T).text(); var M = rcil0.capture(text, fl.Concat(["/w"]), point: "GlobalOptimize:enter", only: n => n == "rt_fn").funcs.Get("rt_fn"); if (M is null) { res["err"] = "no list of ours"; return res; }
            var ct = new rcprint.Canon(T); var cm = new rcprint.Canon(M); if (!ct.lines.SequenceEqual(cm.lines)) { res["err"] = "lines differ"; return res; }
            var A = count(T, ct); var B = count(M, cm); var our = new Dictionary<string, string>(); foreach (var (k, v) in cm.names.Items) if (M.syms.Has(k)) our.TryAdd(v, M.syms[k].name ?? "");
            res["marks"] = Val.Of(new Lst<Val>(A.Keys.Union(B.Keys).Where(n => A.GetValueOrDefault(n).marked != B.GetValueOrDefault(n).marked).Select(n => Val.Of(new Lst<Val>([Val.Of(n), (Val)(long)A.GetValueOrDefault(n).marked, (Val)(long)B.GetValueOrDefault(n).marked, (Val)(long)Math.Max(A.GetValueOrDefault(n).all, B.GetValueOrDefault(n).all), Val.Of(our.GetValueOrDefault(n, ""))])))));
            res["srcmarked"] = (long)A.Values.Sum(q => q.marked); res["ourmarked"] = (long)B.Values.Sum(q => q.marked);
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.markdiff.f", A.Select(a => (object?)new Lst<Val> { a }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var G = R.Where(o => o.Has("marks")).ToList(); print($"{A.Count} functions, {G.Count} with equal lines; marks differ in {G.Count(o => o["marks"].As<Lst<Val>>()!.Count > 0)}: ours more in {G.Count(o => o["marks"].As<Lst<Val>>()!.Any(q => (long)q[2] > (long)q[1]))}, source more in {G.Count(o => o["marks"].As<Lst<Val>>()!.Any(q => (long)q[1] > (long)q[2]))}; marked leaves source {G.Sum(o => (long)o["srcmarked"])}, ours {G.Sum(o => (long)o["ourmarked"])}");
        foreach (var o in G.Where(o => o["marks"].As<Lst<Val>>()!.Count > 0).Take(12)) print($"   {o["addr"]} {o["size"]} B: {string.Join(", ", o["marks"].As<Lst<Val>>()!.Take(6).Select(q => $"{q[0]}={q[4]} {q[1]}/{q[2]} of {q[3]}"))}");
    }
}
