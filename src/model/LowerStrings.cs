using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Part of Lower: strings, memcmp, longer blocks, and the intrinsics that reach into the stack frame (CgiLowerIntrin 10151f20 and what it calls)</summary>
public sealed partial class Lowering {
    // ---------------------------------------------------------------- helpers
    /// <summary>Tuple::FindUse: the first instruction behind x that reads a part of its target</summary>
    Tu using_(Tu x) {
        var v = x.dst.sym; bool same(Tu o) => named(o) && (o.sym == v || o.sym.@base == v.@base && o.sym.off < v.off + v.size && v.off < o.sym.off + o.sym.size);
        for (var u = x.next; !u.no; u = u.next) if (u.instr ? u.srcs().Any(same) : named(u) && same(u)) return u; return none;
    }
    static bool nought(Tu o) => o.kind == 7 && o.val == 0;
    /// <summary>`cmp result, 0`: the second source is the constant 0</summary>
    static bool tested(Tu u) => u.op == CMP && nought(u.src.next);
    /// <summary>TupCCSigned 100026ac</summary>
    static readonly long[] SIGNED = [0, 1, 2, 3, 4, 5, 6, 3, 4, 5, 6, 0, 0, 0, 0, 0, 0];
    /// <summary>CgiAllUsesCompareWithZero 1014eef0: every reader of the result compares it with 0; (all of them, only for equality)</summary>
    (bool all, bool equal) zeroTests(Tu x, bool one) {
        bool equal = true; int uses = 0; var v = x.dst.sym.@base;
        foreach (var u in m.list()) if (u.instr) foreach (var o in u.srcs()) {
            if (!named(o) || o.sym.cls != 3 || o.sym.@base != v) continue; if (++uses > 1 && one || (o.fl & 0x80) != 0 || u.op is not (CMP or 0x53d)) return (false, equal);
            if (!nought(u.src.p == o.p ? u.src.next : u.src)) return (false, equal); if (!one && asks(using_(u)) is not (1 or 2)) equal = false;
        }
        return (true, equal);
    }
    /// <summary>GetConstBytes 101505c0: the characters of a string constant, with the closing zero when there is one inside</summary>
    long? constant(Tu a, bool wide) {
        if (a.kind != 3 || (a.sym.bb & 0x80) == 0) return null; long f = m.u32(a.sym.p + 4); if (f == 0 || m.u8(f + 0x34) != 1) return null; long k = m.u8(f + 0x35), g = m.u32(f + 0x20); if (k != 0x25 && !(k == 0 && (g & 0x480) == 0x480)) return null;
        long data = m.u32(m.u32(f + 0x37) + 4), n = m.u16(data + 0xc), at = m.u32(data + 0xe), w = wide ? 2 : 1;
        for (long i = 0; i + w <= n; i += w) if ((wide ? m.u16(at + i) : m.u8(at + i)) == 0) return i + w; return n;
    }
    /// <summary>LoDoAlignedLoad 102510e0, CgiEnsureAlignedArg 1014ff00: an argument that stands in memory at a place that is not aligned for it is put together from pieces</summary>
    Tu aligned(Tu d, Tu a) {
        long at; if (a.kind == 2 || a.kind == 1 && !a.phys.no && a.phys.cls == 2) { at = m.u8(a.sym.p + 0x30); if (at == 0) return a; } else if (a.kind == 6) at = m.u8(a.p + 0x3c); else return a;
        long n = 1L << (int)(at - 1 & 31); if (n >= a.size) return a; m.hit("lower: an argument is loaded in pieces"); long T = 0x2000 | a.size; var r = fresh(T); zero(d, r); long op = n switch { 1 => 0x160, 2 => 0x162, _ => 0x161 };
        for (long off = 0; off < a.size; off += n) {
            var p = fresh(T); var s = m.copy(a); if (s.kind == 6) { s.type = 0x2000 | n; s.disp += (int)off; } else change(s, off, 0x2000 | n); m.ins(op, T, p, d, s);
            if (off != 0) m.ins(SHL, T, p, d, p, m.num(I1, off * 8)); m.ins(OR, T, r, d, r, p);
        }
        d.replace(a, r); return d.src;
    }
    void arguments(Tu x, List<Tu> A) { int i = 0; foreach (var o in x.srcs().ToList()) if (named(o) && !o.sym.def.no) { A[i] = aligned(o.sym.def, A[i]); i++; } }
    /// <summary>the result of a compare: 0 when all was equal, otherwise -1 or 1 out of the carry</summary>
    Tu outcome(Tu x, long T, Tu differ, Tu r) {
        m.ins(MOV, T, r, x, m.num(T, 0)); var done = mark(); goes(x, done); differ.before(x); m.ins(0x10a, T, r, x, machineReg(0x161, STATE)); var last = m.ins(OR, T, r, x, r, m.num(T, 1)); done.before(x); return last;
    }
    Tu answer(Tu x, long T, Tu v) { var to = x.dst; bool known = named(to) && !to.sym.def.no; var y = m.ins(MOV, T, m.copy(to), x, v); if (known) to.sym.def = y; return y; }
    /// <summary>a comparison and the jump that asks it</summary>
    Tu differs(Tu x, long T, Tu a, Tu b, long cc, Tu to) { var f = pinned(0x161, STATE); var y = m.ins(CMP, T, f, x, a, b); f.sym.def = y; asks(x, cc, to, f, y); return y; }
    /// <summary>the difference of two characters or pieces and the jump when it is not 0</summary>
    Tu difference(Tu x, long op, long T, Tu r, Tu v, Tu a, Tu b, Tu? to, Tu? early = null) {
        m.ins(op, T, r, early ?? x, a); m.ins(op, T, v, x, b); var y = m.ins(SUB, T, r, x, r, v); if (to is not null) { var f = leaves(y, true); asks(x, 2, to, f, y); } return y;
    }
    /// <summary>the comparison and the jump that used the result are not needed any more</summary>
    void consumed(Tu cmp, Tu j) { cmp.op = 0x4f6; j.unhook(); j.remove(); }

    // ---------------------------------------------------------------- memcmp
    /// <summary>CgiBestMemcmpExpansionMethod 1014efe0: how it is written and how the result is used: 1 the difference, 2 the comparison itself, 3 a jump when equal, 4 a jump when not</summary>
    (int how, int use, bool pieces, Tu cmp, Tu user) best(Tu x, List<Tu> A, long w, bool made) {
        if (A[2].kind != 7 || m.T(0x1073c) == 1) return (0, 0, false, none, none); long n = A[2].val; if (n == 0) return (1, 0, false, none, none);
        int use = 0; bool pieces = false; Tu cmp = none, user = none; var d = x.dst;
        if (!d.no && named(d) && d.sym.cls == 3) {
            var c = x.next; bool asked = false; if (!c.no && c.instr && tested(c) && named(c.dst) && c.dst.sym.cls == 3 && c.srcs().Any(o => named(o) && o.sym == d.sym)) {
                var j = c.next; if (!j.no && j.instr && j.op == 0xff && j.srcs().Any(o => named(o) && o.sym == c.dst.sym) && asks(j) is 1 or 2 && zeroTests(x, true).all) { asked = true; cmp = c; user = j; use = asks(j) == 2 ? 4 : 3; pieces = true; }
            }
            if (!asked) {
                var u = using_(x); var y = x.next; while (y != u && y.instr && y.op is MOV or LEA) y = y.next;
                if (!u.no && u == y && tested(u) && using_(u) is var t && asks(t) is var cc && cc == SIGNED[cc] && zeroTests(x, true).all) { cmp = u; user = t; use = 2; pieces = cc is 1 or 2; }
                else if (!u.no && tested(u) && zeroTests(x, false) is (true, var equal)) { use = 1; pieces = equal; }
            }
        }
        if (made || m.u8(x.p + 0x4a) != 0) pieces = false; long k = w * n, count = pieces ? k / 8 + k % 8 / 4 + k % 4 / 2 + k % 2 : n; int how = 0;
        if (count <= 3) how = 2; else if (speed && n <= (made ? 8 : 6)) how = 3; else if (speed && made && w >= 2) how = 4; return (how, use, pieces, cmp, user);
    }
    /// <summary>CgiMemcmp 1014edc0; `made`: out of a comparison of strings</summary>
    Tu memcmp(Tu x, List<Tu> A, long w, bool made) {
        var (how, use, pieces, cmp, user) = best(x, A, w, made); long T = x.type; if (how == 0) { if (made) m.w16(x.p + 0x48, w == 2 ? 0x34d : 0xa5); return library(x, !made ? "memcmp" : w == 2 ? "wcscmp" : "strcmp"); }
        if (how == 1) { m.hit("lower: memcmp of nothing"); var z = x.dst; long Z = z.type; if (named(z) && !z.sym.def.no) { var y = zero(x, m.copy(z)); z.sym.def = y; return y; } var t = own(Z); t.sym.def = zero(x, t); return m.ins(MOV, Z, m.copy(z), x, t); }
        arguments(x, A); return how == 2 ? unrolled(x, A, w, use, pieces, cmp, user) : how == 3 ? looped(x, A, w, use, cmp, user) : paired(x, A, w, use == 2 ? 1 : use, cmp, user);
    }
    /// <summary>CgiMemcmpUnroll 1014f260</summary>
    Tu unrolled(Tu x, List<Tu> A, long w, int use, bool pieces, Tu cmp, Tu user) {
        long T = x.type; var L = fresh(I8); m.ins(move(A[0]), I8, L, x, A[0]); long ls = read(x); var R = fresh(I8); m.ins(move(A[1]), I8, R, x, A[1]); long rs = read(x, 2), all = A[2].val * w, p = pieces ? 8 : w; Tu? r = null; Tu last = none;
        if (use == 2) {
            for (long q = p; q >= w; q >>= 1) if (q == all) {
                m.hit("lower: memcmp becomes one comparison"); long P = 0x2000 | q; Tu a = cell(L, P, ls), b = cell(R, P, rs); var v = fresh(P); var y = m.ins(MOV, P, v, x, a); cmp.replace(cmp.src, m.copy(v)); cmp.replace(cmp.src.next, b); cmp.type = P; change(user, UNSIGNED[asks(user)]); return y;
            }
            use = 1;
        }
        m.hit("lower: memcmp in pieces"); var differ = use == 4 ? user.label() : mark(); long rest = all;
        for (; p >= w; p >>= 1) for (; rest >= p; rest -= p) {
            long P = 0x2000 | p, off = all - rest; Tu a = cell(L, P, ls, off), b = cell(R, P, rs, off);
            if (use == 1) {
                if (p > (T & 0xfff)) { m.hit("lower: memcmp gives eight bytes"); wider(x, fresh(P)); T = P; } var v = fresh(T); r ??= fresh(T); last = difference(x, p switch { 1 => 0x160, 2 => 0x162, 4 when (T & 0xfff) > 4 => 0x161, _ => MOV }, T, r, v, a, b, rest > p ? differ : null);
            } else { var v = fresh(P); m.ins(MOV, P, v, x, a); last = use == 3 && rest <= p ? differs(x, P, v, b, 1, user.label()) : differs(x, P, v, b, 2, differ); }
        }
        if (use is 0 or 2) { r = fresh(T); last = outcome(x, T, differ, r); } else if (use != 4) differ.before(x); if (use is 3 or 4) { consumed(cmp, user); return last; } return answer(x, T, r!);
    }
    /// <summary>CgiMemcmpReplaceMemcmpDst 1024d5f0: the result gets eight bytes, everywhere it is read</summary>
    void wider(Tu x, Tu r) {
        var v = x.dst.sym.@base; x.replaceDst(x.dst, r); x.type = r.type;
        foreach (var u in m.list()) if (u.instr) foreach (var o in u.srcs().ToList()) if (named(o) && o.sym.cls == 3 && o.sym.@base == v) { u.replace(o, m.copy(r)); u.type = r.type; foreach (var s in u.srcs()) s.type = r.type; }
    }
    /// <summary>CgiMemcmpLoop 1014f900: one element per turn</summary>
    Tu looped(Tu x, List<Tu> A, long w, int use, Tu cmp, Tu user) {
        m.hit("lower: memcmp in a loop"); long T = x.type, E = 0x2000 | w; int scale = w == 2 ? 1 : 0; if (use != 4) mark(); var r = fresh(T); var i = fresh(I8); m.ins(MOV, I8, i, x, m.num(I8, 0)); var L = fresh(I8); m.ins(MOV, I8, L, x, A[0]); var R = fresh(I8); m.ins(MOV, I8, R, x, A[1]); var n = fresh(I8); m.ins(MOV, I8, n, x, A[2]);
        var top = mark(true); top.before(x); long ls = read(x), rs = read(x, 2); var step = m.ins(ADD, I8, i, x, i, m.num(I8, 1)); Tu a = indexed(L, i, E, ls, scale), b = indexed(R, i, E, rs, scale, -w); Tu differ, last;
        if (use == 1) { var d = fresh(T); differ = mark(); difference(x, w == 1 ? 0x160 : 0x162, T, r, d, a, b, differ, step); differs(x, I8, i, n, 2, top); differ.before(x); return answer(x, T, r); }
        var v = fresh(E); m.ins(MOV, E, v, step, a); differ = use == 4 ? user.label() : mark(); differs(x, E, v, b, 2, differ); last = differs(x, I8, i, n, 2, top);
        if (use == 2) {
            m.ins(SUB, I8, L, x, L, m.num(I8, w)); differ.before(x); var f = pinned(0x161, STATE); last = m.ins(CMP, E, f, x, v, m.copy(b)); f.sym.def = last; var old = user.srcs().First(o => named(o) && o.sym == cmp.dst.sym); user.replace(old, m.copy(f)); cmp.op = 0x4f6; change(user, UNSIGNED[asks(user)]); return last;
        }
        if (use == 0) { outcome(x, T, differ, r); return answer(x, T, r); } if (use == 3) { goes(x, user.label()); differ.before(x); } consumed(cmp, user); return last;
    }
    /// <summary>CgiMemcmpLoopUnroll2 1024ce70: two elements per turn</summary>
    Tu paired(Tu x, List<Tu> A, long w, int use, Tu cmp, Tu user) {
        m.hit("lower: memcmp in a loop of two"); long T = x.type, E = 0x2000 | w; int scale = w == 2 ? 1 : 0; if (use != 4) mark(); var r = fresh(T); var L = fresh(I8); m.ins(MOV, I8, L, x, A[0]); var R = fresh(I8); m.ins(MOV, I8, R, x, A[1]); var n = fresh(I8); long odd = A[2].val & 1; m.ins(MOV, I8, n, x, A[2]);
        var i = fresh(I8); m.ins(MOV, I8, i, x, m.num(I8, -odd)); Tu? middle = null; if (odd != 0) { middle = mark(); goes(x, middle); } var top = mark(true); top.before(x); var differ = use == 4 ? user.label() : mark(); long ls = read(x), rs = read(x, 2);
        void one(long off) { Tu a = indexed(L, i, E, ls, scale, off), b = indexed(R, i, E, rs, scale, off); if (use == 1) { difference(x, w == 1 ? 0x160 : 0x162, T, r, fresh(T), a, b, differ); return; } var v = fresh(E); m.ins(MOV, E, v, x, a); differs(x, E, v, b, 2, differ); }
        one(0); middle?.before(x); one(w); m.ins(ADD, I8, i, x, i, m.num(I8, 2)); var last = differs(x, I8, i, n, 2, top);
        if (use == 0) { outcome(x, T, differ, r); return answer(x, T, r); } if (use == 1) { differ.before(x); return answer(x, T, r); } if (use == 3) { goes(x, user.label()); differ.before(x); } consumed(cmp, user); return last;
    }

    // ---------------------------------------------------------------- strings
    /// <summary>CgiStringLengthMain 101508d0: a counter from -1 on</summary>
    Tu length(Tu x, List<Tu> A, bool wide) {
        if (x.dst.no) return x.next; m.hit("lower: strlen in a loop"); long P = A[0].type, C = wide ? I2 : I1, S = ADDR; var p = own(P); p.sym.def = m.ins(move(A[0]), P, p, x, A[0]); var s = stored(P); m.ins(MOV, P, s, x, p); var n = stored(S); m.ins(MOV, S, n, x, m.num(S, -1));
        var top = mark(true); top.before(x); m.ins(0xf7, S, n, x, n); var b = own(P); b.sym.def = m.ins(MOV, P, b, x, s); var i = own(S); i.sym.def = m.ins(MOV, S, i, x, n); differs(x, C, indexed(b, i, C, read(x), wide ? 1 : 0), m.num(C, 0), 2, top); var v = own(S); v.sym.def = m.ins(MOV, S, v, x, n); return settle(x, m.copy(x.dst), v);
    }
    /// <summary>CgiStringCompare 1014ff60: with a constant it is a memcmp of its length; otherwise a loop, by the difference when only the sign or equality is asked</summary>
    Tu compared(Tu x, List<Tu> A, bool wide) {
        long E = wide ? I2 : I1, w = wide ? 2 : 1, op = wide ? 0x162 : 0x160, T = x.type;
        for (int k = 0; k < 2; k++) if (constant(A[k], wide) is long n) {
            m.hit("lower: strcmp with a constant"); A.Add(m.num(U8, n / w)); var t = m.tmp(0x50d, U8, x, A[2]); var o = m.use(t.dst); o.next = x.src.next.next; x.src.next.next = o; m.w16(x.p + 0x48, 0xaa); var y = memcmp(x, A, w, true); if (x.kind != 0xe) t.remove(); return y;
        }
        bool sign = !x.dst.no && named(x.dst) && x.dst.sym.cls == 3 && using_(x) is var u && !u.no && tested(u) && zeroTests(x, false).all; m.hit(sign ? "lower: strcmp by the difference" : "lower: strcmp");
        var L = fresh(I8); var D = fresh(I8); m.ins(MOV, I8, L, x, A[0]); m.ins(SUB, I8, D, x, A[1], L); var top = mark(true); top.before(x); var done = mark(); var r = fresh(T); Tu a = cell(L, E, read(x)), b = indexed(L, D, E, read(x, 2), 0);
        void again(long V, Tu v) { m.ins(ADD, I8, L, x, L, m.num(I8, w)); var z = pinned(0x161, STATE); var y = m.ins(TEST, V, z, x, v, m.copy(v)); z.sym.def = y; asks(x, 2, top, z, y); }
        if (sign) { var v = fresh(T); difference(x, op, T, r, v, a, b, done); again(T, v); }
        else { var differ = mark(); var v = fresh(E); m.ins(MOV, E, v, x, a); differs(x, E, v, b, 2, differ); again(E, v); m.ins(MOV, T, r, x, m.num(T, 0)); goes(x, done); differ.before(x); m.ins(0x10a, T, r, x, machineReg(0x161, STATE)); m.ins(OR, T, r, x, r, m.num(T, 1)); }
        done.before(x); return answer(x, T, r);
    }
    /// <summary>CgiStringCat 1014e1d0 with CgiStringEndMain 1014e600: the end of the first string is looked for, then the second one is copied</summary>
    Tu joinedTo(Tu x, List<Tu> A, bool wide) {
        long C = wide ? I2 : I1, w = wide ? 2 : 1; int scale = wide ? 1 : 0; Tu d = x.dst, sets = none; if (!d.no) { if (d.kind == 0xb) { sets = d; d = none; } else sets = d.next; if (!d.no) { var o = d; d = m.copy(d); x.dropDst(o); } }
        var start = fresh(I8); m.ins(MOV, ADDR, start, x, A[0]); long to = written(x), P = start.type; var p = own(P); p.sym.def = m.ins(move(start), P, p, x, start); var at = stored(P); m.ins(MOV, P, at, x, p); m.ins(SUB, P, at, x, at, m.num(I8, w)); var top = mark(true); top.before(x); m.ins(ADD, P, at, x, at, m.num(I8, w));
        var q = own(P); q.sym.def = m.ins(MOV, P, q, x, at); differs(x, C, cell(q, C, read(x)), m.num(C, 0), 2, top); var end = own(P); end.sym.def = m.ins(MOV, P, end, x, at); A[0] = end; Tu last;
        if (constant(A[1], wide) is long n) { m.hit("lower: strcat of a constant"); A.AddRange([m.num(U8, n), m.num(U8, w), m.num(U8, w)]); m.w16(x.p + 0x48, 0xac); last = move(x, A, to, read(x), false); }
        else {
            m.hit("lower: strcat"); long from = read(x, 2); var D = fresh(I8); m.ins(MOV, ADDR, D, x, end); var S = fresh(I8); m.ins(MOV, ADDR, S, x, A[1]); var i = fresh(I8); zero(x, i); var c = fresh(C); var loop = mark(true); loop.before(x);
            m.ins(MOV, C, c, x, indexed(S, i, C, from, scale)); m.ins(MOV, C, indexed(D, i, C, to, scale), x, c); m.ins(0xf7, I8, i, x, i); var z = pinned(0x161, STATE); var y = m.ins(TEST, C, z, x, c, m.copy(c)); z.sym.def = y; last = asks(x, 2, loop, z, y);
        }
        if (!d.no) m.ins(MOV, I8, d, x, start); return last;
    }

    // ---------------------------------------------------------------- longer blocks
    /// <summary>CgiGcpuClassifyMemBlockType 101ae930</summary>
    static int sort(long size) => size == 0 ? 5 : size <= 0x80 ? 1 : size <= 0x84 ? 2 : size <= 0x10000 ? 3 : 4;
    long pieceLimit => speed ? 10 : 4;
    bool quick => m.u8(m.T(0x850) + 0x363) != 0;
    /// <summary>CgiGcpuMemcpyBlkMovAlignedXMMUnrollWorthIt 101aee50; a, b: the alignments of source and target up to 16</summary>
    bool vectors(Tu x, List<Tu> A, long size, long a, long b, bool elements) {
        long at = Math.Max(a, b); if (at < 16 && (!quick || m.u8(x.p + 0x4a) != 0 || reals(at, size, A[0], A[1])) || sort(size) == 5) return false; if (elements && a != b && !eightElements(x, false, A)) return false; long n = size / (quick ? 16 : at); return n > 0 && n < pieceLimit;
    }
    /// <summary>MakeMultiSrc 0x20c, 0x20f: a string instruction with the sets of the intrinsic</summary>
    Tu repeated(Tu x, bool fill, long T, List<Tu> A, long to, long from) { m.hit("lower: a string instruction for a block"); var y = act(x, fill ? 0x20f : 0x20c, T, A[0], fill ? force(x, A[1], U8) : A[1], force(x, A[2], U8)); return touches(y, fill ? 0 : from, to); }
    /// <summary>LoUnalignedMoveOpcode or LoMoveOpcode, twice</summary>
    void carried(Tu x, long T, Tu to, Tu from) { var v = fresh(T); m.ins(by(T, !quick), T, v, x, from); m.ins(by(T, !quick), T, to, x, v); }
    /// <summary>CgiXmmLoopForBlockIntrin 10154110: 128 bytes per turn when both sides are aligned to 16; otherwise the library's function is called</summary>
    Tu byVectors(Tu x, List<Tu> A, long size, long to, long from) {
        m.hit("lower: a block is moved in a loop of xmm registers"); const long V = 0xc010; long rest = size & 0x7f; var D = fresh(ADDR); m.ins(MOV, ADDR, D, x, A[0]); var S = fresh(ADDR); m.ins(MOV, ADDR, S, x, A[1]); Tu call = none;
        if (!quick) { var both = fresh(ADDR); m.ins(MOV, ADDR, both, x, S); m.ins(OR, ADDR, both, x, both, D); var t = m.ins(AND, U8, both, x, both, m.num(U8, 0xf)); var f = leaves(t, true); call = mark(); asks(x, 2, call, f, t); }
        var last = turns(x, size >> 7, () => { long db = 0, sb = 0; for (long off = 0; off < 0x80; off += 16) { carried(x, V, cell(D, V, to, off - db), cell(S, V, from, off - sb)); if (off == 0x60) { db = 0x80; m.ins(ADD, U8, D, x, D, m.num(U8, db)); } if (off == 0x70) { sb = 0x80; m.ins(ADD, U8, S, x, S, m.num(U8, sb)); } } });
        long at = 0; for (; rest >= 16; rest -= 16, at += 16) carried(x, V, cell(D, V, to, at), cell(S, V, from, at)); for (long p = 8; p >= 1; p >>= 1) for (; rest >= p; rest -= p, at += p) last = m.ins(MOV, 0x2000 | p, cell(D, 0x2000 | p, to, at), x, cell(S, 0x2000 | p, from, at));
        if (quick) return last; var done = mark(); goes(x, done); call.before(x); done.after(x); return library(x, "memcpy");
    }
    /// <summary>CgiMakeAlignedStringInstrConstCount 10151360: a string instruction for the whole elements, the rest one by one behind it</summary>
    Tu strung(Tu x, bool fill, List<Tu> A, long size, long to, long from) {
        m.hit("lower: a block and its rest by string instructions"); long u = Math.Min(promised(A[0], A[3], 8, true), promised(A[0], fill ? A[3] : A[4], 8, true)), T = 0x2000 | u, rest = size % u; Tu s = A[1]; if (fill) { var v = value(x, s, u); s = m.reg(T, m.part(v.sym, 0, T, u)); s.phys = v.phys; }
        Tu D = none, S = none; if (rest != 0) { D = fresh(U8); S = fill ? s : fresh(U8); } Tu y = none; void ahead(Tu z, Tu o) { o = m.use(m.copy(o)); o.next = z.dst; z.dst = o; }
        if (size == rest) { m.ins(MOV, U8, D, x, A[0]); if (!fill) m.ins(MOV, U8, S, x, s); } else { y = touches(act(x, fill ? 0x20f : 0x20c, T, A[0], s, m.num(U8, size / u)), fill ? 0 : from, to); if (rest != 0) { if (!fill) ahead(y, S); ahead(y, D); } }
        for (long p = u >> 1; p >= 1; p >>= 1) for (; rest >= p; rest -= p) { y = touches(act(x, fill ? 0x29c : 0x153, 0x2000 | p, m.copy(D), m.copy(S)), fill ? 0 : from, to); if (!fill) ahead(y, S); ahead(y, D); } return y;
    }
    /// <summary>a loop that counts down to 0</summary>
    Tu turns(Tu x, long n, Action body) { var c = fresh(U8); m.ins(MOV, U8, c, x, m.num(U8, n)); var top = mark(true); top.before(x); body(); var y = m.ins(0x75, U8, c, x, c); var f = leaves(y, true); return asks(x, 2, top, f, y); }
    /// <summary>CgiLoopForBlockIntrin 101aacb0: four moves or eight stores per turn; `u` = the size of one</summary>
    Tu byTurns(Tu x, bool fill, List<Tu> A, long size, long u, long to, long from) {
        long chunk = u * (fill ? 8 : 4), rest = size % chunk, T = 0x2000 | u; m.hit(fill ? "lower: a block is filled in a loop" : "lower: a block is moved in a loop"); Tu D, S = none, s = none;
        if (fill) { s = fresh(T); m.ins(MOV, T, s, x, pattern(x, m.copy(A[1]), T)); D = fresh(ADDR); m.ins(MOV, ADDR, D, x, A[0]); } else { D = fresh(ADDR); m.ins(MOV, ADDR, D, x, A[0]); S = fresh(ADDR); m.ins(MOV, ADDR, S, x, A[1]); }
        var last = turns(x, size / chunk, () => { long db = 0, sb = 0; for (long off = 0; off < chunk; off += u) { var t = cell(D, T, to, off - db); m.ins(MOV, T, t, x, fill ? m.copy(s) : cell(S, T, from, off - sb)); if (off == u * 2) { db = chunk; m.ins(ADD, U8, D, x, D, m.num(U8, db)); } if (!fill && off == u * 3) { sb = chunk; m.ins(ADD, U8, S, x, S, m.num(U8, sb)); } } });
        long at = 0; for (long p = u; p >= 1; p >>= 1) for (; rest >= p; rest -= p, at += p) { long P = 0x2000 | p; var t = cell(D, P, to, at); if (fill) s = force(x, m.copy(s), P); last = m.ins(MOV, P, t, x, fill ? s : cell(S, P, from, at)); } return last;
    }
    /// <summary>CgiSetupRepeatedPatternForBlockInit 101ab440: the element that fills, repeated over a wider one</summary>
    Tu pattern(Tu x, Tu v, long T) {
        long n = v.size, k = T & 0xfff; if (n == k) return m.copy(v);
        if (v.kind == 7) { long a = n < 8 ? v.val & (1L << (int)(n * 8)) - 1 : v.val, r = 0; for (long i = 0; i < k; i += n) r |= a << (int)(i * 8); return m.num(T, r); }
        var o = fresh(T); if (k == 8 && n == 1) { o.phys = low(1, 8); m.ins(0x160, T, o, x, force(x, m.copy(v), U1)); m.ins(0x163, U8, o, x, m.num(U8, 0x0101010101010101), o); return o; }
        m.ins(n == 1 ? 0x160 : n == 2 ? 0x162 : 0x161, T, o, x, v); var part = fresh(T); for (long i = n; i < k; i *= 2) doubled(x, T, o, part, i * 8); return o;
    }
    void doubled(Tu x, long T, Tu r, Tu part, long bits) { m.ins(MOV, T, part, x, r); m.ins(SHL, T, r, x, r, m.num(U1, bits)); m.ins(OR, T, r, x, r, part); }
    /// <summary>CgiGcpuBlockIntrinBreakAlignOracle 10151930 for elements: pieces of 8 bytes whatever their size</summary>
    bool eightElements(Tu x, bool fill, List<Tu> A) => (m.u32(m.T(0x850) + 0x394) & 0x10000000) == 0 && m.u8(x.p + 0x4a) == 0 && (fill ? A[1].kind == 7 : callable(x)) && (quick || A[0].kind != 3 || A[0].sym.off % 8 == 0);
    /// <summary>CgiBlkMovToCallLegal 10155420: source and target may not overlap</summary>
    bool callable(Tu x) => m.u8(x.p + 0x4a) == 0 && !m.meets(written(x), read(x));
    /// <summary>CgiBlockIntrin 10155280: the moves (0x96) and fills (0x97) that loops have become; the length counts elements of x+0x40 bytes</summary>
    Tu elements(Tu x, List<Tu> A, bool fill) {
        long e = unchecked((short)m.u16(x.p + 0x40)), flags = m.u32(m.T(0x850) + 0x398), to = written(x), from = fill ? 0 : read(x), name = m.T(0xdd24); string own = ""; if (name != 0 && m.u32(name + 4) is var s && s != 0) for (int i = 0; i < 7 && m.u8(s + i) != 0; i++) own += (char)m.u8(s + i); Tu k = A[2]; while (A.Count < 5) A.Add(none);
        bool may = ((m.u32(m.T(0x850) + 0x394) & 0x40000) != 0 || (flags & 2) == 0) && own != (fill ? "memset" : "memcpy") && !(fill && m.u8(x.p + 0x4b) != 0 && speed); long size = k.kind == 7 ? e * k.val : 0; int c = sort(size);
        if (!fill && vectors(x, A, size, align(A[1], 16), align(A[0], 16), true)) { wide(x, A, size, to, from); return x.prev; } bool eight = eightElements(x, fill, A); if (c == 1 && (eight ? size / 8 : k.val) <= pieceLimit) { pieces(x, fill, A, size, to, from, eight ? 8 : e); return x.prev; }
        bool call = may && (fill ? A[1].kind == 7 && A[1].val == 0 || e == 1 : callable(x)); if (speed && c is 2 or 3 && (A[1].kind == 7 || A[1].size == 8) && (e == 8 || !call)) { long u = eight ? 8 : e; if (size > u * (fill ? 8 : 4)) return byTurns(x, fill, A, size, u, to, from); pieces(x, fill, A, size, to, from, u); return x.prev; }
        if (!call) return repeated(x, fill, 0x1000 | e, A, to, from); m.hit("lower: a loop becomes a library call"); var n = x.src.next.next; var d = n.sym.def;                       // CgiBlkInitOrMovToCall 10155740
        if (d.src.kind == 7) d.replace(d.src, m.num(d.type, e * d.src.val)); else { var b = fresh(U8); m.ins(MOV, U8, b, d, force(d, d.src, U8)); if (e > 1) m.ins(SHL, U8, b, d, b, m.num(I1, (long)Math.Log2(e))); d.replace(d.src, m.copy(b)); change(d.dst, 0, U8); d.type = U8; change(n, 0, U8); } return library(x, fill ? "memset" : "memcpy");
    }

    // ---------------------------------------------------------------- the stack frame
    /// <summary>CgiSetjmp 100e8880: the buffer comes in rcx, the frame's register in rdx</summary>
    Tu jumpBack(Tu x, List<Tu> A, string name) {
        m.hit("lower: setjmp"); var d = x.dst; Tu r = none; if (!d.no && named(d)) { r = fresh(d.type); r.phys = low(1, d.size); m.ins(MOV, d.type, m.copy(d), none, r).after(x); } var b = pinned(2, I8); m.ins(move(A[0]), I8, b, x, A[0]); var f = pinned(3, I8); bool moving = (m.u32(m.func + 0xe4) & 0x1000) != 0 || (m.u32(m.func + 0xe8) & 0x100) != 0; m.ins(MOV, I8, f, x, machineReg(moving ? 6 : 5, I8));
        var c = MdmInsertEntryExit.function(m, name, x.type, 0); c.before(x); if (!r.no) c.appendDst(r); else if (!d.no) c.appendDst(m.copy(d)); m.w8(c.p + 0x41, m.u8(c.p + 0x41) | 0x10); c.append(b); c.append(f); destroyed(c); c.append(machineReg(5, I8)); foreach (var o in x.dsts().ToList()) if (o.kind == 0xb) c.appendDst(alias(m.u32(o.p + 0x24))); return c;
    }
    /// <summary>CgiAlloca 100e86c0: rounded up to 16; a constant below the limit is only touched, everything else goes through __chkstk</summary>
    Tu grown(Tu x, List<Tu> A) {
        var n = force(x, A[0], I8); bool touch = false;
        if (n.kind != 7) {
            m.hit("lower: alloca of any size"); var r = fresh(I8); m.ins(ADD, I8, r, x, n, m.num(I8, 15)); var fits = mark(); fits.before(x); var f = fresh(STATE); f.phys = f.sym; var c = m.ins(0x53d, U8, f, fits, r, n); f.sym.def = c; var j = m.jump(fits, c); j.op = 0x546; j.cc = 4; j.asks(c); j.src.next = m.use(m.copy(f));
            m.ins(COPY, I8, r, fits, m.num(I8, 0x0ffffffffffffff0)); m.ins(AND, I8, r, x, r, m.num(I8, -16)); n = r;
        } else { long v = n.val + 15 & ~15L; if (n.val != 0 && v == 0) v = -16; n.val = v; m.hit("lower: alloca of a constant size"); if (unchecked((ulong)v) < 0x1000) { touch = true; touched(x, null); } }
        var a = fresh(I8); a.phys = physical(1); var y = m.ins(MOV, I8, a, x, n); if (n.kind != 7 || unchecked((ulong)n.val) >= 0x1000) { y = MdmInsertEntryExit.function(m, "__chkstk", I8, 0); y.before(x); y.appendDst(machineReg(0x161, STATE)); y.append(m.copy(a)); y.appendDst(machineReg(0xb, I8)); y.appendDst(machineReg(0xc, I8)); }
        var last = m.ins(SUB, I8, machineReg(5, I8), x, machineReg(5, I8), m.copy(a)); last.appendDst(machineReg(0x161, STATE)); if (!x.dst.no) m.ins(LEA, I8, m.copy(x.dst), x, m.ea(5, 0x4fe, I8, m.sy(0), machineReg(5, I8), none, 0, 1)); if (touch) touched(x, x.dst); return last;
    }
    /// <summary>CgiAllocaTouch 10248f00</summary>
    void touched(Tu x, Tu? at) { var t = fresh(I4); m.ins(MOV, I4, t, x, cell(at is null || at.no ? machineReg(5, U8) : m.copy(at), I4, 4)); var u = wanted(I4, t); u.appendDst(alias(4)); u.before(x); }
    /// <summary>CgiReturnA 1024eb10, CgiGetEflags 1024a9f0: a variable of the function that stands where the return address or the flags are</summary>
    Tu ofFrame(Tu x, bool flags, bool address) {
        long bit = flags ? 0x80 : 0x40, at = m.tls + (flags ? 0x115b8 : 0x115b4); m.hit(flags ? "lower: the flags on the stack" : address ? "lower: the place of the return address" : "lower: the return address");
        if ((m.u32(m.func + 0xe8) & bit) == 0) {
            string s = flags ? "__$Eflags" : "__$ReturnAddr"; long f = m.alloc(0x80), t = m.alloc(s.Length + 1); for (int i = 0; i < s.Length; i++) m.w8(t + i, s[i]); m.w32(f + 4, t); m.w8(f + 0x34, 1); m.w8(f + 0x3f, 6); m.w32(f + 0x1c, x.size); m.w32(f + 0x28, m.key()); m.w32(at, f);
            var v = m.fresh(5); v.@base = v; v.cls = 5; v.type = x.type; v.size = x.size; v.align = 1 + (long)Math.Log2(x.size); named(f, v); v.ba |= 4; v.b9 |= 0x20; if (!flags) Promoted.set(m, v); m.w32(m.func + 0xe8, m.u32(m.func + 0xe8) | bit); if (flags) Promoted.set(m, v);
        }
        var u = user(m.u32(at)); var o = m.make(address ? 3 : 2, 0x4fc, address ? ADDR : x.type); o.sym = u; if (!address && !flags) o.fl |= 0x100; var y = m.ins(MOV, x.type, m.copy(x.dst), x, o); if (!flags) m.volatilize(y, true); return y;
    }
    /// <summary>CgiMathInlineFloorCeil 1024ca20: cut to an integer, put right by the sign of the difference</summary>
    Tu rounded(Tu x, Tu a, bool up) {
        if (x.dst.no) return x.next; m.hit("lower: floor or ceil"); bool four = x.size == 4; long T = x.type, N = 0x2000 | x.size, mv = four ? 0x159 : 0x154, back = four ? 0x67 : 0x66; var i = fresh(N); var mask = fresh(N); var v = fresh(T); var r = fresh(T); m.ins(mv, T, v, x, a); var done = mark(); done.after(x);
        m.ins(four ? 0x6f : 0x6e, N, i, x, v); if (!four) { var y = m.ins(0x112, T, r, x); var u = wanted(T, m.copy(r)); u.after(y); } differs(x, N, i, m.num(N, four ? 0x80000000 : long.MinValue), 1, done); m.ins(back, T, r, x, i);
        var f = pinned(0x161, STATE); var c = m.ins(four ? 0x2a6 : 0x2a5, T, f, x, r, v); f.sym.def = c; asks(x, 1, done, f, c); m.ins(four ? 0x2ab : 0x2aa, T, v, x, v, m.copy(v)); m.ins(four ? 0x14b : 0x14a, N, mask, x, v); var s = half(mask, U4); m.ins(AND, U4, s, x, s, m.num(U4, 1));
        if (up) { m.ins(XOR, U4, s, x, s, m.num(U4, 1)); m.ins(ADD, N, i, x, i, mask); } else m.ins(SUB, N, i, x, i, mask); m.ins(back, T, v, x, i); var last = m.ins(mv, T, m.copy(x.dst), none, v); last.after(done); return last;
    }
}
