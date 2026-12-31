namespace scripts;

/// <summary>flowpair ADDR [ctx] [text]: TEST SET tool of the flow agent.  The true first list (GlobalOptimize:enter) of a known function against the first list of our text printed from it, both with
/// their label numbers; only the stretches that differ and hold a label or a jump, with ctx lines of context (default 6).  `text`: the printed text first.</summary>
public static class flowpair {
    static readonly System.Text.RegularExpressions.Regex NUM = new(@"\b(V|G|H|T|L|@)\d+", System.Text.RegularExpressions.RegexOptions.Compiled);
    public static void main(Lst<string> argv) {
        string a = argv[0]; long ctx = argv.Count > 1 && argv[1] != "text" ? int64(argv[1]) : 6; bool text = argv.Contains("text");
        if (rcfix.truth(a, "first") is not { } d || d["F"].As<rcil.Fun>() is not { } T) { print("no true list"); return; }
        var fl = d["flags"].As<Lst<string>>()!;
        string s = new rcil2c.Printer(T).text(); if (text) print(s);
        var M = rcil0.capture(s, fl.Concat(["/w"]), point: "GlobalOptimize:enter", only: n => n == "rt_fn").funcs.Get("rt_fn"); if (M is null) { print("no list of ours"); return; }
        var x = new rcprint.Canon(T).lines; var y = new rcprint.Canon(M).lines; string bare(string l) => NUM.Replace(l.Replace("!", ""), "$1");
        bool jump(string l) => l.EndsWith(':') || l.StartsWith("goto ") || l.Contains(") goto L");
        long n = 0;
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(new Lst<string>(x.Select(bare)), new Lst<string>(y.Select(bare)), autojunk: false).get_opcodes()) {
            if (tag == "equal" || !x.Cut(i1, i2).Concat(y.Cut(j1, j2)).Any(jump)) continue;
            n++; print($"=== {n}: true {i1}..{i2}, ours {j1}..{j2}");
            var A = x.Cut(Math.Max(0, i1 - ctx), Math.Min(x.Count, i2 + ctx)).ToLst(); var B = y.Cut(Math.Max(0, j1 - ctx), Math.Min(y.Count, j2 + ctx)).ToLst();
            long ma = Math.Max(0, i1 - ctx), mb = Math.Max(0, j1 - ctx);
            for (int k = 0; k < Math.Max(A.Count, B.Count); k++) {
                string p = k < A.Count ? ((ma + k >= i1 && ma + k < i2) ? "*" : " ") + A[k].Cut(0, 70) : "", q = k < B.Count ? ((mb + k >= j1 && mb + k < j2) ? "*" : " ") + B[k].Cut(0, 70) : "";
                print(F("%-72s | %s", p, q));
            }
        }
        print($"{n} stretches, true {x.Count} lines, ours {y.Count}");
    }
}
