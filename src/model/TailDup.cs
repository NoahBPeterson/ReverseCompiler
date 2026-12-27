using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>New blocks on a way between two blocks, asked for by the passes around the register allocator</summary>
public static class Airlock {
    const int LABEL = 0x1a, BLOCK = 0x19, JUMP = 0x11, SWITCH = 0x13;
    /// <summary>the last label or instruction in front of `end`, the first one behind `from`: nothing when the block has none (FindPrevLabelOrInstrBB 100b57a0, FindNextLabelOrInstrBB 1016b660)</summary>
    public static Tu last(Bl b) { for (var x = b.end.prev; x != b.first; x = x.prev) if (x.instr || x.kind == LABEL) return x; return b.m.tu(0); }
    public static Tu begin(Bl b) { for (var x = b.first.next; !x.no && x != b.end; x = x.next) if (x.instr || x.kind == LABEL) return x; return b.m.tu(0); }
    /// <summary>a jump that is always taken; 0x54d is the way of an exception</summary>
    public static bool always(Tu x) => x.kind == JUMP && x.m.u32(x.p + 0x3c) == 0 && x.op != 0x54d; public static bool sometimes(Tu x) => x.kind == JUMP && !always(x);

    /// <summary>MakeBlock, InsertBefore and FgInsertBlock 10045860: a new block in front of `x`</summary>
    static Bl block(Mem m, Bl x) {
        var k = m.make(BLOCK, 0x591, 0); k.before(x.first); var n = new Bl(m, m.alloc(0xe0)); long pv = x.prev.p; m.w32(n.p, x.p); m.w32(n.p + 4, pv); m.w32(pv == 0 ? m.u32(m.func + 8) : pv, n.p); m.w32(x.p + 4, n.p);
        m.w32(n.p + 0x20, x.first.p); m.w32(n.p + 0x1c, k.p); m.w32(n.p + 0xb8, 0xffffffff); m.w16(n.p + 0xbe, m.u16(x.p + 0xbe)); m.w16(n.p + 0xc0, m.u16(x.p + 0xc0)); m.w32(k.p + 0x28, n.p); if (pv != 0) m.w32(pv + 0x20, k.p); return n;
    }
    /// <summary>FgInsertAirlockBlock 100471f0: a block on the way `a` from P to X, directly in front of X. A jump that led to X leads to the new block, which jumps to X; a block that ran on into X gets a jump</summary>
    public static Bl put(Arc a) {
        var m = a.m; var P = a.from; var X = a.to; a.remove(); var N = block(m, X); m.way(P, N); m.way(N, X); var goal = X.first; while (!goal.no && goal.kind != LABEL) goal = goal.next;
        void line(Tu x) { long n = x.line; m.w32(m.tls + 0xdcbc, n); if (n != 0) m.w32(m.tls + 0xdcb0, n + m.u32(m.func + 0x48)); m.line = n; }
        var j = P.end; while (!j.no && j.kind is not (JUMP or SWITCH)) j = j.prev; Tu found = m.tu(0);
        while (!j.no && j.kind is JUMP or SWITCH) {
            if (j.kind == JUMP) { if (j.label() == goal) found = j; }
            else { if (m.u32(j.p + 0x3c) == goal.p) found = j; else for (var c = m.tu(m.u32(j.p + 0x40)); !c.no; c = m.tu(m.u32(c.p + 4))) if (m.u32(c.p + 0x18) == goal.p) { found = c; break; } }
            if (!found.no) break; do j = j.prev; while (j.kind == 0x1b);
        }
        if (!found.no) {
            m.hit("airlock: a jump led there"); var l = m.label(N.first, N); l.line = N.first.line; if (found.kind == JUMP) found.lead(l); else found.leadCase(l);
            long g = m.u32(goal.p + 0x2c) + 0x47, h = m.u32(l.p + 0x2c) + 0x47; if ((m.u16(g) & 4) != 0) { m.w16(g, m.u16(g) & 0xfffb); m.w16(h, m.u16(h) | 4); }
            line(N.end.prev); FlowGraph.jump(m, goal, N.end.prev);
        } else m.hit("airlock: the block ran on");
        if (N.first != P.end) {                                                                                                  // what stands in front of the new block must not run into it
            var x = N.first; while (!x.no && !x.instr && x.kind != LABEL) x = x.prev; if (!x.no && (x.kind == SWITCH || always(x))) return N;
            m.hit("airlock: the block in front gets a jump"); line(N.first.prev); FlowGraph.jump(m, goal, N.first.prev);
        }
        return N;
    }
    /// <summary>FgInsertSafeAirlockBlock2 1016bfb0: when the block in front ends in a conditional jump and one that is always taken, the second one becomes a block</summary>
    public static Bl safe(Arc a) {
        var m = a.m; var X = a.to; var N = put(a); var S = N.prev; var x = S.end.prev; while (x != S.first && !x.instr) x = x.prev;
        if (x == S.first || !always(x) || !sometimes(x.prev)) return N; m.hit("airlock: two jumps are parted");
        var n = FlowGraph.split(S, x); S.to().FirstOrDefault(w => w.to == X)?.remove(); m.way(S, n); m.way(n, X); return N;
    }
}

/// <summary>FgEarlyTailDup 1016b3f0 (ch14 14.24): when the last block in front of the exit holds one or two instructions, every way that leads there gets its own copy of them. Only for speed</summary>
public static class FgEarlyTailDup {
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.compare(a, b);
    const int LABEL = 0x1a;
    public static void run(Mem m) {
        if (m.T(0xdd08) == 0) return; var E = new Bl(m, m.u32(m.u32(m.func + 8) + 4)); var e = Airlock.last(E);
        if (!e.no) for (long r = m.u32(e.p + 0x30); r != 0; r = m.u32(r + 4)) if (m.tu(m.u32(r + 0x10)).op != 0x54d) { m.hit("tail: something jumps to the exit"); return; }
        var B = E.prev; var t = Airlock.begin(B); if (t.no || t.kind != LABEL || Airlock.last(B).kind is 0x11 or 0x13) return; while (t.kind == LABEL) t = t.next;
        int k = 0; for (var x = t; x.kind != 0x19; x = x.next) { if (x.kind == 0xe || x.kind == 0x15 && x.op == 0x555) { m.hit("tail: with a call"); return; } if (x.instr && x.op != 0x577) k++; }
        if (k is 0 or > 2) return; foreach (var p in B.from().Select(a => a.from).ToList()) if (p.first.next == p.end) { m.hit("tail: an empty block in front"); FlowGraph.merge(p, B); }
        int n = 0; foreach (var a in B.from().ToList()) { var x = Airlock.last(a.from); if (!x.no && ((x.bd & 8) != 0 || x.kind == 0x13)) { m.hit("tail: reached by a switch or a special jump"); return; } a.from.fl &= ~1L; n++; }
        if (n * k > 8) { m.hit("tail: too many copies"); return; }
        var L = new List<Tu>(); for (var x = t; x != B.end.prev; x = x.next) L.Add(x); foreach (var x in L) x.cut();
        while (true) {
            var a = B.from().FirstOrDefault(w => (w.from.fl & 1) == 0); if (a is null) return; var P = a.from; var x = Airlock.last(P); Tu at;
            if (P == B.prev) { if (!x.no && Airlock.sometimes(x)) { m.hit("tail: the block in front, behind its jump"); P = Airlock.put(a); } else m.hit("tail: the block in front"); at = P.end.prev; }
            else if (Airlock.always(x)) { m.hit("tail: in front of a jump"); at = x.prev; }
            else { m.hit("tail: on a conditional way"); P = Airlock.safe(a); at = P.first.next; if (at.kind != LABEL) at = at.prev; }
            n--; var from = n != 0 ? L.Select(y => copy(m, y)).ToList() : L; foreach (var y in from) { y.after(at); at = y; } P.fl |= 1;
        }
    }
    /// <summary>CopyUniqueList 1004b520: what a copy makes would be renamed; the values here are not linked to one instruction any more</summary>
    static Tu copy(Mem m, Tu x) {
        if (x.instr && x.dsts().Concat(x.srcs()).Any(o => o.kind is 1 or 2 && !o.sym.def.no)) throw new NotImplementedException("CopyOneUnique 1004b6b0: a linked temporary"); return new Expr(m).clone(x);
    }
}
