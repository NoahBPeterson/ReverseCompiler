using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>The opening of GlobalOptimize 1009c270 for functions with `__try`, and for functions with `try` under /EHa (function flag 0x4000000, or 0x800000 without 0x20): which assignments inside a guarded stretch have to
/// reach memory because a handler, or the code behind it, may read them. All other plain variables may live in registers there</summary>
public static class WriteThrough {
    public static bool wanted(Mem m) => (m.u32(m.func + 0xe4) & 0x4000000) != 0 || (m.u32(m.func + 0xe4) & 0x800020) == 0x800000;

    /// <summary>a mark behind the entry sets every plain variable, so that every reader has a definition; it goes again at the end</summary>
    public static void run(Mem m) {
        var entry = m.first; while (entry.kind != 0x17) entry = entry.next; var mark = m.make(0x14, 0x577, m.glob(0x103e791c)); mark.bd |= 1;
        foreach (var v in m.symbols().ToList()) if (v.cls != 0x10 && plain(v)) { var o = m.make(2, 0x4fc, v.type); o.sym = v; mark.appendDst(o); }
        mark.after(entry); m.hit("write through: the function is looked at"); new Ssa(m).round(false, false, 0, false); SsaPrunePhis.run(m); RgnPropagateRegionsThruFlowGraph.run(m); GdfInitFlowGraph.init(m, 5); SsaDeriveEHWriteThroughScalars.run(m); SsaOptimizeEnd.run(m); mark.remove();
    }
    /// <summary>a variable or parameter that is no part of another one and whose address stays at home</summary>
    internal static bool plain(Sy v) => v.@base.part.no && v.cls is 3 or 4 or 5 or 6 && v.@base.part.no && ((v.b9 & 2) == 0 || (v.ba & 0x80) == 0);
}

/// <summary>SsaDeriveEHWriteThroughScalars 101e4fc0</summary>
public static class SsaDeriveEHWriteThroughScalars {
    const long SET = 0x5c;                                                                                  // of a region: the variables that are written through in it (by number)
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s; long f = a.T(0xecf0);
        if (f != 0) foreach (long n in a.members(f)) { string A = string.Join(",", a.inside(n).Select(v => v.id)), B = string.Join(",", b.inside(n).Select(v => v.id)); if (A != B) yield return $"alias set {n}: model {A}, real {B}"; }
        foreach (var (p, q) in Rgn.regions(a).Zip(Rgn.regions(b))) { string A = set(a, p), B = set(b, q); if (A != B) yield return $"region {a.u32(p)} of kind {Rgn.kind(a, p)}: model {A}, real {B}"; }
    }
    static string set(Mem m, long r) => m.u32(r + SET) is var s && s == 0 ? "-" : string.Join(",", m.members(s));

    public static void run(Mem m) {
        foreach (var b in m.blocks()) b.fl &= ~2L; assignments(m); long shared = m.T(0xecf0);
        foreach (var x in m.list()) {
            long r; if (!x.instr || x.dst.no || (r = Rgn.of(x)) == 0) continue; long through = m.u32(r + SET);
            if (x.kind == 0x14) {                                                                           // a mark of a handler touches only what is written through
                foreach (var o in x.dsts()) if (o.kind == 0xb && m.has(shared, m.u32(o.p + 0x24))) { long n = m.u32(o.p + 0x24); foreach (var v in m.inside(n).ToList()) if (WriteThrough.plain(v) && !m.has(through, v.id)) { m.hit("write through: a handler does not see the variable"); drop(m, n, v); } }
            } else if (x.dst.kind == 2 && m.has(through, x.dst.sym.id)) x.dst.fl |= 0x2000;
        }
    }
    /// <summary>ItfRemoveSymFromPasIndex 101ccca0: a variable leaves an alias set</summary>
    static void drop(Mem m, long n, Sy v) {
        n = m.root(n); if (m.has(m.T(0xecdc), n)) return; long bits = m.u32(m.T(0xebf4) + n * 4), at = m.T(0xebf0) + n * 4; if (bits == 0) return;
        for (; m.u32(at) is var c && c != 0; at = c) {
            if (m.u32(c + 4) != v.p) continue; long k = 0; for (long e = m.T(0xecec); e != 0; e = m.u32(e)) if (m.u32(e + 4) == v.p) { k = m.u32(e + 8); break; }
            long w = m.u32(bits) + (k >> 6) * 8 + (k & 32) / 8; m.w32(w, m.u32(w) & ~(1L << (int)(k & 31))); m.w32(at, m.u32(c)); return;
        }
    }

    // ---------------------------------------------------------------- which assignments are written through
    static bool scalar(Tu o) => (o.kind == 2 || o.kind == 1 && o.sym.cls == 3 && o.sym.def.no) && WriteThrough.plain(o.sym);
    /// <summary>SsaDeriveWriteThroughScalarsTD 101e5160</summary>
    static void assignments(Mem m) {
        foreach (var b in m.blocks()) foreach (var x in b.list().Reverse().ToList()) {
            if (!x.instr || x.op is 0x529 or 0x577 || x.kind == 0x17) continue;
            foreach (var d in x.dsts()) if (scalar(d) && (m.u32(d.p + 0x14) & 3) == 2) assignment(m, d, x);
        }
    }
    /// <summary>SsaBasedGnarlyEhDefTD 101e4d80: the readers of the assignment decide; the innermost guarded stretch that also holds all of them gets the variable into its list</summary>
    static void assignment(Mem m, Tu d, Tu x) {
        long r = guarded(x); if (r == 0) { for (long c = m.T(0xdb4c); c != 0; c = m.u32(c)) if (m.u32(c + 4) == d.sym.p) return; if ((d.sym.ba & 1) == 0) d.fl &= ~0x2000L; return; }
        var readers = new List<Tu>();
        if (d.cls == 5 && (m.u32(m.T(0xdcd0) + 0x20) & 0x10000) != 0 || (d.sym.b9 & 2) != 0 && (d.sym.ba & 0x80) != 0) { m.hit("write through: a real number under /fp:except, or an address that is known"); through(m, d, m.tu(0), true); }
        else { bool around = collect(d, readers, new()); if (!readers.Any(u => through(m, d, u, around))) { d.fl &= ~0x2000L; return; } }
        foreach (var u in readers) { long at = Rgn.of(u); if (at != 0 && Rgn.kind(m, at) != 2) while (!inner(m, at, r) && Rgn.kind(m, r) != 2) r = m.u32(r + 0x10); }
        mark(m, d.sym.id, r);
    }
    /// <summary>SsaSehCollectUseFromDef 101e53f0: the readers, through phis and through copies that end in the same variable. True when the walk comes back to a definition it knows</summary>
    static bool collect(Tu d, List<Tu> readers, HashSet<long> seen) {
        if (!seen.Add(d.m.u32(d.p + 0x14) >> 2)) return true; bool back = false;
        foreach (var (_, u) in Uses.of(d).ToList()) {
            if (u.op == 0x529) { back |= collect(u.dst, readers, seen); continue; } if (!readers.Contains(u)) readers.Insert(0, u);
            if (!u.dst.no && Ssa.operand(u.dst)) foreach (var (_, c) in Uses.of(u.dst).ToList()) if (c.op is 0x510 or 0x525 && (c.dst.kind == 2 || c.dst.kind == 1 && c.dst.sym.cls == 3 && c.dst.sym.def.no) && c.dst.sym == d.sym) back |= collect(c.dst, readers, seen);
        }
        return back;
    }
    /// <summary>SsaFindContainingSehTry 101e52d0: the `try` an instruction stands in; for one in a handler the `try` around its own</summary>
    static long guarded(Tu x) {
        if (x.kind == 0x17) return 0; var m = x.m; long r = Rgn.of(x); if (r == 0) return 0; if (Rgn.kind(m, r) > 3) for (r = m.u32(m.u32(r + 0x10) + 0x10); r != 0 && Rgn.kind(m, r) != 3; r = m.u32(r + 0x10)) { }
        return r == 0 || Rgn.kind(m, r) == 2 ? 0 : r;
    }
    /// <summary>RgnIs1DominatedBy2 101e42e0</summary>
    static bool inner(Mem m, long a, long b) { for (; a != 0; a = m.u32(a + 0x10)) if (a == b) return true; return false; }
    static bool looped(Mem m, long r) { var t = m.tu(m.u32(r + 8)); while (t.kind != 0x19) t = t.prev; return m.u32(m.u32(t.p + 0x28) + 0xac) != 0; }
    /// <summary>SsaOptimizeWriteThru 101e5320: can the reader see the value without the normal way? Then the assignment is written through, in the `try` around it or, in a loop, in the ones around that</summary>
    static bool through(Mem m, Tu d, Tu u, bool always) {
        var x = m.tu(m.u32(d.p + 0x18)); if (!always && (together(m, x, u) || !reaches(m, x, u))) return false; m.hit("write through: an assignment"); d.fl |= 0x2000; d.sym.@base.ba |= 4;
        long r = guarded(x), s; if (r == 0) r = Rgn.of(x); do { s = r; if (!looped(m, s)) break; r = m.u32(s + 0x10); } while (Rgn.kind(m, r) != 2); mark(m, d.sym.id, s); return true;
    }
    /// <summary>SsaSehMarkWriteThru 101e5560: with everything inside</summary>
    static void mark(Mem m, long n, long r) { if (m.u32(r + SET) == 0) m.w32(r + SET, m.emptySet(0x1b)); else if (m.has(m.u32(r + SET), n)) return; m.put(m.u32(r + SET), n); foreach (long c in Rgn.children(m, r)) mark(m, n, c); }
    /// <summary>SsaTryRegionLCA 101e55b0: both stand in the same stretch, or the reader in a `try` directly inside it that no loop repeats</summary>
    static bool together(Mem m, Tu x, Tu u) {
        long a = Rgn.of(x), b = Rgn.of(u); if (a == 0) return false; if (a == b) return true;
        if (Rgn.kind(m, b) == 3 && !looped(m, b)) for (b = m.u32(b + 0x10); b != 0 && Rgn.kind(m, b) == 3; b = m.u32(b + 0x10)) if (a == b) return true; return false;
    }
    /// <summary>SsaDefReachesAsynchronously 101e4ee0: from the assignment a fault may lead to the reader</summary>
    static bool reaches(Mem m, Tu x, Tu u) {
        long from = Rgn.of(x), to = Rgn.of(u), last = 0;
        for (long r = guarded(x); r != 0; r = m.u32(r + 0x10)) {
            if (Rgn.kind(m, r) != 3) continue; bool holds = inner(m, to, r); long own(long k) => Rgn.children(m, r).FirstOrDefault(c => Rgn.kind(m, c) == k);
            if (own(5) is var f && f != 0) { if (holds) return handler(m, from, to, f); last = f; if ((m.u8(f + 0x14) & 1) != 0) return true; continue; }
            if (!holds) return true; if (own(4) is var e && e != 0) return handler(m, from, to, e); return Rgn.children(m, r).Any(c => Rgn.kind(m, c) == 8 && handler(m, from, to, c));
        }
        return last == 0;
    }
    /// <summary>SsaReachesThroughHandler: the reader stands in this handler and the assignment does not: only when it is really inside</summary>
    static bool handler(Mem m, long from, long to, long h) { long c = to; while (c != 0 && Rgn.kind(m, c) == 3) c = m.u32(c + 0x10); return c != h || inner(m, to, h) && !inner(m, from, h); }
}
/// <summary>GlobalOptimize up to the end of its opening for guarded functions</summary>
public static class ChainToWriteThrough {
    public const long at = 0x1009c270; public const string until = "GoptReverseCopyProp"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => SsaDeriveEHWriteThroughScalars.check(a, b);
    public static void run(Mem m) { m.w8(m.tls + 0xde5c, 0); ChainToHash.step(m, () => GoptInitFunc.run(m)); m.w32(m.tls + 0xde48, 0); ChainToHash.step(m, () => GoptSimpleConstantFoldFunc.run(m)); ChainToHash.step(m, new Canon(m, true).all); ChainToHash.step(m, () => GoptSingleUseCopyPropRebuildCandidateList.run(m)); if (WriteThrough.wanted(m)) WriteThrough.run(m); }
}
