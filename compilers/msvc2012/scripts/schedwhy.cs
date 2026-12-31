namespace scripts;
using model;

/// <summary>schedwhy @LIST | FILE.json KEY,KEY.. (SW_FROM=FOLDER: the texts of a folder in place of the first texts) [n=N] [show=N] [out=NAME]: functions whose first text gives the right instructions in another order (FILE: key -> [[rows, size, address], ..]).  The scheduler is asked backwards (model.ScheduleWhy): which
/// facts in front of it have to be different so that the order of the machine code comes out.  Counted: stretches with another order, how many of them a small change explains, and of which kind; no known source is needed</summary>
public static class schedwhy {
    /// <summary>the text of a function compiled with a stop at the scheduler</summary>
    public static void stop(string text, IEnumerable<string> flags, long at, Action<Mem> act) {
        var t = new rctrace.Tracer(); bool done = false;
        t.on(at, (q, c) => { if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true; act(m); return 1; }, (q, c, s) => { });
        t.run(text, new Lst<string>(flags), timeout: 60); if (!done) throw new Exception("the function was not met");
    }
    static string leaf(Mem m, Tu o) => o.no ? "" : o.kind == 6 ? $"[{(o.msym.no ? "" : "s" + o.msym.id)}{(o.@base.no ? "" : "+" + (o.@base.sym.no ? "?" : o.@base.sym == o.@base.phys ? "r" + o.@base.phys.id : "v" + o.@base.sym.id + "=r" + o.@base.phys.id))}{(o.index.no ? "" : "+i")}+{o.disp}]{o.size}/{o.cls} set{o.aset}" : o.kind == 2 ? $"s{o.sym.id}.{o.size} class{o.sym.cls}" : "";
    static string place(Mem m, long p) { var x = m.tu(p); return $"{x.op:x} {string.Join(" ", x.dsts().Concat(x.srcs()).Select(o => leaf(m, o)).Where(q => q != ""))} line {x.line + m.u32(m.func + 0x48)}"; }
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string text = env("SW_FROM") is { Length: > 0 } sf ? read($"{sf}/{a}.cpp") : rcread.start(a); var fl = game.flags(a); var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn"); if (r.ok != true) { res["err"] = "text: " + (r.err ?? "").Cut(0, 100); return res; }
            bool filler(rccmp.GI g) => g.mn is "nop" or "int3" || g.mn.StartsWith("nop"); var O = r.O.Where(g => !filler(g)).ToList(); var G = r.G.Where(g => !filler(g)).ToList();
            var where = new Dictionary<string, Queue<int>>(); for (int i = 0; i < G.Count; i++) { if (!where.TryGetValue(G[i].key, out var q)) where[G[i].key] = q = new(); q.Enqueue(i); }
            var to = O.Select(g => where.TryGetValue(g.key, out var q) && q.Count > 0 ? q.Dequeue() : -1).ToList(); if (to.Contains(-1) || O.Count != G.Count) { res["err"] = "not the same instructions"; return res; }
            var S = new Lst<object?>(); string said = "";
            stop(text, fl, 0x100bf7e0, m => {
                var keep = m.mark(); Schedule.run(m); LoFinalRunAtEnd.run(m); var L = m.list().Where(x => x.instr).Select(x => x.p).ToList(); m.reset(keep);
                if (L.Count != O.Count) { said = $"instructions: model {L.Count}, text {O.Count}"; return; }
                var rank = new Dictionary<long, long>(); for (int i = 0; i < L.Count; i++) rank[L[i]] = to[i];
                var w = new ScheduleWhy(m, rank); w.run(); res["stretches"] = w.stretches; res["wrong"] = w.wrong;
                foreach (var z in w.answers) S.Add(new Obj([("size", z.size), ("right", z.right), ("solved", z.solved), ("why", z.left), ("tries", z.tries), ("alone", Val.Of(new Lst<object?>(z.alone.Select(q => (object?)new Lst<Val>([q.what, place(m, q.a), place(m, q.b)]))))), ("facts", Val.Of(new Lst<object?>(z.facts.Select(q => (object?)new Lst<Val>([q.what, place(m, q.a), place(m, q.b)])))))]));
            });
            if (said != "") res["err"] = said; res["answers"] = Val.Of(S); res["text"] = text;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); }
        return res;
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); var A = new List<object?>(); if (W[0].StartsWith("@")) A.AddRange(read(W[0][1..]).Words().Select(a => (object?)new Lst<Val>([a, rctruth.size(a)]))); else { var J = Json.loads(read(W[0])).As<Obj>()!; foreach (string k in W[1].Split(',')) foreach (var z in J[k].As<Lst<Val>>()!) A.Add(new Lst<Val>([z[2], z[1]])); }
        if (opt("n") is { } n) A = A.Take(int.Parse(n)).ToList(); int show = int.Parse(opt("show") ?? "0"); var all = new List<Obj>(); foreach (var z in Pool.map("scripts.schedwhy.f", A, game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        var bad = all.Where(o => o.Has("err")).ToList(); print($"{all.Count} functions, {bad.Count} without an answer: " + string.Join("; ", bad.GroupBy(o => o.Str("err").Cut(0, 60)).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}")));
        var T = all.Where(o => !o.Has("err")).ToList(); var Z = T.SelectMany(o => o["answers"].As<Lst<Val>>()!.Select(z => (o, z: z.As<Obj>()!))).ToList();
        print($"stretches with another order {Z.Count} in {T.Count(o => (long)o["wrong"] > 0)} functions; explained {Z.Count(q => (bool)q.z["solved"])}; functions with all of them explained {T.Count(o => (long)o["wrong"] > 0 && o["answers"].As<Lst<Val>>()!.All(z => (bool)z.As<Obj>()!["solved"]))}; none wrong {T.Count(o => (long)o["wrong"] == 0)}");
        foreach (var g in Z.GroupBy(q => ((bool)q.z["solved"] ? "explained: " + string.Join("+", q.z["facts"].As<Lst<Val>>()!.Select(x => (string)x[0]!).Order()) : "open") + " | " + q.z.Str("why")).OrderByDescending(g => g.Count()).Take(30)) { print($"{g.Count(),4} {g.Key}  {string.Join(" ", g.Take(3).Select(q => q.o.Str("addr")))}"); foreach (var q in g.Take(show)) foreach (var x in q.z["facts"].As<Lst<Val>>()!) print($"        {(string)x[0]!}: {(string)x[1]!}  |  {(string)x[2]!}"); }
        if (opt("out") is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
