namespace scripts;

/// <summary>both1 TAGS ADDR [ctx]: stored best text and its differing rows</summary>
public static class both1 {
    public static void main(Lst<string> argv) {
        if (rcforce.stored(argv[0], argv[1]) is not var (n, t, fl, size0)) throw new SystemExit(1, "no text of " + argv[1]);
        long size = on(size0) ? size0!.Value : rctruth.size_of(argv[1])!.Value;
        print("rows", n, "flags", fl); long i = t.Index("rt_fn("); i = t.RIndex("\n", 0, i) + 1;
        var k = t.Cut(null, i).SplitBy("\n").Where(l => l.StartsWith("//", "struct U", "union U")); print("\n".Join(k.Select(x => x.Cut(null, 200)))); print(t.Cut(i));
        var x = rcbatch.run([(0, t, int64(argv[1], 16), size)], fl!)[0];
        static string g(Lst<rccmp.GI> I) => "; ".Join(I.Select(i => str(i).Cut(null, 70)));
        foreach (var d in x.diff) print(F("   %s | %s | %s", d.tag, g(d.G), g(d.O)));
    }
}
