namespace scripts;

/// <summary>smallrest FILE.jsonl[,FILE] MAXROWS [MIN MAX] [skip=ADDR,..] [only=ADDR,..] : the differing rows of every nearly exact function, compactly (no lock, one process)</summary>
public static class smallrest {
    static readonly Rx PTR = re.compile(@"(dword|qword|byte|word|xmmword) ptr ");
    static string tx(rccmp.GI x) => PTR.sub(m => m.g(1).Cut(0, 1), on(x.text) ? x.text! : $"{x.mn} {x.ops}").Cut(0, 46);

    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        var A = argv.Where(a => !a.Contains('=')).ToLst();
        var K = dict(argv.Where(a => a.Contains('=')).Select(a => a.SplitBy("=", 1)).Select(a => (a[0], a[1])));
        var R = new Dict<string, Obj>();
        foreach (var f in A[0].SplitBy(","))
            foreach (var l in lines(f.Contains('/') ? f : W + f + ".jsonl")) { var r = Json.loads(l).As<Obj>()!; R[r.Str("addr")] = r; }
        var (lo, hi) = A.Count > 2 ? (int64(A[2]), int64(A[3])) : (0, 1 << 20);
        Set<string> skip = set(K.Get("skip", "").SplitBy(",")), only = set(K.Get("only", "").SplitBy(",").Where(x => on(x)));
        long rows(Obj r) => on(r.Get("rows")) ? r.Long("rows") : 0;
        foreach (var r in sorted(R.Values, r => (rows(r), r.Long("size")))) {
            long size = r.Long("size"); string a = r.Str("addr");
            if (rows(r) == 0 || rows(r) > int64(A[1]) || !on(r.Get("text")) || !(lo <= size && size < hi) || skip.Has(a) || on(only) && !only.Has(a)) continue;
            var q = rcbatch.run([("", new rcread.Src(r.Str("text")).text(), int64(a, 16), size)], left.flags(r))[""];
            print($"{a} {size} B rows {rows(r)} now {rcread.dist(q)}");
            foreach (var (tag, g, o) in q.diff.Cut(0, 6)) print($"   G {"; ".Join(g.Cut(0, 5).Select(tx))}", $" | O {"; ".Join(o.Cut(0, 5).Select(tx))}");
        }
    }
}
