namespace scripts;

/// <summary>frsyms ADDR|FILE.cpp [all] [point=NAME:enter] [NAME ..]: the variables of a first list (of a known source or of the functions of a probe file; kind 4, 3 with "all"):
/// number, name, base, offset, size, alignment (SYM+0x30), type class, flags, uses</summary>
public static class frsyms {
    static long word(string h, long at) { long v = 0; for (long i = 3; i >= 0; i--) v = v * 256 + int64(h.Cut((at + i) * 2, (at + i) * 2 + 2), 16); return v; }
    public static void main(Lst<string> argv) {
        bool all = argv.Contains("all");
        string point = argv.FirstOrDefault(z => z.StartsWith("point="))?.Cut(6) ?? "GlobalOptimize:enter";
        var names = new Lst<string>(argv.Cut(1).Where(z => z != "all" && !z.Contains('=')));
        if (!argv[0].EndsWith(".cpp")) { show(rcprint.truth_cap(argv[0])!.F!, all); return; }
        foreach (var (n, F) in rcil0.capture(read(argv[0]), ["/O2", "/Gy", "/GS-", "/EHsc", "/w"], point: point).funcs.Items) {
            if (names.Count > 0 && !names.Any(z => n == z || n.Contains("?" + z + "@"))) continue;
            print("==", n);
            show(F, all);
        }
    }
    static void show(rcil.Fun F, bool all) {
        Dict<long, Counter<string>> use = new();
        foreach (var r in F.rows.Where(z => (z.fl & 1) != 0))
            foreach (var (l, d) in new[] { (r.src!, "s"), (r.dst!, "d") }) foreach (var m in l) foreach (var s in new[] { m.sym, m.msym })
                if (on(s)) use.SetDefault(s!.Value, () => new())[Fmt.F("%03x%s%x", r.op, d, m.k)] += 1;
        var ids = new Dict<long, long>(F.syms.Items.Select(z => (z.k, z.v.id ?? -1)));
        foreach (var (k, s) in sorted(F.syms.Items, z => z.v.id ?? 0)) {
            if (s.hex is null || !(s.kind is 4 or 5 || s.kind == 3 && all)) continue;
            print(Fmt.F("%5d %-16s kind %d base %-4s off %-3d size %-3d align %-2d class %x f9 %x f10 %x f11 %x", s.id, s.name ?? "-", s.kind, s.@base is long b && b != 0 ? (b == k ? "self" : str(ids.Get(b, -1))) : "-", s.off, s.size,
                shl(1, word(s.hex, 0x30) - 1), s.type >> 12 & 31, s.f9, word(s.hex, 8) >> 16 & 255, word(s.hex, 8) >> 24 & 255), use.Has(k) ? " ".Join(use[k].Items.Select(z => $"{z.k}:{z.v}")).Cut(0, 100) : "unused");
        }
    }
}
