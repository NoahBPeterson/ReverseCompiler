using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace model;

/// <summary>The optimizer and flow passes asked backwards for block order, tail/exit merges, and cmov vs branch.
///
/// Given: Mem in front of the optimizer (FgSimpleFoldCmps 0x100b31b0, or GlobalOptimize 0x1009c270),
/// our candidate C++ text, and the target machine instructions.
/// Maps baseline emitted bytes 1:1 to post-Encode tuples to locate cmov/branch, exit/tail-merge, and
/// block-order/target diff hunks, maps those hunks to exact C++ control-flow structures (if/else/goto/return/switch),
/// tests compiler-grounded IR mutations through the proven forward model, and returns ranked
/// (proposalSpec, row gain, gate) tuples:
///
///   Block order & branch polarity:
///     - arms_turn      [FgDFOReorderLoopRecogEx 10107f20]                        : if (C) { A } else { B } <-> if (!C) { B } else { A }
///     - else_in        [MscBuildQuestion 1004e330 / FgDFOReorderLoopRecogEx 10107f20] : v = Y; if (C) { A } -> if (C) { A } else { v = Y; }
///     - else_first     [MscBuildQuestion 1004e330 / FgDFOReorderLoopRecogEx 10107f20] : v = Y; if (C) { A } -> if (!C) { v = Y; } else { A }
///     - else_out       [SsaSearchCmovs 1009bd50 / FgDFOReorderLoopRecogEx 10107f20]   : if (C) { A } else { B } -> B; if (C) { A }
///     - else_over      [SsaSearchCmovs 1009bd50 / FgDFOReorderLoopRecogEx 10107f20]   : if (C) { A } else { B } -> A; if (!C) { B }
///
///   Cmov (QUESTION) vs branch:
///     - to_cmov        [MscBuildQuestion 1004e330 / QuesTryCMovPattern 100468b0] : if (C) v = A; else v = B; -> v = C ? A : B;
///     - to_cmov_use    [MscBuildQuestion 1004e330 / QuesTryCMovPattern 100468b0] : inline (C ? A : B) into single use of v
///     - cmov_hoist     [MscUnsafeQuestionArmLeaf 10113340 / MscBuildQuestion 1004e330] : hoist already-loaded memory read out of 1-arm if so QUESTION/cmov can form
///     - behind_cmov    [MscBuildQuestion 1004e330 / FgEarlyTailDup 1016b3f0]     : if (C) *p = A; else *p = B; -> *p = C ? A : B;
///     - behind_var     [FgEarlyTailDup 1016b3f0 / FgTryTailMerge 100b6d60]       : if (C) *p = A; else *p = B; -> if (C) u = A; else u = B; *p = u;
///
///   Exit & tail merge vs duplication:
///     - exit_share     [FgEarlyTailDup 1016b3f0 / FgTryTailMerge 100b6d60]       : if (C) { A; return X; } B; return X; -> if (C) { A } else { B } return X;
///     - exit_part      [FgEarlyTailDup 1016b3f0 / FgTryTailMerge 100b6d60]       : if (C) { A } else { B } return X; -> if (C) { A; return X; } B; return X;
///     - exit_result    [FgEarlyTailDup 1016b3f0 / FgReturnValueMerge 1019d8f0]   : separate returns -> one result variable R + shared return R;
///     - exit_result_in [FgEarlyTailDup 1016b3f0 / FgReturnValueMerge 1019d8f0]   : separate returns -> existing returned variable vX + shared return vX;
///     - tail_dup       [FgTryTailMerge 100b6d60 / FgDoCommonTailMerge 100b4e10]  : if (C) { A } else { B } S; -> if (C) { A; S; } else { B; S; }
///     - tail_dup_n     [FgTryTailMerge 100b6d60 / FgDoCommonTailMerge 100b4e10]  : pull up to N trailing statements into both arms
///     - tail_fork      [FgTryTailMerge 100b6d60 / FgDFOReorderLoopRecogEx 10107f20] : fork post-if block into both arms (with optional arm turn)
///     - tail_merge     [FgTryTailMerge 100b6d60 / FgDoCommonTailMerge 100b4e10]  : if (C) { A; S; } else { B; S; } -> if (C) { A } else { B } S;
///     - head_dup       [FgTryHeadMerge 100b4540]                                 : S; if (C) { A } else { B } -> if (C) { S; A } else { S; B }
///     - goto_dup       [FgDoCommonTailMerge 100b4e10 / FgDFOReorderLoopRecogEx 10107f20] : inline short target of goto Lx;
/// </summary>
public sealed class FlowWhy {
    public const long at = BytesFromFront.at; // 0x100b31b0: behind inliner, before FrontHalf (FgSimpleFoldCmps + FlowGraph + FgDFOReorderLoopRecogEx) + GlobalOptimize

    public sealed record Detail(
        string name, string gate, int baseRows, int newRows, int baseSkel, int newSkel,
        long ms, bool changed);

    static readonly Regex VAR_NAME = new(@"^[av]\d+$", RegexOptions.Compiled);
    static readonly Regex JCC_RX = new(@"^(?:j(?:e|ne|z|nz|g|ge|l|le|a|ae|b|be|s|ns|p|np|o|no))$", RegexOptions.Compiled);
    static readonly Regex CMOV_RX = new(@"^(?:cmov|set)", RegexOptions.Compiled);
    static readonly Regex LABEL_NAME_RX = new(@"^(L\d+): ;$", RegexOptions.Compiled);
    static readonly Regex GOTO_LINE_RX = new(@"^goto (L\d+);$", RegexOptions.Compiled);
    static readonly Regex IF_GOTO_RX = new(@"^if \((.*)\) goto (L\d+);$", RegexOptions.Compiled);
    static readonly Regex SPEC_RX = new(@"^(\w+)(?: ([^@]+))?(?:@(\d+))?$", RegexOptions.Compiled);

    readonly Mem m;
    readonly Func<Mem>? freshMem;
    readonly string text;
    readonly Lst<rccmp.GI> want;
    readonly long va;
    readonly bool fromOptimizer;

    public int baselineRows, baselineSkel, bestRows, bestSkel;
    public int cmovHunks, exitHunks, orderHunks;
    public int alignedInstrs, totalInstrs;
    public int candidates, optReplayed, backReplayed, optChanged, changed, failed;
    public long baselineMs, totalMs;
    public string error = "";
    public List<(string name, int gain, string gate)> proposals = [];
    public List<Detail> details = [];

    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    public FlowWhy(Mem m, string text, Lst<rccmp.GI> target, bool fromOptimizer = false, Func<Mem>? freshMem = null) {
        this.m = m;
        this.freshMem = freshMem;
        this.text = text;
        this.want = new Lst<rccmp.GI>(target.Where(g => !filler(g)));
        this.va = this.want.Count > 0 ? this.want[0].addr : 0x140000000;
        this.fromOptimizer = fromOptimizer;
    }

    /// <summary>Primary API: returns ranked (proposalSpec, row gain, gate) proposals.</summary>
    public static List<(string name, int gain, string gate)> ask(
        Mem m, string text, Lst<rccmp.GI> target,
        bool fromOptimizer = false, double budgetSec = 10.0, Func<Mem>? freshMem = null) {
        var w = new FlowWhy(m, text, target, fromOptimizer, freshMem);
        w.run(budgetSec);
        return w.proposals;
    }

    // ---- Mem snapshotting & cloning (isolated per replay, zero ReadProcessMemory after baseline)
    static readonly System.Reflection.FieldInfo? MEM_TRACER = typeof(Mem).GetField("t", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    static readonly System.Reflection.FieldInfo? MEM_BASES = typeof(Mem).GetField("bases", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    static readonly System.Reflection.FieldInfo? MEM_PAGE = typeof(Mem).GetField("page", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    static readonly System.Reflection.FieldInfo? MEM_TOP = typeof(Mem).GetField("top", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    sealed class MemSnap {
        public required Dictionary<long, byte[]> pages;
        public required long top;
        public required long func;
        public required long[] arg;
        public required HashSet<long> swept;
    }

    MemSnap snapshot(Mem src) {
        var pages = new Dictionary<long, byte[]>();
        if (MEM_PAGE?.GetValue(src) is Dictionary<long, byte[]> p)
            foreach (var (k, b) in p) pages[k] = (byte[])b.Clone();
        long top = MEM_TOP?.GetValue(src) is long tp ? tp : 0xE0000000;
        return new MemSnap { pages = pages, top = top, func = src.func, arg = (long[])src.arg.Clone(), swept = [.. src.swept] };
    }

    Mem cloneFrom(MemSnap snap) {
        Mem nm;
        if (freshMem is not null) nm = freshMem();
        else if (MEM_TRACER?.GetValue(m) is rctrace.Tracer tr) nm = new Mem(tr);
        else {
            m.swept.Clear();
            foreach (long s in snap.swept) m.swept.Add(s);
            MEM_BASES?.SetValue(m, null);
            Interference.kept.Remove(m);
            return m;
        }
        nm.func = snap.func;
        Array.Copy(snap.arg, nm.arg, nm.arg.Length);
        if (MEM_PAGE?.GetValue(nm) is Dictionary<long, byte[]> dst) {
            dst.Clear();
            foreach (var (k, b) in snap.pages) dst[k] = (byte[])b.Clone();
        }
        MEM_TOP?.SetValue(nm, snap.top);
        nm.swept.Clear();
        foreach (long s in snap.swept) nm.swept.Add(s);
        return nm;
    }

    void warmProcessPages(MemSnap snap, Mem finished) {
        if (MEM_TRACER?.GetValue(m) is not rctrace.Tracer tr) return;
        if (MEM_PAGE?.GetValue(finished) is not Dictionary<long, byte[]> touched) return;
        foreach (long k in touched.Keys) {
            if ((k << 12) >= 0xE0000000 || snap.pages.ContainsKey(k)) continue;
            try {
                var x = tr.mem(k << 12, 4096);
                var b = new byte[4096];
                for (int i = 0; i < 4096; i++) b[i] = (byte)x[i];
                snap.pages[k] = b;
            } catch (MemoryError) { }
        }
    }

    static string readName(Mem mm, long fe) {
        if (fe == 0) return "";
        long np = mm.u32(fe + 4);
        if (np == 0) return "";
        string s = "";
        try {
            for (int i = 0; i < 24; i++) {
                long c = mm.u8(np + i);
                if (c is 0 or 0x24) break;
                s += (char)c;
            }
        } catch (MemoryError) { return ""; }
        return s;
    }

    static string symName(Mem mm, Sy s) {
        if (s.no) return "";
        var b = s.@base;
        if (b.cls is not (4 or 5)) return "";
        return readName(mm, mm.u32(b.p + 4));
    }

    /// <summary>Flow-sensitive post-GlobalOptimize fingerprint: hashes block order, label indices, branch conditions
    /// and targets, QUESTION conditions, switch targets, and instruction operands so no block-order or polarity
    /// mutation is ever falsely skipped.</summary>
    static ulong flowFingerprint(Mem mm) {
        unchecked {
            ulong h = 14695981039346656037UL;
            void mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
            var labIdx = new Dictionary<long, long>();
            long nextLab = 1;
            foreach (var x in mm.list()) {
                if (x.kind == 0x1a) labIdx[x.p] = nextLab++;
            }
            foreach (var x in mm.list()) {
                mix(x.kind); mix(x.op); mix(x.type);
                if (x.kind == 0x1a) { mix(labIdx.GetValueOrDefault(x.p)); continue; }
                if (x.kind == 0x11) {
                    mix(x.cc);
                    var l = x.label();
                    mix(l.no ? -1 : labIdx.GetValueOrDefault(l.p));
                } else if (x.kind == 0x10) {
                    mix(mm.u8(x.p + 0x3c));
                    mix(mm.u8(x.p + 0x3d));
                } else if (x.kind == 0x13) {
                    mix(labIdx.GetValueOrDefault(mm.u32(x.p + 0x3c)));
                    for (long c = mm.u32(x.p + 0x40); c != 0; c = mm.u32(c + 4))
                        mix(labIdx.GetValueOrDefault(mm.u32(c + 0x18)));
                }
                if (!x.instr) continue;
                foreach (var d in x.dsts()) {
                    mix(d.kind); mix(d.op); mix(d.type);
                    if (d.kind is 1 or 2 or 3 && !d.sym.no) mix(d.sym.id);
                }
                foreach (var s in x.srcs()) {
                    mix(s.kind); mix(s.op); mix(s.type);
                    if (s.kind is 1 or 2 or 3 && !s.sym.no) mix(s.sym.id);
                    else if (s.kind == 7) mix(s.val);
                }
            }
            return h;
        }
    }

    /// <summary>Encode bm identically to EncodeFunction.bytes while recording exact byte-offset -> Tu map.</summary>
    static List<int> encodeWithMap(Mem bm, out Dictionary<int, Tu> offToTu) {
        offToTu = [];
        var K = new List<int>();
        long start = bm.i32(bm.u32(bm.func) + 0x18);
        foreach (var x in bm.list()) {
            if (!x.instr && x.kind != 0x1f) continue;
            int off = K.Count;
            var c = new Encode(bm, x).code.ToList();
            if (c.Count > 0 && x.instr) offToTu[off] = x;
            K.AddRange(c);
            if (x.op is not (Emit.SHORT_JCC or Emit.SHORT_JMP or Emit.JCC or Emit.JMP) || x.label().no) continue;
            long d = bm.i32(bm.u32(x.label().p + 0x2c) + 0x18) - start - K.Count;
            int n = x.op is Emit.SHORT_JCC or Emit.SHORT_JMP ? 1 : 4;
            for (int i = 0; i < n; i++) K[K.Count - n + i] = (int)(d >> 8 * i & 0xff);
        }
        return K;
    }

    Lst<rccmp.GI> decodeBytes(List<int> K) {
        var code = new Bytes(K.Select(k => (byte)Math.Max(k, 0)).ToArray());
        var have = new Lst<rccmp.GI>();
        foreach (var ins in rccmp.MD.disasm(code, va)) {
            var g = rccmp._mk(ins, va, va + K.Count);
            if (filler(g)) continue;
            if (g.kind == "jin") {
                int off = (int)(ins.address - va);
                for (int j = 0; j < ins.size && off + j < K.Count; j++) {
                    if (K[off + j] < 0) { g.kind = "ext"; g.key = $"{g.mn} T"; break; }
                }
            }
            have.Add(g);
        }
        return have;
    }

    (int rows, int skel, List<int> badJinIndices) scoreGIsDetailed(Lst<rccmp.GI> have) {
        var alike = new List<(int i, int j)>();
        var ops = rccmp.align(want, have, alike);
        int rows = 0, skel = 0;
        var badJins = new List<int>();
        var alikeG = new HashSet<int>(alike.Select(p => p.i));
        var alikeO = new HashSet<int>(alike.Select(p => p.j));
        var gmap = new Dictionary<long, long>();
        foreach (var (tag, i1, i2, j1, j2) in ops)
            if (tag == "equal")
                for (long k = 0; k < i2 - i1; k++) gmap[i1 + k] = j1 + k;
        var gidx = new Dictionary<long, long>((int)want.Count);
        for (int i = 0; i < want.Count; i++) gidx[want[i].addr] = i;
        var oidx = new Dictionary<long, long>((int)have.Count);
        for (int j = 0; j < have.Count; j++) oidx[have[j].addr] = j;

        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag != "equal") {
                rows += (int)Math.Max(i2 - i1, j2 - j1);
                int ug = 0, uo = 0;
                for (int i = (int)i1; i < i2; i++) if (!alikeG.Contains(i)) ug++;
                for (int j = (int)j1; j < j2; j++) if (!alikeO.Contains(j)) uo++;
                skel += Math.Max(ug, uo);
                continue;
            }
            for (long k = 0; k < i2 - i1; k++) {
                var g = want[i1 + k];
                var o = have[j1 + k];
                if (g.kind == "jin" && o.kind == "jin") {
                    bool ok = g.mn == o.mn && g.target.HasValue && o.target.HasValue &&
                        gidx.TryGetValue(g.target.Value, out long ti) && oidx.TryGetValue(o.target.Value, out long tj) &&
                        ((gmap.TryGetValue(ti, out long mtj) && mtj == tj) || rccmp._same_place(ops, ti, tj));
                    if (!ok) {
                        rows++;
                        badJins.Add((int)(j1 + k));
                    }
                }
            }
        }
        return (rows, skel, badJins);
    }

    (int rows, int skel) scoreGIs(Lst<rccmp.GI> have) {
        var (r, s, _) = scoreGIsDetailed(have);
        return (r, s);
    }

    static bool isCmovOp(rccmp.GI g) => CMOV_RX.IsMatch(g.mn) || g.mn == "sbb";
    static bool isBranchOp(rccmp.GI g) => JCC_RX.IsMatch(g.mn) || g.mn == "jmp";
    static bool isExitOp(rccmp.GI g) => g.mn is "ret" or "repz ret" or "jmp";

    Sy makeFreshLocal(Mem mm, long type, long size, string label) {
        if (fromOptimizer) {
            var s3 = mm.temp(type);
            s3.size = size;
            return s3;
        }
        long fe = Moves.name(mm, Moves.kind(type), size);
        long np = mm.alloc(label.Length + 1);
        for (int i = 0; i < label.Length; i++) mm.w8(np + i, label[i]);
        mm.w32(fe + 4, np);
        var v = new Interference(mm).variable(fe);
        v.type = type;
        v.size = size;
        long node = mm.alloc(8);
        mm.w32(node, mm.T(0x108c0));
        mm.w32(node + 4, fe);
        mm.w32(mm.tls + 0x108c0, node);
        return v;
    }

    static Tu makeVarOp(Mem mm, Sy s, long type) {
        var o = mm.make(2, mm.reads(s), type);
        o.sym = s;
        return o;
    }

    static bool isScalarType(long type) {
        long k = (type >> 12) & 0x1f;
        long sz = type & 0xfff;
        return k is >= 1 and <= 5 && sz is 1 or 2 or 4 or 8;
    }

    static bool alwaysJump(Tu x) => FgDoEarlyLateFlowOptsOnce.always(x);
    static bool condJump(Tu x) => x.kind == 0x11 && !alwaysJump(x) && x.op != 0x54d;

    sealed record Cand(string name, string gate, int priority, Action<Mem> apply);

    public void run(double budgetSec = 10.0) {
        var totalSw = Stopwatch.StartNew();
        proposals = [];
        details = [];

        // 1. Snapshot clean pre-FrontHalf Mem and run baseline to bytes with exact offset -> Tu map
        long budgetDeadline = Environment.TickCount64 + Math.Max(500, (long)(budgetSec * 1000.0));
        var preSnap = snapshot(m);
        var sw = Stopwatch.StartNew();
        var bm = cloneFrom(preSnap);
        bm.deadlineTicks = budgetDeadline;
        List<int>? baseBytes;
        Dictionary<int, Tu> offToTu;
        ulong baseOptHash;
        try {
            if (!fromOptimizer) FrontHalf.run(bm);
            GlobalOptimize.run(bm);
            baseOptHash = flowFingerprint(bm);
            Between.behind(bm);
            Between.run(bm);
            ToBytes.from(bm, 0);
            baseBytes = encodeWithMap(bm, out offToTu);
        } catch (Exception e) {
            error = $"baseline: {e.GetType().Name}: {e.Message}";
            totalMs = totalSw.ElapsedMilliseconds;
            return;
        }
        baselineMs = sw.ElapsedMilliseconds;
        bm.deadlineTicks = 0;
        warmProcessPages(preSnap, bm);
        if (baseBytes is null || baseBytes.Count == 0) {
            error = "baseline: empty bytes";
            totalMs = totalSw.ElapsedMilliseconds;
            return;
        }

        var baseGIs = decodeBytes(baseBytes);
        totalInstrs = baseGIs.Count;
        var giToTu = new Tu?[baseGIs.Count];
        for (int j = 0; j < baseGIs.Count; j++) {
            int off = (int)(baseGIs[j].addr - va);
            if (offToTu.TryGetValue(off, out var tu)) {
                giToTu[j] = tu;
                alignedInstrs++;
            }
        }

        var (bRows, bSkel, badJins) = scoreGIsDetailed(baseGIs);
        baselineRows = bRows;
        baselineSkel = bSkel;
        bestRows = baselineRows;
        bestSkel = baselineSkel;
        if (baselineRows == 0) { totalMs = totalSw.ElapsedMilliseconds; return; }

        // 2. Align baseline machine instructions against target and classify flow diff hunks
        var ops = rccmp.align(want, baseGIs);
        var wantCmovLines = new HashSet<long>();
        var dropCmovLines = new HashSet<long>();
        var exitLines = new HashSet<long>();
        var orderLines = new HashSet<long>();
        var diffLines = new HashSet<long>();
        bool hasExitDiff = false;

        void noteInstr(int j, HashSet<long> set) {
            if (j < 0 || j >= giToTu.Length) return;
            var tu = giToTu[j];
            if (tu is null) return;
            if (tu.line > 0) { set.Add(tu.line); diffLines.Add(tu.line); }
        }

        // Flag every internal jump whose target mismatches the game's aligned target
        foreach (int j in badJins) {
            orderHunks++;
            if (baseGIs[j].mn == "jmp") { exitHunks++; hasExitDiff = true; }
            for (int k = Math.Max(0, j - 2); k < Math.Min(baseGIs.Count, j + 3); k++) {
                noteInstr(k, orderLines);
                if (baseGIs[j].mn == "jmp") noteInstr(k, exitLines);
            }
        }

        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag == "equal") continue;
            bool gCmov = false, oCmov = false, gBr = false, oBr = false, gExit = false, oExit = false;
            for (int i = (int)i1; i < i2; i++) {
                if (isCmovOp(want[i])) gCmov = true;
                if (isBranchOp(want[i])) gBr = true;
                if (isExitOp(want[i])) gExit = true;
            }
            for (int j = (int)j1; j < j2; j++) {
                if (isCmovOp(baseGIs[j])) oCmov = true;
                if (isBranchOp(baseGIs[j])) oBr = true;
                if (isExitOp(baseGIs[j])) oExit = true;
            }
            int lo = Math.Max(0, (int)j1 - 2), hi = Math.Min(baseGIs.Count, (int)j2 + 2);
            if (gCmov && !oCmov) {
                cmovHunks++;
                for (int j = lo; j < hi; j++) noteInstr(j, wantCmovLines);
            }
            if (oCmov && !gCmov) {
                cmovHunks++;
                for (int j = lo; j < hi; j++) noteInstr(j, dropCmovLines);
            }
            if (gExit || oExit) {
                exitHunks++;
                hasExitDiff = true;
                for (int j = lo; j < hi; j++) noteInstr(j, exitLines);
            }
            if (tag == "target" || gBr || oBr) {
                orderHunks++;
                for (int j = lo; j < hi; j++) noteInstr(j, orderLines);
            }
            for (int j = lo; j < hi; j++) noteInstr(j, diffLines);
        }

        // 3. Build targeted flow candidates from preSnap IR + C++ AST
        var cands = buildCandidates(preSnap, wantCmovLines, dropCmovLines, exitLines, orderLines, diffLines, hasExitDiff);
        candidates = cands.Count;
        if (Environment.GetEnvironmentVariable("FW_DBG") == "1") {
            Console.Error.WriteLine($"[FW_DBG] wantCmov=[{string.Join(",", wantCmovLines)}] dropCmov=[{string.Join(",", dropCmovLines)}] exit=[{string.Join(",", exitLines)}] order=[{string.Join(",", orderLines)}]");
            foreach (var c in cands) Console.Error.WriteLine($"  cand p={c.priority} {c.name} [{c.gate}]");
        }

        // 4. Replay each candidate through the proven forward model
        long perReplayCapMs = Math.Max(1500, Math.Min(4000, Math.Max(baselineMs * 6, (long)(budgetSec * 400.0))));
        var seen = new HashSet<string>();
        foreach (var cand in cands) {
            long remMs = budgetDeadline - Environment.TickCount64;
            if (remMs <= 50 || totalSw.Elapsed.TotalSeconds > budgetSec) break;
            if (!seen.Add(cand.name)) continue;
            optReplayed++;
            sw.Restart();
            List<int>? candBytes = null;
            var cm = cloneFrom(preSnap);
            cm.deadlineTicks = Environment.TickCount64 + Math.Min(remMs, perReplayCapMs);
            try {
                cand.apply(cm);
                if (!fromOptimizer) FrontHalf.run(cm);
                GlobalOptimize.run(cm);
                if (flowFingerprint(cm) == baseOptHash) {
                    details.Add(new(cand.name, cand.gate, baselineRows, baselineRows, baselineSkel, baselineSkel, sw.ElapsedMilliseconds, false));
                    continue;
                }
                optChanged++;
                backReplayed++;
                Between.behind(cm);
                Between.run(cm);
                ToBytes.from(cm, 0);
                candBytes = EncodeFunction.bytes(cm);
            } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException or TimeoutException) {
                failed++;
                if (Environment.GetEnvironmentVariable("FW_DBG") == "1")
                    Console.Error.WriteLine($"  FAIL {cand.name}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
                if (error == "") error = $"{cand.name}: {e.GetType().Name}: {e.Message}";
                continue;
            }
            long ms = sw.ElapsedMilliseconds;
            if (candBytes is null || candBytes.SequenceEqual(baseBytes)) {
                details.Add(new(cand.name, cand.gate, baselineRows, baselineRows, baselineSkel, baselineSkel, ms, false));
                continue;
            }
            changed++;
            var (nr, ns) = scoreGIs(decodeBytes(candBytes));
            if (Environment.GetEnvironmentVariable("FW_DBG") == "1")
                Console.Error.WriteLine($"  replay {cand.name}: rows {baselineRows}->{nr} skel {baselineSkel}->{ns} ({ms}ms)");
            details.Add(new(cand.name, cand.gate, baselineRows, nr, baselineSkel, ns, ms, true));
            if (nr < bestRows) bestRows = nr;
            if (ns < bestSkel) bestSkel = ns;
            int gain = baselineRows - nr;
            if (gain > 0) proposals.Add((cand.name, gain, cand.gate));
        }

        proposals.Sort((a, b) => {
            int gc = b.gain.CompareTo(a.gain);
            if (gc != 0) return gc;
            var da = details.First(d => d.name == a.name);
            var db = details.First(d => d.name == b.name);
            int sc = (baselineSkel - db.newSkel).CompareTo(baselineSkel - da.newSkel);
            return sc != 0 ? sc : string.CompareOrdinal(a.name, b.name);
        });
        totalMs = totalSw.ElapsedMilliseconds;
    }

    // ---- Source AST <-> body-line 1:1 mapping ----
    /// <summary>Map every non-line block node in rcalt.places_of(t) 1:1 to its exact body index in s.body.</summary>
    static List<(int bodyIdx, (string, long) key, Lst<rcalt.Nd> L, long i, rcalt.Nd? up)> mapBlockNodes(rcread.Src s, Lst<rcalt.Nd> t) {
        var openIdxs = new List<int>();
        for (int bi = 0; bi < s.body.Count; bi++) {
            string ln = s.body[bi];
            if (!ln.StartsWith('}') && (rcread.opens(ln) || rcalt.ONE.Is(ln))) openIdxs.Add(bi);
        }
        var places = rcalt.places_of(t).ToList();
        var res = new List<(int, (string, long), Lst<rcalt.Nd>, long, rcalt.Nd?)>();
        if (openIdxs.Count != places.Count) return res;
        for (int r = 0; r < places.Count; r++) {
            var (k, w) = places[r];
            res.Add((openIdxs[r], k, w.L, w.i, w.up));
        }
        return res;
    }

    /// <summary>Find the closing body index of the block opened at openBi (or openBi itself for single-line ONE if).</summary>
    static int findBlockEndIdx(rcread.Src s, int openBi) {
        if (rcalt.ONE.Is(s.body[openBi])) return openBi;
        int depth = 0;
        for (int bi = openBi; bi < s.body.Count; bi++) {
            string l = s.body[bi];
            if (l.StartsWith('}') && l.EndsWith('{')) continue;
            if (rcread.opens(l) || l.StartsWith('{')) depth++;
            else if (l.StartsWith('}')) {
                depth--;
                if (depth == 0) return bi;
            }
        }
        return s.body.Count - 1;
    }

    /// <summary>Located IR structure of an `if (C) { A } [else { B }]` in the flat tuple list at 0x100b31b0.</summary>
    sealed class IfIr {
        public required Tu condStart;      // first tuple of condition
        public required Tu condEnd;        // last conditional branch of condition
        public required List<Tu> condBranches; // all conditional branches in condition
        public required Tu armAStart;      // first tuple after condEnd (start of then-arm)
        public required Tu armAEnd;        // last tuple of then-arm (before elseGoto or labelElse)
        public required Tu elseGoto;       // unconditional goto L_end at end of then-arm (or none)
        public required Tu labelElse;      // target label of condEnd (start of else-arm or join)
        public required Tu armBStart;      // first tuple after labelElse (if hasElse)
        public required Tu armBEnd;        // last tuple before labelEnd (if hasElse)
        public required Tu labelEnd;       // target label of elseGoto (or none if no else)
        public bool hasElse => !elseGoto.no && !labelEnd.no;
    }

    /// <summary>Locate an `if` statement at tuLn in the flat tuple list pm.list().</summary>
    static IfIr? locateIfIr(Mem pm, long tuLn, long maxEndLn, bool expectElse) {
        var all = pm.list().ToList();
        var idxOf = new Dictionary<long, int>(all.Count);
        for (int i = 0; i < all.Count; i++) idxOf[all[i].p] = i;

        // Find all tuples on line tuLn, scanning past x.line == 0 tuples (MSVC front-end often leaves BRANCH.line == 0)
        int cStart = -1, cEnd = -1;
        for (int i = 0; i < all.Count; i++) {
            var x = all[i];
            if (cStart < 0) {
                if (x.line == tuLn && (x.instr || x.kind == 0x11)) {
                    cStart = i;
                    if (condJump(x)) cEnd = i;
                }
            } else {
                if (x.line > tuLn) break;
                if (x.line > 0 && x.line < tuLn) break;
                if (condJump(x)) cEnd = i;
                else if (cEnd >= 0 && x.kind == 0x1a) break;
            }
        }
        if (cStart < 0 || cEnd < 0) return null;

        var condBranches = new List<Tu>();
        for (int i = cStart; i <= cEnd; i++)
            if (condJump(all[i])) condBranches.Add(all[i]);
        if (condBranches.Count == 0) return null;

        var lastBr = all[cEnd];
        var labelElse = lastBr.label();
        if (labelElse.no || !idxOf.TryGetValue(labelElse.p, out int elseLblIdx) || elseLblIdx <= cEnd) return null;

        // Verify all condBranches jump only within [cStart..elseLblIdx]
        foreach (var b in condBranches) {
            var bl = b.label();
            if (bl.no || !idxOf.TryGetValue(bl.p, out int bi) || bi <= cStart || bi > elseLblIdx) return null;
        }

        // Check if there is an unconditional goto L_end right before labelElse
        int aEndIdx = elseLblIdx - 1;
        while (aEndIdx > cEnd && !all[aEndIdx].instr && all[aEndIdx].kind != 0x1a) aEndIdx--;
        Tu elseGoto = pm.tu(0), labelEnd = pm.tu(0);
        int endLblIdx = -1;
        if (aEndIdx > cEnd && alwaysJump(all[aEndIdx])) {
            var gl = all[aEndIdx].label();
            if (!gl.no && idxOf.TryGetValue(gl.p, out int ei) && ei > elseLblIdx) {
                elseGoto = all[aEndIdx];
                labelEnd = gl;
                endLblIdx = ei;
                aEndIdx--;
            }
        }
        if (expectElse && elseGoto.no) return null;
        if (!expectElse && !elseGoto.no) {
            // Single-arm if whose then-arm ends in a real `goto Lx` forward: not an else!
            // Distinguish real else vs forward goto by checking if labelEnd is at/before maxEndLn+2
            if (endLblIdx >= 0) {
                var afterEnd = all.Skip(endLblIdx).FirstOrDefault(x => x.instr && x.line > 0);
                if (afterEnd is not null && afterEnd.line > maxEndLn + 2) {
                    elseGoto = pm.tu(0);
                    labelEnd = pm.tu(0);
                    endLblIdx = -1;
                    aEndIdx = elseLblIdx - 1;
                }
            }
        }

        // Guard: no external branches jumping into the interior of armA or armB
        bool hasExternalJumpInto(int lo, int hi) {
            for (int i = lo; i <= hi; i++) {
                if (all[i].kind != 0x1a) continue;
                foreach (var u in FgDoEarlyLateFlowOptsOnce.users(all[i])) {
                    if (!idxOf.TryGetValue(u.p, out int ui)) return true;
                    if (ui < cStart || ui > (endLblIdx > 0 ? endLblIdx : elseLblIdx)) return true;
                }
            }
            return false;
        }
        if (cEnd + 1 <= aEndIdx && hasExternalJumpInto(cEnd + 1, aEndIdx)) return null;
        if (endLblIdx > elseLblIdx + 1 && hasExternalJumpInto(elseLblIdx + 1, endLblIdx - 1)) return null;

        return new IfIr {
            condStart = all[cStart],
            condEnd = all[cEnd],
            condBranches = condBranches,
            armAStart = cEnd + 1 <= aEndIdx ? all[cEnd + 1] : pm.tu(0),
            armAEnd = cEnd + 1 <= aEndIdx ? all[aEndIdx] : pm.tu(0),
            elseGoto = elseGoto,
            labelElse = labelElse,
            armBStart = endLblIdx > elseLblIdx + 1 ? all[elseLblIdx + 1] : pm.tu(0),
            armBEnd = endLblIdx > elseLblIdx + 1 ? all[endLblIdx - 1] : pm.tu(0),
            labelEnd = labelEnd,
        };
    }

    static List<Tu> sliceInclusive(Tu a, Tu b) {
        var L = new List<Tu>();
        if (a.no || b.no) return L;
        for (var x = a; !x.no; x = x.next) {
            L.Add(x);
            if (x == b) return L;
        }
        return [];
    }

    /// <summary>Move contiguous slice [a..b] to right after `dest` (cycle-safe).</summary>
    static void moveSliceAfter(Tu a, Tu b, Tu dest) {
        if (a.no || b.no || dest.no || a == dest || dest == b) return;
        var items = sliceInclusive(a, b);
        if (items.Count == 0 || items.Any(x => x == dest)) return;
        var cur = dest;
        foreach (var x in items) {
            x.cut();
            x.after(cur);
            cur = x;
        }
    }

    /// <summary>Move contiguous slice [a..b] to right before `dest` (cycle-safe).</summary>
    static void moveSliceBefore(Tu a, Tu b, Tu dest) {
        if (a.no || b.no || dest.no || a == dest) return;
        var items = sliceInclusive(a, b);
        if (items.Count == 0 || items.Any(x => x == dest)) return;
        foreach (var x in items) {
            x.cut();
            x.before(dest);
        }
    }

    static void remapOperand(Mem cm, Tu o, Dictionary<long, Sy> symMap) {
        if (o.kind is 1 or 2 && !o.sym.no && symMap.TryGetValue(o.sym.@base.p, out var ns)) {
            var ps = (o.sym == o.sym.@base && o.type == ns.type && o.size == ns.size)
                ? ns
                : cm.part(ns, o.sym.off - o.sym.@base.off, o.type, o.size);
            o.sym = ps;
            if (o.kind == 1) cm.w32(o.p + 0x28, ps.p);
        } else if (o.kind is 5 or 6) {
            if (!o.@base.no) remapOperand(cm, o.@base, symMap);
            if (!o.index.no) remapOperand(cm, o.index, symMap);
        }
    }

    /// <summary>Safely clone a tuple slice [items] and insert it right after `dest`, renaming internal labels
    /// and single-def cls==3 temporaries and hooking cloned branches to their target labels.</summary>
    static Tu cloneSliceAfter(Mem cm, List<Tu> items, Tu dest) {
        var expr = new Expr(cm);
        var labMap = new Dictionary<long, Tu>();
        var symMap = new Dictionary<long, Sy>();
        var clones = new List<(Tu orig, Tu copy)>(items.Count);

        // Pass 1: allocate fresh internal labels
        foreach (var x in items) {
            if (x.kind == 0x1a) labMap[x.p] = cm.label(new Bl(cm, 0));
        }

        // Pass 2: clone each tuple and remap internal cls==3 defs/uses
        Tu cur = dest;
        foreach (var x in items) {
            if (x.kind == 0x1a) {
                var nl = labMap[x.p];
                nl.line = x.line;
                nl.after(cur);
                cur = nl;
                clones.Add((x, nl));
                continue;
            }
            if (x.kind == 0x19) continue; // never clone block markers in pre-graph flat list
            var c = expr.clone(x);
            c.line = x.line;
            if (c.instr) {
                foreach (var s in c.srcs()) remapOperand(cm, s, symMap);
                foreach (var d in c.dsts()) {
                    if (d.kind is 1 or 2 && !d.sym.no && d.sym.@base.cls == 3 && !d.sym.@base.def.no) {
                        var oldBase = d.sym.@base;
                        if (!symMap.TryGetValue(oldBase.p, out var nt)) {
                            nt = cm.temp(oldBase.type);
                            nt.size = oldBase.size;
                            symMap[oldBase.p] = nt;
                        }
                        var ps = (d.sym == oldBase && d.type == nt.type && d.size == nt.size)
                            ? nt
                            : cm.part(nt, d.sym.off - oldBase.off, d.type, d.size);
                        d.sym = ps;
                        if (d.kind == 1) cm.w32(d.p + 0x28, ps.p);
                        if (oldBase.def == x || d.sym.def == x) cm.defines(ps, c);
                    } else {
                        remapOperand(cm, d, symMap);
                    }
                }
            }
            c.after(cur);
            cur = c;
            clones.Add((x, c));
        }

        // Pass 3: hook all cloned branches and switches to target labels (internal remapped or external original)
        foreach (var (orig, c) in clones) {
            if (orig.kind == 0x11) {
                var ol = orig.label();
                if (!ol.no) {
                    var tgt = labMap.TryGetValue(ol.p, out var nl) ? nl : ol;
                    c.lead(tgt);
                }
            } else if (orig.kind == 0x13) {
                // Switch cloning is not expected in straight-line tails; abort cleanly if ever hit
                throw new InvalidOperationException("cloneSliceAfter: switch in cloned tail");
            }
        }
        return cur;
    }

    /// <summary>Verify that a tuple slice is self-contained for cloning: no single-def cls==3 temporary
    /// read inside `slice` has its definition outside `slice`, and no switch tuple is inside `slice`.</summary>
    static bool isSelfContainedForClone(List<Tu> slice) {
        if (slice.Count == 0) return false;
        var inSlice = new HashSet<long>(slice.Select(u => u.p));
        bool checkOp(Tu o) {
            if (o.kind is 1 or 2 && !o.sym.no && o.sym.@base.cls == 3 && !o.sym.@base.def.no) {
                if (!inSlice.Contains(o.sym.@base.def.p)) return false;
            } else if (o.kind is 5 or 6) {
                if (!o.@base.no && !checkOp(o.@base)) return false;
                if (!o.index.no && !checkOp(o.index)) return false;
            }
            return true;
        }
        foreach (var x in slice) {
            if (x.kind is 0x13 or 0x14 or 0x15 or 0x16 or 0x19) return false;
            if (x.kind == 0x11 && !alwaysJump(x)) return false;
            if (!x.instr) continue;
            foreach (var s in x.srcs()) if (!checkOp(s)) return false;
            foreach (var d in x.dsts()) if (d.kind is 5 or 6 && !checkOp(d)) return false;
        }
        return true;
    }

    /// <summary>Verify no single-def cls==3 temporary defined inside `slice` is read outside `slice`.</summary>
    static bool hasNoExternalTempUses(Mem pm, List<Tu> slice) {
        var inSlice = new HashSet<long>(slice.Select(u => u.p));
        var defTemps = new HashSet<long>();
        foreach (var x in slice) {
            if (!x.instr) continue;
            foreach (var d in x.dsts())
                if (d.kind is 1 or 2 && !d.sym.no && d.sym.@base.cls == 3) defTemps.Add(d.sym.@base.p);
        }
        if (defTemps.Count == 0) return true;
        bool usesDef(Tu o) {
            if (o.kind is 1 or 2 && !o.sym.no && defTemps.Contains(o.sym.@base.p)) return true;
            if (o.kind is 5 or 6) return (!o.@base.no && usesDef(o.@base)) || (!o.index.no && usesDef(o.index));
            return false;
        }
        foreach (var x in pm.list()) {
            if (!x.instr || inSlice.Contains(x.p)) continue;
            foreach (var s in x.srcs()) if (usesDef(s)) return false;
            foreach (var d in x.dsts()) if (d.kind is 5 or 6 && usesDef(d)) return false;
        }
        return true;
    }

    static bool writesSym(Tu t, long symP) =>
        t.dsts().Any(d => d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == symP);

    static bool readsSym(Tu t, long symP) =>
        t.srcs().Any(s => s.kind is 1 or 2 && !s.sym.no && s.sym.@base.p == symP);

    /// <summary>Check if memory expression in `rhs` was already dereferenced in a dominating statement or enclosing
    /// if-condition header before `bi` (dominating check for safe cmov_hoist, properly handling `} else {`).</summary>
    static bool alreadyDereferencedBefore(rcread.Src s, int bi, string rhs) {
        var mems = rcalt.memory(rhs);
        if (mems.Count != 1) return false;
        string targetNorm = mems[0].x;
        // Walk backward from bi-1, skipping over sibling blocks (including the `then` arm before an enclosing `} else {`)
        int skipDepth = 0;
        for (int i = bi - 1; i >= 0; i--) {
            string l = s.body[i];
            if (l.StartsWith('}') && l.EndsWith('{')) {
                // Entering a sibling `then` arm above an enclosing `} else {`: skip until its matching `if (...) {`
                if (skipDepth == 0) skipDepth = 1;
                continue;
            }
            if (l.StartsWith('}')) {
                skipDepth++;
                continue;
            }
            if (rcread.opens(l) || l.StartsWith('{')) {
                if (skipDepth > 0) {
                    skipDepth--;
                    // If this closes a skipped `} else {` back to its `if (...) {`, that `if` condition dominates us!
                    if (skipDepth == 0 && l.StartsWith("if (")) {
                        foreach (var m in rcalt.memory(l)) if (m.x == targetNorm) return true;
                    }
                } else {
                    // Enclosing `if`/`while` header directly dominates bi!
                    foreach (var m in rcalt.memory(l)) if (m.x == targetNorm) return true;
                }
                continue;
            }
            if (skipDepth == 0) {
                foreach (var m in rcalt.memory(l)) if (m.x == targetNorm) return true;
            }
        }
        return false;
    }

    List<Cand> buildCandidates(
        MemSnap preSnap,
        HashSet<long> wantCmovLines, HashSet<long> dropCmovLines,
        HashSet<long> exitLines, HashSet<long> orderLines, HashSet<long> diffLines,
        bool hasExitDiff) {

        var pm = cloneFrom(preSnap);
        rcread.Src? src = null;
        rcalt.Tree? tree = null;
        try {
            src = new rcread.Src(text);
            tree = rcalt.tree(src);
        } catch { }
        if (src is null || tree is null) return [];

        long lineBase = 2 + src.decl.Count;
        long toTuLine(long bodyIdx) => bodyIdx + lineBase;
        long toBodyIdx(long tuLn) => tuLn - lineBase;

        var symByName = new Dictionary<string, Sy>();
        var addrTaken = new HashSet<long>();
        var lineInstrs = new Dictionary<long, List<Tu>>();
        foreach (var v in pm.symbols()) {
            if (v.cls is not (4 or 5) || v.@base != v) continue;
            string nm = symName(pm, v);
            if (VAR_NAME.IsMatch(nm)) symByName.TryAdd(nm, v);
        }
        foreach (var t in pm.list()) {
            if (!t.instr) continue;
            if (t.line > 0) {
                if (!lineInstrs.TryGetValue(t.line, out var l)) lineInstrs[t.line] = l = [];
                l.Add(t);
            }
            foreach (var s in t.srcs())
                if (s.kind == 3 && !s.sym.no) addrTaken.Add(s.sym.@base.p);
        }

        // Convert machine-diff tu.lines to body indices
        HashSet<int> toBodySet(HashSet<long> hs) =>
            new(hs.Select(l => (int)toBodyIdx(l)).Where(i => i >= 0 && i < src.body.Count));
        var wantCmovB = toBodySet(wantCmovLines);
        var dropCmovB = toBodySet(dropCmovLines);
        var exitB = toBodySet(exitLines);
        var orderB = toBodySet(orderLines);
        var diffB = toBodySet(diffLines);

        bool spanHits(int a, int b, HashSet<int> set) {
            for (int i = Math.Max(0, a - 1); i <= Math.Min(src.body.Count - 1, b + 1); i++)
                if (set.Contains(i)) return true;
            return false;
        }

        var list = new List<Cand>();
        int seq = 0;

        // ==== Walk all block nodes in AST with exact 1:1 bodyIdx ====
        var blocks = mapBlockNodes(src, tree);
        foreach (var (bi, key, L, ni, up) in blocks) {
            var nd = L[ni];
            if (!rcalt.isif(nd)) continue;

            int endBi = findBlockEndIdx(src, bi);
            long tuLn = toTuLine(bi);
            long endTuLn = toTuLine(endBi);

            bool hotWantCmov = spanHits(bi, endBi, wantCmovB);
            bool hotDropCmov = spanHits(bi, endBi, dropCmovB);
            bool hotExit = spanHits(bi, endBi, exitB);
            bool hotOrder = spanHits(bi, endBi, orderB);
            bool hotDiff = spanHits(bi, endBi, diffB);
            if (!hotDiff && !hotWantCmov && !hotDropCmov && !hotExit && !hotOrder) continue;

            bool hasElseAst = nd.e is { Count: > 0 };
            var ir = locateIfIr(pm, tuLn, endTuLn, hasElseAst);

            // ---- 1. Block order: arms_turn (`if (C) { A } else { B }` -> `if (!C) { B } else { A }`) ----
            if (hasElseAst && ir is not null && ir.hasElse && !ir.armAStart.no && !ir.armBStart.no) {
                long csP = ir.condStart.p, ceP = ir.condEnd.p, a0P = ir.armAStart.p, a1P = ir.armAEnd.p;
                long gP = ir.elseGoto.p, leP = ir.labelElse.p, b0P = ir.armBStart.p, b1P = ir.armBEnd.p, lEndP = ir.labelEnd.p;
                long[] brPs = ir.condBranches.Select(b => b.p).ToArray();
                int prio = hotOrder ? 10 : (hotDropCmov || hotWantCmov) ? 14 : 26;
                list.Add(new($"arms_turn @{tuLn}", "arms_turn[FgDFOReorderLoopRecogEx 10107f20]", prio, cm => {
                    applyArmsTurn(cm, brPs, ceP, a0P, a1P, gP, leP, b0P, b1P, lEndP);
                }));
            }

            // ---- 2. Else shape: else_in / else_first (`v = Y; if (C) { A }` -> `if (C) { A } else { v = Y; }` / inverted) ----
            if (!hasElseAst && ni > 0 && rcalt.isset(L[ni - 1]) && ir is not null && !ir.armAStart.no) {
                string vName = rcalt.DEF.match(L[ni - 1].h)!.g(1);
                if (!Regex.IsMatch(rcalt.cond(nd), $@"\b{vName}\b") &&
                    nd.b!.Any(y => y.line && y.h.StartsWith(vName + " = ", StringComparison.Ordinal))) {
                    long preLn = toTuLine(bi - 1);
                    if (lineInstrs.TryGetValue(preLn, out var preTus) && preTus.Count > 0) {
                        // Ensure preTus sit contiguously right before condStart
                        var preFirst = preTus[0];
                        var preLast = preTus[^1];
                        if (contiguousBefore(preFirst, preLast, ir.condStart)) {
                            long p0 = preFirst.p, p1 = preLast.p, ceP = ir.condEnd.p, leP = ir.labelElse.p;
                            long a0P = ir.armAStart.p, a1P = ir.armAEnd.p;
                            long[] brPs = ir.condBranches.Select(b => b.p).ToArray();
                            int prio = hotDropCmov ? 6 : hotOrder ? 12 : hotWantCmov ? 16 : 28;
                            list.Add(new($"else_in @{tuLn}", "else_in[MscBuildQuestion 1004e330 / FgDFOReorderLoopRecogEx 10107f20]", prio, cm => {
                                applyElseIn(cm, p0, p1, leP, false, brPs, ceP, a0P, a1P);
                            }));
                            list.Add(new($"else_first @{tuLn}", "else_first[MscBuildQuestion 1004e330 / FgDFOReorderLoopRecogEx 10107f20]", prio + 2, cm => {
                                applyElseIn(cm, p0, p1, leP, true, brPs, ceP, a0P, a1P);
                            }));
                        }
                    }
                }
            }

            // ---- 3. Else shape: else_out / else_over (`if (C) { A } else { B }` -> `B; if (C) { A }` or `A; if (!C) { B }`) ----
            if (hasElseAst && ir is not null && ir.hasElse && !ir.armAStart.no && !ir.armBStart.no) {
                if (nd.e!.All(rcalt.isset)) {
                    // Check no variable written in else is read in cond
                    var elseVars = rcways.sets(nd.e);
                    if (!elseVars.Any(v => Regex.IsMatch(rcalt.cond(nd), $@"\b{v}\b"))) {
                        long csP = ir.condStart.p, gP = ir.elseGoto.p, leP = ir.labelElse.p;
                        long b0P = ir.armBStart.p, b1P = ir.armBEnd.p, lEndP = ir.labelEnd.p;
                        long[] brPs = ir.condBranches.Select(b => b.p).ToArray();
                        int prio = hotWantCmov ? 7 : hotOrder ? 11 : 24;
                        list.Add(new($"else_out @{tuLn}", "else_out[SsaSearchCmovs 1009bd50 / FgDFOReorderLoopRecogEx 10107f20]", prio, cm => {
                            applyElseOut(cm, csP, gP, leP, b0P, b1P, lEndP, brPs);
                        }));
                    }
                }
                if (nd.b!.All(rcalt.isset)) {
                    var thenVars = rcways.sets(nd.b);
                    if (!thenVars.Any(v => Regex.IsMatch(rcalt.cond(nd), $@"\b{v}\b"))) {
                        long csP = ir.condStart.p, ceP = ir.condEnd.p, a0P = ir.armAStart.p, a1P = ir.armAEnd.p;
                        long gP = ir.elseGoto.p, leP = ir.labelElse.p, b0P = ir.armBStart.p, b1P = ir.armBEnd.p, lEndP = ir.labelEnd.p;
                        long[] brPs = ir.condBranches.Select(b => b.p).ToArray();
                        int prio = hotWantCmov ? 8 : hotOrder ? 13 : 26;
                        list.Add(new($"else_over @{tuLn}", "else_over[SsaSearchCmovs 1009bd50 / FgDFOReorderLoopRecogEx 10107f20]", prio, cm => {
                            applyElseOver(cm, csP, brPs, ceP, a0P, a1P, gP, leP, b0P, b1P, lEndP);
                        }));
                    }
                }
            }

            // ---- 4. Cmov vs Branch: to_cmov / to_cmov_use (`v = C ? A : B;`) ----
            if (ir is not null && !ir.armAStart.no && rcalt.chosen(src, tree, L, ni) is var (chVar, chStart, _, chReads)) {
                if (symByName.TryGetValue(chVar, out var chSym) && chSym.cls == 4 && !addrTaken.Contains(chSym.p) && isScalarType(chSym.type)) {
                    // Case A: 2-arm if/else writing chVar; Case B: pre-init v = B; if (C) v = A;
                    long dstSymP = chSym.p, dstType = chSym.type, dstSize = chSym.size;
                    if (ir.hasElse && !ir.armBStart.no) {
                        long a0P = ir.armAStart.p, a1P = ir.armAEnd.p, b0P = ir.armBStart.p, b1P = ir.armBEnd.p, lEndP = ir.labelEnd.p;
                        int prio = hotWantCmov ? 6 : hotDropCmov ? 18 : 30;
                        list.Add(new($"to_cmov @{tuLn}", "to_cmov[MscBuildQuestion 1004e330 / QuesTryCMovPattern 100468b0]", prio, cm => {
                            applyToCmovTwoArm(cm, dstSymP, dstType, dstSize, a0P, a1P, b0P, b1P, lEndP, false);
                        }));
                        if (chReads == 1 && ni + 1 < L.Count && L[ni + 1].line) {
                            list.Add(new($"to_cmov_use @{tuLn}", "to_cmov_use[MscBuildQuestion 1004e330 / QuesTryCMovPattern 100468b0]", prio + 2, cm => {
                                applyToCmovTwoArm(cm, dstSymP, dstType, dstSize, a0P, a1P, b0P, b1P, lEndP, true);
                            }));
                        }
                    } else if (!hasElseAst && chStart == ni - 1 && bi > 0 && lineInstrs.TryGetValue(toTuLine(bi - 1), out var preTus) && preTus.Count > 0 &&
                               contiguousBefore(preTus[0], preTus[^1], ir.condStart)) {
                        long p0 = preTus[0].p, p1 = preTus[^1].p, a0P = ir.armAStart.p, a1P = ir.armAEnd.p, leP = ir.labelElse.p;
                        int prio = hotWantCmov ? 7 : 32;
                        list.Add(new($"to_cmov @{tuLn}", "to_cmov[MscBuildQuestion 1004e330 / QuesTryCMovPattern 100468b0]", prio, cm => {
                            applyToCmovPreInit(cm, dstSymP, dstType, dstSize, p0, p1, a0P, a1P, leP, false);
                        }));
                    }
                }
            }

            // ---- 5. Cmov hoist (`cmov_hoist @L`): hoist dominating memory load out of 1-stmt `if (C) { v = *M; }` ----
            if (!hasElseAst && nd.b!.Count == 1 && nd.b[0].line && ir is not null && !ir.armAStart.no &&
                rcalt.DEF.match(nd.b[0].h) is { } hm && !rcalt.CALL.Has(hm.g(2)) && !hm.g(2).Contains("volatile")) {
                string hVar = hm.g(1), hRhs = hm.g(2);
                if (symByName.TryGetValue(hVar, out var hSym) && isScalarType(hSym.type) &&
                    alreadyDereferencedBefore(src, bi, hRhs)) {
                    var armSlice = sliceInclusive(ir.armAStart, ir.armAEnd);
                    if (armSlice.Count is >= 1 and <= 4 && armSlice.Any(u => u.instr && u.srcs().Any(s => s.kind == 6 && !s.isvolatile))) {
                        // Verify no var written in cond is read in armSlice
                        var condWrites = new HashSet<long>();
                        for (var t = ir.condStart; !t.no; t = t.next) {
                            if (t.instr) foreach (var d in t.dsts()) if (d.kind is 1 or 2 && !d.sym.no) condWrites.Add(d.sym.@base.p);
                            if (t == ir.condEnd) break;
                        }
                        bool safeHoist = !armSlice.Any(u => u.instr && u.srcs().Any(s => s.kind is 1 or 2 && !s.sym.no && condWrites.Contains(s.sym.@base.p)));
                        if (safeHoist) {
                            long csP = ir.condStart.p, a0P = ir.armAStart.p, a1P = ir.armAEnd.p, dstP = hSym.p, dType = hSym.type, dSize = hSym.size;
                            int cSeq = ++seq;
                            int prio = hotWantCmov ? 5 : 22;
                            list.Add(new($"cmov_hoist @{tuLn}", "cmov_hoist[MscUnsafeQuestionArmLeaf 10113340 / MscBuildQuestion 1004e330]", prio, cm => {
                                applyCmovHoist(cm, csP, a0P, a1P, dstP, dType, dSize, tuLn, cSeq);
                            }));
                        }
                    }
                }
            }

            // ---- 6. Store behind if/else (`behind_cmov @L` / `behind_var @L`) ----
            if (hasElseAst && ir is not null && ir.hasElse && !ir.armAStart.no && !ir.armBStart.no &&
                rcalt.common(nd) == 0 && rcalt.canbehind(L, ni, up)) {
                var armALast = lastInstrIn(ir.armAStart, ir.armAEnd);
                var armBLast = lastInstrIn(ir.armBStart, ir.armBEnd);
                if (!armALast.no && !armBLast.no && armALast.op == 0x510 && armBLast.op == 0x510 &&
                    armALast.dst.kind == 6 && armBLast.dst.kind == 6 && armALast.dst.type == armBLast.dst.type &&
                    isScalarType(armALast.dst.type) && !armALast.dst.isvolatile && !armBLast.dst.isvolatile &&
                    armALast.dst.index.no && (armALast.dst.@base.no || (!armALast.dst.@base.sym.no && armALast.dst.@base.sym.@base.cls is 4 or 5))) {
                    long aStP = armALast.p, bStP = armBLast.p, lEndP = ir.labelEnd.p, stType = armALast.dst.type, stSize = armALast.dst.size;
                    bool isIntStore = ((stType >> 12) & 0x1f) <= 4;
                    int cSeq = ++seq;
                    int prio = (hotWantCmov || hotExit) ? 10 : 28;
                    if (isIntStore && nd.b!.Count == 1 && nd.e!.Count == 1 && rcalt.behind(key, true)(src) is not null) {
                        list.Add(new($"behind_cmov @{tuLn}", "behind_cmov[MscBuildQuestion 1004e330 / FgEarlyTailDup 1016b3f0]", prio, cm => {
                            applyBehindStore(cm, aStP, bStP, lEndP, stType, stSize, true, cSeq);
                        }));
                    }
                    if (rcalt.behind(key, false)(src) is not null) {
                        list.Add(new($"behind_var @{tuLn}", "behind_var[FgEarlyTailDup 1016b3f0 / FgTryTailMerge 100b6d60]", prio + 2, cm => {
                            applyBehindStore(cm, aStP, bStP, lEndP, stType, stSize, false, cSeq);
                        }));
                    }
                }
            }

            // ---- 7. Exits: exit_share (`if (C) { A; return X; } B; return X;` -> shared return) ----
            if (rcalt.canshare(L, ni, up) && ir is not null && !ir.armAStart.no && rcalt.share(key)(src) is not null) {
                var retA = lastInstrIn(ir.armAStart, ir.armAEnd);
                if (!retA.no && retA.op == 0x528) {
                    // Find the matching trailing return in IR after labelElse
                    var retB = findMatchingReturnAfter(ir.labelElse, retA);
                    if (!retB.no) {
                        long rAP = retA.p, rBP = retB.p;
                        int prio = hotExit ? 8 : 25;
                        list.Add(new($"exit_share @{tuLn}", "exit_share[FgEarlyTailDup 1016b3f0 / FgTryTailMerge 100b6d60]", prio, cm => {
                            applyExitShare(cm, rAP, rBP);
                        }));
                    }
                }
            }

            // ---- 8. Exits: exit_part (`if (C) { A } else { B } return X;` -> return on each arm) ----
            if (hasElseAst && ni + 1 < L.Count && L[ni + 1].line && rcalt.LEAVE.Is(L[ni + 1].h) &&
                rcalt.canpart(L, ni, up) && ir is not null && ir.hasElse && !ir.armAStart.no && rcalt.part(key)(src) is not null) {
                var joinLbl = ir.hasElse ? ir.labelEnd : ir.labelElse;
                var retAfter = firstInstrAfter(joinLbl);
                if (!retAfter.no && retAfter.op == 0x528) {
                    var retSlice = collectReturnSlice(joinLbl, retAfter);
                    if (retSlice.Count is >= 1 and <= 6 && isSelfContainedForClone(retSlice)) {
                        long[] rPs = retSlice.Select(u => u.p).ToArray();
                        long gP = ir.elseGoto.p, a1P = ir.armAEnd.p, leP = ir.labelElse.p;
                        int prio = hotExit ? 7 : 24;
                        list.Add(new($"exit_part @{tuLn}", "exit_part[FgEarlyTailDup 1016b3f0 / FgTryTailMerge 100b6d60]", prio, cm => {
                            applyExitPart(cm, rPs, gP, a1P, leP);
                        }));
                    }
                }
            }

            // ---- 9. Tail dup: tail_dup / tail_dup_n (`if (C) { A } else { B } S;` -> S inside both arms) ----
            if (rcalt.cantail(L, ni, up) && ir is not null && !ir.armAStart.no) {
                var joinLbl = ir.hasElse ? ir.labelEnd : ir.labelElse;
                long nextBi = endBi + 1;
                if (nextBi < src.body.Count && lineInstrs.TryGetValue(toTuLine(nextBi), out var s1Tus) && s1Tus.Count > 0) {
                    long maxStmts = 0;
                    for (long q = ni + 1; q < L.Count && maxStmts < 4; q++) {
                        if (!L[q].line || rcalt.JUMP.Is(L[q].h) || LABEL_NAME_RX.IsMatch(L[q].h)) break;
                        maxStmts++;
                    }
                    if (maxStmts >= 1) {
                        var slice1 = collectStmtSliceAfter(joinLbl, toTuLine(nextBi), toTuLine(nextBi));
                        if (slice1.Count is >= 1 and <= 8 && isSelfContainedForClone(slice1)) {
                            long[] s1Ps = slice1.Select(u => u.p).ToArray();
                            long gP = ir.elseGoto.p, a1P = ir.armAEnd.p, jlP = joinLbl.p;
                            int prio = hotExit ? 12 : hotOrder ? 18 : 30;
                            list.Add(new($"tail_dup @{tuLn}", "tail_dup[FgTryTailMerge 100b6d60 / FgDoCommonTailMerge 100b4e10]", prio, cm => {
                                applyTailDup(cm, s1Ps, gP, a1P, jlP);
                            }));
                        }
                        if (maxStmts >= 2) {
                            long nTake = Math.Min(maxStmts, 4);
                            var sliceN = collectStmtSliceAfter(joinLbl, toTuLine(nextBi), toTuLine(nextBi + nTake - 1));
                            if (sliceN.Count is >= 2 and <= 18 && isSelfContainedForClone(sliceN)) {
                                long[] sNPs = sliceN.Select(u => u.p).ToArray();
                                long gP = ir.elseGoto.p, a1P = ir.armAEnd.p, jlP = joinLbl.p;
                                int prio = hotExit ? 16 : hotOrder ? 22 : 34;
                                list.Add(new($"tail_dup_n {nTake}@{tuLn}", "tail_dup[FgTryTailMerge 100b6d60 / FgDoCommonTailMerge 100b4e10]", prio, cm => {
                                    applyTailDup(cm, sNPs, gP, a1P, jlP);
                                }));
                            }
                        }
                    }
                }
            }

            // ---- 10. Tail merge (`if (C) { A; S; } else { B; S; }` -> `if (C) { A } else { B } S;`) ----
            if (hasElseAst && ir is not null && ir.hasElse && !ir.armAStart.no && !ir.armBStart.no) {
                long commonCount = rcalt.common(nd);
                if (commonCount >= 1 && nd.b!.Count >= commonCount && nd.e!.Count >= commonCount) {
                    long aTailEndLn = lastInstrIn(ir.armAStart, ir.armAEnd).line;
                    long bTailEndLn = lastInstrIn(ir.armBStart, ir.armBEnd).line;
                    if (aTailEndLn > 0 && bTailEndLn > 0) {
                        var aTail = collectTrailingLines(ir.armAStart, ir.armAEnd, aTailEndLn - commonCount + 1, aTailEndLn);
                        var bTail = collectTrailingLines(ir.armBStart, ir.armBEnd, bTailEndLn - commonCount + 1, bTailEndLn);
                        if (aTail.Count > 0 && bTail.Count > 0 && aTail.Count <= 16 && bTail.Count <= 16 &&
                            isSelfContainedForClone(aTail) && isSelfContainedForClone(bTail) &&
                            hasNoExternalTempUses(pm, aTail) && hasNoExternalTempUses(pm, bTail)) {
                            long[] aPs = aTail.Select(u => u.p).ToArray();
                            long b0P = bTail[0].p, b1P = bTail[^1].p, lEndP = ir.labelEnd.p;
                            int prio = hotExit ? 11 : hotOrder ? 17 : 31;
                            list.Add(new($"tail_merge @{tuLn}", "tail_merge[FgTryTailMerge 100b6d60 / FgDoCommonTailMerge 100b4e10]", prio, cm => {
                                applyTailMerge(cm, aPs, b0P, b1P, lEndP);
                            }));
                        }
                    }
                }
            }

            // ---- 11. Head dup (`S; if (C) { A } else { B }` -> `if (C) { S; A } else { S; B }`) ----
            if (hasElseAst && rcalt.canhead(L, ni, up) && ir is not null && ir.hasElse && !ir.armAStart.no && !ir.armBStart.no &&
                rcalt.head(key)(src) is not null) {
                long preLn = toTuLine(bi - 1);
                if (lineInstrs.TryGetValue(preLn, out var preTus) && preTus.Count is >= 1 and <= 6 &&
                    contiguousBefore(preTus[0], preTus[^1], ir.condStart) && isSelfContainedForClone(preTus)) {
                    var preWrites = new HashSet<long>();
                    bool preSafe = true;
                    foreach (var u in preTus) {
                        if (u.kind == 0xe) { preSafe = false; break; }
                        foreach (var d in u.dsts()) if (d.kind is 1 or 2 && !d.sym.no) preWrites.Add(d.sym.@base.p);
                    }
                    if (preSafe) {
                        for (var t = ir.condStart; !t.no; t = t.next) {
                            if (t.instr && t.srcs().Any(s => s.kind is 1 or 2 && !s.sym.no && preWrites.Contains(s.sym.@base.p))) { preSafe = false; break; }
                            if (t == ir.condEnd) break;
                        }
                    }
                    if (preSafe) {
                        long p0 = preTus[0].p, p1 = preTus[^1].p, ceP = ir.condEnd.p, leP = ir.labelElse.p;
                        int prio = hotOrder ? 19 : 34;
                        list.Add(new($"head_dup @{tuLn}", "head_dup[FgTryHeadMerge 100b4540]", prio, cm => {
                            applyHeadDup(cm, p0, p1, ceP, leP);
                        }));
                    }
                }
            }
        }

        // ==== Family 12: Function-wide exit result merge (`exit_result`, `exit_result_in vX`) ====
        var retTus = pm.list().Where(x => x.instr && x.op == 0x528 && !x.src.no).ToList();
        if (retTus.Count >= 2 && (hasExitDiff || exitLines.Count > 0)) {
            long retType = retTus[^1].type != 0 ? retTus[^1].type : retTus[^1].src.type;
            long retSize = retType & 0xfff;
            if (isScalarType(retType) && retTus.All(r => r.src.size == retSize)) {
                long[] retPs = retTus.Select(r => r.p).ToArray();
                int cSeq = ++seq;
                if (rcalt.result()(src) is not null) {
                    list.Add(new("exit_result", "exit_result[FgEarlyTailDup 1016b3f0 / FgReturnValueMerge 1019d8f0]", 13, cm => {
                        applyExitResult(cm, retPs, 0, retType, retSize, cSeq);
                    }));
                }
                foreach (string vNm in rcways.takers(src).Take(3)) {
                    if (symByName.TryGetValue(vNm, out var vSym) && vSym.cls == 4 && !addrTaken.Contains(vSym.p) && vSym.size == retSize &&
                        step($"exit_result_in {vNm}", src) is { } stFn && stFn(src) is not null) {
                        long symP = vSym.p;
                        int cSeq2 = ++seq;
                        list.Add(new($"exit_result_in {vNm}", "exit_result_in[FgEarlyTailDup 1016b3f0 / FgReturnValueMerge 1019d8f0]", 15, cm => {
                            applyExitResult(cm, retPs, symP, vSym.type, vSym.size, cSeq2);
                        }));
                    }
                }
            }
        }

        // ==== Family 13: goto_dup (`goto Lx;` -> inline short target block of Lx) ====
        var gotoSpots = rcways.spots(src);
        if (gotoSpots.Count > 0) {
            // Map body label `Lx: ;` lines to IR labels
            var bodyGotoCount = new Dictionary<string, int>();
            for (int bi = 0; bi < src.body.Count; bi++) {
                string ln = src.body[bi];
                string? lab = null;
                if (GOTO_LINE_RX.Match(ln) is { Success: true } gm) lab = gm.Groups[1].Value;
                else if (IF_GOTO_RX.Match(ln) is { Success: true } igm) lab = igm.Groups[2].Value;
                if (lab is null) continue;
                int occ = bodyGotoCount.GetValueOrDefault(lab);
                bodyGotoCount[lab] = occ + 1;
                if (!spanHits(bi, bi, diffB) && !spanHits(bi, bi, exitB) && !spanHits(bi, bi, orderB)) continue;
                if (GOTO_LINE_RX.IsMatch(ln)) {
                    long tuLn = toTuLine(bi);
                    var jTu = lineInstrs.TryGetValue(tuLn, out var jL) ? jL.LastOrDefault(alwaysJump) : null;
                    if (jTu is null) continue;
                    var tgtLbl = jTu.label();
                    if (tgtLbl.no) continue;
                    var blk = collectGotoTargetBlock(tgtLbl, jTu);
                    if (blk.Count is >= 1 and <= 16 && isSelfContainedForClone(blk)) {
                        // Also check rcways.dup(lab, occ)(src) is actually applicable so C++ 1:1 matches!
                        if (rcways.dup(lab, occ)(src) is not null) {
                            long jP = jTu.p;
                            long[] bPs = blk.Select(u => u.p).ToArray();
                            int prio = exitB.Contains(bi) ? 9 : orderB.Contains(bi) ? 14 : 27;
                            list.Add(new($"goto_dup {lab}#{occ}", "goto_dup[FgDoCommonTailMerge 100b4e10 / FgDFOReorderLoopRecogEx 10107f20]", prio, cm => {
                                applyGotoDup(cm, jP, bPs);
                            }));
                        }
                    }
                }
            }
        }

        // Order by priority (highest-signal hunk matches first), cap to keep per-function budget tight
        list.Sort((x, y) => {
            int pc = x.priority.CompareTo(y.priority);
            return pc != 0 ? pc : string.CompareOrdinal(x.name, y.name);
        });
        if (list.Count > 50) list = list.GetRange(0, 50);
        return list;
    }

    // ---- Helper scanners on flat pre-FrontHalf IR ----
    static bool contiguousBefore(Tu first, Tu last, Tu target) {
        for (var x = last.next; !x.no; x = x.next) {
            if (x == target) return true;
            if (x.instr || x.kind == 0x1a) return false;
        }
        return false;
    }

    static Tu lastInstrIn(Tu start, Tu end) {
        Tu last = start.m.tu(0);
        for (var x = start; !x.no; x = x.next) {
            if (x.instr) last = x;
            if (x == end) break;
        }
        return last;
    }

    static Tu firstInstrAfter(Tu label) {
        for (var x = label.next; !x.no; x = x.next) {
            if (x.instr) return x;
            if (x.kind == 0x1a) continue;
        }
        return label.m.tu(0);
    }

    static Tu findMatchingReturnAfter(Tu labelElse, Tu retA) {
        int seen = 0;
        for (var x = labelElse.next; !x.no && seen < 80; x = x.next) {
            if (!x.instr) continue;
            seen++;
            if (x.op == 0x528) {
                if (retA.src.no && x.src.no) return x;
                if (!retA.src.no && !x.src.no && retA.src.cmp(x.src) == 0) return x;
                return labelElse.m.tu(0);
            }
            if (x.kind == 0x11 && alwaysJump(x)) return labelElse.m.tu(0);
        }
        return labelElse.m.tu(0);
    }

    static List<Tu> collectReturnSlice(Tu joinLbl, Tu retTu) {
        var L = new List<Tu>();
        for (var x = joinLbl.next; !x.no; x = x.next) {
            if (x.kind == 0x1a) return [];
            L.Add(x);
            if (x == retTu) return L;
            if (L.Count > 8) return [];
        }
        return [];
    }

    static List<Tu> collectStmtSliceAfter(Tu joinLbl, long firstLn, long lastLn) {
        var L = new List<Tu>();
        bool started = false;
        for (var x = joinLbl.next; !x.no; x = x.next) {
            if (x.kind == 0x1a) { if (started) break; continue; }
            if (x.kind == 0x11 || x.kind == 0x13 || x.op == 0x528) return [];
            if (x.instr) {
                if (x.line > lastLn) break;
                if (x.line >= firstLn) started = true;
            }
            if (started) {
                L.Add(x);
                if (L.Count > 20) return [];
            }
        }
        return L;
    }

    static List<Tu> collectTrailingLines(Tu start, Tu end, long firstLn, long lastLn) {
        var L = new List<Tu>();
        bool started = false;
        for (var x = start; !x.no; x = x.next) {
            if (!started && x.instr && x.line >= firstLn && x.line <= lastLn) started = true;
            if (started) {
                if (x.kind is 0x1a or 0x11 or 0x13 or 0x14 or 0x15 or 0x16 or 0x19) return [];
                if (x.line > 0 && (x.line < firstLn || x.line > lastLn)) return [];
                L.Add(x);
            }
            if (x == end) break;
        }
        return L;
    }

    static List<Tu> collectGotoTargetBlock(Tu tgtLbl, Tu excludeJump) {
        var L = new List<Tu>();
        for (var x = tgtLbl.next; !x.no; x = x.next) {
            if (x == excludeJump) return [];
            if (x.kind == 0x1a) return []; // don't cross another label
            if (x.kind == 0x13) return [];
            L.Add(x);
            if (x.op == 0x528 || (x.kind == 0x11 && alwaysJump(x))) return L;
            if (x.kind == 0x11) return []; // only straight-line tail blocks for IR goto_dup
            if (L.Count > 16) return [];
        }
        return [];
    }

    // ---- IR mutation implementations (all run on isolated Mem clones at 0x100b31b0) ----

    /// <summary>Invert if condition (single or compound short-circuit) and swap then/else arms.</summary>
    static void applyArmsTurn(
        Mem cm, long[] brPs, long ceP, long a0P, long a1P, long gP, long leP, long b0P, long b1P, long lEndP) {
        var ce = cm.tu(ceP);
        var a0 = cm.tu(a0P);
        var a1 = cm.tu(a1P);
        var g = cm.tu(gP);
        var le = cm.tu(leP);
        var b0 = cm.tu(b0P);
        var b1 = cm.tu(b1P);
        var lEnd = cm.tu(lEndP);

        // Create fresh label L_B right after ce (start of moved armB) and reuse le for moved armA after g
        var lB = cm.label(ce, new Bl(cm, 0));
        // Move armB right after lB, then move g right after armB, then move le right after g, then move armA right after le
        moveSliceAfter(b0, b1, lB);
        g.cut();
        g.after(b1);
        le.cut();
        le.after(g);
        moveSliceAfter(a0, a1, le);

        // Retarget compound condition branches:
        // Earlier branches targeting original L_else now go to lB (new armB);
        // Earlier branches targeting an internal L_then (a label right after ce, now moved with armA) already stay on armA!
        // Last branch `ce`: invert its condition and keep its target as `le` (which now marks armA!).
        for (int i = 0; i < brPs.Length - 1; i++) {
            var br = cm.tu(brPs[i]);
            if (br.label() == le) br.lead(lB);
        }
        FgDoEarlyLateFlowOptsOnce.turn(ce);
        ce.lead(le);
    }

    /// <summary>Move preceding assignment [p0..p1] into a new else arm after le (and optionally swap arms for else_first).</summary>
    static void applyElseIn(
        Mem cm, long p0P, long p1P, long leP, bool turnArms, long[] brPs, long ceP, long a0P, long a1P) {
        var p0 = cm.tu(p0P);
        var p1 = cm.tu(p1P);
        var le = cm.tu(leP);
        var lEnd = cm.label(le, new Bl(cm, 0));
        var g = cm.jump(lEnd, le.prev);
        moveSliceAfter(p0, p1, le);
        if (turnArms) {
            applyArmsTurn(cm, brPs, ceP, a0P, a1P, g.p, le.p, p0.p, p1.p, lEnd.p);
        }
    }

    /// <summary>Move pure else-arm [b0..b1] before condStart; remove elseGoto and redirect cond branches from le to lEnd.</summary>
    static void applyElseOut(
        Mem cm, long csP, long gP, long leP, long b0P, long b1P, long lEndP, long[] brPs) {
        var cs = cm.tu(csP);
        var g = cm.tu(gP);
        var le = cm.tu(leP);
        var b0 = cm.tu(b0P);
        var b1 = cm.tu(b1P);
        var lEnd = cm.tu(lEndP);

        moveSliceBefore(b0, b1, cs);
        foreach (long bp in brPs) {
            var br = cm.tu(bp);
            if (br.label() == le) br.lead(lEnd);
        }
        g.unhook();
        g.remove();
    }

    /// <summary>Swap arms and hoist original then-arm before inverted condition.</summary>
    static void applyElseOver(
        Mem cm, long csP, long[] brPs, long ceP, long a0P, long a1P, long gP, long leP, long b0P, long b1P, long lEndP) {
        applyArmsTurn(cm, brPs, ceP, a0P, a1P, gP, leP, b0P, b1P, lEndP);
        // After applyArmsTurn: original armA [a0..a1] is now in the else position right after `le`, before `lEnd`.
        applyElseOut(cm, csP, gP, leP, a0P, a1P, lEndP, brPs);
    }

    /// <summary>Rewrite `if (C) { ... v = A; } else { ... v = B; }` to write a nameless cls==3 temp `t` in both arms,
    /// then `v = t;` after `lEnd` (or substitute `t` directly into the single following use of `v`).</summary>
    static void applyToCmovTwoArm(
        Mem cm, long dstSymP, long dstType, long dstSize,
        long a0P, long a1P, long b0P, long b1P, long lEndP, bool intoUse) {
        var dstS = cm.sy(dstSymP);
        var aDef = lastInstrIn(cm.tu(a0P), cm.tu(a1P));
        var bDef = lastInstrIn(cm.tu(b0P), cm.tu(b1P));
        var lEnd = cm.tu(lEndP);
        if (aDef.no || bDef.no || !writesSym(aDef, dstSymP) || !writesSym(bDef, dstSymP)) return;

        // Allocate nameless cls==3 multi-def temp (exactly what MSVC front-end emits for `c ? a : b`)
        var tmp = cm.temp(dstType);
        tmp.size = dstSize;
        foreach (var d in aDef.dsts())
            if (d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == dstSymP) d.sym = cm.part(tmp, d.sym.off - dstS.off, d.type, d.size);
        foreach (var d in bDef.dsts())
            if (d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == dstSymP) d.sym = cm.part(tmp, d.sym.off - dstS.off, d.type, d.size);

        if (intoUse) {
            // Find the single read of dstSymP right after lEnd and replace it directly with tmp
            for (var t = lEnd.next; !t.no; t = t.next) {
                if (!t.instr) continue;
                if (readsSym(t, dstSymP)) {
                    foreach (var s in t.srcs())
                        if (s.kind is 1 or 2 && !s.sym.no && s.sym.@base.p == dstSymP)
                            s.sym = cm.part(tmp, s.sym.off - dstS.off, s.type, s.size);
                    return;
                }
                if (writesSym(t, dstSymP) || t.kind is 0xe or 0x11 or 0x13) break;
            }
        }
        long oldLine = cm.line; cm.line = aDef.line;
        var cp = cm.ins(0x510, dstType, makeVarOp(cm, dstS, dstType), lEnd.next, makeVarOp(cm, tmp, dstType));
        cp.line = aDef.line;
        cm.line = oldLine;
    }

    /// <summary>Rewrite `v = B; if (C) { v = A; }` to `tmp = B; if (C) { tmp = A; } v = tmp;`.</summary>
    static void applyToCmovPreInit(
        Mem cm, long dstSymP, long dstType, long dstSize,
        long p0P, long p1P, long a0P, long a1P, long leP, bool intoUse) {
        var dstS = cm.sy(dstSymP);
        var pDef = lastInstrIn(cm.tu(p0P), cm.tu(p1P));
        var aDef = lastInstrIn(cm.tu(a0P), cm.tu(a1P));
        var le = cm.tu(leP);
        if (pDef.no || aDef.no || !writesSym(pDef, dstSymP) || !writesSym(aDef, dstSymP)) return;

        var tmp = cm.temp(dstType);
        tmp.size = dstSize;
        foreach (var d in pDef.dsts())
            if (d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == dstSymP) d.sym = cm.part(tmp, d.sym.off - dstS.off, d.type, d.size);
        foreach (var d in aDef.dsts())
            if (d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == dstSymP) d.sym = cm.part(tmp, d.sym.off - dstS.off, d.type, d.size);

        long oldLine = cm.line; cm.line = aDef.line;
        var cp = cm.ins(0x510, dstType, makeVarOp(cm, dstS, dstType), le.next, makeVarOp(cm, tmp, dstType));
        cp.line = aDef.line;
        cm.line = oldLine;
    }

    /// <summary>Hoist memory-load chain in 1-arm `if (C) { v = *M; }` into a fresh local before `if (C)`,
    /// leaving `if (C) { v = fresh; }` so MscBuildQuestion 1004e330 emits cmov.</summary>
    void applyCmovHoist(
        Mem cm, long csP, long a0P, long a1P, long dstSymP, long dstType, long dstSize, long tuLn, int cSeq) {
        var cs = cm.tu(csP);
        var a0 = cm.tu(a0P);
        var a1 = cm.tu(a1P);
        var dstS = cm.sy(dstSymP);
        var aDef = lastInstrIn(a0, a1);
        if (aDef.no || !writesSym(aDef, dstSymP)) return;

        var fresh = makeFreshLocal(cm, dstType, dstSize, $"cm{cSeq}");
        // Retarget aDef to write `fresh` instead of `dstS`, hoist whole [a0..a1] right before `cs`,
        // and leave a single `dstS = fresh` in place inside the `if` arm!
        var anchor = a0.prev;
        foreach (var d in aDef.dsts())
            if (d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == dstSymP)
                d.sym = cm.part(fresh, d.sym.off - dstS.off, d.type, d.size);
        moveSliceBefore(a0, a1, cs);
        long oldLine = cm.line; cm.line = tuLn;
        var cp = cm.ins(0x510, dstType, makeVarOp(cm, dstS, dstType), anchor.next, makeVarOp(cm, fresh, dstType));
        cp.line = tuLn;
        cm.line = oldLine;
    }

    /// <summary>Factor identical trailing store `*p = A` / `*p = B` out of both arms into `u = A` / `u = B` + `*p = u` after lEnd.</summary>
    void applyBehindStore(
        Mem cm, long aStP, long bStP, long lEndP, long stType, long stSize, bool tempMode, int cSeq) {
        var aSt = cm.tu(aStP);
        var bSt = cm.tu(bStP);
        var lEnd = cm.tu(lEndP);
        Sy holder = tempMode ? cm.temp(stType) : makeFreshLocal(cm, stType, stSize, $"bh{cSeq}");
        holder.size = stSize;

        // Clone the destination memory operand before replacing it on aSt / bSt
        var memDstCopy = new Expr(cm).clone(aSt.dst);
        aSt.replace(aSt.dst, makeVarOp(cm, holder, stType));
        bSt.replace(bSt.dst, makeVarOp(cm, holder, stType));

        long oldLine = cm.line; cm.line = aSt.line;
        var st = cm.ins(0x510, stType, memDstCopy, lEnd.next, makeVarOp(cm, holder, stType));
        st.line = aSt.line;
        cm.line = oldLine;
    }

    /// <summary>Replace first RETURN tuple with `goto L_ret` jumping to identical second RETURN tuple.</summary>
    static void applyExitShare(Mem cm, long retAP, long retBP) {
        var retA = cm.tu(retAP);
        var retB = cm.tu(retBP);
        var lRet = cm.label(retB.prev, new Bl(cm, 0));
        long oldLine = cm.line; cm.line = retA.line;
        cm.jump(lRet, retA);
        cm.line = oldLine;
        retA.remove();
    }

    /// <summary>Clone trailing RETURN slice into armA (replacing elseGoto if present).</summary>
    static void applyExitPart(Mem cm, long[] retPs, long gP, long a1P, long leP) {
        var items = retPs.Select(p => cm.tu(p)).ToList();
        var g = cm.tu(gP);
        if (!g.no) {
            cloneSliceAfter(cm, items, g.prev);
            g.unhook();
            g.remove();
        } else {
            cloneSliceAfter(cm, items, cm.tu(a1P));
        }
    }

    /// <summary>Replace all RETURN expr tuples with `R = expr; goto L_exit;` + single `L_exit: RETURN R;` at function end.</summary>
    void applyExitResult(Mem cm, long[] retPs, long existingSymP, long retType, long retSize, int cSeq) {
        var rets = retPs.Select(p => cm.tu(p)).ToList();
        if (rets.Count < 2) return;
        Sy resSym = existingSymP != 0 ? cm.sy(existingSymP) : makeFreshLocal(cm, retType, retSize, $"rv{cSeq}");

        // Find EXIT tuple (kind 0x18) at end of function and insert `L_exit: RETURN resSym;` right before it
        Tu exitTu = cm.tu(0);
        for (var x = cm.last; !x.no; x = x.prev) {
            if (x.kind == 0x18) { exitTu = x; break; }
        }
        if (exitTu.no) return;

        var lExit = cm.label(exitTu.prev, new Bl(cm, 0));
        var finalRet = new Expr(cm).clone(rets[^1]);
        finalRet.replace(finalRet.src, makeVarOp(cm, resSym, retType));
        finalRet.line = rets[^1].line;
        finalRet.after(lExit);

        long oldLine = cm.line;
        foreach (var r in rets) {
            cm.line = r.line;
            var valCopy = new Expr(cm).clone(r.src);
            if (valCopy.kind == 7) valCopy.type = retType;
            // Skip self-assign `R = R;`
            if (!(valCopy.kind is 1 or 2 && !valCopy.sym.no && valCopy.sym.@base.p == resSym.p)) {
                var assign = cm.ins(0x510, retType, makeVarOp(cm, resSym, retType), r, valCopy);
                assign.line = r.line;
            }
            cm.jump(lExit, r);
            r.remove();
        }
        cm.line = oldLine;
    }

    /// <summary>Duplicate post-join tail slice [tailPs] into armA (moving joinLbl past the original tail).</summary>
    static void applyTailDup(Mem cm, long[] tailPs, long gP, long a1P, long jlP) {
        var items = tailPs.Select(p => cm.tu(p)).ToList();
        var g = cm.tu(gP);
        var jl = cm.tu(jlP);
        if (items.Count == 0) return;

        if (!g.no) {
            // `if (C) { A; goto L_end; } L_else: B; L_end: S;` -> `if (C) { A; S_copy; goto L_end; } L_else: B; S; L_end:`
            cloneSliceAfter(cm, items, g.prev);
            jl.cut();
            jl.after(items[^1]);
        } else {
            // `if (C) { A; } L_else: S;` -> `if (C) { A; S_copy; goto L_after; } L_else: S; L_after:`
            var lAfter = cm.label(items[^1], new Bl(cm, 0));
            var afterCopy = cloneSliceAfter(cm, items, cm.tu(a1P));
            long oldLine = cm.line; cm.line = items[0].line;
            cm.jump(lAfter, afterCopy);
            cm.line = oldLine;
        }
    }

    /// <summary>Factor identical trailing statement(s) out of both arms: delete aTail, move bTail right after lEnd.</summary>
    static void applyTailMerge(Mem cm, long[] aTailPs, long b0P, long b1P, long lEndP) {
        var b0 = cm.tu(b0P);
        var b1 = cm.tu(b1P);
        var lEnd = cm.tu(lEndP);
        foreach (long ap in aTailPs) cm.tu(ap).remove();
        moveSliceAfter(b0, b1, lEnd);
    }

    /// <summary>Move preceding statement [p0..p1] into armA and clone a copy into armB.</summary>
    static void applyHeadDup(Mem cm, long p0P, long p1P, long ceP, long leP) {
        var p0 = cm.tu(p0P);
        var p1 = cm.tu(p1P);
        var ce = cm.tu(ceP);
        var le = cm.tu(leP);
        var items = sliceInclusive(p0, p1);
        cloneSliceAfter(cm, items, le);
        moveSliceAfter(p0, p1, ce);
    }

    /// <summary>Replace `goto Lx;` with an inline clone of its straight-line target block [blkPs].</summary>
    static void applyGotoDup(Mem cm, long jP, long[] blkPs) {
        var j = cm.tu(jP);
        var items = blkPs.Select(p => cm.tu(p)).ToList();
        cloneSliceAfter(cm, items, j.prev);
        j.unhook();
        j.remove();
    }

    // ---- 1:1 C++ source rewrite helper (used by scripts/flowwhy.cs and rc/ wiring) ----

    /// <summary>Apply a FlowWhy proposal spec directly to C++ source text, returning the rewritten text (or null on failure).</summary>
    public static string? applyToSource(string text, string spec, out string status) {
        rcread.Src s;
        try { s = new rcread.Src(text); } catch { status = "parse-err"; return null; }
        var stepFn = step(spec, s);
        if (stepFn is null) { status = "step-null"; return null; }
        try {
            var o = stepFn(s);
            if (o is null) { status = "alt-null"; return null; }
            string u = o.text();
            if (u == text) { status = "no-change"; return null; }
            status = "ok";
            return u;
        } catch (Exception e) {
            status = "err:" + e.GetType().Name;
            return null;
        }
    }

    /// <summary>Convert a FlowWhy proposal spec into a reusable rcread Alt function on Src.</summary>
    public static Alt? step(string spec, rcread.Src s) {
        var parts = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        string kind = parts[0];

        if (kind == "exit_result") return rcalt.result();
        if (kind == "exit_result_in" && parts.Length == 2) {
            string v = parts[1];
            if (rcalt.lastvar(s) == v) return rcalt.result(own: true);
            return rcways.into(v);
        }
        if (kind == "goto_dup" && parts.Length == 2) {
            var lh = parts[1].Split('#');
            if (lh.Length != 2 || !long.TryParse(lh[1], out long occ)) return null;
            return rcways.dup(lh[0], occ);
        }

        // Parse optional count + @tuLine (e.g. `arms_turn @42` or `tail_dup_n 3@42`)
        long tuLine = -1, countArg = 0;
        if (parts.Length >= 2) {
            string a = parts[1];
            int atIdx = a.IndexOf('@');
            if (atIdx < 0 || !long.TryParse(a[(atIdx + 1)..], out tuLine)) return null;
            if (atIdx > 0 && !long.TryParse(a[..atIdx], out countArg)) return null;
        }
        if (tuLine < 0) return null;

        // Locate the matching `if` block node by exact body index (within +/-4 tolerance)
        var t = rcalt.tree(s);
        var blocks = mapBlockNodes(s, t);
        int guess = (int)(tuLine - 2 - s.decl.Count);
        (int bodyIdx, (string, long) key, Lst<rcalt.Nd> L, long i, rcalt.Nd? up)? hit = null;
        int bestDist = 5;
        foreach (var b in blocks) {
            if (!rcalt.isif(b.L[b.i])) continue;
            int d = Math.Abs(b.bodyIdx - guess);
            if (d < bestDist) { bestDist = d; hit = b; }
        }
        if (hit is null) return null;
        var k = hit.Value.key;

        return kind switch {
            "arms_turn" => rcalt.orelse(k, "turn"),
            "else_in" => rcalt.orelse(k, "in"),
            "else_first" => rcalt.orelse(k, "first"),
            "else_out" => rcalt.orelse(k, "out"),
            "else_over" => rcalt.orelse(k, "over"),
            "to_cmov" => rcalt.choice(k, false),
            "to_cmov_use" => rcalt.choice(k, true),
            "cmov_hoist" => cmovHoistAlt(k),
            "behind_cmov" => rcalt.behind(k, true),
            "behind_var" => rcalt.behind(k, false),
            "exit_share" => rcalt.share(k),
            "exit_part" => rcalt.part(k),
            "tail_dup" => rcalt.tail(k, false),
            "tail_put" => rcalt.tail(k, true),
            "tail_dup_n" => countArg > 0 ? rcalt.tails(k, countArg) : null,
            "tail_fork" => rcways.fork(k, 0, false),
            "tail_fork_turn" => rcways.fork(k, 0, true),
            "tail_merge" => tailMergeAlt(k),
            "head_dup" => rcalt.head(k),
            _ => null,
        };
    }

    static Alt cmovHoistAlt((string, long) k) => s => {
        var t = rcalt.tree(s);
        var w = rcalt.at(t, k, (L, i, _) => rcalt.isif(L[i]) && L[i].e is null && L[i].b!.Count == 1 && L[i].b![0].line);
        if (w is null) return null;
        var (L, i, _) = w.Value;
        var n = L[i];
        var m = rcalt.DEF.match(n.b![0].h);
        if (m is null) return null;
        string v = m.g(1), rhs = m.g(2);
        var (T, arr) = s.type(v);
        if (T is null || arr) return null;
        string nv = s.@new();
        L.Insert(i, new rcalt.Nd($"{nv} = {rhs};"));
        n.b[0] = new rcalt.Nd($"{v} = {nv};");
        return rcalt.made(s, t, [$"    {T} {nv};"]);
    };

    static Alt tailMergeAlt((string, long) k) => s => {
        var t = rcalt.tree(s);
        var w = rcalt.at(t, k, (L, i, _) => rcalt.isif(L[i]) && L[i].e is { Count: > 0 } && rcalt.common(L[i]) > 0);
        if (w is null) return null;
        var (L, i, _) = w.Value;
        var n = L[i];
        long q = rcalt.common(n);
        if (q <= 0 || n.b!.Count < q || n.e!.Count < q) return null;
        var tail = n.b.Cut(-q);
        var a = n.b.Cut(null, -q);
        var b = n.e.Cut(null, -q);
        var repl = new Lst<rcalt.Nd>();
        if (a.Count > 0 && b.Count > 0) repl.Add(new rcalt.Nd(n.h, a, b, "}"));
        else if (a.Count > 0) repl.Add(new rcalt.Nd(n.h, a, null, "}"));
        else if (b.Count > 0) repl.Add(new rcalt.Nd($"if ({rcalt.deny(rcalt.cond(n))}) {{", b, null, "}"));
        repl.Extend(tail);
        L.SetCut(i, i + 1, repl);
        return rcalt.made(s, t);
    };
}
