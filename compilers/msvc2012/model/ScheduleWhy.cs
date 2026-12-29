using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>The scheduler asked backwards (Schedule 100bf7e0, DagBuildGraph 100e29e0, SchSelectInstrs 100e5600). Given: the list in front of the scheduler and the order the machine code has. Wanted: what has to be different in front of
/// it so that this order comes out. Only things that an earlier step decides are changed: two places in memory may touch each other or not (alias sets), and which of two independent instructions came first. The model of the scheduler
/// says after every change how far the order is right</summary>
public sealed class ScheduleWhy {
    /// <summary>free: no order needed between the two places in memory; tied: an order needed; moved: `a` stands in front of `b` in the list the scheduler gets; later: `a` stands behind `b`; cut: a mark between the two that ends the stretch (SchmdTupEndsSchBlock 101889a0: 0x577 and others)</summary>
    public sealed record Fact(string what, long a, long b) { public List<long> group = []; }
    public sealed class Answer { /// <summary>moves that the registers of the machine code ask for, whatever else is true</summary>
        public List<Fact> before = []; public List<Fact> facts = []; public List<Fact> alone = []; public string left = ""; public int size, right; /// <summary>the wanted order is the one of the list: here nothing was scheduled</summary>
        public bool still; public bool solved; public Tu first; public long tries; }
    readonly Mem m; readonly Dictionary<long, long> rank;
    /// <summary>the wanted order of a stretch's instructions, asked stretch by stretch (null = it holds other instructions); without it `rank` counts</summary>
    public Func<List<long>, List<long>?>? ask; public Func<bool> enough = () => false;
    /// <summary>the registers an instruction has in the machine code (is it an xmm register, its number in ours -> its number there); null = not known</summary>
    public Func<long, Dictionary<(bool, long), long>?>? registers;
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
            if (goal is not null && !made.SequenceEqual(goal) && !enough()) {
                wrong++; m.reset(keep); var (f2, t2, before) = settled(f, t, goal, keep); var keep2 = m.mark(); bool still = true; { var y = m.tu(f2); foreach (long p in goal) { if (m.tu(p).instr) { while (!y.instr && y.p != t2) y = y.next; still &= y.p == p; y = y.next; } } }
                var a = search(f2, t2, l, saves, goal, keep2, depth, false); if (!a.solved && !enough()) { var a2 = search(f2, t2, l, saves, goal, keep2, depth, true); if (a2.solved || a2.right > a.right) a = a2; } a.before = before; a.first = m.tu(f); a.still = still; answers.Add(a); m.reset(keep); trial(f, t, l, saves, a.solved && before.Count == 0 ? a.facts : [], out _, out end); }
            last = m.tu(end); m.w32(last.p + 4, 0);
            // goes on as the machine code has it, not as the text made it
        }
        Schedule.tie(last, x);
    }
    /// <summary>the instructions of the stretch as the machine code orders them; null when one of them has no place there</summary>
    List<long>? wanted(List<long> made) => ask is not null ? (ask(made.Where(p => m.tu(p).instr).ToList()) is { } K ? weave(made, K) : null) : made.All(p => rank.ContainsKey(p) || !m.tu(p).instr) ? weave(made, made.Where(p => m.tu(p).instr).OrderBy(p => rank[p]).ToList()) : null;
    /// <summary>The scheduler runs behind the register allocator and never breaks a dependence between registers.  So the machine code itself says part of the order in front of it: the instructions get the registers they have there, the
    /// wanted order gives the edges of DagBuildGraph 100e29e0 for registers (value 1, written again 4, read before 2), and ours is sorted anew where it goes against them, everything else stays as it was</summary>
    (long first, long tail, List<Fact> moves) settled(long first, long tail, List<long> goal, (Dictionary<long, byte[]>, long) keep) {
        List<Fact> none = []; if (registers is null) return (first, tail, none); var old = new List<long>(); for (var y = m.tu(first); ; y = y.next) { old.Add(y.p); if (y.p == tail) break; if (y.next.no) throw new InvalidOperationException("stretch without end: settled"); }
        if (old.Count != goal.Count || !old.ToHashSet().SetEquals(goal)) return (first, tail, none); var front = m.tu(first).prev; var behind = m.tu(tail).next;
        try {
            foreach (long p in old) if (m.tu(p).instr && registers(p) is { } M && M.Any(q => q.Key.Item2 != q.Value)) rename(m.tu(p), M);
            void link(List<long> L) { var y = front; foreach (long p in L) { Schedule.tie(y, m.tu(p)); y = m.tu(p); } Schedule.tie(y, behind); }
            link(goal); var g = new Dag(m, m.tu(goal[0]), m.tu(goal[^1]), true); var need = old.ToDictionary(p => p, _ => new HashSet<long>());
            foreach (var n in g.nodes) if (!n.none) foreach (var e in n.ins) if (!e.from.none && (e.kind & (7 | 0x80000)) != 0) need[n.at.p].Add(e.from.at.p);
            var left = old.ToList(); var made = new List<long>(); var moves = new List<Fact>();
            while (left.Count > 0) { int k = left.FindIndex(p => need[p].All(q => made.Contains(q))); if (k < 0) throw new InvalidOperationException("no order"); if (k > 0) moves.Add(new("moved", left[k], left[0])); made.Add(left[k]); left.RemoveAt(k); }
            link(made); return (made[0], made[^1], moves);
        } catch (Exception e) when (e is NotImplementedException or ArgumentException or InvalidOperationException or MemoryError or KeyNotFoundException) { m.reset(keep); return (first, tail, none); }
    }
    /// <summary>the registers of one instruction exchanged, each part of a register by the same part</summary>
    void rename(Tu x, Dictionary<(bool, long), long> M) {
        void one(Tu o) { if (o.no) return; if (o.kind == 1 && !o.phys.no && named(o.phys) is { } r && M.TryGetValue(r, out long to) && to != r.Item2) o.phys = whole(r.Item1, to) is var w && w.@base == w && w.size == o.phys.size ? w : Write.part(whole(r.Item1, to), o.phys.size, o.phys.off); if (o.kind == 6) { one(o.@base); one(o.index); } }
        foreach (var o in x.srcs().Concat(x.dsts()).ToList()) one(o);
    }
    readonly Dictionary<(bool, long), Sy> all = [];
    Sy whole(bool x, long n) { if (all.Count == 0) for (long i = 1; i <= 0x9f; i++) if (i <= 0x10 || i >= 0x90) { var r = m.sy(m.T(0x113f4) + 100 * i); all[(i >= 0x90, m.u32(r.p + 0x2c))] = r; } return all[(x, n)]; }
    (bool, long)? named(Sy s) { whole(false, 0); foreach (var (k, r) in all) if (r.@base == s.@base) return k; return null; }
    /// <summary>marks that are no instructions keep their distance to the instruction behind them</summary>
    List<long> weave(List<long> made, List<long> L) { var o = L.ToList(); for (int i = made.Count - 1; i >= 0; i--) if (!m.tu(made[i]).instr) { int k = i + 1 < made.Count ? o.IndexOf(made[i + 1]) : o.Count; o.Insert(k < 0 ? o.Count : k, made[i]); } return o; }

    sealed class See { public DagNode took = null!; public List<DagNode> nodes = []; public List<DagNode> ready = []; public long cycle, wait; public int at = -1;
        // as it was at that moment: the run goes on to the end of the stretch and changes the nodes
        public HashSet<DagNode> issued = []; public Dictionary<DagNode, (long early, long now)> state = []; }
    List<long>? target; readonly HashSet<string> tried = [];
    /// <summary>one run over the stretch with the changes; `see` = the state at the first instruction that is not the wanted one</summary>
    List<long> trial(long first, long tail, long last, List<Tu> saves, List<Fact> facts, out See see, out long end) {
        // the order in front of the scheduler first, then the end of a stretch in it
        foreach (var f in facts.Where(f => f.what == "moved")) { if (f.a == tail || f.b == first && f.a == first) continue; var a = m.tu(f.a); var b = m.tu(f.b); if (f.b == first) first = f.a; Schedule.unlink(a); var p = b.prev; Schedule.tie(p, a); Schedule.tie(a, b); }
        foreach (var f in facts.Where(f => f.what == "later")) { if (f.b == tail || f.a == tail) continue; var a = m.tu(f.a); var b = m.tu(f.b); if (f.a == first) first = a.next.p; Schedule.unlink(a); var n = b.next; Schedule.tie(b, a); Schedule.tie(a, n); }
        facts = facts.Where(f => f.what is not ("moved" or "later")).ToList();
        if (facts.FirstOrDefault(f => f.what == "cut") is { } c) {                                                  // two stretches one behind the other
            var rest = facts.Where(f => f != c).ToList(); var goal2 = target; int k0 = goal2 is null ? 0 : goal2.IndexOf(c.a); var front = new HashSet<long>(); for (var y = m.tu(first); ; y = y.next) { front.Add(y.p); if (y.p == c.a) break; if (y.next.no || front.Count > 100000) throw new InvalidOperationException("stretch without end: cut"); } if (goal2 is not null) target = goal2.Where(front.Contains).ToList();
            long next = m.tu(c.a).next.p; var one = trial(first, c.a, last, saves, rest, out see, out end); if (goal2 is not null) target = goal2.Where(p => !front.Contains(p)).ToList(); Schedule.tie(m.tu(end), m.tu(next)); bool ok = see.at < 0;
            var two = trial(next, tail, end, saves, rest, out var see2, out end); target = goal2; if (ok) { see = see2; if (see.at >= 0) see.at += one.Count; } return [.. one, .. two];
        }
        var g = new Dag(m, m.tu(first), m.tu(tail), true); DagNode? node(long p) => g.nodes.FirstOrDefault(n => !n.none && n.at.p == p);
        foreach (var f in facts) {
            if (f.what == "own") { var G = group(g.nodes, f); var V = place(G[0])!.Value.v; foreach (var n in g.nodes) if (!n.none && place(n) is { } q && q.v == V && !G.Contains(n)) foreach (var h in G) if (n.writes || h.writes) { var (c1, c2) = n.number < h.number ? (n, h) : (h, n); if (c2.ins.FirstOrDefault(z => z.from == c1) is { } e1) e1.kind |= 0x80; else { var e2 = new DagEdge { from = c1, to = c2, kind = 0x80 }; c1.outs.Add(e2); c2.ins.Add(e2); } } continue; }
            if (f.what is "moved" or "later" || node(f.a) is not { } a || node(f.b) is not { } b) continue; var e = b.ins.FirstOrDefault(z => z.from == a);
            if (f.what == "tied") { if (e is null) { e = new DagEdge { from = a, to = b, kind = 0x80 }; a.outs.Add(e); b.ins.Add(e); } else e.kind |= 0x80; }
            else if (e is not null) { e.kind &= ~MEMORY; if (e.kind == 0) { a.outs.Remove(e); b.ins.Remove(e); mend(g, a, b); } }
        }
        var s = new Stretch(m, g, saves); var w = new See(); var goal = target; int k = 0; s.look = (n, wait) => { if (goal is null || w.at >= 0) return; if (k < goal.Count && goal[k] == n.at.p) { k++; return; } w.at = k; w.took = n; w.nodes = g.nodes; w.ready = [.. s.waiting]; w.cycle = s.now; w.wait = wait; w.issued = [.. g.nodes.Where(q => q.issued && q != n)]; w.state = g.nodes.ToDictionary(q => q, q => ((long)q.early, (long)q.now)); };
        var z = s.order(m.tu(last)); end = z.p; see = w; var o = new List<long>(); for (var x = m.tu(last).next; ; x = x.next) { o.Add(x.p); if (x == z) break; if (x.next.no || o.Count > 100000) throw new InvalidOperationException("stretch without end: order"); } return o;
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

    Answer search(long first, long tail, long last, List<Tu> saves, List<long> goal, (Dictionary<long, byte[]>, long) keep, int depth, bool cuts) {
        // a mark that ends the stretch explains almost any order, so it is asked for only when nothing else does
        target = goal; tried.Clear(); var A = new Answer { size = goal.Count, first = m.tu(first) }; long tries = 0;
        (int at, See see) go(List<Fact> F) { tries++; try { var L = trial(first, tail, last, saves.ToList(), F, out var see, out _); int k = 0; while (k < L.Count && L[k] == goal[k]) k++; return (k, see); } catch (Exception e) when (e is NotImplementedException or ArgumentException or InvalidOperationException or MemoryError) { return (-1, new See()); } finally { m.reset(keep); } }
        var beam = new List<(List<Fact> F, int at, See see)>(); var (k0, s0) = go([]); beam.Add(([], k0, s0)); A.right = k0; if (k0 == goal.Count) { A.solved = true; A.left = "registers"; target = null; return A; } string why0 = say(s0, goal); var seen = new HashSet<string>();
        if (env("SW_SAY") == "2" && s0.at >= 0) { string n(DagNode? x) => x is null ? "none" : x.none ? "point" : $"#{x.number} op {x.at.op:x} line {x.at.line} place {(goal.IndexOf(x.at.p) is var i ? i : -1)}"; Console.Error.WriteLine($"at {s0.at}: wanted {n(s0.nodes.FirstOrDefault(x => !x.none && x.at.p == goal[s0.at]))}, taken {n(s0.took)}; {why0}"); foreach (var x in s0.nodes) Console.Error.WriteLine($"   {n(x)}{(x.none ? "" : $" weight {s0.state.GetValueOrDefault(x).now:x} from {string.Join(",", x.ins.Where(e => !e.from.none).Select(e => e.from.number + ":" + e.kind.ToString("x")))}")}"); foreach (var f in ideas(s0, goal, true)) { var (k, z) = go([f]); Console.Error.WriteLine($"   idea {f.what} #{s0.nodes.FirstOrDefault(x => !x.none && x.at.p == f.a)?.number} #{s0.nodes.FirstOrDefault(x => !x.none && x.at.p == f.b)?.number} -> {k}"); } tried.Clear(); }
        for (int d = 0; d < depth && !A.solved; d++) {
            var next = new List<(List<Fact> F, int at, See see)>();
            foreach (var (F, at, see) in beam) foreach (var f in ideas(see, goal, !cuts || F.Any(q => q.what == "cut"))) {
                var G = F.Append(f).ToList(); if (!seen.Add(string.Join(" ", G.Select(q => $"{q.what} {q.a} {q.b}").Order())) || tries > 600 || enough()) continue; var (k, s) = go(G); if (k == goal.Count && d == 0) { A.alone.Add(f); A.solved = true; A.facts = [A.alone[0]]; A.right = k; continue; } if (k == goal.Count) { A.solved = true; A.facts = G; A.right = k; A.tries = tries; A.left = why0; target = null; return A; }
                if (k > at) next.Add((G, k, s));
            }
            beam = [.. next.OrderByDescending(q => q.at).Take(5)]; if (beam.Count > 0 && beam[0].at > A.right) { A.right = beam[0].at; A.facts = beam[0].F; } if (beam.Count == 0) break;
        }
        A.left = why0; A.tries = tries; target = null; return A;
    }
    /// <summary>why the wanted instruction was not taken, by the rules of SchSelectInstrs</summary>
    string say(See s, List<long> goal) {
        if (s.at < 0) return "same"; var t = s.nodes.First(n => !n.none && n.at.p == goal[s.at]); var o = s.took; var B = t.ins.Where(e => !s.issued.Contains(e.from) && e.breaks == 0 && e.from != t).ToList();
        if (!s.ready.Contains(t) && B.Count == 0) return "held back: " + string.Join("+", t.ins.Where(e => !s.issued.Contains(e.from) && e.from != t).Select(e => $"{(e.from.none ? "point" : e.from.point ? "point" : $"{e.from.at.op:x}")} kind {e.kind:x} breaks {e.breaks}").Distinct().Order().Take(3)) + (s.issued.Contains(t) ? " taken already" : "");
        if (!s.ready.Contains(t)) return "waits for " + string.Join("+", B.Select(e => (e.kind & MEMORY) != 0 && (e.kind & 7) == 0 ? "memory" : (e.kind & 1) != 0 ? "value" : (e.kind & 6) != 0 ? "register again" : "program").Distinct().Order());
        if (s.state[t].early > s.cycle + s.wait) return "not ready in time"; return s.state[o].now == s.state[t].now ? "same weight, later in the list" : (s.state[o].now >> 5) == (s.state[t].now >> 5) ? "less weight: small marks" : (s.state[o].now >> 10) == (s.state[t].now >> 10) ? "less weight: height" : (s.state[o].now >> 15) == (s.state[t].now >> 15) ? "less weight: users" : "less weight: load or compare";
    }
    /// <summary>changes that could let the wanted instruction be taken here</summary>
    IEnumerable<Fact> ideas(See s, List<long> goal, bool cutting) {
        if (s.at < 0 || s.at >= goal.Count) yield break; var t = s.nodes.FirstOrDefault(n => !n.none && n.at.p == goal[s.at]); var o = s.took; if (t is null || o.none) yield break;
        foreach (var e in t.ins) if (!e.from.none && (e.kind & MEMORY) != 0 && (e.kind & 7) == 0) yield return new("free", e.from.at.p, t.at.p);
        if (o.number < t.number && !Between(s, o, t)) yield return new("moved", t.at.p, o.at.p);
        // the taken one cannot be passed: what is wanted needs something in between.  Then the taken one stands further behind, in front of nothing that needs it
        if (o.number < t.number) { int g = goal.IndexOf(o.at.p); var b = s.nodes.Where(n => !n.none && n.number > o.number && goal.IndexOf(n.at.p) is var k && k >= 0 && k < g).MaxBy(n => n.number); if (b is not null && !s.nodes.Any(n => !n.none && n.number > o.number && n.number <= b.number && n.ins.Any(e => e.from == o))) yield return new("later", o.at.p, b.at.p); }
        foreach (var e in o.outs) if (!e.to.none && (e.kind & MEMORY) != 0 && (e.kind & 7) == 0) yield return new("free", o.at.p, e.to.at.p);
        foreach (var n in s.nodes) if (!n.none && !s.issued.Contains(n) && n != o && n != t && n.number < o.number && may(n, o) && !o.ins.Any(e => e.from == n)) yield return new("tied", n.at.p, o.at.p);
        if (t.number < o.number && may(t, o) && !o.ins.Any(e => e.from == t)) yield return new("tied", t.at.p, o.at.p);
        foreach (var n in s.nodes) if (!n.none && !s.issued.Contains(n) && n != t && n.number > t.number && may(t, n) && !n.ins.Any(e => e.from == t)) yield return new("tied", t.at.p, n.at.p);
        foreach (var n in s.nodes.Where(q => !q.none && !s.issued.Contains(q) && q != t && q != o)) foreach (var e in n.ins) if (!e.from.none && !s.issued.Contains(e.from) && (e.kind & MEMORY) != 0 && (e.kind & 7) == 0) yield return new("free", e.from.at.p, n.at.p);
        if (tried.Add("own")) foreach (var f in owns(s.nodes)) yield return f;
        if (!cutting) { var A = s.nodes.Where(n => !n.none).Select(n => n.at.p).ToList(); int lead = goal.Count - A.Count; var left = new HashSet<long>(); int open = 0; if (lead == 0) for (int i = 0; i < A.Count - 1; i++) { foreach (long p in new[] { A[i], goal[i] }) if (!left.Remove(p)) left.Add(p); open = left.Count; if (open == 0) yield return new("cut", A[i], A[i + 1]); } }
    }
    /// <summary>does `t` need something that stands between the two (then it cannot stand in front of `o`)</summary>
    static bool Between(See s, DagNode o, DagNode t) { var need = new HashSet<DagNode>(); var S = new Stack<DagNode>(); S.Push(t); while (S.Count > 0) foreach (var e in S.Pop().ins) if (!e.from.none && e.from.number >= o.number && need.Add(e.from)) S.Push(e.from); return need.Count > 0; }
}
