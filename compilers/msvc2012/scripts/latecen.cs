namespace scripts;

/// <summary>latecen @LIST.json|ADDR.. [out=NAME]: which flow routines of the compiler change something in the target
/// function when its TRUE source is compiled (routine: calls that returned non-zero).
/// One traced compile per text; writes runs/low/NAME.jsonl</summary>
public static class latecen {
    static readonly Lst<string> R = ("FgTryHeadMerge FgTryTailMerge FgTryCommonTailMerge FgTryCommonHeadMerge FgCrossJumpRemove FgCompareMerge FgTryLoopInversion " +
        "FgRemoveRedundantJcc FgFixJccToJcc FgAdjustJumpToExitGoto FgFixInvertedBranches FgDoHeadMerge FgCanMoveCode FgTryEpilogMerge " +
        "FgCheckConditionalInversion FgBlockHasOnlyFlow FgRemoveChainCondUncondBranches FgOptimizeLabelBranch FgInvertConditional " +
        "FgJumpInvert FgTailMergeWithoutCheck FgConvertTailRecursionToLoop").Words();

    /// <summary>function -> routine -> calls that returned non-zero</summary>
    public static Dict<string, Counter<string>> census(string text, Lst<string> flags) {
        var t = new rctrace.Tracer(); var il = new rcil.IL(t); var C = new Dict<string, Counter<string>>(() => new());
        Action<rctrace.Tracer, rctrace.Ctx, Val> mk(string n) => (t, c, saved) => {
            string nm;
            try { nm = t.cstr(t.u32(t.u32(il.func()) + 4), 400); } catch (MemoryError) { return; }
            C[nm][n] += (n == "FgCanRemoveLabel" ? c.eax & 0xff : c.eax) != 0 ? 1 : 0;
        };
        foreach (var n in R) t.on(n, leave: mk(n));
        t.run(text, flags);
        return C;
    }
    public static void main(Lst<string> argv) {
        var o = dict(argv.Where(a => a.Contains('=')).Select(a => a.SplitBy("=", 1)).Select(a => (a[0], a[1])));
        var A = regcen.addresses(argv);
        using var file = writer(rcpath.in_project($"runs/low/{o.Get("out", "latecen")}.jsonl"), more: true);
        foreach (var a in A) {
            Obj r;
            try {
                var q = rcprint.truth_cap(a) ?? throw new TypeError("'NoneType' object is not subscriptable");
                var C = census(q.text, q.flags);
                r = new() { { "addr", a }, { "all", Val.Of(new Obj(C.Items.Select(x => (x.k, Val.Of(new Obj(x.v.Items.Where(y => y.v != 0).Select(y => (y.k, (Val)y.v)))))))) }, { "name", q.name } };
            }
            catch (Exception e) { r = new() { { "addr", a }, { "err", $"{errname(e)}: {e.Message.Cut(0, 120)}" } }; }
            file.WriteLine(Json.dumps(r)); file.Flush();
            if (A.Count < 9) print(Json.dumps(r).Cut(0, 900));
        }
    }
}
