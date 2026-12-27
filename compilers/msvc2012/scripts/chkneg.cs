namespace scripts;

/// <summary>chkneg N SEED [RUN]: `add r, -C` (C &gt; 0) of the bytes by the instruction that made r (setcc, lea, load ..), with the rows of the run</summary>
public static class chkneg {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h[0];
            try {
                var L = new rclow.Lift(a, new Obj()); var fn = L.fn; var I = L.ins;
                foreach (var b in fn.blocks)
                    foreach (long k in range(b.start, b.end)) {
                        var x = I[k];
                        if (x.mn is not ("add" or "sub") || x.ops[0].k != "r" || x.ops[0].reg == "rsp" || x.ops[1].k != "i" || x.ops[1].val >= 0 || x.ops[1].val == -128) continue;
                        string r = x.ops[0].reg!, maker = "block start";
                        for (long j = k - 1; j >= b.start; j--) {
                            if (!L.written(I[j]).Contains(r)) continue;
                            maker = I[j].mn; break;
                        }
                        o.Add(new(a, x.mn, maker, x.ops[0].w, hex(x.addr)));
                    }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = game.pick(int64(argv[0]), int64(argv[1])).Select(f => new Tup(hex(f.va), f.size)).ToLst();
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkneg.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_neg.json"));
        long d(Val q) => rows.Get((string)q[0], -1);
        foreach (var g in Q.GroupBy(q => $"{(string)q[1]} behind {(string)q[2],-12} {(long)q[3],3}").OrderByDescending(g => g.Count())) {
            var S = g.ToLst();
            print(F("%-32s %4d  exact %3d  missed %3d  %s", g.Key, S.Count, S.Count(q => d(q) == 0), S.Count(q => d(q) != 0), " ".Join(S.Where(q => d(q) != 0).OrderBy(d).Select(q => $"{(string)q[0]}:{d(q)}").ToLst().Cut(null, 6))));
        }
    }
}
