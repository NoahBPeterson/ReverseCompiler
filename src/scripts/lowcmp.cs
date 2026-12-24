namespace scripts;

/// <summary>lowcmp OUT OLD|- [SAMPLE..]: best straight rows (all lifter axes, no search) -> compared with an earlier run (runs/low/OLD.json)</summary>
public static class lowcmp {
    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        string P = rcpath.in_project("runs/low/"); double t0 = time();
        var old = argv[1] != "-" ? Json.obj(P + argv[1] + ".json") : new();
        var A = list(old.Keys);
        foreach (var nm in argv.Cut(2)) A.Extend(nm.StartsWith("t42") ? rcprint.sample(nm) : rcbench.sample(nm));
        A = once(A);
        var N = new Dict<string, (Val n, Val h)>();
        foreach (var x in Pool.map("scripts.lowall.one", sorted(A, a => -(rctruth.size_of(a) ?? 0)).Select(a => (object?)a), 2)) N[(string)x[0]] = (x[1], x[2]);
        Json.dump(new Obj(N.Items.Select(q => (q.k, Val.Of(new Lst<Val> { q.v.n, q.v.h })))), P + argv[0] + ".json");
        var c = N.Where(old.Has).Select(a => new Tup(old[a][0], N[a].n, a, N[a].h)).ToLst();
        long f(Val x) => x.IsNone ? 1 << 20 : (long)x;
        print(F("%d functions, %.0f s; exact straight: %d, of the old ones: old %d new %d", N.Count, time() - t0, N.Values.Count(x => x.n == 0), c.Count(x => x[0] == 0), c.Count(x => x[1] == 0)));
        print("better", sorted(c.Where(x => f(x[1]) < f(x[0])).Select(x => x.Cut(0, 3)), x => str(x))); print("worse", c.Where(x => f(x[1]) > f(x[0])).ToLst());
    }
}
