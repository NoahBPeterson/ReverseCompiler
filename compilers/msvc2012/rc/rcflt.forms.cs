using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>rcflt.forms: per-place scalar-float source forms inferred from the bytes alone,
/// each grounded in verified MSVC 2012 c2.dll routines and returning standard
/// Lst&lt;(string kind, string name, Alt step)&gt; compatible with rcalt.alternatives.
///
/// Five form families:
///   1. Operand order, sum/dot-product permutation, and np4 barriers
///      [FactCanonSort 100ac2c0, OptLeftWeightTree 100abf60, OptHashNode 100ac8c0]
///      - flt_comm  : per-site commutative operand swap `a + b` &lt;-&gt; `b + a` and `a * b` &lt;-&gt; `b * a`
///      - flt_sum3  : reorder 3-term float sums `(A + B) + C` -&gt; `(B + A) + C`, `(A + C) + B`,
///                    `(B + C) + A`, `A + (B + C)`, plus batch canonical `y+x+z -&gt; x+y+z`
///      - flt_np4   : strip `np4(expr)` -&gt; `(expr)` per-site and all-at-once
///      - flt_cmp   : flip float comparison `a &lt; b` &lt;-&gt; `b &gt; a`, `a &lt;= b` &lt;-&gt; `b &gt;= a`
///
///   2. Named float variable vs re-read / nested expression
///      [GoptSingleUseCopyProp 1010c770, GoptSingleUseCopyPropLegal 1009b880,
///       GoptCommonSubExpression 101565b0, GoptCanCopyValue 1010f280,
///       NColPrioritizeCandidates 10184d70]
///      - flt_reread  : hoist repeated `*(f4/f8*)p` load to named local; re-read named float load
///                      variable at uses; reuse already-loaded `U_v.oK` field instead of reloading
///      - flt_inline  : inline single-use named `f4`/`f8` local; collapse `t = expr; ... v = t;`
///      - flt_outline : hoist repeated float subexpression to named local; outline nested float
///                      subexpression into `f4 v[1]` (blocks GoptSingleUseCopyProp re-fold) or `np4`
///
///   3. Float constants and float-vs-integer stores/copies
///      [LoTurnFloatIntoInt 1014dfb0, GrgIdentifyCandidates 100de7e0,
///       MscIsFloatOrVectorConstant 10068180, ItfBuildCallInterf 100d0d40]
///      - flt_zero    : `*(s4/u4*)p = 0` &lt;-&gt; `*(f4*)p = 0.0f` &lt;-&gt; `*(f4*)p = np4(0.0f)` (xorps),
///                      union `mK_1_4.f = 0` &lt;-&gt; `mK_5_4.f = 0.0f`, literal store &lt;-&gt; int bits / np4
///      - flt_intcopy : `*(s4*)d = *(s4*)s` &lt;-&gt; `*(f4*)d = *(f4*)s` &lt;-&gt; `f4 t = *(f4*)s; *(f4*)d = t;`
///      - flt_dat     : `extern "C" f4/f8 DAT_*` -&gt; exact PE `.rdata` literal, `static const`, or
///                      `extern "C" const`; plus reverse literal -&gt; hoisted `f4` local / `static const`
///
///   4. Three neighbouring float fields (Vec3) through a member pointer / struct copy / unwrap
///      [BuildArgMap 100b9e10, ActualsToFormals 10060930, GoptSingleUseCopyProp 1010c770,
///       NColFoldTooCheap, NColPrioritizeCandidates 10184d70, LoMBAssign 10045f80]
///      - flt_ptr3  : route 3/4 neighbouring `*(f4*)((s8)p + K, K+4, K+8)` through a member pointer
///                    `P q = (P)((s8)p + K);` or `const V3_*` or `static __forceinline` by-ref `const V3_&amp;`
///      - flt_vec3  : collapse 3-field `U_v` copy `v.o0/o4/o8 = *(f4*)...` -&gt; `v = *(U_v*)p;`,
///                    unwrap non-addr-taken `struct U_v { f4 o0; f4 o4; f4 o8; }` -&gt; 3 loose `f4` locals
///
///   5. Scalar float arithmetic idioms
///      [OptConstFold 100aabd0, LoLowerTuple 10146070]
///      - flt_arith : `-x` &lt;-&gt; `0.0f - x`, `*(f4) * (1.0f / d)` &lt;-&gt; `/ d`</summary>
public static partial class rcflt {

    // =========================================================================
    // Public entry points
    // =========================================================================

    static readonly Regex RX_FLT_OP_COUNT = new(@"\*\(f[48]\*\)|\b(?:f4|f8)\b|\d+\.\d+(?:e[+-]?\d+)?f|\bsqrtf?\(", RegexOptions.Compiled);

    /// <summary>Count scalar-float operations/references in body.</summary>
    public static int scalar_float_ops(Src s) => s.body.Sum(l => RX_FLT_OP_COUNT.Matches(l).Count);

    /// <summary>True if the source contains scalar float locals, loads/stores, or literals.</summary>
    public static bool has_scalar_flt(Src s) => scalar_float_ops(s) > 0 || s.decl.Any(d => d.StartsWith("f4 ") || d.StartsWith("f8 "));

    /// <summary>Return all per-place scalar-float alternatives in rcalt-compatible tuple format.</summary>
    public static Lst<(string kind, string name, Alt step)> alternatives(Src s) => alternatives(s, null);

    /// <summary>Return scalar-float alternatives, optionally restricted to one family
    /// ("f1", "f2", "f3", "f4", "f5").</summary>
    public static Lst<(string kind, string name, Alt step)> alternatives(Src s, string? onlyFamily) {
        var M = new Lst<(string kind, string name, Alt step)>();
        if (env("RC_FLTFORMS") == "0" || !has_scalar_flt(s)) return M;
        bool want(string f) => string.IsNullOrEmpty(onlyFamily) || onlyFamily == f;
        if (want("f1")) {
            addFamily1OrderAndNp4(s, M);
        }
        if (want("f2")) {
            addFamily2NameAndReread(s, M);
        }
        if (want("f3")) {
            addFamily3ConstantsAndStores(s, M);
        }
        if (want("f4")) {
            addFamily4TripleAndPtr(s, M);
        }
        if (want("f5")) {
            addFamily5Arith(s, M);
        }
        return M;
    }

    // =========================================================================
    // Shared C++ expression parser & scanning helpers
    // =========================================================================

    static readonly Regex RX_DECL = new(@"^(?:__declspec\(align\(\d+\)\)\s+)?(f4|f8|s1|u1|s2|u2|s4|u4|s8|u8|P|PR|PC|PCR|U_v\d+)\s+(v\d+)(\[\d+\])?;$", RegexOptions.Compiled);
    static readonly Regex RX_SET = new(@"^(v\d+) = (.+);$", RegexOptions.Compiled);
    static readonly Regex RX_FIELD_SET = new(@"^(v\d+\.(?:o\d+|m\d+_\d+_\d+\.f)) = (.+);$", RegexOptions.Compiled);
    static readonly Regex RX_F4_LOAD = new(@"\*\((f[48])\*\)", RegexOptions.Compiled);
    static readonly Regex RX_IDENT = new(@"\b([A-Za-z_]\w*)\b", RegexOptions.Compiled);
    static readonly Regex RX_CALL_SIDE = new(@"\b(?!np4\b|cv\b|bc\b|sqrtf?\b|fabsf?\b|sizeof\b|if\b|while\b|for\b|switch\b|return\b|rc_f\w*\b|_mm_\w+)([A-Za-z_]\w*)(?:<[^>]+>)?\s*\(", RegexOptions.Compiled);
    static readonly Regex RX_STRUCT_V3 = new(@"^struct\s+(?:__declspec\(align\(\d+\)\)\s+)?(U_v\d+)\s*\{\s*f4\s+o0;\s*f4\s+o4;\s*f4\s+o8;\s*\};$", RegexOptions.Compiled);
    static readonly Regex RX_UNION_DEF = new(@"^union\s+(?:__declspec\(align\(\d+\)\)\s+)?(U_v\d+)\s*\{\s*(.+?)\s*\};$", RegexOptions.Compiled);
    static readonly Regex RX_EXT_FLT_DAT = new(@"^extern\s+""C""\s+(const\s+)?(f[48])\s+(DAT_([0-9a-fA-F]+));$", RegexOptions.Compiled);
    static readonly Regex RX_TYPE_CAST = new(@"^(?:(?:const|volatile|struct|union|unsigned|signed)\s+)*(?:[suf][1248]|P|PR|PC|PCR|void|char|short|int|long|float|double|__int64|__m128[id]?|U_v\d+|V3_|B\d+)(?:\s*(?:const|volatile|\*))*$", RegexOptions.Compiled);

    static bool isStraight(string l) =>
        l.EndsWith(";") && !l.Contains('{') && !l.Contains('}') &&
        !l.StartsWith("return") && !l.StartsWith("goto ") && !l.StartsWith("break") &&
        !l.StartsWith("continue") && !l.EndsWith(": ;") && !l.StartsWith("case ") && !l.StartsWith("default:");

    static bool hasWord(string text, string ident) => Regex.IsMatch(text, $@"\b{Regex.Escape(ident)}\b");
    static string replaceWord(string text, string ident, string rep) => Regex.Replace(text, $@"\b{Regex.Escape(ident)}\b", _ => rep);

    static string replaceExprBoundary(string text, string expr, string rep) {
        if (string.IsNullOrEmpty(expr)) return text;
        bool endIdent = char.IsLetterOrDigit(expr[^1]) || expr[^1] == '_';
        if (!endIdent) return text.Replace(expr, rep);
        return Regex.Replace(text, Regex.Escape(expr) + @"(?![A-Za-z0-9_])", _ => rep);
    }

    static int closeDelim(string s, int open) {
        if (open < 0 || open >= s.Length) return -1;
        char op = s[open], cl = op == '(' ? ')' : op == '[' ? ']' : '}';
        int d = 0;
        for (int i = open; i < s.Length; i++) {
            if (s[i] == op) d++;
            else if (s[i] == cl && --d == 0) return i;
        }
        return -1;
    }

    static int operandEnd(string s, int start) {
        int i = start;
        while (i < s.Length && s[i] == ' ') i++;
        if (i >= s.Length) return -1;
        while (i < s.Length) {
            if (s[i] is '&' or '*' or '-' or '+' or '~' or '!') {
                i++;
                while (i < s.Length && s[i] == ' ') i++;
                continue;
            }
            if (s[i] == '(') {
                int cl = closeDelim(s, i);
                if (cl < 0) return -1;
                string inside = s[(i + 1)..cl].Trim();
                bool looksCast = RX_TYPE_CAST.IsMatch(inside);
                i = cl + 1;
                if (looksCast) { while (i < s.Length && s[i] == ' ') i++; continue; }
                break;
            }
            if (char.IsLetterOrDigit(s[i]) || s[i] == '_') {
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                break;
            }
            return -1;
        }
        while (i < s.Length) {
            if (s[i] == '(' || s[i] == '[') {
                int cl = closeDelim(s, i);
                if (cl < 0) return -1;
                i = cl + 1;
            } else if (s[i] == '.') {
                i++;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            } else if (i + 1 < s.Length && s[i] == '-' && s[i + 1] == '>') {
                i += 2;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            } else break;
        }
        return i > start ? i : -1;
    }

    static bool stmtWritesMem(string l) =>
        l.StartsWith("*") || l.StartsWith("DAT_") || l.StartsWith("((") || l.Contains("_Interlocked") ||
        l.Contains("_mm_store") || RX_CALL_SIDE.IsMatch(l) ||
        (l.Contains("->") && l.Contains(" = ") && l.IndexOf("->") < l.IndexOf(" = "));

    static string? lhsVar(string l) {
        var m = RX_SET.Match(l);
        if (m.Success) return m.Groups[1].Value;
        int eq = l.IndexOf(" = ");
        if (eq > 0) {
            var id = Regex.Match(l[..eq].Trim(), @"^(v\d+|a\d+)(?:\.|\[)");
            if (id.Success) return id.Groups[1].Value;
        }
        return null;
    }

    static Dictionary<string, (string type, bool isArr, int declIdx)> localDecls(Src s) {
        var D = new Dictionary<string, (string, bool, int)>();
        for (int i = 0; i < s.decl.Count; i++) {
            var m = RX_DECL.Match(s.decl[i].Trim());
            if (m.Success) D[m.Groups[2].Value] = (m.Groups[1].Value, m.Groups[3].Success, i);
        }
        return D;
    }

    static bool isFltType(string t) => t is "f4" or "f8";

    static string freshVar(Src s, string prefix = "v") {
        long mx = 0;
        var rx = new Regex($@"\b{prefix}(\d+)\b");
        foreach (string l in s.head.Concat(s.decl).Concat(s.body))
            foreach (Match m in rx.Matches(l))
                mx = Math.Max(mx, long.Parse(m.Groups[1].Value));
        return $"{prefix}{mx + 1}";
    }

    static void ensureNp4(Src o) {
        if (o.head.Any(h => h.Contains("np4("))) return;
        o.head = o.head.Copy();
        int at = 0;
        while (at < o.head.Count && (o.head[at].StartsWith("#include") || o.head[at].StartsWith("typedef "))) at++;
        o.head.Insert(at, "static __forceinline f4 np4(f4 x) { return x; }");
    }

    static void insertTypeDefInHead(Src o, string line) {
        if (o.head.Any(h => h.Trim() == line.Trim())) return;
        o.head = o.head.Copy();
        int at = 0;
        while (at < o.head.Count && (o.head[at].StartsWith("#include") || o.head[at].StartsWith("typedef ") || o.head[at].StartsWith("template<") || o.head[at].StartsWith("static __forceinline")))
            at++;
        o.head.Insert(at, line);
    }

    static void insertHeadBeforeFn(Src o, string line) {
        if (o.head.Any(h => h.Trim() == line.Trim())) return;
        o.head = o.head.Copy();
        int at = o.head.Count - 1;
        while (at > 0 && (o.head[at - 1].StartsWith("//") || o.head[at - 1].Trim() == "")) at--;
        o.head.Insert(at, line);
    }

    static string shortLabel(string s, int maxLen = 36) => s.Length <= maxLen ? s : s[..maxLen] + "..";

    static bool trySplitTypedStore(string l, out string ty, out string ptr, out string rhs) {
        ty = ptr = rhs = "";
        var m = Regex.Match(l, @"^\*\((f4|f8|s4|u4)\*\)");
        if (!m.Success || !l.EndsWith(";")) return false;
        ty = m.Groups[1].Value;
        int end = operandEnd(l, m.Length);
        if (end < 0 || end + 3 >= l.Length || l[end..(end + 3)] != " = ") return false;
        ptr = l[m.Length..end];
        rhs = l[(end + 3)..^1];
        return true;
    }

    // Minimal exact C++ expression AST for float expressions (guarantees 100% syntax-safe rewrites)
    sealed class Expr {
        public string op = "#"; // "#", "+", "-", "*", "/", "neg", "call", "paren", "cmp", "other"
        public string text = "";
        public int start, end;
        public Expr? left, right;
        public List<Expr>? args;
    }

    sealed class ExprParser(string src) {
        int i;
        static readonly Regex NUM = new(@"^(?:0x[0-9a-fA-F]+|\d+\.?\d*(?:[eE][+-]?\d+)?)(?:ui64|i64|u|f)?", RegexOptions.Compiled);
        void ws() { while (i < src.Length && src[i] == ' ') i++; }
        static int prec(string o) => o switch {
            "," => 0, "=" or "?" or ":" => 1, "||" => 2, "&&" => 3, "|" => 4, "^" => 5, "&" => 6,
            "==" or "!=" => 7, "<" or ">" or "<=" or ">=" => 8, "<<" or ">>" => 9,
            "+" or "-" => 10, "*" or "/" or "%" => 11, _ => -1
        };
        string peekOp() {
            ws();
            if (i >= src.Length) return "";
            if (i + 1 < src.Length) {
                string two = src.Substring(i, 2);
                if (prec(two) >= 0) return two;
            }
            string one = src.Substring(i, 1);
            return prec(one) >= 0 ? one : "";
        }
        public Expr parseAll() {
            var r = parseBin(0);
            ws();
            if (i != src.Length) throw new FormatException();
            return r;
        }
        Expr parseBin(int minP) {
            ws();
            int s = i;
            var l = parseUn();
            for (;;) {
                string o = peekOp();
                int p = o == "" ? -1 : prec(o);
                if (p < minP || p < 0) return l;
                i += o.Length;
                var r = parseBin(p + 1);
                string kind = o is "+" or "-" or "*" or "/" ? o
                    : o is "<" or ">" or "<=" or ">=" or "==" or "!=" ? "cmp" : "other";
                l = new Expr { op = kind, text = src[s..i], start = s, end = i, left = l, right = r };
            }
        }
        Expr parseUn() {
            ws();
            int s = i;
            if (i >= src.Length) throw new FormatException();
            char c = src[i];
            if (c == '-') {
                i++;
                var a = parseUn();
                return a.op == "#" && char.IsDigit(a.text[0])
                    ? new Expr { op = "#", text = src[s..i], start = s, end = i }
                    : new Expr { op = "neg", text = src[s..i], start = s, end = i, left = a };
            }
            if (c is '!' or '~' or '&' or '*') {
                i++;
                _ = parseUn();
                return new Expr { op = "#", text = src[s..i], start = s, end = i };
            }
            if (c == '(') {
                int cl = closeDelim(src, i);
                if (cl < 0) throw new FormatException();
                string inside = src[(i + 1)..cl].Trim();
                if (RX_TYPE_CAST.IsMatch(inside) || inside.EndsWith("*") || inside.Contains("(*)")) {
                    i = cl + 1;
                    _ = parseUn();
                    return new Expr { op = "#", text = src[s..i], start = s, end = i };
                }
                i++;
                var inner = parseBin(0);
                ws();
                if (i >= src.Length || src[i] != ')') throw new FormatException();
                i++;
                var node = new Expr { op = "paren", text = src[s..i], start = s, end = i, left = inner };
                return parsePost(s, node);
            }
            if (char.IsDigit(c)) {
                var nm = NUM.Match(src[i..]);
                if (!nm.Success) throw new FormatException();
                i += nm.Length;
                return new Expr { op = "#", text = src[s..i], start = s, end = i };
            }
            if (char.IsLetter(c) || c == '_') {
                while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) i++;
                return parsePost(s, new Expr { op = "#", text = src[s..i], start = s, end = i });
            }
            throw new FormatException();
        }
        Expr parsePost(int s, Expr cur) {
            while (i < src.Length) {
                if (src[i] == '.') {
                    i++;
                    while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) i++;
                    cur = new Expr { op = "#", text = src[s..i], start = s, end = i };
                } else if (i + 1 < src.Length && src[i] == '-' && src[i + 1] == '>') {
                    i += 2;
                    while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) i++;
                    cur = new Expr { op = "#", text = src[s..i], start = s, end = i };
                } else if (src[i] == '(') {
                    i++;
                    var args = new List<Expr>();
                    ws();
                    if (i < src.Length && src[i] != ')') {
                        args.Add(parseBin(1));
                        ws();
                        while (i < src.Length && src[i] == ',') { i++; args.Add(parseBin(1)); ws(); }
                    }
                    if (i >= src.Length || src[i] != ')') throw new FormatException();
                    i++;
                    cur = new Expr { op = "call", text = src[s..i], start = s, end = i, left = cur, args = args };
                } else if (src[i] == '[') {
                    i++;
                    _ = parseBin(0);
                    ws();
                    if (i >= src.Length || src[i] != ']') throw new FormatException();
                    i++;
                    cur = new Expr { op = "#", text = src[s..i], start = s, end = i };
                } else if (src[i] == '<' && cur.text is "cv" or "bc") {
                    int gt = src.IndexOf('>', i);
                    if (gt < 0) throw new FormatException();
                    i = gt + 1;
                } else break;
            }
            return cur;
        }
    }

    static Expr? tryParseExpr(string e) {
        try { return new ExprParser(e).parseAll(); } catch { return null; }
    }

    static bool looksFloatExpr(string e, HashSet<string> fltVars, HashSet<string> fltStructs) {
        if (e.Contains("*(f4*)") || e.Contains("*(f8*)") || e.Contains("np4(") || e.Contains("sqrtf(") || Regex.IsMatch(e, @"\d+\.\d+(?:e[+-]?\d+)?f"))
            return true;
        foreach (Match m in RX_IDENT.Matches(e)) {
            string id = m.Groups[1].Value;
            if (fltVars.Contains(id) || fltStructs.Contains(id)) return true;
        }
        return false;
    }

    static (HashSet<string> fltVars, HashSet<string> fltStructs) floatSymbols(Src s) {
        var fv = new HashSet<string>();
        var fs = new HashSet<string>();
        foreach (var (v, info) in localDecls(s)) {
            if (isFltType(info.type)) fv.Add(v);
        }
        foreach (var (a, t) in s.formals().Items) {
            if (isFltType(t)) fv.Add(a);
        }
        foreach (string h in s.head) {
            var em = RX_EXT_FLT_DAT.Match(h.Trim());
            if (em.Success) fv.Add(em.Groups[3].Value);
            var sm = RX_STRUCT_V3.Match(h.Trim());
            if (sm.Success) {
                foreach (var (v, info) in localDecls(s))
                    if (info.type == sm.Groups[1].Value) fs.Add(v);
            }
        }
        return (fv, fs);
    }

    static bool extractRhsExpr(string l, out int rhsStart, out string rhs) {
        rhsStart = -1; rhs = "";
        if (isStraight(l)) {
            int eq = l.IndexOf(" = ");
            if (eq > 0 && l.EndsWith(";")) {
                rhsStart = eq + 3;
                rhs = l[rhsStart..^1];
                return true;
            }
        } else if (l.StartsWith("if (") && l.EndsWith(") {")) {
            rhsStart = 4;
            rhs = l[4..^3];
            return true;
        } else if (l.StartsWith("return ") && l.EndsWith(";")) {
            rhsStart = 7;
            rhs = l[7..^1];
            return true;
        }
        return false;
    }

    // =========================================================================
    // FAMILY 1: Commutative order, 3-term sum/dot permutation, np4, comparisons
    // [FactCanonSort 100ac2c0, OptLeftWeightTree 100abf60, OptHashNode 100ac8c0]
    // =========================================================================

    static void addFamily1OrderAndNp4(Src s, Lst<(string, string, Alt)> M) {
        var (fv, fs) = floatSymbols(s);

        // 1c. Strip `np4(x)` -> `(x)` (all-at-once and per-line)
        var np4Lines = s.body.Where(l => l.Contains("np4(")).Distinct().ToList();
        if (np4Lines.Count > 0) {
            M.Add(("flt_np4", $"strip all np4() ({np4Lines.Count} lines)", q => stripNp4(q, null)));
            foreach (string ln in np4Lines.Take(10)) {
                string snap = ln;
                M.Add(("flt_np4", $"strip np4() : {shortLabel(snap, 30)}", q => stripNp4(q, snap)));
            }
        }

        // 1a & 1b. Commutative `*` / `+` swaps and 3-term sum/dot-product permutations
        var commAdded = new HashSet<string>();
        var sum3Sites = new List<(string lineSnap, string orig, string b_a_c, string a_c_b, string b_c_a, string rassoc)>();
        int commCount = 0;

        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i];
            if (!extractRhsExpr(l, out int rhsStart, out string rhs)) continue;
            if (!looksFloatExpr(rhs, fv, fs)) continue;
            if (tryParseExpr(rhs) is not { } root) continue;

            // Collect AST nodes
            var nodes = new List<Expr>();
            void walk(Expr e) {
                nodes.Add(e);
                if (e.left is not null) walk(e.left);
                if (e.right is not null) walk(e.right);
                if (e.args is not null) foreach (var a in e.args) walk(a);
            }
            walk(root);

            // 1b. 3-term float sums `(A + B) + C`
            foreach (var n in nodes) {
                if (n.op != "+" || n.left is not { op: "+" } L || n.right is not { } C) continue;
                if (!looksFloatExpr(n.text, fv, fs)) continue;
                string A = L.left!.text.Trim(), B = L.right!.text.Trim(), Cs = C.text.Trim();
                if (A == B && B == Cs) continue;
                string orig = n.text;
                string b_a_c = $"{B} + {A} + {Cs}";
                string a_c_b = $"{A} + {Cs} + {B}";
                string b_c_a = $"{B} + {Cs} + {A}";
                string rassoc = $"{A} + ({B} + {Cs})";
                if (sum3Sites.All(x => x.orig != orig))
                    sum3Sites.Add((l, orig, b_a_c, a_c_b, b_c_a, rassoc));
            }

            // 1a. Binary commutative `+` and `*` order control via `FactCanonSort 100ac2c0` / `OptLeftWeightTree 100abf60`:
            //     Plain `a * b -> b * a` is re-sorted back by FactCanonSort; wrapping an operand in `np4(...)`
            //     or a `[1]` leaf (scalar analogue of rcalt.leaf.cs) actually flips operand order / register destination.
            foreach (var n in nodes) {
                if (commCount >= 14) break;
                if (n.op is not ("+" or "*") || n.left is null || n.right is null) continue;
                string lt = n.left.text.Trim(), rt = n.right.text.Trim();
                if (lt == rt) continue;
                if (lt.Contains("i64") || rt.Contains("i64") || lt.StartsWith("(s8)") || rt.StartsWith("(s8)") || lt.StartsWith("(u8)") || rt.StartsWith("(u8)")) continue;
                if (!looksFloatExpr(lt, fv, fs) || !looksFloatExpr(rt, fv, fs)) continue;
                if (n.op == "+" && n.left.op == "+") continue;
                // Only emit leaf-comm when operands differ in kind (e.g. mem load vs var, or struct field vs scalar var)
                bool lMem = lt.StartsWith("*(f"), rMem = rt.StartsWith("*(f");
                bool lFld = lt.Contains('.'), rFld = rt.Contains('.');
                if (lMem == rMem && lFld == rFld) continue;
                string orig = n.text;
                if (!commAdded.Add($"{l}@@{orig}")) continue;
                string lineSnap = l, origSnap = orig, lSnap = lt, rSnap = rt, opSnap = n.op;
                // Flip by making the lighter/non-preferred operand a [1] leaf or np4()
                string swapNp = $"np4({rSnap}) {opSnap} {lSnap}";
                M.Add(("flt_comm", $"comm np4({shortLabel(rSnap, 14)}) {opSnap} {shortLabel(lSnap, 14)}", q => {
                    var o = replaceExactInLine(q, lineSnap, origSnap, swapNp);
                    if (o is not null) ensureNp4(o);
                    return o;
                }));
                commCount++;
            }
        }

        // Batch canonicalize ALL 3-term sums `(B + A) + C` (fixes lifted `y + x + z` -> `x + y + z` across whole fn!)
        if (sum3Sites.Count > 1) {
            var allSites = sum3Sites.ToList();
            M.Add(("flt_sum3", $"swap first two of all {allSites.Count} 3-term float sums", q => {
                var o = q.copy(); bool any = false;
                for (int i = 0; i < o.body.Count; i++) {
                    foreach (var st in allSites) {
                        if (o.body[i].Contains(st.orig)) {
                            o.body[i] = o.body[i].Replace(st.orig, st.b_a_c);
                            any = true;
                        }
                    }
                }
                return any ? o : null;
            }));
            M.Add(("flt_sum3", $"right-associate all {allSites.Count} 3-term float sums", q => {
                var o = q.copy(); bool any = false;
                for (int i = 0; i < o.body.Count; i++) {
                    foreach (var st in allSites) {
                        if (o.body[i].Contains(st.orig)) {
                            o.body[i] = o.body[i].Replace(st.orig, st.rassoc);
                            any = true;
                        }
                    }
                }
                return any ? o : null;
            }));
        }
        foreach (var st in sum3Sites.Take(10)) {
            var s0 = st;
            M.Add(("flt_sum3", $"sum3 (B+A)+C : {shortLabel(s0.orig, 28)}", q => replaceExactInLine(q, s0.lineSnap, s0.orig, s0.b_a_c)));
            M.Add(("flt_sum3", $"sum3 (A+C)+B : {shortLabel(s0.orig, 28)}", q => replaceExactInLine(q, s0.lineSnap, s0.orig, s0.a_c_b)));
            M.Add(("flt_sum3", $"sum3 A+(B+C) : {shortLabel(s0.orig, 28)}", q => replaceExactInLine(q, s0.lineSnap, s0.orig, s0.rassoc)));
        }

        // 1d. Float comparison flip `a < b` <-> `b > a`, `a <= b` <-> `b >= a`
        int cmpAdded = 0;
        var seenCmp = new HashSet<string>();
        foreach (string l in s.body) {
            if (cmpAdded >= 10) break;
            if (!l.StartsWith("if (") || !l.EndsWith(") {")) continue;
            string cond = l[4..^3].Trim();
            if (cond.Contains("&&") || cond.Contains("||") || cond.StartsWith("!(")) continue;
            if (!looksFloatExpr(cond, fv, fs)) continue;
            var cm = Regex.Match(cond, @"^(.+?)\s+(<=|>=|<|>|==|!=)\s+(.+)$");
            if (!cm.Success) continue;
            string a = cm.Groups[1].Value.Trim(), op = cm.Groups[2].Value, b = cm.Groups[3].Value.Trim();
            if (a == b || a.Count(c => c == '(') != a.Count(c => c == ')')) continue;
            string flipOp = op switch { "<" => ">", ">" => "<", "<=" => ">=", ">=" => "<=", _ => op };
            string newLine = $"if ({b} {flipOp} {a}) {{";
            if (!seenCmp.Add(l)) continue;
            string snap = l, rep = newLine;
            M.Add(("flt_cmp", $"flip cmp : {shortLabel(cond, 30)}", q => {
                int idx = q.body.ToList().IndexOf(snap);
                if (idx < 0) return null;
                var o = q.copy();
                o.body[idx] = rep;
                return o;
            }));
            cmpAdded++;
        }
    }

    static Src? replaceExactInLine(Src s, string targetLine, string orig, string rep) {
        int idx = s.body.ToList().IndexOf(targetLine);
        if (idx < 0 || !s.body[idx].Contains(orig)) return null;
        var o = s.copy();
        int pos = o.body[idx].IndexOf(orig, StringComparison.Ordinal);
        o.body[idx] = o.body[idx][..pos] + rep + o.body[idx][(pos + orig.Length)..];
        return o;
    }

    static Src? stripNp4(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            if (onlyLine is not null && o.body[i] != onlyLine) continue;
            string cur = o.body[i];
            while (cur.Contains("np4(")) {
                int p = cur.IndexOf("np4(", StringComparison.Ordinal);
                int cl = closeDelim(cur, p + 3);
                if (cl < 0) break;
                string inner = cur[(p + 4)..cl];
                cur = cur[..p] + $"({inner})" + cur[(cl + 1)..];
                any = true;
            }
            o.body[i] = cur;
            if (onlyLine is not null && any) break;
        }
        return any ? o : null;
    }

    // =========================================================================
    // FAMILY 2: Named float variable vs re-read / nested expression
    // [GoptSingleUseCopyProp 1010c770, GoptCommonSubExpression 101565b0,
    //  GoptCanCopyValue 1010f280, NColPrioritizeCandidates 10184d70]
    // =========================================================================

    static void addFamily2NameAndReread(Src s, Lst<(string, string, Alt)> M) {
        var decls = localDecls(s);
        var (fv, fs) = floatSymbols(s);

        // 2a-i. Hoist repeated `*(f4/f8*)p` loads (read >= 2 times in a straight stretch) into named `f4/f8` local
        var repLoads = findRepeatedFltLoads(s);
        if (repLoads.Count > 1) {
            M.Add(("flt_reread", $"hoist all repeated float loads ({repLoads.Count})", q => {
                Src cur = q; bool any = false;
                for (int k = 0; k < 16; k++) {
                    var L = findRepeatedFltLoads(cur);
                    if (L.Count == 0) break;
                    var nxt = hoistRepeatedFltLoad(cur, L[0].loadExpr);
                    if (nxt is null) break;
                    cur = nxt; any = true;
                }
                return any ? cur : null;
            }));
        }
        foreach (var item in repLoads.Take(12)) {
            string exprSnap = item.loadExpr;
            M.Add(("flt_reread", $"hoist load {shortLabel(exprSnap, 28)} ({item.count}x)", q => hoistRepeatedFltLoad(q, exprSnap)));
        }

        // 2a-ii. Re-read a named `f4/f8` load variable (`v = *(f4*)p; ... v ...` -> `*(f4*)p` at uses)
        var loadVars = findRereadableFltVars(s, decls);
        if (loadVars.Count > 1) {
            M.Add(("flt_reread", $"re-read all float load vars ({loadVars.Count})", q => {
                Src cur = q; bool any = false;
                for (int k = 0; k < 20; k++) {
                    var L = findRereadableFltVars(cur, localDecls(cur));
                    if (L.Count == 0) break;
                    var nxt = rereadFltVar(cur, L[0]);
                    if (nxt is null) break;
                    cur = nxt; any = true;
                }
                return any ? cur : null;
            }));
        }
        foreach (string v in loadVars.Take(12)) {
            string vSnap = v;
            M.Add(("flt_reread", $"re-read float var {vSnap} at uses", q => rereadFltVar(q, vSnap)));
        }

        // 2a-iii. Reuse already-loaded `v.oK = *(f4*)p;` OR plain `vK = *(f4*)p;` instead of reloading `*(f4*)p`
        var fieldReuses = findFieldLoadReuses(s, decls);
        if (fieldReuses.Count > 0) {
            M.Add(("flt_reread", $"reuse already-loaded float vars/fields ({fieldReuses.Count})", q => applyFieldLoadReuses(q)));
        }

        // 2b. Inline single-use named `f4`/`f8` local & collapse copy chain `t = expr; ... v = t;`
        var singleUseFlt = new List<string>();
        foreach (var (v, info) in decls) {
            if (info.isArr || !isFltType(info.type)) continue;
            if (canInlineSingleUseFlt(s, v) is not null) singleUseFlt.Add(v);
        }
        if (singleUseFlt.Count > 1) {
            M.Add(("flt_inline", $"inline all single-use float vars ({singleUseFlt.Count})", q => {
                Src cur = q; bool any = false;
                for (int pass = 0; pass < 4; pass++) {
                    bool ch = false;
                    foreach (var (v, info) in localDecls(cur)) {
                        if (info.isArr || !isFltType(info.type)) continue;
                        if (inlineSingleUseFlt(cur, v) is { } nxt) { cur = nxt; any = true; ch = true; }
                    }
                    if (!ch) break;
                }
                return any ? cur : null;
            }));
        }
        foreach (string v in singleUseFlt.Take(14)) {
            string vSnap = v;
            M.Add(("flt_inline", $"inline single-use float {vSnap}", q => inlineSingleUseFlt(q, vSnap)));
        }

        // 2c. Outline complex float subexpressions (e.g. `a * b` or `a - b` inside long arithmetic lines)
        //     into `[1]`-element array (blocks GoptSingleUseCopyProp 1010c770) or `np4(...)` barrier
        var outlineSites = findFloatOutlineSites(s, fv, fs);
        foreach (var site in outlineSites.Take(10)) {
            string lineSnap = site.line, subSnap = site.sub;
            M.Add(("flt_outline", $"outline [1] : {shortLabel(subSnap, 28)}", q => outlineFltSubexpr(q, lineSnap, subSnap, asArray: true)));
            M.Add(("flt_outline", $"wrap np4() : {shortLabel(subSnap, 28)}", q => wrapSubInNp4(q, lineSnap, subSnap)));
        }
    }

    static List<(string loadExpr, string fty, int firstLine, int lastLine, int count)> findRepeatedFltLoads(Src s) {
        var found = new List<(string, string, int, int, int)>();
        var seen = new HashSet<string>();
        for (int a = 0; a < s.body.Count;) {
            if (!isStraight(s.body[a])) { a++; continue; }
            int b = a;
            while (b < s.body.Count && isStraight(s.body[b])) b++;
            var occ = new Dictionary<string, (string fty, List<int> lines)>();
            for (int i = a; i < b; i++) {
                string l = s.body[i];
                string rhs = trySplitTypedStore(l, out _, out _, out string r) ? r : l;
                int from = 0;
                while (from < rhs.Length) {
                    var m = RX_F4_LOAD.Match(rhs, from);
                    if (!m.Success) break;
                    int end = operandEnd(rhs, m.Index + m.Length);
                    if (end < 0) { from = m.Index + m.Length; continue; }
                    string full = rhs[m.Index..end];
                    if (!occ.TryGetValue(full, out var entry)) occ[full] = entry = (m.Groups[1].Value, new List<int>());
                    entry.lines.Add(i);
                    from = end;
                }
            }
            foreach (var (loadExpr, (fty, lines)) in occ) {
                if (lines.Count < 2 || !seen.Add(loadExpr)) continue;
                int first = lines[0], last = lines[^1];
                var deps = RX_IDENT.Matches(loadExpr).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
                bool ok = true;
                for (int k = first; k < last; k++) {
                    if (stmtWritesMem(s.body[k])) { ok = false; break; }
                    if (lhsVar(s.body[k]) is { } w && deps.Contains(w)) { ok = false; break; }
                }
                if (ok) found.Add((loadExpr, fty, first, last, lines.Count));
            }
            a = b;
        }
        return found.OrderByDescending(x => x.Item5).ToList();
    }

    static Src? hoistRepeatedFltLoad(Src s, string loadExpr) {
        var hit = findRepeatedFltLoads(s).FirstOrDefault(x => x.loadExpr == loadExpr);
        if (hit.loadExpr is null) return null;
        var o = s.copy();
        string v = freshVar(o);
        o.decl.Add($"{hit.fty} {v};");
        for (int i = hit.firstLine; i <= hit.lastLine; i++) {
            string l = o.body[i];
            if (trySplitTypedStore(l, out string stTy, out string stPtr, out string rhs))
                o.body[i] = $"*({stTy}*){stPtr} = {replaceExprBoundary(rhs, loadExpr, v)};";
            else
                o.body[i] = replaceExprBoundary(l, loadExpr, v);
        }
        o.body.Insert(hit.firstLine, $"{v} = {loadExpr};");
        return o;
    }

    static List<string> findRereadableFltVars(Src s, Dictionary<string, (string type, bool isArr, int declIdx)> decls) {
        var res = new List<string>();
        foreach (var (v, info) in decls) {
            if (info.isArr || !isFltType(info.type) || s.body.Any(l => l.Contains("&" + v))) continue;
            int def = -1, lastUse = -1, reads = 0;
            string rhs = "";
            var rx = new Regex($@"\b{v}\b");
            bool bad = false;
            for (int i = 0; i < s.body.Count; i++) {
                if (!rx.IsMatch(s.body[i])) continue;
                var sm = RX_SET.Match(s.body[i]);
                if (sm.Success && sm.Groups[1].Value == v) {
                    if (def >= 0 || rx.IsMatch(sm.Groups[2].Value)) { bad = true; break; }
                    def = i; rhs = sm.Groups[2].Value;
                } else {
                    if (def < 0) { bad = true; break; }
                    reads += rx.Matches(s.body[i]).Count;
                    lastUse = i;
                }
            }
            if (bad || def < 0 || reads < 1) continue;
            // Must be a pure memory load `*(f4*)...` or `*(f8*)...`
            if (!Regex.IsMatch(rhs, @"^\*\(f[48]\*\)") || operandEnd(rhs, 6) != rhs.Length) continue;
            var deps = RX_IDENT.Matches(rhs).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
            bool ok = true;
            for (int k = def + 1; k <= lastUse; k++) {
                if (!isStraight(s.body[k]) && k < lastUse) { ok = false; break; }
                if (k < lastUse && stmtWritesMem(s.body[k])) { ok = false; break; }
                if (k < lastUse && lhsVar(s.body[k]) is { } w && deps.Contains(w)) { ok = false; break; }
            }
            if (ok) res.Add(v);
        }
        return res;
    }

    static Src? rereadFltVar(Src s, string v) {
        var decls = localDecls(s);
        if (!findRereadableFltVars(s, decls).Contains(v)) return null;
        int def = s.body.ToList().FindIndex(l => RX_SET.Match(l) is { Success: true } m && m.Groups[1].Value == v);
        if (def < 0) return null;
        string rhs = RX_SET.Match(s.body[def]).Groups[2].Value;
        var o = s.copy();
        for (int i = def + 1; i < o.body.Count; i++) {
            if (hasWord(o.body[i], v)) o.body[i] = replaceWord(o.body[i], v, rhs);
        }
        o.body.RemoveAt(def);
        int di = o.decl.ToList().FindIndex(d => Regex.IsMatch(d.Trim(), $@"^f[48]\s+{v};$"));
        if (di >= 0) o.decl.RemoveAt(di);
        return o;
    }

    static List<(int defLine, string fieldExpr, string loadExpr)> findFieldLoadReuses(Src s, Dictionary<string, (string type, bool isArr, int declIdx)> decls) {
        var res = new List<(int, string, string)>();
        for (int a = 0; a < s.body.Count;) {
            if (!isStraight(s.body[a])) { a++; continue; }
            int b = a;
            while (b < s.body.Count && isStraight(s.body[b])) b++;
            var loaded = new Dictionary<string, (int line, string holder, string rootVar, HashSet<string> deps)>();
            for (int i = a; i < b; i++) {
                string l = s.body[i];
                int eq = l.IndexOf(" = ");
                string scan = eq > 0 ? l[(eq + 3)..^1] : l;
                foreach (var (loadExpr, info) in loaded) {
                    if (scan.Contains(loadExpr) && !l.StartsWith(info.holder + " = "))
                        res.Add((i, info.holder, loadExpr));
                }
                if (stmtWritesMem(l)) loaded.Clear();
                if (lhsVar(l) is { } w) {
                    foreach (var key in loaded.Where(kv => kv.Value.deps.Contains(w) || kv.Value.rootVar == w).Select(kv => kv.Key).ToList())
                        loaded.Remove(key);
                }
                var fm = RX_FIELD_SET.Match(l);
                if (fm.Success && Regex.IsMatch(fm.Groups[2].Value, @"^\*\(f[48]\*\)") && operandEnd(fm.Groups[2].Value, 6) == fm.Groups[2].Value.Length) {
                    string loadExpr = fm.Groups[2].Value;
                    var deps = RX_IDENT.Matches(loadExpr).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
                    loaded[loadExpr] = (i, fm.Groups[1].Value, fm.Groups[1].Value.Split('.')[0], deps);
                } else if (RX_SET.Match(l) is { Success: true } sm && decls.TryGetValue(sm.Groups[1].Value, out var d) && !d.isArr && isFltType(d.type)
                           && Regex.IsMatch(sm.Groups[2].Value, @"^\*\(f[48]\*\)") && operandEnd(sm.Groups[2].Value, 6) == sm.Groups[2].Value.Length) {
                    string loadExpr = sm.Groups[2].Value;
                    var deps = RX_IDENT.Matches(loadExpr).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
                    loaded[loadExpr] = (i, sm.Groups[1].Value, sm.Groups[1].Value, deps);
                }
            }
            // Also check an immediately following `if (...) {` condition!
            if (b < s.body.Count && s.body[b].StartsWith("if (")) {
                string cond = s.body[b];
                foreach (var (loadExpr, info) in loaded)
                    if (cond.Contains(loadExpr)) res.Add((b, info.holder, loadExpr));
            }
            a = b;
        }
        return res;
    }

    static Src? applyFieldLoadReuses(Src s) {
        var hits = findFieldLoadReuses(s, localDecls(s));
        if (hits.Count == 0) return null;
        var o = s.copy();
        bool any = false;
        foreach (var (line, field, loadExpr) in hits) {
            string l = o.body[line];
            if (l.StartsWith("if (")) {
                string nl = replaceExprBoundary(l, loadExpr, field);
                if (nl != l) { o.body[line] = nl; any = true; }
                continue;
            }
            int eq = l.IndexOf(" = ");
            if (eq < 0) continue;
            string rhs = l[(eq + 3)..];
            string nr = replaceExprBoundary(rhs, loadExpr, field);
            if (nr != rhs) { o.body[line] = l[..(eq + 3)] + nr; any = true; }
        }
        return any ? o : null;
    }

    static (int defLine, int useLine, string rhs)? canInlineSingleUseFlt(Src s, string v) {
        if (s.body.Any(l => l.Contains("&" + v))) return null;
        int defLine = -1, useLine = -1, totalReads = 0;
        string rhs = "";
        var rx = new Regex($@"\b{v}\b");
        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i];
            if (!rx.IsMatch(l)) continue;
            var sm = RX_SET.Match(l);
            if (sm.Success && sm.Groups[1].Value == v) {
                if (defLine >= 0 || rx.IsMatch(sm.Groups[2].Value)) return null;
                defLine = i; rhs = sm.Groups[2].Value;
            } else {
                totalReads += rx.Matches(l).Count;
                useLine = i;
            }
        }
        if (defLine < 0 || useLine <= defLine || totalReads != 1) return null;
        if (RX_CALL_SIDE.IsMatch(rhs) || rhs.Contains("volatile")) return null;
        // Skip trivial pure memory loads (covered by flt_reread)
        if (Regex.IsMatch(rhs, @"^\*\(f[48]\*\)") && operandEnd(rhs, 6) == rhs.Length) return null;
        var deps = RX_IDENT.Matches(rhs).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
        bool readsMem = rhs.Contains("*(") || rhs.Contains("DAT_");
        for (int k = defLine + 1; k < useLine; k++) {
            string l = s.body[k];
            if (!isStraight(l)) return null;
            if (lhsVar(l) is { } w && deps.Contains(w)) return null;
            if (readsMem && stmtWritesMem(l)) return null;
        }
        return (defLine, useLine, rhs);
    }

    static Src? inlineSingleUseFlt(Src s, string v) {
        if (canInlineSingleUseFlt(s, v) is not { } info) return null;
        var o = s.copy();
        o.body[info.useLine] = replaceWord(o.body[info.useLine], v, $"({info.rhs})");
        o.body.RemoveAt(info.defLine);
        int di = o.decl.ToList().FindIndex(d => Regex.IsMatch(d.Trim(), $@"^f[48]\s+{v};$"));
        if (di >= 0) o.decl.RemoveAt(di);
        return o;
    }

    static List<(string line, string sub)> findFloatOutlineSites(Src s, HashSet<string> fv, HashSet<string> fs) {
        var res = new List<(string line, string sub)>();
        var seen = new HashSet<string>();
        foreach (string l in s.body) {
            if (!isStraight(l) || !extractRhsExpr(l, out _, out string rhs)) continue;
            if (rhs.Length < 28 || !looksFloatExpr(rhs, fv, fs) || RX_CALL_SIDE.IsMatch(rhs)) continue;
            if (tryParseExpr(rhs) is not { } root) continue;
            void walk(Expr e, int depth) {
                if (depth >= 1 && e.op is "+" or "-" or "*" or "/" && e.text.Length >= 14 && e.text.Length < rhs.Length - 4
                    && looksFloatExpr(e.text, fv, fs) && !e.text.Contains("i64")) {
                    if (seen.Add($"{l}@@{e.text}")) res.Add((l, e.text));
                }
                if (e.left is not null) walk(e.left, depth + 1);
                if (e.right is not null) walk(e.right, depth + 1);
            }
            walk(root, 0);
        }
        return res.OrderByDescending(x => x.sub.Length).ToList();
    }

    static Src? outlineFltSubexpr(Src s, string targetLine, string sub, bool asArray) {
        int idx = s.body.ToList().IndexOf(targetLine);
        if (idx < 0 || !targetLine.Contains(sub)) return null;
        var o = s.copy();
        string v = freshVar(o);
        if (asArray) {
            o.decl.Add($"f4 {v}[1];");
            o.body[idx] = replaceExprBoundary(targetLine, sub, $"{v}[0]");
            o.body.Insert(idx, $"{v}[0] = {sub};");
        } else {
            o.decl.Add($"f4 {v};");
            o.body[idx] = replaceExprBoundary(targetLine, sub, v);
            o.body.Insert(idx, $"{v} = {sub};");
        }
        return o;
    }

    static Src? wrapSubInNp4(Src s, string targetLine, string sub) {
        int idx = s.body.ToList().IndexOf(targetLine);
        if (idx < 0 || !targetLine.Contains(sub) || targetLine.Contains($"np4({sub})")) return null;
        var o = s.copy();
        ensureNp4(o);
        int pos = o.body[idx].IndexOf(sub, StringComparison.Ordinal);
        o.body[idx] = o.body[idx][..pos] + $"np4({sub})" + o.body[idx][(pos + sub.Length)..];
        return o;
    }

    // =========================================================================
    // FAMILY 3: Float constants (0.0f int vs float store, float vs int copy, DAT_*)
    // [LoTurnFloatIntoInt 1014dfb0, GrgIdentifyCandidates 100de7e0,
    //  MscIsFloatOrVectorConstant 10068180, ItfBuildCallInterf 100d0d40]
    // =========================================================================

    static readonly Regex RX_INT_ZERO_STORE = new(@"^\*\(([su]4)\*\)(.+?) = 0u?;$", RegexOptions.Compiled);
    static readonly Regex RX_FLT_LIT_STORE = new(@"^\*\(f4\*\)(.+?) = (-?\d+\.\d+(?:[eE][+-]?\d+)?)f;$", RegexOptions.Compiled);
    static bool trySplitInt4Copy(string l, out string dst, out string src) {
        dst = src = "";
        if (!trySplitTypedStore(l, out string ty, out string ptr, out string rhs) || ty is not ("s4" or "u4")) return false;
        string r = rhs.Trim();
        // Strip optional outer cast `(s4)(...)` or `(u4)(...)`
        if ((r.StartsWith("(s4)(") || r.StartsWith("(u4)(")) && closeDelim(r, 4) == r.Length - 1) r = r[5..^1].Trim();
        else if (r.StartsWith("(s4)") || r.StartsWith("(u4)")) r = r[4..].Trim();
        if (!r.StartsWith("*(s4*)") && !r.StartsWith("*(u4*)")) return false;
        int end = operandEnd(r, 6);
        if (end != r.Length) return false;
        dst = ptr;
        src = r[6..];
        return true;
    }

    static bool trySplitFlt4Copy(string l, out string dst, out string src) {
        dst = src = "";
        if (!trySplitTypedStore(l, out string ty, out string ptr, out string rhs) || ty != "f4") return false;
        string r = rhs.Trim();
        if (!r.StartsWith("*(f4*)")) return false;
        int end = operandEnd(r, 6);
        if (end != r.Length) return false;
        dst = ptr;
        src = r[6..];
        return true;
    }
    static readonly Regex RX_UNION_ZERO_INT = new(@"^(v\d+)\.m(\d+)_1_4\.f = 0;$", RegexOptions.Compiled);
    static readonly Regex RX_UNION_ZERO_FLT = new(@"^(v\d+)\.m(\d+)_5_4\.f = 0\.0f;$", RegexOptions.Compiled);

    static void addFamily3ConstantsAndStores(Src s, Lst<(string, string, Alt)> M) {
        // 3a-i. `*(s4/u4*)p = 0;` -> `*(f4*)p = 0.0f;` AND `*(f4*)p = np4(0.0f);` (xorps!)
        var intZeroLines = s.body.Where(l => RX_INT_ZERO_STORE.IsMatch(l)).Distinct().ToList();
        if (intZeroLines.Count > 0) {
            M.Add(("flt_zero", $"all *(s4*)p=0 ({intZeroLines.Count}) -> *(f4*)p=0.0f", q => rewriteIntZeroToFlt(q, null, useNp4: false)));
            M.Add(("flt_zero", $"all *(s4*)p=0 ({intZeroLines.Count}) -> *(f4*)p=np4(0.0f)", q => rewriteIntZeroToFlt(q, null, useNp4: true)));
            foreach (string ln in intZeroLines.Take(8)) {
                string snap = ln;
                M.Add(("flt_zero", $"int0 -> 0.0f : {shortLabel(snap, 26)}", q => rewriteIntZeroToFlt(q, snap, useNp4: false)));
                M.Add(("flt_zero", $"int0 -> np4(0.0f) : {shortLabel(snap, 24)}", q => rewriteIntZeroToFlt(q, snap, useNp4: true)));
            }
        }

        // 3a-ii. `*(f4*)p = LIT;` -> `*(s4*)p = BITS;` AND `*(f4*)p = np4(LIT);` (blocks LoTurnFloatIntoInt 1014dfb0!)
        var fltLitLines = s.body.Where(l => RX_FLT_LIT_STORE.IsMatch(l)).Distinct().ToList();
        if (fltLitLines.Count > 0) {
            M.Add(("flt_zero", $"all *(f4*)p=lit ({fltLitLines.Count}) -> *(s4*)p=bits", q => rewriteFltLitStore(q, null, mode: "int")));
            M.Add(("flt_zero", $"all *(f4*)p=lit ({fltLitLines.Count}) -> np4(lit)", q => rewriteFltLitStore(q, null, mode: "np4")));
            foreach (string ln in fltLitLines.Take(8)) {
                string snap = ln;
                M.Add(("flt_zero", $"flt lit -> int bits : {shortLabel(snap, 24)}", q => rewriteFltLitStore(q, snap, mode: "int")));
                M.Add(("flt_zero", $"flt lit -> np4(lit) : {shortLabel(snap, 24)}", q => rewriteFltLitStore(q, snap, mode: "np4")));
            }
        }

        // 3a-iii. Union zero toggle `v.mK_1_4.f = 0;` <-> `v.mK_5_4.f = 0.0f;`
        var decls = localDecls(s);
        foreach (string ln in s.body.Distinct()) {
            var m1 = RX_UNION_ZERO_INT.Match(ln);
            if (m1.Success && decls.TryGetValue(m1.Groups[1].Value, out var d1) &&
                s.head.Any(h => h.StartsWith($"union {d1.type} ") && h.Contains($"m{m1.Groups[2].Value}_5_4;"))) {
                string snap = ln, rep = $"{m1.Groups[1].Value}.m{m1.Groups[2].Value}_5_4.f = 0.0f;";
                string repNp = $"{m1.Groups[1].Value}.m{m1.Groups[2].Value}_5_4.f = np4(0.0f);";
                M.Add(("flt_zero", $"union {m1.Groups[1].Value}.m{m1.Groups[2].Value} 0 -> 0.0f", q => replaceExactInLine(q, snap, snap, rep)));
                M.Add(("flt_zero", $"union {m1.Groups[1].Value}.m{m1.Groups[2].Value} 0 -> np4(0.0f)", q => { var o = replaceExactInLine(q, snap, snap, repNp); if (o is not null) ensureNp4(o); return o; }));
            }
            var m2 = RX_UNION_ZERO_FLT.Match(ln);
            if (m2.Success && decls.TryGetValue(m2.Groups[1].Value, out var d2) &&
                s.head.Any(h => h.StartsWith($"union {d2.type} ") && h.Contains($"m{m2.Groups[2].Value}_1_4;"))) {
                string snap = ln, rep = $"{m2.Groups[1].Value}.m{m2.Groups[2].Value}_1_4.f = 0;";
                M.Add(("flt_zero", $"union {m2.Groups[1].Value}.m{m2.Groups[2].Value} 0.0f -> 0", q => replaceExactInLine(q, snap, snap, rep)));
            }
        }

        // 3b. Float mem-to-mem copy <-> int copy (LoTurnFloatIntoInt 1014dfb0 lines 64-71)
        var intCopies = s.body.Where(l => trySplitInt4Copy(l, out _, out _)).Distinct().ToList();
        if (intCopies.Count > 0) {
            M.Add(("flt_intcopy", $"all *(s4*)d=*(s4*)s ({intCopies.Count}) -> f4 copy", q => rewriteIntCopyToFlt(q, null, viaVar: false)));
            M.Add(("flt_intcopy", $"all *(s4*)d=*(s4*)s ({intCopies.Count}) -> f4 via var", q => rewriteIntCopyToFlt(q, null, viaVar: true)));
            foreach (string ln in intCopies.Take(6)) {
                string snap = ln;
                M.Add(("flt_intcopy", $"s4 copy -> f4 : {shortLabel(snap, 26)}", q => rewriteIntCopyToFlt(q, snap, viaVar: false)));
            }
        }
        var fltCopies = s.body.Where(l => trySplitFlt4Copy(l, out _, out _)).Distinct().ToList();
        if (fltCopies.Count > 0) {
            M.Add(("flt_intcopy", $"all *(f4*)d=*(f4*)s ({fltCopies.Count}) -> s4 copy", q => rewriteFltCopyToInt(q, null)));
            M.Add(("flt_intcopy", $"all *(f4*)d=*(f4*)s ({fltCopies.Count}) -> f4 via var", q => rewriteFltCopyViaVar(q, null)));
        }

        // 3c. `extern "C" f4/f8 DAT_<hex>;` -> exact PE .rdata literal / extern const / static const
        addFltDatConstants(s, M);

        // 3d. Hoist repeated non-zero scalar float literals (e.g. `1000.0f`, `0.5f`, `0.01`) into a named local `f4`/`f8`
        //     or `static const` (`GrgIdentifyCandidates 100de7e0`)
        var litCounts = new Dictionary<string, int>();
        foreach (string l in s.body) {
            foreach (Match m in Regex.Matches(l, @"(?<![\w.])(-?\d+\.\d+(?:[eE][+-]?\d+)?f?)(?![\w.])")) {
                string tok = m.Groups[1].Value;
                if (tok is "0.0f" or "-0.0f" or "0.0" or "-0.0") continue;
                litCounts[tok] = litCounts.GetValueOrDefault(tok) + 1;
            }
        }
        foreach (var (lit, cnt) in litCounts.OrderByDescending(kv => kv.Value).Take(5)) {
            if (cnt < 2) continue;
            string litSnap = lit;
            string fty = litSnap.EndsWith('f') ? "f4" : "f8";
            M.Add(("flt_dat", $"hoist lit {litSnap} ({cnt}x) -> static const {fty}", q => hoistFltLiteral(q, litSnap, fty, asStaticConst: true)));
            M.Add(("flt_dat", $"hoist lit {litSnap} ({cnt}x) -> local {fty}", q => hoistFltLiteral(q, litSnap, fty, asStaticConst: false)));
        }
    }

    static Src? hoistFltLiteral(Src s, string lit, string fty, bool asStaticConst) {
        var rx = new Regex($@"(?<![\w.]){Regex.Escape(lit)}(?![\w.])");
        int firstLine = -1;
        for (int i = 0; i < s.body.Count; i++) {
            if (rx.IsMatch(s.body[i])) { firstLine = i; break; }
        }
        if (firstLine < 0) return null;
        var o = s.copy();
        if (asStaticConst) {
            string k = freshVar(o, "KC_");
            insertHeadBeforeFn(o, $"static const {fty} {k} = {lit};");
            for (int i = 0; i < o.body.Count; i++) o.body[i] = rx.Replace(o.body[i], k);
        } else {
            string v = freshVar(o);
            o.decl.Add($"{fty} {v};");
            for (int i = 0; i < o.body.Count; i++) o.body[i] = rx.Replace(o.body[i], v);
            o.body.Insert(0, $"{v} = {lit};");
        }
        return o;
    }

    static Src? rewriteIntZeroToFlt(Src s, string? onlyLine, bool useNp4) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            var m = RX_INT_ZERO_STORE.Match(l);
            if (!m.Success) continue;
            o.body[i] = useNp4 ? $"*(f4*){m.Groups[2].Value} = np4(0.0f);" : $"*(f4*){m.Groups[2].Value} = 0.0f;";
            any = true;
            if (onlyLine is not null) break;
        }
        if (any && useNp4) ensureNp4(o);
        return any ? o : null;
    }

    static Src? rewriteFltLitStore(Src s, string? onlyLine, string mode) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            var m = RX_FLT_LIT_STORE.Match(l);
            if (!m.Success) continue;
            string ptr = m.Groups[1].Value, lit = m.Groups[2].Value;
            if (mode == "np4") {
                o.body[i] = $"*(f4*){ptr} = np4({lit}f);";
                any = true;
            } else if (float.TryParse(lit, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) {
                int bits = BitConverter.SingleToInt32Bits(f);
                o.body[i] = $"*(s4*){ptr} = {bits};";
                any = true;
            }
            if (onlyLine is not null && any) break;
        }
        if (any && mode == "np4") ensureNp4(o);
        return any ? o : null;
    }

    static Src? rewriteIntCopyToFlt(Src s, string? onlyLine, bool viaVar) {
        var o = s.copy();
        bool any = false;
        for (int i = o.body.Count - 1; i >= 0; i--) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            if (!trySplitInt4Copy(l, out string dst, out string src)) continue;
            if (!viaVar) {
                o.body[i] = $"*(f4*){dst} = *(f4*){src};";
            } else {
                string v = freshVar(o);
                o.decl.Add($"f4 {v};");
                o.body[i] = $"*(f4*){dst} = {v};";
                o.body.Insert(i, $"{v} = *(f4*){src};");
            }
            any = true;
            if (onlyLine is not null) break;
        }
        return any ? o : null;
    }

    static Src? rewriteFltCopyToInt(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            if (!trySplitFlt4Copy(l, out string dst, out string src)) continue;
            o.body[i] = $"*(s4*){dst} = *(s4*){src};";
            any = true;
            if (onlyLine is not null) break;
        }
        return any ? o : null;
    }

    static Src? rewriteFltCopyViaVar(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = o.body.Count - 1; i >= 0; i--) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            if (!trySplitFlt4Copy(l, out string dst, out string src)) continue;
            string v = freshVar(o);
            o.decl.Add($"f4 {v};");
            o.body[i] = $"*(f4*){dst} = {v};";
            o.body.Insert(i, $"{v} = *(f4*){src};");
            any = true;
            if (onlyLine is not null) break;
        }
        return any ? o : null;
    }

    static bool isReadOnlyVa(rcpe.Image im, long va, long len) {
        long rva = va - im.@base;
        if (rva < 0) return false;
        long head = im.b.U32(0x3c), secTbl = head + 24 + im.b.U16(head + 20);
        for (int i = 0; i < im.secs.Count; i++) {
            var (_, srva, vsz, raw, rsz) = im.secs[i];
            if (srva <= rva && rva + len <= srva + Math.Min(vsz, rsz)) {
                long ch = im.b.U32(secTbl + i * 40 + 36);
                return (ch & 0x80000000L) == 0;
            }
        }
        return false;
    }

    static void addFltDatConstants(Src s, Lst<(string, string, Alt)> M) {
        rcpe.Image im;
        try { im = rcpe.image(); } catch { return; }
        var dats = new List<(string name, string fty, bool isConst, string lit)>();
        foreach (string h in s.head) {
            var m = RX_EXT_FLT_DAT.Match(h.Trim());
            if (!m.Success) continue;
            bool isConst = m.Groups[1].Success;
            string fty = m.Groups[2].Value, name = m.Groups[3].Value;
            if (!long.TryParse(m.Groups[4].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long va)) continue;
            if (s.body.Any(l => l.Contains("&" + name)) || !s.body.Any(l => hasWord(l, name))) continue;
            // Never replace DAT_* if written on LHS
            if (s.body.Any(l => l.StartsWith(name + " = "))) continue;
            long sz = fty == "f8" ? 8 : 4;
            if (!isReadOnlyVa(im, va, sz)) continue;
            Bytes raw;
            try { raw = im.read(va, sz); } catch { continue; }
            string? lit = null;
            if (fty == "f4") {
                uint u = (uint)raw.U32(0);
                if (u == 0) lit = "0.0f";
                else if (u == 0x80000000u) lit = "-0.0f";
                else if ((u & 0x7f800000u) != 0) {
                    float f = BitConverter.UInt32BitsToSingle(u);
                    if (!float.IsNaN(f) && !float.IsInfinity(f)) {
                        string st = Math.Abs(f) == float.MaxValue
                            ? (f < 0 ? "-3.4028234663852886e+38" : "3.4028234663852886e+38")
                            : f.ToString("G9", CultureInfo.InvariantCulture);
                        if (!st.Contains('.') && !st.Contains('E') && !st.Contains('e')) st += ".0";
                        if (float.TryParse(st, NumberStyles.Float, CultureInfo.InvariantCulture, out float b) && BitConverter.SingleToUInt32Bits(b) == u)
                            lit = st + "f";
                    }
                }
            } else {
                ulong u = (ulong)raw.U64(0);
                if (u == 0) lit = "0.0";
                else if (u == 0x8000000000000000UL) lit = "-0.0";
                else if ((u & 0x7ff0000000000000UL) != 0) {
                    double d = BitConverter.UInt64BitsToDouble(u);
                    if (!double.IsNaN(d) && !double.IsInfinity(d)) {
                        string st = d.ToString("R", CultureInfo.InvariantCulture);
                        if (!st.Contains('.') && !st.Contains('E') && !st.Contains('e')) st += ".0";
                        if (double.TryParse(st, NumberStyles.Float, CultureInfo.InvariantCulture, out double b) && BitConverter.DoubleToUInt64Bits(b) == u)
                            lit = st;
                    }
                }
            }
            if (lit is not null) dats.Add((name, fty, isConst, lit));
        }
        if (dats.Count == 0) return;

        if (dats.Count > 1) {
            M.Add(("flt_dat", $"all {dats.Count} float DAT -> literals", q => applyFltDats(q, dats, mode: "lit")));
            if (dats.Any(d => !d.isConst))
                M.Add(("flt_dat", $"all {dats.Count} float DAT -> extern const", q => applyFltDats(q, dats, mode: "const")));
        }
        foreach (var d in dats.Take(10)) {
            var one = new List<(string, string, bool, string)> { d };
            M.Add(("flt_dat", $"{d.name} -> {d.lit}", q => applyFltDats(q, one, mode: "lit")));
            if (!d.isConst)
                M.Add(("flt_dat", $"{d.name} -> extern const", q => applyFltDats(q, one, mode: "const")));
        }
    }

    static Src? applyFltDats(Src s, List<(string name, string fty, bool isConst, string lit)> dats, string mode) {
        var o = s.copy();
        o.head = o.head.Copy();
        bool any = false;
        foreach (var d in dats) {
            if (mode == "const") {
                if (d.isConst) continue;
                int hi = o.head.ToList().FindIndex(h => h.Trim() == $"extern \"C\" {d.fty} {d.name};");
                if (hi < 0) continue;
                o.head[hi] = $"extern \"C\" const {d.fty} {d.name};";
                any = true;
            } else {
                bool ch = false;
                for (int i = 0; i < o.body.Count; i++) {
                    if (hasWord(o.body[i], d.name)) { o.body[i] = replaceWord(o.body[i], d.name, d.lit); ch = true; }
                }
                if (ch) {
                    any = true;
                    int hi = o.head.ToList().FindIndex(h => RX_EXT_FLT_DAT.Match(h.Trim()) is { Success: true } m && m.Groups[3].Value == d.name);
                    if (hi >= 0) o.head.RemoveAt(hi);
                }
            }
        }
        return any ? o : null;
    }

    // =========================================================================
    // FAMILY 4: Three neighbouring float fields (Vec3) via member pointer / struct
    // [BuildArgMap 100b9e10, ActualsToFormals 10060930, GoptSingleUseCopyProp 1010c770,
    //  NColFoldTooCheap, NColPrioritizeCandidates 10184d70, LoMBAssign 10045f80]
    // =========================================================================

    static readonly Regex RX_BASE_OFF_F4 = new(@"\*\(f4\*\)\(\(s8\)([av]\d+) \+ (\d+)i64\)", RegexOptions.Compiled);

    static void addFamily4TripleAndPtr(Src s, Lst<(string, string, Alt)> M) {
        // 4a. Find clusters of 3 (or 4) neighbouring `*(f4*)((s8)base + K, K+4, K+8)` in a straight stretch
        //     and route them through a member pointer `P q = (P)((s8)base + Ki64);` (per-cluster + all!)
        //     AND `const V3_* q = (const V3_*)((s8)base + Ki64);` (struct member access!)
        var clusters = findPtr3Clusters(s);
        if (clusters.Count > 1) {
            M.Add(("flt_ptr3", $"all {clusters.Count} Vec3 clusters -> member ptr P", q => applyAllPtr3(q, useV3Struct: false)));
            M.Add(("flt_ptr3", $"all {clusters.Count} Vec3 clusters -> const V3_*", q => applyAllPtr3(q, useV3Struct: true)));
        }
        foreach (var cl in clusters.Take(10)) {
            var cSnap = cl;
            M.Add(("flt_ptr3", $"ptr3 ({cSnap.baseVar}+{cSnap.off0}, {cSnap.len}f) -> P", q => applyOnePtr3(q, cSnap.baseVar, cSnap.off0, cSnap.len, cSnap.firstLineSnap, useV3Struct: false)));
            M.Add(("flt_ptr3", $"ptr3 ({cSnap.baseVar}+{cSnap.off0}, {cSnap.len}f) -> V3*", q => applyOnePtr3(q, cSnap.baseVar, cSnap.off0, cSnap.len, cSnap.firstLineSnap, useV3Struct: true)));
            // Also offer loading the 3 neighbouring floats into a local `struct V3_ t;` BEFORE arithmetic uses:
            // GoptSingleUseCopyProp 1010c770 never folds struct members into addss/mulss, matching `movss xmm4,[r+d0]; addss xmm4,xmm3`!
            if (cSnap.len == 3)
                M.Add(("flt_ptr3", $"load3 ({cSnap.baseVar}+{cSnap.off0}) -> local V3_ copy", q => loadOnePtr3ToLocalV3(q, cSnap.baseVar, cSnap.off0, cSnap.firstLineSnap)));
        }

        // 4a-ii. Indexed Vec3 base pointer: `*(f4*)(baseExpr + 0/4/8i64)` (e.g. `(s8)v39 + (s8)v44 * 4`) -> `P q = (P)(baseExpr);`
        var idxClusters = findIndexedPtr3Clusters(s);
        foreach (var ic in idxClusters.Take(8)) {
            var cSnap = ic;
            M.Add(("flt_ptr3", $"idx ptr3 ({shortLabel(cSnap.baseExpr, 22)}) -> P", q => applyOneIndexedPtr3(q, cSnap.baseExpr, cSnap.firstLineSnap)));
        }

        // 4b. `struct U_v { f4 o0; f4 o4; f4 o8; }` whole-struct copy & unwrap to 3 loose `f4`
        var decls = localDecls(s);
        var v3Types = new HashSet<string>();
        foreach (string h in s.head) {
            var sm = RX_STRUCT_V3.Match(h.Trim());
            if (sm.Success) v3Types.Add(sm.Groups[1].Value);
        }

        var unwrappable = new List<(string v, string uType)>();
        foreach (var (v, info) in decls) {
            if (info.isArr || !v3Types.Contains(info.type)) continue;
            string vName = v, uType = info.type;

            // Whole-struct copy `v.o0 = *(f4*)p; v.o4 = *(f4*)(p+4); v.o8 = *(f4*)(p+8);` -> `v = *(U_v*)p;`
            if (findV3StructCopy(s, vName, isStore: false) is { } lr) {
                M.Add(("flt_vec3", $"whole V3 copy {vName} = *({uType}*){shortLabel(lr.baseExpr, 18)}", q => {
                    if (findV3StructCopy(q, vName, isStore: false) is not { } r) return null;
                    var o = q.copy();
                    o.body[r.start] = $"{vName} = *({uType}*){r.baseExpr};";
                    o.body.RemoveAt(r.start + 2);
                    o.body.RemoveAt(r.start + 1);
                    return o;
                }));
            }
            if (findV3StructCopy(s, vName, isStore: true) is { } sr) {
                M.Add(("flt_vec3", $"whole V3 store *({uType}*){shortLabel(sr.baseExpr, 18)} = {vName}", q => {
                    if (findV3StructCopy(q, vName, isStore: true) is not { } r) return null;
                    var o = q.copy();
                    o.body[r.start] = $"*({uType}*){r.baseExpr} = {vName};";
                    o.body.RemoveAt(r.start + 2);
                    o.body.RemoveAt(r.start + 1);
                    return o;
                }));
            }

            // Whole-struct copy between two local V3 structs: `v.o0 = w.o0; v.o4 = w.o4; v.o8 = w.o8;` -> `v = *(U_v*)&w;`
            if (findV3VarCopy(s, vName) is { } vc) {
                string srcV = vc.srcVar;
                M.Add(("flt_vec3", $"whole V3 copy {vName} = *({uType}*)&{srcV}", q => {
                    if (findV3VarCopy(q, vName) is not { } r || r.srcVar != srcV) return null;
                    var o = q.copy();
                    o.body[r.start] = $"{vName} = *({uType}*)&{srcV};";
                    o.body.RemoveAt(r.start + 2);
                    o.body.RemoveAt(r.start + 1);
                    return o;
                }));
            }

            // Unwrap non-addr-taken `U_v` back into 3 loose `f4` locals
            bool addrTaken = s.body.Any(l => Regex.IsMatch(l, $@"&{vName}\b") || l.Contains($"({uType}*)"));
            if (!addrTaken && s.body.Any(l => Regex.IsMatch(l, $@"\b{vName}\.o[048]\b"))) {
                unwrappable.Add((vName, uType));
                M.Add(("flt_vec3", $"unwrap {uType} {vName} -> 3 loose f4", q => unwrapV3Struct(q, vName, uType)));
            }
        }
        if (unwrappable.Count > 1) {
            var allU = unwrappable.ToList();
            M.Add(("flt_vec3", $"unwrap all {allU.Count} V3 structs -> loose f4", q => {
                Src cur = q; bool any = false;
                foreach (var (v, ut) in allU) {
                    if (unwrapV3Struct(cur, v, ut) is { } nxt) { cur = nxt; any = true; }
                }
                return any ? cur : null;
            }));
        }

        // 4c. In-place V3 arithmetic (`vOut.o0 = vIn.o0 * s; ...` when vIn is dead after -> `vIn.o0 = vIn.o0 * s;`
        //     and reuse vIn in place of vOut; eliminates extra movaps copies in NColor!)
        foreach (var (vOut, uType) in unwrappable.Take(10)) {
            string vo = vOut;
            if (findInplaceV3MulAdd(s, vo, decls, v3Types) is { } ip) {
                string vi = ip.vIn;
                M.Add(("flt_vec3", $"in-place V3 {vo} -> {vi}", q => applyInplaceV3(q, vo, vi)));
            }
        }
    }

    static Src? loadOnePtr3ToLocalV3(Src s, string baseVar, long off0, string firstLineSnap) {
        var cl = findPtr3Clusters(s).FirstOrDefault(c => c.baseVar == baseVar && c.off0 == off0 && c.len == 3 && s.body[c.firstLine] == firstLineSnap);
        if (cl.baseVar is null) return null;
        // Only apply when the 3 accesses are READS (not LHS stores) and no intervening memory write inside [first, last]
        string p0 = $"*(f4*)((s8){baseVar} + {off0}i64)";
        string p4 = $"*(f4*)((s8){baseVar} + {off0 + 4}i64)";
        string p8 = $"*(f4*)((s8){baseVar} + {off0 + 8}i64)";
        for (int i = cl.firstLine; i <= cl.lastLine; i++) {
            string l = s.body[i];
            if (l.StartsWith(p0 + " = ") || l.StartsWith(p4 + " = ") || l.StartsWith(p8 + " = ")) return null;
            if (i < cl.lastLine && stmtWritesMem(l)) return null;
        }
        var o = s.copy();
        insertTypeDefInHead(o, "struct V3_ { f4 x, y, z; };");
        string t = freshVar(o);
        o.decl.Add($"V3_ {t};");
        for (int i = cl.firstLine; i <= cl.lastLine; i++) {
            string l = o.body[i];
            l = l.Replace(p0, $"{t}.x").Replace(p4, $"{t}.y").Replace(p8, $"{t}.z");
            o.body[i] = l;
        }
        o.body.Insert(cl.firstLine, $"{t}.z = {p8};");
        o.body.Insert(cl.firstLine, $"{t}.y = {p4};");
        o.body.Insert(cl.firstLine, $"{t}.x = {p0};");
        return o;
    }

    static (string vIn, int lastLine)? findInplaceV3MulAdd(Src s, string vOut, Dictionary<string, (string type, bool isArr, int declIdx)> decls, HashSet<string> v3Types) {
        // Match 3 consecutive lines setting vOut.o0/o4/o8 from vIn.o0/o4/o8
        for (int i = 0; i + 3 <= s.body.Count; i++) {
            string? vIn = null;
            var offs = new HashSet<int>();
            bool ok = true;
            for (int k = 0; k < 3; k++) {
                var m = Regex.Match(s.body[i + k], $@"^{vOut}\.o([048]) = .*\b(v\d+)\.o\1\b.*;$");
                if (!m.Success) { ok = false; break; }
                if (!offs.Add(int.Parse(m.Groups[1].Value))) { ok = false; break; }
                vIn ??= m.Groups[2].Value;
                if (m.Groups[2].Value != vIn) { ok = false; break; }
            }
            if (!ok || offs.Count != 3 || vIn is null || vIn == vOut) continue;
            if (!decls.TryGetValue(vIn, out var dIn) || !v3Types.Contains(dIn.type)) continue;
            if (s.body.Any(l => Regex.IsMatch(l, $@"&{vIn}\b|&{vOut}\b"))) continue;
            // vIn must NOT be used after i+2, and vOut must NOT be used before i
            bool vInLiveAfter = Enumerable.Range(i + 3, s.body.Count - (i + 3)).Any(k => hasWord(s.body[k], vIn));
            bool vOutLiveBefore = Enumerable.Range(0, i).Any(k => hasWord(s.body[k], vOut));
            if (!vInLiveAfter && !vOutLiveBefore) return (vIn, i + 2);
        }
        return null;
    }

    static Src? applyInplaceV3(Src s, string vOut, string vIn) {
        var decls = localDecls(s);
        var v3Types = new HashSet<string>();
        foreach (string h in s.head) if (RX_STRUCT_V3.Match(h.Trim()) is { Success: true } sm) v3Types.Add(sm.Groups[1].Value);
        if (findInplaceV3MulAdd(s, vOut, decls, v3Types) is not { } hit || hit.vIn != vIn) return null;
        var o = s.copy();
        for (int i = 0; i < o.body.Count; i++) o.body[i] = replaceWord(o.body[i], vOut, vIn);
        int di = o.decl.ToList().FindIndex(d => Regex.IsMatch(d.Trim(), $@"^U_v\d+\s+{vOut};$"));
        if (di >= 0) o.decl.RemoveAt(di);
        return o;
    }

    readonly record struct Ptr3Cluster(string baseVar, long off0, int len, int firstLine, int lastLine, string firstLineSnap);

    static List<Ptr3Cluster> findPtr3Clusters(Src s) {
        var res = new List<Ptr3Cluster>();
        var seen = new HashSet<string>();
        for (int a = 0; a < s.body.Count;) {
            if (!isStraight(s.body[a])) { a++; continue; }
            int b = a;
            while (b < s.body.Count && isStraight(s.body[b])) b++;
            // Collect all (line, baseVar, off) in [a, b)
            var byBase = new Dictionary<string, List<(int line, long off)>>();
            for (int i = a; i < b; i++) {
                string l = s.body[i];
                foreach (Match m in RX_BASE_OFF_F4.Matches(l)) {
                    string bv = m.Groups[1].Value;
                    long off = long.Parse(m.Groups[2].Value);
                    if (off <= 0) continue; // only non-zero member offsets benefit from `p + K`
                    if (!byBase.TryGetValue(bv, out var L)) byBase[bv] = L = [];
                    L.Add((i, off));
                }
            }
            foreach (var (bv, hits) in byBase) {
                var offs = hits.Select(h => h.off).Distinct().Order().ToList();
                var usedOffs = new HashSet<long>();
                foreach (long o0 in offs) {
                    if (usedOffs.Contains(o0)) continue;
                    if (!offs.Contains(o0 + 4) || !offs.Contains(o0 + 8)) continue;
                    int len = offs.Contains(o0 + 12) ? 4 : 3;
                    var memberHits = hits.Where(h => h.off >= o0 && h.off < o0 + len * 4).ToList();
                    int first = memberHits.Min(h => h.line), last = memberHits.Max(h => h.line);
                    if (last - first > 12) continue;
                    // Base var must not be redefined inside [first, last]
                    bool baseModified = false;
                    for (int k = first; k < last; k++) if (lhsVar(s.body[k]) == bv) { baseModified = true; break; }
                    if (baseModified) continue;
                    string key = $"{bv}:{o0}:{first}";
                    if (seen.Add(key)) {
                        for (int k = 0; k < len; k++) usedOffs.Add(o0 + k * 4);
                        res.Add(new Ptr3Cluster(bv, o0, len, first, last, s.body[first]));
                    }
                }
            }
            a = b;
        }
        return res;
    }

    static Src? applyOnePtr3(Src s, string baseVar, long off0, int len, string firstLineSnap, bool useV3Struct) {
        var cl = findPtr3Clusters(s).FirstOrDefault(c => c.baseVar == baseVar && c.off0 == off0 && s.body[c.firstLine] == firstLineSnap);
        if (cl.baseVar is null) return null;
        var o = s.copy();
        string p = freshVar(o);
        if (useV3Struct && len == 3) {
            insertTypeDefInHead(o, "struct V3_ { f4 x, y, z; };");
            o.decl.Add($"V3_* {p};");
            string[] flds = ["x", "y", "z"];
            for (int i = cl.firstLine; i <= cl.lastLine; i++) {
                string l = o.body[i];
                for (int k = 0; k < 3; k++) {
                    string pat = $"*(f4*)((s8){baseVar} + {off0 + k * 4}i64)";
                    l = l.Replace(pat, $"{p}->{flds[k]}");
                }
                o.body[i] = l;
            }
            o.body.Insert(cl.firstLine, $"{p} = (V3_*)((s8){baseVar} + {off0}i64);");
        } else {
            o.decl.Add($"P {p};");
            for (int i = cl.firstLine; i <= cl.lastLine; i++) {
                string l = o.body[i];
                for (int k = 0; k < cl.len; k++) {
                    string pat = $"*(f4*)((s8){baseVar} + {off0 + k * 4}i64)";
                    string rep = k == 0 ? $"*(f4*)(s8){p}" : $"*(f4*)((s8){p} + {k * 4}i64)";
                    l = l.Replace(pat, rep);
                }
                o.body[i] = l;
            }
            o.body.Insert(cl.firstLine, $"{p} = (P)((s8){baseVar} + {off0}i64);");
        }
        return o;
    }

    static Src? applyAllPtr3(Src s, bool useV3Struct) {
        Src cur = s;
        bool any = false;
        for (int k = 0; k < 16; k++) {
            var cs = findPtr3Clusters(cur);
            if (cs.Count == 0) break;
            var nxt = applyOnePtr3(cur, cs[0].baseVar, cs[0].off0, cs[0].len, cs[0].firstLineSnap, useV3Struct);
            if (nxt is null) break;
            cur = nxt; any = true;
        }
        return any ? cur : null;
    }

    static (int start, string srcVar)? findV3VarCopy(Src s, string v) {
        for (int i = 0; i + 3 <= s.body.Count; i++) {
            string? src = null;
            var seen = new HashSet<int>();
            bool ok = true;
            for (int k = 0; k < 3; k++) {
                var m = Regex.Match(s.body[i + k], $@"^{v}\.o([048]) = (v\d+)\.o([048]);$");
                if (!m.Success || m.Groups[1].Value != m.Groups[3].Value) { ok = false; break; }
                int off = int.Parse(m.Groups[1].Value);
                if (!seen.Add(off)) { ok = false; break; }
                src ??= m.Groups[2].Value;
                if (m.Groups[2].Value != src) { ok = false; break; }
            }
            if (ok && seen.Count == 3 && src is not null && src != v) return (i, src);
        }
        return null;
    }

    static readonly Regex RX_IDX_F4_OFF = new(@"\*\(f4\*\)\(([^()]+(?:\([^()]*\)[^()]*)*) \+ (4|8)i64\)", RegexOptions.Compiled);

    static List<(string baseExpr, int firstLine, int lastLine, string firstLineSnap)> findIndexedPtr3Clusters(Src s) {
        var res = new List<(string, int, int, string)>();
        var seen = new HashSet<string>();
        for (int a = 0; a < s.body.Count;) {
            if (!isStraight(s.body[a])) { a++; continue; }
            int b = a;
            while (b < s.body.Count && isStraight(s.body[b])) b++;
            var byBase = new Dictionary<string, (HashSet<int> offs, List<int> lines)>();
            for (int i = a; i < b; i++) {
                string l = s.body[i];
                foreach (Match m in RX_IDX_F4_OFF.Matches(l)) {
                    string be = m.Groups[1].Value.Trim();
                    // Only indexed bases (contain `*`, `+`, or `-` — simple `(s8)v` is handled by findPtr3Clusters)
                    if (!be.Contains(" * ") && !be.Contains(" + ")) continue;
                    int off = int.Parse(m.Groups[2].Value);
                    if (!byBase.TryGetValue(be, out var e)) byBase[be] = e = (new HashSet<int>(), new List<int>());
                    e.offs.Add(off);
                    e.lines.Add(i);
                }
            }
            foreach (var (be, (offs, lines)) in byBase) {
                if (!offs.Contains(4) || !offs.Contains(8)) continue;
                string pat0 = $"*(f4*)({be})";
                int first = lines.Min(), last = lines.Max();
                // Check for offset-0 access in nearby lines [max(a, first-4), min(b-1, last+4)]
                bool has0 = false;
                for (int i = Math.Max(a, first - 4); i <= Math.Min(b - 1, last + 4); i++) {
                    if (s.body[i].Contains(pat0)) { has0 = true; first = Math.Min(first, i); last = Math.Max(last, i); }
                }
                if (!has0 || last - first > 12) continue;
                var deps = RX_IDENT.Matches(be).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
                bool killed = false;
                for (int k = first; k < last; k++) if (lhsVar(s.body[k]) is { } w && deps.Contains(w)) { killed = true; break; }
                if (killed) continue;
                if (seen.Add($"{be}@{first}")) res.Add((be, first, last, s.body[first]));
            }
            a = b;
        }
        return res;
    }

    static Src? applyOneIndexedPtr3(Src s, string baseExpr, string firstLineSnap) {
        var hit = findIndexedPtr3Clusters(s).FirstOrDefault(c => c.baseExpr == baseExpr && s.body[c.firstLine] == firstLineSnap);
        if (hit.baseExpr is null) return null;
        var o = s.copy();
        string p = freshVar(o);
        o.decl.Add($"P {p};");
        string pat0 = $"*(f4*)({baseExpr})";
        string pat4 = $"*(f4*)({baseExpr} + 4i64)";
        string pat8 = $"*(f4*)({baseExpr} + 8i64)";
        for (int i = hit.firstLine; i <= hit.lastLine; i++) {
            string l = o.body[i];
            l = l.Replace(pat0, $"*(f4*)(s8){p}");
            l = l.Replace(pat4, $"*(f4*)((s8){p} + 4i64)");
            l = l.Replace(pat8, $"*(f4*)((s8){p} + 8i64)");
            o.body[i] = l;
        }
        o.body.Insert(hit.firstLine, $"{p} = (P)({baseExpr});");
        return o;
    }

    static (int start, string baseExpr)? findV3StructCopy(Src s, string v, bool isStore) {
        for (int i = 0; i + 3 <= s.body.Count; i++) {
            string? basePtr = null;
            var seen = new HashSet<int>();
            bool ok = true;
            for (int k = 0; k < 3; k++) {
                string l = s.body[i + k];
                string memSide;
                int fieldOff;
                if (!isStore) {
                    var m = Regex.Match(l, $@"^{v}\.o([048]) = \*\(f4\*\)(.+);$");
                    if (!m.Success) { ok = false; break; }
                    fieldOff = int.Parse(m.Groups[1].Value);
                    memSide = m.Groups[2].Value.Trim();
                } else {
                    var m = Regex.Match(l, $@"^\*\(f4\*\)(.+) = {v}\.o([048]);$");
                    if (!m.Success) { ok = false; break; }
                    memSide = m.Groups[1].Value.Trim();
                    fieldOff = int.Parse(m.Groups[2].Value);
                }
                if (!seen.Add(fieldOff)) { ok = false; break; }
                string bExpr; int off;
                var om = Regex.Match(memSide, @"^\((.+?) \+ (\d+)i64\)$");
                if (om.Success) { bExpr = om.Groups[1].Value.Trim(); off = int.Parse(om.Groups[2].Value); }
                else { bExpr = memSide; off = 0; }
                if (off != fieldOff) { ok = false; break; }
                basePtr ??= bExpr;
                if (bExpr != basePtr) { ok = false; break; }
            }
            if (ok && seen.Count == 3 && basePtr is not null) return (i, basePtr);
        }
        return null;
    }

    static Src? unwrapV3Struct(Src s, string v, string uType) {
        int di = s.decl.ToList().FindIndex(d => d.Trim() == $"{uType} {v};");
        if (di < 0) return null;
        if (s.body.Any(l => Regex.IsMatch(l, $@"&{v}\b|\b{v}\.(?!o[048]\b)"))) return null;
        var o = s.copy();
        string x0 = freshVar(o); o.decl.Add($"f4 {x0};");
        string x4 = freshVar(o); o.decl.Add($"f4 {x4};");
        string x8 = freshVar(o); o.decl.Add($"f4 {x8};");
        o.decl.RemoveAt(di);
        var r0 = new Regex($@"\b{v}\.o0\b");
        var r4 = new Regex($@"\b{v}\.o4\b");
        var r8 = new Regex($@"\b{v}\.o8\b");
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            l = r0.Replace(l, x0);
            l = r4.Replace(l, x4);
            l = r8.Replace(l, x8);
            o.body[i] = l;
        }
        return o;
    }

    // =========================================================================
    // FAMILY 5: Scalar float arithmetic idioms (-x <-> 0.0f - x)
    // [OptConstFold 100aabd0, LoLowerTuple 10146070]
    // =========================================================================

    static readonly Regex RX_FNEG = new(@"(?<=[=(,\s])-(v\d+(?:\.\w+)*|a\d+|np4\([^()]+\))", RegexOptions.Compiled);
    static readonly Regex RX_ZERO_SUB = new(@"\b0\.0f - (v\d+(?:\.\w+)*|a\d+)", RegexOptions.Compiled);

    static void addFamily5Arith(Src s, Lst<(string, string, Alt)> M) {
        var (fv, fs) = floatSymbols(s);
        var negLines = new List<(string line, string match, string inner)>();
        foreach (string l in s.body) {
            if (!isStraight(l) || !looksFloatExpr(l, fv, fs)) continue;
            foreach (Match m in RX_FNEG.Matches(l)) {
                string inner = m.Groups[1].Value;
                string root = inner.Split('.')[0];
                if (inner.StartsWith("np4(") || fv.Contains(root) || fs.Contains(root)) {
                    negLines.Add((l, m.Value, inner));
                    break;
                }
            }
        }
        if (negLines.Count > 0) {
            M.Add(("flt_arith", $"all -x ({negLines.Count}) -> (0.0f - x)", q => {
                var o = q.copy(); bool any = false;
                for (int i = 0; i < o.body.Count; i++) {
                    var hit = negLines.FirstOrDefault(x => x.line == o.body[i]);
                    if (hit.line is null) continue;
                    int pos = o.body[i].IndexOf(hit.match, StringComparison.Ordinal);
                    if (pos >= 0) {
                        o.body[i] = o.body[i][..pos] + $"(0.0f - {hit.inner})" + o.body[i][(pos + hit.match.Length)..];
                        any = true;
                    }
                }
                return any ? o : null;
            }));
            foreach (var nl in negLines.Take(6)) {
                var x = nl;
                M.Add(("flt_arith", $"-{shortLabel(x.inner, 20)} -> 0.0f - x", q => replaceExactInLine(q, x.line, x.match, $"(0.0f - {x.inner})")));
            }
        }

        var zsubLines = s.body.Where(l => RX_ZERO_SUB.IsMatch(l)).Distinct().ToList();
        if (zsubLines.Count > 0) {
            M.Add(("flt_arith", $"all 0.0f - x ({zsubLines.Count}) -> -x", q => {
                var o = q.copy(); bool any = false;
                for (int i = 0; i < o.body.Count; i++) {
                    if (RX_ZERO_SUB.IsMatch(o.body[i])) {
                        o.body[i] = RX_ZERO_SUB.Replace(o.body[i], "(-$1)");
                        any = true;
                    }
                }
                return any ? o : null;
            }));
        }
    }
}
