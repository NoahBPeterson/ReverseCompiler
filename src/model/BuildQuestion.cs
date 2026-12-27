namespace model;

/// <summary>MscBuildQuestion 1004e330: an `if` around one assignment, two assignments to one place or two returned values become one value without jumps (`t = c ? a : b`). A question that is an absolute value becomes the intrinsic</summary>
public static class MscBuildQuestion {
    const long COPY = 0x510, RETURN = 0x528, INVERSE = 0x100025a4;
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    public static void run(Mem m) {
        if (m.T(0x1073c) == 2) throw new NotImplementedException("PogoBiasedBranch"); if (m.u8(m.tls + 0xf5d5) != 0) throw new NotImplementedException("MscBuildQuestion: called by the vectorizer");
        bool again = (m.u32(m.T(0x850) + 0x398) & 0x1000) == 0 || !m.list().Any(x => x.instr && x.kind == 0xe && !x.dst.no && x.dst.kind != 0xb);
        for (var x = m.first; !x.no; x = x.next) {
            if (x.kind == 0x11 && !always(x) && (x.bd & 8) == 0) x = build(m, x, again);
            if (x.kind == 0x10) x = absolute(m, x);
        }
    }
    /// <summary>a jump without a condition</summary>
    static bool always(Tu x) => x.kind == 0x11 && x.m.u32(x.p + 0x3c) == 0 && x.op != 0x54d && x.op is < 0x5bc or > 0x71c or 0x627 or 0x63f or 0x6ae or 0x6af;
    /// <summary>MscQuestionSkipDuringWalk 1004e6c0: only blocks and marks may stand between the parts</summary>
    static bool skip(Tu x) => x.kind is 0x19 or 0x16;
    static Tu back(Tu x) { do x = x.prev; while (skip(x)); return x; }
    static Tu on(Tu x) { do x = x.next; while (skip(x)); return x; }
    /// <summary>MscUnsafeQuestionArmLeaf 10113340: a value that must not be taken before the condition is known, volatile or a load that may fail (mark +0x3d bit 0: it cannot)</summary>
    static bool risky(Tu a) {
        var m = a.m; if (m.T(0x123f4) != 0) throw new NotImplementedException("MscUnsafeQuestionArmLeaf: managed code"); if (a.kind > 6) return false;
        if (a.kind >= 5) return (a.fl & 0x2100) != 0 || !a.@base.no && (a.@base.fl & 0x2100) != 0 || !a.index.no && (a.index.fl & 0x2100) != 0 || (m.u8(a.p + 0x3d) & 1) == 0;
        return m.T(0xdce0) != 0 && a.kind is 1 or 2 && m.u32(a.sym.@base.p + 4) != 0 && a.sym.cls == 4 || (a.fl & 0x100) != 0;
    }

    /// <summary>`lhs` gets `a` or `b`; `by`, `twin`: the instructions that do it now, `twin` only with two arms; `end`: what the parts reach to; `gone`, `stay`: the jumps behind the first and the second arm</summary>
    internal sealed record Asked(Tu lhs, Tu a, Tu b, Tu by, Tu twin, Tu end, Tu gone, Tu stay);
    /// <summary>MscQuestionCanBuild 1004e420</summary>
    internal static Asked? can(Mem m, Tu x) {
        Tu none = m.tu(0), L = x.label(); if ((x.bd & 8) != 0 || L.no || x.src.next.no || x.src.next.sym.def != x.prev) return null;
        Tu p = back(L), lhs, a, b, by, twin = none, end, gone = none, stay = none;
        if (always(p)) {                                                                                        // if (c) v = a; else v = b;  or  if (c) return a; return b;
            for (long r = m.u32(L.p + 0x30); r != 0; r = m.u32(r + 4)) if (m.u32(r + 0x10) != x.p) return null;
            Tu A = back(p), B = on(L), E = p.label(); if (A.op is not (COPY or RETURN) || back(A) != x || B.op != A.op) return null;
            lhs = A.op == COPY ? A.dst : none; if (!lhs.no && lhs.cmp(B.dst) != 0) return null; a = A.src; b = B.src; by = A; twin = B; gone = p; end = on(B);
            if (end != E) { if (!always(end) || end.label() != E) return null; stay = end; }
        } else {                                                                                                // if (c) v = a;
            if (p.op != COPY) return null; lhs = b = p.dst; a = p.src; by = p; end = L;
            if (lhs.kind is 1 or 2 or 3) { if ((lhs.sym.bb & 0x80) != 0) return null; if ((m.u32(m.T(0x850) + 0x398) & 0x4000) != 0 && lhs.sym.cls == 7) throw new NotImplementedException("MscAvoidGlobalRefetchingSym 101a7d20"); }
            if (back(p) != x) return null;
        }
        return risky(a) || risky(b) ? null : new(lhs, a, b, by, twin, end, gone, stay);
    }
    /// <summary>BuildQuestion 101815b0. What the walk goes on from comes back</summary>
    static Tu build(Mem m, Tu x, bool again) {
        if (can(m, x) is not var (lhs, a, b, _, _, end, gone, stay)) return x; Tu none = m.tu(0);
        if (a.type != b.type) new Expr(m).retype(b, a.type); m.line = x.line;
        long T = a.type, cc = x.cc & 0x1f; if (!new Quest(m).able(x.src.next.sym.def, a, T, b, cc, again)) return x;
        b = m.copy(b); b.fl &= ~0x2000L; var q = m.tmp(0x552, T, x, x.src.next, a, b); q.kind = 0x10; m.w8(q.p + 0x3c, m.u8(m.at(INVERSE) + cc)); m.w8(q.p + 0x3d, x.cc >> 5 & 1);
        if (!lhs.no) { var u = m.ins(COPY, T, lhs, none, q.dst); u.after(q); if (Mem.readsVolatile(lhs)) m.volatilize(u); }
        else { var u = m.make(0xf, RETURN, T); u.bd = 1; u.src = m.use(q.dst); u.line = m.line; u.after(q); }
        m.hit(gone.no ? "question: one arm" : lhs.no ? "question: two returns" : "question: two arms"); clear(m, x, end, gone, stay);
        if (again && q.prev == q.src.sym.def) return new Expr(m).whole(root(q)); return q;
    }
    /// <summary>MscQuestionRemoveBranch 10181760: the jumps go, and everything between them but blocks and labels. Marks and labels the source names move in front (TransferAnnotationsInRange 101817d0)</summary>
    internal static void clear(Mem m, Tu x, Tu end, Tu gone, Tu stay) {
        var from = x.next; for (var t = from; t != end;) { var nx = t.next; if (named(t)) { t.remove(); t.before(x); } t = nx; }
        x.unhook(); x.remove(); if (!gone.no) { gone.unhook(); gone.remove(); }
        var stop = end.next; for (var t = from; t != stop;) { var nx = t.next; if (t.kind is not (0x19 or 0x1a) && t != stay) t.remove(); t = nx; }
        bool named(Tu t) => (t.kind == 0x1a ? m.u32(t.p + 0x2c) : t.kind == 0x16 && t.op == 0x59e ? m.u32(t.p + 0x28) : 0) is var s && s != 0 && m.u8(s + 0x35) == 'Z';
    }
    /// <summary>FindTreeRoot 10181840</summary>
    static Tu root(Tu x) { while (!x.dst.no && x.dst.next.no && made(x.dst) && x.user() is { no: false } u) x = u; return x; }

    /// <summary>MscQuestionToIntrinsic 1018ece0, the writing half of MscQuestionToAbs 1018ed30: `x &lt; 0 ? -x : x` is abs, the other way round it is -abs</summary>
    public static Tu absolute(Mem m, Tu q) {
        if (m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0) return q;
        Tu c = q.src.sym.def, a = q.src.next, b = a.next; long cc = m.u8(q.p + 0x3c); var v = new Quest(m).abs(c, a, b, cc); if (v.no) return q;
        Tu l = c.src, r = l.next, d = q.dst; bool second = l.kind != 7 && (r.kind == 7 || l.kind != 8), minus = v == (cc is 4 or 6 != second ? a : b); long T = v.type;
        long number = T switch { 0x1002 or 0x2002 => 0xe, 0x1004 or 0x2004 => 0xf, 0x1008 or 0x2008 => 0x32f, < 0x2003 => 0xd, 0x5004 => 0x10, _ => 0x11 };
        q.drop(d); d.fl &= ~0x40L; q.drop(v); v.fl &= ~0x40L; var s = m.tmp(0x50d, T, q, v); var x = m.make(0x12, 0x553, T); x.bd = 1; m.w16(x.p + 0x48, number); x.src = m.use(s.dst); x.line = m.line; x.before(q);
        if (!minus) x.dst = m.use(d);
        else { var t = m.temp(T); var o = m.reg(T, t); m.w32(o.p + 0x28, t.p); x.dst = m.use(o); t.def = x; x = m.ins(0x516, T, d, q, x.dst); }
        m.defines(x.dst.sym, x); m.hit(minus ? "question: minus the absolute value" : "question: the absolute value"); foreach (var t in q.tree().ToList()) t.remove(); return x;
    }
}
