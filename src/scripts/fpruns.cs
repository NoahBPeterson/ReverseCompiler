namespace scripts;

/// <summary>fpruns [out=DIR] [ADDR ..]: which part of the code comes from which command line -> data/flt_fpruns.json: [[start, end, key]], key = "fast" / "precise" /
/// "?" + " GS" + " O1" + " Od"; from the section contributions of the game's debug information and data/flt_mods.json (`modflags`).  ADDR: prints the key of these functions</summary>
public static class fpruns {
    // agents/flt/run/fpruns.py
    public static void main(Lst<string> argv) {
        var M = modflags.debugfile();
        var (dbi, _) = pdbfull.modules(M);
        var SEC = pdbfull._sections(M, dbi);
        var E = Json.load(rcpath.in_project("data/flt_mods.json")).As<Lst<Val>>()!;
        long o = 64 + dbi.I32(24), secsz = dbi.I32(28), ver = dbi.U32(o);
        print(hex(ver), secsz);
        long step = ver == 0xF12EBA2D ? 28 : 32;
        var rows = new Lst<(long a, long z, long m)>();
        for (long p = o + 4; p < o + secsz - step + 1; p += step) {
            long sec = dbi.U16(p);
            if ((dbi.U32(p + 12) & 0x20000000) != 0 && 0 < sec && sec <= SEC.Count) rows.Add((0x140000000 + SEC[sec - 1] + dbi.I32(p + 4), dbi.I32(p + 8), dbi.U16(p + 16)));
        }
        rows = sorted(rows);

        string key(long m) {
            var e = E[m].As<Obj>()!; string? f = e.StrOr("flags");
            if (f is null) return "? " + e.Str("mod").Replace('\\', '/').SplitBy("/")[^1].Cut(0, 40);
            var w = f.Words();
            return (w.Contains("-fp:fast") ? "fast" : "precise") + (w.Contains("-GS") ? " GS" : "") + (w.Contains("-O1") || w.Contains("-Os") ? " O1" : "") + (w.Contains("-Od") ? " Od" : "");
        }

        var c = new Counter<string>(); var b = new Counter<string>();
        var run = new Lst<(long a, long e, string k)>();
        foreach (var (a, z, m) in rows) {
            string k = key(m);
            c[k]++; b[k] += z;
            if (run.Count > 0 && run[^1].k == k && a - run[^1].e < 64) run[^1] = (run[^1].a, a + z, k);
            else run.Add((a, a + z, k));
        }
        print(rows.Count, "code contributions,", run.Count, "runs");
        foreach (var (k, n) in c.MostCommon(40)) print(F("%-46s %7d %9d B", k, n, b[k]));
        Json.dump(run, modflags.result(argv, "flt_fpruns.json"));
        var S = new Lst<long>(run.Select(r => r.a));
        foreach (string x in argv.Where(x => x.StartsWith("0x", StringComparison.Ordinal))) {
            long a = int64(x, 16), i = bisect_right(S, a) - 1;
            print(x, i >= 0 && run[i].a <= a && a < run[i].e ? run[i].k : null);
        }
    }
}
