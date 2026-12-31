/// <summary>rctriple, objects of their own: a place in the frame that only ever holds three floats is a V3 object, and one object for each life of the place.
///
/// The way back through StackPack (rc_passes.md section 9; module 18): objects whose scopes do not meet share one place (colorElemental 10052ec0), so one place of the frame that is written as a whole again and again
/// was several objects.  An object whose address went away is read from memory after the call and changed there; the store at the end is dead when the object's scope ends (24.3), so a loose copy that is
/// loaded once from the place, changed and at most stored back is the object itself.</summary>
// the choice of the scope is a trial of the search, not read from the bytes
public static partial class rctriple {
    sealed class Own {
        readonly rcread.Src s; readonly List<string> B; readonly bool byval; readonly HashSet<string> lives = [];
        public Own(rcread.Src s, string style) { this.s = s.copy(); B = this.s.body.ToList(); byval = style.Contains('v'); }

        /// <summary>depth and the enclosing blocks of every line: the line of the opening bracket, -1 the function</summary>
        (int[] of, Dictionary<int, int> end, HashSet<int> loops, Dictionary<int, int> up) blocks() {
            var of = new int[B.Count]; var st = new Stack<int>(); st.Push(-1); var end = new Dictionary<int, int> { [-1] = B.Count }; var loops = new HashSet<int>(); var up = new Dictionary<int, int>();
            for (int i = 0; i < B.Count; i++) {
                if (B[i].StartsWith("}") && st.Count > 1) end[st.Pop()] = i;
                of[i] = st.Peek(); if (B[i].EndsWith("{")) { up[i] = st.Peek(); st.Push(i); if (B[i].StartsWith("do") || B[i].StartsWith("for") || B[i].StartsWith("while")) loops.Add(i); }
            }
            while (st.Count > 1) end[st.Pop()] = B.Count; return (of, end, loops, up);
        }
        static bool inside(int b, int outer, Dictionary<int, int> up) { while (b != outer) { if (b == -1) return false; b = up[b]; } return true; }

        public rcread.Src run() {
            foreach (string d in s.decl.ToList()) if (re.match(@"U_(v\d+) \1;$", d) is { } m) split(m.g(1), d);
            copies(); if (byval) values(); scopes(); s.body = new(B); return s;
        }

        /// <summary>a frame object that is read and written only as objects of three floats, one behind the other: an object for each place, and for each life of it</summary>
        void split(string v, string decl) {
            var W = new Rx($@"\*\(V3\*\)&{v}\b(?!\.)|\*\(V3\*\)\(\(s8\)&{v} \+ (\d+)i64\)|\(s8\)&{v}\.m(\d+)_\d+_\d+\.f\b|\(s8\)&{v}\b(?!\.| \+)|(?<!&){v}\.m(\d+)_\d+_4\.f\b"); var any = new Rx($@"\b{v}\b");
            var U = new List<(int i, int a, int b, int k, char how)>(); int n = 0;
            for (int i = 0; i < B.Count; i++) { n += any.finditer(B[i]).Count(); foreach (var m in W.finditer(B[i])) { string t = m.g(); char how = t.StartsWith("*(V3*)") ? 'V' : t.StartsWith("(s8)") ? 'A' : 'F'; int k = int.Parse(m[1] ?? m[2] ?? m[3] ?? "0"); U.Add((i, (int)m.start(), (int)m.end(), k, how)); } }
            if (U.Count != n) return; var slots = U.Where(u => u.how == 'V').Select(u => u.k).Distinct().Order().ToList(); if (slots.Count == 0 || slots.Zip(slots.Skip(1)).Any(q => q.Second - q.First < 12)) return;
            int slot(int k) => slots.FirstOrDefault(q => q <= k && k < q + 12, -1); if (U.Any(u => slot(u.k) < 0 || u.how == 'A' && !slots.Contains(u.k) || u.how == 'F' && (u.k - slot(u.k)) % 4 != 0)) return;
            var (of, end, loops, up) = blocks(); var name = new Dictionary<(int, int), string>();
            foreach (int k in slots) {
                var E = U.Where(u => slot(u.k) == k).OrderBy(u => u.i).ThenBy(u => u.a).ToList(); string cur = s.@new(); s.decl.Add($"V3 {cur};");
                for (int q = 0; q < E.Count; q++) {
                    var e = E[q]; bool whole = e.how == 'V' && e.a == 0 && B[e.i][e.b..].StartsWith(" = ") && E.Count(x => x.i == e.i) == 1;
                    if (whole && q > 0) {                         // a new life: everything behind lies in this block, no loop leads back to what lies in front
                        int b = of[e.i]; bool ok = E.Skip(q).All(x => inside(of[x.i], b, up)) && !loops.Any(l => l < e.i && end[l] > e.i && E.Take(q).Any(x => x.i > l)) && !B.Any(x => x.EndsWith(":") && B.Any(y => y.Contains("goto " + x[..^1])));
                        if (ok) { lives.Add(cur); cur = s.@new(); s.decl.Add($"V3 {cur};"); lives.Add(cur); }
                    }
                    name[(e.i, e.a)] = e.how switch { 'V' => cur, 'A' => $"(s8)&{cur}", _ => $"{cur}.o{e.k - k}" };
                }
            }
            foreach (var g in U.GroupBy(u => u.i)) foreach (var u in g.OrderByDescending(u => u.a)) B[u.i] = B[u.i][..u.a] + name[(u.i, u.a)] + B[u.i][u.b..];
            s.decl = new(s.decl.Where(d => d != decl));
        }

        IEnumerable<string> threes() => s.decl.Where(d => d.StartsWith("V3 ")).Select(d => d.Cut(3, -1)).ToList();
        /// <summary>the lines an object has to live in: those that name it, and those that read the pointer to it a call gave back</summary>
        List<int> alive(string v) { var l = lines(v); foreach (int i in l.ToList()) if (re.match($@"(v\d+) = .*\(\(s8\)&{v}[,)]", B[i]) is { } m) l.AddRange(lines(m.g(1)).Where(q => q > i && !Enumerable.Range(i + 1, q - i).Any(z => B[z].StartsWith(m.g(1) + " = ")))); return l.Distinct().Order().ToList(); }
        List<int> lines(string v) { var r = new Rx($@"\b{v}\b"); return Enumerable.Range(0, B.Count).Where(i => r.Has(B[i])).ToList(); }

        /// <summary>w = o; .. w changed ..; o = w: the loose copy is the object itself</summary>
        void copies() {
            var V = threes().ToHashSet();
            for (bool more = true; more;) {
                more = false;
                for (int i = 0; i < B.Count && !more; i++) {
                    if (re.match(@"(v\d+) = (v\d+);$", B[i]) is not { } m || !V.Contains(m.g(1)) || !V.Contains(m.g(2))) continue; string w = m.g(1), o = m.g(2); if (!lines(o).Any(l => B[l].Takes(o))) continue;
                    var lw = lines(w); if (lw[0] != i || lw.Skip(1).Any(l => B[l].StartsWith(w + " = "))) continue; int last = lw[^1];
                    if (lines(o).Any(l => l > i && B[l] != $"{o} = {w};" && (l <= last || B[l].Contains(o) && !B[l].StartsWith(o + " = ")))) continue;
                    var r = new Rx($@"\b{w}\b"); for (int l = 0; l < B.Count; l++) B[l] = B[l] == $"{o} = {w};" ? "" : r.sub(o, B[l]); B.RemoveAt(i); B.RemoveAll(x => x == ""); s.decl = new(s.decl.Where(d => d != $"V3 {w};")); more = true;
                }
            }
        }

        /// <summary>an operand by value: an object nobody takes the address of, set once and read once by a dot product</summary>
        void values() {
            foreach (string v in threes()) {
                var l = lines(v); if (l.Count != 2 || !B[l[0]].StartsWith(v + " = ") || !B[l[1]].Contains("v3_dot(") || B[l[1]].Split(v).Length != 2 || B[l[1]].Takes(v)) continue; string e = B[l[0]].Cut(v.Length + 3, -1);
                B[l[1]] = new Rx($@"\b{v}\b").sub(_ => e, B[l[1]]); B.RemoveAt(l[0]); s.decl = new(s.decl.Where(d => d != $"V3 {v};"));
            }
        }

        public rcread.Src done() { s.body = new(B); return s; }
        /// <summary>the object in the smallest block that holds all its uses, in one of its own when that is the whole function; false: a label is in the way</summary>
        public bool block(string v) {
            var l = alive(v); if (l.Count == 0) return false; var (of, end, loops, up) = blocks(); int b = of[l[0]]; while (!l.All(i => inside(of[i], b, up) && i < end[b])) b = up[b];
            int lo = l[0], hi = l[^1]; while (of[lo] != b) lo = of[lo]; while (of[hi] != b) hi = end[of[hi]]; while (B[hi].EndsWith("{")) hi = end[hi]; if (B[lo].StartsWith("}")) return false;
            for (int i = lo; i <= hi; i++) if (B[i].StartsWith("case ") || B[i].EndsWith(":") && Enumerable.Range(0, B.Count).Any(g => (g < lo || g > hi) && B[g].Contains("goto " + B[i][..^1]))) return false;
            s.decl = new(s.decl.Where(d => d != $"V3 {v};")); if (b == -1) { B.Insert(hi + 1, "}"); B.Insert(lo, $"V3 {v};"); B.Insert(lo, "{"); } else B.Insert(lo, $"V3 {v};"); return true;
        }

        /// <summary>an object whose address goes away stands in the smallest block that holds all its uses, or in one of its own from the first use to the last</summary>
        void scopes() {
            foreach (string v in threes()) {
                var l = alive(v); if (l.Count == 0) { s.decl = new(s.decl.Where(d => d != $"V3 {v};")); continue; }
                if (!l.Any(i => B[i].Takes(v))) continue; var (of, end, loops, up) = blocks(); int b = of[l[0]]; while (!l.All(i => inside(of[i], b, up) && i < end[b])) b = up[b];
                int lo = l[0], hi = l[^1]; while (of[lo] != b) lo = of[lo]; while (of[hi] != b) hi = end[of[hi]]; while (B[hi].EndsWith("{")) hi = end[hi]; if (B[lo].StartsWith("}")) continue;
                bool label(int from, int to) => Enumerable.Range(from, to - from).Any(i => B[i].StartsWith("case ") || B[i].EndsWith(":") && Enumerable.Range(0, B.Count).Any(g => (g < from || g >= to) && B[g].Contains("goto " + B[i][..^1]))); s.decl = new(s.decl.Where(d => d != $"V3 {v};"));
                if (b == -1) { if (label(lo, hi + 1)) { s.decl.Add($"V3 {v};"); continue; } if (!lives.Contains(v) && (l.Any(i => loops.Any(q => q >= lo && q < i && end[q] > i)) || hi - lo > 12)) { s.decl.Add($"V3 {v};"); continue; } B.Insert(hi + 1, "}"); B.Insert(lo, $"V3 {v};"); B.Insert(lo, "{"); }
                else if (label(b + 1, lo)) s.decl.Add($"V3 {v};"); else B.Insert(lo, $"V3 {v};");
            }
        }
    }
    static rcread.Src own(rcread.Src s, string style) => new Own(s, style).run();

    static readonly Rx CALL3 = re.compile(@"\bv3_(dotv|dotr|dot|addtov|addto|addv|add|subtov|subto|subv|sub|each)\("), WHOLE3 = re.compile(@"^(v\d+|\*\(V3\*\).+?) = (v\d+|\*\(V3\*\)[^=]+);$");
    /// <summary>the operands of the call whose bracket opens at i</summary>
    static (int m, int e) operands(string x, int i) { int d = 0, m = -1; for (int j = i; j < x.Length; j++) { if (x[j] is '(' or '[') d++; else if (x[j] is ')' or ']') { if (--d == 0) return (m, j); } else if (x[j] == ',' && d == 1 && m < 0) m = j; } return (-1, -1); }

    /// <summary>every way to turn loose floats into statements over points (operators), and every way to write the class</summary>
    static readonly string[] KINDS = ["c", "p", "l", "cv", "pv", "lv", "ck", "pk", "lk"], WAYS = [.. STYLES, .. KINDS.Where(k => !k.Contains('v')).SelectMany(k => new[] { k + "m", k + "mr" })];
    /// <summary>the texts with statements over points, one for each way to write the class; none when the function calculates with too few points</summary>
    public static List<(string style, rcread.Src s)> ways(rcread.Src s) {
        if (operators(s, "cmr") is not { } o || o.body.Sum(x => re.compile(@"v3_\w+\(|\*\(V3\*\)").finditer(x).Count()) < 4) return []; var had = new HashSet<string>(); return WAYS.Where(w => w.Contains('m')).Select(w => (w, operators(s, w)!)).Where(x => x.Item2 is not null && had.Add(x.Item2.text())).ToList();
    }
    static readonly Rx MADE3 = re.compile(@"^(.+?) = v3_(add|sub|mul|div)\("), TO3 = re.compile(@"^v3_(add|sub|mul|div)to\(");
    /// <summary>the same text with the class written another way</summary>
    static rcread.Src? restyled(rcread.Src s, string style) { var o = s.copy(); int i = o.head.ToList().FindIndex(h => h.StartsWith("struct V3 {")); if (i < 0) return null; o.head = new(o.head.Where(h => !h.StartsWith("struct V3 {") && !OWN3.Has(h))); int at = i; foreach (string d in Ops.header(style).Split('\n')) o.head.Insert(at++, d); return o; }
    static readonly Rx OWN3 = re.compile(@"^static __forceinline (?:V3|void|f4) v3_\w+\(");
    static string member3(string e, int k) => e.StartsWith("*(V3*)") ? $"(*(V3*){e[6..]}).o{k}" : $"{e}.o{k}";
    /// <summary>a dot product written out over the members; an operand that is itself a calculation stays a call</summary>
    static string? bymember(string a, string b) => a.StartsWith("v3_") || b.StartsWith("v3_") ? null : "(" + string.Join(" + ", new[] { 0, 4, 8 }.Select(k => $"{member3(a, k)} * {member3(b, k)}")) + ")";
    /// <summary>the places of three floats a line reads</summary>
    static IEnumerable<string> PLACES3(string x) {
        for (int i = x.IndexOf("*(V3*)"); i >= 0; i = x.IndexOf("*(V3*)", i + 6)) { if (i + 6 >= x.Length || x[i + 6] != '(') continue; int e = close(x, i + 6) + 1; string rest = x[e..]; if (i == 0 && rest.StartsWith(" = ") || i > 0 && x[..i].EndsWith("to(") || i > 0 && x[..i].EndsWith("tov(") || rest.StartsWith(").o") && x.StartsWith("(") && i == 1) continue; yield return x[i..e]; }
    }
    /// <summary>`V3 c = *p;` once, c at every later use: an object of the source that holds the point; GoptOptimizeInstr 1005a7a0 gives equal loads one temporary only until something is stored, and the temporary is a candidate of another kind</summary>
    static rcread.Src? held(rcread.Src s, string e) {
        int i = s.body.ToList().FindIndex(x => PLACES3(x).Contains(e)); if (i < 0) return null; int at = i; while (at > 0 && (s.body[at].StartsWith("}") || s.body[at].StartsWith("while ") || s.body[at].StartsWith("for "))) at--; var o = s.copy(); string v = o.@new(); o.decl.Add($"V3 {v};");
        for (int k = i; k < o.body.Count; k++) { string x = o.body[k]; if (!PLACES3(x).Contains(e)) continue; int q = x.StartsWith(e) || x.StartsWith("v3_") && x.IndexOf('(') is var w && x[(w + 1)..].StartsWith(e) && TO3.Has(x) ? x.IndexOf(e) + e.Length : 0; o.body[k] = x[..q] + x[q..].Replace(e, v); } o.body.Insert(at, $"{v} = {e};"); return o;
    }
    /// <summary>the point read at its place at every use</summary>
    static rcread.Src? unheld(rcread.Src s, string line) {
        if (WHOLE3.match(line) is not { } m) return null; string v = m.g(1); var r = word(v); int i = s.body.ToList().IndexOf(line); if (i < 0 || Enumerable.Range(0, s.body.Count).Any(k => k != i && r.Has(s.body[k]) && (s.body[k].StartsWith(v) || TO3.Has(s.body[k]) && s.body[k].Contains($"({v},") || s.body[k].Contains("&" + v)))) return null;
        var o = s.copy(); o.body = new(s.body.Where((_, k) => k != i).Select(x => new Rx($@"\b{v}\.o(\d+)\b").sub(q => $"({m.g(2)}).o{q.g(1)}", x)).Select(x => r.sub(_ => m.g(2), x))); o.decl = new(o.decl.Where(d => d != $"V3 {v};")); return o;
    }
    static readonly Rx FROM3 = re.compile(@"^(?:\*\(V3\*\)&)?(v\d+) = (?:v3_\w+\()?(?:\*\(V3\*\)&)?(v\d+)[,;)]");
    /// <summary>two objects of the frame, one of them set from the other</summary>
    static List<(string a, string b)> kin(rcread.Src s) => s.body.Select(x => FROM3.match(x)).Where(m => m is not null && m.g(1) != m.g(2)).Select(m => string.CompareOrdinal(m!.g(1), m.g(2)) < 0 ? (m.g(1), m.g(2)) : (m.g(2), m.g(1))).Distinct().Where(q => new[] { q.Item1, q.Item2 }.All(v => s.decl.Any(d => d == $"V3 {v};" || d == $"U_{v} {v};") || s.body.Contains($"V3 {v};"))).ToList();
    /// <summary>Two objects are one: the members of an object whose address goes to a call live in registers between the calls (RewriteAsGlobregs 100e1f70, ItfBuildCallInterf 100d0d40), and the bytes show a second one; and `d *= s` leaves the old and the new value in different registers</summary>
    static rcread.Src? merged(rcread.Src s, string a, string b) {
        bool cell(string v) => s.decl.Contains($"U_{v} {v};"); int rank(string v) => cell(v) ? 3 : s.decl.Contains($"V3 {v};") ? 2 : s.body.Contains($"V3 {v};") ? 1 : 0; if (cell(a) && cell(b) || rank(a) == 0 || rank(b) == 0) return null; if (rank(a) > rank(b)) (a, b) = (b, a);       // a goes, b stays
        var o = s.copy(); var member = re.compile($@"\b{a}\.o(\d+)\b"); var taken = re.compile($@"&{a}\b(?!\.)"); var name = word(a); string all = cell(b) ? $"*(V3*)&{b}" : b; var B = new Lst<string>();
        foreach (string x in o.body) { if (x == $"V3 {a};") continue; string y = name.sub(all, taken.sub($"&{b}", member.sub($"{b}.o$1".Replace("$1", "\\1"), x))); if (WHOLE3.match(y) is { } w && w.g(1) == w.g(2)) continue; if (y != x && MADE3.match(y) is { } m && operands(y, (int)m.end() - 1) is { m: > 0 } q && y[(int)m.end()..q.m] == m.g(1) && y[(q.e + 1)..] == ";") y = $"v3_{m.g(2)}to({m.g(1)}, {y[(q.m + 2)..q.e]});"; B.Add(y); }
        o.body = B; o.decl = new(o.decl.Where(d => d != $"V3 {a};")); return o;
    }
    /// <summary>`d = a + b` as `d = a; d += b`: the operator that changes its left side (only one line, or all)</summary>
    static rcread.Src? inplaced(rcread.Src s, string? only) {
        var B = new Lst<string>(); bool any = false; foreach (string x in s.body) { if (MADE3.match(x) is { } m && (only is null || x == only) && operands(x, (int)m.end() - 1) is { m: > 0 } q && x[(q.e + 1)..] == ";" && !x[(q.m + 1)..q.e].Contains(m.g(1))) { B.Add($"{m.g(1)} = {x[(int)m.end()..q.m]};"); B.Add($"v3_{m.g(2)}to({m.g(1)}, {x[(q.m + 2)..q.e]});"); any = true; } else B.Add(x); }
        if (!any) return null; var o = s.copy(); o.body = B; return o;
    }
    /// <summary>`d = a; d += b` as `d = a + b`</summary>
    static rcread.Src? joined(rcread.Src s, string? only) {
        var B = new Lst<string>(); bool any = false; foreach (string x in s.body) {
            if (B.Count > 0 && TO3.match(x) is { } m && (only is null || x == only) && operands(x, (int)m.end() - 1) is { m: > 0 } q && x[(int)m.end()..q.m] is var d && B[^1].StartsWith(d + " = ") && WHOLE3.match(B[^1]) is { } w) { B[^1] = $"{d} = v3_{m.g(1)}({w.g(2)}, {x[(q.m + 2)..q.e]});"; any = true; } else B.Add(x);
        }
        if (!any) return null; var o = s.copy(); o.body = B; return o;
    }

    /// <summary>steps in a text with operators: the other operand first, an operand by value (a copy of its own, made by the caller), a copy member by member, an object in the block that uses it.  They stand for what the class of the
    /// program looked like and leave no other trace than order and registers, so each is a trial</summary>
    static Lst<(string, string, Func<rcread.Src, rcread.Src?>)> opsteps(rcread.Src s) {
        var M = new Lst<(string, string, Func<rcread.Src, rcread.Src?>)>(); if (!s.head.Any(h => h.StartsWith("struct V3 {"))) { foreach (string y in WAYS) { string style = y; M.Add(("points", "points " + style, t => operators(t, style))); } return M; }
        foreach (string y in KINDS) { string style = y; M.Add(("class", "class " + style, t => restyled(t, style))); }
        rcread.Src with(rcread.Src t, int i, string x) { var o = t.copy(); o.body[i] = x; return o; }
        rcread.Src? nth(rcread.Src t, string line, int n, Func<string, string, string, string?> f) {
            int i = t.body.ToList().IndexOf(line); if (i < 0) return null; int k = 0; foreach (var m in CALL3.finditer(line)) if (k++ == n) { var (c, e) = operands(line, (int)m.end() - 1); if (c < 0) return null; return f(m.g(1), line[(int)m.end()..c], line[(c + 2)..e]) is { } z ? with(t, i, line[..(int)m.start()] + z + line[(e + 1)..]) : null; }
            return null;
        }
        rcread.Src? everywhere(rcread.Src t, Func<string, string, string, string?> f) { var o = t; foreach (string line in t.body.ToList()) { string x = line; for (int n = 0; n < CALL3.finditer(line).Count(); n++) if (nth(o, x, n, f) is { } u) { int i = o.body.ToList().IndexOf(x); o = u; x = o.body[i]; } } return ReferenceEquals(o, t) ? null : o; }
        static string? value(string c, string a, string b) => c switch { "dot" or "dotr" => $"v3_dotv({a}, {b})", "dotv" => $"v3_dotr({a}, {b})", "add" or "sub" or "addto" or "subto" => $"v3_{c}v({a}, {b})", "addv" or "subv" or "addtov" or "subtov" => $"v3_{c[..^1]}({a}, {b})", _ => null };
        static string? swap(string c, string a, string b) => c is "dot" or "dotv" or "dotr" or "add" or "each" ? $"v3_{c}({b}, {a})" : null;
        M.Add(("ops", "ops all dots by value", t => everywhere(t, (c, a, b) => c.StartsWith("dot") ? value(c, a, b) : null))); M.Add(("ops", "ops all dots swapped", t => everywhere(t, (c, a, b) => c.StartsWith("dot") ? swap(c, a, b) : null))); M.Add(("ops", "ops all sums by value", t => everywhere(t, (c, a, b) => c.StartsWith("dot") ? null : value(c, a, b))));
        foreach (string e in s.body.SelectMany(PLACES3).GroupBy(e => e).Where(g => g.Count() > 1).Select(g => g.Key).ToList()) M.Add(("hold", $"hold {e}", t => held(t, e))); foreach (string x in s.body.Distinct().ToList()) if (WHOLE3.match(x) is { } h && s.decl.Contains($"V3 {h.g(1)};") && h.g(2).StartsWith("*(V3*)")) M.Add(("hold", $"hold not {x.Cut(0, 60)}", t => unheld(t, x)));
        M.Add(("ops", "ops all dots by members", t => everywhere(t, (c, a, b) => c.StartsWith("dot") ? bymember(a, b) : null)));
        foreach (var (a, b) in kin(s)) M.Add(("one", $"one object {a} {b}", t => merged(t, a, b))); M.Add(("inplace", "inplace all", t => inplaced(t, null))); M.Add(("inplace", "inplace none", t => joined(t, null))); foreach (string line in s.body.Distinct()) { string l = line; if (MADE3.Has(line)) M.Add(("inplace", $"inplace {line.Cut(0, 60)}", t => inplaced(t, l))); if (TO3.Has(line)) M.Add(("inplace", $"inplace not {line.Cut(0, 60)}", t => joined(t, l))); }
        foreach (string line in s.body.Distinct()) {
            int n = 0; foreach (var m in CALL3.finditer(line)) { int k = n++; string x = line, w = $"{m.g(1)} {k} in {line.Cut(0, 60)}"; if (value(m.g(1), "", "") is not null) M.Add(("ops", "ops by value " + w, t => nth(t, x, k, value))); if (swap(m.g(1), "", "") is not null) M.Add(("ops", "ops swap " + w, t => nth(t, x, k, swap))); }
            if (WHOLE3.match(line) is { } c && !c.g(1).Contains(" = ")) foreach (string order in new[] { "048", "840" }) {
                string to = c.g(1), from = c.g(2), l = line; static string of(string e, char k) => e.StartsWith("*(V3*)") ? $"(*(V3*){e[6..]}).o{k}" : $"{e}.o{k}"; string all = string.Join(" ", order.Select(k => $"{of(to, k)} = {of(from, k)};"));
                M.Add(("ops", $"ops members {order} {line.Cut(0, 60)}", t => { int i = t.body.ToList().IndexOf(l); return i < 0 ? null : with(t, i, all); }));
            }
        }
        foreach (string d in s.decl) if (re.match(@"V3 (v\d+);$", d) is { } m) { string v = m.g(1), dd = d; M.Add(("ops", "ops block for " + v, t => { if (!t.decl.Contains(dd)) return null; var o = new Own(t, ""); return o.block(v) ? o.done() : null; })); }
        return M;
    }
}
