namespace model;
using System.Numerics;

/// <summary>Mul2Shift 1004dc70: products and quotients with a constant become shifts, sums and products of the upper half. Runs once behind the global optimizer, over all instructions in the order of the list.
/// Product (MsOpmul 1004da60): the cost limit is 2 for every constant (MsEstimateCost 10195960) and an addition costs 2; so only -1, 3, 5, 9 and those times a power of two are taken apart, everything else stays a product.
/// Quotient (MsIntDivide 10158390): every divisor except 0 and the powers of two (those are left for Lower)</summary>
public static class Mul2Shift {
    // types the compiler keeps as data: 1, 4 and 8 bytes with sign, 4 and 8 bytes without
    const long I1 = 0x103e81c0, I4 = 0x103e81c8, I8 = 0x103e81c4, U4 = 0x103e81bc, U8 = 0x103e81cc;
    const long COPY = 0x510, CONVERT = 0x514, NEG = 0x516, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, MULHI = 0x52f, SHL = 0x530, SHR = 0x537, DIV = 0x534, MOD = 0x535, DIVMOD = 0x536;

    public static void run(Mem m) {
        for (var x = m.first; !x.no;) {
            m.line = x.line; var n = x.next;
            if (x.instr) {
                if (x.op == MUL) { if (factor(x) && x.src.kind != 7) shifts(m, x); }
                else if (x.op is DIV or MOD) { if (divisor(x) && !power(x)) divide(m, x); }
                else if (x.op == DIVMOD && divisor(x) && !power(x)) { both(m, x); n = x; }
            }
            x = n;
        }
    }

    /// <summary>MsIntConsiderMul 1004d9e0: integer or pointer type; the constant fits 32 bits (for a signed type with its sign) or is a power of two</summary>
    static bool factor(Tu x) {
        if (x.cls is not (>= 1 and <= 4)) return false;
        var c = x.src.next; if (c.no || c.kind != 7) return false; long v = c.val;
        return v >> 32 == 0 || x.cls == 1 && v == unchecked((int)v) || (v & unchecked(v - 1)) == 0;
    }
    /// <summary>MsIntConsiderDiv 101a63b0: the same without the powers of two; the dividend is no constant</summary>
    static bool divisor(Tu x) {
        if (x.cls is not (>= 1 and <= 4)) return false;
        var c = x.src.next; if (c.kind != 7 || x.src.kind == 7) return false; long v = c.val;
        return v >> 32 == 0 || x.cls == 1 && v == unchecked((int)v);
    }
    /// <summary>MsIntDivideOptimization 101583c0 looks at the low 32 bits only</summary>
    static bool power(Tu x) {
        long v = x.src.next.val; if (v == 0) return true;
        long a = Math.Abs((long)unchecked((int)v)); return a is > 0 and < 0x80000000 && (a & a - 1) == 0;
    }

    /// <summary>MsGenMulShift 10195730: the parts stand in front of the product, which becomes a copy of the last one</summary>
    static void shifts(Mem m, Tu x) {
        long v = x.src.next.val, hi = v >> 32;
        if (hi != 0 && (v & unchecked(v - 1)) != 0) v = unchecked((int)v);
        if (v == 0) return;
        long odd = v; int k = 0; while ((odd & 1) == 0) { odd /= 2; k++; }
        if (odd is not (1 or -1 or 3 or 5 or 9)) return;
        var a = x.src;
        if (a.kind != 1 || a.phys.no || a.sym.cls != 3 || a.sym.def.no) {  // the operand has to be a temporary with one definition
            var t = m.tmp(COPY, a.type, x, a); volatilize(t, a); x.replace(a, t.dst);
        }
        var cur = x.src;
        if (odd == -1) cur = m.tmp(NEG, x.type, x, cur).dst;
        else if (odd > 1) {
            var second = twice(m, ref cur, x);
            var t = m.tmp(SHL, x.type, x, cur, m.num(m.glob(I1), odd == 3 ? 1 : odd == 5 ? 2 : 3));
            cur = m.tmp(ADD, x.type, x, second, t.dst).dst;
        }
        if (k > 0) cur = m.tmp(SHL, x.type, x, cur, m.num(m.glob(k < 4 ? I1 : U4), k)).dst;  // MsEmitShift 10195d00
        x.drop(x.src.next); if (x.src != cur) x.replace(x.src, cur);
        x.prev.line = x.line; x.op = COPY;
    }

    /// <summary>MsCreateRealCopy 10195df0: the value is needed twice: a variable of the compiler (a temporary without definition link) holds it, and each use reads it through a copy of its own. When the value is already
    /// a copy of such a variable, that variable serves</summary>
    static Tu twice(Mem m, ref Tu cur, Tu at) {
        var d = cur.sym.def; Tu v;
        if (d.op == COPY && d.src.kind is 1 or 2 && d.src.sym.cls == 3 && d.src.sym.def.no && d.src.type == cur.type) v = d.src;
        else { v = variable(m, cur.type, cur.type, COPY, cur, at); cur = m.tmp(COPY, v.type, at, v).dst; }
        return m.tmp(COPY, v.type, at, v).dst;
    }
    /// <summary>a new variable of the compiler that gets the value in front of `at`; the operand it is read by</summary>
    static Tu variable(Mem m, long type, long how, long op, Tu value, Tu at) { var v = m.ins(op, how, m.reg(type, m.temp(type)), at, value); volatilize(v, value); return v.dst; }
    static void volatilize(Tu x, Tu of) { if ((of.fl & 0x100) != 0) x.m.volatilize(x); }

    static void divide(Mem m, Tu x) {
        long bits = x.size < 5 ? 32 : 64, S = m.glob(bits == 32 ? I4 : I8), U = m.glob(bits == 32 ? U4 : U8), d = x.src.next.val; Tu n = x.src, q;
        if (x.cls == 1) {                                                // MsSignedDivide 10158aa0
            if (bits == 32) d = unchecked((int)d);
            var (M, s) = signed(d, (int)bits);
            var v = variable(m, S, S, n.type == S ? COPY : CONVERT, n, x);
            var h = m.tmp(MULHI, S, x, v, m.num(S, M)).dst;
            if (d > 0 && M < 0) h = m.tmp(ADD, S, x, h, v).dst; else if (d < 0 && M > 0) h = m.tmp(SUB, S, x, h, v).dst;
            if (s != 0) h = m.tmp(SHR, S, x, h, m.num(m.glob(I4), s)).dst;
            var w = variable(m, S, S, COPY, h, x);                       // plus one when it is negative
            q = m.tmp(ADD, S, x, w, m.tmp(SHR, U, x, w, m.num(m.glob(I4), bits - 1)).dst).dst;
            finish(m, x, S, v, q);
        } else {                                                         // MsUnsignedDivide 10194fe0
            var (M, add, s) = unsigned(bits == 32 ? unchecked((ulong)d) & 0xffffffff : unchecked((ulong)d), (int)bits);
            if (add) {
                n = variable(m, U, U, n.type == U ? COPY : CONVERT, n, x);
                var v = m.reg(U, m.temp(U)); var h = m.ins(MULHI, U, v, x, n, m.num(U, M));
                var r = m.tmp(SHR, U, x, m.tmp(SUB, U, x, n, h.dst).dst, m.num(m.glob(U4), 1)).dst;
                q = m.tmp(ADD, U, x, r, h.dst).dst; s--;
            } else {
                if (x.op == MOD) n = variable(m, U, U, n.type == U ? COPY : CONVERT, n, x);
                else if (n.type != U) n = m.tmp(CONVERT, U, x, n).dst;
                q = m.tmp(MULHI, U, x, n, m.num(U, M)).dst;
            }
            if (s > 0) q = m.tmp(SHR, U, x, q, m.num(m.glob(U4), s)).dst;
            finish(m, x, U, n, q);
        }
    }
    /// <summary>the remainder is dividend minus quotient times divisor; the target gets the result, with a conversion when it is narrower than 4 bytes</summary>
    static void finish(Mem m, Tu x, long type, Tu n, Tu q) {
        if (x.op == MOD) { var p = m.tmp(MUL, type, x, q, x.src.next); shifts(m, p); q = m.tmp(SUB, type, x, n, p.dst).dst; }
        var to = x.dst; Tu r;
        if (to.size is 4 or 8) r = m.ins(COPY, type, to, x, q);
        else if (m.T(0x123f4) != 0 || m.T(0xdcd8) != 0) r = m.ins(CONVERT, to.type, to, x, q);
        else throw new Exception("SzoRetypeLeaf 10142170 is not modelled");
        if (to.kind is 1 or 2 && !to.sym.def.no) defines(to.sym, r);
        x.remove();
    }
    /// <summary>SymSetSyDef 10142e90: a symbol and all parts of the same object that overlap it get the new definition</summary>
    static void defines(Sy s, Tu x) {
        if (s.@base.part.no) { s.def = x; return; }
        for (var y = s.@base; !y.no; y = y.part) if (y == s || y.off < s.off + s.size && s.off < y.off + y.size) y.def = x;
    }
    /// <summary>quotient and remainder at once: a quotient, and behind it dividend minus quotient times divisor</summary>
    static void both(Mem m, Tu x) {
        var rest = x.dst.next; x.dst.next = m.tu(0); rest.fl &= ~0x40L; x.op = DIV; var n = x.src;
        if (n.kind is 1 or 2 && !n.sym.def.no) { var v = m.reg(x.type, m.temp(x.type)); var c = m.ins(COPY, x.type, v, x, n); volatilize(c, n); x.replace(n, v); n = v; }
        var q = x.dst;
        if (q.kind is 1 or 2 && !q.sym.def.no) {
            var v = m.reg(x.type, m.temp(x.type)); var c = m.ins(COPY, x.type, q, m.tu(0), v); c.after(x);
            x.dst = m.use(v); defines(c.dst.sym, c); q = v;
        }
        var p = m.tmp(MUL, x.type, m.tu(0), q, x.src.next); p.after(x);
        var r = m.ins(SUB, x.type, rest, m.tu(0), n, p.dst); r.after(p);
    }

    /// <summary>MsGetSignedMagic 10157580, MsGetSignedMagic64 101576c0. For 64 bits the compiler takes the sign from the low half</summary>
    internal static (long M, long s) signed(long d, int W) {
        BigInteger two = BigInteger.One << W - 1, ad = BigInteger.Abs(d), t = two + (d >> 31 & 1), anc = t - 1 - t % ad, q1 = two / anc, r1 = two - q1 * anc, q2 = two / ad, r2 = two - q2 * ad, delta; long s = -1;
        do {
            s++; q1 *= 2; r1 *= 2; if (r1 >= anc) { q1 += 1; r1 -= anc; }
            q2 *= 2; r2 *= 2; if (r2 >= ad) { q2 += 1; r2 -= ad; }
            delta = ad - r2;
        } while (q1 < delta || q1 == delta && r1 == 0);
        var M = q2 + 1; if (d < 0) M = -M; M &= (BigInteger.One << W) - 1;
        return (W == 32 ? unchecked((int)(uint)M) : unchecked((long)(ulong)M), s);
    }
    /// <summary>MsGetUnsignedMagic 10195390, MsGetUnsignedMagic64 101954c0</summary>
    static (long M, bool add, long s) unsigned(ulong dd, int W) {
        BigInteger one = BigInteger.One, d = dd, full = one << W, two = one << W - 1, nc = full - 1 - (full - d) % d, q1 = two / nc, r1 = two - q1 * nc, q2 = (two - 1) / d, r2 = two - 1 - q2 * d, delta; bool add = false; int p = W - 1;
        BigInteger cut(BigInteger v) => v & full - 1;                                          // the compiler calculates in W bits: for divisors above half the range q1 runs over and one more turn follows
        do {
            p++;
            if (r1 >= cut(nc - r1)) { q1 = cut(2 * q1 + 1); r1 = cut(2 * r1 - nc); } else { q1 = cut(2 * q1); r1 = cut(2 * r1); }
            if (cut(r2 + 1) >= cut(d - r2)) { if (q2 >= two - 1) add = true; q2 = cut(2 * q2 + 1); r2 = cut(2 * r2 + 1 - d); } else { if (q2 >= two) add = true; q2 = cut(2 * q2); r2 = cut(2 * r2 + 1); }
            delta = cut(d - 1 - r2);
        } while (p < 2 * W && (q1 < delta || q1 == delta && r1 == 0));
        var M = q2 + 1 & full - 1; return (unchecked((long)(ulong)M), add, p - W);
    }
}
