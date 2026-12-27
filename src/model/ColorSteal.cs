using System;
using System.Collections.Generic;
using System.Linq;
using Zone = model.NColBlockInfo.Zone;
namespace model;

/// <summary>No register is free for a region: a finished value that has a gap there gives its register away for a while (ch16b 16.112 to 16.121)</summary>
public static class Steal {
    static long block(Mem m, long t) => Life.block(m, t); static long depth(Mem m, long t) => m.u32(m.T(0xf670) + t * 4); static Zone zone(Mem m, long b) => new(m, m.u32(Life.bl(m, b).p + 0xb4)); static bool on(long[] w, long t) => w[0] <= t && t <= w[1];
    static bool bit(Mem m, long b, long f, long n) => m.u32(m.u32(m.u32(Life.bl(m, b).p + f)) + (n >> 5) * 4) is var w && (w >> (int)(n & 31) & 1) != 0;
    /// <summary>NColBlPostDominatesBl 100720b0: does every way from b to the end lead through a?</summary>
    static bool after(Mem m, long a, long b) => bit(m, b, 0xa0, a);
    static bool above(Mem m, long a, long b) => bit(m, b, 0x9c, a);
    /// <summary>NColDesiredReg 100c6680: the register of the wanted size that shares bytes with r and may be used</summary>
    public static Sy desired(Sy r, long size, long S) { for (var s = r.@base; !s.no; s = s.part) if ((r.m.u16(s.p) & 0xfff) == size && (s == r || Grg.over(s, r)) && r.m.has(S, s.id)) return s; return r.m.sy(0); }
    /// <summary>the number of the last block of a loop; when blocks of it stand behind its last one, the walk goes on as long as the next block belongs to the loop or to one AROUND it (LgIsParentLoop 1004ab50 is asked with the loop first), not into loops inside</summary>
    static long end(Lp l) { var e = l.tail; if ((l.fl & 1) != 0) for (var n = e.next; !n.no; n = n.next) { var q = l; while (!q.no && q != n.loop) q = q.parent; if (q.no) break; e = n; } return e.id; }

    /// <summary>NColSearchForRegionWithGap 10071950 (16.112): the finished region in whose gap a .. b fits and that costs least: 0 when its value can be calculated again, else the stores that become necessary. A gap around the whole loop comes first, among equal ones the longest</summary>
    public static (Region? R, Life L, long lo, long hi) search(Mem m, long a, long b, long size, long S, Sy v) {
        var may = m.members(S).SelectMany(r => Free.parts(m.sy(m.T(0x113f4) + r * 100)).Select(s => s.id)).ToHashSet(); long ba = block(m, a), bb = block(m, b), zl = 0, zh = 0; if (zone(m, ba) is var z && !z.no && !NColBlockInfo.alone(z)) { zl = Cover.head(m, z.first.id); zh = Cover.tail(m, z.last.id); }
        Region? best = null; var from = Life.of(m, 0L); long least = 0x7fffffff, blo = 0, bhi = 0; foreach (var V in Life.all(m)) {
            if ((V.fl & 1) != 0) continue; foreach (long c in NColBuildInfo.chain(m, V.p + 8).ToList()) {
                var R = new Region(m, c); var r = R.register; if (r.no || !may.Contains(r.id) || (V.fl & 0x100) == 0 && !(R.from < a && b < R.to)) continue; var W = R.life; int k = W.FindIndex(w => w[0] <= a && b <= w[1]); if (k < 0 || R.defs.Concat(R.uses).Any(t => a <= t && t <= b)) continue;
                bool read(long t) { var x = Life.at(m, t); return x.instr && x.srcs().Any(o => o.kind == 1 ? !o.phys.no && Free.over(o.phys, r) : o.kind == 0xa && m.has(m.u32(o.p + 0x24), r.@base.id)); } if (ba == bb && Enumerable.Range((int)a, (int)(b - a + 1)).Any(t => read(t))) continue;
                long llo = 0, lhi = 0xffffffff; if ((m.u16(r.p) & 0xfff) < size) {              // the wider register needs the rest of its bytes free as well
                    var w = desired(r, size, S); bool ok = true; foreach (var q in Free.parts(w)) if (q != r && !Grg.over(q, r)) { long f = Free.first(q, a, b); if (f == 0 || a < m.u32(f + 8) || m.u32(f + 0xc) < b) { ok = false; break; } llo = Math.Max(llo, m.u32(f + 8)); lhi = Math.Min(lhi, m.u32(f + 0xc)); } if (!ok) continue; m.hit("a gap for a wider value");
                }
                var seen = V.seen; long left = seen.LastOrDefault(t => t <= a), right = seen.FirstOrDefault(t => t > a), lo = left != 0 ? left + 1 : R.from, hi = right != 0 ? right - 1 : R.to; for (var l = Life.bl(m, block(m, lo)).loop; !l.no;) { long q = Cover.tail(m, end(l)) + 1; if (q >= a) break; lo = q; l = Life.bl(m, block(m, q)).loop; }
                lo = Math.Max(lo, llo); hi = Math.Min(hi, lhi); for (int i = k; W[i][1] < hi; i++) if (i + 1 == W.Count || W[i][1] + 1 != W[i + 1][0]) { hi = W[i][1]; break; } for (int i = k; lo < W[i][0]; i--) if (i == 0 || W[i][0] - 1 != W[i - 1][1]) { lo = W[i][0]; break; }
                var D = V.defs; long cost = 1; if ((V.fl & 8) == 0 && D is [var d]) { var x = Life.at(m, d); if (!x.srcs().Any(o => o.kind is 1 or 2 or 6)) cost = -1; else if (Fold.again(V, d) && !x.srcs().Any(o => o.kind == 1 && (o.sym.@base == v || m.u32(Life.of(o).p + 8) == 0)) && Again.can(V, Fetch.before(m, hi), d)) cost = 0; }
                if (cost == 1) {
                    cost = 0; for (int i = 0; i < D.Count; i++) { long t = D[i]; if (m.has(m.u32(V.p + 0x20), t) || !Again.leads(m, t, a) || D.Skip(i + 1).TakeWhile(u => u <= a).Any(u => block(m, u) == block(m, t) || after(m, block(m, u), block(m, t)))) continue; cost += 1L << (int)(m.u32(m.T(0xf674) + t * 4) & 0x1f); }
                }
                bool wide = lo < zl && zh < hi, was = zh < bhi && blo < zl; if (wide == was ? cost < least || cost == least && hi - lo > bhi - blo : wide) { (best, from, least, blo, bhi) = (R, V, cost, lo, hi); }
            }
        }
        return (best, from, blo, bhi);
    }

    /// <summary>NColAdjustWindow 100c6a40 (16.113): how far does the gap reach around a .. b without a way that enters or leaves it on its own?</summary>
    public static (long a, long b) window(Mem m, long a, long b, long lo, long hi) {
        long bl = block(m, lo), bh = block(m, hi); var z = zone(m, block(m, a)); while (!z.no && !NColBlockInfo.alone(z)) { if (z.first.id <= bl || bh <= z.last.id) break; a = Cover.head(m, z.first.id) - 1; b = Cover.tail(m, z.last.id) + 1; z = z.outer; m.hit("the window reaches around a loop"); }
        bool back(long q) => Life.bl(m, q).to().Any(w => w.to.id <= q); long c = block(m, b), d = block(m, a); while (c < bh) {
            if (Life.bl(m, c).to().Any(w => w.to.from().Skip(1).Any()) || back(c)) break; z = zone(m, c); if (!z.no && !after(m, z.last.id, c)) break; long n = c + 1; for (; n <= bh; n++) { if (zone(m, n).p != z.p) continue; if (!after(m, n, c)) { if (back(n)) { n = bh + 1; break; } } else if (above(m, c, n)) break; } if (n > bh) break; c = n;
        }
        while (d > bl) { if (Life.bl(m, d).from().Any(w => w.from.to().Skip(1).Any())) break; long n = d - 1; while (n >= bl && !(above(m, n, d) && after(m, d, n))) n--; if (n < bl) break; d = n; }
        return (d == bl ? lo : Cover.head(m, d), c == bh ? hi : Cover.tail(m, c));
    }

    /// <summary>NColDefReachesPoint 100ca0d0 with NColSetKillPoints 100ca260 (16.120): does the value of definition d still stand in the lifetime at t?</summary>
    static bool holds(Life V, long d, long t) {
        var m = V.m; var D = V.defs; var W = V.life; long lo = block(m, W[0][0]), hi = block(m, W[^1][1]), x = block(m, d), y = block(m, t); long first(long b) => D.FirstOrDefault(u => block(m, u) == b); long last(long b) => D.LastOrDefault(u => block(m, u) == b);
        if (x == y) { if (d < t) { if (d == last(x)) return true; if (last(x) < t) return false; return t <= D[D.IndexOf(d) + 1]; } if (first(y) < t) return false; }
        if (d != last(x) || first(y) != 0 && first(y) < t) return false; HashSet<long> goes = [x], comes = []; for (bool more = true; more;) { more = false; for (long b = lo; b <= hi; b++) if (!comes.Contains(b) && Life.bl(m, b).from().Any(w => lo <= w.from.id && w.from.id <= hi && goes.Contains(w.from.id))) { comes.Add(b); if (first(b) == 0 && goes.Add(b)) more = true; } } return comes.Contains(y);
    }
    /// <summary>NColPhysregLoadInterf 100ca2d0: does a register that definition d reads belong to L itself between the end of its own value and the place of the load?</summary>
    static bool clash(Life L, long t, long d) {
        var m = L.m; foreach (var o in Life.at(m, d).srcs().Where(o => o.kind == 1)) { var (R, q) = Again.prior(Life.of(o), t); if (R is null || R.register.no) continue; bool within(long u) => q <= u && u <= t; if (NColBuildInfo.chain(m, L.p + 8).Select(c => new Region(m, c)).Any(Q => !Q.register.no && Free.over(Q.register, R.register) && Q.life.Any(w => within(w[0]) || within(w[1])))) return true; } return false;
    }
    /// <summary>NColExtraLoad 100c9bc0 (16.119): the victim gets its value back at t, by the same calculation again when that is possible, else from memory: then the definitions that reach the place are stored</summary>
    public static void load(Life V, Region R, long t, long b, Life L) {
        var m = V.m; long fl = 0; Tu at(long u) => Life.at(m, u); if (at(t).kind == 0x1a) { for (; !at(t).instr; t--) if (at(t).kind == 0x19) { fl = 8; break; } } else for (; !at(t).instr; t++) if (at(t).kind == 0x19) { fl = 2; break; }
        var f = Reader.load(R, t, 0, b, fl); var D = V.defs; if ((V.fl & 8) == 0) {
            bool whole = (int)(m.u32(V.sym.p) >> 12 & 0x1f) is 1 or 2 or 3 or 4 or 6 or 7; long d = 0; bool free(long u) => Life.find(at(u).srcs(), L.sym).no && !clash(L, t, u) && !Again.open(m, u, whole);
            if (D.Count == 1) { if (Fold.again(V, 0) && free(D[0]) && Again.can(V, f, D[0])) d = D[0]; } else { long u = Again.only(V, f, out var G); if (G.Count > 0) u = G[0]; else u = 0; if (u != 0 && free(u) && Fold.again(V, u) && G.All(g => Again.can(V, f, g))) d = u; if (d != 0 && G.Count > 1) m.hit("several equal definitions are repeated as one"); }
            if (d != 0) {
                m.hit("the victim calculates its value again"); m.w32(f.p + 0x1c, f.fl | 4); m.w32(f.p + 0x18, d); R.fl |= 2; V.fl |= 2; Reader.components(V, f, d); var c = new Expr(m).clone(at(d)); m.w32(f.p + 8, c.p); if (c.dst.kind == 2) register(c.dst); return;
            }
        }
        if ((f.fl & 2) != 0) t--; long S = m.u32(V.p + 0x20); foreach (long d in D) if (!m.has(S, d) && Again.leads(m, d, t) && holds(V, d, t)) { m.hit("the victim is stored"); m.put(S, d); }
    }
    /// <summary>Tuple::ChangeToReg 10197300</summary>
    public static void register(Tu o) { o.m.w8(o.p + 0xc, 1); o.op = 0x4fb; o.m.w32(o.p + 0x28, 0); }
    /// <summary>NColLoadPoint 100c99d0: the first instruction from p on that uses the value, or a place where a load has to stand anyway</summary>
    public static long point(Mem m, long p, long e, Sy v) { for (; ; p++) { var x = Life.at(m, p); if (x.kind is 0x19 or 0x11 or 0x13 || e <= p || x.instr && (!Life.find(x.srcs(), v).no || !Life.find(x.dsts(), v).no)) return p; } }
    /// <summary>NColInsertTupRegion 100c9b70</summary>
    static void enter(List<long[]> W, long a, long b) { int i = W.FindIndex(w => b < w[0]); W.Insert(i < 0 ? W.Count : i, [a, b]); }
    /// <summary>NColAddTransferLoads 100c70b0: a way leads from the block of t out of the window; behind it the victim needs its register again</summary>
    static void leave(Life V, Region R, long t, Life L, long from, long to) {
        var m = V.m; foreach (var w in Life.bl(m, block(m, t)).to().ToList()) {
            long n = w.to.id; if (from <= n && n <= to) continue; long f = Cover.head(m, n); var W = R.life; var z = W.Find(w => on(w, f)); if (z is null) continue; m.hit("the victim is loaded behind a way out of the window"); long e = z[1], q = point(m, f + 1, e, V.sym); if (z[0] < f) { z[1] = f - 1; enter(W, q, e); } else z[0] = q; R.life = W; load(V, R, q, n, L);
        }
    }
    /// <summary>NColSubtractWindowFromRegion 100c6e50 (16.114): the victim loses the window and is loaded again behind it</summary>
    public static long less(Life V, Region R, Life L, long a, long b) {
        var m = V.m; long p = b + 1; var x = Life.at(m, b); if (x.kind is 0x11 or 0x13) { if (!Life.find(x.srcs(), L.sym).no || !Life.find(x.dsts(), L.sym).no) p = 0; else p = b--; }
        var N = new List<long[]>(); foreach (var w in R.life) { if (w[1] < a || w[0] > b) { N.Add(w); continue; } if (w[0] < a) N.Add([w[0], a - 1]); if (b < w[1]) N.Add([b + 1, w[1]]); } R.life = N;
        long at = R.p + 0x20; for (long c = m.u32(at); c != 0; c = m.u32(c)) { var f = new Fetch(m, c); long t = f.at; if (f.way) t = block(m, b) == f.to || after(m, block(m, b), f.to) ? f.door : 0; if (t != 0 && a <= t && t <= b) { m.hit("a load of the victim lies in the window"); Reader.clear(f); m.w32(at, m.u32(c)); } else at = c; }
        long y = block(m, b); if (p == 0) leave(V, R, b, L, 0, 0); else if (R.on(p)) load(V, R, p, y, L); long s = block(m, a); for (long q = s; q < y; q++) leave(V, R, Cover.head(m, q), L, s, y); return b;
    }
    /// <summary>NColAddWindowToRegAvail 100c6d40</summary>
    static void open(Sy r, long a, long b) {
        var m = r.m; foreach (var s in Free.parts(r).ToList()) {
            long c = m.u32(m.T(0xf65c) + (block(m, a) * 0x16c + s.id) * 4); var F = Free.list(m, s.id); int i = NColBuildInfo.chain(m, m.T(0xf658) + s.id * 4).TakeWhile(q => q != c).Count(); if (F[i][1] == a) F[i][1] = b; else { i++; while (i < F.Count && F[i][0] < b) i++; F.Insert(i, [a, b]); } Free.write(m, s.id, F);
        }
    }
    /// <summary>NColTryToImproveAllocation 100c6940 (16.79): the register of the victim for the window a .. b, 0 when there is none. Not by force: only when the window reaches a place of another loop depth and has a use in it. The stretches of the region that lie in the window are in the table at T+0xf668</summary>
    public static Sy improve(Life L, Region R, long S, long a, long b, bool force, out long count) {
        var m = L.m; count = 0; var none = m.sy(0); if (m.T(0xdcf4) == 0) return none; long size = L.sym.size; var (W, V, lo, hi) = search(m, a, b, size, S, L.sym); if (W is null) return none; long was = b; (a, b) = window(m, a, b, lo, hi); if (!force && (depth(m, b) == depth(m, was) || !(R.uses.FirstOrDefault(u => a <= u) is var u && u != 0 && u <= b))) return none;
        m.hit(force ? "a finished value gives its register away" : "a longer cover from a finished value"); b = less(V, W, L, a, b); var r = W.register; open(r, a, b); var P = R.life.Where(w => w[0] <= b && a <= w[1]).Select(w => new Piece(Math.Max(a, w[0]), Math.Min(b, w[1]), false)).ToList(); P = Cover.fill(m, L.seen, P); Piece.write(m, 0xf668, P); count = P.Count; return (m.u16(r.p) & 0xfff) == size ? r : desired(r, size, S);
    }

    /// <summary>NColLiveOutInRegion 100c98f0: does the region still hold the value at the end of block b?</summary>
    static bool goes(Region R, long b, Sy r) { var m = R.m; long z = Cover.tail(m, b); var w = R.life.Find(w => on(w, z)); if (w is null) return false; var x = Life.at(m, z); return !(w[1] <= z && !r.no && x.instr && Pick.holds(x.dsts(), z, r)); }
    /// <summary>NColRepositionLoad 100c9a40: the load at the end of a loop can stand in front of the jump back</summary>
    static bool early(Region R, Life L, Sy r, long z, long from, long b, long next) {
        var m = L.m; var x = Life.at(m, z); if (x.kind != 0x11 || m.u32(x.p + 0x3c) == 0 && x.op != 0x54d && (x.op is < 0x5bc or > 0x71c || x.op is 0x627 or 0x63f or 0x6ae or 0x6af) || Life.at(m, Cover.head(m, b) + 1).kind != 0x1a || Free.first(r, z, z) == 0) return false;
        bool held(long q) { for (; q != 0; q = m.u32(q)) if (new Region(m, q).on(z)) return true; return false; } if (held(m.u32(L.p + 8)) || held(next) || Pick.holds(x.srcs(), z, r)) return false; m.hit("a load moves in front of the jump back"); var W = R.life; enter(W, z, z); R.life = W; Reader.load(R, z, 0, from, 0x10); L.fl |= 0x100; return true;
    }
    /// <summary>NColBuildRegionLoads 100c96a0 (16.78): where does the region need a load? At its start, at the start of a block when it is alive at the end of none of the blocks in front, else on the ways from those where it is not</summary>
    public static bool loads(Life L, Region R, Sy r, long next) {
        var m = L.m; var own = new HashSet<long>(); bool made = false; for (int k = 0; k < R.life.Count; k++) {
            var w = R.life[k]; long a = w[0], e = w[1], b0 = block(m, a); if (own.Contains(a)) continue; bool sets = L.sets(a); for (long b = b0; b <= block(m, e); b++) {
                if (b == b0) { if (sets) continue; if (Life.at(m, a).kind != 0x19) { long p = point(m, a, e, L.sym); Reader.load(R, p, 0, b, 0); var W = R.life; W[k][0] = p; R.life = W; made = true; continue; } }
                var P = Life.bl(m, b).from().Select(w => w.from.id).ToList(); int alive = P.Count(p => goes(R, p, r)); if (alive == 0) { Reader.load(R, Cover.head(m, b), 0, b, 8); made = true; continue; } if (alive == P.Count) continue;
                foreach (long p in P) { if (goes(R, p, r)) continue; made = true; long z = Cover.tail(m, p); if (p >= b && !r.no && early(R, L, r, z, p, b, next)) { own.Add(z); if (z < a) k++; } else Reader.load(R, z, p, b, 1); }
            }
        }
        return made;
    }
    /// <summary>NColDetermineStores 10189e50 (16.80): which definitions have to be stored for the loads of the finished regions?</summary>
    public static void stores(Life L) {
        var m = L.m; long S = m.u32(L.p + 0x20); var D = L.defs; var W = L.life; long lo = block(m, W[0][0]), hi = block(m, W[^1][1]); var F = NColBuildInfo.chain(m, L.p + 8).SelectMany(c => new Region(m, c).loads).Where(f => (f.fl & 4) == 0).ToList();
        if (lo == hi) { foreach (var f in F) if (D.Count > 0) m.put(S, D.Skip(1).LastOrDefault(d => d < f.at) is var d && d != 0 ? d : D[0]); return; } if (m.T(0xdcf4) == 0) { foreach (long d in D) m.put(S, d); return; }
        long first(long b) => D.FirstOrDefault(u => block(m, u) == b); long last(long b) => D.LastOrDefault(u => block(m, u) == b); HashSet<long> need = [], go = []; foreach (var f in F) { long b = block(m, f.at), t = f.at + ((f.fl & 1) != 0 ? 1 : (f.fl & 2) != 0 ? -1 : 0); if (first(b) == 0 || t <= first(b)) need.Add(b); else m.put(S, D.Last(d => d < t)); }
        for (bool more = true; more;) { more = false; for (long b = hi; b >= lo; b--) if (!go.Contains(b) && Life.bl(m, b).to().Any(w => lo <= w.to.id && w.to.id <= hi && need.Contains(w.to.id))) { go.Add(b); if (first(b) == 0 && need.Add(b)) more = true; } }
        foreach (long b in go) if (last(b) is var d && d != 0) m.put(S, d);
    }
    /// <summary>NColRestoreExtraPhysAvail 10069f20 (16.108): what is left of a lent stretch becomes a gap again</summary>
    public static void back(Mem m) {
        for (long p = m.T(0xf6dc); p != 0; p = m.u32(p)) {
            var r = m.sy(m.u32(p + 8)); long n = m.u32(p + 4), u = m.u32(n + 8), v = m.u32(n + 0xc); var F = Free.list(m, r.id); int i = F.FindIndex(w => w[0] <= v && u <= w[1]); if (i < 0) continue; if (u < F[i][0]) { m.hit("a lent register: the front is used"); F[i][0] = v; } else if (F[i][1] < v) { m.hit("a lent register: the end is used"); F[i][1] = u; } else { F.Insert(i + 1, [v, F[i][1]]); F[i][1] = u; } Free.write(m, r.id, F);
        }
        m.w32(m.tls + 0xf6dc, 0);
    }
    public static IEnumerable<string> all(Mem a, Mem b) => Life.compare(a, b).Concat(NColBuildInfo.stretches(a, b)).Concat(Free.sums(a, b));
}
public static class NColSearchForRegionWithGap {
    public static IEnumerable<string> check(Mem a, Mem b) { string T(Mem m) => m.answer == 0 ? "none" : $"region of {new Life(m, m.u32(a.arg[4])).no} {new Region(m, m.answer).register.id:x} window {m.u32(a.arg[5])}-{m.u32(a.arg[6])}"; if (T(a) != T(b)) yield return $"model {T(a)}, real {T(b)}"; }
    public static void run(Mem m) { var (R, L, lo, hi) = Steal.search(m, m.arg[0], m.arg[1], m.arg[2], m.arg[3], m.sy(m.arg[7])); m.answer = R is null ? 0 : R.p; if (R is null) return; m.w32(m.arg[4], L.p); m.w32(m.arg[5], lo); m.w32(m.arg[6], hi); }
}
public static class NColAdjustWindow {
    public static IEnumerable<string> check(Mem a, Mem b) { string T(Mem m) => $"{m.u32(a.arg[0])}-{m.u32(a.arg[1])}"; if (T(a) != T(b)) yield return $"model {T(a)}, real {T(b)}"; }
    public static void run(Mem m) { var (a, b) = Steal.window(m, m.u32(m.arg[0]), m.u32(m.arg[1]), m.arg[2], m.arg[3]); m.w32(m.arg[0], a); m.w32(m.arg[1], b); }
}
public static class NColSubtractWindowFromRegion { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => m.w32(m.arg[4], Steal.less(new(m, m.arg[0]), new(m, m.arg[1]), new(m, m.arg[2]), m.arg[3], m.u32(m.arg[4]))); }
public static class NColExtraLoad { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Steal.load(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[2], m.arg[3], new(m, m.arg[4])); }
public static class NColTryToImproveAllocation {
    public static IEnumerable<string> check(Mem a, Mem b) { string T(Mem m) => m.answer == 0 ? "none" : $"{m.sy(m.answer).id:x} " + string.Join(" ", Piece.read(m, 0xf668, m.u32(a.arg[5]))); if (T(a) != T(b)) yield return $"register: model {T(a)}, real {T(b)}"; foreach (string s in Steal.all(a, b)) yield return s; }
    public static void run(Mem m) { m.answer = Steal.improve(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[2], m.arg[3], m.arg[4], m.arg[6] != 0, out long n).p; if (m.answer != 0) m.w32(m.arg[5], n); }
}
public static class NColBuildRegionLoads {
    public static IEnumerable<string> check(Mem a, Mem b) { string T(Mem m) => $"{m.answer} {new Region(m, a.arg[1]).text()}"; if (T(a) != T(b)) yield return $"region: model {T(a)}, real {T(b)}"; foreach (string s in Life.compare(a, b)) yield return s; }
    public static void run(Mem m) => m.answer = Steal.loads(new(m, m.arg[0]), new(m, m.arg[1]), m.sy(m.arg[2]), m.arg[3]) ? 1 : 0;
}
public static class NColDetermineStores { public static IEnumerable<string> check(Mem a, Mem b) => Life.compare(a, b); public static void run(Mem m) => Steal.stores(new(m, m.arg[0])); }
public static class NColRestoreExtraPhysAvail { public static IEnumerable<string> check(Mem a, Mem b) => Steal.all(a, b); public static void run(Mem m) => Steal.back(m); }
