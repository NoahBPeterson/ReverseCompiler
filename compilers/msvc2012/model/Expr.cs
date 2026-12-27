namespace model;

/// <summary>the expression optimizer: OptExpr 100a76a0 and everything it calls. An instruction whose value goes somewhere (its root) is taken out of the list together with all the instructions that make its operands, as long as each of them has one
/// reader (a definition link) and no effect of its own. The tree is brought into one form (`a - b` is `a + -b`, chains of the same commutative operation are one node), rewritten until nothing changes, put into order and written back into the list</summary>
public sealed partial class Expr(Mem m) {
    const long PAREN = 0x517, COPY = 0x510, CONVERT = 0x514, NOT = 0x515, NEG = 0x516, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, SHL = 0x530, AND = 0x531, OR = 0x532, XOR = 0x533, DIV = 0x534, MOD = 0x535, SHR = 0x537, COMPARE = 0x53d, NONE = 0x4f6;
    /// <summary>TLS+0xf6f4 who called (0 on SSA, 1 early, 2 the optimizer's own rounds), +0xf6f8 the round 1..3 inside a tree, +0xf6ec something changed, +0xf6e8 the branch, return .. that reads the root</summary>
    public long mode, round; public bool again; public Tu user = m.tu(0);
    readonly Tu none = m.tu(0);

    // ---------------------------------------------------------------- nodes
    static bool inter(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    static bool constant(Tu a) => a.kind is 7 or 8;
    static bool whole(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4;
    static bool real(long type) => (type >> 12 & 0x1f) is 5 or (0xc or 0xd) && ((type >> 12 & 0x1f) == 5 || (type & 0xfff) <= 16);
    static bool commutes(long op) => op is ADD or MUL or AND or OR or XOR or 0x53f or 0x540;                            // IsOpcodeCommutative 100a2a90
    public static bool signed(long op) => op is CONVERT or >= DIV and <= SHR or COMPARE or >= 0x541 and <= 0x544;                // IsOpcodeSignSensitive 1017c420
    long key(Tu a) => m.u32(a.p + 0x18); void key(Tu a, long v) => m.w32(a.p + 0x18, v);
    /// <summary>+0x24 of an instruction: 2 inside a tree, 1 a tree ends here</summary>
    long state(Tu x) => m.u8(x.p + 0x24); void state(Tu x, long v) => m.w8(x.p + 0x24, v);
    /// <summary>+0x38 bit 0: the bits above the type are lost anyway (no overflow to keep)</summary>
    bool loose(Tu x) => (m.u8(x.p + 0x38) & 1) != 0; void loose(Tu x, bool v) => m.w8(x.p + 0x38, m.u8(x.p + 0x38) & 0xfe | (v ? 1 : 0));
    /// <summary>FixIval 100ae740: a number cut to a type, with its sign for signed ones</summary>
    public static long fix(long type, long v) { int s = 64 - (int)(type & 0xfff) * 8; if (s <= 0 || s >= 64) return v; return (type >> 12 & 0x1f) is 2 or 4 ? unchecked((long)((ulong)(v << s) >> s)) : v << s >> s; }
    static long like(long type, long cls) => cls << 12 | type & 0xfff;
    static bool below(long a, long b) => unchecked((ulong)a < (ulong)b);
    long turns;
    /// <summary>the compiler's shifts of 64 bits, __allshl 10255a60, __aullshr 10255c40, __allshr 10255a80: they look at the low byte of the count only, and from 64 on nothing is left (or the sign)</summary>
    public static long left(long v, long n) { int c = (int)(n & 0xff); return c > 63 ? 0 : v << c; }
    public static long right(long v, long n) { int c = (int)(n & 0xff); return c > 63 ? 0 : unchecked((long)((ulong)v >> c)); }
    public static long sar(long v, long n) => v >> (int)Math.Min(n & 0xff, 63);

    /// <summary>UnlinkSrc 100b8590</summary>
    void cut(Tu n, Tu a) { long f = n.p + 0x30; for (var x = m.tu(m.u32(f)); !x.no; f = x.p + 4, x = x.next) if (x == a) { m.w32(f, a.next.p); break; } a.next = none; if (a.leaf) a.fl &= ~0x40L; }
    /// <summary>ReplaceSrc 100db620, ReplaceAndUnlinkSrc 100da550</summary>
    Tu swap(Tu n, Tu old, Tu neu) {
        if (neu.leaf) neu = m.use(neu); long f = n.p + 0x30;
        for (var x = m.tu(m.u32(f)); !x.no; f = x.p + 4, x = x.next) if (x == old) { neu.next = old.next; m.w32(f, neu.p); break; }
        old.next = none; if (old.leaf) old.fl &= ~0x40L; return neu;
    }
    /// <summary>AppendSrc 100bebc0</summary>
    Tu append(Tu n, Tu a) {
        if (a.leaf) a = m.use(a); var l = none; foreach (var x in n.srcs()) { if (x.leaf && (x.fl & 0x80) != 0 || x.kind is 0xa or 0xb) break; l = x; }
        if (l.no) { a.next = n.src; n.src = a; } else { a.next = l.next; l.next = a; } return a;
    }
    /// <summary>InsertAfterLeaf 1004cd20; without `at` in front of all</summary>
    void behind(Tu n, Tu at, Tu a) { if (a.leaf) a = m.use(a); if (at.no) { a.next = n.src; n.src = a; } else { a.next = at.next; at.next = a; } }
    Tu before(Tu n, Tu a) { var l = none; foreach (var x in n.srcs()) { if (x == a) return l; l = x; } return none; }
    /// <summary>MakeTmpBinary 100bf6e0, MakeTmpUnary 100c0170, MakeTmpCompare 10163110 with DetachInstrMemRefRegs: a node inside a tree</summary>
    Tu node(long op, long type, params Tu[] src) { var s = m.temp(type); var r = m.reg(type, s); m.w32(r.p + 0x28, s.p); var x = m.make(0xc, op, type); x.bd = 1; x.dst = m.use(r); foreach (var a in src) append(x, a); x.line = m.line; s.def = x; state(x, 2); return x; }
    /// <summary>the temporary of a node that goes away</summary>
    void release(Tu x) { if (!x.dst.no) m.free(x.dst.sym.@base); }
    /// <summary>OptLiftSrc 100608d0: a node gives way to its only operand</summary>
    Tu lift(Tu x, Tu up) { var a = x.src; x.src = none; if (a.leaf) a.fl &= ~0x40L; a.next = none; release(x); if (!up.no) a = swap(up, x, a); return a; }
    /// <summary>OptInsertUnary 1004cc20, OptInsertConvert 1004cbb0: an operation around an operand. OptTupMakeTmpUnary 1004cc90 makes two temporaries, the first one is never used and never freed</summary>
    Tu around(long op, long type, Tu a, Tu up) { var l = none; if (!up.no) { l = before(up, a); cut(up, a); } m.temp(type); var x = node(op, type, a); if (!up.no) behind(up, l, x); return x; }
    Tu negate(Tu a, Tu up) => around(NEG, a.type, a, up);
    Tu convert(Tu a, Tu up, long type) => a.type == type ? a : around(CONVERT, type, a, up);

    // ---------------------------------------------------------------- equal trees, effects
    /// <summary>TupleType::IsCompatibleWith as CmpInstrs uses it: whole numbers of the same width, whatever their sign</summary>
    static bool alike(long a, long b) => a == b || (a & 0xfff) == (b & 0xfff) && (whole(a) && whole(b) || (a >> 12 & 0x1f) is 6 or 7 && (b >> 12 & 0x1f) is 6 or 7);
    /// <summary>CmpInstrs 100af070 with CmpLeafs 100a2480: the same tree? A conversion that changes only the sign does not count</summary>
    public bool same(Tu a, Tu b) {
        while (true) {
            if (a == b) return true; if (a.no || b.no) return false;
            if (a.op != b.op) { if (a.op == CONVERT && alike(a.type, a.src.type)) { a = a.src; continue; } if (b.op == CONVERT && alike(b.type, b.src.type)) { b = b.src; continue; } return false; }
            if (a.leaf != b.leaf) return false;
            if (!a.leaf) {
                if (a.type != b.type && (signed(a.op) || !alike(a.type, b.type))) return false;
                if (a.op == CONVERT && a.src.size < a.size && a.src.type != b.src.type) return false;
                bool joining = m.T(0xdd38) == 0; if (joining && a.kind == 0x14 && a.op is 0x56d or 0x56f or 0x571 or 0x57d or 0x57e or 0x586) return false;             // only while ways out are joined (FgReturnValueMerge): sets of places do not count
                Tu X(Tu o) { while (joining && !o.no && o.kind == 0xb) o = o.next; return o; }
                Tu x = X(a.dst), y = X(b.dst); for (; !x.no && !y.no; x = X(x.next), y = X(y.next)) if (inter(x) && inter(y) ? x.kind != y.kind || !alike(x.type, y.type) : !sameleaf(x, y)) return false; if (x.no != y.no) return false;
                for (x = X(a.src), y = X(b.src); !x.no && !y.no; x = X(x.next), y = X(y.next)) if (!same(x, y)) return false; if (x.no != y.no) return false;
                return a.kind switch {                                                                                 // what the kind of the instruction adds (the jump table at 100af4a4)
                    0xe => a.op is > 0 and < 0x4f5 && b.op is > 0 and < 0x4f5 || m.u8(a.p + 0x40) == m.u8(b.p + 0x40), 0x10 => m.u8(a.p + 0x3c) == m.u8(b.p + 0x3c),
                    0x11 => (a.cc & 0x1f) == (b.cc & 0x1f), 0x12 => m.u16(a.p + 0x48) == m.u16(b.p + 0x48), 0x15 => false, 0xc or 0xd or 0xf or 0x14 when a.op == 0x581 => m.u32(m.u32(a.p + 0x3c) + 8) == m.u32(m.u32(b.p + 0x3c) + 8) && m.u32(m.u32(a.p + 0x3c) + 0xc) == m.u32(m.u32(b.p + 0x3c) + 0xc), _ => true };
            }
            if (inter(a) && inter(b)) { a = a.sym.def; b = b.sym.def; continue; }
            return sameleaf(a, b);
        }
    }
    public bool sameleaf(Tu a, Tu b) => leaves(a, b, true);
    /// <summary>Tuple::CmpLeafs 100a2480 (`trees` = false: the registers of a memory operand are leaves too)</summary>
    public bool leaves(Tu a, Tu b, bool trees = false) {
        if (a == b) return true; if (a.no || b.no || a.kind != b.kind || !alike(a.type, b.type)) return false;
        switch (a.kind) {
            case 4: return m.u32(a.p + 0x24) == m.u32(b.p + 0x24);
            case 5 or 6: {
                bool reg(Tu x, Tu y) => x.no || y.no ? x.no && y.no : trees && inter(x) && inter(y) ? same(x.sym.def, y.sym.def) : leaves(x, y, trees);
                return a.op == b.op && fields(a, b) && reg(a.@base, b.@base) && reg(a.index, b.index);
            }
            case 7: return a.val == b.val;
            case 8: return fpm(3) ? value(a) == value(b) : m.i64(a.p + 0x24) == m.i64(b.p + 0x24);            // __FMexact_match 1018f4b0: the 8 bytes of the value
        }
        return samesym(a.sym, b.sym);
    }
    /// <summary>CmpMemRefFields 1017c0b0: during the global optimizer (TLS+0xdd3c, from GoptInitFunc 10187d50 to GoptTermFunc 1009b6a0) two reads of one place are the same only when they have the same alias number;
    /// behind it (TLS+0xdd40) the known alignment has to be the same</summary>
    bool fields(Tu a, Tu b) => fields(m, a, b); public static bool fields(Mem m, Tu a, Tu b) => a.disp == b.disp && ((a.fl ^ b.fl) >> 10 & 7) == 0 && a.scale == b.scale && (m.T(0xdd40) == 0 || m.u8(a.p + 0x3c) == m.u8(b.p + 0x3c)) && (m.T(0xdd3c) == 0 || a.aset == b.aset) && samesym(a.msym, b.msym);
    /// <summary>SymCmpSym 100a28c0 in normal code</summary>
    static bool samesym(Sy a, Sy b) => a == b || !a.no && !b.no && a.cls == b.cls && a.cls is not (1 or 3) && a.@base == b.@base && a.off == b.off && a.size == b.size;
    /// <summary>QuerySideEffectHelper 1005b660 for what may stand in a tree</summary>
    public bool effect(Tu x, bool all = true) {
        switch (x.kind) {
            case <= 4: return (x.fl & 0x2100) != 0;
            case 6: return (x.fl & 0x2100) != 0 || !x.@base.no && effect(x.@base, false) || !x.index.no && effect(x.index, false);
            case 5 or >= 7 and <= 0xb: return false;
            case 0xc or 0xd or 0x10: return x.kind == 0xc && x.op is 0x577 or 0x51b || all && (x.dsts().Any(a => effect(a, false) || a.kind == 2 && (a.sym.ba & 1) != 0) || x.srcs().Any(a => effect(a, false)));
            case 0x12: return (attrs(x) & 0x50) == 0;                                       // the code asks MscCanCSEIntrin and MscWantToCSEIntrin too: not modelled
            case 0x14: return x.op != 0x577 || (m.u8(x.p + 0x3c) & 1) == 0;
            default: return true;                                                          // calls: QueryCallSideEffect knows some without effect: not modelled
        }
    }
    /// <summary>SduTreeQuerySideEffect 100b9d20</summary>
    bool effects(Tu a) => a.leaf ? effect(a, false) || (inter(a) ? effects(a.sym.def) : a.kind == 6 && !a.@base.no && inter(a.@base) && effects(a.@base.sym.def)) : effect(a) || a.srcs().Any(effects);
    /// <summary>OptIsPureTree 101accd0, OptDupPureTree 101aed70</summary>
    bool pure(Tu a) {
        if (a.leaf) return inter(a) ? pure(a.sym.def) : a.kind is not (5 or 6) || a.@base.no || !inter(a.@base) || pure(a.@base.sym.def);
        return state(a) == 2 && !(a.dst.kind is 5 or 6 && (!a.dst.@base.no && inter(a.dst.@base) || !a.dst.index.no && inter(a.dst.index))) && a.srcs().All(pure);
    }
    /// <summary>Tuple::Copy 100dacf0 of a whole expression: every operand is copied, targets with their flags too, the temporaries stay the same ones; an instruction loses nothing but its sort key</summary>
    public Tu clone(Tu a) {
        if (a.leaf) return m.copy(a); var x = m.tu(m.alloc(0x60)); long n = m.sizeOf(a.kind); for (long i = 0; i < n; i += 4) m.w32(x.p + i, m.u32(a.p + i)); x.next = none; if (a.kind >= 0x16) { x.prev = none; return x; } key(x, 0);   // marks, blocks and labels: only the tuple itself
        Tu list(IEnumerable<Tu> of) { Tu head = none, last = none; foreach (var o in of) { var c = clone(o); if (c.leaf) c.fl |= 0x40; c.next = none; if (head.no) head = c; else last.next = c; last = c; } return head; }
        static bool register(Tu o) => o.leaf && (o.fl & 0x80) != 0;                               // the registers of an address come from the copied operand, not from the list
        x.src = list(a.srcs().Where((o, i) => i == 0 || !register(o))); x.dst = list(a.dsts()); if (a.srcs().Skip(1).Any(register)) foreach (var o in x.srcs().Concat(x.dsts()).ToList()) m.regsOf(x, o); return x;
    }
    /// <summary>OptDupPureTree 101aed70: a copy whose temporaries are all new, those behind a definition link with the expression that makes them</summary>
    Tu dup(Tu a) { var x = clone(a); rename(x); return x; }
    /// <summary>OptRenameTmpRegs 101aecf0: from the root to the leaves; OptRenameLeafTmpRegs 101aeda0: of a memory operand the index first, then the base</summary>
    void rename(Tu x) {
        if (x.kind is 5 or 6) { if (!x.index.no && inter(x.index)) renew(x.index); if (!x.@base.no && inter(x.@base)) renew(x.@base); } else if (x.leaf) { if (inter(x)) renew(x); }
        else {
            if (inter(x.dst)) { var s = m.temp(x.dst.type); var r = m.reg(x.dst.type, s); m.w32(r.p + 0x28, s.p); r = m.use(r); r.next = x.dst.next; x.dst = r; s.def = x; }
            foreach (var o in x.srcs()) rename(o);
        }
    }
    void renew(Tu a) { var d = dup(a.sym.def).dst; var s = m.part(d.sym, a.sym.off, a.type, a.size); a.sym = s; m.w32(a.p + 0x28, s.p); a.type = d.type; }

    // ---------------------------------------------------------------- order of the operands
    /// <summary>OptHashNode 100ac8c0</summary>
    long hash(Tu a) {
        static long fold(long v) => unchecked((int)(uint)v >> 16) ^ v & 0xffff;
        switch (a.kind) {
            case 0 or 1 or 2 or 3: {
                if (a.kind is 1 or 2) { if (!a.sym.def.no) return hash(a.sym.def); if (a.sym.cls == 3) return a.sym.id << 6 & 0xffff; }
                long n = a.sym.id, x = n >> 16 ^ n & 0xffff; return a.kind == 3 ? x : (unchecked((int)(uint)(x << 5 & 0xffffffff)) >> 16 ^ (x & 0x7ff) << 5) & 0xffff;
            }
            case 4: { long t = m.u32(a.p + 0x24); return m.u8(t + 0x34) == 4 && (m.u32(t + 0x3b) & 0x8000) != 0 ? m.u16(t + 0x60) : 0; }
            case 5 or 6: { long h = (a.op & 0xffff) - NONE + fold(a.disp & 0xffffffff); if (!a.@base.no) h += hash(a.@base) << 8; return h & 0xffff; }
            case 7: return fold(m.u32(a.p + 0x28) ^ m.u32(a.p + 0x2c)) & 0xffff;
            case 8: return fold(m.u32(a.p + 0x24)) & 0xffff;                                     // of a real number only the low half
            case >= 0xc and <= 0x15: { long h = (a.op & 0xffff) - NONE & 0xffff; int i = 0; foreach (var s in a.srcs()) h += (key(s) & 0xffff) << (i++ & 7); return h & 0xffff; }
        }
        return 0;
    }
    /// <summary>the key of a node: its depth, the number of its operands, its hash (end of FactCanonSort 100ac2c0, and OptLeftWeightTree)</summary>
    long nodekey(Tu x) {
        long depth = 0, count = 0; bool first = true;
        foreach (var s in x.srcs()) { long k = key(s), d = k >> 24; if (first) { depth = d; count = (k >> 16 & 0xff) + 1; first = false; } else { count += k >> 16 & 0xff; depth = depth < d ? d + 1 : d == depth ? depth + 1 : depth; } }
        depth += x.kind == 0xe ? 7 : x.kind == 0x12 ? 5 : 0; return hash(x) & 0xffff | (count & 0xff) << 16 | (depth & 0xff) << 24;
    }
    void order(Tu x, Comparison<Tu> by) { var L = x.srcs().ToList(); if (L.Count == 0) return; var S = L.Order(Comparer<Tu>.Create(by)).ToList(); x.src = S[0]; for (int i = 0; i < S.Count; i++) S[i].next = i + 1 < S.Count ? S[i + 1] : none; }
    /// <summary>FactCanonSort 100ac2c0: the operands of commutative operations by falling keys, from the bottom up</summary>
    void sort(Tu x) {
        if (x.leaf) return;
        foreach (var a in x.srcs()) {
            if (inter(a)) key(a, state(a.sym.def) == 2 ? key(a.sym.def) : 0);
            else if (a.kind is 5 or 6 && (!a.@base.no && inter(a.@base) || !a.index.no && inter(a.index))) key(a, (!a.@base.no && inter(a.@base) ? key(a.@base.sym.def) : 0) | (!a.index.no && inter(a.index) ? key(a.index.sym.def) : 0));
            else if (a.leaf) key(a, hash(a) & 0xffff | (constant(a) ? 0 : 0x10000)); else sort(a);
        }
        foreach (var d in x.dsts()) if (d.kind is 5 or 6 && !d.@base.no && inter(d.@base)) key(d, key(d.@base.sym.def));
        if (commutes(x.op)) order(x, (a, b) => key(b).CompareTo(key(a)));
        key(x, nodekey(x));
    }

    // ---------------------------------------------------------------- common factors
    static bool sh(long op) => op is SHL or SHR;
    /// <summary>FactGetFactor 100af010: `f` of `f * x`, `x shift f` or `f` itself, a sign in front of either left out. `holder` is the node the factor stands in</summary>
    static Tu factor(Tu a, long op, long un, out Tu holder) {
        holder = a.m.tu(0); if (a.op == un) { holder = a; a = a.src; } if (a.op != op) return a;
        holder = a; a = sh(op) ? a.src.next : a.src; if (a.op == un) { holder = a; a = a.src; } return a;
    }
    static Tu factor(Tu a, long op, long un) => factor(a, op, un, out _);
    /// <summary>Factoring 100ae870</summary>
    Tu factoring(Tu x, Tu up) {
        bool has(long op) => x.srcs().Any(a => a.op == op);
        switch (x.op) {
            case ADD:
                foreach (var a in x.srcs()) if (a.op == SHL && shlmul(a)) sort(a);
                return vars(x, MUL, NEG) || xors(x) ? peeps(x, up) : x;
            case AND: return vars(x, OR, NONE) || has(SHL) && vars(x, SHL, NONE) || has(SHR) && vars(x, SHR, NONE) ? peeps(x, up) : x;
            case OR or XOR: return vars(x, AND, NONE) || has(SHL) && vars(x, SHL, NONE) || has(SHR) && vars(x, SHR, NONE) || mode == 2 && xors(x) ? peeps(x, up) : x;
            case COMPARE: {
                if (mode != 2) return x; long cc = up.no ? user.cc & 0x1f : m.u8(up.p + 0x3c); bool equal = cc is 1 or 2;
                if (has(SHR) && consts(x, SHR, NONE) || (x.cls != 1 || equal) && has(SHL) && consts(x, SHL, NONE)) {        // x >> c == y >> c  ->  (x & m) == (y & m)
                    if (!x.src.next.no) x.src.next = none; Tu s = x.src, c = s.src; x.src = c.src; c.src = none;
                    if (!up.no) { behind(up, x, s); cut(up, x); } swap(s, c, x);
                    long v = fix(s.type, mask(s)); s.src.next.val = v; s.src.next.type = s.type; s.op = AND; distribute(ref s, COMPARE, up); return s;
                }
                if (!equal || x.src.op != AND || x.src.next.op != AND || !consts(x, AND, NONE)) return x;                  // (x & c) == (y & c)  ->  ((x ^ y) & c) == 0
                append(x, m.num(x.src.type, 0)); var i = x.src.src.next; i.op = XOR; { var s = m.temp(x.src.type); var r = m.reg(x.src.type, s); m.w32(r.p + 0x28, s.p); i.dst = m.use(r); s.def = i; } return x;
            }
        }
        return x;
    }
    /// <summary>OptShlToMul 101ac070</summary>
    bool shlmul(Tu a) { var c = a.src.next; if (a.op != SHL || c.kind != 7) return false; c.val = fix(a.type, c.val < a.size * 8 ? left(1, c.val) : 0); c.type = a.type; a.op = MUL; return true; }
    /// <summary>OptAndMask 1016fe40: the bits that a shift by a constant keeps</summary>
    static long mask(Tu s) {
        long c = s.src.next.val; if (s.op == SHL) return right(fix(like(s.type, 2), -1), c);
        long v = fix(s.type, left(-1, c)); if (s.op == SHR && s.cls == 1) v |= fix(s.type, 1L << (int)(s.size * 8 - 1)); return v;
    }
    /// <summary>FactVar 100aec40: the most frequent factor first, then everything that shares it with the first operand is joined: `a*x + a*y` is `a * (x + y)`</summary>
    bool vars(Tu x, long op, long un) {
        Tu a = x.src, b = a.next; Tu f(Tu t) => factor(t, op, un);
        if (!b.next.no || a.op == op || b.op == op || a.op == un && a.src.op == op || b.op == un && b.src.op == op) {
            sort(x); var T = new List<(Tu t, int n)>(); var place = new Dictionary<long, int>();
            void count(Tu n, long o) { foreach (var t in n.srcs()) { var u = t.op == un ? t.src : t; if (u.op == o) count(u, NONE); else { int i = T.FindIndex(e => (key(e.t) >> 8 ^ key(e.t)) % 16 == (key(u) >> 8 ^ key(u)) % 16 && same(u, e.t)); if (i < 0) { i = T.Count; T.Add((u, 0)); } T[i] = (T[i].t, T[i].n + 1); place[u.p] = i; } } }
            void put(Tu n, long o) { foreach (var t in n.srcs()) { var u = t.op == un ? t.src : t; if (u.op == o) put(u, NONE); } if (commutes(n.op)) order(n, (s, t) => uses(t, o) - uses(s, o)); }
            int uses(Tu t, long o) { var u = factor(t, o, un); return place.TryGetValue(u.p, out int i) ? T[i].n : 0; }
            count(x, op); put(x, op);
        }
        bool done = false; a = x.src; var first = factor(a, op, un);
        if ((mode == 2 || !constant(first)) && !a.next.no) for (var t = a.next; !t.no;) {
            var nx = t.next; if (sh(op) && !(x.src.op == op && t.op == op)) break; Tu p = f(x.src), q = f(t);
            if (inter(p) || inter(q) || !same(p, q) || effects(p)) break;
            again = done = true; merge(x, x.src, t, op, un); t = nx;
        }
        return done || consts(x, op, un);
    }
    /// <summary>FactConst 100af4d0: the same for constants, where one may be a multiple of the other</summary>
    bool consts(Tu x, long op, long un) {
        int n = 0; foreach (var a in x.srcs()) { var u = a.op == un ? a.src : a; if (u.kind == 7 || u.op == op && (sh(op) ? u.src.next.kind == 7 : u.srcs().Any(s => s.kind == 7))) n++; if (n > 1) break; }
        if (n < 2) return false; sort(x); put(x, op);
        for (var a = x.src; !a.no; a = a.next) {
            var f = factor(a, op, un); if (f.kind != 7 || x.op == OR && f == a && op == AND) return false;
            for (var b = a.next; !b.no; b = b.next) { var g = factor(b, op, un); if (g.kind != 7 || x.op == OR && g == b && op == AND) break; if (isfactor(x, a, b, op, un)) { again = true; merge(x, a, b, op, un); return true; } }
        }
        return false;
        void put(Tu t, long o) { foreach (var s in t.srcs()) { var u = s.op == un ? s.src : s; if (u.op == o) put(u, NONE); } if (commutes(t.op)) order(t, (p, q) => cmp(factor(p, o, un), factor(q, o, un))); }     // FactConstSort 1016ecc0: large constants first
        static int cmp(Tu p, Tu q) { if (q.kind != 7) return p.kind == 7 ? -1 : 0; if (p.kind != 7) return 1; ulong a = (ulong)Math.Abs((decimal)p.val), b = (ulong)Math.Abs((decimal)q.val); return b.CompareTo(a); }
    }
    /// <summary>FactIsConstFactor 10199960</summary>
    bool isfactor(Tu x, Tu a, Tu b, long op, long un) {
        if (sh(op)) {
            Tu k = a, o = b; if (b.kind == 7) { if (a.kind == 7) return false; k = b; o = a; }
            if (k.kind == 7) {
                long c = o.src.next.val, v; if (x.op == AND && (op == SHL || o.cls != 1)) return true;
                if (op == SHL) v = c < 32 ? left(sar(k.val, c), c) : 0; else { v = fix(o.type, c < 32 ? left(k.val, c) : 0); v = o.cls == 1 ? sar(v, c) : right(v, c); }
                return v == k.val;
            }
        }
        long p = factor(a, op, un).val, q = factor(b, op, un).val;
        switch (op) {
            case MUL:
                if (b.kind == 7 || q is 0 or 1) return false;
                if (b.cls == 2) { long s = like(b.type, 1); if (fix(s, p) < 0) { long r = unchecked((long)((ulong)p / (ulong)q)); if (fix(s, r) > 0 && below(q, r)) return false; } return unchecked((ulong)p % (ulong)q) == 0; }
                return p % q == 0;
            case AND: return (p & q) == q;
            case OR: return (p | q) == p;
        }
        return true;
    }
    /// <summary>FactMergeFact 1004d1a0</summary>
    void merge(Tu x, Tu a, Tu b, long op, long un) {
        var c = common(a, b, op, un); cut(x, a); cut(x, b); a = rest(a, c, op, un); b = rest(b, c, op, un);
        var t = fold(node(x.op, x.type, a, b), none); var r = sh(op) ? node(op, x.type, t, c) : node(op, x.type, c, t); tags(r, x); r.next = x.src; x.src = r;
    }
    /// <summary>CopyDebugTags 1004d750: the line, and the number of the expanded call it comes from</summary>
    void tags(Tu to, Tu from) { to.line = from.line; m.w16(to.p + 0x22, m.u16(from.p + 0x22)); }
    /// <summary>FactGetCommonFactor 1004d580</summary>
    Tu common(Tu a, Tu b, long op, long un) {
        Tu p = factor(a, op, un), q = factor(b, op, un), r = p;
        if (p.kind == 7) switch (op) {
                case MUL: r = m.copy(q); if (r.cls == 1) r.val = fix(r.type, r.val < 0 ? unchecked(-r.val) : r.val); return r;
                case AND: break;
                case OR: r = q; break;
                default: if (a.kind == 7 || b.kind != 7 && q.val <= p.val) r = q; break;
            }
        return clone(r);
    }
    /// <summary>FactGetRem 1004d2d0 with FactRemConst 1004d360: what is left of an operand without the factor</summary>
    Tu rest(Tu a, Tu c, long op, long un) {
        var f = factor(a, op, un, out var h); Tu r;
        if (f.kind == 7 && c.kind == 7 && (f.val != c.val || a.kind == 7 && sh(op))) {
            long p = f.val, q = c.val;
            r = m.num(f.type, op switch { MUL => f.cls == 2 ? unchecked((long)((ulong)p / (ulong)q)) : p / q, SHL => a.kind == 7 ? sar(p, q) : Math.Abs(p - q), AND => p, OR => p ^ q, _ => a.kind == 7 ? left(p, q) : Math.Abs(p - q) });
        } else r = identity(op, f.type);
        if (h.no) a = r; else swap(h, f, r); return peeps(a, none);
    }
    /// <summary>OptIdentityCst 1004d4d0</summary>
    Tu identity(long op, long type) => whole(type) ? m.num(type, op switch { MUL or DIV => 1, AND => -1, _ => 0 }) : op is MUL or DIV ? constantAt(type, ONE) : op is ADD or SUB && fpm(3) ? constantAt(type, ZERO) : none;
    /// <summary>FactXor 100af650 (mode 2): `a & m | b & ~m` is `(a ^ b) & m ^ b`</summary>
    bool xors(Tu x) {
        Tu a = x.src, b = a.next; bool pa = up(a, out long ma), pb = up(b, out long mb);
        if (a.op == AND && !b.no && b.op == AND) foreach (var c in a.srcs().ToList()) if (c.kind == 7) foreach (var d in b.srcs().ToList()) if (d.kind == 7 && (c.val ^ d.val) == fix(x.type, -1)) {
                        bool turn = below(c.val, d.val); if (!pure(turn ? b : a)) goto end; again = true;
                        cut(a, c); a = peeps(a, x); cut(x, a); cut(b, d); b = peeps(b, x); cut(x, b);
                        var (p, q, k) = turn ? (b, a, c) : (a, b, d); var t = node(XOR, x.type, node(AND, x.type, node(XOR, x.type, p, q), k), dup(p)); append(x, t); return true;
                    }
        end: if (pa) down(a, ma); if (pb) down(b, mb); return false;
        bool up(Tu s, out long old) {                                                    // FactPullMaskUp 100af8f0: (v & c) << n  ->  (v << n) & c << n
            old = 0; if (s.no || !(s.op == SHL || s.op == SHR && s.cls == 2)) return false; Tu i = s.src, n = i.next; if (n.kind != 7 || i.op != AND) return false; var k = i.src.next; if (!k.next.no || k.kind != 7) return false;
            old = k.val; cut(s, n); cut(i, k); k.val = fix(s.type, s.op == SHL ? left(k.val, n.val) : sar(k.val, n.val)); append(s, k); append(i, n); i.op = s.op; s.op = AND; return true;
        }
        void down(Tu s, long old) { Tu i = s.src, k = i.next, n = i.src.next; cut(s, k); cut(i, n); k.val = old; append(s, n); append(i, k); s.op = i.op; i.op = AND; }      // FactPushDownMask 101b0c10
    }

    // ---------------------------------------------------------------- constants
    /// <summary>OptApplyIntArith 10061980: `a` becomes the result; a distance to a member or the size of an element (marks 0x1e, 0x1f) is left alone</summary>
    bool arith(Tu x, Tu a, Tu b, Tu up) {
        long T = x.type; if (!whole(T) && x.op != CONVERT || (a.cc & 0x1f) >= 0x1e || !b.no && (b.cc & 0x1f) >= 0x1e || a.kind != 7 || !b.no && b.kind != 7) return false;
        long p = a.val, q = b.no ? 0 : b.val; bool u = (T >> 12 & 0x1f) == 2;
        switch (x.op) {
            case 0x50d or COPY or 0x512 or 0x51c or 0x51d or 0x528 or 0x52f or 0x536 or COMPARE or 0x53e or 0x550 or 0x553: return false;
            case NOT: p = ~p; break; case NEG: p = unchecked(-p); break; case ADD: p = unchecked(p + q); break; case SUB: p = unchecked(p - q); break; case MUL: p = unchecked(p * q); break;
            case SHL: p = left(p, q); break; case AND: p &= q; break; case OR: p |= q; break; case XOR: p ^= q; break;
            case DIV or MOD: if (q == 0) return false; p = u ? unchecked((long)(x.op == DIV ? (ulong)p / (ulong)q : (ulong)p % (ulong)q)) : q == -1 ? x.op == DIV ? unchecked(-p) : 0 : x.op == DIV ? p / q : p % q; break;
            case SHR: p = u ? right(p, q) : sar(p, q); break;
            case 0x538: if (q <= p) return false; break;
        }
        if (!whole(T)) return !cvt(a, T, x).no; a.val = fix(T, p); a.type = T; return true;
    }
    /// <summary>OptConstFold 100aabd0</summary>
    Tu fold(Tu x, Tu up) {
        if (commutes(x.op)) {
            if (whole(x.type)) {
                Tu sum = none, addr = none;
                foreach (var a in x.srcs().ToList()) if (a.kind == 7) { if (sum.no) sum = a; else if (arith(x, sum, a, none)) { cut(x, a); again = true; } } else if (a.kind == 3 && x.op == ADD) addr = a;
                if (m.u8(m.tls + 0xf5b4) != 0 && !addr.no && !sum.no && (addr.sym.ba & 0x40) == 0 && unchecked((int)(addr.sym.off + sum.val)) >= 0) {        // &V + c is the address of a part of V
                    var s = addr.sym; long v = fix(m.glob(0x103e8200), sum.val);
                    if (((s.type >> 12 & 0x1f) is 6 or 7 || (s.type & 0xfff) > unchecked((int)sum.val) || mode > 0) && fix(sum.type, sum.val) == v) { addr.sym = m.part(s, sum.val, 0x6000, 0); cut(x, sum); }
                }
            } else if (x.cls == 5) { var c = none; foreach (var a in x.srcs().ToList()) if (a.kind == 8) { if (c.no) c = a; else { c = reals(x, x.type, c, a); if (!c.no) { cut(x, a); again = true; } } } }
            return x.src.next.no ? lift(x, up) : x;
        }
        switch (x.op) {
            case 0x50d or 0x50f or COPY or 0x512 or 0x513 or CONVERT or NOT or NEG or PAREN or 0x518 or 0x519 or 0x51c or 0x51d or 0x524 or 0x525 or 0x528 or 0x547 or 0x550 or 0x58e:
                if (x.src.kind == 7 && arith(x, x.src, none, up) || x.src.kind == 8 && !reals(x, x.type, x.src, none).no) { again = true; return lift(x, up); } break;
            case SUB or SHL or >= DIV and <= 0x538 or COMPARE or >= 0x541 and <= 0x544:
                if (x.src.kind == 7 && x.src.next.kind == 7 && arith(x, x.src, x.src.next, up) || x.src.kind == 8 && x.src.next.kind == 8 && !reals(x, x.type, x.src, x.src.next).no) { cut(x, x.src.next); again = true; return lift(x, up); } break;
        }
        return x;
    }

    // ---------------------------------------------------------------- the canonical form
    /// <summary>OptTdCanonTree 1004c1f0: from the top down products, shifts and masks go into the sums below them, a sign into the summands, copies vanish</summary>
    Tu canon(Tu x, Tu up) {
        while (true) {
            switch (x.kind) {
                case 1 or 2: if (inter(x) && x.sym.def.op is COPY or 0x512 && inter(x)) x = zap(x, up); break;
                case 5 or 6: if (!x.@base.no && inter(x.@base) && x.@base.sym.def.op is COPY or 0x512 && !x.@base.no && inter(x.@base)) { x = zap(x, up); if (!up.no && x.kind is not (5 or 6) && up.op == 0x512) up.op = COPY; } break;
                case 0xc: {
                    var a = x.src;
                    switch (x.op) {
                        case COPY: if (!up.no) { x = lift(x, up); again = true; } break;
                        case CONVERT: x = pushshort(x, up); break;
                        case NEG: if (a.op == ADD) { x = lift(x, up); foreach (var s in x.srcs().ToList()) negate(s, x); again = true; } break;
                        case MUL: spread(ref x, up); break;
                        case SHL: if (a.op == ADD && distribute(ref x, ADD, up)) break; masks(ref x); break;
                        case AND: if (!distribute(ref x, OR, up)) distribute(ref x, XOR, up); break;
                        case OR: if (a.op == AND && !x.srcs().Any(constant)) distribute(ref x, AND, up); break;                  // OptHasConst 101a4c00 is asked about the node and what stands behind it, not about its operands: with a constant there nothing happens, without one OptDistrib has nothing to spread
                        case SHR: masks(ref x); break;
                    }
                    break;
                    void masks(ref Tu y) { if (a.op == AND && distribute(ref y, AND, up) || a.op == OR && distribute(ref y, OR, up)) return; if (a.op == XOR) distribute(ref y, XOR, up); }
                }
            }
            if (x.leaf || x.src.no) return x; bool changed = false; foreach (var s in x.srcs().ToList()) if (canon(s, x) != s) changed = true;
            if (!changed) return x;
        }
    }
    /// <summary>a product with a sum and one constant (1004c1f0, case 0x52e)</summary>
    void spread(ref Tu x, Tu up) {
        Tu c = none; foreach (var s in x.srcs()) if (s.op != ADD) { if (!constant(s) || !c.no) return; c = s; }
        if (!c.no && legal(c, x)) x = into(x, c, up);
    }
    /// <summary>OptDistrib 1004ca30: `(a op b) x c` is `a x c op b x c`, when one operand is a constant and all others are nodes of `op`</summary>
    bool distribute(ref Tu x, long op, Tu up) {
        Tu c = none; foreach (var s in x.srcs()) if (s.op != op) { if (!constant(s) || !c.no) return false; c = s; }
        if (c.no || op == ADD && !legal(c, x)) return false; x = into(x, c, up); return true;
    }
    Tu into(Tu x, Tu c, Tu up) {
        cut(x, c); var i = x.src; tags(i, x); var L = i.srcs().ToList(); i.src = none;
        foreach (var s in L) { if (s.leaf) s.fl &= ~0x40L; s.next = none; var t = node(x.op, x.type, s, m.copy(c)); append(i, t); t = peeps(t, i); fold(t, i); }
        again = true; return peeps(x, up);
    }
    /// <summary>OptIsLegalDistrib 1004cd70: no bits of an unsigned summand may get lost</summary>
    bool legal(Tu c, Tu x) {
        if (c.kind != 7 || x.op is not (MUL or SHL)) return true; var i = x.src == c ? x.src.next : x.src; long T = x.type;
        foreach (var a in i.srcs()) if (a.kind == 7 && a.cls != 1) {
                if (x.op == MUL) { if (c.val == 0) return false; long v = fix(T, unchecked(a.val * c.val)); if (fix(T, unchecked((long)((ulong)v / (ulong)c.val))) != a.val) return false; }
                else if (fix(T, right(fix(T, left(a.val, c.val)), c.val)) != a.val) return false;
            }
        return true;
    }
    /// <summary>OptZapDummyAssign 1004ba50: a copy that only hands on its source</summary>
    Tu zap(Tu a, Tu up) {
        bool mem = a.kind is 5 or 6; if (a.kind == 6 && !a.index.no) return a; var r = mem ? a.@base : a; Tu d = r.sym.def, s = d.src;
        if (s.kind == 4 || state(d) == 1 || !s.next.no || mem && s.kind is not (1 or 2 or 3 or 4) || r.size != s.size || s.instr && !inside(s, none)) return a;
        long T = s.kind is 3 or 4 ? a.type : r.type;
        if (s.kind is 1 or 2 || s.kind is 3 or 4 && mem) s.sym = m.part(s.sym, r.sym.off, T, T & 0xfff); else if (s.instr && a.type != s.type) s = convert(s, d, a.type);
        cut(d, s); if (s.leaf) { s.type = T; if (s.kind == 7) s.val = fix(T, s.val); }
        if (mem) { if (s.kind != 3) { a.@base = s; s.fl |= 0xc0; release(d); again = true; return a; } s.kind = 2; } if (!up.no) s = swap(up, a, s);
        release(d); again = true; return s;
    }
    /// <summary>OptTryNeg 100747c0: can the sign go into the tree? level 0: only where it gets simpler, 3: at any price</summary>
    bool sign(Tu x, Tu up, int level) {
        while (true) switch (x.op) {
                case NEG: lift(x, up); again = true; return true;
                case 0x4f9: if (level < 1 && !(value(x) < 0)) return false; fold(negate(x, up), up); again = true; return true;
                case NOT: if (level != 3) return false; x.op = ADD; append(x, m.num(x.type, 1)); again = true; return true;
                case CONVERT: {
                    var a = x.src; bool w = whole(x.type); if (w && a.size < x.size || x.cls == 5 && a.cls == 2 || a.cls == 5 && x.cls == 2) return false; if (x.cls == 5 && a.kind == 7 && (a.val == 0 || a.val == fix(a.type, -1L << (int)(a.size * 8 - 1)))) return false; up = x; x = a; continue;
                }
                case 0x4f7: {
                    long T = x.type, n = fix(T, unchecked(-x.val)); if (x.cls == 1) { if (n == x.val) return false; } else if (x.size > 7) return false;
                    bool go = level >= 3 || level == 2 && x.cls == 1 || level > 0 && below(n, x.val);
                    if (!go && (x.cls != 2 || level < 0 || !below(n, x.val))) return false; x.val = n; again = true; return true;
                }
                case SUB: if (!sign(x.src, x, level)) return false; x.op = ADD; again = true; return true;
                case DIV when x.cls == 2: return false;
                case MUL or DIV: for (int l = 0; l <= Math.Max(level, 0); l++) foreach (var a in x.srcs().ToList()) if (sign(a, x, l)) return true; return false;
                case SHL: up = x; x = x.src; continue;
                default: return false;
            }
    }
}
