namespace scripts;

/// <summary>frparm RUN: functions that store an incoming parameter register, still as it came in, into the local area.  NColRewriteCandidate 10066600 stores a value without a register into the cell of its own symbol, a
/// parameter's into its home (NColAttemptToReuseParamHome 10065930 does the same for its renamed parts), so such a cell belongs to an object or to a variable of another name</summary>
public static class frparm {
    static readonly Lst<string> G = ["rcx", "rdx", "r8", "r9"];
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                var (floor, area, C) = rcframe.cells(L);
                var dirty = new Set<string>();
                var J = new Lst<Tup>();
                for (int k = 0; k < L.ins.Count; k++) {
                    var x = L.ins[k];
                    if (x.mn == "call" || x.mn.StartsWith('j')) break;
                    if (x.mn.StartsWith("mov") && x.ops.Count == 2 && x.ops[0].k == "m" && x.ops[1].k == "r" && L.fr.Get(k) is not null && L.soff(x.ops[0], k) is long e && floor <= e && e < 0 && !L.saves.Has(e)) {
                        string r = x.ops[1].reg!;
                        long i = G.Contains(r) ? G.Index(r) : r is "xmm0" or "xmm1" or "xmm2" or "xmm3" ? r[3] - '0' : -1;
                        if (i >= 0 && !dirty.Has(r) && i < L.@params.Count && L.@params[i].Item1.Equals((Val)r))
                            J.Add(new(e - floor, fdiv(x.ops[0].w, 8), i, L.slots.Has(e) ? "slot" : "object", L.slots.Has(8 + 8 * i) || L.homed.Has(8 + 8 * i) ? "home used" : "home free"));
                    }
                    dirty.Update(L.written(x));
                }
                if (J.Count > 0) o.Add(new(a, Val.Of(J)));
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        var rows = dict(R.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.frparm.f", range(0, R.Count, 60).Select(i => (object?)new Lst<Val>(R.Cut(i, i + 60).Select(r => r[0]))), game.procs).Select(q => q.As<Lst<Val>>()!));
        var C = new Counter<string>(); var ex = new Dict<string, Lst<string>>();
        foreach (var q in Q) {
            string a = (string)q[0]; long d = rows[a];
            var S = set(q[1].As<Lst<Val>>()!.Select(j => $"{(string)j[3]}/{(string)j[4]}"));
            string k = (d == 0 ? "exact " : d < 0 ? "none  " : "missed") + " " + " ".Join(sorted(S));
            C[k] += 1; ex.SetDefault(k, () => []).Add($"{a}:{d}");
        }
        print(R.Count, "functions,", Q.Count, "store an incoming parameter into the local area");
        foreach (var (k, m) in C.MostCommon(40)) print(F("%5d %s  %s", m, k, " ".Join(sorted(ex[k], z => long.Parse(z.Split(':')[1])).Cut(0, 14))));
    }
}
