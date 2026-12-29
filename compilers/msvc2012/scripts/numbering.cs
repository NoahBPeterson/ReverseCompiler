namespace scripts;

/// <summary>numbering FILE.jsonl [COUNT ..]: exact texts with that many unused variables in front of the others. Only the numbers of the variables change (SymMakeSym); they go into the sort keys of
/// commutative operations (OptLeftWeightTree 100abf60), into the order of candidates and into ties. How many texts stay exact says how much of a function hangs on numbers the bytes do not show</summary>
public static class numbering {
    public static void main(Lst<string> argv) {
        bool eat = argv.Contains("eat"); if (eat) argv.Remove("eat");          // n calls of an inline function that does nothing: the inliner (100969c0) makes and frees variables for each, later temporaries take those numbers
        bool open = argv.Contains("open"); if (open) argv.Remove("open");                    // texts that are not exact: how far do the rows move
        var K = argv.Count > 1 ? argv.Skip(1).Select(long.Parse).ToList() : [0L, 1, 2, 3, 5, 8, 13, 21];
        var R = lines(argv[0]).Select(l => Json.loads(l).As<Obj>()!).Where(r => on(r.Get("text")) && on(r.Get("flags")) && r.Get("rows") is { } q && (open ? q != 0 : q == 0)).ToList();
        heavy.turn(); var by = new Dictionary<string, List<(int, long, long)>>(); var T = new List<string>(); var F0 = new List<Lst<string>>();
        for (int i = 0; i < R.Count; i++) {
            var fl = R[i]["flags"].IsStr ? R[i].Str("flags").Words() : R[i].List("flags").Select(f => (string)f).ToLst(); string key = string.Join(" ", fl); if (!by.ContainsKey(key)) { by[key] = []; T.Add(key); F0.Add(fl); }
            foreach (long k in K) by[key].Add((i, k, R[i].Long("size")));
        }
        var got = new Dictionary<(int, long), long?>();
        for (int g = 0; g < T.Count; g++) {
            var items = new Lst<(Val, string, long, long)>(); int n = 0; var where = new List<(int, long)>();
            foreach (var (i, k, size) in by[T[g]]) {
                string t = R[i].Str("text"); int at = t.IndexOf("rt_fn("); at = t.IndexOf("\n{", at) + 2; string more = string.Concat(Enumerable.Range(0, (int)Math.Max(k, 0)).Select(j => $"\n    s4 unused{j};"));
                items.Add((n++, eat ? eaten(t, at, k) : k < 0 ? other(t, at, k) : t[..at] + more + t[at..], int64(R[i].Str("addr"), 16), size)); where.Add((i, k));
            }
            var Q = rcbatch.run(items, F0[g]); for (int j = 0; j < n; j++) got[where[j]] = Q[j].ok == true ? Q[j].rows : null;
        }
        static string eaten(string t, int at, long k) {
            if (k <= 0) return t; int f = t.LastIndexOf("rt_fn(", at); var a = System.Text.RegularExpressions.Regex.Match(t[f..at], @"\b(?:s8|u8|s4|u4|P|PC|PR|PCR) (a\d+)\b"); if (!a.Success) return t; int p = at; while (p < t.Length && t[p] == '\n') { int e = t.IndexOf('\n', p + 1); if (!System.Text.RegularExpressions.Regex.IsMatch(t[(p + 1)..e], @"^    [^=()]*;$")) break; p = e; }
            int line = t.LastIndexOf('\n', f) + 1; return t[..line] + "__forceinline void eat(s8 a) { s8 b = a + 1; s8 c = b * 3; }\n" + t[line..p] + string.Concat(Enumerable.Repeat($"\n    eat((s8){a.Groups[1].Value});", (int)k)) + t[p..];
        }
        // counts below 0: the declarations at the top in another order. -1 the other way round, -2 the second half first, -3 an unused variable behind each, -4 two behind every second one
        static string other(string t, int at, long k) {
            var L = new List<string>(); int p = at; while (p < t.Length && t[p] == '\n') { int e = t.IndexOf('\n', p + 1); string l = t[(p + 1)..e]; if (!System.Text.RegularExpressions.Regex.IsMatch(l, @"^    \w[\w ]*\*? ?v\d+;$")) break; L.Add(l); p = e; }
            if (L.Count < 2) return t; int h = L.Count / 2, u = 0;
            IEnumerable<string> M = k switch { -1 => Enumerable.Reverse(L), -2 => L.Skip(h).Concat(L.Take(h)), -3 => L.SelectMany(l => new[] { l, $"    s4 unused{u++};" }), _ => L.SelectMany((l, i) => i % 2 == 0 ? new[] { l } : [l, $"    s4 unused{u++};", $"    s4 unused{u++};"]) };
            return t[..at] + string.Concat(M.Select(l => "\n" + l)) + t[p..];
        }
        if (open) {
            int same = 0, less = 0, more = 0; for (int i = 0; i < R.Count; i++) { var v = K.Select(k => got[(i, k)]).Where(x => x is not null).Select(x => x!.Value).ToList(); if (got[(i, K[0])] is not { } base0 || v.Count == 0) continue; long lo = v.Min(), hi = v.Max(); if (lo == hi) same++; else { if (lo < base0) less++; else more++; print($"  {R[i].Str("addr")} {R[i].Long("size"),5}  rows " + string.Join(" ", K.Select(k => got[(i, k)] is { } r ? r.ToString() : "-"))); } }
            print($"{R.Count} open texts: rows never move {same}, some variant is nearer {less}, only further {more}"); return;
        }
        string band(long s) => s < 400 ? "under 400" : s < 700 ? "400 to 700" : "700 and more";
        foreach (var B in Enumerable.Range(0, R.Count).Where(i => got[(i, K[0])] == 0).GroupBy(i => band(R[i].Long("size"))).OrderBy(b => b.Min(i => R[i].Long("size")))) {
            var L = B.ToList(); print($"{B.Key} bytes: {L.Count} functions; exact with n unused variables: " + string.Join(", ", K.Select(k => $"{k}: {L.Count(i => got[(i, k)] == 0)}")) + $"; with every count {L.Count(i => K.All(k => got[(i, k)] == 0))}");
        }
        foreach (int i in Enumerable.Range(0, R.Count)) if (got[(i, K[0])] == 0 && K.Any(k => got[(i, k)] != 0)) print($"  {R[i].Str("addr")} {R[i].Long("size"),5}  rows " + string.Join(" ", K.Select(k => got[(i, k)] is { } r ? r.ToString() : "-")));
    }
}
