using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Chapter 04 Summary builder after global optimization (04.11 - 04.12):
///   InlCollectInfo         (10083710)
///   InlCollectBlockCmpInfo (10083ba0)
///   InlGetMaxLoopSize      (10084790)
///   InlFixRelativeCmpSize  (10084f50)
/// </summary>
public static class InlCollectInfo {
    public const long at = 0x10083710;
    public static long who(Mem m) => m.u32(m.arg[0]);

    public static IEnumerable<string> check(Mem a, Mem b) {
        long fa = a.arg[0];
        long fe = a.u32(fa);
        long na = a.u32(fe + 0x58), nb = b.u32(fe + 0x58);
        if (na == 0 || nb == 0) yield break;
        if (a.u32(na + 0xbb) != b.u32(nb + 0xbb)) yield return $"node+bb: model {a.u32(na + 0xbb)}, real {b.u32(nb + 0xbb)}";
        if (a.u16(na + 0xe9) != b.u16(nb + 0xe9)) yield return $"node+e9: model {a.u16(na + 0xe9)}, real {b.u16(nb + 0xe9)}";
        if (a.u16(na + 0xeb) != b.u16(nb + 0xeb)) yield return $"node+eb: model {a.u16(na + 0xeb)}, real {b.u16(nb + 0xeb)}";
        if (a.u16(na + 0xed) != b.u16(nb + 0xed)) yield return $"node+ed: model {a.u16(na + 0xed)}, real {b.u16(nb + 0xed)}";
        if (a.u8(na + 0xef) != b.u8(nb + 0xef)) yield return $"node+ef: model {a.u8(na + 0xef)}, real {b.u8(nb + 0xef)}";
        if (a.u8(na + 0xf0) != b.u8(nb + 0xf0)) yield return $"node+f0: model {a.u8(na + 0xf0)}, real {b.u8(nb + 0xf0)}";
        if ((a.u32(na + 0xfc) & 0x30) != (b.u32(nb + 0xfc) & 0x30))
            yield return $"node+fc&30: model {a.u32(na + 0xfc) & 0x30:x}, real {b.u32(nb + 0xfc) & 0x30:x}";
    }

    public static void run(Mem m) => Collect(m, m.arg[0]);

    public static void Collect(Mem m, long func) {
        long t = m.tls;
        m.w32(t + 0xeba4, 0);
        long fe = m.u32(func);
        if ((m.u8(fe + 0x5c) & 0x40) == 0 || m.T(0xdcf4) == 0) return;
        long node = m.u32(fe + 0x58);
        if (node == 0 || !DecideScore.IsReadDeterministic(m, fe) || DecideScore.IsExpanding(m, fe)) return;

        Tu entry = m.tu(m.u32(m.u32(m.u32(func + 8)) + 0x1c));
        while (!entry.no && entry.kind != 0x17) entry = entry.next;
        if (entry.no) return;

        m.w32(t + 0xeae0, 0);
        for (Tu p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) {
            long b = p.sym.@base.p;
            m.w32(b + 0x38, m.u32(b + 0x38) & ~1L);
        }

        // Build simple dominator map over current flow graph
        long fg = m.u32(func + 8);
        var blocks = new List<long>();
        var blkIdx = new Dictionary<long, int>();
        for (long blk = m.u32(fg); blk != 0; blk = m.u32(blk)) {
            blkIdx[blk] = blocks.Count;
            blocks.Add(blk);
        }
        int n = blocks.Count;
        if (n == 0) return;

        var dom = ComputeDominators(m, blocks, blkIdx);
        var dominated = new List<int>[n];
        for (int i = 0; i < n; i++) dominated[i] = new List<int>();
        for (int i = 0; i < n; i++) {
            for (int d = 0; d < n; d++) {
                if (dom[i][d]) dominated[d].Add(i);
            }
        }

        var visited = new bool[n];
        uint hasEffects = 0;
        ushort totalCmps = 0;
        var (topTable, topCount, _) = CollectBlockCmpInfo(m, func, blocks, blkIdx, dominated, visited, 0, entry, ref totalCmps, ref hasEffects);

        int instrs = (int)m.i32(t + 0xeae0);
        m.w32(node + 0x20, topTable);
        m.w32(node + 0xbb, instrs < 1 ? 1 : instrs);
        m.w16(node + 0xe9, topCount);
        m.w16(node + 0xeb, totalCmps);
        long fc = m.u32(node + 0xfc);
        fc = (fc & ~0x20L) | (hasEffects == 0 ? 0x20L : 0L);
        fc = (fc & ~0x10L) | (m.u32(func + 0xc) != 0 ? 0x10L : 0L);
        m.w32(node + 0xfc, fc);

        byte maxLoop = GetMaxLoopSize(m, func);
        byte loopShare = (maxLoop == 0 || instrs == 0) ? (byte)0 : (byte)(((uint)maxLoop * 0xfe) / (uint)instrs + 1);
        m.w8(node + 0xf0, loopShare);

        FixRelativeCmpSize(m, topTable, topCount, (uint)instrs);

        ushort stores = (ushort)m.u16(node + 0xed);
        ushort storeShare = (stores == 0 || instrs == 0) ? (ushort)0 : (ushort)(((uint)stores * 0xfffe) / (uint)instrs + 1);
        m.w16(node + 0xed, storeShare);
    }

    static bool[][] ComputeDominators(Mem m, List<long> blocks, Dictionary<long, int> blkIdx) {
        int n = blocks.Count;
        var dom = new bool[n][];
        for (int i = 0; i < n; i++) {
            dom[i] = new bool[n];
            if (i == 0) dom[i][0] = true;
            else for (int j = 0; j < n; j++) dom[i][j] = true;
        }
        bool changed = true;
        while (changed) {
            changed = false;
            for (int i = 1; i < n; i++) {
                long blk = blocks[i];
                var next = new bool[n];
                bool first = true;
                for (long inA = m.u32(blk + 8); inA != 0; inA = m.u32(inA + 4)) {
                    long pred = m.u32(inA + 8);
                    if (!blkIdx.TryGetValue(pred, out int pi)) continue;
                    if (first) { Array.Copy(dom[pi], next, n); first = false; }
                    else for (int j = 0; j < n; j++) next[j] &= dom[pi][j];
                }
                if (first) Array.Clear(next, 0, n);
                next[i] = true;
                for (int j = 0; j < n; j++) {
                    if (next[j] != dom[i][j]) { dom[i][j] = next[j]; changed = true; }
                }
            }
        }
        return dom;
    }

    sealed class CmpEntry {
        public byte cc;
        public byte flags;
        public byte paramIdx;
        public int constVal;
        public ushort takenSize;
        public ushort notTakenSize;
        public ushort takenCount;
        public ushort notTakenCount;
        public long takenTable;
        public long notTakenTable;
    }

    static (long table, ushort count, uint instrs) CollectBlockCmpInfo(
        Mem m, long func, List<long> blocks, Dictionary<long, int> blkIdx,
        List<int>[] dominated, bool[] visited, int rootIdx, Tu entry,
        ref ushort totalCmps, ref uint hasEffects) {
        long t = m.tls;
        long rootBlk = blocks[rootIdx];
        long firstBlk = blocks[0];
        uint scopeInstrs = 0;
        var entries = new List<CmpEntry>();

        foreach (int bi in dominated[rootIdx]) {
            if (visited[bi]) continue;
            visited[bi] = true;
            long blk = blocks[bi];
            Tu stop = m.tu(m.u32(blk + 0x20));
            for (Tu cur = m.tu(m.u32(blk + 0x1c)).next; !cur.no && cur.p != stop.p; cur = cur.next) {
                if (!cur.instr) continue;

                if (cur.op == 0x53d) {
                    Tu s1 = cur.src, s2 = s1.no ? m.tu(0) : s1.next;
                    Sy paramSym = m.sy(0);
                    bool direct = false;
                    Tu other = m.tu(0);
                    bool swapped = false;

                    if (!s1.no && (s1.kind is 1 or 2) && ParamBasedSrc(m, s1, cur, ref paramSym, out direct)) {
                        other = s2;
                        swapped = false;
                    } else if (!s2.no && (s2.kind is 1 or 2) && ParamBasedSrc(m, s2, cur, ref paramSym, out direct)) {
                        other = s1;
                        swapped = true;
                    }

                    if (!paramSym.no && !other.no && (m.u8(paramSym.@base.p + 0x38) & 1) == 0) {
                        bool isConst = other.kind == 7;
                        bool isOtherParam = !isConst && (other.kind is 1 or 2) && other.sym.cls == 5 && (m.u8(other.sym.@base.p + 0x38) & 1) == 0;
                        if (isConst || isOtherParam) {
                            int pNum = GetParamNumber(entry, paramSym);
                            if (pNum != -1) {
                                Tu use = cur.user();
                                if (!use.no && (use.kind == 0x10 || use.kind == 0x11)) {
                                    var ce = new CmpEntry {
                                        paramIdx = (byte)pNum,
                                        flags = (byte)(((cur.type & 0x1f000) == 0x1000 ? 2 : 0) | (isConst ? 1 : 0)),
                                        constVal = isConst ? unchecked((int)other.val) : GetParamNumber(entry, other.sym)
                                    };
                                    if (use.kind == 0x10) {
                                        ce.cc = (byte)m.u8(use.p + 0x3c);
                                        ushort selCost = (ushort)m.u16(t + 0xeb58);
                                        ce.takenSize = selCost;
                                        ce.notTakenSize = selCost;
                                    } else {
                                        ce.cc = (byte)(use.cc & 0x1f);
                                        Tu tgtLbl = m.tu(m.u32(m.u32(use.src.p + 0x24) + 0x37));
                                        long tgtBlk = m.u32(tgtLbl.p + 0x28);
                                        ushort brCost = (ushort)m.u16(t + 0xeb54);
                                        if (tgtBlk != 0 && blkIdx.TryGetValue(tgtBlk, out int tgtBi) && tgtBi <= bi) {
                                            ce.flags |= 4;
                                            ce.takenSize = brCost;
                                            ce.notTakenSize = brCost;
                                        } else {
                                            short lDepth = (short)m.u16(blk + 0xbe);
                                            if (lDepth != 0) {
                                                ce.flags |= 8;
                                                if (lDepth > 1) ce.flags |= 4;
                                            }
                                            long fallBlk = !use.next.no ? m.u32(use.next.p + 0x28) : 0;
                                            if (fallBlk != 0 && blkIdx.TryGetValue(fallBlk, out int fallBi)) {
                                                var (ft, fc2, fi) = CollectBlockCmpInfo(m, func, blocks, blkIdx, dominated, visited, fallBi, entry, ref totalCmps, ref hasEffects);
                                                scopeInstrs += fi;
                                                ce.notTakenTable = ft;
                                                ce.notTakenCount = fc2;
                                                ce.notTakenSize = (ushort)(brCost + fi);
                                            } else {
                                                ce.notTakenSize = brCost;
                                            }
                                            Tu prevI = CxxEhCanon.FindPrevInstr(tgtLbl);
                                            if ((prevI.no || !FlowGraph.on(prevI)) && tgtBlk != 0 && blkIdx.TryGetValue(tgtBlk, out int tBi2)) {
                                                var (tt, tc2, ti) = CollectBlockCmpInfo(m, func, blocks, blkIdx, dominated, visited, tBi2, entry, ref totalCmps, ref hasEffects);
                                                scopeInstrs += ti;
                                                ce.takenTable = tt;
                                                ce.takenCount = tc2;
                                                ce.takenSize = (ushort)(brCost + ti);
                                            } else {
                                                ce.takenSize = 2;
                                            }
                                            if (!direct) {
                                                ushort mn = Math.Min(ce.takenSize, ce.notTakenSize);
                                                ce.takenSize = mn;
                                                ce.notTakenSize = mn;
                                            }
                                        }
                                    }
                                    if (swapped) ce.cc = SwapCC(ce.cc);
                                    entries.Add(ce);
                                }
                            }
                        }
                    }
                } else if (cur.op == 0x550) {
                    // InlCollectBlockCmpInfo 10083ba0, switch path 10083d52.
                    if (m.T(0x1073c) == 1)
                        throw new NotImplementedException("InlCollectBlockCmpInfo 10083ba0: profiled switch");
                    Tu key = cur.src;
                    int displacement = 0;
                    if (!key.no && key.kind is 1 or 2 && key.sym.cls == 3 && key.def.no) {
                        Tu def = SwitchDefinition(cur, key.sym);
                        if (!def.no && !def.src.no && def.src.kind == 5) {
                            displacement = (int)m.i32(def.src.p + 0x38);
                            key = def.src.@base;
                        }
                    }
                    int param = !key.no && key.kind is 1 or 2 && key.sym.cls == 5
                        ? GetParamNumber(entry, key.sym) : -1;
                    if (param != -1) {
                        // Only the first value in a range owns the destination's subtree.
                        var cases = new List<CmpEntry>();
                        uint sum = 0;
                        for (long r = m.u32(cur.p + 0x40); r != 0; r = m.u32(r + 4)) {
                            int target = blkIdx[m.u32(m.u32(r + 0x18) + 0x28)];
                            var (ct, cn, size) = CollectBlockCmpInfo(m, func, blocks, blkIdx,
                                dominated, visited, target, entry, ref totalCmps, ref hasEffects);
                            sum += size;
                            long first = m.u32(r + 0x10), last = m.u32(r + 0x14);
                            for (long v = first; ; v++) {
                                cases.Add(new CmpEntry {
                                    cc = 1, flags = 3, paramIdx = (byte)param,
                                    constVal = unchecked((int)v - displacement),
                                    takenTable = v == first ? ct : 0,
                                    takenCount = v == first ? cn : (ushort)0,
                                    notTakenSize = (ushort)size
                                });
                                if (v >= last) break;
                            }
                        }
                        if (cases.Count != 0) {
                            CmpEntry tail = cases[^1];
                            tail.takenSize = (ushort)sum;
                            long fallback = m.u32(cur.p + 0x3c);
                            if (fallback != 0) {
                                int target = blkIdx[m.u32(fallback + 0x28)];
                                var (dt, dn, size) = CollectBlockCmpInfo(m, func, blocks, blkIdx,
                                    dominated, visited, target, entry, ref totalCmps, ref hasEffects);
                                tail.notTakenTable = dt;
                                tail.notTakenCount = dn;
                                sum += size;
                            }
                            scopeInstrs += sum;
                            // InlNewParamCmpTable 101a2de0 puts each later case in
                            // the preceding equality's false subtree, one record deep.
                            for (int i = cases.Count - 1; i >= 0; i--) {
                                var e = cases[i];
                                e.notTakenSize = (ushort)(sum - e.notTakenSize);
                                if (i == 0) entries.Add(e);
                                else {
                                    long child = m.alloc(0x1f);
                                    WriteEntry(m, child, e);
                                    cases[i-1].notTakenTable = child;
                                    cases[i-1].notTakenCount = 1;
                                    totalCmps++;
                                }
                            }
                        }
                    }
                } else {
                    if (!cur.dst.no && (cur.dst.kind is 1 or 2) && cur.dst.sym.cls == 5) {
                        long b = cur.dst.sym.@base.p;
                        m.w32(b + 0x38, m.u32(b + 0x38) | 1);
                    }
                    if (cur.kind == 0xe && !cur.src.no && (cur.src.kind is 1 or 2) && cur.src.sym.cls == 5) {
                        long outerNode = m.u32(m.u32(m.T(0xdccc)) + 0x58);
                        if (outerNode != 0) m.w8(outerNode + 0xef, (m.u8(outerNode + 0xef) + 1) & 0xff);
                    }
                }

                // Count instruction (skip return immediately before branch)
                if (!(cur.kind == 0xf && !cur.next.no && cur.next.kind == 0x11)) {
                    m.w32(t + 0xeae0, m.i32(t + 0xeae0) + 1);
                    scopeInstrs++;
                }
                if (cur.kind is 0x11 or 0x13 || (cur.kind == 0xe && DecideScore.QueryCallSideEffect(m, cur) != 0)) {
                    hasEffects = 1;
                }

                if (rootBlk == firstBlk) {
                    if (scopeInstrs > 0x1c1) {
                        m.w32(t + 0xeae0, 9000);
                        return (0, 0, 0);
                    }
                    // Store to [param1] or [param1 + const] from const/addr/param
                    if (cur.op == 0x510 && !cur.dst.no && cur.dst.kind == 6 && !cur.src.no) {
                        long sk = cur.src.kind;
                        bool valOk = ((1 << (int)(sk & 0x1f)) & 0x198) != 0 || ((sk is 1 or 2) && cur.src.sym.cls == 5);
                        if (valOk) {
                            Tu baseLeaf = cur.dst.@base;
                            int bonus = 0;
                            if (!baseLeaf.no && (baseLeaf.kind is 1 or 2) && !baseLeaf.sym.def.no) {
                                Tu bd = baseLeaf.sym.def;
                                if (bd.op == 0x52c && !bd.src.no && !bd.src.next.no && bd.src.next.kind == 7) {
                                    baseLeaf = bd.src;
                                    bonus = 1;
                                } else {
                                    baseLeaf = m.tu(0);
                                }
                            }
                            if (!baseLeaf.no && (baseLeaf.kind is 1 or 2 or 3) && baseLeaf.sym.cls == 5 &&
                                GetParamNumber(entry, baseLeaf.sym) == 1) {
                                long outer = m.T(0xdccc);
                                long hidden = m.u32(outer + 4);
                                bool isHidden = false;
                                if (hidden != 0) {
                                    long bkt = m.u32(t + 0x858 + (m.u32(hidden + 0x28) & 0x3ff) * 4);
                                    while (bkt != 0 && m.u32(bkt + 4) != hidden) bkt = m.u32(bkt);
                                    if (bkt != 0 && m.u32(bkt + 8) != 0) {
                                        long hbe = m.u32(m.u32(bkt + 8) + 0xc);
                                        if (hbe != 0 && m.u32(hbe + 0xc) == baseLeaf.sym.@base.p) isHidden = true;
                                    }
                                }
                                if (!isHidden) {
                                    long outerNode = m.u32(m.u32(outer) + 0x58);
                                    if (outerNode != 0) m.w16(outerNode + 0xed, m.u16(outerNode + 0xed) + bonus + 1);
                                }
                            }
                        }
                    }
                }
            }
        }

        if (entries.Count == 0) return (0, 0, scopeInstrs);
        ushort cnt = (ushort)entries.Count;
        totalCmps = (ushort)(totalCmps + cnt);
        long tbl = m.alloc(cnt * 0x1f + 4);
        // Stored in reverse insertion order (prepend linked list -> array)
        for (int i = 0; i < cnt; i++) {
            WriteEntry(m, tbl + i * 0x1f, entries[cnt - 1 - i]);
        }
        return (tbl, cnt, scopeInstrs);
    }

    static void WriteEntry(Mem m, long p, CmpEntry e) {
        m.w8(p, e.cc);
        m.w8(p + 1, e.flags);
        m.w8(p + 2, e.paramIdx);
        m.w32(p + 3, e.constVal);
        m.w16(p + 0x0f, e.takenSize);
        m.w16(p + 0x11, e.notTakenSize);
        m.w16(p + 0x13, e.takenCount);
        m.w16(p + 0x15, e.notTakenCount);
        m.w32(p + 0x17, e.takenTable);
        m.w32(p + 0x1b, e.notTakenTable);
    }

    // Tuple::FindDef 1019f820 -> FindDefSym 1019f830 -> FindDstSym
    // 10069360. A switch may use a definition in a preceding block.
    static Tu SwitchDefinition(Tu from, Sy key) {
        for (Tu x = from.prev; !x.no; x = x.prev) {
            if (!x.instr) continue;
            for (Tu d = x.dst; !d.no; d = d.next) {
                if (d.kind is not (1 or 2)) continue;
                var s = d.sym;
                if (s == key || (s.@base == key.@base && s.off < key.off + key.size
                        && key.off < s.off + s.size)) return x;
            }
        }
        return from.m.tu(0);
    }

    static bool ParamBasedSrc(Mem m, Tu leaf, Tu ins, ref Sy paramSym, out bool direct) {
        paramSym = m.sy(0);
        return ParamBasedHelper(m, leaf, ins, ref paramSym, out direct) && !paramSym.no;
    }

    static bool ParamBasedHelper(Mem m, Tu leaf, Tu ins, ref Sy paramSym, out bool direct) {
        direct = false;
        long k = leaf.kind;
        if (k is 7 or 8) return true;
        if (k is not (1 or 2)) return false;
        Sy s = leaf.sym;
        if (s.cls == 5) {
            if (paramSym.no) { paramSym = s; direct = true; return true; }
            return paramSym.p == s.p;
        }
        Tu def = !s.def.no ? s.def : FindDefInBB(ins, s);
        if (def.no) return false;
        long op = def.op;
        if (op is 0x510 or 0x515 or 0x516) {
            return ParamBasedHelper(m, def.src, def, ref paramSym, out _);
        }
        if (op is 0x52c or 0x52d or 0x52e or 0x530 or 0x531 or 0x532 or 0x533 or 0x534 or 0x535 or 0x537) {
            return ParamBasedHelper(m, def.src, def, ref paramSym, out _)
                && !def.src.next.no && ParamBasedHelper(m, def.src.next, def, ref paramSym, out _);
        }
        return false;
    }

    static Tu FindDefInBB(Tu from, Sy s) {
        for (Tu x = from.prev; !x.no && x.kind != 0x19; x = x.prev) {
            if (!x.instr) continue;
            for (Tu d = x.dst; !d.no; d = d.next) {
                if ((d.kind is 1 or 2) && d.sym.p == s.p) return x;
            }
        }
        return from.m.tu(0);
    }

    static int GetParamNumber(Tu entry, Sy s) {
        int idx = 1;
        for (Tu p = entry.m.tu(entry.m.u32(entry.p + 0x2c)); !p.no; p = p.next, idx++) {
            if (p.sym.@base.p == s.@base.p) return idx;
        }
        return -1;
    }

    static byte SwapCC(byte cc) => cc switch {
        3 => 5, 5 => 3,
        4 => 6, 6 => 4,
        7 => 9, 9 => 7,
        8 => 10, 10 => 8,
        _ => cc
    };

    static byte GetMaxLoopSize(Mem m, long func) {
        int maxLim = (int)m.i32(m.tls + 0xeb40);
        byte best = 0;
        for (long lp = m.u32(func + 0xc); lp != 0; lp = m.u32(lp)) {
            if (m.u32(lp + 8) != 0) continue; // innermost only? Wait: lp[2] == 0 means no inner loop (innermost!)
            byte cur = 0;
            long endBlk = m.u32(m.u32(lp + 0x18));
            for (long blk = m.u32(lp + 0x14); blk != 0 && blk != endBlk; blk = m.u32(blk)) {
                Tu stop = m.tu(m.u32(blk + 0x20));
                for (Tu x = m.tu(m.u32(blk + 0x1c)).next; !x.no && x.p != stop.p; x = x.next) {
                    if (x.instr) {
                        cur++;
                        if (cur > maxLim) return (byte)(maxLim + 1);
                    }
                }
            }
            if (cur > best) best = cur;
        }
        return best;
    }

    static void FixRelativeCmpSize(Mem m, long table, int count, uint totalInstrs) {
        if (table == 0 || count == 0) return;
        for (int i = 0; i < count; i++) {
            long p = table + i * 0x1f;
            ushort s1 = (ushort)m.u16(p + 0x0f);
            ushort s2 = (ushort)m.u16(p + 0x11);
            m.w16(p + 0x0f, (s1 == 0 || totalInstrs == 0) ? 0 : (ushort)((uint)s1 * 0xfffe / totalInstrs + 1));
            m.w16(p + 0x11, (s2 == 0 || totalInstrs == 0) ? 0 : (ushort)((uint)s2 * 0xfffe / totalInstrs + 1));
            FixRelativeCmpSize(m, m.u32(p + 0x17), (int)m.u16(p + 0x13), totalInstrs);
            FixRelativeCmpSize(m, m.u32(p + 0x1b), (int)m.u16(p + 0x15), totalInstrs);
        }
    }
}
