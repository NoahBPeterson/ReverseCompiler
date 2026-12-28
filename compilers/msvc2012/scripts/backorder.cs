namespace scripts;

/// <summary>backorder FILE.json KEY,KEY.. [n=N] [out=NAME]: functions whose first text gives the right instructions in another order (FILE: key -> [[rows, size, address], ..]): the scheduler asked backwards (rcback.order), its answers
/// written into the text, compiled and compared.  Counted: exact ones, texts tried</summary>
public static class backorder {
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string text = new rcread.Src(rcread.start(a)).text(); var fl = game.flags(a); long d0 = -1, d = -1; int runs = 0;
            for (int round = 0; round < 3; round++) {
                var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn"); if (r.ok != true) { res["err"] = "text: " + (r.err ?? "").Cut(0, 100); return res; }
                long now = rcread.dist(r); if (round == 0) d0 = d = now; if (now == 0) break; var S = rcback.order(text, fl, r); if (S is null) { res["err" + round] = "nothing to say"; break; }
                res["stretches" + round] = S.Count; res["known" + round] = S.Count(z => z.any.Count > 0 || z.all.Count > 0); var T = rcback.texts(text, S); res["texts" + round] = T.Count; if (T.Count == 0) break; runs += (int)T.Count;
                var X = rcbatch.run(new(T.Select((t, i) => ((Val)(long)i, t, va, size))), fl); var best = X.Items.Where(q => q.v.ok == true).Select(q => (rcread.dist(q.v), (long)q.k)).DefaultIfEmpty((1L << 20, 0L)).Min(); if (best.Item1 >= d) break; d = best.Item1; text = T[best.Item2]; if (d == 0) break;
            }
            res["before"] = d0; res["rows"] = d; res["tried"] = runs; res["text"] = text;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); }
        return res;
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); var J = Json.loads(read(W[0])).As<Obj>()!; var A = new List<object?>(); foreach (string k in W[1].Split(',')) foreach (var z in J[k].As<Lst<Val>>()!) A.Add(new Lst<Val>([z[2], z[1]]));
        if (opt("n") is { } n) A = A.Take(int.Parse(n)).ToList(); var all = new List<Obj>(); foreach (var z in Pool.map("scripts.backorder.f", A, game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        var T = all.Where(o => o.Has("rows")).ToList(); print($"{all.Count} functions, {all.Count - T.Count} without an answer; exact now {T.Count(o => (long)o["rows"] == 0)}, nearer {T.Count(o => (long)o["rows"] > 0 && (long)o["rows"] < (long)o["before"])}, texts {T.Sum(o => (long)o["tried"])}");
        foreach (var g in all.Where(o => o.Has("err")).GroupBy(o => o.Str("err").Cut(0, 70)).OrderByDescending(g => g.Count()).Take(5)) print($"  {g.Count()} {g.Key}");
        if (opt("out") is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
