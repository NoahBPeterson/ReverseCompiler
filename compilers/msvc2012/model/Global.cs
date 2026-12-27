namespace model;

/// <summary>GoptInitFunc 10187d50 with GdfInitFunc 10187dc0: every variable forgets what earlier passes wrote into it (+0x34 to +0x63, +0x2c), every tuple its two bytes at +0x24, and the switches of the optimizer get their first values</summary>
public static class GoptInitFunc {
    public static void run(Mem m) {
        void set(long at, long v) => m.w32(m.tls + at, v); set(0x114c8, 1); set(0xdd3c, 1); set(0xdd40, 0);
        foreach (var v in m.symbols()) if (v.cls != 0x10) { for (long i = 0x34; i < 0x64; i += 4) m.w32(v.p + i, 0); if (v.cls != 9) m.w32(v.p + 0x2c, 0); }
        set(0xdd4c, m.u32(m.T(0x11534) + 0x48)); set(0xdd50, m.emptySet(0xc)); foreach (var x in m.list()) m.w16(x.p + 0x24, 0); set(0xde4c, 0);
        m.w8(m.tls + 0xde50, 0); m.w8(m.tls + 0xde65, 0); set(0xde34, 0xffffffff); m.w8(m.tls + 0xde61, 1);
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long f in new[] { 0x114c8L, 0xdd3c, 0xdd40, 0xde4c, 0xde34 }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f):x}, real {b.T(f):x}"; foreach (long f in new[] { 0xde50L, 0xde65, 0xde61 }) if (a.u8(a.tls + f) != b.u8(b.tls + f)) yield return $"T+{f:x}";
        foreach (string s in Global.symbols(a, b)) yield return s; foreach (var (x, y) in a.list().Zip(b.list())) if (a.u16(x.p + 0x24) != b.u16(y.p + 0x24) && !x.leaf) yield return $"+0x24 of {x.op:x}"; if (!Global.same(a, b, 0xdd4c) || !Global.same(a, b, 0xdd50)) yield return "sets";
    }
}
/// <summary>HshInit 101268a0: the empty table of values, and for every alias number the variables it may stand for: +0xe29c the variables themselves, +0xe2a0 with all parts behind each</summary>
public static class HshInit {
    static readonly long[] TABLES = [0xe298, 0xe294, 0xe29c, 0xe2a0], SETS = [0xe2a8, 0xe2ac, 0xe2b0, 0xeabc, 0xeac0];
    public static void run(Mem m) {
        for (long i = 0; i < 0x194; i += 4) m.w32(m.tls + 0xe0f0 + i, 0); m.w32(m.tls + 0xe288, 0); m.w32(m.tls + 0xe28c, 0xffffffff); m.w32(m.tls + 0xeac4, m.alloc(0x40)); m.noPlaces(); foreach (long t in TABLES) m.w32(m.tls + t, m.alloc(m.T(0xebc4) * 4 + 4));
        void put(long t, long n) => m.w32(m.T(t) + n * 4, m.emptySet(0xd)); foreach (long n in m.members(m.T(0xebfc)).ToList()) { put(0xe294, n); put(0xe298, n); }
        foreach (long n in m.members(m.T(0xec00)).ToList()) {
            put(0xe298, n); put(0xe29c, n); put(0xe2a0, n); var V = m.within(n).Where(v => !apart(v)).ToList();
            m.fill(m.u32(m.T(0xe29c) + n * 4), V.Select(v => v.id)); m.fill(m.u32(m.T(0xe2a0) + n * 4), V.SelectMany(parts).Select(v => v.id));
        }
        m.w32(m.tls + 0xe2a4, m.members(m.T(0xebf8)).Count() < 0x15e ? m.emptySet(0xd) : 0); foreach (long s in SETS) m.w32(m.tls + s, m.emptySet(0xd));
    }
    static IEnumerable<Sy> parts(Sy v) { for (; !v.no; v = v.part) yield return v; }
    /// <summary>managed code only</summary>
    static bool apart(Sy v) { var m = v.m; long f = m.u32(v.@base.p + 4); return m.u32(v.@base.@base.p + 4) != 0 && f != 0 && (m.u32(f + 0x20) & 0x400) != 0; }
    public static IEnumerable<string> check(Mem a, Mem b) {
        for (long i = 0; i < 0x194; i += 4) if (b.T(0xe0f0 + i) != a.T(0xe0f0 + i)) yield return $"T+{0xe0f0 + i:x}"; foreach (long f in new[] { 0xe284L, 0xe288, 0xe28c }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}"; foreach (long s in SETS.Append(0xe2a4)) if (!Global.same(a, b, s)) yield return $"set T+{s:x}";
        foreach (long t in TABLES) for (long n = 0; n <= b.T(0xebc4); n++) { long p = a.u32(a.T(t) + n * 4), q = b.u32(b.T(t) + n * 4); if ((p == 0) != (q == 0) || !a.members(p).SequenceEqual(b.members(q))) yield return $"table {t:x} number {n}: model {string.Join(",", a.members(p))}, real {string.Join(",", b.members(q))}"; }
    }
}
/// <summary>GdfInitFlowGraph 1009cb50, GdfInitFlowGraphNode 10127d70: empty sets for every block. Bit 0 of the flags: those of the dead stores; bit 2: those of the expressions. A block with one way in, from the block right in front of it, which has no other way out,
/// uses the "behind" sets of that block as its "in front" sets</summary>
public static class GdfInitFlowGraph {
    const long SHARES = 0x100000, SHARED = 0x200000;
    public static void run(Mem m) => init(m, m.arg[1]);
    public static void init(Mem m, long flags) {
        foreach (var b in m.blocks()) {
            b.fl &= ~(SHARES | SHARED); var w = b.from().Take(2).ToList(); var p = w.Count == 1 && !w[0].from.no && w[0].from.to().Count() == 1 && w[0].from.next == b ? w[0].from : null;
            void fresh(long at) => m.w32(b.p + at, m.emptySet(9)); void share(long at, long from) { if (p is null) fresh(at); else m.w32(b.p + at, m.u32(p.p + from)); } void none(params long[] L) { foreach (long at in L) m.w32(b.p + at, 0); }
            if (flags != 0 && p is not null && (flags & 5) != 0) { b.fl |= SHARES; p.fl |= SHARED; }
            if ((flags & 1) == 0) none(0x24, 0x28, 0x2c, 0x30, 0x34, 0x38, 0x3c, 0x40); else { share(0x2c, 0x30); share(0x3c, 0x40); foreach (long at in new[] { 0x24L, 0x28, 0x30, 0x34, 0x38, 0x40 }) fresh(at); }
            if ((flags & 4) == 0) none(0x44, 0x48, 0x4c, 0x50, 0x54, 0x58, 0x5c, 0x60, 0x68); else { share(0x50, 0x54); share(0x5c, 0x60); share(0x64, 0x68); foreach (long at in new[] { 0x44L, 0x48, 0x4c, 0x54, 0x60, 0x68 }) fresh(at); none(0x58); }
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) {
            if (x.fl != y.fl) yield return $"flags of block {x.id}: model {x.fl:x}, real {y.fl:x}";
            for (long at = 0x24; at <= 0x68; at += 4) {
                if (at == 0x64 && (b.arg[1] & 4) == 0) continue; long p = a.u32(x.p + at), q = b.u32(y.p + at); if ((p == 0) != (q == 0)) { yield return $"block {x.id} +{at:x}"; continue; } if (p == 0) continue; if (b.u32(q) != 0 || a.u32(p) != 0) yield return $"block {x.id} +{at:x} is not empty";
                bool shared(Mem m, Bl z, long s) => !z.prev.no && Enumerable.Range(9, 18).Any(i => (i != 25 || (b.arg[1] & 4) != 0) && m.u32(z.prev.p + i * 4) == s); if (shared(a, x, p) != shared(b, y, q)) yield return $"block {x.id} +{at:x}: sharing";
            }
        }
    }
}

public static class Global {
    /// <summary>BvAllocPbv</summary>
    public static long emptySet(this Mem m, long pool) { long s = m.alloc(8); m.w8(s + 4, pool); return s; }
    /// <summary>the variables an alias number may stand for; an entry of class 0xc is a list itself, a piece of memory stands for the set it was cut from</summary>
    public static IEnumerable<Sy> within(this Mem m, long n) {
        if (n >= m.T(0xec48)) n = m.u32(m.T(0xec1c) + (n - m.T(0xec48)) * 0x10);
        for (long c = m.u32(m.T(0xebf0) + n * 4); c != 0; c = m.u32(c)) { var v = m.sy(m.u32(c + 4)); if (v.cls != 0xc) yield return v; else for (long d = m.u32(v.p + 0x38); d != 0; d = m.u32(d)) yield return m.sy(m.u32(d + 4)); }
    }
    /// <summary>variables for a message: number, class, and where in its object it lies</summary>
    public static string names(Mem m, IEnumerable<long> ids) { var L = ids.ToHashSet(); if (L.Count == 0) return "none"; return string.Join(" ", m.symbols().Where(v => v.cls != 0x10 && L.Contains(v.id)).Take(9).Select(v => $"{v.id}/c{v.cls} {v.type:x} at {v.@base.id}+{v.off - v.@base.off} of {v.@base.size}")) + (L.Count > 9 ? $" .. {L.Count}" : ""); }
    public static bool same(Mem a, Mem b, long at) => (a.T(at) == 0) == (b.T(at) == 0) && a.members(a.T(at)).SequenceEqual(b.members(b.T(at)));
    /// <summary>+0x2c and +0x34 to +0x63 of every symbol</summary>
    public static IEnumerable<string> symbols(Mem a, Mem b) {
        var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id);
        foreach (var v in a.symbols()) if (v.cls != 0x10) { if (!B.TryGetValue(v.id, out var w)) { yield return $"symbol {v.id} is not there"; continue; } for (long i = 0x2c; i < 0x64; i += i == 0x2c ? 8 : 4) if (a.u32(v.p + i) != b.u32(w.p + i)) yield return $"symbol {v.id} class {v.cls} +{i:x}: model {a.u32(v.p + i):x}, real {b.u32(w.p + i):x}"; }
    }
}

/// <summary>GlobalOptimize 1009c270 from its start to LurUnroll 100866b0 (functions with a loop)</summary>
public static class ChainToUnroll { public const long at = 0x1009c270; public const string until = "LurUnroll"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.loops(a, b).Concat(Ssa.check(a, b)).Concat(Uses.check(a, b)).Concat(a.T(0x114dc) == b.T(0x114dc) ? [] : [$"definitions: model {a.T(0x114dc)}, real {b.T(0x114dc)}"]); public static void run(Mem m) => ChainToHash.front(m); }

/// <summary>GlobalOptimize 1009c270 from its start to the table of values (HshBuildTable 100a4b80), for functions without loops: every model works on what the last one left. The first SSA round changes nothing there but the rare array element that is read
/// again (SsaAliasedRewrite), which is not in here</summary>
public static class ChainToHash {
    public const long at = 0x1009c270; public const string until = "HshBuildTable"; public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => GoptDeadStores.check(a, b).Concat(Ssa.faults(a, b));
    /// <summary>what an SSA round leaves behind in a function without loops: 0x10 on a block with a call (SsaOptInitialize 10084820) and, for good, the mark "its address stands in the list" on a variable (SsaOptInitializeInstr 10084a70)</summary>
    public static void ssa(Mem m) {
        void mark(Sy v) { for (; !v.no; v = v.part) m.w8(v.p + 0xa, m.u8(v.p + 0xa) | 0x80); }
        foreach (var b in m.blocks()) {
            bool call = false; foreach (var x in b.list()) if (x.instr) {
                call |= x.kind == 0xe; foreach (var o in x.srcs().Concat(x.dsts())) if (o.kind == 3) mark(o.sym.@base);
                if (x.kind == 0x12 && m.u16(x.p + 0x48) is 0xdb or 0x11e or 0x14c) foreach (var o in x.dsts()) if (o.kind == 0xb) { m.hit("setjmp: what it writes counts as address taken"); foreach (var v in m.inside(m.u32(o.p + 0x24)).ToList()) mark(v); }
            }
            b.fl = b.fl & ~0x11L | (call ? 0x10L : 0);
        }
    }
    internal static void step(Mem m, Action pass) { m.line = 0; pass(); }
    static void table(Mem m) { step(m, () => HshInit.run(m)); for (long i = 0; i < 0x80; i += 4) m.w32(m.tls + 0xde80 + i, 0); }
    static void ssaRound(Mem m, bool vectorizer) { m.line = 0; SsaSearchCmovs.run(m); new Ssa(m).round(true, true, m.T(0x114bc), vectorizer); }
    /// <summary>up to the place where loops are unrolled. True when they may be (LurWorthIt 1009b6f0: there is a loop and no option against it)</summary>
    public static bool front(Mem m) {
        if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code"); if (m.T(0xdc50) > 9999) throw new NotImplementedException("a huge function"); if (m.T(0x1073c) != 0) throw new NotImplementedException("a profile");
        void step(Action pass) => ChainToHash.step(m, pass);
        m.w8(m.tls + 0xde5c, 0); step(() => GoptInitFunc.run(m)); m.w32(m.tls + 0xde48, 0); step(() => GoptSimpleConstantFoldFunc.run(m)); step(new Canon(m, true).all); step(() => GoptSingleUseCopyPropRebuildCandidateList.run(m)); if (WriteThrough.wanted(m)) WriteThrough.run(m); step(() => GoptReverseCopyProp.run(m));
        table(m); step(() => GdfInitFlowGraph.init(m, 1)); step(() => GoptDeadStores.run(m)); step(() => GoptSingleUseCopyProp.run(m)); bool loop = m.u32(m.func + 0xc) != 0, unroll = loop && (m.u32(m.T(0x850) + 0x394) & 0x40000000) == 0;
        if (unroll) { foreach (long f in new[] { 0xef7cL, 0xef80, 0xef84, 0xef88, 0xef90, 0xefa0, 0xef94, 0xef8c }) m.w32(m.tls + f, 0); foreach (long f in new[] { 0xefa4L, 0xefac, 0xef98, 0xefb0, 0xefa8, 0xefb4 }) m.w32(m.tls + f, 1); }
        if (!loop) { step(() => Vectorize_Finish.run(m)); ssaRound(m, false); return false; }                          // VectWorthIt 101a2980 asks for nothing but a loop
        SsaSearchCmovs.run(m); GoptCanonicalizeMinMaxOpquestion.run(m); m.line = 0; new Ssa(m).round(true, true, m.T(0x114bc), true); SsaPrunePhis.run(m); SsaPruneAliasedPhis.run(m); step(() => Vectorize.run(m)); SsaOptimizeEnd.run(m); Vectorize_Finish.run(m);
        step(() => GoptRevertMinMaxOpquestion.run(m)); m.line = 0; if (m.u8(m.tls + 0xf5b5) != 0) GoptSingleUseCopyPropRebuildCandidateList.run(m); FlowGraph.loops(m, 6); FlowGraph.tested(new(m, m.u32(m.func + 0xc)));
        SsaSearchCmovs.run(m); new Ssa(m).round(true, true, m.T(0x114bc), false); SsaPrunePhis.run(m); foreach (var b in m.blocks()) b.fl &= ~1L; m.line = 0; return unroll;
    }
    public static void run(Mem m) {
        void step(Action pass) => ChainToHash.step(m, pass); void sets(long flags) => step(() => GdfInitFlowGraph.init(m, flags)); void table() => ChainToHash.table(m);
        if (front(m)) LurUnroll.run(m); step(() => SsaOptimizeEnd.run(m)); foreach (var v in m.symbols()) if (v.cls != 0x10) m.w32(v.p + 0x2c, 0);
        bool stalls = false; step(() => stalls = MscAvoidStoreForwardStalls.all(m)); if (stalls) step(() => GoptSingleUseCopyPropRebuildCandidateList.run(m));
        table(); sets(1); step(() => GoptDeadStores.run(m)); step(() => GoptSingleUseCopyProp.run(m)); m.w32(m.tls + 0xde70, 0); step(() => GoptQuickConstantFoldCompare.run(m)); m.w32(m.tls + 0xde70, 0xffffffff);
        if (m.torn()) { m.hit("the graph is built again"); step(() => GoptRebuildFlowGraph.again(m)); } sets(5); step(() => GoptDeadStores.run(m)); m.line = 0;
        if (m.u32(m.func + 0xc) != 0) { GdfResetRegionConstants.run(m); GdfMarkRegionConstants.run(m); GoptSortRegionConstants.run(m); GdfResetRegionConstants.run(m); m.line = 0; }
    }
}
