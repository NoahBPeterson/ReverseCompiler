namespace scripts;

/// <summary>kindtest FILE.jsonl[,FILE] KIND[,KIND] [MIN MAX] : on the best text of every function the reader missed, each alternative of these kinds alone:
/// how often it is offered, brings fewer rows, solves the function.  One process, no lock</summary>
public static class kindtest {
    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        var R_ = new Dict<string, Obj>();
        foreach (var f in argv[0].SplitBy(","))
            foreach (var l in lines(f.Contains('/') ? f : W + f + ".jsonl")) {
                var r = Json.loads(l).As<Obj>()!;
                R_[r.Str("addr")] = r;
            }
        var K = set(argv[1].SplitBy(","));
        var (lo, hi) = argv.Count > 2 ? (int64(argv[2]), int64(argv[3])) : (0, 1 << 20);
        var R = R_.Values.Where(r => on(r.Get("rows")) && on(r.Get("text")) && lo <= r.Long("size") && r.Long("size") < hi).ToLst();
        var C = new Counter<string>(); long N = 0; var G = new Lst<(string a, long size, long b, long d, string n)>();
        foreach (var r in R) {
            long va = int64(r.Str("addr"), 16), size = r.Long("size");
            var s = new Src(r.Str("text"));
            var A = new Lst<(string n, Src o)>();
            foreach (var (k, n, f) in rcread.alternatives(s)) if (K.Has(k) && f(s) is Src o) A.Add((n, o));
            if (A.Count == 0) continue;
            N += 1;
            var fl = r["flags"].IsStr ? r.Str("flags").Words() : new Lst<string>(r.List("flags").Select(f => (string)f));
            var Q = rcbatch.run(new Lst<(Val, string, long, long)> { ("", s.text(), va, size) } + new Lst<(Val, string, long, long)>(enumerate(A).Select(q => ((Val)q.i, q.x.o.text(), va, size))), fl);
            long b = rcread.dist(Q[""]);
            var D = sorted(enumerate(A).Select(q => (rcread.dist(Q[q.i]), q.x.n)));
            var bad = range(A.Count).Select(i => Q[i].err).Where(e => on(e)).ToLst();
            C["errors"] += bad.Count;
            if (bad.Count > 0 && C["errors"] - bad.Count < 3) print("  error", r["addr"], bad[0]!.Cut(-160).Replace("\n", " "));
            C[D[0].Item1 == 0 ? "exact" : D[0].Item1 < b ? "fewer" : D[0].Item1 == b ? "same" : "more"] += 1;
            if (D[0].Item1 < b) G.Add((r.Str("addr"), size, b, D[0].Item1, D[0].n));
        }
        print(F("%d missed functions, offered in %d: %s", R.Count, N, C));
        foreach (var g in sorted(G, g => (g.d, g.size)).Cut(null, 40)) print(F("  %s %d B rows %d -> %d  %s", g.a, g.size, g.b, g.d, g.n));
    }
}
