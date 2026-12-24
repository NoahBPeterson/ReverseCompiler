namespace scripts;

/// <summary>datasym [out=DIR]: every data symbol of the game's debug information with its address: public names (S_PUB32) and typed globals / statics (S_GDATA32,
/// S_LDATA32, also those of the module streams) -> data/flt_datasym.json {"lit": {addr: name}, "sym": {addr: [name, size, type, global]}, "pub": {addr: name}}
/// `__real@xxxxxxxx` is the name the compiler gives the storage of a float literal: every other read-only place is an object of the source</summary>
public static class datasym {
    const long B = 0x140000000;
    /// <summary>the records of a symbol stream: (kind, place of the content)</summary>
    static IEnumerable<(long k, long o)> recs(Bytes s, long o = 0, long? end = null) {
        for (long e = end ?? s.Count; o + 4 <= e; o += 2 + s.U16(o)) yield return (s.U16(o + 2), o + 4);
    }

    // agents/flt/run/datasym.py
    public static void main(Lst<string> argv) {
        var M = modflags.debugfile();
        var (dbi, mods) = pdbfull.modules(M);
        var SEC = pdbfull._sections(M, dbi);
        var T = new pdbfull.Types(M);
        var lit = new Dict<long, string>(); var pub = new Dict<long, string>(); var sym = new Dict<long, (string name, long ti, bool glob)>();
        var cnt = new Counter<string>();

        void data(Bytes s, long o, bool glob) {
            long seg = s.U16(o + 8);
            if (!(0 < seg && seg <= SEC.Count)) return;
            long a = B + SEC[seg - 1] + s.U32(o + 4);
            if (!sym.TryGet(a, out var old) || glob && !old.glob) sym[a] = (modflags.name(s, o + 10), s.U32(o), glob);
        }

        var S = M.stream(dbi.U16(20));                                               // the symbol record stream
        foreach (var (k, o) in recs(S)) {
            cnt[hex(k)]++;
            if (k == 0x110E) {
                long seg = S.U16(o + 8);
                if (0 < seg && seg <= SEC.Count && (S.U32(o) & 2) == 0) {
                    string nm = modflags.name(S, o + 10); long a = B + SEC[seg - 1] + S.U32(o + 4);
                    if (nm.StartsWith("__real@", StringComparison.Ordinal) || nm.StartsWith("__xmm@", StringComparison.Ordinal) || nm.StartsWith("__mask@", StringComparison.Ordinal)) lit[a] = nm;
                    else pub.SetDefault(a, () => nm);
                }
            }
            else if (k is 0x110C or 0x110D) data(S, o, k == 0x110D);
        }
        print(cnt.MostCommon(12), lit.Count, sym.Count, pub.Count);
        foreach (var m in mods) {
            if (m.stream == 0xFFFF || m.sym <= 4) continue;
            var q = M.stream(m.stream);
            foreach (var (k, o) in recs(q, 4, m.sym))
                if (k is 0x110C or 0x110D) { cnt["mod" + hex(k)]++; data(q, o, k == 0x110D); }
        }
        print(cnt.MostCommon(16), sym.Count);
        var size = new Dict<long, long?>(); var tp = new Dict<long, string>();
        foreach (var (_, ti, _) in sym.Values) {
            if (size.Has(ti)) continue;
            try { size[ti] = T.size(ti); } catch (Exception) { size[ti] = null; }
            try { tp[ti] = T.decl(ti); } catch (Exception) { tp[ti] = "?"; }
        }
        Obj l = new(sorted(lit.Keys).Select(a => (hex(a), (Val)lit[a]))),
            y = new(sorted(sym.Keys).Select(a => { var (n, ti, g) = sym[a]; return (hex(a), Val.Of(new Lst<Val> { n, size[ti], tp[ti], g ? 1 : 0 })); })),
            p = new(sorted(pub.Keys).Where(a => !sym.Has(a)).Select(a => (hex(a), (Val)pub[a])));
        Json.dump(new Obj([("lit", Val.Of(l)), ("sym", Val.Of(y)), ("pub", Val.Of(p))]), modflags.result(argv, "flt_datasym.json"));
        print(l.Count, y.Count, p.Count);
    }
}
