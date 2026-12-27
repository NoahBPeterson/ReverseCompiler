namespace scripts;

/// <summary>onlyin OUT [N]: machine opcodes that stand only in the game's rows or only in ours, by number of first texts (runs/low/OUT.json)</summary>
public static class onlyin {
    public static void main(Lst<string> argv) {
        var D = clus.load(argv[0]); long N = argv.Count > 1 ? int64(argv[1]) : 45;
        Counter<string> G = new(), O = new(); var E = new Dict<(string, string), Lst<(long, string)>>(() => []);
        long bad = 0;
        static string op(string x) => (x.Words() + new Lst<string> { "?" })[1];
        foreach (var r in D) {
            if (r.n is not long rows || rows == 0) continue;
            bad++;
            Counter<string> g = new(), o = new();
            foreach (var (tag, a, b) in r.d) {
                foreach (var x in a) g[op(x)]++;
                foreach (var x in b) o[op(x)]++;
            }
            foreach (var k in g - o) { G[k]++; E[("G", k)].Add((rows, r.a)); }
            foreach (var k in o - g) { O[k]++; E[("O", k)].Add((rows, r.a)); }
        }
        print(D.Count, "texts,", bad, "with rows");
        foreach (var (nm, C) in new[] { ("G", G), ("O", O) }) {
            print("== more often in", nm == "G" ? "the game" : "ours");
            foreach (var (k, n) in C.MostCommon(N)) print(F("%5d %-10s %s", n, k, " ".Join(sorted(E[(nm, k)]).Cut(0, 7).Select(q => $"{q.Item2}:{q.Item1}"))));
        }
    }
}
