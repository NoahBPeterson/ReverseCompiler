/// <summary>A pointer is tested a second time.  `if (p) { *E = 0; .. p->Release(); }` in the bytes is often a library's `if (ptr != 0) { T* old = ptr; ptr = 0; if (old) old->Release(); }`: the inlined assignment of a pointer class tests its own second variable again.  The optimizer leaves that test in front of the
/// register allocator (the store between the two tests keeps GoptQuickConstantFoldCompare 101119c0 from it, which only looks at a block that begins with the test), and the finished code has it no more (which later routine takes it away: not verified in the code).  When both tests ask the same variable GoptConstantFoldCompareBlk 101119f0 settles the second one; it stays when the first one asks the member itself, as the library's operator does.  It is one more use of the value, one more block and mostly one more
/// variable, and priorities and registers hang on that.  In 29 of 364 big known functions the source has more such tests than our text.  Reach in the bytes: every `if (X != 0)` whose first use of X stands behind another statement</summary>
public static partial class rcalt {
    static readonly Rx NOUGHT = re.compile(@"^(?:\([su]\d\))*0(?:u?i64)?u?$");
    /// <summary>the list with the statements for which X is not 0, and the first and last of the ones to go behind the second test; null: no such place</summary>
    static (Lst<Nd> R, long from, long to, long start, string x)? retest(Lst<Nd> L, long i) {
        var n = L[i]; if (!isif(n) || EQ.match(cond(n)) is not M m || !NOUGHT.Is(m.g(4)) || on(m[1]) != on(m[5])) return null; bool ne = m[3] == "!=" != on(m[1]); string x = m.g(2);
        var (R, a) = ne ? (n.b!, 0L) : n.e is not null ? (n.e, 0L) : jumps(n.b!) ? (L, i + 1) : (null!, 0L); if (R is null) return null; var rx = word(x); var set = sets(x); bool has(long k, Rx r) => lines([R[k]]).Any(y => r.Has(y));
        long j = a; while (j < R.Count && !has(j, rx)) j++; if (j == a || j >= R.Count || has(j, set)) return null; if (isif(R[j]) && cond(R[j]) == cond(n)) return null;
        long z = j; for (long k = j; k < R.Count && !has(k, set); k++) if (has(k, rx)) z = k;
        for (long k = z; k > j - 1; k--) foreach (string y in lines([R[k]])) if (DEF.match(y) is M d && d.g(1)[0] == 'v') { var u = word(d.g(1)); for (long q = R.Count - 1; q > z; q--) if (has(q, u)) { z = q; break; } }
        for (long k = j; k <= z; k++) if (has(k, set) || R[k].line && ISLABEL.Is(R[k].h)) return null; return (R, j, z, a, x);
    }
    /// <summary>the second test; own: of a second variable that takes the pointer in front of the statements between the two</summary>
    public static Alt tested((string, long) k, bool own) => placed(k, anyif, (s, w) => {
        var (t, L, i, _) = w; if (retest(L, i) is not var (R, a, z, start, x)) return null; var B = lines(new(R.Cut(a, z + 1))); string v = x; Lst<string>? extra = null;
        if (own) { string? T = s.type(x).Item1; if (!on(T)) T = s.formals().Get(x); if (T is null) return null; v = s.@new(); extra = [$"{T} {v};"]; var rx = word(x); B = new(B.Select(y => rx.sub(v, y))); }
        string c = EQ.match(cond(L[i]))!.g(4), h = c.Contains("i64") ? $"if ((s8){v} != {c}) {{" : $"if ({v} != {c}) {{"; R.SetCut(a, z + 1, [new Nd(h, parse(B), null, "}")]); if (own) R.Insert((int)start, new Nd($"{v} = {x};")); return made(s, t, extra);
    });
    /// <summary>as the library's operator has it: `X = M; if (X) { *E = 0; rest }` becomes `if (M) { X = M; *E = 0; if (X) { rest } }`, M a place in memory that is read into X right in front of the test and X not used outside the block</summary>
    public static Alt reread((string, long) k) => placed(k, anyif, (s, w) => {
        var (t, L, i, _) = w; if (retest(L, i) is not var (R, a, z, start, x) || i == 0 || !L[i - 1].line || DEF.match(L[i - 1].h) is not M d || d.g(1) != x || !d.g(2).Contains("*(") || CALL.Has(d.g(2)) || d.g(2).Contains("volatile")) return null;
        var rx = word(x); string def = L[i - 1].h, c = cond(L[i]); bool inner = ReferenceEquals(R, L[i].b) || ReferenceEquals(R, L[i].e); if (!inner) return null; long all = s.body.Sum(l => (long)rx.findall(l).Count), here = lines(new(L.Cut(i - 1, i + 1))).Sum(l => (long)rx.findall(l).Count); if (all != here) return null;
        string e = d.g(2); if (System.Text.RegularExpressions.Regex.Match(e, @"^\(P\)(\*\(s8\*\).*)$") is { Success: true } q) e = q.Groups[1].Value; string h = rx.sub("(" + e + ")", c); if (h.StartsWith("(s8)(")) h = h[4..];
        var B = lines(new(R.Cut(a, z + 1))); R.SetCut(a, z + 1, [new Nd(c.Contains("i64") ? $"if ((s8){x} != 0i64) {{" : $"if ({x} != 0) {{", parse(B), null, "}")]); R.Insert((int)start, new Nd(def)); L[i].h = iff(h); L.RemoveAt((int)i - 1); return made(s, t);
    });
    static Lst<(string, long)> retests(Src s) => new(places_of(tree(s)).Where(q => retest(q.Item2.Item1, q.Item2.Item2) is not null).Select(q => q.Item1));
    static Lst<(string, string, Alt)> testedsteps(Src s) {
        var M = new Lst<(string, string, Alt)>(); var K = retests(s);
        foreach (var k in K) foreach (bool own in new[] { true, false }) { var (q, o) = (k, own); M.Add(("tested", $"tested again{(o ? " own" : "")} {q.Item1.Cut(null, 44)}{(q.Item2 != 0 ? $" #{q.Item2}" : "")}", tested(q, o))); }
        foreach (var k in K) { var q = k; if (reread(q)(s) is not null) M.Add(("tested", $"tested and read again {q.Item1.Cut(null, 44)}{(q.Item2 != 0 ? $" #{q.Item2}" : "")}", reread(q))); }
        if (M.Count(q => q.Item2.StartsWith("tested and read")) > 1) M.Add(("tested", "tested and read again all", z => { Src r = z; foreach (var k in Enumerable.Reverse(retests(z))) if (reread(k)(r) is { } u) r = u; return ReferenceEquals(r, z) ? null : r; }));
        if (K.Count > 1) foreach (bool own in new[] { true, false }) { bool o = own; M.Add(("tested", "tested again all" + (o ? " own" : ""), z => { Src r = z; foreach (var k in Enumerable.Reverse(retests(z))) if (tested(k, o)(r) is { } u) r = u; return ReferenceEquals(r, z) ? null : r; })); }
        return M;
    }
}
