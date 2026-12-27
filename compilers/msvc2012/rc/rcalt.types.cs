/// <summary>the statement tree of a printed text (rcalt: tree); shared by rcloop, rccall, rcways, rcjoin, rcscope, rcobj, rcdtor</summary>
public static partial class rcalt {
    /// <summary>a node: a line, or a block [head line, body, else body or None, last line] (n[0] h, n[1] b, n[2] e, n[3] z in Python; isinstance(n, str) is n.line).
    /// `==` compares the content as Python does, `is` is ReferenceEquals.  rcdtor derives Region, Out and Flag from it: neither line nor block</summary>
    public class Nd : IEquatable<Nd>, IRepr {
        /// <summary>the line, or the head line of the block</summary>
        public string h;
        public Lst<Nd>? b, e; public string? z;
        public Nd(string line) { h = line; }
        public Nd(string h, Lst<Nd> b, Lst<Nd>? e, string z) { this.h = h; this.b = b; this.e = e; this.z = z; }
        public static implicit operator Nd(string s) => new(s);
        /// <summary>a plain line (isinstance(n, str))</summary>
        public virtual bool line => b is null;
        /// <summary>a block (isinstance(n, list))</summary>
        public virtual bool block => b is not null;
        /// <summary>the text of a plain line; an error for a block</summary>
        public string s => line ? h : throw new TypeError("a block is no line");
        /// <summary>list(n) of a block: same bodies; the line itself</summary>
        public virtual Nd copy() => block ? new(h, b!, e, z!) : new(h);
        /// <summary>copy.deepcopy(n)</summary>
        public virtual Nd deepcopy() => block ? new(h, new(b!.Select(x => x.deepcopy())), e is null ? null : new(e.Select(x => x.deepcopy())), z!) : new(h);
        public virtual bool Equals(Nd? o) => o is not null && (ReferenceEquals(this, o) || o.GetType() == typeof(Nd) && h == o.h && z == o.z && (b is null) == (o.b is null) && (b is null || b == o.b!) && (e is null) == (o.e is null) && (e is null || e == o.e!));
        public override bool Equals(object? o) => o is Nd n && Equals(n);
        public override int GetHashCode() => h.GetHashCode();
        public static bool operator ==(Nd? a, Nd? c) => a is null ? c is null : a.Equals(c);
        public static bool operator !=(Nd? a, Nd? c) => !(a == c);
        public virtual string Repr() => line ? repr(h) : $"[{repr(h)}, {repr(b)}, {repr(e)}, {repr(z)}]";
        public override string ToString() => line ? h : Repr();
    }

    /// <summary>the whole body; up = what stands behind its last statement: a function without a value returns there</summary>
    // rcalt.py:38
    public sealed class Tree : Lst<Nd> {
        public Nd? up;
        public Tree() { }
        public Tree(IEnumerable<Nd> L) : base(L) { }
    }
}
