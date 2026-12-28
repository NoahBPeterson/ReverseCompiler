using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>The scheduler asked backwards (Schedule 100bf7e0, DagBuildGraph 100e29e0, SchSelectInstrs 100e5600). Given: the list in front of the scheduler and the order the machine code has. Wanted: what has to be different in front of
/// it so that this order comes out. Only things that an earlier step decides are changed: two places in memory may touch each other or not (alias sets), and which of two independent instructions came first. The model of the scheduler
/// says after every change how far the order is right</summary>
public sealed class ScheduleWhy {
    /// <summary>free: no order needed between the two places in memory; tied: an order needed; moved: `a` stands in front of `b` in the list the scheduler gets; cut: a mark between the two that ends the stretch (SchmdTupEndsSchBlock 101889a0: 0x577 and others)</summary>
    public sealed record Fact(string what, long a, long b) { public List<long> group = []; }
    public sealed class Answer { public List<Fact> facts = []; public List<Fact> alone = []; public string left = ""; public int size, right; public bool solved; public Tu first; public long tries; }
    readonly Mem m; readonly Dictionary<long, long> rank;
    public readonly List<Answer> answers = []; public int stretches, wrong;
    const long MEMORY = 0x20e0;
    /// <summary>rank: the place of every instruction in the wanted order</summary>
    public ScheduleWhy(Mem m, Dictionary<long, long> rank) { this.m = m; this.rank = rank; }

    public void run(int depth = 3) {
        Schedule.initialize(m); var P = new Schedule.Edges(m); var last = m.first; while (last.op != Schedule.PROLOGUE) last = last.next; var x = last.next;
        while (x.op != Schedule.END) {
            var first = x; var tail = Schedule.end(first); if (tail.no) throw new NotImplementedException("SchBlockTail: no end"); x = tail.next;
            if (!Schedule.worth(first, tail)) { Schedule.tie(last, first); last = tail; continue; }
            stretches++; var keep = m.mark(); var saves = P.saves.ToList(); long f = first.p, t = tail.p, l = last.p; var made = trial(f, t, l, saves, [], out var see, out var end); var goal = wanted(made);
            if (goal is not null && !made.SequenceEqual(goal)) { wrong++; m.reset(keep); var a = search(f, t, l, saves, goal, keep, depth); answers.Add(a); m.reset(keep); trial(f, t, l, saves, a.solved ? a.facts : [], out _, out end); }
            last = m.tu(end); m.w32(last.p + 4, 0);
            // goes on as the machine code has it, not as the text made it
        }
        Schedule.tie(last, x);
    }
    /// <summary>the instructions of the stretch as the machine code orders them; null when one of them has no place there</summary>
    List<long>? wanted(List<long> made) => made.All(p => rank.ContainsKey(p) || !m.tu(p).instr) ? weave(made, made.Where(p => m.tu(p).instr).OrderBy(p => rank[p]).ToList()) : null;
    /// <summary>marks that are no instructions keep their distance to the instruction behind them</summary>
    List<long> weave(List<long> made, List<long> L) { var o = L.ToList(); for (int i = made.Count - 1; i >= 0; i--) if (!m.tu(made[i]).instr) { int k = i + 1 < made.Count ? o.IndexOf(made[i + 1]) : o.Count; o.Insert(k < 0 ? o.Count : k, made[i]); } return o; }

    sealed class See { public DagNode took = null!; public List<DagNode> nodes = []; public List<DagNode> ready = []; public long cycle, wait; public int at = -1; }
    List<long>? target; readonly HashSet<string> tried = [];
    /// <summary>one run over the stretch with the changes; `see` = the state at the first instruction that is not the wanted one</summary>
    List<long> trial(long first, long tail, long last, List<Tu> saves, List<Fact> facts, out See see, out long end) {
        if (facts.FirstOrDefault(f => f.what == "cut") is { } c) {                                                  // two stretches one behind the other
            var rest = facts.Where(f => f != c).ToList(); var goal2 = target; int k0 = goal2 is null ? 0 : goal2.IndexOf(c.a); var front = new HashSet<long>(); for (var y = m.tu(first); ; y = y.next) { front.Add(y.p); if (y.p == c.a) break; } if (goal2 is not null) target = goal2.Where(front.Contains).ToList();
            long next = m.tu(c.a).next.p; var one = trial(first, c.a, last, saves, rest, out see, out end); if (goal2 is not null) target = goal2.Where(p => !front.Contains(p)).ToList(); Schedule.tie(m.tu(end), m.tu(next)); bool ok = see.at < 0;
            var two = trial(next, tail, end, saves, rest, out var see2, out end); target = goal2; if (ok) { see = see2; if (see.at >= 0) see.at += one.Count; } return [.. one, .. two];
        }
        foreach (var f in facts.Where(f => f.what == "moved")) { if (f.a == tail || f.b == first && f.a == first) continue; var a = m.tu(f.a); var b = m.tu(f.b); if (f.b == first) first = f.a; Schedule.unlink(a); var p = b.prev; Schedule.tie(p, a); Schedule.tie(a, b); }
        var g = new Dag(m, m.tu(first), m.tu(tail), true); DagNode? node(long p) => g.nodes.FirstOrDefault(n => !n.none && n.at.p == p);
        foreach (var f in facts) {
            if (f.what == "own") { var G = group(g.nodes, f); var V = place(G[0])!.Value.v; foreach (var n in g.nodes) if (!n.none && place(n) is { } q && q.v == V && !G.Contains(n)) foreach (var h in G) if (n.writes || h.writes) { var (c1, c2) = n.number < h.number ? (n, h) : (h, n); if (c2.ins.FirstOrDefault(z => z.from == c1) is { } e1) e1.kind |= 0x80; else { var e2 = new DagEdge { from = c1, to = c2, kind = 0x80 }; c1.outs.Add(e2); c2.ins.Add(e2); } } continue; }
            if (f.what == "moved" || node(f.a) is not { } a || node(f.b) is not { } b) continue; var e = b.ins.FirstOrDefault(z => z.from == a);
            if (f.what == "tied") { if (e is null) { e = new DagEdge { from = a, to = b, kind = 0x80 }; a.outs.Add(e); b.ins.Add(e); } else e.kind |= 0x80; }
            else if (e is not null) { e.kind &= ~MEMORY; if (e.kind == 0) { a.outs.Remove(e); b.ins.Remove(e); mend(g, a, b); } }
        }
        var s = new Stretch(m, g, saves); var w = new See(); var goal = target; int k = 0; s.look = (n, wait) => { if (goal is null || w.at >= 0) return; if (k < goal.Count && goal[k] == n.at.p) { k++; return; } w.at = k; w.took = n; w.nodes = g.nodes; w.ready = [.. s.waiting]; w.cycle = s.now; w.wait = wait; };
        var z = s.order(m.tu(last)); end = z.p; see = w; var o = new List<long>(); for (var x = m.tu(last).next; ; x = x.next) { o.Add(x.p); if (x == z) break; } return o;
    }
    /// <summary>the place in memory an instruction reaches through a pointer: the variable of the pointer and the distance</summary>
    (long v, long disp)? place(DagNode n) { if (n.none || !n.at.instr) return null; foreach (var o in n.at.srcs().Concat(n.at.dsts())) if (o.kind == 6 && o.msym.no && !o.@base.no && o.index.no) return (o.@base.sym.no ? o.@base.phys.p : o.@base.sym.p, o.disp); return null; }
    /// <summary>own: the instructions from a to b that reach memory through the pointer of a do it through a pointer of their own (a member's `this` in an inlined function): nothing says that they do not meet the other places of the old pointer</summary>
    List<DagNode> group(List<DagNode> N, Fact f) { int i = N.FindIndex(n => !n.none && n.at.p == f.a), j = N.FindIndex(n => !n.none && n.at.p == f.b); var v = place(N[i])!.Value.v; return N.Skip(i).Take(j - i + 1).Where(n => place(n) is { } q && q.v == v).ToList(); }
    IEnumerable<Fact> owns(List<DagNode> N) {
        foreach (var L in N.Where(n => place(n) is not null).GroupBy(n => place(n)!.Value.v).Select(z => z.ToList()).Where(L => L.Count > 1)) for (int n = 1; n < L.Count; n++) for (int i = 0; i + n <= L.Count; i++) if (L.Skip(i).Take(n).Min(x => place(x)!.Value.disp) is not 0) yield return new("own", L[i].at.p, L[i + n - 1].at.p) { group = [.. L.Skip(i).Take(n).Select(x => x.at.p)] };
    }
    /// <summary>a node without a way in or out hangs on the control point in front or behind</summary>
    static void mend(Dag g, DagNode a, DagNode b) {
        if (b.ins.Count == 0) { int k = b.number - 1; while (!g.nodes[k].point) k--; var e = new DagEdge { from = g.nodes[k], to = b, kind = 0x80000 }; e.from.outs.Add(e); b.ins.Add(e); }
        if (a.outs.Count == 0) { int k = a.number + 1; while (!g.nodes[k].point) k++; var e = new DagEdge { from = a, to = g.nodes[k], kind = 0x80000 }; a.outs.Add(e); e.to.ins.Add(e); }
    }
    static bool touches(DagNode n) => n.reads || n.writes; static bool may(DagNode a, DagNode b) => touches(a) && touches(b) && (a.writes || b.writes);

    Answer search(long first, long tail, long last, List<Tu> saves, List<long> goal, (Dictionary<long, byte[]>, long) keep, int depth) {
        target = goal; tried.Clear(); var A = new Answer { size = goal.Count, first = m.tu(first) }; long tries = 0;
        (int at, See see) go(List<Fact> F) { tries++; try { var L = trial(first, tail, last, saves.ToList(), F, out var see, out _); int k = 0; while (k < L.Count && L[k] == goal[k]) k++; return (k, see); } catch (Exception e) when (e is NotImplementedException or ArgumentException or InvalidOperationException or MemoryError) { return (-1, new See()); } finally { m.reset(keep); } }
        var beam = new List<(List<Fact> F, int at, See see)>(); var (k0, s0) = go([]); beam.Add(([], k0, s0)); A.right = k0; string why0 = say(s0, goal); var seen = new HashSet<string>();
        for (int d = 0; d < depth && !A.solved; d++) {
            var next = new List<(List<Fact> F, int at, See see)>();
            foreach (var (F, at, see) in beam) foreach (var f in ideas(see, goal, F.Any(q => q.what == "cut"))) {
                var G = F.Append(f).ToList(); if (!seen.Add(string.Join(" ", G.Select(q => $"{q.what} {q.a} {q.b}").Order())) || tries > 600) continue; var (k, s) = go(G); if (k == goal.Count && d == 0) { A.alone.Add(f); A.solved = true; A.facts = [A.alone[0]]; A.right = k; continue; } if (k == goal.Count) { A.solved = true; A.facts = G; A.right = k; A.tries = tries; A.left = why0; target = null; return A; }
                if (k > at) next.Add((G, k, s));
            }
            beam = [.. next.OrderByDescending(q => q.at).Take(5)]; if (beam.Count > 0 && beam[0].at > A.right) { A.right = beam[0].at; A.facts = beam[0].F; } if (beam.Count == 0) break;
        }
        A.left = why0; A.tries = tries; target = null; return A;
    }
    /// <summary>why the wanted instruction was not taken, by the rules of SchSelectInstrs</summary>
    string say(See s, List<long> goal) {
        if (s.at < 0) return "same"; var t = s.nodes.First(n => !n.none && n.at.p == goal[s.at]); var o = s.took; var B = t.ins.Where(e => !e.from.issued && e.breaks == 0 && e.from != t).ToList();
        if (!s.ready.Contains(t)) return "waits for " + string.Join("+", B.Select(e => (e.kind & MEMORY) != 0 && (e.kind & 7) == 0 ? "memory" : (e.kind & 1) != 0 ? "value" : (e.kind & 6) != 0 ? "register again" : "program").Distinct().Order());
        if (t.early > s.cycle + s.wait) return "not ready in time"; return o.now == t.now ? "same weight, later in the list" : (o.now >> 5) == (t.now >> 5) ? "less weight: small marks" : (o.now >> 10) == (t.now >> 10) ? "less weight: height" : (o.now >> 15) == (t.now >> 15) ? "less weight: users" : "less weight: load or compare";
    }
    /// <summary>changes that could let the wanted instruction be taken here</summary>
    IEnumerable<Fact> ideas(See s, List<long> goal, bool cutting) {
        if (s.at < 0 || s.at >= goal.Count) yield break; var t = s.nodes.FirstOrDefault(n => !n.none && n.at.p == goal[s.at]); var o = s.took; if (t is null || o.none) yield break;
        foreach (var e in t.ins) if (!e.from.none && (e.kind & MEMORY) != 0 && (e.kind & 7) == 0) yield return new("free", e.from.at.p, t.at.p);
        if (o.number < t.number && !Between(s, o, t)) yield return new("moved", t.at.p, o.at.p);
        foreach (var e in o.outs) if (!e.to.none && (e.kind & MEMORY) != 0 && (e.kind & 7) == 0) yield return new("free", o.at.p, e.to.at.p);
        foreach (var n in s.nodes) if (!n.none && !n.issued && n != o && n != t && n.number < o.number && may(n, o) && !o.ins.Any(e => e.from == n)) yield return new("tied", n.at.p, o.at.p);
        if (t.number < o.number && may(t, o) && !o.ins.Any(e => e.from == t)) yield return new("tied", t.at.p, o.at.p);
        foreach (var n in s.nodes) if (!n.none && !n.issued && n != t && n.number > t.number && may(t, n) && !n.ins.Any(e => e.from == t)) yield return new("tied", t.at.p, n.at.p);
        foreach (var n in s.nodes.Where(q => !q.none && !q.issued && q != t && q != o)) foreach (var e in n.ins) if (!e.from.none && !e.from.issued && (e.kind & MEMORY) != 0 && (e.kind & 7) == 0) yield return new("free", e.from.at.p, n.at.p);
        if (tried.Add("own")) foreach (var f in owns(s.nodes)) yield return f;
        if (!cutting) { var A = s.nodes.Where(n => !n.none).Select(n => n.at.p).ToList(); int lead = goal.Count - A.Count; var left = new HashSet<long>(); int open = 0; if (lead == 0) for (int i = 0; i < A.Count - 1; i++) { foreach (long p in new[] { A[i], goal[i] }) if (!left.Remove(p)) left.Add(p); open = left.Count; if (open == 0) yield return new("cut", A[i], A[i + 1]); } }
    }
    /// <summary>does `t` need something that stands between the two (then it cannot stand in front of `o`)</summary>
    static bool Between(See s, DagNode o, DagNode t) { var need = new HashSet<DagNode>(); var S = new Stack<DagNode>(); S.Push(t); while (S.Count > 0) foreach (var e in S.Pop().ins) if (!e.from.none && e.from.number >= o.number && need.Add(e.from)) S.Push(e.from); return need.Count > 0; }
}
