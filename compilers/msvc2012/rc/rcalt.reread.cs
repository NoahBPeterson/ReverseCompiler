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
    static string put(string l, string v, string e) => re.compile($@"\b{v}\b").sub(e.Replace("\\", "\\\\"), l);
    /// <summary>the same as steps of the search: one variable, or all of a kind at once</summary>
    public static IEnumerable<(string kind, string name, Alt f)> againsteps(Src s) {
        foreach (string h in new[] { "v", "f", "i", "z", "vfi" }) yield return ("again", "again " + h, (Alt)(q => reread(q, h) is var o && !ReferenceEquals(o, q) ? o : null));
        foreach (string l in s.body) if (SETS.match(l) is { } m && m.g(1).StartsWith('v') && loads(m.g(2), "vfi")) { string v = m.g(1); yield return ("again", "again " + v, (Alt)(q => reread(q, "vfi", 1, v) is var o && !ReferenceEquals(o, q) ? o : null)); }
    }
}
