using System; using System.Linq; using System.Collections.Generic;

/// <summary>A value loaded once in the bytes and used several times: a variable of its own, or the same load written out at every use.  An expanded function that takes its argument by reference reads it again at every use, and GlobalOptimize 1009c270 puts equal loads together again
/// as long as nothing is stored in between.  What is left of the difference is the name: a variable is a candidate with the life the source gave it, a common expression gets a temporary at its first use (GoptOptimizeInstr 1005a7a0).
///   v   vector loads (`*(__m128*)p`)          f   float and double loads          i   loads of whole numbers and pointers
///   z   a variable that only holds `_mm_setzero_ps()`: the call written at every use, and in copies of it</summary>
public static partial class rcalt {
    static readonly Rx VLOAD = re.compile(@"^\*\(__m128[id]?\*\)"), FLOAD = re.compile(@"^\*\(f[48]\*\)"), ILOAD = re.compile(@"^(?:\(P\))?\*\([su][1248]\*\)"), ZEROV = re.compile(@"^_mm_setzero_\w+\(\)$"), FNCALL = re.compile(@"\b(?!_mm_|cv\b|bc\b|sizeof\b|if\b|while\b)([A-Za-z_]\w*)(?:<\w+>)?\("), OWNMEMBER = re.compile(@"^v\d+(?:\.\w+)+ = ");
    /// <summary>a line after which memory may hold something else</summary>
    static bool writes(string l) => l.StartsWith('*') || l.StartsWith("_mm_store") || l.StartsWith("_mm_stream") || l.StartsWith("DAT_") || l.StartsWith("((") || FNCALL.search(l) is not null || l.Contains("_mm_storeu") || l.Contains("_Interlocked") || l.Contains("->") && !l.StartsWith('v');
    static bool loads(string e, string how) => how.Contains('v') && VLOAD.match(e) is not null || how.Contains('f') && FLOAD.match(e) is not null || how.Contains('i') && ILOAD.match(e) is not null;
    static string? setof(string l) => SETS.match(l) is { } m ? m.g(1) : null;
    static void undeclare(Src s) { for (int i = s.decl.Count - 1; i >= 0; i--) if (re.compile(@"^\s*(?:__m128[id]?|[A-Za-z]\w*) (v\d+);$").match(s.decl[i]) is { } m && !s.body.Any(l => names(l, m.g(1)))) s.decl.RemoveAt(i); }
    public static Src reread(Src s, string how, int least = 2, string? only = null) {
        Src? o = null; bool changed;
        do {
            changed = false; var q = o ?? s; for (int i = 0; i < q.body.Count; i++) {
                if (SETS.match(q.body[i]) is not { } m) continue; string v = m.g(1), e = m.g(2); if (!v.StartsWith('v') || only is not null && v != only || names(e, v)) continue;
                if (how.Contains('z') && ZEROV.match(e) is not null) {
                    if (!q.body.Where((l, k) => k != i).Any(l => setof(l) == v || l.Contains("&" + v)) && q.body.Where((l, k) => k != i).Any(l => names(l, v))) { o = q.copy(); for (int k = 0; k < o.body.Count; k++) if (k != i) o.body[k] = put(o.body[k], v, e); o.body.RemoveAt(i); changed = true; break; }
                    for (int k = i + 1; k < q.body.Count && straight(q.body[k]) && setof(q.body[k]) != v; k++) if (SETS.match(q.body[k]) is { } c && c.g(2) == v) { o = (o ?? s).copy(); o.body[k] = $"{c.g(1)} = {e};"; changed = true; q = o; }
                    if (changed) break; continue;
                }
                if (!loads(e, how) || FNCALL.search(e) is not null || VLOAD.match(e) is null && FLOAD.match(e) is null && ILOAD.match(e) is null) continue;
                var N = ANYNAME.finditer(e).Select(x => x.g(0)).ToHashSet(); int last = i, uses = 0; bool ok = true, end = false; for (int k = 0; k < q.body.Count && ok; k++) if (k != i && names(q.body[k], v)) { if (k < i) ok = false; else last = k; } if (!ok || last == i) continue;
                for (int k = i + 1; k <= last && ok; k++) { string l = q.body[k]; if (end || !straight(l) || setof(l) == v || l.Contains("&" + v)) { ok = false; break; } uses += re.compile($@"\b{v}\b").finditer(l).Count(); if (k < last && writes(l)) end = true; if (k < last && setof(l) is { } w && N.Contains(w)) end = true; if (end && k < last) ok = false; }
                if (!ok || uses < least) continue; o = q.copy(); for (int k = i + 1; k <= last; k++) o.body[k] = put(o.body[k], v, e); o.body.RemoveAt(i); changed = true; break;
            }
        } while (changed);
        if (o is null) return s; undeclare(o); return o;
    }
    /// <summary>Row 08: a value loaded from an element and used in a sum of multiples of itself that the bytes leave unfolded (`v * 3 + v`, `v - v + v`: the lifter keeps such sums apart, rclow.cs products):
    /// FactVar 100aec40 joins the multiples of one variable but not of a memory read, so the source read the element again at those places, and SsaAliasedRewrite 10158960 joined the reads
    /// into one value after the expression optimizer.  Every mention of the value in such a sum but the first becomes the load, when no line between the load and the use may change memory.
    /// Option lkr=0: not done.  Probe runs/low/claude/leafold/ss.cpp e1</summary>
    public static Src likeread(Src s) {
        var o = s; 
        for (int i = 0; i < s.body.Count; i++) {
            if (SETS.match(s.body[i]) is not { } m || !m.g(1).StartsWith('v') || !oneload(m.g(2)) || FNCALL.search(m.g(2)) is not null || names(m.g(2), m.g(1))) continue;
            string v = m.g(1), e = m.g(2); var w = re.compile($@"\b{v}\b");
            var inE = ANYNAME.finditer(e).Select(x => x.g(0)).ToHashSet();
            if (s.body.Count(l => SETS.match(l) is { } q && q.g(1) == v) != 1 || s.body.Any(l => l.Contains("&" + v))) continue;
            var like = re.compile($@"\b{v} \* \d+ [+-] {v}\b|(?<![*/] )\b{v} [+-] {v}\b");
            for (int k = i + 1; k < s.body.Count; k++) {
                string l = o.body[k];
                if (like.search(l) is not null) {
                    // nothing between the load and here writes memory (on any way: the text in between is looked at whole)
                    if (Enumerable.Range(i + 1, k - i - 1).Any(q => writes(o.body[q]) || MEMBERSET.match(o.body[q]) is not null)) break;      // a member store writes memory too (review 22)
                    // nor any variable the load's address reads (review 21: the index stepped between the load and the sum gave a[i + 3] for a[i + 1])
                    if (Enumerable.Range(i + 1, k - i - 1).Any(q => ANYSET.match(o.body[q]) is { } sm && inE.Contains(sm.g(1)) || inE.Any(x => o.body[q].Contains("&" + x)))) break;
                    int n = 0; string l2 = w.sub(_ => n++ == 0 ? v : "(" + e + ")", l);
                    if (ReferenceEquals(o, s)) o = s.copy();
                    o.body[k] = l2;
                }
            }
        }
        return o;
    }
    static readonly Rx MEMBERSET = re.compile(@"^[av]\d+(?:\.\w+|\[[^\]]*\])+ = ");
    static readonly Rx ANYSET = re.compile(@"^([av]\d+|DAT_\w+) = ");
    /// <summary>is e one load and nothing else: `*(T*)(..)` or `*(T*)v` with the parentheses closing at the end (review 21: `a[i] & 1023` started with a load)</summary>
    static bool oneload(string e) {
        if (ILOAD.match(e) is not { } m) return false;
        string r = e[m.g().Length..];
        if (re.match(@"^(?:\(s8\))?[av]\d+$", r) is not null) return true;
        if (!r.StartsWith("(")) return false;
        int d = 0; for (int i = 0; i < r.Length; i++) { if (r[i] == '(') d++; else if (r[i] == ')') { d--; if (d == 0) return i == r.Length - 1; } }
        return false;
    }
    static string put(string l, string v, string e) => re.compile($@"\b{v}\b").sub(e.Replace("\\", "\\\\"), l);
    /// <summary>the same as steps of the search: one variable, or all of a kind at once</summary>
    public static IEnumerable<(string kind, string name, Alt f)> againsteps(Src s) {
        foreach (string h in new[] { "v", "f", "i", "z", "vfi" }) yield return ("again", "again " + h, (Alt)(q => reread(q, h) is var o && !ReferenceEquals(o, q) ? o : null));
        foreach (string l in s.body) if (SETS.match(l) is { } m && m.g(1).StartsWith('v') && loads(m.g(2), "vfi")) { string v = m.g(1); yield return ("again", "again " + v, (Alt)(q => reread(q, "vfi", 1, v) is var o && !ReferenceEquals(o, q) ? o : null)); }
    }
}
