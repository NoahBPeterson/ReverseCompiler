using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace model;

/// <summary>The optimizer asked backwards for register copies, pure-expression inlining/splitting,
/// address-of-part materialization, and constant/zero sharing.
///
/// Given: Mem in front of the optimizer (FgSimpleFoldCmps 0x100b31b0, or dop2_GlobalOptimize 0x1009c270),
/// our candidate C++ text, and the target machine instructions.
/// Maps baseline emitted bytes 1:1 to post-Encode tuples to locate surplus/missing `mov R, R` and
/// constant/zero sharing hunks, maps those hunks to C++ statements and variables, tests compiler-grounded
/// IR mutations through the proven forward model, and returns ranked (proposal, row gain, gate) tuples:
///
///   - copy_direct [GoptCanCopyValue 1010f280]            : vB = vA -> read vA directly on vB's reach
///   - expr_inline [GoptCanCopyValue 1010f280 / AddrModes 10062620] : vX = pure_expr -> inline pure tree into reads
///   - copy_join   [NColCombineLifetimes 101475b0]                : vY = E; ..; vX = vY -> vX = E
///   - copy_one    [NColCombineLifetimes 101475b0]                : merge two non-overlapping same-type locals vY -> vX
///   - copy_intro  [GoptCopyPropagation 1005aca0]         : introduce vNew = vX before line L (whole reach or once)
///   - copy_split  [GoptSingleUseCopyProp 1010c770]       : vX = E -> vNew = E; vX = vNew (immediate or late)
///   - addr_part   [BuildArgMap 100b9e10 / AddrModes 10062620] : materialize vNew = v + C for repeated [v + d]
///   - const_inline[PpSsaMovZero 10076230]                : vK = C -> inline constant C into vK's reads
///   - const_var   [CmdIdentifyImmedCandidates 10067bc0]  : materialize repeated constant C into local vNew = C
/// </summary>
public sealed class CopyWhy {
    public const long at = BytesFromFront.at; // 0x100b31b0: behind inliner, before FrontHalf (7 ms) + GlobalOptimize

    public sealed record Detail(
        string name, string gate, int baseRows, int newRows, int baseSkel, int newSkel,
        long ms, bool changed);

    static readonly Regex VAR_NAME = new(@"^[av]\d+$", RegexOptions.Compiled);
    static readonly Regex ANY_VAR = new(@"(?<![\w.&])[av]\d+\b(?!\.)", RegexOptions.Compiled);
    static readonly Regex OFF_RX = new(@"\(\(s8\)([av]\d+) \+ (\d+)i64\)", RegexOptions.Compiled);
    static readonly Regex COPY_RX = new(@"^([av]\d+) = ((?:\(\w+\))*)([av]\d+);$", RegexOptions.Compiled);
    static readonly Regex REG_ONLY = new(@"^(?:r(?:[a-d]x|[sb]p|[sd]i|[89]|1[0-5])[dwb]?|e(?:[a-d]x|[sb]p|[sd]i)|[a-d][lhx]|[sb]pl|[sd]il|xmm(?:1[0-5]|[0-9]))$", RegexOptions.Compiled);

    // Pure ops safe to clone when inlining a pure expression (vX = E) before GlobalOptimize
    // (verified from Expr.cs, Canon.cs, LoptAddr.cs):
    // COPY(0x510), LOAD(0x512), CONVERT(0x514), NOT(0x515), NEG(0x516), PAREN(0x517), VIEW(0x51d), LEA(0x51e),
    // ADD(0x52c), SUB(0x52d), MUL(0x52e), SHL(0x530), AND(0x531), OR(0x532), XOR(0x533), SHR(0x537)
    static bool isPureOp(long op) => op is
        0x510 or 0x512 or 0x514 or 0x515 or 0x516 or 0x517 or 0x51d or 0x51e or
        0x52c or 0x52d or 0x52e or 0x530 or 0x531 or 0x532 or 0x533 or 0x537;

    readonly Mem m;
    readonly Func<Mem>? freshMem;
    readonly string text;
    readonly Lst<rccmp.GI> want;
    readonly long va;
    readonly bool fromOptimizer;

    public int baselineRows, baselineSkel, bestRows, bestSkel;
    public int surplusHunks, missingHunks, constHunks;
    public int alignedInstrs, totalInstrs;
    public int candidates, optReplayed, backReplayed, optChanged, changed, failed;
    public long baselineMs, totalMs;
    public string error = "";
    public List<(string name, int gain, string gate)> proposals = [];
    public List<Detail> details = [];

    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    public CopyWhy(Mem m, string text, Lst<rccmp.GI> target, bool fromOptimizer = false, Func<Mem>? freshMem = null) {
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
        var w = new CopyWhy(m, text, target, fromOptimizer, freshMem);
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

    static ulong optFingerprint(Mem mm) {
        unchecked {
            ulong h = 14695981039346656037UL;
            void mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
            foreach (var x in mm.list()) {
                mix(x.kind); mix(x.op); mix(x.type);
                if (!x.instr) continue;
                foreach (var d in x.dsts()) { mix(d.kind); mix(d.op); mix(d.type); if (d.kind is 1 or 2 or 3 && !d.sym.no) mix(d.sym.id); }
                foreach (var s in x.srcs()) { mix(s.kind); mix(s.op); mix(s.type); if (s.kind is 1 or 2 or 3 && !s.sym.no) mix(s.sym.id); else if (s.kind == 7) mix(s.val); }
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

    (int rows, int skel) scoreGIs(Lst<rccmp.GI> have) {
        var alike = new List<(int i, int j)>();
        var ops = rccmp.align(want, have, alike);
        int rows = 0, skel = 0;
        var alikeG = new HashSet<int>(alike.Select(p => p.i));
        var alikeO = new HashSet<int>(alike.Select(p => p.j));
        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag == "equal") continue;
            rows += (int)Math.Max(i2 - i1, j2 - j1);
            int ug = 0, uo = 0;
            for (int i = (int)i1; i < i2; i++) if (!alikeG.Contains(i)) ug++;
            for (int j = (int)j1; j < j2; j++) if (!alikeO.Contains(j)) uo++;
            skel += Math.Max(ug, uo);
        }
        return (rows, skel);
    }

    static bool isRegCopy(rccmp.GI g) {
        if (g.mn is not ("mov" or "movaps" or "movapd" or "movss" or "movsd" or "movdqa" or "movdqu" or "movq" or "movd" or "movzx" or "movsx" or "movsxd" or "lea")) return false;
        var p = g.ops.Split(',');
        if (p.Length != 2) return false;
        string a = p[0].Trim(), b = p[1].Trim();
        if (g.mn == "lea") return REG_ONLY.IsMatch(a) && b.StartsWith("[");
        return a != b && REG_ONLY.IsMatch(a) && REG_ONLY.IsMatch(b);
    }

    static bool isConstOp(rccmp.GI g) {
        var p = g.ops.Split(',');
        if (p.Length != 2) return false;
        string a = p[0].Trim(), b = p[1].Trim();
        if (g.mn is "xor" or "xorps" or "xorpd" or "pxor") return a == b && REG_ONLY.IsMatch(a);
        if (g.mn == "mov" && REG_ONLY.IsMatch(a) && (b.StartsWith("0x") || b.StartsWith("-") || (b.Length > 0 && char.IsDigit(b[0])))) return true;
        if (g.mn == "or" && b is "-1" or "0xffffffff" or "0xffffffffffffffff") return true;
        if (g.mn == "and" && b == "0") return true;
        return false;
    }

    /// <summary>Allocate a fresh named cls==4 local variable in Mem (valid for FrontHalf/ItfBuildInterference + GlobalOptimize),
    /// or a cls==3 multi-use variable when running from 0x1009c270 (fromOptimizer=true).</summary>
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

    static bool isScalarType(long type) {
        long k = (type >> 12) & 0x1f;
        long sz = type & 0xfff;
        return (k is >= 1 and <= 5 && sz is 1 or 2 or 4 or 8) || (k is >= 0xc and <= 0xe && sz == 16);
    }

    static Tu makeVarOp(Mem mm, Sy s, long type) {
        var o = mm.make(2, mm.reads(s), type);
        o.sym = s;
        return o;
    }

    // ---- C++ Src helpers (exact mirror of rcvars.cs) ----
    static readonly Regex WRITES_RX = new(@"\w\(.*\)|^\*\(| = .*\w+\(", RegexOptions.Compiled);
    static bool setsLine(string ln, string v) => ln.StartsWith(v + " = ") || ln.StartsWith("auto " + v + " = ");
    static bool anyAssign(string ln, string v) => Regex.IsMatch(ln, $@"(?:^|[\s(,;{{]){v}\s*=(?!=)");
    static bool midAssign(string ln, string v) => anyAssign(ln, v) && !setsLine(ln, v);
    static bool readsVarCpp(string ln, string v) {
        string p = ln.StartsWith(v + " = ") ? v + " = " : ln.StartsWith("auto " + v + " = ") ? "auto " + v + " = " : "";
        return Regex.IsMatch(ln[p.Length..], $@"(?<![\w.&]){v}\b(?!\.)");
    }
    static bool roomAt(rcread.Src s, long i) =>
        i >= 0 && i < s.body.Count &&
        !s.body[i].StartsWith('}') && !s.body[i].StartsWith("case ") && !s.body[i].StartsWith("default:") &&
        !(i > 0 && s.body[i - 1] is "do" or "else");

    static long cppReach(rcread.Src s, long i, string? v) {
        if (i >= s.body.Count) return s.body.Count;
        var (_, b) = rcread.span(s, rcread.block(s, new Set<long>([i])));
        long e = i;
        while (e < b && !(v is not null && setsLine(s.body[e], v))) e++;
        return e < b ? e + 1 : b;
    }

    /// <summary>Verify that rcvars.direct on [bi+1 .. reachEnd) is C++-safe and semantics-preserving:
    /// no mid-line comma-assignment to vX, no modification of any RHS variable before the last read of vX,
    /// and if readsMem, no intervening call/store or loop entry before the last read of vX.</summary>
    static bool directSafeInCpp(rcread.Src s, int bi, long reachEnd, string vX, string rhs, bool readsMem) {
        var rhsVars = new HashSet<string>();
        foreach (Match m in ANY_VAR.Matches(rhs)) rhsVars.Add(m.Value);
        long lastRead = -1;
        for (long rj = bi + 1; rj < reachEnd; rj++) {
            string l = s.body[rj];
            if (midAssign(l, vX)) return false;
            if (readsVarCpp(l, vX)) lastRead = rj;
        }
        if (lastRead < 0) return false;
        for (long rj = bi + 1; rj <= lastRead; rj++) {
            string l = s.body[rj];
            if (rj < lastRead) {
                foreach (string rv in rhsVars) if (anyAssign(l, rv)) return false;
                if (readsMem && (WRITES_RX.IsMatch(l) && !l.StartsWith("if ") && !l.StartsWith("while "))) return false;
            } else {
                // On lastRead itself, if rhsVar is assigned mid-line (comma expr) it could happen before reading vX
                foreach (string rv in rhsVars) if (midAssign(l, rv)) return false;
            }
            if (readsMem && (l.StartsWith("do ") || l == "do" || l.StartsWith("while ") || l.StartsWith("for "))) return false;
        }
        return true;
    }

    static bool hasMidAssignInRange(rcread.Src s, long from, long to, string v) {
        for (long rj = from; rj < to && rj < s.body.Count; rj++)
            if (midAssign(s.body[rj], v)) return true;
        return false;
    }

    static long symRefBase(Tu o) => o.kind is 1 or 2 && !o.sym.no ? o.sym.@base.p : 0;

    /// <summary>Rewrite all reads of oldBaseP in instruction t to newSym (preserving partial offsets).</summary>
    static int rewriteReads(Mem cm, Tu t, long oldBaseP, Sy oldBase, Sy newSym) {
        int n = 0;
        foreach (var a in t.srcs()) {
            if (a.kind is 1 or 2 && !a.sym.no && a.sym.@base.p == oldBaseP) {
                a.sym = cm.part(newSym, a.sym.off - oldBase.off, a.type, a.size);
                n++;
            }
        }
        return n;
    }

    static bool writesBase(Tu t, long symP) =>
        t.dsts().Any(d => d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == symP);

    static bool readsBase(Tu t, long symP) =>
        t.srcs().Any(a => a.kind is 1 or 2 && !a.sym.no && a.sym.@base.p == symP);

    static bool hasCallOrStore(Tu t) =>
        t.kind == 0xe || t.dsts().Any(d => d.kind == 6 || d.isvolatile) || t.srcs().Any(s => s.isvolatile);

    sealed record Cand(string name, string gate, int priority, Action<Mem> apply);

    public void run(double budgetSec = 10.0) {
        var totalSw = Stopwatch.StartNew();
        proposals = [];
        details = [];

        // 1. Snapshot clean pre-optimizer Mem and run baseline to bytes with exact offset -> Tu map
        var preSnap = snapshot(m);
        var sw = Stopwatch.StartNew();
        var bm = cloneFrom(preSnap);
        List<int>? baseBytes;
        Dictionary<int, Tu> offToTu;
        ulong baseOptHash;
        try {
            if (!fromOptimizer) FrontHalf.run(bm);
            GlobalOptimize.run(bm);
            baseOptHash = optFingerprint(bm);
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

        (baselineRows, baselineSkel) = scoreGIs(baseGIs);
        bestRows = baselineRows;
        bestSkel = baselineSkel;
        if (baselineRows == 0) { totalMs = totalSw.ElapsedMilliseconds; return; }

        // 2. Align baseline machine instructions against target and map hunks back to exact source lines & variables
        var ops = rccmp.align(want, baseGIs);
        var surplusLines = new HashSet<long>();
        var surplusVars = new HashSet<string>();
        var missingLines = new HashSet<long>();
        var missingVars = new HashSet<string>();
        var constLines = new HashSet<long>();
        var diffLines = new HashSet<long>();
        var diffVars = new HashSet<string>();

        void noteInstr(int j, HashSet<long> lineSet, HashSet<string>? varSet) {
            if (j < 0 || j >= giToTu.Length) return;
            var tu = giToTu[j];
            if (tu is null) return;
            if (tu.line > 0) { lineSet.Add(tu.line); diffLines.Add(tu.line); }
            foreach (var o in tu.dsts().Concat(tu.srcs())) {
                if (o.kind is 1 or 2 or 3 && !o.sym.no && symName(bm, o.sym) is { Length: > 0 } nm && VAR_NAME.IsMatch(nm)) {
                    diffVars.Add(nm);
                    varSet?.Add(nm);
                }
            }
        }

        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag == "equal") continue;
            bool gHasCopy = false, oHasCopy = false, hasConst = false;
            for (int i = (int)i1; i < i2; i++) {
                if (isRegCopy(want[i])) gHasCopy = true;
                if (isConstOp(want[i])) hasConst = true;
            }
            for (int j = (int)j1; j < j2; j++) {
                if (isRegCopy(baseGIs[j])) oHasCopy = true;
                if (isConstOp(baseGIs[j])) hasConst = true;
            }
            if (oHasCopy && !gHasCopy) {
                surplusHunks++;
                for (int j = (int)j1; j < j2; j++) if (isRegCopy(baseGIs[j])) noteInstr(j, surplusLines, surplusVars);
                noteInstr((int)j1 - 1, surplusLines, surplusVars);
                noteInstr((int)j2, surplusLines, surplusVars);
            }
            if (gHasCopy && !oHasCopy) {
                missingHunks++;
                for (int j = Math.Max(0, (int)j1 - 2); j < Math.Min(baseGIs.Count, (int)j2 + 2); j++)
                    noteInstr(j, missingLines, missingVars);
            }
            if (hasConst) {
                constHunks++;
                for (int j = Math.Max(0, (int)j1 - 1); j < Math.Min(baseGIs.Count, (int)j2 + 1); j++)
                    noteInstr(j, constLines, null);
            }
            for (int j = Math.Max(0, (int)j1 - 1); j < Math.Min(baseGIs.Count, (int)j2 + 1); j++)
                noteInstr(j, diffLines, null);
        }

        // 3. Build targeted candidates from preSnap IR + C++ Src
        var cands = buildCandidates(preSnap, surplusLines, surplusVars, missingLines, missingVars, constLines, diffLines, diffVars);
        candidates = cands.Count;
        if (Environment.GetEnvironmentVariable("CW_DBG") == "1") {
            Console.Error.WriteLine($"[CW_DBG] surpL=[{string.Join(",", surplusLines)}] surpV=[{string.Join(",", surplusVars)}] missL=[{string.Join(",", missingLines)}] diffL=[{string.Join(",", diffLines)}] diffV=[{string.Join(",", diffVars)}]");
            foreach (var c in cands) Console.Error.WriteLine($"  cand p={c.priority} {c.name} [{c.gate}]");
        }

        // 4. Replay each candidate through the proven forward model (fast-skip unchanged post-opt IR & unchanged bytes)
        var seen = new HashSet<string>();
        foreach (var cand in cands) {
            if (totalSw.Elapsed.TotalSeconds > budgetSec) break;
            if (!seen.Add(cand.name)) continue;
            optReplayed++;
            sw.Restart();
            List<int>? candBytes = null;
            var cm = cloneFrom(preSnap);
            try {
                cand.apply(cm);
                if (!fromOptimizer) FrontHalf.run(cm);
                GlobalOptimize.run(cm);
                if (optFingerprint(cm) == baseOptHash) {
                    details.Add(new(cand.name, cand.gate, baselineRows, baselineRows, baselineSkel, baselineSkel, sw.ElapsedMilliseconds, false));
                    continue;
                }
                optChanged++;
                backReplayed++;
                Between.behind(cm);
                Between.run(cm);
                ToBytes.from(cm, 0);
                candBytes = EncodeFunction.bytes(cm);
            } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException) {
                failed++;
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
            if (Environment.GetEnvironmentVariable("CW_DBG") == "1")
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

    List<Cand> buildCandidates(
        MemSnap preSnap,
        HashSet<long> surplusLines, HashSet<string> surplusVars,
        HashSet<long> missingLines, HashSet<string> missingVars,
        HashSet<long> constLines, HashSet<long> diffLines, HashSet<string> diffVars) {

        var pm = cloneFrom(preSnap);
        rcread.Src? src = null;
        try { src = new rcread.Src(text); } catch { }
        if (src is null) return [];

        long lineBase = 2 + src.decl.Count; // tu.line = bodyIdx + lineBase
        long toTuLine(long bodyIdx) => bodyIdx + lineBase;
        long toBodyIdx(long tuLn) => tuLn - lineBase;

        // Index symbols and per-line IR tuples
        var symByName = new Dictionary<string, Sy>();
        var addrTaken = new HashSet<long>();
        var defCount = new Dictionary<long, int>();
        var useCount = new Dictionary<long, int>();
        var firstIdx = new Dictionary<long, int>();
        var lastIdx = new Dictionary<long, int>();
        var instrs = new List<Tu>();
        var callPrefix = new List<int> { 0 };
        var lineInstrs = new Dictionary<long, List<Tu>>();

        foreach (var v in pm.symbols()) {
            if (v.cls is not (4 or 5) || v.@base != v) continue;
            string nm = symName(pm, v);
            if (VAR_NAME.IsMatch(nm)) symByName.TryAdd(nm, v);
        }
        foreach (var t in pm.list()) {
            if (!t.instr) continue;
            int idx = instrs.Count;
            instrs.Add(t);
            callPrefix.Add(callPrefix[^1] + (t.kind == 0xe ? 1 : 0));
            if (t.line > 0) {
                if (!lineInstrs.TryGetValue(t.line, out var l)) lineInstrs[t.line] = l = [];
                l.Add(t);
            }
            void touch(long sp, bool isDef) {
                if (!firstIdx.ContainsKey(sp)) firstIdx[sp] = idx;
                lastIdx[sp] = idx;
                if (isDef) defCount[sp] = defCount.GetValueOrDefault(sp) + 1;
                else useCount[sp] = useCount.GetValueOrDefault(sp) + 1;
            }
            foreach (var d in t.dsts()) {
                if (d.kind is 1 or 2 && !d.sym.no) touch(d.sym.@base.p, true);
            }
            foreach (var s in t.srcs()) {
                if (s.kind == 3 && !s.sym.no) addrTaken.Add(s.sym.@base.p);
                else if (s.kind is 1 or 2 && !s.sym.no) touch(s.sym.@base.p, false);
            }
        }
        bool liveAcrossCall(long sp) =>
            firstIdx.TryGetValue(sp, out int a) && lastIdx.TryGetValue(sp, out int b) && b > a &&
            callPrefix[b] - callPrefix[a + 1] > 0;

        // Convert diff/hunk tu.lines into body indices, plus expand to defs of diffVars
        var surpBody = new HashSet<long>(surplusLines.Select(toBodyIdx).Where(i => i >= 0 && i < src.body.Count));
        var missBody = new HashSet<long>(missingLines.Select(toBodyIdx).Where(i => i >= 0 && i < src.body.Count));
        var constBody = new HashSet<long>(constLines.Select(toBodyIdx).Where(i => i >= 0 && i < src.body.Count));
        var diffBody = new HashSet<long>(diffLines.Select(toBodyIdx).Where(i => i >= 0 && i < src.body.Count));
        bool near(long idx, HashSet<long> set) => set.Contains(idx) || set.Contains(idx - 1) || set.Contains(idx + 1);

        // Count C++ defs per variable (same as rcvars.alternatives)
        var cppDefs = new Dictionary<string, int>();
        var formals = src.formals();
        foreach (string ln in src.body)
            if (rcread.DEF.match(ln) is { } dm) cppDefs[dm.g(1)] = cppDefs.GetValueOrDefault(dm.g(1)) + 1;

        var list = new List<Cand>();
        int candSeq = 0;

        // ---- Walk every C++ statement in src.body to build exact 1:1 compiler-grounded candidates ----
        for (int bi = 0; bi < src.body.Count; bi++) {
            string ln = src.body[bi];
            long tuLn = toTuLine(bi);
            if (!lineInstrs.TryGetValue(tuLn, out var lTus) || lTus.Count == 0) continue;

            bool isSurp = near(bi, surpBody);
            bool isMiss = near(bi, missBody);
            bool isConst = near(bi, constBody);
            bool isDiff = near(bi, diffBody);

            // ==== Family 1: Definitions `vX = rhs;` (direct / expr_inline / const_inline / join / split) ====
            if (rcread.DEF.match(ln) is { } defm) {
                string vX = defm.g(1), rhs = defm.g(2);
                if (symByName.TryGetValue(vX, out var dSym) && dSym.cls == 4 && !addrTaken.Contains(dSym.p) && isScalarType(dSym.type)) {
                    // Find the tuple on line tuLn that writes vX
                    Tu? defTu = lTus.LastOrDefault(t => writesBase(t, dSym.p));
                    if (defTu is not null) {
                        bool varInSurp = isSurp || surplusVars.Contains(vX);
                        bool varInMiss = isMiss || missingVars.Contains(vX);
                        bool varInDiff = isDiff || diffVars.Contains(vX);
                        long reachEnd = cppReach(src, bi + 1, vX);
                        long endTuLn = toTuLine(reachEnd);

                        // Also check if any read of vX inside [bi+1 .. reachEnd) is in a diff/surplus hunk
                        bool readInSurp = varInSurp, readInDiff = varInDiff;
                        for (long rj = bi + 1; rj < reachEnd && !readInSurp; rj++) {
                            if ((surpBody.Contains(rj) || diffBody.Contains(rj)) && Regex.IsMatch(src.body[rj], $@"(?<![\w.&]){vX}\b(?!\.)")) {
                                if (surpBody.Contains(rj)) readInSurp = true;
                                readInDiff = true;
                            }
                        }

                        // ---- 1A: Pure-expression / copy / const inlining (`direct`) ----
                        bool selfRef = Regex.IsMatch(rhs, $@"(?<![\w.&]){vX}\b(?!\.)");
                        bool acrossCall = liveAcrossCall(dSym.p);
                        var copyM = COPY_RX.Match(ln);
                        if (!selfRef && (copyM.Success || (rcread.pure(rhs) && ln.Length < 200))) {
                            // Extract pure chain of tuples on tuLn producing vX
                            var chain = extractPureChain(pm, lTus, defTu, dSym.p, out var srcBases, out bool readsMem);
                            if (chain is not null && chain.Count > 0 && directSafeInCpp(src, bi, reachEnd, vX, rhs, readsMem)) {
                                bool isSimpleVarCopy = chain.Count == 1 && chain[0].op == 0x510 && chain[0].src.kind is 1 or 2 && !chain[0].src.sym.no &&
                                    chain[0].src.sym.@base.cls is 4 or 5 && chain[0].src.sym.@base.size == dSym.size &&
                                    VAR_NAME.IsMatch(symName(pm, chain[0].src.sym.@base));
                                bool isConstDef = chain.Count == 1 && chain[0].op == 0x510 && chain[0].src.kind == 7;
                                // Tier 1: touches diff/surplus/const hunk. Tier 2: non-mem pure expr / copy / const live across calls (affects callee-saved reg pressure / prologue-epilogue)
                                bool keepTier2 = !readsMem && (isSimpleVarCopy || isConstDef || acrossCall);
                                if (readInSurp || readInDiff || isConst || keepTier2) {
                                    string gate = isConstDef ? "const_inline[PpSsaMovZero 10076230]"
                                        : isSimpleVarCopy ? "copy_direct[GoptCanCopyValue 1010f280]"
                                        : "expr_inline[GoptCanCopyValue 1010f280 / AddrModes 10062620]";
                                    int prio = isConstDef ? (isConst ? 12 : readInDiff ? 28 : 56)
                                        : readInSurp ? (isSimpleVarCopy ? 8 : 10)
                                        : readInDiff ? (isSimpleVarCopy ? 20 : 22)
                                        : acrossCall ? (isSimpleVarCopy ? 48 : 50) : 60;

                                    long[] chainPs = chain.Select(u => u.p).ToArray();
                                    long defP = defTu.p, dstP = dSym.p;
                                    long[] srcBaseArr = srcBases.ToArray();
                                    bool cReadsMem = readsMem;
                                    bool singleDefDst = defCount.GetValueOrDefault(dstP) == 1;
                                    long startLn = tuLn + 1, stopLn = endTuLn;

                                    list.Add(new($"direct {vX}@{tuLn}", gate, prio, cm => {
                                        applyDirect(cm, chainPs, defP, dstP, srcBaseArr, cReadsMem, singleDefDst, startLn, stopLn);
                                    }));
                                }
                            }
                        }

                        // ---- 1B: copy_join (`vX = vY;` where vY is single-def local) ----
                        if (copyM.Success) {
                            string vY = copyM.Groups[3].Value;
                            if (vY[0] == 'v' && vY != vX && cppDefs.GetValueOrDefault(vY) == 1 &&
                                !src.body.Any(l => Regex.IsMatch(l, $@"&{vY}\b") || midAssign(l, vY)) &&
                                symByName.TryGetValue(vY, out var sSym) && sSym.cls == 4 && !addrTaken.Contains(sSym.p) &&
                                isScalarType(sSym.type) && sSym.size == dSym.size) {
                                bool hotJoin = readInSurp || surplusVars.Contains(vY);
                                bool diffJoin = readInDiff || diffVars.Contains(vY);
                                long copyP = defTu.p, dstP = dSym.p, srcP = sSym.p;
                                int prio = hotJoin ? 11 : diffJoin ? 26 : (acrossCall || liveAcrossCall(sSym.p)) ? 52 : 64;
                                list.Add(new($"join {vX}={vY}@{tuLn}", "copy_join[NColCombineLifetimes 101475b0]", prio, cm => {
                                    var cx = cm.tu(copyP);
                                    var dS = cm.sy(dstP);
                                    var sS = cm.sy(srcP);
                                    cx.remove();
                                    foreach (var t in cm.list()) {
                                        if (!t.instr) continue;
                                        foreach (var o in t.dsts().Concat(t.srcs())) {
                                            if (o.kind is 1 or 2 && !o.sym.no && o.sym.@base.p == srcP)
                                                o.sym = cm.part(dS, o.sym.off - sS.off, o.type, o.size);
                                        }
                                    }
                                }));
                            }
                        }

                        // ---- 1C: copy_split (`vX = E;` when vX has >=2 defs, immediate and late) ----
                        int totalDefsX = cppDefs.GetValueOrDefault(vX) + (formals.Has(vX) ? 1 : 0);
                        if (!copyM.Success && totalDefsX > 1 && (ANY_VAR.IsMatch(rhs) || rhs.Contains('(')) &&
                            (varInMiss || varInDiff || readInDiff) && !hasMidAssignInRange(src, bi + 1, reachEnd, vX)) {
                            // Verify there is at least one read of vX in [bi+1 .. reachEnd)
                            int cppReads = 0;
                            for (long rj = bi + 1; rj < reachEnd; rj++)
                                if (Regex.IsMatch(src.body[rj], $@"(?<![\w.&]){vX}\b(?!\.)")) cppReads++;
                            if (cppReads > 0) {
                                long defP = defTu.p, symP = dSym.p, type = dSym.type, size = dSym.size;
                                long startLn = tuLn + 1, stopLn = endTuLn;
                                int seq = ++candSeq;
                                int prio = varInMiss ? 12 : 24;
                                list.Add(new($"split {vX}@{tuLn}", "copy_split[GoptSingleUseCopyProp 1010c770]", prio, cm => {
                                    applySplit(cm, defP, symP, type, size, startLn, stopLn, -1, seq);
                                }));
                                // Also late split when to > bi + 2 (exact rcvars.split rule)
                                long to = bi + 1;
                                while (to < reachEnd && !setsLine(src.body[to], vX) &&
                                       !src.body[to].StartsWith("goto ") && !src.body[to].StartsWith("return") &&
                                       src.body[to] is not ("break;" or "continue;")) to++;
                                if (to > bi + 2) {
                                    long lateLn = toTuLine(to);
                                    int seq2 = ++candSeq;
                                    list.Add(new($"split_late {vX}@{tuLn}", "copy_split[GoptSingleUseCopyProp 1010c770]", prio + 3, cm => {
                                        applySplit(cm, defP, symP, type, size, startLn, stopLn, lateLn, seq2);
                                    }));
                                }
                            }
                        }
                    }
                }
            }

            // ==== Family 2: copy_intro (`copy vX@L` / `copy_once vX@L`) on diff/missing lines ====
            if ((isMiss || isDiff) && roomAt(src, bi)) {
                var seenV = new HashSet<string>();
                long atP = lTus[0].p;
                foreach (Match vm in ANY_VAR.Matches(ln)) {
                    string vNm = vm.Value;
                    if (setsLine(ln, vNm) && vm.Index == 0) continue;
                    if (!seenV.Add(vNm)) continue;
                    if (!symByName.TryGetValue(vNm, out var vSym) || addrTaken.Contains(vSym.p) || !isScalarType(vSym.type)) continue;
                    int totalDefs = cppDefs.GetValueOrDefault(vNm) + (formals.Has(vNm) ? 1 : 0);
                    if (totalDefs < 2 && !addrTaken.Contains(vSym.p)) continue;
                    // Must actually be read on line tuLn in IR
                    if (!lTus.Any(t => readsBase(t, vSym.p))) continue;

                    long reachEnd = cppReach(src, bi, vNm);
                    if (hasMidAssignInRange(src, bi, reachEnd, vNm)) continue;
                    long stopLn = toTuLine(reachEnd);
                    long symP = vSym.p, type = vSym.type, size = vSym.size;
                    int seq = ++candSeq;
                    int prio = (isMiss || missingVars.Contains(vNm)) ? 14 : 34;
                    list.Add(new($"copy {vNm}@{tuLn}", "copy_intro[GoptCopyPropagation 1005aca0]", prio, cm => {
                        applyCopyIntro(cm, atP, symP, type, size, tuLn, stopLn, seq);
                    }));
                    if (reachEnd > bi + 1 && (isMiss || missingVars.Contains(vNm))) {
                        int seq2 = ++candSeq;
                        list.Add(new($"copy_once {vNm}@{tuLn}", "copy_intro[GoptCopyPropagation 1005aca0]", prio + 4, cm => {
                            applyCopyIntro(cm, atP, symP, type, size, tuLn, tuLn + 1, seq2);
                        }));
                    }
                }
            }

            // ==== Family 3: addr_part (`part vX+C@L`) for repeated [v + d] on diff lines ====
            if ((isMiss || isDiff || isSurp) && roomAt(src, bi)) {
                var seenPart = new HashSet<(string, long)>();
                long atP = lTus[0].p;
                foreach (Match om in OFF_RX.Matches(ln)) {
                    string vNm = om.Groups[1].Value;
                    if (!long.TryParse(om.Groups[2].Value, out long cOff) || cOff < 4) continue;
                    if (!seenPart.Add((vNm, cOff))) continue;
                    if (!symByName.TryGetValue(vNm, out var vSym) || !isScalarType(vSym.type) || vSym.size != 8) continue;
                    long reachEnd = cppReach(src, bi, vNm);
                    int occ = 0;
                    for (long rj = bi; rj < reachEnd; rj++)
                        foreach (Match om2 in OFF_RX.Matches(src.body[rj]))
                            if (om2.Groups[1].Value == vNm && long.TryParse(om2.Groups[2].Value, out long d2) && d2 >= cOff) occ++;
                    if (occ < 2) continue;

                    long stopLn = toTuLine(reachEnd);
                    long symP = vSym.p, type = vSym.type;
                    int seq = ++candSeq;
                    int prio = isMiss ? 15 : 28;
                    list.Add(new($"part {vNm}+{cOff}@{tuLn}", "addr_part[BuildArgMap 100b9e10 / AddrModes 10062620]", prio, cm => {
                        applyPart(cm, atP, symP, type, cOff, tuLn, stopLn, seq);
                    }));
                }
            }

            // ==== Family 4: const_var (`const_var C@L`) for repeated constants near const/missing hunks ====
            if ((isConst || isMiss) && roomAt(src, bi)) {
                var seenC = new HashSet<(long, long)>();
                long atP = lTus[0].p;
                long reachEnd = cppReach(src, bi, null);
                long stopLn = toTuLine(reachEnd);
                foreach (var x in lTus) {
                    foreach (var o in x.srcs()) {
                        if (o.kind != 7 || (o.fl & 0x80) != 0) continue;
                        long sz = o.type & 0xfff;
                        if (sz is not (4 or 8)) continue;
                        long cv = o.val;
                        if (cv < int.MinValue || cv > int.MaxValue) continue;
                        if (!seenC.Add((cv, sz))) continue;
                        // Require >=2 uses of this constant across [tuLn .. stopLn) so CmdIdentifyImmedCandidates can share it
                        int uses = 0;
                        for (long ln2 = tuLn; ln2 < stopLn && uses < 2; ln2++) {
                            if (!lineInstrs.TryGetValue(ln2, out var t2s)) continue;
                            foreach (var t2 in t2s)
                                foreach (var a in t2.srcs())
                                    if (a.kind == 7 && a.val == cv && (a.type & 0xfff) == sz && (a.fl & 0x80) == 0) uses++;
                        }
                        if (uses < 2) continue;
                        long type = o.type;
                        int seq = ++candSeq;
                        int prio = isConst ? 18 : 26;
                        list.Add(new($"const_var {cv}@{tuLn}", "const_var[CmdIdentifyImmedCandidates 10067bc0]", prio, cm => {
                            applyConstVar(cm, atP, type, sz, cv, tuLn, stopLn, seq);
                        }));
                    }
                }
            }
        }

        // ==== Family 5: copy_one (`one vA=vB`) for non-overlapping same-type locals ====
        var onePairs = new HashSet<(string, string)>();
        // 5a: Pairs sharing identical RHS in C++ (exact rcvars.alternatives heuristic)
        var byRhs = new Dictionary<string, List<string>>();
        foreach (string ln in src.body) {
            if (rcread.DEF.match(ln) is { } dm && dm.g(1)[0] == 'v' && dm.g(2).Length > 3) {
                if (!byRhs.TryGetValue(dm.g(2), out var l)) byRhs[dm.g(2)] = l = [];
                if (!l.Contains(dm.g(1))) l.Add(dm.g(1));
            }
        }
        foreach (var l in byRhs.Values) {
            for (int a = 0; a < l.Count; a++) {
                for (int b = a + 1; b < Math.Min(l.Count, a + 4); b++) {
                    if (!symByName.TryGetValue(l[a], out var sa) || !symByName.TryGetValue(l[b], out var sb)) continue;
                    if (sa.cls != 4 || sb.cls != 4 || sa.type != sb.type || sa.size != sb.size) continue;
                    if (addrTaken.Contains(sa.p) || addrTaken.Contains(sb.p) || !firstIdx.ContainsKey(sa.p) || !firstIdx.ContainsKey(sb.p)) continue;
                    if (firstIdx[sb.p] <= lastIdx[sa.p] && firstIdx[sa.p] <= lastIdx[sb.p]) continue;
                    if (!diffVars.Contains(l[a]) && !diffVars.Contains(l[b])) continue;
                    if (!onePairs.Add((l[a], l[b]))) continue;
                    long pa = sa.p, pb = sb.p;
                    list.Add(new($"one {l[a]}={l[b]}", "copy_one[NColCombineLifetimes 101475b0]", 25, cm => applyOne(cm, pa, pb)));
                }
            }
        }
        // 5b: Non-overlapping locals directly touching surplus/missing vars
        var scalarLocals = symByName.Values
            .Where(v => v.cls == 4 && !addrTaken.Contains(v.p) && isScalarType(v.type) && firstIdx.ContainsKey(v.p))
            .OrderBy(v => firstIdx[v.p])
            .ToList();
        int oneCount = 0;
        for (int a = 0; a < scalarLocals.Count && oneCount < 10; a++) {
            var vaS = scalarLocals[a];
            string na = symName(pm, vaS);
            for (int b = a + 1; b < scalarLocals.Count && oneCount < 10; b++) {
                var vbS = scalarLocals[b];
                if (vbS.type != vaS.type || vbS.size != vaS.size) continue;
                if (firstIdx[vbS.p] <= lastIdx[vaS.p]) continue;
                string nb = symName(pm, vbS);
                if (!surplusVars.Contains(na) && !surplusVars.Contains(nb) && !missingVars.Contains(na) && !missingVars.Contains(nb)) continue;
                if (!onePairs.Add((na, nb))) continue;
                oneCount++;
                long pa = vaS.p, pb = vbS.p;
                list.Add(new($"one {na}={nb}", "copy_one[NColCombineLifetimes 101475b0]", 36, cm => applyOne(cm, pa, pb)));
            }
        }

        // Order by priority (highest-signal hunk matches first), cap to keep per-function budget tight
        list.Sort((x, y) => {
            int pc = x.priority.CompareTo(y.priority);
            return pc != 0 ? pc : string.CompareOrdinal(x.name, y.name);
        });
        if (list.Count > 55) list = list.GetRange(0, 55);
        return list;
    }

    /// <summary>Walk backwards within lineInstrs from defTu to collect the pure computation chain for vX = E.</summary>
    static List<Tu>? extractPureChain(Mem pm, List<Tu> lineTus, Tu defTu, long dstP, out HashSet<long> srcBases, out bool readsMem) {
        var bases = new HashSet<long>();
        bool mem = false;
        srcBases = bases;
        readsMem = false;
        int endIdx = lineTus.IndexOf(defTu);
        if (endIdx < 0) return null;

        var needed = new HashSet<long>();
        var picked = new List<Tu>();

        bool addTuple(Tu u) {
            if (u.kind != 0xc || !isPureOp(u.op)) return false;
            if (u.dsts().Count() != 1 || u.dst.kind is not (1 or 2) || u.dst.sym.no) return false;
            if (u.dst.isvolatile) return false;
            foreach (var s in u.srcs()) {
                if (s.isvolatile) return false;
                if (s.kind == 6) mem = true;
                else if (s.kind is 1 or 2 && !s.sym.no) {
                    var b = s.sym.@base;
                    if (b.p == dstP) return false; // self-referential
                    // Nameless cls==4 temps (e.g. intrinsic return values) must be walked into, NOT treated as source vars!
                    if (b.cls == 3 || (b.cls == 4 && !VAR_NAME.IsMatch(symName(pm, b)))) needed.Add(b.p);
                    else if (b.cls is 4 or 5) bases.Add(b.p);
                } else if (s.kind is not (3 or 4 or 5 or 7 or 8)) return false;
            }
            picked.Add(u);
            return true;
        }

        if (!addTuple(defTu)) return null;
        for (int k = endIdx - 1; k >= 0 && needed.Count > 0; k--) {
            var u = lineTus[k];
            if (u.dsts().Count() == 1 && u.dst.kind is 1 or 2 && !u.dst.sym.no && needed.Remove(u.dst.sym.@base.p)) {
                if (!addTuple(u)) return null;
            }
        }
        if (needed.Count > 0 || picked.Count > 6) return null;
        picked.Reverse();
        readsMem = mem;
        return picked;
    }

    // ---- IR mutation implementations (all run on isolated Mem clones) ----

    void applyDirect(Mem cm, long[] chainPs, long defP, long dstP, long[] srcBases, bool readsMem, bool singleDefDst, long startLn, long stopLn) {
        var chain = chainPs.Select(p => cm.tu(p)).ToList();
        var defTu = cm.tu(defP);
        var dS = cm.sy(dstP);
        var srcBaseSet = new HashSet<long>(srcBases);
        bool isSimpleVar = chain.Count == 1 && chain[0].op == 0x510 && chain[0].src.kind is 1 or 2 && !chain[0].src.sym.no &&
            chain[0].src.sym.@base.cls is 4 or 5 && chain[0].src.sym.@base.size == dS.size &&
            VAR_NAME.IsMatch(symName(cm, chain[0].src.sym.@base));
        bool isConst = chain.Count == 1 && chain[0].op == 0x510 && chain[0].src.kind == 7;
        Sy simpleSrc = isSimpleVar ? chain[0].src.sym.@base : cm.sy(0);
        long constVal = isConst ? chain[0].src.val : 0;

        int replaced = 0;
        for (var t = defTu.next; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line >= stopLn) break;
            if (t.line > 0 && t.line < startLn) continue;

            if (readsBase(t, dstP)) {
                if (isSimpleVar) {
                    replaced += rewriteReads(cm, t, dstP, dS, simpleSrc);
                } else if (isConst) {
                    foreach (var a in t.srcs().ToList()) {
                        if (a.kind is 1 or 2 && !a.sym.no && a.sym.@base.p == dstP && (a.fl & 0x80) == 0) {
                            t.replace(a, cm.num(a.type, constVal));
                            replaced++;
                        }
                    }
                } else {
                    // Clone pure chain separately for each read operand `a` so every fresh cls==3 temp is strictly single-use
                    foreach (var a in t.srcs().ToList()) {
                        if (a.kind is not (1 or 2) || a.sym.no || a.sym.@base.p != dstP) continue;
                        var tempMap = new Dictionary<long, Sy>();
                        Sy finalTmp = cm.sy(0);
                        long oldLine = cm.line; cm.line = t.line;
                        for (int ci = 0; ci < chain.Count; ci++) {
                            var u = chain[ci];
                            var clonedSrcs = new List<Tu>();
                            foreach (var s in u.srcs()) {
                                if ((s.fl & 0x80) != 0) continue; // regsOf re-appends mem base/index automatically
                                var sc = cm.copy(s);
                                remapCloneOperand(cm, sc, tempMap);
                                clonedSrcs.Add(sc);
                            }
                            var nt = cm.temp(u.dst.type);
                            if (ci < chain.Count - 1) tempMap[u.dst.sym.@base.p] = nt;
                            else finalTmp = nt;
                            var dstOp = cm.reg(u.dst.type, nt);
                            cm.w32(dstOp.p + 0x28, nt.p);
                            var ins = cm.ins(u.op, u.type, dstOp, t, clonedSrcs.ToArray());
                            ins.line = t.line;
                            nt.def = ins;
                        }
                        cm.line = oldLine;
                        if (!finalTmp.no) {
                            var partSym = cm.part(finalTmp, a.sym.off - dS.off, a.type, a.size);
                            var rOp = cm.reg(a.type, partSym);
                            cm.w32(rOp.p + 0x28, partSym.p);
                            t.replace(a, rOp);
                            replaced++;
                        }
                    }
                }
            }

            if (writesBase(t, dstP)) break;
            if (srcBaseSet.Count > 0 && t.dsts().Any(d => d.kind is 1 or 2 && !d.sym.no && srcBaseSet.Contains(d.sym.@base.p))) break;
            if (readsMem && hasCallOrStore(t)) break;
        }

        if (replaced == 0) return;
        if (singleDefDst) {
            bool anyLeft = false;
            var chainSet = new HashSet<long>(chainPs);
            foreach (var t in cm.list()) {
                if (!t.instr || chainSet.Contains(t.p)) continue;
                if (readsBase(t, dstP)) { anyLeft = true; break; }
            }
            if (!anyLeft) {
                for (int ci = chain.Count - 1; ci >= 0; ci--) chain[ci].remove();
            }
        }
    }

    static void remapCloneOperand(Mem cm, Tu o, Dictionary<long, Sy> tempMap) {
        if (o.kind is 1 or 2 && !o.sym.no && tempMap.TryGetValue(o.sym.@base.p, out var ns)) {
            var ps = cm.part(ns, o.sym.off - o.sym.@base.off, o.type, o.size);
            o.sym = ps;
            if (o.kind == 1) cm.w32(o.p + 0x28, ps.p);
        } else if (o.kind is 5 or 6) {
            if (!o.@base.no) remapCloneOperand(cm, o.@base, tempMap);
            if (!o.index.no) remapCloneOperand(cm, o.index, tempMap);
        }
    }

    void applySplit(Mem cm, long defP, long symP, long type, long size, long startLn, long stopLn, long lateLn, int seq) {
        var dx = cm.tu(defP);
        var dS = cm.sy(symP);
        var fresh = makeFreshLocal(cm, type, size, $"sp{seq}");
        foreach (var dd in dx.dsts()) {
            if (dd.kind is 1 or 2 && !dd.sym.no && dd.sym.@base.p == symP)
                dd.sym = cm.part(fresh, dd.sym.off - dS.off, dd.type, dd.size);
        }

        // Rewrite reads of symP in [startLn .. stopLn) before any redefinition of symP
        Tu insertAt = dx.next;
        bool placedLate = lateLn < 0;
        for (var t = dx.next; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (!placedLate && t.line >= lateLn) { insertAt = t; placedLate = true; }
            if (t.line >= stopLn) break;
            if (t.line >= startLn) {
                rewriteReads(cm, t, symP, dS, fresh);
                if (writesBase(t, symP)) break;
            }
        }
        if (!placedLate) return;

        long oldLine = cm.line; cm.line = lateLn < 0 ? dx.line : lateLn;
        var cp = cm.ins(0x510, type, makeVarOp(cm, dS, type), insertAt, makeVarOp(cm, fresh, type));
        cp.line = lateLn < 0 ? dx.line : lateLn;
        cm.line = oldLine;
    }

    void applyCopyIntro(Mem cm, long atP, long symP, long type, long size, long startLn, long stopLn, int seq) {
        var at = cm.tu(atP);
        var sS = cm.sy(symP);
        var fresh = makeFreshLocal(cm, type, size, $"cp{seq}");
        long oldLine = cm.line; cm.line = startLn;
        var cp = cm.ins(0x510, type, makeVarOp(cm, fresh, type), at, makeVarOp(cm, sS, type));
        cp.line = startLn;
        cm.line = oldLine;

        for (var t = at; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line >= stopLn) break;
            if (t.line >= startLn) {
                rewriteReads(cm, t, symP, sS, fresh);
                if (writesBase(t, symP)) break;
            }
        }
    }

    void applyPart(Mem cm, long atP, long symP, long type, long cOff, long startLn, long stopLn, int seq) {
        var at = cm.tu(atP);
        var sS = cm.sy(symP);
        var fresh = makeFreshLocal(cm, type, 8, $"pt{seq}");
        long oldLine = cm.line; cm.line = startLn;
        var add = cm.ins(0x52c, type, makeVarOp(cm, fresh, type), at, makeVarOp(cm, sS, type), cm.num(type, cOff));
        add.line = startLn;
        cm.line = oldLine;

        for (var t = at; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line >= stopLn) break;
            if (t.line < startLn) continue;
            // Rewrite memory/EA operands `[v + d]` (d >= cOff)
            foreach (var o in t.srcs().Concat(t.dsts())) {
                if (o.kind is 5 or 6 && !o.@base.no && o.@base.kind is 1 or 2 && !o.@base.sym.no && o.@base.sym.@base.p == symP && o.disp >= cOff) {
                    o.@base.sym = cm.part(fresh, 0, o.@base.type, o.@base.size);
                    o.disp -= cOff;
                }
            }
            // Rewrite `ADD(v, d)` (d >= cOff)
            if (t.op == 0x52c && !t.src.no && !t.src.next.no && t.src.next.next.no) {
                Tu s1 = t.src, s2 = t.src.next;
                if (s1.kind is 1 or 2 && !s1.sym.no && s1.sym.@base.p == symP && s2.kind == 7 && s2.val >= cOff) {
                    s1.sym = cm.part(fresh, 0, s1.type, s1.size);
                    if (s2.val == cOff) { t.op = 0x510; t.drop(s2); }
                    else s2.val -= cOff;
                }
            }
            if (writesBase(t, symP)) break;
        }
    }

    void applyConstVar(Mem cm, long atP, long type, long sz, long cv, long startLn, long stopLn, int seq) {
        var at = cm.tu(atP);
        var fresh = makeFreshLocal(cm, type, sz, $"ck{seq}");
        long oldLine = cm.line; cm.line = startLn;
        var cp = cm.ins(0x510, type, makeVarOp(cm, fresh, type), at, cm.num(type, cv));
        cp.line = startLn;
        cm.line = oldLine;

        for (var t = at; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line >= stopLn) break;
            if (t.line < startLn) continue;
            foreach (var a in t.srcs().ToList()) {
                if (a.kind == 7 && a.val == cv && (a.type & 0xfff) == sz && (a.fl & 0x80) == 0)
                    t.replace(a, makeVarOp(cm, fresh, a.type));
            }
        }
    }

    static void applyOne(Mem cm, long pa, long pb) {
        var sA = cm.sy(pa);
        var sB = cm.sy(pb);
        foreach (var t in cm.list()) {
            if (!t.instr) continue;
            foreach (var o in t.dsts().Concat(t.srcs())) {
                if (o.kind is 1 or 2 && !o.sym.no && o.sym.@base.p == pb)
                    o.sym = cm.part(sA, o.sym.off - sB.off, o.type, o.size);
            }
        }
    }
}
