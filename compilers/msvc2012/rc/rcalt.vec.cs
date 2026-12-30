using System; using System.Linq; using System.Collections.Generic;

/// <summary>Vector code.  Source: small functions over objects of 16 bytes that are handed around by reference, `r.setMul(a, b); r.add(c);`, expanded one after the other.  Each reads its arguments from memory and writes its result there, so the
/// front end's list has one load at every use and a load again behind every store; the optimizer then keeps the values (GoptOptimizeInstr 1005a7a0).  A variable that is loaded once is another list: the value has a name of its own and lives longer (NColPrioritizeCandidates 10184d70).
/// The order of the statements is the order of the list; Schedule 100bf7e0 mixes the instructions of independent statements, and the lifter writes a value where its first instruction stands.  Whether objects or plain variables, nested or one statement
/// each, a + b or b + a: the code is the same (each tried on a known function; the operands are put in order before the registers are given)</summary>
public static partial class rcalt {
    static readonly Rx SETS = re.compile(@"^(v\d+) = (.*);$"), STORES = re.compile(@"^(\*\((?:__m128i?|f4|f8|B16\w*)\*\).*?) = (.*);$"), LOAD16 = re.compile(@"^\*\(__m128i?\*\)(?:\((?:[^()]|\([^()]*\))*\)|\(s8\)[av]\d+|&?\w+)(?:\([^()]*\)|[av]\d+)?$"), CALLED = re.compile(@"\b([A-Za-z_]\w*)\s*\(");
    static bool computes(string e) { foreach (var m in CALLED.finditer(e)) if (!(m.g(1).StartsWith("_mm_") || m.g(1) is "sqrtf" or "np4" or "s8" or "P")) return false; return true; }
    static bool straight(string l) => l.EndsWith(";") && !l.Contains('{') && !l.StartsWith("return") && !l.StartsWith("goto ") && !l.StartsWith("break") && !l.StartsWith("continue") && !l.StartsWith("}") && !l.EndsWith(": ;");
    static bool names(string l, string v) => re.compile($@"\b{v}\b").search(l) is not null;
    static readonly HashSet<string> FLOATS = ["f4", "f8", "__m128", "__m128i", "__m128d"];
    static Dictionary<string, string> types(Src s) { var T = new Dictionary<string, string>(); foreach (string d in s.decl) if (DECL1.match(d) is { } m && m.g(4) == "") T[m.g(3)] = m.g(2); return T; }
    static int setter(Src s, string v) { int at = -1; for (int i = 0; i < s.body.Count; i++) if (SETS.match(s.body[i]) is { } m && m.g(1) == v) { if (at >= 0) return -1; at = i; } return at; }

    public static Lst<(string kind, string name, Alt f)> vectors(Src s) {
        var M = new Lst<(string, string, Alt)>(); var T = types(s); var V = T.Where(t => t.Value is "__m128" or "__m128i").Select(t => t.Key).ToList(); if (V.Count > 0) {
            var L = V.Where(v => setter(s, v) is >= 0 and var i && LOAD16.match(SETS.match(s.body[i])!.g(2)) is not null).ToList(); var K = V.Where(v => kept(s, v) is not null).ToList(); Alt every(List<string> W, Func<string, Alt> f) => u => { Src? o = null; foreach (string v in W) o = f(v)(o ?? u) ?? o; return o; };
            if (L.Count > 1) M.Add(("vload", "every 16 bytes read where they are used", every(L, atuse))); if (K.Count > 1) M.Add(("vback", "every stored 16 bytes read back", every(K, back))); if (L.Count > 0 && K.Count > 0) M.Add(("vback", "16 bytes read where they are used and read back", u => { var a = every(K, back)(u); return a is null ? null : every(L, atuse)(a) ?? a; }));
            foreach (string v in L) M.Add(("vload", $"16 bytes {v} read where they are used", atuse(v))); foreach (string v in K) M.Add(("vback", $"16 bytes {v} read back", back(v)));
            M.Add(("place", "values in front of their only reader", every(V, late)));
        }
        foreach (var x in leafsteps(s)) M.Add(x);
        // a computed value in every other place between what it needs and its first reader
        int n = 0; for (int i = 0; i < s.body.Count && n < 500; i++) {
            if (SETS.match(s.body[i]) is not { } m || !T.TryGetValue(m.g(1), out var t) || !FLOATS.Contains(t) || !computes(m.g(2)) || setter(s, m.g(1)) != i) continue; string v = m.g(1);
            int a = i, b = i; while (b + 1 < s.body.Count && straight(s.body[b + 1]) && !names(s.body[b + 1], v)) b++; while (a > 0 && straight(s.body[a - 1]) && !(SETS.match(s.body[a - 1]) is { } q && names(m.g(2), q.g(1)))) a--;
            for (int j = Math.Max(a, i - 12); j <= Math.Min(b + 1, i + 13) && j < s.body.Count; j++) if (j != i && j != i + 1 && anchor(s, j) is { } w) { n++; M.Add(("place", $"{v} in front of {w.text}", placed(v, w))); }
        }
        return M;
    }
    /// <summary>all of them at once, for the text the search begins with: l = 16 bytes read at every use, b = stored values read back, o = values in front of their only reader</summary>
    public static Src asvectors(Src s, string how) {
        foreach (char c in how) { var T = types(s); foreach (string v in T.Where(t => t.Value is "__m128" or "__m128i").Select(t => t.Key).ToList()) if ((c == 'l' ? atuse(v) : c == 'b' ? back(v) : c == 'o' ? late(v) : _ => null)(s) is { } o) s = o; } return s;
    }
    /// <summary>a statement by what it sets: the left side and which one of these it is</summary>
    static (string text, int nth)? anchor(Src s, int j) {
        string l = s.body[j]; if (SETS.match(l) is { } m) return setter(s, m.g(1)) == j ? (m.g(1), 0) : null; if (STORES.match(l) is not { } q) return l.EndsWith("{") || l.StartsWith("return") || straight(l) ? s.body.ToList().IndexOf(l) == j && s.body.ToList().LastIndexOf(l) == j ? (l, -1) : null : null;
        int n = 0; for (int i = 0; i < j; i++) if (s.body[i].StartsWith(q.g(1) + " = ")) n++; return (q.g(1), n);
    }
    static int found(Src s, (string text, int nth) w) { if (w.nth < 0) return s.body.ToList().IndexOf(w.text); int n = 0; for (int i = 0; i < s.body.Count; i++) if (s.body[i].StartsWith(w.text + " = ") && n++ == w.nth) return i; return -1; }
    static Alt placed(string v, (string text, int nth) w) => s => {
        int i = setter(s, v), j = found(s, w); if (i < 0 || j < 0 || j == i || j == i + 1) return null; string e = SETS.match(s.body[i])!.g(2);
        for (int k = Math.Min(i, j); k < Math.Max(i + 1, j); k++) { if (k == i) continue; string l = s.body[k]; if (!straight(l) || k > i && names(l, v) || k < i && SETS.match(l) is { } q && names(e, q.g(1)) || STORES.match(l) is { } p && e.Contains(p.g(1))) return null; }
        var o = s.copy(); string x = o.body[i]; o.body.RemoveAt(i); o.body.Insert(j > i ? j - 1 : j, x); return o;
    };
    /// <summary>v directly in front of the statement that reads it when only one does</summary>
    static Alt late(string v) => s => {
        int i = setter(s, v); if (i < 0) return null; var R = Enumerable.Range(0, s.body.Count).Where(k => k != i && names(s.body[k], v)).ToList(); if (R.Count != 1 || R[0] <= i + 1) return null; return anchor(s, R[0]) is { } w ? placed(v, w)(s) : null;
    };
    /// <summary>`v = *p; .. v ..` as `.. *p ..`</summary>
    static Alt atuse(string v) => s => {
        int i = setter(s, v); if (i < 0) return null; string e = SETS.match(s.body[i])!.g(2); if (LOAD16.match(e) is null) return null; var o = s.copy(); var rx = re.compile($@"\b{v}\b"); bool gone = false;
        for (int k = i + 1; k < o.body.Count; k++) { if (names(o.body[k], v)) { if (gone) return null; string l = rx.sub(_ => e, o.body[k]); if (l.StartsWith(e + " = ") && !s.body[k].StartsWith(e + " = ")) return null; o.body[k] = l; } if (s.body[k].StartsWith(e + " = ")) gone = true; }
        for (int k = 0; k < i; k++) if (names(o.body[k], v)) return null; o.body.RemoveAt(i); int d = o.decl.ToList().FindIndex(x => DECL1.match(x) is { } m && m.g(3) == v); if (d >= 0) o.decl.RemoveAt(d); return o;
    };
    /// <summary>`v = f; .. *p = v;` with nothing else reading v before: (line of v, line of the store, place)</summary>
    static (int i, int j, string p)? kept(Src s, string v) { int i = setter(s, v); if (i < 0) return null; for (int k = i + 1; k < s.body.Count && straight(s.body[k]); k++) if (names(s.body[k], v)) return STORES.match(s.body[k]) is { } m && m.g(2) == v ? (i, k, m.g(1)) : null; return null; }
    /// <summary>`v = f; *p = v; .. v ..` as `*p = f; .. *p ..`</summary>
    static Alt back(string v) => s => {
        if (kept(s, v) is not { } q) return null; var (i, j, p) = q; string e = SETS.match(s.body[i])!.g(2); var o = s.copy(); var rx = re.compile($@"\b{v}\b"); bool gone = false; for (int k = i + 1; k < j; k++) if (SETS.match(s.body[k]) is { } m && names(e, m.g(1)) || STORES.match(s.body[k]) is { } z && e.Contains(z.g(1))) return null;
        for (int k = j + 1; k < o.body.Count; k++) { if (names(o.body[k], v)) { if (gone) return null; o.body[k] = rx.sub(_ => p, o.body[k]); } if (s.body[k].StartsWith(p + " = ")) gone = true; }
        o.body[j] = $"{p} = {e};"; o.body.RemoveAt(i); int d = o.decl.ToList().FindIndex(x => DECL1.match(x) is { } m && m.g(3) == v); if (d >= 0) o.decl.RemoveAt(d); return o;
    };
}
