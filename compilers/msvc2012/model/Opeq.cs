namespace model;

/// <summary>Opeq 1004dde0: `v = v + x`, where v is a variable or a place in memory, becomes one operation in place. The own value is looked for in the whole sum (product, and, or) in front of the assignment and replaced there by the
/// constant that changes nothing; the sum without it is simplified again and becomes the second operand</summary>
public static class Opeq {
    public static void run(Mem m) {
        for (var x = m.first; !x.no;) { var nx = x.next; m.line = x.line; if (x.op is 0x510 or 0x511 && !Assign.temp(x.dst)) new Assign(m, x).go(); x = nx; }
    }
}

/// <summary>one assignment `V = source`</summary>
public sealed class Assign(Mem m, Tu C) {
    const long COPY = 0x510, COPYV = 0x511, NEG = 0x516, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, SHL = 0x530, AND = 0x531, OR = 0x532, XOR = 0x533, DIV = 0x534, SHR = 0x537;
    /// <summary>a temporary with one definition</summary>
    public static bool temp(Tu a) => a.kind == 1 && !a.phys.no && a.sym.cls == 3 && !a.sym.def.no;
    readonly Expr E = new(m) { mode = m.T(0xf6f4) };
    /// <summary>is the operand the place that is assigned to?</summary>
    bool own(Tu a) => Leaves.compatible(m, C.type, a.type) && C.dst.cmp(a) == 0;
    long wanted; Tu node = m.tu(0), spot = m.tu(0); bool sum;

    /// <summary>opeq_tuple 1004de80</summary>
    public void go() {
        while (true) {
            if (C.cls == 5 && C.dst.kind != 1) return;                                                                    // real numbers are never calculated in memory
            Tu d; if (temp(C.src)) d = C.src.sym.def; else { d = C.prev; if (C.src.kind is not (1 or 2) || !d.instr || d.dst.no || d.dst.kind is not (1 or 2) || d.dst.sym != C.src.sym) return; }
            switch (d.op) {
                case ADD or MUL or AND or OR: wanted = d.op; break;
                case SUB: wanted = ADD; break;
                case XOR when own(d.src.next): inPlace(d, d.src.next, d.src); return;
                case XOR or SHL or SHR: if (Leaves.compatible(m, C.type, d.src.type) && (d.op != SHR || C.type == d.src.type) && C.dst.cmp(d.src) == 0) { inPlace(d, d.src, d.src.next); return; } wanted = 0; break;
                default: return;
            }
            if (wanted != 0 && find(d, false)) { update(d); return; }
            if (!load(d)) return;
        }
    }
    /// <summary>deep_opeq 1004e1d0: the own value in a chain of the wanted operation; the subtrahend of a difference does not count. Real numbers only on the first level</summary>
    bool find(Tu x, bool plus) {
        if (x.leaf) { if (!temp(x)) return false; x = x.sym.def; if (x.src.no || x.src.next.no) return false; }
        if (x.op == ADD) plus = true; if (x.op != wanted && !(x.op == SUB && wanted == ADD)) return false;
        Tu a = x.src, b = a.next;
        if (x.op is not (SUB or DIV) && own(b)) spot = b; else if (own(a)) spot = a;
        else return !(x.cls == 5 && !E.fpm(1)) && (find(a, plus) || x.op is not (SUB or DIV) && find(b, plus));
        node = x; sum = plus; return true;
    }
    /// <summary>the found value goes out of the sum, the assignment becomes `V = V op rest`</summary>
    void update(Tu d) {
        Tu V = C.dst, rest = C.src;
        if (!temp(rest)) {                                                                                                // the sum itself went into a variable that lives on: it gets its value behind the assignment
            var o = d.dst; var s = m.temp(o.type); rest = m.reg(o.type, s); rest.phys = s; var v = m.copy(V); retype(v, d.type);
            var c = m.ins(COPY, d.type, o, m.tu(0), v); c.after(C); m.swapDst(d, o, rest); rest = d.dst; m.volatilize(c); m.defines(s, d);
        }
        var b = m.ins(d.op, C.type, V, C, V, rest); if (Mem.readsVolatile(V)) m.volatilize(b); b.line = C.line; C.remove();
        if (d.op == SUB || sum) b.op = ADD;
        if (node.cls == 5 && node.op == ADD && !E.fpm(3)) node.op = MUL;                                                   // x + 0.0 is not x, x * 1.0 is
        m.swapSrc(node, spot, neutral(node)); simplify(b);
    }
    /// <summary>nop_const 1004cef0, nop_val 1004cf50: the constant that changes nothing</summary>
    Tu neutral(Tu x) => x.cls is >= 1 and <= 4 ? m.num(x.type, x.op switch { MUL => 1, AND => -1, _ => 0 }) : E.constantAt(x.type, x.op == MUL ? Expr.ONE : Expr.ZERO);
    /// <summary>opeq_optimize 1004cfb0: the rest of the sum is optimized as an expression; `+ -x` and `+ (0 - x)` become `- x`</summary>
    void simplify(Tu b) {
        var y = b.src.next; if (y.kind is not (1 or 2) || y.sym.def.no) return; var r = E.whole(y.sym.def);
        if (r.op == COPY && Leaves.compatible(m, y.type, r.type)) { m.swapSrc(b, y, r.src); r.remove(); return; }
        if (b.op != ADD || !Leaves.compatible(m, y.type, r.type)) return;
        Tu z; if (r.op == NEG) z = r.src; else if (r.op == SUB && (r.src.kind == 7 && r.src.val == 0 || r.src.kind == 8 && E.equals(r.src, Expr.ZERO))) z = r.src.next; else return;
        m.swapSrc(b, y, z); r.remove(); b.op = SUB;
    }
    /// <summary>opeq_xform 101ac3d0: shifts and exclusive or</summary>
    void inPlace(Tu d, Tu a, Tu b) {
        if (!temp(C.src)) m.ins(COPY, d.type, d.dst, m.tu(0), C.dst).after(C);
        var x = m.ins(d.op, C.type, C.dst, C, a, b); if (x.srcs().Concat(x.dsts()).Any(o => o.isvolatile)) m.volatilize(x); x.line = C.line; C.remove(); d.remove();
    }
    /// <summary>opeq_tryToCreateOpeq 1019b5d0: the own value was loaded into a temporary right in front of the operation; the operation takes it from its place</summary>
    bool load(Tu d) {
        var a = d.src; if (!temp(a)) { a = a.next; if (a.no || !temp(a)) return false; }
        var t = a.sym.def; if (d.prev != t || t.op is not (COPY or COPYV)) return false; var s = t.src;
        if (s.kind is 1 or 2 && s.sym.cls == 3 || C.dst.cmp(s) != 0 || s.kind is 5 or 6 && s.isvolatile && C.prev != d) return false;
        m.swapSrc(d, a, s); t.remove(); return true;
    }
    void retype(Tu a, long type) { if (a.type != type) E.retype(a, type); }
}
