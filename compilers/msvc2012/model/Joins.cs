using System;
using System.Collections.Generic;
using System.Linq;
using E = model.FgDoEarlyLateFlowOptsOnce;
namespace model;

/// <summary>what the joins of the late flow pass share: when two instructions are the same one, and what the one that stays takes over from the one that goes (chapter 17 of the notes)</summary>
public static class Tails {
    static bool label(Tu x) => x.kind == 0x1a || x.op == 0x59e;
    static long goal(Tu x) => x.src is { no: false, kind: 4 } o && x.m.u8(o.sym.p + 0x34) == 3 ? x.m.u32(o.sym.p + 0x37) : 0;
    static bool machine(Tu x) => x.op is > 0 and < 0x4f5;
    /// <summary>FgMdInstrsMatch 100b53a0. The sets of places do not count; two jumps are equal too when their labels stand side by side</summary>
    public static bool same(Tu a, Tu b) {
        var m = a.m; if (a.kind == 0x1a || b.kind == 0x1a || a.op != b.op) return false; bool srcs() => Again.alike(a.srcs(), b.srcs()); bool dsts() => Again.alike(a.dsts(), b.dsts());
        switch (a.kind) {
            case 0x16: return a.op switch { 0x595 => false, 0x597 or 0x59e => true, 0x5a0 => m.u32(a.p + 0x28) == m.u32(b.p + 0x28), _ => false };                      // FgPragmasMatch 101c2050
            case 0xc or 0xd or 0xf: return a.size == b.size && dsts() && srcs();
            case 0xe: return srcs() && dsts() && m.u32(a.p + 0x48) == m.u32(b.p + 0x48) && (machine(a) && machine(b) || m.u8(a.p + 0x40) == m.u8(b.p + 0x40));
            case 0x11:
                if (((a.cc ^ b.cc) & 0x1f) != 0) return false; if (srcs()) return true; long p = goal(a), q = goal(b); if (p == 0 || q == 0 || m.tu(p).next.p != q && m.tu(q).next.p != p) return false;
                m.hit("join: jumps to two labels side by side"); return Again.alike(a.srcs().Skip(1), b.srcs().Skip(1));
            case 0x14: return a.op switch { 0x577 => a.size == b.size && dsts() && srcs(), 0x580 => true, 0x581 => m.u32(m.u32(a.p + 0x3c) + 8) == m.u32(m.u32(b.p + 0x3c) + 8) && m.u32(m.u32(a.p + 0x3c) + 0xc) == m.u32(m.u32(b.p + 0x3c) + 0xc), _ => false };
            default: return false;
        }
    }
    static void put(Tu x, Tu at) { x.cut(); x.before(at); }
    /// <summary>FgRelocateLabelsForMerge 10178ac0: the labels between two instructions of the piece that goes get the same place in the piece that stays; a label that meets a label there gives its jumps away. Then FgRemoveDeadRelocatedLabels 10178a60</summary>
    public static void labels(Tu from, Tu end, Tu to, Tu last, long pass, bool all) {
        var m = from.m; var gone = new List<Tu>(); Tu t = from.next, u = to.next;
        while (t != end) {
            while (label(t)) {
                var l = t; t = t.next; if (u.kind != 0x1a) { if (l.kind == 0x1a || all) put(l, u); continue; } if (l.kind != 0x1a) { if (all) put(l, u); continue; }
                long had = m.u32(u.p + 0x30); l.cut(); l.after(u); foreach (var j in E.users(l).ToList()) E.move(j, u); gone.Add(l); m.hit("join: a label meets a label");
                for (long c = m.u32(u.p + 0x30); c != 0 && c != had; c = m.u32(c + 4)) m.w32(c + 0x18, m.tu(m.u32(c + 0x10)) is { kind: 0x11 } j && E.always(j) ? pass : 0xffffffff);          // FgSetBranchPassCount 10178bb0
            }
            while (label(u) && u != last) u = u.next; if (u != last) { t = t.next; u = u.next; }
        }
        gone.Reverse(); sweep(gone);
    }
    static void sweep(List<Tu> gone) { foreach (var l in gone) if (!E.kept(l) && l.m.u32(E.name(l) + 0x3f) == 0) l.dropLabel(); }
    /// <summary>FgMergeInterferenceInfo 10178800: the instruction that stays may touch all the places the other one touches. The scheduler keeps the order for both</summary>
    public static void places(Tu first, Tu a, Tu second, Tu b, Tu skip = null!) {
        static bool mark(Tu x) => x.kind is 0x1a or 0x16;
        while (!a.no && !b.no) {
            while (mark(a) && a != first) a = a.prev; while ((mark(b) || b.kind == 0x19 || skip is not null && b == skip) && b != second) b = b.prev; if (!a.instr) break;
            foreach (var o in more(a.dsts(), b.dsts())) b.appendDst(o); foreach (var o in more(a.srcs(), b.srcs())) b.append(o);
            while (mark(a) && a != first) a = a.prev; while (mark(b) && b != second) b = b.prev; if (a == first || b == second) break; a = a.prev; b = b.prev;
        }
    }
    /// <summary>FgGetInterfInfoToMerge 101788f0: a set for each place of the first list the second one does not name, the last one first</summary>
    static List<Tu> more(IEnumerable<Tu> A, IEnumerable<Tu> B) {
        static long number(Tu o) => o.kind == 6 ? o.aset : o.m.u32(o.p + 0x24); var other = B.Where(o => o.kind is 6 or 0xb).ToList(); var R = new List<Tu>();
        foreach (var o in A.ToList()) if (o.kind is 6 or 0xb && !other.Any(x => x.kind == o.kind && number(x) == number(o))) R.Insert(0, set(o.m, number(o)));
        if (R.Count > 0) R[0].m.hit("join: more places to touch"); return R;
    }
    /// <summary>Tuple::MakeSymSet 10047d60</summary>
    static Tu set(Mem m, long n) { var y = m.make(0xb, 0x50c, m.glob(0x103f3874)); m.w32(y.p + 0x24, n); foreach (long f in new[] { 0xec00L, 0xebf8 }) if (m.T(f) != 0) m.put(m.T(f), n); return y; }
    /// <summary>Tuple::FindOrMakeAnAdjacentLabel 10181300</summary>
    public static Tu near(Tu x) { var l = x.instr ? x.next : x; while (l.kind == 0x19) l = l.next; return l.kind == 0x1a ? l : x.m.label(x, new Bl(x.m, 0)); }
    /// <summary>Tuple::RemoveRange 10086fc0: everything from the first tuple up to the end, the end itself stays</summary>
    public static void clear(Tu x, Tu end) {
        while (x != end) { var n = x.next; if (x.kind is 0x11 or 0x13) { x.unhook(); x.remove(); } else if (x.kind == 0x1a) x.dropLabel(); else if (x.kind != 0x19) x.remove(); x = n; }
    }
    /// <summary>one of the two pieces, taken apart from its end (FgDagUseTailNode 100b7150) or from its start (FgDagUseHeadNode 100b7070): ready is what nothing left depends on, or what depends on nothing left</summary>
    sealed class Piece {
        readonly Tu rim; readonly bool front; public DagNode? head, tail; public Tu anchor; public bool moved;
        /// <summary>`rim` = the jump or label the piece stands in front of (or behind)</summary>
        public Piece(Mem m, Tu start, Tu end, Tu rim, bool front) {
            this.rim = rim; this.front = front; anchor = m.tu(0); var g = new Dag(m, start, end, false);
            foreach (var n in g.nodes) if (!n.none && n.at.kind == 0x16 && n.at.op == 0x59e) { foreach (var e in n.outs) e.to.ins.Remove(e); foreach (var e in n.ins) e.from.outs.Remove(e); n.outs.Clear(); n.ins.Clear(); }          // FgDagRemoveUserLabelNodes 100b61e0
            use(front ? g.nodes[0] : g.nodes[^1]);
        }
        void use(DagNode n) {
            foreach (var e in (front ? n.outs : n.ins).ToList()) {
                e.from.outs.Remove(e); e.to.ins.Remove(e); var a = front ? e.to : e.from; if ((front ? a.ins : a.outs).Count != 0) continue; if (a.none) { use(a); continue; }
                if (head == null) { a.before = null; head = a; } else { tail!.after = a; a.before = tail; } a.after = null; tail = a;
            }
        }
        /// <summary>the node leaves the list of ready ones, its own links stay as they are (FgDagRemoveFromReadyList 101a0540)</summary>
        public void leave(DagNode n) { if (head == n) head = n.after; else n.before!.after = n.after; if (tail == n) tail = n.before; else n.after!.before = n.before; }
        /// <summary>the node goes to its place beside those taken before, with the marks 0x59e in front of it (FgDagMoveUserLabels 1019dd20). `still`: the loop inversion counts an equal instruction in the wrong direction (FgDagUseHeadNode instead of FgDagUseTailNode), so nothing in front of it ever becomes ready</summary>
        public bool take(DagNode n, bool still = false) {
            var x = n.at; var before = x.prev; var at = anchor.no ? rim : anchor; x.cut(); if (front) x.after(at); else x.before(at); anchor = x; var z = x; bool any = false;
            for (var y = before; !y.no && !y.instr && y.kind != 0x1a;) { var p = y.prev; if (y.op == 0x59e) { put(y, z); z = y; any = true; } y = p; } if (!front && !still) anchor = z; leave(n); if (!still) use(n); return any;
        }
    }
    /// <summary>FgDagFindStartTuple 100b8c60: how far back a piece can go, at most thirty tuples. For speed a jump with a condition is its first tuple, for size it goes on</summary>
    static Tu start(Tu x, Tu other) {
        var m = x.m; for (int i = 0; ;) {
            x = x.prev; if (x.kind == 0x16 && x.op is not (0x59e or 0x5a0 or 0x597) || x == other || x.kind is 0x17 or 0x19 or 0xf || x.kind == 0x11 && E.marked(x)) return x.next;
            if (x.kind == 0x11 && !E.always(x) && m.T(0xdd08) != 0 || ++i == 30) return x;
        }
    }
    /// <summary>FgTryTailMerge 100b6d60 (17.14): `J: jmp L` and what falls into L end alike, in any order the dependences allow. The copy in front of L stays, in the order of the walk</summary>
    public static bool falling(Tu j) {
        var m = j.m; if (m.T(0x1073c) != 0) throw new NotImplementedException("FgTryTailMerge with a profile"); var l = j.label(); Tu p = start(j, l); if (p == j) return false; var q = start(l, j); if (q == l) return false;
        Piece A = new(m, p, j.prev, j, false), B = new(m, q, l.prev, l, false); bool any = false, more;
        do {
            more = false; for (var b = B.head; b != null; b = b.after) {
                if (b.at.kind == 0x1a) { more = true; B.take(b); continue; } var a = A.head;
                for (; a != null; a = a.after) { if (a.at.kind == 0x1a) { more = true; A.take(a); A.moved = true; } else if (same(b.at, a.at) && a.at.op != 0x577) break; }
                if (a == null) continue; any = more = true; B.take(b); A.moved |= A.take(a);
            }
        } while (more);
        if (!any) return false; m.hit("join: a jump and what falls into its goal"); Tu x = A.anchor.prev, y = B.anchor.prev; if (A.moved) labels(x, j, y, l, 0xffffffff, true);
        places(x.next, j.prev, y.next, l.prev); if (m.T(0x1077c) != 0) throw new NotImplementedException("FgTryTailMerge with a profile"); E.move(j, near(y)); clear(x.next, j); return true;
    }

    /// <summary>FgIsInvBranch 101c1f80: in front of `at` stands a jump with the opposite condition of `j` that goes to the place directly behind it</summary>
    static Tu opposite(Tu at, Tu j) {
        var m = j.m; Tu none = m.tu(0), x = at.prev; while (x.kind == 0x1a) x = x.prev;
        if (x.kind != 0x11 || m.u32(x.p + 0x3c) == 0 || (x.cc & 0x1f) != m.u8(m.at(0x100025a4) + (j.cc & 0x1f)) || x.label().no) return none;
        var t = x.label().prev; while (t.kind == 0x1a) t = t.prev; return t == j ? x : none;
    }
    /// <summary>FgTryLoopInversion 100b48c0 (17.15), only for size: the test at the head of a loop and the one at its end are equal; the one at the head goes, the loop is entered by a jump to the test at the end</summary>
    public static bool turning(Tu j) {
        var m = j.m; if (m.T(0x1073c) == 1 || m.T(0xdd08) != 0) return false; if (m.T(0x1073c) != 0) throw new NotImplementedException("FgTryLoopInversion with a profile");
        var l = j.label(); var k = opposite(l, j);
        if (k.no) {
            Tu? way = null; foreach (var x in E.users(l)) if (E.always(x) && !(k = opposite(x, j)).no) { way = x; break; } if (way is null) return false;
            for (var y = k.next; y != way.next; y = y.next) if (y.kind != 0x11) return false;
        }
        Tu p = start(j, k), q = start(k, l); if (p == k || q == l) return false; if (p == j || q == k) throw new NotImplementedException("FgTryLoopInversion: nothing in front of the jump");
        Piece A = new(m, p, j.prev, j, false), B = new(m, q, k.prev, k, false); bool any = false, more;
        do {
            more = false; for (var a = A.head; a != null; a = a.after) {
                if (a.at.kind == 0x1a) { more = true; A.take(a); A.moved = true; continue; } var b = B.head;
                for (; b != null; b = b.after) { if (b.at.kind == 0x1a) { more = true; B.take(b); } else if (same(a.at, b.at)) break; }
                if (b == null) continue; any = more = true; A.take(a, true); B.take(b, true);
            }
        } while (more);
        if (!any) return false; m.hit("join: two tests of a loop"); Tu u = A.anchor.prev, v = B.anchor.prev; if (A.moved) labels(u, j, v, k, 0xffffffff, true);
        var next = j.next; clear(u.next, next); Load.line(m, v.line); var goal = m.label(v, new(m, 0)); Load.line(m, u.line); m.jump(goal, u).op = 0x103; return true;
    }

    // ---- the ends of several jumps to one label
    static bool guarded(Tu l) => l.kind == 0x1a && (l.m.u16(E.name(l) + 0x47) & 8) != 0;
    /// <summary>MdmCanShrinkWrap 10178310, and a register is saved later than at the start</summary>
    static bool wrapped(Mem m) {
        long f = m.T(0xdccc), g = m.u32(f + 0xe4), h = m.u32(f + 0xe8);
        return m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0 && m.T(0xdd08) != 0 && (g & 0x4a81800) == 0 && (h & 0x2060100) == 0 && (m.u8(f + 0x5c) & 1) == 0 && m.T(0x1073c) != 1 && m.u32(f + 0xac) != 0;
    }
    /// <summary>matchedFullBlocks 10178a20: both walks reach the start of the list together, and everything on the way was equal</summary>
    static bool level(Tu a, Tu b, int n) { int i = 0; for (; !a.no && !b.no; i++) { if (n < i) return false; a = a.prev; b = b.prev; } return n >= i && a.no && b.no; }
    readonly record struct Ends(Tu x, Tu y, int n, bool left, bool right, bool round);
    /// <summary>back from both jumps, one instruction at a time, as long as they are equal (FgDoCommonTailMerge 100b4e10, FgDoCommonHeadMerge 10177ff0)</summary>
    static Ends? walk(Tu a, Tu b, long pass, bool heads) {
        if (!machine(a) || !machine(b)) return null; var m = a.m; var l = a.label(); Tu x = a, y = b; bool wraps = wrapped(m), seen = false, special = false, left = false, right = false, round = false; int n = 0; bool passed(Tu t) => t.kind == 0x1a || !heads && t.op == 0x59e;
        for (;;) {
            y = y.prev; for (x = x.prev; passed(x); x = x.prev) { bool g = guarded(x); if (!heads || !g) left = true; if (g) break; if (!heads && x == l) round = true; }
            for (; passed(y); y = y.prev) { bool g = guarded(y); if (!heads || !g) right = true; if (g) break; }
            if (x == b || y == a) break; if (!seen && (x.kind == 0xe || branch(x))) { seen = true; if (left && right) { m.hit("join: labels in front of a call or a jump inside equal ends"); labels(x, a, y, b, pass, false); left = false; } }
            if (n > 0 && (x.kind is 0xf or 0x13 || x.kind == 0x11 && E.always(x))) break; if ((x.op == 0x54e || y.op == 0x54e) && (m.u32(m.T(0xdccc) + 0xe4) & 0x800000) != 0) break;
            if (wraps && x.op is 0x7e or 0x80 or 0x81 or 0x82 or 0x141) special = true; if (!same(x, y)) break; if (!heads || x.op != 0x59e) n++;
        }
        if (special && wraps && !level(a, b, n)) { m.hit("join: equal ends with a saved register stay"); return null; } return guarded(x) || guarded(y) ? null : new(x, y, n, left, right, round);
    }
    /// <summary>FgTailMergeWithoutCheck 10197990: is the equal piece a whole block, or does the way on lead straight to the end of the function?</summary>
    static bool free(Tu x, Tu j) {
        if (x.kind == 0xf || x.kind == 0x11 && E.always(x)) return true; if (x.kind != 0x11 || E.marked(x) || j.next is not { no: false, kind: 0x1a } l || x.label() != l) return false; int jumps = 0;
        for (var t = j; !t.no; t = t.next) { if (t.kind == 0x11 && E.always(t)) { if (t.label().no || ++jumps > 7) return false; t = t.label(); } else if (t.kind is 0x11 or 0x13) return false; else if (t.op == 0x597) return true; } return false;
    }
    /// <summary>FgDoCommonTailMerge 100b4e10 (17.12): one of two equal ends goes, its jump leads into the other one. For speed only when it costs nothing or saves more than twenty bytes</summary>
    static bool common(Tu a, Tu b, long pass, ref bool turned) {
        var m = a.m; if (E.marked(a) || E.marked(b) || walk(a, b, pass, false) is not { } w) return false; turned = false; if (w.n == 0) return false; bool speed = m.T(0xdd08) != 0; int limit = speed ? 20 : 2;
        if (w.n == 1 && speed) { var p = a.prev; while (!p.no && !p.instr) p = p.prev; if (branch(p)) return false; } Tu x = w.x, y = w.y; bool left = w.left, other = false;
        if (w.round || speed && !free(x, a)) {
            if (free(y, b)) other = true; else {
                long size = 0, c = m.u16(a.p + 0x24), d = m.u16(b.p + 0x24); for (var p = x.next; size < limit; p = p.next) { if (p.instr) size += Encode.size(m, p); if (p == a) break; } size += Math.Max(c, d);
                if (size <= limit) { if (!(x.kind is 0xf or 0x13 || x.kind == 0x11 && E.always(x))) return false; m.hit("join: a whole equal block"); } m.w16(b.p + 0x24, Math.Min(size + d, limit)); if (w.round) other = true;
            }
        }
        if (other) { m.hit("join: the end in front of the first jump goes"); turned = true; (x, y) = (y, x); (a, b) = (b, a); left = w.right; } m.hit("join: equal ends of two jumps");
        if (left) labels(x, a, y, b, pass, true); places(x.next, a.prev, y.next, b.prev); E.move(a, near(y)); clear(x.next, a); if (a.op == 0x54e && b.prev.kind != 0xf) { a.op = 0x547; m.w32(m.tls + 0xdc60, 1); m.hit("join: the way out behind a call that does not come back"); } if (x.kind == 0x13 || x.kind == 0x11 && E.always(x)) E.dead(m, x); return true;
    }
    /// <summary>FgTryCommonTailMerge 100b4d10: every jump to the label against every later one in the label's list; -1 = finished, else the number of the last round</summary>
    public static bool ends(Tu l) {
        var m = l.m; if (m.T(0x1073c) == 1) return false; if (m.T(0x1073c) != 0) throw new NotImplementedException("FgTryCommonTailMerge with a profile"); Tu jump(long c) => m.tu(m.u32(c + 0x10)); long next(long c) => m.u32(c + 4);
        for (long c = m.u32(l.p + 0x30); c != 0; c = next(c)) if (jump(c) is { kind: 0x11 } j && E.always(j)) { m.w32(c + 0x18, 0); m.w16(j.p + 0x24, 0); } else m.w32(c + 0x18, 0xffffffff);
        bool any = false; for (long pass = 1; ; pass++) {
            long a = m.u32(l.p + 0x30); while (a != 0 && m.u32(a + 0x18) == 0xffffffff) a = next(a); if (a == 0) return any; bool turned = false;
            for (long b = next(a); b != 0;) {
                if (m.u32(b + 0x18) < pass) { if (common(jump(b), jump(a), pass, ref turned)) { any = true; if (turned) break; b = next(a); continue; } m.w32(b + 0x18, pass); } b = next(b);
            }
            if (!turned) m.w32(a + 0x18, 0xffffffff);
        }
    }
    /// <summary>FgTryCommonHeadMerge 100b2a00 with FgDoCommonHeadMerge 10177ff0: nothing falls into the label, so two equal ends in front of it become its beginning, however short they are</summary>
    public static bool starts(Tu l) {
        var m = l.m; if (m.T(0x1073c) == 1) return false; var p = l.prev; while (!p.no && !p.instr) p = p.prev; if (p.no || p.kind != 0xf && !(p.kind == 0x11 && E.always(p))) return false;
        bool fits(Tu j) => j.kind == 0x11 && E.always(j) && !E.marked(j); long next(long c) => m.u32(c + 4);
        for (long c = m.u32(l.p + 0x30); c != 0; c = next(c)) {
            var a = m.tu(m.u32(c + 0x10)); if (!fits(a)) continue;
            for (long d = next(c); d != 0; d = next(d)) {
                var b = m.tu(m.u32(d + 0x10)); if (!fits(b) || walk(a, b, 0, true) is not { n: > 0 } w) continue; if (m.T(0x1073c) == 2) throw new NotImplementedException("FgDoCommonHeadMerge with a profile"); m.hit("join: equal ends become the beginning of the goal");
                if (w.left) labels(w.x, a, w.y, b, 0, true); places(w.x.next, a.prev, w.y.next, b.prev); var to = w.y.next; if (to.kind != 0x1a) to = m.label(l.prev, new Bl(m, 0));
                for (var t = w.y.next; t != b;) { var n = t.next; put(t, l); t = n; } clear(w.x.next, a); E.move(a, to); E.move(b, to); return true;
            }
        }
        return false;
    }

    // ---- beginnings
    /// <summary>FindPrevLabelOrInstrBB 100b57a0</summary>
    static Tu back(Tu x) { for (x = x.prev; !x.no && x.kind != 0x19; x = x.prev) if (x.instr || x.kind == 0x1a) return x; return x.m.tu(0); }
    static Tu step(Tu x, bool forward) { do x = forward ? x.next : x.prev; while (!x.no && !x.instr && x.kind != 0x1a); return x; }
    static Sy flags(Mem m) => m.sy(m.T(0x113f4) + 0x89e4);
    static bool branch(Tu x) => x.kind == 0x11 && !E.always(x);
    /// <summary>FgOnePathToLabel 100b4840: only one jump leads here, and nothing falls in</summary>
    static bool lonely(Tu l) => !E.shared(l) && l.m.u32(E.name(l) + 0x3f) == 1 && back(l) is { no: false } p && (p.kind == 0xf || E.always(p) && goal(p) != l.p);
    /// <summary>FgDagFindEndTuple 100b6190</summary>
    static Tu finish(Tu x, Tu end) { for (int i = 0; i < 30; i++) { x = x.next; if (x.kind is 0x1a or 0x18 or 0x19 || x.kind == 0x16 && x.op != 0x59e || x == end || x.kind == 0x11 && E.marked(x)) return x.prev; } return x; }
    static bool hits(Tu x, Tu o) => x.instr && x.dsts().Any(d => d.meets(o)); static bool uses(Tu x, Tu o) => x.instr && x.srcs().Any(d => d.meets(o)) || hits(x, o);
    /// <summary>FgTupInterferesWithCCSetter 1016c070: may the instruction go in front of the comparison?</summary>
    static bool blocks(Tu a, Tu b, Tu setter) {
        var f = flags(a.m); if (a.srcs().Any(o => hits(setter, o)) || setter.srcs().Any(o => hits(a, o))) return true;
        foreach (var x in new[] { a, b }) foreach (var o in x.dsts()) {
            if (o.kind != 1 || o.phys.@base != f) { if (uses(setter, o)) return true; continue; } if (!o.sym.def.no) return true; if (!uses(setter, o)) continue; bool again = false;
            for (var y = x.next; !y.no && y.kind != 0x1a; y = y.next) if (y.instr) { if (Free.touches(y.srcs(), f)) return true; if (Free.touches(y.dsts(), f)) { again = true; break; } } if (again) break;
        }
        return false;
    }
    /// <summary>FgTryHeadMerge 100b4540 (17.13): both ways of `if (c)` begin alike, in any order the dependences allow. The equal part goes in front of the comparison when it can, else between it and the jump</summary>
    public static bool heads(Tu j) {
        var m = j.m; if (m.T(0x1073c) != 0) throw new NotImplementedException("FgTryHeadMerge with a profile"); var l = j.label(); if (!lonely(l)) return false; var p = finish(j, m.tu(0)); if (p == j) return false; var q = finish(l, j); if (q == l) return false;
        Piece A = new(m, j.next, p, j, true), B = new(m, l.next, q, l, true); var f = j.src.next.phys; bool cuts(Tu x) => x.instr && Free.touches(x.dsts(), f); var at = j.prev; bool early = cuts(at) && !Free.touches(at.srcs(), flags(m)); if (!early) at = j; bool any = false, more;
        do {
            more = false; bool stopped = false; for (var a = A.head; a != null; a = a.after) {
                var b = B.head; while (b != null && !same(a.at, b.at)) b = b.after; if (b == null) continue; if (early) { if (blocks(a.at, b.at, at)) { stopped = true; continue; } } else if (cuts(a.at)) { A.leave(a); B.leave(b); continue; }
                A.take(a); B.moved |= B.take(b); more = true;
            }
            if (early && !more && stopped) { if (!A.anchor.no && !B.anchor.no) { m.hit("join: equal beginnings in front of the comparison, then behind it"); above(A, B, j, l, at); A.anchor = B.anchor = m.tu(0); any = true; } at = j; early = false; more = true; }
        } while (more);
        if (A.anchor.no || B.anchor.no) return any; m.hit(at == j ? "join: equal beginnings in front of the jump" : "join: equal beginnings in front of the comparison"); above(A, B, j, l, at); return true;
    }
    /// <summary>FgDoHeadMerge 101a8480. The sets of places are not joined here</summary>
    static void above(Piece A, Piece B, Tu j, Tu l, Tu at) { Tu p = A.anchor.next, q = B.anchor.next; if (B.moved) labels(l, q, j, p, 0xffffffff, true); if (at != j) put(at, p); put(j, p); clear(l.next, q); }

    // ---- comparisons
    public static bool setter(Tu x) => x.op is > 0 and < 0x4f5 && (x.m.glob(0x10009fd8 + x.op * 8) & 0x80000000) != 0;
    static bool pair(Tu x) => (x.bd & 4) != 0;
    /// <summary>FgFindCompare 100b4400: the next one that writes the flags; a label somebody uses and a jump without a condition end the search</summary>
    public static Tu writer(Tu x, bool forward) {
        for (var f = flags(x.m); ;) {
            x = step(x, forward); if (x.no) return x; if (x.kind == 0x1a) { if (x.m.u32(E.name(x) + 0x3f) == 0 && !E.shared(x)) continue; return x; }
            if (x.kind is 0xf or 0x13 || x.kind == 0x11 && (E.always(x) || E.marked(x)) || Free.touches(x.dsts(), f)) return x;
        }
    }
    /// <summary>ItfKilledInRange 100dcfd0: does anything from the first tuple to the last one write the operand?</summary>
    internal static bool killed(Tu first, Tu last, Tu o) { for (var x = first; x != last.next; x = x.next) if (hits(x, o)) return true; return false; }
    static bool killed(Tu first, Tu last, IEnumerable<Tu> L) => L.ToList().Any(o => killed(first, last, o));
    /// <summary>ListUsesReg 10185ee0: is the register read before it is written, on any way from here?</summary>
    static bool read(Tu x, Sy r, HashSet<long> seen) {
        for (; x.kind != 0x18; x = x.next) {
            if (x.instr) {
                if (Free.touches(x.srcs(), r)) return true; if (Free.touches(x.dsts(), r) || x.kind == 0xf) return false;
                if (x.kind == 0x11) { long l = goal(x); if (l == 0) return true; if (E.always(x)) x = x.m.tu(l); else if (read(x.m.tu(l), r, seen)) return true; }
            }
            if (x.kind == 0x1a && !seen.Add(x.p)) return false;
        }
        return false;
    }
    /// <summary>FgAreSameCompare 10185d70: the same comparison, or the same one with its sides exchanged. Then the first one can be turned round (`turn`), when only its jump reads the flags</summary>
    static bool equal(Tu a, Tu b, Tu by, bool turn, bool strict) {
        var m = a.m; if (same(a, b)) return true; if (by.kind != 0x11 || m.u32(by.p + 0x3c) == 0 || setter(a) && (m.glob(0x10009fd8 + a.op * 8) & 0x4084000) != 0) return false;
        if (a.op != b.op || a.size != b.size || !Again.leaf(a.src, b.src.next) || !Again.leaf(a.src.next, b.src) || !Again.leaf(a.dst, b.dst)) return false; if (a.op != 0x32) return true;
        if (back(by) != a || read(E.ahead(by), by.src.next.phys, []) || read(E.ahead(by.label()), by.src.next.phys, []) || m.u8(m.at(0x10002654) + (by.cc & 0x1f)) == 0) return false;
        if (turn) { m.hit("join: a comparison turned round"); E.mirror(by); var x = a.src; var y = x.next; var z = y.next; a.src = y; y.next = x; x.next = z; } else if (strict) return false; return true;
    }
    /// <summary>FgCompareMergeHelper 100b4bb0: is `c` behind the user `t` of the comparison `a` the same comparison, with nothing changed on the way? The answer is who reads its flags</summary>
    static Tu again(Tu a, Tu t, Tu c, bool taken, bool lost = false) {
        var m = a.m; var no = m.tu(0); if (c.no || !setter(c) || a == c || !equal(a, c, t, taken, false) || pair(a) != pair(c)) return no;
        var from = branch(t) && taken ? t.label() : t; while (from.next.kind == 0x16) from = from.next; var first = c; if (pair(a)) { first = c.prev; var p = a.prev; if (pair(first) != pair(p) || killed(p, t, p.srcs())) return no; }
        if (first != from.next && killed(from.next, first.prev, c.srcs())) return no; if (strings(c) && first != from.next && killed(from.next, first.prev, result(c))) lost = true;
        if (lost) { // the index of the first comparison is gone: the second one can only go when nobody reads its own
            var y = c; var r = c.dst.phys; do y = step(y, true); while (!y.no && (y.instr && y.kind is not (0xf or 0x11 or 0x13) && !Free.touches(y.srcs(), r) && !Free.touches(y.dsts(), r) || y.kind == 0x1a && idle(y)));
            if (y.no || !y.instr || !Free.touches(y.dsts(), r) || Free.touches(y.srcs(), r)) return no;
        }
        var reader = step(c, true); Tu f; if (reader.kind == 0x11 && m.u32(reader.p + 0x3c) != 0) f = reader.src.next; else { f = m.reg(m.glob(0x103e7364), m.sy(m.T(0x113f4) + 0x161 * 100)); f.phys = m.sy(m.T(0x113f4) + 0x161 * 100); }
        return from != first.prev && killed(from, first.prev, f) ? no : reader;
    }
    /// <summary>FgCanRemoveLabel: a label nobody uses</summary>
    static bool idle(Tu l) => l.m.u32(E.name(l) + 0x3f) == 0 && !E.shared(l);
    static Tu result(Tu x) { var r = x.m.reg(x.dst.type, x.dst.phys); r.phys = x.dst.phys; return r; }
    /// <summary>the search of FgDoLateFlowOptsOnce behind a comparison of strings: the first one that needs its index, unless flags or index are written before</summary>
    public static Tu indexed(Tu x) {
        var m = x.m; var f = flags(m); var r = x.dst.phys; for (var y = step(x, true); !y.no; y = step(y, true)) {
            if (y.kind == 0x1a && idle(y)) continue; if (!y.instr) return m.tu(0); bool reads = Free.touches(y.srcs(), r), writes = Free.touches(y.dsts(), r) || Free.touches(y.dsts(), f);
            if (y.kind is not (0xf or 0x11 or 0x13) && !reads && !writes) continue; return reads && !writes ? y : m.tu(0);
        }
        return m.tu(0);
    }
    /// <summary>Tuple::IsSttniCmp 101aac10</summary>
    public static bool strings(Tu x) => x.op is >= 0x272 and <= 0x275 or 0x368 or 0x369 or 0x36e or 0x36f;
    /// <summary>FgCompareMerge 100b4910 (17.11): the comparison `a` is made again on the way its user `t` takes, or behind it</summary>
    public static bool compares(Tu a, Tu t, ref Tu nx) {
        var m = a.m; bool any = false, turn = true, lost = false; var f = flags(m); if (a.next != t) { if (killed(a.next, t.prev, a.srcs())) return false; if (strings(a)) lost = killed(a.next, t, result(a)); }
        if (branch(t)) {
            var c = t.label().next; while (c.kind == 0x16) c = c.next;
            if (pair(a) && pair(c)) { var p = a.prev; var n = c.next; c = p.instr && n.instr && pair(p) && pair(n) && p != c && same(p, c) ? n : m.tu(0); }
            if (!c.no && c.instr && (!Free.touches(c.srcs(), f) || branch(c) && (c.cc & 0x1f) is not (1 or 2))) turn = false;
            if (again(a, t, c, true, lost) is { no: false } r) { m.hit("join: the same comparison where the jump leads"); E.move(t, near(c)); any = true; if ((r.cc & 0x1f) is not (1 or 2)) turn = false; }
        }
        var s = writer(t, true); if (!s.no) {
            if (s.instr && killed(a.next, s.prev, s.srcs())) s = m.tu(0);
            if (!s.no && pair(a) && pair(s)) { Tu p = a.prev, q = s.prev; if (p.instr && q.instr && pair(p) && pair(q)) { if (!same(p, s)) return any; } else s = m.tu(0); }
        }
        if (again(a, t, s, false, lost) is not { no: false } k || !equal(a, s, t, turn, true)) return any; m.hit("join: the same comparison behind the jump");
        if (branch(t) && k.kind == 0x11 && m.u32(k.p + 0x3c) != 0) {
            bool leads(Tu x, Tu y) => (m.u32(m.at(0x100026c0) + 4 * (x.cc & 0x1f)) >> (int)(y.cc & 0x1f) & 1) != 0;
            if ((t.cc & 0x1f) == (k.cc & 0x1f) || leads(k, t)) { k.unhook(); k.remove(); } else if (leads(t, k) && t.label() == k.label() && step(t, true) == s) { t.unhook(); t.remove(); }
        }
        if (nx == s) nx = s.next; s.remove(); return true;
    }
    /// <summary>FgCrossJumpRemove 100b58e0 (17.9): `if (c) r = X; else r = Y;` with one instruction on each side needs no second jump: one of them goes in front of the first jump</summary>
    public static Tu crossing(Tu j) {
        var m = j.m; var no = m.tu(0); var a = back(j); if (goal(j) == 0) return no; var l = j.label(); var b = back(l); if (a.no || b.no || a.kind != 0xc || b.kind != 0xc || a.dst.no || a.src.no || b.dst.no || b.src.no || a.dst.kind == 0xb || b.dst.kind == 0xb || a.op == 0x51b || b.op == 0x51b) return no;
        if (!Again.leaf(a.dst, b.dst) || a.cls is 5 or 0xc or 0xd or 0xe || b.cls is 5 or 0xc or 0xd or 0xe) return no; bool free = true; if (a.dst.kind == 6 || a.src.kind == 6) { free = false; if (b.dst.kind == 6 || b.src.kind == 6) return no; }
        var other = back(b); if (other.no || other.kind != 0x1a || back(other) != j) return no; var c = back(a); if (c.no || c.kind != 0x11 || m.u32(c.p + 0x3c) == 0 || goal(c) != other.p) return no;
        static bool any(IEnumerable<Tu> A, IEnumerable<Tu> B) => A.Any(x => B.Any(y => x.meets(y))); if (free && any(c.srcs(), a.dsts())) free = false;
        // the other form, the second side in front of the jump, never happens: the compiler looks for the jump in the label's list of jumps and compares the cell of the list with it (100b5c8b)
        if (!free || any(a.dsts(), b.srcs())) return no; m.hit("join: the first side goes in front of the jump"); j.unhook(); j.remove(); put(a, c); E.turn(c);
        E.move(c, l); return l;
    }
}
public static class FgTryTailMerge {
    public static IEnumerable<string> check(Mem a, Mem b) { if (a.answer != b.answer) yield return $"answer: model {a.answer}, real {b.answer}"; foreach (string s in Flow.compare(a, b)) yield return s; }
    public static void run(Mem m) => m.answer = Tails.falling(m.tu(m.arg[0])) ? 1 : 0;
}
public static class FgTryHeadMerge {
    public static IEnumerable<string> check(Mem a, Mem b) => FgTryTailMerge.check(a, b);
    public static void run(Mem m) => m.answer = Tails.heads(m.tu(m.arg[0])) ? 1 : 0;
}
public static class FgTryLoopInversion {
    public static IEnumerable<string> check(Mem a, Mem b) => FgTryTailMerge.check(a, b);
    public static void run(Mem m) => m.answer = Tails.turning(m.tu(m.arg[1])) ? 1 : 0;
}
public static class FgCompareMerge {
    public static IEnumerable<string> check(Mem a, Mem b) => FgTryTailMerge.check(a, b);
    public static void run(Mem m) { var nx = m.tu(m.u32(m.arg[2])); m.answer = Tails.compares(m.tu(m.arg[0]), m.tu(m.arg[1]), ref nx) ? 1 : 0; }
}
public static class FgCrossJumpRemove {
    public static IEnumerable<string> check(Mem a, Mem b) => FgTryTailMerge.check(a, b);
    public static void run(Mem m) => m.answer = Tails.crossing(m.tu(m.arg[0])).p;
}
public static class FgTryCommonTailMerge {
    public static IEnumerable<string> check(Mem a, Mem b) => FgTryTailMerge.check(a, b);
    public static void run(Mem m) => m.answer = Tails.ends(m.tu(m.arg[1])) ? 1 : 0;
}
public static class FgTryCommonHeadMerge {
    public static IEnumerable<string> check(Mem a, Mem b) => FgTryTailMerge.check(a, b);
    public static void run(Mem m) => m.answer = Tails.starts(m.tu(m.arg[1])) ? 1 : 0;
}
