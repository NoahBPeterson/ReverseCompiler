namespace scripts;

/// <summary>vocsum FILE.jsonl [N]: the lines the vocabulary test could not make, by form: number of functions, lines, examples</summary>
public static class vocsum {
    // vocsum.py:12
    static string shape(string x) {
        x = re.sub(@"#f[0-9a-f]{16}", "#f", x); x = re.sub(@"#-?\d+", "#c", x); x = re.sub(@"P\d+", "V", x);
        x = re.sub(@"\bin_(\w+)", @"in_\1", x);
        return re.sub(@"\(\(V:8 \+ #c\)\)", "(V:8 + #c)", x);
    }

    public static void main(Lst<string> argv) {
        var R_ = new Dict<string, Obj>();
        foreach (var l in lines(argv[0])) {
            var r = Json.loads(l).As<Obj>()!; R_[r.Str("addr")] = r;
        }
        var R = R_.Values.ToLst(); long N = argv.Count > 1 ? int64(argv[1]) : 60;
        var ok = R.Where(r => !r.Has("err")).ToLst();
        print(R.Count, "functions, no list", R.Count - ok.Count, "| exact", ok.Count(r => on(r["ok"]) && r["rows"] == 0), "| list reached", ok.Count(r => r["last"][0] == 0),
              "| list reached, code not", ok.Count(r => r["last"][0] == 0 && r["rows"] != 0));
        var left = new Counter<long>(ok.Select(r => fdiv(min((long)r["last"][0], 40), 5) * 5));
        print("lines left:", left.Count > 0 ? $"Counter({{{", ".Join(left.MostCommon().Select(q => $"{q.k}: {q.n}"))}}})" : "Counter()");
        foreach (var k in new[] { "want", "have" }) {
            Dict<string, Set<string>> F_ = new(() => []);
            foreach (var r in ok)
                foreach (var x in r.List(k)) F_[shape((string)x)].Add(r.Str("addr"));
            print("==", k);
            foreach (var (s, a) in sorted(F_.Items, q => -q.v.Count).Cut(null, N)) print(F("%4d  %-100s %s", a.Count, s.Cut(null, 100), " ".Join(sorted(a).Cut(null, 3))));
        }
    }
}
