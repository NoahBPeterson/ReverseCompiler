namespace scripts;

/// <summary>passdiff SAMPLE.. | 0xADDR.. [out=NAME] [pass=NAME,NAME] [show=1]: which passes change the instruction list, and in how many functions.  At every pass of the map (docs/compiler/map/routines.tsv, chapters 03 to 20) the list
/// of the wanted function is read when the pass begins and when it returns (at most 6 calls per function); lines that only one side has are counted.  runs/low/NAME.json: {pass: {"called", "changed": functions, "lines": changed lines,
/// "calls": largest number of calls in one function, "who": some addresses}}.  Says which chapter decides much, not how</summary>
public static class passdiff {
    static readonly Lazy<Lst<(string name, long va)>> PASS = new(() => {
        var o = new Lst<(string, long)>(); var had = new Set<string>(); string? only = env("PD_PASS");
        var want = on(only) ? new Set<string>(only!.Split(',')) : null;
        foreach (string l in lines(rcpath.in_project("docs/compiler/map/routines.tsv"))) {
            var x = l.Split('\t'); if (x.Length < 7 || x[0] == "chapter") continue;
            if (want is not null ? want.Has(x[3]) && had.Add(x[2]) : string.CompareOrdinal(x[0], "03") >= 0 && string.CompareOrdinal(x[0], "20") <= 0 && x[1] == x[3] && !x[3].StartsWith("FUN_") && !x[3].StartsWith("switchD") && int64(x[4]) >= 60 && had.Add(x[2])) o.Add((x[3], int64(x[2], 16)));
        }
        return o;
    });
    static long differ(Lst<string> A, Lst<string> B) {
        Counter<string> a = new(A.Select(cut)), b = new(B.Select(cut)); long n = 0;
        foreach (var (k, v) in a.Items) n += Math.Max(0, v - b.Get(k, 0));
        foreach (var (k, v) in b.Items) n += Math.Max(0, v - a.Get(k, 0));
        if (n == 0) for (int i = 0; i < Math.Min(A.Count, B.Count); i++) if (cut(A[i]) != cut(B[i])) { n = 1; break; }
        return n;
        static string cut(string x) { int i = x.IndexOf("    ; line"); return i < 0 ? x : x[..i]; }
    }
    public static object? f(Val a) {
        try {
            var d = rcprint.truth_cap((string)a);
            if (d is null || d.F is null) return null;
            var t = new rctrace.Tracer(); var il = new rcil.IL(t); (long, string) was = (0, ""); bool show = env("PD_SHOW") == "1";
            var calls = new Counter<string>(); var got = new Dict<string, long>(); var open = new Dict<(string, long), Lst<Lst<string>?>>();
            Lst<string>? snap() {
                try {
                    long f = il.func(); string nm = t.cstr(t.u32(t.u32(f) + 4), 400);
                    if (nm != d.name) return null;
                    if (was != (f, nm)) { was = (f, nm); il.reset(); }
                    return il.text(il.read(f));
                } catch (MemoryError) { return null; }
            }
            foreach (var (p, va) in PASS.Value)
                t.on(va, (q, c) => {
                    var S = calls.Get(p, 0) >= 6 ? null : snap(); if (S is not null) calls[p] = calls.Get(p, 0) + 1;
                    open.SetDefault((p, q.tid), []).Add(S); return 1;
                }, (q, c, s) => {
                    var L = open.Get((p, q.tid)); if (L is null || L.Count == 0) return;
                    var A = L[-1L]; L.RemoveAt(L.Count - 1); if (A is null || snap() is not { } B) return;
                    long n = differ(A, B); got[p] = got.Get(p, 0) + n;
                    if (show && n > 0) { print($"== {p}: {n} lines"); var (x, y) = (new Set<string>(A), new Set<string>(B)); foreach (string l in A.Where(l => !y.Has(l)).Take(12)) print("  - " + l); foreach (string l in B.Where(l => !x.Has(l)).Take(12)) print("  + " + l); }
                });
            t.run(d.text, d.flags);
            return new Tup(a, Val.Of(new Lst<object?>(got.Items.Select(x => (object?)new Lst<object?> { x.k, x.v, calls[x.k] }))));
        }
        catch (Exception e) { return new Tup(a, errname(e) + ": " + e.Message.Cut(0, 150)); }
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.FirstOrDefault(x => x.StartsWith(k + "="))?[(k.Length + 1)..];
        if (opt("pass") is { } ps) System.Environment.SetEnvironmentVariable("PD_PASS", ps); if (opt("show") == "1") System.Environment.SetEnvironmentVariable("PD_SHOW", "1");
        var A = new Lst<string>(argv.Where(x => !x.Contains('=')).SelectMany(x => x.StartsWith("0x") ? [x] : rcprint.sample(x)));
        var R = new Dict<string, (long called, long changed, long lines, long calls, Lst<string> who)>(); long n = 0; double t0 = time();
        foreach (var r in Pool.map("scripts.passdiff.f", A.Select(a => (object?)a), game.procs)) {
            if (r.As<Lst<Val>>() is not { } q) continue;
            if (q[1].As<Lst<Val>>() is not { } h) { print(q[0], q[1]); continue; }
            n += 1;
            foreach (var x in h) {
                var z = R.Get((string)x[0], (0, 0, 0, 0, [])); long k = (long)x[1];
                if (k > 0 && z.who.Count < 8) z.who.Add((string)q[0]);
                R[(string)x[0]] = (z.called + 1, z.changed + (k > 0 ? 1 : 0), z.lines + k, Math.Max(z.calls, (long)x[2]), z.who);
            }
        }
        var o = new Obj { { "n", n } };
        foreach (var (p, z) in R.Items) o[p] = Val.Of(new Obj { { "called", z.called }, { "changed", z.changed }, { "lines", z.lines }, { "calls", z.calls }, { "who", Val.Of(z.who) } });
        Json.dump(o, rcpath.in_project($"runs/low/{opt("out") ?? "passdiff"}.json"));
        foreach (var (p, _) in PASS.Value) if (R.TryGet(p, out var z)) print(F("%-46s called %4d  changes the list %4d  lines %6d  calls %d", p, z.called, z.changed, z.lines, z.calls));
        print(n, "functions,", F("%.0f s", time() - t0));
    }
}
