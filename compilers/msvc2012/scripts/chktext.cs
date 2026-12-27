namespace scripts;

/// <summary>chktext ADDR FILE.. : compiles edited texts against the bytes of a function: rows and differences; chktext ADDR get [k=v ..]: writes the first text to stdout</summary>
public static class chktext {
    public static void main(Lst<string> argv) {
        string a = argv[0]; long size = rctruth.size_of(a)!.Value;
        if (argv[1] == "get") { print(rcread.start(a, new Obj(argv.Cut(2).Select(x => { var p = x.SplitBy("=", 1); return (p[0], (Val)p[1]); })))); return; }
        foreach (var f in argv.Cut(1)) {
            var x = rcbatch.run([(0, read(f), int64(a, 16), size)], game.flags(a))[0];
            print(a, f, "rows", rcread.dist(x), (x.err ?? "").Cut(null, 300));
            static string g(Lst<rccmp.GI> I) => "; ".Join(I.Select(i => str(i).Cut(null, 70)));
            foreach (var d in x.diff.Take(14)) print(F("   %s | %s | %s", d.tag, g(d.G), g(d.O)));
        }
    }
}
