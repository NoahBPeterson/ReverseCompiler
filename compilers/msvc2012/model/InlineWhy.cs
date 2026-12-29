using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace model;

/// <summary>The inliner asked backwards (ActualsToFormals 10060930, newname 100a5c30, ExamineInlinee 100bb180).
/// Given: Mem in front of the optimizer and behind the inliner (FgSimpleFoldCmps 0x100b31b0, or dop2_GlobalOptimize 0x1009c270),
/// our candidate C++ text, and the target machine instructions.
/// Finds which named local variables of our text, when stripped of their front-end name (fe+4 = 0, as ActualsToFormals makes
/// for an inlined parameter that is not replaced by its argument), move the forward model's emitted code closer to the target.
///
/// Checked fe+4 == 0 gates across model/:
///   - global_copy  : Sweep.cs:227  (GoptCanCopyValue allows propagating a cls==7 global through a nameless local)
///   - temp_copy    : Sweep.cs:190,245 (GoptCopyPropagation propagates swept cls==3 multi-use temps through a nameless local)
///   - dead_store   : DeadStores.cs:64,66,170 (marks nameless pointer to by-value object for dead-store elimination)
///   - vec_ref      : VectorRefs.cs:31 (vectorizer checks fe+4 == 0 on loop refs)
///   - struct_part  : Mem.cs:254 (aggregate part lookup checks fe+4 == 0)
/// Step 2 — 0x598/0x599 scopes & shared frame slots:
///   - scope        : InterfereWalk.cs:218-224 (0x598/0x599 excludes address-taken local from worst-alias set outside its span,
///                    removing spurious StackPack conflicts so locals can share slots or reuse parameter home slots)
///                    + InterfereMap.cs:137-147 (ItfRemoveScopes emits 0x577 undef-at-scope-start for address-taken locals >16 B)
///   - scope+share  : pair of non-overlapping address-taken locals that only share a StackPack slot when both are scoped.
/// </summary>
public sealed class InlineWhy {
    public const long at = BytesFromFront.at; // 0x100b31b0: behind the inliner, in front of ItfBuildInterference + GlobalOptimize

    public sealed record Detail(
        string name, string gate, int baseRows, int newRows, int baseSkel, int newSkel,
        long ms, bool changed, bool allBytesSame);

    static readonly Regex VAR_NAME = new(@"^[av]\d+$", RegexOptions.Compiled);

    readonly Mem m;
    readonly Func<Mem>? freshMem;
    readonly string text;
    readonly Lst<rccmp.GI> want;
    readonly long va;
    readonly bool fromOptimizer;

    public int baselineRows, baselineSkel, bestRows, bestSkel;
    public int totalLocals, gatedLocals, scopeLocals, replayed, optReplayed, optChanged, changed, scopeChanged, failed;
    public long frontMs, toHashMs, fromTableMs, backMs, baselineMs, totalMs;
    public string error = "";
    public List<(string name, int gain, string gate)> proposals = [];
    public List<Detail> details = [];

    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    public InlineWhy(Mem m, string text, Lst<rccmp.GI> target, bool fromOptimizer = false, Func<Mem>? freshMem = null) {
        this.m = m;
        this.freshMem = freshMem;
        this.text = text;
        this.want = new Lst<rccmp.GI>(target.Where(g => !filler(g)));
        this.va = this.want.Count > 0 ? this.want[0].addr : 0x140000000;
        this.fromOptimizer = fromOptimizer;
    }

    /// <summary>Primary API: returns ranked (variable name, row gain, gate) proposals for nameless locals and 0x598/0x599 scopes.</summary>
    public static List<(string name, int gain, string gate)> ask(
        Mem m, string text, Lst<rccmp.GI> target,
        bool allLocals = false, bool fromOptimizer = false, double budgetSec = 10.0, Func<Mem>? freshMem = null, bool withScopes = true) {
        var w = new InlineWhy(m, text, target, fromOptimizer, freshMem);
        w.run(allLocals, budgetSec, withScopes);
        return w.proposals;
    }

    /// <summary>Read front-end symbol name at fe+4, stripping any `$n` live-range suffix (CreateGlobregs 100e18c0).</summary>
    static string readName(Mem m, long fe) {
        if (fe == 0) return "";
        long np = m.u32(fe + 4);
        if (np == 0) return "";
        string s = "";
        try {
            for (int i = 0; i < 24; i++) {
                long c = m.u8(np + i);
                if (c is 0 or 0x24) break; // NUL or '$'
                s += (char)c;
            }
        } catch (MemoryError) {
            return "";
        }
        return s;
    }

    /// <summary>Collect named local variables (cls==4, fe+0x34==1, storage==1, fe+4!=0) and classify which fe+4==0 gates they can reach.</summary>
    List<(string name, List<long> fes, string gate)> collectCandidates(bool allLocals) {
        var byName = new Dictionary<string, (List<long> fes, List<Sy> syms)>();
        var bySym = new Dictionary<long, string>();
        foreach (var v in m.symbols()) {
            if (v.cls != 4 || v.@base != v) continue;
            long fe = m.u32(v.p + 4);
            if (fe == 0) continue;
            if (m.u8(fe + 0x34) != 1 || ((m.u8(fe + 0x3f) >> 1) & 7) != 1) continue;
            if (m.u32(fe + 4) == 0) continue;
            string nm = readName(m, fe);
            if (!VAR_NAME.IsMatch(nm) || nm[0] != 'v') continue;
            if (!byName.TryGetValue(nm, out var rec)) byName[nm] = rec = ([], []);
            if (!rec.fes.Contains(fe)) rec.fes.Add(fe);
            rec.syms.Add(v);
            bySym[v.p] = nm;
        }
        totalLocals = byName.Count;
        if (totalLocals == 0) return [];

        // Single linear pass over the pre-optimizer IR to detect gate reachability for each local.
        var gates = byName.Keys.ToDictionary(k => k, _ => new HashSet<string>());
        var defs = byName.Keys.ToDictionary(k => k, _ => 0);
        var uses = byName.Keys.ToDictionary(k => k, _ => 0);
        var addrOfTemps = new HashSet<long>();
        var globalTemps = new HashSet<long>();
        var labelPos = new Dictionary<long, int>();
        var backBranchRanges = new List<(int lo, int hi)>();
        var instrs = new List<Tu>();

        int idx = 0;
        foreach (var t in m.list()) {
            if (t.kind == 0x1a) { labelPos[t.p] = idx; continue; }
            if (!t.instr) continue;
            instrs.Add(t);
            if (t.kind == 0x11) {
                var lbl = t.label();
                if (!lbl.no && labelPos.TryGetValue(lbl.p, out int lp)) backBranchRanges.Add((lp, idx));
            }
            idx++;
        }
        bool inLoop(int pos) => backBranchRanges.Any(r => pos >= r.lo && pos <= r.hi);

        for (int i = 0; i < instrs.Count; i++) {
            var x = instrs[i];
            bool loop = inLoop(i);

            // Track cls==3 temps defined from &obj (kind 3) or global (cls 7)
            if (x.dst is { no: false, kind: 1 or 2 } td && !td.sym.no && td.sym.cls == 3) {
                if (x.op == 0x510 && x.src is { no: false } ts) {
                    if (ts.kind == 3) addrOfTemps.Add(td.sym.@base.p);
                    else if (ts.kind is 1 or 2 && !ts.sym.no && ts.sym.cls == 7) globalTemps.Add(td.sym.@base.p);
                }
            }

            // Inspect definitions of named locals
            foreach (var d in x.dsts()) {
                if (d.kind is 1 or 2 && !d.sym.no && bySym.TryGetValue(d.sym.@base.p, out var nm)) {
                    defs[nm]++;
                    if (x.op == 0x510 && x.src is { no: false } s) {
                        if (s.kind is 1 or 2 && !s.sym.no && (s.sym.cls == 7 || globalTemps.Contains(s.sym.@base.p)))
                            gates[nm].Add("global_copy");
                        if (s.kind == 3 || (s.kind is 1 or 2 && !s.sym.no && addrOfTemps.Contains(s.sym.@base.p)))
                            gates[nm].Add("dead_store_src");
                        if (s.kind != 7) // non-constant RHS -> candidate for Sweep temp_copy
                            gates[nm].Add("temp_copy");
                    } else if (x.op != 0x510 || x.src.no || x.src.kind != 7) {
                        gates[nm].Add("temp_copy");
                    }
                }
                if (d.kind == 6 && !d.@base.no && d.@base.kind is 1 or 2 && !d.@base.sym.no &&
                    bySym.TryGetValue(d.@base.sym.@base.p, out var bnm)) {
                    uses[bnm]++;
                    if (gates[bnm].Contains("dead_store_src")) gates[bnm].Add("dead_store");
                }
            }

            // Inspect reads of named locals
            bool isLoopBoundCmp = loop && x.op == 0x53d; // COMPARE inside a loop (DD_TrapezoidalAnalysisHelper bound)
            foreach (var s in x.srcs()) {
                if (s.kind is 1 or 2 && !s.sym.no && bySym.TryGetValue(s.sym.@base.p, out var nm)) {
                    uses[nm]++;
                    if (isLoopBoundCmp && ((s.type >> 12) & 0x1f) is >= 1 and <= 4) gates[nm].Add("vec_ref");
                }
                if (s.kind is 5 or 6) {
                    if (!s.@base.no && s.@base.kind is 1 or 2 && !s.@base.sym.no && bySym.TryGetValue(s.@base.sym.@base.p, out var bnm)) {
                        uses[bnm]++;
                    }
                    if (!s.index.no && s.index.kind is 1 or 2 && !s.index.sym.no && bySym.TryGetValue(s.index.sym.@base.p, out var inm)) {
                        uses[inm]++;
                    }
                }
            }
        }

        // Check Mem.cs:254 struct_part gate on FE record flags
        foreach (var (nm, (fes, syms)) in byName) {
            foreach (var v in syms) {
                long fe = m.u32(v.p + 4);
                if ((m.u8(fe + 0x40) & 1) != 0 && ((v.type >> 12) & 0x1f) is 3 or 4)
                    gates[nm].Add("struct_part");
            }
        }

        var result = new List<(string name, List<long> fes, string gate)>();
        static int prio(string g) => g switch {
            "global_copy" => 0,
            "dead_store" => 1,
            "struct_part" => 2,
            "temp_copy" => 3,
            "vec_ref" => 4,
            _ => 5
        };

        foreach (var (nm, (fes, _)) in byName) {
            gates[nm].Remove("dead_store_src");
            // Keep only locals that are actually used (or have struct_part) unless allLocals is requested
            if (uses[nm] == 0 && !gates[nm].Contains("struct_part")) gates[nm].Clear();
            var gs = gates[nm].OrderBy(prio).ToList();
            if (gs.Count == 0) {
                if (!allLocals) continue;
                result.Add((nm, fes, "other"));
            } else {
                result.Add((nm, fes, string.Join("+", gs)));
            }
        }

        // Check which locals are single-def + multi-use (ActualsToFormals / rcname.marked eligible) so they run first.
        var rcnameFit = new HashSet<string>();
        if (!string.IsNullOrEmpty(text)) {
            string markedAll = rcname.marked(text, [.. byName.Keys]);
            foreach (Match mt in Regex.Matches(markedAll, @"\bregister\s+[^;]*?\b(v\d+)\b"))
                rcnameFit.Add(mt.Groups[1].Value);
        }

        gatedLocals = result.Count;
        result.Sort((a, b) => {
            int fa = rcnameFit.Contains(a.name) ? 0 : 1, fb = rcnameFit.Contains(b.name) ? 0 : 1;
            if (fa != fb) return fa.CompareTo(fb);
            int pa = prio(a.gate.Split('+')[0]), pb = prio(b.gate.Split('+')[0]);
            if (pa != pb) return pa.CompareTo(pb);
            // Secondary sort: more uses first (more likely to be an inlined parameter / multi-use temp)
            int uc = uses[b.name].CompareTo(uses[a.name]);
            return uc != 0 ? uc : string.CompareOrdinal(a.name, b.name);
        });
        return result;
    }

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
        if (MEM_PAGE?.GetValue(src) is Dictionary<long, byte[]> p) {
            foreach (var (k, b) in p) pages[k] = (byte[])b.Clone();
        }
        long top = MEM_TOP?.GetValue(src) is long tp ? tp : 0xE0000000;
        return new MemSnap {
            pages = pages,
            top = top,
            func = src.func,
            arg = (long[])src.arg.Clone(),
            swept = [.. src.swept]
        };
    }

    /// <summary>Create an isolated Mem clone from a snapshot (fresh object identity -> zero stale CWT caches,
    /// zero ReadProcessMemory calls for all cached pages).</summary>
    Mem cloneFrom(MemSnap snap) {
        Mem nm;
        if (freshMem is not null) {
            nm = freshMem();
        } else if (MEM_TRACER?.GetValue(m) is rctrace.Tracer tr) {
            nm = new Mem(tr);
        } else {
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

    /// <summary>Pre-read any process pages (< 0xE0000000) that a finished run touched but weren't yet in snap,
    /// directly from the paused compiler process, so all subsequent clones do zero Win32 ReadProcessMemory calls.</summary>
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

    /// <summary>Fast structural fingerprint of the post-GlobalOptimize IR list, to skip the expensive backend (Codegen/NColor/Frame/Schedule/Encode)
    /// whenever flipping fe+4 == 0 had zero effect on GlobalOptimize.</summary>
    static ulong optFingerprint(Mem mm) {
        unchecked {
            ulong h = 14695981039346656037UL;
            void mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
            foreach (var x in mm.list()) {
                mix(x.kind);
                mix(x.op);
                mix(x.type);
                if (!x.instr) continue;
                foreach (var d in x.dsts()) { mix(d.kind); mix(d.op); mix(d.type); if (d.kind is 1 or 2 or 3 && !d.sym.no) mix(d.sym.id); }
                foreach (var s in x.srcs()) { mix(s.kind); mix(s.op); mix(s.type); if (s.kind is 1 or 2 or 3 && !s.sym.no) mix(s.sym.id); else if (s.kind == 7) mix(s.val); }
            }
            return h;
        }
    }

    /// <summary>Run ChainToLoops up to right before Sweep 1 (Loops.cs:15-16); none of these steps read fe+4==0 for cls==4 locals.</summary>
    static void runPreSweep(Mem mm) {
        void step(Action pass) { mm.line = 0; pass(); }
        step(() => HshBuildTable.run(mm));
        mm.w8(mm.tls + 0xde61, 0);
        step(() => Facts.copies(mm));
        step(() => Facts.relations(mm));
        if (mm.blocks().First().list().Any(x => x.op == 0x58d))
            throw new NotImplementedException("WpaRangeGlobopt: an assume in the first block");
        step(() => new Ssa(mm).round(false, true, 0, false));
        step(() => SsaOptimizeEnd.run(mm));
    }

    /// <summary>Run ChainFromTable from right before Sweep 1 to the end of GlobalOptimize (Loops.cs:17-45).</summary>
    static void runFromSweep(Mem mm) {
        void step(Action pass) { mm.line = 0; pass(); }
        void flag(long off, long v) => mm.w8(mm.tls + off, v);
        bool on(long off) => mm.u8(mm.tls + off) != 0;
        bool loops() => mm.u32(mm.func + 0xc) != 0;
        void sets(long flags) => GdfInitFlowGraph.init(mm, flags);
        void links() { flag(0xde65, 1); GoptRebuildSdsu.run(mm); flag(0xde65, 0); GoptRebuildHashTable.run(mm); }
        void regions() { GdfResetRegionConstants.run(mm); GdfMarkRegionConstants.run(mm); GoptSortRegionConstants.run(mm); GdfResetRegionConstants.run(mm); }

        // Sweep 1 (Loops.cs:17-20)
        mm.w32(mm.tls + 0xde48, 1); flag(0xde58, 0); flag(0xde59, 1); flag(0xde5b, 1); flag(0xde5c, 1); flag(0xde5d, 1); flag(0xde60, 1); flag(0xde5e, 0); flag(0xde67, 0);
        step(() => ChainToLoops.sweep(mm));
        flag(0xde60, 0); flag(0xde5d, 0); flag(0xde59, 0);
        GdfRemoveArtificialAssigns.run(mm); GdfRemoveAssertions.run(mm);
        if (mm.torn()) GoptRebuildFlowGraph.again(mm, true);
        step(() => GoptRemoveAssumes.run(mm));
        step(() => GdfInitFlowGraph.init(mm, 5));
        GoptDeadStores.run(mm); mm.line = 0;
        if (loops() || on(0xde67)) {
            flag(0xde65, 1); GoptRebuildSdsu.run(mm); flag(0xde65, 0); mm.line = 0;
            if (loops()) regions();
            mm.line = 0; GoptRebuildHashTable.run(mm);
        }
        step(() => Facts.copies(mm));
        step(() => new Avail(mm).all(mm.blocks().First(), mm.blocks().Last()));
        mm.w32(mm.tls + 0xde48, 2); flag(0xde58, 0); flag(0xde5b, 1); flag(0xde5c, 0); flag(0xde67, 0);
        mm.line = 0;

        // Loop phase (Loops.cs:38-39)
        foreach (long f in new[] { 0xde14L, 0xde20, 0xde1c, 0xde30 }) mm.w32(mm.tls + f, mm.emptySet(9));
        foreach (var v in mm.symbols()) if (v.cls != 0x10) { mm.w32(v.p + 0x5c, 0); mm.w32(v.p + 0x60, 0); mm.w16(v.p + 0x3a, mm.u16(v.p + 0x3a) & 0xffd9); }
        long[] own = [0xdd8c, 0xdda4, 0xdd94, 0xdd98, 0xdd9c, 0xdda0, 0xddac, 0xddb8, 0xdda8, 0xddb0, 0xddb4, 0xddbc, 0xdd90];
        foreach (long f in own) mm.w32(mm.tls + f, mm.emptySet(9));
        mm.w32(mm.tls + 0xddf8, 0);
        if (mm.u32(mm.func + 0xc) is var top && top != 0) foreach (var l in new Lp(mm, top).row().ToList()) GoptOptimizeLoop.at(l);
        foreach (long f in own) mm.w32(mm.tls + f, 0);
        if (on(0xde67)) { GoptDeadStores.run(mm); links(); }

        // Sweep 2 (Loops.cs:41-45)
        mm.w32(mm.tls + 0xde48, 3); step(() => Facts.relations(mm)); step(() => new Avail(mm).all(mm.blocks().First(), mm.blocks().Last())); mm.line = 0;
        flag(0xde58, 1); flag(0xde5b, 1); flag(0xde5c, 1); flag(0xde5d, 1); flag(0xde60, 0); mm.w32(mm.tls + 0xde70, 0); mm.w32(mm.tls + 0xde44, 0);
        foreach (var b in mm.blocks().ToList()) { var l = b.loop; if (!l.no && l.head == b) GoptUpdateDataFlow.at(l); new Sweep(mm).block(b); if (!l.no && l.tail == b) GoptLimitCsesFromLoop.at(l); }
        flag(0xde58, 0); if (mm.torn()) GoptRebuildFlowGraph.again(mm); mm.w32(mm.tls + 0xde70, 0xffffffff);
        step(() => GdfRemoveArtificialAssigns.run(mm)); GdfRemoveAssertions.run(mm); mm.line = 0; flag(0xde66, 0);
        void dead() { sets(1); GoptDeadStores.run(mm); if (mm.torn()) { GoptRebuildFlowGraph.again(mm); sets(1); } mm.line = 0; }
        dead(); if (on(0xde65) || on(0xde66)) dead();
        step(() => BtOpt.run(mm)); step(() => GoptRebuildSdsu.run(mm)); step(() => GoptLocalCopyPropagation.run(mm)); step(() => GoptCleanUp.run(mm)); step(() => GoptTermFunc.run(mm)); mm.line = 0;
    }

    /// <summary>Inspect HshBuildTable copy chains (sym+0x44) right before Sweep 1 to identify which locals
    /// actually have a cls==7 global or cls==3 temp copy into them (exact Sweep.cs:190/227/245 trigger set).</summary>
    static HashSet<long> sweepReachableFes(Mem mm) {
        var hit = new HashSet<long>();
        var V = new Values(mm);
        foreach (var v in mm.symbols()) {
            if (v.cls != 4) continue;
            long fe = mm.u32(v.@base.p + 4);
            if (fe == 0 || mm.u32(fe + 4) == 0) continue;
            for (long c = mm.u32(v.p + 0x44); c != 0; c = mm.u32(c)) {
                var A = mm.sy(mm.u32(c + 4));
                long ent = mm.u32(A.p + 0x1c);
                if (ent == 0) continue;
                var ops = V.operands(ent);
                if (ops.Count < 2) continue;
                var rhs = ops[1];
                if (rhs.kind is 1 or 2 && !rhs.sym.no && rhs.sym.cls is 3 or 7) { hit.Add(fe); break; }
            }
        }
        return hit;
    }

    List<int> runFromPostOptToBytes(Mem mm) {
        Between.behind(mm);
        Between.run(mm);
        ToBytes.from(mm, 0);
        return EncodeFunction.bytes(mm);
    }

    (int rows, int skel) scoreBytes(List<int> K) {
        var code = new Bytes(K.Select(k => (byte)Math.Max(k, 0)).ToArray());
        var have = new Lst<rccmp.GI>();
        foreach (var ins in rccmp.MD.disasm(code, va)) {
            var g = rccmp._mk(ins, va, va + K.Count);
            if (filler(g)) continue;
            // Relocated jmp (e9 00 00 00 00) has K[off] < 0 inside its disp field: treat as external jump ("jmp T")
            if (g.kind == "jin") {
                int off = (int)(ins.address - va);
                for (int j = 0; j < ins.size && off + j < K.Count; j++) {
                    if (K[off + j] < 0) { g.kind = "ext"; g.key = $"{g.mn} T"; break; }
                }
            }
            have.Add(g);
        }
        var alike = new List<(int i, int j)>();
        var ops = rccmp.align(want, have, alike);
        int rows = 0, skel = 0;
        var alikeG = new HashSet<int>(alike.Select(p => p.i));
        var alikeO = new HashSet<int>(alike.Select(p => p.j));
        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag == "equal") continue;
            int dg = (int)(i2 - i1), do_ = (int)(j2 - j1);
            rows += Math.Max(dg, do_);
            int ug = 0, uo = 0;
            for (int i = (int)i1; i < i2; i++) if (!alikeG.Contains(i)) ug++;
            for (int j = (int)j1; j < j2; j++) if (!alikeO.Contains(j)) uo++;
            skel += Math.Max(ug, uo);
        }
        return (rows, skel);
    }

    sealed record ScopeCand(string name, long fe, long size, long firstTuP, long lastTuP, int firstIdx, int lastIdx, string gate);

    /// <summary>Find top-level address-taken cls==4 locals in preSnap (0x100b31b0) that have a strict sub-span in the IR
    /// and can be wrapped in 0x598/0x599 scope pragmas (InterfereWalk.cs:218 + InterfereMap.cs:137 + StackPack.cs:177).</summary>
    List<ScopeCand> collectScopeCandidates(MemSnap preSnap, MemSnap postFrontSnap) {
        var fm = cloneFrom(postFrontSnap);
        var addrTakenFes = new Dictionary<long, (string name, long size)>();
        foreach (var v in fm.symbols()) {
            if (v.cls != 4 || v.@base != v || (v.b9 & 2) == 0) continue;
            long fe = fm.u32(v.p + 4);
            if (fe == 0 || fm.u8(fe + 0x34) != 1 || ((fm.u8(fe + 0x3f) >> 1) & 7) != 1) continue;
            string nm = readName(fm, fe);
            if (!VAR_NAME.IsMatch(nm) || nm[0] != 'v') continue;
            addrTakenFes[fe] = (nm, v.size);
        }
        if (addrTakenFes.Count == 0) return [];

        var pm = cloneFrom(preSnap);
        // Find FEs already listed in a non-outermost 0x598 pragma
        var alreadyInner = new HashSet<long>();
        int depth = 0;
        var instrList = new List<Tu>();
        var firstIdx = new Dictionary<long, int>();
        var lastIdx = new Dictionary<long, int>();
        var lineOf = new List<long>();

        foreach (var t in pm.list()) {
            if (t.kind == 0x16 && t.op == 0x598) {
                depth++;
                if (depth > 1) {
                    for (long c = pm.u32(t.p + 0x28); c != 0; c = pm.u32(c)) alreadyInner.Add(pm.u32(c + 4));
                }
                continue;
            }
            if (t.kind == 0x16 && t.op == 0x599) { if (depth > 0) depth--; continue; }
            if (!t.instr) continue;
            int idx = instrList.Count;
            instrList.Add(t);
            lineOf.Add(t.line);
            void touch(Sy s) {
                if (s.no) return;
                long fe = pm.u32(s.@base.p + 4);
                if (fe == 0 || !addrTakenFes.ContainsKey(fe)) return;
                if (!firstIdx.ContainsKey(fe)) firstIdx[fe] = idx;
                lastIdx[fe] = idx;
            }
            foreach (var o in t.srcs().Concat(t.dsts())) {
                if (o.kind is 1 or 2 or 3) touch(o.sym);
                else if (o.kind is 5 or 6) {
                    if (!o.msym.no) touch(o.msym);
                    if (!o.@base.no && o.@base.kind is 1 or 2 or 3) touch(o.@base.sym);
                    if (!o.index.no && o.index.kind is 1 or 2 or 3) touch(o.index.sym);
                }
            }
        }
        if (instrList.Count < 4) return [];

        // Build CFG jump edges across instrList to avoid placing 0x598/0x599 where an existing scope or jump cuts across
        var labelPos = new Dictionary<long, int>();
        {
            int idx = 0;
            foreach (var t in pm.list()) {
                if (t.kind == 0x1a) labelPos[t.p] = idx;
                else if (t.instr) idx++;
            }
        }

        // Only keep variables that have a strict sub-span (not spanning first..last instruction unless size > 16)
        // and whose firstTu is not right behind entry (unless it can move forward)
        var outList = new List<ScopeCand>();
        foreach (var (fe, (nm, sz)) in addrTakenFes) {
            if (alreadyInner.Contains(fe)) continue;
            if (!firstIdx.TryGetValue(fe, out int lo) || !lastIdx.TryGetValue(fe, out int hi)) continue;
            // Expand lo back to first instruction of its source line, and hi forward to last instruction of its source line
            long loLine = lineOf[lo], hiLine = lineOf[hi];
            if (loLine > 0) while (lo > 0 && lineOf[lo - 1] == loLine) lo--;
            if (hiLine > 0) while (hi + 1 < instrList.Count && lineOf[hi + 1] == hiLine) hi++;
            // Don't split a compare (0x53d) from its branch (kind 0x11)
            if (lo > 0 && instrList[lo].kind == 0x11 && instrList[lo - 1].op == 0x53d) lo--;
            if (hi + 1 < instrList.Count && instrList[hi].op == 0x53d && instrList[hi + 1].kind == 0x11) hi++;

            bool strictSubSpan = lo > 0 || hi + 1 < instrList.Count;
            if (!strictSubSpan) continue;
            // Require either another address-taken local outside [lo..hi], or size > 16 (ItfRemoveScopes 0x577), or a call outside [lo..hi]
            bool hasOutsideActivity = false;
            for (int i = 0; i < instrList.Count && !hasOutsideActivity; i++) {
                if (i >= lo && i <= hi) continue;
                var x = instrList[i];
                if (x.kind == 0xe || x.srcs().Concat(x.dsts()).Any(o => o.kind == 6)) hasOutsideActivity = true;
            }
            if (!hasOutsideActivity && sz <= 16) continue;
            string gate = sz > 16 ? "scope+gt16" : "scope";
            outList.Add(new(nm, fe, sz, instrList[lo].p, instrList[hi].p, lo, hi, gate));
        }

        // Order by size descending (larger stack objects and >16B scope-sensitive locals have biggest frame/alias impact)
        outList.Sort((a, b) => {
            int sc = b.size.CompareTo(a.size);
            return sc != 0 ? sc : string.CompareOrdinal(a.name, b.name);
        });
        scopeLocals = outList.Count;
        return outList;
    }

    /// <summary>Remove fe from any outer 0x598/0x599 pragma list and from T(0x108c0), then wrap [firstTuP..lastTuP] in 0x598/0x599.</summary>
    static void applyScopeInMem(Mem cm, ScopeCand sc) {
        static long unlinkFe(Mem m, long head, long fe) {
            long prev = 0, cur = head;
            while (cur != 0) {
                long nx = m.u32(cur);
                if (m.u32(cur + 4) == fe) {
                    if (prev == 0) head = nx;
                    else m.w32(prev, nx);
                } else {
                    prev = cur;
                }
                cur = nx;
            }
            return head;
        }
        // Unlink from T(0x108c0) and any existing 0x598/0x599 pragmas
        long t108 = cm.T(0x108c0);
        if (t108 != 0) cm.w32(cm.tls + 0x108c0, unlinkFe(cm, t108, sc.fe));
        foreach (var t in cm.list()) {
            if (t.kind == 0x16 && t.op is 0x598 or 0x599) {
                long h = cm.u32(t.p + 0x28);
                if (h != 0) cm.w32(t.p + 0x28, unlinkFe(cm, h, sc.fe));
            }
        }
        // Insert new 0x598 before firstTu and 0x599 after lastTu
        long node = cm.alloc(8);
        cm.w32(node, 0);
        cm.w32(node + 4, sc.fe);
        var open = Moves.pragma(cm, 0x598, node, 0);
        var close = Moves.pragma(cm, 0x599, node, 0);
        var firstTu = cm.tu(sc.firstTuP);
        var lastTu = cm.tu(sc.lastTuP);
        open.line = firstTu.line;
        close.line = lastTu.line;
        open.before(firstTu);
        close.after(lastTu);
    }

    public void run(bool allLocals = false, double budgetSec = 10.0, bool withScopes = true) {
        var totalSw = Stopwatch.StartNew();
        proposals = [];
        details = [];
        var cands = collectCandidates(allLocals);
        if (cands.Count == 0) { totalMs = totalSw.ElapsedMilliseconds; return; }

        // 1. Run FrontHalf ONCE (FrontHalf/ItfBuildInterference does not branch on fe+4==0 for cls==4 locals).
        var preSnap = snapshot(m);
        var sw = Stopwatch.StartNew();
        MemSnap postFrontSnap;
        if (!fromOptimizer) {
            var fm = cloneFrom(preSnap);
            try {
                FrontHalf.run(fm);
            } catch (Exception e) {
                error = $"front: {e.GetType().Name}: {e.Message}";
                totalMs = totalSw.ElapsedMilliseconds;
                return;
            }
            frontMs = sw.ElapsedMilliseconds;
            postFrontSnap = snapshot(fm);
        } else {
            postFrontSnap = preSnap;
        }
        bool hasLoops = postFrontSnap.pages.Count > 0 && cloneFrom(postFrontSnap) is var tmpLoop && tmpLoop.u32(tmpLoop.func + 0xc) != 0;

        // 2. Run ChainToHash + PreSweep (HshBuildTable + Facts + SSA round 3) ONCE and snapshot preSweepSnap.
        //    Only dead_store (DeadStores.cs) and vec_ref inside loops (VectorRefs.cs) read fe+4==0 before Sweep 1!
        sw.Restart();
        var hm = cloneFrom(postFrontSnap);
        try {
            ChainToHash.run(hm);
            runPreSweep(hm);
        } catch (Exception e) {
            error = $"preSweep: {e.GetType().Name}: {e.Message}";
            totalMs = totalSw.ElapsedMilliseconds;
            return;
        }
        toHashMs = sw.ElapsedMilliseconds;
        var preSweepSnap = snapshot(hm);
        var exactSweepFes = sweepReachableFes(hm);

        // 3. Baseline Sweep1 -> LoopOpt -> Sweep2 -> Between -> ToBytes, then warm untouched process pages.
        List<int>? baseBytes;
        ulong baseOptHash;
        sw.Restart();
        var bm = cloneFrom(preSweepSnap);
        try {
            runFromSweep(bm);
            fromTableMs = sw.ElapsedMilliseconds;
            baseOptHash = optFingerprint(bm);
            sw.Restart();
            baseBytes = runFromPostOptToBytes(bm);
            backMs = sw.ElapsedMilliseconds;
        } catch (Exception e) {
            error = $"baseline: {e.GetType().Name}: {e.Message} @ {string.Join(" <- ", (e.StackTrace ?? "").Split('\n').Take(6).Select(s => s.Trim()))}";
            totalMs = totalSw.ElapsedMilliseconds;
            return;
        }
        baselineMs = frontMs + toHashMs + fromTableMs + backMs;
        warmProcessPages(postFrontSnap, bm);
        warmProcessPages(preSweepSnap, bm);
        if (baseBytes is null || baseBytes.Count == 0) {
            error = "baseline: empty bytes";
            totalMs = totalSw.ElapsedMilliseconds;
            return;
        }
        (baselineRows, baselineSkel) = scoreBytes(baseBytes);
        bestRows = baselineRows;
        bestSkel = baselineSkel;
        if (baselineRows == 0) { totalMs = totalSw.ElapsedMilliseconds; return; }

        // Partition candidates:
        //   - fullCands: dead_store or loop vec_ref (must start from postFrontSnap)
        //   - exactSweepCands: locals whose HshBuildTable sym+0x44 copy list actually holds a cls==3 temp or cls==7 global
        //   - otherFastCands: remaining gated locals (only checked if allLocals=true)
        bool needsToHash((string name, List<long> fes, string gate) c) =>
            c.gate.Contains("dead_store") || (hasLoops && c.gate.Contains("vec_ref"));
        bool hasSweepCopy((string name, List<long> fes, string gate) c) =>
            c.gate.Contains("struct_part") || c.fes.Any(exactSweepFes.Contains);

        var fullCands = cands.Where(needsToHash).ToList();
        var exactSweepCands = cands.Where(c => !needsToHash(c) && hasSweepCopy(c)).ToList();
        var otherFastCands = allLocals ? cands.Where(c => !needsToHash(c) && !hasSweepCopy(c)).ToList() : [];
        gatedLocals = exactSweepCands.Count + fullCands.Count + otherFastCands.Count;

        // 1-shot prune on each partition before scanning individual locals.
        bool skipExact = false;
        if (exactSweepCands.Count > 1 && !exactSweepCands.Any(c => c.gate.Contains("struct_part")) && totalSw.Elapsed.TotalSeconds <= budgetSec) {
            optReplayed++;
            var gm = cloneFrom(preSweepSnap);
            try {
                foreach (var c in exactSweepCands) foreach (long fe in c.fes) gm.w32(fe + 4, 0);
                runFromSweep(gm);
                if (optFingerprint(gm) == baseOptHash) skipExact = true;
            } catch { }
        }
        bool skipFull = false;
        if (fullCands.Count > 1 && !fullCands.Any(c => c.gate.Contains("struct_part")) && totalSw.Elapsed.TotalSeconds <= budgetSec) {
            optReplayed++;
            var gm = cloneFrom(postFrontSnap);
            try {
                foreach (var c in fullCands) foreach (long fe in c.fes) gm.w32(fe + 4, 0);
                GlobalOptimize.run(gm);
                if (optFingerprint(gm) == baseOptHash) skipFull = true;
            } catch { }
        }

        // Exact Sweep-reachable locals first (fastest & highest hit rate), then fullCands, then otherFastCands.
        var ordered = new List<((string name, List<long> fes, string gate) c, bool full)>();
        if (!skipExact) foreach (var c in exactSweepCands) ordered.Add((c, false));
        if (!skipFull) foreach (var c in fullCands) ordered.Add((c, true));
        foreach (var c in otherFastCands) ordered.Add((c, false));

        double step1Budget = withScopes && !fromOptimizer ? budgetSec * 0.75 : budgetSec;
        foreach (var (cand, full) in ordered) {
            if (totalSw.Elapsed.TotalSeconds > step1Budget) break;
            optReplayed++;
            sw.Restart();
            List<int>? candBytes = null;
            var cm = cloneFrom(full ? postFrontSnap : preSweepSnap);
            try {
                foreach (long fe in cand.fes) cm.w32(fe + 4, 0);
                if (full) GlobalOptimize.run(cm);
                else runFromSweep(cm);
                ulong h = optFingerprint(cm);
                if (h == baseOptHash && !cand.gate.Contains("struct_part")) {
                    details.Add(new(cand.name, cand.gate, baselineRows, baselineRows, baselineSkel, baselineSkel, sw.ElapsedMilliseconds, false, true));
                    continue;
                }
                optChanged++;
                replayed++;
                candBytes = runFromPostOptToBytes(cm);
            } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException) {
                failed++;
                if (error == "") error = $"{cand.name}: {e.GetType().Name}: {e.Message} @ {string.Join(" <- ", (e.StackTrace ?? "").Split('\n').Take(6).Select(s => s.Trim()))}";
                continue;
            }
            long ms = sw.ElapsedMilliseconds;
            if (candBytes is null) continue;

            if (candBytes.SequenceEqual(baseBytes)) {
                details.Add(new(cand.name, cand.gate, baselineRows, baselineRows, baselineSkel, baselineSkel, ms, false, true));
                continue;
            }
            changed++;
            var (nr, ns) = scoreBytes(candBytes);
            details.Add(new(cand.name, cand.gate, baselineRows, nr, baselineSkel, ns, ms, true, false));
            if (nr < bestRows) bestRows = nr;
            if (ns < bestSkel) bestSkel = ns;
            int gain = baselineRows - nr;
            if (gain > 0) proposals.Add((cand.name, gain, cand.gate));
        }

        // 4. Step 2: 0x598/0x599 scopes & shared frame slots for address-taken locals (runs from preSnap before FrontHalf).
        if (withScopes && !fromOptimizer && totalSw.Elapsed.TotalSeconds <= budgetSec) {
            var scCands = collectScopeCandidates(preSnap, postFrontSnap);
            if (scCands.Count > 0) {
                warmProcessPages(preSnap, bm);
                // 1-shot test: scope all non-overlapping (or all) eligible stack locals together.
                // Note: nested/overlapping scopes can fail if interleaved out of LIFO order, so only group non-overlapping spans for the 1-shot check.
                var disjoint = new List<ScopeCand>();
                foreach (var sc in scCands.OrderBy(x => x.firstIdx).ThenBy(x => x.lastIdx)) {
                    if (disjoint.Count == 0 || sc.firstIdx > disjoint[^1].lastIdx) disjoint.Add(sc);
                }
                bool skipDisjoint = false;
                int allScopeGain = 0;
                if (disjoint.Count > 1 && disjoint.Count == scCands.Count && totalSw.Elapsed.TotalSeconds <= budgetSec) {
                    var cmAll = cloneFrom(preSnap);
                    try {
                        foreach (var sc in disjoint) applyScopeInMem(cmAll, sc);
                        BytesFromFront.run(cmAll);
                        var allBytes = EncodeFunction.bytes(cmAll);
                        if (allBytes.SequenceEqual(baseBytes)) {
                            skipDisjoint = true;
                        } else {
                            var (nrAll, _) = scoreBytes(allBytes);
                            allScopeGain = baselineRows - nrAll;
                        }
                    } catch { /* fall through to individual scope tests */ }
                }

                int bestSingleScopeGain = 0;
                if (!skipDisjoint) {
                    foreach (var sc in scCands) {
                        if (totalSw.Elapsed.TotalSeconds > budgetSec) break;
                        replayed++;
                        sw.Restart();
                        List<int>? candBytes = null;
                        var cm = cloneFrom(preSnap);
                        try {
                            applyScopeInMem(cm, sc);
                            BytesFromFront.run(cm);
                            candBytes = EncodeFunction.bytes(cm);
                        } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException) {
                            failed++;
                            if (error == "") error = $"scope {sc.name}: {e.GetType().Name}: {e.Message}";
                            continue;
                        }
                        long ms = sw.ElapsedMilliseconds;
                        if (candBytes is null || candBytes.SequenceEqual(baseBytes)) {
                            details.Add(new(sc.name, sc.gate, baselineRows, baselineRows, baselineSkel, baselineSkel, ms, false, true));
                            continue;
                        }
                        scopeChanged++;
                        changed++;
                        var (nr, ns) = scoreBytes(candBytes);
                        details.Add(new(sc.name, sc.gate, baselineRows, nr, baselineSkel, ns, ms, true, false));
                        if (nr < bestRows) bestRows = nr;
                        if (ns < bestSkel) bestSkel = ns;
                        int gain = baselineRows - nr;
                        if (gain > bestSingleScopeGain) bestSingleScopeGain = gain;
                        if (gain > 0) proposals.Add((sc.name, gain, sc.gate));
                    }

                    // Check non-overlapping pairs when two stack locals must BOTH be scoped to share a frame slot (StackPack.cs:177).
                    if (scCands.Count >= 2 && totalSw.Elapsed.TotalSeconds <= budgetSec) {
                        int pairTries = 0;
                        for (int i = 0; i < scCands.Count && pairTries < 12; i++) {
                            for (int j = i + 1; j < scCands.Count && pairTries < 12; j++) {
                                if (totalSw.Elapsed.TotalSeconds > budgetSec) break;
                                var a = scCands[i]; var b = scCands[j];
                                // Disjoint spans and compatible size for StackPack colorElemental (size <= 2 * other)
                                if (!(a.lastIdx < b.firstIdx || b.lastIdx < a.firstIdx)) continue;
                                if (Math.Max(a.size, b.size) > 2 * Math.Min(a.size, b.size)) continue;
                                pairTries++;
                                replayed++;
                                sw.Restart();
                                var cm = cloneFrom(preSnap);
                                try {
                                    applyScopeInMem(cm, a);
                                    applyScopeInMem(cm, b);
                                    BytesFromFront.run(cm);
                                    var candBytes = EncodeFunction.bytes(cm);
                                    if (candBytes.SequenceEqual(baseBytes)) continue;
                                    var (nr, ns) = scoreBytes(candBytes);
                                    int gain = baselineRows - nr;
                                    if (gain > bestSingleScopeGain && gain > 0) {
                                        scopeChanged++;
                                        changed++;
                                        if (nr < bestRows) bestRows = nr;
                                        if (ns < bestSkel) bestSkel = ns;
                                        string pairName = $"{a.name}+{b.name}";
                                        details.Add(new(pairName, "scope+share", baselineRows, nr, baselineSkel, ns, sw.ElapsedMilliseconds, true, false));
                                        proposals.Add((pairName, gain, "scope+share"));
                                    }
                                } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException) {
                                    failed++;
                                }
                            }
                        }
                    }
                }
            }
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
}
