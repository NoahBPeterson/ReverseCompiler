using System;
using System.Collections.Generic;
namespace model;

/// <summary>PpSsaPackedFloatOp 101adda0, 102cc991: a sum, difference, product or quotient of two vector constants is calculated by the compiler and becomes a load of a new constant</summary>
public static class PpSsaPackedFloatOp {
    /// <summary>PpSsaIsVectorConstant 101ade00, 101ade81: the 16 or 32 bytes of a constant of the pool, also behind aligned moves that loaded it</summary>
    static byte[]? constant(Tu o) {
        var m = o.m; while (true) {
            if (o.kind == 2 && m.u32(o.sym.p + 4) is not 0 and var f) { if (Grg.vector(m, f, o.size == 16 ? 16 : 32) is { } v) return v; }
            var d = Peep.definition(o); if (d.no || d.op is not (0x13c or 0x13d or 0x326 or 0x327)) return null; o = d.src;
        }
    }
    /// <summary>PpSsaPackedFpConstFold 1021fbc0 with _FMadd, _FMsub, _FMmul, _FMdiv and _FMcheck 100f5330: a division by zero or a float that does not fit leaves everything as it is</summary>
    static byte[]? fold(long op, byte[] a, byte[] b) {
        bool wide = op is 4 or 0x77 or 0x164 or 0x29f or 0x2d6 or 0x309 or 0x347 or 0x3dc; int n = wide ? 8 : 4; var r = new byte[a.Length];
        for (int i = 0; i < r.Length; i += n) {
            double p = wide ? BitConverter.ToDouble(a, i) : BitConverter.ToSingle(a, i), q = wide ? BitConverter.ToDouble(b, i) : BitConverter.ToSingle(b, i); if (op is 0x77 or 0x78 or 0x309 or 0x30a && q == 0) return null;
            double v = op switch { 4 or 5 or 0x2d6 or 0x2d7 => p + q, 0x29f or 0x2a0 or 0x3dc or 0x3dd => p - q, 0x164 or 0x165 or 0x347 or 0x348 => p * q, _ => p / q }; if (!wide && Math.Abs(v) > float.MaxValue) return null;
            (wide ? BitConverter.GetBytes(v) : BitConverter.GetBytes((float)v)).CopyTo(r, i);
        }
        return r;
    }
    public static Tu? go(Tu x) {
        var m = x.m; if (constant(x.src) is not { } a || constant(x.src.next) is not { } b) return null;
        if (fold(x.op, a, b) is not { } r) { m.hit("late: vector constants that cannot be calculated"); return null; }
        var k = new Lowering(m).pack(x.dst.type & 0x1f000 | x.type & 0xfff, r); if (!Peep.physical(x.dst)) return null; m.hit("late: an operation on two vector constants");
        x.op = x.op switch { 4 or 0x77 or 0x164 or 0x29f => 0x13c, 5 or 0x78 or 0x165 or 0x2a0 => 0x13d, 0x2d6 or 0x309 or 0x347 or 0x3dc => 0x326, _ => 0x327 };
        Uses.remove(x); x.drop(x.src.next); x.drop(x.src); x.append(k); Uses.add(x); return x.prev;
    }
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}
