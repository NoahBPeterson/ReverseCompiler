using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>SymPromoteTmpvar 1008f830: a temporary becomes a local variable without a name, with a record of the front end and (`alone`) an alias set of its own</summary>
public static class Promoted {
    public static void variable(Mem m, Sy v, bool alone) {
        var s = v.@base; long n = m.alloc(0x80), log = s.align - 1; bool must = (s.bb & 0x10) != 0; m.w8(n + 0x34, 1); m.w8(n + 0x35, 0x26); m.w32(n + 0x1c, s.size); m.w32(n + 0x20, 0x2000); m.w8(n + 0x3f, 2); m.w8(n + 0x40, log << 4); m.w8(n + 0x42, must ? 0x20 : 0); m.w32(n + 0x28, m.key());
        m.w32(n + 0x18, StkStackAlloc.place(m, s.size, 1L << (int)Math.Min(log, 3))); long at = m.tls + 0x858 + (m.u32(n + 0x28) & 0x3ff) * 4, e = m.alloc(0x14); m.w32(e, m.u32(at)); m.w32(e + 4, n); m.w32(e + 8, s.p); m.w32(at, e);
        for (var p = s; !p.no; p = p.part) { p.cls = 4; m.w32(p.p + 4, n); m.put(m.u32(m.T(0x11534) + 0x40), p.id); } if (alone) m.w32(e + 0xc, set(m, s));
    }
    /// <summary>ItfAddPasForTmpVar 10103220: one of the alias sets kept back for such variables; when all are taken the first one is used again</summary>
    internal static long set(Mem m, Sy s) {
        long n = choose(m, s), fe = m.u32(s.p + 4), at = m.tls + 0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4, e = m.u32(at); while (e != 0 && m.u32(e + 4) != fe) e = m.u32(e);
        if (e == 0) { e = m.alloc(0x14); m.w32(e, m.u32(at)); m.w32(e + 4, fe); m.w32(at, e); } m.w32(e + 0xc, n); return n; // SSSetPASIndex 1005e880
    }
    static long choose(Mem m, Sy s) {
        if (m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0) return 1; long first = m.T(0xeca4), end = m.T(0xec48), lists = m.T(0xebf0), bits = m.T(0xebf4);
        for (long k = first; k < end; k++) for (long c = m.u32(lists + k * 4); c != 0; c = m.u32(c)) if (m.u32(c + 4) == s.p) return k;
        if (m.T(0xecac) >= end) { m.hit("the reserve of alias sets begins again"); m.w32(m.tls + 0xecac, first); m.w32(m.tls + 0xecb0, m.T(0xeca8)); } long n = m.T(0xecac), bit = m.T(0xecb0); m.w32(m.tls + 0xecac, n + 1); m.w32(m.tls + 0xecb0, bit + 1);
        bool there = false; for (long c = m.u32(lists + n * 4); c != 0; c = m.u32(c)) there |= m.u32(c + 4) == s.p; if (!there && s.cls is not (0xa or 0xb)) { long c = m.alloc(8); m.w32(c, m.u32(lists + n * 4)); m.w32(c + 4, s.p); m.w32(lists + n * 4, c); }
        if (m.u32(bits + n * 4) == 0) { long size = m.T(0xec50), v = m.alloc(8), w = m.alloc((size + 63 >> 6) * 8); m.w32(v, w); m.w32(v + 4, size << 8 | 1); m.w32(bits + n * 4, v); } { long w = m.u32(m.u32(bits + n * 4)) + (bit >> 5) * 4; m.w32(w, m.u32(w) | 1L << (int)(bit & 31)); } return n;
    }
}

/// <summary>Vectorize 101637f0 for functions in which no loop is vectorized: counted loops are taken apart into a DO and written anew. What remains of it: all calculations stand directly in front of what reads them, a limit that is calculated has one variable
/// for the guard and the end, arithmetic of char and short in the innermost loops is as wide as its result, and nobody knows any more where a value was set</summary>
public sealed partial class Vectorize(Mem m) {
    public const long at = 0x101637f0; const long COPY = 0x510, LOAD = 0x512, CONVERT = 0x514, PHI = 0x529, ADD = 0x52c, SUB = 0x52d, MUL = 0x52e, DIV = 0x534, COMPARE = 0x53d, DO = 0x1f;
    static readonly long[] INVERSE = [0, 2, 1, 6, 5, 4, 3, 0xa, 9, 8, 7]; readonly Tu none = m.tu(0);
    /// <summary>a loop as DO: what is kept of its control</summary>
    sealed class Do {
        public required Lp l; public required Tu at; public bool guard, novector, bad; public Do? outer; public List<Do> inner = []; public Tu start = null!, limit = null!, step = null!, i = null!, now = null!, from = null!, until = null!, before = null!, stepped = null!, tested = null!; public Tu? guardUntil, guarded;
        public long cc, bit5, type, wide; public Tu lineStep = null!, lineGuard = null!, lineEnd = null!; public SortedDictionary<(long, long), (Tu load, List<(Tu by, Tu use)> readers)> taken = []; public int seconds, level;
        public bool made, vectors, apart; public Tu? less, count, width; public int more; public long vector; public Tu? lanes, original, entry; public List<Tu> adds = []; public Tu? target; public HashSet<long> enters = [], leaves = []; public List<Co>? low, high; public List<Row> rows = []; public bool exact; public Dictionary<Row, Reach> reach = []; public List<(Row, Row)> pairs = [];
    }
    readonly List<Do> all = []; readonly HashSet<long> counters = []; readonly Dictionary<long, Do> piece = []; readonly Dictionary<long, Do?> owner = []; readonly Dictionary<long, int> part = [];
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.loops(a, b);
    public static void run(Mem m) => new Vectorize(m).go();

    void go() {
        long fe = m.u32(m.func), par = m.u32(fe + 0xb2); if (par != 0 && m.u32(par + 4) != 0 && m.text(m.u32(fe + 4)).Contains("par")) return; m.w8(m.tls + 0xf5b5, 0);
        sort(); foreach (var x in m.list()) m.w8(x.p + 0x24, 0); walk(new Lp(m, m.u32(m.func + 0xc)), make); if (all.Count > 0) { nest(); } sort();
        if (all.Count > 0) { statements(); if (depend()) foreach (var d in all.Where(d => d.outer is null).ToList()) decide(d); foreach (var d in all) back(d); }
        foreach (var b in m.blocks()) { b.fl &= ~4L; }
        foreach (var x in m.list().ToList()) { if (!x.instr) continue; m.w32(x.p + 0x2c, 0); m.w32(x.p + 0x14, 0); m.w8(x.p + 0x24, 0); foreach (var o in x.dsts().Concat(x.srcs())) m.w32(o.p + 0x18, 0); if (x.op == PHI) x.remove(); }
        m.w8(m.tls + 0xf5d5, 0); GoptRebuildFlowGraph.again(m);
    }
    static void walk(Lp first, Action<Lp> what) { foreach (var l in first.row().ToList()) { walk(l.child, what); what(l); } }
    /// <summary>VNF_UntangleAndSortSDSUTrees 100b7390: every tree in one piece directly in front of its root, the tree of the last operand first; for a jump only what its comparison needs. What hangs in a DO is not in the list</summary>
    void sort() {
        for (var x = m.first; !x.no;) { var n = x.next; if (x.instr && !piece.ContainsKey(x.p) && !x.dsts().Any(Ssa.once)) { if (x.kind != 0x11) { x.front(); n = x.next; } else if (x.src.next is { no: false } c && Ssa.once(c)) c.sym.def.front(); } x = n; }
    }

    // ---------------------------------------------------------------- loop -> DO
    /// <summary>what is needed at the start of a block, without the counter</summary>
    HashSet<long> live(Bl b, Tu iv) { long s = b.no ? 0 : m.u32(b.p + 0x2c); var L = s == 0 ? [] : m.members(s).ToHashSet(); L.Remove(iv.sym.id); return L; }
    static bool asks(Tu x) => SsaSearchCmovs.asks(x);
    static Tu guardOf(Lp l) => l.pad.from().First().from.end.prev;
    /// <summary>VNF_AnalyzeAndCreateDoLoops 10087490</summary>
    void make(Lp l) {
        var B = l.before.no ? l.head.prev : l.before; bool novector = false; for (var x = B.end.prev; x != B.first && x.kind != 0xe;) { var p = x.prev; if (x.op is >= 0x5b0 and <= 0x5b5) { m.hit("hint for a loop"); novector |= x.op == 0x5b3; x.remove(); } x = p; }
        bool guard = (l.fl & 2) != 0; if (guard && (m.u32(m.func + 0xe4) & 0x4a00000) == 0) factor(l); var L = new Lur(m, l, true); int why = enters(l, L); m.hit($"DO: {why:x}"); if (why != 0) return;
        Tu G = guard ? guardOf(l) : none, P = guard ? G.prev.prev : l.before.end.prev, e = l.tail.end.prev, iv = L.phi!.dst; var d = new Do { l = l, enters = live(l.head, iv), leaves = live(l.sink.next, iv), at = m.make(DO, 0x556, m.glob(0x103f3874)), guard = guard, novector = novector }; d.at.after(P);
        d.start = L.start!; if (Ssa.once(d.start)) { m.hit("a calculated start becomes a variable"); GoptRebuildHashTable.plain(m, d.start.sym.def); d.start.kind = 2; d.start.op = 0x4fc; } if (d.start.kind is 1 or 2) m.w32(d.start.p + 0x18, L.outer!.p); d.limit = L.limit!; if (Ssa.once(d.limit)) { m.hit("a calculated limit becomes a variable"); GoptRebuildHashTable.plain(m, d.limit.sym.def); d.limit.kind = 2; d.limit.op = 0x4fc; } d.step = L.step!;
        d.i = iv; counters.Add(iv.p); d.now = m.copy(L.copyAt!.dst); d.from = m.copy(L.phi.srcs().First(o => L.outer!.no || Ssa.link(o) == L.outer)); L.phi.remove(); owns(iv);
        // whose value is the counter behind the loop: the DO's (a loop around it looks at that)
        void owns(Tu o) => m.w32(o.p + 0x18, d.at.p);
        if (!guard) owns(L.copyAt.dst); else {
            var F = G.label().next; while (F.kind != 0x19 && !(F.op == PHI && F.dst.sym.@base == iv.sym.@base)) F = F.next;                                                            // VNF_FindFinalPhi 10086ef0
            if (F.kind != 0x19) {
                Tu first = none; int n = 0; foreach (var o in F.srcs()) { n++; if (m.u32(Ssa.link(o).p + 0x14) >> 2 == m.u32(L.outer!.p + 0x14) >> 2) first = o; }
                if (n == 2) { m.hit("the join behind the loop belongs to the DO"); owns(F.dst); F.cut(); } else { m.hit("the join behind the loop loses a value"); if (!first.no) F.drop(first); owns(L.copyAt.dst); }
            }
        }
        if (guard) {
            var K = Ssa.once(G.src.next) ? G.src.next.sym.def : throw new InvalidOperationException("the compiler stops here: a guard without a comparison"); var (a, _, _, _) = match(K, iv.sym); d.guarded = m.copy(K.dst); d.guardUntil = m.copy(a ? K.src.next : K.src); delete(K.src); d.lineGuard = G; K.cut(); G.unhook(); G.cut();
        }
        d.cc = e.cc & 0x1f; d.bit5 = e.cc & 0x20; d.stepped = m.copy(L.stepAt!.dst); var C = L.test!; d.tested = m.copy(C.dst); d.before = L.stepAt.prev; d.lineStep = L.copyAt; d.lineEnd = e; delete(L.stepAt.dst); d.type = C.type; var (left, right, c1, c2) = match(C, iv.sym); Tu one = C.src, two = one.next;
        if (left) { d.wide = one.type; d.until = m.copy(two); } else { m.hit("the counter stands on the right"); d.wide = two.type; d.until = m.copy(one); d.cc = INVERSE[d.cc]; } if (c1 || c2) { if (left) delete(one); if (right) delete(two); } L.copyAt.cut(); C.cut(); e.unhook(); e.cut(); all.Add(d);
        foreach (var b in new[] { l.pad, l.sink }.Concat(L.blocks())) { piece.TryAdd(b.first.p, d); foreach (var x in b.list()) piece.TryAdd(x.p, d); }
    }
    /// <summary>VNF_MatchSrcs 10087340: is the counter one of the two, perhaps converted?</summary>
    static (bool left, bool right, bool cleft, bool cright) match(Tu k, Sy v) {
        bool plain(Tu o) => o.kind == 2 && o.sym.@base == v.@base; bool turned(Tu o) => Ssa.once(o) && o.sym.def.op == CONVERT && plain(o.sym.def.src); Tu a = k.src, b = a.next; return (plain(a) || turned(a), plain(b) || turned(b), turned(a), turned(b));
    }
    /// <summary>VNF_DeleteExpressionTree 100873f0</summary>
    static void delete(Tu o) { if (!Ssa.once(o)) return; var x = o.sym.def; foreach (var s in x.srcs().ToList()) delete(s); x.cut(); }
    /// <summary>VNF_CanEnterDoLoopForm 10087d90: 0 or the compiler's number of the reason</summary>
    int enters(Lp l, Lur L) {
        if (l.before.no || !l.before.from().Any() || !l.pad.no && !l.pad.from().Any()) return 0x10; bool guard = (l.fl & 2) != 0; if (guard && !asks(guardOf(l))) return 8; var b = l.tail.end.prev; if (!L.canonical(b, false)) return 7; var C = L.compare(b); if (C.no || b.prev != C) return 6;
        int why = L.linear(C); if (why != 0) return why; L.reductions(); if (L.exits().Count > 1) return 9; if (m.blockOf(L.phi!) != l.head) return 0x17;
        for (var x = l.head.first; ; x = x.next) { if (x.op == 0x54f) return 0x26; if (x.instr && !Lur.admits(x)) { if (x.op == 0x579) return 0x27; if (x.kind is not (0xe or DO or 0x12) && !(x.op == CONVERT && x.src.cls == 5 && x.cls is >= 1 and <= 4)) return 0x25; } if (x == l.tail.end || x.next.no) break; }
        if (guard) { var c = guardOf(l).src.next; if (!Ssa.once(c)) return 0x11; var (p, q, _, _) = match(c.sym.def, L.iv!.sym); if (!p && !q) return 0x11; } if (l.sink.no) return 0x12; if (L.iv!.kind == 2 && !L.iv.sym.@base.part.no) return 0x1b; return 0;
    }
    /// <summary>VNF_FactorUpperBound 10079580: a limit that is calculated in front of the loop and again at its end, the same both times, gets one variable</summary>
    void factor(Lp l) {
        Tu b = l.tail.end.prev; if (!asks(b)) return; var g = guardOf(l); if (!asks(g) || m.u32(b.p + 0x3c) is 0 or 1) return; Tu C = m.tu(m.u32(m.u32(b.p + 0x3c) + 0x10)), G = g.prev; var L = new Lur(m, l, true); var E = new Expr(m);
        foreach (var s in C.srcs().ToList()) {
            if (!Ssa.once(s) || !L.invariant(s.sym.def)) continue; var u = G.srcs().FirstOrDefault(o => Ssa.once(o) && E.same(o.sym.def, s.sym.def)); if (u is null) { m.hit("the guard has no such limit"); continue; } m.hit("one variable for a calculated limit");
            var V = m.variable(u.type); Promoted.variable(m, V.sym, true); var x = m.ins(COPY, u.type, V, G, m.copy(u)); x.line = m.line; long n = m.T(0x114dc) + 1; m.w32(m.tls + 0x114dc, n); m.w32(x.dst.p + 0x14, n << 2 | 2); m.w32(x.dst.p + 0x18, x.p);
            Tu read() { var o = m.copy(x.dst); m.w32(o.p + 0x14, 0); m.w32(o.p + 0x18, x.dst.p); return o; } G.replace(u, read()); delete(s); C.replace(s, read());
        }
    }

    // ---------------------------------------------------------------- order and numbers
    /// <summary>VNF_ConstructDoLoopGraph 10163790: which DO stands in which; whose are the blocks</summary>
    void nest() {
        foreach (var d in all) { if (piece.TryGetValue(d.at.p, out var o) && o != d) { d.outer = o; o.inner.Add(d); } }
        foreach (var x in m.list()) owner[x.p] = null; foreach (var d in Enumerable.Reverse(all)) { foreach (var b in new Lur(m, d.l, true).blocks()) foreach (var x in b.list().Prepend(b.first)) owner[x.p] = d; }
        foreach (var x in m.list()) if (piece.TryGetValue(x.p, out var d)) { var b = m.blockOf(x); owner[x.p] = b == d.l.pad || b == d.l.sink ? d.outer : d; }
    }
    /// <summary>VNF_InitStmtForm 101065a0: every statement a part of its own; it ends behind a call, a jump, or what sets no temporary</summary>
    void statements() {
        int n = 0; bool st = false, phi = false, other = false; void cut() => n++;
        foreach (var x in m.list()) {
            if (x.kind == 0x19) { n++; st = phi = other = false; part[x.p] = n; continue; }
            if (!x.instr && x.kind != DO) { if (other && x.kind == 0x16 || phi || st) cut(); other = true; st = phi = false; part[x.p] = n; continue; }
            if (x.op == PHI) { if (st || other) cut(); phi = true; st = other = false; part[x.p] = n; continue; }
            if (phi || other) cut(); st = true; phi = other = false; part[x.p] = n; bool ends = x.kind is 0xe or 0xf or 0x14 or 0x11 or DO || x.kind == 0x12 && !vectorIntrinsic(m.u16(x.p + 0x48)) || !x.dst.no && !Ssa.once(x.dst); if (ends) { cut(); st = false; }
        }
    }
    /// <summary>VectorOpcodeTable::GetOpcode 10177650: numbers of the intrinsics that have a form for vectors</summary>
    static bool vectorIntrinsic(long n) => n is >= 0xd and <= 0x11 or 0x32f or 0x5c or 0x5d or 0xe6 or 0x17 or 0x18 or 0x60 or 0x61 or 0x64 or 0x65 or >= 0x68 and <= 0x6b or 0x6e or 0x6f or 0x72 or 0x73 or >= 0x7e and <= 0x8b or 0xae or 0x150;
    IEnumerable<Tu> body(Do d) { for (var x = d.l.head.first; x != d.l.tail.end; x = x.next) if (piece.TryGetValue(x.p, out var o) && o == d) yield return x; }
    static bool memory(Tu x) => x.op == LOAD || x.op == COPY && x.dst.kind == 6; bool address(Tu x) => !memory(x) && m.u32(x.p + 0x14) != 0;

    /// <summary>DD_BuildGraph 1015f5b0. In the list only the loads p->a inside addresses move; besides that numbers of symbols are used up and calculations of addresses are marked</summary>
    bool depend() {
        foreach (var d in all) for (var o = d; o is not null; o = o.outer) d.level++; foreach (var d in all) { d.low = form(d.start); d.high = form(d.limit); }                                                                                     // DD_TrapezoidalAnalysis 101647f0
        foreach (var g in m.list().GroupBy(x => part[x.p]).OrderByDescending(g => g.Key).Select(g => g.ToList()).ToList()) {      // DD_ParseStmt 1015f630
            var t = g[^1]; if (t.kind is 0x19 or 0x1a or 0x14 or 0x17 or 0x18 or 0x16 or 0x12 or 0x15 || t.op is 0x58d or PHI or 0x556 or 0x511 or 0x577) continue; if (t.kind == 0xe) { references++; spoil(owner[t.p]); continue; }
            if (t.kind is not (0x11 or 0xf or 0x13) && (t.op != COPY || t.dst.kind is 1 or 2 && t.dst.sym.cls == 3)) continue; var order = new Dictionary<long, int>(); foreach (var x in g) order[x.p] = order.Count;
            foreach (var r in g) if (r.instr && (r.op == LOAD && r.src.kind == 6 || r.op == COPY && r.dst.kind == 6)) indirect(r, owner[r.p], order);
        }
        foreach (var d in all) if (d.inner.Count == 0) { int n = d.l.head.list().Count(x => x.op == PHI); if (seconds(d) && n < 16) pointers(d); } return graph();
    }
    /// <summary>DD_MarkIndexExpression 1015f870</summary>
    void mark(Tu t, long r) {
        m.w32(t.p + 0x14, r); if (t.op == MUL && t.srcs().FirstOrDefault(counter) is { } i) { var o = i == t.src ? t.src.next : t.src; alone.Add(Ssa.once(o) ? o.sym.def.p : t.p); }                                                       // DD_MarkNewCoeff 101ad880
        foreach (var o in t.srcs()) if (Ssa.once(o)) mark(o.sym.def, r);
    }
    /// <summary>DD_HoistStructAccessesInAddressExpressions 10160360: the load of p->a in p->a[i] goes to the end of the pad, once</summary>
    bool hoist(Do? d, long r, Tu t) {
        if (t.op == LOAD && m.u32(t.p + 0x14) == r && invariant(t, d)) {
            var a = t.src.@base.sym.def; Tu x = a.src, y = x.next; var key = y.kind == 7 ? (x.sym.id, y.val) : (y.sym.id, x.val); var u = t.user(out var by);
            if (!d!.taken.TryGetValue(key, out var e)) { if (!distributable(d, t)) { m.hit("a load of a member under a condition"); return false; } m.hit("a load of a member leaves the loop"); GoptRebuildHashTable.plain(m, t); take(t, d); m.moveTree(t, d.l.pad.end); m.w32(t.p + 0x14, 0); d.taken[key] = (t, [(u, by)]); }
            else { m.hit("the same member again"); e.readers.Add((u, u.replace(by, m.copy(e.load.dst)))); delete(t.dst); }
            return true;
        }
        bool did = false; foreach (var o in t.srcs().ToList()) if (Ssa.once(o)) did |= hoist(d, r, o.sym.def); return did;
        void take(Tu x, Do d) { foreach (var o in x.srcs()) if (Ssa.once(o)) take(o.sym.def, d); owner[x.p] = d.outer; part[x.p] = part[d.l.pad.first.p]; }
    }
    /// <summary>VECT_IsInvariantStructAccess 101606e0, VECT_ScalarIsInvariantUserVar 10174dc0</summary>
    bool invariant(Tu t, Do? d) {
        if (d is null || t.op != LOAD || t.cls is not (>= 1 and <= 5) || !Ssa.once(t.src.@base)) return false; var x = t.src.@base.sym.def; bool member(Tu o) => o.kind == 7 && (o.cc & 0x1f) == 0x1e;
        while (x.op == ADD) {
            Tu v = x.src; if (member(v)) v = v.next; else if (!member(v.next)) return false;
            if (v.kind == 2 && v.sym.def.no) {
                if (Ssa.link(v).no || Ssa.link(Ssa.link(v)).no || counters.Contains(Ssa.link(v).p) || v.sym.cls == 3) return false; if (v.sym.@base == d.i.sym.@base) return false; var s = Ssa.link(Ssa.link(v)); if (s.kind != 0x17 && owner.GetValueOrDefault(s.p) == d) return false;
                return !body(d).Any(i => i.instr && i.dsts().Any(o => o.meets(t.src)));
            }
            if (!Ssa.once(v)) return false; x = v.sym.def;
        }
        return false;
    }
    /// <summary>VECT_ControlDependenceDistributable 101a3fa0: does no condition jump over it?</summary>
    bool distributable(Do d, Tu t) {
        int n = part[t.p]; foreach (var g in body(d).GroupBy(x => part[x.p])) { if (g.Key >= n) return true; var j = g.Last(); if (j.kind == 0x11 && j.label() is { no: false } l && part.TryGetValue(l.p, out int to) && to >= n && piece.GetValueOrDefault(l.p) == d) return false; } return true;
    }
    /// <summary>DD_MarkSecondaryIVCode 10164b30: other counters, `*p++`, do not count for the type of the loop</summary>
    bool seconds(Do d) {
        int was = d.seconds;
        foreach (var x in d.l.head.list().ToList()) {
            if (x.op != PHI || x.cls is not (>= 1 and <= 4) || Ssa.once(x.dst) || (x.dst.sym.b9 & 2) != 0) continue; if (!x.srcs().Any(o => !Ssa.link(o).no && Lur.setter(o) is { no: false } s && (s.kind == 0x17 || owner.GetValueOrDefault(s.p) != d))) continue;
            Tu copy = none, add = none; foreach (var o in x.srcs()) if (!Ssa.link(o).no && Lur.setter(o) is { no: false, op: COPY } c && Ssa.once(c.src) && c.src.sym.def.op == ADD) { copy = c; add = c.src.sym.def; }
            if (add.no || !add.srcs().Any(o => o.kind == 7 && o.val > 0) || !add.srcs().Any(o => o.kind == 2 && Ssa.link(o) == x.dst)) continue; m.hit("another counter"); foreach (var i in new[] { x, add, copy }) m.w32(i.p + 0x14, d.at.p); d.seconds++; d.adds.Add(add);
        }
        return d.seconds > was;
    }

    // ---------------------------------------------------------------- the decision
    /// <summary>VECT_SimpleCodeGen 10165270, VECT_SimpleCodeGenWorker 101652c0: inner ones first, only the innermost are looked at</summary>
    void decide(Do d) {
        if (d.inner.Count > 0) { foreach (var i in d.inner.ToList()) decide(i); return; } var S = body(d).GroupBy(x => part[x.p]).Select(g => g.ToList()).ToList(); foreach (var s in S) constants(s); foreach (var s in S) narrow(s, d); if (!oneType(S = body(d).GroupBy(x => part[x.p]).Select(g => g.ToList()).ToList(), out long T)) return;
        var kept = new HashSet<long>(); loads = []; foreach (var x in body(d)) if (x.op == LOAD && invariant(x, d)) { m.hit("a variable for a load that does not change"); loads[x.dst.sym.id] = (x.dst, m.variable(vector(x.dst.type))); kept.Add(x.dst.sym.p); }                          // VECT_DetermineInvariantStructAccesses 101619b0
        if (!candidate(d, T, kept) || !plan(d)) return; if (d.pairs.Count > 0 && d.exact) { no("few rounds and checks (4e)"); return; } if (16 / Math.Max(T & 0xfff, 1) is not (2 or 4 or 8 or 16)) { no("width"); return; } split(d, 16 / Math.Max(T & 0xfff, 1), T, kept);
    }
    /// <summary>VECT_PreprocessLoopBodyForCodeGen 10161d50: `t = 5; x = t + ..` is `x = 5 + ..`</summary>
    void constants(List<Tu> s) {
        foreach (var t in s.ToList()) {
            if (!t.instr || address(t) || t.op != COPY || !Ssa.once(t.dst) || !(t.src.kind is 7 or 8 || Ssa.once(t.src))) continue; var u = t.user(out var by); if (u.no || by.type != t.src.type || (by.fl & 0x80) != 0) continue;
            m.hit("a copy of a constant or temporary goes into its reader"); var o = t.src; t.drop(o); o.fl &= ~0x40L; u.replace(by, o); t.cut(); s.Remove(t);
        }
    }
    /// <summary>VECT_DemoteConverts 10161c80, VECT_DemoteIntConvert 101620a0: a sum of which only a narrow part is read is calculated in that width</summary>
    void narrow(List<Tu> s, Do d) {
        if (s.Count == 0) return; var stop = s[0].kind == 0x19 ? s[0] : s[0].prev;
        for (var x = s[^1]; x != stop && !x.no;) {
            var p = x.prev; if (x.instr && !address(x)) {
                if ((m.u32(m.T(0xdccc) + 0x20) & 0x1000) == 0 && x.op == CONVERT) { m.w32(m.tls + 0xdcbc, x.line); if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(m.T(0xdccc) + 0x48)); real(x); }
                else if (x.cls is >= 1 and <= 4 && whole(x) is { } n) p = n.prev;
            }
            x = p;
        }
        Tu? whole(Tu x) {
            if (x.op is not (ADD or SUB or MUL) || !Ssa.once(x.dst) || x.dst.sym.@base.part.no) return null; var u = x.user(out var by); if (u.no || by.size >= x.dst.size) return null; long T = by.type;
            if (!x.srcs().All(o => o.kind == 7 || Ssa.once(o) && o.sym.def.op == CONVERT && (o.sym.def.src.type & 0x1ffff) == (T & 0x1ffff))) return null; m.hit("narrow arithmetic"); var n = m.tmp(x.op, T, x); n.line = m.line;
            foreach (var o in x.srcs().ToList()) { if (o.kind == 7) n.append(m.num(T, o.val)); else { var c = o.sym.def; var v = c.src; c.drop(v); v.fl &= ~0x40L; c.cut(); n.append(v); } } u.replace(by, m.copy(n.dst)); like(n, x); x.cut(); return n;
        }
    }
    void like(Tu n, Tu x) { part[n.p] = part[x.p]; owner[n.p] = owner.GetValueOrDefault(x.p); if (piece.TryGetValue(x.p, out var d)) piece[n.p] = d; }
    /// <summary>VECT_DemoteFPConvert 101ea580: (float)(x * 0.5) with a float x is calculated as float, (float)sin(x) as sinf(x); OptDemotedIntrinsicNum 101dd5d0</summary>
    void real(Tu x) {
        const long DOUBLE = 0x5008, FLOAT = 0x5004; if (x.type != FLOAT || x.src.type != DOUBLE || !Ssa.once(x.src)) return; var D = x.src.sym.def; bool call = D.op == CALL; if (!call && D.op is not (ADD or SUB or MUL or DIV)) return; int isa = 0;
        if (!form(call ? opcode(m.u16(D.p + 0x48)) : D.op, FLOAT, FLOAT, ref isa)) return;
        var E = new Expr(m); bool exact(Tu o) => o.kind == 8 && o.type == DOUBLE && E.fits(o);
        var A = D.srcs().Select(o => D.kind == 0x12 ? (by: o.sym.def, o: o.sym.def.src) : (by: D, o)).ToList();
        if (!A.All(a => exact(a.o) || Ssa.once(a.o) && a.o.sym.def is { op: CONVERT } c && c.type == DOUBLE && c.src.type is FLOAT or 0x1004)) return; m.hit(call ? "a real function in the width of its result" : "real arithmetic in the width of its result");
        foreach (var (by, o) in A) { if (o.kind == 8) E.single(o); else { var c = o.sym.def; if (c.src.type == FLOAT) { var v = c.src; c.drop(v); v.fl &= ~0x40L; by.replace(o, v); c.cut(); } else { whole(c); if (by == D) o.type = FLOAT; } } if (by != D) whole(by); }
        var r = x.dst; x.dropDst(r); r.fl &= ~0x40L; D.type = FLOAT; D.replaceDst(D.dst, r); D.dst.sym.def = D; x.cut(); if (D.kind != 0x12) return;
        foreach (var o in D.srcs()) o.type = FLOAT; m.w16(D.p + 0x48, m.u16(D.p + 0x48) switch { 0x11 => 0x10, 0x18 => 0x17, 0x5d => 0xe6, var n and (0x61 or 0x65 or 0x69 or 0x6b or 0x6f or 0x73 or (>= 0x7f and <= 0x8b)) when (n & 1) != 0 => n - 1, 0xae => 0x150, 0xc3 => 0xe7, 0xc4 => 0xe8, _ => 0 });
        static void whole(Tu c) { c.type = c.dst.type = c.dst.sym.type = FLOAT; c.dst.sym.size = 4; }                                                                                              // OptRetypeOp 101de1a0
    }
    /// <summary>VECT_DetermineLoopType 10161ab0: one width in all statements?</summary>
    bool oneType(List<List<Tu>> S, out long L) {
        L = 0; var d = piece[S[0][0].p]; if (d.step.val != 1) { m.hit("type: step"); return false; }
        foreach (var s in S) {
            long B = 0; foreach (var x in s) { if (!x.instr || address(x)) continue; if (x.op == COPY && Ssa.once(x.dst)) { m.hit("type: 55"); return false; } long y = x.op is 0x50d or 0x517 or PHI or 0x545 ? 0 : x.op == CONVERT ? x.src.size > x.size ? x.src.type : x.type : x.op == COMPARE ? x.src.type : x.type; if (B == 0 || (y & 0xfff) > (B & 0xfff)) B = y; }
            if (B == 0) continue; if (L == 0) L = B; else if ((L & 0xfff) != (B & 0xfff)) { m.hit("type: 4f"); return false; }
        }
        if (L is 0 or 0x8000) { m.hit("type: 51"); return false; } return true;
    }
    // ---------------------------------------------------------------- DO -> loop
    /// <summary>VNF_ConvertSrc 10164450</summary>
    Tu convert(Tu o, Tu at, long T) { if ((o.type & 0x1ffff) == (T & 0x1ffff)) return o; if (o.size == (T & 0xfff)) { m.recast(o, T); return o; } var x = m.tmp(CONVERT, T, at, o); x.line = m.line; return m.copy(x.dst); }
    /// <summary>VNF_TransformToTuple 10163d80: the ordinary loop again</summary>
    void back(Do d) {
        if (!d.vectors) foreach (var (load, readers) in d.taken.Values) {
            var T = load.dst; T.sym.def = load; T.kind = 1; T.op = 0x4fb; T.phys = T.sym; foreach (var (by, use) in readers) { var (first, _, leaf) = LoptCalc.again(m, T.sym); for (var x = first; !x.no;) { var n = x.next; x.before(by); like(x, by); x = n; } by.replace(use, leaf); } delete(T);
        }
        if (d.vectors) unroll(d); if (d.made) begin(d); var at = d.made ? d.l.tail.end : d.before.next; if (at.no) throw new NotImplementedException("the place of the step is gone"); long S = d.step.type; bool minus = (S & 0xfff) == 4 ? unchecked((int)d.step.val) < 0 : d.step.val < 0; var i = convert(m.copy(d.i), at, S);
        Tu fresh(Tu o) { var c = m.copy(o); m.w32(c.p + 0x14, 0); return c; } Tu ready(Tu x, Tu tags, Tu like) { x.line = tags.line; m.w32(x.p + 0x1c, m.u32(tags.p + 0x1c)); m.w16(x.p + 0x22, m.u16(tags.p + 0x22)); this.like(x, like); return x; }
        var step = ready(m.ins(minus ? SUB : ADD, S, fresh(d.stepped), at, i, m.num(S, minus ? -d.step.val : d.step.val)), d.lineStep, d.l.head.first); step.dst.sym.def = step; var kept = fresh(d.stepped); kept.fl |= 0x4000; kept.type = d.now.type; ready(m.ins(COPY, d.i.type, fresh(d.now), at, kept), d.lineStep, d.l.head.first);
        var head = d.l.head.first; var label = head.next.kind == 0x1a ? head.next : m.label(head, d.l.head); like(label, head); var end = d.l.tail.end; Tu a = convert(fresh(d.now), end, d.wide), b = convert(fresh(d.until), end, d.wide);
        var test = ready(m.ins(COMPARE, d.type, fresh(d.tested), end, a, b), d.lineEnd, head); test.dst.sym.def = test; ready(jump(label, d.cc | d.bit5, test, end), d.lineEnd, head).bd |= d.guard ? 0x80 : 0;
        var next = gather(d)[^1].next;
        if (d.guard) {
            while (next.kind != 0x19) next = next.next; var goal = next.next; if (goal.kind != 0x1a) { if (goal.kind == 0x11 && FgDoEarlyLateFlowOptsOnce.always(goal) && !goal.label().no) goal = goal.label(); else { goal = m.label(next, new Bl(m, m.u32(next.p + 0x28))); like(goal, next); } }
            var pad = d.l.pad.first; a = convert(fresh(d.from), pad, d.wide); b = convert(fresh(d.guardUntil!), pad, d.wide); test = ready(m.ins(COMPARE, d.type, fresh(d.guarded!), pad, a, b), d.lineGuard, d.at); test.dst.sym.def = test; ready(jump(goal, INVERSE[d.cc], test, pad), d.lineGuard, d.at);
        }
        d.at.cut();
    }
    /// <summary>VNF_TransformToTuple for a loop the vectorizer made: it has no comparison and no step of its own yet, and the counter gets its start in front of it</summary>
    void begin(Do d) {
        void lasting(Tu o) { if (!Ssa.once(o)) return; o.sym.def = none; o.kind = 2; o.op = 0x4fc; } Tu result(long t) { var s = m.temp(t); var o = m.reg(t, s); m.w32(o.p + 0x28, s.p); return o; }
        lasting(d.start); var first = m.copy(d.start); first.type = d.i.type; var x = m.ins(COPY, d.i.type, m.copy(d.i), d.at, first); x.line = d.lineGuard.line; m.w32(x.p + 0x1c, m.u32(d.lineGuard.p + 0x1c)); like(x, d.at); lasting(d.limit);
        d.from = m.copy(d.i); d.until = m.copy(d.limit); if (d.guard) { d.guardUntil = m.copy(d.limit); d.guarded = result(0x9000); } d.stepped = result(d.step.type); d.tested = result(0x9000);
    }
    Tu jump(Tu label, long cc, Tu test, Tu at) {
        var j = m.make(0x11, 0x546, 0); j.bd = 1; Flow.hook(j, label); var a = m.make(4, 0x506, 0); m.w32(a.p + 0x24, m.u32(label.p + 0x2c)); j.src = m.use(a); var c = m.copy(test.dst); c.fl |= 0x4000; j.src.next = m.use(c); j.cc = cc; j.before(at); j.asks(test); return j;
    }
}
