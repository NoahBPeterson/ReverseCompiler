using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>the unroller's plan for a loop (loop +0x40, 0x68 bytes)</summary>
public sealed class Plan(Mem m, long p) {
    public readonly long p = p; public bool no => p == 0; long g(long o) => (int)m.i32(p + o); void s(long o, long v) => m.w32(p + o, v);
    public static Plan of(Lp l) => new(l.m, l.m.u32(l.p + 0x40)); Tu t(long o) => m.tu(m.u32(p + o));
    /// <summary>1 counted, 2 other loop with a counter, 4 sums, 5 without a counter, 6 a loop with one `if`; everything else says why nothing is done</summary>
    public long cls { get => g(0); set => s(0, value); } public long depth { get => g(4); set => s(4, value); }
    /// <summary>not 0: the whole loop becomes straight code of that many rounds</summary>
    public long complete { get => g(8); set => s(8, value); } public long floats { get => g(0xc); set => s(0xc, value); } public long amount { get => g(0x10); set => s(0x10, value); } public long blocks { get => g(0x24); set => s(0x24, value); } public long tuples { get => g(0x28); set => s(0x28, value); }
    /// <summary>how many rounds, 0 = not known</summary>
    public long count { get => m.i64(p + 0x30); set => m.w64(p + 0x30, value); }
    public Tu start => t(0x38); public Tu outer => t(0x3c); public Tu limit => t(0x40); public Tu step => t(0x44); public Tu iv => t(0x48); public Tu stepAt => t(0x4c); public Tu copyAt => t(0x50);
    public static Plan make(Lp l) { var m = l.m; if (m.u32(l.p + 0x40) == 0) m.w32(l.p + 0x40, m.alloc(0x68)); return of(l); }
    /// <summary>LurCacheUnrollInfo 10087170</summary>
    public static Plan keep(Lp l, long cls, long complete = 0, long amount = 0, long count = 0, long blocks = 0, long tuples = 0, long floats = 0) {
        var P = make(l); P.cls = cls; P.depth = l.m.T(0xef70); P.complete = complete; P.floats = floats; P.amount = amount; P.blocks = blocks; P.tuples = tuples; P.count = count; return P;
    }
    /// <summary>what the test of a counted loop found (end of LurLinearTestWithAnalysis 10088d90)</summary>
    public static void found(Lp l, Lur L) { var m = l.m; long p = m.alloc(0x68); m.w32(l.p + 0x40, p); foreach (var (o, x) in new[] { (0x38L, L.start), (0x3c, L.outer), (0x40, L.limit), (0x44, L.step), (0x48, L.iv), (0x4c, L.stepAt), (0x50, L.copyAt) }) if (x is { no: false }) m.w32(p + o, x.p); }
    /// <summary>the loop's further counters (loop +0x44): variable, step, the instruction that steps, "all readers stand behind the step", "all stand in front of it"</summary>
    public static IEnumerable<Second> seconds(Lp l) { for (long c = l.m.u32(l.p + 0x44); c != 0; c = l.m.u32(c + 0x14)) yield return new(l.m, c); }
    public IEnumerable<(Tu from, Tu copy, Tu add)> sums() { for (long c = m.u32(p + 0x58); c != 0; c = m.u32(c + 0xc)) yield return (m.tu(m.u32(c)), m.tu(m.u32(c + 4)), m.tu(m.u32(c + 8))); }
    public IEnumerable<Tu> changed() { for (long c = m.u32(p + 0x5c); c != 0; c = m.u32(c)) yield return m.tu(m.u32(c + 4)); }
}
public sealed class Second(Mem m, long p) {
    public Tu v => m.tu(m.u32(p)); public Tu step => m.tu(m.u32(p + 4)); public Tu stepAt => m.tu(m.u32(p + 8)); public bool first { get => m.u32(p + 0xc) != 0; set => m.w32(p + 0xc, value ? 1 : 0); } public bool last { get => m.u32(p + 0x10) != 0; set => m.w32(p + 0x10, value ? 1 : 0); }
    /// <summary>LurCanRenameSecondaryIV 1008a5c0</summary>
    public bool free => first || last;
}

/// <summary>LurClassifyNests 100884b0 and what it asks: every loop is prepared, sorted into a class, and gets its amount before anything is copied</summary>
public sealed class Classes(Mem m) {
    const long COPY = 0x510, PHI = 0x529, ADD = 0x52c, SUB = 0x52d, COMPARE = 0x53d; readonly Tu none = m.tu(0);
    bool speed => m.T(0xdd08) != 0;
    public bool nests(Lp first) {
        bool any = false; m.w32(m.tls + 0xef70, m.T(0xef70) + 1); foreach (var l in first.no ? [] : first.row().ToList()) {
            new Twins(m, l).hoist(); if ((l.fl & 2) != 0 && (m.u32(m.func + 0xe4) & 0x4a00000) == 0) new Twins(m, l).once(l.tail); if (!l.child.no) any |= nests(l.child); if (!speed) continue;
            var (k, count) = kind(l); prefetch(l, count);
            if (k == 1) { any |= counted(l, count); if (!Plan.of(l).no && single(l)) { m.hit("a loop with one if"); Plan.of(l).cls = 6; any = true; } } else if (k == 2) any |= other(l); else if (k == 4) any |= sums(l, count); else Plan.keep(l, k);
            var P = Plan.of(l); if (!P.no && (P.amount != 0 || P.complete != 0)) changed(l, P);
        }
        m.w32(m.tls + 0xef70, m.T(0xef70) - 1); return any;
    }
    static Tu bottom(Lp l) => l.tail.end.prev;
    static void clear(Lp l) { for (var b = l.head; b != l.tail.next; b = b.next) foreach (var x in b.list()) l.m.w8(x.p + 0x24, 0); }
    static IEnumerable<Bl> blocks(Lp l) { for (var b = l.head; b != l.tail.next; b = b.next) yield return b; }

    /// <summary>LurClassifyLoop 10088700</summary>
    (long, long) kind(Lp l) {
        if ((l.fl & 1) != 0) return (0xc, 0); if ((l.fl & 4) != 0) return (0xd, 0); if (l.head.from().Count() != 2) return (0xe, 0); if ((l.fl & 2) == 0) return (0xf, 0); var B = bottom(l); var L = new Lur(m, l, false); long count = 0; bool good = false;
        if (L.canonical(B, true) && L.compare(B) is { no: false } c && B.prev == c && L.linear(c) == 0) { good = true; count = L.count; Plan.found(l, L); } seconds(l); places(l);
        if (!good) return (nothing(l) ? 5 : 2, 0); if (L.exits().Count < 2 && m.T(0xef98) != 0 && reductions(l, L)) return (4, count); return (1, count);
    }
    bool reductions(Lp l, Lur L) { bool yes = L.reductions(); long at = Plan.of(l).p + 0x58, next = 0; foreach (var s in Enumerable.Reverse(L.sums)) { long c = m.alloc(0x10); m.w32(c, s.from.p); m.w32(c + 4, s.copy.p); m.w32(c + 8, s.add.p); m.w32(c + 0xc, next); next = c; } m.w32(at, next); return yes; }
    /// <summary>LurObtainSecondaryIvs 10088b20, LurClassifySecondaryLinearCycle 10088b90</summary>
    void seconds(Lp l) {
        var P = Plan.of(l); foreach (var phi in l.head.list().Where(x => x.op == PHI).ToList()) {
            if (!P.no && (P.iv.no || phi.dst.sym == P.iv.sym)) continue; clear(l); var L = new Lur(m, l, false); if (L.second(phi) is not { } s) continue; long c = m.alloc(0x18); var v = m.copy(phi.dst); if (v.cls is 6 or 7) v.type = s.at.type; m.w32(c, v.p); m.w32(c + 4, m.copy(s.step).p); m.w32(c + 8, s.at.p); m.w32(c + 0x14, m.u32(l.p + 0x44)); m.w32(l.p + 0x44, c);
        }
    }
    /// <summary>LurSecondaryIvPositions 10088800, LurStridePostDominatesFullAnalysis 10089f30, LurStrideDominates 10087010</summary>
    void places(Lp l) {
        foreach (var s in Plan.seconds(l)) {
            var x = s.stepAt; var S = m.blockOf(x); var v = s.v.sym.@base; var X = new Lur(m, l, false).exits(); bool reads(Tu y) => y.instr && y.srcs().Any(o => o.kind == 2 && o.sym.@base == v);
            bool behind(Tu y) { for (var z = x.next; z != S.end; z = z.next) if (z == y) return true; return false; } bool phi(Tu y) => y.op == PHI;
            bool last = X.All(b => b == l.tail || b != S && S.under(b)) && blocks(l).All(b => b == S ? !b.list().Any(y => !phi(y) && y != x && reads(y) && behind(y)) : !b.list().Any(y => !phi(y) && reads(y)) || FgFindForwardPostDominators.behind(b, S));
            bool first = !last && X.All(b => b == l.tail || b.under(S)) && blocks(l).All(b => (b != S || !b.list().Any(y => !phi(y) && y != x && reads(y) && !behind(y))) && (!b.list().Any(y => y != x && reads(y)) || b.under(S))); s.last = last; s.first = first;
        }
    }
    /// <summary>LurNothingToRename 1008a4c0</summary>
    bool nothing(Lp l) { var P = Plan.of(l); return (P.no || P.iv.no) && !Plan.seconds(l).Any(s => s.free); }
    /// <summary>LurInsertPrefetchs 10088650: only for one processor (/favor:AMD64) and more than 200 rounds</summary>
    void prefetch(Lp l, long count) { if (m.u16(m.T(0x850) + 0x35c) == 1 && count > 200) throw new NotImplementedException("LurInsertPrefetchs: /favor:AMD64"); }

    // ---------------------------------------------------------------- how often
    /// <summary>LurCountTuples 10087f90: what stands in the loop, loops inside included; null: something that must not be copied</summary>
    (int all, int blocks, int loads, int stores, int from, int to, int real, int compares)? size(Lp l) {
        int n = 0, b = 0, ld = 0, st = 0, vs = 0, vd = 0, fl = 0, fc = 0; foreach (var B in blocks(l)) {
            b++; foreach (var x in B.list()) {
                if (!Lur.admits(x)) return null; n++; if (!x.instr) continue; if (x.cls == 5) { fl++; if (x.op == COMPARE) fc++; }
                foreach (var o in x.srcs()) { if (o.kind is >= 1 and <= 6) vs++; if (o.kind == 6) ld++; } foreach (var o in x.dsts()) { if (o.kind is >= 1 and <= 6) vd++; if (o.kind == 6) st++; }
            }
        } return (n, b, ld, st, vs, vd, fl, fc);
    }
    /// <summary>LurTupleCountOfLoop 101a0410, LurBlockCountOfLoop 101a03b0: a loop inside counts as often as it will be copied</summary>
    static long weight(Lp l, bool tuples) {
        long n = blocks(l).Where(b => b.loop == l).Sum(b => tuples ? b.list().LongCount() : 1); foreach (var k in l.child.no ? [] : l.child.row()) { var P = Plan.of(k); long w = weight(k, tuples); n += !P.no && P.amount > 0 ? P.amount * w : w; } return n;
    }
    /// <summary>LurCompletelyUnroll 101a0370</summary>
    static bool whole(Lp l, long count) => count <= 10 && weight(l, false) < 5 && weight(l, true) < 0x2d;
    /// <summary>LurDetermineDoUnrollAmount 10086ac0</summary>
    long amount(Lp l, long count, out long complete, out (int all, int blocks, int loads, int stores, int from, int to, int real, int compares) z) {
        complete = 0; if (size(l) is not { } s) { Plan.of(l).cls = 0x13; z = default; return 0; } z = s; if (count != 0 && whole(l, count)) return complete = count;
        if (s.all > (s.real != 0 ? 0x80 : 0x18) || s.stores != 0 && s.loads == 0) return 0; if (s.real == 0 && (s.from == 0 && s.loads == 0 || s.to == 0 && s.stores == 0)) return 0;
        if (s.stores == s.loads && s.real == 0) return count >= 25 ? count >= 1000 && count % 3 == 0 ? 3 : 2 : 0;
        if (s.blocks >= 16) return 0; if (count > 1) for (int i = s.real != 0 && s.compares == 0 ? 10 : 6; i >= 2; i--) if (count % i == 0) return i; if (s.real > 0 && s.loads == 0 && s.all <= 84 && s.stores == 0) return 8; return count != 0 ? 8 : 4;
    }
    /// <summary>LurClassifyDo 100869c0</summary>
    bool counted(Lp l, long count) {
        positive(l); long a = amount(l, count, out long complete, out var z); if (a != 0 && !l.child.no && a * weight(l, true) > 500) a = 0; new Twins(m, l).rotates(); if (a > 0 && a == count) complete = a;
        Plan.keep(l, a < 2 ? 0x14 : 1, complete, a, count, z.blocks, z.all, z.real); return a >= 2;
    }
    /// <summary>LurClassifyWhile 101a50b0: no such loop is ever unrolled, but its yes has the whole list worked over</summary>
    bool other(Lp l) {
        long a = 0; var s = size(l); if (s is null) { if (!Plan.of(l).no) Plan.of(l).cls = 0xb; } else if (s.Value.all <= 96) a = s.Value.real > 0 ? s.Value.all < 24 ? 8 : 4 : s.Value.all < 12 ? 4 : 2; new Twins(m, l).rotates();
        var z = s ?? default; Plan.keep(l, a >= 2 ? 2 : 0x12, 0, a, 0, z.blocks, z.all, z.real); return a >= 2;
    }
    /// <summary>LurClassifyReduction 101a0170, LurDetermineReductionUnrollAmount 101a0240</summary>
    bool sums(Lp l, long count) {
        long a = 0, complete = 0; var s = size(l); if (s is { } z && !(z.blocks > 1 && z.real == 0)) {
            if (count != 0 && whole(l, count)) a = complete = count; else if (z.all <= 24) { a = 2; if (z.blocks < 16 && count > 1) for (int i = 4; i >= 2; i--) if (count % i == 0) { a = i; break; } }
        } new Twins(m, l).rotates(); if (a > 0 && a == count) complete = a; var y = s ?? default; Plan.keep(l, a < 2 ? 0x14 : complete != 0 ? 1 : 4, complete, a, count, y.blocks, y.all, y.real); return a >= 2;
    }
    /// <summary>LurSimplePreprocessDo 10086d00: a counter with a sign that is never negative is divided as one without</summary>
    void positive(Lp l) {
        var P = Plan.of(l); if (P.no || (l.fl & 2) == 0 || P.iv.cls != 1) return; if (!(P.start is { kind: 7, val: >= 0 } && P.step.val > 0) && !(P.limit is { kind: 7, val: >= 0 } && P.step.val < 0)) return; var i = P.iv; static bool plus(Tu o) => o.kind == 7 && o.val > 0;
        foreach (var b in blocks(l)) foreach (var x in b.list()) if (x.instr && x.op is 0x534 or 0x535 or 0x537 && x.cls == 1 && x.size == i.size) {
            Tu p = x.src, q = p.next; if (!(x.op != 0x537 && p.cmp(i) == 0 && plus(q)) && !(q.cmp(i) == 0 && plus(p))) continue; long T = 0x2000 | i.size; m.hit("a division without a sign"); x.type = x.dst.type = p.type = q.type = T;
        }
    }
    /// <summary>LurLoopIsOneIfIteration 100867d0, LurLoopTailIsTrivial 101d2e70: `for (..) if (i == c) ..`</summary>
    bool single(Lp l) {
        var P = Plan.of(l); if (!l.child.no || P.step.val is not (1 or -1)) return false; var j = l.head.list().LastOrDefault(x => x.instr); if (j is null || j.kind != 0x11) return false; var c = l.head.list().FirstOrDefault(x => x.instr && x.op != PHI); if (c is null || c.op != COMPARE || c.cls is not (>= 1 and <= 4)) return false;
        if ((j.cc & 0x1f) != 2 || !Ssa.once(j.src.next) || j.src.next.sym.def != c) return false; var v = P.iv; var L = new Lur(m, l, false); Tu a = c.src, b = a.next; bool isv(Tu o) => o.kind is 1 or 2 && !v.no && o.sym == v.sym; Tu other;
        if (isv(a) && L.stays(b)) other = b; else if (isv(b) && a.kind is 1 or 2 or 5 or 6 && L.stays(a)) other = a; else return false; m.w32(l.p + 0x48, other.p); var to = l.head.to().ToList(); if (m.blockOf(j.label()) != l.tail || to.Count != 2 || !to.Any(w => w.to == l.tail)) return false;
        foreach (var x in l.tail.list()) if (x.instr) { if (x.op == PHI) continue; if (x.op == COMPARE) return true; if (x.op is not (COPY or ADD or SUB)) return false; var d = x.dst; if (d.kind is not (1 or 2)) return false; if (Ssa.once(d) || !v.no && v.sym.@base == d.sym.@base || Plan.seconds(l).Any(s => s.v.sym.@base == d.sym.@base)) continue; return false; } return false;
    }

    // ---------------------------------------------------------------- what changes in the loop
    /// <summary>LurCollectModified 10049c70</summary>
    void changed(Lp l, Plan P) {
        var T = new Twins(m, l); var L = new List<Tu>(); foreach (var b in blocks(l)) foreach (var x in b.list()) if (x.instr) foreach (var d in x.dsts()) {
            if (Ssa.once(d) || still(l, T, d) || L.Any(q => q.cmp(d) == 0)) continue; L.Add(d); long c = m.alloc(8); m.w32(c, m.u32(P.p + 0x5c)); m.w32(c + 4, m.copy(d).p); m.w32(P.p + 0x5c, c);
        }
    }
    /// <summary>LurInvariantDst 1004a570, LurInvariantSrc 1004b070: is it the same in every round?</summary>
    bool still(Lp l, Twins T, Tu d) {
        if (d.kind is not (1 or 2) || d.kind == 2 && (d.fl & 0x2100) != 0) return false; if (d.kind == 1 && d.phys is { no: false, cls: 1, id: >= 0x80 and <= 0x8f }) return true; var x = Ssa.link(d); if (x.no) return false; if (!T.inside(x)) return true;
        if (x.op == PHI || !x.dst.next.no || x.effect(true)) return false; foreach (var o in x.srcs()) {
            if (o.kind is 3 or 4 or 7 or 8) continue; if ((o.fl & 0x2100) != 0) return false; var f = Ssa.link(o); if (!f.no) { if ((m.u32(f.p + 0x14) & 3) == 1) continue; if (!still(l, T, f)) return false; } else if (!new Lur(m, l, false).unchanged(o)) return false;
        } return true;
    }
}

/// <summary>FgFindForwardPostDominators 10085e60: block +0xa0 = the blocks every way out of the function goes through behind this one, ways back left out; the block itself is not in its own set</summary>
public static class FgFindForwardPostDominators {
    public static bool behind(Bl a, Bl b) { var m = a.m; long set = m.u32(m.u32(a.p + 0xa0)), n = b.id; return (m.u32(set + (n >> 6) * 8 + ((n & 32) != 0 ? 4 : 0)) >> (int)(n & 31) & 1) != 0; }
    public static void run(Mem m) {
        var B = m.blocks().ToList(); var S = B.ToDictionary(b => b.p, b => new HashSet<long> { b.id }); var last = B[^1]; S[last.p] = [last.id]; for (bool again = true; again;) {
            again = false; for (int i = B.Count - 2; i >= 0; i--) { HashSet<long>? w = null; foreach (var a in B[i].to()) if (B[i].id < a.to.id) { if (w is null) w = [.. S[a.to.p]]; else w.IntersectWith(S[a.to.p]); } w ??= []; w.Add(B[i].id); if (!w.SetEquals(S[B[i].p])) { S[B[i].p] = w; again = true; } }
        }
        long n = m.T(0xdc50); foreach (var b in B) { S[b.p].Remove(b.id); long v = m.alloc(8), w = m.alloc((n + 63 >> 6) * 8 + 8); m.w32(v, w); m.w32(v + 4, n); foreach (long k in S[b.p]) { long at = w + (k >> 6) * 8 + ((k & 32) != 0 ? 4 : 0); m.w32(at, m.u32(at) | 1L << (int)(k & 31)); } m.w32(b.p + 0xa0, v); }
    }
    static string text(Mem m, Bl b, int n) => string.Join(" ", Enumerable.Range(0, n).Where(k => { long set = m.u32(m.u32(b.p + 0xa0)); return (m.u32(set + (k >> 6) * 8 + ((k & 32) != 0 ? 4 : 0)) >> (k & 31) & 1) != 0; }));
    public static IEnumerable<string> check(Mem a, Mem b) { int n = (int)a.T(0xdc50); foreach (var (x, y) in a.blocks().Zip(b.blocks())) if (text(a, x, n) is var s && text(b, y, n) is var t && s != t) yield return $"block {x.id}: model {s}, real {t}"; }
}

/// <summary>LurUnroll 100866b0: small loops with a known number of rounds become straight code, others get several rounds in one</summary>
public static class LurUnroll {
    public static void run(Mem m) {
        foreach (long f in new[] { 0xed68L, 0xed6c, 0xef70 }) m.w32(m.tls + f, 0); FgFindForwardPostDominators.run(m); foreach (var b in m.blocks()) foreach (var x in b.list()) if (x.instr) m.w32(x.p + 0x2c, b.p);
        m.w32(m.tls + 0xf2dc, m.emptySet(0x16)); for (long i = 0; i < 128; i++) m.w32(m.tls + 0xf0dc + i * 4, 0); foreach (var x in m.list()) m.w8(x.p + 0x24, 0);
        bool any = new Classes(m).nests(new(m, m.u32(m.func + 0xc))); if (any) { new Copies(m).run(new(m, m.u32(m.func + 0xc))); m.line = 0; } foreach (var b in m.blocks()) foreach (var x in b.list()) if (x.instr) m.w32(x.p + 0x2c, 0); end(m);
    }
    /// <summary>the second part of LurEndUnroll 10162350</summary>
    static void end(Mem m) { m.w32(m.tls + 0xf2dc, 0); SsaOptimizeEnd.run(m); foreach (var x in m.list()) m.w8(x.p + 0x24, 0); }
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
}

/// <summary>LurClassifyNests 100884b0 as a step of its own: the list, the answer, and all plans</summary>
public static class LurClassifyNests {
    public static void run(Mem m) => m.answer = new Classes(m).nests(new(m, m.arg[1])) ? 1 : 0;
    static string leaf(Tu o) => o.no ? "-" : Expr.show(o); static string sym(Tu o) => o.no ? "-" : $"{o.sym.@base.id}+{o.sym.off}";
    static IEnumerable<string> plans(Mem m, Lp l) {
        foreach (var k in l.no ? [] : l.row()) {
            var P = Plan.of(k); string head = $"loop at {k.head.id}: "; if (P.no) yield return head + "no plan"; else { yield return head + $"class {P.cls:x} depth {P.depth} complete {P.complete} amount {P.amount} count {P.count}" + (P.amount == 0 ? "" : $" floats {P.floats} blocks {P.blocks} tuples {P.tuples}"); yield return head + $"iv {sym(P.iv)} {(P.start.no ? "" : P.start.kind == 7 ? P.start.val : "v")} step {(P.step.no ? "-" : P.step.val)} sums {P.sums().Count()} changed {string.Join(" ", P.changed().Select(o => o.kind is 1 or 2 ? sym(o) : $"k{o.kind}"))}"; }
            yield return head + "seconds " + string.Join(", ", Plan.seconds(k).Select(s => $"{sym(s.v)} by {s.step.val} {(s.first ? "f" : "")}{(s.last ? "l" : "")}")); foreach (string s in plans(m, k.child)) yield return s;
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (string s in Ssa.check(a, b)) yield return s; foreach (var (s, t) in plans(a, new(a, a.arg[1])).Zip(plans(b, new(b, a.arg[1])))) if (s != t) yield return $"{s} / real {t}"; }
}
