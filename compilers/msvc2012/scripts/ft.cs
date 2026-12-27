namespace scripts;

/// <summary>ft ADDR[+]..   the reader's first text (all lines, compact) and, with +, the rows that differ side by side</summary>
public static class ft {
    public static void main(Lst<string> argv) {
        foreach (var z in argv) {
            string a = z.RStrip("+"), t = rcread.start(a); long size = rctruth.size_of(a)!.Value;
            var r = rcbatch.run([(a, t, int64(a, 16), size)], game.flags(a))[a];
            print("=====", a, size, "rows", r.ok == true ? r.rows : null, str((object?)r.err).Cut(null, 80));
            long ind = 0;
            foreach (var l0 in t.Cut(t.Index("rt_fn(")).Lines()) {
                string l = l0.Strip();
                if (l == "") continue;
                if (l.StartsWith("}")) ind -= 1;
                print("  ".Times(max(ind, 0)) + l.Cut(null, 150));
                if (l.EndsWith("{")) ind += 1;
            }
            if (z.EndsWith("+"))
                foreach (var (_, g, o) in r.diff) {
                    static string row(Lst<rccmp.GI> L) => " | ".Join(L.Select(x => F("%x %s %s", x.addr & 0xfffff, x.mn, x.ops))).Cut(null, 230);
                    print("   G", row(g)); print("   O", row(o));
                }
        }
    }
}
