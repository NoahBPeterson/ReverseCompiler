using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>MdmInitParamShadowUsage 1008f910: a function with fewer than four parameters gets unnamed ones up to four, so that all four home places have an owner; may variables use home places?</summary>
public static class MdmInitParamShadowUsage {
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long f in new long[] { 0x8c, 0x90, 0x94, 0x9c }) if ((f == 0x9c ? a.u8(a.func + f) != b.u8(b.func + f) : a.u32(a.func + f) != b.u32(b.func + f))) yield return $"function +{f:x}: model {a.u32(a.func + f):x}, real {b.u32(b.func + f):x}";
        if (a.T(0xdd18) != b.T(0xdd18)) yield return $"next parameter's place: model {a.T(0xdd18)}, real {b.T(0xdd18)}";
        string show(Mem m) => string.Join(" ", parameters(m).Select(o => o.kind == 2 ? $"{o.sym.type:x}/{o.sym.size}/{o.sym.align}/{o.sym.cls}/{o.sym.b9:x}/{o.sym.ba:x}/{o.sym.bb:x}@{m.i32(m.u32(o.sym.@base.p + 4) + 0x18)}" : "-"));
        if (show(a) != show(b)) yield return $"parameters: model {show(a)}, real {show(b)}";
    }
    internal static Tu entry(Mem m) { var x = m.blocks().First().first; while (!x.no && x.kind != 0x17) x = x.next; return x; }
    internal static IEnumerable<Tu> parameters(Mem m) { for (var o = m.tu(m.u32(entry(m).p + 0x2c)); !o.no; o = o.next) yield return o; }
    public static void run(Mem m) {
        long F = m.func; m.w32(F + 0x90, 0); m.w32(F + 0x94, 0); if ((m.u8(m.u32(F) + 0x20) & 0x40) != 0) { m.w32(F + 0x8c, 0xffffffff); return; }
        var P = parameters(m).ToList(); m.w32(F + 0x8c, P.Count); bool homes = m.T(0x116b8) == 0, guarded = (m.u8(F + 0xe4) & 1) != 0;
        if (homes) { m.w32(F + 0x90, guarded ? 0 : Math.Max(4 - P.Count, 0)); unnamed(m, m.u32(F + 0x90), P.LastOrDefault()); }
        m.w8(F + 0x9c, (m.u32(F + 0xe4) & 0x800) != 0 || (m.u8(F + 0x5c) & 1) != 0 || !homes || guarded ? 0 : 1);
    }
    /// <summary>MdmAddDummyParams 1008fb20 with the parameter case of datalloc 100649a0: the next places behind those of the parameters</summary>
    static void unnamed(Mem m, long n, Tu? last) {
        for (; n > 0; n--) {
            m.hit("an unnamed parameter"); long f = m.alloc(0x70); m.w8(f + 0x34, 1); m.w8(f + 0x3f, 6); m.w8(f + 0x3b, 3); m.w32(f + 0x1c, 8); m.w8(f + 0x40, 0x30); m.w32(f + 4, m.alloc(4));
            long at = m.T(0xdd18); if (at == 8 && (m.u8(m.T(0xdd24) + 0x20) & 2) != 0) at = 0xc; m.w32(f + 0x18, at); m.w32(m.tls + 0xdd18, at + 8);
            var s = m.fresh(5); s.cls = 5; s.@base = s; s.size = 8; s.align = 4; s.type = m.T(0xdca0) & 0x1f000 | 8; new Lowering(m).named(f, s);
            var o = m.make(2, 0x4fc, m.glob(0x103fa808)); o.sym = s; o.fl |= 0x40; o.next = m.tu(0); if (last is null) m.w32(entry(m).p + 0x2c, o.p); else last.next = o; last = o;
        }
    }
}

/// <summary>StackPack::StkStackAlloc 10091da0: every variable and temporary that stayed in memory gets its place; those that do not live at the same time may share one</summary>
public static class StkStackAlloc {
    public const long at = 0x10091da0;
    public static IEnumerable<string> check(Mem a, Mem b) {
        if (a.T(0xdd14) != b.T(0xdd14)) yield return $"next free place: model {a.T(0xdd14)}, real {b.T(0xdd14)}"; if ((a.u32(a.func + 0x68) != 0) != (b.u32(b.func + 0x68) != 0)) yield return "the cookie";
        if (a.T(0xebdc) != b.T(0xebdc)) yield return "places known";
        var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id); long fe(Mem m, Sy v) => m.u32(v.p + 4) is var f && f != 0 && v.cls is >= 4 and <= 6 ? m.i32(f + 0x18) : 0;
        foreach (var v in a.symbols()) if (v.cls is >= 3 and <= 6 && v.@base == v && B.TryGetValue(v.id, out var w)) {
            if (((v.b9 ^ w.b9) & 0x20) != 0) yield return $"symbol {v.id}: placed: model {(v.b9 & 0x20) != 0}, real {(w.b9 & 0x20) != 0}";
            else if (a.i32(v.p + 0x2c) != b.i32(w.p + 0x2c)) yield return $"symbol {v.id} (class {v.cls}, {v.size} bytes): place: model {a.i32(v.p + 0x2c)}, real {b.i32(w.p + 0x2c)}";
            else if (fe(a, v) != fe(b, w)) yield return $"symbol {v.id} (class {v.cls}, {v.size} bytes): place of the variable: model {fe(a, v)}, real {fe(b, w)}";
        }
        string shared(Mem m) { var s = new List<string>(); for (long q = m.T(0x11500); q != 0; q = m.u32(q + 0xc)) { var t = $"{m.i32(q)}+{m.i32(q + 4)}:"; for (long e = m.u32(q + 8); e != 0; e = m.u32(e)) t += $" {m.sy(m.u32(e + 4)).id}"; s.Add(t); } return string.Join("; ", s); }
        if (shared(a) != shared(b)) yield return $"stretches: model {shared(a)}, real {shared(b)}";
    }
    public static void run(Mem m) => go(m);
    /// <summary>allotemp 10047e30 with align_base 10047e90</summary>
    internal static long place(Mem m, long size, long align) {
        if (align == 0) align = m.T(0x11698); else size = size - 1 + align & ~(align - 1); long at = m.T(0xdd14);
        if (size == 2) { if (align > 1) at = at + 1 & ~1L; else at = at - 1 + align & ~(align - 1); } else if (size != 1) at = at - 1 + align & ~(align - 1);
        m.w32(m.tls + 0xdd14, at + size); return at;
    }
    /// <summary>EhCatchObjectAlloc 101a7af0 with enumerate_trys 101a7b50: the object of a handler that has no place yet</summary>
    static void caught(Mem m) {
        for (long t = m.T(0xdb38); t != 0; t = m.u32(t)) if ((m.u32(m.u32(t + 8) + 0x10) & 0x400) == 0) for (long c = m.u32(t + 0x20); c != 0; c = m.u32(c)) if (m.u32(c + 0x14) is var f && f != 0 && (m.u32(f + 0x20) & 0x800) == 0) { m.hit("a place for the object of a handler"); m.w32(f + 0x20, m.u32(f + 0x20) | 0x800); m.w32(f + 0x18, place(m, m.u32(f + 0x1c), own(m, f))); }
    }
    /// <summary>EhFuncletStackAlloc 1017c750: what only a handler or a destructor's function uses lies in the frame of the function around it</summary>
    static void destructors(Mem m) {
        if (m.T(0x123f4) != 0) return; for (long c = m.u32(m.func + 0x30); c != 0; c = m.u32(c + 4)) if (m.u32(c) is var r && m.u32(r + 4) == 7) locals(m, m.u32(r + 0x48));
        foreach (var x in m.list().Where(x => x.op == 0x579).ToList()) if (m.u32(m.u32(m.u32(x.p + 0x3c) + 4) + 0x34) is var f && f != 0) locals(m, f);
    }
    /// <summary>StkAllocateLocals 1017c7c0, StkAllocateInstrLocals 1017c890</summary>
    static void locals(Mem m, long f) {
        void of(Tu x) { foreach (var o in x.srcs().Concat(x.dsts())) { if (o.op is 0x4fc or 0x500) m.w32(o.p + 0x18, 0); var v = o.kind is 2 or 3 ? o.sym : o.kind is 5 or 6 ? m.sy(m.u32(o.p + 0x2c)) : m.sy(0); if (v.no) continue; v = v.@base; if ((v.b9 & 0x20) != 0) continue; if (v.cls == 3) temporary(m, v); else if (v.cls == 4 && (m.u32(m.u32(v.p + 4) + 0x20) & 0x800) == 0) automatic(m, m.u32(v.p + 4)); } }
        for (var x = m.tu(m.u32(m.u32(m.u32(f + 8)) + 0x1c)); !x.no; x = x.next) {
            m.w32(m.tls + 0xdcbc, x.line); if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(f + 0x48)); if (x.instr) { of(x); if (x.op == 0x57e && m.u32(m.u32(m.u32(x.p + 0x3c)) + 0x14) is var o && o != 0) automatic(m, o); }
            if (x.kind == 0x15) for (var t = m.tu(m.u32(x.p + 0x3c)); !t.no; t = t.next) if (t.instr) of(t);
        }
        m.w32(m.tls + 0xdcbc, 0);
    }
    static long most(Mem m, long align) { long a = m.u32(m.func + 0x4c); if (a == 0) a = 0x10; return Math.Min(a, align); }
    static void temporary(Mem m, Sy v) { m.hit("a place for a temporary of a destructor's function"); m.w32(v.p + 0x2c, place(m, v.size, most(m, 1L << (int)(v.align - 1)))); v.b9 |= 0x20; }
    /// <summary>StkAllocateAutomatic 1005f9d0</summary>
    static void automatic(Mem m, long f) {
        if (m.T(0xdcdc) != 0 || (m.u32(m.T(0x850) + 0x398) & 0x78000000) != 0) throw new NotImplementedException("a fresh stack"); m.hit("a place for a variable of a destructor's function");
        var s = new Lowering(m).user(f); m.w32(f + 0x20, m.u32(f + 0x20) | 0x800); m.w32(f + 0x18, place(m, s.no ? m.u32(f + 0x1c) : s.@base.size, most(m, own(m, f)))); if (!s.no) s.b9 |= 0x20;
    }
    static long own(Mem m, long f) => 1L << (int)(m.u8(f + 0x40) >> 4);
    static void fixedPlace(Mem m, long f) { m.w32(f + 0x18, place(m, m.u32(f + 0x1c), own(m, f))); m.w32(f + 0x20, m.u32(f + 0x20) | 0x800); var s = new Lowering(m).user(f); s.b9 |= 0x20; }
    /// <summary>GSBufferCandidate 1005f210</summary>
    static bool buffer(Mem m, long f) => (m.u32(m.u32(m.func) + 0x20) & 0x10000000) == 0 && (m.u32(f + 0x20) & 0x4000000) != 0 && ((m.u8(m.func + 0xe4) & 8) != 0 || m.i32(f + 0x1c) > 4);
    static bool guarded(Mem m) => (m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(m.func + 0x68) != 0 || (m.u8(m.func + 0xe4) & 1) != 0;
    /// <summary>StkGSBufferLevel 101a70d0: arrays of characters stand nearest to the cookie, then other buffers, then ordinary variables</summary>
    static long level(Mem m, long f) {
        if ((m.u8(f + 0x3f) & 0x20) != 0) { if ((m.u32(f + 0x20) & 0x4000000) == 0) return 1; if (m.i32(f + 0x1c) > 4) return m.i32(f + 0x68) < 3 ? 5 : 4; }
        if ((m.u32(f + 0x20) & 0x4000000) == 0) return 1; var s = new Lowering(m).user(f); return !s.no && Grg.parts(s).Any(y => (y.ba & 8) != 0) ? 2 : 3;
    }
    internal static void go(Mem m) {
        long F = m.func, e4 = m.u32(F + 0xe4); m.w32(m.tls + 0xdcb0, 0); m.w32(m.tls + 0x114fc, 0);
        if (m.T(0xdcf4) == 0) throw new NotImplementedException("stack places without optimizing"); if (m.T(0x1073c) == 1) throw new NotImplementedException("stack places in profile mode");
        if (m.u32(F + 0x68) is var c && c != 0) {
            var seen = NColCanon.mentioned(m);
            bool needed = (e4 & 0x1000) != 0 || m.symbols().Any(v => v.cls is 4 or 6 && m.u32(v.p + 4) != 0 && (v.b9 & 2) != 0 && buffer(m, m.u32(v.p + 4)) && Grg.parts(v.@base).Any(y => seen.Contains(y.p)));
            if ((!needed || (m.u32(m.u32(F) + 0x20) & 0x10000000) != 0) && (e4 & 0x10) == 0) { m.hit("the security cookie is not needed"); var s = new Lowering(m).user(c); if (!s.no) m.free(s); m.w32(F + 0x68, 0); }
        }
        m.w32(m.tls + 0x11500, 0); if (m.T(0xdcdc) != 0 || (m.u32(m.T(0x850) + 0x398) & 0x78000000) != 0 && m.T(0xb950) != 0) throw new NotImplementedException("a fresh stack");
        pack(m); if ((e4 & 0x800000) != 0) caught(m); if ((e4 & 0x200000) != 0) destructors(m); m.w32(m.tls + 0xec18, 0);
        if ((m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(F + 0x68) is var k && k != 0) { m.hit("a place for the security cookie"); fixedPlace(m, k); }
        if ((m.u8(F + 0x5c) & 1) != 0) foreach (var v in m.symbols().ToList()) if (v.cls != 0x10 && v.@base == v && m.u32(v.p + 4) is var f && f != 0 && m.u8(f + 0x34) == 1 && (m.u8(f + 0x42) & 0x80) != 0) { m.hit("a variable with a large alignment"); fixedPlace(m, f); }
    }
    sealed class Colour { public readonly HashSet<int> members = [], conflicts = []; public long size, uses, place, align, level = 0; }
    /// <summary>StackPacking 10091a70</summary>
    static void pack(Mem m) {
        long F = m.func;
        // Init 10091990 with unallocHelper and StkInitAllocation 10091a20
        foreach (var v in m.symbols()) if (v.cls != 0x10 && m.u32(v.p + 4) is var f && f != 0 && m.u8(f + 0x34) == 1 && (m.u8(f + 0x3f) & 0xe) == 2) m.w32(f + 0x20, m.u32(f + 0x20) & ~0x800L);
        m.w32(m.tls + 0xdd14, (m.u32(F + 0xe8) & 0x8000000) != 0 ? 0x10 : 0); long first = m.T(0xdd1c); if (first != 0) fixedPlace(m, first);
        // CollectStackElements 10091550, AddStackElement 10091770
        var E = new List<Sy>(); var uses = new Dictionary<long, long>(); bool aligned = (m.u8(F + 0x5c) & 1) != 0;
        void add(Sy s) {
            s = s.@base; if (s.no || s.cls is < 3 or > 5) return; long f = m.u32(s.p + 4); if (f != 0 && f == first || aligned && f != 0 && (m.u8(f + 0x42) & 0x80) != 0) return;
            if ((s.ba & 0x40) != 0) s.ba |= 4; int i = E.IndexOf(s);
            if (i < 0) { i = E.FindIndex(y => y.size > s.size); if (i < 0) i = E.Count; E.Insert(i, s); uses[s.p] = 1; return; }
            long n = ++uses[s.p]; int j = i; while (j > 0 && E[j - 1].size == s.size && uses[E[j - 1].p] < n) j--; if (j != i) { E.RemoveAt(i); E.Insert(j, s); }
        }
        foreach (var o in MdmInitParamShadowUsage.parameters(m)) if (o.kind == 2) add(o.sym);
        void of(Tu x) {
            if (x.op == 0x577) return; foreach (var o in x.srcs().Concat(x.dsts()).ToList()) switch (o.kind) {
                case 2 or 3: add(o.sym); break; case 5 or 6: if (!o.msym.no) add(o.msym); break;
                case 0xb: if (x.kind == 0x15 && x.op == 0x555) foreach (var s in m.inside(m.u32(o.p + 0x24))) add(s); break;
            }
        }
        foreach (var b in m.blocks()) for (var x = b.first.next; x != b.end; x = x.next) if (x.instr) { if (x.kind == 0x15 && x.op == 0x555) { for (var y = m.tu(m.u32(x.p + 0x3c)); !y.no; y = y.next) if (y.instr) of(y); } else of(x); }
        int N = E.Count, own = E.Count(s => s.cls == 5); var num = new Dictionary<long, int>(); for (int i = 0; i < N; i++) { num[E[i].p] = i; m.w32(E[i].p + 0x40, i); }
        if (N == own) return;
        var X = conflicts(m, E, num); colours(m, E, X, uses, own); m.w32(m.tls + 0xebdc, 1);
    }
    /// <summary>ColoringStackLocals: ComputeLocalLiveness 100d4540 and ComputeLiveOnDef 100d3980: which elements live while another one is written</summary>
    static HashSet<int>[] conflicts(Mem m, List<Sy> E, Dictionary<long, int> num) {
        int slot(Sy s) => num.TryGetValue(s.@base.p, out int n) ? n : -1; var set = new Dictionary<long, int[]>(); long none = m.T(0xec18);
        int[] places(Tu o) { long s = o.kind == 6 ? o.aset : m.u32(o.p + 0x24); if (!set.TryGetValue(s, out var r)) set[s] = r = [.. m.inside(s).Where(v => num.ContainsKey(v.p)).Select(v => num[v.p]).Distinct()]; return r; }
        var blocks = m.blocks().ToList(); var use = new Dictionary<long, HashSet<int>>(); var def = new Dictionary<long, HashSet<int>>(); var kill = new Dictionary<long, HashSet<int>>(); var opens = new Dictionary<long, HashSet<int>>();
        var own = Enumerable.Range(0, E.Count).Where(i => E[i].cls == 5).ToList(); bool fixedOne(Sy s) => none != 0 && m.has(none, s.id);
        foreach (var b in blocks) {
            var U = use[b.p] = []; var D = def[b.p] = []; var K = kill[b.p] = []; if (b == blocks[0]) D.UnionWith(own);
            for (var x = b.first; x != b.end; x = x.next) if (x.instr) {
                void mark(Tu o, bool on) { if (on) o.fl |= 0x20000; else o.fl &= ~0x20000L; }                                       // the first mention in the block; a set carries which of its places that is true for
                void many(Tu o, Func<int, bool> fresh) { var h = places(o).Where(fresh).ToHashSet(); mark(o, h.Count > 0); if (h.Count > 0) opens[o.p] = h; }
                foreach (var o in x.srcs()) if (o.kind == 2) { if (slot(o.sym) is >= 0 and var n && !K.Contains(n)) { U.Add(n); mark(o, !D.Contains(n)); if (!D.Contains(n)) opens[o.p] = [n]; } } else if (o.kind is 6 or 0xb) many(o, i => { if (K.Contains(i)) return false; U.Add(i); return !D.Contains(i); });
                foreach (var o in x.dsts()) if (o.kind == 2) { if (slot(o.sym) is >= 0 and var n) { bool neu = D.Add(n); mark(o, neu); if (neu) opens[o.p] = [n]; if (o.sym.@base == o.sym && !U.Contains(n) && (o.fl & 0x2000) == 0 && !fixedOne(o.sym)) K.Add(n); } } else if (o.kind is 6 or 0xb) many(o, D.Add);
            }
        }
        var In = blocks.ToDictionary(b => b.p, b => new HashSet<int>()); var Out = blocks.ToDictionary(b => b.p, b => new HashSet<int>()); var from = blocks.ToDictionary(b => b.p, b => new HashSet<int>()); var to = blocks.ToDictionary(b => b.p, b => new HashSet<int>(def[b.p]));
        for (bool again = true; again;) { again = false; foreach (var b in Enumerable.Reverse(blocks)) { int n = Out[b.p].Count + In[b.p].Count; foreach (var a in b.to()) Out[b.p].UnionWith(In[a.to.p]); In[b.p].UnionWith(use[b.p]); foreach (int i in Out[b.p]) if (!kill[b.p].Contains(i)) In[b.p].Add(i); again |= n != Out[b.p].Count + In[b.p].Count; } }
        for (bool again = true; again;) { again = false; foreach (var b in blocks) { int n = from[b.p].Count + to[b.p].Count; foreach (var a in b.from()) from[b.p].UnionWith(to[a.from.p]); to[b.p].UnionWith(from[b.p]); again |= n != from[b.p].Count + to[b.p].Count; } }
        var X = E.Select(_ => new HashSet<int>()).ToArray(); foreach (int i in own) foreach (int j in own) if (i != j) X[i].Add(j);
        foreach (var b in blocks) {
            var live = new HashSet<int>(Out[b.p].Where(to[b.p].Contains)); var lost = new HashSet<int>(use[b.p].Where(i => !(In[b.p].Contains(i) && from[b.p].Contains(i)))); var born = new HashSet<int>(def[b.p].Where(i => !from[b.p].Contains(i)));
            bool first(Tu o, int i) => opens.TryGetValue(o.p, out var h) && h.Contains(i);
            void read(Tu o) { if (o.kind == 2) { if (slot(o.sym) is >= 0 and var n && !(lost.Contains(n) && first(o, n))) live.Add(n); } else if (o.kind is 6 or 0xb) foreach (int i in places(o)) if (!(lost.Contains(i) && first(o, i))) live.Add(i); }
            for (var x = b.end.prev; ; x = x.prev) {
                if (x.instr) {
                    if (x.kind == 0xe || x.kind == 0x15 && x.op == 0x555 || x.op == 0x20c) { foreach (var o in x.srcs()) if (o.kind == 2) read(o); else if (o.kind is 6 or 0xb) live.UnionWith(places(o)); foreach (var o in x.dsts()) if (o.kind == 0xb) live.UnionWith(places(o)); }
                    foreach (var o in x.dsts()) if (o.kind == 2) { if (slot(o.sym) is >= 0 and var n) { X[n].UnionWith(live); if ((o.sym.@base == o.sym || born.Contains(n) && first(o, n)) && !fixedOne(o.sym.@base)) live.Remove(n); } } else if (o.kind is 6 or 0xb) { foreach (int i in places(o)) { X[i].UnionWith(live); live.Add(i); } foreach (int i in places(o)) if (born.Contains(i) && first(o, i)) live.Remove(i); }
                    if (x.op == 0x114 && x.src.kind == 3 && slot(x.src.sym) is >= 0 and var k) X[k].UnionWith(live);
                    foreach (var o in x.srcs()) read(o);
                }
                if (x == b.first) break;
            }
        }
        return X;
    }
    /// <summary>ColorStackElements 100e1b40, colorElemental 10052ec0, QSortColors 101884a0, PartitionSortedColors 101e62c0</summary>
    static void colours(Mem m, List<Sy> E, HashSet<int>[] X, Dictionary<long, long> uses, int own) {
        long F = m.func, frame = m.u32(F + 0x4c) is var fa && fa != 0 ? fa : 0x10, total = 0; var C = new List<Colour>(); bool guard = guarded(m); var all = Enumerable.Range(0, E.Count).ToList();
        for (int i = 0; i < E.Count; i++) if (E[i].cls == 5) {
            if ((E[i].ba & 4) != 0) X[i].UnionWith(all); var c = new Colour(); c.conflicts.UnionWith(X[i]); c.members.Add(i); long f = m.u32(E[i].p + 4); c.size = m.u32(f + 0x1c) + 3 & ~3L; c.uses = uses[E[i].p]; c.place = m.i32(f + 0x18); C.Add(c);
        }
        int homes = m.u8(F + 0x9c) != 0 && m.T(0x116b8) == 0 ? own : 0; bool fits(Colour c, int i) => !c.conflicts.Contains(i) && !c.members.Overlaps(X[i]);
        for (int i = 0; i < E.Count; i++) if (E[i].cls != 5) {
            var s = E[i]; if ((s.ba & 4) != 0) X[i].UnionWith(all); long align = 1L << (int)(s.align - 1), f = m.u32(s.p + 4); bool open = false;
            void join(Colour c) { c.members.Add(i); c.conflicts.UnionWith(X[i]); c.uses += uses[s.p]; }
            for (int h = 0; h < homes && !open; h++) if (s.size <= C[h].size && (C[h].place - 8) % align == 0 && !guard && fits(C[h], i)) { m.hit("a variable in a home place"); join(C[h]); open = true; }
            for (int h = C.Count - 1; h >= own && !open; h--) if (s.size <= C[h].size * 2 && fits(C[h], i)) {
                m.hit("two variables share a place"); var c = C[h]; join(c); if (c.size < s.size) { total += (s.size + 15 & ~15L) - c.size; c.size = s.size; } if (guard && f != 0 && buffer(m, f)) c.level = level(m, f); c.align = Math.Max(c.align, Math.Min(align, frame)); open = true;
            }
            if (open) continue; var n = new Colour { size = s.size, align = Math.Min(align, frame) }; join(n); if (guard && f != 0 && buffer(m, f)) n.level = level(m, f); C.Add(n); total += s.size + 15 & ~15L;
        }
        if (total > 0x80 || guard) { m.hit("the places are sorted"); sort(C, own, C.Count - 1); }
        if (total > 0x100 && (m.u32(F + 0xe8) & 0x4000000) != 0 && m.u32(F + 0x74) == 5 && m.u32(F + 0x78) == 5 && m.u32(F + 0x7c) == 5) {
            long keep = m.T(0xdd14), start = 0; int p = -1, q = -1; m.w32(m.tls + 0xdd14, m.u32(F + 0xa4));
            for (int i = own; i < C.Count; i++) { long at = place(m, C[i].size, C[i].align); if (p < 0 && at > 0x80) { p = i; start = at; } if (q < 0 && p >= 0 && at > start + 0x80) q = i; }
            if (p >= 0 && q >= 0) { m.hit("a middle part goes to the end"); var part = C.GetRange(p, q - p); C.RemoveRange(p, q - p); C.AddRange(part); } m.w32(m.tls + 0xdd14, keep);
        }
        m.w32(m.tls + 0x11500, 0);
        for (int k = 0; k < C.Count; k++) {
            long at = k < own ? C[k].place : place(m, C[k].size, C[k].align), r = m.alloc(0x10); m.w32(r, at); m.w32(r + 4, C[k].size); m.w32(r + 0xc, m.T(0x11500)); m.w32(m.tls + 0x11500, r);
            foreach (int i in C[k].members.Order()) {
                var s = E[i]; if (s.cls == 4) { long f = m.u32(s.p + 4); m.w32(f + 0x20, m.u32(f + 0x20) | 0x800); m.w32(f + 0x18, at); } else m.w32(s.p + 0x2c, at);
                s.b9 |= 0x20; long e = m.alloc(8); m.w32(e + 4, s.p); m.w32(e, m.u32(r + 8)); m.w32(r + 8, e);
            }
        }
    }
    static void sort(List<Colour> C, int first, int last) {
        static long worth(Colour c) => c.uses * 1000 / c.size; void swap(int a, int b) => (C[a], C[b]) = (C[b], C[a]);
        while (first < last) {
            swap(first, (first + last) / 2); int k = first; for (int i = first + 1; i <= last; i++) { var p = C[first]; var c = C[i]; if (p.level == c.level ? worth(p) < worth(c) : p.level > c.level) swap(++k, i); }
            swap(first, k); sort(C, first, k - 1); first = k + 1;
        }
    }
}
