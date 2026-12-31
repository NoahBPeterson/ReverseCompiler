using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>rcvec.forms: per-place packed-vector source forms inferred from the bytes alone,
/// each grounded in verified MSVC 2012 c2.dll routines and returning standard
/// Lst&lt;(string kind, string name, Alt step)&gt; compatible with rcalt.alternatives.
///
/// Four form families:
///   1. Whole-struct copy vs load/store intrinsics vs union member
///      [RdrAssign 100a6be0, LoIsXmmMbMove 100464e0, LoMBAssign 10045f80,
///       RdrSetUnionAccess 100b8920, NColPrioritizeCandidates 10184d70, LowerIntrin]
///      - vec_wcopy : multi-field `U_v` struct copy (`v = *(U_v*)p;`, `*(U_v*)p = v;`),
///                    16B/32B/48B/64B mem-to-mem struct copy (`*(V16_*)d = *(V16_*)s;`),
///                    whole-struct load/store wrapper `OV_` for memory-bound `__m128` locals,
///                    unwrap single-field `struct U_v { __m128 o0; }` and `__m128 v[1]`
///      - vec_ls    : per-place `*(__m128[id]*)p` &lt;-&gt; `_mm_load[u]_ps/si128/pd`,
///                    `*(__m128[id]*)p = x` &lt;-&gt; `_mm_store[u]_ps/si128/pd`,
///                    `_mm_store_ss/sd` &lt;-&gt; `*(f4/f8*)p = _mm_cvtss/sd_f32/64`,
///                    `_mm_load_ss/sd` &lt;-&gt; `_mm_set_ss/sd(*(f4/f8*)p)`
///      - vec_union : per-member `v.mK_12_16.f` -&gt; `*(__m128*)((s8)&amp;v + K)`,
///                    collapse 4 scalar lane stores `m{K,K+4,K+8,K+12}_5_4.f` -&gt; `mK_12_16.f = _mm_set_ps(...)`,
///                    toggle `struct U_v` `__m128` fields &lt;-&gt; union member (`RdrSetUnionAccess`)
///
///   2. One named variable per value vs nested expression
///      [GoptCanCopyValue 1010f280, GoptSingleUseCopyPropLegal 1009b880,
///       GoptSingleUseCopyProp 1010c770, GoptLocalCopyPropagation 100623b0,
///       OptLeftWeightTree 100abf60, OptHashNode 100ac8c0, FactCanonSort 100ac2c0]
///      - vec_inline  : inline single-use named `__m128[id]?` local into its reader
///      - vec_outline : hoist repeated `*(__m128[id]*)p` loads or repeated `_mm_*` subexpressions
///                      into named `__m128[id]?` locals; outline nested `_mm_*` subexpressions
///                      into `[1]`-element arrays (blocking immediate GoptSingleUseCopyProp re-fold)
///      - vec_comm    : swap operands `(a, b) -&gt; (b, a)` of commutative packed intrinsics
///
///   3. Constants built from floats vs constant in memory
///      [RdrConstantVectorInitToIntrin 1004f200, OptConstFold 100aabd0,
///       MscIsXmmConst 100f4f00, MscIsFloatOrVectorConstant 10068180,
///       MscIsVectorZero 100caad0, ItfBuildCallInterf 100d0d40]
///      - vec_const : read actual 16-byte .rdata value of `extern "C" __m128[id]? DAT_*;`
///                    (and `*(__m128[id]*)&amp;DAT_*` / `*(__m128[id]*)((s8)&amp;DAT_* + K)`) from PE;
///                    offer `_mm_set_ps`/`_mm_set1_ps`/`_mm_setzero_*`, bit-exact integer-cast
///                    `_mm_castsi128_ps(_mm_set_epi32/set1_epi32(...))`, `static const`
///                    initializer, and `extern "C" const` (per-use, per-DAT, and all-at-once)
///      - vec_bcast : `_mm_set_ps1(x)` &lt;-&gt; `_mm_shuffle_ps(_mm_set_ss(x), _mm_set_ss(x), 0)`,
///                    `_mm_set_ps1(*(f4*)p)` -&gt; `_mm_load1_ps((const float*)p)`,
///                    `_mm_setzero_ps/si128()` &lt;-&gt; `_mm_set1_ps(0.0f)` / `_mm_set1_epi32(0)`
///
///   4. Vector arguments by reference in expanded/outlined helpers
///      [ActualsToFormals 10060930, ExamineInlinee 100bb180,
///       RdrAssign 100a6be0, GoptCanCopyValue 1010f280, NColPrioritizeCandidates 10184d70]
///      - vec_ref : outline vector statements or 2..8-line vector stretches into `static __forceinline`
///                  helpers taking `const V16_&amp;` / `V16_&amp;` aggregate references (cls=6 Havok vector
///                  pattern), `const __m128&amp;` vs by-value `__m128` for repeated memory loads, and
///                  returning `V16_` / `__m128` by value</summary>
public static partial class rcvec {

    // =========================================================================
    // Public entry points
    // =========================================================================

    static readonly Rx PACKED_VEC_HINT = re.compile(@"\b__m128[id]?\b|\b_mm_(?!mfence\b|sfence\b|lfence\b|prefetch\b|pause\b|clflush\b)\w+\(");

    /// <summary>True if the source contains genuine packed vector types or intrinsics
    /// (excluding fence/prefetch/pause-only functions).</summary>
    public static bool has_packed_vec(Src s) =>
        s.head.Any(h => PACKED_VEC_HINT.Has(h)) ||
        s.decl.Any(d => PACKED_VEC_HINT.Has(d)) ||
        s.body.Any(b => PACKED_VEC_HINT.Has(b));

    /// <summary>Return all per-place packed-vector alternatives in rcalt-compatible tuple format.</summary>
    public static Lst<(string kind, string name, Alt step)> alternatives(Src s) => alternatives(s, null);

    /// <summary>Return packed-vector alternatives, optionally restricted to one family
    /// ("f1", "f2", "f3", "f4").</summary>
    public static Lst<(string kind, string name, Alt step)> alternatives(Src s, string? onlyFamily) {
        var M = new Lst<(string kind, string name, Alt step)>();
        if (env("RC_VECFORMS") == "0" || !has_packed_vec(s)) return M;
        bool want(string f) => string.IsNullOrEmpty(onlyFamily) || onlyFamily == f;
        if (want("f1")) {
            addFamily1WholeCopy(s, M);
            addFamily1LoadStore(s, M);
            addFamily1Union(s, M);
        }
        if (want("f2")) {
            addFamily2Inline(s, M);
            addFamily2Outline(s, M);
            addFamily2Commutative(s, M);
        }
        if (want("f3")) {
            addFamily3Constants(s, M);
            addFamily3Broadcast(s, M);
        }
        if (want("f4")) {
            addFamily4ByRefHelpers(s, M);
        }
        return M;
    }

    // =========================================================================
    // Shared scanning / C++ syntax helpers
    // =========================================================================

    static readonly Regex RX_DECL_SIMPLE = new(@"^(?:__declspec\(align\(\d+\)\)\s+)?(__m128[id]?|U_v\d+|f4|f8|s1|u1|s2|u2|s4|u4|s8|u8|P|PR|PC|PCR)\s+(v\d+)(\[\d+\])?;$", RegexOptions.Compiled);
    static readonly Regex RX_SET_VAR = new(@"^(v\d+) = (.+);$", RegexOptions.Compiled);
    static readonly Regex RX_STRUCT_DEF = new(@"^struct\s+(?:__declspec\(align\(\d+\)\)\s+)?(U_v\d+)\s*\{\s*(.+?)\s*\};$", RegexOptions.Compiled);
    static readonly Regex RX_UNION_DEF = new(@"^union\s+(?:__declspec\(align\(\d+\)\)\s+)?(U_v\d+)\s*\{\s*(.+?)\s*\};$", RegexOptions.Compiled);
    static readonly Regex RX_FIELD_O = new(@"^(__m128[id]?)\s+o(\d+)$", RegexOptions.Compiled);
    static readonly Regex RX_UNION_MEM_VEC = new(@"struct\s*\{\s*(?:char\s+p\[(\d+)\];\s*)?(__m128[id]?)\s+f;\s*\}\s*(m\d+_\d+_16);", RegexOptions.Compiled);
    static readonly Regex RX_DEREF_VEC = new(@"\*\((__m128[id]?)\*\)", RegexOptions.Compiled);
    static readonly Regex RX_MM_CALL = new(@"\b(_mm_\w+)\(", RegexOptions.Compiled);
    static readonly Regex RX_EXT_VEC_DAT = new(@"^extern\s+""C""\s+(const\s+)?(__m128[id]?)\s+(DAT_([0-9a-fA-F]+));$", RegexOptions.Compiled);
    static readonly Regex RX_DEREF_DAT_VEC = new(@"\*\((__m128[id]?)\*\)(?:&?(DAT_([0-9a-fA-F]+))|\(\(s8\)&?(DAT_([0-9a-fA-F]+))(?: \+ (-?\d+)i64)?\)|\(s8\)&?(DAT_([0-9a-fA-F]+)))", RegexOptions.Compiled);
    static readonly Regex RX_IDENT = new(@"\b([A-Za-z_]\w*)\b", RegexOptions.Compiled);
    static readonly Regex RX_CALL_NON_MM = new(@"\b(?!_mm_|cv\b|bc\b|np4\b|sizeof\b|if\b|while\b|for\b|switch\b|return\b|rc_v[hbr]\d+\b|rc_mk\w*\b)([A-Za-z_]\w*)(?:<[^>]+>)?\s*\(", RegexOptions.Compiled);

    static bool isStraight(string l) =>
        l.EndsWith(";") && !l.Contains('{') && !l.Contains('}') &&
        !l.StartsWith("return") && !l.StartsWith("goto ") && !l.StartsWith("break") &&
        !l.StartsWith("continue") && !l.EndsWith(": ;") && !l.StartsWith("case ") && !l.StartsWith("default:");

    static bool hasWord(string text, string ident) =>
        Regex.IsMatch(text, $@"\b{Regex.Escape(ident)}\b");

    static string replaceWord(string text, string ident, string rep) =>
        Regex.Replace(text, $@"\b{Regex.Escape(ident)}\b", _ => rep);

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

    static List<(int from, int to)> splitArgs(string s, int open, int close) {
        var L = new List<(int, int)>();
        int d = 0, a = open + 1;
        for (int i = a; i <= close; i++) {
            if (i == close || (s[i] == ',' && d == 0)) {
                if (i > a || L.Count > 0) L.Add((a, i));
                a = i + 1;
            } else if (s[i] is '(' or '[') d++;
            else if (s[i] is ')' or ']') d--;
        }
        return L;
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
                bool looksCast = looksLikeType(inside);
                i = cl + 1;
                if (looksCast) {
                    while (i < s.Length && s[i] == ' ') i++;
                    continue;
                }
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

    static readonly Regex RX_TYPE_CAST = new(@"^(?:(?:const|volatile|struct|union|unsigned|signed)\s+)*(?:[suf][1248]|P|PR|PC|PCR|void|char|short|int|long|float|double|__int64|__m128[id]?|U_v\d+|V\d+\w*|OV\w*|UV\w*|B\d+)(?:\s*(?:const|volatile|\*))*$", RegexOptions.Compiled);
    static bool looksLikeType(string t) => RX_TYPE_CAST.IsMatch(t);

    static bool stmtWritesMem(string l) =>
        l.StartsWith("*") || l.Contains("_mm_store") || l.Contains("_mm_stream") ||
        l.StartsWith("DAT_") || l.StartsWith("((") || l.Contains("_Interlocked") ||
        RX_CALL_NON_MM.IsMatch(l) ||
        (l.Contains("->") && l.Contains(" = ") && l.IndexOf("->") < l.IndexOf(" = "));

    static string? lhsVar(string l) {
        var m = RX_SET_VAR.Match(l);
        if (m.Success) return m.Groups[1].Value;
        int eq = l.IndexOf(" = ");
        if (eq > 0) {
            string left = l[..eq].Trim();
            var id = Regex.Match(left, @"^(v\d+|a\d+)(?:\.|\[)");
            if (id.Success) return id.Groups[1].Value;
        }
        return null;
    }

    static Dictionary<string, (string type, bool isArr, int declIdx)> localDecls(Src s) {
        var D = new Dictionary<string, (string, bool, int)>();
        for (int i = 0; i < s.decl.Count; i++) {
            var m = RX_DECL_SIMPLE.Match(s.decl[i].Trim());
            if (m.Success) D[m.Groups[2].Value] = (m.Groups[1].Value, m.Groups[3].Success, i);
        }
        return D;
    }

    static bool isVecType(string t) => t is "__m128" or "__m128i" or "__m128d";

    static void insertHeadBeforeFn(Src o, string line) {
        if (o.head.Any(h => h.Trim() == line.Trim())) return;
        o.head = o.head.Copy();
        int at = o.head.Count - 1;
        while (at > 0 && (o.head[at - 1].StartsWith("//") || o.head[at - 1].Trim() == "")) at--;
        o.head.Insert(at, line);
    }

    static void insertTypeDefInHead(Src o, string line) {
        if (o.head.Any(h => h.Trim() == line.Trim())) return;
        o.head = o.head.Copy();
        int at = 0;
        while (at < o.head.Count && (o.head[at].StartsWith("#include") || o.head[at].StartsWith("typedef ") || o.head[at].StartsWith("template<") || o.head[at].StartsWith("static __forceinline")))
            at++;
        o.head.Insert(at, line);
    }

    static string freshVar(Src s, string prefix = "v") {
        long mx = 0;
        var rx = new Regex($@"\b{prefix}(\d+)\b");
        foreach (string l in s.head.Concat(s.decl).Concat(s.body))
            foreach (Match m in rx.Matches(l))
                mx = Math.Max(mx, long.Parse(m.Groups[1].Value));
        return $"{prefix}{mx + 1}";
    }

    static string shortLabel(string s, int maxLen = 40) =>
        s.Length <= maxLen ? s : s[..maxLen] + "..";

    static string? vecRetType(string fn) {
        if (!fn.StartsWith("_mm_")) return null;
        if (fn.StartsWith("_mm_store") || fn.StartsWith("_mm_stream") || fn.StartsWith("_mm_prefetch") ||
            fn.StartsWith("_mm_movemask") || fn.StartsWith("_mm_comi") || fn.StartsWith("_mm_ucomi") ||
            fn.StartsWith("_mm_cvtss_f32") || fn.StartsWith("_mm_cvtsd_f64") ||
            fn.StartsWith("_mm_cvtss_si") || fn.StartsWith("_mm_cvtsd_si") ||
            fn.StartsWith("_mm_cvttss_si") || fn.StartsWith("_mm_cvttsd_si") ||
            fn.StartsWith("_mm_cvtsi128_si") || fn.StartsWith("_mm_extract_") ||
            fn is "_mm_mfence" or "_mm_sfence" or "_mm_lfence" or "_mm_pause" or "_mm_getcsr" or "_mm_setcsr")
            return null;
        if (fn.EndsWith("_ps") || fn.EndsWith("_ss") || fn.EndsWith("_ps1")) return "__m128";
        if (fn.EndsWith("_pd") || fn.EndsWith("_sd") || fn.EndsWith("_pd1")) return "__m128d";
        if (fn.EndsWith("_si128") || Regex.IsMatch(fn, @"_ep[iu](?:8|16|32|64)$") || fn.EndsWith("_si32") || fn.EndsWith("_si64"))
            return "__m128i";
        return null;
    }

    // =========================================================================
    // FAMILY 1: Whole-struct copy vs Load/Store intrinsics vs Union member
    // [RdrAssign 100a6be0, LoIsXmmMbMove 100464e0, LoMBAssign 10045f80,
    //  RdrSetUnionAccess 100b8920, NColPrioritizeCandidates 10184d70]
    // =========================================================================

    static void addFamily1WholeCopy(Src s, Lst<(string, string, Alt)> M) {
        var decls = localDecls(s);

        // 1a. Multi-field pure-__m128 struct copy: `v.o0 = *(__m128*)p; v.o16 = ...` -> `v = *(U_v*)p;`
        var vecStructs = new Dictionary<string, (string vecTy, int count)>();
        foreach (string h in s.head) {
            var sm = RX_STRUCT_DEF.Match(h.Trim());
            if (!sm.Success) continue;
            string uName = sm.Groups[1].Value;
            var parts = sm.Groups[2].Value.Split(';').Select(x => x.Trim()).Where(x => x != "").ToList();
            if (parts.Count == 0) continue;
            string? vty = null;
            bool ok = true;
            for (int k = 0; k < parts.Count; k++) {
                var fm = RX_FIELD_O.Match(parts[k]);
                if (!fm.Success || int.Parse(fm.Groups[2].Value) != k * 16) { ok = false; break; }
                vty ??= fm.Groups[1].Value;
                if (fm.Groups[1].Value != vty) { ok = false; break; }
            }
            if (ok && vty is not null) vecStructs[uName] = (vty, parts.Count);
        }

        foreach (var (v, info) in decls) {
            if (info.isArr || !vecStructs.TryGetValue(info.type, out var vs)) continue;
            string uType = info.type, vty = vs.vecTy;
            int cnt = vs.count;

            if (cnt == 1) {
                for (int i = 0; i < s.body.Count; i++) {
                    string l = s.body[i];
                    string pfx = $"{v}.o0 = *({vty}*)";
                    if (l.StartsWith(pfx) && l.EndsWith(";")) {
                        string lineSnap = l;
                        M.Add(("vec_wcopy", $"whole copy {v} = *({uType}*)", q => {
                            int idx = q.body.ToList().IndexOf(lineSnap);
                            if (idx < 0) return null;
                            var o = q.copy();
                            o.body[idx] = $"{v} = *({uType}*){lineSnap[pfx.Length..]}";
                            return o;
                        }));
                    }
                    string sfx = $" = {v}.o0;";
                    if (l.StartsWith($"*({vty}*)") && l.EndsWith(sfx)) {
                        string lineSnap = l;
                        M.Add(("vec_wcopy", $"whole store *({uType}*) = {v}", q => {
                            int idx = q.body.ToList().IndexOf(lineSnap);
                            if (idx < 0) return null;
                            var o = q.copy();
                            string addr = lineSnap[($"*({vty}*)").Length..^sfx.Length];
                            o.body[idx] = $"*({uType}*){addr} = {v};";
                            return o;
                        }));
                    }
                }
                M.Add(("vec_wcopy", $"unwrap {uType} {v} to {vty}", q => unwrapSingleVecStruct(q, v, uType, vty)));
            } else {
                var loadRun = findMultiVecStructCopy(s, v, vty, cnt, isStore: false);
                if (loadRun is { } lr) {
                    M.Add(("vec_wcopy", $"whole copy {v} ({cnt}x16B) = *({uType}*){shortLabel(lr.baseExpr, 18)}", q => {
                        var run = findMultiVecStructCopy(q, v, vty, cnt, isStore: false);
                        if (run is not { } r) return null;
                        var o = q.copy();
                        o.body[r.start] = $"{v} = *({uType}*){r.baseExpr};";
                        for (int k = r.count - 1; k >= 1; k--) o.body.RemoveAt(r.start + k);
                        return o;
                    }));
                }
                var storeRun = findMultiVecStructCopy(s, v, vty, cnt, isStore: true);
                if (storeRun is { } sr) {
                    M.Add(("vec_wcopy", $"whole store *({uType}*){shortLabel(sr.baseExpr, 18)} = {v} ({cnt}x16B)", q => {
                        var run = findMultiVecStructCopy(q, v, vty, cnt, isStore: true);
                        if (run is not { } r) return null;
                        var o = q.copy();
                        o.body[r.start] = $"*({uType}*){r.baseExpr} = {v};";
                        for (int k = r.count - 1; k >= 1; k--) o.body.RemoveAt(r.start + k);
                        return o;
                    }));
                }
            }
        }

        // 1b. Direct 16B mem-to-mem copy `*(__m128*)dst = *(__m128*)src;` -> `*(V16_*)dst = *(V16_*)src;` (and V16U_)
        var memCopies = new List<string>();
        foreach (string l in s.body) {
            if (isMemToMemVecCopy(l, out _, out _, out _)) memCopies.Add(l);
        }
        var uniqMemCopies = memCopies.Distinct().ToList();
        foreach (string ln in uniqMemCopies.Take(10)) {
            string snap = ln;
            M.Add(("vec_wcopy", $"V16 copy {shortLabel(snap, 34)}", q => rewriteMemCopyStruct(q, snap, aligned: true)));
            M.Add(("vec_wcopy", $"V16U copy {shortLabel(snap, 34)}", q => rewriteMemCopyStruct(q, snap, aligned: false)));
        }
        if (uniqMemCopies.Count > 1) {
            M.Add(("vec_wcopy", $"V16 copy all ({uniqMemCopies.Count})", q => rewriteAllMemCopyStruct(q, aligned: true)));
        }

        // 1c. Consecutive 2..4 mem-to-mem 16B copies into contiguous offsets -> V32_/V48_/V64_ whole block copy
        var blockCopies = findContiguousMemVecCopies(s);
        foreach (var bc in blockCopies.Take(6)) {
            string firstSnap = s.body[bc.start];
            int cnt = bc.count;
            M.Add(("vec_wcopy", $"V{cnt * 16} block copy ({cnt}x16B) : {shortLabel(firstSnap, 26)}", q => rewriteBlockMemCopy(q, firstSnap, cnt)));
        }

        // 1d. Unwrap 1-element vector array `__m128 v[1];` -> plain `__m128 v;`
        foreach (var (v, info) in decls) {
            if (!info.isArr || !isVecType(info.type)) continue;
            string declLine = s.decl[info.declIdx].Trim();
            if (!declLine.EndsWith($"{v}[1];")) continue;
            bool ok = true;
            foreach (string l in s.body) {
                if (!hasWord(l, v)) continue;
                string stripped = Regex.Replace(l, $@"\b{v}\[0\]", "");
                if (hasWord(stripped, v)) { ok = false; break; }
            }
            if (!ok) continue;
            string vName = v, vTy = info.type;
            M.Add(("vec_wcopy", $"unwrap {vTy} {vName}[1] to plain", q => {
                var o = q.copy();
                int di = o.decl.ToList().FindIndex(d => d.Trim() == $"{vTy} {vName}[1];");
                if (di < 0) return null;
                o.decl[di] = $"{vTy} {vName};";
                var rx = new Regex($@"\b{vName}\[0\]");
                for (int i = 0; i < o.body.Count; i++) o.body[i] = rx.Replace(o.body[i], vName);
                return o;
            }));
        }

        // 1e. Whole-struct OV_ wrapper ONLY for plain `__m128` locals that have direct load `v = *(__m128*)p;`
        //     or store `*(__m128*)p = v;` (rewriting those lines to true cls=6 `v = *(OV_*)p;` / `*(OV_*)p = v;`,
        //     actually triggering RdrAssign 100a6be0 + LoIsXmmMbMove 100464e0!)
        var memBoundVecs = new List<(string v, string vty)>();
        foreach (var (v, info) in decls) {
            if (info.isArr || !isVecType(info.type) || s.body.Any(l => l.Contains("&" + v))) continue;
            bool hasWholeMem = s.body.Any(l =>
                l.StartsWith($"{v} = *({info.type}*)") && operandEnd(l, ($"{v} = *({info.type}*)").Length) == l.Length - 1 ||
                trySplitVecStore(l, out string stTy, out _, out string rhs) && stTy == info.type && rhs.Trim() == v);
            if (hasWholeMem) memBoundVecs.Add((v, info.type));
        }
        if (memBoundVecs.Count > 1) {
            M.Add(("vec_wcopy", $"whole-struct OV_ load/store all ({memBoundVecs.Count})", q => wrapMemBoundVecsAsStruct(q, null)));
        }
        foreach (var (v, _) in memBoundVecs.Take(8)) {
            string vName = v;
            M.Add(("vec_wcopy", $"whole-struct OV_ load/store {vName}", q => wrapMemBoundVecsAsStruct(q, vName)));
        }
    }

    static Src? unwrapSingleVecStruct(Src s, string v, string uType, string vty) {
        int di = s.decl.ToList().FindIndex(d => d.Trim() == $"{uType} {v};");
        if (di < 0) return null;
        if (s.body.Any(l => Regex.IsMatch(l, $@"\b{v}\.(?!o0\b)") || l.Contains($"({uType}*)"))) return null;
        var o = s.copy();
        o.decl[di] = $"{vty} {v};";
        var rx = new Regex($@"\b{v}\.o0\b");
        for (int i = 0; i < o.body.Count; i++) o.body[i] = rx.Replace(o.body[i], v);
        return o;
    }

    static (int start, int count, string baseExpr)? findMultiVecStructCopy(Src s, string v, string vty, int cnt, bool isStore) {
        for (int i = 0; i + cnt <= s.body.Count; i++) {
            string? basePtr = null;
            var seen = new HashSet<int>();
            bool ok = true;
            for (int k = 0; k < cnt; k++) {
                string l = s.body[i + k];
                string memSide;
                int fieldOff;
                if (!isStore) {
                    var m = Regex.Match(l, $@"^{v}\.o(\d+) = \*\({vty}\*\)(.+);$");
                    if (!m.Success) { ok = false; break; }
                    fieldOff = int.Parse(m.Groups[1].Value);
                    memSide = m.Groups[2].Value.Trim();
                } else {
                    var m = Regex.Match(l, $@"^\*\({vty}\*\)(.+) = {v}\.o(\d+);$");
                    if (!m.Success) { ok = false; break; }
                    memSide = m.Groups[1].Value.Trim();
                    fieldOff = int.Parse(m.Groups[2].Value);
                }
                if (fieldOff % 16 != 0 || fieldOff / 16 >= cnt || !seen.Add(fieldOff)) { ok = false; break; }
                string bExpr;
                int off;
                var om = Regex.Match(memSide, @"^\((.+?) \+ (\d+)i64\)$");
                if (om.Success) {
                    bExpr = om.Groups[1].Value.Trim();
                    off = int.Parse(om.Groups[2].Value);
                } else {
                    bExpr = memSide;
                    off = 0;
                }
                if (off != fieldOff) { ok = false; break; }
                basePtr ??= bExpr;
                if (bExpr != basePtr) { ok = false; break; }
            }
            if (ok && seen.Count == cnt && basePtr is not null)
                return (i, cnt, basePtr);
        }
        return null;
    }

    static bool isMemToMemVecCopy(string l, out string vty, out string dst, out string src) {
        vty = dst = src = "";
        var m = Regex.Match(l, @"^\*\((__m128[id]?)\*\)");
        if (!m.Success || !l.EndsWith(";")) return false;
        vty = m.Groups[1].Value;
        int dEnd = operandEnd(l, m.Length);
        if (dEnd < 0 || dEnd + 3 >= l.Length || l[dEnd..(dEnd + 3)] != " = ") return false;
        dst = l[m.Length..dEnd];
        string rhs = l[(dEnd + 3)..^1];
        string pfx = $"*({vty}*)";
        if (!rhs.StartsWith(pfx)) return false;
        int sEnd = operandEnd(rhs, pfx.Length);
        if (sEnd != rhs.Length) return false;
        src = rhs[pfx.Length..];
        return true;
    }

    static (string baseExpr, long off) splitPtrOff(string ptr) {
        var m = Regex.Match(ptr.Trim(), @"^\((.+?) \+ (-?\d+)i64\)$");
        return m.Success ? (m.Groups[1].Value.Trim(), long.Parse(m.Groups[2].Value)) : (ptr.Trim(), 0L);
    }

    static List<(int start, int count, string dst0, string src0)> findContiguousMemVecCopies(Src s) {
        var res = new List<(int, int, string, string)>();
        for (int i = 0; i < s.body.Count;) {
            if (!isMemToMemVecCopy(s.body[i], out string vty0, out string d0, out string s0)) { i++; continue; }
            var (db, doff) = splitPtrOff(d0);
            var (sb, soff) = splitPtrOff(s0);
            int n = 1;
            while (n < 4 && i + n < s.body.Count && isMemToMemVecCopy(s.body[i + n], out string vt, out string dn, out string sn)) {
                if (vt != vty0) break;
                var (dbn, doffn) = splitPtrOff(dn);
                var (sbn, soffn) = splitPtrOff(sn);
                if (dbn != db || sbn != sb || doffn != doff + n * 16 || soffn != soff + n * 16) break;
                n++;
            }
            if (n >= 2) res.Add((i, n, d0, s0));
            i += n;
        }
        return res;
    }

    static Src? rewriteBlockMemCopy(Src s, string firstLine, int cnt) {
        var found = findContiguousMemVecCopies(s).FirstOrDefault(x => s.body[x.start] == firstLine && x.count == cnt);
        if (found.count != cnt) return null;
        string stName = $"V{cnt * 16}_";
        string fields = string.Join(" ", Enumerable.Range(0, cnt).Select(k => $"__m128 o{k};"));
        var o = s.copy();
        insertTypeDefInHead(o, $"struct __declspec(align(16)) {stName} {{ {fields} }};");
        o.body[found.start] = $"*({stName}*){found.dst0} = *({stName}*){found.src0};";
        for (int k = cnt - 1; k >= 1; k--) o.body.RemoveAt(found.start + k);
        return o;
    }

    static Src? rewriteMemCopyStruct(Src s, string targetLine, bool aligned) {
        int idx = s.body.ToList().IndexOf(targetLine);
        if (idx < 0 || !isMemToMemVecCopy(targetLine, out string vty, out string dst, out string src)) return null;
        string stName = aligned ? (vty == "__m128i" ? "V16I_" : vty == "__m128d" ? "V16D_" : "V16_") : "V16U_";
        string stDef = aligned
            ? $"struct __declspec(align(16)) {stName} {{ {vty} o; }};"
            : $"struct {stName} {{ f4 o[4]; }};";
        var o = s.copy();
        insertTypeDefInHead(o, stDef);
        o.body[idx] = $"*({stName}*){dst} = *({stName}*){src};";
        return o;
    }

    static Src? rewriteAllMemCopyStruct(Src s, bool aligned) {
        Src cur = s;
        bool any = false;
        foreach (string l in s.body.ToList()) {
            if (isMemToMemVecCopy(l, out _, out _, out _)) {
                var nxt = rewriteMemCopyStruct(cur, l, aligned);
                if (nxt is not null) { cur = nxt; any = true; }
            }
        }
        return any ? cur : null;
    }

    static Src? wrapMemBoundVecsAsStruct(Src s, string? onlyVar) {
        var decls = localDecls(s);
        var targets = new List<(string v, string vty, int declIdx)>();
        foreach (var (v, info) in decls) {
            if (info.isArr || !isVecType(info.type) || (onlyVar is not null && v != onlyVar) || s.body.Any(l => l.Contains("&" + v))) continue;
            bool hasWholeMem = s.body.Any(l =>
                l.StartsWith($"{v} = *({info.type}*)") && operandEnd(l, ($"{v} = *({info.type}*)").Length) == l.Length - 1 ||
                trySplitVecStore(l, out string stTy, out _, out string rhs) && stTy == info.type && rhs.Trim() == v);
            if (hasWholeMem) targets.Add((v, info.type, info.declIdx));
        }
        if (targets.Count == 0) return null;
        var o = s.copy();
        foreach (var (v, vty, di) in targets) {
            string u = vty switch { "__m128i" => "OVI_", "__m128d" => "OVD_", _ => "OV_" };
            insertTypeDefInHead(o, $"struct __declspec(align(16)) {u} {{ {vty} f; }};");
            o.decl[di] = $"{u} {v};";
            string loadPfx = $"{v} = *({vty}*)";
            for (int i = 0; i < o.body.Count; i++) {
                string l = o.body[i];
                if (l.StartsWith(loadPfx) && operandEnd(l, loadPfx.Length) == l.Length - 1) {
                    // Whole-struct cls=6 load: `v = *(OV_*)p;`
                    string ptr = l[loadPfx.Length..^1];
                    o.body[i] = $"{v} = *({u}*){ptr};";
                } else if (trySplitVecStore(l, out string stTy, out string stPtr, out string rhs) && stTy == vty && rhs.Trim() == v) {
                    // Whole-struct cls=6 store: `*(OV_*)p = v;`
                    o.body[i] = $"*({u}*){stPtr} = {v};";
                } else {
                    o.body[i] = replaceWord(l, v, $"{v}.f");
                }
            }
        }
        return o;
    }

    // -------------------------------------------------------------------------
    // Family 1d/1e: Per-place load/store intrinsics <-> direct deref
    // [LowerIntrin / IntrinOpcodeMap / LoIsXmmMbMove 100464e0]
    // -------------------------------------------------------------------------

    static readonly Regex RX_MM_LOAD = new(@"\b(_mm_loadu?_(?:ps|pd|si128))\(", RegexOptions.Compiled);
    static readonly Regex RX_MM_STORE_STMT = new(@"^(_mm_storeu?_(?:ps|pd|si128))\((.+)\);$", RegexOptions.Compiled);
    static readonly Regex RX_MM_STORE_SCALAR = new(@"^(_mm_store_s([sd]))\((.+)\);$", RegexOptions.Compiled);
    static readonly Regex RX_MM_LOAD_SCALAR = new(@"\b(_mm_load_s([sd]))\(", RegexOptions.Compiled);
    static readonly Regex RX_MM_SET_SCALAR_MEM = new(@"\b(_mm_set_s([sd]))\(\*\(f([48])\*\)", RegexOptions.Compiled);

    static void addFamily1LoadStore(Src s, Lst<(string, string, Alt)> M) {
        var loadLines = new List<string>();
        var storeLines = new List<string>();
        foreach (string l in s.body) {
            if (l.StartsWith("#")) continue;
            bool isStore = trySplitVecStore(l, out _, out _, out string rhs);
            if (isStore) storeLines.Add(l);
            string searchPart = isStore ? rhs : l;
            if (RX_DEREF_VEC.IsMatch(searchPart)) loadLines.Add(l);
        }

        if (loadLines.Count > 0) {
            M.Add(("vec_ls", $"all loads ({loadLines.Count}) -> _mm_load_*", q => rewriteDerefLoads(q, null, unaligned: false)));
            M.Add(("vec_ls", $"all loads ({loadLines.Count}) -> _mm_loadu_*", q => rewriteDerefLoads(q, null, unaligned: true)));
            foreach (string ln in loadLines.Distinct().Take(12)) {
                string snap = ln;
                M.Add(("vec_ls", $"load -> _mm_load_* : {shortLabel(snap, 30)}", q => rewriteDerefLoads(q, snap, unaligned: false)));
                M.Add(("vec_ls", $"load -> _mm_loadu_* : {shortLabel(snap, 30)}", q => rewriteDerefLoads(q, snap, unaligned: true)));
            }
        }

        if (storeLines.Count > 0) {
            M.Add(("vec_ls", $"all stores ({storeLines.Count}) -> _mm_store_*", q => rewriteDerefStores(q, null, unaligned: false)));
            M.Add(("vec_ls", $"all stores ({storeLines.Count}) -> _mm_storeu_*", q => rewriteDerefStores(q, null, unaligned: true)));
            foreach (string ln in storeLines.Distinct().Take(12)) {
                string snap = ln;
                M.Add(("vec_ls", $"store -> _mm_store_* : {shortLabel(snap, 30)}", q => rewriteDerefStores(q, snap, unaligned: false)));
                M.Add(("vec_ls", $"store -> _mm_storeu_* : {shortLabel(snap, 30)}", q => rewriteDerefStores(q, snap, unaligned: true)));
            }
        }

        var mmLoadLines = s.body.Where(l => RX_MM_LOAD.IsMatch(l)).Distinct().ToList();
        if (mmLoadLines.Count > 0) {
            M.Add(("vec_ls", $"all _mm_load* ({mmLoadLines.Count}) -> deref", q => rewriteMmLoadsToDeref(q, null)));
            foreach (string ln in mmLoadLines.Take(8)) {
                string snap = ln;
                M.Add(("vec_ls", $"_mm_load* -> deref : {shortLabel(snap, 28)}", q => rewriteMmLoadsToDeref(q, snap)));
            }
        }

        var mmStoreLines = s.body.Where(l => RX_MM_STORE_STMT.IsMatch(l)).Distinct().ToList();
        if (mmStoreLines.Count > 0) {
            M.Add(("vec_ls", $"all _mm_store* ({mmStoreLines.Count}) -> deref", q => rewriteMmStoresToDeref(q, null)));
            foreach (string ln in mmStoreLines.Take(8)) {
                string snap = ln;
                M.Add(("vec_ls", $"_mm_store* -> deref : {shortLabel(snap, 28)}", q => rewriteMmStoresToDeref(q, snap)));
            }
        }

        var mmStoreScalar = s.body.Where(l => RX_MM_STORE_SCALAR.IsMatch(l)).Distinct().ToList();
        if (mmStoreScalar.Count > 0) {
            M.Add(("vec_ls", $"all _mm_store_ss/sd ({mmStoreScalar.Count}) -> _mm_cvt*", q => rewriteMmStoreScalarToCvt(q, null)));
            foreach (string ln in mmStoreScalar.Take(8)) {
                string snap = ln;
                M.Add(("vec_ls", $"_mm_store_s* -> cvt : {shortLabel(snap, 28)}", q => rewriteMmStoreScalarToCvt(q, snap)));
            }
        }

        var mmLoadScalar = s.body.Where(l => RX_MM_LOAD_SCALAR.IsMatch(l)).Distinct().ToList();
        if (mmLoadScalar.Count > 0) {
            M.Add(("vec_ls", $"all _mm_load_ss/sd ({mmLoadScalar.Count}) -> _mm_set_s*", q => rewriteMmLoadScalarToSet(q, null)));
            foreach (string ln in mmLoadScalar.Take(8)) {
                string snap = ln;
                M.Add(("vec_ls", $"_mm_load_s* -> set_s* : {shortLabel(snap, 28)}", q => rewriteMmLoadScalarToSet(q, snap)));
            }
        }

        var setScalarMem = s.body.Where(l => RX_MM_SET_SCALAR_MEM.IsMatch(l)).Distinct().ToList();
        if (setScalarMem.Count > 0) {
            M.Add(("vec_ls", $"all _mm_set_s*(*p) ({setScalarMem.Count}) -> _mm_load_s*", q => rewriteSetScalarMemToLoad(q, null)));
        }
    }

    static bool trySplitVecStore(string l, out string vty, out string ptr, out string rhs) {
        vty = ptr = rhs = "";
        var m = Regex.Match(l, @"^\*\((__m128[id]?)\*\)");
        if (!m.Success || !l.EndsWith(";")) return false;
        vty = m.Groups[1].Value;
        int end = operandEnd(l, m.Length);
        if (end < 0 || end + 3 >= l.Length || l[end..(end + 3)] != " = ") return false;
        ptr = l[m.Length..end];
        rhs = l[(end + 3)..^1];
        return true;
    }

    static string loadIntrinFor(string vty, bool unaligned, string ptrExpr) => vty switch {
        "__m128i" => $"{(unaligned ? "_mm_loadu_si128" : "_mm_load_si128")}((const __m128i*)({ptrExpr}))",
        "__m128d" => $"{(unaligned ? "_mm_loadu_pd" : "_mm_load_pd")}((const double*)({ptrExpr}))",
        _ => $"{(unaligned ? "_mm_loadu_ps" : "_mm_load_ps")}((const float*)({ptrExpr}))"
    };

    static string storeIntrinFor(string vty, bool unaligned, string ptrExpr, string valExpr) => vty switch {
        "__m128i" => $"{(unaligned ? "_mm_storeu_si128" : "_mm_store_si128")}((__m128i*)({ptrExpr}), {valExpr});",
        "__m128d" => $"{(unaligned ? "_mm_storeu_pd" : "_mm_store_pd")}((double*)({ptrExpr}), {valExpr});",
        _ => $"{(unaligned ? "_mm_storeu_ps" : "_mm_store_ps")}((float*)({ptrExpr}), {valExpr});"
    };

    static string rewriteDerefLoadsInExpr(string expr, bool unaligned, out bool changed) {
        changed = false;
        string cur = expr;
        int from = 0;
        for (int guard = 0; guard < 40 && from < cur.Length; guard++) {
            var m = RX_DEREF_VEC.Match(cur, from);
            if (!m.Success) break;
            int end = operandEnd(cur, m.Index + m.Length);
            if (end < 0) { from = m.Index + m.Length; continue; }
            string ptr = cur[(m.Index + m.Length)..end];
            string rep = loadIntrinFor(m.Groups[1].Value, unaligned, ptr);
            cur = cur[..m.Index] + rep + cur[end..];
            from = m.Index + rep.Length;
            changed = true;
        }
        return cur;
    }

    static Src? rewriteDerefLoads(Src s, string? onlyLine, bool unaligned) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            if (trySplitVecStore(l, out string vty, out string ptr, out string rhs)) {
                string nr = rewriteDerefLoadsInExpr(rhs, unaligned, out bool ch);
                if (ch) { o.body[i] = $"*({vty}*){ptr} = {nr};"; any = true; }
            } else {
                string nl = rewriteDerefLoadsInExpr(l, unaligned, out bool ch);
                if (ch) { o.body[i] = nl; any = true; }
            }
            if (onlyLine is not null && any) break;
        }
        return any ? o : null;
    }

    static Src? rewriteDerefStores(Src s, string? onlyLine, bool unaligned) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            if (trySplitVecStore(l, out string vty, out string ptr, out string rhs)) {
                o.body[i] = storeIntrinFor(vty, unaligned, ptr, rhs);
                any = true;
                if (onlyLine is not null) break;
            }
        }
        return any ? o : null;
    }

    static Src? rewriteMmLoadsToDeref(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            string cur = l;
            for (int guard = 0; guard < 20; guard++) {
                var m = RX_MM_LOAD.Match(cur);
                if (!m.Success) break;
                int open = m.Index + m.Length - 1, cl = closeDelim(cur, open);
                if (cl < 0) break;
                string fn = m.Groups[1].Value, arg = cur[(open + 1)..cl].Trim();
                string vty = fn.EndsWith("_si128") ? "__m128i" : fn.EndsWith("_pd") ? "__m128d" : "__m128";
                cur = cur[..m.Index] + $"(*({vty}*)({arg}))" + cur[(cl + 1)..];
                any = true;
            }
            o.body[i] = cur;
            if (onlyLine is not null && cur != l) break;
        }
        return any ? o : null;
    }

    static Src? rewriteMmStoresToDeref(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            var m = RX_MM_STORE_STMT.Match(l);
            if (!m.Success) continue;
            int open = l.IndexOf('('), cl = closeDelim(l, open);
            if (cl != l.Length - 2) continue;
            var args = splitArgs(l, open, cl);
            if (args.Count != 2) continue;
            string fn = m.Groups[1].Value;
            string vty = fn.EndsWith("_si128") ? "__m128i" : fn.EndsWith("_pd") ? "__m128d" : "__m128";
            string pArg = l[args[0].from..args[0].to].Trim(), vArg = l[args[1].from..args[1].to].Trim();
            o.body[i] = $"*({vty}*)({pArg}) = {vArg};";
            any = true;
            if (onlyLine is not null) break;
        }
        return any ? o : null;
    }

    static Src? rewriteMmStoreScalarToCvt(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            var m = RX_MM_STORE_SCALAR.Match(l);
            if (!m.Success) continue;
            int open = l.IndexOf('('), cl = closeDelim(l, open);
            if (cl != l.Length - 2) continue;
            var args = splitArgs(l, open, cl);
            if (args.Count != 2) continue;
            bool isD = m.Groups[2].Value == "d";
            string pArg = l[args[0].from..args[0].to].Trim(), vArg = l[args[1].from..args[1].to].Trim();
            string fty = isD ? "f8" : "f4", cvt = isD ? "_mm_cvtsd_f64" : "_mm_cvtss_f32";
            o.body[i] = $"*({fty}*)({pArg}) = {cvt}({vArg});";
            any = true;
            if (onlyLine is not null) break;
        }
        return any ? o : null;
    }

    static Src? rewriteMmLoadScalarToSet(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            string cur = l;
            for (int guard = 0; guard < 16; guard++) {
                var m = RX_MM_LOAD_SCALAR.Match(cur);
                if (!m.Success) break;
                int open = m.Index + m.Length - 1, cl = closeDelim(cur, open);
                if (cl < 0) break;
                bool isD = m.Groups[2].Value == "d";
                string arg = cur[(open + 1)..cl].Trim();
                string fty = isD ? "f8" : "f4", setFn = isD ? "_mm_set_sd" : "_mm_set_ss";
                cur = cur[..m.Index] + $"{setFn}(*(const {fty}*)({arg}))" + cur[(cl + 1)..];
                any = true;
            }
            o.body[i] = cur;
            if (onlyLine is not null && cur != l) break;
        }
        return any ? o : null;
    }

    static Src? rewriteSetScalarMemToLoad(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            string cur = l;
            for (int guard = 0; guard < 16; guard++) {
                var m = RX_MM_SET_SCALAR_MEM.Match(cur);
                if (!m.Success) break;
                int open = m.Index + m.Groups[1].Length, cl = closeDelim(cur, open);
                if (cl < 0) break;
                string inner = cur[(open + 1)..cl].Trim();
                bool isD = m.Groups[2].Value == "d";
                string pfx = isD ? "*(f8*)" : "*(f4*)";
                if (!inner.StartsWith(pfx)) break;
                int end = operandEnd(inner, pfx.Length);
                if (end != inner.Length) break;
                string ptr = inner[pfx.Length..];
                string loadFn = isD ? "_mm_load_sd((const double*)" : "_mm_load_ss((const float*)";
                cur = cur[..m.Index] + $"{loadFn}({ptr}))" + cur[(cl + 1)..];
                any = true;
            }
            o.body[i] = cur;
        }
        return any ? o : null;
    }

    // -------------------------------------------------------------------------
    // Family 1f/1g: Union member access vs direct pointer deref / lane collapse
    // [RdrSetUnionAccess 100b8920]
    // -------------------------------------------------------------------------

    static void addFamily1Union(Src s, Lst<(string, string, Alt)> M) {
        var decls = localDecls(s);
        var unionVecMembers = new Dictionary<string, List<(string memName, int off, string vty)>>();
        foreach (string h in s.head) {
            var um = RX_UNION_DEF.Match(h.Trim());
            if (!um.Success) continue;
            string uName = um.Groups[1].Value;
            var mems = new List<(string, int, string)>();
            foreach (Match mm in RX_UNION_MEM_VEC.Matches(um.Groups[2].Value)) {
                int off = mm.Groups[1].Success ? int.Parse(mm.Groups[1].Value) : 0;
                mems.Add((mm.Groups[3].Value, off, mm.Groups[2].Value));
            }
            if (mems.Count > 0) unionVecMembers[uName] = mems;
        }

        foreach (var (v, info) in decls) {
            if (info.isArr || !unionVecMembers.TryGetValue(info.type, out var mems)) continue;
            var usedMems = mems.Where(m => s.body.Any(l => l.Contains($"{v}.{m.memName}.f"))).ToList();
            if (usedMems.Count == 0) continue;
            string vName = v;

            // 1f. Union member `v.mK_12_16.f` -> `*(__m128*)((s8)&v + Ki64)` (drops RdrSetUnionAccess 0x40000)
            if (usedMems.Count > 1) {
                var allMems = usedMems;
                M.Add(("vec_union", $"union {vName} all ({allMems.Count}) vec fields -> ptr deref", q => rewriteUnionVecMembers(q, vName, allMems)));
            }
            foreach (var mem in usedMems.Take(8)) {
                var one = new List<(string, int, string)> { mem };
                M.Add(("vec_union", $"union {vName}.{mem.memName}.f -> ptr deref", q => rewriteUnionVecMembers(q, vName, one)));
            }

            // 1g. Collapse 4 scalar `f4` lane writes `v.m{K,K+4,K+8,K+12}_5_4.f = x;` into `v.mK_12_16.f = _mm_set_ps(w, z, y, x);`
            foreach (var mem in usedMems.Where(m => m.vty == "__m128")) {
                var memSnap = mem;
                if (collapseUnion4Lanes(s, vName, memSnap) is not null) {
                    M.Add(("vec_union", $"union {vName}.{memSnap.memName}.f <- 4 scalar lanes (_mm_set_ps)", q => collapseUnion4Lanes(q, vName, memSnap)));
                }
            }
        }

        // 1h. Convert `struct U_v` with `__m128 oK` fields to `union` member access (sets RdrSetUnionAccess 0x40000)
        foreach (string h in s.head) {
            var sm = RX_STRUCT_DEF.Match(h.Trim());
            if (!sm.Success || !sm.Groups[2].Value.Contains("__m128")) continue;
            string uName = sm.Groups[1].Value;
            var vars = decls.Where(kv => !kv.Value.isArr && kv.Value.type == uName).Select(kv => kv.Key).ToList();
            if (vars.Count == 0) continue;
            // Only if struct is NOT copied as a whole (`*(U_v*)` or `v = w`)
            if (s.body.Any(l => l.Contains($"({uName}*)"))) continue;
            string uSnap = uName;
            if (structVecToUnion(s, uSnap, vars) is not null) {
                M.Add(("vec_union", $"struct {uSnap} -> union (RdrSetUnionAccess)", q => structVecToUnion(q, uSnap, vars)));
            }
        }
    }

    static Src? rewriteUnionVecMembers(Src s, string v, List<(string memName, int off, string vty)> mems) {
        var o = s.copy();
        bool any = false;
        foreach (var (memName, off, vty) in mems) {
            string pat = $"{v}.{memName}.f";
            string addrExpr = off == 0 ? $"*({vty}*)&{v}" : $"*({vty}*)((s8)&{v} + {off}i64)";
            for (int i = 0; i < o.body.Count; i++) {
                if (!o.body[i].Contains(pat)) continue;
                string l = o.body[i];
                if (l.StartsWith(pat + " = ")) {
                    o.body[i] = addrExpr + " = " + l[(pat.Length + 3)..].Replace(pat, $"({addrExpr})");
                } else {
                    o.body[i] = l.Replace(pat, $"({addrExpr})");
                }
                any = true;
            }
        }
        return any ? o : null;
    }

    static Src? collapseUnion4Lanes(Src s, string v, (string memName, int off, string vty) mem) {
        // Find a straight stretch containing writes to all 4 offsets off, off+4, off+8, off+12
        string[] pats = Enumerable.Range(0, 4).Select(k => $"{v}.m{mem.off + k * 4}_5_4.f = ").ToArray();
        for (int a = 0; a < s.body.Count;) {
            if (!isStraight(s.body[a])) { a++; continue; }
            int b = a;
            while (b < s.body.Count && isStraight(s.body[b])) b++;
            int[] lines = [-1, -1, -1, -1];
            string[] vals = ["", "", "", ""];
            for (int i = a; i < b; i++) {
                string l = s.body[i];
                for (int k = 0; k < 4; k++) {
                    if (l.StartsWith(pats[k]) && l.EndsWith(";")) {
                        if (lines[k] >= 0) { lines[0] = -2; break; }
                        lines[k] = i;
                        vals[k] = l[pats[k].Length..^1].Trim();
                    }
                }
            }
            if (lines.All(x => x >= 0)) {
                int lo = lines.Min(), hi = lines.Max();
                // Check no read of v between lo and hi and no redefinition of any rhs var between each write and hi
                bool ok = true;
                for (int k = 0; k < 4 && ok; k++) {
                    if (RX_CALL_NON_MM.IsMatch(vals[k]) || vals[k].Contains("*(")) { ok = false; break; }
                    var deps = RX_IDENT.Matches(vals[k]).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
                    for (int j = lines[k] + 1; j <= hi; j++) {
                        if (lhsVar(s.body[j]) is { } w && deps.Contains(w)) { ok = false; break; }
                    }
                }
                for (int j = lo; j <= hi && ok; j++) {
                    if (lines.Contains(j)) continue;
                    if (hasWord(s.body[j], v)) ok = false;
                }
                if (ok) {
                    var o = s.copy();
                    o.body[hi] = $"{v}.{mem.memName}.f = _mm_set_ps({vals[3]}, {vals[2]}, {vals[1]}, {vals[0]});";
                    foreach (int rm in lines.Where(x => x != hi).OrderByDescending(x => x)) o.body.RemoveAt(rm);
                    return o;
                }
            }
            a = b;
        }
        return null;
    }

    static Src? structVecToUnion(Src s, string uName, List<string> vars) {
        int hi = s.head.ToList().FindIndex(h => h.Trim().StartsWith($"struct {uName} {{"));
        if (hi < 0) return null;
        var sm = RX_STRUCT_DEF.Match(s.head[hi].Trim());
        if (!sm.Success) return null;
        var parts = sm.Groups[2].Value.Split(';').Select(x => x.Trim()).Where(x => x != "").ToList();
        var fields = new List<(string ty, string name, int off)>();
        int curOff = 0;
        foreach (string p in parts) {
            var pm = Regex.Match(p, @"^char p(\d+)\[(\d+)\]$");
            if (pm.Success) { curOff = int.Parse(pm.Groups[1].Value) + int.Parse(pm.Groups[2].Value); continue; }
            var fm = Regex.Match(p, @"^(__m128[id]?|f4|f8|s1|u1|s2|u2|s4|u4|s8|u8|P)\s+(o(\d+))$");
            if (!fm.Success) return null;
            int off = int.Parse(fm.Groups[3].Value);
            fields.Add((fm.Groups[1].Value, fm.Groups[2].Value, off));
            int sz = fm.Groups[1].Value.StartsWith("__m128") ? 16 : fm.Groups[1].Value is "f8" or "s8" or "u8" or "P" ? 8 : fm.Groups[1].Value is "f4" or "s4" or "u4" ? 4 : fm.Groups[1].Value is "s2" or "u2" ? 2 : 1;
            curOff = Math.Max(curOff, off + sz);
        }
        if (fields.Count == 0 || !fields.Any(f => isVecType(f.ty))) return null;
        var unionParts = fields.Select(f => $"struct {{ {(f.off > 0 ? $"char p[{f.off}]; " : "")}{f.ty} f; }} {f.name};");
        string newHead = $"union {uName} {{ {string.Join(" ", unionParts)} char all[{curOff}]; }};";
        var o = s.copy();
        o.head = o.head.Copy();
        o.head[hi] = newHead;
        foreach (string v in vars) {
            foreach (var f in fields) {
                var rx = new Regex($@"\b{v}\.{f.name}\b");
                for (int i = 0; i < o.body.Count; i++) o.body[i] = rx.Replace(o.body[i], $"{v}.{f.name}.f");
            }
        }
        return o;
    }

    // =========================================================================
    // FAMILY 2: One named variable per value vs Nested expression
    // [GoptCanCopyValue 1010f280, GoptSingleUseCopyPropLegal 1009b880,
    //  GoptSingleUseCopyProp 1010c770, GoptLocalCopyPropagation 100623b0,
    //  OptLeftWeightTree 100abf60, OptHashNode 100ac8c0]
    // =========================================================================

    static void addFamily2Inline(Src s, Lst<(string, string, Alt)> M) {
        var decls = localDecls(s);
        var candidates = new List<string>();
        foreach (var (v, info) in decls) {
            if (info.isArr || !isVecType(info.type)) continue;
            if (canInlineSingleUseVec(s, v) is not null) candidates.Add(v);
        }
        if (candidates.Count > 1) {
            M.Add(("vec_inline", $"inline all single-use vec vars ({candidates.Count})", q => {
                Src cur = q;
                bool any = false;
                for (int pass = 0; pass < 4; pass++) {
                    bool ch = false;
                    foreach (var (v, info) in localDecls(cur)) {
                        if (info.isArr || !isVecType(info.type)) continue;
                        if (inlineSingleUseVec(cur, v) is { } nxt) { cur = nxt; any = true; ch = true; }
                    }
                    if (!ch) break;
                }
                return any ? cur : null;
            }));
        }
        foreach (string v in candidates.Take(20)) {
            string vName = v;
            M.Add(("vec_inline", $"inline single-use vec {vName}", q => inlineSingleUseVec(q, vName)));
        }
    }

    static (int defLine, int useLine, string rhs)? canInlineSingleUseVec(Src s, string v) {
        if (s.body.Any(l => l.Contains("&" + v))) return null;
        int defLine = -1, useLine = -1, totalReads = 0;
        string rhs = "";
        var rx = new Regex($@"\b{v}\b");
        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i];
            if (!rx.IsMatch(l)) continue;
            var sm = RX_SET_VAR.Match(l);
            if (sm.Success && sm.Groups[1].Value == v) {
                if (defLine >= 0 || rx.IsMatch(sm.Groups[2].Value)) return null;
                defLine = i;
                rhs = sm.Groups[2].Value;
            } else {
                totalReads += rx.Matches(l).Count;
                useLine = i;
            }
        }
        if (defLine < 0 || useLine <= defLine || totalReads != 1) return null;
        if (RX_CALL_NON_MM.IsMatch(rhs) || rhs.Contains("volatile")) return null;
        var deps = RX_IDENT.Matches(rhs).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
        bool readsMem = rhs.Contains("*(") || rhs.Contains("DAT_") || rhs.Contains("_mm_load");
        for (int k = defLine + 1; k < useLine; k++) {
            string l = s.body[k];
            if (!isStraight(l)) return null;
            if (lhsVar(l) is { } w && deps.Contains(w)) return null;
            if (readsMem && stmtWritesMem(l)) return null;
        }
        return (defLine, useLine, rhs);
    }

    static Src? inlineSingleUseVec(Src s, string v) {
        if (canInlineSingleUseVec(s, v) is not { } info) return null;
        var o = s.copy();
        o.body[info.useLine] = replaceWord(o.body[info.useLine], v, $"({info.rhs})");
        o.body.RemoveAt(info.defLine);
        int di = o.decl.ToList().FindIndex(d => Regex.IsMatch(d.Trim(), $@"^__m128[id]?\s+{v};$"));
        if (di >= 0) o.decl.RemoveAt(di);
        return o;
    }

    static void addFamily2Outline(Src s, Lst<(string, string, Alt)> M) {
        // 2b-i. Hoist repeated `*(__m128[id]*)p` loads
        var repLoads = findRepeatedVecLoads(s);
        if (repLoads.Count > 1) {
            M.Add(("vec_outline", $"hoist all repeated vec loads ({repLoads.Count})", q => {
                Src cur = q; bool any = false;
                for (int k = 0; k < 12; k++) {
                    var L = findRepeatedVecLoads(cur);
                    if (L.Count == 0) break;
                    var nxt = hoistRepeatedVecLoad(cur, L[0].loadExpr);
                    if (nxt is null) break;
                    cur = nxt; any = true;
                }
                return any ? cur : null;
            }));
        }
        foreach (var item in repLoads.Take(12)) {
            string exprSnap = item.loadExpr;
            M.Add(("vec_outline", $"hoist repeated load {shortLabel(exprSnap, 28)} ({item.count}x)", q => hoistRepeatedVecLoad(q, exprSnap)));
        }

        // 2b-ii. Hoist repeated `_mm_*` subexpressions (appears >= 2x in a straight stretch) into plain named var
        var repExprs = findRepeatedMmExprs(s);
        foreach (var item in repExprs.Take(8)) {
            string exprSnap = item.expr, vty = item.vty;
            M.Add(("vec_outline", $"hoist repeated {shortLabel(exprSnap, 28)} ({item.count}x)", q => hoistRepeatedMmExpr(q, exprSnap, vty)));
        }

        // 2b-iii. Outline nested `_mm_*` subexpressions into `[1]`-element arrays (prevents immediate re-fold by GoptSingleUseCopyProp 1010c770)
        var nestedSites = findNestedVecSubexprs(s);
        if (nestedSites.Count > 0) {
            M.Add(("vec_outline", $"flatten all nested _mm_* to [1] ({nestedSites.Count})", q => flattenAllNestedVec(q, asArray: true)));
            foreach (var site in nestedSites.Take(14)) {
                string lineSnap = s.body[site.line], subSnap = site.subExpr, vty = site.vty;
                M.Add(("vec_outline", $"name nested [1] {shortLabel(subSnap, 30)}", q => hoistNestedSubexpr(q, lineSnap, subSnap, vty, asArray: true)));
            }
        }
    }

    static List<(string loadExpr, string vty, int firstLine, int lastLine, int count)> findRepeatedVecLoads(Src s) {
        var found = new List<(string, string, int, int, int)>();
        var seen = new HashSet<string>();
        for (int a = 0; a < s.body.Count;) {
            if (!isStraight(s.body[a])) { a++; continue; }
            int b = a;
            while (b < s.body.Count && isStraight(s.body[b])) b++;
            var occ = new Dictionary<string, (string vty, List<int> lines)>();
            for (int i = a; i < b; i++) {
                string l = s.body[i];
                string rhs = trySplitVecStore(l, out _, out _, out string r) ? r : l;
                int from = 0;
                while (from < rhs.Length) {
                    var m = RX_DEREF_VEC.Match(rhs, from);
                    if (!m.Success) break;
                    int end = operandEnd(rhs, m.Index + m.Length);
                    if (end < 0) { from = m.Index + m.Length; continue; }
                    string full = rhs[m.Index..end];
                    if (!occ.TryGetValue(full, out var entry)) occ[full] = entry = (m.Groups[1].Value, new List<int>());
                    entry.lines.Add(i);
                    from = end;
                }
            }
            foreach (var (loadExpr, (vty, lines)) in occ) {
                if (lines.Count < 2 || !seen.Add(loadExpr)) continue;
                int first = lines[0], last = lines[^1];
                var deps = RX_IDENT.Matches(loadExpr).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
                bool ok = true;
                for (int k = first; k < last; k++) {
                    if (stmtWritesMem(s.body[k])) { ok = false; break; }
                    if (lhsVar(s.body[k]) is { } w && deps.Contains(w)) { ok = false; break; }
                }
                if (ok) found.Add((loadExpr, vty, first, last, lines.Count));
            }
            a = b;
        }
        return found.OrderByDescending(x => x.Item5).ToList();
    }

    static string replaceExprBoundary(string text, string expr, string rep) {
        if (string.IsNullOrEmpty(expr)) return text;
        bool endIdent = char.IsLetterOrDigit(expr[^1]) || expr[^1] == '_';
        if (!endIdent) return text.Replace(expr, rep);
        return Regex.Replace(text, Regex.Escape(expr) + @"(?![A-Za-z0-9_])", _ => rep);
    }

    static Src? hoistRepeatedVecLoad(Src s, string loadExpr) {
        var hit = findRepeatedVecLoads(s).FirstOrDefault(x => x.loadExpr == loadExpr);
        if (hit.loadExpr is null) return null;
        var o = s.copy();
        string v = freshVar(o);
        o.decl.Add($"{hit.vty} {v};");
        for (int i = hit.firstLine; i <= hit.lastLine; i++) {
            string l = o.body[i];
            if (trySplitVecStore(l, out string stTy, out string stPtr, out string rhs))
                o.body[i] = $"*({stTy}*){stPtr} = {replaceExprBoundary(rhs, loadExpr, v)};";
            else
                o.body[i] = replaceExprBoundary(l, loadExpr, v);
        }
        o.body.Insert(hit.firstLine, $"{v} = {loadExpr};");
        return o;
    }

    static List<(string expr, string vty, int firstLine, int lastLine, int count)> findRepeatedMmExprs(Src s) {
        var found = new List<(string, string, int, int, int)>();
        var seen = new HashSet<string>();
        for (int a = 0; a < s.body.Count;) {
            if (!isStraight(s.body[a])) { a++; continue; }
            int b = a;
            while (b < s.body.Count && isStraight(s.body[b])) b++;
            var occ = new Dictionary<string, (string vty, List<int> lines)>();
            for (int i = a; i < b; i++) {
                string l = s.body[i];
                if (!l.Contains("_mm_")) continue;
                int eq = l.IndexOf(" = ");
                int scan = eq >= 0 ? eq + 3 : 0;
                foreach (Match m in RX_MM_CALL.Matches(l, scan)) {
                    int open = m.Index + m.Length - 1, cl = closeDelim(l, open);
                    if (cl < 0) continue;
                    string fn = m.Groups[1].Value;
                    if (vecRetType(fn) is not { } vty) continue;
                    string sub = l[m.Index..(cl + 1)];
                    if (sub.StartsWith("_mm_setzero_") || RX_CALL_NON_MM.IsMatch(sub)) continue;
                    if (!occ.TryGetValue(sub, out var e)) occ[sub] = e = (vty, new List<int>());
                    e.lines.Add(i);
                }
            }
            foreach (var (expr, (vty, lines)) in occ) {
                if (lines.Count < 2 || !seen.Add(expr)) continue;
                int first = lines[0], last = lines[^1];
                bool readsMem = expr.Contains("*(") || expr.Contains("_mm_load");
                var deps = RX_IDENT.Matches(expr).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a")).ToHashSet();
                bool ok = true;
                for (int k = first; k < last; k++) {
                    if (readsMem && stmtWritesMem(s.body[k])) { ok = false; break; }
                    if (lhsVar(s.body[k]) is { } w && deps.Contains(w)) { ok = false; break; }
                }
                if (ok) found.Add((expr, vty, first, last, lines.Count));
            }
            a = b;
        }
        return found.OrderByDescending(x => x.Item5).ThenByDescending(x => x.Item1.Length).ToList();
    }

    static Src? hoistRepeatedMmExpr(Src s, string expr, string vty) {
        var hit = findRepeatedMmExprs(s).FirstOrDefault(x => x.expr == expr);
        if (hit.expr is null) return null;
        var o = s.copy();
        string v = freshVar(o);
        o.decl.Add($"{vty} {v};");
        for (int i = hit.firstLine; i <= hit.lastLine; i++) o.body[i] = o.body[i].Replace(expr, v);
        o.body.Insert(hit.firstLine, $"{v} = {expr};");
        return o;
    }

    static List<(int line, string subExpr, string vty, int depth)> findNestedVecSubexprs(Src s) {
        var res = new List<(int, string, string, int)>();
        var seen = new HashSet<string>();
        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i];
            if (!isStraight(l) || !l.Contains("_mm_") || l.Contains("&&") || l.Contains("||") || l.Contains('?')) continue;
            int rhsStart = l.IndexOf(" = ");
            int scanFrom = rhsStart >= 0 ? rhsStart + 3 : 0;
            var calls = new List<(int start, int end, string fn, string vty)>();
            foreach (Match m in RX_MM_CALL.Matches(l, scanFrom)) {
                int open = m.Index + m.Length - 1, cl = closeDelim(l, open);
                if (cl < 0) continue;
                string fn = m.Groups[1].Value;
                if (vecRetType(fn) is { } vty) calls.Add((m.Index, cl + 1, fn, vty));
            }
            if (calls.Count < 2) continue;
            foreach (var c in calls) {
                int depth = calls.Count(p => p.start < c.start && p.end > c.end);
                if (depth < 1) continue;
                string sub = l[c.start..c.end];
                if (sub.StartsWith("_mm_setzero_") || (sub.StartsWith("_mm_cast") && depth == 1 && !sub[8..].Contains("_mm_"))) continue;
                if (seen.Add($"{i}:{sub}")) res.Add((i, sub, c.vty, depth));
            }
        }
        return res.OrderByDescending(x => x.Item2.Length).ToList();
    }

    static Src? hoistNestedSubexpr(Src s, string targetLine, string subExpr, string vty, bool asArray) {
        int idx = s.body.ToList().IndexOf(targetLine);
        if (idx < 0 || !targetLine.Contains(subExpr)) return null;
        var o = s.copy();
        string v = freshVar(o);
        if (asArray) {
            o.decl.Add($"{vty} {v}[1];");
            o.body[idx] = targetLine.Replace(subExpr, $"{v}[0]");
            o.body.Insert(idx, $"{v}[0] = {subExpr};");
        } else {
            o.decl.Add($"{vty} {v};");
            o.body[idx] = targetLine.Replace(subExpr, v);
            o.body.Insert(idx, $"{v} = {subExpr};");
        }
        return o;
    }

    static Src? flattenAllNestedVec(Src s, bool asArray) {
        Src cur = s;
        bool any = false;
        for (int step = 0; step < 30; step++) {
            var sites = findNestedVecSubexprs(cur);
            if (sites.Count == 0) break;
            var pick = sites.OrderByDescending(x => x.depth).ThenBy(x => x.subExpr.Length).First();
            var nxt = hoistNestedSubexpr(cur, cur.body[pick.line], pick.subExpr, pick.vty, asArray);
            if (nxt is null) break;
            cur = nxt;
            any = true;
        }
        return any ? cur : null;
    }

    // -------------------------------------------------------------------------
    // Family 2c: Commutative packed intrinsic operand swap
    // [OptHashNode 100ac8c0, OptLeftWeightTree 100abf60, FactCanonSort 100ac2c0]
    // -------------------------------------------------------------------------

    static readonly HashSet<string> COMM_VEC_OPS = [
        "_mm_add_ps", "_mm_mul_ps", "_mm_and_ps", "_mm_or_ps", "_mm_xor_ps",
        "_mm_min_ps", "_mm_max_ps", "_mm_cmpeq_ps", "_mm_cmpneq_ps",
        "_mm_add_pd", "_mm_mul_pd", "_mm_and_pd", "_mm_or_pd", "_mm_xor_pd",
        "_mm_min_pd", "_mm_max_pd", "_mm_cmpeq_pd", "_mm_cmpneq_pd",
        "_mm_and_si128", "_mm_or_si128", "_mm_xor_si128",
        "_mm_add_epi8", "_mm_add_epi16", "_mm_add_epi32", "_mm_add_epi64",
        "_mm_adds_epi8", "_mm_adds_epi16", "_mm_adds_epu8", "_mm_adds_epu16",
        "_mm_mullo_epi16", "_mm_mulhi_epi16", "_mm_mulhi_epu16", "_mm_mul_epu32",
        "_mm_cmpeq_epi8", "_mm_cmpeq_epi16", "_mm_cmpeq_epi32",
        "_mm_min_epi16", "_mm_max_epi16", "_mm_min_epu8", "_mm_max_epu8"
    ];

    static void addFamily2Commutative(Src s, Lst<(string, string, Alt)> M) {
        var seen = new HashSet<string>();
        int added = 0;
        for (int i = 0; i < s.body.Count && added < 16; i++) {
            string l = s.body[i];
            if (!l.Contains("_mm_")) continue;
            foreach (Match m in RX_MM_CALL.Matches(l)) {
                string fn = m.Groups[1].Value;
                if (!COMM_VEC_OPS.Contains(fn)) continue;
                int open = m.Index + m.Length - 1, cl = closeDelim(l, open);
                if (cl < 0) continue;
                var args = splitArgs(l, open, cl);
                if (args.Count != 2) continue;
                string a0 = l[args[0].from..args[0].to].Trim(), a1 = l[args[1].from..args[1].to].Trim();
                if (a0 == a1) continue;
                string callExpr = l[m.Index..(cl + 1)];
                string swapped = $"{fn}({a1}, {a0})";
                if (!seen.Add(callExpr)) continue;
                string lineSnap = l, origSnap = callExpr, swapSnap = swapped;
                M.Add(("vec_comm", $"swap {fn}({shortLabel(a0, 14)}, {shortLabel(a1, 14)})", q => {
                    int idx = q.body.ToList().IndexOf(lineSnap);
                    if (idx < 0 || !q.body[idx].Contains(origSnap)) return null;
                    var o = q.copy();
                    int pos = o.body[idx].IndexOf(origSnap, StringComparison.Ordinal);
                    o.body[idx] = o.body[idx][..pos] + swapSnap + o.body[idx][(pos + origSnap.Length)..];
                    return o;
                }));
                if (++added >= 16) break;
            }
        }
    }

    // =========================================================================
    // FAMILY 3: Constants built from floats vs Constant in memory
    // [RdrConstantVectorInitToIntrin 1004f200, OptConstFold 100aabd0,
    //  MscIsXmmConst 100f4f00, MscIsFloatOrVectorConstant 10068180,
    //  MscIsVectorZero 100caad0, ItfBuildCallInterf 100d0d40]
    // =========================================================================

    readonly record struct VecConstInfo(string name, string vty, bool isConst, long va, uint[] u, string? floatExpr, string intExpr, string staticInit, bool allZero);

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

    static string? formatExactFloat(uint bits) {
        if (bits == 0x00000000u) return "0.0f";
        if (bits == 0x80000000u) return "-0.0f";
        float f = BitConverter.UInt32BitsToSingle(bits);
        if (float.IsNaN(f) || float.IsInfinity(f) || (bits & 0x7f800000u) == 0) return null;
        string s = f.ToString("R", CultureInfo.InvariantCulture);
        if (!s.Contains('.') && !s.Contains('E') && !s.Contains('e')) s += ".0";
        if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float back)) return null;
        if (BitConverter.SingleToUInt32Bits(back) != bits) return null;
        return s + "f";
    }

    static string? formatExactDouble(ulong bits) {
        if (bits == 0UL) return "0.0";
        if (bits == 0x8000000000000000UL) return "-0.0";
        double d = BitConverter.UInt64BitsToDouble(bits);
        if (double.IsNaN(d) || double.IsInfinity(d) || (bits & 0x7ff0000000000000UL) == 0) return null;
        string s = d.ToString("R", CultureInfo.InvariantCulture);
        if (!s.Contains('.') && !s.Contains('E') && !s.Contains('e')) s += ".0";
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double back)) return null;
        if (BitConverter.DoubleToUInt64Bits(back) != bits) return null;
        return s;
    }

    static string fmtInt32Lit(uint u) => $"(int)0x{u:x}u";

    static (string? floatExpr, string intExpr, string staticInit, bool allZero, uint[] u)? buildConstForms(rcpe.Image im, long va, string vty, string kName) {
        if (!isReadOnlyVa(im, va, 16)) return null;
        Bytes raw;
        try { raw = im.read(va, 16); } catch { return null; }
        uint[] u = [(uint)raw.U32(0), (uint)raw.U32(4), (uint)raw.U32(8), (uint)raw.U32(12)];
        bool allZero = u[0] == 0 && u[1] == 0 && u[2] == 0 && u[3] == 0;
        bool allEq = u[0] == u[1] && u[1] == u[2] && u[2] == u[3];
        string? floatExpr = null;
        string intExpr, staticInit;

        if (vty == "__m128") {
            if (allZero) {
                floatExpr = "_mm_setzero_ps()";
                intExpr = "_mm_setzero_ps()";
                staticInit = $"static const __m128 {kName} = {{ 0.0f, 0.0f, 0.0f, 0.0f }};";
            } else {
                string? f0 = formatExactFloat(u[0]), f1 = formatExactFloat(u[1]), f2 = formatExactFloat(u[2]), f3 = formatExactFloat(u[3]);
                if (f0 is not null && f1 is not null && f2 is not null && f3 is not null) {
                    floatExpr = allEq ? $"_mm_set1_ps({f0})" : $"_mm_set_ps({f3}, {f2}, {f1}, {f0})";
                    staticInit = $"static const __m128 {kName} = {{ {f0}, {f1}, {f2}, {f3} }};";
                } else {
                    staticInit = $"static const union {{ u4 u[4]; __m128 v; }} {kName} = {{{{ 0x{u[0]:x}u, 0x{u[1]:x}u, 0x{u[2]:x}u, 0x{u[3]:x}u }}}};";
                }
                string iCore = allEq
                    ? $"_mm_set1_epi32({fmtInt32Lit(u[0])})"
                    : $"_mm_set_epi32({fmtInt32Lit(u[3])}, {fmtInt32Lit(u[2])}, {fmtInt32Lit(u[1])}, {fmtInt32Lit(u[0])})";
                intExpr = $"_mm_castsi128_ps({iCore})";
            }
        } else if (vty == "__m128i") {
            intExpr = allZero ? "_mm_setzero_si128()"
                : allEq ? $"_mm_set1_epi32({fmtInt32Lit(u[0])})"
                : $"_mm_set_epi32({fmtInt32Lit(u[3])}, {fmtInt32Lit(u[2])}, {fmtInt32Lit(u[1])}, {fmtInt32Lit(u[0])})";
            staticInit = $"static const union {{ u4 u[4]; __m128i v; }} {kName} = {{{{ 0x{u[0]:x}u, 0x{u[1]:x}u, 0x{u[2]:x}u, 0x{u[3]:x}u }}}};";
        } else {
            ulong d0 = (ulong)u[0] | ((ulong)u[1] << 32), d1 = (ulong)u[2] | ((ulong)u[3] << 32);
            if (allZero) {
                floatExpr = "_mm_setzero_pd()";
                intExpr = "_mm_setzero_pd()";
                staticInit = $"static const __m128d {kName} = {{ 0.0, 0.0 }};";
            } else {
                string? s0 = formatExactDouble(d0), s1 = formatExactDouble(d1);
                if (s0 is not null && s1 is not null) {
                    floatExpr = d0 == d1 ? $"_mm_set1_pd({s0})" : $"_mm_set_pd({s1}, {s0})";
                    staticInit = $"static const __m128d {kName} = {{ {s0}, {s1} }};";
                } else {
                    staticInit = $"static const union {{ u4 u[4]; __m128d v; }} {kName} = {{{{ 0x{u[0]:x}u, 0x{u[1]:x}u, 0x{u[2]:x}u, 0x{u[3]:x}u }}}};";
                }
                string iCore = allEq
                    ? $"_mm_set1_epi32({fmtInt32Lit(u[0])})"
                    : $"_mm_set_epi32({fmtInt32Lit(u[3])}, {fmtInt32Lit(u[2])}, {fmtInt32Lit(u[1])}, {fmtInt32Lit(u[0])})";
                intExpr = $"_mm_castsi128_pd({iCore})";
            }
        }
        return (floatExpr, intExpr, staticInit, allZero, u);
    }

    static List<VecConstInfo> vecConstantsOf(Src s) {
        var list = new List<VecConstInfo>();
        rcpe.Image im;
        try { im = rcpe.image(); } catch { return list; }

        foreach (string h in s.head) {
            var m = RX_EXT_VEC_DAT.Match(h.Trim());
            if (!m.Success) continue;
            bool isConst = m.Groups[1].Success;
            string vty = m.Groups[2].Value, name = m.Groups[3].Value;
            if (!long.TryParse(m.Groups[4].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long va)) continue;
            if (s.body.Any(l => l.Contains("&" + name)) || !s.body.Any(l => hasWord(l, name))) continue;
            if (buildConstForms(im, va, vty, $"K_{name}") is not { } cf) continue;
            list.Add(new VecConstInfo(name, vty, isConst, va, cf.u, cf.floatExpr, cf.intExpr, cf.staticInit, cf.allZero));
        }
        return list;
    }

    static void addFamily3Constants(Src s, Lst<(string, string, Alt)> M) {
        var cs = vecConstantsOf(s);
        if (cs.Count > 1) {
            M.Add(("vec_const", $"all {cs.Count} vec DAT -> float/int intrinsic", q => applyVecConsts(q, cs, mode: "best")));
            if (cs.Any(c => c.floatExpr is not null && c.floatExpr != c.intExpr))
                M.Add(("vec_const", $"all {cs.Count} vec DAT -> int-cast intrinsic", q => applyVecConsts(q, cs, mode: "int")));
            M.Add(("vec_const", $"all {cs.Count} vec DAT -> static const init", q => applyVecConsts(q, cs, mode: "static")));
            if (cs.Any(c => !c.isConst))
                M.Add(("vec_const", $"all {cs.Count} vec DAT -> extern const", q => applyVecConsts(q, cs, mode: "const")));
        }

        foreach (var c in cs) {
            var one = new List<VecConstInfo> { c };
            if (c.floatExpr is not null)
                M.Add(("vec_const", $"{c.name} -> {shortLabel(c.floatExpr, 34)}", q => applyVecConsts(q, one, mode: "float")));
            if (c.floatExpr != c.intExpr)
                M.Add(("vec_const", $"{c.name} -> {shortLabel(c.intExpr, 34)}", q => applyVecConsts(q, one, mode: "int")));
            M.Add(("vec_const", $"{c.name} -> static const init", q => applyVecConsts(q, one, mode: "static")));
            if (!c.isConst)
                M.Add(("vec_const", $"{c.name} -> extern const", q => applyVecConsts(q, one, mode: "const")));

            var rx = new Regex($@"\b{c.name}\b");
            int uses = s.body.Sum(l => rx.Matches(l).Count);
            if (uses > 1) {
                string bestExpr = c.floatExpr ?? c.intExpr;
                for (int k = 0; k < Math.Min(uses, 6); k++) {
                    int useIdx = k;
                    string dName = c.name;
                    M.Add(("vec_const", $"{dName}[use {useIdx + 1}/{uses}] -> {shortLabel(bestExpr, 26)}", q => replaceOneVecConstUse(q, dName, bestExpr, useIdx)));
                }
            }
        }

        // Also handle dereferenced `.rdata` constants: `*(__m128[id]*)&DAT_<hex>` or `*(__m128[id]*)((s8)&DAT_<hex> + Ki64)`
        rcpe.Image im;
        try { im = rcpe.image(); } catch { return; }
        var seenDeref = new HashSet<string>();
        foreach (string l in s.body) {
            if (l.StartsWith("*(__m128") && l.Contains(" = ")) continue; // don't replace LHS store target
            foreach (Match m in RX_DEREF_DAT_VEC.Matches(l)) {
                string full = m.Value;
                if (!seenDeref.Add(full)) continue;
                string vty = m.Groups[1].Value;
                string hex = m.Groups[3].Success ? m.Groups[3].Value : m.Groups[5].Success ? m.Groups[5].Value : m.Groups[8].Value;
                long off = m.Groups[6].Success ? long.Parse(m.Groups[6].Value) : 0L;
                if (!long.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long baseVa)) continue;
                long va = baseVa + off;
                if (buildConstForms(im, va, vty, $"K_D_{va:x}") is not { } cf) continue;
                string expr = cf.floatExpr ?? cf.intExpr;
                string fullSnap = full, exprSnap = expr;
                M.Add(("vec_const", $"deref {shortLabel(fullSnap, 26)} -> {shortLabel(exprSnap, 26)}", q => {
                    var o = q.copy();
                    bool any = false;
                    for (int i = 0; i < o.body.Count; i++) {
                        if (o.body[i].Contains(fullSnap)) {
                            o.body[i] = o.body[i].Replace(fullSnap, exprSnap);
                            any = true;
                        }
                    }
                    return any ? o : null;
                }));
            }
        }
    }

    static Src? applyVecConsts(Src s, List<VecConstInfo> cs, string mode) {
        var o = s.copy();
        o.head = o.head.Copy();
        bool any = false;
        foreach (var c in cs) {
            if (mode == "const") {
                if (c.isConst) continue;
                int hi = o.head.ToList().FindIndex(h => h.Trim() == $"extern \"C\" {c.vty} {c.name};");
                if (hi < 0) continue;
                o.head[hi] = $"extern \"C\" const {c.vty} {c.name};";
                any = true;
                continue;
            }
            if (mode == "static") {
                int hi = o.head.ToList().FindIndex(h => RX_EXT_VEC_DAT.Match(h.Trim()) is { Success: true } m && m.Groups[3].Value == c.name);
                if (hi < 0) continue;
                o.head[hi] = c.staticInit;
                string rep = c.staticInit.Contains("union {") ? $"K_{c.name}.v" : $"K_{c.name}";
                for (int i = 0; i < o.body.Count; i++) {
                    if (hasWord(o.body[i], c.name)) {
                        o.body[i] = replaceWord(o.body[i], c.name, rep);
                        any = true;
                    }
                }
                continue;
            }
            string? expr = mode switch { "float" => c.floatExpr, "int" => c.intExpr, _ => c.floatExpr ?? c.intExpr };
            if (expr is null) continue;
            bool replacedAny = false;
            for (int i = 0; i < o.body.Count; i++) {
                if (hasWord(o.body[i], c.name)) {
                    o.body[i] = replaceWord(o.body[i], c.name, expr);
                    replacedAny = true;
                }
            }
            if (replacedAny) {
                any = true;
                int hi = o.head.ToList().FindIndex(h => RX_EXT_VEC_DAT.Match(h.Trim()) is { Success: true } m && m.Groups[3].Value == c.name);
                if (hi >= 0) o.head.RemoveAt(hi);
            }
        }
        return any ? o : null;
    }

    static Src? replaceOneVecConstUse(Src s, string name, string expr, int targetIdx) {
        var o = s.copy();
        var rx = new Regex($@"\b{name}\b");
        int seen = 0;
        bool done = false;
        for (int i = 0; i < o.body.Count && !done; i++) {
            if (!rx.IsMatch(o.body[i])) continue;
            o.body[i] = rx.Replace(o.body[i], m => seen++ == targetIdx ? (done = true, expr).Item2 : m.Value);
        }
        return done ? o : null;
    }

    // -------------------------------------------------------------------------
    // Family 3b: Broadcast & zero idioms
    // [MscIsVectorZero 100caad0 / LowerIntrin]
    // -------------------------------------------------------------------------

    static readonly Regex RX_SET_PS1 = new(@"\b_mm_set(?:_ps1|1_ps)\(", RegexOptions.Compiled);
    static readonly Regex RX_SHUF_BCAST = new(@"\b_mm_shuffle_ps\(_mm_set_ss\(", RegexOptions.Compiled);
    static readonly Regex RX_SETZERO_PS = new(@"\b_mm_setzero_ps\(\)", RegexOptions.Compiled);
    static readonly Regex RX_SETZERO_SI = new(@"\b_mm_setzero_si128\(\)", RegexOptions.Compiled);

    static void addFamily3Broadcast(Src s, Lst<(string, string, Alt)> M) {
        var decls = localDecls(s);
        var set1Lines = s.body.Where(l => RX_SET_PS1.IsMatch(l)).Distinct().ToList();
        if (set1Lines.Count > 0) {
            M.Add(("vec_bcast", $"all _mm_set_ps1 ({set1Lines.Count}) -> _mm_shuffle_ps(_mm_set_ss)", q => rewriteSetPs1ToShuffle(q, null)));
            foreach (string ln in set1Lines.Take(8)) {
                string snap = ln;
                M.Add(("vec_bcast", $"_mm_set_ps1 -> shuffle(set_ss) : {shortLabel(snap, 26)}", q => rewriteSetPs1ToShuffle(q, snap)));
                if (canRewriteSetPs1ToLoad1(snap, decls))
                    M.Add(("vec_bcast", $"_mm_set_ps1 -> _mm_load1_ps : {shortLabel(snap, 26)}", q => rewriteSetPs1ToLoad1(q, snap)));
            }
        }

        var shufLines = s.body.Where(l => RX_SHUF_BCAST.IsMatch(l)).Distinct().ToList();
        if (shufLines.Count > 0) {
            M.Add(("vec_bcast", $"all shuffle(set_ss,0) ({shufLines.Count}) -> _mm_set_ps1", q => rewriteShuffleBcastToSet1(q, null)));
        }

        var zpsLines = s.body.Where(l => RX_SETZERO_PS.IsMatch(l)).Distinct().ToList();
        if (zpsLines.Count > 0) {
            M.Add(("vec_bcast", $"all _mm_setzero_ps ({zpsLines.Count}) -> _mm_set1_ps(0.0f)", q => rewriteRegexAll(q, RX_SETZERO_PS, "_mm_set1_ps(0.0f)", null)));
            if (zpsLines.Count > 1) {
                foreach (string ln in zpsLines.Take(6)) {
                    string snap = ln;
                    M.Add(("vec_bcast", $"_mm_setzero_ps -> _mm_set1_ps(0.0f) : {shortLabel(snap, 24)}", q => rewriteRegexAll(q, RX_SETZERO_PS, "_mm_set1_ps(0.0f)", snap)));
                }
            }
        }

        var zsiLines = s.body.Where(l => RX_SETZERO_SI.IsMatch(l)).Distinct().ToList();
        if (zsiLines.Count > 0) {
            M.Add(("vec_bcast", $"all _mm_setzero_si128 ({zsiLines.Count}) -> _mm_set1_epi32(0)", q => rewriteRegexAll(q, RX_SETZERO_SI, "_mm_set1_epi32(0)", null)));
        }
    }

    static Src? rewriteSetPs1ToShuffle(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            string cur = l;
            for (int guard = 0; guard < 12; guard++) {
                var m = RX_SET_PS1.Match(cur);
                if (!m.Success) break;
                int open = m.Index + m.Length - 1, cl = closeDelim(cur, open);
                if (cl < 0) break;
                string arg = cur[(open + 1)..cl].Trim();
                if (RX_CALL_NON_MM.IsMatch(arg)) break;
                string rep = $"_mm_shuffle_ps(_mm_set_ss({arg}), _mm_set_ss({arg}), 0)";
                cur = cur[..m.Index] + rep + cur[(cl + 1)..];
                any = true;
            }
            o.body[i] = cur;
            if (onlyLine is not null && cur != l) break;
        }
        return any ? o : null;
    }

    static bool canRewriteSetPs1ToLoad1(string l, Dictionary<string, (string type, bool isArr, int declIdx)> decls) {
        var m = RX_SET_PS1.Match(l);
        if (!m.Success) return false;
        int open = m.Index + m.Length - 1, cl = closeDelim(l, open);
        if (cl < 0) return false;
        string arg = l[(open + 1)..cl].Trim();
        if (arg.StartsWith("*(f4*)") && operandEnd(arg, 6) == arg.Length) return true;
        return decls.TryGetValue(arg, out var d) && !d.isArr && d.type == "f4";
    }

    static Src? rewriteSetPs1ToLoad1(Src s, string onlyLine) {
        var decls = localDecls(s);
        int idx = s.body.ToList().IndexOf(onlyLine);
        if (idx < 0) return null;
        string l = s.body[idx];
        var m = RX_SET_PS1.Match(l);
        if (!m.Success) return null;
        int open = m.Index + m.Length - 1, cl = closeDelim(l, open);
        if (cl < 0) return null;
        string arg = l[(open + 1)..cl].Trim();
        string? ptr = null;
        if (arg.StartsWith("*(f4*)") && operandEnd(arg, 6) == arg.Length) ptr = $"(const float*)({arg[6..]})";
        else if (decls.TryGetValue(arg, out var d) && !d.isArr && d.type == "f4") ptr = $"&{arg}";
        if (ptr is null) return null;
        var o = s.copy();
        o.body[idx] = l[..m.Index] + $"_mm_load1_ps({ptr})" + l[(cl + 1)..];
        return o;
    }

    static Src? rewriteShuffleBcastToSet1(Src s, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            string l = o.body[i];
            if (onlyLine is not null && l != onlyLine) continue;
            string cur = l;
            for (int guard = 0; guard < 12; guard++) {
                var m = RX_SHUF_BCAST.Match(cur);
                if (!m.Success) break;
                int open = cur.IndexOf('(', m.Index), cl = closeDelim(cur, open);
                if (cl < 0) break;
                var args = splitArgs(cur, open, cl);
                if (args.Count != 3) break;
                string a0 = cur[args[0].from..args[0].to].Trim();
                string a1 = cur[args[1].from..args[1].to].Trim();
                string a2 = cur[args[2].from..args[2].to].Trim();
                if (a0 != a1 || !(a2 is "0" or "(unsigned int)0")) break;
                int sOpen = a0.IndexOf('('), sCl = closeDelim(a0, sOpen);
                if (sOpen < 0 || sCl != a0.Length - 1) break;
                string inner = a0[(sOpen + 1)..sCl].Trim();
                cur = cur[..m.Index] + $"_mm_set_ps1({inner})" + cur[(cl + 1)..];
                any = true;
            }
            o.body[i] = cur;
        }
        return any ? o : null;
    }

    static Src? rewriteRegexAll(Src s, Regex rx, string rep, string? onlyLine) {
        var o = s.copy();
        bool any = false;
        for (int i = 0; i < o.body.Count; i++) {
            if (onlyLine is not null && o.body[i] != onlyLine) continue;
            if (!rx.IsMatch(o.body[i])) continue;
            o.body[i] = rx.Replace(o.body[i], rep);
            any = true;
            if (onlyLine is not null) break;
        }
        return any ? o : null;
    }

    // =========================================================================
    // FAMILY 4: Vector arguments by reference in expanded/outlined helpers
    // [ActualsToFormals 10060930, ExamineInlinee 100bb180,
    //  RdrAssign 100a6be0, GoptCanCopyValue 1010f280, NColPrioritizeCandidates 10184d70]
    // =========================================================================

    static void addFamily4ByRefHelpers(Src s, Lst<(string, string, Alt)> M) {
        var decls = localDecls(s);
        var formals = s.formals();
        var headTypes = new HashSet<string>();
        foreach (string h in s.head) {
            var sm = RX_STRUCT_DEF.Match(h.Trim()); if (sm.Success) headTypes.Add(sm.Groups[1].Value);
            var um = RX_UNION_DEF.Match(h.Trim()); if (um.Success) headTypes.Add(um.Groups[1].Value);
        }

        string? typeOf(string id) {
            if (decls.TryGetValue(id, out var d)) return d.isArr ? null : (isVecType(d.type) || headTypes.Contains(d.type) || isScalarHelperType(d.type) ? d.type : null);
            if (formals.TryGet(id, out string? ft) && ft is not null && (isVecType(ft) || isScalarHelperType(ft))) return ft;
            return null;
        }

        // 4a. Single vector statement outlined into aggregate-ref (`const V16_&` / `V16_&`) or value-return helper
        //     Restricted to statements with memory `*(__m128*)` operands where ActualsToFormals 10060930
        //     + ExamineInlinee 100bb180 + RdrAssign 100a6be0 actually diverge from inline code.
        int singleAdded = 0;
        var seenLines = new HashSet<string>();
        for (int i = 0; i < s.body.Count && singleAdded < 10; i++) {
            string l = s.body[i];
            if (!isStraight(l) || !l.Contains("_mm_") || RX_CALL_NON_MM.IsMatch(l) || !seenLines.Add(l)) continue;
            bool isVecStore = trySplitVecStore(l, out string stTy, out _, out string stRhs);
            var sm = RX_SET_VAR.Match(l);
            bool isVecAssign = !isVecStore && sm.Success && decls.TryGetValue(sm.Groups[1].Value, out var d) && !d.isArr && isVecType(d.type);
            if (!isVecStore && !isVecAssign) continue;

            string rhs = isVecStore ? stRhs : sm.Groups[2].Value;
            var loads = extractVecLoads(rhs);
            bool hasRepLoad = loads.GroupBy(x => x.full).Any(g => g.Count() >= 2);
            if (!isVecStore && loads.Count == 0) continue;

            string snap = l;
            if (isVecStore || loads.Count > 0) {
                if (outlineSingleVecAggRef(s, snap, typeOf, returnAgg: false) is not null) {
                    M.Add(("vec_ref", $"helper(V16& out, const V16&) : {shortLabel(snap, 26)}", q => outlineSingleVecAggRef(q, snap, typeOf, returnAgg: false)));
                    singleAdded++;
                }
                if (outlineSingleVecAggRef(s, snap, typeOf, returnAgg: true) is not null) {
                    M.Add(("vec_ref", $"helper(const V16& -> V16) : {shortLabel(snap, 26)}", q => outlineSingleVecAggRef(q, snap, typeOf, returnAgg: true)));
                }
            }
            if (hasRepLoad && outlineSingleVecStmt(s, snap, typeOf, passLoadsByVal: true) is not null) {
                M.Add(("vec_ref", $"helper(load by val) : {shortLabel(snap, 28)}", q => outlineSingleVecStmt(q, snap, typeOf, passLoadsByVal: true)));
            }
        }

        // 4b. Contiguous 2..10-line straight vector stretch outlined into `static __forceinline void rc_vbK(...)`
        //     including stretches with memory stores where ExamineInlinee 100bb180 (`InstrKills`) diverges between
        //     `const __m128&` (re-reads through reference) vs `__m128` by value (ActualsToFormals allocates a copy!).
        var stretches = findVecStretches(s, decls);
        foreach (var st in stretches.Take(8)) {
            string firstSnap = s.body[st.start], lastSnap = s.body[st.end - 1];
            int len = st.end - st.start;
            if (outlineVecStretch(s, firstSnap, lastSnap, len, typeOf, loadsByVal: false) is not null) {
                M.Add(("vec_ref", $"helper block ({len}L, ref) : {shortLabel(firstSnap, 26)}", q => outlineVecStretch(q, firstSnap, lastSnap, len, typeOf, loadsByVal: false)));
            }
            if (outlineVecStretch(s, firstSnap, lastSnap, len, typeOf, loadsByVal: true) is not null) {
                M.Add(("vec_ref", $"helper block ({len}L, val-loads) : {shortLabel(firstSnap, 24)}", q => outlineVecStretch(q, firstSnap, lastSnap, len, typeOf, loadsByVal: true)));
            }
        }
    }

    static bool isScalarHelperType(string t) =>
        t is "s1" or "u1" or "s2" or "u2" or "s4" or "u4" or "s8" or "u8" or "f4" or "f8" or "P" or "PR" or "PC" or "PCR";

    static List<(string full, string vty)> extractVecLoads(string expr) {
        var res = new List<(string, string)>();
        int from = 0;
        while (from < expr.Length) {
            var m = RX_DEREF_VEC.Match(expr, from);
            if (!m.Success) break;
            int end = operandEnd(expr, m.Index + m.Length);
            if (end < 0) { from = m.Index + m.Length; continue; }
            res.Add((expr[m.Index..end], m.Groups[1].Value));
            from = end;
        }
        return res;
    }

    static bool allIdentsKnown(string expr, Func<string, string?> typeOf, HashSet<string> globals, out List<string> vars) {
        vars = new List<string>();
        var seen = new HashSet<string>();
        foreach (Match m in RX_IDENT.Matches(expr)) {
            string id = m.Groups[1].Value;
            if (id.StartsWith("_mm_") || id is "s1" or "u1" or "s2" or "u2" or "s4" or "u4" or "s8" or "u8" or "f4" or "f8" or "P" or "PR" or "PC" or "PCR"
                or "unsigned" or "signed" or "int" or "float" or "double" or "const" or "char" or "short" or "long" or "void"
                or "__m128" or "__m128i" or "__m128d" or "cv" or "bc" or "np4")
                continue;
            if (globals.Contains(id)) continue;
            if (m.Index > 0 && expr[m.Index - 1] == '.') continue;
            if (m.Index > 1 && expr[m.Index - 2] == '-' && expr[m.Index - 1] == '>') continue;
            if (Regex.IsMatch(id, @"^[av]\d+$")) {
                if (typeOf(id) is null) return false;
                if (seen.Add(id)) vars.Add(id);
            } else if (id.StartsWith("DAT_") || id.StartsWith("K_")) {
                continue;
            } else {
                return false;
            }
        }
        return true;
    }

    static HashSet<string> globalNames(Src s) {
        var G = new HashSet<string>();
        foreach (string h in s.head)
            foreach (Match m in Regex.Matches(h, @"\b(DAT_[0-9a-fA-F]+|K_DAT_[0-9a-fA-F]+)\b"))
                G.Add(m.Groups[1].Value);
        return G;
    }

    static string aggTypeFor(string vty) => vty switch { "__m128i" => "V16I_", "__m128d" => "V16D_", _ => "V16_" };
    static string aggDefFor(string vty) => $"struct __declspec(align(16)) {aggTypeFor(vty)} {{ {vty} o; }};";

    /// <summary>Outline a vector statement using `struct V16_ { __m128 o; }` passed by reference (`const V16_&` / `V16_&`)
    /// or returned by value (`V16_`), matching Havok/C++ vector class methods in ActualsToFormals 10060930 + RdrAssign 100a6be0.</summary>
    static Src? outlineSingleVecAggRef(Src s, string targetLine, Func<string, string?> typeOf, bool returnAgg) {
        int idx = s.body.ToList().IndexOf(targetLine);
        if (idx < 0) return null;
        var globals = globalNames(s);

        bool isStore = trySplitVecStore(targetLine, out string stTy, out string stPtr, out string rhs);
        string outTy;
        string? outVar = null;
        if (isStore) {
            outTy = stTy;
        } else {
            var sm = RX_SET_VAR.Match(targetLine);
            if (!sm.Success) return null;
            outVar = sm.Groups[1].Value;
            if (typeOf(outVar) is not { } vt || !isVecType(vt)) return null;
            outTy = vt;
            rhs = sm.Groups[2].Value;
        }

        var neededAggs = new HashSet<string> { outTy };
        var pDecls = new List<string>();
        var pActuals = new List<string>();
        string bodyRhs = rhs;
        int pIdx = 0;

        var loads = extractVecLoads(rhs).Distinct().OrderByDescending(x => x.full.Length).ToList();
        foreach (var (full, vty) in loads) {
            if (!bodyRhs.Contains(full)) continue;
            string pName = $"p{pIdx++}";
            string at = aggTypeFor(vty);
            neededAggs.Add(vty);
            string ptr = full[($"*({vty}*)").Length..];
            pDecls.Add($"const {at}& {pName}");
            pActuals.Add($"*(const {at}*){ptr}");
            bodyRhs = replaceExprBoundary(bodyRhs, full, $"{pName}.o");
        }

        if (!allIdentsKnown(bodyRhs, typeOf, globals, out var vars)) return null;
        bool anyAggRef = pDecls.Count > 0 || !returnAgg;
        foreach (string v in vars) {
            string t = typeOf(v)!;
            string pName = $"p{pIdx++}";
            if (isVecType(t)) {
                string at = aggTypeFor(t);
                neededAggs.Add(t);
                pDecls.Add($"const {at}& {pName}");
                pActuals.Add($"*(const {at}*)&{v}");
                bodyRhs = replaceWord(bodyRhs, v, $"{pName}.o");
                anyAggRef = true;
            } else if (t.StartsWith("U_v")) {
                pDecls.Add($"const {t}& {pName}");
                pActuals.Add(v);
                bodyRhs = replaceWord(bodyRhs, v, pName);
                anyAggRef = true;
            } else {
                pDecls.Add($"{t} {pName}");
                pActuals.Add(v);
                bodyRhs = replaceWord(bodyRhs, v, pName);
            }
        }
        if (!anyAggRef) return null;

        var o = s.copy();
        foreach (string vt in neededAggs.Order()) insertTypeDefInHead(o, aggDefFor(vt));
        string outAgg = aggTypeFor(outTy);
        string fnName = freshVar(o, "rc_vr");
        string fnDef, callStmt;
        if (returnAgg) {
            fnDef = $"static __forceinline {outAgg} {fnName}({string.Join(", ", pDecls)}) {{ {outAgg} r; r.o = {bodyRhs}; return r; }}";
            callStmt = isStore
                ? $"*({outAgg}*){stPtr} = {fnName}({string.Join(", ", pActuals)});"
                : $"{outVar} = {fnName}({string.Join(", ", pActuals)}).o;";
        } else {
            pDecls.Insert(0, $"{outAgg}& dst");
            pActuals.Insert(0, isStore ? $"*({outAgg}*){stPtr}" : $"*({outAgg}*)&{outVar}");
            fnDef = $"static __forceinline void {fnName}({string.Join(", ", pDecls)}) {{ dst.o = {bodyRhs}; }}";
            callStmt = $"{fnName}({string.Join(", ", pActuals)});";
        }
        insertHeadBeforeFn(o, fnDef);
        o.body[idx] = callStmt;
        return o;
    }

    static Src? outlineSingleVecStmt(Src s, string targetLine, Func<string, string?> typeOf, bool passLoadsByVal) {
        int idx = s.body.ToList().IndexOf(targetLine);
        if (idx < 0) return null;
        var globals = globalNames(s);

        bool isStore = trySplitVecStore(targetLine, out string stTy, out string stPtr, out string rhs);
        string outTy, outActual;
        if (isStore) {
            outTy = stTy;
            outActual = $"*({stTy}*){stPtr}";
        } else {
            var sm = RX_SET_VAR.Match(targetLine);
            if (!sm.Success) return null;
            string outVar = sm.Groups[1].Value;
            if (typeOf(outVar) is not { } vt || !isVecType(vt)) return null;
            outTy = vt;
            outActual = outVar;
            rhs = sm.Groups[2].Value;
        }

        var pDecls = new List<string>();
        var pActuals = new List<string>();
        string bodyRhs = rhs;
        int pIdx = 0;

        var loads = extractVecLoads(rhs).Distinct().OrderByDescending(x => x.full.Length).ToList();
        foreach (var (full, vty) in loads) {
            if (!bodyRhs.Contains(full)) continue;
            string pName = $"p{pIdx++}";
            pDecls.Add(passLoadsByVal ? $"{vty} {pName}" : $"const {vty}& {pName}");
            pActuals.Add(full);
            bodyRhs = replaceExprBoundary(bodyRhs, full, pName);
        }

        if (!allIdentsKnown(bodyRhs, typeOf, globals, out var vars)) return null;
        foreach (string v in vars) {
            string t = typeOf(v)!;
            string pName = $"p{pIdx++}";
            pDecls.Add(isVecType(t) || t.StartsWith("U_v") ? $"const {t}& {pName}" : $"{t} {pName}");
            pActuals.Add(v);
            bodyRhs = replaceWord(bodyRhs, v, pName);
        }

        var o = s.copy();
        string fnName = freshVar(o, "rc_vh");
        string fnDef = $"static __forceinline {outTy} {fnName}({string.Join(", ", pDecls)}) {{ return {bodyRhs}; }}";
        insertHeadBeforeFn(o, fnDef);
        o.body[idx] = $"{outActual} = {fnName}({string.Join(", ", pActuals)});";
        return o;
    }

    static bool isVecLine(string l, Dictionary<string, (string type, bool isArr, int declIdx)> decls) {
        if (!isStraight(l) || RX_CALL_NON_MM.IsMatch(l)) return false;
        if (l.Contains("_mm_") || l.Contains("__m128")) return true;
        var sm = RX_SET_VAR.Match(l);
        if (sm.Success && decls.TryGetValue(sm.Groups[1].Value, out var d) && isVecType(d.type)) return true;
        return false;
    }

    static List<(int start, int end)> findVecStretches(Src s, Dictionary<string, (string type, bool isArr, int declIdx)> decls) {
        var R = new List<(int, int)>();
        for (int i = 0; i < s.body.Count;) {
            if (!isVecLine(s.body[i], decls)) { i++; continue; }
            int j = i;
            while (j < s.body.Count && isVecLine(s.body[j], decls)) j++;
            int len = j - i;
            if (len >= 2) {
                if (len <= 10) R.Add((i, j));
                else {
                    for (int k = i; k + 2 <= j && R.Count < 8; k += 4)
                        R.Add((k, Math.Min(k + 6, j)));
                }
            }
            i = j;
        }
        return R;
    }

    static Src? outlineVecStretch(Src s, string firstLine, string lastLine, int expectedLen, Func<string, string?> typeOf, bool loadsByVal) {
        int start = -1;
        for (int i = 0; i + expectedLen <= s.body.Count; i++) {
            if (s.body[i] == firstLine && s.body[i + expectedLen - 1] == lastLine) { start = i; break; }
        }
        if (start < 0) return null;
        int end = start + expectedLen;
        var slice = s.body.Skip(start).Take(expectedLen).ToList();
        var globals = globalNames(s);
        var decls = localDecls(s);

        // Collect `*(__m128*)` loads and store targets in the slice.
        // Any load whose pointer variables are never modified inside the slice AND is NOT also a store target
        // can be passed as `const __m128&` (ExamineInlinee keeps pointer deref -> re-reads after stores)
        // vs `__m128` by value (ExamineInlinee sees InstrKills on intervening store -> ActualsToFormals copies once!).
        var sliceLoads = new Dictionary<string, (string vty, int count)>();
        var sliceStoreTargets = new HashSet<string>();
        var sliceWrittenVars = new HashSet<string>();
        foreach (string l in slice) {
            if (lhsVar(l) is { } w) sliceWrittenVars.Add(w);
            string rhs = l;
            if (trySplitVecStore(l, out string stTy, out string stPtr, out string r)) {
                sliceStoreTargets.Add($"*({stTy}*){stPtr}");
                rhs = r;
            }
            foreach (var (full, vty) in extractVecLoads(rhs)) {
                if (!sliceLoads.TryGetValue(full, out var e)) sliceLoads[full] = (vty, 1);
                else sliceLoads[full] = (vty, e.count + 1);
            }
        }
        bool sliceHasMemStore = slice.Any(l => l.StartsWith("*") || l.Contains("_mm_store"));
        var refLoadParams = new List<(string full, string vty, string pName)>();
        int pIdx = 0;
        foreach (var (full, (vty, cnt)) in sliceLoads.OrderByDescending(kv => kv.Value.count)) {
            if (sliceStoreTargets.Contains(full)) continue;
            // Must be used >= 2 times, OR used alongside a memory store (where by-val vs by-ref diverges in ExamineInlinee!)
            if (cnt < 2 && !sliceHasMemStore) continue;
            // Pointer base variables must not be modified inside slice
            var pDeps = RX_IDENT.Matches(full).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a"));
            if (pDeps.Any(d => sliceWrittenVars.Contains(d))) continue;
            if (refLoadParams.Count >= 6) break;
            refLoadParams.Add((full, vty, $"p{pIdx++}"));
        }
        // Only emit the `loadsByVal` variant if there actually IS a load parameter to contrast!
        if (loadsByVal && refLoadParams.Count == 0) return null;

        // Also pass unique `*(__m128*)dst` store targets as `__m128&` output reference params when pointer base is unmodified
        var refStoreParams = new List<(string full, string vty, string pName)>();
        if (!loadsByVal) {
            foreach (string stFull in sliceStoreTargets) {
                var pDeps = RX_IDENT.Matches(stFull).Select(m => m.Groups[1].Value).Where(id => id.StartsWith("v") || id.StartsWith("a"));
                if (pDeps.Any(d => sliceWrittenVars.Contains(d))) continue;
                string vty = RX_DEREF_VEC.Match(stFull).Groups[1].Value;
                if (refStoreParams.Count >= 4) break;
                refStoreParams.Add((stFull, vty, $"dst{refStoreParams.Count}"));
            }
        }

        var transformed = slice.Select(l => {
            string x = l;
            foreach (var (full, _, pName) in refLoadParams) x = replaceExprBoundary(x, full, pName);
            foreach (var (full, _, pName) in refStoreParams) x = replaceExprBoundary(x, full, pName);
            return x;
        }).ToList();

        var allVars = new List<string>();
        var allVarSet = new HashSet<string>();
        foreach (string l in transformed) {
            if (!allIdentsKnown(l, typeOf, globals, out var vs)) return null;
            foreach (string v in vs) if (allVarSet.Add(v)) allVars.Add(v);
        }

        var outsideLines = Enumerable.Range(0, s.body.Count).Where(i => i < start || i >= end).Select(i => s.body[i]).ToList();
        var internalLocals = new List<(string v, string ty)>();
        var pDecls = new List<string>();
        var pActuals = new List<string>();
        foreach (var (full, vty, pName) in refLoadParams) {
            pDecls.Add(loadsByVal ? $"{vty} {pName}" : $"const {vty}& {pName}");
            pActuals.Add(full);
        }
        foreach (var (full, vty, pName) in refStoreParams) {
            pDecls.Add($"{vty}& {pName}");
            pActuals.Add(full);
        }

        var rename = new Dictionary<string, string>();
        bool hasRefParam = refLoadParams.Count > 0 || refStoreParams.Count > 0;
        foreach (string v in allVars) {
            string ty = typeOf(v)!;
            bool usedOutside = outsideLines.Any(l => hasWord(l, v));
            bool isDefInSlice = transformed.Any(l => lhsVar(l) == v);
            bool isAddrInSlice = transformed.Any(l => Regex.IsMatch(l, $@"&{v}\b"));
            bool readBeforeDef = false;
            foreach (string l in transformed) {
                if (lhsVar(l) == v) {
                    int eq = l.IndexOf(" = ");
                    if (eq > 0 && hasWord(l[(eq + 3)..], v)) readBeforeDef = true;
                    break;
                }
                if (hasWord(l, v)) { readBeforeDef = true; break; }
            }

            if (!usedOutside && isDefInSlice && !readBeforeDef && !isAddrInSlice && decls.ContainsKey(v) && isVecType(ty)) {
                internalLocals.Add((v, ty));
                continue;
            }
            string pName = $"p{pIdx++}";
            rename[v] = pName;
            pActuals.Add(v);
            if (isDefInSlice || isAddrInSlice) {
                pDecls.Add($"{ty}& {pName}");
                hasRefParam = true;
            } else if (isVecType(ty) || ty.StartsWith("U_v")) {
                pDecls.Add($"const {ty}& {pName}");
                hasRefParam = true;
            } else {
                pDecls.Add($"{ty} {pName}");
            }
        }
        if (!hasRefParam || pDecls.Count > 12) return null;

        var fnBody = new List<string>();
        foreach (var (v, ty) in internalLocals) fnBody.Add($"{ty} {v};");
        foreach (string l in transformed) {
            string nl = l;
            foreach (var (v, pName) in rename) nl = replaceWord(nl, v, pName);
            fnBody.Add(nl);
        }

        var o = s.copy();
        string fnName = freshVar(o, "rc_vb");
        string fnDef = $"static __forceinline void {fnName}({string.Join(", ", pDecls)}) {{ {string.Join(" ", fnBody)} }}";
        insertHeadBeforeFn(o, fnDef);
        o.body[start] = $"{fnName}({string.Join(", ", pActuals)});";
        for (int k = expectedLen - 1; k >= 1; k--) o.body.RemoveAt(start + k);
        var drop = internalLocals.Select(x => x.v).ToHashSet();
        o.decl = new Lst<string>(o.decl.Where(d => !(RX_DECL_SIMPLE.Match(d.Trim()) is { Success: true } dm && drop.Contains(dm.Groups[2].Value))));
        return o;
    }
}
