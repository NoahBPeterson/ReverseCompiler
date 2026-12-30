using model;

/// <summary>The copies and repeated expressions asked backwards for a text that is compiled already (model/CopyWhy.cs).  Given: our text and the machine code wanted.  The forward model runs from behind the inliner to the bytes, once for every change of one
/// variable next to a place where a copy is too much or missing: its value written again where it is read (GoptCanCopyValue 1010f280 keeps or refuses the copy, BuildAddr 10062950 takes a sum into the address), a variable of its own for one stretch
/// (GoptSingleUseCopyProp 1010c770), one variable for two (NColCombineLifetimes 101475b0), an address with its offset in a variable.  What moves the bytes towards the wanted ones is written into the text and compiled.  From the bytes alone</summary>
public static class rccopy2 {
    public static readonly bool ON = env("RC_COPYW") != "0";
    static double num(string n, double d) => env(n) is { Length: > 0 } s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : d;
    static readonly double SECS = num("RC_COPYW_S", 8); static readonly int ROUNDS = (int)num("RC_COPYW_N", 3);
    static bool given(Exception e) => e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException or IndexOutOfRangeException or ArgumentException or NullReferenceException or TimeoutException or KeyError or ValueError or IndexError or OverflowException or FormatException;
    /// <summary>[(change, lines the model gains, routine)], best first</summary>
    public static List<(string name, int gain, string gate)> ask(string text, Lst<string> fl, Lst<rccmp.GI> G, double secs) {
        var t = new rctrace.Tracer(); bool done = false; List<(string, int, string)> N = [];
        t.on(CopyWhy.at, (q, c) => {
            if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true;
            N = CopyWhy.ask(m, text, G, budgetSec: secs, freshMem: () => new Mem(q, c)); return 1;
        }, (q, c, s) => { });
        t.run(rcname.expand(text), new Lst<string>(fl), timeout: 60 + secs); return N;
    }
    static readonly Rx SPEC = re.compile(@"^(\w+) ([^@]+)(?:@(\d+))?$"), PAIR = re.compile(@"^(\w+)=(\w+)$"), SUM = re.compile(@"^(\w+)\+(\d+)$");
    /// <summary>a proposal of the model as a step on the text it was asked about; the line is found by what stands in it</summary>
    static Alt? step(string name, Src b) {
        if (SPEC.match(name) is not { } m) return null; string kind = m.g(1), x = m.g(2); if (kind == "one") return PAIR.match(x) is { } p ? rcvars.one(p.g(1), p.g(2)) : null;
        long guess = int64(m.g(3)) - 2 - b.decl.Count; long line(Func<string, bool> ok) { foreach (long d in new long[] { 0, -1, 1, -2, 2, -3, 3, -4, 4 }) if (guess + d is var k && k >= 0 && k < b.body.Count && ok(b.body[k])) return k; return -1; }
        long i;
        switch (kind) {
            case "direct": i = line(l => l.StartsWith(x + " = ") || l.StartsWith("auto " + x + " = ")); return i < 0 ? null : rcvars.direct(i, i, false, b.body[i], b.body[i]);
            case "join": if (PAIR.match(x) is not { } q) return null; var ry = re.compile($@"\b{q.g(2)}\b"); i = line(l => l.StartsWith(q.g(1) + " = ") && ry.Has(l)); return i < 0 ? null : rcvars.join(q.g(1), q.g(2), i, b.body[i]);
            case "copy": case "copy_once": var rx = re.compile($@"(?<![\w.&]){x}\b(?!\.)"); i = line(rx.Has); return i < 0 ? null : rcvars.copied(x, i, kind == "copy_once", b.body[i]);
            case "split": case "split_late": i = line(l => l.StartsWith(x + " = ")); return i < 0 ? null : rcvars.split(x, i, kind == "split_late", b.body[i]);
            case "part": if (SUM.match(x) is not { } s) return null; i = line(l => l.Contains($"((s8){s.g(1)} + {s.g(2)}i64)")); return i < 0 ? null : rcvars.part(s.g(1), i, int64(s.g(2)), 1 << 30, false, false, b.body[i]);
        }
        return null;                                        // const_var: a constant in a variable, right in two of three cases only
    }
    /// <summary>[(name, step)] for a text, best first</summary>
    static List<(string name, Alt f)> all(string t, Lst<string> flags, rccmp.Res r, double secs) {
        var o = new List<(string, Alt)>(); if (!ON || r.ok != true || r.G is null || r.rows == 0) return o; List<(string name, int gain, string gate)> N; Src b; try { b = new Src(t); N = ask(t, flags, r.G, secs); } catch (Exception e) when (given(e)) { return o; }
        foreach (var (n, _, _) in N) if (step(n, b) is { } f) o.Add((n, f)); return o;
    }
    static string? make(Alt f, string t) { try { return f(new Src(t)) is { } s && s.text() is var u && u != t ? u : null; } catch (Exception e) when (given(e)) { return null; } }
    static readonly Dictionary<string, Lst<(string, string, Alt)>> had = [];
    /// <summary>the answers as steps of the search</summary>
    public static Lst<(string kind, string name, Alt f)> steps(string t, Lst<string> flags, rccmp.Res r) {
        if (had.TryGetValue(t, out var h)) return h; var o = new Lst<(string, string, Alt)>(all(t, flags, r, SECS).Select(p => ("copies", "copies " + p.name, p.f))); if (had.Count > 60) had.Clear(); return had[t] = o;
    }
    /// <summary>the text with the answers that help, asked again as long as something helps (RC_COPYW_N times); or the text that was there</summary>
    public static (string text, rccmp.Res r, string how) best(string t, long va, long size, Lst<string> flags, rccmp.Res r) {
        var how = new List<string>();
        for (int n = 0; n < ROUNDS && r.rows != 0; n++) {
            var A = all(t, flags, r, SECS).Take(16).Select(p => (p.name, p.f, text: make(p.f, t))).Where(p => p.text is not null).ToList(); if (A.Count == 0) break; long d0 = rcread.dist(r);
            Dict<Val, rccmp.Res> run(IEnumerable<string> T) => rcbatch.run(new(T.Select((x, k) => ((Val)(long)k, x, va, size))), flags); var R = run(A.Select(p => p.text!)); var good = new List<(long d, int k)>(); foreach (int k in range(A.Count)) if (R.TryGet((long)k, out var q) && q is not null && q.ok == true && rcread.dist(q) is var d && d < d0) good.Add((d, k));
            if (good.Count == 0) break; good.Sort(); var b = (text: A[good[0].k].text!, r: R[(long)good[0].k], how: A[good[0].k].name);
            if (good.Count > 1) {                           // the good ones together, one more each time
                var C = new List<(string name, string text)>(); string u = t, w = ""; foreach (var (_, k) in good) if (make(A[k].f, u) is { } v) { u = v; w += (w == "" ? "" : ", ") + A[k].name; if (u != b.text) C.Add((w, u)); }
                if (C.Count > 0) { var R2 = run(C.Select(c => c.text)); foreach (int k in range(C.Count)) if (R2.TryGet((long)k, out var q) && q is not null && q.ok == true && rcread.dist(q) < rcread.dist(b.r)) b = (C[k].text, q, C[k].name); }
            }
            (t, r) = (b.text, b.r); how.Add(b.how);
        }
        return (t, r, string.Join("; ", how));
    }
}
