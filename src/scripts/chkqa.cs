namespace scripts;

/// <summary>chkqa N SEED [RUN]: conditional moves with an address constant in one of their registers (QuesTryCMovPattern 100468b0, AddrModes 10062620), by the kind of both sides</summary>
public static class chkqa {
    static string kind(rclow.Lift L, rcfn.Op o, long k) {
        if (o.k == "m") return "mem";
        for (long j = k - 1; j >= L.B0[L.blk[k]].start; j--) {
            var x = L.ins[j];
            if (!L.written(x).Contains(o.reg!)) continue;
            if (x.mn == "lea") return x.ops[1].@base == "rip" ? L.iscode(x.ops[1].target!.Value) ? "code" : "global" : L.soff(x.ops[1], j) is not null && x.ops[1].index is null ? "frame" : "lea";
            return x.mn == "xor" || x.ops.Count > 1 && x.ops[1].k == "i" ? "const" : x.ops.Count > 1 && x.ops[1].k == "m" ? "load" : "other";
        }
        return "in";
    }
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                foreach (long k in range(L.ins.Count)) {
                    var x = L.ins[k];
                    if (!x.mn.StartsWith("cmov") || x.ops[0].w != 64) continue;
                    string d = kind(L, x.ops[0], k), s = kind(L, x.ops[1], k);
                    if (!(d is "global" or "frame" or "code" || s is "global" or "frame" or "code")) continue;
                    var b = L.B0[L.blk[k]];
                    bool ret = x.ops[0].reg == "rax" && L.ins[b.end - 1].mn == "ret" && !range(k + 1, b.end).Any(j => L.written(L.ins[j]).Contains("rax") || L.ins[j].mn == "call");
                    o.Add(new(a, d, s, ret, hex(x.addr), x.text));
                }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = new Lst<string>(game.pick(int64(argv[0]), int64(argv[1])).Select(f => hex(f.va)));
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkqa.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_qa.json"));
        foreach (var g in Q.GroupBy(q => $"target {(string)q[1],-7} source {(string)q[2],-7} {((bool)q[3] ? "returned" : "")}").OrderByDescending(g => g.Count())) {
            var S = g.ToLst();
            long d(Val q) => rows.Get((string)q[0], -1);
            print(F("%-46s %4d  exact %3d  missed %3d  %s", g.Key, S.Count, S.Count(q => d(q) == 0), S.Count(q => d(q) != 0), " ".Join(S.Where(q => d(q) != 0).Select(q => (string)q[0] + ":" + d(q)).Take(7))));
        }
    }
}
