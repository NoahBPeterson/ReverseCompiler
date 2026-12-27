using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Minimal flow graph, dominators, loop graph, and block weighting for DoInline (1010b440):
///   FgFreeExistingGraph, FgBuildBasicBlocks (10108e80), FgAddAllArcs,
///   FgNumberBlocksHelper, FgNumberArcs, FgFindDominatorsGraph,
///   LgBuildLoopGraphMinimal (10109910), FgWeightGraph (10065770).
/// </summary>
public static class InlineAllGraph {
    public static void BuildAndWeightForInline(Mem m, long func) {
        FgFreeExistingGraph(m, func);
        m.w32(m.tls + 0xdc4c, 1);
        FgBuildBasicBlocks(m, func);
        FgAddAllArcs(m, func);
        if (m.T(0x1073c) == 2) throw new NotImplementedException("DoInline 1010b440: PogoFgAnnotateFlowGraph");
        FgNumberBlocksAndArcs(m, func);
        m.on(func, () => { FlowGraph.dominators(m); FlowGraph.minimalLoops(m); });
        FgNumberBlocksAndArcs(m, func);
        FgWeightGraph.Weight(m, func, 0);
    }

    public static void FgFreeExistingGraph(Mem m, long func) {
        long fg = m.u32(func + 8);
        if (fg == 0) return;
        long firstBlk = m.u32(fg);
        long lastBlk = m.u32(fg + 4);
        if (firstBlk == 0 || lastBlk == 0) return;

        Tu head = m.tu(m.u32(firstBlk + 0x1c));
        Tu tail = m.tu(m.u32(lastBlk + 0x20));

        // Remove all interior kind 0x19 block markers
        for (Tu cur = head.next; !cur.no && cur.p != tail.p; ) {
            Tu next = cur.next;
            if (cur.kind == 0x19) cur.remove();
            cur = next;
        }

        // Reset fg to a single block spanning [head, tail]
        long blk = m.alloc(0xe0);
        m.w32(fg, blk);
        m.w32(fg + 4, blk);
        m.w32(fg + 8, 0);
        m.w32(fg + 0xc, 0);
        m.w32(blk + 0x1c, head.p);
        m.w32(blk + 0x20, tail.p);
        m.w16(blk + 0xbe, 0);
        m.w16(blk + 0xc0, 0xffff);
        m.w32(blk + 0xb8, -1);
        m.w32(head.p + 0x28, blk);
        m.w32(func + 0xc, 0);
    }

    static void FgBuildBasicBlocks(Mem m, long func) {
        long fg = m.u32(func + 8);
        long curBlk = m.u32(fg);
        Tu end = m.tu(m.u32(m.u32(fg + 4) + 0x20));
        bool startNew = false;
        short ehDepth = 0;

        for (Tu cur = m.tu(m.u32(curBlk + 0x1c)).next; !cur.no && cur.p != end.p; ) {
            long k = cur.kind;
            Tu next = cur.next;

            bool forceNew = k is 0x1a or 0x18 || cur.op == 0x59f;
            bool isEhBoundary = cur.op is 0x56d or 0x56e or 0x56f or 0x570 or 0x571 or 0x572 or 0x573 or 0x575 or 0x57d;
            bool needSplit = false;
            if (isEhBoundary) {
                Tu prev = cur.prev;
                while (!prev.no && prev.op == 0x54d) prev = prev.prev;
                if (prev.kind != 0x1a) needSplit = true;
                else needSplit = startNew || forceNew;
            } else {
                needSplit = startNew || forceNew;
            }

            if (needSplit) {
                Tu btu = m.make(0x19, 0x591, 0);
                m.w8(btu.p + 0xe, m.u8(btu.p + 0xe) | 1);
                btu.line = 0;
                btu.before(cur);

                long newBlk = m.alloc(0xe0);
                long oldEnd = m.u32(curBlk + 0x20);
                // Append newBlk after curBlk in fg
                long nextBlk = m.u32(curBlk);
                m.w32(newBlk, nextBlk);
                m.w32(newBlk + 4, curBlk);
                if (nextBlk != 0) m.w32(nextBlk + 4, newBlk);
                else m.w32(fg + 4, newBlk);
                m.w32(curBlk, newBlk);

                m.w32(newBlk + 0x1c, btu.p);
                m.w32(newBlk + 0x20, oldEnd);
                m.w32(curBlk + 0x20, btu.p);
                m.w32(btu.p + 0x28, newBlk);
                m.w16(newBlk + 0xbe, m.u16(curBlk + 0xbe));
                m.w16(newBlk + 0xc0, (ushort)ehDepth);
                m.w32(newBlk + 0xb8, -1);

                if (k == 0x1a) m.w32(cur.p + 0x28, newBlk);
                curBlk = newBlk;
            }

            startNew = false;
            if (k == 0xf) {
                if (m.T(0xdd28) == 0) {
                    startNew = true;
                    while (!next.no && ((next.kind == 0x16 && next.op != 0x59f) || next.op == 0x16a)) {
                        next = next.next;
                    }
                }
            } else if (k is 0x11 or 0x13 or 0x17) {
                if (m.T(0xdc54) == 0 || cur.op != 0x54d) {
                    startNew = true;
                    if (cur.op == 0x548) m.w32(curBlk + 0x18, m.u32(curBlk + 0x18) | 0x1000000);
                }
            } else if (k == 0x14) {
                startNew = cur.op == 0x57e;
            } else if (k == 0x16) {
                if (cur.op == 0x59d) startNew = true;
            } else if (k == 0x1a) {
                m.w32(cur.p + 0x28, curBlk);
            }

            cur = next;
        }
    }

    static void AddArc(Mem m, long srcBlk, long dstBlk) {
        if (srcBlk == 0 || dstBlk == 0) return;
        // Avoid duplicate arcs
        for (long a = m.u32(srcBlk + 0xc); a != 0; a = m.u32(a)) {
            if (m.u32(a + 0xc) == dstBlk) return;
        }
        long arc = m.alloc(0x38);
        m.w32(arc + 8, srcBlk);
        m.w32(arc + 0xc, dstBlk);
        // Prepend to src out-list (+0xc, next at +0)
        m.w32(arc, m.u32(srcBlk + 0xc));
        m.w32(srcBlk + 0xc, arc);
        // Prepend to dst in-list (+8, next at +4)
        m.w32(arc + 4, m.u32(dstBlk + 8));
        m.w32(dstBlk + 8, arc);
    }

    static long LabelBlock(Mem m, Tu labelLeaf) {
        if (labelLeaf.no || labelLeaf.kind != 4) return 0;
        long fe = m.u32(labelLeaf.p + 0x24);
        if (fe == 0) return 0;
        long lblTu = m.u32(fe + 0x37);
        return lblTu != 0 ? m.u32(lblTu + 0x28) : 0;
    }

    static void FgAddAllArcs(Mem m, long func) {
        long fg = m.u32(func + 8);
        long exitBlk = m.u32(fg + 4);
        // Find exit block (the one containing kind 0x18)
        for (long b = m.u32(fg); b != 0; b = m.u32(b)) {
            Tu t = m.tu(m.u32(b + 0x1c)).next;
            Tu e = m.tu(m.u32(b + 0x20));
            while (!t.no && t.p != e.p) {
                if (t.kind == 0x18) { exitBlk = b; break; }
                t = t.next;
            }
        }

        for (long b = m.u32(fg); b != 0; b = m.u32(b)) {
            Tu end = m.tu(m.u32(b + 0x20));
            Tu first = m.tu(m.u32(b + 0x1c));
            if (b == exitBlk) continue;

            // Find last meaningful tuple in block
            Tu last = end.prev;
            while (!last.no && last.p != first.p && last.kind == 0x16) last = last.prev;
            if (last.no || last.p == first.p) {
                long nextBlk = m.u32(b);
                if (nextBlk != 0) AddArc(m, b, nextBlk);
                continue;
            }

            long k = last.kind;
            long op = last.op;
            if (op == 0x547) { // unconditional goto
                long dst = LabelBlock(m, last.src);
                if (dst != 0) AddArc(m, b, dst);
            } else if (op == 0x546) { // conditional branch
                long nextBlk = m.u32(b);
                if (nextBlk != 0) AddArc(m, b, nextBlk);
                long dst = LabelBlock(m, last.src);
                if (dst != 0) AddArc(m, b, dst);
            } else if (op == 0x550) { // switch (kind 0x13)
                long defLbl = m.u32(last.p + 0x3c);
                if (defLbl != 0) {
                    long dst = m.u32(defLbl + 0x28);
                    if (dst != 0) AddArc(m, b, dst);
                }
                for (long c = m.u32(last.p + 0x40); c != 0; c = m.u32(c + 4)) {
                    long cLbl = m.u32(c + 0x18);
                    if (cLbl != 0) {
                        long dst = m.u32(cLbl + 0x28);
                        if (dst != 0) AddArc(m, b, dst);
                    }
                }
            } else if (op == 0x54e) { // exit jump to end label
                long dst = LabelBlock(m, last.src);
                if (dst != 0) AddArc(m, b, dst);
            } else if (op == 0x528 || k == 0xf) { // return: no outgoing arc (unless T+dd28 != 0)
                if (m.T(0xdd28) != 0) {
                    long nextBlk = m.u32(b);
                    if (nextBlk != 0) AddArc(m, b, nextBlk);
                }
            } else if (k == 0x18) {
                // exit block itself
            } else {
                long nextBlk = m.u32(b);
                if (nextBlk != 0) AddArc(m, b, nextBlk);
            }
        }
    }

    static void FgNumberBlocksAndArcs(Mem m, long func) {
        long fg = m.u32(func + 8);
        int bNum = 0;
        for (long b = m.u32(fg); b != 0; b = m.u32(b)) {
            m.w32(b + 0xb8, bNum++);
        }
        int aNum = 0;
        for (long b = m.u32(fg); b != 0; b = m.u32(b)) {
            for (long a = m.u32(b + 0xc); a != 0; a = m.u32(a)) {
                m.w32(a + 0x24, aNum++);
            }
        }
        m.w32(m.tls + 0xdc50, bNum);
        m.w32(m.tls + 0xdc48, aNum);
    }

    static void BuildDominatorsAndLoops(Mem m, long func) {
        long fg = m.u32(func + 8);
        var blocks = new List<long>();
        var idxOf = new Dictionary<long, int>();
        for (long b = m.u32(fg); b != 0; b = m.u32(b)) {
            idxOf[b] = blocks.Count;
            blocks.Add(b);
            m.w32(b + 0xac, 0);
            m.w16(b + 0xbe, 0);
        }
        int n = blocks.Count;
        if (n == 0) return;

        // Check if there is any backward arc in layout order (dst <= src)
        bool hasBack = false;
        for (int i = 0; i < n && !hasBack; i++) {
            int hd = (int)m.i32(blocks[i] + 0xb8);
            for (long a = m.u32(blocks[i] + 8); a != 0; a = m.u32(a + 4)) {
                int sd = (int)m.i32(m.u32(a + 8) + 0xb8);
                if (sd >= hd) { hasBack = true; break; }
            }
        }
        if (!hasBack) { m.w32(func + 0xc, 0); return; }

        // Mark reachable blocks from entry (block 0)
        var reach = new bool[n];
        var q = new Queue<int>();
        reach[0] = true;
        q.Enqueue(0);
        while (q.Count > 0) {
            int u = q.Dequeue();
            for (long a = m.u32(blocks[u] + 0xc); a != 0; a = m.u32(a)) {
                int v = idxOf.GetValueOrDefault(m.u32(a + 0xc), -1);
                if (v >= 0 && !reach[v]) { reach[v] = true; q.Enqueue(v); }
            }
        }

        // Iterative dominators over reachable blocks using bitsets
        int words = (n + 63) / 64;
        var dom = new ulong[n][];
        for (int i = 0; i < n; i++) {
            dom[i] = new ulong[words];
            if (i == 0) {
                dom[0][0] = 1UL;
            } else if (reach[i]) {
                for (int w = 0; w < words; w++) dom[i][w] = ~0UL;
            }
        }
        bool changed = true;
        while (changed) {
            changed = false;
            for (int i = 1; i < n; i++) {
                if (!reach[i]) continue;
                bool firstPred = true;
                var tmp = new ulong[words];
                for (long a = m.u32(blocks[i] + 8); a != 0; a = m.u32(a + 4)) {
                    int p = idxOf.GetValueOrDefault(m.u32(a + 8), -1);
                    if (p < 0 || !reach[p]) continue;
                    if (firstPred) {
                        Array.Copy(dom[p], tmp, words);
                        firstPred = false;
                    } else {
                        for (int w = 0; w < words; w++) tmp[w] &= dom[p][w];
                    }
                }
                if (firstPred) Array.Clear(tmp, 0, words);
                tmp[i >> 6] |= 1UL << (i & 63);
                for (int w = 0; w < words; w++) {
                    if (tmp[w] != dom[i][w]) { dom[i][w] = tmp[w]; changed = true; }
                }
            }
        }

        // Helper: can block a reach block b in the CFG?
        bool Reaches(int a, int b) {
            if (a == b) return true;
            var vis = new bool[n];
            var st = new Stack<int>();
            vis[a] = true;
            st.Push(a);
            while (st.Count > 0) {
                int u = st.Pop();
                for (long arc = m.u32(blocks[u] + 0xc); arc != 0; arc = m.u32(arc)) {
                    int v = idxOf.GetValueOrDefault(m.u32(arc + 0xc), -1);
                    if (v == b) return true;
                    if (v >= 0 && !vis[v]) { vis[v] = true; st.Push(v); }
                }
            }
            return false;
        }

        // Collect loops matching LgFindLoops (10072360):
        //   1) Non-reducible (NRF) loop: pred s > h where h does NOT dominate s and h reaches s -> lp+0x4c |= 1
        //   2) Reducible loop: pred s >= h where h dominates s -> lp+0x4c = 0
        var loops = new List<(int hdr, HashSet<int> body, long ptr, bool nrf)>();
        for (int h = 0; h < n; h++) {
            if (!reach[h]) continue;
            // Check for NRF loop first (10072360 lines 51-73)
            int nrfMax = h;
            for (long a = m.u32(blocks[h] + 8); a != 0; a = m.u32(a + 4)) {
                int s = idxOf.GetValueOrDefault(m.u32(a + 8), -1);
                if (s > nrfMax && reach[s]) {
                    bool hDomS = (dom[s][h >> 6] & (1UL << (h & 63))) != 0;
                    if (!(nrfMax == h && hDomS) && Reaches(h, s)) {
                        nrfMax = s;
                    }
                }
            }
            if (nrfMax > h) {
                // LgMarkNRFLoopBody: blocks in [h..nrfMax] reachable from h that can reach nrfMax
                var fromH = new bool[n];
                var q1 = new Queue<int>();
                fromH[h] = true; q1.Enqueue(h);
                while (q1.Count > 0) {
                    int u = q1.Dequeue();
                    for (long arc = m.u32(blocks[u] + 0xc); arc != 0; arc = m.u32(arc)) {
                        int v = idxOf.GetValueOrDefault(m.u32(arc + 0xc), -1);
                        if (v >= h && v <= nrfMax && !fromH[v]) { fromH[v] = true; q1.Enqueue(v); }
                    }
                }
                var body = new HashSet<int> { h, nrfMax };
                var work = new Stack<int>();
                work.Push(nrfMax);
                while (work.Count > 0) {
                    int u = work.Pop();
                    if (u == h) continue;
                    for (long arc = m.u32(blocks[u] + 8); arc != 0; arc = m.u32(arc + 4)) {
                        int p = idxOf.GetValueOrDefault(m.u32(arc + 8), -1);
                        if (p >= h && p <= nrfMax && fromH[p] && body.Add(p)) work.Push(p);
                    }
                }
                long lp = m.alloc(0x58);
                m.w32(lp + 0xc, blocks[h]);
                m.w32(lp + 0x10, blocks[h]);
                m.w32(lp + 0x14, blocks[h]);
                m.w32(lp + 0x18, blocks[nrfMax]);
                m.w32(lp + 0x4c, 1);
                loops.Add((h, body, lp, true));
                continue;
            }

            // Reducible loop (10072360 lines 76-121)
            var rbody = new HashSet<int>();
            var rwork = new Stack<int>();
            int maxS = -1;
            for (long a = m.u32(blocks[h] + 8); a != 0; a = m.u32(a + 4)) {
                int s = idxOf.GetValueOrDefault(m.u32(a + 8), -1);
                if (s >= h && reach[s] && (dom[s][h >> 6] & (1UL << (h & 63))) != 0) {
                    rbody.Add(h);
                    if (rbody.Add(s)) rwork.Push(s);
                    if (s > maxS) maxS = s;
                }
            }
            while (rwork.Count > 0) {
                int u = rwork.Pop();
                if (u == h) continue;
                for (long a = m.u32(blocks[u] + 8); a != 0; a = m.u32(a + 4)) {
                    int p = idxOf.GetValueOrDefault(m.u32(a + 8), -1);
                    if (p >= 0 && reach[p] && rbody.Add(p)) rwork.Push(p);
                }
            }
            if (rbody.Count > 0) {
                int minB = h;
                foreach (int bIdx in rbody) {
                    if (bIdx < minB) minB = bIdx;
                    if (bIdx > maxS) maxS = bIdx;
                }
                long lp = m.alloc(0x58);
                m.w32(lp + 0x10, blocks[h]);
                m.w32(lp + 0x14, blocks[minB]);
                m.w32(lp + 0x18, blocks[maxS]);
                loops.Add((h, rbody, lp, false));
            }
        }

        // Sort outer-to-inner (larger body first) so innermost loop wins at blk+0xac
        loops.Sort((a, b) => b.body.Count.CompareTo(a.body.Count));
        for (int i = 0; i < loops.Count; i++) {
            var (h, body, lp, nrf) = loops[i];
            long parent = 0;
            for (int j = i - 1; j >= 0; j--) {
                if (loops[j].body.Contains(h)) { parent = loops[j].ptr; break; }
            }
            m.w32(lp + 8, parent);
            if (nrf) {
                for (long p = parent; p != 0; p = m.u32(p + 8)) {
                    m.w32(p + 0x4c, m.u32(p + 0x4c) | 1);
                }
            }
            foreach (int bIdx in body) {
                long b = blocks[bIdx];
                m.w32(b + 0xac, lp);
                m.w16(b + 0xbe, m.u16(b + 0xbe) + 1);
            }
        }
        if (loops.Count > 0) m.w32(func + 0xc, loops[0].ptr);
    }
}
