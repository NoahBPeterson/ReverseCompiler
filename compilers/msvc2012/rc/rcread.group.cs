using System; using System.Linq; using System.Collections.Generic;
using Cost = (long rows, long shape, long skel);

/// <summary>Many changes in one compiled text. A change of the source works mainly on the code of the statements it touches, so changes whose statements lie in different stretches of the
/// original code are written into one text together, and each is judged by the differing rows of its own stretch only. What helps there is then compiled alone like any other change.</summary>
public static partial class rcread {
    /// <summary>"0": every change is compiled alone; "1": those beyond the usual number are grouped; "2": all are grouped first, and fewer are compiled alone</summary>
    public static readonly bool GROUP = env("RC_GROUP", "0") != "0";
    static readonly bool ALL = env("RC_GROUP", "0") == "2";
    static readonly bool SAY = env("RC_SAY", "0") != "0";
    const int MEMBERS = 12, MARGIN = 2, SUSPECTS = 60;

    /// <summary>a comparison as (first row, last row, rows that differ without registers, frame places and order, rows that differ) in rows of the original code; at: the place there for every row of ours</summary>
    internal static (List<(int lo, int hi, long skel, long rows)> parts, int[] at) spread(rccmp.Res r) {
        var (G, O) = (r.G!, r.O!); var g0 = new Dictionary<long, int>(); var o0 = new Dictionary<long, int>();
        for (int i = 0; i < G.Count; i++) g0[G[i].addr] = i; for (int i = 0; i < O.Count; i++) o0[O[i].addr] = i;
        var parts = new List<(int, int, long, long)>(); var at = new int[O.Count]; int x = 0, y = 0, last = Math.Max((int)G.Count - 1, 0);
        void same(int n) { for (; n > 0 && y < at.Length; n--) at[y++] = Math.Min(x++, last); }
        string norm(rccmp.GI q) => q.mn + " " + REG.sub("R", FRAME.sub("[F]", q.ops));
        foreach (var (tag, g, o) in r.diff) {
            if (tag == "target") { if (g.Count > 0 && g0.TryGetValue(g[0].addr, out int t)) parts.Add((t, t, 1, 1)); continue; }
            int gs = g.Count > 0 && g0.TryGetValue(g[0].addr, out int a) ? a : -1, os = o.Count > 0 && o0.TryGetValue(o[0].addr, out int b) ? b : -1; if (gs < 0 && os < 0) continue;
            same(gs >= 0 ? gs - x : os - y); int w = (int)g.Count, from = Math.Min(x, last);
            for (int k = 0; k < o.Count && y < at.Length; k++) at[y++] = Math.Min(x + (w > 0 ? Math.Min(k, w - 1) : 0), last);
            x += w; parts.Add((from, Math.Min(Math.Max(x - 1, from), last), max(g.Count, o.Count) - common(g.Select(norm), o.Select(norm)), max(g.Count, o.Count)));
        }
        same(at.Length - y); return (parts, at);
    }

    /// <summary>the body lines a change touches; a change of declarations touches the statements with its variables</summary>
    static List<int> touched(Src s, Src o) {
        var (A, B) = (s.body, o.body); var T = new List<int>();
        if (A.Count == B.Count) { for (int i = 0; i < A.Count; i++) if (A[i] != B[i]) T.Add(i); }
        else {
            int p = 0, q = 0, m = (int)Math.Min(A.Count, B.Count); while (p < m && A[p] == B[p]) p++; while (q < m - p && A[A.Count - 1 - q] == B[B.Count - 1 - q]) q++;
            for (int i = p; i <= Math.Max(p, (int)A.Count - 1 - q) && i < A.Count; i++) T.Add(i);
        }
        if (T.Count > 0) return T;
        var V = s.decl.Except(o.decl).Concat(o.decl.Except(s.decl)).SelectMany(d => System.Text.RegularExpressions.Regex.Matches(d, @"\b[av]\d+\b").Select(m => m.Value)).ToHashSet(); if (V.Count == 0) return T;
        for (int i = 0; i < A.Count; i++) if (System.Text.RegularExpressions.Regex.Matches(A[i], @"\b[av]\d+\b").Any(m => V.Contains(m.Value))) T.Add(i);
        return T;
    }

    sealed class Bunch { public Src text = null!; public bool[] mask = []; public List<(int c, bool[] mask)> of = []; }

    /// <summary>the changes C of the text s (whose comparison with source lines is r) that make their own stretch of the original code better: their places in C, the best first.
    /// judged: hands every compiled text to the search</summary>
    static List<int> suspects(Src s, rccmp.Res r, IReadOnlyList<(string name, Alt f, Src o)> C, Func<List<Src>, List<rccmp.Res?>> compile, Func<bool> over, List<int> wide) {
        var gain = new Dictionary<int, long>(); if (r.G is null || r.O is null || r.G.Count == 0) return [];
        var (base0, at) = spread(r); int n = (int)r.G.Count; long first = front(s); var code = new SortedDictionary<int, (int lo, int hi)>();
        for (int j = 0; j < at.Length; j++) if (r.O[j].line is long l && l - first is var k && k >= 0 && k < s.body.Count) code[(int)k] = code.TryGetValue((int)k, out var w) ? (Math.Min(w.lo, at[j]), Math.Max(w.hi, at[j])) : (at[j], at[j]);
        if (code.Count == 0) return []; var keys = code.Keys.ToArray();
        bool[]? stretch(Src o) {
            var T = touched(s, o); if (T.Count == 0) return null; var m = new bool[n]; int size = 0;
            void add((int lo, int hi) w) { for (int i = Math.Max(0, w.lo - MARGIN); i <= Math.Min(n - 1, w.hi + MARGIN); i++) if (!m[i]) { m[i] = true; size++; } }
            foreach (int t in T) { int p = Array.BinarySearch(keys, t); if (p >= 0) { add(code[t]); continue; } p = ~p; if (p > 0) add(code[keys[p - 1]]); if (p < keys.Length) add(code[keys[p]]); }
            return size > Math.Max(24, n * 2 / 5) ? null : m;
        }
        static (long skel, long rows) cost(List<(int lo, int hi, long skel, long rows)> P, bool[] m) { long a = 0, b = 0; foreach (var (lo, hi, k, q) in P) for (int i = lo; i <= hi; i++) if (m[i]) { a += k; b += q; break; } return (a, b); }
        var open = new List<Bunch>(); var all = new List<Bunch>();
        for (int c = 0; c < C.Count; c++) {
            if (stretch(C[c].o) is not { } m) { wide.Add(c); continue; } bool put = false;
            foreach (var b in open) {
                if (Enumerable.Range(0, n).Any(i => m[i] && b.mask[i])) continue; Src? t; try { t = C[c].f(b.text); } catch (Exception) { t = null; } if (t is null) continue;
                t.log = b.text.log + new Lst<string> { C[c].name }; b.text = t; for (int i = 0; i < n; i++) b.mask[i] |= m[i]; b.of.Add((c, m)); if (b.of.Count >= MEMBERS) open.Remove(b); put = true; break;
            }
            if (put) continue; var o = C[c].o; o.log = s.log + new Lst<string> { C[c].name }; var q = new Bunch { text = o, mask = (bool[])m.Clone(), of = [(c, m)] }; all.Add(q); open.Add(q); if (open.Count > 40) open.RemoveAt(0);
        }
        for (int round = 0; round < 5 && all.Count > 0 && !over(); round++) {
            var R = new List<rccmp.Res?>(); foreach (var part in all.Chunk(120)) R.AddRange(over() ? part.Select(_ => (rccmp.Res?)null) : compile(part.Select(b => b.text).ToList()));
            var again = new List<Bunch>(); if (SAY) print($"  group round {round}: {all.Count} texts, {all.Sum(b => b.of.Count)} changes of {C.Count}, {R.Count(z => z is { ok: true })} compile, {R.Count(z => z is null)} without a result");
            foreach (var (b, z) in all.Zip(R)) {
                if (z is { ok: true, G: not null, O: not null }) { var P = spread(z).parts; foreach (var (c, m) in b.of) { var (x, y) = (cost(base0, m), cost(P, m)); long g = 4 * (x.skel - y.skel) + (x.rows - y.rows); if (y.skel <= x.skel && g > 0) gain[c] = g; } }
                else if (z is not null && b.of.Count > 1) foreach (var half in b.of.Chunk((b.of.Count + 1) / 2)) {     // one of them does not compile
                    var t = s; var of = new List<(int, bool[])>(); foreach (var (c, m) in half) { Src? u; try { u = C[c].f(t); } catch (Exception) { u = null; } if (u is null) continue; u.log = t.log + new Lst<string> { C[c].name }; t = u; of.Add((c, m)); }
                    if (of.Count > 0) again.Add(new Bunch { text = t, of = of });
                }
            }
            all = again;
        }
        if (SAY) print($"  suspects {gain.Count}: {string.Join(", ", gain.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Value} {C[x.Key].name.Cut(0, 40)}"))}");
        return gain.OrderByDescending(x => x.Value).Take(SUSPECTS).Select(x => x.Key).ToList();
    }
}
