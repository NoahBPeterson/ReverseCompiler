using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Chapter 04 Pre-inline preparation (04.16):
///   NumActualAddresses (10095a00)
///   (NumCanSubstituteActualAddresses and SubstituteActualAddresses are already in Inline.cs)
/// </summary>
public static class NumActualAddresses {
    public const long at = 0x10095a00;
    public static long run(Mem m) => DecidePrepare.NumActualAddresses(m, m.arg[0], m.tu(m.arg[1]), m.tu(m.arg[2]));
}

/// <summary>
/// PrepareInlinee 100951f0 (04.16) up to nested DoInline:
///   MscRVOProcessFunc -> MscRVOCleanup -> [CxxEhCanon(mode=1)]
///   -> NumActualAddresses -> NumCanSubstituteActualAddresses -> SubstituteActualAddresses
/// </summary>
public static class PrepareInlineePre {
    public const long at = 0x100951f0;
    public const string until = "DoInline";
    public const bool chain = true;
    public static long who(Mem m) => m.u32(m.T(0xdccc));
    public static long over(Mem m) => m.u32(m.u32(m.u32(m.arg[0] + 8)) + 0x1c);

    public static void run(Mem m) {
        long calleeFunc = m.arg[0];
        long callerFunc = m.arg[1];
        long cand = m.arg[2];
        int depth = unchecked((int)m.arg[4]);
        int opts = unchecked((int)m.arg[6]);
        int hoisted = unchecked((int)m.arg[7]);
        DecidePrepare.PreparePre(m, calleeFunc, callerFunc, cand, depth, ref opts, hoisted);
    }
}

public static class DecidePrepare {
    // -------------------------------------------------------------------------
    // 04.16 PrepareInlinee pre-DoInline steps (100951f0)
    // Returns false if PrepareInlinee rejects the inlinee before DoInline.
    // -------------------------------------------------------------------------
    public static bool PreparePre(Mem m, long calleeFunc, long callerFunc, long cand, int depth, ref int opts, int hoisted) {
        bool ok = true;
        int localOpts = opts;
        Tu call = m.tu(m.u32(cand + 4));
        long calleeSym = DecideScore.CalleeFeSym(m, call);

        if ((m.u32(callerFunc + 0xe4) & 0x4000000) != 0) localOpts |= 1;
        if ((m.u32(callerFunc + 0xe4) & 4) != 0) localOpts |= 0x10;
        long cfl = m.u8(cand + 0x1c);
        if ((cfl & 4) != 0) localOpts |= 2;
        if ((cfl & 1) != 0) localOpts |= 4;
        if ((cfl & 8) != 0) localOpts |= 8;
        opts = localOpts;

        m.on(calleeFunc, () => {
            Tu entry = m.tu(m.u32(m.u32(m.u32(calleeFunc + 8)) + 0x1c)).next;
            while (!entry.no && entry.kind != 0x17) entry = entry.next;
            if (entry.no) { ok = false; return; }

            long e4 = m.u32(calleeFunc + 0xe4);
            if ((e4 & 0x40) != 0 && m.T(0xdcf4) != 0) {
                throw new NotImplementedException("PrepareInlinee 100951f0: MscCheckAsm (inline asm)");
            }
            if ((cfl & 0x10) == 0) {
                if ((localOpts & 0x10) != 0 && (e4 & 2) != 0) { ok = false; return; }
                int hasAlloca = (int)((e4 >> 12) & 1);
                if (!InlAllocaRelatedChecks(m, calleeSym, hasAlloca, hoisted, localOpts)) { ok = false; return; }
            }
            if ((m.u32(calleeFunc + 0xe8) & 0x800000) != 0) {
                throw new NotImplementedException("PrepareInlinee 100951f0: OmpTransform");
            }

            // RVO + cleanup
            long savedArg0 = m.arg[0];
            m.arg[0] = calleeFunc;
            MscRVOProcessFunc.run(m);
            MscRVOCleanup.run(m);
            m.arg[0] = savedArg0;

            // C++ EH canonicalization (precanon_CxxEH 100c4ff0 + CxxEH_canons + postprocess_CxxEH) if needed
            if ((m.u32(calleeFunc + 0xe4) & 0x1800000) != 0) {
                if ((m.u32(callerFunc + 0xe4) & 0x4000000) != 0 && (m.u8(cand + 0x1c) & 0x10) == 0) { ok = false; return; }
                long outer = m.T(0xdccc);
                if (outer != 0 && (m.u32(outer + 0xe4) & 0x14000000) == 0) {
                    CxxEhCanon.InitEhInfo(m);
                    m.on(outer, () => CxxEhCanon.PreprocessEH(m, outer, 0));
                }
                // reinit_ehinfo 10099720
                m.w32(m.tls + 0xdb2c, 0);
                m.w32(m.tls + 0xdb40, 0);
                for (int i = 0; i < 32; i++) m.w32(m.tls + 0xdb50 + i * 4, 0);
                CxxEhCanon.PreprocessEH(m, calleeFunc, 1);
                CxxEhCanon.CxxEHCanons(m, calleeFunc, 1);
                CxxEhCanon.PostprocessCxxEH(m, calleeFunc);
            }

            // EH/UDT conflict check (EntryHasReturnUDT 10095c30)
            if ((m.u8(cand + 0x1c) & 0x10) == 0 && (m.u32(calleeFunc + 0xe4) & 0xa00000) != 0 && EntryHasReturnUDT(m, entry)) {
                ok = false;
                return;
            }

            // Address / constant actual substitution (reuses Inline.cs)
            int n = NumActualAddresses(m, calleeFunc, entry, call);
            if (n > 0) {
                long s0 = m.arg[0], s1 = m.arg[1];
                m.arg[0] = entry.p; m.arg[1] = n;
                long can = NumCanSubstituteActualAddresses.run(m);
                if (can > 0) {
                    m.arg[0] = entry.p; m.arg[1] = depth;
                    SubstituteActualAddresses.run(m);
                }
                m.arg[0] = s0; m.arg[1] = s1;
            }
        });
        return ok;
    }

    static bool InlAllocaRelatedChecks(Mem m, long calleeSym, int hasAlloca, int hoisted, int opts) {
        if (hasAlloca == 0) return true;
        if ((opts & 4) != 0) return false;
        long fl = m.u32(calleeSym + 0x5c);
        bool ok = (((m.T(0x1073c) == 2 || (fl & 0x80) != 0) && (opts & 2) == 0) || (fl & 0x2000) != 0);
        return ok && hoisted == 0;
    }

    static bool EntryHasReturnUDT(Mem m, Tu entry) {
        Tu p = m.tu(m.u32(entry.p + 0x2c));
        for (int i = 0; i < 2 && !p.no; i++, p = p.next) {
            long b = m.u32(m.u32(p.p + 0x24) + 0xc);
            long fe = b != 0 ? m.u32(b + 4) : 0;
            long np = fe != 0 ? m.u32(fe + 4) : 0;
            if (np != 0) {
                string nm = m.text(np, 32);
                if (nm.Length > 10 && "__$ReturnUdt".IndexOf(nm, StringComparison.Ordinal) is >= 0 and < 2) {
                    return true;
                }
            }
        }
        return false;
    }
    // -------------------------------------------------------------------------
    // 04.16 NumActualAddresses (10095a00)
    // -------------------------------------------------------------------------
    public static int NumActualAddresses(Mem m, long calleeFunc, Tu entry, Tu call) {
        if ((m.u8(calleeFunc + 0xe4) & 0x40) != 0) return 0;
        int count = 0;
        Tu arg = call.src.no ? m.tu(0) : call.src.next;

        long hiddenFe = m.u32(calleeFunc + 4);
        if (hiddenFe != 0) {
            while (!arg.no && !((arg.kind is 1 or 2) && !arg.sym.def.no && arg.sym.def.op is 0x50d or 0x524)) {
                arg = arg.next;
            }
            if (!arg.no) {
                Tu v = arg.sym.def.src;
                if (v.kind == 3) {
                    Sy be = FindBESym(m, hiddenFe);
                    if (!be.no) m.w32(be.p + 0x34, v.p);
                }
                arg = arg.next;
            }
        }

        Tu param = m.tu(m.u32(entry.p + 0x2c));
        for (; !arg.no && !param.no; arg = arg.next) {
            if ((arg.kind is 1 or 2) && !arg.sym.def.no && arg.sym.def.op is 0x50d or 0x524) {
                Tu v = arg.sym.def.src;
                long k = v.kind;
                bool ok = k is 3 or 4 or 7;
                if (ok) {
                    count++;
                    m.w32(param.sym.p + 0x34, v.p);
                } else {
                    m.w32(param.sym.p + 0x34, 0);
                }
                param = param.next;
            }
        }
        return count;
    }

    static Sy FindBESym(Mem m, long feSym) {
        long t = m.tls;
        long bkt = m.u32(t + 0x858 + (m.u32(feSym + 0x28) & 0x3ff) * 4);
        while (bkt != 0 && m.u32(bkt + 4) != feSym) bkt = m.u32(bkt);
        if (bkt == 0) return m.sy(0);
        long entry = m.u32(bkt + 8);
        return entry != 0 ? m.sy(m.u32(entry + 0xc)) : m.sy(0);
    }
}
