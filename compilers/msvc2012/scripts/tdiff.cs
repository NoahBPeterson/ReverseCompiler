namespace scripts;

/// <summary>tdiff ADDR k=v ..: the lifter's first text with and without an option (unified diff) and the rows of both</summary>
public static class tdiff {
    public static void main(Lst<string> argv) {
        string a = argv[0]; var o = new Obj(argv.Cut(1).Select(x => { var p = x.SplitBy("=", 1); return (p[0], (Val)p[1]); }));
        string A = rclow.text(a, new Obj()), B = rclow.text(a, o); long va = int64(a, 16), size = rctruth.size_of(a)!.Value;
        var R = rcbatch.run([(0, A, va, size), (1, B, va, size)], game.flags(a));
        print(a, "default", rcread.dist(R[0]), o, rcread.dist(R[1]));
        foreach (var ln in difflib.unified_diff(A.SplitBy("\n"), B.SplitBy("\n"), "default", "option", n: 1, lineterm: "").ToLst().Cut(2)) print("  ", ln.Cut(null, 170));
        foreach (var k in range(2)) {
            print("rows", k == 0 ? "default" : "option");
            foreach (var d in R[k].diff.Cut(null, 14)) print("     ", d.tag, "|", "; ".Join(d.G.Select(x => str(x))).Cut(null, 100), "|", "; ".Join(d.O.Select(x => str(x))).Cut(null, 100));
        }
    }
}
