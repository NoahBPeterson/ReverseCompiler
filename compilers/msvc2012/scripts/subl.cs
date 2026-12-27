namespace scripts;

/// <summary>subl ADDR [diff] [k=v ..] &lt; variants: replacements in the lifter's first text; 'old ==> new' lines, a blank line ends a variant</summary>
public static class subl {
    public static void main(Lst<string> argv) {
        string a = argv[0]; var o = new Obj(argv.Cut(1).Where(x => x.Contains('=')).Select(x => { var p = x.SplitBy("=", 1); return (p[0], (Val)p[1]); }));
        string t = rcread.start(a, o);
        Lst<Lst<string>> V = []; Lst<string> cur = [];
        foreach (var ln in Console.In.ReadToEnd().Replace("\r\n", "\n").SplitBy("\n") + [""])
            if (on(ln.Strip())) cur.Add(ln);
            else if (cur.Count > 0) { V.Add(cur); cur = []; }
        var T = new Lst<(Val k, string q)> { ("base", t) };
        foreach (var (i, v) in enumerate(V)) {
            string q = t; bool ok = true;
            foreach (var ln in v) {
                var p = ln.SplitBy("==>"); if (p.Count != 2) throw new ValueError("one ==> expected: " + ln);
                var (old, @new) = (p[0].Strip().Replace(@"\n", "\n"), p[1].Strip().Replace(@"\n", "\n"));
                if (!q.Contains(old)) { ok = false; print("variant", i + 1, "not found:", old); }
                q = q.ReplaceN(old, @new, -1);
            }
            if (ok) T.Add((i + 1, q));
        }
        long va = int64(a, 16), size = rctruth.size_of(a)!.Value;
        var R = rcbatch.run(new(T.Select(x => (x.k, x.q, va, size))), game.flags(a));
        foreach (var (k, _) in T) {
            print("==", k, rcread.dist(R[k]), (R[k].err ?? "").Cut(null, 200));
            if (argv.Contains("diff"))
                foreach (var d in R[k].diff) print("     ", d.tag, "|", "; ".Join(d.G.Select(x => str(x))).Cut(null, 90), "|", "; ".Join(d.O.Select(x => str(x))).Cut(null, 90));
        }
    }
}
