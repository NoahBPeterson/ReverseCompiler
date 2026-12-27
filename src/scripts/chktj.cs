namespace scripts;

/// <summary>chktj N SEED [RUN]: jumps out of a function (a last call that became a jump, LoFinalTryCallRetToJmp 1016cba0) with a store into a cell of the own fifth or later parameter in the same block that nothing reads
/// any more: the fifth or later argument of that call.  What is stored, rows of the first text</summary>
public static class chktj {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var L = new rclow.Lift(a, new Obj()); var I = L.ins;
                foreach (var b in L.fn.blocks) {
                    if (b.end <= b.start || I[b.end - 1].mn != "jmp" || b.succ.Count > 0) continue;
                    var W = new Set<long>(); var from = new Dict<string, long>(); string how = "";
                    for (long k = b.start; k < b.end - 1; k++) {
                        var x = I[k];
                        foreach (var p in x.ops.Skip(x.mn.StartsWith("mov") ? 1 : 0)) if (p.k == "m" && L.soff(p, k) is long r) W.Discard(r);
                        if (x.ops.Count == 2 && x.mn.StartsWith("mov") && x.ops[0].k == "m" && L.soff(x.ops[0], k) is long t && t >= 0x28) {
                            W.Add(t);
                            how += (x.ops[1].k == "i" ? "constant" : from.TryGet(x.ops[1].reg ?? "", out long e) ? (e == t ? "same cell" : "other cell") : "value") + x.ops[0].w / 8 + " ";
                        }
                        if (x.ops.Count > 0 && x.ops[0].k == "r") { from.Pop(x.ops[0].reg!, 0); if (x.ops.Count == 2 && x.mn.StartsWith("mov") && x.ops[1].k == "m" && L.soff(x.ops[1], k) is long s && s >= 0x28) from[x.ops[0].reg!] = s; }
                    }
                    if (W.Count > 0) o.Add(new(a, how.Trim(), W.Count));
                }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "chk1_gh")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chktj.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        long d(string q) => rows.Get(q, -1);
        var F = new Set<string>(Q.Select(q => (string)q[0]));
        print("jumps", Q.Count, "functions", F.Count, "exact", F.Count(q => d(q) == 0));
        foreach (var g in Q.GroupBy(q => (string)q[1]).OrderByDescending(g => g.Count()))
            print(Fmt.F("%4d  %-40s %s", g.Count(), g.Key, " ".Join(g.ToLst().Cut(null, 12).Select(q => $"{q[0]}:{d((string)q[0])}"))));
    }
}
