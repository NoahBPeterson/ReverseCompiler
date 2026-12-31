using System; using System.Linq; using System.Collections.Generic;

/// <summary>Several vectors that were members of one object: the rows of a matrix, the result of an expanded function that gives back two to four vectors.  GoptSingleUseCopyProp 1010c770 folds a value that is read once into its reader, but never a definition that sets its
/// variable only in part: a member stays a statement of its own.  So all members are worked out first and their readers follow, and the lives are those of an aggregate (NColPrioritizeCandidates 10184d70).  An object with a single vector is no different from a plain variable
/// (297 known vector functions: 5 nearer, 5 further).  rctriple does the same for three floats.
///   a   the summands of several sums, `x = add(E, x); y = add(F, y);`, as `r.o0 = E; r.o16 = F; x = add(r.o0, x); y = add(r.o16, y);`
///   b   vectors calculated alike one after the other</summary>
public static partial class rcalt {
    /// <summary>a place that holds a vector: a variable or a member of one, `v6.m0_12_16.f = ..`</summary>
    static readonly Rx HOLDER = re.compile(@"^(v\d+)((?:\.\w+)*) = (.*);$"); static readonly Rx VSUM = re.compile(@"^_mm_(?:add|sub|mul|min|max|and|or|xor)_(?:ps|pd|epi\d+)$");
    static readonly Rx VCALL = re.compile(@"^(_mm_\w+)\("), NUMS = re.compile(@"\b[av]\d+\b"), OFFS = re.compile(@"\b\d+(?:i64|ui64|u)?\b|DAT_[0-9a-f]+");
    static string shapeof(string e) => OFFS.sub("#", NUMS.sub("v", e));
    static string newvar(Src s) { long n = 0; foreach (string l in s.decl.Concat(s.body)) foreach (var m in re.compile(@"\bv(\d+)\b").finditer(l)) n = Math.Max(n, long.Parse(m.g(1))); return $"v{n + 1}"; }
    static string rowdecl(string v, int n) => $"struct __declspec(align(16)) {{ {string.Join(" ", Enumerable.Range(0, n).Select(k => $"__m128 o{16 * k};"))} }} {v};";
    static List<(int a, int b)> runs(Src s) { var R = new List<(int, int)>(); for (int i = 0; i < s.body.Count;) { if (!straight(s.body[i])) { i++; continue; } int j = i; while (j < s.body.Count && straight(s.body[j])) j++; R.Add((i, j)); i = j; } return R; }
    /// <summary>the sums of one straight piece: (line, sum, what is added, the text with a hole for it)</summary>
    static List<List<(int i, string v, string e, string with)>> sums(Src s) {
        var T = types(s); var O = new List<List<(int, string, string, string)>>(); foreach (var (a, b) in runs(s)) {
            var L = new List<(int i, string v, string e, string with)>(); for (int i = a; i < b; i++) {
                if (HOLDER.match(s.body[i]) is not { } m || VCALL.match(m.g(3)) is not { } c || VSUM.match(c.g(1)) is null || m[2] is null or "" && (!T.TryGetValue(m.g(1), out var t) || t != "__m128")) continue; string v = m.g(1) + m[2], e = m.g(3); int o = c.g(0).Length - 1; if (closes(e, o) != e.Length - 1) continue; var A = argsof(e, o, e.Length - 1); if (A.Count != 2) continue;
                string x = e[A[0].from..A[0].to].Trim(), y = e[A[1].from..A[1].to].Trim(); bool one = x == v; if (one == (y == v)) continue; string f = one ? y : x; if (!f.StartsWith("_mm_") || names(f, m.g(1))) continue; L.Add((i, v, f, one ? $"{c.g(1)}({v}, @)" : $"{c.g(1)}(@, {v})"));
            }
            // no sum is read or set between its line and the last one
            while (L.Count > 1) { int last = L[^1].i; int bad = L.FindIndex(q => Enumerable.Range(q.i + 1, last - q.i).Any(k => names(s.body[k], q.v.Split('.')[0]))); if (bad < 0) break; L.RemoveAt(bad); } if (L.Count > 1) O.Add(L);
        }
        return O;
    }
    static Src split(Src s, List<(int i, string v, string e, string with)> L) {
        var o = s.copy(); string r = newvar(s); o.decl.Add((s.decl.Count > 0 && s.decl[0].StartsWith("    ") ? "    " : "") + rowdecl(r, L.Count)); for (int k = 0; k < L.Count; k++) o.body[L[k].i] = $"{r}.o{16 * k} = {L[k].e};"; int at = L[^1].i + 1; for (int k = 0; k < L.Count; k++) o.body.Insert(at + k, $"{L[k].v} = {L[k].with.Replace("@", $"{r}.o{16 * k}")};"); return o;
    }
    /// <summary>vectors set once, one after the other by expressions of one shape</summary>
    static List<List<string>> alike(Src s) {
        var T = types(s); var O = new List<List<string>>(); foreach (var (a, b) in runs(s)) {
            var H = new Dictionary<string, List<string>>(); for (int i = a; i < b; i++) if (SETS.match(s.body[i]) is { } m && T.TryGetValue(m.g(1), out var t) && t == "__m128" && m.g(2).StartsWith("_mm_") && setter(s, m.g(1)) == i) { string h = shapeof(m.g(2)); if (!H.TryGetValue(h, out var L)) H[h] = L = []; L.Add(m.g(1)); }
            foreach (var L in H.Values) if (L.Count > 1) O.Add(L);
        }
        return O;
    }
    /// <summary>the vectors that are set once, piece by piece in the order of their lines</summary>
    static List<List<string>> near(Src s) { var T = types(s); return runs(s).Select(r => Enumerable.Range(r.a, r.b - r.a).Select(i => SETS.match(s.body[i]) is { } m && T.TryGetValue(m.g(1), out var t) && t == "__m128" && setter(s, m.g(1)) == i ? m.g(1) : null).Where(v => v is not null).Select(v => v!).ToList()).Where(L => L.Count > 1).ToList(); }
    /// <summary>Statements of one shape in one straight piece whose same part (an expression that gives a vector) may be worked out before all of them: (what they share, the lines, the parts).  The order in which the members are worked out is the source's: GoptSingleUseCopyProp 1010c770 folds a
    /// loose value back into its reader and with it its place among the others, a member it leaves where it stands.  So every order is a source of its own (a loop of matrix products: 94 wrong lines in the order 1 2 3, as without an object, and 24 in the order 2 3 1)</summary>
    static List<(string key, List<(int i, int from, int to)> L)> parts(Src s) {
        var O = new List<(string, List<(int, int, int)>)>(); foreach (var (a, b) in runs(s)) {
            var H = new Dictionary<string, List<(int i, int from, int to)>>(); for (int i = a; i < b; i++) {
                string l = s.body[i]; int eq = l.IndexOf(" = "); if (eq < 0 || !l.Contains("_mm_")) continue; for (int k = l.IndexOf("_mm_", eq); k >= 0; k = l.IndexOf("_mm_", k + 4)) {
                    if (k > 0 && (char.IsLetterOrDigit(l[k - 1]) || l[k - 1] == '_') || VCALL.match(l[k..]) is not { } c || !VPART.Is(c.g(1))) continue; int e = closes(l, k + c.g(0).Length - 1); if (e < 0 || k == eq + 3 && e >= l.Length - 2) continue;
                    string key = shapeof(l[..k]) + "@" + shapeof(l[(e + 1)..]); if (!H.TryGetValue(key, out var L)) H[key] = L = []; if (L.Count == 0 || L[^1].i != i) L.Add((i, k, e + 1));
                }
            }
            foreach (var (key, L) in H) if (L.Count > 1) O.Add((key, L));
        }
        return O;
    }
    static readonly Rx VPART = re.compile(@"^_mm_(?:add|sub|mul|div|min|max|and|or|xor|andnot|shuffle|cmp\w+|unpack\w+|movehl|movelh|sqrt)_(?:ps|pd|epi\d+)$");
    /// <summary>the parts worked out first as members of one object, in the given order, the statements after them</summary>
    static Src? asparts(Src s, List<(int i, int from, int to)> L, int[] order) {
        int at = L[0].i; var W = new List<string>(); for (int k = 0; k < L.Count; k++) { var (i, f, t) = L[k]; string e = s.body[i][f..t]; foreach (var v in NUMS.finditer(e).Select(m => m.g(0)).Distinct()) for (int j = at; j < i; j++) if (HOLDER.match(s.body[j]) is { } m && m.g(1) == v) return null; if (e.Contains('*')) for (int j = at; j < i; j++) if (s.body[j].TrimStart().StartsWith('*') || s.body[j].Contains("_mm_store")) return null; W.Add(e); }
        var o = s.copy(); string r = newvar(s); o.decl.Add((s.decl.Count > 0 && s.decl[0].StartsWith("    ") ? "    " : "") + rowdecl(r, L.Count)); for (int k = 0; k < L.Count; k++) { var (i, f, t) = L[k]; o.body[i] = s.body[i][..f] + $"{r}.o{16 * k}" + s.body[i][t..]; } for (int k = 0; k < order.Length; k++) o.body.Insert(at + k, $"{r}.o{16 * order[k]} = {W[order[k]]};"); return o;
    }
    static readonly Dictionary<int, int[][]> ORDERS = new() { [2] = [[0, 1], [1, 0]], [3] = [[0, 1, 2], [1, 2, 0], [2, 1, 0], [2, 0, 1], [1, 0, 2], [0, 2, 1]], [4] = [[0, 1, 2, 3], [3, 2, 1, 0], [1, 2, 3, 0], [3, 0, 1, 2]] };
    static Src? asrows(Src s, List<string> V) {
        var o = s.copy(); string r = newvar(s); for (int k = 0; k < V.Count; k++) { int d = o.decl.ToList().FindIndex(l => VECVAR.match(l.Trim()) is { } m && m.g(2) == V[k]); if (d < 0 || o.body.Any(l => l.Contains("&" + V[k]) && names(l, V[k]))) return null; o.decl.RemoveAt(d); var rx = re.compile($@"\b{V[k]}\b"); int q = k; for (int i = 0; i < o.body.Count; i++) o.body[i] = rx.sub($"{r}.o{16 * q}", o.body[i]); }
        o.decl.Add((s.decl.Count > 0 && s.decl[0].StartsWith("    ") ? "    " : "") + rowdecl(r, V.Count)); return o;
    }
    public static Src rows(Src s, string how) {
        if (how.Contains('a')) for (int n = 0; n < 12 && sums(s) is { Count: > 0 } S && S.Find(L => L.Count is >= 2 and <= 4) is { } L1; n++) s = split(s, L1);
        if (how.Contains('b')) foreach (var L in alike(s)) for (int k = 0; k < L.Count;) { int n = L.Count - k is var z && z <= 4 ? z : z == 5 || z == 6 || z == 9 ? 3 : 4; if (n < 2) break; s = asrows(s, L.GetRange(k, n)) ?? s; k += n; }
        return s;
    }
    /// <summary>the same as steps of the search: each group of sums, each group of vectors calculated alike, as one object of two to four vectors</summary>
    public static IEnumerable<(string kind, string name, Alt f)> rowsteps(Src s) {
        if (!s.body.Any(l => l.Contains("_mm_"))) yield break;
        foreach (var L in sums(s)) for (int n = Math.Min(4, L.Count); n >= 2; n--) for (int k = 0; k + n <= L.Count; k += n) { string a = L[k].v, z = L[k + n - 1].v; int c = n; yield return ("rows", $"rows sum {a}..{z}", (Alt)(q => sums(q).Find(M => M.Any(x => x.v == a) && M.Any(x => x.v == z)) is { } M && M.FindIndex(x => x.v == a) is var b && b + c <= M.Count ? split(q, M.GetRange(b, c)) : null)); }
        foreach (var (key, L) in parts(s)) for (int n = Math.Min(4, L.Count); n >= 2; n--) for (int k = 0; k + n <= L.Count; k += n) {
            string a = s.body[L[k].i], z = s.body[L[k + n - 1].i]; string who = $"{a[..Math.Min(20, a.IndexOf(" = "))]}..{z[..Math.Min(20, z.IndexOf(" = "))]} {L[k].from}"; string la = a[..(a.IndexOf(" = ") + 3)], lz = z[..(z.IndexOf(" = ") + 3)]; int c = n;
            foreach (var P in ORDERS[n]) yield return ("rows", $"rows part {who} {string.Join("", P)}", (Alt)(q => parts(q).Where(g => g.key == key).Select(g => { int x = g.L.FindIndex(u => q.body[u.i].StartsWith(la)); return x >= 0 && x + c <= g.L.Count && q.body[g.L[x + c - 1].i].StartsWith(lz) ? asparts(q, g.L.GetRange(x, c), P) : null; }).FirstOrDefault(o => o is not null)));
        }
        foreach (var L in alike(s)) for (int n = Math.Min(4, L.Count); n >= 2; n--) for (int k = 0; k + n <= L.Count; k += n) { var V = L.GetRange(k, n); yield return ("rows", $"rows {string.Join(" ", V)}", (Alt)(q => V.All(v => setter(q, v) >= 0) ? asrows(q, V) : null)); }
        // two to four vectors set one after the other in one straight piece, whatever their expressions look like
        var had = new HashSet<string>(); foreach (var L in near(s)) for (int n = Math.Min(4, L.Count); n >= 2; n--) for (int k = 0; k + n <= L.Count; k++) { var V = L.GetRange(k, n); string q0 = string.Join(" ", V); if (had.Add(q0)) yield return ("rows", $"rows {q0}", (Alt)(q => V.All(v => setter(q, v) >= 0) ? asrows(q, V) : null)); }
    }
}
