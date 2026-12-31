namespace scripts;

/// <summary>flowdiff OUT @LIST: TEST SET, analysis of letter A (the printer as the inverse of the reader's flow, ch02 02.4 / Q1).  First lists (GlobalOptimize:enter) of the known source and of our text printed from it: every differing stretch that holds a label or a jump, with three lines of context on each side, labels numbered by first appearance.  Result {addr, size, parts [[true lines, our lines]]}</summary>
public static class flowdiff {
    static readonly System.Text.RegularExpressions.Regex NUM = new(@"\b(V|G|H|T|L|@)\d+", System.Text.RegularExpressions.RegexOptions.Compiled);
    public static object? f(Val H) {
        string a = (string)H[0]; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            if (rcfix.truth(a, "first") is not { } d || d["F"].As<rcil.Fun>() is not { } T) { res["err"] = "no true list"; return res; } var fl = d["flags"].As<Lst<string>>()!;
            string text = new rcil2c.Printer(T).text(); var M = rcil0.capture(text, fl.Concat(["/w"]), point: "GlobalOptimize:enter", only: n => n == "rt_fn").funcs.Get("rt_fn"); if (M is null) { res["err"] = "no list of ours"; return res; }
            var x = new rcprint.Canon(T).lines; var y = new rcprint.Canon(M).lines; string bare(string l) => NUM.Replace(l.Replace("!", ""), "$1");
            var P = new Lst<Val>(); bool jump(string l) => l.EndsWith(':') || l.StartsWith("goto ") || l.Contains(") goto L");
            foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(new Lst<string>(x.Select(bare)), new Lst<string>(y.Select(bare)), autojunk: false).get_opcodes()) {
                if (tag == "equal" || !x.Cut(i1, i2).Concat(y.Cut(j1, j2)).Any(jump)) continue;
                P.Add(Val.Of(new Lst<Val> { Val.Of(new Lst<Val>(x.Cut(Math.Max(0, i1 - 3), Math.Min(x.Count, i2 + 3)).Select(l => (Val)bare(l).Cut(0, 120)))), Val.Of(new Lst<Val>(y.Cut(Math.Max(0, j1 - 3), Math.Min(y.Count, j2 + 3)).Select(l => (Val)bare(l).Cut(0, 120)))) }));
            }
            res["parts"] = Val.Of(P);
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().ToList(); var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.flowdiff.f", A.Select(a => (object?)new Lst<Val> { a }).ToList(), game.procs)) if (z.As<Obj>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        print($"{A.Count} functions, {R.Count(o => o.Has("parts") && o["parts"].As<Lst<Val>>()!.Count > 0)} with flow differences, {R.Sum(o => o.Has("parts") ? o["parts"].As<Lst<Val>>()!.Count : 0)} stretches");
    }
}
