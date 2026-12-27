namespace model;

/// <summary>SizeOpt 10143160: operations get the width that is needed. Per block two walks take turns until neither changes anything: forwards how many upper bits of a value are known to be zero or copies of the sign, backwards how many upper bits
/// nobody needs. Then a last look for 16 bits, and 16-bit constants that would make a long instruction go through a 32-bit register. Works only on intermediate results (one definition, one use) and on what stands around them</summary>
public static class SizeOpt {
    const long COPY = 0x510, CONVERT = 0x514, SHL = 0x530, AND = 0x531, OR = 0x532, SHR = 0x537, COMPARE = 0x53d, MOV = 0x13b;

    public static void run(Mem m) {
        for (long q = m.u32(m.T(0x11534) + 0x10); q != 0; q = m.u32(q)) for (long s = q + 0xc, e = m.u32(q + 4); s < e; s += 100) if (m.u8(s + 8) != 0x10) for (long i = 0x34; i < 0x64; i += 4) m.w32(s + i, 0);
        for (long b = m.u32(m.u32(m.func + 8)); b != 0; b = m.u32(b)) {
            for (int n = 0; ; n++) { bool f = forward(m, b), g = backward(m, b); if (!f && !g) break; if (n > 0x31) throw new Exception("SizeOptBlock: 50 rounds"); }
            words(m, b);
            if (!lean(m)) for (Tu x = m.tu(m.u32(b + 0x1c)).next, e = m.tu(m.u32(b + 0x20)); x != e; x = x.next) constants(m, x);
        }
    }
    // ---- what is known about a symbol
    static long zero(Sy s) => s.m.u8(s.p + 0x38); static long waste(Sy s) => s.m.u8(s.p + 0x39); static long sign(Sy s) => s.m.u8(s.p + 0x3a);
    static void waste(Tu a, long n) { for (var p = a.sym.@base; !p.no; p = p.part) if (p.off == 0) p.m.w8(p.p + 0x39, n); }
    /// <summary>SzoResetLeafHiZero 10141ef0: the zero bits of the parts from those of the whole</summary>
    static void reset(Tu a) { var b = a.sym.@base; zeros(b, b.size, zero(b)); }
    static void zeros(Sy b, long size, long n) { for (var p = b; !p.no; p = p.part) if (p.off == 0 && size >= p.size) p.m.w8(p.p + 0x38, Math.Max(0, n - 8 * (size - p.size))); }

    /// <summary>an intermediate result: register or variable with its one definition</summary>
    static bool inter(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    static bool whole(Tu a) => a.cls is >= 1 and <= 4;
    static bool shift(Tu x) => x.op is SHL or SHR or 0x21a or 0x288 or 0x28a;
    static bool lean(Mem m) => (m.u32(m.T(0x850) + 0x398) & 0x40) != 0;
    static long lo(Tu a) => unchecked((int)a.val);
    static bool tiny(long v) => v == unchecked((sbyte)v);
    /// <summary>instructions the pass looks at: whole numbers of up to 8 bytes</summary>
    static bool plain(Tu x) {
        long k = x.cls, n = x.size; if (k is 5 or 0xf || k is >= 0xc and <= 0xe && n < 0x11 || n > 8) return false;
        return x.src.no || x.src.size <= 8 && x.src.cls != 5;
    }

    /// <summary>SzoHiZero 10143220</summary>
    static bool forward(Mem m, long b) {
        bool any = false; var end = m.tu(m.u32(b + 0x20));
        for (var x = m.tu(m.u32(b + 0x1c)).next; x != end;) {
            var y = x; x = y.next; long k = y.kind;
            if (k == 0xe && y.dst.no || k is 0xf or 0xd || k > 0x11 && k < 0x1c) continue;
            if (k == 0x11 ? (y.bd & 8) != 0 : !plain(y)) continue;
            m.line = y.line;
            if (k is 0x10 or 0x11) {
                if (k == 0x11 && !(m.u32(y.p + 0x3c) != 0 || y.op == 0x54d || y.op is > 0x5bb and < 0x71d && y.op is not (0x627 or 0x63f or 0x6ae or 0x6af))) continue;
                var c = k == 0x10 ? y.src : y.src.next; if (!c.no) { any |= compare(m, y, c); continue; }
            }
            Tu a = y.src, d = y.dst;
            if (y.op == COPY && d.kind is 1 or 2 && d.sym.cls is >= 3 and <= 6 && d.sym.def.no && a.kind is 5 or 6 && y.size < 8 || y.op is AND or SHR && !inter(a) && inter(d)) {
                bool vol = a.isvolatile; var n = m.tmp(COPY, y.type, y, a); if (vol) m.volatilize(n);      // the load, or the variable, becomes an intermediate result of its own
                y.replace(a, n.dst); if (vol) m.lessVolatile(y); x = n; continue;
            }
            if (inter(d)) {
                zeros(d.sym.@base, d.size, known(y));
                foreach (long n in new[] { 4L, 2L, 1L }) if (extends(y, n)) m.w8(d.sym.p + 0x3a, sign(d.sym) | n);
            }
            if (y.op == CONVERT && useless(y)) { remove(y, true, out _); any = true; }
        }
        return any;
    }
    /// <summary>SzoLeafHiZero 10142fc0, SzoHiZeros 10142920</summary>
    static long known0(Tu a) {
        if (a.kind is 1 or 2) return a.sym.def.no ? 0 : zero(a.sym);
        if (a.kind != 7 || a.size is not (1 or 2 or 4 or 8)) return 0;
        int n = (int)a.size * 8, c = 0; ulong v = unchecked((ulong)a.val); while (c < n && (v >> n - 1 - c & 1) == 0) c++; return c;
    }
    /// <summary>SzoInstrHiZero 10143670: the upper bits of the result that are zero</summary>
    static long known(Tu x) {
        var a = x.src;
        switch (x.op) {
            case CONVERT: { long h = known0(a), w = (x.size - a.size) * 8; return w > 0 ? a.cls == 2 || h > 0 ? w + h : 0 : Math.Max(0, w + h); }
            case AND: return Math.Max(known0(a), known0(a.next));
            case OR: return Math.Min(known0(a), known0(a.next));
            case SHR: { long h = known0(a); var c = a.next; return c.kind != 7 || c.val < 0 || c.val != lo(c) || h < 1 && x.cls != 2 ? h : Math.Min(h + c.val, x.size * 8); }
        }
        return 0;
    }
    /// <summary>SzoInstrHiSignExtensionOfLo32 101437d0, Lo16 10143820, Lo8 10143620</summary>
    static bool extends(Tu x, long n) {
        var a = x.src; if (x.op is not (CONVERT or 0x15b) || a.size >= x.size) return false;
        return x.op == 0x15b ? a.size == n : a.type == x.m.glob(n switch { 4 => 0x103f3380, 2 => 0x103f3384, _ => 0x103f3388 });
    }
    /// <summary>SzoLeafHiSignExtensionOfLo32 101429f0, Lo16 10142a60, Lo8 10142ae0</summary>
    static bool extended(Tu a, long n) {
        if (a.kind is 1 or 2) return (sign(a.sym) & n) != 0; if (a.kind != 7) return false;
        int s = 64 - (int)a.size * 8; long v = s is > 0 and < 64 ? a.val << s >> s : a.val; return v == unchecked(n switch { 4 => (int)a.val, 2 => (short)a.val, _ => (long)(sbyte)a.val });
    }
    /// <summary>SzoUnnecessaryConvert 101422a0: the value has the same bits before and after</summary>
    static bool useless(Tu x) {
        var a = x.src; if (!inter(a)) return false;
        bool cut = x.size < a.size; long bits = 8 * (Math.Max(4, cut ? a.size : x.size) - (cut ? x.size : a.size)) + ((cut ? x.dst : a).cls != 2 ? 1 : 0);
        for (var p = a.sym.@base; !p.no; p = p.part) if (p.size == 4 && bits <= zero(p)) return true; return false;
    }
    /// <summary>SzoResizeCmp 10142bc0: a compare in 8, 16 or 32 bits when both sides fit</summary>
    static bool compare(Mem m, Tu user, Tu c) {
        if (m.T(0x123f4) != 0) return false; var x = c.sym.def; if (x.no || x.op != COMPARE || !plain(x)) return false;
        Tu a = x.src, b = a.next; long bits(Tu o) => o.size * 8 - known0(o);
        long cc = user.kind == 0x10 ? m.u8(user.p + 0x3c) : user.cc & 0x1f; bool unsigned = m.u8(m.at(CCU) + cc) == cc;        // SzoUnsignedCC 101aa370: equal, not equal and the unsigned conditions
        foreach (long n in new[] { 1L, 2L, 4L }) if (x.size > n) {
            if (bits(a) <= 8 * n && bits(b) <= 8 * n && unsigned && pays(x, n) || (extended(a, n) || bits(a) < 8 * n) && (extended(b, n) || bits(b) < 8 * n) && pays(x, n)) { resize(x, n); return true; }
        }
        long all(Tu o) { if (o.kind is not (1 or 2)) return 0; if (o.sym.def.no) return -1; var s = o.sym.@base; return s.def.dst.sym == s ? zero(s) : 0; }      // SzoBaseLeafHiZeros 10141ec0
        if (x.size == 2 && x.cls == 2 && all(a) >= 48 && (all(b) >= 48 || m.T(0xdd08) != 0 && b.kind == 7)) { resize(x, 4); return true; }
        return false;
    }
    /// <summary>TupCCUnsigned: for each condition the one for whole numbers without sign</summary>
    const long CCU = 0x100025fc;

    /// <summary>SzoHiGarbage 10143a50</summary>
    static bool backward(Mem m, long b) {
        bool any = false; var stop = m.tu(m.u32(b + 0x1c));
        for (var x = m.tu(m.u32(b + 0x20)).prev; x != stop;) {
            var y = x; x = y.prev; if (y.kind == 0xd || y.kind is >= 0x11 and <= 0x1b || !plain(y)) continue;
            m.line = y.line;
            foreach (var a in y.srcs()) if (inter(a) && whole(a) && a.sym.off + a.size < 5 && y.op != 0x51c) waste(a, (a.sym.off + a.size) switch { 1 => 0x38, 2 => 0x30, _ => 0x20 });
            var s = y.src; long g;
            if (!s.no && inter(s) && (g = waste1(y)) != 0) waste(s, g);
            if (!s.no && !s.next.no && inter(s.next) && (g = waste2(y)) != 0) waste(s.next, g);
            if (y.op == CONVERT && whole(s) && s.size is 1 or 2 or 4 && inter(y.dst) && !stall(y) && 0x40 - waste(y.dst.sym) <= 8 * s.size) { remove(y, true, out _); any = true; continue; }     // SmdRemoveHiGarbage 10144470
            if (y.dst.no) continue;
            if (y.op == COPY) half(y);
            if (inter(y.dst) && y.size > 1 && changeable(y, 1) && pays(y, 1)) { resize(y, 1); any = true; }
            if (inter(y.dst) && y.size > 4 && changeable(y, 4) && pays(y, 4)) { resize(y, 4); any = true; }
            if (y.size < 4 && changeable(y, 4) && pays(y, 4)) { resize(y, 4); any = true; }
            if (!inter(y.dst)) continue;
            if (y.op == AND && y.src.next.kind == 7) {                                   // the mask takes away only what nobody needs
                int w = (int)(0x40 - waste(y.dst.sym)); long need = w >= 64 ? -1 : unchecked((1L << w) - 1); if ((y.src.next.val & need) == need) { remove(y, true, out _); any = true; continue; }
            }
            if (waste(y.dst.sym) != 0 && y.op is COPY or 0x515 or 0x516 or >= 0x52c and <= 0x52e or >= 0x531 and <= 0x533) {        // SzoInstrPropagatesHiGarbage 10142b60
                g = waste(y.dst.sym); if (g != 0) foreach (var a in y.srcs()) if ((a.fl & 0x80) == 0 && inter(a) && a.sym.off == 0 && waste(a.sym) < g) waste(a, g);
            }
        }
        return any;
    }
    /// <summary>SzoInstrSrc1HiGarb 10142ff0, SzoInstrSrc2HiGarb 101430e0</summary>
    static long waste1(Tu x) {
        var a = x.src; if (x.size >= 9) return 0; if (x.op == CONVERT && x.size < a.size) return (8 - x.size) * 8;
        if (a.next.no || a.next.kind != 7) return 0; if (x.op == AND) return known0(a.next) + (8 - x.size) * 8;
        return x.op == SHR && inter(x.dst) && a.next.val >> 32 >= 0 && lo(a.next) < waste(x.dst.sym) ? waste(x.dst.sym) - lo(a.next) : 0;
    }
    static long waste2(Tu x) => shift(x) ? 0x38 : x.op == AND && x.src.kind == 7 ? known0(x.src) : 0;
    /// <summary>SmdDeleteHalfInit 10143120</summary>
    static void half(Tu x) {
        var c = x.src.no ? x.src : x.src.next; while (!c.no && (c.fl & 0x80) != 0) c = c.next;
        if (!c.no && inter(c) && 0x40 - waste(c.sym) <= 8 && x.dst.kind == 1) throw new NotImplementedException("SmdDeleteHalfInit 102dff14");
    }
    /// <summary>SzoShortenToWord 10143870</summary>
    static void words(Mem m, long b) {
        var stop = m.tu(m.u32(b + 0x1c));
        for (var x = m.tu(m.u32(b + 0x20)).prev; x != stop; x = x.prev) {
            if (x.kind == 0xd || x.kind is >= 0x11 and <= 0x1b || !plain(x)) continue; m.line = x.line; if (x.dst.no) continue;
            if (inter(x.dst) && x.size > 2 && changeable(x, 2) && pays(x, 2)) resize(x, 2);
            if (inter(x.dst) && x.size > 4 && changeable(x, 4) && pays(x, 4)) resize(x, 4);
        }
    }
    /// <summary>SmdWidenImmediate 10146a90: a constant of 16 bits that does not fit one byte costs a slow prefix; it is loaded with 32 bits first</summary>
    static void constants(Mem m, Tu x) {
        long k = x.kind; if (k == 0xd || k is >= 0x10 and <= 0x1b || x.cls == 5 || x.size > 8 || !x.src.no && (x.src.size > 8 || x.src.cls == 5)) return;
        m.line = x.line;
        for (Tu o = x.src, n; !o.no; o = n) {
            n = o.next; if (o.kind != 7 || o.size != 2) continue; bool second = o == x.src.next, small = tiny(lo(o));
            if (x.op is 0x52c or 0x52e or >= 0x531 and <= 0x533 && small || x.op is 0x52d or COMPARE && second && small || x.op is SHL or SHR && second) continue;
            long old = o.type, wide = o.cls << 12 | 4; var s = m.temp(wide); var c = m.reg(wide, s); m.w32(c.p + 0x28, s.p);
            m.retype(o, 0, wide); s.def = m.ins(COPY, wide, c, x, o); x.replace(o, m.retype(m.copy(c), 0, old));
        }
    }

    // ---- may it, does it pay, do it
    /// <summary>SzoInstrChangeable 10144020</summary>
    static bool changeable(Tu x, long n) {
        var m = x.m; Tu a = x.src, d = x.dst; if (d.no || !leaf(d, 4)) return false; long need = (8 - Math.Min(n, x.size)) * 8;
        if (inter(d)) { if (waste(d.sym) < need) return false; }
        else {
            if (d.kind is not (1 or 2) || d.sym.no) return false; var b = d.sym.@base; if (b.no || b.size > 8 || b.cls is < 3 or > 6) return false;
            long fe = m.u32(b.p + 4); if (fe != 0 && ((m.u8(fe + 0x3b) & 0x1f) == 6 || d.sym.size < m.i32(fe + 0x1c))) return false;
        }
        switch (x.op) {
            case COPY or 0x515 or 0x516: return leaf(a, n);
            case >= 0x52c and <= 0x52e or >= 0x531 and <= 0x533: return leaf(a, n) && leaf(a.next, n);
            case SHL: return leaf(a, n) && a.next.kind == 7 && (x.size != 8 || n > 4 || lo(a.next) <= 0x1f);
            case SHR: return leaf(a, n) && a.next.kind == 7 && (x.size != 8 || n != 4 || lo(a.next) < 0x20) && lo(a.next) + need <= waste(d.sym);
        }
        return false;
    }
    /// <summary>SzoLeafChangeable 10144250</summary>
    static bool leaf(Tu o, long n) {
        var m = o.m; if ((m.u32(m.T(0x850) + 0x398) & 0x78000000) != 0) throw new NotImplementedException("SzoLeafChangeable with a switch at +0x398"); var s = o.sym;
        switch (o.kind) {
            case 1:
                if (!s.def.no && n < o.size) { foreach (var q in s.def.dsts()) if (q.kind is 1 or 2 && q.sym.@base == s.@base && (q.sym == s || q.sym.off < s.off + s.size && s.off < q.sym.off + q.sym.size)) return q.sym.off < n; return true; }
                if (!s.no && n > o.size && s.cls is < 3 or > 6) {
                    long fe = m.u32(s.@base.p + 4), size = s.@base.size;
                    if (s.off + n > size && (fe != 0 && (m.u32(fe + 0x3b) >> 5 & 0xf) is 2 or 3 || m.T(0x11698) < n || (m.u32(fe + 0x18) & n - 1) != 0)) return false;
                    if ((s.off & 3) != 0 && size >= 4 && (m.T(0xdd08) != 0 || s.off + n > size)) return false;
                    return (o.fl & 0x100) == 0;
                }
                return true;
            case 2: {
                bool own = o.op == 0x4fc && m.T(0x123f4) == 0 && (m.T(0xdcdc) == 0 || (s.b9 & 2) == 0);
                if (own && n >= o.size) return true; return (own || n <= o.size) && (o.fl & 0x100) == 0;
            }
            case 6: return n <= o.size && (o.fl & 0x100) == 0;
            case 7: return true;
        }
        return false;
    }
    static long align(long a) => a - 1 is < 0 or > 62 ? 0 : 1L << (int)(a - 1);
    /// <summary>SmdResizeWorthIt 10142330</summary>
    static bool pays(Tu x, long n) {
        var m = x.m; Tu a = x.src, d = x.dst; long w = x.size;
        if (w is 2 or 4 or 8 && n < 4 && !d.no && d.size >= 1 && inter(d)) { var u = x.user(out var by); if (!u.no && !(shift(u) && by == u.src.next) && n < by.size) return false; }       // the reader would take more bits than are written
        if (w == 2) return n <= 2;
        if (w == 8) {
            if (n is not (2 or 4)) return true; if (x.op is not (COPY or MOV or >= 0x52c and <= 0x52e or >= 0x531 and <= 0x533)) return false;
            var o = x.op is COPY or MOV ? a : a.next; if (o.kind is 5 or 6) return align(m.u8(o.p + 0x3c)) < 8 || n == 4;
            return o.kind == 1 && o.sym.align != 0 && align(o.sym.align) < 8;
        }
        if (w != 4) return false;
        switch (x.op) {
            case 0x32 or COMPARE:
                if (n != 2) return n == 1;
                foreach (var o in new[] { a, a.next }) if (inter(o)) { var f = o.sym.def; if (f.op == CONVERT && whole(f.src) && f.src.size == 2 || f.size == 2 && f.op == COPY) return lean(m) || f.src.kind != 7 || tiny(lo(f.src)); }
                return false;
            case MOV or COPY:
                if (a.kind == 7) return lo(a) != 0 && (lean(m) || n != 2); if (a.kind is 5 or 6) return align(m.u8(a.p + 0x3c)) < 4;
                return a.kind == 1 && a.sym.align != 0 && align(a.sym.align) < 4;
            case AND: {
                if (n == 2) return m.T(0xdd08) == 0 && a.next.kind == 7 && !tiny(lo(a.next)) && lean(m); if (n != 1 || !inter(d)) return false;
                var u = x.user(); if (u.no || u.op != COMPARE) return false; var c = u.src.next; if (c.kind != 7) return false; long v = lo(c);                      // one bit is tested
                return v == 0 || v > 0 && (v & v - 1) == 0 && !(a.next.kind == 7 && a.next.val == c.val && (a.next.type == c.type || whole(a.next) && whole(c) && a.next.size == c.size));
            }
        }
        return false;
    }
    /// <summary>SzoResizeInstr 10142070</summary>
    static void resize(Tu x, long n) {
        var m = x.m; long type = x.cls << 12 | n; x.type = type; var d = x.dst;
        if (d.type != m.glob(0x103f337c)) { bool link = !d.sym.def.no; m.retype(d, 0, type); reset(d); if (link) d.sym.def = x; }
        if (x.kind == 0xe) return;
        for (Tu a = x.src, q; !a.no; a = q) {
            q = a.next; if (a.kind == 0xb) continue; if ((a.fl & 0x80) != 0 || a.size == n) return;
            m.retype(a, 0, type); if (inter(a)) reset(a.sym.def.dst); if (shift(x)) return;
        }
    }
    /// <summary>SzoRemoveOpImp 10141c00: true when the instruction goes away altogether, its value then comes straight from the instruction that made its source; else it becomes a copy of the type `type`</summary>
    static bool remove(Tu x, bool now, out long type) {
        type = 0; var m = x.m; Tu a = x.src, d = x.dst;
        if (inter(a) && inter(d)) {
            var f = a.sym.def; bool other = !a.phys.no && (a.phys.@base != a.sym.@base || a.phys.off != a.sym.off) && a.phys.@base != a.sym.@base;
            if (f.dst.sym.off <= 0 && a.sym.off <= 0) {
                if (!now) return true; if (other) throw new NotImplementedException("SzoRemoveOpImp 102b92d6");
                long facts = m.u16(d.sym.p + 0x38), s = sign(d.sym);
                x.dst = d.next; d.next = m.tu(0); d.fl &= ~0x40L; x.remove(); d.sym.def = m.tu(0);
                var o = f.dst; long T = o.type;                                         // SzoReplace 101ad8f0 with SzoMakeRetypeLeaf 101ad9e0
                if (T != d.type) { if (d.kind != 1 || o.kind != 1) throw new NotImplementedException("SzoReplace"); d.sym = m.part(d.sym, o.sym.off, T, T & 0xfff); d.type = T; }
                var t = f.replaceDst(o, d); m.w16(t.sym.p + 0x38, facts); m.w8(t.sym.p + 0x3a, s); reset(t); define(m, t, f); return true;
            }
        }
        type = inter(d) ? best(a, d) : d.type; if (!now) return false;
        if (x.op != COPY && x.op is < 0x514 or > 0x516) x.drop(a.next);
        x.op = x.op is > 0 and < 0x4f5 ? MOV : COPY; m.retype(d, 0, type); m.retype(a, 0, type); x.type = type; if (inter(d)) define(m, d, x); return false;
    }
    static void define(Mem m, Tu t, Tu by) { if (t.sym.@base.part.no) t.sym.def = by; else m.defines(t.sym, by); }
    /// <summary>SmdBestType 10141e00</summary>
    static long best(Tu a, Tu d) {
        if (a.size == 1 || !leaf(a, 4)) return a.type; if (a.kind == 7) return d.type; if ((a.fl & 0x100) != 0) return a.type;
        if (a.kind != 1 || a.sym.cls == 3) return d.type; return a.sym.@base.size < d.size || a.sym.align != 0 && align(a.sym.align) < d.size ? a.type : d.type;
    }
    /// <summary>SmdRemoveOpCausesPartialRegStall 10141b80: without the conversion a reader would take more bits than were written</summary>
    static bool stall(Tu x) {
        if (remove(x, false, out long type) || (type & 0xfff) >= 4) return false;
        var u = x.user(out var by); return !u.no && !(shift(u) && by == u.src.next) && (type & 0xfff) < by.size;
    }
}
