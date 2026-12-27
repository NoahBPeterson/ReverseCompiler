namespace scripts;

/// <summary>plainname FILE.jsonl: exact texts whose log keeps an ADDRESS in a variable: rows without the `v = v ? v : v;` line</summary>
public static class plainname {
    static readonly Rx KEPT = re.compile(@"^ *(v\d+) = \1 \? \1 : \1;\n", re.M);

    public static void main(Lst<string> argv) {
        long n = 0;
        foreach (var l in lines(argv[0])) {
            var r = Json.loads(l).As<Obj>()!;
            if (r.Get("rows") != 0 || !on(r.Get("text"))) continue;
            string t = r.Str("text"), a = r.Str("addr"); long size = r.Long("size");
            var K = KEPT.finditer(t).ToLst();
            if (K.Count == 0) continue;
            var fl = r["flags"].IsStr ? r.Str("flags").Words() : r.List("flags").Select(f => (string)f).ToLst();
            Lst<(string k, string x)> T = [("all", KEPT.sub("", t))];
            foreach (var m in K) T.Add((m.g(1), t.Cut(null, m.start()) + t.Cut(m.end())));
            var R = rcbatch.run(new(T.Select(q => ((Val)q.k, q.x, int64(a, 16), size))), fl);
            long? rows(string k) => R[k].ok == true ? R[k].rows : null;
            n += 1;
            print(a, size, "| without all:", rows("all"), "|", " ".Join(T.Cut(1).Select(q => F("%s:%s", q.k, rows(q.k)))), "|", "; ".Join(re.findall($@"auto (?:{"|".Join(K.Select(m => m.g(1)))}) = [^\n]*", t)).Cut(null, 150));
        }
        print(n);
    }
}
