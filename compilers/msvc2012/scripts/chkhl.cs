namespace scripts;

/// <summary>chkhl N SEED [RUN]: cells of the fifth and later parameters that are loaded into a register and filled again with the same value in one block: a local in the home of the parameter when the load
/// stands on every way (MdmFlagUnsafeForStackPackParams 10072750), else the parameter itself, a volatile one.  Widths, on every way or not, taken by `homelocal` or not, rows of the first text</summary>
public static class chkhl {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var L = new rclow.Lift(a, new Obj()); var I = L.ins; var done = new Set<long>();
                foreach (var b in L.fn.blocks) {
                    var has = new Dict<string, (long at, long w)>();
                    for (long k = b.start; k < b.end; k++) {
                        var x = I[k];
                        if (x.mn.StartsWith("call")) { has.Clear(); continue; }
                        bool mov = x.ops.Count == 2 && x.mn.StartsWith("mov");
                        if (mov && x.ops[0].k == "m" && x.ops[1].k == "r" && L.soff(x.ops[0], k) is long t && t >= 0x28 && has.TryGet(x.ops[1].reg!, out var q) && q.at == t && q.w == x.ops[0].w && done.Add(t))
                            o.Add(new(a, t, fdiv(q.w, 8), L.everyway(b.idx) ? 1 : 0, L.homelocals, L.homed.Has(t) ? 1 : 0));
                        if (x.ops.Count == 0 || x.ops[0].k != "r") continue;
                        has.Pop(x.ops[0].reg!, (0, 0));
                        if (mov && x.ops[1].k == "m" && L.soff(x.ops[1], k) is long e && e >= 0x28) has[x.ops[0].reg!] = (e, x.ops[1].w);
                    }
                }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "chk1_gh")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkhl.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        print("cells", Q.Count, "functions", new Set<string>(Q.Select(q => (string)q[0])).Count);
        foreach (var g in Q.GroupBy(q => $"{(long)q[2]} bytes, {((long)q[3] != 0 ? "on every way" : "on some ways")}, homelocal {((long)q[4] != 0 ? "yes" : "no")}{((long)q[5] != 0 ? ", still a home" : "")}").OrderByDescending(g => g.Count()))
            print(F("%4d  %s   %s", g.Count(), g.Key, " ".Join(g.ToLst().Cut(null, 12).Select(q => $"{q[0]}:{rows.Get((string)q[0], -1)}"))));
    }
}
