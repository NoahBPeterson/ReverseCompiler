using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>FgCppDestructorMerge 10166760 (03.63–03.68): merge identical C++ destructor tails before the shared exit label.</summary>
public static class FgCppDestructorMerge {
    public const long at = 0x10166760;
    public static void run(Mem m) => merge(m, m.arg[0]);

    static bool isDefTemp(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;

    static long getCallFeSym(Mem m, Tu call) {
        var s0 = call.src;
        if (s0.no) return 0;
        if (s0.kind == 4) return m.u32(s0.p + 0x24);
        if (s0.kind is 1 or 2 or 3) {
            long fe = m.u32(s0.sym.@base.p + 4);
            if (fe != 0 && (m.u32(fe + 0x3b) & 0x400) != 0) return fe;
        }
        return 0;
    }

    static Tu matchDestructor(Mem m, Tu t, out Tu cursor) {
        cursor = t.prev;
        if (t.no || t.op != 0x545) return m.tu(0);
        var p = t.prev;
        while (!p.no && p.op == 0x50d) p = p.prev;
        cursor = p;
        if (p.no || p.op != 0x591) return m.tu(0);
        if (getCallFeSym(m, t) == 0) return m.tu(0);
        var a1 = t.src.no ? m.tu(0) : t.src.next;
        if (a1.no || !isDefTemp(a1)) return m.tu(0);
        var d1 = a1.sym.def.src;
        if (d1.no || d1.kind != 3 || d1.sym.no) return m.tu(0);
        if (a1.next.no) return t;
        // 4-arg array destructor: (&obj, elemSize, count, dtorAddr)
        var a2 = a1.next;
        if (a2.no || !isDefTemp(a2) || a2.sym.def.src.kind != 7) return m.tu(0);
        var a3 = a2.next;
        if (a3.no || !isDefTemp(a3) || a3.sym.def.src.kind != 7) return m.tu(0);
        var a4 = a3.next;
        if (a4.no || !isDefTemp(a4) || a4.sym.def.src.kind != 4 || m.u32(a4.sym.def.src.p + 0x24) == 0) return m.tu(0);
        if (!a4.next.no) return m.tu(0);
        return t;
    }

    static bool compareDestructors(Mem m, Tu a, Tu b) {
        if (getCallFeSym(m, a) != getCallFeSym(m, b)) return false;
        var a1 = a.src.next; var b1 = b.src.next;
        if (a1.sym.def.src.sym != b1.sym.def.src.sym) return false;
        bool aLong = !a1.next.no, bLong = !b1.next.no;
        if (aLong != bLong) return false;
        if (!aLong) return true;
        var a2 = a1.next; var b2 = b1.next;
        if (a2.sym.def.src.val != b2.sym.def.src.val) return false;
        var a3 = a2.next; var b3 = b2.next;
        if (a3.sym.def.src.val != b3.sym.def.src.val) return false;
        var a4 = a3.next; var b4 = b3.next;
        return m.u32(a4.sym.def.src.p + 0x24) == m.u32(b4.sym.def.src.p + 0x24);
    }

    static Tu findPrevOpcode(Tu t, long op) {
        for (var p = t.prev; !p.no; p = p.prev) if (p.op == op) return p;
        return t.m.tu(0);
    }

    static Tu findNextOpcode(Tu t, long op) {
        for (var p = t.next; !p.no; p = p.next) if (p.op == op) return p;
        return t.m.tu(0);
    }

    static bool sameLeaf(Tu a, Tu b) {
        if (a.kind != b.kind || a.type != b.type) return false;
        return a.kind switch {
            1 or 2 or 3 => a.sym == b.sym,
            7 => a.val == b.val,
            _ => false,
        };
    }

    static Tu newLabel(Mem m) {
        long s = m.alloc(0x60);
        m.w8(s + 0x34, 3);
        m.w8(s + 0x35, 0x20);
        var l = m.make(0x1a, 0x590, 0);
        m.w32(l.p + 0x2c, s);
        m.w32(s + 0x37, l.p);
        return l;
    }

    static void mergePath(Mem m, Tu g1, Tu g2, int count, bool hasRet) {
        var p1 = g1;
        var p2 = g2;
        for (int i = 0; i < count; i++) {
            p1 = findPrevOpcode(p1, 0x591);
            p2 = findPrevOpcode(p2, 0x591);
            if (!p1.prev.no && p1.prev.op == 0x581) {
                p1 = p1.prev;
                p2 = p2.prev;
            }
            var l = p1.prev;
            while (!l.no && l.op == 0x590) {
                var prevL = l.prev;
                bool move = !hasRet;
                if (hasRet && m.u32(m.u32(l.p + 0x2c) + 0x3f) == 1) {
                    long u = m.u32(l.p + 0x30);
                    var owner = u != 0 ? m.tu(m.u32(u + 0x10)) : m.tu(0);
                    if (!owner.no && !owner.prev.no && owner.prev.op is 0x510 or 0x525) {
                        var ret1 = findNextOpcode(l, 0x528);
                        if (!ret1.no && sameLeaf(owner.prev.dst, ret1.src)) {
                            move = true;
                            var ret2 = findNextOpcode(p2, 0x528);
                            if (!ret2.no) owner.prev.replaceDst(owner.prev.dst, m.copy(ret2.src));
                        }
                    }
                }
                if (move) {
                    l.cut();
                    l.before(p2);
                    p2 = l;
                }
                l = prevL;
            }
        }
        if (!p1.prev.no && p1.prev.op == 0x57b) p1 = p1.prev;
        if (!p1.prev.no && p1.prev.op == 0x5a7) p1 = p1.prev;
        if (!p2.prev.no && p2.prev.op == 0x57b) p2 = p2.prev;
        if (!p2.prev.no && p2.prev.op == 0x5a7) p2 = p2.prev;

        var lbl = newLabel(m);
        lbl.before(p2);
        long lblFe = m.u32(lbl.p + 0x2c);
        var ca = m.make(4, 0x506, m.T(0xdca0));
        m.w32(ca.p + 0x24, lblFe);
        var br = m.make(0x11, 0x547, 0);
        br.bd = 1;
        br.src = m.use(ca);
        Flow.hook(br, lbl);
        br.before(p1);

        if (hasRet) {
            var r2 = g2.next;
            var r1 = g1.next;
            var r2Src = r2.src;
            var r1Src = r1.src;
            if (r2Src.cls is 6 or 7) {
                var cp = m.ins(0x525, r2Src.type, m.copy(r2Src), br, m.copy(r1Src));
                cp.kind = 0xd;
            } else {
                m.ins(0x510, r2Src.type, m.copy(r2Src), br, m.copy(r1Src));
            }
            var p5a7 = m.make(0x16, 0x5a7, 0);
            m.w8(p5a7.p + 0xe, 1);
            p5a7.after(br);
            var p5a8 = m.make(0x16, 0x5a8, 0);
            m.w8(p5a8.p + 0xe, 1);
            p5a8.after(r1);
        }
    }

    internal static void merge(Mem m, long func) {
        if ((m.u32(func + 0xe4) & 0x4800000) != 0) return;
        long lastP = m.u32(m.u32(m.u32(func + 8) + 4) + 0x20);
        var last = m.tu(lastP);
        bool hasRet = !findPrevOpcode(last, 0x528).no;
        Tu exitLbl = m.tu(0);
        for (var p = last.prev; !p.no; p = p.prev) {
            if (p.kind == 0x1a) { exitLbl = p; break; }
        }
        if (exitLbl.no) return;

        var groups = new List<(Tu anchor, List<Tu> dtors)>();
        int idx = 0;
        for (long u = m.u32(exitLbl.p + 0x30); u != 0; u = m.u32(u + 4)) {
            var br = m.tu(m.u32(u + 0x10));
            if (br.no || br.op != 0x547) continue;
            if (m.u32(m.u32(br.src.p + 0x24) + 0x37) != exitLbl.p) continue;
            Tu cand = br.prev;
            if (hasRet) {
                var ret = br.prev;
                while (!ret.no && !ret.instr) ret = ret.prev;
                if (ret.no || ret.op != 0x528) return;
                var rs = ret.src;
                if (rs.no || rs.kind is not (1 or 2)) continue;
                long rfe = m.u32(rs.sym.@base.p + 4);
                if (rfe == 0 || m.u8(rfe + 0x34) != 1 || (m.u8(rfe + 0x3f) & 0xe) != 2 || m.u32(rfe + 4) != 0) continue;
                cand = ret.prev;
            }
            if (cand.no || cand.op != 0x5a8) continue;
            m.w16(cand.p + 0x24, idx++);
            var dtors = new List<Tu>();
            var cur = cand.prev;
            if (!cur.no && cur.op == 0x57c) cur = cur.prev;
            while (!cur.no) {
                var d = matchDestructor(m, cur, out var nextCur);
                if (d.no) break;
                dtors.Add(d);
                cur = nextCur.prev;
                if (!cur.no && cur.op == 0x581) cur = cur.prev;
            }
            if (!cur.no && cur.op == 0x57b) cur = cur.prev;
            if (cur.no || cur.op != 0x5a7) return;
            groups.Add((cand, dtors));
        }

        if (groups.Count < 2) return;
        for (int i = 0; i < groups.Count; i++) {
            int bestLen = 0;
            Tu bestAnchor = m.tu(0);
            for (int j = i + 1; j < groups.Count; j++) {
                int lim = Math.Min(groups[i].dtors.Count, groups[j].dtors.Count);
                int k = 0;
                while (k < lim && compareDestructors(m, groups[i].dtors[k], groups[j].dtors[k])) k++;
                if (k > bestLen) {
                    bestLen = k;
                    bestAnchor = groups[j].anchor;
                }
            }
            if (bestLen > 0) {
                mergePath(m, groups[i].anchor, bestAnchor, bestLen, hasRet);
            }
        }
    }
}
