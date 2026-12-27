namespace scripts;

/// <summary>chkups N SEED [RUN]: 16-byte accesses to the local area by unaligned moves: how often, at which offsets, alone or next to aligned ones, exact or not, and the object the lifter puts them into</summary>
public static class chkups {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var L = new rclow.Lift(a, new Obj()); var (floor, area, C) = rcframe.cells(L);
                var A = new Dict<long, (long un, long al)>();
                foreach (var b in L.fn.blocks)
                    for (long k = b.start; k < b.end; k++)
                        foreach (var p in L.ins[k].ops)
                            if (p.k == "m" && p.w == 128 && L.soff(p, k) is long at && floor <= at && at < 0 && !L.saves.Has(at)) {
                                bool u = L.ins[k].mn!.StartsWith("movup", "movdqu"); var q = A.Get(at, (0, 0));
                                A[at] = (q.un + (u ? 1 : 0), q.al + (u ? 0 : 1));
                            }
                foreach (var (at, q) in A.Items)
                    if (q.un > 0) { long e = L.objs.Keys.Where(x => x <= at && at < x + L.objs[x]).Select(x => (long?)x).FirstOrDefault() ?? 1; o.Add(new(a, at, q.un, q.al, mod(at + 8, 16), e, e < 0 ? L.objs[e] : 0, e < 0 ? L.algn.Get(e, 0) : 0, L.said.Has(e) ? 1 : 0)); }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "chk1_low3")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkups.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        long d(string q) => rows.Get(q, -1);
        var G = Q.GroupBy(q => (string)q[0]).ToLst();
        print("cells", Q.Count, "functions", G.Count, "exact", G.Count(g => d(g.Key) == 0));
        print("offset mod 16:", " ".Join(Q.GroupBy(q => (long)q[4]).Select(g => $"{g.Key}: {g.Count()}")), " also aligned moves on the cell:", Q.Count(q => (long)q[3] > 0));
        foreach (var g in G.OrderBy(g => d(g.Key)).ToLst().Cut(null, 80))
            print(F("%s rows %d  %s", g.Key, d(g.Key), " ".Join(g.Select(q => $"[{(long)q[1]} m{(long)q[4]} un{(long)q[2]} al{(long)q[3]} in {(long)q[5]}:{(long)q[6]}{((long)q[7] > 0 ? "a" + (long)q[7] : "")}]"))));
    }
}
