namespace scripts;

/// <summary>places NAME OUT [n=N] [each=TEXTS] [seed=S] [min=ROWS] [max=ROWS]: for misses of a sample (runs/low/NAME.json) every single step of the search is applied alone to the first text, and judged at every
/// wrong place of its own (a stretch of differing rows), not by the whole function.  Tells for large functions whether the needed change is among the steps the reader knows, and what it does to the rest.
/// NAME.jsonl: results of the full reader, judged from the text the search ended with.
/// runs/low/OUT.json: [address, size, rows, texts, places, error, skeleton rows of the whole, the steps with fewer of them [skeleton rows, rows, kind, name]]; places: [[first row, last row, skeleton rows, rows, best skeleton, kind, name, best rows, kind, name, rows of the whole then] ..]</summary>
public static class places {
    const int GAP = 3; static readonly string? ONLY = env("RC_places");          // RC_places=nameless: only the steps of rcname
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16), each = (long)H[2];
        try {
            var s = new rcread.Src(H.As<Lst<Val>>()!.Count > 3 ? (string)H[3]! : rcread.start(a)); var fl = game.flags(a); string text = s.text(); var r0 = rcbatch.run([((Val)0L, text, va, size)], fl)[0L]; long d = rcread.dist(r0);
            if (r0.G is null || r0.O is null) return new Lst<Val>([a, size, d, 0, Val.Of(new Lst<Val>()), "no comparison"]);
            var P = new List<(int lo, int hi, long skel, long rows)>();
            foreach (var p in rcread.spread(r0).parts.OrderBy(p => p.lo)) if (P.Count > 0 && p.lo - P[^1].hi <= GAP) P[^1] = (P[^1].lo, Math.Max(P[^1].hi, p.hi), P[^1].skel + p.skel, P[^1].rows + p.rows); else P.Add(p);
            var seen = new HashSet<string> { text }; var T = new List<(string kind, string nam, string text)>();
            var all0 = rcvars.alternatives(s) + rcread.alternatives(s); foreach (var (kind, nam, g) in ONLY == "nameless" ? rcname.alternatives(s, all0) : rcname.STEPS ? all0 + rcname.alternatives(s, all0) : all0) { string? t; try { t = g(s)?.text(); } catch (Exception e) when (e is not SystemExit) { continue; } if (t is not null && seen.Add(t)) T.Add((kind, nam, t)); }
            var L = T.GroupBy(x => x.kind).SelectMany(g => g.Select((x, i) => (i, x))).OrderBy(x => x.i).Select(x => x.x).Take((int)each).ToList();
            var K = P.Select(p => (skel: p.skel, sk: "", sn: "", rows: p.rows, rk: "", rn: "", all: d)).ToArray();
            long k0 = P.Sum(p => p.skel); var W = new List<(long skel, long rows, string kind, string nam)>();
            for (int from = 0; from < L.Count; from += 200) {
                var part = L.Skip(from).Take(200).ToList(); var R = rcbatch.run(new(part.Select((x, i) => ((Val)(long)i, x.text, va, size))), fl);
                for (int i = 0; i < part.Count; i++) {
                    var r = R[(long)i]; if (r.G is null || r.O is null || rcread.dist(r) >= 1 << 20) continue; var Q = rcread.spread(r).parts; long all = rcread.dist(r); long sk = Q.Sum(q => q.skel); if (sk < k0) W.Add((sk, all, part[i].kind, part[i].nam));
                    for (int k = 0; k < P.Count; k++) {
                        long x = 0, y = 0; foreach (var q in Q) if (q.lo <= P[k].hi + 1 && q.hi >= P[k].lo - 1) { x += q.skel; y += q.rows; }
                        if (x < K[k].skel) (K[k].skel, K[k].sk, K[k].sn) = (x, part[i].kind, part[i].nam); if (y < K[k].rows || y == K[k].rows && K[k].rk != "" && all < K[k].all) (K[k].rows, K[k].rk, K[k].rn, K[k].all) = (y, part[i].kind, part[i].nam, all);
                    }
                }
            }
            return new Lst<Val>([a, size, d, (long)L.Count, Val.Of(new Lst<Val>(P.Select((p, k) => Val.Of(new Lst<Val>([(long)p.lo, (long)p.hi, p.skel, p.rows, K[k].skel, K[k].sk, K[k].sn, K[k].rows, K[k].rk, K[k].rn, K[k].all]))))), "", k0, Val.Of(new Lst<Val>(W.OrderBy(w => w.skel).ThenBy(w => w.rows).Take(6).Select(w => Val.Of(new Lst<Val>([w.skel, w.rows, w.kind, w.nam])))))]);
        } catch (Exception e) { return new Lst<Val>([a, size, 1 << 20, 0, Val.Of(new Lst<Val>()), errname(e) + ": " + e.Message.Cut(0, 120)]); }
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); long most = long.Parse(opt("max") ?? "100000"), least = long.Parse(opt("min") ?? "1"), each = long.Parse(opt("each") ?? "1200"); var A = new List<(uint, object?)>(); uint seed = uint.Parse(opt("seed") ?? "7");
        var In = W[0].EndsWith(".jsonl") ? new Lst<Val>(System.IO.File.ReadLines(rcpath.in_project($"runs/low/{W[0]}")).Select(l => Json.loads(l).As<Obj>()!).Where(o => o.Has("text") && on(o.Get("text"))).Select(o => Val.Of(new Lst<Val>([o["addr"], o["size"], o["rows"], o["text"]])))) : Json.loads(read(rcpath.in_project($"runs/low/{W[0]}.json"))).As<Lst<Val>>()!;
        foreach (var z in In) if (z[2].IsInt && (long)z[2] is var d && d >= least && d <= most) {
            uint h = unchecked(seed * 2654435761u); foreach (char q in (string)z[0]!) h = unchecked((h ^ q) * 16777619u); A.Add((h, Val.Of(W[0].EndsWith(".jsonl") ? new Lst<Val>([z[0], z[1], each, z[3]]) : new Lst<Val>([z[0], z[1], each]))));
        }
        var B = A.OrderBy(x => x.Item1).Select(x => x.Item2).Take(int.Parse(opt("n") ?? "40")).ToList(); var R = new List<Lst<Val>>(); foreach (var z in Pool.map("scripts.places.f", B, game.procs)) if (z.As<Lst<Val>>() is { } o) R.Add(o);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{W[1]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var P = R.Where(o => (string)o[5]! == "").SelectMany(o => o[4].As<Lst<Val>>()!.Select(p => (o, p: p.As<Lst<Val>>()!))).ToList(); long c(Func<(Lst<Val> o, Lst<Val> p), bool> t) => P.Count(t);
        print($"{W[0]}: {R.Count} functions, {R.Count(o => (string)o[5]! != "")} failed, {P.Count} places, {R.Sum(o => (long)o[3])} texts");
        foreach (var (n, t) in new (string, Func<(Lst<Val> o, Lst<Val> p), bool>)[] { ("other instructions", x => (long)x.p[2] > 0), ("registers, frame, order", x => (long)x.p[2] == 0) }) {
            long all = c(t); if (all == 0) continue;
            print($"  {n}: {all} places; one step makes the place right {c(x => t(x) && (long)x.p[7] == 0)} (whole function nearer {c(x => t(x) && (long)x.p[7] == 0 && (long)x.p[10] < (long)x.o[2])}), right but for registers {c(x => t(x) && (long)x.p[4] == 0)}, nearer {c(x => t(x) && (long)x.p[7] < (long)x.p[3])}, nothing helps {c(x => t(x) && (long)x.p[7] == (long)x.p[3] && (long)x.p[4] == (long)x.p[2])}");
        }
        foreach (var g in P.Where(x => (long)x.p[7] == 0).GroupBy(x => (string)x.p[8]!).OrderByDescending(g => g.Count()).Take(16)) print($"    {g.Count(),4} {g.Key}");
    }
}
