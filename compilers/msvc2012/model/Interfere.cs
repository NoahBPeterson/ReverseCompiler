namespace model;

/// <summary>ItfBuildInterference 10052840: who may touch what. First part: pointers that are restrict by themselves, scopes, addresses taken, numbers of the variables (ch05.md 05.1 to 05.6)</summary>
public sealed partial class Interference(Mem m) {
    const long COPY = 0x510, CONVERT = 0x514, ARGUMENT = 0x50d, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, COMPARE = 0x53d, CALL = 0x545, INTRINSIC = 0x553, OPEN = 0x598, CLOSE = 0x599;
    readonly Tu none = m.tu(0);
    long T(long f) => m.T(f); void set(long f, long v) => m.w32(m.tls + f, v); long next(long f) { long n = m.T(f); m.w32(m.tls + f, n + 1); return n; }
    IEnumerable<Sy> live => m.symbols().Where(v => v.cls != 0x10);
    static long record(Sy v) => v.no ? 0 : v.m.u32(v.@base.p + 4); static long fe(Sy v) => v.m.u32(v.p + 4);
    static long cls(Sy v) => v.type >> 12 & 0x1f;
    static bool leaf(Tu o) => o.kind is 1 or 2; static bool zero(Tu o) => o.kind == 7 && o.val == 0;
    IEnumerable<Tu> code => m.list().Where(x => x.instr);
    Tu entry => m.list().First(x => x.kind == 0x17);

    // ---------------------------------------------------------------- records of the front end
    /// <summary>the function's own entry for a record of the front end: +8 symbol, +0xc alias number (of a function: bit 1, its summary may be read), +0x10 bit 0 not restrict</summary>
    long own(long f) { long at = m.tls + 0x858 + (m.u32(f + 0x28) & 0x3ff) * 4, e = m.u32(at); while (e != 0 && m.u32(e + 4) != f) e = m.u32(e); if (e == 0) { e = m.alloc(0x14); m.w32(e, m.u32(at)); m.w32(e + 4, f); m.w32(at, e); } return e; }
    /// <summary>SSGetPASIndex 100541b0</summary>
    long number(long f) => MdmOptimizeProlog.number(m, f); void number(long f, long n) => m.w32(own(f) + 0xc, n);
    long shape(long f) => m.u16(f + 0x3b) & 0x1f; long level(long f) => m.u32(f + 0x3b) >> 5 & 0xf; bool data(long f) => m.u8(f + 0x34) == 1; bool pointer(long f) => shape(f) is 3 or 4 or 0xc;
    /// <summary>FeSymIsReadOnly 10156290: by the section it stands in</summary>
    bool constant(long f) { long s = m.u32(f + 0xc); return s != 0 && (m.u32(s + 0x52) is var c && (c == 0 || (c & 0x80000000) == 0)) && m.u8(s + 0x4c) is 0 or 4 or 5 or 0x1b or 0x1f or 0x20 or 0x23; }
    /// <summary>SymMakeUserVar 100a8210: the symbol of a variable of the source, made when the function has none yet</summary>
    public Sy variable(long f) {
        long e = own(f); if (m.u32(e + 8) is var have && have != 0) return m.sy(have); long kind = m.u8(f + 0x34), L = level(f), size = kind == 4 ? m.u32(f + 0x44) : m.u32(f + 0x1c), k = shape(f);
        long c = kind switch { 1 => (m.u8(f + 0x3f) >> 1 & 7) switch { 1 => 4, 2 or 6 => L == 4 ? 8 : 7, 3 => 5, 4 or 7 => L is 1 or 2 ? 7 : L == 4 ? 8 : 9, 5 => (m.u32(f + 0x20) & 0x20) != 0 ? 7 : 5, _ => 0 }, 2 => 4, 3 => 0xb, 4 => 0xa, _ => 0 };
        var v = m.fresh(c); m.w32(e + 8, v.p); m.w32(v.p + 4, f); v.cls = c; v.@base = v; long n = size & 0xfff, type;
        if (kind == 3) { type = m.glob(0x103f33a4); size = 4; }
        else {
            v.align = (kind is 1 or 2 or 8 ? m.u8(f + 0x40) >> 4 : kind == 4 ? 3 : 0) + 1;
            type = k switch { 0 => m.glob(0x103e7378), 1 or 2 => n | k << 12, 3 or 0xb or 0xc => m.T(0xdca0) & 0x1f000 | n, 4 => m.T(0xdca4) & 0x1f000 | n, 5 or 0xa => n | 0x5000, 6 => 0x6000 | (size < 0x1000 ? n : 0), 7 => size == 0 ? m.glob(0x103e7394) : 0x6000 | (size < 0x1000 ? n : 0), 0xe => m.glob(0x103e7398), 0x11 => m.glob(0x103e7384), 0x12 => m.glob(0x103e7380), 0x13 => m.glob(0x103e737c), 0x14 => m.glob(0x103e7388), 0x15 => m.glob(0x103e7390), 0x16 => m.glob(0x103e738c), _ => throw new NotImplementedException($"SymMakeUserVar: type {k:x}") };
        }
        v.type = type; v.size = size; v.bb = v.bb & 0xef | (kind == 1 ? m.u8(f + 0x42) >> 1 & 0x10 : 0); if (k == 0xc) m.w8(v.p + 0x31, m.u8(v.p + 0x31) | 1);
        if (c is 7 or 8) { if (constant(f)) v.bb |= 0x80; else m.put(m.T(0x11534) + 0x48 is var at ? m.u32(at) : 0, v.id); }
        if (kind == 1 && k is 3 or 0xc or 4 && kind == 1) { v.ba |= 8; v.bb |= 0x20; } return v;
    }

    // ---------------------------------------------------------------- pointers that are restrict without the word (05.2)
    /// <summary>SSGetIsWpaNoRestrict 1010e5e0, SSSetIsWpaNoRestrict 100ceb40</summary>
    bool shared(long f) => (m.u8(f + 0x40) >> 2 & 1) != 0 || T(0x6ec) != 0 && (m.u8(own(f) + 0x10) & 1) != 0;
    void share(Sy v) { long f = record(v); if (f == 0 || !data(f)) return; if (T(0x6ec) == 0) m.w8(f + 0x40, m.u8(f + 0x40) | 4); else { long e = own(f); m.w8(e + 0x10, m.u8(e + 0x10) | 1); } }
    /// <summary>WpaSymCanBeRestrict 1010e0e0</summary>
    bool can(Sy v) => T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0 && record(v) is var f && f != 0 && (v.bb & 0x20) != 0 && (v.b9 & 4) == 0 && v.@base.part.no && data(f) && level(f) != 2 && (m.u32(f + 0x20) & 0x2080) == 0 && v.cls is 3 or 4 or 5 or 6;
    bool can(Tu o) => o.kind == 2 && can(o.sym);
    /// <summary>WpaSymIsRestrict 1010e1a0, WpaSymIsUserRestrict 1010dab0</summary>
    bool alone(Sy v) => can(v) && !shared(record(v)); bool word(Sy v) => v.@base is var b && fe(b) is var f && f != 0 && (b.bb & 0x20) != 0 && data(f) && (m.u8(f + 0x3f) & 1) != 0; bool restricted(Sy v) => word(v) || alone(v);
    static long times(Sy v) => v.m.u8(v.p + 0x44);
    /// <summary>WpaBUFindDef 10101e30, WpaBUFindUse 1010e740: through copies</summary>
    Tu origin(Tu o) { if (!leaf(o)) return none; var d = o.sym.def; if (d.no) { if (o.sym.cls != 3 || (times(o.sym) & 2) != 0) return none; d = m.tu(m.u32(o.sym.p + 0x38)); } if (!d.no && d.op == COPY && origin(d.src) is { no: false } e) d = e; return d; }
    Tu reader(Tu o, out Tu by) {
        by = none; if (!leaf(o)) return none; Tu u; if (o.sym.def.no) { if (o.sym.cls != 3 || (times(o.sym) & 1) != 0) return none; u = m.tu(m.u32(o.sym.p + 0x3c)); if (u.no) return none; by = u.srcs().FirstOrDefault(s => s.kind == 2 && s.sym == o.sym, none); } else u = o.sym.def.user(out by);
        if (!u.no && u.op == COPY && reader(u.dst, out var b) is { no: false } w) { by = b; u = w; } return u;
    }
    /// <summary>WpaTupIsRestrictCall 10103640</summary>
    bool brings(Tu x) => x.kind == 0x12 && x.op == INTRINSIC && m.u16(x.p + 0x48) == 0xd8 || x.kind == 0xe && x.callee() is var f && f != 0 && m.u8(f + 0x34) == 4 && ((m.u32(f + 0x20) & 0x4000000) != 0 || known(f) && (m.u8(sum(f) + 0x3a) & 0x40) != 0);
    /// <summary>the body was compiled before; its summary (call-graph node + 0x50), CanReadRealValue 1010ae90</summary>
    bool known(long f) => (m.u32(f + 0x3b) & 0x8000) != 0 && sum(f) != 0 && T(0xdd00) == 0 && (T(0x6ec) == 0 || (m.u8(own(f) + 0xc) & 2) != 0); long sum(long f) => m.u32(f + 0x58) is var n && n != 0 ? n + 0x50 : 0;
    /// <summary>WpaBUInstrHasNoAlivePtrResults 101acad0</summary>
    bool lifeless(Tu x) => x.dsts().All(d => leaf(d) && d.sym.cls == 3 && ((d.sym.bb & 0x20) == 0 || reader(d, out _).no));
    bool gentle(Tu x, long at) => x.kind == 0x12 && m.u16(x.p + 0x48) switch { 0xa5 or 0xa7 or 0xaa or 0x34d or 0x34f => true, 0xa3 or 0xa4 or 0xa6 or 0xac or 0xad or 0x34b or 0x34c or 0x34e or 0x35b => at != 1 || lifeless(x), _ => false };
    /// <summary>WpaGetActualParamPos 100cf8e0</summary>
    long place(Tu x, Tu by) { long n = 0; foreach (var s in x.srcs().Skip(x.kind == 0xe ? 1 : 0)) { if (leaf(s) && !s.sym.def.no && s.sym.def.op is ARGUMENT or 0x524) n++; if (s == by) return n; } return 0; }
    /// <summary>WpaBUOpargIsRestrict 100cf640</summary>
    bool harmless(Tu a) { if (!leaf(a.dst) || a.dst.sym.def.no) return false; var x = a.user(out var by); if (x.no) return false; return gentle(x, place(x, by)) || x.kind == 0xe && x.callee() is var f && f != 0 && m.u8(f + 0x34) == 4 && (m.u32(f + 0x20) & 0x8000000) != 0 && lifeless(x); }
    /// <summary>WpaBUTupUsedInRestrictSafeContextOnly 1010e6a0</summary>
    bool safe(Tu x) { bool sum = false; while (true) { if (x.op == COMPARE) return true; var d = x.dst; if (d.no || !d.next.no) return false; var u = reader(d, out var by); if (u.no) return false; if ((by.fl & 0x80) != 0) return true; if (u.op == ARGUMENT) return !sum && harmless(u); if (u.op is not (ADD or SUB)) return u.op == COMPARE; sum = true; x = u; } }
    /// <summary>WpaBUSetNotRestrictAddrExprChain 10101b60</summary>
    void chain(Tu o) { if (o.no) return; if (can(o) && (o.fl & 0x100) == 0) { share(o.sym); return; } var d = origin(o); if (!d.no && d.op is ADD or SUB && !d.no) { chain(d.src); chain(d.src.next); } }
    /// <summary>WpaBottomUpLocalProcessFunc 1010daf0</summary>
    void lone() {
        foreach (var v in live.ToList()) { foreach (long f in new[] { 0x38L, 0x3c, 0x40 }) m.w32(v.p + f, 0); m.w8(v.p + 0x44, m.u8(v.p + 0x44) & 0xfc); long r = record(v); if (r != 0 && data(r) && !can(v)) share(v); }
        void note(Sy v, long at, long bit, Tu x) { if ((times(v) & bit) != 0) return; if (m.u32(v.p + at) == 0) m.w32(v.p + at, x.p); else { m.w32(v.p + at, 0); m.w8(v.p + 0x44, times(v) | bit); } }
        foreach (var x in code.SelectMany(flat)) { if (x.op == 0x555) throw new NotImplementedException($"alias sets: {x.op:x}"); foreach (var d in x.dsts()) if (d.kind == 2 && d.sym.cls == 3) note(d.sym, 0x38, 1, x); foreach (var s in x.srcs()) if (s.kind == 2 && s.sym.cls == 3) note(s.sym, 0x3c, 2, x); }
        long hidden = m.u32(m.func + 4); foreach (var a in parameters()) if (record(a.sym) is var f && f != 0 && f != hidden && !returned(f)) share(a.sym);
        foreach (var x in code) {
            if (x.op == 0x579) { m.hit("exceptions: restrict in a destructor"); foreach (var t in flat(x)) { foreach (var o in t.dsts().Concat(t.srcs())) if (can(o)) share(o.sym); foreach (var o in t.srcs().Concat(t.dsts())) if (o.kind == 6 && (o.fl & 0x100) != 0) chain(o.@base); } continue; }
            if (x.op == COPY) { var d = x.dst; if (can(d) && ((d.fl & 0x100) != 0 || !zero(x.src) && !(origin(x.src) is { no: false, kind: 0xe } o && brings(o)))) share(d.sym); }
            else foreach (var d in x.dsts()) if ((d.fl & 0x20000) == 0 && can(d)) share(d.sym);
            foreach (var o in x.srcs().Concat(x.dsts())) if (o.kind == 6 && (o.fl & 0x100) != 0) chain(o.@base);
            switch (x.op) {
                case ARGUMENT: if (can(x.src) && ((x.src.fl & 0x100) != 0 || !harmless(x))) share(x.src.sym); break;
                case 0x528: { var v = x.src; if (v.no) break; if (origin(v) is { no: false } d) v = d; if (can(v) && ((v.fl & 0x100) != 0 || v.sym.cls != 4 && record(v.sym) != hidden && !returned(record(v.sym)))) share(v.sym); break; }
                case COMPARE: break;
                default: { bool? ok = null; foreach (var s in x.srcs()) if ((s.fl & 0x20000) == 0 && can(s)) { if ((s.fl & 0x100) != 0) share(s.sym); else if ((s.fl & 0x80) == 0 && !(ok ??= safe(x))) share(s.sym); } break; }
            }
        }
    }
    /// <summary>WpaSymIsHiddenParam 10197720: the made parameter for a returned struct, by its name</summary>
    bool returned(long f) => m.u32(f + 4) is var n && n != 0 && m.text(n).Contains("$ReturnUdt");
    IEnumerable<Tu> parameters() { for (long p = m.u32(entry.p + 0x2c); p != 0; p = m.u32(p + 4)) yield return m.tu(p); }

    // ---------------------------------------------------------------- scopes (05.3)
    Tu mark(long op, Tu before) { var x = m.make(0x16, op, 0); x.line = m.line; x.before(before); return x; }
    /// <summary>ItfRepairScopes 10099610 with ItfRepairOneScope 1017a100: a local used outside the scope that lists it belongs to the function</summary>
    void scopes() {
        foreach (var v in live) m.w32(v.p + 0x38, 0); set(0xece8, 0); var closed = new HashSet<long>(); var a = mark(OPEN, entry.next); var b = mark(CLOSE, m.list().Last()); long list(Tu x) => m.u32(x.p + 0x28);
        one(a); if (list(a) == 0) { a.remove(); b.remove(); }
        Tu one(Tu s) {
            long before = 0; for (long l = list(s), n; l != 0; l = n) {
                n = m.u32(l); var v = m.sy(m.u32(own(m.u32(l + 4)) + 8)); if (v.no) { before = l; continue; } v = v.@base; long o = m.u32(v.p + 0x38); if (o == 0) { m.w32(v.p + 0x38, s.p); before = l; continue; }
                if (closed.Contains(o)) { m.w32(v.p + 0x38, a.p); o = a.p; } long c = m.alloc(8); m.w32(c + 4, m.u32(l + 4)); m.w32(c, m.u32(o + 0x28)); m.w32(o + 0x28, c); if (before != 0) m.w32(before, n); else m.w32(s.p + 0x28, n);
            }
            for (var t = s.next; !t.no;) {
                if (t.op == OPEN) { t = one(t); continue; }
                if (t.op == CLOSE) { m.w32(t.p + 0x28, list(s)); closed.Add(s.p); return t.next; }
                if (t.instr) foreach (var o in t.dsts().Where(o => o.kind == 2).Concat(t.srcs().Where(o => o.kind is 2 or 3))) { var v = o.sym.@base; if (v.cls == 4 && fe(v) != 0 && m.u32(v.p + 0x38) == 0) m.w32(v.p + 0x38, s.p); }
                t = t.next;
            }
            return none;
        }
    }
    /// <summary>ItfInlineAssumptions 10052570, ItfOutlineAssumptions 100525e0: the expression of an `__assume` stands in the list as long as the numbers are made</summary>
    void assumptions(bool into) {
        foreach (var x in m.list().Where(x => x.op == 0x58d).ToList()) {
            if (into) { var tail = m.tu(m.u32(x.p + 0x3c)); while (!tail.no && !tail.next.no) tail = tail.next; while (!tail.no && tail.op != 0x58e) tail = tail.prev; var y = m.make(0x14, 0x58d, m.glob(0x103e7a9c)); y.bd |= 1; y.line = m.line; y.before(x); m.moveTree(tail, x); }
            else if (m.u32(x.p + 0x3c) is var inner && inner == 0) x.remove();
            else { var last = m.tu(inner); while (!last.next.no) last = last.next; var end = m.make(0x14, 0x4f6, 0); var tree = x.prev; m.w32(last.p + 4, end.p); m.w32(end.p + 0x18, last.p); m.moveTree(tree, end); m.w32(m.u32(end.p + 0x18) + 4, 0); }
        }
    }

    // ---------------------------------------------------------------- addresses taken (05.4)
    void take(Sy v) { if ((v.b9 & 2) == 0) for (var p = v.@base; !p.no; p = p.part) p.b9 |= 2; }
    IEnumerable<Sy> chained(long f) { for (long n = T(f); n != 0; n = m.u32(n)) yield return m.sy(m.u32(n + 4)); }
    void add(long f, Sy v) { long n = m.alloc(8); m.w32(n, T(f)); m.w32(n + 4, v.p); set(f, n); }
    /// <summary>ComputeAddressTaken 1010be60: 1 + the number of scopes with variables</summary>
    long taken() {
        long scopes = 1, calls = 0, globals = 0, count = 0; set(0xebe4, 0); set(0xebe8, 0);
        if (T(0x108c0) != 0) { var a = mark(OPEN, entry.next); var b = mark(CLOSE, m.list().Last(x => x.kind == 0x18)); m.w32(a.p + 0x28, T(0x108c0)); m.w32(b.p + 0x28, T(0x108c0)); set(0x108c0, 0); }
        if ((m.u32(m.func + 0xe4) & 0x20) == 0) set(0xec18, m.emptySet(0));
        foreach (var x in m.list().ToList()) {
            if (!x.instr) { if (x.op == OPEN && m.u32(x.p + 0x28) != 0) scopes++; if (x.kind == 0x17) foreach (var a in parameters()) if (a.cls is 6 or 7) { take(a.sym.@base); a.sym.@base.b9 |= 4; } continue; }
            count++; m.w8(x.p + 0x24, 0); m.w8(x.p + 0x25, 0); if (x.op == COMPARE) continue; if (x.op == CALL) calls++; if (x.op == 0x555) throw new NotImplementedException($"alias sets: {x.op:x}"); if (x.op is 0x56d or 0x579 or 0x57d) { guards(x); continue; }
            foreach (var d in x.dsts()) if (d.kind == 2 && restricted(d.sym)) kept(d.sym);
            foreach (var s in x.srcs().ToList()) {
                if (s.kind == 3) {
                    if (x.op == ADD && s == x.src && s.next.kind == 7 && leaf(x.dst) && !x.dst.sym.def.no && unchecked((int)s.next.val) >= 0 && (s.sym.ba & 0x40) == 0 && x.user(out var by) is { no: false } u && (by.fl & 0x80) != 0 && u.srcs().Concat(u.dsts()).FirstOrDefault(o => o.kind is 5 or 6 && (at(o.@base, by) || at(o.index, by)), none) is { no: false, kind: 6 } o) {
                        m.hit("address: a piece of the variable"); var p = m.part(s.sym, unchecked((int)s.next.val), o.type, o.size); var n = m.make(2, m.reads(s.sym), o.type); n.sym = p; n.fl |= o.fl & 0x100; if (u.dsts().Contains(o)) u.replaceDst(o, n); else u.replace(o, n); x.remove(); break;
                    }
                    if (x.op == ARGUMENT && leaf(x.dst) && !x.dst.sym.def.no && s.sym.cls is 3 or 4 or 5 or 6 && x.op == ARGUMENT && x.user() is { no: false, kind: 0x12 } w && m.u16(w.p + 0x48) is 0x7a6 or 0x7a7) {
                        m.hit("address: the variable a 128 bit exchange compares with"); if (!w.dsts().Any(o => o.kind is 1 or 2 && o.sym.@base == s.sym.@base && (o.sym == s.sym || o.sym.off < s.sym.off + s.sym.size && s.sym.off < o.sym.off + o.sym.size))) { var n = m.make(2, 0x4fc, s.sym.type); n.sym = s.sym; w.appendDst(n); } continue;  // 102a5a65: one more target of the instruction, its address does not count as taken
                    }
                    take(s.sym);
                } else if (s.kind == 2) {
                    if (restricted(s.sym)) kept(s.sym); else if (fresh(s.sym)) { add(0xebe4, s.sym); globals++; }
                }
            }
        }
        if (calls * globals * 2 > 100000) { m.hit("address: too many globals"); set(0xebe4, 0); } if (count > 10000) { set(0xec70, 1); return 1; } return scopes;
        static bool at(Tu a, Tu b) => !a.no && leaf(a) && a.sym == b.sym; void kept(Sy v) { long f = fe(v); if (f == 0 || chained(0xebe8).All(z => fe(z) != f)) add(0xebe8, v); }
        bool fresh(Sy v) => v.cls is 7 or 8 && cls(v.@base) is not (6 or 7) && fe(v) is var f && f != 0 && pointer(f) && v.@base.part.no && (v.b9 & 6) == 0 && (m.u32(f + 0x20) & 0x2000) == 0 && chained(0xebe4).All(z => fe(z) != f);
    }

    // ---------------------------------------------------------------- pointers in globals and restrict pointers get artificial definitions (05.4.7, 05.4.8)
    Tu inserted(Sy v, Tu call, bool def) {
        var a = m.ea(6, 0x504, v.type, m.sy(0), none, none, 0, 1); var g = m.make(2, 0x4fd, v.type); g.sym = v; var x = def ? m.ins(COPY, v.type, g, call.next, a) : m.ins(COPY, v.type, a, call, g);
        m.w8(x.p + (def ? 0x25 : 0x24), 1); long n = m.alloc(8); m.w32(n, T(0xec80)); m.w32(n + 4, x.p); set(0xec80, n); return x;
    }
    /// <summary>SsrTreeFindSymInTree</summary>
    bool inTree(long tree, long f) => within(tree, f);
    void dummies() {
        if (T(0xebe4) == 0) return;
        foreach (var x in code.Where(x => x.kind == 0xe).ToList()) {
            long f = x.callee(); bool sure = f != 0 && f != m.u32(m.func) && m.u8(f + 0x34) == 4 && (m.u32(f + 0x3b) & 0x8000) != 0 && T(0xdd00) == 0; if (!sure && f != 0 && m.u8(f + 0x34) == 4 && (m.u32(f + 0x20) & 0x8000000) != 0) continue;
            long read = sure && !bit(f, 0x39, 2) ? m.u32(sum(f) + 4) : 0, written = sure && !bit(f, 0x39, 1) ? m.u32(sum(f)) : 0;
            foreach (var g in chained(0xebe4).ToList()) { if (written != 0 && !inTree(written, fe(g))) { if (read == 0 || inTree(read, fe(g))) inserted(g, x, false); continue; } inserted(g, x, false); inserted(g, x, true); }
        }
    }
    /// <summary>a mark of the callee's summary; false when it may not be read</summary>
    bool bit(long f, long at, long mask) => known(f) && (m.u8(sum(f) + at) & mask) != 0;

    // ---------------------------------------------------------------- numbers of the variables (05.5)
    long block(long c) { long s = m.alloc(0x64); m.w8(s + 8, c); return s; }
    /// <summary>AddToPas 10070c00: in front, not twice, no labels</summary>
    void member(long at, Sy v) { if (v.cls is 0xa or 0xb) return; for (long n = m.u32(at); n != 0; n = m.u32(n)) if (m.u32(n + 4) == v.p) return; long e = m.alloc(8); m.w32(e, m.u32(at)); m.w32(e + 4, v.p); m.w32(at, e); }
    void member(long f, Sy v, bool _) => member(T(f) + 0x38, v);
    /// <summary>ItfSetSymNum 100714a0</summary>
    void known(Sy v, long n) { m.w32(v.p + 0x3c, n); for (long e = T(0xecec); e != 0; e = m.u32(e)) if (m.u32(e + 4) == v.p) { m.w32(e + 8, n); return; } long k = m.alloc(0xc); m.w32(k + 4, v.p); m.w32(k + 8, n); m.w32(k, T(0xecec)); set(0xecec, k); }
    /// <summary>AllocateSymAliasInfoStructs 1006f7d0: the first number of a definition that is no entry definition</summary>
    long numbers() {
        long shared = 0, single = 0, d = 1; bool huge = T(0xec70) != 0; foreach (long f in new[] { 0xec30L, 0xec34, 0xec38, 0xec44 }) set(f, block(0xc)); set(0xec14, m.emptySet(0)); foreach (long g in new[] { 0x103e7a94L, 0x103e7a98 }) variable(m.glob(g));
        set(0xec50, 1); set(0xecec, 0); set(0xecd8, 0); set(0xecdc, m.emptySet(0)); set(0xece4, 0);
        void both(Sy v) { number(fe(v), next(0xec48)); known(v, next(0xec50)); } void nameless(Sy v) { if (shared == 0) { shared = next(0xec48); single = next(0xec50); } number(fe(v), shared); known(v, single); } void kinds(Sy v) { if ((v.bb & 0x20) != 0) m.put(T(0xec08), number(fe(v))); else if (cls(v) == 5) m.put(T(0xec04), number(fe(v))); }
        void track(Sy v) { v.b9 |= 8; long i = m.alloc(0x14), s = m.emptySet(0); m.w32(v.p + 0x38, i); m.w32(i, s); m.put(s, d); m.w32(i + 4, d); if ((v.bb & 0x20) != 0) m.put(T(0xec8c), d); d++; }
        foreach (var v in live.ToList()) {
            m.w32(v.p + 0x3c, 0); bool top = v.@base == v; long c = v.cls, f = fe(v);
            if ((v.b9 & 2) != 0) {
                m.w32(v.p + 0x38, 0); if (!top || c is 0xa or 0xb) continue; m.put(T(0xec14), v.id); if (m.u32(f + 4) != 0 || c is 4 or 5) both(v); else nameless(v); member(0xec38, v, true); if (c == 5) member(0xec44, v, true); else if (c is 7 or 8) member(f != 0 && (m.u32(f + 0x20) & 0x2000) == 0 ? 0xec34 : 0xec30, v, true);
            } else if (c is 4 or 5 || c == 3 && v.def.no) { if (c != 3 && top) { both(v); kinds(v); } if (!huge) track(v); else m.w32(v.p + 0x38, 0); }
            else {
                m.w32(v.p + 0x38, 0); if (!top || c is not (7 or 8)) continue;
                if ((v.b9 & 4) == 0) { if (f != 0 && (m.u32(f + 0x20) & 0x2000) == 0) member(0xec34, v, true); else { member(0xec30, v, true); m.put(T(0xec14), v.id); } member(0xec38, v, true); }
                if (m.u32(f + 4) != 0) { both(v); kinds(v); } else nameless(v); if (!huge && (chained(0xebe4).Any(z => fe(z) == f) || chained(0xebe8).Any(z => fe(z) == f))) track(v);
            }
        }
        set(0xec54, T(0xec50)); return d;
    }

    // ---------------------------------------------------------------- the beginning of the pass
    long first, scopesOpen;
    public void begin() {
        lone(); foreach (var v in live) { v.b9 &= ~8L; v.ba &= ~2L; } if (m.u32(m.u32(m.func) + 0xb2) is var o && o != 0 && m.u32(o + 4) != 0) throw new NotImplementedException("alias sets: a piece of a function"); scopes(); set(0xebcc, 0); assumptions(true);
        foreach (long f in new[] { 0xec70L, 0xebe0, 0xec74, 0xecec }) set(f, 0); bool jumps = (m.u32(m.func + 0xe4) & 0x800) != 0; set(0xece0, jumps ? 0 : 1);
        scopesOpen = taken(); set(0xec48, 3 * scopesOpen + 7); set(0xec4c, 3 * scopesOpen + 6); foreach (long f in new[] { 0xec04L, 0xec08, 0xec8c, 0xecf0 }) set(f, m.emptySet(0));
        if (jumps) returns();
        set(0xec3c, next(0xec48)); set(0xec40, next(0xec48)); set(0xec68, T(0xec48)); dummies(); first = numbers(); if (T(0xec70) != 0) throw new NotImplementedException("alias sets: a huge function"); set(0xec2c, T(0xec48));
    }
}

/// <summary>the first part alone, up to EnumerateDefinitions 10052430</summary>
public static class InterferenceBegin {
    public const long at = 0x10052840; public const string until = "EnumerateDefinitions"; public const bool chain = true;
    public static void run(Mem m) => new Interference(m).begin();
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long f in new[] { 0xec70L, 0xec74, 0xece0, 0xec48, 0xec4c, 0xec3c, 0xec40, 0xec68, 0xec2c, 0xec50, 0xec54 }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f):x}, real {b.T(f):x}";
        foreach (long f in new[] { 0xec04L, 0xec08, 0xec8c, 0xec14 }) if (!a.members(a.T(f)).SequenceEqual(b.members(b.T(f)))) yield return $"set T+{f:x}: model {string.Join(" ", a.members(a.T(f)))}, real {string.Join(" ", b.members(b.T(f)))}";
        static string list(Mem m, long at) { var L = new List<long>(); for (long n = m.u32(at); n != 0; n = m.u32(n)) L.Add(m.sy(m.u32(n + 4)).id); return string.Join(" ", L); }
        foreach (long f in new[] { 0xec30L, 0xec34, 0xec38, 0xec44 }) if (list(a, a.T(f) + 0x38) is var x && list(b, b.T(f) + 0x38) is var y && x != y) yield return $"members T+{f:x}: model {x}, real {y}";
        foreach (long f in new[] { 0xebe4L, 0xebe8 }) if (list(a, a.tls + f) is var x && list(b, b.tls + f) is var y && x != y) yield return $"list T+{f:x}: model {x}, real {y}";
        var A = a.symbols().ToList(); var B = b.symbols().ToList(); if (A.Count != B.Count) { yield return $"symbols: model {A.Count}, real {B.Count}"; yield break; }
        foreach (var (p, q) in A.Zip(B)) {
            if (p.cls == 0x10 && q.cls == 0x10) continue; string at = $"symbol {q.id} (class {q.cls:x})"; if (p.type != q.type || p.cls != q.cls || p.size != q.size || p.off != q.off || p.align != q.align) yield return $"{at}: another shape, model {p.type:x} {p.cls} {p.size} {p.off} {p.align}, real {q.type:x} {q.cls} {q.size} {q.off} {q.align}";
            if (p.b9 != q.b9 || p.ba != q.ba || p.bb != q.bb) yield return $"{at}: flags model {p.b9:x} {p.ba:x} {p.bb:x}, real {q.b9:x} {q.ba:x} {q.bb:x}"; if (a.u32(p.p + 0x3c) != b.u32(q.p + 0x3c)) yield return $"{at}: number model {a.u32(p.p + 0x3c)}, real {b.u32(q.p + 0x3c)}";
            long f = a.u32(p.p + 4), g = b.u32(q.p + 4); if (f != 0 && g != 0 && p.cls is not (0xa or 0xb) && MdmOptimizeProlog.number(a, f) != MdmOptimizeProlog.number(b, g)) yield return $"{at}: alias number model {MdmOptimizeProlog.number(a, f)}, real {MdmOptimizeProlog.number(b, g)}";
            if ((q.b9 & 8) != 0 && (p.b9 & 8) != 0 && a.u32(a.u32(p.p + 0x38) + 4) != b.u32(b.u32(q.p + 0x38) + 4)) yield return $"{at}: entry definition model {a.u32(a.u32(p.p + 0x38) + 4)}, real {b.u32(b.u32(q.p + 0x38) + 4)}";
        }
    }
}
