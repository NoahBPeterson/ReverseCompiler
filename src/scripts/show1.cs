namespace scripts;

/// <summary>show1 ADDR [k=v ..]: first text of the lifter, compiled, with the differing rows</summary>
public static class show1 {
    public static void main(Lst<string> argv) {
        string a = argv[0]; var o = new Obj(argv.Cut(1).Select(x => { var p = x.SplitBy("="); return p.Count == 2 ? (p[0], (Val)p[1]) : throw new ValueError("not k=v: " + x); })); long size = rctruth.size_of(a)!.Value;
        string t = rcread.start(a, o); var fl = game.flags(a);
        long i = t.Index("rt_fn("); print(fl); print(t.Cut(t.RIndex("\n", 0, i) + 1));
        var x = rcbatch.run([(0, t, int64(a, 16), size)], fl)[0]; print("rows", rcread.dist(x), (x.err ?? "").Cut(null, 200));
        static string g(Lst<rccmp.GI> I) => "; ".Join(I.Select(i => str(i).Cut(null, 70)));
        foreach (var d in x.diff) print(F("   %s | %s | %s", d.tag, g(d.G), g(d.O)));
    }
}
