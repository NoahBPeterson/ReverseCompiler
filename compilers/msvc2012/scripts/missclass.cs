namespace scripts;

/// <summary>missclass FILE: what the missed first texts miss: only registers, only order, or structure (instructions missing / extra), by size</summary>
public static class missclass {
    public static void main(Lst<string> argv) {
        var R = clus.load(argv[0]);
        var T = new Dict<long, Counter<string>>(() => new()); var M = new Counter<string>(); var X = new Counter<string>();
        foreach (var (a, size, n, err, d) in R) {
            long b = next(new long[] { 32, 60, 120, 300, 901 }.Where(h => size < h), 901);
            if (n is null) { T[b]["no result"]++; continue; }
            if (n == 0) { T[b]["exact"]++; continue; }
            var seqG = d.SelectMany(x => x.g).Select(rownorm.norm).ToLst(); var seqO = d.SelectMany(x => x.o).Select(rownorm.norm).ToLst();
            Counter<string> G = new(seqG), O = new(seqO);
            var nop = (set(G) | set(O)).Where(x => x.Cut(0, 8).Contains("nop")).ToLst();
            Counter<string> g = G - O, o = O - G;
            foreach (var x in nop) { g.Pop(x, 0); o.Pop(x, 0); }
            string k;
            if (!on(g) && !on(o)) k = seqG == seqO ? "registers" : "order";
            else {
                long s = g.Values.Sum() + o.Values.Sum(); k = s <= 2 ? "structure 1-2" : s <= 6 ? "structure 3-6" : "structure 7+";
                if (s <= 6) {
                    foreach (var x in g) M[x]++;
                    foreach (var x in o) X[x]++;
                }
            }
            T[b][k]++;
        }
        string[] K = ["exact", "registers", "order", "structure 1-2", "structure 3-6", "structure 7+", "no result"];
        print(F("%-8s", "size"), " ".Join(K.Select(k => F("%14s", k))));
        foreach (var b in sorted(T)) print(F("%-8s", $"<{b}"), " ".Join(K.Select(k => F("%14s", F("%d (%.1f)", T[b][k], 100.0 * T[b][k] / T[b].Values.Sum())))));
        print("missing in ours:", "; ".Join(M.MostCommon(28).Select(x => $"{x.k} {x.n}"))); print("extra in ours:", "; ".Join(X.MostCommon(28).Select(x => $"{x.k} {x.n}")));
    }
}
