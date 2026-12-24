using static rcfn;
using static rcsem;
using static rcemit;
using V = rcsem.V;
using E = (string s, Tup ty, long pr);

/// <summary>C++ emission for rcdec: types, expression trees, statements, structured control flow.
///
/// The text is built so that the compiler's natural translation is the instruction the value came from: widths and
/// signedness are spelled with casts where an instruction depends on them (shr / sar, movzx / movsx / movsxd, signed
/// and unsigned conditions, float / double), everything else is left to the compiler.</summary>
public static partial class rcemit {
    public static readonly Lst<string> NOMINAL = ["phi", "init", "ret", "undef"];
    public static readonly Lst<string> LEAF = ["const", "fconst", "ga", "stk", "init", "phi", "undef"];
    public static readonly Dict<(long, bool), string> ITYPE = new([((8, true), "signed char"), ((8, false), "unsigned char"), ((16, true), "short"), ((16, false), "unsigned short"),
        ((32, true), "int"), ((32, false), "unsigned int"), ((64, true), "__int64"), ((64, false), "unsigned __int64")]);
    public static readonly Dict<string, (string, long)> BINOP = new([("add", ("+", 3)), ("sub", ("-", 3)), ("mul", ("*", 2)), ("and", ("&", 7)), ("or", ("|", 9)), ("xor", ("^", 8)),
        ("shl", ("<<", 4)), ("shr", (">>", 4)), ("sar", (">>", 4)), ("fadd", ("+", 3)), ("fsub", ("-", 3)), ("fmul", ("*", 2)),
        ("fdiv", ("/", 2)), ("div", ("/", 2)), ("udiv", ("/", 2)), ("mod", ("%", 2)), ("umod", ("%", 2))]);
    public static readonly Dict<string, string> CMP = new([("e", "=="), ("ne", "!="), ("l", "<"), ("ge", ">="), ("le", "<="), ("g", ">"), ("b", "<"), ("ae", ">="), ("be", "<="), ("a", ">")]);
    public static readonly Lst<string> SIGNED_CC = ["l", "ge", "le", "g", "s", "ns"];
    public static readonly Lst<string> UNSIGNED_CC = ["b", "ae", "be", "a"];

    /// <summary>the value under transfer-free wrappers (a narrower read, the implicit zero extension of a 32-bit write)</summary>
    // rcemit.py:29
    public static V core(V v) {
        while (v.op == "trunc" || v.op == "zext" && v.x == "imp" || v.op is "asf" or "vlow") v = v.a[0];
        return v;
    }

    /// <summary>parenthesise the expression (text, type, precedence) when it binds looser than lim</summary>
    // rcemit.py:36
    public static string P(E t, long lim) => t.pr > lim ? "(" + t.s + ")" : t.s;

    /// <summary>shortest C literal of a float / double given its bytes</summary>
    // rcemit.py:41
    public static string fnum(Bytes raw) {
        string s = "";
        if (raw.Count == 4) {
            double x = raw.F32(0);
            if (!double.IsFinite(x)) throw new Unsupported("float constant inf / nan");
            foreach (long p in range(1, 18)) {
                s = Fmt.G(x, (int)p);
                // the text must not exceed FLT_MAX even where it would round back to it (the compiler rejects
                // such a literal: C2177)
                float f = (float)float64(s);
                if (float.IsInfinity(f)) continue;               // the rounded text is past FLT_MAX: more digits
                if (BitConverter.SingleToUInt32Bits(f) == raw.U32(0) && abs(float64(s)) <= 3.4028234663852886e+38) break;
            }
            if (!s.Contains('e') && !s.Contains('.') && !s.Contains('n')) s += ".0";
            return s + "f";
        }
        if (raw.Count != 8) throw new StructError("unpack requires a buffer of 8 bytes");
        double d = raw.F64(0);
        if (!double.IsFinite(d)) throw new Unsupported("double constant inf / nan");
        s = repr(d);
        if (!s.Contains('e') && !s.Contains('.')) s += ".0";
        return s;
    }

    /// <summary>an integer type as a tuple: ("i", bits, signed)</summary>
    public static Tup ity(long w, Val signed) => new("i", w, signed);
    /// <summary>a float type as a tuple: ("f", bits)</summary>
    public static Tup fty(long w) => new("f", w);
    /// <summary>bits of the type of an expression</summary>
    public static long wid(E t) => (long)t.ty[1];
    /// <summary>is the integer type of an expression signed (IndexError for a type without a sign)</summary>
    public static bool sgn(E t) => on(t.ty[2]);
    /// <summary>the sign of an integer type as a wish for an expression, None for the other types</summary>
    public static bool? sign(Tup? ty) => ty is not null && ty[0] == "i" ? (ty[2].IsNone ? null : on(ty[2])) : null;
    static readonly Tup V128 = new("v", 128);
}
public static partial class rcdec {
    // rcemit.py:68
    public partial class Dec {
        /// <summary>a global the text declares; ty None: only its address is used</summary>
        public sealed class Glob { public string name = ""; public Tup? ty; public long va; }
        /// <summary>a called function the text declares; name None: called through a pointer; addr_only: only its address is used so far</summary>
        public sealed class Callee { public string? name; public Tup? ret; public Lst<Tup> @params = []; public bool noreturn, addr_only; }

        /// <summary>address -> global</summary>
        public Dict<long, Glob> globals = null!;                 // from _setup_names on
        /// <summary>address -> called function</summary>
        public Dict<long, Callee> callees = null!;
        /// <summary>locals to declare: (position, name, type, a one-member struct)</summary>
        public Lst<(long pos, string name, Tup ty, bool wrapped)> decl_order = null!;
        public bool need_intrin, need_math, need_xmm, need_xmm2, undef_used;
        public Set<long> labels = null!; public Set<string> boolvars = null!;
        /// <summary>number of variables named so far</summary>
        public long _nv;
        /// <summary>flipped sites parmweb: web root -> number of the parameter; join block -> [(web root, parameter)]</summary>
        public Dict<long, long> pweb_asg = null!; public Dict<long, Lst<(long, long)>> pweb_join = null!;
        /// <summary>value id -> [signed uses, unsigned uses]</summary>
        public Dict<long, Lst<long>> votes = null!;
        /// <summary>ids of values written as their own expression now, although they have a name</summary>
        public Set<long>? _nt_now;
        /// <summary>value id -> name and type of its variable</summary>
        public Dict<long, string> vname = null!; public Dict<long, Tup> vty = null!;
        /// <summary>number of a parameter -> name and type</summary>
        public Dict<long, string> pname = null!; public Dict<long, Tup> pty = null!;
        /// <summary>web root -> name and type of its variable</summary>
        public Dict<long, string> webname = null!; public Dict<long, Tup> webty = null!;

        static readonly Tup BT = ity(8, false), V128 = new("v", 128);

        // ================================================================== names and types
        // rcemit.py:70
        public void _setup_names() {
            (vname, vty) = (new(), new());
            globals = new();
            callees = new();
            decl_order = [];
            need_intrin = false;
            need_math = false;
            need_xmm = false;
            need_xmm2 = false;
            undef_used = false;
            labels = new();
            boolvars = new();
            (pweb_join, pweb_asg) = (new(), new());
            _votes();
            // parameters
            (pname, pty) = (new(), new());
            foreach (var (i, q) in enumerate(@params)) {
                var kind = q[0]; var pt = q[1].As<Tup>();
                string name = Fmt.F("a%d", i + 1);
                Val loc = i < 4 ? kind == "r" ? ARG_G[i] : ARG_X[i] : new Tup("s", 0x28 + 8 * (i - 4));
                var v = _inits.Get(loc);
                Tup ty;
                if (kind == "x") {
                    ty = fty(on(pt) && pt![0] == "f" ? (long)pt[1] : 32);
                    if (v is not null && v.t == "f") ty = fty(v.w);
                } else {
                    long? w = v is not null && live.Has(v.id) && v.t == "i" ? v.w : null;
                    if (on(pt) && pt![0] == "i") {
                        ty = ity(on(w) ? max((long)pt[1], w.Value) : (long)pt[1], pt[2]);
                        if (on(w) && w > (long)pt[1]) ty = ity(w.Value, pt[2]);
                    } else if (on(pt) && pt![0] == "p") ty = ity(64, true);
                    else ty = ity(on(w) ? w.Value : 64, v is not null ? sign_of(v) : true);
                    if (v is not null && live.Has(v.id) && v.t == "i" && (long)ty[1] != v.w) ty = ity(v.w, ty[2]);
                }
                pname[i] = name;
                pty[i] = ty;
                if (v is not null) {
                    vname[v.id] = name;
                    vty[v.id] = ty;
                }
            }
            // parameters the PDB does not list but the code reads
            foreach (var (loc, v) in list(_inits.Items)) {
                if (v.op != "init" || !live.Has(v.id) || vname.Has(v.id)) continue;
                long i;
                if (loc.IsTup) i = 4 + fdiv((long)loc[1] - 0x28, 8);
                else if (ARG_G.Contains((string)loc)) i = ARG_G.Index((string)loc);
                else if (ARG_X.Contains((string)loc)) i = ARG_X.Index((string)loc);
                else throw new Unsupported(Fmt.F("value of %s at entry is used", loc));
                notes.Add(Fmt.F("parameter %d is read but not in the PDB signature", i + 1));
                while (@params.Count <= i) {
                    long j = @params.Count;
                    @params.Add(["r", new Tup("?"), Val.None]);
                    pname[j] = Fmt.F("a%d", j + 1);
                    pty[j] = ity(64, true);
                }
                if (v.t == "f") {
                    @params[i][0] = "x";
                    pty[i] = fty(v.w);
                } else {
                    @params[i][0] = "r";
                    pty[i] = ity(v.w, sign_of(v));
                }
                vname[v.id] = pname[i];
                vty[v.id] = pty[i];
            }
            // webs
            long n = 0;
            (webname, webty) = (new(), new());
            _parm_webs();
            foreach (var (r, ps) in webs.Items) {
                n += 1;
                var p0 = ps[0];
                string name = Fmt.F("v%d", n);
                // site parmweb (_parm_webs): the edges assign the parameters, the variable copies them at the join
                var ty = p0.t == "f" ? fty(p0.w) : p0.t == "v" ? V128 : ity(p0.w, _web_sign(ps));
                long pos0 = min(ps.Select(_first_pos));
                bool wrapped = _wrap_site(ty, pos0, p0.x[1], new(ps.SelectMany(_positions)));
                decl_order.Add((pos0, name, ty, wrapped));
                if (wrapped) name += ".v";
                webname[r] = name;
                webty[r] = ty;
                foreach (var p in ps) {
                    vname[p.id] = name;
                    vty[p.id] = ty;
                }
            }
            _nv = n;
            foreach (var (vid, r) in bound.Items) {
                vname[vid] = webname[r];
                vty[vid] = webty[r];
            }
            foreach (long vid in sorted(named, i => (live[i].ins ?? 0, i))) {
                var v = live[vid];
                _nv += 1;
                string name = Fmt.F("v%d", _nv);
                vty[vid] = ty_of(v);
                var x = v.ins is not null ? fn.ins[v.ins.Value] : null;
                var reg = x is not null && on(x.ops) && x.ops[0].k == "r" ? x.ops[0].reg : null;
                bool wrapped = v.ins is not null && _wrap_site(vty[vid], v.ins.Value, reg, _positions(v));
                decl_order.Add((v.ins ?? 0, name, vty[vid], wrapped));
                vname[vid] = wrapped ? name + ".v" : name;
                if (v.op == "cond" && !wrapped) {
                    // site "boolvar" (agent 4, census 0x14000f080): a comparison result kept in a variable typed bool
                    // (a helper's bool return) against unsigned char
                    (string, Val) key = ("boolvar", v.ins);
                    sites[key] = Fmt.F("comparison result at ins %s in a bool variable", v.ins);
                    if (flip.Has(key)) boolvars.Add(name);
                }
            }
            _accum_chain();
        }

        public static readonly Lst<string> _ACC = ["add", "sub", "mul", "and", "or", "xor", "fadd", "fsub", "fmul"];

        /// <summary>site "accum" (agent 4, census 0x141fc1080): a named value whose first operand is another named value
        /// read nowhere else continues that variable (`sum = sum + x`, one accumulator) against a new local per
        /// partial result. Chains flip link by link, in instruction order.</summary>
        // rcemit.py:193
        public void _accum_chain() {
            foreach (long vid in sorted(named.Where(i => live.Has(i)), i => (live[i].ins ?? 0, i))) {
                var u = live[vid];
                if (!_ACC.Contains(u.op) || u.a.Count != 2 || u.ins is null || !vname.Has(vid)) continue;
                var v = core(u.a[0]);
                if (!named.Has(v.id) || !vname.Has(v.id) || vty.Get(v.id) != vty.Get(vid) || v.op == "ret") continue;     // (a call result is no accumulator)
                var us = uses.Get(v.id) ?? [];
                if (us.Count != 1 || !ReferenceEquals(us[0].Item1, u) || vname[v.id].EndsWith(".v") || vname[vid].EndsWith(".v")) continue;
                (string, Val) key = ("accum", u.ins);
                sites[key] = Fmt.F("value at ins %d continues the variable of its first operand", u.ins);
                site_pos[key] = [u.ins];
                if (flip.Has(key)) {
                    string old = vname[vid];
                    vname[vid] = vname[v.id];
                    decl_order = new(decl_order.Where(d => d.name != old));
                }
            }
        }

        /// <summary>site "parmweb" (agent 4, census 0x14228d860): a variable joined at block J that holds a register
        /// parameter's entry value on the edge from J's immediate dominator is that parameter, updated in place
        /// (`if (b &lt; a) { t = a; a = b; b = t; }`), against a new local per variable (`lo = a; hi = b; if (b &lt; a)
        /// { lo = b; hi = a; }`). Offered when the entry value is read nowhere after the join (only in blocks that
        /// dominate it, as a join operand there, or by the home store) and the parameter's home address does not
        /// escape. One site per join block (the variables of one join flip together).
        /// -> {web root: parameter index} of the flipped sites</summary>
        // rcemit.py:217
        public Dict<long, long> _parm_webs() {
            Dict<long, long> @out = new();
            if (!on(webs)) return @out;
            Dict<long, long> inits = new();
            foreach (long i in range(min(4, @params.Count))) {
                if (@params[i][0] != "r") continue;
                var v = _inits.Get(ARG_G[i]);
                if (v is not null && live.Has(v.id)) inits[v.id] = i;
            }
            if (!on(inits)) return @out;
            var idom = _idoms();
            var homes = set(sem.homes.Keys);
            Set<long> esc = [];
            foreach (var v in live.Values) {
                foreach (var (k, a) in enumerate(v.a)) {
                    var c = core(a);
                    if (c.op == "stk" && homes.Has((long)c.x) && !(v.op is "load" or "store" && k == 0)) esc.Add(sem.homes[(long)c.x]);
                }
                if (v.op == "call")
                    foreach (var q in v.call.args ?? []) {
                        var c = core(q[0].As<V>()!);
                        if (c.op == "stk" && homes.Has((long)c.x)) esc.Add(sem.homes[(long)c.x]);
                    }
            }

            bool used_after(long vid, long J, long depth = 0) {
                foreach (var u in _users.Get(vid) ?? []) {
                    if (!live.Has(u.id)) continue;
                    if (u.op == "phi") {
                        if (u.x[0] != J) return true;
                        continue;
                    }
                    if (u.op == "store" && core(u.a[0]).op == "stk" && homes.Has((long)core(u.a[0]).x)) continue;
                    if (u.ins is null || u.op is "trunc" or "zext" or "sext") {
                        if (depth > 4 || used_after(u.id, J, depth + 1)) return true;
                        continue;
                    }
                    var ub = bof(u.ins);
                    if (ub is null || ub == J || !_dominates(idom, ub.Value, J)) return true;
                }
                return false;
            }
            Dict<long, Lst<(long, long)>> byJ = new(() => []);
            foreach (var (r, ps) in webs.Items) {
                if (ps.Count != 1 || ps[0].t != "i") continue;
                var p = ps[0];
                long J = (long)p.x[0];
                if (!idom.TryGet(J, out long dJ) || dJ == J) continue;
                long? pick = null;
                foreach (var (j, o) in enumerate(p.a)) {
                    var c = core(o);
                    if (inits.Has(c.id) && j < B[J].pred.Count && B[J].pred[j] == dJ) pick = inits[c.id];
                }
                if (pick is not long at || esc.Has(at) || pty[at][0] != "i" || pty[at][1] != p.w) continue;
                byJ[J].Add((r, at));
            }
            foreach (var (J, lst) in byJ.Items) {
                Lst<long> ps_ = new(lst.Select(q => q.Item2));
                if (set(ps_).Count != ps_.Count) continue;
                var vids = set(inits.Items.Where(q => ps_.Contains(q.v)).Select(q => q.k));
                if (any(vids, vid => used_after(vid, J))) continue;
                (string, Val) key = ("parmweb", B[J].start);
                sites[key] = Fmt.F("variables joined at ins %d: the parameters themselves, or new locals", B[J].start);
                site_pos[key] = [B[J].start];
                if (flip.Has(key)) {
                    @out.Update(lst);
                    pweb_join[J] = list(lst);
                }
            }
            pweb_asg = @out;
            return @out;
        }

        public static readonly Lst<string> _CALLEE_SAVED = ["rbx", "rdi", "rsi", "rbp", "r12", "r13", "r14", "r15"];

        // rcemit.py:304
        public Lst<Val> _positions(V v) {
            Lst<Val> @out = v.ins is not null ? [v.ins] : [];
            if (v.op == "phi") @out.Add(_first_pos(v));
            return @out + new Lst<Val>((uses.Get(v.id) ?? []).Where(q => !q.Item3.IsNone).Select(q => q.Item3));
        }

        /// <summary>site dimension "wrap": the local is a class object with one member (a handle, a smart pointer, a scope
        /// guard) instead of a scalar. NColPrioritizeCandidates puts a lifetime whose type class is not one of the
        /// integer classes into the first two processing classes, so such a local takes its register before every
        /// integer lifetime: the same instructions with the callee-saved registers handed out in another order.</summary>
        // rcemit.py:310
        public bool _wrap_site(Tup ty, long pos, Val reg, Lst<Val> positions) {
            if (ty[0] != "i" || !(reg.As<string>() is string g && _CALLEE_SAVED.Contains(g))) return false;
            (string, Val) key = ("wrap", pos);
            sites[key] = Fmt.F("local at ins %s in %s: scalar or one-member struct", pos, g);
            site_pos[key] = new(positions.Where(q => q.IsInt || q.IsBool || q.IsFloat));
            return (opt["wrap"] == "struct") != flip.Has(key);
        }

        // rcemit.py:322
        public long _first_pos(V p) => B[(long)p.x[0]].start;

        /// <summary>signedness evidence per value: [signed uses, unsigned uses]</summary>
        // rcemit.py:325
        public void _votes() {
            Dict<long, Lst<long>> votes = new();

            void vote(V x, bool signed) {
                if (x.op == "trunc" || x.op == "const") return;
                var c = x;
                if (c.op == "zext" && c.x == "imp") return;
                var d = votes.SetDefault(c.id, () => [0, 0]);
                d[signed ? 0 : 1] += 1;
            }
            foreach (var u in live.Values) {
                string op = u.op;
                if (op == "sext") vote(u.a[0], true);
                else if (op == "zext") vote(u.a[0], false);
                else if (op == "sar") vote(u.a[0], true);
                else if (op == "shr") vote(u.a[0], false);
                else if (op is "div" or "mod") {
                    vote(u.a[0], true);
                    vote(u.a[1], true);
                } else if (op is "udiv" or "umod") {
                    vote(u.a[0], false);
                    vote(u.a[1], false);
                } else if (op == "i2f") vote(u.a[0], true);
                else if (op is "add" or "sub" && u.w == 16 && u.a[1].op == "const") {
                    // 16-bit -1 (probe 2026-12-22, agent 4): the compiler decrements an unsigned short with
                    // `add m16, 0xffff` (0xffff does not fit a signed byte as an unsigned 16-bit operand, so it is put
                    // in a register) and a signed short with `dec`; increments are `inc` for both, bytes `dec` for both
                    var c = (Int)u.a[1].x & 0xffff;
                    if (op == "add" && c == 0xffff) {
                        vote(u.a[0], false);
                        vote(u, false);
                    } else if (op == "sub" && c == 1) {
                        vote(u.a[0], true);
                        vote(u, true);
                    }
                } else if (op == "cond") {
                    var f = u.a[0]; string cc = (string)u.x;
                    if (f.op == "flags" && f.x.As<string>() is "cmp" or "test" or "res") {
                        if (cc is "l" or "ge" or "le" or "g" || cc is "s" or "ns") {
                            foreach (var a in f.a.Cut(null, 2)) vote(a, true);
                        } else if (UNSIGNED_CC.Contains(cc) && f.x == "cmp")
                            foreach (var a in f.a.Cut(null, 2)) vote(a, false);
                    }
                }
            }
            this.votes = votes;
        }

        // rcemit.py:377
        public bool sign_of(V v) {
            var d = votes.Get(v.id);
            if (on(d)) {
                if (d[0] != 0 && d[1] == 0) return true;
                if (d[1] != 0 && d[0] == 0) return false;
                if (d[0] != 0 || d[1] != 0) return d[0] >= d[1];
            }
            if (v.t == "i" && v.w == 8) return false;
            return opt["sign"] == "signed";
        }

        // rcemit.py:390
        public bool _web_sign(Lst<V> ps) {
            long s = 0, u = 0;
            foreach (var p in ps) {
                var d = votes.Get(p.id);
                if (on(d)) {
                    s += d[0];
                    u += d[1];
                }
                foreach (var a in p.a) {
                    d = votes.Get(a.id);
                    if (on(d) && !LEAF.Contains(a.op)) {
                        s += d[0];
                        u += d[1];
                    }
                }
            }
            if (s != 0 || u != 0) return s >= u;
            return sign_of(ps[0]);
        }

        // rcemit.py:406
        public Tup ty_of(V v) {
            if (v.t == "f") return fty(v.w);
            if (v.t == "v") return V128;
            if (v.op == "cond") return ity(8, false);
            return ity(v.w, sign_of(v));
        }

        // rcemit.py:416
        public static string tname(Tup ty) {
            if (ty[0] == "f") return ty[1] == 32 ? "float" : "double";
            if (ty[0] == "v") return "__m128";
            return ITYPE[((long)ty[1], on(ty[2]))];
        }

        /// <summary>the expression t converted to the integer / float type ty (no text when it has that type already)</summary>
        // rcemit.py:423
        public E cast(E t, Tup ty) {
            if (t.ty == ty) return t;
            if (t.ty[0] == "i" && ty[0] == "i" && t.ty[1] == ty[1] && t.ty[2] == ty[2]) return t;
            return (Fmt.F("(%s)%s", tname(ty), P(t, 1)), ty, 1);
        }

        // ================================================================== literals
        /// <summary>integer constant: (text, type, precedence). typed: the context gives the width (no i64 suffix needed)</summary>
        // rcemit.py:432
        public E lit(V v, bool? want = null, bool typed = false) {
            long w = v.w; var x = (Int)v.x;
            long s = sval(v);
            if (w == 64) {
                if (-0x80000000L <= s && s <= 0x7fffffff) {
                    string t = num(s);
                    if (!typed) t = s >= 0 ? t + "i64" : Fmt.F("(%si64)", t);
                    return (t, ity(64, true), s >= 0 || !typed ? 0 : 1);
                }
                if (want == false || x >= 0x8000000000000000) return (Fmt.F("0x%xui64", x), ity(64, false), 0);
                return (Fmt.F("0x%xi64", x), ity(64, true), 0);
            }
            if (w == 32) {
                if (x < 0x80000000) return (num(x), ity(32, true), 0);
                if (want == false || s < -0x10000 || x == 0x80000000) return (Fmt.F("0x%xu", x), ity(32, false), 0);
                return (num(s), ity(32, true), 1);
            }
            if (want == true) return (num(s), ity(w, true), s >= 0 ? 0 : 1);
            return (num(x), ity(w, false), 0);
        }

        // rcemit.py:456
        public static string num(Int s) {
            if (-1024 < s && s < 1024) return Fmt.F("%d", s);
            return s >= 0 ? Fmt.F("0x%x", s) : Fmt.F("-0x%x", -s);
        }

        // rcemit.py:462
        public static string hexnum(Int x) => x < 10 ? Fmt.F("%d", x) : Fmt.F("0x%x", x);

        // ================================================================== expressions
        // rcemit.py:466
        public E? var(V v) {
            var n = vname.Get(v.id);
            if (n is not null) return (n, vty[v.id], 0);
            return null;
        }

        /// <summary>(text, type, precedence) of a value; top: print the value's own expression even if it has a name</summary>
        // rcemit.py:472
        public E ex(V v, bool? want = null, bool typed = false, bool top = false) {
            if (!top)
                if (@var(v) is E n && !(_nt_now is not null && _nt_now.Has(v.id))) return n;
            string op = v.op;
            if (op == "const") return lit(v, want, typed);
            if (op == "undef") {
                undef_used = true;
                notes.Add(Fmt.F("an undefined value is used (ins %s)", v.ins));
                return ("rc_undef", ity(64, true), 0);
            }
            if (op == "trunc") {
                var x = ex(v.a[0], want);
                if (x.ty[0] != "i") throw new Unsupported("integer view of a float");
                if (wid(x) == v.w) return x;
                bool s = want ?? (v.w < 32 ? false : sgn(x));
                return (Fmt.F("(%s)%s", ITYPE[(v.w, s)], P(x, 1)), ity(v.w, s), 1);
            }
            if (op == "zext") {
                if (_and64(v) is E wide) return wide;
                var x = ex(v.a[0], false);
                if (sgn(x)) x = cast(x, ity(wid(x), false));
                if (v.w == 32) return (x.s, ity(32, true), x.pr);            // integer promotion does it
                return (Fmt.F("(unsigned __int64)%s", P(x, 1)), ity(64, false), 1);
            }
            if (op == "sext") {
                var x = ex(v.a[0], true);
                if (!sgn(x)) x = cast(x, ity(wid(x), true));
                if (v.w == 32) return (x.s, ity(32, true), x.pr);
                if (wid(x) < 32) return (Fmt.F("(__int64)%s", P(x, 1)), ity(64, true), 1);
                return (Fmt.F("(__int64)%s", P(x, 1)), ity(64, true), 1);
            }
            if (op == "load") {
                if (v.t == "v" && v.x.As<string>() is "movups" or "movdqu" or "movupd") {
                    need_xmm = true;
                    return (Fmt.F("_mm_loadu_ps((float *)%s)", _ptr_of(v.a[0])), V128, 0);
                }
                var r = lval(v.a[0], v.w, v.t, want ?? _load_sign(v), v.x);
                return memform(r, v.a[0], v.ins);
            }
            if (op is "vop" or "vint" or "vss" or "vlo" or "vlow" or "vset1") return vex(v);
            if (op == "xor")
                if (_bitmerge(v) is E r) return r;
            if (op == "and" && _ringmask is not null && _ringmask.Has(v.id)) {
                // agent 6 (form ringmask, rcdec._ringmask_names): the select keeps the add out of the mask's reach
                string t = P(ex(v.a[0], false), 1);
                string mk = P(ex(v.a[1], false), 1);
                return (Fmt.F("(%s & %s ? %s : %s) & %s", t, mk, t, t, mk), ity(32, false), 7);
            }
            if (op is "add" or "sub" or "mul" or "and" or "or" or "xor") return binop(v, want);
            if (op == "ea") return ea_int(v);
            if (op is "shl" or "shr" or "sar") {
                var a = ex(v.a[0], op == "sar" ? true : op == "shr" ? false : want);
                if (op == "sar" && !sgn(a)) a = cast(a, ity(wid(a), true));
                if (op == "shr" && sgn(a)) a = cast(a, ity(wid(a), false));
                if (wid(a) < 32 && v.w >= 32) a = cast(a, ity(v.w, a.ty[2]));
                if (v.a[0].op == "const" && v.w == 64 && !a.s.Contains("i64")) a = (a.s + "i64", a.ty, a.pr);
                var n = v.a[1];
                E nt = n.op == "const" ? (str(n.x), null!, 0) : ex(n);
                var ty = ity(max(v.w, 32), a.ty[2]);
                if (op == "shl" && n.op == "const" && 0 < (Int)n.x && (Int)n.x < 31) {
                    // x * 2^n and x << n give the same `shl`; the scheduler orders their neighbours differently
                    // (measured), so the form is a site decision
                    (string, Val) key = ("shift", v.ins);
                    sites.SetDefault(key, Fmt.F("shl by %d at ins %s: << or *", n.x, v.ins));
                    if ((opt["shift"] == "mul") != flip.Has(key)) {
                        E m = (Fmt.F("%s * %d", P(a, 2), shl(1, (long)n.x)), ty, 2);
                        return _narrow_result(m, v.w);
                    }
                }
                E r = (Fmt.F("%s %s %s", P(a, 3), BINOP[op].Item1, P(nt, 3)), ty, 4);
                return _narrow_result(r, v.w);
            }
            if (op == "neg") {
                var a = ex(v.a[0], want);
                return _narrow_result((Fmt.F("-%s", P(a, 1)), ity(max(v.w, 32), a.ty[2]), 1), v.w);
            }
            if (op == "not") {
                var a = ex(v.a[0], want);
                return _narrow_result((Fmt.F("~%s", P(a, 1)), ity(max(v.w, 32), a.ty[2]), 1), v.w);
            }
            if (op == "cond") return cond(v.a[0], (string)v.x);
            if (op == "select") {
                var c = ex(v.a[0]);
                var a = ex(v.a[1], want, true); var b = ex(v.a[2], want, true);
                var ty = a.ty == b.ty ? a.ty : v.t == "i" ? ity(v.w, sgn(a) && sgn(b)) : a.ty;
                return (Fmt.F("%s ? %s : %s", P(c, 11), P(a, 11), P(b, 12)), ty, 12);
            }
            if (op == "ret") return call_text(v.a[0]);
            if (op == "ilock") return ilock_text(v);
            if (op == "intrin") {
                need_intrin = true;
                return (Fmt.F("%s()", v.x), ity(64, false), 0);
            }
            if (op is "div" or "mod" or "udiv" or "umod") {
                var (lo, dv, hi) = three(v.a);
                bool signed = op is "div" or "mod";
                if (signed && !(hi.op == "signof" && ReferenceEquals(core(hi.a[0]), core(lo)))) throw new Unsupported("idiv without cdq");
                if (!signed && !is_const(hi, 0)) throw new Unsupported("div with a non-zero high part");
                var a = ex(lo, signed); var b = ex(dv, signed, true);
                a = cast(a, ity(v.w, signed));
                b = dv.op != "const" ? cast(b, ity(v.w, signed)) : b;
                return (Fmt.F("%s %s %s", P(a, 2), BINOP[op].Item1, P(b, 1)), ity(v.w, signed), 2);
            }
            if (op == "fconst") {
                var raw = v.x[0].As<Bytes>()!;
                if (v.t == "v") {
                    need_xmm = true;
                    if (raw == ZERO16) return ("_mm_setzero_ps()", V128, 0);
                    if (v.x[1].IsNone) throw new Unsupported("128-bit constant");
                    var g = glob((long)v.x[1], V128);                        // a 16-byte constant in read-only data
                    if (g.ty == V128) return (g.name, V128, 0);
                    return (Fmt.F("*(__m128 *)&%s", g.name), V128, 1);
                }
                if (all(raw.b, c => c == 0)) return (v.w == 32 ? "0.0f" : "0.0", fty(v.w), 0);
                return (fnum(raw), fty(v.w), raw[-1] < 0x80 ? 0 : 1);
            }
            if (op is "fadd" or "fsub" or "fmul" or "fdiv") {
                var a = ex(v.a[0]); var b = ex(v.a[1]);
                var (sym, pr) = BINOP[op];
                return (Fmt.F("%s %s %s", P(a, pr), sym, P(b, pr - 1)), fty(v.w), pr);
            }
            if (op == "fneg") {
                var a = ex(v.a[0]);
                return (Fmt.F("-%s", P(a, 1)), fty(v.w), 1);
            }
            if (op == "fabs") {
                need_math = true;
                var a = ex(v.a[0]);
                return (Fmt.F("%s(%s)", v.w == 32 ? "fabsf" : "fabs", a.s), fty(v.w), 0);
            }
            if (op == "fsqrt") {
                need_math = true;
                var a = ex(v.a[0]);
                return (Fmt.F("%s(%s)", v.w == 32 ? "sqrtf" : "sqrt", a.s), fty(v.w), 0);
            }
            if (op is "fmin" or "fmax") {
                var a = ex(v.a[0]); var b = ex(v.a[1]);
                // minss a, b = a < b ? a : b ; maxss a, b = a > b ? a : b (the second operand on equal / unordered)
                return (Fmt.F("%s %s %s ? %s : %s", P(a, 5), op == "fmin" ? "<" : ">", P(b, 4), P(a, 11), P(b, 12)), fty(v.w), 12);
            }
            if (op == "i2f") {
                var x = v.a[0]; E a;
                if (x.op == "zext" && x.w == 64 && x.a[0].w == 32) {
                    a = ex(x.a[0], false);
                    a = cast(a, ity(32, false));
                } else {
                    a = ex(x, true);
                    if (a.ty[0] == "i" && !sgn(a)) a = cast(a, ity(wid(a), true));
                }
                return (Fmt.F("(%s)%s", v.w == 32 ? "float" : "double", P(a, 1)), fty(v.w), 1);
            }
            if (op == "f2i") {
                var a = ex(v.a[0]);
                return (Fmt.F("(%s)%s", ITYPE[(v.w, true)], P(a, 1)), ity(v.w, true), 1);
            }
            if (op == "f2f") {
                var a = ex(v.a[0]);
                return (Fmt.F("(%s)%s", v.w == 32 ? "float" : "double", P(a, 1)), fty(v.w), 1);
            }
            if (op == "ga") return gaddr((long)v.x);
            if (op == "stk") return laddr((long)v.x);
            if (op == "cell") return ex(v.a[0], want);
            if (op == "ibits" || op == "fbits" && v.x == "mem") {
                if (@var(v.a[0]) is not E n) throw new Unsupported("type-punned value without a memory cell");
                if (op == "ibits") return (Fmt.F("*(%s *)&%s", v.w == 32 ? "float" : "double", n.s), fty(v.w), 1);
                return (Fmt.F("*(%s *)&%s", ITYPE[(v.w, true)], n.s), ity(v.w, true), 1);
            }
            if (op == "fbits") {
                // movd / movq from an xmm register: the low bits of the register
                need_xmm = need_xmm2 = true;
                var x = v.a[0];
                var t = ex(x);
                if (t.ty[0] == "f") t = (t.ty[1] == 32 ? Fmt.F("_mm_set_ss(%s)", t.s) : Fmt.F("_mm_castpd_ps(_mm_set_sd(%s))", t.s), V128, 0);
                if (t.ty[0] != "v") throw new Unsupported("bit cast of an integer");
                return (Fmt.F("%s(%s)", v.w == 32 ? "_mm_cvtsi128_si32" : "_mm_cvtsi128_si64", vdom(t.s, "i")), ity(v.w, true), 0);
            }
            if (op == "mulhi") throw new Unsupported("multiply high (division by a constant)");
            if (op == "signof") {
                var a = ex(v.a[0], true);
                a = cast(a, ity(v.w, true));
                return (Fmt.F("%s >> %d", P(a, 3), v.w - 1), ity(v.w, true), 4);
            }
            if (op == "hi32") {
                var a = ex(v.a[0], false);
                return (Fmt.F("(unsigned int)(%s >> 32)", P(a, 3)), ity(32, false), 1);
            }
            if (op == "part") return ex(v.a[0], want);
            if (op == "movd") {
                need_xmm = need_xmm2 = true;
                var a = ex(v.a[0], true);
                if (a.ty[0] != "i") throw new Unsupported("movd of a float");
                a = cast(a, ity((long)v.x, true));
                return (vres(Fmt.F("%s(%s)", v.x == 32 ? "_mm_cvtsi32_si128" : "_mm_cvtsi64_si128", a.s), "i"), V128, 0);
            }
            throw new Unsupported(Fmt.F("expression %s", op));
        }

        /// <summary>`a, b = v` and `a, b, c = v` of a list of values: ValueError when the number is another one</summary>
        static (V, V) two(Lst<V> a) => a.Count == 2 ? (a[0], a[1]) : throw unpack(a.Count, 2);
        static (V, V, V) three(Lst<V> a) => a.Count == 3 ? (a[0], a[1], a[2]) : throw unpack(a.Count, 3);
        static ValueError unpack(long n, long want) => new(n > want ? Fmt.F("too many values to unpack (expected %d)", want) : Fmt.F("not enough values to unpack (expected %d, got %d)", want, n));

        // ---- 128-bit values: every vector expression has type __m128; integer and double intrinsics get casts
        /// <summary>the argument of text when text is exactly fn(argument)</summary>
        // rcemit.py:684
        public static string? _wrapped(string text, string fn) {
            if (!(text.StartsWith(fn + "(") && text.EndsWith(")"))) return null;
            long depth = 0;
            foreach (var (i, ch) in enumerate(text)) {
                if (ch == '(') depth += 1;
                else if (ch == ')') {
                    depth -= 1;
                    if (depth == 0 && i != text.Length - 1) return null;
                }
            }
            return text.Cut(fn.Length + 1, -1);
        }

        /// <summary>a __m128 expression as the operand type of an intrinsic of that domain</summary>
        // rcemit.py:698
        public string vdom(string text, string dom) {
            if (dom == "f") return text;
            need_xmm2 = true;
            var (back, to) = dom == "i" ? ("_mm_castsi128_ps", "_mm_castps_si128") : ("_mm_castpd_ps", "_mm_castps_pd");
            var inner = _wrapped(text, back);
            return inner is not null ? inner : Fmt.F("%s(%s)", to, text);
        }

        // rcemit.py:707
        public string vres(string text, string dom) {
            if (dom == "f") return text;
            need_xmm2 = true;
            return Fmt.F("%s(%s)", dom == "i" ? "_mm_castsi128_ps" : "_mm_castpd_ps", text);
        }

        // rcemit.py:713
        public string vtext(V v) {
            var t = ex(v);
            if (t.ty[0] != "v") throw new Unsupported("scalar where a 128-bit value is needed");
            return t.s;
        }

        /// <summary>text of a vector whose low element is the scalar s</summary>
        // rcemit.py:719
        public string svec(V s) {
            if (s.op == "vlow") return vtext(s.a[0]);
            var t = ex(s);
            if (t.ty[0] != "f") throw new Unsupported("integer in an xmm element");
            if (t.ty[1] == 32) return Fmt.F("_mm_set_ss(%s)", t.s);
            need_xmm2 = true;
            return Fmt.F("_mm_castpd_ps(_mm_set_sd(%s))", t.s);
        }

        public static readonly Dict<string, string> SS_OPS = new([("fadd", "_mm_add_ss"), ("fsub", "_mm_sub_ss"), ("fmul", "_mm_mul_ss"), ("fdiv", "_mm_div_ss"),
            ("fmin", "_mm_min_ss"), ("fmax", "_mm_max_ss")]);

        // rcemit.py:734
        public E vex(V v) {
            need_xmm = true;
            string op = v.op;
            if (op == "vop") {
                var x = v.x.As<Tup>()!;
                if (x.Count != 5) throw unpack(x.Count, 5);
                var (name, imm, sig, din, dout) = (x[0], x[1], (string)x[2], (string)x[3], (string)x[4]);
                Lst<string> args = [];
                foreach (var (a, k) in zip(v.a, sig)) {
                    if (k == 'v') args.Add(vdom(vtext(a), din));
                    else {
                        var t = ex(a, true);
                        if (t.ty[0] != "i") throw new Unsupported("float where an integer is needed");
                        args.Add(cast(t, ity(32, true)).s);
                    }
                }
                if (!imm.IsNone) args.Add(str(imm));
                return (vres(Fmt.F("%s(%s)", name, ", ".Join(args)), dout), V128, 0);
            }
            if (op == "vint") {
                var x = v.x.As<Tup>()!;
                if (x.Count != 3) throw unpack(x.Count, 3);
                var (name, imm, dom) = (x[0], x[1], (string)x[2]);
                Lst<string> args = [vdom(vtext(v.a[0]), dom)];
                if (!imm.IsNone) args.Add(str(imm));
                return (Fmt.F("%s(%s)", name, ", ".Join(args)), ity(32, true), 0);
            }
            if (op == "vss") return (svec(v.a[0]), V128, 0);
            if (op == "vset1") {
                var t = ex(v.a[0]);
                if (t.ty != fty(32)) throw new Unsupported("broadcast of a non-float");
                return (Fmt.F("_mm_set1_ps(%s)", t.s), V128, 0);
            }
            if (op == "vlow") {
                string t = vtext(v.a[0]);
                if (v.w == 32) return (Fmt.F("_mm_cvtss_f32(%s)", t), fty(32), 0);
                need_xmm2 = true;
                return (Fmt.F("_mm_cvtsd_f64(%s)", vdom(t, "d")), fty(64), 0);
            }
            if (op == "vlo") {
                // the low element replaced: _mm_<op>_ss(U, b) when the scalar was computed from U's own low element
                var (U, sc) = two(v.a);
                if (sc.w != 32) throw new Unsupported("double scalar merged into a vector");
                string u = vtext(U);
                if (SS_OPS.Has(sc.op) && !vname.Has(sc.id) && sc.a[0].op == "vlow" && ReferenceEquals(sc.a[0].a[0], U)) return (Fmt.F("%s(%s, %s)", SS_OPS[sc.op], u, svec(sc.a[1])), V128, 0);
                return (Fmt.F("_mm_move_ss(%s, %s)", u, svec(sc)), V128, 0);
            }
            throw new Unsupported(Fmt.F("expression %s", op));
        }

        /// <summary>`((a ^ b) &amp; M) ^ b` is what the compiler makes of `(b &amp; ~M) | (a &amp; M)`: the masked bits of a put into
        /// b (a 16-bit count kept in the low half of a word). Read back as the instructions stand it compiles to
        /// another order (movzx ahead of the second xor); 3 matched and 3 development functions.</summary>
        // rcemit.py:782
        public E? _bitmerge(V v) {
            if (!(v.w is 32 or 64) || v.a.Count != 2) return null;
            foreach (var (inner, b) in new[] { (v.a[0], v.a[1]), (v.a[1], v.a[0]) }) {
                Int? m = null; var q = inner; V a;
                if (q.op == "zext" && q.a[0].op == "trunc" && q.a[0].w is 8 or 16) {
                    m = shl(1, q.a[0].w) - 1;
                    q = q.a[0].a[0];
                } else if (q.op == "and" && q.a[1].op == "const") {
                    m = (Int)q.a[1].x;
                    q = q.a[0];
                }
                if (m is not Int mm || q.op != "xor" || q.a.Count != 2 || @var(q) is not null) continue;
                if (ReferenceEquals(q.a[1], b)) a = q.a[0];
                else if (ReferenceEquals(q.a[0], b)) a = q.a[1];
                else continue;
                var tb = ex(b); var ta = ex(a);
                if (tb.ty[0] != "i" || ta.ty[0] != "i") continue;
                Int full = shl(1, v.w) - 1;
                return (Fmt.F("(%s & %#x) | (%s & %#x)", P(tb, 2), full & ~mm, P(ta, 2), mm), ity(v.w, false), 9);
            }
            return null;
        }

        /// <summary>an 8 / 16-bit operation computes in int in C: cast the result back</summary>
        // rcemit.py:811
        public E _narrow_result(E r, long w) {
            if (w >= 32) return r;
            return (Fmt.F("(%s)(%s)", ITYPE[(w, false)], r.s), ity(w, false), 1);
        }

        // rcemit.py:817
        public bool? _load_sign(V v) {
            var d = votes.Get(v.id);
            if (on(d) && (d[0] != 0 || d[1] != 0)) return d[0] != d[1] ? d[0] >= d[1] : true;
            return null;
        }

        /// <summary>a 64-bit AND with a mask below 2^31 is computed in the 32-bit register and read through the implicit
        /// zero extension (measured: `inc rdx; and edx, 0xfff; lea rbx, [rcx+rdx*8]`): when the masked operand is a
        /// 64-bit computation, the source AND was 64 bits wide (a 32-bit source AND narrows that computation too)</summary>
        // rcemit.py:823
        public E? _and64(V v) {
            if (v.w != 64 || v.x != "imp") return null;
            var n = v.a[0];
            if (n.op != "and" || n.w != 32 || vname.Has(n.id) || n.a[1].op != "const" || (Int)n.a[1].x >= 0x80000000) return null;
            var t = n.a[0];
            if (t.op != "trunc" || vname.Has(t.id)) return null;
            var x = t.a[0];
            if (x.w != 64 || !(x.op is "add" or "sub" or "mul" or "ea" or "shl" or "shr" or "sar" or "neg" or "not" or "ilock")) return null;
            var tx = ex(x, false);
            if (tx.ty[0] != "i" || tx.ty[1] != 64) return null;
            return (Fmt.F("%s & %s", P(tx, 7), hexnum((Int)n.a[1].x)), ity(64, tx.ty[2]), 7);
        }

        // rcemit.py:843
        public E binop(V v, bool? want = null) {
            string op = v.op;
            var (a, b) = two(v.a);
            long w = v.w;
            if (op == "add" && b.op == "const" && sval(b) < 0 && (Int)b.x != shl(1, w - 1)) (op, b) = ("sub", @const(-(Int)sval(b), w));
            else if (op == "sub" && b.op == "const" && sval(b) < 0 && (Int)b.x != shl(1, w - 1)) (op, b) = ("add", @const(-(Int)sval(b), w));
            if (op == "add" && a.op == "const" && b.op != "const") (a, b) = (b, a);
            if (op is "add" or "mul" or "and" or "or" or "xor" && b.op != "const" && a.op != "const") {
                (string, Val) key = ("commute", v.ins);
                sites.SetDefault(key, Fmt.F("operand order of %s at ins %s", op, v.ins));
                if ((opt["commute"] == "swap") != flip.Has(key)) (a, b) = (b, a);
            }
            var (sym, pr) = BINOP[op];
            var ta = ex(a, want); E tb;
            if (b.op == "const") {
                if (op is "and" or "or" or "xor") {
                    var x = (Int)b.x;
                    if (w >= 32 && sval(b) < 0 && sval(b) >= -0x10000 && op == "and") tb = (Fmt.F("~%s", hexnum(~x & rcsem.mask(w))), ity(w, true), 1);
                    else {
                        string sfx = w < 64 || x < 0x80000000 ? "" : "ui64";
                        if (w == 32 && x >= 0x80000000) sfx = "u";
                        tb = (hexnum(x) + sfx, ity(w, !on(sfx)), 0);
                    }
                } else tb = lit(b, sign(ta.ty), true);
            } else tb = ex(b, want);
            if (ta.ty[0] != "i" || tb.ty[0] != "i") throw new Unsupported("integer operation on a float value");
            // both operands at the operation's width (C would otherwise compute in int or convert with a sign)
            long ww = max(w, 32);
            if (wid(ta) < ww && a.op != "const") ta = wid(ta) >= 32 || ww == 64 ? cast(ta, ity(ww, ta.ty[2])) : ta;
            if (wid(tb) < ww && b.op != "const") tb = wid(tb) >= 32 || ww == 64 ? cast(tb, ity(ww, tb.ty[2])) : tb;
            if (a.op == "const" && b.op == "const" && w == 64) ta = lit(a, null, false);
            bool s = sgn(ta) && sgn(tb);
            E r = (Fmt.F("%s %s %s", P(ta, pr), sym, P(tb, op == "sub" ? pr - 1 : pr - (op is "add" or "mul" or "and" or "or" or "xor" ? 0 : 1))), ity(ww, s), pr);
            return _narrow_result(r, w);
        }

        /// <summary>x of a lea-shaped value: (has a base, has an index, scale, displacement)</summary>
        static (bool hb, bool hi, long sc, long disp) parts(V v) {
            var x = v.x.As<Tup>()!;
            return x.Count == 4 ? (on(x[0]), on(x[1]), (long)x[2], (long)x[3]) : throw unpack(x.Count, 4);
        }

        /// <summary>a lea-shaped value base + index * scale + disp as integer arithmetic</summary>
        // rcemit.py:889
        public E ea_int(V v) {
            var (hb, hi, sc, disp) = parts(v);
            long w = v.w;
            long k = 0;
            V? @base = null, index = null;
            if (hb) {
                @base = v.a[0];
                k = 1;
            }
            if (hi) index = v.a[k];
            E? r;
            if (@base is not null && index is not null && ReferenceEquals(core(@base), core(index))) {
                var t = ex(@base);
                t = _w(t, w);
                r = (Fmt.F("%s * %d", P(t, 2), sc + 1), ity(w, t.ty[2]), 2);
            } else {
                r = null;
                if (@base is not null) r = _w(ex(@base), w);
                if (index is not null) {
                    var t = _w(ex(index), w);
                    if (sc != 1) t = (Fmt.F("%s * %d", P(t, 2), sc), t.ty, 2);
                    r = r is not E q ? t : (Fmt.F("%s + %s", P(q, 3), P(t, 2)), ity(w, sgn(q) && sgn(t)), 3);
                }
            }
            if (r is not E e) throw new TypeError("'NoneType' object is not subscriptable");      // neither a base nor an index
            if (disp != 0) {
                long d = disp;
                if (w == 32) {
                    d = d & 0xffffffff;
                    if (d >= 0x80000000) d -= 1L << 32;
                }
                e = (Fmt.F("%s %s %s", P(e, 3), d > 0 ? "+" : "-", num(abs(d))), e.ty, 3);
            }
            return e;
        }

        // rcemit.py:923
        public E _w(E t, long w) {
            if (t.ty[0] != "i") throw new Unsupported("address arithmetic on a float");
            if (wid(t) != w && !(wid(t) < 32 && w == 32)) return cast(t, ity(w, t.ty[2]));
            return t;
        }

        // ---- conditions
        static readonly Dict<string, string> FCMP = new([("a", ">"), ("ae", ">="), ("b", "<"), ("be", "<="), ("e", "=="), ("ne", "!=")]);

        /// <summary>(text, bool type, precedence) of condition cc over the flags value f; neg: the opposite</summary>
        // rcemit.py:931
        public E cond(V f, string cc, bool neg = false) {
            var bt = BT;
            if (f.op != "flags") throw new Unsupported(Fmt.F("condition on %s", f.op));
            var k = f.x.As<string>();
            if (k == "fcmp") {
                var a = ex(f.a[0]); var b = ex(f.a[1]);
                if (cc is "p" or "np") throw new Unsupported("parity jump (unordered compare)");
                var sym = FCMP.Get(cc);
                if (sym is null) throw new Unsupported(Fmt.F("float condition %s", cc));
                E t = (Fmt.F("%s %s %s", P(a, 4), sym, P(b, 4)), bt, cc is "e" or "ne" ? 6 : 5);
                return neg ? (Fmt.F("!(%s)", t.s), bt, 1) : t;
            }
            if (neg) cc = rcfn.NEG[cc];
            if (k == "cmp") {
                V a = f.a[0], b = f.a[1];
                if (f.a.Count == 3 && cc is "e" or "ne" or "s" or "ns")
                    // flags of a sub / dec: the source tests the result (`x - 1 == 0`), also when nothing else uses
                    // it; `x == 1` compiles to cmp (compiled probes dec0 / eq1; 3 sample functions, none exact before)
                    return _cmp0(f.a[2], cc);
                if (cc is "s" or "ns") {
                    // sign of the difference
                    var d = new V("sub", [a, b], f.w, "i", default, f.ins);
                    return _cmp0(d, cc);
                }
                return _cmp(a, b, cc, f.w);
            }
            if (k == "test") {
                var (a, b) = two(f.a);
                if (ReferenceEquals(a, b)) return _cmp0(a, cc);
                var m = new V("and", [a, b], f.w, "i", default, f.ins);
                return _cmp0(m, cc);
            }
            if (k == "res") return _cmp0(f.a[0], cc);
            if (k == "neg") {
                if (cc is "e" or "ne") return _cmp0(f.a[1], cc);
                if (cc is "b" or "ae") return _cmp0(f.a[1], cc == "b" ? "ne" : "e");
                return _cmp0(f.a[0], cc);
            }
            if (k == "bt") {
                var (a, n) = two(f.a);
                if (!(cc is "b" or "ae") || n.op != "const") throw new Unsupported(Fmt.F("bt condition %s", cc));
                var m = new V("and", [a, @const((long)n.x < 64 ? shl(1, (long)n.x) : 0, f.w)], f.w, "i", default, f.ins);
                return _cmp0(m, cc == "b" ? "ne" : "e");
            }
            throw new Unsupported(Fmt.F("flags of %s", f.x));
        }

        // rcemit.py:981
        public E _cmp(V a, V b, string cc, long w) {
            var bt = BT;
            bool? want = SIGNED_CC.Contains(cc) ? true : UNSIGNED_CC.Contains(cc) ? false : null;
            // compare shortening (SmdShortenReplace / PpCanShortenTest): a compare of a masked wide value with a
            // constant is done on the low byte / word when the mask and the constant fit. The AND stays wide in the
            // game, so the source compared the wide value (a narrow source compare narrows the AND as well).
            if (w < 32 && b.op == "const" && a.op == "trunc" && !vname.Has(a.id)) {
                var inner = a.a[0];
                while (inner.op == "trunc" && !vname.Has(inner.id)) inner = inner.a[0];
                if (inner.op == "and" && inner.w >= 32 && inner.a[1].op == "const" && !vname.Has(inner.id)) {
                    var m = (Int)inner.a[1].x & rcsem.mask(inner.w);
                    var lim = SIGNED_CC.Contains(cc) ? shl(1, w - 1) - 1 : shl(1, w) - 1;
                    if (m <= lim && ((Int)b.x & rcsem.mask(w)) <= lim) (a, b, w) = (inner, @const((Int)b.x & rcsem.mask(w), inner.w), inner.w);
                }
            }
            E ta, tb;
            if (a.op == "const" && b.op != "const") {
                tb = ex(b, want);
                ta = lit(a, want is null ? sgn(tb) : want, true);
            } else {
                ta = ex(a, want);
                tb = b.op == "const" ? lit(b, want is null ? sgn(ta) : want, true) : ex(b, want);
            }
            if (ta.ty[0] != "i" || tb.ty[0] != "i") throw new Unsupported("integer compare of a float value");
            if (want is bool z) {
                if (ta.ty[2] != z && a.op != "const") ta = cast(ta, ity(wid(ta), z));
                if (tb.ty[2] != z && b.op != "const") tb = cast(tb, ity(wid(tb), z));
                if (b.op == "const" && tb.ty[2] != z) tb = lit(b, want, true);
            } else if (b.op != "const" && a.op != "const" && ta.ty[2] != tb.ty[2] && wid(ta) < 32) tb = cast(tb, ta.ty);
            if (w >= 32) {
                if (wid(ta) < w && a.op != "const") ta = cast(ta, ity(w, ta.ty[2]));
                if (wid(tb) < w && b.op != "const") tb = cast(tb, ity(w, tb.ty[2]));
            }
            return (Fmt.F("%s %s %s", P(ta, 4), CMP[cc], P(tb, 4)), bt, cc is "e" or "ne" ? 6 : 5);
        }

        // rcemit.py:1020
        public E _cmp0(V a, string cc) {
            var bt = BT; string sym; E t;
            if (cc is "e" or "ne") {
                t = ex(a);
                if (t.ty[0] != "i") throw new Unsupported("integer test of a float value");
                if (a.op == "cond" || core(a).op == "cond" && a.op == "zext") return cc == "ne" ? t : (Fmt.F("!%s", P(t, 1)), bt, 1);
                if (opt["cmpzero"] == "plain") return cc == "ne" ? (t.s, bt, t.pr) : (Fmt.F("!%s", P(t, 1)), bt, 1);
                return (Fmt.F("%s %s 0", P(t, 4), CMP[cc]), bt, 6);
            }
            if (cc is "s" or "l") sym = "<";
            else if (cc is "ns" or "ge") sym = ">=";
            else if (cc == "le") sym = "<=";
            else if (cc == "g") sym = ">";
            else if (cc == "b") return ("false", bt, 0);
            else if (cc == "ae") return ("true", bt, 0);
            else if (cc == "be") return _cmp0(a, "e");
            else if (cc == "a") return _cmp0(a, "ne");
            else throw new Unsupported(Fmt.F("condition %s on a result", cc));
            t = ex(a, true);
            if (!sgn(t)) t = cast(t, ity(wid(t), true));
            return (Fmt.F("%s %s 0", P(t, 4), sym), bt, 5);
        }

        // ---- memory
        // rcemit.py:1055
        public Tup memty(long w, string t, bool? want) {
            if (t == "f") return fty(w);
            if (t == "v") return V128;
            bool s = want ?? (w != 8 && opt["sign"] == "signed");
            return ity(w, s);
        }

        /// <summary>agent 6 (form nulltest, rcdec._nulltest_vals): inside a dereference's address a pointer that is tested
        /// for null later is written as its own expression, not its variable</summary>
        // rcemit.py:1063
        public E lval(V a, long w, string t, bool? want = null, Val kind = default) {
            var nt = _nulltest;
            if (!on(nt)) return _lval0(a, w, t, want, kind);
            var old = _nt_now;
            _nt_now = nt;
            try {
                return _lval0(a, w, t, want, kind);
            } finally {
                _nt_now = old;
            }
        }

        // rcemit.py:1076
        public E _lval0(V a, long w, string t, bool? want = null, Val kind = default) {
            var ty = memty(w, t, want);
            if (ty[0] == "v") need_xmm = true;
            string T = tname(ty);
            if (a.op == "ga") {
                var g = glob((long)a.x, ty);
                if (g.ty == ty) return (g.name, ty, 0);
                return (Fmt.F("*(%s *)&%s", T, g.name), ty, 1);
            }
            if (a.op == "stk") {
                if (sem.volslots.Has((long)a.x)) return (Fmt.F("*(volatile %s *)%s", T, lptr((long)a.x)), ty, 1);      // a scalar the function keeps in memory: a volatile access
                return (Fmt.F("*(%s *)%s", T, lptr((long)a.x)), ty, 1);
            }
            E it;
            if (a.op == "ea") {
                var (hb, hi, sc, disp) = parts(a);
                var @base = hb ? core(a.a[0]) : null;
                if (@base is not null && @base.op is "ga" or "stk" && !vname.Has(@base.id)) {
                    string ptr = @base.op == "stk" ? lptr((long)@base.x, true) : Fmt.F("(char *)&%s", glob((long)@base.x, null).name);
                    string rest = "";
                    if (hi) {
                        it = _w(ex(a.a[1]), 64);
                        rest += Fmt.F(" + %s", sc == 1 ? P(it, 2) : Fmt.F("%s * %d", P(it, 2), sc));
                    }
                    if (disp != 0) rest += Fmt.F(" %s %s", disp > 0 ? "+" : "-", num(abs(disp)));
                    return (Fmt.F("*(%s *)(%s%s)", T, ptr, rest), ty, 1);
                }
                it = ea_int(a);
                return (Fmt.F("*(%s *)(%s)", T, it.s), ty, 1);
            }
            it = ex(a);
            if (it.ty[0] != "i") throw new Unsupported("address is a float");
            it = _w(it, 64);
            return (Fmt.F("*(%s *)%s", T, P(it, 0)), ty, 1);
        }

        /// <summary>site decision "memform": the access written as a direct dereference `*(T *)(p + c)` or through an
        /// element access `((T *)(p + c))[0]`. The front end gives the two forms different alias information; the
        /// scheduler (DagChkMemrefDefs -> ItfPasInterf) may move a direct access past other accesses to the same
        /// base, an element access keeps its place.</summary>
        // rcemit.py:1110
        public E memform(E r, V a, long? ins) {
            if (a.op == "stk" || a.op == "ea" && on(a.x[0]) && core(a.a[0]).op == "stk" || r.ty[0] == "v") return r;
            (string, Val) key = ("memform", ins);
            sites.SetDefault(key, Fmt.F("memory access at ins %s: direct or element form", ins));
            if ((opt["memform"] == "element") == flip.Has(key)) return r;
            string t = r.s;
            if (t.StartsWith("*(")) return (Fmt.F("(%s)[0]", t.Cut(1)), r.ty, 0);
            return (Fmt.F("(&%s)[0]", t), r.ty, 0);
        }

        // rcemit.py:1126
        public Glob glob(long va, Tup? ty) {
            var g = globals.Get(va);
            if (g is null) g = globals[va] = new() { name = Fmt.F("DAT_%x", va), ty = ty, va = va };
            else if (g.ty is null && ty is not null) g.ty = ty;
            return g;
        }

        /// <summary>the address of a global / function / string literal as an integer expression</summary>
        // rcemit.py:1134
        public E gaddr(long va) {
            var im = fn.im;
            long rva = va - im.@base;
            string? sec = null;
            foreach (var (name, r, vsz, raw, rsz) in im.secs)
                if (r <= rva && rva < r + max(vsz, rsz)) sec = name;
            if (sec == ".text") {
                var c = callees.Get(va);
                if (c is null) c = callees[va] = new() { name = Fmt.F("FUN_%x", va), ret = null, @params = [], addr_only = true };
                return (Fmt.F("(__int64)&%s", c.name), ity(64, true), 1);
            }
            if (sec == ".rdata" && !globals.Has(va)) {
                var s = _cstring(va);
                if (s is not null) return (Fmt.F("(__int64)%s", s), ity(64, true), 1);
            }
            var g = glob(va, null);
            return (Fmt.F("(__int64)&%s", g.name), ity(64, true), 1);
        }

        // rcemit.py:1154
        public string? _cstring(long va) {
            var im = fn.im;
            Bytes raw;
            try {
                raw = im.read(va, 512);
            } catch (Exception e) when (isValue(e)) {
                return null;
            }
            long n = raw.Find([0]);
            if (n < 2 && !(n == 1 && 0x20 <= raw[0] && raw[0] < 0x7f)) return null;
            var s = raw.Cut(null, n);
            if (any(s.b, c => c < 0x20 && !(c is 9 or 10 or 13) || c >= 0x7f)) return null;
            Lst<string> @out = [];
            foreach (byte c in s.b) {
                string ch = chr(c);
                if (ch == @"\") @out.Add(@"\\");
                else if (ch == "\"") @out.Add(@"\""");
                else if (c == 10) @out.Add(@"\n");
                else if (c == 13) @out.Add(@"\r");
                else if (c == 9) @out.Add(@"\t");
                else if (ch == "?") @out.Add(@"\?");
                else @out.Add(ch);
            }
            return Fmt.F("\"%s\"", "".Join(@out));
        }

        /// <summary>(the frame object at off, the name of its variable)</summary>
        // rcemit.py:1185
        public (Lst<Val> o, string name) local(long off) {
            var o = _obj(off);
            if (o is null) throw new Unsupported(Fmt.F("stack address outside a known local (%+#x)", off));
            long o0 = (long)o[0];
            var name = lname.Get(o0);
            if (name is null) {
                if (sem.homes.Has(o0) && sem.homes[o0] < @params.Count) {
                    long i = sem.homes[o0];
                    name = pname[i];
                    param_mem.Add(i);
                } else if (o0 >= 0x28 && fdiv(o0 - 8, 8) < @params.Count) {
                    long i = fdiv(o0 - 8, 8);                    // a stack parameter whose address is taken
                    name = pname[i];
                    param_mem.Add(i);
                } else if (o0 >= 8) name = Fmt.F("loc_h%x", o0);         // a local the compiler put into the home area
                else name = Fmt.F("loc_%x", -o0);
                lname[o0] = name;
            }
            return (o, name);
        }

        // rcemit.py:1206
        public string lptr(long off, bool as_char = false) {
            var (o, name) = local(off);
            long d = off - (long)o[0];
            if (d != 0 || as_char) return d != 0 ? Fmt.F("((char *)&%s + %d)", name, d) : Fmt.F("(char *)&%s", name);
            return Fmt.F("&%s", name);
        }

        // rcemit.py:1213
        public E laddr(long off) {
            var (o, name) = local(off);
            long d = off - (long)o[0];
            if (d != 0) return (Fmt.F("(__int64)&%s + %d", name, d), ity(64, true), 3);
            return (Fmt.F("(__int64)&%s", name), ity(64, true), 1);
        }

        // ---- calls
        // rcemit.py:1221
        public Callee callee(V c) {
            var tgt = c.call.target;
            var args = c.call.args!;
            Lst<Tup> ptys = [];
            var sw = c.call.sw ?? new();
            foreach (var (i, q) in enumerate(args)) {
                var (val, kind, pt) = (q[0].As<V>()!, q[1], q[2].As<Tup>());
                if (kind == "r" && val.t == "i" && sw.TryGet(i, out long sw_i) && sw_i is 8 or 16 or 32 or 64 && sw_i != val.w) {
                    // a stack argument: the parameter has the width of the store into the argument slot
                    long w = sw_i;
                    ptys.Add(ity(w, on(pt) && pt![0] == "i" && pt[1] == w ? pt[2] : _arg_sign(val)));
                    continue;
                }
                if (kind == "x") {
                    long w = val.t == "f" ? val.w : on(pt) && pt![0] == "f" ? (long)pt[1] : 32;
                    ptys.Add(fty(w));
                } else if (val.t == "f") ptys.Add(fty(val.w));
                else if (val.t == "v") ptys.Add(V128);
                else {
                    var s = on(pt) && pt![0] == "i" && pt[1] == val.w ? pt[2] : _arg_sign(val);
                    ptys.Add(ity(val.w, s));
                }
            }
            var rty = _call_ret_ty(c);
            if (tgt is not long at) return new() { name = null, ret = rty, @params = ptys };
            var d = callees.Get(at);
            if (d is null || d.addr_only) d = callees[at] = new() { name = Fmt.F("FUN_%x", at), ret = rty, @params = ptys, noreturn = false };
            else {
                // one declaration for every call site: the widest reading wins, constants adapt
                foreach (var (i, t) in enumerate(ptys)) {
                    if (i >= d.@params.Count) d.@params.Add(t);
                    else if (d.@params[i] != t) {
                        var o = d.@params[i];
                        if (o[0] == "i" && t[0] == "i" && t[1] > o[1] && args[i][0].As<V>()!.op != "const") d.@params[i] = t;
                    }
                }
                if (d.ret is null && rty is not null) d.ret = rty;
            }
            return d;
        }

        // rcemit.py:1262
        public Val _arg_sign(V val) {
            var c = core(val);
            if (vty.Get(c.id) is Tup t && t[0] == "i") return t[2];
            return true;
        }

        // rcemit.py:1268
        public Tup? _call_ret_ty(V c) {
            foreach (string which in new[] { "rax", "xmm0" })
                foreach (var u in _users.Get(c.id) ?? [])
                    if (u.op == "ret" && u.x == which && live.Has(u.id)) {
                        if (u.t == "f") return fty(u.w);
                        if (u.t == "v") return V128;
                        var sig = c.call.sig;
                        var rt = sig?.ret;
                        Val s = on(rt) && rt![0] == "i" && rt[1] == u.w ? rt[2] : sign_of(u);
                        return ity(u.w, s);
                    }
            return null;
        }

        // rcemit.py:1282
        public E call_text(V c) {
            var d = callee(c);
            var args = c.call.args!;
            Lst<string> texts = [];
            foreach (var (i, q) in enumerate(args)) {
                var val = q[0].As<V>()!;
                var want = i < d.@params.Count ? d.@params[i] : null;
                var t = ex(val, sign(want), true);
                if (on(want) && want![0] != t.ty[0]) throw new Unsupported("argument kind mismatch (float / integer)");
                if (on(want) && want![0] == "f" && t.ty[1] != want[1]) t = cast(t, want);
                if (on(want) && want![0] == "i" && t.ty[1] > want[1]) t = cast(t, want);
                texts.Add(t.s);
            }
            var rty = d.ret;
            if (d.name is null) {
                var fv = ex(c.a[0]);
                fv = _w(fv, 64);
                string proto = Fmt.F("%s (*)(%s)", on(rty) ? tname(rty!) : "void", ", ".Join(d.@params.Select(tname)));
                return (Fmt.F("((%s)%s)(%s)", proto, P(fv, 1), ", ".Join(texts)), on(rty) ? rty! : ity(64, true), 0);
            }
            return (Fmt.F("%s(%s)", d.name, ", ".Join(texts)), on(rty) ? rty! : ity(64, true), 0);
        }

        // rcemit.py:1304
        public E ilock_text(V v) {
            need_intrin = true;
            string k = (string)v.x;
            long w = v.w;
            if (!(w is 32 or 64)) throw new Unsupported(Fmt.F("interlocked operation on %d bits", w));
            string sfx = w == 64 ? "64" : "";
            string pt = w == 64 ? "__int64" : "long";
            var ty = ity(w, true);
            string ptr = Fmt.F("(%s *)%s", pt, _ptr_of(v.a[0]));
            if (k == "inc") return (Fmt.F("_InterlockedIncrement%s(%s)", sfx, ptr), ty, 0);
            if (k == "dec") return (Fmt.F("_InterlockedDecrement%s(%s)", sfx, ptr), ty, 0);
            if (k == "xadd") {
                var a = ex(v.a[1], true, true);
                return (Fmt.F("_InterlockedExchangeAdd%s(%s, %s)", sfx, ptr, a.s), ty, 0);
            }
            if (k == "xchg") {
                var a = ex(v.a[1], true, true);
                return (Fmt.F("_InterlockedExchange%s(%s, %s)", sfx, ptr, a.s), ty, 0);
            }
            if (k == "cmpxchg") {
                var a = ex(v.a[1], true, true); var b = ex(v.a[2], true, true);
                return (Fmt.F("_InterlockedCompareExchange%s(%s, %s, %s)", sfx, ptr, a.s, b.s), ty, 0);
            }
            if (k is "or" or "and" or "xor") {
                var a = ex(v.a[1], true, true);
                return (Fmt.F("_Interlocked%s%s(%s, %s)", k.Capitalize(), sfx, ptr, a.s), ty, 0);
            }
            if (k is "add" or "sub") {
                var a = ex(v.a[1], true, true);
                if (k == "sub") a = (Fmt.F("-%s", P(a, 1)), a.ty, 1);
                return (Fmt.F("_InterlockedExchangeAdd%s(%s, %s)", sfx, ptr, a.s), ty, 0);
            }
            if (k is "bts" or "btr") return (Fmt.F("_interlockedbittest%s%s(%s, %d)", k == "bts" ? "andset" : "andreset", sfx, ptr, v.a[1].x), ity(8, false), 0);
            throw new Unsupported(Fmt.F("lock %s", k));
        }

        /// <summary>pointer-typed text for an address node</summary>
        // rcemit.py:1340
        public string _ptr_of(V a) {
            E t;
            if (a.op == "ga") return Fmt.F("&%s", glob((long)a.x, null).name);
            if (a.op == "stk") return lptr((long)a.x);
            if (a.op == "ea") {
                var (hb, hi, sc, disp) = parts(a);
                var @base = hb ? core(a.a[0]) : null;
                if (@base is not null && @base.op is "ga" or "stk" && !vname.Has(@base.id)) {
                    t = lval(a, 8, "i");
                    return t.s.StartsWith("*(") ? Fmt.F("&%s", t.s.Cut(1)) : "&" + t.s;
                }
                return Fmt.F("(%s)", ea_int(a).s);
            }
            t = _w(ex(a), 64);
            return P(t, 0);
        }
    }
}
