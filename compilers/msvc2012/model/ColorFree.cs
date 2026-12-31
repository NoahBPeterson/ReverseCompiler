using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>The stretches in which a fixed register is free (lists at T+0xf658: +0 next, +4 before, +8 from, +0xc to; at T+0xf65c for each block and register where a search begins)</summary>
public static class Free {
    const long REGS = 0x16c; public static bool over(Sy a, Sy b) => a.@base == b.@base && (a == b || Grg.over(a, b));
    /// <summary>the register and all that share bytes with it, in the order of the compiler's list</summary>
    public static IEnumerable<Sy> parts(Sy r) { for (var s = r.@base; !s.no; s = s.part) if (s == r || Grg.over(s, r)) yield return s; }
    /// <summary>NColFindFirstOverlappingAvailRegion 100c9120: the first free stretch that has an instruction of from .. to; 0 when there is none</summary>
    public static long first(Sy r, long from, long to) { var m = r.m; for (long c = m.u32(m.T(0xf658) + r.id * 4); c != 0 && m.u32(c + 8) <= to; c = m.u32(c)) if (from <= m.u32(c + 0xc)) return c; return 0; }
    /// <summary>FindSrcRegInterf 100b2980, FindDstRegInterf 100dea50: does one of the operands use bytes of the register, by itself or in a set?</summary>
    public static bool touches(IEnumerable<Tu> L, Sy r) => L.Any(o => o.kind == 1 && !o.phys.no && over(o.phys, r) || o.kind == 0xa && r.m.has(r.m.u32(o.p + 0x24), r.@base.id));

    /// <summary>NColCanMakeAvail 100c7210 (16.61): do all registers that share bytes with r have the same gap between two free stretches?</summary>
    public static bool gap(long u, long v, Sy r) => parts(r).All(s => s == r || first(s, u, u) is var c && c != 0 && r.m.u32(c + 0xc) == u && r.m.u32(r.m.u32(c) + 8) == v);
    /// <summary>NColAddToAvails 100c7470: the gap u .. v is closed for r and all that share bytes with it; the record says how to open it again. The new long stretch is the first of the two, the second one stands for the gap from now on</summary>
    public static long close(long u, long v, Sy r, long list) {
        var m = r.m; foreach (var s in parts(r).ToList()) {
            long a = first(s, u, u), b = m.u32(a), next = m.u32(b); m.w32(a + 0xc, m.u32(b + 0xc)); m.w32(b + 8, u); m.w32(b + 0xc, v); m.w32(a, next); if (next != 0) m.w32(next + 4, a);
            long c = m.alloc(0xc); m.w32(c, list); m.w32(c + 4, b); m.w32(c + 8, s.p); list = c; for (long k = Life.block(m, v) + 1; k < m.T(0xf690); k++) { long at = m.T(0xf65c) + (k * REGS + s.id) * 4; if (m.u32(at) != b) break; m.w32(at, a); }
        }
        return list;
    }

    /// <summary>all free stretches of a register, the empty ones at both ends included</summary>
    public static List<long[]> list(Mem m, long id) => [.. NColBuildInfo.chain(m, m.T(0xf658) + id * 4).Select(c => new[] { m.u32(c + 8), m.u32(c + 0xc) })];
    /// <summary>the list anew, and for every block the last stretch that starts in an earlier block</summary>
    public static void write(Mem m, long id, List<long[]> W) { Life.write(m, m.T(0xf658) + id * 4, W); long c = m.u32(m.T(0xf658) + id * 4); for (long n = m.u32(c); n != 0; c = n, n = m.u32(n)) for (long b = Life.block(m, m.u32(c + 8)) + 1; b <= Life.block(m, m.u32(n + 8)); b++) m.w32(m.T(0xf65c) + (b * REGS + id) * 4, c); }
    [ThreadStatic] static List<(long c, long from, long to)>? old; [ThreadStatic] static List<(long from, long to)>? made;
    /// <summary>like `write`, but only the stretches that changed get new records, and only the blocks between the last one in front of them and the first one behind them another place to begin</summary>
    static void replace(Mem m, long id, List<(long c, long from, long to)> O, List<(long from, long to)> G) {
        int p = 0, n = O.Count, e = G.Count; while (p < n && p < e && O[p].from == G[p].from && O[p].to == G[p].to) p++; while (n > p && e > p && O[n - 1].from == G[e - 1].from && O[n - 1].to == G[e - 1].to) { n--; e--; } if (n == p && e == p) return;
        long head = m.T(0xf658) + id * 4, was = p > 0 ? O[p - 1].c : 0, start = was, end = n < O.Count ? O[n].c : 0; for (int i = p; i < e; i++) { long c = m.alloc(0x10); m.w32(c + 4, was); m.w32(c + 8, G[i].from); m.w32(c + 0xc, G[i].to); m.w32(was == 0 ? head : was, c); was = c; if (start == 0) start = c; }
        m.w32(was == 0 ? head : was, end); if (end != 0) m.w32(end + 4, was); if (start == 0) start = end; if (start == 0) return; long index = m.T(0xf65c) + id * 4;
        for (long c = start, x = m.u32(c); x != 0 && c != end; c = x, x = m.u32(x)) for (long b = Life.block(m, m.u32(c + 8)) + 1, z = Life.block(m, m.u32(x + 8)); b <= z; b++) m.w32(index + b * REGS * 4, c);
    }
    /// <summary>NColUpdatePhysregAvail 1006b120 (ch16b 16.109): the region takes the register. The first and the last instruction can still be shared with another value: with one that is read for the last time where this one is made, and with one that is made where this one is read for the last time. With `shut` nothing is shared at the start</summary>
    public static void use(Sy r, Region R, Life L, bool shut) {
        var m = r.m; long sum = m.T(0xf6d0) + Pick.whole(r).id * 4; if (Pick.saved(r) && m.u32(sum) != 0x7fffffff) m.w32(sum, R.gain == 0x7fffffff ? 0x7fffffff : m.u32(sum) + R.gain); var W = R.life; var at = R.loads.Where(f => !f.way).Select(f => f.at).ToHashSet(); var v = L.sym;
        long left(long a) { var x = Life.at(m, a); return shut || !x.instr || !Life.find(x.srcs(), v).no || x.kind is 0x11 or 0x13 || !Life.find(x.dsts(), v).no && !L.sets(a) || at.Contains(a) ? a - 1 : a; }
        long right(long b, long next) { var x = Life.at(m, b); return !x.instr || !Life.find(x.dsts(), v).no || x.kind is 0x11 or 0x13 || next != 0 && next <= b + 1 && Cover.head(m, Life.block(m, b + 1)) == b + 1 ? b + 1 : b; }
        bool rising = true; for (int k = 1; k < W.Count; k++) rising &= W[k - 1][1] < W[k][0];
        foreach (var s in parts(r).ToList()) {
            if (!rising) { var F = list(m, s.id); for (int k = 0; k < W.Count; k++) { long a = W[k][0], b = W[k][1]; var N = new List<long[]>(); foreach (var w in F) { if (w[1] < a || w[0] > b) { N.Add(w); continue; } if (w[0] < a) N.Add([w[0], left(a)]); if (b < w[1]) N.Add([right(b, k + 1 < W.Count ? W[k + 1][0] : 0), w[1]]); } F = N; } write(m, s.id, F); continue; }
            // both lists rise, so one walk along them does it
            var O = old ??= []; var G = made ??= []; O.Clear(); G.Clear(); for (long c = m.u32(m.T(0xf658) + s.id * 4); c != 0; c = m.u32(c)) O.Add((c, m.u32(c + 8), m.u32(c + 0xc))); int q = 0;
            foreach (var (_, f0, t0) in O) {
                long f = f0; bool open = true; while (q > 0 && W[q - 1][1] >= f0) q--; while (open) { while (q < W.Count && W[q][1] < f) q++; if (q == W.Count || W[q][0] > t0) break; long a = W[q][0], b = W[q][1]; if (f < a) G.Add((f, left(a))); if (b < t0) { f = right(b, q + 1 < W.Count ? W[q + 1][0] : 0); q++; } else open = false; } if (open) G.Add((f, t0));
            }
            replace(m, s.id, O, G);
        }
    }
    /// <summary>what each register brings that has to be saved</summary>
    public static IEnumerable<string> sums(Mem a, Mem b) { for (long r = 1; r < REGS; r++) if (a.u32(a.T(0xf6d0) + r * 4) is var x && b.u32(b.T(0xf6d0) + r * 4) is var y && x != y) yield return $"register {r:x} brings: model {x:x}, real {y:x}"; }

    /// <summary>NColIdentifyExtraPhysAvail 100c8c80 (16.34): a fixed register that holds a copy of the value from one instruction to another is no obstacle for it, as long as neither of the two is written in between</summary>
    public static long copies(Life L) {
        var m = L.m; var v = L.sym; long list = 0; foreach (long u in L.uses) {
            var x = Life.at(m, u); if (!x.instr || !NColBuildInfo.copy(x)) continue; Tu s = x.src, d = x.dst; if (s.kind != 1 || s.sym != v || d.kind != 1 || d.phys.no || d.sym.cls != 3) continue;
            var r = d.phys; long a = first(r, u, u); if (a == 0 || m.u32(a + 0xc) != u) continue; long w = m.u32(m.u32(a) + 8); if (Life.block(m, u) != Life.block(m, w)) continue;
            var y = Life.at(m, w); if (y.op == 0x577 || !y.instr || !touches(y.srcs(), r) || touches(y.dsts(), r)) continue; bool written = false;
            for (var z = x.next; z != y && !written; z = z.next) written = z.instr && z.dsts().Any(o => o.kind == 1 && (o.sym.@base == v || !o.phys.no && over(o.phys, r))); if (written || !gap(u, w, r)) continue; m.hit("a fixed register holds a copy of the value"); list = close(u, w, r, list);
        }
        return list;
    }
    static string text(Mem m) => string.Join(" ", list(m).Select(c => $"{m.u32(m.u32(c + 4) + 8)}-{m.u32(m.u32(c + 4) + 0xc)} of {m.u32(m.u32(c + 8) + 0x20):x}")); static IEnumerable<long> list(Mem m) { for (long c = m.answer; c != 0; c = m.u32(c)) yield return c; }
    public static IEnumerable<string> check(Mem a, Mem b) { if (text(a) is var x && text(b) is var y && x != y) yield return $"copies: model {x}, real {y}"; foreach (string s in NColBuildInfo.stretches(a, b)) yield return s; }
}
public static class NColIdentifyExtraPhysAvail { public static IEnumerable<string> check(Mem a, Mem b) => Free.check(a, b); public static void run(Mem m) => m.answer = Free.copies(new(m, m.arg[0])); }
