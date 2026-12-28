using model;

/// <summary>rcoracle: the search of rcread guided by a known source, to test the search itself and nothing else.  The cost of a text is the distance of its list in front of the register allocator (NColor 10066390) from the list of the true source.  When the search
/// gets to the true list, its steps are enough and only the measure of the normal search leads astray; where it stays behind, the lines that are left name the forms no step can write.  A test: nothing of it is used by the reader</summary>
public static class rcoracle {
    /// <summary>RC_WIDE=1: with the steps that the reader does not take yet</summary>
    public static readonly bool wide = env("RC_WIDE", "0") != "0";
    /// <summary>bridge: from an exact text towards the list of another text, over exact texts only; what is left between the two is what no step can write and what the machine code needs</summary>
    public static bool on, bridge; static List<string> want = [];
    static readonly Dictionary<string, List<string>> SEEN = new(); static Dictionary<string, List<string>> now = new();
    static readonly System.Text.RegularExpressions.Regex V = new(@"\bv\d+", System.Text.RegularExpressions.RegexOptions.Compiled), S = new(@"\bs\d+", System.Text.RegularExpressions.RegexOptions.Compiled);
    /// <summary>a line without the numbers of variables and frame objects</summary>
    public static string bare(string l) => S.Replace(V.Replace(l, "v"), "s");
    /// <summary>without the marks a removed label leaves (0x59e): they decide nothing in the allocator</summary>
    static List<string> lean(IEnumerable<string> L) => L.Where(l => !l.StartsWith("-- 16")).Select(bare).ToList();
    public static bool begin(string addr) {
        var d = rcprint.truth_cap(addr); if (d?.name is null || scripts.prelist.list(d.text, d.flags, d.name) is not { } T) return false;
        want = lean(T); SEEN.Clear(); rcbatch.compiler = compile; rcbatch.named = (nm) => { foreach (var (k, n) in nm.Items) if (now.TryGetValue(n, out var L)) SEEN[(string)k] = L; }; on = true; return true;
    }
    public static bool towards(string addr, string text) {
        if (scripts.prelist.list(text, scripts.game.flags(addr), "rt_fn") is not { } T) return false; want = lean(T); SEEN.Clear(); rcbatch.compiler = compile; rcbatch.named = (nm) => { foreach (var (k, n) in nm.Items) if (now.TryGetValue(n, out var L)) SEEN[(string)k] = L; }; on = bridge = true; return true;
    }
    static (long, string, Bytes?) compile(string text, Lst<string> flags) {
        now = new(); var D = now; var t = new rctrace.Tracer(); t.on(0x10066390, (q, c) => { var m = new Mem(q, c); string n = q.cstr(q.u32(q.u32(m.func) + 4), 400); if (n.Contains("rt_fn")) D[n] = lean(scripts.prelist.lines(m)); return 1; }, (q, c, s) => { });
        var r = t.run(text, flags.Where(f => f != "/w"), null, 300, true); long rc = r.Long("rc"); return (rc, r.Str("out"), rc == 0 && r.Has("obj") ? r["obj"].As<Bytes>() : null);
    }
    public static long dist(string text) => SEEN.TryGetValue(text, out var L) ? distance(want, L) : 1 << 19;
    public static (List<string> want, List<string> have) both(string text) => (want, SEEN.GetValueOrDefault(text, []));
    /// <summary>lines to take out and to put in (Myers)</summary>
    static long distance(List<string> a, List<string> b) {
        int n = a.Count, m = b.Count, max = n + m; var v = new int[2 * max + 2];
        for (int d = 0; d <= max; d++) for (int k = -d; k <= d; k += 2) {
                int x = k == -d || k != d && v[max + k - 1] < v[max + k + 1] ? v[max + k + 1] : v[max + k - 1] + 1, y = x - k; while (x < n && y < m && a[x] == b[y]) { x++; y++; }
                v[max + k] = x; if (x >= n && y >= m) return d;
            }
        return max;
    }
}
