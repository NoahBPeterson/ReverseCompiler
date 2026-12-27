using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>The last steps of the register allocator: what was decided for the values goes into the code (ch16 16.40, 16.50 to 16.57)</summary>
public static class Write {
    static bool optimizing(Mem m) => m.T(0xdcf4) != 0; static bool kept(Life L, long t) => L.m.u32(L.p + 0x20) is var s && s != 0 && L.m.has(s, t); static bool within(Region R, long t) => R.life.Any(r => r[0] <= t && t <= r[1]);
    static List<Region> parts(Life L) => [.. NColBuildInfo.chain(L.m, L.p + 8).Select(c => new Region(L.m, c))]; static bool place(Tu o) => o.kind is 2 or 6; static bool jumps(Tu x) => x.kind is 0x11 or 0x13;
    static long first(Mem m, long b) => m.u32(NColDoLiveness.record(m, b) + 0x24); static Tu skip(Tu x) { do x = x.next; while (x.op == 0x577); return x; }
    /// <summary>NColHasRecalc 101a7140: does the instruction read something only for a definition that is repeated in front of it?</summary>
    static bool borrows(Tu x) => x.srcs().Any(o => o.kind == 1 && o.phys.no && m(o) != 0); static long m(Tu o) => o.m.u32(o.p + 0x18);
    /// <summary>NColFindAppearOnList 1009b0b0</summary>
    static Tu own(IEnumerable<Tu> L, Sy v) => L.FirstOrDefault(o => o.kind == 1 && o.phys.no && o.sym.@base == v, v.m.tu(0));

    /// <summary>RegGetSubReg 10066c50 (sizes in bits): 4 bytes of an xmm register are found with the entry 0x10 further on</summary>
    /// <summary>RegGetSubRegIfCan 101b0ff0</summary>
    internal static Sy? partOf(Sy r, long size, long off) { for (var s = r.@base; !s.no; s = s.part) if (s.size == size && s.off == off && ((s.type ^ r.type) & 0x1f000) == 0) return s; return null; }
    internal static Sy part(Sy r, long size, long off) {
        var m = r.m; var q = r; if ((r.type == m.glob(0x103ea52c) || (r.type >> 12 & 0x1f) == 0xd && (r.type & 0xfff) < 0x11) && size < 0x21) q = m.sy(r.p + 0x10 * 100);
        for (var s = q.@base; !s.no; s = s.part) if (s.size == size && s.off == off && ((s.type ^ q.type) & 0x1f000) == 0) return s; throw new NotImplementedException($"no part of {size} bits at {off} in register {r.id:x}");
    }
    /// <summary>NColMdGetSubreg: the part of the register that the operand works on</summary>
    static Sy sub(Tu o, Sy r) => (r.type & 0xfff) == 1 ? r : part(r, o.size << 3, o.sym.off << 3);

    // ---------------------------------------------------------------- loads and stores
    static Tu move(Mem m, Tu to, Tu from, Tu named, long type, Tu near, bool behind) {
        var x = m.ins(0x510, type, to, m.tu(0), from); if (behind) x.after(near); else x.before(near); x.line = near.line; x.fl = near.fl; if (named.isvolatile) m.volatilize(x); x.op = new Lowering(m).move(named); return x;
    }
    static Tu register(Mem m, long type, Sy v, Sy r) { var o = m.reg(type, v); o.phys = r; return o; }
    static Tu slot(Sy v) { var o = v.m.make(2, 0x4fc, v.type); o.sym = v; return o; }
    /// <summary>NColMdInsertCandStore 1004b9d0, NColMdInsertMemOprStore 101ab7e0, NColMdInsertPhysregStore 10222b00</summary>
    static void store(Tu near, Tu home, Sy v, Sy r, bool behind) { var h = home.no ? slot(v) : home; move(v.m, h, register(v.m, h.type, v, r), h, h.type, near, behind); }
    /// <summary>NColMdInsertCandLoad 1004d120, NColMdInsertMemOprLoad 1004d640, NColMdInsertPhysregLoad 10222a80</summary>
    static void load(Tu near, Tu home, Sy v, Sy r, bool behind) { var h = home.no ? slot(v) : home; move(v.m, register(v.m, h.type, v, r), h, h, h.type, near, behind); }

    // ---------------------------------------------------------------- places
    /// <summary>NColGetBlockLoadPosition 1019dbb0: in front of the jumps that close the block</summary>
    static Tu closing(Bl b) { var x = b.end.prev; while (jumps(x)) x = x.prev; return x.next; }
    /// <summary>NColMdRequiresSingleSuccAirlock 1019dbe0: the jump through a table reads the very register</summary>
    static bool blocked(Sy r, Bl b) { for (var x = b.end.prev; jumps(x); x = x.prev) if (x.op == 0x550 && x.src is var o && !o.no && o.kind == 1 && (o.phys.no || o.phys.@base == r.@base)) return true; return false; }
    /// <summary>NColGetArcInsertPoint 1019db00: the place of a load on the way from one block to another</summary>
    static Tu way(Fetch f, Sy r) {
        var m = f.m; Bl a = Life.bl(m, m.u32(f.p + 0xc)), b = Life.bl(m, f.to); var W = a.to().ToList(); if (W.Count == 1 && !blocked(r, a)) { m.hit("a load on a way: at the end of the block"); return closing(a); }
        if (b.from().Count() == 1) { m.hit("a load on a way: at the start of the block"); var x = b.first.next; return x.kind == 0x1a ? x.next : x; }
        foreach (var w in W) { if (w.to == b) { m.hit("a load on a way: a new block"); return closing(Airlock.put(w)); } if (w.to.id < 0 && w.to.to().First().to == b) { m.hit("a load on a way: the block made before"); return closing(w.to); } } throw new NotImplementedException("a load on a way that is not there");
    }
    /// <summary>NColDefIsAlreadyStored 100c65e0: the value was loaded from its home or is stored there by the next instruction</summary>
    static bool stored(Tu x, Life L, Region R, long d) {
        var H = L.m.tu(L.m.u32(L.p + 0x30)); if (H.no) return false; if (Grg.copy(x) && x.dst.kind == 1 && place(x.src) && x.dst.next.no && x.src.cmp(H) == 0) return true;
        do { x = x.next; d++; } while (x.op == 0x577); return Grg.copy(x) && x.src.kind == 1 && place(x.dst) && within(R, d) && x.dst.cmp(H) == 0;
    }
    /// <summary>NColAllDefsSameMem 100c6700: is every definition loaded from the place `s` writes, or stored there at once?</summary>
    static bool same(Life L, Tu s) {
        foreach (long d in L.defs) { var x = Life.at(L.m, d); if (Grg.copy(x) && x.dst.kind == 1 && place(x.src) && x.dst.next.no && x.src.cmp(s.dst) == 0) continue; x = skip(x); if (!Grg.copy(x) || x.src.kind != 1 || !place(x.dst) || x.dst.cmp(s.dst) != 0) return false; }
        return true;
    }
    /// <summary>NColAttemptToSinkStore 100c7270 (16.54): the tuple behind which the store of definition d goes, maybe behind the loop. `s` is a store that is there already: it only gets a note</summary>
    static Tu sink(Tu x, long d, Region R, Life L, Tu s) {
        var m = L.m; if (!optimizing(m) || !s.no && s.dsts().Any(o => o.kind == 2 && (o.sym.@base.ba & 1) != 0)) return x; var b = Life.bl(m, Life.block(m, d)); var Z = new NColBlockInfo.Zone(m, m.u32(b.p + 0xb4)); if (Z.no || NColBlockInfo.alone(Z)) return x;
        long h = first(m, Z.first.id), e = first(m, Z.last.id + 1) - 1; if (!within(R, h)) return x; foreach (var q in parts(L)) foreach (var f in q.loads) { long t = f.at - ((f.fl & 2) != 0 ? 1 : 0); if (h <= t && t <= e) return x; }
        foreach (var q in Z.exits()) { long u = first(m, q.id + 1) - 1; if ((u < d || !q.under(b)) && !s.no && !same(L, s)) return x; if (!within(R, u)) return x; }
        var n = Z.last.next; while (n.id < 0) n = n.to().First().to; var w = n.first.next; if (w.kind != 0x1a) w = w.prev; if (s.no) { m.hit("a new store goes behind the loop"); return w; }
        m.hit("a store may go behind the loop"); long c = m.alloc(0x14); m.w32(c + 4, s.p); m.w32(c + 8, w.p); m.w32(c + 0xc, Life.at(m, h).p); m.w32(c + 0x10, Life.at(m, e).p); m.w32(c, m.T(0xf6d4)); m.w32(m.tls + 0xf6d4, c); return w;
    }

    // ---------------------------------------------------------------- one value
    /// <summary>NColFindFirstComponentUse 100c64d0</summary>
    static Tu reader(Sy v, long t) { var x = Life.at(v.m, t); for (var y = Life.at(v.m, t - 1).next; y != x.next; y = y.next) if (y.instr && !Life.find(y.srcs(), v).no) return y; return x; }
    /// <summary>NColMoveComponentDef 100c6520: the definition of v that stands between a and t goes in front of a, and what it reads in front of it</summary>
    static void ahead(Sy v, Tu a, Tu t) {
        var x = a; for (; ; x = x.next) { if (x == t.next) return; if (x.instr && !Life.find(x.dsts(), v).no) break; } if (x != a) { v.m.hit("the definition of a part goes further ahead"); x.remove(); x.before(a); } foreach (var o in x.srcs().ToList()) if (o.kind == 1) ahead(o.sym, x, t);
    }
    /// <summary>NColRewriteComponentUses 100c6830: what a repeated definition reads at t gets its register, and its load must stand in front of the copy</summary>
    static void components(Tu x, long t) {
        var m = x.m; foreach (var o in x.srcs().Where(o => o.kind == 1).ToList()) {
            var v = o.sym.@base; var V = Life.of(o); o.phys = sub(o, Again.register(V, t)); foreach (var R in parts(V)) foreach (var f in R.loads) {
                if (f.at != t || (f.fl & 1) != 0) continue; if ((R.fl & 4) != 0) { ahead(v, reader(v, t), Life.at(m, t)); continue; }
                var y = m.tu(m.u32(f.p + 4)); if (y.no) { m.hit("a load of a part gets its place"); m.w32(f.p + 4, x.p); } else for (; y.kind != 0x19; y = y.prev) if (y == x) { m.w32(f.p + 4, x.p); break; }
            }
        }
    }
    /// <summary>NColRewriteCandidate 10066600 (16.51)</summary>
    public static void run(Life L) {
        var m = L.m; var v = L.sym; var H = m.tu(m.u32(L.p + 0x30)); bool any = m.u32(L.p + 0x20) is var K && K != 0 && m.members(K).Any(); foreach (var R in parts(L)) {
            if ((R.fl & 8) != 0) { if (R.uses.Count == 0 && R.defs is [var e] && !kept(L, e) && !borrows(Life.at(m, e))) { m.hit("a dead definition of a value in memory"); Life.drop(m, e, true); } continue; }
            if ((R.fl & 1) != 0) { foreach (long d in R.defs) if (L.uses.Count == 0 || !kept(L, d)) Life.drop(m, d, false); else { m.hit("a definition writes the home"); var x = Life.at(m, d); var o = own(x.dsts(), v); if (H.no) Without.slot(o); else Without.home(x, o, H, v, true); } continue; }
            if (R.uses.Count == 0 && R.defs.Count == 0) continue; var r = R.register; r.@base.b9 |= 0x10; r.b9 |= 0x10; foreach (long d in R.defs) {
                var x = Life.at(m, d); var o = own(x.dsts(), v); if (!o.no) o.phys = sub(o, r); if (kept(L, d) && !stored(x, L, R, d)) { Load.line(m, x.line); store(sink(x, d, R, L, m.tu(0)), H, v, r, true); continue; }
                var W = R.life; if ((R.uses.Count == 0 || W[0][0] == d && W[0][1] == d && (W.Count == 1 || d + 1 < W[1][0])) && (!any || R.defs.Count == 1) && !borrows(x) && x.dst.next.no) {
                    m.hit("a dead definition goes"); Life.drop(m, d, true); if (R.uses.Count == 0) { foreach (var f in R.loads) Reader.clear(f); m.w32(R.p + 0x20, 0); } continue;
                }
                var y = skip(x); if (y.instr && Grg.copy(y) && y.src.kind == 1 && y.src.sym == v && y.dst.kind == 2) sink(x, d, R, L, y);
            }
            foreach (long u in R.uses) { var x = Life.at(m, u); if (!x.instr) continue; var o = own(x.srcs(), v); if (!o.no) o.phys = sub(o, r); }
            foreach (var f in R.loads) {
                Tu w; if ((f.fl & 1) != 0) w = way(f, r); else if ((f.fl & 8) != 0) { w = Life.at(m, f.at).next; while (!w.instr && w.kind != 0x19) w = w.next; } else if ((f.fl & 2) != 0) { w = Life.at(m, f.at - 1).next; while (w.instr && !jumps(w)) w = w.next; } else w = Life.at(m, f.at);
                if (m.u32(f.p + 4) is var at && at != 0) w = m.tu(at); if ((f.fl & 4) == 0) { Load.line(m, w.line); load(w, H, v, r, false); continue; }
                m.hit("a definition is repeated"); var c = m.tu(m.u32(f.p + 8)); var o = own(c.dsts(), v); if (!o.no) o.phys = sub(o, r); c.line = w.line; c.before(w); if ((f.fl & 0xb) == 0) Reader.dummies(Life.at(m, f.at), c, 0); components(c, f.at);
            }
            R.fl |= 4;
        }
    }

    // ---------------------------------------------------------------- the whole function
    /// <summary>MscGetCorrespondingXMMRegister(r, 0): the main entry of a register: of any part of an xmm register the one of 16 bytes</summary>
    static Sy main(Sy r) => Pick.whole(r);
    /// <summary>NColPostspill 1006cfa0 with NColSpillAllocatedReg 100ca950 (16.40): a register that would have to be saved for next to nothing is given up, when everything in it can be calculated again</summary>
    public static void after(Mem m) {
        for (long n = 1; n < 0x16c; n++) {
            if ((m.u32(m.at(0x10001a40) + n * 4) & 1) == 0) continue; var r = m.sy(m.T(0x113f4) + n * 100); if (main(r) != r) continue; long v = m.i32(m.T(0xf6d0) + n * 4); if (v == 0 || v == 0x7fffffff || v >= (m.T(0xdd08) != 0 ? 3 : n < 0x70 ? 10 : 12)) continue; m.hit("a saved register is hardly worth it"); give(r);
        }
        static void give(Sy r) {
            var m = r.m; foreach (var L in Life.all(m)) {
                if (m.u32(L.p + 0x24) != 0) return; foreach (var R in parts(L)) {
                    if (R.register.no || main(R.register) != r) continue; long d = L.defs[0]; var D = Life.at(m, d); bool reads = D.srcs().Any(o => o.kind == 1); foreach (long u in L.uses) { if (Fold.cost(Life.at(m, u), D, L.sym, false) == Fold.NEVER || reads && !Again.can(L, Fetch.before(m, u), d)) return; }
                    m.hit("a saved register is given up"); Without.away(R, L, D); R.register = m.sy(0);
                }
            }
        }
    }
    /// <summary>NColInsertPhysregSpills 101a0c60: registers taken by force are put aside and fetched again</summary>
    public static void aside(Mem m) {
        for (long c = m.T(0xf660); c != 0; c = m.u32(c)) { m.hit("a register is put aside"); var r = m.sy(m.u32(c + 4)); var v = m.temp(r.type); foreach (bool back in new[] { false, true }) { var x = Life.at(m, m.u32(c + (back ? 0xc : 8))); Load.line(m, x.line); var h = slot(v); var o = register(m, r.type, r, r); move(m, back ? o : h, back ? h : o, h, r.type, x, back); } }
    }
    /// <summary>NColSinkStores 1019dc60: a store that was noted leaves the loop when nothing else in the loop touches the place</summary>
    public static void leave(Mem m) {
        bool touched(Tu x, Tu last, Tu o) { for (var stop = last.next; x != stop; x = x.next) if (x.instr && x.srcs().Concat(x.dsts()).Any(a => m.touches(a, o))) return true; return false; }
        for (long c = m.T(0xf6d4); c != 0; c = m.u32(c)) { var s = m.tu(m.u32(c + 4)); if (touched(m.tu(m.u32(c + 0xc)), s.prev, s.dst) || touched(s.next, m.tu(m.u32(c + 0x10)), s.dst)) continue; m.hit("a store leaves the loop"); s.remove(); s.after(m.tu(m.u32(c + 8))); }
    }
    /// <summary>NColRemovePlaceholders 1018a510</summary>
    public static void marks(Mem m) { foreach (var x in m.list().ToList()) if (x.op == 0x577 && x.src.no && x.dst.no) x.remove(); }
    /// <summary>list, lifetimes, blocks and ways, and where the numbered instructions stand by now</summary>
    public static IEnumerable<string> all(Mem a, Mem b) {
        foreach (string s in Grg.operands(a, b).Concat(FlowGraph.compare(a, b))) yield return s; for (long i = 1; i <= a.T(0xf6b8); i++) if (Life.of(a, i).text() is var x && Life.of(b, i).text() is var y && x != y) yield return $"lifetime {i}: model {x}, real {y}";
        Dictionary<long, int> order(Mem m) { var D = new Dictionary<long, int>(); foreach (var x in m.list()) D[x.p] = D.Count; return D; } var A = order(a); var B = order(b);
        for (long t = 1; t < a.T(0xf67c); t++) if (A.GetValueOrDefault(Life.at(a, t).p, -1) is var i && B.GetValueOrDefault(Life.at(b, t).p, -1) is var j && i != j) { yield return $"instruction {t} of the table: model place {i}, real {j}"; break; }
    }
}
public static class NColRewriteCandidate { public static IEnumerable<string> check(Mem a, Mem b) => Write.all(a, b); public static void run(Mem m) => Write.run(new(m, m.arg[0])); }
public static class NColPostspill { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Write.after(m); }
public static class NColInsertPhysregSpills { public static void run(Mem m) => Write.aside(m); }
public static class NColSinkStores { public static void run(Mem m) => Write.leave(m); }
public static class NColRemovePlaceholders { public static void run(Mem m) => Write.marks(m); }
