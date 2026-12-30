using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Schedule 100bf7e0: the final order of the instructions, stretch by stretch. A stretch ends with a jump, a label, a special instruction or after 81 tuples; calls stay inside</summary>
public static class Schedule {
    internal const int PROLOGUE = 0x595, EPILOGUE = 0x597, END = 0x593;
    internal static void unlink(Tu x) { var m = x.m; m.w32(x.prev.p + 4, x.next.p); if (!x.next.no) m.w32(x.next.p + 0x18, x.prev.p); }
    internal static void tie(Tu a, Tu b) { a.m.w32(a.p + 4, b.p); a.m.w32(b.p + 0x18, a.p); }
    static void after(Tu at, Tu x) { var n = at.next; tie(at, x); tie(x, n); }

    /// <summary>SchmdInitialize 10191ec0: the tables of the processor (here always the K8 ones)</summary>
    internal static void initialize(Mem m) {
        if ((m.u8(m.T(0x850) + 0x398) & 0x40) != 0) throw new NotImplementedException("Schedule for Atom"); m.w16(m.tls + 0x11c48, 0); m.w32(m.tls + 0x11cb4, m.at(0x10012788));
        m.w16(m.tls + 0x11c3c, m.u16(m.at(0x1001080c))); m.w16(m.tls + 0x11c3e, m.u16(m.at(0x1000657c))); m.w16(m.tls + 0x11c40, m.u16(m.at(0x10009fc4))); m.w16(m.tls + 0x11c42, 0);
    }
    public static void run(Mem m) {
        if (m.T(0x1073c) != 0) throw new NotImplementedException("Schedule with a profile"); if ((m.u8(m.T(0x850) + 0x398) & 0x40) != 0) throw new NotImplementedException("Schedule for Atom"); initialize(m);
        var P = new Edges(m); var last = m.first; while (last.op != PROLOGUE) last = last.next; var x = last.next;
        while (x.op != END) {
            var first = x; var tail = end(first); if (tail.no) throw new NotImplementedException("SchBlockTail: no end"); x = tail.next;
            if (!worth(first, tail)) { tie(last, first); last = tail; continue; }
            var before = last; last = new Stretch(m, new Dag(m, first, tail, true), P.saves).order(last); m.w32(last.p + 4, 0); lines(m, before);
        }
        tie(last, x); P.restore();
    }
    /// <summary>SchBlockTail 10188910</summary>
    internal static Tu end(Tu first) {
        Tu x = first, none = first.m.tu(0); if (x.op == EPILOGUE) x = x.next;
        for (int n = 0; ; n++) { if (alone(x) || !x.next.no && alone(x.next) || x.kind is 0x11 or 0x13 or 0x1a) return x; if (x.kind == 0x16 && x.op == EPILOGUE || x.kind == 0x18) return x.prev; x = x.next; if (x.no || n >= 0x50) return x.no ? none : x.prev; }
    }
    /// <summary>SchmdTupEndsSchBlock 101889a0: nothing moves over these</summary>
    static bool alone(Tu x) => x.op is 0x1f or >= 0xe7 and <= 0xea or 0xf2 or 0xfd or 0x116 or 0x11a or >= 0x11e and <= 0x123 or >= 0x125 and <= 0x127 or 0x135 or 0x158 or 0x1a8 or >= 0x1d7 and <= 0x1dc or 0x204 or 0x205 or 0x207
        or >= 0x21f and <= 0x230 or 0x286 or 0x28e or 0x29a or 0x2a7 or >= 0x2af and <= 0x2b1 or >= 0x2c4 and <= 0x2cc or >= 0x4e8 and <= 0x4f0 or 0x4f2 or 0x4f3 or 0x577;
    /// <summary>SchNeedSchedule 10192d50</summary>
    internal static bool worth(Tu first, Tu tail) { if (first.op == EPILOGUE) return false; int n = 0; for (var x = first; x != tail; x = x.next) if (x.instr) n++; return n > 1; }

    /// <summary>LinVirtualToLineRange 100c0220: the piece of a source file a line number belongs to</summary>
    static long range(Mem m, long line) { if (line == 0 || line > m.T(0x11548)) return 0; long r = m.T(0x11540) is var h && h != 0 ? h : m.T(0x1153c); while (r != 0 && !(m.u32(r + 8) <= line && line <= m.u32(r + 0xc))) r = m.u32(r + (m.u32(r + 8) <= line ? 0 : 4)); return r; }
    static long frame(Tu x) => x.line == 0 ? 0 : range(x.m, x.line) is var r && r != 0 ? x.m.u32(r + 0x1c) : throw new NotImplementedException("TupGetInlinedFrame: no range");
    /// <summary>no line smaller than the one in front of it, as long as both belong to the same inlined function</summary>
    static void lines(Mem m, Tu before) {
        bool start = true; for (var x = before.next; !x.no; x = x.next) {
            long line = x.line + m.u32(m.func + 0x48), r = range(m, line); if (r != 0 && m.u32(r + 0x10) - m.u32(r + 8) + line == 0xfeefee) continue; var from = x.prev; bool less = x.line < from.line;
            if (start) { start = false; if (!less) continue; from = x.next; while (!from.no && from.line == 0) from = from.next; if (from.no) continue; } else if (!less) continue;
            if (frame(x) == frame(from)) x.line = from.line;
        }
    }

    /// <summary>SchmdAdjustProEpi 10192790 and SchmdRestoreProEpi 10196210: the saves of registers take part in the first stretch, the restores in front of the last return in the last one</summary>
    internal sealed class Edges {
        readonly Mem m; readonly bool off; public readonly List<Tu> saves = []; readonly Tu front, back;
        Sy reg(long n) => m.sy(m.T(0x113f4) + 100 * n);
        static bool holds(Tu o, Sy r) => !o.no && o.kind == 1 && o.phys == r; bool cookie(Tu o) => o.kind == 2 && m.u32(o.sym.p + 4) is var fe && fe != 0 && fe == m.u32(m.func + 0x68);
        public Edges(Mem m) {
            this.m = m; front = back = m.tu(0); if (off = (m.u8(m.func + 0x5c) & 1) != 0) return; long f = m.func; Sy rsp = reg(5), rbp = reg(6), r13 = reg(0xe);
            var at = m.first; while (at.kind != 0x17) at = at.next; bool moved = false; var x = at.next;
            for (; x.op != PROLOGUE; x = x.next)
                if (x.op is 0x7f or 0x81 or 0x1fd or 0x1fe || x.op == 0x7e && !moved) at = x;
                else if (x.op == 0x29e && holds(x.dst, rsp)) { moved = true; at = x; }
                else if (x.op is 0xa or 0x114 or 0x13b && (holds(x.dst, rbp) && ((m.u32(f + 0xe8) & 0x4000000) != 0 || m.u32(f + 0x74) == rbp.p || m.u32(f + 0x7c) == rbp.p) || holds(x.dst, r13) && m.u32(f + 0x74) == r13.p || cookie(x.dst))) at = x;
            front = x.prev; var y = front; while (y != at && saves.Count < 10) { saves.Add(y); y = y.prev; } if (saves.Count == 10) at = y;
            unlink(x); after(at, x); if (saves.Count > 0) m.hit("schedule: saves of registers go with the first stretch");
            at = m.last; while (at.kind != 0x18) at = at.prev; for (x = at.prev; !x.no && x.op != EPILOGUE; x = x.prev)
                if (x.op is 3 or 0x114 && holds(x.dst, rsp) || x.op is 0x80 or 0x115 or 0x1d4) at = x;
                else if (x.op == 0x13b && (holds(x.dst, rsp) && holds(x.src, reg(0xc)) && holds(x.src.next, rsp) || holds(x.src, rbp) && m.u32(f + 0x7c) == rbp.p || holds(x.src, r13) && m.u32(f + 0x7c) == r13.p || cookie(x.src))) at = x;
            if (!x.no) { back = x.next; unlink(x); after(at.prev, x); if (back != x.next) m.hit("schedule: restores of registers go with the last stretch"); }
        }
        public void restore() {
            if (off) return; var start = m.first.next; var x = start; while (x.op != PROLOGUE) x = x.next; int n = 0; for (var y = start; y != front; y = y.next) n++;
            if (n > 0x1d && saves.Count > 0) { if (front != saves[0]) throw new NotImplementedException("SchmdRestoreProEpi: the list of saves"); m.hit("schedule: saves put back"); var at = x.prev; foreach (var s in saves) { unlink(s); after(at, s); } }
            else { unlink(x); after(front, x); }
            if (back.no) return; for (x = m.last.prev; !x.no && x.op != EPILOGUE; x = x.prev) { } if (x.no) throw new NotImplementedException("SchmdRestoreProEpi: no epilogue"); unlink(x);
            for (var y = start; y.op != PROLOGUE; y = y.next) if (y == back) { while (y.op != PROLOGUE) y = y.next; after(y, x); return; } after(back.prev, x);
        }
    }
}

/// <summary>SchComputeStaticPriority 100e65c0 and SchSchedGraph 100e5440: list scheduling of one stretch, three instructions in a cycle</summary>
sealed class Stretch(Mem m, Dag g, List<Tu> saves) {
    const long FLAGS = 0x161, RSP = 5; readonly List<DagNode> N = g.nodes, ready = []; DagNode? latest; long cycle, issued, special, since; readonly long[] busy = new long[5]; static readonly int[] LIMIT = [10, 4, 5, 5, 5];

    /// <summary>for the way back (ScheduleWhy): asked with every instruction that is taken and the wait of its unit; what is ready, the cycle</summary>
    internal Action<DagNode, long>? look; internal IEnumerable<DagNode> waiting => ready; internal long now => cycle;
    /// <summary>nothing but its place in the queue keeps this one from being taken now</summary>
    internal bool could(DagNode x) => busy[x.unit] < LIMIT[x.unit] && !rare(x) && !fuses(x) && x.early <= cycle + Math.Max(0, busy[x.unit]);
    static DagEdge? find(DagNode a, DagNode b) => b.ins.FirstOrDefault(e => e.from == a);
    static DagEdge make(DagNode a, DagNode b, long kind) { var e = new DagEdge { from = a, to = b, kind = kind }; a.outs.Add(e); b.ins.Add(e); a.go++; b.need++; return e; }
    static void dep(DagNode a, DagNode b, long kind) { if (find(a, b) is { } e) e.kind |= kind; else make(a, b, kind); }
    /// <summary>DagMakeBackwardControlDep 100e71d0, DagMakeForwardControlDep 100e7200</summary>
    void behind(DagNode n) { int k = n.number - 1; while (!N[k].point) k--; dep(N[k], n, 0x80000); }
    void ahead(DagNode n) { int k = n.number + 1; while (!N[k].point) k++; dep(n, N[k], 0x80000); }

    // ---- priorities
    void priorities() {
        foreach (var n in N) { n.need = n.ins.Count; n.go = n.outs.Count; } var t = N[^2];
        if (t.at.op is >= 0xff and <= 0x102 && t.at.srcs().Skip(1).FirstOrDefault() is { kind: 1 } flag)                                                     // SchmdFindCBranchDep 100e6fc0: the comparison in front of its jump
            foreach (var e in t.ins) if ((e.kind & 0x80000) != 0 && !e.from.none && e.from.at.instr && e.from.at.dsts().Any(o => o.kind == 1 && !o.phys.no && o.phys.@base == flag.phys.@base)) { e.from.compare = true; e.late = 1; e.kind |= 1; }
        for (int i = N.Count - 2; i >= 0; i--) N[i].height = 1 + N[i].outs.Select(e => e.to.height + e.late).DefaultIfEmpty(0).Max();
        N[0].critical = true; foreach (var n in N.SkipLast(1)) {
            foreach (var e in n.outs.ToList()) loosen(e); if (n != N[0] && n.need == n.loose) behind(n); if (n.critical) foreach (var e in n.outs) if (n.height == e.to.height + e.late + 1) e.to.critical = true;
            n.first = (n.compare ? 1L << 23 : 0) + (n.reads ? 1 << 15 : 0) + (n.go << 10) + (n.height << 5) + (n.critical ? 2 : 0); if (!n.none && n.at.cls == 5 && n.writes) n.first++; n.now = n.first;
        }
    }
    static Tu? memory(Tu x) => x.srcs().Concat(x.dsts()).Where(o => o.kind == 6).Cast<Tu?>().FirstOrDefault();
    static bool isreg(Tu o, Sy r) => !o.no && o.kind == 1 && !o.phys.no && o.phys == r;
    /// <summary>SchmdFindAGI 100e7070: `by` changes a register that `user` needs only as an address. Gives the memory operand and the register</summary>
    static (Tu, Sy)? pair(Tu by, Tu user) {
        if (!by.instr || !user.instr) return null; Sy? found = null; foreach (var o in by.dsts()) { if (o.kind == 6) break; if (o.kind == 1 && !o.phys.no && o.phys.@base.id != FLAGS) { found = o.phys; break; } }
        if (found is not { } r || memory(user) is not { } a || !isreg(a.index, r) && !isreg(a.@base, r)) return null; var S = user.srcs().ToList(); bool same(Tu o) => o.kind == 1 && !o.phys.no && o.phys.@base.id == r.id;
        if (S.Any(o => o.kind == 1 && !o.phys.no && o.phys.@base.id == FLAGS) || S.Count > 0 && same(S[0]) || S.Count > 1 && same(S[1]) && S[1] != a.@base && S[1] != a.index) return null; return (a, r);
    }
    static long wrap(long v) => unchecked((int)v); static int scale(Tu a) => (int)(a.fl & 0xf);
    /// <summary>SchmdDepIsBreakable 100e67b0: may the two change places when the distance of the address is corrected?</summary>
    void loosen(DagEdge e) {
        if (e.from.point || e.to.point) return; Tu p = e.from.at, n = e.to.at; bool speed = m.T(0xdd08) != 0; long number(Tu x) => wrap(x.srcs().ElementAt(1).val); static bool constant(Tu x) => x.srcs().Skip(1).FirstOrDefault() is { p: not 0, kind: 7 }; static bool torsp(Tu x) => x.dst.kind == 1 && x.dst.phys.id == RSP;
        if ((e.kind & 1) != 0) {
            if (p.op is not (3 or 0x29e or 0xf7 or 0x75 or 0x114) || pair(p, n) is not var (a, r)) return; int kind; long c; Tu l = default;
            if (p.op == 3) { if (!constant(p)) return; (kind, c) = (1, number(p)); } else if (p.op == 0x29e) { if (!constant(p) || torsp(p)) return; (kind, c) = (3, -number(p)); } else if (p.op == 0xf7) (kind, c) = (0xb, 1);
            else if (p.op == 0x75) { if (torsp(p)) return; (kind, c) = (0xc, -1); }
            else {
                if (m.u32(a.p + 0x2c) != 0 || !speed || !p.srcs().Any(o => o.kind == 5)) return; l = p.srcs().First(o => o.kind == 5); if (!l.@base.no && l.@base.phys.id == RSP && l.index.no) return; c = l.disp;
                if (a.op == 0x4fe || a.op == 0x501 && scale(a) == 0) { kind = 5; if ((Math.Abs(a.disp) < 0x80 || Math.Abs(c) < 0x80) && Math.Abs(a.disp + c) > 0x80) return; }
                else if (isreg(a.@base, r)) { if (!(l.op == 0x4fe || l.op == 0x501 && scale(l) == 0)) return; kind = 7; }
                else { if (l.op is not (0x4fe or 0x501) || (l.op == 0x501 ? scale(l) : 0) + scale(a) > 3) return; kind = 9; }
            }
            if (m.u32(a.p + 0x2c) == 0 && !speed && a.disp == 0 && c != 0 || Math.Abs(a.disp) < 0x80 && Math.Abs(a.disp + c) >= 0x80) return;
            if ((e.kind & 6) == 0) { foreach (var q in e.from.ins.ToList()) if ((q.kind & 1) != 0 && find(q.from, e.to) is null) make(q.from, e.to, 1).late = e.late; else if ((q.kind & 0x80000) != 0) dep(q.from, e.to, 0x80000); e.breaks = kind; }
            else { if (p.op != 0x114 || isreg(l.@base, r) || isreg(l.index, r)) return; var f = make(e.from, e.to, e.kind & ~1); if ((f.kind & 4) != 0) f.late = 1; e.kind = 1; e.breaks = kind + 1; }
            e.to.loose++; m.hit($"schedule: a dependence that can be broken, kind {e.breaks:x}");
        } else if ((e.kind & 2) != 0) {
            if (n.op is not (3 or 0x29e or 0xf7 or 0x75 or 0x114) || pair(n, p) is not var (a, r)) return; int kind; long c;
            if (n.op == 0x114) {
                if (!n.srcs().Any(o => o.kind == 5)) return; var l = n.srcs().First(o => o.kind == 5); if (m.u32(l.p + 0x2c) != 0 || !(l.op == 0x4fe ? isreg(l.@base, r) : l.op == 0x501 && isreg(l.index, r) && scale(l) == 0)) return; kind = isreg(a.@base, r) ? 0x13 : 0x14; c = -l.disp;
            } else if (n.op == 3) { if (!constant(n) || torsp(n)) return; (kind, c) = (0x10, -number(n)); } else if (n.op == 0x29e) { if (!constant(n)) return; (kind, c) = (0x11, number(n)); } else if (n.op == 0xf7) { if (torsp(n)) return; (kind, c) = (0x15, -1); } else (kind, c) = (0x16, 1);
            if (r.id == RSP && a.disp + c < 0 || !speed && m.u32(a.p + 0x2c) == 0 && a.disp == 0 && c != 0 || (e.kind & 4) != 0) return; e.breaks = kind; e.to.loose++; m.hit($"schedule: a dependence that can be broken, kind {kind:x}");
        }
    }

    // ---- selection
    static bool before(DagNode a, DagNode b) => a.now > b.now || a.now == b.now && a.number < b.number;
    /// <summary>SchAddToReadyList 100e5ea0</summary>
    void add(DagNode n) { int i = 0; while (i < ready.Count && !before(n, ready[i])) i++; ready.Insert(i, n); }
    /// <summary>SchmdTupRequiresSeparaterResource 100e59d0: bswap and the rotations</summary>
    static bool rare(DagNode n) => !n.none && n.at.op is 0x11 or 0x200 or 0x203 or 0x215 or 0x216;
    static int touches(IEnumerable<Tu> L) => L.Any(o => o.kind is 6 or 3 or 4 or 2) ? 1 : 0;
    /// <summary>SchmdDagDecoder 100e5d80, SchmdDecoderCallbacks 100e6520: how the processor takes the instruction apart. 3 = by its microcode</summary>
    long decoder(DagNode n) {
        if (n.none || n.at.op is 0 or > 0x4f4) return 0; var x = n.at; long w = m.u32(m.T(0x11cb4) + x.op * 12 + 4); int s = touches(x.srcs()), d = touches(x.dsts()); if ((w & 0x40) == 0) return w >> (s != 0 ? 2 : d != 0 ? 4 : 0) & 3;
        return x.op switch {
            0x163 => x.size == 1 ? 1 : x.size == 2 ? 3 : 2, 0xf5 => x.size == 2 ? 3 : 1, 0x13e or 0x328 => d != 0 ? 1 : x.src.kind == 1 && x.src.cls is 1 or 2 && x.src.kind == 1 ? 3 : 2, 0x200 or 0x203 => x.src.next.kind == 7 && (x.src.next.val & 0xff) == 1 ? 1 : 3,
            0x151 or > 0x163 => 2 - d, _ => x.dst.kind == 1 && !x.dst.phys.no && (m.u32(m.at(0x10001a40) + 4 * x.dst.phys.id) & 2) != 0 ? 3 : d + 1
        };
    }
    /// <summary>SchmdComputeDynamicPriority 100e5be0</summary>
    void weigh() {
        if (ready.Count < 2) return; foreach (var n in ready.Where(x => !x.none)) {
            n.now = n.first; if (n.early > cycle) continue; if (rare(n)) { n.now += 1L << 30; continue; }
            var p = ready.FirstOrDefault(x => !x.none && x.early <= cycle && x != n) ?? n.outs.FirstOrDefault(e => e.to.need == 1 && e.late == 0 && e.to.early <= cycle)?.to; if (p is null) continue; if ((decoder(n) == 3) == (decoder(p) == 3)) { n.now = n.first + 8; p.now = p.first + 8; }
        }
    }
    /// <summary>SchmdShouldDelayForMacroFusion 100e5a30: a comparison the processor joins with the jump waits until it is the last thing in front of it</summary>
    static bool fuses(DagNode n) {
        if (n.go != 1) return false; var t = n.outs[0].to; if (t.none || !t.at.instr || t.at.op != 0xff || t.need == 1 || n.none || !n.at.instr || n.at.src.no) return false;
        Tu a = n.at.src, b = a.next; static bool global(Tu o) => !o.no && o.kind == 2 && o.sym.cls is 7 or 8 && !o.no && o.kind == 2; static bool isreg(Tu o) => !o.no && o.kind == 1; long op = n.at.op, cc = t.at.cc & 0x1f;
        if (op is 3 or 0xa or 0x29e) { if (!isreg(a) || global(b)) return false; } else if (op is 0x32 or 0x2a4) { if (!isreg(a) && !isreg(b) || global(a) || global(b)) return false; } else if (op is 0x75 or 0xf7) { if (!isreg(a)) return false; } else return false;
        return cc is >= 1 and <= 6 || cc is >= 7 and <= 0xa && op is not (0x75 or 0xf7) || cc is >= 0xb and <= 0x10 && op is 0xa or 0x2a4 && cc is >= 0xb and <= 0x10;
    }
    /// <summary>the tuples of the stretch in their new order behind `last`; gives the last one</summary>
    public Tu order(Tu last) {
        int idle = 0;
        priorities(); DagNode start = N[0], exit = N[^1]; start.issued = true; foreach (var e in start.outs) { e.to.need--; if (e.to.need == e.to.loose) add(e.to); }
        while (ready.Count > 0 && ready[0] != exit) {
            weigh(); if (ready.Count > 1) { var L = ready.ToList(); ready.Clear(); foreach (var n in L) add(n); }
            var P = new List<DagNode>(); while (P.Count < 3 && pick(P.Count, exit) is { } n) P.Add(n);
            if (P.Count is 2 or 3) foreach (var n in P) n.at.bd &= ~4L;
            foreach (var n in P) { Schedule.tie(last, n.at); last = n.at; issued++; if (n.at.op is > 0 and < 0x4f5) busy[n.unit] = Math.Max(busy[n.unit], 0) + n.late; }
            cycle++; for (int i = 0; i < 5; i++) busy[i]--; idle = P.Count > 0 ? 0 : idle + 1; if (idle > 2000 || cycle > 100000) throw new NotImplementedException("SchSchedGraph does not end");
        }
        return last;
    }
    /// <summary>SchSelectInstrs 100e5600: one instruction of a cycle</summary>
    DagNode? pick(int place, DagNode exit) {
        DagNode? n = null; long wait = 0; foreach (var x in ready) {
            if (x == exit) return null; if (busy[x.unit] >= LIMIT[x.unit] || rare(x) && special != 0 && (issued - special + place) % 4 != 2 && cycle - since < 100 || fuses(x)) continue;                                             // SchmdGetK8FuncUnit 100e5950
            if (x.ins.Any(e => e.breaks >= 0x10 && !e.from.issued && e.from.need == e.from.loose && e.from.early <= cycle + 1)) continue; wait = Math.Max(0, busy[x.unit]); if (x.early <= cycle + wait) { n = x; break; }
        }
        if (n is null) return null; look?.Invoke(n, wait); if (rare(n)) { since = cycle; special = issued + 1 + place; } ready.Remove(n); n.issued = true;
        if (n.need != 0) { foreach (var e in n.ins.ToList()) if (!e.from.issued) { split(e); if (n.need == 0) break; } }
        else if (latest is { } l && l.at.op == 0x114 && l.outs.FirstOrDefault(e => e.to == n && e.breaks is 6 or 8 or 10 && e.to == n) is { } f) { l.go++; n.need++; n.loose++; split(f); m.hit("schedule: an address goes into its user"); }
        foreach (var e in n.outs) { var t = e.to; t.early = Math.Max(t.early, cycle + wait + e.late); bool was = t.need == t.loose; if (e.breaks != 0) t.loose--; t.need--; if (!was && t.need == t.loose) add(t); }
        latest = n; return n;
    }

    /// <summary>SchmdBreakDep 100e5fa0: the two change places, the address of the user changes</summary>
    void split(DagEdge e) {
        Tu p = e.from.at, n = e.to.at, user = e.breaks < 0x10 ? n : p, by = e.breaks < 0x10 ? p : n; var a = memory(user)!; int kind = e.breaks; m.hit($"schedule: broken, kind {kind:x}"); Tu none = m.tu(0);
        void shift(long c) { var r = by.dst.phys; long d = a.disp; if (isreg(a.@base, r)) d += c; if (isreg(a.index, r)) d += c << scale(a); a.disp = wrap(d); }
        long number() => wrap(by.srcs().ElementAt(1).val); void like(Tu to, Tu from) { m.w32(to.p + 0x24, m.u32(from.p + 0x24)); to.phys = from.phys; } var l = kind is >= 5 and <= 10 or 0x13 or 0x14 ? by.srcs().First(o => o.kind == 5) : none;
        switch (kind) {
            case 1: case 0x11: shift(number()); break; case 3: case 0x10: shift(-number()); break; case 0xb: case 0x16: shift(1); break; case 0xc: case 0x15: shift(-1); break;
            case 5: case 6:
                foreach (var o in new[] { a.@base, a.index }) if (!o.no) user.drop(o); a.@base = a.index = none;
                Tu take(Tu from) { if (from.no) return none; var c = m.copy(from); c.fl |= 0x80; user.append(c); c.fl |= 0x40; return c; }
                a.@base = take(l.@base); a.index = take(l.index); a.op = l.op; a.fl = a.fl & ~0xfL | l.fl & 0xf; m.w32(a.p + 0x2c, m.u32(l.p + 0x2c)); a.disp = wrap(a.disp + l.disp); break;
            case 7: case 8: like(a.@base, l.@base.no ? l.index : l.@base); m.w32(a.p + 0x2c, m.u32(l.p + 0x2c)); a.disp = wrap(a.disp + l.disp); break;
            case 9: case 10: m.w32(a.p + 0x2c, m.u32(l.p + 0x2c)); a.disp = wrap(a.disp + (l.disp << scale(a))); if (!l.@base.no) like(a.index, l.@base); else { like(a.index, l.index); a.fl = a.fl & ~0xfL | (long)(scale(a) + scale(l)); } break;
            case 0x13: a.disp = wrap(a.disp - l.disp); break; case 0x14: a.disp = wrap(a.disp - (l.disp << scale(a))); break; default: throw new NotImplementedException($"SchmdBreakDep: kind {kind:x}");
        }
        e.from.outs.Remove(e); e.to.ins.Remove(e); e.from.go--; e.to.need--; if (e.breaks != 0) e.to.loose--; if (e.from.go == 0) ahead(e.from);
        int i = saves.IndexOf(p), k = saves.IndexOf(n); if (i >= 0 && k < 0) saves.Insert(i + 1, n); else if (i >= 0 && k < i) { saves.Insert(i + 1, n); saves.RemoveAt(k); }                              // SchmdUpdateProLogList 100e6460
        n.bd &= ~4L; p.bd &= ~4L;
    }
}
