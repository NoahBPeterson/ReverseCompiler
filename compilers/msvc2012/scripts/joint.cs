namespace scripts;

/// <summary>joint FILE.jsonl OUT [n=N] [rounds=R] [each=TEXTS]: texts the search got stuck on.  The search accepts a step only when the whole function has fewer differing rows; a step that makes one place right often moves registers
/// elsewhere.  Here every step is judged at the places: for each wrong place the step that makes it right is taken, all of them are applied together, then the next round starts from there.
/// runs/low/OUT.json: [address, size, [[rows, skeleton rows, places, steps taken] for every round, the first is the start], error, text of the best round]</summary>
public static class joint {
    const int GAP = 3;
    static List<(int lo, int hi, long skel, long rows)> places(rccmp.Res r) {
        var P = new List<(int lo, int hi, long skel, long rows)>();
        foreach (var p in rcread.spread(r).parts.OrderBy(p => p.lo)) if (P.Count > 0 && p.lo - P[^1].hi <= GAP) P[^1] = (P[^1].lo, Math.Max(P[^1].hi, p.hi), P[^1].skel + p.skel, P[^1].rows + p.rows); else P.Add(p);
        return P;
    }
    static List<(string kind, string nam, Func<rcread.Src, rcread.Src?> go)> steps(rcread.Src s) { var L = new List<(string, string, Func<rcread.Src, rcread.Src?>)>(); foreach (var (kind, nam, g) in rcvars.alternatives(s) + rcread.alternatives(s)) L.Add((kind, nam, x => g(x))); return L; }
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16), each = (long)H[2], rounds = (long)H[4]; var log = new Lst<Val>(); string best = (string)H[3]!; long least = 1 << 20;
        try {
            var s = new rcread.Src(best); var fl = game.flags(a); var had = new HashSet<string>();
            for (int rd = 0; rd <= rounds; rd++) {
                string text = s.text(); if (!had.Add(text)) break; var r0 = rcbatch.run([((Val)0L, text, va, size)], fl)[0L]; if (r0.G is null || r0.O is null) return new Lst<Val>([a, size, Val.Of(log), "no comparison", best]);
                long d = rcread.dist(r0); var P = places(r0); if (rd == 0) log.Add(Val.Of(new Lst<Val>([d, P.Sum(p => p.skel), (long)P.Count, 0L]))); else log[^1] = Val.Of(new Lst<Val>([d, P.Sum(p => p.skel), (long)P.Count, log[^1][3]])); if (d < least) (least, best) = (d, text); if (d == 0 || rd == rounds) break;
                var S = steps(s); var T = new List<(string kind, string nam, string text)>(); var seen = new HashSet<string> { text };
                foreach (var (kind, nam, g) in S) { string? t; try { t = g(s)?.text(); } catch (Exception e) when (e is not SystemExit) { continue; } if (t is not null && seen.Add(t)) T.Add((kind, nam, t)); }
                var L = T.GroupBy(x => x.kind).SelectMany(g => g.Select((x, i) => (i, x))).OrderBy(x => x.i).Select(x => x.x).Take((int)each).ToList(); var K = P.Select(_ => (kind: "", nam: "", all: long.MaxValue)).ToArray();
                for (int from = 0; from < L.Count; from += 200) {
                    var part = L.Skip(from).Take(200).ToList(); var R = rcbatch.run(new(part.Select((x, i) => ((Val)(long)i, x.text, va, size))), fl);
                    for (int i = 0; i < part.Count; i++) {
                        var r = R[(long)i]; if (r.G is null || r.O is null || rcread.dist(r) >= 1 << 20) continue; var Q = rcread.spread(r).parts; long all = rcread.dist(r);
                        for (int k = 0; k < P.Count; k++) if (all < K[k].all && !Q.Any(q => q.lo <= P[k].hi + 1 && q.hi >= P[k].lo - 1)) K[k] = (part[i].kind, part[i].nam, all);
                    }
                }
                // the best ones first: a step may change what the next one is called, then it is left out
                var now = s; long taken = 0; foreach (var c in K.Where(c => c.kind != "").Distinct().OrderBy(c => c.all)) { try { var g = steps(now).FirstOrDefault(z => z.kind == c.kind && z.nam == c.nam); if (g.go is null || g.go(now) is not { } next) continue; var q = rcbatch.run([((Val)0L, next.text(), va, size)], fl)[0L]; if (q.G is null || q.O is null || rcread.dist(q) >= 1 << 20) continue; now = next; taken++; } catch (Exception e) when (e is not SystemExit) { } }
                if (taken == 0) break; s = now; log.Add(Val.Of(new Lst<Val>([-1L, -1L, -1L, taken])));
            }
            return new Lst<Val>([a, size, Val.Of(log), "", best]);
        } catch (Exception e) { return new Lst<Val>([a, size, Val.Of(log), errname(e) + ": " + e.Message.Cut(0, 120), best]); }
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault(); var W = argv.Where(x => !x.Contains('=')).ToList(); long each = long.Parse(opt("each") ?? "1200"), rounds = long.Parse(opt("rounds") ?? "3"); int n = int.Parse(opt("n") ?? "1000");
        var B = System.IO.File.ReadLines(rcpath.in_project($"runs/low/{W[0]}")).Select(l => Json.loads(l).As<Obj>()!).Where(o => o.Has("text") && on(o.Get("text")) && o.Get("rows") is { } q && q != 0).OrderBy(o => o.Long("rows")).Take(n)
            .Select(o => (object?)Val.Of(new Lst<Val>([o["addr"], o["size"], each, o["text"], rounds]))).ToList();
        var R = new List<Lst<Val>>(); foreach (var z in Pool.map("scripts.joint.f", B, game.procs)) if (z.As<Lst<Val>>() is { } o) R.Add(o); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{W[1]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        foreach (var o in R) print($"{o[0]} {o[1],5}  " + string.Join("  ->  ", o[2].As<Lst<Val>>()!.Select(r => $"{r[0]} rows {r[2]} places ({r[3]})")) + "  " + o[3]);
    }
}
