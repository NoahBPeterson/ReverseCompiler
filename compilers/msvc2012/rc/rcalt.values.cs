using Rgx = System.Text.RegularExpressions.Regex;
/// <summary>One value of the source for an expression our text writes several times.  The optimizer finds equal expressions and keeps one of them in a temporary of its own (GoptCommonSubExpression 101565b0), so the calculation is done once in both cases, but a variable of the source has another number, other uses and lives in other
/// blocks than such a temporary, and registers and order hang on that: in 85 known big texts with such a variable the code of 39 is another one when the expression stands at every use.  The bytes show one calculation with several uses; which of the two it was is a yes/no for each expression, asked of the
/// allocator (rcplace.registers).  The variable is set in front of the statement that holds the first use, in the innermost block around all uses.  A use behind a change of an operand belongs to the next group; for an expression that reads memory also a use behind a store or a call (loose: not there; a text that then
/// calculates something else is refused by rcplace.Work.sound)</summary>
public static partial class rcalt {
    static readonly Rgx MEMBERREAD = new(@"(?<![\w.&])v\d+\.(?:o\d+|m\d+_\d+_\d+\.f)\b(?!\.| = (?!=))"), OPERANDS = new(@"(?<![\w.])[av]\d+\b"), READSMEM = new(@"\*\(|DAT_\w|\ba\d+\."), OWNER = new(@"(?<![\w.])(v\d+)\."), TYPEONLY = new(@"^(?:\((?:const )?\w+(?:<[^()]*>)?(?: ?\*)*\))+$|^\((?:const )?\w+ ?\(\*\)\([^()]*\)\)$|^[\w*]+>|<[\w*]*$"), LVALUE = new(@"^\*\((\w+)\*\)"), WRITESMEM = new(@"^(?:\*\(|\(?\*?\w*DAT_|[av]\d+\.)[^=]* = (?!=)|^_mm_store|^__stos|^mem(?:cpy|set|move)");
    sealed record Repeated(string x, List<(int line, int col)> at);
    /// <summary>does the expression read memory: through a pointer, a global, a member of an object whose address is used somewhere (a struct that lives in registers is none)</summary>
    static bool frommemory(Src s, string x) => READSMEM.IsMatch(x) || OWNER.Matches(x).Any(m => s.body.Any(l => Rgx.IsMatch(l, $@"&{m.Groups[1].Value}\b")));
    /// <summary>the bracketed parts of a line that are values: no type, no arguments of a call, no head of a statement</summary>
    static IEnumerable<(int a, string x)> bracketed(string h) { var open = new Stack<int>(); for (int i = 0; i < h.Length; i++) if (h[i] == '(') open.Push(i); else if (h[i] == ')' && open.TryPop(out int a) && i - a > 4 && !(a > 0 && (char.IsLetterOrDigit(h[a - 1]) || h[a - 1] is '_' or '>' || h[a - 1] == ' ' && Rgx.IsMatch(h[..a], @"\b(?:if|while|for|switch) $"))) && h[a..(i + 1)] is var x && !TYPEONLY.IsMatch(x) && Rgx.IsMatch(x, @"[-+*/%&|^<>] |\)\w|\)\(") && !rcread.CALL.Has(x) && !x.Contains("&&") && !x.Contains("||") && !(i + 1 < h.Length && (h[i + 1] == '(' || char.IsLetterOrDigit(h[i + 1])))) yield return (a, x); }

    /// <summary>[(expression, its places)] with at least two places, each place a node of its own in the tree of its line; a part of a longer repeated expression with the same number of places is left out</summary>
    static List<Repeated> repeated(Src s) {
        var D = new Dictionary<string, SortedSet<(int, int)>>(); void add(string x, int i, int a) { if (TYPEONLY.IsMatch(x) || a >= 6 && s.body[i][(a - 6)..a] == "(void)") return; if (!D.TryGetValue(x, out var S)) D[x] = S = new(); S.Add((i, a)); }
        foreach (var (i, a, b, _) in rcread.parts_of(s, true)) { string x = s.body[i].Cut(a, b); if (x.Length > 3 && !rcread.CALL.Has(x) && !x.Contains("&&") && !x.Contains("||")) add(x, (int)i, (int)a); }
        for (int i = 0; i < s.body.Count; i++) { foreach (var (a, x) in bracketed(s.body[i])) add(x, i, a); foreach (System.Text.RegularExpressions.Match m in MEMBERREAD.Matches(s.body[i])) add(m.Value, i, m.Index); if (Rgx.Match(s.body[i], @"^v\d+ = (.*);$") is { Success: true } q && D.ContainsKey(q.Groups[1].Value)) add(q.Groups[1].Value, i, q.Groups[1].Index); }
        var L = D.Where(q => q.Value.Count > 1).Select(q => new Repeated(q.Key, q.Value.ToList())).OrderByDescending(r => r.x.Length).ToList(); var R = new List<Repeated>();
        foreach (var r in L) if (!R.Any(o => o.at.Count == r.at.Count && o.x.Contains(r.x) && o.at.All(p => r.at.Any(q => q.line == p.line && q.col >= p.col && q.col < p.col + o.x.Length)))) R.Add(r); return R;
    }

    /// <summary>the places of an expression, parted where an operand (strict, for an expression that reads memory: any memory) is written between two of them</summary>
    static List<List<(int line, int col)>> groups(Src s, Repeated r, bool strict) {
        var ops = OPERANDS.Matches(r.x).Select(m => m.Value).Distinct().ToList(); var set = ops.Count == 0 ? null : new Rgx($@"^(?:{string.Join("|", ops)})(?:\.\w+)* = (?!=)|&(?:{string.Join("|", ops)})\b"); bool memory = frommemory(s, r.x); var G = new List<List<(int, int)>> { new() }; int last = -1;
        foreach (var p in r.at) {
            if (last >= 0) for (int k = last; k < p.line; k++) { string h = s.body[k]; bool own = Rgx.IsMatch(h, $@"^v\d+ = {Rgx.Escape(r.x)};$"); if (!own && set is not null && set.IsMatch(h) || strict && memory && (WRITESMEM.IsMatch(h) || rcread.CALL.Has(h))) { G.Add(new()); break; } }
            G[^1].Add(p); last = p.line;
        }
        return G.Where(g => g.Count > 1).ToList();
    }
    /// <summary>some of the places that follow each other (the source may use the value from one line on, or up to one)</summary>
    static IEnumerable<List<(int line, int col)>> sections(List<(int line, int col)> g) { var L = g.Select(p => p.line).Distinct().ToList(); if (L.Count is < 2 or > 7) yield break; for (int n = L.Count - 1; n > 0; n--) for (int i = 0; i + n <= L.Count; i++) if (g.Where(p => p.line >= L[i] && p.line <= L[i + n - 1]).ToList() is { Count: > 1 } q) yield return q; }

    static readonly Rgx LOOPS = new(@"^(?:\} )?(?:for|while) \(.*\{$|^do \{$");
    /// <summary>does the expression keep its value from in front of line `from` to its use in line `last`: no operand is written between (for one that reads memory: no store and no call either).  When the last use lies in a loop that begins behind `from`, the whole loop counts, its end comes before its beginning
    /// again.</summary>
    static bool steady(Src s, string x, int from, int last, bool strict) {
        var B = s.body; var open = new Stack<int>(); int end = last; for (int i = from; i <= last && i < B.Count; i++) { if (B[i].StartsWith('}') && open.Count > 0) open.Pop(); if (rcread.opens(B[i]) && i < last) open.Push(i); }
        if (last < B.Count && LOOPS.IsMatch(B[last])) open.Push(last);                                              // the test of a loop is asked again after each turn
        foreach (int k in open) if (LOOPS.IsMatch(B[k]) && rcread.closing(B, k) is long e) end = Math.Max(end, (int)e);
        var ops = OPERANDS.Matches(x).Select(o => o.Value).Distinct().ToList(); string any = string.Join("|", ops); var set = ops.Count == 0 ? null : new Rgx($@"(?:^|[(,;{{] ?)(?:auto )?(?:{any})(?:\.\w+)* = (?!=)|&(?:{any})\b(?!->|\[)|(?<![\w.])(?:{any})(?:\+\+|--| [-+*/%&|^]= )|(?:\+\+|--)(?:{any})\b"); bool memory = strict && frommemory(s, x);
        for (int i = from; i <= end && i < B.Count; i++) { if (i == last && end == last) break; string h = B[i]; if (set is not null && set.IsMatch(h) || memory && (WRITESMEM.IsMatch(h) || rcmem.CALL.Has(h))) return false; }
        return true;
    }

    /// <summary>the text with one variable for these places of the expression</summary>
    static Src? valued(Src s, string x, List<(int line, int col)> at) {
        if (at.Any(p => p.line >= s.body.Count || p.col + x.Length > s.body[p.line].Length || string.CompareOrdinal(s.body[p.line], p.col, x, 0, x.Length) != 0)) return null; var o = s.copy();
        // a variable that gets just this value in front of all other uses is that one
        if (Rgx.Match(s.body[at[0].line], $@"^(v\d+) = {Rgx.Escape(x)};$") is { Success: true } q) { string w = q.Groups[1].Value; if (s.body.Skip(at[0].line + 1).Take(at[^1].line - at[0].line).Any(l => l.StartsWith(w + " = ") || l.Contains("&" + w))) return null; put(w, at.Skip(1)); return o; }
        long k = rcread.block(s, new Set<long>(at.Select(p => (long)p.line))); int from = (int)k + 1, depth = 0, start = from; for (int i = from; i <= at[0].line; i++) { string h = s.body[i]; if (depth == 0 && !h.StartsWith('}')) start = i; if (h.StartsWith('}')) depth--; if (rcread.opens(h)) depth++; }
        if (!steady(s, x, start, at[^1].line, false)) return null;
        string v = o.@new(); put(v, at); int depth2 = 0; bool jumped = false; for (int i = from; i < s.body.Count && depth2 >= 0; i++) { string h = s.body[i]; if (h.StartsWith('}')) depth2--; if (depth2 < 0) break; if (depth2 == 0 && Rgx.IsMatch(h, @"^(?:case\b.*|default|L\d+):")) jumped = true; if (rcread.opens(h)) depth2++; }
        if (!jumped) { o.body.Insert(start, $"auto {v} = {x};"); return o; }                       // a jump may not pass an initialisation: declared at the head of the block, set where it is needed
        o.body.Insert(start, $"{v} = {x};"); string T = LVALUE.Match(x) is { Success: true } lv ? lv.Groups[1].Value : $"decltype({x})"; o.body.Insert(from, $"{T} {v};"); return o;
        void put(string w, IEnumerable<(int line, int col)> P) { foreach (var p in P.OrderByDescending(p => p.col)) { string h = o.body[p.line]; o.body[p.line] = h[..p.col] + w + h[(p.col + x.Length)..]; } }
    }

    /// <summary>every repeated expression of a kind in a variable, the longest first; loads: also the ones that read memory</summary>
    static Src? valuedall(Src s, bool loads) {
        bool any = false; for (int n = 0; n < 60; n++) { var hit = repeated(s).Where(r => loads || !frommemory(s, r.x)).SelectMany(r => groups(s, r, true).Select(g => valued(s, r.x, g))).FirstOrDefault(y => y is not null); if (hit is null) break; s = hit; any = true; } return any ? s : null;
    }

    static readonly Rgx SETVALUE = new(@"^(?:auto )?(v\d+) = (.*);$"), SHAPE = new(@"\b[avt]?\d+(?:i64|ui64|u|f)?\b");
    /// <summary>a variable that is set once, from an expression without a call, whose operands keep their values up to the last use: [(line, variable, expression, reads memory, number of uses)].  At each of its uses the expression means the same</summary>
    static List<(int k, string v, string x, bool memory, int uses)> joined(Src s) {
        var L = new List<(int, string, string, bool, int)>(); var B = s.body;
        for (int k = 0; k < B.Count; k++) {
            if (SETVALUE.Match(B[k]) is not { Success: true } m || rcmem.CALL.Has(m.Groups[2].Value) || m.Groups[2].Value.Length > 160) continue; string v = m.Groups[1].Value, x = m.Groups[2].Value; if (Rgx.IsMatch(x, $@"(?<![\w.]){v}\b") || !OPERANDS.IsMatch(x) && !x.Contains("DAT_") && !x.Contains('(')) continue;
            var use = new Rgx($@"(?<![\w.]){v}\b"); int n = 0, last = -1; bool other = false; for (int i = 0; i < B.Count; i++) if (i != k && use.IsMatch(B[i])) { if (Rgx.Replace(B[i], $@"\(void\){v};", "") is var h && !use.IsMatch(h)) continue; if (i < k || h.StartsWith(v + " = ") || Rgx.IsMatch(h, $@"&{v}\b(?!->|\[)|(?<![\w.]){v}(?:\.\w+)+ = (?!=)")) { other = true; break; } n += use.Matches(h).Count(); last = i; }
            if (!other && n > 0 && steady(s, x, k + 1, last, true)) L.Add((k, v, x, frommemory(s, x), n));
        }
        return L;
    }
    /// <summary>these variables written out at every use: the source had the expression there and the optimizer the one calculation (GoptCommonSubExpression 101565b0)</summary>
    static Src? written(Src s, Func<(int k, string v, string x, bool memory, int uses), bool> which) {
        bool any = false; for (int n = 0; n < 200; n++) {
            if (joined(s).Where(q => which(q)).Select(q => ((int k, string v, string x, bool memory, int uses)?)q).FirstOrDefault() is not { } y) break; var o = s.copy(); string? T = s.type(y.v).Item1; if (T is not null && T.Contains("struct")) return any ? s : null;
            var use = new Rgx($@"(?<![\w.&]){y.v}\b"); string to = T is null || o.body[y.k].StartsWith("auto ") ? $"({y.x})" : $"(({T})({y.x}))"; for (int i = y.k + 1; i < o.body.Count; i++) o.body[i] = use.Replace(Rgx.Replace(o.body[i], $@"&{y.v}(?=->|\[)", _ => $"&({y.x})"), _ => to); o.body.RemoveAt(y.k); o.decl = new(o.decl.Where(d => !Rgx.IsMatch(d, $@"\b{y.v};$"))); (s, any) = (o, true);
        }
        return any ? s : null;
    }
    /// <summary>the groups of variables that are written out together: all, the ones that only calculate, the loads, the ones with several uses, and the ones whose expressions look alike apart from names and numbers</summary>
    static IEnumerable<(string name, Alt f)> writtensteps(Src s) {
        var L = joined(s).Where(q => q.uses > 1).ToList(); if (L.Count == 0) yield break; if (L.Count > 1) yield return ("every joined value written out", q => written(q, y => y.uses > 1));
        if (L.Any(q => q.memory) && L.Any(q => !q.memory)) { yield return ("every joined calculation written out", q => written(q, y => y.uses > 1 && !y.memory)); yield return ("every joined load written out", q => written(q, y => y.uses > 1 && y.memory)); }
        foreach (var g in L.GroupBy(q => SHAPE.Replace(q.x, "#")).Where(g => g.Count() < L.Count)) { string k = g.Key; yield return ($"{g.Count()} written out like {g.First().v} = {g.First().x.Cut(0, 50)}", q => written(q, y => y.uses > 1 && SHAPE.Replace(y.x, "#") == k)); }
        foreach (var y0 in L) { string v = y0.v; yield return ($"written out {v} = {y0.x.Cut(0, 50)}", q => written(q, y => y.v == v)); }
    }

    /// <summary>the steps of kind "value"</summary>
    public static IEnumerable<(string name, Alt f)> valuesteps(Src s) {
        foreach (var w in writtensteps(s)) yield return w;
        yield return ("value of every repeated calculation", q => valuedall(q, false)); yield return ("value of every repeated expression", q => valuedall(q, true)); int n = 0;
        foreach (var r in repeated(s)) { var been = new HashSet<string>(); foreach (var g in groups(s, r, true).Concat(groups(s, r, false)).Concat(groups(s, r, false).SelectMany(sections))) { if (!been.Add(string.Join(" ", g)) || ++n > 300) continue; string x = r.x; var at = g; string first = s.body[g[0].line]; yield return ($"value {x.Cut(0, 60)} at {g.Count} from {first.Cut(0, 40)}", q => again(q, x, at)); } }
        // the same places in the text of now: lines may have moved, the group with as many places that begins alike is taken
        static Src? again(Src q, string x, List<(int line, int col)> at) => valued(q, x, at) ?? (repeated(q).FirstOrDefault(r => r.x == x) is { } r ? groups(q, r, true).Concat(groups(q, r, false)).Concat(groups(q, r, false).SelectMany(sections)).Where(g => g.Count == at.Count).Select(g => valued(q, x, g)).FirstOrDefault(y => y is not null) : null);
    }
}
