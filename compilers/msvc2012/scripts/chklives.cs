namespace scripts;

/// <summary>chklives N SEED [RUN]: frame objects (more than one cell, address handed out) whose bytes are written anew while nothing of the old contents is read any more: number of lives, with the rows of the run
/// chklives show ADDR ..: the lives of every object of a function</summary>
public static class chklives {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var L = new rclow.Lift(a, new Obj());
                foreach (var (e, z) in L.objs.Items) {
                    if (e >= 0) continue;
                    var V = L.lives(e, z);
                    if (V.Count > 1) o.Add(new(a, e, z, V.Count, V.SelectMany(q => q).Count(t => t.kind == 'e'), V.Max(q => q.Count), V.Sum(q => q.Count)));
                }
            } catch (Exception x) { o.Add(new(a, 0, 0, 0, 0, 0, 0, x.GetType().Name + " " + x.Message)); }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        if (argv[0] == "show") {
            foreach (string a in argv.Cut(1)) {
                var L = new rclow.Lift(a, new Obj());
                foreach (var (e, z) in L.objs.Items)
                    foreach (var (i, g) in enumerate(L.lives(e, z)))
                        print(F("%s object %d size %d life %d: %s", a, e, z, i, " ".Join(g.Select(t => $"B{t.b}.{t.p}{t.kind}{(t.kind == 'e' ? "" : $"{t.off - e}:{t.n}")}"))));
            }
            return;
        }
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "chk1_low3")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chklives.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_lives.json"));
        long d(string q) => rows.Get(q, -1);
        var bad = Q.Where(q => (long)q[3] == 0).ToLst();
        print("errors", bad.Count, " ".Join(bad.GroupBy(q => (string)q[7]).Select(g => $"{g.Count()} {g.Key}").ToLst().Cut(null, 5)));
        var G = Q.Where(q => (long)q[3] > 1).GroupBy(q => (string)q[0]).ToLst();
        print("functions", G.Count, "exact", G.Count(g => d(g.Key) == 0), "missed", G.Count(g => d(g.Key) != 0));
        foreach (var g in G.Where(g => d(g.Key) != 0).OrderBy(g => d(g.Key)).ToLst().Cut(null, 60))
            print(F("%s rows %d  %s", g.Key, d(g.Key), " ".Join(g.Select(q => $"[{(long)q[1]}:{(long)q[2]} lives {(long)q[3]} addr {(long)q[4]} max {(long)q[5]} of {(long)q[6]}]"))));
    }
}
