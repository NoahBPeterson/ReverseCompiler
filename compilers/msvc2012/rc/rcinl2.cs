using model;

/// <summary>The inliner and the scopes of the front end asked backwards for a text that is compiled already (model/InlineWhy.cs).  Given: our text and the machine code wanted.  The forward model runs on the compiler's own list for our text, from behind the
/// inliner to the bytes, once for every variable that could have been the parameter of an expanded function (ActualsToFormals 10060930 gives it no name: GoptCanCopyValue 1010f280 and the sweeps treat it differently) and once for every variable whose
/// address is taken that could have stood in a scope of its own (ItfRemoveScopes, StackPack::colorElemental 10052ec0).  What moves the bytes towards the wanted ones is written into the text and compiled.  From the bytes alone</summary>
public static class rcinl2 {
    public static readonly bool ON = env("RC_INLW") != "0";
    static readonly double SECS = double.Parse(env("RC_INLW_S") ?? "8", System.Globalization.CultureInfo.InvariantCulture);
    static bool given(Exception e) => e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException or IndexOutOfRangeException or ArgumentException or NullReferenceException or TimeoutException or KeyError or ValueError or IndexError;
    /// <summary>[(variable, lines the model gains, what it does)], best first</summary>
    public static List<(string name, int gain, string gate)> ask(string text, Lst<string> fl, Lst<rccmp.GI> G, double secs) {
        var t = new rctrace.Tracer(); bool done = false; List<(string, int, string)> N = [];
        t.on(InlineWhy.at, (q, c) => {
            if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true;
            N = InlineWhy.ask(m, text, G, budgetSec: secs, freshMem: () => new Mem(q, c)); return 1;
        }, (q, c, s) => { });
        t.run(rcname.expand(text), new Lst<string>(fl), timeout: 60); return N;
    }
    /// <summary>the variables as parameters of an expanded function; null when one of them cannot be one</summary>
    static string? nameless(string t, IEnumerable<string> V) { var m = rcname.marked(t, V.ToHashSet()); return m == t || rcname.expand(m) is var x && (x == m || x == t) ? null : m; }
    static string? scoped(string t, string names) { string u = t; foreach (string v in names.Split('+')) if (inner(v)(new Src(u)) is { } s) u = s.text(); else return null; return u; }
    static readonly Rx DECL = re.compile(@"^((?:__declspec\(align\(\d+\)\) )*)([^=(]*?)\s*\b(v\d+)((?:\[[^\]]*\])*);$"), LABEL = re.compile(@"^(L\w+):");
    /// <summary>variable v declared in a block of its own around the statements that use it</summary>
    public static Alt inner(string v) => s0 => {
        int d = s0.decl.ToList().FindIndex(x => DECL.match(x) is { } m && m.g(3) == v); if (d < 0) return null; var s = s0.copy(); var w = re.compile($@"\b{v}\b"); var root = rcalt.parse(s.body);
        long uses(IEnumerable<rcalt.Nd> L) => rcalt.lines(new Lst<rcalt.Nd>(L)).Sum(l => w.findall(l).Count); long all = uses(root); if (all == 0) return null;
        Lst<rcalt.Nd>? best = null; int from = 0, to = 0;
        void look(Lst<rcalt.Nd> L) {
            var K = L.Select(n => uses([n])).ToList(); if (K.Sum() != all) return; best = L; from = K.FindIndex(k => k > 0); to = K.FindLastIndex(k => k > 0);
            var n = L[from]; if (from == to && n.block && !w.Has(n.h)) { look(n.b!); if (n.e is not null) look(n.e!); }
        }
        look(root); if (best is null) return null; var part = new Lst<rcalt.Nd>(best.Skip(from).Take(to - from + 1)); var T = rcalt.lines(part).ToList(); if (T.Any(l => l.StartsWith("case ") || l.StartsWith("default:"))) return null;
        string whole = string.Join("\n", rcalt.lines(root)), mine = string.Join("\n", T); foreach (string l in T) if (LABEL.match(l) is { } m && whole.CountOf($"goto {m.g(1)};") != mine.CountOf($"goto {m.g(1)};")) return null;      // no jump into the block
        if (ReferenceEquals(best, root) && from == 0 && to == root.Count - 1) return null;
        string decl = s.decl[d]; best.RemoveRange(from, to - from + 1); best.Insert(from, new rcalt.Nd("{ " + decl, part, null, "}")); s.decl.RemoveAt(d); s.body = rcalt.lines(root); return s;
    };
    /// <summary>[(name, text)]: the text with one of the answers each, and with all variables without a name at once</summary>
    public static Lst<(string name, string text)> texts(string t, Lst<string> flags, rccmp.Res r, double? secs = null) {
        var o = new Lst<(string, string)>(); if (!ON || r.ok != true || r.G is null || r.rows == 0) return o; List<(string name, int gain, string gate)> N;
        try { N = ask(t, flags, r.G, secs ?? SECS); } catch (Exception e) when (given(e)) { return o; }
        foreach (var (v, _, gate) in N) try { if ((gate.StartsWith("scope") ? scoped(t, v) : nameless(t, [v])) is { } x) o.Add(((gate.StartsWith("scope") ? "scope for " : "no name for ") + v, x)); } catch (Exception e) when (given(e)) { }
        var V = N.Where(p => !p.gate.StartsWith("scope")).Select(p => p.name).Distinct().ToList(); if (V.Count > 1 && nameless(t, V) is { } y) o.Add(("no name for " + string.Join(" ", V), y));
        return o;
    }
    static readonly Dictionary<string, Lst<(string, string, Alt)>> had = [];
    /// <summary>the answers as steps of the search, each for itself and all variables without a name at once</summary>
    public static Lst<(string kind, string name, Alt f)> steps(string t, Lst<string> flags, rccmp.Res r) {
        if (!ON || r.ok != true || r.G is null || r.rows == 0) return []; if (had.TryGetValue(t, out var h)) return h; Lst<(string, string, Alt)> o = []; List<(string name, int gain, string gate)> N = [];
        try { N = ask(t, flags, r.G, SECS); } catch (Exception e) when (given(e)) { }
        foreach (var (v, _, gate) in N) if (gate.StartsWith("scope")) o.Add(("scope", "scope for " + v, s => scoped(s.text(), v) is { } x ? new Src(x) : null)); else o.Add(("nameless", "no name for " + v, s => nameless(s.text(), [v]) is { } x ? new Src(x) : null));
        var V = N.Where(p => !p.gate.StartsWith("scope")).Select(p => p.name).Distinct().ToList(); if (V.Count > 1) o.Add(("nameless", "no name for " + string.Join(" ", V), s => nameless(s.text(), V) is { } x ? new Src(x) : null));
        if (had.Count > 60) had.Clear(); return had[t] = o;
    }
    /// <summary>the best of these texts, then the good ones together; or the text that was there</summary>
    public static (string text, rccmp.Res r, string how) best(string t, long va, long size, Lst<string> flags, rccmp.Res r) {
        var T = texts(t, flags, r); if (T.Count == 0) return (t, r, ""); long d0 = rcread.dist(r); var R = rcbatch.run(new(T.Select((x, k) => ((Val)(long)k, x.text, va, size))), flags); var b = (t, r, "");
        var good = new List<(long d, string name)>(); foreach (var (k, x) in T.Select((x, k) => ((long)k, x))) if (R.TryGet(k, out var q) && q is not null && rcread.dist(q) is var d && d < d0) { good.Add((d, x.name)); if (d < rcread.dist(b.Item2)) b = (x.text, q, x.name); }
        if (good.Count > 1) {
            var V = good.Where(g => g.name.StartsWith("no name")).SelectMany(g => g.name["no name for ".Length..].Split(' ')).Distinct().ToList(); var S = good.Where(g => g.name.StartsWith("scope")).Select(g => g.name["scope for ".Length..]).ToList();
            var C = new List<(string, string)>(); string u = t; if (V.Count > 0 && nameless(t, V) is { } n) { u = n; C.Add(("no name for " + string.Join(" ", V), n)); } foreach (string s in S) if (scoped(u, s) is { } x) { u = x; C.Add(("all good ones up to scope for " + s, x)); }
            if (C.Count > 0) { var R2 = rcbatch.run(new(C.Select((x, k) => ((Val)(long)k, x.Item2, va, size))), flags); foreach (var (k, x) in C.Select((x, k) => ((long)k, x))) if (R2.TryGet(k, out var q) && q is not null && rcread.dist(q) < rcread.dist(b.Item2)) b = (x.Item2, q, x.Item1); }
        }
        return b;
    }
}
