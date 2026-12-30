/// <summary>Neighbours in the frame as one object.  Source: `struct { P* p; int n; } it; f(&it);` or any small class with its members set one by one.  A variable of the front end is one symbol, and everything that is decided by symbol is decided for the whole object:
/// StackPack::colorElemental 10052ec0 gives it one place (loose variables share theirs with others that live at other times), ComputeReachesAndAliases 101ca080 and ComputeLocalLiveness 100d4540 let every member live and change when the address of one is known.
/// The lifter sees places only and writes loose variables; the line `// frame` of the text names the place and size of each.  Here neighbours become one struct, and an object of one member becomes the variable it holds</summary>
public static partial class rcalt {
    static readonly Rx SINGLE = re.compile(@"^struct (?:\w+ )?\{ (\w+) o; \} (v\d+);$"), DECL1 = re.compile(@"^((?:__declspec\(align\(\d+\)\) )*)(.+?)\s+(v\d+)((?:\[\d+\])*);$");
    static List<(string v, long off, long size)> places(Src s) { var L = new List<(string, long, long)>(); foreach (string h in s.head) if (h.StartsWith("// frame ")) foreach (string w in h[9..].Split(' ', StringSplitOptions.RemoveEmptyEntries)) { var q = w.Split(':'); if (q.Length == 3) L.Add((q[0], int64(q[1]), int64(q[2]))); } return L.OrderBy(x => x.Item2).ToList(); }
    public static Lst<(string kind, string name, Alt f)> grouped(Src s) {
        var M = new Lst<(string, string, Alt)>(); foreach (string d in s.decl) if (SINGLE.match(d) is { } m) M.Add(("object", "plain " + m.g(2), unwrapped(m.g(2))));
        var P = places(s).Where(p => s.decl.Any(d => DECL1.match(d) is { } m && m.g(3) == p.v && !d.Contains("volatile"))).ToList(); int n = 0;
        for (int i = 0; i < P.Count; i++) for (int j = i + 1; j < Math.Min(P.Count, i + 8) && n < 150; j++) {
            long end = P[j - 1].off + P[j - 1].size, gap = P[j].off - end; if (gap < 0 || gap >= Math.Min(8, Math.Max(P[j].size, 1)) && gap != 0 || P[j].off + P[j].size - P[i].off > 512) break;
            var g = P.Skip(i).Take(j - i + 1).ToList(); n++; M.Add(("group", "one object " + string.Join(" ", g.Select(x => x.v)), together(g.Select(x => x.v).ToList())));
        }
        foreach (string h in s.head) if (members(h) is { } O && s.decl.Any(d => d.EndsWith($"U_{O.v} {O.v};"))) {
            if (O.L.Count > 2) M.Add(("group", $"every member of {O.v} on its own", cutup(O.v, -1))); foreach (var x in O.L.Skip(1).Take(16)) M.Add(("group", $"two objects {O.v} at {x.off}", cutup(O.v, x.off)));
        }
        return M;
    }
    static readonly Rx OBJECT = re.compile(@"^struct U_(v\d+) \{ (.*) \};$"), OFMEMBER = re.compile(@"^(.+?) o(\d+)((?:\[\d+\])*)$"), PADDING = re.compile(@"^char p(\d+)\[(\d+)\]$");
    /// <summary>the members of an object that this reader has put together or named, with their places and where the filling behind each begins; null for every other line</summary>
    static (string v, List<(string type, long off, string dims, long end)> L)? members(string h) {
        if (OBJECT.match(h) is not { } m) return null; var L = new List<(string type, long off, string dims, long end)>(); foreach (string w in m.g(2).Split(';', StringSplitOptions.RemoveEmptyEntries)) {
            string q = w.Trim(); if (PADDING.match(q) is { } f) { if (L.Count == 0) return null; L[^1] = L[^1] with { end = int64(f.g(1)) }; continue; }
            if (OFMEMBER.match(q) is not { } e) return null; if (L.Count > 0 && L[^1].end < 0) L[^1] = L[^1] with { end = int64(e.g(2)) }; L.Add((e.g(1), int64(e.g(2)), e.g(3), -1));
        }
        return L.Count > 1 ? (m.g(1), L) : null;
    }
    /// <summary>the members of variable v when the text never uses the whole object (a copy, an argument by value), only members and addresses</summary>
    static List<(string type, long off, string dims, long end)>? inner(Src s, string v) {
        List<(string type, long off, string dims, long end)>? L = null; foreach (string h in s.head) if (members(h) is { } q && q.v == v) L = q.L; if (L is null) return null;
        var rx = re.compile($@"(?<![\w.&]){v}\b(?!\.o\d)"); return s.body.Any(l => rx.search(l) is not null) ? null : L;
    }
    /// <summary>the opposite step: one object becomes two (its members from `at` on are a new one) or as many as it has members (at = -1); a part with one member is a plain variable.  The compiler never cuts a symbol whose address is known,
    /// so the text decides here: loose variables get their own places and order (StackPack::colorElemental 10052ec0), and constants stored side by side are joined (PpSsaBlockSIMD 1007e0e0) within one symbol only</summary>
    static Alt cutup(string v, long at) => s => {
        int h = s.head.ToList().FindIndex(x => members(x) is { } q && q.v == v), d = s.decl.ToList().FindIndex(x => x.EndsWith($"U_{v} {v};")); if (h < 0 || d < 0) return null; var L = members(s.head[h])!.Value.L; string deco = ((string)s.decl[d]).Replace($"U_{v} {v};", "");
        var K = at < 0 ? L.Select(x => new List<(string type, long off, string dims, long end)> { x }).ToList() : new() { L.Where(x => x.off < at).ToList(), L.Where(x => x.off >= at).ToList() }; if (K.Any(k => k.Count == 0)) return null;
        var o = s.copy(); o.head = s.head.Copy(); o.head.RemoveAt(h); o.decl.RemoveAt(d); var to = new Dictionary<string, string>(); long all = -1, home = 0; foreach (var (n, off, size) in places(s)) if (n == v) (home, all) = (off, size); var F = new List<string>();
        for (int i = 0; i < K.Count; i++) {
            var k = K[i]; string g = i == 0 ? v : o.@new(); long b = k[0].off, cur = b; string T = ""; foreach (var x in k) { if (x.off > cur) T += $" char p{cur - b}[{x.off - cur}];"; T += $" {x.type} o{x.off - b}{x.dims};"; to[$"o{x.off}"] = k.Count == 1 ? g : $"{g}.o{x.off - b}"; if (x.end >= 0) cur = x.end; }
            if (k.Count > 1) o.head.Insert(h++, $"struct U_{g} {{{T} }};"); o.decl.Insert(d++, k.Count > 1 ? $"{deco}U_{g} {g};" : $"{deco}{k[0].type} {g}{k[0].dims};"); long end = k[^1].end < 0 ? all : k[^1].end; if (all >= 0 && end > b) F.Add($"{g}:{home + b}:{end - b}");
        }
        for (int i = 0; i < o.head.Count; i++) if (o.head[i].StartsWith("// frame ")) o.head[i] = "// frame " + string.Join(" ", o.head[i][9..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Split(':')[0] != v).Concat(F));
        var rx = re.compile($@"(?<![\w.]){v}\.(o\d+)\b"); o.body = new(s.body.Select(l => rx.sub(m => to.TryGetValue(m.g(1), out var t) ? t : m.g(0), l))); return o;
    };
    static Alt unwrapped(string v) => s => {
        int d = s.decl.ToList().FindIndex(x => SINGLE.match(x) is { } m && m.g(2) == v); if (d < 0) return null; var o = s.copy(); o.decl[d] = $"{SINGLE.match(s.decl[d])!.g(1)} {v};"; var rx = re.compile($@"\b{v}\.o\b"); o.body = new(s.body.Select(l => rx.sub(v, l))); return o;
    };
    static Alt together(List<string> V) => s => {
        var P = places(s).Where(p => V.Contains(p.v)).ToList(); if (P.Count != V.Count) return null; var o = s.copy(); string g = o.@new(), F = ""; long at = P[0].off, cur = at; bool wide = false; var to = new Dictionary<string, string>(); int first = -1;
        foreach (var (v, off, size) in P) {
            int d = o.decl.ToList().FindIndex(x => DECL1.match(x) is { } q && q.g(3) == v); if (d < 0 || off < cur) return null; var m = DECL1.match(o.decl[d])!; if (m.g(1).Contains("16") || m.g(2).StartsWith("__m128")) wide = true;
            if (off > cur) F += $" char p{cur - at}[{off - cur}];"; if (m.g(2) == "U_" + v && inner(s, v) is { } I) {      // an object of this kind: its members, not a struct in a struct, so that every border stays one the opposite step can cut at
                long c = off; foreach (var x in I) { if (off + x.off > c) F += $" char p{c - at}[{off + x.off - c}];"; F += $" {x.type} o{off - at + x.off}{x.dims};"; to[$"{v}.o{x.off}"] = $"{g}.o{off - at + x.off}"; c = off + (x.end < 0 ? size : x.end); }
            } else F += $" {m.g(2)} o{off - at}{m.g(4)};";
            cur = off + size; to[v] = $"{g}.o{off - at}"; if (first < 0) first = d; o.decl.RemoveAt(d); if (d < first) first--;
        }
        var H = s.head.Copy(); int ins = (int)H.Count - 1; while (ins > 0 && !(H[ins - 1].StartsWith("typedef") || H[ins - 1].StartsWith("struct ") || H[ins - 1].StartsWith("union ") || H[ins - 1].StartsWith("template"))) ins--; H.Insert(ins, $"struct U_{g} {{{F} }};");
        for (int i = 0; i < H.Count; i++) if (H[i].StartsWith("// frame ")) H[i] = "// frame " + string.Join(" ", H[i][9..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !V.Contains(w.Split(':')[0])).Append($"{g}:{at}:{cur - at}")); o.head = H;
        o.decl.Insert(Math.Min(first, (int)o.decl.Count), (wide ? "__declspec(align(16)) " : "") + $"U_{g} {g};"); var rx = re.compile($@"(?<![\w.])({string.Join("|", V)})(\.o\d+)?\b"); o.body = new(s.body.Select(l => rx.sub(m => to.TryGetValue(m.g(0), out var t) ? t : to[m.g(1)] + (m.g(2) ?? ""), l))); return o;
    };
}
