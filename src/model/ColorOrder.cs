using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>NColBuildSpillAvoid 10185380 (ch16 16.27a): for every instruction the fixed registers that one of their pieces occupies there, with all that share bytes with them</summary>
public static class NColBuildSpillAvoid {
    /// <summary>the table has T+0xf67c places, none for the last instruction</summary>
    public static IEnumerable<string> check(Mem a, Mem b) { for (long n = 1; n < a.T(0xf67c); n++) if (NColDoLiveness.sets(a, a.T(0xf688) + n * 4) is var x && NColDoLiveness.sets(b, b.T(0xf688) + n * 4) is var y && x != y) yield return $"registers in use at {n}: model {x}, real {y}"; }
    public static void run(Mem m) {
        var shared = new Dictionary<long, HashSet<long>>();
        for (long i = 1; i <= m.arg[0]; i++) {
            long c = NColDoLiveness.piece(m, i); if (m.u32(c + 8) == 0) continue; long r = m.sy(m.u32(c)).id; if (!shared.TryGetValue(r, out var S)) S = shared[r] = NColBuildInfo.overlaps(m, r);
            for (long t = m.u32(c + 4); t <= m.u32(c + 8); t++) { long at = m.T(0xf688) + t * 4; if (m.u32(at) == 0) m.w32(at, m.emptySet(8)); m.fill(m.u32(at), [.. m.members(m.u32(at)).Union(S).Order()]); }
        }
    }
}

/// <summary>NColPrioritizeCandidates 10184d70 (16.27-16.30): the order in which the lifetimes get their registers. Six classes one after the other: real numbers in one block, in several; whole numbers in one block, in several; single constants in one block, in several.
/// Inside a class the highest priority first, then the lowest number</summary>
public static class NColPrioritizeCandidates {
    /// <summary>the array ends with 0; the routine returns it</summary>
    static List<long> array(Mem m) { var L = new List<long>(); for (long q = m.answer; m.u32(q) != 0; q += 4) L.Add(new Life(m, m.u32(q)).no); return L; }
    static string windows(Mem m, long reg) => string.Join(" ", NColBuildInfo.chain(m, m.T(0xf6a0) + reg * 4).Select(c => $"{m.u32(c + 8)}-{m.u32(c + 0xc)}"));
    public static IEnumerable<string> check(Mem a, Mem b) {
        List<long> x = array(a), y = array(b); if (!x.SequenceEqual(y)) yield return $"order: model {string.Join(" ", x)}, real {string.Join(" ", y)}";
        foreach (long i in y) if (a.i32(Life.of(a, i).p + 0x48) is var p && b.i32(Life.of(b, i).p + 0x48) is var q && p != q) yield return $"priority of {i}: model {p}, real {q}";
        foreach (long r in y.Select(i => Life.of(b, i).partner).Where(q => q != 0).Select(q => b.u32(q + 0x20)).Distinct()) if (windows(a, r) is var v && windows(b, r) is var w && v != w) yield return $"windows of register {r:x}: model {v}, real {w}";
    }
    public static void run(Mem m) {
        long M = m.arg[0], N = m.arg[1]; List<Life> order; if (M == 0 || m.T(0xdcf4) == 0) order = [.. Life.all(m).Reverse()]; else {
            long C = m.T(0xf698) + 4, heaviest = 0; bool speed = m.u8(m.tls + 0xdd08) != 0; var L = new List<Life>[6]; for (int i = 0; i < 6; i++) L[i] = []; int prio(Life l) => (int)m.i32(l.p + 0x48);
            foreach (var l in Life.all(m)) {
                var seen = l.seen; if (seen.Count == 0) continue; var R = l.life; if (l.partner != 0) window(l, R);
                bool one = Life.block(m, l.first) == Life.block(m, l.last); int sum = 0, at = 0;
                if (one) sum = (int)(N - (l.last - l.first));
                else foreach (var r in R) for (long b = Life.block(m, r[0]); b <= Life.block(m, r[1]); b++) {
                            long w = speed ? m.u32(NColDoLiveness.record(m, b) + 0x2c) : 0, n = 0, full = m.u32(m.T(0xf69c) + b * 4); if (w > heaviest) heaviest = w; while (at < seen.Count && Life.block(m, seen[at]) == b) { at++; n++; }          // a block two ranges lie in is counted twice, the second time without its uses
                            sum = unchecked(sum + ((int)(n > 0 ? (C - full) * n * 8 : -full) << (int)(w * 2 & 31)));
                        }
                m.w32(l.p + 0x48, sum); var D = l.defs; bool whole = Grg.K(l.sym.type) is >= 1 and <= 4, constant = D.Count == 1 && Life.at(m, D[0]) is var x && x.op != 0x577 && x.srcs().All(o => o.kind is 7 or 3 or 4);
                L[(!whole ? 0 : constant ? 4 : 2) + (one ? 0 : 1)].Insert(0, l);
            }
            if (heaviest != 0 && (m.u32(m.func + 0xe4) & 0x80) == 0) {          // NColMdAdjustPriority 10185150: the most important value of several blocks goes before those of one block when it is worth 16 times as much
                long limit = Math.Max(1, L[2].Select(prio).DefaultIfEmpty(1).Max()) * 16L; limit = unchecked((int)limit); Life? best = null; foreach (var l in L[3]) if ((l.sym.b9 & 2) == 0 && prio(l) > limit) { limit = prio(l); best = l; }
                if (best is not null) { m.hit("order: a value of several blocks goes first"); L[3].Remove(best); L[2].Insert(0, best); }
            }
            order = [.. L.SelectMany(c => c.OrderByDescending(prio).ThenBy(l => l.no))];
        }
        m.answer = m.alloc(4 * order.Count + 4); for (int i = 0; i < order.Count; i++) m.w32(m.answer + 4 * i, order[i].p);
    }
    /// <summary>16.27 step 3a with NColAddRegPrefRange 101850c0: up to 15 instructions next to the copy from or into a fixed register, where that register is wanted. The compiler's own mistake is kept: a window that belongs in front of the
    /// first one is tied to it, but the table goes on pointing at the old first one, so nobody finds the new one from there</summary>
    static void window(Life l, List<long[]> R) {
        var m = l.m; long P = l.partnerAt; var r = R.FirstOrDefault(r => r[0] == P || r[1] == P); if (r is null) return; bool begins = r[0] == P; long from = begins ? P : P > 15 ? Math.Max(r[0], P - 15) : r[0], to = begins ? Math.Min(P + 15, r[1]) : P;
        long c = m.alloc(0x10); m.w32(c + 8, from); m.w32(c + 0xc, to); m.w32(l.p + 0x3c, c); long at = m.T(0xf6a0) + m.u32(l.partner + 0x20) * 4, was = 0, q = m.u32(at); if (q == 0) { m.w32(at, c); return; }
        while (q != 0 && m.u32(q + 8) < from) { was = q; q = m.u32(q); } if (q == 0) { m.w32(c + 4, was); m.w32(was, c); return; }
        m.w32(c, q); was = m.u32(q + 4); if (was != 0) { m.w32(c + 4, was); m.w32(was, c); } else m.hit("a window is lost in front of the first one"); m.w32(q + 4, c);
    }
}
