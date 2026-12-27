namespace scripts;

/// <summary>symord ADDR.. | SAMPLE..: for known functions whose printed first list agrees with the true one: the symbols in the order of their numbers in the true list, with the number the printed text gives them (runs/il0rt).
/// Shows where the printed text numbers its variables otherwise (rc_passes 8, 13: a local gets its number at its first reference, those of an expanded function behind them).</summary>
public static class symord {
    public static void main(Lst<string> argv) {
        Lst<string> L = [];
        foreach (var a in argv) if (a.StartsWith("0x")) L.Add(a); else L.AddRange(rcprint.sample(a));
        foreach (var a in L) {
            string p = $"{rcprint.RT}/{a}.json", q = $"{rcprint.RT}/{a}.il0";
            if (!File.Exists(p) || !File.Exists(q)) continue;
            var r = Json.obj(p);
            if (!on(r.Get("stm")) || argv.Count > 1 && on(r.Get("code"))) continue;
            var (F1, F2) = (rcprint.truth_cap(a)!.F!, rcprint.stored<rcil.Fun>(q)!);
            Dict<long, long> pair = new(); Dict<long, long> first = new();
            Lst<rcil.Row> ia = new(F1.rows.Where(x => (x.fl & 1) != 0)), ib = new(F2.rows.Where(x => (x.fl & 1) != 0));
            if (ia.Count != ib.Count) { print(a, "instruction count", ia.Count, ib.Count); continue; }
            foreach (var (k, x) in enumerate(zip(ia, ib)))
                foreach (var (la, lb) in new[] { (x.Item1.src!, x.Item2.src!), (x.Item1.dst!, x.Item2.dst!) })
                    foreach (var (m, n) in zip(la, lb))
                        foreach (var (f, g) in new[] { (m.sym, n.sym), (m.msym, n.msym) })
                            if (on(f) && on(g)) { pair.SetDefault(f!.Value, g!.Value); first.SetDefault(f.Value, k); }
            print($"== {a} code {(on(r.Get("code")) ? "same" : "differs")} rows {r.Get("rows")} instructions {ia.Count}");
            foreach (var k in new long[] { 5, 4, 3 }) {
                var S = sorted(pair.Items.Where(z => F1.syms.Get(z.k)?.kind == k && F2.syms.Has(z.v) && (F1.syms[z.k].@base is null or 0 || F1.syms[z.k].@base == z.k)).Select(z => (F1.syms[z.k].id!.Value, F2.syms[z.v].id!.Value, first[z.k])));
                print($"   kind {k}: " + " ".Join(S.Select(z => $"{z.Item1}>{z.Item2}@{z.Item3}")));
            }
        }
    }
}
