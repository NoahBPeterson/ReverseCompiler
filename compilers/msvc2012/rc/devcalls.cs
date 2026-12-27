/// <summary>devcalls: the callees' real signatures, from the 2019 dev build (local/game/pc_dev_2019/Fallout4.exe + Fallout4.pdb,
/// private, never packaged). Offline and deterministic: no model.
/// 
/// A tier-high open function has the same instructions in the dev build as in 1.10.163 (up to relocations). So its k-th
/// call / tail jmp in the dev copy goes to the same callee as its k-th call in ours, and the dev PDB names that callee
/// with its full type: return type, class, parameters. The lifter (c2scope lift2il64) only sees registers; this gives it
/// the callee's arity, float/integer positions and hidden return pointers.
/// 
///   rc devcalls build        index every PDB proc: local/pdbfull/_procs.json {dev rva: signature}
///   rc devcalls show ADDR    one function's calls: our callee -> dev name and signature</summary>
public static partial class devcalls {
    public static readonly string DEV_EXE = rcpath.in_project("local/game/pc_dev_2019/Fallout4.exe"), OUR_EXE = rcpath.in_project("local/game/Fallout4_1_10_163.exe");
    public static string PROCS = pdbfull.OUT + "/_procs.json";
    /// <summary>{dev rva: "rrx"}: the lifter's part, small</summary>
    public static string KINDS = pdbfull.OUT + "/_callkinds.json";
    /// <summary>{dev rva: 0|1} for class functions: a `this` or a static member</summary>
    public static string THIS = pdbfull.OUT + "/_hasthis.json";
    /// <summary>{dev rva: "pp-"}: which argument registers hold addresses</summary>
    public static string PTRS = pdbfull.OUT + "/_callptrs.json";
    /// <summary>{type name: bytes} of every class, struct, union and enum</summary>
    public static string SIZES = pdbfull.OUT + "/_typesizes.json";
    public const long BASE = 0x140000000;

    /// <summary>tables read so far: p procs, q argument pointers, t this, k kinds, z sizes of types (rcext.use puts those of a project there)</summary>
    public static readonly Dict<string, Obj> _P = new();
    static readonly Dict<string, rcpe.Image> _IMG = new();
    static readonly Dict<string, long> BASIC = new() {
        ["bool"] = 1, ["char"] = 1, ["signed char"] = 1, ["unsigned char"] = 1, ["short"] = 2, ["unsigned short"] = 2, ["wchar_t"] = 2, ["int"] = 4,
        ["long"] = 4, ["unsigned int"] = 4, ["unsigned long"] = 4, ["unsigned"] = 4, ["float"] = 4, ["double"] = 8, ["__int64"] = 8,
        ["unsigned __int64"] = 8, ["long long"] = 8, ["unsigned long long"] = 8, ["HRESULT"] = 4 };

    /// <summary>A proc's function type -> {"ret", "cls", "params", "retsize", "retudt", "cc"} (type texts as the PDB spells
    /// them; retudt: the return is a class/struct, retsize its size).</summary>
    // devcalls.py:34
    public static Obj? _sig(pdbfull.Types T, long typ) {
        var (kind, b, o) = typ >= 0x1000 ? T.rec(typ) : (null, Bytes.Empty, 0);
        long rv, cls, this_t, fa, al;
        if (kind == 0x1009) (rv, cls, this_t, fa, al) = (b.U32(o), b.U32(o + 4), b.U32(o + 8), b.U8(o + 13), b.U32(o + 16));
        else if (kind == 0x1008) (rv, cls, this_t, fa, al) = (b.U32(o), 0, 0, b.U8(o + 5), b.U32(o + 8));
        else return null;
        long? rk = rv >= 0x1000 ? T.rec(rv).Item1 : null;
        bool udt = rk is 0x1504 or 0x1505 or 0x1506;                 // class, struct, union (an enum returns in eax)
        long full = udt ? T.full(rv) : rv;
        long size = udt ? T.size(full) : rv != 0 ? T.size(rv) : 0;
        bool vec = udt && T.decl(rv).Replace("const ", "").Strip() is "__m128" or "__m128d" or "__m128i";
        var @params = T.args(al);
        if (@params.Count == 1 && @params[0] == 0x0003) @params = [];    // (void)
        return new([("ret", rv != 0 ? T.decl(rv) : "void"), ("cls", cls != 0 ? T.decl(cls) : null),
            ("static", this_t == 0), ("params", Val.Of(new Lst<Val>(@params.Select(q => (Val)T.decl(q))))),
            ("pkinds", Val.Of(new Lst<Val>(@params.Select(q => (Val)_kind(T, q))))),
            // MSVC x64: a class comes back through a hidden pointer when the type record says so (bit 0 of the function
            // attributes, "C++ style returned UDT": a member function, or a class with a constructor, destructor, base
            // ..) or when its size is not 1, 2, 4 or 8; a vector register type comes back in xmm0
            ("hidden", udt && !vec && ((fa & 1) != 0 || this_t != 0 || !(size is 1 or 2 or 4 or 8))),
            ("retx", rv != 0 && (vec || _kind(T, rv) == "x")), ("retsize", size)]);
    }
    /// <summary>'x' for float / double (an xmm register), 'r' for anything else; None for a by-value class over 8 bytes
    /// (passed by address: still 'r').</summary>
    // devcalls.py:63
    public static string _kind(pdbfull.Types T, long ti) {
        long t = ti;
        while (t >= 0x1000) {
            var (k, b, o) = T.rec(t);
            if (k == 0x1001) {                                       // modifier
                t = b.U32(o);
                continue;
            }
            break;
        }
        if (t < 0x1000 && (t & 0xff) is 0x40 or 0x41 && (t & 0xf00) == 0) return "x";   // T_REAL32, T_REAL64
        return "r";
    }
    // devcalls.py:78
    public static void build() {
        var msf = new pdbfull.MSF(pdbfull.PDB);
        var T = new pdbfull.Types(msf);
        var procs = pdbfull.scan(msf, null);
        var r = new Dict<string, Obj>();
        foreach (var (rva, p) in procs.Items) {
            Obj s;
            try { s = _sig(T, p.type) ?? new(); }
            catch (Exception) { s = new(); }
            s["name"] = p.name;
            s["len"] = p.len;
            r[rva.ToString("x")] = s;
        }
        table(PROCS, r.Items.Select(q => (q.k, Val.Of(q.v))));
        table(KINDS, r.Items.Where(q => q.v.Has("pkinds")).Select(q => (q.k, (Val)_regs(q.v))));
        table(THIS, r.Items.Where(q => on(q.v.Get("cls"))).Select(q => (q.k, (Val)(on(q.v.Get("static")) ? 0 : 1))));
        table(PTRS, r.Items.Where(q => q.v.Has("params") && _ptrs(q.v).Contains('p')).Select(q => (q.k, (Val)_ptrs(q.v))));
        table(SIZES, sizes(T).Items.Select(q => (q.k, (Val)q.v)));
        print("procs", r.Count);
    }
    /// <summary>json.dumps of a large table into a file, one entry at a time</summary>
    static void table(string path, IEnumerable<(string, Val)> s) {
        using var f = writer(path, crlf: false);
        string sep = "{";
        foreach (var (k, v) in s) {
            f.Write($"{sep}{Json.dumps(k)}: {Json.dumps(v)}");
            sep = ", ";
        }
        f.Write(sep == "{" ? "{}" : "}");
    }
    // devcalls.py:101
    public static Dict<string, long> sizes(pdbfull.Types T) {
        var r = new Dict<string, long>();
        foreach (long i in range(T.tb, T.te))
            if (pdbfull.UDT(T.rec(i).Item1)) {
                var u = T.udt(i);
                if (u is not null && (u.prop & 0x80) == 0 && u.name != "" && !u.name.StartsWith('<')) r.SetDefault(u.name, u.size);
            }
        return r;
    }
    // devcalls.py:116
    public static string bare(string? t) {
        t = (t ?? "").Strip();
        while (true) {
            string q = t;
            foreach (var x in (string[])["const ", "volatile "]) q = q.StartsWith(x, StringComparison.Ordinal) ? q.Cut(x.Length) : q;
            foreach (var x in (string[])[" const", " volatile", " __restrict", "const"])
                q = q.EndsWith(x, StringComparison.Ordinal) && (x[0] == ' ' || "*&".Contains(q.Cut(-6, -5))) ? q.Cut(0, -x.Length).RStrip() : q;
            if (q == t) return t;
            t = q;
        }
    }
    /// <summary>bytes behind a pointer or reference of this type text: (size, is a class), or None when open (void, characters)</summary>
    // devcalls.py:129
    public static (long, bool)? pointee(string? t) {
        t = bare(t);
        if (t == "" || t[^1] is not ('*' or '&')) return null;
        t = bare(t.Cut(0, -1));
        if (t == "" || t == "void" || t.EndsWith(')')) return null;
        if (t[^1] is '*' or '&') return (8, false);
        if (BASIC.Has(t)) return t is "char" or "signed char" or "unsigned char" or "wchar_t" ? null : (BASIC[t], false);
        if (!_P.Has("z")) _P["z"] = File.Exists(SIZES) ? Json.load(SIZES).As<Obj>()! : new();
        var n = _P["z"].Get(t);
        return on(n) ? ((long)n, true) : null;
    }
    /// <summary>pointee of every argument register / slot in order: this, the hidden return pointer, the parameters</summary>
    // devcalls.py:147
    public static Lst<(long, bool)?> pointees(Obj s, bool @this) {
        var r = new Lst<(long, bool)?>();
        if (@this) r.Add(pointee((on(s.Get("cls")) ? (string)s["cls"] : on(s.Get("class")) ? (string)s["class"] : "void") + " *"));
        if (on(s.Get("hidden"))) r.Add(on(s.Get("retsize")) ? ((long)s["retsize"], true) : pointee((on(s.Get("ret")) ? (string)s["ret"] : "void") + " *"));
        foreach (var t in s.Get("params").As<Lst<Val>>() ?? []) r.Add(pointee((string)t));
        return r;
    }
    // devcalls.py:157
    public static string _regs(Obj s) => (on(s.Get("static")) ? "" : "r") + (on(s.Get("hidden")) ? "r" : "") +
        (s["pkinds"].IsStr ? (string)s["pkinds"] : string.Concat(s["pkinds"].As<Lst<Val>>()!.Select(k => (string)k)));
    /// <summary>Per argument register: 'p' when it holds an address (this, the hidden return pointer, a pointer or reference
    /// parameter), '-' otherwise.</summary>
    // devcalls.py:161
    public static string _ptrs(Obj s) {
        var ps = string.Concat(s["params"].As<Lst<Val>>()!.Select(t => ((string)t).Contains('*') || ((string)t).Contains('&') ? "p" : "-"));
        return (on(s.Get("static")) ? "" : "p") + (on(s.Get("hidden")) ? "p" : "") + ps;
    }
    /// <summary>{our callee address: 'p-p...'} for the calls of `addr` (stepper.pointerish: an argument the callee takes as a
    /// pointer holds an address).</summary>
    // devcalls.py:168
    public static Dict<long, string> ptrargs(string addr) {
        if (!_P.Has("q")) _P["q"] = File.Exists(PTRS) ? Json.load(PTRS).As<Obj>()! : new();
        var Q = _P["q"]; var r = new Dict<long, string>();
        foreach (var (t, d) in _pairs(addr)) if (Q.TryGet(d.ToString("x"), out var v)) r[t] = (string)v;
        return r;
    }
    /// <summary>True / False for a class function of the dev PDB (from its member-function type: a static member has no
    /// `this`; pdbfull's "static" means file-local, S_LPROC32), None when unknown.</summary>
    // devcalls.py:177
    public static bool? has_this(Val dev_rva) {
        if (!_P.Has("t")) _P["t"] = File.Exists(THIS) ? Json.load(THIS).As<Obj>()! : new();
        var v = _P["t"].Get((dev_rva.IsStr ? int64((string)dev_rva, 16) : (long)dev_rva).ToString("x"));
        return v.IsNone ? null : on(v);
    }
    // devcalls.py:186
    public static Procs procs() => _PROCS;
    static readonly Procs _PROCS = new();
    /// <summary>procs().Get("%x" % rva): the record of a function of the developer build, or of the function at this address in another project (rcext._Procs)</summary>
    public sealed class Procs {
        public Obj? Get(string rva) {
            if (rcpe.EXT is rcext.Project P) return P.rec ? P.sig(BASE + int64(rva, 16)) : null;
            return all().Get(rva).As<Obj>();
        }
        static Big? _all;
        /// <summary>the whole table of the developer build; again: the file has been written anew</summary>
        public static Big all(bool again = false) => _all = _all is null || again ? new Big(PROCS) : _all;
    }
    // devcalls.py:192
    static rcpe.Image _image(string path) { if (!_IMG.Has(path)) _IMG[path] = new rcpe.Image(path); return _IMG[path]; }
    // devcalls.py:199
    static Bytes _bytes(string path, long rva, long n) => _image(path).read(BASE + rva, n);
    /// <summary>[(offset, kind, target rva)] of the direct calls and tail jmps (a jmp out of [rva, rva+n)) in code order.</summary>
    // devcalls.py:204
    public static Lst<(long, string, long)> _calls(string path, long rva, long n) {
        var r = new Lst<(long, string, long)>();
        foreach (var i in _md.disasm(_bytes(path, rva, n), BASE + rva))
            if (i.mnemonic is "call" or "jmp" && i.op_str.StartsWith("0x", StringComparison.Ordinal)) {
                long t = (long)(int128(i.op_str, 16) - BASE);
                if (i.mnemonic == "jmp" && rva <= t && t < rva + n) continue;
                r.Add((i.address - BASE - rva, i.mnemonic, t));
            }
        return r;
    }
    static readonly Cs _md = new();
    /// <summary>[(our callee address, dev callee rva)] in code order, or [] (no dev twin, or the copies differ).</summary>
    // devcalls.py:218
    public static Lst<(long, long)> _pairs(Val addr) {
        var sk = pdbfull.get(addr) ?? new();
        var dev = sk.Get("dev_rva");
        if (!on(dev) || sk.Get("tier") != "high") return [];
        long a = addr.IsStr ? int64((string)addr, 16) : (long)addr;
        long n = on(sk.Get("size")) ? (long)sk["size"] : 0;
        if (n == 0) return [];
        var ours = _calls(OUR_EXE, a - BASE, n);
        var theirs = _calls(DEV_EXE, int64((string)dev, 16), n);
        if (ours.Count != theirs.Count || ours.Zip(theirs).Any(q => q.First.Item2 != q.Second.Item2)) return [];
        return new(ours.Zip(theirs).Select(q => (BASE + q.First.Item3, q.Second.Item3)));
    }
    /// <summary>{our callee address (int): dev signature dict} for one function with a dev twin (tier high); {} otherwise.
    /// Pairs the k-th direct call / tail jmp of both copies; gives up when they differ.</summary>
    // devcalls.py:235
    public static Dict<long, Obj> callees(Val addr) {
        if (rcpe.EXT is rcext.Project E) return E.callees(addr);
        var P = procs();
        var r = new Dict<long, Obj>();
        foreach (var (t, d) in _pairs(addr)) {
            var s = P.Get(d.ToString("x"));
            if (on(s) && on(s!.Get("name"))) r[t] = s;
        }
        return r;
    }
    /// <summary>{our callee address: ['r' | 'x', ...]}: each callee's argument registers in order (this, the hidden return
    /// pointer, then the parameters), for the lifter's opts["callsig"].</summary>
    // devcalls.py:247
    public static Dict<long, Lst<string>> kinds(string addr) {
        if (!_P.Has("k")) _P["k"] = Json.load(KINDS).As<Obj>()!;
        var K = _P["k"]; var r = new Dict<long, Lst<string>>();
        foreach (var (t, d) in _pairs(addr)) if (K.TryGet(d.ToString("x"), out var v)) r[t] = new(((string)v).Select(c => c.ToString()));
        return r;
    }
    // devcalls.py:256
    public static void main(Lst<string> a) {
        if (a.Count > 0 && a[0] == "build") build();
        else if (a.Count >= 2 && a[0] == "show")
            foreach (var (t, s) in sorted(callees(a[1]).Items, q => q.k)) print("0x" + x(t), Json.dumps(s).Cut(null, 300));
        else throw new SystemExit(1, DOC);
    }
    const string DOC = """
        devcalls: the callees' real signatures, from the 2019 dev build (local/game/pc_dev_2019/Fallout4.exe + Fallout4.pdb,
        private, never packaged). Offline and deterministic: no model.

        A tier-high open function has the same instructions in the dev build as in 1.10.163 (up to relocations). So its k-th
        call / tail jmp in the dev copy goes to the same callee as its k-th call in ours, and the dev PDB names that callee
        with its full type: return type, class, parameters. The lifter (c2scope lift2il64) only sees registers; this gives it
        the callee's arity, float/integer positions and hidden return pointers.

          rc devcalls build        index every PDB proc: local/pdbfull/_procs.json {dev rva: signature}
          rc devcalls show ADDR    one function's calls: our callee -> dev name and signature

        """;
}
