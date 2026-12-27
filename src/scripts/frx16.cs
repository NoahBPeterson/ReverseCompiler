namespace scripts;

/// <summary>frx16 RUN: 16-byte moves between memory and the frame through xmm0..5 by where the value comes from, exact and missed.  A struct copy uses them only when one side is aligned to 16
/// (CgiGcpuMemcpyBlkMovAlignedXMMUnrollWorthIt 10153860): a struct handed over by value (MdmTransformArgs 100dfda0), one of 64 bytes and more, one declared with an alignment</summary>
public static class frx16 {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj()); var K = new Set<string>();
                for (int k = 0; k < L.ins.Count; k++) {
                    var x = L.ins[k];
                    if (!x.mn.StartsWith("mova", "movu", "movdq") || x.ops.Count != 2 || L.fr.Get(k) is null) continue;
                    bool st = x.ops[0].k == "m", ld = x.ops[1].k == "m";
                    if (!st && !ld) continue;
                    var m = x.ops[st ? 0 : 1]; string r = x.ops[st ? 1 : 0].reg ?? "";
                    if (!r.StartsWith("xmm") || L.soff(m, k) is not long e || L.saves.Has(e)) continue;
                    long z = L.atobj(e) is long b ? L.objs.Get(b, 0) : 0;
                    string how = "?";
                    if (st) {
                        for (int j = k - 1; j >= 0; j--) {
                            var y = L.ins[j];
                            if (y.ops.Count == 0 || y.mn.StartsWith('j')) break;
                            if (y.ops[0].k == "r" && y.ops[0].reg == r) {
                                how = y.mn.StartsWith("xor") ? "zero" : y.mn.StartsWith("mov") && y.ops[1].k == "m" ? (L.soff(y.ops[1], j) is long ? "own " : on(y.ops[1].@base) || on(y.ops[1].index) ? "" : "const ") + y.mn : "computed";
                                break;
                            }
                        }
                        K.Add($"store {(z == 0 ? "plain cell" : z == 16 ? "object 16" : z < 64 ? "object <64" : "object 64+")} <- {how}");
                    } else {
                        for (int j = k + 1; j < L.ins.Count; j++) {
                            var y = L.ins[j];
                            if (y.mn.StartsWith("mov") && y.ops.Count == 2 && y.ops[1].k == "r" && y.ops[1].reg == r) { how = (y.ops[0].k == "m" ? (L.soff(y.ops[0], j) is long ? "own " : "") : "reg ") + y.mn; break; }
                            if (y.ops.Any(p => p.k == "r" && p.reg == r) || y.mn == "ret") { how = "computed"; break; }
                        }
                        K.Add($"load {(z == 0 ? "plain cell" : z == 16 ? "object 16" : z < 64 ? "object <64" : "object 64+")} -> {how}");
                    }
                }
                foreach (var k in K) o.Add(new(a, k));
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        var rows = dict(R.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.frx16.f", range(0, R.Count, 60).Select(i => (object?)new Lst<Val>(R.Cut(i, i + 60).Select(r => r[0]))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/frame_x16.json"));
        var C = new Dict<string, Lst<string>>();
        foreach (var q in Q) C.SetDefault((string)q[1], () => []).Add($"{q[0]}:{rows[(string)q[0]]}");
        print(R.Count, "functions,", new Set<string>(Q.Select(q => (string)q[0])).Count, "with 16-byte moves to or from the frame");
        foreach (var (k, v) in sorted(C.Items.Select(t => (t.k, t.v)), t => -t.v.Count)) {
            long d(string z) => long.Parse(z.Split(':')[1]);
            print(F("%4d exact %3d missed %3d  %s   %s", v.Count, v.Count(z => d(z) == 0), v.Count(z => d(z) != 0), k, " ".Join(sorted(v.Where(z => d(z) != 0), d).Cut(0, 9))));
        }
    }
}
