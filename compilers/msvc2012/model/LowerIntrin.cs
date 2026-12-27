using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Part of Lower: struct copies (LoMBAssign 10045f80) and intrinsics (CgiLowerIntrin 10151f20)</summary>
public sealed partial class Lowering {
    const long ARG = 0x50d, MOVE = 0xac, FILL = 0xad; long U64 => m.glob(0x103fa5e8); long ADDR => m.glob(0x103fa7b8);
    bool speed => m.T(0xdd08) != 0; Tu num(long v) => m.num(U64, v);
    static bool small(long type) => (type >> 12 & 0x1f) is 6 or 7 && (type & 0xfff) is 1 or 2 or 4 or 8;
    static bool named(Tu o) => o.kind is 1 or 2;
    /// <summary>LoRemoveSDSU 10152db0: what an instruction reads loses its link to the one instruction that made it</summary>
    void links(Tu x) { foreach (var o in x.srcs().ToList()) if (o.cls is not (6 or 7) || small(o.type)) loose(o); }

    // ---------------------------------------------------------------- struct copies
    /// <summary>LoMBAssign: 1, 2, 4 or 8 bytes are one move of a whole number, 16 bytes may go through an xmm register, everything else is a block move of a constant size</summary>
    Tu block(Tu x) {
        Tu d = x.dst, s = x.src; long size = x.size;
        if (small(x.type)) { m.hit("lower: a small struct is a number"); long T = 0x2000 | size; x.kind = 0xc; x.op = MOV; x.type = T; foreach (var o in new[] { d, s }) if (!(o.kind == 1 && !o.phys.no && o.phys.cls == 1)) o.type = T; return x; }
        if (size == 16 && whole16(x) is var way && way != 0) { m.hit("lower: a struct of 16 bytes in one move"); x.kind = 0xc; x.op = way == 1 ? 0x142 : 0x143; x.type = 0xc010; foreach (var o in new[] { s, d }) if (!(o.kind == 1 && !o.phys.no && o.phys.cls == 1)) { if (o.p == s.p && named(o) && !o.sym.def.no) { o.sym.def = none; o.sym.type = 0xc010; o.type = 0xc010; } else change(o, 0, 0xc010); } m.w32(m.tls + 0x116ac, 1); return x; }
        if (named(d) && d.sym.cls == 3) { m.hit("lower: a struct in a temporary gets a place on the stack"); var t0 = d.sym; var v = housed(d.type, s); houses(d, v); for (var w = x.next; !w.no; w = w.next) if (w.instr && w.srcs().FirstOrDefault(o => overlaps(o, t0)) is { } o) { houses(o, v); break; } }
        if (named(s) && s.sym.cls == 3) {
            if (s.sym.def.no) { m.hit("lower: a struct that is set more than once becomes a variable"); Promoted.variable(m, s.sym, true); }
            else { m.hit("lower: a struct is copied out of a temporary"); var t0 = s.sym; var w = t0.def; var v = housed(s.type, w.src); houses(s, v); houses(w.dsts().First(o => overlaps(o, t0)), v); }
        }
        long set(Tu o) { if (!named(o)) return o.aset; var b = o.sym.@base; long k = m.u32(b.p + 4) == 0 ? 0 : new Values(m).index(b); taken(o.sym); return k == 0 ? 1 : k; }
        long to = set(d), from = set(s); Tu ka = num(align(d, 16)), kb = num(align(s, 16)), D = address(d), S = address(s), t = fresh(ADDR), u = fresh(ADDR); var y = m.ins(move(D), ADDR, t, x, D); var z = m.ins(move(S), ADDR, u, x, S); t.sym.def = y; u.sym.def = z;
        var A = new[] { t, u, num(size), ka, kb }.Select(o => m.tmp(ARG, o.type, x, o)).ToList();
        if (size > 0x80) {
            m.hit("lower: a large struct becomes a memcpy"); var c = m.make(0xc, 0x553, U64); c.bd = 1; c.line = m.line; m.w16(c.p + 0x48, MOVE); c.before(x); foreach (var a in A) c.append(m.copy(a.dst)); c.append(alias(from)); c.appendDst(alias(to)); x.remove(); return intrinsic(c);
        }
        foreach (var a in A) links(a); m.hit("lower: a struct is copied in pieces");
        var last = move(x, [y.src.kind is 2 or 3 ? y.src : A[0].src, z.src.kind is 2 or 3 ? z.src : A[1].src, A[2].src, A[3].src, A[4].src], to, from); foreach (var a in A) a.remove(); x.remove(); return last;
    }
    static bool overlaps(Tu o, Sy v) => named(o) && o.sym.@base == v.@base && (o.sym == v || o.sym.off < v.off + v.size && v.off < o.sym.off + o.sym.size);
    /// <summary>LoMBAssign 10045f80 (102db256, 102db2fb): the nameless variable for a struct in a temporary; what is copied into it asks for the alignment when it needs more than 8 bytes</summary>
    Sy housed(long type, Tu from) {
        long a = from.kind is 5 or 6 ? m.u8(from.p + 0x3c) : (from.sym.bb & 0x10) != 0 ? from.sym.align : 0xff; bool must = a != 0xff && a > 4; if (must) m.hit("lower: the place of a struct is aligned to more than 8 bytes");
        long f = Moves.name(m, 6, type & 0xfff, 0, must ? a : 0); m.w32(f + 0x3b, 1 << 5 | 6); m.w8(f + 0x3f, 2); m.w8(f + 0x40, (must ? a - 1 : m.u8(f + 0x40) >> 4) << 4); m.w8(f + 0x42, must ? 0x20 : 0);
        var v = new Interference(m).variable(f); v.b9 |= 2; Promoted.set(m, v); return v;
    }
    void houses(Tu o, Sy v) { o.sym = v; if (o.kind == 1) { m.w32(o.p + 0x28, 0); o.kind = 2; o.op = 0x4fc; } }
    /// <summary>LoIsXmmMbMove 100464e0: 16 bytes in one move, 1 aligned, 2 not, 0 no: both sides aligned to 16, or for size, or between two variables of the function, whose alignment is raised then</summary>
    int whole16(Tu x) {
        Tu d = x.dst, s = x.src; if (named(d) && !d.sym.def.no && d.user().op == 0x577) return 0;
        bool at16(Tu o) => o.kind is 5 or 6 ? m.u8(o.p + 0x3c) == 5 : o.kind is 2 or 3 && (m.u8(o.sym.p + 0xb) & 0x10) != 0 && m.u8(o.sym.p + 0x30) == 5; bool held(Tu o) => o.kind == 1 && o.sym.cls == 3 && o.cls is 0xc or 0xd or 0xe && o.size <= 16;
        bool own(Tu o) => o.kind is 2 or 3 && o.sym.cls is >= 3 and <= 6 && o.sym.@base == o.sym && m.u32(o.sym.p + 4) != 0; bool a = at16(d), b = at16(s), u = held(d), v = held(s); if (own(d) && own(s) && (a || (a = raise(d.sym))) && !b) b = raise(s.sym);
        if (a && b) return 1; if (u) return b || v ? 1 : 2; if (v) return a ? 1 : 2; return (m.u32(m.T(0x850) + 0x394) & 0x10000000) == 0 && !speed ? 2 : 0;
    }
    /// <summary>SsrChangeAlignment 10116fd0: a variable gets the alignment 16, unless another one is demanded</summary>
    bool raise(Sy v) {
        long f = m.u32(v.p + 4); if ((m.u8(f + 0x42) & 0x20) != 0 && m.u8(f + 0x40) >> 4 != 4) return false; m.hit("lower: a variable is aligned to 16"); m.w8(f + 0x40, m.u8(f + 0x40) & 0xf | 0x40); m.w8(f + 0x42, m.u8(f + 0x42) | 0x20);
        m.w32(m.func + 0xe8, m.u32(m.func + 0xe8) | 8); for (var p = v; !p.no; p = p.part) { long at = 16 | p.off - v.off; m.w8(p.p + 0x30, 1 + System.Numerics.BitOperations.TrailingZeroCount(at)); p.bb |= 0x10; } return true;
    }
    void taken(Sy v) { if ((v.b9 & 2) == 0) for (var p = v.@base; !p.no; p = p.part) p.b9 |= 2; }
    /// <summary>LoGetCorrectOprAlignment 100467d0</summary>
    long align(Tu o, long most) { long a = most; if (o.kind is >= 1 and <= 3) { long c = m.u8(o.sym.p + 0x30); if (c != 0 && c < 32 && 1L << (int)c - 1 <= most) a = 1L << (int)c - 1; } else if (o.kind == 5) a = 1; else if (o.kind == 6) { long c = m.u8(o.p + 0x3c); a = c == 0 || c >= 64 ? 0 : 1L << (int)c - 1; } return a == 0 ? 1 : Math.Min(a, most); }
    /// <summary>LoMapAddr 100463c0: the address of an operand</summary>
    Tu address(Tu o) {
        if (named(o)) { var a = m.make(3, o.kind == 2 ? o.op : o.sym.cls == 7 ? 0x4fd : 0x4fc, ADDR); a.sym = o.sym; return a; } if (o.op == 0x4fe && o.disp == 0 && o.msym.no) return m.copy(o.@base); if (o.op == 0x504) return m.num(ADDR, o.disp);
        var e = m.ea(5, o.op, ADDR, o.msym, o.@base.no ? none : m.copy(o.@base), o.index.no ? none : m.copy(o.index), o.disp, 1); e.fl = e.fl & ~0xfL | o.fl & 0xf; return e;
    }

    // ---------------------------------------------------------------- block moves and fills
    /// <summary>CgiGetBlockIntrinArgAlign 101536c0: the alignment the source's type promises; a variable that is aligned better raises it (CgiPromoteMemIntrinOprAlignIfPossible 10153740)</summary>
    long promised(Tu o, Tu k, long most, bool raise) {
        if (k.no || k.kind != 7) return align(o, most); long a = k.val == 0 ? 1 : k.val; if (raise && a < most && o.kind == 3) { long c = m.u8(o.sym.p + 0x30), v = c == 0 ? 0 : 1L << (int)c - 1; if (v < most && k.val < v) { m.hit("lower: a better alignment"); k.val = v; a = v; } } return Math.Min(a, most);
    }
    /// <summary>CgiGcpuBlockIntrinBreakAlignOracle 10151930: pieces of 8 bytes although only 1 or 2 are promised</summary>
    bool eight(Tu x, bool fill, List<Tu> A) {
        if ((m.u32(m.T(0x850) + 0x394) & 0x10000000) != 0 || m.u8(x.p + 0x4a) != 0 && x.op == 0x553 || fill && A[1].kind != 7) return false; long a = fill ? promised(A[0], A[3], 8, true) : Math.Min(promised(A[1], A[4], 16, true), promised(A[0], A[3], 16, true)); return a is 1 or 2 || m.u8(m.T(0x850) + 0x363) != 0;
    }
    /// <summary>CgiMemcpy 10152e80 with CgiBestBlockIntrinExpansionMethod 101533f0</summary>
    Tu move(Tu x, List<Tu> A, long to, long from, bool call = true) {
        var last = result(x, A[0]); if (A[2].kind != 7) return library(x, "memcpy"); long size = A[2].val; if (size == 0) return last; long b = promised(A[1], A[4], 16, true), a = promised(A[0], A[3], 16, true);
        if (vectors(x, A, size, b, a, false)) { wide(x, A, size, to, from); return last; }
        if (call || quick) { if (size > 0x80) { var y = byVectors(x, A, size, to, from); return quick ? last : y; } if (quick) wide(x, A, size, to, from); else pieces(x, false, A, size, to, from); return last; }
        long u = Math.Min(a, b); u = eight(x, false, A) ? 8 : Math.Min(u, 8); if (size <= 0x80 && size / u < pieceLimit) pieces(x, false, A, size, to, from); else if (speed && size > 0x80) return byTurns(x, false, A, size, u, to, from); else return strung(x, false, A, size, to, from); return last;
    }
    /// <summary>CgiMemset 10153e30, CgiGcpuMemsetUnrollWorthIt 101ae970: at most 9 pieces for speed, 3 for size, otherwise the library's function</summary>
    Tu fill(Tu x, List<Tu> A, long to) {
        var last = result(x, A[0]); if (A[2].kind != 7) return library(x, "memset"); long size = A[2].val; if (size == 0) return last;
        long u = eight(x, true, A) ? 8 : promised(A[0], A[3], 8, A[1].kind == 7); if (size > 0x80 || size / u >= (speed ? 10 : 4)) return library(x, "memset"); pieces(x, true, A, size, to, 0); return last;
    }
    Tu result(Tu x, Tu a) { if (x.op != 0x553 || x.dst.no || !named(x.dst)) return x.next; var y = m.ins(MOV, U64, m.copy(x.dst), none, m.copy(a)); y.after(x); return y; }
    static readonly Dictionary<long, string> NAMED = new() { [0xa4] = "strcpy", [0xa5] = "strcmp", [0xa7] = "strlen", [0xaa] = "memcmp", [0x34c] = "wcscpy", [0x34d] = "wcscmp", [0x34f] = "wcslen", [0x5fd] = "_vcomp_fork" };
    /// <summary>CgiChangeToCall 10151710: the library's function by the number; a name out of the table gets its arguments in reverse order</summary>
    Tu library(Tu x) {
        long n = m.u16(x.p + 0x48); if (NAMED.TryGetValue(n, out var name)) return library(x, name); var A = x.srcs().ToList(); A.Reverse(); for (int i = 0; i < A.Count; i++) A[i].next = i + 1 < A.Count ? A[i + 1] : none; if (A.Count > 0) x.src = A[0]; long q = m.glob(0x102e7684 + 24 * n); if (n == 0xbb2 || q == 0) throw todo($"the function of intrinsic {n:x}"); return library(x, m.text(q));
    }
    /// <summary>libentry 10118780, Tuple::MakeUserAddr, Tuple::ChangeToCall 101517c0: the intrinsic becomes a call of the function with this name and is lowered like any other; CgiBlockIntrinToCallRemoveExtraSources 10155890 takes the alignments away first</summary>
    Tu library(Tu x, string name) {
        m.hit("lower: an intrinsic becomes a library call"); if (name is "memcpy" or "memset" or "memcmp" or "strcmp" or "wcscmp") foreach (var o in x.srcs().Where(o => o.kind != 0xb).Skip(name[0] == 'm' ? 3 : 2).ToList()) { o.sym.def.remove(); x.drop(o); }
        long f = m.entry(name); var to = m.make(4, 0x505, m.T(0xdca0)); to.sym = m.sy(f); to = m.use(to); to.next = x.src; x.src = to; x.kind = 0xe; m.w8(x.p + 0x40, 0); m.w8(x.p + 0x41, 0); return call(x);
    }
    /// <summary>CgiUnrollBlockIntrin 10151a10: pieces from the element size down by halves, each one instruction from memory to memory</summary>
    void pieces(Tu x, bool fill, List<Tu> A, long size, long to, long from, long element = 0) {
        Tu D = A[0], s = A[1]; long u; bool real = false; Tu held(Tu o) { var v = fresh(U64); m.ins(MOV, U64, v, x, o); return v; }
        if (!fill) { if (s.kind != 3) s = held(s); if (element != 0) { u = element; real = reals(u, size, D, A[1]); } else { u = Math.Min(promised(s, A[4], 8, true), promised(D, A[3], 8, true)); if (eight(x, false, [D, s, A[2], A[3], A[4]])) u = 8; else real = reals(u, size, D, A[1]); } }
        else if (element != 0) { u = element; var v = fresh(0x2000 | u); m.ins(MOV, 0x2000 | u, v, x, s.size == u ? s : pattern(x, s, 0x2000 | u)); s = v; }
        else { u = promised(D, A[3], 8, s.kind == 7); if (eight(x, true, A)) u = 8; s = value(x, s, u); }
        Tu t = D.kind == 3 ? D : held(D); m.hit(fill ? "lower: a block is filled in pieces" : "lower: a block is moved in pieces");
        for (long off = 0; u != 0; u >>= 1) for (; size >= u; size -= u, off += u) {
            long T = (real ? 0x5000 : 0x2000) | u; var d = place(t, off, T, to); Tu o; if (!fill) o = place(s, off, T, from); else { o = m.reg(T, m.part(s.sym, 0, T, u)); if (!s.phys.no) o.phys = low(1, u); } m.ins(by(T, true), T, d, x, o);
        }
    }
    /// <summary>one element at a distance from an address: a part of the variable, or a place in memory</summary>
    Tu place(Tu a, long off, long T, long set) {
        long u = T & 0xfff; if (a.kind != 3) { var e = m.ea(6, 0x4fe, T, m.sy(0), a, none, off, 1); e.aset = set; m.w8(e.p + 0x3c, 1 + (long)Math.Log2(u)); return e; }
        var v = m.part(a.sym, off, T, u); var n = m.make(2, v.cls == 7 || v.cls == 8 ? 0x4fd : 0x4fc, T); n.sym = v; return n;
    }
    /// <summary>CgiFloatCopyCandidate 101518b0: pieces of 4 or 8 bytes are moved as reals when one side is a variable that has a real part of this size somewhere</summary>
    bool reals(long u, long size, params Tu[] sides) { if (u is not (4 or 8) || size % u != 0) return false; foreach (var o in sides) if (o.kind == 3) for (var p = o.sym.@base; !p.no; p = p.part) if (p.type == (0x5000 | u)) { m.hit("lower: a struct is copied as reals"); return true; } return false; }
    /// <summary>MscCheckForLargeTypeCoverage 10153a30: 16 for a variable that has a vector part of its whole size, 8 when parts of 8 bytes cover it, else 0</summary>
    long covered(Sy v) {
        if (v.@base != v) return 0; var B = new HashSet<long>(); for (var p = v; !p.no; p = p.part) {
            long k = p.type >> 12 & 0x1f; if (p.size == v.size && (k == 0xc && (p.type & 0xfff) < 0x11 || k == 0xf)) return p.size;
            if (p.size == 8 && p.off >= v.off && p.off + 8 <= v.off + v.size && k is not (6 or 7) && ((2L << (int)(m.u8(v.p + 0x30) - 1 & 31)) + p.off & 7) == 0) for (long i = 0; i < 8; i++) B.Add(p.off + i);
        }
        for (long i = 0; i < v.size; i++) if (!B.Contains(i)) return 0; return B.Count > 0 ? 8 : 0;
    }
    /// <summary>CgiUnrollXMMBlockIntrin 10153030: pieces of 16 bytes in xmm registers, the rest by halves; a side that is not aligned needs a register in between</summary>
    void wide(Tu x, List<Tu> A, long size, long to, long from) {
        Tu D = A[0], s = A[1]; Tu held(Tu o) { var v = fresh(U64); m.ins(MOV, U64, v, x, o); return v; } if (s.kind != 3) s = held(s); long u = 16, c = 0; if (D.kind == 3 && D.sym.size == size) c = covered(D.sym); if (s.kind == 3 && c == 0 && s.sym.size == size) c = covered(s.sym); if (c > 0) u = c;
        bool a = u <= promised(D, A[3], 16, true), b = promised(s, A[4], 16, true) >= u; if (D.kind != 3) D = held(D); m.hit("lower: a block is moved in xmm pieces");
        for (long off = 0; u != 0; u >>= 1) for (; size >= u; size -= u, off += u) {
            long T = (u < 3 || u == 4 ? 0x2000 : 0xc000) | u; Tu d = place(D, off, T, to), o = place(s, off, T, from); if (a && b) { m.ins(by(T, true), T, d, x, o); continue; } var t = fresh(T); m.ins(by(T, b), T, t, x, o); m.ins(by(T, a), T, d, x, t);
        }
    }
    /// <summary>CgiSetupXVal 1014d300: the byte that fills, repeated over the element</summary>
    Tu value(Tu x, Tu v, long u) {
        long T = 0x2000 | u; if (v.kind == 7) {
            if ((v.val & 0xff) == 0) { var z = fresh(U64); var y = m.make(0xc, 0x110, U64); y.bd = 1; y.line = m.line; y.before(x); y.appendDst(z); return z; } long r = 0; for (int i = 0; i < u; i++) r = r << 8 | v.val & 0xff; var t = fresh(T); m.ins(MOV, T, t, x, m.num(T, r)); return t;
        }
        m.hit("lower: a block is filled with a variable"); var o = fresh(T); o.phys = low(1, u); m.ins(0x160, T, o, x, force(x, v, U1)); if (u == 8) { m.ins(0x163, U8, o, x, m.num(U8, 0x0101010101010101), o); return o; } if (u == 1) return o; var part = fresh(T); doubled(x, T, o, part, 8); if (u == 4) doubled(x, T, o, part, 16); return o;
    }

    // ---------------------------------------------------------------- intrinsics
    /// <summary>CgiLowerIntrin: the arguments' own expressions are taken out of their instructions, which go at the end</summary>
    internal Tu intrinsic(Tu x) {
        m.line = x.line; if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(m.func + 0x48));
        long n = m.u16(x.p + 0x48); var D = new List<Tu>(); var A = new List<Tu>(); if (CALLED.Contains(n) || (m.glob(0x102e7678 + 24 * n) & 0x80000000) != 0) return library(x);
        foreach (var o in x.srcs()) if (named(o) && !o.sym.def.no) {
            Tu d = o.sym.def, from = d; var s = d.src; if ((n is 0x96 or 0xa5 or 0xaa or MOVE && A.Count < 2 || n is 0x97 or FILL && A.Count == 0) && named(s) && s.sym.cls == 3 && !s.sym.def.no && s.sym.def.op is MOV or LEA && s.sym.def.src.kind is 2 or 3) { from = s.sym.def; links(from); } links(d); D.Add(d); A.Add(from.src);
        }
        long set(IEnumerable<Tu> l) { foreach (var o in l) if (o.kind == 0xb) return m.u32(o.p + 0x24); return 1; }
        Tu last = n switch { MOVE => move(x, A, set(x.dsts()), set(x.srcs())), FILL => fill(x, A, set(x.dsts())),
            0x10 or 0x11 => given(x, bits(x, into(x, x.type, A[0]), 0xd, 0xe, false)), 0x11b or 0x156 or 0x5fa => step(x, A[0], 1), 0x11c or 0x157 or 0x5fb => step(x, A[0], -1), 0x11d or 0x158 or 0x15c => exchange(x, A, 0x2b3), 0x13e or 0x159 => exchange(x, A, 0x126),
            0x13f or 0x14e or 0x15b or 0x5fc => compareExchange(x, A), 0x0f or 0x0d or 0x0e or 0x32f => absolute(x, A[0]), 0x9f or 0xa1 or 0x5f7 or 0x5f8 => turn(x, A, 0x215), 0xa0 or 0xa2 or 0x5f5 or 0x5f6 => turn(x, A, 0x216),
            0xa7 or 0x34f => length(x, A, n == 0x34f), 0xa5 or 0x34d => compared(x, A, n == 0x34d), 0xa6 or 0x34e => joinedTo(x, A, n == 0x34e), 0xaa => memcmp(x, A, 1, false), 0x96 or 0x97 => elements(x, A, n == 0x97), 0xdb => jumpBack(x, A, "_setjmp"), 0x11e => jumpBack(x, A, "_setjmpex"), 0xd8 => grown(x, A), 0xe5 or 0x153 => ofFrame(x, false, n == 0x153), 0x4b0 => ofFrame(x, true, false),
            0x5c or 0x5d or 0xe6 => loosely ? root(x, A[0]) : library(x), 0xc3 or 0xc4 or 0xe7 or 0xe8 => loosely ? rounded(x, A[0], n is 0xc3 or 0xe7) : library(x), 0x33f => ticks(x), 0x20e => fence(x, 0x286), 0x324 => fence(x, 0x116), 0x325 => fence(x, 0x135), 0xb9e or 0xb9f => thread(x), 0xb94 => unwind(x, A[0]), 0xd7 or 0xd9 or 0xda => guarded(x, n), _ => instruction(x, n, A) };
        if (x.kind == 0xe) return last; foreach (var d in D) d.remove(); x.remove(); return last;
    }
    /// <summary>RgnMdGenSehIntrin 101b3c50, the way out of a `__finally`: rdx = where to go on, rcx = the frame, which a variable of the `__finally` (region +0x2c) or of the function around the target (+0x24) keeps; `_local_unwind` does not come back</summary>
    Tu unwind(Tu x, Tu to) {
        m.hit("lower: _local_unwind"); long T = m.glob(0x103fa848), r0 = m.u32(x.p + 0x1c); Tu given(long index, Tu v) { var t = m.reg(T, m.temp(T)); t.phys = physical(index); Rgn.set(m.ins(MOV, T, t, x, v), r0); return t; }
        Tu code(long f) { var c = m.make(4, 0x505, T); c.sym = m.sy(f); return m.use(c); }
        long label = to.sym.p; var target = given(3, code(label)); m.w16(label + 0x47, m.u16(label + 0x47) | 8); var y = m.tu(m.u32(label + 0x37)).next; while (!y.no && !y.instr) y = y.next;
        long r = y.no ? m.u32(m.T(0xdccc) + 0x2c) : Rgn.of(y); while (Rgn.outside(m, r) is var o && o != 0 && Rgn.kind(m, r) != 5) r = o; long at = r + (Rgn.kind(m, r) == 5 ? 0x2c : 0x24);
        if (m.u32(at) == 0) { long f = Moves.name(m, 3, 8); m.w32(at, f); var v = MdmInsertEntryExit.variable(m, f); v.sym.ba |= 4; Promoted.set(m, v.sym); }
        var frame = given(2, MdmInsertEntryExit.variable(m, m.u32(at))); long g = m.entry("_local_unwind");
        var c = m.make(0xe, 0x18, m.glob(0x103fa840)); c.bd |= 1; c.line = m.line; c.before(x); Rgn.set(c, r0); c.append(code(g)); c.append(m.copy(target)); c.append(m.copy(frame)); long F = m.T(0xdccc); m.w32(F + 0xa4, Math.Max(m.i32(F + 0xa4), 0x20));
        for (y = x.next; !y.no && !y.instr && y.kind != 0x19; y = y.next) { } if (!y.no && y.op == 0x103) y.op = 0x54e; return c;
    }
    /// <summary>the same routine: AbnormalTermination (the variable of the `__try` a `__finally` belongs to), the exception's record in a filter, its code in a handler</summary>
    Tu guarded(Tu x, long n) {
        long T = x.type, r = Rgn.of(x), r0 = m.u32(x.p + 0x1c); Tu named(Sy v, long t) { var o = m.make(2, 0x4fc, t); o.sym = v; return o; } Tu v; m.hit($"lower: the __try intrinsic {n:x}");
        if (n == 0xd7) { while (Rgn.kind(m, r) != 5) r = Rgn.outside(m, r); long small = m.glob(0x103fa850); v = m.sy(m.u32(m.u32(r + 0x24) + 0x30)) is var w && x.dst.size != 1 ? named(m.part(w, 0, small, 1), small) : named(w, T); if (x.dst.size != 1) { var t = fresh(T); Rgn.set(m.ins(CONVERT, T, t, x, v), r0); v = m.copy(t); } }
        else if (n == 0xd9) { while (Rgn.kind(m, r) is not (4 or 6)) r = m.u32(r + 0x10); v = named(m.sy(m.u32(m.u32(r + 0x10) + 0x30)), T); } else { while (Rgn.kind(m, r) != 3) r = m.u32(r + 0x10); v = named(m.sy(m.u32(r + 0x34)), T); }
        var y = m.ins(MOV, T, m.copy(x.dst), x, v); Rgn.set(y, r0); return y;
    }
    static readonly HashSet<long> CALLED = [0x17, 0x18, 0x60, 0x61, 0x64, 0x65, 0x68, 0x69, 0x6a, 0x6b, 0x6e, 0x6f, 0x72, 0x73, .. Enumerable.Range(0x7e, 14).Select(k => (long)k), 0xae, 0x150, 0x5fd, 0xba1, 0xba2, 0xba3, 0xbb2];
    /// <summary>FPMOperationIsAllowed(0x1e) 1010ac10: under /fp:precise square roots and rounding stay calls</summary>
    bool loosely => (m.u32(m.T(0xdcd0) + 0x20) & 0x1000) == 0 || (m.u32(m.T(0x850) + 0x398) & 0x100) != 0;
    /// <summary>CgiReadTSC 1024e660: the halves come in eax and edx and are put together</summary>
    Tu ticks(Tu x) {
        if (x.dst.no) return x.next; m.hit("lower: the time counter"); long T = x.type, H = 0x2004; var A = fresh(T); var a = m.reg(H, m.part(A.sym, 0, H, 4)); var D = fresh(T); var d = m.reg(H, m.part(D.sym, 0, H, 4)); A.phys = physical(1); a.phys = low(1, 4); D.phys = physical(3); d.phys = low(3, 4);
        var y = m.make(0xc, 0x207, H); y.bd = 1; y.line = m.line; y.before(x); y.appendDst(a); y.appendDst(d); m.ins(0x288, T, m.copy(D), x, D, m.num(0x2001, 32)); m.ins(0x16d, T, m.copy(A), x, A, m.copy(D)); return m.ins(MOV, T, m.copy(x.dst), x, m.copy(A));
    }
    /// <summary>CgiSqrt 1024efa0</summary>
    Tu root(Tu x, Tu a) { m.hit("lower: a square root"); long T = x.type; var t = fresh(T); m.ins(x.size == 8 ? 0x296 : 0x297, T, t, x, a); return given(x, t); }
    // ---------------------------------------------------------------- dividing
    Tu machine(long T, long index) { var r = fresh(T); r.phys = low(index, T & 0xfff); return r; }
    Tu zero(Tu x, Tu to) { var y = m.make(0xc, 0x110, to.type); y.bd = 1; y.line = m.line; y.before(x); y.appendDst(to); return y; }
    /// <summary>LoDivBody 1014db90, LoRem 1014d410: the dividend goes into rdx:rax, the divisor becomes the first source</summary>
    Tu divide(Tu x) {
        long T = x.type, n = x.op; Tu a = x.src, d = a.next; if (real(T)) { x.op = x.size == 4 ? 0x7a : 0x79; return x; }
        if (d.kind == 7 && d.val is not (0 or -1)) { long v = Math.Abs(d.val); if ((v & v - 1) == 0) { var y = power(x, a, d.val, v); if (!y.no) { x.remove(); return y; } } }
        x.swap(); a = x.src.next; var held = m.copy(a); Tu A, D;
        if (x.size == 1) {
            m.hit("lower: dividing one byte"); long W = m.glob(0x103fa7d0), H = m.glob(0x103fa7b0), B = m.glob(0x103fa7ac); if (x.cls == 1) { x.op = 0xf3; var w = m.reg(W, m.temp(W)); w.phys = physical(0x21); m.ins(0x19, W, w, x, held); x.replace(a, w); }
            else { x.op = 0x76; var R = machine(U64, 1); zero(x, R); Tu piece(long t, long bytes, long index) { var p = m.reg(t, m.part(R.sym, 0, t, bytes)); p.phys = physical(index); return p; } m.ins(MOV, B, piece(B, 1, 0x31), x, held); x.replace(a, piece(H, 2, 0x21)); }
        } else if (x.cls == 1) { x.op = 0xf3; A = machine(T, 1); D = machine(T, 3); var y = m.ins(x.size == 2 ? 0x70 : 0x1a, T, A, x, held); y.appendDst(D); x.replace(a, m.copy(D)); x.append(m.copy(A)); }
        else { x.op = 0x76; var R = machine(U64, 3); zero(x, R); var part = m.reg(T, m.part(R.sym, 0, T, T & 0xfff)); part.phys = low(3, T & 0xfff); A = machine(T, 1); m.ins(MOV, T, A, x, held); x.replace(a, part); x.append(m.copy(A)); }
        m.hit(x.op == 0xf3 ? "lower: idiv" : "lower: div"); if (n == 0x535) first(x); return x;
    }
    void first(Tu x) { var r = low(1, x.size); var q = m.reg(x.type, r); q.phys = r; q = m.use(q); q.next = x.dst; x.dst = q; }
    /// <summary>LoMulHi 101a9c30: the high half of a product; the low half comes first, in rax</summary>
    Tu high(Tu x) { x.op = x.cls == 2 ? 0x163 : 0xf4; first(x); return x; }
    /// <summary>LoDivOrRemByPow2 1014d5f0: by a power of two without a division</summary>
    Tu power(Tu x, Tu a, long v, long A) {
        long T = x.type, n = x.op; if (A == 2 && n == 0x536 || x.cls != 1 && A != 1) return none; Tu to = m.copy(x.dst); Tu k(long c) => m.num(T, Expr.fix(T, c)); a = m.copy(a);
        if (A == 1) { m.hit("lower: divided by one"); if (n == 0x536) { m.ins(MOV, T, to, x, a); return m.ins(MOV, T, m.copy(x.dst.next), x, k(0)); } return m.ins(MOV, T, to, x, n == 0x534 ? a : k(0)); }
        if (n == 0x535 && x.size <= 4 && m.T(0xdcf4) != 0) {
            m.hit("lower: remainder by a power of two"); var t = into(x, T, a); var y = m.ins(0xa, T, t, x, t, k(A - 1 | 1L << (int)(x.size * 8 - 1))); long F = m.glob(0x103f3870); var f = fresh(F); f.phys = physical(0x161); y.appendDst(f); f.sym.def = y;
            var L = m.label(x.prev, new Bl(m, 0)); var j = m.jump(L, y); j.op = 0xff; j.cc = 6; j.asks(y); j.src.next = m.use(m.copy(f)); m.w32(j.src.next.p + 0x28, physical(0x161).p); L.remove(); m.ins(0x29e, T, t, x, t, k(1)); m.ins(0x16d, T, t, x, t, k(~(A - 1))); m.ins(3, T, t, x, t, k(1)); L.before(x); return m.ins(MOV, T, to, x, t);
        }
        if (x.size == 1) throw todo("dividing one byte"); m.hit("lower: divided by a power of two"); Tu lo = machine(T, 1), hi = machine(T, 3), q = lo; var c = m.ins(x.size == 2 ? 0x70 : 0x1a, T, lo, x, a); c.appendDst(hi); int by = System.Numerics.BitOperations.Log2(unchecked((ulong)A));
        if (A == 2) { if (n == 0x535) { m.ins(0xa, T, lo, x, lo, k(1)); m.ins(0x2b5, T, lo, x, lo, hi); } m.ins(0x29e, T, lo, x, lo, hi); } else { m.ins(0xa, T, hi, x, hi, k(A - 1)); m.ins(3, T, lo, x, lo, hi); }
        if (n == 0x536) { q = fresh(T); m.ins(MOV, T, q, x, lo); } if (n != 0x534 && A > 2) { m.ins(0xa, T, lo, x, lo, k(A - 1)); m.ins(0x29e, T, lo, x, lo, hi); } if (n != 0x535) { m.ins(0x21a, T, q, x, q, k(by)); if (v < 0) m.ins(0x169, T, q, x, q); }
        if (n == 0x536) { m.ins(MOV, T, m.copy(x.dst.next), x, lo); return m.ins(MOV, T, to, x, q); } return m.ins(MOV, T, to, x, lo);
    }
    // ---------------------------------------------------------------- one line of CgiLowerIntrin each
    Tu into(Tu x, long T, Tu v) { var t = fresh(T); m.ins(by(T, true), T, t, x, v); return t; }
    /// <summary>the place an interlocked operation works on: volatile, so the function's set of volatile places stands on both sides too (AddVolatilePAS 101a2530)</summary>
    Tu locked(Tu x, long op, Tu P, Tu? to, params Tu[] with) {
        long T = x.type; Tu place() { var e = m.ea(6, 0x4fe, T, m.sy(0), P, none, 0, 1); e.aset = m.u32(x.dsts().First(o => o.kind == 0xb).p + 0x24); e.fl |= 0x100; m.w8(e.p + 0x3c, 1 + (long)Math.Log2(T & 0xfff)); return e; }
        var y = m.ins(op, T, place(), x, [place(), .. with]); if (to is not null) y.appendDst(to); Tu everything() { var e = m.make(0xb, 0x50c, m.glob(0x103f3874)); m.w32(e.p + 0x24, m.T(0xec40)); e.fl |= 0x100; return e; } y.append(everything()); y.appendDst(everything()); return y;
    }
    Tu given(Tu x, Tu v) { if (x.dst.no || !named(x.dst)) return x.prev; var y = m.ins(by(x.dst.type, true), x.dst.type, m.copy(x.dst), x, v); return y; }
    /// <summary>MscSSEFloatNeg 1014ea10 and CgiFloatAbs 10150e10: the sign bit is turned or cleared with a constant of 16 bytes, of which the operand names the first element (one static object each, `__xmm@..`)</summary>
    /// <summary>SymMakeUserVar 100a8210: the symbol the function has for one of the front end, if there is one</summary>
    /// <summary>the end of SymMakeUserVar 100a8210: from now on the variable of the source has this symbol</summary>
    internal void named(long f, Sy s) { long at = m.tls + 0x858 + (m.u32(f + 0x28) & 0x3ff) * 4, e = m.alloc(0xc); m.w32(e, m.u32(at)); m.w32(e + 4, f); m.w32(e + 8, s.p); m.w32(at, e); m.w32(s.p + 4, f); }
    /// <summary>a constant kept in memory is a read-only variable of its own: newnametabwithname makes the front end's record of it, SymMakeUserVar 100a8210 the symbol (`f` = the record when another function has made it)</summary>
    /// <summary>MscAddFloatConstSsr 100f40b0, MscAddVectorConstSsr 1014ed60: the compiler's lists of such constants; later passes find the value of a variable there</summary>
    internal void listed(Sy s, long lo, long hi = 0) => listed(s, s.size == 16 ? bytes(lo, hi) : BitConverter.GetBytes(lo));
    /// <summary>MscAddVectorConstSsr 1014ed60: a new vector constant comes first in its list</summary>
    void listed(Sy s, byte[] v) {
        long n = s.size, head = m.at(n == 32 ? 0x103e8014 : n == 16 ? 0x103e800c : 0x103e8008), e = m.alloc(0x30), lo = BitConverter.ToInt64(v, 0); m.w32(e, m.u32(head)); m.w32(head, e); if (n >= 16) { for (int i = 0; i < n; i += 8) m.w64(e + 8 + i, BitConverter.ToInt64(v, i)); m.w32(e + 8 + n, m.u32(s.p + 4)); } else { m.w64(e + 4, lo); m.w32(e + 0x10, n); m.w32(e + 0x14, m.u32(s.p + 4)); }
    }
    internal Sy kept(long f, long T, long n, long align) {
        if (f == 0) { f = m.alloc(0x80); m.w8(f + 0x34, 1); m.w8(f + 0x35, 0x26); m.w32(f + 0x3b, 0x25); m.w8(f + 0x3f, 8); m.w8(f + 0x40, align - 1 << 4); if (n == 16) m.w8(f + 0x42, 0x20); m.w32(f + 0x1c, n); m.w32(f + 0x20, 0x1a0); m.w32(f + 0x28, m.key()); }
        var s = m.fresh(7); s.@base = s; s.cls = 7; s.type = T; s.size = n; s.align = align; s.bb |= n == 16 ? 0x90 : 0x80; named(f, s); return s;
    }
    internal Sy user(long f) { if (f != 0) for (long e = m.T(0x858 + (m.u32(f + 0x28) & 0x3ff) * 4); e != 0; e = m.u32(e)) if (m.u32(e + 4) == f && m.u32(e + 8) != 0) return m.sy(m.u32(e + 8)); return m.sy(0); }
    /// <summary>MscCreateSpecialSSEConstant 1014eb10: the symbol of one of the compiler's own masks of 16 bytes. `which` = where it keeps the front end's record; the first user makes it through MscMakeVectorFeSym 10150940 (an object of 16 bytes, one for every content)</summary>
    Sy mask(long which) {
        var (lo, hi) = which switch { 0x103e7fe0 => (unchecked((long)0x8000000080000000), unchecked((long)0x8000000080000000)), 0x103e7fdc => (long.MinValue, long.MinValue), 0x103e7fec => (-1L, -1L), 0x103e7fe8 => (0x7fffffff7fffffff, 0x7fffffff7fffffff), 0x103e7fe4 => (long.MaxValue, long.MaxValue), _ => throw new ArgumentException($"mask {which:x}") };
        var K = shared(m.glob(which), bytes(lo, hi)); m.w32(m.at(which), m.u32(K.p + 4)); K.bb |= 0x10; return K;
    }
    Tu bits(Tu x, Tu v, long eight, long four, bool turn) {
        m.hit(turn ? "lower: a real number changes its sign" : "lower: fabs"); long T = x.type, n = T & 0xfff;
        long which = turn ? n == 8 ? 0x103e7fdc : 0x103e7fe0 : n == 8 ? 0x103e7fe4 : 0x103e7fe8; var K = mask(which);
        var k = m.make(2, 0x4fd, T);
        k.sym = m.part(K, 0, T, n);
        if (turn) { x.op = n == 8 ? eight : four; x.append(k); return x; }
        m.ins(n == 8 ? eight : four, T, v, x, v, k); return v;
    }
    /// <summary>CgiLockXchgAddConst 10153c40</summary>
    Tu step(Tu x, Tu a, long by) { m.hit("lower: interlocked, by one"); long T = x.type; var P = into(x, ADDR, a); if (x.dst.no || !named(x.dst)) return locked(x, 0x11f, P, null, m.num(T, Expr.fix(T, by))); var R = into(x, T, m.num(T, Expr.fix(T, by))); locked(x, 0x126, P, m.copy(R), R); m.ins(3, T, R, x, R, m.num(T, Expr.fix(T, by))); return given(x, R); }
    /// <summary>CgiLockXchg 101ac5e0</summary>
    Tu exchange(Tu x, List<Tu> A, long op) { m.hit("lower: interlocked exchange"); var V = into(x, x.type, A[1]); var P = into(x, ADDR, A[0]); locked(x, op, P, m.copy(V), V); return given(x, V); }
    /// <summary>CgiLockCmpXchg 101ac6f0</summary>
    Tu compareExchange(Tu x, List<Tu> A, long op = 0x121, bool ahead = true) {
        m.hit("lower: interlocked compare"); long T = x.type; var V = into(x, T, A[1]); var P = into(x, ADDR, A[0]); var rax = low(1, x.size); var c = fresh(T); c.phys = rax; m.ins(by(T, true), T, c, x, A[2]);
        if (ahead) early(x, A[0]); bool used = !x.dst.no && named(x.dst); Tu r; if (used) { r = fresh(T); r.phys = rax; } else { r = m.reg(T, rax); r.phys = rax; } locked(x, op, P, r, V, m.copy(c)); return used ? given(x, m.copy(r)) : x.prev;
    }
    /// <summary>CgiAddPrefetchWForLockCmpXchg 101ac9a0: in a loop around a compare-exchange of one block that reads the same place first, the place is fetched for writing in front of the loop</summary>
    void early(Tu x, Tu a) {
        var j = x.next; while (!j.no && j.kind != 0x11) j = j.next; if (j.no) return; long o = j.op; if (!(m.u32(j.p + 0x3c) != 0 || o == 0x54d || o > 0x5bb && o < 0x71d && o is not (0x627 or 0x63f or 0x6ae or 0x6af)) || m.u32(j.src.p + 0x24) == 0) return; long to = m.u32(j.src.p + 0x24);
        Tu read = none, l = x.prev; for (; ; l = l.prev) { if (l.no || l.kind is 0xe or 0x11) return; if (l.kind == 0x1a) break; if (l.instr) foreach (var s in l.srcs()) if (s.kind == 6 && s.op == 0x4fe && !s.@base.no && s.msym.no && s.disp == 0 && s.@base.cmp(a) == 0) { read = s; break; } }
        long b = m.u32(l.p + 0x2c); if ((m.u16(b + 0x47) >> 2 & 1) == 0 || read.no || m.u32(to + 0x28) != m.u32(b + 0x28)) return; for (var i = l; ; i = i.next) { if (i.instr && killed(i, read.@base)) return; if (i.p == x.prev.p) break; }
        m.hit("lower: prefetchw"); var c = m.copy(read); change(c, 0, 0x2001); var y = m.make(0xc, 0x1dc, 0x2001); y.bd = 1; y.line = m.line; y.before(l); y.append(c);
    }
    bool killed(Tu i, Tu v) { foreach (var d in i.dsts()) if (named(d) && d.sym.@base == v.sym.@base && d.sym.off < v.sym.off + v.sym.size && v.sym.off < d.sym.off + d.sym.size) return true; return false; }
    /// <summary>Tuple::ChangeLeafType</summary>
    void change(Tu o, long off, long T) { if (o.kind is 1 or 2) o.sym = m.part(o.sym, off, T, T & 0xfff); o.type = T; }
    /// <summary>CgiAbs 101ad480: the sign is spread over a second register; the type is the signed one of the size, whatever the answer is used as</summary>
    Tu absolute(Tu x, Tu a) {
        long T = 0x1000 | m.u16(x.p + 0x48) switch { 0xd => 1, 0xe => 2, 0xf => 4, _ => 8 }; m.hit("lower: abs"); Tu A, D; if (T != 0x1001) { A = fresh(T); D = fresh(T); var y = m.ins(T == I2 ? 0x70 : 0x1a, T, A, x, a); y.appendDst(D); }
        else { m.hit("lower: abs of one byte"); var w = pinned(0x21, I2); m.ins(0x19, I2, w, x, a); D = fresh(T); var hi = m.reg(T, m.part(w.sym, 1, T, 1)); hi.phys = physical(0x41); m.ins(MOV, T, D, x, hi); A = m.reg(T, m.part(w.sym, 0, T, 1)); A.phys = physical(0x31); }
        m.ins(0x2b5, T, A, x, A, D); m.ins(0x29e, T, A, x, A, D); return m.ins(MOV, T, m.copy(x.dst), x, A);
    }
    /// <summary>CgiShift 10155ad0</summary>
    Tu turn(Tu x, List<Tu> A, long op) { m.hit("lower: rotation"); var y = m.ins(op, x.type, m.copy(x.dst), x, A[0], A[1]); count(y); return y; }
    Tu fence(Tu x, long op) { m.hit("lower: fence"); var y = m.make(0xc, op, x.type); y.bd = 1; y.line = m.line; y.before(x); foreach (var o in x.srcs()) if (o.kind == 0xb) y.append(m.copy(o)); foreach (var o in x.dsts()) if (o.kind == 0xb) y.appendDst(m.copy(o)); return y; }
    /// <summary>CgiExpandTLS_Base 1024a0e0: the thread's table of blocks stands at gs:[0x58]</summary>
    Tu thread(Tu x) { m.hit("lower: thread storage"); var e = m.ea(6, 0x504, ADDR, m.sy(0), none, none, 0x58, 1); e.aset = 2; e.fl |= 0x1a00; m.w8(e.p + 0x3c, 4); return m.ins(MOV, ADDR, m.copy(x.dst), x, e); }
}
