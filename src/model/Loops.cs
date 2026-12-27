using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>the global optimizer (GlobalOptimize 1009c270, its second half 1009c460) from the value table to the loop phase, for functions with loops: marks of what stays the same in a loop, table, first sweep with the data flow made again
/// at every loop head, dead stores, definitions and table again, availability</summary>
public static class ChainToLoops {
    public const long at = 0x100a4b80; public const string until = "LoptInitFunc"; public const bool chain = true;
    public static void run(Mem m) { if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code"); if (m.T(0xdc50) > 9999) throw new NotImplementedException("a huge function"); all(m); }
    static void regions(Mem m) { GdfResetRegionConstants.run(m); GdfMarkRegionConstants.run(m); GoptSortRegionConstants.run(m); GdfResetRegionConstants.run(m); }
    /// <summary>a sweep over all blocks (GoptOptimizeBlock 10056680)</summary>
    public static void sweep(Mem m) { m.w32(m.tls + 0xde70, 0); m.w32(m.tls + 0xde44, 0); foreach (var b in m.blocks().ToList()) { if (!b.loop.no && b.loop.head == b) GoptUpdateDataFlow.at(b.loop); new Sweep(m).block(b); } m.w32(m.tls + 0xde70, 0xffffffff); }
    public static void all(Mem m) {
        void step(Action pass) { m.line = 0; pass(); } void flag(long off, long v) => m.w8(m.tls + off, v); bool on(long off) => m.u8(m.tls + off) != 0; bool loops() => m.u32(m.func + 0xc) != 0;
        step(() => HshBuildTable.run(m)); flag(0xde61, 0); step(() => Facts.copies(m)); step(() => Facts.relations(m));
        if (m.blocks().First().list().Any(x => x.op == 0x58d)) throw new NotImplementedException("WpaRangeGlobopt: an assume in the first block"); step(() => new Ssa(m).round(false, true, 0, false)); step(() => SsaOptimizeEnd.run(m));
        m.w32(m.tls + 0xde48, 1); flag(0xde58, 0); flag(0xde59, 1); flag(0xde5b, 1); flag(0xde5c, 1); flag(0xde5d, 1); flag(0xde60, 1); flag(0xde5e, 0); flag(0xde67, 0); step(() => sweep(m)); flag(0xde60, 0); flag(0xde5d, 0); flag(0xde59, 0);
        GdfRemoveArtificialAssigns.run(m); GdfRemoveAssertions.run(m); if (m.torn()) GoptRebuildFlowGraph.again(m, true); step(() => GoptRemoveAssumes.run(m)); step(() => GdfInitFlowGraph.init(m, 5)); GoptDeadStores.run(m); m.line = 0;
        if (loops() || on(0xde67)) { flag(0xde65, 1); GoptRebuildSdsu.run(m); flag(0xde65, 0); m.line = 0; if (loops()) regions(m); m.line = 0; GoptRebuildHashTable.run(m); }
        step(() => Facts.copies(m)); step(() => new Avail(m).all(m.blocks().First(), m.blocks().Last())); m.w32(m.tls + 0xde48, 2); flag(0xde58, 0); flag(0xde5b, 1); flag(0xde5c, 0); flag(0xde67, 0);
    }
    /// <summary>the sets of what is known, blocks by their place in the list, because the model puts new ones somewhere else in memory. The stamps (TLS+0xde4c, symbol +0x50) are left out: a stamp is only ever compared with the newest one</summary>
    public static IEnumerable<string> known(Mem a, Mem b) {
        string show(IEnumerable<long> s) => string.Join(" ", s.Order().Take(30));
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) foreach (long f in new[] { 0x44L, 0x48, 0x4c, 0x50, 0x54 }) { var p = a.members(a.u32(x.p + f)).ToHashSet(); var q = b.members(b.u32(y.p + f)).ToHashSet(); if (!p.SetEquals(q)) yield return $"block {x.id} +{f:x}: only model {show(p.Except(q))}; only real {show(q.Except(p))}"; }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(known(a, b)).Concat(Regions.sets(a, b));
}

/// <summary>the global optimizer from the value table to its end, for functions with and without loops: first sweep, loop phase, second sweep, dead stores, joined tests, clean-up</summary>
public static class ChainFromTable {
    public const long at = 0x100a4b80; public const string until = "SymGarbageCollection"; public const bool chain = true;
    public static void run(Mem m) { if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code"); if (m.T(0xdc50) > 9999) throw new NotImplementedException("a huge function"); all(m); }
    public static void all(Mem m) {
        void step(Action pass) { m.line = 0; pass(); } void flag(long off, long v) => m.w8(m.tls + off, v); bool on(long off) => m.u8(m.tls + off) != 0; void sets(long flags) => GdfInitFlowGraph.init(m, flags); void links() { flag(0xde65, 1); GoptRebuildSdsu.run(m); flag(0xde65, 0); GoptRebuildHashTable.run(m); }
        ChainToLoops.all(m); m.line = 0;
        // the loop phase: LoptInitFunc 101887e0, GoptOptimizeLoop for every outermost loop, LoptTermFunc 1019a750
        foreach (long f in new[] { 0xde14L, 0xde20, 0xde1c, 0xde30 }) m.w32(m.tls + f, m.emptySet(9)); foreach (var v in m.symbols()) if (v.cls != 0x10) { m.w32(v.p + 0x5c, 0); m.w32(v.p + 0x60, 0); m.w16(v.p + 0x3a, m.u16(v.p + 0x3a) & 0xffd9); } long[] own = [0xdd8c, 0xdda4, 0xdd94, 0xdd98, 0xdd9c, 0xdda0, 0xddac, 0xddb8, 0xdda8, 0xddb0, 0xddb4, 0xddbc, 0xdd90];
        foreach (long f in own) m.w32(m.tls + f, m.emptySet(9)); m.w32(m.tls + 0xddf8, 0); if (m.u32(m.func + 0xc) is var top && top != 0) foreach (var l in new Lp(m, top).row().ToList()) GoptOptimizeLoop.at(l); foreach (long f in own) m.w32(m.tls + f, 0); if (on(0xde67)) { GoptDeadStores.run(m); links(); }
        // the second sweep
        m.w32(m.tls + 0xde48, 3); step(() => Facts.relations(m)); step(() => new Avail(m).all(m.blocks().First(), m.blocks().Last())); m.line = 0; flag(0xde58, 1); flag(0xde5b, 1); flag(0xde5c, 1); flag(0xde5d, 1); flag(0xde60, 0); m.w32(m.tls + 0xde70, 0); m.w32(m.tls + 0xde44, 0);
        foreach (var b in m.blocks().ToList()) { var l = b.loop; if (!l.no && l.head == b) GoptUpdateDataFlow.at(l); new Sweep(m).block(b); if (!l.no && l.tail == b) GoptLimitCsesFromLoop.at(l); }
        flag(0xde58, 0); if (m.torn()) GoptRebuildFlowGraph.again(m); m.w32(m.tls + 0xde70, 0xffffffff); step(() => GdfRemoveArtificialAssigns.run(m)); GdfRemoveAssertions.run(m); m.line = 0; flag(0xde66, 0);
        void dead() { sets(1); GoptDeadStores.run(m); if (m.torn()) { GoptRebuildFlowGraph.again(m); sets(1); } m.line = 0; } dead(); if (on(0xde65) || on(0xde66)) dead();
        step(() => BtOpt.run(m)); step(() => GoptRebuildSdsu.run(m)); step(() => GoptLocalCopyPropagation.run(m)); step(() => GoptCleanUp.run(m)); step(() => GoptTermFunc.run(m)); m.line = 0;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => GlobalOptimize.check(a, b);
}
