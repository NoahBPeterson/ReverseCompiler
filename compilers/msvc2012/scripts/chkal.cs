namespace scripts;

/// <summary>chkal N SEED [RUN]: alignment of the frame objects the layout search has chosen: objects whose place needs MORE alignment than MdmSizeBasedAlignment 10197f60 gives their size (a hole in front of them),
/// objects with LESS, and cells of 16 bytes that do not stand at a multiple of 16</summary>
public static class chkal {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                var (floor, area, C) = rcframe.cells(L);
                foreach (var c in C) if (c.w == 16 && mod(c.off, 16) != 0) { o.Add(new(a, "odd16", c.off, 0, 0)); break; }
                var F = rcframe.fit(area, C, new Dict<long, long>(L.said.Items.Where(q => q.k < 0).Select(q => (q.k - floor, q.v))), best: 5);
                if (!Py.on(F)) continue;
                long end = 0;
                foreach (var (i, n, s, z, al) in F[0].Item2) {
                    long b = rcil2c.Printer.bysize(z), t = -fdiv(-end, b) * b;
                    if (al > b && t != s) o.Add(new(a, "more", s, z, al));
                    if (al < b) o.Add(new(a, "less", s, z, al));
                    end = s + z;
                }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        double t0 = time();
        var A = new Lst<string>(game.pick(int64(argv[0]), int64(argv[1])).Select(f => hex(f.va)));
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkal.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_al.json"));
        print(A.Count, F("functions, %d s", (long)(time() - t0)));
        foreach (var k in new[] { "odd16", "more", "less" }) {
            var S = Q.Where(q => q[1] == k).ToLst(); var N = S.Select(q => (string)q[0]).Distinct().ToLst();
            long d(string a) => rows.TryGet(a, out long v) ? v : -2;
            print(F("%-6s %4d objects in %d functions: exact %d", k, S.Count, N.Count, N.Count(a => d(a) == 0)));
            foreach (var q in S.OrderBy(q => d((string)q[0]) < 0 ? 1 << 20 : d((string)q[0])).Take(25)) print("   ", q[0], "rows", d((string)q[0]), "at", q[2], "size", q[3], "align", q[4]);
        }
    }
}
