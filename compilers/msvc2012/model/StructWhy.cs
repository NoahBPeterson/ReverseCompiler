using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace model;

/// <summary>The optimizer and stack packer asked backwards for structs, whole-object copies, and alias sets.
///
/// Given: Mem in front of FrontHalf/GlobalOptimize (FgSimpleFoldCmps 0x100b31b0), our candidate C++ text,
/// and the target machine instructions. Replays compiler-grounded struct/alias IR mutations through the
/// proven forward model and returns ranked (proposalSpec, rowGain, gate) tuples:
///
///   - struct_group  [StackPack::colorElemental 10052ec0 / ComputeReachesAndAliases 101ca080 / ComputeLocalLiveness 100d4540]
///       : group adjacent frame variables vA+vB[+...] into one struct symbol with offsets (propagating escape/alias/liveness)
///   - struct_split  [StackPack::colorElemental 10052ec0 / ComputeLocalLiveness 100d4540]
///       : split a non-escaped multi-member local struct U_v into separate loose scalar locals
///   - struct_wrap   [NColPrioritizeCandidates 10184d70 / ComputeReachesAndAliases 101ca080]
///       : wrap a scalar local into a 1-member `struct { T o; } v;` (or unwrap back to a plain scalar)
///   - whole_copy    [LoMBAssign 10045f80]
///       : fold contiguous member loads &amp; stores into one 0x525 whole-object copy kept through GlobalOptimize
///   - cut_copy      [LoMBAssign 10045f80]
///       : split a 0x525 whole-object copy into memberwise moves before GlobalOptimize
///   - built_obj     [LoMBAssign 10045f80]
///       : build contiguous stores into a local struct and copy it whole via 0x525
///   - alias_restrict[ComputeSymPointsAtSets 100708f0 / ComputeReachesAndAliases 101ca080]
///       : toggle `__restrict` (P &lt;-&gt; PR) on pointer params/locals, or return-by-value hidden pointer
/// </summary>
public sealed class StructWhy {
    public const long at = BytesFromFront.at; // 0x100b31b0: behind inliner, before FrontHalf + GlobalOptimize

    public sealed record Detail(
        string name, string gate, int baseRows, int newRows, int baseSkel, int newSkel,
        long ms, bool changed);

    static readonly Regex VAR_NAME = new(@"^[av]\d+$", RegexOptions.Compiled);
    static readonly Regex FRAME_LINE = new(@"^// frame (.*)$", RegexOptions.Compiled);
    static readonly Regex STRUCT_WRAP = new(@"^struct (?:\w+ )?\{ (\w+) o; \} (v\d+);$", RegexOptions.Compiled);
    static readonly Regex STRUCT_UV_DECL = new(@"^(?:__declspec\(align\(\d+\)\) )*(U_v\d+) (v\d+);$", RegexOptions.Compiled);

    readonly Mem m;
    readonly Func<Mem>? freshMem;
    readonly string text;
    readonly Lst<rccmp.GI> want;
    readonly long va;

    public int baselineRows, baselineSkel, bestRows, bestSkel;
    public int alignedInstrs, totalInstrs;
    public int candidates, optReplayed, backReplayed, optChanged, changed, failed;
    public long baselineMs, totalMs;
    public string error = "";
    public List<(string name, int gain, string gate)> proposals = [];
    public List<Detail> details = [];

    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    public StructWhy(Mem m, string text, Lst<rccmp.GI> target, Func<Mem>? freshMem = null) {
        this.m = m;
        this.freshMem = freshMem;
        this.text = text;
        this.want = new Lst<rccmp.GI>(target.Where(g => !filler(g)));
        this.va = this.want.Count > 0 ? this.want[0].addr : 0x140000000;
    }

    /// <summary>Primary API: returns ranked (proposalSpec, row gain, gate) proposals.</summary>
    public static List<(string name, int gain, string gate)> ask(
        Mem m, string text, Lst<rccmp.GI> target,
        double budgetSec = 10.0, Func<Mem>? freshMem = null) {
        var w = new StructWhy(m, text, target, freshMem);
        w.run(budgetSec);
        return w.proposals;
    }

    // ---- Isolated Mem snapshotting & cloning (zero ReadProcessMemory after baseline)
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
                foreach (var d in x.dsts()) { mix(d.kind); mix(d.op); mix(d.type); if (d.kind is 1 or 2 or 3 && !d.sym.no) { mix(d.sym.id); mix(d.sym.off); } else if (d.kind is 5 or 6) mix(d.disp); }
                foreach (var s in x.srcs()) { mix(s.kind); mix(s.op); mix(s.type); if (s.kind is 1 or 2 or 3 && !s.sym.no) { mix(s.sym.id); mix(s.sym.off); } else if (s.kind == 7) mix(s.val); else if (s.kind is 5 or 6) mix(s.disp); }
            }
            // Include base symbol classes/sizes/flags so StackPack / NColor priority changes are never falsely skipped
            foreach (var v in mm.symbols()) {
                if (v.cls is not (4 or 5) || v.@base != v) continue;
                mix(v.id); mix(v.type); mix(v.size); mix(v.b9); mix(v.bb);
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

    static Sy makeNamedLocal(Mem mm, long kind, long type, long size, long alignLogPlus1, string label) {
        long fe = Moves.name(mm, kind, size, must: alignLogPlus1);
        long np = mm.alloc(label.Length + 1);
        for (int i = 0; i < label.Length; i++) mm.w8(np + i, label[i]);
        mm.w32(fe + 4, np);
        var v = new Interference(mm).variable(fe);
        v.type = type;
        v.size = size;
        if (alignLogPlus1 > 0) v.align = alignLogPlus1;
        long node = mm.alloc(8);
        mm.w32(node, mm.T(0x108c0));
        mm.w32(node + 4, fe);
        mm.w32(mm.tls + 0x108c0, node);
        return v;
    }

    static long alignCodeOf(long bytes) => bytes switch { >= 16 => 5, 8 => 4, 4 => 3, 2 => 2, _ => 1 };

    static bool isScalarType(long type) {
        long k = (type >> 12) & 0x1f;
        long sz = type & 0xfff;
        return (k is >= 1 and <= 5 && sz is 1 or 2 or 4 or 8) || (k is >= 0xc and <= 0xe && sz == 16);
    }

    sealed record Cand(string name, string gate, int priority, Action<Mem> apply);

    public void run(double budgetSec = 10.0) {
        var totalSw = Stopwatch.StartNew();
        proposals = [];
        details = [];

        // 1. Baseline snapshot + exact byte-offset -> Tu map
        var preSnap = snapshot(m);
        var sw = Stopwatch.StartNew();
        var bm = cloneFrom(preSnap);
        List<int>? baseBytes;
        Dictionary<int, Tu> offToTu;
        ulong baseOptHash;
        try {
            FrontHalf.run(bm);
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

        // 2. Locate diff lines, diff variables, and stack-frame / memory-hunk signals
        var ops = rccmp.align(want, baseGIs);
        var diffLines = new HashSet<long>();
        var diffVars = new HashSet<string>();
        var frameDiffVars = new HashSet<string>();
        bool hasRspDiff = false;

        void noteInstr(int j, bool rspHunk) {
            if (j < 0 || j >= giToTu.Length) return;
            var tu = giToTu[j];
            if (tu is null) return;
            if (tu.line > 0) diffLines.Add(tu.line);
            foreach (var o in tu.dsts().Concat(tu.srcs())) {
                if (o.kind is 1 or 2 or 3 && !o.sym.no && symName(bm, o.sym) is { Length: > 0 } nm && VAR_NAME.IsMatch(nm)) {
                    diffVars.Add(nm);
                    if (rspHunk) frameDiffVars.Add(nm);
                } else if (o.kind is 5 or 6 && !o.msym.no && symName(bm, o.msym) is { Length: > 0 } mnm && VAR_NAME.IsMatch(mnm)) {
                    diffVars.Add(mnm);
                    if (rspHunk) frameDiffVars.Add(mnm);
                }
            }
        }

        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag == "equal") continue;
            bool rsp = false;
            for (int i = (int)i1; i < i2; i++) if (want[i].ops.Contains("[rsp") || want[i].ops.Contains("[rbp")) rsp = true;
            for (int j = (int)j1; j < j2; j++) if (baseGIs[j].ops.Contains("[rsp") || baseGIs[j].ops.Contains("[rbp")) rsp = true;
            if (rsp) hasRspDiff = true;
            for (int j = Math.Max(0, (int)j1 - 1); j < Math.Min(baseGIs.Count, (int)j2 + 1); j++)
                noteInstr(j, rsp);
        }

        // 3. Build targeted struct / whole-copy / alias candidates
        var cands = buildCandidates(preSnap, diffLines, diffVars, frameDiffVars, hasRspDiff);
        candidates = cands.Count;
        if (Environment.GetEnvironmentVariable("SW_DBG") == "1") {
            Console.Error.WriteLine($"[SW_DBG] rspDiff={hasRspDiff} diffV=[{string.Join(",", diffVars)}] frameV=[{string.Join(",", frameDiffVars)}] cands={cands.Count}");
            foreach (var c in cands) Console.Error.WriteLine($"  cand p={c.priority} {c.name} [{c.gate}]");
        }

        // 4. Replay each candidate through the proven forward model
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
                FrontHalf.run(cm);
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
            if (Environment.GetEnvironmentVariable("SW_DBG") == "1")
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
        HashSet<long> diffLines, HashSet<string> diffVars, HashSet<string> frameDiffVars, bool hasRspDiff) {

        var pm = cloneFrom(preSnap);
        rcread.Src? src = null;
        try { src = new rcread.Src(text); } catch { }
        if (src is null) return [];

        long lineBase = 2 + src.decl.Count;
        long toTuLine(long bodyIdx) => bodyIdx + lineBase;
        long toBodyIdx(long tuLn) => tuLn - lineBase;

        // Index symbols, addr-taken, whole-copy (0x525), and per-line IR tuples
        var symByName = new Dictionary<string, Sy>();
        var addrTaken = new HashSet<long>();
        var wholeCopied = new HashSet<long>();
        var lineInstrs = new Dictionary<long, List<Tu>>();
        var partUsage = new Dictionary<long, Dictionary<long, (long type, long size)>>(); // base.p -> off -> (type, size)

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
            bool isMb = t.op is 0x525 or 0x527 or 0x524;
            foreach (var o in t.dsts().Concat(t.srcs())) {
                if (o.kind == 3 && !o.sym.no) addrTaken.Add(o.sym.@base.p);
                else if (o.kind is 1 or 2 && !o.sym.no) {
                    var b = o.sym.@base;
                    if (isMb) wholeCopied.Add(b.p);
                    if (b.cls == 4) {
                        if (!partUsage.TryGetValue(b.p, out var d)) partUsage[b.p] = d = [];
                        long off = o.sym.off - b.off;
                        if (!d.ContainsKey(off)) d[off] = (o.type, o.size);
                    }
                }
            }
        }

        var diffBody = new HashSet<long>(diffLines.Select(toBodyIdx).Where(i => i >= 0 && i < src.body.Count));
        bool nearDiff(long bi) => diffBody.Contains(bi) || diffBody.Contains(bi - 1) || diffBody.Contains(bi + 1);

        var list = new List<Cand>();
        int seq = 0;

        // ==== Family 1: struct_group (adjacent // frame locals grouped into one struct symbol) ====
        var frameLocals = new List<(long off, long sz, string name, Sy sym)>();
        foreach (string hl in src.head) {
            var fm = FRAME_LINE.Match(hl);
            if (!fm.Success) continue;
            foreach (string tok in fm.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
                var p = tok.Split(':');
                if (p.Length != 3 || !long.TryParse(p[1], out long foff) || !long.TryParse(p[2], out long fsz)) continue;
                string vn = p[0];
                if (symByName.TryGetValue(vn, out var vs) && vs.cls == 4 && fsz > 0)
                    frameLocals.Add((foff, fsz, vn, vs));
            }
        }
        frameLocals.Sort((a, b) => a.off.CompareTo(b.off));
        var groupedSpecs = new HashSet<string>();

        // Helper to emit a group candidate for a sorted non-overlapping list of locals
        void addGroup(List<(long off, long sz, string name, Sy sym)> grp, int prio) {
            if (grp.Count < 2) return;
            long baseOff = grp[0].off;
            long totalSize = grp.Max(g => g.off + g.sz) - baseOff;
            if (totalSize is <= 0 or > 256) return;
            // Verify non-overlapping offsets and every local has a simple decl in src.decl (not volatile/array/unparseable)
            for (int k = 0; k + 1 < grp.Count; k++)
                if (grp[k].off + grp[k].sz > grp[k + 1].off) return;
            foreach (var g in grp) {
                string? decl = src.decl.FirstOrDefault(d => Regex.IsMatch(d, $@"\b{g.name}(\[\d+\])?;$"));
                if (decl is null || decl.Contains("volatile")) return;
            }
            string spec = "group " + string.Join("+", grp.Select(g => $"{g.name}:{g.off - baseOff}"));
            if (!groupedSpecs.Add(spec)) return;
            var items = grp.Select(g => (symP: g.sym.p, relOff: g.off - baseOff, sz: g.sz)).ToArray();
            long maxAlign = grp.Max(g => g.sym.align);
            int id = ++seq;
            list.Add(new(spec, "struct_group[StackPack::colorElemental 10052ec0 / ComputeReachesAndAliases 101ca080]", prio, cm => {
                applyGroup(cm, items, totalSize, maxAlign, id);
            }));
        }

        for (int i = 0; i < frameLocals.Count; i++) {
            // Contiguous run starting at i (gaps <= 8 bytes for alignment padding)
            var run = new List<(long off, long sz, string name, Sy sym)> { frameLocals[i] };
            for (int j = i + 1; j < frameLocals.Count && run.Count < 6; j++) {
                long prevEnd = run[^1].off + run[^1].sz;
                long gap = frameLocals[j].off - prevEnd;
                if (gap < 0 || gap > 8) break;
                run.Add(frameLocals[j]);
                bool hot = run.Any(g => frameDiffVars.Contains(g.name) || diffVars.Contains(g.name));
                int prio = hot ? (run.Count == 2 ? 10 : 14) : (hasRspDiff ? 22 : 34);
                addGroup(new List<(long, long, string, Sy)>(run), prio);
            }
        }

        // ==== Family 2: struct_split (ungroup a non-escaped multi-member local struct U_v into loose scalars) ====
        foreach (string dl in src.decl) {
            var um = STRUCT_UV_DECL.Match(dl.Strip());
            if (!um.Success) continue;
            string vn = um.Groups[2].Value;
            if (!symByName.TryGetValue(vn, out var vs) || vs.cls != 4) continue;
            if (addrTaken.Contains(vs.p) || wholeCopied.Contains(vs.p)) continue;
            if (src.body.Any(l => Regex.IsMatch(l, $@"&{vn}\b"))) continue;
            if (!partUsage.TryGetValue(vs.p, out var parts) || parts.Count < 2) continue;
            // Ensure all parts are non-overlapping scalars
            var ordered = parts.OrderBy(kv => kv.Key).ToList();
            bool okSplit = true;
            for (int k = 0; k < ordered.Count; k++) {
                if (!isScalarType(ordered[k].Value.type)) { okSplit = false; break; }
                if (k + 1 < ordered.Count && ordered[k].Key + ordered[k].Value.size > ordered[k + 1].Key) { okSplit = false; break; }
            }
            if (!okSplit) continue;
            // Ensure C++ only accesses vn.oN (never vn.m... or bare vn)
            if (src.body.Any(l => Regex.IsMatch(l, $@"(?<![\w.]){vn}\b(?!\.o\d+\b)"))) continue;
            long symP = vs.p;
            var fields = ordered.Select(kv => (off: kv.Key, type: kv.Value.type, size: kv.Value.size)).ToArray();
            int id = ++seq;
            int prio = diffVars.Contains(vn) || frameDiffVars.Contains(vn) ? 16 : 42;
            list.Add(new($"ungroup {vn}", "struct_split[StackPack::colorElemental 10052ec0 / ComputeLocalLiveness 100d4540]", prio, cm => {
                applyUngroup(cm, symP, fields, id);
            }));
        }

        // ==== Family 3: struct_wrap (wrap scalar local into `struct { T o; } v;` or unwrap back to scalar) ====
        foreach (string dl in src.decl) {
            string d = dl.Strip();
            // 3a: unwrap existing `struct { T o; } v;`
            var wm = STRUCT_WRAP.Match(d);
            if (wm.Success) {
                string ty = wm.Groups[1].Value, vn = wm.Groups[2].Value;
                if (symByName.TryGetValue(vn, out var vs) && vs.cls == 4 && !wholeCopied.Contains(vs.p) &&
                    partUsage.TryGetValue(vs.p, out var pu) && pu.Count == 1 && pu.ContainsKey(0) && isScalarType(pu[0].type)) {
                    bool hot = diffVars.Contains(vn) || frameDiffVars.Contains(vn);
                    if (hot || hasRspDiff) {
                        long symP = vs.p, sType = pu[0].type, sSize = pu[0].size;
                        int id = ++seq;
                        list.Add(new($"unwrap {vn}", "struct_wrap[NColPrioritizeCandidates 10184d70 / ComputeReachesAndAliases 101ca080]", hot ? 18 : 38, cm => {
                            applyRetypeLocal(cm, symP, Moves.kind(sType), sType, sSize, id, "uw");
                        }));
                    }
                }
                continue;
            }
            // 3b: wrap plain scalar local `T v;` into `struct { T o; } v;` (especially addr-taken or diffVars!)
            var sm = Regex.Match(d, @"^(s1|u1|s2|u2|s4|u4|s8|u8|P|f4|f8) (v\d+);$");
            if (sm.Success) {
                string ty = sm.Groups[1].Value, vn = sm.Groups[2].Value;
                if (symByName.TryGetValue(vn, out var vs) && vs.cls == 4 && isScalarType(vs.type) && !wholeCopied.Contains(vs.p)) {
                    bool isTaken = addrTaken.Contains(vs.p);
                    bool hot = diffVars.Contains(vn) || frameDiffVars.Contains(vn);
                    if (hot || isTaken) {
                        long symP = vs.p, sz = vs.size;
                        int id = ++seq;
                        int prio = (hot && isTaken) ? 12 : hot ? 24 : 36;
                        list.Add(new($"wrap {vn}", "struct_wrap[NColPrioritizeCandidates 10184d70 / ComputeReachesAndAliases 101ca080]", prio, cm => {
                            applyRetypeLocal(cm, symP, 6, 0x6000 | sz, sz, id, "wr");
                        }));
                    }
                }
            }
        }

        // ==== Family 4: whole_copy (`LoMBAssign 10045f80`: memberwise loads & stores -> ONE 0x525 copy) ====
        try {
            var groups = rcwhole.groups(src);
            int gIdx = 0;
            foreach (var (pieces, memType) in groups) {
                gIdx++;
                if (pieces.Count < 2 || !pieces.Any(p => p.x != "")) continue;
                // Skip if any piece is a store of a plain value (x == "") for clean 1:1 IR mapping
                if (pieces.Any(p => p.x == "")) continue;
                long totalBytes = pieces.Sum(p => p.w);
                if (totalBytes is < 8 or > 128) continue;
                var lineIdxs = new HashSet<long>(pieces.Select(p => p.i).Concat(pieces.Select(p => p.j)));
                long lo = lineIdxs.Min(), hi = lineIdxs.Max();
                bool hot = lineIdxs.Any(nearDiff);
                long wAlign = memType switch { "char" => 1, "s4" => 4, "s8" => 8, "__m128" => 16, _ => 1 };
                // Check clash via rcwhole.one precondition (fast check: verify rcwhole.one returns non-null)
                var key = rcwhole.key(pieces);
                bool okLate = rcwhole.one(key, "late")(src) is not null;
                bool okEarly = !okLate && rcwhole.one(key, "early")(src) is not null;
                if (!okLate && !okEarly) continue;
                string how = okLate ? "late" : "early";

                // Locate corresponding IR tuples for lowest-offset load and store
                var p0 = pieces[0]; // sorted by offset in rcwhole.groups
                long loTuLn = toTuLine(lo), hiTuLn = toTuLine(hi);
                long p0LoadLn = toTuLine(p0.i), p0StoreLn = toTuLine(p0.j);
                if (!lineInstrs.TryGetValue(p0LoadLn, out var l0Tus) || !lineInstrs.TryGetValue(p0StoreLn, out var s0Tus)) continue;
                var loadTu0 = l0Tus.FirstOrDefault(t => t.op is 0x510 or 0x512 && t.srcs().Any(o => o.kind == 6 || (o.kind == 2 && !o.sym.no && o.sym.cls == 4)));
                var storeTu0 = s0Tus.LastOrDefault(t => t.op is 0x510 or 0x525 && t.dsts().Any(o => o.kind == 6 || (o.kind == 2 && !o.sym.no && o.sym.cls == 4)));
                if (loadTu0 is null || storeTu0 is null) continue;

                long[] rmLines = lineIdxs.Select(toTuLine).ToArray();
                long srcTuP = loadTu0.p, dstTuP = storeTu0.p;
                long placeLn = how == "late" ? hiTuLn : loTuLn;
                long alignCode = alignCodeOf(wAlign);
                int prio = hot ? 11 : 28;
                list.Add(new($"whole_{how} {gIdx - 1}@{placeLn}", "whole_copy[LoMBAssign 10045f80]", prio, cm => {
                    applyWholeCopy(cm, srcTuP, dstTuP, rmLines, placeLn, totalBytes, alignCode);
                }));
            }
        } catch { }

        // ==== Family 5: cut_copy (`LoMBAssign 10045f80`: ONE 0x525 copy -> memberwise copies before GlobalOptimize) ====
        for (int bi = 0; bi < src.body.Count; bi++) {
            string ln = src.body[bi];
            var cmatch = rcagg.CLINE.match(ln);
            if (cmatch is null) continue;
            long tuLn = toTuLine(bi);
            if (!lineInstrs.TryGetValue(tuLn, out var lTus)) continue;
            var mbTu = lTus.FirstOrDefault(t => t.op == 0x525);
            if (mbTu is null || mbTu.dst.no || mbTu.src.no) continue;
            long w = long.Parse(cmatch.g(2)), cnt = long.Parse(cmatch.g(3));
            long totalBytes = w * cnt;
            if (totalBytes is < 8 or > 128) continue;
            long mbP = mbTu.p;
            int prio = nearDiff(bi) ? 10 : 25;
            list.Add(new($"cut @{tuLn}", "cut_copy[LoMBAssign 10045f80]", prio, cm => {
                applyCutCopy(cm, mbP, w, totalBytes, f4: false);
            }));
            if (w == 4) {
                list.Add(new($"cut_f4 @{tuLn}", "cut_copy[LoMBAssign 10045f80]", prio + 3, cm => {
                    applyCutCopy(cm, mbP, w, totalBytes, f4: true);
                }));
            }
        }

        // ==== Family 6: built_obj (`LoMBAssign 10045f80`: contiguous stores -> local struct + 0x525 whole copy) ====
        try {
            var gath = rcagg.gathered(src);
            int bIdx = 0;
            foreach (var run in gath) {
                bIdx++;
                var lines = new Lst<string>(run.Select(x => x.Item4).OrderBy(x => src.body.IndexOf(x)));
                if (lines.Count < 2 || lines.Count > 8 || lines.Distinct().Count() < lines.Count) continue;
                if (lines.All(x => rcagg.PLAIN.Is(x))) continue;
                if (rcagg.built(lines, 0)(src) is null) continue;
                long firstBi = src.body.IndexOf(lines[0]), lastBi = src.body.IndexOf(lines[^1]);
                bool hot = run.Any(x => nearDiff(x.Item1));
                var orderedByOff = run.OrderBy(x => x.Item2.Item2).ToList();
                long baseOff = orderedByOff[0].Item2.Item2;
                long totalBytes = orderedByOff.Sum(x => x.Item3);
                long maxW = orderedByOff.Max(x => x.Item3);
                if (totalBytes is < 8 or > 64) continue;

                // Map each store line to its IR store tuple
                var storeInfo = new List<(long tuP, long relOff, long sz)>();
                bool mappedAll = true;
                long lowestStoreP = 0;
                foreach (var item in orderedByOff) {
                    long sTuLn = toTuLine(item.Item1);
                    if (!lineInstrs.TryGetValue(sTuLn, out var sTus)) { mappedAll = false; break; }
                    var st = sTus.LastOrDefault(t => t.op is 0x510 or 0x525 && !t.dst.no && t.dst.kind == 6);
                    if (st is null) { mappedAll = false; break; }
                    long rel = item.Item2.Item2 - baseOff;
                    if (rel == 0) lowestStoreP = st.p;
                    storeInfo.Add((st.p, rel, item.Item3));
                }
                if (!mappedAll || lowestStoreP == 0) continue;
                long lastStoreP = storeInfo.OrderByDescending(x => pm.tu(x.tuP).line).First().tuP;
                var infoArr = storeInfo.ToArray();
                long alignCode = alignCodeOf(maxW);
                int id = ++seq;
                int prio = hot ? 15 : 32;
                list.Add(new($"built {bIdx - 1}@{toTuLine(firstBi)}", "built_obj[LoMBAssign 10045f80]", prio, cm => {
                    applyBuiltObj(cm, infoArr, lowestStoreP, lastStoreP, totalBytes, alignCode, id);
                }));
            }
        } catch { }

        // ==== Family 7: alias_restrict (`ComputeSymPointsAtSets 100708f0 / ComputeReachesAndAliases 101ca080`) ====
        try {
            // 7a: Toggle P <-> PR (__restrict) on pointer params & locals with memory accesses
            foreach (string pv in rcalt.frees(src)) {
                if (!symByName.TryGetValue(pv, out var vs)) continue;
                long fe = pm.u32(vs.p + 4);
                if (fe == 0) continue;
                bool isRestrict = (vs.bb & 0x20) != 0 && (pm.u8(fe + 0x3f) & 1) != 0;
                long symP = vs.p;
                bool hot = diffVars.Contains(pv) || pv.StartsWith('a');
                int prio = hot ? 13 : 30;
                string spec = (isRestrict ? "unrestrict " : "restrict ") + pv;
                list.Add(new(spec, "alias_restrict[ComputeSymPointsAtSets 100708f0 / ComputeReachesAndAliases 101ca080]", prio, cm => {
                    var s = cm.sy(symP).@base;
                    long f = cm.u32(s.p + 4);
                    if (f == 0) return;
                    if (isRestrict) {
                        s.bb &= ~0x20L;
                        cm.w8(f + 0x3f, cm.u8(f + 0x3f) & ~1L);
                    } else {
                        s.bb |= 0x20;
                        cm.w8(f + 0x3f, cm.u8(f + 0x3f) | 1);
                    }
                }));
            }
            // 7b: Hidden return pointer -> return struct by value (rcagg.returned)
            if (rcagg.back(src) is long rk) {
                string rv = $"a{rk}";
                if (symByName.TryGetValue(rv, out var rvs) && pm.u32(rvs.p + 4) != 0) {
                    long symP = rvs.p;
                    list.Add(new("returned", "ret_by_val[ComputeSymPointsAtSets 100708f0 / ComputeReachesAndAliases 101ca080]", 12, cm => {
                        var s = cm.sy(symP).@base;
                        long f = cm.u32(s.p + 4);
                        if (f == 0) return;
                        s.bb |= 0x20;
                        cm.w8(f + 0x3f, cm.u8(f + 0x3f) | 1);
                    }));
                }
            }
        } catch { }

        // Order by priority, cap cleanly
        list.Sort((x, y) => {
            int pc = x.priority.CompareTo(y.priority);
            return pc != 0 ? pc : string.CompareOrdinal(x.name, y.name);
        });
        if (list.Count > 50) list = list.GetRange(0, 50);
        return list;
    }

    // ---- IR mutation implementations (all run on isolated Mem clones) ----

    void applyGroup(Mem cm, (long symP, long relOff, long sz)[] items, long totalSize, long maxAlign, int id) {
        long objType = 0x6000 | (totalSize < 0x1000 ? totalSize : 0);
        long ptrType = cm.glob(0x103fa5ac);
        var obj = makeNamedLocal(cm, 6, objType, totalSize, maxAlign, $"sg{id}");
        var map = items.ToDictionary(x => x.symP, x => x.relOff);
        bool anyExposed = false;

        foreach (var it in items) {
            var old = cm.sy(it.symP).@base;
            if ((old.b9 & 2) != 0) anyExposed = true;
        }

        foreach (var t in cm.list().ToList()) {
            if (!t.instr) continue;
            // Rewrite destinations
            foreach (var d in t.dsts()) {
                if (d.kind is 1 or 2 && !d.sym.no && map.TryGetValue(d.sym.@base.p, out long rel)) {
                    d.sym = cm.part(obj, rel + (d.sym.off - d.sym.@base.off), d.type, d.size);
                } else if (d.kind is 5 or 6 && !d.msym.no && map.TryGetValue(d.msym.@base.p, out long mrel)) {
                    d.msym = cm.part(obj, mrel + (d.msym.off - d.msym.@base.off), d.msym.type, d.msym.size);
                }
            }
            // Rewrite sources (including kind == 3 address-of)
            foreach (var s in t.srcs().ToList()) {
                if (s.kind is 1 or 2 && !s.sym.no && map.TryGetValue(s.sym.@base.p, out long rel)) {
                    s.sym = cm.part(obj, rel + (s.sym.off - s.sym.@base.off), s.type, s.size);
                } else if (s.kind == 3 && !s.sym.no && map.TryGetValue(s.sym.@base.p, out long arel)) {
                    anyExposed = true;
                    long totalOff = arel + (s.sym.off - s.sym.@base.off);
                    if (totalOff == 0) {
                        s.sym = obj;
                    } else {
                        var addr = cm.make(3, cm.reads(obj), ptrType);
                        addr.sym = obj;
                        long oldLine = cm.line; cm.line = t.line;
                        var add = cm.tmp(0x52c, ptrType, t, addr, cm.num(ptrType, totalOff));
                        add.line = t.line;
                        cm.line = oldLine;
                        var rOp = cm.reg(s.type, add.dst.sym);
                        cm.w32(rOp.p + 0x28, add.dst.sym.p);
                        t.replace(s, rOp);
                    }
                } else if (s.kind is 5 or 6 && !s.msym.no && map.TryGetValue(s.msym.@base.p, out long mrel)) {
                    s.msym = cm.part(obj, mrel + (s.msym.off - s.msym.@base.off), s.msym.type, s.msym.size);
                }
            }
        }
        if (anyExposed) cm.exposed(obj);
    }

    void applyUngroup(Mem cm, long symP, (long off, long type, long size)[] fields, int id) {
        var fieldSyms = new Dictionary<long, Sy>();
        for (int k = 0; k < fields.Length; k++) {
            var f = fields[k];
            fieldSyms[f.off] = makeNamedLocal(cm, Moves.kind(f.type), f.type, f.size, alignCodeOf(f.size), $"su{id}_{k}");
        }
        foreach (var t in cm.list()) {
            if (!t.instr) continue;
            foreach (var o in t.dsts().Concat(t.srcs())) {
                if (o.kind is 1 or 2 && !o.sym.no && o.sym.@base.p == symP) {
                    long off = o.sym.off - o.sym.@base.off;
                    if (fieldSyms.TryGetValue(off, out var fs))
                        o.sym = cm.part(fs, 0, o.type, o.size);
                }
            }
        }
    }

    void applyRetypeLocal(Mem cm, long symP, long newKind, long newType, long newSize, int id, string prefix) {
        var old = cm.sy(symP).@base;
        bool wasExposed = (old.b9 & 2) != 0;
        var neu = makeNamedLocal(cm, newKind, newType, newSize, old.align, $"{prefix}{id}");
        foreach (var t in cm.list()) {
            if (!t.instr) continue;
            foreach (var o in t.dsts().Concat(t.srcs())) {
                if (o.kind is 1 or 2 && !o.sym.no && o.sym.@base.p == symP) {
                    o.sym = cm.part(neu, o.sym.off - old.off, o.type, o.size);
                } else if (o.kind == 3 && !o.sym.no && o.sym.@base.p == symP) {
                    wasExposed = true;
                    o.sym = neu;
                } else if (o.kind is 5 or 6 && !o.msym.no && o.msym.@base.p == symP) {
                    o.msym = cm.part(neu, o.msym.off - old.off, o.msym.type, o.msym.size);
                }
            }
        }
        if (wasExposed) cm.exposed(neu);
    }

    static Tu makeObjOperand(Mem cm, Tu orig, long objType, long totalBytes, long alignCode) {
        if (orig.kind == 6) {
            var c = cm.copy(orig);
            c.type = objType;
            cm.w8(c.p + 0x3c, alignCode);
            return c;
        }
        // kind == 2 local/global struct member
        var sym = cm.part(orig.sym.@base, orig.sym.off - orig.sym.@base.off, objType, totalBytes);
        var o = cm.make(2, cm.reads(sym), objType);
        o.sym = sym;
        return o;
    }

    void applyWholeCopy(Mem cm, long srcTuP, long dstTuP, long[] rmLines, long placeLn, long totalBytes, long alignCode) {
        var srcTu = cm.tu(srcTuP);
        var dstTu = cm.tu(dstTuP);
        var srcOp = srcTu.srcs().FirstOrDefault(o => o.kind == 6 || (o.kind == 2 && !o.sym.no && o.sym.cls == 4));
        var dstOp = dstTu.dsts().FirstOrDefault(o => o.kind == 6 || (o.kind == 2 && !o.sym.no && o.sym.cls == 4));
        if (srcOp is null || dstOp is null) return;

        long objType = 0x6000 | (totalBytes < 0x1000 ? totalBytes : 0);
        var newDst = makeObjOperand(cm, dstOp, objType, totalBytes, alignCode);
        var newSrc = makeObjOperand(cm, srcOp, objType, totalBytes, alignCode);

        var rmSet = new HashSet<long>(rmLines);
        Tu? insertAt = null;
        var toRemove = new List<Tu>();
        foreach (var t in cm.list()) {
            if (!t.instr) continue;
            if (rmSet.Contains(t.line)) {
                toRemove.Add(t);
                if (t.line == placeLn) insertAt = t;
            }
        }
        if (insertAt is null || toRemove.Count < 2) return;

        // Preserve any cls==3 address-computation tuples inside rmLines that newDst or newSrc depend on
        var keepDefs = new HashSet<long>();
        void collectNeeded(Tu o) {
            if (o.no) return;
            if (o.kind is 1 or 2 && !o.sym.no && o.sym.cls == 3) {
                var d = o.sym.def;
                if (!d.no && keepDefs.Add(d.p))
                    foreach (var s in d.srcs()) collectNeeded(s);
            } else if (o.kind is 5 or 6) {
                if (!o.@base.no) collectNeeded(o.@base);
                if (!o.index.no) collectNeeded(o.index);
            }
        }
        collectNeeded(newDst);
        collectNeeded(newSrc);
        // Never emit if a needed address def stands AFTER insertAt
        bool seenInsert = false;
        foreach (var t in cm.list()) {
            if (t.p == insertAt.p) seenInsert = true;
            else if (seenInsert && keepDefs.Contains(t.p)) return;
        }

        long oldLine = cm.line; cm.line = placeLn;
        var cp = cm.ins(0x525, objType, newDst, insertAt, newSrc);
        cp.kind = 0xd;
        cp.line = placeLn;
        cm.line = oldLine;

        foreach (var t in toRemove) if (!keepDefs.Contains(t.p)) t.remove();
    }

    static Tu shiftOperand(Mem cm, Tu orig, long off, long pieceType, long w) {
        if (orig.kind == 6) {
            var c = cm.copy(orig);
            c.type = pieceType;
            c.disp += off;
            cm.w8(c.p + 0x3c, alignCodeOf(w));
            return c;
        }
        var sym = cm.part(orig.sym.@base, (orig.sym.off - orig.sym.@base.off) + off, pieceType, w);
        var o = cm.make(2, cm.reads(sym), pieceType);
        o.sym = sym;
        return o;
    }

    void applyCutCopy(Mem cm, long mbP, long w, long totalBytes, bool f4) {
        var mb = cm.tu(mbP);
        if (mb.dst.no || mb.src.no) return;
        // Only split direct local structs (kind 2) or memory operands whose base/index are not single-use cls==3 temps
        static bool safeCutOp(Tu o) {
            if (o.kind == 2) return !o.sym.no;
            if (o.kind != 6) return false;
            if (!o.@base.no && o.@base.kind is 1 or 2 && !o.@base.sym.no && o.@base.sym.cls == 3) return false;
            if (!o.index.no && o.index.kind is 1 or 2 && !o.index.sym.no && o.index.sym.cls == 3) return false;
            return true;
        }
        if (!safeCutOp(mb.dst) || !safeCutOp(mb.src)) return;
        long oldLine = cm.line; cm.line = mb.line;
        long at = 0;
        while (at < totalBytes) {
            long z = w > 1 ? w : new long[] { 8, 4, 2, 1 }.First(q => q <= totalBytes - at);
            long pt = z switch { 16 => 0xc010, 8 => 0x1008, 4 => f4 ? 0x5004 : 0x1004, 2 => 0x1002, _ => 0x1001 };
            var d = shiftOperand(cm, mb.dst, at, pt, z);
            var s = shiftOperand(cm, mb.src, at, pt, z);
            var mv = cm.ins(0x510, pt, d, mb, s);
            mv.line = mb.line;
            at += z;
        }
        cm.line = oldLine;
        mb.remove();
    }

    void applyBuiltObj(Mem cm, (long tuP, long relOff, long sz)[] stores, long lowestStoreP, long lastStoreP, long totalBytes, long alignCode, int id) {
        long objType = 0x6000 | (totalBytes < 0x1000 ? totalBytes : 0);
        var obj = makeNamedLocal(cm, 6, objType, totalBytes, alignCode, $"sb{id}");
        var lowestDst = cm.tu(lowestStoreP).dst;
        if (lowestDst.no || lowestDst.kind != 6) return;
        var dstObj = makeObjOperand(cm, lowestDst, objType, totalBytes, alignCode);
        var lastStore = cm.tu(lastStoreP);

        // Redirect each store into the local struct's member
        foreach (var (tuP, relOff, sz) in stores) {
            var st = cm.tu(tuP);
            if (st.dst.no) continue;
            var partSym = cm.part(obj, relOff, st.dst.type, st.dst.size);
            var mDst = cm.make(2, cm.reads(partSym), st.dst.type);
            mDst.sym = partSym;
            st.replaceDst(st.dst, mDst);
        }

        // Emit ONE 0x525 copy from local struct to memory right after the last store
        var srcObj = cm.make(2, cm.reads(obj), objType);
        srcObj.sym = obj;
        long oldLine = cm.line; cm.line = lastStore.line;
        var cp = cm.ins(0x525, objType, dstObj, lastStore.next, srcObj);
        cp.kind = 0xd;
        cp.line = lastStore.line;
        cm.line = oldLine;
    }
}
