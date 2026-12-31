/// <summary>rcvars: which reads go through a variable of their own.  A plain copy (`t = v`) that both sides leave alone is gone after the copy propagation of the optimizer (GoptLocalCopyPropagation, chapter 07); it stays when v gets another value, or when v has an address
/// somebody knows: then the list in front of the register allocator (NColor 10066390) shows whether a read uses the copy or v itself. An address of a part (`&amp;p->m`) stays when it is read more than once, or when a condition the compiler was told to
/// assume (0x58d, notes 67) stands between it and its only use.  In the source these are the parameters of functions that were put in for a call (BuildArgMap 100b9e10, notes 24.2): a parameter is a copy, `this` of a member is the address of a part.
/// The reader writes the plain form; the steps here give any read its own variable or take it away again.
/// Found with rcoracle (2026-12-28): of 25 large known functions 14 had copies too many, 13 lacked an address, 12 lacked a copy that no step could write</summary>
public static partial class rcvars {
    public static readonly bool ON = env("RC_VARS", "0") != "0" || rcoracle.wide;
    static readonly Rx OFF = re.compile(@"\(\(s8\)([av]\d+) \+ (\d+)i64\)"), COPY = re.compile(@"^([av]\d+) = ((?:\(\w+\))*)([av]\d+);$"), VAR = re.compile(@"(?<![\w.&])[av]\d+\b(?!\.)");
    static readonly Rx ADDR = re.compile(@"&([av]\d+)\b(?![.\w])");
    static Rx plain(string v) => re.compile($@"(?<![\w.&]){v}\b(?!\.)");
    /// <summary>the reads of a line changed, not the variable it assigns</summary>
    static string reads(string ln, string v, Rx rx, string to) { string p = ln.StartsWith(v + " = ") ? v + " = " : ln.StartsWith("auto " + v + " = ") ? "auto " + v + " = " : ""; return p + rx.sub(_ => to, ln.Cut(p.Length)); }
    /// <summary>where the line stands now that was line i: the nearest one with the same words (other steps may have put lines in front of it); -1: gone</summary>
    static long find(Src s, long i, string ln) { var B = s.body; if (i < B.Count && B[i] == ln) return i; for (long d = 1; d < B.Count; d++) { if (i + d < B.Count && B[i + d] == ln) return i + d; if (i - d >= 0 && i - d < B.Count && B[i - d] == ln) return i - d; } return -1; }
    static bool sets(string ln, string v) => ln.StartsWith(v + " = ") || ln.StartsWith("auto " + v + " = ");
    /// <summary>a statement can stand in front of line i</summary>
    static bool room(Src s, long i) => !s.body[i].StartsWith('}') && !s.body[i].StartsWith("case ") && !s.body[i].StartsWith("default:") && !(i > 0 && s.body[i - 1] is "do" or "else");
    /// <summary>the lines behind i that a definition in front of line i reaches: to the end of its block, and not further than the next value of v</summary>
    static long reach(Src s, long i, string? v) {
        var (_, b) = rcread.span(s, rcread.block(s, new Set<long>([i]))); long e = i; while (e < b && !(v is not null && e >= i && sets(s.body[e], v))) e++;
        return e < b ? e + 1 : b;                             // (the line that gives the next value still reads the old one)
    }
    /// <summary>the lines i .. e that read v read a copy made in front of line i; one: line i only</summary>
    public static Alt copied(string v, long i0, bool one, string at) => s => {
        long i = find(s, i0, at); if (i < 0 || !room(s, i)) return null; var rx = plain(v); long e = one ? i + 1 : reach(s, i, v); string? T = s.formals().Get(v) ?? s.type(v).Item1; if (T is null || T.Contains("struct") || T.Contains("U_")) return null;
        var o = s.copy(); string t = o.@new(); long n = 0; foreach (long k in range(i, e)) { string w = reads(o.body[k], v, rx, t); if (w != o.body[k]) n++; o.body[k] = w; } if (n == 0) return null;
        o.body.Insert(i, $"{t} = {v};"); o.decl.Add($"{T} {t};"); return o;
    };
    /// <summary>`&amp;v` in the lines i .. e is the address of a copy made in front of line i: a parameter passed by value whose address the put-in function takes</summary>
    public static Alt lent(string v, long i0, bool one, string at) => s => {
        long i = find(s, i0, at); if (i < 0 || !room(s, i)) return null; var rx = re.compile($@"&{v}\b(?![.\w])"); long e = one ? i + 1 : reach(s, i, v); string? T = s.formals().Get(v) ?? s.type(v).Item1; if (T is null || T.Contains("struct") || T.Contains("U_")) return null;
        var o = s.copy(); string t = o.@new(); long n = 0; foreach (long k in range(i, e)) { string w = rx.sub(_ => "&" + t, o.body[k]); if (w != o.body[k]) n++; o.body[k] = w; } if (n == 0) return null; o.body.Insert(i, $"{t} = {v};"); o.decl.Add($"{T} {t};"); return o;
    };
    /// <summary>two variables that get the same value at different places are one: `r = f(); while (!r) { g(); r = f(); }`</summary>
    public static Alt one(string x, string y) => s => {
        if (s.type(x).Item1 is not { } T || s.type(y).Item1 != T || s.type(x).Item2 || rcalt.lives(s, x, y)) return null; var o = s.copy(); var rx = re.compile($@"(?<![\w.]){y}\b"); o.body = new(o.body.Select(l => rx.sub(_ => x, l))); o.decl = new(o.decl.Where(d => !re.compile($@"\b{y}(\[|;)").Has(d))); return o;
    };
    /// <summary>x = y: the reads of x in line i (one), from line i on, or all (i = the line of the copy itself) go to y</summary>
    public static Alt direct(long k0, long i0, bool one, string copy, string at) => s => {
        long k = find(s, k0, copy), i = i0 == k0 ? k : find(s, i0, at); if (k < 0 || i < 0) return null; var m = rcread.DEF.match(copy); if (m is null) return null; string x = m.g(1), y = m.g(2); var rx = plain(x); if (rx.Has(y)) return null; string? T = s.formals().Get(x) ?? s.type(x).Item1;
        string to = VAR.match(y) is { } whole && whole.g() == y ? y : T is null || T.Contains("struct") || copy.StartsWith("auto ") ? $"({y})" : $"(({T})({y}))";
        var o = s.copy(); long e = one ? i + 1 : reach(s, k + 1, x), n = 0; foreach (long j in range(max(i, k + 1), e)) { string w = reads(o.body[j], x, rx, to); if (w != o.body[j]) n++; o.body[j] = w; } if (n == 0) return null;
        if (!any(range(o.body.Count).Where(j => j != k), j => reads(o.body[j], x, rx, "") != o.body[j])) o.body.Pop(k); return o;
    };
    /// <summary>the accesses of v in the lines i .. e at offsets from c on (to: below c + size) go through a variable that holds v + c, made in front of line i; wall: a condition to assume behind it</summary>
    public static Alt part(string v, long i0, long c, long size, bool one, bool wall, string at) => s => {
        long i = find(s, i0, at); if (i < 0 || !room(s, i)) return null; long e = one ? i + 1 : reach(s, i, v); var o = s.copy(); string t = o.@new(); long n = 0;
        foreach (long k in range(i, e)) o.body[k] = OFF.sub(m => { long d = int64(m.g(2)); if (m.g(1) != v || d < c || d >= c + size) return m.g(); n++; return d == c ? $"((s8){t})" : $"((s8){t} + {d - c}i64)"; }, o.body[k]);
        if (n == 0 || n == 1 && !wall) return null; o.body.Insert(i, $"{t} = (P)((s8){v} + {c}i64);"); if (wall) o.body.Insert(i + 1, "__assume(1);"); o.decl.Add($"P {t};"); return o;
    };
    /// <summary>`x = E` where x has other values too: worked out into a variable of its own first, `t = E; x = t`, and the readers behind it read t (late: x gets it at the end of the block).  `t = e; x = t` is one assignment again as long as nobody else reads t
    /// (GoptSingleUseCopyProp 1010c770: one definition, one reader); with one more reader the copy stays and the two are candidates of their own in front of the allocator, which joins them (NColCombineLifetimes 101475b0): the bytes show one register either way</summary>
    public static Alt split(string x, long i0, bool late, string at) => s => {
        long i = find(s, i0, at); if (i < 0 || rcread.DEF.match(at) is not { } m) return null; string? T = s.formals().Get(x) ?? s.type(x).Item1; if (T is null || T.Contains("struct") || T.Contains("U_")) return null; string plainT = T.Replace("PR", "P");
        var o = s.copy(); string t = o.@new(); long e = reach(s, i + 1, x), n = 0; var rx = plain(x); foreach (long k in range(i + 1, e)) { string w = reads(o.body[k], x, rx, t); if (w != o.body[k]) n++; o.body[k] = w; } if (n == 0) return null;
        long to = i + 1; if (late) { while (to < e && !sets(o.body[to], x) && !o.body[to].StartsWith("goto ") && !o.body[to].StartsWith("return") && o.body[to] is not ("break;" or "continue;")) to++; if (to <= i + 2) return null; }
        o.body[i] = $"{t} = {m.g(2)};"; o.body.Insert(to, $"{x} = {t};"); o.decl.Add($"{plainT} {t};"); return o;
    };
    /// <summary>the other way: `y = E; .. x = y` is `x = E` at the place of y, unless x is still read between the two (then its own value would be lost)</summary>
    public static Alt join(string x, string y, long k0, string at) => s => {
        long k = find(s, k0, at); if (k < 0 || y[0] != 'v' || s.type(x).Item1 is not { } T && s.formals().Get(x) is null || s.type(y).Item1 is not { } U || U.Contains("struct") || s.body.Count(l => sets(l, y)) != 1 || rcalt.lives(s, x, y, s.body[k])) return null; string X = s.type(x).Item1 ?? s.formals().Get(x)!;
        var o = s.copy(); var rx = plain(y); string to = X.Replace("PR", "P") == U.Replace("PR", "P") ? x : $"(({U.Replace("PR", "P")})({x}))"; if (o.body.Any(l => re.compile($@"&{y}\b").Has(l))) return null; o.body.Pop(k);
        foreach (long j in range(o.body.Count)) { string l = o.body[j]; if (l.StartsWith(y + " = ")) { string r = l.Cut(y.Length + 3, -1); l = $"{x} = {(to == x ? r : $"({X.Replace("PR", "P")})({r})")};"; } o.body[j] = reads(l, x, rx, to); }
        o.decl = new(o.decl.Where(d => !re.compile($@"\b{y};").Has(d))); return o;
    };
    static readonly Rx READS = re.compile(@"\*\(|\bDAT_"), WRITES = re.compile(@"\w\(.*\)|^\*\(| = .*\w+\(");
    /// <summary>an expression that is written several times from line i on is worked out once, into a variable (an argument that a put-in function reads more than once: BuildArgMap 100b9e10 gives it a variable of its own);
    /// as far as none of its variables gets another value, and one that reads memory not further than the next call or store. wall: one reader is enough</summary>
    public static Alt shared(string x, long i0, bool wall, string at) => s => {
        long i = find(s, i0, at); if (i < 0 || !room(s, i)) return null; var (_, b) = rcread.span(s, rcread.block(s, new Set<long>([i]))); var V = new List<string>(); foreach (var m in VAR.finditer(x)) if (!V.Contains(m.g())) V.Add(m.g());
        bool mem = READS.Has(x); var o = s.copy(); string t = o.@new(); long n = 0;
        for (long k = i; k < b; k++) {
            string ln = o.body[k]; long c = ln.StartsWith(x + " = ") ? x.Length + 3 : 0, was = ln.Cut(c).CountOf(x); if (was > 0) { o.body[k] = ln.Cut(null, c) + ln.Cut(c).Replace(x, t); n += was; }
            if (V.Any(v => sets(ln, v)) || c > 0 || mem && WRITES.Has(ln) && !ln.StartsWith("if ") && !ln.StartsWith("while ")) break;
        }
        if (n == 0 || n == 1 && !wall) return null; o.body.Insert(i, $"auto {t} = {x};"); if (wall) o.body.Insert(i + 1, "__assume(1);"); return o;
    };
    public static Lst<(string, string, Alt)> alternatives(Src s) {
        Lst<(string, string, Alt)> M = []; var B = s.body; var many = new Dictionary<string, int>(); foreach (string ln in B) if (rcread.DEF.match(ln) is { } m) many[m.g(1)] = many.GetValueOrDefault(m.g(1)) + 1; var F = s.formals();
        foreach (var (i, ln) in enumerate(B)) {
            string sh = ln.Cut(0, 30);
            // an address of a part
            var seen = new HashSet<(string, long)>(); foreach (var m in OFF.finditer(ln)) {
                string v = m.g(1); long c = int64(m.g(2)); if (c < 4 || !seen.Add((v, c))) continue; bool more = OFF.finditer(ln).Count(q => q.g(1) == v && int64(q.g(2)) >= c) > 1;
                M.Add(("part", $"part {v}+{c} once in {sh}", part(v, i, c, 1 << 30, true, true, ln))); if (more) M.Add(("part", $"part {v}+{c} in {sh}", part(v, i, c, 1 << 30, true, false, ln)));
                foreach (long size in new long[] { 1, 16, 1 << 30 }) foreach (bool wall in new[] { false, true }) M.Add(("part", $"part {v}+{c} {(size > 16 ? "all" : size)}{(wall ? " wall" : "")} from {sh}", part(v, i, c, size, false, wall, ln)));
            }
            // a copy
            var had = new HashSet<string>(); foreach (var m in VAR.finditer(ln)) {
                string v = m.g(); if (sets(ln, v) && m.start() == 0 || !had.Add(v)) continue; if (many.GetValueOrDefault(v) + (F.Has(v) ? 1 : 0) < 2 && !any(B, x => x.Contains("&" + v + ")") || x.Contains("&" + v + ",") || x.Contains("&" + v + ";"))) continue;
                M.Add(("copy", $"copy {v} once in {sh}", copied(v, i, true, ln))); M.Add(("copy", $"copy {v} from {sh}", copied(v, i, false, ln)));
            }
            foreach (var m in ADDR.finditer(ln)) if (had.Add("&" + m.g(1))) { M.Add(("copy", $"copy &{m.g(1)} once in {sh}", lent(m.g(1), i, true, ln))); M.Add(("copy", $"copy &{m.g(1)} from {sh}", lent(m.g(1), i, false, ln))); }
            // no copy
            if (rcread.DEF.match(ln) is { } q2 && (COPY.match(ln) is not null || rcread.pure(q2.g(2)) && ln.Length < 200)) {
                string x = q2.g(1); var rx = plain(x); M.Add(("direct", $"direct {ln}", direct(i, i, false, ln, ln))); long e = reach(s, i + 1 < B.Count ? i + 1 : i, x), n = 0;
                foreach (long j in range(i + 1, e)) if (reads(B[j], x, rx, "") != B[j] && n++ < 12) { M.Add(("direct", $"direct {ln} once in {B[j].Cut(0, 24)}", direct(i, j, true, ln, B[j]))); if (n > 1) M.Add(("direct", $"direct {ln} from {B[j].Cut(0, 24)}", direct(i, j, false, ln, B[j]))); }
            }
        }
        // one variable or two for a value that x gets among others
        foreach (var (i, ln) in enumerate(B)) if (rcread.DEF.match(ln) is { } d) {
            string x = d.g(1); long more = many.GetValueOrDefault(x) + (F.Has(x) ? 1 : 0);
            if (COPY.match(ln) is { } c) { if (c.g(3)[0] == 'v' && many.GetValueOrDefault(c.g(3)) == 1) M.Add(("split", $"join {ln}", join(x, c.g(3), i, ln))); }
            else if (more > 1 && VAR.Has(d.g(2)) || more > 1 && d.g(2).Contains('(')) { M.Add(("split", $"split {ln.Cut(0, 40)}", split(x, i, false, ln))); M.Add(("split", $"split late {ln.Cut(0, 40)}", split(x, i, true, ln))); }
        }
        // an expression in a variable
        var at2 = new Dictionary<string, List<long>>(); foreach (var (i, a, b, k) in rcread.parts_of(s, true)) { string x = B[i].Cut(a, b); if (k == "at" || x.Length < 8 || !rcread.pure(x) || !VAR.Has(x)) continue; if (!at2.TryGetValue(x, out var l)) at2[x] = l = []; l.Add(i); }
        foreach (var (x, l) in at2) {
            var L = l.Distinct().ToList(); if (l.Count > 1) foreach (long i in L.Take(4)) M.Add(("expr", $"expr {x.Cut(0, 40)} from {B[i].Cut(0, 24)}", shared(x, i, false, B[i])));
            foreach (long i in L.Take(2)) M.Add(("expr", $"expr {x.Cut(0, 40)} wall from {B[i].Cut(0, 24)}", shared(x, i, true, B[i])));
        }
        var same = new Dictionary<string, List<string>>(); foreach (string ln in B) if (rcread.DEF.match(ln) is { } m && m.g(1)[0] == 'v' && m.g(2).Length > 3) { if (!same.TryGetValue(m.g(2), out var l)) same[m.g(2)] = l = []; if (!l.Contains(m.g(1))) l.Add(m.g(1)); }
        foreach (var l in same.Values) for (int a = 0; a < l.Count; a++) for (int b = a + 1; b < Math.Min(l.Count, a + 4); b++) M.Add(("one", $"one {l[a]} {l[b]}", one(l[a], l[b])));
        return M;
    }
}
