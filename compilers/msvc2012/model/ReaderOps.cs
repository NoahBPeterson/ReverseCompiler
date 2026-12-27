using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Chapter 02 operations: RdrBinaryOp, RdrUnaryOp, RdrCompareOps, RdrGetCondCode, RdrAssign, RdrOpField, RdrOpIndex, RdrSetUnionAccess, RdrEntry, RdrReturn, RdrPragma (02.1, 02.3, 02.4, 02.5).</summary>
public static class ReaderOps {
    public static int InvertCC(int cc) => cc switch { 1 => 2, 2 => 1, 3 => 6, 4 => 5, 5 => 4, 6 => 3, _ => cc };

    /// <summary>RdrBinaryOp 10148f10 (02.3.1).</summary>
    public static void BinaryOp(RdrCtx ctx, long op, IlNode node, bool noFold = false) {
        var (e, l, r) = ctx.TopStackMerge();
        var m = ctx.m;
        long type;
        if (op is 0x530 or 0x537) {
            type = l.type;
        } else if (op == 0x53d) {
            long ta = ctx.TypeAryth(l.type, r.type);
            if ((ta >> 12 & 0x1f) is 3 or 4 || l.cls is 3 or 4 || r.cls is 3 or 4) ta = (2L << 12) | (ta & 0xfff);
            type = ta;
        } else {
            type = ctx.TypeAryth(l.type, r.type);
        }

        if (op is 0x530 or 0x537) {
            // Shifts: left converted to type (already same), right keeps its own type
        } else {
            l = ctx.AddCvts(e, l, type);
            r = ctx.AddCvts(e, r, type);
        }

        if (!noFold && l.kind == 7 && op is 0x52c or 0x52e or 0x531 or 0x532 or 0x533) {
            (l, r) = (r, l);
        }

        if (!noFold && r.kind == 7 && !IlStream.InKeptTree(node)) {
            long rv = r.val;
            int bits = (int)(type & 0xfff) * 8;
            long allOnes = bits >= 64 ? -1L : (1L << bits) - 1;
            bool isAllOnes = bits >= 64 ? rv == -1L : (rv & allOnes) == allOnes;
            bool identity =
                (op is 0x52e or 0x534 && rv == 1) ||
                (op == 0x531 && isAllOnes) ||
                (op is 0x532 or 0x52c or 0x52d or 0x530 or 0x537 or 0x533 && rv == 0);
            if (identity) {
                e.flags |= 0x80;
                e.Append(m.copy(l));
                return;
            }
            if (op == 0x532 && isAllOnes) {
                if (l.kind is 1 or 2 && !l.sym.def.no) ctx.RemoveNoEffect(e, l.sym.def);
                e.Append(m.copy(r));
                return;
            }
            if (op == 0x52c) {
                while (l.kind == 1 && !l.sym.def.no && l.sym.def.op == 0x52c && l.sym.def.type == type) {
                    var def = l.sym.def;
                    var s2 = def.src.next;
                    if (s2.no || s2.kind != 7) break;
                    long sum = unchecked(rv + s2.val);
                    r = m.num(type, sum);
                    rv = r.val;
                    var s1 = m.copy(def.src);
                    s1.fl &= ~0x40L;
                    if (e.last == def) e.RemoveLast(); else def.remove();
                    l = s1;
                }
            }
        }

        if (op == 0x53d) {
            // Compare instruction has operand type, destination temporary has CC type (0x9000)
            long ccType = 0x9000;
            var s = m.temp(ccType);
            var reg = m.reg(ccType, s);
            m.w32(reg.p + 0x28, s.p);
            var cmp = ctx.MakeIns(e, 0x53d, type, reg, l, r);
            s.def = cmp;
            return;
        }
        ctx.MakeTmp(e, op, type, l, r);
    }

    /// <summary>RdrUnaryOp 10164be0 (02.3.3).</summary>
    public static void UnaryOp(RdrCtx ctx, long op) {
        var e = ctx.stack.Peek();
        var a = ctx.TopStackDst(e);
        long t = ctx.TypeAryth(a.type, ctx.IntType);
        a = ctx.AddCvts(e, a, t);
        ctx.MakeTmp(e, op, t, a);
    }

    /// <summary>RdrCompareOps 10194c90 (02.3.4).</summary>
    public static void CompareOp(RdrCtx ctx, int op, IlNode node) {
        BinaryOp(ctx, 0x53d, node);
        var e = ctx.stack.Peek();
        int cc = op switch {
            0x1f => 2, // == -> false when !=
            0x20 => 1, // != -> false when ==
            0x21 => 4, // <= -> false when >
            0x22 => 6, // <  -> false when >=
            0x23 => 3, // >= -> false when <
            0x24 => 5, // >  -> false when <=
            _ => throw new Exception($"CompareOp: 0x{op:x}"),
        };
        var dst = e.last.dst;
        dst.fl = (dst.fl & ~(0xfL << 14)) | ((long)cc << 14);
    }

    /// <summary>RdrGetCondCode 1008c880 (02.3.4): ensure top entry is a compare and return (cc, invertedBit).</summary>
    public static (int cc, bool inv) GetCondCode(RdrCtx ctx, IlNode node) {
        var e = ctx.stack.Peek();
        if (!e.Empty && e.last.op == 0x53d) {
            var dst = e.last.dst;
            int cc = (int)(dst.fl >> 14 & 0xf);
            bool inv = (dst.fl & 1) != 0;
            return (cc, inv);
        }
        if (!e.Empty && e.last.kind == 1 && !e.last.sym.def.no && e.last.sym.def.op == 0x53d) {
            // in the compiler the leaf on the list IS the compare's own result unless it was copied with a condition of its own (an assume); here it is always a copy
            var dst = (e.last.fl >> 14 & 0xf) != 0 ? e.last : e.last.sym.def.dst;
            int cc = (int)(dst.fl >> 14 & 0xf);
            bool inv = (dst.fl & 1) != 0;
            return (cc, inv);
        }
        var a = ctx.TopStackDst(e, allowCond: true);
        Tu zero = a.cls == 5 ? ctx.FloatConst(0.0, (int)a.size, a.type) : ctx.m.num(ctx.IntType, 0);
        ctx.PushLeaf(zero);
        ctx.stack.Pop(); // put a back first
        e.Append(a);
        ctx.PushLeaf(zero);
        BinaryOp(ctx, 0x53d, node);
        var ne = ctx.stack.Peek();
        var nd = ne.last.dst;
        nd.fl = (nd.fl & ~(0xfL << 14)) | (1L << 14);
        return (1, false);
    }

    /// <summary>RdrAssign 100a6be0 (02.3.5).</summary>
    public static void Assign(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        long t = node.type;
        long cls = t >> 12 & 0x1f;
        long sz = cls is 6 or 7 ? node.size : (t & 0xfff);
        if (cls is 6 or 7 && sz >= 4096)
            throw new NotImplementedException("RdrAssign: RdrMemcpy >= 4096");

        var valE = ctx.stack.Pop();
        var tgtE = ctx.stack.Pop();
        if ((tgtE.flags & 4) != 0) {
            BitAssign(ctx, tgtE, valE, node);
            return;
        }

        var val = ctx.TopStackDst(valE);
        if (cls is 6 or 7 && val.kind == 6) {
            var mv = ctx.MakeTmpMb(valE, 0x525, t, sz, val);
            val = m.copy(mv.dst);
        }

        var tgtAddr = ctx.TopStackDst(tgtE);
        var tgt = ctx.Extract(tgtE, tgtAddr, t, sz, node.flags, node.align);

        // Merge: value list first, then target list; pre: val, tgt; post: tgt, val (02.3.5 point 4)
        valE.AppendList(tgtE);
        valE.pre.AddRange(tgtE.pre);
        var combinedPost = new List<TupEntry>(tgtE.post);
        combinedPost.AddRange(valE.post);
        valE.post.Clear();
        valE.post.AddRange(combinedPost);

        if (cls is 6 or 7) {
            var c = ctx.MakeIns(valE, 0x525, t, tgt, val);
            c.kind = 0xd;
        } else {
            val = ctx.AddCvts(valE, val, t);
            ctx.MakeIns(valE, 0x510, t, tgt, val);
        }
        valE.flags |= 0x20;
        if (tgt.kind is not (2 or 7 or 8) && (val.kind is 7 or 8 || (val.kind == 2 && !val.isvolatile && val.sym.def.no && (val.sym.bb & 2) == 0))) {      // the end of RdrAssign 100a6be0
            valE.flags &= ~0x20;
            valE.Append(m.copy(val));
        }
        ctx.stack.Push(valE);
    }

    /// <summary>RdrOpField 100b86e0 (02.3.8).</summary>
    public static void OpField(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        var offE = ctx.stack.Pop();
        var baseE = ctx.stack.Pop();
        var off = ctx.TopStackDst(offE);
        var b = ctx.TopStackDst(baseE);
        if (b.cls is 6 or 7) b = ctx.Unextract(baseE, b);
        if (b.kind == 3 && off.kind == 7) {
            var eq = m.part(b.sym, off.val, 0x6000, 0);
            var da = ctx.DataAddr(eq);
            if ((node.flags & 0x4000) != 0) da.fl |= 0x40000;
            baseE.AppendList(offE);
            baseE.Append(da);
            ctx.stack.Push(baseE);
            return;
        }
        baseE.Append(b);
        offE.Append(off);
        ctx.stack.Push(baseE);
        ctx.stack.Push(offE);
        BinaryOp(ctx, 0x52c, node, noFold: true);
        var res = ctx.stack.Peek();
        if (!res.Empty && res.last.op == 0x52c) {
            // Set m1e (0x1e) on the offset constant operand (100b86e0 line 78)
            var s1 = res.last.src;
            var s2 = s1.next;
            var cOp = s1.kind == 7 && s1.val == off.val ? s1 : s2;
            if (!cOp.no && cOp.kind == 7) cOp.cc = (cOp.cc & ~0x1fL) | 0x1e;
        }
        if ((node.flags & 0x4000) != 0 && !res.Empty) UnionAccess(m, res.last);
    }

    /// <summary>RdrSetUnionAccess 100b8920: the mark 0x40000 on an address that leads into a union. A variable (alone, or with a constant
    /// added) gets the union bit of its own record; every other operand and every other instruction's result gets the mark.</summary>
    public static void UnionAccess(Mem m, Tu x) {
        long record(Tu o) => o.kind == 2 && m.u32(o.sym.@base.p + 4) != 0 ? m.u32(o.sym.p + 4) : 0;
        Tu at = x; long fe;
        if (!x.instr) fe = record(x);
        else {
            at = x.dst;
            if (at.no) return;
            Tu a = x.src, b = a.no ? a : a.next;
            fe = x.op != 0x52c || b.no ? 0 : b.kind == 7 && record(a) != 0 ? record(a) : a.kind == 7 ? record(b) : 0;
        }
        at.fl = fe == 0 ? at.fl | 0x40000 : (at.fl & ~0x40000L) | ((m.u8(fe + 0x3f) & 0x40L) << 12);
    }

    /// <summary>RdrOpIndex 10176030 (02.3.8).</summary>
    public static void OpIndex(RdrCtx ctx, IlNode node) {
        // Mark the scale constant of the index product with m31 (0x1f): first constant (element size) takes priority
        var idxE = ctx.stack.Peek();
        if (!idxE.Empty && idxE.last.op == 0x52e) {
            var s1 = idxE.last.src;
            var s2 = s1.next;
            if (!s1.no && s1.kind == 7) s1.cc = (s1.cc & ~0x1fL) | 0x1f;
            else if (!s2.no && s2.kind == 7) s2.cc = (s2.cc & ~0x1fL) | 0x1f;
        }
        BinaryOp(ctx, 0x52c, node);
    }

    /// <summary>RdrBitAccess 101a3390 (02.3.10): read a bit field from its storage unit.</summary>
    public static void BitAccess(RdrCtx ctx, TupEntry e) {
        var m = ctx.m;
        e.flags &= ~(4 | 0x100);
        long width = e.extra[0].val;
        long pos = e.extra[1].val;
        e.extra.Clear();
        var word = ctx.TopStackDst(e);
        long t = word.type;
        long cls = t >> 12 & 0x1f;
        int bits = (int)(t & 0xfff) * 8;
        if (cls == 1) {
            // Signed: shl(bits - pos - width), then shr(bits - width), both always
            var shl = ctx.MakeTmp(e, 0x530, t, word, m.num(ctx.IntType, bits - pos - width));
            var shr = ctx.MakeTmp(e, 0x537, t, m.copy(shl.dst), m.num(ctx.IntType, bits - width));
            _ = shr;
        } else {
            // Unsigned: shr(pos) if pos != 0, then and((1 << width) - 1) always
            Tu cur = word;
            if (pos != 0) {
                var shr = ctx.MakeTmp(e, 0x537, t, cur, m.num(ctx.IntType, pos));
                cur = m.copy(shr.dst);
            }
            long mask = width >= 64 ? -1L : (1L << (int)width) - 1;
            ctx.MakeTmp(e, 0x531, t, cur, m.num(t, mask));
        }
    }

    /// <summary>RdrTopStackHoistCalls 10176650 + SduHoistTuple 1015d730: hoist call tuples inside an expression tree to comp vars.</summary>
    static void HoistCalls(RdrCtx ctx, TupEntry e, Tu x) {
        if (x.no) return;
        if (x.leaf) {
            if (x.kind is 1 or 2 && !x.sym.def.no) HoistCalls(ctx, e, x.sym.def);
            return;
        }
        if (x.kind == 0xe) {
            var m = ctx.m;
            if (!x.dst.no) {
                Tu oldDst = x.dst;
                long cls = (x.type >> 12) & 0x1f;
                Tu newDst;
                if (cls is 6 or 7) {
                    var lv = ctx.MakeLocalVar(x.type, x.type & 0xfff);
                    newDst = ctx.SymLeaf(lv);
                } else {
                    Sy s = m.temp(oldDst.type);
                    s.bb |= 4;
                    newDst = m.make(2, 0x4fc, oldDst.type);
                    newDst.sym = s;
                }
                Tu useIns = x.user(out Tu useLeaf);
                if (useLeaf.no) {
                    var v = oldDst.sym;
                    for (var t = x.next; !t.no; t = t.next) {
                        if (t.leaf && t.kind is 1 or 2 && (t.sym == v || t.sym.@base == v.@base && t.sym.off < v.off + v.size && v.off < t.sym.off + t.sym.size)) {
                            useLeaf = t;
                            break;
                        }
                    }
                }
                x.replaceDst(oldDst, newDst);
                Tu rep = m.use(newDst);
                if (!useLeaf.no) {
                    rep.sym = m.part(rep.sym, 0, useLeaf.type, useLeaf.size);
                    rep.type = useLeaf.type;
                    if (useIns.no) {
                        rep.before(useLeaf);
                        if (e.last == useLeaf) e.last = rep;
                        useLeaf.remove();
                    } else {
                        useIns.replace(useLeaf, rep);
                    }
                }
            }
            if (e.last == x && !x.dst.no) {
                Tu leaf = m.use(x.dst);
                leaf.after(x);
                e.last = leaf;
            } else {
                var tail = x;
                while (!tail.next.no) tail = tail.next;
                e.last = tail;
            }
            return;
        }
        foreach (var s in x.srcs().ToList()) {
            if (s.kind is 1 or 2 && !s.sym.def.no) HoistCalls(ctx, e, s.sym.def);
        }
    }

    /// <summary>RdrBitAssign 10176200 (02.3.10): write value into bit field storage unit.</summary>
    public static void BitAssign(RdrCtx ctx, TupEntry tgtE, TupEntry valE, IlNode node) {
        var m = ctx.m;
        if (!valE.Empty) HoistCalls(ctx, valE, valE.last);
        bool sized = (tgtE.flags & 0x100) != 0;
        tgtE.flags &= ~(4 | 0x100);
        long width = tgtE.extra[0].val;
        long pos = tgtE.extra[1].val;
        tgtE.extra.Clear();

        long t = node.type;
        long cls = t >> 12 & 0x1f;
        long sz = t & 0xfff;
        var val = ctx.TopStackDst(valE);
        val = ctx.AddCvts(valE, val, t);

        // Regen target address: original `tgtE` reads the word, regenerated `writeE` writes it back (RdrBitAssign 10176200)
        var writeE = ReaderCalls.RegenTupVal(ctx, tgtE);
        var readAddr = ctx.TopStackDst(tgtE);
        var readWord = ctx.Extract(tgtE, readAddr, t, sz, node.flags, node.align);
        var writeAddr = ctx.TopStackDst(writeE);
        var writeWord = ctx.Extract(writeE, writeAddr, t, sz, node.flags, node.align);

        // Merge: valE, tgtE (writeE goes right before the final store)
        valE.AppendList(tgtE);
        valE.pre.AddRange(tgtE.pre);
        valE.pre.AddRange(writeE.pre);

        long mask = width >= 64 ? -1L : (1L << (int)width) - 1;
        long shiftedMask = mask << (int)pos;
        Tu newWord;
        if (val.kind == 7) {
            long cv = val.val & mask;
            if (cv == 0) {
                newWord = m.copy(ctx.MakeTmp(valE, 0x531, t, readWord, m.num(t, ~shiftedMask)).dst);
            } else if (cv == mask) {
                newWord = m.copy(ctx.MakeTmp(valE, 0x532, t, readWord, m.num(t, shiftedMask)).dst);
            } else {
                var cleared = ctx.MakeTmp(valE, 0x531, t, readWord, m.num(t, ~shiftedMask));
                newWord = m.copy(ctx.MakeTmp(valE, 0x532, t, m.copy(cleared.dst), m.num(t, cv << (int)pos)).dst);
            }
        } else {
            Tu bitsVal = val;
            if (!(cls == 2 && sized)) {
                bitsVal = m.copy(ctx.MakeTmp(valE, 0x531, t, bitsVal, m.num(t, mask)).dst);
            }
            if (pos != 0) {
                bitsVal = m.copy(ctx.MakeTmp(valE, 0x530, t, bitsVal, m.num(ctx.IntType, pos)).dst);
            }
            var cleared = ctx.MakeTmp(valE, 0x531, t, readWord, m.num(t, ~shiftedMask));
            newWord = m.copy(ctx.MakeTmp(valE, 0x532, t, m.copy(cleared.dst), bitsVal).dst);
        }
        valE.AppendList(writeE);
        ctx.MakeIns(valE, 0x510, t, writeWord, newWord);
        valE.flags |= 0x20;
        ctx.stack.Push(valE);
    }

    /// <summary>RdrEntry 100bed50 + FUN_100bee40 (02.1.5): pop function symbol (and optional 0x99 this), read 0x2d parameter nodes until 0x4c, emit ENTRY 0x592.</summary>
    public static void Entry(RdrCtx ctx) {
        var m = ctx.m;
        long pend = ctx.pendingObj;
        ctx.pendingObj = 0;
        // a member function: the entry on top holds `this`, which goes in front of all parameters (100bef86)
        Tu self = m.tu(0);
        if (pend != 0 && ctx.stack.Count > 0) { var o = ctx.stack.Pop(); self = o.head.next; if (!self.no) { self.prev = m.tu(0); self.next = m.tu(0); } }
        if (ctx.stack.Count > 0) ctx.stack.Pop(); // function's own CODEADDR symbol
        var ent = m.make(0x17, 0x592, 0);
        ent.line = m.line;
        m.w32(ent.p + 0x28, ctx.func);
        // Read 0x2d parameter nodes until 0x4c (end of list); stream has last param first -> prepend to get source order
        Tu firstParam = m.tu(0);
        while (true) {
            var pn = ctx.stream.Next();
            if (pn is null || pn.op == 0x4c) break;
            if (pn.op == 0x2d) {
                var sy = ctx.UserVar(pn.sym);
                var p = m.use(ctx.SymLeaf(sy));
                p.next = firstParam;
                firstParam = p;
            } else if (pn.op == 0x4f) {
                Pragma(ctx, pn);
            } else {
                throw new NotImplementedException($"RdrEntry: unexpected op 0x{pn.op:x}");
            }
        }
        // Check MscHasStructParam 100be590 (02.1.5): struct returned in memory gets a hidden parameter (func + 4)
        long fnSym = m.u32(ctx.func);
        long retKind = m.u16(fnSym + 0x3b) & 0x1f;
        long retSz = m.u32(fnSym + 0x44);
        if (retKind == 6 && retSz is not (1 or 2 or 4 or 8)) {
            var hiddenFe = Moves.name(m, 3, 8);
            var hiddenSy = ctx.UserVar(hiddenFe);
            hiddenSy.cls = 5;
            hiddenSy.type = ctx.PtrType;
            hiddenSy.size = 8;
            // 100bf06b: only the function's record knows it, the list of parameters does not
            m.w32(ctx.func + 4, hiddenFe); m.w8(hiddenFe + 0x63, 1); m.w32(hiddenFe + 0x20, m.u32(hiddenFe + 0x20) & ~0x2000L);
        }
        if (!self.no) { self.next = firstParam; firstParam = self; self.fl |= 0x40; self.sym.b9 |= 1; }
        m.w32(ent.p + 0x2c, firstParam.p);
        ctx.EmitOut(ent);
    }

    /// <summary>RdrReturn 100bce90 (02.5.4).</summary>
    public static void Return(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        if (node.type == ctx.VoidType || ctx.stack.Count == 0) {
            var e = ctx.PushNew();
            var r = m.make(0xf, 0x528, ctx.VoidType);
            r.bd = 1;
            r.line = m.line;
            e.Append(r);
            return;
        }
        var top = ctx.stack.Peek();
        var v = ctx.TopStackDst(top);
        long retParamFe = m.u32(ctx.func + 4);
        long cls = node.type >> 12 & 0x1f;
        long sz = cls is 6 or 7 ? node.size : (node.type & 0xfff);
        if (retParamFe != 0 && cls is 6 or 7 && sz is not (1 or 2 or 4 or 8)) {
            var retSy = ctx.UserVar(retParamFe);
            var retLeaf = ctx.SymLeaf(retSy, ctx.PtrType);
            var dstMem = ctx.Extract(top, retLeaf, node.type, sz, 0, node.align);
            var cp = ctx.MakeIns(top, 0x525, node.type, dstMem, v);
            cp.kind = 0xd;
            ctx.MakeNoDst(top, 0xf, 0x528, ctx.PtrType, m.copy(retLeaf));
            return;
        }
        v = ctx.AddCvts(top, v, node.type);
        var ret = ctx.MakeNoDst(top, 0xf, 0x528, node.type, v);
        _ = ret;
    }

    /// <summary>RdrPragma 100bdf30 (02.1.4).</summary>
    public static void Pragma(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        int pk = (int)(byte)node.extra;
        switch (pk) {
            case 0x01:
            case 0x24: {
                Lines.at(m, ctx.func, node.val);
                break;
            }
            case 0x20: {
                var p = Moves.pragma(m, 0x59a, node.val);
                p.line = m.line;
                ctx.EmitOut(p);
                break;
            }
            case 0x0f:
            case 0x10: {
                var p = Moves.pragma(m, pk == 0x0f ? 0x598 : 0x599, 0);
                p.line = m.line;
                ctx.EmitOut(p);
                break;
            }
            case 0x1f: // MscProcessPragstat: bit 21 -> +0xdcf4 (optimizing), bit 23 -> +0xdd08 (for speed)
                m.w32(ctx.func + 0x20, node.val & 0xffffffffL);
                if (m.T(0xdd30) != 0) break;          // the body of an inlined function: its switches count for itself only
                m.w32(m.tls + 0xdcf4, (node.val >> 21) & 1);
                m.w32(m.tls + 0xdd00, ((node.val >> 21) & 1) == 0 ? 1 : 0);
                m.w32(m.tls + 0xdd08, (node.val >> 23) & 1);
                break;
            case 0x23:
            case 0x33:
            case 0x32:
            case 0x28:
                break;
            default:
                break;
        }
    }

    /// <summary>RdrOpName + FUN_100a7f30 (0x26, 0xba, 0xb9): address of a name, dllimport/indirect deref, and RdrTLSAccess (101e2430).</summary>
    public static void OpName(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        long fe = node.sym;
        int feCls = (int)m.u8(fe + 0x34);
        bool isDllImport = (m.u32(fe + 0x3b) & 0x400) != 0;
        bool isTls = feCls == 1 && (m.u32(fe + 0x20) & 0x1000) != 0;
        TupEntry e;
        if (feCls == 3) {
            ctx.PushLeaf(ctx.CodeAddr(fe));
            return;
        }
        if (feCls == 4) {
            if (isDllImport && (m.u8(m.T(0x850) + 0x398) & 2) == 0) {
                var sy = ctx.UserVar(fe);
                var da = m.make(3, 0x4fd, ctx.PtrType);
                da.sym = sy;
                e = ctx.PushLeaf(da);
                var ex = ctx.Extract(e, ctx.TopStackDst(e), ctx.PtrType, 8, 0, 0);
                e.Append(ex);
                return;
            }
            ctx.PushLeaf(ctx.CodeAddr(fe));
            return;
        }
        var v = ctx.UserVar(fe);
        var addr = ctx.DataAddr(v);
        if (isTls) addr.type = 0x2004; // uint32 TLS offset
        e = ctx.PushLeaf(addr);
        if (feCls == 1 && isDllImport) {
            var ex = ctx.Extract(e, ctx.TopStackDst(e), ctx.PtrType, 8, 0, 0);
            e.Append(ex);
        }
        if (feCls == 1 && (m.u32(fe + 0x20) & 8) != 0) {
            var ex = ctx.Extract(e, ctx.TopStackDst(e), ctx.PtrType, 8, 0, 0);
            e.Append(ex);
        }
        if (isTls) {
            TLSAccess(ctx, e);
        }
    }

    /// <summary>RdrTLSAccess (101e2430) + MdmGetTlsArrayBase (10252ff0).</summary>
    static void TLSAccess(RdrCtx ctx, TupEntry e) {
        var m = ctx.m;
        if ((m.u8(m.T(0x850) + 0x398) & 2) != 0 && m.T(0x123f4) != 0) return;
        long ptrT = ctx.PtrType;
        var off = ctx.AddCvts(e, ctx.TopStackDst(e), ptrT);
        // libname("_tls_index", unsigned, 4): one record for the whole file, so an inlined body finds the same symbol
        var index = ctx.UserVar(m.entry("_tls_index", 2, 4)); index.b9 |= 4;
        var idxLeaf = ctx.SymLeaf(index, 0x2004);
        idxLeaf.fl |= 0x200;
        long genApp = m.glob(0x103e7818);
        Tu basePtr;
        if (genApp == 0) {
            var idxPtr = ctx.AddCvts(e, idxLeaf, ptrT);
            var scaled = ctx.MakeTmp(e, 0x52e, ptrT, idxPtr, m.num(ptrT, 8));
            var arrBase = ctx.MakeTmp(e, 0x553, ptrT);
            arrBase.kind = 0x12;
            m.w16(arrBase.p + 0x48, 0xb9e);
            var slot = ctx.MakeTmp(e, 0x52c, ptrT, m.copy(arrBase.dst), m.copy(scaled.dst));
            basePtr = m.copy(slot.dst);
        } else {
            var arrBase = ctx.MakeTmp(e, 0x553, ptrT);
            arrBase.kind = 0x12;
            m.w16(arrBase.p + 0x48, 0xb9f);
            basePtr = m.copy(arrBase.dst);
        }
        var tlsBase = m.ea(6, 0x4fe, ptrT, null, basePtr, m.tu(0), 0, 1);
        tlsBase.fl |= 0x200;
        ctx.MakeTmp(e, 0x52c, ptrT, tlsBase, off);
    }

    /// <summary>RdrOpPushState 10113550 (op 0x5c): EH state push / destructor registration.</summary>
    public static void OpPushState(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        var dtorE = ctx.stack.Pop();
        m.w32(ctx.func + 0xe4, m.u32(ctx.func + 0xe4) | 0x1000000);
        var ex = ctx.Except(0x579, record: true);
        long aux = m.u32(ex.p + 0x3c);
        m.w32(aux + 8, node.extra);
        var blk = m.make(0x19, 0x591, 0);
        // every one of its lists goes through RdrTupStackGen 101137d0: a value nobody reads is taken off
        foreach (var l in dtorE.pre.Append(dtorE).Concat(dtorE.post)) if (!l.Empty) ctx.RemoveNoEffect(l, l.last);
        ctx.InsertPrelists(dtorE);
        ctx.AppendPostlists(dtorE);
        if (!dtorE.Empty) {
            var first = dtorE.head.next;
            blk.next = first;
            first.prev = blk;
            dtorE.head.next = m.tu(0);
            dtorE.last = dtorE.head;
            m.w32(aux, blk.p);
        } else {
            m.w32(aux, 0);
        }
        var objE = ctx.stack.Peek();
        var v = ctx.TopStackDst(objE);
        if ((v.fl & 0x40) != 0) v = m.copy(v);
        bool wasIndir = v.kind == 6;
        var src = wasIndir ? m.copy(v.@base) : v;
        ex.type = src.type;
        // RdrOpPushState: a state whose object is a managed pointer or none is counted by the call behind it
        if ((node.extra & 7) == 2 && ((src.bd & 0x80) != 0 || src.kind is 1 or 2 && !src.sym.def.no && ((src.sym.def.bd & 0x80) != 0 || (src.sym.def.src.bd & 0x80) != 0) || src.kind == 7 && src.val == 0)) m.w8(aux + 0x10, m.u8(aux + 0x10) | 1);
        var us = m.use(src);
        m.w32(ex.p + 0x30, us.p);
        var regS = m.temp(src.type);
        var regR = m.reg(src.type, regS);
        m.w32(regR.p + 0x28, regS.p);
        regR.fl |= 0x40;
        regS.def = ex;
        m.w32(ex.p + 0x34, regR.p);
        objE.Append(ex);
        if (wasIndir) {
            var exLeaf = ctx.Extract(objE, ctx.TopStackDst(objE), v.type, v.size, 0, 0);
            objE.Append(exLeaf);
        }
    }

    /// <summary>RdrOverflowcheck 101e2100 (op 0xbc): operator new[] size overflow check.</summary>
    public static void OverflowCheck(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        if (m.T(0x123f4) != 0) throw new NotImplementedException("RdrOverflowcheck 101e2100: managed code");
        ctx.stack.Pop();
        var e = ctx.stack.Peek(); if ((e.flags & 0x80) != 0) return;
        // RdrGetTuples 10129be0, node 0xbc: the sum or product becomes an intrinsic of its two operands and the number of its operation
        var d = ctx.TopStackDst(e).sym.def; long T = d.type; var a = m.copy(d.src); var b = m.copy(d.src.next);
        var x = ctx.MakeTmp(e, 0x50d, T, a); var y = ctx.MakeTmp(e, 0x50d, T, b); var z = ctx.MakeTmp(e, 0x50d, T, m.num(ctx.IntType, d.op));
        var r = ctx.MakeTmp(e, 0x553, T, m.copy(x.dst), m.copy(y.dst), m.copy(z.dst)); r.kind = 0x12; m.w16(r.p + 0x48, 0xbb6); d.remove();
    }
}
