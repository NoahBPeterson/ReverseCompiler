namespace scripts;

/// <summary>restv ADDR.. [-t] [-q]: whole reader, the best text's differing rows and the text lines (statements only)</summary>
public static class restv {
    static readonly Rx DECL = re.compile(@"^    (s|u|f|P|V)\w* v\d+(\[|;)");
    public static void main(Lst<string> argv) {
        bool full = argv.Contains("-t");
        foreach (var a in argv.Where(x => x.StartsWith("0x", StringComparison.Ordinal))) {
            var o = rcread.one((a, new Obj { { "secs", 6 }, { "tops", 2 } }));
            print("=====", a, "size", on(o.Get("size")) ? o["size"] : rctruth.size_of(a), "rows", o.Get("rows"), "keys", full ? sorted(o.Keys).Cut(null, 14) : "", str(o.Get("how")).Cut(null, 160));
            string? t = o.StrOr("text");
            if (!on(t)) continue;
            rccmp.Res? best = null;
            foreach (var f in rcread.L0_flags(a).Cut(null, 4)) {
                var r = rcbatch.run([(a, t!, int64(a, 16), rctruth.size_of(a)!.Value)], new(f))[a];
                if (r.ok == true && (best is null || r.rows < best.rows)) best = r;
            }
            if (best is not null)
                foreach (var (_, G, O) in best.diff.Cut(null, 14)) {
                    static string w(rccmp.GI g) => F("%x %s %s", g.addr & 0xfffff, g.mn, g.ops).Cut(null, 70);
                    print("   G", " | ".Join(G.Select(w))); print("   O", " | ".Join(O.Select(w)));
                }
            if (argv.Contains("-q")) continue;
            var b = t!.Cut(t!.Find("rt_fn(")).SplitBy("\n");
            print("\n".Join(b.Where(x => DECL.match(x) is null).Select(x => x.Cut(null, 170))));
        }
    }
}
