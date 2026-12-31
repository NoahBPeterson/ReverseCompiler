/// <summary>rctriple: objects of floats that the source copies or negates as a whole.
///
/// `V3 p = *q;` is one row 0x525 up to Lower (LoMBAssign 10045f80, called for every struct copy that is not truly small), so the optimizer never sees the loads: they keep their place, no other read of the same place shares them,
/// and each goes through a value of its own (CgiUnrollBlockIntrin 10151a10) before it reaches the member.  Three member copies are three loads the optimizer moves, shares and folds.  Seen in the list in front of the allocator (NColor 10066390).
/// The pieces move as reals only when one side is a local object with a real part of their size (CgiFloatCopyCandidate 101518b0), else as whole numbers (rcwhole): so a run of float copies at neighbouring places tells of a local object.
/// 8 bytes and less are one move (LoTrulySmallMB 10046470); up to 0x80 bytes the copy is cut here, a longer one becomes a loop (CgiMemcpy 10152e80).</summary>
public static partial class rctriple {
    static readonly Rx SETS = re.compile(@"^(\*\(f4\*\).+?|v\d+(?:\.\w+)*|DAT_[0-9a-f]+) = (?!=)(.+);$"), OBJ = re.compile(@"^\(s8\)&(v\d+)$"), LOCALF = re.compile(@"^v\d+$");
    /// <summary>the lines, the text of the address read and written ("" : a new object), the loose floats that become its members, the number of floats, what the members are set to where they are not copied</summary>
    public sealed record CopyN(string kind, int[] at, string from, string to, string[]? v, string[]? e, string key) { public int n => at.Length; }

    static string address(string b, long k) => b == "DAT" ? $"&DAT_{k:x}" : b.StartsWith('@') ? k == 0 ? $"&{b[1..]}" : $"((s8)&{b[1..]} + {k}i64)" : k == 0 ? $"({b})" : $"({b} + {k}i64)";

    sealed class Floats {
        public HashSet<string> loose, taken = new(); readonly rcread.Src s; readonly Dictionary<(string, long), bool> had = new();
        public Floats(rcread.Src s) { this.s = s; loose = s.decl.Where(x => x.StartsWith("f4 ") && x.EndsWith(";")).Select(x => x.Cut(3, -1)).ToHashSet(); foreach (string x in s.body) foreach (var m in re.finditer(@"&(v\d+)\b", x)) taken.Add(m.g(1)); loose.ExceptWith(taken); }
        bool real(string v, long k) => had.TryGetValue((v, k), out bool b) ? b : had[(v, k)] = s.decl.Any(d => re.search($@"^F\d+ {v};", d) is not null) || s.head.Concat(s.decl).Any(x => re.search($@"\bU_{v} \{{.*\bf4 o{k}\b", x) is not null);
        /// <summary>(base, offset) of a float in memory or in a frame object ("@v")</summary>
        public (string b, long k)? place(string e) {
            if (rcwhole.FIELD.match(e) is { } f) { if (on(f[3])) return f.g(3) == "5" && f.g(4) == "4" ? ("@" + f.g(1), int64(f.g(2))) : null; return real(f.g(1), int64(f.g(5))) ? ("@" + f.g(1), int64(f.g(5))) : null; }
            if (!e.StartsWith("*(f4*)") && !e.StartsWith("DAT_1")) return null;
            if (parts(e, new()) is not ("#", var P) || P.Count != 1) return null;
            return OBJ.match(P[0].b) is { } m ? ("@" + m.g(1), P[0].k) : (P[0].b, P[0].k);
        }
    }

    /// <summary>how a run of n neighbouring floats may be parted into objects</summary>
    static IEnumerable<int> sizes(int n) { if (n is >= 3 and <= 32) yield return n; if (n > 3 && n % 3 == 0) yield return 3; if (n > 4 && n % 4 == 0) yield return 4; if (n > 3 && n % 3 != 0) yield return 3; }

    /// <summary>runs of float copies or stores at neighbouring places in one straight piece.  kind "load": from memory into a local object or loose floats, "store": from a local object, "set": calculated values stored in memory, "made": calculated values set in a local object</summary>
    public static List<CopyN> copies(rcread.Src s) {
        var R = new List<CopyN>(); var F = new Floats(s); var B = s.body; rcmem.Ctx? ctx = null; const int NEAR = 40;
        bool free(int[] at, int to) { ctx ??= new rcmem.Ctx(s.head, B, s.decl) { wide = (v, o) => rcwhole.member(s, v, o) }; foreach (int i in at) for (int o = Math.Min(i, to) + 1; o < Math.Max(i, to); o++) if (!at.Contains(o) && rcmem.clash(B[i], B[o], ctx)) return false; return true; }
        for (int i = 0; i < B.Count;) {
            if (edge(B[i])) { i++; continue; }
            int j = i; while (j < B.Count && !edge(B[j])) j++;
            var L = new List<(int at, string to, (string b, long k)? d, string e, (string b, long k)? q)>();
            for (int n = i; n < j; n++) if (SETS.match(B[n]) is { } m) { var d = F.place(m.g(1)); if (d is null && !F.loose.Contains(m.g(1))) continue; L.Add((n, m.g(1), d, m.g(2), F.place(m.g(2)))); }
            void run<K>(IEnumerable<(int at, string to, (string b, long k)? d, string e, (string b, long k)? q)> X, Func<(int at, string to, (string b, long k)? d, string e, (string b, long k)? q), (K, long)> by, Action<List<(int at, string to, (string b, long k)? d, string e, (string b, long k)? q)>> f) where K : notnull {
                foreach (var g in X.GroupBy(x => by(x).Item1)) {
                    var S = g.OrderBy(x => by(x).Item2).ThenBy(x => x.at).ToList(); var c = new List<(int at, string to, (string b, long k)? d, string e, (string b, long k)? q)>();
                    void end() { foreach (int n in sizes(c.Count)) for (int z = 0; z + n <= c.Count; z += n) f(c.GetRange(z, n)); c = []; }
                    foreach (var x in S) { if (c.Count > 0 && by(x).Item2 == by(c[^1]).Item2) continue; if (c.Count > 0 && (by(x).Item2 != by(c[^1]).Item2 + 4 || Math.Abs(x.at - c[^1].at) > NEAR)) end(); c.Add(x); }
                    end();
                }
            }
            void add(string kind, List<(int at, string to, (string b, long k)? d, string e, (string b, long k)? q)> c, bool first) {
                int[] at = c.Select(x => x.at).ToArray(); var (a, b) = first ? (at.Min(), at.Max()) : (at.Max(), at.Min()); if (!free(at, a) && !free(at, b)) return;
                string from = c[0].q is { } q && kind is "load" or "store" ? address(c[0].q!.Value.b, c[0].q!.Value.k) : "", to = c[0].d is { } d ? address(d.b, d.k) : ""; string[]? v = null, e = null;
                if (kind == "load" && to == "") { v = c.Select(x => x.to).ToArray(); if (v.Distinct().Count() != v.Length) return; }
                if (kind is "set" or "made") { e = c.Select(x => x.e).ToArray(); if (e.All(F.loose.Contains) && e.Distinct().Count() == e.Length) (v, e) = (e, null); }
                R.Add(new(kind, at, from, to, v, e, $"{kind} {c.Count} {(to == "" ? c[0].to : to).Cut(0, 40)} <- {(from == "" ? c[0].e : from).Cut(0, 40)}"));
            }
            run(L.Where(x => x.q is { } q && !q.b.StartsWith('@') && (x.d is null || x.d.Value.b.StartsWith('@'))), x => ((x.q!.Value.b, x.d?.b, x.d is { } d ? d.k - x.q.Value.k : 0), x.q.Value.k), c => add("load", c, true));
            run(L.Where(x => x.q is { } q && q.b.StartsWith('@') && x.d is not null), x => ((x.q!.Value.b, x.d!.Value.b, x.d.Value.k - x.q.Value.k), x.d.Value.k), c => add("store", c, false));
            run(L.Where(x => x.d is { } d && !d.b.StartsWith('@') && !(x.q is { } q && q.b.StartsWith('@'))), x => (x.d!.Value.b, x.d.Value.k), c => add("set", c, false));
            run(L.Where(x => x.d is { } d && d.b.StartsWith('@') && x.q is null), x => (x.d!.Value.b, x.d.Value.k), c => add("made", c, false));
            i = j;
        }
        return R;
    }

    /// <summary>the text with this copy made as a whole; loose floats become members of one object everywhere</summary>
    public static rcread.Src wholly(rcread.Src s, CopyN c) {
        var o = s.copy(); var N = new Dictionary<string, string>(); string T = "F" + c.n, w = "", z; var put = new Dictionary<int, string>(); int first = c.at.Min(), last = c.at.Max();
        if (c.v is not null || c.e is not null) { w = o.@new(); o.decl.Add($"{T} {w};"); }
        if (c.v is { } v) for (int k = 0; k < v.Length; k++) N[v[k]] = $"{w}.o{4 * k}";
        if (c.e is { } e) for (int k = 0; k < e.Length; k++) put[c.at[k]] = $"{w}.o{4 * k} = {e[k]};";
        if (c.kind is "load" or "store") z = $"{(c.to == "" ? w : $"*({T}*){c.to}")} = *({T}*){c.from};"; else z = $"*({T}*){c.to} = {w};";
        int at = c.kind == "load" ? first : last; var B = new Lst<string>(); var gone = c.at.ToHashSet(); string ren(string x) => N.Count == 0 ? x : Ren.Replace(x, N);
        for (int n = 0; n < s.body.Count; n++) { if (put.TryGetValue(n, out var x)) B.Add(ren(x)); if (n == at) B.Add(ren(z)); if (!gone.Contains(n)) B.Add(ren(s.body[n])); }
        o.body = B; o.decl = new(o.decl.Where(d => !(d.StartsWith("f4 ") && N.ContainsKey(d.Cut(3, -1))))); typed(o); return o;
    }
    static class Ren { static readonly System.Text.RegularExpressions.Regex V = new(@"(?<![\w.])v\d+\b(?!\.)"); public static string Replace(string x, Dictionary<string, string> N) => V.Replace(x, m => N.TryGetValue(m.Value, out var w) ? w : m.Value); }
    static readonly Rx USED = re.compile(@"\bF(\d+)\b(?:\*\)| v\d)");
    static void typed(rcread.Src o) {
        var h = o.head.Copy(); foreach (int n in o.body.Concat(o.decl).SelectMany(x => USED.finditer(x)).Select(m => (int)int64(m.g(1))).Distinct().Order()) { string d = $"struct F{n} {{ f4 {string.Join(", ", Enumerable.Range(0, n).Select(k => "o" + 4 * k))}; }};"; if (!h.Contains(d)) h.Insert(h.Count - 1, d); }
        o.head = h;
    }
    /// <summary>is a place this copy reads also read by another statement?  Two reads of one place with nothing written between them are one value for the optimizer (GoptOptimizeBlock 1005a0d0, second sweep), unless one of them stands inside a whole copy</summary>
    static bool again(rcread.Src s, CopyN c) {
        var P = new HashSet<(string, long)>(); foreach (int i in c.at) { string x = s.body[i]; foreach (var l in parts(x[(x.IndexOf(" = ") + 3)..], new()).L) P.Add((l.b, l.k)); }
        for (int i = 0; i < s.body.Count; i++) { if (c.at.Contains(i)) continue; string x = s.body[i]; int e = x.IndexOf(" = "); foreach (var l in parts(x.StartsWith("*(f4*)") && e > 0 ? x[(e + 3)..] : x, new()).L) if (P.Contains((l.b, l.k))) return true; }
        return false;
    }
    /// <summary>every copy of these kinds, the longest parting first that is a multiple of three or four floats</summary>
    public static rcread.Src? every(rcread.Src s, string kinds, bool twice = false) {
        bool any = false; foreach (string kind in kinds.Split(' ')) for (int r = 0; r < 60; r++) { var c = copies(s).Where(c => c.kind == kind && (!twice || again(s, c))).OrderBy(c => c.n == 3 ? 0 : c.n == 4 ? 1 : 2).ThenBy(c => c.at.Min()).FirstOrDefault(); if (c is null) break; s = wholly(s, c); any = true; }
        return any ? s : null;
    }

    /// <summary>`- -v.o0`, `- -v.o4`, `- -v.o8` in one statement: two objects, each the negated other one.  OptPeeps 100aca70 folds a double negation inside one tree; the bytes still have both, so a value stood between them that
    /// GoptSingleUseCopyProp 1010c770 could not put into its reader: a member of an object whose next member is set before the first is read ("set in part")</summary>
    // probe: 0x14091ca40 (91 rows folded, 48 and less with two objects and a whole copy)
    public static rcread.Src? negated(rcread.Src s) {
        var o = s.copy(); bool any = false; var B = new Lst<string>();
        foreach (string x in s.body) {
            string y = x; foreach (var m in re.finditer(@"- -(v\d+)\.o(\d+)\b", x)) {
                string v = m.g(1); long k = int64(m.g(2)); if (!y.Contains($"- -{v}.o{k + 4}") || !y.Contains($"- -{v}.o{k + 8}") || !y.Contains($"- -{v}.o{k}") || x.StartsWith("while") || x.StartsWith("}") || x.StartsWith("for")) continue;
                string a = o.@new(); o.decl.Add($"F3 {a};"); string b = o.@new(); o.decl.Add($"F3 {b};"); any = true;
                for (int q = 0; q < 12; q += 4) B.Add($"{a}.o{q} = -{v}.o{k + q};"); for (int q = 0; q < 12; q += 4) B.Add($"{b}.o{q} = -{a}.o{q};");
                for (int q = 0; q < 12; q += 4) y = re.sub($@"- -{v}\.o{k + q}\b", $"{b}.o{q}", y);
            }
            B.Add(y);
        }
        if (!any) return null; o.body = B; typed(o); return o;
    }

    /// <summary>steps of the search, kind "vec"</summary>
    public static Lst<(string, string, Func<rcread.Src, rcread.Src?>)> alternatives(rcread.Src s) {
        var M = opsteps(s); if (s.head.Any(h => h.StartsWith("struct V3 {"))) return M; var C = copies(s); bool neg = s.body.Any(x => x.Contains("- -v")); var K = C.Select(c => c.kind).ToHashSet();
        if (K.Contains("load")) { M.Add(("vec", "vec all loads", t => { var u = negated(t); return every(u ?? t, "load") ?? u; })); if (K.Count > 1) M.Add(("vec", "vec all loads and stores", t => { var u = negated(t); return every(u ?? t, "load store set") ?? u; })); }
        if (C.Any(c => c.kind == "load" && again(s, c))) M.Add(("vec", "vec loads read twice", t => { var u = negated(t); return every(u ?? t, "load", true) ?? u; }));
        if (neg) M.Add(("vec", "vec negated", negated));
        foreach (string how in new[] { "m", "b", "mc", "bc" }) {   // values calculated alike from neighbouring places as members of one object, alone and with the copies
            rcread.Src? alike(rcread.Src t) { var u = objects(t, how); return u.text() == t.text() ? null : u; }
            if (alike(s) is null) continue; M.Add(("vec", "vec alike " + how, alike)); M.Add(("vec", $"vec alike {how}, loads", t => alike(t) is { } u ? every(u, "load") : null)); M.Add(("vec", $"vec loads, alike {how}", t => every(t, "load") is { } u ? alike(u) : null));
        } foreach (string k in K) if (k != "load") M.Add(("vec", $"vec all {k}s", t => every(t, k)));
        foreach (var c in C) M.Add(("vec", "vec " + c.key, t => copies(t).FirstOrDefault(q => q.key == c.key) is { } q0 ? wholly(t, q0) : null));
        return M;
    }
}
