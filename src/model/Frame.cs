using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Which registers the function has to save, and the areas of its frame: shared by the steps of chapter 18</summary>
public static class Saved {
    internal static long attribute(Mem m, long r) => m.u32(m.at(0x10001a40 + r * 4));
    internal static Sy register(Mem m, long r) => m.sy(m.T(0x113f4) + r * 100);
    /// <summary>is the register one the caller expects unchanged (and not the stack pointer)?</summary>
    internal static bool kept(Mem m, long r) => (attribute(m, r) & 3) == 1;
    internal static bool used(Mem m, long r) => (register(m, r).b9 & 0x10) != 0;
    internal static void use(Mem m, long r) => register(m, r).b9 |= 0x10;
    /// <summary>the bit of a register in the sets of shrink wrapping: the number of the machine, xmm registers 16 further on</summary>
    internal static long bit(Mem m, long r) => 1L << (int)((m.u32(register(m, r).p + 0x2c) + (r > 0x10 ? 16 : 0)) & 31);
    /// <summary>1..0x10 and 0x90..0x9f, those that are kept</summary>
    internal static List<long> all(Mem m) => [.. Enumerable.Range(1, 16).Concat(Enumerable.Range(0x90, 16)).Select(r => (long)r).Where(r => kept(m, r))];
    /// <summary>MscGetCorrespondingXMMRegister 1006d040 asked with 1: a whole ymm register is its lower half too, an upper half alone counts as the ymm register</summary>
    internal static Sy full(Sy r) => r.@base.id is >= 0x70 and <= 0x7f && r.size > 0x80 ? Pick.whole(r.m.sy(r.m.T(0x113f4) + (r.@base.id + 0x20) * 100)) : Pick.whole(r);
    static IEnumerable<long> listed(Mem m) => Enumerable.Range(0x140, 16).Where(r => kept(m, r)).Select(r => full(register(m, r)).id).Concat(Enumerable.Range(1, 16).Select(r => (long)r).Where(r => kept(m, r)));
    /// <summary>MdmRegArgInfoClear 1006cef0</summary>
    internal static void clear(Mem m) { foreach (long r in listed(m)) register(m, r).b9 &= ~0x10L; }
    /// <summary>MdmRegArgInfoSave with MdmRegArgInfoAlloc: a list with 0 at its end, xmm registers first</summary>
    internal static void save(Mem m, long at) { long n = 0; foreach (long r in listed(m)) if (used(m, r)) m.w32(at + 4 * n++, r); m.w32(at + 4 * n, 0); }
    internal static long list(Mem m) => m.alloc(0x80);
    internal static Tu prologue(Mem m) { var x = m.blocks().First().first.next; while (!x.no && x.kind != 0x16) x = x.next; while (x.op is not (0x595 or 0x596)) x = x.next; return x; }
}

/// <summary>MdmCalculateFrameInfo 1006c4c0: which registers are saved where, which of them go into home places, and how large the frame is</summary>
public static class MdmCalculateFrameInfo {
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (var (f, n) in new (long, int)[] { (0x9d, 1), (0x9e, 1), (0x9f, 1), (0xa0, 1), (0xa1, 1), (0xa2, 1), (0xa4, 4), (0xa8, 4), (0xac, 4), (0xb0, 4), (0xb4, 4), (0xb8, 4), (0x70, 4) }) {
            if (f is >= 0x9e and <= 0xa1 && f - 0x9e >= a.u8(a.func + 0x9d)) continue; long x = n == 1 ? a.u8(a.func + f) : a.u32(a.func + f), y = n == 1 ? b.u8(b.func + f) : b.u32(b.func + f); if (x != y) yield return $"function +{f:x}: model {x:x}, real {y:x}";
        }
        string regs(Mem m) => string.Join(" ", Enumerable.Range(1, 0x9f).Where(r => Saved.used(m, r)).Select(r => r.ToString("x"))); if (regs(a) != regs(b)) yield return $"registers used: model {regs(a)}, real {regs(b)}";
        string saves(Mem m) { long p = m.u32(m.func + 0x2c), l = p == 0 ? 0 : m.u32(p + 0x1c); var s = ""; if (l != 0) for (; m.u32(l) != 0; l += 4) s += $" {m.u32(l):x}"; return s; } if (saves(a) != saves(b)) yield return $"registers to save: model{saves(a)}, real{saves(b)}";
    }
    public static void run(Mem m) {
        long F = m.func, e4 = m.u32(F + 0xe4), region = m.u32(F + 0x2c); bool piece = (e4 & 0x80000) != 0, optimizing = m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0;
        if (m.T(0x1073c) == 1 || m.T(0xdcdc) != 0) throw new NotImplementedException("the frame in profile mode or with run-time checks");
        if ((e4 & 0x4a00000) != 0 || !piece || m.u32(region + 4) == 7) recount(m); if (region != 0 && m.u32(region + 0x1c) is var l && l != 0) { var R = new List<long>(); for (long p = l; m.u32(p) != 0; p += 4) R.Add(m.u32(p)); Saved.clear(m); foreach (long r in R) Saved.use(m, r); }
        foreach (long f in new long[] { 0x7c, 0x74, 0x78 }) Saved.use(m, m.sy(m.u32(F + f)).id); if ((m.u32(F + 0xe8) & 0x4000000) != 0) Saved.use(m, 6); if (piece) { Saved.use(m, m.sy(m.u32(F + 0x80)).id); Saved.use(m, m.sy(m.u32(F + 0x84)).id); }
        if (optimizing && m.T(0x116b8) == 0 && !piece) parameters(m);
        var top = Saved.prologue(m); if (wraps(m)) ShrinkWrap.run(m, top); else m.w32(F + 0xac, 0);
        long xmm = 0; for (long r = 0x140; r < 0x150; r++) if (Saved.kept(m, r) && Saved.used(m, Saved.full(Saved.register(m, r)).id)) xmm += 0x10;
        int count = 0; if (optimizing && !piece && (m.u8(m.u32(F) + 0x20) & 0x40) == 0) {
            int i = 0; foreach (var o in MdmInitParamShadowUsage.parameters(m)) { if (!(m.T(0x116b8) != 0 && i < m.i32(F + 0x8c)) && !(i < 4 - m.i32(F + 0x94) && inUse(m, o.sym, i))) m.w8(F + 0x9e + count++, i); if (++i == 4) break; }
            for (; i < 4; i++) m.w8(F + 0x9e + count++, i);
            if (count > 0) { var e = estimate(m, count, xmm); long best = e.size + e.saved; for (int n = count - 1; n >= 0; n--) { var z = estimate(m, n, xmm); if (z.size + z.saved <= best) count = n; } }
        }
        m.w8(F + 0x9d, count); var f0 = estimate(m, count, xmm); m.w8(F + 0xa2, f0.moves ? 1 : 0); m.w32(F + 0xa4, f0.arguments); m.w32(F + 0xb8, f0.base0); if ((e4 & 0x1000) != 0 || (m.u32(F + 0xe8) & 0x100) != 0) alloca(m);
        m.w32(F + 0x70, f0.size); m.w32(F + 0xa8, f0.saved); if (region != 0 && m.u32(region + 0x1c) is var k && k != 0) Saved.save(m, k);
    }
    /// <summary>MdmCanShrinkWrap 10178310</summary>
    static bool wraps(Mem m) { long F = m.func, e4 = m.u32(F + 0xe4), e8 = m.u32(F + 0xe8); return m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0 && m.T(0xdd08) != 0 && (e4 & 0x4000000) == 0 && (e8 & 0x60100) == 0 && (e4 & 0xa81800) == 0 && (m.u8(F + 0x5c) & 1) == 0 && m.T(0x1073c) != 1 && (e8 & 0x2000000) == 0; }
    /// <summary>MdmRecalcArgSizeAndRegUsage 1006cb90: the registers and the area for arguments once more from the instructions</summary>
    static void recount(Mem m) {
        long F = m.func, own = m.u32(F + 0x2c), l = Saved.list(m); m.w32(F + 0x88, l); Saved.save(m, l); for (long r = m.u32(F + 0x30); r != 0; r = m.u32(r + 4)) m.w32(m.u32(r) + 0x1c, 0);
        bool piece = (m.u32(F + 0xe4) & 0x80000) != 0; if (!piece) { FlowGraph.minimal(m); RgnPropagateRegionsThruFlowGraph.run(m); } Saved.clear(m); long area = 0, now = own;
        void keep(long r) { if (m.u32(r + 0x1c) == 0) m.w32(r + 0x1c, Saved.list(m)); Saved.save(m, m.u32(r + 0x1c)); } void load(long r) { Saved.clear(m); if (m.u32(r + 0x1c) is var L && L != 0) for (; m.u32(L) != 0; L += 4) Saved.use(m, m.u32(L)); }
        for (var x = m.blocks().First().first; !x.no; x = x.next) {
            if (!x.instr) continue; if (x.op == 0x3eb) goto next; if (x.op == 0x3ea) { for (long r = 0x96; r < 0xa0; r++) Saved.use(m, r); goto next; }
            if (!piece && m.u32(x.p + 0x1c) is var r0 && r0 != 0) { while (m.u32(r0 + 4) is not (2 or 5 or 6 or 7 or 8)) r0 = m.u32(r0 + 0x10); if (r0 != now) { m.hit("frame: a handler has its own registers"); keep(now); load(r0); now = r0; } }
            foreach (var o in x.srcs().Concat(x.dsts()))
                if (o.kind == 1) { if (!o.phys.no && o.phys.cls == 1) { long w = Saved.full(o.phys).id; if ((Saved.attribute(m, w) & 3) == 1) Saved.use(m, w); } }
                else if (o.kind == 0xa && x.op != 0x10e) foreach (long r in m.members(m.u32(o.p + 0x24))) if ((Saved.attribute(m, r) & 1) != 0) Saved.use(m, Saved.full(Saved.register(m, r)).id);
            next: if (x.kind == 0xe) area = Math.Max(area, Math.Max(m.u32(x.p + 0x48), 0x20)); else if (x.op == 0x549) area = Math.Max(area, 0x10);
        }
        m.w32(F + 0xa4, area); keep(now); load(own);
    }
    /// <summary>MdmAdjustRegParams 1015d430: what brings parameters from their registers into others stands behind the prologue from here on; a parameter that lives in its home place is stored there first, seen from the stack pointer of the caller</summary>
    static void parameters(Mem m) {
        var hidden = m.tu(0); var end = m.blocks().First().first; for (; end.op != 0x595; end = end.next) if ((m.u32(m.func + 0xe4) & 0xa00000) != 0 && end.instr && end.dst is { no: false, kind: 1 or 2 } h && m.u32(h.sym.@base.p + 4) != 0 && m.u32(h.sym.p + 4) == m.u32(m.u32(m.func + 0x2c) + 0x34)) hidden = end; Tu nx; for (var x = end.prev; !x.no; x = nx) {
            nx = x.prev; if (!x.instr || x == hidden) continue; if (x.op == 0x577) { m.hit("frame: a mark of the entry goes"); x.remove(); return; }
            if (x.dst is not { no: false, kind: 2 } d || d.sym.cls != 5) { x.cut(); x.after(end); continue; }
            m.hit("frame: a parameter goes to its home place"); var s = x.src; for (var from = x; ;) {
                Tu q = from.prev, leaf = m.tu(0); var r = from.src.phys; for (; !q.no; q = q.prev) if (q.instr) { leaf = q.dsts().FirstOrDefault(o => o.kind == 1 && Free.over(o.phys, r)) ?? m.tu(0); if (!leaf.no) break; }
                if (q.no || leaf != q.dst || q.op != m.vex(Lowering.by(r.type, true))) break; x.replace(x.src, m.copy(q.src)); from = q;
            }
            var v = d.sym.@base; m.exposed(v); long at = 8; foreach (var p in MdmInitParamShadowUsage.parameters(m)) { if (p.sym.@base == v) break; at += 8; }
            var a = m.ea(6, 0x4fe, d.type, null, Phys.leaf(m, Saved.register(m, 5), m.glob(0x103fa808)), m.tu(0), at, 1); m.w32(a.p + 0x28, MdmOptimizeProlog.number(m, v.m.u32(v.p + 4)) is var set && set != 0 ? set : 1); m.w8(a.p + 0x3c, Mem.alignment(d.type)); x.replaceDst(d, a);
        }
    }
    /// <summary>MdmUsesOneParamHomeLocation 1008fc00: is the home place of a parameter needed, by the parameter or by something that shares the place? A store in front of the prologue that nobody needs goes</summary>
    static bool inUse(Mem m, Sy s, int n) {
        long F = m.func; if (m.T(0x116b8) != 0 && n < m.i32(F + 0x8c)) return true; var with = lodgers(m, s.@base); if (with is null && n >= m.i32(F + 0x8c)) return false; var all = with ?? []; all.Add(s.@base.p);
        bool named = false; foreach (long f in new[] { F }.Concat(m.funclets()).Distinct().ToList()) m.on(f, () => {
            for (var x = m.blocks().First().first; !named && !x.no; x = x.next) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) { var v = o.kind is 2 or 3 ? o.sym : o.kind is 5 or 6 ? o.msym : m.sy(0); if (!v.no && all.Contains(v.@base.p)) named = true; }
        });
        if (named) return true;
        for (var x = m.blocks().First().first; !x.no && x.op != 0x595; x = x.next) if (x.instr && x.dsts().FirstOrDefault(o => o.kind == 6 && !o.@base.no && o.@base.kind == 1 && o.@base.phys.id == 5 && o.index.no && o.msym.no && o.disp == n * 8 + 8) is { } d) {
            var top = m.blocks().First().first; while (!top.no && top.kind != 0x16) top = top.next; if (top.no || top.op is not (0x595 or 0x596) || x.op != m.vex(Lowering.by(d.type, true))) return true; m.hit("frame: a store to a home place nobody needs"); x.remove(); return false;
        }
        return false;
    }
    /// <summary>StkGetOverlayedSyms 100914e0</summary>
    static HashSet<long>? lodgers(Mem m, Sy v) {
        long at = v.cls == 3 ? m.i32(v.p + 0x2c) : m.i32(m.u32(v.p + 4) + 0x18);
        for (long q = m.T(0x11500); q != 0; q = m.u32(q + 0xc)) if (at < m.i32(q) + m.i32(q + 4) && m.i32(q) < at + v.size) { var s = new HashSet<long>(); for (long e = m.u32(q + 8); e != 0; e = m.u32(e)) s.Add(m.u32(e + 4)); if (s.Contains(v.p)) return s; }
        return null;
    }
    /// <summary>MdmIsOneOfFrameRegs 101917e0</summary>
    internal static bool frame(Mem m, long r) => r == m.u32(m.func + 0x58) || r == m.sy(m.u32(m.func + 0x74)).id || r == m.sy(m.u32(m.func + 0x78)).id || (m.u32(m.func + 0xe8) & 0x4000000) != 0 && r == 6;
    /// <summary>MdmEstimateFrameInfo 1006b900: the frame when that many saved registers go into home places. size: what is taken from the stack pointer; saved: what is pushed</summary>
    static (long size, long saved, bool moves, long arguments, long base0) estimate(Mem m, int homes, long locals) {
        long F = m.func, early = m.u32(F + 0xac), e4 = m.u32(F + 0xe4), e8 = m.u32(F + 0xe8), A = m.T(0x11698), saved = 0; bool moves = false; var R = Enumerable.Range(1, 16).Select(r => (long)r).Where(r => Saved.kept(m, r) && Saved.used(m, r)).ToList();
        foreach (long r in R) if ((early & Saved.bit(m, r)) != 0 && !frame(m, r)) { if (homes > 0) homes--; else locals += 8; moves = true; }
        foreach (long r in R) if ((early & Saved.bit(m, r)) == 0) { if (frame(m, r) || homes == 0) saved += 8; else { homes--; moves = true; } }
        if ((e8 & 0x80) != 0) saved += 8; long args = m.i32(F + 0xa4); if ((m.u32(m.T(0x850) + 0x394) & 0x4000000) != 0) args = Math.Max(args, 16); args = args - 1 + A & ~(A - 1);
        long base0 = (e4 & 0x1000) != 0 || (e8 & 0x100) != 0 ? Math.Min(args, 0xf0) : args; bool piece = (e4 >> 19 & 1) != 0; long size = (piece ? 0 : A - 1 + m.T(0xdd14) & ~(A - 1)) + locals + args;
        if (size + saved == 0 && early != 0) size += 8; if (size != 0 && (size + 8 + saved) % A != 0) size += 8; if (!piece && (m.u8(F + 0x5c) & 1) != 0) size += m.u32(F + 0x4c); return (size, saved, moves, args, base0);
    }
    /// <summary>LoPatchAlloca 101ab740: what `_alloca` returns lies above the area for arguments</summary>
    static void alloca(Mem m) {
        for (var x = m.blocks().First().first; !x.no; x = x.next) if (x.op == 0x114 && x.src is { kind: 5 } s && !s.@base.no && s.@base.kind == 1 && s.@base.phys.id == 5) {
            m.hit("frame: the address of _alloca"); if (m.u32(m.func + 0xa4) != 0) s.disp = m.i32(m.func + 0xa4); else { x.op = 0x13b; x.replace(s, Phys.leaf(m, Saved.register(m, 5), m.glob(0x103fa7b8))); }
        }
    }
}

/// <summary>MscShrinkWrap 10085330: a kept register is saved only on the ways that use it</summary>
public static class ShrinkWrap {
    sealed class Place(Bl? block, Arc? arc) { public Bl? block = block; public Arc? arc = arc; }
    public static void run(Mem m, Tu entry) {
        long F = m.func; Bl last() => m.blocks().Last(); opexit(m); foreach (var b in m.blocks()) b.fl &= ~1L; foreach (var b in FlowGraph.finished(m)) b.fl |= 1; if ((last().fl & 1) == 0) return;
        long mask = 0; foreach (long r in Saved.all(m)) if (Saved.used(m, r) && (m.T(0x116d4) == 0 || r > 0x8f)) mask |= Saved.bit(m, r); if (m.u32(F + 0x58) is var fr && fr != 0) mask &= ~Saved.bit(m, fr); m.w32(m.tls + 0xf5fc, mask); if (mask == 0) return;
        FlowGraph.minimal(m); FlowGraph.reach(m); FlowGraph.optimize(m); FlowGraph.number(m); FlowGraph.dominators(m); FlowGraph.plain(m); m.w32(m.tls + 0xdcbc, 0); FlowGraph.number(m); long count = last().id;
        Bl? exit = null; foreach (var b in m.blocks()) if (b.end.prev.op == 0x54e && exit is null) exit = b.to().First().to;
        if (m.T(0xdd08) != 0 && last().from().ToList() is [var only]) {
            var l = only.from.first; var p = l.prev; if ((!p.instr || through(p)) && p.kind is not (0x11 or 0x13) && l.next is { kind: 0x1a } name && name.next.op == 0x597) { m.hit("wrap: a jump to the epilogue"); FlowGraph.jump(m, name, l.prev); }
        }
        FlowGraph.dominators(m); var B = m.blocks().ToList(); int n = B.Count; var post = FlowGraph.finished(m); var reach = B.Select((_, i) => new HashSet<int> { i }).ToArray(); for (bool more = true; more;) { more = false; for (int i = 0; i < n; i++) { int c = reach[i].Count; foreach (var a in B[i].from()) reach[i].UnionWith(reach[(int)a.from.id]); more |= c != reach[i].Count; } }
        var after = B.Select((_, i) => i < n - 1 ? Enumerable.Range(0, n).ToHashSet() : [i]).ToArray(); for (bool more = true; more;) { more = false; for (int i = n - 2; i >= 0; i--) { if (!B[i].to().Any()) continue; HashSet<int>? s = null; foreach (var a in B[i].to()) if (s is null) s = [.. after[(int)a.to.id]]; else s.IntersectWith(after[(int)a.to.id]); s!.Add(i); if (!s.SetEquals(after[i])) { after[i] = s; more = true; } } }
        HashSet<long> pinned = []; var G = new Dictionary<long, long>(); foreach (var b in B) G[b.p] = 0; if (gather(m, B, G, after, entry, mask)) {
            var saves = new Dictionary<long, List<Place>>(); var restores = new Dictionary<long, List<Place>>(); var R = Saved.all(m);
            for (bool changed = true; changed;) {
                var down = new Dictionary<long, long>(G); var up = new Dictionary<long, long>(G);
                for (bool more = true; more;) { more = false; foreach (var b in B) { long o = down[b.p]; foreach (var a in b.from()) o |= down[a.from.p]; more |= o != down[b.p]; down[b.p] = o; } } for (bool more = true; more;) { more = false; foreach (var b in Enumerable.Reverse(B)) { long o = up[b.p]; foreach (var a in b.to()) o |= up[a.to.p]; more |= o != up[b.p]; up[b.p] = o; } }
                foreach (var b in B) G[b.p] = down[b.p] & up[b.p]; pinned = []; (saves, restores) = places(m, B, G, R); changed = false;
                foreach (long r in R) {
                    long bit = Saved.bit(m, r); var S = saves[r]; var E = restores[r];
                    if ((G[B[1].p] & bit) != 0 && E.Count > 0 && E[0].block is { } eb && quiet(eb, count)) { S.Clear(); E.Clear(); continue; }
                    if (S.Count > 0 && E.Count == 0 || S.Count > 0 && !S.Any(s => reach[n - 1].Contains((int)(s.block ?? s.arc!.to).id))) { m.hit("wrap: a save that never gets to the end"); if ((m.u32(F + 0xac) & bit) == 0) { m.w32(F + 0xac, m.u32(F + 0xac) | bit); m.w32(F + 0xb4, m.u32(F + 0xb4) + 1); } S.Clear(); E.Clear(); continue; }
                    if (S.Count > 0 && (S.Count > 1 || S[0].block is null)) {                                  // MscExpandSaveLoc 100865c0: one save at the nearest block all of them pass
                        m.hit("wrap: several saves become one"); var on = B.Where(b => S.All(s => (s.block ?? s.arc!.from).under(b))).Select(b => b.p).ToHashSet(); if (post.FirstOrDefault(b => on.Contains(b.p) && (G[b.p] & bit) == 0) is { } to) { G[to.p] |= bit; S[0].block = to; } changed = true;
                    }
                    if (E.Count == 0) continue; if (E.Count == 1) { if (E[0].block is not null) continue; var t = before(E[0].arc!.to.first); if (t.instr && !through(t)) continue; } changed |= widen(r, bit, E);
                }
            }
            airlocks(m, pinned, saves, restores, G, R);
            for (int i = R.Count - 1; i >= 0; i--) {
                long r = R[i], bit = Saved.bit(m, r); foreach (var s in saves[r]) {
                    m.w32(F + 0xac, m.u32(F + 0xac) | bit); Tu at; if (s.arc is not null) at = s.block!.end.prev; else if (s.block!.id == 1) { at = entry; m.w32(F + 0xb0, m.u32(F + 0xb0) | bit); } else { at = s.block.first; for (var x = at.next; !x.no && x.kind != 0x19; x = x.next) if (x.instr || x.kind == 0x1a) { if (x.kind == 0x1a) at = x; break; } }
                    m.hit("wrap: a register is saved"); save(m, r, at);
                }
                foreach (var s in restores[r]) { Tu at; if (s.arc is not null) { at = s.block!.end.prev; if (at.kind == 0x11 && FgDoEarlyLateFlowOptsOnce.always(at)) at = at.prev; } else at = end(m, r, s.block!); while (!at.instr && at.kind is not (0x1a or 0x19)) at = at.prev; m.hit("wrap: a register is restored"); restore(m, r, at); }
            }
        }
        if (exit is not null) foreach (var b in m.blocks().ToList()) if (b.end.prev.op == 0x54e && b.to().First() is var a && a.to != exit) redirect(m, a, exit);

        // MscExpandRestoreLoc 10085b30
        bool widen(long r, long bit, List<Place> E) {
            var on = Enumerable.Range(0, n).Where(i => E.All(s => after[(int)(s.block ?? s.arc!.to).id].Contains(i))).ToHashSet(); int at = post.FindIndex(b => b == B[1]); var goal = B[1]; bool found = false; for (int i = at; i >= 0; i--) if (on.Contains((int)post[i].id)) { goal = post[i]; found = true; break; } if (!found) throw new NotImplementedException("wrap: no common way out");
            if (!pinned.Contains(r)) {
                int k = 0; bool all = true; foreach (var s in E) { var a = s.arc ?? (s.block!.to().ToList() is [var one] ? one : null); if (a is null || a.to != goal) { all = false; break; } k++; }
                if (all) { k -= goal.from().Count(); if (k < 0) { var t = before(goal.first, true); if (t.instr && !through(t) || E.Any(s => s.block is not null && s.block == goal.prev)) pinned.Add(r); } }
            }
            if (pinned.Contains(r) || !(E.Count > 1 || E[0].block is null)) return false; m.hit("wrap: the restores move together"); bool done = false;
            foreach (var s in E) { var b = s.arc is not null ? s.arc.from : s.block!; if ((G[b.p] & bit) == 0) { G[b.p] |= bit; done = true; } else foreach (var a in b.to()) if (a.to != goal && (G[a.to.p] & bit) == 0) { G[a.to.p] |= bit; done = true; } }
            if (!done) for (int i = at; i >= 0; i--) if (on.Contains((int)post[i].id) && (G[post[i].p] & bit) == 0) { G[post[i].p] |= bit; break; } return true;
        }
    }
    static bool through(Tu x) => FlowGraph.on(x);
    /// <summary>FindPrevInstr, FindPrevLabelOrInstr</summary>
    static Tu before(Tu x, bool labels = false) { for (x = x.prev; !x.no; x = x.prev) if (x.instr || labels && x.kind == 0x1a) return x; return x; }
    /// <summary>MscFixOpexitGoto 10085ad0: ways out behind a call that does not come back lead to the last label for a while</summary>
    static void opexit(Mem m) {
        var l = m.blocks().Last().end; while (!l.no && l.kind != 0x1a) l = l.prev; if (l.no) return; var to = new Bl(m, m.u32(l.p + 0x28));
        foreach (var b in m.blocks().ToList()) if (b.end.prev is { op: 0x54e } x) { m.hit("wrap: a way out behind a call that does not come back"); FgDoEarlyLateFlowOptsOnce.move(x, l); if (b.to().FirstOrDefault() is { } a) FlowGraph.sink(a, to); }
    }
    /// <summary>OnlyEmptyBlocksFollow (part of MscShrinkWrap)</summary>
    static bool quiet(Bl b, long count) {
        int n = 0; for (var A = b.to().ToList(); A.Count > 0 && n <= count; n++) { if (A.Count > 1) return false; var to = A[0].to; foreach (var x in to.list()) if (x.instr && !(x.kind == 0x11 && FgDoEarlyLateFlowOptsOnce.always(x))) return false; A = [.. to.to()]; } return true;
    }
    /// <summary>MdmAddToGenSet 1006c940</summary>
    static long uses(Mem m, Tu x) {
        long s = 0; if (x.op == 0x3eb) return 0; foreach (var o in x.srcs().Concat(x.dsts()))
            if (o.kind == 1) { var r = o.phys.@base.id is >= 0x70 and <= 0x7f && o.phys.size > 0x80 ? o.phys : Saved.full(o.phys); if ((Saved.attribute(m, r.id) & 1) != 0) s |= Saved.bit(m, r.id); }
            else if (o.kind == 0xa) foreach (long r in m.members(m.u32(o.p + 0x24))) if ((Saved.attribute(m, r) & 1) != 0) s |= Saved.bit(m, r);
        return s;
    }
    /// <summary>MscSWGatherLiveness 1006bc20 with MscBuildIDomTree 1019b6b0: a block that always follows a dominator lends it its registers; what a loop uses counts for the heads of all loops around it. False when the first block needs everything anyway</summary>
    static bool gather(Mem m, List<Bl> B, Dictionary<long, long> G, HashSet<int>[] after, Tu entry, long mask) {
        var up = B.Select(b => b.id == 0 ? null : B.Where(d => d != b && b.under(d)).OrderByDescending(d => B.Count(z => d.under(z))).FirstOrDefault()).ToArray(); long all = 0;
        foreach (var b in B) {
            for (var x = b.id == 1 ? entry : b.first.next; x != b.end; x = x.next) if (x.instr) {
                long s = uses(m, x); G[b.p] |= s; for (var d = up[b.id]; d is not null && d.id != 0 && after[d.id].Contains((int)b.id); d = up[d.id]) G[d.p] |= s; if (x.kind == 0x13) foreach (var a in b.to()) G[a.to.p] |= s;
            }
            G[b.p] &= mask; all |= G[b.p]; if (!b.loop.no) for (var l = b.loop.parent; !l.no; l = l.parent) { var h = l.head; G[h.p] |= G[b.p]; for (var d = up[h.id]; d is not null && d.id != 0 && after[d.id].Contains((int)h.id); d = up[d.id]) G[d.p] |= G[h.p]; }
        }
        return G[B[1].p] != all;
    }
    /// <summary>MscSWSaveRestoreLoc 100b5d80: where a register begins to be needed and where it ends; the last place found stands first</summary>
    static (Dictionary<long, List<Place>>, Dictionary<long, List<Place>>) places(Mem m, List<Bl> B, Dictionary<long, long> G, List<long> R) {
        var S = R.ToDictionary(r => r, _ => new List<Place>()); var E = R.ToDictionary(r => r, _ => new List<Place>()); void add(Dictionary<long, List<Place>> D, long r, Bl? b, Arc? a) => D[r].Insert(0, new(b, a)); bool one<T>(IEnumerable<T> s) => s.Take(2).Count() == 1;
        foreach (var b in B) {
            long any = 0, all = b.from().Any() ? 0xffffffff : 0; foreach (var a in b.from()) { any |= G[a.from.p]; all &= G[a.from.p]; }
            foreach (long r in R) { long t = Saved.bit(m, r); if ((G[b.p] & t) == 0 || (all & t) != 0) continue; if ((any & t) == 0) { add(S, r, b, null); continue; } foreach (var a in b.from()) if ((G[a.from.p] & t) == 0) { if (one(a.from.to())) add(S, r, a.from, null); else add(S, r, a.from.id == a.to.id - 1 ? a.from : null, a); } }
            any = 0; all = b.to().Any() ? 0xffffffff : 0; foreach (var a in b.to()) { any |= G[a.to.p]; all &= G[a.to.p]; }
            foreach (long r in R) {
                long t = Saved.bit(m, r); if ((G[b.p] & t) == 0 || (all & t) != 0) continue; if ((any & t) == 0) { if (!b.to().Any() && b != B[^1]) continue; if (!end(m, r, b).no) { add(E, r, b, null); continue; } }
                foreach (var a in b.to()) { if ((G[a.to.p] & t) != 0 || !a.to.to().Any() && a.to != B[^1]) continue; if (one(a.to.from()) && !end(m, r, a.to).no) add(E, r, a.to, null); else add(E, r, a.from.id == a.to.id - 1 ? a.from : null, a); }
            }
        }
        return (S, E);
    }
    /// <summary>MscSWRestoreAtEndOfBlock 100b57d0: the place at the end of a block, in front of its jump and of what the jump tests; none when that is not known</summary>
    static Tu end(Mem m, long r, Bl b) {
        Tu t = b.end.prev; while (!t.instr && t.kind is not (0x1a or 0x19 or 0x18)) t = t.prev; if (t.kind is 0x19 or 0x18) return b.end.prev; var at = t;
        if (t.kind == 0x11 && !FgDoEarlyLateFlowOptsOnce.always(t)) {
            var f = t.src.next; if (f.no || f.kind is not (1 or 2) || f.sym.def.no) return m.tu(0); var d = f.sym.def; at = d.prev; long s = 0; for (var x = d; x.kind != 0x19; x = x.next) if (x.instr) s |= uses(m, x); if ((s & Saved.bit(m, r)) != 0) return t.prev;
        }
        return at.kind is 0xf or 0x11 or 0x13 ? at.prev : at;
    }
    /// <summary>Dominates 10044e90</summary>
    static bool dominates(Place a, Place b) {
        if (!b.block!.under(a.block!)) return false; if (a.arc is null || b.arc is not null && a.arc.p == b.arc.p) return true; var to = a.arc.to; if (!b.block.under(to)) return false; foreach (var x in to.from()) if (x.from != a.arc.from && !x.from.under(to)) return false; return true;
    }
    /// <summary>MscSWPrepRestoreAirlocks 10046c80: restores that belong between two blocks get a block of their own there</summary>
    static void airlocks(Mem m, HashSet<long> pinned, Dictionary<long, List<Place>> saves, Dictionary<long, List<Place>> restores, Dictionary<long, long> G, List<long> R) {
        var O = new List<long>(); foreach (long r in R) if (restores[r] is { Count: > 0 } E && (pinned.Contains(r) || E[0].block is null)) { O.Add(r); foreach (var p in E) { p.arc ??= p.block!.to().First(); G[p.arc.from.p] |= Saved.bit(m, r); } }
        for (int i = 0; i + 1 < O.Count; i++) { int best = i; for (int j = i + 1; j < O.Count; j++) if (dominates(saves[O[j]][0], saves[O[best]][0])) best = j; (O[i], O[best]) = (O[best], O[i]); }
        for (int i = 0; i < O.Count; i++) {
            var p = restores[O[i]][0]; var to = p.arc!.to; Bl? n = null; if (to.prev.id == -1 || to.prev.id == 0xffffffff) { for (int j = i - 1; j >= 0; j--) if (dominates(saves[O[j]][0], saves[O[i]][0])) { n = airlock(m, restores[O[j]][0].block!, G); break; } }
            else { var t = to.prev.end.prev; if (!t.instr || through(t)) FlowGraph.jump(m, to.first.next, t); }
            n ??= airlock(m, to, G); p.block = n; G[n.p] |= G[n.to().First().to.p] & G[p.arc.from.p] | Saved.bit(m, O[i]); m.hit("wrap: a block for restores");
        }
        foreach (long r in O) { var E = restores[r]; var b = E[0].block!; foreach (var p in E) if (p.arc!.to != b) redirect(m, p.arc, b); E[0].arc = null; E.RemoveRange(1, E.Count - 1); }
    }
    /// <summary>MscCreateAirlock 10044ce0</summary>
    static Bl airlock(Mem m, Bl to, Dictionary<long, long> G) { var name = to.first.next; var n = FlowGraph.split(to.prev, to.first); m.w16(n.p + 0xbe, m.u16(to.p + 0xbe)); m.w16(n.p + 0xc0, m.u16(to.p + 0xc0)); m.way(n, to); G[n.p] = 0; m.label(n.first, n); FlowGraph.jump(m, name, n.end.prev); return n; }
    /// <summary>FgRedirectTransfer 100470c0 with FgChangeSink 100b7280</summary>
    static void redirect(Mem m, Arc a, Bl to) {
        var old = a.to.first.next; while (old.kind is not (0x1a or 0x19)) old = old.next; var name = to.first.next; while (name.kind is not (0x1a or 0x19)) name = name.next; if (name.kind != 0x1a) name = m.label(to.first, to);
        if (old.kind == 0x1a) { for (var t = a.from.end; t != a.from.first; t = t.prev) if (t.kind is 0x11 or 0x13) { while (t.kind is 0x11 or 0x13) { if (!FlowGraph.leads(t, old).no) { FgDoEarlyLateFlowOptsOnce.move(FlowGraph.leads(t, old), name); FlowGraph.sink(a, to); return; } do t = t.prev; while (t.kind == 0x1b); } break; } }
        FlowGraph.jump(m, name, a.from.end.prev); FlowGraph.sink(a, to);
    }
    static Tu named(Mem m, Sy v, long T) { var o = m.make(2, 0x4fc, T); o.sym = v; return o; }
    static bool whole(Mem m, long r) => (Saved.register(m, r).type >> 12 & 0x1f) is >= 1 and <= 4;
    /// <summary>MdmGenRegSave 10086410 and MdmGenRegRestore 100864f0: through a temporary whose place the prologue gives</summary>
    static void save(Mem m, long r, Tu at) { bool w = whole(m, r); long T = m.glob(w ? 0x103fa808 : 0x103fa818); var v = m.temp(T); m.w32(m.tls + 0x116d8 + r * 4, v.p); var x = m.ins(w ? 0x7e : 0x141, T, named(m, v, T), m.tu(0), Phys.leaf(m, Saved.register(m, r), T)); x.after(at); }
    static void restore(Mem m, long r, Tu at) { bool w = whole(m, r); long T = m.glob(w ? 0x103fa808 : 0x103fa818); var x = m.ins(w ? 0x7e : 0x141, T, Phys.leaf(m, Saved.register(m, r), T), m.tu(0), named(m, m.sy(m.T(0x116d8 + r * 4)), T)); x.after(at); }
}
