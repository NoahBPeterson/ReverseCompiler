using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Chapter 15: which values may live in a register. A candidate has a record of 0x18 bytes at +0x38 of its symbol: +0 its number (0: none), +4 the numbers of all parts of a variable others can reach, +8 how often it is written, +0xc for a constant its
/// register symbol. As long as it has no register of its own the operand points to one made-up register, T+0xdf34</summary>
public static class Grg {
    public const int REG = 1, SYM = 2, ADDRESS = 3, CODE = 4, INDIR = 6, CONST = 7, SETS = 0xb, CALL = 0xe, BRANCH = 0x11, LABEL = 0x1a, DEAD = 0x577, LEA = 0x114, MOV = 0x13b;
    public static long mark(Mem m) => m.tls + 0xdf34; public static bool open(Tu o) => o.kind == REG && o.phys.p == mark(o.m); public static long record(Sy v) => v.m.u32(v.p + 0x38); public static long number(Sy v) => record(v) is var r && r != 0 ? v.m.u32(r) : 0;
    public static Sy map(Sy v) => v.m.sy(v.m.u32(v.p + 0x3c)); public static Sy stands(Sy v) => map(v) is { no: false } w ? w : v; public static IEnumerable<Sy> parts(Sy v) { for (var y = v.@base; !y.no; y = y.part) yield return y; }
    public static bool over(Sy a, Sy b) => a.off < b.off + b.size && b.off < a.off + a.size; public static long K(long t) => t >> 12 & 0x1f; public static bool vector(long t) => K(t) is >= 0xc and <= 0xe && (t & 0xfff) <= 16;
    public static long give(Sy v, long n) { long r = v.m.alloc(0x18); v.m.w32(v.p + 0x38, r); v.m.w32(r, n); return r; }

    /// <summary>GrgNewGlobreg 10188eb0: a register symbol for a candidate. Its number goes into the set of its kind of register</summary>
    public static Sy register(Sy v) {
        var m = v.m; v = stands(v); long T = m.tls, g = m.T(0xdf20); if (g == 0) { g = m.alloc(100); m.w32(g + 0x20, m.T(0xdf98)); m.w32(T + 0xdf98, m.T(0xdf98) + 1); } else m.w32(T + 0xdf20, m.u32(g + 0x34));
        var s = m.sy(g); m.w8(g + 9, m.u8(g + 9) | 1); m.w32(g + 4, v.p); s.@base = s; s.cls = 2; long n = s.id; m.put(m.T(0xdf00 + m.glob(0x10001670 + K(v.type) * 4) * 4), n); long at = T + 0xca20 + (n & 0x3ff) * 4; m.w32(g + 0x34, m.u32(at)); m.w32(at, g); return s;
    }
    /// <summary>MscIsFloatOrVectorConstant 10068180 with MscIsVectorZero 100caad0: is the operand a constant of the program that is zero?</summary>
    public static bool zero(Tu o) => bytes(o) is { } v && Array.TrueForAll(v, b => b == 0);
    /// <summary>MscIsFloatOrVectorConstant 10068180: the bytes of a constant of the program</summary>
    public static (long, long)? known(Tu o) => bytes(o) is not { } v ? null : v.Length < 16 ? (v.Length == 4 ? BitConverter.ToInt32(v, 0) : BitConverter.ToInt64(v, 0), 0) : (BitConverter.ToInt64(v, 0), BitConverter.ToInt64(v, 8));
    /// <summary>MscIsFloatOrVectorConstant 10068180: 4 or 8 bytes of a real constant, or all 16 or 32 bytes of a vector constant the operand begins with (also when the operand itself is only 16 bytes of 32); an operand of 32 bytes is never one</summary>
    public static byte[]? bytes(Tu o) {
        var m = o.m; if (o.kind is not (REG or SYM) || o.sym.no || !(K(o.type) == 5 || vector(o.type) && o.size <= 16)) return null; long f = m.u32(o.sym.@base.p + 4), n = o.size; if (f == 0) return null;
        if (n is 4 or 8) for (long e = m.glob(0x103e8008); e != 0; e = m.u32(e)) if (m.u32(e + 0x14) == f && m.u32(e + 0x18) == o.sym.off && m.u32(e + 0x10) == n) return n == 4 ? BitConverter.GetBytes((float)BitConverter.Int64BitsToDouble(m.i64(e + 4))) : BitConverter.GetBytes(m.i64(e + 4));
        long all = o.sym.@base.size; return all is 16 or 32 && o.sym.off == o.sym.@base.off ? vector(m, f, all) : null;
    }
    /// <summary>MscIsXmmConst 100f4f00, MscIsYmmConst 101d6060: the content of the vector constant with this front-end record</summary>
    public static byte[]? vector(Mem m, long f, long n) {
        for (long e = m.glob(n == 16 ? 0x103e800c : 0x103e8014); e != 0; e = m.u32(e)) if (m.u32(e + 8 + n) == f) { var v = new byte[n]; for (int i = 0; i < n; i += 8) BitConverter.GetBytes(m.i64(e + 8 + i)).CopyTo(v, i); return v; }
        return null;
    }
    /// <summary>MscIsTupCopy 10067fe0</summary>
    public static bool copy(Tu x) {
        if (x.op is MOV or 0x13c or 0x13d or 0x142 or 0x143 or 0x15e or 0x15f or 0x326 or 0x327 or 0x32a or 0x32b or 0x344 or 0x345) return true; long n = x.type & 0xfff;
        return x.op is 0x154 or 0x159 or 0x33e or 0x342 && n < 16 || x.op is 0x151 or 0x33c && n < 16 && !x.dst.no && !x.src.no && real(x.dst.type) && real(x.src.type);
    }
    static bool real(long t) => K(t) == 5 || K(t) is >= 0xc and <= 0xe;

    /// <summary>MscCanReplaceMemWithReg 10074bf0, first and second part: these instructions exist for memory only</summary>
    public static bool either(Tu x) => x.op is 0 or >= 0x4f5 || !(x.op is 0x1e or >= 0xe7 and <= 0xea or 0x10d or 0x10e or 0x118 or 0x11a or 0x145 or 0x146 or 0x148 or 0x149 or >= 0x14c and <= 0x150 or >= 0x1d7 and <= 0x1dc or >= 0x226 and <= 0x229 or 0x22f or 0x230 or 0x249 or 0x287 or 0x28e
        or 0x2c2 or 0x2c3 or >= 0x2c5 and <= 0x2ca or >= 0x2ea and <= 0x2ec or 0x317 or >= 0x31a and <= 0x31d or >= 0x32d and <= 0x330 or >= 0x332 and <= 0x335 or >= 0x338 and <= 0x33b or 0x33f or 0x343 or 0x3db or >= 0x4c5 and <= 0x4c9 or >= 0x4cf and <= 0x4d2 or 0x4e8 or 0x4ef);
    /// <summary>CmdFlagOpeq 100d28a0: the operands that have to be one register get the same number in the low four bits of their flags</summary>
    public static void tie(Tu x) {
        void put(Tu o, long clear, long n) => o.fl = o.fl & ~clear | n;
        if (x.op == 0x51b) { if (x.src.val == 0xb9d) { put(x.dst, 0xf, 2 | x.dst.fl & 2); put(x.src.next, 0xf, 2 | x.src.next.fl & 2); } return; }
        if (x.op is <= 0 or > 0x4f4 || (x.m.glob(0x10009fd8 + x.op * 8) & 0x40) == 0) return;
        if (x.op is >= 0x22 and < 0x32) { put(x.dst, 0xe, 1); put(x.src.next.next, 0xc, 3); return; }
        if (x.op is 0x126 or 0x2b2 or 0x2b3) { if (x.src.kind == REG) { put(x.dst, 0xe, 1); put(x.src, 0xe, 1); } put(x.dst.next, 0xd, 2); put(x.src.next, 0xd, 2); return; }
        if (x.src.kind == REG) { put(x.dst, 0xe, 1); put(x.src, 0xe, 1); }
    }
    /// <summary>GrgChangeRegToImmed 1019c650: a constant that was to live in a register is one again</summary>
    public static Tu constant(Tu x, Tu o, Sy v) { var m = x.m; var k = m.tu(m.u32(v.p + 0x2c)); Tu c; if (k.kind == CONST) c = m.num(o.type, k.val); else c = m.copy(k); x.replace(o, c); return x.srcs().First(s => s.kind == c.kind && (s == c || s.p == c.p)); }

    public static Sy candidate(Mem m, long k) => m.sy(m.u32(m.T(0xdf9c) + k * 4));
    public static void set(Mem m, long at, IEnumerable<long> what) { long s = m.emptySet(9); m.fill(s, [.. what]); m.w32(at, s); }
    /// <summary>Tuple::ChangeToSym 100ce350: an operand goes back to memory</summary>
    public static void memory(Tu o) { var m = o.m; m.w32(o.p + 0x28, 0); m.w8(o.p + 0xc, SYM); o.op = o.sym.cls is >= 3 and <= 6 ? 0x4fc : 0x4fd; }
    /// <summary>MscFixUpAlignmentAndSizeMismatch 100ccea0 (15.35): a variable in memory that is not aligned well enough for the instruction goes through a register</summary>
    public static void fit(Tu x) {
        var m = x.m; if (x.op is <= 0 or > 0x4f4) return; bool first = (m.glob(0x10009fd8 + x.op * 8) & 0x800) != 0; long n = unchecked((sbyte)m.u8(m.at(0x1000db60) + x.op)); Tu o = first ? x.dst : x.src, next = o.no ? o : first ? x.src : o.next;
        for (long i = 0; i < n && !o.no; i++, o = next, next = o.no ? o : o.next) {
            if (o.kind != SYM || fits(x.op, o.sym, n) && (x.op != 0x1b2 || o != x.dst || o.size == 2) && (x.op is not (0x250 or 0x375) || o != x.dst || o.size == 1)) continue;
            m.hit("a variable is not aligned for this"); var t = new Lowering(m).fresh(o.type); if (o == x.dst) { var y = m.ins(Lowering.by(o.type, false), o.type, m.copy(o), m.tu(0), t); y.after(x); x.replaceDst(o, m.copy(t)); } else { m.ins(Lowering.by(o.type, false), o.type, t, x, m.copy(o)); x.replace(o, m.copy(t)); } return;
        }
    }
    /// <summary>MscCheckSymAlignmentConstraint 100ccf80 with MscOpcodeFaultsIfNotAligned 101a77b0</summary>
    static bool fits(long op, Sy v, long operands) => fits(op, v, operands, v.align);
    internal static bool fits(long op, Sy v, long operands, long align) {
        long t = v.type, n = v.size; if (n < 16) { if (!(vector(t) || K(t) == 5)) return true; n = 16; if ((t == 0xe020 || K(t) == 0xe && (t & 0xfff) <= 16) && (v.m.glob(0x10009fd8 + op * 8) & 0x4000000) != 0 && operands >= 3) return false; }
        long a = 0; for (long u = n >> 1; u != 0; u >>= 1) a++; return a + 1 <= align || (n > 16 ? op is not (0x326 or 0x327 or 0x32a or 0x338 or 0x33a or 0x33b) : !faults(op));
    }
    static bool faults(long op) => op is 4 or 5 or 8 or 9 or >= 0xb and <= 0xe or 0x33 or 0x34 or 0x37 or 0x38 or 0x3b or 0x3c or 0x3f or 0x40 or 0x43 or 0x44 or 0x47 or 0x48 or 0x4b or 0x4c or 0x50 or 0x51 or >= 0x5a and <= 0x5e or >= 0x61 and <= 0x63 or >= 0x6a and <= 0x6d or 0x77 or 0x78
        or >= 0xee and <= 0xf1 or 0x131 or 0x132 or 0x136 or 0x137 or 0x13c or 0x13d or 0x142 or 0x14c or 0x14e or 0x14f or 0x156 or 0x157 or 0x164 or 0x165 or 0x16e or 0x16f or 0x176 or 0x177 or >= 0x19b and <= 0x1a7 or 0x1a9 or >= 0x1ab and <= 0x1b1 or >= 0x1c9 and <= 0x1cd or >= 0x1cf and <= 0x1d3 or 0x1d6
        or >= 0x1dd and <= 0x1e2 or >= 0x1e4 and <= 0x1e8 or >= 0x1ea and <= 0x1f3 or >= 0x1f5 and <= 0x1fc or 0x1ff or 0x201 or 0x218 or >= 0x231 and <= 0x246 or >= 0x249 and <= 0x24f or 0x253 or >= 0x257 and <= 0x25e or >= 0x26b and <= 0x26f or >= 0x272 and <= 0x275 or 0x28c or 0x28d or 0x294 or 0x295 or 0x29f or 0x2a0
        or >= 0x2a8 and <= 0x2ab or >= 0x2b6 and <= 0x2b9 or >= 0x2cf and <= 0x2d5 or 0x326 or 0x327 or 0x32a or >= 0x338 and <= 0x33b;

    // ---------------------------------------------------------------- comparing
    static string name(Tu o) { var v = o.sym; if (v.no) return "-"; string s = v.cls == 0xd ? "c" + number(v) : v.cls == 0xc ? "set" : v.id.ToString(); return o.phys.no ? s : open(o) ? s + "?" : s + "=" + o.phys.cls + "." + o.phys.id; }
    public static IEnumerable<string> operands(Mem a, Mem b) {
        foreach (var s in Flow.compare(a, b)) yield return s;
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) foreach (var (o, q) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) { if (o.kind == REG && q.kind == REG && name(o) != name(q)) yield return $"operand of {x.op:x}: model {name(o)}, real {name(q)}"; if ((o.fl & 0xf) != (q.fl & 0xf) && o.kind == REG) yield return $"tie in {x.op:x}: model {o.fl & 0xf}, real {q.fl & 0xf}"; }
    }
    public static IEnumerable<string> sets(Mem a, Mem b, params long[] at) { foreach (var (x, y) in a.blocks().Zip(b.blocks())) foreach (long f in at) { var p = a.members(a.u32(x.p + f)).ToHashSet(); var q = b.members(b.u32(y.p + f)).ToHashSet(); if (!p.SetEquals(q)) yield return $"block {x.id} +{f:x}: only model {string.Join(",", p.Except(q).Take(9))}; only real {string.Join(",", q.Except(p).Take(9))}"; } }
    public static IEnumerable<string> candidates(Mem a, Mem b) {
        string text(Mem m, long s) { var v = m.sy(s); var c = m.tu(m.u32(s + 0x2c)); return $"{number(v)} type {v.type:x} kind {c.kind} {(c.kind == CONST ? c.val : c.sym.cls is 7 or 8 ? c.sym.id : 0)} b9 {v.b9 & 0x10:x} align {v.align} in {m.u32(m.u32(record(v) + 0xc) + 0x20)}"; }
        IEnumerable<string> chain(Mem m, long at) { for (long e = m.T(at); e != 0; e = m.u32(e)) yield return text(m, m.u32(e + 4)); }
        for (long i = 0; i < 64; i++) { string p = string.Join("; ", chain(a, 0xdfa0 + i * 4)), q = string.Join("; ", chain(b, 0xdfa0 + i * 4)); if (p != q) yield return $"constants {i}: model {p} | real {q}"; }
        foreach (long o in new[] { 0xdf98L, 0xe0a4 }) if (a.T(o) != b.T(o)) yield return $"T+{o:x}: model {a.T(o)}, real {b.T(o)}"; for (long i = 0; i < 8; i++) if (!a.members(a.T(0xdf00 + i * 4)).SequenceEqual(b.members(b.T(0xdf00 + i * 4)))) yield return $"registers of kind {i}";
    }
    public static IEnumerable<string> variables(Mem a, Mem b) {
        var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id); string set(Mem m, Sy v) => record(v) is var r && r != 0 ? string.Join(",", m.members(m.u32(r + 4))) : "";
        foreach (var v in a.symbols()) if (v.cls != 0x10) {
            if (!B.TryGetValue(v.id, out var w)) { yield return $"symbol {v.id} is not there"; continue; }
            if (number(v) != number(w)) yield return $"number of {v.id}: model {number(v)}, real {number(w)}"; if ((map(v).no ? 0 : map(v).id) != (map(w).no ? 0 : map(w).id)) yield return $"wider part of {v.id}: model {(map(v).no ? 0 : map(v).id)}, real {(map(w).no ? 0 : map(w).id)}";
            if (set(a, v) != set(b, w)) yield return $"parts of {v.id}: model {set(a, v)}, real {set(b, w)}"; foreach (long f in new[] { 0x40L, 0x44 }) if (a.u8(v.p + f) != b.u8(w.p + f)) yield return $"symbol {v.id} +{f:x}: model {a.u8(v.p + f)}, real {b.u8(w.p + f)}"; if ((a.u8(v.p + 0xa) & 2) != (b.u8(w.p + 0xa) & 2)) yield return $"symbol {v.id} +a";
        }
    }
}

/// <summary>CmdIdentifyImmedCandidates 10067bc0 (ch15 15.2): constants and addresses that may live in a register</summary>
public static class CmdIdentifyImmedCandidates {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.candidates(a, b)).Concat(written(a, b));
    static IEnumerable<string> written(Mem a, Mem b) { foreach (var (v, w) in a.symbols().Zip(b.symbols())) if (v.cls != 0x10 && a.u32(v.p + 0x40) != b.u32(w.p + 0x40)) yield return $"symbol {v.id} +40: model {a.u32(v.p + 0x40)}, real {b.u32(w.p + 0x40)}"; }
    public static void run(Mem m) => all(m);
    public static long all(Mem m) {
        long n = 1; foreach (var b in m.blocks()) if (b.list().Count(x => x.instr) > 4000) { m.hit("constants: a very long block"); b.fl |= 0x40000000; }
        foreach (var v in m.symbols()) if (v.cls != 0x10) m.w32(v.p + 0x40, 0);
        foreach (var b in m.blocks()) foreach (var x in b.list().ToList()) {
            if (!x.instr) continue; if (handler(m, x)) { m.hit("constants: not in a handler"); continue; }
            foreach (var o in x.dsts()) {
                long k = Grg.K(o.type), z = o.size; if (k is >= 0xc and <= 0xe && z <= 16 ? z == 16 : k != 5 && z == 8) continue; if (o.kind == Grg.REG ? !o.phys.no && o.phys.cls != 2 : o.kind != Grg.SYM) continue;
                if (z < o.sym.@base.size && o.sym.cls != 3) m.w32(o.sym.@base.p + 0x40, 1);
            }
            if (x.op == Grg.LEA || (b.fl & 0x40000000) != 0) continue;
            foreach (var o in x.srcs().ToList()) {
                if (o.kind == Grg.CONST && (o.fl & 0x80) == 0) { if (allowed(m, x) && !(m.T(0xdd08) != 0 && (x.size < 4 || x.op != Grg.MOV && o.val is >= -128 and < 128))) { m.hit("constants: a number"); take(m, x, o, ref n); } }
                else if (o.kind is Grg.ADDRESS or Grg.CODE) { if (x.kind is not (Grg.CALL or Grg.BRANCH)) { m.hit("constants: an address"); take(m, x, o, ref n); } }
                else if (!Grg.copy(x) && Grg.zero(o)) { m.hit("constants: a real zero"); var y = m.tmp(0x510, o.type, x, m.copy(o)); var t = y.dst; new Lowering(m).tuple(y); x.replace(o, m.copy(t)); }
            }
        }
        return n;
    }
    /// <summary>the region an instruction stands in; try bodies count as what is around them</summary>
    static bool handler(Mem m, Tu x) {
        long r = m.u32(x.p + 0x1c); for (var t = x.next; r == 0 && !t.no; t = t.next) if (t.instr || t.kind == Grg.LABEL) r = m.u32(t.p + 0x1c); for (var t = x.prev; r == 0 && !t.no; t = t.prev) if (t.instr || t.kind == Grg.LABEL) r = m.u32(t.p + 0x1c);
        while (r != 0 && m.u32(r + 4) == 3) r = m.u32(r + 0x10); return r != 0 && m.u32(r + 4) != 2;
    }
    /// <summary>CmdCanEnregImmed 1018dac0: may this instruction have a register where it has a constant?</summary>
    static bool allowed(Mem m, Tu x) {
        long op = x.op; if (op is 0 or >= 0x4f5) return false; bool fixedReg(Tu o) => o.kind == Grg.REG && !o.phys.no && o.phys.cls != 2;
        if (op is >= 0x12 and <= 0x17 or 0x7f or 0x82 or >= 0xf4 and <= 0xf6 or 0xf8 or 0xfa or 0x12c or 0x170 or 0x1b2 or 0x1c8 or >= 0x1de and <= 0x1eb or 0x200 or 0x203 or 0x212 or 0x215 or 0x216 or 0x21a or 0x23d or 0x241 or 0x242 or >= 0x245 and <= 0x248 or 0x24a or 0x24d or >= 0x250 and <= 0x252
            or >= 0x254 and <= 0x256 or >= 0x26e and <= 0x275 or 0x288 or 0x289 or 0x28a or 0x28b or 0x28c or 0x28d or >= 0x2b8 and <= 0x2bb or 0x2be or 0x2c0) return false;
        // the forms with three operands (/arch:AVX, FMA, AVX2)
        if (op is 0x2d4 or 0x2d5 or 0x2e1 or >= 0x2e6 and <= 0x2e9 or >= 0x2ed and <= 0x2f0 or >= 0x30d and <= 0x310 or 0x315 or 0x316 or 0x346 or 0x35c or >= 0x361 and <= 0x363 or 0x368 or 0x369 or >= 0x36e and <= 0x371 or 0x373 or >= 0x375 and <= 0x378 or >= 0x381 and <= 0x384
            or >= 0x3ab and <= 0x3ad or >= 0x3b1 and <= 0x3ba or >= 0x3cf and <= 0x3d2 or 0x3d5 or 0x3d6 or 0x41c or 0x41d or >= 0x432 and <= 0x439 or >= 0x448 and <= 0x44b or 0x46d or 0x46e or 0x475 or 0x47c or >= 0x4c2 and <= 0x4c4 or 0x4cb or 0x4cc or 0x4ce or 0x4e4 or 0x4f2) return false;
        var last = x.src.no ? x.src : x.src.next;
        if (op == 0x32) return !(last.kind == Grg.CONST && (last.val & 0xffffffff) == 0 && fixedReg(x.src)); if (op == Grg.MOV) return !((x.src.val & 0xffffffff) == 0 && fixedReg(x.dst)); return true;
    }
    /// <summary>GrgRewriteImmedAsReg 10188c00: equal constants share one candidate, whatever their width</summary>
    static void take(Mem m, Tu x, Tu o, ref long n) {
        long h = (o.kind == Grg.CONST ? o.val & 0xffffffff : o.kind == Grg.ADDRESS ? o.sym.id : m.u8(m.u32(o.p + 0x24) + 0x34) == 4 && (m.u32(m.u32(o.p + 0x24) + 0x3b) & 0x8000) != 0 ? m.u16(m.u32(o.p + 0x24) + 0x60) : 0) & 0x3f, chain = m.tls + 0xdfa0 + h * 4; var v = m.sy(0);
        for (long e = m.u32(chain); e != 0; e = m.u32(e)) { var s = m.sy(m.u32(e + 4)); var c = m.tu(m.u32(s.p + 0x2c)); if (c.kind == o.kind && (o.kind == Grg.CONST ? c.val == o.val : m.u32(c.p + 0x24) == m.u32(o.p + 0x24))) { v = s; break; } }
        if (!v.no) { m.hit("constants: the same one again"); m.w8(v.p + 9, m.u8(v.p + 9) | 0x10); if ((v.type & 0xfff) < o.size) v.type = o.type; }
        else {
            v = m.sy(m.alloc(100)); v.cls = 0xd; v.type = o.type; m.w32(v.p + 0x2c, m.copy(o).p); v.@base = v; v.size = 8; Grg.give(v, n++); long e = m.alloc(0x28); m.w32(e, m.u32(chain)); m.w32(e + 4, v.p); m.w32(chain, e); m.w32(Grg.record(v) + 0xc, Grg.register(v).p);
            long z = o.size, a = 0; if (z == 0) throw new NotImplementedException("GrgRewriteImmedAsReg 102a2947"); for (long u = z * 2 - 1 >> 1; u != 0; u >>= 1) a++; if (Grg.K(o.type) is 6 or 7) a = Math.Min(a, 3); v.align = a + 1;
        }
        var r = m.make(Grg.REG, 0x4fb, o.type); m.w32(r.p + 0x24, v.p); m.w32(r.p + 0x28, Grg.mark(m)); x.replace(o, r);
    }
}

/// <summary>EnumerateSymbols 100e01d0 (ch15 15.7): every part of a variable that fits a register gets a number</summary>
public static class EnumerateSymbols {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.variables(a, b).Concat(Grg.candidates(a, b)).Concat(Global.same(a, b, 0xdf28) ? [] : ["the variables others can reach"]);
    public static void run(Mem m) => all(m, m.arg[0]);
    public static long all(Mem m, long n) {
        m.w32(m.tls + 0xe0a4, 0); foreach (var v in m.symbols()) {
            if (v.cls == 0x10) continue; m.w8(v.p + 0x44, m.u8(v.p + 0x44) & 0xfe); if (v.@base != v) continue; bool others = v.cls is 4 or 5 && (v.b9 & 2) != 0 || v.cls is 7 or 8;
            if (v.cls == 3 && v.def.no || v.cls is 4 or 5 or 7 or 8) {
                if (v.cls == 3) m.w8(v.p + 0xa, m.u8(v.p + 0xa) & 0xfd); var S = new List<long>();
                foreach (var y in Grg.parts(v)) {
                    m.w32(y.p + 0x3c, 0); if (!GrgIdentifyCandidates.register(m, y.type)) { m.w32(y.p + 0x38, 0); continue; } if (y != v && wider(y, v) is { no: false } w) { m.hit("numbers: a wider part stands for it"); m.w32(y.p + 0x3c, w.p); m.w32(y.p + 0x38, 0); continue; }
                    if (m.u8(m.tls + 0xdf30) != 0) throw new NotImplementedException("EnumerateSymbols: the set of real numbers"); if (others) S.Add(n); Grg.give(y, n++);
                }
                if (S.Count > 0) { m.hit("numbers: a variable others can reach"); if (Grg.record(v) == 0) Grg.give(v, 0); long set = m.emptySet(9); m.fill(set, S); m.w32(Grg.record(v) + 4, set); foreach (long s in S) m.put(m.T(0xdf28), s); }
            } else if (v.cls == 0xa && (m.u32(m.u32(v.p + 4) + 0x3b) & 0x8400) == 0x400) { foreach (var y in Grg.parts(v)) { m.w32(y.p + 0x3c, 0); if (y.size == 4) Grg.give(y, n++); else m.w32(y.p + 0x38, 0); } }
            else { m.w32(m.tls + 0xe0a4, m.T(0xe0a4) + 1); foreach (var y in Grg.parts(v)) { m.w32(y.p + 0x38, 0); m.w32(y.p + 0x3c, 0); } }
        }
        return n;
    }
    /// <summary>FindMapSym 100cc340: the widest other part that begins at the same place, when the variable is never written in part</summary>
    static Sy wider(Sy v, Sy of) {
        var m = v.m; static bool big(long t) => t is 0xc020 or 0xd020 or 0xe020; static bool plain(long t) => Grg.K(t) is not (5 or 0xf) && !big(t) && !Grg.vector(t);
        bool narrow = v.size < 8 && plain(v.type); var best = m.sy(0); if (!narrow && v.size >= 9 || v.size >= of.size && v.cls != 3 || m.u32(of.p + 0x40) != 0) return best;
        foreach (var w in Grg.parts(of)) {
            if (w == v || !GrgIdentifyCandidates.register(m, w.type)) continue; long t = w.type, s = v.type;
            if (narrow) { if (!plain(t)) continue; }
            else if (!big(t) && !Grg.vector(t)) continue;
            else if (!(Grg.K(t) == Grg.K(s) || (t == 0xd020 || Grg.K(t) == 0xd && (t & 0xfff) <= 16) && (s == 0xc020 || Grg.K(s) == 0xc && (s & 0xfff) <= 16)) && !(t is 0xd010 or 0xd020 && Grg.K(s) == 5)) continue;
            if (w.off == v.off && w.size > v.size && v.off + v.size <= w.off + w.size && (best.no || best.size < w.size)) best = w;
        }
        return best;
    }
}

/// <summary>GrgCollectEnterKilledLocal 1016b6c0: locals that are dead where their scope begins</summary>
public static class GrgCollectEnterKilledLocal {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.variables(a, b);
    public static void run(Mem m) { if ((m.u32(m.func + 0xe4) & 0x80000000) == 0) return; foreach (var x in m.list()) if (x.op == Grg.DEAD && (m.u8(x.p + 0x3c) & 1) != 0) { m.hit("a local dies at the start of its scope"); var v = x.dst.sym; m.w8(v.p + 0x44, m.u8(v.p + 0x44) | 1); } }
}

/// <summary>ReachingOccurGenKill 100d1e80 (ch15 15.10): the operands that may be registers become candidates. Per block, seen from its end: +0x2c in a register at the end, +0x30 read before anything writes it, +0x34 written or perhaps written</summary>
public static class ReachingOccurGenKill {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.sets(a, b, 0x2c, 0x30, 0x34)).Concat(Grg.candidates(a, b));
    public static void run(Mem m) => all(m, m.arg[1]);
    public static void all(Mem m, long n) {
        foreach (var b in m.blocks()) {
            HashSet<long> gen = [], use = [], kill = [];
            void others(Sy v) { if (v.@base.part.no) return; foreach (var y in Grg.parts(v)) if (y != v && Grg.over(v, y) && Grg.number(y) is var k && k != 0) { kill.Add(k); use.Remove(k); } }
            void reach(long set) { foreach (var v in m.inside(set)) if (Grg.record(v) is var r && r != 0) foreach (long k in m.members(m.u32(r + 4))) { kill.Add(k); use.Remove(k); } }
            void seat(Sy v) => m.w32(m.T(0xdf9c) + Grg.number(v) * 4, v.p);
            Tu prev; for (var x = b.end.prev; x != b.first; x = prev) {
                prev = x.prev; if (!x.instr) continue;
                if ((x.kind == 0x14 || x.op is 0x548 or 0x54a) && x.op is 0x548 or 0x56f or 0x571 or 0x573 or 0x575 or 0x576 or 0x57e or 0x586 or 0x587 or 0x589) { m.hit("walk: an exception mark"); for (long i = 0; i <= n; i++) kill.Add(i); use.Clear(); }
                foreach (var o in x.dsts()) switch (o.kind) {
                    case Grg.REG: { o.fl &= ~0xfL; if (!Grg.open(o)) break; var v = Grg.stands(o.sym); long k = Grg.number(v); seat(v); if (kill.Add(k)) gen.Add(k); use.Remove(k); others(v); break; }
                    case Grg.SYM: {
                        var v = o.sym; long k = Grg.number(v); if (k == 0) { others(v); break; } if ((o.fl & 0x100) != 0 || x.op is 0xad or 0xae) { kill.Add(k); use.Remove(k); others(v); break; }
                        if (x.op != Grg.DEAD && Grg.either(x)) { m.hit("walk: a variable is written"); open(o); } seat(v); if (kill.Add(k) && o.kind == Grg.REG) gen.Add(k); use.Remove(k); others(v); break;
                    }
                    case Grg.INDIR: reach(o.aset); break;
                    case Grg.SETS: if (direction(x, o) != -1) reach(m.u32(o.p + 0x24)); break;
                }
                if (x.op != 0x518) for (var o = x.src; !o.no; o = o.next) {
                    if (o.kind == Grg.REG) {
                        if (o.phys.no) continue; o.fl &= ~0xfL; if (!Grg.open(o)) continue; var v = Grg.stands(o.sym); long k = Grg.number(v); seat(v);
                        if (v.cls == 0xd && (v.b9 & 0x10) == 0 && (b.loop.no || m.T(0xdd08) == 0)) { m.hit("walk: a constant used once stays one"); o = Grg.constant(x, o, v); continue; } if (!kill.Contains(k)) gen.Add(k); use.Add(k);
                    } else if (o.kind == Grg.SYM && Grg.either(x)) {
                        var v = o.sym; if (Grg.map(v) is { no: false } w && w.size >= 16 && (w.type is 0xc020 or 0xd020 or 0xe020 || Grg.vector(w.type)) && w.off == v.off && v.off + v.size <= w.off + w.size) { m.hit("walk: a piece of a vector"); v = w; }
                        long k = Grg.number(v); if (k == 0 || (o.fl & 0x100) != 0) continue; m.hit("walk: a variable is read"); open(o); seat(v); if (!kill.Contains(k)) gen.Add(k); use.Add(k);
                    }
                }
                Grg.tie(x);
            }
            foreach (var (at, s) in new[] { (0x2cL, gen), (0x30, use), (0x34, kill) }) { long set = m.emptySet(9); m.fill(set, s); m.w32(b.p + at, set); }
        }
    }
    /// <summary>Tuple::ChangeToReg 10197300</summary>
    static void open(Tu o) { var m = o.m; m.w8(o.p + 0xc, 1); o.op = 0x4fb; m.w32(o.p + 0x28, Grg.mark(m)); o.fl &= ~0xfL; }
    /// <summary>ItfPasDirection 100ce230: the set of all volatile places next to a load (-1 when the operand is what a volatile load leaves behind)</summary>
    internal static int direction(Tu x, Tu o) => (o.fl & 0x100) == 0 ? 0 : (x.srcs().Any(s => s.isvolatile) ? 1 : 0) - (x.dsts().Any(d => d.isvolatile) ? 1 : 0);
}
