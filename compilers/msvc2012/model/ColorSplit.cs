using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>What happens to a region that gets a register only for a part of itself (ch16b 16.111, 16.116, 16.117)</summary>
public static class Split {
    /// <summary>a block in the table at T+0xf68c: the first and the last place where the value is cut in it; does the stretch cover its start and its end; does the value come in and go out alive; is it made in it, needed in it</summary>
    sealed class Row { public long first, last; public bool start, end, comes, goes, made, needed; }
    static long block(Mem m, long t) => Life.block(m, t); static long depth(Mem m, long t) => m.u32(m.T(0xf670) + t * 4); static bool one(Piece p, Mem m) => block(m, p.from) == block(m, p.to) && Life.at(m, p.from).instr;
    /// <summary>NColMinimizeRangeLiveness 100c7f00 (16.117): where does the value have to live between the stretches?</summary>
    static (int best, Func<long, Row> row) lives(Life L, List<Piece> A) {
        var m = L.m; var T = new Dictionary<long, Row>(); Row e(long b) => T.TryGetValue(b, out var q) ? q : T[b] = new(); int best = 0; long most = 0, lo = A[0].from, hi = A[^1].to; bool speed = m.T(0xdcf4) != 0;
        for (int i = 0; i < A.Count; i++) {
            var (a, z, ends, _, _, count) = A[i]; if (count > most) { best = i; most = count; } long x = block(m, a), y = block(m, z); if (Cover.head(m, x) < a) { var q = e(x); if (q.first == 0) q.first = a - 1; q.last = a - 1; } if (z < Cover.tail(m, y)) { var q = e(y); if (q.first == 0) q.first = z + 1; q.last = z + 1; }
            for (long b = x + 1; b < y; b++) e(b).start = e(b).end = true; if (x != y) e(x).end = e(y).start = true; if (a == Cover.head(m, x)) e(x).start = true; if (z == Cover.tail(m, y) && !ends) e(y).end = true;
            if (!speed || !(ends || i + 1 == A.Count || z + 1 < A[i + 1].from)) continue; for (var l = Life.bl(m, y).loop; !l.no; l = l.parent) {      // a loop around whose end the value does not have to be carried
                long tail = Cover.tail(m, l.tail.id); if (tail == z) continue; long h = l.head.id, top = Cover.head(m, h); if (!e(h).start) break; bool good = true;
                for (int j = i; j >= 0; j--) if (A[j].first != 0) { if (A[j].last <= top) break; if (!one(A[j], m)) { good = false; break; } } if (!good) break; for (int k = i + 1; k < A.Count; k++) if (A[k].first != 0) { if (A[k].first <= tail) { good = false; break; } if (!one(A[k], m)) break; } if (!good) break;
                m.hit("a loop without a way for the value"); e(h).first = top; for (long b = h; b <= block(m, tail); b++) e(b).start = false;
            }
        }
        foreach (long t in L.defs) if (lo <= t && t <= hi) { var q = e(block(m, t)); if (q.last < t) { q.last = t; if (q.end) q.made = true; } if (q.first == 0 || t + 1 < q.first) q.first = t + 1; }
        foreach (long t in L.uses) if (lo <= t && t <= hi) { var q = e(block(m, t)); if (q.start && (q.first == 0 || t < q.first)) q.needed = true; if (q.end && q.last < t) q.made = true; }
        long b0 = block(m, lo), b1 = block(m, hi); IEnumerable<long> to(long b) => Life.bl(m, b).to().Select(w => w.to.id); IEnumerable<long> from(long b) => Life.bl(m, b).from().Select(w => w.from.id); long deep(long b) => m.u32(NColDoLiveness.record(m, b) + 0x28);
        for (bool more = true; more;) { more = false; for (long b = b1; b >= b0; b--) { var q = e(b); if (!q.goes && q.end && to(b).Any(x => e(x).needed)) { q.goes = true; if (q.start && !q.needed && q.first == 0) q.needed = more = true; } } }
        for (bool more = true; more;) {
            more = false; for (long b = b0; b <= b1; b++) {
                var q = e(b); if (deep(b) == 1 && !q.made && q.last == 0 && q.goes && b < b1 && deep(b + 1) == 0 && e(b + 1).needed) { long x = b; while (depth(m, Cover.head(m, b)) <= depth(m, Cover.head(m, x - 1))) x--; if (e(x).comes && e(x).needed) { q.made = true; m.hit("the last block of a loop hands the value on"); } }
                if (!q.comes && q.start && from(b).Any(x => e(x).made)) { q.comes = true; if (q.end && !q.made && q.first == 0) q.made = more = true; }
            }
        }
        for (long b = b0; b <= b1; b++) { var q = e(b); q.comes &= q.needed; q.goes &= q.made; } return (best, e);
    }
    /// <summary>NColRangesToMinTupleRegions 100c7bb0 with NColCheapRangesToMinTupleRegions 100c9200 (16.116): the smallest ranges that still connect all appearances. With `keep` the region holds on to its best stretch and to what is connected with other blocks; the rest goes</summary>
    public static List<long[]> ranges(Life L, List<Piece> A, bool keep) {
        var m = L.m; long s = A[0].from, z0 = A[^1].to; if (block(m, s) == block(m, z0) && (depth(m, s) == depth(m, s - 1) || depth(m, z0) == depth(m, z0 + 1))) { if (!keep) return [.. A.Where(p => p.count != 0).Select(p => new[] { p.first, p.last })]; var w = A.MaxBy(p => p.count); return w.count != 0 ? [[w.first, w.last]] : []; }
        var (best, e) = lives(L, A); var S = L.seen; int i = 0; var R = new List<long[]>(); for (int k = 0; k < A.Count; k++) {
            var (a, z, _, first, last, _) = A[k]; long end = block(m, z), b = block(m, a); while (true) {
                while (i < S.Count && S[i] < a) i++; long u = i < S.Count && S[i] <= z ? S[i] : 0, at = u, c = u == 0 ? 0 : block(m, u);
                for (long x = b; x <= end; x++) { var q = e(x); long p; if (q.comes) { p = Cover.head(m, x); if (a > p) continue; } else if (q.goes) { p = Cover.tail(m, x); if (p > z) break; } else continue; if (u == 0 || u > p) { at = p; c = x; } break; }
                if (at == 0) break; if (i < S.Count && S[i] == at) i++; long to = at;
                while (true) { for (; i < S.Count && S[i] <= z && block(m, S[i]) == c; i++) to = S[i]; long p = Cover.tail(m, c); if (z < p || !e(c).goes) break; to = p; if (!e(c + 1).comes || end <= c) break; to = Cover.head(m, ++c); }
                if (keep && k != best && first == at && last == to && block(m, at) == block(m, to) && (!e(c).goes || to != Cover.tail(m, c))) { m.hit("a single group goes back to the rest"); break; } R.Add([at, to]); a = to + 1; if (z < a) break; b = block(m, a);
            }
        }
        return R;
    }
    /// <summary>NColSubtractRangesFromTupRegions 100c8860: what is left of `old`</summary>
    static List<Piece> less(List<long[]> cut, List<long[]> old) { var R = new List<Piece>(); foreach (var w in old) { long a = w[0], z = w[1]; foreach (var x in cut) { if (x[1] < a || x[0] > z) continue; if (a < x[0]) R.Add(new(a, x[0] - 1, false)); a = x[1] + 1; if (a > z) break; } if (a <= z) R.Add(new(a, z, false)); } return R; }
    /// <summary>NColSeparateProcessedRegion 100c7a20: the region keeps the stretches in the table, what else has appearances becomes a region of its own in front of `next`</summary>
    public static long part(Life L, Region R, long next, long count) {
        var m = L.m; var N = ranges(L, Piece.read(m, 0xf668, count), true); var rest = Cover.fill(m, L.seen, less(N, R.life)); R.life = N; if (rest.Sum(p => p.count) == 0) return next; m.hit("the rest is a region of its own"); bool on(long t) => R.on(t);
        var Q = Region.fresh(m); Q.life = ranges(L, rest, false); Q.next = next; Q.defs = [.. R.defs.Where(t => !on(t))]; Q.uses = [.. R.uses.Where(t => !on(t))]; R.defs = [.. R.defs.Where(on)]; R.uses = [.. R.uses.Where(on)]; R.next = 0; foreach (var X in new[] { R, Q }) X.bounds(); return Q.p;
    }
    /// <summary>NColRangesCover 10190d90</summary>
    static bool all(Mem m, long a, long b, List<Piece> A, Region R) {
        int i = A.FindIndex(p => p.to >= a); if (i < 0 || A[i].from > a) return false; for (; i < A.Count && A[i].to < b; i++) { long e = A[i].to; if (e < Cover.tail(m, block(m, e)) ? !R.life.Any(w => w[1] == e) : A[i].ends) return false; } return i < A.Count && A[i].from <= b;
    }
    /// <summary>NColIsLousyCoverage 10190c70 with NColEstablishBounds 10190e50 (16.111): does the partial cover break inside the innermost loop? Then the two appearances for which another try is worth it</summary>
    public static (long a, long b)? poor(Region R, List<Piece> A, long first, long last) {
        var m = R.m; if (m.T(0xdcf4) == 0) return null; long deep = 0, at = 0; foreach (var p in A) if (p.count != 0 && depth(m, p.from) > deep) { deep = depth(m, p.from); at = p.from; } if (at == 0) return null; var l = Life.bl(m, block(m, at)).loop; if (l.no) return null;
        long a = Cover.head(m, l.head.id), b = Cover.tail(m, l.tail.id); if (first > a || b > last || all(m, a, b, A, R)) return null; var S = R.defs.Concat(R.uses).Order().ToList(); (long, long) keep = (0, 0); int i = 0;
        for (long q = block(m, a); q <= block(m, b); q++) { while (i < A.Count && A[i].to < Cover.head(m, q)) i++; if (i == A.Count) break; if (A[i].from > Cover.tail(m, q)) continue; var H = S.Where(t => block(m, t) == q).ToList(); if (H.Count == 0) continue; keep = (H[0], H[^1]); if (H[0] < A[i].from || A[i].to < H[^1]) return keep; }
        return keep;
    }
}

public static class NColSeparateProcessedRegion {
    public static IEnumerable<string> check(Mem a, Mem b) {
        string T(Mem m, long p) => p == a.arg[2] ? "no rest" : new Region(m, p).text(); if (T(a, a.arg[1]) is var x && T(b, a.arg[1]) is var y && x != y) yield return $"region: model {x}, real {y}"; if (T(a, a.answer) is var u && T(b, b.answer) is var v && u != v) yield return $"rest: model {u}, real {v}";
    }
    public static void run(Mem m) => m.answer = Split.part(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[2], m.arg[3]);
}
public static class NColIsLousyCoverage {
    public static IEnumerable<string> check(Mem a, Mem b) { string T(Mem m) => m.answer == 0 ? "good" : $"{m.u32(a.arg[2])}-{m.u32(a.arg[3])}"; if (T(a) != T(b)) yield return $"model {T(a)}, real {T(b)}"; }
    public static void run(Mem m) { var x = Split.poor(new(m, m.arg[0]), Piece.read(m, 0xf668, m.arg[1]), m.arg[4], m.arg[5]); m.answer = x is null ? 0 : 1; if (x is var (a, b)) { m.w32(m.arg[2], a); m.w32(m.arg[3], b); } }
}
public static class NColUpdatePhysregAvail {
    public static IEnumerable<string> check(Mem a, Mem b) => NColBuildInfo.stretches(a, b).Concat(Free.sums(a, b));
    public static void run(Mem m) => Free.use(m.sy(m.arg[0]), new(m, m.arg[1]), new(m, m.arg[2]), m.arg[3] != 0);
}
