using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace model;

/// <summary>StackPack and frame layout asked backwards for stack object sizes, alignments, lifetimes/scopes, merges/splits, and ordering.
///
/// Given: Mem right before dop2_CodegenUpdate (0x10092120: MdmInitParamShadowUsage 1008f910,
/// StackPack::StkStackAlloc 10091da0, StackPack::colorElemental 10052ec0, MdmCalculateFrameInfo 1006c4c0),
/// our candidate C++ text, and the target machine instructions.
///
/// Phase 1 extracts every stack element (size, align, uses, conflict graph X, assigned place, entry-relative offset)
/// and aligns baseline machine code against target machine code to observe exact target entry-relative offsets
/// wantOff[v] and target frame size wantFrame.
///
/// Phase 2 runs an exact in-memory StackPack::colorElemental + QSortColors + MdmEstimateFrameInfo backward solver
/// (< 0.05 ms per candidate) across single moves and coupled 2-change moves, then verifies top winners end-to-end
/// through MdmCalculateFrameInfo + MdmInsertEntryExit + ToBytes.from(cm, 4) + EncodeFunction.bytes (~15-30 ms each):
///
///   - frame_shrink  [StackPack::colorElemental 10052ec0 / MdmCalculateFrameInfo 1006c4c0]
///       : shrink oversized struct/union/array/padded local to exact needed bytes (fixes +16B frame & shifts)
///   - frame_grow    [StackPack::AddStackElement 10091770 / StackPack::QSortColors 101884a0 / MdmSizeBasedAlignment 10197f60]
///       : grow local object to match target gap, push out of home slot, or change StackPack size/density order
///   - frame_align   [MdmSizeBasedAlignment 10197f60 / StackPack::allotemp 10047e30]
///       : add/remove __declspec(align(16/8)) on local object to match alignment gaps or eliminate +16B overshoot
///   - frame_scope   [StackPack::colorElemental 10052ec0 / StackPack::ComputeLocalLiveness 100d4540]
///       : narrow lifetime of one local (`scope`/`bscope`) or a disjoint pair (`bscope2`) via `{ ... }` scope marks,
///         or hoist declaration out of inner scope (`unscope`) to separate wrongly-shared slots
///   - frame_reuse   [StackPack::colorElemental 10052ec0 / StackPack::ComputeLocalLiveness 100d4540]
///       : merge two disjoint same-type locals that occupy the exact same target offset into one reused variable
///   - frame_merge   [StackPack::colorElemental 10052ec0 / StackPack::AddStackElement 10091770]
///       : combine two locals placed adjacently in the target frame into one struct at their exact relative offset
///   - frame_split   [StackPack::colorElemental 10052ec0]
///       : split a struct whose members map to non-contiguous target frame offsets into separate locals
///   - frame_order   [StackPack::AddStackElement 10091770 / StackPack::QSortColors 101884a0]
///       : reorder independent first/last uses (`use_swap`) or declarations (`decl_swap`) to flip equal-size/use ties
///   - frame_param   [StackPack::ColorStackElements 100e1b40 / MdmInitParamShadowUsage 1008f910]
///       : widen/narrow unused formal parameter (4B <-> 8B) to allow or block 8B local packing in its home slot
///   - frame_combo   [StackPack::colorElemental 10052ec0 / StackPack::QSortColors 101884a0 / MdmCalculateFrameInfo 1006c4c0]
///       : coupled 2-change atomic step (e.g. shrink+shrink, grow+shrink, unalign+shrink) discovered in the fast solver
/// </summary>
public sealed class FrameWhy {
    public const long at = BytesFromRegisters.at; // 0x10092120: entry of dop2_CodegenUpdate (before StackPack::StkStackAlloc 10091da0)

    public sealed record Detail(
        string name, string gate, int baseRows, int newRows, int baseSkel, int newSkel,
        long baseFrame, long newFrame, long ms, bool changed);

    /// <summary>One wrong frame placement diagnosed by comparing target bytes G against our post-NColor Mem.</summary>
    public sealed record WrongPlace(
        string name, long cls, long size, long align, long uses,
        long haveEntryOff, long wantEntryOff, long havePlace,
        int votes, int mismatches, string reason);

    /// <summary>One C++-realizable frame change with name, gate, in-memory action on a Mem behind NColor, and 1:1 C++ step.</summary>
    public sealed record FrameChange(
        string name, string gate, int gain, int simScore, long newFrame,
        Action<Mem> applyInMem, Alt textStep);

    /// <summary>Full Level-2 frame analysis result callable directly on a Mem standing behind NColor.</summary>
    public sealed class FrameReport {
        public long haveFrame, wantFrame, haveLocalArea, ncolorSaveDiff, stackPackAreaDiff;
        public int baseRows, bestRows, baseSkel, bestSkel;
        public int simTested, backReplayed;
        public double simUsPerTrial, replayMsPerTrial;
        public List<WrongPlace> wrongPlaces = [];
        public List<FrameChange> changes = [];
    }

    static readonly Regex VAR_NAME = new(@"^[av]\d+$", RegexOptions.Compiled);
    static readonly Regex FRAME_MEM_RX = new(@"\[(rsp|rbp)( [+-] 0x[0-9a-f]+| [+-] \d+)?((?: \+ \w+\*?\d?)?)\]", RegexOptions.Compiled);
    static readonly Regex SUB_RSP_RX = new(@"^rsp, (0x[0-9a-f]+|\d+)$", RegexOptions.Compiled);
    static readonly Regex STRUCT_U_RX = new(@"^struct (U_v\d+) \{ (.*) \};$", RegexOptions.Compiled);
    static readonly Regex UNION_U_RX = new(@"^union (U_v\d+) \{ (.*?)char all\[(\d+)\]; \};$", RegexOptions.Compiled);
    static readonly Regex UNION_MEM_RX = new(@"struct \{ (?:char p\[(\d+)\]; )?(\w+) f; \} m(\d+)_(\d+)_(\d+);", RegexOptions.Compiled);
    static readonly Regex DECL_RX = new(@"^(?<align>(?:__declspec\(align\(\d+\)\) )*)" +
        @"(?<vol>volatile )?(?<type>(?:struct \{[^}]*\}|\w+))\s+(?<var>v\d+)(?<arr>\[\d+\])?;$", RegexOptions.Compiled);
    static readonly Regex STRUCT_WRAP_RX = new(@"^struct \{ (\w+) o;(?: char x\[(\d+)\];)? \}$", RegexOptions.Compiled);
    static readonly Regex BTYPE_RX = new(@"^B(\d+)$", RegexOptions.Compiled);

    readonly Mem m;
    readonly Func<Mem>? freshMem;
    readonly string text;
    readonly Lst<rccmp.GI> want;
    readonly long va;

    public int baselineRows, baselineSkel, bestRows, bestSkel;
    public long wantFrame, haveFrame, wantPush, havePush, wantSub, haveSub, haveLocalArea;
    public long? wantCookieEntryOff, haveCookieEntryOff;
    public long ncolorSaveDiff, stackPackAreaDiff;
    public int frameOffsetDiffs, frameElements, alignedInstrs, totalInstrs;
    public int simTested, candidates, backReplayed, changed, failed;
    public long baselineMs, simMs, totalMs;
    public double simUsPerTrial, replayMsPerTrial;
    public string error = "";
    public List<WrongPlace> wrongPlaces = [];
    public List<FrameChange> frameChanges = [];
    public List<(string name, int gain, string gate)> proposals = [];
    public List<Detail> details = [];

    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    public FrameWhy(Mem m, string text, Lst<rccmp.GI> target, Func<Mem>? freshMem = null) {
        this.m = m;
        this.freshMem = freshMem;
        this.text = text;
        this.want = new Lst<rccmp.GI>(target.Where(g => !filler(g)));
        this.va = this.want.Count > 0 ? this.want[0].addr : 0x140000000;
    }

    /// <summary>Level-2 composable entry point: callable directly on any Mem standing behind NColor.</summary>
    public static FrameReport analyze(
        Mem m, string text, Lst<rccmp.GI> target,
        double budgetSec = 4.0, Func<Mem>? freshMem = null) {
        var w = new FrameWhy(m, text, target, freshMem);
        w.run(budgetSec);
        return new FrameReport {
            haveFrame = w.haveFrame,
            wantFrame = w.wantFrame,
            haveLocalArea = w.haveLocalArea,
            ncolorSaveDiff = w.ncolorSaveDiff,
            stackPackAreaDiff = w.stackPackAreaDiff,
            baseRows = w.baselineRows,
            bestRows = w.bestRows,
            baseSkel = w.baselineSkel,
            bestSkel = w.bestSkel,
            simTested = w.simTested,
            backReplayed = w.backReplayed,
            simUsPerTrial = w.simUsPerTrial,
            replayMsPerTrial = w.replayMsPerTrial,
            wrongPlaces = w.wrongPlaces,
            changes = w.frameChanges,
        };
    }

    /// <summary>Primary API: returns ranked (proposalSpec, row gain, gate) proposals.</summary>
    public static List<(string name, int gain, string gate)> ask(
        Mem m, string text, Lst<rccmp.GI> target,
        double budgetSec = 6.0, Func<Mem>? freshMem = null) {
        var w = new FrameWhy(m, text, target, freshMem);
        w.run(budgetSec);
        return w.proposals;
    }

    // ---- Mem snapshotting & cloning (isolated per replay, zero ReadProcessMemory after baseline) ----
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
        if (MEM_PAGE?.GetValue(finished) is not Dictionary<long, byte[]> fin) return;
        foreach (var (k, b) in fin) {
            if ((k << 12) < 0xE0000000 && !snap.pages.ContainsKey(k))
                snap.pages[k] = (byte[])b.Clone();
        }
    }

    // ---- Encoding & frame-place extraction ----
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

    static long parseDisp(string s) {
        string c = s.Replace(" ", "").Replace("+", "");
        if (c.StartsWith("-0x", StringComparison.OrdinalIgnoreCase)) return -Convert.ToInt64(c[3..], 16);
        if (c.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToInt64(c[2..], 16);
        return long.Parse(c);
    }

    /// <summary>Per-instruction entry-relative frame offset (null if no rsp/rbp mem operand), plus push/sub/xmmSave bytes.</summary>
    static (long?[] at, long push, long sub, long xmmSaves) framePlaces(Lst<rccmp.GI> I) {
        var at = new long?[I.Count];
        long sp = 0, push = 0, sub = 0, body = 0;
        long? bp = null;
        bool pro = true;
        var savedXmm = new HashSet<string>();
        for (int i = 0; i < I.Count; i++) {
            var x = I[i];
            long? e = null;
            var m = FRAME_MEM_RX.Match(x.ops);
            if (m.Success) {
                long d = m.Groups[2].Success ? parseDisp(m.Groups[2].Value) : 0;
                e = m.Groups[1].Value == "rsp" ? sp + d : (bp.HasValue ? bp.Value + d : null);
                // Detect prologue xmm6..xmm15 callee-saved register saves (`movaps [rsp+d], xmm6..15`)
                if (i < 40 && x.mn is "movaps" or "movdqa" or "movups" or "vmovaps" or "vmovdqa") {
                    var xm = Regex.Match(x.ops, @",\s*(xmm(?:[6-9]|1[0-5]))\b");
                    if (xm.Success) savedXmm.Add(xm.Groups[1].Value);
                }
            }
            if (x.mn == "lea" && x.ops.StartsWith("rbp, [rsp") && pro) bp = e;
            if (x.mn == "mov" && x.ops == "rbp, rsp" && pro) bp = sp;
            at[i] = e;
            if (x.mn == "push") { sp -= 8; if (pro) push += 8; }
            else if (x.mn == "pop") sp += 8;
            else if (x.mn == "sub" && SUB_RSP_RX.Match(x.ops) is { Success: true } sm) {
                long n = parseDisp(sm.Groups[1].Value);
                sp -= n; sub = n; body = sp; pro = false;
            } else if (x.mn == "add" && SUB_RSP_RX.Match(x.ops) is { Success: true } am) {
                sp += parseDisp(am.Groups[1].Value);
            } else if (x.mn is "ret" or "jmp" && !pro) {
                if (x.mn == "ret" || sp != body) sp = body;
            }
        }
        return (at, push, sub, savedXmm.Count * 16L);
    }

    /// <summary>Locate the entry-relative stack offset of the GS security cookie (`xor rax, rsp/rbp -> mov [rsp/rbp+D], rax` or epilogue `mov rcx, [rsp/rbp+D] -> xor rcx, rsp/rbp`).</summary>
    static long? findCookieEntryOff(Lst<rccmp.GI> I, long?[] places) {
        for (int i = 0; i < Math.Min(I.Count, 48); i++) {
            if (I[i].mn == "xor" && (I[i].ops == "rax, rsp" || I[i].ops == "rax, rbp")) {
                for (int j = i + 1; j <= Math.Min(I.Count - 1, i + 4); j++) {
                    if (I[j].mn == "mov" && I[j].ops.EndsWith(", rax") && places[j].HasValue)
                        return places[j];
                }
            }
        }
        for (int i = I.Count - 1; i >= Math.Max(0, I.Count - 48); i--) {
            if (I[i].mn == "xor" && (I[i].ops == "rcx, rsp" || I[i].ops == "rcx, rbp")) {
                for (int j = i - 1; j >= Math.Max(0, i - 4); j--) {
                    if (I[j].mn == "mov" && I[j].ops.StartsWith("rcx, ") && places[j].HasValue)
                        return places[j];
                }
            }
        }
        return null;
    }

    (int rows, int skel) scoreGIs(Lst<rccmp.GI> have) {
        var alike = new List<(int i, int j)>();
        var ops = rccmp.align(want, have, alike);
        int rows = 0, skel = 0;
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
                    if (!ok) rows++;
                }
            }
        }
        return (rows, skel);
    }

    static string readName(Mem mm, long fe) {
        if (fe == 0) return "";
        long np;
        try { np = mm.u32(fe + 4); } catch (MemoryError) { return ""; }
        if (np == 0) return "";
        string s = "";
        try {
            for (int i = 0; i < 64; i++) {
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

    static long bySizeAlign(long z) => z >= 64 ? 16 : z >= 8 ? 8 : z >= 2 ? 4 : 1;

    // ---- Extracted StackPack state (exact mirror of StackPack.cs 10091da0) ----
    sealed class Elem {
        public required int idx;
        public required long symP;
        public required long feP;
        public required long cls;
        public required string name;
        public required long size;
        public required long align;
        public required long uses;
        public required long ba;
        public required long paramSize;   // cls==5: round4(fe+0x1c)
        public required long paramPlace;  // cls==5: i32(fe+0x18)
        public required long gsLevel;     // 0 unless guarded buffer
        public required HashSet<int> conflicts;
        // Baseline assignment:
        public long havePlace;            // local offset >=0, or home >=8
        public long haveEntryOff;         // entry-relative (<0 local, >=8 home)
        // Target votes from aligned instructions:
        public Dictionary<long, int> wantVotes = [];
        public Dictionary<long, Dictionary<long, int>> memberWantVotes = []; // memberOff -> (wantEntryOff -> count)
        public long? wantEntryOff;
        public int wantVoteCount;
        public int mismatchCount;
    }

    sealed class SimColour {
        public HashSet<int> members = [];
        public HashSet<int> conflicts = [];
        public long size, uses, place, align, level;
    }

    sealed class PackState {
        public required List<Elem> elems;
        public required int own;
        public required int homes;
        public required long frameAlign;
        public required bool guard;
        public required long initDd14;
        public required bool partitionFlag;
        public required long argsArea;
        public required long fixedLocalExtra; // xmm saves + shrink-wrap saves
        public required long savedPushes;
        public required long alignGran;       // T(0x11698), typically 16
        public required bool extraAlignPad;   // (F+0x5c & 1) != 0
        public required long extraAlignBytes; // F+0x4c if extraAlignPad
        public required long baseLocalFloor;  // entry-relative offset of local-area 0 = -(push+sub) + argsArea
        public required long baseDd14;
        public required long baseTotalFrame;  // push + sub
        public required long cookieSize;      // 8 when /GS cookie is allocated at end of dd14, else 0
        public required long cookieAlign;     // 8 when /GS cookie is allocated, else 0
        public required HashSet<long> homeSavedPlaces; // param places (8,16,24,32) currently holding saved GPRs
        public long? haveCookieEntryOff;
        public long? wantCookieEntryOff;
    }

    sealed class SimResult {
        public required List<SimColour> colours;
        public required long[] places;        // per elem index (or merged index)
        public required long[] entryOffs;     // entry-relative offset per elem
        public required long dd14;            // pre-cookie dd14 (applySimToMem appends cookie)
        public required long totalFrame;      // push + sub
        public required long localFloor;
        public long? cookieEntryOff;
        public List<(long origOff, long origEnd, long place, long entryOff, bool inHome)>? isplitExtras;
        public required int score;            // lower is better: mismatched votes + frame penalty
        public required int offsetHits;
    }

    sealed class PackOverride {
        public Dictionary<int, long>? sizes;
        public Dictionary<int, long>? aligns;
        public Dictionary<int, long>? paramSizes;
        public List<(int a, int b)>? unconflict;
        public List<(int a, int b)>? forceConflict;
        public List<(int a, int b)>? orderSwaps;       // put b ahead of a in E when same size/uses
        public (int a, int b, long gap)? merge;        // merge b into a at offset sizeA + gap
        public (int x, long splitOff, long loUses, long hiUses, long loSz, long hiSz, long loAl, long hiAl)? split; // split elem x at splitOff
        public (int x, long padOff, long loSize, long loAlign, List<(long origOff, long origEnd, long sz, long al, long uses)> extras)? isplit;
        public (int keep, int drop)? reuse;            // fold elem drop into elem keep (same slot, combined uses)
    }

    static bool gsBuffer(Mem mm, long f) =>
        (mm.u32(mm.u32(mm.func) + 0x20) & 0x10000000) == 0 &&
        (mm.u32(f + 0x20) & 0x4000000) != 0 &&
        ((mm.u8(mm.func + 0xe4) & 8) != 0 || mm.i32(f + 0x1c) > 4);

    static bool gsGuarded(Mem mm) =>
        (mm.u8(mm.T(0x850) + 0x396) & 1) != 0 && mm.u32(mm.func + 0x68) != 0 ||
        (mm.u8(mm.func + 0xe4) & 1) != 0;

    static long gsLevel(Mem mm, long f) {
        if ((mm.u8(f + 0x3f) & 0x20) != 0) {
            if ((mm.u32(f + 0x20) & 0x4000000) == 0) return 1;
            if (mm.i32(f + 0x1c) > 4) return mm.i32(f + 0x68) < 3 ? 5 : 4;
        }
        if ((mm.u32(f + 0x20) & 0x4000000) == 0) return 1;
        var s = new Lowering(mm).user(f);
        return !s.no && Grg.parts(s).Any(y => (y.ba & 8) != 0) ? 2 : 3;
    }

    /// <summary>Mirror of StackPack.cs CollectStackElements + conflicts on a Mem stopped right before StkStackAlloc.go.</summary>
    static PackState? extractPackState(Mem prePackMem, Mem postFrameMem, long basePush, long baseSub) {
        long F = prePackMem.func;
        bool aligned = (prePackMem.u8(F + 0x5c) & 1) != 0;
        long first = prePackMem.T(0xdd1c);
        long initDd14 = (prePackMem.u32(F + 0xe8) & 0x8000000) != 0 ? 0x10 : 0;
        if (first != 0) {
            long fa0 = 1L << (int)(prePackMem.u8(first + 0x40) >> 4);
            long fz = prePackMem.u32(first + 0x1c);
            long sz = fa0 == 0 ? fz : (fz - 1 + fa0) & ~(fa0 - 1);
            long al = fa0 == 0 ? prePackMem.T(0x11698) : fa0;
            if (sz == 2) initDd14 = al > 1 ? (initDd14 + 1) & ~1L : (initDd14 - 1 + al) & ~(al - 1);
            else if (sz != 1) initDd14 = (initDd14 - 1 + al) & ~(al - 1);
            initDd14 += sz;
        }

        // Exact mirror of CollectStackElements 10091550 + AddStackElement 10091770
        var E = new List<Sy>();
        var uses = new Dictionary<long, long>();
        void add(Sy s) {
            s = s.@base;
            if (s.no || s.cls is < 3 or > 5) return;
            long f = prePackMem.u32(s.p + 4);
            if (f != 0 && f == first || aligned && f != 0 && (prePackMem.u8(f + 0x42) & 0x80) != 0) return;
            if ((s.ba & 0x40) != 0) s.ba |= 4;
            int i = E.IndexOf(s);
            if (i < 0) {
                i = E.FindIndex(y => y.size > s.size);
                if (i < 0) i = E.Count;
                E.Insert(i, s);
                uses[s.p] = 1;
                return;
            }
            long n = ++uses[s.p];
            int j = i;
            while (j > 0 && E[j - 1].size == s.size && uses[E[j - 1].p] < n) j--;
            if (j != i) { E.RemoveAt(i); E.Insert(j, s); }
        }
        foreach (var o in MdmInitParamShadowUsage.parameters(prePackMem)) if (o.kind == 2) add(o.sym);
        void of(Tu x) {
            if (x.op == 0x577) return;
            foreach (var o in x.srcs().Concat(x.dsts()).ToList()) switch (o.kind) {
                case 2 or 3: add(o.sym); break;
                case 5 or 6: if (!o.msym.no) add(o.msym); break;
                case 0xb: if (x.kind == 0x15 && x.op == 0x555) foreach (var s in prePackMem.inside(prePackMem.u32(o.p + 0x24))) add(s); break;
            }
        }
        foreach (var b in prePackMem.blocks())
            for (var x = b.first.next; x != b.end; x = x.next)
                if (x.instr) {
                    if (x.kind == 0x15 && x.op == 0x555) {
                        for (var y = prePackMem.tu(prePackMem.u32(x.p + 0x3c)); !y.no; y = y.next) if (y.instr) of(y);
                    } else of(x);
                }

        int N = E.Count, own = E.Count(s => s.cls == 5);
        if (N == own) return null;
        var num = new Dictionary<long, int>(N);
        for (int i = 0; i < N; i++) num[E[i].p] = i;

        // Exact mirror of ComputeLocalLiveness 100d4540 + ComputeLiveOnDef 100d3980 (StackPack.cs:132-165)
        int slot(Sy s) => num.TryGetValue(s.@base.p, out int n) ? n : -1;
        var setCache = new Dictionary<long, int[]>();
        long noneSet = prePackMem.T(0xec18);
        int[] placesOf(Tu o) {
            long s = o.kind == 6 ? o.aset : prePackMem.u32(o.p + 0x24);
            if (!setCache.TryGetValue(s, out var r))
                setCache[s] = r = [.. prePackMem.inside(s).Where(v => num.ContainsKey(v.p)).Select(v => num[v.p]).Distinct()];
            return r;
        }
        var blocks = prePackMem.blocks().ToList();
        var use = new Dictionary<long, HashSet<int>>();
        var def = new Dictionary<long, HashSet<int>>();
        var kill = new Dictionary<long, HashSet<int>>();
        var opens = new Dictionary<long, HashSet<int>>();
        var ownIdxs = Enumerable.Range(0, N).Where(i => E[i].cls == 5).ToList();
        bool fixedOne(Sy s) => noneSet != 0 && prePackMem.has(noneSet, s.id);
        foreach (var b in blocks) {
            var U = use[b.p] = []; var D = def[b.p] = []; var K = kill[b.p] = [];
            if (b == blocks[0]) D.UnionWith(ownIdxs);
            for (var x = b.first; x != b.end; x = x.next) if (x.instr) {
                void many(Tu o, Func<int, bool> fresh) { var h = placesOf(o).Where(fresh).ToHashSet(); if (h.Count > 0) opens[o.p] = h; }
                foreach (var o in x.srcs()) {
                    if (o.kind == 2) { if (slot(o.sym) is >= 0 and var n && !K.Contains(n)) { U.Add(n); if (!D.Contains(n)) opens[o.p] = [n]; } }
                    else if (o.kind is 6 or 0xb) many(o, i => { if (K.Contains(i)) return false; U.Add(i); return !D.Contains(i); });
                }
                foreach (var o in x.dsts()) {
                    if (o.kind == 2) { if (slot(o.sym) is >= 0 and var n) { bool neu = D.Add(n); if (neu) opens[o.p] = [n]; if (o.sym.@base == o.sym && !U.Contains(n) && (o.fl & 0x2000) == 0 && !fixedOne(o.sym)) K.Add(n); } }
                    else if (o.kind is 6 or 0xb) many(o, D.Add);
                }
            }
        }
        var In = blocks.ToDictionary(b => b.p, _ => new HashSet<int>());
        var Out = blocks.ToDictionary(b => b.p, _ => new HashSet<int>());
        var from = blocks.ToDictionary(b => b.p, _ => new HashSet<int>());
        var to = blocks.ToDictionary(b => b.p, b => new HashSet<int>(def[b.p]));
        for (bool again = true; again;) {
            again = false;
            foreach (var b in Enumerable.Reverse(blocks)) {
                int n = Out[b.p].Count + In[b.p].Count;
                foreach (var a in b.to()) Out[b.p].UnionWith(In[a.to.p]);
                In[b.p].UnionWith(use[b.p]);
                foreach (int i in Out[b.p]) if (!kill[b.p].Contains(i)) In[b.p].Add(i);
                again |= n != Out[b.p].Count + In[b.p].Count;
            }
        }
        for (bool again = true; again;) {
            again = false;
            foreach (var b in blocks) {
                int n = from[b.p].Count + to[b.p].Count;
                foreach (var a in b.from()) from[b.p].UnionWith(to[a.from.p]);
                to[b.p].UnionWith(from[b.p]);
                again |= n != from[b.p].Count + to[b.p].Count;
            }
        }
        var X = Enumerable.Range(0, N).Select(_ => new HashSet<int>()).ToArray();
        foreach (int i in ownIdxs) foreach (int j in ownIdxs) if (i != j) X[i].Add(j);
        foreach (var b in blocks) {
            var live = new HashSet<int>(Out[b.p].Where(to[b.p].Contains));
            var lost = new HashSet<int>(use[b.p].Where(i => !(In[b.p].Contains(i) && from[b.p].Contains(i))));
            var born = new HashSet<int>(def[b.p].Where(i => !from[b.p].Contains(i)));
            bool firstUse(Tu o, int i) => opens.TryGetValue(o.p, out var h) && h.Contains(i);
            void read(Tu o) {
                if (o.kind == 2) { if (slot(o.sym) is >= 0 and var n && !(lost.Contains(n) && firstUse(o, n))) live.Add(n); }
                else if (o.kind is 6 or 0xb) foreach (int i in placesOf(o)) if (!(lost.Contains(i) && firstUse(o, i))) live.Add(i);
            }
            for (var x = b.end.prev; ; x = x.prev) {
                if (x.instr) {
                    if (x.kind == 0xe || x.kind == 0x15 && x.op == 0x555 || x.op == 0x20c) {
                        foreach (var o in x.srcs()) if (o.kind == 2) read(o); else if (o.kind is 6 or 0xb) live.UnionWith(placesOf(o));
                        foreach (var o in x.dsts()) if (o.kind == 0xb) live.UnionWith(placesOf(o));
                    }
                    foreach (var o in x.dsts()) {
                        if (o.kind == 2) {
                            if (slot(o.sym) is >= 0 and var n) {
                                X[n].UnionWith(live);
                                if ((o.sym.@base == o.sym || born.Contains(n) && firstUse(o, n)) && !fixedOne(o.sym.@base)) live.Remove(n);
                            }
                        } else if (o.kind is 6 or 0xb) {
                            foreach (int i in placesOf(o)) { X[i].UnionWith(live); live.Add(i); }
                            foreach (int i in placesOf(o)) if (born.Contains(i) && firstUse(o, i)) live.Remove(i);
                        }
                    }
                    if (x.op == 0x114 && x.src.kind == 3 && slot(x.src.sym) is >= 0 and var k) X[k].UnionWith(live);
                    foreach (var o in x.srcs()) read(o);
                }
                if (x == b.first) break;
            }
        }

        bool guard = gsGuarded(prePackMem);
        long frameAl = prePackMem.u32(F + 0x4c) is var fa && fa != 0 ? fa : 0x10;
        int homes = prePackMem.u8(F + 0x9c) != 0 && prePackMem.T(0x116b8) == 0 ? own : 0;
        long argsArea = postFrameMem.i32(F + 0xa4);
        long alignGran = prePackMem.T(0x11698);
        if (alignGran == 0) alignGran = 16;
        long postDd14 = postFrameMem.T(0xdd14);
        long postSub = baseSub;
        long postPush = basePush;
        long localFloor = -(postPush + postSub) + argsArea;
        long postSaved = postFrameMem.u32(F + 0xa8);
        long baseLocalsRounded = (postDd14 + alignGran - 1) & ~(alignGran - 1);
        bool extraAl = (prePackMem.u8(F + 0x5c) & 1) != 0;
        long extraAlBytes = extraAl ? prePackMem.u32(F + 0x4c) : 0;
        // Derive exact fixedLocalExtra (xmm saves + shrink-wrap local GPR saves) from actual baseline sub
        long estNoExtra = baseLocalsRounded + argsArea + extraAlBytes;
        long rawExtra = postSub - estNoExtra;
        long fixedExtra = Math.Max(0, (rawExtra / 8) * 8);
        if (fixedExtra >= 8 && (fixedExtra % 16) != 0 &&
            ((baseLocalsRounded + (fixedExtra - 8) + argsArea + 8 + postSaved) % alignGran) != 0) {
            long earlyMask = postFrameMem.u32(F + 0xac);
            int earlyGprs = 0;
            for (int b = 0; b < 16; b++) if ((earlyMask & (1L << b)) != 0) earlyGprs++;
            long expectedMinLocal = postFrameMem.u8(F + 0x9d) < earlyGprs ? (earlyGprs - postFrameMem.u8(F + 0x9d)) * 8L : 0;
            if (fixedExtra - 8 >= expectedMinLocal) fixedExtra -= 8;
        }

        var elems = new List<Elem>(N);
        for (int i = 0; i < N; i++) {
            var s = E[i];
            long fe = prePackMem.u32(s.p + 4);
            string nm = symName(prePackMem, s);
            if (nm == "") nm = $"t{s.id}";
            long al = 1L << (int)Math.Max(0, s.align - 1);
            long pSize = s.cls == 5 && fe != 0 ? (prePackMem.u32(fe + 0x1c) + 3) & ~3L : 0;
            long pPlace = s.cls == 5 && fe != 0 ? prePackMem.i32(fe + 0x18) : 0;
            long gl = guard && fe != 0 && gsBuffer(prePackMem, fe) ? gsLevel(prePackMem, fe) : 0;
            elems.Add(new Elem {
                idx = i,
                symP = s.p,
                feP = fe,
                cls = s.cls,
                name = nm,
                size = s.size,
                align = al,
                uses = uses[s.p],
                ba = s.ba,
                paramSize = pSize,
                paramPlace = pPlace,
                gsLevel = gl,
                conflicts = X[i],
            });
        }

        bool partFlag = (prePackMem.u32(F + 0xe8) & 0x4000000) != 0 &&
            prePackMem.u32(F + 0x74) == 5 && prePackMem.u32(F + 0x78) == 5 && prePackMem.u32(F + 0x7c) == 5;

        long ckSz = 0, ckAl = 0;
        if ((postFrameMem.u8(postFrameMem.T(0x850) + 0x396) & 1) != 0 && postFrameMem.u32(F + 0x68) is var ck && ck != 0) {
            ckSz = postFrameMem.u32(ck + 0x1c);
            ckAl = 1L << (int)(postFrameMem.u8(ck + 0x40) >> 4);
        }
        var homeSavedPlaces = new HashSet<long>();
        long hCnt = postFrameMem.u8(F + 0x9d);
        for (int hi = 0; hi < hCnt && hi < 4; hi++)
            homeSavedPlaces.Add(8 + postFrameMem.u8(F + 0x9e + hi) * 8);

        return new PackState {
            elems = elems,
            own = own,
            homes = homes,
            frameAlign = frameAl,
            guard = guard,
            initDd14 = initDd14,
            partitionFlag = partFlag,
            argsArea = argsArea,
            fixedLocalExtra = fixedExtra,
            savedPushes = postSaved,
            alignGran = alignGran,
            extraAlignPad = extraAl,
            extraAlignBytes = extraAlBytes,
            baseLocalFloor = localFloor,
            baseDd14 = postDd14,
            baseTotalFrame = postPush + postSub,
            cookieSize = ckSz,
            cookieAlign = ckAl,
            homeSavedPlaces = homeSavedPlaces,
        };
    }

    static long simPlace(ref long dd14, long size, long align, long gran) {
        if (align == 0) align = gran;
        else size = (size - 1 + align) & ~(align - 1);
        long at = dd14;
        if (size == 2) {
            if (align > 1) at = (at + 1) & ~1L;
            else at = (at - 1 + align) & ~(align - 1);
        } else if (size != 1) {
            at = (at - 1 + align) & ~(align - 1);
        }
        dd14 = at + size;
        return at;
    }

    static void simQSort(List<SimColour> C, int first, int last) {
        static long worth(SimColour c) => c.size == 0 ? 0 : c.uses * 1000 / c.size;
        void swap(int a, int b) => (C[a], C[b]) = (C[b], C[a]);
        while (first < last) {
            swap(first, (first + last) / 2);
            int k = first;
            for (int i = first + 1; i <= last; i++) {
                var p = C[first];
                var c = C[i];
                if (p.level == c.level ? worth(p) < worth(c) : p.level > c.level) swap(++k, i);
            }
            swap(first, k);
            simQSort(C, first, k - 1);
            first = k + 1;
        }
    }

    /// <summary>Exact in-memory simulation of StackPack::ColorStackElements 100e1b40 + colorElemental 10052ec0
    /// + QSortColors 101884a0 + PartitionSortedColors 101e62c0 + MdmEstimateFrameInfo 1006b900 (< 0.05 ms).</summary>
    SimResult simStackPack(PackState ps, PackOverride? ov = null) {
        int N = ps.elems.Count;
        // Build working list of virtual elements (handling size/align/merge/split/reuse/order overrides)
        var vSize = new List<long>(N + 1);
        var vAlign = new List<long>(N + 1);
        var vUses = new List<long>(N + 1);
        var vCls = new List<long>(N + 1);
        var vBa = new List<long>(N + 1);
        var vPSize = new List<long>(N + 1);
        var vPPlace = new List<long>(N + 1);
        var vLevel = new List<long>(N + 1);
        var vConf = new List<HashSet<int>>(N + 1);
        var vOrig = new List<int>(N + 1); // original elem idx (-1 for split upper half)
        var origToVirt = new int[N];
        long mergeGapOffset = 0;
        int mergeA = -1, mergeB = -1, splitX = -1, splitHiVirt = -1, isplitX = -1, reuseKeep = -1, reuseDrop = -1;
        long splitOff = 0;
        var isplitExtraVirts = new List<int>();

        if (ov?.merge is var (ma, mb, mg)) { mergeA = ma; mergeB = mb; mergeGapOffset = mg; }
        if (ov?.split is { } sp0) { splitX = sp0.x; splitOff = sp0.splitOff; }
        if (ov?.isplit is { } isp0) { isplitX = isp0.x; }
        if (ov?.reuse is var (rk, rd)) { reuseKeep = rk; reuseDrop = rd; }

        for (int i = 0; i < N; i++) {
            if (i == mergeB || i == reuseDrop) { origToVirt[i] = -1; continue; }
            var e = ps.elems[i];
            int vi = vSize.Count;
            origToVirt[i] = vi;
            long sz = ov?.sizes is not null && ov.sizes.TryGetValue(i, out long osz) ? osz : e.size;
            long al = ov?.aligns is not null && ov.aligns.TryGetValue(i, out long oal) ? oal : e.align;
            long us = e.uses;
            long ba = e.ba;
            long pz = ov?.paramSizes is not null && ov.paramSizes.TryGetValue(i, out long opz) ? opz : e.paramSize;
            if (i == mergeA && mergeB >= 0) {
                var eb = ps.elems[mergeB];
                long szB = ov?.sizes is not null && ov.sizes.TryGetValue(mergeB, out long oszb) ? oszb : eb.size;
                long alB = ov?.aligns is not null && ov.aligns.TryGetValue(mergeB, out long oalb) ? oalb : eb.align;
                sz = Math.Max(sz, sz + mergeGapOffset + szB);
                al = Math.Max(al, Math.Max(alB, bySizeAlign(sz)));
                us += eb.uses;
            } else if (i == reuseKeep && reuseDrop >= 0) {
                var eb = ps.elems[reuseDrop];
                sz = Math.Max(sz, eb.size);
                al = Math.Max(al, eb.align);
                us += eb.uses;
            } else if (i == splitX && ov?.split is { } sp) {
                sz = sp.loSz > 0 ? sp.loSz : splitOff;
                al = sp.loAl > 0 ? sp.loAl : bySizeAlign(sz);
                us = Math.Max(1, sp.loUses);
            } else if (i == isplitX && ov?.isplit is { } isp) {
                sz = isp.loSize;
                al = isp.loAlign > 0 ? isp.loAlign : bySizeAlign(sz);
                long exUses = isp.extras.Sum(ex0 => ex0.uses);
                us = Math.Max(1, e.uses - exUses);
            }
            vSize.Add(sz);
            vAlign.Add(al);
            vUses.Add(us);
            vCls.Add(e.cls);
            vBa.Add(ba);
            vPSize.Add(pz);
            vPPlace.Add(e.paramPlace);
            vLevel.Add(e.gsLevel);
            vConf.Add([]);
            vOrig.Add(i);
        }

        if (splitX >= 0 && ov?.split is { } sp2) {
            var ex = ps.elems[splitX];
            splitHiVirt = vSize.Count;
            long hiSz = sp2.hiSz > 0 ? sp2.hiSz : Math.Max(1, ex.size - splitOff);
            long hiAl = sp2.hiAl > 0 ? sp2.hiAl : bySizeAlign(hiSz);
            vSize.Add(hiSz);
            vAlign.Add(hiAl);
            vUses.Add(Math.Max(1, sp2.hiUses));
            vCls.Add(ex.cls);
            vBa.Add(ex.ba);
            vPSize.Add(0);
            vPPlace.Add(0);
            vLevel.Add(ex.gsLevel);
            vConf.Add([]);
            vOrig.Add(-1);
        }

        if (isplitX >= 0 && ov?.isplit is { } isp2) {
            foreach (var ext in isp2.extras) {
                int ev = vSize.Count;
                isplitExtraVirts.Add(ev);
                vSize.Add(ext.sz);
                vAlign.Add(ext.al);
                vUses.Add(Math.Max(1, ext.uses));
                vCls.Add(4);
                vBa.Add(0);
                vPSize.Add(0);
                vPPlace.Add(0);
                vLevel.Add(0);
                vConf.Add([]);
                vOrig.Add(-1);
            }
        }

        int VN = vSize.Count;
        // Remap conflicts to virtual indices
        int mapOrig(int oi) {
            if (oi == mergeB) return origToVirt[mergeA];
            if (oi == reuseDrop) return origToVirt[reuseKeep];
            return origToVirt[oi];
        }
        for (int i = 0; i < N; i++) {
            int vi = mapOrig(i);
            if (vi < 0) continue;
            foreach (int j in ps.elems[i].conflicts) {
                int vj = mapOrig(j);
                if (vj >= 0 && vj != vi) {
                    vConf[vi].Add(vj);
                    if (i == splitX && splitHiVirt >= 0 && vj != splitHiVirt) vConf[splitHiVirt].Add(vj);
                    if (j == splitX && splitHiVirt >= 0 && vi != splitHiVirt) vConf[vi].Add(splitHiVirt);
                    if (i == isplitX && isplitExtraVirts.Count > 0 && vCls[vj] != 5) {
                        foreach (int ev in isplitExtraVirts) { vConf[ev].Add(vj); vConf[vj].Add(ev); }
                    }
                }
            }
        }
        if (splitX >= 0 && splitHiVirt >= 0) {
            int vlo = origToVirt[splitX];
            vConf[vlo].Add(splitHiVirt);
            vConf[splitHiVirt].Add(vlo);
        }
        if (isplitX >= 0 && isplitExtraVirts.Count > 0) {
            int vlo = origToVirt[isplitX];
            for (int a = 0; a < isplitExtraVirts.Count; a++) {
                int eva = isplitExtraVirts[a];
                vConf[vlo].Add(eva);
                vConf[eva].Add(vlo);
                for (int b = a + 1; b < isplitExtraVirts.Count; b++) {
                    int evb = isplitExtraVirts[b];
                    vConf[eva].Add(evb);
                    vConf[evb].Add(eva);
                }
            }
        }
        if (ov?.unconflict is not null) {
            foreach (var (a, b) in ov.unconflict) {
                int va0 = mapOrig(a), vb0 = mapOrig(b);
                if (va0 >= 0 && vb0 >= 0) {
                    vConf[va0].Remove(vb0);
                    vConf[vb0].Remove(va0);
                    vBa[va0] &= ~4L;
                    vBa[vb0] &= ~4L;
                }
            }
        }
        if (ov?.forceConflict is not null) {
            foreach (var (a, b) in ov.forceConflict) {
                int va0 = mapOrig(a), vb0 = mapOrig(b);
                if (va0 >= 0 && vb0 >= 0 && va0 != vb0) {
                    vConf[va0].Add(vb0);
                    vConf[vb0].Add(va0);
                }
            }
        }

        // Order virtual elements matching AddStackElement 10091770: (size ASC, uses DESC, original order)
        var order = Enumerable.Range(0, VN).ToList();
        var origPos = Enumerable.Range(0, VN).ToArray();
        if (ov?.orderSwaps is not null) {
            foreach (var (a, b) in ov.orderSwaps) {
                int va0 = mapOrig(a), vb0 = mapOrig(b);
                if (va0 >= 0 && vb0 >= 0 && origPos[va0] < origPos[vb0])
                    (origPos[va0], origPos[vb0]) = (origPos[vb0], origPos[va0]);
            }
        }
        order.Sort((x, y) => {
            int c = vSize[x].CompareTo(vSize[y]);
            if (c != 0) return c;
            c = vUses[y].CompareTo(vUses[x]);
            if (c != 0) return c;
            return origPos[x].CompareTo(origPos[y]);
        });

        // Build colours (exact mirror of StackPack.cs:167-196)
        var C = new List<SimColour>();
        var allV = Enumerable.Range(0, VN).ToList();
        long total = 0;
        int own = 0;
        foreach (int vi in order) {
            if (vCls[vi] != 5) continue;
            own++;
            if ((vBa[vi] & 4) != 0) vConf[vi].UnionWith(allV);
            var c = new SimColour { size = vPSize[vi], uses = vUses[vi], place = vPPlace[vi] };
            c.conflicts.UnionWith(vConf[vi]);
            c.members.Add(vi);
            C.Add(c);
        }
        int homes = ps.homes > 0 ? own : 0;
        bool fits(SimColour c, int vi) => !c.conflicts.Contains(vi) && !c.members.Overlaps(vConf[vi]);
        foreach (int vi in order) {
            if (vCls[vi] == 5) continue;
            if ((vBa[vi] & 4) != 0) vConf[vi].UnionWith(allV);
            long al = vAlign[vi];
            long sz = vSize[vi];
            bool open = false;
            void join(SimColour c) { c.members.Add(vi); c.conflicts.UnionWith(vConf[vi]); c.uses += vUses[vi]; }
            for (int h = 0; h < homes && !open; h++) {
                if (sz <= C[h].size && (C[h].place - 8) % al == 0 && !ps.guard && fits(C[h], vi)) {
                    join(C[h]);
                    open = true;
                }
            }
            for (int h = C.Count - 1; h >= own && !open; h--) {
                if (sz <= C[h].size * 2 && fits(C[h], vi)) {
                    var c = C[h];
                    join(c);
                    if (c.size < sz) { total += ((sz + 15) & ~15L) - c.size; c.size = sz; }
                    if (ps.guard && vLevel[vi] != 0) c.level = vLevel[vi];
                    c.align = Math.Max(c.align, Math.Min(al, ps.frameAlign));
                    open = true;
                }
            }
            if (open) continue;
            var n = new SimColour { size = sz, align = Math.Min(al, ps.frameAlign), level = ps.guard ? vLevel[vi] : 0 };
            join(n);
            C.Add(n);
            total += (sz + 15) & ~15L;
        }

        if (total > 0x80 || ps.guard) simQSort(C, own, C.Count - 1);
        if (total > 0x100 && ps.partitionFlag) {
            long tmpDd = ps.argsArea, start = 0;
            int p = -1, q = -1;
            for (int i = own; i < C.Count; i++) {
                long at = simPlace(ref tmpDd, C[i].size, C[i].align, ps.alignGran);
                if (p < 0 && at > 0x80) { p = i; start = at; }
                if (q < 0 && p >= 0 && at > start + 0x80) q = i;
            }
            if (p >= 0 && q >= 0) {
                var part = C.GetRange(p, q - p);
                C.RemoveRange(p, q - p);
                C.AddRange(part);
            }
        }

        long dd14 = ps.initDd14;
        var vPlace = new long[VN];
        var vInHome = new bool[VN];
        for (int k = 0; k < C.Count; k++) {
            long at = k < own ? C[k].place : simPlace(ref dd14, C[k].size, C[k].align, ps.alignGran);
            C[k].place = at;
            foreach (int vi in C[k].members) {
                vPlace[vi] = at;
                vInHome[vi] = k < own;
            }
        }

        // Compute resulting total frame size (MdmEstimateFrameInfo 1006b900) including GS cookie at end of dd14
        // and any saved GPRs displaced out of parameter home slots by newly-homed variables (e.g. isplit)
        long dd14AfterCookie = dd14;
        long? cookiePlace = null;
        if (ps.cookieSize > 0) cookiePlace = simPlace(ref dd14AfterCookie, ps.cookieSize, ps.cookieAlign, ps.alignGran);
        long displacedHomeBytes = 0;
        if (isplitX >= 0 && ps.homeSavedPlaces.Count > 0) {
            var newlyOccupied = new HashSet<long>();
            foreach (int ev in isplitExtraVirts)
                if (vInHome[ev] && ps.homeSavedPlaces.Contains(vPlace[ev])) newlyOccupied.Add(vPlace[ev]);
            if (newlyOccupied.Count > 0) {
                // Count total free home slots still available across all own params
                int stillFree = 0;
                for (int k = 0; k < own; k++) {
                    if (C[k].members.Count == 1) {
                        int origIdx = vOrig[C[k].members.First()];
                        if (origIdx >= 0 && ps.homeSavedPlaces.Contains(ps.elems[origIdx].paramPlace)) stillFree++;
                    }
                }
                int displaced = Math.Max(0, ps.homeSavedPlaces.Count - stillFree);
                displacedHomeBytes = displaced * 8L;
            }
        }
        long locRound = (dd14AfterCookie + ps.alignGran - 1) & ~(ps.alignGran - 1);
        long sub = locRound + ps.fixedLocalExtra + displacedHomeBytes + ps.argsArea;
        if (sub != 0 && (sub + 8 + ps.savedPushes) % ps.alignGran != 0) sub += 8;
        if (ps.extraAlignPad) sub += ps.extraAlignBytes;
        long totalFrame = ps.savedPushes + sub;
        long localFloor = -totalFrame + ps.argsArea;
        long? cookieEntryOff = cookiePlace.HasValue ? localFloor + cookiePlace.Value : null;

        List<(long origOff, long origEnd, long place, long entryOff, bool inHome)>? isplitExtrasRes = null;
        if (isplitX >= 0 && ov?.isplit is { } isp3 && isplitExtraVirts.Count == isp3.extras.Count) {
            isplitExtrasRes = new(isp3.extras.Count);
            for (int k = 0; k < isp3.extras.Count; k++) {
                int ev = isplitExtraVirts[k];
                long ent = vInHome[ev] ? vPlace[ev] : localFloor + vPlace[ev];
                isplitExtrasRes.Add((isp3.extras[k].origOff, isp3.extras[k].origEnd, vPlace[ev], ent, vInHome[ev]));
            }
        }

        var origPlaces = new long[N];
        var origEntry = new long[N];
        for (int i = 0; i < N; i++) {
            if (i == mergeB && mergeA >= 0) {
                int va0 = origToVirt[mergeA];
                long szA = ov?.sizes is not null && ov.sizes.TryGetValue(mergeA, out long osza) ? osza : ps.elems[mergeA].size;
                origPlaces[i] = vPlace[va0] + szA + mergeGapOffset;
                origEntry[i] = (vInHome[va0] ? vPlace[va0] : localFloor + vPlace[va0]) + szA + mergeGapOffset;
            } else if (i == reuseDrop && reuseKeep >= 0) {
                int vk = origToVirt[reuseKeep];
                origPlaces[i] = vPlace[vk];
                origEntry[i] = vInHome[vk] ? vPlace[vk] : localFloor + vPlace[vk];
            } else {
                int vi = origToVirt[i];
                origPlaces[i] = vPlace[vi];
                origEntry[i] = vInHome[vi] ? vPlace[vi] : localFloor + vPlace[vi];
            }
        }

        // Score against target wantEntryOff votes and StackPack-attributable frame size!
        // When NColor differs in callee-saved xmm/GPR saves (ncolorSaveDiff != 0), compare local-area offsets
        // shifted by ncolorSaveDiff (i.e. floor-relative) so FrameWhy fixes TRUE StackPack layout rather than
        // distorting dd14 to compensate for NColor's extra saved register!
        long saveShift = ncolorSaveDiff;
        long expectedFrameAfterStackPack = wantFrame - saveShift;
        int mis = 0, hits = 0;
        for (int i = 0; i < N; i++) {
            var e = ps.elems[i];
            if (i == splitX && splitHiVirt >= 0) {
                long loEnt = vInHome[origToVirt[splitX]] ? vPlace[origToVirt[splitX]] : localFloor + vPlace[origToVirt[splitX]];
                long hiEnt = vInHome[splitHiVirt] ? vPlace[splitHiVirt] : localFloor + vPlace[splitHiVirt];
                foreach (var (mOff, votes) in e.memberWantVotes) {
                    long actual = mOff < splitOff ? loEnt + mOff : hiEnt + (mOff - splitOff);
                    long adjActual = actual < 0 ? actual - saveShift : actual;
                    foreach (var (wOff, cnt) in votes) {
                        if (actual == wOff || adjActual == wOff) hits += cnt;
                        else mis += cnt;
                    }
                }
            } else if (i == isplitX && isplitExtrasRes is not null && ov?.isplit is { } isp4) {
                long loEnt = vInHome[origToVirt[isplitX]] ? vPlace[origToVirt[isplitX]] : localFloor + vPlace[origToVirt[isplitX]];
                foreach (var (mOff, votes) in e.memberWantVotes) {
                    long actual = loEnt + mOff;
                    foreach (var ext in isplitExtrasRes) {
                        if (mOff >= ext.origOff && mOff < ext.origEnd) { actual = ext.entryOff + (mOff - ext.origOff); break; }
                    }
                    long adjActual = actual < 0 ? actual - saveShift : actual;
                    foreach (var (wOff, cnt) in votes) {
                        if (actual == wOff || adjActual == wOff) hits += cnt;
                        else mis += cnt;
                    }
                }
            } else if (e.wantEntryOff.HasValue) {
                long adjEnt = origEntry[i] < 0 ? origEntry[i] - saveShift : origEntry[i];
                foreach (var (wOff, cnt) in e.wantVotes) {
                    if (origEntry[i] == wOff || adjEnt == wOff) hits += cnt;
                    else mis += cnt;
                }
            }
        }
        // Score GS cookie target offset (prologue store + epilogue check = 2 instructions)
        if (ps.wantCookieEntryOff is long wantCk && cookieEntryOff is long haveCk) {
            long adjCk = haveCk - saveShift;
            if (haveCk == wantCk || adjCk == wantCk) hits += 2;
            else mis += 2;
        }
        int framePen = totalFrame == expectedFrameAfterStackPack ? 0 : (int)Math.Min(12, Math.Abs(totalFrame - expectedFrameAfterStackPack) / 4 + 2);
        return new SimResult {
            colours = C,
            places = origPlaces,
            entryOffs = origEntry,
            dd14 = dd14,
            totalFrame = totalFrame,
            localFloor = localFloor,
            cookieEntryOff = cookieEntryOff,
            isplitExtras = isplitExtrasRes,
            score = mis * 3 + framePen,
            offsetHits = hits,
        };
    }

    /// <summary>Apply a SimResult directly to a cloned pre-StackPack Mem and replay MdmCalculateFrameInfo..EncodeFunction.bytes.</summary>
    static void applySimToMem(Mem cm, PackState ps, SimResult sim, PackOverride? ov) {
        long F = cm.func;
        // Apply size/align/paramSize overrides onto symbols so MdmCalculateFrameInfo / SymSetOffsets see them
        if (ov?.sizes is not null) {
            foreach (var (ei, nsz) in ov.sizes) {
                var e = ps.elems[ei];
                var s = cm.sy(e.symP);
                s.size = nsz;
                if (e.feP != 0) cm.w32(e.feP + 0x1c, nsz);
            }
        }
        if (ov?.aligns is not null) {
            foreach (var (ei, nal) in ov.aligns) {
                var e = ps.elems[ei];
                var s = cm.sy(e.symP);
                long lg = 1;
                for (long a = nal; a > 1; a >>= 1) lg++;
                s.align = lg;
                if (e.feP != 0) cm.w8(e.feP + 0x40, (cm.u8(e.feP + 0x40) & 0x0f) | ((lg - 1) << 4));
            }
        }
        if (ov?.paramSizes is not null) {
            foreach (var (ei, npz) in ov.paramSizes) {
                var e = ps.elems[ei];
                if (e.feP != 0) cm.w32(e.feP + 0x1c, npz);
            }
        }

        // Write StackPack result: T(0xdd14), overlay list T(0x11500), and per-symbol offsets
        cm.w32(cm.tls + 0xdd14, sim.dd14);
        cm.w32(cm.tls + 0x11500, 0);

        // Group elements by assigned place (home or local) to build overlay records T+0x11500
        var byPlace = new Dictionary<(bool home, long place), (long size, List<long> symPs)>();
        for (int i = 0; i < ps.elems.Count; i++) {
            var e = ps.elems[i];
            bool inHome = sim.entryOffs[i] >= 8;
            long pl = sim.places[i];
            long sz = ov?.isplit is { } ispSz && ispSz.x == i ? ispSz.loSize : e.size;
            if (ov?.isplit is { } ispSz2 && ispSz2.x == i) {
                cm.sy(e.symP).size = sz;
                if (e.feP != 0) cm.w32(e.feP + 0x1c, sz);
            }
            if (e.cls == 4 && e.feP != 0) {
                cm.w32(e.feP + 0x20, cm.u32(e.feP + 0x20) | 0x800);
                cm.w32(e.feP + 0x18, pl);
            } else {
                cm.w32(e.symP + 0x2c, pl);
            }
            cm.sy(e.symP).b9 |= 0x20;
            var key = (inHome, pl);
            if (!byPlace.TryGetValue(key, out var rec)) byPlace[key] = rec = (sz, []);
            rec.symPs.Add(e.symP);
            if (sz > rec.size) byPlace[key] = (sz, rec.symPs);
        }

        // If split override: adjust upper-half member displacements on splitX so Encode emits exact split offsets
        if (ov?.split is { } spApply) {
            var ex = ps.elems[spApply.x];
            long hiPlace = -1;
            foreach (var c in sim.colours) {
                if (c.members.Contains(ps.elems.Count)) { hiPlace = c.place; break; }
            }
            if (hiPlace >= 0) {
                long loPlace = sim.places[spApply.x];
                long delta = hiPlace - (loPlace + spApply.splitOff);
                if (delta != 0) {
                    foreach (var t in cm.list()) {
                        if (!t.instr) continue;
                        foreach (var o in t.srcs().Concat(t.dsts())) {
                            if (o.kind is 5 or 6 && !o.msym.no && o.msym.@base.p == ex.symP && o.disp >= spApply.splitOff)
                                o.disp += delta;
                        }
                    }
                }
            }
        }
        // If isplit override: materialize genuine cls=4 symbols for each split-out trailing field,
        // rebind their Tu operands, and register them in their assigned (home or local) overlay slot so MdmCalculateFrameInfo is 100% exact!
        if (ov?.isplit is { } ispApply && sim.isplitExtras is not null) {
            var ex = ps.elems[ispApply.x];
            var extSyms = new List<(long origOff, long origEnd, Sy sym)>(sim.isplitExtras.Count);
            foreach (var ext in sim.isplitExtras) {
                long esz = Math.Max(1, ext.origEnd - ext.origOff);
                long nfe = cm.alloc(0x70);
                cm.w8(nfe + 0x34, 1);
                cm.w8(nfe + 0x3f, 2);
                cm.w32(nfe + 0x18, ext.place);
                cm.w32(nfe + 0x1c, esz);
                cm.w32(nfe + 0x20, 0x800);
                var ns = cm.fresh(5);
                ns.cls = 4;
                ns.@base = ns;
                ns.size = esz;
                ns.align = esz >= 8 ? 4 : esz >= 4 ? 3 : 1;
                ns.b9 |= 0x20;
                cm.w32(ns.p + 4, nfe);
                var key = (ext.inHome, ext.place);
                if (!byPlace.TryGetValue(key, out var rec)) byPlace[key] = rec = (esz, []);
                rec.symPs.Add(ns.p);
                if (esz > rec.size) byPlace[key] = (esz, rec.symPs);
                extSyms.Add((ext.origOff, ext.origEnd, ns));
            }
            foreach (var t in cm.list()) {
                if (!t.instr) continue;
                foreach (var o in t.srcs().Concat(t.dsts())) {
                    if (o.kind is 5 or 6 && !o.msym.no && o.msym.@base.p == ex.symP) {
                        long effOff = o.msym.off + o.disp;
                        foreach (var (origOff, origEnd, ns) in extSyms) {
                            if (effOff >= origOff && effOff < origEnd) {
                                o.msym = ns;
                                o.disp = effOff - origOff;
                                break;
                            }
                        }
                    } else if (o.kind is 2 or 3 && !o.sym.no && o.sym.@base.p == ex.symP) {
                        long effOff = o.sym.off;
                        foreach (var (origOff, origEnd, ns) in extSyms) {
                            if (effOff >= origOff && effOff < origEnd) {
                                o.sym = ns;
                                break;
                            }
                        }
                    }
                }
            }
        }

        foreach (var ((_, pl), (sz, symPs)) in byPlace) {
            long r = cm.alloc(0x10);
            cm.w32(r, pl);
            cm.w32(r + 4, sz);
            cm.w32(r + 0xc, cm.T(0x11500));
            cm.w32(cm.tls + 0x11500, r);
            foreach (long sp0 in symPs) {
                long eNode = cm.alloc(8);
                cm.w32(eNode + 4, sp0);
                cm.w32(eNode, cm.u32(r + 8));
                cm.w32(r + 8, eNode);
            }
        }
        cm.w32(cm.tls + 0xebdc, 1);
        cm.w32(cm.tls + 0xec18, 0);
        if ((cm.u8(cm.T(0x850) + 0x396) & 1) != 0 && cm.u32(F + 0x68) is var ck && ck != 0) {
            long at = StkStackAlloc.place(cm, cm.u32(ck + 0x1c), 1L << (int)(cm.u8(ck + 0x40) >> 4));
            cm.w32(ck + 0x18, at);
            cm.w32(ck + 0x20, cm.u32(ck + 0x20) | 0x800);
            new Lowering(cm).user(ck).b9 |= 0x20;
        }
    }

    // ---- Source analysis helpers ----
    sealed class DeclInfo {
        public required string varName;
        public required int declIdx;
        public int declBodyIdx = -1;        // >=0 when declared on its own line inside a multi-line inner `{ ... }` block
        public required string rawDecl;
        public required string typeName;
        public required long explicitAlign; // 0 if none
        public required bool isVolatile;
        public required int arrCount;       // 0 if not array
        public required string kind;        // "struct_u", "union_u", "inline_struct", "wrap", "btype", "array", "scalar", "scoped"
        public string? headLine;
        public int headIdx = -1;
        public long curSize;
        public long minUsedSize;
        public List<(long off, long end, string type)> fields = [];
        public List<(long off, long end, string type, string name, bool isPad, long arrCount, string rawPart)> inlineFields = [];
        public List<(long trueOff, long end, string type, string rawMember, string accessName, long pad)> unionMembers = [];
        public (long off, string accessName, string rawPart)? sentinelField;
        public int firstBodyIdx = -1, lastBodyIdx = -1;
        public int firstDepth = -1, lastDepth = -1;
        public bool addrOnly;
        public bool addrTaken;
        public bool inInnerScope;
        public bool singleLineScope;
        public bool isMutableDecl => !singleLineScope && (declIdx >= 0 || declBodyIdx >= 0);
    }

    static long typeSizeOf(string t) => t switch {
        "s1" or "u1" or "char" or "bool" => 1,
        "s2" or "u2" or "short" => 2,
        "s4" or "u4" or "f4" or "int" or "float" => 4,
        "s8" or "u8" or "f8" or "P" or "PR" or "PC" or "PCR" or "PF" => 8,
        "__m128" or "__m128i" or "__m128d" => 16,
        _ => BTYPE_RX.Match(t) is { Success: true } bm ? long.Parse(bm.Groups[1].Value) : 0,
    };

    static long typeAlignOf(string t) => t switch {
        "s1" or "u1" or "char" or "bool" => 1,
        "s2" or "u2" or "short" => 2,
        "s4" or "u4" or "f4" or "int" or "float" => 4,
        "s8" or "u8" or "f8" or "P" or "PR" or "PC" or "PCR" or "PF" => 8,
        "__m128" or "__m128i" or "__m128d" => 16,
        _ => BTYPE_RX.Match(t) is { Success: true } bm ? Math.Min(8, Math.Max(1, bySizeAlign(long.Parse(bm.Groups[1].Value)))) : 8,
    };

    static (long size, long align) headStructMetrics(string line) {
        if (STRUCT_U_RX.Match(line) is { Success: true } sm) {
            long cur = 0, maxAl = 1;
            foreach (string part in sm.Groups[2].Value.Split(';', StringSplitOptions.RemoveEmptyEntries)) {
                string q = part.Trim();
                if (Regex.Match(q, @"^char p(\d+)\[(\d+)\]$") is { Success: true } pm) {
                    cur = Math.Max(cur, long.Parse(pm.Groups[1].Value) + long.Parse(pm.Groups[2].Value));
                } else if (Regex.Match(q, @"^(?:__declspec\(align\((\d+)\)\) )*(?:volatile )?(\w+) o(\d+)(?:\[(\d+)\])?$") is { Success: true } fm) {
                    string ft = fm.Groups[2].Value;
                    long off = long.Parse(fm.Groups[3].Value);
                    long cnt = fm.Groups[4].Success ? long.Parse(fm.Groups[4].Value) : 1;
                    long fa = fm.Groups[1].Success ? Math.Max(long.Parse(fm.Groups[1].Value), typeAlignOf(ft)) : typeAlignOf(ft);
                    maxAl = Math.Max(maxAl, fa);
                    cur = Math.Max(cur, off + Math.Max(1, typeSizeOf(ft)) * cnt);
                }
            }
            return (((cur + maxAl - 1) & ~(maxAl - 1)), maxAl);
        }
        if (UNION_U_RX.Match(line) is { Success: true } um) {
            long sz = long.Parse(um.Groups[3].Value), maxAl = 1;
            foreach (Match fm in UNION_MEM_RX.Matches(um.Groups[2].Value))
                maxAl = Math.Max(maxAl, typeAlignOf(fm.Groups[2].Value));
            return (((sz + maxAl - 1) & ~(maxAl - 1)), maxAl);
        }
        return (0, 1);
    }

    static DeclInfo? parseOneDecl(
        string d, int declIdx, int declBodyIdx, bool inInnerScope,
        Dictionary<string, (int idx, string line)> headStructs,
        Dictionary<string, (long size, long align)> headInfo,
        Dict<string, (long at, long n)> frameMap) {
        var dm = DECL_RX.Match(d);
        if (!dm.Success) return null;
        string v = dm.Groups["var"].Value;
        string ty = dm.Groups["type"].Value;
        string alStr = dm.Groups["align"].Value;
        long expAl = 0;
        foreach (Match am in Regex.Matches(alStr, @"align\((\d+)\)"))
            expAl = Math.Max(expAl, long.Parse(am.Groups[1].Value));
        bool isVol = dm.Groups["vol"].Success;
        int arrN = dm.Groups["arr"].Success ? int.Parse(dm.Groups["arr"].Value.Trim('[', ']')) : 0;

        var info = new DeclInfo {
            varName = v,
            declIdx = declIdx,
            declBodyIdx = declBodyIdx,
            rawDecl = d,
            typeName = ty,
            explicitAlign = expAl,
            isVolatile = isVol,
            arrCount = arrN,
            kind = "scalar",
            inInnerScope = inInnerScope,
        };

        if (headStructs.TryGetValue(ty, out var hs)) {
            info.headIdx = hs.idx;
            info.headLine = hs.line;
            if (STRUCT_U_RX.Match(hs.line) is { Success: true } sm) {
                info.kind = "struct_u";
                long cur = 0, maxReal = 0, maxAl = 1;
                foreach (string part in sm.Groups[2].Value.Split(';', StringSplitOptions.RemoveEmptyEntries)) {
                    string q = part.Trim();
                    var pm = Regex.Match(q, @"^char p(\d+)\[(\d+)\]$");
                    if (pm.Success) {
                        long off = long.Parse(pm.Groups[1].Value), len = long.Parse(pm.Groups[2].Value);
                        cur = Math.Max(cur, off + len);
                        continue;
                    }
                    var fm = Regex.Match(q, @"^(?:__declspec\(align\(\d+\)\) )*(?:volatile )?(\w+) o(\d+)(?:\[(\d+)\])?$");
                    if (fm.Success) {
                        string ft = fm.Groups[1].Value;
                        long off = long.Parse(fm.Groups[2].Value);
                        long cnt = fm.Groups[3].Success ? long.Parse(fm.Groups[3].Value) : 1;
                        long fsz = Math.Max(1, typeSizeOf(ft)) * cnt;
                        maxAl = Math.Max(maxAl, typeAlignOf(ft));
                        info.fields.Add((off, off + fsz, ft));
                        cur = Math.Max(cur, off + fsz);
                        maxReal = Math.Max(maxReal, off + fsz);
                    }
                }
                cur = (cur + maxAl - 1) & ~(maxAl - 1);
                info.curSize = frameMap.TryGet(v, out var fr) ? fr.n : cur;
                if (cur > info.curSize) info.curSize = cur;
                info.minUsedSize = maxReal > 0 ? maxReal : 1;
            } else if (UNION_U_RX.Match(hs.line) is { Success: true } um) {
                info.kind = "union_u";
                info.curSize = long.Parse(um.Groups[3].Value);
                long maxReal = 0;
                foreach (Match fm in UNION_MEM_RX.Matches(um.Groups[2].Value)) {
                    long pad = fm.Groups[1].Success ? long.Parse(fm.Groups[1].Value) : 0;
                    string ft = fm.Groups[2].Value;
                    long fAl = typeAlignOf(ft);
                    long trueOff = (pad + fAl - 1) & ~(fAl - 1);
                    long sz = Math.Max(1, typeSizeOf(ft));
                    string acc = $"m{fm.Groups[3].Value}_{fm.Groups[4].Value}_{fm.Groups[5].Value}.f";
                    maxReal = Math.Max(maxReal, trueOff + sz);
                    info.fields.Add((trueOff, trueOff + sz, ft));
                    info.unionMembers.Add((trueOff, trueOff + sz, ft, fm.Value, acc, pad));
                }
                info.minUsedSize = maxReal > 0 ? maxReal : 1;
            }
        } else if (STRUCT_WRAP_RX.Match(ty) is { Success: true } wm) {
            info.kind = "wrap";
            long innerSz = Math.Max(1, typeSizeOf(wm.Groups[1].Value));
            long pad = wm.Groups[2].Success ? long.Parse(wm.Groups[2].Value) : 0;
            info.curSize = innerSz + pad;
            info.minUsedSize = innerSz;
        } else if (ty.StartsWith("struct {") && ty.EndsWith('}')) {
            info.kind = "inline_struct";
            string inner = ty[8..^1].Trim();
            long cur = 0, maxAl = 1, maxReal = 0;
            foreach (string rawPart in inner.Split(';', StringSplitOptions.RemoveEmptyEntries)) {
                string q = rawPart.Trim();
                var fm = Regex.Match(q, @"^(?:__declspec\(align\((\d+)\)\) )*(?:volatile )?(\w+)\s+(\w+)(?:\[(\d+)\])?$");
                if (!fm.Success) continue;
                string ft = fm.Groups[2].Value;
                string fn = fm.Groups[3].Value;
                long cnt = fm.Groups[4].Success ? long.Parse(fm.Groups[4].Value) : 1;
                long fsz, fal;
                if (headInfo.TryGetValue(ft, out var hi)) { fsz = hi.size; fal = hi.align; }
                else { fsz = Math.Max(1, typeSizeOf(ft)); fal = typeAlignOf(ft); }
                if (fm.Groups[1].Success) fal = Math.Max(fal, long.Parse(fm.Groups[1].Value));
                if (BTYPE_RX.Match(ft) is { Success: true } btm) {
                    long bz = long.Parse(btm.Groups[1].Value);
                    fsz = bz;
                    fal = bz >= 8 && bz % 8 == 0 ? 8 : bz >= 4 && bz % 4 == 0 ? 4 : 1;
                }
                cur = (cur + fal - 1) & ~(fal - 1);
                long totalFsz = fsz * cnt;
                bool isPad = ft == "char" && Regex.IsMatch(fn, @"^[xp]\d*$") && cnt > 1;
                info.inlineFields.Add((cur, cur + totalFsz, ft, fn, isPad, cnt, q));
                if (!isPad) {
                    info.fields.Add((cur, cur + totalFsz, ft));
                    maxReal = Math.Max(maxReal, cur + totalFsz);
                }
                cur += totalFsz;
                maxAl = Math.Max(maxAl, fal);
            }
            info.curSize = (cur + maxAl - 1) & ~(maxAl - 1);
            info.minUsedSize = maxReal > 0 ? maxReal : 1;
        } else if (BTYPE_RX.Match(ty) is { Success: true } bm) {
            info.kind = "btype";
            info.curSize = long.Parse(bm.Groups[1].Value);
            info.minUsedSize = 1;
        } else if (arrN > 0) {
            info.kind = "array";
            long esz = Math.Max(1, typeSizeOf(ty));
            info.curSize = esz * arrN;
            info.minUsedSize = esz;
        } else {
            info.curSize = typeSizeOf(ty);
            info.minUsedSize = info.curSize;
        }
        return info;
    }

    static Dictionary<string, DeclInfo> parseDecls(rcread.Src src) {
        var res = new Dictionary<string, DeclInfo>();
        var headStructs = new Dictionary<string, (int idx, string line)>();
        var headInfo = new Dictionary<string, (long size, long align)>();
        for (int i = 0; i < src.head.Count; i++) {
            string h = src.head[i].Trim();
            if (STRUCT_U_RX.Match(h) is { Success: true } sm) {
                headStructs[sm.Groups[1].Value] = (i, h);
                headInfo[sm.Groups[1].Value] = headStructMetrics(h);
            } else if (UNION_U_RX.Match(h) is { Success: true } um) {
                headStructs[um.Groups[1].Value] = (i, h);
                headInfo[um.Groups[1].Value] = headStructMetrics(h);
            }
        }

        var frameMap = rcread.frame(src);
        for (int di = 0; di < src.decl.Count; di++) {
            if (parseOneDecl(src.decl[di].Trim(), di, -1, false, headStructs, headInfo, frameMap) is { } info)
                res[info.varName] = info;
        }

        // Scan body for live spans, brace depths, addrTaken, addrOnly, and inner-scope declarations (both `{ T v;` and multi-line block decls!)
        int depth = 0;
        var depths = new int[src.body.Count];
        for (int bi = 0; bi < src.body.Count; bi++) {
            string ln = src.body[bi];
            string trimmed = ln.Trim();
            if (ln.StartsWith('}') && !ln.EndsWith('{')) depth = Math.Max(0, depth - 1);
            depths[bi] = depth;
            if (ln.StartsWith('{') && ln.Contains(';') && Regex.Match(ln, @"^\{ .*?\b(v\d+)(?:\[\d+\])?;") is { Success: true } ism) {
                string iv = ism.Groups[1].Value;
                if (!res.ContainsKey(iv)) {
                    res[iv] = new DeclInfo {
                        varName = iv, declIdx = -1, rawDecl = ln, typeName = "", explicitAlign = 0,
                        isVolatile = false, arrCount = 0, kind = "scoped", inInnerScope = true, singleLineScope = true,
                        firstBodyIdx = bi, lastBodyIdx = bi, firstDepth = depth, lastDepth = depth,
                    };
                }
            } else if (depth > 0 && !trimmed.Contains('=') && !trimmed.Contains('(') &&
                       parseOneDecl(trimmed, -1, bi, true, headStructs, headInfo, frameMap) is { } binfo &&
                       !res.ContainsKey(binfo.varName)) {
                res[binfo.varName] = binfo;
            }
            if ((rcread.opens(ln) || ln.StartsWith('{')) && !ln.StartsWith('}')) depth++;
        }

        foreach (var (v, info) in res) {
            var rxAny = new Regex($@"\b{v}\b");
            var rxNonAddr = new Regex($@"(?<!&)\b{v}\b");
            bool anyNonAddr = false, anyAddr = false;
            long maxPtrOff = info.minUsedSize;
            var ptrOffRx = new Regex($@"\*\(\s*(?:volatile\s+)?(\w+)\*\s*\)\(\s*\(s8\)&{v}(?:\s*\+\s*(\d+)i64)?\s*\)");
            for (int bi = 0; bi < src.body.Count; bi++) {
                if (bi == info.declBodyIdx) continue;
                string ln = src.body[bi];
                if (!rxAny.IsMatch(ln)) continue;
                if (info.firstBodyIdx < 0) { info.firstBodyIdx = bi; info.firstDepth = depths[bi]; }
                info.lastBodyIdx = bi;
                info.lastDepth = depths[bi];
                if (ln.Contains("&" + v)) anyAddr = true;
                if (rxNonAddr.IsMatch(ln)) anyNonAddr = true;
                foreach (Match pm in ptrOffRx.Matches(ln)) {
                    long fsz = Math.Max(1, typeSizeOf(pm.Groups[1].Value));
                    long off = pm.Groups[2].Success ? long.Parse(pm.Groups[2].Value) : 0;
                    if (off + fsz > maxPtrOff) maxPtrOff = off + fsz;
                }
            }
            info.addrTaken = anyAddr;
            info.addrOnly = anyAddr && !anyNonAddr;
            if (maxPtrOff > info.minUsedSize) info.minUsedSize = maxPtrOff;

            // Detect trailing 1-byte past-the-end sentinel char field (only ever used via `&v.oK` or `&v.mK_6_0.f`)
            if (info.kind == "struct_u" && info.fields.Count >= 1) {
                var lastF = info.fields.OrderBy(f => f.end).Last();
                if (lastF.type == "char" && lastF.end - lastF.off == 1) {
                    string acc = $"o{lastF.off}";
                    var rxVal = new Regex($@"(?<!&)\b{v}\.{acc}\b");
                    var rxAddr = new Regex($@"&{v}\.{acc}\b");
                    bool usedByAddr = false, usedByVal = false;
                    for (int bi = 0; bi < src.body.Count; bi++) {
                        if (bi == info.declBodyIdx) continue;
                        if (rxAddr.IsMatch(src.body[bi])) usedByAddr = true;
                        if (rxVal.IsMatch(src.body[bi])) { usedByVal = true; break; }
                    }
                    if (usedByAddr && !usedByVal) {
                        info.sentinelField = (lastF.off, acc, $"char {acc}");
                        long prevMax = info.fields.Where(f => f.off != lastF.off).Select(f => f.end).DefaultIfEmpty(0).Max();
                        info.minUsedSize = Math.Max(1, Math.Min(lastF.off, Math.Max(prevMax, 1)));
                    }
                }
            } else if (info.kind == "union_u" && info.unionMembers.Count >= 2) {
                var lastM = info.unionMembers.OrderBy(m => m.end).Last();
                long prevMax = info.unionMembers.Where(m => m.accessName != lastM.accessName).Select(m => m.end).DefaultIfEmpty(0).Max();
                if (lastM.type == "char" && lastM.end - lastM.trueOff == 1 && prevMax <= lastM.trueOff) {
                    var rxVal = new Regex($@"(?<!&)\b{v}\.{Regex.Escape(lastM.accessName)}\b");
                    var rxAddr = new Regex($@"&{v}\.{Regex.Escape(lastM.accessName)}\b");
                    bool usedByAddr = false, usedByVal = false;
                    for (int bi = 0; bi < src.body.Count; bi++) {
                        if (bi == info.declBodyIdx) continue;
                        if (rxAddr.IsMatch(src.body[bi])) usedByAddr = true;
                        if (rxVal.IsMatch(src.body[bi])) { usedByVal = true; break; }
                    }
                    if (usedByAddr && !usedByVal) {
                        info.sentinelField = (lastM.trueOff, lastM.accessName, lastM.rawMember);
                        info.minUsedSize = Math.Max(1, prevMax);
                    }
                }
            }
        }
        return res;
    }

    /// <summary>Check if [first..last] in src.body is a safe straight-line span to wrap in `{ Decl; ... }`.</summary>
    static bool canBlockScope(rcread.Src src, int first, int last) {
        if (first < 0 || last < first || last >= src.body.Count) return false;
        int d = 0;
        for (int i = 0; i < first; i++) {
            string ln = src.body[i];
            if (ln.StartsWith('}') && ln.EndsWith('{')) continue;
            if (rcread.opens(ln) || ln.StartsWith('{')) d++;
            else if (ln.StartsWith('}')) d--;
        }
        int baseD = d;
        for (int i = first; i <= last; i++) {
            string ln = src.body[i];
            if (Regex.IsMatch(ln, @"^L\d+: ;$")) return false; // don't put jump labels inside a new inner block
            if (ln.StartsWith('}') && ln.EndsWith('{')) {
                if (d <= baseD) return false; // crosses else boundary of an outer if!
                continue;
            }
            if (rcread.opens(ln) || ln.StartsWith('{')) d++;
            else if (ln.StartsWith('}')) {
                d--;
                if (d < baseD) return false; // exits enclosing block!
            }
        }
        return d == baseD;
    }

    /// <summary>Check if vA and vB have strictly disjoint body spans and compatible types for variable reuse.</summary>
    static bool canReuse(rcread.Src src, DeclInfo a, DeclInfo b) {
        if (a.inInnerScope || b.inInnerScope || a.isVolatile || b.isVolatile) return false;
        if (a.firstBodyIdx < 0 || b.firstBodyIdx < 0) return false;
        var (lo, hi) = a.firstBodyIdx < b.firstBodyIdx ? (a, b) : (b, a);
        if (lo.lastBodyIdx >= hi.firstBodyIdx) return false;
        // Guard against a backward goto jumping from at/after hi back to before/inside lo
        var labelPos = new Dictionary<string, int>();
        for (int i = 0; i < src.body.Count; i++) {
            if (Regex.Match(src.body[i], @"^(L\d+): ;$") is { Success: true } lm) labelPos[lm.Groups[1].Value] = i;
        }
        for (int i = hi.firstBodyIdx; i < src.body.Count; i++) {
            if (Regex.Match(src.body[i], @"\bgoto (L\d+);") is { Success: true } gm &&
                labelPos.TryGetValue(gm.Groups[1].Value, out int lp) && lp <= lo.lastBodyIdx)
                return false;
        }
        if (a.kind != b.kind) return false;
        if (a.kind == "scalar") return a.typeName == b.typeName;
        if (a.kind == "btype") return a.curSize == b.curSize;
        if (a.kind is "struct_u" or "union_u" && a.headLine is not null && b.headLine is not null) {
            string ba = a.headLine.Replace(a.typeName, "U_X");
            string bb = b.headLine.Replace(b.typeName, "U_X");
            return ba == bb;
        }
        return false;
    }

    sealed record Cand(string name, string gate, int simScore, PackOverride ov);

    public void run(double budgetSec = 6.0) {
        var totalSw = Stopwatch.StartNew();
        long budgetDeadline = Environment.TickCount64 + Math.Max(500, (long)(budgetSec * 1000.0));
        proposals = [];
        details = [];

        bool dbg = Environment.GetEnvironmentVariable("FRW_DBG") == "1";
        void log(string s0) { if (dbg) { Console.Error.WriteLine($"[FRW {totalSw.ElapsedMilliseconds}ms] {s0}"); Console.Error.Flush(); } }
        log("start");
        // 1. Snapshot clean pre-dop2_CodegenUpdate Mem and run baseline through StackPack + Encode
        var preSnap = snapshot(m);
        var sw = Stopwatch.StartNew();
        var bm = cloneFrom(preSnap);
        bm.deadlineTicks = budgetDeadline;
        MemSnap? prePackSnap = null;
        List<int>? baseBytes;
        Dictionary<int, Tu> offToTu;
        try {
            // Run dop2_CodegenUpdate up to StkStackAlloc, snapshot right before StackPack!
            long F = bm.func;
            bm.w32(bm.tls + 0xdcbc, 0);
            if (bm.T(0xf6d8) != 0 || bm.glob(0x103e785c) == 0)
                throw new NotImplementedException("the simple register allocator");
            if (!Chain2.optimizing(bm)) NColor.run(bm);
            bm.w32(bm.tls + 0xdcbc, 0);
            dop2_CodegenUpdate.align(bm);
            MdmInsertEntryExit.bases(bm);
            bm.w32(bm.tls + 0xdcbc, 0);
            if ((bm.u32(F + 0xe4) & 0xa00000) != 0 && (bm.u32(F + 0xe4) & 0x80000) == 0)
                RgnMdInitializeUWHelper.run(bm);
            if (Chain2.optimizing(bm)) MdmInitParamShadowUsage.run(bm);
            bm.w32(bm.tls + 0xdcbc, 0);
            prePackSnap = snapshot(bm);
            log("prePackSnap ok");

            StkStackAlloc.go(bm);
            log("StkStackAlloc ok");
            bm.w32(bm.tls + 0xdcbc, 0);
            MdmCalculateFrameInfo.run(bm);
            bm.w32(bm.tls + 0xdcbc, 0);
            MdmInsertEntryExit.run(bm);
            bm.w32(bm.tls + 0xdcbc, 0);
            ToBytes.from(bm, 4);
            baseBytes = encodeWithMap(bm, out offToTu);
            log($"encode ok bytes={baseBytes.Count}");
        } catch (Exception e) {
            error = $"baseline: {e.GetType().Name}: {e.Message}";
            totalMs = totalSw.ElapsedMilliseconds;
            return;
        }
        baselineMs = sw.ElapsedMilliseconds;
        bm.deadlineTicks = 0;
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

        (baselineRows, baselineSkel) = scoreGIs(baseGIs);
        bestRows = baselineRows;
        bestSkel = baselineSkel;
        if (baselineRows == 0) { totalMs = totalSw.ElapsedMilliseconds; return; }

        // 2. Extract target & baseline frame places (including GS cookie) and StackPack state
        var (gPlaces, gPush, gSub, gXmm) = framePlaces(want);
        var (oPlaces, oPush, oSub, oXmm) = framePlaces(baseGIs);
        wantPush = gPush; wantSub = gSub; wantFrame = gPush + gSub;
        havePush = oPush; haveSub = oSub; haveFrame = oPush + oSub;
        wantCookieEntryOff = findCookieEntryOff(want, gPlaces);
        haveCookieEntryOff = findCookieEntryOff(baseGIs, oPlaces);
        // Separate NColor callee-saved register diff (xmm6..15 + push parity) from StackPack local-area diff!
        long pushRoundDelta = ((gPush + 8) & ~15L) - ((oPush + 8) & ~15L);
        ncolorSaveDiff = (gXmm - oXmm) + pushRoundDelta;
        stackPackAreaDiff = (wantFrame - haveFrame) - ncolorSaveDiff;

        var prePackMem = cloneFrom(prePackSnap!);
        prePackMem.deadlineTicks = budgetDeadline;
        var ps = extractPackState(prePackMem, bm, oPush, oSub);
        prePackMem.deadlineTicks = 0;
        if (ps is null) { totalMs = totalSw.ElapsedMilliseconds; return; }
        ps.haveCookieEntryOff = haveCookieEntryOff;
        ps.wantCookieEntryOff = wantCookieEntryOff;
        // prePackMem only READ process pages during extractPackState (zero writes), so warming prePackSnap from it is 100% clean!
        warmProcessPages(prePackSnap!, prePackMem);
        log($"extractPackState ok elems={ps.elems.Count} own={ps.own} ckHave={haveCookieEntryOff} ckWant={wantCookieEntryOff}");
        haveLocalArea = ps.baseDd14;
        frameElements = ps.elems.Count;

        // Baseline simulation -> populates exact havePlace & haveEntryOff for every element
        var baseSim = simStackPack(ps);
        for (int i = 0; i < ps.elems.Count; i++) {
            ps.elems[i].havePlace = baseSim.places[i];
            ps.elems[i].haveEntryOff = baseSim.entryOffs[i];
        }
        var symToElem = new Dictionary<long, int>();
        var nameToElem = new Dictionary<string, int>();
        for (int i = 0; i < ps.elems.Count; i++) {
            symToElem[ps.elems[i].symP] = i;
            nameToElem.TryAdd(ps.elems[i].name, i);
        }

        // 3. Align target G vs baseline O and attribute frame-offset votes directly to StackPack elements
        var alignOps = rccmp.align(want, baseGIs);
        void votePair(int gi, int oj) {
            if (gi < 0 || gi >= gPlaces.Length || oj < 0 || oj >= oPlaces.Length) return;
            if (gPlaces[gi] is not long gp || oPlaces[oj] is not long op) return;
            if (gp != op) frameOffsetDiffs++;
            var tu = giToTu[oj];
            if (tu is null) return;
            // Find the stack symbol referenced by this machine instruction
            Sy? hitSy = null;
            foreach (var o in tu.srcs().Concat(tu.dsts())) {
                if (o.kind is 5 or 6 && !o.msym.no && symToElem.ContainsKey(o.msym.@base.p)) { hitSy = o.msym.@base; break; }
                if (o.kind is 2 or 3 && !o.sym.no && symToElem.ContainsKey(o.sym.@base.p)) { hitSy = o.sym.@base; break; }
            }
            if (hitSy is null || !symToElem.TryGetValue(hitSy.p, out int ei)) return;
            var el = ps.elems[ei];
            long memberOff = op - el.haveEntryOff;
            if (memberOff < 0 || memberOff > Math.Max(el.size, 8)) return;
            long wantBase = gp - memberOff;
            el.wantVotes[wantBase] = el.wantVotes.GetValueOrDefault(wantBase) + 1;
            if (!el.memberWantVotes.TryGetValue(memberOff, out var mv)) el.memberWantVotes[memberOff] = mv = [];
            mv[gp] = mv.GetValueOrDefault(gp) + 1;
            if (gp != op) el.mismatchCount++;
        }

        foreach (var (tag, i1, i2, j1, j2) in alignOps) {
            if (tag == "equal") {
                for (long k = 0; k < i2 - i1; k++) votePair((int)(i1 + k), (int)(j1 + k));
            } else if (tag == "replace" && (i2 - i1) == (j2 - j1)) {
                for (long k = 0; k < i2 - i1; k++) {
                    int gi = (int)(i1 + k), oj = (int)(j1 + k);
                    if (want[gi].mn == baseGIs[oj].mn) votePair(gi, oj);
                }
            } else if (tag == "replace") {
                // Match same-mnemonic frame instructions inside replace hunks (ordered greedy match up to 24 instrs)
                int lenG = (int)(i2 - i1), lenO = (int)(j2 - j1);
                if (lenG <= 24 && lenO <= 24) {
                    int nextO = (int)j1;
                    for (int gi = (int)i1; gi < i2; gi++) {
                        if (gPlaces[gi] is null) continue;
                        for (int oj = nextO; oj < j2; oj++) {
                            if (oPlaces[oj] is null) continue;
                            if (want[gi].mn == baseGIs[oj].mn) {
                                votePair(gi, oj);
                                nextO = oj + 1;
                                break;
                            }
                        }
                    }
                }
            }
        }

        foreach (var el in ps.elems) {
            if (el.wantVotes.Count == 0) continue;
            var best = el.wantVotes.OrderByDescending(kv => kv.Value).First();
            el.wantEntryOff = best.Key;
            el.wantVoteCount = best.Value;
        }

        // Re-score baseline now that wantVotes are populated and build structured WrongPlace diagnostics
        baseSim = simStackPack(ps);
        wrongPlaces = [];
        frameChanges = [];
        bool cookieMismatch = wantCookieEntryOff.HasValue && haveCookieEntryOff.HasValue && wantCookieEntryOff.Value != haveCookieEntryOff.Value;
        bool hasFrameProblem = (wantFrame != haveFrame) || frameOffsetDiffs > 0 || cookieMismatch || ps.elems.Any(e => e.mismatchCount > 0);
        if (!hasFrameProblem) { totalMs = totalSw.ElapsedMilliseconds; return; }

        rcread.Src? src = null;
        try { src = new rcread.Src(text); } catch { }
        if (src is null) { totalMs = totalSw.ElapsedMilliseconds; return; }

        var decls = parseDecls(src);
        foreach (var el in ps.elems) {
            if (!el.wantEntryOff.HasValue || el.mismatchCount == 0) continue;
            long wo = el.wantEntryOff.Value;
            string reason = "offset_mismatch";
            if ((el.haveEntryOff >= 8) != (wo >= 8)) reason = wo >= 8 ? "want_home_slot" : "want_local_slot";
            else if (ps.elems.Any(o => o.idx != el.idx && o.wantEntryOff == wo && o.haveEntryOff != el.haveEntryOff)) reason = "shared_slot_needed";
            else if (ps.elems.Any(o => o.idx != el.idx && o.haveEntryOff == el.haveEntryOff && o.wantEntryOff != wo)) reason = "wrongly_shared";
            else if (el.memberWantVotes.Count >= 2 &&
                     el.memberWantVotes.OrderBy(kv => kv.Key).Select(kv => (m: kv.Key, w: kv.Value.OrderByDescending(p => p.Value).First().Key))
                        .Zip(el.memberWantVotes.OrderBy(kv => kv.Key).Select(kv => (m: kv.Key, w: kv.Value.OrderByDescending(p => p.Value).First().Key)).Skip(1))
                        .Any(p => p.Second.w - p.First.w != p.Second.m - p.First.m)) reason = "split_noncontiguous";
            else if (decls.TryGetValue(el.name, out var di0) && di0.curSize > di0.minUsedSize && wantFrame < haveFrame) reason = "oversized";
            else if (ps.elems.Any(o => o.idx != el.idx && o.wantEntryOff is long owo &&
                     ((el.haveEntryOff < o.haveEntryOff && wo > owo) || (el.haveEntryOff > o.haveEntryOff && wo < owo)))) reason = "order_swap";
            else if (Math.Abs(wo - el.haveEntryOff) == Math.Abs(wantFrame - haveFrame) && wantFrame != haveFrame) reason = "frame_size_shift";
            wrongPlaces.Add(new WrongPlace(el.name, el.cls, el.size, el.align, el.uses,
                el.haveEntryOff, wo, el.havePlace, el.wantVoteCount, el.mismatchCount, reason));
        }
        if (cookieMismatch) {
            long ckPlace = baseSim.cookieEntryOff.HasValue ? baseSim.cookieEntryOff.Value - baseSim.localFloor : ps.baseDd14;
            wrongPlaces.Add(new WrongPlace("__security_cookie", 4, ps.cookieSize, ps.cookieAlign, 2,
                haveCookieEntryOff!.Value, wantCookieEntryOff!.Value, ckPlace, 2, 2, "cookie_offset"));
        }

        var simSw = Stopwatch.StartNew();

        if (Environment.GetEnvironmentVariable("FRW_DBG") == "1") {
            Console.Error.WriteLine($"[FRW_DBG] frame have={haveFrame}(p={havePush}+s={haveSub},dd14={haveLocalArea},args={ps.argsArea}) want={wantFrame}(p={wantPush}+s={wantSub}) offDiffs={frameOffsetDiffs} ck={haveCookieEntryOff}->{wantCookieEntryOff} baseSimScore={baseSim.score}");
            foreach (var el in ps.elems) {
                if (el.cls == 5 && el.wantVoteCount == 0) continue;
                Console.Error.WriteLine($"  elem[{el.idx}] {el.name} cls={el.cls} sz={el.size} al={el.align} u={el.uses} have={el.haveEntryOff}({el.havePlace}) want={el.wantEntryOff?.ToString() ?? "-"} (v={el.wantVoteCount},mis={el.mismatchCount})");
            }
        }

        // 4. Generate & screen candidate frame changes in the ultra-fast StackPack simulator (< 0.05 ms each)
        var simWinners = new List<Cand>();
        var seenSpecs = new HashSet<string>();
        var singlePool = new List<(string name, string gate, PackOverride ov, int simScore)>();

        void trySim(string spec, string gate, PackOverride ov, bool allowNeutral = false) {
            if (!seenSpecs.Add(spec)) return;
            simTested++;
            var res = simStackPack(ps, ov);
            if (res.score < baseSim.score || (allowNeutral && res.score <= baseSim.score && res.totalFrame == wantFrame)) {
                simWinners.Add(new(spec, gate, res.score, ov));
            }
            bool helpfulForCombo = res.score <= baseSim.score + 6 || res.dd14 < baseSim.dd14;
            if (!helpfulForCombo && (ov.sizes is not null || ov.aligns is not null)) {
                // Include grow/align moves that fix a mismatched local's relative place even if totalFrame temporarily overshoots!
                for (int i = 0; i < ps.elems.Count; i++) {
                    if (ps.elems[i].mismatchCount > 0 && res.places[i] != baseSim.places[i]) { helpfulForCombo = true; break; }
                }
            }
            if (helpfulForCombo) {
                singlePool.Add((spec, gate, ov, res.score));
            }
        }

        // Target sorted offsets (for gap computation & adjacency detection)
        var targetOrdered = ps.elems
            .Where(e => e.cls == 4 && e.wantEntryOff.HasValue && e.wantEntryOff.Value < 0)
            .OrderBy(e => e.wantEntryOff!.Value)
            .ToList();
        var wantLocalFloor = -wantFrame + ps.argsArea;
        var wantLocalTop = wantFrame - wantPush - ps.argsArea - ps.fixedLocalExtra;

        // ---- Family 1 & 2: Object sizes (shrink / grow) — ONLY on C++-realizable (addr-taken or aggregate) locals ----
        var allSizes = ps.elems.Where(e => e.cls != 5).Select(e => e.size).Distinct().Order().ToList();
        long cookieDelta = cookieMismatch ? wantCookieEntryOff!.Value - haveCookieEntryOff!.Value : 0;
        foreach (var el in ps.elems) {
            if (el.cls != 4 || !decls.TryGetValue(el.name, out var di) || !di.isMutableDecl) continue;
            // C++-realizability rule: plain scalars whose address is never taken get scalarized by GlobalOptimize,
            // so wrapping them in `struct { T o; char x[D]; }` is dropped before StackPack!
            if (di.kind == "scalar" && !di.addrTaken) continue;
            var candSizes = new HashSet<long>();
            long minSz = Math.Max(1, di.minUsedSize);

            // Shrink candidates (including trailing past-the-end sentinel field shrink!)
            if (di.sentinelField is { } sf) {
                candSizes.Add(sf.off);
                if (minSz < sf.off) candSizes.Add(minSz);
            }
            if (di.curSize > minSz) {
                candSizes.Add(minSz);
                candSizes.Add((minSz + 3) & ~3L);
                candSizes.Add((minSz + 7) & ~7L);
                if (di.curSize > 16) candSizes.Add(di.curSize - 8);
                if (di.curSize > 24) candSizes.Add(di.curSize - 16);
                if (di.curSize >= 64 && minSz < 64) candSizes.Add(Math.Max((minSz + 7) & ~7L, 56));
            }
            if (di.addrOnly) {
                foreach (long z in new long[] { 1, 4, 8, 12, 16, 24, 32, 48, 64 })
                    if (z != el.size && z >= minSz) candSizes.Add(z);
            }
            // Exact StackPack frame-area delta growth (catches large stack buffers like B176 -> B1024!)
            if (stackPackAreaDiff > 0) {
                long exactGrow = el.size + stackPackAreaDiff;
                if (exactGrow <= 8192) {
                    candSizes.Add(exactGrow);
                    if (exactGrow % 16 != 0) candSizes.Add((exactGrow + 15) & ~15L);
                }
                // Also inspect call arguments right next to `&vX` (e.g. `snprintf(&v12, 1024, ...)`)
                var bufArgRx = new Regex($@"&{el.name}\b[^;\n]{{0,40}},\s*(\d+)\b");
                foreach (string bln in src.body) {
                    if (bufArgRx.Match(bln) is { Success: true } bufm && long.TryParse(bufm.Groups[1].Value, out long bsz) && bsz > el.size && bsz <= 8192)
                        candSizes.Add(bsz);
                }
            } else if (stackPackAreaDiff < 0 && el.size + stackPackAreaDiff >= minSz) {
                long exactShrink = el.size + stackPackAreaDiff;
                candSizes.Add(exactShrink);
                if (exactShrink % 8 != 0) candSizes.Add((exactShrink + 7) & ~7L);
            }
            // GS cookie offset delta: grow/shrink local by exact cookieDelta
            if (cookieDelta != 0 && el.size + cookieDelta >= minSz && el.size + cookieDelta <= 8192) {
                candSizes.Add(el.size + cookieDelta);
                if (cookieDelta > 0) candSizes.Add(el.size + cookieDelta + 8);
            }
            // Gap-derived exact target size (supports up to 8192 B buffers!)
            if (el.wantEntryOff is long wo && wo < 0) {
                var nextTgt = targetOrdered.FirstOrDefault(o => o.idx != el.idx && o.wantEntryOff!.Value > wo);
                long gap = nextTgt is not null ? nextTgt.wantEntryOff!.Value - wo : (-wantPush) - wo;
                if (gap >= minSz && gap <= 8192 && gap != el.size) {
                    candSizes.Add(gap);
                    if (gap >= 8 && gap % 8 != 0) candSizes.Add((gap / 8) * 8);
                }
            }
            // Grow candidates (push out of home slot, cross size/density tie, or grow frame)
            if (el.haveEntryOff >= 8 && el.wantEntryOff is long wo2 && wo2 < 0) {
                candSizes.Add(12);
                candSizes.Add(16);
            }
            foreach (long z in allSizes) {
                if (z > el.size && z <= el.size + 32) { candSizes.Add(z); candSizes.Add(z + 8); }
            }
            if (el.size < 64 && stackPackAreaDiff > 0) { candSizes.Add(el.size + 8); candSizes.Add(el.size + 16); }
            if (el.size is >= 48 and < 64) candSizes.Add(64); // MdmSizeBasedAlignment 8 -> 16

            foreach (long nsz in candSizes.Order()) {
                if (nsz == el.size || nsz < minSz || nsz > 8192) continue;
                bool isShrink = nsz < el.size;
                if (isShrink && di.kind == "scalar" && !di.addrOnly) continue;
                long newAl = di.explicitAlign > 0 ? Math.Max(di.explicitAlign, bySizeAlign(nsz)) : bySizeAlign(nsz);
                if (di.kind is "struct_u" or "union_u" && di.headLine is not null) {
                    long headAl = headStructMetrics(di.headLine).align;
                    if (headAl > newAl) newAl = headAl;
                }
                string spec = isShrink ? $"shrink {el.name} {nsz}" : $"grow {el.name} {nsz}";
                string gate = isShrink
                    ? "frame_shrink[StackPack::colorElemental 10052ec0 / MdmCalculateFrameInfo 1006c4c0]"
                    : "frame_grow[StackPack::AddStackElement 10091770 / StackPack::QSortColors 101884a0 / MdmSizeBasedAlignment 10197f60]";
                trySim(spec, gate, new PackOverride {
                    sizes = new() { [el.idx] = nsz },
                    aligns = newAl != el.align ? new() { [el.idx] = newAl } : null,
                });
            }
        }

        // ---- Family 3: Alignment changes (align 16 / align 8 / unalign) ----
        foreach (var el in ps.elems) {
            if (el.cls != 4 || !decls.TryGetValue(el.name, out var di) || !di.isMutableDecl) continue;
            if (di.kind == "scalar" && !di.addrTaken) continue;
            long natural = bySizeAlign(el.size);
            if (di.explicitAlign > natural) {
                trySim($"unalign {el.name}", "frame_align[MdmSizeBasedAlignment 10197f60 / StackPack::allotemp 10047e30]",
                    new PackOverride { aligns = new() { [el.idx] = natural } });
            }
            if (el.align < 16) {
                trySim($"align {el.name} 16", "frame_align[MdmSizeBasedAlignment 10197f60 / StackPack::allotemp 10047e30]",
                    new PackOverride { aligns = new() { [el.idx] = 16 } });
                if (el.align < 8) {
                    trySim($"align {el.name} 8", "frame_align[MdmSizeBasedAlignment 10197f60 / StackPack::allotemp 10047e30]",
                        new PackOverride { aligns = new() { [el.idx] = 8 } });
                }
            }
        }

        // ---- Family 4 & 5: Variable reuse (`reuse`) & scoping (`unscope` / single-object `bscope` / pair `bscope2`) ----
        var labelPosMap = new Dictionary<string, int>();
        for (int bi = 0; bi < src.body.Count; bi++) {
            if (Regex.Match(src.body[bi], @"^(L\d+): ;$") is { Success: true } lm) labelPosMap[lm.Groups[1].Value] = bi;
        }
        bool disjointNoBackEdge(DeclInfo a0, DeclInfo b0) {
            if (a0.firstBodyIdx < 0 || b0.firstBodyIdx < 0) return false;
            var (lo, hi) = a0.firstBodyIdx < b0.firstBodyIdx ? (a0, b0) : (b0, a0);
            if (lo.lastBodyIdx >= hi.firstBodyIdx) return false;
            for (int bi = hi.firstBodyIdx; bi < src.body.Count; bi++) {
                if (Regex.Match(src.body[bi], @"\bgoto (L\d+);") is { Success: true } gm &&
                    labelPosMap.TryGetValue(gm.Groups[1].Value, out int lp) && lp <= lo.lastBodyIdx)
                    return false;
            }
            return true;
        }
        var localElems = ps.elems.Where(e => e.cls == 4 && decls.ContainsKey(e.name)).ToList();
        for (int a = 0; a < localElems.Count; a++) {
            var ea = localElems[a];
            var da = decls[ea.name];
            if (da.inInnerScope) {
                var sharedWith = localElems.Where(o => o.idx != ea.idx && o.haveEntryOff == ea.haveEntryOff).ToList();
                if (sharedWith.Any(o => ea.wantEntryOff != o.wantEntryOff)) {
                    trySim($"unscope {ea.name}", "frame_scope[StackPack::colorElemental 10052ec0 / StackPack::ComputeLocalLiveness 100d4540]",
                        new PackOverride { forceConflict = sharedWith.Select(o => (ea.idx, o.idx)).ToList() });
                }
                continue;
            }
            // Single-object `bscope vA`: wrap a top-level local in `{ T vA; ... }` so StackPack drops conflicts with disjoint locals!
            // Guard: don't narrow scope if `&vA` is stored into another variable/memory (`= ...&vA`), as its pointer may outlive vA's last syntactic mention.
            bool aAddrStored = da.addrTaken && src.body.Any(ln => Regex.IsMatch(ln, $@"=\s*(?:\([^)]*\)\s*)*&{ea.name}\b"));
            bool aCanScope = da.declIdx >= 0 && !da.isVolatile && !aAddrStored && canBlockScope(src, da.firstBodyIdx, da.lastBodyIdx);
            if (aCanScope) {
                var unconf = new List<(int a, int b)>();
                foreach (var eb in localElems) {
                    if (eb.idx == ea.idx) continue;
                    var db = decls[eb.name];
                    if (ea.size <= eb.size * 2 && eb.size <= ea.size * 2 &&
                        (ea.conflicts.Contains(eb.idx) || eb.conflicts.Contains(ea.idx)) &&
                        disjointNoBackEdge(da, db)) {
                        unconf.Add((ea.idx, eb.idx));
                    }
                }
                if (unconf.Count > 0) {
                    trySim($"bscope {ea.name}",
                        "frame_scope[StackPack::colorElemental 10052ec0 / StackPack::ComputeLocalLiveness 100d4540]",
                        new PackOverride { unconflict = unconf });
                }
            }
            for (int b = a + 1; b < localElems.Count; b++) {
                var eb = localElems[b];
                var db = decls[eb.name];
                if (db.inInnerScope) continue;
                if (!disjointNoBackEdge(da, db)) continue;
                bool sameTargetSlot = ea.wantEntryOff.HasValue && eb.wantEntryOff.HasValue && ea.wantEntryOff.Value == eb.wantEntryOff.Value;
                if (sameTargetSlot && canReuse(src, da, db)) {
                    trySim($"reuse {ea.name} {eb.name}",
                        "frame_reuse[StackPack::colorElemental 10052ec0 / StackPack::ComputeLocalLiveness 100d4540]",
                        new PackOverride { reuse = (ea.idx, eb.idx) });
                } else if (stackPackAreaDiff < 0 && canReuse(src, da, db)) {
                    trySim($"reuse {ea.name} {eb.name}",
                        "frame_reuse[StackPack::colorElemental 10052ec0 / StackPack::ComputeLocalLiveness 100d4540]",
                        new PackOverride { reuse = (ea.idx, eb.idx) });
                }
                // Pair `bscope2 vA vB`: scope two disjoint conflicting locals of ANY compatible size (even different types!)
                bool bAddrStored = db.addrTaken && src.body.Any(ln => Regex.IsMatch(ln, $@"=\s*(?:\([^)]*\)\s*)*&{eb.name}\b"));
                if (aCanScope && db.declIdx >= 0 && !db.isVolatile && !bAddrStored &&
                    (ea.conflicts.Contains(eb.idx) || eb.conflicts.Contains(ea.idx)) &&
                    ea.size <= eb.size * 2 && eb.size <= ea.size * 2 &&
                    (sameTargetSlot || stackPackAreaDiff < 0 || ea.mismatchCount > 0 || eb.mismatchCount > 0) &&
                    canBlockScope(src, db.firstBodyIdx, db.lastBodyIdx)) {
                    trySim($"bscope2 {ea.name} {eb.name}",
                        "frame_scope[StackPack::colorElemental 10052ec0 / StackPack::ComputeLocalLiveness 100d4540]",
                        new PackOverride { unconflict = [(ea.idx, eb.idx)] });
                }
            }
        }

        // ---- Family 6: Merge two adjacent target locals into ONE struct (`merge vA vB+gap`) ----
        // Require at least one addr-taken or aggregate so GlobalOptimize does not scalarize the merged struct!
        for (int i = 0; i < targetOrdered.Count; i++) {
            var ea = targetOrdered[i];
            if (!decls.TryGetValue(ea.name, out var da) || da.inInnerScope || da.isVolatile) continue;
            for (int j = i + 1; j < Math.Min(targetOrdered.Count, i + 4); j++) {
                var eb = targetOrdered[j];
                if (!decls.TryGetValue(eb.name, out var db) || db.inInnerScope || db.isVolatile) continue;
                if (!da.addrTaken && !db.addrTaken && da.kind == "scalar" && db.kind == "scalar") continue;
                long delta = eb.wantEntryOff!.Value - ea.wantEntryOff!.Value;
                if (delta < ea.size || delta > ea.size + 16) continue;
                if (eb.haveEntryOff - ea.haveEntryOff == delta && ea.mismatchCount == 0 && eb.mismatchCount == 0) continue;
                long gap = delta - ea.size;
                string spec = gap == 0 ? $"merge {ea.name} {eb.name}" : $"merge {ea.name} {eb.name}+{gap}";
                trySim(spec, "frame_merge[StackPack::colorElemental 10052ec0 / StackPack::AddStackElement 10091770]",
                    new PackOverride { merge = (ea.idx, eb.idx, gap) });
            }
        }

        // ---- Family 7: Split struct_u / union_u / inline_struct (`split vX@off`, `split vX@off:hiSz`, `isplit vX@padIdx:loSz`) ----
        foreach (var el in localElems) {
            if (!decls.TryGetValue(el.name, out var di) || !di.isMutableDecl) continue;
            if (di.kind == "inline_struct" && di.inlineFields.Count >= 2) {
                // Split inline merged structs at any large padding hole (`char xK[P]`, P >= 48) that separates local fields from trailing (e.g. home-slot!) fields
                for (int fi = 1; fi + 1 < di.inlineFields.Count; fi++) {
                    var padF = di.inlineFields[fi];
                    if (!padF.isPad || (padF.end - padF.off) < 48) continue;
                    var loReal = di.inlineFields.Take(fi).Where(f => !f.isPad).ToList();
                    var hiReal = di.inlineFields.Skip(fi + 1).Where(f => !f.isPad).ToList();
                    if (loReal.Count == 0 || hiReal.Count == 0) continue;
                    long loEnd = loReal[^1].end;
                    long loAlign = Math.Min(16, Math.Max(bySizeAlign(loEnd), loReal.Max(f => typeAlignOf(f.type))));
                    var extras = new List<(long origOff, long origEnd, long sz, long al, long uses)>();
                    foreach (var hf in hiReal) {
                        var hrx = new Regex($@"\b{el.name}\.{hf.name}\b");
                        long hu = Math.Max(1, src.body.Count(ln => hrx.IsMatch(ln)));
                        long hsz = hf.end - hf.off;
                        long hal = Math.Min(8, typeAlignOf(hf.type));
                        extras.Add((hf.off, hf.end, hsz, hal, hu));
                    }
                    var candLoSizes = new HashSet<long> { loEnd };
                    if (stackPackAreaDiff < 0) {
                        long s0 = el.size + stackPackAreaDiff;
                        if (s0 >= loEnd) { candLoSizes.Add(s0); candLoSizes.Add((s0 + 15) & ~15L); }
                        long s1 = s0 - 16;
                        if (s1 >= loEnd) { candLoSizes.Add(s1); candLoSizes.Add((s1 + 15) & ~15L); }
                        long s2 = s0 - 8;
                        if (s2 >= loEnd) candLoSizes.Add(s2);
                    }
                    // Also inspect call buffer length arguments next to `&v.lastField` (e.g. `FUN(..., &v18.mv16, 260u)` or `FUN(&v21.mv12, 1024, ...)`)
                    var lastLo = loReal[^1];
                    var bufRx = new Regex($@"&{el.name}\.{lastLo.name}\b[^;\n]{{0,40}},\s*(\d+)u?\b");
                    foreach (string bln in src.body) {
                        if (bufRx.Match(bln) is { Success: true } bufm2 && long.TryParse(bufm2.Groups[1].Value, out long bsz) && bsz > 0 && bsz <= 8192) {
                            long tot = lastLo.off + bsz;
                            if (tot >= loEnd && tot < el.size) {
                                candLoSizes.Add(tot);
                                candLoSizes.Add((tot + 7) & ~7L);
                                candLoSizes.Add((tot + 15) & ~15L);
                            }
                        }
                    }
                    foreach (long lsz in candLoSizes.Order()) {
                        if (lsz < loEnd || lsz >= el.size) continue;
                        long lAl = Math.Max(loAlign, bySizeAlign(lsz));
                        trySim($"isplit {el.name}@{fi}:{lsz}", "frame_split[StackPack::colorElemental 10052ec0 / MdmCalculateFrameInfo 1006c4c0]",
                            new PackOverride { isplit = (el.idx, padF.off, lsz, lAl, extras) });
                    }
                }
                continue;
            }
            if (di.kind == "struct_u" && di.fields.Count >= 2) {
                var splitOffsets = new HashSet<long>();
                if (el.memberWantVotes.Count >= 2) {
                    var orderedM = el.memberWantVotes
                        .Select(kv => (mOff: kv.Key, wOff: kv.Value.OrderByDescending(p => p.Value).First().Key))
                        .OrderBy(p => p.mOff).ToList();
                    for (int k = 1; k < orderedM.Count; k++) {
                        if (orderedM[k].wOff - orderedM[k - 1].wOff != orderedM[k].mOff - orderedM[k - 1].mOff)
                            splitOffsets.Add(orderedM[k].mOff);
                    }
                }
                if (wantFrame < haveFrame || el.mismatchCount > 0 || cookieMismatch) {
                    foreach (var f in di.fields.Skip(1).Take(6)) splitOffsets.Add(f.off);
                }
                foreach (long spOff in splitOffsets) {
                    if (spOff <= 0 || spOff >= el.size) continue;
                    if (!di.fields.Any(f => f.off == spOff)) continue;
                    long loU = Math.Max(1, el.uses / 2), hiU = Math.Max(1, el.uses - loU);
                    trySim($"split {el.name}@{spOff}", "frame_split[StackPack::colorElemental 10052ec0]",
                        new PackOverride { split = (el.idx, spOff, loU, hiU, 0, 0, 0, 0) });
                    if (cookieDelta > 0) {
                        long hiBase = el.size - spOff;
                        long hiGrow = hiBase + cookieDelta;
                        if (hiGrow < 64) {
                            trySim($"split {el.name}@{spOff}:{hiGrow}", "frame_split[StackPack::colorElemental 10052ec0 / GS cookie]",
                                new PackOverride { split = (el.idx, spOff, loU, hiU, spOff, hiGrow, bySizeAlign(spOff), bySizeAlign(hiGrow)) });
                        }
                    }
                }
            } else if (di.kind == "union_u" && di.unionMembers.Count >= 2) {
                // Clean split boundaries where no member straddles spOff; require non-contiguity mismatch or frame shrink
                // (never split inside a sub-object whose base `&v.mK_6_0.f` is passed to a callee when all offsets match!)
                bool hasSplitMismatch = el.memberWantVotes.Count >= 2 &&
                    el.memberWantVotes.OrderBy(kv => kv.Key).Select(kv => (m: kv.Key, w: kv.Value.OrderByDescending(p => p.Value).First().Key))
                       .Zip(el.memberWantVotes.OrderBy(kv => kv.Key).Select(kv => (m: kv.Key, w: kv.Value.OrderByDescending(p => p.Value).First().Key)).Skip(1))
                       .Any(p => p.Second.w - p.First.w != p.Second.m - p.First.m);
                var splitOffsets = new HashSet<long>();
                foreach (var um in di.unionMembers) {
                    if (um.trueOff > 0 && um.trueOff < el.size &&
                        di.unionMembers.All(m => m.end <= um.trueOff || m.trueOff >= um.trueOff))
                        splitOffsets.Add(um.trueOff);
                }
                foreach (long spOff in splitOffsets) {
                    var loM = di.unionMembers.Where(m => m.trueOff < spOff).ToList();
                    var hiM = di.unionMembers.Where(m => m.trueOff >= spOff).ToList();
                    if (loM.Count == 0 || hiM.Count == 0) continue;
                    long loMax = loM.Max(m => m.end);
                    long hiMax = hiM.Max(m => m.end) - spOff;
                    long loAl = Math.Max(bySizeAlign(loMax), loM.Max(m => typeAlignOf(m.type)));
                    long hiAl = Math.Max(bySizeAlign(hiMax), hiM.Max(m => typeAlignOf(m.type)));
                    long loU = Math.Max(1, loM.Sum(m => (long)src.body.Count(ln => ln.Contains($"{el.name}.{m.accessName}"))));
                    long hiU = Math.Max(1, hiM.Sum(m => (long)src.body.Count(ln => ln.Contains($"{el.name}.{m.accessName}"))));
                    if (hasSplitMismatch || wantFrame < haveFrame || el.mismatchCount > 0) {
                        trySim($"split {el.name}@{spOff}", "frame_split[StackPack::colorElemental 10052ec0]",
                            new PackOverride { split = (el.idx, spOff, loU, hiU, loMax, hiMax, loAl, hiAl) });
                    }
                    if (cookieDelta > 0 && hiM.Any(m => m.trueOff == spOff && m.type == "char")) {
                        long hiGrow = (el.size - spOff) + cookieDelta;
                        if (hiGrow >= hiMax && hiGrow < 64) {
                            long hiGrowAl = Math.Max(bySizeAlign(hiGrow), hiM.Max(m => typeAlignOf(m.type)));
                            trySim($"split {el.name}@{spOff}:{hiGrow}", "frame_split[StackPack::colorElemental 10052ec0 / GS cookie]",
                                new PackOverride { split = (el.idx, spOff, loU, hiU, spOff, hiGrow, Math.Max(bySizeAlign(spOff), loAl), hiGrowAl) });
                        }
                    }
                }
            }
        }

        // ---- Family 8: Formal parameter home-slot width (`param_wide aK` / `param_narrow aK`) ----
        var formals = src.formals();
        int pIdx = 0;
        foreach (var (pName, pType) in formals.Items) {
            if (pIdx >= 4) break;
            long homeOff = 8 + pIdx * 8;
            bool unusedInBody = !src.body.Any(ln => Regex.IsMatch(ln, $@"\b{pName}\b"));
            if (unusedInBody && nameToElem.TryGetValue(pName, out int pei)) {
                long curPz = ps.elems[pei].paramSize;
                if (curPz < 8 && ps.elems.Any(e => e.cls == 4 && e.size == 8 && e.wantEntryOff == homeOff)) {
                    trySim($"param_wide {pName}",
                        "frame_param[StackPack::ColorStackElements 100e1b40 / MdmInitParamShadowUsage 1008f910]",
                        new PackOverride { paramSizes = new() { [pei] = 8 } });
                } else if (curPz == 8 && ps.elems.Any(e => e.cls == 4 && e.size == 8 && e.haveEntryOff == homeOff && e.wantEntryOff is < 0)) {
                    trySim($"param_narrow {pName}",
                        "frame_param[StackPack::ColorStackElements 100e1b40 / MdmInitParamShadowUsage 1008f910]",
                        new PackOverride { paramSizes = new() { [pei] = 4 } });
                }
            }
            pIdx++;
        }

        // ---- Family 9: Equal-(size,uses) order tie-break (`use_swap` / `decl_swap`) ----
        for (int a = 0; a < localElems.Count; a++) {
            var ea = localElems[a];
            if (!ea.wantEntryOff.HasValue) continue;
            for (int b = a + 1; b < localElems.Count; b++) {
                var eb = localElems[b];
                if (!eb.wantEntryOff.HasValue) continue;
                if (ea.size != eb.size || ea.uses != eb.uses) continue;
                bool swapped = (ea.haveEntryOff < eb.haveEntryOff && ea.wantEntryOff > eb.wantEntryOff) ||
                               (ea.haveEntryOff > eb.haveEntryOff && ea.wantEntryOff < eb.wantEntryOff);
                if (!swapped) continue;
                int first = ea.haveEntryOff < eb.haveEntryOff ? ea.idx : eb.idx;
                int second = ea.haveEntryOff < eb.haveEntryOff ? eb.idx : ea.idx;
                string fNm = ps.elems[first].name, sNm = ps.elems[second].name;
                if (findUseSwap(src, fNm, sNm) is var (l1, l2)) {
                    trySim($"use_swap {l1} {l2}",
                        "frame_order[StackPack::AddStackElement 10091770 / StackPack::QSortColors 101884a0]",
                        new PackOverride { orderSwaps = [(first, second)] });
                }
            }
        }

        // ---- Family 10: Coupled 2-change combinations (shrink+shrink, grow+shrink, align+shrink, etc.) ----
        // Pick top distinct single size/align/scope moves touching mismatched locals and test pairs in < 2 ms!
        var topSingles = singlePool
            .Where(x => x.ov.merge is null && x.ov.split is null && x.ov.isplit is null && x.ov.reuse is null)
            .OrderBy(x => x.name.StartsWith("shrink ") ? 0 : 1)
            .ThenBy(x => x.simScore)
            .Take(24)
            .ToList();
        int bestSingleSim = simWinners.Count > 0 ? simWinners.Min(w => w.simScore) : baseSim.score;
        for (int i = 0; i < topSingles.Count; i++) {
            var s1 = topSingles[i];
            string v1 = s1.name.Split(' ')[1];
            for (int j = i + 1; j < topSingles.Count; j++) {
                var s2 = topSingles[j];
                string v2 = s2.name.Split(' ')[1];
                if (v1 == v2) continue;
                var comb = combineOverrides(s1.ov, s2.ov);
                if (comb is null) continue;
                simTested++;
                var res = simStackPack(ps, comb);
                // Keep combo only if it strictly beats BOTH singles AND bestSingleSim (or solves a plateau!)
                if (res.score < Math.Min(s1.simScore, s2.simScore) && res.score < baseSim.score && res.score <= bestSingleSim) {
                    string cSpec = $"{s1.name} ; {s2.name}";
                    if (seenSpecs.Add(cSpec)) {
                        simWinners.Add(new(cSpec,
                            "frame_combo[StackPack::colorElemental 10052ec0 / StackPack::QSortColors 101884a0 / MdmCalculateFrameInfo 1006c4c0]",
                            res.score, comb));
                    }
                }
            }
        }

        simMs = simSw.ElapsedMilliseconds;
        simUsPerTrial = simTested > 0 ? simSw.Elapsed.TotalMilliseconds * 1000.0 / simTested : 0.0;
        simWinners.Sort((a, b) => {
            int c = a.simScore.CompareTo(b.simScore);
            if (c != 0) return c;
            // Prefer single moves over combos on tie
            bool ca = a.name.Contains(" ; "), cb = b.name.Contains(" ; ");
            if (ca != cb) return ca ? 1 : -1;
            return string.CompareOrdinal(a.name, b.name);
        });
        // Keep only candidates whose C++ source transform is actually applicable!
        var verifiedCands = new List<(Cand cand, Alt textStep)>();
        foreach (var cand in simWinners) {
            if (verifiedCands.Count >= 30) break;
            if (step(cand.name, src) is { } fn && fn(src) is not null)
                verifiedCands.Add((cand, fn));
        }
        candidates = verifiedCands.Count;

        if (dbg) {
            Console.Error.WriteLine($"[FRW_DBG] simTested={simTested} ({simMs}ms, {simUsPerTrial:0.0}us/trial) simWinners={simWinners.Count} applicable={verifiedCands.Count}");
            foreach (var c in simWinners.Take(8))
                Console.Error.WriteLine($"  win  simScore={c.simScore} (base {baseSim.score}) {c.name}");
            foreach (var (c, _) in verifiedCands.Take(12))
                Console.Error.WriteLine($"  cand simScore={c.simScore} (base {baseSim.score}) {c.name} [{c.gate}]");
        }

        // 5. Verify top applicable winners end-to-end through MdmCalculateFrameInfo..EncodeFunction.bytes
        long perReplayCapMs = Math.Max(800, Math.Min(2500, Math.Max(baselineMs * 6, (long)(budgetSec * 350.0))));
        long replayTotalMs = 0;
        foreach (var (cand, textStep) in verifiedCands) {
            long remMs = budgetDeadline - Environment.TickCount64;
            if (remMs <= 50 || totalSw.Elapsed.TotalSeconds > budgetSec) break;
            backReplayed++;
            sw.Restart();
            List<int>? candBytes = null;
            var sim = simStackPack(ps, cand.ov);
            var cm = cloneFrom(prePackSnap!);
            cm.deadlineTicks = Environment.TickCount64 + Math.Min(remMs, perReplayCapMs);
            try {
                applySimToMem(cm, ps, sim, cand.ov);
                cm.w32(cm.tls + 0xdcbc, 0);
                MdmCalculateFrameInfo.run(cm);
                cm.w32(cm.tls + 0xdcbc, 0);
                MdmInsertEntryExit.run(cm);
                cm.w32(cm.tls + 0xdcbc, 0);
                ToBytes.from(cm, 4);
                candBytes = EncodeFunction.bytes(cm);
            } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException or TimeoutException) {
                failed++;
                if (error == "") error = $"{cand.name}: {e.GetType().Name}: {e.Message}";
                continue;
            }
            long ms = sw.ElapsedMilliseconds;
            replayTotalMs += ms;
            if (candBytes is null || candBytes.SequenceEqual(baseBytes)) {
                details.Add(new(cand.name, cand.gate, baselineRows, baselineRows, baselineSkel, baselineSkel, haveFrame, sim.totalFrame, ms, false));
                continue;
            }
            changed++;
            var (nr, ns) = scoreGIs(decodeBytes(candBytes));
            if (dbg)
                Console.Error.WriteLine($"  replay {cand.name}: rows {baselineRows}->{nr} skel {baselineSkel}->{ns} frame {haveFrame}->{sim.totalFrame} ({ms}ms)");
            details.Add(new(cand.name, cand.gate, baselineRows, nr, baselineSkel, ns, haveFrame, sim.totalFrame, ms, true));
            if (nr < bestRows) bestRows = nr;
            if (ns < bestSkel) bestSkel = ns;
            int gain = baselineRows - nr;
            if (gain > 0) {
                proposals.Add((cand.name, gain, cand.gate));
                var capturedOv = cand.ov;
                var capturedSim = sim;
                Action<Mem> inMem = mm => {
                    // Callable on a Mem right behind NColor (before StkStackAlloc)
                    long F0 = mm.func;
                    if (mm.T(0xebdc) == 0) {
                        dop2_CodegenUpdate.align(mm);
                        MdmInsertEntryExit.bases(mm);
                        if ((mm.u32(F0 + 0xe4) & 0xa00000) != 0 && (mm.u32(F0 + 0xe4) & 0x80000) == 0)
                            RgnMdInitializeUWHelper.run(mm);
                        if (Chain2.optimizing(mm) && mm.u8(F0 + 0x9c) == 0 && mm.u32(F0 + 0x8c) == 0)
                            MdmInitParamShadowUsage.run(mm);
                    }
                    applySimToMem(mm, ps, capturedSim, capturedOv);
                };
                frameChanges.Add(new FrameChange(cand.name, cand.gate, gain, cand.simScore, sim.totalFrame, inMem, textStep));
            }
        }
        replayMsPerTrial = backReplayed > 0 ? (double)replayTotalMs / backReplayed : 0.0;

        proposals.Sort((a, b) => {
            int gc = b.gain.CompareTo(a.gain);
            if (gc != 0) return gc;
            var da = details.First(d => d.name == a.name);
            var db = details.First(d => d.name == b.name);
            int sc = (baselineSkel - db.newSkel).CompareTo(baselineSkel - da.newSkel);
            return sc != 0 ? sc : string.CompareOrdinal(a.name, b.name);
        });
        frameChanges.Sort((a, b) => {
            int gc = b.gain.CompareTo(a.gain);
            return gc != 0 ? gc : a.simScore.CompareTo(b.simScore);
        });
        totalMs = totalSw.ElapsedMilliseconds;
    }

    static PackOverride? combineOverrides(PackOverride a, PackOverride b) {
        var r = new PackOverride();
        if (a.sizes is not null || b.sizes is not null) {
            r.sizes = new Dictionary<int, long>();
            if (a.sizes is not null) foreach (var kv in a.sizes) r.sizes[kv.Key] = kv.Value;
            if (b.sizes is not null) foreach (var kv in b.sizes) { if (r.sizes.ContainsKey(kv.Key)) return null; r.sizes[kv.Key] = kv.Value; }
        }
        if (a.aligns is not null || b.aligns is not null) {
            r.aligns = new Dictionary<int, long>();
            if (a.aligns is not null) foreach (var kv in a.aligns) r.aligns[kv.Key] = kv.Value;
            if (b.aligns is not null) foreach (var kv in b.aligns) { if (r.aligns.ContainsKey(kv.Key)) return null; r.aligns[kv.Key] = kv.Value; }
        }
        if (a.paramSizes is not null || b.paramSizes is not null) {
            r.paramSizes = new Dictionary<int, long>();
            if (a.paramSizes is not null) foreach (var kv in a.paramSizes) r.paramSizes[kv.Key] = kv.Value;
            if (b.paramSizes is not null) foreach (var kv in b.paramSizes) { if (r.paramSizes.ContainsKey(kv.Key)) return null; r.paramSizes[kv.Key] = kv.Value; }
        }
        if (a.unconflict is not null || b.unconflict is not null) {
            r.unconflict = [];
            if (a.unconflict is not null) r.unconflict.AddRange(a.unconflict);
            if (b.unconflict is not null) r.unconflict.AddRange(b.unconflict);
        }
        if (a.forceConflict is not null || b.forceConflict is not null) {
            r.forceConflict = [];
            if (a.forceConflict is not null) r.forceConflict.AddRange(a.forceConflict);
            if (b.forceConflict is not null) r.forceConflict.AddRange(b.forceConflict);
        }
        if (a.orderSwaps is not null || b.orderSwaps is not null) {
            r.orderSwaps = [];
            if (a.orderSwaps is not null) r.orderSwaps.AddRange(a.orderSwaps);
            if (b.orderSwaps is not null) r.orderSwaps.AddRange(b.orderSwaps);
        }
        return r;
    }

    /// <summary>Find two adjacent independent statements in the same block whose swap puts vSecond's touch ahead of vFirst's.</summary>
    static (int l1, int l2)? findUseSwap(rcread.Src src, string vFirst, string vSecond) {
        var rx1 = new Regex($@"\b{vFirst}\b");
        var rx2 = new Regex($@"\b{vSecond}\b");
        for (int i = 0; i + 1 < src.body.Count; i++) {
            string a = src.body[i], b = src.body[i + 1];
            if (rcread.opens(a) || rcread.opens(b) || a.StartsWith('{') || b.StartsWith('{') || a.StartsWith('}') || b.StartsWith('}')) continue;
            if (a.Contains("goto ") || b.Contains("goto ") || a.Contains("return") || b.Contains("return")) continue;
            if (rx1.IsMatch(a) && !rx2.IsMatch(a) && rx2.IsMatch(b) && !rx1.IsMatch(b)) {
                // Verify no shared variable written in a and read/written in b (or vice versa)
                var va = Regex.Matches(a, @"\b[av]\d+\b").Select(m => m.Value).ToHashSet();
                var vb = Regex.Matches(b, @"\b[av]\d+\b").Select(m => m.Value).ToHashSet();
                if (!va.Overlaps(vb) && !rcmem.CALL.Has(a) && !rcmem.CALL.Has(b)) return (i, i + 1);
            }
        }
        return null;
    }

    // ---- 1:1 C++ source rewrites (used by scripts/framewhy.cs and rc/ wiring) ----

    public static string? applyToSource(string text, string spec, out string status) {
        rcread.Src s;
        try { s = new rcread.Src(text); } catch { status = "parse-err"; return null; }
        var fn = step(spec, s);
        if (fn is null) { status = "step-null"; return null; }
        try {
            var o = fn(s);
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

    public static Alt? step(string spec, rcread.Src s) {
        if (spec.Contains(" ; ")) {
            var subSpecs = spec.Split(" ; ", StringSplitOptions.RemoveEmptyEntries);
            return src => {
                var cur = src;
                foreach (string sub in subSpecs) {
                    var fn = step(sub.Trim(), cur);
                    if (fn is null) return null;
                    cur = fn(cur);
                    if (cur is null) return null;
                }
                return cur;
            };
        }

        var parts = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return null;
        string kind = parts[0];

        return kind switch {
            "shrink" when parts.Length == 3 && long.TryParse(parts[2], out long nsz) => resizeAlt(parts[1], nsz, shrink: true),
            "grow" when parts.Length == 3 && long.TryParse(parts[2], out long nsz) => resizeAlt(parts[1], nsz, shrink: false),
            "align" when parts.Length == 3 && long.TryParse(parts[2], out long nal) => alignAlt(parts[1], nal),
            "unalign" when parts.Length == 2 => alignAlt(parts[1], 0),
            "bscope" when parts.Length == 2 => blockScopeAlt([parts[1]]),
            "bscope2" when parts.Length == 3 => blockScopeAlt([parts[1], parts[2]]),
            "unscope" when parts.Length == 2 => unscopeAlt(parts[1]),
            "reuse" when parts.Length == 3 => reuseAlt(parts[1], parts[2]),
            "merge" when parts.Length == 3 => mergeAlt(parts[1], parts[2]),
            "split" when parts.Length == 2 && parts[1].Contains('@') => splitAlt(parts[1]),
            "isplit" when parts.Length == 2 && parts[1].Contains('@') && parts[1].Contains(':') => isplitAlt(parts[1]),
            "param_wide" when parts.Length == 2 => paramWidthAlt(parts[1], wide: true),
            "param_narrow" when parts.Length == 2 => paramWidthAlt(parts[1], wide: false),
            "use_swap" when parts.Length == 3 && int.TryParse(parts[1], out int l1) && int.TryParse(parts[2], out int l2) => useSwapAlt(l1, l2),
            "decl_swap" when parts.Length == 3 => declSwapAlt(parts[1], parts[2]),
            _ => null,
        };
    }

    static void setDeclLine(rcread.Src o, DeclInfo di, string newLine) {
        if (di.declIdx >= 0) o.decl[di.declIdx] = newLine;
        else if (di.declBodyIdx >= 0) o.body[di.declBodyIdx] = newLine;
    }

    static void insertDeclAfter(rcread.Src o, DeclInfo di, string newLine) {
        if (di.declIdx >= 0) o.decl.Insert(di.declIdx + 1, newLine);
        else if (di.declBodyIdx >= 0) o.body.Insert(di.declBodyIdx + 1, newLine);
    }

    static Alt resizeAlt(string v, long nsz, bool shrink) => s => {
        var decls = parseDecls(s);
        if (!decls.TryGetValue(v, out var di) || !di.isMutableDecl) return null;
        if (nsz < di.minUsedSize || nsz == di.curSize) return null;
        var o = s.copy();
        o.head = s.head.Copy();
        string alignPre = di.explicitAlign > 0 ? $"__declspec(align({di.explicitAlign})) " : "";
        string volPre = di.isVolatile ? "volatile " : "";

        if (di.kind == "struct_u" && di.headIdx >= 0 && di.headLine is not null) {
            var sm = STRUCT_U_RX.Match(di.headLine);
            if (!sm.Success) return null;
            // Rebuild struct body without trailing padding (and without trailing past-the-end sentinel char field if shrinking past it)
            var kept = new List<string>();
            var rawParts = sm.Groups[2].Value.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).ToList();
            bool dropSentinel = shrink && di.sentinelField is { } sf0 && nsz <= sf0.off;
            if (dropSentinel && di.sentinelField is { } sf1) {
                rawParts.RemoveAll(p => p == sf1.rawPart);
            }
            // Drop trailing char pK[M] entries
            while (rawParts.Count > 0 && Regex.IsMatch(rawParts[^1], @"^char p\d+\[\d+\]$")) rawParts.RemoveAt(rawParts.Count - 1);
            if (rawParts.Count == 0) return null;
            foreach (string p in rawParts) kept.Add(p + ";");
            long curEnd = dropSentinel
                ? di.fields.Where(f => f.off != di.sentinelField!.Value.off).Select(f => f.end).DefaultIfEmpty(0).Max()
                : di.fields.Select(f => f.end).DefaultIfEmpty(0).Max();
            if (nsz < curEnd) return null;
            // Special case: 1-field struct at offset 0 shrunk to exact scalar size -> unwrap to plain scalar!
            if (shrink && !dropSentinel && di.fields.Count == 1 && di.fields[0].off == 0 && nsz == di.fields[0].end &&
                !o.head.Any(h => h != di.headLine && Regex.IsMatch(h, $@"\b{di.typeName}\b"))) {
                string ft = di.fields[0].type;
                if (typeSizeOf(ft) == nsz) {
                    setDeclLine(o, di, $"{alignPre}{volPre}{ft} {v};");
                    var fldRx = new Regex($@"\b{v}\.o0\b");
                    o.body = new(o.body.Select(ln => fldRx.Replace(ln, v)));
                    updateFrameComment(o, v, nsz);
                    return o;
                }
            }
            if (nsz > curEnd) kept.Add($"char p{curEnd}[{nsz - curEnd}];");
            o.head[di.headIdx] = $"struct {di.typeName} {{ {string.Join(" ", kept)} }};";
            if (dropSentinel && di.sentinelField is { } sf2) {
                var senRx = new Regex($@"&{v}\.{Regex.Escape(sf2.accessName)}\b");
                o.body = new(o.body.Select(ln => senRx.Replace(ln, $"((char*)&{v} + {sf2.off})")));
            }
            updateFrameComment(o, v, nsz);
            return o;
        }
        if (di.kind == "union_u" && di.headIdx >= 0 && di.headLine is not null) {
            if (nsz < di.minUsedSize) return null;
            string nh = di.headLine;
            bool dropSentinel = shrink && di.sentinelField is { } sf0 && nsz <= sf0.off;
            if (dropSentinel && di.sentinelField is { } sf1) {
                nh = nh.Replace(sf1.rawPart + " ", "").Replace(sf1.rawPart, "");
            }
            nh = nh.Replace($"char all[{di.curSize}];", $"char all[{nsz}];");
            if (nh == di.headLine) return null;
            o.head[di.headIdx] = nh;
            if (dropSentinel && di.sentinelField is { } sf2) {
                var senRx = new Regex($@"&{v}\.{Regex.Escape(sf2.accessName)}\b");
                o.body = new(o.body.Select(ln => senRx.Replace(ln, $"((char*)&{v} + {sf2.off})")));
            }
            updateFrameComment(o, v, nsz);
            return o;
        }
        if (di.kind == "wrap") {
            var wm = STRUCT_WRAP_RX.Match(di.typeName);
            if (!wm.Success) return null;
            string innerT = wm.Groups[1].Value;
            long innerSz = Math.Max(1, typeSizeOf(innerT));
            if (nsz < innerSz) return null;
            if (nsz == innerSz) {
                setDeclLine(o, di, $"{alignPre}{volPre}{innerT} {v};");
                o.body = new(o.body.Select((ln, idx) => idx == di.declBodyIdx ? ln : Regex.Replace(ln, $@"\b{v}\.o\b", v)));
            } else {
                setDeclLine(o, di, $"{alignPre}{volPre}struct {{ {innerT} o; char x[{nsz - innerSz}]; }} {v};");
            }
            updateFrameComment(o, v, nsz);
            return o;
        }
        if (di.kind == "btype") {
            string nt = $"B{nsz}";
            if (!o.head.Any(h => h.Contains($"struct {nt} "))) {
                int ins = findStructInsertPos(o.head);
                o.head.Insert(ins, $"struct {nt} {{ char b[{nsz}]; }};");
            }
            setDeclLine(o, di, $"{alignPre}{volPre}{nt} {v};");
            updateFrameComment(o, v, nsz);
            return o;
        }
        if (di.kind == "array") {
            long esz = Math.Max(1, typeSizeOf(di.typeName));
            if (nsz % esz != 0) return null;
            long cnt = nsz / esz;
            if (cnt <= 0) return null;
            setDeclLine(o, di, $"{alignPre}{volPre}{di.typeName} {v}[{cnt}];");
            updateFrameComment(o, v, nsz);
            return o;
        }
        if (di.kind == "scalar") {
            if (di.addrOnly) {
                long z = nsz % 8 == 0 ? 8 : nsz % 4 == 0 ? 4 : 1;
                setDeclLine(o, di, $"{alignPre}{volPre}struct {{ s{z} q[{nsz / z}]; }} {v};");
                updateFrameComment(o, v, nsz);
                return o;
            }
            if (!shrink && nsz > di.curSize) {
                setDeclLine(o, di, $"{alignPre}{volPre}struct {{ {di.typeName} o; char x[{nsz - di.curSize}]; }} {v};");
                o.body = new(o.body.Select((ln, idx) => idx == di.declBodyIdx ? ln : Regex.Replace(ln, $@"\b{v}\b", $"{v}.o")));
                updateFrameComment(o, v, nsz);
                return o;
            }
        }
        return null;
    };

    static Alt alignAlt(string v, long nal) => s => {
        var decls = parseDecls(s);
        if (!decls.TryGetValue(v, out var di) || !di.isMutableDecl) return null;
        string stripped = Regex.Replace(di.rawDecl, @"(?:__declspec\(align\(\d+\)\) )+", "");
        string next = nal > 0 ? $"__declspec(align({nal})) {stripped}" : stripped;
        if (next == di.rawDecl) return null;
        var o = s.copy();
        setDeclLine(o, di, next);
        return o;
    };

    static Alt blockScopeAlt(string[] vars) => s => {
        var decls = parseDecls(s);
        var spans = new List<(DeclInfo di, int first, int last)>();
        foreach (string v in vars) {
            if (!decls.TryGetValue(v, out var di) || di.inInnerScope || di.declIdx < 0) return null;
            if (!canBlockScope(s, di.firstBodyIdx, di.lastBodyIdx)) return null;
            spans.Add((di, di.firstBodyIdx, di.lastBodyIdx));
        }
        // Sort spans descending by firstBodyIdx so insertions don't shift earlier indices
        spans.Sort((a, b) => b.first.CompareTo(a.first));
        // Ensure disjoint when multiple
        for (int i = 0; i + 1 < spans.Count; i++) {
            if (spans[i].first <= spans[i + 1].last) return null;
        }
        var o = s.copy();
        var toRemoveDecls = new HashSet<int>();
        foreach (var (di, first, last) in spans) {
            toRemoveDecls.Add(di.declIdx);
            o.body.Insert(last + 1, "}");
            o.body.Insert(first, "{ " + di.rawDecl);
        }
        foreach (int idx in toRemoveDecls.OrderByDescending(i => i)) o.decl.RemoveAt(idx);
        return o;
    };

    static Alt unscopeAlt(string v) => s => {
        var rx = new Regex($@"^\{{ (.*?\b{v}(?:\[\d+\])?;)$");
        int openIdx = -1;
        string? declText = null;
        for (int i = 0; i < s.body.Count; i++) {
            if (rx.Match(s.body[i]) is { Success: true } m) { openIdx = i; declText = m.Groups[1].Value; break; }
        }
        if (openIdx >= 0 && declText is not null) {
            int depth = 1, closeIdx = -1;
            for (int i = openIdx + 1; i < s.body.Count; i++) {
                string ln = s.body[i];
                if (ln.StartsWith('}') && ln.EndsWith('{')) continue;
                if (rcread.opens(ln) || ln.StartsWith('{')) depth++;
                else if (ln.StartsWith('}')) {
                    depth--;
                    if (depth == 0) { closeIdx = i; break; }
                }
            }
            if (closeIdx < 0) return null;
            var o = s.copy();
            o.decl.Add(declText);
            o.body.RemoveAt(closeIdx);
            o.body.RemoveAt(openIdx);
            return o;
        }
        // Multi-line block declaration: hoist `o.body[declBodyIdx]` to `o.decl`
        var decls = parseDecls(s);
        if (!decls.TryGetValue(v, out var di) || di.declBodyIdx < 0) return null;
        if (s.decl.Any(d => Regex.IsMatch(d, $@"\b{v}\b"))) return null;
        var o2 = s.copy();
        o2.decl.Add(di.rawDecl);
        o2.body.RemoveAt(di.declBodyIdx);
        return o2;
    };

    static Alt reuseAlt(string vKeep, string vDrop) => s => {
        var decls = parseDecls(s);
        if (!decls.TryGetValue(vKeep, out var dk) || !decls.TryGetValue(vDrop, out var dd)) return null;
        if (!canReuse(s, dk, dd) || dd.declIdx < 0) return null;
        var o = s.copy();
        o.decl.RemoveAt(dd.declIdx);
        var rx = new Regex($@"\b{vDrop}\b");
        o.body = new(o.body.Select(ln => rx.Replace(ln, vKeep)));
        return o;
    };

    static Alt mergeAlt(string vA, string vBSpec) => s => {
        long gap = 0;
        string vB = vBSpec;
        int plus = vBSpec.IndexOf('+');
        if (plus > 0) {
            vB = vBSpec[..plus];
            if (!long.TryParse(vBSpec[(plus + 1)..], out gap) || gap < 0) return null;
        }
        var decls = parseDecls(s);
        if (!decls.TryGetValue(vA, out var da) || !decls.TryGetValue(vB, out var db)) return null;
        if (da.inInnerScope || db.inInnerScope || da.declIdx < 0 || db.declIdx < 0) return null;
        if (da.isVolatile || db.isVolatile || da.kind == "wrap" || db.kind == "wrap") return null;
        // Require no whole-struct copy on U_vA/U_vB if flattening, or simply embed as fields `mA` and `mB`!
        var o = s.copy();
        o.head = s.head.Copy();
        string g = o.@new();
        string tA = da.typeName + (da.arrCount > 0 ? $" mA[{da.arrCount}]" : " mA");
        string tB = db.typeName + (db.arrCount > 0 ? $" mB[{db.arrCount}]" : " mB");
        string pad = gap > 0 ? $" char p[{gap}];" : "";
        string structDef = $"struct U_{g} {{ {tA};{pad} {tB}; }};";
        int ins = findStructInsertPos(o.head);
        o.head.Insert(ins, structDef);
        long al = Math.Max(da.explicitAlign, db.explicitAlign);
        string alPre = al > 0 ? $"__declspec(align({al})) " : "";
        int firstDecl = Math.Min(da.declIdx, db.declIdx);
        foreach (int idx in new[] { da.declIdx, db.declIdx }.OrderByDescending(x => x)) o.decl.RemoveAt(idx);
        o.decl.Insert(Math.Min(firstDecl, (int)o.decl.Count), $"{alPre}U_{g} {g};");
        var rxA = new Regex($@"\b{vA}\b");
        var rxB = new Regex($@"\b{vB}\b");
        o.body = new(o.body.Select(ln => rxB.Replace(rxA.Replace(ln, $"{g}.mA"), $"{g}.mB")));
        return o;
    };

    static Alt splitAlt(string vOffSpec) => s => {
        int at = vOffSpec.IndexOf('@');
        if (at <= 0) return null;
        string v = vOffSpec[..at];
        string rest = vOffSpec[(at + 1)..];
        long hiSzOverride = 0;
        int col = rest.IndexOf(':');
        if (col > 0) {
            if (!long.TryParse(rest[(col + 1)..], out hiSzOverride) || hiSzOverride <= 0) return null;
            rest = rest[..col];
        }
        if (!long.TryParse(rest, out long splitOff)) return null;
        var decls = parseDecls(s);
        if (!decls.TryGetValue(v, out var di) || di.headIdx < 0 || !di.isMutableDecl) return null;

        if (di.kind == "struct_u") {
            // Guard: no whole-object reference to v or whole-object address `&v` (only v.oK or &v.oK)
            if (s.body.Where((_, idx) => idx != di.declBodyIdx).Any(ln => Regex.IsMatch(ln, $@"(?<![\w.]){v}\b(?!\.o\d)"))) return null;
            var loFields = di.fields.Where(f => f.off < splitOff).ToList();
            var hiFields = di.fields.Where(f => f.off >= splitOff).ToList();
            if (loFields.Count == 0 || hiFields.Count == 0) return null;

            var o = s.copy();
            o.head = s.head.Copy();
            string vHi = o.@new();
            string alPre = di.explicitAlign > 0 ? $"__declspec(align({di.explicitAlign})) " : "";

            string makeSubStruct(string name, List<(long off, long end, string type)> flds, long baseOff, long totalSz, Dictionary<string, string> map, out string decl) {
                if (flds.Count == 1 && flds[0].off == baseOff && flds[0].end - flds[0].off == totalSz) {
                    map[$"o{flds[0].off}"] = name;
                    decl = $"{alPre}{flds[0].type} {name};";
                    return "";
                }
                var parts = new List<string>();
                long cur = baseOff;
                foreach (var f in flds) {
                    if (f.off > cur) parts.Add($"char p{cur - baseOff}[{f.off - cur}];");
                    long sz = f.end - f.off;
                    long ts = Math.Max(1, typeSizeOf(f.type));
                    string dims = sz > ts && sz % ts == 0 ? $"[{sz / ts}]" : "";
                    parts.Add($"{f.type} o{f.off - baseOff}{dims};");
                    map[$"o{f.off}"] = $"{name}.o{f.off - baseOff}";
                    cur = f.end;
                }
                if (totalSz > cur - baseOff) parts.Add($"char p{cur - baseOff}[{totalSz - (cur - baseOff)}];");
                decl = $"{alPre}U_{name} {name};";
                return $"struct U_{name} {{ {string.Join(" ", parts)} }};";
            }

            var map = new Dictionary<string, string>();
            string sLo = makeSubStruct(v, loFields, 0, splitOff, map, out string dLo);
            long hiTotal = hiSzOverride > 0 ? hiSzOverride : di.curSize - splitOff;
            string sHi = makeSubStruct(vHi, hiFields, splitOff, hiTotal, map, out string dHi);
            o.head.RemoveAt(di.headIdx);
            int ins = di.headIdx;
            if (sLo != "") o.head.Insert(ins++, sLo);
            if (sHi != "") o.head.Insert(ins++, sHi);
            setDeclLine(o, di, dLo);
            insertDeclAfter(o, di, dHi);
            var rx = new Regex($@"(?<![\w.]){v}\.(o\d+)\b");
            o.body = new(o.body.Select(ln => rx.Replace(ln, m => map.TryGetValue(m.Groups[1].Value, out var rep) ? rep : m.Value)));
            return o;
        }

        if (di.kind == "union_u") {
            // Guard: no whole-object reference to v or whole-object address `&v` (only v.m... or &v.m...)
            if (s.body.Where((_, idx) => idx != di.declBodyIdx).Any(ln => Regex.IsMatch(ln, $@"(?<![\w.]){v}\b(?!\.m\d)"))) return null;
            var loM = di.unionMembers.Where(m => m.trueOff < splitOff).ToList();
            var hiM = di.unionMembers.Where(m => m.trueOff >= splitOff).ToList();
            if (loM.Count == 0 || hiM.Count == 0) return null;
            if (di.unionMembers.Any(m => m.trueOff < splitOff && m.end > splitOff)) return null;

            var o = s.copy();
            o.head = s.head.Copy();
            string vHi = o.@new();
            string alPre = di.explicitAlign > 0 ? $"__declspec(align({di.explicitAlign})) " : "";
            var map = new Dictionary<string, string>();

            string makeSubUnion(string name, List<(long trueOff, long end, string type, string rawMember, string accessName, long pad)> mems, long baseOff, long totalSz, out string decl) {
                // Check if all members are a single scalar at baseOff (optionally plus a 1-byte char alias at baseOff)
                var nonChar = mems.Where(m => !(m.type == "char" && m.end - m.trueOff == 1 && m.trueOff == baseOff)).ToList();
                if (nonChar.Count == 1 && nonChar[0].trueOff == baseOff && nonChar[0].end - nonChar[0].trueOff == totalSz &&
                    mems.All(m => m.trueOff == baseOff)) {
                    foreach (var m in mems) map[m.accessName] = name;
                    decl = $"{alPre}{nonChar[0].type} {name};";
                    return "";
                }
                var parts = new List<string>();
                foreach (var m in mems) {
                    long relOff = m.trueOff - baseOff;
                    string padStr = relOff > 0 ? $"char p[{relOff}]; " : "";
                    string mName = m.accessName[..^2]; // strip `.f`
                    parts.Add($"struct {{ {padStr}{m.type} f; }} {mName};");
                    map[m.accessName] = $"{name}.{m.accessName}";
                }
                parts.Add($"char all[{totalSz}];");
                decl = $"{alPre}U_{name} {name};";
                return $"union U_{name} {{ {string.Join(" ", parts)} }};";
            }

            long loSz = loM.Max(m => m.end);
            long hiSz = hiSzOverride > 0 ? hiSzOverride : Math.Max(hiM.Max(m => m.end) - splitOff, 1);
            string uLo = makeSubUnion(v, loM, 0, loSz, out string dLo);
            string uHi = makeSubUnion(vHi, hiM, splitOff, hiSz, out string dHi);
            o.head.RemoveAt(di.headIdx);
            int ins = di.headIdx;
            if (uLo != "") o.head.Insert(ins++, uLo);
            if (uHi != "") o.head.Insert(ins++, uHi);
            setDeclLine(o, di, dLo);
            insertDeclAfter(o, di, dHi);
            var rx = new Regex($@"(?<![\w.]){v}\.(m\d+_\d+_\d+\.f)\b");
            o.body = new(o.body.Select(ln => rx.Replace(ln, m => map.TryGetValue(m.Groups[1].Value, out var rep) ? rep : m.Value)));
            return o;
        }
        return null;
    };

    static Alt isplitAlt(string spec) => s => {
        int at = spec.IndexOf('@'), col = spec.IndexOf(':');
        if (at <= 0 || col <= at + 1) return null;
        string v = spec[..at];
        if (!int.TryParse(spec[(at + 1)..col], out int padIdx) || !long.TryParse(spec[(col + 1)..], out long loSz)) return null;
        var decls = parseDecls(s);
        if (!decls.TryGetValue(v, out var di) || di.kind != "inline_struct" || !di.isMutableDecl) return null;
        if (padIdx <= 0 || padIdx + 1 >= di.inlineFields.Count || !di.inlineFields[padIdx].isPad) return null;
        // Guard: no whole-object reference to v without `.field`
        if (s.body.Where((_, idx) => idx != di.declBodyIdx).Any(ln => Regex.IsMatch(ln, $@"(?<![\w.]){v}\b(?!\.\w)"))) return null;

        var loFields = di.inlineFields.Take(padIdx).ToList();
        var hiReal = di.inlineFields.Skip(padIdx + 1).Where(f => !f.isPad).ToList();
        if (loFields.Count == 0 || hiReal.Count == 0) return null;
        long loEnd = loFields[^1].end;
        if (loSz < loEnd) return null;

        var o = s.copy();
        string alignPre = di.explicitAlign > 0 ? $"__declspec(align({di.explicitAlign})) " : "";
        string volPre = di.isVolatile ? "volatile " : "";
        var loParts = loFields.Select(f => f.rawPart + ";").ToList();
        if (loSz > loEnd) loParts.Add($"char xpad[{loSz - loEnd}];");
        string newLoDecl = $"{alignPre}{volPre}struct {{ {string.Join(" ", loParts)} }} {v};";
        setDeclLine(o, di, newLoDecl);

        var fieldMap = new Dictionary<string, string>();
        int insOff = 1;
        foreach (var hf in hiReal) {
            string nv = o.@new();
            string arr = hf.arrCount > 1 ? $"[{hf.arrCount}]" : "";
            string hDecl = $"{hf.type} {nv}{arr};";
            if (di.declIdx >= 0) o.decl.Insert(di.declIdx + insOff++, hDecl);
            else if (di.declBodyIdx >= 0) o.body.Insert(di.declBodyIdx + insOff++, hDecl);
            fieldMap[hf.name] = nv;
        }
        var rx = new Regex($@"(?<![\w.]){v}\.(\w+)\b");
        o.body = new(o.body.Select(ln => rx.Replace(ln, m => fieldMap.TryGetValue(m.Groups[1].Value, out var rep) ? rep : m.Value)));
        return o;
    };

    static Alt paramWidthAlt(string pName, bool wide) => s => {
        if (s.body.Any(ln => Regex.IsMatch(ln, $@"\b{pName}\b"))) return null;
        string sig = s.head[^1];
        var rx = new Regex($@"\b(\w+)\s+{pName}\b");
        var m = rx.Match(sig);
        if (!m.Success) return null;
        string curT = m.Groups[1].Value;
        string newT = wide ? "s8" : "s4";
        if (curT == newT) return null;
        var o = s.copy();
        o.head = s.head.Copy();
        o.head[^1] = rx.Replace(sig, $"{newT} {pName}", 1);
        return o;
    };

    static Alt useSwapAlt(int l1, int l2) => s => {
        if (l1 < 0 || l2 < 0 || l1 >= s.body.Count || l2 >= s.body.Count || l1 == l2) return null;
        var o = s.copy();
        (o.body[l1], o.body[l2]) = (o.body[l2], o.body[l1]);
        return o;
    };

    static Alt declSwapAlt(string vA, string vB) => s => {
        var decls = parseDecls(s);
        if (!decls.TryGetValue(vA, out var da) || !decls.TryGetValue(vB, out var db)) return null;
        if (da.declIdx < 0 || db.declIdx < 0 || da.declIdx == db.declIdx) return null;
        var o = s.copy();
        (o.decl[da.declIdx], o.decl[db.declIdx]) = (o.decl[db.declIdx], o.decl[da.declIdx]);
        return o;
    };

    static int findStructInsertPos(Lst<string> head) {
        int ins = (int)head.Count - 1;
        while (ins > 0 && !(head[ins - 1].StartsWith("typedef") || head[ins - 1].StartsWith("struct ") ||
                            head[ins - 1].StartsWith("union ") || head[ins - 1].StartsWith("template")))
            ins--;
        return ins;
    }

    static void updateFrameComment(rcread.Src o, string v, long newSize) {
        for (int i = 0; i < o.head.Count; i++) {
            if (!o.head[i].StartsWith("// frame ")) continue;
            var parts = o.head[i][9..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int k = 0; k < parts.Length; k++) {
                var q = parts[k].Split(':');
                if (q.Length == 3 && q[0] == v) parts[k] = $"{q[0]}:{q[1]}:{newSize}";
            }
            o.head[i] = "// frame " + string.Join(" ", parts);
        }
    }
}
