namespace model;

/// <summary>`c ? a : b` without jumps: which patterns the compiler has for it and what they cost. Asked by OptPeeps, MscBuildQuestion and MscClean (may an `if` become a value?) and again by Lower, which writes the cheapest one</summary>
public sealed class Quest(Mem m) {
    const long COMPARE = 0x53d, NEG = 0x516, DEAD = 0x577, INVERSE = 0x100025a4;
    readonly Expr e = new(m);

    static long kind(long type) => type >> 12 & 0x1f;
    static bool whole(long type) => kind(type) is >= 1 and <= 4;
    static bool constant(Tu a) => a.kind is 7 or 8;
    static bool zero(Tu a) => a.kind == 7 && a.val == 0;
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    /// <summary>TLS+0xdd08: for speed, not for size</summary>
    bool fast => m.T(0xdd08) != 0;
    /// <summary>every price stands twice in the table: for speed, for size</summary>
    long cost(long va) => m.u8(m.at(va) + (fast ? 0 : 1));
    long form(long n) => cost(0x10006114 + 2 * n);
    long NUMBER => cost(0x1000613a);
    long ZERO => cost(0x1000614a);

    /// <summary>MscIsQuestionable 100ce380. c: the comparison, cc: the condition of the jump that goes around, i.e. the opposite of the one the value has. same: equal values and `x == 0 ? 0 : x` are welcome at any price</summary>
    public bool able(Tu c, Tu on, long type, Tu off, long cc, bool same) {
        long k = kind(type); if (k is 6 or 7 or 0xf || k is 0xc or 0xd or 0xe && (type & 0xfff) <= 0x10) return false;
        foreach (long t in new[] { 0x103e8184L, 0x103e8188L, 0x103e818cL }) if ((m.glob(t) & 0x1ffff) == (type & 0x1ffff)) return false;
        if (same && e.leaves(on, off)) return true;
        if (c.op != COMPARE || constant(c.src) && constant(c.src.next)) return false;
        if (same && cc is 1 or 2) {
            Tu a = c.src, b = a.next, o = zero(a) ? b : zero(b) ? a : m.tu(0);
            if (!o.no && (zero(off) && e.leaves(o, on) || zero(on) && e.leaves(o, off))) return true;
        }
        m.free(m.temp(type)); cc = m.u8(m.at(INVERSE) + cc); return !abs(c, on, off, cc).no || nojumps(c, on, off, cc, type);
    }
    /// <summary>MscQuestionToAbs 1018ed30: `x &lt; 0 ? -x : x` and its relatives are an intrinsic. The operand comes back, or nothing</summary>
    public Tu abs(Tu c, Tu on, Tu off, long cc) {
        var none = m.tu(0); if (cc is 1 or 2 || m.T(0xdcf4) == 0) return none;
        Tu n, v; if (made(on) && on.sym.def.op == NEG) { n = on.sym.def; v = off; } else if (made(off) && off.sym.def.op == NEG) { n = off.sym.def; v = on; } else return none;
        Tu a = c.src, b = a.next, o;
        if (a.kind == 7) { if (a.val != 0) return none; o = b; } else if (b.kind == 7) { if (b.val != 0) return none; o = a; }
        else if (a.kind == 8) { if (e.value(a) != 0) return none; o = b; } else if (b.kind == 8) { if (e.value(b) != 0) return none; o = a; } else return none;
        if (e.leaves(v, n.src) && e.leaves(v, o)) return v;
        return made(v) && made(n.src) && made(o) && e.same(v.sym.def, n.src.sym.def) && e.same(v.sym.def, o.sym.def) ? v : none;
    }
    /// <summary>QuesNoJumpsNeeded 10045050: is one of the three patterns cheap enough (below 10 for speed, below 12 for size)?</summary>
    public bool nojumps(Tu c, Tu on, Tu off, long cc, long type) {
        if (m.T(0xdcf4) == 0) return false; bool ints = whole(c.type); if (!ints && (cc is 1 or 2 || m.T(0x123f4) != 0) || !whole(type)) return false;
        if ((m.u32(m.T(0x850) + 0x394) & 0x10000000) != 0) throw new NotImplementedException("LoIsAlignedLoadCandidate 100b2520");
        if (fast && (made(on) || made(off))) return false;                                              // for speed a value that has to be calculated first keeps its jump
        long most = cost(0x10006140); return sbb(c, on, off, cc, type) < most || setcc(on, off, type) < most || cmov(on, off, type) < most;
    }
    const long NEVER = 500;
    /// <summary>+4 bytes a constant that is no zero, twice in the code: only counted for size</summary>
    long twice(long price, long n, bool shared, Tu a, Tu b, long type) {
        long size = type & 0xfff; if (fast || a.kind != 7 || b.kind != 7 || a.val == 0 || b.val == 0 || size <= 3) return price;
        if (shared) price -= size; if (size == 8 && m.u32(m.at(0x10012710) + 4 * n) == 3) price += NUMBER; return price;
    }
    /// <summary>QuestionLower 10046840: the cheapest pattern, on a tie the one asked first (0 sbb, 1 setcc, 2 cmov)</summary>
    public int cheapest(Tu c, Tu on, Tu off, long cc, long type) {
        int best = -1; long least = NEVER; long[] price = [sbb(c, on, off, cc, type), setcc(on, off, type), cmov(on, off, type)]; for (int i = 0; i < 3; i++) if (price[i] < least) { best = i; least = price[i]; } return best;
    }
    /// <summary>the form of the sbb pattern (0: none fits). a: the value when the carry is set, b: the other; high: the comparison has to be turned around so that the carry answers it</summary>
    public long carry(Tu c, Tu on, Tu off, long cc, out Tu a, out Tu b, out bool high) {
        a = on; b = off; high = false; if (c.op == DEAD) return 0; bool eq = cc is 1 or 2, turn; if (eq ? kind(c.type) == 5 : kind(c.type) != 2) return 0;
        if (eq) turn = cc == 1; else { turn = cc is not (3 or 4); high = cc is 4 or 5; }
        if (turn) (a, b) = (off, on);
        if (a.kind == 7) return b.kind == 7 ? b.val == 0 ? a.val == -1 ? 10 : a.val == 1 ? 12 : 15 : a.val == 0 ? b.val == -1 ? 13 : b.val == 1 ? 11 : 17 : a.val == unchecked(b.val - 1) ? 14 : a.val == unchecked(b.val + 1) ? 16 : 18 : a.val != 0 ? 0 : 17;
        return zero(b) ? 15 : 0;
    }
    /// <summary>the form of the setcc pattern (0: none fits). turned: the opposite condition is asked and the two values change places</summary>
    public long flag(Tu on, Tu off, long type, out bool turned) {
        turned = false; if (on.kind != 7 && zero(off)) { turned = true; return 5; } if (zero(on) && off.kind != 7) return 5; if (on.kind != 7 || off.kind != 7) return 0;
        long a = on.val, b = off.val, n = a is >= -1 and <= 2 && b is >= -1 and <= 2 ? m.u16(m.at(0x100126e4) + 4 * (b + 4 * a)) : 0; if (n != 0) { turned = (a, b) is (-1, 0) or (0, 1) or (1, 2); return n; }
        long d = unchecked(a - b); ulong u = d < 0 ? unchecked((ulong)-d) : unchecked((ulong)d);
        if (u == 1) { turned = d == -1; return 4; } if (b == 0 || a == 0) { turned = b == 0; return 5; } return u is > 0 and <= 8 && (u & u - 1) == 0 && (type & 0xfff) > 3 ? 8 : 7;
    }
    /// <summary>QuesTrySBBPattern 10045180, the price: the carry of an unsigned comparison is spread over the register and masked</summary>
    long sbb(Tu c, Tu on, Tu off, long cc, long type) {
        long n = carry(c, on, off, cc, out var a, out var b, out bool high); if (n == 0) return NEVER; bool eq = cc is 1 or 2; long price;
        if (eq) price = cost(0x10006146) + form(n) - cost(0x10006142) + (zero(c.src.next) ? 0 : cost(0x10006148));
        else {
            Tu x = c.src, y = x.next; bool second = y.kind == 7, first = whole(type) && x.kind == 7 && !second || kind(type) == 5 && (x.kind == 8 && y.kind != 6 || x.kind == 6);
            price = form(n) + ((!first || high) && (!second || !high) ? 0 : NUMBER);                    // a constant on the wrong side has to go into a register
        }
        return twice(price, n, n is 11 or 14 or 16, a, b, type);
    }
    /// <summary>QuesTrySetCCPattern 10045940, the price: `setcc` and arithmetic with the 0 or 1</summary>
    long setcc(Tu on, Tu off, long type) {
        long n = flag(on, off, type, out _); if (n == 0) return NEVER;
        bool small = (type & 0xfff) == 1; long price = form(n) + (small ? 0 : n == 0x18 ? NUMBER - cost(0x1000613c) : ZERO);
        return twice(price, n, n is >= 1 and <= 4, on, off, type);
    }
    /// <summary>QuesTryCMovPattern 100468b0, the price: one conditional move, and every constant needs a register</summary>
    long cmov(Tu on, Tu off, long type) {
        long number = type == 1 ? cost(0x1000613c) : NUMBER, price = cost(0x1000613e); foreach (var a in new[] { off, on }) if (a.kind == 7) price += a.val == 0 ? ZERO : number; return price;
    }
}
