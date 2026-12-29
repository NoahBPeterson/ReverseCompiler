namespace scripts;

/// <summary>placedeep NAME.jsonl OUT [n=N] [places=K] [beam=B] [each=TEXTS] [depth=D] [seed=S]: is a wrong place without a repair missing a form, or does it need several steps together?  For the texts the full search ended with (runs/low/NAME.jsonl): up to K places
/// per function that no single step of the search makes right are taken alone; from the B best texts for this place (by its own rows, then the whole) all steps are tried again, up to D deep.  Only the rows of the place count, the rest of the function may get worse.
/// runs/low/OUT.json: [address, size, rows, [[first row, last row, rows, skeleton rows, best rows after 1, 2, .. steps, whole function with the best, the steps]], error].  A test of the search, no rule comes from it.</summary>
public static class placedeep {
    const int GAP = 3;
    sealed record State(string text, long y, long all, string path);
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16); int each = (int)(long)H[2]!, beam = (int)(long)H[4]!, most = (int)(long)H[5]!, depth = (int)(long)H[6]!;
        try {
            var s = new rcread.Src((string)H[3]!); var fl = game.flags(a); string text = s.text(); var r0 = rcbatch.run([((Val)0L, text, va, size)], fl)[0L]; long d = rcread.dist(r0); if (r0.G is null || r0.O is null) return new Lst<Val>([a, size, d, Val.Of(new Lst<Val>()), "no comparison"]);
            var P = new List<(int lo, int hi, long skel, long rows)>();
            foreach (var p in rcread.spread(r0).parts.OrderBy(p => p.lo)) if (P.Count > 0 && p.lo - P[^1].hi <= GAP) P[^1] = (P[^1].lo, Math.Max(P[^1].hi, p.hi), P[^1].skel + p.skel, P[^1].rows + p.rows); else P.Add(p);
            long local(rccmp.Res r, int k) { long y = 0; foreach (var q in rcread.spread(r).parts) if (q.lo <= P[k].hi + 1 && q.hi >= P[k].lo - 1) y += q.rows; return y; }
            List<(string text, string path, rccmp.Res r)> round(string from, string path, HashSet<string> seen) {
                var o = new rcread.Src(from); var T = new List<(string kind, string nam, string text)>();
                foreach (var (kind, nam, g) in rcvars.alternatives(o) + rcread.alternatives(o)) { string? t; try { t = g(o)?.text(); } catch (Exception e) when (e is not SystemExit) { continue; } if (t is not null && seen.Add(t)) T.Add((kind, nam, t)); }
                var L = T.GroupBy(x => x.kind).SelectMany(g => g.Select((x, i) => (i, x))).OrderBy(x => x.i).Select(x => x.x).Take(each).ToList(); var got = new List<(string, string, rccmp.Res)>();
                for (int at = 0; at < L.Count; at += 200) { var part = L.Skip(at).Take(200).ToList(); var R = rcbatch.run(new(part.Select((x, i) => ((Val)(long)i, x.text, va, size))), fl); for (int i = 0; i < part.Count; i++) { var r = R[(long)i]; if (r.G is not null && r.O is not null && rcread.dist(r) < 1 << 20) got.Add((part[i].text, path + " | " + part[i].kind + " " + part[i].nam, r)); } }
                return got;
            }
            var first = round(text, "", [text]); var Out = new Lst<Val>(); int done = 0;
            foreach (int k in Enumerable.Range(0, P.Count).OrderBy(k => (k * 7 + 3) % Math.Max(1, P.Count))) {
                var B = first.Select(x => new State(x.text, local(x.r, k), rcread.dist(x.r), x.path)).OrderBy(x => (x.y, x.all)).ToList(); if (B.Count == 0 || B[0].y == 0) continue; if (done++ >= most) break;
                var best = new Lst<Val> { (Val)B[0].y }; var top = B[0]; var front = B.Where(x => x.y != P[k].rows || x.all != d).Take(beam).ToList(); var seen = new HashSet<string> { text };
                for (int n = 1; n < depth && top.y > 0; n++) {
                    var next = new List<State>(); foreach (var b in front) { foreach (var x in round(b.text, b.path, seen)) next.Add(new State(x.text, local(x.r, k), rcread.dist(x.r), x.path)); if (next.Any(x => x.y == 0)) break; }
                    if (next.Count == 0) break; next = next.OrderBy(x => (x.y, x.all)).ToList(); if (next[0].y < top.y || next[0].y == top.y && next[0].all < top.all) top = next[0]; best.Add(top.y); front = next.Take(beam).ToList();
                }
                Out.Add(Val.Of(new Lst<Val>([(long)P[k].lo, (long)P[k].hi, P[k].rows, P[k].skel, Val.Of(best), top.all, top.path])));
            }
            return new Lst<Val>([a, size, d, Val.Of(Out), ""]);
        } catch (Exception e) { return new Lst<Val>([a, size, 1 << 20, Val.Of(new Lst<Val>()), errname(e) + ": " + e.Message.Cut(0, 120)]); }
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault(); long num(string k, long n) => long.Parse(opt(k) ?? n.ToString()); var W = argv.Where(x => !x.Contains('=')).ToList(); var A = new List<(uint, object?)>(); uint seed = (uint)num("seed", 1);
        foreach (string l in System.IO.File.ReadLines(rcpath.in_project($"runs/low/{W[0]}"))) {
            var o = Json.loads(l).As<Obj>()!; if (!o.Has("text") || !on(o.Get("text")) || (long)o["rows"] == 0) continue; string z = (string)o["addr"]!; uint h = unchecked(seed * 2654435761u); foreach (char q in z) h = unchecked((h ^ q) * 16777619u);
            A.Add((h, Val.Of(new Lst<Val>([o["addr"], o["size"], num("each", 400), o["text"], num("beam", 4), num("places", 2), num("depth", 2)]))));
        }
        var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.placedeep.f", A.OrderBy(x => x.Item1).Select(x => x.Item2).Take((int)num("n", 40)).ToList(), game.procs)) if (z.As<Lst<Val>>() is { } o) { R.Add(Val.Of(o)); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{W[1]}.json"), Json.dumps(R)); }
        var Q = R.SelectMany(o => o.As<Lst<Val>>()![3].As<Lst<Val>>()!.Select(p => p.As<Lst<Val>>()!)).ToList();
        print($"{R.Count} functions, {R.Count(o => (string)o.As<Lst<Val>>()![4]! != "")} failed, {Q.Count} places no single step repairs; right after more steps {Q.Count(p => (long)p[4].As<Lst<Val>>()![-1L] == 0)}, nearer {Q.Count(p => p[4].As<Lst<Val>>()! is var b && (long)b[-1L] != 0 && (long)b[-1L] < (long)b[0])}, rows {Q.Sum(p => (long)p[2])} -> {Q.Sum(p => (long)p[4].As<Lst<Val>>()![0L])} -> {Q.Sum(p => (long)p[4].As<Lst<Val>>()![-1L])}");
    }
}
