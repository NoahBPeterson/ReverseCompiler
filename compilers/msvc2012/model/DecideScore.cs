using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Chapter 04 inline decision predicates (04.6, 04.8, 04.9, 04.10, 04.13):
///   InlCallTupleIsCandidate (100bc330)
///   InlCallGraphDecision    (1010af70)
///   ShouldInlineCallTuple   (1010bc30)
///   ShouldInlineInlinee     (10094bc0)
/// </summary>
public static class InlCallTupleIsCandidate {
    public const long at = 0x100bc330;
    public static long run(Mem m) => DecideScore.CallTupleIsCandidate(m, m.tu(m.arg[0]), m.arg[1], (int)m.arg[2], (int)m.arg[3], (int)m.arg[4]) ? 1 : 0;
}

public static class InlCallGraphDecision {
    public const long at = 0x1010af70;
    public static long run(Mem m) => DecideScore.CallGraphDecision(m, m.arg[0], m.arg[1], m.arg[2], (byte)m.arg[3]) ? 1 : 0;
}

public static class ShouldInlineCallTuple {
    public const long at = 0x1010bc30;
    public static long run(Mem m) => DecideScore.ShouldInlineCallTuple(m, m.arg[0], m.arg[1], unchecked((int)m.arg[2]), unchecked((int)m.arg[3]), unchecked((int)m.arg[4]), (byte)(m.arg[5] & 0xff)) ? 1 : 0;
}

public static class ShouldInlineInlinee {
    public const long at = 0x10094bc0;
    public static long run(Mem m) => DecideScore.ShouldInlineInlinee(m, m.arg[0], m.arg[1], m.tu(m.arg[2]), m.tu(m.arg[3]), m.arg[4], (int)m.arg[5], (int)m.arg[6]) ? 1 : 0;
}

public static class DecideScore {
    // -------------------------------------------------------------------------
    // Shared call-graph / TLS lookup helpers
    // -------------------------------------------------------------------------
    public static long CalleeFeSym(Mem m, Tu call) {
        Tu s0 = call.src;
        if (s0.no) return 0;
        if (s0.kind == 4) return m.u32(s0.p + 0x24);
        long b = m.u32(m.u32(s0.p + 0x24) + 0xc);
        return b != 0 ? m.u32(b + 4) : 0;
    }

    public static bool IsExpanding(Mem m, long feSym) {
        long t = m.tls;
        long bkt = m.u32(t + 0x858 + (m.u32(feSym + 0x28) & 0x3ff) * 4);
        while (bkt != 0 && m.u32(bkt + 4) != feSym) bkt = m.u32(bkt);
        return bkt != 0 && (m.u8(bkt + 12) & 1) != 0;
    }

    public static bool IsReadDeterministic(Mem m, long feSym) {
        if (m.T(0xdd00) != 0) return false;
        long t = m.tls;
        if (m.T(0x6ec) != 0) {
            long mtg = m.glob(0x103e81d0); // _g_MTDependencyGraph
            if (mtg != 0 && m.u8(mtg + 8) != 0 && (m.u32(m.T(0xdd24) + 0x20) & 0x400000) != 0) return true;
            long bkt = m.u32(t + 0x858 + (m.u32(feSym + 0x28) & 0x3ff) * 4);
            while (bkt != 0 && m.u32(bkt + 4) != feSym) bkt = m.u32(bkt);
            if (bkt == 0 || ((m.u8(bkt + 12) >> 1) & 1) == 0) return false;
        }
        return true;
    }

    public static bool HasNoReturn(Mem m, long feSym) {
        if ((m.u8(feSym + 0x20) & 0x80) != 0) return true;
        if (m.u8(feSym + 0x34) == 4 && ((m.u32(feSym + 0x3b) >> 15) & 1) != 0) {
            long node = m.u32(feSym + 0x58);
            if (m.glob(0x103e5f30) != 0 && node != 0 && IsReadDeterministic(m, feSym)) {
                return ((m.u8(node + 0x8a) >> 3) & 1) != 0;
            }
        }
        return false;
    }

    public static int QueryCallSsrSideEffect(Mem m, long feSym) {
        if (m.glob(0x103e5f30) == 0 || m.T(0xdd00) != 0) return 1;
        if (feSym == 0 || m.u8(feSym + 0x34) != 4 || ((m.u32(feSym + 0x3b) >> 15) & 1) == 0) return 1;
        long node = m.u32(feSym + 0x58);
        if (node == 0 || !IsReadDeterministic(m, feSym)) return 1;
        if (((m.u8(node + 0x89) >> 7) & 1) == 0) return 1;
        long sidePtr = m.u32(node + 0x6c);
        if (sidePtr == 0 || m.u32(sidePtr) != 0) return 1;
        if (((m.u8(node + 0x8b) >> 1) & 1) != 0) return 1;
        return (int)((m.u32(feSym + 0x5c) >> 17) & 1);
    }

    public static int QueryCallSideEffect(Mem m, Tu call) {
        if (m.glob(0x103e5f30) == 0 || m.T(0xdd00) != 0) return 1;
        Tu s0 = call.src;
        if (s0.no) return 1;
        long feSym = 0;
        if (s0.kind == 4) feSym = m.u32(s0.p + 0x24);
        else if (((1 << (int)(s0.kind & 0x1f)) & 0x1e) != 0) {
            long b = m.u32(m.u32(s0.p + 0x24) + 0xc);
            long f = b != 0 ? m.u32(b + 4) : 0;
            if (f != 0 && (m.u32(f + 0x3b) & 0x400) != 0) feSym = f;
        }
        if (feSym == 0) return 1;
        if ((m.u8(call.p + 0x41) & 5) != 0) return 1;
        if (m.u8(feSym + 0x34) != 4 || (m.u32(feSym + 0x3b) & 0x8000) == 0) return 1;
        long node = m.u32(feSym + 0x58);
        if (node != 0 && ((m.u32(node + 0xfc) >> 8) & 1) != 0 && (m.u8(call.p + 0x48) & 1) == 0) return 1;
        return QueryCallSsrSideEffect(m, feSym);
    }

    // -------------------------------------------------------------------------
    // 04.6 InlCallTupleIsCandidate (100bc330)
    // -------------------------------------------------------------------------
    public static bool CallTupleIsCandidate(Mem m, Tu call, long callerFunc, int inHandler, int depthVal, int pogoFlag) {
        long calleeSym = CalleeFeSym(m, call);
        if (calleeSym == 0) return false;
        if ((m.u8(call.p + 0x48) & 1) != 0) return false;

        long cgnodes = m.glob(0x103e5f30);
        long node = m.u32(calleeSym + 0x58);
        bool hasPtInl = cgnodes != 0 && m.T(0xdd00) == 0 && node != 0 && ((m.u32(node + 0xfc) >> 8) & 1) != 0;
        if ((!hasPtInl || m.glob(0x103e78d0) != 0) && !CallTupleIsPtInlCandidate(m, call, calleeSym)) {
            return false;
        }

        long curOuterSym = m.T(0xdd24);
        if (curOuterSym != 0 && (m.u32(curOuterSym + 0x5c) & 0x8000000) != 0) {
            return !IsExpanding(m, calleeSym);
        }

        if (IsExpanding(m, calleeSym) && (depthVal & 0xf00) == 0) return false;
        if (!MightInlineEntry(m, calleeSym, m.u32(callerFunc))) return false;
        if (inHandler != 0 && (m.u32(calleeSym + 0x5c) & 0x100) != 0) return false;

        bool forced = (m.u32(calleeSym + 0x5c) & 0x2000) != 0;
        bool opt = m.T(0xdcf4) != 0;
        if (!forced && (m.u32(calleeSym + 0x5c) & 0x200) != 0 && opt && m.glob(0x103e8444) == 0) {
            return false;
        }

        if (m.T(0xdd08) == 0) {
            int feSize = (int)m.u16(calleeSym + 0x60);
            int maxSize = (int)m.glob(0x103e73bc);
            if (feSize >= maxSize && !forced) {
                bool known = opt && node != 0 && IsReadDeterministic(m, calleeSym) && !IsExpanding(m, calleeSym);
                if (!known) return false;
            }
        }
        if (!opt && (m.u32(calleeSym + 0x5c) & 0x2080) == 0) return false;
        return true;
    }

    static bool MightInlineEntry(Mem m, long calleeSym, long callerSym) {
        long f20 = m.u32(calleeSym + 0x20);
        long f5c = m.u32(calleeSym + 0x5c);
        if ((f20 & 0x1540) != 0) return false; // 0x400 | 0x1000 | 0x40 | 0x100
        if ((f5c & 0x80200) != 0) return false; // 0x80000 | 0x200
        if ((f5c & 0x40) == 0) return false;
        if (callerSym != 0 && BadSegmentCrossing(m, calleeSym, callerSym)) return false;
        return true;
    }

    static bool BadSegmentCrossing(Mem m, long calleeSym, long callerSym) {
        if ((m.u32(calleeSym + 0x5c) & 0x2080) != 0) return false;
        long callerSeg = m.u32(callerSym + 0xc);
        long calleeSeg = m.u32(calleeSym + 0xc);
        if ((m.u8(callerSym + 0x20) & 0x20) != 0 && callerSeg != 0 && m.u8(callerSeg + 0x4b) == 7) callerSeg = m.u32(callerSeg + 0x5e);
        if ((m.u8(calleeSym + 0x20) & 0x20) != 0 && calleeSeg != 0 && m.u8(calleeSeg + 0x4b) == 7) calleeSeg = m.u32(calleeSeg + 0x5e);
        if (callerSeg == 0 || calleeSeg == 0) return false;
        string sCaller = ReadCStr(m, m.u32(callerSeg + 4));
        string sCallee = ReadCStr(m, m.u32(calleeSeg + 4));
        bool cPage = sCaller.StartsWith("PAGE", StringComparison.Ordinal);
        if (!cPage) return sCallee.StartsWith("PAGE", StringComparison.Ordinal);
        int i1 = sCaller.IndexOf('$');
        int i2 = sCallee.IndexOf('$');
        string p1 = i1 >= 0 ? sCaller[..i1] : sCaller;
        string p2 = i2 >= 0 ? sCallee[..i2] : sCallee;
        return p1 != p2;
    }

    static bool CallTupleIsPtInlCandidate(Mem m, Tu call, long calleeSym) {
        if (!call.dst.no) {
            long retType = P2Type(m, calleeSym);
            if (HasStructParam(m, calleeSym, retType)) retType = m.glob(0x103e7a7c);
            long callCls = (call.type >> 12) & 0x1f;
            long retCls = (retType >> 12) & 0x1f;
            if (!Leaves.compatible(m, call.type, retType)) {
                bool bothInt = ((1 << (int)callCls) & 0x1e) != 0 && ((1 << (int)retCls) & 0x1e) != 0;
                bool bothFlt = callCls == 5 && retCls == 5;
                if (!bothInt && !bothFlt) return false;
            }
        }
        if (UsesMBArg(m, call)) return false;

        int argCount = 0;
        for (Tu a = call.src.no ? m.tu(0) : call.src.next; !a.no; a = a.next) {
            if ((a.kind is 1 or 2) && !a.sym.def.no && a.sym.def.op is 0x50d or 0x524) argCount++;
        }
        long rType = P2Type(m, calleeSym);
        int paramCount = (int)(short)m.u16(calleeSym + 0x62);
        if (HasStructParam(m, calleeSym, rType)) paramCount++;
        if (argCount != paramCount) return false;

        long outerSym = m.u32(m.T(0xdccc));
        return !BadSegmentCrossing(m, calleeSym, outerSym);
    }

    static bool UsesMBArg(Mem m, Tu call) {
        for (Tu a = call.src.no ? m.tu(0) : call.src.next; !a.no; a = a.next) {
            if ((a.kind is 1 or 2) && !a.sym.def.no && a.sym.def.op is 0x50d or 0x524) {
                Tu argDef = a.sym.def;
                Tu src = argDef.src;
                Tu sDef = m.tu(0);
                if (!src.no && (src.kind is 1 or 2)) {
                    if (!src.sym.def.no) sDef = src.sym.def;
                }
                if (!sDef.no) {
                    if (sDef.kind == 0x12) {
                        long sub = m.u16(sDef.p + 0x48);
                        if (sub is 0xba0 or 0xdf or 0xde) return true;
                    } else if (sDef.op == 0x583) {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    // -------------------------------------------------------------------------
    // 04.8 ShouldInlineCallTuple (1010bc30)
    // -------------------------------------------------------------------------
    public static bool ShouldInlineCallTuple(Mem m, long cand, long callerFunc, int depth, int maxDepth, int budget, byte regPres) {
        Tu call = m.tu(m.u32(cand + 4));
        long calleeSym = CalleeFeSym(m, call);
        long t = m.tls;
        long node = 0;
        if (m.T(0xdcf4) != 0 && m.u32(calleeSym + 0x58) != 0 && IsReadDeterministic(m, calleeSym) && !IsExpanding(m, calleeSym)) {
            node = m.u32(calleeSym + 0x58);
        }

        long curOuterSym = m.T(0xdd24);
        if (curOuterSym != 0 && (m.u32(curOuterSym + 0x5c) & 0x8000000) != 0) return true;

        bool forced = (m.u32(calleeSym + 0x5c) & 0x2000) != 0;
        int recBase = (int)m.i32(t + 0xeba0);
        if (recBase != 0 && (depth - recBase > 16 || depth - recBase > maxDepth)) return false;
        if (!forced && depth > maxDepth && maxDepth != 0xff) return false;
        if (forced) return true;

        if ((m.u32(calleeSym + 0x3b) & 0x400) != 0 && !CanInlineDllImport(m, calleeSym)) return false; // InlCanInlineDllImport 101c9b50

        int curSize = (int)m.i32(t + 0xeadc);
        if (node == 0) {
            if (curSize > 35000) return false;
            int feSize = (int)m.u16(calleeSym + 0x60);
            if (feSize > budget && feSize > 40) return false;
            return true;
        }
        if (curSize > 70000) return false;
        return CallGraphDecision(m, node, cand, callerFunc, regPres);
    }

    // InlCanInlineDllImport 101c9b50 (second argument == 1)
    static bool CanInlineDllImport(Mem m, long feSym) {
        if (((m.u32(feSym + 0x3b) >> 10) & 1) == 0) return false;
        if ((m.u32(feSym + 0x5c) & 0x2000) != 0) return true;
        long node = m.u32(feSym + 0x58);
        if (node == 0 || (m.u8(feSym + 0x5c) & 0x40) == 0 || (m.u32(node + 0xfc) & 0x40) != 0) return false;
        for (long edge = m.u32(node + 0xc); edge != 0; edge = m.u32(edge)) {
            if ((m.u8(edge + 0x14) & 1) != 0) return false;
            long target = m.u32(m.u32(edge + 0xc) + 4);
            if (!CanInlineDllImport(m, target)) return false;
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 04.9 InlCallGraphDecision (1010af70)
    // -------------------------------------------------------------------------
    public static bool CallGraphDecision(Mem m, long node, long cand, long callerFunc, byte regPres) {
        long calleeSym = m.u32(node + 4);
        long t = m.tls;

        if ((m.u32(calleeSym + 0x5c) & 0x2000) == 0) {
            uint frameSize = (uint)m.u32(node + 0x80);
            if (frameSize > 0x2000) return false;
            long callerNode = m.u32(m.u32(callerFunc) + 0x58);
            if (callerNode != 0) {
                for (long edge = m.u32(callerNode + 0xc); edge != 0; edge = m.u32(edge)) {
                    if ((m.u8(edge + 0x14) & 1) != 0) {
                        if (frameSize > 0x1000) return false;
                        break;
                    }
                }
            }
        }

        uint size = (uint)m.u32(node + 0x84); // InlExtractFuncSize
        int smallLimit = (int)m.i32(t + 0xeae4);
        int callerInstrs = (int)m.i32(t + 0xeae0);
        uint calleeInstrs = (uint)m.u32(node + 0xbb);
        int extra = 0;
        if ((int)size > smallLimit && (uint)(callerInstrs + (int)calleeInstrs) > 9000) {
            extra = (int)((uint)(((int)size / 2) * (callerInstrs + (int)calleeInstrs)) / 9000);
        }

        Tu call = m.tu(m.u32(cand + 4));
        var sav = ComputeBenefit(m, node, call, size);
        uint foldBytes = Math.Min(sav.foldBytes, size);
        int cost = extra - sav.callBytes - (int)foldBytes + (int)size;
        int callSites = (int)m.i32(calleeSym + 0x8e);

        if ((m.u8(node + 0xfc) & 0x20) != 0) {
            cost -= (int)m.i32(t + 0xeb30);
        }

        bool bigMode = m.T(0xdd08) != 0 && (m.u8(cand + 0x1c) & 2) == 0;
        bool isStatic = (m.u32(calleeSym + 0x20) & 0x2000) == 0 && (m.u8(calleeSym + 0x20) & 0x20) != 0;
        int funcFactor = m.u8(node + 0xef) == 0 ? 1 : (int)m.u8(node + 0xef);

        if (!bigMode) {
            if (IsExpanding(m, calleeSym)) return false;
            cost -= (int)m.i32(t + 0xeb64) * sav.pureFuncArgs * funcFactor;
            if ((m.u8(calleeSym + 0x5c) & 0x80) != 0) cost -= (int)m.i32(t + 0xeb2c);
            if ((m.u8(cand + 0x1c) & 2) != 0) cost -= (int)m.i32(t + 0xeb28);
            if (isStatic) {
                if (callSites == 1) {
                    ulong cnt = (ulong)m.i64(cand + 0x10);
                    cost -= (int)m.i32(t + 0xeb10);
                    if (cnt > 24999999) {
                        cost -= (int)m.i32(t + 0xeb14);
                        if (cnt > 49999999) {
                            cost -= (int)m.i32(t + 0xeb18);
                            if (cnt > 99999999) cost -= (int)m.i32(t + 0xeb1c);
                        }
                    }
                } else if (callSites > 1 && callSites < (int)m.i32(t + 0xeb20)) {
                    cost -= ((int)m.i32(t + 0xeb24) + cost) / callSites;
                }
            }
            return cost < smallLimit;
        }

        // /O2 mode
        if (cost > 900) return false;
        int adjCost = cost
            - ((int)m.i32(t + 0xeb44) * sav.constArgs
             + (int)m.i32(t + 0xeb48) * sav.addrArgs
             + (int)m.i32(t + 0xeb4c) * sav.funcArgs
             + (int)m.i32(t + 0xeaf0) * sav.loopCmps
             + (int)m.i32(t + 0xeaec) * sav.numCmps)
            - ((int)m.i32(t + 0xeb60) * sav.pureFuncArgs * funcFactor
             + (int)m.i32(t + 0xeb50) * sav.inlinedPure);

        int res = adjCost;
        if (adjCost >= 0 && isStatic) {
            if (callSites == 1) res = adjCost / 3;
            else if (callSites != 0) res = adjCost - adjCost / (callSites * 2);
        }

        if (res < smallLimit + 5) {
            return !BadCandidate(m, node, call, (m.u8(cand + 0x1c) >> 2) & 1);
        }

        if (HasNoReturn(m, calleeSym)) return false;

        int loopShare = (int)m.u8(node + 0xf0);
        int loopBytes = loopShare == 0 ? 0 : (int)(((uint)(loopShare * (int)size) / 0xfe) & 0xff);
        adjCost += loopBytes / (int)m.i32(t + 0xeb3c);

        ulong callCnt = (ulong)m.i64(cand + 0x10);
        if (callCnt == 0) return false;

        uint weight = callCnt <= 100000000UL ? (uint)m.u32(t + 0xeaf8) : (uint)m.u32(t + 0xeaf4);
        long prod = (long)adjCost * 100000000L;
        uint q = (uint)((ulong)prod / callCnt);
        int weighted = (int)((uint)((int)q + (int)(weight - 1) * adjCost) / weight);

        int weightLimit = (int)m.i32(t + 0xeae8);
        if (weighted >= weightLimit) {
            if (callerFunc == m.T(0xdccc) && callCnt > 100000000UL && callerInstrs < 0x50) {
                bool allSmall = true;
                long callerNode = m.u32(m.u32(callerFunc) + 0x58);
                if (callerNode != 0) {
                    for (long edge = m.u32(callerNode + 0xc); edge != 0; edge = m.u32(edge)) {
                        long other = m.u32(edge + 12);
                        if (other != node && m.u32(other + 0xbb) > 5) { allSmall = false; break; }
                    }
                }
                if (allSmall) weighted = weightLimit - 1;
            }
            if (weighted >= weightLimit) return false;
        }

        return !BadCandidate(m, node, call, (m.u8(cand + 0x1c) >> 2) & 1);
    }

    // -------------------------------------------------------------------------
    // 04.10 InlBenefit (10109c00) & InlBenefitForScope (10100f60)
    // -------------------------------------------------------------------------
    struct Savings {
        public uint foldBytes;
        public int numCmps;
        public int inlinedPure;
        public int callBytes;
        public int loopCmps;
        public int funcArgs;
        public int addrArgs;
        public int constArgs;
        public int pureFuncArgs;
    }

    static Savings ComputeBenefit(Mem m, long node, Tu call, uint size) {
        long t = m.tls;
        var sav = new Savings { callBytes = 1 };
        var constArgs = new Tu[256];
        bool hasConst = false;
        int argIdx = 0;

        for (Tu a = call.src.no ? m.tu(0) : call.src.next; !a.no; a = a.next) {
            if ((a.kind is 1 or 2) && !a.sym.def.no && a.sym.def.op is 0x50d or 0x524 && argIdx < 0xfe) {
                Tu v = a.sym.def.src;
                long k = v.kind;
                if (k == 4) {
                    sav.funcArgs++;
                    long fe = m.u32(v.p + 0x24);
                    if (QueryCallSsrSideEffect(m, fe) == 0) sav.pureFuncArgs++;
                } else if (((1 << (int)(k & 0x1f)) & 0x180) != 0) {
                    sav.constArgs++;
                } else if (((1 << (int)(k & 0x1f)) & 0x18) != 0) {
                    sav.addrArgs++;
                    Sy s = v.sym;
                    if (!s.no && s.cls is 3 or 4 or 6 or 8) sav.addrArgs++;
                }

                if (argIdx < 5) {
                    if ((argIdx & 1) != 0) sav.callBytes += (int)m.i32(t + 0xeb34);
                } else {
                    bool isConstOrAddr = (((1 << (int)(k & 0x1f)) & 0x198) != 0);
                    sav.callBytes += (int)m.i32(t + (isConstOrAddr ? 0xeb38 : 0xeb34));
                }

                if (k == 7) {
                    constArgs[argIdx] = v;
                    hasConst = true;
                }
                argIdx++;
            }
        }

        // Dynamic initializer bonus (FE+0x8d bit 3)
        long outerSym = m.u32(m.T(0xdccc));
        if ((m.u8(outerSym + 0x8d) & 8) != 0) {
            uint share = (uint)m.u16(node + 0xed);
            if (share != 0) sav.callBytes += (int)((share * size / 0xfffe) & 0xffff);
        }

        if (hasConst) {
            BenefitForScope(m, m.u32(node + 0x20), (int)m.u16(node + 0xe9), constArgs, ref sav, size);
        }

        // Constant-return compared with constant
        if ((m.u8(node + 0xfc) & 0x80) != 0 && !call.dst.no && (call.dst.kind is 1 or 2) && !call.dst.sym.def.no) {
            Tu use = call.user(out Tu uleaf);
            if (!use.no && use.op == 0x53d) {
                Tu other = use.src.p == uleaf.p ? use.src.next : use.src;
                if (!other.no && (((1 << (int)(other.kind & 0x1f)) & 0x180) != 0)) {
                    sav.foldBytes += (uint)m.i32(t + 0xeb5c);
                }
            }
        }

        // Pure callee already inlined in this function
        for (long edge = m.u32(node + 0xc); edge != 0; edge = m.u32(edge)) {
            long subSym = m.u32(m.u32(edge + 12) + 4);
            if (QueryCallSsrSideEffect(m, subSym) == 0 && (m.u8(subSym + 0x8d) & 1) != 0) {
                for (long p = m.T(0xeba4); p != 0; p = m.u32(p)) {
                    if (m.u32(p + 4) == subSym) { sav.inlinedPure = 1; return sav; }
                }
            }
        }
        return sav;
    }

    static void BenefitForScope(Mem m, long table, int count, Tu[] constArgs, ref Savings sav, uint size) {
        if (table == 0 || count == 0) return;
        for (int i = 0; i < count; i++) {
            long ent = table + i * 0x1f;
            long cc = m.u8(ent);
            long fl = m.u8(ent + 1);
            int pIdx = (int)m.u8(ent + 2); // 1-based index into constArgs
            Tu? cLeaf = (pIdx >= 1 && pIdx <= 255) ? constArgs[pIdx - 1] : null;
            if (cLeaf is null || cLeaf.no || (fl & 1) == 0) {
                BenefitForScope(m, m.u32(ent + 0x1b), (int)m.u16(ent + 0x15), constArgs, ref sav, size);
                BenefitForScope(m, m.u32(ent + 0x17), (int)m.u16(ent + 0x13), constArgs, ref sav, size);
            } else {
                sav.numCmps++;
                if ((fl & 8) != 0) sav.loopCmps++;
                if ((fl & 4) != 0) sav.loopCmps++;
                bool taken = EvalIntCmp(cLeaf.val, m.i32(ent + 3), ((fl >> 1) & 1) != 0, (int)(cLeaf.type & 0xfff), cc);
                if (taken) {
                    uint sh = (uint)m.u16(ent + 0x11);
                    if (sh != 0) sav.foldBytes += (sh * size / 0xfffe) & 0xffff;
                    BenefitForScope(m, m.u32(ent + 0x17), (int)m.u16(ent + 0x13), constArgs, ref sav, size);
                } else {
                    uint sh = (uint)m.u16(ent + 0x0f);
                    if (sh != 0) sav.foldBytes += (sh * size / 0xfffe) & 0xffff;
                    BenefitForScope(m, m.u32(ent + 0x1b), (int)m.u16(ent + 0x15), constArgs, ref sav, size);
                }
            }
        }
    }

    public static bool EvalIntCmp(long a, long b, bool signed, int sz, long cc) {
        unchecked {
            if (sz == 1) { a = signed ? (sbyte)a : (byte)a; b = signed ? (sbyte)b : (byte)b; }
            else if (sz == 2) { a = signed ? (short)a : (ushort)a; b = signed ? (short)b : (ushort)b; }
            else if (sz == 4) { a = signed ? (int)a : (uint)a; b = signed ? (int)b : (uint)b; }
            ulong ua = (ulong)a, ub = (ulong)b;
            return cc switch {
                1 => a == b,
                2 => a != b,
                3 => a < b,
                4 => a <= b,
                5 => a > b,
                6 => a >= b,
                7 => ua < ub,
                8 => ua <= ub,
                9 => ua > ub,
                10 => ua >= ub,
                _ => false
            };
        }
    }

    static bool BadCandidate(Mem m, long node, Tu call, long inLoop) {
        if (call.dst.no && ((m.u8(node + 0xfc) & 0x10) != 0 || m.u32(node + 0xc) != 0)) {
            if (QueryCallSideEffect(m, call) == 0) return true;
        }
        if (inLoop != 0 && (m.u8(node + 0xfc) & 0x20) == 0) {
            if (QueryCallSideEffect(m, call) == 0 && InvariantArgs(m, call)) return true;
        }
        return false;
    }

    static bool InvariantArgs(Mem m, Tu call) {
        var vars = new List<Sy>();
        for (Tu a = call.src.no ? m.tu(0) : call.src.next; !a.no; a = a.next) {
            if ((a.kind is 1 or 2) && !a.sym.def.no && a.sym.def.op is 0x50d or 0x524) {
                Tu v = a.sym.def.src;
                if (v.kind == 6) return false;
                if ((v.kind is 1 or 2) && !v.sym.def.no) {
                    if (v.sym.def.kind != 0xe || QueryCallSideEffect(m, v.sym.def) != 0) return false;
                    return false;
                }
                if (v.kind == 3) return false; // conservative unless ipKillDerefParamsBv clear
                if (v.kind == 2) {
                    if (v.sym.cls == 7) return false;
                    vars.Add(v.sym);
                    if (vars.Count > 4) return false;
                }
            }
        }
        if (vars.Count == 0) return true;

        // Walk back to enclosing block marker (skipping nested 5a3/5a4)
        Tu blkTu = call;
        int depth = 0;
        while (!blkTu.no) {
            if (blkTu.kind == 0x19 && depth == 0) break;
            if (blkTu.op == 0x5a3) depth++;
            else if (blkTu.op == 0x5a4) depth--;
            blkTu = blkTu.prev;
        }
        if (blkTu.no) return false;
        long loop = m.u32(m.u32(blkTu.p + 0x28) + 0xac);
        if (loop == 0) return false;

        long endBlk = m.u32(m.u32(loop + 0x18));
        bool addrEscaped = false;
        for (long blk = m.u32(loop + 0x14); blk != 0 && blk != endBlk; blk = m.u32(blk)) {
            Tu stop = m.tu(m.u32(blk + 0x20));
            for (Tu x = m.tu(m.u32(blk + 0x1c)).next; !x.no && x.p != stop.p; x = x.next) {
                if (!x.instr) continue;
                if (!addrEscaped) {
                    for (Tu s = x.src; !s.no; s = s.next) {
                        if (s.kind == 3) {
                            long sb = s.sym.@base.p;
                            foreach (var v in vars) if (v.@base.p == sb) { addrEscaped = true; break; }
                        }
                    }
                }
                if (x.kind == 0xe) {
                    for (Tu s = x.src; !s.no; s = s.next) {
                        if ((s.kind is 1 or 2) && !s.sym.def.no && s.sym.def.op is 0x50d or 0x524) {
                            Tu av = s.sym.def.src;
                            if (av.kind == 3) {
                                long sb = av.sym.@base.p;
                                foreach (var v in vars) if (v.@base.p == sb) return false;
                            } else if (addrEscaped) return false;
                        }
                    }
                }
                for (Tu d = x.dst; !d.no; d = d.next) {
                    if (d.kind == 2 && d.sym.def.no && d.sym.cls != 7) {
                        foreach (var v in vars) {
                            if (v.@base.p == d.sym.@base.p) {
                                if (v.p == d.sym.p) return false;
                                if (v.off < d.sym.off + d.sym.size && d.sym.off < v.off + v.size) return false;
                            }
                        }
                    }
                    if (d.kind == 6 && addrEscaped) return false;
                }
            }
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 04.13 ShouldInlineInlinee (10094bc0)
    // -------------------------------------------------------------------------
    public static bool ShouldInlineInlinee(Mem m, long calleeFunc, long callerFunc, Tu entry, Tu call, long budgetPtr, int hoisted, int opts) {
        long calleeSym = CalleeFeSym(m, call);
        long cgnodes = m.glob(0x103e5f30);
        long calleeFe = m.u32(calleeFunc);
        if (cgnodes != 0 && m.T(0xdd00) == 0 && calleeFe != 0 && m.u32(calleeFe + 0x58) != 0 &&
            (m.u32(m.u32(calleeFe + 0x58) + 0xfc) & 0x100) != 0) return true;

        // InlAllocaRelatedChecks
        if (((m.u32(calleeFunc + 0xe4) >> 12) & 1) != 0) {
            if ((opts & 4) != 0) return false;
            bool forced = (m.u32(calleeSym + 0x5c) & 0x2000) != 0;
            bool isInl = (m.u8(calleeSym + 0x5c) & 0x80) != 0;
            if (!forced && (!isInl || (opts & 2) != 0)) return false;
            if (hoisted != 0) return false;
        }

        Tu arg = call.src.no ? m.tu(0) : call.src.next;
        Tu param = m.tu(m.u32(entry.p + 0x2c));
        if (m.u32(calleeFunc + 4) != 0) {
            if (arg.no || (arg.type & 0x1f000) == 0x5000 || (arg.type & 0xfff) != 8) return false;
            arg = arg.next;
        }
        for (; !arg.no; arg = arg.next) {
            if ((arg.kind is 1 or 2) && !arg.sym.def.no && arg.sym.def.op is 0x50d or 0x524) {
                if (param.no || !ArgumentsTypeMatch(arg.type, param.type)) return false;
                param = param.next;
            }
        }

        bool isForced = (m.u32(calleeSym + 0x5c) & 0x2000) != 0;
        if (!isForced) {
            long callerFe = m.u32(callerFunc);
            if ((m.u32(callerFe + 0x20) & 0x10000000) != 0 && (m.u32(calleeFe + 0x20) & 0x10000000) == 0 && (m.u8(calleeFunc + 0xe4) & 2) != 0)
                return false;

            long t = m.tls;
            bool known = m.T(0xdcf4) != 0 && m.u32(calleeSym + 0x58) != 0 && IsReadDeterministic(m, calleeSym) && !IsExpanding(m, calleeSym);
            if (!known && InlineeIsTooBig(m, calleeFunc, call, entry)) {
                return false;
            }

            bool optOn = m.T(0xdcf4) != 0;
            bool calleeOptG = (m.u32(calleeFunc + 0x20) & 0x200000) != 0;
            if (optOn != calleeOptG) return false;

            bool bothFloat = (m.u8(callerFunc + 0xe4) & 0x80) != 0 && (calleeFe == 0 || (m.u8(calleeFunc + 0xe4) & 0x80) != 0);
            if (bothFloat && !FPMPrecisionsMatch(m, callerFunc, calleeFunc)) return false;

            for (long w = m.T(0xeba8); w != 0; w = m.u32(w)) {
                if (m.u32(w + 8) == 0x2ca) return false;
            }
        }

        long calleeMod = m.u32(calleeSym + 8);
        long curMod = m.T(0x850);
        if (calleeMod != 0 && curMod != 0 && m.u8(calleeMod + 0x364) != 0 && m.u8(curMod + 0x364) == 0) return false;
        return true;
    }

    static bool ArgumentsTypeMatch(long aType, long pType) {
        long ac = (aType >> 12) & 0x1f;
        long pc = (pType >> 12) & 0x1f;
        if ((ac == 5) != (pc == 5)) return false;
        if (ac == 5) return true;
        if (((1 << (int)ac) & 0x1e) != 0 && ((1 << (int)pc) & 0x1e) != 0) return true;
        return (aType & 0xfff) <= (pType & 0xfff);
    }

    static bool FPMPrecisionsMatch(Mem m, long callerFunc, long calleeFunc) {
        long m1 = m.u32(m.u32(callerFunc) + 8);
        long m2 = m.u32(m.u32(calleeFunc) + 8);
        long u1 = m.u32(m1 + 0x398), u2 = m.u32(m2 + 0x398);
        bool anyEh = (m.u32(callerFunc + 0xe4) & 0x800000) != 0 || (m.u32(calleeFunc + 0xe4) & 0x800000) != 0;
        if (((u1 ^ u2) & 0x100) != 0) return false;
        if (((u1 ^ u2) & 0x80) != 0 && anyEh) return false;
        long f1 = m.u32(callerFunc + 0x20), f2 = m.u32(calleeFunc + 0x20);
        if (((f1 ^ f2) & 0x1000) != 0) return false;
        if (((f1 ^ f2) & 0x10000) != 0 && anyEh) return false;
        if (((f1 ^ f2) & 0x80) != 0) return false;
        return true;
    }

    static bool InlineeIsTooBig(Mem m, long calleeFunc, Tu call, Tu entry) {
        int vol = (int)m.glob(0x103e77c4);
        int tmpArgs = 0;
        for (Tu a = call.src.no ? m.tu(0) : call.src.next; !a.no; a = a.next) {
            if ((a.kind is 1 or 2) && !a.sym.def.no) tmpArgs++;
        }
        int limit = (tmpArgs + 2) * vol;
        if (m.T(0xdd08) != 0) limit += vol;
        long outer = m.T(0xdccc);
        bool ehBonus = ((m.u32(outer + 0xe4) & 0xa00000) != 0) && ((m.u8(outer + 0xe4) & 0x20) != 0);
        if (ehBonus) limit += vol * 2;

        int cost = 0;
        Tu cur = m.tu(m.u32(m.u32(m.u32(calleeFunc + 8)) + 0x1c));
        while (!cur.no) {
            long k = cur.kind;
            if (k == 0xc) {
                cost++;
                // Check constant-decided compare-branch skip
                if (cur.op == 0x53d && !cur.src.no && cur.src.kind == 2 && cur.src.sym.cls == 5 &&
                    !cur.src.next.no && cur.src.next.kind == 7 && !cur.next.no && cur.next.op == 0x546 &&
                    cur.src.sym.@base.part.no) {
                    Sy psym = cur.src.sym;
                    Tu a = call.src.next;
                    if (m.u32(calleeFunc + 4) != 0 && !a.no) a = a.next;
                    Tu p = m.tu(m.u32(entry.p + 0x2c));
                    while (!a.no && !p.no) {
                        if ((a.kind is 1 or 2) && !a.sym.def.no && a.sym.def.op is 0x50d or 0x524) {
                            if (p.sym.p == psym.p) {
                                Tu av = a.sym.def.src;
                                if (av.kind == 7 && av.type == cur.type) {
                                    bool signed = (cur.type & 0x1f000) == 0x1000;
                                    if (EvalIntCmp(av.val, cur.src.next.val, signed, (int)(cur.type & 0xfff), cur.next.cc & 0x1f)) {
                                        Tu tgt = m.tu(m.u32(m.u32(cur.next.src.p + 0x24) + 0x37));
                                        for (Tu s = cur.next; !s.no; s = s.next) {
                                            if (s.p == tgt.p) { cur = s; break; }
                                        }
                                    }
                                }
                                break;
                            }
                            p = p.next;
                        }
                        a = a.next;
                    }
                }
            } else if (k == 0xe) {
                if (ehBonus) { ehBonus = false; limit -= vol * 2; }
                cost += 2;
            } else if (k == 0x12) {
                cost += 2;
            }
            if (cost > limit) return true;
            cur = cur.next;
        }
        return false;
    }

    // -------------------------------------------------------------------------
    // Minimal p2type / MscHasStructParam helpers for return type checking
    // -------------------------------------------------------------------------
    static long P2Type(Mem m, long feSym) {
        long t = m.u32(feSym + 0x3b) & 0x1f;
        long sz = m.u32(feSym + 0x44) & 0xfff;
        return t switch {
            0 => 0x8000,
            1 => 0x1000 | sz,
            2 => 0x2000 | sz,
            3 or 0xb or 0xc => ((m.T(0xdca0) >> 12) & 0x1f) << 12 | sz,
            4 => ((m.T(0xdca4) >> 12) & 0x1f) << 12 | sz,
            5 or 10 => 0x5000 | sz,
            6 => 0x6000 | (sz < 0x1000 ? sz : 0),
            7 => sz == 0 ? 0x8000 : (0x6000 | sz),
            0xd => 0xc000 | sz,
            0xe => m.glob(0x103e7398),
            0x11 => m.glob(0x103e7384),
            0x12 => m.glob(0x103e7380),
            0x13 => m.glob(0x103e737c),
            0x14 => m.glob(0x103e7388),
            0x15 => m.glob(0x103e7390),
            0x16 => m.glob(0x103e738c),
            _ => 0x1000 | sz
        };
    }

    static bool HasStructParam(Mem m, long feSym, long retType) {
        long cls = (retType >> 12) & 0x1f;
        if (cls == 5) return (m.u8(feSym + 0x20) & 0x1c) == 8;
        if (cls == 6) {
            long sz = m.u32(feSym + 0x44);
            return (sz == 0 || sz > 8 || (sz & (sz - 1)) != 0) && m.T(0x123f4) == 0;
        }
        return false;
    }

    static string ReadCStr(Mem m, long p) {
        if (p == 0) return "";
        var chars = new char[256];
        int n = 0;
        while (n < 256) {
            byte b = (byte)m.u8(p + n);
            if (b == 0) break;
            chars[n++] = (char)b;
        }
        return new string(chars, 0, n);
    }
}
