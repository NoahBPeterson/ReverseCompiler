using System; using System.Linq; using System.Collections.Generic;
namespace scripts;
/// <summary>echo N SEED NAME [MIN MAX]: directed repair of first texts, no known source needed. Text from the bytes -> compiler -> its list behind the optimizer against the list lifted from the bytes; values that stood in a variable of their own and do not any more
/// are kept apart in the next text, four rounds at the most. Counts exact functions per round -> runs/low/NAME.jsonl</summary>
public static class echo {
    static readonly Rx ARG = re.compile(@"a\d+$");
    public static object? f(Val H) => new Lst<object?>(H.As<Lst<Val>>()!.Select(h => (object?)one(h)));
    static Obj one(Val h) {
        long va = (long)h[0], size = (long)h[1]; string a = hex(va); var R = new Lst<Val>(); string err = "", best = ""; long low = 1 << 20;
        try {
            if (rceh.owner(a) != a) return new([("addr", a), ("err", "part")]);
            var L0 = new rclow.Lift(a, new Obj()); var X = rclow.axes(L0); var q = dict(X.Items.Select(x => (x.k, x.v[0]))); var fl = game.flags(a);
            var up = new Obj(q.Items.Where(x => x.v is not (null or "") && !rclow.PRINT.Contains(x.k) && !(x.k is "known" or "idx" or "whole") && !ARG.Is(x.k)).Select(x => (x.k, (Val)x.v)));
            var F = (up.Count > 0 ? new rclow.Lift(a, up, dec: L0.dec) : L0).F(); var keep = new Set<Val>(); var seen = new HashSet<string>();
            for (int n = 0; n < 5; n++) {
                rclow.KEEP = keep; string t; try { t = rcread.made(a, q, X, L0); } finally { rclow.KEEP = null; }
                if (!seen.Add(t)) break;
                var r = rcbatch.run(new Lst<(Val, string, long, long)> { ((Val)a, t, va, size) }, fl).Get(a); if (r is null) { err = "no result"; break; }
                long d = rcread.dist(r); R.Add(d); if (d < low) (low, best) = (d, t); if (d == 0) break;
                var G = rcil0.capture(t, fl, point: "GlobalOptimize:leave", only: z => z == "rt_fn").funcs; if (G.Count == 0) { err = "no list"; break; }
                var more = rcfix.lost(F, G.Values.First()) - keep; if (more.Count == 0) break; keep = keep | more;
            }
        } catch (Exception e) { err = $"{errname(e)}: {e.Message.Cut(0, 80)}"; }
        return new([("addr", a), ("size", size), ("rows", R.Count > 0 ? low : 1L << 20), ("rounds", Val.Of(R)), ("err", err), ("text", best)]);
    }
    public static void main(Lst<string> argv) {
        long lo = argv.Count > 3 ? int64(argv[3]) : 24, hi = argv.Count > 4 ? int64(argv[4]) : 901; var S = game.pick(int64(argv[0]), int64(argv[1]), lo, hi);
        var C = new long[6]; long n = 0, bad = 0, better = 0, worse = 0; using var w = new System.IO.StreamWriter(rcpath.in_project($"runs/low/{argv[2]}.jsonl"));
        foreach (var Z in Pool.map("scripts.echo.f", game.chunks(S, 10), game.procs)) foreach (var z in Z.As<Lst<Val>>()!) {
            var o = z.As<Obj>()!; w.WriteLine(Json.dumps(o)); if (o.Get("rounds").As<Lst<Val>>() is not { Count: > 0 } R) { bad++; continue; } n++;
            for (int k = 0; k < 5; k++) if (R.Take(k + 1).Any(x => (long)x == 0)) C[k]++;
            if (R.Count > 1) { if (R.Min(x => (long)x) < (long)R[0]) better++; else if (R.Skip(1).All(x => (long)x > (long)R[0])) worse++; }
        }
        print($"{n} functions, {bad} without a result; exact behind round 1..5: {string.Join(" ", C.Take(5))}; repaired texts with fewer rows {better}, all with more {worse}");
    }
}
