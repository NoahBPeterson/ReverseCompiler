namespace scripts;

/// <summary>rowsof FILE.jsonl ADDR [ctx]: the stored best text of a function against the game: every row, ours beside where it differs</summary>
public static class rowsof {
    public static void main(Lst<string> argv) {
        Obj? r = null;
        foreach (var l in lines(argv[0])) {
            var x = Json.loads(l).As<Obj>()!;
            if (x["addr"] == argv[1] && on(x.Get("text"))) { r = x; break; }
        }
        if (r is null) throw new SystemExit(1, "no text of " + argv[1]);
        long va = int64(r.Str("addr"), 16), size = r.Long("size");
        var fl = r["flags"].IsStr ? r.Str("flags").Words() : r.List("flags").Select(f => (string)f).ToLst();
        var q = rcbatch.run([(1, r.Str("text"), va, size)], fl)[1];
        static string s(rccmp.GI i) => F("%x %-7s %s", i.addr & 0xffff, i.mn, i.ops);
        foreach (var (tag, G, O) in q.diff) {
            if (tag is "=" or "equal" or " ") foreach (var g in G) print("   ", s(g));
            else {
                foreach (var g in G) print("  G ", s(g));
                foreach (var o in O) print("  O ", s(o));
            }
        }
        print("rows", q.ok == true ? q.rows : null, "ok", q.ok, q.err);
        if (argv.Count > 2) { string t = r.Str("text"); print(t.Cut(t.Index("rt_fn(") - 20)); }
    }
}
