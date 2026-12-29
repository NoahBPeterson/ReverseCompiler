namespace scripts;

/// <summary>show1 ADDR [k=v ..]: first text of the lifter, compiled, with the differing rows; with=FILE ..: the functions `rt_fn` of FILE (parted by lines "----") in the frame of
/// that text instead, one line for each; text=FILE: this text instead of the first one; each=KIND (or each=*): every step of the search applied alone, the best 40 by differing structure</summary>
public static class show1 {
    public static void main(Lst<string> argv) {
        string a = argv[0]; var hand = argv.Where(x => x.StartsWith("with=")).Select(x => x.Cut(5)).ToLst(); var steps = argv.Where(x => x.StartsWith("step=")).Select(x => x.Cut(5)).ToLst(); string? own = argv.FirstOrDefault(x => x.StartsWith("text="))?.Cut(5), each = argv.FirstOrDefault(x => x.StartsWith("each="))?.Cut(5); argv = new(argv.Where(x => !x.StartsWith("with=") && !x.StartsWith("step=") && !x.StartsWith("text=") && !x.StartsWith("each="))); var o = new Obj(argv.Cut(1).Select(x => { var p = x.SplitBy("="); return p.Count == 2 ? (p[0], (Val)p[1]) : throw new ValueError("not k=v: " + x); })); long size = rctruth.size_of(a)!.Value;
        string t = own is not null ? System.IO.File.ReadAllText(own).Replace("\r", "") : rcread.start(a, o); var fl = game.flags(a);
        foreach (string q in steps) {                          // step=TEXT: the first step of the search whose kind and name contain TEXT, or (step=KIND*) the best one of a kind
            var S = new rcread.Src(t); var X = (rcvars.alternatives(S) + rcread.alternatives(S)).Where(x => q.EndsWith('*') ? x.Item1 == q.Cut(0, -1) : (x.Item1 + " " + x.Item2).Contains(q)).Select(x => (x.Item1 + " " + x.Item2, x.Item3(S)?.text())).Where(x => x.Item2 is not null).ToList(); if (X.Count == 0) { print("no step " + q); continue; }
            var Z = rcbatch.run(new(X.Select((x, k) => ((Val)(long)k, x.Item2!, int64(a, 16), size))), fl); var b = Enumerable.Range(0, X.Count).MinBy(k => rcread.dist(Z[(long)k])); print("step:", X[b].Item1); t = X[b].Item2!;
        }
        if (each is not null) {
            var S = new rcread.Src(t); var X = (rcvars.alternatives(S) + rcread.alternatives(S)).Where(x => each == "*" || x.Item1 == each).Select(x => (x.Item1 + " " + x.Item2, x.Item3(S)?.text())).Where(x => x.Item2 is not null).DistinctBy(x => x.Item2).ToList();
            X.Insert(0, ("(as it is)", t)); var Z = rcbatch.run(new(X.Select((x, k) => ((Val)(long)k, x.Item2!, int64(a, 16), size))), fl); print(X.Count - 1, "steps");
            foreach (int k in new[] { 0 }.Concat(Enumerable.Range(1, X.Count - 1).OrderBy(k => (rcread.skeleton(Z[(long)k]), rcread.dist(Z[(long)k]))).Take(40))) print(F("%5d %5d  %s", rcread.skeleton(Z[(long)k]), rcread.dist(Z[(long)k]), X[k].Item1.Cut(null, 150)));
            return;
        }
        long i = t.Index("rt_fn(");
        if (hand.Count > 0) {
            string head = t.Cut(null, t.RIndex("\n", 0, i) + 1);
            foreach (string f in hand) {
                var T = System.IO.File.ReadAllText(f).Replace("\r", "").Split("----\n"); var R = rcbatch.run(new(T.Select((y, k) => ((Val)k, head + y, int64(a, 16), size))), fl);
                foreach (long k in range(T.Length)) print(F("%d rows %d %s", k, rcread.dist(R[k]), (R[k].err ?? "").Cut(null, 160)), " | ".Join(R[k].diff.Cut(null, 3).Select(d => $"{d.tag} {g(d.G).Cut(null, 120)} <> {g(d.O).Cut(null, 120)}")));
            }
            return;
        }
        print(fl); print(t.Cut(t.RIndex("\n", 0, i) + 1));
        var x = rcbatch.run([(0, t, int64(a, 16), size)], fl)[0]; print("rows", rcread.dist(x), (x.err ?? "").Cut(null, 200));
        static string g(Lst<rccmp.GI> I) => "; ".Join(I.Select(i => str(i).Cut(null, 70)));
        foreach (var d in x.diff) print(F("   %s | %s | %s", d.tag, g(d.G), g(d.O)));
    }
}
