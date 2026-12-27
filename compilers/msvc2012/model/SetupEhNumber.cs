using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// Chapter 03 Region tree & EH liveness/numbering (03.30 - 03.52):
///   RgnCreateRegionTree (10096cf0)
///   EhSynchronousCleanup (100996c0)
///   EhStateNumbering (1010a020)
///   RgnCleanupInitialEh (101051e0)
/// </summary>
public static class RgnCreateRegionTree {
    public const long at = 0x10096cf0;

    public static void run(Mem m) {
        long func = m.func;
        long t = m.tls;
        bool noOpt = m.T(0xdcf4) == 0 || m.glob(0x103e8444) != 0;
        long locBlk = m.u32(func + 0x28);
        if (noOpt && locBlk != 0) {
            while (locBlk != 0) {
                m.w32(locBlk + 8, 0);
                locBlk = m.u32(locBlk + 0xc);
            }
            locBlk = 0;
        }
        m.w32(t + 0x113f8, 0);
        m.w32(t + 0x113fc, 0);
        m.w32(func + 0x30, 0);
        m.w32(t + 0x11400, func);

        long root = RgnMakeRegion(m, 2, 0, 0, 0);
        m.w32(t + 0x113f8, root);
        m.w32(root + 0x20, func);
        m.w32(t + 0x113fc, root);

        int tryNum = 0, finNum = 0, excNum = 0, fltNum = 0, catNum = 0;
        for (Tu cur = m.first; !cur.no; cur = cur.next) {
            long op = cur.op;
            switch (op) {
                case 0x56d:
                case 0x57d: {
                    tryNum++;
                    long r = RgnMakeRegion(m, 3, cur.p, tryNum, m.T(0x113fc));
                    m.w32(t + 0x113fc, r);
                    if (m.T(0x113f8) == 0) m.w32(t + 0x113f8, r);
                    if (op == 0x56d) {
                        long d = m.u32(cur.p + 0x3c);
                        m.w32(r + 0x20, d);
                        m.w32(r + 0x24, m.u32(d + 4) == 1 ? 1 : 0);
                    } else {
                        m.w32(r + 0x24, 2);
                    }
                    break;
                }
                case 0x56e:
                    Rgn.set(cur, m.T(0x113fc));
                    tryNum--;
                    break;
                case 0x56f: {
                    finNum++;
                    long r = RgnMakeRegion(m, 5, cur.p, finNum, m.T(0x113fc));
                    m.w32(r + 0x20, m.u32(cur.p + 0x3c));
                    m.w32(t + 0x113fc, r);
                    break;
                }
                case 0x570:
                    finNum--;
                    Rgn.set(cur, m.T(0x113fc));
                    PopRegion(m);
                    PopRegion(m);
                    break;
                case 0x571: {
                    excNum++;
                    long parent = m.T(0x113fc);
                    long r = RgnMakeRegion(m, 4, cur.p, excNum, parent);
                    m.w32(r + 0x20, m.u32(cur.p + 0x3c));
                    m.w32(parent + 0x44, m.u32(parent + 0x44) | 1);
                    m.w32(t + 0x113fc, r);
                    break;
                }
                case 0x572:
                    excNum--;
                    Rgn.set(cur, m.T(0x113fc));
                    PopRegion(m);
                    if ((m.u8(m.T(0x113fc) + 0x44) & 2) != 0) PopRegion(m);
                    break;
                case 0x573: {
                    fltNum++;
                    long parent = m.T(0x113fc);
                    long r = RgnMakeRegion(m, 6, cur.p, fltNum, parent);
                    m.w32(r + 0x20, m.u32(cur.p + 0x3c));
                    m.w32(parent + 0x44, m.u32(parent + 0x44) | 2);
                    m.w32(t + 0x113fc, r);
                    break;
                }
                case 0x575:
                    fltNum--;
                    Rgn.set(cur, m.T(0x113fc));
                    PopRegion(m);
                    if ((m.u8(m.T(0x113fc) + 0x44) & 1) != 0) PopRegion(m);
                    break;
                case 0x553:
                    if (cur.kind == 0x12 && m.u16(cur.p + 0x48) is 0xb94 or 0xb95 or 0xb97) {
                        long curR = m.T(0x113fc);
                        if (curR != 0) m.w32(curR + 0x14, m.u32(curR + 0x14) | 1);
                    }
                    break;
                case 0x57e: {
                    if (m.u32(m.T(0x113fc) + 4) == 8) {
                        PopRegion(m);
                        catNum--;
                    }
                    catNum++;
                    long r = RgnMakeRegion(m, 8, cur.p, catNum, m.T(0x113fc));
                    m.w32(t + 0x113fc, r);
                    for (Tu p = Rgn.back(cur); !p.no && p.kind == 0x1a; p = Rgn.back(p)) {
                        Rgn.set(p, r);
                    }
                    break;
                }
                case 0x57f: {
                    long curR = m.T(0x113fc);
                    long grandParent = m.u32(m.u32(curR + 0x10) + 0x10);
                    for (Tu p = Rgn.back(cur); !p.no && (p.kind == 0x1a || (p.kind == 0x14 && p.op == 0x58f)); p = Rgn.back(p)) {
                        Rgn.set(p, grandParent);
                    }
                    Rgn.set(cur, curR);
                    PopRegion(m);
                    catNum--;
                    PopRegion(m);
                    tryNum--;
                    break;
                }
                case 0x598:
                    if (noOpt && m.u32(cur.p + 0x2c) != 0) {
                        long lb = m.u32(cur.p + 0x2c);
                        if (m.u32(lb + 8) == 0) m.w32(lb + 8, locBlk);
                        locBlk = lb;
                    }
                    break;
            }
            if (cur.kind == 0x12) {
                long sub = m.u16(cur.p + 0x48);
                if (sub is 0xb94 or 0xb95 or 0xb97) {
                    long cr = m.T(0x113fc);
                    m.w32(cr + 0x14, m.u32(cr + 0x14) | 1);
                }
            }
            if (!cur.instr) {
                if (cur.kind == 0x1a) Rgn.set(cur, m.T(0x113fc));
            } else if (op is not (0x56e or 0x570 or 0x572 or 0x575 or 0x57f)) {
                Rgn.set(cur, m.T(0x113fc));
            }
        }
        m.w32(func + 0x2c, m.T(0x113f8));
    }

    static long RgnMakeRegion(Mem m, long kind, long tu, int num, long parent) {
        long t = m.tls;
        long func = m.T(0x11400);
        long node = m.alloc(8);
        long r = m.alloc(0x68);
        m.w32(node + 4, m.u32(func + 0x30));
        m.w32(node, r);
        m.w32(func + 0x30, node);
        m.w32(r, num);
        m.w32(r + 4, kind);
        m.w32(r + 8, tu);
        m.w32(r + 0xc, 0);
        m.w32(r + 0x10, parent);
        m.w32(r + 0x14, m.u32(r + 0x14) & ~1L);
        if (parent != 0) {
            long cnode = m.alloc(8);
            m.w32(cnode, r);
            m.w32(cnode + 4, m.u32(parent + 0xc));
            m.w32(parent + 0xc, cnode);
        }
        return r;
    }

    static void PopRegion(Mem m) {
        long t = m.tls;
        long cur = m.T(0x113fc);
        if (cur != 0) m.w32(t + 0x113fc, m.u32(cur + 0x10));
    }
}

/// <summary>EhSynchronousCleanup 100996c0 (03.30 - 03.39)</summary>
public static class EhSynchronousCleanup {
    public const long at = 0x100996c0;

    public static void run(Mem m) {
        long func = m.func;
        if ((m.u32(func + 0xe4) & 0x200000) == 0) return;
        if (m.T(0x123f4) != 0 && (m.u32(func + 0xe4) & 0x20) == 0 && m.T(0xdb34) != 0) return;
        if (EhSyncWalk(m, func, 0) != 0) {
            EhSyncWalk(m, func, 1);
        }
    }

    static int EhSyncWalk(Mem m, long func, int pass) {
        long t = m.tls;
        int anyDead = 0, anyLive = 0, type4Bal = 0, noThrowDepth = 0;
        bool firstType4 = true;
        EhNumberHelpers.ReinitEhInfo(m);

        Tu end = m.last;
        Tu cur = m.first.next;
        while (!cur.no && cur.p != end.p) {
            Tu next = cur.next;
            long op = cur.op;
            if (op == 0x528) {
                if (type4Bal != 0) {
                    type4Bal--;
                    long h4 = m.T(0xdb34);
                    long rem = m.i32(h4 + 0x30) - 1;
                    m.w32(h4 + 0x30, rem);
                    if (rem == 0) {
                        if (pass == 0) {
                            if ((m.u32(h4 + 0x10) & 0x800) == 0) anyDead |= 1;
                            else { anyLive |= 1; m.w32(h4 + 0x10, m.u32(h4 + 0x10) & ~0x400L); }
                        } else if ((m.u32(h4 + 0x10) & 0x400) != 0) {
                            m.w32(t + 0xdb34, 0);
                        }
                    }
                }
            } else if (op == 0x545) {
                if (pass == 0 && noThrowDepth == 0) {
                    if (!((m.u32(func + 0xe4) & 0x20) != 0 && EhNumberHelpers.IsCallKnownNoThrow(m, cur))) {
                        EhNumberHelpers.MarkLiveStates(m);
                    }
                }
            } else if (op == 0x579) {
                long h = m.u32(m.u32(cur.p + 0x3c) + 4);
                int isT4 = EhNumberHelpers.NumOpPushState(m, cur, 0);
                if (isT4 != 0) {
                    if (firstType4) {
                        m.w32(h + 0x30, m.u32(m.u32(h + 0x34) + 0x64));
                        firstType4 = false;
                    }
                    type4Bal++;
                }
                if (pass == 0) {
                    m.w32(h + 0x10, (m.u32(h + 0x10) & ~0x800L) | 0x400L);
                } else if ((m.u32(h + 0x10) & 0x400) != 0) {
                    CxxEhCanon.SduRemoveTuple(m, cur);
                }
            } else if (op == 0x57a || op == 0x57c) {
                Tu target = op == 0x57c ? m.tu(m.u32(m.u32(cur.p + 0x3c))) : cur;
                long d = m.u32(target.p + 0x3c);
                int res = (m.u32(d + 8) & 7) == 2
                    ? EhNumberHelpers.NumOpPopState(m, target, 0, pass)
                    : EhNumberHelpers.NumOpDtorAction(m, target, 0, pass);
                if (res != -1) {
                    if (pass == 0) {
                        anyDead |= (res & 1);
                        anyLive |= ((res & 2) >> 1);
                    }
                    if (m.i32(d) == 0) {
                        if (target.op == 0x57b) {
                            Tu en = target.next;
                            while (!en.no && !(en.op == 0x57c && m.u32(m.u32(en.p + 0x3c)) == target.p)) en = en.next;
                            if (!en.no) en.remove();
                        }
                        if (!target.dst.no) {
                            Tu use = target.user(out Tu uleaf);
                            if (!use.no && !uleaf.no) use.drop(uleaf);
                            target.dropDst(target.dst);
                        }
                        target.remove();
                    }
                }
            } else if (op == 0x581) {
                if (pass == 0) {
                    long h = m.u32(m.u32(cur.p + 0x3c) + 4);
                    long fl = m.u32(h + 0x10);
                    if ((fl & 0x800) == 0) anyDead = 1;
                    else { m.w32(h + 0x10, fl & ~0x400L); anyLive = 1; }
                }
            } else if (op == 0x5a3) {
                if (CxxEhCanon.IsSymNoThrow(m, m.u32(cur.p + 0x28))) noThrowDepth++;
            } else if (op == 0x5a4) {
                if (CxxEhCanon.IsSymNoThrow(m, m.u32(cur.p + 0x28))) noThrowDepth--;
            } else if (op != 0x57b) {
                if (pass == 0 && cur.instr && (m.u32(func + 0xe4) & 0x20) == 0) {
                    EhNumberHelpers.MarkLiveStates(m);
                }
            }
            cur = next;
        }
        if (pass == 0 && anyLive == 0) {
            m.w32(func + 0xe4, m.u32(func + 0xe4) & ~0x200000L);
        }
        return anyDead;
    }
}

/// <summary>EhStateNumbering 1010a020 (03.41 - 03.45)</summary>
public static class EhStateNumbering {
    public const long at = 0x1010a020;

    public static void run(Mem m) {
        long func = m.func;
        long t = m.tls;
        int type4Bal = 0, noThrowDepth = 0;
        bool has582 = false, addedCatchEdge = false;

        // EhInitEhCodegen (1009b2b0)
        EhNumberHelpers.ReinitEhInfo(m);
        if (m.T(0xdb34) != 0) CxxEhCanon.EhStatePush(m, m.T(0xdb34));

        if ((m.u32(func + 0xe4) & 0xa00000) == 0) return;

        for (Tu x = m.first; !x.no; x = x.next) {
            if (x.op == 0x590) m.w8(x.p + 0x24, 0);
        }
        m.w32(t + 0xdb24, 0);
        m.w32(t + 0xdb10, 0);

        Tu end = m.last;
        Tu cur = m.first.next;
        long curTry = 0;
        while (!cur.no && cur.p != end.p) {
            Tu next = cur.next;
            long ln = cur.line;
            m.line = ln;
            if (ln != 0) m.w32(t + 0xdcb0, ln + m.u32(func + 0x48));

            long op = cur.op;
            switch (op) {
                case 0x528:
                    type4Bal--;
                    break;
                case 0x545:
                    if ((m.u32(func + 0xe4) & 0x20) != 0) {
                        if (!EhNumberHelpers.IsCallKnownNoThrow(m, cur) && CxxEhCanon.QueryCallSideEffect(m, cur) != 0) {
                            if (m.T(0xdcf4) != 0 && m.glob(0x103e8444) == 0) {
                                long h = m.T(0xdb40);
                                while (h != 0 && m.u32(h + 0x34) == 0) h = m.u32(h + 8);
                                if (h == 0 && type4Bal != 0) h = m.T(0xdb34);
                                long node = m.alloc(8);
                                m.w32(node + 4, cur.p);
                                if (h == 0) { m.w32(node, m.T(0xdb10)); m.w32(t + 0xdb10, node); }
                                else { m.w32(node, m.u32(h + 0x38)); m.w32(h + 0x38, node); }
                            }
                            curTry = m.T(0xdb24);
                            if (cur.kind == 0xe && curTry != 0) {
                                if (!cur.dst.no && (cur.dst.kind is 1 or 2) && !cur.dst.sym.def.no) {
                                    CxxEhCanon.SduHoistTuple(m, cur);
                                }
                                long r = curTry;
                                while (r != 0 && noThrowDepth <= 0) {
                                    for (long c = m.u32(r + 0x20); c != 0; c = m.u32(c)) {
                                        if (m.u8(c + 9) == 0) {
                                            Tu clbl = m.tu(m.u32(m.u32(c + 0x10) + 0x37));
                                            CxxEhCanon.MakeBranchAfter(m, 0x54d, 0, clbl, m.tu(0), m.tu(0), cur);
                                            addedCatchEdge = true;
                                        }
                                    }
                                    r = m.u32(r + 4);
                                }
                            }
                        }
                    }
                    break;
                case 0x547: {
                    long lsym = m.u32(cur.src.p + 0x24);
                    Tu tgt = m.tu(m.u32(lsym + 0x37));
                    bool visited = m.u8(tgt.p + 0x24) != 0;
                    curTry = m.T(0xdb24);
                    bool go54e = false;
                    if (!visited) {
                        if ((m.u32(func + 0xe4) & 0x20) == 0 && curTry != 0 && m.u32(lsym + 0x3b) != m.u32(curTry + 0xc))
                            go54e = true;
                    } else if (curTry != 0) {
                        go54e = true;
                    }
                    if (go54e) EmitNonSync54e(m, func, cur);
                    break;
                }
                case 0x548:
                    if (m.T(0x123f4) == 0) {
                        Lines.skip(m, m.func);
                        long cr = Rgn.around(m, Rgn.of(cur), 8);
                        if (cr != 0) {
                            long tryR = m.u32(cr + 0x10);
                            long tryRec = m.u32(m.u32(m.u32(tryR + 8) + 0x3c) + 0x10);
                            long h = m.u32(tryRec + 8);
                            Tu tgt = m.tu(m.u32(m.u32(cur.src.p + 0x24) + 0x37));
                            EhNumberHelpers.EhgUpdateEhState(m, (int)m.i32(h + 0x18), -2, h, tgt);
                        }
                    }
                    break;
                case 0x54e:
                    EmitNonSync54e(m, func, cur);
                    break;
                case 0x579:
                    if (!cur.src.no) {
                        int isT4 = EhNumberHelpers.NumOpPushState(m, cur, 1);
                        if (isT4 != 0) type4Bal++;
                    }
                    break;
                case 0x57a:
                    EhNumberHelpers.NumOpPopState(m, cur, 1, 0);
                    break;
                case 0x57b: {
                    Tu prev = cur.prev;
                    EhNumberHelpers.NumOpDtorAction(m, cur, 1, 0);
                    next = prev.next;
                    break;
                }
                case 0x57c:
                    m.w32(t + 0xdb40, m.u32(m.u32(cur.p + 0x3c) + 4));
                    cur.remove();
                    break;
                case 0x57d: {
                    curTry = m.u32(m.u32(cur.p + 0x3c) + 0x10);
                    m.w32(curTry + 4, m.T(0xdb24));
                    m.w32(t + 0xdb24, curTry);
                    // NumOPEHTRY
                    long h = m.u32(curTry + 8);
                    CxxEhCanon.EhStatePush(m, h);
                    m.w32(curTry + 0x10, m.u32(h + 0x14));
                    EhNumberHelpers.EhgUpdateEhState(m, (int)m.i32(h + 0x14), (int)m.i32(h + 0x18), 0, cur);

                    if ((m.u32(func + 0xe4) & 0x20) == 0) {
                        for (long c = m.u32(curTry + 0x20); c != 0; c = m.u32(c)) {
                            Tu clbl = m.tu(m.u32(m.u32(c + 0x10) + 0x37));
                            CxxEhCanon.MakeBranchAfter(m, 0x54d, 0, clbl, m.tu(0), m.tu(0), cur);
                        }
                        if (m.u32(curTry + 0x40) != 0) {
                            Tu flbl = m.tu(m.u32(m.u32(m.u32(curTry + 0x40) + 4) + 0x37));
                            CxxEhCanon.MakeBranchAfter(m, 0x54d, 0, flbl, m.tu(0), m.tu(0), cur);
                            MarkTryDsts2000(cur, flbl);
                        }
                        long firstCatch = m.u32(curTry + 0x20);
                        if (firstCatch != 0) {
                            Tu clbl = m.tu(m.u32(m.u32(firstCatch + 0x10) + 0x37));
                            MarkTryDsts2000(cur, clbl);
                        }
                    }
                    break;
                }
                case 0x57e: {
                    long d = m.u32(cur.p + 0x3c);
                    long r = m.u32(d + 0x10);
                    long c = m.u32(d);
                    if ((m.u32(func + 0xe4) & 0x20) == 0 && c == m.u32(r + 0x20)) {
                        Tu prevI = CxxEhCanon.FindPrevInstr(cur);
                        for (long cc = m.u32(curTry + 0x20); cc != 0; cc = m.u32(cc)) {
                            Tu clbl = m.tu(m.u32(m.u32(cc + 0x10) + 0x37));
                            CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, clbl, m.tu(0), m.tu(0), prevI);
                        }
                    }
                    if (curTry == r) {
                        CxxEhCanon.EhTryPop(m);
                        curTry = m.T(0xdb24);
                    }
                    // NumOPCATCH
                    if (c == m.u32(r + 0x20)) {
                        CxxEhCanon.EhStatePop(m);
                        m.w32(r + 0x14, m.T(0xdb2c) - 1);
                        long nh = CxxEhCanon.NewEhInfo(m, 6, 0, 0);
                        CxxEhCanon.EhStatePush(m, nh);
                    }
                    m.w32(d + 4, m.T(0xdb40));
                    long catchObjFe = m.u32(c + 0x14);
                    if (catchObjFe != 0) {
                        var obj = new Interference(m).variable(catchObjFe);
                        if (!obj.@base.part.no) m.exposed(obj); else obj.b9 |= 2;
                        obj.ba |= 4;
                    }
                    if (m.u32(c + 0x24) != 0) EhNumberHelpers.EhGenFunclet(m, cur);
                    break;
                }
                case 0x57f: {
                    long d = m.u32(cur.p + 0x3c);
                    long r = m.u32(d + 0x10);
                    long h = m.u32(r + 8);
                    CxxEhCanon.EhStatePop(m);
                    if ((m.u8(func + 0xe8) & 2) == 0) {
                        m.w32(r + 0x18, m.T(0xdb2c) - 1);
                        Tu ni = CxxEhCanon.FindNextInstr(cur);
                        if (!ni.no) {
                            m.line = ni.line;
                            if (ni.line != 0) m.w32(t + 0xdcb0, ni.line + m.u32(func + 0x48));
                        }
                        EhNumberHelpers.EhgUpdateEhState(m, (int)m.i32(h + 0x18), -2, 0, cur);
                    } else {
                        m.w32(r + 0x18, m.T(0xdb2c) - (m.u32(r + 0x40) != 0 ? 1 : 0) - 1);
                    }
                    break;
                }
                case 0x581: {
                    long d = m.u32(cur.p + 0x3c);
                    if (m.u32(d) != 0) m.w32(t + 0xdb40, m.u32(d + 0x10));
                    break;
                }
                case 0x582:
                    has582 = true;
                    break;
                case 0x586:
                case 0x58b: {
                    long d = m.u32(cur.p + 0x3c);
                    long r = m.u32(d + 0x10);
                    CxxEhCanon.EhTryPop(m);
                    curTry = m.T(0xdb24);
                    CxxEhCanon.EhStatePop(m);
                    m.w32(r + 0x14, m.T(0xdb2c) - 1);
                    long nh = CxxEhCanon.NewEhInfo(m, 6, 0, 0);
                    CxxEhCanon.EhStatePush(m, nh);
                    m.w32(d + 4, m.T(0xdb40));
                    break;
                }
                case 0x590:
                    m.w8(cur.p + 0x24, 1);
                    m.w32(m.u32(cur.p + 0x2c) + 0x3b, m.T(0xdb40) == 0 ? 0xffffffffL : m.u32(m.T(0xdb40) + 0x14));
                    break;
                case 0x592:
                    if (m.T(0xdb34) != 0 && (m.u32(func + 0xe8) & 0x200000) != 0) {
                        long h4 = m.T(0xdb34);
                        EhNumberHelpers.EhgUpdateEhState(m, (int)m.i32(h4 + 0x14), (int)m.i32(h4 + 0x18), h4, cur);
                    }
                    break;
                case 0x5a3:
                    if (CxxEhCanon.IsSymNoThrow(m, m.u32(cur.p + 0x28))) noThrowDepth++;
                    break;
                case 0x5a4:
                    if (CxxEhCanon.IsSymNoThrow(m, m.u32(cur.p + 0x28))) noThrowDepth--;
                    break;
            }
            cur = next;
        }

        if (has582) {
            Tu x = m.first.next;
            while (!x.no && x.p != end.p) {
                Tu nx = x.next;
                if (x.op == 0x582) {
                    long newId = m.i32(m.u32(x.src.p + 0x24) + 0x3b);
                    long oldH = m.u32(m.u32(x.p + 0x3c) + 4);
                    long oldId = oldH != 0 ? m.i32(oldH + 0x14) : -1;
                    EhNumberHelpers.EhgUpdateEhState(m, (int)newId, (int)oldId, 0, x);
                    x.remove();
                }
                x = nx;
            }
        }

        for (long h = m.T(0xdb3c); h != 0; h = m.u32(h + 4)) {
            long hk = m.u8(h + 0x10);
            if (hk != 6 && hk != 7 && m.u32(h + 0x34) != 0) {
                long fn = m.u32(h + 0x34);
                m.w32(fn + 0xe4, m.u32(fn + 0xe4) & ~0x100000L);
            }
        }

        if (addedCatchEdge) {
            for (Tu x = m.first; !x.no; x = x.next) {
                if (x.instr && (x.dst.no || x.dst.kind is not (1 or 2) || x.dst.sym.def.no)) {
                    Tu target = x;
                    if (x.op == 0x528) {
                        if (x.src.no || x.src.kind is not (1 or 2) || x.src.sym.def.no) continue;
                        target = x.src.sym.def;
                    } else if (x.op == 0x546) {
                        Tu cond = x.src.no ? m.tu(0) : x.src.next;
                        if (cond.no || cond.kind is not (1 or 2) || cond.sym.def.no) continue;
                        target = cond.sym.def;
                    }
                    SduMoveExpr(target);
                }
            }
        }
    }

    static void EmitNonSync54e(Mem m, long func, Tu cur) {
        if ((m.u32(func + 0xe4) & 0x20) != 0) return;
        long r = m.T(0xdb24);
        if (r != 0) {
            for (long c = m.u32(r + 0x20); c != 0; c = m.u32(c)) {
                Tu clbl = m.tu(m.u32(m.u32(c + 0x10) + 0x37));
                CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, clbl, m.tu(0), m.tu(0), cur);
            }
            if (m.u32(r + 0x40) != 0) {
                Tu flbl = m.tu(m.u32(m.u32(m.u32(r + 0x40) + 4) + 0x37));
                CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, flbl, m.tu(0), m.tu(0), cur);
            }
        }
    }

    static void MarkTryDsts2000(Tu start, Tu endLbl) {
        Tu stop = endLbl.next;
        for (Tu x = start; !x.no && x.p != stop.p; x = x.next) {
            if (!x.instr) continue;
            for (Tu d = x.dst; !d.no; d = d.next) {
                if (d.kind is not (1 or 2) || d.sym.cls != 3) d.fl |= 0x2000;
            }
        }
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

/// <summary>RgnCleanupInitialEh 101051e0 (03.48 - 03.52)</summary>
public static class RgnCleanupInitialEh {
    public const long at = 0x101051e0;

    public static void run(Mem m) {
        long func = m.func;
        if (m.T(0x123f4) != 0) return;

        m.w32(func + 0xa4, 0);
        m.w32(func + 0xb8, 0);
        RgnPropagateRegionInfo(m, func);

        for (long node = m.u32(func + 0x30); node != 0; node = m.u32(node + 4)) {
            long r = m.u32(node);
            long k = m.u32(r + 4);
            if (k == 3) RgnTranslateTry(m, r);
            else if (k == 4) {
                // RgnTranslateExcept (101b4210)
                long ti = m.u32(r + 0x20);
                long parent = m.u32(r + 0x10);
                m.w32(r + 0x24, parent);
                long b0 = (m.u8(ti + 0x50) >> 1) & 1;
                m.w32(r + 0x30, (m.u32(r + 0x30) & ~1L) | b0);
                if (m.u32(r + 0x28) == 0) {
                    long flt = 0;
                    for (long ch = m.u32(parent + 0xc); ch != 0; ch = m.u32(ch + 4)) {
                        long cr = m.u32(ch);
                        if (m.u32(cr + 4) == 6) { flt = cr; break; }
                    }
                    if (flt != 0) {
                        m.w32(r + 0x28, flt);
                        m.w32(flt + 0x28, r);
                        m.w32(parent + 0x28, r);
                        m.w32(parent + 0x2c, flt);
                    }
                }
            }
            else if (k == 5) {
                // RgnTranslateFinally (101e45e0)
                long ti = m.u32(r + 0x20);
                long parent = m.u32(r + 0x10);
                m.w32(r + 0x24, parent);
                m.w32(parent + 0x28, r);
                if (ti != 0) {
                    long b0 = (m.u8(ti + 0x50) >> 3) & 1;
                    long b1 = (m.u32(ti + 0x48) & 1) << 1;
                    m.w32(r + 0x30, (m.u32(r + 0x30) & ~3L) | b0 | b1);
                }
            }
            else if (k == 6) {
                // RgnTranslateFilter (101b4260)
                long ti = m.u32(r + 0x20);
                long parent = m.u32(r + 0x10);
                m.w32(r + 0x24, parent);
                long b1 = ((m.u8(ti + 0x50) >> 4) & 1) << 1;
                long b0 = m.u8(ti + 0x50) & 1;
                m.w32(r + 0x2c, (m.u32(r + 0x2c) & ~3L) | b1 | b0);
                if (m.u32(r + 0x28) == 0) {
                    long exc = 0;
                    for (long ch = m.u32(parent + 0xc); ch != 0; ch = m.u32(ch + 4)) {
                        long cr = m.u32(ch);
                        if (m.u32(cr + 4) == 4) { exc = cr; break; }
                    }
                    if (exc != 0) {
                        m.w32(r + 0x28, exc);
                        m.w32(exc + 0x28, r);
                        m.w32(parent + 0x28, exc);
                        m.w32(parent + 0x2c, r);
                    }
                }
            }
            else if (k == 7) m.w32(r, 0xffffffffL);
            else if (k == 8) RgnTranslateCatch(m, r);
        }

        if ((m.u32(func + 0xe4) & 0x4000000) != 0) {
            SehCanon.allocateSymbols(m, func);
        }

        if ((m.u32(func + 0xe4) & 0x4000000) != 0 && m.T(0xdcf4) != 0 && m.glob(0x103e8444) == 0) {
            for (Tu x = m.first.next; !x.no && x.p != m.last.p; x = x.next) {
                if (x.op == 0x54a) CxxEhCanon.MakeExcept(m, 0x576).after(m.tu(m.u32(m.u32(x.src.p + 0x24) + 0x37)));
            }
        } else if ((m.u32(func + 0xe4) & 0xa00000) != 0 && m.T(0xdcf4) != 0 && m.glob(0x103e8444) == 0) {
            // RgnCxxEhOptConstraints (10188610)
            Tu end0 = m.last;
            for (Tu x = m.first.next; !x.no && x.p != end0.p; x = x.next) {
                if (x.op == 0x548) {
                    Tu tgt = m.tu(m.u32(m.u32(x.src.p + 0x24) + 0x37));
                    Tu ex = CxxEhCanon.MakeExcept(m, 0x576);
                    ex.after(tgt);
                }
            }
        }

        long rgnSlot = m.u32(func + 0x30);
        if (rgnSlot != 0) m.w32(rgnSlot, m.u32(func + 0x2c));

        Tu end = m.last;
        Tu cur = m.first.next;
        while (!cur.no && cur.p != end.p) {
            Tu next = cur.next;
            if (((1 << (int)(cur.kind & 0x1f)) & 0xa0000) != 0) {
                RgnCleanupTransfer(m, func, cur);
            } else {
                switch (cur.op) {
                    case 0x56d: case 0x56f: case 0x571: case 0x573: case 0x57d: case 0x57e:
                        if (rgnSlot != 0 && m.u32(rgnSlot + 4) != 0) {
                            rgnSlot = m.u32(rgnSlot + 4);
                            m.w32(rgnSlot, Rgn.of(cur));
                        }
                        break;
                    case 0x56e: case 0x570: case 0x572: case 0x575:
                        RgnCleanupTransfer(m, func, cur);
                        cur.remove();
                        break;
                    case 0x57f:
                        cur.remove();
                        break;
                    case 0x579: {
                        long h = m.u32(m.u32(cur.p + 0x3c) + 4);
                        long fn = h != 0 ? m.u32(h + 0x34) : 0;
                        if (fn != 0) {
                            long fr = m.u32(fn + 0x2c);
                            if (fr != 0 && m.i32(fr) == -1) {
                                if (rgnSlot != 0 && m.u32(rgnSlot + 4) != 0) {
                                    rgnSlot = m.u32(rgnSlot + 4);
                                    m.w32(rgnSlot, fr);
                                }
                                m.w32(fr, 0);
                            }
                        }
                        break;
                    }
                    case 0x553:
                        if (cur.kind == 0x12 && m.u16(cur.p + 0x48) is 0xd7 or 0xd9 or 0xda) {
                            SehCanon.genSehIntrin(m, cur);
                            cur.remove();
                        }
                        break;
                    case 0x581:
                        RgnCleanupNewStates(m, func, cur);
                        break;
                }
            }
            cur = next;
        }
    }

    static void RgnPropagateRegionInfo(Mem m, long func) {
        long running = m.u32(func + 0x2c);
        if (running == 0) return;
        Tu end = m.last;
        Tu prev = m.tu(0);
        for (Tu cur = m.first.next; !cur.no && cur.p != end.p; cur = cur.next) {
            if (!cur.instr && cur.kind != 0x1a) continue;
            long r = Rgn.of(cur);
            if (r == 0) {
                if (!prev.no && prev.kind != 0x1a && !FlowGraph.on(prev)) {
                    bool found = false;
                    for (Tu s = cur.next; !s.no; s = s.next) {
                        if (!s.instr && s.kind != 0x1a) continue;
                        if (Rgn.of(s) != 0) { running = Rgn.of(s); found = true; break; }
                        if (s.instr && !FlowGraph.on(s)) break;
                    }
                    if (!found) running = Rgn.find(cur);
                }
                Rgn.set(cur, running);
                prev = cur;
            } else {
                running = r;
                prev = cur;
                long op = cur.op;
                if (op is 0x548 or 0x549 or 0x54a or 0x57f or 0x56e) {
                    running = Rgn.outside(m, running);
                }
            }
        }
    }

    static void RgnTranslateTry(Mem m, long r) {
        if (m.u32(r + 0x24) != 2) return;
        long tryRec = m.u32(m.u32(m.u32(r + 8) + 0x3c) + 0x10);
        m.w32(r + 0x44, m.u32(r + 0x44) & ~4L);
        int cnt = 0;
        for (long c = m.u32(tryRec + 0x20); c != 0; c = m.u32(c)) cnt++;
        long arr = m.alloc(Math.Max(cnt * 4, 4));
        m.w32(r + 0x2c, arr);
        m.w32(r + 0x28, cnt);
        m.w32(r + 0x38, m.u32(tryRec + 0x10));
        m.w32(r + 0x3c, m.u32(tryRec + 0x14));
        m.w32(r + 0x40, m.u32(tryRec + 0x18));
        int idx = 0;
        for (long c = m.u32(tryRec + 0x20); c != 0; c = m.u32(c)) {
            Tu ni = CxxEhCanon.FindNextInstr(m.tu(m.u32(m.u32(c + 0x10) + 0x37)));
            if (!ni.no && ni.op == 0x581) ni = ni.next;
            long cr = Rgn.find(ni);
            m.w32(arr + idx * 4, cr);
            m.w32(cr + 0x24, idx);
            idx++;
        }
    }

    static void RgnTranslateCatch(Mem m, long r) {
        long tu = m.u32(r + 8);
        long c = m.u32(m.u32(tu + 0x3c));
        m.w32(r + 0x20, m.u32(r + 0x10));
        m.w32(r + 0x28, m.u32(c + 0xc));
        m.w32(r + 0x2c, m.u32(c + 0x14));
        m.w32(r + 0x30, m.u32(c + 4));
    }

    static void RgnCleanupTransfer(Mem m, long func, Tu br) {
        long op = br.op;
        if (op is >= 0x548 and <= 0x54f or 0x551) return;
        if (op == 0x550) return; // switch outside C++ EH probes
        if (br.kind == 0x14) {
            Tu a = br, b = br.next;
            while (!b.no && ((b.kind != 0x1a && !b.instr) || b.op == 0x54d)) {
                if (b.op == 0x54d) a = b;
                b = b.next;
            }
            if (!b.no && b.kind == 0x1a) {
                Tu lv = CxxEhCanon.MakeBranchAfter(m, 0x54f, 0, b, m.tu(0), m.tu(0), a);
                Rgn.set(lv, Rgn.of(a));
            }
            return;
        }
        long r = Rgn.of(br);
        if (r == 0 || r == m.u32(func + 0x2c)) return;

        if (!br.src.no && br.src.kind == 4) {
            Tu tgt = m.tu(m.u32(m.u32(br.src.p + 0x24) + 0x37));
            Tu ni = CxxEhCanon.FindNextInstr(tgt);
            if (!ni.no && ni.op == 0x57f) ni = CxxEhCanon.FindNextInstr(ni);
            if (!ni.no && Rgn.within(m, Rgn.of(ni), r)) return;
        }

        bool isUncond = br.kind == 0x11 && (br.cc & 0x1f) == 0;
        if (isUncond) {
            if (Rgn.kind(m, r) == 8) {
                br.op = 0x548;
            } else {
                RgnAddErrorTargets(m, br);
                br.op = 0x54f;
            }
            m.w8(br.p + 0xd, m.u8(br.p + 0xd) | 8);
        } else {
            Tu lbl = CxxEhCanon.MakeLabel(m, CxxEhCanon.NewLabelSym(m));
            lbl.after(br);
            Tu oldTgt = m.tu(m.u32(m.u32(br.src.p + 0x24) + 0x37));
            Tu lv = CxxEhCanon.MakeBranchAfter(m, 0x54f, 0, oldTgt, m.tu(0), m.tu(0), br);
            Rgn.set(lv, r);
            RgnAddErrorTargets(m, lv);
            // Invert condition on br and redirect to lbl
            long cc = br.cc & 0x1f;
            br.cc = (br.cc & ~0x1fL) | InvertCC(cc);
            br.lead(lbl);
        }
    }

    static long InvertCC(long cc) => cc switch {
        1 => 2, 2 => 1,
        3 => 6, 6 => 3,
        4 => 5, 5 => 4,
        7 => 10, 10 => 7,
        8 => 9, 9 => 8,
        _ => cc ^ 1
    };

    static void RgnAddErrorTargets(Mem m, Tu br) {
        long tryR = Rgn.around(m, Rgn.of(br), 3);
        if (tryR == 0) return;
        long kind = m.u32(tryR + 0x24);
        if (kind == 0) {
            long fin = m.u32(tryR + 0x28);
            if (fin != 0) {
                var target = Rgn.back(m.tu(m.u32(fin + 8)));
                var branch = CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, target, m.tu(0), m.tu(0), br);
                Rgn.set(branch, Rgn.of(br));
            }
        }
        if (kind == 2) {
            long cnt = m.i32(tryR + 0x28);
            long arr = m.u32(tryR + 0x2c);
            for (int i = 0; i < cnt; i++) {
                long cr = m.u32(arr + i * 4);
                if ((m.u8(m.u32(m.u32(cr + 8) + 0x3c) + 0x18) & 2) == 0) {
                    Tu tgt = Rgn.back(m.tu(m.u32(cr + 8)));
                    Tu oe = CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, tgt, m.tu(0), m.tu(0), br);
                    Rgn.set(oe, Rgn.of(br));
                }
            }
        }
    }

    static void RgnCleanupNewStates(Mem m, long func, Tu st) {
        long origR = Rgn.of(st);
        int newId = (int)m.i32(m.u32(st.p + 0x3c) + 8);
        long r = Rgn.find(st);
        long root = m.u32(func + 0x2c);
        if (r == 0 || r == root) return;
        long tryRec = m.u32(m.u32(m.u32(r + 8) + 0x3c) + 0x10);
        int lo = (int)m.i32(tryRec + 0x10), hi = (int)m.i32(tryRec + 0x18);
        if (newId >= lo && newId <= hi) return;

        while (r != 0 && r != root) {
            r = Rgn.outside(m, r);
            if (r == 0 || r == root) break;
            tryRec = m.u32(m.u32(m.u32(r + 8) + 0x3c) + 0x10);
            lo = (int)m.i32(tryRec + 0x10);
            hi = (int)m.i32(tryRec + 0x18);
            if (newId >= lo && newId <= hi) break;
        }
        Tu lbl = CxxEhCanon.MakeLabel(m, CxxEhCanon.NewLabelSym(m));
        Tu lv = CxxEhCanon.MakeBranchBefore(m, 0x54f, 0, lbl, m.tu(0), m.tu(0), st);
        Rgn.set(lv, Rgn.find(st));
        lbl.before(st);
    }
}

/// <summary>Shared helpers for EhSynchronousCleanup and EhStateNumbering (03.32 - 03.43)</summary>
static class EhNumberHelpers {
    internal static void ReinitEhInfo(Mem m) {
        long t = m.tls;
        m.w32(t + 0xdb2c, 0);
        m.w32(t + 0xdb40, 0);
        for (int i = 0; i < 32; i++) m.w32(t + 0xdb50 + i * 4, 0);
    }

    internal static bool IsCallKnownNoThrow(Mem m, Tu call) {
        Tu s0 = call.src;
        if (s0.no) return false;
        long feSym = 0;
        if (s0.kind == 4) {
            feSym = m.u32(s0.p + 0x24);
        } else if (((1 << (int)(s0.kind & 0x1f)) & 0x1e) != 0) {
            long b = m.u32(m.u32(s0.p + 0x24) + 0xc);
            long f = b != 0 ? m.u32(b + 4) : 0;
            if (f != 0 && (m.u32(f + 0x3b) & 0x400) != 0) feSym = f;
        }
        return CxxEhCanon.IsSymNoThrow(m, feSym);
    }

    internal static void MarkLiveStates(Mem m) {
        long t = m.tls;
        for (long h = m.T(0xdb40); h != 0 && (m.u32(h + 0x10) & 0x800) == 0; h = m.u32(h + 8)) {
            m.w32(h + 0x10, m.u32(h + 0x10) | 0x800);
        }
        long h4 = m.T(0xdb34);
        if (h4 != 0) m.w32(h4 + 0x10, m.u32(h4 + 0x10) | 0x800);
    }

    internal static Tu EhgUpdateEhState(Mem m, int newId, int oldId, long h, Tu anchor) {
        Tu st = CxxEhCanon.MakeExcept(m, 0x581);
        st.append(m.num(CxxEhCanon.TypeU4(m), newId));
        st.after(anchor);
        long d = m.alloc(0x1c);
        m.w32(st.p + 0x3c, d);
        m.w32(d + 4, h);
        m.w32(d + 8, newId);
        m.w32(d + 0xc, oldId);
        return st;
    }

    internal static bool EhGenFunclet(Mem m, Tu tu) {
        long savedDd44 = m.T(0xdd44);
        long savedArg0 = m.arg[0];
        long savedFunc = m.func;
        m.arg[0] = tu.p;
        EhMdGenFunclet.run(m);
        long ans = m.answer;
        m.func = savedFunc;
        m.arg[0] = savedArg0;
        m.w32(m.tls + 0xdd44, savedDd44);
        return ans != 0;
    }

    internal static int NumOpPushState(Mem m, Tu push, int mode) {
        long d = m.u32(push.p + 0x3c);
        long h = m.u32(d + 4);
        bool isT4 = m.u8(h + 0x10) == 4;
        if (!isT4) CxxEhCanon.EhStatePush(m, h);
        if (mode == 0) {
            if (isT4) return 1;
            m.w32(h + 0x30, m.u32(h + 0x2c));
            return 0;
        }
        if (!isT4 || m.T(0xdb40) == h) {
            EhgUpdateEhState(m, (int)m.i32(h + 0x14), (int)m.i32(h + 0x18), h, push);
        }
        Tu src = push.src;
        if (push.dst.no) {
            if (!src.no && (src.kind is 1 or 2) && !src.sym.def.no) {
                CxxEhCanon.SduRemoveNoEffectDef(m, src);
            }
        } else {
            if (!src.no && (src.kind is 1 or 2) && !src.sym.def.no) {
                CxxEhCanon.SduHoistTuple(m, src.sym.def);
            }
            long cls = (push.type >> 12) & 0x1f;
            Tu dst = push.dst;
            Tu mov = (cls is 6 or 7)
                ? CxxEhCanon.MakeBinaryAfter(m, 0x525, push.type, m.use(dst), m.use(push.src), m.num(CxxEhCanon.TypeU4(m), push.type & 0xfff), push)
                : CxxEhCanon.MakeUnaryAfter(m, 0x510, push.type, m.use(dst), m.use(push.src), push);
            if ((dst.kind is 1 or 2) && !dst.sym.def.no) {
                dst.sym.def = mov;
            }
            push.dropDst(dst);
        }
        long fn = m.u32(h + 0x34);
        if (fn == 0 || !EhGenFunclet(m, push)) {
            if (fn != 0) {
                m.w32(fn + 0x64, m.u32(fn + 0x64) - 1);
                m.w32(d + 4, 0);
            }
            push.remove();
        } else {
            if (!push.src.no) push.drop(push.src);
            push.type = CxxEhCanon.TypeU4(m);
        }
        return isT4 ? 1 : 0;
    }

    internal static int NumOpPopState(Mem m, Tu pop, int mode, int pass) {
        long d = m.u32(pop.p + 0x3c);
        if ((m.u32(d + 8) & 7) == 2) return PopMbArgs(m, pop, mode, pass);
        pop.op = 0x4f6;
        if (!pop.dst.no) {
            Tu use = pop.user(out Tu uleaf);
            if (!use.no && !uleaf.no) use.drop(uleaf);
            pop.dropDst(pop.dst);
        }
        long list = AnalyzeDtorList(m, m.u32(d + 4), (int)m.i32(d));
        if (list != 0) {
            int oldId = (int)m.i32(m.T(0xdb40) + 0x14);
            long lastH = 0;
            for (long n = list; n != 0; n = m.u32(n)) lastH = CxxEhCanon.EhStatePop(m);
            if ((m.u8(d + 8) & 0x80) == 0 && lastH != 0) {
                EhgUpdateEhState(m, (int)m.i32(lastH + 0x18), oldId, lastH, pop);
            }
        }
        pop.remove();
        return -1;
    }

    static int PopMbArgs(Mem m, Tu pop, int mode, int pass) {
        long t = m.tls;
        long d = m.u32(pop.p + 0x3c);
        int cnt = (int)m.i32(d);
        int oldId = (int)m.i32(m.T(0xdb40) + 0x14);
        int anyLive = 0, anyDead = 0;
        long saved3 = 0, lastH = 0;
        do {
            long h = CxxEhCanon.EhStatePop(m);
            while (h != 0 && m.u8(h + 0x10) == 3) {
                saved3 = CxxEhCanon.EhListAdd(m, saved3, h);
                h = CxxEhCanon.EhStatePop(m);
            }
            lastH = h;
            if (mode == 0) {
                if (pass == 0) {
                    if (EhSyncCheckDead(m, pop, h) == 0) anyLive = 1;
                    else anyDead = 1;
                } else {
                    EhSyncCleanDtor(m, pop, h, m.u32(d + 4));
                }
            }
            cnt--;
        } while (cnt > 0);

        if (mode == 0) {
            if (saved3 != 0) {
                for (long n = m.u32(saved3 + 8); n != 0; n = m.u32(n + 4)) {
                    CxxEhCanon.EhStatePush(m, m.u32(n + 0xc));
                }
            }
        } else {
            int newId = (int)m.i32(lastH + 0x18);
            Tu upd = EhgUpdateEhState(m, newId, oldId, lastH, pop);
            if (pop.dst.no) pop.remove();
            else {
                m.w32(d + 4, m.u32(m.u32(upd.p + 0x3c) + 4));
                m.w32(d + 8, m.u32(m.u32(upd.p + 0x3c) + 8));
                if (!upd.src.no) {
                    Tu s = upd.src;
                    upd.drop(s);
                    pop.append(s);
                }
                upd.remove();
            }
        }
        return (anyLive * 2) | anyDead;
    }

    internal static int NumOpDtorAction(Mem m, Tu act, int mode, int pass) {
        long t = m.tls;
        long d = m.u32(act.p + 0x3c);
        long flags = m.u32(d + 8);
        long markerPtr = m.u32(d + 0x10);
        long list = AnalyzeDtorList(m, m.u32(d + 4), (int)m.i32(d));
        Tu end57c = m.tu(0);
        if (mode == 0) {
            m.w32(d + 4, list);
        } else {
            for (Tu x = act; !x.no; x = x.next) {
                if (x.op == 0x57c && m.u32(m.u32(x.p + 0x3c)) == act.p) { end57c = x; break; }
            }
            act.remove();
        }
        if (list == 0) {
            if (mode == 0) return -1;
            if (!end57c.no) m.w32(m.u32(end57c.p + 0x3c) + 4, m.T(0xdb40));
            return -1;
        }

        int anyLive = 0, anyDead = 0;
        bool fromTop = true;
        long h = 0;
        long node = list;
        while (node != 0) {
            while (true) {
                h = fromTop ? m.T(0xdb40) : m.u32(h + 8);
                if (h == 0) break;
                if (m.u8(h + 0x10) != 6) break;
                fromTop = false;
            }
            if (h == 0) break;
            long realH = m.u32(h + 0xc) != 0 ? m.u32(h + 0xc) : h;
            if (m.u32(node + 0xc) != realH) {
                if ((flags & 7) != m.u8(h + 0x10)) {
                    // Different type mismatch: park top
                    long parked = CxxEhCanon.EhStatePop(m);
                    int parkedId = (int)m.i32(parked + 0x14);
                    while (node != 0) {
                        long popped = CxxEhCanon.EhStatePop(m);
                        if (mode == 0) {
                            m.w32(popped + 0x30, m.i32(popped + 0x30) - 1);
                            if (pass == 0) {
                                if (EhSyncCheckDead(m, act, popped) == 0) anyLive = 1;
                                else anyDead = 1;
                            } else {
                                EhSyncCleanDtor(m, act, popped, node);
                            }
                        } else {
                            m.w32(popped + 0x2c, m.i32(popped + 0x2c) - 1);
                        }
                        node = m.u32(node);
                    }
                    if (mode == 0) {
                        CxxEhCanon.EhStatePush(m, parked);
                        return (anyLive * 2) | anyDead;
                    }
                    // Mode 1: copy parked state, push, update
                    long cp = CopyEhInfo(m, parked);
                    Tu p579 = CxxEhCanon.MakeExcept(m, 0x579);
                    long pd = m.alloc(0x1c);
                    m.w32(p579.p + 0x3c, pd);
                    m.w32(pd + 4, cp);
                    Tu m581 = m.tu(m.u32(markerPtr + 4));
                    p579.after(m581.prev);
                    CxxEhCanon.EhStatePush(m, cp);
                    long topH = m.T(0xdb40);
                    Tu prevM = m581.prev;
                    m581.remove();
                    Tu upd = EhgUpdateEhState(m, (int)m.i32(topH + 0x14), parkedId, topH, prevM);
                    m.w32(m.u32(upd.p + 0x3c), 1);
                    m.w32(m.u32(upd.p + 0x3c) + 0x10, topH);
                    if (!end57c.no) m.w32(m.u32(end57c.p + 0x3c) + 4, m.T(0xdb40));
                    return -1;
                }
                fromTop = false;
                continue;
            }

            int rem = (int)m.i32(h + (mode == 0 ? 0x30 : 0x2c)) - 1;
            if (rem == 0) {
                if (!fromTop) {
                    long popped;
                    do { popped = CxxEhCanon.EhStatePop(m); } while (popped != h && popped != 0);
                    fromTop = true;
                } else {
                    m.w32(t + 0xdb40, m.u32(m.T(0xdb40) + 8));
                }
            } else {
                fromTop = false;
            }

            if (mode == 0) {
                m.w32(h + 0x30, rem);
                if (pass == 0) {
                    if (EhSyncCheckDead(m, act, h) == 0) anyLive = 1;
                    else anyDead = 1;
                } else {
                    EhSyncCleanDtor(m, act, h, node);
                }
            } else {
                m.w32(h + 0x2c, rem);
                Tu m581 = m.tu(m.u32(markerPtr + 4));
                Tu prevM = m581.prev;
                m581.remove();
                markerPtr = m.u32(markerPtr);
                Tu upd = EhgUpdateEhState(m, (int)m.i32(h + 0x18), (int)m.i32(h + 0x14), h, prevM);
                m.w32(m.u32(upd.p + 0x3c), 1);
                m.w32(m.u32(upd.p + 0x3c) + 0x10, m.u32(h + 8));
            }
            node = m.u32(node);
        }

        if (mode == 0) return (anyLive * 2) | anyDead;
        if (!end57c.no) m.w32(m.u32(end57c.p + 0x3c) + 4, m.T(0xdb40));
        return -1;
    }

    static long CopyEhInfo(Mem m, long src) {
        long t = m.tls;
        long h = m.alloc(0x44);
        for (int i = 0; i < 0x44; i += 4) m.w32(h + i, m.u32(src + i));
        m.w32(h + 4, m.T(0xdb3c));
        m.w32(t + 0xdb3c, h);
        m.w32(h + 0xc, m.u32(src + 0xc) != 0 ? m.u32(src + 0xc) : src);
        return h;
    }

    static int EhSyncCheckDead(Mem m, Tu tu, long h) {
        if (tu.op == 0x57a && m.i32(h + 0x2c) < 2 && (m.u32(h + 0x10) & 0x800) != 0) {
            m.w32(h + 0x10, m.u32(h + 0x10) & ~0x400L);
        }
        return (int)((m.u32(h + 0x10) >> 10) & 1);
    }

    static void EhSyncCleanDtor(Mem m, Tu tu, long h, long listNode) {
        long realH = m.u32(h + 0xc) != 0 ? m.u32(h + 0xc) : h;
        if ((m.u32(realH + 0x10) & 0x400) == 0) return;
        long d = m.u32(tu.p + 0x3c);
        if (tu.op == 0x57b) {
            long prev = 0, cur = m.u32(d + 0x10);
            while (cur != 0 && m.u32(m.u32(m.u32(cur + 4) + 0x3c) + 4) != realH) {
                prev = cur;
                cur = m.u32(cur);
            }
            if (cur != 0) {
                m.tu(m.u32(cur + 4)).remove();
                if (prev == 0) m.w32(d + 0x10, m.u32(cur));
                else m.w32(prev, m.u32(cur));
                long head = m.u32(d + 0x10);
                if (head != 0) {
                    tu.prev.next = tu.next;
                    if (!tu.next.no) tu.next.prev = tu.prev;
                    tu.before(m.tu(m.u32(head + 4)));
                }
            }
        }
        m.w32(d, m.i32(d) - 1);
        if (listNode != 0) {
            long p = m.u32(listNode + 4), n = m.u32(listNode);
            if (p == 0) {
                m.w32(d + 4, n);
                if (n != 0) {
                    m.w32(n + 4, 0);
                    m.w32(n + 8, m.u32(listNode + 8));
                }
            } else {
                m.w32(p, n);
                if (n != 0) m.w32(n + 4, p);
                else m.w32(m.u32(d + 4) + 8, p);
            }
        }
    }

    static long AnalyzeDtorList(Mem m, long head, int count) {
        if (head == 0) return 0;
        // Filter out states not on active stack
        var active = new HashSet<long>();
        for (long h = m.T(0xdb40); h != 0; h = m.u32(h + 8)) {
            active.Add(m.u32(h + 0xc) != 0 ? m.u32(h + 0xc) : h);
        }
        var kept = new List<long>();
        for (long n = head; n != 0; n = m.u32(n)) {
            if (active.Contains(m.u32(n + 0xc))) kept.Add(n);
        }
        if (kept.Count == 0) return 0;
        // Reorder to match top-down order on active stack
        long outHead = 0, outTail = 0;
        for (long h = m.T(0xdb40); h != 0 && kept.Count > 0; h = m.u32(h + 8)) {
            long rh = m.u32(h + 0xc) != 0 ? m.u32(h + 0xc) : h;
            int idx = kept.FindIndex(n => m.u32(n + 0xc) == rh);
            if (idx >= 0) {
                long n = kept[idx];
                kept.RemoveAt(idx);
                m.w32(n, 0);
                m.w32(n + 4, outTail);
                if (outHead == 0) outHead = n;
                else m.w32(outTail, n);
                outTail = n;
                m.w32(outHead + 8, outTail);
            }
        }
        return outHead;
    }
}
