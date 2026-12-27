namespace scripts;

/// <summary>frhome RUN: over the functions of a stored first-text run: locals in home cells of the parameters (offset, size of the parameter whose home it is, size and accesses of the local), saved registers in homes,
/// and the rows of the first text.  ColorStackElements 100e1b40 offers a home of round4(size of the parameter) bytes, the homes of small parameters first</summary>
public static class frhome {
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                var P = new Lst<long>(L.pweb.Cut(0, 4).Select(w => L.size.Get(w, 0)));
                var J = new Lst<Tup>();
                foreach (var e in sorted(set(L.objs.Keys) | L.slots))
                    if (8 <= e && e < 0x28 && !L.saves.Has(e) && !L.homed.Has(e))
                        J.Add(new(fdiv(e, 8) - 1, L.objs.Get(e, 0), Val.Of(new Lst<long>(L.acc.Get(e, []))), L.said.Get(e, 0)));
                if (J.Count > 0) o.Add(new(a, L.@params.Count, Val.Of(P), Val.Of(J), Val.Of(new Lst<long>(L.saves.Where(e => 8 <= e && e < 0x28).Select(e => fdiv(e, 8) - 1))), Val.Of(new Lst<long>(L.homed.Select(e => fdiv(e, 8) - 1)))));
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        double t0 = time();
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        var rows = dict(R.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.frhome.f", range(0, R.Count, 60).Select(i => (object?)new Lst<Val>(R.Cut(i, i + 60).Select(r => r[0]))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/frame_homes.json"));
        var C = new Counter<string>(); var ex = new Dict<string, Lst<string>>();
        foreach (var q in Q) {
            string a = (string)q[0]; long d = rows[a], n = (long)q[1]; var P = q[2].As<Lst<Val>>()!; var J = q[3].As<Lst<Val>>()!;
            string e = d == 0 ? "exact" : d < 0 ? "none" : "missed";
            string k = "";
            foreach (var j in J) {
                long i = (long)j[0], z = (long)j[1]; var acc = j[2].As<Lst<Val>>()!; long w = acc.Count > 0 ? max(acc.Select(x => (long)x)) : 0;
                string own = i < P.Count && (long)P[i] != 0 ? $"home of {(long)P[i]}" : i < n ? "home of ?" : "behind";
                k += $" [{own}: {(z == 0 ? "plain " + w : $"object {z}, access {w}")}]";
            }
            C[k + " | " + e] += 1; ex.SetDefault(k + " | " + e, () => []).Add(a);
        }
        print(R.Count, "functions,", Q.Count, F("with locals in home cells, %d s", (long)(time() - t0)));
        foreach (var (k, m) in C.MostCommon(70)) print(F("%5d %s  %s", m, k, " ".Join(ex[k].Cut(0, 5))));
    }
}
