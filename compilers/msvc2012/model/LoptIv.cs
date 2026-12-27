using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>what all parts of the loop optimizer ask</summary>
public static class Counters {
    public static bool variable(Tu o) => !o.no && o.kind is 1 or 2; public static bool free(Tu o) => variable(o) && o.sym.def.no;
    /// <summary>LoptIsRegionConstant 10111530: has it the same value in every pass?</summary>
    public static bool stays(Tu o) { var m = o.m; if (o.kind is 3 or 4 or 7 or 8) return true; if (o.kind != 2) return false; var v = o.sym; return (m.u8(v.p + 0x3a) & 2) != 0 || v.def.no && !m.has(m.T(0xde14), v.id) && (v.cls != 3 || m.has(m.T(0xde28), v.id)); }
    /// <summary>LoptIsInductionVariable: is it in the set of the loop's counters (T+dd8c)?</summary>
    public static bool counter(Tu o) => variable(o) && o.m.has(o.m.T(0xdd8c), o.sym.id);
    /// <summary>LoptIsInductionVariableSafe 1010ffa0: a counter with a value of its own, or one that is wanted from in front of the loop</summary>
    public static bool safe(Tu o) => counter(o) && (o.m.u32(o.sym.p + 0x1c) != 0 || o.m.has(o.m.T(0xde18), o.sym.id));
    public static IEnumerable<Sy> parts(Sy v) { for (var y = v.@base; !y.no; y = y.part) yield return y; } public static bool overlap(Sy a, Sy b) => a.off < b.off + b.size && b.off < a.off + a.size;
    /// <summary>MakeHshBinary 100cecb0, MakeHshUnary 1017cf20: an instruction whose result is the value variable of what it calculates</summary>
    public static Tu made(Values V, long op, long type, Tu at, params Tu[] src) { var E = V.enter(op, type, src.Select(V.part).ToArray()); V.enlist(E); return at.m.ins(op, type, V.leaf(E, type), at, src); }
    /// <summary>LoptClearInductionVariable 101116b0: no counter, with all parts of its variable; one that has to stay a counter (T+ddb8) stays</summary>
    public static bool clear(Mem m, Sy v) { if (m.has(m.T(0xddb8), v.id)) return false; foreach (var y in parts(v)) m.take(m.T(0xdd8c), y.id); return true; }
    public static IEnumerable<string> sets(Mem a, Mem b, params long[] at) { foreach (long f in at) { var p = a.members(a.T(f)).ToList(); var q = b.members(b.T(f)).ToList(); if (!p.SequenceEqual(q)) yield return $"T+{f:x}: only model {string.Join(" ", p.Except(q).Take(20))}; only real {string.Join(" ", q.Except(p).Take(20))}"; } }
}

/// <summary>LoptInit 1015bbf0: marks of an earlier loop go; -i is written as i * -1 and c - i as i * -1 + c, so that they can be counters themselves; two pairs of block marks hold the instructions made for trial</summary>
public static class LoptInit {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; m.w8(m.tls + 0xdde0, 1); m.w32(m.tls + 0xde70, 0); var V = new Values(m);
        foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list().ToList()) {
            x.bd &= 0xbb; if (m.u8(x.p + 0x25) is 7 or 8 or 0xa or 0xb) m.w8(x.p + 0x25, 0); if (x.op is not (0x516 or 0x52d) || x.cls != 1) continue;
            if (x.op == 0x516) { if (x.effect(true)) continue; m.hit("loop: -i"); var n = Counters.made(V, 0x52e, x.type, x, x.src, m.num(x.type, -1)); n.line = x.line; x.replace(x.src, n.dst); }
            else { var c = x.src; if (!Counters.stays(c) || Counters.stays(c.next) || x.effect(true)) continue; m.hit("loop: c - i"); var n = Counters.made(V, 0x52e, x.type, x, c.next, m.num(x.type, -1)); n.line = x.line; var k = Counters.made(V, 0x52c, x.type, x, n.dst, c); k.line = x.line; var s = x.replace(c, k.dst); x.drop(s.next); }
            x.op = 0x510; V.assign(x, true);
        }
        if (V.stale) V.union(); foreach (long f in new[] { 0x28L, 0x2c, 0x30 }) m.w32(l.p + f, 0); m.w32(m.tls + 0xddfc, 0); m.w32(m.tls + 0xde00, 0x2008);
        foreach (long f in new[] { 0xdde4L, 0xddec }) { Tu a = m.make(0x19, 0x591, 0), z = m.make(0x19, 0x591, 0); a.next = z; z.prev = a; m.w32(m.tls + f, a.p); m.w32(m.tls + f + 4, z.p); }                    // LoptCalcInit 1015be50, LoptScratchInit 1015be10
    }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b);
}

/// <summary>LoptFindNonInductionVariables 100d2990: T+dd9c = what cannot be a counter, T+dda0 = whose copies are not passed on, T+ddbc = what is read in the loop</summary>
public static class LoptFindNonInductionVariables {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; HashSet<long> no = m.members(m.T(0xdd9c)).ToHashSet(), held = m.members(m.T(0xdda0)).ToHashSet(), read = m.members(m.T(0xddbc)).ToHashSet(), set = [], done = []; var name = new Dictionary<long, Sy>();
        void touched(Tu o) { long n = o.kind == 6 ? o.aset : o.kind == 0xb ? m.u32(o.p + 0x24) : -1; if (n < 0 || !done.Add(n)) return; foreach (var v in m.inside(n)) foreach (var y in Counters.parts(v)) no.Add(y.id); }
        void whole(Tu o) { if (Counters.variable(o)) foreach (var y in Counters.parts(o.sym)) if (Counters.overlap(y, o.sym)) { no.Add(y.id); held.Add(y.id); } }
        foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list()) {
            if (!x.instr || m.u8(x.p + 0x25) == 0x12) continue;
            foreach (var o in x.srcs()) { touched(o); if (Counters.free(o)) { read.Add(o.sym.id); name[o.sym.id] = o.sym; if (o.isvolatile) no.Add(o.sym.id); } }
            foreach (var o in x.dsts()) { touched(o); if (Counters.free(o)) { set.Add(o.sym.id); name[o.sym.id] = o.sym; if (o.isvolatile || o.effectOfSetting() || b.loop != l) no.Add(o.sym.id); } }
            if (x.op == 0x510 && x.cls is 6 or 7) { whole(x.src); whole(x.dst); } if (x.op == 0x524) whole(x.src); if (x.kind == 0x10) foreach (var o in x.srcs().Skip(1).Take(2)) if (Counters.variable(o)) no.Add(o.sym.id);
        }
        foreach (long n in read.Order().ToList()) {
            if (!name.TryGetValue(n, out var s)) continue; foreach (var p in Counters.parts(s)) {
                if (!read.Contains(p.id) && !set.Contains(p.id) || p != s && !Counters.overlap(p, s) || p.off == s.off) continue; no.Add(n); held.Add(n);
                if (!GrgIdentifyCandidates.register(m, p.type)) continue; no.Add(p.id); held.Add(p.id); foreach (var y in Counters.parts(s)) if (y != p && Counters.overlap(y, p) && GrgIdentifyCandidates.register(m, y.type)) { no.Add(y.id); held.Add(y.id); }
            }
        }
        m.fill(m.T(0xdd9c), no); m.fill(m.T(0xdda0), held); m.fill(m.T(0xddbc), read);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Counters.sets(a, b, 0xdd9c, 0xdda0, 0xddbc);
}

/// <summary>LoptFindInductionVariables 1010fba0: T+dd8c = the counters of the loop: variables that are only set by copies of counters and by adding something that stays the same</summary>
public static class LoptFindInductionVariables {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static bool at(Lp l) {
        var m = l.m; long C = m.T(0xdd8c); m.fill(m.T(0xddb8), m.members(C).ToList());                    // what is a counter already (made by the loop optimizer itself) stays one
        foreach (var b in GoptUpdateDataFlow.body(l)) if (b.loop == l) foreach (var x in b.list()) {
            long k = m.u8(x.p + 0x25); if (!(x.op == 0x510 && k is not (1 or 0xe) || x.op is 0x52c or 0x52d) || k == 0x12 || x.cls is not (>= 1 and <= 4)) continue;
            if (x.dst is { kind: 2 } d && (d.fl & 0x20000) == 0 && (m.u8(d.sym.p + 0x3a) & 2) == 0) m.put(C, d.sym.id);
        }
        foreach (long n in m.members(m.T(0xdd9c)).ToList()) m.take(C, n);
        do { for (bool more = true; more;) { more = false; foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list()) more |= loses(m, C, x); } } while (LoptCheckEquivClassVars.at(l));
        return LoptCanonInductionVariables.at(l);
    }
    static bool loses(Mem m, long C, Tu x) {
        if (x.op == 0x510) return Counters.counter(x.dst) && !Counters.safe(x.src) && Counters.clear(m, x.dst.sym);
        if (x.op is 0x52c or 0x52d) {
            if (!Counters.counter(x.dst)) return false; Tu a = x.src, b = a.next; bool i = Counters.safe(a), c = Counters.stays(a), j = Counters.safe(b), d = Counters.stays(b);
            return (!i && !c || !j && !d || c && d || i && j || x.op == 0x52d && !i) && Counters.clear(m, x.dst.sym);
        }
        if (!x.instr || x.dst is not { no: false, kind: 2 } t || !t.sym.def.no || !m.has(C, t.sym.id)) return false; m.take(C, t.sym.id); return true;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b).Concat(Counters.sets(a, b, 0xdd8c)).Concat(a.T(0xdd88) != b.T(0xdd88) ? [$"T+dd88: model {a.T(0xdd88):x}, real {b.T(0xdd88):x}"] : []);
}

/// <summary>LoptCheckEquivClassVars 1015c110, 1015c28e, 102a01e0: only one counter of a loop may also be read or set through a part of itself that starts at the same place (T+dd88); of two the one that is read more often stays a counter</summary>
public static class LoptCheckEquivClassVars {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    static int count(Mem m, long cells) { int n = 0; for (; cells != 0; cells = m.u32(cells)) n++; return n; }
    public static bool at(Lp l) {
        var m = l.m; long C = m.T(0xdd8c); m.w32(m.tls + 0xdd88, 0xffffffff); var by = new Dictionary<long, Sy>(); foreach (var s in m.symbols()) if (s.cls != 0x10) by[s.id] = s;
        foreach (long n in m.members(C).ToList()) {
            var s = by[n]; foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) {
                if (o.kind != 2 || o.sym.@base != s.@base || o.sym == s || o.sym.off != s.off) continue; long p = m.T(0xdd88); if (p == 0xffffffff || p == n) { m.w32(m.tls + 0xdd88, n); continue; }
                m.hit("counters: two with parts"); if (count(m, m.u32(by[p].p + 0x60)) < count(m, m.u32(s.p + 0x60))) { m.take(C, p); m.w32(m.tls + 0xdd88, n); } else m.take(C, n); return true;
            }
        }
        return false;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptFindInductionVariables.check(a, b);
}

/// <summary>LoptCanonInductionVariables 1017cd40: a part of a counter that is read is written as a conversion of the whole counter</summary>
public static class LoptCanonInductionVariables {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static bool at(Lp l) {
        var m = l.m; bool any = false; var V = new Values(m);
        foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list().ToList()) {
            if (!x.instr) continue; bool here = false;
            foreach (var o in x.srcs()) {
                if (o.kind != 2) continue; var v = o.sym; foreach (var p in Counters.parts(v)) {
                    if (p == v || p.off > v.off || v.off + v.size > p.off + p.size || !m.has(m.T(0xdd8c), p.id)) continue; here = true;
                    if (p.size == v.size) { m.hit("counters: a part of the same size"); break; } m.hit("counters: a part becomes a conversion"); var w = m.copy(o); w.sym = p; w.type = p.type; if ((p.type >> 12 & 0x1f) is 6 or 7) { m.hit("counters: a part of a structure"); w.sym = m.part(p, 0, 0x2000 | p.size, p.size); w.type = 0x2000 | p.size; }
                    var t = Counters.made(V, 0x514, o.type, x, w); t.line = x.line; o.sym = t.dst.sym; break;
                }
            }
            if (here) { new Sweep(m).rehash(x, false, false, false, false); any = true; }
        }
        if (V.stale) V.union(); return any;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptFindInductionVariables.check(a, b);
}

/// <summary>LoptCalcDefUse 1010e380: for every counter the instructions of the loop that set it (+0x5c) and that read it (+0x60), the last one first; cells: +0 next, +4 the instruction</summary>
public static class LoptCalcDefUse {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static void at(Lp l) {
        var m = l.m; var C = m.members(m.T(0xdd8c)).ToHashSet(); if (C.Count == 0) return; foreach (var s in m.symbols()) if (s.cls != 0x10 && C.Contains(s.id)) { m.w32(s.p + 0x5c, 0); m.w32(s.p + 0x60, 0); }
        void cell(Sy s, long at, Tu x) { long c = m.alloc(8); m.w32(c, m.u32(s.p + at)); m.w32(c + 4, x.p); m.w32(s.p + at, c); }
        foreach (var b in GoptUpdateDataFlow.body(l)) foreach (var x in b.list()) {
            if (!x.instr || m.u8(x.p + 0x25) is 1 or 2 or 0x12) continue; foreach (var o in x.srcs()) if (Counters.variable(o) && C.Contains(o.sym.id)) cell(o.sym, 0x60, x); foreach (var o in x.dsts()) if (Counters.variable(o) && C.Contains(o.sym.id)) cell(o.sym, 0x5c, x);
        }
    }
    public static IEnumerable<Tu> cells(Mem m, long c) { for (; c != 0; c = m.u32(c)) yield return m.tu(m.u32(c + 4)); }
    public static IEnumerable<string> check(Mem a, Mem b) {
        Dictionary<long, int> place(Mem m) { var d = new Dictionary<long, int>(); int i = 0; foreach (var x in m.list()) d[x.p] = i++; return d; } var A = place(a); var B = place(b); var S = b.symbols().Where(s => s.cls != 0x10).ToDictionary(s => s.id);
        string row(Mem m, Dictionary<long, int> P, long c) => string.Join(" ", cells(m, c).Select(x => P.TryGetValue(x.p, out int i) ? i.ToString() : "?")); var C = a.members(a.T(0xdd8c)).ToHashSet();
        foreach (var s in a.symbols()) if (s.cls != 0x10 && C.Contains(s.id) && S.TryGetValue(s.id, out var t)) foreach (long f in new[] { 0x5cL, 0x60 }) if (row(a, A, a.u32(s.p + f)) is var p && row(b, B, b.u32(t.p + f)) is var q && p != q && !p.Contains('?')) yield return $"counter {s.id} +{f:x}: model {p}, real {q}";
    }
}
