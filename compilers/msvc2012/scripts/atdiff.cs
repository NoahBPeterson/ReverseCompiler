namespace scripts;

/// <summary>atdiff ADDR [CONTEXT (-1: only the number of different lines per pass)] [SKIP = different lines to pass over] [ROUTINE ..]: known source against its printed text: the first pass of the optimizer behind which the two instruction lists differ (statements without
/// the names of temporaries), and the difference there</summary>
public static class atdiff {
    static readonly Lst<string> PASSES = ["GoptSimpleConstantFoldFunc", "GoptCanonicalize", "GoptSingleUseCopyPropRebuildCandidateList", "GoptReverseCopyProp", "HshInit", "GdfInitFlowGraph",
        "GoptDeadStores", "GoptSingleUseCopyProp", "LurUnroll", "SsaOptimizeEnd", "GoptQuickConstantFoldCompare", "GoptRebuildFlowGraph", "HshBuildTable", "GdfInsertArtificialAssigns",
        "GdfInsertAssertions", "GoptOptimizeBlock", "GoptRemoveAssumes", "GoptRebuildSdsu", "GoptRebuildHashTable", "GdfAvailableExpressions", "GoptOptimizeLoop", "btopt", "GoptLocalCopyPropagation",
        "GoptCleanUp", "GoptTermFunc"];
    public static void main(Lst<string> argv) {
        var d = rcprint.truth_cap(argv[0])!; string text = new rcil2c.Printer(d.F!).text();
        long n = argv.Count > 1 ? int64(argv[1]) : 1; long skip = argv.Count > 2 ? int64(argv[2]) : 0; var P = argv.Count > 3 ? argv.Cut(3) : PASSES;
        var tr = new rctrace.Tracer();
        var pts = P.Where(p => { try { tr.addr(p); return true; } catch (Exception) { return false; } }).Select(p => p + ":leave").ToLst();
        var A = rcil0.capture(d.text, d.flags, seq: pts, span: ("GlobalOptimize", "GlobalOptimize", d.name!), timeout: 600).seq.Where(q => q.Item2 == d.name).ToLst();
        var B = rcil0.capture(text, d.flags, seq: pts, span: ("GlobalOptimize", "GlobalOptimize", "rt_fn"), timeout: 600).seq.Where(q => q.Item2 == "rt_fn").ToLst();
        print("lists", A.Count, B.Count);
        for (int i = 0; i < Math.Min(A.Count, B.Count); i++) {
            var (a, b) = (new rcprint.Canon(A[i].Item3).lines, new rcprint.Canon(B[i].Item3).lines);
            var df = difflib.unified_diff(a, b, "source", "printed", n: n, lineterm: "").ToLst(); long k = df.Count(x => x.StartsWith("+") && !x.StartsWith("+++") || x.StartsWith("-") && !x.StartsWith("---"));
            if (n < 0 || A[i].Item1 != B[i].Item1) { print(i, A[i].Item1, B[i].Item1, "rows", a.Count, b.Count, "different", k); continue; }
            if (k <= skip) continue;
            print("first difference behind", i, A[i].Item1, "|", B[i].Item1, "rows", a.Count, b.Count, " before:", i > 0 ? A[i - 1].Item1 : "-");
            foreach (string x in df) print("  " + x.Cut(0, 200));
            return;
        }
        print("no difference");
    }
}
