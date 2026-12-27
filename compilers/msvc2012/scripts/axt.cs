namespace scripts;

/// <summary>axt ADDR axis=value ..: first text with these choices: rows, text, differing rows</summary>
public static class axt {
    public static void main(Lst<string> argv) {
        string a = argv[0]; var o = new Obj(argv.Cut(1).Select(x => { var p = x.SplitBy("=", 1); return (p[0], (Val)p[1]); }));
        var fl = game.flags(a); long z = rctruth.size_of(a)!.Value;
        string t = ""; rccmp.Res r = null!;
        foreach (var q in new[] { new Obj(), o }) {
            t = rcread.start(a, q); r = rcbatch.run([(0, t, int64(a, 16), z)], fl)[0];
            print(q, "rows", r.ok == true ? r.rows : null, r.err);
        }
        print("\n".Join(t.SplitBy("\n").Cut(8)));
        foreach (var (_, g, w) in r.diff) {
            foreach (var x in g) print("  G", x.mn, x.ops);
            foreach (var x in w) print("  O", x.mn, x.ops);
        }
    }
}
