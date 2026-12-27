namespace scripts;

/// <summary>passmap SAMPLE.. | @LIST.json out=NAME: where in the compiler every routine runs: a one-shot breakpoint at every routine of local/c2decomp/functions.tsv, and at its first call the chain of callers (the
/// frames linked through ebp).  runs/low/NAME.json: {"n": sources, "at": {routine: {"n": sources it ran for, "first": middle place in the order of first calls, "ways": [[chain of routine addresses from the driver down, times], ..]}}}.
/// The base of the map of the compiler (docs/compiler/map): which pass a routine belongs to</summary>
public static class passmap {
    static readonly Lazy<(long va, long n)[]> ALL = new(() => [.. Py.lines(rcpath.in_project("local/c2decomp/functions.tsv")).Skip(1).Select(x => x.Split('\t')).Select(x => (int64(x[0], 16), int64(x[1]))).OrderBy(x => x.Item1)]);
    /// <summary>the routine an address lies in, 0 when in none</summary>
    static long owner(long a) {
        var L = ALL.Value; int lo = 0, hi = L.Length;
        while (lo < hi) { int m = (lo + hi) / 2; if (L[m].va <= a) lo = m + 1; else hi = m; }
        return lo > 0 && a < L[lo - 1].va + L[lo - 1].n ? L[lo - 1].va : 0;
    }
    public static object? f(Val a) {
        try {
            var d = rcprint.truth_cap((string)a);
            if (d is null || d.F is null) return null;
            var hit = new Lst<Val>();
            var t = new rctrace.Tracer();
            foreach (var (va, _) in ALL.Value) t.on(va, (Action<rctrace.Tracer, rctrace.Ctx>)((q, c) => {
                var way = new Lst<string>();
                try {
                    long back = q.u32(c.esp), bp = c.ebp;
                    for (int k = 0; k < 60 && back != 0; k++) {
                        long o = owner(back - q.delta); if (o != 0) way.Add(F("%08x", o));
                        if (bp < 0x1000) break;
                        back = q.u32(bp + 4); long up = q.u32(bp); if (up <= bp) break; bp = up;
                    }
                } catch (Exception) { }
                way.Reverse(); hit.Add(Val.Of(new Lst<object?> { F("%08x", va), string.Join(" ", way) })); q.disarm(va);
            }));
            t.run(d.text, d.flags);
            return new Tup(a, Val.Of(hit));
        }
        catch (Exception e) { return new Tup(a, errname(e) + ": " + e.Message.Cut(0, 150)); }
    }
    public static void main(Lst<string> argv) {
        string name = argv.FirstOrDefault(x => x.StartsWith("out="))?[4..] ?? "passmap";
        var A = new Lst<string>(argv.Where(x => !x.Contains('=')).SelectMany(x => x.StartsWith("@") ? Json.load(x[1..]).As<Lst<Val>>()!.Select(q => (string)q) : x.StartsWith("0x") ? [x] : rcprint.sample(x)));
        var W = new Dict<string, Counter<string>>(); var P = new Dict<string, Lst<long>>(); long n = 0; double t0 = time();
        foreach (var r in Pool.map("scripts.passmap.f", A.Select(a => (object?)a), game.procs)) {
            if (r.As<Lst<Val>>() is not { } q) continue;
            if (q[1].As<Lst<Val>>() is not { } h) { print(q[0], q[1]); continue; }
            n += 1;
            foreach (var (k, x) in enumerate(h)) {
                string va = (string)x[0], way = (string)x[1];
                if (!W.Has(va)) { W[va] = new(); P[va] = []; }
                W[va][way] = W[va].Get(way, 0) + 1; P[va].Add(k);
            }
        }
        var o = new Obj();
        foreach (var (va, c) in W.Items) {
            var L = new Lst<long>(P[va].OrderBy(x => x));
            o[va] = Val.Of(new Obj { { "n", (long)L.Count }, { "first", L[L.Count / 2] }, { "ways", Val.Of(new Lst<object?>(c.Items.OrderByDescending(x => x.v).Take(12).Select(x => (object?)new Lst<object?> { x.k, x.v }))) } });
        }
        Json.dump(new Obj([("n", n), ("at", Val.Of(o))]), rcpath.in_project($"runs/low/{name}.json"));
        print(n, "sources,", W.Count, F("routines ran, %.0f s", time() - t0));
    }
}
