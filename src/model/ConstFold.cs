namespace model;

/// <summary>GoptSimpleConstantFoldFunc 10061080: one walk over the list in which every instruction with constant operands is calculated in place. The value stays in its temporary: what reads it is not looked at again. Runs twice, at the start of the
/// optimizer and once more behind the vectorizer</summary>
public static class GoptSimpleConstantFoldFunc {
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.loops(a, b);
    public static void run(Mem m) {
        var f = new ConstFold(m);
        foreach (var b in m.blocks().ToList()) {
            if (b.dead) continue;
            for (var x = b.first.next; !x.no && x != b.end; x = f.next) { f.next = x.next; if (x.kind is 0xc or 0x12 || x.op == 0x550 && x.src.kind == 7) f.fold(x, b); }
        }
        if (m.torn()) { m.hit("a new graph at the end"); GoptRebuildFlowGraph.again(m); }                         // a way was cut, here or earlier
    }
}

/// <summary>calculating with constants the way the compiler does it</summary>
public static class Num {
    static long K(long t) => t >> 12 & 0x1f; static bool whole(long t) => K(t) is >= 1 and <= 4;
    static long mark(Tu a) => a.cc & 0x1f;
    /// <summary>OptApplyIntArith 10061980: `a` becomes the result of the operation. The size of an element (mark 0x1f) and the distance to a member (0x1e) are left alone</summary>
    public static bool ints(Tu x, Tu a, Tu b) {
        long T = x.type; if (!whole(T) && x.op != 0x514 || mark(a) >= 0x1e || !b.no && mark(b) >= 0x1e || a.kind != 7 || !b.no && b.kind != 7) return false;
        long p = a.val, q = b.no ? 0 : b.val; bool u = K(T) == 2;
        switch (x.op) {
            case 0x50d or 0x510 or 0x512 or 0x51c or 0x51d or 0x528 or 0x52f or 0x536 or 0x53d or 0x53e or 0x550 or 0x553: return false;
            case 0x515: p = ~p; break; case 0x516: p = unchecked(-p); break; case 0x52c: p = unchecked(p + q); break; case 0x52d: p = unchecked(p - q); break; case 0x52e: p = unchecked(p * q); break;
            case 0x530: p = Expr.left(p, q); break; case 0x531: p &= q; break; case 0x532: p |= q; break; case 0x533: p ^= q; break;
            case 0x534 or 0x535: if (q == 0) return false; if (q == -1 && !u) p = x.op == 0x534 ? unchecked(-p) : 0; else p = x.op == 0x534 ? u ? unchecked((long)((ulong)p / (ulong)q)) : p / q : u ? unchecked((long)((ulong)p % (ulong)q)) : p % q; break;
            case 0x537: p = u ? Expr.right(p, q) : Expr.sar(p, q); break;
            case 0x538: if (p >= q) return false; break;
        }
        a.val = p; return cvt(a, T);
    }
    /// <summary>a real constant: its value at +0x24, its size (4 or 8) at +0x2e</summary>
    public static double real(Tu a) => BitConverter.Int64BitsToDouble(a.m.i64(a.p + 0x24));
    public static void real(Tu a, double v) => a.m.w64(a.p + 0x24, BitConverter.DoubleToInt64Bits(v));
    /// <summary>OptApplyFloatArith 10061bc0</summary>
    public static bool reals(Tu x, Tu a, Tu b) {
        long T = x.type; var m = x.m; if (K(T) != 5 && x.op != 0x514 || a.kind != 8 || !b.no && b.kind != 8) return false;
        double p = real(a), q = b.no ? 0 : real(b), r;
        switch (x.op) {
            case 0x514: return cvt(a, T); case 0x516: real(a, -p); a.type = T; return true; case 0x517: a.type = T; return true;
            case 0x534 when q == 0: return false;
            case 0x52c or 0x52d or 0x52e or 0x534:
                if (!allowed(m, 0xe) || !allowed(m, 3) && (p == 0 || q == 0)) return false;
                r = x.op switch { 0x52c => p + q, 0x52d => p - q, 0x52e => p * q, _ => p / q };
                long exact = Math.Max(m.u16(a.p + 0x2e), m.u16(b.p + 0x2e));                                                 // __FMadd 100f3860 and the others: the result is as exact as the better one of its operands; _FMcheck 100f5330
                if (exact == 4 && allowed(m, 0x21)) { if (!double.IsNaN(r) && Math.Abs(r) > float.MaxValue) return false; r = (float)r; }
                real(a, r); m.w16(a.p + 0x2e, exact); a.type = T; return true;
        }
        return false;
    }
    /// <summary>const_cvt 10147fb0: a constant becomes one of another type. False: that has to be calculated when the program runs</summary>
    public static bool cvt(Tu a, long T) {
        var m = a.m; long n = T & 0xfff;
        if (a.kind == 7) {
            if (whole(T)) { int s = 64 - (int)n * 8; if (s is > 0 and < 64) a.val = K(T) is 2 or 4 ? unchecked((long)((ulong)(a.val << s) >> s)) : a.val << s >> s; a.type = T; return true; }
            if (K(T) == 8) return true;
            if (K(T) == 5) { if (a.size == 8) return false; double v = a.val; a.kind = 8; a.op = 0x4f9; a.cc = 0; a.fl &= 0x40; real(a, n == 4 ? (float)v : v); m.w16(a.p + 0x2e, n); a.type = T; return true; }
        }
        if (a.kind == 8) {
            if (whole(T)) { if (n == 8) return false; double v = real(a); a.kind = 7; a.op = 0x4f7; a.val = K(T) == 1 && !(v > -2147483649.0 && v < 2147483648.0) ? int.MinValue : unchecked((int)(long)v); return cvt(a, T); }
            if (K(T) == 5) {                                                          // exact models round, /fp:strict leaves it to the program; /fp:fast changes the type only
                if (allowed(m, 0xf) && (T & 0x1ffff) != (a.type & 0x1ffff)) { if (!allowed(m, 2)) return false; if (n == 4) real(a, (float)real(a)); m.w16(a.p + 0x2e, n); }
                a.type = T; return true;
            }
        }
        throw new NotImplementedException($"const_cvt 10147fb0 from kind {a.kind} to {T:x}");
    }
    /// <summary>FPMOperationIsAllowed 1010ac10: bit 0x1000 of the model's flags = not /fp:fast, 0x80 = /fp:strict, 4 = not strict, 0x10000 = exceptions are seen</summary>
    public static bool allowed(Mem m, int n) {
        long p = m.T(0xdcd0), w = m.u32(p + 0x20); bool asked(long bit) => (m.u32(m.u32(m.u32(p) + 8) + 0x398) & bit) != 0;
        return n switch {
            1 or 0xa or 0xb => false, 2 or 7 or 0xd or 0xe or 0x15 or 0x20 => (w & 0x80) == 0, 9 => (w & 0x80) != 0, 8 or 0xf or 0x21 => (w & 0x1000) != 0, 0 => (w & 4) != 0, 0x16 or 0x22 => (w & 0x10000) == 0,
            0x12 or 0x19 or 0x1c or 0x24 => true, 0x1a or 0x1d => (w & 0x10000) != 0, 0x1b => (w & 0x10000) != 0 && !asked(0x80), 0x23 => (w & 0x10000) != 0 || asked(0x200), 0x1e => (w & 0x1000) == 0 || asked(0x100), _ => (w & 0x1000) == 0
        };
    }
}

/// <summary>GoptConstantFold 10061140: one instruction. The sweeps, the single-use copy propagation and the loop pass ask it too</summary>
public sealed class ConstFold(Mem m) {
    const long COPY = 0x510, CONVERT = 0x514, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, COMPARE = 0x53d, BIT = 0x53e, SWITCH = 0x550;
    /// <summary>TLS+0xde40: where the walk goes on</summary>
    public Tu next = m.tu(0);
    readonly Tu none = m.tu(0); readonly Expr ex = new(m);
    static bool whole(Tu a) => a.cls is >= 1 and <= 4;
    void gone(Tu x) { if (next == x) next = x.next; x.remove(); }

    /// <summary>the instruction comes back, or the copy that took the place of a select; nothing when it is gone</summary>
    public Tu fold(Tu x, Bl b) {
        if (x.src.no || x.srcs().Any(a => a.kind == 7 && (a.cc & 0x1f) == 0x1e && m.hit("1 mark 1e"))) return x;
        if (x.op != SWITCH && x.kind != 0x12 && ex.effect(x)) { if (x.op != 0x577 || x.src.kind != 7) { m.hit("2 effect"); return x; } m.hit("2 577"); gone(x); return none; }
        Tu p = x.src, q = p.next;
        if (Num.ints(x, p, q) && m.hit("3 int " + x.op.ToString("x")) || Num.reals(x, p, q) && m.hit("3 real " + x.op.ToString("x"))) { if (!q.no) x.drop(q); x.op = COPY; return x; }
        if (x.kind == 0x12) { var y = intrinsic(x); if (y is not null) { m.hit("4 call " + m.u16(x.p + 0x48).ToString("x") + (y.no ? " unused" : "")); arguments(x); gone(x); return y; } }
        if (!whole(x) && x.op is not (COMPARE or CONVERT)) return x;
        switch (x.op) {
            case ADD:
                if (p.kind == 7) { m.hit(q.kind == 7 ? "6 swap two constants" : "6 swap"); x.swap(); (p, q) = (q, p); }
                if (q.kind != 7) break;
                if (p.kind == 3 && (p.sym.ba & 0x40) == 0 && (q.size <= 4 || q.val == unchecked((int)q.val)) && unchecked((int)(p.sym.off + q.val)) >= 0) { m.hit("6 address"); p.sym = m.part(p.sym, unchecked((int)q.val), 0x6000, 0); return copy(x); }
                if (q.val == 0 && m.hit("6 + 0")) return copy(x);
                break;
            case MUL:
                if (p.kind == 7) { m.hit(q.kind == 7 ? "7 swap two constants" : "7 swap"); x.swap(); (p, q) = (q, p); }
                if (q.kind == 7 && q.val == 0 && m.hit("7 * 0")) { x.swap(); return copy(x); } if (q.kind == 7 && q.val == 1 && m.hit("7 * 1")) return copy(x);
                break;
            case COPY: if (x.dst.cmp(p) == 0 && m.hit("8 self copy")) { gone(x); return none; } break;
            case SUB:
                if (p.cmp(q) == 0 && m.hit("9 a - a")) { x.replace(p, m.num(x.type, 0)); return copy(x); }
                if (p.kind == 3 && q.kind == 3 && p.sym.@base == q.sym.@base && m.hit("9 two addresses")) { x.replace(p, m.num(x.type, p.sym.off - q.sym.off)); return copy(x); }
                break;
            case COMPARE: return compare(x, p, q, b);
            case BIT when m.hit("12 bit test") && p.kind == 7 && q.kind == 7 && !x.dst.def.no: { var u = x.user(out var by); return decide(x, u, by, (p.val & 1 << (int)(q.val & 31)) != 0 == ((u.cc & 0x1f) == 3) && (u.cc & 0x1f) is 3 or 6, b); }
            case SWITCH when p.kind == 7: choose(x, p.val, b); return none;
        }
        return x;
    }
    /// <summary>only the first operand stays, in the type of the instruction; a constant is cut to it and says so when that changes its value (GoptConvertConstant 10192ca0)</summary>
    Tu copy(Tu x) {
        x.drop(x.src.next); x.op = COPY; var a = x.src; a.type = x.type; if (a.kind != 7) return x;
        long v = Expr.fix(x.type, a.val); if (v != a.val && m.hit("10 cut")) { a.val = v; a.fl |= 0x10000; } return x;
    }

    /// <summary>a comparison whose result is known decides its reader: a select becomes the copy of one of its values, a branch a jump or nothing. Branches only during the sweeps (TLS+0xde5c)</summary>
    Tu compare(Tu x, Tu p, Tu q, Bl b) {
        var u = x.user(out var by); if (u.no) return x; bool sel = u.kind == 0x10; long cc = sel ? m.u8(u.p + 0x3c) : u.cc & 0x1f;
        bool? r = known(x, p, q, cc) ?? (p.kind == 7 && q.kind == 7 ? holds(cc, x.type, p.val, q.val) : null); if (r is null || !sel && m.u8(m.tls + 0xde5c) == 0 && m.hit("11 branch left")) return x;
        return decide(x, u, by, r.Value, b);
    }
    /// <summary>GoptRemoveRedundantCmp 10156da0: the comparison `x` goes, its reader `u` does what the known result says</summary>
    public Tu decide(Tu x, Tu u, Tu by, bool yes, Bl b) {
        m.hit((u.kind != 0x11 ? "11 select " : "11 branch ") + yes);
        if (u.kind != 0x11) {
            var v = yes ? u.src.next : u.src.next.next; var def = u.dst.def; var c = m.ins(COPY, u.type, u.dst, none, v); c.after(u); if (!def.no) m.defines(c.dst.sym, c); gone(x); gone(u); next = c.next; return c;
        }
        gone(x); Bl to; if (yes) { to = b.next; u.op = 0x547; u.drop(by); u.cc &= 0xe0; m.w32(u.p + 0x3c, 0); } else { to = m.blockOf(u.label()); u.unhook(); gone(u); }
        m.cut(b, to); return none;
    }
    /// <summary>GoptIntCmpEval 101012c0: 1 =, 2 not, 3 less, 4 greater, 5 at most, 6 at least. Up to 4 bytes the operands are cut to the size, with their sign or without</summary>
    public static bool holds(long cc, long type, long a, long b) {
        long n = type & 0xfff; bool sign = (type >> 12 & 0x1f) == 1; if (n is 1 or 2 or 4) { a = Expr.fix(n | (sign ? 0x1000 : 0x2000), a); b = Expr.fix(n | (sign ? 0x1000 : 0x2000), b); } if (!sign) { a ^= long.MinValue; b ^= long.MinValue; }
        return cc switch { 1 => a == b, 2 => a != b, 3 => a < b, 4 => a > b, 5 => a <= b, 6 => a >= b, _ => throw new NotImplementedException($"GoptIntCmpEval condition {cc}") };
    }
    /// <summary>GoptCompareSpecialCase 10061da0: comparisons whose result is known although their operands are not two whole numbers</summary>
    public bool? known(Tu x, Tu p, Tu q, long cc) {
        if (!(x.cls == 5 && (m.u32(m.T(0x850) + 0x394) & 0x80000000) != 0 && !Num.allowed(m, 3)) && p.cmp(q) == 0 && m.hit(x.cls == 5 ? "18.1 equal reals" : "18.1 equal")) return holds(cc, 0x1004, 1, 1);      // two equal constants that may be NaN: the next rule decides
        if (p.kind == 8 && q.kind == 8) { double a = Num.real(p), b = Num.real(q); if (!double.IsNaN(a) && !double.IsNaN(b) && m.hit("18.2 two reals")) return holds(cc, 0x1004, a.CompareTo(b), 0); return null; }
        if (p.kind == 3 && q.kind == 7 && q.val == 0 && x.cls == 2 && m.hit("18.3 address and 0")) return holds(cc, 0x1004, 1, 0);
        if (p.kind == 3 && q.kind == 3) {
            if (p.sym.@base == q.sym.@base && m.hit("18.4 one base")) return holds(cc, 0x2004, p.sym.off, q.sym.off);
            bool own(Sy s) => s.cls is >= 3 and <= 6; bool inside(Sy s) => s.off >= s.@base.off && s.off + s.size <= s.@base.off + s.@base.size && s.off != s.@base.size;
            if (cc is 1 or 2 && (own(p.sym) || own(q.sym)) && inside(p.sym) && inside(q.sym) && m.hit("18.5 two objects")) return cc == 2;
            return null;
        }
        if (x.cls == 2) {
            if (cc is 3 or 6 && q.kind == 7 && q.val == 0 && m.hit("18.6 a < 0u")) return cc == 6;
            if (cc is 4 or 5 && p.kind == 7 && p.val == 0 && m.hit("18.6 0u > a")) return cc == 5;
        }
        return null;
    }

    /// <summary>an argument of a call the compiler knows stands in an instruction of its own (0x50d); the call reads its temporary</summary>
    static Tu given(Tu x, int i) => x.srcs().ElementAt(i).sym.def.src;
    /// <summary>GoptUnlinkAndFreeArgs 10156350</summary>
    static void arguments(Tu x) { foreach (var a in x.srcs()) if (a.kind is not (7 or 8 or 0xb)) a.sym.def.remove(); }
    /// <summary>calls of functions the compiler knows, with constants: the copy that takes the place of the result (nothing when nobody wants it), or null</summary>
    Tu? intrinsic(Tu x) {
        long n = m.u16(x.p + 0x48); Tu v;
        switch (n) {
            case 0xac or 0xad: if (given(x, 2) is { kind: 7, val: 0 }) return x.dst.no || x.dst.kind == 0xb ? none : result(x, given(x, 0)); return null;             // memcpy, memset of 0 bytes
            case 0xd8: if (given(x, 0) is { kind: 7, val: 0 } z) return x.dst.no ? none : result(x, z); return null;                                                 // _alloca(0)
            case 0xa7: return given(x, 0).kind == 3 && length(given(x, 0).sym, 1) is long l ? result(x, m.num(x.type, l)) : null;                                      // strlen
            case 0x34f: return given(x, 0).kind == 3 && length(given(x, 0).sym, 2) is long w ? result(x, m.num(x.type, w)) : null;                                     // wcslen
            case 0x9f or 0xa0 or 0x32d or 0x32e or (>= 0x5f5 and <= 0x5f8): {                                                                                         // _rotl, _rotr, _rotl64, _rotr64, _rotr8, _rotr16, _rotl8, _rotl16
                v = given(x, 0); var c = given(x, 1); if (c.kind != 7) return null; if (v.kind != 7) return c.val == 0 ? result(x, m.copy(v)) : null;
                int bits = n is 0x9f or 0xa0 ? 32 : n is 0x32d or 0x32e ? 64 : n is 0x5f5 or 0x5f7 ? 8 : 16, k = (int)(c.val & bits - 1); if (n is 0xa0 or 0x32e or 0x5f5 or 0x5f6) k = bits - k & bits - 1;
                ulong u = unchecked((ulong)v.val); if (bits < 64) u &= (1UL << bits) - 1; if (k != 0) u = unchecked(u << k | u >> bits - k); return result(x, m.num(x.type, unchecked((long)u)));
            }
            case >= 0x347 and <= 0x349: {                                                                                                                             // _byteswap_ushort, _ulong, _uint64
                v = given(x, 0); if (v.kind != 7) return null; var y = m.num(x.type, 0); int size = n == 0x347 ? 2 : n == 0x348 ? 4 : 8; for (int i = 0; i < size; i++) m.w8(y.p + 0x28 + i, m.u8(v.p + 0x28 + size - 1 - i)); return result(x, y);
            }
        }
        return null;
    }
    Tu result(Tu x, Tu v) { var d = x.dst; var c = m.ins(COPY, x.type, d, none, v); c.after(x); if (!c.dst.def.no) m.defines(c.dst.sym, c); return c; }
    /// <summary>GoptFoldConstantStrlen 10156070, GoptFoldConstantWcslen 101c34e0: characters in front of the zero, when the object is constant and its data are at hand</summary>
    long? length(Sy v, int w) {
        long f = m.u32(v.@base.p + 4); if ((m.u32(f + 0x20) & 0x480) == 0 || (m.u8(f + 0x3f) & 0xe) != 8) return null;
        long d = m.u32(m.u32(f + 0x37) + 4); if (m.u32(d) != 1 || m.u32(d + 0x1a) != 1 || w == 2 && m.u32(d + 4) != 0) return null;
        long at = m.u32(d + 8) == 6 ? m.u32(d + 0xe) : d + 0xe, n = m.u16(d + 0xc); at += w == 1 ? v.off : v.off & ~1L;
        for (long i = 0; v.off + i * w < n; i++) if ((w == 1 ? m.u8(at + i) : m.u16(at + 2 * i)) == 0) return i; return null;
    }
    /// <summary>a switch on a number: every way that is not taken is cut, a jump to the case (the last one that fits) or to the default stands behind the switch, which goes. A case has its bounds at +0x10 and +0x14, its label at +0x18</summary>
    void choose(Tu x, long v, Bl b) {
        long hit = 0; for (long c = m.u32(x.p + 0x40); c != 0; c = m.u32(c + 4)) if (holds(5, x.type, m.i32(c + 0x10), v) && holds(5, x.type, v, m.i32(c + 0x14))) hit = c; else m.cut(b, m.blockOf(m.tu(m.u32(c + 0x18))));
        var to = m.tu(hit != 0 ? m.u32(hit + 0x18) : m.u32(x.p + 0x3c)); if (hit != 0) m.cut(b, m.blockOf(m.tu(m.u32(x.p + 0x3c))));
        m.jump(to, x); x.unhook(); x.remove(); m.hit(hit != 0 ? "13 switch case" : "13 switch default");
    }
}
