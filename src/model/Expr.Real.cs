using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Real constants. The compiler calculates with 8-byte values and keeps beside each one how exact it is (4 or 8 bytes)</summary>
public sealed partial class Expr {
    /// <summary>the value of a real constant (+0x24) and the bytes it is exact to (+0x2e)</summary>
    public double value(Tu a) => BitConverter.Int64BitsToDouble(m.i64(a.p + 0x24));
    double valueAt(long va) => BitConverter.Int64BitsToDouble(m.i64(m.at(va)));
    long digits(Tu a) => m.u16(a.p + 0x2e);
    public const long ZERO = 0x10304dc0, ONE = 0x10304da8;
    const double MOST = 3.4028234663852886e+38;
    /// <summary>MakeFloatConst 1012de70. The compiler copies two bytes nobody has set along with a calculated value (+0x2c); they go into the sort key and into the comparison of leaves, here they are 0</summary>
    Tu constant(long type, double v, long exact) { var x = m.make(8, 0x4f9, type); m.w64(x.p + 0x24, BitConverter.DoubleToInt64Bits(v)); m.w32(x.p + 0x2c, exact << 16); return x; }
    public Tu constantAt(long type, long va) { var x = m.make(8, 0x4f9, type); long g = m.at(va); for (long i = 0; i < 12; i += 4) m.w32(x.p + 0x24 + i, m.u32(g + i)); return x; }
    /// <summary>FMcompare 1014e140 with "equal"</summary>
    public bool equals(Tu a, long va) => value(a) == valueAt(va);
    /// <summary>FPMIsPowTwo 101ab3e0: only the exponent is used</summary>
    bool twopower(Tu a) => a.size == 4 ? (BitConverter.SingleToInt32Bits((float)value(a)) & 0x7fffff) == 0 : (m.i64(a.p + 0x24) & 0xfffffffffffff) == 0;
    /// <summary>FMput 100f52e0, FMcheck 100f5330: a calculated value, rounded to 4 bytes when both operands were exact to 4 (not under /fp:fast) and 4 bytes can hold it; otherwise it stays as it is</summary>
    Tu put(long type, double v, long exact) => constant(type, exact == 4 && fpm(0x21) && fits(v) ? (float)v : v, exact);
    static bool fits(double v) => double.IsNaN(v) || v <= MOST && v >= -MOST;
    /// <summary>the same for + - * /, whose callers ask whether 4 bytes could hold it. Nothing: they could not</summary>
    Tu calculated(long type, double v, long exact) => exact == 4 && fpm(0x21) && !fits(v) ? none : put(type, v, exact);
    /// <summary>1.0 / c (FMdiv 100f3400); nobody asks whether the result fits</summary>
    Tu inverse(Tu a) => put(a.type, 1.0 / value(a), Math.Max(m.u16(m.at(ONE) + 10), digits(a)));

    /// <summary>const_cvt 10147fb0: a constant in another type, in its place under `x`. Nothing: this is left to the running program</summary>
    Tu cvt(Tu a, long T, Tu x) {
        long c = T >> 12 & 0x1f, s = T & 0xfff; bool whole(long k) => k is >= 1 and <= 4;
        if (T == m.glob(0x103ea4b8) && a.cls is 1 or 2) return a;
        if (whole(c)) {
            if (whole(a.cls)) { a.val = fix(T, a.val); a.type = T; return a; }
            if (s == 8) return none; double v = Math.Truncate(value(a)); long n = c == 1 ? double.IsNaN(v) || v is < int.MinValue or > int.MaxValue ? int.MinValue : (int)v          // __ftol2_sse 10255c60 for signed types: 32 bits; __ftol2 10255c96 for the others: the low half of 64
                : double.IsNaN(v) || Math.Abs(v) >= 9.2233720368547758e18 ? 0 : (int)unchecked((long)v & 0xffffffff | ((long)v & 0x80000000) * -2);
            return instead(m.num(T, n));
        }
        if (whole(a.cls)) { if (a.size == 8) return none; double v = a.cls == 1 ? unchecked((int)a.val) : unchecked((uint)a.val); return instead(constant(T, s == 4 ? (float)v : v, s == 4 ? 4 : s == 8 ? 8 : 4)); }
        if (fpm(0xf)) {
            if (equiv(T, a.type)) return a; if (!fpm(2)) return none;
            if (equiv(T, m.glob(0x103ea4dc))) { m.w64(a.p + 0x24, BitConverter.DoubleToInt64Bits((float)value(a))); m.w16(a.p + 0x2e, 4); } else if (equiv(a.type, m.glob(0x103ea4dc)) && equiv(T, m.glob(0x103ea4d8))) m.w16(a.p + 0x2e, 8); else return none;
        }
        a.type = T; return a;
        Tu instead(Tu k) => x.no ? k : swap(x, a, k);
    }

    /// <summary>OptApplyFloatArith 10061bc0: arithmetic with real constants; the result stands in the place of `a`. Nothing: not calculated (0.0 as an operand under /fp:precise, a division by 0.0, /fp:strict)</summary>
    Tu reals(Tu x, long T, Tu a, Tu b) {
        if ((T >> 12 & 0x1f) != 5 && x.op != CONVERT || a.kind != 8 || !b.no && b.kind != 8) return none; Tu r;
        switch (x.op) {
            case CONVERT or PAREN: return cvt(a, T, x);
            case NEG: r = put(T, -value(a), digits(a)); break;
            case ADD or SUB or MUL or DIV: {
                double p = value(a), q = value(b); if (x.op == DIV && q == 0 || !fpm(0xe) || !fpm(3) && (p == 0 || q == 0)) return none;
                r = calculated(T, x.op switch { ADD => p + q, SUB => p - q, MUL => p * q, _ => p / q }, Math.Max(digits(a), digits(b))); if (r.no) return none; break;
            }
            default: return none;
        }
        return cvt(swap(x, a, r), T, x);
    }
    /// <summary>OptDoubleConstCanMakeSingle 100f70c0, OptDoubleConstMakeSingle 100f7080: the constant is the same number in 4 bytes</summary>
    internal bool fits(Tu k) { double v = value(k); return v > -MOST && v < MOST && (float)v == v; }
    internal bool single(Tu k) { if (!fits(k)) return false; m.w16(k.p + 0x2e, 4); k.type = m.glob(0x103e81fc); return true; }
}
