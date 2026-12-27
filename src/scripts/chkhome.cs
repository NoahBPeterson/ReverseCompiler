namespace scripts;

/// <summary>chkhome N SEED [RUN]: where the bytes contradict the plain-read rule of MdmFlagUnsafeForStackPackParams 10072750 and the cell order of ColorStackElements 100e1b40 on the text the lifter prints.
/// closed: a local lies in the cell of a parameter that is not read plainly on every way; passed: a local lies in a later cell (home) or in the local area (area) although a parameter that is read plainly has a free cell
/// before it and wide enough; with option rdplain in both forms</summary>
public static class chkhome {
    static bool leafy(rclow.Lift L, long w) => L.use.Get(w, []).Any(u => u.Item3.kind != "def" || u.Item3.e!.op != "r");
    public static object? f(Val H) {
        var o = new Lst<Tup>();
        foreach (var h in H.As<Lst<Val>>()!) {
            string a = (string)h;
            foreach (var how in new[] { "", "1" })
                try {
                    var L = new rclow.Lift(a, new Obj { ["rdplain"] = how });
                    long n = L.@params.Count, np = min(4, L.pweb.Count);
                    long width(long i) => i < np ? L.size.Get(L.pweb[i], 8) : 8;
                    bool local(long e) => (L.objs.Has(e) || L.slots.Has(e)) && !L.saves.Has(e) && !L.homed.Has(e);
                    long bytes(long e) { var A = new Lst<long>(L.acc.Keys.Where(q => e <= q && q < e + 8)); return A.Count > 0 ? max(A.Select(q => q + max(L.acc[q]) - e)) : 1; }
                    var J = range(4).Where(i => local(8 + 8 * i)).ToLst();
                    var order = sorted(range(4), i => (width(i), i));
                    foreach (var j in J)
                        if (j < np && !L.plainly(L.pweb[j]) && L.use.Get(L.pweb[j], []).Count > 0) o.Add(new(how, "closed", a, j, width(j), bytes(8 + 8 * j), L.plains));
                    foreach (var (at, j) in enumerate(order))
                        if (J.Contains(j))
                            foreach (var i in order.Cut(null, at))
                                if (i < np && !J.Contains(i) && !L.homed.Has(8 + 8 * i) && L.plainly(L.pweb[i]) && bytes(8 + 8 * j) <= fdiv(width(i) + 3, 4) * 4) { o.Add(new(how, "passed home", a, i, j, L.vanish, j >= n ? 1 : 0)); break; }
                    if (J.Count == 0 && L.fn.eh is null)
                        foreach (var (e, z) in sorted(L.objs.Items))
                            if (e < 0 && z <= 8 && !L.saves.Has(e)) {
                                var F = range(np).Where(i => !L.homed.Has(8 + 8 * i) && L.plainly(L.pweb[i]) && z <= width(i)).ToLst();
                                if (F.Count > 0) { o.Add(new(how, "passed area", a, F[0], z, L.vanish, 0)); break; }
                            }
                } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        double t0 = time();
        var A = new Lst<string>(game.pick(int64(argv[0]), int64(argv[1])).Select(f => hex(f.va)));
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{(argv.Count > 2 ? argv[2] : "first_go1")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkhome.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>(A.Cut(i, i + 40).Select(x => (Val)x))), game.procs).Select(q => q.As<Lst<Val>>()!));
        Json.dump(Q, rcpath.in_project("runs/low/chk1_home.json"));
        print(A.Count, F("functions, %d s", (long)(time() - t0)));
        foreach (var how in new[] { "", "1" })
            foreach (var k in new[] { "closed", "passed home", "passed area" }) {
                var S = Q.Where(q => q[0] == how && q[1] == k).ToLst();
                string e(Val q) => rows.TryGet((string)q[2], out long d) ? d == 0 ? "exact" : d < 0 ? "none" : "missed" : "?";
                print(F("%-4s %-12s %4d functions: exact %d, missed %d", how == "" ? "new" : "old", k, S.Select(q => (string)q[2]).Distinct().Count(), S.Count(q => e(q) == "exact"), S.Count(q => e(q) == "missed")),
                    " ".Join(S.Where(q => e(q) == "missed").Select(q => (string)q[2] + ":" + q[3] + "/" + q[4] + (k != "closed" && (long)q[5] != 0 ? "v" : "")).Take(24)));
            }
    }
}
