using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>NColDetectDuplicateSpills 1017a7c0 (ch16 16.57), the last step of the register allocator: a value that was put on the stack although the same value stands in another named place all the while is read from there</summary>
public static class NColDetectDuplicateSpills {
    /// <summary>a value's own place A and the two places that may stand for it: X, where the next instruction stores the same register, and Y, where the register came from</summary>
    sealed class Pair(Sy a, Sy x, Sy y) { public Sy A = a, X = x, Y = y; }
    static readonly HashSet<long> PLAIN = [0x13b, 0x13c, 0x13d, 0x142, 0x143, 0x15e, 0x15f, 0x326, 0x327, 0x32a, 0x32b, 0x344, 0x345], QUAD = [0x151, 0x33c], SCALAR = [0x154, 0x159, 0x33e, 0x342];
    static bool floats(long t) => (t >> 12 & 0x1f) is 5 || (t >> 12 & 0x1f) is 0xc or 0xd or 0xe && (t & 0xfff) <= 16; static bool place(Tu o) => o.kind is 2 or 6; static bool copies(Tu x) => Grg.copy(x) && x.dst.kind == 1;
    static IEnumerable<Sy> parts(Sy v) { for (; !v.no; v = v.part) yield return v; }

    /// <summary>NColDdsMatchCommonPattern 1017aa90: t puts the register that p has just written into the value's own place</summary>
    static bool own(Tu p, Tu t) {
        if (SCALAR.Contains(t.op) || QUAD.Contains(t.op)) { if (QUAD.Contains(t.op) && !(floats(t.src.type) && floats(t.dst.type)) || (t.type & 0xfff) > 15) return false; } else if (!PLAIN.Contains(t.op)) return false;
        var s = t.src; var d = p.dst; if (s.kind != 1 || t.dst.kind != 2 || d.no || d.kind != 1 || s.sym.no || d.sym.no || Grg.copy(p) && place(p.src) && Fold.once(p.src)) return false; var v = t.dst.sym;
        return d.sym == s.sym && d.phys == s.phys && v == s.sym && v.cls == 4 && (v.b9 & 2) == 0 && v.@base == v && v.part.no && (p.src.no || (p.src.fl & 0x1c00) == 0);
    }
    /// <summary>NColDdsMatchPatternX 1017adf0: the next instruction stores the register into another named place</summary>
    static bool again(Tu p, Tu n) => !(copies(p) && place(p.src) && Fold.once(p.src)) && !n.no && Grg.copy(n) && n.src.kind == 1 && n.dst.kind == 2 && !n.dst.sym.no && n.src.phys == p.dst.phys && n.src.sym == p.dst.sym;
    /// <summary>NColDdsMatchPatternY 1017ad80: the register was loaded from a named place</summary>
    static bool loaded(Tu p) => copies(p) && place(p.src) && !Fold.once(p.src) && p.src.kind == 2 && p.dst.next.no;

    public static void run(Mem m) {
        if (m.T(0xdcf4) == 0) return; var list = new List<Pair>(); var of = new Dictionary<long, Pair>(); var bits = new Dictionary<long, uint>(); var dead = new HashSet<long>(); var spilled = new HashSet<long>(); uint bit(Sy v) => bits.GetValueOrDefault(v.p);
        void strike(Sy v) { if (of.Remove(v.p, out var P)) list.Remove(P); bits.Remove(v.p); dead.Add(v.p); spilled.Remove(v.p); }
        IEnumerable<Sy> behind(Tu o) => o.kind switch { 2 => [o.sym], 6 => m.inside(o.aset), 0xb => m.inside(m.u32(o.p + 0x24)), _ => [] };
        uint read(Tu o) { uint r = 0; foreach (var v in behind(o)) foreach (var s in parts(v.@base)) if (s == v || s.off < v.off + v.size && v.off < s.off + s.size) r |= bit(s); return r; }

        // NColDdsDetermineCandidatePairs 1017a870: a value whose place is written by such stores only
        var p = m.tu(0); foreach (var t in m.list()) {
            if (!t.instr) continue; bool good = false; if (!p.no && p.next == t && own(p, t)) {
                var y = loaded(p) ? p.src.sym : m.sy(0); var n = t.next; while (!n.no && !n.instr) n = n.kind == 0x19 ? m.tu(0) : n.next; var x = again(p, n) ? n.dst.sym : m.sy(0); var A = t.dst.sym; if ((!x.no || !y.no) && !dead.Contains(A.p)) {
                    if (!of.TryGetValue(A.p, out var P)) { m.hit("a value may stand twice on the stack"); list.Insert(0, of[A.p] = new(A, x, y)); good = true; }
                    else { if (P.X != x && P.Y != x) x = m.sy(0); if (P.X != y && P.Y != y) y = m.sy(0); if (!x.no || !y.no) { P.X = x; P.Y = y; good = true; } }
                }
            }
            if (!good && !t.dst.no) foreach (var v in behind(t.dst).ToList()) strike(v); p = t;
        }
        uint one = 1; foreach (var P in list.ToList()) {
            if (!list.Contains(P)) continue; if (one == 0) { m.hit("more than 32 values"); if (list.IndexOf(P) is >= 0 and var i) list.RemoveRange(i, list.Count - i); break; }
            if (!(bit(P.A) == 0 && (P.X.no || bit(P.X) == 0) && (P.Y.no || bit(P.Y) == 0))) { strike(P.A); one <<= 1; continue; }
            foreach (var v in new[] { P.X, P.Y }) if (!v.no) { strike(v); of[v.p] = P; } foreach (var v in new[] { P.A, P.X, P.Y }) if (!v.no) bits[v.p] = bit(v) | one; spilled.Add(P.A.p); one <<= 1;
        }
        if (list.Count == 0) return; m.hit("a value stands twice on the stack");

        // NColDdsCalcGenKill 1017a600, NColDdsPropagateLiveness 1017af90
        var B = m.blocks().ToList(); var gen = new Dictionary<long, uint>(); var kill = new Dictionary<long, uint>(); var into = new Dictionary<long, uint>(); var outOf = new Dictionary<long, uint>();
        foreach (var b in B) { uint g = 0, k = 0; for (var t = b.end.prev; t != b.first; t = t.prev) if (t.instr) { foreach (var o in t.dsts()) { uint w = read(o); k |= w; g &= ~w; } foreach (var o in t.srcs()) g |= read(o); } gen[b.p] = into[b.p] = g; kill[b.p] = k; outOf[b.p] = 0; }
        for (bool more = true; more;) { more = false; foreach (var b in Enumerable.Reverse(B)) { uint o = 0; foreach (var a in b.to()) o |= into[a.to.p]; uint i = o & ~kill[b.p] | into[b.p]; if (i != into[b.p] || o != outOf[b.p]) { into[b.p] = i; outOf[b.p] = o; more = true; } } }

        // NColDdsVerifyLegalRenames 1017a490 with NColDdsIsSafeKill 1017af00: none of the places may be written while another one is still read
        bool safe(Tu t) { var q = t.prev; if (q.no || !q.instr) return false; var r = q.prev; return !r.no && r.instr && own(r, q) && again(r, t) && of.GetValueOrDefault(q.dst.sym.p) is { } P && of.GetValueOrDefault(t.dst.sym.p) == P; }
        foreach (var b in B) {
            uint live = outOf[b.p]; for (var t = b.end.prev; t != b.first; t = t.prev) {
                if (!t.instr) continue; foreach (var o in t.dsts()) {
                    uint w = read(o); if ((live & w) == 0) continue; live &= ~w; if (o.kind == 2 && spilled.Contains(o.sym.p) && t.dst == o || safe(t)) continue; m.hit("one of the places changes too early");
                    foreach (var v in behind(o).ToList()) foreach (var s in parts(o.kind == 2 ? v.@base : v)) strike(s); if (list.Count == 0) return;
                }
                foreach (var o in t.srcs()) live |= read(o);
            }
        }
        // NColDdsRenameCandidates 1017b000
        var legal = list.Select(P => P.A.p).ToHashSet(); Tu other(Tu o) { var P = of[o.sym.p]; var v = P.X.no ? P.Y : P.X; var n = m.make(2, v.cls is >= 3 and <= 6 ? 0x4fc : 0x4fd, o.type); n.sym = v; return n; } bool gone(Tu o) => o.kind == 2 && legal.Contains(o.sym.p);
        foreach (var t in m.list().ToList()) {
            if (!t.instr) continue; if (!t.dst.no && gone(t.dst)) { m.hit("a store of a value that stands elsewhere goes"); t.remove(); continue; }
            foreach (var o in t.srcs().ToList()) if (gone(o)) { m.hit("read from the other place"); m.swapSrc(t, o, other(o)); } foreach (var o in t.dsts().ToList()) if (gone(o)) m.swapDst(t, o, other(o));
        }
    }
}

/// <summary>NColor 10066390 (ch16 16.2), the whole register allocator: every step from the machine instructions of chapter 15 to registers, loads and stores</summary>
public static class NColor {
    /// <summary>a look into the run for ColorWhy, which asks this pass backwards: another order of the lifetimes, and what stands in front of and behind each</summary>
    internal sealed class Look { public Func<List<Life>, List<Life>>? order; public Action<Life>? before, behind; public Action<Life, Region, long, long, long, Sy>? choose; /// <summary>another register than the one chosen: the one the machine code has (ColorWhy.taught)</summary>
        public Func<Life, Region, Sy, Func<Sy, bool>, Sy>? teach; } [ThreadStatic] internal static Look? look;
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Grg.operands(a, b).Concat(FlowGraph.compare(a, b))) yield return s; string used(Mem m) => string.Join(" ", Enumerable.Range(1, 0x16b).Where(i => (m.u8(m.T(0x113f4) + i * 100 + 9) & 0x10) != 0).Select(i => i.ToString("x")));
        if (used(a) is var x && used(b) is var y && x != y) yield return $"registers used: model {x}, real {y}";
        foreach (string t in symbols(a, b)) yield return t;
    }
    /// <summary>what later passes read of every symbol: class, marks, size, place, alignment, and the function's own fields</summary>
    internal static IEnumerable<string> symbols(Mem a, Mem b) {
        string show(Mem m, Sy v) => $"class {v.cls}, marks {v.b9:x} {v.ba:x} {v.bb:x}, size {v.size}, off {v.off}, align {v.align}, place {m.i32(v.p + 0x2c)}, fe {(v.cls is >= 4 and <= 6 && m.u32(v.p + 4) is var f && f != 0 ? m.i32(f + 0x18) : 0)}";
        var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id); foreach (var v in a.symbols()) if (v.cls is >= 3 and <= 6) { if (!B.TryGetValue(v.id, out var w)) yield return $"symbol {v.id} only in the model"; else if (show(a, v) is var x && show(b, w) is var y && x != y) yield return $"symbol {v.id}: model {x}; real {y}"; }
        for (long f = 0x20; f < 0xf0; f += 4) if (f is not (0x2c or 0x30 or 0x68 or 0x74 or 0x78 or 0x7c) && a.u32(a.func + f) != b.u32(b.func + f)) yield return $"function +{f:x}: model {a.u32(a.func + f):x}, real {b.u32(b.func + f):x}";
        foreach (long t in new long[] { 0xdd14, 0xdd18, 0xebdc, 0x116b8, 0x116c0, 0x116c4, 0x11500 }) if (a.T(t) != b.T(t)) yield return $"T+{t:x}: model {a.T(t):x}, real {b.T(t):x}";
    }
    public static void run(Mem m) => rest(m, front(m));
    /// <summary>everything in front of the decisions: lifetimes, ranges, priorities; the order in which the lifetimes are handled</summary>
    internal static List<Life> front(Mem m) {
        void set(long at, long v) => m.w32(m.tls + at, v); void go(Action<Mem> step, params long[] a) { for (int i = 0; i < a.Length; i++) m.arg[i] = a[i]; step(m); } bool optimizing = m.T(0xdcf4) != 0; long f = m.func;
        if (m.T(0x1073c) == 2 && optimizing && m.T(0xdd08) != 0) throw new NotImplementedException("the register allocator with a profile"); foreach (long at in new[] { 0xda24L, 0xf660, 0xf664, 0xf694, 0xf6a4, 0xf6a8, 0xf6ac, 0xf6d4, 0xf6dc, 0xf6e0 }) set(at, 0);
        go(NColZeroSymScratch.run); set(0x1196c, 0); go(NColBlockInfo.run, f); go(NColCanon.run, f); go(NColMdPerFuncInit.run, f); var (M, P, N) = NColInitializeSyms.all(m);
        set(0xf6b8, M); set(0xf640, m.alloc((M + 1) * 0x5c)); set(0xf644, m.alloc((P + 1) * 0xc)); set(0xf668, m.alloc(N * 0x18)); set(0xf66c, m.alloc(N * 0x18)); set(0xf678, m.alloc(N * 4)); set(0xf67c, N); set(0xf6d0, m.alloc(0x5b0));
        go(NColDoLiveness.run, f, M, N); go(NColBuildInfo.run, f, N, M); if (!optimizing) set(0xf688, 0); else { go(NColSubsumption.run, M); go(NColFoldTooCheap.run, M); set(0xf688, m.alloc(N * 4)); go(NColBuildSpillAvoid.run, P); set(0xf6a0, m.alloc(0x5b0)); }
        go(NColPrioritizeCandidates.run, M, N); var order = new List<Life>(); for (long q = m.answer; m.u32(q) != 0; q += 4) order.Add(new(m, m.u32(q))); return order;
    }
    /// <summary>the decisions, and the list written anew; `decide`: only the decisions</summary>
    internal static void rest(Mem m, List<Life> order, bool decide = false) {
        bool optimizing = m.T(0xdcf4) != 0; if (look is { } z) { if (z.order is { } c) order = c(order); foreach (var L in order) { z.before?.Invoke(L); Process.run(L); z.behind?.Invoke(L); } } else foreach (var L in order) Process.run(L); if (decide) return;
        Write.after(m); m.line = 0; m.w32(m.tls + 0xdcbc, 0); Write.aside(m); foreach (var L in order) Write.run(L); Write.leave(m); if (m.T(0xf694) != 0) throw new NotImplementedException("NColAdjustTransferSpills"); if (optimizing) Write.marks(m); NColDetectDuplicateSpills.run(m);
    }
}
