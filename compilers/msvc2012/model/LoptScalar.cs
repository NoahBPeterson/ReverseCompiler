using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoptScalarReplace 1015a0d0: a place in memory with an address that stays the same is kept in a new variable while the loop runs, when it is read or written on every way through the loop and nothing else in the loop may write it.
/// It is loaded in front of the loop; the store goes behind the loop, or stays in it when something else may read the place</summary>
public static class LoptScalarReplace {
    const long COPY = 0x510, LOAD = 0x512;
    public static void run(Mem m) => at(new Lp(m, m.arg[0]));
    public static bool at(Lp l) {
        var m = l.m; if (l.pad.no || l.sink.no) return false; var V = new Values(m); long entry(Sy v) => m.u32(v.p + 0x1c); var X = GoptUpdateDataFlow.body(l).SelectMany(b => b.list()).Where(x => x.instr).ToList(); var W = new SortedDictionary<long, Sy>();
        void want(Tu o) { var M = o.sym; if (M.no || entry(M) == 0) return; var b = m.tu(m.u32(entry(M) + 0xc)); if (!Counters.stays(b) || !GrgIdentifyCandidates.register(m, M.type)) return; foreach (var s in b.kind == 7 ? new[] { M } : [b.sym, M]) { W[s.id] = s; m.w32(s.p + 0x5c, 0); m.w32(s.p + 0x60, 0); } }
        foreach (var x in X) { if (x.op == COPY && x.dst.kind == 6) want(x.dst); if (x.op == LOAD && x.src.kind == 6) want(x.src); } if (W.Count == 0) return false;
        var loads = new Dictionary<long, List<(Tu x, Tu o)>>(); var stores = new Dictionary<long, List<(Tu x, Tu o)>>(); void drop(Sy s) { W.Remove(s.id); loads.Remove(s.id); stores.Remove(s.id); }
        void look(Tu x, Tu o, bool target) {
            if (Counters.variable(o)) { if (!W.ContainsKey(o.sym.id) || (o.fl & 0x80) != 0) return; m.hit("scalar: the address itself is used"); drop(o.sym); for (long c = m.u32(o.sym.p + 0x3c); c != 0; c = m.u32(c)) drop(m.sy(m.u32(c + 8))); return; }
            if (o.kind != 6 || !W.ContainsKey(o.sym.id)) return; if (x.op != (target ? COPY : LOAD) || x.effect(true)) { drop(o.sym); return; } var to = target ? stores : loads; if (!to.TryGetValue(o.sym.id, out var L)) to[o.sym.id] = L = []; L.Insert(0, (x, o));
        }
        foreach (var x in X) { foreach (var o in x.srcs()) look(x, o, false); foreach (var o in x.dsts()) look(x, o, true); }
        var calc = new LoptCalc(m, l); var bottom = l.tail.end; bool changed = false, only = false;
        foreach (var M in W.Values.ToList()) {
            if (entry(M) is var e && (e == 0 || m.u32(e + 4) != 0x4fe)) continue; var L = loads.GetValueOrDefault(M.id) ?? []; var S = stores.GetValueOrDefault(M.id) ?? []; var all = L.Concat(S).ToList(); if (all.Count == 0) continue;
            var place = m.copy(all[0].o); foreach (var (_, o) in all) o.kind = 5; bool always = all.Any(c => calc.dominates(c.x, bottom)), write = false, read = false;
            if (always) for (var x = l.head.first; x != bottom.next; x = x.next) if (x.instr) { write |= x.dsts().Any(d => d.meets(place)); read |= x.srcs().Any(s => s.meets(place)); } foreach (var (_, o) in all) o.kind = 6; if (!always || write) continue;                    // ItfWithOperandInRange 101595f0
            if (S.Count == 0) only = true; var v = m.variable(M.type).sym; m.w16(v.p + 0x3a, m.u16(v.p + 0x3a) | 0x80); m.put(m.T(0xdd98), v.id); m.put(m.T(0xde14), v.id); v.bb |= 4; Tu me() => V.leaf(v, v.type); changed = true; m.hit($"scalar: {(L.Count > 0 ? "read" : "")} {(S.Count > 0 ? read ? "written, the store stays" : "written" : "")}");
            Tu from = m.tu(0), to = m.tu(0); foreach (var (x, o) in L) { if (from.no) from = m.copy(o); x.replace(o, me()); x.op = COPY; V.assign(x, true); } if (S.Count == 0) { m.w16(v.p + 0x3a, m.u16(v.p + 0x3a) | 2); m.put(m.T(0xdd94), v.id); }
            foreach (var (x, o) in S) { if (!read && to.no) to = m.copy(o); if (read) { var y = m.ins(COPY, o.type, m.copy(o), m.tu(0), me()); y.after(x); V.assign(y, true); } x.replaceDst(o, me()); o.fl &= ~0x40L; V.assign(x, true); }
            if (!from.no) {
                m.w32(m.tls + 0xde54, l.pad.end.p); var h = Counters.made(V, LOAD, from.type, l.pad.end, from); h.line = 0; long at = m.tls + 0xde80 + (v.@base.id & 0x1f) * 4, c = m.alloc(0xc); m.w32(c, v.@base.p); m.w32(c + 4, entry(h.dst.sym)); m.w32(c + 8, m.u32(at)); m.w32(at, c);                    // LoptAddToScalarReplaceHash
                var y = m.ins(COPY, from.type, me(), l.pad.end, m.copy(h.dst)); V.assign(y, true); m.put(m.u32(l.pad.p + 0x30), v.id); if (only) m.put(m.u32(l.pad.p + 0x54), v.id); m.put(m.T(0xde18), v.id);
            }
            if (!to.no) { var y = m.ins(COPY, to.type, to, l.sink.end, me()); y.line = 0; V.assign(y, true); foreach (long n in new[] { y.dst.@base.sym.id, v.id }) { m.put(m.u32(l.sink.p + 0x2c), n); m.put(m.T(0xde20), n); } }
        }
        if (V.stale) V.union(); LoptOptimizeSinkPad.at(l); return changed;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoptInsertIVUpdates.check(a, b).Concat(Counters.sets(a, b, 0xdd98, 0xde18, 0xde20));
}
