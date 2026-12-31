using System; using System.Linq; using System.Collections.Generic;

/// <summary>Members of one global object.  The bytes give an address for every access, and the text has a variable for each of them; in the source they are members of one object more often than not.  The compiler decides by symbol: stores of constants side by side are joined
/// only when both places have the same base symbol (PpSsaAreMemsCompatible 1007db50, PpSsaBlockSIMD 1007e0e0), two places of one symbol overlap or not by their offsets, two symbols never do, and an address of one symbol is shared (GoptOptimizeInstr 1005a7a0).
/// An object is written as `extern "C" char DAT_first[];` with `*(T*)((s8)DAT_first + n)` for a member: the same list as a struct with that member.  How far an object reaches is not in the bytes: neighbours without a hole are joined from the start, wider ones are steps</summary>
public static partial class rcalt {
    static readonly Rx GLOBAL = re.compile(@"^extern ""C"" (?:__declspec\(align\(\d+\)\) )?(?:const )?(char|[suf][1248]|P|__m128[id]?) (DAT_([0-9a-f]+))(\[\])?;$");
    static readonly Dictionary<string, int> WIDTH = new() { ["P"] = 8, ["__m128"] = 16, ["__m128i"] = 16, ["__m128d"] = 16 };
    sealed record Glob(string name, long at, string type, bool open, int line) { public int size => open ? 0 : WIDTH.TryGetValue(type, out int n) ? n : type[1] - '0'; }
    static List<Glob> globals(Src s) { var G = new List<Glob>(); for (int i = 0; i < s.head.Count; i++) if (GLOBAL.match(s.head[i]) is { } m) G.Add(new(m.g(2), Convert.ToInt64(m.g(3), 16), m.g(1), m[4] is "[]", i)); return G.OrderBy(g => g.at).ToList(); }
    static bool constant(long a) { try { return !rcpe.image().variable(a); } catch (Exception) { return false; } }
    /// <summary>b becomes a member of the object that begins at a</summary>
    static Src? member(Src s, string a, string b) {
        var G = globals(s); var x = G.Find(g => g.name == a); var y = G.Find(g => g.name == b); if (x is null || y is null || x.at >= y.at) return null; var o = s.copy(); o.head = o.head.Copy(); long d = y.at - x.at;
        string whole(string l, Glob g, long n) => g.open ? re.compile($@"(?<![\w]){g.name}\b").sub(_ => n == 0 ? g.name : $"((char*)((s8){a} + {n}i64))", l) : re.compile($@"&{g.name}\b|(?<![\w]){g.name}\b").sub(m => m.g(0)[0] == '&' ? $"({g.type}*)((s8){a} + {n}i64)" : $"(*({g.type}*)((s8){a} + {n}i64))", l);
        if (!x.open) { o.head[x.line] = $"extern \"C\" char {a}[];"; for (int i = 0; i < o.body.Count; i++) o.body[i] = whole(o.body[i], x, 0); }
        for (int i = 0; i < o.body.Count; i++) o.body[i] = whole(o.body[i], y, d); o.head.RemoveAt(y.line); return o;
    }
    /// <summary>every two neighbours with at most `hole` unused bytes between them are members of one object</summary>
    public static Src globjects(Src s, long hole) {
        var G = globals(s); string? first = null; long end = 0; bool c = false; var J = new List<(string a, string b)>();
        foreach (var g in G) { bool k = constant(g.at); if (first is not null && g.at - end <= hole && k == c && (!k || hole > 0)) { J.Add((first, g.name)); } else { first = g.name; c = k; } end = Math.Max(end, g.at + g.size); }
        foreach (var (a, b) in J) s = member(s, a, b) ?? s; return s;
    }
    public static Lst<(string kind, string name, Alt f)> globsteps(Src s) {
        var M = new Lst<(string, string, Alt)>(); var G = globals(s); if (G.Count < 2) return M; string last = string.Join("\n", s.head);
        foreach (long hole in new long[] { 0, 4, 8, 16, 32, 64 }) { var o = globjects(s, hole); string t = string.Join("\n", o.head); if (t != last) { last = t; M.Add(("globj", $"globals at most {hole} bytes apart are one object", x => { var r = globjects(x, hole); return ReferenceEquals(r, x) ? null : r; })); } }
        for (int i = 0; i + 1 < G.Count; i++) if (G[i + 1].at - G[i].at - G[i].size <= 256) { string a = G[i].name, b = G[i + 1].name; M.Add(("globj", $"{b} is a member of the object at {a}", x => member(x, a, b))); }
        return M;
    }
}
