namespace model;

/// <summary>what an instruction does besides setting its result, and what is known about a function that is called</summary>
public static class Effects {
    const int FLOAT = 0x1d;
    /// <summary>is there a call graph (CGnodes)? Every normal build has one</summary>
    public static bool graph(this Mem m) => m.glob(0x103e5f30) != 0 && m.T(0xdd00) == 0;
    /// <summary>Tuple::GetCallFeSym 100e16d0: the front end's record of the function a call goes to, 0 when it is not known</summary>
    public static long callee(this Tu x) {
        var m = x.m; var a = x.src; if (a.kind == 4) return m.u32(a.p + 0x24); if (a.kind is 0 or > 4) return 0;
        long f = m.u32(a.sym.@base.p + 4); return f != 0 && (m.u32(f + 0x3b) & 0x400) != 0 ? f : 0;
    }
    /// <summary>BottomUpInformation::CanReadRealValue 1010ae90: may the summary of a function be read? With several threads only when the caller waits for that function (the thread's table TLS+0x858 says so)</summary>
    static bool open(Mem m, long info) {
        if (!m.graph()) return false; if (alone(m)) return true; long f = m.u32(info + 4);
        for (long e = m.T(0x858 + (m.u32(f + 0x28) & 0x3ff) * 4); e != 0; e = m.u32(e)) if (m.u32(e + 4) == f) return (m.u8(e + 0xc) & 2) != 0; return false;
    }
    static bool alone(Mem m) => m.T(0x6ec) == 0 || m.u8(m.glob(0x103e81d0) + 8) != 0 && (m.u32(m.T(0xdd24) + 0x20) & 0x400000) != 0;
    /// <summary>a bit of the summary of a function that was compiled before: +0x89 0x80 there is one, 0x20 nothing in it but what may be shared; +0x8a 2 calls itself, 8 does not come back, 0x80 no floating point; +0x8b 2</summary>
    static bool says(Mem m, long f, long at, long bit) { long i = m.u32(f + 0x58); return i != 0 && open(m, i) && (m.u8(i + at) & bit) != 0; }
    static bool body(Mem m, long f) => m.u8(f + 0x34) == 4 && (m.u32(f + 0x3b) & 0x8000) != 0;
    public static bool shareable(Mem m, long f) => says(m, f, 0x89, 0x20);
    public static bool recursive(Mem m, long f) => says(m, f, 0x8a, 2);
    /// <summary>MscParamIsDead 1016d9d0: a function that was compiled before does not read its n-th parameter</summary>
    public static bool unused(Tu call, int n) { var m = call.m; long f; if (n >= 32 || (f = call.callee()) == 0 || !body(m, f)) return false; long i = m.u32(f + 0x58); if (i == 0 || !open(m, i)) return false; long live = m.u32(i + 0x2c); return (live & 1) != 0 && (live >> n & 1) == 0; }
    /// <summary>BottomUpInformation::get_ipIsNoReturn 101094d0</summary>
    public static bool noreturn(Mem m, long f) => body(m, f) && says(m, f, 0x8a, 8);

    /// <summary>MscCheckNoReturn 10084fd0 (called by InlCollectInfo 10083710, at the start of dop2_Codegen): every way to the end stops at a call that does not come back. The function's own summary says so from here on; FgCodeMotion asks for it</summary>
    public static void lost(Mem m) {
        bool never(Bl b) => b.from().All(w => w.from.end.prev is var x && (x.kind == 0x1a ? never(w.from) : x.op is 0x54e or 0x54d));                      // MscCheckNoReturnBlock 10085000
        if (!never(m.blocks().Last())) return; m.hit("the function never comes back"); long i = m.u32(m.u32(m.func) + 0x58); if (i != 0 && m.graph()) m.w8(i + 0x8a, m.u8(i + 0x8a) | 8);            // CanWriteRealValue 10050d70
    }
    /// <summary>Tuple::CallSideEffectCardinality 10181420: how many globals a call may change, long.MaxValue when that is not known: only for a function of this file that was compiled before</summary>
    public static long changes(this Tu call) {
        var m = call.m; long f; if (!m.graph() || (f = call.callee()) == 0 || !body(m, f) || (m.u32(f + 0x5c) & 0x20000) != 0 || (m.u8(call.p + 0x41) & 4) != 0 || Num.allowed(m, FLOAT) && !says(m, f, 0x8a, 0x80)) return long.MaxValue;
        if (says(m, f, 0x89, 0x80)) return 0; if (!says(m, f, 0x89, 4)) return long.MaxValue; long i = m.u32(f + 0x58);
        IEnumerable<long> tree(long t) => t == 0 ? [] : (m.u32(t + 4) is var s && s != 0 ? m.members(s) : []).Concat(cells(m.u32(t)).SelectMany(c => tree(m.u32(c + 4)))); IEnumerable<long> cells(long c) { for (; c != 0; c = m.u32(c)) yield return c; }          // SsrTreePopulateBvSyms 10050e90
        return tree(m.u32(i + 0x50)).Distinct().Count() + tree(m.u32(i + 0x58)).Distinct().Count();
    }
    /// <summary>Tuple::QueryCallSideEffect 1010ab20, QueryCallSsrSideEffect 1010ad40: false only for a function of this file that was compiled before and does nothing but calculate its result</summary>
    public static bool acts(this Tu call) {
        var m = call.m; long f; if (!m.graph() || (f = call.callee()) == 0 || (m.u8(call.p + 0x41) & 5) != 0 || !body(m, f)) return true;
        bool strict = Num.allowed(m, FLOAT); if (strict && !says(m, f, 0x8a, 0x80)) return true; long i = m.u32(f + 0x58);
        if (m.glob(0x103e78d0) == 0 && i != 0 && (m.u32(i + 0xfc) & 0x100) != 0 && (m.u8(call.p + 0x48) & 1) == 0) return true;
        if (!says(m, f, 0x89, 0x80) || m.u32(m.u32(i + 0x6c)) != 0 || says(m, f, 0x8b, 2)) return true;
        return (m.u32(f + 0x5c) >> 17 & 1) != 0;
    }
    static long attrs(Mem m, Tu x, long word = 0) => m.glob(0x102e7678 + 24 * m.u16(x.p + 0x48) + word);
    /// <summary>Tuple::CallReferenceTooBigPasIndex 10139c70: does an alias set of the operands hold too many objects?</summary>
    public static bool vast(this Tu x) => x.m.T(0xebc0) != 0 && (x.kind == 0xe ? x.srcs().Skip(1) : x.srcs()).Any(a => a.kind == 0xb && x.m.u32(a.p + 0x24) <= x.m.T(0xec4c));
    /// <summary>MscCanCSEIntrin 101a6110, MscWantToCSEIntrin 10139c30: may an intrinsic be calculated once for two places?</summary>
    public static bool shares(this Tu x) {
        var m = x.m; long n = m.u16(x.p + 0x48); if ((attrs(m, x) & 0x40) == 0 && !(n == 0x140 && m.glob(0x103e7818) == 0)) return false;
        return n == 0xba4 || (attrs(m, x, 4) & 1) == 0 || !x.vast();
    }
    /// <summary>Tuple::QuerySideEffectHelper 1005b660. all: the operands of an instruction count too</summary>
    public static bool effect(this Tu x, bool all) {
        var m = x.m; bool operands() => all && (x.dsts().Any(a => a.effect(false) || a.kind == 2 && (a.sym.ba & 1) != 0) || x.srcs().Any(a => a.effect(false)));
        switch (x.kind) {
            case <= 4: return (x.fl & 0x2100) != 0;
            case 6: return (x.fl & 0x2100) != 0 || !x.@base.no && x.@base.effect(false) || !x.index.no && x.index.effect(false);
            case 0xc: return x.op is 0x577 or 0x51b || x.op is > 0 and < 0x4f5 && machine(m, x.op) || operands();
            case 0xd or 0x10: return operands();
            case 0xe: return m.T(0xdd2c) != 0 || x.acts();
            case 0xf or 0x11 or 0x13: return true;
            case 0x12: return !x.shares() && (attrs(m, x) & 0x10) == 0;
            case 0x14: return x.op == 0x581 ? (m.u8(m.func + 0xe4) & 0x20) == 0 : x.op != 0x577 || (m.u8(x.p + 0x3c) & 1) == 0;
            case 0x15: if (x.op == 0x555) return true; for (var y = m.tu(m.u32(x.p + 0x3c)); !y.no; y = y.next) if (y.effect(true)) return true; return false;
            default: return false;
        }
    }
    /// <summary>the machine operations that do more than calculate: the two highest bits of their properties (table 0x10009fdc) and three lists of single ones, 0 = such an operation</summary>
    static bool machine(Mem m, long op) {
        bool listed(long table, long from, long to) => op >= from && op <= to && m.u8(m.at(table) + op - from) == 0;
        if ((m.glob(0x10009fdc + 8 * op) & 0xc0000000) != 0) return true; if (op is >= 0x13b and < 0x168) return false;
        return op is 0x135 or 0x286 or >= 0x2c4 and <= 0x2cc or >= 0x46b and <= 0x46e or 0x4e8 or 0x4f0 or 0x4f2 or 0x4f3 || listed(0x1005b934, 0x1f, 0x11a) || listed(0x1005ba64, 0x13a, 0x230) || listed(0x1005ba38, 0x28e, 0x2b1);
    }
    /// <summary>Tuple::QuerySideEffectDst 100d1d40</summary>
    public static bool effectOfSetting(this Tu a) => a.effect(false) || a.kind == 2 && (a.sym.ba & 1) != 0;

    // ---------------------------------------------------------------- instructions nobody needs
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    static bool aside(Tu a) => a.kind is 0xa or 0xb || a.kind == 1 && a.sym.cls == 1;
    /// <summary>SduRemoveNoEffect 10128100: `x` goes when nobody wants what it sets and it does nothing else, and with it all that was calculated only for it. What stays of an instruction without a result are the reads of volatile operands</summary>
    public static Tu useless(this Mem m, Tu x) {
        if (x.no || !x.instr) return x; if (x.leaf) { m.hit("unused: a statement that is only an operand"); return m.idle(x); }
        bool all = x.dsts().All(a => aside(a) || made(a) && (a.kind == 1 || x.op is 0x524 or 0x525)); var at = x;
        foreach (var a in x.dsts().ToList()) {
            if (!made(a) || a.kind != 1 && x.op is not (0x524 or 0x525)) continue;
            if (all) { if (a.kind == 1) m.strip(x, a); else x.drop(a); continue; } var y = m.nothing(a.sym.type, a); y.after(at); at = y;
        }
        if (x.dsts().Any(a => !aside(a))) return at;
        if (x.effect(true)) {
            if (x.kind is not (0xc or 0xd) || x.dsts().FirstOrDefault() is { } d && d.kind is not (0xa or 0xb)) return x;
            if (x.effect(false)) { x.dst = m.use(m.variable(x.type)); return x; }
            at = x; foreach (var a in x.srcs().ToList()) {
                if ((a.fl & 0x80) != 0) continue;
                var c = m.wanted(a, m.variable(a.type)); c.after(at); if (c.srcs().Any(o => o.isvolatile)) m.volatilize(c); m.hit("unused: an operand is still read" + (a.cls is 6 or 7 ? ", a structure" : "")); if (x.op is > 0 and < 0x4f5) { m.hit("unused: a machine instruction's operand is still read"); new Lowering(m).assign(c); } at = c;
            }
            x.remove(); return at;
        }
        foreach (var a in x.srcs().ToList()) if (made(a)) m.unused(a);
        at = x.prev; x.remove(); return at;
    }
    /// <summary>the copy of an operand that has to be read although nobody wants it; a structure is copied as a block</summary>
    internal static Tu wanted(this Mem m, Tu a, Tu to, bool same = false) {
        var o = same ? a : m.copy(a); return a.cls is 6 or 7 ? m.ins(0x525, a.type, to, m.tu(0), o, m.num(m.glob(0x103f336c), a.size)) : m.ins(0x510, a.type, to, m.tu(0), o);
    }
    /// <summary>SduRemoveNoEffectLeaf 10184b50: an operand that stands in the list as a statement. Without an effect it goes, and with it what was calculated for it (of a memory operand with two registers only the first); a volatile one is read into a temporary</summary>
    static Tu idle(this Mem m, Tu a) {
        var at = a.prev;
        if (!a.effect(true)) {
            a.cut(); var t = a; if (a.kind == 6 && !a.@base.no && made(a.@base) && (a.index.no || made(a.index))) t = a.@base;
            if (made(t)) { bool near = t.sym.def == at; var y = m.unused(t); if (near) at = y; }
            return at;
        }
        a.cut(); if (a.cls is not (6 or 7)) { var c = m.wanted(a, m.variable(a.type), true); c.after(at); return c; }
        var r = m.temp(a.type); var x = m.wanted(a, m.reg(a.type, r), true); x.after(at); r.def = x; var w = m.nothing(a.type, x.dst); w.after(x); return w;
    }
    /// <summary>SduRemoveNoEffectDef 10184c00: nobody reads the temporary `a` any more. An instruction that sets something else too keeps running, it only loses this target</summary>
    public static Tu unused(this Mem m, Tu a) {
        var x = a.sym.def; var d = x.dsts().First(o => o.kind is 1 or 2 && (o.sym == a.sym || o.sym.@base == a.sym.@base && o.sym.off < a.sym.off + a.sym.size && a.sym.off < o.sym.off + o.sym.size));          // FindDstSym 10069360
        if (x.dsts().All(o => o == d || aside(o) || o.kind == 1 && made(o) && reader(x, o).op == 0x577)) {
            foreach (var o in x.dsts().ToList()) { if (o == d || o.kind == 1 && o.sym.cls == 1) continue; if (!made(o)) break; var u = reader(x, o); x.drop(o); u.remove(); }          // the other branch (102b8dff, a reader that is no mark) cannot come: SduCheckSafeToRemove 10184cf0 has just refused it
            return m.useless(x);
        }
        if (x.kind == 0xc && x.op is > 0 and < 0x4f5 && !(made(d) && x.srcs().Any(o => o.kind == 1 && o.phys == d.phys))) {            // a machine instruction sets its register all the same: it only belongs to no temporary any more
            if (d.kind == 1 && !d.phys.no && d.phys.cls == 1) { d.sym = d.phys; return x; } m.nothing(m.glob(0x103f336c), d).after(x); return x;
        }
        var v = x.kind is 0xe or 0x12 ? m.tu(0) : m.variable(d.type); if (m.strip(x, d) && !v.no) x.appendDst(v); return x;
    }
    static Tu reader(Tu x, Tu o) { for (var y = x.next; !y.no; y = y.next) if (y.instr && y.srcs().Any(s => s.kind is 1 or 2 && s.sym == o.sym)) return y; return x.m.tu(0); }
    /// <summary>remove_tmpreg 100607b0: a target leaves its instruction, its temporary is free again. A machine register stays as the target, without a temporary (then the answer is no)</summary>
    public static bool strip(this Mem m, Tu x, Tu d) {
        if (d.size == d.sym.@base.size && (d == x.dst || !x.srcs().Any(o => o.kind == 1 && o.phys == d.sym))) m.free(d.sym.@base);
        if (!d.phys.no && d.phys.cls == 1) { var p = d.phys; var r = m.reg(d.type, p); m.w32(r.p + 0x28, p.p); x.replaceDst(d, r); m.w8(p.p + 0xa, m.u8(p.p + 0xa) & 0xbf); return false; } x.drop(d); return true;
    }
    /// <summary>Tuple::MakeTmpVar 100cec10: a new temporary that may be set anywhere</summary>
    /// <summary>table SymExtractOpcode 0x100025b8 (Tuple::ChangeToSym 100ce350): the opcode of an operand that is a variable, by the class of its symbol; statics and globals have another one than locals</summary>
    public static long reads(this Mem m, Sy v) => m.u32(m.at(0x100025b8 + 4 * v.cls));
    /// <summary>table SymAddressOpcode 0x10002610 (Tuple::MakeDataAddr 10048080): the opcode of the address of a variable, by its class</summary>
    public static long addresses(this Mem m, Sy v) => m.u32(m.at(0x10002610 + 4 * v.cls));
    public static Tu variable(this Mem m, long type) { var x = m.make(2, 0x4fc, type); x.sym = m.temp(type); return x; }
    /// <summary>0x577: a mark that something is set and not wanted</summary>
    static Tu nothing(this Mem m, long type, Tu a) { var x = m.make(0x14, 0x577, type); x.bd = 1; x.src = m.use(m.copy(a)); x.line = m.line; return x; }

    /// <summary>SduMoveTreeBefore 10159580, SduMoveExpr 100b7440: an instruction and all that is calculated for it go in front of `at`; the last operand first, registers of memory operands behind the others</summary>
    public static Tu moveTree(this Mem m, Tu x, Tu at) {
        x.cut(); x.before(at); return front(x);
    }
    internal static Tu front(this Tu x) {
        var at = x; foreach (bool inner in new[] { true, false }) foreach (var a in x.srcs()) if (made(a) && (a.fl & 0x80) != 0 == inner) { var d = a.sym.def; d.cut(); d.before(at); at = front(d); } return at;
    }
    /// <summary>Unlink 100b8a80: out of its list, which may be a private one without ends</summary>
    public static void cut(this Tu x) { if (!x.prev.no) x.prev.next = x.next; if (!x.next.no) x.next.prev = x.prev; x.prev = x.m.tu(0); x.next = x.m.tu(0); }
}
