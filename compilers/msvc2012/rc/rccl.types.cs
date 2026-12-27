public static partial class rccl {
    /// <summary>a function of a listing (rccl.parse_listing)</summary>
    public sealed class Func { public Lst<Ins> ins = []; public Dict<string, long> slots = new(), labels = new(); }
    /// <summary>what a run of the compiler gave (rccl.compile_text)</summary>
    public sealed class Res { public long rc; public string? @out, listing; public Dict<string, Func> funcs = new(); public Bytes? obj; }
}
