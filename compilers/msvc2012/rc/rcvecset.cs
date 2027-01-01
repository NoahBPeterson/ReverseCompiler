using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>vectors built from their elements, undone (CgiMMCombineArgs 10150ac0, CgiMMCombineArgsUsingUnpack 1014cba0, ch13 13.81).  `_mm_set_ps(e0, e1, e2, e3)` puts each
/// element into an xmm temporary of its own (movss, movsd, movd), in argument order, and joins them pairwise with one unpack: e3 = unpck e3, e1; e2 = unpck e2, e0; result = unpck e3, e2
/// (unpcklps for four floats, punpckldq for four ints); two elements: result = unpck e1, e0 (unpcklpd for two doubles).  `_mm_setr_..` reverses the elements first, so it gives the
/// bytes of `_mm_set_..` with the elements reversed and needs no form of its own.  The lifter reads the unpack tree instruction by instruction; an element that was a parameter arrives
/// in its own xmm register, and the calling convention never hands a vector over in a register (a vector argument goes by address), so such a parameter is a float or double and the tree
/// is the set.  A pair of two constants comes as one static constant of the file (13.81 step 4): its elements are read from read-only data.  Probe runs/low/claude/leafold/vj.cpp.  Option vset=0 off</summary>
public static class rcvecset {
    /// <summary>the arguments of the call whose '(' stands at open; the index behind its ')' in end; null when the parentheses do not close</summary>
    static List<string>? args(string s, int open, out int end) {
        var L = new List<string>(); int depth = 0, start = open + 1; end = -1;
        for (int i = open; i < s.Length; i++) {
            char c = s[i];
            if (c == '(') depth++;
            else if (c == ')') { depth--; if (depth == 0) { L.Add(s[start..i].Trim()); end = i + 1; return L; } }
            else if (c == ',' && depth == 1) { L.Add(s[start..i].Trim()); start = i + 1; }
        }
        return null;
    }

    /// <summary>the element a lifted element form stands for: a scalar parameter itself, or the value inside `_mm_set_ss`, `_mm_set_sd`, `_mm_cvtsi32_si128`; null otherwise</summary>
    static string? element(string e, HashSet<string> scalar, string kind) {
        e = e.Trim();
        if (scalar.Contains(e)) return e;
        foreach (var f in kind switch { "ps" => new[] { "_mm_set_ss" }, "pd" => new[] { "_mm_set_sd" }, _ => new[] { "_mm_cvtsi32_si128" } })
            if (e.StartsWith(f + "(") && args(e, f.Length, out int end) is { Count: 1 } a && end == e.Length) return a[0];
        return null;
    }

    /// <summary>the name of the call whose parentheses enclose position i; null at the top</summary>
    static string? inside(string s, int i) {
        int depth = 0;
        for (int k = i - 1; k >= 0; k--) {
            if (s[k] == ')') depth++;
            else if (s[k] == '(') {
                if (depth > 0) { depth--; continue; }
                int e = k; while (e > 0 && (char.IsLetterOrDigit(s[e - 1]) || s[e - 1] == '_')) e--;
                return e < k ? s[e..k] : null;
            }
            else if (s[k] == ';' || s[k] == '{' || s[k] == '}') return null;
        }
        return null;
    }

    /// <summary>intrinsics that take a float or double as such: a parameter handed to them is a use as a scalar</summary>
    static readonly HashSet<string> SCALARARG = ["_mm_set_ps1", "_mm_set1_ps", "_mm_set_ss", "_mm_set_sd", "_mm_set1_pd", "_mm_set_pd1", "_mm_set_ps", "_mm_set_pd", "_mm_setr_ps", "_mm_setr_pd"];

    static readonly Regex VPARAM = new(@"(__m128d?) (a\d+)\b");
    static readonly Regex DAT = new(@"^DAT_([0-9a-f]+)$");

    /// <summary>a pair of constant elements (13.81 step 4: with four elements a pair of two constants comes as one static constant of the file): the global read as a vector, in
    /// read-only data; its first two elements (floats or ints) are the pair's high and low element; null otherwise</summary>
    static (string, string)? pair(string e, string kind) {
        if (kind == "pd" || DAT.Match(e.Trim()) is not { Success: true } m) return null;
        try {
            var im = rcpe.image(); long va = Convert.ToInt64(m.Groups[1].Value, 16), rva = va - im.@base;
            if (!im.secs.Any(q => q.Item1.StartsWith(".rdata") && q.Item2 <= rva && rva + 8 <= q.Item2 + Math.Max(q.Item3, q.Item5))) return null;
            var raw = im.read(va, 8);
            if (kind == "ps") return (rcemit.fnum(raw.Cut(0, 4)), rcemit.fnum(raw.Cut(4, 8)));
            return (((int)raw.U32(0)).ToString(), ((int)raw.U32(4)).ToString());
        } catch (Exception) { return null; }
    }

    public static string sets(string text) {
        int at = text.IndexOf(" rt_fn(", StringComparison.Ordinal); if (at < 0) return text;
        int sig_end = text.IndexOf('\n', at); if (sig_end < 0) return text;
        string sig = text[at..sig_end];
        // the parameters that arrive in xmm registers and were read as vectors: floats (four-float forms) or doubles (two-double forms) by the calling convention
        var ps = new HashSet<string>(); var pd = new HashSet<string>();
        foreach (Match m in VPARAM.Matches(sig)) (m.Groups[1].Value == "__m128" ? ps : pd).Add(m.Groups[2].Value);
        string body = text[sig_end..]; bool changed = false;
        string step(string b) {
            foreach (var (fn, kind, n) in new[] { ("_mm_unpacklo_ps", "ps", 4), ("_mm_unpacklo_epi32", "epi32", 4), ("_mm_unpacklo_pd", "pd", 2) }) {
                for (int i = b.IndexOf(fn + "(", StringComparison.Ordinal); i >= 0; i = b.IndexOf(fn + "(", i + 1, StringComparison.Ordinal)) {
                    if (i > 0 && (char.IsLetterOrDigit(b[i - 1]) || b[i - 1] == '_')) continue;
                    if (args(b, i + fn.Length, out int end) is not { Count: 2 } top) continue;
                    var sc = kind == "ps" ? ps : kind == "pd" ? pd : new HashSet<string>();
                    string[]? el = null;
                    if (n == 2) {
                        if (element(top[0], sc, kind) is string e1 && element(top[1], sc, kind) is string e0) el = [e0, e1];
                    } else {
                        // result = unpck (unpck e3, e1), (unpck e2, e0); a pair of constants is one static constant instead of its unpack
                        (string, string)? two(string t) => t.StartsWith(fn + "(") && args(t, fn.Length, out int x) is { Count: 2 } u && x == t.Length && element(u[0], sc, kind) is string h && element(u[1], sc, kind) is string l ? (h, l) : pair(t, kind);
                        if (two(top[0]) is var (e3, e1) && two(top[1]) is var (e2, e0) && !(DAT.IsMatch(top[0].Trim()) && DAT.IsMatch(top[1].Trim()))) el = [e0, e1, e2, e3];
                    }
                    if (el is null) continue;
                    string set = kind switch { "ps" => "_mm_set_ps", "pd" => "_mm_set_pd", _ => "_mm_set_epi32" };
                    changed = true;
                    return b[..i] + $"{set}({string.Join(", ", el)})" + b[end..];
                }
            }
            return b;
        }
        for (int guard = 0; guard < 64; guard++) { string nb = step(body); if (ReferenceEquals(nb, body) || nb == body) break; body = nb; }
        if (!changed) return text;
        // a vector parameter that is now used only as an element (or through `_mm_cvtss_f32` / `_mm_cvtsd_f64`) is the float or double it was handed over as
        foreach (var (S, T, conv) in new[] { (ps, "f4", "_mm_cvtss_f32"), (pd, "f8", "_mm_cvtsd_f64") })
            foreach (var p in S) {
                string b2 = Regex.Replace(body, $@"\b{conv}\({p}\)", p);
                // every other use must be an element of a set or a use as a scalar: none may stand as an operand of another intrinsic
                string rest = Regex.Replace(b2, @"_mm_set_p[sd]\(([^()]|\([^()]*\))*\)", "");
                if (Regex.Matches(rest, $@"\b{p}\b").Any(m => inside(rest, m.Index) is string f && f.StartsWith("_mm_") && !SCALARARG.Contains(f))) continue;
                body = b2; sig = Regex.Replace(sig, $@"__m128d? {p}\b", $"{T} {p}");
            }
        // a set whose element is still a vector parameter does not compile (review 14, finding 2): then nothing is changed
        foreach (Match m in VPARAM.Matches(sig)) foreach (Match u in Regex.Matches(body, $@"\b{m.Groups[2].Value}\b")) if (inside(body, u.Index) is string f && f.StartsWith("_mm_set_")) return text;
        return text[..at] + sig + body;
    }
}
