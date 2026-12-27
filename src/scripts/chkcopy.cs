namespace scripts;

/// <summary>chkcopy N SEED [RUN]: struct copies inside the frame through xmm registers (CgiMemcpy 10152e80, CgiUnrollBlockIntrin 10151a10, CgiUnrollXMMBlockIntrin 10153030): a cell read into xmm and stored into another cell
/// of the frame, joined where the distance is the same.  How many functions, exact and missed, by the sizes of the pieces; copies of an object onto itself apart</summary>
public static class chkcopy {
    /// <summary>[from, to, width] in the order of the stores; the register is not written in between and both stand in one block</summary>
    public static Lst<(long from, long to, long w, long at)> pairs(rclow.Lift L) {
        var o = new Lst<(long, long, long, long)>();
        foreach (var b in L.fn.blocks) {
            var has = new Dict<string, (long at, long w)>();
            for (long k = b.start; k < b.end; k++) {
                var x = L.ins[k];
                if (x.ops.Count == 2 && x.mn.StartsWith("mov") && x.ops[0].k == "r" && x.ops[0].reg.StartsWith("xmm") && x.ops[1].k == "m" && L.soff(x.ops[1], k) is long e && !L.saves.Has(e)) { has[x.ops[0].reg] = (e, x.ops[1].w / 8); continue; }
                if (x.ops.Count == 2 && x.mn.StartsWith("mov") && x.ops[0].k == "m" && x.ops[1].k == "r" && x.ops[1].reg is string r && has.TryGet(r, out var h) && L.soff(x.ops[0], k) is long t && x.ops[0].w / 8 == h.w) { o.Add((h.at, t, h.w, k)); continue; }
                if (x.mn.StartsWith("call")) { has.Clear(); continue; }
                if (x.ops.Count > 0 && x.ops[0].k == "r") has.Pop(x.ops[0].reg, (0, 0));
            }
        }
        return o;
    }
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var L = new rclow.Lift(a, new Obj()); var P = pairs(L);
                if (P.Count == 0) continue;
                var ints = new Set<long>();
                for (int k = 0; k < L.ins.Count; k++) {
                    var x = L.ins[k];
                    if (x.mn == "mov" && x.ops.Count == 2 && x.ops[0].k == "m" && x.ops[0].w == 64 && L.soff(x.ops[0], k) is long e) ints.Add(e);
                }
                foreach (var g in P.GroupBy(p => p.to - p.from)) {
                    var Q = sorted(new Set<(long from, long w)>(g.Select(p => (p.from, p.w))), q => q.from); var run = new Lst<(long from, long w)>();
                    void put() {
                        if (run.Count == 0) return;
                        long lo = run[0].from, z = run[-1].from + run[-1].w - lo;
                        bool gen = run.Any(q => ints.Any(e => q.from <= e && e < q.from + q.w));
                        o.Add(new(a, g.Key == 0 ? "self" : "copy", "+".Join(run.Select(q => str(q.w))), z, gen ? 1 : 0, lo, lo + g.Key));
                        run.Clear();
                    }
                    foreach (var q in Q) { if (run.Count > 0 && run[-1].from + run[-1].w != q.from) put(); run.Add(q); }
                    put();
                }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "chk1_gm")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkcopy.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_copies.json"));
        long d(string q) => rows.Get(q, -1);
        print("copies", Q.Count, "functions", new Set<string>(Q.Select(q => (string)q[0])).Count, "exact", new Set<string>(Q.Select(q => (string)q[0])).Count(q => d(q) == 0));
        foreach (var g in Q.GroupBy(q => $"{q[1]} {q[2]} {((long)q[4] > 0 ? "written by general registers" : "")}").OrderByDescending(g => g.Count()).ToLst().Cut(null, 40)) {
            var V = new Set<string>(g.Select(q => (string)q[0]));
            print(Fmt.F("%4d functions, %3d exact  %-60s %s", V.Count, V.Count(q => d(q) == 0), g.Key, " ".Join(sorted(V.Where(q => d(q) != 0), d).Cut(0, 6).Select(q => $"{q}:{d(q)}"))));
        }
    }
}
