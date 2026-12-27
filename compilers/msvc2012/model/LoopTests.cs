using System; using System.Collections.Generic; using System.Linq;
namespace model;

/// <summary>LgBuildLoopGraph 100b63f0 with its options: 1 what nobody reaches goes at the end, 2 the test of a loop moves from its top to its bottom, 4 every loop gets a block of its own in front</summary>
public static class LgBuildLoopGraph {
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.loops(a, b);
    public static void run(Mem m) => FlowGraph.loops(m, m.arg[1]);
}

/// <summary>Tuple::CopyUniqueList 1004b520: a copy of a list on its own. What is made in the list gets new temporaries, and the copy reads those</summary>
public static class Copied {
    static bool linked(Tu o) => o.kind is 1 or 2 && !o.sym.def.no; static bool own(Tu o) { var r = o.m.sy(o.m.u32(o.p + 0x28)); return o.kind == 1 && !r.no && r.cls == 3 && !r.def.no; }
    public static List<Tu> list(Mem m, List<Tu> L) {
        Sy reg(Tu o) => m.sy(m.u32(o.p + 0x28));
        foreach (var x in L) if (x.instr) foreach (var o in x.dsts().Concat(x.srcs())) if (linked(o)) { m.w32(o.sym.@base.p + 0x2c, 0); if (own(o)) m.w32(reg(o).@base.p + 0x2c, 0); }            // ClearRenameTmpSyms 1004b5f0
        long g = m.T(0x11508) + 1; m.w32(m.tls + 0x11508, g); foreach (var x in L) if (x.kind == 0x1a) m.w32(x.p + 0x3c, g); var E = new Expr(m); var made = new List<Tu>(); foreach (var x in L) made.Add(one(x));
        foreach (var y in made) if (y.kind == 0x11 && y.label() is { no: false } l && m.u32(l.p + 0x3c) == g && L.FindIndex(z => z == l) is >= 0 and var i) y.lead(made[i]); return made;
        Sy now(Sy v, bool make) {                                                                                       // SetRenameTmpSym 1004b890, GetRenameTmpSym 101ada60
            var b = v.@base; if (m.u32(b.p + 0x2c) == 0) { if (!make) throw new NotImplementedException("CopyOneUnique: a temporary made outside of the list"); m.w32(b.p + 0x2c, m.temp(b.type).p); }
            var n = m.sy(m.u32(b.p + 0x2c)); return v.size == 0 ? n : m.part(n, v.off - b.off, v.type, v.size);
        }
        Tu one(Tu x) {                                                                                                  // CopyOneUnique 1004b6b0
            if (x.kind == 0x13) throw new NotImplementedException("CopyUniqueList: a switch"); if (x.kind == 0x1a) { var n = m.label(new(m, m.u32(x.p + 0x28))); foreach (long f in new[] { 0xdL, 0xe, 0x20, 0x21, 0x22, 0x23 }) m.w8(n.p + f, m.u8(x.p + f)); m.w32(n.p + 0x1c, m.u32(x.p + 0x1c)); return n; }
            var y = E.clone(x); if (!y.instr) return y; if (y.kind == 0x11 && !y.label().no) Flow.hook(y, y.label());
            foreach (var o in y.dsts()) if (linked(o)) {
                var old = o.sym; bool r = own(o); var p = reg(o); var s = now(old, true); o.sym = s; m.defines(s, y);
                if (r) { if (p == old) m.w32(o.p + 0x28, s.p); else { var q = now(p, true); m.w32(o.p + 0x28, q.p); m.defines(q, y); } }
            }
            foreach (var o in y.srcs()) if (linked(o)) {
                var old = o.sym; bool r = own(o); var p = reg(o); var s = now(old, false); m.w32(o.p + 0x18, 0); o.sym = s; if (r) m.w32(o.p + 0x28, (p == old ? s : now(p, false)).p);
            }
            if (y.kind == 0x11 && m.u32(y.p + 0x3c) != 0) { m.w32(y.p + 0x3c, 0); y.asks(y.src.next.sym.def); }
            return y;
        }
    }
}

public static partial class FlowGraph {
    static bool plainly(Tu x) => x.kind == BRANCH && !conditional(x);
    /// <summary>Tuple::FindPrevInstrBB 10103200: is there an instruction in front of `x` in its block?</summary>
    static bool behind(Tu x) { for (var y = x.prev; !y.no && y.kind != BLOCK; y = y.prev) if (y.instr) return true; return false; }
    /// <summary>LgHasZtripTest 1004a810: the block ends with a question that leads around the loop, into the one around it</summary>
    static bool around(Lp l, Bl b) {
        var x = b.end.prev; if (x.kind != BRANCH || !conditional(x) || (x.bd & 8) != 0) return false; var goal = new Bl(l.m, l.m.u32(x.label().p + 0x28)).loop; return !within(goal, l) && (l.parent.no || goal == l.parent);
    }
    /// <summary>LgIsLoopBody 101a97c0: is the block the head of a loop?</summary>
    static bool heads(Lp list, Bl b) => list.row().Any(l => l.head == b || heads(l.child, b));
    /// <summary>LgUpdateTails 10048480</summary>
    static void retail(Lp l, Bl to) { var old = l.tail; do { l.tail = to; l = l.parent; } while (!l.no && l.tail == old); }
    /// <summary>FgChangeSource 10049be0: a way begins at another block; it is made anew</summary>
    static void source(Arc a, Bl from) { var m = a.m; long kind = m.u32(a.p + 0x10); var to = a.to; a.remove(); m.w32(m.way(from, to).p + 0x10, kind); }
    /// <summary>LgZtripTest 10049690: the inner loops first</summary>
    static bool turned(Lp list) { bool done = false; foreach (var l in list.row()) { done |= turned(l.child); done |= rotate(l); } return done; }
    /// <summary>LgUsefulZtripTest 10102a90: a last block with nothing but its jump is no reason to copy the test, when it can be put right without a copy or when the question in front of it already leads out</summary>
    static bool useful(Lp l) {
        var head = l.head; var tail = l.tail; if (behind(tail.end.prev)) return true;
        if (head.next == tail) { l.m.hit("rotate: nothing but the test, turned round"); tail.loop = l.parent; l.tail = head; var y = tail.first.next; while (!y.instr) y = y.next; invert(head, head.end.prev, y); return false; }
        for (var b = head.next; b != tail; b = b.next) {
            var x = b.end.prev; if (plainly(x) && !behind(x)) continue; var i = tail.first.prev; if (i.kind != BRANCH || !conditional(i)) return true;
            var p = tail.prev; var one = p.to().First(); var two = one.next!; var taken = two.to != p.next ? two : one; bool leaves = taken.to.loop == tail.loop.parent; l.m.hit("rotate: a question in front of the jump back, " + (leaves ? "it leaves" : "it stays")); return !leaves;
        }
        return false;
    }
    /// <summary>LgZtripTest1 100496c0: `while (c) ..` becomes `if (c) do .. while (c)`. The test moves in front of the loop, a copy of it takes the place of the jump back, and behind that stands a new way out</summary>
    static bool rotate(Lp l) {
        var m = l.m; if (m.T(0xdcf4) == 0 || (l.fl & 1) != 0) return false; var head = l.head; var pre = head.prev; var tail = l.tail;
        if (head.list().Any(z => z.instr && z.op == 0x583)) { m.hit("rotate: forbidden"); return false; }
        var back = tail.end.prev; if (!plainly(back) || !tail.to().Any(a => a.to == head) || !around(l, head) || !useful(l)) return false;
        var x = head.end.prev; if (head.list().Any(z => z.kind == 0x12 && m.u16(z.p + 0x48) == 0xde || z.kind == 0x15 && z.op == 0x555)) { m.hit("rotate: a test that must not be copied"); return false; }
        var way = x.label(); var asked = x.src.next.sym.def; var goal = new Bl(m, m.u32(way.p + 0x28)); var mid = new List<Tu>(); for (var z = asked.next; z != x; z = z.next) mid.Add(z);
        if (mid.Count > 0) {                                                                                            // something stands between the comparison and its jump: it goes to both sides
            if (heads(new(m, m.u32(m.func + 0xc)), goal)) return false; m.hit("rotate: something behind the comparison");
            foreach (var z in mid) z.cut(); var n = split(goal.prev, goal.first); n.loop = goal.loop; way = m.label(n.first, n); x.lead(way); sink(head.to().First(a => a.to == goal), n); m.way(n, goal);
        }
        m.hit("rotate: the test goes to both ends"); var name = head.first.next; var test = head.list().Skip(1).ToList(); var at = pre.end.prev; foreach (var z in test) { z.cut(); z.after(at); at = z; }
        foreach (var a in head.to().ToList()) if (a.to != head.next) source(a, pre);
        var top = tail.first.next; var again = top.kind == LABEL && back.prev == top ? top : m.label(back.prev, tail);
        if (again != tail.first.next) { var low = split(tail, again); low.loop = tail.loop; foreach (var a in tail.to().ToList()) source(a, low); m.way(tail, low); tail = low; }
        back.unhook(); back.remove(); var from = pre.first.next.next; while (!from.instr) from = from.next; var L = new List<Tu>(); for (var z = from; z != pre.end; z = z.next) L.Add(z);
        at = again; foreach (var z in Copied.list(m, L)) { z.after(at); at = z; }
        foreach (var z in tail.list()) if (z.instr) foreach (var o in z.srcs().Concat(z.dsts())) if (o.kind == 6) o.aset = m.root(o.aset);              // ItfChangeToRealIndex 10049b90
        var y = tail.end.prev; y.lead(name); FgDoEarlyLateFlowOptsOnce.turn(y); y.bd |= 0x80;
        foreach (var a in head.from().ToList()) if (a.from != tail && a.from != head.prev && !transfer(a, again, name)) sink(a, tail);
        retail(l, tail); var e = split(tail, jump(m, x.label(), tail.end.prev)); e.loop = l.parent; if (!l.parent.no && l.parent.tail == tail) retail(l.parent, e); m.way(tail, e); m.way(e, new Bl(m, m.u32(x.label().prev.p + 0x28)));
        if (mid.Count > 0) { at = way; foreach (var z in Copied.list(m, mid)) { z.after(at); at = z; } at = name; foreach (var z in mid) { z.after(at); at = z; } }
        l.fl |= 2; return true;
    }
}
