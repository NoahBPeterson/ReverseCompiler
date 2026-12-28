namespace scripts;

/// <summary>ehwhy OUT: exception functions of a first-text run: why the text could not be written with objects, and the rows</summary>
public static class ehwhy {
    public static void main(Lst<string> argv) {
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!; var P = Json.obj(rcpath.in_project("data/ehparent.json"));
        Dict<string, Counter<string>> C = new(() => []); Dict<string, Lst<Tup>> E = new(() => []);
        foreach (var r in R) {
            string a = (string)r[0]; var (size, n) = (r[1], r[2]); long va = int64(a, 16);
            if (rcpe.EXT is null && P.Has(a) || rceh.info(va) is null) continue;
            string t;
            try { t = rcread.start(a); }
            catch (Exception e) { string x = "no text: " + e.Message.Cut(null, 60); C[x]["none"] += 1; E[x].Add(new(a, size, n)); continue; }
            rcobj.raised(t, va); string w = rcobj.WHY.Has(va) ? rcobj.WHY.Get(va) is { Length: > 0 } y ? y : "RAISED" : "not asked";
            C[w][n == 0 ? "exact" : on(n) && n < 9 ? "1-8" : "more"] += 1; E[w].Add(new(a, size, n));
        }
        foreach (var k in sorted(C, k => -sum(C[k].Values))) print(F("%-42s %4d %s  %s", k, sum(C[k].Values), dict(C[k].Items), " ".Join(sorted(E[k], x => x[1]).Cut(null, argv.Count > 1 ? int64(argv[1]) : 9).Select(x => F("%s:%s:%s", x[0], x[1], x[2])))));
    }
}
