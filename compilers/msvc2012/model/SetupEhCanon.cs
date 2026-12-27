using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Chapter 03 C++ EH canonicalization (03.14 - 03.29):
///   init_ehinfo (100c5630)
///   preprocess_EH (100c5070)
///   CxxEH_canons (1007c7d0)
///   postprocess_CxxEH (10225080)
/// </summary>
public static class CxxEhCanon {
    public const long at = 0x100c5070;
    public const string until = "postprocess_CxxEH:leave";
    public const bool chain = true;
    public static long who(Mem m) => m.u32(m.arg[0]);

    public static void run(Mem m) {
        long func = m.arg[0];
        int mode = (int)m.arg[1];
        m.on(func, () => {
            PreprocessEH(m, func, mode);
            CxxEHCanons(m, func, mode);
            PostprocessCxxEH(m, func);
        });
    }

    public static void RunFull(Mem m, long func, int mode = 0) {
        m.w32(m.tls + 0xdb28, 0);
        InitEhInfo(m);
        PreprocessEH(m, func, mode);
        CxxEHCanons(m, func, mode);
        PostprocessCxxEH(m, func);
    }

    // -------------------------------------------------------------------------
    // 03.14 init_ehinfo (100c5630)
    // -------------------------------------------------------------------------
    public static void InitEhInfo(Mem m) {
        long t = m.tls;
        m.w32(t + 0xdb14, 0);
        m.w32(t + 0xdb1c, 0);
        m.w32(t + 0xdb34, 0);
        m.w32(t + 0xdb4c, 0);
        m.w32(t + 0xdb2c, 0);
        m.w32(t + 0xdb30, 0);
        m.w32(t + 0xdb20, 0);
        m.w32(t + 0xdb38, 0);
        m.w32(t + 0xdb3c, 0);
        m.w32(t + 0xdb40, 0);
        m.w32(t + 0xdb44, 0);
        m.w32(t + 0xdb48, 0);
        for (int i = 0; i < 32; i++) m.w32(t + 0xdb50 + i * 4, 0);
    }

    // -------------------------------------------------------------------------
    // 03.15 preprocess_EH (100c5070)
    // -------------------------------------------------------------------------
    public static void PreprocessEH(Mem m, long func, int mode) {
        long t = m.tls;
        long fe4 = m.u32(func + 0xe4);
        m.w32(func + 0xe4, fe4 | 0x10000000L);
        for (long off = 0x12968; off < 0x1297c; off += 4) m.w32(t + off, 0);
        m.w32(t + 0xdb24, 0);

        Tu naHint = m.tu(0);
        Tu cur = m.first;
        while (!cur.no) {
            Tu next = cur.next;
            long ln = cur.line;
            m.line = ln;
            if (ln != 0) m.w32(t + 0xdcb0, ln + m.u32(func + 0x48));

            long k = cur.kind;
            if (k == 0x11) {
                if (cur.op == 0x547) {
                    long lref = cur.src.p;
                    if (lref != 0) {
                        long lsym = m.u32(lref + 0x24);
                        if (lsym != 0 && m.u8(lsym + 0x35) == 0x47) { // 'G'
                            next = MoveNaUnwind(m, cur, ref naHint);
                        }
                    }
                }
            } else if (k == 0x12) {
                if (m.u16(cur.p + 0x48) == 0x328) {
                    long s = cur.src.p;
                    long slot = 0x12968;
                    while (s != 0) {
                        long sym = m.u32(s + 0x24);
                        Tu def = m.tu(m.u32(sym + 0x18));
                        m.w32(t + slot, m.u32(def.src.p + 0x24));
                        def.remove();
                        s = m.u32(s + 4);
                        slot += 4;
                    }
                    cur.remove();
                }
            } else if (k == 0x17) {
                if (mode == 0) m.w32(t + 0xdb14, cur.p);
            } else if (k == 0x1a) {
                long r = m.T(0xdb24);
                while (r != 0 && (m.u32(r + 0x24) != 0 || (m.u32(r + 0x40) != 0 && (m.u8(r + 0x44) & 1) != 0))) {
                    r = m.u32(r + 4);
                }
                long tryNum = r == 0 ? 0xffffffffL : m.u32(r + 0xc);
                long lsym = m.u32(cur.p + 0x2c);
                m.w32(lsym + 0x3b, tryNum);
                long c35 = m.u8(lsym + 0x35);
                if (c35 == 0x47 || c35 == 0x48) {
                    m.w32(t + 0xdb48, m.T(0xdb48) + 1);
                }
            } else if (k == 0x14 && (m.u32(func + 0xe4) & 0x800000L) != 0) {
                long op = cur.op;
                if (op == 0x57d) {
                    long top = m.T(0xdb24);
                    if (top != 0) {
                        long c = m.u32(top + 0x24);
                        if (c != 0) m.w8(c + 8, 1);
                    }
                    long r = NewEhTry(m);
                    long d = m.u32(cur.p + 0x3c);
                    m.w32(d + 0x10, r);
                    m.w32(r + 0x28, cur.p);
                    m.w32(r + 4, top);
                    m.w32(t + 0xdb24, r);
                } else if (op == 0x57e) {
                    long d = m.u32(cur.p + 0x3c);
                    long r = m.T(0xdb24);
                    long c = NewCatch(m, cur, r, m.u32(d + 8), m.u32(d + 4), m.u32(d));
                    m.w32(d, c);
                    m.w32(d + 0x10, r);
                } else if (op == 0x57f) {
                    long r = EhTryPop(m);
                    long fin = m.u32(r + 0x40);
                    if (fin != 0) {
                        long fop = m.u32(fin) != 0 ? 0x58cL : 0x587L;
                        Tu ft = MakeExcept(m, fop);
                        long fd = m.alloc(0x1c);
                        m.w32(ft.p + 0x3c, fd);
                        m.w32(fd + 0x10, r);
                        m.w32(fd + 8, fin);
                        ft.before(cur);
                    }
                    long d = m.u32(cur.p + 0x3c);
                    m.w32(d + 0x10, r);
                    if (m.T(0xdb38) == 0) {
                        m.w32(t + 0xdb20, r);
                        m.w32(t + 0xdb38, r);
                    } else {
                        m.w32(m.T(0xdb20), r);
                        m.w32(t + 0xdb20, r);
                    }
                    cur.line = 0;
                } else if (op == 0x586 || op == 0x58b) {
                    long r = m.T(0xdb24);
                    long d = m.u32(cur.p + 0x3c);
                    long fin = NewFinally(m);
                    m.w32(d + 8, fin);
                    m.w32(r + 0x40, fin);
                    m.w32(fin, op == 0x58b ? 1 : 0);
                    m.w32(r + 0x44, m.u32(r + 0x44) | 1);
                    m.w32(d + 0x10, r);
                }
            }
            cur = next;
        }
    }

    static Tu MoveNaUnwind(Mem m, Tu br, ref Tu hint) {
        if (hint.no) {
            Tu x = br;
            while (!x.no && (x.kind != 0x1a || m.u8(m.u32(x.p + 0x2c) + 0x35) != 0x47)) x = x.next;
            hint = x;
        }
        long targetSym = m.u32(br.src.p + 0x24);
        Tu lbl = hint;
        while (!lbl.no && !(lbl.kind == 0x1a && m.u32(lbl.p + 0x2c) == targetSym)) lbl = lbl.next;
        if (!lbl.no) {
            Tu endBr = lbl.next;
            while (!endBr.no && (!endBr.instr || endBr.op != 0x547)) endBr = endBr.next;
            if (!endBr.no) {
                Tu tail = endBr.prev;
                endBr.unhook();
                endBr.remove();
                // Unlink [lbl .. tail]
                Tu beforeLbl = lbl.prev;
                Tu afterTail = tail.next;
                beforeLbl.next = afterTail;
                if (!afterTail.no) afterTail.prev = beforeLbl;
                lbl.prev = m.tu(0);
                tail.next = m.tu(0);
                InsertListAfter(m, br, lbl, tail);
            }
        }
        return br.next;
    }

    // -------------------------------------------------------------------------
    // 03.16 CxxEH_canons (1007c7d0)
    // -------------------------------------------------------------------------
    public static void CxxEHCanons(Mem m, long func, int mode) {
        long t = m.tls;
        long rememberedR = 0;
        long anyPush = 0;
        Tu cur = m.first;
        while (!cur.no) {
            Tu next = cur.next;
            if (!cur.instr) { cur = next; continue; }

            long ln = cur.line;
            m.line = ln;
            if (ln != 0) m.w32(t + 0xdcb0, ln + m.u32(func + 0x48));

            long op = cur.op;
            if (op == 0x547) {
                rememberedR = m.T(0xdb24);
                if (rememberedR != 0) {
                    long lsym = m.u32(cur.src.p + 0x24);
                    if (m.u32(lsym + 0x3b) != m.u32(rememberedR + 0xc)) {
                        Tu lbl = m.tu(m.u32(lsym + 0x37));
                        Tu nextInstr = FindNextInstr(lbl);
                        Tu prevInstr = FindPrevInstr(lbl);
                        if (!nextInstr.no && nextInstr.op != 0x57f && (prevInstr.no || prevInstr.op != 0x57f)) {
                            Tu ex = MakeExcept(m, 0x582);
                            Tu cp = m.copy(cur.src);
                            cp.fl |= 0x40;
                            ex.src = cp;
                            long d = m.alloc(0x1c);
                            m.w32(ex.p + 0x3c, d);
                            m.w32(d + 4, m.T(0xdb40));
                            ex.before(cur);
                        }
                    }
                }
            } else if (op == 0x579) {
                if (IsNoThrowEligible(m, func)) {
                    long d = m.u32(cur.p + 0x3c);
                    m.w32(d + 8, m.u32(d + 8) | 0x10);
                }
                anyPush |= CanonOpPushState(m, func, cur, mode);
            } else if (op == 0x57a) {
                long d = m.u32(cur.p + 0x3c);
                if (IsNoThrowEligible(m, func) && (m.u32(d + 8) & 7) == 2) {
                    cur.remove();
                } else {
                    CanonOpPopState(m, cur);
                }
            } else if (op == 0x57b) {
                next = CanonOpDtorAction(m, cur);
            } else if (op == 0x57d) {
                long r = m.u32(m.u32(cur.p + 0x3c) + 0x10);
                rememberedR = r;
                m.w32(r + 4, m.T(0xdb24));
                m.w32(t + 0xdb24, r);
                CanonOpEhTryCatch(m, cur);
            } else if (op == 0x57e) {
                long r = m.u32(m.u32(cur.p + 0x3c) + 0x10);
                if (rememberedR == r) {
                    EhTryPop(m);
                    rememberedR = m.T(0xdb24);
                }
                CanonOpEhTryCatch(m, cur);
            } else if (op == 0x57f) {
                CanonOpEhTryCatch(m, cur);
            } else if (op == 0x586 || op == 0x58b) {
                EhTryPop(m);
                rememberedR = m.T(0xdb24);
                CanonOpEhTryCatch(m, cur);
            }
            cur = next;
        }
        if (anyPush == 0) {
            m.w32(func + 0xe4, m.u32(func + 0xe4) & ~0x200000L);
        }
    }

    static bool IsNoThrowEligible(Mem m, long func) {
        if ((m.u32(func + 0xe4) & 0x20) == 0) return false;
        if ((m.u32(func + 0xe4) & 0x800000) == 0 && IsFuncNoThrow(m, func)) return true;
        long outer = m.T(0xdccc);
        if (outer != func && (m.u32(outer + 0xe4) & 0x800000) == 0 && IsFuncNoThrow(m, outer)) return true;
        return false;
    }

    public static bool IsFuncNoThrow(Mem m, long func) {
        long feSym = m.u32(func);
        return IsSymNoThrow(m, feSym);
    }

    public static bool IsSymNoThrow(Mem m, long feSym) {
        if (feSym == 0) return false;
        if ((m.u32(feSym + 0x20) & 0x800) != 0) return true;
        if (m.u8(feSym + 0x34) == 4 && ((m.u32(feSym + 0x3b) >> 15) & 1) != 0) {
            long cgnodes = m.glob(0x103e5f30);
            long node = m.u32(feSym + 0x58);
            if (cgnodes != 0 && node != 0 && m.T(0xdd00) == 0 && CanReadBottomUp(m, node)) {
                return ((m.u8(node + 0x8a) >> 4) & 1) != 0;
            }
        }
        return false;
    }

    public static bool CanReadBottomUp(Mem m, long node) {
        long t = m.tls;
        if (m.T(0xdd00) != 0) return false;
        if (m.T(0x6ec) != 0) {
            long sym = m.u32(node + 4);
            long bkt = m.u32(t + 0x858 + (m.u32(sym + 0x28) & 0x3ff) * 4);
            while (bkt != 0 && m.u32(bkt + 4) != sym) bkt = m.u32(bkt);
            if (bkt == 0 || ((m.u8(bkt + 12) >> 1) & 1) == 0) return false;
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 03.18 canon_OPPUSHSTATE (100bd110)
    // -------------------------------------------------------------------------
    static long CanonOpPushState(Mem m, long func, Tu push, int mode) {
        long t = m.tls;
        long d = m.u32(push.p + 0x3c);
        Tu dtorList = m.tu(m.u32(d));
        m.w32(d, 0);
        long K = m.u32(d + 8) & 7;

        if (!dtorList.no) {
            for (Tu x = dtorList; !x.no; x = x.next) x.line = 0;
            bool opt = m.T(0xdcf4) != 0;
            bool wvmSafe = m.glob(0x103e8444) != 0; // _FWvmSafe (0 for native)
            // Note: QueryCallSideEffect only returns 0 under WPO/CGnodes; check conservatively
            if (opt && !wvmSafe && K != 2) {
                for (Tu x = dtorList; !x.no; x = x.next) {
                    if (x.kind == 0xe && QueryCallSideEffect(m, x) == 0) {
                        m.w32(d + 8, m.u32(d + 8) | 0x10);
                    }
                }
            }
        }

        long flags = m.u32(d + 8);
        bool skip = (flags & 0x10) != 0;
        bool needFlag = ((K == 4 && !skip) || (flags & 0x40) != 0);

        if ((flags & 0x100) != 0) {
            long h = NewEhInfo(m, 7, 0, 0);
            EhStatePush(m, h);
            push.remove();
            return m.T(0x123f4) == 0 ? 1 : 0;
        }

        if (skip) {
            if (K != 2 && K != 4) {
                long h = NewEhInfo(m, K, needFlag ? 1 : 0, 1);
                m.w32(h + 0x1c, dtorList.p);
                EhStatePush(m, h);
                if (needFlag) {
                    long u4 = TypeU4(m);
                    Sy fsym = m.sy(m.u32(h + 0x28));
                    long mask = m.u32(h + 0x24);
                    Tu s1 = MakeSym(m, 0x4fc, u4, fsym);
                    Tu c1 = m.num(u4, mask);
                    Tu dst = MakeSym(m, 0x4fc, u4, fsym);
                    MakeBinaryBefore(m, 0x532, u4, dst, s1, c1, push);
                }
            }
            if (!push.dst.no && push.dst.kind == 2) {
                // FUN_102d2e4e: if dst has no FE sym on base and no use, remove dst
                Tu dst = push.dst;
                Sy b = dst.sym.@base.no ? dst.sym : dst.sym.@base;
                if (m.u32(b.p + 4) == 0 && push.user().no) {
                    push.dropDst(dst);
                }
            }
            if (m.T(0x1073c) == 0 || (m.u32(m.u32(func) + 0xae) & 0x800) != 0) {
                SduRemoveTuple(m, push);
            } else {
                push.op = 0x4f6;
            }
            return 0;
        }

        long H = 0;
        bool reused = false;
        if (K == 4) {
            long cached = m.T(0xdb34);
            if (cached != 0) {
                H = cached;
                long fn = m.u32(H + 0x34);
                m.w32(fn + 0x64, m.u32(fn + 0x64) + 1);
                m.w32(d, 0);
                reused = true;
            }
        } else {
            H = NewEhInfo(m, K, needFlag ? 1 : 0, 0);
            if (K != 2) {
                EhStatePush(m, H);
                m.w32(H + 0x1c, dtorList.p);
            }
        }

        if (!reused) {
            var (copyHead, copyTail) = CopyUniqueList(m, dtorList);
            Tu endEx = MakeExcept(m, 0x580);
            if (!copyTail.no) InsertListAfter(m, copyTail, endEx, endEx);
            else { copyHead = endEx; copyTail = endEx; }

            long lblSym = NewLabelSym(m);
            Tu lbl = MakeLabel(m, lblSym);
            m.w8(lblSym + 0x35, 0x53);
            m.w16(lblSym + 0x47, m.u16(lblSym + 0x47) | 1);
            InsertListAfter(m, lbl, copyHead, endEx);

            m.w32(t + 0xdb48, m.T(0xdb48) + 1);
            long dtorIdx = m.T(0xdb44);
            m.w32(t + 0xdb44, dtorIdx + 1);

            long outerSym = m.u32(m.T(0xdccc));
            long funcletSym = MakeFuncletEntrySym(m, outerSym, dtorIdx);
            long funclet = EhMakeFunclet(m, funcletSym, m.u32(m.T(0xdccc) + 0x18));
            Tu fHead = m.tu(m.u32(m.u32(m.u32(funclet + 8)) + 0x1c));
            InsertListAfter(m, fHead, lbl, endEx);
            EhRemoveTuples(m, funclet);

            if (needFlag) {
                m.line = 0;
                if (K == 4) {
                    H = NewEhInfo(m, 4, 1, 0);
                    if (mode == 0) m.w32(t + 0xdb34, H);
                }
                long skipSym = NewLabelSym(m);
                Tu skipLbl = MakeLabel(m, skipSym);
                skipLbl.before(endEx);

                long u4 = TypeU4(m);
                Sy fsym = m.sy(m.u32(H + 0x28));
                long mask = m.u32(H + 0x24);
                // Insert after lbl:
                // t1 = fsym & mask
                Tu t1 = MakeTmpBinaryAfter(m, 0x531, u4, MakeSym(m, 0x4fc, u4, fsym), m.num(u4, mask), lbl);
                // t2 = cmp(t1, 0)
                Tu t2 = MakeTmpCompareAfter(m, 0x53d, u4, m.use(t1.dst), m.num(u4, 0), t1);
                // br.eq skipLbl
                Tu br = MakeBranchAfter(m, 0x546, 1, skipLbl, m.use(t2.dst), t2, t2);
                // fsym = fsym & ~mask
                MakeBinaryAfter(m, 0x531, u4, MakeSym(m, 0x4fc, u4, fsym), MakeSym(m, 0x4fc, u4, fsym), m.num(u4, ~mask & 0xffffffffL), br);
            }

            m.w32(H + 0x20, lblSym);
            Tu fEnd = m.tu(m.u32(m.u32(m.u32(funclet + 8) + 4) + 0x20));
            for (Tu x = fHead; !x.no && x.p != fEnd.p; x = x.next) x.line = 0;
            m.w32(H + 0x34, funclet);
            m.w32(funclet + 0x64, 1);
        }

        if (needFlag) {
            long u4 = TypeU4(m);
            Sy fsym = m.sy(m.u32(H + 0x28));
            long mask = m.u32(H + 0x24);
            Tu t1 = MakeTmpBinaryAfter(m, 0x532, u4, MakeSym(m, 0x4fc, u4, fsym), m.num(u4, mask), push);
            MakeUnaryAfter(m, 0x510, u4, MakeSym(m, 0x4fc, u4, fsym), m.use(t1.dst), t1);
            if (K == 4 && mode == 0) {
                m.w8(fsym.p + 0xa, m.u8(fsym.p + 0xa) | 4);
            }
        }

        m.w32(d + 4, H);
        if (!push.dst.no && (push.dst.kind is 1 or 2) && !push.dst.sym.def.no) {
            SduHoistTuple(m, push);
        }
        return 1;
    }

    // -------------------------------------------------------------------------
    // 03.24 canon_OPPOPSTATE (1007cbf0)
    // -------------------------------------------------------------------------
    static void CanonOpPopState(Mem m, Tu pop) {
        long d = m.u32(pop.p + 0x3c);
        long K = m.u32(d + 8) & 7;
        if (K == 2) {
            if (!pop.dst.no) {
                Tu use = pop.user();
                if (!use.no && !use.dst.no && (use.dst.kind is 1 or 2) && !use.dst.sym.def.no) {
                    Tu root = SduTreeRoot(m, use);
                    for (Tu x = use; !x.no && x.p != root.next.p; x = x.next) {
                        if (x.op == 0x57a && !x.dst.no) {
                            SduHoistTuple(m, use);
                            return;
                        }
                    }
                }
            }
            return;
        }
        int cnt = (int)m.i32(d);
        int outCnt = 0;
        long ehList = 0;
        do {
            long h = EhStatePop(m);
            if (h != 0 && m.u8(h + 0x10) != 7) {
                m.w32(h + 0x1c, 0);
                if ((m.u32(h + 0x10) & 0x200) == 0) {
                    ehList = EhListAdd(m, ehList, h);
                    m.w32(h + 0x2c, m.u32(h + 0x2c) + 1);
                    outCnt++;
                }
            }
            cnt--;
        } while (cnt > 0);

        if (outCnt == 0) {
            pop.remove();
        } else {
            m.w32(d, outCnt);
            m.w32(d + 4, ehList);
        }
    }

    // -------------------------------------------------------------------------
    // 03.25 canon_OPDTORACTION (100bc630)
    // -------------------------------------------------------------------------
    static Tu CanonOpDtorAction(Mem m, Tu act) {
        long t = m.tls;
        long d = m.u32(act.p + 0x3c);
        int cnt = (int)m.i32(d);
        long flags = m.u32(d + 8);
        bool doPop = (flags & 0x20) != 0;
        long wantK = flags & 7;

        Tu savedNext = act.next;
        long savedType1 = 0;
        Tu outTail = m.tu(0);
        int grpCnt = 0;
        long ehList = 0;
        Tu pendingStarts = m.tu(0);
        long markerHead = 0, markerTail = 0;
        Tu firstMarker = m.tu(0);
        Tu transferBr = m.tu(0);

        long h = doPop ? EhStatePop(m) : m.T(0xdb40);
        while (h != 0) {
            long hk = m.u8(h + 0x10);
            if (hk == wantK) {
                Tu afterThis = outTail;
                if (grpCnt == 0) {
                    if ((m.u32(h + 0x10) & 0x200) == 0) {
                        ehList = EhListAdd(m, ehList, h);
                        m.w32(h + 0x2c, m.u32(h + 0x2c) + 1);
                        grpCnt++;
                        Tu m581 = MakeExcept(m, 0x581);
                        long md = m.alloc(0x1c);
                        m.w32(m581.p + 0x3c, md);
                        m.w32(md + 4, h);
                        if (!outTail.no) InsertListAfter(m, outTail, m581, m581);
                        if (firstMarker.no) firstMarker = m581;
                        long node = m.alloc(8);
                        m.w32(node + 4, m581.p);
                        if (markerHead == 0) markerHead = node;
                        else m.w32(markerTail, node);
                        markerTail = node;
                        afterThis = m581;
                    }
                } else {
                    if ((m.u32(h + 0x10) & 0x200) == 0) {
                        ehList = EhListAdd(m, ehList, h);
                        m.w32(h + 0x2c, m.u32(h + 0x2c) + 1);
                        grpCnt++;
                        Tu m581 = MakeExcept(m, 0x581);
                        long md = m.alloc(0x1c);
                        m.w32(m581.p + 0x3c, md);
                        m.w32(md + 4, h);
                        if (!outTail.no) InsertListAfter(m, outTail, m581, m581);
                        if (firstMarker.no) firstMarker = m581;
                        long node = m.alloc(8);
                        m.w32(node + 4, m581.p);
                        if (markerHead == 0) markerHead = node;
                        else m.w32(markerTail, node);
                        markerTail = node;
                        afterThis = m581;
                    } else {
                        // Close pending group before suppressed state
                        Tu st = MakeExcept(m, 0x57b);
                        if (firstMarker.prev.no) {
                            st.next = firstMarker;
                            firstMarker.prev = st;
                        } else {
                            st.before(firstMarker);
                        }
                        long sd = m.alloc(0x1c);
                        m.w32(st.p + 0x3c, sd);
                        m.w32(sd, grpCnt);
                        m.w32(sd + 4, pendingStarts.p);
                        m.w32(sd + 8, flags);
                        m.w32(sd + 0x10, markerHead);
                        grpCnt = 0;
                        markerHead = 0;
                        markerTail = 0;
                        firstMarker = m.tu(0);
                        Tu en = MakeExcept(m, 0x57c);
                        InsertListAfter(m, outTail, en, en);
                        long ed = m.alloc(0x1c);
                        m.w32(en.p + 0x3c, ed);
                        m.w32(ed, st.p);
                        Tu p = st;
                        while (!p.no) {
                            long pd = m.u32(p.p + 0x3c);
                            Tu nxt = m.tu(m.u32(pd + 4));
                            m.w32(pd + 4, ehList);
                            p = nxt;
                        }
                        pendingStarts = m.tu(0);
                        ehList = 0;
                        afterThis = en;
                    }
                }

                // Emit destructor body
                Tu bodyHead, bodyTail;
                if (!doPop) {
                    (bodyHead, bodyTail) = CopyUniqueList(m, m.tu(m.u32(h + 0x1c)));
                } else {
                    bodyHead = m.tu(m.u32(h + 0x1c));
                    m.w32(h + 0x1c, 0);
                    bodyTail = GetListTail(bodyHead);
                }

                if ((m.u32(h + 0x10) & 0x100) == 0) {
                    long curLine = m.line;
                    for (Tu x = bodyHead; !x.no; x = x.next) x.line = curLine;
                    if (!afterThis.no) InsertListAfter(m, afterThis, bodyHead, bodyTail);
                    outTail = bodyTail;
                } else {
                    long skipSym = NewLabelSym(m);
                    Tu skipLbl = MakeLabel(m, skipSym);
                    long u4 = TypeU4(m);
                    Sy fsym = m.sy(m.u32(h + 0x28));
                    long mask = m.u32(h + 0x24);

                    Tu t1 = MakeTmpBinaryDetached(m, 0x531, u4, MakeSym(m, 0x4fc, u4, fsym), m.num(u4, mask));
                    if (!afterThis.no) InsertListAfter(m, afterThis, t1, t1);
                    Tu t2 = MakeTmpCompareAfter(m, 0x53d, u4, m.use(t1.dst), m.num(u4, 0), t1);
                    Tu br = MakeBranchAfter(m, 0x546, 1, skipLbl, m.use(t2.dst), t2, t2);
                    Tu clr = MakeBinaryAfter(m, 0x531, u4, MakeSym(m, 0x4fc, u4, fsym), MakeSym(m, 0x4fc, u4, fsym), m.num(u4, ~mask & 0xffffffffL), br);

                    long curLine = m.line;
                    for (Tu x = bodyHead; !x.no; x = x.next) x.line = curLine;
                    InsertListAfter(m, clr, bodyHead, bodyTail);
                    InsertListAfter(m, bodyTail, skipLbl, skipLbl);
                    outTail = skipLbl;
                }
            } else if (hk == 1) {
                cnt++;
                savedType1 = h;
            } else if (hk == 6) {
                cnt++;
                long r = m.u32(h + 0x1c);
                if (m.u32(r + 0x40) != 0) {
                    // finally inside try: check FUN_102d2db3 (skip if try D+18 bit 0 or tail 548)
                    long tryTu = m.u32(r + 0x28);
                    bool skipTransfer = (m.u8(m.u32(tryTu + 0x3c) + 0x18) & 1) != 0;
                    if (!skipTransfer) {
                        EmitActionTransfer(m, hk, flags, ref outTail, ref grpCnt, ref firstMarker, ref pendingStarts, ref markerHead, ref markerTail, ref ehList, ref transferBr);
                    }
                }
            } else {
                // Other mismatching state (e.g. catch boundary) -> emit 548/54f
                EmitActionTransfer(m, hk, flags, ref outTail, ref grpCnt, ref firstMarker, ref pendingStarts, ref markerHead, ref markerTail, ref ehList, ref transferBr);
            }

            cnt--;
            if (cnt < 1) {
                if (savedType1 != 0) EhStatePush(m, savedType1);
                if (outTail.no) {
                    m.w32(d + 4, ehList);
                } else {
                    if (grpCnt != 0) {
                        Tu st = MakeExcept(m, 0x57b);
                        if (firstMarker.prev.no) {
                            st.next = firstMarker;
                            firstMarker.prev = st;
                        } else {
                            st.before(firstMarker);
                        }
                        long sd = m.alloc(0x1c);
                        m.w32(st.p + 0x3c, sd);
                        m.w32(sd, grpCnt);
                        m.w32(sd + 4, pendingStarts.p);
                        m.w32(sd + 8, flags);
                        m.w32(sd + 0x10, markerHead);
                        Tu en = MakeExcept(m, 0x57c);
                        InsertListAfter(m, outTail, en, en);
                        long ed = m.alloc(0x1c);
                        m.w32(en.p + 0x3c, ed);
                        m.w32(ed, st.p);
                        pendingStarts = st;
                        outTail = en;
                    }
                    while (!pendingStarts.no) {
                        long pd = m.u32(pendingStarts.p + 0x3c);
                        Tu nxt = m.tu(m.u32(pd + 4));
                        m.w32(pd + 4, ehList);
                        pendingStarts = nxt;
                    }

                    Tu outHead = GetListHead(outTail);
                    if (!transferBr.no && !act.next.no && act.next.op == 0x599) {
                        Tu p599 = act.next;
                        savedNext = p599.next;
                        // Unlink p599
                        p599.prev.next = p599.next;
                        if (!p599.next.no) p599.next.prev = p599.prev;
                        p599.prev = m.tu(0);
                        p599.next = m.tu(0);
                        InsertListAfter(m, act, outHead, outTail);
                        p599.before(transferBr);
                    } else {
                        InsertListAfter(m, act, outHead, outTail);
                    }

                    Tu p5a7 = MakePragma(m, 0x5a7);
                    p5a7.after(act);
                    Tu p5a8 = MakePragma(m, 0x5a8);
                    p5a8.after(outTail);
                    act.remove();
                }
                return savedNext;
            }

            h = doPop ? EhStatePop(m) : m.u32(h + 8);
        }
        return savedNext;
    }

    static void EmitActionTransfer(Mem m, long hk, long flags, ref Tu outTail, ref int grpCnt,
        ref Tu firstMarker, ref Tu pendingStarts, ref long markerHead, ref long markerTail,
        ref long ehList, ref Tu transferBr) {
        if (grpCnt != 0) {
            Tu st = MakeExcept(m, 0x57b);
            if (firstMarker.no || firstMarker.prev.no) {
                st.next = firstMarker;
                if (!firstMarker.no) firstMarker.prev = st;
                if (outTail.no) outTail = st;
            } else {
                st.before(firstMarker);
            }
            long sd = m.alloc(0x1c);
            m.w32(st.p + 0x3c, sd);
            m.w32(sd, grpCnt);
            m.w32(sd + 4, pendingStarts.p);
            m.w32(sd + 8, flags);
            m.w32(sd + 0x10, markerHead);
            grpCnt = 0;
            markerHead = 0;
            markerTail = 0;
            firstMarker = m.tu(0);
            Tu en = MakeExcept(m, 0x57c);
            InsertListAfter(m, outTail, en, en);
            long ed = m.alloc(0x1c);
            m.w32(en.p + 0x3c, ed);
            m.w32(ed, st.p);
            pendingStarts = st;
            outTail = en;
        }
        while (!pendingStarts.no) {
            long pd = m.u32(pendingStarts.p + 0x3c);
            Tu nxt = m.tu(m.u32(pd + 4));
            m.w32(pd + 4, ehList);
            pendingStarts = nxt;
        }
        ehList = 0;

        long brOp = hk == 6 ? 0x54fL : 0x548L;
        long ptrT = TypeU4(m); // 1004 (int), matching c2.dll
        Sy tmp = m.temp(ptrT);
        Tu tmpReg = m.reg(ptrT, tmp);
        Tu br = MakeBranchDetached(m, brOp, 0, tmpReg);
        if (!outTail.no) InsertListAfter(m, outTail, br, br);
        outTail = br;
        transferBr = br;
    }

    // -------------------------------------------------------------------------
    // canon_OPEHTRYCATCH (101930d0)
    // -------------------------------------------------------------------------
    static void CanonOpEhTryCatch(Mem m, Tu tu) {
        long r = m.u32(m.u32(tu.p + 0x3c) + 0x10);
        long op = tu.op;
        if (op == 0x57d) {
            long h = NewEhInfo(m, 6, 0, 0);
            EhStatePush(m, h);
            m.w32(h + 0x1c, r);
            m.w32(r + 0x24, 0);
            m.w32(r + 8, h);
        } else if (op == 0x57e) {
            if (m.u32(r + 0x24) == 0) {
                EhStatePop(m);
                m.w32(r + 0x24, 0xffffffffL);
            }
        } else if (op == 0x586 || op == 0x58b) {
            EhStatePop(m);
        }
    }

    // -------------------------------------------------------------------------
    // 03.29 postprocess_CxxEH (10225080)
    // -------------------------------------------------------------------------
    public static void PostprocessCxxEH(Mem m, long func) {
        long t = m.tls;
        long last599Line = 0;
        m.w32(t + 0xdb24, 0);

        Tu cur = m.first;
        while (!cur.no) {
            Tu next = cur.next;
            long ln = cur.line;
            m.line = ln;
            if (ln != 0) m.w32(t + 0xdcb0, ln + m.u32(func + 0x48));

            if (!cur.instr) {
                if (cur.kind == 0x16 && cur.op == 0x599) last599Line = ln;
                cur = next;
                continue;
            }

            long op = cur.op;
            if (op == 0x57f) {
                long r = m.u32(m.u32(cur.p + 0x3c) + 0x10);
                Tu stop = cur.next;
                while (!stop.no && !stop.instr &&
                       !(stop.kind == 0x16 && stop.op == 0x597) &&
                       stop.kind != 0x18 &&
                       !(stop.kind == 0x1a && m.u8(m.u32(stop.p + 0x2c) + 0x35) == 0)) {
                    stop = stop.next;
                }
                next = stop;
                // Unlink cur (57f)
                cur.prev.next = cur.next;
                if (!cur.next.no) cur.next.prev = cur.prev;
                // Insert R+30 label then 57f before stop
                Tu endLbl = m.tu(m.u32(m.u32(r + 0x30) + 0x37));
                Tu beforeStop = stop.prev;
                endLbl.prev = beforeStop;
                beforeStop.next = endLbl;
                cur.prev = endLbl;
                endLbl.next = cur;
                cur.next = stop;
                stop.prev = cur;

                if ((m.u8(m.u32(cur.p + 0x3c) + 0x18) & 1) == 0) {
                    EhTryPop(m);
                }
            } else if (op == 0x548 || op == 0x54f) {
                long r = m.T(0xdb24);
                if (op == 0x548) {
                    while (r != 0 && m.u32(r + 0x24) == 0) r = m.u32(r + 4);
                }
                if (!cur.src.no && (cur.src.kind is 1 or 2) && cur.src.sym.cls == 3) {
                    int depth = 0;
                    Tu scan = cur.next;
                    Tu rangeEnd = m.tu(0);
                    while (!scan.no) {
                        if (scan.op == 0x57b) depth++;
                        else if (scan.op == 0x57c) depth--;
                        if (depth == 0 && (TupIsReturnFromCatch(m, scan) || scan.op == 0x547)) {
                            rangeEnd = scan;
                            break;
                        }
                        scan = scan.next;
                    }

                    if (!rangeEnd.no) {
                        // Find matching 57f for r
                        Tu endTry = rangeEnd;
                        while (!endTry.no) {
                            endTry = FindNextOpcode(endTry, 0x57f);
                            if (endTry.no || m.u32(m.u32(endTry.p + 0x3c) + 0x10) == r) break;
                        }
                        if (rangeEnd.op != 0x547) rangeEnd = FindNextInstr(rangeEnd);

                        Tu stop = endTry.next;
                        Tu rangeBrTarget = (!rangeEnd.no && rangeEnd.op == 0x547 && !rangeEnd.src.no)
                            ? m.tu(m.u32(m.u32(rangeEnd.src.p + 0x24) + 0x37)) : m.tu(0);
                        while (!stop.no && !stop.instr &&
                               !(stop.kind == 0x16 && (stop.op == 0x597 || stop.op == 0x598)) &&
                               stop.kind != 0x18 &&
                               !(stop.kind == 0x1a && (m.u8(m.u32(stop.p + 0x2c) + 0x35) == 0 || stop.p == rangeBrTarget.p))) {
                            stop = stop.next;
                        }

                        long sln = stop.line;
                        m.line = sln;
                        if (sln != 0) m.w32(t + 0xdcb0, sln + m.u32(func + 0x48));
                        if (m.u32(m.T(0xdd24) + 0xb2) is var names && names != 0 && m.u32(names + 4) != 0) Lines.back(m);
                        Lines.skip(m, func);

                        Tu lblA = MakeLabel(m, NewLabelSym(m));
                        MakeBranchBefore(m, 0x547, 0, lblA, m.tu(0), m.tu(0), stop);
                        lblA.before(stop);
                        Tu lblB = MakeLabel(m, NewLabelSym(m));
                        lblB.before(lblA);

                        // Balance 598/599 in [cur.next .. rangeEnd]
                        var s598 = new Stack<Tu>();
                        Tu startMove = cur.next;
                        for (Tu x = startMove; !x.no && x.p != rangeEnd.p; x = x.next) {
                            if (x.kind == 0x16) {
                                if (x.op == 0x598) s598.Push(x);
                                else if (x.op == 0x599) {
                                    if (s598.Count == 0) {
                                        if (x.p != startMove.p) {
                                            Tu prevX = x.prev;
                                            MoveBefore(startMove, x);
                                            x = prevX;
                                        }
                                    } else {
                                        s598.Pop();
                                    }
                                }
                            }
                        }
                        Tu anchor = startMove;
                        while (s598.Count > 0) {
                            Tu p598 = s598.Pop();
                            if (p598.p != anchor.p) MoveBefore(anchor, p598);
                            anchor = p598;
                        }

                        MoveRangeBefore(lblA, startMove, rangeEnd);
                        MakeBranchAfter(m, 0x547, 0, lblB, m.tu(0), m.tu(0), cur);
                        next = cur.next;
                    }

                    // Resolve temporary target of cur (548/54f)
                    Tu tgt = cur.next;
                    Tu foundLbl = m.tu(0);
                    while (!tgt.no) {
                        long k = tgt.kind;
                        if (k > 0xb) {
                            if (k < 0x16 || k == 0x1f) {
                                if (tgt.op != 0x547) break;
                            } else if (k == 0x16) {
                                if (tgt.op == 0x599) { tgt = tgt.next; continue; }
                                break;
                            } else if (k != 0x1a) {
                                break;
                            }
                            if (tgt.instr) {
                                // tgt is 0x547: consume it and take its target label
                                foundLbl = m.tu(m.u32(m.u32(tgt.src.p + 0x24) + 0x37));
                                RemoveFromBranchList(m, foundLbl, tgt);
                                tgt.remove();
                                next = cur.next;
                            } else {
                                foundLbl = tgt;
                            }
                            break;
                        } else {
                            break;
                        }
                    }
                    if (foundLbl.no) {
                        foundLbl = MakeLabel(m, NewLabelSym(m));
                        foundLbl.after(cur);
                        next = cur.next;
                    }
                    AddToBranchList(m, foundLbl, cur);
                    Tu lref = MakeLabelRef(m, foundLbl);
                    cur.replace(cur.src, lref);
                }
            } else if (op == 0x57b) {
                Tu end57c = cur.next;
                while (!end57c.no && end57c.op != 0x57c) end57c = end57c.next;
                Tu scan = end57c.next;
                while (!scan.no) {
                    Tu scanNext = scan.next;
                    if (scan.instr && scan.op == 0x57b) {
                        long d1 = m.u32(cur.p + 0x3c);
                        long d2 = m.u32(scan.p + 0x3c);
                        if (m.u32(d1 + 8) != m.u32(d2 + 8)) break;
                        m.w32(d1, m.u32(d1) + m.u32(d2));
                        long m1 = m.u32(d1 + 0x10);
                        while (m.u32(m1) != 0) m1 = m.u32(m1);
                        m.w32(m1, m.u32(d2 + 0x10));
                        long l1 = m.u32(d1 + 4);
                        long l2 = m.u32(d2 + 4);
                        long l1Tail = m.u32(l1 + 8);
                        m.w32(l1Tail, l2);
                        m.w32(l2 + 4, l1Tail);
                        m.w32(l1 + 8, m.u32(l2 + 8));

                        end57c.remove();
                        Tu nextEnd = scanNext;
                        while (!nextEnd.no && nextEnd.op != 0x57c) nextEnd = nextEnd.next;
                        m.w32(m.u32(nextEnd.p + 0x3c), cur.p);
                        next = nextEnd.next;
                        scan.remove();
                        scan = next;
                        end57c = nextEnd;
                    } else if (scan.kind == 0x16 && scan.op == 0x599) {
                        scan = scanNext;
                    } else {
                        break;
                    }
                }
            } else if (op == 0x57d) {
                long d = m.u32(cur.p + 0x3c);
                long r = m.u32(d + 0x10);
                if ((m.u8(d + 0x18) & 1) == 0) {
                    m.w32(r + 4, m.T(0xdb24));
                    m.w32(t + 0xdb24, r);
                }
                m.w32(r + 0x24, 0);
            } else if (op == 0x57e) {
                long d = m.u32(cur.p + 0x3c);
                long r = m.u32(d + 0x10);
                long c = m.u32(d);
                if (c == m.u32(r + 0x20)) {
                    long brLine = last599Line;
                    if (cur.line == last599Line) {
                        Tu prevI = FindPrevInstr(cur);
                        brLine = prevI.no ? 0 : prevI.line;
                    }
                    Tu endLbl = m.tu(m.u32(m.u32(r + 0x30) + 0x37));
                    Tu br = MakeBranchBefore(m, 0x547, 0, endLbl, m.tu(0), m.tu(0), cur);
                    br.line = brLine;
                }
                Tu catchLbl = MakeLabel(m, m.u32(c + 0x10));
                catchLbl.before(cur);
                m.w32(r + 0x24, c);
            } else if (op == 0x586 || op == 0x58b) {
                long d = m.u32(cur.p + 0x3c);
                long r = m.u32(d + 0x10);
                long fin = m.u32(d + 8);
                Tu lbl = MakeLabel(m, NewLabelSym(m));
                m.w32(r + 0x38, lbl.p);
                lbl.before(cur);
                Tu finLbl = m.tu(m.u32(m.u32(fin + 4) + 0x37));
                Tu se = MakeBranchBefore(m, 0x54f, 0, finLbl, m.tu(0), m.tu(0), cur);
                m.w32(r + 0x48, se.p);
                finLbl.before(cur);
            } else if (op == 0x587 || op == 0x58c) {
                long d = m.u32(cur.p + 0x3c);
                long r = m.u32(d + 0x10);
                long fin = m.u32(d + 8);
                Tu lbl = MakeLabel(m, NewLabelSym(m));
                m.w32(fin + 8, lbl.p);
                lbl.before(cur);
                Tu endLbl = m.tu(m.u32(m.u32(r + 0x30) + 0x37));
                Tu se = MakeBranchAfter(m, 0x54f, 0, endLbl, m.tu(0), m.tu(0), cur);
                m.w32(fin + 0x10, se.p);
                next = se.next;
            }
            cur = next;
        }

        // Clear H+1c on all non-6/7 records in db3c
        for (long h = m.T(0xdb3c); h != 0; h = m.u32(h + 4)) {
            long hk = m.u8(h + 0x10);
            if (m.u32(h + 0x1c) != 0 && hk != 6 && hk != 7) {
                m.w32(h + 0x1c, 0);
            }
        }
    }

    // -------------------------------------------------------------------------
    // EH data structure helpers
    // -------------------------------------------------------------------------
    static long NewEhTry(Mem m) {
        long t = m.tls;
        long r = m.alloc(0x4c);
        long num = m.T(0xdb30);
        m.w32(r + 0xc, num);
        m.w32(t + 0xdb30, num + 1);
        long lsym = NewLabelSym(m);
        m.w32(r + 0x30, lsym);
        MakeLabel(m, lsym); // sets lsym+0x37 = label tuple
        return r;
    }

    static long NewCatch(Mem m, Tu tu, long r, long adorn, long typeSym, long objSym) {
        long c = m.alloc(0x34);
        m.w32(c + 4, adorn);
        m.w32(c + 0xc, typeSym);
        long lsym = NewLabelSym(m);
        m.w16(lsym + 0x47, m.u16(lsym + 0x47) | 1);
        m.w8(lsym + 0x35, 0x56); // EhNewCatchLabel 100c5530
        m.w32(m.tls + 0xdb48, m.T(0xdb48) + 1);
        m.w32(c + 0x10, lsym);
        m.w32(c + 0x14, objSym);
        m.w8(c + 9, (m.u8(m.u32(tu.p + 0x3c) + 0x18) >> 1) & 1);
        if (m.u32(r + 0x1c) == 0) m.w32(r + 0x20, c);
        else m.w32(m.u32(r + 0x24), c);
        m.w32(r + 0x1c, m.u32(r + 0x1c) + 1);
        m.w32(r + 0x24, c);
        return c;
    }

    static long NewFinally(Mem m) {
        long f = m.alloc(0x1c);
        long lsym = NewLabelSym(m);
        m.w16(lsym + 0x47, m.u16(lsym + 0x47) | 1);
        m.w8(lsym + 0x35, 0x53);
        m.w32(f + 4, lsym);
        MakeLabel(m, lsym);
        return f;
    }

    internal static long EhTryPop(Mem m) {
        long t = m.tls;
        long r = m.T(0xdb24);
        if (r != 0) m.w32(t + 0xdb24, m.u32(r + 4));
        return r;
    }

    internal static long NewEhInfo(Mem m, long kind, long hasFlag, long isSkip) {
        long t = m.tls;
        long h = m.alloc(0x44);
        m.w32(h + 4, m.T(0xdb3c));
        m.w32(t + 0xdb3c, h);
        long fl = (kind & 0xff) | ((hasFlag & 1) << 8) | ((isSkip & 1) << 9);
        m.w32(h + 0x10, fl);
        if (hasFlag != 0) AllocateEhFlag(m, h + 0x24, h + 0x28);
        return h;
    }

    static void AllocateEhFlag(Mem m, long outMaskPtr, long outSymPtr) {
        long t = m.tls;
        long node = m.T(0xdb4c);
        if (node == 0 || ((m.u32(node + 8) << 1) & 0xffffffffL) == 0) {
            node = m.alloc(0xc);
            m.w32(node, m.T(0xdb4c));
            m.w32(node + 8, 1);
            long u4 = 0x1004;
            long fe = Moves.name(m, 2, 4);
            Sy s = m.fresh(4); // user var
            s.cls = 4;
            s.@base = s;
            m.w32(s.p + 4, fe);
            Moves.stands(m, fe, s);
            s.type = 0x2004;
            s.size = 4;
            s.align = 3;
            m.w32(node + 4, s.p);
            m.w32(t + 0xdb28, s.p);
            long outer = m.T(0xdccc);
            if ((m.u32(outer + 0xe4) & 0x200000) != 0 && (m.u32(outer + 0xe4) & 0x20) == 0) {
                s.ba |= 5;
            }
            m.w32(t + 0xdb4c, node);
            Tu initAt = m.tu(m.T(0xdb14));
            Tu zero = m.num(u4, 0);
            Tu dst = MakeSym(m, 0x4fc, u4, s);
            Tu mov = MakeUnaryAfter(m, 0x510, u4, dst, zero, initAt);
            mov.line = 0;
            mov.dst.fl |= 0x2000;
            m.w32(t + 0xdb14, mov.p);
        } else {
            m.w32(node + 8, (m.u32(node + 8) << 1) & 0xffffffffL);
        }
        m.w32(outMaskPtr, m.u32(node + 8));
        m.w32(outSymPtr, m.u32(node + 4));
    }

    internal static void EhStatePush(Mem m, long h) {
        long t = m.tls;
        long id = m.T(0xdb2c);
        m.w32(t + 0xdb2c, id + 1);
        m.w32(h + 0x14, id);
        long top = m.T(0xdb40);
        m.w32(h + 0x18, top == 0 ? 0xffffffffL : m.u32(top + 0x14));
        long bkt = t + 0xdb50 + (id & 31) * 4;
        m.w32(h, m.u32(bkt));
        m.w32(bkt, h);
        m.w32(h + 8, top);
        m.w32(t + 0xdb40, h);
    }

    internal static long EhStatePop(Mem m) {
        long t = m.tls;
        long top = m.T(0xdb40);
        if (top != 0) m.w32(t + 0xdb40, m.u32(top + 8));
        return top;
    }

    internal static long EhListAdd(Mem m, long head, long h) {
        long n = m.alloc(0x10);
        m.w32(n + 0xc, h);
        if (head == 0) {
            m.w32(n + 8, n);
            return n;
        }
        long tail = m.u32(head + 8);
        m.w32(tail, n);
        m.w32(n + 4, tail);
        m.w32(head + 8, n);
        return head;
    }

    static long MakeFuncletEntrySym(Mem m, long outerSym, long idx) {
        long s = m.alloc(0x90);
        m.w8(s + 0x34, 4);
        m.w8(s + 0x36, 0x20);
        m.w32(s + 0x28, m.key());
        m.w32(s + 0x3b, 0x10c067);
        m.w32(s + 0x5c, 0x22);
        m.w32(s + 0xc, m.u32(outerSym + 0xc));
        m.w32(s + 4, m.u32(outerSym + 4));
        return s;
    }

    static long EhMakeFunclet(Mem m, long sym, long symtab) {
        long f = m.alloc(0x10c);
        m.w32(f + 0xe4, 0xa0000);
        m.w32(f, sym);
        m.w32(f + 0x18, symtab);
        Tu b1 = m.make(0x19, 0x5a4, 0);
        Tu b2 = m.make(0x19, 0x5a4, 0);
        b1.next = b2;
        b2.prev = b1;
        long fg = m.alloc(0x34);
        long blk = m.alloc(0xe0);
        m.w32(blk + 0x1c, b1.p);
        m.w32(blk + 0x20, b2.p);
        m.w32(fg, blk);
        m.w32(fg + 4, blk);
        m.w32(f + 8, fg);
        return f;
    }

    static void EhRemoveTuples(Mem m, long funclet) {
        Tu cur = m.tu(m.u32(m.u32(m.u32(funclet + 8)) + 0x1c));
        while (!cur.no) {
            Tu next = cur.next;
            if (cur.instr && cur.op == 0x54e) { cur.unhook(); cur.remove(); }
            cur = next;
        }
    }

    // -------------------------------------------------------------------------
    // Tuple / Sdu / List helpers
    // -------------------------------------------------------------------------
    public static long TypeU4(Mem m) {
        long t = m.glob(0x103fa54c);
        return t != 0 ? t : 0x2004;
    }

    static Tu MakeSym(Mem m, long op, long type, Sy sym) {
        Tu t = m.make(2, op, type);
        t.sym = sym;
        return t;
    }

    internal static Tu MakeExcept(Mem m, long op) {
        Tu t = m.make(0x14, op, TypeU4(m));
        m.w8(t.p + 0xd, 1);
        t.line = m.line;
        return t;
    }

    static Tu MakePragma(Mem m, long op) {
        Tu t = m.make(0x16, op, 0);
        t.line = m.line;
        return t;
    }

    internal static long NewLabelSym(Mem m) {
        long s = m.alloc(0x60), k = m.key();
        m.w8(s + 0x34, 3);
        m.w8(s + 0x35, 0x20);
        m.w32(s + 0x28, k);
        // newlabel 101231f0 leaves +3b zero. preprocess_EH 100c5070 assigns it when visiting a label.
        long tab = m.T(0xf704);
        if (tab != 0) { long b = tab + (k & 0x3ff) * 4; m.w32(s, m.u32(b)); m.w32(b, s); }
        return s;
    }

    internal static Tu MakeLabel(Mem m, long lsym) {
        Tu l = m.make(0x1a, 0x590, 0);
        m.w32(l.p + 0x2c, lsym);
        m.w32(lsym + 0x37, l.p);
        l.line = m.line;
        return l;
    }

    internal static Tu MakeLabelRef(Mem m, Tu lbl) {
        Tu r = m.make(4, 0x506, 0);
        m.w32(r.p + 0x24, m.u32(lbl.p + 0x2c));
        r.fl |= 0x40;
        return r;
    }

    internal static void AddToBranchList(Mem m, Tu lbl, Tu br) => Flow.hook(br, lbl);

    static void RemoveFromBranchList(Mem m, Tu lbl, Tu br) => br.unhook();

    static Tu MakeBranchDetached(Mem m, long op, long cc, Tu tgt) {
        Tu br = m.make(0x11, op, 0);
        m.w8(br.p + 0xd, op is >= 0x548 and <= 0x54f ? 9 : 1);
        br.cc = cc;
        br.line = m.line;
        if (!tgt.no) {
            if (tgt.kind == 0x1a) {
                AddToBranchList(m, tgt, br);
                tgt = MakeLabelRef(m, tgt);
            }
            br.append(tgt);
        }
        return br;
    }

    internal static Tu MakeBranchBefore(Mem m, long op, long cc, Tu tgt, Tu cond, Tu cmpTu, Tu anchor) {
        Tu br = MakeBranchDetached(m, op, cc, tgt);
        if (!cond.no) br.append(cond); if (!cmpTu.no) br.asks(cmpTu);
        br.before(anchor);
        return br;
    }

    internal static Tu MakeBranchAfter(Mem m, long op, long cc, Tu tgt, Tu cond, Tu cmpTu, Tu anchor) {
        Tu br = MakeBranchDetached(m, op, cc, tgt);
        if (!cond.no) br.append(cond); if (!cmpTu.no) br.asks(cmpTu);
        InsertListAfter(m, anchor, br, br);
        return br;
    }

    internal static Tu MakeUnaryAfter(Mem m, long op, long type, Tu dst, Tu src, Tu anchor) {
        Tu x = m.make(op == 0x525 ? 0xd : 0xc, op, type);
        m.w8(x.p + 0xd, 1);
        x.line = m.line;
        if (!dst.no) x.appendDst(dst);
        if (!src.no) x.append(src);
        InsertListAfter(m, anchor, x, x);
        return x;
    }

    static Tu MakeBinaryBefore(Mem m, long op, long type, Tu dst, Tu s1, Tu s2, Tu anchor) {
        Tu x = m.make(op == 0x525 ? 0xd : 0xc, op, type);
        m.w8(x.p + 0xd, 1);
        x.line = m.line;
        if (!dst.no) x.appendDst(dst);
        x.append(s1);
        x.append(s2);
        x.before(anchor);
        return x;
    }

    internal static Tu MakeBinaryAfter(Mem m, long op, long type, Tu dst, Tu s1, Tu s2, Tu anchor) {
        Tu x = m.make(op == 0x525 ? 0xd : 0xc, op, type);
        m.w8(x.p + 0xd, 1);
        x.line = m.line;
        if (!dst.no) x.appendDst(dst);
        x.append(s1);
        x.append(s2);
        InsertListAfter(m, anchor, x, x);
        return x;
    }

    static Tu MakeTmpBinaryDetached(Mem m, long op, long type, Tu s1, Tu s2) {
        Sy tmp = m.temp(type);
        Tu x = m.make(op == 0x525 ? 0xd : 0xc, op, type);
        m.w8(x.p + 0xd, 1);
        x.line = m.line;
        Tu d = m.reg(type, tmp);
        x.appendDst(d);
        tmp.def = x;
        x.append(s1);
        x.append(s2);
        return x;
    }

    static Tu MakeTmpBinaryAfter(Mem m, long op, long type, Tu s1, Tu s2, Tu anchor) {
        Tu x = MakeTmpBinaryDetached(m, op, type, s1, s2);
        InsertListAfter(m, anchor, x, x);
        return x;
    }

    static Tu MakeTmpCompareAfter(Mem m, long op, long type, Tu s1, Tu s2, Tu anchor) {
        long ccType = 0x9000;
        Sy tmp = m.temp(ccType);
        Tu x = m.make(op == 0x525 ? 0xd : 0xc, op, type);
        m.w8(x.p + 0xd, 1);
        x.line = m.line;
        Tu d = m.reg(ccType, tmp);
        x.appendDst(d);
        tmp.def = x;
        x.append(s1);
        x.append(s2);
        InsertListAfter(m, anchor, x, x);
        return x;
    }

    internal static (Tu head, Tu tail) CopyUniqueList(Mem m, Tu srcHead) {
        if (srcHead.no) return (m.tu(0), m.tu(0));
        var symMap = new Dictionary<long, Sy>();
        var lblMap = new Dictionary<long, long>();
        var lblTuMap = new Dictionary<long, Tu>();
        // Pre-pass: map labels defined in list (create label tuples upfront so forward branches hook onto them)
        for (Tu x = srcHead; !x.no; x = x.next) {
            if (x.kind == 0x1a) {
                long oldSym = m.u32(x.p + 0x2c);
                long newSym = NewLabelSym(m);
                lblMap[oldSym] = newSym;
                Tu lt = MakeLabel(m, newSym);
                lt.line = x.line;
                lblTuMap[oldSym] = lt;
            }
        }
        Tu head = m.tu(0), tail = m.tu(0);
        for (Tu x = srcHead; !x.no; x = x.next) {
            Tu c;
            if (x.kind == 0x1a) {
                c = lblTuMap[m.u32(x.p + 0x2c)];
            } else {
                c = m.copy(x);
                c.prev = m.tu(0);
                c.next = m.tu(0);
                if (c.instr) {
                    // Clone srcs and dsts, remapping temps defined in this list and labels
                    RemapLeaves(m, c, true, symMap, lblMap);
                    RemapLeaves(m, c, false, symMap, lblMap);
                    if (c.kind == 0x11 && m.u32(c.p + 0x3c) != 0) {
                        m.w32(c.p + 0x3c, 0);
                        if (!c.src.no && !c.src.next.no && c.src.next.kind == 1 && !c.src.next.sym.def.no) {
                            c.asks(c.src.next.sym.def);
                        }
                    }
                }
            }
            if (head.no) { head = c; tail = c; }
            else { tail.next = c; c.prev = tail; tail = c; }
        }
        return (head, tail);
    }

    static void RemapLeaves(Mem m, Tu ins, bool isSrc, Dictionary<long, Sy> symMap, Dictionary<long, long> lblMap) {
        Tu orig = isSrc ? ins.src : ins.dst;
        if (orig.no) return;
        Tu newHead = m.tu(0), newTail = m.tu(0);
        for (Tu o = orig; !o.no; o = o.next) {
            Tu c = CloneLeaf(m, o, ins, isSrc, symMap, lblMap);
            c.next = m.tu(0);
            if (newHead.no) { newHead = c; newTail = c; }
            else { newTail.next = c; newTail = c; }
        }
        if (isSrc) ins.src = newHead; else ins.dst = newHead;
    }

    static Tu CloneLeaf(Mem m, Tu o, Tu ins, bool isSrc, Dictionary<long, Sy> symMap, Dictionary<long, long> lblMap) {
        Tu c = m.copy(o);
        c.next = m.tu(0);
        if (c.kind is 1 or 2) {
            Sy s = c.sym;
            if (!s.no) {
                if (!isSrc && s.cls == 3 && !s.def.no) {
                    Sy ns = m.temp(s.type);
                    ns.def = ins;
                    symMap[s.p] = ns;
                    if (c.kind == 1 && c.phys.p == s.p) c.phys = ns;
                    c.sym = ns;
                } else if (symMap.TryGetValue(s.p, out var mapped)) {
                    if (c.kind == 1 && c.phys.p == s.p) c.phys = mapped;
                    c.sym = mapped;
                }
            }
        } else if (c.kind == 4) {
            long oldSym = m.u32(c.p + 0x24);
            if (lblMap.TryGetValue(oldSym, out var newSym)) {
                m.w32(c.p + 0x24, newSym);
                Tu lbl = m.tu(m.u32(newSym + 0x37));
                if (!lbl.no) AddToBranchList(m, lbl, ins);
            }
        } else if (c.kind is 5 or 6) {
            if (!c.@base.no) c.@base = CloneLeaf(m, c.@base, ins, true, symMap, lblMap);
            if (!c.index.no) c.index = CloneLeaf(m, c.index, ins, true, symMap, lblMap);
        }
        return c;
    }

    static void InsertListAfter(Mem m, Tu anchor, Tu head, Tu tail) {
        if (head.no) return;
        if (tail.no) tail = GetListTail(head);
        Tu after = anchor.next;
        anchor.next = head;
        head.prev = anchor;
        tail.next = after;
        if (!after.no) after.prev = tail;
    }

    static Tu GetListHead(Tu x) {
        while (!x.no && !x.prev.no) x = x.prev;
        return x;
    }

    static Tu GetListTail(Tu x) {
        while (!x.no && !x.next.no) x = x.next;
        return x;
    }

    static void MoveBefore(Tu anchor, Tu x) {
        if (anchor.p == x.p) return;
        x.prev.next = x.next;
        if (!x.next.no) x.next.prev = x.prev;
        x.before(anchor);
    }

    static void MoveRangeBefore(Tu anchor, Tu first, Tu last) {
        if (first.no || last.no) return;
        Tu beforeFirst = first.prev;
        Tu afterLast = last.next;
        beforeFirst.next = afterLast;
        if (!afterLast.no) afterLast.prev = beforeFirst;
        Tu beforeAnchor = anchor.prev;
        beforeAnchor.next = first;
        first.prev = beforeAnchor;
        last.next = anchor;
        anchor.prev = last;
    }

    internal static Tu FindNextInstr(Tu x) {
        for (Tu c = x.next; !c.no; c = c.next) if (c.instr) return c;
        return x.m.tu(0);
    }

    internal static Tu FindPrevInstr(Tu x) {
        for (Tu c = x.prev; !c.no; c = c.prev) if (c.instr) return c;
        return x.m.tu(0);
    }

    static Tu FindNextOpcode(Tu x, long op) {
        for (Tu c = x.next; !c.no; c = c.next) if (c.op == op) return c;
        return x.m.tu(0);
    }

    static bool TupIsReturnFromCatch(Mem m, Tu x) {
        if (!x.instr) return false;
        if (x.op == 0x528) return true;
        if (x.op == 0x547 && !x.src.no) {
            long lsym = m.u32(x.src.p + 0x24);
            Tu lbl = m.tu(m.u32(lsym + 0x37));
            Tu c = lbl.next;
            while (!c.no && c.kind == 0x1a) c = c.next;
            return !c.no && c.kind == 0x18;
        }
        return false;
    }

    internal static int QueryCallSideEffect(Mem m, Tu call) {
        if (m.glob(0x103e5f30) == 0 || m.T(0xdd00) != 0) return 1;
        Tu s0 = call.src;
        if (s0.no) return 1;
        long feSym = 0;
        if (s0.kind == 4) {
            feSym = m.u32(s0.p + 0x24);
        } else if (((1 << (int)(s0.kind & 0x1f)) & 0x1e) != 0) {
            long b = m.u32(m.u32(s0.p + 0x24) + 0xc);
            long f = b != 0 ? m.u32(b + 4) : 0;
            if (f != 0 && (m.u32(f + 0x3b) & 0x400) != 0) feSym = f;
        }
        if (feSym == 0) return 1;
        if ((m.u8(call.p + 0x41) & 5) != 0) return 1;
        if (m.u8(feSym + 0x34) != 4 || (m.u32(feSym + 0x3b) & 0x8000) == 0) return 1;
        long node = m.u32(feSym + 0x58);
        if (node == 0) return 1;
        if (((m.u32(node + 0xfc) >> 8) & 1) != 0 && (m.u8(call.p + 0x48) & 1) == 0) return 1;
        if (!CanReadBottomUp(m, node)) return 1;
        if (((m.u8(node + 0x89) >> 7) & 1) == 0) return 1;
        long sidePtr = m.u32(node + 0x6c);
        if (sidePtr == 0 || m.u32(sidePtr) != 0) return 1;
        if (((m.u8(node + 0x8b) >> 1) & 1) != 0) return 1;
        return (int)((m.u32(feSym + 0x5c) >> 17) & 1);
    }

    static Tu SduTreeRoot(Mem m, Tu x) {
        Tu cur = x;
        while (!cur.no && !cur.dst.no && (cur.dst.kind is 1 or 2) && !cur.dst.sym.def.no) {
            Tu u = cur.user();
            if (u.no) break;
            cur = u;
        }
        return cur;
    }

    public static void SduHoistTuple(Mem m, Tu tu) {
        Tu oldDst = tu.dst;
        long cls = (tu.type >> 12) & 0x1f;
        Tu newDst;
        if (cls is 6 or 7) {
            long tsz = tu.type & 0xfff;
            long fe = Moves.name(m, Moves.kind(tu.type), tsz);
            Sy s = m.fresh(4);
            s.cls = 4;
            s.@base = s;
            m.w32(s.p + 4, fe);
            Moves.stands(m, fe, s);
            s.type = tu.type;
            s.size = tu.type & 0xfff;
            s.align = 4;
            newDst = MakeSym(m, 0x4fc, tu.type, s);
        } else {
            Sy s = m.temp(tu.type);
            s.bb |= 4;
            newDst = MakeSym(m, 0x4fc, tu.type, s);
        }
        Tu useIns = tu.user(out Tu useLeaf);
        tu.replaceDst(oldDst, newDst);
        Tu rep = m.use(newDst);
        if (!useLeaf.no) {
            rep.type = useLeaf.type;
            if (useIns.no) {
                rep.before(useLeaf);
                useLeaf.remove();
            } else {
                useIns.replace(useLeaf, rep);
            }
        }
    }

    public static void SduRemoveTuple(Mem m, Tu tu) {
        Tu src = tu.src;
        Tu dst = tu.dst;
        bool dstWasDef = !dst.no && (dst.kind is 1 or 2) && !dst.sym.def.no;
        if (!src.no && (src.kind is 1 or 2) && !src.sym.def.no) {
            if (dst.no) {
                SduRemoveNoEffectDef(m, src);
            } else {
                Sy oldSrc = src.sym;
                tu.dropDst(dst);
                Tu def = src.sym.def;
                def.replaceDst(def.dst, dst);
                if (dstWasDef) {
                    m.defines(dst.sym, def);
                }
            }
        } else if (!dst.no) {
            Tu useIns = m.tu(0), useLeaf = m.tu(0);
            if (dstWasDef) useIns = tu.user(out useLeaf);
            tu.dropDst(dst);
            tu.drop(src);
            if (dstWasDef) {
                if (!useIns.no && !useLeaf.no) {
                    useIns.replace(useLeaf, src);
                }
            } else {
                long cls = (tu.type >> 12) & 0x1f;
                if (cls is 6 or 7) {
                    Tu mov = MakeBinaryAfter(m, 0x525, tu.type, dst, src, m.num(TypeU4(m), tu.type & 0xfff), tu);
                } else {
                    MakeUnaryAfter(m, 0x510, tu.type, dst, src, tu);
                }
            }
        }
        tu.remove();
    }

    internal static void SduRemoveNoEffectDef(Mem m, Tu leaf) {
        if (leaf.no || leaf.kind is not (1 or 2)) return;
        Tu def = leaf.sym.def;
        if (def.no) return;
        Tu dst = m.tu(0);
        foreach (var d in def.dsts()) if (d.kind is 1 or 2 && d.sym.p == leaf.sym.p) { dst = d; break; }
        if (def.kind == 0xe) {
            if (QueryCallSideEffect(m, def) == 0) {
                var srcs = new List<Tu>();
                foreach (var s in def.srcs()) srcs.Add(s);
                Sy freeSym = !dst.no && dst.kind is 1 or 2 && dst.sym.@base.cls == 3 ? dst.sym.@base : m.sy(0);
                def.remove();
                if (!freeSym.no) m.free(freeSym);
                foreach (var s in srcs) SduRemoveNoEffectDef(m, s);
                return;
            }
            if (!dst.no) {
                Sy freeSym = dst.kind is 1 or 2 && dst.sym.@base.cls == 3 ? dst.sym.@base : m.sy(0);
                def.dropDst(dst);
                if (!freeSym.no) m.free(freeSym);
            }
            return;
        }
        if (def.kind == 0x12) {
            if (!dst.no) {
                Sy freeSym = dst.kind is 1 or 2 && dst.sym.@base.cls == 3 ? dst.sym.@base : m.sy(0);
                def.dropDst(dst);
                if (!freeSym.no) m.free(freeSym);
            }
            return;
        }
        if (def.op is 0x510 or 0x50d or 0x515 or 0x516 or 0x52c or 0x52d or 0x52e or 0x531 or 0x532 or 0x533) {
            var srcs = new List<Tu>();
            foreach (var s in def.srcs()) srcs.Add(s);
            Sy freeSym = !dst.no && dst.kind is 1 or 2 && dst.sym.@base.cls == 3 ? dst.sym.@base : m.sy(0);
            def.remove();
            if (!freeSym.no) m.free(freeSym);
            foreach (var s in srcs) SduRemoveNoEffectDef(m, s);
        } else if (!dst.no) {
            Sy freeSym = dst.kind is 1 or 2 && dst.sym.@base.cls == 3 ? dst.sym.@base : m.sy(0);
            def.dropDst(dst);
            if (!freeSym.no) m.free(freeSym);
        }
    }
}
