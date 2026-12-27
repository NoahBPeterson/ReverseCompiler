using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>GoptUpdateDataFlow 10156380: a sweep over the blocks comes to the head of a loop. What is known there also depends on the end of the loop, which the sweep has not seen yet: for a loop of up to 100 blocks the data flow is
/// calculated again for the whole loop, for a bigger one only the copies and facts nothing in the loop can end are handed on</summary>
public static class GoptUpdateDataFlow {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; Bl head = l.head, bottom = l.tail; bool small = bottom.id - head.id + 1 <= unchecked((int)(uint)m.glob(0x103e77c0)); if (m.u8(m.tls + 0xde58) != 0) conservative(l); look(l);
        if ((l.fl & 1) != 0) { m.hit("loop flow: irregular"); return; } if (small) { m.hit("loop flow: calculated again"); new Avail(m).all(head, bottom); return; } m.hit("loop flow: a big loop");
        var by = new Dictionary<long, Sy>(); foreach (var s in m.symbols()) if (s.cls != 0x10) by[s.id] = s; long still = m.u32(l.p + 0x34);
        bool stays(long n) { long e = m.u32(by[n].p + 0x1c); if (m.u32(e + 4) is not (0x510 or >= 0x53f and <= 0x544)) return false; for (var o = m.tu(m.u32(e + 0xc)); !o.no; o = o.next) if (o.kind is 1 or 2 ? !m.has(still, o.sym.id) : o.kind is not (>= 3 and <= 5 or 7 or 8)) return false; return true; }
        var known = m.members(m.u32(head.prev.p + 0x54)).Where(stays).ToList(); foreach (var a in head.from()) foreach (long n in known) m.put(m.u32(a.from.p + 0x54), n);
    }
    /// <summary>the blocks from the head to the bottom, as they stand in the list</summary>
    public static IEnumerable<Bl> body(Lp l) { for (var b = l.head; b != l.tail.next; b = b.next) yield return b; }
    /// <summary>GoptBuildConservativeReaching 101564e0: in the second sweep every copy into a value variable made anywhere in the loop may arrive at its head</summary>
    static void conservative(Lp l) {
        var m = l.m; foreach (var b in body(l)) foreach (var x in b.list()) if (x.instr && x.dst is { no: false, kind: 2 } d && m.u32(d.sym.p + 0x1c) != 0) m.put(m.u32(l.tail.p + 0x68), m.u32(x.p + 0x2c) is var v && v != 0 ? m.sy(v).id : d.sym.id);
    }
    /// <summary>GoptCheckLoop 101061d0: a loop that lost its way back, or that is entered from a block with a branch of its own, is no regular loop any more</summary>
    public static void look(Lp l) {
        var m = l.m; if ((l.fl & 1) != 0) return; if (!l.tail.to().Any(a => a.to == l.head)) l.fl |= 1;
        for (var x = l.pad.first; !x.no && x.kind != 0x1a; x = x.prev) if (x.instr) { if (x.kind == 0x11 && m.u32(x.p + 0x3c) == 0 && x.op != 0x54d && x.op is < 0x5bc or > 0x71c or 0x627 or 0x63f or 0x6ae or 0x6af) l.fl |= 1; return; }
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in GdfAvailableExpressions.check(a, b)) yield return s; string show(IEnumerable<long> s) => string.Join(" ", s.Order().Take(40));
        foreach (var x in b.blocks()) { var p = a.members(a.u32(x.p + 0x68)).ToHashSet(); var q = b.members(b.u32(x.p + 0x68)).ToHashSet(); if (!p.SetEquals(q)) yield return $"block {x.id} +68: only model {show(p.Except(q))}; only real {show(q.Except(p))}"; }
        long fa = a.u32(a.arg[0] + 0x4c), fb = b.u32(a.arg[0] + 0x4c); if (fa != fb) yield return $"loop flags: model {fa:x}, real {fb:x}";
    }
}

/// <summary>GoptLimitCsesFromLoop 1015c2f0: behind the bottom of a loop the second sweep lets nothing new out: on the ways out of the loop only copies stay known and what was known at its head already, without what the loop touches</summary>
public static class GoptLimitCsesFromLoop {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; altered(l); var copies = m.members(m.T(0xe2a8)).ToHashSet(); var keep = m.members(m.u32(l.head.p + 0x50)).Concat(copies).ToHashSet(); var gone = m.members(m.T(0xde14)).Where(n => !copies.Contains(n)).ToHashSet();
        for (long c = m.u32(l.p + 0x24); c != 0; c = m.u32(c + 4)) { long set = m.u32(m.u32(c) + 0x54); m.fill(set, m.members(set).Where(n => keep.Contains(n) && !gone.Contains(n)).ToList()); }
    }
    /// <summary>GoptCalcLoopAltered 1015ce40: everything a block of the loop touches</summary>
    public static void altered(Lp l) { var m = l.m; m.fill(m.T(0xde14), GoptUpdateDataFlow.body(l).SelectMany(b => m.members(m.u32(b.p + 0x4c))).ToHashSet()); }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in GdfAvailableExpressions.check(a, b)) yield return s; if (!a.members(a.T(0xde14)).SequenceEqual(b.members(b.T(0xde14)))) yield return "touched in the loop (T+de14)";
    }
}
