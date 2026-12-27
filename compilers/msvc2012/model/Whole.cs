namespace model;

/// <summary>GlobalOptimize 1009c270 from its first step to its last: every model works on what the last one left, and the list is compared where the compiler's own routine returns</summary>
public static class GlobalOptimize {
    public const bool chain = true;
    public static void run(Mem m) { ChainToHash.run(m); ChainFromTable.all(m); }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(GoptCleanUp.check(a, b)).Concat(GoptTermFunc.check(a, b));
}
