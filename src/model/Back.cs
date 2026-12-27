namespace model;

/// <summary>The way back. A backward step gives, for the list behind a pass, a list in front of it that the pass turns into the same result; what the pass has destroyed stays open and is said with it.
/// First question for every pass: is its own output such a list? (`PV_TWICE=1 rc prove PASS ..`: the model of the pass runs twice.) These classes ask it for several passes at once</summary>
/// <summary>behind the frame's code: flow, final lowering, late optimizer, flow again, clean-up and scheduler</summary>
public static class TailBehindFrame { public const long at = 0x10091c10; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 4, 8); }
/// <summary>the same without the first flow steps: from the final lowering on</summary>
public static class TailFromFinish { public const long at = 0x10091c90; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 5, 8); }
/// <summary>the last flow steps, clean-up and scheduler</summary>
public static class TailFromFlow { public const long at = 0x100486d0; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 6, 8); }
/// <summary>The register allocator on its own result with the registers taken away again: does the list behind it, every value a variable without a register, get the same registers once more? (dop2_GlobalRegAlloc 1016a620, NColor 10066390)</summary>
public static class RegistersAgain {
    public const long at = 0x1016a620; public const string until = "dop2_GlobalRegAlloc:leave"; public const bool chain = true;
    static void operands(Mem m, Action<Tu> f) { void leaf(Tu o) { if (o.no) return; f(o); if (o.kind is 5 or 6) { leaf(o.@base); leaf(o.index); } } foreach (var x in m.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) leaf(o); }
    public static void run(Mem m) {
        var tied = new Dictionary<long, long>(); operands(m, o => { if (o.kind == 1 && m.u32(o.p + 0x28) is var r && r != 0) tied[o.sym.p] = r; });      // arguments, results, shift counts: their registers stand in the list already
        dop2_GlobalRegAlloc.run(m);
        operands(m, o => { if (o.kind == 1 && o.cls != 9 && o.sym.cls is 3 or 4 or 5) m.w32(o.p + 0x28, tied.GetValueOrDefault(o.sym.p)); });
        dop2_GlobalRegAlloc.run(m);
    }
}
/// <summary>Schedule 100bf7e0 backwards. The scheduler takes the ready instruction of the highest priority and, among equal ones, the one that stood first (SchAddToReadyList 100e5ea0); the priorities follow from the dependences alone. So every choice
/// of the result says "this one stood in front of that one", and an order that fulfils all of it gives the same result again. What stays open: every other order that does. Found by trying: the first place where the result differs names the pair</summary>
public static class ScheduleBack {
    public const long at = 0x100bf7e0; public const string until = "Schedule:leave";
    public static void run(Mem m) { Schedule.run(m); back(m); Schedule.run(m); }
    /// <summary>puts an order in front of the scheduler in the place of the scheduled list</summary>
    public static void back(Mem m) {
        Schedule.initialize(m); var P = new Schedule.Edges(m); var last = m.first; while (last.op != Schedule.PROLOGUE) last = last.next; var x = last.next;
        while (x.op != Schedule.END) { var first = x; var tail = Schedule.end(first); x = tail.next; if (Schedule.worth(first, tail)) tail = stretch(m, P, last, first, tail); Schedule.tie(last, first = last.next); last = tail; }
        Schedule.tie(last, x); P.restore();
    }
    static Tu stretch(Mem m, Schedule.Edges P, Tu last, Tu first, Tu tail) {
        var want = new List<Tu>(); for (var t = first; ; t = t.next) { want.Add(t); if (t == tail) break; } var next = tail.next; var A = want.ToList(); var seen = new HashSet<string>();
        void link(List<Tu> L) { var p = last; foreach (var t in L) { Schedule.tie(p, t); p = t; } Schedule.tie(p, next); }
        List<Tu> forward(List<Tu> L) {                    // what the scheduler makes of an order; the memory stays as it was
            link(L); var keep = m.mark(); var got = new List<Tu>(); var z = new Stretch(m, new Dag(m, L[0], L[^1], true), P.saves).order(last); for (var t = last.next; ; t = t.next) { got.Add(t); if (t == z || got.Count > want.Count) break; } m.reset(keep); return got;
        }
        int same(List<Tu> got) { int i = 0; while (i < want.Count && i < got.Count && got[i] == want[i]) i++; return i; }
        int reached = 0;
        for (int k = 0; k < 400; k++) {
            if (!seen.Add(string.Join(",", A.Select(t => t.p)))) break;
            var got = forward(A); int i = reached = same(got); if (i == want.Count) { m.hit(k == 0 ? "order: the result itself" : "order: found"); return A[^1]; } if (i >= got.Count) { m.hit("order: something left the stretch"); break; }
            int px = A.IndexOf(got[i]), py = A.IndexOf(want[i]); if (py < px) break;
            var early = want.Take(i + 1).ToHashSet(); var move = A.Skip(px).Take(py - px + 1).Where(early.Contains).ToList(); A = [.. A.Take(px), .. move, .. A.Skip(px).Where(t => !move.Contains(t))];
        }
        // the priorities themselves are others: they hold the number of dependences, and which of them the graph writes down depends on the order (DagBuildGraph 100e29e0). One instruction after the other to another place, as long as nothing it depends on is passed
        link(want); var after = new Dictionary<Tu, HashSet<Tu>>(); { var keep = m.mark(); var g = new Dag(m, first, tail, true); foreach (var n in g.nodes) if (!n.none) after[n.at] = n.outs.Where(e => !e.to.none).Select(e => e.to.at).ToHashSet(); m.reset(keep); }
        bool may(Tu a, Tu b) => !(after.TryGetValue(a, out var S) && S.Contains(b));      // b directly behind a may go in front of it
        A = want.ToList(); reached = same(forward(A)); seen.Clear(); int tries = 0;
        for (bool on = true; on && tries < 3000;) {
            on = false; var best = A; int far = reached;
            for (int a = 0; a < A.Count && tries < 3000; a++) foreach (int way in new[] { -1, 1 }) {
                    var L = A.ToList(); int c = a; while (c + way >= 0 && c + way < L.Count && Math.Abs(c - a) < 12 && (way < 0 ? may(L[c - 1], L[c]) : may(L[c], L[c + 1]))) {
                        (L[c], L[c + way]) = (L[c + way], L[c]); c += way; if (!seen.Add(string.Join(",", L.Select(t => t.p)))) continue; tries++; int i = same(forward(L));
                        if (i == want.Count) { m.hit("order: found with other dependences"); link(L); return L[^1]; } if (i > far) { far = i; best = L.ToList(); on = true; }
                    }
                }
            A = best; reached = far;
        }
        m.hit("order: none found");
        link(want); return tail;
    }
}
