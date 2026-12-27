namespace scripts;

/// <summary>vocclass NAME.jsonl [show=CLASS] [max=N]: the lines vocab left over, sorted into kinds; per kind the functions that have it, and those
/// that have nothing else.  A line of the true list is paired with the line of ours that becomes equal when types are dropped (type), numbers of
/// arguments are ignored (args), the relation is turned (flow), a fast compare is written as a safe one (nan).</summary>
public static class vocclass {
    // vocclass.py:20
    static string untyped(string x) {
        x = re.sub(@"\((?:[suf]\d|P)\)", "", x);
        x = re.sub(@":(?:k?[suf]?\d+)", "", x);
        x = re.sub(@"\bcmp[us]\b", "cmp", x);
        return re.sub(@"\(([VPG][^()]*)\)", @"\1", x);
    }

    // vocclass.py:27
    static string? args(string x) {
        var m = re.search(@"@\(|\]:?\w*\(", x);
        return m is not null ? x.Cut(null, m.end()) : null;
    }

    // vocclass.py:32
    static string turned(string x) {
        x = re.sub(@"\b(==|!=)\) goto", "?) goto", x);
        x = re.sub(@" (<|>=|>|<=)\) goto", " ?) goto", x);
        return x;
    }

    static readonly Lst<(string, Func<string, string?>)> KIND = [("type", untyped), ("nan", x => x.Replace("ifN", "if")), ("flow", turned), ("args", args)];

    // vocclass.py:41
    static Dict<string, Lst<(string, string)>> split(Lst<Val> want, Lst<Val> have) {
        Lst<string> W_ = new(want.Select(v => str(v))), H = new(have.Select(v => str(v)));
        Dict<string, Lst<(string, string)>> @out = new(() => []);
        foreach (var (k, f) in KIND)
            foreach (var x in W_.Copy()) {
                string? y = next(H.Where(y => f(x) is not null && f(x) == f(y)), null!);
                if (y is not null) {
                    @out[k].Add((x, y)); W_.Remove(x); H.Remove(y);
                }
            }
        foreach (var (side, L) in new[] { ("want", W_), ("have", H) })
            foreach (var x in L) {
                string y = x;
                string k = y.Contains("op_525") || re.search(@":k6\d+", y) is not null ? "struct" :
                    re.search(@"\bin_(?:1|2)\w\w\b|k1216", y) is not null ? "sse" :
                    re.search(@"\bin_\w+\(", y) is not null ? "intrinsic" :
                    y == "goto L" ? "goto" :
                    y.StartsWith("if ", "ifN ") ? "if" :
                    y.StartsWith("base = ", StringComparison.Ordinal) ? "base" :
                    y.StartsWith("ret", StringComparison.Ordinal) ? "ret" :
                    re.match(@"^V:\S+ = #", y) is not null ? "const" :
                    re.match(@"^[VP]:\S+ = [VP]:\S+$", y) is not null ? "copy" :
                    re.match(@"^V:8 = (?:&|\([VPG][^()]*:8 \+ #-?\d+\)$)", y) is not null ? "address" :
                    re.match(@"^V:\S+ = \[[^\]]*\]:\w+$", y) is not null || re.match(@"^V:\S+ = G", y) is not null ? "load" :
                    y.Contains("@(") || re.search(@"\]:\d\(", y) is not null ? "call" :
                    re.search(@"op_5[78]\w", y) is not null ? "state" :
                    y.Contains("f4") || y.Contains("f8") ? "float" :
                    y.StartsWith("V:", StringComparison.Ordinal) ? "var" :
                    "store";
                @out[k].Add((side, x));
            }
        return @out;
    }

    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        var F_ = new Dict<string, Obj>();
        foreach (var q in new[] { "far1.jsonl", "far2.jsonl" })
            try {
                foreach (var l in lines(W + q)) {
                    var r = Json.loads(l).As<Obj>()!; F_[r.Str("addr")] = r;
                }
            }
            catch (IOException) { }
        var A = new Lst<string>(argv.Where(a => !a.Contains('=')));
        var O = dict(argv.Where(a => a.Contains('=')).Select(a => { var p = a.SplitBy("=", 1); return (p[0], p[1]); }));
        var R = new Lst<Obj>(lines(A[0]).Select(l => Json.loads(l).As<Obj>()!));
        R = new(R.Where(r => !r.Get("want").IsNone));
        Dict<string, Lst<string>> C = new(() => []), only = new(() => []);
        var D = new Dict<string, Dict<string, Lst<(string, string)>>>();
        foreach (var r in R) {
            var d = D[r.Str("addr")] = split(r.List("want"), r.List("have"));
            foreach (var k in d) C[k].Add(r.Str("addr"));
            if (d.Count == 1) only[next(d.Keys)].Add(r.Str("addr"));
        }
        if (!O.Has("show")) {
            print(R.Count, "functions");
            foreach (var (k, L) in sorted(C.Items, x => -x.v.Count)) print(F("%-10s %3d  alone %2d   %s", k, L.Count, only[k].Count, " ".Join(L.Cut(null, 9))));
        }
        else {
            long n = int64(O.Get("max", "40"));
            foreach (var a in C[O["show"]].Cut(null, n)) {
                var f = F_.Get(a, []);
                print("==", a, f.Get("size"), "B rows", f.Get("rows"), " kinds:", " ".Join(D[a].Items.Select(q => $"{q.k} {q.v.Count}")));
                foreach (var (x, y) in D[a][O["show"]].Cut(null, int64(O.Get("lines", "4")))) {
                    print("   ", x.Cut(null, 120)); print("       ", y.Cut(null, 120));
                }
            }
        }
    }
}
