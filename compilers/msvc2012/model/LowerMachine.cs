using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Part of Lower: the intrinsics that stand for one machine instruction each (CgiLowerIntrin 10151f20 and the small routines it calls, 10248d80 to 102501e0). Most of them differ only in the registers the instruction is tied to</summary>
public sealed partial class Lowering {
    const long I1 = 0x1001, I2 = 0x1002, I4 = 0x1004, I8 = 0x1008, U1 = 0x2001, U2 = 0x2002, U4 = 0x2004, U8 = 0x2008, V16 = 0xe010, VOID = 0x8000, STATE = 0x9000;
    const long AND = 0xa, ADD = 3, SUB = 0x29e, OR = 0x16d, XOR = 0x2b5, SHL = 0x288, SHR = 0x28a, CMP = 0x32, TEST = 0x2a4, KEEP = 0x577;

    // ---------------------------------------------------------------- building blocks
    /// <summary>MakePhysReg: the register itself</summary>
    Tu machineReg(long index, long T) { var q = m.reg(T, physical(index)); q.phys = physical(index); return q; }
    /// <summary>MakePhysRegTmpReg: a temporary that has to live in this register</summary>
    /// <summary>SymMakeTmpReg as MakeTmpUnary 100c0170 and MakeTmpInstrNoSrc 1014d2c0 use it: the temporary is its own register</summary>
    Tu own(long T) { var v = fresh(T); v.phys = v.sym; return v; }
    Tu pinned(long index, long T) { var q = fresh(T); q.phys = physical(index); return q; }
    /// <summary>MakeTmpVar: a temporary that may stay in memory</summary>
    Tu stored(long T) { var v = m.make(2, 0x4fc, T); v.sym = m.temp(T); return v; }
    /// <summary>CgiLoadPrecolored: a value is brought into the register an instruction demands</summary>
    Tu load(Tu x, long index, long T, Tu v) { v = force(x, v, T); var r = fresh(T); m.ins(move(v), T, r, x, v); r.phys = low(index, T & 0xfff); return r; }
    /// <summary>an instruction without a target</summary>
    Tu act(Tu x, long op, long T, params Tu[] src) { var y = m.make(0xc, op, T); y.bd = 1; y.line = m.line; y.before(x); foreach (var s in src) y.append(s); return y; }
    /// <summary>the same behind an instruction</summary>
    Tu then(Tu x, long op, long T, params Tu[] src) { var y = act(x, op, T, src); y.remove(); y.after(x); return y; }
    /// <summary>MakeExcept(0x577): a mark that a value is wanted</summary>
    Tu wanted(long T, params Tu[] src) { var u = m.make(0x14, KEEP, T); u.bd = 1; u.line = m.line; foreach (var s in src) u.append(s); return u; }
    Tu alias(long set) { var e = m.make(0xb, 0x50c, m.glob(0x103f3874)); m.w32(e.p + 0x24, set); return e; }
    /// <summary>MscGetSrcPasIndex, MscGetSrcNPasIndex and MscGetDstPasIndex: the set of places an intrinsic reads (the nth one) or writes</summary>
    long read(Tu x, int nth = 1) { foreach (var o in x.srcs()) if (o.kind == 0xb && --nth == 0) return m.u32(o.p + 0x24); return 0; }
    long written(Tu x) { foreach (var o in x.dsts()) if (o.kind == 0xb) return m.u32(o.p + 0x24); return 0; }
    /// <summary>both sides of an instruction get sets of places</summary>
    Tu touches(Tu y, long from, long to) { if (from != 0) y.append(alias(from)); if (to != 0) y.appendDst(alias(to)); return y; }
    /// <summary>CgiTransferPAS: the sets of the intrinsic go over to the instruction</summary>
    Tu inherits(Tu y, Tu x) { foreach (var o in x.dsts()) if (o.kind == 0xb) y.appendDst(m.copy(o)); foreach (var o in x.srcs()) if (o.kind == 0xb) y.append(m.copy(o)); return y; }
    /// <summary>MakeIndir: a place in memory; a constant address stands in the distance</summary>
    Tu cell(Tu P, long T, long set, long disp = 0, bool guarded = false) {
        var e = P.kind == 7 ? m.ea(6, 0x504, T, m.sy(0), none, none, (int)P.val, 1) : m.ea(6, 0x4fe, T, m.sy(0), P, none, disp, 1); e.aset = set; if ((T & 0xfff) != 0) m.w8(e.p + 0x3c, 1 + (long)Math.Log2(T & 0xfff)); if (guarded) e.fl |= 0x100; return e;
    }
    Tu indexed(Tu P, Tu i, long T, long set, long scale, long disp = 0) { var e = m.ea(6, 0x4ff, T, m.sy(0), P, i, disp, 1L << (int)scale); e.aset = set; m.w8(e.p + 0x3c, 1 + (long)Math.Log2(T & 0xfff)); return e; }
    /// <summary>LoForceOprToType 10153fe0: an operand of another width is cut or extended</summary>
    Tu force(Tu x, Tu o, long T) {
        if (o.size == (T & 0xfff)) return o; if (o.kind == 7) { o.type = T; o.val = Expr.fix(T, o.val); return o; }
        if (o.size > (T & 0xfff)) { var w = fresh(o.type); m.ins(MOV, o.type, w, x, o); return m.reg(T, m.part(w.sym, 0, T, T & 0xfff)); } var t = fresh(T); convert(m.ins(CONVERT, T, t, x, o)); return t;
    }
    /// <summary>LoAssignResult: the value goes into the intrinsic's target, cut or extended to its width</summary>
    Tu settle(Tu x, Tu to, Tu v) {
        long T = to.type; if (v.size == to.size) return m.ins(MOV, T, to, x, v); if (v.size < to.size) return convert(m.ins(CONVERT, T, to, x, v));
        var r = m.reg(T, m.part(v.sym, 0, T, to.size)); if (!v.phys.no) r.phys = Write.part(v.phys, to.size << 3, 0); return m.ins(MOV, T, to, x, r);
    }
    bool wants(Tu x) => !x.dst.no && x.dst.kind != 0xb;
    /// <summary>MakeTmpReg of the flags: the state an instruction leaves, for one reader</summary>
    Tu leaves(Tu y, bool fixedly = false) { var f = fixedly ? pinned(0x161, STATE) : fresh(STATE); y.appendDst(f); f.sym.def = y; return m.copy(f); }
    Tu asks(Tu x, long cc, Tu label, Tu state, Tu setter) { var j = m.jump(label, x.prev); j.op = 0xff; j.cc = cc; j.asks(setter); j.src.next = m.use(state); return j; }
    Tu goes(Tu x, Tu label) { var j = m.jump(label, x.prev); j.op = 0x103; return j; }
    Tu mark(bool loop = false) { var l = m.label(new Bl(m, 0)); if (loop) { long b = m.u32(l.p + 0x2c); m.w8(b + 0x47, m.u8(b + 0x47) | 4); } return l; }
    Tu half(Tu v, long T) => m.reg(T, m.part(v.sym, 0, T, T & 0xfff));
    /// <summary>the first `size` bytes of an object whose address is an argument, or a place behind the address (CgiGenIndirectionResult and its like)</summary>
    Tu first(Tu x, Tu a, long T, bool guarded) {
        Tu e; if (a.kind == 3) { var v = m.part(a.sym, 0, T, T & 0xfff); e = m.make(2, v.cls == 7 || v.cls == 8 ? 0x4fd : 0x4fc, T); e.sym = v; if (guarded) e.fl |= 0x100; return e; } if (a.kind != 1) a = into(x, U8, a); return cell(a, T, 1, 0, guarded);
    }
    /// <summary>a value of eight bytes in a fixed register, of which an instruction writes the lower four</summary>
    (Tu all, Tu low) halves(long index) { var v = fresh(U8); v.phys = physical(index); var h = half(v, U4); h.phys = physical(index + 0x10); return (v, h); }
    /// <summary>two halves of four bytes become one value of eight</summary>
    Tu joined(Tu x, Tu lo, Tu hi) { m.ins(SHL, U8, hi, x, hi, m.num(U1, 32)); return m.ins(OR, U8, lo, x, lo, hi); }

    // ---------------------------------------------------------------- the numbers
    /// <summary>the cases of CgiLowerIntrin's switch that are no block, string or arithmetic</summary>
    Tu instruction(Tu x, long n, List<Tu> A) {
        const long MONITOR = 0x13a, MWAIT = 0x168; m.hit($"lower: intrinsic {n:x}"); switch (n) {
            case 0xa8 or 0xaf or 0xe0 or 0x405: {                                                       // CgiInP
                var r = fresh(x.type); r.phys = low(1, x.size); var y = m.ins(0xf8, x.type, r, x, force(x, A[0], U2)); touches(y, read(x), written(x)); m.ins(MOV, x.type, !x.dst.no && named(x.dst) ? m.copy(x.dst) : fresh(x.type), x, r); return y;
            }
            case 0xa9 or 0xb0 or 0xe1 or 0x406: {                                                       // CgiOutP
                if (!wants(x)) return touches(act(x, 0x170, A[1].type, force(x, A[0], U2), A[1]), read(x), written(x));
                long T = x.type == VOID ? U2 : x.type; var r = fresh(T); r.phys = low(1, T & 0xfff); var y = m.ins(0x170, T, r, x, force(x, A[0], U2), A[1]); m.ins(MOV, T, named(x.dst) ? m.copy(x.dst) : fresh(T), x, r); return y;
            }
            case 0xb1 or 0xb2: return touches(m.ins(n == 0xb1 ? 0x29a : 0x1f, STATE, machineReg(0x161, STATE), x), read(x), written(x));      // CgiEnableDisable
            case 0xdc: return next(x, A); case 0xdd: return start(x, A); case 0x221: return end(x, A);
            case 0xe2: return step(x, A[0], 1); case 0xe3: return step(x, A[0], -1); case 0xe4 or 0x857 or 0x8a7: return exchange(x, A, 0x2b3);
            case 0x8a9 or 0x8aa: return added(x, A, 0x126, 0x11f); case 0xb70 or 0xb72: return added(x, A, 0x4eb, 0x4e9); case 0xb71 or 0xb73: return added(x, A, 0x4ee, 0x4ec);
            case 0x8a8: return compareExchange(x, A); case 0x614 or 0x661: return compareExchange(x, A, 0x1bc); case 0xb6a or 0xb6c or 0xb6e: return compareExchange(x, A, 0x4ea); case 0xb6b or 0xb6d or 0xb6f: return compareExchange(x, A, 0x4ed);
            case 0x65d or 0x65e or 0x65f or 0x660: return compareExchange(x, A, 0x121, false);
            case 0xe9: return shift(x, A, SHL); case 0xea: return shift(x, A, SHR); case 0xeb: return shift(x, A, 0x21a); case 0x32d: return shift(x, A, 0x215); case 0x32e: return shift(x, A, 0x216);
            case 0xec or 0xed: {                                                                        // CgiMul: 4 bytes by 4 bytes give 8
                if (x.dst.no) return x.next; long T = x.type & 0x1f000 | 8; var a = fresh(T); var b = fresh(T); var lo = fresh(T); m.ins(MOV, T, a, x, force(x, A[0], T)); m.ins(MOV, T, b, x, force(x, A[1], T));
                var y = m.ins(n == 0xec ? 0xf4 : 0x163, T, lo, x, a, b); y.appendDst(machineReg(3, T)); return settle(x, m.copy(x.dst), lo);
            }
            case 0x330 or 0x331: { if (x.dst.no) return x.next; var r = low(1, x.size); var h = m.reg(x.type, r); h.phys = r; var y = m.ins(n == 0x330 ? 0xf4 : 0x163, x.type, h, x, A[0], A[1]); y.appendDst(m.copy(x.dst)); return y; }      // CgiMulH
            case 0x5f4 or 0x612: return wide(x, A, n == 0x5f4 ? 0x163 : 0xf4);
            case 0x17f or 0x226: return act(x, n == 0x17f ? 0x7d : 0xa0, x.type); case 0x33b: return act(x, 0x2af, x.type);
            case 0x20b: return fetch(x, A[0], A[1].val switch { 0 => 0x1d8, 1 => 0x1d9, 2 => 0x1da, _ => 0x1db }, x.type); case 0x23a: return fetch(x, A[0], 0x1d7, U1); case 0x23b: return fetch(x, A[0], 0x1dc, U1);
            case 0x327: return fence(x, 0x1a8);
            case 0x20f: { var v = stored(x.type); v.fl |= 0x100; var y = m.ins(0x29b, x.type, v, x, machineReg(0x160, I4)); m.volatilize(y, true); if (!x.dst.no) { y = m.ins(MOV, x.type, m.copy(x.dst), x, v); m.volatilize(y, true); } return y; }      // CgiGetCSR
            case 0x210: { var v = stored(I4); v.fl |= 0x100; m.ins(MOV, I4, v, x, A[0]); var o = m.copy(v); o.fl |= 0x100; var y = m.ins(0x10e, I4, machineReg(0x160, I4), x, o); m.volatilize(y, true); y.appendDst(registers(0x90, 0x9f)); return y; }                     // CgiSetCSR
            case 0x218 or 0x219 or 0x5f9: {                                                             // the barriers: nothing is left but what they read and write
                var u = wanted(VOID); if (n != 0x5f9) foreach (var o in x.srcs().ToList()) u.append(m.copy(o)); if (n != 0x218) foreach (var o in x.dsts().ToList()) u.appendDst(m.copy(o)); u.after(x); return u;
            }
            case 0x21f or 0x610: { var y = act(x, 0xfa, I4, m.num(I4, n == 0x21f ? 3 : 0x2c)); y.appendDst(machineReg(0x161, STATE)); return y; }
            case 0x920: { var c = load(x, 2, U8, A[0]); var y = then(x, 0xfa, I4, m.num(I4, 0x29)); y.appendDst(machineReg(0x161, STATE)); y.append(c); return y; }
            case 0x329 or 0x32a or 0x692 or 0x696: return combined(x, A, OR, 0x125, 0x121, false, true); case 0x32b or 0x32c or 0x68a or 0x68e: return combined(x, A, AND, 0x120, 0x121, false, true); case 0x345 or 0x346 or 0x69a or 0x69e: return combined(x, A, XOR, 0x127, 0x121, false, true);
            case 0x664 or 0x665 or 0x693 or 0x697: return combined(x, A, OR, 0x125, 0x121, false, false); case 0x662 or 0x663 or 0x68b or 0x68f: return combined(x, A, AND, 0x120, 0x121, false, false); case 0x666 or 0x667 or 0x69b or 0x69f: return combined(x, A, XOR, 0x127, 0x121, false, false);
            case 0x61c or 0x61d or 0x6a2 or 0x6a3: return combined(x, A, XOR, 0x127, 0x121, true, true);
            case >= 0x332 and <= 0x336: { if (!wants(x)) return x.next; var y = m.ins(0x158, U8, m.copy(x.dst), x, machineReg(0x53 + n - 0x332, U8)); return touches(y, read(x), 0); }
            case 0x337: return control(x, 0x53, A[0]); case >= 0x338 and <= 0x33a: return control(x, 0x55 + n - 0x338, A[0]);
            case 0x6c0: { long r = debug(A[0]); var y = m.ins(0x158, U8, wants(x) ? m.copy(x.dst) : stored(U8), x, machineReg(r, U8)); return touches(y, read(x), written(x)); }
            case 0x6c1: return control(x, debug(A[0]), A[1]);
            case 0x33c: { var P = into(x, A[0].type, A[0]); return act(x, 0xfd, x.type, cell(P, I1, 1)); }
            case 0x33d: return register(x, 0x204, A[0]); case 0x5ef: return register(x, 0x206, A[0]);
            case 0x33e: { var lo = into(x, U8, A[1]); var hi = into(x, U8, lo); m.ins(SHR, U8, hi, x, hi, m.num(U1, 32)); return act(x, 0x2b0, U4, force(x, A[0], U4), half(lo, U4), half(hi, U4)); }
            case >= 0x341 and <= 0x344: { long T = n switch { 0x341 => I1, 0x342 => I2, 0x343 => I4, _ => I8 }; return touches(act(x, 0x20c, T, A[0], A[1], force(x, A[2], U8)), read(x), written(x)); }
            case >= 0x5de and <= 0x5e1: { long T = 0x2000 | 1L << (int)(n - 0x5de); return touches(act(x, 0x20f, T, A[0], force(x, A[1], T), force(x, A[2], U8)), 0, written(x)); }
            case >= 0x407 and <= 0x40c: return inherits(act(x, n < 0x40a ? 0x20a : 0x20d, 0x2000 | 1L << (int)((n - 0x407) % 3), force(x, A[0], U2), A[1], force(x, A[2], U8)), x);
            case 0x347 or 0x348 or 0x349: { var r = into(x, x.type, A[0]); if (n != 0x347) m.ins(0x11, x.type, r, x, r); else m.ins(0x216, x.type, r, x, r, m.num(I1, 8)); return given(x, r); }
            case 0x3ea: { var y = touches(act(x, 0x16a, U1), 1, 1); m.w8(y.p + 0x24, 1); return y; } case 0x3eb: return touches(act(x, 0xf2, VOID), 1, 1);
            case 0x6cb: return touches(act(x, 0x22a, VOID), 1, 1); case 0x6cd: return touches(act(x, 0x21f, VOID), 1, 1); case 0x6d0: return touches(act(x, 0x222, VOID), 1, 1); case 0x6d6: return touches(act(x, 0x2a7, VOID), 1, 1);
            case >= 0x3fd and <= 0x400: { var v = fresh(x.type); var y = m.ins(MOV, x.type, v, x, thread(A[0], x.type, read(x))); m.volatilize(y); m.ins(MOV, x.type, m.copy(x.dst), x, v); return y; }
            case >= 0x401 and <= 0x404: { long T = A[1].type; var v = into(x, T, A[1]); var y = m.ins(MOV, T, thread(A[0], T, written(x)), x, v); m.volatilize(y); return y; }
            case >= 0x6b1 and <= 0x6b4: return more(x, A[0], null, 0x2000 | 1L << (int)(n - 0x6b1)); case >= 0x6b5 and <= 0x6b8: return more(x, A[0], A[1].kind == 7 && A[1].val == 1 ? null : A[1], A[1].type);
            case >= 0x538 and <= 0x53b: return scan(x, A, n < 0x53a ? 0xf : 0x10, (n & 1) == 0 ? U4 : U8);
            case 0x5d8: { var a = load(x, 1, ADDR, A[0]); var b = load(x, 2, U4, A[1]); var c = load(x, 3, U4, A[2]); return inherits(act(x, MONITOR, U4, a, b, c), x); }
            case 0x5dd: { var a = load(x, 2, 0x1008, A[0]); var b = load(x, 1, U4, A[1]); return inherits(act(x, MWAIT, U4, a, b), x); }
            case >= 0x5e2 and <= 0x5ed: return bit(x, A, ((n - 0x5e2) % 6) switch { 0 => 0x12, 1 => 0x13, 2 => 0x15, 3 => 0x14, 4 => 0x17, _ => 0x16 }, n < 0x5e8 ? I4 : I8);
            case 0x5ee or 0x7b8: return identify(x, A);
            case 0x5f2 or 0x5f3: {                                                                      // CgiShiftLeftDoublePrecision, CgiShiftRightDoublePrecision
                if (x.dst.no) return x.next; long T = x.type; var c = n == 0x5f2 ? A[2] : force(x, A[2], U1); var r = into(x, T, A[n == 0x5f2 ? 1 : 0]); m.ins(n == 0x5f2 ? 0x289 : 0x28b, T, r, x, r, A[n == 0x5f2 ? 0 : 1], c); return settle(x, m.copy(x.dst), r);
            }
            case 0x61b: { Tu top() => cell(machineReg(5, U8), U4, 6, 0, true); var y = m.ins(0x125, U4, top(), x, top(), m.num(U4, 0)); m.volatilize(y); foreach (var o in x.dsts().ToList()) y.appendDst(m.copy(o)); foreach (var o in x.srcs().ToList()) y.append(m.copy(o)); return y; }
            case 0x61e: { var v = into(x, A[0].type, A[0]); var y = m.ins(0x12c, x.type, x.dst.no ? v : m.copy(x.dst), x, v); y.appendDst(machineReg(0x161, STATE)); return y; }
            case 0x6c2: { if (!wants(x)) return x.next; m.ins(0x1fe, U8, machineReg(5, U8), x, machineReg(0x161, STATE), machineReg(5, U8)); var y = m.ins(0x1d4, U8, m.copy(x.dst), x, machineReg(5, U8)); y.appendDst(machineReg(5, U8)); return touches(y, read(x), 0); }
            case 0x6c3: { var v = A[0].kind == 1 ? A[0] : into(x, U8, A[0]); m.ins(0x1fd, U8, machineReg(5, U8), x, v, machineReg(5, U8)); var y = m.ins(0x1d5, U8, machineReg(0x161, STATE), x, v); y.appendDst(machineReg(5, U8)); return touches(y, 0, written(x)); }
            case 0x6c4 or 0x6c6 or 0x6cc: { var e = first(x, A[0], U8, true); return answered(x, then(x, n == 0x6c4 ? 0x227 : n == 0x6c6 ? 0x228 : 0x226, VOID, e)); }
            case 0x6c5 or 0x6c9: return answered(x, then(x, n == 0x6c5 ? 0x22b : 0x22c, VOID));
            case 0x6c8: { var e = first(x, A[1], U8, false); var y = then(x, 0x22d, U8, A[0]); y.appendDst(e); return answered(x, y); } case 0x6ca: return answered(x, then(x, 0x22e, VOID, A[0], A[1]));
            case 0x7a8 or 0x7a9: { var e = first(x, A[1], U8, false); return answered(x, then(x, n == 0x7a8 ? 0x22f : 0x230, U8, A[0], e)); }
            case 0x6c7 or 0x6d4 or 0x6d5: { var e = first(x, A[0], U8, true); var y = act(x, n == 0x6c7 ? 0x229 : n == 0x6d4 ? 0x28e : 0x11a, U8); if (n == 0x6d5) y.append(e); else y.appendDst(e); return touches(y, 1, 1); }
            case 0x6ce: { var P = load(x, 1, ADDR, A[0]); var c = load(x, 2, I4, A[1]); return touches(then(x, 0x220, VOID, P, c), 1, 1); }
            case 0x6cf: { var c = load(x, 1, I4, A[0]); var y = then(x, 0x221, VOID, c); y.appendDst(machineReg(0x161, STATE)); return touches(y, 1, 1); }
            case 0x6d1 or 0x6d2 or 0x6d3: { var c = load(x, 1, U8, A[0]); return touches(then(x, 0x223 + n - 0x6d1, VOID, c), 1, 1); }
            case >= 0x742 and <= 0x747: { long T = 0x2000 | 2L << (int)((n - 0x742) % 3); var y = m.ins(n < 0x745 ? 0x2c1 : 0x2cd, T, m.copy(x.dst), x, force(x, A[0], T)); y.appendDst(machineReg(0x161, STATE)); return y; }
            case 0x7a0 or 0x7a1: { var v = A[0]; if (v.kind is not (1 or 2 or 6)) { var t = fresh(v.type); m.ins(move(v), v.type, t, x, v); v = t; } var y = m.ins(0x2cd, x.type, m.copy(x.dst), x, v); y.appendDst(machineReg(0x161, STATE)); return y; }
            case >= 0x7a2 and <= 0x7a5: { Tu kept(Tu v) { if (named(v) || v.kind == 6) return v; var t = fresh(v.type); m.ins(move(v), v.type, t, x, v); return t; } var c = kept(A[0]); var d = kept(A[1]); return m.ins(0x2ce, A[1].type, m.copy(x.dst), x, c, d); }
            case 0x748: return ticksAnd(x, A[0]); case 0x74a or 0x74c: return field(x, n, A); case 0x7a6 or 0x7a7: return compareExchange16(x, A, n == 0x7a6);
            case >= 0x7aa and <= 0x7ae or >= 0x922 and <= 0x928: return saved(x, n, A);
            case 0x7af or 0x7b0: return extended(x, n == 0x7b0, A);
            case >= 0x8f5 and <= 0x8f8: return turned(x, n, A);
            case 0x90b: { var P = stored(I8); m.ins(move(A[0]), I8, P, x, A[0]); return touches(act(x, 0x46b, VOID, P), 1, 1); }
            case 0x90c: { var v = own(x.type); var y = m.ins(0x46c, x.type, v, x); v.sym.def = y; Tu r; if (wants(x)) r = m.ins(MOV, I8, m.copy(x.dst), x, v); else { r = wanted(VOID, m.copy(v)); r.after(x); } touches(y, 1, 1); return r; }
            case 0x90d or 0x90e: { Tu made(Tu a, long R) { var v = own(R); v.sym.def = m.ins(MOV, R, v, x, a); return v; } var a = made(A[0], A[0].type); var b = made(A[1], U4); return touches(act(x, 0x46d, VOID, a, b, A[2]), 1, 1); }
            case 0x90f or 0x910: {
                var a = into(x, A[0].type, A[0]); var b = into(x, U4, A[1]); var y = act(x, 0x46e, VOID, a, b, A[2]); y.append(alias(1)); var f = leaves(y, true); y.appendDst(alias(1));
                if (wants(x)) return m.ins(0x278, U1, half(x.dst, U1), x, f); var u = wanted(x.type, f); u.after(y); return u;
            }
            case 0x918 or 0x919 or 0x91a or 0x91b: { if (x.dst.no) return x.next; bool gs = n > 0x919; return m.ins(gs ? 0x470 : 0x46f, x.type, m.copy(x.dst), x, machineReg(gs ? 0x4a : 0x49, I2)); }
            case >= 0x91c and <= 0x91f: { bool gs = n > 0x91d; return m.ins(gs ? 0x473 : 0x472, A[0].type, machineReg(gs ? 0x4a : 0x49, I2), x, A[0]); }
            case 0x929 or 0x92a: return cutOut(x, A);
            case 0x92b or 0x92c or 0xb56 or 0xb57 or >= 0xb5a and <= 0xb5d or >= 0xb60 and <= 0xb65: return flagged(m.ins(row(n, 0), x.type, m.copy(x.dst), x, A[0], reachable(x, A[1])));
            case >= 0x92d and <= 0x936 or >= 0x939 and <= 0x94a: return flagged(m.ins(row(n, 0), x.type, m.copy(x.dst), x, reachable(x, A[0])));
            case 0x937 or 0x938 or 0xb5e or 0xb5f: { var y = m.ins(row(n, 0), x.type, m.copy(x.dst), x, A[0], A[1]); y.appendDst(machineReg(0x161, STATE)); return y; }
            case 0xb58 or 0xb59: return twoResults(x, A); case 0xb66: { var d = reachable(x, A[1]); return act(x, 0x4e8, x.type, A[0], cell(d, I4, 1)); }
            case 0xb74 or 0xb75 or 0xb76: { long T = A[1].type; var P = into(x, A[0].type, A[0]); var e = cell(P, T, 1, 0, true); var v = A[1].kind == 1 ? A[1] : into(x, T, A[1]); var y = m.ins(0x4ef, T, e, x, v); m.volatilize(y); return y; }
            case 0xb77: { var s = pinned(0x11, x.type); m.ins(MOV, x.type, s, x, m.num(x.type, Expr.fix(x.type, -1))); var y = touches(m.ins(0x4f0, x.type, s, x, s), 1, 1); return wants(x) ? m.ins(MOV, x.type, m.copy(x.dst), x, s) : y; }
            case 0xb78: return touches(act(x, 0x4f3, VOID), 1, 1); case 0xb79: return touches(act(x, 0x4f2, A[0].type, A[0]), 1, 1);
            case 0xb7a: { if (x.dst.no) return x.next; var f = fresh(STATE); f.phys = physical(0x161); var y = m.ins(0x4f4, STATE, f, x); f.sym.def = y; return m.ins(0x27b, U1, m.copy(x.dst), x, f); }
            case 0xbb6: return checkedSize(x, A);
            case >= 0x180 and < 0xc10: return vector(x, n, A);
        }
        throw todo($"intrinsic {n:x}");
    }

    // ---------------------------------------------------------------- the ones with more than two steps
    /// <summary>CgiExpandMMPrefetch 10249f00</summary>
    Tu fetch(Tu x, Tu a, long op, long T) { var P = into(x, U8, a); return act(x, op, T, cell(P, U1, read(x))); }
    /// <summary>Tuple::MakeRegSet of a range of registers</summary>
    Tu registers(long from, long to) { var s = m.make(0xa, 0x50b, 0); long b = m.alloc(0x10); m.w32(b + 4, 1); m.w32(s.p + 0x24, b); for (long i = from; i <= to; i++) m.put(b, i); return s; }
    /// <summary>CgiShift 10155ad0 and the intrinsics for the shifts</summary>
    Tu shift(Tu x, List<Tu> A, long op) => m.ins(op, x.type, m.copy(x.dst), x, A[0], force(x, A[1], I1));
    /// <summary>CgiLockXchg when the old value is wanted, CgiLockAdd 1024b580 when not</summary>
    Tu added(Tu x, List<Tu> A, long exchanged, long plain) { if (!x.dst.no) return exchange(x, A, exchanged); var P = into(x, A[0].type, A[0]); return locked(x, plain, P, null, A[1]); }
    /// <summary>CgiLockOp 1024b9f0: and, or, xor in one step; when the old value is wanted, a loop around a compare-exchange</summary>
    Tu combined(Tu x, List<Tu> A, long op, long whole, long swap, bool bit, bool early) {
        long T = x.type, set = read(x); var P = into(x, A[0].type, A[0]); Tu place() => cell(P, T, set, 0, true);
        if (wants(x) && !bit) {
            m.hit("lower: interlocked, through a loop"); if (early) act(x, 0x1dc, U1, m.retype(place(), 0, U1)); var rax = low(1, T & 0xfff); var old = fresh(T); old.phys = rax; var y = m.ins(MOV, T, old, x, place()); var top = mark(true); top.before(x);
            var v = into(x, T, old); m.ins(op, T, v, x, v, A[1]); var z = m.ins(swap, T, place(), x, place(), v, old); z.appendDst(old); var f = leaves(z, true); asks(x, 2, top, f, z); m.ins(MOV, T, m.copy(x.dst), x, old); return y;
        }
        m.hit("lower: interlocked, in one step"); var r = m.ins(whole, T, place(), x, place(), A[1]); m.volatilize(r); if (bit && wants(x)) { var f = leaves(r, true); var b = fresh(U1); m.ins(0x27b, U1, b, x, f); m.ins(MOV, U1, m.copy(x.dst), x, b); } return r;
    }
    /// <summary>CgiWriteCR 1024fd10; CgiReadDR and CgiWriteDR name the register with a constant</summary>
    Tu control(Tu x, long index, Tu v) { if (v.kind != 1) v = into(x, U8, v); return touches(m.ins(0x158, U8, machineReg(index, U8), x, v), 0, written(x)); }
    long debug(Tu k) => k.kind == 7 && k.val is >= 0 and < 8 ? 0x58 + k.val : throw todo("a debug register without a number");
    /// <summary>CgiReadInternalReg 1024e450: the number goes into ecx, the halves come in eax and edx</summary>
    Tu register(Tu x, long op, Tu number) {
        if (x.dst.no) return x.next; var c = pinned(0x12, U4); m.ins(MOV, U4, c, x, force(x, number, U4)); var (lo, a) = halves(1); var (hi, d) = halves(3); var y = m.ins(op, U4, a, x, c); y.appendDst(d); joined(x, lo, hi); m.ins(MOV, U8, m.copy(x.dst), x, lo); return y;
    }
    /// <summary>a place in the thread's block: the operand carries the mark for gs and is volatile (CgiReadGS 1024e360, CgiWriteGS 1024ffa0)</summary>
    Tu thread(Tu a, long T, long set) { var e = cell(a, T, set); e.fl = e.fl & ~0x400L | 0x1900; return e; }
    /// <summary>CgiIncAddGS 1024ad20</summary>
    Tu more(Tu x, Tu a, Tu? by, long T) {
        long set = written(x); if (a.kind != 7 && !named(a)) a = into(x, U4, a); return by is null ? m.ins(0xf7, T, thread(a, T, set), x, thread(a, T, set)) : m.ins(ADD, T, thread(a, T, set), x, thread(a, T, set), by);
    }
    /// <summary>CgiBitScan 10249400: the number of the bit goes through the pointer, the answer is whether there was one</summary>
    Tu scan(Tu x, List<Tu> A, long op, long T) {
        bool asked = wants(x); var i = fresh(T); var y = m.ins(op, T, i, x, force(x, A[1], T)); Tu f = none; if (asked) f = leaves(y, true);
        if (A[0].kind == 3) { var v = m.part(A[0].sym, 0, U4, 4); var e = m.make(2, v.cls is 7 or 8 ? 0x4fd : 0x4fc, U4); e.sym = v; y = m.ins(MOV, U4, e, x, half(i, U4)); } else { var P = into(x, U8, A[0]); y = m.ins(MOV, U4, cell(P, U4, written(x)), x, half(i, U4)); }
        return asked ? m.ins(0x27b, U1, half(x.dst, U1), x, f) : y;
    }
    /// <summary>CgiBitTest 101b3260: a constant number picks the word itself</summary>
    Tu bit(Tu x, List<Tu> A, long op, long T) {
        long set = read(x), size = T & 0xfff; var P = stored(A[0].type); m.ins(MOV, A[0].type, P, x, A[0]); Tu b = A[1], i; long disp = 0; if (b.kind == 7 && Math.Abs(b.val / (size * 8) * size) < 0x7fffffff) { disp = (b.val >> 3) & ~(size - 1); i = m.num(I1, b.val - (disp << 3)); m.hit("lower: a bit with a constant number"); } else { i = stored(T); m.ins(MOV, T, i, x, b); }
        bool whole = op is 0x17 or 0x16; Tu place() => cell(P, T, set, disp, whole); var y = m.ins(op, T, place(), x, place(), i); if (whole) m.volatilize(y); y.append(alias(set)); if (op != 0x12) y.appendDst(alias(set));
        if (!wants(x)) { y.appendDst(machineReg(0x161, STATE)); return y; } var f = pinned(0x161, STATE); f.sym.def = y; var r = m.ins(0x278, x.dst.type, m.copy(x.dst), x, f); y.appendDst(m.copy(f)); return r;
    }
    /// <summary>CgiCpuID 10249770: four values into the array</summary>
    Tu identify(Tu x, List<Tu> A) {
        long whole = written(x); var sets = new long[4]; for (int i = 0; i < 4; i++) sets[i] = m.piece(whole, 4 * i, 4); var a = pinned(0x11, U4); m.ins(MOV, U4, a, x, force(x, A[1], U4)); var R = Enumerable.Range(0, 4).Select(_ => fresh(U4)).ToArray(); var c = A.Count > 2 ? force(x, A[2], U4) : m.num(U4, 0); var s = into(x, I4, c); s.phys = physical(0x12);
        var y = m.ins(0x59, U4, R[0], x, a, s); foreach (var r in R.Skip(1)) y.appendDst(r); var to = force(x, A[0], U8); var P = fresh(U8); m.ins(move(to), U8, P, x, to); for (int i = 0; i < 4; i++) m.ins(MOV, U4, cell(P, U4, sets[i], 4 * i), x, m.copy(R[i])); return y;
    }
    /// <summary>CgiUMul128 1024f2a0: the high half goes through the pointer</summary>
    Tu wide(Tu x, List<Tu> A, long op) {
        long T = x.type; var a = m.tmp(MOV, T, x, A[0]).dst; var b = m.tmp(MOV, T, x, A[1]).dst; var lo = pinned(1, T); var hi = pinned(3, T); var y = act(x, op, T, m.copy(a), m.copy(b)); y.appendDst(lo); y.appendDst(hi);
        if (A[2].kind == 3) { var v = m.part(A[2].sym, 0, T, T & 0xfff); var e = m.make(2, v.cls is 7 or 8 ? 0x4fd : 0x4fc, T); e.sym = v; m.ins(MOV, T, e, x, hi); } else { var P = fresh(T); m.ins(MOV, T, P, x, A[2]); m.ins(MOV, T, cell(P, U8, written(x)), x, hi); }
        return wants(x) ? settle(x, m.copy(x.dst), lo) : x.next;
    }
    /// <summary>CgiReadTSCP 1024e800: the third value goes through the pointer</summary>
    Tu ticksAnd(Tu x, Tu to) {
        var (lo, a) = halves(1); var (hi, d) = halves(3); var (_, c) = halves(2); var y = m.ins(0x2c4, U4, a, x); y.appendDst(d); y.appendDst(c); var P = m.tmp(move(to), ADDR, x, to).dst; var s = m.ins(MOV, I4, cell(m.copy(P), U4, 1), x, m.copy(c)); touches(s, 0, read(x));
        if (!x.dst.no && named(x.dst)) { joined(x, lo, hi); m.ins(MOV, U8, m.copy(x.dst), x, lo); } else wanted(VOID, m.copy(lo), m.copy(hi)).before(x); return y;
    }
    /// <summary>CgiExtractQuadImmediate 1024a3c0, CgiInsertQuadImmediate 1024ae30: SSE4a with a length and a place that are no constants</summary>
    Tu field(Tu x, long n, List<Tu> A) {
        bool put = n == 0x74c; int k = put ? 2 : 1; Tu at = A[k], len = A[k + 1]; if (at.kind == 7 && len.kind == 7) return vector(x, n, A); var v = fresh(V16); m.ins(0x142, V16, v, x, A[0]); Tu f = fresh(V16); if (put) m.ins(0x142, V16, f, x, A[1]); Tu L, I, C; if (put) { C = fresh(U4); L = fresh(U4); I = fresh(U4); } else { L = fresh(U4); I = fresh(U4); C = fresh(U4); }
        void small(Tu to, Tu from) { if (put) m.ins(MOV, U1, half(to, U1), x, force(x, from, U1)); else m.ins(0x160, U4, to, x, force(x, from, U1)); m.ins(AND, U4, to, x, to, m.num(U4, 0x3f)); }
        small(L, len); m.ins(SHL, U4, C, x, L, m.num(U1, 8)); small(I, at); m.ins(OR, U4, C, x, C, I); if (put) { m.ins(0x1c8, V16, f, x, f, C, m.num(U1, 4)); m.ins(0x2bf, V16, v, x, v, f); } else { m.ins(0x13e, V16, f, x, C); m.ins(0x2bd, V16, v, x, v, f); } return m.ins(0x142, x.dst.type, m.copy(x.dst), x, v);
    }
    /// <summary>CgiLockCmpXchg128 1024b630: rcx:rbx is the new value, rdx:rax the old one, which comes from memory and goes back there</summary>
    Tu compareExchange16(Tu x, List<Tu> A, bool ahead) {
        long to = written(x), from = read(x, 4); if (from == 0) from = to; if (ahead) early(x, A[0]); bool asked = wants(x) && x.dst.type == U1; var hi = load(x, 2, U8, A[1]); var lo = load(x, 4, U8, A[2]); var P = into(x, A[0].type, A[0]); Tu place() => cell(P, U8, to, 0, true);
        var c = force(x, A[3], U8); var Q = fresh(U8); m.ins(move(c), U8, Q, x, c); Tu a() => cell(Q, U8, from); Tu d() => cell(Q, U8, from, 8); var old = load(x, 1, U8, a()); var top = load(x, 3, U8, d()); var y = m.ins(0x122, U8, place(), x, place()); m.volatilize(y);
        y.appendDst(m.copy(old)); y.appendDst(m.copy(top)); foreach (var v in new[] { old, top, lo, hi }) y.append(m.copy(v)); y.appendDst(alias(to)); y.append(alias(to)); Tu f = none; if (asked) f = leaves(y, true); else y.appendDst(machineReg(0x161, STATE));
        m.ins(MOV, U8, a(), x, m.copy(old)); var r = m.ins(MOV, U8, d(), x, m.copy(top)); return asked ? m.ins(0x27a, U1, half(x.dst, U1), x, f) : r;
    }
    /// <summary>CgiXIntrin 102501e0: the state of the processor goes into memory or comes back; the mask stands in edx:eax</summary>
    Tu saved(Tu x, long n, List<Tu> A) {
        if (n == 0x7ae) {
            var d = pinned(3, U8); var a = pinned(1, U8); var c = pinned(0x12, U4); m.ins(MOV, U8, d, x, A[1]); m.ins(MOV, U8, a, x, d); m.ins(SHR, U8, d, x, d, m.num(U1, 32)); var h = half(d, U4); h.phys = physical(0x13); var l = half(a, U4); l.phys = physical(0x11); m.ins(MOV, U4, c, x, A[0]); return act(x, 0x2cc, VOID, m.copy(c), h, l);
        }
        if (n == 0x7ad) {
            var a = pinned(0x11, U4); var d = pinned(0x13, U4); var c = pinned(0x12, U4); m.ins(MOV, U4, c, x, A[0]); var y = act(x, 0x2cb, U4); y.appendDst(a); y.appendDst(d); y.append(m.copy(c)); var h = half(d, U8); h.phys = physical(3); m.ins(SHL, U8, h, x, h, m.num(I4, 32)); var l = half(a, U8); l.phys = physical(1); var z = m.ins(OR, U8, l, x, l, h); m.ins(MOV, U8, m.copy(x.dst), x, m.copy(l)); return z;
        }
        var (op, save) = n switch { 0x7ac => (0x2c5, false), 0x7ab => (0x2c7, true), 0x7aa => (0x2c6, true), 0x923 => (0x2ca, true), 0x922 => (0x2c9, true), 0x928 => (0xe8, false), 0x927 => (0xe7, false), 0x926 => (0xea, true), 0x925 => (0xe9, true), _ => (0x2c8, false) }; Tu lo = none, hi = none;
        if (n is not (>= 0x925 and <= 0x928)) { var k = into(x, U8, A[1]); var s = into(x, U8, k); m.ins(SHR, U8, s, x, s, m.num(U1, 32)); lo = half(k, U4); hi = half(s, U4); }
        var P = into(x, U8, A[0]); var w = act(x, op, VOID); var e = cell(P, U8, read(x)); if (save) w.appendDst(e); else w.append(e); if (!lo.no) { w.append(lo); w.append(hi); } return touches(w, read(x), written(x));
    }
    /// <summary>CgiRdWrXMSR 1024dd10: a machine register whose two halves are values of their own</summary>
    Tu extended(Tu x, bool write, List<Tu> A) {
        if (write) { var l = pinned(1, U8); var h = pinned(3, U8); var c = pinned(0x12, U4); m.ins(MOV, U4, c, x, A[0]); m.ins(MOV, U8, h, x, A[1]); m.ins(MOV, U8, l, x, A[2]); var y = act(x, 0x2b1, U4, m.copy(c), m.copy(l), m.copy(h)); return touches(y, 0, written(x)); }
        var n = pinned(0x12, U4); m.ins(MOV, U4, n, x, A[0]); var lo = pinned(1, U8); var hi = pinned(3, U8); var z = act(x, 0x205, U4); z.appendDst(lo); z.appendDst(hi); z.append(m.copy(n)); touches(z, read(x), 0); m.ins(MOV, U8, cell(A[1], U8, written(x)), x, m.copy(hi)); return m.ins(MOV, U8, m.copy(x.dst), x, m.copy(lo));
    }
    /// <summary>CgiFixVPROTI 1024a6f0: XOP, a rotation whose count is no constant: the count is spread over all elements</summary>
    Tu turned(Tu x, long n, List<Tu> A) {
        if (A[1].kind == 7) return vector(x, n, A); var v = m.tmp(0x142, V16, x, A[0]).dst; var c = fresh(U4); m.ins(0x160, I4, c, x, force(x, A[1], I1)); var (op, times, order) = n switch { 0x8f5 => (0x44c, 0x1010101, 0), 0x8f6 => (0x44d, 0x10001, 0), 0x8f7 => (0x44e, 0, 0), _ => (0x44f, 0, 0x44) };
        Tu s = fresh(U4); if (times != 0) m.ins(0xf5, I4, s, x, c, m.num(U4, times)); else s = c; var w = m.tmp(0x13e, V16, x, s).dst; var all = m.tmp(0x1de, V16, x, m.copy(w), m.num(U1, order)).dst; return m.ins(op, V16, m.copy(x.dst), x, m.copy(v), m.copy(all));
    }
    /// <summary>CgiBEXTR 10248fb0: start and length in one register</summary>
    Tu cutOut(Tu x, List<Tu> A) {
        Tu s = A[1], l = A[2], c = m.reg(U4, m.temp(U4));
        if (s.kind == 7 && l.kind == 7) m.ins(MOV, U4, c, x, m.num(U4, s.val & 0xff | l.val << 8)); else if (s.kind == 7) { m.ins(MOV, U4, c, x, l); m.ins(SHL, U4, c, x, c, m.num(U4, 8)); m.ins(OR, U4, c, x, c, m.num(U4, s.val & 0xff)); }
        else { m.ins(MOV, U4, c, x, s); var h = m.reg(U4, m.temp(U4)); m.ins(MOV, U4, h, x, l); m.ins(SHL, U4, c, x, c, m.num(U4, 0x18)); m.ins(0x28b, U4, c, x, c, h, m.num(U4, 0x18)); }
        c = m.copy(c); if (x.type == U8) m.retype(c, 0, U8); var y = m.ins(0x476, x.type, m.copy(x.dst), x, A[0], c); y.appendDst(machineReg(0x161, STATE)); return y;
    }
    Tu reachable(Tu x, Tu v) { if (named(v) || v.kind == 6) return v; var t = fresh(v.type); m.ins(move(v), v.type, t, x, v); return t; }
    /// <summary>an instruction that changes the flags by the compiler's table of properties says so</summary>
    Tu flagged(Tu y) { if ((m.glob(0x10009fd8 + 8 * y.op) & 2) != 0) y.appendDst(machineReg(0x161, STATE)); return y; }
    /// <summary>CgiMULX 1024c400</summary>
    Tu twoResults(Tu x, List<Tu> A) {
        long T = x.type; var y = act(x, 0x4e1, T, A[0]); Tu l = wants(x) ? m.copy(x.dst) : none, h = A[2]; bool nowhere = h.kind == 7 && h.val == 0; if (nowhere && l.no) { y.op = 0x4f6; return y; } var d = m.reg(T, m.temp(T)); d.phys = physical(T == U4 ? 0x13 : 3); m.ins(MOV, T, d, y, A[1]); y.append(m.copy(d)); var hi = m.reg(T, m.temp(T));
        if (nowhere) wanted(T, m.copy(hi)).before(x); else { Tu e; if (h.kind is 5 or 3) { e = first(x, h, T, false); } else e = cell(h, T, written(x)); m.ins(MOV, T, e, x, m.copy(hi)); } y.appendDst(hi); if (l.no) { l = m.reg(T, m.temp(T)); wanted(T, m.copy(l)).before(x); } y.appendDst(l); return y;
    }
    /// <summary>CgiVmInstrGenerateDst 1024f8c0: the answer is made of the carry and the zero flag</summary>
    Tu answered(Tu x, Tu y) {
        touches(y, 1, 1); if (x.dst.no || !named(x.dst)) { y.appendDst(machineReg(0x161, STATE)); return y; } Tu behind(Tu at, long op, Tu to, params Tu[] s) { var z = m.ins(op, U1, to, none, s); z.after(at); return z; }
        var c = fresh(U1); var a = behind(y, 0x27a, c, leaves(y, true)); var o = fresh(U1); var b = behind(a, 0x278, o, leaves(a, true)); var f = leaves(b, true); var s = behind(b, 2, c, c, o); s.append(f); behind(s, MOV, m.copy(x.dst), c); return y;
    }
    /// <summary>CgiOverflowCheck 10150ff0: the size of `new T[n]`; when the product or the sum does not fit, it becomes -1</summary>
    Tu checkedSize(Tu x, List<Tu> A) {
        long T = x.type; var r = fresh(T); var y = m.ins(A[2].val, T, r, x, A[0], A[1]); if ((T & 0x1f000) == 0x2000 && y.op == 0x52e) { m.hit("lower: a checked product"); y.op = 0x163; } y = tuple(y); var f = pinned(0x161, STATE); y.appendDst(f); f.sym.def = y;
        var all = fresh(T); m.ins(MOV, T, all, x, m.num(T, Expr.fix(T, -1))); var z = m.ins(y.op == ADD ? 0x24 : 0x22, T, r, x, all, m.copy(f)); z.append(m.copy(r)); return m.ins(MOV, T, m.copy(x.dst), x, m.copy(r));
    }
    // ---------------------------------------------------------------- variable arguments
    /// <summary>the pointer a va_list is: a variable, or the place behind an address</summary>
    Tu list(Tu a, Tu? P) { if (a.kind == 3) { var v = m.part(a.sym, 0, I8, 8); var e = m.make(2, v.cls is 7 or 8 ? 0x4fd : 0x4fc, I8); e.sym = v; return e; } return cell(P!, I8, 1); }
    /// <summary>CgiVaArg 1024f5e0</summary>
    Tu next(Tu x, List<Tu> A) {
        Tu? P = null; if (A[0].kind != 3) { P = stored(I8); m.ins(move(A[0]), I8, P, x, A[0]); } Tu now; if (P is null) now = list(A[0], P); else { now = stored(I8); m.ins(MOV, I8, now, x, list(A[0], P)); }
        int size = (int)A[1].val; if (size > 8 || (size & size - 1) != 0) { var q = stored(I8); m.ins(MOV, I8, q, x, cell(now, I8, 1)); now = q; } if (wants(x)) m.ins(MOV, I8, m.copy(x.dst), x, now); return m.ins(ADD, I8, list(A[0], P), x, list(A[0], P), m.num(I8, 8));
    }
    /// <summary>CgiVaStart 101ae190: the address behind the last named parameter</summary>
    Tu start(Tu x, List<Tu> A) {
        Sy v; if (A[1].kind == 7) v = A[2].sym; else { v = A[1].kind is 2 or 3 ? A[1].sym : A[1].src.sym; if ((m.u32(m.T(0x850) + 0x398) & 0x78000000) != 0 && v.cls is not (4 or 5)) throw todo("va_start under a security check"); v = m.part(v, 8, I8, 8); }
        var a = m.make(3, 0x4fc, ADDR); a.sym = v; return m.ins(LEA, I8, A[0].kind == 3 ? list(A[0], null) : cell(A[0], I8, 1), x, a);
    }
    /// <summary>CgiVaEnd 1024f7e0</summary>
    Tu end(Tu x, List<Tu> A) { Tu? P = null; if (A[0].kind != 3) { P = stored(I8); m.ins(move(A[0]), I8, P, x, A[0]); } return m.ins(MOV, I8, list(A[0], P), x, m.num(I8, 0)); }
}
