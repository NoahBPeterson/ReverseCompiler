using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace model;

/// <summary>The optimizer, addressing-mode builder, and register allocator asked backwards for
/// the address of a member / sub-object kept in a variable (`v = (P)((s8)obj + K)`) vs written out
/// at every use (`(s8)obj + K`).
///
/// Compiler gates (verified in local/c2decomp/functions.tsv):
///   - BuildAddr 10062950 / AddrModes 10062620  : folds single-use `p + K` temps into `[p + K]` / `lea`
///   - GoptOptimizeInstr 1005a7a0 / GoptCommonSubExpression 101565b0 : treats `p + K` as CHEAP (never auto-CSEs it)
///   - GoptSingleUseCopyProp 1010c770           : folds single-use named locals unless multi-use or blocked by a wall
///   - GoptCanCopyValue 1010f280                : keeps multi-use `v = p + K` in its own variable across uses
///   - NColor 10066390                          : allocates a register for the surviving pointer variable
///
/// Proposals (both directions, exact 1:1 with `AddrWhy.step(name, src)` -> `Alt?`):
///   Naming `p + K` (sum written out -> named pointer variable `vNew = (P)((s8)p + K)`):
///     - name p+K@L             : from line L to end of block, all offsets >= K
///     - name_exact p+K@L       : from line L to end of block, exact offset K only
///     - name_span p+K:W@L      : from line L to end of block, sub-object offset window [K, K + W)
///     - name_wall p+K@L        : from line L to end of block with `__assume(1);` wall behind def
///     - name_all p+K           : all uses in function (at entry for formal aN or after unique def for local vN)
///     - name_all_span p+K:W    : all uses in function for sub-object window [K, K + W) (W=1 for exact K)
///     - name_frame &amp;vObj+K@L   : stack sub-object `vNew = (P)((s8)&amp;vObj + K)` from line L to end of block
///   Folding named `vX = (P)((s8)p + K)` (or `&amp;vObj + K` / `DAT + K`) back into uses:
///     - fold vX@L              : all uses on vX's reach (whole function if single-def vX &amp; immutable base)
///     - fold_block vX@L@U      : partial fold of vX's uses on block starting at line U
///   Re-basing existing `vX = (P)((s8)p + K1)` to `K2`:
///     - rebase vX=p+K2@L       : shift anchor K1 -> K2 and adjust all [vX + d] / (vX + d) by +(K1 - K2)
/// </summary>
public sealed class AddrWhy {
    public const long at = BytesFromFront.at; // 0x100b31b0: FgSimpleFoldCmps, behind inliner, before FrontHalf + GlobalOptimize

    public sealed record Detail(
        string name, string gate, int baseRows, int newRows, int baseSkel, int newSkel,
        long ms, bool changed);

    static readonly Regex VAR_NAME = new(@"^[av]\d+$", RegexOptions.Compiled);
    static readonly Regex ANY_VAR = new(@"(?<![\w.&])[av]\d+\b(?!\.)", RegexOptions.Compiled);
    // Matches `((s8)p + 16i64)`, `(s8)p + 16i64`, `((u8)p + 16ui64)`, `((s8)p + -8i64)` (not followed by * / % << >>)
    static readonly Regex PTR_SUM_RX = new(
        @"(?<open>\()?\((?<ty>s8|u8)\)(?<var>[av]\d+) \+ (?<off>-?\d+)(?<suf>i64|ui64)(?![ \t]*[\*/%<>])(?<close>\))?",
        RegexOptions.Compiled);
    static readonly Regex FRAME_SUM_RX = new(
        @"(?<open>\()?\((?<ty>s8|u8)\)&(?<var>v\d+) \+ (?<off>-?\d+)(?<suf>i64|ui64)(?![ \t]*[\*/%<>])(?<close>\))?",
        RegexOptions.Compiled);
    // Matches `vX = (P)((s8)p + 16i64);`, `vX = (s8)p + 16i64;`, `vX = (P)((s8)&vObj + 16i64);`, `vX = (P)(DAT_xxx + 16i64);`
    static readonly Regex NAMED_PTR_DEF_RX = new(
        @"^(?:auto )?(?<dst>v\d+) = (?:\((?:P|PR|s8|u8)\)|\()*(?:\((?:s8|u8)\))?(?<base>&?v\d+|a\d+|DAT_[0-9a-f]+) \+ (?<off>-?\d+)(?:i64|ui64)\)*;$",
        RegexOptions.Compiled);
    static readonly Regex MEM_DISP_RX = new(@"\[r\w+ [+-] 0x[0-9a-f]+\]", RegexOptions.Compiled);

    readonly Mem m;
    readonly Func<Mem>? freshMem;
    readonly string text;
    readonly Lst<rccmp.GI> want;
    readonly long va;
    readonly bool fromOptimizer;

    public int baselineRows, baselineSkel, bestRows, bestSkel;
    public int wantLeaHunks, dropLeaHunks, dispHunks;
    public int alignedInstrs, totalInstrs;
    public int candidates, optReplayed, backReplayed, optChanged, changed, failed;
    public long baselineMs, totalMs;
    public string error = "";
    public List<(string name, int gain, string gate)> proposals = [];
    public List<Detail> details = [];

    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    public AddrWhy(Mem m, string text, Lst<rccmp.GI> target, bool fromOptimizer = false, Func<Mem>? freshMem = null) {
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
        var w = new AddrWhy(m, text, target, fromOptimizer, freshMem);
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
                foreach (var d in x.dsts()) {
                    mix(d.kind); mix(d.op); mix(d.type);
                    if (d.kind is 1 or 2 or 3 && !d.sym.no) mix(d.sym.id);
                    else if (d.kind is 5 or 6) { mix(d.disp); if (!d.@base.no && !d.@base.sym.no) mix(d.@base.sym.id); }
                }
                foreach (var s in x.srcs()) {
                    mix(s.kind); mix(s.op); mix(s.type);
                    if (s.kind is 1 or 2 or 3 && !s.sym.no) mix(s.sym.id);
                    else if (s.kind is 5 or 6) { mix(s.disp); if (!s.@base.no && !s.@base.sym.no) mix(s.@base.sym.id); }
                    else if (s.kind == 7) mix(s.val);
                }
            }
            return h;
        }
    }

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

    static bool isLeaOrAddImm(rccmp.GI g) =>
        (g.mn == "lea" && g.ops.Contains('[')) ||
        (g.mn is "add" or "sub" && g.ops.Contains(", 0x"));
    static bool hasDispMem(rccmp.GI g) => MEM_DISP_RX.IsMatch(g.ops);

    Sy makeFreshPtr(Mem mm, long type, string label) {
        if (fromOptimizer) {
            var s3 = mm.temp(type);
            s3.size = 8;
            return s3;
        }
        long fe = Moves.name(mm, Moves.kind(type), 8);
        long np = mm.alloc(label.Length + 1);
        for (int i = 0; i < label.Length; i++) mm.w8(np + i, label[i]);
        mm.w32(fe + 4, np);
        var v = new Interference(mm).variable(fe);
        v.type = type;
        v.size = 8;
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

    static bool writesBase(Tu t, long symP) =>
        t.dsts().Any(d => d.kind is 1 or 2 && !d.sym.no && d.sym.@base.p == symP);

    static bool readsBase(Tu t, long symP) =>
        t.srcs().Any(a => a.kind is 1 or 2 && !a.sym.no && a.sym.@base.p == symP);

    // ---- C++ Src helpers ----
    static bool setsLine(string ln, string v) => ln.StartsWith(v + " = ") || ln.StartsWith("auto " + v + " = ");
    static bool anyAssign(string ln, string v) => Regex.IsMatch(ln, $@"(?:^|[\s(,;{{]){v}\s*=(?!=)");
    static bool midAssign(string ln, string v) => anyAssign(ln, v) && !setsLine(ln, v);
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

    static bool isMatchBalanced(Match m) => (m.Groups["open"].Success == m.Groups["close"].Success) || !m.Groups["close"].Success;

    /// <summary>Find all `(s8)var + offset` sums on a C++ line (filtering unbalanced captures).</summary>
    static IEnumerable<(string varName, long off)> findPtrSums(string ln) {
        foreach (Match m in PTR_SUM_RX.Matches(ln)) {
            if (long.TryParse(m.Groups["off"].Value, out long d))
                yield return (m.Groups["var"].Value, d);
        }
    }

    static IEnumerable<(string varName, long off)> findFrameSums(string ln) {
        foreach (Match m in FRAME_SUM_RX.Matches(ln)) {
            if (long.TryParse(m.Groups["off"].Value, out long d))
                yield return (m.Groups["var"].Value, d);
        }
    }

    static string replacePtrSums(string ln, string baseVar, long cOff, long width, string newVar, ref int hits) {
        int localHits = 0;
        string res = PTR_SUM_RX.Replace(ln, m => {
            if (m.Groups["var"].Value != baseVar) return m.Value;
            if (!long.TryParse(m.Groups["off"].Value, out long d)) return m.Value;
            if (d < cOff || d >= cOff + width) return m.Value;
            localHits++;
            string ty = m.Groups["ty"].Value;
            string suf = m.Groups["suf"].Value;
            bool hadOpen = m.Groups["open"].Success;
            bool hadClose = m.Groups["close"].Success;
            string core = d == cOff ? $"({ty}){newVar}" : $"({ty}){newVar} + {d - cOff}{suf}";
            if (hadOpen && hadClose) return $"({core})";
            if (hadOpen && !hadClose) return $"(({core})";
            if (!hadOpen && hadClose) return $"({core}))";
            return $"({core})";
        });
        hits += localHits;
        return res;
    }

    static string replaceFrameSums(string ln, string objVar, long cOff, long width, string newVar, ref int hits) {
        int localHits = 0;
        string res = FRAME_SUM_RX.Replace(ln, m => {
            if (m.Groups["var"].Value != objVar) return m.Value;
            if (!long.TryParse(m.Groups["off"].Value, out long d)) return m.Value;
            if (d < cOff || d >= cOff + width) return m.Value;
            localHits++;
            string ty = m.Groups["ty"].Value;
            string suf = m.Groups["suf"].Value;
            bool hadOpen = m.Groups["open"].Success;
            bool hadClose = m.Groups["close"].Success;
            string core = d == cOff ? $"({ty}){newVar}" : $"({ty}){newVar} + {d - cOff}{suf}";
            if (hadOpen && hadClose) return $"({core})";
            if (hadOpen && !hadClose) return $"(({core})";
            if (!hadOpen && hadClose) return $"({core}))";
            return $"({core})";
        });
        hits += localHits;
        return res;
    }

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

        (baselineRows, baselineSkel) = scoreGIs(baseGIs);
        bestRows = baselineRows;
        bestSkel = baselineSkel;
        if (baselineRows == 0) { totalMs = totalSw.ElapsedMilliseconds; return; }

        // 2. Align baseline machine instructions against target and classify lea / [r+disp] hunks
        var ops = rccmp.align(want, baseGIs);
        var wantLeaLines = new HashSet<long>();
        var dropLeaLines = new HashSet<long>();
        var dispLines = new HashSet<long>();
        var diffLines = new HashSet<long>();
        var wantLeaVars = new HashSet<string>();
        var dropLeaVars = new HashSet<string>();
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
                } else if (o.kind is 5 or 6 && !o.@base.no && !o.@base.sym.no && symName(bm, o.@base.sym) is { Length: > 0 } bnm && VAR_NAME.IsMatch(bnm)) {
                    diffVars.Add(bnm);
                    varSet?.Add(bnm);
                }
            }
        }

        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag == "equal") continue;
            bool gLea = false, oLea = false, gDisp = false, oDisp = false;
            for (int i = (int)i1; i < i2; i++) {
                if (isLeaOrAddImm(want[i])) gLea = true;
                if (hasDispMem(want[i])) gDisp = true;
            }
            for (int j = (int)j1; j < j2; j++) {
                if (isLeaOrAddImm(baseGIs[j])) oLea = true;
                if (hasDispMem(baseGIs[j])) oDisp = true;
            }
            int lo = Math.Max(0, (int)j1 - 2), hi = Math.Min(baseGIs.Count, (int)j2 + 2);
            if (gLea && !oLea) {
                wantLeaHunks++;
                for (int j = lo; j < hi; j++) noteInstr(j, wantLeaLines, wantLeaVars);
            }
            if (oLea && !gLea) {
                dropLeaHunks++;
                for (int j = lo; j < hi; j++) noteInstr(j, dropLeaLines, dropLeaVars);
            }
            if (gDisp || oDisp || (gLea && oLea)) {
                dispHunks++;
                for (int j = lo; j < hi; j++) noteInstr(j, dispLines, null);
            }
            for (int j = lo; j < hi; j++) noteInstr(j, diffLines, null);
        }

        // 3. Build targeted address-of-member candidates from preSnap IR + C++ Src
        var cands = buildCandidates(preSnap, wantLeaLines, wantLeaVars, dropLeaLines, dropLeaVars, dispLines, diffLines, diffVars);
        candidates = cands.Count;
        if (Environment.GetEnvironmentVariable("AW_DBG") == "1") {
            Console.Error.WriteLine($"[AW_DBG] wantLea=[{string.Join(",", wantLeaLines)}] dropLea=[{string.Join(",", dropLeaLines)}] disp=[{string.Join(",", dispLines)}] diffV=[{string.Join(",", diffVars)}]");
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
            } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException or TimeoutException) {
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
            if (Environment.GetEnvironmentVariable("AW_DBG") == "1")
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
        HashSet<long> wantLeaLines, HashSet<string> wantLeaVars,
        HashSet<long> dropLeaLines, HashSet<string> dropLeaVars,
        HashSet<long> dispLines, HashSet<long> diffLines, HashSet<string> diffVars) {

        var pm = cloneFrom(preSnap);
        rcread.Src? src = null;
        try { src = new rcread.Src(text); } catch { }
        if (src is null) return [];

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

        // Count C++ definitions per variable and record unique def line
        var cppDefs = new Dictionary<string, int>();
        var uniqueDefBi = new Dictionary<string, int>();
        var hasMidAssign = new HashSet<string>();
        var formals = src.formals();
        for (int bi = 0; bi < src.body.Count; bi++) {
            string ln = src.body[bi];
            if (rcread.DEF.match(ln) is { } dm) {
                string v = dm.g(1);
                cppDefs[v] = cppDefs.GetValueOrDefault(v) + 1;
                uniqueDefBi[v] = bi;
            }
            foreach (Match vm in ANY_VAR.Matches(ln))
                if (midAssign(ln, vm.Value)) hasMidAssign.Add(vm.Value);
        }

        HashSet<int> toBodySet(HashSet<long> hs) =>
            new(hs.Select(l => (int)toBodyIdx(l)).Where(i => i >= 0 && i < src.body.Count));
        var wantLeaB = toBodySet(wantLeaLines);
        var dropLeaB = toBodySet(dropLeaLines);
        var dispB = toBodySet(dispLines);
        var diffB = toBodySet(diffLines);
        bool near(int bi, HashSet<int> s) => s.Contains(bi) || s.Contains(bi - 1) || s.Contains(bi + 1);

        var list = new List<Cand>();
        var emitted = new HashSet<string>();
        int seq = 0;

        void addCand(string spec, string gate, int prio, Action<Mem> apply) {
            if (!emitted.Add(spec)) return;
            // Verify C++ step succeeds cleanly before wasting a model replay
            if (step(spec, src) is not { } stFn) return;
            try {
                if (stFn(src) is null) return;
            } catch { return; }
            list.Add(new(spec, gate, prio, apply));
        }

        // =========================================================================
        // DIRECTION 1: Name `p + K` into a local variable `vNew = (P)((s8)p + K)`
        // =========================================================================

        // 1A. Collect all (baseVar, offset) occurrences across body lines
        var allVarOffs = new Dictionary<string, List<(int bi, long off)>>();
        for (int bi = 0; bi < src.body.Count; bi++) {
            string ln = src.body[bi];
            foreach (var (vNm, d) in findPtrSums(ln)) {
                if (d == 0) continue;
                if (!allVarOffs.TryGetValue(vNm, out var l)) allVarOffs[vNm] = l = [];
                l.Add((bi, d));
            }
        }

        // 1B. Block-scoped naming (`name`, `name_exact`, `name_span`, `name_wall`)
        for (int bi = 0; bi < src.body.Count; bi++) {
            string ln = src.body[bi];
            if (!roomAt(src, bi)) continue;
            long tuLn = toTuLine(bi);
            if (!lineInstrs.TryGetValue(tuLn, out var lTus) || lTus.Count == 0) continue;

            bool isWantLea = near(bi, wantLeaB);
            bool isDisp = near(bi, dispB);
            bool isDiff = near(bi, diffB);
            if (!isWantLea && !isDisp && !isDiff) continue;

            var seenPair = new HashSet<(string, long)>();
            Tu atTu = lTus[0];
            bool isLoopHead = ln.StartsWith("while (") || ln.StartsWith("for (");
            if (isLoopHead) {
                while (!atTu.prev.no && atTu.prev.kind == 0x1a) atTu = atTu.prev;
            }
            long atP = atTu.p;

            foreach (var (vNm, cOff) in findPtrSums(ln)) {
                if (cOff < 4 || !seenPair.Add((vNm, cOff))) continue;
                if (setsLine(ln, vNm) || hasMidAssign.Contains(vNm)) continue;
                if (!symByName.TryGetValue(vNm, out var vSym) || vSym.size != 8) continue;

                long reachEnd = cppReach(src, bi, vNm);
                if (isLoopHead) {
                    // Never hoist a loop-variant pointer out in front of a while/for loop
                    bool loopVariant = false;
                    for (long rj = bi; rj < reachEnd; rj++)
                        if (anyAssign(src.body[rj], vNm)) { loopVariant = true; break; }
                    if (loopVariant) continue;
                }
                long stopLn = toTuLine(reachEnd);

                // Count exact uses (d == cOff) and >= uses (d >= cOff) across [bi .. reachEnd)
                var distinctGe = new SortedSet<long>();
                int exactOcc = 0, geOcc = 0;
                for (long rj = bi; rj < reachEnd; rj++) {
                    foreach (var (v2, d2) in findPtrSums(src.body[rj])) {
                        if (v2 != vNm) continue;
                        if (d2 == cOff) exactOcc++;
                        if (d2 >= cOff) { geOcc++; distinctGe.Add(d2); }
                    }
                }

                long symP = vSym.p, ptrType = vSym.type;
                bool hotVar = wantLeaVars.Contains(vNm);

                // (i) All offsets >= cOff in block (`name p+K@L`) when >= 2 uses
                if (geOcc >= 2) {
                    int s1 = ++seq;
                    int prio = isWantLea ? 6 : (isDisp || hotVar) ? 12 : 24;
                    addCand($"name {vNm}+{cOff}@{tuLn}", "addr_name[BuildAddr 10062950 / GoptOptimizeInstr 1005a7a0]", prio, cm => {
                        applyNamePtr(cm, atP, symP, ptrType, cOff, long.MaxValue / 2, tuLn, stopLn, false, s1);
                    });
                }

                // (ii) Exact offset cOff only (`name_exact p+K@L`) when exactOcc >= 2 and there are other offsets > cOff
                if (exactOcc >= 2 && distinctGe.Count > 1) {
                    int s2 = ++seq;
                    int prio = isWantLea ? 8 : isDisp ? 14 : 26;
                    addCand($"name_exact {vNm}+{cOff}@{tuLn}", "addr_exact[BuildAddr 10062950 / GoptCanCopyValue 1010f280]", prio, cm => {
                        applyNamePtr(cm, atP, symP, ptrType, cOff, 1, tuLn, stopLn, false, s2);
                    });
                }

                // (iii) Sub-object cluster window (`name_span p+K:W@L`) when offsets cluster within <= 64 B and larger outer offsets also exist
                if (distinctGe.Count >= 3) {
                    long maxNear = cOff;
                    int nearCount = 0;
                    foreach (long d in distinctGe) {
                        if (d - cOff <= 64) { maxNear = d; nearCount++; }
                    }
                    long maxAll = distinctGe.Max;
                    if (nearCount >= 2 && maxAll > maxNear + 16) {
                        long win = (maxNear - cOff) + 1;
                        int s3 = ++seq;
                        int prio = isWantLea ? 9 : isDisp ? 15 : 28;
                        addCand($"name_span {vNm}+{cOff}:{win}@{tuLn}", "addr_span[BuildAddr 10062950 / NColor 10066390]", prio, cm => {
                            applyNamePtr(cm, atP, symP, ptrType, cOff, win, tuLn, stopLn, false, s3);
                        });
                    }
                }

                // (iv) Single-use / wall-guarded naming (`name_wall p+K@L`) on hot wantLea hunks (e.g. __assume(1) keeps single-use `this` in a reg!)
                if (isWantLea && geOcc >= 1 && geOcc <= 2) {
                    int s4 = ++seq;
                    addCand($"name_wall {vNm}+{cOff}@{tuLn}", "addr_wall[GoptSingleUseCopyProp 1010c770 / BuildAddr 10062950]", 16, cm => {
                        applyNamePtr(cm, atP, symP, ptrType, cOff, long.MaxValue / 2, tuLn, stopLn, true, s4);
                    });
                }
            }

            // 1C. Stack-frame sub-object naming (`name_frame &vObj+K@L`)
            var seenFrame = new HashSet<(string, long)>();
            foreach (var (objNm, cOff) in findFrameSums(ln)) {
                if (cOff < 4 || !seenFrame.Add((objNm, cOff))) continue;
                if (!symByName.TryGetValue(objNm, out var objSym)) continue;
                long reachEnd = cppReach(src, bi, null);
                int fOcc = 0;
                for (long rj = bi; rj < reachEnd; rj++)
                    foreach (var (o2, d2) in findFrameSums(src.body[rj]))
                        if (o2 == objNm && d2 >= cOff) fOcc++;
                if (fOcc < 2) continue;
                long objP = objSym.p, stopLn = toTuLine(reachEnd);
                int s5 = ++seq;
                int prio = isWantLea ? 11 : isDisp ? 18 : 30;
                addCand($"name_frame &{objNm}+{cOff}@{tuLn}", "addr_frame[BuildAddr 10062950 / NColor 10066390]", prio, cm => {
                    applyNameFrame(cm, atP, objP, cOff, tuLn, stopLn, s5);
                });
            }
        }

        // 1D. Function-wide naming (`name_all p+K` / `name_all_span p+K:W`) for immutable pointers spanning branches/loops
        foreach (var (vNm, occs) in allVarOffs) {
            if (occs.Count < 2 || hasMidAssign.Contains(vNm)) continue;
            if (!symByName.TryGetValue(vNm, out var vSym) || vSym.size != 8) continue;

            bool isFormal = formals.Has(vNm) && cppDefs.GetValueOrDefault(vNm) == 0;
            bool isSingleDef = !formals.Has(vNm) && cppDefs.GetValueOrDefault(vNm) == 1 && uniqueDefBi.TryGetValue(vNm, out int dBi) && dBi >= 0;
            if (!isFormal && !isSingleDef) continue;

            // Find safe insertion point in C++ & IR (entry for formal, right after unique def for local)
            int insertBi = isFormal ? 0 : uniqueDefBi[vNm] + 1;
            if (insertBi >= src.body.Count || !roomAt(src, insertBi)) continue;
            // Ensure unique def is at top level (brace depth 0) so it dominates the whole function
            if (!isFormal && braceDepthAt(src, uniqueDefBi[vNm]) != 0) continue;

            Tu insertAnchor = pm.tu(0);
            if (isFormal) {
                insertAnchor = pm.list().FirstOrDefault(x => x.instr && x.line >= toTuLine(0)) ?? pm.tu(0);
            } else {
                long defLn = toTuLine(uniqueDefBi[vNm]);
                if (lineInstrs.TryGetValue(defLn, out var dTus) && dTus.Count > 0) {
                    var defT = dTus.LastOrDefault(t => writesBase(t, vSym.p));
                    if (defT is not null && !defT.next.no) insertAnchor = defT.next;
                }
            }
            if (insertAnchor.no) continue;

            // Group offsets by candidate base K (top 4 most frequent positive offsets >= 4)
            var distinctOffs = new SortedSet<long>(occs.Where(o => o.off >= 4).Select(o => o.off));
            var hotOffs = distinctOffs
                .Select(k => (k, exact: occs.Count(o => o.off == k), ge: occs.Count(o => o.off >= k),
                              inHot: occs.Any(o => o.off >= k && (near(o.bi, wantLeaB) || near(o.bi, dispB) || near(o.bi, diffB)))))
                .Where(x => x.ge >= 2 && x.inHot)
                .OrderByDescending(x => x.exact)
                .ThenByDescending(x => x.ge)
                .Take(4)
                .ToList();

            long anchorP = insertAnchor.p, symP = vSym.p, ptrType = vSym.type;
            long startLn = toTuLine(insertBi);
            bool hotVar = wantLeaVars.Contains(vNm) || diffVars.Contains(vNm);

            foreach (var (kOff, exactCnt, geCnt, _) in hotOffs) {
                // Only emit function-wide when uses actually span more than one block or >= 3 occurrences
                int minBi = occs.Where(o => o.off >= kOff).Min(o => o.bi);
                int maxBi = occs.Where(o => o.off >= kOff).Max(o => o.bi);
                if (minBi < insertBi) continue;
                bool multiBlock = maxBi >= cppReach(src, minBi, vNm);
                if (!multiBlock && geCnt < 3) continue;

                int sAll = ++seq;
                int prio = hotVar ? 10 : 20;
                addCand($"name_all {vNm}+{kOff}", "addr_all[BuildAddr 10062950 / NColor 10066390]", prio, cm => {
                    applyNamePtr(cm, anchorP, symP, ptrType, kOff, long.MaxValue / 2, startLn, long.MaxValue, false, sAll);
                });

                if (exactCnt >= 2 && distinctOffs.Count(d => d > kOff) > 0) {
                    int sEx = ++seq;
                    addCand($"name_all_span {vNm}+{kOff}:1", "addr_all_span[BuildAddr 10062950 / NColor 10066390]", prio + 3, cm => {
                        applyNamePtr(cm, anchorP, symP, ptrType, kOff, 1, startLn, long.MaxValue, false, sEx);
                    });
                }
            }
        }

        // =========================================================================
        // DIRECTION 2: Fold named `vX = (P)((s8)p + K)` back into uses (+ rebase!)
        // =========================================================================
        for (int bi = 0; bi < src.body.Count; bi++) {
            string ln = src.body[bi];
            var dm = NAMED_PTR_DEF_RX.Match(ln);
            if (!dm.Success) continue;

            string vX = dm.Groups["dst"].Value;
            string baseStr = dm.Groups["base"].Value;
            if (!long.TryParse(dm.Groups["off"].Value, out long kOff) || kOff == 0) continue;
            if (hasMidAssign.Contains(vX) || baseStr == vX) continue;
            if (!symByName.TryGetValue(vX, out var vSym) || vSym.cls != 4 || addrTaken.Contains(vSym.p) || vSym.size != 8) continue;

            long tuLn = toTuLine(bi);
            if (!lineInstrs.TryGetValue(tuLn, out var lTus) || lTus.Count == 0) continue;
            var defTu = lTus.LastOrDefault(t => writesBase(t, vSym.p));
            if (defTu is null) continue;

            bool isFrameBase = baseStr.StartsWith('&');
            bool isGlobalBase = baseStr.StartsWith("DAT_");
            if (isGlobalBase) continue; // globals handled by global_base; focus on pointer/frame sub-objects
            string baseVar = isFrameBase ? baseStr[1..] : baseStr;
            if (!symByName.TryGetValue(baseVar, out var bSym)) continue;
            if (!isFrameBase && (bSym.size != 8 || hasMidAssign.Contains(baseVar))) continue;

            // Verify defTu (or the 1-2 tuple chain on tuLn) actually computes ADD(baseVar, kOff)
            if (!extractPtrAddDef(lTus, defTu, vSym.p, bSym.p, isFrameBase, kOff, out var defChainPs)) continue;

            bool singleDefX = cppDefs.GetValueOrDefault(vX) == 1 && !formals.Has(vX);
            bool baseImmutable = isFrameBase || (formals.Has(baseVar) && cppDefs.GetValueOrDefault(baseVar) == 0) ||
                                 (!formals.Has(baseVar) && cppDefs.GetValueOrDefault(baseVar) == 1 && uniqueDefBi.GetValueOrDefault(baseVar, 999999) < bi);

            long reachEnd = (singleDefX && baseImmutable && braceDepthAt(src, bi) == 0)
                ? src.body.Count
                : cppReach(src, bi + 1, vX);
            // Verify baseVar is never reassigned inside [bi+1 .. reachEnd)
            bool baseMutated = false;
            int readCount = 0;
            bool anyReadHot = near(bi, dropLeaB) || near(bi, dispB) || near(bi, diffB) || dropLeaVars.Contains(vX) || diffVars.Contains(vX);
            var rxVX = new Regex($@"(?<![\w.&]){vX}\b(?!\.)");
            var readBlocks = new List<int>();
            for (int rj = bi + 1; rj < reachEnd; rj++) {
                string rl = src.body[rj];
                if (!isFrameBase && anyAssign(rl, baseVar)) { baseMutated = true; break; }
                if (setsLine(rl, vX)) { reachEnd = rj; break; }
                if (rxVX.IsMatch(rl)) {
                    readCount++;
                    if (near(rj, dropLeaB) || near(rj, dispB) || near(rj, diffB)) anyReadHot = true;
                    if (readBlocks.Count == 0 || rj >= cppReach(src, readBlocks[^1], vX)) readBlocks.Add(rj);
                }
            }
            if (baseMutated || readCount == 0 || !anyReadHot) continue;

            long stopLn = toTuLine(reachEnd);
            long vXP = vSym.p, bSymP = bSym.p, ptrType = vSym.type;
            bool isDropHot = near(bi, dropLeaB) || dropLeaVars.Contains(vX);

            // 2A. Full fold (`fold vX@L`) — removeIfDead: true matches step() 1:1 (deletes def iff no reads remain anywhere)
            int foldPrio = isDropHot ? 5 : (near(bi, dispB) ? 11 : 22);
            addCand($"fold {vX}@{tuLn}", "addr_fold[BuildAddr 10062950 / GoptCanCopyValue 1010f280]", foldPrio, cm => {
                applyFoldPtr(cm, defChainPs, vXP, bSymP, isFrameBase, kOff, ptrType, tuLn + 1, stopLn, true);
            });

            // 2B. Partial block fold (`fold_block vX@L@U`) when reads span >= 2 distinct blocks with >= 2 reads in target block
            if (readBlocks.Count >= 2) {
                foreach (int uBi in readBlocks.Take(3)) {
                    long uEndBi = cppReach(src, uBi, vX);
                    int blkReads = 0;
                    for (long k = uBi; k < uEndBi; k++) if (rxVX.IsMatch(src.body[k])) blkReads++;
                    if (blkReads < 2 || blkReads >= readCount) continue;
                    long uLn = toTuLine(uBi);
                    long uEnd = toTuLine(uEndBi);
                    addCand($"fold_block {vX}@{tuLn}@{uLn}", "addr_fold_part[BuildAddr 10062950 / GoptCanCopyValue 1010f280]", foldPrio + 6, cm => {
                        applyFoldPtr(cm, defChainPs, vXP, bSymP, isFrameBase, kOff, ptrType, uLn, uEnd, false);
                    });
                }
            }

            // 2C. Re-base (`rebase vX=base+K2@L`) when all reads of vX are offset derefs/sums and min offset != 0
            if (!isFrameBase && singleDefX && reachEnd == src.body.Count) {
                var useOffs = new SortedSet<long>();
                bool hasBareUse = false;
                for (int rj = bi + 1; rj < src.body.Count; rj++) {
                    string rl = src.body[rj];
                    if (!rxVX.IsMatch(rl)) continue;
                    string stripped = PTR_SUM_RX.Replace(rl, m => {
                        if (m.Groups["var"].Value == vX && long.TryParse(m.Groups["off"].Value, out long d)) {
                            useOffs.Add(d);
                            return "";
                        }
                        return m.Value;
                    });
                    if (rxVX.IsMatch(stripped)) hasBareUse = true;
                }
                if (!hasBareUse && useOffs.Count >= 2) {
                    long shift = useOffs.Min;
                    long newK = kOff + shift;
                    if (shift != 0 && newK > 0) {
                        addCand($"rebase {vX}={baseVar}+{newK}@{tuLn}", "addr_rebase[BuildAddr 10062950 / NColor 10066390]", foldPrio + 8, cm => {
                            applyRebasePtr(cm, defChainPs[^1], vXP, kOff, newK, tuLn + 1);
                        });
                    }
                }
            }
        }

        // Order by priority (highest-signal lea/disp hunks first)
        list.Sort((x, y) => {
            int pc = x.priority.CompareTo(y.priority);
            return pc != 0 ? pc : string.CompareOrdinal(x.name, y.name);
        });
        if (list.Count > 45) list = list.GetRange(0, 45);
        return list;
    }

    static int braceDepthAt(rcread.Src s, int targetBi) {
        int d = 0;
        for (int i = 0; i < targetBi && i < s.body.Count; i++) {
            string l = s.body[i];
            if (l.StartsWith('}') && l.EndsWith('{')) continue;
            if (rcread.opens(l) || l.StartsWith('{')) d++;
            else if (l.StartsWith('}')) d--;
        }
        return d;
    }

    /// <summary>Verify that tuples on tuLn compute `dstSym = ADD(baseSym, kOff)` (either directly or via a 1-hop cls==3 temp).</summary>
    static bool extractPtrAddDef(List<Tu> lineTus, Tu defTu, long dstP, long baseP, bool isFrame, long kOff, out long[] chainPs) {
        chainPs = [];
        // Case 1: defTu itself is `ADD(base, kOff)` writing dstP
        if (isAddBaseConst(defTu, baseP, isFrame, kOff)) {
            chainPs = [defTu.p];
            return true;
        }
        // Case 2: defTu is `COPY(t)` where `t = ADD(base, kOff)` on the same line
        if (defTu.op == 0x510 && defTu.src.kind is 1 or 2 && !defTu.src.sym.no && defTu.src.sym.@base.cls == 3) {
            long tmpP = defTu.src.sym.@base.p;
            var addT = lineTus.FirstOrDefault(u => u != defTu && writesBase(u, tmpP) && isAddBaseConst(u, baseP, isFrame, kOff));
            if (addT is not null) {
                chainPs = [addT.p, defTu.p];
                return true;
            }
        }
        return false;
    }

    static bool isAddBaseConst(Tu t, long baseP, bool isFrame, long kOff) {
        if (t.op != 0x52c || t.src.no || t.src.next.no || !t.src.next.next.no) return false;
        Tu s1 = t.src, s2 = t.src.next;
        if (s2.kind != 7 || s2.val != kOff) return false;
        if (isFrame) return s1.kind == 3 && !s1.sym.no && s1.sym.@base.p == baseP;
        return s1.kind is 1 or 2 && !s1.sym.no && s1.sym.@base.p == baseP;
    }

    // ---- IR mutation implementations (all run on isolated Mem clones at 0x100b31b0) ----

    /// <summary>Insert `vNew = ADD(p, cOff)` (plus optional `__assume(1)` wall) before `atP`, and rewrite
    /// `[p + d]` and `ADD(p, d)` for `cOff <= d < cOff + width` across `[startLn .. stopLn)`.</summary>
    void applyNamePtr(Mem cm, long atP, long symP, long ptrType, long cOff, long width, long startLn, long stopLn, bool wall, int cSeq) {
        var at = cm.tu(atP);
        var sS = cm.sy(symP);
        var fresh = makeFreshPtr(cm, ptrType, $"ap{cSeq}");
        long oldLine = cm.line; cm.line = startLn;
        var add = cm.ins(0x52c, ptrType, makeVarOp(cm, fresh, ptrType), at, makeVarOp(cm, sS, ptrType), cm.num(ptrType, cOff));
        add.line = startLn;
        if (wall) {
            long intT = cm.glob(0x103e7930);
            var inner = cm.make(0x19, 0x591, 0);
            var use = cm.make(0x14, 0x58e, intT);
            use.bd = 1;
            use.append(cm.num(intT, 1));
            inner.next = use; use.prev = inner;
            var assume = cm.make(0x14, 0x58d, 0);
            assume.bd = 1;
            cm.w32(assume.p + 0x3c, inner.p);
            assume.line = startLn;
            assume.after(add);
        }
        cm.line = oldLine;

        long hi = width >= long.MaxValue / 4 ? long.MaxValue : cOff + width;
        for (var t = at; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line >= stopLn) break;
            if (t.line > 0 && t.line < startLn) continue;

            // Rewrite memory/EA operands `[p + d]` (cOff <= d < hi)
            foreach (var o in t.srcs().Concat(t.dsts())) {
                if (o.kind is 5 or 6 && !o.@base.no && o.@base.kind is 1 or 2 && !o.@base.sym.no &&
                    o.@base.sym.@base.p == symP && o.disp >= cOff && o.disp < hi) {
                    o.@base.sym = cm.part(fresh, 0, o.@base.type, o.@base.size);
                    o.disp -= cOff;
                }
            }
            // Rewrite `ADD(p, d)` (cOff <= d < hi)
            if (t.op == 0x52c && !t.src.no && !t.src.next.no && t.src.next.next.no) {
                Tu s1 = t.src, s2 = t.src.next;
                if (s1.kind is 1 or 2 && !s1.sym.no && s1.sym.@base.p == symP && s2.kind == 7 && s2.val >= cOff && s2.val < hi) {
                    s1.sym = cm.part(fresh, 0, s1.type, s1.size);
                    if (s2.val == cOff) { t.op = 0x510; t.drop(s2); }
                    else s2.val -= cOff;
                }
            }
            if (writesBase(t, symP)) break;
        }
    }

    /// <summary>Insert `vNew = ADD(&vObj, cOff)` before `atP` and rewrite `ADD(&vObj, d)` (`d >= cOff`) on `[startLn .. stopLn)`.</summary>
    void applyNameFrame(Mem cm, long atP, long objP, long cOff, long startLn, long stopLn, int cSeq) {
        var at = cm.tu(atP);
        var objS = cm.sy(objP);
        long ptrType = cm.glob(0x103fa5ac);
        if (ptrType == 0) ptrType = 0x1008;
        var fresh = makeFreshPtr(cm, ptrType, $"af{cSeq}");
        var addrOp = cm.make(3, 0x4fc, ptrType);
        addrOp.sym = objS;
        cm.exposed(objS);

        long oldLine = cm.line; cm.line = startLn;
        var add = cm.ins(0x52c, ptrType, makeVarOp(cm, fresh, ptrType), at, addrOp, cm.num(ptrType, cOff));
        add.line = startLn;
        cm.line = oldLine;

        for (var t = at; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line >= stopLn) break;
            if (t.line > 0 && t.line < startLn) continue;

            if (t.op == 0x52c && !t.src.no && !t.src.next.no && t.src.next.next.no) {
                Tu s1 = t.src, s2 = t.src.next;
                if (s1.kind == 3 && !s1.sym.no && s1.sym.@base.p == objP && s2.kind == 7 && s2.val >= cOff) {
                    t.replace(s1, makeVarOp(cm, fresh, s1.type));
                    if (s2.val == cOff) { t.op = 0x510; t.drop(s2); }
                    else s2.val -= cOff;
                }
            }
        }
    }

    /// <summary>Fold `vX = ADD(base, kOff)` back into reads of `vX` on `[startLn .. stopLn)`, deleting dead def if `removeIfDead`.</summary>
    static void applyFoldPtr(
        Mem cm, long[] defChainPs, long vXP, long baseP, bool isFrame, long kOff, long ptrType,
        long startLn, long stopLn, bool removeIfDead) {
        var bS = cm.sy(baseP);
        var defSet = new HashSet<long>(defChainPs);
        var defTu = cm.tu(defChainPs[^1]);
        int replaced = 0;

        for (var t = defTu.next; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line >= stopLn) break;
            if (t.line > 0 && t.line < startLn) continue;

            if (readsBase(t, vXP)) {
                // 1. Memory/EA operands `[vX + d]` -> `[base + (kOff + d)]` (for pointer bases)
                if (!isFrame) {
                    foreach (var o in t.srcs().Concat(t.dsts())) {
                        if (o.kind is 5 or 6 && !o.@base.no && o.@base.kind is 1 or 2 && !o.@base.sym.no && o.@base.sym.@base.p == vXP) {
                            o.@base.sym = cm.part(bS, 0, o.@base.type, o.@base.size);
                            o.disp = unchecked(o.disp + kOff);
                            replaced++;
                        }
                    }
                }
                // 2. `ADD(vX, d)` -> `ADD(base, kOff + d)` (or `COPY(base)` if sum == 0)
                if (t.op == 0x52c && !t.src.no && !t.src.next.no && t.src.next.next.no) {
                    Tu s1 = t.src, s2 = t.src.next;
                    if (s1.kind is 1 or 2 && !s1.sym.no && s1.sym.@base.p == vXP && s2.kind == 7) {
                        long sum = unchecked(s2.val + kOff);
                        if (isFrame) {
                            var ao = cm.make(3, 0x4fc, s1.type);
                            ao.sym = bS;
                            t.replace(s1, ao);
                        } else {
                            s1.sym = cm.part(bS, 0, s1.type, s1.size);
                        }
                        if (sum == 0) { t.op = 0x510; t.drop(s2); }
                        else s2.val = sum;
                        replaced++;
                    }
                }
                // 3. Any remaining plain read of `vX` -> fresh single-use cls==3 temp `ADD(base, kOff)` right before `t`
                foreach (var a in t.srcs().ToList()) {
                    if (a.kind is not (1 or 2) || a.sym.no || a.sym.@base.p != vXP || (a.fl & 0x80) != 0) continue;
                    long oldLine = cm.line; cm.line = t.line;
                    Tu baseOp;
                    if (isFrame) {
                        baseOp = cm.make(3, 0x4fc, a.type);
                        baseOp.sym = bS;
                    } else {
                        baseOp = makeVarOp(cm, bS, a.type);
                    }
                    var tmpAdd = cm.tmp(0x52c, a.type, t, baseOp, cm.num(a.type, kOff));
                    tmpAdd.line = t.line;
                    cm.line = oldLine;
                    t.replace(a, cm.copy(tmpAdd.dst));
                    replaced++;
                }
            }

            if (writesBase(t, vXP)) break;
            if (!isFrame && writesBase(t, baseP)) break;
        }

        if (replaced == 0 || !removeIfDead) return;
        bool anyLeft = false;
        foreach (var t in cm.list()) {
            if (!t.instr || defSet.Contains(t.p)) continue;
            if (readsBase(t, vXP)) { anyLeft = true; break; }
        }
        if (!anyLeft) {
            for (int i = defChainPs.Length - 1; i >= 0; i--) cm.tu(defChainPs[i]).remove();
        }
    }

    /// <summary>Shift `vX = ADD(base, oldK)` to `newK` and adjust every `[vX + d]` / `ADD(vX, d)` by `+(oldK - newK)`.</summary>
    static void applyRebasePtr(Mem cm, long defP, long vXP, long oldK, long newK, long startLn) {
        var defTu = cm.tu(defP);
        // Update constant on defTu (or its 1-hop ADD producer)
        Tu addTu = defTu;
        if (defTu.op == 0x510 && !defTu.src.no && !defTu.src.sym.no && !defTu.src.sym.def.no) addTu = defTu.src.sym.def;
        if (addTu.op != 0x52c || addTu.src.next.no || addTu.src.next.kind != 7) return;
        addTu.src.next.val = newK;

        long delta = oldK - newK;
        for (var t = defTu.next; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.line > 0 && t.line < startLn) continue;
            if (readsBase(t, vXP)) {
                foreach (var o in t.srcs().Concat(t.dsts())) {
                    if (o.kind is 5 or 6 && !o.@base.no && o.@base.kind is 1 or 2 && !o.@base.sym.no && o.@base.sym.@base.p == vXP)
                        o.disp = unchecked(o.disp + delta);
                }
                if (t.op == 0x52c && !t.src.no && !t.src.next.no && t.src.next.next.no &&
                    t.src.kind is 1 or 2 && !t.src.sym.no && t.src.sym.@base.p == vXP && t.src.next.kind == 7) {
                    long nd = unchecked(t.src.next.val + delta);
                    if (nd == 0) { t.op = 0x510; t.drop(t.src.next); }
                    else t.src.next.val = nd;
                }
            }
            if (writesBase(t, vXP)) break;
        }
    }

    // ---- 1:1 C++ source rewrite helpers (single source of truth for scripts/addrwhy.cs and rc/ wiring) ----

    static int findBodyLine(rcread.Src s, long tuLine, Func<string, bool> match) {
        int guess = (int)(tuLine - 2 - s.decl.Count);
        for (int d = 0; d <= 4; d++) {
            foreach (int i in d == 0 ? new[] { guess } : new[] { guess - d, guess + d }) {
                if (i >= 0 && i < s.body.Count && match(s.body[i])) return i;
            }
        }
        return -1;
    }

    /// <summary>Apply an AddrWhy proposal spec directly to C++ source text, returning rewritten text (or null).</summary>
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

    /// <summary>Convert an AddrWhy proposal spec into a reusable rcread Alt function on Src.</summary>
    public static Alt? step(string spec, rcread.Src s) {
        var parts = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) return null;
        string kind = parts[0], arg = parts[1];

        // 1. Block-scoped naming: `name p+K@L`, `name_exact p+K@L`, `name_wall p+K@L`, `name_span p+K:W@L`
        if (kind is "name" or "name_exact" or "name_wall" or "name_span") {
            var at = arg.Split('@');
            if (at.Length != 2 || !long.TryParse(at[1], out long tuLn)) return null;
            string lhs = at[0];
            long width = kind == "name_exact" ? 1 : long.MaxValue / 2;
            if (kind == "name_span") {
                var cw = lhs.Split(':');
                if (cw.Length != 2 || !long.TryParse(cw[1], out width)) return null;
                lhs = cw[0];
            }
            int plus = lhs.IndexOf('+');
            if (plus <= 0 || !long.TryParse(lhs[(plus + 1)..], out long cOff)) return null;
            string vNm = lhs[..plus];
            bool wall = kind == "name_wall";
            return src => {
                int idx = findBodyLine(src, tuLn, ln => findPtrSums(ln).Any(p => p.varName == vNm && p.off == cOff));
                if (idx < 0 || !roomAt(src, idx)) return null;
                long end = cppReach(src, idx, vNm);
                var o = src.copy();
                string nv = o.@new();
                int hits = 0;
                for (long k = idx; k < end; k++)
                    o.body[k] = replacePtrSums(o.body[k], vNm, cOff, width, nv, ref hits);
                if (hits == 0 || (hits == 1 && !wall)) return null;
                o.body.Insert(idx, $"{nv} = (P)((s8){vNm} + {cOff}i64);");
                if (wall) o.body.Insert(idx + 1, "__assume(1);");
                o.decl.Add($"    P {nv};");
                return o;
            };
        }

        // 2. Stack-frame sub-object naming: `name_frame &vObj+K@L`
        if (kind == "name_frame") {
            var at = arg.Split('@');
            if (at.Length != 2 || !long.TryParse(at[1], out long tuLn)) return null;
            string lhs = at[0];
            if (!lhs.StartsWith('&')) return null;
            lhs = lhs[1..];
            int plus = lhs.IndexOf('+');
            if (plus <= 0 || !long.TryParse(lhs[(plus + 1)..], out long cOff)) return null;
            string objNm = lhs[..plus];
            return src => {
                int idx = findBodyLine(src, tuLn, ln => findFrameSums(ln).Any(p => p.varName == objNm && p.off == cOff));
                if (idx < 0 || !roomAt(src, idx)) return null;
                long end = cppReach(src, idx, null);
                var o = src.copy();
                string nv = o.@new();
                int hits = 0;
                for (long k = idx; k < end; k++)
                    o.body[k] = replaceFrameSums(o.body[k], objNm, cOff, long.MaxValue / 2, nv, ref hits);
                if (hits < 2) return null;
                o.body.Insert(idx, $"{nv} = (P)((s8)&{objNm} + {cOff}i64);");
                o.decl.Add($"    P {nv};");
                return o;
            };
        }

        // 3. Function-wide naming: `name_all p+K` / `name_all_span p+K:W`
        if (kind is "name_all" or "name_all_span") {
            string lhs = arg;
            long width = long.MaxValue / 2;
            if (kind == "name_all_span") {
                var cw = lhs.Split(':');
                if (cw.Length != 2 || !long.TryParse(cw[1], out width)) return null;
                lhs = cw[0];
            }
            int plus = lhs.IndexOf('+');
            if (plus <= 0 || !long.TryParse(lhs[(plus + 1)..], out long cOff)) return null;
            string vNm = lhs[..plus];
            return src => {
                var formals = src.formals();
                int defs = src.body.Count(l => setsLine(l, vNm));
                int insertAt;
                if (formals.Has(vNm) && defs == 0) insertAt = 0;
                else if (!formals.Has(vNm) && defs == 1) {
                    int dBi = Enumerable.Range(0, src.body.Count).First(i => setsLine(src.body[i], vNm));
                    if (braceDepthAt(src, dBi) != 0) return null;
                    insertAt = dBi + 1;
                } else return null;
                if (insertAt >= src.body.Count || !roomAt(src, insertAt)) return null;
                var o = src.copy();
                string nv = o.@new();
                int hits = 0;
                for (int k = insertAt; k < o.body.Count; k++)
                    o.body[k] = replacePtrSums(o.body[k], vNm, cOff, width, nv, ref hits);
                if (hits < 2) return null;
                o.body.Insert(insertAt, $"{nv} = (P)((s8){vNm} + {cOff}i64);");
                o.decl.Add($"    P {nv};");
                return o;
            };
        }

        // 4. Fold named pointer variable back: `fold vX@L` / `fold_block vX@L@U`
        if (kind is "fold" or "fold_block") {
            var at = arg.Split('@');
            if ((kind == "fold" && at.Length != 2) || (kind == "fold_block" && at.Length != 3)) return null;
            string vX = at[0];
            if (!long.TryParse(at[1], out long defTuLn)) return null;
            long useTuLn = kind == "fold_block" && long.TryParse(at[2], out long u) ? u : -1;
            return src => {
                int defBi = findBodyLine(src, defTuLn, ln => NAMED_PTR_DEF_RX.Match(ln) is { Success: true } m && m.Groups["dst"].Value == vX);
                if (defBi < 0) return null;
                var dm = NAMED_PTR_DEF_RX.Match(src.body[defBi]);
                string baseStr = dm.Groups["base"].Value;
                if (!long.TryParse(dm.Groups["off"].Value, out long kOff)) return null;
                bool isFrame = baseStr.StartsWith('&');
                string baseVar = isFrame ? baseStr[1..] : baseStr;
                bool singleDef = src.body.Count(l => setsLine(l, vX)) == 1 && !src.formals().Has(vX);
                bool baseImmutable = isFrame || (src.formals().Has(baseVar) && src.body.Count(l => setsLine(l, baseVar)) == 0) ||
                                     (!src.formals().Has(baseVar) && src.body.Count(l => setsLine(l, baseVar)) == 1);

                long startBi, endBi;
                if (kind == "fold_block") {
                    var rxV = new Regex($@"(?<![\w.&]){vX}\b(?!\.)");
                    int uBi = findBodyLine(src, useTuLn, ln => rxV.IsMatch(ln));
                    if (uBi < 0 || uBi <= defBi) return null;
                    startBi = uBi;
                    endBi = cppReach(src, uBi, vX);
                } else {
                    startBi = defBi + 1;
                    endBi = (singleDef && baseImmutable && braceDepthAt(src, defBi) == 0) ? src.body.Count : cppReach(src, defBi + 1, vX);
                }

                var o = src.copy();
                var rxVX = new Regex($@"(?<![\w.&]){vX}\b(?!\.)");
                string? tyX = o.type(vX).Item1 ?? "P";
                string replBare = $"(({tyX})((s8){baseStr} + {kOff}i64))";
                int hits = 0;
                for (long k = startBi; k < endBi; k++) {
                    string rl = o.body[k];
                    if (setsLine(rl, vX)) break;
                    if (!isFrame && anyAssign(rl, baseVar)) return null;
                    if (!rxVX.IsMatch(rl)) continue;
                    // First fold `(s8)vX + d` -> `(s8)base + (kOff + d)` cleanly
                    string w = PTR_SUM_RX.Replace(rl, m => {
                        if (m.Groups["var"].Value != vX || !long.TryParse(m.Groups["off"].Value, out long d)) return m.Value;
                        hits++;
                        long sum = kOff + d;
                        string ty = m.Groups["ty"].Value, suf = m.Groups["suf"].Value;
                        string core = sum == 0 ? $"({ty}){baseStr}" : $"({ty}){baseStr} + {sum}{suf}";
                        bool ho = m.Groups["open"].Success, hc = m.Groups["close"].Success;
                        if (ho && hc) return $"({core})";
                        if (ho && !hc) return $"(({core})";
                        if (!ho && hc) return $"({core}))";
                        return $"({core})";
                    });
                    // Then replace remaining plain reads of vX
                    string w2 = rxVX.Replace(w, _ => { hits++; return replBare; });
                    o.body[k] = w2;
                }
                if (hits == 0) return null;
                // Remove dead def & declaration if vX is no longer referenced
                bool anyLeft = false;
                for (int k = 0; k < o.body.Count; k++) {
                    if (k != defBi && rxVX.IsMatch(o.body[k])) { anyLeft = true; break; }
                }
                if (!anyLeft) {
                    o.body.RemoveAt(defBi);
                    var declRx = new Regex($@"\b{vX};$");
                    o.decl = new Lst<string>(o.decl.Where(d => !declRx.IsMatch(d)));
                }
                return o;
            };
        }

        // 5. Re-base existing `vX = (P)((s8)p + K1)` to `K2`: `rebase vX=p+K2@L`
        if (kind == "rebase") {
            var at = arg.Split('@');
            if (at.Length != 2 || !long.TryParse(at[1], out long defTuLn)) return null;
            var eq = at[0].Split('=');
            if (eq.Length != 2) return null;
            string vX = eq[0];
            int plus = eq[1].IndexOf('+');
            if (plus <= 0 || !long.TryParse(eq[1][(plus + 1)..], out long newK)) return null;
            string baseVar = eq[1][..plus];
            return src => {
                int defBi = findBodyLine(src, defTuLn, ln => NAMED_PTR_DEF_RX.Match(ln) is { Success: true } m && m.Groups["dst"].Value == vX);
                if (defBi < 0) return null;
                var dm = NAMED_PTR_DEF_RX.Match(src.body[defBi]);
                if (dm.Groups["base"].Value != baseVar || !long.TryParse(dm.Groups["off"].Value, out long oldK)) return null;
                long delta = oldK - newK;
                var o = src.copy();
                o.body[defBi] = $"{vX} = (P)((s8){baseVar} + {newK}i64);";
                int hits = 0;
                for (int k = defBi + 1; k < o.body.Count; k++) {
                    if (setsLine(o.body[k], vX)) break;
                    o.body[k] = PTR_SUM_RX.Replace(o.body[k], m => {
                        if (m.Groups["var"].Value != vX || !long.TryParse(m.Groups["off"].Value, out long d)) return m.Value;
                        hits++;
                        long nd = d + delta;
                        string ty = m.Groups["ty"].Value, suf = m.Groups["suf"].Value;
                        string core = nd == 0 ? $"({ty}){vX}" : $"({ty}){vX} + {nd}{suf}";
                        bool ho = m.Groups["open"].Success, hc = m.Groups["close"].Success;
                        if (ho && hc) return $"({core})";
                        if (ho && !hc) return $"(({core})";
                        if (!ho && hc) return $"({core}))";
                        return $"({core})";
                    });
                }
                return hits > 0 ? o : null;
            };
        }

        return null;
    }
}
