using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>GrgAvoidLousyLoadsInLoops 1016b740 (ch15 15.16): a variable others can reach that a loop may overwrite and does not mention does not stay in a register through the loop</summary>
public static class GrgAvoidLousyLoadsInLoops {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.sets(a, b, 0x34);
    public static void run(Mem m) => all(m, m.arg[1]);
    public static void all(Mem m, long loop) {
        for (; loop != 0; loop = m.u32(loop)) {
            all(m, m.u32(loop + 4)); if ((m.u32(loop + 0x4c) & 1) != 0) continue; HashSet<long> named = [], lost = []; long stop = m.u32(m.u32(loop + 0x14) + 4), head = m.u32(loop + 0x14);
            for (long b = m.u32(loop + 0x18); b != stop; b = m.u32(b + 4)) { named.UnionWith(m.members(m.u32(b + 0x2c))); named.UnionWith(m.members(m.u32(b + 0x30))); lost.UnionWith(m.members(m.u32(b + 0x34))); }
            lost.ExceptWith(named); lost.IntersectWith(m.members(m.T(0xdf28))); if (lost.Count > 0) { m.hit("a loop overwrites a variable it does not mention"); foreach (long k in lost) m.put(m.u32(head + 0x34), k); }
        }
    }
}

/// <summary>GrgPropagateSetsBackwards 1016a8c0 (15.17): live variables. +0x48 at the head, +0x4c at the end</summary>
public static class GrgPropagateSetsBackwards {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.sets(a, b, 0x48, 0x4c);
    public static void run(Mem m) {
        var B = m.blocks().ToList(); B.Reverse(); var into = B.ToDictionary(b => b.p, b => m.members(m.u32(b.p + 0x30)).ToHashSet()); var kill = B.ToDictionary(b => b.p, b => m.members(m.u32(b.p + 0x34)).ToHashSet()); var outof = B.ToDictionary(b => b.p, _ => new HashSet<long>());
        for (bool again = true; again;) { again = false; foreach (var b in B) { foreach (var w in b.to()) outof[b.p].UnionWith(into[w.to.p]); foreach (long k in outof[b.p]) if (!kill[b.p].Contains(k)) again |= into[b.p].Add(k); } }
        foreach (var b in B) { Grg.set(m, b.p + 0x48, into[b.p]); Grg.set(m, b.p + 0x4c, outof[b.p]); }
    }
}
/// <summary>GrgPropagateSetsForwards 1016afe0 (15.18): what may be in a register. +0x38 at the head, +0x3c at the end</summary>
public static class GrgPropagateSetsForwards {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.sets(a, b, 0x38, 0x3c);
    public static void run(Mem m) => all(m, m.arg[1] != 0);
    public static void all(Mem m, bool living) {
        var B = m.blocks().ToList(); HashSet<long> of(Bl b, long at) => m.members(m.u32(b.p + at)).ToHashSet(); var into = B.ToDictionary(b => b.p, _ => new HashSet<long>()); var outof = B.ToDictionary(b => b.p, b => of(b, 0x2c)); var kill = B.ToDictionary(b => b.p, b => of(b, 0x34)); var live = B.ToDictionary(b => b.p, b => of(b, 0x48));
        for (bool again = true; again;) { again = false; foreach (var b in B) { foreach (var w in b.from()) foreach (long k in outof[w.from.p]) if (!living || live[b.p].Contains(k)) into[b.p].Add(k); foreach (long k in into[b.p]) if (!kill[b.p].Contains(k)) again |= outof[b.p].Add(k); } }
        foreach (var b in B) { Grg.set(m, b.p + 0x38, into[b.p]); Grg.set(m, b.p + 0x3c, outof[b.p]); }
    }
}
/// <summary>GrgComputeMinimalSets 1016b690 (15.19): from here on +0x48 and +0x4c say what is in a register at the borders of a block</summary>
public static class GrgComputeMinimalSets {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.sets(a, b, 0x48, 0x4c);
    public static void run(Mem m) { foreach (var b in m.blocks()) foreach (var (to, with) in new[] { (0x48L, 0x38L), (0x4c, 0x3c) }) { var other = m.members(m.u32(b.p + with)).ToHashSet(); Grg.set(m, b.p + to, m.members(m.u32(b.p + to)).Where(other.Contains).ToList()); } }
}

/// <summary>AvoidAirlocks 1016b840 (15.20): one load in a block above instead of loads on several ways</summary>
public static class AvoidAirlocks {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.sets(a, b, 0x2c, 0x34, 0x48, 0x4c));
    public static void run(Mem m) {
        foreach (var b in m.blocks().Reverse().ToList()) {
            if (b.from().Count() < 2) continue;
            foreach (var w in b.from().ToList()) {
                var P = w.from; if (P.id >= b.id) continue; var have = m.members(m.u32(P.p + 0x4c)).ToHashSet(); var missing = m.members(m.u32(b.p + 0x48)).Where(k => !have.Contains(k)).ToList(); if (missing.Count == 0) continue;
                var D = above(m, b, P); if (D is null) continue; if (m.T(0x1073c) != 0) throw new NotImplementedException("ShouldExtendLiveness"); var S = new List<long>();
                foreach (long k in missing) {
                    var v = Grg.candidate(m, k); if (v.cls != 0xd && !free(m, k, b, D)) continue; S.Add(k); if (m.has(m.u32(D.p + 0x4c), k)) continue; m.hit("edges: a load in a block above");
                    foreach (long at in new[] { 0x4cL, 0x34, 0x2c }) m.put(m.u32(D.p + at), k); var x = Load.place(D, v); Load.enter(v, x);
                }
                if (S.Count > 0) { var seen = new HashSet<long>(); void extend(Bl t) { foreach (var a in t.from()) if (a.from != D && seen.Add(a.from.id)) { foreach (long k in S) { m.put(m.u32(a.from.p + 0x48), k); m.put(m.u32(a.from.p + 0x4c), k); } extend(a.from); } } extend(b); }
            }
        }
    }
    /// <summary>GrgFindNearestDominator 10053cc0: the last block every way to both goes through. When it holds a conditional jump only, the block in front of it</summary>
    static Bl above(Mem m, Bl b, Bl P) {
        Bl best = null; foreach (var d in m.blocks()) if (b.under(d) && P.under(d) && (best is null || d.id > best.id)) best = d; if (best is null || best.id >= b.id) return null; for (var d = b.prev; !d.no; d = d.prev) if (d.id == best.id) { best = d; break; }
        var x = best.end.prev; if (x.kind == Grg.BRANCH && x.prev.kind == 0x19 && !x.src.next.no) { m.hit("edges: a block with a jump only"); best = best.prev; } return best;
    }
    /// <summary>CanExtendLiveness 1016ba50: nothing on the ways between writes it</summary>
    static bool free(Mem m, long k, Bl b, Bl D) {
        var seen = new HashSet<long>(); bool walk(Bl t) { foreach (var a in t.from()) { var s = a.from; if (s == D) { if (m.u32(D.p + 0x58) is var x && x != 0 && m.has(x, k)) return false; } else if (seen.Add(s.id)) { if (m.has(m.u32(s.p + 0x34), k)) return false; if (!walk(s)) return false; } } return true; } return walk(b);
    }
}

/// <summary>loads of register candidates (0x518) and where they go</summary>
public static class Load {
    /// <summary>GetEnterInsertPoint 1016bc80 (15.24): the tuple in front of which a load at the end of a block goes. Loading a constant may destroy the flags, so it stands in front of what sets them</summary>
    public static Tu place(Bl b, Sy v) {
        var m = b.m; var x = b.end.prev; while (x.kind == 0x1b) x = x.prev;
        if (x.kind != 0xf) {
            if (x.kind is not (0x11 or 0x13)) x = x.next;
            else if (v.cls == 0xd) { var y = x.prev; while (y.op == 0x518) y = y.prev; if (y.instr && !y.dst.no && y.dst.next.no && y.dst.kind == Grg.REG && y.dst.sym.cls == 3 && !y.dst.sym.def.no) { m.hit("load: in front of what sets the flags"); x = y; } }
        }
        var l = x; if (!x.instr) { l = x.prev; while (!l.no && !l.instr) l = l.prev; if (l.no) { l = x.next; while (!l.instr) l = l.next; } } line(m, l.line);
        if (x.kind == Grg.BRANCH && (m.u32(x.p + 0x3c) != 0 || x.op == 0x54d || x.op > 0x5bb && x.op < 0x71d && x.op is not (0x627 or 0x63f or 0x6ae or 0x6af))) { var d = x.src.next.sym.def; if (v.cls == 0xd || !written(d, x, v)) { m.hit("load: in front of the compare"); x = d; } else m.hit("load: written behind the compare"); }
        near(x); return x;
    }
    /// <summary>ItfDefInRange 1016c3c0</summary>
    static bool written(Tu from, Tu to, Sy v) {
        var m = v.m; if (m.T(0xebdc) != 0) throw new NotImplementedException("ItfPartialInterf with places on the stack");
        for (var x = from; x != to.next; x = x.next) if (x.instr) foreach (var o in x.dsts()) if (o.kind is Grg.REG or Grg.SYM ? (o.phys.no || o.phys.cls == 2 || o.kind == Grg.SYM) && o.sym.@base == v.@base && (o.sym == v || Grg.over(o.sym, v)) : o.kind is Grg.INDIR or Grg.SETS && m.inside(o.kind == Grg.INDIR ? o.aset : m.u32(o.p + 0x24)).Any(s => s == v)) return true;
        return false;
    }
    public static void line(Mem m, long n) { m.line = n; if (n != 0) m.w32(m.tls + 0xdcb0, n + m.u32(m.func + 0x48)); }
    /// <summary>GrgSetLineNum 1016be40</summary>
    static void near(Tu x) { var l = x; while (!l.no && l.line == 0) l = l.prev; if (l.no) { l = x; while (!l.no && l.line == 0) l = l.next; } if (l.no) { x.line = 0; l = x; } line(x.m, l.line); }
    static long type(Sy v) { long t = v.type; return t == v.m.glob(0x103fa628) ? v.m.glob(0x103fa62c) : t; }
    /// <summary>CmdInsertEnter 100ce5b0 (15.26)</summary>
    public static Tu enter(Sy v, Tu at, long into = 0) {
        var m = v.m; Tu s; long t; if (v.cls == 0xd) { t = type(v); var c = m.tu(m.u32(v.p + 0x2c)); s = c.kind == Grg.CONST ? m.num(t, c.val) : m.copy(c); } else { v = Grg.stands(v); t = type(v); s = m.make(Grg.SYM, v.cls is >= 3 and <= 6 ? 0x4fc : 0x4fd, t); s.sym = v; }
        var d = m.make(Grg.REG, 0x4fb, t); m.w32(d.p + 0x24, v.p); m.w32(d.p + 0x28, into == 0 ? Grg.mark(m) : into); return m.ins(0x518, t, d, at, s);
    }
}

/// <summary>Enterloads 100cd7a0 (15.31): a candidate is in its register from its first load or definition in the block on. A definition nobody reads from the register goes back to memory</summary>
public static class Enterloads {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.sets(a, b, 0x48, 0x4c)).Concat(written(a, b));
    static IEnumerable<string> written(Mem a, Mem b) { var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id); long n(Sy v) => Grg.record(v) is var r && r != 0 ? v.m.u32(r + 8) : 0; foreach (var v in a.symbols()) if (v.cls != 0x10 && B.TryGetValue(v.id, out var w) && n(v) != n(w)) yield return $"writes of {v.id}: model {n(v)}, real {n(w)}"; }
    public static void run(Mem m) {
        for (var b = m.blocks().First(); !b.no; b = b.next) {
            edges(b, false); var inside = m.members(m.u32(b.p + 0x48)).ToHashSet(); var open = new SortedSet<long>(); void lose(Sy v) { if (v.@base.part.no) return; foreach (var y in Grg.parts(v)) if (y != v && Grg.over(v, y) && Grg.number(y) is var k && k != 0) inside.Remove(k); }
            for (var x = b.first.next; x != b.end; x = x.next) {
                if (!x.instr) continue; Load.line(m, x.line); if ((x.kind == 0x14 || x.op is 0x548 or 0x54a) && x.op is 0x548 or 0x56f or 0x571 or 0x573 or 0x575 or 0x576 or 0x57e or 0x586 or 0x587 or 0x589) inside.Clear();
                foreach (var o in x.srcs().ToList()) if (Grg.open(o)) {
                    var v = Grg.stands(o.sym); long k = Grg.number(v); if (inside.Contains(k)) { open.Remove(k); continue; } if (open.Contains(k)) { m.hit("loads: read again behind a loss"); undo(v, x); Load.line(m, x.line); }
                    open.Remove(k); inside.Add(k); open.Add(k); var y = Load.enter(v, x); open.Remove(k); vectors(y, v, inside, open); m.w32(Grg.record(v) + 0x10, y.p);
                }
                foreach (var o in x.dsts().ToList()) switch (o.kind) {
                    case Grg.REG: {
                        if (!Grg.open(o)) break; var v = Grg.stands(o.sym); long k = Grg.number(v); if (open.Contains(k)) { m.hit("loads: written again, never read"); undo(v, x); Load.line(m, x.line); } else if ((o.fl & 0xf) == 0) open.Add(k);
                        inside.Add(k); long r = Grg.record(v); m.w32(r + 0x10, x.p); if (x.op == 0x518) break; m.w32(r + 8, m.u32(r + 8) + 1); lose(v); break;
                    }
                    case Grg.SYM: if (Grg.number(o.sym) is var n && n != 0) inside.Remove(n); lose(o.sym); break;
                    case Grg.INDIR: reach(o.aset); break;
                    case Grg.SETS: if (ReachingOccurGenKill.direction(x, o) != -1) reach(m.u32(o.p + 0x24)); break;
                }
            }
            open.ExceptWith(m.members(m.u32(b.p + 0x4c))); foreach (long k in open) { m.hit("loads: not needed behind the block"); undo(Grg.candidate(m, k), m.tu(0)); }
            if (open.Count > 0) { var l = b.end.prev; while (!l.instr && l.kind != 0x19) l = l.prev; Load.line(m, l.line); } m.w32(b.p + 0x40, 0); m.w32(b.p + 0x44, 0);
            void reach(long set) { foreach (var v in m.inside(set)) if (Grg.record(v) is var r && r != 0) foreach (long k in m.members(m.u32(r + 4))) inside.Remove(k); }
        }
    }
    /// <summary>GrgAirlockEnterloads 100cdf60 (15.32): the loads that are needed on the ways into a block</summary>
    public static void edges(Bl b, bool registers) {
        var m = b.m; if (b.from().Count() < 2) return; if (registers) throw new NotImplementedException("loads of registers on edges"); Bl last = null;
        foreach (var w in b.from().ToList()) {
            var P = w.from; var have = m.members(m.u32(P.p + 0x4c)).ToHashSet(); var missing = m.members(m.u32(b.p + 0x48)).Where(k => !have.Contains(k)).ToList(); if (missing.Count == 0) continue; var N = P;
            if (P.to().Count() > 1 || (P.fl & 0x1000000) != 0) {
                if (last is not null && last.list().Where(x => x.op == 0x518).Select(x => Grg.number(x.dst.sym)).ToHashSet().SetEquals(missing)) {
                    m.hit("edges: a block is used again"); var goal = b.first.next; while (goal.kind == 0x1b) goal = goal.next; Tu j = m.tu(0);
                    for (var t = P.end.prev; !t.no; t = t.prev) { if (t.kind is 0x11 or 0x13) j = target(t, goal); if (!j.no || t.kind is not (0x11 or 0x13 or 0x1b)) break; }
                    var l = last.first.next; while (l.kind == 0x1b) l = l.next; if (l.kind != 0x1a) { l = m.label(last.first, last); l.line = last.first.line; } if (j.kind == 0x11) j.lead(l); else j.leadCase(l); w.remove(); m.way(P, last); continue;
                }
                m.hit("edges: a new block"); N = last = Airlock.put(w); var both = m.members(m.u32(b.p + 0x48)).Where(have.Contains).ToList(); Grg.set(m, N.p + 0x48, both); Grg.set(m, N.p + 0x4c, both); m.w16(N.p + 0xbe, m.u16(b.p + 0xbe)); N.fl |= 0x200; m.w32(N.p + 0xac, m.u32(b.p + 0xac));
            } else m.hit("edges: at the end of the block in front");
            foreach (long k in missing) { var v = Grg.candidate(m, k); var y = Load.enter(v, Load.place(N, v)); y.dst.fl |= 0x20000; } foreach (long k in missing) m.put(m.u32(N.p + 0x4c), k);
        }
    }
    /// <summary>FgIsTransferTarget 100485d0</summary>
    static Tu target(Tu x, Tu goal) {
        var m = x.m; if (x.kind == 0x11) return x.label() == goal ? x : m.tu(0); if (m.u32(x.p + 0x3c) == goal.p) return x; for (var c = m.tu(m.u32(x.p + 0x40)); !c.no; c = m.tu(m.u32(c.p + 4))) if (m.u32(c.p + 0x18) == goal.p) return c; return m.tu(0);
    }
    /// <summary>UndoRegCandidate 100ce260 (15.33): the last time the candidate was in its register was of no use</summary>
    static void undo(Sy v, Tu here) {
        var m = v.m; var x = m.tu(m.u32(Grg.record(v) + 0x10)); bool mine(Tu o) => o.kind == Grg.REG && (o.sym == v || !o.phys.no && o.phys.cls == 2 && m.u32(o.sym.p + 0x3c) == v.p); Tu o;
        if (x.op == 0x518) { var y = x.next; while (!y.no && !y.srcs().Any(mine)) y = y.next; if (y == here || y.no) return; m.hit("undo: a load"); x.remove(); x = y; o = y.srcs().First(mine); }
        else {
            o = x.dsts().First(mine); if ((o.fl & 0xf) != 0) return; long r = Grg.record(v); m.w32(r + 8, m.u32(r + 8) - 1);
            if (v.cls == 3 && v.def.no && v.@base.part.no && o == x.dst && o.next.no && (m.u8(v.p + 0xa) & 2) == 0 && dead(x)) { m.hit("undo: a calculation nobody reads"); x.remove(); return; }
        }
        Load.line(m, x.line); if (v.cls == 0xd) { m.hit("undo: a constant"); Grg.constant(x, o, v); return; } m.hit("undo: a variable"); Grg.memory(o); bool own = (o.fl & 0x80) == 0; new Lowering(m).legal(x); if (own) Grg.fit(x);
    }
    /// <summary>CanRemoveDeadDef 101a6130 (15.33a)</summary>
    static bool dead(Tu x) {
        var m = x.m; bool read(Tu from, Sy v) { for (var y = from; y.instr; y = y.prev) if (y.srcs().Any(s => s.kind == Grg.REG && s.sym == v)) return true; return false; } bool wild(Tu o) => o.kind is >= 1 and <= 6 && (o.fl & 0x100) != 0;
        foreach (var o in x.srcs()) {
            if (wild(o)) return false; if (o.kind != Grg.REG) continue; if (o.phys.no || o.phys.cls == 1) return false; if (o.phys.cls == 2) { if (!read(x.prev, o.sym)) return false; continue; }
            var d = o.sym.def; if (!d.dst.next.no) return false; foreach (var s in d.srcs()) { if (wild(s)) return false; if (s.kind == Grg.REG && (!s.phys.no && s.phys.cls != 2 || !read(d.prev, s.sym))) return false; }
        }
        foreach (var o in x.srcs().ToList()) if (o.kind == Grg.REG && !o.phys.no) { if (o.phys.cls == 3) o.sym.def.remove(); else if (o.phys.cls == 1) throw new NotImplementedException("CanRemoveDeadDef: a dead mark"); } return true;
    }
    /// <summary>ExtractSubreg 100cc9a0 (15.34): when a vector that holds the variable is in a register, it comes from there</summary>
    static void vectors(Tu y, Sy v, HashSet<long> inside, SortedSet<long> open) {
        var m = v.m; var s = y.src; if (s.kind != Grg.SYM || v.@base.part.no) return; long n = s.size, k = s.type >> 12 & 0x1f; bool wide(long t) => Grg.vector(t) || t is 0xc020 or 0xd020 or 0xe020; bool whole = (y.type >> 12 & 0x1f) is >= 1 and <= 4;
        if (!(k is >= 1 and <= 5 || Grg.vector(s.type))) return;
        foreach (var p in Grg.parts(v)) {
            var w = Grg.stands(p); if (!(w.size >= 16 && wide(w.type) && v.size < w.size && w.off <= v.off && v.off + v.size <= w.off + w.size && (v.off - w.off) % n == 0 && inside.Contains(Grg.number(w)))) continue;
            long far = v.off - w.off, K = whole ? 0xe : n >= 16 ? k : n == 8 ? 0xd : 0xc, T = K << 12 | 16, B = K << 12 | 32, C = m.glob(0x103e8168); Tu all(long t) { var o = m.make(Grg.REG, 0x4fb, t); m.w32(o.p + 0x24, w.p); m.w32(o.p + 0x28, Grg.mark(m)); return o; } Tu num(long c) => m.num(C, c); Tu temp(long t) { var q = m.temp(t); var o = m.reg(t, q); o.phys = q; return o; }
            Tu made(long op, long t, Tu d, params Tu[] src) { var z = m.ins(op, t, d, y, src); if (z.dst.sym.def.no) z.dst.sym.def = z; return z; } Tu t, r; string from = w.size > 16 ? far >= 16 ? "the upper half of 32 bytes" : "the lower half of 32 bytes" : "a vector";
            if (w.size <= 16) { r = all(T); t = temp(T); made(Lowering.by(T, true), T, t, r); }
            else if (far >= 16) { far -= 16; t = temp(T); r = made(0x30f, T, t, all(B), num(1)).dst; }
            else { var c = temp(B); made(Lowering.by(B, true), B, c, all(B)); t = temp(T); var z = made(Lowering.by(T, true), T, t, c); m.recast(z.src, T); r = z.dst; }
            open.Remove(Grg.number(w)); open.Remove(Grg.number(v)); long i = far / n; bool four = m.u8(m.T(0x850) + 0x363) != 0, three = m.u8(m.T(0x850) + 0x364) != 0; m.hit($"loads: {n} bytes{(whole ? "" : ", real")} out of {from}, {(i == 0 ? "the first" : "further up")}");
            void pick(long op, long at) { y.replace(y.src, t); y.op = op; y.append(num(at)); }
            if (i != 0) switch (n) {
                case 1: if (four) { pick(0x250, i); return; } made(0x1e9, T, m.copy(t), m.copy(t), num(i)); break;
                case 2: pick(0x1b2, i); return;
                case 4: if (whole) { if (four) { pick(0x251, i); return; } made(0x1e9, T, m.copy(t), m.copy(t), num(4 * i)); } else made(0x28d, T, m.copy(t), m.copy(three ? r : t), m.copy(r), num(i * 0x55)); break;
                case 8: if (whole) { if (four) { pick(0x252, 1); return; } made(0x1e9, T, m.copy(t), m.copy(t), num(8)); } else made(0x2a8, T, m.copy(t), m.copy(three ? r : t), m.copy(r)); break;
            }
            if (n < 4) { var z = made(0x13e, C, temp(C), m.copy(t)); m.recast(z.src, m.glob(0x103e8198)); m.recast(y.replace(s, m.copy(z.dst)), y.type); y.op = 0x13b; return; }
            m.recast(y.replace(s, m.copy(t)), K << 12 | n); y.op = new Lowering(m).move(y.src); return;
        }
    }
}
