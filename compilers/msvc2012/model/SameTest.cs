namespace model;

/// <summary>GoptQuickConstantFoldCompare 101119c0: a block ends with a test, a block behind it begins with the same one: the way between them goes round the second test. Every block from the last to the first, not in functions with more than 9999 blocks</summary>
public static class GoptQuickConstantFoldCompare {
    public static void run(Mem m) { if (m.T(0xdc50) > 9999) return; var s = new SameTest(m); foreach (var b in m.blocks().Reverse().ToList()) s.look(b); }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(a.T(0xde78) == b.T(0xde78) ? [] : ["T+de78"]);
}

/// <summary>GoptConstantFoldCompareBlk 101119f0. In the sweeps (`by`) the test at the end of a way is also tried with the values that are known at the end of the block: what they make of it may be two constants</summary>
public sealed class SameTest(Mem m, Sweep? by = null) {
    const long COPY = 0x510, COMPARE = 0x53d, HANDLER = 0x54d, MADE = 0x103, LOAD = 0x512, EQ = 1, NE = 2, REAL = 5;
    /// <summary>TupCCReverse: the relation when the operands change places; TupCCInverse: the opposite relation. 1 ==, 2 !=, 3 &lt;, 4 &gt;, 5 &lt;=, 6 &gt;=</summary>
    internal static readonly long[] TURNED = [0, 1, 2, 4, 3, 6, 5], OPPOSITE = [0, 2, 1, 6, 5, 4, 3];
    static long relation(Tu branch) => branch.cc & 0x1f; static bool unordered(Tu branch) => (branch.cc & 0x20) != 0;
    static bool conditional(Tu x) => x.kind == 0x11 && (x.m.u32(x.p + 0x3c) != 0 || x.op == HANDLER); static bool jump(Tu x) => x.kind == 0x11 && !conditional(x);
    readonly Stack<Bl> left = new();
    /// <summary>in a function with __try or setjmp: the copy of a constant the block ends with. byvalue: a value took the place of an operand on one of the ways of this block</summary>
    Tu set = m.tu(0); bool byvalue, stop;

    public void look(Bl b) {
        if (m.T(0x1073c) == 1) return; bool strict = (m.u32(m.func + 0xe4) & 0x4000800) != 0;
        var none = m.tu(0); var last = b.end.prev; while (!last.no && !last.instr && last.kind is not (0x19 or 0x1a)) last = last.prev; if (last.no || last.kind == 0x19) last = none; else if (last.op == HANDLER) return;
        var test = !last.no && conditional(last) && !last.label().no ? last.src.next.sym.def : none; if (!test.no && (test.op != COMPARE || test.src.kind == 6 || test.src.next.kind == 6)) test = none;
        set = none; if (strict) {                                                                                          // __try, setjmp: only a constant that is set at the end of the block counts, and only by value
            if (!last.no && last.op == 0x547) last = last.prev; if (last.no || last.op != COPY || last.dst.kind != 2 || last.src.kind is not (7 or 8)) return; set = last;
        }
        if (test.no && by is null) return; byvalue = stop = false;
        long seen = 0, limit = m.T(0xdc50); for (var way = b.to().FirstOrDefault(); way is not null && ++seen <= limit;) { if (way.to == b.next && m.u8(m.tls + 0xdd08) == 0) { m.hit("the next block, small code"); way = way.next; } else way = goal(b, way, test, last) ?? (stop ? null : way.next); }
        if (seen > limit) m.hit("no more ways looked at"); while (left.Count > 0) m.cut(new(m, 0), left.Pop());
    }
    /// <summary>the test at the end of a way, past marks, labels, jumps, artificial instructions and one load; and the block it stands in</summary>
    (Tu test, Bl at, Tu load) follow(Bl at) {
        int jumps = 0; var load = m.tu(0); var x = at.first.next;
        for (; !x.no; x = x.next) {
            if (x.kind == 0x19 && !x.instr) { at = at.next; if (at.no) break; x = at.first; continue; }
            if (!x.instr) continue;
            if (jump(x) && !x.label().no && (x.bd & 8) == 0) { m.hit("past a jump"); x = x.label(); at = m.blockOf(x); if (++jumps > 10) return (m.tu(0), at, load); continue; }
            if (x.op == LOAD) { if (!load.no) break; load = x; continue; }
            if (m.u8(x.p + 0x25) is 1 or 2 or 0x12) { m.hit("past an artificial one"); continue; } break;
        }
        return (!x.no && x.op == COMPARE ? x : m.tu(0), at, load);
    }
    /// <summary>is the test at the end of the way known? Then the way that takes its place comes back</summary>
    Arc? goal(Bl b, Arc way, Tu test, Tu last) {
        var none = m.tu(0); var (x, s, load) = follow(way.to); if (x.no) return null; if (s.id <= b.id) { m.hit("not: a block in front"); return null; }
        long inner = m.u32(s.p + 0xac), own = m.u32(b.p + 0xac); if (inner != own) { if (own == 0) { m.hit("not: into a loop"); return null; } for (long l = inner; l != 0; l = m.u32(l + 8)) if (l == own) { m.hit("not: into an inner loop"); return null; } }     // LgIsParentLoop 1004ab50
        Tu a = x.src, z = a.next; if (!set.no && (a.kind != 2 || z.kind is not (7 or 8) || a.sym != set.dst.sym)) return null; if (a.kind == 2 && (a.fl & 0x100) != 0 || z.kind == 2 && (z.fl & 0x100) != 0) { m.hit("not: volatile"); return null; }
        var u = x.user(); if (u.no || between(x, u)) { m.hit("not: something in front of the reader"); return null; } if (u.kind == 0x10) { m.hit("not: a select"); return null; }
        if (!load.no) { if (load.dst.kind is not (1 or 2) || m.u32(load.dst.sym.p + 0x1c) == 0 || load.dst.cmp(a) != 0) { m.hit("not: a load"); return null; } a = load.src; }
        var flags = m.temp(0x9000); if (by is not null) {                                                                     // the trial compare uses up a number
            var t = m.ins(COMPARE, x.type, m.reg(0x9000, flags), m.tu(0), a, z); flags.def = t; var j = m.make(0x11, 0x546, 0); j.bd = 1; j.cc = u.cc & 0x3f; m.w32(j.p + 0x3c, 1); j.src = m.use(m.copy(u.src)); j.src.next = m.use(m.reg(0x9000, flags)); t.next = j; j.prev = t;
            if (by.copies(t)) {
                byvalue = true; bool? r = by.outcome(t, relation(u), x.type); if (r is bool taken) { m.hit("by value"); return redirect(b, way, s, u, taken, load); }
            }
            (a, z) = (t.src, t.src.next); if (byvalue && !load.no && m.has(m.u32(s.p + 0x54), load.dst.sym.id)) { m.hit("not: the load is known there"); return null; }
        }
        if (test.no) return null; if (between(test, last)) { m.hit("not: something in front of the own branch"); return null; }
        long cc = relation(u); bool same = (x.type == test.type || cc is EQ or NE) && pair(a, z, ref cc) || !load.no && pair(x.src, z, ref cc); if (!same) { m.hit("not: other operands"); return null; }
        bool outcome, order = x.cls == REAL && cc is not (EQ or NE), equal = unordered(u) == unordered(last);
        if (cc == relation(last) && (!order || equal)) outcome = true; else if (cc == OPPOSITE[relation(last)] && (!order || !equal)) outcome = false; else { m.hit(order ? "not: reals" : "not: other relation"); return null; }
        var l0 = way.to.first.next; if (l0.kind != 0x1a || last.label() != l0) outcome = !outcome; m.hit(outcome ? "known, true" : "known, false"); return redirect(b, way, s, u, outcome, none);      // the load is not written again here: the own test has read the same temporary
        bool pair(Tu p, Tu q, ref long cc) { if (p.cmp(test.src) == 0 && q.cmp(test.src.next) == 0) return true; if (p.cmp(test.src.next) != 0 || q.cmp(test.src) != 0) return false; m.hit("operands changed places"); cc = TURNED[cc]; return true; }
    }
    static Tu back(Tu x) { x = x.prev; while (!x.instr && x.kind != 0x19) x = x.prev; return x; }
    /// <summary>GoptSideEffectsInRange 101122e0: any instruction between the two?</summary>
    static bool between(Tu x, Tu u) { for (x = x.next; x != u; x = x.next) if (x.instr) return true; return false; }

    /// <summary>GoptRedirectConstantCompareJump 10162520: the way out of `b` leads to where the branch `u` of the block `s` goes. The new way is looked at next; it stands in front of the others</summary>
    Arc? redirect(Bl b, Arc way, Bl s, Tu u, bool outcome, Tu load) {
        Tu to; if (outcome) to = u.label(); else if (jump(u.next)) { m.hit("the jump behind the branch"); to = u.next.label(); } else { to = u.next.next; if (to.kind != 0x1a) { m.hit("a new label"); m.line = u.line; to = m.label(u.next, s.next); } }
        var old = way.to; var mark = old.first.next; var end = b.end.prev; while (!end.instr && end.kind != 0x1a) end = end.prev;
        if (jump(end)) { if (end.label() == mark) { m.hit("the jump at the end"); if (end.prev is { instr: true } c && conditional(c) && c.label() == mark) end = c; } else { end = back(end); if (end.op == LOAD) { m.hit("in front of a load"); end = back(end); } } } else if (end.kind == 0x13) m.hit("a switch");
        else if (!conditional(end) || end.label() != mark) { m.hit("a new jump"); var n = b.end; while (!n.instr) n = n.next; m.line = n.line; m.jump(to, b.end.prev).op = MADE; end = m.tu(0); }
        if (!load.no) { m.hit("the load is written again"); new Expr(m).clone(load).before(end.no ? b.end.prev : end); } bool many = end is { no: false, kind: 0x13 }; if (many) end.leadCases(mark, to); else if (!end.no) end.lead(to);
        if (m.blockOf(to) == old) { m.hit("the way stays"); return way.next; }
        Arc one() { b.to().First(w => w.to == old).remove(); left.Push(old); return m.way(b, m.blockOf(to)); }
        if (!many) return one(); while (b.to().Any(w => w.to == old)) one(); stop = true; return null;                    // every way of the switch to that block at once; the other ways of the block are not looked at any more
    }
}
