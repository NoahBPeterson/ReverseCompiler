namespace model;

/// <summary>The end of dop2_InitialOptsAndSetup 100961b0: from FgSimpleFoldCmps 100b31b0, behind the inliner, to the start of the optimizer</summary>
public static class FrontHalf {
    public static void run(Mem m) {
        FgSimpleFoldCmps.run(m); FlowGraph.build(m); m.line = 0; graphed(m);
    }
    /// <summary>the same from the finished flow graph on (ItfBuildInterference 10052840)</summary>
    internal static void graphed(Mem m) {
        ItfBuildInterference.run(m); m.line = 0; MscRemoveDeadArguments.run(m); FgEliminateTailRecursions.run(m); m.line = 0;
        FlowGraph.reorder(m, false, 15); MscRemoveAcyclicScopeEntryKills.run(m); MdmFlagUnsafeForStackPackParams.run(m); m.line = 0; NColCanon.garbage(m); m.line = 0;
    }
}
/// <summary>the list the optimizer starts with, with all tables of the alias pass</summary>
public static class ListBeforeOptimizer {
    public const long at = 0x100b31b0; public const string until = "GlobalOptimize"; public const bool chain = true;
    public static void run(Mem m) => FrontHalf.run(m);
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.compare(a, b).Concat(InterferenceMap.tables(a, b)).Concat(State.compare(a, b));
}
/// <summary>from the first compared list behind the inliner to the finished bytes</summary>
public static class BytesFromFront {
    public const long at = 0x100b31b0; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true;
    public static void run(Mem m) { FrontHalf.run(m); GlobalOptimize.run(m); Between.behind(m); Between.run(m); ToBytes.from(m, 0); }
    public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b));
}
/// <summary>FgDFOReorderLoopRecogEx 10107f20: blocks in depth-first order, then the loops with the options of the caller (-1 behind the alias sets: loops are turned round here)</summary>
public static class FgDFOReorderLoopRecogEx {
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.loops(a, b);
    public static void run(Mem m) => FlowGraph.reorder(m, m.arg[2] != 0, m.arg[1] != 0 ? 15 : 0);
}
