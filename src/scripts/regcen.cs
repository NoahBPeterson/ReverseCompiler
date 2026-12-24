namespace scripts;

/// <summary>regcen @LIST.json|ADDR.. [out=NAME] [point=NColor:enter] [n=N]: the reader's best first text against the true source at the entry of the register
/// allocator: what differs in the instruction list (order, an extra copy, another form), or nothing (then symbol numbers / flags decide)</summary>
public static class regcen {
    static readonly Rx NUMBERED = re.compile(@"\b([a-zA-Z_]+)\d+\b");
    /// <summary>a line without variable numbers</summary>
    static string shape(string x) => NUMBERED.sub(@"\1", x);
    /// <summary>the addresses of a command line: each argument without "=" is one, @FILE.json a list of them</summary>
    public static Lst<string> addresses(Lst<string> argv) =>
        new(argv.Where(a => !a.Contains('=')).SelectMany(a => a.At(0) == '@' ? Json.load(a.Cut(1)).As<Lst<Val>>()!.Select(x => (string)x) : [a]));

    public static void main(Lst<string> argv) {
        var o = dict(argv.Where(x => x.Contains('=')).Select(x => x.SplitBy("=", 1)).Select(x => (x[0], x[1])));
        var A = addresses(argv).Cut(0, int64(o.Get("n", "1000000")));
        string P = o.Get("point", "NColor:enter");
        using var file = o.Has("out") ? writer(rcpath.in_project($"runs/low/{o["out"]}.jsonl"), more: true, crlf: false) : null;

        Lst<string>? lines(string text, Lst<string> flags, string nm) {
            var funcs = rcil0.capture(text, flags, point: P, only: n => n == nm).funcs;
            return funcs.Count > 0 ? new rcprint.Canon(funcs.Values.First()).lines : null;
        }
        var C = new Counter<string>();
        foreach (var a in A) {
            Lst<string>? X, Y; long d;
            try {
                var L = rcread.lifted(a).Item1;
                (d, var q, var f, string t) = L.Count > 0 ? L[0] : throw new IndexError("list index out of range");
                var T = rcprint.truth_cap(a);
                if (d == 0) { C["exact"]++; continue; }
                if (T is null) throw new TypeError("'NoneType' object is not subscriptable");
                (X, Y) = (lines(T.text, T.flags, T.name!), lines(t, f ?? throw new TypeError("'NoneType' object is not iterable"), "rt_fn"));
                if (X is null || Y is null) { C["no list"]++; print(a, "no list"); continue; }
            }
            catch (Exception e) { C["error"]++; print(a, errname(e), e.Message.Cut(0, 90)); continue; }
            var D = difflib.unified_diff(X, Y, lineterm: "", n: 0).Where(z => !z.Cut(0, 2).In("--", "++", "@@")).ToLst();
            Counter<string> g = new(D.Where(z => z[0] == '-').Select(z => shape(z.Cut(1)))), w = new(D.Where(z => z[0] == '+').Select(z => shape(z.Cut(1))));
            string k = D.Count == 0 ? "equal" : g == w ? "order" : !on(g - w) ? "extra in ours" : !on(w - g) ? "missing in ours" : "other";
            C[k]++;
            var r = new Obj { { "addr", a }, { "size", rctruth.size_of(a) }, { "rows", d }, { "kind", k }, { "diff", Val.Of(D.Cut(0, 40)) }, { "n", Val.Of(new Lst<long> { X.Count, Y.Count }) } };
            if (file is not null) { file.WriteLine(Json.dumps(r)); file.Flush(); }
            print(a, r["size"], d, k, D.Count);
            if (A.Count < 6) foreach (var z in D.Cut(0, 24)) print("     ", z.Cut(0, 170));
        }
        print(C);
    }
}
