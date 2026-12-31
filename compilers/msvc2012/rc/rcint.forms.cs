using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>Whole-number (integer &amp; address arithmetic) source-form alternatives for MSVC 2012 x64 (c2.dll).
/// Toggle off with RC_INTFORMS=0. Returns (kind, name, step) tuples ready for rcalt.alternatives.
///
/// Ranked over big9all.txt (399 ok functions, tx_z8, build c578 placekinds):
///   ADDR 127/399 (31.8%), ARITH 125/399 (31.3%), CMP+COND 105/399 (26.3%),
///   WIDTH_SIGN 88/399 (22.1%), MEM_INT 130/399 (32.6%).
///
/// Seven proven, 100% semantically bit-identical whole-number form kinds (all reach &gt;= 50/400 fns;
/// weak or &lt;5-fn v1 kinds pruned after big9all real-cl screening):
///
///   1. Address arithmetic &amp; scaling
///      [AddrModes 10062620, BuildAddr 10062950, LoptGenAddressModeExpression 1019fbe0,
///       LoptFoldIntoAddressMode 101a07c0, RdrOpIndex 10176030, Vectorize_Finish 1009b380,
///       OptConstFold 100aabd0]
///      - int_addr_fold  : inline `v = (P)((s8)b + K);` into uses (folds into `[b+K]`), or hoist
///                         repeated `((s8)b + K)` into a named `P` local (emits shared `lea`)
///      - int_addr_group : regroup `((s8)b + (s8)idx * S + K)` via base+K pointer `P q = (P)((s8)b + K);`,
///                         collapse/split factored stride (`3*8` &lt;-&gt; `24`), hoist repeated scaled element
///                         pointer `(s8)b + (s8)idx * S`, and flip raw byte offset &lt;-&gt; typed `((T*)b)[idx]`
///                         (emits `RdrOpIndex 10176030` 0x1f-marked constant preserved until `Vectorize_Finish 1009b380`)
///      - int_scale      : power-of-2 integer multiply &lt;-&gt; left shift (`* 2/4/8/16/32` &lt;-&gt; `&lt;&lt; 1..5`),
///                         `x * 2` &lt;-&gt; `(x + x)`, and unsigned `/ 2u/4u/8u/16u/32u` &lt;-&gt; `&gt;&gt; 1..5`
///                         (`LoptFoldIntoAddressMode 101a07c0` matches MUL only; `BuildAddr 10062950` splits MUL/SHL)
///
///   2. Widths &amp; signs
///      [SizeOpt 10143160, SizeOptBlock 101431d0, SzoHiZero 10143220, SzoHiGarbage 10143a50,
///       SzoShortenToWord 10143870, SzoUnnecessaryConvert 101422a0, SzoRemoveOpImp 10141c00,
///       OptFoldConvert 101dd810]
///      - int_widen_var  : widen non-address-taken `u1`/`u2` load/bool locals to `u4`/`s4`, `s1`/`s2` to `s4`,
///                         hoist `s4 v = *(s4*)p; ... (s8)v` -&gt; `s8 v = (s8)*(s4*)p;` (`movsxd mem` vs reg),
///                         and hoist `u4 v = *(u4*)p; ... (u8)v` -&gt; `u8 v = (u8)*(u4*)p;`
///      - int_ext_mask   : flip `(u4)(u1)x` &lt;-&gt; `((u4)x &amp; 255u)`, `(u4)(u2)x` &lt;-&gt; `((u4)x &amp; 65535u)`,
///                         and `(u4)*(s4*)p` &lt;-&gt; `*(u4*)p` (100% bit-identical u4)
///
///   3. Comparisons &amp; bit-tests
///      [SzoResizeCmp 10142bc0, LoptFoldCmp 10162820, GoptConstantFoldCompareBlk 101119f0,
///       OptFoldShifts 1016f3a0, FactCanonSort 100ac2c0, OptLeftWeightTree 100abf60]
///      - int_bittest    : flip `(u1)((u1)(x &gt;&gt; K) &amp; (u1)1) ==/!= (u1)(s1)0` &lt;-&gt; `(x &amp; (1u &lt;&lt; K)) ==/!= 0u`
///                         &lt;-&gt; `((x &gt;&gt; K) &amp; 1u) ==/!= 0u` (all and per-site)
///      - int_cmp_form   : swap integer comparison operands (`a &lt; b` &lt;-&gt; `b &gt; a`, `a == b` &lt;-&gt; `b == a`,
///                         all and per-site, preserving leading casts), simplify `!(a op b)`,
///                         flip `x &lt; K` &lt;-&gt; `x &lt;= K-1`, and flip unsigned `x != 0` &lt;-&gt; `x &gt; 0`</summary>
public static partial class rcint {

    // =========================================================================
    // Public entry points
    // =========================================================================

    public static bool has_whole_int(Src s) =>
        s.decl.Any(d => RX_INT_DECL.IsMatch(d)) || s.body.Any(l => l.Contains("*(s") || l.Contains("*(u") || l.Contains("i64"));

    public static Lst<(string, string, Alt)> alternatives(Src s) => alternatives(s, null);

    public static Lst<(string, string, Alt)> alternatives(Src s, string? familyFilter) {
        var M = new Lst<(string, string, Alt)>();
        if (Environment.GetEnvironmentVariable("RC_INTFORMS") == "0") return M;
        if (!has_whole_int(s)) return M;

        bool want(string f) => string.IsNullOrEmpty(familyFilter) || familyFilter == "all" || familyFilter == f;
        if (want("f1")) addFamily1Addr(s, M);
        if (want("f2")) addFamily2WidthSign(s, M);
        if (want("f3")) addFamily3CmpBit(s, M);
        return M;
    }

    // =========================================================================
    // Shared helpers
    // =========================================================================

    static readonly Regex RX_INT_DECL = new(@"^\s*(s1|u1|s2|u2|s4|u4|s8|u8|P)\s+(v\d+);$", RegexOptions.Compiled);
    static readonly Regex RX_PARAM = new(@"\b(s1|u1|s2|u2|s4|u4|s8|u8|P)\s+(a\d+)\b", RegexOptions.Compiled);
    static readonly Regex RX_IDENT = new(@"\b([va]\d+)\b", RegexOptions.Compiled);

    static bool isIntType(string t) => t is "s1" or "u1" or "s2" or "u2" or "s4" or "u4" or "s8" or "u8";
    static bool isUnsignedType(string t) => t is "u1" or "u2" or "u4" or "u8";
    static bool isIntOrPtrType(string t) => isIntType(t) || t == "P";

    static Dictionary<string, string> declTypes(Src s) {
        var d = new Dictionary<string, string>();
        foreach (string l in s.decl) {
            var m = RX_INT_DECL.Match(l);
            if (m.Success) d[m.Groups[2].Value] = m.Groups[1].Value;
        }
        if (s.head.Count > 0) {
            string sig = s.head[^1];
            foreach (Match m in RX_PARAM.Matches(sig)) d[m.Groups[2].Value] = m.Groups[1].Value;
        }
        return d;
    }

    static bool isFloatLine(string l) =>
        l.Contains("f4") || l.Contains("f8") || l.Contains("__m128") || l.Contains("_mm_");

    static bool isStraight(string l) {
        string t = l.Trim();
        if (t.Length == 0 || t is "{" or "}" || t.EndsWith(":") || t.EndsWith(": ;")) return false;
        if (t.StartsWith("if ") || t.StartsWith("if(") || t.StartsWith("} else") || t.StartsWith("else") ||
            t.StartsWith("while ") || t.StartsWith("while(") || t.StartsWith("do ") || t.StartsWith("do{") ||
            t.StartsWith("for ") || t.StartsWith("for(") || t.StartsWith("switch ") || t.StartsWith("case ") ||
            t.StartsWith("default:") || t.StartsWith("goto ") || t.StartsWith("return") ||
            t is "break;" or "continue;" || t.StartsWith("} while")) return false;
        return t.EndsWith(";");
    }

    static bool isControlLine(string l) {
        string t = l.Trim();
        if (t.Length == 0) return false;
        return t == "{" || t == "}" || t.EndsWith(":") || t.EndsWith(": ;") ||
               t.StartsWith("if ") || t.StartsWith("if(") || t.StartsWith("} else") || t.StartsWith("else") ||
               t.StartsWith("while ") || t.StartsWith("while(") || t.StartsWith("do ") || t.StartsWith("do{") ||
               t.StartsWith("for ") || t.StartsWith("for(") || t.StartsWith("switch ") || t.StartsWith("case ") ||
               t.StartsWith("default:") || t.StartsWith("goto ") || t.StartsWith("return") ||
               t is "break;" or "continue;" || t.StartsWith("} while");
    }

    static bool writesVar(string l, string v) {
        string t = l.Trim();
        if (Regex.IsMatch(t, $@"(?:^|[,(\s]){Regex.Escape(v)}(?:\.\w+)*\s*(?:=|\+=|-=)(?!=)")) return true;
        if (t.Contains("&" + v + ")") || t.Contains("&" + v + ",") || t.Contains("&" + v + ".") || t.Contains("&" + v + " ")) return true;
        return false;
    }

    static bool hasVar(string l, string v) => Regex.IsMatch(l, $@"\b{Regex.Escape(v)}\b");
    static int countVar(string l, string v) => Regex.Matches(l, $@"\b{Regex.Escape(v)}\b").Count;
    static bool isAddrTaken(Src s, string v) => s.body.Any(l => Regex.IsMatch(l, $@"&{Regex.Escape(v)}\b"));

    static string replaceVar(string l, string v, string rep) =>
        Regex.Replace(l, $@"\b{Regex.Escape(v)}\b", _ => rep);

    static string replaceExprBoundary(string l, string expr, string rep) =>
        Regex.Replace(l, Regex.Escape(expr) + @"(?![A-Za-z0-9_])", _ => rep);

    static bool containsExprBoundary(string l, string expr) =>
        Regex.IsMatch(l, Regex.Escape(expr) + @"(?![A-Za-z0-9_])");

    static string replaceFirst(string s, string find, string rep) {
        int p = s.IndexOf(find, StringComparison.Ordinal);
        return p < 0 ? s : s[..p] + rep + s[(p + find.Length)..];
    }

    static string freshVar(Src s, string prefix = "vi") {
        var used = new HashSet<string>();
        foreach (string l in s.decl.Concat(s.body))
            foreach (Match m in Regex.Matches(l, @"\b([A-Za-z_]\w*)\b")) used.Add(m.Value);
        for (int k = 1; ; k++) {
            string cand = prefix + k;
            if (!used.Contains(cand)) return cand;
        }
    }

    static string shortLabel(string s, int max = 36) => s.Length <= max ? s : s[..max] + "..";

    static void cleanupDeadDecl(Src o, string v) {
        if (!o.body.Any(l => hasVar(l, v))) {
            for (int i = o.decl.Count - 1; i >= 0; i--) {
                if (Regex.IsMatch(o.decl[i], $@"^\s*\w+\s+{Regex.Escape(v)};$")) {
                    o.decl.RemoveAt(i);
                    break;
                }
            }
        }
    }

    static HashSet<string> usedVarsInExpr(string expr) {
        var set = new HashSet<string>();
        foreach (Match m in RX_IDENT.Matches(expr)) set.Add(m.Groups[1].Value);
        return set;
    }

    static bool anyVarWritten(string l, HashSet<string> vars) {
        foreach (string v in vars) if (writesVar(l, v)) return true;
        return false;
    }

    // =========================================================================
    // FAMILY 1: Address arithmetic & scaling
    // [AddrModes 10062620, BuildAddr 10062950, LoptGenAddressModeExpression 1019fbe0,
    //  LoptFoldIntoAddressMode 101a07c0, RdrOpIndex 10176030, Vectorize_Finish 1009b380,
    //  OptConstFold 100aabd0]
    // =========================================================================

    static readonly Regex RX_ADDR_CONST_DEF = new(@"^(v\d+) = \(P\)\(\(s8\)([va]\d+) ([+-]) (-?\d+i64)\);$", RegexOptions.Compiled);
    static readonly Regex RX_ADDR_CONST_EXPR = new(@"\(\(s8\)([va]\d+) \+ (-?\d+i64)\)", RegexOptions.Compiled);
    static readonly Regex RX_ADDR_SCALED_DISP = new(@"\(\(s8\)([va]\d+) \+ \(s8\)(\(u8\))?([va]\d+) \* (2|4|8)(?:i64)? \+ (-?\d+i64)\)", RegexOptions.Compiled);
    static readonly Regex RX_ADDR_SCALED_BASE = new(@"\(s8\)([va]\d+) \+ \(s8\)(\(u8\))?([va]\d+) \* (2|4|8|16|24|32|48|64)(?:i64)?", RegexOptions.Compiled);
    static readonly Regex RX_SPLIT_MUL_DEF = new(@"^(v\d+) = (\((?:u8|s8)\))?([va]\d+) \* (3|5|6|7|9)(ui64|i64);$", RegexOptions.Compiled);
    static readonly Regex RX_COMBINED_STRIDE = new(@"\((?:u8|s8)\)([va]\d+) \* (12|20|24|36|40|48|56|72)(ui64|i64)", RegexOptions.Compiled);
    static readonly Regex RX_RAW_INDEX_LOAD = new(@"\*\((s1|u1|s2|u2|s4|u4|s8|u8)\*\)\(\(s8\)([va]\d+) \+ \(s8\)((?:\(u8\))?[va]\d+) \* (2|4|8)(?:i64)?\)", RegexOptions.Compiled);

    static void addFamily1Addr(Src s, Lst<(string, string, Alt)> M) {
        var types = declTypes(s);

        // 1a. int_addr_fold: inline `v = (P)((s8)b + K);` into uses (folds +K into [b+K])
        var inlineAddrCands = new List<(int idx, string v, string b, string expr)>();
        for (int i = 0; i < s.body.Count; i++) {
            var m = RX_ADDR_CONST_DEF.Match(s.body[i]);
            if (!m.Success) continue;
            string v = m.Groups[1].Value, b = m.Groups[2].Value, op = m.Groups[3].Value, k = m.Groups[4].Value;
            if (v == b || isAddrTaken(s, v)) continue;
            if (types.GetValueOrDefault(v) != "P") continue;
            if (s.body.Count(l => writesVar(l, v)) != 1) continue;
            bool bMod = s.body.Any(l => writesVar(l, b));
            int lastUse = -1, uses = 0;
            bool bad = false;
            for (int j = 0; j < s.body.Count; j++) {
                if (j == i) continue;
                int c = countVar(s.body[j], v);
                if (c > 0) {
                    if (j < i) { bad = true; break; }
                    lastUse = j;
                    uses += c;
                }
            }
            if (bad || uses == 0 || uses > 12) continue;
            if (bMod) {
                bool ok = true;
                for (int j = i + 1; j <= lastUse; j++) {
                    if (isControlLine(s.body[j]) || writesVar(s.body[j], b)) { ok = false; break; }
                }
                if (!ok) continue;
            }
            string expr = $"((P)((s8){b} {op} {k}))";
            inlineAddrCands.Add((i, v, b, expr));
        }
        foreach (var cand in inlineAddrCands.Take(6)) {
            var c = cand;
            M.Add(("int_addr_fold", $"inline {c.v} = {shortLabel(c.expr, 26)}", q => inlineAddrVar(q, c.v, c.expr)));
        }
        if (inlineAddrCands.Count >= 2) {
            var allC = inlineAddrCands.Take(8).ToList();
            M.Add(("int_addr_fold", $"inline all base+K ptrs ({allC.Count})", q => {
                Src? cur = q;
                bool any = false;
                foreach (var c in allC) {
                    var nxt = inlineAddrVar(cur!, c.v, c.expr);
                    if (nxt is not null) { cur = nxt; any = true; }
                }
                return any ? cur : null;
            }));
        }

        // 1a-rev. int_addr_fold: hoist repeated `((s8)b + K)` in straight-line stretch to named `P` local
        // NOTE: always preserve outer parens `((s8)vp)` so `FUN((s8)v + K)` stays `FUN((s8)vp)`!
        var addrRuns = findRepeatedStraightExprs(s, RX_ADDR_CONST_EXPR, minCount: 2, maxCands: 6);
        foreach (var run in addrRuns) {
            var r = run;
            M.Add(("int_addr_fold", $"hoist {shortLabel(r.expr, 26)} ({r.count}x) -> P var",
                q => hoistAddrExpr(q, r.startIdx, r.endIdx, r.expr)));
        }

        // 1b. int_addr_group: regroup `((s8)base + (s8)idx * S + K)` -> hoist `P q = (P)((s8)base + K);`
        var groupCands = new List<(int idx, string full, string b, string u8cast, string iv, string scale, string disp)>();
        for (int i = 0; i < s.body.Count; i++) {
            if (!isStraight(s.body[i])) continue;
            var m = RX_ADDR_SCALED_DISP.Match(s.body[i]);
            if (!m.Success) continue;
            string full = m.Value;
            if (groupCands.Any(x => x.full == full)) continue;
            groupCands.Add((i, full, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value));
        }
        foreach (var g in groupCands.Take(4)) {
            var gc = g;
            M.Add(("int_addr_group", $"regroup base+disp {gc.b}+{gc.disp} before +{gc.iv}*{gc.scale}",
                q => regroupAddrScaledDisp(q, gc.idx, gc.full, gc.b, gc.u8cast, gc.iv, gc.scale, gc.disp)));
        }

        // 1b-ii. int_addr_group: hoist repeated scaled element pointer `(s8)base + (s8)idx * S` in straight-line stretch
        var scaledRuns = findRepeatedStraightExprs(s, RX_ADDR_SCALED_BASE, minCount: 2, maxCands: 4);
        foreach (var sr in scaledRuns) {
            var r = sr;
            M.Add(("int_addr_group", $"hoist elem ptr {shortLabel(r.expr, 26)} ({r.count}x)",
                q => hoistScaledElemPtr(q, r.startIdx, r.endIdx, r.expr)));
        }

        // 1b-iii. int_addr_group: typed subscript `((T*)base)[idx]` <-> `*(T*)((s8)base + (s8)idx * sizeof(T))`
        // (RdrOpIndex 10176030 marks element size with 0x1f until Vectorize_Finish 1009b380!)
        var rawIdxMatches = new List<(int idx, string match, string ty, string b, string ix)>();
        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i];
            foreach (Match m in RX_RAW_INDEX_LOAD.Matches(l)) {
                string ty = m.Groups[1].Value;
                int sc = int.Parse(m.Groups[4].Value);
                int tySz = ty[1] - '0';
                if (sc != tySz) continue;
                rawIdxMatches.Add((i, m.Value, ty, m.Groups[2].Value, m.Groups[3].Value));
                break;
            }
        }
        if (rawIdxMatches.Count > 0) {
            var allR = rawIdxMatches.ToList();
            M.Add(("int_addr_group", $"all raw byte index ({allR.Count}) -> ((T*)b)[idx]", q => {
                var o = q.copy(); bool any = false;
                foreach (var it in allR) {
                    if (it.idx >= o.body.Count) continue;
                    string rep = $"(({it.ty}*){it.b})[(s8){it.ix}]";
                    if (o.body[it.idx].Contains(it.match)) {
                        o.body[it.idx] = replaceFirst(o.body[it.idx], it.match, rep);
                        any = true;
                    }
                }
                return any ? o : null;
            }));
        }

        // 1b-iv. int_addr_group: collapse split `v = (u8)x * 3ui64; ... (s8)v * 8` -> `(s8)((u8)x * 24ui64)`
        for (int i = 0; i < s.body.Count; i++) {
            var m = RX_SPLIT_MUL_DEF.Match(s.body[i]);
            if (!m.Success) continue;
            string v = m.Groups[1].Value, cast = m.Groups[2].Value, x = m.Groups[3].Value;
            long c1 = long.Parse(m.Groups[4].Value);
            string suf = m.Groups[5].Value;
            if (isAddrTaken(s, v) || s.body.Count(l => writesVar(l, v)) != 1) continue;
            if (s.body.Any(l => writesVar(l, x))) continue;
            long commonC2 = 0;
            bool ok = true;
            int useLines = 0;
            for (int j = 0; j < s.body.Count; j++) {
                if (j == i || !hasVar(s.body[j], v)) continue;
                if (j < i) { ok = false; break; }
                var um = Regex.Matches(s.body[j], $@"\(s8\){Regex.Escape(v)} \* (2|4|8)(?:i64)?\b");
                if (um.Count == 0 || um.Count != countVar(s.body[j], v)) { ok = false; break; }
                foreach (Match mm in um) {
                    long c2 = long.Parse(mm.Groups[1].Value);
                    if (commonC2 == 0) commonC2 = c2;
                    else if (commonC2 != c2) { ok = false; break; }
                }
                if (!ok) break;
                useLines++;
            }
            if (!ok || useLines == 0 || commonC2 == 0) continue;
            long prod = c1 * commonC2;
            string vv = v, xx = x, cc = cast, ss = suf;
            long cc2 = commonC2;
            M.Add(("int_addr_group", $"collapse stride {vv}={xx}*{c1} then *{cc2} -> *{prod}", q => {
                var o = q.copy();
                int di = o.body.FindIndex(l => RX_SPLIT_MUL_DEF.IsMatch(l) && l.StartsWith(vv + " = "));
                if (di < 0) return null;
                o.body.RemoveAt(di);
                string pat = $@"\(s8\){Regex.Escape(vv)} \* {cc2}(?:i64)?\b";
                string rep = $"(s8)({cc}{xx} * {prod}{ss})";
                for (int k = 0; k < o.body.Count; k++) o.body[k] = Regex.Replace(o.body[k], pat, rep);
                cleanupDeadDecl(o, vv);
                return o;
            }));
        }

        // 1b-v. int_addr_group: reverse split `(u8)x * 24ui64` -> `u8 t = (u8)x * 3ui64; ... (t * 8ui64)`
        var seenStride = new HashSet<string>();
        for (int i = 0; i < s.body.Count; i++) {
            if (!isStraight(s.body[i])) continue;
            var m = RX_COMBINED_STRIDE.Match(s.body[i]);
            if (!m.Success) continue;
            string full = m.Value;
            if (!seenStride.Add(full)) continue;
            string x = m.Groups[1].Value, suf = m.Groups[3].Value;
            long total = long.Parse(m.Groups[2].Value);
            long c2 = (total % 8 == 0) ? 8 : 4;
            long c1 = total / c2;
            int idx0 = i;
            M.Add(("int_addr_group", $"split stride {x}*{total} -> ({x}*{c1})*{c2}", q => {
                if (idx0 >= q.body.Count || !q.body[idx0].Contains(full)) return null;
                var o = q.copy();
                string nv = freshVar(o, "vs");
                string ty = suf == "ui64" ? "u8" : "s8";
                o.decl.Add($"{ty} {nv};");
                o.body[idx0] = replaceExprBoundary(o.body[idx0], full, $"({nv} * {c2}{suf})");
                o.body.Insert(idx0, $"{nv} = ({ty}){x} * {c1}{suf};");
                return o;
            }));
            if (seenStride.Count >= 3) break;
        }

        // 1c. int_scale: power-of-2 integer multiply <-> left shift, *2 <-> x+x, unsigned /pow2 <-> >>
        addScaleForms(s, M, types);
    }

    static Src? inlineAddrVar(Src s, string v, string expr) {
        var o = s.copy();
        int di = o.body.FindIndex(l => RX_ADDR_CONST_DEF.IsMatch(l) && l.StartsWith(v + " = "));
        if (di < 0) return null;
        o.body.RemoveAt(di);
        bool any = false;
        for (int k = 0; k < o.body.Count; k++) {
            if (hasVar(o.body[k], v)) {
                o.body[k] = replaceVar(o.body[k], v, expr);
                any = true;
            }
        }
        if (!any) return null;
        cleanupDeadDecl(o, v);
        return o;
    }

    static Src? hoistAddrExpr(Src s, int startIdx, int endIdx, string expr) {
        if (startIdx < 0 || endIdx >= s.body.Count) return null;
        var o = s.copy();
        string nv = freshVar(o, "vp");
        o.decl.Add($"P {nv};");
        int replaced = 0;
        for (int k = startIdx; k <= endIdx; k++) {
            if (containsExprBoundary(o.body[k], expr)) {
                // Preserve outer parentheses `((s8)vp)` so call arguments like `FUN((s8)v + 16i64)` stay valid!
                o.body[k] = replaceExprBoundary(o.body[k], expr, $"((s8){nv})");
                replaced++;
            }
        }
        if (replaced < 2) return null;
        o.body.Insert(startIdx, $"{nv} = (P){expr};");
        return o;
    }

    static Src? hoistScaledElemPtr(Src s, int startIdx, int endIdx, string expr) {
        if (startIdx < 0 || endIdx >= s.body.Count) return null;
        var o = s.copy();
        string nv = freshVar(o, "ve");
        o.decl.Add($"P {nv};");
        int replaced = 0;
        for (int k = startIdx; k <= endIdx; k++) {
            if (containsExprBoundary(o.body[k], expr)) {
                o.body[k] = replaceExprBoundary(o.body[k], expr, $"(s8){nv}");
                replaced++;
            }
        }
        if (replaced < 2) return null;
        o.body.Insert(startIdx, $"{nv} = (P)({expr});");
        return o;
    }

    static Src? regroupAddrScaledDisp(Src s, int idx, string full, string b, string u8cast, string iv, string scale, string disp) {
        if (idx >= s.body.Count || !s.body[idx].Contains(full)) return null;
        var o = s.copy();
        string nv = freshVar(o, "vq");
        o.decl.Add($"P {nv};");
        string rep = $"((s8){nv} + (s8){u8cast}{iv} * {scale}i64)";
        o.body[idx] = o.body[idx].Replace(full, rep);
        o.body.Insert(idx, $"{nv} = (P)((s8){b} + {disp});");
        return o;
    }

    static readonly Regex RX_MUL_POW2 = new(@"(?<![\w])((?:\((?:s8|u8|s4|u4)\))*[va]\d+) \* (2|4|8|16|32)(ui64|i64|u)?(?![\w.])", RegexOptions.Compiled);
    static readonly Regex RX_SHL_POW2 = new(@"(?<![\w])((?:\((?:s8|u8|s4|u4)\))*[va]\d+) << (1|2|3|4|5)(?![\w.])", RegexOptions.Compiled);
    static readonly Regex RX_UDIV_POW2 = new(@"(?<![\w])([va]\d+) / (2|4|8|16|32)(u|ui64)(?![\w.])", RegexOptions.Compiled);

    static void addScaleForms(Src s, Lst<(string, string, Alt)> M, Dictionary<string, string> types) {
        var mulLines = new List<(int idx, string match, string lhs, int shift, string suf)>();
        var shlLines = new List<(int idx, string match, string lhs, long factor)>();
        var mul2Lines = new List<(int idx, string match, string lhs)>();
        var udivLines = new List<(int idx, string match, string lhs, int shift)>();

        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i];
            if (isFloatLine(l) && !l.Contains("*(")) continue;
            foreach (Match m in RX_MUL_POW2.Matches(l)) {
                string lhs = m.Groups[1].Value;
                string root = RX_IDENT.Match(lhs).Value;
                if (!string.IsNullOrEmpty(root) && types.TryGetValue(root, out string? ty) && !isIntOrPtrType(ty)) continue;
                int k = int.Parse(m.Groups[2].Value);
                int sh = k == 2 ? 1 : k == 4 ? 2 : k == 8 ? 3 : k == 16 ? 4 : 5;
                mulLines.Add((i, m.Value, lhs, sh, m.Groups[3].Value));
                if (k == 2) mul2Lines.Add((i, m.Value, lhs));
                break;
            }
            foreach (Match m in RX_SHL_POW2.Matches(l)) {
                string lhs = m.Groups[1].Value;
                string root = RX_IDENT.Match(lhs).Value;
                if (!string.IsNullOrEmpty(root) && types.TryGetValue(root, out string? ty) && !isIntOrPtrType(ty)) continue;
                int sh = int.Parse(m.Groups[2].Value);
                shlLines.Add((i, m.Value, lhs, 1L << sh));
                break;
            }
            foreach (Match m in RX_UDIV_POW2.Matches(l)) {
                string lhs = m.Groups[1].Value;
                if (!types.TryGetValue(lhs, out string? ty) || !isUnsignedType(ty)) continue;
                int k = int.Parse(m.Groups[2].Value);
                int sh = k == 2 ? 1 : k == 4 ? 2 : k == 8 ? 3 : k == 16 ? 4 : 5;
                udivLines.Add((i, m.Value, lhs, sh));
                break;
            }
        }

        if (mulLines.Count > 0) {
            var allM = mulLines.ToList();
            M.Add(("int_scale", $"all mul pow2 ({allM.Count}) -> <<", q => {
                var o = q.copy(); bool any = false;
                foreach (var it in allM) {
                    if (it.idx >= o.body.Count) continue;
                    string rep = $"({it.lhs} << {it.shift})";
                    if (o.body[it.idx].Contains(it.match)) {
                        o.body[it.idx] = replaceFirst(o.body[it.idx], it.match, rep);
                        any = true;
                    }
                }
                return any ? o : null;
            }));
            foreach (var it in mulLines.Take(5)) {
                var x = it;
                M.Add(("int_scale", $"{shortLabel(x.match, 20)} -> << {x.shift}", q => {
                    if (x.idx >= q.body.Count || !q.body[x.idx].Contains(x.match)) return null;
                    var o = q.copy();
                    o.body[x.idx] = replaceFirst(o.body[x.idx], x.match, $"({x.lhs} << {x.shift})");
                    return o;
                }));
            }
        }
        if (mul2Lines.Count > 0) {
            var all2 = mul2Lines.ToList();
            M.Add(("int_scale", $"all x*2 ({all2.Count}) -> (x+x)", q => {
                var o = q.copy(); bool any = false;
                foreach (var it in all2) {
                    if (it.idx < o.body.Count && o.body[it.idx].Contains(it.match)) {
                        o.body[it.idx] = replaceFirst(o.body[it.idx], it.match, $"({it.lhs} + {it.lhs})");
                        any = true;
                    }
                }
                return any ? o : null;
            }));
        }
        if (shlLines.Count > 0) {
            var allS = shlLines.ToList();
            M.Add(("int_scale", $"all << 1..5 ({allS.Count}) -> * pow2", q => {
                var o = q.copy(); bool any = false;
                foreach (var it in allS) {
                    if (it.idx >= o.body.Count) continue;
                    string rep = $"({it.lhs} * {it.factor})";
                    if (o.body[it.idx].Contains(it.match)) {
                        o.body[it.idx] = replaceFirst(o.body[it.idx], it.match, rep);
                        any = true;
                    }
                }
                return any ? o : null;
            }));
            foreach (var it in shlLines.Take(5)) {
                var x = it;
                M.Add(("int_scale", $"{shortLabel(x.match, 20)} -> * {x.factor}", q => {
                    if (x.idx >= q.body.Count || !q.body[x.idx].Contains(x.match)) return null;
                    var o = q.copy();
                    o.body[x.idx] = replaceFirst(o.body[x.idx], x.match, $"({x.lhs} * {x.factor})");
                    return o;
                }));
            }
        }
        if (udivLines.Count > 0) {
            var allD = udivLines.ToList();
            M.Add(("int_scale", $"all udiv pow2 ({allD.Count}) -> >>", q => {
                var o = q.copy(); bool any = false;
                foreach (var it in allD) {
                    if (it.idx < o.body.Count && o.body[it.idx].Contains(it.match)) {
                        o.body[it.idx] = replaceFirst(o.body[it.idx], it.match, $"({it.lhs} >> {it.shift})");
                        any = true;
                    }
                }
                return any ? o : null;
            }));
        }
    }

    // =========================================================================
    // FAMILY 2: Widths & signs
    // [SizeOpt 10143160, SizeOptBlock 101431d0, SzoHiZero 10143220, SzoHiGarbage 10143a50,
    //  SzoShortenToWord 10143870, SzoUnnecessaryConvert 101422a0, SzoRemoveOpImp 10141c00,
    //  OptFoldConvert 101dd810]
    // =========================================================================

    static readonly Regex RX_U4_LOAD_S4 = new(@"\(u4\)\*\(s4\*\)", RegexOptions.Compiled);
    static readonly Regex RX_LOAD_U4 = new(@"(?<!\(u4\))\*\(u4\*\)", RegexOptions.Compiled);
    static readonly Regex RX_CAST_U4_U1 = new(@"\(u4\)\(u1\)([va]\d+)(?![\w.])", RegexOptions.Compiled);
    static readonly Regex RX_CAST_U4_U2 = new(@"\(u4\)\(u2\)([va]\d+)(?![\w.])", RegexOptions.Compiled);
    static readonly Regex RX_MASK_255 = new(@"\b([va]\d+)(?![\w.]) & 255u?\b", RegexOptions.Compiled);
    static readonly Regex RX_MASK_65535 = new(@"\b([va]\d+)(?![\w.]) & 65535u?\b", RegexOptions.Compiled);
    static readonly Regex RX_S4_LOAD_DEF = new(@"^(v\d+) = \*\(s4\*\)(.+);$", RegexOptions.Compiled);
    static readonly Regex RX_U4_LOAD_DEF = new(@"^(v\d+) = (?:\(u4\)\*\(s4\*\)|\*\(u4\*\))(.+);$", RegexOptions.Compiled);

    static void addFamily2WidthSign(Src s, Lst<(string, string, Alt)> M) {
        var types = declTypes(s);

        // 2a. int_widen_var: widen non-addr-taken `u1`/`u2` locals whose defs are narrow loads/casts/bools to `u4` (and `s4`)
        var widenU12 = new List<(string v, string fromTy)>();
        var widenS12 = new List<(string v, string fromTy)>();
        foreach (var (v, ty) in types) {
            if (!v.StartsWith("v") || ty is not ("u1" or "u2" or "s1" or "s2")) continue;
            if (isAddrTaken(s, v)) continue;
            var defLines = s.body.Where(l => Regex.IsMatch(l.Trim(), $@"^{Regex.Escape(v)} = ")).ToList();
            if (defLines.Count == 0) continue;
            bool safe = true;
            foreach (string dl in defLines) {
                string rhs = dl.Trim()[(v.Length + 3)..].TrimEnd(';').Trim();
                bool okRhs =
                    rhs.StartsWith($"*({ty}*)") ||
                    rhs.StartsWith($"({ty})") ||
                    Regex.IsMatch(rhs, @"^\d+u?$") ||
                    (types.TryGetValue(rhs, out string? rty) && rty == ty);
                if (!okRhs) { safe = false; break; }
            }
            if (!safe) continue;
            if (s.body.Any(l => l.Contains($"sizeof({v})"))) continue;
            // Disallow wrap-sensitive arithmetic (`~v`, `-v`, `v +`, `v -`, `v *`, `v /`, `v %`, `v <<`)
            if (s.body.Any(l => Regex.IsMatch(l, $@"(?:~|-)\s*{Regex.Escape(v)}\b|\b{Regex.Escape(v)}\s*(?:[+\-*\/%]|<<)"))) continue;
            if (ty is "u1" or "u2") widenU12.Add((v, ty));
            else widenS12.Add((v, ty));
        }
        foreach (var (v, ty) in widenU12.Take(6)) {
            string vv = v, tt = ty;
            M.Add(("int_widen_var", $"widen {tt} {vv} -> u4", q => widenLocalDecl(q, vv, tt, "u4")));
        }
        if (widenU12.Count >= 2) {
            var allW = widenU12.Take(8).ToList();
            M.Add(("int_widen_var", $"widen all safe u1/u2 ({allW.Count}) -> u4", q => {
                Src? cur = q; bool any = false;
                foreach (var (vv, tt) in allW) {
                    var nxt = widenLocalDecl(cur!, vv, tt, "u4");
                    if (nxt is not null) { cur = nxt; any = true; }
                }
                return any ? cur : null;
            }));
            M.Add(("int_widen_var", $"widen all safe u1/u2 ({allW.Count}) -> s4", q => {
                Src? cur = q; bool any = false;
                foreach (var (vv, tt) in allW) {
                    var nxt = widenLocalDecl(cur!, vv, tt, "s4");
                    if (nxt is not null) { cur = nxt; any = true; }
                }
                return any ? cur : null;
            }));
        } else if (widenU12.Count == 1) {
            var (vv, tt) = widenU12[0];
            M.Add(("int_widen_var", $"widen {tt} {vv} -> s4", q => widenLocalDecl(q, vv, tt, "s4")));
        }
        foreach (var (v, ty) in widenS12.Take(4)) {
            string vv = v, tt = ty;
            M.Add(("int_widen_var", $"widen {tt} {vv} -> s4", q => widenLocalDecl(q, vv, tt, "s4")));
        }

        // 2a-ii. int_widen_var: hoist `s4 v = *(s4*)p; ... (s8)v` -> `s8 v = (s8)*(s4*)p;` (`movsxd mem` vs `mov + movsxd`)
        var hoistS4 = new List<string>();
        var hoistU4 = new List<string>();
        for (int i = 0; i < s.body.Count; i++) {
            var ms = RX_S4_LOAD_DEF.Match(s.body[i]);
            if (ms.Success) {
                string v = ms.Groups[1].Value;
                if (types.GetValueOrDefault(v) == "s4" && !isAddrTaken(s, v) &&
                    s.body.Count(l => writesVar(l, v)) == 1 && s.body.Any(l => l.Contains($"(s8){v}")))
                    hoistS4.Add(v);
            }
            var mu = RX_U4_LOAD_DEF.Match(s.body[i]);
            if (mu.Success) {
                string v = mu.Groups[1].Value;
                if (types.GetValueOrDefault(v) == "u4" && !isAddrTaken(s, v) &&
                    s.body.Count(l => writesVar(l, v)) == 1 && s.body.Any(l => l.Contains($"(u8){v}")))
                    hoistU4.Add(v);
            }
        }
        foreach (string v in hoistS4.Take(5)) {
            string vv = v;
            M.Add(("int_widen_var", $"hoist movsxd: s4 {vv} -> s8", q => hoistExt32To64(q, vv, signed: true)));
        }
        foreach (string v in hoistU4.Take(5)) {
            string vv = v;
            M.Add(("int_widen_var", $"hoist zext: u4 {vv} -> u8", q => hoistExt32To64(q, vv, signed: false)));
        }

        // 2b. int_ext_mask: `(u4)*(s4*)p` <-> `*(u4*)p` (100% bit-identical u4)
        int nCastLoad = s.body.Count(l => RX_U4_LOAD_S4.IsMatch(l));
        if (nCastLoad > 0) {
            M.Add(("int_ext_mask", $"all (u4)*(s4*) ({nCastLoad}) -> *(u4*)", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    if (RX_U4_LOAD_S4.IsMatch(o.body[k])) {
                        o.body[k] = RX_U4_LOAD_S4.Replace(o.body[k], "*(u4*)");
                        any = true;
                    }
                }
                return any ? o : null;
            }));
        }
        int nU4Load = s.body.Count(l => RX_LOAD_U4.IsMatch(l) && !l.TrimStart().StartsWith("*(u4*)"));
        if (nU4Load > 0) {
            M.Add(("int_ext_mask", $"all *(u4*) ({nU4Load}) -> (u4)*(s4*)", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    int eq = o.body[k].IndexOf(" = ", StringComparison.Ordinal);
                    if (eq > 0 && o.body[k].TrimStart().StartsWith("*(u4*)")) {
                        string rhs = o.body[k][(eq + 3)..];
                        if (RX_LOAD_U4.IsMatch(rhs)) {
                            o.body[k] = o.body[k][..(eq + 3)] + RX_LOAD_U4.Replace(rhs, "(u4)*(s4*)");
                            any = true;
                        }
                    } else if (RX_LOAD_U4.IsMatch(o.body[k]) && !o.body[k].TrimStart().StartsWith("*(u4*)")) {
                        o.body[k] = RX_LOAD_U4.Replace(o.body[k], "(u4)*(s4*)");
                        any = true;
                    }
                }
                return any ? o : null;
            }));
        }

        // 2b-ii. `(u4)(u1)x` <-> `((u4)x & 255u)` and `(u4)(u2)x` <-> `((u4)x & 65535u)` (CVTI movzx vs AND SzoRemoveOpImp!)
        if (s.body.Any(l => RX_CAST_U4_U1.IsMatch(l))) {
            M.Add(("int_ext_mask", "all (u4)(u1)x -> ((u4)x & 255u)", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    string nxt = RX_CAST_U4_U1.Replace(o.body[k], m =>
                        types.TryGetValue(m.Groups[1].Value, out string? ty) && isIntType(ty)
                            ? $"((u4){m.Groups[1].Value} & 255u)" : m.Value);
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
        if (s.body.Any(l => RX_CAST_U4_U2.IsMatch(l))) {
            M.Add(("int_ext_mask", "all (u4)(u2)x -> ((u4)x & 65535u)", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    string nxt = RX_CAST_U4_U2.Replace(o.body[k], m =>
                        types.TryGetValue(m.Groups[1].Value, out string? ty) && isIntType(ty)
                            ? $"((u4){m.Groups[1].Value} & 65535u)" : m.Value);
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
        if (s.body.Any(l => RX_MASK_255.IsMatch(l))) {
            M.Add(("int_ext_mask", "all x & 255 -> (u4)(u1)x", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    string nxt = RX_MASK_255.Replace(o.body[k], m =>
                        types.TryGetValue(m.Groups[1].Value, out string? ty) && isIntType(ty)
                            ? $"(u4)(u1){m.Groups[1].Value}" : m.Value);
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
        if (s.body.Any(l => RX_MASK_65535.IsMatch(l))) {
            M.Add(("int_ext_mask", "all x & 65535 -> (u4)(u2)x", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    string nxt = RX_MASK_65535.Replace(o.body[k], m =>
                        types.TryGetValue(m.Groups[1].Value, out string? ty) && isIntType(ty)
                            ? $"(u4)(u2){m.Groups[1].Value}" : m.Value);
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
    }

    static Src? widenLocalDecl(Src s, string v, string fromTy, string toTy) {
        var o = s.copy();
        int di = o.decl.FindIndex(d => Regex.IsMatch(d, $@"^\s*{Regex.Escape(fromTy)}\s+{Regex.Escape(v)};$"));
        if (di < 0) return null;
        o.decl[di] = $"{toTy} {v};";
        return o;
    }

    static Src? hoistExt32To64(Src s, string v, bool signed) {
        string ty32 = signed ? "s4" : "u4", ty64 = signed ? "s8" : "u8";
        var o = s.copy();
        int di = o.decl.FindIndex(d => Regex.IsMatch(d, $@"^\s*{ty32}\s+{Regex.Escape(v)};$"));
        if (di < 0) return null;
        int defIdx = o.body.FindIndex(l => l.StartsWith(v + " = "));
        if (defIdx < 0) return null;
        o.decl[di] = $"{ty64} {v};";
        string rhs = o.body[defIdx][(v.Length + 3)..];
        o.body[defIdx] = $"{v} = ({ty64})({rhs.TrimEnd(';')});";
        for (int k = 0; k < o.body.Count; k++) {
            if (k == defIdx || !hasVar(o.body[k], v)) continue;
            string t = Regex.Replace(o.body[k], $@"\({ty64}\){Regex.Escape(v)}\b", "\u0001");
            t = replaceVar(t, v, $"(({ty32}){v})");
            t = t.Replace("\u0001", v);
            o.body[k] = t;
        }
        return o;
    }

    // =========================================================================
    // FAMILY 3: Comparisons & bit-tests
    // [SzoResizeCmp 10142bc0, LoptFoldCmp 10162820, GoptConstantFoldCompareBlk 101119f0,
    //  OptFoldShifts 1016f3a0, FactCanonSort 100ac2c0, OptLeftWeightTree 100abf60]
    // =========================================================================

    static readonly Regex RX_SHR_BITTEST = new(@"\(u1\)\(\(u1\)\(([va]\d+|\*\(u4\*\)\([^;()]+\)) >> (\d+)\) & \(u1\)1\) ([!=]=) \(u1\)\(s1\)0", RegexOptions.Compiled);
    static readonly Regex RX_MASK_BITTEST = new(@"\(([va]\d+) & (\d+)u?\) ([!=]=) (?:\([su][124]\))*0u?", RegexOptions.Compiled);
    static readonly Regex RX_NOT_CMP = new(@"!\(([va]\d+) (==|!=|<|<=|>|>=) ([^()&|]+)\)", RegexOptions.Compiled);
    // Preserves leading casts on BOTH operands so `(s8)v1 != v2` swaps cleanly to `v2 != (s8)v1` (zero P/u8 errors)!
    static readonly Regex RX_SWAP_CMP = new(@"(?<![\w.)])((?:\((?:s8|u8|s4|u4|s2|u2|s1|u1)\))*[va]\d+)(?![\w.]) (<|<=|>|>=|==|!=) ((?:\((?:s8|u8|s4|u4|s2|u2|s1|u1)\))*[va]\d+)(?![\w.])", RegexOptions.Compiled);
    static readonly Regex RX_LT_CONST = new(@"(?<![\w.)])([va]\d+)(?![\w.]) < (\(?u4\)?\s*)?(\d+)(u)?\b", RegexOptions.Compiled);
    static readonly Regex RX_LE_CONST = new(@"(?<![\w.)])([va]\d+)(?![\w.]) <= (\(?u4\)?\s*)?(\d+)(u)?\b", RegexOptions.Compiled);
    static readonly Regex RX_UNEQ_ZERO = new(@"(?<![\w.)])([va]\d+)(?![\w.]) != (\(?u[1248]\)?\s*)?0(u|ui64)?\b", RegexOptions.Compiled);

    static void addFamily3CmpBit(Src s, Lst<(string, string, Alt)> M) {
        var types = declTypes(s);

        // 3a. int_bittest: `(u1)((u1)(x >> K) & (u1)1) ==/!= (u1)(s1)0` <-> `(x & (1u << K)) ==/!= 0u` <-> `((x >> K) & 1u) ==/!= 0u`
        var shrTests = new List<(int idx, string match, string x, int k, string op)>();
        for (int i = 0; i < s.body.Count; i++) {
            foreach (Match m in RX_SHR_BITTEST.Matches(s.body[i])) {
                int k = int.Parse(m.Groups[2].Value);
                if (k >= 0 && k < 32) shrTests.Add((i, m.Value, m.Groups[1].Value, k, m.Groups[3].Value));
            }
        }
        if (shrTests.Count > 0) {
            M.Add(("int_bittest", $"all (x>>K)&1 ({shrTests.Count}) -> (x & 1<<K)", q => {
                var o = q.copy(); bool any = false;
                for (int i = 0; i < o.body.Count; i++) {
                    string nxt = RX_SHR_BITTEST.Replace(o.body[i], m => {
                        int k = int.Parse(m.Groups[2].Value);
                        if (k < 0 || k >= 32) return m.Value;
                        uint mask = 1u << k;
                        return $"(((u4){m.Groups[1].Value} & {mask}u) {m.Groups[3].Value} 0u)";
                    });
                    if (nxt != o.body[i]) { o.body[i] = nxt; any = true; }
                }
                return any ? o : null;
            }));
            M.Add(("int_bittest", $"all u1 (x>>K)&1 ({shrTests.Count}) -> u4 (x>>K)&1", q => {
                var o = q.copy(); bool any = false;
                for (int i = 0; i < o.body.Count; i++) {
                    string nxt = RX_SHR_BITTEST.Replace(o.body[i], m =>
                        $"((((u4){m.Groups[1].Value} >> {m.Groups[2].Value}) & 1u) {m.Groups[3].Value} 0u)");
                    if (nxt != o.body[i]) { o.body[i] = nxt; any = true; }
                }
                return any ? o : null;
            }));
            foreach (var st in shrTests.Take(4)) {
                var x = st;
                uint mask = 1u << x.k;
                M.Add(("int_bittest", $"({x.x}>>{x.k})&1 -> & {mask}u", q => {
                    if (x.idx >= q.body.Count || !q.body[x.idx].Contains(x.match)) return null;
                    var o = q.copy();
                    o.body[x.idx] = replaceFirst(o.body[x.idx], x.match, $"(((u4){x.x} & {mask}u) {x.op} 0u)");
                    return o;
                }));
            }
        }
        var maskTests = new List<(int idx, string match, string x, int k, string op)>();
        for (int i = 0; i < s.body.Count; i++) {
            foreach (Match m in RX_MASK_BITTEST.Matches(s.body[i])) {
                if (!ulong.TryParse(m.Groups[2].Value, out ulong mask) || mask < 2 || (mask & (mask - 1)) != 0 || mask > (1UL << 31)) continue;
                int k = 0; for (ulong t = mask; t > 1; t >>= 1) k++;
                maskTests.Add((i, m.Value, m.Groups[1].Value, k, m.Groups[3].Value));
            }
        }
        if (maskTests.Count > 0) {
            M.Add(("int_bittest", $"all (x & 2^K) ({maskTests.Count}) -> ((x>>K)&1)", q => {
                var o = q.copy(); bool any = false;
                for (int i = 0; i < o.body.Count; i++) {
                    string nxt = RX_MASK_BITTEST.Replace(o.body[i], m => {
                        if (!ulong.TryParse(m.Groups[2].Value, out ulong mask) || mask < 2 || (mask & (mask - 1)) != 0 || mask > (1UL << 31)) return m.Value;
                        int k = 0; for (ulong t = mask; t > 1; t >>= 1) k++;
                        return $"((((u4){m.Groups[1].Value} >> {k}) & 1u) {m.Groups[3].Value} 0u)";
                    });
                    if (nxt != o.body[i]) { o.body[i] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }

        // 3b. int_cmp_form: swap integer comparison operands (all AND per-site!), simplify `!(a op b)`,
        //     flip `x < K` <-> `x <= K-1`, flip unsigned `x != 0` -> `x > 0`
        if (s.body.Any(l => !isFloatLine(l) && RX_NOT_CMP.IsMatch(l))) {
            M.Add(("int_cmp_form", "simplify !(a op b) -> negated op", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    if (isFloatLine(o.body[k])) continue;
                    string nxt = RX_NOT_CMP.Replace(o.body[k], m => {
                        string a = m.Groups[1].Value;
                        if (types.TryGetValue(a, out string? ty) && !isIntOrPtrType(ty)) return m.Value;
                        string neg = m.Groups[2].Value switch {
                            "==" => "!=", "!=" => "==", "<" => ">=", "<=" => ">", ">" => "<=", ">=" => "<", _ => ""
                        };
                        return neg == "" ? m.Value : $"({a} {neg} {m.Groups[3].Value})";
                    });
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }

        var swapCmps = new List<(int idx, string match, string a, string op, string b)>();
        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i];
            if (isFloatLine(l)) continue;
            foreach (Match m in RX_SWAP_CMP.Matches(l)) {
                string a = m.Groups[1].Value, op = m.Groups[2].Value, b = m.Groups[3].Value;
                if (a == b) continue;
                string ra = RX_IDENT.Match(a).Value, rb = RX_IDENT.Match(b).Value;
                if (!types.TryGetValue(ra, out string? ta) || !isIntOrPtrType(ta)) continue;
                if (!types.TryGetValue(rb, out string? tb) || !isIntOrPtrType(tb)) continue;
                // Ensure neither operand is a bare uncast P if the other isn't P
                bool aPtr = ta == "P" && !a.StartsWith("(");
                bool bPtr = tb == "P" && !b.StartsWith("(");
                if (aPtr != bPtr) continue;
                swapCmps.Add((i, m.Value, a, op, b));
                break;
            }
        }
        if (swapCmps.Count > 0) {
            var allSw = swapCmps.ToList();
            M.Add(("int_cmp_form", $"swap all int cmp operands ({allSw.Count})", q => {
                var o = q.copy(); bool any = false;
                foreach (var sc in allSw) {
                    if (sc.idx >= o.body.Count) continue;
                    string rev = sc.op switch { "<" => ">", "<=" => ">=", ">" => "<", ">=" => "<=", _ => sc.op };
                    if (o.body[sc.idx].Contains(sc.match)) {
                        o.body[sc.idx] = replaceFirst(o.body[sc.idx], sc.match, $"{sc.b} {rev} {sc.a}");
                        any = true;
                    }
                }
                return any ? o : null;
            }));
            if (swapCmps.Count >= 2) {
                foreach (var sc in swapCmps.Take(6)) {
                    var x = sc;
                    string rev = x.op switch { "<" => ">", "<=" => ">=", ">" => "<", ">=" => "<=", _ => x.op };
                    M.Add(("int_cmp_form", $"swap {x.a} {x.op} {x.b}", q => {
                        if (x.idx >= q.body.Count || !q.body[x.idx].Contains(x.match)) return null;
                        var o = q.copy();
                        o.body[x.idx] = replaceFirst(o.body[x.idx], x.match, $"{x.b} {rev} {x.a}");
                        return o;
                    }));
                }
            }
        }

        if (s.body.Any(l => !isFloatLine(l) && RX_LT_CONST.IsMatch(l))) {
            M.Add(("int_cmp_form", "flip x < K -> x <= K-1", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    if (isFloatLine(o.body[k])) continue;
                    string nxt = RX_LT_CONST.Replace(o.body[k], m => {
                        string a = m.Groups[1].Value, cast = m.Groups[2].Value, numS = m.Groups[3].Value, suf = m.Groups[4].Value;
                        if (!types.TryGetValue(a, out string? ty) || !isIntType(ty)) return m.Value;
                        if (!long.TryParse(numS, out long val) || val < 1 || val > 0x7ffffff0) return m.Value;
                        return $"{a} <= {cast}{val - 1}{suf}";
                    });
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
        if (s.body.Any(l => !isFloatLine(l) && RX_LE_CONST.IsMatch(l))) {
            M.Add(("int_cmp_form", "flip x <= K -> x < K+1", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    if (isFloatLine(o.body[k])) continue;
                    string nxt = RX_LE_CONST.Replace(o.body[k], m => {
                        string a = m.Groups[1].Value, cast = m.Groups[2].Value, numS = m.Groups[3].Value, suf = m.Groups[4].Value;
                        if (!types.TryGetValue(a, out string? ty) || !isIntType(ty)) return m.Value;
                        if (!long.TryParse(numS, out long val) || val < 0 || val > 0x7ffffff0) return m.Value;
                        // Avoid overflowing u1/s1/u2/s2!
                        if ((ty is "s1" or "u1" && val >= 126) || (ty is "s2" or "u2" && val >= 32766)) return m.Value;
                        return $"{a} < {cast}{val + 1}{suf}";
                    });
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
        if (s.body.Any(l => !isFloatLine(l) && RX_UNEQ_ZERO.IsMatch(l))) {
            M.Add(("int_cmp_form", "flip unsigned x != 0 -> x > 0", q => {
                var o = q.copy(); bool any = false;
                for (int k = 0; k < o.body.Count; k++) {
                    if (isFloatLine(o.body[k])) continue;
                    string nxt = RX_UNEQ_ZERO.Replace(o.body[k], m => {
                        string a = m.Groups[1].Value;
                        if (!types.TryGetValue(a, out string? ty) || !isUnsignedType(ty)) return m.Value;
                        return $"{a} > {m.Groups[2].Value}0{m.Groups[3].Value}";
                    });
                    if (nxt != o.body[k]) { o.body[k] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
    }

    // =========================================================================
    // Straight-line run finder
    // =========================================================================

    sealed record ExprRun(string expr, int startIdx, int endIdx, int count);

    static List<ExprRun> findRepeatedStraightExprs(Src s, Regex rx, int minCount, int maxCands) {
        var best = new Dictionary<string, ExprRun>();
        int n = s.body.Count;
        for (int i = 0; i < n; i++) {
            if (!isStraight(s.body[i])) continue;
            foreach (Match m in rx.Matches(s.body[i])) {
                string expr = m.Value;
                var deps = usedVarsInExpr(expr);
                int count = 0, last = i;
                for (int j = i; j < n; j++) {
                    if (j > i && (isControlLine(s.body[j]) || anyVarWritten(s.body[j - 1], deps))) break;
                    if (!isStraight(s.body[j])) break;
                    int c = Regex.Matches(s.body[j], Regex.Escape(expr) + @"(?![A-Za-z0-9_])").Count;
                    if (c > 0) { count += c; last = j; }
                }
                if (count >= minCount && (!best.TryGetValue(expr, out var prev) || count > prev.count))
                    best[expr] = new ExprRun(expr, i, last, count);
            }
        }
        return best.Values.OrderByDescending(r => r.count).Take(maxCands).ToList();
    }
}
