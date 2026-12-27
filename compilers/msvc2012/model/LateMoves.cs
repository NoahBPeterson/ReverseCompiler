using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>PpSsaMovIndir 10078170 (19a.26): r = [place]; the readers of r take the place themselves</summary>
public static class PpSsaMovIndir {
    const long WHOLE = 5;                                   // alignment as log2 + 1: 16 bytes
    static long size(Tu o) => o.type & 0xfff;
    enum Take { no, always, writes, aligned, first, second, tied, pair, bit, vector, fused, both, table }
    /// <summary>the opcodes behind 0x2b4 stand in the compiler's own table 100789e8</summary>
    static Take rule(Mem m, long op) => op switch {
        2 or 3 or 0xa or 0xf5 or 0x16d or 0x21b or 0x29e => Take.tied, 0x12 => Take.bit, >= 0x22 and <= 0x31 or 0x76 or 0xf3 or 0xf4 or 0xf6 or 0x163 => Take.first, 0x32 or 0x2a4 => Take.pair,
        0x1e2 or 0x1e4 or 0x1e5 or 0x1e6 or 0x1e7 or 0x1e8 or 0x1ea or 0x1eb or 0x22e => Take.second,
        0x13b or 0x143 or 0x154 or 0x159 or 0x15e or 0x15f => Take.writes, 0x13c or 0x13d or 0x142 => Take.aligned, 0x15b or 0x15c or 0x15d or >= 0x160 and <= 0x162 => Take.always,
        0xaf or 0x10d or 0x12f or 0x130 or 0x13a or 0x13e or 0x140 or 0x141 or >= 0x144 and <= 0x152 or 0x155 or 0x15a or 0x168 or 0x1b2 or 0x1ce or 0x1e3 or 0x1e9 or 0x247 or 0x249 or >= 0x250 and <= 0x252 => Take.no,
        >= 0x2b5 and < 0x4d3 => m.u8(m.at(0x100789e8 + op - 0x2b5)) switch { 0 => Take.tied, 1 => Take.no, 2 => Take.aligned, 3 => Take.writes, 4 => Take.second, 5 => Take.vector, 6 => Take.fused, 7 => Take.first, 8 => Take.both, _ => Take.table },
        _ => Take.table };
    /// <summary>MscOpcodeFaultsIfNot16ByteAligned 101a77d0</summary>
    static readonly HashSet<long> strict = [.. new (int a, int b)[] { (4, 5), (8, 9), (0xb, 0xe), (0x33, 0x34), (0x37, 0x38), (0x3b, 0x3c), (0x3f, 0x40), (0x43, 0x44), (0x47, 0x48), (0x4b, 0x4c), (0x50, 0x51), (0x5a, 0x5e), (0x61, 0x63), (0x6a, 0x6d),
        (0x77, 0x78), (0xee, 0xf1), (0x131, 0x132), (0x136, 0x137), (0x13c, 0x13d), (0x142, 0x142), (0x14c, 0x14c), (0x14e, 0x14f), (0x156, 0x157), (0x164, 0x165), (0x16e, 0x16f), (0x176, 0x177), (0x19b, 0x1a7), (0x1a9, 0x1a9), (0x1ab, 0x1b1),
        (0x1c9, 0x1cd), (0x1cf, 0x1d3), (0x1d6, 0x1d6), (0x1dd, 0x1e2), (0x1e4, 0x1e8), (0x1ea, 0x1f3), (0x1f5, 0x1fc), (0x1ff, 0x1ff), (0x201, 0x201), (0x218, 0x218), (0x231, 0x246), (0x249, 0x24f), (0x253, 0x253), (0x257, 0x25e), (0x26b, 0x26f),
        (0x272, 0x275), (0x28c, 0x28d), (0x294, 0x295), (0x29f, 0x2a0), (0x2a8, 0x2ab), (0x2b6, 0x2b9), (0x2cf, 0x2d5), (0x326, 0x327), (0x32a, 0x32a), (0x338, 0x33b) }.SelectMany(p => Enumerable.Range(p.a, p.b - p.a + 1).Select(i => (long)i))];

    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])), 2);
    public static Tu? go(Tu x) {
        var (m, d, p) = (x.m, x.dst, x.src); if (m.T(0x1073c) == 1 || !Peep.physical(d) || !Ssa.operand(d) || Ssa.link(d).no || p.kind is not (2 or 6) || (p.fl & 0x100) != 0) return null;
        bool atom = (m.u32(m.T(0x850) + 0x398) & 0x40) != 0; long limit = atom ? 4 : 2, known;
        if (p.kind == 6) {
            if (p.op == 0x504 || p.@base is { no: false, kind: 7 }) return null; known = Math.Max(1, m.u8(p.p + 0x3c)); if (p.disp is > 0x7f or < -0x80 || !p.msym.no) limit = 1;
        } else known = m.u8(p.sym.p + 0x30);
        if (Peep.writes(x, p) || Uses.count(d) > limit) return null;
        for (int i = 0; i < Uses.count(d);) { var (o, u) = Uses.of(d).ElementAt(i); if (!fits(o, u)) return null; if (Uses.of(d).ElementAt(i).leaf == o) i++; }
        m.hit($"late: a load goes into {Uses.count(d)} readers"); for (int i = 0; i < Uses.count(d);) { var (o, u) = Uses.of(d).ElementAt(i); Peep.exchange(u, o, p); if (i < Uses.count(d) && Uses.of(d).ElementAt(i).leaf == o) i++; }
        var next = x.next; Peep.remove(x); return next;

        bool fits(Tu o, Tu u) {
            if ((o.fl & 0x80) != 0) return false;
            if (u.op is 0x248 or 0x316) { long lane = u.src.next.next.val; if (size(p) == 4 && (lane & 0xc0) != 0 || size(p) == 8 && (lane & 0x80) != 0) return false; } else if (size(o) != size(p)) return false;
            if (Peep.block(u) != Peep.block(x)) return false; Tu a = u.src, b = a.no ? a : a.next; long need = 1;
            if (!a.no && !b.no && Peep.physical(a) && Peep.physical(b) && !Ssa.link(a).no && Ssa.link(a) == Ssa.link(b) && (o == a || o == b)) return false;
            switch (rule(m, u.op)) {
                case Take.no: return false;
                case Take.always: break;
                case Take.aligned: need = size(u) > 16 ? WHOLE + 1 : WHOLE; goto case Take.writes;
                case Take.writes: if (!Peep.physical(u.dst)) return false; break;
                case Take.first: if (o != a) return false; break;
                case Take.second: if (o != b) return false; break;
                case Take.tied: if (!Peep.physical(u.dst) || o != b) return false; break;
                case Take.bit: if (o != a || b.kind is not (7 or 8)) return false; break;
                case Take.pair: if (o == a && !Peep.physical(b) && b.kind is not (7 or 8) || o == b && !Peep.physical(a)) return false; break;
                case Take.vector: need = WHOLE; goto case Take.fused;
                case Take.fused: if (Uses.count(d) > 1 || !(o == b ? Peep.physical(b.next) : o == b.next && Peep.physical(b))) return false; break;
                case Take.both: if (Uses.count(d) > 1 || !(o == a ? Peep.physical(b) : o == b && Peep.physical(a))) return false; break;
                default: if (!general(u, o, a, b, atom)) return false; break;
            }
            if (strict.Contains(u.op)) need = Math.Max(need, WHOLE); if (known < need) { m.hit("late: a load stays, the place may not be aligned"); return false; }
            return !Peep.changed(x.next, u.prev, p);
        }
    }
    static bool general(Tu u, Tu o, Tu a, Tu b, bool atom) {
        var m = u.m; if (u.op is 0 or > 0x4f4) return false; long w = m.u32(m.at(0x10009fd8 + 8 * u.op)), w2 = m.u32(m.at(0x10009fdc + 8 * u.op)), n = m.u8(m.at(0x1000db60 + u.op));
        if ((w & 0x20000) != 0 || (w2 & 0x20) != 0 || (w & 0x4086000) == 0 || n < 2) return false;
        if ((w2 & 0x80) != 0) return o == b.next || fused(u, o, b);
        if (((w & 0x80000040) != 0 || n > 2) && b.kind is not (7 or 8)) return o == b || swapped(u, o, a, b, w);
        return (w & 0x800) != 0 && (atom || (u.type >> 12 & 0x1f) != 5) && o == a;
    }
    /// <summary>PpSsaCanSwapFMA3Srcs 1021f130 with MscMoveFMA3Src3 101d60d0: the loaded value of a fused multiply-add stands second and changes places with the third;
    /// the opcodes come in groups of three (132, 213, 231), the first two of a group change into each other, the last multiplies the two and stays</summary>
    static bool fused(Tu u, Tu o, Tu b) {
        var c = b.next; if (o != b || !Peep.physical(c) || !Ssa.operand(c) || Ssa.link(c).no || Ssa.link(c) == Ssa.link(b)) return false;
        var m = u.m; m.hit("late: a fused multiply-add gives its load the last place"); Uses.remove(u); var r = c.next; u.src.next = c; c.next = b; b.next = r;
        long k = (u.op - 0x486) % 3; if (k != 2) u.op += k == 0 ? 1 : -1; Uses.add(u); return true;
    }
    /// <summary>PpSsaCanSwapSrcs 10079530: only three-operand forms whose sources may change places</summary>
    static bool swapped(Tu u, Tu o, Tu a, Tu b, long w) {
        var m = u.m; if ((w & 0x1000) == 0 || (w & 0x80000040) != 0 || o != a || !Peep.physical(b) || !Ssa.operand(b) || Ssa.link(b).no || Ssa.link(a) == Ssa.link(b)) return false;
        if ((w & 0x10000000) != 0 && (u.dst.type >> 12 & 0x1f) is 0xc or 0xd or 0xe && size(u.dst) < 0x11) return false;
        if (size(u) < 16 && u.op is >= 0xb and <= 0xe or 0x16e or 0x16f or 0x2b6 or 0x2b7 or >= 0x2e2 and <= 0x2e5 or 0x34b or 0x34c or 0x3e8 or 0x3e9) return false;
        m.hit("late: the sources change places for a load"); Uses.remove(u); u.swap(); Uses.add(u); return true;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b, 2);
}

/// <summary>PpSsaMovMinusOne 100762b0 and PpSsaMovZero 10076230 (19a.31): r = -1 is r |= -1, r = 0 is r &amp;= 0 where nobody needs the flags</summary>
public static class PpSsaMovMinusOne {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0]), true));
    public static Tu? go(Tu x, bool ones) {
        var (m, d, c) = (x.m, x.dst, x.src); long n = x.type & 0xfff; if (c.kind != 7 || n == 1 || m.T(0xdd08) != 0 && !Peep.physical(d)) return null;
        if (ones ? !(c.val == -1 || n == 4 && c.val == 0xffffffff || n == 2 && c.val == 0xffff) : c.val != 0) return null; if (Peep.flags(x) || (d.fl & 0x100) != 0) return null;
        m.hit(ones ? "late: or with -1" : "late: and with 0"); Uses.remove(x); var a = m.use(d); a.next = c; x.src = a; m.regsOf(x, a); m.w32(a.p + 0x18, 0); Uses.flags(x); Uses.add(x); x.op = m.vex(ones ? 0x16d : 0xa); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}
public static class PpSsaMovZero {
    public static void run(Mem m) => Peep.done(m, PpSsaMovMinusOne.go(m.tu(m.arg[0]), false));
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaSwapMovs 10076110 (19a.32): of two constants the one for the older registers comes first</summary>
public static class PpSsaSwapMovs {
    public static void run(Mem m) => m.answer = go(m.tu(m.arg[0])) ? 1 : 0;
    static bool late(Tu o) => o.phys.@base.id is >= 9 and <= 0x10;
    public static bool go(Tu x) {
        if (!Peep.physical(x.dst) || x.src.kind != 7 || (x.type & 0xfff) < 4 || !late(x.dst)) return false; var n = x.next; while (!n.no && !n.instr) { if (n.kind == 0x19) return false; n = n.next; } if (n.no) return false;
        if (n.op == 0x13b ? n.src.kind != 7 || (n.type & 0xfff) < 4 : n.op != 0x2b5 || !Peep.physical(n.src) || !Peep.physical(n.src.next) || n.src.phys.id != n.src.next.phys.id) return false;
        if (!Peep.physical(n.dst) || late(n.dst)) return false; x.m.hit("late: a constant for a low register goes first"); n.cut(); n.before(x); return true;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => ((a.answer != 0) != (b.answer != 0) ? new[] { $"answer: model {a.answer}, real {b.answer}" } : []).Concat(Flow.compare(a, b)).Concat(Uses.check(a, b));
}

/// <summary>PpSsaMoveUseUp 100763a0 (19a.29): r = s or r = constant with one reader: the reader comes up and reads s itself</summary>
public static class PpSsaMoveUseUp {
    static long size(Tu o) => o.type & 0xfff;
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var (m, d, s) = (x.m, x.dst, x.src); if (m.T(0x1073c) == 1 || !Peep.physical(d) || !Ssa.operand(d) || Ssa.link(d).no || !Peep.physical(s) && s.kind != 7 || x.op is 0x151 or 0x33c && size(d) < 8 || Uses.count(d) != 1) return null;
        var (o, u) = Uses.of(d).First(); if (Peep.block(u) != Peep.block(x) || size(u) > size(x) || (u.type >> 12 & 0x1f) == 5) return null; if (x.op == 0x161 && (size(u) > size(s) || (o.fl & 0x80) != 0)) return null;
        if (!u.instr || u.kind != 0xc || u.op is 0x529 or 0x52a || u.dst is not { no: false } e || !Ssa.operand(e) || Ssa.link(e).no) return null;
        if (s.kind == 7 ? s.val > 0xff || !takes(u, o, s) : !Clean.register(u, o)) return null; if (x.next != u && !MscConvertVolatileOps.movable(m, x.next, u.prev, u)) return null;
        m.hit(s.kind == 7 ? "late: a reader comes up to its constant" : "late: a reader comes up to its copy"); u.cut(); u.after(x); var c = m.copy(s); m.w32(c.p + 0x14, m.u32(s.p + 0x14)); m.w32(c.p + 0x18, m.u32(s.p + 0x18));
        m.retype(c, 0, o.type); Peep.exchange(u, o, c); Peep.remove(x); return u;
    }
    /// <summary>MdmCanReplaceRegWithImmed 101a5250</summary>
    public static bool takes(Tu u, Tu o, Tu c) {
        long v = c.val; if (v is < int.MinValue or > int.MaxValue || (o.fl & 0x80) != 0) return false; bool word = (u.m.u32(u.m.T(0x850) + 0x398) & 0x40) == 0 && size(c) != 2 && size(o) == 2;
        return u.op switch { 3 or 0xa or 0x16d or 0x29e or 0x2b5 => o == u.src.next && !(word && v is < -128 or > 127), 0x21a or 0x288 or 0x28a => o == u.src.next && v > 0 && v < size(o) * 8, 0x13b => !word, _ => false };
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaTryRemoveMOV 10077f70 (19a.27): r1 = r2; the instruction that makes r2 writes r1 at once</summary>
public static class PpSsaTryRemoveMOV {
    static long size(Tu o) => o.type & 0xfff;
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var (m, d, s) = (x.m, x.dst, x.src); if (m.T(0x1073c) == 1 || !Peep.physical(d) || !Peep.physical(s) || d.next is { no: false, kind: 1 } || (m.u32(m.func + 0xe8) & 0x4000000) != 0 && d.phys.p == m.u32(m.func + 0x7c)) return null;
        if (d.phys.@base != s.phys.@base) return rewritten(x, s, d) ? x : null;
        if (!Peep.move(x) || size(s) != size(d) || d.phys.off != s.phys.off || !Ssa.operand(s) || Ssa.link(s).no || !Ssa.operand(d) || Ssa.link(d).no || Peep.definition(s).no) return null; m.hit("late: a register moved to itself"); var value = Ssa.link(s);
        for (int i = 0; i < Uses.count(d);) { var (o, u) = Uses.of(d).ElementAt(i); Uses.remove(u); m.w32(o.p + 0x18, value.p); Uses.add(u); if (i < Uses.count(d) && Uses.of(d).ElementAt(i).leaf == o) i++; }
        var next = x.next; Peep.remove(x); return next;
    }
    /// <summary>PpSsaCanRewrite 10078f20: can the instruction that makes the value of `s`, a source of x, write the register of `t` instead? If yes it does so afterwards</summary>
    internal static bool rewritten(Tu x, Tu s, Tu t) {
        var m = x.m; if (!Ssa.operand(s) || Ssa.link(s).no || Peep.definition(s) is not { no: false } v) return false; var d = Ssa.link(s); if (size(d) < size(s) || Peep.block(v) != Peep.block(x)) return false;
        Sy r = t.phys.@base, whole = Write.part(r, (int)size(d) * 8, 0)!; if (d.phys.id == whole.id) return true; long op = v.op; if (op is 0 or > 0x4f4 || Uses.count(d) != 1) return false;
        long w = m.u32(m.at(0x10009fd8 + 8 * op)); bool swaps = (w & 0x1000) != 0;
        if ((w & 0x40) == 0) {
            if (m.u8(m.at(0x10006910 + 11 * op)) != 0) return false;
            if ((w & 0x10000000) != 0 && ((d.type >> 12 & 0x1f) is 0xc or 0xd or 0xe && size(d) < 0x11 || (w & 0x800) != 0 && m.u8(m.at(0x1000db60 + op)) == 2 && v.src.next is { no: false } b && Phys.xmm(b) && Ssa.operand(b) && !Ssa.link(b).no)) return false;
            if (op is 0x13b or 0x161 && (v.dst is { kind: 6, op: 0x504 } || v.src is { kind: 6, op: 0x504 }) || touched(v.next, x.prev, t)) return false; m.hit("late: the result goes to its place at once");
        } else {
            bool pair = op is 0x126 or 0x2b2 or 0x2b3; int place = op is >= 0x22 and <= 0x31 ? 3 : 1; if (pair && d == v.dst.next) place = 2; else if (d != v.dst) return false; var a = v.srcs().ElementAt(place - 1); var c = v.src.next;
            if (swaps && Peep.physical(c) && c.phys.id == whole.id) { if (touched(v.next, x.prev, t)) return false; m.hit("late: the sources change places, the second has the register"); turn(v); }
            else {
                if (touched(v, x.prev, t)) return false; if (rewritten(v, a, t)) m.hit("late: the register goes up the chain"); else if (swaps && Peep.physical(c = v.src.next) && rewritten(v, c, t)) { m.hit("late: the register goes up through the second source"); turn(v); }
                else { if (op is not (3 or 0x29e or 0x75 or 0xf7) || !lea(v)) return false; whole = Write.part(r, (int)size(d) * 8, 0)!; }
            }
        }
        d.phys = whole; s.phys = Write.part(r, (int)size(s) * 8, 0)!; return true;
    }
    static void turn(Tu v) { Uses.remove(v); v.swap(); Uses.add(v); }
    /// <summary>ItfUseOrDefInRange 10160b40</summary>
    internal static bool touched(Tu a, Tu b, Tu o) { for (var end = b.next; a != end; a = a.next) if (a.instr && (a.srcs().Any(s => s.meets(o)) || a.dsts().Any(d => d.meets(o)))) return true; return false; }
    /// <summary>PpSsaRetypeReg 1008e190</summary>
    internal static void resize(Tu o, long type) { if (size(o) == (type & 0xfff)) return; o.phys = Write.part(o.phys.@base, (int)(type & 0xfff) * 8, 0)!; o.m.retype(o, 0, type); }
    /// <summary>PpSsaRewriteByLea 100e7fc0 (19a.28)</summary>
    public static bool lea(Tu v) {
        var m = v.m; var f = v.dsts().First(o => o.kind == 1 && Free.over(o.phys, m.sy(m.T(0x113f4) + 0x89e4))); if (Uses.count(f) != 0) return false; Tu a = v.src, b = a.next; long c; bool number = !b.no && b.kind == 7;
        switch (v.op) {
            case 3: if (!number && !Peep.physical(b)) return false; c = number ? b.val : 0; if (m.T(0x115ac) != 0 && Peep.physical(a) && !number && a.phys.id != b.phys.id && low(a) && low(b)) return false; break;
            case 0xf7: c = 1; break; case 0x75: c = -1; break;
            case 0x29e: if (!number) return false; c = unchecked(-b.val); break;
            default: c = 0; break;
        }
        if (c is < int.MinValue or > int.MaxValue) return false; long cls = v.type >> 12 & 0x1f; if (size(v) < 8) { long wide = Phys.type(cls, 8); resize(a, wide); if (!b.no && Peep.physical(b)) resize(b, wide); }
        long type = size(v) < 4 ? Phys.type(cls, 4) : v.type; Tu e, from = Ssa.link(a);
        if (b.no || number) { m.hit("late: lea for an addition of a constant"); e = m.ea(5, 0x4fe, type, null, a, m.tu(0), c, 1); clear(e.@base, from); } else { m.hit("late: lea for an addition"); var other = Ssa.link(b); e = m.ea(5, 0x4ff, type, null, b, a, c, 1); clear(e.@base, other); clear(e.index, from); }
        Uses.remove(v); v.dropDst(f); if (!b.no) v.drop(b); v.replace(v.src, e); Uses.add(v); v.op = m.vex(0x114); resize(v.dst, type); v.type = type; return true;
        static bool low(Tu o) => o.phys.id is 6 or 0x16 or 0xe or 0x1e; void clear(Tu o, Tu to) { m.w32(o.p + 0x14, 0); m.w32(o.p + 0x18, to.p); }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaFoldMemOpEq 10185610 (19a.33): load, change, store of one place is one instruction on the place</summary>
public static class PpSsaFoldMemOpEq {
    static long size(Tu o) => o.type & 0xfff;
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    static bool memory(Tu o) => !o.no && o.kind is 2 or 6;
    /// <summary>MatchPatternHelper 10185a00: the operand was loaded from the place, for this one use</summary>
    static Tu loaded(Tu o, Tu place) {
        var none = o.m.tu(0); if (o.no || !Ssa.operand(o) || Ssa.link(o).no) return none; var l = Ssa.link(Ssa.link(o)); if (!(Peep.move(l) && l.dst.kind == 1 || l.op is 0x13b or 0x153 or 0x158 or 0x15b or 0x15d or 0x160 or 0x162 && Peep.physical(l.dst)) || !memory(l.src)) return none;
        return l.src.cmp(place) == 0 && Uses.count(Ssa.link(o)) == 1 && !l.effect(true) ? l : none;
    }
    public static Tu? go(Tu s) {
        var (m, p, r) = (s.m, s.dst, s.src); if (!Ssa.operand(r) || Ssa.link(r).no || s.effect(true) || p.op == 0x504) return null; var d = Ssa.link(r); var x = Ssa.link(d);
        if (x.op is not (3 or 0xa or 0x75 or 0xf7 or 0x16c or 0x16d or 0x29e or 0x2b5) || Uses.count(d) != 1) return null; Tu a = x.src, b = a.next, l = memory(b) ? m.tu(0) : loaded(a, p); bool turn = false;
        if (l.no) { if (!b.no && Peep.physical(b)) l = loaded(b, p); if (l.no && !(memory(b) && p.cmp(b) == 0)) return null; turn = true; if ((m.u32(m.at(0x10009fd8 + 8 * x.op)) & 0x1000) == 0) return null; }
        if (Peep.block(x) != Peep.block(s) || PpSsaTryRemoveMOV.touched(x.next, s.prev, p) || !l.no && (!Peep.reaches(l.src, l, x) || l.src.op == 0x504)) return null;
        if (size(x) > size(p)) { var o = turn ? a : b; if (!o.no && Peep.physical(o) && Write.partOf(o.phys, (int)size(p) * 8, (int)o.phys.off) is null) return null; }
        else if (size(x) < size(p)) { if (x.op != 0xa || turn || size(x) != 4 || b.kind != 7 || b.val < 0) return null; m.hit("late: and with 4 bytes becomes one with 8"); }
        m.hit(l.no ? "late: change and store become one" : turn ? "late: load, change (second source), store become one" : "late: load, change, store become one");
        Uses.remove(x); Uses.remove(s); if (!l.no) Uses.remove(l); if (turn) x.swap(); if (!l.no) { var place = l.src; l.drop(place); place.fl &= ~0x40L; x.replace(x.src, place); l.remove(); }
        if (Ssa.operand(p) && !Ssa.link(p).no) { s.dropDst(p); p.fl &= ~0x40L; x.replaceDst(x.dst, p); m.w32(p.p + 0x18, x.p); if (p.kind == 2 && !p.sym.def.no) p.sym.def = x; } else x.replaceDst(x.dst, p); s.remove();
        if (size(x.dst) != size(x)) { x.type = x.type & ~0xfffL | size(x.dst); if (x.src.next is { no: false } o) m.retype(o, Peep.physical(o) ? o.phys.off / 8 : 0, x.type); } Uses.add(x); return x.prev;
    }
    public static IEnumerable<string> check(Mem a, Mem b) { b.answer &= 0xff; return Peep.check(a, b); }                                 // the routine answers with one byte
}
