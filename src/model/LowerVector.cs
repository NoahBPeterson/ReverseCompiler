using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>CgiExpandMMIntrin 10151250: one `_mm_` intrinsic becomes the instruction of the compiler's table (102faf58, 12 bytes for each number: instruction, attribute bits, type or cmov)</summary>
public sealed partial class Lowering {
    static bool vec(long type) => (type >> 12 & 0x1f) is >= 0xc and <= 0xf; long row(long n, int i) => m.glob(0x102faf58 + 12 * n + 4 * i);
    Tu vector(Tu x, long n, List<Tu> A) {
        long op = row(n, 0), bits = row(n, 1); if (op == 0 || n is 0xbfa or 0xbfb or 0xbfd or 0xbfe or 0xc01 or 0xc02 || n > 0xc02) throw todo($"the vector intrinsic {n:x} row {op:x} {bits:x} {row(n, 2):x}"); m.hit("lower: a vector intrinsic");
        long FLAG = m.glob(0x103fa608); var t = x.dst;
        if (!t.no && t.kind != 0xb && (t.kind != 1 || !t.phys.no) && t.type != FLAG) { var v = fresh(t.type); var to = t; x.replaceDst(t, v); var c = m.ins(by(to.type, true), to.type, m.copy(to), none, m.copy(v)); c.after(x); }
        long T = basic(x, n, bits); var y = m.make(0xc, op, T); y.bd = 1; y.line = m.line; y.before(x); if ((bits & 0x200) != 0) return combine(x, y, n, A, (bits & 0x400) != 0); if ((bits & 0x80000) != 0) return repeat(x, y, A[0]);
        if (n is >= 0x799 and <= 0x79f) { m.hit("lower: the two lengths of a string comparison"); var one = load(y, 1, m.glob(0x103fa5e4), A[1]); var two = load(y, 3, m.glob(0x103fa5e4), A[3]); A = [A[0], A[2], A[4], one, two]; }
        if (n == 0xad1) {
            m.hit("lower: a value repeated from a copy in memory"); long V = A[0].type, z = A[0].size; long f = m.alloc(0x80); m.w8(f + 0x34, 1); m.w32(f + 0x28, m.key()); m.w32(f + 0x1c, z); var S = m.fresh(4); S.@base = S; S.cls = 4; S.type = V; S.size = z; S.align = 1 + (long)Math.Log2(z); named(f, S);
            var spot = m.make(2, 0x4fc, V); spot.sym = S; m.ins(by(V, true), V, spot, y, A[0]); var at = m.make(3, 0x4fc, 0x1008); at.sym = S; var P = own(0x1008); P.sym.def = m.ins(MOV, 0x1008, P, y, at); A = [m.copy(P)];
        }
        foreach (var d in x.dsts().ToList()) y.appendDst(m.copy(d)); foreach (var a in (bits & 0x2000) == 0 ? A : Enumerable.Reverse(A)) y.append(a);
        if (n is >= 0xbf4 and <= 0xbf7) {                                                                                                         // 101515b8: a minus is a subtraction from a register of zeros
            m.hit("lower: a vector changes its sign"); var zero = m.copy(m.tmp(0x112, 0xd000 | T & 0xfff, y).dst); m.recast(zero, T); first(y, zero); A = [y.src, A[0]];
        }
        if (n is 0xbf8 or 0xbf9 or 0xbfc or 0xbff or 0xc00) {                                                                                      // CgiAddMask 10248dc0
            m.hit("lower: a vector and a mask"); long which = n switch { 0xbf8 => 0x103e7fe0, 0xbf9 => 0x103e7fdc, 0xbfc => 0x103e7fec, 0xbff => 0x103e7fe8, _ => 0x103e7fe4 };
            var held = m.make(2, 0x4fd, T); held.sym = m.part(mask(which), 0, T, T & 0xfff); y.append(held); A = [A[0], held];
        }
        if (op is 0x2b7 or 0x2b6 && y.src.cmp(y.src.next) == 0) { m.hit("lower: a zero vector"); y.src = none; y.op = op == 0x2b7 ? 0x113 : 0x112; }
        ordered(y, n, false); places(x, y, bits); long W = T & 0x1f000 | 16;
        if ((bits & 0x4000) != 0) {
            m.hit("lower: only the lowest element"); var s = (bits & 0x2000) != 0 ? y.src.next : y.src; var d = y.dst; var to = m.copy(d); m.recast(to, W); var from = m.copy(s); m.recast(from, W); m.ins(by(W, true), W, to, y, from); y.drop(s);
            if ((bits & 0x2000) == 0) first(y, m.copy(d)); else { m.hit("lower: only the lowest element, turned round"); second(y, m.copy(d)); var v = fresh(T); var z = m.ins(by(T, true), T, m.copy(d), none, m.copy(v)); z.after(y); lowest(z, false); y.replaceDst(d, v); }
            lowest(y, true);
        }
        if ((bits & 0x8800) == 0x800) {
            m.hit("lower: only the lowest element, one source"); var s = y.src; var to = m.copy(y.dst); m.recast(to, W); var from = m.copy(s); m.recast(from, W); m.ins(by(W, true), W, to, y, from); y.drop(s); if (y.src.no) y.append(m.copy(y.dst)); if (n is 0x257 or 0x2b0) { m.hit("lower: the source as a whole register"); var v = fresh(W); m.ins(by(W, true), W, v, y, m.copy(y.src)); y.replace(y.src, m.copy(v)); } lowest(y, false);
        }
        if ((bits & 0x8800) == 0x8800) {
            if ((bits & 0x80) == 0) { m.hit("lower: the rest of the register is zero"); var to = m.copy(y.dst); m.recast(to, W); m.ins(0x2b7, W, to, y, m.copy(to), m.copy(to)); m.retype(y.dst, 0, y.type); } else { m.recast(y.dst, W); y.type = W; }
        }
        if ((bits & 0x20000) != 0) { var v = fresh(W); m.ins(by(W, true), W, v, y, m.copy(y.src)); var o = m.copy(v); m.retype(o, n is 0x2b6 or 0x1ee ? 8 : 0, y.type); y.replace(y.src, o); }
        extra(y, n, A);
        if ((bits & 8) != 0) truth(y, n);
        if ((bits & 0x10) != 0 && y.src.next is var k && !(k.kind == 7 && k.val == unchecked((sbyte)k.val))) { m.hit("lower: a shift count in a vector register"); long R = row(n, 2); var v = fresh(R); m.ins(0x13e, R, v, y, m.copy(k)); y.replace(k, m.copy(v)); }
        if ((bits & 0x400000) != 0) gathered(y, n, (bits & 0x200000) != 0);
        ordered(y, n, true); if (y.dst.no) { m.hit("lower: a vector result nobody uses"); var v = fresh(T); y.appendDst(v); var u = wanted(v.type, m.copy(v)); u.after(y); } return y;
    }
    void first(Tu y, Tu a) { a = m.use(a); a.next = y.src; y.src = a; }
    void second(Tu y, Tu a) { a = m.use(a); a.next = y.src.next; y.src.next = a; }
    void firstDst(Tu y, Tu a) { a = m.use(a); a.next = y.dst; y.dst = a; }
    bool sse3 => m.u8(m.T(0x850) + 0x363) != 0;                                                                       // SSE3 or something newer was asked for
    bool wideCode => m.u8(m.T(0x850) + 0x364) != 0;                                                                   // /arch:AVX
    /// <summary>CgiMMIntrinShuffle 10150f00: loads and stores that put the elements into another order get a shuffle behind or in front</summary>
    void ordered(Tu y, long n, bool behind) {
        long shuffle(long T) => (T & 0x1f000) == 0xd000 && (T & 0xfff) <= 16 ? 0x28c : 0x28d; long how = n switch { 0x207 or 0x202 or 0x2b2 or 0x2a5 => 0, 0x209 or 0x204 => 0x1b, 0x2b5 or 0x2a6 => 1, _ => -1 }; if (how < 0 || behind != n is 0x202 or 0x204 or 0x2a5 or 0x2a6) return;
        if (!behind) {
            var v = y.src.next; long T = v.type; var t = fresh(T); if (n == 0x2b2 && sse3) { var o = m.copy(v); m.recast(o, m.glob(0x103fa5b4)); m.ins(0x13f, T, t, y, o); y.replace(v, m.copy(t)); return; }
            m.hit("lower: elements in another order in front of a store"); m.ins(by(T, true), T, t, y, m.copy(v)); m.ins(shuffle(y.type), T, m.copy(t), y, m.copy(t), m.copy(t), m.num(0x1004, how)); y.replace(v, m.copy(t)); return;
        }
        if (n == 0x202) m.recast(y.src, m.glob(0x103fa600)); if (n == 0x2a5) { m.recast(y.src, m.glob(0x103fa604)); if (sse3) { y.op = 0x13f; return; } }
        m.hit("lower: elements in another order behind a load"); var d = y.dst; var z = m.ins(shuffle(y.type), y.type, m.copy(d), none, m.copy(d), m.copy(d), m.num(0x1004, how)); z.after(y);
    }
    /// <summary>CgiMMPickBaseType 10151120</summary>
    long basic(Tu x, long n, long bits) {
        long of = n switch { 0x323 or 0x613 or 0x913 => 0x5e8, 0x326 or 0x912 => 0x5e4, 0x7eb or 0xaef or 0xaf0 or 0xb04 or 0xb05 => 0x5fc, 0x7ec or 0xab3 or 0xab4 => 0x5d4, 0x80d => 0x5f8, 0x80f => 0x5d8, 0x811 => 0x5f4, 0x813 => 0x5f0, 0x911 => 0x5e0, _ => 0 }; if (of != 0) return m.glob(0x103fa000 + of); if ((bits & 0x2c800) != 0) return row(n, 2);
        if (x.size != 0) return x.type; long r = x.type; foreach (var o in x.srcs()) if (vec(o.type)) r = o.type; return r;
    }
    /// <summary>CgiMMIntrinHandleIndirs 10155900: an argument that is an address becomes the place itself, through a pointer of its own</summary>
    void places(Tu x, Tu y, long bits) {
        if ((bits & 0x184) == 0) { if ((bits & 0x400000) != 0) spread(y, (bits & 0x200000) != 0); return; } bool to = (bits & 0x180) == 0; var a = (bits & 0x80) != 0 || to ? y.src : y.src.next; var s = (to ? y.dsts() : x.srcs()).FirstOrDefault(o => o.kind == 0xb); long set = s is null ? 1 : m.u32(s.p + 0x24);
        var P = fresh(U64); var from = whole(y, a, U64); m.ins(MOV, U64, P, y, from); var e = m.ea(6, 0x4fe, y.type, m.sy(0), m.copy(P), none, 0, 1); e.aset = set; if (y.size > 0) m.w8(e.p + 0x3c, 1 + (long)Math.Log2(y.size)); m.hit("lower: a vector in memory");
        if (!to) { y.replace(a, e); return; } if (s is not null) y.dropDst(s); y.drop(a); if (y.dst.no) y.appendDst(e); else { firstDst(y, e); m.regsOf(y, y.dst); }
    }
    /// <summary>the same routine for a gather: base, index in a vector register and scale become one memory operand</summary>
    void spread(Tu y, bool plain) {
        m.hit("lower: a gather"); var S = y.srcs().ToList(); int i = plain ? 0 : 1; var a = S[i]; var index = S[i + 1]; var k = S[plain ? i + 2 : i + 3]; var set = k; while (!set.no && set.kind != 0xb) set = set.next;
        var P = fresh(U64); m.ins(MOV, U64, P, y, whole(y, a, U64)); index = m.copy(index); y.drop(S[i + 1]); var e = m.ea(6, 0x4ff, y.type, m.sy(0), m.copy(P), index, 0, k.val); e.aset = set.no ? 1 : m.u32(set.p + 0x24); y.drop(k); y.replace(a, e);
    }
    /// <summary>the end of CgiExpandMMIntrin for a gather: the mask is written as well, and without a mask it is all ones</summary>
    void gathered(Tu y, long n, bool plain) {
        void behind(Tu a, Tu b) { b = m.use(b); b.next = a.next; a.next = b; } if (!plain) { behind(y.dst, m.copy(y.src.next.next)); return; } long T = y.type; var mask = fresh(T); act(y, 0x10f, T).appendDst(mask); second(y, m.copy(mask)); behind(y.dst, m.copy(mask));
        var f = fresh(T); if (n is 0xaa5 or 0xaa7) act(y, n == 0xaa5 ? 0x111 : 0x113, T).appendDst(f); else { var u = m.make(0x14, KEEP, T); u.bd = 1; u.line = m.line; u.before(y); u.appendDst(f); } first(y, m.copy(f));
    }
    long wide(long op) => m.glob(0x1000c788 + op * 4);                                                                // Vex_Opcodes 1000c788: the form with three operands
    static bool ymm(long T) => (T & 0xfff) == 0x20;
    /// <summary>CgiUpdateScalarTuple 101b35c0: an operation on the lowest element; with /arch:AVX it works on 16 bytes and takes the upper part from its own target, as the first source</summary>
    void lowest(Tu y, bool all) {
        long T = y.type, W = wideCode ? T & 0x1f000 | 16 : T; void low(Tu o, long type, long off = 0) { if (!o.no && (off != 0 || o.type != type)) m.retype(o, off, type); }
        y.type = W; if (all) { low(y.dst, W); low(y.src, W); low(y.src.next, T); return; }
        long from = y.op switch { 0x65 or 0x68 or 0x414 or 0x417 => T == m.glob(0x103fa5b8) ? m.glob(0x103fa5b4) : m.glob(0x103fa5b8), 0x66 or 0x67 or 0x415 or 0x416 => y.src.type, _ => T };
        low(y.dst, W, y.op is 0x145 or 0x146 or 0x32d or 0x32f ? 8 : 0); low(y.src, from); if (!wideCode || y.op == 0x60) return;
        // MscUpdateOpcodeForIntrinsic 101b36a0
        m.hit("lower: the lowest element with three operands");
        y.op = y.op switch { 0x32d => 0x32e, 0x32f => 0x330, 0x332 => 0x333, 0x334 => 0x335, 0x33e => 0x33f, 0x414 => 0x2fe, 0x415 => 0x2ff, 0x416 => 0x300, 0x417 => 0x301, 0x418 => 0x3ce, 0x419 => 0x3d4, 0x41a => 0x3d9, > 0x41a => 0x3da, _ => 0x343 };
        first(y, m.copy(y.dst)); low(y.src, W);
    }
    /// <summary>CgiMMIntrinExtraWorkNeeded 101b02e0</summary>
    void extra(Tu y, long n, List<Tu> A) {
        Tu through(long op, long T, Tu a) { var v = fresh(T); m.ins(op, op == 0x13e ? a.type : T, v, y, a); return m.copy(v); } Tu taken(int i) { var a = y.srcs().ElementAt(i); var c = m.copy(a); y.drop(a); return c; }
        switch (n) {
            case 0x205 or 0x2a7 or 0x30a or 0x5d7 or 0x804 or 0x806 or 0x80a or 0x817: m.w8(y.src.p + 0x3c, 1); return; case 0x20a or 0x2b4 or 0x31b or 0x805 or 0x807 or 0x80b: m.w8(y.dst.p + 0x3c, 1); return;
            case 0x30b or 0x31e: m.recast(y.src, m.glob(0x103fa60c)); return; case 0x31c: m.recast(y.dst, m.glob(0x103fa60c)); return; case 0x180: y.type = 0x1004; return; case 0x314: y.op = 0x151; return;
            case 0x5da: m.recast(y.src, y.type & 0x1f000 | 8); return; case 0x5d9: m.retype(y.src, 0, y.type & 0x1f000 | 8); return;
            case 0x543 or 0x75b: { m.hit("lower: the lowest element as a number"); var a = taken(0); long T = a.type; y.append(through(0x151, 0x1008, through(0x142, T, a))); y.type = 0x1008; return; }
            case 0x542 or 0x75a: { m.hit("lower: a number as the lowest element"); var a = taken(0); long T = a.type; y.append(through(0x13e, m.glob(0x103fa5d4), through(0x13b, T, a))); y.type = m.glob(0x103fa5d4); return; }
            case 0x1fb or 0x31d: { m.hit("lower: a masked store through rdi"); var a = taken(2); var v = pinned(8, U64); m.ins(move(a), U64, v, y, a); y.append(m.copy(v)); return; }
            case 0x3f8: { m.hit("lower: a number through memory into a vector"); y.op = 0x13e; var a = taken(0); long T = m.glob(0x103fa600); var v = stored(T); v.fl |= 0x100; m.volatilize(m.ins(0x13e, T, v, y, a), true); y.append(m.copy(v)); return; }
            case >= 0x911 and <= 0x913: { var d = y.dst; if (!d.next.no && d.next.kind != 0xb) return; m.hit("lower: flags beside the result"); var rest = m.copy(d); var f = m.reg(0x9000, physical(0x161)); f.phys = physical(0x161); y.drop(d); firstDst(y, f); firstDst(y, rest); return; }
            case 0x7da or 0x7dc or 0x7de or 0x7df: if (y.src.next.next.val > 7) y.op = wide(y.op); return;
            case 0x7eb: y.appendDst(registers(0x70, 0x7f)); return;
            case 0x7ec: { for (long i = 0x80; i <= 0x8f; i++) y.appendDst(machineReg(i, m.glob(0x103fa5f0))); y.append(registers(0x70, 0x7f)); return; }
            case 0x776: { m.hit("lower: one element of a vector in memory or a register"); var k = y.src.next.next; long v = k.val; m.retype(y.src.next, (v >> 6) * 4, m.glob(0x103fa600)); m.w64(k.p + 0x28, v & 0x3f); return; }
            case 0x75f or 0x762 or 0x764: { m.hit("lower: the third source in xmm0"); y.replace(y.src.next.next, load(y, 0x90, y.type, A[2])); return; }
            case 0x792 or 0x793 or 0x799 or 0x79a: { m.hit("lower: a string comparison for the flags"); var f = m.reg(0x9000, m.temp(0x9000)); f.phys = physical(0x161); f.sym.def = y; y.appendDst(f); wanted(m.glob(0x103fa5ec), m.copy(f)).after(y); return; }
            case >= 0x794 and <= 0x798 or >= 0x79b and <= 0x79f: { m.hit("lower: a string comparison for the index"); var c = fresh(m.glob(0x103fa5e4)); c.phys = low(2, 4); firstDst(y, c); return; }
            case 0x214 or 0x215 when wideCode: {
                m.hit("lower: halves of two vectors"); long W = y.type, H = W & 0x1f000 | 8; foreach (var o in new[] { y.src, y.src.next }) { var v = fresh(W); m.ins(by(W, true), W, v, y, m.copy(o)); y.replace(o, m.copy(v)); }
                long at = n == 0x214 ? 0 : 8; m.retype(y.src, at, H); m.retype(y.src.next, at, H); return; }
            case 0x214 or 0x215: {
                long W = y.type & 0x1f000 | 16, H = y.type & 0x1f000 | 8; var a = y.src; m.ins(by(W, true), W, m.copy(y.dst), y, m.copy(a)); y.drop(a); var v = fresh(W); m.ins(by(W, true), W, v, y, m.copy(y.src)); y.replace(y.src, m.copy(v)); m.hit("lower: one half of a vector"); y.type = H; m.retype(y.dst, n == 0x214 ? 8 : 0, H); m.retype(y.src, n == 0x214 ? 0 : 8, H); return; }
            case 0x74f or 0x756: y.op = y.size == 4 ? 0x13d : 0x13c; return;
        }
    }
    // ---------------------------------------------------------------- a vector out of its elements
    readonly Dictionary<string, Sy> packs = [];
    /// <summary>MscMakeVectorConstTuple 10150900: one static object for every content of 16 or 32 bytes</summary>
    Tu pack(long T, long size, IEnumerable<Tu?> K) =>
        pack(T, K.SelectMany(k => k is null ? new byte[size] : BitConverter.GetBytes(k.kind == 8 ? size == 4 ? BitConverter.SingleToInt32Bits((float)BitConverter.Int64BitsToDouble(m.i64(k.p + 0x24))) : BitConverter.DoubleToInt64Bits(BitConverter.Int64BitsToDouble(m.i64(k.p + 0x24))) : k.val).Take((int)size)).ToArray());
    static byte[] bytes(long lo, long hi) => [.. BitConverter.GetBytes(lo), .. BitConverter.GetBytes(hi)];
    /// <summary>MscMakeVectorFeSym 10150940: the symbol of the one constant with this content (`f` = its front-end record when it is known); 16 bytes may also be the beginning of a constant of 32</summary>
    Sy shared(long f, byte[] v) {
        bool holds(long e) { for (int i = 0; i < v.Length; i += 8) if (m.i64(e + 8 + i) != BitConverter.ToInt64(v, i)) return false; return true; }
        var S = user(f); foreach (long n in v.Length == 16 ? new[] { 16, 32 } : [32]) for (long e = m.glob(n == 16 ? 0x103e800c : 0x103e8014); f == 0 && e != 0; e = m.u32(e)) if (holds(e)) { f = m.u32(e + 8 + n); S = user(f); }
        var key = Convert.ToHexString(v); if (S.no && !packs.TryGetValue(key, out S!)) { S = kept(f, 0x6000 | v.Length, v.Length, v.Length == 32 ? 6 : 5); if (f == 0) listed(S, v); packs[key] = S; } return S;
    }
    internal Tu pack(long T, long lo, long hi) => pack(T, bytes(lo, hi));
    internal Tu pack(long T, byte[] v) { var S = shared(0, v); S.b9 |= 4; var o = m.make(2, 0x4fd, T); o.sym = S; return o; }
    /// <summary>CgiGetConstArg 10150d30: a constant, or what a chain of copies in this block brings from one</summary>
    Tu? fixedValue(Tu y, Tu o) {
        if (o.kind is 7 or 8) return o; if (o.kind != 1) return null; var x = y.prev; for (; ; x = x.prev) { if (x.no || x.kind == 0x19) return null; if (!x.instr) continue; if (x.dsts().Any(d => named(d) && d.sym.@base == o.sym.@base && (d.sym == o.sym || d.sym.off < o.sym.off + o.sym.size && o.sym.off < d.sym.off + d.sym.size))) break; }
        for (int i = 0; i < 100 && !x.no && x.op == 0x510; i++) { var s = x.src; if (s.kind is 7 or 8) return s; if (!named(s)) return null; x = s.sym.def; } return null;
    }
    /// <summary>CgiMMCombineArgs 10150ac0 with CgiMMCombineConstantArgs 10150b40 and CgiMMCombineArgsUsingUnpack 1014cba0: every element gets a register, pairs are joined until one is left</summary>
    Tu combine(Tu x, Tu y, long n, List<Tu> A, bool turned) {
        long T = y.type; var K = A.Select(a => fixedValue(y, a)).ToList(); y.appendDst(m.copy(x.dst)); if (K.All(k => k is not null)) { m.hit("lower: a vector of constants"); y.op = by(T, true); if (!turned) K.Reverse(); y.append(pack(T, A[0].size, K!)); return y; }
        bool four = wideCode || m.u8(m.T(0x850) + 0x363) != 0; if (n is (0x30f or 0x318) && !four) return stores(x, y, A, K, turned);
        // CgiInsertInstrAvailableForPacking 101b3760: the instructions of SSE4.1 or /arch:AVX
        if (n is 0x30e or 0x317 or >= 0x319 and not (0x546 or 0x839 or 0x83f) || four && n is (< 0x200 or 0x30d or 0x30f or 0x316 or 0x318 or 0x546)) return inserts(x, y, A, K, turned, n); bool big = ymm(T); long whole = T; if (big) T = T & 0x1f000 | 16;
        m.hit("lower: a vector from its elements"); int[] P = A.Count == 8 ? [7, 3, 5, 1, 7, 5, 6, 2, 4, 0, 6, 4, 7, 6] : A.Count == 4 ? [3, 1, 2, 0, 3, 2] : [1, 0]; if (n is 0x839 or 0x83f) P = [1, 0, 3, 2, 3, 1];                            // table 1003ee4c
        long join = n switch { < 0x200 => 0x2ab, < 0x2af => 0x2aa, 0x546 => 0x1fb, 0x839 or 0x83f => 0x3e6, _ => 0x1fa }; if (turned) { A = [.. A]; A.Reverse(); K.Reverse(); } bool some = A.Count == 4 && K.Any(k => k is not null);
        if (some) for (int i = 0; i < 4; i += 2) if (K[P[i]] is null || K[P[i + 1]] is null) K[P[i]] = K[P[i + 1]] = null; var E = new Tu[A.Count];
        for (int i = 0; i < E.Length; i++) { if (some && K[i] is not null) continue; var a = A[i]; bool real = a.cls is 5 or 0xc or 0xd; long R = real ? 0x5000 | a.size : T; var t = fresh(R); long go = by(real ? R : 0xe000 | a.size, true); m.ins(big ? wide(go) : go, R, t, y, m.copy(a)); var o = m.copy(t); if (real) m.recast(o, T); E[i] = o; }
        void pair(int i, int j) {
            if (!some || K[j] is null) { m.ins(join, T, m.copy(E[i]), y, m.copy(E[i]), m.copy(E[j])); return; }
            m.hit("lower: two constants of a vector at once"); var t = fresh(T); m.ins(big ? wide(by(T, true)) : by(T, true), T, t, y, pack(T, A[0].size, half(K[i], K[j]))); E[i] = m.copy(t);
        }
        IEnumerable<Tu?> half(Tu? a, Tu? b) => A[0].size == 4 ? [a, b, null, null] : [a, b];
        int left = P.Length - 2; for (int i = 0; i < left; i += 2) pair(P[i], P[i + 1]); var a1 = m.copy(E[P[left]]); y.append(a1); y.append(m.copy(E[P[left + 1]])); if (big) { m.recast(y.src, whole); y.append(m.num(0x1004, 1)); } else y.op = join; return y;
    }
    /// <summary>CgiMMCombineArgsUsingScalarStore 1024c160: without SSE4.1 sixteen bytes are written one by one into a place in memory; with more than two groups of constants all constants go there first, in one store</summary>
    Tu stores(Tu x, Tu y, List<Tu> A, List<Tu?> K, bool turned) {
        m.hit("lower: a vector of bytes through memory"); long T = y.type, E = row(m.u16(x.p + 0x48), 2) & 0xfff; int N = A.Count; var S = stored(T); m.w8(S.sym.p + 0xb, m.u8(S.sym.p + 0xb) | 0x10); m.w32(m.func + 0xe8, m.u32(m.func + 0xe8) | 8); m.w8(S.sym.p + 0x30, 1 + (long)Math.Log2(T & 0xfff)); bool done = false;
        for (int i = 0, n = 0; i < N && !done; i++) {
            if (K[i] is null) continue; long run = E; while (run < 4) { i++; if (i == N || K[i] is null) break; run += E; } n += run == 3 ? 2 : 1; if (n <= 2) continue;
            m.hit("lower: the constants of a vector of bytes first"); done = true; var c = fresh(T); m.ins(by(T, true), T, c, y, pack(T, E, turned ? K : Enumerable.Reverse(K))); m.ins(by(T, true), T, m.copy(S), y, m.copy(c));
        }
        for (int i = 0; i < N; i++) { if (done && K[i] is not null) continue; long at = i * E; if (!turned) at = (T & 0xfff) - at - E; long R = A[i].type; var o = m.make(2, 0x4fc, R); o.sym = m.part(S.sym, at, R, E); m.ins(by(R, true), R, o, y, m.copy(A[i])); }
        y.op = by(T, true); y.append(m.copy(S)); return y;
    }
    /// <summary>CgiMMCombineArgsUsingInsert 1024bd80: the constants or the first element, then one insert for every other element; 32 bytes are made of two halves</summary>
    Tu inserts(Tu x, Tu y, List<Tu> A, List<Tu?> K, bool turned, long n) {
        m.hit("lower: a vector from its elements with inserts"); long T = y.type, W = T & 0x1f000 | 16, E = n switch { < 0x200 or 0x30d or 0x316 => 4, 0x30f or 0x318 => 1, 0x83b or 0x841 => 1, 0x30e or 0x317 or 0x83c or 0x842 => 2, 0x83a or 0x840 or 0x83d or 0x843 => 4, _ => 8 }, put = n < 0x800 ? n switch { < 0x200 => 0x248, 0x30d or 0x316 => 0x255, 0x30f or 0x318 => 0x254, 0x546 => 0x256, _ => 0x1c8 } : n is 0x83a or 0x840 ? 0x316 : E switch { 1 => 0x381, 2 => 0x384, 4 => 0x382, _ => 0x383 }; bool big = ymm(T);
        if (!turned) { A = [.. A]; A.Reverse(); K.Reverse(); } int lane = big ? A.Count / 2 : A.Count; long go(long op) => big ? wide(op) : op; var V = new List<Tu>(); bool some = false;
        for (int i = 0; i < A.Count; i++) {
            int at = i % lane; if (at == 0) { V.Add(fresh(W)); some = K.Skip(i).Take(lane).Any(k => k is not null); if (some) { m.hit("lower: the constants of a vector first"); m.ins(go(by(W, true)), W, V[^1], y, pack(W, E, K.Skip(i).Take(lane))); } } var v = V[^1];
            if (some) { if (K[i] is not null) continue; } else if (at == 0) { var w = A[i]; if (E < 4) { long R = w.type & 0x1f000 | 4; var t = fresh(R); m.ins(E == 2 ? 0x162 : 0x160, R, t, y, m.copy(w)); w = t; } m.ins(go(real(w.type) || vec(w.type) ? 0x159 : E > 4 ? 0x151 : 0x13e), W, m.copy(v), y, m.copy(w)); continue; }
            m.ins(put, W, m.copy(v), y, m.copy(v), m.copy(A[i]), m.num(0x1004, number(A[i].type) ? at : at << 4));
        }
        if (!big) { y.op = by(T, true); y.append(m.copy(V[0])); return y; } y.append(m.copy(V[0])); m.recast(y.src, T); y.append(m.copy(V[1])); y.append(m.num(0x1004, 1)); return y;
    }
    /// <summary>CgiMMReplicateArg 101af860: one value in every element</summary>
    Tu repeat(Tu x, Tu y, Tu a) {
        long T = y.type, n = a.size, W = T & 0x1f000 | 16, k = T >> 12 & 0x1f; var c = fixedValue(y, a); if (c is not null) { m.hit("lower: one constant in every element"); y.op = by(T, true); y.appendDst(m.copy(x.dst)); y.append(pack(T, n, Enumerable.Repeat(c, (int)((T & 0xfff) / n)))); return y; }
        long small = n; if (n < 4) { m.hit("lower: one small value in every element"); var w = fresh(0x1004); m.ins(n == 2 ? 0x15d : 0x15b, 0x1004, w, y, m.copy(a)); a = w; n = 4; }
        m.hit("lower: one value in every element"); long E = T & 0x1f000 | n; var d = m.copy(x.dst); m.retype(d, 0, E); bool big = ymm(T); var first = m.ins(big ? wide(by(E, true)) : by(E, true), E, d, y, m.copy(a)); var t = m.copy(x.dst); m.recast(t, W);
        if (big) { m.hit("lower: one value in 32 bytes"); var z = m.ins(0x315, T, m.copy(x.dst), none, m.copy(x.dst), m.copy(t), m.num(0x1004, 1)); z.after(y); y.type = W; }
        if (small == 1) {
            if (sse3 || big) { var none0 = fresh(T); act(y, 0x111, T).appendDst(none0); y.op = big ? 0x3aa : 0x239; y.append(m.copy(t)); y.append(m.copy(none0)); y.appendDst(m.copy(t)); m.recast(y.src.next, W); return y; }
            m.ins(0x1f9, W, m.copy(t), y, m.copy(t), m.copy(t));
        }
        if (small == 8 && (sse3 || big) && (k == 0xd || big && k == 0xd)) { y.op = big ? 0x329 : 0x13f; y.appendDst(m.copy(t)); y.append(m.copy(a)); first.remove(); return y; }
        if (small <= 2) m.ins(big ? 0x3cb : 0x1fc, W, m.copy(t), y, m.copy(t), m.copy(t)); y.appendDst(m.copy(t)); y.append(m.copy(t));
        if (n == 8) { y.append(m.copy(t)); return y; } if (k == 0xc) y.append(m.copy(t)); y.append(m.num(0x1004, 0)); return y;
    }
    /// <summary>bit 8: the flags of a comparison become 0 or 1</summary>
    void truth(Tu y, long n) {
        var t = y.dst; if (!t.next.no) t = t.next; if (t.type == m.glob(0x103fa608)) { if (t.sym.cls == 3) { m.hit("lower: a vector comparison becomes the definition of its flags"); m.defines(t.sym, y); } return; } m.hit("lower: a truth value from a vector comparison"); long T = 0x1004;
        var one = fresh(T); var zero = fresh(T); var f = m.reg(0x9000, m.temp(0x9000)); f.phys = physical(0x161); f.sym.def = y; var to = m.copy(t); y.replaceDst(t, f);
        var a = m.ins(MOV, T, one, none, m.num(T, 1)); a.after(y); var b = m.ins(MOV, T, zero, none, m.num(T, 0)); b.after(a); var r = m.ins(MOV, T, to, none, m.copy(zero)); r.after(b); var c = m.ins(row(n, 2), T, m.copy(to), none, m.copy(one), m.copy(f), m.copy(to)); c.after(r);
    }
}
