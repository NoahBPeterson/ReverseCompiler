public static partial class rccmp {
    /// <summary>a comparison (rccmp.compare, compile_and_compare, rcbatch.judge, rctruth.build); ok False: err says why and the rest is missing</summary>
    public sealed class Res {
        public bool? ok; public string? err, name; public long rows, ng, no;
        public Lst<(string tag, Lst<GI> G, Lst<GI> O)> diff = []; public Lst<long> gaddr = [];
        public IL? G, O;
        /// <summary>the object the code was taken from (rcbatch.run; name: the function in it)</summary>
        public rccoff.Obj? obj;
    }
}
