/// <summary>rcargs: the values handed to an expanded function that sets members.
///
/// `v.set(p->x, p->y, p->z)` or a constructor with such parameters: `ActualsToFormals` 10060930 puts an argument in the place of its parameter only when nothing in the body changes it, and memory is not told apart there: every store of the body rules out an
/// argument that reads memory.  Such an argument becomes a nameless variable, and these are set directly behind the insertion point, the last parameter first (rc_passes 73.2, 73.3).  Then the body stores them in its own order.
/// In the bytes: all reads of a group of neighbouring members stand in front of the first store of the group.  Named variables look the same (`x = q->x; y = q->y; p->x = x; p->y = y;`), only the order of the reads is another one: a choice, tried by the search.
/// The lifter prints the reads in the order the scheduler left them, and the one next to its store without a variable; here they get the order of the list back.</summary>
public static class rcargs {
    static readonly Rx STORE = re.compile(@"^(\*\((s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|P)\*\).+?|v\d+\.(?:o\d+|m\d+_\w+?_\d+\.f)) = (?!=)(.+);$"), DEF = re.compile(@"^(v\d+) = (?!=)(.+);$"), BASE = re.compile(@"^\((.+) \+ (-?\d+)i64\)$"), VARS = re.compile(@"\bv\d+\b"), LOOSE = re.compile(@"^(?:s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|P) (v\d+);$");
    static long bytes(string t) => t == "P" ? 8 : t[1] - '0';
    sealed record Put(int at, int read, string to, string b, long k, long n, string type, string e, string v);

    /// <summary>base, offset, size, type of a place that is written; a frame object is the base "@v"</summary>
    static (string b, long k, long n, string t)? place(string x, string t) {
        if (rcwhole.FIELD.match(x) is { } f) { if (on(f[3])) { string c = f.g(3); long n = int64(f.g(4)); return n is not (1 or 2 or 4 or 8) ? null : ("@" + f.g(1), int64(f.g(2)), n, (c == "5" ? "f" : c == "2" ? "u" : "s") + n); } return null; }
        string e = x[(t.Length + 4)..]; int cast = 0; while (e.StartsWith("(s8)(") && close(e, 4) == e.Length - 1 && cast++ < 4) e = e[4..];
        if (e.StartsWith("(") && close(e, 0) == e.Length - 1 && BASE.match(e) is { } m) return (m.g(1), int64(m.g(2)), bytes(t), t);
        return (e, 0, bytes(t), t);
    }
    static int close(string e, int i) { int d = 0; for (int j = i; j < e.Length; j++) if (e[j] == '(') d++; else if (e[j] == ')' && --d == 0) return j; return -1; }
    static bool reads(string e) => e.Contains("*(") || e.Contains("DAT_") || e.Contains(".o") || e.Contains(".f");
    static bool edge(string x) => x.EndsWith("{") || x.StartsWith("}") || x.StartsWith("goto ") || x.EndsWith(":") || x.EndsWith(": ;") || x.StartsWith("return") || x.StartsWith("if ") || x.StartsWith("while ") || x.StartsWith("do ") || x is "break;" or "continue;";

    /// <summary>how: "m" stores through pointers only, "f" objects of the frame as well</summary>
    public static rcread.Src? values(rcread.Src s, string how = "m") {
        rcread.Src o = s; bool any = false;
        for (int round = 0; round < 40; round++) { var n = one(o, how); if (n is null) break; o = n; any = true; }
        return any ? o : null;
    }
    static rcread.Src? one(rcread.Src s, string how) {
        var B = s.body; var loose = s.decl.Select(d => LOOSE.match(d)).Where(m => m is not null).Select(m => m!.g(1)).ToHashSet();
        Dictionary<string, int> uses = new(), sets = new(); foreach (string x in B) { foreach (var m in VARS.finditer(x)) uses[m.g(0)] = uses.GetValueOrDefault(m.g(0)) + 1; if (DEF.match(x) is { } d) sets[d.g(1)] = sets.GetValueOrDefault(d.g(1)) + 1; }
        rcmem.Ctx? ctx = null;
        for (int i = 0; i < B.Count;) {
            if (edge(B[i])) { i++; continue; }
            int j = i; while (j < B.Count && !edge(B[j])) j++;
            var def = new Dictionary<string, int>(); var P = new List<Put>();
            for (int n = i; n < j; n++) {
                if (STORE.match(B[n]) is { } m && place(m.g(1), on(m[2]) ? m.g(2) : "") is { } p && (how == "f" || p.b[0] != '@')) {
                    string e = m.g(3), v = ""; int r = n;
                    if (Regexp.VAR.IsMatch(Regexp.bare(e)) && Regexp.bare(e) is var w && loose.Contains(w) && uses[w] == 2 && sets.GetValueOrDefault(w) == 1 && def.TryGetValue(w, out int at) && DEF.match(B[at]) is { } q && reads(q.g(2))) { v = w; r = at; }
                    P.Add(new(n, r, m.g(1), p.b, p.k, p.n, p.t, e, v));
                }
                if (DEF.match(B[n]) is { } d) def[d.g(1)] = n;
            }
            foreach (var g in P.GroupBy(x => (x.b, x.n))) {
                var S = g.OrderBy(x => x.k).ThenBy(x => x.at).ToList();
                for (int a = 0; a < S.Count; a++) {
                    int b = a; while (b + 1 < S.Count && S[b + 1].k == S[b].k + S[b].n && b - a < 15 && ahead(S.GetRange(a, b + 2 - a))) b++;
                    if (b == a) continue; var G = S.GetRange(a, b + 1 - a); a = b;
                    if (G.All(x => x.v == "") || !proof(G) || done(G)) continue;
                    ctx ??= new rcmem.Ctx(s.head, B, s.decl) { wide = (v, o) => rcwhole.member(s, v, o) };
                    var L = G.SelectMany(x => x.v == "" ? new[] { x.at } : new[] { x.read, x.at }).Distinct().Order().ToList(); int to = -1;
                    foreach (int t in new[] { L[0], L[^1] }) { bool ok = true; foreach (int z in L) for (int y = Math.Min(z, t); y <= Math.Max(z, t) && ok; y++) if (!L.Contains(y) && rcmem.clash(B[z], B[y], ctx)) ok = false; if (ok) { to = t; break; } }
                    if (to < 0) continue;
                    return put(s, G, L, to);
                }
            }
            i = j;
        }
        return null;
    }
    static bool needs(Put x) => x.v != "" || reads(x.e);
    /// <summary>every read of the group stands in front of its first store</summary>
    static bool ahead(List<Put> G) { int first = G.Min(x => x.at); return G.All(x => !needs(x) || x.read <= first) && G.All(x => x.e.Length < 400); }
    /// <summary>a read stands in front of the store of another member that is written before its own</summary>
    static bool proof(List<Put> G) => G.Any(x => x.v != "" && G.Any(y => y != x && y.at > x.read && y.at < x.at));
    static bool done(List<Put> G) { var R = G.Where(needs).ToList(); return G.Zip(G.Skip(1)).All(z => z.First.at < z.Second.at) && R.All(x => x.v != "") && R.Zip(R.Skip(1)).All(z => z.First.read > z.Second.read); }

    static rcread.Src put(rcread.Src s, List<Put> G, List<int> L, int to) {
        var o = s.copy(); var N = new Lst<string>(); var name = new Dictionary<Put, string>();
        foreach (var x in Enumerable.Reverse(G)) if (needs(x)) {
            if (x.v != "") { name[x] = x.e; N.Add(s.body[x.read]); continue; }
            string w = o.@new(); o.decl.Add($"{x.type} {w};"); name[x] = w; N.Add($"{w} = {x.e};");
        }
        foreach (var x in G) N.Add($"{x.to} = {name.GetValueOrDefault(x, x.e)};");
        var B = new Lst<string>(); var gone = L.ToHashSet(); for (int n = 0; n < s.body.Count; n++) { if (n == to) foreach (string x in N) B.Add(x); if (!gone.Contains(n)) B.Add(s.body[n]); }
        o.body = B; return o;
    }
    static class Regexp {
        public static readonly System.Text.RegularExpressions.Regex VAR = new(@"^v\d+$"); static readonly System.Text.RegularExpressions.Regex CAST = new(@"^\((?:[suf][1248]|P)\)(v\d+)$");
        public static string bare(string e) => CAST.Match(e) is { Success: true } m ? m.Groups[1].Value : e;
    }
}
