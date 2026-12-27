using System.Numerics;

namespace model;

public sealed partial class Expr {
    const long CC_INVERSE = 0x100025a4, ARG = 0x50d, SELECT = 0x552;
    static bool power(long v) => v > 0 && (v & v - 1) == 0;
    /// <summary>OptLog2 1016fe10: the place of the highest bit</summary>
    static int log2(long v) => v == 0 ? 0 : 63 - BitOperations.LeadingZeroCount(unchecked((ulong)v));
    /// <summary>OptAdjustLongVal 1016ff00: the sign bit of a type and everything above it</summary>
    /// <summary>all bits up to the highest one of v</summary>
    static long low(long v) => unchecked((2L << log2(v)) - 1);
    static long signbit(Tu a) => -1L << (int)(a.size * 8 - 1);
    /// <summary>FPMOperationIsAllowed 1010ac10: may this rewriting of real numbers be done? Bit 0x1000 of the function's floating point model = exact results wanted, bit 0x80 = results must not even differ in their exceptions</summary>
    public bool fpm(int n) {
        long w = m.u32(m.T(0xdcd0) + 0x20);
        return n switch { 1 or 0xa or 0xb => false, 2 or 7 or 0xd or 0xe or 0x15 or 0x20 => (w & 0x80) == 0, 9 => (w & 0x80) != 0, 8 or 0xf or 0x21 => (w & 0x1000) != 0, 0x12 or 0x19 or 0x1c => true, 0x16 or 0x1b or >= 0x1d and not 0x1f => throw new NotImplementedException($"FPM {n:x}"), _ => (w & 0x1000) == 0 };
    }
    static bool number(Tu a) => a.kind == 7;
    /// <summary>TransferSrcs 1016d4d0</summary>
    void take(Tu x, Tu s) { var l = none; foreach (var a in x.srcs()) l = a; if (l.no) x.src = s.src; else l.next = s.src; s.src = none; loose(x, loose(x) || loose(s)); }
    /// <summary>OptHoistOutSideEffect 1016ffd0: a value nobody wants any more goes away, but calls in it have to stay</summary>
    void hoist(Tu a) {
        if (!a.leaf) {
            if (effect(a)) { key(a, 0); a = kept(a); state(a, 1); rebuild(weigh(a)); } else foreach (var s in a.srcs().ToList()) hoist(s); return;
        }
        if (a.kind is 5 or 6) { bool b = !a.@base.no && inter(a.@base); if (!b && a.index.no) return; if (!b || !a.index.no && inter(a.index)) { if (!inter(a.index)) return; hoist(a.index.sym.def); if (!b) return; } a = a.@base; }
        if (!a.no && inter(a)) hoist(a.sym.def);
    }
    /// <summary>SduRemoveNoEffect 10128100 for a node with an effect: it loses its temporary. An operation whose operand has the effect becomes a copy of the operand into a temporary variable</summary>
    Tu kept(Tu x) {
        if (!x.dst.no && inter(x.dst)) { release(x); x.dst = x.dst.next; }
        if (x.kind is not (0xc or 0xd) || !x.dst.no && x.dst.kind is not (0xa or 0xb)) return x;
        Tu into(long type) { var a = m.make(2, 0x4fc, type); a.sym = m.temp(type); return a; }
        if (effect(x, false)) { x.dst = m.use(into(x.type)); return x; }
        if (x.srcs().Count() > 1) m.hit("unused in a tree: only the last operand is still read"); var y = x; foreach (var a in x.srcs().ToList()) {                                                                     // every operand gets its copy, but the tree has no list yet: only the last one comes back and is written, the reads in front of it are lost
            if ((a.fl & 0x80) != 0) continue; y = m.wanted(a, into(a.type)); if (y.src.isvolatile) m.volatilize(y);
        }
        return y;
    }
    /// <summary>another value takes the place of a node</summary>
    Tu put(Tu x, Tu up, Tu v) { if (!up.no) v = swap(up, x, v); again = true; return v; }
    Tu done(Tu x, Tu up) { x = lift(x, up); again = true; return x; }
    /// <summary>OptAreEqualTrees 10170b80</summary>
    bool equal(Tu a, Tu b) => same(a, b) && !effects(a);
    /// <summary>TupleType::IsLessPreciseThan 1019ded0</summary>
    static bool less(long a, long b) {
        long s = a & 0xfff, t = b & 0xfff; if (alike(a, b) && (a >> 12 & 0x1f) == (b >> 12 & 0x1f)) return false;
        return t > s || s == t && whole(a) != whole(b) || whole(a) && (b >> 12 & 0x1f) == 5;
    }
    static bool alone(long op) => op is ARG or 0x50f or COPY or 0x512 or 0x513 or CONVERT or NOT or NEG or PAREN or 0x518 or 0x519 or 0x51c or 0x51d or 0x524 or 0x525 or 0x528 or 0x547 or 0x550 or 0x58e;
    long cond(Tu up) => up.no ? user.cc & 0x1f : m.u8(up.p + 0x3c);
    void cond(Tu up, long v) { if (up.no) user.cc = user.cc & ~0x1fL | v; else m.w8(up.p + 0x3c, v); }

    /// <summary>a constant that changes nothing: x + 0, x * 1, x &amp; ~0 ..</summary>
    bool neutral(Tu x, Tu s) {
        if (whole(x.type)) return s.kind == 7 && x.op switch { ADD or SUB or SHL or OR or XOR or SHR => s.val == 0, MUL or DIV => s.val == 1, AND => s.val == fix(x.type, -1), _ => false };
        if (s.kind != 8 || !real(x.type)) return false; if (x.op is ADD or SUB) return fpm(3) && equals(s, ZERO); return x.op is MUL or DIV && equals(s, 0x10304da8);
    }
    /// <summary>a constant that decides alone: x * 0, x &amp; 0, x | ~0</summary>
    static bool decides(Tu x, Tu s) => whole(x.type) && s.kind == 7 && (x.op is MUL or AND && s.val == 0 || x.op == OR && s.val == fix(x.type, -1));

    /// <summary>OptPeeps 100aca70: the local rules, for one node and its operands. The node that stands in its place afterwards comes back</summary>
    Tu peeps(Tu x, Tu up) {
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();                 // some expressions make the compiler itself run for ever or out of stack
        while (true) {
            if (++turns > 300_000) throw new TimeoutException("no end");
            if (x.leaf) return x;
            for (var s = x.src; !s.no;) {
                var nx = s.next; if (x.src == s && nx.no) break;
                if (!constant(s) || x.src == s && !commutes(x.op)) {                       // (a op b) op c is one node
                    if (x.type == s.type && x.op == s.op && (x.cls == 5 ? s.op is AND or OR or XOR or 0x53f or 0x540 : commutes(s.op)) && (!s.instr || s.srcs().All(a => a.size == s.size))) { if (nx.no) nx = s.src; take(x, s); cut(x, s); }
                } else if (neutral(x, s)) { cut(x, s); again = true; } else if (decides(x, s)) { cut(x, s); hoist(x); x.src = s; s.next = none; return done(x, up); }
                s = nx;
            }
            Tu a = x.src, b = a.next; if (b.no && !alone(x.op)) { x = lift(x, up); continue; }
            switch (x.op) {
                case CONVERT:
                    if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code");
                    while (a.op == CONVERT && !(less(a.type, x.type) && less(a.type, a.src.type))) {            // (T)(A)f is (T)f
                        var f = a.src; bool u = a.cls == 2; if (whole(a.type) && whole(f.type) && (u && f.cls == 1 || f.size == a.size && a.cls == 1 && f.cls == 2)) break;
                        if (f.cls == 5 && whole(a.type) && whole(x.type) && (a.size != x.size || u != (x.cls == 2))) break; a = lift(a, x); again = true;
                    }
                    return x.type == a.type ? done(x, up) : x;
                case NOT:
                    if (a.op == NOT) return done(lift(x, up), up); if (a.op != NEG) return x; lift(a, x); x.op = ADD; append(x, m.num(x.type, -1)); again = true; continue;
                case NEG: return sign(a, x, round == 3 ? 3 : 2) ? done(x, up) : x;
                case 0x51c: return a.kind == 7 && (a.fl & 0x10000) == 0 || a.kind == 8 ? done(x, up) : x;
                case ADD: if (cancel(x)) continue; return x;
                case SUB:
                    if (equal(a, b)) { if (a.cls != 5) return put(x, up, m.num(x.type, 0)); if (fpm(3)) { hoist(x); return put(x, up, constantAt(x.type, ZERO)); } }
                    if (a.kind == 7 && a.val == 0) { negate(b, x); cut(x, a); return done(x, up); }
                    if (a.kind == 8 && fpm(3) && equals(a, ZERO)) { negate(b, x); cut(x, a); return done(x, up); } return a.kind == 3 && b.kind == 3 && a.sym.@base == b.sym.@base ? put(x, up, m.num(x.type, a.sym.off - b.sym.off)) : x;
                case SHL: if (a.op == MUL && a.srcs().Any(constant) && shlmul(x)) { take(x, a); cut(x, a); again = true; return fold(x, up); } return shift(x, up);
                case SHR: if (mode == 2) { var r = narrow(x, 0); if (!r.no) { again = true; return r; } } return shift(x, up);
                case AND or OR:
                    if (x.op == AND && a.op == SHR && b.next.no) { var r = extract(x, up); if (!r.no) { again = true; return r; } }
                    for (var s = x.src; !s.no; s = s.next) if (!s.leaf) for (var k = x.src; !k.no; k = k.next) if (k.kind == 7) push(x, s, x.op == AND ? k.val : fix(x.type, ~k.val)); return rotate(up, rotate(up, x, 0x9f), 0xa0);
                case XOR: {
                    var k = none; foreach (var s in x.srcs()) if (s.kind == 7 && s.val == fix(s.type, -1) && s != x.src) { k = s; break; }
                    if (k.no) return x; cut(x, k); a = x.src; cut(x, a); a = node(NOT, x.type, a); a.next = x.src; x.src = a; again = true; continue;
                }
                case MUL or DIV: { var r = product(x, up); if (r.no) return x; if (again2) { x = r; continue; } return r; }
                case MOD:
                    if (b.kind == 7 && b.val == 0) return x; if (b.kind == 7 && b.val == 1) { hoist(x); return put(x, up, m.num(x.type, 0)); } if (x.cls == 1 && sign(b, x, 0)) return x;
                    if (x.cls == 2 && b.kind == 7 && power(b.val)) { x.op = AND; b.val = fix(x.type, b.val - 1); again = true; } return x;
                case COMPARE: return compare(x, up);
                case SELECT: { var r = select(x, up); if (r.no) r = onebit(x, up); if (r.no) return x; again = true; return r; }
                default: return x;
            }
        }
    }
    /// <summary>set by `product` when the node it returns has to go through the rules from the start</summary>
    bool again2;
    /// <summary>a sum: x + -x, &amp;V + -&amp;V</summary>
    bool cancel(Tu x) {
        for (var s = x.src; !s.no;) {
            var nx = s.next;
            if (s.op == NEG) for (var t = x.src; !t.no; t = t.next) if (t != s) {
                        if (equal(t, s.src)) { hoist(t); cut(x, t); hoist(s); swap(x, s, whole(s.type) ? m.num(s.type, 0) : constantAt(s.type, ZERO)); again = true; return true; }
                        if (t.kind == 3 && s.src.kind == 3 && t.sym.@base == s.src.sym.@base) { var k = m.num(x.type, t.sym.off - s.src.sym.off); if (nx == t) nx = t.next; cut(x, t); swap(x, s, k); again = true; break; }
                    }
            s = nx;
        }
        return false;
    }
    /// <summary>products and quotients: a quotient by a power of two becomes a shift, signs and -1 go outside. Nothing: no rule</summary>
    Tu product(Tu x, Tu up) {
        again2 = false; Tu b = x.src.next;
        if (x.op == DIV && x.cls == 5 && !b.no && b.next.no && b.kind == 8 && !equals(b, ZERO) && (fpm(6) || fpm(7) && twopower(b))) { b = inverse(b); x.op = MUL; swap(x, x.src.next, b); again = true; return x; }
        for (var s = x.src; !s.no; s = s.next) {
            if (x.op == DIV) {
                if (s == x.src.next && s.kind == 7 && power(s.val) && (x.cls == 2 || positive(x.src))) {
                    long T = x.size > 8 ? like(8, x.cls == 1 ? 1 : 2) : x.type; s.val = fix(T, log2(s.val)); s.type = T; x.op = SHR; s.next = none; again = again2 = true; return x;
                }
                if (x.cls == 2) continue;
            } else if (s.op is SHR or SHL && x.srcs().Any(constant)) { if (s.op == SHL && shlmul(s)) { take(x, s); cut(x, s); return fold(x, up); } }
            else if (mode != 0 && s.cls == 5 && s.op == DIV && s.src.next.next.no && s.src.kind == 8 && equals(s.src, 0x10304da8) && (fpm(6) || x.src.next.kind == 8 && fpm(7) && twopower(x.src.next))) {      // x * (1.0 / y) is x / y: the operand in front goes into the quotient, for the first one the operand behind it
                Tu o = none; foreach (var t in x.srcs()) { if (t == s) break; o = t; } if (o.no) o = s.next; cut(x, o); swap(s, s.src, o); if (!x.src.next.no) return x;
                cut(x, s); return up.no ? s : swap(up, x, s);
            }
            if (s.op == NEG) { lift(s, x); again = true; x = negate(peeps(x, up), up); again2 = true; return x; }
            if (s.kind != 7) continue;
            if (s.val == fix(s.type, -1) && (x.op == MUL || s != x.src)) { cut(x, s); x = negate(peeps(x, up), up); again2 = true; return x; }
            if (s.cls == 2 && below(fix(s.type, unchecked(-s.val)), s.val)) { cut(x, s); bool ok = sign(x, up, 1); append(x, s); if (ok) fold(negate(s, x), x); return x; }
            if (s.cls == 1 && sign(x, up, 0)) { fold(negate(s, x), x); return x; }
        }
        return none;
    }
    /// <summary>FPMIsPowTwo and 1 / c: the value is kept as an 80 bit number at +0x24, its size at +0x2e</summary>

    /// <summary>what shifts by a constant have in common (100ad2c7)</summary>
    Tu shift(Tu x, Tu up) {
        Tu a = x.src, b = a.next;
        if (a.op == x.op) {                                                                // (v >> c) >> b is v >> (c + b)
            if (b.kind != 7) return x;
            if (a.src.next.kind == 7) { Tu v = a.src, c = v.next; x.src = v; v.next = a; a.next = none; a.op = ADD; if (a.size > 8) throw new NotImplementedException("102af294"); retype(c, a.dst.type); retype(b, a.dst.type); a.src = c; c.next = b; b.next = none; again = true; fold(a, x); return x; }
        }
        if (b.kind != 7) return x;
        if (b.val < x.size * 8) { var r = twoshifts(a, none, x, up); if (r.no) { push(x, a, mask(x)); return x; } again = true; return r; }
        if (x.op == SHR && x.cls == 1) { swap(x, b, m.num(x.type, x.size * 8 - 1)); again = true; return x; }
        hoist(x); return put(x, up, m.num(x.type, 0));
    }
    /// <summary>ChangeLeafType 10146cd0</summary>
    public void retype(Tu a, long type) { if (a.kind is 1 or 2) a.sym = m.part(a.sym, 0, type, type & 0xfff); else if (a.kind == 7) a.val = fix(type, a.val); a.type = type; }
    /// <summary>OptFoldShifts 1016f3a0: a shift there and back is a mask, `(x &lt;&lt; 24) >> 24` of signed numbers a conversion</summary>
    Tu twoshifts(Tu a, Tu mid, Tu x, Tu up) {
        if (x.op != SHR && a.op == MUL) { foreach (var s in a.srcs().ToList()) { var r = twoshifts(s, a, x, up); if (!r.no) return r; } return none; }
        if (a.op != (x.op == SHR ? SHL : SHR)) return none; Tu v = a.src, c = v.next, d = none; if (c.kind != 7) return none; foreach (var s in x.srcs()) if (s.kind == 7) { d = s; break; }
        long p = c.val, q = d.val; if (q < 0) return none;
        if (x.op != SHR || x.cls != 1) {
            long k = mask(a); if (x.op == MUL) { if (log2(q & -q) < p) return none; d.val = fix(d.type, sar(q, p)); } else { if (p > q) x.op = a.op; d.val = fix(d.type, Math.Abs(p - q)); }
            c.val = fix(a.type, k); c.type = a.type; a.op = AND; if (mid.no) return x;
            cut(mid, a); var t = node(x.op, x.type, a); cut(x, mid); t.src.next = x.src; append(mid, t); x.src = mid; append(x, identity(x.op, x.type)); return x;
        }
        if (q % 8 != 0) return none; long size = x.size - q / 8, far = q - p; if (!power(size)) return none;
        if (far > 0 && far < 64 && far % 8 == 0 && place(v) && size == 1) { move(v, size, far / 8); p = q; }          // the code also asks for a distance of 2 bits, which cannot be a multiple of 8
        if (p != q) return none; long T = x.type; cut(x, d); a = lift(x, up); cut(a, a.src.next); v = lift(a, up); return convert(convert(v, up, like(size, v.cls)), up, T);
    }
    /// <summary>OptIsDataRef 10170220: memory, or a global</summary>
    static bool place(Tu a) => a.kind == 6 || a.kind == 2 && a.sym.cls is not (3 or 4 or 5 or 6);
    /// <summary>OptShiftRightByOffset 10170130: `m >> 8 * k` of something in memory reads less of it</summary>
    Tu narrow(Tu x, long limit) {
        Tu a = x.src, c = a.next; if (!place(a) || c.kind != 7 || c.val % 8 != 0 || a.kind == 2 && (a.sym.bb & 4) != 0) return none;
        long size = x.size - c.val / 8, off = c.val / 8; if (limit != 0 && limit <= size) size = limit;
        if (size != 1 && (size != 2 || (off & 1) != 0)) return none; move(a, size, off); x.op = CONVERT; cut(x, c); return x;
    }
    /// <summary>OptExtractUnsigned 101700b0: `m >> 8 * k &amp; 0xff`</summary>
    Tu extract(Tu x, Tu up) { var c = x.src.next; if (c.kind != 7 || c.cls == 1 || c.val is not (0xff or 0xffff)) return none; var r = narrow(x.src, c.val == 0xff ? 1 : 2); if (r.no) return none; cut(x, c); peeps(x, up); return r; }
    /// <summary>OptModifyAddr 10171010: another size at another distance</summary>
    void move(Tu a, long size, long off) {
        long T = like(size, a.cls);
        if (a.kind == 2) a.sym = m.part(a.sym, off, T, size);
        else {
            Tu b = a.@base, r; long P = b.type;
            if (!inter(b) || state(b.sym.def) != 2) r = node(ADD, P, b, m.num(P, off));
            else {
                var d = b.sym.def; P = d.type; if (d.op == COPY) { var s = d.src; cut(d, s); append(d, node(ADD, P, s, m.num(P, off))); } else d = node(ADD, P, d, m.num(P, off));
                long old = round; round = 3; r = clean(d, none, true); round = old;
            }
            if (r.instr) r = m.use(r.dst); a.aset = m.piece(a.aset, off, size); r.fl |= 0x80; a.@base = r; long low = 1L << (int)(m.u8(a.p + 0x3c) - 1) | off; m.w8(a.p + 0x3c, log2(low & -low) + 1);
        }
        a.type = T;
    }
    /// <summary>OptIsPositive 1016f2d0</summary>
    static bool positive(Tu a) {
        if (!a.instr) return a.kind == 7 && (a.val & signbit(a)) == 0; Tu x = a.src, y = x.next;
        return a.op switch { CONVERT => whole(x.type) && a.size >= x.size && (x.cls == 2 && x.size < a.size || positive(x)), AND => positive(x) || positive(y), SHR => a.cls == 2 && y.kind == 7 || positive(x), _ => false };
    }
    /// <summary>OptPushCstMask 1016fa40: only the bits of `v` of this operand are wanted; constants lose the others (or get them all set, when that is the smaller number)</summary>
    void push(Tu up, Tu x, long v) {
        while (true) {
            if (v == 0 && !constant(x)) { hoist(x); swap(up, x, m.num(x.type, 0)); again = true; return; }
            switch (x.op) {
                case 0x4f7: { long n = x.val & v; if (below(fix(x.type, v & ~x.val), n)) n = x.val | fix(x.type, ~v); if (n == x.val) return; x.val = n; again = true; return; }
                case NOT: up = x; x = x.src; continue;
                case MUL or AND or OR or XOR: if (x.op == MUL) v = low(v); for (var s = x.src; !s.no; s = s.next) push(x, s, v); return;
                case ADD or SUB: {
                    long k = low(v);
                    for (var s = x.src; !s.no; s = s.next) {
                        push(x, s, k); if (x.src.next.no || !x.src.next.next.no) continue; var t = s.op is SHL or AND ? s.src.next : s; if (t.kind != 7) continue;
                        v |= s.op != SHL ? t.val : t.val < s.size * 8 ? left(1, t.val) : 0; k &= unchecked(-(v & -v));
                    }
                    return;
                }
                case SHL: if (x.src.next.kind != 7) return; v = mask(x) & right(v, x.src.next.val); up = x; x = x.src; continue;
                case SHR: {
                    var a = x.src; if (a.next.kind != 7) return; long k = a.next.val;
                    if (a.op == SHL && a.src.next.kind == 7 && (mask(a) & v) == v) {
                        long j = a.src.next.val; if (j > 0 && k > j && right(v, x.size * 8 - k) != 0) return; a.next.val = k > j ? k - j : 0; a.src.next.val = k >= j ? 0 : j - k; again = true; return;
                    }
                    v = k < x.size * 8 ? left(v, k) : 0; if (x.cls == 1) v |= signbit(x); v = fix(x.type, v); up = x; x = a; continue;
                }
                default: return;
            }
        }
    }
    /// <summary>OptRotatePeep 10170250: `x >> n | x &lt;&lt; bits - n`</summary>
    Tu rotate(Tu up, Tu x, long way) {
        if (x.leaf || x.size > 8 || x.op != OR) return x; long f = way == 0x9f ? SHR : SHL, g = way == 0x9f ? SHL : SHR; Tu a = x.src, b = a.next; if (a.op != f || b.no || b.op != g || !b.next.no) return x;
        Tu v = a.src, c = v.next, s = c.op == ADD ? c : c.op == CONVERT && c.src.op == ADD ? c.src : none, d = b.src.next, n; long sum;
        if (!s.no && s.src.op == NEG && s.src.next.kind == 7 && s.src.next.next.no) { sum = s.src.next.val; n = s.src.src; if (!equal(n, d)) { if (n.op == CONVERT) n = n.src; if (!equal(n, d)) return x; } }
        else { if (c.kind != 7 || d.kind != 7) return x; sum = c.val + d.val; n = d; if (c.val < d.val) { n = c; way ^= 0x9f ^ 0xa0; } }
        if (sum == 0) return x; long T = v.type; if (x.cls != 2 || sum != v.size * 8) { if (v.op != CONVERT) return x; var w = v.src; if (w.cls != 2 || v.size <= w.size || sum != w.size * 8 || up.no || up.size != w.size) return x; T = w.type; }
        if (!equal(v, b.src)) return x; if (((x.type ^ T) & 0x1ffff) != 0) v = lift(v, a);
        var from = s.no ? n == c ? a : b : s.src; if (!s.no && s.src.src != n) lift(s.src.src, s.src); cut(from, n); if (n.size > 4) n = convert(n, none, m.glob(0x103e8200));
        var count = node(ARG, n.type, n); cut(a, v); var what = node(ARG, T, v); bool first = way == 0x9f;                        // _rotl and _rotr by size
        var r = intrinsic((T & 0xfff) switch { 1 => first ? 0x5f7 : 0x5f5, 2 => first ? 0x5f8 : 0x5f6, 8 => first ? 0x32d : 0x32e, _ => way }, T, what.dst, count.dst);
        if (((x.type ^ T) & 0x1ffff) != 0) r = convert(r, none, x.type); again = true; return up.no ? r : swap(up, x, r);
    }
    /// <summary>MakeTmpIntrinsic: a call of a built-in function with a temporary for its result; a tree ends there</summary>
    Tu intrinsic(long number, long type, params Tu[] src) {
        var s = m.temp(type); var r = m.reg(type, s); m.w32(r.p + 0x28, s.p); var x = m.make(0x12, 0x553, type); x.bd = 1; m.w16(x.p + 0x48, number); x.dst = m.use(r); foreach (var a in src) append(x, a); x.line = m.line; s.def = x; state(x, 1); return x;
    }
    /// <summary>OptSimpleQopPeeps 10170a60: `c ? x : x`, `x != 0 ? x : 0`</summary>
    Tu select(Tu x, Tu up) {
        var c = x.src; if (c.op != COMPARE) return none; long cc = m.u8(x.p + 0x3c); Tu p = c.next, q = p.next; if (cc != 2) (p, q) = (q, p);          // p: the value when they differ
        if (same(p, q)) { hoist(x); return give(); }
        if (!whole(x.type) || cc is not (1 or 2)) return none; var v = c.src; if (v.kind == 7 && v.val == 0) v = v.next; else if (v.next.kind != 7 || v.next.val != 0) return none;
        return q.kind == 7 && q.val == 0 && equal(v, p) || p.kind == 7 && p.val == 0 && equal(v, q) ? give() : none;
        Tu give() { cut(x, p); return up.no ? p : swap(up, x, p); }
    }
    /// <summary>OptSingleBitQop 1016f610: `x &amp; 8 ? 2 : 0` moves the bit to its new place</summary>
    Tu onebit(Tu x, Tu up) {
        var c = x.src; long cc = m.u8(x.p + 0x3c); if (!whole(x.type) || c.op != COMPARE || !whole(c.type) || cc is not (1 or 2)) return none; Tu on = c.next, off = on.next; if (cc == 1) (on, off) = (off, on); if (on.kind != 7 || off.kind != 7) return none;
        long to = on.val ^ off.val; if (to != 0 && !power(to)) return none; var v = c.src; if (v.kind == 7 && v.val == 0) v = v.next; else if (v.next.kind != 7 || v.next.val != 0) return none;
        if (v.op != AND) return none; var k = v.src; if (k.kind != 7 || !power(k.val)) k = k.next; if (k.kind != 7 || !power(k.val)) return none; long bit = k.val;
        cut(c, v); if (off.val > on.val) v = node(XOR, v.type, v, m.num(v.type, bit)); long T = like(Math.Max(x.size, c.size), 2); v = convert(v, none, T);
        if (to > bit) v = node(SHL, T, v, m.num(T, log2(to) - log2(bit))); else if (to < bit) v = node(SHR, T, v, m.num(T, log2(bit) - log2(to)));
        v = convert(v, none, x.type); if ((on.val & off.val) != 0) v = node(OR, x.type, v, m.num(x.type, on.val & off.val)); return up.no ? v : swap(up, x, v);
    }
    /// <summary>the rules for comparisons in OptPeeps (100acbb6 ff.)</summary>
    Tu compare(Tu x, Tu up) {
        Tu a = x.src, b = a.next; long cc = cond(up);
        if (cc is 1 or 2 && (a.kind == 7 || b.kind == 7)) { var (k, o) = b.kind == 7 ? (b, a) : (a, b); if (o.op == AND && power(k.val)) foreach (var t in o.srcs()) if (t.kind == 7 && t.val == k.val) { k.val = 0; cond(up, cc ^ 3); break; } }     // (x & 8) == 8  ->  (x & 8) != 0
        var (q, n) = a.op == SELECT ? (a, b) : (b, a); cc = cond(up);
        if (q.op == SELECT && q.src.op == COMPARE && n.kind == 7 && cc is 1 or 2) {                          // (c ? 5 : 7) == 5  ->  c
            Tu c = q.src, on = c.next, off = on.next; bool two = on.kind == 7 && off.kind == 7 && on.val != off.val || off.kind == 4 && on.kind == 7 && on.val == 0 || on.kind == 4 && off.kind == 7 && off.val == 0;
            bool isoff = off.kind == 7 && off.val == n.val, ison = on.kind == 7 && on.val == n.val;
            if (two && (isoff || ison)) {
                long k = m.u8(q.p + 0x3c); if (cc == (isoff ? 1 : 2)) k = m.u8(m.at(CC_INVERSE) + k);
                if (!up.no) { m.defines(c.dst.sym, c); Tu yes = up.src.next, no = yes.next; if (!yes.leaf || !no.leaf || !new Quest(m).able(c, yes, up.type, no, m.u8(m.at(CC_INVERSE) + k), false)) return x; }
                cut(q, c); cond(up, k); x = up.no ? c : swap(up, x, c);
            }
        }
        a = x.src; b = a.next; long D = m.glob(0x103e81f0), F = m.glob(0x103e81fc);
        if (a.type == D && b.kind == 8 && fpm(0x20)) {                                              // (double)f < 1.0  ->  f < 1.0f
            Tu o = inter(a) ? a.sym.def : a, h = x, first = o; while (o.op == PAREN) { h = o; o = o.src; }
            if (o.op == CONVERT && o.src.type == F && single(b)) { for (; first.op == PAREN; first = first.src) first.type = F; lift(o, h); x.type = F; x.src.type = F; again = true; }
        }
        return x;
    }
}
