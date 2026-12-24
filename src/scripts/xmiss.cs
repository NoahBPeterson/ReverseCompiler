namespace scripts;

/// <summary>xmiss PROJECT ADDR [opt] [rec=0]: a miss of the reader next to the truth: source, first text, differing rows, and the statements of the
/// first list (opt: the optimized list) where the true source and the first text differ</summary>
public static class xmiss {
    public static Lst<string> stmts(rcil.Fun? f) => f is not null ? new rcil0.Stmts(f).text() : [];
    /// <summary>the instruction list the compiler makes of a text of the reader</summary>
    public static rcil.Fun? ours(string text, Lst<string> flags, long va, string point = "GlobalOptimize:enter") {
        var r = rcil0.capture(rcobj.raised(text, va), flags, point: point);
        return next(r.funcs.Items.Where(q => q.k.Contains("rt_fn") && !q.k.SplitBy("@@")[0].Contains("FUN_")).Select(q => q.v), null) ?? next(r.funcs.Values, null);
    }
    public static void main(Lst<string> argv) {
        var A = argv.Where(x => !x.Contains('=')).ToLst(); string p = A[0]; long a = int64(A[1], 16); string key = A.Contains("opt") ? "opt" : "first";
        var P = rcext.use(p, !argv.Contains("rec=0"))!;
        var x = rcext.info(a)!; print(x.name, x.size, "B", x.kind);
        print(rcext.source(p, a) is var (file, first, last, src) ? $"{file} {first}-{last}\n{src}" : "no source text");
        string t = rcread.start(hex(a)); print("---- first text"); print(t.Cut(t.RIndex("\n", 0, t.Index("rt_fn(")) + 1));
        var r = rcbatch.run([(0, t, a, P.sizes[a])], P.flags)[0]; print("---- rows", rcread.dist(r), (r.err ?? "").Cut(0, 200));
        foreach (var d in r.diff.Cut(0, 12)) print($"   {d.tag} | {"; ".Join(d.G.Select(i => str(i).Cut(0, 70)))} | {"; ".Join(d.O.Select(i => str(i).Cut(0, 70)))}");
        var T = rcext.truth(p, a); print(F("---- truth %s, rows %s %s", T.name, T.rows, T.err));
        var O = ours(t, P.flags, a, "GlobalOptimize:" + (key == "first" ? "enter" : "leave")); Lst<string> L = stmts(key == "first" ? T.first : T.opt), M = stmts(O);
        print($"---- {key} list: true (-) against ours (+)"); print("\n".Join(difflib.unified_diff(L, M, lineterm: "", n: 2).Where(z => !z.StartsWith("---", "+++"))));
    }
}
