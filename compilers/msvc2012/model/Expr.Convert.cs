namespace model;

public sealed partial class Expr {
    static bool equiv(long a, long b) => (a & 0x1ffff) == (b & 0x1ffff);
    /// <summary>OptChangeDstType 10170fe0</summary>
    void result(Tu x, long type) => recast(x.dst, type);
    void recast(Tu d, long type) { if (d.type == type) return; retype(d, type); if (d.kind == 1 && !d.sym.def.no) d.phys = d.sym; }
    /// <summary>a node gets another type and a new temporary (SymFree, SymMakeTmpReg, SymSetSyDef)</summary>
    void renew(Tu x, long type) { release(x); var s = m.temp(type); x.type = type; x.dst.sym = s; x.dst.type = type; m.w32(x.dst.p + 0x28, s.p); s.def = x; }

    /// <summary>OptPushShortConvert 1004c6a0: a conversion to a narrower type (or one of the same width) goes from the result to the operands: `(char)(a + b)` is `(char)a + (char)b`, a load reads less</summary>
    Tu pushshort(Tu x, Tu up) {
        Tu a = x.src; long T = x.type, s = x.size, w = a.size; if (w < s || !whole(a.type) || !whole(T)) return x;
        switch (a.kind) {
            case >= 1 and <= 4:
                if (m.T(0xdcd8) != 0 && s < w || a.kind == 1 && !a.phys.no && a.sym.cls == 3 && !a.sym.def.no && w > 8) return x; a = lift(x, up); if (a.type != T) retype(a, T); break;
            case 6: if (m.T(0xdcd8) != 0 && s < w) return x; a = lift(x, up); a.type = T; break;
            case 7 or 8: return fold(x, up);
            case 0xc:
                if (a.op is not (NOT or NEG or ADD or SUB or MUL or SHL or AND or OR or XOR)) return x;
                if (a.op == SHL) {
                    if (s is > 3 and < 8 || w == 8) return x; bool large = w > 8 && s < 9; if (large && (a.src.next.kind != 7 || a.src.next.val >= s * 8)) return x;
                    a = lift(x, up); a.type = T; result(a, T); convert(a.src, a, T); if (large) throw new NotImplementedException("1004c6a0: shift of more than 8 bytes"); break;
                }
                a = lift(x, up); a.type = T; result(a, T); foreach (var o in a.srcs().ToList()) convert(o, a, T); break;
            case 0x10: a = lift(x, up); a.type = T; result(a, T); convert(a.src.next, a, T); convert(a.src.next.next, a, T); break;
            default: return x;
        }
        again = true; return a;
    }
    /// <summary>OptPushShortConvertWayDown 101b07d0</summary>
    Tu waydown(Tu x, Tu up) { x = pushshort(x, up); if (!x.leaf) foreach (var s in x.srcs().ToList()) if (s.op == CONVERT) waydown(s, x); return x; }

    /// <summary>OptPushLengthConvert 10170d30 (the third round): a widening goes to the operands, for sums only inside an address and when the narrow sum may not overflow</summary>
    Tu widen(Tu x, Tu up, bool addr) {
        if (x.op != CONVERT) return x; Tu a = x.src; long T = x.type, s = x.size; if (s <= a.size || !whole(a.type) || !whole(T) || s > 8) return x;
        switch (a.op) {
            case NEG or ADD or SUB or MUL: if (!addr || a.cls != 1 || x.cls != 1 || a.size != 4 || loose(a)) return x; break;
            case AND or OR or XOR: break;
            case SHR: if (a.cls == 1 && x.cls == 2) return x; break;
            case SELECT: if (a.src.next.kind != 7 || a.src.next.next.kind != 7) return x; break;
            default: return x;
        }
        if (s == 2) return x; long W = like(s, a.cls); a = lift(x, up); a.type = W; result(a, W); var r = equiv(W, T) ? a : convert(a, up, T);
        foreach (var o in a.srcs().ToList()) if (a.op != SELECT || o != a.src) convert(o, a, W); again = true; return r;
    }
    /// <summary>OptCleanupHelper 10170ba0: the third round for an operand and everything below it</summary>
    Tu clean(Tu x, Tu up, bool addr) {
        x = widen(x, up, addr); if (!x.leaf) { bool sub = addr && x.op is CONVERT or NEG or ADD or SUB or MUL; if (!addr) sub = false; foreach (var s in x.srcs().ToList()) if (!s.leaf) clean(s, x, sub); }
        if (x.op == ADD) x = allnegative(x, up); else if (x.op == SHR && x.src.op == AND) distribute(ref x, AND, up);
        x = peeps(x, up); return fold(x, up);
    }
    /// <summary>FactUnary 10170f70: -a + -b is -(a + b)</summary>
    Tu allnegative(Tu x, Tu up) { if (x.srcs().Any(s => s.op != NEG)) return x; foreach (var s in x.srcs().ToList()) lift(s, x); x = negate(x, up); again = true; return peeps(x, up); }

    /// <summary>OptPopLengthConvert 1004bbf0 (the second round): `(int)a &amp; (int)b` is `(int)(a &amp; b)`. Nothing: no rule; the node itself: look at it again</summary>
    Tu poplength(Tu x, Tu c, Tu up) {
        long F = c.src.type, f = F & 0xfff, k = F >> 12 & 0x1f; if (f > x.size || !whole(F) || !whole(x.type)) return none;
        switch (x.op) {
            case AND or OR or XOR: return pair(x, c, F, up);
            case SHR: {
                if ((k == 1) != (x.cls == 1) && !(k == 2 && f != x.size) || c != x.src) return none; var n = x.src.next;
                if (x.size > 4) { if (n.kind != 7) return none; if (n.val >= f * 8 && k == 2) { hoist(c.src); swap(c, c.src, m.num(F, 0)); return none; } if (n.val >= 32) return none; }
                convert(n, x, F); return popped(x, c, F, up);
            }
            case COMPARE: {
                if (up.no && user.no) return none; if (cond(up) is not (1 or 2) && (f < x.size && x.cls == 2 && k == 1 || f == x.size)) return none;
                var a = x.src; if (a.op == CONVERT && a.next.op == CONVERT) { var o = a == c ? a.next : a; if ((k == 1) != (o.src.cls == 1) && (k == 2 || f <= o.src.size)) return none; }
                var r = pair(x, c, F, up); if (r.no) return none; if (r != x) lift(r, up); return x;
            }
        }
        return none;
    }
    /// <summary>OptTryBinPopCvt 1004beb0: a second operand that fits the narrower type</summary>
    Tu pair(Tu x, Tu c, long F, Tu up) {
        for (var s = x.src; !s.no; s = s.next) {
            if (s == c) continue; var o = s;
            if (s.kind != 7) {
                if (s.op != CONVERT || less(F, s.src.type) || (F >> 12 & 0x1f) == 1 != (s.src.cls == 1)) continue;
                if (equiv(s.src.type, F)) o = lift(s, x); else { renew(s, F); o = waydown(s, x); }
            } else {
                long G = F; if (x.op == AND && x.cls == 1 && fix(F, s.val) != s.val) G = like(F, 2); if (fix(G, s.val) != s.val) continue; s.type = F = G;
            }
            if (x.src.next.next.no) return popped(x, c, F, up); cut(x, o); cut(x, c); var t = node(x.op, x.type, o, c); append(x, t); popped(t, c, F, x); return x;
        }
        return none;
    }
    /// <summary>OptPopCvt 1004c100</summary>
    Tu popped(Tu x, Tu c, long F, Tu up) {
        long T = x.type; if (equiv(F, c.src.type)) lift(c, x); else { renew(c, F); waydown(c, x); }
        x.type = F; if (x.op != COMPARE) result(x, F); var r = convert(x, up, T); again = true; return r;
    }

    /// <summary>OptPopFloatConvert 101ddb30: an operation that is calculated in double only because its operands were widened is calculated in float, and its result is widened (not under /fp:precise). What takes the node's place comes back, or nothing</summary>
    Tu floatpop(Tu x, Tu c, Tu up) {
        long F = m.glob(0x103e81fc); void whole(Tu o) { o.type = F; o.dst.type = F; o.dst.sym.type = F; o.dst.sym.size = F & 0xfff; }                          // OptRetypeOp 101de1a0
        switch (x.op) {
            case CONVERT: { if (x.type != F) return none; var a = c.src; instead(up, x, a); c.src = none; x.src = none; return a; }                                            // (float)(double)f is f
            case NEG: { whole(x); instead(up, x, c); var a = c.src; c.src = x; x.src = a; return c; }
            case ADD or SUB or MUL or DIV: {
                if (wide || !x.src.next.next.no) return none; bool one = x.src == c; Tu o = one ? c.next : x.src, f = o;
                if (o.op == CONVERT) { if (o.src.type != F) return none; whole(x); instead(up, x, c); f = o.src; o.src = none; }
                else { if (o.kind != 8 || x.op == DIV && !one || !single(o)) return none; whole(x); instead(up, x, c); }
                var a = c.src; c.src = x; if (one) { x.src = a; a.next = f; } else { x.src = f; f.next = a; } return c;                                    // the conversion c changes places with the operation: x(c(a), ..) becomes c(x(a, ..))
            }
            case COMPARE: {
                Tu o = x.src == c ? c.next : x.src;
                if (o.op == CONVERT) { if (o.src.type != F) return none; x.type = F; strip(c); strip(o); return x; }
                if (o.kind != 8 || !single(o)) return none; x.type = F; strip(c); return x;
                void strip(Tu v) { var l = before(x, v); cut(x, v); var a = v.src; v.src = none; if (l.no) { a.next = x.src; x.src = a; } else behind(x, l, a); }                 // OptRemoveCvt 101de0e0
            }
        }
        return none;
        // OptPopOpr 101ddd50. An operand that comes to the front is linked in as it is, without the copy UseLeaf makes: behind OptPopParenConvert it is the target of the parentheses too, which then
        // seem to have two targets; for the comparison of trees two such parentheses are different, so `4.0 * f - 4.0 * f` is not 0.0
        void instead(Tu v, Tu old, Tu neu) { if (v.no) return; var l = before(v, old); cut(v, old); if (l.no) { neu.next = v.src; v.src = neu; } else behind(v, l, neu); }
    }
    /// <summary>OptBitfieldStores 10170680: `m = m &amp; ~0xff00 | v &lt;&lt; 8` stores one byte</summary>
    void bitfield(Tu x, ref Tu target) {
        if (!place(target)) return; Tu s = x.src, load, k, v = none, hold = s; long used = 0;
        if (s.op == AND) { load = s.src; k = load.next; if (!k.next.no) return; }
        else {
            if (s.op != OR) return; var a = s.src; v = a.next; if (v.no || !v.next.no || a.op != AND) return; load = a.src; k = load.next; if (k.no || !k.next.no) return; while (v.op == COPY) { hold = v; v = v.src; }
            used = v.kind == 7 ? v.val : v.op == AND && v.src.next.kind == 7 ? v.src.next.val : v.op == SHL && v.src.next.kind == 7 && v.src.op == AND && v.src.src.next.kind == 7 ? left(v.src.src.next.val, v.src.next.val) : -1;
        }
        if (!equal(target, load) || k.kind != 7 || (k.val & used) != 0) return; long size = 0, off = 0;
        foreach (long w in (long[])[1, 2, 4]) { for (off = 0; off < load.size; off += w) if (fix(k.type, ~((1L << (int)(w * 8)) - 1 << (int)(off * 8))) == k.val) { size = w; break; } if (size != 0) break; }
        if (size == 0) return;
        if (v.no) v = m.num(x.type, 0);
        else {
            if (v.kind == 7) v.val = fix(v.type, v.val >> (int)(off * 8)); else if (off != 0) { if (v.op != SHL || v.src.next.kind != 7 || v.src.next.val != off * 8) return; hold = v; v = v.src; }
            cut(hold, v);
        }
        swap(x, s, v); move(target, size, off); long T = like(size, x.cls); x.type = T; result(x, T); convert(x.src, x, T);
    }
}
