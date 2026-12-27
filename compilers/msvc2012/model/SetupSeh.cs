using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>
/// Chapter 03 SEH canonicalization &amp; optimization constraints:
///   canon_SEH (101a1340): preprocess_SEH (101a1db0) + process_SEH (101a13a0)
///   postprocess_SEH (101a1f40)
///   SehAddOptConstraints (101a1890)
///   RgnTranslateExcept (101b4210), RgnTranslateFinally (101e45e0), RgnTranslateFilter (101b4260)
///   RgnAllocateSEHSymbols (101b3420), RgnMdGenSehIntrin (101b3c50)
/// </summary>
public static class SehCanon {
    static long CurrentTry(Mem m) {
        long top = m.T(0xdbec);
        return top != 0 ? m.u32(top) : 0;
    }

    static void ExceptPush(Mem m, long ti) {
        long t = m.tls;
        long node = m.T(0xdbf0);
        if (node != 0) {
            m.w32(t + 0xdbf0, m.u32(node + 4));
        } else {
            node = m.alloc(8);
        }
        m.w32(node, ti);
        m.w32(node + 4, m.T(0xdbec));
        m.w32(t + 0xdbec, node);
    }

    static void ExceptPop(Mem m) {
        long t = m.tls;
        long top = m.T(0xdbec);
        if (top == 0) return;
        long next = m.u32(top + 4);
        m.w32(top + 4, m.T(0xdbf0));
        m.w32(t + 0xdbf0, top);
        m.w32(t + 0xdbec, next);
    }

    static long FindTi(Mem m, long id) {
        if (id == m.T(0xdd48)) return 0;
        for (long ti = m.T(0xdbf4); ti != 0; ti = m.u32(ti)) {
            if (m.u32(ti + 0xc) == id) return ti;
        }
        return 0;
    }

    static long NearestEnclosingTry(Mem m) {
        for (long n = m.T(0xdbec); n != 0; n = m.u32(n + 4)) {
            long ti = m.u32(n);
            if (m.u32(ti + 4) == 0) return ti;
        }
        return 0;
    }

    static long NewTryInfo(Mem m) {
        long t = m.tls;
        long ti = m.alloc(0xa8);
        m.w32(ti + 4, 0);
        long id = m.T(0xdbe0);
        if (id == m.T(0xdd48)) {
            m.w32(ti + 0xc, 0);
        } else {
            m.w32(ti + 0xc, id);
            m.w32(t + 0xdbe0, id + 1);
        }
        m.w32(ti + 0x10, m.T(0xdbe4));
        long encTry = NearestEnclosingTry(m);
        m.w32(ti + 0x14, encTry != 0 ? m.u32(encTry + 0xc) : m.T(0xdd48));
        long encAny = CurrentTry(m);
        m.w32(ti + 0x18, encAny != 0 ? m.u32(encAny + 0xc) : m.T(0xdd48));
        ExceptPush(m, ti);
        long head = m.T(0xdbf4);
        if (head == 0) {
            m.w32(t + 0xdbf4, ti);
        } else {
            long cur = head;
            while (m.u32(cur) != 0) cur = m.u32(cur);
            m.w32(cur, ti);
        }
        return ti;
    }

    static long NewLabel(Mem m) {
        long sym = CxxEhCanon.NewLabelSym(m);
        m.w32(sym + 8, m.T(0x850));
        m.w32(sym + 0x43, m.T(0xf708));
        m.w32(m.tls + 0xf708, m.T(0xf708) + 1);
        return sym;
    }

    static Tu MakeSehLabel(Mem m, long sym, bool mark53, long tryId) {
        Tu lbl = CxxEhCanon.MakeLabel(m, sym);
        if (mark53) {
            m.w8(sym + 0x35, 0x53);
            m.w16(sym + 0x47, m.u16(sym + 0x47) | 1);
        }
        m.w32(sym + 0x3b, tryId);
        return lbl;
    }

    /// <summary>canon_SEH (101a1340): preprocess_SEH (101a1db0) + process_SEH (101a13a0).</summary>
    public static void run(Mem m, long func) {
        long t = m.tls;
        m.w32(t + 0xdbe0, 0);
        m.w32(t + 0xdbe4, 0);
        m.w32(t + 0xdbf4, 0);
        m.w32(t + 0xdbe8, 0);
        m.w32(t + 0xdd48, 0xffffffffL);
        m.w32(t + 0xdbf0, 0);
        m.w32(t + 0xdbec, 0);

        PreprocessSeh(m, func);

        m.w32(t + 0xdbf0, 0);
        m.w32(t + 0xdbec, 0);

        ProcessSeh(m, func);
    }

    // -------------------------------------------------------------------------
    // preprocess_SEH (101a1db0)
    // -------------------------------------------------------------------------
    static void PreprocessSeh(Mem m, long func) {
        long t = m.tls;
        Tu end = m.last;
        Tu exitTu = m.tu(0);
        Tu cur = m.first.next;
        while (!cur.no && cur.p != end.p) {
            Tu next = cur.next;
            long kind = cur.kind;
            if (kind == 0x1a) {
                long curTi = CurrentTry(m);
                long sym = m.u32(cur.p + 0x2c);
                m.w32(sym + 0x3b, curTi != 0 ? m.u32(curTi + 0xc) : m.T(0xdd48));
            } else if (kind == 0x18) {
                exitTu = cur;
            } else if (kind == 0x14) {
                long op = cur.op;
                if (op == 0x56d) {
                    long ti = NewTryInfo(m);
                    m.w32(cur.p + 0x3c, ti);
                } else if (op == 0x573) {
                    long ti = CurrentTry(m);
                    m.w32(cur.p + 0x3c, ti);
                    m.w32(ti + 4, 1);
                } else if (op == 0x574) {
                    long ti = CurrentTry(m);
                    m.w32(cur.p + 0x3c, ti);
                } else if (op == 0x56f || op == 0x585) {
                    long ti = CurrentTry(m);
                    if (op == 0x585) {
                        m.w32(ti + 0x48, m.u32(ti + 0x48) | 2);
                        cur.op = 0x56f;
                    }
                    m.w32(cur.p + 0x3c, ti);
                    m.w32(ti + 4, 2);
                    m.w32(ti + 0x74, cur.p);
                    m.w32(t + 0xdbe4, m.T(0xdbe4) + 1);
                } else if (op == 0x56e) {
                    if (m.u32(cur.p + 0x3c) == 0) {
                        long ti = CurrentTry(m);
                        m.w32(cur.p + 0x3c, ti);
                        ExceptPop(m);
                        if (m.u32(ti + 4) == 2) {
                            m.w32(t + 0xdbe4, m.T(0xdbe4) - 1);
                            if (m.T(0x123f4) == 0) {
                                Tu dupStart = DuplicateFinallyBody(m, cur, ti);
                                m.w32(ti + 0x48, m.u32(ti + 0x48) | 1);
                                next = dupStart;
                            }
                        }
                    }
                }
            }
            cur = next;
        }

        long exitLblSym = NewLabel(m);
        Tu exitLbl = CxxEhCanon.MakeLabel(m, exitLblSym);
        m.w32(t + 0xdbe8, exitLbl.p);
        m.w32(exitLblSym + 0x3b, m.T(0xdd48));
        if (!exitTu.no) exitLbl.before(exitTu);
        else exitLbl.before(end);
    }

    // 10225950: duplicate __finally body after 0x56e for normal fall-through, replacing top-level 0x553<d7> with 0
    static Tu DuplicateFinallyBody(Mem m, Tu endTry, long ti) {
        Tu finStart = m.tu(m.u32(ti + 0x74));
        Tu lastBody = endTry.prev;
        lastBody.next = m.tu(0);
        var (dupHead, dupTail) = CxxEhCanon.CopyUniqueList(m, finStart.next);
        lastBody.next = endTry;

        // Insert cloned list after endTry, wrapped in 0x5a7 .. 0x5a8
        Tu p5a7 = m.make(0x16, 0x5a7, 0);
        p5a7.after(endTry);
        Tu p5a8 = m.make(0x16, 0x5a8, 0);
        if (!dupHead.no) {
            Tu after = p5a7.next;
            p5a7.next = dupHead;
            dupHead.prev = p5a7;
            dupTail.next = p5a8;
            p5a8.prev = dupTail;
            p5a8.next = after;
            if (!after.no) after.prev = p5a8;
        } else {
            p5a8.after(p5a7);
        }

        // Replace top-level 0x553<d7> (AbnormalTermination) with 0x510 dst <- #0
        int depth = 0;
        for (Tu x = p5a7.next; !x.no && x.p != p5a8.p; ) {
            Tu nx = x.next;
            if (x.op == 0x56f) depth++;
            else if (x.op == 0x56e && depth > 0) depth--;
            else if (x.op == 0x553 && depth == 0 && m.u16(x.p + 0x48) == 0xd7) {
                if (!x.dst.no) {
                    Tu dst = m.copy(x.dst);
                    Tu zero = m.num(x.type, 0);
                    Tu mov = m.ins(0x510, x.type, dst, x, zero);
                    if (mov.dst.kind is 1 or 2 && !mov.dst.sym.def.no) mov.dst.sym.def = mov;
                }
                x.remove();
            }
            x = nx;
        }
        return p5a7;
    }

    // -------------------------------------------------------------------------
    // process_SEH (101a13a0)
    // -------------------------------------------------------------------------
    static void ProcessSeh(Mem m, long func) {
        long t = m.tls;
        Tu end = m.last;
        long curTi = 0;
        Tu cur = m.first.next;
        while (!cur.no && cur.p != end.p) {
            Tu next = cur.next;
            m.line = cur.line;
            if (cur.line != 0) m.w32(t + 0xdcb0, cur.line + m.u32(func + 0x48));
            long kind = cur.kind;

            if (kind == 0xf) {
                // Return out of __finally scope
                Tu exitLbl = m.tu(m.T(0xdbe8));
                Tu unw = OutOfScope(m, cur, m.T(0xdd48), exitLbl);
                if (!unw.no) {
                    next = RewriteReturnOutOfFinally(m, cur, unw);
                }
            } else if (kind == 0x11) {
                if ((cur.bd & 8) == 0 && cur.op != 0x54d && m.u32(cur.p + 0x3c) == 0 && !cur.src.no && cur.src.kind == 4) {
                    long lblFe = m.u32(cur.src.p + 0x24);
                    long targetTryId = m.u32(lblFe + 0x3b);
                    Tu targetLbl = m.tu(m.u32(lblFe + 0x37));
                    OutOfScope(m, cur, targetTryId, targetLbl);
                }
            } else if (kind == 0x12) {
                long id = m.u16(cur.p + 0x48);
                if (id == 0xd7) {
                    // AbnormalTermination()
                    long ti = curTi;
                    while (ti != 0 && (m.u32(ti + 0x40) & 8) == 0) {
                        int enc = Math.Max((int)m.i32(ti + 0x14), (int)m.i32(ti + 0x18));
                        ti = FindTi(m, unchecked((uint)enc));
                    }
                    if (ti != 0) {
                        m.w32(ti + 0x50, m.u32(ti + 0x50) | 8);
                        m.w32(ti + 0x40, m.u32(ti + 0x40) | 1);
                    }
                } else if (id == 0xd9) {
                    // GetExceptionCode()
                    long ti = curTi;
                    while (ti != 0 && (m.u32(ti + 0x40) & 0xc) == 0) {
                        int enc = Math.Max((int)m.i32(ti + 0x14), (int)m.i32(ti + 0x18));
                        ti = FindTi(m, unchecked((uint)enc));
                    }
                    if (ti != 0) {
                        long bit = (m.u32(ti + 0x40) & 8) != 0 ? 2L : 1L;
                        m.w32(ti + 0x50, m.u32(ti + 0x50) | bit);
                        m.w32(ti + 0x40, m.u32(ti + 0x40) | 1);
                    }
                } else if (id == 0xda) {
                    // GetExceptionInformation()
                    if (curTi != 0) {
                        m.w32(curTi + 0x50, m.u32(curTi + 0x50) | 0x10);
                        m.w32(curTi + 0x40, m.u32(curTi + 0x40) | 1);
                    }
                }
            } else if (kind == 0x14) {
                long op = cur.op;
                if (op == 0x56d) {
                    curTi = m.u32(cur.p + 0x3c);
                    ExceptPush(m, curTi);
                    m.w32(curTi + 8, 0x56d);
                    m.w32(curTi + 0x38, cur.p);
                    long tryId = m.u32(curTi + 0xc);
                    if (m.u32(curTi + 4) == 1) {
                        long fltSym = NewLabel(m);
                        m.w32(curTi + 0x28, fltSym);
                        MakeSehLabel(m, fltSym, true, tryId);
                    }
                    long hdlSym = NewLabel(m);
                    m.w32(curTi + 0x1c, hdlSym);
                    MakeSehLabel(m, hdlSym, true, tryId);

                    long endFltSym = NewLabel(m);
                    m.w32(curTi + 0x34, endFltSym);
                    MakeSehLabel(m, endFltSym, true, tryId);

                    if (m.u32(curTi + 4) == 2) {
                        long finEndSym = NewLabel(m);
                        m.w32(curTi + 0x24, finEndSym);
                        MakeSehLabel(m, finEndSym, true, tryId);
                    }

                    long afterSym = NewLabel(m);
                    m.w32(curTi + 0x30, afterSym);
                    int enc = Math.Max((int)m.i32(curTi + 0x14), (int)m.i32(curTi + 0x18));
                    MakeSehLabel(m, afterSym, m.u32(curTi + 4) == 2, unchecked((uint)enc));
                } else if (op == 0x573) {
                    curTi = m.u32(cur.p + 0x3c);
                    m.w32(curTi + 0x40, m.u32(curTi + 0x40) | 4);
                    m.w32(curTi + 8, 0x571);
                    Tu e56e = CxxEhCanon.MakeExcept(m, 0x56e);
                    e56e.before(cur);
                    m.w32(e56e.p + 0x3c, curTi);
                    Tu afterLbl = m.tu(m.u32(m.u32(curTi + 0x30) + 0x37));
                    CxxEhCanon.MakeBranchBefore(m, 0x547, 0, afterLbl, m.tu(0), m.tu(0), cur);
                    Tu fltLbl = m.tu(m.u32(m.u32(curTi + 0x28) + 0x37));
                    fltLbl.before(cur);
                } else if (op == 0x574) {
                    Tu endFltLbl = m.tu(m.u32(m.u32(curTi + 0x34) + 0x37));
                    endFltLbl.before(next);
                    Tu e575 = CxxEhCanon.MakeExcept(m, 0x575);
                    e575.before(next);
                    m.w32(e575.p + 0x3c, curTi);
                    Tu exitLbl = m.tu(m.T(0xdbe8));
                    CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, exitLbl, m.tu(0), m.tu(0), e575);
                    Tu hdlLbl = m.tu(m.u32(m.u32(curTi + 0x1c) + 0x37));
                    hdlLbl.before(next);
                    Tu e571 = CxxEhCanon.MakeExcept(m, 0x571);
                    e571.before(next);
                    m.w32(e571.p + 0x3c, curTi);
                    m.w32(curTi + 0x40, (m.u32(curTi + 0x40) & ~4L) | 8L);
                } else if (op == 0x56f) {
                    curTi = m.u32(cur.p + 0x3c);
                    m.w32(curTi + 0x40, m.u32(curTi + 0x40) | 8);
                    m.w32(curTi + 8, 0x56f);
                    Tu e56e = CxxEhCanon.MakeExcept(m, 0x56e);
                    e56e.before(cur);
                    m.w32(e56e.p + 0x3c, curTi);
                    Tu afterLbl = m.tu(m.u32(m.u32(curTi + 0x30) + 0x37));
                    CxxEhCanon.MakeBranchBefore(m, 0x547, 0, afterLbl, m.tu(0), m.tu(0), cur);
                    Tu hdlLbl = m.tu(m.u32(m.u32(curTi + 0x1c) + 0x37));
                    hdlLbl.before(cur);
                } else if (op == 0x56e) {
                    curTi = m.u32(cur.p + 0x3c);
                    if (m.u32(curTi + 4) == 2) {
                        Tu endFinLbl = m.tu(m.u32(m.u32(curTi + 0x34) + 0x37));
                        endFinLbl.before(cur);
                        Tu e570 = CxxEhCanon.MakeExcept(m, 0x570);
                        e570.before(cur);
                        m.w32(e570.p + 0x3c, curTi);
                        // 0x54a return from finally targeting exit label (or last label before end)
                        Tu exitLbl = m.tu(m.T(0xdbe8));
                        Tu br54a = CxxEhCanon.MakeBranchBefore(m, 0x54a, 0, exitLbl, m.tu(0), m.tu(0), e570);
                        for (long node = m.u32(curTi + 0xa4); node != 0; node = m.u32(node)) {
                            long tgtSym = m.u32(node + 4);
                            Tu tgtLbl = m.tu(m.u32(tgtSym + 0x37));
                            CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, tgtLbl, m.tu(0), m.tu(0), br54a);
                        }
                        m.w32(curTi + 0x58, br54a.p);
                    } else {
                        Tu e572 = CxxEhCanon.MakeExcept(m, 0x572);
                        e572.before(cur);
                        m.w32(e572.p + 0x3c, curTi);
                    }
                    Tu afterLbl = m.tu(m.u32(m.u32(curTi + 0x30) + 0x37));
                    afterLbl.before(cur);
                    ExceptPop(m);
                    cur.remove();
                    m.w32(curTi + 0x40, m.u32(curTi + 0x40) & ~8L);
                    curTi = CurrentTry(m);
                }
            }
            cur = next;
        }
    }

    // out_of_scope (101a1800 + 102d338e) -> 10225cf0 -> EhgMdMakeLocalUnwindArg (10251040)
    static Tu OutOfScope(Mem m, Tu br, long targetTryId, Tu targetLbl) {
        long cur = CurrentTry(m);
        if (cur == 0 || m.u32(cur + 0xc) == targetTryId) return m.tu(0);
        long outermostFin = 0;
        for (long ti = cur; ti != 0 && (int)m.i32(ti + 0xc) > unchecked((int)targetTryId); ) {
            if ((m.u32(ti + 0x40) & 8) == 0 && m.u32(ti + 4) == 2) {
                m.w32(ti + 0x40, m.u32(ti + 0x40) | 2);
                outermostFin = ti;
            }
            ti = FindTi(m, m.u32(ti + 0x14));
        }
        if (outermostFin != 0) {
            long node = m.alloc(8);
            m.w32(node, m.u32(outermostFin + 0xa4));
            m.w32(node + 4, m.u32(targetLbl.p + 0x2c));
            m.w32(outermostFin + 0xa4, node);
        }
        for (long ti = cur; ti != 0 && m.u32(ti + 0xc) != targetTryId; ) {
            if (m.u32(ti + 4) == 2) {
                // Emit 0x50d(labelRef) + 0x553<b94> before br
                long sym = m.u32(targetLbl.p + 0x2c);
                m.w16(sym + 0x47, m.u16(sym + 0x47) | 9);
                Tu lref = m.make(4, 0x501, 0);
                m.w32(lref.p + 0x24, sym);
                long argT = m.glob(0x103fa630);
                Tu arg = m.tmp(0x50d, argT, br, lref);
                Tu unw = m.make(0x12, 0x553, m.glob(0x103fa554));
                unw.bd = 1;
                m.w16(unw.p + 0x48, 0xb94);
                unw.append(m.copy(arg.dst));
                unw.before(br);
                return unw;
            }
            long enc = m.u32(ti + 0x14);
            if (enc == m.T(0xdd48)) break;
            ti = FindTi(m, enc);
        }
        return m.tu(0);
    }

    // 101e4300: return inside __try/__finally saves value into a local var, runs local unwind, then returns at exit
    static Tu RewriteReturnOutOfFinally(Mem m, Tu ret, Tu unw) {
        if (!ret.src.no) {
            long rt = ret.type;
            long cls = (rt >> 12) & 0x1f;
            long sz = rt & 0xfff;
            long fe = Moves.name(m, Moves.kind(rt), sz);
            Sy s = new Interference(m).variable(fe);
            Tu v = m.make(2, 0x4fc, rt);
            v.sym = s;
            Tu before = unw;
            if (!unw.src.no && unw.src.kind == 1 && !unw.src.sym.def.no) before = unw.src.sym.def;
            if (cls is 6 or 7 && (sz == 0 || sz > 8 || (sz & (sz - 1)) != 0)) {
                Tu cp = m.ins(0x525, rt, v, before, m.copy(ret.src), m.num(m.glob(0x103f3360), sz));
                cp.kind = 0xd;
            } else {
                m.ins(0x510, rt, v, before, m.copy(ret.src));
            }
            ret.replace(ret.src, m.copy(v));
        }
        Tu exitLbl = m.tu(m.T(0xdbe8));
        Tu prevI = CxxEhCanon.FindPrevInstr(exitLbl);
        Tu afterAnchor = prevI;
        if (!prevI.no && FlowGraph.on(prevI)) {
            afterAnchor = CxxEhCanon.MakeBranchAfter(m, 0x547, 0, exitLbl, m.tu(0), m.tu(0), prevI);
        }
        long retLblSym = NewLabel(m);
        Tu retLbl = CxxEhCanon.MakeLabel(m, retLblSym);
        m.w32(retLblSym + 0x3b, m.T(0xdd48));
        m.w16(retLblSym + 0x47, m.u16(retLblSym + 0x47) | 9);
        if (!afterAnchor.no) retLbl.after(afterAnchor);
        else retLbl.before(exitLbl);

        // Redirect 0x50d(labelRef) inside unw to retLbl
        if (!unw.src.no && unw.src.kind == 1 && !unw.src.sym.def.no) {
            Tu argDef = unw.src.sym.def;
            if (!argDef.src.no && argDef.src.kind == 4) {
                m.w32(argDef.src.p + 0x24, retLblSym);
            }
        }

        Tu nx = ret.next;
        if (!nx.no && nx.op == 0x547) {
            nx.lead(retLbl);
            nx = nx.next;
        } else {
            CxxEhCanon.MakeBranchBefore(m, 0x547, 0, retLbl, m.tu(0), m.tu(0), ret);
        }
        ret.remove();
        ret.after(retLbl);
        return nx;
    }

    // -------------------------------------------------------------------------
    // postprocess_SEH (101a1f40)
    // -------------------------------------------------------------------------
    public static void postprocess(Mem m, long func) {
        long t = m.tls;
        m.w32(t + 0xdbf0, 0);
        m.w32(t + 0xdbec, 0);

        for (Tu cur = m.first; !cur.no; cur = cur.next) {
            if (cur.kind == 0x1a) {
                long ti = CurrentTry(m);
                long sym = m.u32(cur.p + 0x2c);
                m.w32(sym + 0x3b, ti != 0 ? m.u32(ti + 0xc) : m.T(0xdd48));
            } else if (cur.kind == 0x14) {
                if (cur.op == 0x56d) {
                    ExceptPush(m, m.u32(cur.p + 0x3c));
                } else if (cur.op is 0x570 or 0x572) {
                    ExceptPop(m);
                }
            }
        }

        // For each 0x54a whose finally was duplicated (+0x48 & 1), add 0x54d edges to enclosing handlers
        for (Tu x = m.first; !x.no; x = x.next) {
            if (x.op == 0x54a) {
                Tu prevEx = x.prev;
                while (!prevEx.no && prevEx.kind != 0x14) prevEx = prevEx.prev;
                if (!prevEx.no) {
                    long ti = m.u32(prevEx.p + 0x3c);
                    if (ti != 0 && (m.u32(ti + 0x48) & 1) != 0) {
                        for (long enc = FindTi(m, m.u32(ti + 0x14)); enc != 0; ) {
                            Tu hdlLbl = m.tu(m.u32(m.u32(enc + 0x1c) + 0x37));
                            CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, hdlLbl, m.tu(0), m.tu(0), x);
                            if (m.u32(enc + 4) == 2) break;
                            enc = FindTi(m, m.u32(enc + 0x14));
                        }
                    }
                }
            }
        }

        m.w32(func + 0x1c, m.T(0xdbf4));
        for (long ti = m.T(0xdbf4); ti != 0; ti = m.u32(ti)) {
            m.w32(ti + 0x3c, 0);
        }
    }

    // -------------------------------------------------------------------------
    // SehAddOptConstraints (101a1890)
    // -------------------------------------------------------------------------
    public static void addOptConstraints(Mem m, long func) {
        long t = m.tls;
        m.w32(t + 0xdbf0, 0);
        m.w32(t + 0xdbec, 0);

        for (Tu x = m.first; !x.no; x = x.next) {
            if (x.op == 0x590) m.w8(x.p + 0x24, 0);
        }

        int tryDepth = 0, fltDepth = 0, hdlDepth = 0;
        for (Tu cur = m.first; !cur.no; ) {
            Tu next = cur.next;
            long op = cur.op;
            if (op == 0x56d) {
                long ti = m.u32(cur.p + 0x3c);
                tryDepth++;
                m.w32(ti + 0x40, m.u32(ti + 0x40) & ~0xcL);
                ExceptPush(m, ti);
                Tu hdlLbl = m.tu(m.u32(m.u32(ti + 0x1c) + 0x37));
                Tu b1 = CxxEhCanon.MakeBranchAfter(m, 0x54d, 0, hdlLbl, m.tu(0), m.tu(0), cur);
                Rgn.set(b1, Rgn.of(cur));
                if (m.u32(ti + 4) == 1) {
                    Tu fltLbl = m.tu(m.u32(m.u32(ti + 0x28) + 0x37));
                    Tu b2 = CxxEhCanon.MakeBranchAfter(m, 0x54d, 0, fltLbl, m.tu(0), m.tu(0), cur);
                    Rgn.set(b2, Rgn.of(cur));
                }
            } else if (op == 0x56e) {
                tryDepth--;
                long ti = m.u32(cur.p + 0x3c);
                if (ti != 0) {
                    Tu hdlLbl = m.tu(m.u32(m.u32(ti + 0x1c) + 0x37));
                    Tu b1 = CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, hdlLbl, m.tu(0), m.tu(0), cur);
                    Rgn.set(b1, Rgn.of(cur));
                    if (m.u32(ti + 4) == 1) {
                        Tu fltLbl = m.tu(m.u32(m.u32(ti + 0x28) + 0x37));
                        Tu b2 = CxxEhCanon.MakeBranchAfter(m, 0x54d, 0, fltLbl, m.tu(0), m.tu(0), cur);
                        Rgn.set(b2, Rgn.of(cur));
                    }
                }
            } else if (op is 0x547 or 0x54e) {
                if (!cur.src.no && cur.src.kind == 4) {
                    long lblFe = m.u32(cur.src.p + 0x24);
                    Tu tgtLbl = m.tu(m.u32(lblFe + 0x37));
                    int dstLvl = (int)m.i32(lblFe + 0x3b);
                    bool seen = !tgtLbl.no && m.u8(tgtLbl.p + 0x24) != 0;
                    long ti = CurrentTry(m);
                    while (ti != 0) {
                        int curLvl = (int)m.i32(ti + 0xc);
                        if (curLvl < dstLvl || (curLvl == dstLvl && !seen)) break;
                        if ((m.u32(ti + 0x40) & 0xc) == 0) {
                            long k = m.u32(ti + 4);
                            long targetSym = k == 1 ? m.u32(ti + 0x28) : (k == 2 ? m.u32(ti + 0x1c) : 0);
                            if (targetSym != 0) {
                                Tu tl = m.tu(m.u32(targetSym + 0x37));
                                Tu b = CxxEhCanon.MakeBranchBefore(m, 0x54d, 0, tl, m.tu(0), m.tu(0), cur);
                                Rgn.set(b, Rgn.of(cur));
                            }
                        }
                        ti = FindTi(m, m.u32(ti + 0x14));
                    }
                }
            } else if (op == 0x56f) {
                long ti = CurrentTry(m);
                if (ti != 0) m.w32(ti + 0x40, m.u32(ti + 0x40) | 8);
                hdlDepth++;
            } else if (op == 0x570) {
                long ti = CurrentTry(m);
                if (ti != 0) m.w32(ti + 0x40, m.u32(ti + 0x40) & ~8L);
                hdlDepth--;
                ExceptPop(m);
            } else if (op == 0x571) {
                long ti = CurrentTry(m);
                if (ti != 0) m.w32(ti + 0x40, m.u32(ti + 0x40) | 8);
                hdlDepth++;
            } else if (op == 0x572) {
                long ti = CurrentTry(m);
                if (ti != 0) m.w32(ti + 0x40, m.u32(ti + 0x40) & ~8L);
                hdlDepth--;
                ExceptPop(m);
            } else if (op == 0x573) {
                long ti = CurrentTry(m);
                if (ti != 0) m.w32(ti + 0x40, m.u32(ti + 0x40) | 4);
                fltDepth++;
            } else if (op == 0x575) {
                long ti = CurrentTry(m);
                if (ti != 0) m.w32(ti + 0x40, m.u32(ti + 0x40) & ~4L);
                fltDepth--;
            } else if (op == 0x590) {
                m.w8(cur.p + 0x24, 1);
            } else if (cur.instr && op != 0x52b) {
                // Mark non-temp destinations inside try with 0x2000 (and 0x100 if filter)
                if (tryDepth > 0 || fltDepth > 0) {
                    foreach (var d in cur.dsts()) {
                        bool isTemp = d.kind is 1 or 2 && d.sym.cls == 3;
                        if (!isTemp) d.fl |= 0x2000;
                    }
                }
                // Non-temp address-of operands (kind 3 or 5) set ba |= 0x80
                foreach (var s in cur.srcs()) {
                    if (s.kind == 3 && !s.sym.no && s.sym.cls != 3) s.sym.ba |= 0x80;
                    else if (s.kind == 5 && m.u32(s.p + 0x2c) != 0) {
                        Sy sv = m.sy(m.u32(s.p + 0x2c));
                        if (sv.cls != 3) sv.ba |= 0x80;
                    }
                }
            }
            cur = next;
        }
    }

    // -------------------------------------------------------------------------
    // RgnAllocateSEHSymbols (101b3420)
    // -------------------------------------------------------------------------
    public static void allocateSymbols(Mem m, long func) {
        for (long node = m.u32(func + 0x30); node != 0; node = m.u32(node + 4)) {
            long r = m.u32(node);
            long k = m.u32(r + 4);
            if (k == 5) {
                if ((m.u8(r + 0x30) & 1) != 0) {
                    long tp = m.glob(0x103f3364);
                    Tu rgnTu = m.tu(m.u32(r + 8));
                    Tu v = m.variable(tp);
                    Promoted.variable(m, v.sym, false);
                    v.sym.ba |= 4;
                    m.w32(m.u32(r + 0x24) + 0x30, v.sym.p);
                    rgnTu.appendDst(v);
                    rgnTu.type = tp;
                }
            } else if (k == 6) {
                if ((m.u8(r + 0x2c) & 3) != 0) {
                    long ptrT = m.glob(0x103f3368);
                    Tu rgnTu = m.tu(m.u32(r + 8));
                    Tu v = m.variable(ptrT);
                    Promoted.variable(m, v.sym, false);
                    v.sym.ba |= 4;
                    m.w32(m.u32(r + 0x24) + 0x34, v.sym.p);
                    rgnTu.appendDst(v);
                    rgnTu.type = ptrT;
                    if ((m.u8(r + 0x2c) & 1) != 0) {
                        Tu ind1 = m.ea(6, 0x4fe, ptrT, null, m.copy(v), m.tu(0), 0, 1);
                        m.w8(ind1.p + 0x3c, (byte)Mem.alignment(ptrT));
                        Tu ld1 = m.tmp(0x13b, ptrT, m.tu(0), ind1);
                        ld1.after(rgnTu);
                        long u4T = m.glob(0x103f3360);
                        Tu ind2 = m.ea(6, 0x4fe, u4T, null, m.copy(ld1.dst), m.tu(0), 0, 1);
                        m.w8(ind2.p + 0x3c, (byte)Mem.alignment(u4T));
                        long tryR = m.u32(r + 0x24);
                        long codeSymP = m.u32(tryR + 0x30);
                        Tu codeV;
                        if (codeSymP == 0) {
                            codeV = m.variable(u4T);
                            Promoted.variable(m, codeV.sym, false);
                            codeV.sym.ba |= 4;
                            m.w32(tryR + 0x30, codeV.sym.p);
                        } else {
                            codeV = m.make(2, 0x4fc, u4T);
                            codeV.sym = m.sy(codeSymP);
                        }
                        Tu ld2 = m.ins(0x13b, u4T, codeV, m.tu(0), ind2);
                        ld2.after(ld1);
                    }
                }
            } else if (k == 4) {
                if ((m.u8(r + 0x30) & 1) != 0) {
                    long tryR = m.u32(r + 0x24);
                    Tu rgnTu = m.tu(m.u32(r + 8));
                    long u4T = m.glob(0x103f3360);
                    long codeSymP = m.u32(tryR + 0x30);
                    Tu codeV;
                    if (codeSymP == 0) {
                        codeV = m.variable(u4T);
                        Promoted.variable(m, codeV.sym, false);
                        codeV.sym.ba |= 4;
                        m.w32(tryR + 0x30, codeV.sym.p);
                    } else {
                        codeV = m.make(2, 0x4fc, u4T);
                        codeV.sym = m.sy(codeSymP);
                    }
                    rgnTu.appendDst(codeV);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // RgnMdGenSehIntrin (101b3c50): lower 0x553<d7/d9/da>
    // -------------------------------------------------------------------------
    public static void genSehIntrin(Mem m, Tu cur) {
        long id = m.u16(cur.p + 0x48);
        if (cur.dst.no) return;
        long dstT = cur.dst.type;
        if (id == 0xd9) {
            // GetExceptionCode() -> 0x13b dst <- tryR.codeSym
            long r = Rgn.of(cur);
            while (r != 0 && m.u32(r + 4) is not (4 or 6)) r = m.u32(r + 0x10);
            if (r == 0) return;
            long tryR = m.u32(r + 0x10);
            Sy codeSym = m.sy(m.u32(tryR + 0x30));
            Tu src = m.make(2, 0x4fc, dstT);
            src.sym = codeSym;
            Tu mov = m.ins(0x13b, dstT, m.copy(cur.dst), cur, src);
            Rgn.set(mov, Rgn.of(cur));
            if (mov.dst.kind is 1 or 2 && !mov.dst.sym.def.no) mov.dst.sym.def = mov;
        } else if (id == 0xd7) {
            // AbnormalTermination() -> 0x13b dst <- (cvt) tryR.abnSym
            long r = Rgn.of(cur);
            while (r != 0 && m.u32(r + 4) != 5) r = m.u32(r + 0x10);
            if (r == 0) return;
            long tryR = m.u32(r + 0x24);
            Sy abnSym = m.sy(m.u32(tryR + 0x30));
            Tu src;
            if ((dstT & 0xfff) != 1) {
                long bT = m.glob(0x103fa850);
                Tu raw = m.make(2, 0x4fc, bT);
                raw.sym = abnSym;
                Tu cvt = m.tmp(0x514, dstT, cur, raw);
                Rgn.set(cvt, Rgn.of(cur));
                src = m.copy(cvt.dst);
            } else {
                src = m.make(2, 0x4fc, dstT);
                src.sym = abnSym;
            }
            Tu mov = m.ins(0x13b, dstT, m.copy(cur.dst), cur, src);
            Rgn.set(mov, Rgn.of(cur));
            if (mov.dst.kind is 1 or 2 && !mov.dst.sym.def.no) mov.dst.sym.def = mov;
        } else if (id == 0xda) {
            // GetExceptionInformation()
            long r = Rgn.of(cur);
            while (r != 0 && m.u32(r + 4) != 6) r = m.u32(r + 0x10);
            if (r == 0) return;
            long tryR = m.u32(r + 0x10);
            Sy infoSym = m.sy(m.u32(tryR + 0x34));
            Tu src = m.make(2, 0x4fc, dstT);
            src.sym = infoSym;
            Tu mov = m.ins(0x13b, dstT, m.copy(cur.dst), cur, src);
            Rgn.set(mov, Rgn.of(cur));
            if (mov.dst.kind is 1 or 2 && !mov.dst.sym.def.no) mov.dst.sym.def = mov;
        }
    }
}
