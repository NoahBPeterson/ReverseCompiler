namespace model;

/// <summary>the order of operands: CmpLeafs 100a2480, CmpMemRefFields 1017c0b0, SymCmpSym 100a28c0. 0 = the same, -1 = the first one comes first. Two temporaries are the same only when they are one symbol; what they hold is not looked at (that does
/// CmpInstrs, see Expr.same)</summary>
public static class Leaves {
    static long K(long t) => t >> 12 & 0x1f; static bool whole(long t) => K(t) is >= 1 and <= 4; static bool obj(long t) => K(t) is 6 or 7;
    static int order(long a, long b) => a < b ? -1 : a > b ? 1 : 0;
    /// <summary>TupleType::CanEnreg for an object: it has the size of a register</summary>
    public static bool fits(long t) => (t & 0xfff) is 1 or 2 or 4 or 8;
    /// <summary>TupleType::IsCompatibleWith 100a2ad0: whole numbers of one width, whatever their sign; objects of one size, with whole numbers too when they fit a register; real numbers and vectors up to 16 bytes among each other</summary>
    public static bool compatible(Mem m, long a, long b) {
        if (a == b) return true;
        bool real(long t) => t == m.glob(0x103f3884) || t == m.glob(0x103f3888) || t == m.glob(0x103f388c) || K(t) is >= 0xc and <= 0xe && (t & 0xfff) <= 16;
        bool size = (a & 0xfff) == (b & 0xfff);
        if (whole(a)) return size && (whole(b) || obj(b) && m.T(0x123f4) == 0 && fits(b));
        if (obj(a)) return size && (obj(b) || whole(b) && m.T(0x123f4) == 0 && fits(a));
        return real(a) && real(b);
    }
    public static int cmp(this Tu a, Tu b) {
        var m = a.m; if (a == b) return 0; if (a.no) return -1; if (b.no) return 1; if (a.kind != b.kind) return order(a.kind, b.kind); if (!compatible(m, a.type, b.type)) return order(a.type, b.type);
        switch (a.kind) {
            case 4: { long p = m.u32(a.p + 0x24), q = m.u32(b.p + 0x24); return p == q ? 0 : m.u32(p + 0x28) < m.u32(q + 0x28) ? -1 : 1; }
            case 5 or 6: {
                int r = order(a.disp, b.disp); if (r == 0) r = order(a.fl >> 10 & 7, b.fl >> 10 & 7); if (r == 0) r = order(a.fl & 0xf, b.fl & 0xf); if (r == 0 && m.T(0xdd40) != 0) r = order(m.u8(a.p + 0x3c), m.u8(b.p + 0x3c));
                if (r == 0 && m.T(0xdd3c) != 0) r = order(a.aset, b.aset); if (r == 0) r = cmp(a.msym, b.msym); if (r == 0) r = cmp(a.@base, b.@base); if (r == 0) r = cmp(a.index, b.index); return r != 0 ? r : order(a.size, b.size);
            }
            case 7: return order(a.val, b.val);
            case 8: { double p = Num.real(a), q = Num.real(b); return Num.allowed(m, 3) ? p == q ? 0 : p < q ? -1 : 1 : m.i64(a.p + 0x24) == m.i64(b.p + 0x24) ? 0 : p < q ? -1 : 1; }
            case 9 or 0xa: throw new NotImplementedException($"CmpLeafs of kind {a.kind}");
            case 0xb: return order(m.u32(a.p + 0x24), m.u32(b.p + 0x24));
        }
        return cmp(a.sym, b.sym);
    }
    public static int cmp(this Sy a, Sy b) {
        if (a == b) return 0; if (a.no) return -1; if (b.no) return 1; var m = a.m; long c = a.cls, d = b.cls;
        if (c == 0xd || d == 0xd) return c != d ? c == 0xd ? -1 : 1 : m.tu(m.u32(a.p + 0x2c)).cmp(m.tu(m.u32(b.p + 0x2c)));
        bool t = c is 1 or 3, u = d is 1 or 3; if (t || u) return t && u ? order(a.id, b.id) : t ? -1 : 1;
        if (a.size != b.size) return order(a.size, b.size); if (!compatible(m, a.type, b.type)) return order(a.type, b.type);
        if ((c == 6) != (d == 6)) return c == 6 ? -1 : 1; if (c == 6) return a.off == 0 || b.off == 0 ? a.off == 0 ? -1 : 1 : order(a.off, b.off);
        var (p, q) = (a.@base, b.@base);
        if (c is 4 or 5 && d is 4 or 5 && (p.b9 & 0x20) != 0 && (q.b9 & 0x20) != 0) {                   // both have their place in the frame
            long place(Sy v, Sy of) => unchecked((uint)(v.off + m.i32(m.u32(of.p + 4) + 0x18) + (sbyte)m.u8(m.T(0xdccc) + (v.cls == 5 ? 0x55 : 0x54)))); return order(place(a, p), place(b, q));
        }
        return a.off != b.off ? order(a.off, b.off) : order(m.u32(m.u32(p.p + 4) + 0x28), m.u32(m.u32(q.p + 4) + 0x28));
    }
}
