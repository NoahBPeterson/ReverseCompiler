using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>A stretch of a region that gets the register, one record of 0x18 bytes in the tables at T+0xf668 and T+0xf66c: from, to, first and last appearance in it, their weighted number, and whether the value ends there</summary>
public readonly record struct Piece(long from, long to, bool ends, long first = 0, long last = 0, long count = 0) {
    public static List<Piece> read(Mem m, long at, long n) => [.. Enumerable.Range(0, (int)n).Select(i => m.T(at) + i * 0x18L).Select(c => new Piece(m.u32(c), m.u32(c + 4), m.u32(c + 0x14) != 0, m.u32(c + 8), m.u32(c + 0xc), m.u32(c + 0x10)))];
    public static void write(Mem m, long at, List<Piece> P) { long c = m.T(at); foreach (var p in P) { m.w32(c, p.from); m.w32(c + 4, p.to); m.w32(c + 8, p.first); m.w32(c + 0xc, p.last); m.w32(c + 0x10, p.count); m.w32(c + 0x14, p.ends ? 1 : 0); c += 0x18; } }
}

/// <summary>NColBestCoverage 1006a030 (ch16b 16.110): no register is free in the whole region. For each one the connected groups of blocks in which it is free are built, and the group wins that saves the most: uses and definitions in it (four times as much for every loop around them) less the loads needed at its ways in</summary>
public sealed class Cover {
    readonly Mem m; readonly Life L; readonly Region R; readonly long s, e; readonly bool speed, whole; readonly List<long[]> W; readonly Dictionary<long, long[]> of = []; readonly Dictionary<long, List<long>> at = []; readonly List<long> seen = []; readonly HashSet<long> mine; readonly int total;
    /// <summary>first and last instruction of a block by number</summary>
    public static long head(Mem m, long b) => m.u32(NColDoLiveness.record(m, b) + 0x24); public static long tail(Mem m, long b) => head(m, b + 1) - 1;
    long head(long b) => head(m, b); long tail(long b) => tail(m, b); long block(long t) => Life.block(m, t);
    public static int weight(Mem m, long t, int k) => m.T(0xdd08) != 0 ? 1 << (int)(k * m.u32(m.T(0xf674) + t * 4) & 0x1f) : 1; int price(long t) => weight(m, t, 2);
    /// <summary>NColCanUsePhysregAtStartPoint 1005e8b0, NColCanUsePhysregAtEndPoint 101925c0: may the stretch begin (end) at an instruction where another value leaves (enters) the register?</summary>
    public static bool opens(Life L, long t, Sy r) { var x = Life.at(L.m, t); return !(x.instr && (!Life.find(x.srcs(), L.sym).no || !L.sets(t)) && Pick.holds(x.srcs(), t, r)); }
    public static bool closes(Life L, long t, Sy r) { var x = Life.at(L.m, t); return !(x.instr && Pick.holds(x.dsts(), t, r) && !Life.find(x.dsts(), L.sym).no); }

    sealed class Group { public long id, lo, hi, start, end; public int gain, cost; public int worth => unchecked(gain - cost); }
    public Cover(Life L, Region R, long s, long e) {
        m = L.m; this.L = L; this.R = R; this.s = s; this.e = e; speed = m.T(0xdd08) != 0; whole = m.T(0xdcf4) != 0; W = R.life; foreach (var r in W) { of[r[0]] = r; for (long b = block(r[0]) + 1; b <= block(r[1]); b++) of[head(b)] = r; }
        mine = [.. R.defs, .. R.uses]; long f = m.u32(R.p + 0x24); foreach (long t in L.seen.SkipWhile(t => t != f).Where(t => t <= e)) { seen.Add(t); if (!mine.Contains(t)) continue; of[t] = W.First(w => t <= w[1]); if (!at.TryGetValue(block(t), out var B)) at[block(t)] = B = []; B.Add(t); total++; }
    }
    public (Sy r, List<Piece> parts) best(long S) {
        var win = (r: m.sy(0), parts: new List<Piece>()); int most = int.MinValue; foreach (long id in Pick.order(L.sym).Where(r => m.has(S, r))) {
            var r = NColMdPerFuncInit.register(m, id); var G = new Groups(this, r); var g = G.best(); if (g is null || g.worth <= most) continue; most = g.worth; win = (r, G.pieces(g)); if (total > 1000) break;
        }
        return win;
    }
    /// <summary>the groups for one register</summary>
    sealed class Groups {
        readonly Cover c; readonly Mem m; readonly Sy r; readonly List<long[]> free = []; readonly Dictionary<long, long> into = [], outof = [], start = [], stop = []; readonly HashSet<long> visit = [], late = []; readonly List<Group> all = []; readonly HashSet<long> left;
        static long g(Dictionary<long, long> d, long k) => d.TryGetValue(k, out long v) ? v : 0; long[]? stretch(long t) => free.FirstOrDefault(w => w[0] <= t && t <= w[1]);
        public Groups(Cover c, Sy r) {
            this.c = c; m = c.m; this.r = r; left = [.. c.mine]; for (long q = m.u32(m.T(0xf658) + r.id * 4); q != 0; q = m.u32(q)) free.Add([m.u32(q + 8), m.u32(q + 0xc)]); long id = 1;
            foreach (long t in c.seen) {
                if (!left.Contains(t) || stretch(t) is not { } z) continue; if (z[0] == t && !opens(c.L, t, r) || z[1] == t && !closes(c.L, t, r)) continue;
                grow(t, z, id++); if (c.total > 1000) break;
            }
        }
        /// <summary>where a piece that begins in block b ends, and whether the value goes on into the next blocks</summary>
        (long end, bool on) end(long b, long t, long[] z) { long last = c.tail(b), stop = c.of[t][1]; bool on = last <= stop; long e = Math.Min(last, stop); if (z[1] > e) return (e, on); if (!closes(c.L, z[1], r)) return (z[1] - 1, false); e = z[1]; return (e, on && e == last && !(Life.at(m, e) is var x && x.instr && Pick.holds(x.dsts(), e, r))); }
        long mark(long b, long id) { long next = b + 1; foreach (var w in Life.bl(m, b).to()) { long q = w.to.id, f = c.head(q); if (c.s <= f && f <= c.e && c.of.ContainsKey(f) && g(into, q) != id && stretch(f) is not null) { next = Math.Min(next, q); visit.Add(q); } } return next; }
        /// <summary>NColMergeClusters 10188ac0</summary>
        void join(Group a, long id) { var b = all.First(x => x.id == id); all.Remove(b); a.gain += b.gain; a.cost += b.cost; foreach (var d in new[] { into, outof }) foreach (long k in d.Keys.ToList()) if (d[k] == id && b.lo <= k && k <= b.hi) d[k] = a.id; a.lo = Math.Min(a.lo, b.lo); a.hi = Math.Max(a.hi, b.hi); }
        void grow(long t, long[] z, long id) {
            long b = c.block(t), a = t; int cost = 0; if (!c.L.sets(t)) { a = Math.Max(c.head(b), c.of[t][0]); cost = c.price(t); if (a <= z[0]) a = Cover.opens(c.L, z[0], r) ? z[0] : z[0] + 1; } if (a == c.head(b)) into[b] = id;
            var (e, on) = end(b, t, z); int cover(long k) { var H = c.at.TryGetValue(k, out var B) ? B.Where(x => a <= x && x <= e).ToList() : []; left.ExceptWith(H); return H.Count; }
            var G = new Group { id = id, lo = b, hi = b, start = a, end = e, gain = unchecked(cover(b) * c.price(t)), cost = cost }; all.Insert(0, G); if (!(on && c.whole)) { if (g(into, b) == id) stop[b] = e; return; }
            outof[b] = id; start[b] = a; late.Remove(b); long b0 = c.block(c.s), b1 = c.block(c.e), next = mark(b, id); while (next <= b1) {
                b = next; next = b + 1; if (!visit.Remove(b)) continue; if (g(into, b) is var o && o != 0 && o != id) { m.hit("two groups become one"); join(G, o); continue; }
                long f = c.head(b); (e, on) = end(b, f, stretch(f)!); var here = c.at.TryGetValue(b, out var B) ? B : []; if (!on && (here.Count == 0 || e < here[0])) continue;
                int k = 0, other = 0; bool wait = false; foreach (var w in Life.bl(m, b).from()) { long p = w.from.id; if (p < b0 || b1 < p) k++; else if (g(outof, p) == id) wait |= late.Contains(p); else if (g(outof, p) == 0) { if (p < b || stretch(c.tail(p)) is null) k++; } else other++; }
                if (k > 0 || other > 0 && wait) { if (wait) { m.hit("a block behind one that only waits is left out"); continue; } if (here.Count == 0) { var l = Life.bl(m, b).loop; if (!l.no && !Enumerable.Range((int)l.head.id, (int)(l.tail.id - l.head.id + 1)).Any(x => c.at.ContainsKey(x))) continue; wait = true; } k += other; }
                else if (other > 0) { foreach (var w in Life.bl(m, b).from()) { long p = w.from.id; if (b0 <= p && p <= b1 && g(outof, p) is var q && q != 0 && q != id) join(G, q); } } else if (wait && here.Count > 0) wait = false;
                into[b] = id; G.lo = Math.Min(G.lo, b); G.hi = Math.Max(G.hi, b); if (cover(b) is var n && n > 0) { G.gain = unchecked(G.gain + n * c.price(e)); G.cost = unchecked(G.cost + k * c.price(e)); }
                if (on) { outof[b] = id; if (wait) late.Add(b); else late.Remove(b); start.TryAdd(b, 0); next = Math.Min(next, mark(b, id)); } else stop[b] = e;
            }
        }
        public Group? best() { Group? w = null; foreach (var x in all) if (w is null || x.worth > w.worth) w = x; return w; }
        /// <summary>NColCopyClusterToRangesArray 1018d6a0</summary>
        public List<Piece> pieces(Group G) {
            long i = G.id; if (G.lo == G.hi && !(g(into, G.lo) == i && g(outof, G.lo) == i)) return [new(G.start, G.end, g(outof, G.lo) != i)]; var P = new List<Piece>(); for (long b = G.lo; b <= G.hi; b++) {
                bool x = g(into, b) == i, y = g(outof, b) == i; long a = c.head(b); if (x && !y) P.Add(new(a, g(stop, b), true)); else if (x) { if (g(stop, b) is var z && z != 0) { P.Add(new(a, z, true)); a = start[b]; } P.Add(new(a, c.tail(b), false)); } else if (y) P.Add(new(start[b], c.tail(b), false));
            }
            return P;
        }
    }
    /// <summary>NColFillInRangesAppears 100c8980: the first and last appearance in every stretch and their number, twice as much for every loop around them</summary>
    public static List<Piece> fill(Mem m, List<long> seen, List<Piece> P) => [.. P.Select(p => { var H = seen.Where(t => p.from <= t && t <= p.to).ToList(); return p with { first = H.FirstOrDefault(), last = H.LastOrDefault(), count = H.Sum(t => (long)weight(m, t, 1)) }; })];
    public List<Piece> fill(List<Piece> P) => fill(m, [.. L.seen.SkipWhile(t => t != m.u32(R.p + 0x24))], P);
    public static IEnumerable<string> check(Mem a, Mem b, int at) {
        string row(Mem m) => m.answer == 0 ? "no register" : $"{m.sy(m.answer).id:x}: " + string.Join(" ", Piece.read(m, 0xf668, m.u32(a.arg[at])).Select(p => $"{p.from}-{p.to}{(p.ends ? "e" : "")}[{p.first} {p.last} {p.count}]")); if (row(a) != row(b)) yield return $"cover: model {row(a)}, real {row(b)}";
    }
}
public static class NColBestCoverage {
    public static IEnumerable<string> check(Mem a, Mem b) => Cover.check(a, b, 5);
    public static void run(Mem m) { var c = new Cover(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[3], m.arg[4]); var (r, P) = c.best(m.arg[2]); m.answer = r.p; m.w32(m.arg[5], P.Count); Piece.write(m, 0xf668, c.fill(P)); }
}
