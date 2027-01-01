namespace scripts;

/// <summary>numord PROJECT @LIST OUT: TEST SET, analysis of letter A (counts only).  For every known function of the list: the true first list (GlobalOptimize:enter) and the
/// first list of the text the printer makes from it (rcil2c.Printer).  When the two have the same number of instructions they are paired in order, and so are the symbols their
/// operands name; then, per kind of symbol (5 parameters, 4 locals, 3 temporaries), the pairs of symbols whose numbers stand in another order in the printed list.  The numbers
/// decide the order of the parts of a commutative sum and of ties further on (rc_passes 8, 13; SymGarbageCollection 10090610 frees and hands out numbers again, a local takes its
/// number at its first reference and those of an expanded function behind them, GetInlinee 10094f00).  Result per function: {kind: [symbols paired, pairs turned round]}.</summary>
public static class numord {
    public static object? f(Val q) {
        string project = (string)q[0]; var A = q[1].As<Lst<Val>>()!; var o = new Lst<Tup>();
        levels.turn(project);
        Dict<long, rcext.Truth> T;
        try { T = levels.truths(project, A); }
        catch (Exception e) { return new Lst<Tup>(A.Select(a => new Tup(hex((long)a), Val.Of(new Obj([("err", errname(e) + " " + e.Message.Cut(0, 100))]))))); }
        foreach (var (a, t) in T.Items) {
            var d = new Obj(); o.Add(new Tup(hex(a), Val.Of(d)));
            if (t.first is null || t.rows != 0) { d["err"] = "no true list or the source's own compile differs"; continue; }
            try {
                string text = new rcil2c.Printer(t.first).text();
                var F2 = rcil0.capture(text, t.flags! + ["/w"], point: "GlobalOptimize:enter", only: n => n == "rt_fn").funcs.Get("rt_fn");
                if (F2 is null) { d["err"] = "no printed list"; continue; }
                var F1 = t.first;
                Lst<rcil.Row> ia = new(F1.rows.Where(x => (x.fl & 1) != 0)), ib = new(F2.rows.Where(x => (x.fl & 1) != 0));
                if (ia.Count != ib.Count) { d["err"] = $"instructions {ia.Count} against {ib.Count}"; continue; }
                var pair = new Dict<long, long>();
                foreach (var (x, y) in zip(ia, ib))
                    foreach (var (la, lb) in new[] { (x.src ?? [], y.src ?? []), (x.dst ?? [], y.dst ?? []) })
                        foreach (var (m, n) in zip(la, lb))
                            foreach (var (u, v) in new[] { (m.sym, n.sym), (m.msym, n.msym) })
                                if (on(u) && on(v)) pair.SetDefault(u!.Value, v!.Value);
                foreach (long k in new long[] { 5, 4, 3 }) {
                    var S = pair.Items.Where(z => F1.syms.Get(z.k)?.kind == k && F2.syms.Has(z.v) && (F1.syms[z.k].@base is null or 0 || F1.syms[z.k].@base == z.k))
                        .Select(z => (F1.syms[z.k].id!.Value, F2.syms[z.v].id!.Value)).ToLst();
                    long turned = 0;
                    for (int i = 0; i < S.Count; i++) for (int j = i + 1; j < S.Count; j++) if (Math.Sign(S[i].Item1 - S[j].Item1) != Math.Sign(S[i].Item2 - S[j].Item2)) turned++;
                    d[k.ToString()] = Val.Of(new Lst<Val> { S.Count, turned });
                }
            }
            catch (Exception e) { d["err"] = errname(e) + " " + e.Message.Cut(0, 100); }
        }
        return o;
    }

    public static void main(Lst<string> argv) {
        string p = argv[0]; var C = new Lst<object?>();
        foreach (string l in System.IO.File.ReadLines(argv[1][1..])) if (l.Trim() != "") C.Add(new Tup(p, Val.Of(new Lst<Val> { int64(l.Trim().SplitBy(" ")[0].Replace(p + ":", ""), 16) })));
        var R = flat(Pool.map("scripts.numord.f", C, game.procs).Select(c => c.As<Lst<Val>>()!));
        Json.dump(R, rcpath.in_project($"runs/low/{argv[2]}.json"));
        var ok = R.Where(r => !r[1].As<Obj>()!.Has("err")).ToLst();
        print($"{R.Count} functions, {ok.Count} with paired lists");
        foreach (var k in new[] { "5", "4", "3" }) {
            var S = ok.Select(r => r[1].As<Obj>()![k].As<Lst<Val>>()!).ToLst();
            print($"kind {k}: functions with symbols {S.Count(s => (long)s[0] > 1)}, with turned pairs {S.Count(s => (long)s[1] > 0)}, symbols {S.Sum(s => (long)s[0])}, turned pairs {S.Sum(s => (long)s[1])}");
        }
    }
}
