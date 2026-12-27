namespace scripts;

/// <summary>classlist OUT CLASS[,CLASS] NAME: addresses of first texts (runs/low/OUT.json) of a miss class (order, registers, structure 1-2, ..) -> runs/low/NAME.json</summary>
public static class classlist {
    public static void main(Lst<string> argv) {
        var L = new Lst<string>();
        foreach (var (a, size, n, err, d) in clus.load(argv[0])) {
            if (n is null or 0) continue;
            var seqG = d.SelectMany(x => x.g).Select(rownorm.norm).ToLst(); var seqO = d.SelectMany(x => x.o).Select(rownorm.norm).ToLst();
            Counter<string> G = new(seqG), O = new(seqO);
            Counter<string> g = G - O, o = O - G;
            foreach (var x in (set(G) | set(O)).Where(x => x.Cut(0, 8).Contains("nop")).ToLst()) { g.Pop(x, 0); o.Pop(x, 0); }
            long s = g.Values.Sum() + o.Values.Sum();
            string k = !on(g) && !on(o) ? seqG == seqO ? "registers" : "order" : s <= 2 ? "structure 1-2" : s <= 6 ? "structure 3-6" : "structure 7+";
            if (argv[1].SplitBy(",").Contains(k)) L.Add(a);
        }
        Json.dump(L, rcpath.in_project($"runs/low/{argv[2]}.json")); print(L.Count);
    }
}
