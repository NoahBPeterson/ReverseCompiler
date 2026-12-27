using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>RdrFinalCleanup 100debc0 (02.6): post-pass over the first tuple list. Moves open expression trees behind intervening stores/calls, normalizes pointer types to signed/unsigned integers, tags pointer/float loads, transforms aggregate/vector call arguments (MdmTransformArgs 100dfda0), folds read-only initialized variables, marks address-taken symbols, and isolates volatile operands (RdrAddVolatileAssignment 101a9110).</summary>
public static class RdrFinalCleanup {
    /// <summary>RdrArgIsStringLiteral 101a9ba0: the address of a text of the file; width 1 or 2 = bytes of a character, 0 = any</summary>
    static bool literal(Mem m, Tu a, long width) {
        if (a.kind != 3 || (a.sym.bb & 0x80) == 0) return false; long fe = m.u32(a.sym.p + 4); if (fe == 0 || m.u8(fe + 0x34) != 1) return false;
        long sort = m.u8(fe + 0x35); if (sort != 0x25 && (sort != 0 || (m.u32(fe + 0x20) & 0x480) != 0x480)) return false;
        return width == 0 || (m.u32(fe + 0x68) == 2 ? width == 2 : width == 1);
    }

    public const long at = 0x100debc0;
    public static long who(Mem m) => m.u32(m.arg[0]);
    public static long over(Mem m) => m.arg[1];

    public static void run(Mem m) => clean(m, m.arg[0], m.tu(m.arg[1]), m.arg[2], (int)m.arg[3]);

    static bool isDefTemp(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;

    static void markDerefed(Tu x) {
        foreach (var s in x.srcs()) if (s.kind == 2) s.sym.ba |= 8;
        foreach (var s in x.srcs()) if (isDefTemp(s)) walkDerefed(s.sym.def);
    }

    static void walkDerefed(Tu x) {
        foreach (var s in x.srcs()) if (s.kind == 2) s.sym.ba |= 8;
        foreach (var s in x.srcs()) if (isDefTemp(s)) walkDerefed(s.sym.def);
    }

    static void setAddrTaken(Sy s) {
        if (s.@base.part.no) { s.b9 |= 2; return; }
        if ((s.b9 & 2) != 0) return;
        for (var x = s.@base; !x.no; x = x.part) x.b9 |= 2;
    }

    static void setPtrClass(Tu a, long newCls) {
        a.type = (a.type & ~0x1ffffL) | (a.size & 0xfff) | (newCls << 12);
    }

    static void addVolatileAssign(Mem m, Tu x, Tu opnd, bool isSrc) {
        long op = x.op;
        if (op is 0x527 or 0x511) return;
        if (op is 0x525 or 0x510) {
            x.op = op == 0x525 ? 0x527 : 0x511;
            return;
        }
        long k = opnd.cls;
        if (!isSrc) {
            var r = m.reg(opnd.type, m.temp(opnd.type));
            m.w32(r.p + 0x28, r.sym.p);
            Tu store;
            if (k is 6 or 7) {
                store = m.ins(0x527, opnd.type, opnd, m.tu(0), r);
                store.kind = 0xd;
            } else {
                store = m.ins(0x511, opnd.type, opnd, m.tu(0), r);
            }
            store.after(x);
            r.sym.def = x;
            x.replaceDst(opnd, r);
        } else {
            Tu load;
            if (k is 6 or 7) {
                load = m.tmp(0x527, opnd.type, x, opnd);
                load.kind = 0xd;
            } else {
                load = m.tmp(0x511, opnd.type, x, opnd);
            }
            x.replace(opnd, load.dst);
        }
    }

    static Tu? findCopyInitValue(Mem m, Sy s, long type) {
        long f = m.u32(s.@base.p + 4);
        if (f == 0) return null;
        if (m.u8(f + 0x34) == 1 && (m.u8(f + 0x3f) >> 1 & 7) == 6)
            throw new NotImplementedException("GoptFindCopyInitValue: storage 6");
        long k = type >> 12 & 0x1f;
        bool whole = k is >= 1 and <= 4;
        if ((s.bb & 0x80) == 0 || !whole && k != 5) return null;
        long r = m.u32(f + 0x37);
        if (r == 0 || m.u32(r) != 0) return null;
        long want = s.off - s.@base.off, at = 0;
        for (r = m.u32(r + 4); r != 0; r = m.u32(r + 4)) {
            long n = m.u16(r + 0xc);
            switch (m.u32(r)) {
                case 1:
                    for (long i = m.i32(r + 0x1a); i > 0; i--, at += n) {
                        if (at > want || want + s.size > at + n) continue;
                        long p = (m.u32(r + 8) == 6 ? m.u32(r + 0xe) : r + 0xe) + want - at;
                        m.hit("RdrFinalCleanup: constant init");
                        if (whole) return m.num(type, m.i64(p));
                        var c = m.make(8, 0x4f9, type);
                        bool small = (type & 0xfff) == 4;
                        Num.real(c, small ? BitConverter.Int32BitsToSingle(unchecked((int)m.u32(p))) : BitConverter.Int64BitsToDouble(m.i64(p)));
                        m.w16(c.p + 0x2e, small ? 4 : 8);
                        return c;
                    }
                    break;
                case 2:
                    if (at == want && s.size == (sbyte)m.u8(r + 0x10))
                        throw new NotImplementedException("GoptFindCopyInitValue: address init");
                    at += (sbyte)m.u8(r + 0x10);
                    break;
                case 8: at += m.u32(r + 8); break;
                case 0x10: at += n; break;
                default: at += (sbyte)m.u8(r + 0x10); break;
            }
        }
        return null;
    }

    static void transformArgs(Mem m, long func, Tu call) {
        bool varargs = (m.u8(call.p + 0x40) >> 6 & 1) != 0;
        var a = call.src.no ? m.tu(0) : call.src.next;
        while (!a.no) {
            var nextA = a.next;
            if (isDefTemp(a)) {
                var def = a.sym.def;
                if (def.op is 0x50d or 0x524) {
                    long t = def.type;
                    long sz = t & 0xfff;
                    long cls = t >> 12 & 0x1f;
                    if (varargs && def.src.kind == 7 && sz == 4 && def.src.val == 0) {
                        m.hit("MdmTransformArgs: vararg 0 -> 8B");
                        long t8 = (cls << 12) | 8;
                        def.type = t8;
                        m.recast(def.src, t8);
                        m.recast(def.dst, t8);
                        m.w32(def.dst.p + 0x28, def.dst.sym.p);
                        m.recast(a, t8);
                        m.w32(a.p + 0x28, a.sym.p);
                    } else if (cls == 0xf || sz > 8 || sz == 0 || (sz & (sz - 1)) != 0) {
                        m.hit("MdmTransformArgs: by-ref struct/vec arg");
                        long align = 5; // log2(16) + 1
                        var srcOp = def.src;
                        if (srcOp.kind is 2 or 3 && (srcOp.sym.bb & 0x10) != 0) {
                            long sa = srcOp.sym.align;
                            if (sa > align) align = sa;
                        } else if (srcOp.kind == 6) {
                            long sa = m.u8(srcOp.p + 0x3c);
                            if (sa > align) align = sa;
                        }
                        // Create a local user variable (class 4) for the copied argument (newname 10090a00)
                        long fe = Moves.name(m, Moves.kind(t), sz, 0, align);
                        m.w8(fe + 0x43, 1);
                        var v = m.fresh(4);
                        m.w32(v.p + 4, fe);
                        Moves.stands(m, fe, v);
                        v.cls = 4;
                        v.@base = v;
                        v.type = t;
                        v.size = sz;
                        v.align = align;
                        v.bb |= 0x10;

                        long savedLine = m.line;
                        m.line = def.line;
                        if (def.line != 0) m.w32(m.tls + 0xdcb0, def.line + m.u32(func + 0x48));

                        var vSym = m.make(2, 0x4fc, t);
                        vSym.sym = v;
                        Tu copyIns;
                        if (cls is 6 or 7) {
                            copyIns = m.ins(0x525, t, vSym, def, srcOp);
                            copyIns.kind = 0xd;
                        } else {
                            copyIns = m.ins(0x510, t, vSym, def, srcOp);
                        }
                        var addr = m.make(3, 0x4fc, m.glob(0x103fa808));
                        addr.sym = v;
                        def.replace(srcOp, addr);
                        long ptrType = m.glob(0x103fa808);
                        def.type = ptrType;
                        if (def.op == 0x524) {
                            def.kind = 0xc;
                            def.op = 0x50d;
                        }
                        a.sym.type = ptrType;
                        a.sym.size = 8;
                        a.sym.bb |= 0x20;
                        a.type = ptrType;
                        def.dst.type = ptrType;
                        def.dst.kind = 1;
                        def.dst.op = 0x4fb;
                        m.w32(def.dst.p + 0x28, a.sym.p);
                        a.kind = 1;
                        a.op = 0x4fb;
                        m.w32(a.p + 0x28, a.sym.p);

                        if (m.T(0xdcf4) != 0) {
                            long scopeData = m.alloc(8);
                            m.w32(scopeData + 4, fe);
                            var pBegin = m.make(0x16, 0x598, 0);
                            m.w8(pBegin.p + 0x24, 1);
                            m.w32(pBegin.p + 0x28, scopeData);
                            var atPos = def.prev;
                            while (!atPos.no && atPos.op is not (0x598 or 0x599 or 0x591)) atPos = atPos.prev;
                            pBegin.after(atPos);

                            var pEnd = m.make(0x16, 0x599, 0);
                            m.w8(pEnd.p + 0x24, 1);
                            m.w32(pEnd.p + 0x28, scopeData);
                            var endPos = call.next;
                            var lastPos = call;
                            while (!endPos.no && endPos.op is not (0x599 or 0x598)) { lastPos = endPos; endPos = endPos.next; }
                            if (!endPos.no) pEnd.before(endPos); else pEnd.after(lastPos);
                        }
                        m.line = savedLine;
                    }
                }
            }
            a = nextA;
        }
    }

    internal static void clean(Mem m, long func, Tu head, long noIeeePtr, int depth) {
        bool nested = depth > 0;
        int open = 0;
        bool moving = false;
        long ptrVoid = m.glob(0x103ea4b8);
        long vec1 = m.glob(0x103e8184), vec2 = m.glob(0x103e8188), vec3 = m.glob(0x103e818c);

        for (var x = head; !x.no; ) {
            var next = x.next;
            if (!x.instr) {
                if (x.kind == 0x17) {
                    for (var p = m.tu(m.u32(x.p + 0x2c)); !p.no; p = p.next) {
                        long cls = p.cls;
                        if (cls is 3 or 4) {
                            var s = p.sym;
                            if ((m.u8(s.p + 0x38) & 1) == 0) { s.bb |= 0x20; s.ba |= 8; } else s.bb &= ~0x20L;
                            setPtrClass(p, cls == 4 ? 2 : 1);
                        } else if (cls is 0xc or 0xd or 0xe && p.size < 0x11) {
                            m.w32(func + 0xe8, m.u32(func + 0xe8) | 0x10);
                        } else if (p.type == vec1 || p.type == vec2) {
                            m.w32(func + 0xe8, m.u32(func + 0xe8) | 0x20);
                        } else if (p.type == vec3) {
                            throw new NotImplementedException("RdrFinalCleanup: entry vec3 102b4f26");
                        }
                        if ((p.sym.bb & 0x10) != 0 && p.sym.cls is >= 3 and <= 6) {
                            long al = 1L << (int)(p.sym.align - 1 & 63);
                            if (al > m.i32(m.tls + 0x108d8)) m.w32(m.tls + 0x108d8, al);
                        }
                    }
                }
                x = next;
                continue;
            }

            m.line = x.line;
            if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(func + 0x48));

            long defPtrType = 0x1004;
            if (m.T(0x123f4) == 0) {
                foreach (var s in x.srcs()) if (isDefTemp(s)) open--;
                bool hasDefDst = false;
                foreach (var d in x.dsts()) if (isDefTemp(d)) { open++; hasDefDst = true; }
                if (!hasDefDst) {
                    if (!moving) {
                        if (open > 0) moving = true;
                    } else {
                        if (x.kind == 0x11) {
                            if (!x.src.no && !x.src.next.no && isDefTemp(x.src.next)) {
                                m.hit("RdrFinalCleanup: move branch expr");
                                x.src.next.sym.def.front();
                            }
                        } else {
                            m.hit("RdrFinalCleanup: move expr");
                            x.front();
                        }
                        if (open == 0) moving = false;
                    }
                }
            }

            if (x.cls == 5 && noIeeePtr != 0) m.w32(noIeeePtr, 0);

            bool deleted = false;
            switch (x.op) {
                case 0x53d:
                    defPtrType = 0x2004;
                    break;
                case 0x545:
                    if (m.T(0x123f4) == 0) transformArgs(m, func, x);
                    break;
                case 0x54e:
                    if (nested) {
                        m.w32(x.p + 0x3c, 0);
                        x.unhook();
                        x.remove();
                        deleted = true;
                    } else if (!next.no) {
                        if (next.op == 0x546 && !x.prev.no && x.prev.op == 0x53d) {
                            m.hit("RdrFinalCleanup: dead branch after 0x54e");
                            m.unused(x.prev.dst);
                            next.unhook();
                            next.remove();
                            next = x.next;
                        } else if (next.kind == 0xf && !x.prev.no && x.prev.kind == 0xe && !x.prev.dst.no && isDefTemp(x.prev.dst)) {
                            throw new NotImplementedException("RdrFinalCleanup: 0x54e before return 102b48df");
                        }
                    }
                    break;
                case 0x555:
                case 0x58d:
                    clean(m, func, m.tu(m.u32(x.p + 0x3c)), noIeeePtr, depth + 1);
                    break;
                case 0x579:
                    clean(m, func, m.tu(m.u32(m.u32(x.p + 0x3c))), noIeeePtr, depth + 1);
                    break;
                case 0x57e: {
                    var p = x.prev;
                    while (!p.no && p.op != 0x598 && p.kind is not (0x19 or 0x1a or 0x11 or 0x13)) p = p.prev;
                    if (!p.no && p.op == 0x598) { p.remove(); p.after(x); }
                    break;
                }
            }

            if (deleted) { x = next; continue; }

            long xcls = x.cls;
            if (xcls == 4) defPtrType = 0x2004;
            if (xcls is 3 or 4) setPtrClass(x, defPtrType >> 12 & 0x1f);
            else if (xcls == 5 && !nested) m.w8(m.tls + 0xdcf0, 1);

            for (int side = 0; side < 2; side++) {
                var opList = (side == 0 ? x.srcs() : x.dsts()).ToList();
                foreach (var a in opList) {
                    long acls = a.cls;
                    if (acls is 3 or 4) {
                        long opPtr = defPtrType;
                        if ((x.kind == 0xe || x.op == 0x514) && a != x.dst) opPtr = 0x1004;
                        if (acls == 4) {
                            opPtr = (2L << 12) | (defPtrType & 0xfff);
                            if (a.kind == 7) a.val = m.num((2L << 12) | a.size, a.val).val;
                        }
                        if ((a.fl & 0x80) == 0) {
                            if (a.type == ptrVoid && a.kind == 7) {
                                a.type = (a.type & ~0x1ffffL) | (opPtr & 0x1ffffL);
                            } else {
                                setPtrClass(a, opPtr >> 12 & 0x1f);
                                if (a.kind is 1 or 2) {
                                    var s = a.sym;
                                    s.ba |= 8;
                                    if (!s.def.no && s.def.instr) markDerefed(s.def);
                                    long scls = s.type >> 12 & 0x1f;
                                    if (scls is 3 or 4) {
                                        s.type = a.type;
                                        if ((m.u8(s.p + 0x38) & 1) == 0) s.bb |= 0x20; else s.bb &= ~0x20L;
                                    } else if (s.type != a.type && !Leaves.compatible(m, s.type, a.type)) {
                                        a.sym = m.part(s, 0, a.type, a.size);
                                    }
                                }
                            }
                        } else {
                            setPtrClass(a, acls == 4 ? 2 : 1);
                            if (a.kind is 1 or 2) {
                                var s = a.sym;
                                s.ba |= 8;
                                if (!s.def.no && s.def.instr) markDerefed(s.def);
                                long scls = s.type >> 12 & 0x1f;
                                if (scls is 3 or 4) {
                                    s.type = a.type;
                                    if ((m.u8(s.p + 0x38) & 1) == 0) s.bb |= 0x20; else s.bb &= ~0x20L;
                                } else if (!Leaves.compatible(m, s.type, a.type)) {
                                    throw new NotImplementedException("RdrFinalCleanup: incompatible aux ptr sym 102b496d");
                                }
                            }
                        }
                        if (a.kind == 6 && ((a.bd & 0x80) != 0 || a.@base.no || (a.@base.fl & 0x40000) == 0)) {
                            a.aset = 1;
                        }
                    } else if (acls == 5) {
                        m.w32(func + 0xe4, m.u32(func + 0xe4) | 0x80);
                        if (a.kind == 6 && (a.@base.no || (a.@base.fl & 0x40000) == 0)) a.aset = 2;
                    } else if (acls is 0xc or 0xd or 0xe && a.size < 0x11) {
                        m.w32(func + 0xe8, m.u32(func + 0xe8) | 0x10);
                    } else if (a.type == vec1 || a.type == vec2) {
                        m.w32(func + 0xe8, m.u32(func + 0xe8) | 0x20);
                    } else if (a.type == vec3) {
                        throw new NotImplementedException("RdrFinalCleanup: operand vec3 102b4941");
                    }

                    if (a.kind is 2 or 3 && (a.sym.bb & 0x10) != 0 && a.sym.cls is >= 3 and <= 6) {
                        long al = 1L << (int)(a.sym.align - 1 & 63);
                        if (al > m.i32(m.tls + 0x108d8)) m.w32(m.tls + 0x108d8, al);
                    }

                    if (m.T(0xdcf4) != 0 && side == 0 && !nested && a.kind == 2 && (a.fl & 0x100) == 0 && (a.sym.bb & 0x80) != 0) {
                        var init = findCopyInitValue(m, a.sym, a.type);
                        if (init is not null) {
                            var rep = init;
                            if ((a.fl & 0x80) != 0) {
                                var mv = m.tmp(0x510, rep.type, x, rep);
                                rep = mv.dst;
                            }
                            if (!Leaves.compatible(m, a.type, rep.type)) {
                                var cv = m.tmp(0x514, a.type, x, rep);
                                rep = cv.dst;
                            }
                            x.replace(a, rep);
                        }
                    }
                }
            }

            if (x.op == 0x553) {
                long id = m.u16(x.p + 0x48);
                if (id is 0x65b or 0x65c) {
                    m.hit("RdrFinalCleanup: remove 0x65b/0x65c");
                    x.remove();
                    x = next;
                    continue;
                }
                if (id is 0x222 or 0x921 or 0xb9f)
                    throw new NotImplementedException($"RdrFinalCleanup: intrinsic 0x{id:x}");
                // RdrConstStrcmpIntrinsic 101a9b50 (strcmp, wcscmp) and RdrConstMemcmpIntrinsic 101a9ad0: known only when both texts are literals, or nothing is compared
                if (id is 0xa5 or 0xaa or 0x34d && m.T(0xdcec) != 0 && m.T(0x123f4) == 0) {
                    var given = x.srcs().Take(3).Select(a => a.sym.def.src).ToList(); long width = id == 0xaa ? 0 : id == 0xa5 ? 1 : 2;
                    if (id == 0xaa && given[2].kind == 7 && given[2].val == 0) throw new NotImplementedException("RdrConstMemcmpIntrinsic 101a9ad0: nothing to compare");
                    if ((id != 0xaa || given[2].kind == 7) && literal(m, given[0], width) && literal(m, given[1], width)) throw new NotImplementedException("comparison of two literals 102b42dd, 102b4233");
                }
            }

            foreach (var s in x.srcs()) {
                if (s.kind == 3 && x.op != 0x53d) setAddrTaken(s.sym);
            }

            foreach (var d in x.dsts().ToList()) {
                if (d.kind is 2 or 5 or 6 && (d.fl & 0x100) != 0) {
                    m.hit("RdrFinalCleanup: volatile dst");
                    addVolatileAssign(m, x, d, false);
                }
            }
            foreach (var s in x.srcs().ToList()) {
                if (s.kind is 2 or 5 or 6 && (s.fl & 0x100) != 0) {
                    m.hit("RdrFinalCleanup: volatile src");
                    addVolatileAssign(m, x, s, true);
                }
            }

            x = next;
        }

        if (!nested) {
            foreach (var s in m.symbols()) {
                if (s.cls == 0x10) continue;
                long scls = s.type >> 12 & 0x1f;
                if (scls is 3 or 4) {
                    s.type = (s.size & 0xfff) | (s.type & 0xfffe2000L) | 0x2000;
                    if ((m.u32(s.p + 0x38) & 1) == 0) { s.bb |= 0x20; s.ba |= 8; } else s.bb &= ~0x20L;
                }
            }
        }
    }
}
