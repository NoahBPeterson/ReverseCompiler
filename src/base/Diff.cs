// difflib of Python: SequenceMatcher(None, a, b, autojunk=False) and unified_diff.  Which of several equally long matches is taken decides what the comparison calls a difference.
public sealed class SequenceMatcher<T> where T : notnull {
    readonly IReadOnlyList<T> a, b; readonly Dictionary<T, List<int>> b2j = [];
    Lst<(long a, long b, long size)>? blocks;
    public SequenceMatcher(IReadOnlyList<T> a, IReadOnlyList<T> b, bool autojunk = false) {
        this.a = a; this.b = b;
        for (int j = 0; j < b.Count; j++) { if (!b2j.TryGetValue(b[j], out var l)) b2j[b[j]] = l = []; l.Add(j); }
        if (autojunk && b.Count >= 200) { int most = b.Count / 100 + 1; foreach (var k in b2j.Where(x => x.Value.Count > most).Select(x => x.Key).ToArray()) b2j.Remove(k); }
    }
    static bool Eq(T x, T y) => EqualityComparer<T>.Default.Equals(x, y);
    public (long a, long b, long size) find_longest_match(long alo, long ahi, long blo, long bhi) {
        int bi = (int)alo, bj = (int)blo, size = 0; var len = new Dictionary<int, int>();
        for (int i = (int)alo; i < ahi; i++) {
            var now = new Dictionary<int, int>();
            if (b2j.TryGetValue(a[i], out var l))
                foreach (int j in l) {
                    if (j < blo) continue; if (j >= bhi) break;
                    int k = now[j] = len.GetValueOrDefault(j - 1) + 1; if (k > size) (bi, bj, size) = (i - k + 1, j - k + 1, k);
                }
            len = now;
        }
        while (bi > alo && bj > blo && Eq(a[bi - 1], b[bj - 1])) { bi--; bj--; size++; }                 // elements left out as too frequent
        while (bi + size < ahi && bj + size < bhi && Eq(a[bi + size], b[bj + size])) size++;
        return (bi, bj, size);
    }
    public Lst<(long a, long b, long size)> get_matching_blocks() {
        if (blocks is not null) return blocks;
        var q = new Stack<(long, long, long, long)>(); q.Push((0, a.Count, 0, b.Count)); var L = new List<(long, long, long)>();
        while (q.Count > 0) {
            var (alo, ahi, blo, bhi) = q.Pop(); var (i, j, k) = find_longest_match(alo, ahi, blo, bhi); if (k == 0) continue;
            L.Add((i, j, k)); if (alo < i && blo < j) q.Push((alo, i, blo, j)); if (i + k < ahi && j + k < bhi) q.Push((i + k, ahi, j + k, bhi));
        }
        L.Sort(); long x = 0, y = 0, n = 0; blocks = [];
        foreach (var (i, j, k) in L) if (x + n == i && y + n == j) n += k; else { if (n > 0) blocks.Add((x, y, n)); (x, y, n) = (i, j, k); }
        if (n > 0) blocks.Add((x, y, n));
        blocks.Add((a.Count, b.Count, 0)); return blocks;
    }
    /// <summary>(tag, i1, i2, j1, j2) with tag equal / replace / delete / insert</summary>
    public Lst<(string tag, long i1, long i2, long j1, long j2)> get_opcodes() {
        long i = 0, j = 0; var r = new Lst<(string, long, long, long, long)>();
        foreach (var (x, y, n) in get_matching_blocks()) {
            string t = i < x && j < y ? "replace" : i < x ? "delete" : j < y ? "insert" : "";
            if (t != "") r.Add((t, i, x, j, y));
            (i, j) = (x + n, y + n); if (n > 0) r.Add(("equal", x, i, y, j));
        }
        return r;
    }
    public double ratio() { long n = a.Count + b.Count; return n == 0 ? 1.0 : 2.0 * get_matching_blocks().Sum(m => m.size) / n; }
    public IEnumerable<Lst<(string tag, long i1, long i2, long j1, long j2)>> get_grouped_opcodes(long n = 3) {
        var c = new Lst<(string tag, long i1, long i2, long j1, long j2)>(get_opcodes()); if (c.Count == 0) c.Add(("equal", 0, 1, 0, 1));
        if (c[0].tag == "equal") { var (t, i1, i2, j1, j2) = c[0]; c[0] = (t, Math.Max(i1, i2 - n), i2, Math.Max(j1, j2 - n), j2); }
        if (c[-1].tag == "equal") { var (t, i1, i2, j1, j2) = c[-1]; c[-1] = (t, i1, Math.Min(i2, i1 + n), j1, Math.Min(j2, j1 + n)); }
        var g = new Lst<(string tag, long i1, long i2, long j1, long j2)>();
        foreach (var (t, i1_, i2, j1_, j2) in c) {
            var (i1, j1) = (i1_, j1_);
            if (t == "equal" && i2 - i1 > 2 * n) { g.Add((t, i1, Math.Min(i2, i1 + n), j1, Math.Min(j2, j1 + n))); yield return g; g = []; (i1, j1) = (Math.Max(i1, i2 - n), Math.Max(j1, j2 - n)); }
            g.Add((t, i1, i2, j1, j2));
        }
        if (g.Count > 0 && !(g.Count == 1 && g[0].tag == "equal")) yield return g;
    }
}

public static class difflib {
    /// <summary>difflib.unified_diff(a, b, fromfile, tofile, n=n, lineterm=lineterm); autojunk as in Python there (on)</summary>
    public static IEnumerable<string> unified_diff(IReadOnlyList<string> a, IReadOnlyList<string> b, string fromfile = "", string tofile = "", long n = 3, string lineterm = "\n") {
        static string Range(long s, long e) { long f = s + 1, l = e - s; return l == 1 ? $"{f}" : l == 0 ? $"{f - 1},0" : $"{f},{l}"; }
        bool begun = false;
        foreach (var g in new SequenceMatcher<string>(a, b, true).get_grouped_opcodes(n)) {
            if (!begun) { begun = true; yield return "--- " + fromfile + lineterm; yield return "+++ " + tofile + lineterm; }
            yield return $"@@ -{Range(g[0].i1, g[-1].i2)} +{Range(g[0].j1, g[-1].j2)} @@{lineterm}";
            foreach (var (t, i1, i2, j1, j2) in g) {
                if (t == "equal") { for (long i = i1; i < i2; i++) yield return " " + a[(int)i]; continue; }
                if (t is "replace" or "delete") for (long i = i1; i < i2; i++) yield return "-" + a[(int)i];
                if (t is "replace" or "insert") for (long j = j1; j < j2; j++) yield return "+" + b[(int)j];
            }
        }
    }
}
