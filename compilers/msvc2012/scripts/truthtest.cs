namespace scripts;

/// <summary>truthtest PER SEED [PROJECT ..]: rcext.truth on PER random functions with own source per project</summary>
public static class truthtest {
    public static void main(Lst<string> argv) {
        var PS = argv.Count > 2 ? argv.Cut(2) : rcext.PROJECTS; Lst<object?> @out = [];
        foreach (var p in PS) {
            var L = rcext.functions(p, ["own"]).Where(f => 60 <= f.Item2 && f.Item2 <= 600).ToLst(); new Rand(int64(argv[1])).shuffle(L);
            foreach (var (a, n, nm) in L.Cut(null, int64(argv[0]))) {
                double t0 = time(); rcext.Truth t;
                try { t = rcext.truth(p, a); }
                catch (Exception e) { print(p, hex(a), nm.Cut(null, 50), "EXC", errname(e), e.Message.Cut(null, 200)); continue; }
                var s = rcext.source(p, a); var S = new[] { t.first, t.opt }.Select(x => x is null ? null : new rcil0.Stmts(x).text().ToLst()).ToLst();
                static object? size(Lst<string>? x) => x is null ? null : x.Count > 0 ? (long)x.Count : x;
                print(F("%-11s %x %4d %-44s rows %s first %s opt %s source %s  %.0fs %s", p, a, n, nm.Cut(null, 44), t.rows, size(S[0]), size(S[1]), s is var (_, lo, hi, _) ? $"{lo}-{hi}" : null, time() - t0, t.err.Cut(-200))); flush();
                @out.Add(new Lst<object?> { p, a, n, nm, t.rows, S, s });
            }
        }
        Json.dump(@out, rcpath.in_project("runs/low/ext_truth.json"));
    }
}
