namespace scripts;

/// <summary>left OUT SECS ADDR..: run the reader on functions and print the bodies and differing rows of those that stay inexact</summary>
public static class left {
    static Lst<string> body(string t) {
        var L = t.SplitBy("\n"); long i = next(range(L.Count).Where(k => L[k].Contains(" rt_fn(") && !L[k].EndsWith(';')));
        return new(L.Cut(i).Select(x => x.Strip()).Where(x => on(x) && x != "{"));
    }
    /// <summary>why a result of the reader has no text, "" when it has one</summary>
    public static Val trouble(Obj r) => on(r.Get("bug")) ? r["bug"] : on(r.Get("unsup")) ? r["unsup"] : on(r.Get("err")) ? r["err"] : "";
    /// <summary>the flags of a stored result: a list, or a text with blanks</summary>
    public static Lst<string> flags(Obj r) => r["flags"].IsStr ? r.Str("flags").Words() : new(r["flags"].As<Lst<Val>>()!.Select(f => (string)f));

    public static void main(Lst<string> argv) {
        heavy.turn();                                                                // one heavy run at a time over all copies
        string o = argv[0]; double secs = float64(argv[1]); var A = argv.Cut(2);
        long n = 0;
        using (var f = writer(rcpath.in_project("runs/low/") + o + ".jsonl"))
            foreach (var z in Pool.map("rcread.job", A.Select(a => (object?)new Tup(a, Val.Of(new Obj { { "secs", secs }, { "tops", 2 } }))), 2)) {
                var r = z.As<Obj>()!;
                f.WriteLine(Json.dumps(r)); f.Flush();
                if (r.Get("rows") == 0) { n++; print("== exact", r["addr"], r.Get("size")); continue; }
                print("=====", r["addr"], r.Get("size"), "rows", r.Get("rows"), r.Get("how"), trouble(r), Json.dumps(r.Get("log")).Cut(0, 200));
                if (!on(r.Get("text"))) continue;
                print("   " + " ".Join(body(r.Str("text")).Select(x => x.Cut(0, 150))).Cut(0, 1100));
                var x = rcbatch.run([(0, r.Str("text"), int64(r.Str("addr"), 16), r.Long("size"))], flags(r))[0];
                foreach (var d in x.diff.Cut(0, 9)) {
                    print("  game", " | ".Join(d.G.Select(i => str(i).Cut(10))).Cut(0, 200)); print("  ours", " | ".Join(d.O.Select(i => str(i).Cut(10))).Cut(0, 200));
                }
            }
        print("exact", n, "of", A.Count);
    }
}
