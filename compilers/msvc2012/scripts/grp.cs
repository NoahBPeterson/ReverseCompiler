namespace scripts;

/// <summary>grp OUT SECS OLDTAG[,OLDTAG] ADDR..: run the reader on a list of functions (@FILE: a list in runs/low) and compare with stored runs</summary>
public static class grp {
    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        string P = rcpath.in_project("runs/low/");
        string o = argv[0]; double secs = float64(argv[1]); var tags = argv[2].SplitBy(","); var A = argv.Cut(3);
        if (A[0].StartsWith("@")) A = new(Json.load(P + A[0].Cut(1)).As<Lst<Val>>()!.Select(x => (string)x));
        var O = new Dict<string, Obj>();
        foreach (var t in tags.Where(x => x != "-"))
            foreach (var l in lines(P + t + ".jsonl")) { var r = Json.loads(l).As<Obj>()!; O[r.Str("addr")] = r; }
        long[] n = [0, 0, 0, 0];
        using (var f = writer(P + o + ".jsonl"))
            foreach (var z in Pool.map("rcread.job", A.Select(a => (object?)new Tup(a, Val.Of(new Obj { { "secs", secs }, { "tops", 2 } }))), 2)) {
                var r = z.As<Obj>()!;
                f.WriteLine(Json.dumps(r)); f.Flush();
                Val x = O.Get(r.Str("addr"))?.Get("rows") ?? Val.None, y = r.Get("rows");
                n[0] += x == 0 ? 1 : 0; n[1] += y == 0 ? 1 : 0;
                if (!x.IsNone && !y.IsNone) { n[2] += y < x ? 1 : 0; n[3] += y > x ? 1 : 0; }
                print(r["addr"], r.Get("size"), "old", x, "new", y, "s", r.Get("sec"), "n", r.Get("n"), left.trouble(r));
            }
        print($"exact old {n[0]} new {n[1]}, fewer rows {n[2]}, more rows {n[3]}");
    }
}
