namespace scripts;

/// <summary>chkcross N SEED [RUN]: the places the lifter takes for a crossed choice (FgCrossJumpRemove 100b58e0), by the kind of the two arms</summary>
public static class chkcross {
    static string kind(rcfn.Ins x) {
        string s = x.mn == "xor" && x.ops[1].k == "r" && x.ops[1].reg == x.ops[0].reg ? "zero" : x.mn == "lea" ? "lea" : x.ops[1].k == "m" ? "load" : x.ops[1].k == "i" ? "const" : x.mn == "mov" ? "copy" : x.mn is "movzx" or "movsx" or "movsxd" ? "widen" : "flags";
        return s + x.ops[0].w;
    }
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                foreach (var (b, (k, first)) in L.crossed().Items) {
                    var B = L.B0[b]; var q = L.B0[B.succ[-1]];
                    o.Add(new(a, kind(L.ins[k]), kind(L.ins[q.start]), first, hex(L.ins[k].addr), L.ins[k].text, L.ins[q.start].text, q.pred.Count));
                }
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var A = new Lst<string>(game.pick(int64(argv[0]), int64(argv[1])).Select(f => hex(f.va)));
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkcross.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_cross.json"));
        foreach (var g in Q.GroupBy(q => $"{(string)q[1],-8} {(string)q[2],-8} {((bool)q[3] ? "first" : "second")}").OrderByDescending(g => g.Count())) {
            var S = g.ToLst();
            long d(Val q) => rows.Get((string)q[0], -1);
            print(F("%-26s %4d  exact %3d  missed %3d  %s", g.Key, S.Count, S.Count(q => d(q) == 0), S.Count(q => d(q) != 0), " ".Join(S.Where(q => d(q) != 0).Select(q => (string)q[0]).Take(6))));
        }
    }
}
