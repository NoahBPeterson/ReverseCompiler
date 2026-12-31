namespace scripts;
using model;

/// <summary>unsched SAMPLE|ADDR.. out=NAME: for known functions every stretch the scheduler works on, the order in front of Schedule 100bf7e0 and behind it, with the edges of DagBuildGraph 100e29e0 that the finished order gives.
/// A test set for the way back from the machine code's order to the order of the list: it says how near an order comes, never what the source has to be</summary>
public static class unsched {
    static string leaf(Tu o) => o.no ? "" : o.kind switch { 1 => ColorWhy.name(o.phys) + ":" + o.size, 2 => $"[s{o.sym.off}]:{o.size}", 3 or 4 => "&", 5 or 6 => (o.kind == 5 ? "&" : "") + $"[{(o.@base.no ? "" : o.@base.kind == 1 ? ColorWhy.name(o.@base.phys) : "s")}{(o.index.no ? "" : "+" + ColorWhy.name(o.index.phys))}+{o.disp}]:{o.size}", 7 => "#", _ => "?" };
    static string line(Tu x) => $"{x.op:x} {string.Join(",", x.dsts().Where(o => (o.fl & 0x80) == 0 || o.kind != 1).Select(leaf))} <- {string.Join(",", x.srcs().Where(o => (o.fl & 0x80) == 0 || o.kind != 1).Select(leaf))}";
    static List<Val>? stretches(string text, IEnumerable<string> flags, string name) {
        List<Val>? L = null; var t = new rctrace.Tracer();
        t.on(0x100bf7e0, (q, c) => {
            if (L is not null) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; L = [];
            var before = new List<long>(); var y = m.first; while (y.op != Schedule.PROLOGUE) y = y.next; for (y = y.next; y.op != Schedule.END; y = y.next) before.Add(y.p); var rank = before.Select((p, i) => (p, i)).ToDictionary(z => z.p, z => z.i);
            Schedule.initialize(m); var P = new Schedule.Edges(m); var last = m.first; while (last.op != Schedule.PROLOGUE) last = last.next; var x = last.next;
            while (x.op != Schedule.END) {
                var first = x; var tail = Schedule.end(first); x = tail.next; if (!Schedule.worth(first, tail)) { Schedule.tie(last, first); last = tail; continue; }
                // of two that weigh the same the one in front in the list is taken: every such choice says an order
                var ties = new List<(long, long)>(); var back = last; var z = new Stretch(m, new Dag(m, first, tail, true), P.saves); z.look = (n, wait) => { foreach (var r in z.waiting) if (r != n && !r.none && !n.none && r.now == n.now && z.could(r)) ties.Add((n.at.p, r.at.p)); }; last = z.order(last); m.w32(last.p + 4, 0);
                var N = new List<Tu>(); for (var w = back.next; ; w = w.next) { N.Add(w); if (w == last) break; } var I = N.Where(w => w.instr && rank.ContainsKey(w.p)).ToList(); if (I.Count < 8) continue;
                var at = I.Select((w, i) => (w.p, i)).ToDictionary(w => w.p, w => w.i); var E = new Lst<object?>(); var keep = m.mark(); Schedule.tie(last, x); var H = new Dictionary<int, DagNode>();
                foreach (var n in new Dag(m, N[0], last, true).nodes) if (!n.none && at.TryGetValue(n.at.p, out int a)) foreach (var e in n.outs) if (!e.to.none && at.TryGetValue(e.to.at.p, out int b)) E.Add(new Lst<object?>([(long)a, (long)b, e.kind])); m.reset(keep);
                var o = new Obj(); o["at"] = (long)L.Count; o["was"] = Val.Of(new Lst<object?>(I.Select(w => (object?)(long)rank[w.p]))); o["ops"] = Val.Of(new Lst<object?>(I.Select(w => (object?)line(w)))); o["edges"] = Val.Of(E);
                o["ties"] = Val.Of(new Lst<object?>(ties.Where(w => at.ContainsKey(w.Item1) && at.ContainsKey(w.Item2)).Select(w => (object?)new Lst<object?>([(long)at[w.Item1], (long)at[w.Item2]])))); L.Add(Val.Of(o));
            }
            return 1;
        }, (q, c, s) => { }); t.run(text, new Lst<string>(flags), timeout: 60); return L;
    }
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]);
        try { var d = rcprint.truth_cap(a); if (d?.name is null) return null; if (stretches(d.text, d.flags, d.name) is { } L) res["stretches"] = Val.Of(new Lst<Val>(L)); } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    /// <summary>the source line of every instruction, in the order behind Schedule 100bf7e0</summary>
    static void lines(string text, Lst<string> flags) {
        List<long>? L = null; var t = new rctrace.Tracer();
        t.on(0x100bf7e0, (q, c) => 1, (q, c, s) => { var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return; L = []; for (var x = m.first; !x.no && x.op != Schedule.END; x = x.next) if (x.instr) L.Add(x.line); }); t.run(text, flags, timeout: 60); print(string.Join(" ", L ?? []));
    }
    public static void main(Lst<string> argv) {
        if (argv[0] == "lines") { lines(System.IO.File.ReadAllText(argv[1]), new Lst<string>(argv.Skip(2))); return; }
        var S = argv.Where(x => !x.Contains('=')).SelectMany(n => n.StartsWith("0x") ? [n] : rcprint.sample(n)).Distinct().ToList(); string name = argv.First(x => x.StartsWith("out="))[4..]; var all = new List<Obj>(); foreach (var z in Pool.map("scripts.unsched.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o))))); print($"{all.Count} functions, {all.Count(o => o.Get("stretches").As<object>() is not null)} with stretches");
    }
}
