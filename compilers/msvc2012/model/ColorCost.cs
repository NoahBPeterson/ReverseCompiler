using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>A place where a value is brought into its register again. The record: +0xc / +0x10 blocks it comes from and goes to, +0x14 number of the instruction, +0x18 number of the definition, +0x1c marks (1 on a way between two blocks, 2 at the end of a block, 4 calculated again, 8 behind the instruction, 0x10 moved forward)</summary>
public sealed class Fetch(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p; public long at => m.u32(p + 0x14); public long fl => m.u32(p + 0x1c); public long to => m.u32(p + 0x10); public bool way => (fl & 1) != 0;
    public string text() => $"{at}<{m.u32(p + 0xc)}>{to}f{fl:x}{(m.u32(p + 0x18) is var d && d != 0 ? $"={d}" : "")}{(m.u32(p + 8) != 0 ? "c" : "")}{(m.u32(p + 4) != 0 ? "p" : "")}";
    /// <summary>a plain one in front of instruction t</summary>
    public static Fetch before(Mem m, long t) { long c = m.alloc(0x20); m.w32(c + 0x14, t); return new(m, c); }
    /// <summary>the number of the BLOCK tuple behind the way</summary>
    public long door => m.u32(NColDoLiveness.record(m, to) + 0x24);
}

/// <summary>What a definition costs and whether it can be repeated somewhere else (ch16 16.43 to 16.49, 16.119, 16.122)</summary>
public static class Again {
    static bool within(IEnumerable<long[]> R, long t) => R.Any(r => r[0] <= t && t <= r[1]); static bool lent(Sy r) { var m = r.m; for (long c = m.T(0xf6dc); c != 0; c = m.u32(c)) if (Free.over(m.sy(m.u32(c + 8)), r)) return true; return false; }
    static IEnumerable<Region> parts(Life L) => NColBuildInfo.chain(L.m, L.p + 8).Select(c => new Region(L.m, c));
    /// <summary>NColGetPhysregAssignedAtAppear 100c79a0 with NColFindRegion 100c79c0: the register the finished lifetime has at instruction t. After a change (mark 0x100) the first question writes the borders of its regions anew (NColRewriteAsTree 100c8710)</summary>
    public static Sy register(Life L, long t) { if ((L.fl & 0x100) != 0) { foreach (var R in parts(L)) { var W = R.life; R.from = W[0][0]; R.to = W[^1][1]; } L.fl &= ~0x100L; } return region(L, t); }
    static Sy region(Life L, long t) => parts(L).Where(R => within(R.life, t)).Select(R => R.register).FirstOrDefault(L.m.sy(0));
    /// <summary>NColInSpillRange 100c8a30: was the register emptied by force there?</summary>
    public static bool emptied(Sy r, long t) { var m = r.m; foreach (long head in new[] { 0xf660L, 0xf664 }) for (long c = m.T(head); c != 0; c = m.u32(c)) if (Free.over(m.sy(m.u32(c + 4)), r) && m.u32(c + 8) <= t && t <= m.u32(c + 0xc)) return true; return false; }
    /// <summary>NColRegionPrior 100c8b90: the part that ends last in front of t, and where it ends</summary>
    public static (Region? part, long end) prior(Life L, long t) { Region? best = null; long end = 0; foreach (var R in parts(L)) foreach (var r in R.life) if (r[1] < t && end < r[1]) { end = r[1]; best = R; } return (best, end); }
    /// <summary>NColExternalFlowEntersRange 100c8bd0: does a way lead into the blocks behind `from` up to `to` that comes neither from the stretch itself nor from one of the ranges?</summary>
    public static bool enters(Mem m, long from, long to, List<long[]> R) {
        for (long b = Life.block(m, from) + 1; b <= Life.block(m, to); b++) foreach (var w in Life.bl(m, b).from()) { long e = m.u32(NColDoLiveness.record(m, w.from.id + 1) + 0x24) - 1; if ((e < from || to < e) && !within(R, e)) return true; } return false;
    }
    static bool same(Sy r, Tu o) => ((r.m.u16(r.p) ^ o.type) & 0xfff) == 0;
    /// <summary>NColCanExtendAlreadyProcessed 100c8a70 (16.122): can a finished lifetime keep its register a bit longer, up to t?</summary>
    public static bool longer(long t, Life X, Tu o, Life L) {
        var m = X.m; var (R, q) = prior(X, t); if (R is null) return false; var r = R.register; if (r.no || !same(r, o)) return false; long loop(long u) => m.u32(Life.bl(m, Life.block(m, u)).p + 0xac); if (loop(q) != loop(t) || enters(m, q, t, R.life)) return false;
        long c = Free.first(r, q, t); if (c == 0 || q < m.u32(c + 8) || m.u32(c + 0xc) < t || lent(r)) return false; bool on(long u) => q <= u && u <= t;
        bool clash = parts(L).Any(P => !P.register.no && Free.over(P.register, r) && P.life.Any(w => on(w[0]) || on(w[1]))); if (!clash) m.hit("a finished value keeps its register longer"); return !clash;
    }
    /// <summary>MscGetNearestEnclosingTryRegion 100c71b0. A handler does not lie in the region it belongs to, but in the one around that</summary>
    static long tried(Tu t) {
        var m = t.m; bool any(Tu x) => x.instr || x.kind == 0x1a; bool on(Tu x) => any(x) && x.fl != 0; if (!any(t)) return 0; var q = t; while (!q.no && !on(q)) q = q.next; if (q.no) for (q = t; !q.no && !on(q);) q = q.prev; long R = q.no ? 0 : q.fl;
        while (R != 0) { long k = m.u32(R + 4); if (k == 3) return R; R = m.u32(R + 0x10); if (R != 0 && k != 2 && k != 7) R = m.u32(R + 0x10); } return 0;
    }
    /// <summary>NColHasLoadAtPoint 100c6580</summary>
    public static bool fetched(Life L, long t) => parts(L).Any(R => NColBuildInfo.chain(L.m, R.p + 0x20).Select(c => new Fetch(L.m, c)).Any(f => (f.way ? f.door : f.at) == t));
    /// <summary>NColLoadCanBeRecalcd 100c7640 (16.49): can definition d be repeated at that place? Every register it reads must still hold the same value there</summary>
    public static bool can(Life L, Fetch f, long d) {
        var m = L.m; long t = f.at; var x = Life.at(m, t); var D = Life.at(m, d); bool blocked = (f.fl & 9) == 0 && x.instr && !x.dst.no && x.dst.kind == 1 && x.dst.phys.no && (Life.of(x.dst).fl & 2) != 0;
        if ((m.u32(m.func + 0xe4) & 0x4800000) != 0 && D.op != 0x114 && !D.src.no && D.src.kind is 2 or 5 or 6 && tried(D) is var at && at != 0 && tried(x) != at) { m.hit("a definition from another try region"); return false; }
        foreach (var o in D.srcs().Where(o => o.kind == 1)) {
            if (blocked) { m.hit("the value goes into one that is calculated again itself"); return false; } var X = Life.of(o); if (m.u32(X.p + 8) == 0) { if ((f.fl & 0x1b) != 0) return false; continue; }
            var r = register(X, t); if (f.way) { long e = f.door; if (r.no || !same(r, o) || register(X, e) != r || emptied(r, t) || emptied(r, e)) return false; m.hit("again on a way between two blocks"); continue; }
            if ((f.fl & 8) != 0 || (f.fl & 2) != 0 && fetched(X, t)) return false; if (r.no ? !longer(t, X, o, L) : !same(r, o) || emptied(r, t)) return false;
        }
        return true;
    }
    /// <summary>NColBenefitOfUsesInRange 100c7580 (16.43): what the uses from .. to cost when the definition is put into each of them; the list has {next, number, cost}</summary>
    public static long uses(Mem m, long list, long from, long to, Life? L, out bool all) {
        int sum = 0; all = true; bool speed = m.T(0xdd08) != 0; for (long c = list; c != 0; c = m.u32(c)) {
            long t = m.u32(c + 4); int k = (int)m.i32(c + 8); if (t < from) continue; if (to < t) break; if (k != Fold.NEVER) sum = unchecked(sum + (speed ? k << (int)(2 * m.u32(m.T(0xf674) + t * 4) & 0x1f) : k));
            if (k == Fold.NEVER || L is not null && !can(L, Fetch.before(m, t), L.defs[0])) { all = false; return Fold.NEVER; }
        }
        return sum;
    }
    /// <summary>NColRecalcUsesExtraReg 100c78d0 (16.44): would the value be calculated from a register that is only lent?</summary>
    public static bool borrows(Life L, long t) { var m = L.m; if (t == 0) t = L.defs[0]; return Life.at(m, t).srcs().Any(o => o.kind == 1 && (o.phys.no ? register(Life.of(o), t) : o.phys) is var r && !r.no && r.cls == 1 && lent(r)); }
    /// <summary>NColCheckForUncolored 100ca350: does it read a value that has no place yet? Registers of a memory operand count only for whole numbers</summary>
    public static bool open(Mem m, long t, bool whole) => Life.at(m, t).srcs().Any(o => o.kind == 1 && o.phys.no && ((o.fl & 0x80) == 0 || whole) && m.u32(Life.of(o).p + 8) == 0);
    /// <summary>NColPointReachesPoint 100c9ff0: does a way lead from instruction a to b?</summary>
    public static bool leads(Mem m, long a, long b) { long x = Life.block(m, a), y = Life.block(m, b); return x != y ? Life.bl(m, y).reached(x) : a < b || m.u32(m.T(0xf670) + a * 4) != 0; }
    /// <summary>NColInterveningDef 100ca070: is there another definition in the block of t that comes between d and t?</summary>
    public static bool between(Mem m, long d, long t, List<long> defs) => defs.Any(u => u != d && Life.block(m, u) == Life.block(m, t) && (u < t ? d < u || t <= d : t <= d && d < u));
    /// <summary>Tuple::AreSameFinalLeaf 100b55e0</summary>
    public static bool leaf(Tu a, Tu b) {
        if (a.no || b.no) return a.no && b.no; if (a.kind != b.kind || !Leaves.compatible(a.m, a.type, b.type)) return false; long f(Tu o, long at) => o.m.u32(o.p + at);
        return a.kind switch { 1 => f(a, 0x28) == f(b, 0x28) && (f(a, 0x28) != 0 || f(a, 0x24) == f(b, 0x24)), 4 => f(a, 0x24) == f(b, 0x24), 7 => a.val == b.val, 8 => a.m.i64(a.p + 0x24) == b.m.i64(b.p + 0x24), 5 or 6 => f(a, 0x2c) == f(b, 0x2c) && a.disp == b.disp && ((a.fl ^ b.fl) & 0x1c0f) == 0 && leaf(a.@base, b.@base) && leaf(a.index, b.index), 0xa => a.m.members(f(a, 0x24)).SequenceEqual(b.m.members(f(b, 0x24))), 0xb => true, _ => a.sym == b.sym || a.cmp(b) == 0 };          // two register sets by their contents (SbvCmp, 100b56af)
    }
    /// <summary>Tuple::LeafListsAreEquivalent 100b5570: sets of places (kind 0xb) are left out</summary>
    public static bool alike(IEnumerable<Tu> A, IEnumerable<Tu> B) { var a = A.Where(o => o.kind != 0xb).ToList(); var b = B.Where(o => o.kind != 0xb).ToList(); return a.Count == b.Count && a.Zip(b).All(z => leaf(z.First, z.Second)); }
    /// <summary>NColUniqueReachingDef 100c9ee0 (16.119): the definitions that reach the place; the answer is the number when it is exactly one, else 0. `group` = all of them, as long as they calculate the same thing</summary>
    public static long only(Life L, Fetch f, out List<long> group) {
        var m = L.m; long t = f.at; var D = L.defs; var R = D.Where(u => u == t && f.way || leads(m, u, t) && !between(m, u, t, D)).ToList(); group = R; if (R.Count == 0) return 0; if (R.Count > 1) m.hit("more than one definition reaches it"); var a = Life.at(m, R[0]);
        if (R.Any(u => Life.at(m, u) is var b && (b.op != a.op || !alike(a.srcs(), b.srcs())))) group = []; return R.Count == 1 ? R[0] : 0;
    }
}
public static class NColInSpillRange { public static long run(Mem m) => Again.emptied(m.sy(m.arg[0]), m.arg[1]) ? 1 : 0; }
public static class NColGetPhysregAssignedAtAppear { public static long run(Mem m) => Again.register(new(m, m.arg[1]), m.arg[0]).p; }
public static class NColCanExtendAlreadyProcessed { public static long run(Mem m) => Again.longer(m.arg[0], new(m, m.arg[1]), m.tu(m.arg[2]), new(m, m.arg[3])) ? 1 : 0; }
public static class NColLoadCanBeRecalcd { public static long run(Mem m) => Again.can(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[2]) ? 1 : 0; }
public static class NColBenefitOfUsesInRange { public static long run(Mem m) => Again.uses(m, m.arg[0], m.arg[1], m.arg[2], m.arg[4] == 0 ? null : new Life(m, m.arg[4]), out _); }
public static class NColRecalcUsesExtraReg { public static long run(Mem m) => Again.borrows(new(m, m.arg[0]), m.arg[1]) ? 1 : 0; }
public static class NColCheckForUncolored { public static long run(Mem m) => Again.open(m, m.arg[0], m.arg[1] != 0) ? 1 : 0; }
public static class NColUniqueReachingDef { public static long run(Mem m) => Again.only(new(m, m.arg[0]), new(m, m.arg[1]), out _); }
