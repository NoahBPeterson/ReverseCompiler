using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoptCountedLoop 10157900: a loop whose number of passes is known, and whose counter nobody else reads, counts a new variable down to zero instead</summary>
public static class LoptCountedLoop {
    const long COPY = 0x510, ADD = 0x52c, SUB = 0x52d, GREATER = 0x542;
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    static void at(Mem m, long line) { m.line = line; if (line != 0) m.w32(m.tls + 0xdcb0, line + m.u32(m.func + 0x48)); }
    public static void at(Lp l) {
        var m = l.m; if (m.u32(l.p + 0x28) == 0) return; var cmp = m.tu(m.u32(l.p + 0x2c)); var x = cmp.src.sym; if (!m.has(m.T(0xdd8c), x.id)) m.put(m.T(0xdd8c), x.id); static long mark(Tu t) => t.m.u8(t.p + 0x25);
        var D = LoptCalcDefUse.cells(m, m.u32(x.p + 0x5c)).Take(2).ToList(); if (cmp.src.next is { kind: 7, val: 0 } && D.Count == 1 && D[0].op == COPY && D[0].prev is var P && P.dst.cmp(D[0].src) == 0 && D[0].dst.cmp(P.src) == 0 && P.src.next.kind == 7 && (P.op == ADD && P.src.next.val == -1 || P.op == SUB && P.src.next.val == 1)) return;                    // LoptFindIncrementAddSub 10158a40
        if (D.Count != 1 || LoptCalcDefUse.cells(m, m.u32(x.p + 0x60)).Any(u => u != cmp && mark(u) != 4)) return; m.hit("a loop counts down"); var V = new Values(m); var lists = new Reduce(m); long U = m.T(0xde00);
        var c = temporary(l, U, V); at(m, cmp.line); Tu me() => V.leaf(c, U); var t = m.tmp(SUB, U, cmp, me(), m.num(U, 1)); m.w8(t.p + 0x25, 4); lists.push(x, 0x60, t); var y = m.ins(COPY, U, me(), cmp, m.copy(t.dst)); m.w8(y.p + 0x25, 4); lists.push(x, 0x5c, y);
        var br = cmp.user(); cmp.type = U; cmp.replace(cmp.src.next, m.num(U, 0)); cmp.replace(cmp.src, me()); br.cc = br.cc & ~0x1fL | 4; m.w32(cmp.p + 0x2c, V.any(GREATER, U, V.part(cmp.src), V.part(cmp.src.next)).p); if (V.stale) V.union(); LoptDeadStores.at(l, 3);
    }
    /// <summary>LoptMakeLoopCountTemp 10157b50: the variable with the number of passes, always unsigned 8 bytes</summary>
    public static Sy temporary(Lp l, long U, Values V) {
        var m = l.m; var old = m.tu(m.T(0xddf8)); if (!old.no && l.pad.list().Any(x => x.op == COPY && x.dst.cmp(old) == 0)) return old.sym; var c = m.variable(U); var s = c.sym; m.w16(s.p + 0x3a, m.u16(s.p + 0x3a) | 1); m.put(m.T(0xdd8c), s.id); m.put(m.T(0xde14), s.id);
        var top = l.before.first.next; while (!top.no && !top.instr) top = top.next; at(m, top.no ? 0 : top.line); var n = LoptGenExpression.of(m, m.copy(m.tu(m.u32(l.p + 0x28))), l.pad.end, U, false); m.ins(COPY, U, c, l.pad.end, m.copy(n)); m.w32(m.tls + 0xddf8, m.use(m.copy(c)).p); return s;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b);
}
