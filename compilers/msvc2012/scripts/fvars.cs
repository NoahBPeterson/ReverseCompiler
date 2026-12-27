namespace scripts;

/// <summary>fvars [out=DIR]: read-only float places the code reads that are objects of the source, not literals: no `__real@` / `__xmm@` public covers them (`datasym`)
/// -> data/flt_fvars.json {addr: [name, base, size]}; literals that are no finite number are listed.  Reads runs/low/fltlit.json ({"4": {addr: uses}, "8": ..})</summary>
public static class fvars {
    static readonly string[] ODD = ["__real@7f8", "__real@ff8", "__real@7fc", "__real@ffc", "__real@7ff0", "__real@fff"];

    // agents/flt/run/fvars.py
    public static void main(Lst<string> argv) {
        var d = Json.obj(rcpath.in_project("data/flt_datasym.json")); var f = Json.obj(rcpath.in_project("runs/low/fltlit.json"));
        var lit = new Lst<(long a, string n)>(d.Sub("lit").Items.Select(x => (int64(x.k, 16), (string)x.v)));
        var ext = new Set<long>(lit.SelectMany(x => range(0, x.n.SplitBy("@")[1].Length / 2, 4).Select(i => x.a + i)));
        var sym = sorted(d.Sub("sym").Items.Where(x => on(x.v[0])).Select(x => (a: int64(x.k, 16), n: (string)x.v[0], z: x.v[1])), x => x.a); var K = new Lst<long>(sym.Select(s => s.a));
        var pub = sorted(d.Sub("pub").Items.Select(x => (a: int64(x.k, 16), n: (string)x.v)), x => x.a); var Q = new Lst<long>(pub.Select(p => p.a));
        var res = new Obj();
        foreach (string w in new[] { "4", "8" })
            foreach (var (a, c) in f.Sub(w).Items) {
                long x = int64(a, 16);
                if (ext.Has(x)) continue;
                long i = bisect_right(K, x) - 1, j = bisect_right(Q, x) - 1;
                if (i >= 0 && x < sym[i].a + max((long)sym[i].z, int64(w))) res[hex(x)] = Val.Of(new Lst<Val> { sym[i].n, hex(sym[i].a), sym[i].z });
                else if (j >= 0) res[hex(x)] = Val.Of(new Lst<Val> { pub[j].n, hex(pub[j].a), 0 });
                print(w, a, c, res.Get(hex(x)));
            }
        Json.dump(res, modflags.result(argv, "flt_fvars.json"), indent: 0);
        print(res.Count, "objects; literals that are no finite number:", new Lst<(string, string)>(lit.Where(x => ODD.Any(o => x.n.StartsWith(o, StringComparison.Ordinal))).Select(x => (hex(x.a), x.n))).Cut(0, 12));
    }
}
