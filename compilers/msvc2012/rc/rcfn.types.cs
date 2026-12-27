public static partial class rcfn {
    /// <summary>a jump table (rcfn.Fn._switches)</summary>
    public sealed record Switch {
        public long jmp, at, table; public string reg = null!;
        public long? N, @default, guard, bytes;
        public Lst<long> ins = [], targets = [];
    }
}
