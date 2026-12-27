namespace scripts;

/// <summary>fralign SAMPLE..: frame objects whose alignment (SYM+0x30 = log2 + 1) differs between the true first list and that of the printed text (rcprint rt), functions with
/// equal statements only: size, class, how the object is used on both sides, whether the code is equal</summary>
public static class fralign {
    static long word(string h, long at) { long v = 0; for (long i = 3; i >= 0; i--) v = v * 256 + int64(h.Cut((at + i) * 2, (at + i) * 2 + 2), 16); return v; }
    public static void main(Lst<string> argv) {
        var C = new Counter<string>();
        foreach (var nm in argv) foreach (var a in rcprint.sample(nm)) {
            string p = $"{rcprint.RT}/{a}.json", q = $"{rcprint.RT}/{a}.il0";
            if (!File.Exists(p) || !File.Exists(q)) continue;
            var r = Json.obj(p);
            if (!on(r.Get("stm"))) continue;
            bool same = on(r.Get("code"));
            rcil.Fun A = rcprint.truth_cap(a)!.F!, B = rcprint.stored<rcil.Fun>(q)!;
            Lst<rcil.Row> x = new(A.rows.Where(z => (z.fl & 1) != 0)), y = new(B.rows.Where(z => (z.fl & 1) != 0));
            if (x.Count != y.Count) continue;
            Dict<long, long> pair = new(); Dict<long, Counter<string>> use = new();
            foreach (var (u, v) in zip(x, y))
                foreach (var (la, lb, d) in new[] { (u.src!, v.src!, "s"), (u.dst!, v.dst!, "d") })
                    foreach (var (m, n) in zip(la, lb))
                        foreach (var (f, g, t) in new[] { (m.sym, n.sym, "sym"), (m.msym, n.msym, "mem") })
                            if (on(f) && on(g)) { pair.SetDefault(f!.Value, g!.Value); use.SetDefault(f.Value, () => new())[Fmt.F("%03x%s%x", u.op, d, m.k)] += 1; }
            foreach (var (u, v) in pair.Items) {
                var (s, t) = (A.syms.Get(u), B.syms.Get(v));
                if (s?.hex is null || t?.hex is null || s.kind is not (3 or 4 or 5)) continue;
                long i = word(s.hex, 0x30), j = word(t.hex, 0x30);
                if (i == j) continue;
                string w = Fmt.F("%s kind %s|%s size %d|%d true align %d printed %d%s", same ? "=" : "#", s.kind, t.kind, s.size, t.size, shl(1, i - 1), shl(1, j - 1), s.@base is long b && b != 0 && b != u ? " part" : "");
                C[w] += 1;
                print(a, w, s.name, t.name, "fl", hex(s.fl ?? 0), hex(t.fl ?? 0), " ".Join(use[u].Items.Select(z => $"{z.k}:{z.v}")).Cut(0, 120));
            }
        }
        foreach (var (k, n) in C.MostCommon()) print(n, k);
    }
}
