namespace scripts;

/// <summary>narrowand OUT[,OUT] : functions of stored first-text runs where the game keeps a 4-byte load / and and the text gives a byte-size one
/// (or the other way round), with the rows left</summary>
public static class narrowand {
    static readonly Rx FOUR = re.compile(@" (and|test) (eax|ecx|edx|ebx|esi|edi|ebp|r\d+d), "), ONE = re.compile(@" (and|test) (al|cl|dl|bl|sil|dil|bpl|r\d+b), ");
    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        Lst<(long, long, string, string, string)> wide = [], narrow = [];
        foreach (var q in argv[0].SplitBy(","))
            foreach (var r in Json.load(W + q + ".json").As<Lst<Val>>()!) {
                if (!on(r[2]) || r[4].As<Lst<Val>>() is not Lst<Val> D) continue;
                Lst<string> side(long n, Rx p) => new(D.SelectMany(t => t[n].As<Lst<Val>>()!).Select(x => (string)x).Where(x => p.search(x) is not null));
                Lst<string> g = side(1, FOUR), o = side(2, ONE), g2 = side(1, ONE), o2 = side(2, FOUR);
                if (g.Count > 0 && o.Count > 0) wide.Add(((long)r[2], (long)r[1], (string)r[0], g[0], o[0]));
                else if (g2.Count > 0 && o2.Count > 0) narrow.Add(((long)r[2], (long)r[1], (string)r[0], g2[0], o2[0]));
            }
        foreach (var (name, L) in new[] { ("game keeps 4 bytes, ours a byte", wide), ("game a byte, ours 4 bytes", narrow) }) {
            print(name, L.Count);
            foreach (var x in sorted(L).Cut(null, 14)) print(F("   rows %3d size %4d %s   G%s   O%s", x.Item1, x.Item2, x.Item3, x.Item4.Cut(null, 38), x.Item5.Cut(null, 38)));
        }
    }
}
