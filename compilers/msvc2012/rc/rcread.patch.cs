using System; using System.Linq; using System.Collections.Generic;

/// <summary>A whole text as a step.  The questions to the allocator, the scheduler and the inliner answer with a finished text; to be written together with other steps it has to become a change of lines that finds its place in another text</summary>
public static partial class rcread {
    static readonly System.Text.RegularExpressions.Regex NAMED = new(@"(?<=\b(?:U_)?)v(\d+)\b", System.Text.RegularExpressions.RegexOptions.Compiled);
    /// <summary>the runs of lines that differ between a and b: (line in front, lines out, lines in, line behind)</summary>
    static List<(string? pre, string[] old, string[] now, string? post)> hunks(IList<string> a, IList<string> b) {
        int p = 0, n = a.Count, m = b.Count; while (p < n && p < m && a[p] == b[p]) p++; while (n > p && m > p && a[n - 1] == b[m - 1]) { n--; m--; }
        var C = new int[n - p + 1, m - p + 1]; for (int i = n - 1; i >= p; i--) for (int j = m - 1; j >= p; j--) C[i - p, j - p] = a[i] == b[j] ? C[i - p + 1, j - p + 1] + 1 : Math.Max(C[i - p + 1, j - p], C[i - p, j - p + 1]);
        var H = new List<(string?, string[], string[], string?)>(); for (int i = p, j = p; i < n || j < m;) {
            if (i < n && j < m && a[i] == b[j]) { i++; j++; continue; } int i0 = i, j0 = j; while ((i < n || j < m) && !(i < n && j < m && a[i] == b[j])) if (j >= m || i < n && C[i - p + 1, j - p] >= C[i - p, j - p + 1]) i++; else j++;
            H.Add((i0 > 0 ? a[i0 - 1] : null, a.Skip(i0).Take(i - i0).ToArray(), b.Skip(j0).Take(j - j0).ToArray(), i < a.Count ? a[i] : null));
        }
        return H;
    }
    static Lst<string>? patched(IList<string> L, List<(string? pre, string[] old, string[] now, string? post)> H, bool decl = false) {
        var o = L.ToList(); int from = 0; foreach (var (pre, old, now, post) in H) {
            // the place: the old lines with the most of their surroundings, behind the change before
            int best = -1, points = -1, same = 0; for (int i = from; i + old.Length <= o.Count; i++) {
                bool ok = true; for (int k = 0; k < old.Length && ok; k++) ok = o[i + k] == old[k]; if (!ok) continue;
                int c = ((i > 0 ? o[i - 1] : null) == pre ? 1 : 0) + ((i + old.Length < o.Count ? o[i + old.Length] : null) == post ? 1 : 0); if (c > points) (best, points, same) = (i, c, 1); else if (c == points) same++;
            }
            if (decl && old.Length == 0 && (points < 1 || same > 1)) (best, points, same) = (o.Count, 1, 1);          // a new variable: another step put one there too
            if (best < 0 || old.Length == 0 && points < 1 || same > 1) return null; o.RemoveRange(best, old.Length); o.InsertRange(best, now); from = best + now.Length;
        }
        return new(o);
    }
    /// <summary>the step that leads from text a to text b, for other texts too; variables it brings in get new numbers there</summary>
    internal static Alt change(string a, string b) {
        var (A, B) = (new Src(a), new Src(b)); var (hh, dd, bb) = (hunks(A.head, B.head), hunks(A.decl, B.decl), hunks(A.body, B.body)); var known = NAMED.Matches(a).Select(m => m.Value).ToHashSet(); var fresh = NAMED.Matches(b).Select(m => m.Value).Where(v => !known.Contains(v)).Distinct().ToList();
        return s => {
            var to = new Dictionary<string, string>(); if (fresh.Count > 0) { string t = s.text(); long top = NAMED.Matches(t).Select(m => int64(m.Groups[1].Value)).Concat(fresh.Select(v => int64(v[1..]))).DefaultIfEmpty(0).Max(); foreach (string v in fresh) if (System.Text.RegularExpressions.Regex.IsMatch(t, $@"\b(?:U_)?{v}\b")) to[v] = "v" + ++top; }
            List<(string?, string[], string[], string?)> named(List<(string? pre, string[] old, string[] now, string? post)> H) => to.Count == 0 ? H : H.Select(h => (h.pre, h.old, h.now.Select(l => NAMED.Replace(l, m => to.TryGetValue(m.Value, out var w) ? w : m.Value)).ToArray(), h.post)).ToList();
            if (patched(s.head, named(hh)) is not { } h1 || patched(s.decl, named(dd), true) is not { } d1 || patched(s.body, named(bb)) is not { } b1) return null; var o = s.copy(); (o.head, o.decl, o.body) = (h1, d1, b1); return o;
        };
    }
}
