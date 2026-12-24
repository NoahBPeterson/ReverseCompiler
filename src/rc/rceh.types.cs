public static partial class rceh {
    /// <summary>the tables of a function with exception handling (rceh.info); flag, pin and cell are added by rcfn.Fn._states</summary>
    public sealed record Info {
        /// <summary>(state behind the action, address of the action or 0)</summary>
        public Lst<(long to, long act)> states = [];
        /// <summary>(address, state)</summary>
        public Lst<(long va, long st)> ip = [];
        /// <summary>(low, high, highest state of the catch, [(adjectives, type, cell of the object, handler, frame)])</summary>
        public Lst<(long, long, long, Lst<(long, long, long, long, long)>)> tries = [];
        public long help, magic, prolog, frame_reg;
        public Set<long>? flag; public Dict<long, (long, string)>? pin; public Dict<long, (string, long)>? cell;
    }
}
