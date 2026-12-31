using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Moves of single calculations inside the model.  The scheduler (Schedule 100bf7e0) puts the instructions of a block into its own order behind the register allocator, so the bytes do not show in which order the source had its calculations: only the registers do.  NColPrioritizeCandidates 10184d70 ranks a value of one block by its length,
/// one of several blocks by the values alive beside it, and two values that overlap by one instruction cannot share a register.  Here one instruction of the list in front of NColor 10066390 stands a few places earlier or later, wherever nothing depends on the order, and every decision is judged again (ColorTaught) against the machine code</summary>
public sealed partial class ColorWhy {
    /// <summary>one move: instruction `what` in front of `to` (addresses of the list), the lines of both, the direction, and what is wrong behind it</summary>
    public sealed record Nudge(long what, long to, long line, long other, bool up, double cost, int wrong, string text) { public List<string> still = []; }
    public List<Nudge> nudges = []; public double cost0; public double spentnudge;
    double judgedcost(Dictionary<long, Dictionary<string, string>> P) {
        wrongs = []; decisions = 0; goalat.Clear(); fits.Clear(); var order = NColor.front(m); var L = trial(null, true, out _, order); learn(L, tuple, P); decide(L, [.. order.Select(l => new Life(m, l.p))]); lives = L; return wrongs.Sum(x => 0.2 + 0.8 * x.gap);
    }
    static string told(Wrong w) => $"{w.name}|{w.goal}|{string.Join(",", w.lines.Take(2))}";
    /// <summary>the moves that make the registers better, best first; depth: so many moves on top of each other (greedy)</summary>
    public (int before, int after, List<Nudge> taken) nudge(double seconds, int far = 14, int depth = 4) {
        var clock = System.Diagnostics.Stopwatch.StartNew(); bool over() => clock.Elapsed.TotalSeconds > seconds; Dictionary<long, Dictionary<string, string>>? P = null; keepPairs = d => P ??= d; var taken = new List<Nudge>(); int was;
        m.enter(); try { var L0 = trial(null, true, out bool same); keepPairs = null; if (!same || P is null) { left = "not the same instructions"; return (0, 0, taken); } } finally { m.leave(); keepPairs = null; }
        m.enter(); double now; try { now = judgedcost(P); } finally { m.leave(); } cost0 = now; was = wrongs.Count; int left0 = was; left = "asked";
        for (int go = 0; go < depth && left0 > 0 && !over(); go++) {
            // the ends of the lives that take part in a wrong decision: a move has to start from one of them or pass one
            var hot = new HashSet<long>(); foreach (var w in wrongs) { var x = lives.FirstOrDefault(o => o.no == w.no); if (x is null) continue; foreach (var y in lives) if (y == x || (y.goal == w.got || y.goal == w.goal || y.got == w.goal) && y.first <= x.last + 6 && x.first <= y.last + 6) foreach (long t in y.life.SelectMany(q => q).Concat([y.first, y.last])) if (tuple.TryGetValue(t, out long p)) hot.Add(p); }
            var all = m.list().ToList(); var at = all.Select((x, i) => (x.p, i)).ToDictionary(q => q.p, q => q.i); var M = new List<(Tu x, Tu to, bool up, Tu pass)>();
            for (int i = 0; i < all.Count; i++) { var x = all[i]; if (!x.instr || x.kind is 0x11 or 0x13 or 0x15 or 0xe) continue; foreach (int d in new[] { -1, 1 }) { bool touches = hot.Contains(x.p); for (int j = i + d, n = 0; j >= 0 && j < all.Count && n < far; j += d, n++) { var y = all[j]; if (!y.instr || tied([x], [y])) break; touches |= hot.Contains(y.p); if (touches && (d < 0 || j + 1 < all.Count)) M.Add((x, d < 0 ? y : y.next, d < 0, y)); } } }
            var F = new List<Nudge>(); int have = wrongs.Count; foreach (var (x, to, up, pass) in M) {
                if (over()) break; tried++; m.enter(); try { put([x], to); double c = judgedcost(P); if (c < now - 1e-9) F.Add(new(x.p, to.p, x.line, pass.line, up, c, wrongs.Count, "") { still = wrongs.Select(told).ToList() }); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException or IndexOutOfRangeException) { } finally { m.leave(); }
            }
            if (go == 0) nudges = [.. F.OrderBy(f => f.wrong).ThenBy(f => f.cost)]; if (F.Count == 0) break; var b = F.OrderBy(f => f.cost).ThenBy(f => Math.Abs(at[f.what] - at[f.to])).First(); put([m.tu(b.what)], m.tu(b.to)); now = b.cost; taken.Add(b); m.enter(); try { judgedcost(P); } finally { m.leave(); } left0 = wrongs.Count;
        }
        spentnudge = clock.Elapsed.TotalSeconds; return (was, left0, taken);
    }
}
