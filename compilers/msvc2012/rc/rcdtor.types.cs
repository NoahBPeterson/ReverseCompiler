public static partial class rcdtor {
    /// <summary>a region of a function with destructors (rcdtor.Region): state, its statements, where it began</summary>
    // rcdtor: class Region
    public sealed class Region : rcalt.Nd {
        /// <summary>the address was stored (again) in front of this region</summary>
        public bool anew;
        public long k; public Lst<rcalt.Nd> L = []; public string? at;
        public Region(long k, string? at = null) : base("") { this.k = k; this.at = at; }
        public override bool line => false;
        public override bool block => false;
        public override bool Equals(rcalt.Nd? o) => ReferenceEquals(this, o);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    /// <summary>a jump out of the region of state k</summary>
    public sealed class Out : rcalt.Nd {
        public long k;
        public Out(long k) : base("") { this.k = k; }
        public override bool line => false;
        public override bool block => false;
        public override bool Equals(rcalt.Nd? o) => ReferenceEquals(this, o);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    public sealed class Flag : rcalt.Nd {
        public Flag() : base("") { }
        public override bool line => false;
        public override bool block => false;
        public override bool Equals(rcalt.Nd? o) => ReferenceEquals(this, o);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
}
