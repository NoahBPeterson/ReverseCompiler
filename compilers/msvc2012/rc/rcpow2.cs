using System; using System.Linq; using System.Collections.Generic;

/// <summary>The way back of LoDivOrRemByPow2 1014d5f0 (ch13, the lowering of a signed quotient and remainder by 2^k) where the first text still shows the lowered form (option `pw2`, "0" off; probes
/// runs/low/claude/leafold/dv.cpp).  The routine writes `x / 2^k` as `(x + (sign(x) & m)) >> k` and `x % 2^k` either as `((x + s) & m) - s` with s = sign(x) & m, or, for operands of up to 4 bytes when optimizing
/// for speed, as `t = x & (0x80000000 | m); if (t < 0) t = ((t - 1) | -2^k) + 1`, m = 2^k - 1.  The sign is `x >> 31` (sar or cdq) for 4 bytes; for 8 bytes the routine takes cdq as well (probe dv5), which the
/// reader prints as `(s8)(u8)((u4)(s4)(x >> 63) & m)`.  A late pass may share `s` and `x + s` between a quotient and a remainder of the same x (dv4): they stand in temporaries of their own then.
/// Back to `x / 2^k`, `x % 2^k`; the temporaries go when nothing else reads them.</summary>
public static partial class rcpow2 {
    static Rx word(string v) => re.compile($@"\b{v}\b");
    static readonly Rx SIGN = re.compile(@"^(v\d+) = (\w+) >> 31 & (\d+);$"), SUM = re.compile(@"^(v\d+) = (\w+) \+ (\w+);$"), SET = re.compile(@"^(v\d+) = (.+);$"),
        RAND = re.compile(@"^(v\d+) = (\w+) & (-\d+);$"), RFIX = re.compile(@"^(v\d+) = \(\1 (?:- 1|\+ -1) \| (-\d+)\) \+ 1;$");
    static long? pow2(long m) => m > 0 && (m & (m + 1)) == 0 ? m + 1 : null;
    static int sets(Lst<string> B, string v) => B.Count(l => l.StartsWith(v + " = "));
    /// <summary>a whole operand only: what stands in front and behind binds no tighter than the shift or the difference replaced (start, `(`, `= `, `return `, `, ` in front; `;`, `)`, `, ` or a compare or logic operator behind)</summary>
    static bool whole(string l, int at, int len, bool diff = false) {
        string pre = l[..at], post = l[(at + len)..];
        bool okPre = pre.Length == 0 || pre.EndsWith("(") && !(pre.Length >= 2 && char.IsLetterOrDigit(pre[^2])) || pre.EndsWith("= ") && !pre.EndsWith("== ") && !pre.EndsWith("!= ") || pre.EndsWith("return ") || pre.EndsWith(", ");
        // a difference that stands first may have further terms behind it: `a - b + c` is `(a - b) + c`
        bool okPost = post.StartsWith(";") || post.StartsWith(")") || post.StartsWith(", ") || diff && (post.StartsWith(" + ") || post.StartsWith(" - ")) || System.Text.RegularExpressions.Regex.IsMatch(post, @"^ (?:<=?|>=?|==|!=|&&|\|\||\?|&|\||\^) ") && !post.StartsWith(" >> ") && !post.StartsWith(" << ");
        return okPre && okPost;
    }
    static string rep(string l, string pat, string with, bool diff = false) {
        for (int at = l.IndexOf(pat, StringComparison.Ordinal); at >= 0; at = l.IndexOf(pat, at + 1, StringComparison.Ordinal))
            if (whole(l, at, pat.Length, diff)) { l = l[..at] + with + l[(at + pat.Length)..]; at += with.Length - 1; }
        return l;
    }
    static string rx(string l, Rx r, Func<M, string?> f, bool diff = false) {
        for (int guard = 0; guard < 64; guard++) {
            bool done = true;
            foreach (var m in r.finditer(l)) { int at = (int)m.start(), len = (int)(m.end() - m.start()); if (!whole(l, at, len, diff) || f(m) is not { } w) continue; l = l[..at] + w + l[(at + len)..]; done = false; break; }
            if (done) break;
        }
        return l;
    }
    static readonly Rx Q4 = re.compile(@"\((\w+) \+ \(\1 >> 31 & (\d+)\)\) >> (\d+)"), Q8 = re.compile(@"\b(\w+) \+ \(s8\)\(u8\)\(\(u4\)\(s4\)\(\1 >> 63\) & (\d+)u\) >> (\d+)"),
        R4 = re.compile(@"\(\((\w+) \+ \(\1 >> 31 & (\d+)\)\) & \2\) - \(\1 >> 31 & \2\)"),
        Q4b = re.compile(@"\((\w+) >> 31 & (\d+)\) \+ \1 >> (\d+)"), Q4c = re.compile(@"\b(\w+) \+ \(\1 >> 31 & (\d+)\) >> (\d+)");
    static string quot(string l, Func<string, string?> ty) {
        // the forms hold for a signed x of up to 4 bytes (the 8-byte form for an 8-byte x) only (review 12, finding 7)
        bool s4(string x) => ty(x) is "s4" or "s2" or "s1"; bool s8(string x) => ty(x) is "s8";
        l = rx(l, R4, m => s4(m.g(1)) && pow2(long.Parse(m.g(2))) is long D ? $"{m.g(1)} % {D}" : null, true);
        foreach (var q in new[] { Q4b, Q4c }) l = rx(l, q, m => s4(m.g(1)) && pow2(long.Parse(m.g(2))) is long D && (long)Math.Log2(D) == long.Parse(m.g(3)) ? $"{m.g(1)} / {D}" : null);
        l = rx(l, Q4, m => s4(m.g(1)) && pow2(long.Parse(m.g(2))) is long D && (long)Math.Log2(D) == long.Parse(m.g(3)) ? $"{m.g(1)} / {D}" : null);
        return rx(l, Q8, m => s8(m.g(1)) && pow2(long.Parse(m.g(2))) is long D && (long)Math.Log2(D) == long.Parse(m.g(3)) ? $"{m.g(1)} / {D}i64" : null);
    }

    static Func<string, string?> types(Src s) => v => v.Length > 1 && v[0] == 'a' && char.IsDigit(v[1]) ? s.formals().Get(v) : v.Length > 1 && v[0] == 'v' && char.IsDigit(v[1]) ? s.type(v).Item1 : null;
    public static Src apply(Src s) {
        var B = s.body; Src? o = null; Lst<string> L = B; var ty = types(s);
        // the sign and the sum in temporaries of their own (shared by a quotient and a remainder)
        for (int i = 0; i < L.Count; i++) {
            if (SIGN.match(L[i]) is not { } sm || pow2(long.Parse(sm.g(3))) is not long D) continue;
            string S = sm.g(1), X = sm.g(2), M = sm.g(3);
            if (sets(L, S) != 1 || X[0] is not ('a' or 'v') || ty(X) is not ("s4" or "s2" or "s1")) continue;
            int j = Enumerable.Range(i + 1, L.Count - i - 1).FirstOrDefault(k => SUM.match(L[k]) is { } q && (q.g(2) == X && q.g(3) == S || q.g(2) == S && q.g(3) == X), -1); if (j < 0) continue;
            string T = SUM.match(L[j])!.g(1); if (sets(L, T) != 1) continue;
            // x keeps its value from the sign to the last reader of the sign or the sum, and nothing in between opens or closes a block (no way back in)
            int last = Enumerable.Range(j + 1, L.Count - j - 1).LastOrDefault(k => word(S).Has(L[k]) || word(T).Has(L[k]), -1); if (last < 0) continue;
            if (Enumerable.Range(i + 1, last - i).Any(k => L[k].StartsWith(X + " = ") || L[k].EndsWith("{") || L[k].StartsWith("}") || L[k].EndsWith(":") || L[k].EndsWith(": ;"))) continue;
            int k2 = (int)Math.Log2(D);
            o ??= s.copy(); L = o.body; bool any = false;
            for (int k = j + 1; k < L.Count; k++) {
                string l = L[k], l0 = l;
                l = rep(rep(l, $"({T} & {M}) - {S}", $"{X} % {D}", true), $"{T} >> {k2}", $"{X} / {D}");
                if (l != l0) { L[k] = l; any = true; }
            }
            if (!any) continue;
            foreach (var v in new[] { T, S }) if (!L.Where((l, k) => !l.StartsWith(v + " = ")).Any(l => word(v).Has(l))) { for (int k = 0; k < L.Count; k++) if (L[k].StartsWith(v + " = ")) L[k] = ""; o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); }
        }
        // the remainder with a jump (operands of up to 4 bytes): `v = x & (INT_MIN | m); if (v < 0) { v = (v - 1 | -2^k) + 1; }`
        for (int i = 0; i + 3 < L.Count; i++) {
            if (RAND.match(L[i]) is not { } am || L[i + 1] != $"if ({am.g(1)} < 0) {{" || RFIX.match(L[i + 2]) is not { } fm || fm.g(1) != am.g(1) || L[i + 3] != "}") continue;
            long c1 = long.Parse(am.g(3)), c2 = -long.Parse(fm.g(2)); if (pow2(c2 - 1) is not long D || c1 != int.MinValue + (D - 1) || ty(am.g(2)) is not ("s4" or "s2" or "s1")) continue;
            o ??= s.copy(); L = o.body; L[i] = $"{am.g(1)} = {am.g(2)} % {D};"; L[i + 1] = L[i + 2] = L[i + 3] = "";
        }
        if (o is null) return s;
        for (int k = 0; k < L.Count; k++) L[k] = quot(L[k], ty);
        o.body = new(L.Where(l => l != "")); return o;
    }

    /// <summary>the same forms written out inline in one expression (no temporaries)</summary>
    public static Src inline(Src s) {
        bool ch = false; var L = new Lst<string>(s.body);
        var ty = types(s); for (int k = 0; k < L.Count; k++) { string l0 = L[k]; L[k] = quot(L[k], ty); if (L[k] != l0) ch = true; }
        if (!ch) return s; var o = s.copy(); o.body = L; return o;
    }
}
