using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>PpSsaCombineStores 1007de40 (19a.40): neighbouring stores of constants become one, at most four rounds</summary>
public static class PpSsaCombineStores {
    public static void run(Mem m) {
        if (Adds.profile(m) || m.T(0xdc50) >= 2000) return;
        for (int round = 0; round < 4; round++) {
            bool some = false; Tu last = m.blocks().Last().end, next;
            for (Tu x = m.blocks().First().first.next; x != last; x = next) { next = x.next; if (!x.instr) continue; Load.line(m, x.line); if (join(x) is { } y) { some = true; next = y; } }
            if (!some) return;
        }
    }
    /// <summary>PpSsaIsMemLeaf 1007ead0</summary>
    internal static bool place(Tu o) => o.kind == 6 || o.kind == 2 && m32(o, 0x18) == 0;
    static long m32(Tu o, long at) => o.m.u32(o.p + at);
    static long start(Tu o) => o.kind == 6 ? Peep.start(o) : o.sym.off;
    /// <summary>PpSsaIsCandidateStore 1007e6b0</summary>
    internal static bool candidate(Tu x) {
        if (!Peep.move(x)) return false; Tu d = x.dst, a = x.src; if (x.op == 0x13b) { if (!Adds.whole(x) || Tests.size(x) >= 8 || Tests.constant(a) is null) return false; } else if (!Peep.physical(a) || a.phys.id < 0x68 || !Adds.usable(a)) return false;
        return place(d) && (d.fl & 0x100) == 0;
    }
    /// <summary>PpSsaAreMemsCompatible 1007db50</summary>
    static bool near(Tu a, Tu b, long room) => place(a) && place(b) && a.kind == b.kind && (a.kind == 6 ? Peep.compatible(a, b) : a.sym.@base == b.sym.@base) && Tests.size(a) == Tests.size(b) && Math.Abs(start(a) - start(b)) < room;
    /// <summary>PpSsaBlockSIMD 1007e0e0: the store and those behind it in its block</summary>
    static Tu? join(Tu x) {
        if (!candidate(x)) return null; if (x.op != 0x13b) return Rows.go(x); var m = x.m; long n = Tests.size(x.dst), room = 2 * n; var L = new List<Tu> { x }; int seen = 0, top = 0, low = 0; Tu first = x, last = x;
        for (var y = x.next; !y.no; y = y.next) {
            if (!y.instr) continue; if (Peep.block(y) != Peep.block(x) || seen++ > 0x32) return null; if (y.op != x.op || Tests.size(y) != Tests.size(x) || !candidate(y) || !near(x.dst, y.dst, room)) continue;
            if (L.Count >= 4) return null; long at = start(y.dst), a = start(L[low].dst), b = start(L[top].dst); if (at < a) { low = L.Count; a = at; } if (at > b) { top = L.Count; b = at; }
            if (b - a <= 0 || b - a >= room || (at - a) % n != 0 || (b - at) % n != 0 || L.Any(s => start(s.dst) == at)) return null; last = y; L.Add(y);
            if (Peep.changed(x, y.prev, y.dst) || read(x, y.prev, y.dst)) return null; if (n * L.Count == room) break;
        }
        if (n * L.Count != room) return null; 
        long signed = Phys.type(1, n), u = Tests.cut(m, signed, Tests.constant(first.src)!.Value), v = Tests.cut(m, signed, Tests.constant(last.src)!.Value); int w = (int)n * 8; long mask = (1L << w) - 1, all = L[low] == first ? unchecked(v << w | u & mask) : unchecked(u << w | v & mask); if (n == 4 && all != unchecked((int)all)) return null;
        long type = Phys.type(2, room); Tu value = m.tu(0); if (u == v && Peep.definition(first.src) is { no: false, op: 0x2b5 } z && Tests.size(z) >= 4 && z.src.kind == 1 && z.src.next.kind == 1 && z.src.phys.id == z.src.next.phys.id) { m.hit("late: joined stores of a cleared register"); value = Phys.leaf(m, Write.part(first.src.phys.@base, (int)room * 8, 0)!, type); m.w32(value.p + 0x14, 0); m.w32(value.p + 0x18, m.u32(first.src.p + 0x18)); }
        if (value.no) value = m.num(type, all); m.hit($"late: two stores of {n} bytes are one"); Tu old = L[low];
        var made = m.ins(0x13b, type, wide(old.dst, type, room), first, value); made.line = old.line; m.w32(made.p + 0x2c, m.u32(old.p + 0x2c)); Uses.add(made); foreach (var s in L) Peep.remove(s); return made;
    }
    /// <summary>PpSsaUseInRange 1019aac0</summary>
    internal static bool read(Tu a, Tu b, Tu o) { for (var end = b.next; a != end; a = a.next) if (a.instr && a.srcs().Any(s => s.meets(o) && (o.kind != 6 || s.kind != 6 || Peep.overlaps(s, o)))) return true; return false; }
    /// <summary>PpSsaCreatePackedMemLeafHelper 10171be0: the same place, wider</summary>
    internal static Tu wide(Tu d, long type, long size) {
        var m = d.m; if (d.kind != 6) { var v = m.make(2, d.op, type); v.sym = m.part(d.sym, 0, type, size); return v; }
        var w = m.ea(6, d.op, type, d.msym.no ? null : d.msym, d.@base, d.index, d.disp, 1 << (int)(d.fl & 0xf)); m.w32(w.p + 0x28, Alias.piece(m, m.u32(d.p + 0x28), 0, size)); m.w8(w.p + 0x3c, m.u8(d.p + 0x3c)); foreach (var (o, q) in new[] { (d.@base, w.@base), (d.index, w.index) }) if (!o.no) m.w32(q.p + 0x18, m.u32(o.p + 0x18)); return w;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => PpSsaDeadStores.check(a, b);
}

/// <summary>PpSsaDeadStores 1007cec0 (19a.44, 19a.45): stores through a register that are written over in their block, and stores to the own stack memory nobody reads any more</summary>
public static class PpSsaDeadStores {
    public static void run(Mem m) { if (m.T(0xdc50) >= 2000) return; while (true) { var L = collect(m); if (L.Count == 0 || !kill(m, L)) return; } }
    /// <summary>PpSsaIsTrackedIndir 1007d3b0</summary>
    static bool tracked(Tu o) => (o.fl & 0x1c00) == 0 && !(o.@base.no && o.index.no) && (o.@base.no || Adds.usable(o.@base)) && (o.index.no || Adds.usable(o.index));
    static bool covers(Tu a, Tu b) => Peep.start(a) <= Peep.start(b) && Peep.start(a) + Tests.size(a) >= Peep.start(b) + Tests.size(b);
    static bool reads(Tu o) => o.kind is 6 or 2 or 0xb;
    static bool operation(Tu x) => !x.dst.no && x.dst.kind == 6 && x.op is 3 or 0xa or 0x75 or 0xf7 or 0x16c or 0x16d or 0x29e or 0x2b5 && !(Adds.condition(x) is { } f && Uses.count(f) != 0) && !x.effect(true);
    /// <summary>the object an alias number is a piece of, 0 when it is none</summary>
    static long root(Tu o) { var m = o.m; long n = m.u32(o.p + 0x28), first = m.T(0xec48); return n < first ? 0 : m.u32(m.T(0xec1c) + (n - first) * 0x10 + 4); }
    static bool related(Tu a, Tu b) => a.kind == 6 && b.kind == 6 && root(a) != 0 && root(a) == root(b);
    /// <summary>PpSsaStCollectCandidates 1007cf10, the last one first</summary>
    static List<Tu> collect(Mem m) {
        var all = new List<Tu>();
        foreach (var b in m.blocks()) {
            var L = new List<Tu>(); var marked = new HashSet<long>(); Tu next;
            for (var x = b.first.next; x != b.end; x = next) {
                next = x.next; if (!x.instr) continue; foreach (var s in L.ToList()) if (ends(x, s)) L.Remove(s);
                if (!(Peep.move(x) && x.src.kind == 1 && x.dst.kind == 6) && !operation(x)) continue; var d = x.dst; if (!tracked(d) || d.effect(true) || m.u32(d.p + 0x28) == 3) continue; if (m.T(0x11cc4) == 0 && Peep.physical(d.@base)) continue; m.w32(x.p + 0x24, 1); L.Insert(0, x);
            }
            all.InsertRange(0, L.Where(s => !marked.Contains(s.p)));
            bool ends(Tu x, Tu s) {
                var d = s.dst; foreach (var o in x.srcs()) if (reads(o)) { if (o.meets(d)) return true; if (related(o, d)) { marked.Add(s.p); m.w32(s.p + 0x24, 0); } }
                if (!x.dsts().Any(o => o.kind == 6 && Peep.compatible(o, d) && covers(o, d))) return false; m.hit("late: a store is written over in its block"); Peep.remove(s); return true;
            }
        }
        return all;
    }
    /// <summary>PpSsaStKillDead 100dd320: a set of the stores that are read later, for every block</summary>
    static bool kill(Mem m, List<Tu> L) {
        var exit = new HashSet<int>(Enumerable.Range(0, L.Count).Where(i => !own(m, m.u32(L[i].dst.p + 0x28)))); var used = new Dictionary<long, HashSet<int>>(); var into = new Dictionary<long, HashSet<int>>(); var behind = new Dictionary<long, HashSet<int>>(); var back = m.blocks().Reverse().ToList();
        foreach (var b in back) {
            var live = new HashSet<int>(); for (var x = b.end.prev; x != b.first; x = x.prev) if (x.instr) {
                foreach (var o in x.dsts()) if (o.kind == 6 && tracked(o) && steady(o)) for (int i = 0; i < L.Count; i++) if (Peep.compatible(o, L[i].dst) && covers(o, L[i].dst)) live.Remove(i);
                foreach (var o in x.srcs()) if (reads(o)) for (int i = 0; i < L.Count; i++) if (o.meets(L[i].dst) || related(o, L[i].dst)) live.Add(i);
            }
            used[b.id] = live; into[b.id] = [];
        }
        for (bool some = true; some;) { some = false; foreach (var b in back) { var live = new HashSet<int>(b.to().Any() ? b.to().SelectMany(w => into[w.to.id]) : exit); behind[b.id] = [.. live]; live.UnionWith(used[b.id]); if (!live.SetEquals(into[b.id])) { into[b.id] = live; some = true; } } }
        bool gone = false; for (int i = 0; i < L.Count; i++) if (!behind[Peep.block(L[i]).id].Contains(i)) { m.hit("late: a store to the stack nobody reads"); Peep.remove(L[i]); gone = true; } return gone;
    }
    /// <summary>PpSsaDeadStoreWriteToSameMemCanUnkill 1007eff0</summary>
    static bool steady(Tu o) => new[] { o.@base, o.index }.All(r => r.no || Peep.definition(r) is { no: false } v && v.op != 0x529);
    /// <summary>ItfIsOnlyStackSymPas 1019abf0: only locals and parameters</summary>
    static bool own(Mem m, long n) {
        if (n == 1 || m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0 || m.T(0xebc0) == 0) return false; if (n >= m.T(0xec48)) n = m.u32(m.T(0xec1c) + (n - m.T(0xec48)) * 0x10); long x = m.u32(m.T(0xebf0) + 4 * n); if (x == 0 || m.has(m.T(0xecfc), n)) return false;
        for (; x != 0; x = m.u32(x)) { var v = m.sy(m.u32(x + 4)); if (v.cls == 0xc ? v.p == m.T(0xec30) || v.p == m.T(0xec34) : v.cls is not (4 or 5)) return false; } return true;
    }
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (string s in Flow.compare(a, b)) yield return s; foreach (string s in Uses.check(a, b)) yield return s; }
}
