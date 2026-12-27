namespace scripts;

/// <summary>ran SAMPLE.. | @LIST.json out=NAME: which routines of the back end run when the known sources are compiled (a one-shot breakpoint at every
/// routine of local/c2decomp/functions.tsv): runs/low/NAME.json, routine address -> number of sources it ran for.  Says what has to be read, not how it decides</summary>
public static class ran {
    static readonly Lazy<Lst<long>> ALL = new(() => new(Py.lines(rcpath.in_project("local/c2decomp/functions.tsv")).Skip(1).Select(x => int64(x.Split('\t')[0], 16))));
    public static object? f(Val a) {
        try {
            var d = rcprint.truth_cap((string)a);
            if (d is null || d.F is null) return null;
            var hit = new Lst<long>();
            var t = new rctrace.Tracer();
            foreach (long va in ALL.Value) t.on(va, (Action<rctrace.Tracer, rctrace.Ctx>)((q, c) => { hit.Add(va); q.disarm(va); }));
            t.run(d.text, d.flags);
            return new Tup(a, Val.Of(new Lst<Val>(hit.Select(x => (Val)x))));
        }
        catch (Exception e) { return new Tup(a, errname(e) + ": " + e.Message.Cut(0, 150)); }
    }
    public static void main(Lst<string> argv) {
        string name = argv.FirstOrDefault(x => x.StartsWith("out="))?[4..] ?? "ran";
        var A = new Lst<string>(argv.Where(x => !x.Contains('=')).SelectMany(x => x.StartsWith("@") ? Json.load(x[1..]).As<Lst<Val>>()!.Select(q => (string)q) : rcprint.sample(x)));
        var C = new Counter<long>(); long n = 0; double t0 = time();
        foreach (var r in Pool.map("scripts.ran.f", A.Select(a => (object?)a), game.procs)) {
            if (r.As<Lst<Val>>() is not { } q) continue;
            if (q[1].As<Lst<Val>>() is not { } h) { print(q[0], q[1]); continue; }
            n += 1; foreach (var x in h) C[(long)x] = C.Get((long)x, 0) + 1;
        }
        Json.dump(new Obj([("n", n), ("ran", Val.Of(new Dict<string, long>(C.Items.Select(x => (F("%x", x.k), x.v)))))]), rcpath.in_project($"runs/low/{name}.json"));
        print(n, "sources,", C.Count, F("routines ran, %.0f s", time() - t0));
    }
}
