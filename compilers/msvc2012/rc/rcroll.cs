/// <summary>rcroll: the way back through complete unrolling.  LurDetermineDoUnrollAmount 10086ac0 asks LurCompletelyUnroll 101a0370 first: a loop whose count is known and at most 10, with at most 44 operations and 4 blocks, becomes
/// straight code (LurCompletelyUnrollLoop 10172e90): the body stands there once for each pass, the counter replaced by its number (LurRenameIvs), so every place moves by the same distance from copy to copy.
/// Backwards: neighbouring groups of statements that are the same but for places and numbers that grow by a constant are one body again.
/// Not made by a loop: a plain fill or copy of elements below 8 bytes (LoptBlockMoveInit makes a block operation of it before that)</summary>
public static class rcroll {
    /// <summary>a piece of a statement: raw text; kind 0 plain, 1 address (name, offset), 2 number, 3 variable of the program, 4 member of a local object</summary>
    sealed record Tok(string raw, int kind, string name, long val, string tail);
    static readonly Rx TOK = re.compile(@"\(\(s8\)(&?\w+) \+ (-?\d+)i64\)|\(s8\)(&?\w+) \+ (-?\d+)i64(?!\w)|\(s8\)(&?(?:v\d+|a\d+|DAT_1[0-9a-f]{8}))(?![\w.\[(])|\bDAT_(1[0-9a-f]{8})\b|\b(v\d+)\.o(\d+)\b(?!\.)|(?<![\w.])(-?\d+)(ui64|i64|u|)(?![\w.])|\w+(?:\.\w+)*|\s+|.");
    static readonly Rx STORE = re.compile(@"^\*\(\w+\*\).+ = .+;$"), DEFN = re.compile(@"^(v\d+) = (.+);$"), NAME = re.compile(@"\bv\d+\b");

    static Lst<Tok> tokens(string x, Set<string> arrays) {
        var L = new Lst<Tok>();
        foreach (var m in TOK.finditer(x)) {
            string r = m.g(0);
            string? a = m[1] is { Length: > 0 } a1 ? a1 : m[3] is { Length: > 0 } a3 ? a3 : m[5] is { Length: > 0 } a5 ? a5 : null;
            if (a is not null) {
                long k = m[1] is { Length: > 0 } ? int64(m.g(2)) : m[3] is { Length: > 0 } ? int64(m.g(4)) : 0;
                if (a.StartsWith("&DAT_") || a.StartsWith("DAT_") && arrays.Has(a)) L.Add(new(r, 1, a[0] == '&' ? "&DAT" : "DAT", int64(a[(a.IndexOf('_') + 1)..], 16) + k, a));
                else L.Add(new(r, 1, a, k, a));
            }
            else if (m[6] is { Length: > 0 } d) L.Add(arrays.Has("DAT_" + d) ? new(r, 0, "", 0, "") : new(r, 3, "DAT", int64(d, 16), d));
            else if (m[7] is { Length: > 0 } o) L.Add(new(r, 4, o, int64(m.g(8)), ""));
            else if (m[9] is { Length: > 0 } n && long.TryParse(n, out _)) L.Add(new(r, 2, m[10] ?? "", int64(n), ""));
            else L.Add(new(r, 0, "", 0, ""));
        }
        return L;
    }

    /// <summary>a statement of a list: a line, or a line with its block and what belongs to it</summary>
    sealed class Unit { public int a, b; public string? temp; public string? rhs; public bool bar; public List<int> pulled = []; }

    /// <summary>one place of the expanded text of a cluster: the token and where it stands (line, number in the line)</summary>
    readonly record struct Spot(Tok t, int line, int at);

    public static string WHY = env("RC_rollwhy") ?? "";

    /// <summary>only: the number of the one run that is wanted (-1: collect them all in `found`, null: the best ones, until nothing is left)</summary>
    sealed class Work(rcread.Src s, Set<string> arrays, Dict<string, string> globals, int? only = null) {
        public readonly List<string> found = [];
        public readonly Lst<string> B = s.body.Copy(); public readonly Lst<string> decl = s.decl.Copy(); public int rolled; int fresh = 0;
        public readonly rcread.Src src = s;
        Dictionary<int, Lst<Tok>> K = [];
        Lst<Tok> tk(int i) { if (!K.TryGetValue(i, out var t)) K[i] = t = tokens(B[i], arrays); return t; }

        List<Unit> units(int a, int b) {
            var U = new List<Unit>();
            for (int i = a; i < b;) {
                string x = B[i]; int j = i + 1;
                if (x.EndsWith("{")) { int d = 1; while (j < b && d > 0) { if (B[j].StartsWith("}")) d--; if (B[j].EndsWith("{")) d++; j++; } }
                var u = new Unit { a = i, b = j, bar = x.EndsWith(":") || x.StartsWith("goto ") || x.StartsWith("return") || x == "break;" || x == "continue;" || x.StartsWith("}") };
                U.Add(u); i = j;
            }
            return U;
        }

        /// <summary>every list of statements, the inner ones first; true: something was rolled up (then all begins again)</summary>
        public bool list(int a, int b) {
            for (int i = a; i < b; i++) if (B[i].EndsWith("{")) { int d = 1, j = i + 1; while (j < b) { if (B[j].StartsWith("}")) d--; if (d == 0) break; if (B[j].EndsWith("{")) d++; j++; } if (list(i + 1, j)) return true; i = j - 1; }
            return here(a, b);
        }

        bool here(int a, int b) {
            var U = units(a, b); if (U.Count < 4) return false;
            // variables with one definition whose readers all stand in this list: they belong to the statement that reads them first
            var count = new Dictionary<string, int>(); foreach (string x in B) if (DEFN.match(x) is { } m) count[m.g(1)] = count.GetValueOrDefault(m.g(1)) + 1;
            var addr = new HashSet<string>(); foreach (string x in B) foreach (var m in re.finditer(@"&(v\d+)\b|\b(v\d+)\.", x)) addr.Add(m[1] is { Length: > 0 } q ? q : m.g(2));
            var uses = new Dictionary<string, List<int>>(); for (int i = 0; i < B.Count; i++) foreach (var m in NAME.finditer(B[i])) if (!(DEFN.match(B[i]) is { } d && m.start() == 0)) { if (!uses.TryGetValue(m.g(0), out var l)) uses[m.g(0)] = l = []; if (l.Count == 0 || l[^1] != i) l.Add(i); }
            var def = new Dictionary<string, int>();
            for (int i = 0; i < U.Count; i++) {
                var u = U[i]; if (u.b != u.a + 1 || DEFN.match(B[u.a]) is not { } m) continue; string v = m.g(1);
                if (count[v] != 1 || addr.Contains(v) || !uses.TryGetValue(v, out var W) || W.Any(w => w <= u.a || w >= b) || m.g(2).Contains("FUN_") || m.g(2).Contains(")->v") || m.g(2).Contains("_Interlocked")) continue;
                u.temp = v; def[v] = i;
            }
            var roots = new List<int>(); var owned = new HashSet<int>();
            for (int i = 0; i < U.Count; i++) {
                var u = U[i]; if (u.temp is not null) continue; roots.Add(i); var todo = new Stack<int>(); todo.Push(i);
                while (todo.Count > 0) { int q = todo.Pop(); for (int l = U[q].a; l < U[q].b; l++) foreach (var m in NAME.finditer(B[l])) if (def.TryGetValue(m.g(0), out int p) && p != q && p < i && owned.Add(p)) { u.pulled.Add(p); todo.Push(p); } }
                u.pulled.Sort();
            }
            if (roots.Count < 3) return false;
            var E = new Dictionary<int, List<Spot>>();
            List<Spot> expand(int r) {
                if (E.TryGetValue(r, out var e)) return e; e = []; int budget = 4000;
                void line(int l, int from, int depth, int to = -1) {
                    var T = tk(l);
                    for (int i = from; i < (to < 0 ? T.Count : to); i++) {
                        var t = T[i]; string v = t.kind == 1 ? t.name : t.raw;
                        if ((t.kind is 0 or 1) && def.TryGetValue(v, out int p) && depth < 12 && --budget > 0) {
                            e.Add(new(new(t.kind == 1 ? "@(" : "(", 0, "", 0, ""), l, -1)); int q = 0; var P = tk(U[p].a); while (P[q].raw != "=") q++; line(U[p].a, q + 1, depth + 1, P.Count - 1); if (t.kind == 1) e.Add(new(new(")", 2, "@", t.val, ""), l, i));
                            continue;
                        }
                        e.Add(new(t, l, i));
                    }
                }
                for (int l = U[r].a; l < U[r].b; l++) { line(l, 0, 0); e.Add(new(new("\n", 0, "", 0, ""), l, -1)); }
                return E[r] = e;
            }
            // the distance of every place between two clusters, null: not the same
            long[]? apart(int r, int q) {
                var (x, y) = (expand(r), expand(q)); if (x.Count != y.Count) return null; var D = new long[x.Count];
                for (int i = 0; i < x.Count; i++) {
                    var (s1, s2) = (x[i].t, y[i].t); if (s1.kind != s2.kind) return null;
                    if (s1.kind == 0) { if (s1.raw != s2.raw) return null; } else { if (s1.name != s2.name) return null; D[i] = s2.val - s1.val; }
                }
                return D;
            }
            var C = new List<(List<int[]> copies, long score, bool plain)>(); var seen = new HashSet<string>();
            void add(List<int[]> G, bool plain) {
                int lines = G[0].Sum(i => U[roots[i]].b - U[roots[i]].a + U[roots[i]].pulled.Count); if (G.Count == 2 && lines < 3) return;
                if (seen.Add(string.Join(";", G.Select(c => string.Join(",", c.Order()))))) C.Add((G, (long)lines * (G.Count - 1), plain));
            }
            var runs = new List<(int s, int g, int k)>();
            for (int s0 = 0; s0 < roots.Count; s0++) {
                if (U[roots[s0]].bar) continue;
                for (int g = 1; g <= 24 && s0 + 2 * g <= roots.Count; g++) {
                    if (Enumerable.Range(s0, g).Any(i => U[roots[i]].bar)) break;
                    if (runs.Any(c => c.g == g && c.s <= s0 && c.s + c.g * c.k > s0 + g)) continue;
                    var D = new List<long[]>(); bool ok = true, moved = false;
                    for (int i = 0; i < g && ok; i++) { var d = apart(roots[s0 + i], roots[s0 + g + i]); if (d is null) ok = false; else { D.Add(d); moved |= d.Any(z => z != 0); } }
                    if (!ok || !moved) continue;
                    int k = 2;
                    while (k < 11 && s0 + (k + 1) * g <= roots.Count) {
                        bool same = true;
                        for (int i = 0; i < g && same; i++) { var d = apart(roots[s0 + (k - 1) * g + i], roots[s0 + k * g + i]); if (d is null || !d.SequenceEqual(D[i])) same = false; }
                        if (!same) break; k++;
                    }
                    if (k > 10) continue; runs.Add((s0, g, k));
                    add([.. Enumerable.Range(0, k).Select(q => Enumerable.Range(s0 + q * g, g).ToArray())], g == 1 && plain(expand(roots[s0])));
                }
            }
            // stores in a row that the scheduler mixed: the copies are found by their distance alone
            for (int from = 0; from < roots.Count;) {
                bool free(int i) => U[roots[i]] is { bar: false } u && u.b == u.a + 1 && STORE.match(B[u.a]) is not null && !B[u.a].Contains("FUN_") && !B[u.a].Contains(")->v");
                if (!free(from)) { from++; continue; } int to = from; while (to < roots.Count && free(to)) to++;
                if (to - from is >= 4 and <= 80) {
                    var next = new Dictionary<long, Dictionary<int, (int q, long[] d)>>();
                    for (int x = from; x < to; x++) for (int y = from; y < to; y++) if (x != y && apart(roots[x], roots[y]) is { } d && d.FirstOrDefault(z => z != 0) is > 0 and var z0) { if (!next.TryGetValue(z0, out var M)) next[z0] = M = []; M.TryAdd(x, (y, d)); }
                    foreach (var (_, M) in next.OrderBy(m => m.Key)) {
                        var behind = M.Values.Select(v => v.q).ToHashSet(); var chains = new List<List<int>>();
                        foreach (int h in M.Keys.Where(x => !behind.Contains(x)).Order()) { var c = new List<int> { h }; long[]? d0 = null; while (M.TryGetValue(c[^1], out var v) && (d0 is null || v.d.SequenceEqual(d0)) && c.Count < 12) { d0 = v.d; c.Add(v.q); } chains.Add(c); }
                        foreach (int k in chains.Select(c => c.Count).Where(c => c is >= 2 and <= 10).Distinct()) {
                            var H = chains.Where(c => c.Count >= k).ToList(); if (H.Count < 2) continue; add([.. Enumerable.Range(0, k).Select(q => H.Select(c => c[q]).ToArray())], false);
                        }
                    }
                }
                from = to;
            }
            var L = C.OrderByDescending(c => c.score).ToList(); if (L.Count == 0) return false;
            if (only is int want) {
                foreach (var c in L.Take(16)) {
                    // the order inside the body: of the first copy, and of the first copy that has another one
                    var orders = new List<string>(); for (int q = 0; q < c.copies.Count; q++) {
                        string o = order(U, roots, c.copies[q]); if (orders.Contains(o) || orders.Count > 2) continue; orders.Add(o);
                        if (found.Count == want) { found.Add(""); return write(U, roots, c.copies, q, a, b, expand, apart); }
                        found.Add($"roll {c.copies.Count} x {c.copies[0].Length} pass {q}: {B[U[roots[c.copies[0][0]]].a].Cut(0, 60)}");
                    }
                }
                return false;
            }
            foreach (var c in L) if (!c.plain && write(U, roots, c.copies, 0, a, b, expand, apart)) return true;
            return false;
        }

        /// <summary>the order of the statements of a copy, by their numbers in the copy</summary>
        static string order(List<Unit> U, List<int> roots, int[] c) {
            var at = new List<(int unit, string name)>(); for (int i = 0; i < c.Length; i++) { at.Add((roots[c[i]], $"{i}")); int n = 0; foreach (int p in U[roots[c[i]]].pulled) at.Add((p, $"{i}.{n++}")); }
            return string.Join(" ", at.OrderBy(x => x.unit).Select(x => x.name));
        }

        /// <summary>a fill or a copy of one element below 8 bytes: the compiler makes a block operation of such a loop</summary>
        static bool plain(List<Spot> e) {
            string x = string.Concat(e.Select(q => q.t.kind == 1 ? "@" : q.t.raw == "@(" ? "(" : q.t is { kind: 2, tail: "" } && q.t.raw == ")" ? ")" : q.t.raw)).Trim(); int i = x.IndexOf(" = "); if (x.Contains('\n') || i < 0 || !x.EndsWith(";")) return false;
            var m = re.match(@"^\*\((\w+)\*\)", x); if (m is null) return false; string v = x[(i + 3)..^1]; bool small = m.g(1).EndsWith("1") || m.g(1).EndsWith("2") || m.g(1).EndsWith("4");
            while (true) {
                if (re.match(@"^\((\w+)\)", v) is { } c && SIZES.Contains(c.g(1))) { v = v[(int)c.end()..]; continue; }
                if (v.StartsWith("(") && shut(v, 0) == v.Length - 1) { v = v[1..^1]; continue; }
                break;
            }
            if (re.match(@"^-?[\d.]+\w*(?:e[-+]\d+f?)?$", v) is not null) return small || re.match(@"^0\w*$", v) is not null;
            var l = re.match(@"^\*\(\w+\*\)", v); if (l is null || !small) return false; int k = (int)l.end(); return k < v.Length && (v[k] == '@' && k == v.Length - 1 || v[k] == '(' && shut(v, k) == v.Length - 1);
        }
        static readonly HashSet<string> SIZES = ["s1", "u1", "s2", "u2", "s4", "u4", "s8", "u8", "f4", "f8", "P", "PC"];
        static int shut(string t, int i) { int d = 0; for (; i < t.Length; i++) { if (t[i] == '(') d++; else if (t[i] == ')' && --d == 0) return i; } return -1; }

        bool write(List<Unit> U, List<int> roots, List<int[]> copies, int from, int a, int b, Func<int, List<Spot>> expand, Func<int, int, long[]?> apart) {
            var step = new Dictionary<(int, int), long>(); int N = copies.Count, G = copies[0].Length; var body0 = copies[from];
            for (int i = 0; i < G; i++) { var e = expand(roots[body0[i]]); var d = apart(roots[copies[0][i]], roots[copies[1][i]])!; for (int j = 0; j < e.Count; j++) if (e[j].at >= 0) { var key = (e[j].line, e[j].at); if (step.TryGetValue(key, out long z) && z != d[j]) return false; step[key] = d[j]; } }
            var group = new HashSet<int>(); foreach (int i in body0) { group.Add(roots[i]); foreach (int p in U[roots[i]].pulled) group.Add(p); }
            var all = new HashSet<int>(); foreach (var c0 in copies) foreach (int i in c0) { all.Add(roots[i]); foreach (int p in U[roots[i]].pulled) all.Add(p); }
            // what a later statement reads of the group stays outside
            int first = all.Min(), last = all.Max(); string c = src.@new();
            while (decl.Any(d => word(c).search(d) is not null)) c = "v" + (int64(c.Cut(1)) + 1);
            var body = new Lst<string>();
            foreach (int u in group.Order()) for (int l = U[u].a; l < U[u].b; l++) {
                var T = tk(l); var sb = new System.Text.StringBuilder();
                for (int i = 0; i < T.Count; i++) { long z = step.GetValueOrDefault((l, i)); string? r = z == 0 ? T[i].raw : moved(T[i] with { val = T[i].val - from * z }, z, c); if (r is null) return false; sb.Append(r); }
                body.Add(sb.ToString());
            }
            // an address with one reader left is no variable any more
            for (int l = body.Count - 1; l >= 0; l--) if (DEFN.match(body[l]) is { } m && !m.g(2).Contains("*(") && !m.g(2).Contains("FUN_") && decl.Contains($"P {m.g(1)};")) {
                var rx = word(m.g(1)); int n = 0, w = -1; for (int q = 0; q < body.Count; q++) if (q != l) { int c0 = rx.finditer(body[q]).Count(); n += c0; if (c0 > 0) w = q; }
                if (n != 1 || w < l || Enumerable.Range(0, U.Count).Any(u => !all.Contains(u) && Enumerable.Range(U[u].a, U[u].b - U[u].a).Any(q => rx.search(B[q]) is not null))) continue;
                string e = m.g(2); body[w] = rx.sub(_ => $"({e})", body[w]); body.RemoveAt(l);
            }
            Lst<string> pre = [], post = []; var made = new HashSet<string>(); foreach (int u in all) for (int l = U[u].a; l < U[u].b; l++) if (DEFN.match(B[l]) is { } m) made.Add(m.g(1));
            for (int u = first; u <= last; u++) if (!all.Contains(u)) { bool late = false; for (int l = U[u].a; l < U[u].b; l++) foreach (var m in NAME.finditer(B[l])) if (made.Contains(m.g(0))) late = true; if (U[u].temp is null) late = true; for (int l = U[u].a; l < U[u].b; l++) { (late ? post : pre).Add(B[l]); if (late && DEFN.match(B[l]) is { } m) made.Add(m.g(1)); } }
            var R = B.Cut(0, U[first].a); R.AddRange(pre); R.Add($"for ({c} = 0; {c} < {N}; {c}++) {{"); R.AddRange(body); R.Add("}"); R.AddRange(post); R.AddRange(B.Cut(U[last].b));
            if (WHY != "") print($"  roll: {N} passes of {G} statements ({group.Count} with their values), {body.Count} lines: {body[0].Cut(0, 120)}");
            B.Clear(); B.AddRange(R); K = []; decl.Add($"s4 {c};"); rolled++; fresh++;
            return true;
        }
        static Rx word(string v) => re.compile($@"\b{v}\b");

        string? moved(Tok t, long z, string c) {
            string by = $"(s8){c} * {z}i64";
            switch (t.kind) {
                case 1: { if (t.name is "&DAT" or "DAT") { long k = t.val - int64(t.tail[(t.tail.IndexOf('_') + 1)..], 16); return k != 0 ? $"((s8){t.tail} + {by} + {k}i64)" : $"((s8){t.tail} + {by})"; } return t.val != 0 ? $"((s8){t.name} + {by} + {t.val}i64)" : $"((s8){t.name} + {by})"; }
                case 2: { string f = t.name switch { "i64" => "(s8)", "ui64" => "(u8)", "u" => "(u4)", _ => "" }; string p = z == 1 ? f + c : $"{f}{c} * {z}{t.name}"; return t.val == 0 ? (z == 1 ? p : $"({p})") : $"({p} + {t.val}{t.name})"; }
                case 3: return globals.TryGet("DAT_" + t.tail, out string? T) ? $"*({T}*)((s8)&DAT_{t.tail} + {by})" : null;
                case 4: return null;
            }
            return null;
        }
    }

    static (Set<string>, Dict<string, string>) places(rcread.Src s) {
        var arrays = new Set<string>(); var globals = new Dict<string, string>();
        foreach (string x in s.head) foreach (string y in x.SplitBy("\n")) if (EXTERN.match(y.Strip()) is { } m) { if (m[3] is { Length: > 0 }) arrays.Add(m.g(2)); else globals[m.g(2)] = m.g(1); }
        return (arrays, globals);
    }

    /// <summary>[(kind, name, function)]: each run on its own</summary>
    public static Lst<(string, string, Alt)> alternatives(rcread.Src s) {
        var M = new Lst<(string, string, Alt)>(); var (A, G) = places(s); var w = new Work(s, A, G, -1); w.list(0, w.B.Count);
        foreach (string name in w.found.Distinct()) { string n = name; M.Add(("roll", n, t => {
            var (a, g) = places(t); var q = new Work(t, a, g, -1); q.list(0, q.B.Count); int i = q.found.IndexOf(n); if (i < 0) return null;
            var x = new Work(t, a, g, i); if (!x.list(0, x.B.Count) || x.rolled == 0) return null; var o = t.copy(); o.body = x.B; o.decl = x.decl; return o; })); }
        return M;
    }

    static readonly Rx EXTERN = re.compile(@"^extern (?:""C"" )?(?:const )?(\w+) (DAT_1[0-9a-f]{8})(\[[^\]]*\])?;$");

    /// <summary>the text with every such run of statements as a loop, or the text itself</summary>
    public static rcread.Src loops(rcread.Src s) {
        var (arrays, globals) = places(s);
        var w = new Work(s, arrays, globals);
        for (int i = 0; i < 12 && w.list(0, w.B.Count); i++) { }
        if (w.rolled == 0) return s;
        var o = s.copy(); o.body = w.B; o.decl = w.decl; return o;
    }
}
