/// <summary>rctriple, operators: calculations that run alike in x, y and z become operators of one small class again.
///
/// The way back through the inliner (InlineCallees, module 04) for `V3 d = a - b; p += q * s; if (a * b > 0)`: the inlined operator evaluates the arguments of the constructor from the last to the first into values without a name
/// and sets the members from the first to the last; its parameters and its result are objects of their own.  A text with loose floats gives the allocator other candidates in another order (GrgIdentifyCandidates 100de7e0, NColPrioritizeCandidates 10184d70).
/// The class itself is the program's own and leaves no trace but the order: a few usual ones are tried (`style`).</summary>
// trial by hand: 0x1408fc490, 147 rows with loose floats, 40 with operators and the frame right
public static partial class rctriple {
    /// <summary>an expression: op '#' one operand, 'n' negation, + - * /, 'o' anything else; the text it covers</summary>
    sealed class X { public char op; public X? a, b; public List<X>? c; public string t = ""; public int s, e; }

    static readonly Rx CASTTO = re.compile(@"^(?:const |volatile |unsigned |signed |long |struct )*\w+(?: ?\*| volatile| const)*$"), NUM = re.compile(@"^(?:0x[0-9a-fA-F]+|\d+\.?\d*(?:e[+-]?\d+)?)(?:ui64|i64|u|f)?"), TYPES3 = re.compile(@"^(?:const |volatile |unsigned |signed |long |struct )*(?:[suf]\d|P|PC|PR|PCR|PF|void|char|int|short|float|double|long|size_t|__int64|__m128[id]?|[A-Z]\w*)(?: ?\*| volatile)*$");

    /// <summary>parser of one printed expression</summary>
    sealed class Parser(string x) {
        int i; static int prec(string o) => o switch { "," => 0, "=" or "?" or ":" => 1, "||" => 2, "&&" => 3, "|" => 4, "^" => 5, "&" => 6, "==" or "!=" => 7, "<" or ">" or "<=" or ">=" => 8, "<<" or ">>" => 9, "+" or "-" => 10, "*" or "/" or "%" => 11, _ => -1 };
        void ws() { while (i < x.Length && x[i] == ' ') i++; }
        string op() { ws(); if (i >= x.Length) return ""; if (i + 1 < x.Length && prec(x.Substring(i, 2)) >= 0) return x.Substring(i, 2); return prec(x.Substring(i, 1)) >= 0 ? x.Substring(i, 1) : ""; }
        X node(char o, int s, X? a = null, X? b = null) => new() { op = o, a = a, b = b, s = s, e = i, t = x[s..i] };
        public X all() { var r = bin(0); ws(); if (i != x.Length) throw new FormatException(x[i..]); return r; }
        X bin(int min) {
            ws(); int s = i; var l = un();
            for (; ; ) { string o = op(); int p = o == "" ? -1 : prec(o); if (p < min || p < 0) return l; i += o.Length; var r = bin(p + 1); l = node(o is "+" or "-" or "*" or "/" ? o[0] : 'o', s, l, r); }
        }
        X un() {
            ws(); int s = i; char c = i < x.Length ? x[i] : '\0';
            if (c == '-') { i++; var a = un(); return a.op == '#' && char.IsDigit(a.t[0]) ? node('#', s) : node('n', s, a); }
            if (c is '!' or '~' or '&') { i++; var a = un(); return node(c == '&' ? '#' : 'o', s, a); }
            if (c == '*') { i++; un(); return node('#', s); }
            if (c == '(') {
                int j = close(x, i); string q = x[(i + 1)..j];
                if (TYPES3.Is(q) || q.EndsWith("*") || q.Contains("(*)")) { i = j + 1; var a = un(); return a.op == '#' && q == "f4" && a.t.StartsWith('v') ? new X { op = '#', t = a.t, s = s, e = i } : node(a.op == '#' ? '#' : 'o', s, a); }
                int k = i; i++; var r = bin(0); ws(); if (i >= x.Length || x[i] != ')') throw new FormatException("bracket"); i++; if (i < x.Length && x[i] is '-' or '.' or '(' or '[' && !(x[i] == '-' && (i + 1 >= x.Length || x[i + 1] != '>'))) return post(s, r);
                return new X { op = r.op, a = r.a, b = r.b, c = r.c, t = r.op == '#' ? r.t : x[s..i], s = s, e = i };
            }
            if (char.IsDigit(c)) { i += NUM.match(x[i..])!.g().Length; return node('#', s); }
            if (c == '"') { i = x.IndexOf('"', i + 1) + 1; return node('#', s); }
            if (!char.IsLetter(c) && c != '_') throw new FormatException(x[i..]);
            while (i < x.Length && (char.IsLetterOrDigit(x[i]) || x[i] is '_' or '$' || x[i] == ':' && i + 1 < x.Length && (x[i + 1] == ':' || x[i - 1] == ':'))) i++;
            return post(s, null);
        }
        X post(int s, X? first) {
            var C = new List<X>(); if (first is not null) C.Add(first);
            while (i < x.Length) {
                if (x[i] == '.' || x[i] == '-' && i + 1 < x.Length && x[i + 1] == '>') { i += x[i] == '.' ? 1 : 2; while (i < x.Length && (char.IsLetterOrDigit(x[i]) || x[i] == '_')) i++; }
                else if (x[i] == '(') { i++; ws(); if (x[i] != ')') C.Add(bin(0)); ws(); if (x[i] != ')') throw new FormatException("arguments"); i++; }
                else if (x[i] == '[') { i++; C.Add(bin(0)); if (x[i] != ']') throw new FormatException("index"); i++; }
                else if (x[i] == '<' && x[s..i] is "static_cast" or "reinterpret_cast") { i = x.IndexOf('>', i) + 1; }
                else break;
            }
            var r = node(C.Count > 0 ? 'o' : '#', s); r.c = C; return r;
        }
    }
    static X? tree(string x) { try { return new Parser(x).all(); } catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException or NullReferenceException) { return null; } }

    /// <summary>a calculation with three floats at a time: 'V' an object or place, 'S' a value the three have in common, 'n' + - and with a value 'm' 'd', 'c' member by member</summary>
    sealed record Vx(char k, string t, Vx? a = null, Vx? b = null) {
        public bool vec => k != 'S';
        public string text => k switch { 'V' or 'S' => t, 'n' => $"v3_neg({a!.text})", '+' => $"v3_add({a!.text}, {b!.text})", '-' => $"v3_sub({a!.text}, {b!.text})", 'm' => $"v3_mul({a!.text}, {b!.text})", 'd' => $"v3_div({a!.text}, {b!.text})", _ => $"v3_each({a!.text}, {b!.text})" };
    }

    sealed class Ops {
        readonly rcread.Src s; readonly Floats F; readonly List<X?> R = []; readonly List<string> L = []; readonly List<int> P = []; readonly Dictionary<string, List<int>> defs = new(), uses = new();
        /// <summary>loose float -> (object, offset); triples that did not hold</summary>
        public readonly Dictionary<string, (string w, int k)> T = new(); readonly HashSet<string> banned = [];
        public int found; readonly Dictionary<string, (string t, (string b, long k) p)> inplace = new();
        static readonly Rx LINE = re.compile(@"^(\*\((?:volatile )?f4\*\).+?|v\d+(?:\.\w+)*|DAT_[0-9a-f]+) = (?!=)(.+);$"), VARS = re.compile(@"(?<![\w.&])v\d+\b(?!\.)"), CALLS = re.compile(@"FUN_|->v\(|\(\*\)|Interlocked|memset|memcpy|\bnf\d|\bx\d+_");

        /// <summary>style letter m: statements over places as the source has them (rctriple.flat.cs)</summary>
        readonly bool M; readonly HashSet<int> soft = [];
        static X bare(X x) { while (x.op == 'o' && x.c is { Count: 1 } && x.t.StartsWith("np4(")) x = x.c[0]; return x; }

        public Ops(rcread.Src s, bool whole = false) {
            this.s = s; M = whole; F = new(s); int p = 0;
            for (int i = 0; i < s.body.Count; i++) {
                string x = s.body[i]; if (edge(x)) p++; P.Add(p); if (edge(x)) p++;
                var m = LINE.match(x); L.Add(m is not null ? m.g(1) : ""); R.Add(m is not null && (F.loose.Contains(m.g(1)) || place(m.g(1)) is not null) ? tree(m.g(2)) : null);
                foreach (var v in VARS.finditer(x)) if (F.loose.Contains(v.g())) { var D = v.start() == 0 && m is not null && m.g(1) == v.g() ? defs : uses; if (!D.TryGetValue(v.g(), out var l)) D[v.g()] = l = []; l.Add(i); }
            }
        }
        (string b, long k)? place(string e) => F.place(e.Replace("volatile f4", "f4"));
        static string at((string b, long k) p, string T = "V3") => $"*({T}*){address(p.b, p.k)}";
        /// <summary>the calculation of a value that has no other reader: it may stand where it is read</summary>
        X? made(string v, List<int>? used) { if (T.ContainsKey(v) || !defs.TryGetValue(v, out var d) || d.Count != 1 || !uses.TryGetValue(v, out var u) || u.Count != 1 || u[0] <= d[0] || R[d[0]] is not { } r || r.op == '#' || !still(d[0], u[0])) return null; used?.Add(d[0]); return r; }
        readonly Dictionary<(int, int), bool> kept = new();
        /// <summary>does nothing between the lines i and u change what line i reads (in the order of the text; not over the start of a loop or a label)</summary>
        bool still(int i, int u) { if (kept.TryGetValue((i, u), out bool k)) return k; k = true; for (int o = i + 1; o < u && k; o++) { string x = s.body[o]; if (x.StartsWith("do") || x.StartsWith("for") || x.StartsWith("while") || x.EndsWith(":") || x.StartsWith("} while") || !edge(x) && changes(o, i)) k = false; } return kept[(i, u)] = k; }
        /// <summary>does line o change what the calculation of line i reads</summary>
        bool changes(int o, int i) {
            string a = s.body[i][L[i].Length..], b = s.body[o]; if (L[o] != "") foreach (var v in VARS.finditer(a)) if (v.g() == L[o]) return true;
            if (CALLS.Has(b) && (a.Contains("*(") || a.Contains(".o") || a.Contains(".m") || a.Contains("DAT_"))) return true; if (L[o] == "" || place(L[o]) is not { } p) return false;
            foreach (var l in parts(a.Replace("volatile f4", "f4"), new()).L) if ((l.b == p.b || "@" + l.b == p.b) && l.k == p.k) return true; return false;
        }

        public Vx? join(X a, X b, X c, List<int>? used = null) {
            if (M) { (a, b, c) = (bare(a), bare(b), bare(c)); if (used is not null && (a.op != b.op || b.op != c.op)) { X open(X x) => x.op == '#' && made(x.t, null) is { } d ? bare(made(x.t, used)!) : x; (a, b, c) = (open(a), open(b), open(c)); } }
            if (a.op == '#' && b.op == '#' && c.op == '#') {
                if (T.TryGetValue(a.t, out var ta) && T.TryGetValue(b.t, out var tb) && T.TryGetValue(c.t, out var tc) && ta.w == tb.w && tb.w == tc.w && ta.k == 0 && tb.k == 4 && tc.k == 8) return new('V', ta.w);
                if (place(a.t) is { } pa && place(b.t) is { } pb && place(c.t) is { } pc && pa.b == pb.b && pb.b == pc.b && pb.k == pa.k + 4 && pc.k == pa.k + 8) return new('V', at(pa));
                if (a.t == b.t && b.t == c.t) return new('S', a.t);
                if (used is not null && made(a.t, null) is { } ma && made(b.t, null) is { } mb && made(c.t, null) is { } mc) { var U = new List<int>(); made(a.t, U); made(b.t, U); made(c.t, U); if (join(ma, mb, mc, U) is { } r) { used.AddRange(U); return r; } }
                return null;
            }
            if (a.t == b.t && b.t == c.t) return new('S', a.t.StartsWith('(') ? a.t : $"({a.t})");
            if (a.op != b.op || b.op != c.op) return null;
            if (a.op == 'n') return join(a.a!, b.a!, c.a!, used) is { vec: true } n ? new('n', "", n) : null;
            if (a.op is not ('+' or '-' or '*' or '/')) return null;
            for (int w = 0; w < (a.op is '+' or '*' ? 4 : 1); w++) {
                var (b1, b2) = (w & 1) == 0 ? (b.a!, b.b!) : (b.b!, b.a!); var (c1, c2) = (w & 2) == 0 ? (c.a!, c.b!) : (c.b!, c.a!); int had = used?.Count ?? 0;
                if (join(a.a!, b1, c1, used) is { } l && join(a.b!, b2, c2, used) is { } r) {
                    if (l.vec && r.vec) { if (a.op != '/') return new(a.op == '*' ? 'c' : a.op, "", l, r); }
                    else if (a.op == '*' && (l.vec || r.vec)) return l.vec ? new('m', "", l, r) : new('m', "", r, l);
                    else if (a.op == '/' && l.vec) return new('d', "", l, r);
                }
                if (used is not null) used.RemoveRange(had, used.Count - had);
            }
            return null;
        }
        static string shape(X x) { int[] n = new int[128]; void go(X? q) { if (q is null) return; n[q.op]++; go(q.a); go(q.b); } go(x); return $"{n['#']} {n['n']} {n['+']} {n['-']} {n['*']} {n['/']} {n['o']}"; }

        /// <summary>do the lines i and o have to keep their order</summary>
        bool meets(int i, int o) {
            string a = s.body[i], b = s.body[o]; bool set(string v, int n) => L[n] == v; foreach (var v in VARS.finditer(a)) if (set(v.g(), o)) return true; foreach (var v in VARS.finditer(b)) if (set(v.g(), i)) return true;
            bool mem(string x) => x.Contains("*(") || x.Contains(".o") || x.Contains(".m") || x.Contains("DAT_"); if (CALLS.Has(b) && mem(a) || CALLS.Has(a) && mem(b)) return true;
            bool hits(int w, int r) { if (L[w] == "" || place(L[w]) is not { } p) return false; foreach (var l in parts(s.body[r].Replace("volatile f4", "f4"), new()).L) if ((l.b == p.b || "@" + l.b == p.b) && l.k == p.k) return true; return false; }
            return hits(i, o) || hits(o, i);
        }
        /// <summary>the place where the lines of a group can stand together</summary>
        int? where(int[] g, HashSet<int> gone) { foreach (int to in new[] { g.Max(), g.Min() }) { bool ok = true; foreach (int i in g) for (int o = Math.Min(i, to) + 1; o < Math.Max(i, to) && ok; o++) if (!g.Contains(o) && !gone.Contains(o) && !soft.Contains(o) && meets(i, o)) ok = false; if (ok) return to; } return null; }

        sealed record Group(int[] at, string to, Vx e, List<int> used);
        IEnumerable<int[]> thirds(IEnumerable<int> I) {
            foreach (var g in I.GroupBy(i => (P[i], shape(R[i]!)))) { var q = g.ToArray(); foreach (int a in q) foreach (int b in q) if (b != a && L[b] != L[a] && Math.Abs(a - b) < 60) foreach (int c in q) if (c != a && c != b && L[c] != L[a] && L[c] != L[b] && Math.Abs(a - c) < 60) yield return [a, b, c]; }
        }

        public rcread.Src? run(string style) {
            List<Group> G; var gone = new HashSet<int>();
            for (int tries = 0; ; tries++) {
                if (tries > 40) return null; T.Clear(); G = []; gone.Clear(); bool more = true, bad = false; var W = new List<string[]>(); int n = 0;
                while (more) {                                    // loose floats that go together
                    more = false;
                    foreach (var g in thirds(Enumerable.Range(0, L.Count).Where(i => R[i] is not null && F.loose.Contains(L[i]) && !T.ContainsKey(L[i])))) {
                        string[] v = [L[g[0]], L[g[1]], L[g[2]]]; if (v.Any(T.ContainsKey) || banned.Contains(string.Join(" ", v)) || join(R[g[0]]!, R[g[1]]!, R[g[2]]!) is not { vec: true }) continue;
                        if (v.All(q => made(q, null) is not null) && uses[v[0]][0] is int u0 && uses[v[1]][0] == u0 && uses[v[2]][0] == u0) continue;     // read once and together: part of a dot product
                        W.Add(v); for (int k = 0; k < 3; k++) T[v[k]] = ($"\u0001{n}", 4 * k); n++; more = true; break;
                    }
                }
                if (M) foreach (var v in W) {                     // a member may be set once more by itself (`p.z = h;`): one definition of all three is enough, the others set the member
                    var D = v.Select(q => defs[q]).ToArray(); var used3 = new HashSet<int>(); int hits = 0;
                    foreach (int a in D[0]) foreach (int b in D[1]) foreach (int c in D[2]) { if (used3.Contains(a) || used3.Contains(b) || used3.Contains(c) || P[a] != P[b] || P[b] != P[c] || R[a] is null || R[b] is null || R[c] is null) continue; int[] g = [a, b, c]; var U = new List<int>(); if (join(R[a]!, R[b]!, R[c]!, U) is { vec: true } e && where(g, gone) is not null) { G.Add(new(g, T[v[0]].w, e, U)); used3.UnionWith(g); hits++; } }
                    if (hits == 0) { banned.Add(string.Join(" ", v)); bad = true; break; }
                }
                else foreach (var v in W) {                       // each of their definitions has to be one of all three
                    var D = v.Select(q => defs[q]).ToArray(); bool ok = D[0].Count == D[1].Count && D[1].Count == D[2].Count;
                    for (int k = 0; ok && k < D[0].Count; k++) { int[] g = [D[0][k], D[1][k], D[2][k]]; if (P[g[0]] != P[g[1]] || P[g[1]] != P[g[2]] || g.Any(i => R[i] is null)) { ok = false; break; } var U = new List<int>(); if (join(R[g[0]]!, R[g[1]]!, R[g[2]]!, U) is { vec: true } e && where(g, gone) is not null) G.Add(new(g, T[v[0]].w, e, U)); else ok = false; }
                    if (!ok) { banned.Add(string.Join(" ", v)); bad = true; break; }
                }
                if (!bad) break;
            }
            foreach (var g in G.Where(g => g.to.StartsWith('\u0001') && g.e.k == 'V' && g.e.t.StartsWith("*(V3*)") && G.Count(q => q.to == g.to) == 1).ToList()) {
                var v = T.Where(q => q.Value.w == g.to).OrderBy(q => q.Value.k).Select(q => q.Key).ToArray(); var U = v.SelectMany(q => uses.TryGetValue(q, out var l) ? l : []).ToList(); if (U.Count == 0 || U.Min() < g.at.Max() || !g.at.All(i => still(i, U.Max()))) continue;
                inplace[g.to] = (g.e.t, place(R[g.at[0]]!.t)!.Value); G.Remove(g); foreach (int i in g.at) gone.Add(i);
            }
            Vx put3(Vx e) => e.k == 'V' ? inplace.TryGetValue(e.t, out var q) ? new('V', q.t) : e : e.k == 'S' ? e : e with { a = put3(e.a!), b = e.b is null ? null : put3(e.b) };
            G = G.Select(g => g with { e = put3(g.e) }).ToList();
            var stores = new List<(int i, (string b, long k) d)>(); for (int i = 0; i < L.Count; i++) if (R[i] is not null && !F.loose.Contains(L[i]) && place(L[i]) is { } d) stores.Add((i, d));
            foreach (var g in stores.GroupBy(q => (P[q.i], q.d.b))) {
                var q = g.OrderBy(z => z.d.k).ThenBy(z => z.i).ToList(); var used = new HashSet<int>();
                foreach (var a in q) {
                    if (used.Contains(a.i)) continue; var b = q.Where(z => z.d.k == a.d.k + 4 && !used.Contains(z.i)).OrderBy(z => M ? z.i : Math.Abs(z.i - a.i)).FirstOrDefault(); var c = q.Where(z => z.d.k == a.d.k + 8 && !used.Contains(z.i)).OrderBy(z => M ? z.i : Math.Abs(z.i - a.i)).FirstOrDefault();
                    if (M && b.d.b is not null && c.d.b is not null) foreach (var z in q) if (z.d.k >= a.d.k && z.d.k <= a.d.k + 8) soft.Add(z.i);
                    if (b.d.b is null || c.d.b is null) continue; int[] I = [a.i, b.i, c.i]; var U = new List<int>(); if (join(R[a.i]!, R[b.i]!, R[c.i]!, U) is not { vec: true } e || where(I, gone) is null) continue; foreach (int z in I) used.Add(z); G.Add(new(I, at(a.d), put3(e), U));
                }
            }
            // sums of three products
            var line = new Dictionary<int, string>(); foreach (var g in G) foreach (int i in g.at.Concat(g.used)) gone.Add(i);
            for (int i = 0; i < s.body.Count; i++) {
                string x = s.body[i]; if (gone.Contains(i) || !x.Contains("f4") && !x.Contains(".o") && !x.Contains(" v")) continue; var (lo, hi) = span(x); if (hi <= lo) continue; string q = x[lo..hi]; if (!q.Contains(" + ")) continue;
                for (int r = 0; r < 12; r++) { if (tree(q) is not { } t) break; var U = new List<int>(); if (dots(t, q, U) is not { } z) break; q = z; foreach (int u in U) gone.Add(u); found++; }
                if (q != x[lo..hi]) line[i] = x[..lo] + q + x[hi..];
            }
            found += G.Count(g => M || g.e.k != 'V'); if (found == 0) return null;
            var o = s.copy(); var N = new Dictionary<string, string>(); foreach (string w in T.Values.Select(t => t.w).Distinct().Where(w => !inplace.ContainsKey(w)).Order()) { string v = o.@new(); N[w] = v; o.decl.Add($"V3 {v};"); }
            string name(string x) { foreach (var (w, q) in inplace) x = System.Text.RegularExpressions.Regex.Replace(x, w + @"(?!\d)", _ => q.t); foreach (var (w, v) in N.OrderByDescending(q => q.Key.Length)) x = System.Text.RegularExpressions.Regex.Replace(x, w + @"(?!\d)", v); return VARS.sub(m => T.TryGetValue(m.g(), out var t) ? inplace.TryGetValue(t.w, out var q) ? $"*(f4*){address(q.p.b, q.p.k + t.k)}" : $"{N[t.w]}.o{t.k}" : m.g(), x); }
            var B = new Lst<string>(); var put = new Dictionary<int, List<string>>();
            foreach (var g in G) {
                int to = where(g.at, gone) ?? g.at.Max(); string z = g.e.k is '+' or '-' or 'm' or 'd' && g.e.a!.k == 'V' && g.e.a.t == g.to ? $"v3_{(g.e.k switch { '+' => "addto", '-' => "subto", 'm' => "multo", _ => "divto" })}({g.to}, {g.e.b!.text});" : g.e.k == '+' && g.e.b!.k == 'V' && g.e.b.t == g.to ? $"v3_addto({g.to}, {g.e.a!.text});" : $"{g.to} = {g.e.text};";
                if (!put.TryGetValue(to, out var l)) put[to] = l = []; l.Add(z);
            }
            for (int i = 0; i < s.body.Count; i++) { if (put.TryGetValue(i, out var l)) foreach (string z in l) B.Add(name(z)); if (!gone.Contains(i)) B.Add(name(line.TryGetValue(i, out var y) ? y : s.body[i])); }
            o.body = B; string all = string.Join("\n", B); o.decl = new(o.decl.Where(d => !(d.StartsWith("f4 v") && d.EndsWith(";") && (T.ContainsKey(d.Cut(3, -1)) || !System.Text.RegularExpressions.Regex.IsMatch(all, $@"\b{d.Cut(3, -1)}\b")))));
            var h = o.head.Copy(); foreach (string d in header(style).Split('\n')) h.Insert(h.Count - 1, d); o.head = h; return Environment.GetEnvironmentVariable("RC_own") == "0" ? o : own(o, style);
        }
        /// <summary>the part of a line that is an expression</summary>
        static (int, int) span(string x) {
            int a; if (x.StartsWith("if (") || x.StartsWith("while (")) { a = x.IndexOf('('); return (a + 1, close(x, a)); }
            if (x.StartsWith("} while (")) { a = x.IndexOf('('); return (a + 1, close(x, a)); }
            if (x.StartsWith("return ")) return (7, x.Length - 1); if (edge(x) || x.StartsWith("for ")) return (0, 0);
            if (LINE.match(x) is { } m) return ((int)m.start(2), (int)m.end(2)); a = x.IndexOf(" = "); return x.EndsWith(";") ? (a > 0 && !x[..a].Contains('(') ? a + 3 : 0, x.Length - 1) : (0, 0);
        }
        static IEnumerable<X> inner(X x) { yield return x; foreach (var q in new[] { x.a, x.b }.Concat(x.c ?? [])) if (q is not null) foreach (var z in inner(q)) yield return z; }
        /// <summary>the expression with one sum of three products of members written as a dot product</summary>
        string? dots(X t, string q, List<int> used) {
            foreach (var x in inner(t)) {
                if (x.op != '+') continue; var S = new List<(X x, List<int> u)>(); bool plain = true;
                void flat(X z, List<int> u) { if (z.op == '+') { flat(z.a!, u); flat(z.b!, u); } else if (z.op == '-') { flat(z.a!, u); plain = false; } else if (z.op == '#' && F.loose.Contains(z.t)) { var U = new List<int>(u); if (made(z.t, U) is { op: '*' or '+' } d && !gone(U)) flat(d, U); else S.Add((z, u)); } else S.Add((z, u)); }
                flat(x, []); if (!plain || S.Count is < 3 or > 9) continue;
                for (int a = 0; a < S.Count; a++) for (int b = 0; b < S.Count; b++) for (int c = 0; c < S.Count; c++) {
                    if (a == b || b == c || a == c || S[a].x.op != '*' || S[b].x.op != '*' || S[c].x.op != '*') continue; if (join(S[a].x, S[b].x, S[c].x) is not { k: 'c' } e) continue;
                    used.AddRange(S[a].u); used.AddRange(S[b].u); used.AddRange(S[c].u); var rest = Enumerable.Range(0, S.Count).Where(i => i != a && i != b && i != c).ToList(); foreach (int i in rest) used.AddRange(S[i].u);
                    string z = $"v3_dot({e.a!.text}, {e.b!.text})"; if (rest.Count > 0) z = "(" + z + string.Concat(rest.Select(i => " + " + (S[i].x.op is '#' or '*' ? S[i].x.t : $"({S[i].x.t})"))) + ")";
                    return q[..x.s] + z + q[x.e..];
                }
            }
            return null;
        }
        bool gone(List<int> U) => false;
        /// <summary>usual ways to write such a class. c: a constructor from three values, copied member by member; p: the same, copied as a whole; l: results set member by member in a local object.  v: the dot product takes its operands by value</summary>
        public static string header(string style) {
            bool l = style.Contains('l'); string mk = l ? "static __forceinline V3 v3_mk(f4 a, f4 b, f4 c) { V3 r; r.o0 = a; r.o4 = b; r.o8 = c; return r; }" : "";
            string C = l ? "" : " __forceinline V3() {} __forceinline V3(f4 a, f4 b, f4 c) { o0 = a; o4 = b; o8 = c; }" + (style.Contains('c') ? " __forceinline V3(const V3& p) { o0 = p.o0; o4 = p.o4; o8 = p.o8; } __forceinline V3& operator=(const V3& p) { o0 = p.o0; o4 = p.o4; o8 = p.o8; return *this; }" : "");
            if (style.Contains('k')) {                              // the operators work on a copy of the first operand
                string cp(string n, string o, string t, string m) => $"static __forceinline V3 v3_{n}(const V3& a, {t} b) {{ V3 r = a; r.o0 {o} b{m}{(m == "" ? "" : "o0")}; r.o4 {o} b{m}{(m == "" ? "" : "o4")}; r.o8 {o} b{m}{(m == "" ? "" : "o8")}; return r; }}";
                return header(style.Replace("k", "")).Split('\n').Select(h => h.Contains(" v3_add(") ? cp("add", "+=", "const V3&", ".") : h.Contains(" v3_sub(") ? cp("sub", "-=", "const V3&", ".") : h.Contains(" v3_each(") ? cp("each", "*=", "const V3&", ".") : h.Contains(" v3_mul(") ? cp("mul", "*=", "f4", "") : h.Contains(" v3_div(") ? cp("div", "/=", "f4", "") : h).Aggregate((x, y) => x + "\n" + y);
            }
            string ret(string a, string b, string c) => l ? $"{{ V3 r; r.o0 = {a}; r.o4 = {b}; r.o8 = {c}; return r; }}" : $"{{ return V3({a}, {b}, {c}); }}"; string two(string n, string o) => $"static __forceinline V3 v3_{n}(const V3& a, const V3& b) " + ret($"a.o0 {o} b.o0", $"a.o4 {o} b.o4", $"a.o8 {o} b.o8"); string by(string n, string o) => $"static __forceinline V3 v3_{n}(const V3& a, f4 b) " + ret($"a.o0 {o} b", $"a.o4 {o} b", $"a.o8 {o} b");
            string to(string n, string o) => $"static __forceinline void v3_{n}(V3& a, const V3& b) {{ a.o0 {o} b.o0; a.o4 {o} b.o4; a.o8 {o} b.o8; }}"; string ts(string n, string o) => $"static __forceinline void v3_{n}(V3& a, f4 b) {{ a.o0 {o} b; a.o4 {o} b; a.o8 {o} b; }}";
            return string.Join("\n", new[] { $"struct V3 {{ f4 o0, o4, o8;{C} }};", "static __forceinline V3 v3_neg(const V3& a) " + ret("-a.o0", "-a.o4", "-a.o8"), two("add", "+"), two("sub", "-"), two("each", "*"), by("mul", "*"), by("div", "/"), to("addto", "+="), to("subto", "-="), ts("multo", "*="), ts("divto", "/="),
                style.Contains('v') ? "static __forceinline f4 v3_dot(V3 a, V3 b) { a.o0 *= b.o0; a.o4 *= b.o4; a.o8 *= b.o8; return a.o0 + a.o4 + a.o8; }" : "static __forceinline f4 v3_dot(const V3& a, const V3& b) { return a.o0 * b.o0 + a.o4 * b.o4 + a.o8 * b.o8; }",
                "static __forceinline f4 v3_dotv(V3 a, V3 b) { a.o0 *= b.o0; a.o4 *= b.o4; a.o8 *= b.o8; return a.o0 + a.o4 + a.o8; }", "static __forceinline f4 v3_dotr(const V3& a, const V3& b) { return a.o0 * b.o0 + a.o4 * b.o4 + a.o8 * b.o8; }",
                "static __forceinline V3 v3_addv(const V3& a, V3 b) " + ret("a.o0 + b.o0", "a.o4 + b.o4", "a.o8 + b.o8"), "static __forceinline V3 v3_subv(const V3& a, V3 b) " + ret("a.o0 - b.o0", "a.o4 - b.o4", "a.o8 - b.o8"), "static __forceinline void v3_addtov(V3& a, V3 b) { a.o0 += b.o0; a.o4 += b.o4; a.o8 += b.o8; }", "static __forceinline void v3_subtov(V3& a, V3 b) { a.o0 -= b.o0; a.o4 -= b.o4; a.o8 -= b.o8; }" });
        }
    }

    /// <summary>the text with operators of one class for the calculations that run alike in x, y and z; null: there are none</summary>
    public static rcread.Src? operators(rcread.Src s, string style) => !s.body.Any(x => x.Contains("f4")) && !s.decl.Any(x => x.StartsWith("f4 ")) || s.head.Any(h => h.StartsWith("struct V3 {")) ? null : style.Contains('m') || style.Contains('r') ? new Ops(flat(s, style), true).run(style) is { } o ? style.Contains('r') ? flat(o, "r") : o : null : new Ops(s).run(style);
    public static readonly string[] STYLES = ["c", "p", "l", "cv", "pv", "lv"];
}
