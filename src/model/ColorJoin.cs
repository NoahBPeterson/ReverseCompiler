using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>A lifetime of the register allocator (its record at T+0xf640) and what the steps behind the tables ask about it (ch16 16.17, 16.19). Lists of numbers and of ranges are read and written as a whole</summary>
public sealed class Life(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p;
    public static Life of(Mem m, long n) => new(m, NColDoLiveness.life(m, n)); public static Life of(Mem m, Sy v) => of(m, m.u32(v.@base.p + 0x38)); public static Life of(Tu o) => of(o.m, o.sym);
    public static IEnumerable<Life> all(Mem m) { for (long i = 1; i <= m.T(0xf6b8); i++) yield return of(m, i); }
    public long no => (p - m.T(0xf640)) / NColDoLiveness.LIFE; public static bool operator ==(Life a, Life b) => a.p == b.p; public static bool operator !=(Life a, Life b) => a.p != b.p; public override bool Equals(object? o) => o is Life l && l.p == p; public override int GetHashCode() => p.GetHashCode();
    long g(long f) => m.u32(p + f); void s(long f, long v) => m.w32(p + f, v);
    public Sy sym => m.sy(g(4)); public long first { get => g(0x40); set => s(0x40, value); } public long last { get => g(0x44); set => s(0x44, value); } public long marks => g(0x50); public long fl { get => g(0x4c); set => s(0x4c, value); }
    public long partner { get => g(0x38); set => s(0x38, value); } public long partnerAt { get => g(0x54); set => s(0x54, value); } public long whole { get => g(0x2c); set => s(0x2c, value); }
    /// <summary>a chain of nodes {next, number}: definitions +0x14, uses +0x18, all appearances +0x1c</summary>
    public List<long> numbers(long f) => [.. NColBuildInfo.chain(m, p + f).Select(c => m.u32(c + 4))]; public List<long> defs => numbers(0x14); public List<long> uses => numbers(0x18); public List<long> seen => numbers(0x1c);
    public void write(long f, List<long> L) => write(m, p + f, L); public static void write(Mem m, long at, List<long> L) { long next = 0; for (int i = L.Count - 1; i >= 0; i--) { long c = m.alloc(8); m.w32(c, next); m.w32(c + 4, L[i]); next = c; } m.w32(at, next); }
    /// <summary>NColRemoveFromTupList 1009adf0</summary>
    public void forget(long f, long t) { var L = numbers(f); L.Remove(t); write(f, L); }
    /// <summary>NColMergeLists 10187560</summary>
    public void add(long f, List<long> more) { var L = numbers(f); int i = 0; foreach (long t in more) { while (i < L.Count && L[i] < t) i++; L.Insert(i++, t); } write(f, L); }
    public static List<long[]> ranges(Mem m, long at) => [.. NColBuildInfo.chain(m, at).Select(c => new[] { m.u32(c + 8), m.u32(c + 0xc) })]; public List<long[]> life => ranges(m, p + 0x10);
    public static void write(Mem m, long at, List<long[]> L) { long was = 0; foreach (var r in L) { long c = m.alloc(0x10); m.w32(c + 4, was); m.w32(c + 8, r[0]); m.w32(c + 0xc, r[1]); m.w32(was == 0 ? at : was, c); was = c; } if (was == 0) m.w32(at, 0); }
    public static long block(Mem m, long t) => m.u32(m.T(0xf650) + t * 4); public static Tu at(Mem m, long t) => m.tu(m.u32(m.T(0xf654) + t * 4)); public static Bl bl(Mem m, long b) => new(m, m.u32(m.T(0xf64c) + b * 4));
    /// <summary>do two numbers that follow each other belong together: in one block, or a way leads from the first block to the second</summary>
    public static bool joins(Mem m, long a, long b) { long x = block(m, a), y = block(m, b); return x == y || bl(m, x).to().Any(w => w.to.p == bl(m, y).p); }
    /// <summary>NColMergeTupleRegions 10187210. Not symmetrical: a range that starts directly behind another one is not united with it</summary>
    public static void merge(Mem m, long at, List<long[]> what) {
        var R = ranges(m, at); int i = 0; foreach (var (s, e) in what.Select(r => (r[0], r[1])).ToList()) {
            long end; for (; ; i++) {
                if (i == R.Count) { R.Add([s, e]); end = -1; break; } var r = R[i]; end = r[1];
                if (e < r[0]) { if (e + 1 == r[0] && joins(m, e, r[0])) r[0] = s; else { R.Insert(i, [s, e]); end = e; } break; }
                if (s <= end) { if (s < r[0]) r[0] = s; if (end < e) r[1] = end = e; break; }
            }
            if (end >= 0) while (i + 1 < R.Count && R[i + 1] is var n && (n[0] <= end || n[0] == end + 1 && joins(m, end, end + 1))) { R.RemoveAt(i + 1); if (end <= n[1]) { R[i][1] = n[1]; break; } }
        }
        write(m, at, R);
    }
    /// <summary>the first operand that is a register or a named place and shares bytes with the variable: FindSrcSym 10060880, FindDstSym 10069360</summary>
    public static Tu find(IEnumerable<Tu> L, Sy v) => L.FirstOrDefault(o => o.kind is 1 or 2 && (o.sym == v || o.sym.@base == v.@base && Grg.over(o.sym, v)), v.m.tu(0));
    /// <summary>the loads that were taken out of it</summary>
    public IEnumerable<long> loads => NColBuildInfo.chain(m, p + 0x34).Select(c => m.u32(c + 0x14));
    /// <summary>NColCandModifiedInLife 1009afb0: is this one written while `b` lives? With `copies` a copy of `b` into it does not count, nor a write by the instruction that reads `b` for the last time</summary>
    public bool written(Life b, long except, bool copies) {
        var B = b.life; foreach (long u in defs) for (int i = 0; i < B.Count; i++) if (B[i][0] <= u && u <= B[i][1] && u != except) {
                    if (!copies || u != B[i][1]) return true; if (copyOf(b, u)) continue; var x = at(m, u); if (!x.instr || find(x.srcs(), b.sym).no) return true; if (i + 1 < B.Count && B[i + 1][0] <= u + 1) return true;
                }
        return loads.Any(t => B.Any(r => r[0] <= t && t <= r[1]));
    }
    /// <summary>NColIgnoreSubsumptionPoint 101a4af0: is instruction u the copy of `b` into this one?</summary>
    public bool copyOf(Life b, long u) { var x = at(m, u); if (!x.instr || !NColBuildInfo.copy(x)) return false; var D = x.dsts().ToList(); var a = x.src; return D.Count == 1 && D[0].kind == 1 && D[0].sym == sym && D[0].phys.no && a.kind == 1 && a.sym == b.sym && a.phys.no && marks == b.marks; }
    /// <summary>NColCandUsedInLife 101ad5b0: is this one read between the start of the other's first range and the end of its last one?</summary>
    public bool used(Life b) { var B = b.life; long s = B[0][0], e = B[^1][1]; return uses.Any(u => s <= u && u <= e && (u != s || !b.sets(u))); }
    /// <summary>NColIsNoLoadDef 1006b660: is it written there without its old value being needed?</summary>
    public bool sets(long t) {
        var x = at(m, t); if (!x.instr) return false; var d = find(x.dsts(), sym); if (d.no || !find(x.srcs(), sym).no) return false; if (d.sym == sym || whole != 0 && m.has(whole, t)) return true;
        long b = block(m, t); return !m.has(m.u32(NColDoLiveness.record(m, b)), no) && !defs.TakeWhile(u => u != t).Any(u => block(m, u) == b);
    }
    /// <summary>NColTupRemove 100b98f0: an instruction goes, a mark takes its place and its number</summary>
    public static void drop(Mem m, long t, bool regions) {
        var x = at(m, t); if (regions) foreach (var o in x.srcs()) if (o.kind == 1 && o.phys.no) of(o).regionUse(t); var y = m.make(0x14, 0x577, 0x8000); y.bd |= 1; y.line = x.line;
        for (long q = m.T(0xf6d4); q != 0; q = m.u32(q)) foreach (long f in new[] { 0xcL, 0x10, 8 }) if (m.u32(q + f) == x.p) m.w32(q + f, y.p); y.before(x); x.remove(); m.w32(m.T(0xf654) + t * 4, y.p);
    }
    /// <summary>NColRemoveRegionUse 100c66e0: off the uses of the finished region that holds t</summary>
    public void regionUse(long t) { foreach (long r in NColBuildInfo.chain(m, p + 8)) if (ranges(m, r + 0x10).Any(w => w[0] <= t && t <= w[1])) { var L = NColBuildInfo.chain(m, r + 0x18).Select(c => m.u32(c + 4)).ToList(); if (L.Remove(t)) write(m, r + 0x18, L); return; } }
    /// <summary>NColRemoveUse 1009a9c0; the last tuple is not corrected</summary>
    public void unuse(long t) { forget(0x18, t); forget(0x1c, t); if (first == t) first = seen.FirstOrDefault(); regionUse(t); }

    /// <summary>NColUpdateLiveness 10187060: this one lives from now on wherever L lives</summary>
    public void also(Life L) { foreach (var r in L.life) for (long b = block(m, r[0]); b <= block(m, r[1]); b++) foreach (long f in new[] { 0L, 4 }) if (m.u32(NColDoLiveness.record(m, b) + f) is var s && m.has(s, L.no)) m.put(s, no); merge(m, p + 0x10, L.life); }

    /// <summary>everything the record says, for comparing two of them</summary>
    public string text() {
        string row(List<long> L) => string.Join(" ", L); string set(long f) => g(f) == 0 ? "-" : string.Join(",", m.members(g(f))); if (g(4) == 0) return "gone";
        string regions = string.Join(" ", NColBuildInfo.chain(m, p + 8).Select(r => new Region(m, r).text()));
        return $"{sym.id} [{string.Join(" ", life.Select(r => $"{r[0]}-{r[1]}"))}] {first}..{last} d {row(defs)} u {row(uses)} all {row(seen)} with {(partner == 0 ? 0 : m.u32(partner + 0x20)):x} at {partnerAt} marks {marks} size {m.u16(p + 0x58)} sets {set(0x20)}/{set(0x24)}/{set(0x28)}/{set(0x2c)} home {(g(0x30) == 0 ? "-" : Expr.show(m.tu(g(0x30)), true) + "/" + m.u32(m.tu(g(0x30)).sym.@base.p + 0x40))} loads {string.Join(" ", loads)} f{fl:x} prio {g(0x48):x} {regions}";
    }
    /// <summary>list, lifetimes, borders of the blocks and the table of instructions</summary>
    public static IEnumerable<string> compare(Mem a, Mem b) {
        foreach (string s in Grg.operands(a, b)) yield return s; for (long i = 1; i <= a.T(0xf6b8); i++) if (of(a, i).text() is var x && of(b, i).text() is var y && x != y) yield return $"lifetime {i}: model {x}, real {y}";
        for (long i = 0; i < a.T(0xf690); i++) foreach (long f in new[] { 0L, 4, 8, 0xc }) if (NColDoLiveness.sets(a, NColDoLiveness.record(a, i) + f) is var x && NColDoLiveness.sets(b, NColDoLiveness.record(b, i) + f) is var y && x != y) yield return $"block +{f:x}: number {i}, model {x}, real {y}";
        long t = 0; foreach (var x in a.list()) if (at(a, ++t).p != x.p) { yield return $"instruction {t} of the table"; break; }
    }
}

/// <summary>NColSubsumption 1009ab40 (16.16): the two sides of a register copy become one lifetime when neither is written while the other one lives; the copy goes</summary>
public static class NColSubsumption {
    public static IEnumerable<string> check(Mem a, Mem b) => Life.compare(a, b);
    public static void run(Mem m) {
        long M = m.arg[0]; bool plain(Life l) => l.sym.cls == 3 && l.sym.def.no;
        for (long i = 1; i <= M; i++) {
            var D = Life.of(m, i); foreach (long t in D.defs) {
                var x = Life.at(m, t); if (!NColBuildInfo.copy(x)) continue; var to = x.dst; var a = x.src; if (x.dsts().Count() != 1 || to.sym.@base != to.sym || a.kind != 1 || !a.phys.no || a.sym.off != 0) continue; var S = Life.of(a);
                if (D.marks != S.marks || D.written(S, t, true)) continue; if (S.written(D, 0, true)) { var d = S.defs; if (S.uses.Count > 1 || d.Count != 1 || D.used(S) || Life.block(m, d[0]) != Life.block(m, t)) continue; m.hit("joined although the source is written while the target lives"); }
                bool keep = to.size > S.sym.size || to.size == S.sym.size && a.sym == a.sym.@base && !(plain(D) && !plain(S)); var K = keep ? D : S; var G = keep ? S : D; m.hit(keep ? "a copy: the target stays" : "a copy: the source stays");
                D.forget(0x14, t); D.forget(0x1c, t); S.forget(0x18, t); S.forget(0x1c, t); combine(K, G); if (t == K.first) K.first = K.seen[0]; if (t == K.last) K.last = K.seen[^1]; Life.drop(m, t, false); if (keep) i--; break;
            }
        }
    }
    /// <summary>NColCombineLifetimes 101475b0 (16.18): K takes over what G was</summary>
    static void combine(Life K, Life G) {
        var m = K.m; if (K.partner == 0 && G.partner != 0) { K.partner = G.partner; K.partnerAt = G.partnerAt; } Sy k = K.sym, g = G.sym; bool wider = k.size != g.size; Sy part(Sy v) => m.part(k, v.off, v.type, v.size);
        foreach (long t in G.uses) { var o = Life.find(Life.at(m, t).srcs(), g); o.sym = part(o.sym); }
        foreach (long t in G.defs) { var o = Life.find(Life.at(m, t).dsts(), g); if (wider && o.sym == g) { m.hit("a smaller lifetime is written as a whole"); if (K.whole == 0) K.whole = m.emptySet(8); m.put(K.whole, t); } o.sym = part(o.sym); }
        foreach (var r in G.life) for (long b = Life.block(m, r[0]); b <= Life.block(m, r[1]); b++) foreach (long f in new[] { 0L, 4 }) if (m.u32(NColDoLiveness.record(m, b) + f) is var s && m.has(s, G.no)) m.put(s, K.no);
        foreach (long f in new[] { 0x18L, 0x14, 0x1c }) K.add(f, G.numbers(f)); Life.merge(m, K.p + 0x10, G.life); K.first = Math.Min(K.first, G.first); K.last = Math.Max(K.last, G.last);
        if (G.whole != 0) { if (K.whole == 0) K.whole = G.whole; else m.fill(K.whole, [.. m.members(K.whole).Union(m.members(G.whole)).Order()]); } for (long f = 0; f < NColDoLiveness.LIFE; f += 4) m.w32(G.p + f, 0);
    }
}
