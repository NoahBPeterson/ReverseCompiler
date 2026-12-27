namespace model;

/// <summary>From the front end's stream to the start of the optimizer: RdrReadProc, the end of dop2_GetInitialTuples 10094940 and dop2_InitialOptsAndSetup 100961b0,
/// each step on the list the model's own step before it has made</summary>
public static class StreamHalf {
    /// <summary>the arguments are those of RdrGetTuples 10129be0</summary>
    public static void read(Mem m) {
        long func = m.arg[1], head = m.arg[3];
        RdrFromStream.run(m);
        // the one block of the new function ends with the last tuple read
        var end = m.tu(head); while (!end.next.no) end = end.next;
        m.w32(m.u32(m.u32(func + 8) + 4) + 0x20, end.p); m.line = 0;
    }
    /// <summary>until in front of the inliner: MscRVOProcessFunc .. canon of the exception marks</summary>
    public static void ready(Mem m, long func) {
        m.w32(m.tls + 0xdccc, func); m.w32(m.tls + 0xf704, m.u32(func + 0x18)); m.w32(m.tls + 0xdb28, 0);
        m.arg[0] = func; SetupToInline.run(m); m.line = 0;
        if ((m.u8(m.T(0x850) + 0x396) & 1) != 0 && (m.u8(func + 0xe4) & 2) != 0) {
            GSShadowPtrParams.GSOpt(m, func, false);
        }
        if ((m.u32(m.u32(func) + 0x20) & 0x400000) != 0) {
            m.w32(m.tls + 0xf5f4, 0);
        }
    }
    /// <summary>the inliner and what follows it, until in front of FgSimpleFoldCmps</summary>
    public static void joined(Mem m, long func) {
        m.arg[0] = func; Inline.run(m); m.line = 0;
        if (m.T(0xdcf4) != 0) m.on(func, () => FlowGraph.one(m));
        m.arg[2] = func; SetupAfterInline.run(m); m.line = 0;
    }
    public static void run(Mem m) { long func = m.arg[1]; read(m); ready(m, func); joined(m, func); }
    /// <summary>the function's symbol; the reader is also called for the bodies the inliner takes in (T+0xdd30), those are no functions of their own</summary>
    public static long whose(Mem m) => m.T(0xdd30) == 0 && m.arg[3] != 0 && m.arg[5] != 0 ? m.u32(m.arg[1]) : 0;
}
/// <summary>the symbols by their numbers: later passes go through them in this order</summary>
public static class SymbolTable {
    public static IEnumerable<string> compare(Mem a, Mem b) {
        static Dictionary<long, string> all(Mem m) { var d = new Dictionary<long, string>(); foreach (var v in m.symbols()) d[v.id] = v.cls is 0 or 0x10 ? "none" : v.@base.no ? $"class {v.cls} alone" : $"class {v.cls} type {v.type:x} size {v.size} al {v.align}" + (v.@base == v ? "" : $" in {v.@base.id}+{v.off - v.@base.off}") + $" bits {v.b9:x} {v.ba:x} {v.bb:x}" + (v.cls == 3 ? (v.def.no ? " var" : " reg") : ""); return d; }
        var x = all(a); var y = all(b); foreach (long n in x.Keys.Union(y.Keys).Order()) { string p = x.GetValueOrDefault(n, "none"), q = y.GetValueOrDefault(n, "none"); if (p != q) yield return $"symbol {n}: model {p}, real {q}"; }
    }
}
/// <summary>the list in front of the inliner, from the stream</summary>
public static class InlineFromStream {
    public const long at = 0x10129be0; public const string until = "Inline"; public const bool chain = true;
    public static long who(Mem m) => StreamHalf.whose(m);
    public static long over(Mem m) => m.arg[3];
    public static void run(Mem m) { long func = m.arg[1]; StreamHalf.read(m); StreamHalf.ready(m, func); m.func = func; }
    public static IEnumerable<string> check(Mem a, Mem b) => SymbolTable.compare(a, b);
}
/// <summary>the list behind the inliner, from the stream</summary>
public static class FoldFromStream {
    public const long at = 0x10129be0; public const string until = "FgSimpleFoldCmps"; public const bool chain = true;
    public static long who(Mem m) => StreamHalf.whose(m);
    public static long over(Mem m) => m.arg[3];
    public static void run(Mem m) { long func = m.arg[1]; StreamHalf.run(m); m.func = func; }
    public static IEnumerable<string> check(Mem a, Mem b) => SymbolTable.compare(a, b);
}
/// <summary>the finished bytes and tables, from the stream</summary>
public static class BytesFromStream {
    public const long at = 0x10129be0; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true;
    public static long who(Mem m) => StreamHalf.whose(m);
    public static long over(Mem m) => m.arg[3];
    public static void run(Mem m) { long func = m.arg[1]; StreamHalf.run(m); m.func = func; m.arg[0] = func; BytesFromFront.run(m); }
    public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b));
}
/// <summary>the list the optimizer starts with and all tables of the alias pass, from the stream</summary>
public static class OptimizerFromStream {
    public const long at = 0x10129be0; public const string until = "GlobalOptimize"; public const bool chain = true;
    public static long who(Mem m) => StreamHalf.whose(m);
    public static long over(Mem m) => m.arg[3];
    public static void run(Mem m) { long func = m.arg[1]; StreamHalf.run(m); m.func = func; FrontHalf.run(m); }
    public static IEnumerable<string> check(Mem a, Mem b) => ListBeforeOptimizer.check(a, b);
}
