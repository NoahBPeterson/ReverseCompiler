using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Chapter 04 Block counts (04.5):
///   FgWeightGraph (10065770), WGIdentifyLoops (10065680),
///   WGIdentifyLoopExits (10199210), WGIdentifyBackArcs (10065550),
///   WGWeightFG (10065100).
/// </summary>
public static class FgWeightGraph {
    public const long at = 0x10065770;
    public static long who(Mem m) => m.u32(m.arg[0]);

    public static IEnumerable<string> check(Mem a, Mem b) {
        long fa = a.arg[0], fb = a.arg[0];
        long ba = a.u32(a.u32(fa + 8)), bb = b.u32(b.u32(fb + 8));
        int idx = 0;
        while (ba != 0 && bb != 0) {
            long wa = a.i64(ba + 0xd0), wb = b.i64(bb + 0xd0);
            if (wa != wb) yield return $"block {idx} (#{a.u32(ba + 0xb8)}): weight model {wa}, real {wb}";
            ba = a.u32(ba);
            bb = b.u32(bb);
            idx++;
        }
    }

    public static void run(Mem m) => Weight(m, m.arg[0], (int)m.arg[2]);

    public static void Weight(Mem m, long func, int useTakenNotTaken) {
        long t = m.tls;
        int nBlocks = (int)m.T(0xdc50);
        int nArcs = (int)m.T(0xdc48);

        var isLoopEntry = new bool[nBlocks + 4];
        var backArcLoop = new long[nArcs + 4];
        var isExitArc = new bool[nArcs + 4];
        var loopExits = new Dictionary<long, List<(long arc, bool isLast)>>();

        // 1. WGIdentifyLoops (10065680)
        for (long blk = m.u32(m.u32(func + 8)); blk != 0; blk = m.u32(blk)) {
            for (long arc = m.u32(blk + 0xc); arc != 0; arc = m.u32(arc)) {
                long lSrc = m.u32(m.u32(arc + 8) + 0xac);
                long lDst = m.u32(m.u32(arc + 0xc) + 0xac);
                if (lSrc == lDst) continue;

                bool enter = lSrc == 0 || (lDst != 0 && IsParentLoop(m, lDst, lSrc));
                if (!enter && lDst != 0 && !IsParentLoop(m, lSrc, lDst)) enter = true;
                if (enter) {
                    int dstNum = (int)m.i32(m.u32(arc + 0xc) + 0xb8);
                    if (dstNum >= 0 && dstNum < isLoopEntry.Length) isLoopEntry[dstNum] = true;
                }
                if (lDst != 0 && (lSrc == 0 || IsParentLoop(m, lDst, lSrc))) continue;

                // Exits lSrc up to outermost exited loop
                long outer = lSrc;
                if (IsParentLoop(m, lSrc, lDst)) {
                    long p = lSrc;
                    while (true) {
                        outer = p;
                        p = m.u32(p + 8);
                        if (p == 0 || p == lDst) break;
                    }
                }
                // GrInitUnvisited
                for (long b2 = m.u32(m.u32(func + 8)); b2 != 0; b2 = m.u32(b2)) {
                    m.w32(b2 + 0x18, m.u32(b2 + 0x18) & ~1L);
                }
                IdentifyLoopExits(m, arc, lSrc, outer, loopExits, isExitArc);
            }
        }

        // 2. WGIdentifyBackArcs (10065550)
        for (long blk = m.u32(m.u32(func + 8)); blk != 0; blk = m.u32(blk)) {
            int bNum = (int)m.i32(blk + 0xb8);
            if (bNum < 0 || bNum >= isLoopEntry.Length || !isLoopEntry[bNum]) continue;
            bool found = false;
            long blkLoop = m.u32(blk + 0xac);
            for (long cur = blk; cur != 0 && m.u32(cur + 0xac) == blkLoop; cur = m.u32(cur + 4)) {
                for (long inArc = m.u32(cur + 8); inArc != 0; inArc = m.u32(inArc + 4)) {
                    long srcBlk = m.u32(inArc + 8);
                    if (bNum <= (int)m.i32(srcBlk + 0xb8)) {
                        int aId = (int)m.u32(inArc + 0x24);
                        if (aId >= 0 && aId < backArcLoop.Length) backArcLoop[aId] = blkLoop;
                        found = true;
                        long walk = inArc;
                        while (true) {
                            long dstBlk = m.u32(walk + 0xc);
                            long dstOut = m.u32(dstBlk + 0xc);
                            if (dstOut == 0 || m.u32(dstOut) != 0) break;
                            long walkSrcIn = m.u32(m.u32(walk + 8) + 8);
                            if (walkSrcIn == 0 || m.u32(walkSrcIn + 4) != 0) break;
                            int waId = (int)m.u32(walk + 0x24);
                            if (waId >= 0 && waId < backArcLoop.Length) backArcLoop[waId] = blkLoop;
                            walk = dstOut;
                            if (walk == inArc) break;
                        }
                    }
                }
                if (found) break;
            }
            if (!found) isLoopEntry[bNum] = false;
        }

        // 3. WGWeightFG (10065100)
        long fg = m.u32(func + 8);
        for (long blk = m.u32(fg); blk != 0; blk = m.u32(blk)) {
            m.w8(blk + 0xbc, 0);
            for (long arc = m.u32(blk + 0xc); arc != 0; arc = m.u32(arc)) {
                m.w8(arc + 0x20, 0);
            }
        }
        long entryBlk = m.u32(fg);
        if (entryBlk == 0) return;
        m.w8(entryBlk + 0xbc, 1);
        m.w64(entryBlk + 0xd0, 100000000L);
        long entryArc = m.u32(entryBlk + 0xc);
        if (entryArc != 0) {
            m.w64(entryArc + 0x18, 100000000L);
            m.w8(entryArc + 0x20, 1);
        }

        bool anyUnknown = true;
        for (int round = 0; round < 3 && anyUnknown; round++) {
            anyUnknown = false;
            for (long blk = m.u32(fg); blk != 0; blk = m.u32(blk)) {
                long sum = 0;
                bool hasUnknownIn = false;
                for (long inArc = m.u32(blk + 8); inArc != 0; inArc = m.u32(inArc + 4)) {
                    if (m.u8(inArc + 0x20) == 0) hasUnknownIn = true;
                    else sum += m.i64(inArc + 0x18);
                }
                int bNum = (int)m.i32(blk + 0xb8);
                bool loopHdr = bNum >= 0 && bNum < isLoopEntry.Length && isLoopEntry[bNum];
                long w = sum;

                if (!loopHdr) {
                    if (hasUnknownIn) { anyUnknown = true; continue; }
                } else {
                    long loop = m.u32(blk + 0xac);
                    long rem = sum;
                    if (loop != 0 && loopExits.TryGetValue(loop, out var exits) && (m.u8(loop + 0x4c) & 1) == 0) {
                        int unkLast = 0;
                        foreach (var (ea, isLast) in exits) {
                            if (!isLast) {
                                if (m.u8(ea + 0x20) != 0) rem -= m.i64(ea + 0x18);
                            } else if (m.u8(ea + 0x20) == 0) {
                                unkLast++;
                            }
                        }
                        if (rem < 0) rem = 0;
                        if (unkLast > 0) {
                            long share = rem / unkLast;
                            int left = unkLast;
                            long leftRem = rem;
                            foreach (var (ea, isLast) in exits) {
                                if (isLast && m.u8(ea + 0x20) == 0) {
                                    long val = left == 1 ? leftRem : share;
                                    m.w64(ea + 0x18, val);
                                    m.w8(ea + 0x20, 1);
                                    leftRem -= val;
                                    left--;
                                }
                            }
                        }
                    }
                    // Multiply by 10 if within overflow guard (high word < 0x800000)
                    ulong uSum = (ulong)sum;
                    if ((uSum >> 32) < 0x800000UL) w = sum * 10L;
                    if (loop != 0 && loopExits.TryGetValue(loop, out var exits2) && (m.u8(loop + 0x4c) & 1) == 0) {
                        foreach (var (ea, isLast) in exits2) {
                            if (!isLast && m.u8(ea + 0x20) != 0) w += m.i64(ea + 0x18);
                        }
                    }
                }

                // Distribute remaining weight among unknown outgoing arcs
                int unkOut = 0;
                for (long outArc = m.u32(blk + 0xc); outArc != 0; outArc = m.u32(outArc)) {
                    if (m.u8(outArc + 0x20) == 0) unkOut++;
                    else w -= m.i64(outArc + 0x18);
                }
                m.w8(blk + 0xbc, 1);
                if (unkOut > 0) {
                    if (w < 0) w = 0;
                    long share = w / unkOut;
                    int left = unkOut;
                    long leftW = w;
                    for (long outArc = m.u32(blk + 0xc); outArc != 0; outArc = m.u32(outArc)) {
                        if (m.u8(outArc + 0x20) == 0) {
                            long val = left == 1 ? leftW : share;
                            m.w64(outArc + 0x18, val);
                            m.w8(outArc + 0x20, 1);
                            int aId = (int)m.u32(outArc + 0x24);
                            if (aId >= 0 && aId < backArcLoop.Length && backArcLoop[aId] != 0) {
                                long cur = outArc;
                                while (true) {
                                    long nextOut = m.u32(m.u32(cur + 0xc) + 0xc);
                                    if (nextOut == 0 || m.u32(nextOut) != 0) break;
                                    int nId = (int)m.u32(nextOut + 0x24);
                                    if (nId < 0 || nId >= backArcLoop.Length || backArcLoop[nId] == 0) break;
                                    m.w64(nextOut + 0x18, val);
                                    m.w8(nextOut + 0x20, 1);
                                    cur = nextOut;
                                    if (cur == outArc) break;
                                }
                            }
                            leftW -= val;
                            left--;
                        }
                    }
                }
            }
        }

        if (anyUnknown) {
            for (long blk = m.u32(fg); blk != 0; blk = m.u32(blk)) {
                if (m.u8(blk + 0xbc) == 0) {
                    m.w64(blk + 0xd0, 100000000L);
                    m.w8(blk + 0xbc, 1);
                }
                for (long outArc = m.u32(blk + 0xc); outArc != 0; outArc = m.u32(outArc)) {
                    if (m.u8(outArc + 0x20) == 0) {
                        m.w64(outArc + 0x18, 100000000L);
                        m.w8(outArc + 0x20, 1);
                    }
                }
            }
        }

        // 4. Sum incoming arc weights into block +0xd0
        for (long blk = m.u32(fg); blk != 0; blk = m.u32(blk)) {
            long total = 0;
            for (long inArc = m.u32(blk + 8); inArc != 0; inArc = m.u32(inArc + 4)) {
                total += m.i64(inArc + 0x18);
            }
            m.w64(blk + 0xd0, total);
        }
    }

    static bool IsParentLoop(Mem m, long child, long ancestor) {
        if (child == 0 || ancestor == 0) return false;
        for (long p = m.u32(child + 8); p != 0; p = m.u32(p + 8)) {
            if (p == ancestor) return true;
        }
        return false;
    }

    static void IdentifyLoopExits(Mem m, long arc, long innerLoop, long outerLoop,
        Dictionary<long, List<(long arc, bool isLast)>> loopExits, bool[] isExitArc) {
        long dstBlk = m.u32(arc + 0xc);
        m.w32(dstBlk + 0x18, m.u32(dstBlk + 0x18) | 1);
        long srcBlk = m.u32(arc + 8);
        bool allVisited = true;
        for (long outA = m.u32(srcBlk + 0xc); outA != 0; outA = m.u32(outA)) {
            if ((m.u8(m.u32(outA + 0xc) + 0x18) & 1) == 0) { allVisited = false; break; }
        }
        if (allVisited) {
            for (long outA = m.u32(srcBlk + 0xc); outA != 0; outA = m.u32(outA)) {
                int aId = (int)m.u32(outA + 0x24);
                if (aId >= 0 && aId < isExitArc.Length) isExitArc[aId] = false;
            }
            for (long inA = m.u32(srcBlk + 8); inA != 0; inA = m.u32(inA + 4)) {
                IdentifyLoopExits(m, inA, innerLoop, outerLoop, loopExits, isExitArc);
            }
            return;
        }
        long lp = innerLoop;
        while (lp != 0) {
            if (!loopExits.TryGetValue(lp, out var list)) loopExits[lp] = list = new();
            bool isLast = lp == outerLoop;
            list.Insert(0, (arc, isLast));
            if (isLast) break;
            lp = m.u32(lp + 8);
        }
        int id = (int)m.u32(arc + 0x24);
        if (id >= 0 && id < isExitArc.Length) isExitArc[id] = true;
    }
}

/// <summary>
/// GetInlineCandidates 100bba70 (04.4):
///   Walks the tuple list once, removes 0x59a pragmas, counts instructions (T+eae0),
///   untangles interrupted expressions via SduMoveExpr, and builds the candidate list.
/// </summary>
public static class GetInlineCandidates {
    public const long at = 0x100bba70;
    public static long who(Mem m) => m.u32(m.arg[0]);

    public static IEnumerable<string> check(Mem a, Mem b) {
        int na = (int)a.i32(a.arg[1]), nb = (int)b.i32(a.arg[1]);
        if (na != nb) yield return $"cand count: model {na}, real {nb}";
        int ia = (int)a.i32(a.tls + 0xeae0), ib = (int)b.i32(b.tls + 0xeae0);
        if (ia != ib) yield return $"T+eae0: model {ia}, real {ib}";
        long ca = a.answer, cb = b.answer;
        int idx = 0;
        while (ca != 0 && cb != 0) {
            if (a.u32(ca + 4) != b.u32(cb + 4)) yield return $"cand {idx}: call ptr differs";
            if (a.u32(ca + 8) != b.u32(cb + 8)) yield return $"cand {idx}: depthVal model {a.u32(ca + 8):x}, real {b.u32(cb + 8):x}";
            if (a.i64(ca + 0x10) != b.i64(cb + 0x10)) yield return $"cand {idx}: count model {a.i64(ca + 0x10)}, real {b.i64(cb + 0x10)}";
            if (a.u8(ca + 0x18) != b.u8(cb + 0x18)) yield return $"cand {idx}: recCount model {a.u8(ca + 0x18)}, real {b.u8(cb + 0x18)}";
            if (a.u32(ca + 0x1c) != b.u32(cb + 0x1c)) yield return $"cand {idx}: flags model {a.u32(ca + 0x1c):x}, real {b.u32(cb + 0x1c):x}";
            ca = a.u32(ca);
            cb = b.u32(cb);
            idx++;
        }
        if (ca != 0 || cb != 0) yield return $"cand list length differs at {idx}";
    }

    public static void run(Mem m) {
        m.answer = Collect(m, m.arg[0], m.arg[1], (int)m.arg[2], (int)m.arg[3]);
    }

    public static long Collect(Mem m, long func, long outCountPtr, int inHandler, int hasGraph) {
        long t = m.tls;
        if (outCountPtr != 0) m.w32(outCountPtr, 0);
        int stack = 0, handlerDepth = 0, tryDepth = 0, catchDepth = 0;
        short loopDepth = 0;
        bool moving = false;
        int depthVal = 0;
        int instrCount = 0;
        int candCount = 0;
        ulong curWeight = 0xffffffffffffffffUL;
        long head = 0, tail = 0;
        var recCounts = new Dictionary<long, byte>();

        Tu cur = m.tu(m.u32(m.u32(m.u32(func + 8)) + 0x1c));
        while (!cur.no) {
            long ln = cur.line;
            m.line = ln;
            if (ln != 0) m.w32(t + 0xdcb0, ln + m.u32(func + 0x48));
            Tu next = cur.next;

            if (!cur.instr) {
                long k = cur.kind;
                if (k == 0x16 && cur.op == 0x59a) {
                    depthVal = (int)m.i32(cur.p + 0x28);
                    cur.remove();
                } else if (k == 0x1a && m.u8(m.u32(cur.p + 0x2c) + 0x35) == 0x54) { // 'T' funclet label
                    while (!next.no && next.op != 0x580) next = next.next;
                    if (!next.no) next = next.next;
                } else if (k == 0x19 && hasGraph != 0) {
                    long blk = m.u32(cur.p + 0x28);
                    if (blk != 0) {
                        curWeight = (ulong)m.i64(blk + 0xd0);
                        loopDepth = (short)m.u16(blk + 0xbe);
                    }
                }
                cur = next;
                continue;
            }

            // Count instruction unless identity binop (x+0, 0+x, x-0, x*1, 1*x, x/1)
            if (!IsIdentityBinop(cur)) instrCount++;

            // Track open expression temporaries
            for (Tu s = cur.src; !s.no; s = s.next) {
                if ((s.kind is 1 or 2) && !s.sym.def.no) stack--;
            }
            int stackAfterSrc = stack;
            bool hasDefDst = false;
            for (Tu d = cur.dst; !d.no; d = d.next) {
                if ((d.kind is 1 or 2) && !d.sym.def.no) { stack++; hasDefDst = true; }
            }
            if (!hasDefDst) {
                if (!moving) {
                    if (stack > 0) moving = true;
                } else {
                    if (cur.kind == 0x11) {
                        Tu s2 = cur.src.no ? m.tu(0) : cur.src.next;
                        if (!s2.no && (s2.kind is 1 or 2) && !s2.sym.def.no) SduMoveExpr(s2.sym.def);
                    } else {
                        SduMoveExpr(cur);
                    }
                    if (stack == 0) moving = false;
                }
            }
            m.w16(cur.p + 0x24, (ushort)(short)stackAfterSrc);

            if (cur.kind == 0xe) {
                if (IsNormalCall(m, cur) && (m.u8(cur.p + 0x48) & 1) == 0) {
                    long calleeSym = DecideScore.CalleeFeSym(m, cur);
                    bool isCand = DecideScore.CallTupleIsCandidate(m, cur, func, inHandler, depthVal, 0);
                    int partial = 0;
                    if (!isCand && IsAlwaysPartialInline(m, calleeSym)) { isCand = true; partial = 1; }
                    if (isCand) {
                        long c = m.alloc(0x20);
                        m.w32(c + 4, cur.p);
                        m.w16(cur.p + 0x24, 0);
                        m.w32(c + 8, depthVal);
                        uint fl = 0;
                        if (handlerDepth != 0) fl |= 1;
                        if (tryDepth != 0 && (m.u8(func + 0xe4) & 0x20) == 0 && (m.u32(calleeSym + 0x5c) & 0x2000) == 0) fl |= 2;
                        if (loopDepth != 0) fl |= 4;
                        if (catchDepth != 0) fl |= 8;
                        if (partial != 0) fl |= 0x10;
                        m.w8(c + 0x18, 1);
                        m.w32(c + 0x1c, fl);
                        ulong w = curWeight == 0xffffffffffffffffUL ? 0UL : curWeight;
                        m.w64(c + 0x10, (long)w);
                        if (tail != 0) m.w32(tail, c);
                        else head = c;
                        tail = c;
                        candCount++;
                        if (DecideScore.IsExpanding(m, calleeSym)) {
                            recCounts.TryGetValue(calleeSym, out byte rc);
                            if (rc != 255) rc++;
                            recCounts[calleeSym] = rc;
                        }
                    }
                }
            } else if (cur.kind == 0x14) {
                long op = cur.op;
                if (op is 0x56d or 0x57d) tryDepth++;
                else if (op is 0x56f or 0x573 or 0x586) {
                    handlerDepth++; tryDepth--;
                    if (op == 0x56f) catchDepth++;
                } else if (op == 0x57e) {
                    long d = m.u32(cur.p + 0x3c);
                    if (m.u32(d) == m.u32(m.u32(d + 0x10) + 0x20)) { handlerDepth++; tryDepth--; }
                } else if (op is 0x570 or 0x575 or 0x57f) {
                    handlerDepth--;
                    if (op == 0x570) catchDepth--;
                }
            }

            cur = next;
        }

        if (outCountPtr != 0) m.w32(outCountPtr, candCount);
        if ((int)m.i32(t + 0xeae0) == -1) m.w32(t + 0xeae0, instrCount);

        for (long c = head; c != 0; c = m.u32(c)) {
            long calleeSym = DecideScore.CalleeFeSym(m, m.tu(m.u32(c + 4)));
            if (recCounts.TryGetValue(calleeSym, out byte rc)) m.w8(c + 0x18, rc);
        }
        return head;
    }

    static bool IsIdentityBinop(Tu x) {
        long op = x.op;
        if (op is not (0x52c or 0x52d or 0x52e or 0x534)) return false;
        Tu s1 = x.src;
        if (s1.no) return false;
        Tu s2 = s1.next;
        bool s1Zero = s1.kind == 7 && s1.val == 0;
        bool s1One = s1.kind == 7 && s1.val == 1;
        bool s2Zero = !s2.no && s2.kind == 7 && s2.val == 0;
        bool s2One = !s2.no && s2.kind == 7 && s2.val == 1;
        return (op == 0x52c && (s1Zero || s2Zero))
            || (op == 0x52d && s2Zero)
            || (op == 0x52e && (s1One || s2One))
            || (op == 0x534 && s2One);
    }

    static bool IsNormalCall(Mem m, Tu call) {
        Tu s0 = call.src;
        if (s0.no) return false;
        long feSym = 0;
        if (s0.kind == 4) {
            feSym = m.u32(s0.p + 0x24);
        } else if (s0.kind is 1 or 2 or 3) {
            long b = m.u32(m.u32(s0.p + 0x24) + 0xc);
            long f = b != 0 ? m.u32(b + 4) : 0;
            if (f != 0 && (m.u32(f + 0x3b) & 0x400) != 0) feSym = f;
        } else if (s0.kind == 6 && !s0.msym.no) {
            long b = m.u32(s0.msym.p + 0xc);
            long f = b != 0 ? m.u32(b + 4) : 0;
            if (f != 0 && (m.u32(f + 0x3b) & 0x400) != 0) feSym = f;
        }
        return feSym != 0 && m.u8(feSym + 0x34) == 4 && ((m.u32(feSym + 0x3b) >> 15) & 1) != 0;
    }

    static bool IsAlwaysPartialInline(Mem m, long feSym) {
        if (m.glob(0x103e5f30) == 0 || m.T(0xdd00) != 0 || feSym == 0) return false;
        long node = m.u32(feSym + 0x58);
        return node != 0 && (m.u32(node + 0xfc) & 0x100) != 0;
    }

    static Tu SduMoveExpr(Tu x) {
        for (Tu s = x.src; !s.no; s = s.next) {
            if ((s.kind is 1 or 2) && !s.sym.def.no && (s.fl & 0x80) != 0) {
                Tu def = s.sym.def;
                def.prev.next = def.next;
                if (!def.next.no) def.next.prev = def.prev;
                def.before(x);
                x = SduMoveExpr(def);
            }
        }
        for (Tu s = x.src; !s.no; s = s.next) {
            if ((s.kind is 1 or 2) && !s.sym.def.no && (s.fl & 0x80) == 0) {
                Tu def = s.sym.def;
                def.prev.next = def.next;
                if (!def.next.no) def.next.prev = def.prev;
                def.before(x);
                x = SduMoveExpr(def);
            }
        }
        return x;
    }
}
