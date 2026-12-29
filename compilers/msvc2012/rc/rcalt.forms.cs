/// <summary>rcalt.forms: general C++ forms missing in the reader, each grounded in a c2.dll routine and
/// matching its target statements by content (never by line number) so steps compose cleanly in sweep.
///
/// Forms included:
///   1. frame_tail / unbuild  [StackPack::colorElemental 10052ec0 / MdmFrameAlloc 1008f910 / LoMBAssign 10045f80]
///        (a) Split a monolithic frame struct `struct { ... char xK[N]; tail... } vF;` at a padding gap (N >= 16),
///            dropping the gap and emitting tail fields as loose locals (restoring home-area slots).
///        (b) Inverse of `rcagg.built`: flatten single-copy local `U_v*` structs (`v.oK = rhs; *(U_v*)dst = v;`)
///            into direct member stores (individually and all-at-once), plus combined with `frame_tail` when both
///            appear together so the frame hits exact size in one step.
///   2. shrink_agg            [MdmFrameAlloc 1008f910 / StackPack::colorElemental 10052ec0]
///        (a) Shrink oversized `union U_v* { ... char all[N]; }` down to ceil8(maxFieldEnd) when `all[N]` exceeds
///            all accessed members.
///        (b) Drop trailing padding `char pK[M];` on `struct U_v*`, and unwrap single-field padded
///            `struct U_v* { T o0; char pK[M]; }` back to a plain scalar `T v;`.
///   3. unreduce_loop         [LoptIvStrengthReduce 100e1bc0 / LoptUnrollLoop 100e26f0]
///        Undo strength reduction in a counted `while (i < n)` pointer-delta loop (`p = base; i = 0; while (i < n)
///        { d = other - base; ... *(T*)(p_or_inner + d + k); ... p += S; i++; }`) back into an indexed `for` loop
///        using `base + (s8)i * S` and `other + (s8)i * S`, allowing LoptUnrollLoop to unroll and LoptIvStrengthReduce
///        to re-derive exact induction variables.
///   4. volatile_mask64       [LoLowerTuple 100450e0 / CmdIdentifyImmedCandidates 10067bc0 / GrgRewriteImmedAsReg 10188c00]
///        Rewrite `*(s8*)p = *(s8*)p & 4294967295i64;` to `*(volatile u8*)p &= 4294967295ui64;` (or combine with an
///        adjacent `| X`) so LoLowerTuple keeps `mov reg, 0xffffffff; and qword [p], reg` instead of narrowing to a
///        32-bit zero store to `[p+4]`.
///   5. global_base           [AddrModes 10062620 / GoptCse 1005a810]
///        Express nearby `extern "C" char DAT_HEX[];` globals (within 0x1000 B) as offsets from the lowest cluster
///        global so AddrModes shares a single RIP-relative base register.
/// </summary>
public static partial class rcalt {
    static readonly Rx MONO_FRAME = re.compile(@"^struct \{ (.+) \} (v\d+);$");
    static readonly Rx FRAME_PAD = re.compile(@"^char (x\d+)\[(\d+)\]$");
    static readonly Rx FRAME_FIELD = re.compile(@"^(.+?)\s+(mv\d+)((?:\[\d+\])*)$");
    static readonly Rx UV_COPY_TO = re.compile(@"^\*\((U_v\d+)\*\)(.+) = (v\d+);$");
    static readonly Rx UV_FIELD_SET = re.compile(@"^(v\d+)\.o(\d+) = (?!=)(.+);$");
    static readonly Rx UNION_HEAD = re.compile(@"^union (?:__declspec\(align\(\d+\)\) )?(U_v\d+) \{ (.+) char all\[(\d+)\]; \};$");
    static readonly Rx UNION_MEM = re.compile(@"\bm(\d+)_(\d+)_(\d+)\b");
    static readonly Rx STRUCT_TAIL_PAD = re.compile(@"^struct (?:__declspec\(align\(\d+\)\) )?(U_v\d+) \{ (.+?); char p(\d+)\[(\d+)\]; \};$");
    static readonly Rx STRUCT_SINGLE_PAD = re.compile(@"^struct (?:__declspec\(align\(\d+\)\) )?(U_v\d+) \{ (s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|P) o0; char p(\d+)\[(\d+)\]; \};$");
    static readonly Rx MASK_LO32 = re.compile(@"^\*\((s8|u8)\*\)(.+?) = \*\(\1\*\)\2 & 4294967295u?i64;$");
    static readonly Rx GLOB_ARR_DECL = re.compile(@"^extern ""C"" char (DAT_([0-9a-f]+))\[\];$");
    static readonly Rx WHILE_LT = re.compile(@"^while \((v\d+) < (a\d+|v\d+)\) \{$");
    static readonly Rx PTR_INIT = re.compile(@"^(v\d+) = \(P\)\(\(s8\)(a\d+|v\d+)\);$|^(v\d+) = (a\d+|v\d+);$");
    static readonly Rx DELTA_DEF = re.compile(@"^(v\d+) = (a\d+|v\d+) - \(s8\)(a\d+|v\d+);$");
    static readonly Rx PTR_STEP = re.compile(@"^(v\d+) = \(P\)\(\(s8\)\1 \+ (\d+)i64\);$");
    static readonly Rx IDX_STEP = re.compile(@"^(v\d+) = \1 \+ 1;$");
    static readonly Rx INNER_OFF = re.compile(@"^(v\d+) = \(P\)\(\(s8\)(v\d+) \+ (-?\d+)i64\);$");
    static readonly Rx SAME_PTR = re.compile(@"^(v\d+) = \(P\)\(\(\(s8\)(v\d+) \+ 0i64\)\);$");

    public static Lst<(string, string, Alt)> forms(Src s) {
        var M = new Lst<(string, string, Alt)>();
        addFrameTailAndUnbuild(s, M);
        addShrinkAgg(s, M);
        addUnreduceLoop(s, M);
        addVolatileMask64(s, M);
        addGlobalBase(s, M);
        return M;
    }

    // =========================================================================
    // 1. frame_tail & unbuild [StackPack::colorElemental 10052ec0 / MdmFrameAlloc 1008f910 / LoMBAssign 10045f80]
    // =========================================================================
    static void addFrameTailAndUnbuild(Src s, Lst<(string, string, Alt)> M) {
        // Collect single-copy built U_v* structs eligible for unbuilding
        var builtTargets = new List<(string copyLn, string uType, string dst, string v, string sdef)>();
        var seenBuilt = new HashSet<string>();
        foreach (string ln in s.body) {
            var cm = UV_COPY_TO.match(ln);
            if (cm is null || !seenBuilt.Add(ln)) continue;
            string uType = cm.g(1), dst = cm.g(2), v = cm.g(3);
            if (s.head.FirstOrDefault(h => h.StartsWith($"struct {uType} {{")) is not { } sdef) continue;
            if (s.body.Any(l => re.compile($@"&{v}\b").Has(l))) continue;
            builtTargets.Add((ln, uType, dst, v, sdef));
            M.Add(("whole", $"unbuild {v} into {dst.Cut(0, 24)}", unbuildOne(ln, uType, dst, v, sdef)));
        }
        if (builtTargets.Count >= 2)
            M.Add(("whole", $"unbuild all {builtTargets.Count} structs", unbuildMany(builtTargets)));

        // Collect monolithic frame structs with padding gap `char xK[N];` (N >= 16) followed by tail fields
        foreach (string dl in s.decl) {
            var fm = MONO_FRAME.match(dl.Strip());
            if (fm is null) continue;
            string frameVar = fm.g(2);
            var fields = fm.g(1).Split(';').Select(x => x.Strip()).Where(x => x != "").ToList();
            if (fields.Count < 2) continue;
            for (int i = 0; i < fields.Count; i++) {
                var pm = FRAME_PAD.match(fields[i]);
                if (pm is null) continue;
                long padSz = int64(pm.g(2));
                string padName = pm.g(1);
                if (padSz >= 16 && i > 0 && i + 1 < fields.Count) {
                    var tailAlt = frameSplitTail(frameVar, padName);
                    M.Add(("frame", $"frame tail after {padName}[{padSz}] in {frameVar}", tailAlt));
                    if (builtTargets.Count > 0) {
                        var ubAlt = unbuildMany(builtTargets);
                        M.Add(("frame", $"frame tail after {padName}[{padSz}] + unbuild {builtTargets.Count} in {frameVar}", composeAlts(ubAlt, tailAlt)));
                    }
                }
            }
        }
    }

    static Alt composeAlts(Alt a, Alt b) => s => {
        var s1 = a(s);
        return s1 is null ? null : b(s1);
    };

    static int findMonoFrame(Src s, string frameVar, out List<string> fields) {
        fields = [];
        for (int i = 0; i < s.decl.Count; i++) {
            var fm = MONO_FRAME.match(s.decl[i].Strip());
            if (fm is not null && fm.g(2) == frameVar) {
                fields = fm.g(1).Split(';').Select(x => x.Strip()).Where(x => x != "").ToList();
                return i;
            }
        }
        return -1;
    }

    static Alt frameSplitTail(string frameVar, string padName) => s => {
        int di = findMonoFrame(s, frameVar, out var fields);
        if (di < 0) return null;
        int pi = fields.FindIndex(f => FRAME_PAD.match(f) is { } m && m.g(1) == padName);
        if (pi <= 0 || pi + 1 >= fields.Count) return null;
        var headF = fields.Take(pi).ToList();
        var tailF = fields.Skip(pi + 1).ToList();
        var o = s.copy();
        var renames = new Dictionary<string, string>();
        var looseDecls = new List<string>();
        foreach (string tf in tailF) {
            if (FRAME_PAD.Is(tf)) continue;
            var q = FRAME_FIELD.match(tf);
            if (q is null) return null;
            string nv = o.@new();
            string declLine = $"{q.g(1)} {nv}{q.g(3)};";
            o.decl.Add(declLine); // reserve unique name for subsequent o.@new()
            looseDecls.Add(declLine);
            renames[q.g(2)] = nv;
        }
        if (renames.Count == 0) return null;
        o.decl = new(o.decl.Take((int)s.decl.Count));
        o.decl[di] = $"struct {{ {string.Join("; ", headF)}; }} {frameVar};";
        foreach (string ld in looseDecls) o.decl.Add(ld);
        var rx = re.compile($@"\b{frameVar}\.({string.Join("|", renames.Keys)})\b");
        o.body = new(o.body.Select(l => rx.sub(m => renames[m.g(1)], l)));
        return o;
    };

    static Alt unbuildOne(string copyLn, string uType, string dst, string v, string sdef) => s => {
        int copyIdx = (int)s.body.IndexOf(copyLn);
        if (copyIdx < 0) return null;
        var fieldTypes = new Dictionary<long, string>();
        foreach (var fm in re.compile(@"\b(s1|u1|s2|u2|s4|u4|s8|u8|f4|f8|P|__m128|__m128i|__m128d) o(\d+);").finditer(sdef))
            fieldTypes[int64(fm.g(2))] = fm.g(1);
        if (fieldTypes.Count < 2) return null;

        var o = s.copy();
        var vRx = re.compile($@"\b{v}\b");
        int sets = 0;
        for (int i = 0; i < o.body.Count; i++) {
            if (i == copyIdx) continue;
            if (!vRx.Has(o.body[i])) continue;
            var sm = UV_FIELD_SET.match(o.body[i]);
            if (sm is null || sm.g(1) != v || i > copyIdx || !fieldTypes.TryGetValue(int64(sm.g(2)), out string? fty)) return null;
            long off = int64(sm.g(2));
            o.body[i] = $"*({fty}*){rcagg.plus(dst, off)} = {sm.g(3)};";
            sets++;
        }
        if (sets < 2) return null;
        o.body.RemoveAt(copyIdx);
        var declRx = re.compile($@"\b{uType} {v};$");
        o.decl = new(o.decl.Where(d => !declRx.Has(d.Strip())));
        return o;
    };

    static Alt unbuildMany(List<(string copyLn, string uType, string dst, string v, string sdef)> items) => s => {
        var cur = s;
        int done = 0;
        foreach (var it in items) {
            var nx = unbuildOne(it.copyLn, it.uType, it.dst, it.v, it.sdef)(cur);
            if (nx is not null) { cur = nx; done++; }
        }
        return done > 0 ? cur : null;
    };

    // =========================================================================
    // 2. shrink_agg [MdmFrameAlloc 1008f910 / StackPack::colorElemental 10052ec0]
    // =========================================================================
    static void addShrinkAgg(Src s, Lst<(string, string, Alt)> M) {
        foreach (string h in s.head) {
            string hs = h.Strip();

            // (2a) Oversized `union U_v* { ... char all[N]; };` -> shrink `all[N]` to ceil8(maxFieldEnd)
            if (UNION_HEAD.match(hs) is { } um) {
                string uName = um.g(1);
                string mems = um.g(2);
                long curSz = int64(um.g(3));
                long maxEnd = 0;
                foreach (var fm in UNION_MEM.finditer(mems)) {
                    long off = int64(fm.g(1)), sz = int64(fm.g(3));
                    long end = off + Math.Max(sz, 1);
                    if (end > maxEnd) maxEnd = end;
                }
                long shrunk = ((maxEnd + 7) / 8) * 8;
                if (maxEnd > 0 && shrunk < curSz)
                    M.Add(("frame", $"shrink union {uName} {curSz}->{shrunk}", replaceHeadLine(h, h.Replace($"char all[{curSz}];", $"char all[{shrunk}];"))));
            }

            // (2b) Single-field padded `struct U_v* { T o0; char pK[M]; };` -> unwrap to plain scalar `T v;`
            if (STRUCT_SINGLE_PAD.match(hs) is { } sp) {
                string uName = sp.g(1), ty = sp.g(2);
                var declRx = re.compile($@"^{uName} (v\d+);$");
                foreach (string dl in s.decl) {
                    if (declRx.match(dl.Strip()) is { } dm) {
                        string v = dm.g(1);
                        if (!s.head.Any(x => x != h && re.compile($@"\b{uName}\b").Has(x)))
                            M.Add(("frame", $"unwrap padded scalar {v} ({uName} -> {ty})", unwrapPaddedScalar(uName, ty, v)));
                    }
                }
            }
            // (2c) Multi-field `struct U_v* { ...; char pK[M]; };` -> drop trailing padding
            else if (STRUCT_TAIL_PAD.match(hs) is { } tp) {
                string uName = tp.g(1);
                string padTxt = $"; char p{tp.g(3)}[{tp.g(4)}];";
                M.Add(("frame", $"trim pad {uName} (-{tp.g(4)}B)", replaceHeadLine(h, h.Replace(padTxt, ";"))));
            }
        }
    }

    static Alt replaceHeadLine(string oldHead, string newHead) => s => {
        int i = (int)s.head.IndexOf(oldHead);
        if (i < 0) return null;
        var o = s.copy();
        o.head = s.head.Copy();
        o.head[i] = newHead;
        return o;
    };

    static Alt unwrapPaddedScalar(string uName, string ty, string v) => s => {
        var declRx = re.compile($@"^{uName} {v};$");
        int di = -1;
        for (int i = 0; i < s.decl.Count; i++) if (declRx.Is(s.decl[i].Strip())) { di = i; break; }
        if (di < 0) return null;
        var o = s.copy();
        o.decl[di] = $"{ty} {v};";
        var fieldRx = re.compile($@"\b{v}\.o0\b");
        o.body = new(o.body.Select(l => fieldRx.sub(v, l)));
        return o;
    };

    // =========================================================================
    // 3. unreduce_loop [LoptIvStrengthReduce 100e1bc0 / LoptUnrollLoop 100e26f0]
    // =========================================================================
    static void addUnreduceLoop(Src s, Lst<(string, string, Alt)> M) {
        for (int i = 0; i < s.body.Count; i++) {
            var wm = WHILE_LT.match(s.body[i]);
            if (wm is null) continue;
            string idxVar = wm.g(1), limVar = wm.g(2);
            // Find matching closing brace of this while loop
            int depth = 1, end = i + 1;
            while (end < s.body.Count && depth > 0) {
                string ln = s.body[end];
                if (ln.StartsWith('}') && ln.EndsWith('{')) { }
                else if (ln.StartsWith('{') || rcread.opens(ln)) depth++;
                else if (ln.StartsWith('}')) depth--;
                if (depth > 0) end++;
            }
            if (depth != 0 || end <= i + 3) continue;

            // Check for `idxVar = 0;` and `ptrVar = base;` just before `while`
            string? ptrVar = null, baseVar = null, ptrInitLn = null, idxInitLn = null;
            for (int k = Math.Max(0, i - 4); k < i; k++) {
                if (s.body[k] == $"{idxVar} = 0;") idxInitLn = s.body[k];
                if (PTR_INIT.match(s.body[k]) is { } pm) {
                    string pv = on(pm[1]) ? pm.g(1) : pm.g(3);
                    string bv = on(pm[1]) ? pm.g(2) : pm.g(4);
                    if (pv != idxVar) { ptrVar = pv; baseVar = bv; ptrInitLn = s.body[k]; }
                }
            }
            if (ptrVar is null || baseVar is null || ptrInitLn is null || idxInitLn is null) continue;

            // Check loop tail has `ptrVar = (P)((s8)ptrVar + STRIDE i64);` and `idxVar = idxVar + 1;`
            long stride = 0;
            string? ptrStepLn = null, idxStepLn = null;
            for (int k = Math.Max(i + 1, end - 3); k < end; k++) {
                if (PTR_STEP.match(s.body[k]) is { } sm && sm.g(1) == ptrVar) { stride = int64(sm.g(2)); ptrStepLn = s.body[k]; }
                if (IDX_STEP.match(s.body[k]) is { } im && im.g(1) == idxVar) idxStepLn = s.body[k];
            }
            if (stride <= 0 || ptrStepLn is null || idxStepLn is null) continue;

            // Check loop body has `deltaVar = otherVar - (s8)baseVar;`
            string? deltaVar = null, otherVar = null, deltaLn = null;
            for (int k = i + 1; k < end; k++) {
                if (DELTA_DEF.match(s.body[k]) is { } dm && dm.g(3) == baseVar) {
                    deltaVar = dm.g(1); otherVar = dm.g(2); deltaLn = s.body[k];
                    break;
                }
            }
            if (deltaVar is null || otherVar is null || deltaLn is null) continue;

            M.Add(("loop", $"unreduce delta loop {idxVar} stride {stride}", unreduceDeltaLoop(
                s.body[i], ptrInitLn, idxInitLn, ptrStepLn, idxStepLn, deltaLn, idxVar, limVar, ptrVar, baseVar, deltaVar, otherVar, stride)));
        }
    }

    static Alt unreduceDeltaLoop(string whileLn, string ptrInitLn, string idxInitLn, string ptrStepLn, string idxStepLn,
        string deltaLn, string idxVar, string limVar, string ptrVar, string baseVar, string deltaVar, string otherVar, long stride) => s => {
        int wi = (int)s.body.IndexOf(whileLn);
        if (wi < 0) return null;
        int depth = 1, end = wi + 1;
        while (end < s.body.Count && depth > 0) {
            string ln = s.body[end];
            if (ln.StartsWith('}') && ln.EndsWith('{')) { }
            else if (ln.StartsWith('{') || rcread.opens(ln)) depth++;
            else if (ln.StartsWith('}')) depth--;
            if (depth > 0) end++;
        }
        if (depth != 0) return null;

        int pi = -1, ii = -1;
        for (int k = Math.Max(0, wi - 4); k < wi; k++) {
            if (s.body[k] == ptrInitLn) pi = k;
            if (s.body[k] == idxInitLn) ii = k;
        }
        if (pi < 0 || ii < 0) return null;

        // Collect inner offset aliases: `inner = (P)((s8)ptrVar + C i64);` and `alias = (P)(((s8)ptrVar + 0i64));`
        var aliases = new Dictionary<string, long> { [ptrVar] = 0 };
        var dropLines = new HashSet<int>();
        for (int k = wi + 1; k < end; k++) {
            string ln = s.body[k];
            if (ln == deltaLn || ln == ptrStepLn || ln == idxStepLn || ln == "__assume(1);") { dropLines.Add(k); continue; }
            if (INNER_OFF.match(ln) is { } om && om.g(2) == ptrVar) {
                aliases[om.g(1)] = int64(om.g(3));
                dropLines.Add(k);
            } else if (SAME_PTR.match(ln) is { } am && am.g(2) == ptrVar) {
                aliases[am.g(1)] = 0;
                dropLines.Add(k);
            }
        }

        var o = s.copy();
        string dstV = o.@new();
        o.decl.Add($"char* {dstV};");
        string srcV = o.@new();
        o.decl.Add($"char* {srcV};");

        // Build rewritten loop body
        var newLoop = new Lst<string> {
            $"for (s4 {idxVar} = 0; {idxVar} < {limVar}; {idxVar}++) {{",
            $"{dstV} = (char*){baseVar} + (s8){idxVar} * {stride}i64;",
            $"{srcV} = (char*){otherVar} + (s8){idxVar} * {stride}i64;"
        };

        string aliasAlt = string.Join("|", aliases.Keys);
        // Match `(((s8)v8) + v2 + -16i64)` or `(((s8)v8) + v2)` (src deref through delta)
        var srcOffRx = re.compile($@"\(\(\(s8\)({aliasAlt})\)\s*\+\s*{deltaVar}(?:\s*\+\s*(-?\d+)i64)?\)");
        var srcOffRx2 = re.compile($@"\(\(s8\)({aliasAlt})\s*\+\s*{deltaVar}(?:\s*\+\s*(-?\d+)i64)?\)");
        // Match `((s8)v7 + 32i64)` or `((s8)v8)` or `(s8)v5` (dst deref through alias)
        var dstOffRx = re.compile($@"\(\(s8\)({aliasAlt})\s*\+\s*(-?\d+)i64\)");
        var dstPlainRx = re.compile($@"\(\(s8\)({aliasAlt})\)|\(s8\)({aliasAlt})\b");

        int rewrote = 0;
        for (int k = wi + 1; k < end; k++) {
            if (dropLines.Contains(k)) continue;
            string ln = s.body[k];
            string cur = ln;
            cur = srcOffRx.sub(m => {
                long off = aliases[m.g(1)] + (on(m[2]) ? int64(m.g(2)) : 0);
                return $"({srcV} + {off}i64)";
            }, cur);
            cur = srcOffRx2.sub(m => {
                long off = aliases[m.g(1)] + (on(m[2]) ? int64(m.g(2)) : 0);
                return $"({srcV} + {off}i64)";
            }, cur);
            cur = dstOffRx.sub(m => {
                long off = aliases[m.g(1)] + int64(m.g(2));
                return $"({dstV} + {off}i64)";
            }, cur);
            cur = dstPlainRx.sub(m => {
                string av = on(m[1]) ? m.g(1) : m.g(2);
                long off = aliases[av];
                return off == 0 ? dstV : $"({dstV} + {off}i64)";
            }, cur);
            if (cur != ln) rewrote++;
            newLoop.Add(cur);
        }
        newLoop.Add("}");
        if (rewrote == 0) return null;

        // Also drop the outer `s4 idxVar;` declaration only if idxVar is not used outside the loop
        // (simpler: reuse outer `idxVar` in `for (idxVar = 0; ...)` so we never shadow or break outer uses!)
        newLoop[0] = $"for ({idxVar} = 0; {idxVar} < {limVar}; {idxVar}++) {{";

        // Remove ptrInitLn and idxInitLn before `wi`, and replace `wi..end` with `newLoop`
        var outBody = new Lst<string>();
        for (int k = 0; k < wi; k++) if (k != pi && k != ii) outBody.Add(s.body[k]);
        outBody.Extend(newLoop);
        for (int k = end + 1; k < s.body.Count; k++) outBody.Add(s.body[k]);
        o.body = outBody;
        return o;
    };

    // =========================================================================
    // 4. volatile_mask64 [LoLowerTuple 100450e0 / CmdIdentifyImmedCandidates 10067bc0 / GrgRewriteImmedAsReg 10188c00]
    // =========================================================================
    static void addVolatileMask64(Src s, Lst<(string, string, Alt)> M) {
        var maskLines = new List<string>();
        var seen = new HashSet<string>();
        for (int i = 0; i < s.body.Count; i++) {
            string ln = s.body[i];
            if (MASK_LO32.match(ln) is not { } mm || !seen.Add(ln)) continue;
            string addr = mm.g(2);
            maskLines.Add(ln);
            M.Add(("const", $"volatile mask lo32 at {addr.Cut(0, 24)}", replaceOneLine(ln, $"*(volatile u8*){addr} &= 4294967295ui64;")));

            // Also check for nearby `*(s8*)addr = *(s8*)addr | RHS;` within 4 lines
            string orPrefix = $"*({mm.g(1)}*){addr} = *({mm.g(1)}*){addr} | ";
            for (int j = i + 1; j < Math.Min(s.body.Count, i + 5); j++) {
                if (s.body[j].StartsWith(orPrefix) && s.body[j].EndsWith(';')) {
                    string rhs = s.body[j].Cut(orPrefix.Length, -1);
                    M.Add(("const", $"combine mask|or at {addr.Cut(0, 24)}", combineMaskOr(ln, s.body[j], $"*(u8*){addr} = (*(u8*){addr} & 4294967295ui64) | (u8)({rhs});")));
                    break;
                }
            }
        }
        if (maskLines.Count >= 2)
            M.Add(("const", $"volatile all {maskLines.Count} mask lo32", volatileAllMasks(maskLines)));
    }

    static Alt replaceOneLine(string targetLn, string repl) => s => {
        int i = (int)s.body.IndexOf(targetLn);
        if (i < 0) return null;
        var o = s.copy();
        o.body[i] = repl;
        return o;
    };

    static Alt volatileAllMasks(List<string> maskLines) => s => {
        var o = s.copy();
        int n = 0;
        for (int i = 0; i < o.body.Count; i++) {
            if (maskLines.Contains(o.body[i]) && MASK_LO32.match(o.body[i]) is { } mm) {
                o.body[i] = $"*(volatile u8*){mm.g(2)} &= 4294967295ui64;";
                n++;
            }
        }
        return n > 0 ? o : null;
    };

    static Alt combineMaskOr(string maskLn, string orLn, string combined) => s => {
        int mi = (int)s.body.IndexOf(maskLn);
        if (mi < 0) return null;
        int oi = -1;
        for (int j = mi + 1; j < Math.Min(s.body.Count, mi + 5); j++)
            if (s.body[j] == orLn) { oi = j; break; }
        if (oi < 0) return null;
        var o = s.copy();
        o.body[oi] = combined;
        o.body.RemoveAt(mi);
        return o;
    };

    // =========================================================================
    // 5. global_base [AddrModes 10062620 / GoptCse 1005a810]
    // =========================================================================
    static void addGlobalBase(Src s, Lst<(string, string, Alt)> M) {
        var arrs = new List<(string name, long addr)>();
        foreach (string h in s.head) {
            if (GLOB_ARR_DECL.match(h.Strip()) is { } gm)
                arrs.Add((gm.g(1), Convert.ToInt64(gm.g(2), 16)));
        }
        if (arrs.Count < 2) return;
        arrs.Sort((a, b) => a.addr.CompareTo(b.addr));

        var clusters = new List<List<(string name, long addr)>>();
        foreach (var g in arrs) {
            if (clusters.Count == 0 || g.addr - clusters[^1][^1].addr > 0x1000) clusters.Add([g]);
            else clusters[^1].Add(g);
        }
        foreach (var cl in clusters) {
            if (cl.Count < 2) continue;
            var lo = cl[0];
            var others = cl.Skip(1).Select(x => (x.name, x.addr - lo.addr)).ToList();
            M.Add(("global", $"share base {lo.name} (+{others.Count} arrays)", shareGlobalArrays(lo.name, others)));
        }
    }

    static Alt shareGlobalArrays(string baseName, List<(string name, long off)> others) => s => {
        var o = s.copy();
        int changed = 0;
        for (int i = 0; i < o.body.Count; i++) {
            string ln = o.body[i], orig = ln;
            foreach (var (nm, off) in others) {
                ln = re.sub($@"\(s8\){nm}\b", $"(s8){baseName} + {off}i64", ln);
                ln = re.sub($@"(?<!&)\b{nm}\b", $"(char*)((s8){baseName} + {off}i64)", ln);
            }
            if (ln != orig) { o.body[i] = ln; changed++; }
        }
        return changed > 0 ? o : null;
    };
}
