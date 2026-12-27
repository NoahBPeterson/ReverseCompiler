namespace scripts;

/// <summary>leftrows RESULTS.jsonl [max=6]: for every function the whole search left with 1 to max differing rows (results of `oneall`) the rows of its best text: kind | original | ours</summary>
public static class leftrows {
    public static void main(Lst<string> argv) {
        long most = argv.Cut(1).Where(x => x.StartsWith("max=")).Select(x => int64(x.Cut(4))).FirstOrDefault(6);
        var L = File.ReadLines(argv[0]).Select(l => Json.loads(l).As<Obj>()!).Where(r => r.Get("rows") is var n && !n.IsNone && (long)n > 0 && (long)n <= most).ToLst();
        static string g(Lst<rccmp.GI> I) => "; ".Join(I.Select(i => { string s = str(i); return s.Cut(s.IndexOf(' ') + 1).Cut(null, 60); }));
        foreach (var r in L.OrderBy(r => (long)r.Get("rows"))) {
            string a = r.Str("addr"); long size = rctruth.size_of(a)!.Value;
            var x = rcbatch.run([(0, r.Str("text"), int64(a, 16), size)], new Lst<string>(r.Get("flags").As<Lst<Val>>()!.Select(v => (string)v)))[0];
            print(F("== %s size %d rows %s %s", a, size, rcread.dist(x), Json.dumps(r.Get("how"))));
            foreach (var d in x.diff) if (d.tag != "target") print(F("   %s | %s | %s", d.tag, g(d.G), g(d.O)));
        }
    }
}
