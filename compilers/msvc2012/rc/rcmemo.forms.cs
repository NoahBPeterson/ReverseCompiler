using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>Memory re-read, store forwarding, aliasing, and store-shape source-form alternatives for MSVC 2012 x64 (c2.dll).
/// Toggle off with RC_MEMOFORMS=0. Returns (kind, name, step) tuples ready for rcalt.alternatives.
///
/// Covers the uncovered branches of GoptCommonSubExpression 101565b0 (with GoptOptimizeInstr 1005a7a0,
/// GoptUpdateAvail 10059380, GoptKillAliasesSym 1018ffa0, Tuple::QuerySideEffectHelper 1005b660,
/// Tuple::QueryCallSideEffect 1010ab20) and GoptDeadStores 1009cb80 (GdfRemoveDeadStores 1009ea20 ->
/// GdfInstrLiveDead 100a0490, GdfUpdateDeadKillForAliasedSyms 1014c640, ItfUseInRange 1016da30)
/// not already covered by rcalt.reread.cs, rcalt.homed.cs, rcalt.cs, or gated rcvars.cs:
///
///   - memo_hoist_load  : [GoptCommonSubExpression 101565b0 L66-123, GoptUpdateAvail 10059380]
///                        Hoist repeated memory load `*(T*)((s8)b + K)` (all scalar/ptr/vec types) into a
///                        named local across straight-line code, provably disjoint same-base stores, or
///                        pure branches (including unconditionally-evaluated `if` heads; reverse of rcalt.reread.cs).
///   - memo_reread_cfg  : [GoptCommonSubExpression 101565b0 L66-123, GoptOptimizeInstr 1005a7a0]
///                        Re-read a loaded local `v = *(T*)p;` across `if`/`else` control flow (where
///                        rcalt.reread.cs stops at `!straight(l)`) when no call or aliasing store intervenes,
///                        either at all uses or only after the branch.
///   - memo_reorder     : [GoptUpdateAvail 10059380 L89-257, GoptKillAliasesSym 1018ffa0, ItfUseInRange 1016da30]
///                        Swap adjacent provably non-aliasing store/load (including 2-store hoist) or
///                        store/store pairs (same base disjoint offsets `[K1, K1+sz1)` vs `[K2, K2+sz2)`)
///                        to flip whether `GoptKillAliasesSym` kills an available load or `ItfUseInRange`
///                        sees an intervening read.
///   - memo_store_width : [GdfInstrLiveDead 100a0490 L130-138 &amp; L418-439]
///                        Split 8-byte zero/copy stores into two 4-byte stores, split 8B/16B `memset(..., 0)`
///                        into explicit 8B zero stores, and merge adjacent 4-byte zero/copy stores into 8B.
///   - memo_alias_reread: [GoptKillAliasesSym 1018ffa0, GoptOptimizeInstr 1005a7a0 L126-250]
///                        Promote a pointer base `P` -&gt; `PR` (`__restrict`) combined with re-reading
///                        or hoisting a load across a store through a distinct pointer (straight-line or across `if`).
///   - memo_store_fwd   : [GoptUpdateAvail 10059380 L42-60 &amp; L402-424, GdfInstrLiveDead 100a0490 L92-127]
///                        Local post-store forwarding `*(T*)p = v; ... use(*(T*)p)` -&gt; `use(v)` and
///                        post-store reload `*(T*)p = v; ... use(v)` -&gt; `use(*(T*)p)`.</summary>
public static partial class rcmemo {

    // =========================================================================
    // Public entry points
    // =========================================================================

    public static bool has_mem_ops(Src s) =>
        s.body.Any(l => l.Contains("*(") || l.Contains("memset("));

    public static Lst<(string, string, Alt)> alternatives(Src s) => alternatives(s, null);

    public static Lst<(string, string, Alt)> alternatives(Src s, string? familyFilter) {
        var M = new Lst<(string, string, Alt)>();
        if (Environment.GetEnvironmentVariable("RC_MEMOFORMS") == "0") return M;
        if (!has_mem_ops(s)) return M;

        bool want(string k) => string.IsNullOrEmpty(familyFilter) || familyFilter == "all" || familyFilter == k;
        if (want("hoist") || want("f1")) addHoistLoad(s, M);
        if (want("reread") || want("f2")) addRereadCfg(s, M);
        if (want("reorder") || want("f3")) addReorder(s, M);
        if (want("width") || want("f4")) addStoreWidth(s, M);
        if (want("alias") || want("f5")) addAliasReread(s, M);
        if (want("fwd") || want("f6")) addStoreFwd(s, M);
        return M;
    }

    // =========================================================================
    // Shared helpers & exact memory-address / non-aliasing analysis
    // =========================================================================

    static readonly Regex RX_DECL = new(@"^\s*(s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|__m128i?|P|PR)\s+(v\d+);$", RegexOptions.Compiled);
    static readonly Regex RX_PARAM = new(@"\b(s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|__m128i?|P|PR)\s+(a\d+)\b", RegexOptions.Compiled);
    static readonly Regex RX_FNCALL = new(@"\b(?!_mm_|cv\b|bc\b|np4\b|sizeof\b|if\b|while\b|for\b|switch\b|return\b|static_cast\b)([A-Za-z_]\w*)(?:<[^<>]+>)?\s*\(", RegexOptions.Compiled);
    static readonly Regex RX_IDENT = new(@"\b([va]\d+)\b", RegexOptions.Compiled);
    // Negative lookahead `(?![\w.])` prevents matching `v1` inside `v1.o`!
    static readonly Regex RX_MEM_LOAD = new(@"\*\((s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|__m128i?)\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.]))", RegexOptions.Compiled);
    static readonly Regex RX_STORE_LINE = new(@"^(\*\((s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|__m128i?)\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.]))) = (.+);$", RegexOptions.Compiled);
    static readonly Regex RX_LOAD_DEF = new(@"^(v\d+) = ((?:\(P\))?(\*\((s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|__m128i?)\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.]))));$", RegexOptions.Compiled);

    sealed record MemRef(string full, string ty, string @base, long off, int size);

    static int typeSize(string ty) => ty switch {
        "s1" or "u1" => 1,
        "s2" or "u2" => 2,
        "s4" or "u4" or "f4" => 4,
        "s8" or "u8" or "f8" or "P" or "PR" => 8,
        "__m128" or "__m128i" => 16,
        _ => 0,
    };

    static MemRef? parseMemRef(Match m) {
        string ty = m.Groups[1].Value;
        string b = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value;
        long off = m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0L;
        int sz = typeSize(ty);
        return sz > 0 ? new MemRef(m.Value, ty, b, off, sz) : null;
    }

    static MemRef? parseStoreLhs(string line, out string rhs) {
        rhs = "";
        var m = RX_STORE_LINE.Match(line);
        if (!m.Success) return null;
        string full = m.Groups[1].Value, ty = m.Groups[2].Value;
        string b = m.Groups[3].Success ? m.Groups[3].Value : m.Groups[5].Value;
        long off = m.Groups[4].Success ? long.Parse(m.Groups[4].Value) : 0L;
        rhs = m.Groups[6].Value;
        int sz = typeSize(ty);
        return sz > 0 ? new MemRef(full, ty, b, off, sz) : null;
    }

    /// <summary>True if two memory accesses are provably non-overlapping (disjoint offsets of same base).</summary>
    static bool provablyDisjoint(MemRef a, MemRef b) =>
        a.@base == b.@base && (a.off + a.size <= b.off || b.off + b.size <= a.off);

    /// <summary>True if statement `l` may write to memory that overlaps `target` (disjoint same-base store is safe).</summary>
    static bool mayAliasWrite(string l, MemRef target) {
        string t = l.Trim();
        if (t.Length == 0) return false;
        if (RX_FNCALL.IsMatch(t) || t.Contains("_Interlocked") || t.Contains("memset(") ||
            t.Contains("memcpy(") || t.Contains("memmove(") || t.StartsWith("((") ||
            t.StartsWith("_mm_store") || t.StartsWith("_mm_stream") || t.StartsWith("DAT_") ||
            (t.Contains("->") && !t.StartsWith("v")))
            return true;
        if (t.StartsWith("*(")) {
            var st = parseStoreLhs(t, out _);
            if (st is not null && provablyDisjoint(st, target)) return false;
            return true;
        }
        return false;
    }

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

    static bool isLoopOrJump(string l) {
        string t = l.Trim();
        return t.StartsWith("while ") || t.StartsWith("while(") || t.StartsWith("do ") || t.StartsWith("do{") ||
               t.StartsWith("for ") || t.StartsWith("for(") || t.StartsWith("switch ") || t.StartsWith("case ") ||
               t.StartsWith("default:") || t.StartsWith("goto ") || t.EndsWith(":") || t.EndsWith(": ;") ||
               t.StartsWith("} while");
    }

    static Dictionary<string, string> declTypes(Src s) {
        var d = new Dictionary<string, string>();
        foreach (string l in s.decl) {
            var m = RX_DECL.Match(l);
            if (m.Success) d[m.Groups[2].Value] = m.Groups[1].Value;
        }
        if (s.head.Count > 0) {
            foreach (Match m in RX_PARAM.Matches(s.head[^1])) d[m.Groups[2].Value] = m.Groups[1].Value;
        }
        return d;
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
        Regex.Replace(l, Regex.Escape(expr) + @"(?![A-Za-z0-9_.])", _ => rep);

    static bool containsExprBoundary(string l, string expr) =>
        Regex.IsMatch(l, Regex.Escape(expr) + @"(?![A-Za-z0-9_.])");

    static string stripStoreLhs(string line) {
        string t = line.TrimStart();
        if (!t.StartsWith("*(")) return line;
        int eq = line.IndexOf(" = ", StringComparison.Ordinal);
        return eq > 0 ? line[(eq + 3)..] : line;
    }

    static string replaceInRhsOnly(string line, string expr, string rep) {
        string t = line.TrimStart();
        if (!t.StartsWith("*(")) return replaceExprBoundary(line, expr, rep);
        int eq = line.IndexOf(" = ", StringComparison.Ordinal);
        if (eq < 0) return line;
        return line[..(eq + 3)] + replaceExprBoundary(line[(eq + 3)..], expr, rep);
    }

    static string freshVar(Src s, string prefix = "vm") {
        var used = new HashSet<string>();
        foreach (string l in s.decl.Concat(s.body))
            foreach (Match m in Regex.Matches(l, @"\b([A-Za-z_]\w*)\b")) used.Add(m.Value);
        for (int k = 1; ; k++) {
            string cand = prefix + k;
            if (!used.Contains(cand)) return cand;
        }
    }

    static string shortLabel(string s, int max = 32) => s.Length <= max ? s : s[..max] + "..";

    static void cleanupDeadDecl(Src o, string v) {
        if (!o.body.Any(l => hasVar(l, v))) {
            for (int i = o.decl.Count - 1; i >= 0; i--) {
                if (Regex.IsMatch(o.decl[i], $@"^\s*(?:__m128i?|\w+)\s+{Regex.Escape(v)};$")) {
                    o.decl.RemoveAt(i);
                    break;
                }
            }
        }
    }

    static int[] braceDepths(Lst<string> body) {
        var d = new int[body.Count];
        int cur = 0;
        for (int i = 0; i < body.Count; i++) {
            string t = body[i].Trim();
            if (t.StartsWith("}")) cur = Math.Max(0, cur - 1);
            d[i] = cur;
            if (t.EndsWith("{")) cur++;
        }
        return d;
    }

    static bool canInsertBefore(Lst<string> body, int i) {
        if (i < 0 || i >= body.Count) return false;
        string t = body[i].Trim();
        if (t.StartsWith("}") || t.StartsWith("case ") || t.StartsWith("default:")) return false;
        if (i > 0 && body[i - 1].Trim() is "do" or "else") return false;
        return true;
    }

    /// <summary>True if a load at match position `pos` in an `if (...)` header is unconditionally evaluated (not behind `&&`, `||`, or `?`).</summary>
    static bool isUnconditionalInIf(string line, int pos) {
        string prefix = line[..pos];
        return !prefix.Contains("&&") && !prefix.Contains("||") && !prefix.Contains("?");
    }

    // =========================================================================
    // 1. memo_hoist_load (Gap 1: reverse of rcalt.reread across straight-line,
    //    disjoint same-base stores, and pure if/else blocks, including `if` heads)
    //    [GoptCommonSubExpression 101565b0 L66-123, GoptUpdateAvail 10059380]
    // =========================================================================

    sealed record HoistRun(MemRef mem, int startIdx, int endIdx, int count, bool crossedStoreOrIf);

    static void addHoistLoad(Src s, Lst<(string, string, Alt)> M) {
        var depths = braceDepths(s.body);
        var types = declTypes(s);
        var best = new Dictionary<string, HoistRun>();
        int n = s.body.Count;

        for (int i = 0; i < n; i++) {
            bool isIfHead = s.body[i].TrimStart().StartsWith("if (");
            if (!isStraight(s.body[i]) && !isIfHead) continue;
            if (!canInsertBefore(s.body, i)) continue;
            string scan0 = stripStoreLhs(s.body[i]);
            int d0 = depths[i];
            foreach (Match m in RX_MEM_LOAD.Matches(scan0)) {
                if (isIfHead && !isUnconditionalInIf(scan0, m.Index)) continue;
                var mr = parseMemRef(m);
                if (mr is null) continue;
                // Base must be a pointer or scalar integer (not a struct!)
                if (!types.TryGetValue(mr.@base, out string? bty) || bty is not ("P" or "PR" or "s8" or "u8")) continue;
                int cnt = 0, last = i;
                bool crossed = false;
                for (int j = i; j < n; j++) {
                    if (j > i) {
                        if (depths[j] < d0) break;
                        if (isLoopOrJump(s.body[j])) break;
                        string prev = s.body[j - 1];
                        if (writesVar(prev, mr.@base)) break;
                        if (mayAliasWrite(prev, mr)) break;
                        if (prev.TrimStart().StartsWith("*(") || s.body[j].TrimStart().StartsWith("if ") || s.body[j].TrimStart().StartsWith("} else"))
                            crossed = true;
                    }
                    var stj = parseStoreLhs(s.body[j], out _);
                    if (stj is not null && !provablyDisjoint(stj, mr)) {
                        string sj0 = stripStoreLhs(s.body[j]);
                        int c0 = Regex.Matches(sj0, Regex.Escape(mr.full) + @"(?![A-Za-z0-9_.])").Count;
                        if (c0 > 0) { cnt += c0; last = j; }
                        break;
                    }
                    string sj = stripStoreLhs(s.body[j]);
                    int c = Regex.Matches(sj, Regex.Escape(mr.full) + @"(?![A-Za-z0-9_.])").Count;
                    if (c > 0) { cnt += c; last = j; }
                }
                if (cnt >= 2 && (!best.TryGetValue(mr.full, out var prevRun) || cnt > prevRun.count))
                    best[mr.full] = new HoistRun(mr, i, last, cnt, crossed);
            }
        }

        var top = best.Values.OrderByDescending(r => r.count).Take(6).ToList();
        foreach (var run in top) {
            var r = run;
            M.Add(("memo_hoist_load", $"hoist {shortLabel(r.mem.full, 26)} ({r.count}x{(r.crossedStoreOrIf ? ", x-st/if" : "")})",
                q => applyHoistLoad(q, r)));
        }
        if (top.Count >= 2) {
            var batch = top.Take(4).ToList();
            M.Add(("memo_hoist_load", $"hoist top {batch.Count} repeated loads", q => {
                var o = q.copy(); bool any = false;
                foreach (var r in batch.OrderByDescending(z => z.startIdx)) {
                    var nxt = applyHoistLoad(o, r);
                    if (nxt is not null) { o = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
    }

    static Src? applyHoistLoad(Src s, HoistRun r) {
        if (r.startIdx < 0 || r.endIdx >= s.body.Count) return null;
        var o = s.copy();
        string nv = freshVar(o, "vh");
        o.decl.Add($"{r.mem.ty} {nv};");
        int rep = 0;
        for (int k = r.startIdx; k <= r.endIdx; k++) {
            string sj = stripStoreLhs(o.body[k]);
            if (containsExprBoundary(sj, r.mem.full)) {
                o.body[k] = replaceInRhsOnly(o.body[k], r.mem.full, nv);
                rep++;
            }
        }
        if (rep < 1) return null;
        o.body.Insert(r.startIdx, $"{nv} = {r.mem.full};");
        return o;
    }

    // =========================================================================
    // 2. memo_reread_cfg (Gap 2: cross-branch / post-if re-read of loaded vars
    //    where rcalt.reread.cs stops at `!straight(l)`)
    //    [GoptCommonSubExpression 101565b0 L66-123, GoptOptimizeInstr 1005a7a0]
    // =========================================================================

    static void addRereadCfg(Src s, Lst<(string, string, Alt)> M) {
        var depths = braceDepths(s.body);
        var cands = new List<(int defIdx, string v, string loadExpr, MemRef mr, List<int> allUses, List<int> postBranchUses)>();

        for (int i = 0; i < s.body.Count; i++) {
            var m = RX_LOAD_DEF.Match(s.body[i]);
            if (!m.Success) continue;
            string v = m.Groups[1].Value, loadExpr = m.Groups[2].Value;
            var mm = RX_MEM_LOAD.Match(m.Groups[3].Value);
            if (!mm.Success || parseMemRef(mm) is not { } mr) continue;
            if (v == mr.@base || isAddrTaken(s, v)) continue;
            if (s.body.Count(l => writesVar(l, v)) != 1) continue;
            if (Enumerable.Range(0, i).Any(k => hasVar(s.body[k], v))) continue;

            int d0 = depths[i];
            bool sawBranch = false, ok = true;
            var allU = new List<int>();
            var postU = new List<int>();
            for (int j = i + 1; j < s.body.Count; j++) {
                if (depths[j] < d0) {
                    if (Enumerable.Range(j, s.body.Count - j).Any(k => hasVar(s.body[k], v))) ok = false;
                    break;
                }
                if (isLoopOrJump(s.body[j])) {
                    if (Enumerable.Range(j, s.body.Count - j).Any(k => hasVar(s.body[k], v))) ok = false;
                    break;
                }
                string lj = s.body[j];
                if (lj.TrimStart().StartsWith("if ") || lj.TrimStart().StartsWith("if(") || lj.TrimStart().StartsWith("} else"))
                    sawBranch = true;
                if (hasVar(lj, v)) {
                    allU.Add(j);
                    if (sawBranch) postU.Add(j);
                }
                if (writesVar(lj, mr.@base) || mayAliasWrite(lj, mr)) {
                    if (Enumerable.Range(j + 1, s.body.Count - (j + 1)).Any(k => hasVar(s.body[k], v))) ok = false;
                    break;
                }
            }
            if (!ok || !sawBranch || postU.Count == 0 || allU.Count > 10) continue;
            cands.Add((i, v, loadExpr, mr, allU, postU));
        }

        foreach (var c in cands.Take(6)) {
            var x = c;
            M.Add(("memo_reread_cfg", $"reread {x.v} across if ({x.allUses.Count}u)", q => {
                if (x.defIdx >= q.body.Count || q.body[x.defIdx] != $"{x.v} = {x.loadExpr};") return null;
                var o = q.copy();
                foreach (int u in x.allUses) o.body[u] = replaceVar(o.body[u], x.v, $"({x.loadExpr})");
                o.body.RemoveAt(x.defIdx);
                cleanupDeadDecl(o, x.v);
                return o;
            }));
            if (x.postBranchUses.Count < x.allUses.Count) {
                M.Add(("memo_reread_cfg", $"reread {x.v} after branch ({x.postBranchUses.Count}u)", q => {
                    if (x.defIdx >= q.body.Count || q.body[x.defIdx] != $"{x.v} = {x.loadExpr};") return null;
                    var o = q.copy();
                    foreach (int u in x.postBranchUses) o.body[u] = replaceVar(o.body[u], x.v, $"({x.loadExpr})");
                    return o;
                }));
            }
        }
        if (cands.Count >= 2) {
            var allC = cands.Take(6).ToList();
            M.Add(("memo_reread_cfg", $"reread all cross-if vars ({allC.Count})", q => {
                var o = q.copy(); bool any = false;
                foreach (var x in allC.OrderByDescending(z => z.defIdx)) {
                    int di = o.body.FindIndex(l => l == $"{x.v} = {x.loadExpr};");
                    if (di < 0) continue;
                    for (int k = di + 1; k < o.body.Count; k++)
                        if (hasVar(o.body[k], x.v)) o.body[k] = replaceVar(o.body[k], x.v, $"({x.loadExpr})");
                    o.body.RemoveAt(di);
                    cleanupDeadDecl(o, x.v);
                    any = true;
                }
                return any ? o : null;
            }));
        }
    }

    // =========================================================================
    // 3. memo_reorder (Gap 4: swap adjacent provably non-aliasing store/load,
    //    2-store hoist, or store/store pairs)
    //    [GoptUpdateAvail 10059380 L89-257, GoptKillAliasesSym 1018ffa0, ItfUseInRange 1016da30]
    // =========================================================================

    static void addReorder(Src s, Lst<(string, string, Alt)> M) {
        var swaps = new List<(int idx, int span, string desc)>();
        for (int i = 0; i + 1 < s.body.Count; i++) {
            string l1 = s.body[i], l2 = s.body[i + 1];
            if (!isStraight(l1) || !isStraight(l2)) continue;
            if (RX_FNCALL.IsMatch(l1) || RX_FNCALL.IsMatch(l2)) continue;

            var st1 = parseStoreLhs(l1, out _);
            var ld2m = RX_LOAD_DEF.Match(l2);
            if (st1 is not null && ld2m.Success) {
                string v2 = ld2m.Groups[1].Value;
                var m2 = RX_MEM_LOAD.Match(ld2m.Groups[3].Value);
                if (m2.Success && parseMemRef(m2) is { } mr2 && provablyDisjoint(st1, mr2)) {
                    if (!hasVar(l1, v2) && !writesVar(l1, mr2.@base))
                        swaps.Add((i, 1, $"hoist load {v2} above store {st1.@base}+{st1.off}"));
                }
                continue;
            }

            var ld1m = RX_LOAD_DEF.Match(l1);
            var st2 = parseStoreLhs(l2, out string rhs2);
            if (ld1m.Success && st2 is not null) {
                string v1 = ld1m.Groups[1].Value;
                var m1 = RX_MEM_LOAD.Match(ld1m.Groups[3].Value);
                if (m1.Success && parseMemRef(m1) is { } mr1 && provablyDisjoint(mr1, st2)) {
                    if (!hasVar(l2, v1) && !writesVar(l2, mr1.@base))
                        swaps.Add((i, 1, $"sink load {v1} below store {st2.@base}+{st2.off}"));
                }
                continue;
            }

            if (st1 is not null && st2 is not null && provablyDisjoint(st1, st2)) {
                if (!containsExprBoundary(rhs2, st1.full))
                    swaps.Add((i, 1, $"swap stores {st1.@base}+{st1.off} / +{st2.off}"));
                // 2-store hoist: `store1; store2; load;` -> `load; store1; store2;`
                if (i + 2 < s.body.Count && isStraight(s.body[i + 2]) && !RX_FNCALL.IsMatch(s.body[i + 2])) {
                    var ld3m = RX_LOAD_DEF.Match(s.body[i + 2]);
                    if (ld3m.Success) {
                        string v3 = ld3m.Groups[1].Value;
                        var m3 = RX_MEM_LOAD.Match(ld3m.Groups[3].Value);
                        if (m3.Success && parseMemRef(m3) is { } mr3 &&
                            provablyDisjoint(st1, mr3) && provablyDisjoint(st2, mr3) &&
                            !hasVar(l1, v3) && !hasVar(l2, v3) &&
                            !writesVar(l1, mr3.@base) && !writesVar(l2, mr3.@base))
                            swaps.Add((i, 2, $"hoist load {v3} above 2 stores on {mr3.@base}"));
                    }
                }
            }
        }

        foreach (var sw in swaps.Take(8)) {
            var x = sw;
            if (x.span == 1) {
                string orig1 = s.body[x.idx], orig2 = s.body[x.idx + 1];
                M.Add(("memo_reorder", x.desc, q => {
                    if (x.idx + 1 >= q.body.Count || q.body[x.idx] != orig1 || q.body[x.idx + 1] != orig2) return null;
                    var o = q.copy();
                    (o.body[x.idx], o.body[x.idx + 1]) = (o.body[x.idx + 1], o.body[x.idx]);
                    return o;
                }));
            } else {
                string o0 = s.body[x.idx], o1 = s.body[x.idx + 1], o2 = s.body[x.idx + 2];
                M.Add(("memo_reorder", x.desc, q => {
                    if (x.idx + 2 >= q.body.Count || q.body[x.idx] != o0 || q.body[x.idx + 1] != o1 || q.body[x.idx + 2] != o2) return null;
                    var o = q.copy();
                    o.body[x.idx] = o2; o.body[x.idx + 1] = o0; o.body[x.idx + 2] = o1;
                    return o;
                }));
            }
        }
    }

    // =========================================================================
    // 4. memo_store_width (Gap 7: split/merge 8B <-> 2x4B zero/copy stores & memset)
    //    [GdfInstrLiveDead 100a0490 L130-138 & L418-439]
    // =========================================================================

    static readonly Regex RX_ZERO8 = new(@"^\*\((s8|u8)\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.])) = 0u?i64;$", RegexOptions.Compiled);
    static readonly Regex RX_ZERO4 = new(@"^\*\((s4|u4|f4)\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.])) = (?:0u?|0\.0f);$", RegexOptions.Compiled);
    static readonly Regex RX_COPY8 = new(@"^\*\((s8|u8)\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.])) = \*\(\1\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.]));$", RegexOptions.Compiled);
    static readonly Regex RX_COPY4 = new(@"^\*\((s4|u4|f4)\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.])) = \*\(\1\*\)(?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.]));$", RegexOptions.Compiled);
    static readonly Regex RX_MEMSET_Z = new(@"^memset\(\(void\*\)\((?:\(\(s8\)([va]\d+) \+ (-?\d+)i64\)|\(s8\)([va]\d+)(?![\w.]))\), \(int\)\(?0\)?, \((?:unsigned __int64|size_t)\)\(?(8|16)(?:ui64|i64)?\)?\);$", RegexOptions.Compiled);

    static string addrExpr(string b, long off) => off == 0 ? $"(s8){b}" : $"((s8){b} + {off}i64)";

    static void addStoreWidth(Src s, Lst<(string, string, Alt)> M) {
        // 4a. Split 8B zero store -> two 4B zero stores
        var z8 = new List<(int idx, string b, long off)>();
        for (int i = 0; i < s.body.Count; i++) {
            var m = RX_ZERO8.Match(s.body[i]);
            if (!m.Success) continue;
            string b = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value;
            long off = m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0L;
            z8.Add((i, b, off));
        }
        if (z8.Count > 0) {
            M.Add(("memo_store_width", $"split all 8B zero stores ({z8.Count}) -> 2x4B", q => {
                var o = q.copy(); bool any = false;
                for (int i = o.body.Count - 1; i >= 0; i--) {
                    var m = RX_ZERO8.Match(o.body[i]);
                    if (!m.Success) continue;
                    string b = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value;
                    long off = m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0L;
                    o.body[i] = $"*(s4*){addrExpr(b, off)} = 0;";
                    o.body.Insert(i + 1, $"*(s4*){addrExpr(b, off + 4)} = 0;");
                    any = true;
                }
                return any ? o : null;
            }));
            foreach (var it in z8.Take(4)) {
                var x = it;
                string orig = s.body[x.idx];
                M.Add(("memo_store_width", $"split 8B zero {x.b}+{x.off} -> 2x4B", q => {
                    if (x.idx >= q.body.Count || q.body[x.idx] != orig) return null;
                    var o = q.copy();
                    o.body[x.idx] = $"*(s4*){addrExpr(x.b, x.off)} = 0;";
                    o.body.Insert(x.idx + 1, $"*(s4*){addrExpr(x.b, x.off + 4)} = 0;");
                    return o;
                }));
            }
        }

        // 4b. Merge adjacent 4B zero stores (`b+K` & `b+K+4`) -> one 8B zero store
        var z4Pairs = new List<(int i1, int i2, string b, long lo)>();
        for (int i = 0; i + 1 < s.body.Count; i++) {
            var m1 = RX_ZERO4.Match(s.body[i]);
            var m2 = RX_ZERO4.Match(s.body[i + 1]);
            if (!m1.Success || !m2.Success) continue;
            string b1 = m1.Groups[2].Success ? m1.Groups[2].Value : m1.Groups[4].Value;
            long o1 = m1.Groups[3].Success ? long.Parse(m1.Groups[3].Value) : 0L;
            string b2 = m2.Groups[2].Success ? m2.Groups[2].Value : m2.Groups[4].Value;
            long o2 = m2.Groups[3].Success ? long.Parse(m2.Groups[3].Value) : 0L;
            if (b1 == b2 && Math.Abs(o1 - o2) == 4)
                z4Pairs.Add((i, i + 1, b1, Math.Min(o1, o2)));
        }
        foreach (var p in z4Pairs.Take(4)) {
            var x = p;
            string orig1 = s.body[x.i1], orig2 = s.body[x.i2];
            M.Add(("memo_store_width", $"merge 2x4B zero {x.b}+{x.lo} -> 8B", q => {
                if (x.i2 >= q.body.Count || q.body[x.i1] != orig1 || q.body[x.i2] != orig2) return null;
                var o = q.copy();
                o.body[x.i1] = $"*(s8*){addrExpr(x.b, x.lo)} = 0i64;";
                o.body.RemoveAt(x.i2);
                return o;
            }));
        }

        // 4c. Split 8B copy -> two 4B copies
        var c8 = new List<(int idx, string db, long doff, string sb, long soff)>();
        for (int i = 0; i < s.body.Count; i++) {
            var m = RX_COPY8.Match(s.body[i]);
            if (!m.Success) continue;
            string db = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value;
            long doff = m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0L;
            string sb = m.Groups[5].Success ? m.Groups[5].Value : m.Groups[7].Value;
            long soff = m.Groups[6].Success ? long.Parse(m.Groups[6].Value) : 0L;
            if (db == sb && Math.Abs(doff - soff) < 8) continue;
            c8.Add((i, db, doff, sb, soff));
        }
        if (c8.Count > 0) {
            M.Add(("memo_store_width", $"split all 8B copies ({c8.Count}) -> 2x4B", q => {
                var o = q.copy(); bool any = false;
                for (int i = o.body.Count - 1; i >= 0; i--) {
                    var m = RX_COPY8.Match(o.body[i]);
                    if (!m.Success) continue;
                    string db = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value;
                    long doff = m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0L;
                    string sb = m.Groups[5].Success ? m.Groups[5].Value : m.Groups[7].Value;
                    long soff = m.Groups[6].Success ? long.Parse(m.Groups[6].Value) : 0L;
                    if (db == sb && Math.Abs(doff - soff) < 8) continue;
                    o.body[i] = $"*(s4*){addrExpr(db, doff)} = *(s4*){addrExpr(sb, soff)};";
                    o.body.Insert(i + 1, $"*(s4*){addrExpr(db, doff + 4)} = *(s4*){addrExpr(sb, soff + 4)};");
                    any = true;
                }
                return any ? o : null;
            }));
        }

        // 4d. Merge adjacent 4B copies (`d+K=s+K; d+K+4=s+K+4;`) -> one 8B copy
        var c4Pairs = new List<(int i1, int i2, string db, long dlo, string sb, long slo)>();
        for (int i = 0; i + 1 < s.body.Count; i++) {
            var m1 = RX_COPY4.Match(s.body[i]);
            var m2 = RX_COPY4.Match(s.body[i + 1]);
            if (!m1.Success || !m2.Success) continue;
            string db1 = m1.Groups[2].Success ? m1.Groups[2].Value : m1.Groups[4].Value;
            long do1 = m1.Groups[3].Success ? long.Parse(m1.Groups[3].Value) : 0L;
            string sb1 = m1.Groups[5].Success ? m1.Groups[5].Value : m1.Groups[7].Value;
            long so1 = m1.Groups[6].Success ? long.Parse(m1.Groups[6].Value) : 0L;
            string db2 = m2.Groups[2].Success ? m2.Groups[2].Value : m2.Groups[4].Value;
            long do2 = m2.Groups[3].Success ? long.Parse(m2.Groups[3].Value) : 0L;
            string sb2 = m2.Groups[5].Success ? m2.Groups[5].Value : m2.Groups[7].Value;
            long so2 = m2.Groups[6].Success ? long.Parse(m2.Groups[6].Value) : 0L;
            if (db1 == db2 && sb1 == sb2 && do2 - do1 == 4 && so2 - so1 == 4 && !(db1 == sb1 && Math.Abs(do1 - so1) < 8))
                c4Pairs.Add((i, i + 1, db1, do1, sb1, so1));
        }
        foreach (var cp in c4Pairs.Take(4)) {
            var x = cp;
            string orig1 = s.body[x.i1], orig2 = s.body[x.i2];
            M.Add(("memo_store_width", $"merge 2x4B copy {x.db}+{x.dlo} -> 8B", q => {
                if (x.i2 >= q.body.Count || q.body[x.i1] != orig1 || q.body[x.i2] != orig2) return null;
                var o = q.copy();
                o.body[x.i1] = $"*(s8*){addrExpr(x.db, x.dlo)} = *(s8*){addrExpr(x.sb, x.slo)};";
                o.body.RemoveAt(x.i2);
                return o;
            }));
        }

        // 4e. Split 8B/16B memset(..., 0, 8/16) -> explicit 8B zero stores
        for (int i = 0; i < s.body.Count; i++) {
            var m = RX_MEMSET_Z.Match(s.body[i]);
            if (!m.Success) continue;
            string b = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Value;
            long off = m.Groups[2].Success ? long.Parse(m.Groups[2].Value) : 0L;
            int bytes = int.Parse(m.Groups[4].Value);
            int idx0 = i;
            string orig = s.body[i];
            M.Add(("memo_store_width", $"unroll memset {bytes}B on {b}+{off}", q => {
                if (idx0 >= q.body.Count || q.body[idx0] != orig) return null;
                var o = q.copy();
                o.body[idx0] = $"*(s8*){addrExpr(b, off)} = 0i64;";
                if (bytes == 16) o.body.Insert(idx0 + 1, $"*(s8*){addrExpr(b, off + 8)} = 0i64;");
                return o;
            }));
        }
    }

    // =========================================================================
    // 5. memo_alias_reread (Gap 5: promote `P` -> `PR` (`__restrict`) combined
    //    with re-reading OR hoisting a load across a store through a distinct ptr)
    //    [GoptKillAliasesSym 1018ffa0, GoptOptimizeInstr 1005a7a0 L126-250]
    // =========================================================================

    static void addAliasReread(Src s, Lst<(string, string, Alt)> M) {
        var types = declTypes(s);
        var depths = braceDepths(s.body);
        var hits = new List<(int defIdx, string v, string loadExpr, string b, string b2, List<int> uses)>();

        for (int i = 0; i < s.body.Count; i++) {
            var m = RX_LOAD_DEF.Match(s.body[i]);
            if (!m.Success) continue;
            string v = m.Groups[1].Value, loadExpr = m.Groups[2].Value;
            var mm = RX_MEM_LOAD.Match(m.Groups[3].Value);
            if (!mm.Success || parseMemRef(mm) is not { } mr) continue;
            if (types.GetValueOrDefault(mr.@base) != "P" || isAddrTaken(s, v)) continue;
            if (s.body.Count(l => writesVar(l, v)) != 1) continue;
            if (Enumerable.Range(0, i).Any(k => hasVar(s.body[k], v))) continue;

            int d0 = depths[i];
            string? otherBase = null;
            var uses = new List<int>();
            bool ok = true;
            for (int j = i + 1; j < s.body.Count; j++) {
                if (depths[j] < d0 || isLoopOrJump(s.body[j])) {
                    if (Enumerable.Range(j, s.body.Count - j).Any(k => hasVar(s.body[k], v))) ok = false;
                    break;
                }
                string lj = s.body[j];
                if (hasVar(lj, v)) uses.Add(j);
                if (writesVar(lj, mr.@base) || RX_FNCALL.IsMatch(lj)) {
                    if (Enumerable.Range(j + 1, s.body.Count - (j + 1)).Any(k => hasVar(s.body[k], v))) ok = false;
                    break;
                }
                var st = parseStoreLhs(lj, out _);
                if (st is not null) {
                    if (st.@base == mr.@base && !provablyDisjoint(st, mr)) {
                        if (Enumerable.Range(j + 1, s.body.Count - (j + 1)).Any(k => hasVar(s.body[k], v))) ok = false;
                        break;
                    }
                    if (st.@base != mr.@base && types.GetValueOrDefault(st.@base) is "P" or "PR")
                        otherBase ??= st.@base;
                }
            }
            if (!ok || otherBase is null || uses.Count == 0 || uses.Count > 10) continue;
            hits.Add((i, v, loadExpr, mr.@base, otherBase, uses));
        }

        foreach (var h in hits.Take(6)) {
            var x = h;
            M.Add(("memo_alias_reread", $"PR {x.b} + reread {x.v} across *{x.b2}", q => {
                var o = rcalt.unaliased(x.b)(q);
                if (o is null) return null;
                int di = o.body.FindIndex(l => l == $"{x.v} = {x.loadExpr};");
                if (di < 0) return null;
                foreach (int u in x.uses) {
                    if (u < o.body.Count) o.body[u] = replaceVar(o.body[u], x.v, $"({x.loadExpr})");
                }
                o.body.RemoveAt(di);
                cleanupDeadDecl(o, x.v);
                return o;
            }));
        }

        // Also: PR b + hoist repeated load `*(T*)(b+K)` across a store through a distinct pointer `b2`!
        var hoistAlias = new Dictionary<string, (MemRef mr, int start, int end, int cnt, string b2)>();
        for (int i = 0; i < s.body.Count; i++) {
            if (!isStraight(s.body[i])) continue;
            string scan0 = stripStoreLhs(s.body[i]);
            int d0 = depths[i];
            foreach (Match m in RX_MEM_LOAD.Matches(scan0)) {
                var mr = parseMemRef(m);
                if (mr is null || types.GetValueOrDefault(mr.@base) != "P") continue;
                int cnt = 0, last = i;
                string? otherBase = null;
                for (int j = i; j < s.body.Count; j++) {
                    if (j > i) {
                        if (depths[j] < d0 || isLoopOrJump(s.body[j])) break;
                        string prev = s.body[j - 1];
                        if (writesVar(prev, mr.@base) || RX_FNCALL.IsMatch(prev)) break;
                        var st = parseStoreLhs(prev, out _);
                        if (st is not null) {
                            if (st.@base == mr.@base && !provablyDisjoint(st, mr)) break;
                            if (st.@base != mr.@base && types.GetValueOrDefault(st.@base) is "P" or "PR")
                                otherBase ??= st.@base;
                            else if (st.@base != mr.@base) break;
                        } else if (prev.TrimStart().StartsWith("*(") || prev.Contains("_mm_store") || prev.Contains("_Interlocked")) break;
                    }
                    string sj = stripStoreLhs(s.body[j]);
                    int c = Regex.Matches(sj, Regex.Escape(mr.full) + @"(?![A-Za-z0-9_.])").Count;
                    if (c > 0) { cnt += c; last = j; }
                }
                if (cnt >= 2 && otherBase is not null &&
                    (!hoistAlias.TryGetValue(mr.full, out var prevH) || cnt > prevH.cnt))
                    hoistAlias[mr.full] = (mr, i, last, cnt, otherBase);
            }
        }
        foreach (var ha in hoistAlias.Values.OrderByDescending(x => x.cnt).Take(4)) {
            var x = ha;
            M.Add(("memo_alias_reread", $"PR {x.mr.@base} + hoist {shortLabel(x.mr.full, 20)} across *{x.b2}", q => {
                var o = rcalt.unaliased(x.mr.@base)(q);
                if (o is null || x.start >= o.body.Count || x.end >= o.body.Count) return null;
                string nv = freshVar(o, "va");
                o.decl.Add($"{x.mr.ty} {nv};");
                int rep = 0;
                for (int k = x.start; k <= x.end; k++) {
                    string sj = stripStoreLhs(o.body[k]);
                    if (containsExprBoundary(sj, x.mr.full)) {
                        o.body[k] = replaceInRhsOnly(o.body[k], x.mr.full, nv);
                        rep++;
                    }
                }
                if (rep < 2) return null;
                o.body.Insert(x.start, $"{nv} = {x.mr.full};");
                return o;
            }));
        }
    }

    // =========================================================================
    // 6. memo_store_fwd (Gap 3: local post-store forwarding & post-store reload)
    //    [GoptUpdateAvail 10059380 L42-60 & L402-424, GdfInstrLiveDead 100a0490 L92-127]
    // =========================================================================

    static void addStoreFwd(Src s, Lst<(string, string, Alt)> M) {
        var types = declTypes(s);
        var depths = braceDepths(s.body);
        var fwdCands = new List<(int stIdx, MemRef mr, string valExpr, List<int> readLines)>();
        var relCands = new List<(int stIdx, MemRef mr, string v, string vTy, List<int> useLines)>();
        int n = s.body.Count;

        for (int i = 0; i < n; i++) {
            var mr = parseStoreLhs(s.body[i], out string rhs);
            if (mr is null) continue;
            string rTrim = rhs.Trim();
            var mVar = Regex.Match(rTrim, @"^(?:\((?:s1|u1|s2|u2|s4|u4|s8|u8|f4|f8)\))?([va]\d+)$");
            bool isConst = Regex.IsMatch(rTrim, @"^-?\d+(?:\.\d+)?(?:u|f|i64|ui64)?$");
            if (!mVar.Success && !isConst) continue;
            string vName = mVar.Success ? mVar.Groups[1].Value : "";

            int d0 = depths[i];
            var readLines = new List<int>();
            var useLines = new List<int>();
            for (int j = i + 1; j < n; j++) {
                if (depths[j] < d0 || isLoopOrJump(s.body[j])) break;
                string lj = s.body[j];
                string sj = stripStoreLhs(lj);
                if (containsExprBoundary(sj, mr.full)) readLines.Add(j);
                if (mVar.Success && rTrim == vName && hasVar(sj, vName) && !lj.StartsWith(vName + " = ")) useLines.Add(j);
                if (writesVar(lj, mr.@base) || mayAliasWrite(lj, mr)) break;
                if (mVar.Success && writesVar(lj, vName)) break;
            }
            if (readLines.Count > 0)
                fwdCands.Add((i, mr, rTrim, readLines));
            if (mVar.Success && rTrim == vName && useLines.Count > 0 && types.TryGetValue(vName, out string? vty) && typeSize(vty) == mr.size)
                relCands.Add((i, mr, vName, vty, useLines));
        }

        foreach (var fc in fwdCands.Take(4)) {
            var x = fc;
            M.Add(("memo_store_fwd", $"fwd {shortLabel(x.mr.full, 22)} -> {x.valExpr} ({x.readLines.Count}u)", q => {
                var o = q.copy(); bool any = false;
                foreach (int u in x.readLines) {
                    if (u >= o.body.Count) continue;
                    string nxt = replaceInRhsOnly(o.body[u], x.mr.full, $"(({x.mr.ty}){x.valExpr})");
                    if (nxt != o.body[u]) { o.body[u] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
        foreach (var rc in relCands.Take(4)) {
            var x = rc;
            M.Add(("memo_store_fwd", $"reload {x.v} from {shortLabel(x.mr.full, 22)} ({x.useLines.Count}u)", q => {
                var o = q.copy(); bool any = false;
                foreach (int u in x.useLines) {
                    if (u >= o.body.Count) continue;
                    string rep = x.vTy == x.mr.ty ? x.mr.full : $"(({x.vTy}){x.mr.full})";
                    string nxt = replaceVar(o.body[u], x.v, rep);
                    if (nxt != o.body[u]) { o.body[u] = nxt; any = true; }
                }
                return any ? o : null;
            }));
        }
    }
}
