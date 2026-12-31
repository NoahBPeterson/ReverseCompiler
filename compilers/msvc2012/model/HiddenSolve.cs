using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Level 2 of the way back (docs/BACKWARD.md): the properties of the source that leave no trace in front of the register allocator and only show in registers and order are solved for in memory.  The list the compiler has in front of NColor
/// 10066390 for our own text is changed step by step, allocator and scheduler run on it, and the result is held against the machine code.  Only steps that C++ can express are tried: a statement at another place, a variable that is a class object
/// (NColPrioritizeCandidates 10184d70).  Led by what is wrong: a step has to touch a value with a wrong register or one that competes with it, or an instruction at a wrong place</summary>
public sealed partial class ColorWhy {
    /// <summary>move: the statement of line a in front of the one of line b, or behind it; object: variable `name` is a class object with one member</summary>
    public sealed record Step(string kind, long a, long b, string name) { internal List<long> moved = []; internal long to; public override string ToString() => kind == "object" ? $"object {name}" : $"{kind} {a} {b}"; }
    /// <summary>steps, appearances of values with a wrong register, values with a wrong register, instructions out of order</summary>
    public sealed class State { public List<Step> steps = []; public int off, bad, order; public int cost => off + order; internal string key = ""; }
    /// <summary>the place in the machine code of each instruction of our finished list, where it is known</summary>
    public Func<List<long>, Dictionary<long, int>>? places; Dictionary<long, int> place = [];
    public State? start; public List<State> found = [];
    int disorder(List<long> F) {
        var S = F.Where(place.ContainsKey).Select(p => place[p]).ToList(); var tails = new List<int>(); foreach (int x in S) { int i = tails.BinarySearch(x); if (i < 0) i = ~i; if (i == tails.Count) tails.Add(x); else tails[i] = x; } return S.Count - tails.Count;
    }
    /// <summary>the instructions that stand out of order: outside of one longest ordered run</summary>
    HashSet<long> strays(List<long> F) {
        var S = F.Where(place.ContainsKey).ToList(); int n = S.Count; var len = new int[n]; var back = new int[n]; int at = -1; for (int i = 0; i < n; i++) { len[i] = 1; back[i] = -1; for (int j = Math.Max(0, i - 200); j < i; j++) if (place[S[j]] < place[S[i]] && len[j] + 1 > len[i]) (len[i], back[i]) = (len[j] + 1, j); if (at < 0 || len[i] > len[at]) at = i; }
        var keep = new HashSet<long>(); for (; at >= 0; at = back[at]) keep.Add(S[at]); return S.Where(p => !keep.Contains(p)).ToHashSet();
    }
    void act(Step s) {
        if (s.kind == "object") { foreach (var o in lives.Where(o => o.name == s.name)) if ((o.type >> 12 & 0x1f) is >= 1 and <= 4) { var v = o.sym; v.type = o.type & ~0x1f000L | 0x6000; } return; }
        put(s.moved.Select(p => m.tu(p)).ToList(), m.tu(s.to));
    }
    static bool tellable(string g) => g is not ("?" or "many");
    State judged(List<Step> steps, List<One> Q, List<long> F) { var s = new State { steps = steps }; foreach (var o in Q) if (goals.GetValueOrDefault(o.no, "?") is var g && tellable(g) && g != o.got) { s.bad++; s.off += (int)o.seen; } s.order = disorder(F); s.key = $"{s.off} {s.order} " + string.Join(",", Q.Where(o => goals.GetValueOrDefault(o.no, "?") is var g && tellable(g) && g != o.got).Select(o => o.no + o.got)); return s; }
    /// <summary>the best sets of steps, the nearest first</summary>
    public void solve(Func<List<(long line, string from)>, List<long>, string> named, double seconds, int width = 4, int depth = 8) {
        var clock = System.Diagnostics.Stopwatch.StartNew(); bool over() => clock.Elapsed.TotalSeconds > seconds; namer = named; var L = trial(null, true, out bool same); lives = L; if (!same) { left = "not the same instructions"; return; } place = places!(finished); start = judged([], L, finished); full = L.Sum(o => (int)o.seen);
        if (start.cost == 0) { left = "right already"; return; } var beam = new List<State> { start }; var been = new HashSet<string> { start.key }; int top = start.cost;
        for (int go = 0; go < depth && beam.Count > 0 && !over() && top > 0; go++) {
            var next = new List<State>(); foreach (var b in beam) {
                if (over()) break; m.enter(); try {
                    foreach (var s in b.steps) act(s); var Q = trial(null, true, out _); var F = finished.ToList(); var T = tuple; foreach (var (st, n) in candidates(b, Q, F, T).ToList()) {
                        if (over()) break; tried++; m.enter(); try { act(st); var R = trial(null, true, out _); var x = judged([.. b.steps, st], R, finished); if (x.cost < b.cost && been.Add(x.key)) next.Add(x); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException) { } finally { m.leave(); }
                    }
                } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException) { } finally { m.leave(); }
            }
            beam = next.OrderBy(x => x.cost).ThenBy(x => x.steps.Count).Take(width).ToList(); found.AddRange(next.OrderBy(x => x.cost).Take(40)); if (beam.Count > 0) top = Math.Min(top, beam[0].cost);
        }
        found = found.OrderBy(x => x.cost).ThenBy(x => x.steps.Count).ToList(); spent = clock.Elapsed.TotalSeconds; left = found.Count == 0 ? "open" : found[0].cost == 0 ? "solved" : "nearer";
    }
    /// <summary>the steps worth trying in this state: they touch a value with a wrong register, one that competes with it, or an instruction at a wrong place</summary>
    IEnumerable<(Step s, int n)> candidates(State b, List<One> Q, List<long> F, Dictionary<long, long> T) {
        string goal(One o) => goals.GetValueOrDefault(o.no, "?"); var bad = Q.Where(o => tellable(goal(o)) && goal(o) != o.got).ToList(); var near = new HashSet<One>(bad); foreach (var x in bad) foreach (var y in Q) if (y != x && (goal(y) == x.got || y.got == goal(x)) && y.first <= x.last + 16 && x.first <= y.last + 16) near.Add(y);
        var had = b.steps.Where(s => s.kind == "object").Select(s => s.name).ToHashSet(); foreach (string v in near.Select(o => o.name).Where(v => v != "" && !had.Contains(v)).Distinct()) if (Q.Where(o => o.name == v).All(o => (o.type >> 12 & 0x1f) is >= 1 and <= 4)) yield return (new Step("object", 0, 0, v), 0);
        // the ends of these values' lives and the instructions out of order: a move has to pass one of them
        var hot = strays(F); foreach (var o in near) { foreach (long t in o.life.SelectMany(q => q).Concat([o.first, o.last])) if (T.TryGetValue(t, out long p)) hot.Add(p); }
        foreach (var (A, to, what) in shifts(12).ToList()) {
            var a = A[0]; long n = 0; bool touches = A.Any(x => hot.Contains(x.p)); bool behind = what.Contains("behind"); var other = behind ? to.prev : to; if (!touches) for (var y = behind ? A[^1].next : to; n++ < 60 && !y.no && y.p != (behind ? to.p : a.p); y = y.next) if (hot.Contains(y.p)) { touches = true; break; } if (!touches) continue;
            var w = what.Split(' '); yield return (new Step(behind ? "behind" : "before", long.Parse(w[1]), long.Parse(w[3]), "") { moved = A.Select(x => x.p).ToList(), to = to.p }, 1);
        }
    }
}
