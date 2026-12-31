using model;

/// <summary>The register allocator asked backwards for a text that is compiled already (NColPrioritizeCandidates 10184d70: a value of a class type is served in front of all whole numbers).  Given: our text, its machine code and the machine
/// code wanted, matched as far as they match.  The allocator model (ColorWhy) runs on the compiler's own list for our text and tells for which variables the registers come out right when they are class objects.  From the bytes alone</summary>
public static class rcobjs {
    /// <summary>for each instruction of our list: which register of ours stands where which one of the machine code stands; empty where the two do not match</summary>
    public static Dictionary<long, Dictionary<string, string>> pairs(List<long> L, Lst<rccmp.GI> G, Lst<rccmp.GI> O) {
        var D = L.ToDictionary(p => p, _ => new Dictionary<string, string>()); var A = new List<(int i, int j)>(); var ops = rccmp.align(G, O, A); foreach (var (tag, i1, i2, j1, _) in ops) if (tag == "equal") for (long k = 0; k < i2 - i1; k++) A.Add(((int)(i1 + k), (int)(j1 + k)));
        foreach (var (i, j) in A) { var a = scripts.colorwhy.registers(O[j]); var b = scripts.colorwhy.registers(G[i]); if (a.Count != b.Count) continue; var d = D[L[j]]; foreach (var (x, y) in a.Zip(b)) d[x] = d.TryGetValue(x, out var z) && z != y ? "" : y; }
        return D;
    }
    static readonly string[] ARG = ["r1", "r2", "r8", "r9"];
    static readonly System.Text.RegularExpressions.Regex VAR = new(@"^\s*(v\d+)(?:\.o)? = ", System.Text.RegularExpressions.RegexOptions.Compiled);
    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");
    public static (List<(string name, int right)> names, int right, int all, int wrong, string left, List<List<string>> joins, List<string> parts, List<List<string>> chains) ask(string text, Lst<string> fl, Lst<rccmp.GI> G0, Lst<rccmp.GI> O0) {
        var G = new Lst<rccmp.GI>(G0.Where(g => !filler(g))); var O = new Lst<rccmp.GI>(O0.Where(g => !filler(g))); var t = new rctrace.Tracer(); bool done = false; (List<(string, int)>, int, int, int, string, List<List<string>>, List<string>, List<List<string>>) res = ([], 0, 0, 0, "not met", [], [], []);
        t.on(0x10066390, (q, c) => {
            if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true; bool first = true; string count = "";
            var w = new ColorWhy(m, L => { if (!first) return []; first = false; if (L.Count != O.Count) { count = $"{L.Count} {O.Count}"; return null; } return pairs(L, G, O); });
var ln = text.Split('\n'); int head = Array.FindLastIndex(ln, y => y.Contains(" rt_fn(") && !y.TrimEnd().EndsWith(';'));
            string named(List<(long line, string from)> D0, List<long> A) => rcobjs.named(ln, head, D0, A);
            var N = w.objects(named); res = (N, w.best, w.all, w.wrong, w.left + " " + count, [.. w.joins.Select(j => j.Select(d => head + d < ln.Length && VAR.Match(ln[head + d]) is { Success: true } q ? q.Groups[1].Value : "").Where(v => v != "").Distinct().ToList()).Where(j => j.Count > 1)], w.parts, [.. w.chains.Take(8).Select(c => c.names)]); return 1;
        }, (q, c, s) => { });
        t.run(text, new Lst<string>(fl), timeout: 100); return res;
    }
    /// <summary>the variable of the text whose lives are written at these lines (counted from the head of the function)</summary>
    public static string named(string[] ln, int head, List<(long line, string from)> D0, List<long> A) {
        if (D0.Count == 1 && D0[0].line <= 1 && Array.IndexOf(ARG, D0[0].from) is >= 0 and var pa) return $"a{pa}"; var D = D0.Select(d => d.line).ToList();
        var N = D.Select(d => head + d < ln.Length && VAR.Match(ln[head + d]) is { Success: true } q ? q.Groups[1].Value : "").Distinct().ToList(); return N.Count == 1 && N[0] != "" && A.Any(a => !D.Contains(a)) ? N[0] : "";
    }
    /// <summary>ColorWhy.cause for a text (scripts.colorcause)</summary>
    public static ColorWhy? cause(string text, Lst<string> fl, Lst<rccmp.GI> G0, Lst<rccmp.GI> O0, double secs) {
        var G = new Lst<rccmp.GI>(G0.Where(g => !filler(g))); var O = new Lst<rccmp.GI>(O0.Where(g => !filler(g))); var t = new rctrace.Tracer(); ColorWhy? res = null; bool done = false;
        t.on(0x10066390, (q, c) => { if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true; bool first = true; res = new ColorWhy(m, L => { if (!first) return []; first = false; return L.Count != O.Count ? null : pairs(L, G, O); }); res.cause((_, _) => "", seconds: secs); return 1; }, (q, c, s) => { });
        t.run(text, new Lst<string>(fl), timeout: secs + 100); return res;
    }
    /// <summary>the text with variable v as an object: the local it is loaded from, or itself</summary>
    public static string? made(string t, string v) {
        if (v[0] == '-') return plain(t, v[1..]); if (v[0] == 'a') return rcread.wrappedarg(v)(new Src(t))?.text();
        if (rcalt.cellsof(new Src(t), v) is { Count: > 0 } C) { string u = t; foreach (string c in C) if (rcalt.celled(c)(new Src(u)) is { } s) u = s.text(); return u; }
        return (t.Contains("&" + v) ? rcalt.celled(v) : rcread.wrapped(v))(new Src(t))?.text();
    }
    /// <summary>v is always equal to a frame object: the object itself, of a class type, is the value (a smart pointer that was filled through its address)</summary>
    static string? inplace(string t, string v) {
        var s = new Src(t); foreach (var (x, S) in rcalt.twins(s)) if (x == v && rcalt.asplace(s, v, S, true) is { } u) return S.Contains('.') || S[0] == 'a' ? u.text() : rcalt.celled(S)(u)?.text() ?? u.text();
        return null;
    }
    /// <summary>an object of one member as the plain variable it holds</summary>
    static string? plain(string t, string v) {
        var m = System.Text.RegularExpressions.Regex.Match(t, @"^(\s*)struct (?:\w+ )?\{ (\w+) o; \} " + v + ";", System.Text.RegularExpressions.RegexOptions.Multiline); if (!m.Success) return null; string u = t[..m.Index] + m.Groups[1].Value + m.Groups[2].Value + " " + v + ";" + t[(m.Index + m.Length)..];
        return System.Text.RegularExpressions.Regex.Replace(u, @"\b" + v + @"\.o\b", v);
    }
    static readonly bool ON = env("RC_OBJS") != "0";
    /// <summary>[(names, text)]: the text with the first object, with the first two, ..; empty when the allocator has nothing to say</summary>
    public static Lst<(string name, string text)> texts(string t, Lst<string> flags, rccmp.Res r) {
        var o = new Lst<(string, string)>(); if (!ON || r.ok != true || r.G is null || r.O is null || r.rows == 0) return o;
        List<(string name, int right)> N; List<List<string>> J, K; List<string> P; try { var q = ask(t, flags, r.G, r.O); (N, J, P, K) = (q.names, q.joins, q.parts, q.chains); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException or IndexOutOfRangeException or ArgumentException or NullReferenceException) { return o; }
        string u = t, n = ""; foreach (var (v, _) in N) if (made(u, v) is { } x && x != u) { u = x; n += (n == "" ? "" : " ") + v; o.Add((n, x)); }
        foreach (int form in new[] { 0, 1, 2 }) foreach (var k in K) { string w = t; bool did = true, other = false; foreach (string v in k) { string? x = form == 2 && inplace(w, v) is { } p ? p : form < 1 && v[0] == 'v' && !t.Contains("&" + v) ? rcread.wrapped(v)(new Src(w))?.text() : made(w, v); other |= form == 2 && x is not null && inplace(w, v) == x; if (x is not null && x != w) w = x; else { did = false; break; } } if (did && (form < 2 || other) && o.All(q => q.Item2 != w)) o.Add(((form == 2 ? "place " : "") + "chain " + string.Join(" ", k), w)); }      // objects that are only right together (ColorWhy.follow): the value itself, or the local it is loaded from
        // one variable as two: the value of an expanded function that is copied into it (all of them at once, too)
        foreach (var b in new[] { t, u }.Distinct()) { string all = b; foreach (string v in P) { foreach (var (nam, f) in rcalt.handed(new Src(b), v)) if (f(new Src(b)) is { } x) o.Add((nam + (b == t ? "" : " " + n), x.text())); if (rcalt.handed(new Src(all), v) is { Count: > 0 } H && H[0].f(new Src(all)) is { } y) all = y.text(); } if (P.Count > 1 && all != b) o.Add(("values handed to " + string.Join(" ", P) + (b == t ? "" : " " + n), all)); }
        // the variables of one value as one variable, on the text without and with the objects
        foreach (var j in J) foreach (string b in new[] { t, u }.Distinct()) { string w = b; for (int i = 1; i < j.Count; i++) if (rcalt.own(j[i], j[0])(new Src(w)) is { } y) w = y.text(); if (w != b) o.Add(("= " + string.Join(" ", j) + (b == t ? "" : " " + n), w)); }
        return o;
    }
    /// <summary>the best of these texts, or the one that was there</summary>
    public static (string text, rccmp.Res r) best(string t, long va, long size, Lst<string> flags, rccmp.Res r) {
        var T = texts(t, flags, r); if (T.Count == 0) return (t, r); var R = rcbatch.run(new(T.Select((x, k) => ((Val)(long)k, x.text, va, size))), flags); long top = rcread.dist(r); var b = (t, r);
        foreach (var (k, x) in T.Select((x, k) => ((long)k, x))) if (R.TryGet(k, out var q) && q is not null && rcread.dist(q) < top) { top = rcread.dist(q); b = (x.text, q); }
        return b;
    }
}
