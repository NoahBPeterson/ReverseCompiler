namespace scripts;

/// <summary>vtext ADDR FILE.jsonl: the text the vocabulary test ends with, its rows, and the flat text printed from the true list with its rows</summary>
public static class vtext {
    // vtext.py:6
    static void rows(string t, long va, long size, Lst<string> fl) {
        var q = rcbatch.run([(1, t, va, size)], fl)[1];
        static string s(rccmp.GI i) => F("%x %-7s %s", i.addr & 0xffff, i.mn, i.ops);
        foreach (var (_, G, O) in q.diff) {
            foreach (var g in G) print("  G ", s(g).Cut(null, 90));
            foreach (var o in O) print("  O ", s(o).Cut(null, 90));
        }
        print("rows", q.ok == true ? q.rows : null, q.err);
    }

    public static void main(Lst<string> argv) {
        var (a, f) = (argv[0], argv[1]);
        var B = lines(f).Select(l => Json.loads(l).As<Obj>()!).Where(r => r["addr"] == a && on(r.Get("text"))).ToLst()[-1];
        var r = vocab.safe((a, B.Str("text"), B.Long("size"), 10));
        string? t = r.StrOr("text"); print(r.Get("err"), r.Get("how"));
        if (on(t)) {
            print(t!.Cut(t!.Index("rt_fn(") - 20)); rows(t!, int64(a, 16), B.Long("size"), r["flags"].As<Lst<string>>()!);
        }
        var T = rcfix.trip(a, "opt");
        if (T is not null && on(T.Get("text"))) {
            t = T.Str("text"); print("---- from the true list: code equal", T.Get("code")); print(t.Cut(t.Index("rt_fn(") - 20));
        }
    }
}
