namespace scripts;

/// <summary>skelctx ADDR PATTERN [N]: the first text of a function, the first N (3) differing regions in which a pattern (regular expression over "mn ops") occurs on either
/// side, both sides next to each other</summary>
public static class skelctx {
    public static void main(Lst<string> argv) {
        string a = argv[0]; var pat = re.compile(argv[1]);
        long lim = argv.Count > 2 ? int64(argv[2]) : 3;
        long va = int64(a, 16), size = rctruth.size_of(a) ?? throw new TypeError("the size of " + a + " is not known");
        string t = rcread.start(a);
        var r = rcbatch.run([(a, t, va, size)], game.flags(a))[a];
        print("=====", a, size, "rows", rcread.dist(r));
        long n = 0;
        static string S(rccmp.GI i) => $"{i.mn} {i.ops}";
        foreach (var (tag, g, o) in r.diff) {
            if (!any(g.Concat(o), i => pat.Has(S(i)))) continue;
            n++;
            if (n > lim) break;
            print("--", tag, "at", g.Count > 0 ? hex(g[0].addr) : "-");
            foreach (var k in range(max(g.Count, o.Count))) {
                if (k > 25) { print("   ..."); break; }
                string x = k < g.Count ? S(g[k]).Cut(0, 52) : "";
                string y = k < o.Count ? S(o[k]).Cut(0, 52) : "";
                print(F("   %-54s | %s", x, y));
            }
        }
    }
}
