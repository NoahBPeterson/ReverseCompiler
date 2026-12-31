using System; using System.Linq; using System.Collections.Generic; using System.Text.RegularExpressions;

/// <summary>One change at every copy of a piece.  The inliner (ExpandCall and its like, map part 04) writes the body of one inline function at every call of it, so what the source decided once stands in the machine code as often as the function was called.  A step changes one place, and a register is won by the sum over all
/// places (NCOLBenefit), so one copy alone often turns nothing.  Steps whose changed lines have the same shape are therefore written in together, by their positions in the text: variables are numbered anew in each step, constants and names of globals do not count.  From the bytes alone</summary>
public static partial class rcplace {
    static readonly bool COPIES = env("RC_COPIES") != "0"; const int MOST = 60;
    internal readonly record struct Hunk(int from, int to, string[] now);
    static readonly Regex VAR = new(@"\bv\d+\b"), ANY = new(@"\b(?:[va]\d+|(?:DAT|FUN|PTR)_[0-9a-f]+|L\d+|0x[0-9a-f]+(?:ui64|i64|u)?|\d+(?:ui64|i64|u)?)\b");
    /// <summary>the stretches in which two texts differ (Myers' greedy comparison); null when they differ in more than MOST lines</summary>
    internal static List<Hunk>? hunks(string[] A, string[] B) {
        int p = 0, n = A.Length, m = B.Length; while (p < n && p < m && A[p] == B[p]) p++; while (n > p && m > p && A[n - 1] == B[m - 1]) { n--; m--; } int N = n - p, M = m - p; if (N == 0 || M == 0) return N + M == 0 ? [] : N + M > MOST ? null : [new(p, n, B[p..m])];
        var V = new int[2 * MOST + 3]; int z = MOST + 1; var S = new List<int[]>(); int D = -1;
        for (int d = 0; d <= MOST && D < 0; d++) {
            S.Add((int[])V.Clone()); for (int k = -d; k <= d; k += 2) { int x = k == -d || k != d && V[z + k - 1] < V[z + k + 1] ? V[z + k + 1] : V[z + k - 1] + 1, y = x - k; if (x > N || y < 0) { V[z + k] = x; continue; } while (x < N && y < M && A[p + x] == B[p + y]) { x++; y++; } V[z + k] = x; if (x >= N && y >= M) { D = d; break; } }
        }
        if (D < 0) return null; var E = new List<(int x, int y, bool add)>(); for (int d = D, x = N, y = M; d > 0; d--) { var W = S[d]; int k = x - y; bool down = k == -d || k != d && W[z + k - 1] < W[z + k + 1]; int q = down ? k + 1 : k - 1, px = W[z + q], py = px - q; E.Add((px, py, down)); (x, y) = (px, py); } E.Reverse();
        var H = new List<Hunk>(); for (int i = 0; i < E.Count;) { int a = E[i].x, b = a; var now = new List<string>(); int j = i; for (; j < E.Count && (j == i || E[j].x == b); j++) if (E[j].add) now.Add(B[p + E[j].y]); else b = E[j].x + 1; H.Add(new(p + a, p + b, [.. now])); i = j; } return H;
    }
    /// <summary>groups of steps that make the same change at different places, each as one text; what: the step's texts that went into it</summary>
    internal static List<(string name, Alt f, string text, List<string> what)> copies(string at, IEnumerable<(string name, Alt f, string text)> T) {
        var L = new List<(string, Alt, string, List<string>)>(); if (!COPIES) return L; var A = at.Split('\n'); int head = Array.FindLastIndex(A, y => y.Contains(" rt_fn(") && !y.TrimEnd().EndsWith(';')) + 1; var had = VAR.Matches(at).Select(q => q.Value).ToHashSet(); long top = had.Select(v => long.Parse(v[1..])).DefaultIfEmpty(0).Max(); int decl = head + 1; while (decl < A.Length && Regex.IsMatch(A[decl], @"^    [^=(]*\bv\d+(?:\[[^\]]*\])?;$")) decl++;
        var G = new Dictionary<string, List<(string name, string text, List<Hunk> H)>>();
        foreach (var t in T) { if (hunks(A, t.text.Split('\n')) is not { Count: > 0 and <= 16 } H || H[0].from < head) continue; string key = shape(A, H, decl); if (!G.TryGetValue(key, out var g)) G[key] = g = []; g.Add((t.name, t.text, H)); }
        foreach (var (_, g) in G) {
            if (g.Count < 2) continue; var used = new List<(int a, int b)>(); var put = new List<(Hunk h, int no)>(); long next = top; int n = 0; var what = new List<string>();
            foreach (var (_, text, H) in g) {
                if (H.Any(h => h.from >= decl && used.Any(u => h.from <= u.b && u.a <= h.to && !(h.from == u.b && h.to > h.from && u.b > u.a || h.to == u.a && h.to > h.from && u.b > u.a)))) continue; var to = new Dictionary<string, string>(); string fresh(Match q) => had.Contains(q.Value) ? q.Value : to.TryGetValue(q.Value, out var w) ? w : to[q.Value] = $"v{++next}";
                foreach (var h in H.OrderBy(h => h.from >= decl)) { put.Add((new(h.from, h.to, [.. h.now.Select(l => VAR.Replace(l, fresh))]), put.Count)); if (h.from >= decl) used.Add((h.from, h.to)); } n++; what.Add(text);
            }
            if (n < 2) continue; var o = new List<string>(); int i = 0; bool bad = false; foreach (var (h, _) in put.OrderBy(q => q.h.from).ThenBy(q => q.no)) { if (h.from < i) { if (h.to <= i && h.now.Length == 0) continue; bad = true; break; } for (; i < h.from; i++) o.Add(A[i]); o.AddRange(h.now); i = Math.Max(i, h.to); } if (bad) continue; for (; i < A.Length; i++) o.Add(A[i]);
            string now = string.Join("\n", o); var f = rcread.change(at, now); L.Add(($"all {n}: {g[0].name}", x => x.text() == at ? new Src(now) : f(x), now, what));
        }
        return [.. L.OrderByDescending(q => q.Item4.Count)];
    }
    static string shape(string[] A, List<Hunk> H, int decl) {
        var m = new Dictionary<string, string>(); string f(Match q) { string t = q.Value; if (t[0] is 'v' or 'a') return m.TryGetValue(t, out var w) ? w : m[t] = "V" + m.Count; return t[0] == 'L' ? "L" : t.StartsWith("FUN") ? "F" : t.Length > 4 && t[3] == '_' ? "D" : "#"; } var b = new System.Text.StringBuilder(); int last = -1;
        foreach (var h in H.Where(h => h.from >= decl).Concat(H.Where(h => h.from < decl))) { if (h.from >= decl && last >= 0) b.Append('@').Append(Math.Min(h.from - last, 9)).Append('\n'); for (int i = h.from; i < h.to; i++) b.Append('-').Append(ANY.Replace(A[i], f)).Append('\n'); foreach (var l in h.now) b.Append('+').Append(ANY.Replace(l, f)).Append('\n'); if (h.from >= decl) { if (h.to == h.from && h.to < A.Length) b.Append(' ').Append(ANY.Replace(A[h.to], f)).Append('\n'); last = h.to; } }
        return b.ToString();
    }
}
