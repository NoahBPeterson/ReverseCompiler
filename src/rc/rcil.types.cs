/// <summary>the records of an instruction list of the compiler (rcil, rcil0, rclow.Rows, rcun, rcil2c): dictionaries in Python, classes here.  A key that can be missing is a field that can be null.
/// Two records are equal when all fields are (`==`, as dictionaries in Python); the same record is ReferenceEquals</summary>
public static partial class rcil {
    /// <summary>an operand</summary>
    public sealed record Leaf {
        public long? p; public long k, size, cls;
        public long? next, def, lfl, sym, phys, target, label, al, @base, index, msym, disp, scale;
        public Int? val;                                          // signed 64 bits in rcil, unsigned 64 bits in rclow
        public string? hex, fbytes, callee;
        /// <summary>what the front end's record of a function called directly promises: 0x8000000 `__declspec(noalias)`, 0x4000000 `__declspec(restrict)`</summary>
        public long? vow;
        /// <summary>dict(o)</summary>
        public Leaf copy() => this with { };
    }
    /// <summary>an instruction</summary>
    public sealed record Row {
        public long? p; public long ty, kind, fl, op;
        public long? i, cc, line, e, sz, label, intr, table, @default, sym, k, size, cls, var, rel, keep;
        public string? hex, lrec;
        /// <summary>(low, high, label or None)</summary>
        public Lst<(Int, Int, long?)>? cases;
        public Lst<Leaf>? src, dst;                               // both missing where fl &amp; 1 is 0
        public Dict<long, long>? tags;
        public Row copy() => this with { };
        /// <summary>copy.deepcopy(r)</summary>
        public Row deepcopy() => new Deep().row(this);
    }
    /// <summary>a symbol; one made by rcun.Un.temp or rclow.Rows has only some of the keys</summary>
    public sealed record Sym {
        public long? p, id, type, fl, @base, size, off, lt, kind, f9, f31, deflink, cls, tsize;
        public long? phys;                                        // True / False in rcil: 1 / 0
        public string? name, hex;
        /// <summary>1: the front end's record says `__restrict` (+0x3f bit 0)</summary>
        public long? vow;
        public Sym copy() => this with { };
    }
    /// <summary>a scope of the text (rcil0.capture): the one around it, its symbols, whole: it covers the function, instructions lo..hi</summary>
    public sealed record Scope { public long? up, hi; public Lst<long> syms = [], rows = []; public long n, lo; public bool whole; }
    /// <summary>the list of a function</summary>
    public sealed record Fun {
        public Lst<Row> rows = []; public Dict<long, Sym> syms = new(); public Dict<long, long> labels = new();
        /// <summary>rows (by p) of `(x + C) &amp; M` that were `i = (x + C) % N; __assume(i &lt; N);` (rcun.masked)</summary>
        public Set<long>? wraps;
        public string? name; public bool? opt; public Lst<Leaf>? formals; public Dict<long, long>? frame; public Lst<(long n, Lst<long> to, Lst<long> from)>? cfg; public Lst<Scope>? scopes; public Lst<long>? tls; public long? low;
        /// <summary>1: the function returns an object by value</summary>
        public long? result;
        /// <summary>variables whose address was taken in front of the optimizer (Lift.aliased): the printer writes them as arrays of one element</summary>
        public Set<long>? byref;
        /// <summary>numbers of symbols, and ("row", n)</summary>
        public Set<Val>? keep;
        /// <summary>operands of the instruction rcil0.lines is at, by their address</summary>
        [Skip] public Dict<long, Leaf>? _by_p;
        public Fun copy() => this with { };
        public Fun deepcopy() => new Deep().fun(this);
    }
    /// <summary>copy.deepcopy: an object that stands in two places is copied once and stands in two places again (the lifter's lists hold the same row twice)</summary>
    sealed class Deep {
        readonly Dictionary<object, object> memo = new(ReferenceEqualityComparer.Instance);
        T? once<T>(T? x, Func<T, T> f) where T : class { if (x is null) return null; if (memo.TryGetValue(x, out var o)) return (T)o; var c = f(x); memo[x] = c; return c; }
        Lst<Leaf>? leaves(Lst<Leaf>? L) => once(L, l => new(l.Select(o => once(o, x => x.copy())!)));
        public Row row(Row r) => once(r, r => r with { cases = once(r.cases, c => c.Copy()), src = leaves(r.src), dst = leaves(r.dst), tags = once(r.tags, t => t.Copy()) })!;
        public Fun fun(Fun F) {
            var s = new Dict<long, Sym>(); foreach (var (k, v) in F.syms.Items) s[k] = once(v, x => x.copy())!;
            return F with { rows = F.rows is null ? null! : new(F.rows.Select(row)), syms = s, labels = F.labels.Copy(), formals = leaves(F.formals), frame = F.frame?.Copy(), cfg = F.cfg?.Copy(), scopes = F.scopes?.Copy(), tls = F.tls?.Copy(), keep = F.keep is null ? null : new(F.keep) };
        }
    }
}
