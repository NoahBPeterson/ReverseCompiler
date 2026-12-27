using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Full Chapter 04 Inliner as ONE pass: Inline (100969c0) from entry to return.
/// Orchestrates:
///   Inline (100969c0)
///     -> DoInline (1010b440): minimal flow graph + FgWeightGraph + GetInlineCandidates + loop
///       -> ConsiderCandidate (1010b9a0): ShouldInlineCallTuple + GetCandidateInsertionPoint
///            + GetInlinee (10094f00: RdrReadProc + PrepareInlinee + recursive DoInline)
///            + ShouldInlineInlinee + InlineInlinee (InlineBody.cs)
///     -> post-loop cleanup (T+dd30 = 0, clear address-taken bits).
/// </summary>
public static class Inline {
    public const long at = 0x100969c0;
    public const bool chain = true;
    public static long who(Mem m) => m.u32(m.arg[0]);

    public static void run(Mem m) {
        long func = m.arg[0];
        long t = m.tls;

        // /Ob0: remove first 0x59a pragma and return
        if (m.glob(0x103e7714) == 0) {
            m.on(func, () => {
                long fg = m.u32(func + 8);
                Tu head = m.tu(m.u32(m.u32(fg) + 0x1c));
                Tu end = m.tu(m.u32(m.u32(fg + 4) + 0x20));
                for (Tu x = head.next; !x.no && x.p != end.p; x = x.next) {
                    if (x.kind == 0x16 && x.op == 0x59a) { x.remove(); break; }
                }
            });
            m.w32(t + 0x108c0, 0);
            return;
        }

        m.w32(t + 0xebb8, 0);
        ClearSymField44(m);

        long feSym = m.u32(func);
        int feSize = (int)m.u16(feSym + 0x60);
        m.w32(t + 0xeadc, feSize);
        m.w32(t + 0xeae0, -1);

        int budget = Math.Max(1000, feSize * 2);
        if (budget >= 35000) budget = 35000;

        m.w32(t + 0xdd30, 1);
        m.w32(t + 0xeba0, 0);
        m.w32(t + 0xebb4, 0);
        m.w32(t + 0xebb0, 0);
        m.w32(t + 0xeba8, 0);
        m.w32(t + 0xebac, t + 0xeba8);

        int spent = 0;
        m.on(func, () => {
            spent = DoInline(m, func, 1, budget, 0, 100000000UL);
        });

        m.w32(t + 0xdd30, 0);
        m.w32(t + 0xdcb8, m.u32(func + 0x48));

        if (spent > 0 || m.T(0xdcf4) != 0) {
            ClearSymAddressTaken(m);
        }

        m.w32(t + 0xdcbc, 0);
        m.w32(t + 0x108c0, 0);
    }

    // -------------------------------------------------------------------------
    // DoInline (1010b440)
    // -------------------------------------------------------------------------
    static int DoInline(Mem m, long func, int depth, int budget, int opts, ulong callCount) {
        long t = m.tls;
        int initBudget = budget;
        byte maxLife = 0;
        bool setRecDepth = false;

        int hasGraph = 0;
        if (m.T(0xdcf4) != 0 && m.T(0x1073c) != 1) {
            InlineAllGraph.BuildAndWeightForInline(m, func);
            hasGraph = 1;
        }

        long feSym = m.u32(func);
        bool wasExpanding = GetOrCreateExpanding(m, feSym, out long bkt);
        m.w8(bkt + 12, m.u8(bkt + 12) | 1);
        if (wasExpanding && m.T(0xeba0) == 0) {
            setRecDepth = true;
            m.w32(t + 0xeba0, depth);
        }
        m.w32(t + 0xeba4, 0);

        int inSeh = ((opts & 1) != 0 || (m.u32(func + 0xe4) & 0x4000000) != 0) ? 1 : 0;
        long outCntPtr = m.alloc(4);
        long cands = GetInlineCandidates.Collect(m, func, outCntPtr, inSeh, hasGraph);
        int rem = (int)m.i32(outCntPtr);

        for (long cand = cands; cand != 0; cand = m.u32(cand), rem--) {
            Tu call = m.tu(m.u32(cand + 4));
            long calleeSym = DecideScore.CalleeFeSym(m, call);

            m.w32(t + 0xdcbc, call.line);
            if (call.line != 0) m.w32(t + 0xdcb0, call.line + m.u32(func + 0x48));

            if (hasGraph != 0) {
                bool expanding = DecideScore.IsExpanding(m, calleeSym);
                if (callCount > 100000000UL || expanding) {
                    ulong oldCnt = (ulong)m.i64(cand + 0x10);
                    ulong newCnt = ApproxMulDiv(callCount, oldCnt);
                    m.w64(cand + 0x10, (long)newCnt);
                    if (expanding && newCnt >= oldCnt) {
                        m.w64(cand + 0x10, (long)(oldCnt >> 1));
                    }
                }
            }

            bool inlined = ConsiderCandidate(m, cand, func, depth, (int)m.u8(cand + 8), ref budget, ref maxLife, opts, rem);
            if (inlined) {
                m.w32(calleeSym + 0x8d, m.u32(calleeSym + 0x8d) | 1);
                if (DecideScore.QueryCallSsrSideEffect(m, calleeSym) == 0) {
                    AddToPureList(m, calleeSym);
                }
            }
        }

        if (wasExpanding) {
            if (setRecDepth) m.w32(t + 0xeba0, 0);
        } else {
            m.w8(bkt + 12, m.u8(bkt + 12) & ~1L);
        }
        return initBudget - budget;
    }

    // -------------------------------------------------------------------------
    // ConsiderCandidate (1010b9a0)
    // -------------------------------------------------------------------------
    static bool ConsiderCandidate(Mem m, long cand, long callerFunc, int depth, int depthVal, ref int budget, ref byte maxLife, int opts, int rem) {
        long t = m.tls;
        Tu call = m.tu(m.u32(cand + 4));
        m.w32(t + 0xdcbc, call.line);
        if (call.line != 0) m.w32(t + 0xdcb0, call.line + m.u32(callerFunc + 0x48));

        if (!DecideScore.ShouldInlineCallTuple(m, cand, callerFunc, depth, depthVal, budget, maxLife)) {
            return false;
        }
        MarkCalleesBottomupSafe(m, DecideScore.CalleeFeSym(m, call));

        // GetCandidateInsertionPoint (Inline.cs)
        long hoistedPtr = m.alloc(4);
        long s0 = m.arg[0], s1 = m.arg[1], s2 = m.arg[2];
        m.arg[0] = call.p;
        m.arg[1] = callerFunc;
        m.arg[2] = hoistedPtr;
        Tu insertAt = m.tu(GetCandidateInsertionPoint.run(m));
        int hoisted = (int)m.i32(hoistedPtr);
        m.arg[0] = s0; m.arg[1] = s1; m.arg[2] = s2;

        if (insertAt.no) return false;

        long numbers = m.T(0x11548), file = m.T(0x1154c); m.w32(t + 0x11554, cand);
        long calleeFunc = GetInlinee(m, cand, callerFunc, ref budget, depth, rem, opts, hoisted);
        if (calleeFunc == 0) return false;

        // Find entry tuple of calleeFunc
        Tu entry = m.tu(m.u32(m.u32(m.u32(calleeFunc + 8)) + 0x1c)).next;
        while (!entry.no && entry.kind != 0x17) entry = entry.next;

        int localOpts = opts;
        if ((m.u32(callerFunc + 0xe4) & 0x4000000) != 0) localOpts |= 1;
        if ((m.u8(callerFunc + 0xe4) & 4) != 0) localOpts |= 0x10;
        long cfl = m.u8(cand + 0x1c);
        if ((cfl & 4) != 0) localOpts |= 2;
        if ((cfl & 1) != 0) localOpts |= 4;
        if ((cfl & 8) != 0) localOpts |= 8;

        long budgetPtr = m.alloc(4);
        m.w32(budgetPtr, budget);
        bool ok = DecideScore.ShouldInlineInlinee(m, calleeFunc, callerFunc, entry, call, budgetPtr, hoisted, localOpts);
        budget = (int)m.i32(budgetPtr);

        if (ok) {
            InlineInlinee.go(m, calleeFunc, callerFunc, entry, insertAt, call); Lines.joined(m, calleeFunc, numbers, file);
            return true;
        }

        Lines.release(m, numbers, file);
        InlineAllReader.RemoveBESyms(m, calleeFunc, depth);
        return false;
    }

    // -------------------------------------------------------------------------
    // GetInlinee (10094f00)
    // -------------------------------------------------------------------------
    static long GetInlinee(Mem m, long cand, long callerFunc, ref int budget, int depth, int rem, int opts, int hoisted) {
        long t = m.tls;
        long savedMod = m.T(0x850);
        Tu call = m.tu(m.u32(cand + 4));
        long calleeSym = DecideScore.CalleeFeSym(m, call);

        bool setEbbc = m.T(0xebbc) == 0;
        if (setEbbc) m.w32(t + 0xebbc, savedMod);

        long calleeMod = m.u32(calleeSym + 8);
        m.w32(t + 0x850, calleeMod);
        m.w32(t + 0x854, m.u32(calleeMod + 4));

        long calleeFunc = InlineAllReader.ReadProc(m, calleeSym);
        UnifyTlsIndex(m, callerFunc, calleeFunc);

        m.w32(t + 0xdcbc, call.line);
        if (call.line != 0) m.w32(t + 0xdcb0, call.line + m.u32(callerFunc + 0x48));

        if ((m.u8(calleeMod + 0x396) & 1) != 0 && (m.u8(calleeFunc + 0xe4) & 2) != 0) {
            GSShadowPtrParams.GSOpt(m, calleeFunc, true);
        }
        if (m.glob(0x103e78a4) != 0) {
            m.w32(t + 0x850, savedMod);
            m.w32(t + 0x854, m.u32(savedMod + 4));
        }
        if (setEbbc) m.w32(t + 0xebbc, 0);

        if ((m.u32(calleeSym + 0x5c) & 0x2000) == 0) {
            int sz = (int)m.u16(calleeSym + 0x60);
            if (sz > 0x28) budget -= sz;
            m.w32(t + 0xeadc, m.T(0xeadc) + sz);
        }

        // PrepareInlinee (100951f0): pre-DoInline + recursive DoInline
        int localOpts = opts;
        bool prepOk = DecidePrepare.PreparePre(m, calleeFunc, callerFunc, cand, depth, ref localOpts, hoisted);
        if (!prepOk) {
            InlineAllReader.RemoveBESyms(m, calleeFunc, depth);
            return 0;
        }

        int childDepth = depth + (int)m.u8(cand + 0x18);
        int childBudget = rem > 0 ? budget / rem : budget;
        ulong candCount = (ulong)m.i64(cand + 0x10);
        int childSpent = 0;
        m.on(calleeFunc, () => {
            childSpent = DoInline(m, calleeFunc, childDepth, childBudget, localOpts, candCount);
        });
        m.w32(t + 0xead8, childSpent);
        if ((m.u32(calleeSym + 0x5c) & 0x2000) == 0) {
            budget -= childSpent;
            m.w32(t + 0xeadc, m.T(0xeadc) + childSpent);
        }
        return calleeFunc;
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------
    /// <summary>MTDependencyGraph::MarkCalleesBottomupSafe (1010b320): mark callees of feSym as bottom-up safe in TLS+0x858.</summary>
    static void MarkCalleesBottomupSafe(Mem m, long feSym) {
        if (m.T(0x6ec) == 0 || feSym == 0) return;
        if (((m.u32(feSym + 0x3b) >> 10) & 1) != 0) return;
        long mtg = m.glob(0x103e81d0);
        if (mtg != 0 && m.u8(mtg + 8) != 0 && (m.u32(m.T(0xdd24) + 0x20) & 0x400000) != 0) return;
        long node = m.u32(feSym + 0x58);
        if (node == 0) return;
        long t = m.tls;
        for (long edge = m.u32(node + 0xc); edge != 0; edge = m.u32(edge)) {
            long tgtNode = m.u32(edge + 12);
            if (tgtNode == 0) continue;
            long tgt = m.u32(tgtNode + 4);
            if (tgt == 0) continue;
            bool match = false;
            for (long p = m.u32(tgt + 0xbe); p != 0; p = m.u32(p)) {
                if (m.u32(p + 4) == feSym) { match = true; break; }
            }
            if (!match) continue;
            long slot = t + 0x858 + (m.u32(tgt + 0x28) & 0x3ff) * 4;
            long bkt = m.u32(slot);
            while (bkt != 0 && m.u32(bkt + 4) != tgt) bkt = m.u32(bkt);
            if (bkt == 0) {
                bkt = m.alloc(0x18);
                m.w32(bkt + 4, tgt);
                m.w32(bkt, m.u32(slot));
                m.w32(slot, bkt);
            }
            m.w8(bkt + 12, m.u8(bkt + 12) | 2);
        }
    }

    static bool GetOrCreateExpanding(Mem m, long feSym, out long bkt) {
        long t = m.tls;
        long slot = t + 0x858 + (m.u32(feSym + 0x28) & 0x3ff) * 4;
        for (long p = m.u32(slot); p != 0; p = m.u32(p)) {
            if (m.u32(p + 4) == feSym) {
                bkt = p;
                return (m.u8(p + 12) & 1) != 0;
            }
        }
        bkt = m.alloc(0x18);
        m.w32(bkt + 4, feSym);
        m.w32(bkt, m.u32(slot));
        m.w32(slot, bkt);
        return false;
    }

    static ulong ApproxMulDiv(ulong a, ulong b) {
        // 10042440 ApproxMulDiv: (a * b) / 100_000_000, clamped to ulong.MaxValue on overflow
        try {
            UInt128 prod = (UInt128)a * (UInt128)b;
            UInt128 q = prod / 100000000UL;
            return q > ulong.MaxValue ? ulong.MaxValue : (ulong)q;
        } catch {
            return ulong.MaxValue;
        }
    }

    static void AddToPureList(Mem m, long feSym) {
        long t = m.tls;
        for (long p = m.T(0xeba4); p != 0; p = m.u32(p)) {
            if (m.u32(p + 4) == feSym) return;
        }
        long node = m.alloc(8);
        m.w32(node + 4, feSym);
        m.w32(node, m.T(0xeba4));
        m.w32(t + 0xeba4, node);
    }

    static bool IsTlsIndexSy(Mem m, Sy s) {
        if (s.no || s.cls != 7) return false;
        long b = s.@base.no ? s.p : s.@base.p;
        long fe = m.u32(b + 4);
        if (fe != 0) {
            long np = m.u32(fe + 4);
            if (np != 0 && m.text(np, 12) == "_tls_index") return true;
        }
        return false;
    }

    static bool IsTlsIndexLoad(Tu x, Tu s) =>
        x.op == 0x514 && s.kind == 2 && s.sym.cls == 7 && (s.fl & 0x200) != 0 && s.size == 4 && s.cls == 2;

    static void UnifyTlsIndex(Mem m, long callerFunc, long calleeFunc) {
        Sy callerTls = FindTlsIndexSy(m, callerFunc);
        if (callerTls.no) return;
        long head = m.u32(m.u32(m.u32(calleeFunc + 8)) + 0x1c);
        for (Tu x = m.tu(head); !x.no; x = x.next) {
            if (!x.instr) continue;
            foreach (var s in x.srcs()) {
                if ((IsTlsIndexLoad(x, s) || (s.kind == 2 && IsTlsIndexSy(m, s.sym))) && s.sym.p != callerTls.p) {
                    s.sym = callerTls;
                }
            }
        }
    }

    static Sy FindTlsIndexSy(Mem m, long func) {
        long head = m.u32(m.u32(m.u32(func + 8)) + 0x1c);
        for (Tu x = m.tu(head); !x.no; x = x.next) {
            if (!x.instr) continue;
            foreach (var s in x.srcs()) {
                if (IsTlsIndexLoad(x, s) || (s.kind == 2 && IsTlsIndexSy(m, s.sym))) return s.sym;
            }
        }
        return m.sy(0);
    }

    static void ClearSymField44(Mem m) {
        long tbl = m.T(0x11534);
        if (tbl == 0) return;
        for (long chunk = m.u32(tbl + 0x10); chunk != 0; chunk = m.u32(chunk)) {
            long end = m.u32(chunk + 4);
            for (long s = chunk + 12; s < end; s += 0x64) {
                if (m.u8(s + 8) != 0x10) m.w32(s + 0x44, 0);
            }
        }
    }

    static void ClearSymAddressTaken(Mem m) {
        long tbl = m.T(0x11534);
        if (tbl == 0) return;
        for (long chunk = m.u32(tbl + 0x10); chunk != 0; chunk = m.u32(chunk)) {
            long end = m.u32(chunk + 4);
            for (long s = chunk + 12; s < end; s += 0x64) {
                if (m.u8(s + 8) != 0x10) m.w8(s + 9, m.u8(s + 9) & ~2L);
            }
        }
    }
}
