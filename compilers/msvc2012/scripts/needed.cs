namespace scripts;

/// <summary>needed OUT PROJECT:ADDR|PROJECT@FILE|PROJECT@FILE.jsonl ..: which decisions of a function's source the bytes depend on and the reader gets wrong.  The compiler's own first list of the true source is printed as a text (B); the reader's text (A: the first one, or that of a
/// result file) is laid over it line by line, its variables named after those of B.  Then every differing piece of B is replaced by the reader's, one by one and variable by variable, as long as the compiler makes the same code.  What is left is needed.
/// Works for functions the reader does not solve, so it also shows decisions no step of the reader knows.  A test set: it ranks what to read next, it is never where a rule comes from.
/// runs/low/OUT.json: [[project:address, size, {all, need: [[lines of B, lines of A, line above, instructions that differ with this one replaced, with RC_NDMARKS=1 the decisions that then go another way: [[decision, times, times without it]]]]}]]</summary>
public static class needed {
    static readonly System.Text.RegularExpressions.Regex V = new(@"\bv(\d+)\b"), CAST = new(@"\((?:[suf][1248]|P|B\d+(?:a\d+)?)\)|\*\((?:[suf][1248]|B\d+(?:a\d+)?)\*\)|(?<=\d)(?:u?i64|u)\b"), NEST = new(@"^\{ (.*;)$"), DECL = new(@"^(.*?)\s*\b(v\d+)((?:\[[^\]]*\])?);?$"), OWN = new(@"\b([UL]_v)(\d+)\b");
    sealed class Text { public rcread.Src s = null!; public Dictionary<string, string> type = new(); public List<string> body = []; }
    sealed record Piece(List<string> b, List<string> a, string above) { public bool same => b.SequenceEqual(a); }

    /// <summary>a text with all variables declared at the top: {variable: declaration}, body</summary>
    static Text flat(string t) {
        var x = new Text { s = new(t) }; void decl(string d) { var m = DECL.Match(d.Trim().TrimEnd(';')); if (m.Success) x.type[m.Groups[2].Value] = m.Groups[1].Value + " " + m.Groups[2].Value + m.Groups[3].Value + ";"; }
        foreach (string d in x.s.decl) { string q = d.Trim(); while (q.StartsWith("{")) { x.body.Add("{"); q = q[1..].Trim(); } foreach (string e in q.Split(';')) if (e.Trim().StartsWith("(void)")) x.body.Add(e.Trim() + ";"); else if (e.Trim() != "") decl(e); }
        foreach (string l in x.s.body) { var m = NEST.Match(l); if (m.Success && m.Groups[1].Value.Split(';').Where(q => q.Trim() != "").All(q => DECL.IsMatch(q.Trim()) && !q.Contains('='))) { x.body.Add("{"); foreach (string d in m.Groups[1].Value.Split(';')) if (d.Trim().StartsWith("(void)")) x.body.Add(d.Trim() + ";"); else if (d.Trim() != "") decl(d); } else x.body.Add(l); }
        return x;
    }
    static readonly System.Text.RegularExpressions.Regex FIELD = new(@"&\(\((?:Zu?|Dd)<(\d+)>\*\)((?:\([^()]*\))*)([av]\d+)\)->f"), ELEM = new(@"&\(\(B(\d+)\*\)((?:\([^()]*\))*)([av]\d+)\)\["), TOK = new(@"[A-Za-z_]\w*|\d[\w.+]*|[-+*/%&|^<>=!?~]+|\["), NAMED = new(@"\b(?:cv|mv|fr)<[^<>]*>|\bnp4\b");
    /// <summary>the words of a line without casts, helper names and the way an address is written: only for finding the line of the other text that says the same</summary>
    static List<string> words(string l, bool names) {
        l = FIELD.Replace(l, m => m.Groups[3].Value + (m.Groups[1].Value == "0" ? "" : " + " + m.Groups[1].Value)); l = ELEM.Replace(l, m => m.Groups[3].Value + " + " + m.Groups[1].Value + " * ["); l = NAMED.Replace(CAST.Replace(l, ""), "");
        return TOK.Matches(names ? l : V.Replace(l, "v")).Select(m => m.Value).Where(x => x is not ("[" or "=" or "&" or "*")).ToList();
    }
    static double like(string x, string y, bool names) {
        bool ctl(string l) => l.StartsWith("}") || l.EndsWith("{") || l.StartsWith("return") || l.StartsWith("goto") || l.StartsWith("break") || l.EndsWith(":"); string kind(string l) => !ctl(l) ? "" : System.Text.RegularExpressions.Regex.Match(l, @"^\W*\w*").Value + (l.EndsWith("{") ? "{" : "");
        if (kind(x) != kind(y)) return 0; if (x == y) return 1.5; var a = words(x, names); var b = words(y, names); if (a.Count + b.Count == 0) return 1;
        var n = new Dictionary<string, int>(); foreach (string w in a) n[w] = n.GetValueOrDefault(w) + 1; int c = 0; foreach (string w in b) if (n.GetValueOrDefault(w) > 0) { n[w]--; c++; } return 2.0 * c / (a.Count + b.Count);
    }
    /// <summary>the lines of two texts in pairs that say the same (at least about half of the words agree), in order; what has no partner stands alone: (line of x or -1, line of y or -1)</summary>
    static List<(int, int)> paired(List<string> x, List<string> y, bool names) {
        int n = x.Count, m = y.Count; var D = new double[n + 1, m + 1]; var S = new double[n, m]; for (int i = 0; i < n; i++) for (int j = 0; j < m; j++) { double z = like(x[i], y[j], names); S[i, j] = z < 0.5 ? -9 : z - 0.25; }
        for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) D[i, j] = Math.Max(Math.Max(D[i + 1, j], D[i, j + 1]), S[i, j] + D[i + 1, j + 1]); var o = new List<(int, int)>();
        for (int i = 0, j = 0; i < n || j < m;) if (i < n && j < m && S[i, j] > 0 && D[i, j] == S[i, j] + D[i + 1, j + 1]) o.Add((i++, j++)); else if (i < n && (j == m || D[i, j] == D[i + 1, j])) o.Add((i++, -1)); else o.Add((-1, j++));
        return o;
    }
    /// <summary>blocks that only bound the life of a variable are taken out</summary>
    static void unnested(List<string> b) { for (int i = 0; i < b.Count; i++) if (b[i] == "{") { int d = 1, j = i + 1; for (; j < b.Count; j++) { if (b[j].StartsWith("}")) d--; if (d == 0) break; if (b[j].EndsWith("{")) d++; } if (j < b.Count && b[j] == "}") { b.RemoveAt(j); b.RemoveAt(i--); } } }

    static readonly System.Text.RegularExpressions.Regex EXT = new(@"^extern ""C"" (?:__declspec\(\w+\) )*(.*?)\s*\b(\w+)\s*(\(.*\)|\[.*\])?;$"), SCALAR = new(@"^(?:[su][1248]|P|PC|PR|PCR|PF)$"), PAR = new(@"^(.*?)\s*\b(a\d+)$"), VA = new(@"(?<![&\w.])\b([va]\d+)\b(?!\s*[.\[(])");
    static List<string> split(string l) { var o = new List<string>(); int d = 0, at = 0; for (int i = 0; i < l.Length; i++) { if (l[i] is '(' or '[' or '<') d++; else if (l[i] is ')' or ']' or '>') d--; else if (l[i] == ',' && d == 0) { o.Add(l[at..i].Trim()); at = i + 1; } } if (l[at..].Trim() != "") o.Add(l[at..].Trim()); return o; }
    /// <summary>{name: types of its arguments, null for data} of the functions and the data a text declares</summary>
    static Dictionary<string, List<string>?> declared(IEnumerable<string> head) { var o = new Dictionary<string, List<string>?>(); foreach (string h in head) if (EXT.Match(h) is { Success: true } m) o[m.Groups[2].Value] = m.Groups[3].Value.StartsWith("(") ? split(m.Groups[3].Value[1..^1]) : null; return o; }
    static Dictionary<string, string> formals(string sig) { var o = new Dictionary<string, string>(); int i = sig.IndexOf('('); foreach (string x in split(sig[(i + 1)..sig.LastIndexOf(')')])) if (PAR.Match(x) is { Success: true } m) o[m.Groups[2].Value] = m.Groups[1].Value; o["return"] = System.Text.RegularExpressions.Regex.Replace(sig[..i], @"^extern ""C"" |\s*\w+$", ""); return o; }
    /// <summary>every call of a line whose callee has another name or other argument types over there: the name, each argument cast to the type it has there</summary>
    static string calls(string l, Dictionary<string, string> to, Dictionary<string, List<string>?> there, Dictionary<string, string>? data = null) {
        var b = new System.Text.StringBuilder(); int i = 0;
        while (i < l.Length) {
            if (!(char.IsLetter(l[i]) || l[i] == '_') || i > 0 && (char.IsLetterOrDigit(l[i - 1]) || l[i - 1] == '_')) { b.Append(l[i++]); continue; }
            int e = i; while (e < l.Length && (char.IsLetterOrDigit(l[e]) || l[e] == '_')) e++; string w = l[i..e]; i = e; string n = to.GetValueOrDefault(w, w);
            if (!there.TryGetValue(n, out var A)) { b.Append(w); continue; } if (A is null && data is not null && data.TryGetValue(n, out var dt)) { b.Append($"(*({dt}*)&{n})"); continue; } if (A is null || e >= l.Length || l[e] != '(') { b.Append(n); continue; }
            int d = 0, z = e; for (; z < l.Length; z++) { if (l[z] == '(') d++; else if (l[z] == ')' && --d == 0) break; } var g = split(calls(l[(e + 1)..z], to, there, data));
            b.Append(g.Count == A.Count ? n : w).Append('(').Append(string.Join(", ", g.Select((x, k) => g.Count == A.Count && SCALAR.IsMatch(A[k]) ? $"({A[k]})({x})" : x))).Append(')'); i = z + 1;
        }
        return b.ToString();
    }

    static readonly System.Text.RegularExpressions.Regex CERR = new(@"\((\d+)\) : error (C\d+: [^\r\n]*)");
    public static object? f(Val q) {
        string project = (string)q[0]; long a = int64((string)q[1], 16); var o = new Obj(); long size = 0; object? done() => new Tup(project + ":" + hex(a), size, Val.Of(o));
        bool fixing = Environment.GetEnvironmentVariable("RC_NDFIX") is not null; int lost = 0;
        try {
            levels.turn(project); size = levels.size(project, a); var t = levels.truths(project, [(Val)a])[a];
            if (t.first is null || t.rows != 0) { o["err"] = "no list"; return done(); }
            if (t.first.rows.Any(z => z.op is 0x579 or 0x57d)) { o["err"] = "exception states"; return done(); }
            // RC_NDB=FOLDER: the true text in the reader's style (every harmless property written the reader's way, runs/low/claude/norm.py) in place of the printed list, so that only what matters is left
            string own = Environment.GetEnvironmentVariable("RC_NDB") is { Length: > 0 } nb && System.IO.File.Exists($"{nb}/{hex(a)}.cpp") ? read($"{nb}/{hex(a)}.cpp") : new rcil2c.Printer(t.first).text();
            var B = flat(own); var A = flat(Environment.GetEnvironmentVariable("RC_NDSTAGE") == "B" ? new rcil2c.Printer(rcun.undo(t.opt!)).text() : q[2].IsStr ? (string)q[2] : rcread.start(hex(a))); var fl = t.flags! + ["/w"];
            unnested(B.body); unnested(A.body);
            // the reader's variables get the names of the true ones: by the lines that say the same
            var name = new Dictionary<string, string>();
            for (int go = 0; go < 3; go++) {
                var votes = new Dictionary<string, Dictionary<string, double>>(); void vote(string y, string x, double w) { if (!votes.TryGetValue(y, out var W)) votes[y] = W = new(); W[x] = W.GetValueOrDefault(x) + w; }
                var now = A.body.Select(l => V.Replace(l, m => name.GetValueOrDefault(m.Value, "v9" + m.Groups[1].Value))).ToList();
                foreach (var (i, j) in paired(B.body, now, go > 0)) if (i >= 0 && j >= 0) {
                    var x = V.Matches(B.body[i]).Select(m => m.Value).ToList(); var y = V.Matches(A.body[j]).Select(m => m.Value).ToList(); double w = like(B.body[i], now[j], go > 0); if (x.Count == y.Count) for (int k = 0; k < x.Count; k++) vote(y[k], x[k], w);
                    else if (x.Count > 0 && y.Count > 0 && B.body[i].StartsWith(x[0] + " =") && A.body[j].StartsWith(y[0] + " =")) vote(y[0], x[0], w);
                }
                name.Clear(); var used = new HashSet<string>(); foreach (var (y, x, _) in votes.SelectMany(z => z.Value.Select(w => (z.Key, w.Key, w.Value))).OrderByDescending(z => z.Value)) if (!name.ContainsKey(y) && used.Add(x)) name[y] = x;
            }
            int free = 5000; string call(string v) { if (!name.TryGetValue(v, out var n)) name[v] = n = "v" + free++; return n; }
            // the callees and the data too
            var here = declared(A.s.head); var there = declared(B.s.head); var to = new Dictionary<string, string>(); {
                var votes = new Dictionary<(string, string), int>(); var W = new System.Text.RegularExpressions.Regex(@"\b[A-Za-z_]\w*\b"); var now = A.body.Select(l => V.Replace(l, m => name.GetValueOrDefault(m.Value, m.Value))).ToList();
                foreach (var (i, j) in paired(B.body, now, true)) if (i >= 0 && j >= 0) { var x = W.Matches(B.body[i]).Select(m => m.Value).Where(there.ContainsKey).ToList(); var y = W.Matches(A.body[j]).Select(m => m.Value).Where(here.ContainsKey).ToList(); if (x.Count == y.Count) for (int k = 0; k < x.Count; k++) if ((here[y[k]] is null) == (there[x[k]] is null)) votes[(y[k], x[k])] = votes.GetValueOrDefault((y[k], x[k])) + 1; }
                foreach (var ((y, x), _) in votes.OrderByDescending(z => z.Value)) if (!to.ContainsKey(y) && !there.ContainsKey(y)) to[y] = x;
            }
            string re_(string l) => V.Replace(OWN.Replace(System.Text.RegularExpressions.Regex.Replace(l, @"\bVC(\d+)\b", "WC$1"), m => m.Groups[1].Value + "9" + m.Groups[2].Value), m => call(m.Value));
            var type = A.type.ToDictionary(z => call(z.Key), z => re_(z.Value)); var body = A.body.Select(re_).ToList(); var head = A.s.head.Cut(0, -1).Select(re_).Where(h => EXT.Match(h) is not { Success: true } m || !there.ContainsKey(m.Groups[2].Value)).ToList(); string sigB = B.s.head[-1L], sigA = A.s.head[-1L];
            // a variable or parameter with another type there: read with the cast it has here, set with the cast it has there
            var fa = formals(sigA); var fb = formals(sigB); string? tyA(string v) => v[0] == 'a' ? fa.GetValueOrDefault(v) : type.TryGetValue(v, out var d) ? DECL.Match(d).Groups[1].Value : null; string? tyB(string v) => v[0] == 'a' ? fb.GetValueOrDefault(v) : B.type.TryGetValue(v, out var d) ? DECL.Match(d).Groups[1].Value : null;
            bool other(string v) => tyA(v) is string x && tyB(v) is string y && x != y && SCALAR.IsMatch(x) && SCALAR.IsMatch(y);
            Dictionary<string, string> dtypes(IEnumerable<string> h) { var x = new Dictionary<string, string>(); foreach (string l in h) if (EXT.Match(l) is { Success: true } m && m.Groups[3].Value == "") x[m.Groups[2].Value] = m.Groups[1].Value; return x; }
            var da = dtypes(A.s.head); var db = dtypes(B.s.head); var data = fixing ? da.Where(z => db.TryGetValue(to.GetValueOrDefault(z.Key, z.Key), out var y) && y != z.Value).GroupBy(z => to.GetValueOrDefault(z.Key, z.Key)).ToDictionary(z => z.Key, z => z.First().Value) : null;
            string fit(string l) {
                l = calls(l, to, there, data); var m = System.Text.RegularExpressions.Regex.Match(l, @"^([va]\d+) = (.*);$"); string set = ""; if (m.Success && other(m.Groups[1].Value)) { set = $"{m.Groups[1].Value} = ({tyB(m.Groups[1].Value)})("; l = m.Groups[2].Value; }
                else if (m.Success) { set = m.Groups[1].Value + " = "; l = m.Groups[2].Value + ";"; } else if (l.StartsWith("return ") && fa["return"] != fb["return"] && SCALAR.IsMatch(fb["return"])) { set = $"return ({fb["return"]})("; l = l[7..].TrimEnd(';'); }
                l = VA.Replace(l, z => other(z.Value) ? $"(({tyA(z.Value)}){z.Value})" : z.Value); return set + l + (set.EndsWith("(") ? ");" : "");
            }
            body = body.Select(fit).ToList();
            // the lines of the reader that do not compile between the types of the source get the cast the compiler asks for; what still does not is left out (lost)
            if (fixing) {
                for (int go = 0; go < 8; go++) {
                    var L = new List<string>(); var h0 = new HashSet<string>(); foreach (string h in B.s.head.Cut(0, -1).Concat(head)) if (h0.Add(h)) L.Add(h); L.Add(sigB); L.Add("{"); foreach (string v in type.Keys.Concat(B.type.Keys).Distinct()) L.Add("    " + (B.type.TryGetValue(v, out var d) ? d : type[v])); int at = L.Count; var full = string.Join("\n", L.Concat(body.Select(l => "    " + l))) + "\n}\n"; at = full.Split('\n').Length - 2 - body.Sum(l => l.Split('\n').Length);
                    var bad = new Dictionary<int, string>(); foreach (System.Text.RegularExpressions.Match m in CERR.Matches(rccl.compile_text(full, fl).@out ?? "")) { int n = int.Parse(m.Groups[1].Value) - 1 - at; int k = 0; for (; k < body.Count && n >= body[k].Split('\n').Length; k++) n -= body[k].Split('\n').Length; if (n >= 0 && k < body.Count) bad.TryAdd(k, m.Groups[2].Value.Replace("N0_::", "")); }
                    if (bad.Count == 0) break;
                    foreach (var (k, why) in bad) {
                        var m = System.Text.RegularExpressions.Regex.Match(why, @"^C2440: '(=|type cast|initializing|return)' : cannot convert from '(\w+)' to '(\w+)'"); var e = System.Text.RegularExpressions.Regex.Match(body[k], @"^(.*?[^=!<>]) = (.*);$");
                        if (go < 6 && m.Success && m.Groups[1].Value == "=" && e.Success && SCALAR.IsMatch(m.Groups[3].Value) && SCALAR.IsMatch(m.Groups[2].Value) && !e.Groups[2].Value.StartsWith("(" + m.Groups[3].Value + ")(")) body[k] = $"{e.Groups[1].Value} = ({m.Groups[3].Value})({e.Groups[2].Value});";
                        else if (go < 6 && m.Success && e.Success && SCALAR.IsMatch(m.Groups[3].Value) && System.Text.RegularExpressions.Regex.IsMatch(e.Groups[2].Value, @"^\(?\w*\)?v\d+$")) body[k] = $"{e.Groups[1].Value} = *({m.Groups[3].Value}*)&{System.Text.RegularExpressions.Regex.Match(e.Groups[2].Value, @"v\d+$").Value};";
                        else if (body[k].EndsWith(";") && !body[k].Contains("goto") && !body[k].StartsWith("}")) { body[k] = ";"; lost++; }
                    }
                }
                o["lost"] = (long)lost;
            }
            var P = new List<Piece>(); string above = ""; List<string> lb = [], la = []; void flush() { if (lb.Count + la.Count > 0) P.Add(new(lb, la, above)); (lb, la) = ([], []); }
            foreach (var (i, j) in paired(B.body, body, true)) { if (i >= 0 && j >= 0) { flush(); P.Add(new([B.body[i]], [body[j]], above)); above = B.body[i]; } else if (i >= 0) lb.Add(B.body[i]); else la.Add(body[j]); }
            flush();
            var T = B.type.Keys.Where(v => type.TryGetValue(v, out var d) && d != B.type[v]).ToList();                 // the same variable, another type
            string made(HashSet<int> of, HashSet<string> types, bool sig) {                                            // of: the pieces taken from the reader
                var L = new List<string>(); for (int k = 0; k < P.Count; k++) L.AddRange(of.Contains(k) ? P[k].a : P[k].b);
                var u = L.SelectMany(l => V.Matches(l).Select(m => m.Value)).ToHashSet(); var b = new System.Text.StringBuilder(); var had = new HashSet<string>();
                foreach (string h in B.s.head.Cut(0, -1)) { had.Add(h); b.Append(h).Append('\n'); } foreach (string h in head) if (had.Add(h)) b.Append(h).Append('\n'); b.Append(sig ? sigA : sigB).Append("\n{\n");
                foreach (string v in u.OrderBy(v => int64(v[1..]))) if (types.Contains(v) || !B.type.ContainsKey(v) ? type.TryGetValue(v, out var d) : B.type.TryGetValue(v, out d)) b.Append("    ").Append(d).Append('\n');
                foreach (string l in L) b.Append("    ").Append(l).Append('\n'); return b.Append("}\n").ToString();
            }
            rcprint.Code? aim = null; var none = new HashSet<int>();
            List<int> test(List<string> X) {                                                                           // -> differing instructions of each text, -1: does not compile, 0: the same code
                var r = Enumerable.Repeat(-1, X.Count).ToList(); foreach (var part in Enumerable.Range(0, X.Count).Chunk(100)) foreach (var (obj, nm) in rcbatch.objects(new Lst<(Val, string, long, long)>(part.Select(k => ((Val)(long)k, X[k], a, size))), fl, new())) foreach (var (k, n) in nm.Items) {
                    var c = rcprint.codebytes(obj, n); if (c is null) continue; aim ??= c; if (rcprint.same_code(aim, c)) { r[(int)(long)k] = 0; continue; }
                    var x = rcprint.dis(aim); var y = rcprint.dis(c); long d = 0; foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(x, y, autojunk: false).get_opcodes()) if (tag != "equal") d += Math.Max(i2 - i1, j2 - j1); r[(int)(long)k] = (int)Math.Max(1, d);
                }
                return r;
            }
            if (Environment.GetEnvironmentVariable("RC_NDTEXT") is string dump) System.IO.File.WriteAllText(dump + "_" + hex(a) + ".cpp", made(none, [], false));
            if (test([made(none, [], false)])[0] != 0) { o["err"] = "the printed text does not compile with its variables at the top"; return done(); }
            // RC_NDFIX=SECONDS: the other way round.  From the reader's text on, every piece, variable and stretch of the source is taken over alone; what brings the code nearer stays.  fix: [[instructions gained, cause, lines of B, lines of A]], from and to: instructions that differ before and after
            if (Environment.GetEnvironmentVariable("RC_NDFIX") is string secs) {
                double end = time() + double.Parse(secs, System.Globalization.CultureInfo.InvariantCulture); var cur = Enumerable.Range(0, P.Count).Where(k => !P[k].same).ToHashSet(); var ct = new HashSet<string>(T); bool cs = sigA != sigB; int now = -1; { var W = new List<(HashSet<string>, bool)> { (new(T), cs), (new(T), false), ([], cs), ([], false) }; var r0 = test(W.Select(w => made(cur, w.Item1, w.Item2)).ToList()); int i = Enumerable.Range(0, 4).Where(k => r0[k] >= 0).OrderBy(k => r0[k]).DefaultIfEmpty(0).First(); now = r0[i]; (ct, cs) = W[i]; } if (Environment.GetEnvironmentVariable("RC_NDTEXT") is string dm) System.IO.File.WriteAllText(dm + "_all_" + hex(a) + ".cpp", made(cur, ct, cs)); o["from"] = (long)now; var fix = new Lst<Val>(); if (now < 0) { o["err"] = "the reader's text with the names of the source does not compile"; return done(); }
                HashSet<string> of(IEnumerable<int> K, bool mine) => K.SelectMany(k => mine ? P[k].b : P[k].b.Concat(P[k].a)).SelectMany(l => V.Matches(l).Select(m => m.Value)).ToHashSet();
                while (now > 0 && time() < end) {
                    var U = new List<(List<int> k, List<string> t, bool s)>(); var D = cur.Order().ToList(); var had = new HashSet<string>(); void put(List<int> K, IEnumerable<string> t, bool sg) { var t1 = t.Where(ct.Contains).Order(StringComparer.Ordinal).ToList(); if (K.Count + t1.Count + (sg ? 1 : 0) > 0 && had.Add(string.Join(",", K) + "|" + string.Join(",", t1) + sg)) U.Add((K, t1, sg)); }
                    foreach (int k in D) { put([k], [], false); put([k], of([k], true), false); } foreach (string v in ct) put([], [v], false); if (cs) put([], [], true);
                    foreach (string v in B.type.Keys.Concat(type.Keys).Distinct()) { var K = D.Where(k => of([k], false).Contains(v)).ToList(); if (K.Count is > 0 and < 30) { put(K, [v], false); put(K, of(K, true), false); } }
                    for (int w = 2; w <= 6; w++) for (int i = 0; i + w <= D.Count; i++) { var K = D.GetRange(i, w); put(K, of(K, true), false); if (w < 4) put(K, [], false); }
                    string after((List<int> k, List<string> t, bool s) u) => made(cur.Except(u.k).ToHashSet(), ct.Except(u.t).ToHashSet(), cs && !u.s); var r = test(U.Select(after).ToList());
                    var good = Enumerable.Range(0, U.Count).Where(i => r[i] >= 0 && r[i] < now).OrderBy(i => r[i] + 0.4 * (U[i].k.Count + U[i].t.Count)).ToList(); if (good.Count == 0) break; bool any = false;
                    foreach (int i in good.Take(25)) {
                        var u = U[i]; u.k = u.k.Where(cur.Contains).ToList(); u.t = u.t.Where(ct.Contains).ToList(); if (u.k.Count + u.t.Count == 0 && !(u.s && cs)) continue; int d = any ? test([after(u)])[0] : r[i]; if (d < 0 || d >= now) continue;
                        Val lines1(IEnumerable<string> L) => Val.Of(new Lst<Val>(L.Take(14).Select(l => (Val)l.Cut(0, 300)))); string why = u.k.Count == 0 ? u.s ? "signature" : "type of a variable" : string.Join(" + ", u.k.Select(k => kind(P[k])).Distinct().Order(StringComparer.Ordinal).Take(3));
                        fix.Add(Val.Of(new Lst<Val> { (long)(now - d), why, lines1(u.k.Count > 0 ? u.k.SelectMany(k => P[k].b.Append("--")) : u.t.Select(v => B.type.GetValueOrDefault(v, ""))), lines1(u.k.Count > 0 ? u.k.SelectMany(k => P[k].a.Append("--")) : u.t.Select(v => type.GetValueOrDefault(v, ""))) }));
                        cur.ExceptWith(u.k); ct.ExceptWith(u.t); if (u.s) cs = false; now = d; any = true; if (now == 0 || time() > end) break;
                    }
                    if (!any) break;
                }
                o["to"] = (long)now; o["fix"] = Val.Of(fix); return done();
            }
            var S = Enumerable.Range(0, P.Count).Where(k => !P[k].same).ToHashSet(); var took = new HashSet<int>(); var tt = new HashSet<string>(); bool ts = false; o["all"] = (long)(S.Count + T.Count); o["lines"] = (long)B.body.Count;
            var eff = new Dictionary<int, int>();
            // units that are tried together: a piece, a type, the signature; then everything that names one variable
            List<(List<int> k, List<string> t, bool s)> units(bool wide) {
                var U = new List<(List<int>, List<string>, bool)>();
                if (!wide) { U.AddRange(S.Where(k => !took.Contains(k)).Order().Select(k => (new List<int> { k }, new List<string>(), false))); U.AddRange(T.Where(v => !tt.Contains(v)).Select(v => (new List<int>(), new List<string> { v }, false))); if (sigA != sigB && !ts) U.Add(([], [], true)); }
                else foreach (string v in B.type.Keys.Concat(type.Keys).Distinct()) { var K = S.Where(k => !took.Contains(k) && P[k].b.Concat(P[k].a).Any(l => V.Matches(l).Any(m => m.Value == v))).ToList(); if (K.Count > 1 || K.Count == 1 && T.Contains(v) && !tt.Contains(v)) U.Add((K, T.Contains(v) && !tt.Contains(v) ? [v] : [], false)); }
                return U;
            }
            string with(IEnumerable<(List<int> k, List<string> t, bool s)> U) => made(took.Concat(U.SelectMany(u => u.k)).ToHashSet(), tt.Concat(U.SelectMany(u => u.t)).ToHashSet(), ts || U.Any(u => u.s));
            void take(IEnumerable<(List<int> k, List<string> t, bool s)> U) { foreach (var u in U) { took.UnionWith(u.k); tt.UnionWith(u.t); ts |= u.s; } }
            for (int round = 0; round < 6; round++) {
                bool any = false;
                foreach (bool wide in new[] { false, true }) {
                    var U = units(wide); if (U.Count == 0) continue; var r = test(U.Select(u => with([u])).ToList());
                    if (!wide) for (int n = 0; n < U.Count; n++) if (U[n].k.Count == 1) eff[U[n].k[0]] = r[n];
                    var good = U.Where((u, n) => r[n] == 0).ToList();
                    void all(List<(List<int>, List<string>, bool)> G) { if (G.Count == 0) return; if (test(new List<string> { with(G) })[0] == 0) { take(G); any = true; return; } if (G.Count == 1) return; all(G.GetRange(0, G.Count / 2)); all(G.GetRange(G.Count / 2, G.Count - G.Count / 2)); }
                    all(good);
                }
                if (!any) break;
            }
            // what has to change together: the rest in stretches of the text, halves first, then smaller ones; a stretch is taken, or everything but the stretch
            for (int go = 0; go < 40; go++) {
                var D = S.Where(k => !took.Contains(k)).Order().Select(k => (new List<int> { k }, new List<string>(), false)).ToList(); int first(string v) { int n = D.FindIndex(u => u.Item1.Count > 0 && P[u.Item1[0]].b.Concat(P[u.Item1[0]].a).Any(l => V.Matches(l).Any(m => m.Value == v))); return n < 0 ? D.Count : n; }
                foreach (string v in T.Where(v => !tt.Contains(v))) { int n = first(v); if (n < D.Count) { D[n].Item2.Add(v); } else D.Add(([], [v], false)); } if (sigA != sigB && !ts) D.Insert(0, ([], [], true)); if (D.Count < 2) break; bool any = false;
                for (int n = 2; n < 2 * D.Count && !any; n *= 2) {
                    int z = Math.Max(1, (D.Count + n - 1) / n); var G = new List<List<(List<int>, List<string>, bool)>>(); for (int i = 0; i < D.Count; i += z) { var c = D.GetRange(i, Math.Min(z, D.Count - i)); G.Add(D.Except(c).ToList()); if (z > 1) G.Add(c); if (z > 1 && i + z + z / 2 <= D.Count) G.Add(D.GetRange(i + z / 2, z)); }
                    if (z == 1) for (int w = 2; w <= 6; w++) for (int i = 0; i + w <= D.Count; i++) G.Add(D.GetRange(i, w)); G = G.Where(g => g.Count > 0).OrderByDescending(g => g.Count).ToList(); var q1 = test(G.Select(g => with(g)).ToList()); int hit = q1.IndexOf(0); if (hit >= 0) { take(G[hit]); any = true; }
                }
                if (!any) break;
            }
            var need = new Lst<Val>(); Val lines(IEnumerable<string> L) => Val.Of(new Lst<Val>(L.Take(14).Select(l => (Val)l.Cut(0, 300))));
            // RC_NDMARKS=1: which decisions of the compiler go another way without this piece (the proven model from the optimizer on, as in `decisions`; the marks have no order in time)
            var ground = Environment.GetEnvironmentVariable("RC_NDMARKS") == "1" ? decisions.marks(made(took, tt, ts), fl, "rt_fn", out _) : null; if (ground is not null) o["marks"] = (long)ground.Count;
            Val turned(int k) {
                if (ground is null || eff.GetValueOrDefault(k, -1) <= 0) return Val.None; var M = decisions.marks(made([.. took, k], tt, ts), fl, "rt_fn", out string e); if (M is null || e != "") return Val.None;
                return Val.Of(new Lst<Val>(ground.Keys.Union(M.Keys).Where(x => ground.GetValueOrDefault(x) != M.GetValueOrDefault(x)).Order(StringComparer.Ordinal).Select(x => Val.Of(new Lst<Val> { x, ground.GetValueOrDefault(x), M.GetValueOrDefault(x) }))));
            }
            foreach (int k in S.Where(k => !took.Contains(k)).Order()) need.Add(Val.Of(new Lst<Val> { lines(P[k].b), lines(P[k].a), P[k].above, (long)eff.GetValueOrDefault(k, -1), turned(k) }));
            foreach (string v in T.Where(v => !tt.Contains(v))) need.Add(Val.Of(new Lst<Val> { lines([B.type[v]]), lines([type[v]]), "declaration", -2L })); if (sigA != sigB && !ts) need.Add(Val.Of(new Lst<Val> { lines([sigB]), lines([sigA]), "signature", -2L }));
            o["need"] = Val.Of(need); o["B"] = made(took, tt, ts);
            // RC_NDKINDS=1: everything right but one cause, with all its places at once: {cause: [places, instructions that differ then, places that had to be left out because the text does not compile with them]}
            if (Environment.GetEnvironmentVariable("RC_NDKINDS") == "1") {
                var K = new Obj(); foreach (var g in S.Where(k => !took.Contains(k)).GroupBy(k => kind(P[k])).OrderBy(g => g.Key, StringComparer.Ordinal)) {
                    var U = g.Order().ToList(); HashSet<string> seen(IEnumerable<int> L) => L.SelectMany(k => P[k].b.Concat(P[k].a)).SelectMany(l => V.Matches(l).Select(m => m.Value)).Where(T.Contains).ToHashSet(); int left = 0;
                    int turn1(List<int> L) { var x = seen(L); var only = x.Where(v => !Enumerable.Range(0, P.Count).Any(k => !L.Contains(k) && P[k].b.Any(l => V.Matches(l).Any(m => m.Value == v)))); return test([made([.. took, .. L], [.. tt, .. x], ts), made([.. took, .. L], [.. tt, .. only], ts), made([.. took, .. L], tt, ts)]).Where(r => r >= 0).DefaultIfEmpty(-1).Min(); }
                    var good = new List<int>(); int rows = turn1(U); if (rows < 0) { void add(List<int> L) { if (L.Count == 0) return; int r = turn1([.. good, .. L]); if (r >= 0) { good.AddRange(L); rows = r; return; } if (L.Count == 1) { left++; return; } add(L.GetRange(0, L.Count / 2)); add(L.GetRange(L.Count / 2, L.Count - L.Count / 2)); } add(U); }
                    K[g.Key] = Val.Of(new Lst<Val> { (long)U.Count, (long)rows, (long)left });
                }
                o["kinds"] = Val.Of(K);
            }
        } catch (Exception e) { o["err"] = errname(e) + " " + e.Message.Cut(0, 160); }
        return done();
    }
    static readonly System.Text.RegularExpressions.Regex K_ELEM = new(@"\(\(B\d+(?:a\d+)?\*\)[^;]*?\)?\[(?!\d+\])"), K_ELEMC = new(@"\(\(B\d+(?:a\d+)?\*\)[^;]*?\)?\[\d+\]"), K_WHOLE = new(@"(?<![&\w])\*\(B\d+(?:a\d+)?\*\)"), K_MEMBER = new(@"\bv\d+(?:\.\w+)*\.[om]\w+"), K_VEC = new(@"_mm_|__m128"), K_JUMP = new(@"\b(?:goto|return|break|continue|else)\b|^L\d+:|^if \(", System.Text.RegularExpressions.RegexOptions.Multiline), K_LOOP = new(@"\b(?:for|while|do)\b"), K_BOOL = new(@"&&|\|\||\?"), K_BODY = new(@"\bh\d+\("), K_LOAD = new(@"\*\([suf][1248]\*\)"), K_CALLS = new(@"\b(?:FUN_|mv|cv|kk)\w*|->v\("), K_ADDROF = new(@"&v\d+");
    /// <summary>the cause of a differing piece, by the first thing the two sides do not both have; for a ranking only</summary>
    static string kind(Piece p) {
        string b = string.Join("\n", p.b), a = string.Join("\n", p.a); int n(System.Text.RegularExpressions.Regex r, string t) => r.Matches(t).Count; string v = K_VEC.IsMatch(b + a) ? "vec " : "";
        if (K_LOOP.IsMatch(b + a) || (b + a).Contains("switch") || (b + a).Contains("case ")) return "loops, switches"; if (K_BODY.IsMatch(b)) return "inlined body as a function"; if (K_BOOL.IsMatch(b) != K_BOOL.IsMatch(a)) return "&& || ?: against branches"; if (K_JUMP.IsMatch(b + a)) return "order of blocks, jumps";
        if (n(K_WHOLE, b) != n(K_WHOLE, a)) return v + "whole struct copied or passed"; if (n(K_ELEM, b) != n(K_ELEM, a)) return v + "element with a running index"; if (n(K_ELEMC, b) != n(K_ELEMC, a)) return v + "element with a fixed index";
        if (n(K_MEMBER, b) != n(K_MEMBER, a)) return v + "member against plain variable"; if (n(K_ADDROF, b) != n(K_ADDROF, a)) return v + "address of a variable"; if (b == "") return v + "only the reader has the lines"; if (a == "") return v + "only the source has the lines"; if (n(K_LOAD, b) != n(K_LOAD, a)) return v + "load repeated or kept";
        int x = V.Matches(b).Select(m => m.Value).Distinct().Count(), y = V.Matches(a).Select(m => m.Value).Distinct().Count(); return v + (x != y ? "value named or repeated" : "expression written another way");
    }
    public static void main(Lst<string> argv) {
        var W = new List<object?>(); foreach (string x in argv.Cut(1)) {
            if (x.Contains('@')) { var p = x.SplitBy("@", 1); foreach (string l in System.IO.File.ReadLines(p[1])) { if (l.Trim() == "") continue; if (p[1].EndsWith(".jsonl")) { var r = Json.loads(l).As<Obj>()!; if (r.Get("text").IsStr && r.Get("rows") != 0) W.Add(new Tup(p[0], r.Str("addr"), r.Str("text"))); } else W.Add(new Tup(p[0], l.Trim().SplitBy(" ")[0], Val.None)); } }
            else { var p = x.SplitBy(":"); W.Add(new Tup(p[0], p[1], Val.None)); }
        }
        heavy.turn(); double t0 = time(); var R = Pool.map("scripts.needed.f", W, game.procs).ToLst(); Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json"));
        foreach (var r in R) { var d = r[2].As<Obj>()!; print((string)r[0], (long)r[1], d.Has("err") ? d.Str("err") : $"differences {(long)d["all"]}, needed {d["need"].As<Lst<Val>>()!.Count} of {(long)d["lines"]} lines"); } print($"{time() - t0:0} s");
    }
}
