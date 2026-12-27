namespace scripts;

/// <summary>shrink OUT NAME..: functions the whole reader made exact and the first text did not (results runs/low/NAME.jsonl). The lines in which the exact text differs from the first text (same axis values) are taken back
/// group by group, then line by line, as long as the function stays exact: what is left are the decisions the first text gets wrong. runs/low/OUT.jsonl: {addr, size, low, how, need: [[before, after, line above], ..], eff: [[rows, error, difference] without that one change, ..], all}</summary>
public static class shrink {
    sealed record Piece(Lst<string> a, Lst<string> b, string above);

    /// <summary>[address, axis values, exact text, size, rows of the first text]</summary>
    public static object? f(Val v) {
        string a = (string)v[0]; long va = int64(a, 16), size = (long)v[3]; var fl = game.flags(a);
        var o = new Obj { { "addr", a }, { "size", size }, { "low", v[4] }, { "how", v[1] } };
        rcread.Src A, B;
        try { A = new(rcread.start(a, v[1].As<Obj>())); B = new((string)v[2]); } catch (Exception e) { o["err"] = $"{errname(e)}: {e.Message.Cut(0, 80)}"; return o; }
        var name = re.compile(@"\b([av]\d+)(\[[^\]]*\])?;$");
        string of(string d) => name.search(d)?.g(1) ?? d;
        var types = B.decl.Where(d => A.decl.Any(x => of(x) == of(d) && x != d)).ToLst();                       // same variable, another type
        var P = new Lst<Piece>();                                                                                // the body as pieces: equal ones have b == a
        long i = 0, j = 0; string above = "";
        foreach (var (x, y, n) in new SequenceMatcher<string>(A.body, B.body).get_matching_blocks()) {
            if (x > i || y > j) P.Add(new(A.body.Cut(i, x), B.body.Cut(j, y), above));
            foreach (long k in range(n)) { above = A.body[x + k]; P.Add(new([above], [above], "")); }
            (i, j) = (x + n, y + n);
        }
        bool same(Piece p) => p.a.SequenceEqual(p.b);
        var extra = A.head.Cut(0, -1).Where(x => !B.head.Contains(x)).ToLst();
        string made(Lst<Piece> Q, IEnumerable<string> T, bool sig) {
            var s = new rcread.Src { head = B.head.Cut(0, -1) + extra + [sig ? B.head[-1L] : A.head[-1L]] };
            var D = new Lst<string>(B.decl.Select(d => T.Contains(d) || !types.Contains(d) ? d : A.decl.First(x => of(x) == of(d))));
            D.Extend(A.decl.Where(x => !B.decl.Any(d => of(d) == of(x))));
            s.decl = D; s.body = new(Q.SelectMany(p => p.b));
            return s.text();
        }
        Lst<bool> test(Lst<string> T) {
            Dict<Val, rccmp.Res> X;
            try { X = rcbatch.run(new(T.Select((t, k) => ((Val)(long)k, t, va, size))), fl); } catch (Exception) { return new(T.Select(_ => false)); }
            return new(range(T.Count).Select(k => X.TryGet(k, out var r) && r is not null && rcread.dist(r) == 0));
        }
        var on = types.Copy(); bool sg = A.head[-1L] != B.head[-1L];
        if (!test([made(P, on, true)])[0]) { extra = []; if (!test([made(P, on, true)])[0]) { o["err"] = "not exact again"; return o; } }
        long all = P.Count(p => !same(p)) + on.Count + (sg ? 1 : 0);
        foreach (int round in new[] { 0, 1 }) {
            if (round == 1) {                                                                                    // line by line
                var Q = new Lst<Piece>();
                foreach (var p in P)
                    if (same(p) || p.a.Count + p.b.Count < 2 || p.a.Count == 1 && p.b.Count == 1) Q.Add(p);
                    else if (p.a.Count == p.b.Count) foreach (var (x, y) in zip(p.a, p.b)) Q.Add(new([x], [y], p.above));
                    else if (p.a.Count == 0) foreach (string y in p.b) Q.Add(new([], [y], p.above));
                    else if (p.b.Count == 0) foreach (string x in p.a) Q.Add(new([x], [], p.above));
                    else Q.Add(p);
                P = Q;
            }
            while (true) {
                var K = range(P.Count).Where(k => !same(P[k])).ToLst();
                if (K.Count + on.Count == 0 && !sg) break;
                Lst<Piece> back(Lst<Piece> Q, long k) { var R = Q.Copy(); R[k] = new(Q[k].a, Q[k].a, ""); return R; }
                var T = new Lst<string>(K.Select(k => made(back(P, k), on, sg)));
                T.Extend(on.Select(d => made(P, on.Where(x => x != d), sg)));
                if (sg) T.Add(made(P, on, false));
                var ok = test(T); bool any = false; int left = ok.Count(x => x);
                foreach (var (n, k) in enumerate(K)) if (ok[n]) { var Q = back(P, k); if (left == 1 || !any || test([made(Q, on, sg)])[0]) { P = Q; any = true; } }
                foreach (var (n, d) in enumerate(on.Copy())) if (ok[K.Count + n]) { var U = on.Where(x => x != d).ToLst(); if (!any || test([made(P, U, sg)])[0]) { on = U; any = true; } }
                if (sg && ok[-1L] && (!any || test([made(P, on, false)])[0])) { sg = false; any = true; }
                if (!any) break;
            }
        }
        var need = new Lst<Val>();
        foreach (var p in P) if (!same(p)) need.Add(Val.Of(new Lst<object?> { p.a, p.b, p.above }));
        foreach (string d in on) need.Add(Val.Of(new Lst<object?> { new Lst<string> { A.decl.First(x => of(x) == of(d)) }, new Lst<string> { d }, "declaration" }));
        if (sg) need.Add(Val.Of(new Lst<object?> { new Lst<string> { A.head[-1L] }, new Lst<string> { B.head[-1L] }, "signature" }));
        // what the code looks like with one of them taken back: [rows, differing groups]
        Lst<Piece> undo(long k) { var R = P.Copy(); R[k] = new(P[k].a, P[k].a, ""); return R; }
        var V = new Lst<string>(range(P.Count).Where(k => !same(P[k])).Select(k => made(undo(k), on, sg)));
        V.Extend(on.Select(d => made(P, on.Where(x => x != d), sg)));
        if (sg) V.Add(made(P, on, false));
        var eff = new Lst<Val>();
        try {
            var X = rcbatch.run(new(V.Select((t, k) => ((Val)(long)k, t, va, size))), fl);
            foreach (long k in range(V.Count))
                eff.Add(X.TryGet(k, out var r) && r is not null ? Val.Of(new Lst<object?> { rcread.dist(r), (r.err ?? "").Cut(0, 100), new Lst<object?>(r.diff.Cut(0, 14).Select(x => (object?)new Lst<object?> { x.tag,
                    new Lst<string>(x.G.Select(i => str(i))).Cut(0, 12), new Lst<string>(x.O.Select(i => str(i))).Cut(0, 12) })) }) : Val.Of(new Lst<object?>()));
        } catch (Exception) { }
        o["eff"] = Val.Of(eff);
        o["all"] = all; o["need"] = Val.Of(need); o["text"] = made(P, on, sg);
        return o;
    }

    public static void main(Lst<string> argv) {
        var W = new Lst<object?>(); var had = new Set<string>();
        foreach (string n in argv.Cut(1))
            foreach (string l in lines(rcpath.in_project($"runs/low/{n}.jsonl"))) {
                var r = Json.loads(l).As<Obj>()!;
                if (r.Get("rows") != 0 || r.Get("low") == 0 || !had.Add(r.Str("addr"))) continue;
                W.Add(new Tup(r.Str("addr"), Val.Of(r.Get("how").As<Obj>() ?? new()), r.Str("text"), r.Get("size"), r.Get("low")));
            }
        print(W.Count, "functions"); if (argv.Count > 0 && env("RC_NOTURN") != "1") heavy.turn(); double t0 = time(); long k = 0, bad = 0, sum = 0;
        using (var w = writer(rcpath.in_project($"runs/low/{argv[0]}.jsonl"), more: false, crlf: false))
            foreach (var z in Pool.map("scripts.shrink.f", W, int64(env("RC_PROCS") ?? "2"))) {
                var r = z.As<Obj>()!; w.WriteLine(Json.dumps(r)); w.Flush(); k++;
                if (r.Has("err")) bad++; else sum += r.Get("need").As<Lst<Val>>()!.Count;
            }
        print(k, "done,", bad, "without a result,", sum, "changes needed,", (long)(time() - t0), "s");
    }
}
