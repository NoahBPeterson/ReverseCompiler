namespace model;

/// <summary>OptFuncExpr 100a74b0 as a pass of its own</summary>
public static class OptFuncExpr {
    public static void run(Mem m) => new Expr(m) { mode = m.arg[1] }.all();
}

public sealed partial class Expr {
    /// <summary>TLS+0xf5b4: expressions are rebuilt at all; TLS+0xf6f0: what a tree may contain is not restricted</summary>
    bool trees => m.u8(m.tls + 0xf5b4) != 0;
    bool free => m.u8(m.tls + 0xf6f0) != 0;
    /// <summary>TLS+0xf6e4: what stands behind the root in the list; the tree is written back in front of it</summary>
    Tu place0 = m.tu(0);

    static readonly bool trace = Environment.GetEnvironmentVariable("PV_TRACE") == "1";
    /// <summary>an expression as text, for looking at single functions (PV_TRACE=1)</summary>
    public static List<string>? steps;
    /// <summary>every expression as it leaves the sort (FactCanonSort called by OptPureExpr or OptTree), with the keys: Prove compares them with the compiler's own (PV_STEPS=1)</summary>
    void sorted(Tu x) { sort(x); steps?.Add(show(x, true)); }
    public static string show(Tu a, bool keys = false) {
        if (a.no) return "-"; string ty = $":{a.size}/{a.cls}"; if (a.instr) return $"{a.op:x}{(a.kind == 0x12 ? $"<{a.m.u16(a.p + 0x48):x} {a.m.glob(0x102e7678 + 24 * a.m.u16(a.p + 0x48)):x}>" : "")}{ty}({string.Join(", ", a.srcs().Select(o => show(o, keys) + (keys ? "@" + (o.m.u32(o.p + 0x18) >> 16).ToString("x") + "." + (o.m.u32(o.p + 0x18) & 0xffff).ToString("x") : "")))})";
        return a.kind switch { 1 or 2 => (a.kind == 2 ? "g" : "") + "t" + a.sym.id + ty + (inter(a) ? "=" + show(a.sym.def, keys) : ""), 3 => "&" + a.sym.id, 7 => "#" + a.val + ty, 8 => "#f", 5 or 6 => "[" + show(a.@base, keys) + "+" + show(a.index, keys) + "*" + a.scale + "+" + a.disp + "]" + ty, _ => "k" + a.kind };
    }
    void say(string what, Tu x) { if (trace) Console.Error.WriteLine($"{what,-10} {show(x)}"); }

    /// <summary>OptFuncExpr 100a74b0: every instruction whose result does not go into a temporary is the root of an expression</summary>
    public void all() {
        foreach (var x in m.list()) { m.w32(x.p + 0x14, 0); if (!x.instr) continue; foreach (var a in x.srcs()) m.w32(a.p + 0x14, 0); foreach (var a in x.dsts()) m.w32(a.p + 0x14, 0); }
        for (var x = m.first.next; !x.no && x != m.last;) {
            var nx = x.next; m.line = x.line;
            if (x.op == PAREN && !(inter(x.dst) && inter(x.src) && x.user().op != ARG)) { if (trees && !inter(x.dst)) whole(x); unwrap(x); }          // parentheses stay only inside an expression
            else if (trees) switch (x.kind) {
                    case 0xf or 0x11 or 0x13: whole(x); break;
                    case >= 0x15 and <= 0x1b: break;
                    default: if (x.kind == 0x12 && fpm(0x1f)) demote(x); if (x.dst.no || !inter(x.dst)) whole(x); break;
                }
            x = nx;
        }
    }
    /// <summary>SduRemoveTuple 10184a00: an instruction that only hands its operand on goes away</summary>
    void unwrap(Tu x) {
        Tu a = x.src, d = x.dst;
        if (inter(a)) { var o = a.sym.def; if (d.no) { m.hit("hands on: nobody wants it"); m.unused(a); x.remove(); return; } x.dst = none; d.fl &= ~0x40L; o.replaceDst(o.dst, d); if (inter(d)) m.defines(o.dst.sym, o); }
        else if (!d.no) {
            x.src = none; x.dst = none; a.fl &= ~0x40L; d.fl &= ~0x40L; a.next = none; d.next = none;
            if (!inter(d)) { if (x.cls is 6 or 7) m.hit("hands on: a structure"); if (x.cls is 6 or 7) m.ins(0x525, x.type, d, x, a, m.num(m.glob(0x103f336c), x.size)); else m.ins(COPY, x.type, d, x, a); }
            else {
                x.dst = d; var u = x.user(out var by); x.dst = none; if (by.no) throw new InvalidOperationException("SduRemoveTuple: nobody reads it"); var mem = none;
                if ((by.fl & 0x80) != 0) foreach (var o in u.srcs().Concat(u.dsts())) if (o.kind is 5 or 6 && (o.@base == by || o.index == by)) { mem = o; break; }
                if (mem.no || a.kind != 3) { if (!mem.no) m.hit("hands on: into a memory operand"); u.replace(by, a); }
                else {                                                                                     // [&v + d] is v itself
                    a.kind = 2; a.sym = m.part(a.sym, 0, mem.type, 0); a.type = mem.type; if (mem.disp != 0) a.sym = m.part(a.sym, mem.disp, a.sym.type, a.sym.size);
                    if (u.srcs().Any(o => o == mem)) u.replace(mem, a); else u.replaceDst(mem, a);
                }
            }
        }
        x.remove();
    }
    /// <summary>OptEliminateFloatIntrinCvts 101dd6a0, OptDemotedIntrinsicNum 101dd5d0: `(float)sin((double)f)` is `sinf(f)`, without the exact model only</summary>
    public void demote(Tu x) {
        long F = m.glob(0x103e81fc), to = m.u16(x.p + 0x48) switch { 0x11 => 0x10, 0x18 => 0x17, 0x5d => 0xe6, 0x61 => 0x60, 0x65 => 0x64, 0x69 => 0x68, 0x6b => 0x6a, 0x6f => 0x6e, 0x73 => 0x72, 0x7f => 0x7e, 0x81 => 0x80, 0x83 => 0x82, 0x85 => 0x84, 0x87 => 0x86, 0x89 => 0x88, 0x8b => 0x8a, 0xae => 0x150, 0xc3 => 0xe7, 0xc4 => 0xe8, _ => 0 };
        if (to == 0) return; var A = x.srcs().ToList(); foreach (var a in A) { var v = a.sym.def.src; if (!inter(v) || v.sym.def.op != CONVERT || v.sym.def.src.type != F) return; }
        var t = x.dst; if (t.no || !inter(t)) return; var u = x.user(out var by); if (u.op != CONVERT || u.type != F) return;
        whole(t); by.type = F; u.op = COPY; x.type = F; m.w16(x.p + 0x48, to);
        foreach (var a in A) { var p = a.sym.def; var c = p.src.sym.def; swap(p, p.src, m.use(c.src)); unlink(c); p.type = p.dst.type = F; whole(a); }
        void whole(Tu o) { o.type = F; o.sym.type = F; o.sym.size = 4; }
    }
    /// <summary>OptExpr 100a76a0: one expression; its new root comes back</summary>
    public Tu whole(Tu x) {
        user = none; bool addr = false; var r = x; if (x.kind == 0x11 && (x.cc != 0 || x.op == 0x54d) && !x.src.next.no && inter(x.src.next)) r = x.src.next.sym.def; wide = r.cls == 5 && r.size > 7; r = x;
        switch (x.op) {
            case 0x528: { var a = x.src; if (a.kind == 6) { a = a.@base; addr = true; } if (a.no || !inter(a)) return x; r = a.sym.def; user = x; break; }
            case 0x546: r = x.src.next.sym.def; user = x; break;
            case 0x58d: { var t = m.tu(m.u32(x.p + 0x3c)); if (!t.no) { while (!t.next.no) t = t.next; while (!t.no && !(t.instr && t.op == 0x58e)) t = t.prev; x = t; } if (inter(x.src)) whole(x.src.sym.def); return x; }
        }
        if (r.src.no) return r; place0 = r.next; r = inner(r, addr); weigh(r); r = rebuild(r);
        if (r.leaf) { var d = r.sym.def; d.user(out var by); by.phys = r.phys; return d; }            // the conversion at the root is gone: what it converted writes the result itself
        return r;
    }
    /// <summary>may the instruction be a part of a tree (the test at the start of OptExpr, OptExpr2 and OptEndOfPureExpr)?</summary>
    bool clear(Tu x) {
        if (x.kind is >= 0xd and <= 0xf or >= 0x11 and <= 0x14) return false; if (x.op == COPY && x.cls is 6 or 7 || x.op is > 0 and < 0x4f5 || effect(x)) return false;
        var d = x.dst; if (d.kind == 1 && !d.phys.no && d.sym.cls == 3 && !d.sym.def.no && (d.phys.@base != d.sym.@base || d.phys.off != d.sym.off)) return false;
        return free || x.cls is 6 or 7 || !d.next.no || mode != 0 || !x.srcs().Any(a => inter(a) && a.sym.off != 0);
    }
    /// <summary>OptExpr2 100b92d0: a root inside an expression; what stands there afterwards comes back</summary>
    Tu inner(Tu x, bool addr) {
        if (!clear(x)) {
            state(x, 1); unlink(x); foreach (var a in x.srcs().ToList()) if (inter(a)) inner(a.sym.def, (a.fl & 0x80) != 0); detach(x); return x;
        }
        state(x, 2); below(x); unlink(x); detach(x);
        foreach (var d in x.dsts()) if (d.kind is 5 or 6 && !d.@base.no && inter(d.@base)) { var r = inner(d.@base.sym.def, true); if (r.op is COPY or 0x512) { var z = zap(d, none); if (z != d) x.replaceDst(d, z); } }
        x = grow(x, addr);
        if (x.op == PAREN && x.type == m.glob(0x103e81f0) && m.T(0x123f4) == 0 && x.src.op == CONVERT && x.src.src.type == m.glob(0x103e81fc)) {             // OptPopParenConvert 101a86d0: ((double)f) is (double)(f)
            Tu c = x.src, d = x.dst, t = c.dst; long F = m.glob(0x103e81fc); x.type = F; x.dst = t; c.dst = d; t.sym.def = x; d.sym.def = c; t.type = F; t.sym.type = F; t.sym.size = 4; var a = c.src; c.src = t; x.src = a; return c;
        }
        return x;
    }
    /// <summary>the operands of a node that belongs to a tree</summary>
    void below(Tu x) {
        foreach (var a in x.srcs().ToList()) {
            if ((a.fl & 0x80) != 0 && a.leaf) continue;
            if (inter(a)) { if (ends(a.sym.def, a)) inner(a.sym.def, (a.fl & 0x80) != 0); else { var d = a.sym.def; state(d, 2); below(d); unlink(d); detach(d); } }
            else if (a.kind is 5 or 6) { if (!a.index.no && inter(a.index)) inner(a.index.sym.def, true); if (!a.@base.no && inter(a.@base)) inner(a.@base.sym.def, true); }
        }
    }
    /// <summary>OptEndOfPureExpr 100b9590: is this instruction the root of a tree of its own, for the operand that reads it?</summary>
    bool ends(Tu d, Tu use) {
        if (!clear(d)) { state(d, 1); return true; } state(d, 2); var t = d.dst;
        if (free || d.cls is 6 or 7 || !t.next.no || inter(t) && t.sym.@base != t.sym && (use.no || t.size < use.size)) return true; return d.op is 0x50f or PAREN or 0x51c or 0x51d or 0x553;
    }
    /// <summary>is the def of this operand taken into the tree (OptBuildTree)?</summary>
    bool inside(Tu d, Tu use) => state(d) == 2 && !ends(d, use);
    /// <summary>out of the list, without a trace</summary>
    static void unlink(Tu x) { var p = x.prev; var n = x.next; if (!p.no) p.next = n; if (!n.no) n.prev = p; x.next = x.m.tu(0); x.prev = x.m.tu(0); }
    /// <summary>DetachInstrMemRefRegs: the registers of memory operands leave the list of sources</summary>
    void detach(Tu x) { foreach (var a in x.srcs().ToList()) if (a.leaf && (a.fl & 0x80) != 0) { long f = a.fl; cut(x, a); a.fl = f; } }

    /// <summary>OptBuildTree 100b8db0: the instructions that make the operands take the operands' places</summary>
    Tu build(Tu x) {
        if (x.cls == 2 && x.op is ADD or SUB or MUL && x.cls == 2) loose(x, true); var L = x.srcs().ToList(); x.src = none; bool minus = false;
        foreach (var a in L) {
            a.fl &= ~0x40L; a.next = none; var c = a;
            if (inter(a) && inside(a.sym.def, a)) {
                c = build(a.sym.def);
                if ((x.op == CONVERT ? !equiv(a.type, c.type) : x.type != c.type) && c.op != COMPARE) { if (a.size < c.size && x.op == CONVERT && a.size < x.size) loose(c, true); c = convert(c, none, a.type); }
            }
            if (x.op == ADD) { if (minus) c = negate(c, none); minus = false; }                   // a - b is a + (-b), as soon as the first operand is in
            else if (x.op == SUB && x.cls != 5 && !(x.cls is 0xc or 0xd && x.size <= 0x10)) { x.op = ADD; minus = true; }
            if (x.type == c.type && x.op == c.op && c.srcs().All(s => s.size == c.size) && (x.cls == 5 ? x.op is AND or OR or XOR or 0x53f or 0x540 : commutes(x.op))) take(x, c); else append(x, c);
        }
        return x;
    }
    /// <summary>OptPureExpr 100ab090: the rounds. First sums are pulled apart, then common factors pulled out, then widenings pushed down; each until nothing changes</summary>
    Tu grow(Tu x, bool addr) {
        var old = x.dst; var goal = m.copy(old); goal.next = old.next; long line = x.line; { var s = m.temp(goal.type); var r = m.reg(goal.type, s); m.w32(r.p + 0x28, s.p); x.dst = m.use(r); x.dst.next = old.next; s.def = x; }
        say("root", x); x = build(x); say("tree", x); if (x.op == COPY) bitfield(x, ref goal); int turns = 0;
        for (round = 1; round <= 2; round++) do {
                if (turns++ > 1000) throw new InvalidOperationException("OptPureExpr"); again = false; if (x.leaf) break; bool strong = strongly(x), skip = false;
                sorted(x); if (strong || x.op == COMPARE) { x = factoring(x, none); sorted(x); }
                if (!x.leaf) foreach (var s in x.srcs().ToList()) if (!s.leaf) {
                            var c = tidy(s, x); if (c.op != CONVERT) continue;
                            if (strong) { var r = poplength(x, c, none); if (!r.no) { if (r == x) x = tidy(x, none); else { tidy(x, r); x = r; } skip = true; break; } }
                            if (widened(c)) { var r = floatpop(x, c, none); if (!r.no) { x = r; skip = true; break; } }
                        }
                if (!skip) { x = peeps(x, none); x = fold(x, none); } if (round == 1) x = canon(x, none); say("round " + round, x);
            } while (again);
        round = 3; turns = 0;
        do {
            if (turns++ > 1000) throw new InvalidOperationException("OptPureExpr"); again = false; if (x.leaf) break;
            x = widen(x, none, addr); bool sub = addr && x.op is CONVERT or NEG or ADD or SUB or MUL; if (!addr) sub = false; foreach (var s in x.srcs().ToList()) if (!s.leaf) clean(s, x, sub);
            if (x.op == ADD) x = allnegative(x, none); else if (x.op == SHR && x.src.op == AND) distribute(ref x, AND, none);
            x = peeps(x, none); x = fold(x, none);
        } while (again);
        say("round 3", x); round = 0; if (!x.leaf) { x = final(x, none); sorted(x); }
        if (x.leaf) { goal.next = none; x = m.ins(COPY, goal.type, goal, none, x); detach(x); state(x, 2); x.line = line; } else { release(x); x.dst = m.use(goal); }
        if (inter(goal)) m.defines(goal.sym, x); return x;
    }
    /// <summary>may common factors be pulled out in this round?</summary>
    bool strongly(Tu x) => round == 2 && (x.cls != 5 || fpm(5));
    /// <summary>(double) of a float under an operation of double</summary>
    bool widened(Tu c) => c.type == m.glob(0x103e81f0) && c.src.type == m.glob(0x103e81fc) && fpm(0x1f);
    /// <summary>the root itself is calculated in double (T+0xf6fd, set by OptExpr; for a branch what it tests)</summary>
    bool wide;
    /// <summary>OptTree 100ae5e0: one round for an operand and everything below it</summary>
    Tu tidy(Tu x, Tu up) {
        while (true) {
            bool strong = strongly(x), anew = false; sorted(x); if (strong || x.op == COMPARE) { x = factoring(x, up); sorted(x); } if (x.leaf) return x;
            foreach (var s in x.srcs().ToList()) if (!s.leaf) {
                    var c = tidy(s, x); if (c.op != CONVERT) continue;
                    if (strong) { var r = poplength(x, c, up); if (!r.no) { if (r != x) { tidy(x, r); return r; } anew = true; break; } }
                    if (widened(c)) { var r = floatpop(x, c, up); if (!r.no) return r; }
                }
            if (!anew) return fold(peeps(x, up), up);
        }
    }
}
