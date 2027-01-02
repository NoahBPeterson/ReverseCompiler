using Ty = (Val c, long n);
using X = (string t, (Val c, long n) T, long p);

/// <summary>rcil2c: IL0 of one function (rcil0.capture) -> flat C++ text that compiles back to the same IL0.
///
/// Every form below is the inverse of a front-end or reader rule, each confirmed with a compiled probe:
///   - an expression temporary of IL0 has exactly one use, so a statement is a pure expression tree;
///   - control flow is printed block by block with gotos: a branch whose inversion bit is clear is `if (&lt;inverse>) {} else
///     goto L;`, with the bit set `if (&lt;relation>) goto L;` (parity of inversions, reader of the front end's stream);
///   - operation 0x517 is a pair of parentheses around a float operation; a float operation nested in another one without
///     0x517 came out of an inlined function: identity helper np();
///   - an address sum `X + #c` whose result carries the flag 0x40000 is a member access whose base is not a plain variable
///     (RdrOpField -> RdrSetUnionAccess); without the flag on a base the front end would fold, the base was a parameter of
///     an inlined function (substituted afterwards): accessor helpers fa&lt;c>() / fo&lt;c>(); the flag on a plain variable is a
///     member access through a reference to that variable: fr&lt;c>();
///   - a call through a slot loaded as signed is a virtual call, as unsigned a call through a function pointer;
///   - the thread-local pattern [tls array + _tls_index * 8] + &amp;x is a __declspec(thread) variable.</summary>
public static partial class rcil2c {
    public static readonly Dict<long, long> INV = new([(1, 2), (2, 1), (3, 6), (4, 5), (5, 4), (6, 3)]);
    public static readonly Dict<long, string> REL = rcil0.REL;
    public static readonly Dict<long, string> BIN = rcil0.BINOP;
    public static readonly Dict<string, long> LEVEL = new([("*", 3), ("/", 3), ("%", 3), ("+", 4), ("-", 4), ("<<", 5), (">>", 5), ("&", 8), ("^", 9), ("|", 10)]);
    public static readonly Ty S8 = (1, 8), U8 = (2, 8), S4 = (1, 4), U4 = (2, 4);
    public const string TYPES = "typedef signed char s1; typedef short s2; typedef int s4; typedef __int64 s8;\n" +
        "typedef unsigned char u1; typedef unsigned short u2; typedef unsigned int u4; typedef unsigned __int64 u8;\n" +
        "typedef float f4; typedef double f8; struct P_; typedef P_* P; typedef P_* __restrict PR; typedef char* PC; typedef char* __restrict PCR; typedef void (*PF)();";
    public const string Z = "template<int N> struct Z { char p[N]; char f; }; template<> struct Z<0> { char f; };";
    /// <summary>helpers a text can need, in the order they are printed</summary>
    public static readonly Dict<string, string> HELP = new([("TG", "struct TG0 {}; struct TG1 { char b; TG1(bool x) : b(x) {} TG1(char x) : b(x) {} }; struct TG4 { s4 p; }; struct TG8 { s8 p; };"),
        ("tgu", "static __forceinline TG0 tgu() { TG0 t; return t; }"),
        ("Z", Z),
        ("np4", "static __forceinline f4 np4(f4 x) { return x; }"),
        ("np8", "static __forceinline f8 np8(f8 x) { return x; }"),
        ("fa", "template<int N> static __forceinline s8 fa(s8 p) { return (s8)&((Z<N>*)p)->f; }"),
        ("fo", "template<int N> static __forceinline s8 fo(s8 p) { return p + N; }"),
        ("fr", "template<int N, class T> static __forceinline s8 fr(T& p) { return (s8)&((Z<N>*)p)->f; }"),
        ("mv", "template<class T> static __forceinline T mv(T x) { return x; }"),
        ("ix", "template<int N, class E> static __forceinline s8 ix(s8 p, s8 i) { return (s8)&((E*)*(s8*)&((Z<N>*)p)->f)[i]; }"),
        ("ixc", "template<int N, class E, int I> static __forceinline s8 ixc(s8 p) { return (s8)&((E*)*(s8*)&((Z<N>*)p)->f)[I]; }"),
        ("st", "template<class T> static __forceinline void st(s8 p, T x) { *(T*)p = x; }"),
        ("wr", "template<class T, unsigned __int64 N, class S> static __forceinline T wr(S k) { T i = k % N; __assume(i < N); return i; }"),
        ("at", "template<class T> static __forceinline void at(T &) {}"),
        ("at0", "template<class T> static __forceinline T& at0(T& v) { return v; }"),
        ("nop_", "static __forceinline void nop_() {}"),
        ("rg_", "extern s8 rg_;"),
        ("kk", "template<class T, __int64 N> static __forceinline T kk() { return (T)N; }"),
        ("s1r", "static __forceinline f4 s1r(f4 x) { __m128 t = _mm_set1_ps(x); return *(f4*)&t; }"),
        ("cv", "template<class T, class S> static __forceinline T cv(S x) { return x; }"),
        ("rr", "template<class T> static __forceinline const T& rr(const T& x) { return x; }"),
        ("sat", "template<int N> struct NA { char c[N]; static __forceinline void* operator new[](unsigned __int64 n) { return (void*)n; } };\n" +
            "template<int N> static __forceinline u8 sat(u8 n) { return (u8)new NA<N>[n]; }"),
        ("sata", "template<int N> struct __declspec(align(8)) NB { char c[N]; __forceinline ~NB() {} static __forceinline void* operator new[](unsigned __int64 n, unsigned __int64& r) throw() { r = n; return 0; } static __forceinline void operator delete[](void*, unsigned __int64&) {} };\n" +
            "template<int N> static __forceinline u8 sata(u8 n) { u8 r; new(r) NB<N>[n]; return r; }"),
        ("sata4", "template<int N> struct NB4 { s4 c[(N + 3) / 4]; __forceinline ~NB4() {} static __forceinline void* operator new[](unsigned __int64 n, unsigned __int64& r) throw() { r = n; return 0; } static __forceinline void operator delete[](void*, unsigned __int64&) {} };\n" +
            "template<int N> static __forceinline u8 sata4(u8 n) { u8 r; new(r) NB4<N>[n]; return r; }"),
        ("sata16", "template<int N> struct __declspec(align(16)) NB16 { char c[N]; __forceinline ~NB16() {} static __forceinline void* operator new[](unsigned __int64 n, unsigned __int64& r) throw() { r = n; return 0; } static __forceinline void operator delete[](void*, unsigned __int64&) {} };\n" +
            "template<int N> static __forceinline u8 sata16(u8 n) { u8 r; new(r) NB16<N>[n]; return r; }"),
        ("Dd", "template<int N> struct Pd { char p[N]; }; struct Bb { char f; }; template<int N> struct Dd : Pd<N>, Bb {};"),
        ("Zu", "template<int N> struct Zu { char p[N]; union { char f; signed char g; }; }; template<> struct Zu<0> { union { char f; signed char g; }; };"),
        ("bf", "template<class T, int S, int W> struct Bf_ { T _ : S; T f : W; }; template<class T, int W> struct Bf_<T, 0, W> { T f : W; }; template<class T, int S, int W> static __forceinline T bf(T x) { return (*(Bf_<T, S, W>*)&x).f; }"),
        ("VB", "template<int N> struct T_ {}; template<int N> struct VB : VB<N-1> { virtual void p(T_<N>*); }; template<> struct VB<0> {};")]);
    /// <summary>one element of a vector variable written with intrinsics</summary>
    static readonly System.Text.RegularExpressions.Regex ELEMENT = new(@"_mm_cvtss_f32\((v\d+)\)|_mm_cvtss_f32\(_mm_shuffle_ps\((v\d+), \2, \(unsigned int\)(0|85|170|255)\)\)");
    public static readonly Rx ADDRNAME = re.compile(@"((?:FUN|DAT|PTR|LAB)_[0-9a-fA-F]{6,16})");
    public static readonly Dict<(Val, Val), string> VCAST = new([((13, 14), "_mm_castpd_si128"), ((12, 14), "_mm_castps_si128"), ((14, 12), "_mm_castsi128_ps"), ((12, 13), "_mm_castps_pd"),
        ((13, 12), "_mm_castpd_ps"), ((14, 13), "_mm_castsi128_pd")]);
    public static readonly Dict<string, long> VTYPE = new([("__m128", 12), ("__m128d", 13), ("__m128i", 14)]);
    public static readonly Dict<Int, string> ALIGNED = new([(1, "void"), (2, "s2"), (4, "s4"), (8, "s8"), (16, "__m128")]);
    public static readonly Set<string> VARARG = ["printf", "sprintf", "_snprintf", "sprintf_s", "fprintf", "sscanf", "_snprintf_s"];
    /// <summary>two-argument CRT math intrinsics whose operands RdrIntrinsic pushes in reverse order (x87 stack order)</summary>
    static readonly Set<long> REVINTR = [0x17, 0x18, 0x84, 0x85, 0xae, 0x150];
    public const long FLAG = 0x40000;
    public static Obj? _INTR;
    static readonly Rx IDENT = re.compile(@"^\??([A-Za-z_]\w*)"), MEMBER = re.compile(@"^\?.*?@@([A-Z])"), WORD = re.compile(@"^\w+$"), OWN = re.compile(@"^[vt]\d+$"), VT = re.compile(@"\b[vt]\d+\b"),
        LABEL = re.compile(@"L\d+: ;$"), GOTO = re.compile(@"goto L(\d+);"), ARMSET = re.compile(@"([vt]\d+) = (.*);$"), AVT = re.compile(@"(?<![\w.])[avt]\d+\b"), TAKEN = re.compile(@"(?<!&)&([avt]\d+)\b"), HELPER = re.compile(@"\bh\d+(?=\()"),
        RETURN = re.compile(@"\breturn\b"), GIVEN = re.compile(@"(?:\(\w+\))?([avt]\d+)(?:\.\w+)*$"), LOOPS = re.compile(@"(?:for|while|do|switch)\b"), LOOP = re.compile(@"(?:for|while|do)\b.*\{$"),
        LEAVE = re.compile(@"\b(break|continue);"), CASTS = re.compile(@"\((?:s8|u8|P|PC)\)|[() ]");

    // rcil2c.py:57
    public static Obj? intrin(long? n) {
        _INTR ??= Json.obj(rcpath.in_compiler("data/intrin.json"));
        return n is long k && _INTR.Get(str(k)).As<Lst<Val>>() is { Count: > 0 } L ? L[0].As<Obj>() : null;
    }

    /// <summary>a form of the printer can be switched off for a measurement: environment RCPR_&lt;form>=0</summary>
    public static bool on_(string form) => Environment.GetEnvironmentVariable("RCPR_" + form) != "0";
    /// <summary>an option that is off unless RCPR_&lt;form&gt; is "1" (rules that review 7 found without a gain or fitted to one function)</summary>
    public static bool optin_(string form) => Environment.GetEnvironmentVariable("RCPR_" + form) == "1";

    // rcil2c.py:64
    public static Ty rty(rcil.Row r) => (r.ty >> 12 & 0x1f, r.ty & 0xfff);

    // rcil2c.py:68
    public partial class Unsupported(string m = "") : PyError(m);

    /// <summary>print once more: these tests are no early exits, the address of this variable is taken, or this parameter of an inlined function is a local</summary>
    // rcil2c.py:72
    public partial class Again : PyError {
        public readonly Lst<long>? rows; public readonly long? taken, bind; public long? group;
        public Again(Lst<long> rows) : base(repr(rows)) => this.rows = rows;
        public Again(long? taken = null, long? bind = null) : base(taken is null ? str(bind) : F("(%d,)", taken)) => (this.taken, this.bind) = (taken, bind);
    }

    public static readonly Lst<string> FORMS = ["", "loops", "flat"];

    /// <summary>text without casts and parentheses</summary>
    // rcil2c.py:79
    public static string bare(string t) => CASTS.sub("", t);

    /// <summary>form: how the flow is written. "" = blocks and loops as the setup phase had them (loop rotation undone, break
    /// blocks put back); "loops" = rotated loops stay as they are (test at the bottom only); "flat" = every jump as a goto
    /// in the order of the list.  After the optimizer the list no longer tells which of them gave it: all three are tried.</summary>
    // rcil2c.py:84
    public partial class Printer {
        /// <summary>kept from one round of text() to the next: parameters printed as locals, tests that are no early exits, variables whose address the text takes</summary>
        public Set<long> nobind = [], noearly = [], taken = [], nogroup = [];
        /// <summary>first variable of a run of copies that one expansion made -> all of them in the order of the list (last argument first); how often a helper reads its parameters; min sym id inside each helper</summary>
        public Dict<long, Lst<long>> group = new(); Dict<string, Lst<long>> hreads = new(); Dict<string, long> hmin = new();
        public rcil.Fun F = null!;
        public string name = null!, form_ = null!;
        public rcil0.Stmts S = null!;
        public Dict<long, rcil.Sym> syms = null!;
        /// <summary>declarations: functions, globals, types; classes with a virtual function (slot, result, arguments)</summary>
        public Dict<string, string> fdecl = null!, gdecl = null!, tdecl = null!;
        public Dict<(long, string, string), string> vc = null!;
        /// <summary>identifiers of decorated names; the names given; the helpers needed</summary>
        public Dict<string, string> cn = null!;
        public Set<string> used = null!, need = null!;
        public Set<long> tls = null!;
        public bool vec, intr, sjmp;
        /// <summary>per object: member accesses (offset, class, size), number of volatile accesses; objects accessed without volatile</summary>
        public Dict<long, Set<(long, long, long)>> acc = null!;
        public Dict<long, long> vol = null!;
        public Set<long> plain = null!;
        public Lst<long> formals = null!, hidden = null!, locals = null!;
        public Dict<long, string> nm = null!;
        public Dict<long, rcil.Leaf>? _at;
        /// <summary>rows whose value goes through an unnamed object, and that value for the object</summary>
        public Set<long>? moved;
        /// <summary>ques: diamonds that set a variable and could have been a ?: are written as one: 1 those whose variable only the next statement
        /// reads, 2 the others (option of the reader); quests: the kinds there are; made: how many ?: were written</summary>
        public long ques, quests, made, sels;
        /// <summary>object -> rows that name it</summary>
        Dict<long, Lst<long>> occ = new();
        public Dict<long, X> subst = null!;
        /// <summary>rotated loops: row in front of the header -> label, last test -> label, last test -> (header, exit), header tests</summary>
        public Dict<long, long> top = null!, again = null!;
        public Dict<long, (long?, long?)> rot = null!;
        public Set<long> hdr = null!, skip = null!;
        public Dict<long, string> form = null!;
        public string? ret, last;
        public Set<long> ex = null!, @ref = null!;
        public Dict<long, long> head = null!, at = null!;
        public Dict<long, Lst<long>> elabs = null!;
        public Dict<long, Dict<(long, long, long), string>> paths = null!;
        public Dict<long, bool> arr = null!;
        Set<long> unions = [];
        public bool moving;
        public Lst<string> helpers = null!;
        public Dict<string, Set<string>> hout = null!;
        public Set<long> plainrows = null!;
        public Set<string> at_ = null!;
        public Dict<long, (long, Set<long>)> bind = null!;
        public Dict<long, string> decls = null!;
        public Lst<long> inloop = null!;
        public Set<string> noret = null!;
        /// <summary>rows of calls that never come back (a 0x54e stands behind them)</summary>
        public Set<long> dead = [];
        /// <summary>items of the head tests of turned loops (unrotate)</summary>
        readonly HashSet<Lst<Val>> heads = new(ReferenceEqualityComparer.Instance);
        /// <summary>statement -> tuples it was made from, in the order of the text</summary>
        Dict<string, Lst<long>> origin = new();
        /// <summary>bound variables whose value was calculated in front of the call (unmoved)</summary>
        Set<long> straight = [];
        /// <summary>functions declared `__declspec(noalias)` and empty same-TU void callees (`QueryCallSsrSideEffect 1010ad40`)</summary>
        public Set<string> quiet = null!, emptyfn = null!; public Dict<string, long> marks = null!;

        // rcil2c.py:90
        public Printer(rcil.Fun F, string name = "rt_fn", string form = "") => init(F, name, form);
        void init(rcil.Fun F, string name = "rt_fn", string form = "") {
            (F, guarded) = unshadowed(F);
            (this.F, this.name, form_) = (F, name, form);
            S = new rcil0.Stmts(F);
            syms = F.syms;
            (fdecl, gdecl, tdecl, vc) = (new(), new(), new(), new());
            (cn, used, need, tls) = (new(), [], [], new(F.tls ?? []));
            vec = intr = sjmp = false;
            collect();
        }

        /// <summary>parameters that had a protected copy in the list</summary>
        public Set<long> guarded = [];

        /// <summary>/GS: a parameter an overrun of a local array could reach is copied to a local in front of the first statement, marked dead there, and the
        /// copy stands in its place everywhere (GSShadowPtrParams 100967f0, GSMakeProtectedCopy 1016e610). Taken back: the copy becomes the parameter</summary>
        static (rcil.Fun, Set<long>) unshadowed(rcil.Fun F) {
            long root(rcil.Leaf o) => F.syms.Get(o.sym!.Value)?.@base is long x && x != 0 ? x : o.sym.Value;
            bool param(rcil.Leaf o) => o.k == 2 && on(o.sym) && F.syms.Get(root(o))?.kind == 5;
            var dead = F.rows.Where(r => (r.fl & 1) != 0 && r.op == 0x577 && r.src!.Count == 0 && r.dst!.Count > 0 && r.dst.All(param)).ToLst();
            var gone = new Set<long>(dead.SelectMany(r => r.dst!).Select(root));
            if (gone.Count == 0 || F.formals is null) return (F, []);
            var copy = new Dict<long, long>(); var drop = new Set<long>(dead.Select(r => r.i!.Value));
            foreach (var r in F.rows)
                if ((r.fl & 1) != 0 && r.op is 0x510 or 0x525 && r.dst!.Count == 1 && r.dst[0].k == 2 && param(r.src![0]) && gone.Has(root(r.src[0])) && !copy.Has(root(r.src[0]))) {
                    copy[root(r.src[0])] = root(r.dst[0]);
                    drop.Add(r.i!.Value);
                }
            if (copy.Count != gone.Count) return (F, []);
            var syms = F.syms.Copy();
            foreach (var (p, l) in copy.Items) syms[l] = syms[l] with { kind = 5, hex = syms[p].hex, id = syms[p].id };
            return (F with {
                syms = syms, formals = new(F.formals.Select(o => copy.TryGet(root(o), out long l) ? o with { sym = l } : o)),
                rows = new(F.rows.Select(r => r.i is long i && drop.Has(i) ? r with { fl = 0, kind = 0x16, op = 0, src = null, dst = null } : r))      // a row is found by its number: it stays as one that does nothing
            }, new Set<long>(copy.Values));
        }

        // ---- symbols
        // rcil2c.py:100
        public long @base(long s) {
            long b = syms.Get(s)?.@base is long x && x != 0 ? x : s;
            return syms.Has(b) ? b : s;
        }

        /// <summary>per object: member accesses, volatile accesses; names of parameters and locals</summary>
        // rcil2c.py:105
        public void collect() {
            (acc, vol, plain) = (new(), new(), []);
            foreach (var r in F.rows) {
                if ((r.fl & 1) == 0) continue;
                bool mem = r.src!.Any(o => o.k == 6) || r.dst!.Any(o => o.k == 6);    // the volatile side of a 0x511 is its memory operand
                foreach (var o in r.src!.Concat(r.dst!))
                    if (o.k is 2 or 3 && on(o.sym)) {
                        long s = o.sym!.Value, b = @base(s);
                        var d = syms.Get(s);
                        long off = b != s ? d?.off ?? 0 : 0;
                        var a = acc.SetDefault(b, () => []);
                        if (o.k == 2) a.Add((off, o.cls, o.size));
                        else if (b != s) a.Add((off, d?.cls ?? 6, d?.tsize ?? 0));
                        if (r.op == 0x511 && o.k == 2 && !mem && (!MIXED || side(r, o))) vol[b] = vol.Get(b, 0) + 1;
                        else plain.Add(b);
                    } else if (o.k is 5 or 6 && on(o.msym)) acc.SetDefault(@base(o.msym!.Value), () => []);
            }
            formals = new(F.formals!.Select(o => @base(o.sym!.Value)));
            hidden = new(acc.Where(b => syms.Get(b)?.kind == 5 && !formals.Contains(b)));
            if (hidden.Count > 0) {                                                   // the hidden pointer to a returned object
                var m = F.name!.StartsWith("??") ? null : MEMBER.match(F.name!);
                bool free = m is null || "YSCK".Contains(m.g(1));
                formals.Insert(free ? 0L : 1L, hidden[0]);
            }
            foreach (long b in formals) acc.SetDefault(b, () => []);
            nm = new();
            foreach (var (i, b) in enumerate(formals)) nm[b] = "a" + i;
            locals = sorted(acc.Where(b => syms.Get(b)?.kind is 3 or 4), b => (syms[b].kind == 3, syms[b].id ?? 0));
            foreach (var (i, b) in enumerate(locals)) nm[b] = (syms[b].kind == 3 ? "t" : "v") + (i + 1);
        }

        /// <summary>o is the volatile operand of a 0x511 between two objects: leaf flag 0x100 (+0x1c) in a list of the compiler; in the reader's own lists the destination, a temporary's source</summary>
        bool side(rcil.Row r, rcil.Leaf o) => on(F.low) || o.lfl is null ? r.dst!.Any(q => ReferenceEquals(q, o)) || r.dst!.All(q => q.k == 1) : (o.lfl & 0x100) != 0;

        /// <summary>P / PC (char*) for a parameter or local the front end declared as a pointer (symbol byte +0xb: 0x20, char 1):
        /// the alias analysis (EnumerateDefinitions, AllocateSymAliasInfoStructs) reads that bit</summary>
        // rcil2c.py:144
        public string? ptype(long b) {
            var d = syms.Get(b);
            if (d is null || d.kind is not (3 or 4 or 5) || d.cls is not (1 or 2) || d.tsize != 8 || !on(d.hex)) return null;
            long f = int64(d.hex.Cut(22, 24), 16);
            if (d.cls == 2) return !on(F.low) && (f & 0x20) != 0 && on_("ptrarg") ? "PF" : null;                    // a pointer to code: class 4, which RdrFinalCleanup 100debc0 l.500 makes unsigned (class 3: signed)
            return (f & 0x20) == 0 ? null : (f & 1) != 0 ? "PC" : "P";
        }

        // rcil2c.py:153
        public string tn(Ty T) {
            var (k, n) = T;
            if (k == "P" || k == "PC" || k == "PF") return (string)k;
            long c = (long)k;
            if (c is 1 or 2 or 5 && n is 1 or 2 or 4 or 8) return (c == 1 ? "s" : c == 2 ? "u" : "f") + n;
            if (c == 8) return "void";
            if (c is 12 or 13 or 14) {
                vec = true;
                return c == 12 ? "__m128" : c == 13 ? "__m128d" : "__m128i";
            }
            if (c == 6 && n != 0) {
                var (u, z) = n % 8 == 0 ? ("s8", 8) : n % 4 == 0 ? ("s4", 4) : n % 2 == 0 ? ("s2", 2) : ("char", 1);
                tdecl["B" + n] = $"struct B{n} {{ {u} q[{n / z}]; }};";
                return "B" + n;
            }
            throw new Unsupported($"type class {c} size {n}");
        }

        /// <summary>an identifier for a decorated name (address names are kept)</summary>
        // rcil2c.py:170
        public string cid(string dec, string pre) {
            if (cn.TryGet(dec, out var got)) return got;
            string? n = ADDRNAME.search(dec)?.g(1);
            if (n is null || used.Has(n)) n = $"{pre}{cn.Count}_{(IDENT.match(dec)?.g(1) ?? "").Cut(0, 24)}";
            used.Add(n);
            return cn[dec] = n;
        }

        /// <summary>alignment MdmSizeBasedAlignment 10197f60 gives a local of n bytes that is declared without one</summary>
        public static long bysize(long n) => n >= 64 ? 16 : n >= 8 ? 8 : n > 1 ? 4 : 1;
        /// <summary>the alignment to write for a local, 0 = none.  getsym 10123ee0 l.361-377 raises a declared local to the size table's alignment, one with an alignment written in the source keeps it.
        /// A temporary of the front end (a function's result, `V3(a, b, c)`) has the natural alignment of its type, a parameter of an inlined function that of its slot, a struct handed over by value 16:
        /// the record says it (+0x30 = log2 + 1)</summary>
        public long align(long b) {
            var d = syms[b];
            if (d.kind is not (3 or 4) || (d.hex ?? "").Length < 0x62) return 0;
            long e = int64(d.hex!.Cut(0x60, 0x62), 16), n = d.tsize ?? 0;
            return e == 0 || e > 5 || n < 2 || 1L << (int)(e - 1) == bysize(n) ? 0 : 1L << (int)(e - 1);
        }

        /// <summary>declaration text (type before the name, suffix behind it) and the member path of every access</summary>
        // rcil2c.py:182
        public (string, string, Dict<(long, long, long), string>) layout(long b, string name) {
            var d = syms[b];
            long cls = d.cls ?? throw new KeyError("cls"), n = d.tsize ?? throw new KeyError("tsize");
            var A = sorted(acc.Get(b) ?? []);
            if (cls is 1 or 2 or 5 or 12 or 13 or 14 && n != 0 && A.All(a => a.Item1 == 0 && a.Item3 <= n)) {
                if (flagbase.Has(b)) {
                    unions.Add(b);
                    string ft = ptype(b) ?? tn((cls, n));
                    var fp = new Dict<(long, long, long), string> { [(0, cls, n)] = ".m.f" };
                    return ($"union U_{name} {{ struct {{ {ft} f; }} m; char all[8]; }}", "", fp);
                }
                return (ptype(b) ?? tn((cls, n)), "", new());
            }
            var mem = A.Where(a => !(a.Item1 == 0 && a.Item2 == 6 && (a.Item3 == 0 || a.Item3 == n))).ToList();
            long al = bind.Has(b) && cls == 6 ? 0 : align(b);
            if (mem.Count == 0) {
                if (n == 0) return ("char", "[]", new());
                return ((al != 0 ? $"__declspec(align({al})) " : "") + tn((6, n)), "", new());    // (the type stays: copies name it)
            }
            long end = 0; bool over = false;
            foreach (var (o, _, z) in mem) {
                over = over || o < end;
                end = max(end, o + max(z, 1));
            }
            n = max(n, end);
            var path = new Dict<(long, long, long), string>(); var L = new Lst<string>();
            string kw;
            if (!over) {
                long at = 0;
                foreach (var (o, c, z) in mem) {
                    if (o > at) L.Add($"char p{at}[{o - at}];");
                    L.Add($"{(z != 0 ? tn((c, z)) : "char")} o{o};");
                    path[(o, c, z)] = ".o" + o;
                    at = o + max(z, 1);
                }
                if (n > at) L.Add($"char p{at}[{n - at}];");
                kw = "struct";
            } else {
                foreach (var (o, c, z) in mem) {
                    string f = $"m{o}_{c}_{z}";
                    L.Add($"struct {{ {(o != 0 ? $"char p[{o}]; " : "")}{(z != 0 ? tn((c, z)) : "char")} f; }} {f};");
                    path[(o, c, z)] = $".{f}.f";
                }
                L.Add($"char all[{n}];");
                kw = "union";
            }
            long pack = 0;
            foreach (var (o, c, z) in mem) {
                long ma = z == 0 ? 1 : c is 12 or 13 or 14 ? 16 : c == 6 ? (z % 8 == 0 ? 8 : z % 4 == 0 ? 4 : z % 2 == 0 ? 2 : 1) : min(z, 8);
                if (o % ma != 0) {
                    long g = ma;
                    while (g > 1 && o % g != 0) g >>= 1;
                    pack = pack == 0 ? g : min(pack, g);
                }
            }
            if (kw == "union") unions.Add(b);
            if (al != 0) {                                      // written inside the braces: the declaration keeps its form
                long i = kw == "union" ? "struct { ".Length : 0;
                L[0] = L[0].Cut(null, i) + $"__declspec(align({al})) " + L[0].Cut(i);
                if (mem.Any(a => min(a.Item3, 8) > al)) pack = pack == 0 ? al : min(pack, al);
            }
            if (pack != 0) {
                L[0] = $"__pragma(pack(push, {pack})) " + L[0];
                L.Add("__pragma(pack(pop))");
            }
            return ($"{kw} U_{name} {{ {" ".Join(L)} }}", "", path);
        }

        /// <summary>name of an object; globals are declared on first use</summary>
        // rcil2c.py:219
        public string obj(long b) {
            if (nm.TryGet(b, out var got)) return got;
            var d = syms.Get(b) ?? throw new Unsupported("unknown object");
            string n = nm[b] = cid(on(d.name) ? d.name! : "g?" + x(b), "g");
            var (ty, suf, path) = layout(b, n);
            ty = aligned(b, ty);
            if (ty.Contains('{')) {
                tdecl["U_" + n] = ty + ";";
                ty = "U_" + n;
            }
            if (vol.Get(b, 0) != 0 && !plain.Has(b)) ty = "volatile " + ty;
            gdecl[n] = $"extern \"C\" {(tls.Has(b) ? "__declspec(thread) " : "")}{ty} {n}{suf};";
            (paths[b], arr[b]) = (path, suf != "");
            return n;
        }

        // ---- expressions: (text, (class, size), precedence level); 1 postfix, 2 unary / cast, 3 * .. 10 |, 13 ?:
        /// <summary>text usable as an operand that binds at least as tightly as `lim`</summary>
        // rcil2c.py:238
        public string wrap(X x, long lim) {
            if (x.p <= lim) return x.t;
            if (x.T.c == 5) {                                                         // written parentheses would leave a 0x517
                // a ?: written as a branch as the argument of np4 would be promoted to a variable (ActualsToFormals 10060930, a value with several definitions); as the value of a function it stays a temporary
                if (forks.Has(x.t) && given(x.t, x.T) is { } whole) return whole;
                need.Add("np" + x.T.n);
                return $"np{x.T.n}({x.t})";
            }
            return $"({x.t})";
        }

        // rcil2c.py:248
        public X cast(X x, Ty want, bool keep514 = false) {
            var have = x.T;
            if (want.c == "P" || want.c == "PC" || want.c == "PF") return ($"({(string)want.c}){(on(F.low) ? wrap(cast(x, S8), 2) : pure(wrap(cast(x, S8), 2)))}", want, 2);
            if (VCAST.TryGet((have.c, want.c), out var f)) return ($"{f}({x.t})", want, 1);
            if (have == want || cls(want) is 6 or 8 or 9 or 12 or 13 or 14 || cls(have) is 6 or 12 or 13 or 14) return x;
            // c1xx folds (s4)(u4)x or (u8)(s8)x onto an inner widening 0x514; cv<have>() preserves the inner 0x514 type
            if (keep514 && x.p == 2 && x.t.StartsWith($"({tn(have)})")) {
                need.Add("cv");
                return ($"({tn(want)})cv<{tn(have)}>({x.t.Cut(tn(have).Length + 2)})", want, 2);
            }
            return ($"({tn(want)}){wrap(x, 2)}", want, 2);
        }
        /// <summary>the class as a number, -1 for a pointer type</summary>
        static long cls(Ty T) => T.c.IsInt ? (long)T.c : -1;

        // rcil2c.py:258
        public X @const(Int v, Ty T) {
            long n = T.n;
            if (T.c == 2) {
                v &= mask(8 * n);
                return n < 4 ? ($"({tn(T)}){v}", T, 2) : (v + (n == 4 ? "u" : "ui64"), T, 1);
            }
            if (n < 4) return ($"({tn(T)}){v}", T, 2);
            if (n == 4) {
                v &= 0xffffffff;
                if (v >= 1L << 31) v -= 1L << 32;
                return v >= 0 ? (str(v), T, 1) : v > -(1L << 31) ? (str(v), T, 2) : ("(-2147483647 - 1)", T, 1);
            }
            if (v == long.MinValue) return ("(-9223372036854775807i64 - 1)", T, 1);
            return (v + "i64", T, v >= 0 ? 1 : 2);
        }

        // rcil2c.py:274
        public X fconst(string hx, Ty T) {
            var raw = Bytes.FromHex(hx).Cut(0, 8);
            double v = raw.F64(0);                            // kept as a double for both sizes
            if (double.IsNaN(v) || double.IsInfinity(v)) {
                bool neg = (raw[7] & 0x80) != 0;
                string e = double.IsInfinity(v) ? (neg ? "-(1e308 * 1e308)" : "(1e308 * 1e308)")
                                                : (neg ? "(1e308 * 1e308 * 0.0)" : "-(1e308 * 1e308 * 0.0)");
                return T.n == 4 ? ($"(f4){e}", T, 2) : (e, T, neg ? 2 : 1);
            }
            string t = T.n == 4 && Math.Abs(v) < 3.4e38 ? Fmt.F("%.9g", v) : Fmt.F("%.17g", v);   // a literal above FLT_MAX is an error
            if (!t.Contains('.') && !t.Contains('e')) t += ".0";
            return (t + (T.n == 4 ? "f" : ""), T, t.StartsWith("-") ? 2 : 1);
        }


        /// <summary>a direct reference to an object or a member of it</summary>
        // rcil2c.py:283
        public X place(rcil.Leaf o, bool lhs = false) {
            long s = o.sym!.Value, b = @base(s);
            string n = obj(b);
            var d = syms.Get(b);
            long off = b != s ? syms.Get(s)?.off ?? 0 : 0;
            Ty T = (o.cls, o.size);
            var paths_ = paths.Get(b);
            if (paths_?.Get((off, o.cls, o.size)) is string p) {
                if (flagbase.Has(b) && ptype(b) is string fpt) return lhs ? (n + p, (fpt, 8), 1) : ($"(s8){n}{p}", T, 2);
                // The front end marks `v.m` of a local object for RdrOpField 100b86e0 -> RdrSetUnionAccess 100b8920 (leaf flag 0x40000, the variable's FE+0x3f bit 6 copied), not a member
                // reached through a reference or an inlined method's `this` (probes runs/low/claude/mprobe m1-m3: `at0(v).m` unmarked, no address taken, the same tuples; front end: probe only).
                // So an access without the mark is written through an inline function that returns the object.  Option RCPR_at0, "0" = off
                // Only for a list the compiler made (the reader's lifted list carries no marks: rclow sets 0x40, there the step is the search's to take), and only for locals:
                // globals and parameters were not probed (review 6)
                if (on_("at0") && !on(F.low) && syms[b].kind == 4 && !unions.Has(b) && ((o.lfl ?? 0) & FLAG) == 0) { need.Add("at0"); return ($"at0({n}){p}", T, 1); }
                return (n + p, T, 1);
            }
            if (flagbase.Has(b) && !lhs && off == 0 && o.cls is 1 or 2 && o.size <= 8 && paths_?.Values.FirstOrDefault() is string fp2) return ($"({tn(T)}){n}{fp2}", T, 2);
            if (subst.TryGet(b, out var got)) return cls(got.T) is 1 or 2 && o.cls is 1 or 2 && got.T != T ? ($"({tn(T)}){wrap(got, 2)}", T, 2) : got;
            bool same = d?.cls == o.cls && d?.tsize == o.size;
            if (same && off == 0 && ptype(b) is string pt) return lhs ? (n, (pt, 8), 1) : ("(s8)" + n, T, 2);
            if (same && off == 0) return o.cls != 6 || !on(paths_) ? (n, T, 1) : ($"*({tn(T)}*)&{n}", T, 2);
            if (off != 0) throw new Unsupported("member access");
            if (d?.cls is 1 or 2 && o.cls is 1 or 2 && !lhs) return ($"({tn(T)}){n}", T, 2);
            return ($"*({tn(T)}*)&{n}", T, 2);
        }

        /// <summary>a volatile access straight to an object that has plain accesses as well. `SubstituteActualAddresses` 1008ba80 L63-87 leaves it: `h(&amp;x)` with `*(volatile T*)p`
        /// in h is an access to x itself, typed like the use, volatile kept. Declaring x volatile would make the plain ones volatile too, so the access gets the cast</summary>
        public bool mixed(rcil.Row r, rcil.Leaf o) => o.k == 2 && MIXED && vol.Get(@base(o.sym!.Value), 0) != 0 && plain.Has(@base(o.sym!.Value)) && side(r, o);
        /// <summary>RC_MIXED=0: such an access is written like a plain one, as before 2026-12-24</summary>
        static readonly bool MIXED = env("RC_MIXED") != "0";
        X within(rcil.Leaf o) {
            long s = o.sym!.Value, b = @base(s), off = b != s ? syms.Get(s)?.off ?? 0 : 0;
            string n = obj(b), p = paths.Get(b)?.Get((off, o.cls, o.size)) ?? "";
            if (p == "" && off != 0) throw new Unsupported("member access");
            return ($"*(volatile {tn((o.cls, o.size))}*)&{n}{p}", (o.cls, o.size), 2);
        }

        // rcil2c.py:306
        public X addr(rcil.Leaf o) => addr(o.sym!.Value);
        public X addr(long s) {
            long b = @base(s);
            if (subst.TryGet(b, out var got)) return ("(s8)&" + wrap(got, 2), S8, 2);     // member access on a returned object
            string n = obj(b);
            if (b != s) {
                var d = syms.Get(s);
                long off = d?.off ?? 0;
                if (paths.Get(b)?.Get((off, d?.cls ?? 6, d?.tsize ?? 0)) is string p) return ($"(s8)&{n}{p}", S8, 2);
                if (off != 0) throw new Unsupported("member address");
            }
            return ($"(s8){(arr.Get(b, false) ? "" : "&")}{n}", S8, 2);
        }

        /// <summary>operands evaluated right to left: the tree was moved by the inline expansion (MoveExpr puts the definition of
        /// every operand in front of the ones before it); a written expression is evaluated left to right</summary>
        // rcil2c.py:321
        public bool turned(rcil.Row r) => order(r) == 1;
        /// <summary>1: the operands of r were calculated right to left (moved), 2: left to right although more than one is calculated (never moved), 0: nothing to see</summary>
        int order(rcil.Row r) {
            if (r.op == 0x552) r = defrow(r.src![0]) ?? r;
            if (r.op is 0x545 or 0x553) return 0;
            var (src, _, by_p) = S.tops(r);
            var w = new Lst<long>();                                                  // as written: the address parts of a load at the load's place
            void put(rcil.Leaf o) { if (defrow(o) is { } q) w.Add(q.i!.Value); }
            foreach (var o in src)
                if (o.k == 1) put(o);
                else if (o.k is 5 or 6) {
                    if (o.@base is long b && by_p.TryGet(b, out var x)) put(x);
                    if (o.index is long i && by_p.TryGet(i, out var y)) put(y);
                }
            if (w.Count <= 1) return 0;
            if (w == sorted(w)) return 2;
            var m = new Lst<long>(r.src!.Select(defrow).Where(q => q is not null).Select(q => q!.i!.Value));   // moved: the raw operand list from its end
            return m == sorted(m, reverse: true) ? 1 : 0;
        }

        /// <summary>the value variable b gets first was calculated left to right: it was never an argument that ActualsToFormals 10060930 moved (MoveExpr 100b8d10
        /// always leaves right to left), but got a variable of its own in front of the call: the object a `const T&amp;` parameter names, or the result of another expanded call</summary>
        bool unmoved(rcil.Row first) {
            for (var q = first; ; ) {
                if (q.op != 0x510 && order(q) == 2) return true;
                var D = (q.src ?? []).Where(o => o.k == 1).Select(defrow).Where(z => z is not null).ToLst(); if (D.Count != 1 || D[0]!.op is 0x545 or 0x553) return false;
                q = D[0]!;
            }
        }

        // rcil2c.py:336
        public X leaf(rcil.Leaf o, Dict<long, rcil.Leaf> by_p, bool vol = false, bool lhs = false, bool cast_ = false) {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();                 // a value that reads itself (a list undone wrongly) ends as an error, not with the process
            long k = o.k;
            Ty T = (o.cls, o.size);
            if (k == 1) {
                var r = defrow(o) ?? throw new Unsupported("undefined temporary");
                X x;
                if (!moving && o.cls < 6 && !plainrows.Has(r.i!.Value) && turned(r)) {
                    moving = true;
                    x = expr(r);
                    moving = false;
                    need.Add("mv");
                    x = ($"mv<{tn(x.T)}>({x.t})", x.T, 1);
                } else x = expr(r);
                return o.cls is 6 or 8 or 9 ? x : cast(x, T, isWide514(r, T));
            }
            if (k == 2) return vol && cast_ ? within(o) : place(o, lhs);
            if (k == 3) return addr(o);
            if (k == 4) {
                if (o.label is not null) throw new Unsupported("label address");
                return ("(s8)&" + func(o.callee ?? throw new KeyError("'callee'"), null, null), S8, 2);
            }
            if (k is 5 or 6) {
                var parts = new Lst<X>();
                if (on(o.msym)) parts.Add(addr(o.msym!.Value));
                void part(long? p, long sh) {
                    if (!on(p)) return;
                    var q = by_p.Get(p!.Value) ?? throw new Unsupported("address part");
                    var x = cast(leaf(q, by_p), S8);
                    parts.Add(sh == 0 ? x : ($"{wrap(x, 3)} * {1L << (int)sh}", S8, 3));
                }
                X? own = on(o.@base) && on(o.index) && !on(o.scale) && by_p.Get(o.@base!.Value) is { } b0 && by_p.Get(o.index!.Value) is { } i0 ? tlsaddr([b0, i0]) ?? tlsaddr([i0, b0]) : null;
                if (own is { } w0) parts.Add(w0);
                else {
                    part(o.@base, 0);
                    part(o.index, o.scale ?? 0);
                }
                if (on(o.disp) || parts.Count == 0) parts.Add((o.disp!.Value + "i64", S8, 1));
                X a = parts.Count == 1 ? parts[0] : (" + ".Join(parts.Select(x => wrap(x, 4))), S8, 4);
                if (k == 6 && on(F.low) && MEMB && parts.Count == 2 && on(o.@base) && !on(o.index) && !on(o.msym) && o.disp > 0) {                    // as a member access: its offset is marked (mark), its sum a pointer
                    need.Add("Z");
                    a = ($"&((Z<{o.disp}>*){wrap(parts[0], 2)})->f", S8, 2);
                }
                if (k == 5) return a;
                if (parts.Count == 1 && o.@base is { } bp && by_p.Get(bp) is { } bq && pointer(bq) is not null) a = (pure(a.t), a.T, a.p);
                if (widened(o, by_p)) a = ($"(s8)&(({tn((6, T.n))}*){wrap(a, 2)})[0]", S8, 2);
                return ($"*({(vol ? "volatile " : "")}{tn(T)}*){wrap(a, 2)}", T, 2);
            }
            if (k == 7) return @const(o.val!.Value, T);
            if (k == 8) return fconst(o.fbytes!, T);
            throw new Unsupported($"leaf kind {k:x}");
        }

        /// <summary>the leaf claims more alignment (+0x3c: log2 + 1) than its size has: the element of an array member, whose
        /// index has been folded away</summary>
        // rcil2c.py:385
        public bool widened(rcil.Leaf o, Dict<long, rcil.Leaf> by_p) {
            long n = o.size switch { 1 => 1, 2 => 2, 4 => 3, _ => 0 };
            if (n == 0 || F.opt != true || o.cls == 6 || (o.hex ?? "").Length < 0x80) return false;
            if (Bytes.FromHex(o.hex!).U32(0x3c) <= n) return false;
            var q = o.@base is long b && by_p.TryGet(b, out var l) && l.k == 1 ? defrow(l) : null;
            if (q is not null && q.op == 0x52c)
                foreach (var y in S.tops(q).Item1)
                    if (defrow(y)?.op is 0x52e or 0x530) return false;                // the index is still there
            return true;
        }

        // rcil2c.py:403
        public static Int? constval(rcil.Leaf o) => o.k == 7 ? o.val : null;

        /// <summary>a vector straight from an intrinsic, a function or one of the casts between vector types (these are intrinsics to the front end)</summary>
        bool returned(rcil.Row r) {
            var o = S.tops(r).Item1[0];
            if (r.op == 0x510 && defrow(o) is { } q) (r, o) = (q, q.op == 0x514 ? S.tops(q).Item1[0] : o);
            return r.op is 0x553 or 0x545 || r.op == 0x514 && VCAST.Has((o.cls, r.ty >> 12 & 0x1f));
        }

        /// <summary>what a temporary that was put in directly (temps) was set to</summary>
        rcil.Leaf? defval(rcil.Leaf o) => o.k == 2 && on(o.sym) && occ.Get(o.sym!.Value) is { Count: 2 } u && moved!.Has(u[0]) ? S.tops(rowat(u[0])).Item1[0] : null;

        /// <summary>value of a constant argument (arguments go through a 0x50d temporary)</summary>
        // rcil2c.py:406
        public Int? argconst(rcil.Leaf o) {
            var r = defrow(o);
            return constval(r is not null && r.op == 0x50d ? S.tops(r).Item1[0] : o);
        }

        // rcil2c.py:411
        public rcil.Row? defrow(rcil.Leaf o) => o.k == 1 && o.sym is long s ? S.defs.Get(S.key(s)) : null;

        /// <summary>relation of a compare tuple</summary>
        // rcil2c.py:414
        public X cond(rcil.Row r, long rel) {
            var (src, _, by_p) = S.tops(r);
            var T = rty(r);
            if (src.Count != 2) throw new ValueError("operands of a compare");
            if (r.cases is { Count: > 0 } g) {                                        // rclow.ranges: both ends of a range (GoptRangeCmpFold 10155b40) or every value (BtCodeGen 10043d60)
                string v = wrap(cast(leaf(src[0], by_p), T), 5); bool within = (rel & 0xff) == 5;
                string num(Int x) => wrap(@const(x, T), 5);
                if (g.Count > 1) return (string.Join(within ? " || " : " && ", g.Select(q => $"{v} {(within ? "==" : "!=")} {num(q.Item1)}")), S4, within ? 12 : 11);
                return within ? ($"{v} >= {num(g[0].Item1)} && {v} <= {num(g[0].Item2)}", S4, 11) : ($"{v} < {num(g[0].Item1)} || {v} > {num(g[0].Item2)}", S4, 12);
            }
            string a = wrap(cast(putin(r, false).a ? given(src[0]) : leaf(src[0], by_p), T), 5), b = wrap(cast(leaf(src[1], by_p), T), 5);
            return ($"{a} {REL[rel & 0xff]} {b}", S4, 7);
        }

        /// <summary>&amp;x of a thread-local x, or None</summary>
        // rcil2c.py:421
        public X? tlsaddr(Lst<rcil.Leaf> src) {
            var q = defrow(src[1]);
            if (q is null || q.op != 0x514) return null;
            if (src[0].k == 1 && defrow(src[0]) is { op: 0x510 or 0x512 } ld && S.tops(ld).Item1 is { Count: 1 } ls && ls[0].k == 6) src = [ls[0], src[1]];      // the block of the thread, read once for several variables (rcun repeats the load in front of each)
            if (src[0].k != 6) return null;
            var s = S.tops(q).Item1;
            if (s[0].k != 3) return null;
            int rows = 0; var todo = new Lst<rcil.Leaf> { src[0] }; bool hit = false;
            while (todo.Count > 0 && rows < 12) {                                     // the array access holds the parameterless intrinsic 0xb9e
                var o = todo.Pop();
                rows += 1;
                if (o.k == 6) {
                    if (leafat(o.@base ?? 0) is { } b) todo.Add(b);
                    continue;
                }
                var r = defrow(o);
                if (r is null) continue;
                if (r.op == 0x553 && r.intr == 0xb9e) {
                    hit = true;
                    break;
                }
                todo.Extend(S.tops(r).Item1);
            }
            if (!hit) return null;
            tls.Add(@base(s[0].sym!.Value));
            return addr(s[0]);
        }

        /// <summary>an operand record by its address</summary>
        // rcil2c.py:450
        public rcil.Leaf? leafat(long p) {
            if (_at is null) {
                _at = new();
                foreach (var r in F.rows) if ((r.fl & 1) != 0) foreach (var o in r.src!.Concat(r.dst!)) _at[o.p!.Value] = o;
            }
            return _at.Get(p);
        }

        /// <summary>the mark the reader of the back end leaves on a constant: 0x1e = offset of a member access (RdrOpField 100b86e0), 0x1f = element size of a subscript (RdrOpIndex 10176030), 0 = plain; null in a list
        /// that was lifted from the bytes.  GoptConstantFold 10061140 and OptApplyIntArith 10061980 leave a marked constant alone until Vectorize_Finish 1009b380 takes the marks off and folds again, so
        /// what the first passes fold, move and put in order depends on it (record: rc path; `&v + 56` with the mark is not folded, a cast to a base class is)</summary>
        static readonly bool MEMB = env("RCPR_memb") == "1";
        static long? mark(rcil.Leaf o) => o.k == 7 && on(o.hex) && o.hex!.Length >= 0x20 && on_("marks") ? int64(o.hex.Cut(0x1e, 0x20), 16) & 0x1f : null;

        /// <summary>X + #c and X + #size * #index: which member / element / accessor form the front end read</summary>
        // rcil2c.py:456
        public X? address_sum(rcil.Row r, Lst<rcil.Leaf> src, Dict<long, rcil.Leaf> by_p) {
            bool flag = r.dst!.Count > 0 && ((r.dst[0].lfl ?? 0) & FLAG) != 0;
            if (constval(src[1]) is Int c) {
                bool plain = src[0].k == 2, nest = src[0].k == 3;
                if (defrow(src[0]) is { } p) {
                    var s = S.tops(p).Item1;
                    nest = p.op == 0x52c && constval(s[1]) is not null || p.op == 0x510 && s[0].k == 3;
                }
                var x = cast(leaf(src[0], by_p), S8);
                if (flag && on_("unionacc") && mark(src[1]) is { } mu) {
                    // RdrSetUnionAccess 100b8920, asked by RdrOpField 100b86e0 for every member of a union: behind a calculated address the flag is always set, behind a plain variable the
                    // variable's own bit is copied (front-end symbol +0x3f bit 6, so mostly none).  RdrBinaryOp hands it on through sums.  A sum without the mark 0x1e is no member access:
                    // the way to a member of a base class, which carries the flag behind a calculated address, union or not (probe un/u3.cpp)
                    if (mu != 0x1e) { if (!plain && c > 0) { need.Add("Dd"); return ($"(s8)&((Dd<{c}>*){wrap(x, 2)})->f", S8, 2); } flag = false; }
                    else if (!plain && c >= 0) { need.Add("Zu"); return ($"(s8)&((Zu<{c}>*){wrap(x, 2)})->f", S8, 2); }
                }
                if (!flag && c > 0 && mark(src[1]) is { } mk) {
                    if (mk == 0x1e) {
                        need.Add("Z");
                        // RdrSetUnionAccess 100b8920 copies FE+0x3f bit 6 from a plain union member, setting 0x40000: use fa<c>() when layout() turned a plain object into a union
                        if (plain && !unions.Has(@base(src[0].sym!.Value))) return ($"(s8)&((Z<{c}>*){x.t})->f", S8, 2);
                        need.Add("fa");
                        return ($"fa<{c}>({x.t})", S8, 1);
                    }
                    if (nest) { need.Add("fo"); return ($"fo<{c}>({x.t})", S8, 1); }          // a cast to a base class, or a sum of pointers behind a parameter
                    return null;
                }
                if (flag && c >= 0) {
                    if (plain) {
                        // RdrSetUnionAccess 100b8920 copies FE+0x3f bit 6 from a plain union member, setting 0x40000 without fr<c>()
                        if (unions.Has(@base(src[0].sym!.Value))) {
                            need.Add("Z");
                            return ($"(s8)&((Z<{c}>*){x.t})->f", S8, 2);
                        }
                        need.Add("Z"); need.Add("fr");
                        return ($"fr<{c}>({leaf(src[0], by_p, lhs: true).t})", S8, 1);
                    }
                    need.Add("Z");
                    if (src[0].k == 3 && c > 0 && on_("addrsum")) {      // the front end folds &v.m into the address; the sum is left when an inline function's pointer became &v behind it (putin)
                        need.Add("fa");
                        return ($"fa<{c}>({x.t})", S8, 1);
                    }
                    return ($"(s8)&((Z<{c}>*){wrap(x, 2)})->f", S8, 2);
                }
                if (c == 0 && plain) {
                    need.Add("Z");
                    return ($"(s8)&((Z<0>*){x.t})->f", S8, 2);
                }
                if (c == 0 || nest) {
                    if (c >= 0) { need.Add("Z"); need.Add("fa"); } else need.Add("fo");
                    return ($"{(c >= 0 ? "fa" : "fo")}<{c}>({x.t})", S8, 1);
                }
                return null;
            }
            var q = defrow(src[1]);
            // an element of an array whose address is read from memory, the address of that place being calculated: `T& operator[](int i) { return m_data[i]; }`.  The value of an expanded function takes the place of the call (SubstituteReturnExpr 10191ac0) and
            // MoveExpr 100b8d10 goes through the operands of its instruction from left to right, each one's calculation in front of the one before: the parts of an address stand behind the other operand in that list, so here the base comes first and the index second.
            // With the base calculated and not read (`fa` alone) it is the other way round: such an element is written inside the statement (inner)
            X? element(string type, string index, bool fix = false) {
                if (on(F.low) || moving || whole || order(r) != 2 || ELEMENTOF.match(cast(leaf(src[0], by_p), S8).t) is not { } e || e[1] is null) return null;
                string h = fix ? "ixc" : "ix"; need.Add("Z"); need.Add(h);
                return (fix ? $"{h}<{e.g(2)}, {type}, {index}>({e.g(3)})" : $"{h}<{e.g(2)}, {type}>({e.g(3)}, {index})", S8, 1);
            }
            if (q is not null && q.op == 0x52e) {
                var (m, _, by2) = S.tops(q);
                if (on_("rdridx") && constval(m[1]) is Int k && k > 0 && constval(m[0]) is null && (kept(q) || mark(m[1]) == 0x1f)) {
                    // only in the index of a subscript RdrBinaryOp 10148f10 leaves `x - 0`, `x * 1`, `(x + c1) + c2` as they are (putin).  The value of a parameter
                    // (`p + (x - kk<T, 0>())`) gives the same list: a choice, [] is the plain form
                    var x = cast(leaf(src[0], by_p), S8);
                    inidx += 1;
                    string at = cast(leaf(m[0], by2), rty(q)).t;
                    inidx -= 1;
                    if (element(tn((6, (long)k)), at) is { } el) return el;
                    return ($"(s8)&(({tn((6, (long)k))}*){wrap(x, 2)})[{at}]", S8, 2);
                }
                if (m.All(y => constval(y) is not null) && constval(m[0]) > 0) {
                    var x = cast(leaf(src[0], by_p), S8);
                    if (element(tn((6, (long)constval(m[0])!.Value)), $"{constval(m[1])!.Value}", true) is { } el) return el;
                    return ($"(s8)&(({tn((6, (long)constval(m[0])!.Value))}*){wrap(x, 2)})[{constval(m[1])!.Value}]", S8, 2);
                }
                if (constval(m[1]) == 1 && constval(m[0]) is null) {
                    var x = cast(leaf(src[0], by_p), S8);
                    return ($"(s8)&((u1*){wrap(x, 2)})[{leaf(m[0], by2).t}]", S8, 2);
                }
            }
            return tlsaddr(src);
        }

        /// <summary>which constants of `a op b` cannot be plain constants of the text, because the list would come out another way.  Read whole: RdrBinaryOp 10148f10 (reader of the back end; every
        /// operator and compare, third parameter 0), crush_bcons_worker 100bd290 (front end).
        /// * two constants: the front end works them out (a quotient by 0 excepted);
        /// * a constant in front of + * &amp; | ^: the reader puts it behind, always;
        /// * behind the operator + - | ^ &lt;&lt; >> 0, * / 1, &amp; with all ones of the type: the reader leaves the operation out; | with all ones: only the constant is left;
        /// * `(x + c1) + c2` with one type for both sums (EquivType 100cce90: class, sign and size): the reader adds the constants.  Differences and products are not joined.
        /// The last two not inside the index of a subscript at any depth (stream operator 0x28, second operand) and not for the offset a member access adds itself (0x27).  `x * 0`, `x &amp; 0`, `x % 1` stay.
        /// Such a constant was none to the reader: it was put in later for a parameter of an expanded function (SubstituteActualAddresses 1008ba80) or was its value.  Written kk&lt;T, c>()</summary>
        (bool a, bool b) putin(rcil.Row r, bool index, int deep = 0) {
            var src = S.tops(r).Item1; Ty T = rty(r); long op = r.op;
            if (!FROMCALL || on(F.low) || src.Count != 2 || op != 0x53d && !BIN.Has(op) || cls(op == 0x53d ? (src[0].cls, src[0].size) : T) is not (1 or 2)) return (false, false);
            Int? a = constval(src[0]), b = constval(src[1]);
            if (op == 0x53d) return (a is not null && b is not null, false);
            bool first = a is not null && (b is not null || op is 0x52c or 0x52e or 0x531 or 0x532 or 0x533);
            if (b is not Int c || index) return (first, false);
            Int ones = Py.mask(8 * src[1].size);
            bool gone = op switch { 0x52c or 0x52d or 0x530 or 0x533 or 0x537 => c == 0, 0x52e or 0x534 => c == 1, 0x531 => (c & ones) == ones, 0x532 => c == 0 || (c & ones) == ones, _ => false };
            return (first, gone || op == 0x52c && a is null && inner(src[0]) is { op: 0x52c } q && S.tops(q).Item1 is { Count: 2 } t && constval(t[1]) is not null && deep < 64 && !putin(q, false, deep + 1).b &&
                (cls((t[0].cls, t[0].size)), t[0].size) == (cls(T), T.n));
        }
        /// <summary>the operation whose text stands for this operand, copies left out</summary>
        rcil.Row? inner(rcil.Leaf o) {
            for (int n = 0; n < 8; n++) {
                var r = defrow(o);
                if (r is null && o.k == 2 && on(o.sym) && occ.Get(o.sym!.Value) is { Count: 2 } u && moved!.Has(u[0])) r = rowat(u[0]);
                if (r is null || r.op is not (0x510 or 0x50d) || S.tops(r).Item1 is not { Count: > 0 } s) return r;
                o = s[0];
            }
            return null;
        }
        /// <summary>is the text that is written now the index of a subscript?</summary>
        long inidx;
        /// <summary>RC_GIVEN=0: such constants are written as they are, as before 2026-12-24</summary>
        static readonly bool FROMCALL = env("RC_GIVEN") != "0";
        X given(rcil.Leaf o) { need.Add("kk"); Ty T = (o.cls, o.size); return ($"kk<{tn(T)}, {rclow.sx(o.val!.Value, 8)}>()", T, 1); }

        /// <summary>the row with this number: a captured list counts from 1, a lifted one from 0</summary>
        rcil.Row rowat(long i) => F.rows[i - (F.rows[0].i ?? 0)];

        /// <summary>the tree under a scaled index holds an operation that RdrBinaryOp 10148f10 would have dropped or joined anywhere else (putin)</summary>
        bool kept(rcil.Row q) => tree(q).Select(rowat).Any(r => r.i != q.i && putin(r, false).b && !(r.op == 0x52e && scale(r)));
        /// <summary>an index of a ring, `(x + C) & (N - 1)` with the C the mask would have changed (OptPushCstMask 1016fa40): the source holds the remainder in a variable that an assertion reads, `i = (x + C) % N; __assume(i < N);`.
        /// The reader inside the assumption (0x58d) keeps GoptSingleUseCopyProp 1010c770 away from i until GoptRemoveAssumes 10155fc0 at the end of GlobalOptimize 1009c270; the mask is built on a variable then and is not
        /// handed down, and AddrModes 10062620 finds a named variable under `i + C2`: `lea r,[r+C2]` (rc_passes 67)</summary>
        X? wrapped(rcil.Row r, Ty T, Lst<rcil.Leaf> src, Dict<long, rcil.Leaf> by_p) {
            if (src.Count != 2 || constval(src[1]) is not Int m || src[0].size is not (4 or 8)) return null;
            need.Add("wr");
            Ty S0 = (2, src[0].size);
            return ($"wr<{tn(T)}, {(ulong)(m + 1)}, {tn(S0)}>({cast(leaf(src[0], by_p), S0).t})", T, 1);
        }
        /// <summary>a multiplication that is the scale of a further index</summary>
        bool scale(rcil.Row r) => F.rows.Any(p => p.op == 0x52c && (p.fl & 1) != 0 && S.tops(p).Item1 is { Count: 2 } s && defrow(s[1]) is { } d && d.i == r.i);

        // rcil2c.py:492
        public X expr(rcil.Row r) {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();                 // a value that reads itself (a list undone wrongly) ends as an error, not with the process
            var (src, _, by_p) = S.tops(r);
            long op = r.op; var T = rty(r); long c = r.ty >> 12 & 0x1f;
            if (on_("rdrref") && op == 0x525 && src[0].k == 2 && r.dst!.Count > 0 && (r.dst[0].k == 1 || moved!.Has(r.i!.Value))) {
                // RdrAssign 100a6be0 puts a struct value into a temporary only when it is read through a pointer: here the pointer
                // was a reference bound to the variable, which the inliner has put in since
                need.Add("rr");
                return ($"rr({leaf(src[0], by_p).t})", T, 1);
            }
            if (op is 0x510 or 0x50d or 0x524 or 0x525 or 0x527 or 0x511 && src.Count == 1) return leaf(src[0], by_p, vol: op is 0x511 or 0x527, cast_: op == 0x511 && mixed(r, src[0]));
            if (F.wraps is { } W) {
                if (W.Has(r.p!.Value) && wrapped(r, T, src, by_p) is X w1) return w1;
                if (op == 0x514 && src.Count == 1 && c == 2 && r.ty % 0x1000 == 8 && src[0].k == 1 && defrow(src[0]) is { } wq && W.Has(wq.p!.Value)) { var (ws, _, wb) = S.tops(wq); if (wrapped(wq, T, ws, wb) is X w2) return w2; }
            }
            if (op == 0x514 && src.Count == 1 && VCAST.TryGet((src[0].cls, T.c), out var vc)) {
                vec = true;
                return ($"{vc}({leaf(src[0], by_p).t})", T, 1);
            }
            if (op == 0x514 && src.Count == 1) {
                var o = src[0]; Ty S0 = (o.cls, o.size);
                if (o.k == 7) {
                    need.Add("kk");
                    return ($"({tn(T)})kk<{tn(S0)}, {o.val!.Value}>()", T, 2);
                }
                var q = defrow(o);
                if (q is not null && q.op == 0x514 && c < 5 && o.cls < 5 && T.n > o.size) {
                    var (z, _, by2) = S.tops(q);
                    var w = z[0];
                    if (w.cls < 5 && o.size > w.size && w.k != 7) {
                        need.Add("cv");
                        return ($"({tn(T)})cv<{tn(S0)}>({leaf(w, by2).t})", T, 2);
                    }
                }
                return ($"({tn(T)}){wrap(leaf(o, by_p), 2)}", T, 2);
            }
            if (op == 0x517 && src.Count == 1) return ($"({leaf(src[0], by_p).t})", T, 1);
            if (src.Count == 1 && rcil0.UNOP.TryGet(op, out var un)) {
                string t = wrap(cast(FROMCALL && !on(F.low) && constval(src[0]) is not null ? given(src[0]) : leaf(src[0], by_p), T), 2);      // -c, ~c: worked out by the front end (RdrUnaryOp 10164be0 does not)
                return ($"{un}{(t.StartsWith("-") ? " " : "")}{t}", T, 2);
            }
            if (src.Count == 2 && BIN.TryGet(op, out var bin)) {
                if (op == 0x52c && T == S8 && address_sum(r, src, by_p) is X got) return got;
                if (bitfield(r, T, src, by_p) is X bfGot) return bfGot;
                long lv = LEVEL[bin];
                var (ka, kb) = putin(r, inidx > 0);
                string a = wrap(cast(ka ? given(src[0]) : leaf(src[0], by_p), T, !ka && isWide514(defrow(src[0]), T)), lv);
                var b = kb ? given(src[1]) : leaf(src[1], by_p);
                if (op is not (0x530 or 0x537)) b = cast(b, T, !kb && isWide514(defrow(src[1]), T));
                string t = $"{a} {bin} {wrap(b, lv - 1)}";
                return T.n < 4 ? ($"({tn(T)})({t})", T, 2) : (t, T, lv);
            }
            if (op == 0x552 && src.Count == 3) return question(r, src, by_p, T);
            if (op == 0x553) return intrinsic(r, src, by_p, T);
            if (op == 0x545) return call(r);
            throw new Unsupported($"operation {op:x3}");
        }

        // rcil2c.py:538
        public X question(rcil.Row r, Lst<rcil.Leaf> src, Dict<long, rcil.Leaf> by_p, Ty T) {
            long code = S.relcode(r);
            var q = defrow(src[0]);
            if (q is null || q.op != 0x53d) throw new Unsupported("question without a compare");
            var x = (code & 0x100) != 0 ? not(q, code & 0xff) : cond(q, code);
            if (constval(src[1]) == 1 && constval(src[2]) == 0) return ($"({tn(T)}){wrap(x, 2)}", T, 2);
            var a = cast(leaf(src[1], by_p), T);
            var b = cast(leaf(src[2], by_p), T);
            return ($"{wrap(x, 12)} ? {wrap(a, 12)} : {wrap(b, 12)}", T, 13);
        }

        /// <summary>a condition with the bit of the operator `!`: 0x1a in RdrGetTuples 10129be0 inverts the relation of the compare in front of it and flips the bit,
        /// RdrQuestionOp 10112720 hands both on to the choice.  (A bare value is `x != 0` before that: RdrGetCondCode 1008c880.)  Under /fp:precise the bit
        /// decides on which side of an order test an unordered result falls (LoCorrectRelativeCCForNanCompare 10186360)</summary>
        X not(rcil.Row q, long rel) {
            var (src, _, by_p) = S.tops(q);
            if (rel == 1 && src.Count == 2 && q.cases is not { Count: > 0 } && src[1].cls != 5 && constval(src[1]) == 0) return ("!" + wrap(cast(leaf(src[0], by_p), rty(q)), 2), S4, 2);
            return ($"!({cond(q, INV[rel]).t})", S4, 2);
        }

        // rcil2c.py:554
        public X intrinsic(rcil.Row r, Lst<rcil.Leaf> src, Dict<long, rcil.Leaf> by_p, Ty T) {
            if (r.intr == 0xbb6 && on(argconst(src[1])) && argconst(src[2]) == 0x52e) {
                need.Add("sat");                                                      // size of a new T[n]: product with overflow check
                return ($"sat<{argconst(src[1])!.Value}>({cast(leaf(src[0], by_p), U8).t})", U8, 1);
            }
            if (r.intr == 0xbb6 && argconst(src[1]) is Int ck && (ck == 4 || ck == 8 || ck == 16) && argconst(src[2]) == 0x52c) {              // and with the place for the number of elements in front
                string hk = ck == 8 ? "sata" : "sata" + ck;
                need.Add(hk); string e = leaf(src[0], by_p).t; var m = System.Text.RegularExpressions.Regex.Match(e, @"^sat<(\d+)>\((.*)\)$");
                return (m.Success ? $"{hk}<{m.Groups[1].Value}>({m.Groups[2].Value})" : $"{hk}<1>({cast(leaf(src[0], by_p), U8).t})", U8, 1);
            }
            if (r.intr == 0xbb7) {                                                        // the first element of a splatted value (rclow.Lift.splatted)
                need.Add("s1r");
                string e = leaf(src[0], by_p).t;
                return ($"s1r({ELEMENT.Replace(e, m => m.Groups[1].Success ? m.Groups[1].Value + ".m128_f32[0]" : $"{m.Groups[2].Value}.m128_f32[{int.Parse(m.Groups[3].Value) / 85}]")})", (5, 4), 1);
            }
            if (r.intr == 0xbb8) {                                                        // the value of an update of a volatile place (rclow.Lift.volup)
                string m = $"*(volatile {tn(T)}*){wrap(leaf(src[0], by_p), 2)}"; long o = (long)argconst(src[2])!.Value;
                if (argconst(src[1]) == 1 && o is 0x52c or 0x52d) return ((o == 0x52c ? "++" : "--") + m, T, 2);
                return ($"({m} {BIN[o]}= {leaf(src[1], by_p).t})", T, 1);
            }
            if (r.intr == 0x10 && src.Count == 1) {                                          // the double function on a float: the optimizer has taken the conversions around it away (the front end has no number for fabsf of its own)
                fdecl["fabs"] = "extern \"C\" double __cdecl fabs(double);"; intr = true;
                return ($"(f4)fabs((f8){wrap(leaf(src[0], by_p), 2)})", (5, 4), 2);
            }
            var d = intrin(r.intr) ?? throw new Unsupported($"intrinsic {r.intr ?? 0:x}");
            string fn = (string)d["name"], ret = (string)d["ret"];
            var args = new Lst<string>(d["args"].As<Lst<Val>>()!.Select(t => (string)t));
            var al = new Lst<Int?>(src.Skip(args.Count).Select(argconst));
            bool returned1 = false;
            if (al.Count > 0) {                                                       // memset / memcpy / memcmp: alignments of the pointed-to types
                long np = count(args, t => t.EndsWith("*"));
                if (al.Count > np || src.Count < args.Count || al.Any(x => x is not Int v || !ALIGNED.Has(v))) throw new Unsupported($"intrinsic {fn} with {src.Count} operands");
            } else if (src.Count != args.Count) throw new Unsupported($"intrinsic {fn} with {src.Count} operands");
            intr = true;
            if (!fn.StartsWith("_") || fn is "_abs64" or "_alloca") fdecl[fn] = $"extern \"C\" {ret} __cdecl {fn}({", ".Join(args)});";
            var a = new Lst<string>();
            bool isStrIntr = fn is "strcmp" or "strlen" or "strcpy" or "strcat" or "memcmp";
            foreach (var (o, t) in zip(src, args)) {
                if (isStrIntr && t.EndsWith("*") && strlit(o) is string sl) { a.Add(sl); continue; }
                // C++ implicitly converts float -> double for `double` intrinsic args (e.g. fabs(v29 - v35)) without parens/np4/op_517
                if (!on(F.low) && t == "double") {
                    var o0 = defrow(o) is { op: 0x50d } q0 ? S.tops(q0).Item1[0] : o;
                    if (defrow(o0) is { op: 0x514 } q1 && rty(q1) == ((Val)5L, 8L) && S.tops(q1).Item1 is { Count: 1 } q1s && q1s[0].cls == 5 && q1s[0].size == 4) {
                        a.Add(leaf(q1s[0], S.tops(q1).Item3).t);
                        continue;
                    }
                }
                bool wasMoving = moving;
                if (!moving && !on(F.low) && r.intr is 0xe6 or 0x10 && turned(argument(o)) && hasAddrLoad(o)) returned1 = moving = true;
                var x = leaf(o, by_p);
                moving = wasMoving;
                if (t.EndsWith("*") && al.Count > 0) a.Add($"({ALIGNED[al.Pop(0)!.Value]}*){wrap(x, 2)}");
                else if (VTYPE.TryGet(t, out long v)) a.Add(x.T.c == v ? x.t : x.T.c == 5 ? vcast(v, $"{(x.T.n == 8 ? "_mm_set_sd" : "_mm_set_ss")}({x.t})", x.T.n == 8 ? 13 : 12) : $"{VCAST[(x.T.c, v)]}({x.t})");       // a scalar where a whole vector is read
                else if (t == "jmp_buf") { a.Add($"(_JBTYPE*){wrap(x, 2)}"); sjmp = true; }        // setjmp.h: jmp_buf is an array of _JBTYPE
                else a.Add(x.T.c == 5 ? x.t : $"({t}){wrap(x, 2)}");
            }
            if (r.intr is long ik && REVINTR.Has(ik) && a.Count == 2) (a[0], a[1]) = (a[1], a[0]);
            string s = $"{fn}({", ".Join(a)})";
            if (returned1 && given(s, T) is { } whole) s = whole;
            if (on(F.low) && fn == "_mm_set_ps1" && re.match(@"^-?[\d.]+(?:e[-+]?\d+)?f$", a[0]) is not null) s = $"_mm_load_ps1(&(const float&){a[0]})";      // Lift.vectors
            if (VTYPE.TryGet(ret, out long rv) && cls(T) is 12 or 13 or 14 && T.c != rv) s = $"{VCAST[(rv, T.c)]}({s})";
            return cls(T) is 1 or 2 ? ($"({tn(T)}){s}", T, 2) : (s, T, 1);
        }

        static readonly Rx BODILESS = re.compile(@"^extern ""C"" (void|P|PC|s8|u8|s4|u4|s2|u2|s1|u1|f4|f8) (\w+\([^()]*\));$");
        static readonly Rx PLACE = re.compile(@"^\*\((\w+)\*\)(&.*)$");
        bool whole; static readonly bool INNER = env("RC_INNER") != "0";
        static readonly Rx CALLS = re.compile(@"\b(?:h\d+|x\d+_\w*|FUN_\w+|mv|np4|np8|ix|ixc|st|fr|fo|rr|cv|wr|bf|sat\w*)\b[<(]|->v\(|\(\*\)\("), LOCALSET = re.compile(@"^(v\d+) = (.*);$");
        /// <summary>a statement of an expanded function.  `x + 0`, or a sum with a constant that is not folded into the one below it, is a member of an object whose address was handed over (`fa<N>(address)`): the function reads its parameter there, and the address goes
        /// directly in front of that place (RewriteFormals 100b99e0).  With `fa` as a function of its own its value would move in front of the instruction that reads it (CleanupInlinee 100a38c0 -> MoveExpr 100b8d10), behind everything else of the statement.
        /// So the whole statement goes into a function that gets the addresses.  An address read from memory cannot be handed over that way: the statement's own store or call would keep it in a variable (ExamineInlinee 100bb180)</summary>
        Val? inner(rcil.Row r, Lst<rcil.Leaf> src, Lst<rcil.Leaf> dst, Dict<long, rcil.Leaf> by_p) {
            if (!INNER || on(F.low) || r.op is not (0x510 or 0x553) || plainrows.Has(r.i!.Value) || tree(r).Any(i => rowat(i).src is not null && order(rowat(i)) == 1)) return null;
            { var t = tree(r); if (!t.Any(i => i != r.i!.Value && forked(rowat(i))) && !forked(r, true)) return null; }      // one calculation behind the other: the address is in front either way
            whole = true; string line; try { if (statement(r, src, dst, by_p).As<string>() is not { } l) return null; line = l; } finally { whole = false; }
            if (!line.Contains("fa<") || !line.EndsWith(";") || line.Count(c => c == ';') != 1) return null;
            var pr = new Lst<string>(); var arg = new Lst<string>(); string body = line; int from = 0;
            while (body.IndexOf("fa<", from) is var a and >= 0) {
                int b = body.IndexOf(">(", a), d = 0, e = b + 1; for (; e < body.Length; e++) { if (body[e] == '(') d++; else if (body[e] == ')' && --d == 0) break; }
                string X = body[(b + 2)..e]; if (X.Contains("fa<") || X.Contains("*(") || CALLS.Is(X)) return null;
                string p = "p" + (pr.Count + 1); pr.Add("s8 " + p); arg.Add(X); body = body[..a] + $"(s8)&((Z<{body[(a + 3)..b]}>*){p})->f" + body[(e + 1)..]; from = a + 1;
            }
            if (CALLS.Is(body)) return null;
            string type = "void", front = "", text = body; if (LOCALSET.match(body) is { } m) { text = $"return {m.g(2)};"; front = m.g(1) + " = "; if (AVT.findall(m.g(2)).Contains(m.g(1))) return null; }
            else if (!body.StartsWith("*(") && !body.StartsWith("_mm")) return null;
            var name = new Dict<string, long>(); foreach (long b in locals + formals) name[nm[b]] = b;
            if (front != "") { long c = name[front[..^3]]; if (syms[c].size > 8) return null;      // a value of 16 bytes comes back through memory: one copy more
                if (!unaligned(decls[c]).EndsWith(" " + front[..^3])) return null; type = unaligned(decls[c]).Cut(0, -front.Length + 2); }
            foreach (string n in sorted(set(AVT.findall(text)), n => (n[0], int64(n.Cut(1))))) {
                if (!name.TryGet(n, out long c) || arr.Get(c, false) || !decls.TryGet(c, out var d) || unaligned(d) is not { } t || !t.EndsWith(" " + n) || syms[c].cls > 5 && !taken.Has(c)) return null;
                pr.Add(syms[c].cls > 5 || taken.Has(c) ? t.Cut(0, -n.Length) + "&" + n : t); arg.Add(n);
            }
            string h = "h" + (helpers.Count + 1); hout[h] = new(); hreads[h] = new(pr.Select(x => reads(re.findall(@"\w+", x).Last(), [text]))); if (kills([body])) hkills.Add(h); need.Add("Z");
            helpers.Add($"static __forceinline {type} {h}({", ".Join(pr)})\n{{\n    {text}\n}}");
            return $"{front}{h}({", ".Join(arg)});";
        }
        /// <summary>a store whose value is calculated in front of its address.  Written as an assignment the address comes first; in an expanded function with both as parameters RewriteFormals 100b99e0 puts in the sources of an instruction first, then the destinations, each one's
        /// calculation directly in front of the instruction.  The value reads no memory and no variable whose address is known: the store itself would keep it in a variable (InstrKills 100bb710)</summary>
        /// <summary>two of the row's operands (with those of the address it writes to) are calculated</summary>
        bool forked(rcil.Row q, bool dst = false) {
            int n = 0; foreach (var o in (q.src ?? []).Concat(dst ? q.dst ?? [] : [])) if (defrow(o) is not null) n++;
            return n > 1;
        }
        /// <summary>a calculation from constants and variables whose address is not known, with one calculated operand at most: moved into the place that reads it (MoveExpr 100b8d10) two of them would come out from right to left</summary>
        bool simple1(long i) {
            var q = rowat(i); if (q.op is 0x545 or 0x553 || q.intr is not null || (q.src ?? []).Count(o => defrow(o) is not null) > 1) return false;
            return (q.src ?? []).All(o => o.k != 6 && (!on(o.sym) || defrow(o) is not null || @base(o.sym!.Value) is var b && (locals.Contains(b) || formals.Contains(b)) && !taken.Has(b)));
        }
        bool behind(rcil.Row r, rcil.Leaf d) {
            if (on(F.low) || r.op != 0x510 || d.k != 6) return false; var (vs, _, by) = S.tops(r); long first = long.MaxValue, last = -1;
            foreach (long? p in new[] { d.@base, d.index }) if (on(p) && by.TryGet(p!.Value, out var o) && defrow(o) is { } q) first = Math.Min(first, tree(q).Min());
            if (vs.Count != 1 || defrow(vs[0]) is not { } w || hasAddrLoad(vs[0]) || !tree(w).All(simple1)) return false; last = w.i!.Value;
            return last >= 0 && first < long.MaxValue && last < first;
        }
        /// <summary>the row that calculates an argument</summary>
        rcil.Row argument(rcil.Leaf o) { var q = defrow(o); while (q is { op: 0x50d } && S.tops(q).Item1 is { Count: 1 } x && defrow(x[0]) is { } y) q = y; return q ?? new rcil.Row { op = 0x545 }; }
        /// <summary>an expression as the value of a function of its own, with the variables it reads as parameters: `float length() const { return sqrtf(x * x + y * y + z * z); }`.  The value moves as a whole into the statement that calls it, every operand in front of
        /// the ones before it (CleanupInlinee 100a38c0 -> MoveExpr 100b8d10).  `mv` around the argument alone would not do: the intrinsic between it and the end of the statement kills every place of memory and every variable whose address is known
        /// (InstrKills 100bb710), so its value would get a variable (ExamineInlinee 100bb180, rc_passes 73.4)</summary>
        string? given(string s, Ty T) {
            if (needs.TryGet(s, out var old)) return old;
            var name = new Dict<string, long>(); foreach (long b in locals + formals) name[nm[b]] = b;
            var pr = new Lst<string>(); var arg = new Lst<string>();
            foreach (string n in sorted(set(AVT.findall(s)), n => (n[0], int64(n.Cut(1))))) {
                if (!name.TryGet(n, out long c) || arr.Get(c, false) || !decls.TryGet(c, out var d) || unaligned(d) is not { } t || !t.EndsWith(" " + n)) return null;
                pr.Add(syms[c].cls > 5 || taken.Has(c) ? t.Cut(0, -n.Length) + "&" + n : t); arg.Add(n);
            }
            string h = "h" + (helpers.Count + 1); hout[h] = new(); hreads[h] = new(pr.Select(x => reads(AVT.findall(x).Last(), [s])));
            helpers.Add($"static __forceinline {tn(T)} {h}({", ".Join(pr)})\n{{\n    return {s};\n}}");
            return needs[s] = $"{h}({", ".Join(arg)})";
        }
        readonly Dict<string, string> needs = new();

        static string vcast(long v, string t, long c) => c == v ? t : $"{VCAST[(c, v)]}({t})";

        /// <summary>is the imported function (FUN_ and the address of its slot, or its name) one of those the library's headers declare noalias? (switch RC_CRTVOW=0)</summary>
        static bool vowed(string f) => env("RC_CRTVOW") == "1" && rcpe.NOALIAS.Has(re.match(@"^FUN_([0-9a-f]+)$", f) is { } m ? rcpe.slotname(int64(m.g(1), 16)) ?? "" : f);

        /// <summary>identifier of a function, declared from its first call; a call with other types goes through a cast</summary>
        // rcil2c.py:585
        public string func(string dec, string? ret, Lst<string>? args, long? va = null) {
            string n = last = cid(dec, "x");
            if (ret is null) {
                fdecl.SetDefault(n, $"extern \"C\" void {n}(); /*addr*/");
                return n;
            }
            bool imp = dec.StartsWith("__imp_");
            string plain = imp ? dec.Cut(6) : dec;
            if (va is not null) args = args!.Cut(0, va) + ["..."];
            bool var = va is null && (dec.EndsWith("ZZ") || VARARG.Has(plain));
            string proto = $"extern \"C\" {(imp ? "__declspec(dllimport) " : "")}{(imp && vowed(plain) ? "__declspec(noalias) " : "")}{(ret == "void" && env("RC_VANISH") != "0" && rcfn.vanishes(plain) ? "__declspec(noreturn) " : "")}{ret} {n}({(var ? args!.Count > 0 ? args[0] + ", ..." : "..." : ", ".Join(args!))});";
            var old = fdecl.Get(n);
            if (old is null || old.EndsWith("/*addr*/")) fdecl[n] = proto;
            else if (old != proto) return $"(({ret}(*)({", ".Join(args!)})){n})";
            return n;
        }

        /// <summary>(object leaf or address, slot) when the call goes through [[X] + 8 * slot] loaded as signed</summary>
        // rcil2c.py:604
        public (X, long)? slot(rcil.Leaf g, Dict<long, rcil.Leaf> by_p) {
            bool low = on(F.low);                                                // lifted from the bytes: displacements are folded already
            if (g.k != 6 || g.cls != 1 || g.size != 8 || on(g.msym) || on(g.index) || on(g.disp) && !low) return null;
            var v = by_p.Get(g.@base ?? 0); Int n = g.disp ?? 0;
            if (n < 0 || n % 8 != 0) return null;
            if (v is null) return null;
            if (defrow(v) is { op: 0x52c } r) {
                var (s, _, by2) = S.tops(r);
                by_p = by2;
                if (constval(s[1]) is not Int c || c < 0 || c % 8 != 0 || on(g.disp)) return null;
                n = c;
                v = s[0];
            }
            if (defrow(v) is { op: 0x510 } q) {
                var (s, _, by2) = S.tops(q);
                by_p = by2;
                v = s[0];
            }
            long k = (long)(n / 8);
            if (v.k == 6 && !(on(v.msym) || on(v.index) || on(v.disp))) {
                var x = by_p.Get(v.@base ?? 0);
                return x is not null ? (cast(leaf(x, by_p), S8), k) : null;
            }
            if (low && v.k == 6 && on(v.disp) && !on(v.msym) && !on(v.index)) {
                var x = by_p.Get(v.@base ?? 0);
                return x is not null ? (($"{cast(leaf(x, by_p), S8).t} + {v.disp!.Value}i64", S8, 5), k) : null;
            }
            if (v.k == 2) return (addr(v), k);                                        // the vtable pointer of a named object
            return null;
        }

        /// <summary>an address without the conversion to an integer: the variable of the sum stays a pointer (+0xb & 0x20), and ComputeSymPointsAtSets 100708f0 l.52 follows only definitions of pointers</summary>
        static string pure(string t) => t.StartsWith("(s8)&((") && on_("pure") ? t.Cut(4) : t;
        /// <summary>is this argument a pointer?  RdrFinalCleanup 100debc0 l.500-546 makes pointer operands integers and leaves the mark +0xb & 0x20 at their symbol (& 1: char*); ItfBuildCallInterf 100d0d40 l.226-245 collects the
        /// pointer arguments of a call: what they point to may be read and written by it</summary>
        string? pointer(rcil.Leaf o) {
            if (!on_("ptrarg") || on(F.low) || !on(o.sym) || o.size != 8 || syms.Get(o.sym!.Value)?.hex is not { } h) return null;
            long w = word(h, 8);
            return (w >> 24 & 0x20) == 0 ? null : (defrow(o)?.ty >> 12 & 0x1f ?? o.cls) == 2 ? "PF" : (w >> 24 & 1) != 0 ? "PC" : "P";
        }
        // rcil2c.py:635
        public X call(rcil.Row r) {
            var (src, _, by_p) = S.tops(r);
            // a result nobody reads leaves no operand; the type of the call stays in the instruction (a constructor called for its effect gives back `this`).  From bytes it is not known
            Ty T = r.dst!.Count == 0 && (on(F.low) || rty(r).c != 1 && rty(r).c != 2 && rty(r).c != 5) ? ((Val)8L, 0L) : rty(r);
            string ret = tn(T);
            var a = new Lst<X>(); var ts = new Lst<string>();
            foreach (var o in src.Skip(1)) {
                bool wasMoving = moving;
                var x = leaf(o, by_p);
                moving = wasMoving;
                var W = defrow(o) is { op: 0x50d } q ? rty(q) : x.T;
                if (cls(W) is 8 or 9) W = x.T;
                a.Add(cast(x, W));
                ts.Add(tn(W));
            }
            var args = new Lst<string>(a.Select(x => x.t));
            foreach (var (i, v) in r.tags?.Items ?? [])                               // objects of one byte, handed over by value (rcvar.tagged)
                if (i < args.Count) {
                    (ts[i], args[i]) = v == 256 ? ("TG0", "tgu()") : v < 0 ? ("TG" + -v, $"TG{-v}()") : v != 0 ? ("TG1", $"TG1({(v == 1 ? "true" : "(char)" + v)})") : ("TG0", "TG0()");
                    need.Add("TG");
                    if (v == 256) need.Add("tgu");
                }
            var g = src[0];
            long gs = on(g.sym) ? g.sym!.Value : g.msym ?? 0;
            string imp = syms.Get(@base(gs))?.name ?? "";
            var given = new Lst<string>(args);                                         // as the object of a call through a table of functions is compared with it
            foreach (var (i, o) in enumerate(src.Skip(1)))
                if (!(r.tags?.Has(i) ?? false) && pointer(o) is { } pt) (ts[i], args[i]) = (pt, $"({pt}){pure(wrap(a[(int)i], 2))}");
            if (g.k == 4 && g.callee == F.name && args.Count == formals.Count &&
                (T.c == 8 || F.rows.Any(q => (q.fl & 1) != 0 && q.op == 0x528 && q.src!.Count > 0))) {
                // a call of the function itself: the compiler knows which registers it keeps
                var P = new Lst<string>(formals.Select(b => decls[b].RSplitBy(" ", 1)[0]));
                // a struct parameter is handed on whole: the argument is the parameter itself
                bool same(int i) => src[i + 1] is { k: 2 } o && on(o.sym) && @base(o.sym!.Value) == @base(formals[i]);
                if (P.All(p => WORD.match(p) is not null) && enumerate(P).All(p => !p.x.StartsWith("U_") || same((int)p.i))) {
                    string s = $"{name}({", ".Join(enumerate(zip(P, a)).Select(q => q.x is var t && t.a.StartsWith("U_") ? decls[formals[(int)q.i]].RSplitBy(" ", 1)[1] : tn(t.b.T) == t.a ? t.b.t : $"({t.a}){wrap(t.b, 2)}"))})";
                    return T.c == 8 ? (s, T, 1) : ($"({ret}){s}", T, 2);
                }
            }
            long? va = r.var;
            string f;
            if (g.k == 4 && g.callee is not null) {
                f = func(g.callee, ret, ts, va);
                // the alias pass asks the callee's record (FE+0x20) whether the call can reach memory the arguments do not name (05.7.14)
                if (((g.vow ?? 0) & 0x8000000) != 0 && on_("noalias") && fdecl.Has(f)) quiet.Add(f);
                // a callee whose body stands in front of this function in the same file: the call carries only the marks of memory its body needs, on the reading side, on the writing side or none (probe pq/cb.cpp; not verified in the code)
                if (!on(F.low) && fdecl.Has(f)) { long now = (r.src!.Any(o => o.k == 11) ? 1 : 0) + (r.dst!.Any(o => o.k == 11) ? 2 : 0); marks[f] = marks.TryGet(f, out long was) ? was | now : now; }
                // Tuple::QueryCallSideEffect 1010ab20 / QueryCallSsrSideEffect 1010ad40: empty same-TU void callee dropped by GoptCanonicalize 10110030
                if (!on(F.low) && ((g.vow ?? 0) & 1) != 0 && T.c == 8 && fdecl.TryGet(f, out var fproto) && fproto.StartsWith("extern \"C\" void ") && !fproto.Contains("/*addr*/")) emptyfn.Add(f);
            }
            else if (g.k is 2 or 6 && imp.StartsWith("__imp_")) f = func(imp, ret, ts, va);
            else {
                string self = args.Count > 0 ? given[0] : "";
                if (on_("rdrobj") && self.Contains("mv<") && !moving) {                 // the object as slot() writes it
                    moving = true;
                    self = cast(leaf(src[1], by_p), S8).t;
                    moving = false;
                }
                if (args.Count > 0 && slot(g, by_p) is (X, long) v && (v.Item1.t == given[0] || v.Item1.t == self || on(F.low) && bare(v.Item1.t) == bare(given[0]))) {
                    string n = vc.SetDefault((v.Item2, ret, ", ".Join(ts.Skip(1))), "VC" + vc.Count);
                    need.Add("VB");
                    return ($"(({n}*){wrap(v.Item1, 2)})->v({", ".Join(args.Skip(1))})", T, 1);
                }
                f = $"(({ret}(*)({", ".Join(va is null ? ts : ts.Cut(0, va) + ["..."])})){wrap(leaf(g, by_p), 2)})";
            }
            return ($"{f}({", ".Join(args)})", T, 1);
        }

        // ---- statements
        /// <summary>struct values that go through an unnamed object: `T = value; X = T` is written `X = value`</summary>
        // rcil2c.py:679
        public void temps() {
            occ = new Dict<long, Lst<long>>();
            foreach (var r in F.rows)
                if ((r.fl & 1) != 0)
                    foreach (var o in r.src!.Concat(r.dst!)) {
                        long? s = o.k is 2 or 3 ? o.sym : o.k is 5 or 6 ? o.msym : null;
                        if (on(s)) occ.SetDefault(@base(s!.Value), () => []).Add(r.i!.Value);
                    }
            (moved, subst) = ([], new());
            foreach (var r in F.rows) {
                if ((r.fl & 1) != 0 && r.dst!.Count > 0 && r.dst[0] is { k: 2 } v && @base(v.sym!.Value) == v.sym && occ[v.sym.Value] is { Count: 2 } u && u[0] == r.i) {
                    long kd = syms[v.sym.Value].kind ?? 0;
                    // c1xx keeps every plain class a function or an intrinsic returns, so every vector, in a temporary of its own (FinishFunctionCallTree
                    // 100d0ac0 -> temp_tree 100b4ce0, for a function type with 0x4000 from FixUDTReturnTypes 100c8da0; stream operator 0x9b, do_allotemp
                    // 10116630: an ordinary local) and reads it from there: a named variable gets its value by a copy of that temporary, never directly.
                    // (A list lifted from the bytes does not tell them apart.)
                    if (on_("rdrvec") && !on(F.low) && kd == 4 && v.cls is 12 or 13 or 14 && returned(r)) moved.Add(r.i!.Value);
                    // an intrinsic whose tuple RdrFunction 1014a5a0 hoists (MscHoistIntrinTuple 1018f3c0) leaves its value in a temporary
                    if (on_("rdrint") && kd == 3 && r.op == 0x553) moved.Add(r.i!.Value);
                }
                if ((r.fl & 1) == 0 || r.op is not (0x525 or 0x527) || r.dst!.Count == 0) continue;
                var (src, dst, _) = S.tops(r);
                if (dst[0].k != 2) continue;
                long b = @base(dst[0].sym!.Value);
                bool call = defrow(src[0])?.op == 0x545;
                if (occ[b].Count == 2 && occ[b][0] == r.i && (syms[b].kind == 3 || call)) moved.Add(r.i!.Value);
            }
            if (on(F.low)) slots(occ);                                           // rcil2c.sw.cs: the same for a list lifted from the bytes
            else if (NEST) nested(occ);
        }
        /// <summary>RC_NEST=0: every vector value in a local of its own, as before 2026-12-24</summary>
        static readonly bool NEST = env("RC_NEST") != "0";

        /// <summary>vector intrinsics written into each other. The front end gives the value of every one of them a variable without a name (`T = in(..)`) and puts these
        /// definitions in front of the statement that uses them: the ones of an argument list from the last argument to the first, the ones of an ordinary expression from
        /// left to right (probes inl_probes/p2, p3). A T read once whose definition stands where that order puts it was never a variable of the source; written as
        /// one it would get a copy more (`v = T`). A float an intrinsic returns is a compiler temporary (kind 3) computed at its place in the expression</summary>
        void nested(Dict<long, Lst<long>> occ) {
            var row = new Dict<long, rcil.Row>(F.rows.Where(r => (r.fl & 1) != 0).Select(r => (r.i!.Value, r)));
            var done = new Set<long>();
            // the rows of a statement's own tree and the values T it reads, in the order they are computed
            void walk(rcil.Row r, Set<long> own, Lst<long> T, Lst<long>? K) {
                own.Add(r.i!.Value);
                var L = r.op is 0x545 or 0x553 ? r.src!.AsEnumerable().Reverse() : r.src!.Concat(r.dst!.Where(o => o.k is 5 or 6));
                foreach (var o in L) {
                    if (o.k == 2 && value(o.sym!.Value, o)) T.Add(o.sym!.Value);
                    else if (o.k == 2 && K is not null && scalar(o) is { } z && !own.Has(z.i!.Value)) { K.Add(z.i!.Value); walk(z, own, T, K); }
                    if (defrow(o) is { } q && !own.Has(q.i!.Value)) walk(q, own, T, K);
                    if (o.k is 5 or 6) foreach (var x in S.tops(r).Item3.Values) if (defrow(x) is { } y && !own.Has(y.i!.Value)) walk(y, own, T, K);
                }
            }
            bool value(long b, rcil.Leaf use) {
                if (!syms.TryGet(b, out var d) || @base(b) != b || !nameless(b) || d.cls is not (12 or 13 or 14) || use.cls != d.cls || use.size != d.tsize || occ[b].Count != 2) return false;
                return row.TryGet(occ[b][0], out var r) && r.op == 0x510 && r.dst!.Count == 1 && r.dst[0].k == 2 && r.dst[0].sym == b && defrow(r.src![0])?.op is 0x553 or 0x545;
            }
            rcil.Row? scalar(rcil.Leaf o) {
                long b = o.sym!.Value;
                return syms.TryGet(b, out var d) && @base(b) == b && d.kind == 3 && d.cls == o.cls && d.tsize == o.size && d.cls < 6 && occ[b].Count == 2
                    && row.TryGet(occ[b][0], out var r) && r.op == 0x553 && r.dst!.Count == 1 && r.dst[0].k == 2 && r.dst[0].sym == b ? r : null;
            }
            long block(rcil.Row u) {
                var own = new Set<long>(); var T = new Lst<long>(); var K = new Lst<long>();
                walk(u, own, T, K);
                if (K.Count > 0 && row.Keys.Count(i => own.Min() <= i && i <= u.i) != own.Count) { (own, T, K) = ([], [], []); walk(u, own, T, null); }
                moved!.Update(K);
                done.Update(own);
                long p = own.Min() - 1;
                for (int k = T.Count - 1; k >= 0; k--) {
                    long d = occ[T[k]][0];
                    if (d != p) continue;
                    moved!.Add(d);
                    p = block(row[d]) - 1;
                }
                return p + 1;
            }
            for (int i = F.rows.Count - 1; i >= 0; i--) if ((F.rows[i].fl & 1) != 0 && !done.Has(F.rows[i].i!.Value)) block(F.rows[i]);
            // `switch (e)`: the back end's reader puts e into a compiler temporary first, always (RdrGetTuples 10129be0, stream operator 0x3b; probe inl_probes/p5 s1-s4)
            foreach (var r in F.rows)
                if (r.op == 0x550 && (r.fl & 1) != 0 && r.src![0] is { k: 2 } o && syms.TryGet(o.sym!.Value, out var d) && d.kind == 3 && d.cls == o.cls && d.tsize == o.size && @base(o.sym!.Value) == o.sym
                    && occ[o.sym!.Value] is { Count: 2 } u && u[0] == r.i - 1 && row[u[0]].op == 0x510 && row[u[0]].dst is { Count: 1 } w && w[0].k == 2 && w[0].sym == o.sym) moved!.Add(u[0]);
        }

        /// <summary>labels directly in front of the function's exit</summary>
        // rcil2c.py:702
        public Set<long> exits() {
            var @out = new Set<long>(); bool seen = false;
            for (int i = F.rows.Count - 1; i >= 0; i--) {
                var r = F.rows[i];
                if (r.kind == 0x18) seen = true;
                else if ((r.fl & 1) != 0) {
                    if (seen) break;
                } else if (r.kind == 0x1a && seen) @out.Add(F.labels[r.p!.Value]);
            }
            return @out;
        }

        // rcil2c.py:715
        public string @goto(long lab) {
            @ref.Add(lab);
            return $"goto L{lab};";
        }

        /// <summary>a statement as text, or ["if", condition, target, form, parity bit] (see body)</summary>
        // rcil2c.py:719
        public Val statement(rcil.Row r, Lst<rcil.Leaf> src, Lst<rcil.Leaf> dst, Dict<long, rcil.Leaf> by_p) {
            long op = r.op;
            if (op is 0x545 or 0x553 && dst.Count == 0) return expr(r).t + ";";
            if (op == 0x58d) return "__assume(1);";
            if (op == 0x577 && src.Count > 0) return leaf(src[0], by_p).t + ";";      // a struct with volatile members read for nothing
            if (op == 0x577 && dst.Count > 0 && dst[0].k == 2) {                      // start of the scope of an address-taken local over 16 bytes (ItfRemoveScopes 100cc6d0); only marks in loops are left (MscRemoveAcyclicScopeEntryKills 100822e0)
                long b = @base(dst[0].sym!.Value);
                if (scopeof().Has(b)) return $"// {nm[b]}";                           // scoped opens the block here
                inloop.Add(b);
                return decls[b] + ";";
            }
            if (op == 0x577) return "// dead";                                        // bare scope-exit or non-local kill
            if (op == 0x546) {
                var lab = src.FirstOrDefault(o => o.k == 4);
                var c = src.FirstOrDefault(o => o.k != 4);
                var q = c is not null ? defrow(c) : null;
                if (lab is null || q is null || q.op != 0x53d) throw new Unsupported("branch condition");
                long rel = r.cc!.Value & 0x1f; bool neg = (r.cc.Value & 0x20) != 0;
                string form = this.form.Get(r.i!.Value, "exit");
                string y = cond(q, rel).t, n = cond(q, INV[rel]).t;
                return item("if", item("", neg ? $"({y})" : $"(!({n}))", neg ? $"(!({y}))" : $"({n})"), lab.label, form, neg);
            }
            if (op == 0x550) return Val.Of(dispatch(r, src, by_p));
            if (dst.Count > 0) {
                var d = dst[0];
                bool mix = op == 0x511 && src.All(o => o.k != 6) && mixed(r, d), vol = op == 0x511 && (d.k == 6 || mix);
                var l = leaf(d, by_p, vol: vol, lhs: true, cast_: mix);
                var qinc = op == 0x510 ? oper(r) : r;
                if (qinc.op is 0x52c or 0x52d && (qinc.ty & 0xfff) < 4) {
                    var (qsrc, _, qby) = S.tops(qinc);
                    if (qsrc.Count == 2 && constval(qsrc[1]) == 1 && leaf(qsrc[0], qby, lhs: true).t == l.t)
                        return $"{wrap(l, 1)}{(qinc.op == 0x52c ? "++" : "--")};";
                }
                // `p->x *= 1.0f + a * b`: a value in brackets would leave the mark 0x517 of its brackets; the assignment with an operator has none, and its value is calculated from left to right, behind the address of the place (probe pq/ca.cpp)
                if (!on(F.low) && op == 0x510 && l.T.c == 5 && src.Count == 1 && defrow(src[0]) is { op: 0x52c or 0x52d or 0x52e or 0x534 } qo && !turned(qo) && S.tops(qo) is var (os, _, ob) && os.Count == 2 && os[0].cls == 5 && os[1].cls == 5
                    && defrow(os[1]) is { } oe && !turned(oe) && leaf(os[0], ob, lhs: true).t == l.t && leaf(os[1], ob) is var ox && ox.T == l.T && ox.p > LEVEL[BIN[qo.op]] - 1 && !forks.Has(ox.t)) return $"{l.t} {BIN[qo.op]}= {ox.t};";
                var x = vol ? leaf(src[0], by_p) : expr(r);
                string v = cast(x, l.T, !vol && isWide514(r.op == 0x514 ? r : (r.op == 0x510 && src.Count == 1 ? defrow(src[0]) : null), l.T)).t;
                if (d.cls == 6 && on(d.hex) && copied(r, d, l.t, v) is { } w) return w;
                if (behind(r, d) && PLACE.match(l.t) is { } pl) { need.Add("st"); return $"st<{pl.g(1)}>((s8){pl.g(2)}, {v});"; }
                if (F.keep is { Count: > 0 } keep && d.sym is long s && keep.Has(s) && OWN.match(l.t) is not null) return $"{l.t} = {v}; {l.t} = {l.t} ? {l.t} : {l.t};";
                if (on(r.keep)) return $"{{ auto k = {v}; k = k ? k : k; {l.t} = k; }}";
                return $"{l.t} = {v};";
            }
            throw new Unsupported($"operation {op:x3}");
        }

        /// <summary>rows of the tests written as `if (R) return / goto`: such a jump makes a block of its own, FgJumpInvert turns
        /// the test over it and the emptied block goes; the arc that replaces it is put at the head of the list, so the
        /// way straight on stands in front of the jump. (An `if` with a body: the jump stands first.)  The jump to one place behind (`elabs`) is a `goto`,
        /// a `break` out of `do .. while (0)` or a `return` of a function put in line: one and the same list (probe el1: a1, a2, a7); written as the last one, because
        /// a `goto` over the declaration of a variable is an error.  RC_PRINT=early, RC_PRINT=elabs switch the two off</summary>
        // rcil2c.py:763
        public Set<long> early() {
            if (off("early")) return [];
            var G = F.cfg ?? []; var @out = new Set<long>(); long b0 = -1; var test = new Dict<long, rcil.Row>();
            var chain = new Dict<long, long>(); long ch = 0;                          // test block -> number of its run of tests (no label, jump or return between them)
            foreach (var r in F.rows)
                if (r.kind == 0x19) b0 += 1;
                else if (r.kind == 0x1a || (r.fl & 1) != 0 && r.op is 0x547 or 0x103 or 0x528 or 0x550) ch += 1;
                else if (r.op == 0x546 && r.kind == 0x11 && b0 < G.Count) { test[b0] = r; chain[b0] = ch; }
            bool turned(long b) => G[b].to is var u && u.Count == 2 && u[0] == b + 1 && u[1] > b + 1;
            // `if (a || b) A else B`: the order walk (FgChangeNextToDFOEx 10107f80) reaches A from a's test first and puts B behind b's test; b's test fell into A, so it gets a jump of
            // its own (FgBreakFallThrough 101070e0), which FgFlowOpts 100b6600 rule 3 (FgJumpInvert 10048620) turns the test over: the way straight on stands first, as behind
            // a written `if (R) goto L`.  A test whose target an earlier test of its run (not turned itself) jumps to is that end of an `||`.  Option RCPR_orjoin, "0" = off
            // The walk put A behind B: B, which fell into the code behind A, got a forward jump 0x103 there (in front of A's label); a break target has the jump back of its loop in front instead
            var lpos = new Dict<long, long>(); foreach (var (i, r) in enumerate(F.rows)) if (r.kind == 0x1a) lpos[F.labels[r.p!.Value]] = i;
            bool behind(long l, bool made = true) {
                if (!lpos.TryGet(l, out long p)) return false;
                for (long i = p - 1; i >= 0; i--) {
                    var q = F.rows[(int)i];
                    if (q.kind == 0x1a || (q.fl & 1) == 0) continue;
                    return (q.op == 0x103 || !made && q.op == 0x547) && target(q) is long to && lpos.Get(to, -1) > p;
                }
                return false;
            }
            bool orend(long b, rcil.Row r) => on_("orjoin") && target(r) is long l && behind(l) && test.Items.Any(q => q.k < b && chain[q.k] == chain[b] && target(q.v) == l && !turned(q.k));
            // `brT c -> Lthen; goto Lelse; Lthen: A; goto Lend; Lelse: B; Lend:` (the compare chain of a switch, SwSelectType): the walk (FgChangeNextToDFOEx 10107f80) visits A first
            // and places it last, `goto Lelse` now jumps to the next block and FgFlowOpts 100b6600 rule 1 drops it; the arc that replaces it is put first, as behind a written
            // `if (R) goto L`.  But A is reached from this test alone and the code in front of it jumps over it: an if / else in list order gives the same list again.
            // Option RCPR_elsearm, "0" = off
            bool elsearm(long b, rcil.Row r) => on_("elsearm") && G[b].to is var u && u.Count == 2 && G[u[1]].from.Count == 1 && target(r) is long l && behind(l, made: false);
            foreach (var (b, r) in test.Items) {
                var u = G[b].to;
                if (u.Count != 2 || u[0] != b + 1 || u[1] <= b + 1 || hdr.Has(r.i!.Value) || (r.fl & 0x80) != 0 || noearly.Has(r.i!.Value) || orend(b, r) || elsearm(b, r)) continue;
                long k = b + 1;                                                       // a test right in front of a loop has that order anyway
                while (G[k].to.Count == 1 && G[k].to[0] == k + 1 && !G[k].from.Any(p => p >= k)) k += 1;
                bool head = test.TryGet(k, out var t) && hdr.Has(t.i!.Value);
                if (head || G[k].from.Any(p => p >= k)) {
                    var P = G[u[1]].from;
                    if (!(head && P.Contains(k) && P.Contains(b) && P.Index(b) < P.Index(k))) continue;
                }
                @out.Add(r.i!.Value);
            }
            return @out;
        }

        /// <summary>the label a jump goes to</summary>
        static long? target(rcil.Row r) => r.src!.FirstOrDefault(o => o.k == 4)?.label;

        /// <summary>inverse of LgZtripTest1: a loop whose header ends in an exit test and whose tail jumps back to the header gets
        /// the header moved in front of it and a copy of it at the tail; the copied branch is inverted, carries bit 0x80
        /// (set_isGcPtrRef) and is followed by a jump 0x103 to the exit.  Alias classes and reaching definitions are
        /// computed before that, so the text must have the loop as it was: test at the top, jump back at the bottom.</summary>
        // rcil2c.py:788
        public void unrotate() {
            (top, again, rot, hdr) = (new(), new(), new(), []);
            if (form_ == "loops") return;
            var st = S.@out;
            var lab = new Dict<long, long>();
            foreach (var (i, (k, _, r)) in enumerate(st)) if (k == "label") lab[F.labels[r.p!.Value]] = i;
            foreach (var (i, (k, _, r)) in enumerate(st)) {
                if (k != "if" || (r.fl & 0x80) == 0) continue;
                long? h = target(r);
                long g = (h is long to ? lab.Get(to, 0) : 0) - 1;
                while (g >= 0 && st[g].Item1 == "label") g -= 1;
                if (g < 0 || st[g].Item1 != "if" || g >= i) continue;
                long m = 0;
                while (g - m - 1 >= 0 && st[g - m - 1].Item1 is not ("if" or "goto" or "label" or "ret" or "switch") &&
                       st[g - m - 1].Item1 == st[i - m - 1].Item1 && st[g - m - 1].Item2 == st[i - m - 1].Item2 && i - m - 1 > g) m += 1;
                if (m > 0 && st[i - m - 1] is ("if", _, var b) && target(b) is long bt && !(g < lab.Get(bt, -1) && lab.Get(bt, -1) <= i)) m -= 1;   // LgUsefulZtripTest 10102a90: not turned round when the tail holds the jump alone and the test in front of it leaves the loop
                long @new = 1000 + again.Count;
                hdr.Add(st[g].Item3.i!.Value);
                top[st[g - m].Item3.i!.Value] = @new;
                again[r.i!.Value] = @new;
                for (long q = i - m; q < i; q++) skip.Add(st[q].Item3.i!.Value);
                if (i + 1 < st.Count && st[i + 1].Item1 == "goto" && st[i + 1].Item3.op == 0x103) {   // the jump to the exit
                    var nxt = st[i + 1].Item3;
                    skip.Add(nxt.i!.Value);
                    long? x = target(nxt);
                    if (i + 2 < st.Count && st[i + 2].Item1 == "label" && adjacent(st, i + 2, x)) rot[r.i!.Value] = (h, x);   // kept although the exit follows: break blocks
                }
            }
        }

        // rcil2c.py:828
        public bool adjacent(Lst<(string, string, rcil.Row)> st, long i, long? lab) {
            for (; i < st.Count && st[i].Item1 == "label"; i++) if (F.labels[st[i].Item3.p!.Value] == lab) return true;
            return false;
        }

        /// <summary>how each conditional branch is written. `if (R) goto L;` puts a jump block in line: the setup phase pulls a
        /// block reached only by it up to the jump and moves a jump out of a loop behind the loop (LgRemoveBreakBlocks1),
        /// which then keeps the loop's last test and its jump back apart (FgFlowOpts inverts only over an adjacent jump).
        /// `if (NOT R) {} else goto L;` keeps the block order; a written `!` carries the parity bit 0x20.</summary>
        // rcil2c.py:835
        public void forms() {
            (form, skip) = (new(), []);
            unrotate();
            var pos = new Dict<long, long>(); var br = new Lst<(long i, rcil.Row r, long? lab)>();
            foreach (var (i, r) in enumerate(F.rows))
                if (r.kind == 0x1a) pos[F.labels[r.p!.Value]] = i;
                else if ((r.fl & 1) != 0 && r.op == 0x546) br.Add((i, r, target(r)));
            long where(long? lab, long dflt) => lab is long l ? pos.Get(l, dflt) : dflt;
            foreach (var (i, r, lab) in br) if (where(lab, 1 << 30) < i) form[r.i!.Value] = "back";
            foreach (var (i, r, _) in br)
                if (rot.TryGet(r.i!.Value, out var t)) {
                    long top = where(t.Item1, 1 << 30);
                    foreach (var x in br) if (top < x.i && x.i < i && where(x.lab, -1) > i && (x.r.cc!.Value & 0x20) != 0) form[x.r.i!.Value] = "break";
                }
        }

        static Lst<Val> list(params ReadOnlySpan<Val> a) { var L = new Lst<Val>(a.Length); foreach (var x in a) L.Add(x); return L; }
        static Val item(params ReadOnlySpan<Val> a) => Val.Of(list(a));

        /// <summary>sees the flow items behind each step of body (script flowitems)</summary>
        public Action<string, Lst<Lst<Val>>>? watch;

        /// <summary>statement lines; sets self.ret</summary>
        // rcil2c.py:862
        public Lst<string> body() {
            ex = exits();
            var L = new Lst<Lst<Val>>(); string? prev = null;
            (ret, @ref, last) = (null, [], null);
            temps();
            forms();
            switches();
            var early = this.early();
            (head, elabs) = (new(), new());
            foreach (var r in F.rows) {
                long i = r.i!.Value;
                if (top.TryGet(i, out long t)) {
                    L.Add(list("lab", t));
                    head[t] = i;
                }
                if (again.TryGet(i, out long back)) {
                    L.Add(list("goto", back, 0x547));
                    prev = null;
                    continue;
                }
                if (skip.Has(i)) continue;
                if ((r.fl & 1) == 0) {
                    if (r.kind == 0x1a) {
                        long l = F.labels[r.p!.Value];
                        if (on_("rdrq") && !(on_("upcast") && upcast(L, l))) diamond(L, l);
                        L.Add(list("lab", l));
                        head[l] = i;
                        prev = null;
                    } else if (r.op == 0x58d) L.Add(list("txt", "__assume(0);"));
                    continue;
                }
                var (src, dst, by_p) = S.tops(r);
                long op = r.op;
                if (op == 0x54e) {                                                    // control never comes back from the call before it
                    if (on(last) && L[-1][1] != "__assume(0);") noret.Add(last);
                    if (L.Count > 0 && L[-1][0] == "txt" && L[-1].Count > 2 && L[-1][2].As<rcil.Row>() is { i: long di }) dead.Add(di);
                    continue;
                }
                if (moved!.Has(i)) {
                    long b = @base(dst[0].sym!.Value);
                    subst[b] = expr(r);
                    continue;
                }
                if (dst.Count > 0 && dst[0].k == 1 && S.istemp(dst[0])) {
                    if (S.uses.Get(S.key(dst[0].sym!.Value), 0) >= 1) continue;
                    L.Add(list("txt", expr(r).t + ";", Val.Of(r)));
                } else if (op is 0x547 or 0x103) {
                    long lab = next(src.Where(o => o.k == 4)).label ?? throw new KeyError("label");
                    if (ex.Has(lab) && (prev == "ret" || ret is null)) {
                        if (prev != "ret") L.Add(list("ret", "return;"));
                    } else L.Add(list("goto", lab, op));
                } else if (op == 0x528) {
                    var x = leaf(src[0], by_p);
                    ret = tn((src[0].cls, src[0].size));
                    L.Add(list("ret", $"return {x.t};"));
                    prev = "ret";
                    continue;
                } else {
                    var x = inner(r, src, dst, by_p) ?? statement(r, src, dst, by_p);
                    var it = x.As<Lst<Val>>();
                    if (it is not null && it[0] == "if" && early.Has(i) && it[3] == "exit") it.Add(i);
                    if (it is not null && it[0] == "if" && hdr.Has(i)) heads.Add(it);
                    L.Add(it ?? list("txt", x, Val.Of(r)));
                }
                prev = null;
            }
            var @out = new Lst<Val>();
            if (form_ == "flat")
                foreach (var x in L)
                    @out.Add(x[0] == "goto" ? @goto((long)x[1]) : x[0] == "switch" ? jumps(x) : x[0] != "if" ? x[1] : $"if {cf(cond_(x))} {{}} else {@goto((long)x[2])}");
            else {
                watch?.Invoke("list", L);
                L = breaks(L);
                watch?.Invoke("breaks", L);
                L = bottoms(shortcut(L));
                watch?.Invoke("joined", L);
                at = places(L);
                block(L, 0, L.Count, @out, [], []);
            }
            return new(@out.Where(x => x.IsStr || @ref.Has((long)x)).Select(x => x.IsStr ? (string)x : $"L{(long)x}: ;"));
        }

        /// <summary>The cast of a pointer to a base class that does not begin where the object begins (or back from it): the front end tests the pointer, and p + offset is written straight into the temporary of the
        /// value.  A `?:` and an if / else leave a copy behind the sum (probes runs/low/main/unr/up.cpp; the list differs in this one tuple, which rcprint.Canon does not show)</summary>
        bool upcast([As(typeof(rcil.Row))] Lst<Lst<Val>> L, long end) {
            static rcil.Row? row(Lst<Val> x) => x[0] == "txt" && x.Count > 2 ? x[2].As<rcil.Row>() : null;
            long j = L.Count - 1;
            if (j < 4 || row(L[j]) is not { op: 0x510 } r2 || r2.dst!.Count == 0 || r2.dst[0] is not { k: 2, sym: long t } || syms.Get(t)?.kind != 3 || occ.Get(t)?.Count != 3 || constval(r2.src![0]) is not Int z || z != 0) return false;
            long e = j;
            while (e > 0 && L[e - 1][0] == "lab") e -= 1;
            if (e == j || e < 3 || L[e - 1][0] != "goto" || (long)L[e - 1][1] != end || row(L[e - 2]) is not { op: 0x52c or 0x52d } r1 || r1.dst!.Count == 0 || r1.dst[0].k != 2 || r1.dst[0].sym != t) return false;
            if (constval(r1.src![1]) is not Int c || c == 0 || r1.src[0] is not { k: 2 or 3 } o || L[e - 3][0] != "if" || L[e - 3][3] != "exit" || !run(L, e).Has((long)L[e - 3][2])) return false;
            long at = F.rows.FindIndex(q => ReferenceEquals(q, r1)) - 1; var B = new Lst<rcil.Row>();         // the test: the same pointer against 0
            for (; at >= 0 && B.Count < 2; at--) if ((F.rows[at].fl & 1) != 0) B.Add(F.rows[at]);
            if (B.Count < 2 || B[0].op != 0x546 || B[1].op != 0x53d || B[1].src![0].k != o.k || B[1].src![0].sym != o.sym || constval(B[1].src![1]) is not Int y || y != 0) return false;
            if (r1.op == 0x52d) c = -c;                              // back from the base class to the object
            need.Add("Dd"); made += 1;
            var (src, _, by) = S.tops(r1);
            string x = cast(leaf(src[0], by), S8).t;
            subst[t] = cast((c > 0 ? $"(s8)static_cast<Bb*>((Dd<{c}>*){x})" : $"(s8)static_cast<Dd<{-c}>*>((Bb*){x})", S8, 2), (r1.dst[0].cls, r1.dst[0].size));
            L.SetCut(e - 3, L.Count, []);
            return true;
        }
        /// <summary>inverse of RdrQuestionOp 10112720: a ?: that becomes no select is written as a branch around two stores into a
        /// temporary of the compiler (symbol kind 3) with a jump over the second; the value is read once behind the end
        /// label. At that label the items of the diamond leave the list and the read becomes `condition ? A : B`.
        /// The kind matters later: GoptCanCopyValue 1010f280 puts a variable of the source in the place of another one that was set from it, a temporary
        /// of the compiler only in the place of a further temporary or of a variable without a name (`nameless`), or into a compare.</summary>
        static readonly Rx ELEMENTOF = re.compile(@"^(\*\(s8\*\))?fa<(\d+)>\((.*)\)$");
        static readonly bool DIASAY = env("RC_DIASAY") == "1";
        void diamond([As(typeof(rcil.Row))] Lst<Lst<Val>> L, long end) {
            (long b, rcil.Row r)? store(long i) {                                     // T = value; as an item
                if (i < 0 || L[i][0] != "txt" || L[i].Count < 3 || L[i][2].As<rcil.Row>() is not { } r || r.dst!.Count == 0 || r.dst[0].k != 2 || !on(r.dst[0].sym)) return null;
                long s = r.dst[0].sym!.Value;
                if (@base(s) != s || r.op != 0x510) return null;
                var u = occ.Get(s);
                if (syms.Get(s)?.kind == 3) return u?.Count is 3 or 2 ? (s, r) : null;
                return syms.Get(s)?.kind == 4 && syms[s].cls is not (6 or 7) ? (s, r) : null;
            }
            bool next(long use) {                                                     // a variable read by the first statement behind the diamond only: written as ?: it is a temporary as well
                long q = S.@out.FindIndex(x => x.Item1 == "label" && F.labels[x.Item3.p!.Value] == end);
                return q >= 0 && q + 1 < S.@out.Count && S.@out[q + 1].Item1 != "label" && tree(S.@out[q + 1].Item3).Contains(use);
            }
            string who = ""; void why(int n) { if (DIASAY) Console.Error.WriteLine($"?: at label {end} stays if / else, test {n}{who}"); }
            long j = L.Count - 1;
            if (DIASAY && j >= 0 && L[j].Count > 2 && L[j][2].As<rcil.Row>() is { op: 0x510 } r0 && r0.dst!.Count > 0 && r0.dst[0].k == 2 && store(j) is null) Console.Error.WriteLine($"   {(string)L[j][1]}: kind {syms.Get(r0.dst[0].sym!.Value)?.kind}, {occ.Get(r0.dst[0].sym!.Value)?.Count} places");
            if (store(j) is not var (t, r2)) { why(1); return; }
            if (DIASAY && syms.Get(t)?.kind == 3) who = $" nameless, {occ[t].Count} places: {(string)L[j][1]}";
            long p = j;
            while (p > 0 && comma(L[p - 1])) p -= 1;                                  // the second part's own statements
            long e = p;
            while (e > 0 && L[e - 1][0] == "lab") e -= 1;
            if (e == p || e < 3 || L[e - 1][0] != "goto" || (long)L[e - 1][1] != end || store(e - 2) is not var (t1, r1) || t1 != t) { why(2); return; }
            var other = run(L, e);                                                    // where the condition jumps
            long k = e - 2;
            while (k > 0 && comma(L[k - 1])) k -= 1;                                  // the first part's own statements
            long a1 = k;
            var near = new Set<long>();                                               // labels right behind the last test: targets of ||
            while (k > 0 && L[k - 1][0] == "lab") near.Add((long)L[--k][1]);
            long n = k;                                                               // tests [k, n)
            while (true) {
                long m = k;
                while (m > 0 && m < n && comma(L[m - 1])) m -= 1;
                if (m == 0 || L[m - 1][0] != "if" || L[m - 1][3] != "exit" || !(other.Has((long)L[m - 1][2]) || near.Has((long)L[m - 1][2]))) break;
                k = m - 1;
            }
            if (k == n) { why(3); return; }
            var us = users(L);
            if (other.Union(near).Any(l => (us.Get(l) ?? []).Any(i => i < k || i >= n))) { why(4); return; }   // somebody else jumps in
            var c = shortcut(new Lst<Lst<Val>>(L.Cut(k, n).Select(x => x[0] == "if" ? x.Cut(0, 5) : x)) + L.Cut(n, a1) + [list("txt", ";")] + L.Cut(e, p), all: true);
            if (c.Count < 2 || c[0][0] != "if" || c[1][0] != "txt" || c[1][1] != ";") { why(5); return; }   // not one condition
            Ty T = (r1.dst![0].cls, r1.dst[0].size), T0 = T;
            bool two = constval(S.tops(r1).Item1[0]) is not null && constval(S.tops(r2).Item1[0]) is not null && T.n < 4 && cls(T) is 1 or 2;
            bool sel = n == k + 1 && a1 == e - 2 && p == j && selects(L[k], r1, r2);
            if (sel) sels += 1;
            if (sel && on_("rdrsel")) { why(6); return; }
            if (syms[t].kind != 3) {                                                  // if / else or ?: : the bytes do not tell
                bool once = occ[t].Count == 3 && next(occ[t][2]);
                quests |= once ? 1L : 2L;
                if ((ques & (once ? 1 : 2)) == 0) { why(7); return; }
                if (two) T = S4;                                                      // constants are int
                string preA2 = joined(L.Cut(a1, e - 2)), preB2 = joined(L.Cut(p, j));
                bool flip2 = T.c == 5 && preA2 == "" && preB2 != "";
                string A2 = flip2 ? part(r2, preB2, true) : part(r1, preA2, true), B2 = flip2 ? part(r1, preA2, false) : part(r2, preB2, false);
                X q = ($"{(flip2 ? cj(cond_(c[0])) : cf(cond_(c[0])))} ? {A2} : {B2}", T, 13);
                made += 1;
                var to = place(r1.dst[0], true);
                if (once) subst[t] = cast(q, T0);
                L.SetCut(k, L.Count, once ? [] : [list("txt", $"{to.t} = {cast(cast(q, T0), to.T).t};", Val.Of(r2))]);
                return;
            }
            // set in both arms and read by nobody: `new T(..)` whose result is dropped (RdrQuestionOp makes the same list of `p ? f(p) : 0;` as of the operator, probe runs/low/claude/pm/pm2.cpp)
            bool dropped = occ[t].Count == 2; if (!dropped && !on(F.low) && !next(occ[t][2])) { why(8); return; }
            // parentheses around a float expression emit op_517; the middle arm of `?:` parses a comma expression without parens
            string part(rcil.Row r, string pre, bool mid) => pre == "" ? wrap(cast(expr(r), T), T.c == 5 ? 13 : 12) : mid && T.c == 5 ? $"{pre}{cast(expr(r), T).t}" : $"({pre}{cast(expr(r), T).t})";
            string preA = joined(L.Cut(a1, e - 2)), preB = joined(L.Cut(p, j));
            bool flip = T.c == 5 && preA == "" && preB != "";
            string A = flip ? part(r2, preB, true) : part(r1, preA, true), B = flip ? part(r1, preA, false) : part(r2, preB, false);
            made += 1;
            if (dropped) { L.SetCut(k, L.Count, [list("txt", $"{(flip ? cj(cond_(c[0])) : cf(cond_(c[0])))} ? {A} : {B};", Val.Of(r2))]); return; }
            subst[t] = ($"{(flip ? cj(cond_(c[0])) : cf(cond_(c[0])))} ? {A} : {B}", T, 13);
            forks.Add(subst[t].t);
            L.SetCut(k, L.Count, []);
        }

        /// <summary>would a ?: with this test and these arms be a select and no diamond? RdrQuestionOp 10112720 asks RdrUnsafeQuestionArm 101132f0
        /// (a load, a division, a call in an arm: no) and MscIsQuestionable 100ce380 -> QuesNoJumpsNeeded 10045050: an integer result, no
        /// == / != between floats, and built for speed every arm a constant, an address or a variable, nothing computed.
        /// So a diamond that fulfils all this was an if / else.</summary>
        bool selects([As(typeof(rcil.Row))] Lst<Val> test, rcil.Row r1, rcil.Row r2) {
            var (a, b) = (S.tops(r1).Item1[0], S.tops(r2).Item1[0]);
            if (!(r1.dst![0].cls is 1 or 2 or 3 or 4) || !(a.k is 2 or 3 or 4 or 7) || !(b.k is 2 or 3 or 4 or 7)) return false;
            var r = F.rows.FirstOrDefault(r => (r.fl & 1) != 0 && r.op == 0x546 && target(r) == (long)test[2] && r.i < r1.i && r.i > r1.i - 40);
            var c = r?.src!.FirstOrDefault(o => o.k != 4) is { } l ? defrow(l) : null;
            return c is not null && c.op == 0x53d && (cls(rty(c)) is 1 or 2 or 3 or 4 || (r!.cc!.Value & 0x1f) is not (1 or 2));
        }

        // items: ["lab", l], ["txt", s], ["ret", s], ["switch", "", targets, head, cases] (rcil2c.sw.cs), ["goto", l, opcode],
        //        ["if", condition, target, form, parity bit]; condition: [comma part, text that jumps, text that goes on]
        //        or [kind, x, y]: "a" x jumps right behind y, "b" x and y have one target, "n" not x
        static Lst<Val> cond_(Lst<Val> x) => sub(x[1]);
        static Lst<Val> sub(Val c) => c.As<Lst<Val>>()!;

        /// <summary>source text that is true when the test jumps</summary>
        // rcil2c.py:939
        public string cj(Lst<Val> c) {
            string k = (string)c[0];
            if (k == "a") return $"({cf(sub(c[1]))} && {cj(sub(c[2]))})";
            if (k == "b") return $"({cj(sub(c[1]))} || {cj(sub(c[2]))})";
            return k == "n" ? cf(sub(c[1])) : k != "" ? $"({k}{(string)c[1]})" : (string)c[1];
        }

        /// <summary>source text that is true when control goes on behind the test</summary>
        // rcil2c.py:947
        public string cf(Lst<Val> c) {
            string k = (string)c[0];
            if (k == "a") return $"({cj(sub(c[1]))} || {cf(sub(c[2]))})";
            if (k == "b") return $"({cf(sub(c[1]))} && {cf(sub(c[2]))})";
            return k == "n" ? cj(sub(c[1])) : k != "" ? $"({k}{(string)c[2]})" : (string)c[2];
        }

        /// <summary>the condition with statements in front of its first operand; `(s, a &amp;&amp; b)` would compute a value</summary>
        // rcil2c.py:955
        public Lst<Val> before(Lst<Val> c, string pre) {
            if (pre == "") return c;
            string k = (string)c[0];
            if (k is "a" or "b" or "n") return list(k, Val.Of(before(sub(c[1]), pre))) + c.Cut(2);
            return list(pre + k, c[1], c[2]);
        }

        /// <summary>label -> index of the first label of its run</summary>
        // rcil2c.py:964
        public static Dict<long, long> places([As(typeof(rcil.Row))] Lst<Lst<Val>> L) {
            var at = new Dict<long, long>();
            foreach (var (i, x) in enumerate(L)) if (x[0] == "lab") at[(long)x[1]] = i != 0 && L[i - 1][0] == "lab" ? at[(long)L[i - 1][1]] : i;
            return at;
        }

        /// <summary>label -> indexes of the items that jump to it</summary>
        // rcil2c.py:973
        public static Dict<long, Lst<long>> users([As(typeof(rcil.Row))] Lst<Lst<Val>> L) {
            var @out = new Dict<long, Lst<long>>();
            void put(Val t, long i) => @out.SetDefault((long)t, () => []).Add(i);
            foreach (var (i, x) in enumerate(L))
                if (x[0] == "if") put(x[2], i);
                else if (x[0] == "goto") put(x[1], i);
                else if (x[0] == "switch") foreach (var t in sub(x[2])) put(t, i);
            return @out;
        }

        /// <summary>inverse of LgRemoveBreakBlocks1 1004a6b0: each run of blocks that stands inside a loop and does not belong to it goes
        /// behind the loop's tail, the runs in their old order and in front of all that stood behind the loop.  FgMoveBlock 1004b190
        /// turns the test in front of a run round (LgInvertBreak 101a92e0).  A tail that fell through into the code behind the loop
        /// is turned round as well and gets a jump back of its own, opcode 0x103 (FgBreakFallThrough 101070e0): a test directly in
        /// front of such a jump is the loop's own, all others that lead to a run had it as their body.  A run that several tests lead
        /// to stood behind the last of them.  The runs keep their order: one whose last test stands in front of a run taken back before
        /// is the code behind the loop</summary>
        // rcil2c.py:981
        public Lst<Lst<Val>> breaks([As(typeof(rcil.Row))] Lst<Lst<Val>> L) {
            var done = new Dict<long, long>();                                            // top label of a loop -> label behind the last run taken back
            while (true) {
                var at = places(L); var us = users(L);
                Lst<long> uses(long t) => us.Get(t) ?? [];
                bool again = false;
                foreach (var (q, y) in enumerate(L)) {
                    if (y[0] != "goto" || at.Get((long)y[1], q) >= q) continue;
                    long p = at[(long)y[1]]; var run = this.run(L, q + 1);
                    if (this.run(L, p).SelectMany(uses).Any(i => i > q)) continue;       // not the tail: a later jump goes back as well
                    var u = sorted(set(run.SelectMany(uses)));
                    long r = q + 1 + run.Count;
                    if (u.Count == 0 || u[0] <= p || u[-1] >= q || u.Any(i => L[i][0] != "if" || L[i][3] == "back" || sub(L[i][1])[0] == "n")) continue;
                    // the test at the head of a loop that LgZtripTest1 100496c0 had turned (unrotate) leads to the loop's own exit, which follows its last block: no break block.
                    // Option RCPR_headexit, "0" = off
                    if (optin_("headexit") && u.Any(i => heads.Contains(L[i]))) continue;      // off unless "1" (review 7: fitted to one function, no gain)
                    long z = u[-1];
                    if (z == q - 1 && (long)y[2] == 0x103) continue;                     // the loop's own test
                    if (done.TryGet((long)y[1], out long l0) && z < at[l0]) continue;
                    if (stretch(L, r, uses) is not var (e, tail)) continue;
                    if (!at.Items.Any(t => t.v >= e && uses(t.k).Any(i => p < i && i < q))) continue;   // the loop's only way out is no break block
                    long @new = 2000 + L.Count;
                    while (at.Has(@new)) @new += 1;
                    done[(long)y[1]] = @new;
                    var w = L[z];
                    L = L.Cut(0, z) + [list("if", item("n", w[1]), @new, "exit", w[4])] + L.Cut(u.Count > 1 ? q + 1 : r, e) + tail + [list("lab", @new)] + L.Cut(z + 1, q + 1) + L.Cut(e);
                    again = true;
                    break;
                }
                if (!again) return L;
            }
        }

        /// <summary>the blocks from r on that are reached only from each other: where they end, and the jump to write when the last one falls
        /// into what stands behind them; null: they run off the end, or something behind them jumps in</summary>
        (long, Lst<Lst<Val>>)? stretch([As(typeof(rcil.Row))] Lst<Lst<Val>> L, long r, Func<long, Lst<long>> uses) {
            // a call that never comes back (0x54e behind it: RdrFunction 1014a5a0, the "never" branch) ends its block as a jump does: LgRemoveBreakBlocks1 1004a6b0 moves such a
            // block out of the loop on its own, and nothing falls from it into the block behind.  Option RCPR_deadend, "0" = off
            bool leaves(Lst<Val> x) => x[0] == "goto" || x[0] == "ret" || x[0] == "switch" || optin_("deadend") && x[0] == "txt" && x.Count > 2 && x[2].As<rcil.Row>() is { i: long xi } && dead.Has(xi);
            long e = r; Lst<Lst<Val>>? tail = null;
            while (e < L.Count && tail is null) {
                if (L[e][0] != "lab") {
                    e += 1;
                    continue;
                }
                long f = e;
                while (f < L.Count && L[f][0] == "lab") f += 1;
                var by = L.Cut(e, f).SelectMany(x => uses((long)x[1])).ToLst();
                bool falls = !leaves(L[e - 1]);
                if (by.Any(i => i < r)) tail = falls ? [list("goto", L[e][1], 0x547)] : [];
                else if (!falls && !by.Any(i => i < e)) tail = [];
                else e = f;
            }
            if (tail is null && !leaves(L[-1])) return null;
            if (L.Cut(r, e).Any(x => x[0] == "lab" && uses((long)x[1]).Any(i => i < r || i >= e))) return null;
            return (e, tail ?? []);
        }

        /// <summary>`A || B`, `A &amp;&amp; B` out of neighbouring tests: x jumps right behind y: control goes on when x jumps or y does
        /// not; x and y with one target: it goes on when neither jumps.  Statements between them become comma operands.</summary>
        // rcil2c.py:1020
        public Lst<Lst<Val>> shortcut([As(typeof(rcil.Row))] Lst<Lst<Val>> L, bool all = false) {
            while (true) {
                var us = users(L);
                L = new(L.Where(x => x[0] != "lab" || us.Has((long)x[1])));
                bool again = false;
                foreach (var (j, y) in enumerate(L)) {
                    if (y[0] != "if" || y[3] == "break" || y.Count > 5) continue;
                    long i = j - 1;
                    while (i >= 0 && comma(L[i])) i -= 1;
                    if (i < 0 || L[i][0] != "if" || L[i][3] == "break" || L[i].Count > 5) continue;
                    var x = L[i]; var after = run(L, j + 1);
                    string pre = joined(L.Cut(i + 1, j));
                    if (exitbreak(L, i, j)) continue;
                    Lst<Val> c;
                    if (after.Has((long)x[2])) c = list("a", x[1], Val.Of(before(sub(y[1]), pre)));
                    else if (x[2] == y[2] && (pre == "" || all)) c = list("b", x[1], Val.Of(before(sub(y[1]), pre)));
                    else continue;
                    L.SetCut(i, j + 1, [list("if", Val.Of(c), y[2], y[3], y[4])]);
                    again = true;
                    break;
                }
                if (!again) return L;
            }
        }
        /// <summary>x = L[i] and y = L[j] are the last tests of a loop (y jumps back, or the jump behind it does) and x leaves the loop for a label that a `break` inside the loop
        /// jumps to as well.  Joined, they would be `do .. while (!x && y)`: the way out of the condition gets a label of class 5, the `break` one of class 6 (seen in the label records;
        /// which routine gives the classes is not verified in the code: ch02 02.4.1 says a loop condition never reaches RdrShortCircuit),
        /// and FgCoalesceLabels 100b2c30 does not join two such labels (FgCantCoalesceLabel 100b2e60: classes 0, 5, 6, 7, 0xc, 'Z' are kept while TLS+0xdca8 is set), so two labels
        /// would stand behind the loop where the list has one.  Written `if (x) break;` in the body, x leads to the label of the `break`.  Option RCPR_dobreak, OFF unless "1": review 7
        /// measured 15 first lists worse and no gain; the test compares places, so one label behind the loop and two labels standing together look the same</summary>
        bool exitbreak(Lst<Lst<Val>> L, long i, long j) {
            if (!optin_("dobreak") || L[i][0] != "if") return false;
            var at = places(L); var y = L[j]; long top;
            if (y[0] == "if" && at.Get((long)y[2], j) < j) top = at[(long)y[2]];
            else if (j + 1 < L.Count && L[j + 1][0] == "goto" && at.Get((long)L[j + 1][1], j + 1) < j) top = at[(long)L[j + 1][1]];
            else return false;
            long t = at.Get((long)L[i][2], -1); if (t <= j) return false;
            for (long k = top; k < i; k++) if (L[k][0] == "goto" && at.Get((long)L[k][1], -1) == t) return true;
            return false;
        }

        /// <summary>statements as the front of a comma expression</summary>
        static string joined(Lst<Lst<Val>> L) => string.Concat(L.Select(t => ((string)t[1]).Cut(0, -1) + ", "));

        /// <summary>a loop's last test with the jump back behind it: the setup phase joins them unless a break block stood
        /// between.  Jump back 0x103: made for the loop's own test when the break block came between (FgBreakFallThrough 101070e0),
        /// `do {..} while`; 0x547 is the jump of an endless loop, the test in front of it a break.  (A list from bytes has no 0x103.)</summary>
        // rcil2c.py:1046
        public Lst<Lst<Val>> bottoms([As(typeof(rcil.Row))] Lst<Lst<Val>> L) {
            for (long i = 0; i + 1 < L.Count; i++) {
                var x = L[i]; var y = L[i + 1];
                if (x[0] == "if" && x[3] == "exit" && y[0] == "goto" && (y[2] == 0x103 || on(F.low)) && places(L).Get((long)y[1], i) < i && (long)y[1] is < 1000 or >= 2000 && run(L, i + 2).Has((long)x[2]))
                    L.SetCut(i, i + 2, [list("if", item("n", x[1]), y[1], "back", x[4])]);
            }
            return L;
        }

        /// <summary>a statement that can stand in a comma expression</summary>
        // rcil2c.py:1058
        public bool comma([As(typeof(rcil.Row))] Lst<Val> x) {
            if (x[0] != "txt") return false;
            // MSVC 2012 silently drops void intrinsics (e.g. _mm_store_ps) on the LHS of a comma operator
            if (x.Count > 2 && x[2].As<rcil.Row>() is { op: 0x553 } rr && S.tops(rr).Item2.Count == 0) return false;
            string t = (string)x[1];
            return !t.StartsWith("if", "__", "//", "_mm_store") && !decls.Values.Contains(t.Cut(0, -1));
        }

        /// <summary>the labels standing at L[i:]</summary>
        // rcil2c.py:1062
        public Set<long> run([As(typeof(rcil.Row))] Lst<Lst<Val>> L, long i) {
            var @out = new Set<long>();
            for (; i < L.Count && L[i][0] == "lab"; i++) @out.Add((long)L[i][1]);
            return @out;
        }

        /// <summary>the loop whose top is the label run at L[i], or None: (first body item, last jump, head text, tail text)</summary>
        // rcil2c.py:1070
        public (long, long, string, string)? loop([As(typeof(rcil.Row))] Lst<Lst<Val>> L, long i, long hi) {
            var top = run(L, i);
            long k = i + top.Count, q = -1;
            for (long y = k; y < hi; y++) if (L[y][0] == "goto" && top.Has((long)L[y][1]) || L[y][0] == "if" && top.Has((long)L[y][2])) q = y;
            if (q < 0) return null;
            // Labels of loops stand together in the list when FgCoalesceLabels 100b2c30 keeps them apart (FgCantCoalesceLabel 100b2e60: classes 5, 6, 7, 0xc ..), outer loop first
            // (the classes of the loop labels and the order are seen in the label records only: not verified in the code).
            // The last jump back leads to this loop's own label; the labels behind it in the run are tops of loops inside, which begin the body.  Option RCPR_innertop, "0" = off
            if (on_("innertop") && (L[q][0] == "goto" ? L[q][1] : L[q][2]) is var tq)
                for (long y = i; y < k - 1; y++) if (L[y][1] == tq) { k = y + 1; top = run(L, i).Where(l => Enumerable.Range((int)i, (int)(k - i)).Any(z => (long)L[z][1] == l)).ToSet(); break; }
            if (L[q][0] == "if") return (k, q, "do {", $"}} while {cj(cond_(L[q]))};");
            var end = run(L, q + 1); long z = k;
            while (z < q && comma(L[z])) z += 1;
            long w = step(L, k, q, top);
            string inc = ", ".Join(L.Cut(w, q).Select(t => ((string)t[1]).Cut(0, -1)));
            if (z < w && L[z][0] == "if" && L[z][3] == "exit" && end.Has((long)L[z][2])) {
                string c = cf(before(cond_(L[z]), joined(L.Cut(k, z))));
                return (z + 1, w, inc != "" ? $"for (; {c}; {inc}) {{" : $"while {c} {{", "}");
            }
            return (k, w, $"for (;; {inc}) {{", "}");
        }

        /// <summary>numbers of the expression temporaries a statement is made of</summary>
        // rcil2c.py:1092
        public Lst<long> ids(rcil.Row r) {
            var @out = new Lst<long>(); var st = new Lst<rcil.Row> { r };
            while (st.Count > 0)
                foreach (var o in st.Pop().src ?? [])
                    if (o.k == 1 && S.istemp(o) && S.defs.Get(S.key(o.sym!.Value)) is { } d) {
                        long n = syms[o.sym.Value].id ?? 0;
                        if (!@out.Contains(n)) {
                            @out.Add(n);
                            st.Add(d);
                        }
                    }
            return @out;
        }

        /// <summary>number of the variable definition a statement makes (EnumerateDefinitions: in the order of the raw list)</summary>
        // rcil2c.py:1106
        public static long number(rcil.Row r) {
            foreach (var o in r.dst ?? []) if (o.k == 2 && on(o.hex)) return Bytes.FromHex(o.hex!).U32(0x18);
            return 0;
        }

        /// <summary>first item of the third part of a written `for`: the front end puts it in front of the test, the block order
        /// walk of the setup phase behind the body; definitions and temporaries are numbered before that, so its numbers
        /// are lower than those of the body and of the test</summary>
        // rcil2c.py:1113
        public long step([As(typeof(rcil.Row))] Lst<Lst<Val>> L, long k, long q, Set<long> top) {
            long w = q;
            while (w > k && comma(L[w - 1]) && L[w - 1].Count > 2) w -= 1;
            if (w == q) return q;
            long? h = null;
            foreach (long t in top) if (head.TryGet(t, out long at) && (h is null || at < h)) h = at;
            var test = new Lst<long>();
            if (h is not null)
                foreach (var r in F.rows)
                    if (r.i >= h && r.kind == 0x11 && r.op == 0x546) {
                        test = ids(r);
                        break;
                    }
            static rcil.Row row(Lst<Val> t) => t[2].As<rcil.Row>()!;
            var num = new Lst<long>(L.Cut(k, q).Select(t => t[0] == "txt" && t.Count > 2 ? number(row(t)) : 0));
            for (; w < q; w++) {
                var mine = num.Cut(w - k).Where(n => n != 0).ToLst(); var rest = num.Cut(0, w - k).Where(n => n != 0).ToLst();
                bool ok;
                if (mine.Count > 0 && rest.Count > 0) ok = num[w - k] != 0 && mine.Max() < rest.Min();
                else {                                                                // only temporaries tell
                    var got = L.Cut(w, q).Select(t => ids(row(t))).ToLst();
                    ok = got[0].Count > 0 && test.Count > 0 && got.SelectMany(g => g).Max() < test.Min();
                }
                if (ok) return w;
            }
            return q;
        }

        // rcil2c.py:1138
        public string jump(long lab, Set<long> brk, Set<long> cont) {
            if (ex.Has(lab) && ret is null && on(F.low) && !brk.Has(lab)) return "return;";
            return brk.Has(lab) ? "break;" : cont.Has(lab) ? "continue;" : @goto(lab);
        }

        /// <summary>L[lo:hi] with real blocks: a forward test whose target lies in this block is an if, with an else when the
        /// first part ends in a jump over the second (the parts change places when the compiler made that jump: 0x103);
        /// a label jumped back to from this block is a loop; other jumps stay goto (each written one makes jump blocks,
        /// which the setup phase does not always remove).
        /// after: labels control reaches at the end of this block (used for lists lifted from bytes only).</summary>
        // rcil2c.py:1143
        public void block([As(typeof(rcil.Row))] Lst<Lst<Val>> L, long lo, long hi, Lst<Val> @out, Set<long> brk, Set<long> cont, Set<long>? after = null) {
            bool low = on(F.low);
            after ??= [];
            long i = lo;
            if (low && hi > lo && L[hi - 1][0] == "goto" && after.Has((long)L[hi - 1][1])) hi -= 1;
            while (i < hi) {
                var x = L[i];
                if (x[0] == "lab") {
                    var top = run(L, i);
                    var lp = loop(L, i, hi);
                    if (lp is var (k1, _, _, _) && k1 > i && k1 < i + top.Count) top = L.Cut(i, k1).Select(z => (long)z[1]).ToSet();   // inner loop tops begin the body (loop, innertop)
                    foreach (long l in sorted(top)) {
                        if (swat.Get(l) is { } cs) @out.Add(" ".Join(cs) + " ;");
                        swat.Pop(l, null!);
                        @out.Add(l);
                    }
                    i += top.Count;
                    if (lp is var (k, q, head, tail)) {
                        @out.Add(head);
                        long c = q, e0 = q;
                        while (e0 < hi && !(L[e0][0] == "goto" || L[e0][0] == "if")) e0 += 1;   // the jump back stands behind the third part of a for
                        while (c > k && L[c - 1][0] == "lab") c -= 1;
                        var cl = tail != "}" || e0 > q ? run(L, c) : top;
                        block(L, k, q, @out, run(L, e0 + 1), cl, cl);
                        @out.Add(tail);
                        i = e0 + 1;
                    }
                    continue;
                }
                i += 1;
                if (x[0] == "goto") {
                    @out.Add(jump((long)x[1], brk, cont));
                    continue;
                }
                if (x[0] == "switch") {
                    long e_ = bodied(L, x, i, hi, @out, cont, after);
                    if (e_ < 0) @out.Add(jumps(x));
                    else i = e_;
                    continue;
                }
                if (x[0] != "if") {
                    if (x.Count > 2 && x[2].As<rcil.Row>() is { p: long tuple }) origin.SetDefault((string)x[1], () => []).Add(tuple);
                    @out.Add(x[1]);
                    continue;
                }
                long to = (long)x[2], t = at.Get(to, -1);
                if (low && after.Has(to) && !(i <= t && t <= hi) && !brk.Has(to)) t = hi;
                if (x.Count > 5 && ex.Has(to) && ret is null) {
                    @out.Add($"if {cj(cond_(x))} return;");
                    continue;
                }
                if (x[3] != "exit" || !(i <= t && t <= hi) || x.Count > 5) {
                    if (x.Count > 5 && !off("elabs")) elabs.SetDefault(to, () => []).Add((long)x[5]);
                    @out.Add($"if {cj(cond_(x))} {jump(to, brk, cont)}");
                    continue;
                }
                long e = t > i && L[t - 1][0] == "goto" ? at.Get((long)L[t - 1][1], -1) : -1;
                e = t < e && e <= hi ? e : 0;
                if (low && e == 0 && i < t && t < hi && L[t - 1][0] == "goto" && after.Has((long)L[t - 1][1])) e = hi;

                Set<long> then(long p) {                                              // labels behind the end of a part
                    var s = run(L, p);
                    if (L.Cut(p, hi).All(y => y[0] == "lab")) s.Update(after);
                    return s;
                }
                for (long j = i; e != 0; i = j) {                                       // more tests that lead to the other part, statements between them: two ifs in each other could not share it
                    while (j < t && comma(L[j])) j += 1;
                    if (j >= t - 1 || L[j][0] != "if" || L[j][3] != "exit" || L[j].Count > 5 || at.Get((long)L[j][2], -1) != t) break;
                    x = list("if", item("b", x[1], Val.Of(before(sub(L[j][1]), joined(L.Cut(i, j))))), x[2], x[3], x[4]);
                    j += 1;
                }
                var (a1, b1, a2, b2) = (i, e != 0 ? t - 1 : t, t, e);
                // The arms stay in list order (option RCPR_listorder, "0" = the parts change places behind a jump 0x103, as before).  The order walk (FgChangeNextToDFOEx 10107f80)
                // gives a list in its own order back unchanged (argued from the walk's rule, rc_passes 22.3, and checked on samples: not verified in the code; the old swap
                // was right where the walk did swap the arms of a written goto, 22.3 probe 2): at a test the far successor is visited first and so placed last, so `if (fall) {X} else {Y}` written in list order
                // keeps X in front of Y, and the jump the walk made behind X (FgBreakFallThrough 101070e0) stands where the front end puts the jump over the else
                if (e != 0 && L[t - 1][2] == 0x103 && !on_("listorder")) {
                    (a1, b1, a2, b2) = (a2, b2, a1, b1);
                    @out.Add($"if {cj(cond_(x))} {{");
                } else @out.Add($"if {cf(cond_(x))} {{");
                block(L, a1, b1, @out, brk, cont, then(e != 0 ? e : t));
                if (e != 0) {
                    @out.Add("} else {");
                    block(L, a2, b2, @out, brk, cont, then(e));
                }
                @out.Add("}");
                i = e != 0 ? e : t;
            }
        }

        /// <summary>the variables and struct members to be named once at the top (`(void)x;`): operands of equal weight are ordered by the number of
        /// their symbol (OptCmpHashVal 100aabb0), a number is given at the first mention in the body (getsym 10123ee0), those
        /// of an expanded callee come later; the statement itself leaves nothing (RdrGetTuples, SduRemoveNoEffect)</summary>
        public (Lst<string> L, Lst<string> top) numbered(Lst<string> L, IEnumerable<long> own) {
            var first = new Dict<string, long>(); long at = 0; var home = new Dict<long, (int line, long at)>();      // where a variable is declared
            var hcall = new Dict<string, long>();
            foreach (long b in own) home[b] = (-1, 0);
            // collect candidate member paths for struct/union locals & formals so we can track first mention of child symbols (v.o0, v.o4, ...)
            var childExprs = new Lst<(string expr, long id, long b)>();
            foreach (var (s, d) in syms.Items) {
                if (d.@base is not long b || b == 0 || b == s || d.id is not > 0 || !nm.Has(b) || vol.Get(b, 0) != 0) continue;
                if (paths.Get(b)?.Get((d.off ?? 0, d.cls ?? 0, d.tsize ?? 0)) is string p) childExprs.Add((nm[b] + p, d.id.Value, b));
            }
            var childFirst = new Dict<string, long>();
            var childByBase = new Dict<string, Lst<string>>();
            foreach (var (ex, _, b) in childExprs) childByBase.SetDefault(nm[b], () => []).Add(ex);
            foreach (var (k, x) in enumerate(L)) {
                if (x.StartsWith("{ ")) foreach (var (b, d) in decls.Items) if (!home.Has(b) && nm.Has(b) && x.Contains(" " + d + ";")) home[b] = ((int)k, at);
                if (x.StartsWith("{ ")) continue;
                foreach (string h in HELPER.findall(x)) if (!hcall.Has(h)) hcall[h] = at + 1;
                foreach (var m in AVT.finditer(x)) {
                    at++;
                    string w = m.g();
                    if (!first.Has(w)) first[w] = at;
                    if (childByBase.TryGet(w, out var cands)) {
                        int pos = (int)m.start();
                        foreach (string ex in cands) {
                            if (childFirst.Has(ex) || pos + ex.Length > x.Length) continue;
                            if (x.AsSpan(pos, ex.Length).SequenceEqual(ex.AsSpan())) {
                                int end = pos + ex.Length;
                                if (end == x.Length || !(char.IsLetterOrDigit(x[end]) || x[end] == '_')) childFirst[ex] = at;
                            }
                        }
                    }
                }
            }
            var items = new Lst<(string expr, long id, int line, long homeAt, long firstAt, bool emit)>();
            var seenExpr = new Set<string>();
            foreach (long b in home.Keys)
                if (nm.Has(b) && vol.Get(b, 0) == 0 && !arr.Get(b, false) && first.TryGet(nm[b], out long fa) && syms[b].id is long sid && sid > 0 && seenExpr.Add(nm[b]))
                    items.Add((nm[b], sid, home[b].line, home[b].at, fa, true));
            foreach (var (ex, sid, b) in childExprs) {
                if (!seenExpr.Add(ex) || !childFirst.TryGet(ex, out long fa)) continue;
                if (home.TryGet(b, out var hm)) items.Add((ex, sid, hm.line, hm.at, fa, true));
                else if (formals.Contains(b)) items.Add((ex, sid, -1, 0, fa, true));
            }
            foreach (var (h, fa) in hcall.Items)
                if (hmin.TryGet(h, out long hid) && hid > 0) items.Add((h, hid, -1, 0, fa, false));
            items = items.OrderBy(a => a.id).ToLst();
            var early = new HashSet<int>();
            double place(int i) => early.Contains(i) ? items[i].homeAt + 0.5 : items[i].firstAt;
            for (bool more = true; more;) {
                more = false;
                for (int i = 0; i < items.Count; i++) if (items[i].emit && !early.Contains(i))               // one with a higher number stands in front, and naming this one goes in front of it
                    if (Enumerable.Range(i + 1, items.Count - i - 1).Any(j => place(j) < place(i) && items[i].homeAt + 0.5 <= place(j))) { early.Add(i); more = true; }
            }
            var Q = new Lst<string>(L);
            foreach (var g in Enumerable.Range(0, items.Count).Where(early.Contains).GroupBy(i => items[i].line))
                if (g.Key >= 0) Q[g.Key] += string.Concat(g.Select(i => $" (void){items[i].expr};"));
            return (Q, [.. Enumerable.Range(0, items.Count).Where(i => early.Contains(i) && items[i].line < 0).Select(i => items[i].expr)]);
        }

        /// <summary>locals of inner scopes are declared in a block around the lines that use them. The compiler keeps the front
        /// end's scopes until the alias analysis (ItfRemoveScopes); an address-taken local is alive only inside its scope,
        /// which decides shared frame slots, tail calls and stores that may be dropped</summary>
        // rcil2c.py:1211
static readonly Rx HOLDS = re.compile(@"^(v\d+)(?:\.\w+)* = ");
public (Lst<string>, Set<long>) scoped(Lst<string> L, Lst<long> at) {
            var S = F.scopes ?? [];
            var of = scopeof();
            var mine = new Dict<long, Lst<long>>();
            foreach (long b in locals) if (of.Has(b) && !subst.Has(b) && !inloop.Contains(b)) mine.SetDefault(of[b], () => []).Add(b);
            if (mine.Count == 0) return (L, []);
            var lev = new Lst<long>(); long d = 0;
            foreach (string x in L) {
                string y = x.Strip();
                if (y.StartsWith("}")) d -= 1;
                lev.Add(d);
                if (y.EndsWith("{")) d += 1;
            }
            bool shut(long i) => L[i].Strip().StartsWith("}");
            (long, long) hull(long lo, long hi) {
                long m = min(lev.Cut(lo, hi + 1));
                while (true) {
                    while (lev[lo] != m || shut(lo)) lo -= 1;
                    while (lev[hi] != m || L[hi].Strip().EndsWith("{")) hi += 1;
                    long k = min(lev.Cut(lo, hi + 1));
                    if (k == m) return (lo, hi);
                    m = k;
                }
            }
            var use = new Dict<string, Lst<long>>();
            foreach (var (i, x) in enumerate(L)) foreach (string w in set(VT.findall(x))) use.SetDefault(w, () => []).Add(i);
            bool under(long i, long j) {
                long? k = i;
                while (k is long z && z != j) k = S[z].up;
                return k == j;
            }
            var span = new Dict<long, (long, long)>();
            // the address of a variable counts as "anywhere" between the two marks of its scope (ComputeReachesAndAliases 101ca080), so the block reaches as far as they do
            var home = new Dict<long, long>(); if (on_("reach")) foreach (var (i, s) in enumerate(S)) foreach (long p in s.rows) home[p] = i;
            foreach (long i in sorted(mine)) {
                var u = new Lst<long>();
                foreach (var (j, B) in mine.Items) if (under(j, i)) foreach (long b in B) u.Extend(use.Get(nm[b]) ?? []);
                // a variable whose address was put into another object lives as long as that object is used: at the end of the scope (0x577) its stores are dead (GoptDeadStores 1009cb80), and the program would not have them
                var held = new Set<string>(); void through(string v, long upto) { foreach (long k in use.Get(v) ?? []) if (HOLDS.match(L[k].Strip()) is { } h && h.g(1) != v && re.compile($@"&{v}\b").Has(L[k]) && held.Add(h.g(0) + k)) { string to = h.g(1), field = h.g(0); long end = L.Count; foreach (long q in use.Get(to) ?? []) if (q > k && L[q].Strip().StartsWith(field)) { end = q; break; } foreach (long q in use.Get(to) ?? []) if (q > k && q < end) u.Add(q); through(to, end); } }
                if (u.Count > 0) foreach (var (j, B) in mine.Items) if (under(j, i)) foreach (long b in B) through(nm[b], L.Count);
                if (u.Count > 0 && mine[i].Any(b => (syms[b].f9 & 2) != 0)) foreach (var (k, p) in enumerate(at)) if (home.TryGet(p, out long h) && under(h, i)) u.Add(k);
                if (u.Count > 0) span[i] = hull(min(u), max(u));
            }
            // The front end's scopes nest (ItfRepairScopes 10099610 lists every local in the scope it is used in, ch05 05.3.1-2), so a scope's block holds those of all its inner scopes:
            // the span of each scope is widened to its inner ones' before blocks are chosen; without that a crossing drops the inner scope and its objects go to the top, where
            // ItfRemoveScopes 100cc6d0 gives them no 0x577 (05.3.5).  Option RCPR_nest, "0" = off
            if (on_("nest"))
                for (bool more = true; more;) {
                    more = false;
                    foreach (long i in span.Keys.ToList()) {
                        long? p = S[i].up;
                        while (p is long q && !span.Has(q)) p = S[q].up;
                        if (p is not long par) continue;
                        var (a0, z0) = span[i]; var (pa, pz) = span[par];
                        if (a0 < pa || z0 > pz) { span[par] = hull(min(a0, pa), max(z0, pz)); more = true; }
                    }
                }
            var ok = new Lst<long>();
            foreach (long i in sorted(span, i => span[i].Item1 - span[i].Item2)) {     // the widest first; no partial overlaps
                var (a, z) = span[i];
                if (ok.All(j => { var (p, q) = span[j]; return z < p || a > q || a >= p && z <= q; })) ok.Add(i);
            }
            if (ok.Count == 0) return (L, []);
            var @out = new Lst<string>(); var inner = new Set<long>();
            foreach (var (k, x) in enumerate(L)) {
                foreach (long i in ok)
                    if (span[i].Item1 == k) {
                        @out.Add("{ " + " ".Join(mine[i].Select(b => decls[b] + ";")));
                        inner.Update(mine[i]);
                    }
                @out.Add(x);
                foreach (long i in ok) if (span[i].Item2 == k) @out.Add("}");
            }
            return (@out, inner);
        }
        /// <summary>variable -> number of the inner scope it is declared in</summary>
        Dict<long, long> scopeof() {
            var of = new Dict<long, long>();
            foreach (var (i, s) in enumerate(F.scopes ?? [])) if (!s.whole) foreach (long b in s.syms) of[@base(b)] = i;
            return of;
        }

        /// <summary>rows of the expression tree a statement is made of</summary>
        // rcil2c.py:1275
        public Set<long> tree(rcil.Row r) {
            var @out = new Set<long> { r.i!.Value }; var st = new Lst<rcil.Row> { r };
            while (st.Count > 0)
                foreach (var o in st.Pop().src ?? [])
                    if (defrow(o) is { } q && @out.Add(q.i!.Value)) st.Add(q);
            return @out;
        }

        /// <summary>a local without a name in its front-end record: the variable of a parameter (`ActualsToFormals` 10060930: the formal's own symbol gets a new
        /// record without a name) or of the result (`InlineInlinee` 100ba7b0) of an expanded call.  `GoptCanCopyValue` 1010f280 asks for the name (record +4), not for
        /// symbol byte +9 bit 0: that one marks the first formal of a member function (`RdrEntry` 100bed50) and goes with it into the caller.  In lists the reader
        /// makes nothing has a name; there the bit is the mark (rcun.param, rclow)</summary>
        public bool nameless(long b) { var d = syms[b]; return d.kind == 4 && (((d.f9 ?? 0) & 1) != 0 || !on(F.low) && !on(d.name) && NAMELESS); }
        /// <summary>RC_NAMELESS=0: only the marked ones, as before 2026-12-24</summary>
        static readonly bool NAMELESS = env("RC_NAMELESS") != "0";

        /// <summary>parameters of inlined functions the compiler bound to a variable (`nameless`): only into a variable without a name
        /// GoptCanCopyValue 1010f280 puts the common subexpression it was given; a local of the text keeps its own copy. {variable: (row that binds it, rows from there to its last use)}</summary>
        // rcil2c.py:1286
        public Dict<long, (long, Set<long>)> bindings() {
            var @out = new Dict<long, (long, Set<long>)>();
            bool can(long b) { var d = syms[b]; return nameless(b) && (d.cls <= 5 || !on(F.low) && d.cls == 6) && !nobind.Has(b) && !flagbase.Has(b) && !(F.keep is { } k && k.Has(b)); }
            if (env("RC_NOHELP") == "1" || !locals.Any(can)) return @out;
            var st = new Lst<(rcil.Row r, Set<long> rows, Set<long> seen)>();
            foreach (var (_, _, r) in S.@out) {
                var t = tree(r); var seen = new Set<long>();
                foreach (long i in t) {
                    var q = rowat(i);
                    foreach (var o in q.src ?? [])
                        if (o.k is 2 or 3 && on(o.sym)) seen.Add(@base(o.sym!.Value));
                        else if (o.k is 5 or 6 && on(o.msym)) seen.Add(@base(o.msym!.Value));
                    foreach (var o in q.dst ?? [])
                        if (o.k is 2 or 3 && on(o.sym) && ReferenceEquals(q, r)) seen.Add(@base(o.sym!.Value));
                        else if (o.k is 5 or 6 && on(o.msym)) seen.Add(@base(o.msym!.Value));
                }
                st.Add((r, t, seen));
            }
            var lab = new Dict<long, long>();
            foreach (var (j, x) in enumerate(st)) if (x.r.kind == 0x1a) lab[F.labels[x.r.p!.Value]] = j;
            var back = new Lst<(long, long)>();
            foreach (var (j, x) in enumerate(st)) foreach (var o in x.r.src ?? []) if (o.k == 4 && o.label is long l && lab.TryGet(l, out long a) && a < j) back.Add((a, j));
            var at0 = new Dict<long, long>(); group = new(); hreads = new(); hkills = []; straight = [];
            foreach (long b in locals) {
                if (!can(b)) continue;
                var u = new Lst<long>(enumerate(st).Where(t => t.x.seen.Has(b)).Select(t => t.i));
                if (u.Count == 0) continue;
                var r = st[u[0]].r;
                if (syms[b].cls == 6) {
                    // ActualsToFormals 10060930 copies a by-value struct argument with a single op_525, from memory (RdrAssign 100a6be0 on k==6 always emits two) and from a
                    // variable (written as an assignment it is one as well, but not when the variable is a reference parameter of the helper around it: read through a pointer, two)
                    if (r.op != 0x525 || r.dst!.Count != 1 || r.dst[0].k != 2 || @base(r.dst[0].sym!.Value) != b || S.tops(r).Item1 is not { Count: 1 } ss || ss[0].k is not (6 or 2)) continue;
                } else if (r.op != 0x510 || r.dst!.Count == 0 || r.dst[0].k != 2 || @base(r.dst[0].sym!.Value) != b) continue;
                long lo = u[0], hi = u[-1];
                foreach (var (a, z) in back) if (lo <= a && a <= hi && hi < z) hi = z;   // a loop belongs to the region as a whole
                @out[b] = (r.i!.Value, new(st.Cut(lo, hi + 1).SelectMany(x => x.rows)));
                if (syms[b].cls <= 5) { at0[lo] = b; if (unmoved(r)) straight.Add(b); }
            }
            // ActualsToFormals 10060930 puts the copies of one expansion directly one behind the other, the last argument's first (every one goes in behind the same
            // tuple, L155), and MergeSymTab 100ba1a0 gives their variables one scope: such a run is ONE call
            if (GROUP && !on(F.low)) {
                var of = scopeof();
                bool same(long a, long b) => of.TryGet(a, out long x) && of.TryGet(b, out long y) && x == y;
                foreach (long j in sorted(at0.Keys)) {
                    if (at0.Has(j - 1) && same(at0[j - 1], at0[j])) continue;
                    var g = new Lst<long> { at0[j] };
                    for (long k = j + 1; at0.Has(k) && same(at0[k - 1], at0[k]); k++) g.Add(at0[k]);
                    if (g.Count > 1 && !nogroup.Has(g[0])) group[g[0]] = g;
                }
            }
            return @out;
        }
        /// <summary>RC_GROUP=0: a helper of its own for every parameter, as before 2026-12-24</summary>
        static readonly bool GROUP = env("RC_GROUP") != "0";

        static long labelof(string x) => int64(x.Cut(1, x.Index(":")));

        /// <summary>the text from the binding of an inlined function's parameter to its last use becomes a helper called with the
        /// bound value: variables only read there are passed by value (the inliner puts the caller's variable back in),
        /// written ones by reference; a jump right behind the region is the helper's return</summary>
        // rcil2c.py:1321
        public (Lst<string>, Set<long>) outlined(Lst<string> L, Set<long> inner) {
            var of = scopeof();
            var name = new Dict<string, long>();
            foreach (long b in locals + formals) name[nm[b]] = b;
            var done = new Set<long>();
            foreach (string x in L) foreach (string n in TAKEN.findall(x)) if (name.TryGet(n, out long b)) taken.Add(b);

            static Set<string> words(string x) => set(AVT.findall(x));
            // (`*(s8*)(s8)v = e` stores through v and does not write it)
            bool writes(string n, string x) => re.search($@"(?<![\w.{(REASON ? ")*" : "")}]){n}(?:\.\w+|\[[^\]]*\])*\s*(?:=(?!=)|\+\+|--)", x) is not null ||
                re.search($@"&{n}\b", x) is not null || HELPER.findall(x).Any(h => hout[h].Has(n));
            Lst<long> levels() {
                var lev = new Lst<long>(); long d = 0;
                foreach (string x in L) {
                    string y = x.Strip();
                    if (y.StartsWith("}")) d -= 1;
                    lev.Add(d);
                    if (y.EndsWith("{") || y.StartsWith("{ ")) d += 1;
                }
                return lev;
            }
            Dict<long, long> where() {
                var w = new Dict<long, long>();
                foreach (var (i, x) in enumerate(L)) if (LABEL.match(x) is not null) w[labelof(x)] = i;
                return w;
            }
            var grouped = new Set<long>(group.Values.SelectMany(g => g));
            var todo = new Lst<(long n, long kind, long b)>(bind.Items.Where(t => !grouped.Has(t.k)).Select(t => ((long)t.v.Item2.Count, 0L, t.k)));
            todo.Extend(group.Items.Select(g => ((long)new Set<long>(g.v.SelectMany(b => bind[b].Item2)).Count, 0L, g.k)));
            todo.Extend(elabs.Select(g => ((long)L.Count, 1L, g)));
            foreach (var (_, kind_, b) in sorted(todo, t => (t.n, t.kind))) {
                bool kind = kind_ != 0;
                if (!kind && group.TryGet(b, out var G)) { L = together(L, G, name, of, done, levels, where, words, writes); continue; }
                var lev = levels(); long lo, hi; string? v = null;
                bool structParam = !kind && syms[b].cls == 6;
                string? structGiven = null;
                if (kind) {                                                           // early exits to one place: returns of an inlined function
                    var have = where();
                    var use = enumerate(L).Where(t => t.x.Contains($"goto L{b};")).Select(t => t.i).ToLst();
                    if (use.Count == 0) continue;
                    (lo, hi) = (use[0], have.Get(b, 0) - 1);
                    while (lo >= 0 && lev[lo] > lev[hi + 1]) lo -= 1;
                    if (lo < 0 || hi < use[-1] || L[lo].Strip().StartsWith("}")) throw new Again(elabs[b]);
                } else {
                    v = nm[b];
                    var head = structParam
                        ? enumerate(L).Where(t => t.x.StartsWith(v + " = ") || re.match($@"^\*\(\w+\*\)&{v} = ", t.x) is not null).Select(t => t.i).ToLst()
                        : enumerate(L).Where(t => t.x.StartsWith(v + " = ")).Select(t => t.i).ToLst();
                    var use = enumerate(L).Where(t => words(t.x).Has(v) && !t.x.StartsWith("{ ")).Select(t => t.i).ToLst();
                    if (head.Count == 0 || use.Count == 0 || use[0] != head[0]) throw new Again(bind: b);
                    (lo, hi) = (head[0], use[-1]);
                    if (structParam) {
                        int eq = L[lo].IndexOf(" = ");
                        string rhs = L[lo].Cut(eq + 3, -1);
                        string pty = unaligned(decls[b]).Cut(0, -v.Length - 1);
                        structGiven = re.match(@"^\*\(\w+\*\)(.*)$", rhs) is { } sm ? $"*({pty}*){sm.g(1)}" : pty.StartsWith("U_") ? $"*({pty}*)&({rhs})" : rhs;
                    }
                }
                var fail = kind ? new Again(elabs[b]) : new Again(bind: b);

                long close(long hi) {
                    while (hi < L.Count && (lev[hi] > lev[lo] || L[hi].Strip().EndsWith("{") || L[hi].StartsWith("{ "))) hi += 1;
                    if (hi >= L.Count) throw fail;
                    return hi;
                }
                if (min(lev.Cut(lo, hi + 1)) < lev[lo]) throw fail;
                hi = close(hi);
                Dict<long, long> at; Set<long> @out;
                while (true) {                                                        // jumps out of the region: to the label behind it only
                    var got = new Set<long>(L.Cut(lo, hi + 1).SelectMany(x => GOTO.findall(x)).Select(m => int64(m)));
                    at = where();
                    @out = new(got.Where(g => !(at.Get(g, -1) is long p && lo <= p && p <= hi)));
                    long nxt = hi + 1;
                    var behind = new Set<long>();
                    while (nxt < L.Count && (LABEL.match(L[nxt]) is not null || L[nxt] == "}")) {
                        if (L[nxt] != "}") behind.Add(labelof(L[nxt]));
                        nxt += 1;
                    }
                    if (@out <= behind) break;
                    long far = max(@out.Select(g => at.Get(g, -1)));
                    if (far <= hi || lev[far] != lev[lo] || min(lev.Cut(lo, far)) < lev[lo] || @out.Any(g => !at.Has(g))) throw fail;
                    long was = hi;
                    hi = close(far - 1);
                    if (hi <= was) throw fail;
                }
                foreach (var (g, i) in at.Items)                                      // nobody from outside jumps in
                    if (lo <= i && i <= hi && enumerate(L).Any(t => !(lo <= t.i && t.i <= hi) && t.x.Contains($"goto L{g};"))) throw fail;
                var R = L.Cut(lo + (kind ? 0 : 1), hi + 1);
                if (leaves(R) || R.Any(x => RETURN.search(x) is not null)) throw fail;
                // a parameter read once and never written is put in directly; it stays a variable when the function also
                // returns it (a constructor returns this): the second read, gone with the unused result
                bool once = !kind && !structParam && sum(R, x => re.findall($@"(?<![\w.]){v}\b", x).Count) == 1 && !R.Any(x => writes(v!, x));
                bool stays = !kind && !structParam && REASON && !on(F.low) && !R.Any(x => writes(v!, x)) && stands(L[lo].Cut(v!.Length + 3, -1), R, fail);
                bool named = !kind && !structParam && on_("unmoved") && syms[b].cls < 6 && !arr.Get(b, false) && !taken.Has(b) && straight.Has(b) && !R.Any(x => writes(v!, x));
                if (stays || named) once = false;
                foreach (long g in @out) R = new(R.Select(x => x.Replace($"goto L{g};", once ? $"return {v};" : "return;")));
                if (once) R.Add($"return {v};");
                var rest = L.Cut(0, lo) + L.Cut(hi + 1);
                Set<string> vars() {                                                  // variables of the region as it is now, without the parameter
                    var s = new Set<string>(R.SelectMany(words));
                    if (v is not null) s.Discard(v);
                    return s;
                }
                string? res = null;
                if (!once) {
                    var w = new Lst<string>(vars().Where(n => name.Get(n, 0) != 0 && R.Any(x => writes(n, x)) && !R.Any(x => x.Contains(decls[name[n]] + ";")) && rest.Any(x => words(x).Has(n))));
                    if (w.Count == 1 && syms[name[w[0]]].cls <= 5 && decls[name[w[0]]].EndsWith(" " + w[0]) && result(R, w[0]) is { Count: > 0 } q) (R, res) = (q, w[0]);
                }
                // a variable given to a parameter that is only read is put in directly, unless its address is taken and the body
                // stores through memory or calls (ExamineInlinee 100bb180 L115-117, InstrKills 100bb710): then the parameter is a copy
                string given = kind ? "" : structParam ? structGiven! : L[lo].Cut(v!.Length + 3, -1);
                if (!kind && !structParam && !once && !R.Any(x => writes(v!, x)) && (stays ? GIVENS : GIVEN).match(given) is { } m) {
                    if (!taken.Has(name[m.g(1)])) throw new Again(taken: name[m.g(1)]);
                    at_.Add(m.g(1));
                }
                Lst<string> pr = kind ? [] : [named ? "const " + unaligned(decls[b]).Cut(0, -v!.Length) + "&" + v : unaligned(decls[b])], own = [], arg = kind ? [] : [given]; var wr = new Set<string>();
                foreach (string n in sorted(vars(), n => (n[0], int64(n.Cut(1))))) {   // (without the one that `result` made the return value)
                    if (!name.TryGet(n, out long c)) throw fail;
                    if (R.Any(x => x.Contains(decls[c] + ";"))) continue;             // declared in the region
                    if (!rest.Any(x => words(x).Has(n)) && (kind || !words(L[lo]).Has(n)) && n[0] != 'a' && (of.Has(c) || !on(F.scopes) || syms[c].cls <= 5)) {
                        own.Add(decls[c] + ";");
                        done.Add(c);
                        continue;
                    }
                    bool w = R.Any(x => writes(n, x));
                    string t = unaligned(decls[c]);
                    if (w || syms[c].cls > 5 || arr.Get(c, false) || taken.Has(c)) {
                        // SubstituteActualAddresses 1008ba80 substitutes non-union struct references (`U_v &v`) directly to `v.oN` without copies;
                        // block member-address `&n.oN` (turns &V+c into (&V + #c)), `&n` on un-taken structs, and un-taken structs read inside `mv<...>`
                        bool okStruct = !kind && ptype(b) is not null && syms[c].cls == 6 && !arr.Get(c, false) && !unions.Has(c)
                            && !R.Any(x => re.search($@"^\*\([^)]*\)\s*&{n}\b|&{n}\.", x) is not null)
                            && (taken.Has(c) || (!R.Any(x => re.search($@"&{n}\b", x) is not null) && !rest.Any(x => x.Contains("mv<") && words(x).Has(n))));
                        bool okStructRef = structParam && syms[c].cls == 6 && taken.Has(c) && !R.Any(x => re.search($@"\b{n}\.", x) is not null);
                        if (arr.Get(c, false) || flagbase.Has(c) || (syms[c].cls > 5 && !okStruct && !okStructRef) || !t.EndsWith(" " + n)) throw fail;
                        if (!taken.Has(c) && !okStruct) throw new Again(taken: c);                 // by reference its address is taken
                        pr.Add(t.Cut(0, -n.Length) + "&" + n);
                        wr.Add(n);
                    } else pr.Add(t);
                    arg.Add(n);
                }
                // ActualsToFormals 10060930 (ch04 04.24): a parameter the inlined body never reads is put in, its copy goes; the true list has the copy `v = given` (0x525), so the
                // source's body read it.  `at(v)` reads it through a reference and leaves nothing behind (probe runs/low/claude/mprobe/m4.cpp: p2 has the copy, an empty body, `(void)v`
                // and a by-value helper have none).  Struct parameters only.  Option RCPR_atpar, "1" = on (layer A on 630 big functions: 285 -> 284, the first lists agree more, the helper changes other state)
                if (env("RCPR_atpar") == "1" && !kind && !named && v is not null && syms[b].cls == 6 && !R.Any(x => words(x).Has(v))) { need.Add("at"); R.Insert(0, $"at({v});"); }
                string h = "h" + (helpers.Count + 1);
                hout[h] = wr;
                hreads[h] = new(pr.Select(x => reads(re.findall(@"\w+", x).Last(), R)));
                if (!kind && syms[b].id is long bid && bid > 0) hmin[h] = bid;
                if (kills(R)) hkills.Add(h);
                string type = once ? unaligned(decls[b]).Cut(0, -v!.Length - 1) : on(res) ? unaligned(decls[name[res]]).Cut(0, -res.Length - 1) : "void";
                helpers.Add($"static __forceinline {type} {h}({", ".Join(pr)})\n{{\n{string.Concat((own + R).Select(x => (LABEL.match(x) is not null ? "" : "    ") + x + "\n"))}}}");
                L = L.Cut(0, lo) + [$"{(on(res) ? res + " = " : "")}{h}({", ".Join(arg)});"] + L.Cut(hi + 1);
                if (kind) continue;
                for (int i = 0; i < L.Count; i++)                                     // its declaration goes
                    if (L[i].StartsWith("{ ") && L[i].Contains(decls[b] + ";")) {
                        L[i] = L[i].ReplaceN(" " + decls[b] + ";", "", 1);
                        if (L[i] == "{") L[i] = "{ ;";
                    }
                done.Add(b);
            }
            if (on_("arms")) while (armed(ref L, name, of, done, words, writes)) { }
            var left = new Set<long>(L.SelectMany(x => GOTO.findall(x)).Select(m => int64(m)));
            L = new(L.Where(x => LABEL.match(x) is null || left.Has(labelof(x)) || x.StartsWith("L20")));
            if (at_.Count > 0) {
                need.Add("at");
                foreach (string n in sorted(at_)) {
                    if (REASON && inhelper(n, decls[name[n]])) continue;
                    long i = next(enumerate(L).Where(t => t.x.StartsWith("{ ") && t.x.Contains(" " + decls[name[n]] + ";")).Select(t => t.i), -1);
                    L.Insert(i + 1, $"at({n});");
                }
            }
            return (L, inner | done);
        }

        /// <summary>A temporary of the compiler set at the end of both arms of an if / else and read by the next statement is a `?:` that needs jumps
        /// (RdrQuestionOp 10112720).  An arm that holds more than an expression is the body of an expanded function: `p ? new (p) T(x) : 0`,
        /// the constructor returns this.  It becomes a helper, the pair the operand of the next statement.</summary>
        static void say(string t) { if (Environment.GetEnvironmentVariable("RCPR_say") == "2") Console.WriteLine("// arms: " + t); }
        bool armed(ref Lst<string> L, Dict<string, long> name, Dict<long, long> of, Set<long> done, Func<string, Set<string>> words, Func<string, string, bool> writes) {
            for (int e = 1; e < L.Count - 1; e++) {
                if (L[e] != "}") continue;
                int e2 = e - 1;
                while (e2 > 0 && L[e2] == "}") e2--;
                if (ARMSET.match(L[e2]) is not { } m2 || !name.TryGet(m2.g(1), out long t) || syms[t].kind != 3 || done.Has(t)) continue;
                string n = m2.g(1); int d = 0, mid = -1, lo = -1;
                for (int i = e - 1; i >= 0; i--) {                                    // back to `} else {` and `if (..) {` of the same level
                    string y = L[i].Strip();
                    if (y == "} else {" && d == 0) { if (mid >= 0) break; mid = i; continue; }
                    if (y.EndsWith("{") && !y.StartsWith("}") || y.StartsWith("{ ")) { if (d == 0) { lo = i; break; } d--; }
                    else if (y.StartsWith("}") && !y.EndsWith("{")) d++;
                }
                if (lo < 0 || mid < 0 || !L[lo].StartsWith("if (") || !L[lo].EndsWith(") {")) continue;
                int m1i = mid - 1;
                while (m1i > lo && L[m1i] == "}") m1i--;
                if (ARMSET.match(L[m1i]) is not { } m1 || m1.g(1) != n) continue;
                int use = e + 1;
                while (use < L.Count - 1 && L[use] == "}") use++;
                if (use > e + 1 && L[use].Strip().EndsWith("{")) continue;
                var all = enumerate(L).Where(x => words(x.x).Has(n) && !x.x.Contains(decls[t] + ";")).Select(x => (int)x.i).ToList();
                say($"{n} at {lo} {mid} {e}, all {string.Join(" ", all)}: {L[use].Cut(0, 60)}"); bool unread = all.Count == 2;                                     // `new T(x);`: nobody reads the value
                if (all.Count is not (2 or 3) || all[0] != m1i || all[1] != e2 || !unread && (all[2] != use || writes(n, L[use]) || re.findall($@"(?<![\w.]){n}\b", L[use]).Count != 1)) continue;
                var A = L.Cut(lo + 1, m1i); var Aclose = L.Cut(m1i + 1, mid);
                var B = L.Cut(mid + 1, e2); var Bclose = L.Cut(e2 + 1, e);
                var whole = L; (string call, string? h, Set<long> own)? one = null, two = null;
                (string, string?, Set<long>)? part(Lst<string> R, Lst<string> close, string x, int from, int to) {
                    if (R.Count == 0 && close.Count == 0) return (x, null, []);
                    if (R.Any(y => RETURN.search(y) is not null || GOTO.search(y) is not null || LABEL.match(y) is not null)) { say("jumps"); return null; }
                    var rest = whole.Cut(0, from) + whole.Cut(to); var S = R + [$"return {x};"] + close; Lst<string> pr = [], arg = [], own = []; var mine = new Set<long>(); var wr = new Set<string>();
                    foreach (string v in sorted(new Set<string>(S.SelectMany(words)), v => (v[0], int64(v.Cut(1))))) {
                        if (!name.TryGet(v, out long c)) return null;
                        if (R.Any(y => y.Contains(decls[c] + ";"))) continue;
                        if (!rest.Any(y => words(y).Has(v)) && v[0] != 'a' && (of.Has(c) || !on(F.scopes) || syms[c].cls <= 5)) { own.Add(decls[c] + ";"); mine.Add(c); continue; }
                        string ty = unaligned(decls[c]); if (!ty.EndsWith(" " + v)) { say("type " + ty); return null; }
                        if (S.Any(y => writes(v, y)) || syms[c].cls > 5 || taken.Has(c)) { if (!taken.Has(c)) return null; pr.Add(ty.Cut(0, -v.Length) + "&" + v); wr.Add(v); } else pr.Add(ty);
                        arg.Add(v);
                    }
                    string h = "h" + (helpers.Count + 1); hout[h] = wr; hreads[h] = new(pr.Select(y => reads(AVT.findall(y).Last(), S))); if (kills(S)) hkills.Add(h);
                    helpers.Add($"static __forceinline {unaligned(decls[t]).Cut(0, -n.Length - 1)} {h}({", ".Join(pr)})\n{{\n{string.Concat((own + S).Select(y => "    " + y + "\n"))}}}");
                    return ($"{h}({", ".Join(arg)})", h, mine);
                }
                int had = helpers.Count;
                if ((one = part(A, Aclose, m1.g(2), lo + 1, mid)) is not { } P1 || (two = part(B, Bclose, m2.g(2), mid + 1, e)) is not { } P2) { while (helpers.Count > had) helpers.RemoveAt(helpers.Count - 1); continue; }
                string to2 = $"(({L[lo].Cut(4, -3)}) ? {P1.call} : {P2.call})";
                if (unread) L = L.Cut(0, lo) + [to2[1..^1] + ";"] + L.Cut(e + 1); else L = L.Cut(0, lo) + [System.Text.RegularExpressions.Regex.Replace(L[use], $@"(?<![\w.]){n}\b", _ => to2)] + L.Cut(e + 1, use) + L.Cut(use + 1);
                foreach (long c in P1.own.Union(P2.own)) done.Add(c); done.Add(t); made += 1;
                return true;
            }
            return false;
        }

        /// <summary>how often the lines read the variable; given on to a helper it counts as often as that one reads its parameter (nested calls are expanded first, DoInline 1010b440)</summary>
        long reads(string v, Lst<string> R) {
            long n = 0; var rx = re.compile($@"(?<![\w.]){v}\b");
            foreach (string x in R) {
                n += rx.findall(x).Count;
                foreach (var m in HELPER.finditer(x)) {
                    if (!hreads.TryGet(m.g(), out var hr)) continue;
                    long d = 0, a = 0; int i0 = (int)m.end() + 1;
                    for (int i = i0; i < x.Length; i++) {
                        char c = x[i];
                        if (c == '(' || c == '<') d++;
                        else if (c == ')' && d == 0 || c == ',' && d == 0) {
                            if (x[i0..i].Trim() == v && a < hr.Count) n += hr[a] - 1;
                            (a, i0) = (a + 1, i + 1);
                            if (c == ')') break;
                        } else if (c == ')' || c == '>') d--;
                    }
                }
            }
            return n;
        }

        /// <summary>`at(n);` behind the declaration of n when that stands in a helper: a parameter by value, a variable of its own or one of a block</summary>
        bool inhelper(string n, string decl) {
            string ud = unaligned(decl);
            for (int h = 0; h < helpers.Count; h++) {
                var T = new Lst<string>(helpers[h].Split('\n'));
                long i = T[0].Contains($"({ud},") || T[0].Contains($"({ud})") || T[0].Contains($" {ud},") || T[0].Contains($" {ud})") ? 1
                    : next(enumerate(T).Where(t => t.i > 1 && (t.x == $"    {decl};" || t.x.StartsWith("    { ") && t.x.Contains($" {decl};"))).Select(t => t.i), -1);
                if (i < 0) continue;
                T.Insert(i + 1, $"    at({n});");
                helpers[h] = "\n".Join(T);
                return true;
            }
            return false;
        }
        /// <summary>the lines store through memory or call: what `KilledBetween` 100bb090 / `InstrKills` 100bb710 look for between the call and the use of the formal</summary>
        bool kills(Lst<string> R) => R.Any(x => KILLS.search(x) is not null || HELPER.findall(x).Any(h => hkills.Has(h)));
        /// <summary>a parameter that is only read, given a variable or an address. True: a variable, and it stays a copy when its address is taken, because the lines store or call (BuildArgMap
        /// 100b9e10). Fails, so that the value is written as a named local: a variable without a kill goes into the uses, an address always does (`PrepareInlinee` 100951f0 ->
        /// `SubstituteActualAddresses` 1008ba80), so the copy in the list had a reason the text does not have. False: an expression, whose reasons are `ExamineInlinee`'s</summary>
        bool stands(string given, Lst<string> R, Again fail) {
            if (!REASON) return GIVEN.match(given) is not null;
            // the value of a ?: written as a branch is a temporary with two definitions: RewriteFormals 100b99e0 puts it into the uses like a variable, however often they are, and
            // ActualsToFormals 10060930 (1006099a, 10060ab9) makes it a variable of its own. It never escapes, so no store of the body keeps the copy either (InstrKills 100bb710)
            if (forks.Has(bare(given))) throw fail;
            if (ADDRESS.match(given) is not null) throw fail;
            if (GIVENS.match(given) is null) return false;
            return kills(R) ? true : throw fail;
        }
        /// <summary>RC_REASON=0: without this check, as before 2026-12-24</summary>
        static readonly bool REASON = env("RC_REASON") != "0";
        Set<string> hkills = [];
        /// <summary>texts of the ?: that `diamond` made; an expression without the casts and parentheses around it</summary>
        readonly Set<string> forks = [];
        static string bare(string x) {
            while (true) {
                x = x.Trim();
                if (re.match(@"\((?:\w+|const \w+&|\w+\*)\)(?=\()", x) is { } c) { x = x[c.g(0).Length..]; continue; }
                if (x.Length < 2 || x[0] != '(' || x[^1] != ')') return x;
                long d = 0; int i = 0;
                for (; i < x.Length; i++) { if (x[i] == '(') d++; else if (x[i] == ')' && --d == 0) break; }
                if (i != x.Length - 1) return x;
                x = x[1..^1];
            }
        }

        static readonly Rx GIVENS = re.compile(@"(?:\(\w+\))*([avt]\d+)(?:\.\w+)*$"), ADDRESS = re.compile(@"(?:\(\w+\))*&\w+(?:\.\w+)*$"),
            KILLS = re.compile(@"^\*?\(.*\) = |^\*\(.*\)\S* = |\b(?:FUN_|x\d+_)|\(\*\)\(|->v\(|_Interlocked"), LOADS = re.compile(@"\*\(|\bDAT_|\bg\d+_|\b(?:FUN_|x\d+_)\w*\(|->v\(|\bh\d+\(");

        /// <summary>all copies of one expansion as one helper with that many parameters: `v1 = e1; .. vk = ek;` -> `h(ek, .., e1)`. A parameter stays a variable for one of the reasons
        /// of ExamineInlinee 100bb180: read more than once or written, or its value holds a load or a call and the body stores or calls (L115-172). A parameter without a reason was
        /// returned as well (`return this;`); there can be only one of these</summary>
        Lst<string> together(Lst<string> L, Lst<long> G, Dict<string, long> name, Dict<long, long> of, Set<long> done, Func<Lst<long>> levels, Func<Dict<long, long>> where, Func<string, Set<string>> words, Func<string, string, bool> writes) {
            var fail = new Again(bind: 0L) { group = G[0] };
            var V = new Lst<string>(G.Select(b => nm[b])); int k = V.Count;
            var lev = levels();
            long lo = -1;
            foreach (var (i, x) in enumerate(L)) if (x.StartsWith(V[0] + " = ")) { lo = i; break; }
            if (lo < 0) throw fail;
            for (int j = 0; j < k; j++) if (lo + j >= L.Count || !L[lo + j].StartsWith(V[j] + " = ")) throw fail;
            var use = enumerate(L).Where(t => V.Any(v => words(t.x).Has(v)) && !t.x.StartsWith("{ ")).Select(t => t.i).ToLst();
            if (use[0] != lo || use[-1] < lo + k) throw fail;
            long hi = use[-1];
            if (min(lev.Cut(lo, hi + 1)) < lev[lo]) throw fail;
            long close(long hi) {
                while (hi < L.Count && (lev[hi] > lev[lo] || L[hi].Strip().EndsWith("{") || L[hi].StartsWith("{ "))) hi += 1;
                if (hi >= L.Count) throw fail;
                return hi;
            }
            hi = close(hi);
            Dict<long, long> at; Set<long> @out;
            while (true) {                                                            // jumps out of the region: to the label behind it only
                var got = new Set<long>(L.Cut(lo, hi + 1).SelectMany(x => GOTO.findall(x)).Select(m => int64(m)));
                at = where();
                @out = new(got.Where(g => !(at.Get(g, -1) is long p && lo <= p && p <= hi)));
                long nxt = hi + 1; var behind = new Set<long>();
                while (nxt < L.Count && (LABEL.match(L[nxt]) is not null || L[nxt] == "}")) { if (L[nxt] != "}") behind.Add(labelof(L[nxt])); nxt += 1; }
                if (@out <= behind) break;
                long far = max(@out.Select(g => at.Get(g, -1)));
                if (far <= hi || lev[far] != lev[lo] || min(lev.Cut(lo, far)) < lev[lo] || @out.Any(g => !at.Has(g))) throw fail;
                long was = hi;
                hi = close(far - 1);
                if (hi <= was) throw fail;
            }
            foreach (var (g, i) in at.Items) if (lo <= i && i <= hi && enumerate(L).Any(t => !(lo <= t.i && t.i <= hi) && t.x.Contains($"goto L{g};"))) throw fail;
            var R = L.Cut(lo + k, hi + 1);
            if (leaves(R) || R.Any(x => RETURN.search(x) is not null)) throw fail;
            var E = new Lst<string>(V.Select((v, j) => L[lo + j].Cut(v.Length + 3, -1)));
            foreach (string e in E) if (V.Any(v => words(e).Has(v))) throw fail;      // the value of one is made of another: no list of arguments
            bool kill = kills(R);
            string? once = null; var ats = new Lst<string>();
            foreach (var (j, v) in enumerate(V)) {
                if (R.Any(x => writes(v, x))) continue;
                if (stands(E[j], R, fail) && GIVENS.match(E[j]) is { } m) {                                     // a variable stays put in however often it is read: only a kill makes the copy
                    if (!taken.Has(name[m.g(1)])) throw new Again(taken: name[m.g(1)]);
                    ats.Add(m.g(1));
                    continue;
                }
                if (reads(v, R) > 1 || kill && LOADS.search(E[j]) is not null) continue;
                if (once is not null) throw fail;
                once = v;
            }
            foreach (long g in @out) R = new(R.Select(x => x.Replace($"goto L{g};", once is not null ? $"return {once};" : "return;")));
            if (once is not null) R.Add($"return {once};");
            var rest = L.Cut(0, lo) + L.Cut(hi + 1);
            Set<string> vars() { var s = new Set<string>(R.SelectMany(words)); foreach (string v in V) s.Discard(v); return s; }
            string? res = null;
            if (once is null) {
                var w = new Lst<string>(vars().Where(n => name.Get(n, 0) != 0 && R.Any(x => writes(n, x)) && !R.Any(x => x.Contains(decls[name[n]] + ";")) && rest.Any(x => words(x).Has(n))));
                if (w.Count == 1 && syms[name[w[0]]].cls <= 5 && decls[name[w[0]]].EndsWith(" " + w[0]) && result(R, w[0]) is { Count: > 0 } q) (R, res) = (q, w[0]);
            }
            foreach (string n in ats) at_.Add(n);
            var pr = new Lst<string>(G.Select(b => decls[b]).Reverse()); var own = new Lst<string>(); var arg = new Lst<string>(E.AsEnumerable().Reverse()); var wr = new Set<string>();
            var given = new Set<string>(E.SelectMany(words));
            foreach (string n in sorted(vars(), n => (n[0], int64(n.Cut(1))))) {
                if (!name.TryGet(n, out long c)) throw fail;
                if (R.Any(x => x.Contains(decls[c] + ";"))) continue;
                if (!rest.Any(x => words(x).Has(n)) && !given.Has(n) && n[0] != 'a' && (of.Has(c) || !on(F.scopes) || syms[c].cls <= 5)) { own.Add(decls[c] + ";"); done.Add(c); continue; }
                bool w = R.Any(x => writes(n, x)); string t = unaligned(decls[c]);
                if (w || syms[c].cls > 5 || arr.Get(c, false) || taken.Has(c)) {
                    bool okStruct = G.Any(g => ptype(g) is not null) && syms[c].cls == 6 && !arr.Get(c, false) && !unions.Has(c)
                        && !R.Any(x => re.search($@"^\*\([^)]*\)\s*&{n}\b|&{n}\.", x) is not null)
                        && (taken.Has(c) || (!R.Any(x => re.search($@"&{n}\b", x) is not null) && !rest.Any(x => x.Contains("mv<") && words(x).Has(n))));
                    if (arr.Get(c, false) || flagbase.Has(c) || (syms[c].cls > 5 && !okStruct) || !t.EndsWith(" " + n)) throw fail;
                    if (!taken.Has(c) && !okStruct) throw new Again(taken: c);
                    pr.Add(t.Cut(0, -n.Length) + "&" + n);
                    wr.Add(n);
                } else pr.Add(t);
                arg.Add(n);
            }
            string h = "h" + (helpers.Count + 1);
            hout[h] = wr;
            hreads[h] = new(pr.Select(x => reads(AVT.findall(x).Last(), R)));
            var gids = G.Select(b => syms[b].id ?? 0).Where(id => id > 0).ToList();
            if (gids.Count > 0) hmin[h] = gids.Min();
            if (kill) hkills.Add(h);
            string type = once is not null ? decls[name[once]].Cut(0, -once.Length - 1) : on(res) ? decls[name[res]].Cut(0, -res.Length - 1) : "void";
            helpers.Add($"static __forceinline {type} {h}({", ".Join(pr)})\n{{\n{string.Concat((own + R).Select(x => (LABEL.match(x) is not null ? "" : "    ") + x + "\n"))}}}");
            L = L.Cut(0, lo) + [$"{(on(res) ? res + " = " : "")}{h}({", ".Join(arg)});"] + L.Cut(hi + 1);
            foreach (long b in G) {
                for (int i = 0; i < L.Count; i++)
                    if (L[i].StartsWith("{ ") && L[i].Contains(decls[b] + ";")) {
                        L[i] = L[i].ReplaceN(" " + decls[b] + ";", "", 1);
                        if (L[i] == "{") L[i] = "{ ;";
                    }
                done.Add(b);
            }
            return L;
        }

        /// <summary>the lines with every `n = e;` as `return e;`, when these stand at the ends of the region and at all of them;
        /// else None. (By reference the variable would count as address-taken: BuildArgMap then copies it for the next
        /// helper that gets it by value.)</summary>
        // rcil2c.py:1476
        public static Lst<string>? result(Lst<string> R, string n) {
            var st = new Lst<long>(); var close = new Dict<long, long>();
            foreach (var (i, x) in enumerate(R)) {
                string y = x.Strip();
                if (y.StartsWith("}") && st.Count > 0) close[i] = st.Pop();
                if (y.EndsWith("{") || y.StartsWith("{ ")) st.Add(i);
            }
            var end = new Dict<long, long>();
            foreach (var (i, o) in close.Items) end[o] = i;

            long after(long i) {
                long j = i + 1;
                while (j < R.Count) {
                    string y = R[j].Strip();
                    if (close.TryGet(j, out long o)) {
                        if (LOOPS.match(R[o].Strip()) is not null) return -1;
                        while (y.EndsWith("{")) {                                     // } else {: that branch is not for this path
                            j = end.Get(j, R.Count);
                            y = j < R.Count ? R[j].Strip() : "";
                        }
                        j += 1;
                        continue;
                    }
                    return j;
                }
                return j;
            }
            var @out = R.Copy(); var drop = new Set<long>();
            var gets = re.compile(n + " = (.*);$"); var names = re.compile($@"(?<![\w.]){n}\b");
            foreach (var (i, x) in enumerate(R)) {
                string y = x.Strip();
                var m = gets.match(y);
                long a = after(i);
                if (m is not null) {
                    if (a < 0 || a < R.Count && R[a].Strip() != "return;") return null;
                    if (a < R.Count && a == i + 1) drop.Add(a);
                    @out[i] = $"return {m.g(1)};";
                } else if (names.search(y) is not null) return null;
                else if (a == R.Count && !y.EndsWith("{") && !close.Has(i) && !y.StartsWith("{ ", "return", "goto ")) return null;   // the end is reached without a value
                else if (close.Has(i) && !y.EndsWith("{") && a == R.Count) {
                    string o = R[close[i]].Strip();
                    if (o.StartsWith("if ") || LOOPS.match(o) is not null) return null;
                }
            }
            @out = new(enumerate(@out).Where(t => !drop.Has(t.i)).Select(t => t.x));
            return @out.Any(x => x.Strip() == "return;" || x.Contains(" return;")) ? null : @out;
        }

        /// <summary>a break or continue that belongs to a loop or switch around these lines</summary>
        // rcil2c.py:1528
        public static bool leaves(Lst<string> R) {
            var st = new Lst<string>();
            foreach (string x in R) {
                string y = x.Strip();
                if (y.StartsWith("}") && st.Count > 0) st.Pop();
                if (y.StartsWith("case ", "default:") && !st.Contains("switch")) return true;
                bool loop = LOOP.match(y) is not null;
                foreach (string m in LEAVE.findall(y)) if (!st.Any(z => z == "loop" || m == "break" && z == "switch") && !y.Contains("switch (")) return true;
                if (y.EndsWith("{") || y.StartsWith("{ ")) st.Add(loop ? "loop" : y.StartsWith("switch") ? "switch" : "");
            }
            return false;
        }

        // rcil2c.py:1543
        public string text() {
            (nobind, noearly, taken, nogroup) = ([], [], [], []);
            while (true)
                try {
                    string t = text1(); return rcname.ON && !on(F.low) ? rcname.marked(t, [.. locals.Where(nameless).Select(b => nm[b])]) : t;
                } catch (Again e) {
                    if (e.rows is not null) noearly.Update(e.rows);                   // tests that are no early exits after all
                    else if (e.group is long g) nogroup.Add(g);                       // the copies are written one by one
                    else if (e.taken is long c) taken.Add(c);                         // a variable whose address the text takes
                    else {
                        nobind.Add(e.bind!.Value);
                        if (env("RC_BINDSAY") == "1") Console.Error.WriteLine($"{nm[e.bind!.Value]} stays a named variable: {string.Join(" < ", (e.StackTrace ?? "").Split('\n').Take(3).Select(x => x.Trim()))}");
                    }
                    init(F, name, form_);                                             // (the form of the flow was lost here before 2026-12-24)
                }
        }

        // rcil2c.py:1557
        public string text1() {
            (paths, arr, unions, subst, moving, quests, made, sels) = (new(), new(), [], new(), false, 0, 0, 0);
            strlits = new();
            (helpers, hout, hmin, plainrows, at_) = ([], new(), new(), [], []); needs.Clear();
            collectFlagBase();
            bind = bindings();
            // the value a parameter is given is moved by the expansion itself (ActualsToFormals 10060930 -> MoveExpr 100b8d10); the statements of the body are not
            foreach (var (i, _) in bind.Values) plainrows.Update(tree(rowat(i)));
            (decls, inloop, noret, quiet, emptyfn) = (new(), [], [], [], []); marks = new();
            foreach (long b in formals + locals) {
                string n = nm[b];
                var (ty, suf, path) = layout(b, n);
                (paths[b], arr[b]) = (path, suf != "");
                if (syms[b].kind == 4 && !(bind.Has(b) && syms[b].cls == 6)) ty = aligned(b, ty);
                if (ty.Contains('{')) {
                    // GSMarkParamCands 100511e0 (last part): plain data passed by value gets a protected copy as soon as a part of it is used as an address; a class with a
                    // constructor never does.  Without a copy in the list it is written as one (probe gs/p.cpp fa, fb against fc, fe); without a local buffer it changes nothing
                    if (syms[b].kind == 5 && !guarded.Has(b)) ty = ty.Cut(0, -1).TrimEnd() + $" U_{n}(); }}";
                    tdecl["U_" + n] = ty + ";";
                    ty = "U_" + n;
                }
                if (vol.Get(b, 0) != 0 && !plain.Has(b)) ty = "volatile " + ty;
                if (syms.Get(b)?.vow is 1 && on_("restrict")) ty = ty == "P" ? "PR" : ty == "PC" ? "PCR" : ty;    // the mark WpaBottomUpLocalProcessFunc 1010daf0 reads
                decls[b] = $"{ty} {n}{suf}";
            }
            origin = new(); var L = body();
            var at = L.Select(x => origin.Get(x.Strip()) is { Count: > 0 } q ? q.Pop(0) : 0).ToLst();
            foreach (long b in F.byref ?? [])                                    // a variable whose address was taken: `u1 v[1]`, read and written as v[0]; where a loop tests it
                if (nm.TryGet(b, out var nb) && locals.Contains(b) && !arr[b] && decls[b].EndsWith(" " + nb)) {      // or a condition sets it a reference to a variable (an object of
                    bool loop = L.Any(x => (x.Contains("while (") || x.Contains("if (") && x.Contains(nb + " = ")) &&      // the whole function would keep its cell in a loop)
                        re.search($@"\b{nb}\b", x) is not null);
                    string t = decls[b].Cut(0, -nb.Length - 1);
                    decls[b] += loop ? $"; {t}& r{nb} = {nb}" : "[1]";
                    L = [.. L.Select(x => re.sub($@"\b{nb}\b", loop ? "r" + nb : nb + "[0]", x))];
                }
            (L, var inner) = scoped(L, at);
            (L, inner) = outlined(L, inner);
            foreach (string n in quiet) fdecl[n] = fdecl[n].Replace("extern \"C\" ", "extern \"C\" __declspec(noalias) ");
            foreach (string n in emptyfn) if (fdecl[n].StartsWith("extern \"C\" void ") && fdecl[n].EndsWith(");")) fdecl[n] = "static __declspec(noinline) " + fdecl[n].Cut("extern \"C\" ".Length, -1) + " {}";
            foreach (var (n, k) in marks.Items) if (k != 3 && !quiet.Has(n) && !emptyfn.Has(n) && BODILESS.match(fdecl[n]) is { } q && !fdecl[n].Contains("...") && n != F.name) {
                    string t = q.g(1); if (k == 1 && t == "void") continue; if (k > 0) need.Add("rg_");
                    fdecl[n] = $"static __declspec(noinline) {t} {q.g(2)} {{ {(k == 2 ? "rg_ = 0; " : "")}{(t == "void" ? "" : k == 1 ? $"return *({t}*)&rg_;" : "return 0;")} }}";
                }
            foreach (string n in noret) if (!fdecl[n].Contains("noreturn")) fdecl[n] = fdecl[n].Replace("extern \"C\" ", "extern \"C\" __declspec(noreturn) ");
            var @out = new Lst<string>();
            if (vec || intr) @out.Add("#include <intrin.h>");
            if (sjmp) @out.Add("#include <setjmp.h>");
            @out.Add(TYPES);
            foreach (var (k, h) in HELP.Items) if (need.Has(k)) @out.Add(h);
            foreach (string k in sorted(tdecl.Keys, k => (k[0] != 'B', k))) @out.Add(tdecl[k]);
            foreach (var (k, v) in vc.Items) @out.Add($"struct {v} : VB<{k.Item1}> {{ virtual {k.Item2} v({k.Item3}); }};");
            @out.Extend(fdecl.Values);
            @out.Extend(gdecl.Values);
            var fr = new Lst<(long, string, long)>();
            foreach (var (b, o) in F.frame?.Items ?? []) if (nm.TryGet(b, out var n)) fr.Add((o, n, syms[b].size!.Value));
            if (fr.Count > 0) @out.Add("// frame " + " ".Join(sorted(fr).Select(t => $"{t.Item2}:{t.Item1}:{t.Item3}")));
            if (on(F.result)) @out.Add("// result");                             // an object returned by value (rcobj)
            if (helpers.Count > 0) @out.Add("#pragma inline_depth(255)");
            string sig = $"extern \"C\" {ret ?? "void"} {name}({", ".Join(formals.Select(b => decls[b]))})";
            if (helpers.Any(h => h.Contains(name + "("))) @out.Add(sig + ";");                 // the function calls itself from a part that is written as a helper
            @out.Extend(helpers);
            @out.Add(sig + "\n{");
            foreach (long b in locals) if (!inloop.Contains(b) && !subst.Has(b) && !inner.Has(b)) @out.Add($"    {decls[b]};");
            if (!on(F.low) && on_("numbers") || Environment.GetEnvironmentVariable("RCPR_numbers") == "1") { (L, var top) = numbered(L, locals.Where(b => !inloop.Contains(b) && !subst.Has(b) && !inner.Has(b))); foreach (string n in top) @out.Add($"    (void){n};"); }
            foreach (string x in L) if (!x.StartsWith("// ")) @out.Add(LABEL.match(x) is not null ? x : "    " + x);
            @out.Add("}");
            return "\n".Join(@out) + "\n";
        }
    }
}
