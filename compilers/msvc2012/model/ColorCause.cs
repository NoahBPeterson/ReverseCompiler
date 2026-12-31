using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Which hidden property of the list in front of the allocator (NColor 10066390) gives the registers of the machine code?  The finished code does not show it: the scheduler has moved the instructions since, copies are joined, the type of a
/// variable is gone.  Every single change of one kind is tried on the compiler's own list for our text: a value served earlier (NColPrioritizeCandidates 10184d70), a statement at another place, an instruction more (a copy that is joined later), and
/// it is counted how many appearances of values get the right register</summary>
public sealed partial class ColorWhy {
    /// <summary>kind of the change, what it is, right appearances after it, right lives, all wrong ones right</summary>
    public sealed record Cause(string kind, string what, int weight, int wrong);
    /// <summary>per wrong life: its place in the allocator's order, the register it got and the one of the machine code, and who holds that one meanwhile</summary>
    public List<string> badly = []; public List<Cause> causes = []; public int was, full; public double spent;
    int weigh(List<One> Q) => Q.Sum(o => goals.GetValueOrDefault(o.no, "?") is var g && (g is "?" or "many" || g == o.got) ? (int)o.seen : 0);
    int wrongof(List<One> Q) => Q.Count(o => goals.GetValueOrDefault(o.no, "?") is var g && g is not ("?" or "many") && g != o.got);
    public void cause(Func<List<(long line, string from)>, List<long>, string>? named, int limit = 3000, double seconds = 60) {
        namer = named; var L = trial(null, true, out bool same); lives = L; if (!same) { left = "not the same instructions"; return; } was = weigh(L); wrong = wrongof(L); full = L.Sum(o => (int)o.seen); all = L.Count; if (wrong == 0) { left = "right already"; return; }
        var clock = System.Diagnostics.Stopwatch.StartNew(); bool over() => clock.Elapsed.TotalSeconds > seconds || tried > limit; void ask(string kind, string what, Action? change, Func<List<long>, List<long>>? order) {
            if (over()) return; tried++; m.enter(); try { change?.Invoke(); var Q = trial(order, false, out _); if (weigh(Q) is var w && w > was || wrongof(Q) < wrong) causes.Add(new(kind, what, weigh(Q), wrongof(Q))); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError) { } finally { m.leave(); }
        }
        string say(One o) => o.name != "" ? o.name : "line " + string.Join(",", o.lines.Take(2)); var bad = L.Where(o => goals.GetValueOrDefault(o.no, "?") is var g && g is not ("?" or "many") && g != o.got).ToList();
        badly = [.. bad.Select(o => $"{say(o)} place {L.IndexOf(o)} of {L.Count} got {o.got} wants {goals[o.no]} ({string.Join(" ", L.Where(x => x != o && x.got == goals[o.no] && meet(x.life, o.life)).Select(x => say(x) + (L.IndexOf(x) < L.IndexOf(o) ? " earlier" : " later") + (goals.GetValueOrDefault(x.no, "?") is var z && z == x.got ? " right" : " " + z)))})")];
        foreach (var x in L) foreach (var y in bad) if (x != y && meet(x.life, y.life)) {
                    int i = L.IndexOf(x), j = L.IndexOf(y); var (a, b) = i > j ? (x, y) : (y, x); if (x != a && bad.Contains(x)) continue;   // the later one of the two in front of the earlier one
                    ask("order", $"{say(a)} before {say(b)}", null, O => { var N = O.ToList(); N.Remove(a.no); N.Insert(N.IndexOf(b.no), a.no); return N; });
                }
        foreach (var y in bad) { ask("first", say(y), null, O => { var N = O.ToList(); N.Remove(y.no); N.Insert(0, y.no); return N; }); ask("last", say(y), null, O => { var N = O.ToList(); N.Remove(y.no); N.Add(y.no); return N; }); }
        foreach (var (A, to, what) in shifts(12).ToList()) ask("move", what, () => put(A, to), null);
        foreach (long p in m.list().Where(x => x.instr).Skip(1).Select(x => x.p).ToList()) foreach (int n in new[] { 1, 2 }) ask("pad", $"{n} at line {m.tu(p).line}", () => pad(p, n), null);
        spent = clock.Elapsed.TotalSeconds; left = causes.Any(c => c.wrong == 0) ? "one change" : causes.Count > 0 ? "nearer" : "open";
    }
}
