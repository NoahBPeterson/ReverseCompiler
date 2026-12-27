namespace model;

/// <summary>What a place in the function may take for granted, written into the list as instructions of its own for the time of a sweep: `x = 5` behind the test `x == 5`, behind the label of `case 5` or behind `__assume(x == 5)` (mark 1 at +0x25),
/// relations such as `x &lt; 5` or `p != 0` (mark 2). Both have entries in the table of values, so the sweep treats them like copies and tests of the source</summary>
static class Facts {
    const long COPY = 0x510, COMPARE = 0x53d, SWITCH = 0x550, ASSUME = 0x58d, SELECT = 0x552, ADD = 0x52c, SUB = 0x52d, NE = 0x540, INVERSE = 0x100025a4;
    /// <summary>a temporary that is set in one place only: the result of a call, for example. Values that stand in the table are variables</summary>
    static bool single(Tu a) => a.kind is 1 or 2 && !a.sym.def.no; static bool constant(Tu a) => a.kind is 7 or 8; static bool whole(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4;
    /// <summary>the line for what is put in at `at`: the one of the next instruction</summary>
    static void line(Mem m, Tu at) { var x = at.next; while (!x.no && !x.instr) x = x.next; if (!x.no) m.line = x.line; }
    /// <summary>a second label right behind that only leads on (+0x47 bit 0 of its symbol) keeps the place free of facts</summary>
    static bool follows(Mem m, Tu at) => at.next.kind == 0x1a && (m.u16(m.u32(at.next.p + 0x2c) + 0x47) & 1) != 0;
    static bool alone(Bl b) => b.from().Take(2).Count() == 1;
    /// <summary>where the branch leads, or the start of the next block with its label</summary>
    static (Tu at, Bl b) goal(Mem m, Bl b, Tu branch, bool taken) { if (taken) { var l = branch.label(); return (l, m.blockOf(l)); } var n = b.next; return (n.first.next.kind == 0x1a ? n.first.next : n.first, n); }

    // ---------------------------------------------------------------- copies
    static void copy(Mem m, Values V, long type, Tu x, Tu v, Tu at) { var n = m.ins(COPY, type, x, m.tu(0), v); n.after(at); m.w8(n.p + 0x25, 1); V.assign(n, true); }
    /// <summary>GdfInsertArtificialAssigns 10060140</summary>
    public static void copies(Mem m) {
        var V = new Values(m); var b = new Bl(m, 0);
        for (var x = m.first; !x.no; x = x.next) {
            if (x.kind == 0x19) b = new(m, m.u32(x.p + 0x28)); if (x.op is not (COMPARE or SWITCH or ASSUME) || !b.to().Any()) continue;
            if (x.op == COMPARE) equal(m, V, x, b); else if (x.op == SWITCH) cases(m, V, x); else equal(m, V, x);
        }
        if (MscGlobalCtorOpt.allowed(m)) foreach (long k in m.members(m.T(0xde7c)).ToList()) {                                                                                   // 1029f012: what the variables of the file start with
            var v = m.symbols().First(y => y.cls != 0x10 && y.id == k); long type = v.type, n = v.size; Tu value;
            if ((m.u8(m.u32(v.@base.p + 4) + 0x3f) >> 1 & 7) == 6) { if ((type >> 12 & 0x1f) is not (>= 1 and <= 4)) { if (n is not (1 or 2 or 4 or 8)) continue; type = 0x1000 | type & 0xfff; } value = m.num(type, 0); m.hit("copy: a variable of the file starts with zero"); }
            else value = Contents.value(m, v, type, false); if (value.no) continue; var to = m.make(2, m.reads(v), type); to.sym = v; copy(m, V, type, to, value, m.first);
        }
        V.union();
    }
    /// <summary>GdfInsertArtificialAssign 100601e0, `x == c` with a branch: on the way where it holds x is c, with what is added to x between the test and the branch</summary>
    static void equal(Mem m, Values V, Tu q, Bl b) {
        var (x, c) = (q.src, q.src.next); if (single(x) || single(c)) return; var u = q.user(); if (u.no || u.kind != 0x11) return; long cc = u.cc & 0x1f; if (cc is not (1 or 2)) return;
        if (constant(x)) { if (constant(c)) return; (x, c) = (c, x); } if (c.kind != 7 || x.kind is not (1 or 2)) return;
        var (at, to) = goal(m, b, u, cc == 1); if (!alone(to)) return; if (follows(m, at)) { m.hit("copy: a second label"); return; } if (b.to().Take(2).Count() < 2) return;
        long v = c.val; Tu held = m.tu(0);
        for (var y = u.prev; y != q; y = y.prev) {
            if (y.op == COPY) { if (x.cmp(y.dst) != 0) return; held = y.src; continue; }
            if (y.op is not (ADD or SUB) || held.no || held.cmp(y.dst) != 0 || x.cmp(y.src) != 0 || y.src.next.kind != 7) return; v = unchecked(y.op == ADD ? v + y.src.next.val : v - y.src.next.val); m.hit("copy: counted in between");
        }
        if (v != c.val) { c = m.copy(c); c.val = m.num(c.type, v).val; } line(m, at); m.hit(cc == 1 ? "copy: equal" : "copy: not equal, the other way"); copy(m, V, q.type, x, c, at);
    }
    /// <summary>the same for a switch: behind the label of a case that has it for itself, the value is the one of the case</summary>
    static void cases(Mem m, Values V, Tu s) {
        var x = s.src; if (x.kind is 1 or 2 && x.sym.cls == 3 && s.prev.op == COPY && s.prev.dst.cmp(x) == 0) x = s.prev.src; if (single(x) || x.kind is 7 or 3 or 4) return;
        for (long c = m.u32(s.p + 0x40); c != 0; c = m.u32(c + 4)) {
            if (m.u32(c + 0x10) != m.u32(c + 0x14)) continue; var l = m.tu(m.u32(c + 0x18)); if (!alone(new(m, m.u32(l.p + 0x28))) || m.u32(m.u32(l.p + 0x30) + 4) != 0) continue;
            line(m, l); m.hit("copy: a case"); copy(m, V, x.type, x, m.num(x.type, m.i32(c + 0x10)), l);
        }
    }
    /// <summary>the same for `__assume(x == y)`: y does not have to be a constant</summary>
    static void equal(Mem m, Values V, Tu a) {
        var s = a.prev; if (a.src.kind is not (1 or 2) || s.no || s.op != SELECT) return; var q = s.prev; if (q.no || q.op != COMPARE || a.src.cmp(s.dst) != 0 || s.src.cmp(q.dst) != 0 || m.u8(s.p + 0x3c) != 1) return;
        var (p, z) = (s.src.next, s.src.next.next); if (p.kind != 7 || z.kind != 7 || p.val == 0 || z.val != 0) return; var (x, y) = (q.src, q.src.next); if (x.kind == 7) { if (y.kind == 7) return; (x, y) = (y, x); }
        if (x.kind is not (1 or 2) || single(x) || a.next.no) return; line(m, a); m.hit("copy: an assume"); copy(m, V, q.type, x, y, a);
    }

    // ---------------------------------------------------------------- relations
    /// <summary>MakeHshBinary 100cecb0: the fact with its entry, behind `at`</summary>
    static void fact(Mem m, Values V, long op, long type, Tu a, Tu b, Tu at) {
        var F = V.fact(op, type, a, b); V.enlist(F); var d = m.make(2, 0x4fc, type); d.sym = F; var x = m.ins(op, type, d, m.tu(0), a, b); x.after(at); m.w8(x.p + 0x25, 2);
    }
    /// <summary>HshGetAssertionOpcode 10164f90</summary>
    static long code(long cc) => cc is >= 1 and <= 5 ? 0x53e + cc : 0x544; static long inverse(Mem m, long cc) => m.u8(m.at(INVERSE) + cc);
    /// <summary>GdfGetNaNSafeFloatAssertion 101a9730: of a real number that may be NaN only "not equal" is left on the way NaN takes too; 0: nothing</summary>
    static long safe(long op, bool ordered) => ordered ? op : op is 0x53f or > 0x542 ? 0 : NE;
    /// <summary>GdfInsertAssertions 100c0280</summary>
    public static void relations(Mem m) {
        var V = new Values(m); var b = new Bl(m, 0);
        for (var x = m.first; !x.no; x = x.next) {
            if (x.kind == 0x19) b = new(m, m.u32(x.p + 0x28)); if (x.op == COMPARE) tested(m, V, x, b); else if (x.op == ASSUME) assumed(m, V, x); if (!x.instr) continue;
            foreach (var o in x.srcs().Concat(x.dsts()).Where(o => o.kind == 6 && o.@base.kind == 2).ToList()) {                                              // what is read or written through is not 0
                var p = o.@base; if (m.u32(p.sym.@base.p + 4) == 0) {
                    long e = m.u32(p.sym.p + 0x1c); if (e == 0 || m.u32(e + 4) != ADD) continue; p = m.tu(m.u32(e + 0xc)); if (p.kind != 2 || m.u32(p.sym.@base.p + 4) == 0 || p.next.kind != 7) continue; m.hit("fact: p behind p + c");
                }
                if (x.dsts().Any(d => m.touches(d, p))) { m.hit("fact: p itself is written"); continue; } m.line = x.line; fact(m, V, NE, p.type, p, m.num(p.type, 0), x);
            }
        }
        V.union();
    }
    /// <summary>GdfInsertAssertion 100bf0f0: a branch right behind its compare: the relation holds where it leads to, the opposite in the next block</summary>
    static void tested(Mem m, Values V, Tu q, Bl b) {
        if (!b.to().Any()) return; var (x, y) = (q.src, q.src.next); if (single(x) || single(y)) return; var u = q.user(); if (u.no || u.kind != 0x11) return;
        var n = q.next; while (!n.no && !n.instr && n.kind != 0x19) n = n.next; if (n != u || b.to().Take(2).Count() < 2 || constant(x) && constant(y)) return;
        long cc = u.cc & 0x1f; bool real = q.cls == 5, ordered = (u.cc >> 5 & 1) != 0;
        foreach (bool taken in new[] { true, false }) {
            long op = code(taken ? cc : inverse(m, cc)); if (real && (op = safe(op, taken ? ordered : !ordered)) == 0) { m.hit("fact: nothing, it may be NaN"); continue; }
            var (at, to) = goal(m, b, u, taken); if (!alone(to) || follows(m, at)) continue;
            if (taken) m.line = at.line; else { var z = at.next; while (!z.no && !z.instr && z.kind is not (0x19 or 0x1a)) z = z.next; if (!z.no && z.kind != 0x19) m.line = z.line; }
            m.hit(taken ? "fact: where the branch leads" : "fact: the other way"); fact(m, V, op, q.type, x, y, at);
        }
    }
    static void assumed(Mem m, Values V, Tu a) {
        if (!whole(a.type)) return; var s = a.prev; var x = a.src;
        if (x.kind is 1 or 2 && !s.no && s.op == SELECT && s.prev is { no: false, op: COMPARE } q && x.cmp(s.dst) == 0 && s.src.cmp(q.dst) == 0 && !(q.src.kind == 7 && q.src.next.kind == 7) && s.src.next is { kind: 7 } p && p.next is { kind: 7 } z && p.val != 0 != (z.val != 0)) {
            long cc = m.u8(s.p + 0x3c); if (p.val == 0) cc = inverse(m, cc); m.line = a.line; m.hit("fact: an assume of a relation"); fact(m, V, code(cc), q.type, q.src, q.src.next, a); return;
        }
        if (!whole(x.type)) return; var zero = m.num(x.type, 0); m.line = a.line; m.hit("fact: an assume of a value"); fact(m, V, NE, x.type, x, zero, a);
    }
    /// <summary>GdfRemoveArtificialAssigns 1009c020 and GdfRemoveAssertions 1009bfd0: out of the list again; the entries stay</summary>
    public static void remove(Mem m, long mark) { var end = m.last; for (var x = m.first.next; x != end;) { var n = x.next; if (m.u8(x.p + 0x25) == mark) x.remove(); x = n; } }
}
/// <summary>GdfInsertArtificialAssigns 10060140</summary>
public static class GdfInsertArtificialAssigns { public static void run(Mem m) => Facts.copies(m); public static IEnumerable<string> check(Mem a, Mem b) => Values.check(a, b).Concat(Flow.compare(a, b)); }
/// <summary>GdfInsertAssertions 100c0280</summary>
public static class GdfInsertAssertions { public static void run(Mem m) => Facts.relations(m); public static IEnumerable<string> check(Mem a, Mem b) => Values.check(a, b).Concat(Flow.compare(a, b)); }
/// <summary>GdfRemoveArtificialAssigns 1009c020</summary>
public static class GdfRemoveArtificialAssigns { public static void run(Mem m) => Facts.remove(m, 1); }
/// <summary>GdfRemoveAssertions 1009bfd0</summary>
public static class GdfRemoveAssertions { public static void run(Mem m) => Facts.remove(m, 2); }
