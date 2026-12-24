namespace scripts;

/// <summary>rbtest OUT : functions of a stored run whose result is handed over as `movzx eax, r8`: rows with and without the byte result,
/// next to how the return is reached (ways into it, instructions behind the movzx, constants among the values)</summary>
public static class rbtest {
    public static void main(Lst<string> argv) {
        var L0 = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        var T = new Lst<(Lst<string> fl, string a, string[] t, long va, long size)>(); var info = new Dict<string, (long size, Lst<(long, long)> way)>();
        foreach (var h in L0) {
            string a = (string)h[0], x, y; long size = (long)h[1]; rclow.Lift L;
            try {
                L = new rclow.Lift(a, new Obj());
                if (!L.retbytes && !L.retbyte()) continue;
                x = rclow.text(a, new Obj(), L); y = rclow.text(a, new Obj { { "rb", "0" } }, new rclow.Lift(a, new Obj { { "rb", "0" } }));
            }
            catch (Exception) { continue; }
            if (x == y) continue;
            var fl = game.flags(a);
            var way = new Lst<(long, long)>();
            foreach (var b in L.fn.blocks) if (L.ins[b.end - 1].mn == "ret") way.Add((b.pred.Count, b.end - b.start));
            info[a] = (size, way);
            T.Add((fl, a, [x, y], int64(a, 16), size));
        }
        var R = new Dict<Val, rccmp.Res>();
        foreach (var fl in once(T.Select(t => "\n".Join(t.fl)))) {
            var G = T.Where(t => "\n".Join(t.fl) == fl).ToLst();
            R.Update(rcbatch.run(new(G.SelectMany(t => range(2).Select(n => ((Val)new Tup(t.a, n), t.t[n], t.va, t.size)))), fl == "" ? [] : fl.SplitBy("\n")));
        }
        long? rows(string a, long n) => R.TryGet(new Tup(a, n), out var r) && r.ok == true ? r.rows : null;
        // the sign of (rows with the byte result - rows without); no number when one of the two has no rows
        var @out = new Lst<(long? s, Lst<(long, long)> way, string a, long size, long? b, long? w)>();
        foreach (var (a, (size, way)) in info.Items) {
            var (b, w) = (rows(a, 0), rows(a, 1));
            @out.Add((b is long p && w is long q ? Math.Sign(p - q) : null, way, a, size, b, w));
        }
        foreach (var o in sorted(@out, o => (o.s ?? 0, str(o.way))))
            print(F("%2s ways,len of returns %-34s %s %4d rows byte %s wide %s", o.s is long s ? (object)s : "False", str(o.way).Cut(null, 34), o.a, o.size, o.b, o.w));
        print(@out.Count, "byte better", @out.Count(o => o.s == -1), "wide better", @out.Count(o => o.s == 1));
    }
}
