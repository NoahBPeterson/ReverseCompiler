using System;
using System.Collections.Generic;
namespace model;

/// <summary>
/// RdrReadProc (10126e20), getsym (10123ee0), readsym (10124930), and RemoveBESyms (1018e810)
/// for reading an inlinee fresh from the front-end IL streams during Inline (100969c0).
/// Reuses RdrGetTuples.runWith (Reader.cs) and RdrFinalCleanup.run (ReaderCleanup.cs).
/// </summary>
public static class InlineAllReader {
    public static long ReadProc(Mem m, long feSym) {
        long t = m.tls;
        long mod = m.T(0x850);

        if ((m.u32(feSym + 0xae) & 0x400) != 0) throw new NotImplementedException("RdrReadProc 10126e20: PogoGenerateThunk");
        if (((m.u32(feSym + 0x3b) >> 17) & 1) != 0) throw new NotImplementedException("RdrReadProc 10126e20: RdrGenerateThunk");

        // Allocate tagFUNC (0x160 to cover ReaderOps's +0x14c hidden return slot) and function symtab (0x1000)
        long func = m.alloc(0x160);
        m.w32(t + 0xdcd0, func);
        m.w32(func, feSym);
        long symtab = m.alloc(0x1000);
        m.w32(func + 0x18, symtab);
        long savedF704 = m.T(0xf704);
        m.w32(t + 0xf704, symtab);

        // Copy flags from FE symbol and module into func+0xe4 / func+0xe8
        long fl5c = m.u32(feSym + 0x5c);
        long fl20 = m.u32(feSym + 0x20);
        long e4 = 0;
        if ((fl5c & 0x100) != 0) e4 |= 0x200000;
        if ((fl5c & 0x200) != 0) e4 |= 0x800000;
        if ((fl20 & 0x1000) != 0) e4 |= 0x4000000;
        if ((fl5c & 0x400) != 0) e4 |= 0x1000000;
        if ((fl5c & 0x80000) != 0) e4 |= 0x8000000;
        if ((fl5c & 0x200000) != 0) e4 |= 8;
        if ((m.u32(mod + 0x394) & 0x2000) != 0) e4 |= 0x20;
        m.w32(func + 0xe4, e4);

        long e8 = 0;
        if (m.glob(0x103e8444) != 0 || (m.u8(mod + 0x398) & 4) != 0) e8 |= 0x4000;
        if ((fl5c & 0x8000) != 0) e8 |= 2;
        m.w32(func + 0xe8, e8);

        if ((m.u32(mod + 0x394) & 0x1000) != 0) {
            m.w32(func + 0x28, m.alloc(0x18));
        }

        m.w32(t + 0xdcac, 1);
        m.w32(t + 0xdcb0, 0);
        m.w32(t + 0xdcbc, 0);
        Lines.begin(m);
        m.w32(func + 0x48, 0);
        m.w32(t + 0xdcb8, 0);

        // Allocate head & tail kind 0x19 (0x591) block tuples
        Tu head = m.make(0x19, 0x591, 0);
        m.w8(head.p + 0xe, m.u8(head.p + 0xe) | 1);
        Tu tail = m.make(0x19, 0x591, 0);
        m.w8(tail.p + 0xe, m.u8(tail.p + 0xe) | 1);
        head.next = tail;
        tail.prev = head;

        // Allocate tagFLOWGRAPH (0x34) and initial tagBLOCK (0xe0)
        m.w32(t + 0xdc50, 0);
        m.w32(t + 0xdc48, 0);
        long fg = m.alloc(0x34);
        m.w32(fg + 0x10, m.T(0xdd30) != 0 ? 8 : 3);
        m.w32(fg + 0x14, 0xe0);
        m.w32(fg + 0x18, 0x38);
        m.w32(func + 8, fg);

        long blk = m.alloc(0xe0);
        m.w32(fg, blk);
        m.w32(fg + 4, blk);
        m.w32(blk + 0x1c, head.p);
        m.w32(blk + 0x20, tail.p);
        m.w16(blk + 0xbe, 0);
        m.w16(blk + 0xc0, 0xffff);
        m.w32(blk + 0xb8, -1);
        m.w32(head.p + 0x28, blk);

        long node = m.u32(feSym + 0x58);
        m.w32(t + 0x11584, (node != 0 && m.glob(0x103e78d0) == 0) ? m.u16(node + 0xf4) : 0);
        m.w32(t + 0x11580, 0);

        // Scope root at T+0x108bc
        long scopeRoot = m.alloc(0xc);
        m.w32(t + 0x108bc, scopeRoot);

        // Locate symbol IL map (mod + 0x268) and read local/param symbols
        if ((m.u8(feSym + 0x5c) & 1) != 0) throw new NotImplementedException("RdrReadProc 10126e20: ModGetPchData");
        if (m.glob(0x103e78a4) != 0) throw new NotImplementedException("RdrReadProc 10126e20: LTCG ModGetILMap");

        long symBase = m.u32(mod + 0x268 + 4);
        long symPos = symBase + m.u32(feSym + 0x68);
        long thisFeSym = GetSym(m, symPos, func);

        // Walk back up scope list to root's first child (10126e20 lines 199-205)
        long sc = m.T(0x108bc);
        while (sc != 0 && m.u32(sc + 8) != 0) sc = m.u32(sc + 8);
        m.w32(t + 0x108bc, sc != 0 ? m.u32(sc + 4) : 0);
        long saved108c0 = m.T(0x108c0);
        m.w32(t + 0x108c0, 0);

        // Locate tuple IL map (mod + 0x274)
        long tupBase = m.u32(mod + 0x274 + 4);
        long tupLen = m.u32(mod + 0x274 + 8);
        long ilmap = m.alloc(0xc);
        m.w32(ilmap, tupBase + m.u32(feSym + 0x64));
        m.w32(ilmap + 4, tupBase);
        m.w32(ilmap + 8, tupLen);

        m.w32(t + 0xdd2c, 1);

        // Create end label (0x590, kind 0x1a) at T+0x108c8 (newlabel 101231f0)
        long endLblFe = m.alloc(0x4c), endK = m.key();
        m.w8(endLblFe + 0x34, 3);
        m.w8(endLblFe + 0x35, 0x1f);
        m.w32(endLblFe + 0x28, endK);
        long endBkt = symtab + (endK & 0x3ff) * 4;
        m.w32(endLblFe, m.u32(endBkt));
        m.w32(endBkt, endLblFe);
        long lblNum = m.T(0xf708);
        m.w32(t + 0xf708, lblNum + 1);
        m.w32(endLblFe + 0x43, lblNum);

        Tu endLbl = m.make(0x1a, 0x590, 0);
        m.w8(endLbl.p + 0xe, m.u8(endLbl.p + 0xe) | 1);
        m.w32(endLbl.p + 0x2c, endLblFe);
        m.w32(endLblFe + 0x37, endLbl.p);
        m.w32(t + 0x108c8, endLbl.p);
        m.w8(t + 0x108cc, 0);

        // Pointer types during reading
        long ptrT = m.glob(0x103ea4b0);
        long savedDca0 = m.T(0xdca0);
        long savedDca4 = m.T(0xdca4);
        m.w32(t + 0xdca0, ptrT);
        m.w32(t + 0xdca4, (ptrT & 0xfff) | 0x4000);
        m.w32(t + 0x108d8, 0);

        if ((m.u8(func + 0xe8) & 2) != 0 || ((m.u32(func + 0xe4) & 0x200000) != 0 && m.T(0x123f4) != 0)) {
            m.w32(func + 0xe4, m.u32(func + 0xe4) & ~0x20L);
        }

        // Peek pragma 0x1f (pragstat -> func+0x20) from IL stream without advancing ilmap,
        // and preserve TLS opt flags across RdrGetTuples (since RdrPragma only runs MscProcessPragstat when T+dd30 == 0).
        {
            var peek = new IlStream(m, ilmap, func);
            for (int i = 0; i < 64; i++) {
                var pn = peek.Next();
                if (pn is null) break;
                if (pn.op == 0x4f && pn.extra == 0x1f) {
                    m.w32(func + 0x20, pn.val);
                    break;
                }
            }
        }
        long savedDcf4 = m.T(0xdcf4), savedDd00 = m.T(0xdd00), savedDd08 = m.T(0xdd08);

        // Read tuples using Reader.cs
        RdrGetTuples.runWith(m, ilmap, func, head, -1, true);

        // Sync hidden return UDT param if ReaderOps wrote it to func+0x14c
        if (m.u32(func + 4) == 0 && m.u32(func + 0x14c) != 0) {
            m.w32(func + 4, m.u32(func + 0x14c));
        }

        // Scan for _alloca (0xd8 -> F+e4 |= 0x1000), setjmp/va_start (0xdb/0x11e/0x14c -> F+e4 |= 0x800),
        // normalize Reader.cs's kind-0x13 0x597 pragma to kind-0x16 (including inside 0x579 sublists),
        // strip stray kind-7 0x4f7 leaves emitted by ReaderCalls.cs after void calls (including inside 0x579 sublists).
        for (Tu x = head.next; !x.no; ) {
            Tu nx = x.next;
            if (x.kind == 7 && x.op == 0x4f7) { x.remove(); x = nx; continue; }
            if (x.kind == 0x13 && x.op == 0x597) x.kind = 0x16;
            if (x.op == 0x579) {
                m.w32(func + 0xe4, m.u32(func + 0xe4) | 0x1000000);
                long aux = m.u32(x.p + 0x3c);
                if (aux != 0) {
                    for (Tu sub = m.tu(m.u32(aux)); !sub.no; ) {
                        Tu subN = sub.next;
                        if (sub.kind == 7 && sub.op == 0x4f7) {
                            if (sub.p == m.u32(aux)) m.w32(aux, subN.p);
                            sub.remove();
                        } else if (sub.kind == 0x13 && sub.op == 0x597) {
                            sub.kind = 0x16;
                        }
                        sub = subN;
                    }
                }
            }
            if (x.instr && x.kind == 0x12) {
                long iid = m.u16(x.p + 0x48);
                if (iid == 0xd8) {
                    m.w32(func + 0xe4, m.u32(func + 0xe4) | 0x1000);
                    if ((m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(func + 0x68) == 0 && (m.u32(m.u32(func) + 0x20) & 0x10000400) == 0)
                        GSShadowPtrParams.MakeArrayPad(m, func);
                }
                else if (iid is 0xdb or 0x11e or 0x14c) m.w32(func + 0xe4, m.u32(func + 0xe4) | 0x800);
            }
            x = nx;
        }

        // Prepend `this` parameter to entry+0x2c if ReaderOps.Entry popped it without attaching (100bee40)
        if (thisFeSym != 0) {
            Tu ent = head.next;
            while (!ent.no && ent.kind != 0x17) ent = ent.next;
            if (!ent.no) {
                Sy thisBe = LookupOrMakeBeParam(m, thisFeSym);
                Tu firstP = m.tu(m.u32(ent.p + 0x2c));
                if (firstP.no || firstP.sym.p != thisBe.p) {
                    Tu leaf = m.make(2, 0x4fc, thisBe.type);
                    leaf.sym = thisBe;
                    leaf.fl |= 0x40;
                    thisBe.b9 |= 1;
                    leaf.next = firstP;
                    if (!firstP.no) firstP.prev = leaf;
                    m.w32(ent.p + 0x2c, leaf.p);
                }
            }
        }

        m.w32(t + 0xdcf4, savedDcf4);
        m.w32(t + 0xdd00, savedDd00);
        m.w32(t + 0xdd08, savedDd08);

        m.w32(t + 0xdcb0, 0);
        m.w32(t + 0xdcbc, 0);
        m.w32(t + 0xf704, savedF704);
        long intPtrT = (m.T(0xdca0) & 0xfff) | 0x1000;
        m.w32(t + 0xdca0, intPtrT);
        m.w32(t + 0xdca4, (intPtrT & 0xfff) | 0x2000);

        // Run RdrFinalCleanup (reuses ReaderCleanup.cs via public run)
        long outNoIeee = m.alloc(4);
        m.w32(outNoIeee, 1);
        long s0 = m.arg[0], s1 = m.arg[1], s2 = m.arg[2], s3 = m.arg[3];
        m.arg[0] = func;
        m.arg[1] = head.p;
        m.arg[2] = outNoIeee;
        m.arg[3] = 0;
        m.on(func, () => RdrFinalCleanup.run(m));
        m.arg[0] = s0; m.arg[1] = s1; m.arg[2] = s2; m.arg[3] = s3;

        m.w32(t + 0xdca0, savedDca0);
        m.w32(t + 0xdca4, savedDca4);
        m.w32(t + 0xdcb0, 0);
        m.w32(t + 0xdcbc, 0);
        long cur108c0 = m.T(0x108c0);
        if (cur108c0 != 0) {
            long tail108c0 = cur108c0;
            while (m.u32(tail108c0) != 0) tail108c0 = m.u32(tail108c0);
            m.w32(tail108c0, saved108c0);
        } else {
            m.w32(t + 0x108c0, saved108c0);
        }
        m.w32(t + 0xf5f8, 0);
        m.w32(t + 0xdd2c, 0);

        return func;
    }

    static Sy LookupOrMakeBeParam(Mem m, long feSym) {
        long t = m.tls;
        long slot = t + 0x858 + (m.u32(feSym + 0x28) & 0x3ff) * 4;
        for (long e = m.u32(slot); e != 0; e = m.u32(e)) {
            if (m.u32(e + 4) == feSym && m.u32(e + 8) != 0) return m.sy(m.u32(e + 8));
        }
        Sy s = m.fresh(5);
        s.cls = 5;
        s.@base = s;
        s.type = m.T(0xdca0);
        s.size = s.type & 0xfff;
        s.align = 4;
        s.ba |= 8;
        s.bb |= 0x20;
        m.w32(s.p + 4, feSym);
        long bkt = m.alloc(0x18);
        m.w32(bkt + 4, feSym);
        m.w32(bkt + 8, s.p);
        m.w32(bkt, m.u32(slot));
        m.w32(slot, bkt);
        return s;
    }

    // -------------------------------------------------------------------------
    // getsym (10123ee0) + readsym (10124930) for function-local symbol stream
    // Returns the `this` FE symbol if present (for member functions).
    // -------------------------------------------------------------------------
    static long GetSym(Mem m, long pos, long func) {
        long t = m.tls;
        long symtab = m.u32(func + 0x18);
        long mod = m.T(0x850);
        long thisFeSym = 0;
        m.w32(t + 0x10730, 0);
        if ((m.u32(mod + 0x394) & 0x1000) != 0) {
            m.w32(t + 0x10734, m.u32(func + 0x28));
        }

        byte U8() => (byte)m.u8(pos++);
        sbyte I8() => unchecked((sbyte)U8());
        short ShRead() {
            sbyte b = I8();
            if (b != -128) return b;
            byte lo = U8(), hi = U8();
            return unchecked((short)(lo | (hi << 8)));
        }
        int LoRead() {
            sbyte b = I8();
            if (b != -128) return b;
            byte b0 = U8(), b1 = U8(), b2 = U8(), b3 = U8();
            return unchecked(b0 | (b1 << 8) | (b2 << 16) | (b3 << 24));
        }
        uint KeyRead() {
            unchecked {
                byte b0 = U8();
                sbyte b1 = I8();
                uint v = (uint)(b0 | ((byte)b1 << 8));
                if (b1 < 0) {
                    byte b2 = U8(), b3 = U8();
                    uint hi = (uint)(b2 | (b3 << 8));
                    v = (v & 0x7fff) | (hi << 15);
                }
                return v;
            }
        }
        void TiSkip() { while ((U8() & 0x80) != 0) { } }
        long ReadCString() {
            var bytes = new List<byte>();
            while (true) {
                byte b = U8();
                bytes.Add(b);
                if (b == 0) break;
            }
            if (bytes.Count == 1) return 0;
            long p = m.alloc(bytes.Count);
            for (int i = 0; i < bytes.Count; i++) m.w8(p + i, bytes[i]);
            return p;
        }
        uint PrimTypeRead() {
            byte b0 = U8();
            if ((b0 & 0x80) == 0) return b0;
            byte b1 = U8();
            if ((b0 & 0x40) == 0) return ((uint)(b0 & 0x7f) << 8) | b1;
            byte b2 = U8();
            return ((((uint)(b1 & 0x7f) << 8) | (uint)(b0 & 0x7f)) << 8) | b2;
        }
        long PutSym(long tab, long sym) {
            uint key = (uint)m.u32(sym + 0x28);
            long bkt = tab + (key & 0x3ff) * 4;
            for (long p = m.u32(bkt); p != 0; p = m.u32(p)) {
                if (m.u32(p + 0x28) == key) return p;
            }
            m.w32(sym, m.u32(bkt));
            m.w32(bkt, sym);
            return sym;
        }
        long SymLookGlobal(uint key) {
            long tab = m.at(0x103e4e58);
            for (long p = m.u32(tab + (key & 0x3ff) * 4); p != 0; p = m.u32(p)) {
                if (m.u32(p + 0x28) == key) return p;
            }
            return 0;
        }

        while (true) {
            byte tag = U8();
            if (tag == 6) return thisFeSym; // EOF

            if (tag == 0xd) {
                // Scope open
                byte scopeByte = U8();
                if ((m.u32(mod + 0x394) & 0x1000) != 0) {
                    long curLoc = m.T(0x10734);
                    if (curLoc != 0) {
                        long child = m.alloc(0x18);
                        m.w32(curLoc + 0xc, child);
                        m.w32(t + 0x10734, child);
                        m.w16(child, scopeByte);
                    }
                }
                long sc = m.T(0x108bc);
                if (sc != 0) {
                    long nsc = m.alloc(0x10);
                    m.w32(sc + 4, nsc);
                    m.w32(nsc + 8, sc);
                    m.w32(t + 0x108bc, nsc);
                }
                continue;
            }

            if (tag == 0x12) {
                // Filename record (skip)
                KeyRead();
                while (U8() != 0) { }
                if (m.glob(0x103ea448) != 0) {
                    byte len = U8();
                    U8();
                    pos += len;
                }
                continue;
            }

            if (tag == 0xb) {
                byte b0 = U8();
                long sym = m.alloc(0x4c);
                m.w8(sym + 0x34, 0xb);
                m.w32(sym + 8, mod);
                uint key = KeyRead();
                m.w32(sym + 0x28, key);
                m.w8(sym + 0x36, 0x10);
                long nameP = ReadCString();
                if (nameP != 0) m.w32(sym + 4, nameP);
                U8();
                int typeIdx = m.glob(0x103ea444) == 0 ? ShRead() : LoRead();
                m.w32(sym + 0x2c, typeIdx);
                long inserted = PutSym(symtab, sym);
                GSShadowPtrParams.MakeArrayPadIfNeeded(m, func, inserted);
                long sc = m.T(0x108bc);
                if (sc != 0) {
                    long node = m.alloc(8);
                    m.w32(node + 4, inserted);
                    m.w32(node, m.u32(sc));
                    m.w32(sc, node);
                }
                continue;
            }

            if (tag == 7) {
                byte b0 = U8();
                long sym = m.alloc(0x70);
                m.w8(sym + 0x34, 7);
                m.w32(sym + 8, mod);
                uint key = KeyRead();
                m.w32(sym + 0x28, key);
                m.w8(sym + 0x36, 0x10);
                long nameP = ReadCString();
                if (nameP != 0) m.w32(sym + 4, nameP);
                ApplyPrimType(m, sym, PrimTypeRead());
                U8();
                m.w32(sym + 0x1c, LoRead());
                byte link = U8();
                m.w32(sym + 0x3b, (m.u32(sym + 0x3b) & ~0x1e0L) | (((long)link << 5) & 0x1e0));
                m.w32(sym + 0x18, LoRead());
                int typeIdx = m.glob(0x103ea444) == 0 ? ShRead() : LoRead();
                m.w32(sym + 0x2c, typeIdx);
                m.w32(sym + 0x5f, KeyRead());
                int l = LoRead();
                if (l != 0) {
                    m.w8(sym + 0x3f, m.u8(sym + 0x3f) | 0x20);
                    m.w32(sym + 0x68, l);
                }
                long inserted = PutSym(symtab, sym);
                GSShadowPtrParams.MakeArrayPadIfNeeded(m, func, inserted);
                long sc = m.T(0x108bc);
                if (sc != 0) {
                    long node = m.alloc(8);
                    m.w32(node + 4, inserted);
                    m.w32(node, m.u32(sc));
                    m.w32(sc, node);
                }
                continue;
            }

            if (tag == 3) {
                // Label symbol
                byte b0 = U8();
                long sym = m.alloc(0x4c);
                m.w8(sym + 0x34, 3);
                m.w32(sym + 8, mod);
                m.w8(sym + 0x49, b0);
                uint key = KeyRead();
                m.w32(sym + 0x28, key);
                m.w8(sym + 0x36, m.u8(sym + 0x36) | 0x10);
                m.w8(sym + 0x35, U8());
                long nameP = ReadCString();
                ShRead();
                byte bFlags = U8();
                if ((bFlags & 4) != 0) m.w16(sym + 0x47, m.u16(sym + 0x47) | 1);
                if (nameP == 0) {
                    long n = m.T(0xf708);
                    m.w32(t + 0xf708, n + 1);
                    m.w32(sym + 0x43, n);
                } else {
                    m.w32(sym + 4, nameP);
                }
                PutSym(symtab, sym);
                continue;
            }

            if (tag is 1 or 2 or 0x1a) {
                long sym = m.alloc(tag == 2 ? 0x70 : 0x68);
                byte b0 = U8();
                m.w8(sym + 0x34, 1);
                m.w8(sym + 0x63, b0);
                uint key = KeyRead();
                m.w32(sym + 0x28, key);
                m.w8(sym + 0x36, 0x10);
                m.w32(sym + 8, mod);

                long nameP = 0;
                if (tag == 0x1a) {
                    m.w8(sym + 0x40, m.u8(sym + 0x40) | 1);
                    m.w8(sym + 0x35, 0x26);
                    uint pt = PrimTypeRead();
                    ApplyPrimType(m, sym, pt);
                    m.w8(sym + 0x3f, (m.u8(sym + 0x3f) & 0xf3) | 2);
                    m.w32(sym + 0x3b, (m.u32(sym + 0x3b) & ~0x160L) | 0x80);
                } else {
                    m.w8(sym + 0x35, U8());
                    nameP = ReadCString();
                    uint pt = PrimTypeRead();
                    ApplyPrimType(m, sym, pt);
                    U8(); // skip 1 byte
                    byte stor = U8();
                    byte link = U8();
                    m.w8(sym + 0x3f, (m.u8(sym + 0x3f) & ~0xeL) | (((long)stor << 1) & 0xe));
                    m.w32(sym + 0x3b, (m.u32(sym + 0x3b) & ~0x1e0L) | (((long)link << 5) & 0x1e0));
                }

                int sz = LoRead();
                m.w32(sym + 0x1c, sz);
                uint fl20 = KeyRead();
                m.w32(sym + 0x20, fl20);

                // Normalize +0x3b bits 5..8
                long b3b = m.u32(sym + 0x3b);
                long lk = (b3b >> 5) & 0xf;
                if (lk is 6 or 7) b3b = (b3b & ~0x1c0L) | 0x220;
                else if (lk == 9) b3b = (b3b & ~0x180L) | 0x260;
                else if (lk == 8) b3b = (b3b & ~0x1a0L) | 0x440;
                m.w32(sym + 0x3b, b3b);

                if ((fl20 & 0x200) != 0) {
                    uint segKey = KeyRead();
                    m.w32(sym + 0xc, SymLookGlobal(segKey));
                }
                if (m.u32(mod + 0x354) != 0) {
                    int ext = LoRead();
                    if ((ext & 2) != 0 && (KeyRead() & 0xf) == 1) TiSkip();
                }
                int typeIdx = m.glob(0x103ea444) == 0 ? ShRead() : LoRead(); // _LongTypeIndex
                m.w32(sym + 0x2c, typeIdx);

                if ((fl20 & 0x2000000) != 0) throw new NotImplementedException("readsym 10124930: ReadCorSig");
                if ((fl20 & 0x200000) != 0) m.w32(sym + 0x4d, LoRead());
                if (tag == 2) {
                    int l = LoRead();
                    if (l != 0) { m.w8(sym + 0x3f, m.u8(sym + 0x3f) | 0x20); m.w32(sym + 0x68, l); }
                }
                if (nameP != 0) m.w32(sym + 4, nameP);

                if ((fl20 & 0x400000) != 0) KeyRead();
                if (m.glob(0x103ea434) != 0 && (fl20 & 0x80) != 0) {
                    int n = m.glob(0x103ea440) == 0 ? ShRead() : LoRead();
                    for (int i = 0; i < n; i++) { KeyRead(); ShRead(); }
                }

                // getsym post-processing (10123ee0 lines 251-470)
                if (m.u32(sym + 0xc) == 0) {
                    long stor = (m.u8(sym + 0x3f) >> 1) & 7;
                    if (stor == 2) {
                        long u = (m.u32(sym + 0x3b) >> 5) & 0xf;
                        if (u is 1 or 4) {
                            if ((fl20 & 0x480) == 0) m.w8(sym + 0x3f, (m.u8(sym + 0x3f) & 0xfd) | 0xc);
                            else m.w8(sym + 0x3f, (m.u8(sym + 0x3f) & 0xf5) | 4);
                        }
                    }
                }
                m.w8(sym + 0x3f, m.u8(sym + 0x3f) & 0xef);

                // Vector type normalization (kind 0xd -> 0x11..0x16, 10123ee0 lines 272-300)
                long cur3b = m.u32(sym + 0x3b);
                if ((cur3b & 0x1f) == 0xd) {
                    int curSz = (int)m.i32(sym + 0x1c);
                    if (curSz is >= 0 and < 64) {
                        byte vCase = (byte)m.u8(m.at(0x102b0fe7) + curSz);
                        switch (vCase) {
                            case 1: m.w32(sym + 0x1c, 0x10); m.w32(sym + 0x3b, (cur3b & ~0x1fL) | 0x13); break;
                            case 2: m.w32(sym + 0x1c, 0x10); m.w32(sym + 0x3b, (cur3b & ~0x1fL) | 0x12); break;
                            case 3: m.w32(sym + 0x1c, 0x10); m.w32(sym + 0x3b, (cur3b & ~0x1fL) | 0x11); break;
                            case 4: m.w32(sym + 0x1c, 0x20); m.w32(sym + 0x3b, (cur3b & ~0x1fL) | 0x14); break;
                            case 5: m.w32(sym + 0x1c, 0x20); m.w32(sym + 0x3b, (cur3b & ~0x1fL) | 0x16); break;
                            case 6: m.w32(sym + 0x1c, 0x20); m.w32(sym + 0x3b, (cur3b & ~0x1fL) | 0x15); break;
                        }
                    }
                }

                // Oversized/odd-sized by-value struct parameter -> passed by hidden pointer (10123ee0 lines 301-319)
                long stor2 = (m.u8(sym + 0x3f) >> 1) & 7;
                if (stor2 == 3 && m.T(0x123f4) == 0) {
                    int ps = (int)m.i32(sym + 0x1c);
                    if (ps > 8 || ps < 1 || (ps & (ps - 1)) != 0) {
                        m.w32(sym + 0x20, m.u32(sym + 0x20) | 8);
                        m.w32(sym + 0x1c, 8);
                        m.w32(sym + 0x3b, (m.u32(sym + 0x3b) & ~0x1cL) | 3);
                    }
                }

                long inserted = PutSym(symtab, sym);
                GSShadowPtrParams.MakeArrayPadIfNeeded(m, func, inserted);

                // Size-based alignment for locals (stor2 == 1, _AlignmentInfo @ 0x103fa664)
                if (stor2 == 1 && ((m.u8(inserted + 0x42) >> 5) & 1) == 0 && m.glob(0x103fa664) != 0) {
                    int curAl = 1 << (int)(m.u8(inserted + 0x40) >> 4);
                    int ssz = (int)m.i32(inserted + 0x1c);
                    int newAl = ssz < 0x40 ? (ssz < 8 ? (curAl < 4 && ssz > 1 ? 4 : curAl) : (curAl < 8 ? 8 : curAl)) : (curAl < 0x10 ? 0x10 : curAl);
                    int exp = 0;
                    for (int v = newAl >> 1; v != 0; v >>= 1) exp++;
                    m.w8(inserted + 0x40, (m.u8(inserted + 0x40) & 0xf) | ((long)(uint)exp << 4));
                }

                // Parameter alignment (stor2 == 3)
                if (stor2 == 3) {
                    if (nameP != 0 && m.text(nameP, 8) == "this") thisFeSym = inserted;
                    long k5 = m.u32(inserted + 0x3b) & 0x1f;
                    uint alSz = k5 is 0xd or 0x11 or 0x12 ? (uint)m.u32(inserted + 0x1c) : (k5 is 0x14 or 0x15 or 0x16 ? 0x20u : 8u);
                    int exp = 0;
                    for (uint v = alSz >> 1; v != 0; v >>= 1) exp++;
                    m.w8(inserted + 0x40, (m.u8(inserted + 0x40) & 0xf) | ((long)(uint)exp << 4));
                }

                // Attach to current scope list (T+0x108bc)
                long sc = m.T(0x108bc);
                if (sc != 0) {
                    long node = m.alloc(8);
                    m.w32(node + 4, inserted);
                    m.w32(node, m.u32(sc));
                    m.w32(sc, node);
                }
                continue;
            }

            throw new NotImplementedException($"readsym 10124930: tag 0x{tag:x}");
        }
    }

    static void ApplyPrimType(Mem m, long sym, uint u) {
        byte b = (byte)(u & 0x1f);
        if ((u & 0x10) != 0) {
            b = (byte)(u & 0xf);
            m.w8(sym + 0x3f, m.u8(sym + 0x3f) | 0x40);
        }
        m.w32(sym + 0x3b, (m.u32(sym + 0x3b) & ~0x1fL) | b);
        if ((u & 0x40000) != 0) m.w8(sym + 0x3f, m.u8(sym + 0x3f) | 1);
        if ((u & 0x10000) != 0) {
            m.w8(sym + 0x42, m.u8(sym + 0x42) | 0x20);
            m.w32(m.tls + 0x1240c, 1);
        }
        byte al = (byte)((((u >> 9) & 0xf) - 1) & 0xf);
        m.w8(sym + 0x40, (m.u8(sym + 0x40) & 0xf) | ((long)al << 4));
        m.w8(sym + 0x42, (m.u8(sym + 0x42) & ~0x1eL) | (((long)al << 1) & 0x1e));
    }

    // -------------------------------------------------------------------------
    // RemoveBESyms (1018e810): free BE symbols belonging to a rejected inlinee
    // -------------------------------------------------------------------------
    public static void RemoveBESyms(Mem m, long calleeFunc, int depth) {
        long head = m.u32(m.u32(m.u32(calleeFunc + 8)) + 0x1c);
        for (Tu x = m.tu(head); !x.no; x = x.next) {
            if (!x.instr) continue;
            foreach (var d in x.dsts()) {
                if (d.kind is 1 or 2) TryFreeBe(m, d.sym, depth);
            }
            foreach (var s in x.srcs()) {
                if (s.kind is 2 or 3) TryFreeBe(m, s.sym, depth);
            }
        }
    }

    static void TryFreeBe(Mem m, Sy s, int depth) {
        if (s.no) return;
        long cls = s.cls;
        if (cls is not (3 or 4 or 5 or 6)) return;
        Sy b = s.@base.no ? s : s.@base;
        long d = m.i32(b.p + 0x44);
        if (d == 0 || depth < d) m.free(b);
    }
}
