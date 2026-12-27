namespace scripts;

/// <summary>frspill RUN: plain cells of the frame (no object for the lifter) in functions that leave callee-saved registers unused.  A variable goes to memory only when no register is left for it, so such a cell is
/// an object of the source: a member of a struct, a volatile local, a local whose address is taken</summary>
public static class frspill {
    static readonly Lst<string> G = ["rbx", "rbp", "rsi", "rdi", "r12", "r13", "r14", "r15"];
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                var (floor, area, C) = rcframe.cells(L);
                var used = new Set<string>();
                foreach (var x in L.ins) foreach (var p in x.ops) { if (p.k == "r" && p.reg is string r) used.Add(r); if (p.k == "m") { if (Py.on(p.@base)) used.Add(p.@base!); if (Py.on(p.index)) used.Add(p.index!); } }
                long free = G.Count(r => !used.Has(r));
                long inn = 0, home = 0;
                foreach (var e in L.slots) {
                    if (L.saves.Has(e) || L.homed.Has(e)) continue;
                    bool flt = L.ins.Any(x => x.ops.Any(p => p.k == "r" && p.reg is string r && r.StartsWith("xmm")) && x.ops.Any(p => p.k == "m" && L.fr.Get(L.ins.IndexOf(x)) is not null && L.soff(p, L.ins.IndexOf(x)) == e));
                    if (flt) continue;
                    if (floor <= e && e < 0) inn++; else if (8 <= e && e < 40) home++;
                }
                if (inn + home > 0) o.Add(new(a, inn, home, free));
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        var rows = dict(R.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.frspill.f", range(0, R.Count, 60).Select(i => (object?)new Lst<Val>(R.Cut(i, i + 60).Select(r => r[0]))), game.procs).Select(q => q.As<Lst<Val>>()!));
        var C = new Counter<string>(); var ex = new Dict<string, Lst<string>>();
        foreach (var q in Q) {
            string a = (string)q[0]; long d = rows[a];
            string k = (d == 0 ? "exact " : d < 0 ? "none  " : "missed") + $" area {((long)q[1] > 0 ? "yes" : "no ")} home {((long)q[2] > 0 ? "yes" : "no ")} free callee-saved {((long)q[3] == 0 ? "0" : (long)q[3] <= 2 ? "1-2" : "3+")}";
            C[k] += 1; ex.SetDefault(k, () => []).Add($"{a}:{d}");
        }
        print(R.Count, "functions,", Q.Count, "with plain integer cells");
        foreach (var (k, m) in sorted(C.Items.Select(t => (t.k, t.v)), t => t.k)) print(F("%5d %s  %s", m, k, " ".Join(sorted(ex[k], z => long.Parse(z.Split(':')[1])).Cut(0, argv.Count > 1 ? int64(argv[1]) : 14))));
    }
}
