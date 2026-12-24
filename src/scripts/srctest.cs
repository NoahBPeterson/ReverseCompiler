namespace scripts;

/// <summary>srctest N SEED: how many functions of each project have a source text, by kind</summary>
public static class srctest {
    public static void main(Lst<string> argv) {
        long N = int64(argv[0]), seed = int64(argv[1]);
        foreach (var p in rcext.PROJECTS) {
            var L = rcext.functions(p).Where(f => 24 <= f.Item2 && f.Item2 <= 900).ToLst(); var tot = new Counter<string>(new Rand(1).sample(L, min(L.Count, 2000)).Select(f => rcext.info(f.Item1)!.kind));
            new Rand(seed).shuffle(L); var C = new Counter<(string k, bool y)>(); Lst<Tup> bad = []; double t0 = time();
            foreach (var (a, n, nm) in L.Cut(null, N)) {
                var i = rcext.info(a)!; var s = rcext.source(p, a); C[(i.kind, s is not null)] += 1;
                if (i.kind == "own" && s is null) bad.Add(new(hex(a), nm.Cut(null, 60), i.file.Cut(-40), i.line));
            }
            print(F("%-12s %6d in range; kinds %s; source found: %s  %.1fs", p, L.Count, dict(tot.Items), sorted(C.Items).ToDict(q => $"{q.k.k} {(q.k.y ? "yes" : "no")}", q => q.v), time() - t0)); print("     ", bad.Cut(null, 3));
        }
    }
}
