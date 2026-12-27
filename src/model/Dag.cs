using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
namespace model;

/// <summary>an order that has to stay: `to` comes behind `from`. Kinds: 1 value in a register, 2 register written behind a read, 4 written twice, 0x20 store then load, 0x40 load then store, 0x80 store then store, 0x2000 volatile, 0x80000 order of the program</summary>
public sealed class DagEdge { public DagNode from = null!, to = null!; public long kind; public int late, breaks; public override string ToString() => $"{from.number}>{to.number}:{kind:x}/{late}"; }
/// <summary>one tuple of the stretch</summary>
public sealed class DagNode {
    public Tu at; public bool none; public int number, late, unit; public bool reads, writes, point; public readonly List<DagEdge> ins = [], outs = []; public DagNode? before, after;
    public int need, go, loose, height; public long early, first, now; public bool critical, compare, issued;                                                 // for the scheduler
    public override string ToString() => $"{number} {(none ? "-" : at.op.ToString("x"))} late {late} unit {unit}{(reads ? " r" : "")}{(writes ? " w" : "")}{(point ? " point" : "")} in [{string.Join(" ", ins)}] out [{string.Join(" ", outs)}]";
}

/// <summary>DagBuildGraph 100e29e0: which instructions of a stretch have to keep their order. Asked by the scheduler and by the passes that join equal ends and beginnings of ways</summary>
public sealed class Dag {
    const int REG = 1, SYM = 2, INDIR = 6, REGS = 0xa, SETS = 0xb;
    public readonly Mem m; public readonly List<DagNode> nodes = []; readonly bool timed; readonly Sy flags; readonly long tail; DagNode last, shaky = null!;
    // what was read and written since the last control point, the newest at the end
    readonly List<(Sy v, DagNode n)> R = [], W = []; readonly List<(Tu o, DagNode n)> MR = [], MW = [];

    public Dag(Mem m, Tu first, Tu end, bool timed) {
        this.m = m; this.timed = timed; m.hit(timed ? "dag: for the scheduler" : "dag: for the joins"); flags = register(0x161); tail = end.next.p; last = add(m.tu(0), true); last.point = true;
        for (var t = first; t.p != tail; t = t.next) enter(t);
        control(add(m.tu(0), true));
    }
    Sy register(long n) => m.sy(m.T(0x113f4) + n * 100);
    DagNode add(Tu t, bool none = false) { var n = new DagNode { at = t, none = none, number = nodes.Count }; nodes.Add(n); return n; }
    static DagEdge? find(DagNode a, DagNode b) => b.ins.FirstOrDefault(e => e.from == a);
    static DagEdge make(DagNode a, DagNode b, long kind) { var e = new DagEdge { from = a, to = b, kind = kind }; a.outs.Add(e); b.ins.Add(e); return e; }
    /// <summary>DagMakeOrUpdateDep 100e4dc0: one edge for each pair, with all its reasons</summary>
    static DagEdge dep(DagNode a, DagNode b, long kind) { if (find(a, b) is { } e) { e.kind |= kind; return e; } return make(a, b, kind); }
    /// <summary>DagMakeControlPoint 100e1710: nothing passes this tuple. Asked is the last control point for two labels in a row (100e1858, 10299311)</summary>
    void control(DagNode n) {
        for (int i = last.number; i < nodes.Count; i++) if (nodes[i].outs.Count == 0 && nodes[i] != n) make(nodes[i], n, 0x80000);
        if (!n.none && n.at.kind == 0x1a && !last.none && last.at.kind == 0x1a) dep(last, n, 0x80000);
        last = n; n.point = true; R.Clear(); W.Clear(); MR.Clear(); MW.Clear();
    }
    static bool bare(Tu o) => o.kind == SYM || o.kind == REG && (o.phys.no || o.phys.cls == 2);
    static bool fixedreg(Tu o) => o.kind == REG && !o.phys.no && o.phys.cls != 2;
    /// <summary>a variable of the stack nothing else can reach: compared by its place, not by alias sets</summary>
    bool local(Tu o) => o.sym.cls is 3 or 4 or 5 && (o.sym.b9 & 2) == 0 && (m.T(0xebdc) == 0 || !m.sharers(o.sym).Any(v => (v.b9 & 2) != 0));
    static bool control(Tu t) => t.kind switch { 0xf or 0x11 or 0x13 or 0x15 or 0x17 or 0x18 or 0x19 => true, 0x14 => t.op != 0x58f && t.op != 0x577, 0x1a => t.op != 0x577, 0x16 => t.op != 0x59e, _ => false };        // 0x59e is no control point unless it is an annotation (Tuple::IsAnnotation): never met

    void enter(Tu t) {
        var n = add(t); if (t.instr) { n.reads = t.srcs().Any(o => o.kind is SYM or INDIR); n.writes = t.dsts().Any(o => o.kind is SYM or INDIR); if (timed) { n.unit = unit(t); n.late = latency(t); } }
        if (control(t)) control(n);                                                  // its own operands count for what follows: the flags a jump reads
        long frame = m.u32(m.func + 0x58); var d0 = t.instr ? t.dst : m.tu(0);
        if (t.op == 0x51b || t.instr && (!d0.no && d0.kind == REG && !d0.phys.no && d0.phys.cls == 1 && frame != 0 && d0.phys.id == frame || t.op is 0xfa or 0x1f or 0x29a)) { m.hit("dag: a tuple nothing passes"); control(n); return; }
        if (!t.instr) return;
        if (independent(t)) m.hit("dag: the sources do not matter"); else foreach (var o in t.srcs()) {
            if (fixedreg(o)) value(o.phys, n); else if (o.kind == REGS) foreach (long r in m.members(m.u32(o.p + 0x24))) value(register(r), n);
            else if (bare(o) && local(o)) stack(o.sym, n, 0x20); else if (bare(o) || o.kind is INDIR or SETS) stores(o, n, 0x20, false);
        }
        foreach (var o in t.dsts()) {
            if (fixedreg(o)) { if (!dead(o, t)) output(o.phys, n); anti(o.phys, n); }
            else if (o.kind == REGS) { var S = m.members(m.u32(o.p + 0x24)).Select(register).ToList(); foreach (var r in S) output(r, n); foreach (var r in S) anti(r, n); }
            else if (bare(o) && local(o)) { stack(o.sym, n, 0x80); anti(o.sym, n, 0x40); }
            else if (bare(o) || o.kind is INDIR or SETS) { stores(o, n, 0x80, true); loads(o, n); }
        }
        if (t.op is 0x18 or 0x4f0 or 0x3eb or 0x4f2 or 0x4f3) control(n);
        bool vol = false;
        foreach (var (L, V, M) in new[] { (t.srcs(), R, MR), (t.dsts(), W, MW) }) foreach (var o in L) {
            if (fixedreg(o)) { V.Add((o.phys, n)); continue; }
            if (o.kind == REGS) { foreach (long r in m.members(m.u32(o.p + 0x24))) V.Add((register(r), n)); continue; }
            if (bare(o) || o.kind == INDIR) vol |= (o.fl & 0x100) != 0;
            if (bare(o)) { if (Alias.lodger(o.sym) && anchor(o) is { no: false } b) R.Add((b, n)); if (local(o)) { V.Add((o.sym, n)); continue; } }
            if (bare(o) || o.kind is INDIR or SETS) M.Add((o, n));
        }
        if (n.ins.Count == 0) make(last, n, 0x80000);
        if (vol) { m.hit("dag: volatile"); if (shaky != null) dep(shaky, n, 0x2000); shaky = n; }
    }
    /// <summary>the result does not depend on what the sources hold: `xor r,r` and the like, `or r,-1`</summary>
    bool independent(Tu t) {
        if (t.op is not (0x16d or 0x2b5 or 0x2b6 or 0x2b7 or 0x3e8 or 0x3e9)) return false; Tu a = t.src, b = a.next; if (a.kind != REG) return false;
        if (t.op == 0x16d) { if (b.kind != 7) return false; ulong mask = b.size >= 8 ? ulong.MaxValue : (1UL << (int)(8 * b.size)) - 1; return (unchecked((ulong)b.val) & mask) == mask; }
        return b.kind == REG && a.phys == b.phys && a.phys.p != m.T(0xdf34);
    }
    IEnumerable<(Sy v, DagNode n)> newest(List<(Sy v, DagNode n)> L) { for (int i = L.Count - 1; i >= 0; i--) yield return L[i]; }
    /// <summary>a register read: behind the last write of all of it and the partial ones since</summary>
    void value(Sy r, DagNode n) { foreach (var (v, w) in newest(W)) if (m.overlaps(v, r)) { var e = dep(w, n, 1); int late = w.late + address(w.at, r, n.at); if (timed && late > w.late) m.hit("dag: one cycle more for an address"); if (w.at.op == 0x517) e.late = 0; else if (late > e.late) e.late = late; if (m.covers(v, r)) break; } }
    /// <summary>a register written: behind the writes and the reads of it; the flags behind every writer</summary>
    void output(Sy r, DagNode n) {
        int late = (int)(m.glob(0x1000648c + 2 * (m.T(0x11c48) & 0xffff)) & 0xffff);
        foreach (var (v, w) in newest(W)) if (m.overlaps(v, r)) { var e = dep(w, n, 4); if (late > e.late) e.late = late; if (r.@base != flags && m.covers(v, r)) break; }
    }
    void anti(Sy r, DagNode n, long kind = 2) { foreach (var (v, w) in newest(R)) if (m.overlaps(v, r)) dep(w, n, kind); }
    /// <summary>DagChkSymDefs 100e5020 for a variable of the stack</summary>
    void stack(Sy v, DagNode n, long kind) { foreach (var (x, w) in newest(W)) if (m.overlaps(x, v)) { var e = dep(w, n, kind); if (kind == 0x20) e.late = 1; if (m.covers(x, v)) break; } }
    static bool secret(Tu o) => o.kind == SETS && (o.fl & 0x100) != 0;
    /// <summary>ItfInterfVolatileFilter 100e4d70: the set of a volatile access meets an ordinary place only when its tuple really has a volatile operand on that side</summary>
    static bool passes(Tu a, Tu by, Tu b, Tu of) => secret(a) == secret(b) || (secret(a) ? by.srcs() : of.dsts()).Any(o => o.isvolatile);
    /// <summary>DagChkMemrefDefs 100e1450: memory against the stores in front, by the alias sets alone</summary>
    void stores(Tu o, DagNode n, long kind, bool written) {
        if (o.kind == INDIR && o.aset == 2) return;
        for (int i = MW.Count - 1; i >= 0; i--) {
            var (w, by) = MW[i]; bool pass = passes(w, by.at, o, n.at);
            if (o.kind == SYM && pass && w.covers(o)) { dep(by, n, kind); return; }
            if ((w.fl & 0x2000) != 0 && !(o.kind == INDIR && o.aset == 3) || pass && w.meets(o)) dep(by, n, kind);
        }
    }
    void loads(Tu o, DagNode n) { for (int i = MR.Count - 1; i >= 0; i--) { var (r, by) = MR[i]; if ((o.fl & 0x2000) != 0 && !(r.kind == INDIR && r.aset == 3) || passes(r, by.at, o, n.at) && r.meets(o)) dep(by, n, 0x40); } }
    /// <summary>SchmdPseudoCCDef 100e51c0: are the flags this tuple leaves written again before anything reads them?</summary>
    bool dead(Tu d, Tu t) {
        if (d.phys != flags || d.sym != flags) return false; bool any(IEnumerable<Tu> L) => L.Any(o => o.kind == REG && !o.phys.no && o.phys.@base == flags);
        for (var x = t.next; !x.no && x.p != tail && x.instr && x.kind != 0x11; x = x.next) { if (any(x.srcs())) return false; if (any(x.dsts())) return true; }
        return false;
    }
    /// <summary>get_local_base_reg 100c3d80: the register a variable of the stack is reached with</summary>
    Sy anchor(Tu o) {
        var v = o.op == 0x4fc ? o.sym : o.msym; long at = (o.op == 0x4fc ? 0 : o.disp) + v.off, f = m.func, fe = m.u32(v.@base.p + 4); static bool near(long x) => x is >= -128 and <= 127;
        var r = m.sy(m.u32(f + (v.cls == 5 || fe != 0 && (m.u8(fe + 0x42) & 0x80) != 0 ? 0x78 : 0x74)));
        if (m.u32(f + 0x58) is var frame && frame != 0) m.hit("dag: frame register"); if (frame != 0) return !near(at) || near(at - m.i32(f + 0x50)) ? register(frame) : r;
        if ((m.u32(f + 0xe4) & 0x80000) == 0 && (m.u32(f + 0xe8) & 0x4000000) != 0 && (m.u8(f + 0x5c) & 1) == 0 && r != register(6) && !near(at) && near(at - m.i32(f + 0xc0))) return register(6);
        return r;
    }

    // ---- the processor (chapter 20)
    /// <summary>SchmdAgiStall 100e46d0: one cycle more when the value is used as an address, or rsp by push and pop</summary>
    int address(Tu from, Sy r, Tu to) {
            foreach (var L in new[] { to.srcs().FirstOrDefault(o => o.kind is 6 or 5), to.srcs().Any(o => o.kind is 6 or 5) ? null : to.dsts().FirstOrDefault(o => o.kind == 6) }) if (L is { } o) return !o.index.no && o.index.phys == r || !o.@base.no && o.@base.kind == REG && o.@base.phys == r ? 1 : 0;
            static bool push(long op) => op is 0x1fd or 0x1d4 or 0x81 or 0x80; return r == register(5) && !push(from.op) && push(to.op) ? 1 : 0;
    }
    long row(long op, int column) => op is > 0 and < 0x4f5 ? m.u32(m.T(0x11cb4) + op * 12 + 4 * column) : 0;
    /// <summary>SchmdInstrFuncUnitID 100e47b0: the first of the five units that can do it</summary>
    int unit(Tu t) { long can = row(t.op, 2); if (t.op is > 0 and < 0x4f5) for (int i = 0; i < 5; i++) if ((m.glob(0x10016338 + (m.T(0x11c48) & 0xffff) * 0x14 + 4 * i) & can) != 0) return i; return 0; }
    /// <summary>SchmdHasMemoryAccesses 100e4d10</summary>
    static int memory(IEnumerable<Tu> L) => L.Any(o => o.kind is 6 or 3 or 4 or 2) ? 1 : 0;
    /// <summary>SchmdDagLatency 100e4820, SchmdLatencyCallbacks 100e4a70: after how many cycles the result is there</summary>
    public int latency(Tu t) {
        long w = row(t.op, 0); int r = memory(t.srcs()), d = memory(t.dsts()), size = (int)t.size;
        if ((w & 0x10000) == 0) return unchecked((sbyte)(w & 0xff)) + 1 + ((r | d) != 0 ? unchecked((sbyte)(w >> 8 & 0xff)) : 0);
        Tu a = t.src; return 1 + t.op switch {
            0x7e or 0x7f or 0x129 or 0x12a or 0x12b or 0x13b => r != 0 ? 4 : d != 0 ? 3 : 1,
            0x114 => t.dst.size == 2 ? 4 : 3,
            0xf4 or 0xf5 or 0xf6 or 0x163 or 0x4f6 or 0x4f7 or 0x4f8 => size is 1 or 4 ? 3 * (r + 1) : 3 * r + (size == 2 ? 4 : 5),
            0x76 => 8 * size + 8, 0xf3 => 8 * size + 10 + r, 0x10 => r == 0 ? 11 : size == 2 ? 14 : 13,
            0x12 or 0x13 or 0x14 or 0x15 => d == 0 ? t.op == 0x12 ? 1 : 2 : (t.op == 0x12 ? 0 : 1) + (a.kind == 7 ? 4 : 8),
            0x13d or 0x141 or 0x327 => 2 * r + d + 2, 0x13c or 0x142 or 0x326 or 0x32a => d + 2,
            0x13e => d != 0 ? 2 : a.kind == REG && a.cls is 1 or 2 && a.kind == REG ? 9 : 4,
            0x143 or 0x15e or 0x15f or 0x32b or 0x344 or 0x345 => 5 * r + 2 * d + 2,
            0x145 or 0x148 or 0x32d or 0x32e or 0x330 or 0x332 or 0x334 => 2 * r + 2,
            0x154 or 0x155 or 0x159 or 0x15a or 0x33e or 0x33f or 0x342 or 0x343 => r + 2,
            0x158 => t.dst.kind == REG && (m.glob(0x10001a40 + 4 * t.dst.phys.id) & 2) != 0 ? a.kind != REG ? 10 : 8 : 4,
            0x200 or 0x203 => a.kind != 7 ? d + 6 : (a.val & 0xff) == 1 ? 3 * d + 1 : d + 7,
            _ => throw new NotImplementedException($"latency of {t.op:x}")
        };
    }

    // ---- against the running compiler
    static readonly ConditionalWeakTable<Mem, Dag> built = [];
    public static void keep(Mem m, Dag g) => built.AddOrUpdate(m, g);
    public static Dag? of(Mem m) => built.TryGetValue(m, out var g) ? g : null;
    /// <summary>the compiler's own graph as text, one line for each node, written like the model's</summary>
    public static List<string> real(Mem m, long graph) {
        var N = new List<long>(); for (long x = m.u32(graph); x != 0; x = m.u32(x)) N.Add(x); long number(long x) => m.u32(x + 0x3a) & 0xffff;
        IEnumerable<string> edges(long e, int next) { for (; e != 0; e = m.u32(e + next)) yield return $"{number(m.u32(e + 8))}>{number(m.u32(e + 0xc))}:{m.u32(e + 0x10):x}/{m.u32(e + 0x14) & 0xffff}"; }
        return N.Select(x => { long f = m.u8(x + 0x40), t = m.u32(x + 0x1c); return $"{number(x)} {(t == 0 ? "-" : m.tu(t).op.ToString("x"))} late {m.u32(x + 0x3c) & 0xffff} unit {m.u32(x + 0x3e) & 0xffff}{((f & 4) != 0 ? " r" : "")}{((f & 8) != 0 ? " w" : "")}{((f & 0x20) != 0 ? " point" : "")} in [{string.Join(" ", edges(m.u32(x + 8), 4))}] out [{string.Join(" ", edges(m.u32(x + 0xc), 0))}]"; }).ToList();
    }
}
public static class DagBuildGraph {
    public static IEnumerable<string> check(Mem a, Mem b) {
        if (Dag.of(a) is not { } g) { yield return "no graph"; yield break; } var X = g.nodes.Select(n => n.ToString()).ToList(); var Y = Dag.real(b, a.arg[0]);
        if (X.Count != Y.Count) yield return $"nodes: model {X.Count}, real {Y.Count}"; for (int i = 0; i < Math.Min(X.Count, Y.Count); i++) if (X[i] != Y[i]) yield return $"node: model {X[i]} | real {Y[i]}";
    }
    public static void run(Mem m) => Dag.keep(m, new Dag(m, m.tu(m.arg[1]), m.tu(m.arg[2]), m.T(0xda78) == m.at(0x100e47b0)));
}
