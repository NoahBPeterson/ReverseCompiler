/// <summary>the nodes of the lifter (rclow: N, Any, Def, St, Blk); shared by rcvar, rcszo, rcpoint, rckeep, rcread</summary>
public static partial class rclow {
    /// <summary>type of a value: class c (0 any, 1 signed, 2 unsigned, 5 float, 6 pointer, 9 condition, 12 13 14 vectors) and number of bytes n (T[0], T[1] in Python).
    /// any: a 16-byte access without a known alignment (class Any of Python: movups); it does not count in a comparison</summary>
    public readonly struct Ty(long c, long n) : IEquatable<Ty>, IComparable<Ty>, IRepr {
        public readonly long c = c, n = n; public bool any { get; init; }
        /// <summary>a struct (class 6) whose place is known to be aligned to 16</summary>
        public bool al { get; init; }
        public static implicit operator Ty((long, long) t) => new(t.Item1, t.Item2);
        public static implicit operator (long, long)(Ty t) => (t.c, t.n);
        public void Deconstruct(out long c, out long n) => (c, n) = (this.c, this.n);
        public bool Equals(Ty o) => c == o.c && n == o.n;
        public override bool Equals(object? o) => o is Ty t && Equals(t);
        public static bool operator ==(Ty a, Ty b) => a.Equals(b);
        public static bool operator !=(Ty a, Ty b) => !a.Equals(b);
        public override int GetHashCode() => HashCode.Combine(c, n);
        public int CompareTo(Ty o) => c != o.c ? c.CompareTo(o.c) : n.CompareTo(o.n);
        public string Repr() => $"({c}, {n})";
        public override string ToString() => Repr();
    }

    /// <summary>x of a memory read or an address sum (m, ea): (log2 of the scale, displacement, address of data or code, offset in the frame)</summary>
    public sealed record Mem(long s, long d, long? va, long? so) : IRepr {
        public string Repr() => repr((s, d, va, so));
        public static implicit operator Val(Mem m) => Val.Of(m);
    }

    /// <summary>x of a call: t address of the callee (None: through a pointer), k instruction, ts types of the arguments, more: how many of the given values may be no arguments (null: the key is gone, which is another text than 0, Lift.show),
    /// var: a variadic function, number of its fixed parameters; tags: number of an argument -> constant of the one-byte object handed over by value</summary>
    public sealed record Call : IRepr {
        public long? t; public long k; public Lst<Ty> ts = []; public long? more, var; public Dict<long, long>? tags;
        public Call(long? t, long k, Lst<Ty> ts, long? more) { this.t = t; this.k = k; this.ts = ts; this.more = more; }
        public string Repr() => $"{{'t': {repr(t)}, 'k': {k}, 'ts': {repr(ts)}{(more is null ? "" : $", 'more': {more}")}{(tags is null ? "" : $", 'tags': {repr(tags)}")}{(var is null ? "" : $", 'var': {var}")}}}";
        public static implicit operator Val(Call c) => Val.Of(c);
    }

    /// <summary>expression node.  op: r read (x: location, later web) / c integer / f float / ga address of data / fn address of
    /// code / sa address in the frame / m memory / ea address sum (both: a = [base, index], x = Mem) / cv conversion / b binary / u unary (x: IL operator) / fl flags / cc condition on flags / cmp
    /// comparison (x: relation) / bool 1:0 / sel choice / call / in intrinsic</summary>
    // rclow.py:53
    public sealed class N : IRepr {
        public string op; public Lst<N?> a; public Ty T;
        /// <summary>r: string (register), Tup ("s", offset) of the frame, later long (web); c ga fn sa b u cmp: long (c also Int); f: double; cc fl in: string; m ea: Mem; call: Call; bool: bool</summary>
        [As(typeof(Mem), typeof(Call))] public Val x;
        /// <summary>definitions a read can see: made by webs() (a frozenset in Python, shared by all reads that see the same ones: never change it), at the end of webs() a set of its own in the order
        /// of the numbers (a list in Python: n.d[0] is n.d.First()); None before</summary>
        public Set<Def>? d;
        public N(string op, IEnumerable<N?>? a = null, Ty? T = null, Val x = default) { this.op = op; this.a = a is null ? [] : new(a); this.T = T ?? new Ty(0, 4); this.x = x; }
        /// <summary>takes over everything of o, the list of its children itself too</summary>
        public void set(N o) { op = o.op; a = o.a; T = o.T; x = o.x; d = o.d; }
        public N copy() => new(op, a.Select(c => c?.copy()), T, x) { d = d };
        public IEnumerable<N> walk() {
            yield return this; if (a.Count == 0) yield break; var free = spare ??= new(); var L = free.Count > 0 ? free.Pop() : new N[16]; int k = 0;
            try {
                for (int i = a.Count - 1; i >= 0; i--) if (a[i] is { } c) { if (k == L.Length) Array.Resize(ref L, 2 * k); L[k++] = c; }
                while (k > 0) { var n = L[--k]; yield return n; for (int i = n.a.Count - 1; i >= 0; i--) if (n.a[i] is { } c) { if (k == L.Length) Array.Resize(ref L, 2 * k); L[k++] = c; } }
            } finally { if (free.Count < 64) free.Push(L); }
        }
        [ThreadStatic] static Stack<N[]>? spare;
        /// <summary>the nodes of the tree into a list, in the order of walk()</summary>
        internal void into(List<N> L) { L.Add(this); for (int i = 0; i < a.Count; i++) a[i]?.into(L); }
        // the kinds of x under their own names
        public Mem mem => x.As<Mem>()!;
        public Call call => x.As<Call>()!;
        /// <summary>x as a number (constant, web, operator, relation, address)</summary>
        public long i => (long)x;
        /// <summary>x as a text (register, condition, intrinsic)</summary>
        public string s => (string)x;
        /// <summary>is x a number (isinstance(n.x, int))</summary>
        public bool isi => x.IsInt || x.IsBool;
        public string Repr() { var b = new System.Text.StringBuilder(); Put(b); return b.ToString(); }
        public override string ToString() => Repr();
        static string Letter(long c) => c switch { 0 => "", 1 => "s", 2 => "u", 5 => "f", 12 => "x", 6 => "B", 9 => "cc", _ => "?" };
        void Put(System.Text.StringBuilder b) {
            void Args() { for (int i = 0; i < a.Count; i++) { if (i > 0) b.Append(", "); if (a[i] is N c) c.Put(b); else b.Append("None"); } }
            void Type() => b.Append(':').Append(Letter(T.c)).Append(T.n);
            if (op == "r") { if (isi) b.Append('w').Append((long)x); else b.Append(str(x)); Type(); return; }
            if (op == "c") { b.Append('#').Append(str(x)); return; }
            if (op is "m" or "ea") {
                var (s, d, va, so) = mem; bool more = false; void Sep() { if (more) b.Append(" + "); more = true; }
                b.Append(op == "ea" ? "&[" : "[");
                if (on(va)) { Sep(); b.Append(Py.x(va.Value)); }
                if (so is long f) { Sep(); b.Append(f < 0 ? "fr" : "fr+").Append(f); }
                if (a[0] is N p) { Sep(); p.Put(b); }
                if (a[1] is N q) { Sep(); q.Put(b); b.Append('*').Append(1L << (int)s); }
                if (d >= 0) b.Append('+'); b.Append(d).Append(']'); Type(); return;
            }
            if (op == "call") { b.Append(on(call.t) ? Py.x(call.t.Value) : "*").Append('('); Args(); b.Append(')'); Type(); return; }
            b.Append(op);
            string w = x.IsNone ? "" : x.IsInt || x.IsBool ? Py.x((Int)x) : str(x); if (w != "") b.Append('.').Append(w);
            b.Append('('); Args(); b.Append(')'); Type();
        }
    }

    /// <summary>a definition of a location: register name, "fl", or ("s", offset) in the frame</summary>
    // rclow.py:174
    public sealed class Def {
        /// <summary>number of definitions made so far in this process: the ids go on over all functions</summary>
        public static long _n;
        public Val loc; public long size; public St? st; public long id; public long? entry;
        public Def(Val loc, long size, St? st, long? entry = null) { this.loc = loc; this.size = size; this.st = st; this.entry = entry; id = ++_n; }
    }

    /// <summary>statement: def (d: Def, later web) / store (d: m node) / eff / br (x: target block) / ret / sw</summary>
    // rclow.py:184
    public sealed class St : IRepr {
        public string kind;
        /// <summary>def: Def, after webs() the number of the web; store: the N of the place</summary>
        public Val d;
        public N? e; public long k; internal long mark;
        /// <summary>br: long, the target block; def: Set&lt;Def>, what a partial write leaves standing (sx); sw: Tup; store: string ("vol")</summary>
        [As(typeof(Set<Def>))] public Val x;
        /// <summary>x of a def as set of definitions</summary>
        public Set<Def>? sx => x.As<Set<Def>>();
        /// <summary>a call: definition of its float result (Def: altd), at the end of tidying the number of its web (long: (long)alt)</summary>
        public Val alt;
        public Def? altd => alt.As<Def>();
        public St(string kind, Val d, N? e, long k, Val x = default) { this.kind = kind; this.d = d; this.e = e; this.k = k; this.x = x; }
        /// <summary>d as the place of a store</summary>
        public N dn => d.As<N>()!;
        /// <summary>d as a definition (before webs())</summary>
        public Def dd => d.As<Def>()!;
        /// <summary>d as a web (after webs())</summary>
        public long dw => (long)d;
        public Lst<N> trees() { var t = new Lst<N>(); if (e is not null) t.Add(e); if (kind == "store") t.Add(dn); return t; }
        internal void into(List<N> L) { e?.into(L); if (kind == "store") dn.into(L); }
        public IEnumerable<N> nodes() { var (t, u) = (e, kind == "store" ? dn : null); if (t is not null) foreach (var n in t.walk()) yield return n; if (u is not null) foreach (var n in u.walk()) yield return n; }
        // rclow.py:199
        public string Repr() {
            string t = d.IsNone ? "" : (d.IsInt || d.IsBool ? $"w{(long)d}" : dd is Def f ? str(f.loc) : str(d)) + " = ";
            return F("%3d %s %s%r%s", k, kind, t, e, kind == "br" ? " -> B" + str(x) : "");
        }
        public override string ToString() => Repr();
    }

    // rclow.py:205
    public sealed class Blk {
        public long id; public Lst<St> S = []; public Lst<long> succ = [], pred = []; public string? term; public long? next; internal int at; internal long mark;
        public Blk(long i) { id = i; }
    }
}
