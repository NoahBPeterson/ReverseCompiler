namespace scripts;

/// <summary>fralcen RUN: over the functions of a stored first-text run (runs/low/RUN.json): objects of the local area by their offset (modulo 8, 16) and size, and the rows of the first text.
/// An object of 8 bytes and more at 4 modulo 8 has its natural alignment (a temporary), a declared local has at least 8 (MdmSizeBasedAlignment 10197f60)</summary>
public static class fralcen {
    /// <summary>[address, ..] -> [[address, floor, area, [[offset, size, said, cells inside, address taken], ..]], ..]</summary>
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            try {
                var L = new rclow.Lift(a, new Obj());
                var (floor, area, C) = rcframe.cells(L);
                var O = new Lst<Lst<long>>();
                foreach (var (e, z) in sorted(L.objs.Items))
                    if (floor <= e && e < 0) O.Add([e - floor, z, L.said.Get(e, 0), C.Count(c => e - floor <= c.off && c.off < e - floor + z), C.Any(c => c.off == e - floor && c.esc) ? 1 : 0]);
                if (O.Count > 0) o.Add(new(a, floor, area, Val.Of(O), string.Join(" ", C.Select(c => repr(c)))));
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        double t0 = time();
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        var rows = dict(R.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.fralcen.f", range(0, R.Count, 60).Select(i => (object?)new Lst<Val>(R.Cut(i, i + 60).Select(r => r[0]))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project($"runs/low/frame_alcen.json"));
        var C = new Counter<string>(); var ex = new Dict<string, Lst<string>>();
        foreach (var q in Q) {
            long d = rows[(string)q[0]];
            string e = d == 0 ? "exact" : d < 0 ? "none" : "missed";
            Set<string> k = [];
            foreach (var o in q[3].As<Lst<Val>>()!) {
                long off = (long)o[0], z = (long)o[1], s = (long)o[2];
                k.Add("any object");
                if (z >= 8 && off % 8 == 4) k.Add("8 bytes or more at 4 mod 8" + (s >= 8 ? ", size said" : ""));
                if (z >= 64 && off % 16 != 0) k.Add("64 bytes or more not at 0 mod 16");
                if (z >= 8 && z % 8 != 0 && z < 64) k.Add("size no multiple of 8");
            }
            foreach (var x in k) { C[x + " | " + e] += 1; ex.SetDefault(x + " | " + e, () => []).Add((string)q[0]); }
        }
        print(R.Count, "functions,", Q.Count, F("with objects in the local area, %d s", (long)(time() - t0)));
        foreach (var (k, n) in sorted(C.Items)) print(F("%5d %s  %s", n, k, " ".Join(ex[k].Cut(0, 8))));
    }
}
