using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Chapter 02: RdrRegenTupVal, SduReplicateDeftree, RdrEmitPostList, RdrOpEq, x++/x--, RdrFunction, RdrArgument (02.2.5, 02.2.8, 02.3.6-7, 02.5).</summary>
public static class ReaderCalls {
    /// <summary>cant_replicate 1008cce0 (02.2.5): true if tree has side effects, calls, volatile, or +0xb bit 1 variable.</summary>
    public static bool CantReplicate(Tu x) {
        if (x.effect(true)) return true;   // some intrinsics (the array of thread variables 0xb9e) are without effect
        foreach (var s in x.srcs()) {
            if (s.isvolatile) return true;
            if (s.kind == 2 && (s.sym.bb & 2) != 0) return true;
            if (s.kind is 1 or 2 && !s.sym.def.no && CantReplicate(s.sym.def)) return true;
        }
        return false;
    }

    /// <summary>SduReplicatePureTree 1008cdc0: a tree a second time, with temporaries of its own. The sources are gone through from the first to
    /// the last (registers of memory operands stand behind all others) and each one's tree goes in FRONT of what is there: the last source's tree
    /// comes first. Every operand is a full copy with its own type and marks.</summary>
    public static Tu ReplicatePure(RdrCtx ctx, TupEntry e, Tu def) {
        var m = ctx.m;
        var trees = new List<TupEntry>(); var leaves = new Dictionary<long, Tu>();
        foreach (var s in def.srcs()) {
            if (s.kind is not (1 or 2) || s.sym.def.no) continue;
            var own = new TupEntry(m);
            var leaf = ReplicatePure(ctx, own, s.sym.def);
            if (leaf.type != s.type) m.recast(leaf, s.type);
            leaves[s.sym.p] = leaf; trees.Add(own);
        }
        for (int i = trees.Count - 1; i >= 0; i--) e.AppendList(trees[i]);
        Tu inside(Tu r) { if (r.no || r.kind is not (1 or 2) || !leaves.TryGetValue(r.sym.p, out var leaf)) return r; var u = m.use(leaf); u.fl |= 0xc0; return u; }
        var sources = new List<Tu>();
        foreach (var s in def.srcs()) {
            if ((s.fl & 0x80) != 0) continue;   // registers of a memory operand are added by MakeTmp
            if (s.kind is 1 or 2 && leaves.TryGetValue(s.sym.p, out var leaf)) { sources.Add(leaf); continue; }
            var o = m.copy(s);
            if (o.kind is 5 or 6) { o.@base = inside(o.@base); o.index = inside(o.index); }
            sources.Add(o);
        }
        var cloned = ctx.MakeTmp(e, def.op, def.type, sources.ToArray());
        cloned.kind = def.kind;
        cloned.cc = def.cc;
        cloned.line = def.line;
        if (def.kind == 0x12) m.w16(cloned.p + 0x48, m.u16(def.p + 0x48));
        if (!def.dst.no) cloned.dst.fl |= def.dst.fl & ~0x40c0L;
        return m.copy(cloned.dst);
    }

    /// <summary>SduReplicateDeftree 1008cba0 (02.2.5): duplicate a tree temporary's value; if not repeatable, spill to a compiler variable.</summary>
    public static Tu ReplicateTree(RdrCtx ctx, TupEntry e, Tu def) {
        var m = ctx.m;
        if (!CantReplicate(def)) return ReplicatePure(ctx, e, def);
        var v = ctx.MakeCompVar(def.type);
        var oldDst = def.dst;
        def.replaceDst(oldDst, v);
        return m.copy(v);
    }

    /// <summary>RdrRegenTupVal 1008c6d0 (02.2.5): produce a second copy of entry `e`'s value (returns new entry holding the copy; modifies `e` if spilled to a variable).</summary>
    public static TupEntry RegenTupVal(RdrCtx ctx, TupEntry e) {
        var m = ctx.m;
        var val = ctx.TopStackDst(e);
        var copyE = new TupEntry(m);
        if (val.kind == 1 && !val.sym.def.no) {
            var def = val.sym.def;
            if (!CantReplicate(def)) {
                var dup = ReplicatePure(ctx, copyE, def);
                e.Append(val);
                copyE.Append(dup);
                return copyE;
            }
            // Spill to compiler variable in `e` (which runs first)
            var v = ctx.MakeCompVar(def.type);
            ctx.MakeIns(e, 0x510, def.type, v, val);
            e.Append(m.copy(v));
            copyE.Append(m.copy(v));
            return copyE;
        }
        if (val.kind == 6 && !val.@base.no && val.@base.kind == 1 && !val.@base.sym.def.no) {
            var def = val.@base.sym.def;
            var dupBase = ReplicateTree(ctx, copyE, def);
            if (def.dst.kind == 2) {
                // Spilled to compiler variable -> update first use too
                val.@base = m.copy(def.dst);
            }
            var dupMem = m.ea(6, 0x4fe, val.type, null, dupBase, m.tu(0), val.disp, 1);
            m.w8(dupMem.p + 0x3c, m.u8(val.p + 0x3c));
            dupMem.fl = (dupMem.fl & ~0x300L) | (val.fl & 0x300L);
            e.Append(val);
            copyE.Append(dupMem);
            return copyE;
        }
        if ((val.kind == 2 && (val.sym.bb & 2) != 0) || val.isvolatile) {
            var v = ctx.MakeCompVar(val.type);
            if (val.cls is 6 or 7) { var c = ctx.MakeIns(e, 0x525, val.type, v, val); c.kind = 0xd; }
            else ctx.MakeIns(e, 0x510, val.type, v, val);
            e.Append(m.copy(v));
            copyE.Append(m.copy(v));
            return copyE;
        }
        e.Append(val);
        copyE.Append(m.copy(val));
        return copyE;
    }

    /// <summary>RdrEmitPostList 1016c9d0 (02.2.8): emit post lists before branch, switch, return, or call.</summary>
    public static void EmitPostList(RdrCtx ctx, int nextOp, IlNode node) {
        var m = ctx.m;
        var e = ctx.stack.Peek();
        if (e.post.Count == 0) return;
        if (nextOp is 0x38 or 0x39) {
            ReaderOps.GetCondCode(ctx, node);
            var cmp = e.last;
            var cond = ctx.TopStackDst(e, allowCond: true);
            ctx.AppendPostlists(e);
            e.Append(cond);
            return;
        }
        var val = ctx.TopStackDst(e);
        Tu saved;
        if (val.kind == 2 && val.sym.cls == 3 && val.sym.def.no) {
            saved = val;
        } else if (val.cls is 6 or 7) {
            var lv = ctx.MakeLocalVar(val.type, val.size);
            var vs = ctx.SymLeaf(lv);
            var c = ctx.MakeIns(e, 0x525, val.type, vs, val);
            c.kind = 0xd;
            saved = m.copy(vs);
        } else {
            var cv = ctx.MakeCompVar(val.type); cv.sym.bb |= 4;                      // RdrEmitPostList 1016c9d0
            ctx.MakeIns(e, 0x510, val.type, cv, val);
            saved = m.copy(cv);
        }
        ctx.AppendPostlists(e);
        e.Append(saved);
    }

    /// <summary>RdrOpEq 1008c590 (02.3.6): target op= value.</summary>
    public static void OpEq(RdrCtx ctx, int streamOp, IlNode node) {
        long binOp = streamOp switch {
            0x0f => 0x52c, // +=
            0x10 => 0x52d, // -=
            0x11 => 0x52e, // *=
            0x12 => 0x534, // /=
            0x13 => 0x535, // %=
            0x15 => 0x530, // <<=
            0x16 => 0x537, // >>=
            0x17 => 0x531, // &=
            0x18 => 0x533, // ^=
            0x19 => 0x532, // |=
            _ => throw new NotImplementedException($"RdrOpEq: op 0x{streamOp:x}"),
        };
        var valE = ctx.stack.Pop();
        var tgtE = ctx.stack.Pop();
        if ((tgtE.flags & 4) != 0) {
            // Bitfield op= (02.3.6 / 02.3.10): read bitfield, apply op, write back via BitAssign
            var savedExtra = new List<Tu>(tgtE.extra);
            int savedFlags = tgtE.flags & (4 | 0x100);
            tgtE.flags &= ~(4 | 0x100);
            tgtE.extra.Clear();
            var bfWriteE = RegenTupVal(ctx, tgtE);
            var bfReadAddr = ctx.TopStackDst(tgtE);
            var readWord = ctx.Extract(tgtE, bfReadAddr, node.type, node.size, node.flags, node.align);
            tgtE.Append(readWord);
            tgtE.extra.AddRange(savedExtra);
            tgtE.flags |= savedFlags;
            ReaderOps.BitAccess(ctx, tgtE);
            bfWriteE.extra.AddRange(savedExtra);
            bfWriteE.flags |= savedFlags;
            ctx.stack.Push(bfWriteE);
            ctx.stack.Push(tgtE);
            ctx.stack.Push(valE);
            ReaderOps.BinaryOp(ctx, binOp, node);
            var rhsE = ctx.stack.Pop();
            var wtE = ctx.stack.Pop();
            ReaderOps.BitAssign(ctx, wtE, rhsE, node);
            return;
        }

        // Regen target: original `tgtE` runs first (for reading), regenerated `writeE` runs second (for writing)
        var writeE = RegenTupVal(ctx, tgtE);
        var readAddr = ctx.TopStackDst(tgtE);
        var readLeaf = ctx.Extract(tgtE, readAddr, node.type, node.size, node.flags, node.align);
        tgtE.Append(readLeaf);

        // Push writeE (write addr), then tgtE (read val) and valE (rhs)
        ctx.stack.Push(writeE);
        ctx.stack.Push(tgtE);
        ctx.stack.Push(valE);
        ReaderOps.BinaryOp(ctx, binOp, node);
        ReaderOps.Assign(ctx, node);
        ctx.stack.Peek().flags |= 0x20;
    }

    /// <summary>x++ / x-- (0x35 / 0x36, 02.3.7).</summary>
    public static void PostIncDec(RdrCtx ctx, int op, IlNode node) {
        var stepE = ctx.stack.Pop();
        var tgtE = ctx.stack.Pop();
        if ((tgtE.flags & 4) != 0) {
            var savedExtra = new List<Tu>(tgtE.extra);
            int savedFlags = tgtE.flags & (4 | 0x100);
            tgtE.flags &= ~(4 | 0x100);
            tgtE.extra.Clear();
            var bfPostTgtE = RegenTupVal(ctx, tgtE);
            bfPostTgtE.extra.AddRange(savedExtra);
            bfPostTgtE.flags |= savedFlags;
            ctx.stack.Push(bfPostTgtE);
            ctx.stack.Push(stepE);
            OpEq(ctx, op == 0x35 ? 0x0f : 0x10, node);
            var bfPostE = ctx.stack.Pop();
            bfPostE.flags |= 0x20;
            var bfAddr = ctx.TopStackDst(tgtE);
            var bfLeaf = ctx.Extract(tgtE, bfAddr, node.type, node.size, node.flags, node.align);
            tgtE.Append(bfLeaf);
            tgtE.extra.AddRange(savedExtra);
            tgtE.flags |= savedFlags | 0x20;
            tgtE.post.Add(bfPostE);
            ctx.stack.Push(tgtE);
            return;
        }

        // Second copy of target for the post-list increment
        var postTgtE = RegenTupVal(ctx, tgtE);
        // Build post-list entry via OpEq
        ctx.stack.Push(postTgtE);
        ctx.stack.Push(stepE);
        OpEq(ctx, op == 0x35 ? 0x0f : 0x10, node);
        var postE = ctx.stack.Pop();
        postE.flags |= 0x20;

        // Current value is the original target read in place
        var addr = ctx.TopStackDst(tgtE);
        var leaf = ctx.Extract(tgtE, addr, node.type, node.size, node.flags, node.align);
        tgtE.Append(leaf);
        tgtE.post.Add(postE);
        tgtE.flags |= 0x20;
        ctx.stack.Push(tgtE);
    }

    /// <summary>RdrArgument 100a8730 (02.5.2): pop expression, emit postlist if any, convert to param type, wrap in 0x50d or 0x524.</summary>
    public static void Argument(RdrCtx ctx, IlNode node) {
        var e = ctx.stack.Peek();
        if (e.post.Count > 0) {
            // Value copied into compiler variable first, post list stays on entry (02.5.2)
            var val = ctx.TopStackDst(e); var known = node.type == 0 || node.type == ctx.NoType ? val.type : node.type;
            if (val.cls is not (6 or 7)) val = ctx.AddCvts(e, val, known);           // RdrArgument 100a8730: converted first, then kept
            if (val.kind is 1 or 2 && !val.sym.def.no) {
                // the value's instruction writes the variable itself
                var def = val.sym.def; var cv = ctx.MakeCompVar(val.type); cv.sym.bb |= 4; var old = def.dst; def.replaceDst(old, cv); val = ctx.m.copy(cv);
            } else if (val.kind is 1 or 2 && val.sym.cls == 3) val.sym.bb |= 4;      // 102b391c: it stands in a variable of the compiler already
            else {
                var cv = ctx.MakeCompVar(val.type); cv.sym.bb |= 4;
                ctx.MakeIns(e, 0x510, val.type, cv, val);
                val = ctx.m.copy(cv);
            }
            if ((node.type >> 12 & 0x1f) is 6 or 7) {
                var a = ctx.MakeTmp(e, 0x524, node.type, val);
                a.kind = 0xd;
            } else {
                ctx.MakeTmp(e, 0x50d, node.type, val);
            }
            return;
        }
        var v = ctx.TopStackDst(e);
        bool isVararg = node.type == 0 || node.type == ctx.NoType;
        long argType = !isVararg ? node.type : v.type;
        v = ctx.AddCvts(e, v, argType);
        long cls = argType >> 12 & 0x1f;
        if (cls is 6 or 7) {
            long sz = node.size != 0 ? node.size : (argType & 0xfff);
            if (sz >= 4096) throw new NotImplementedException("RdrArgument: block >= 4096");
            if ((node.flags & 0x2000) != 0) {
                // 100a89bc: the argument's type asks for an alignment: the variable (and its record) or the memory operand takes it over
                var m = ctx.m;
                if (v.kind == 6) m.w8(v.p + 0x3c, node.align);
                else if (v.kind is 2 or 3 && (v.sym.bb & 0x10) == 0 && v.sym.align < node.align) {
                    v.sym.align = node.align; v.sym.bb |= 0x10; long f = m.u32(v.sym.p + 4);
                    if (f != 0) { m.w8(f + 0x42, m.u8(f + 0x42) | 0x20); m.w8(f + 0x40, m.u8(f + 0x40) & 0xf | (node.align - 1 & 0xf) << 4); }
                }
            }
            ctx.MakeTmpMb(e, 0x524, argType, sz, v);
        } else {
            var a = ctx.MakeTmp(e, 0x50d, argType, v);
            if (isVararg) ctx.m.w16(a.p + 0x24, 1);
        }
    }

    static bool postOnlyLocals(TupEntry p) {
        var m = p.head.m;
        for (var t = p.head.next; !t.no; t = t.next) {
            if (!t.instr) continue;
            if (t.kind is 0xe or 0x12) return false;
            foreach (var o in t.srcs().Concat(t.dsts())) {
                if (o.isvolatile || o.kind == 6) return false;
                // 1014c2a7: temporaries, locals and parameters whose address is taken nowhere in the function (front-end record +0x20 bit 0x2000)
                if (o.kind is >= 1 and <= 4 && (o.sym.cls is not (>= 3 and <= 6) || m.u32(o.sym.p + 4) != 0 && (m.u32(m.u32(o.sym.p + 4) + 0x20) & 0x2000) != 0)) return false;
            }
        }
        return true;
    }

    /// <summary>a call or intrinsic whose result goes into the temporary kept for it</summary>
    static Tu Held(RdrCtx ctx, TupEntry e, long op, Sy held, IEnumerable<Tu> srcs) { var m = ctx.m; var d = m.reg(held.type, held); d.phys = held; var x = m.ins(op, held.type, d, m.tu(0), srcs.ToArray()); held.def = x; e.Append(x); return x; }

    /// <summary>RdrFunction 1014a5a0 (02.5.1): call (0x3e, 0xbd) or intrinsic (0x40).</summary>
    public static void Call(RdrCtx ctx, int op, IlNode node) {
        var m = ctx.m;
        // 1014a5a0, beginning: what hangs behind the object (or the address of the function) runs before the arguments, the object is kept in a variable
        if ((ctx.stream.NodeAttrib(op) & 0x8000) != 0 && ctx.stack.Count > 0 && ctx.stack.Peek().post.Count > 0) EmitPostList(ctx, op, node);
        if (op == 0x40) {
            Intrinsic(ctx, node);
            return;
        }
        long pend = ctx.pendingObj;
        ctx.pendingObj = 0;
        TupEntry? thisE = null;
        TupEntry calleeE;
        if (pend is 0x99 or 0x9a) {
            thisE = ctx.stack.Pop();
            calleeE = ctx.stack.Pop();
        } else {
            calleeE = ctx.stack.Pop();
        }
        // RdrFunction 1014a5a0: the end of states that stands alone in front of the call belongs to it
        var top = thisE ?? calleeE; Tu? popped = null;
        if (top.pre.Count > 0 && !top.pre[0].Empty && top.pre[0].last is var lone && lone.instr && lone.op == 0x57a && top.pre[0].head.next == lone) { popped = lone; top.pre.RemoveAt(0); }
        var callee = ctx.TopStackDst(calleeE);
        if (callee.kind == 3 && callee.sym.cls == 10) {
            callee = ctx.Extract(calleeE, callee, ctx.PtrType, 8, 0, 0);
        }

        // the object of a member function first (1014b1ae: its argument), its instructions go behind those of the arguments
        var objE = new TupEntry(m); var objPre = new List<TupEntry>(); var objPost = new List<TupEntry>(); Tu? thisArg = null;
        if (thisE is not null) {
            objPre.AddRange(thisE.pre); objPost.AddRange(thisE.post);
            if (pend == 0x9a && callee.kind == 7) {
                var rawThis = ctx.TopStackDst(thisE);
                if (rawThis.kind is 6 or 2) rawThis = ctx.Unextract(thisE, rawThis);
                if (rawThis.kind is 6 or 2) {
                    rawThis = ctx.Unextract(thisE, rawThis);
                } else if (rawThis.kind == 1 && !rawThis.sym.def.no && rawThis.sym.def.op == 0x510 && rawThis.sym.def.src.kind == 6) {
                    var def = rawThis.sym.def;
                    var innerBase = m.copy(def.src.@base);
                    if (thisE.last == def) thisE.RemoveLast(); else def.remove();
                    rawThis = innerBase;
                }
                if (rawThis.type != ctx.PtrType && (rawThis.type & 0xfff) == 8) rawThis.type = ctx.PtrType;
                thisE.Append(rawThis);
                var thisCopy = RegenTupVal(ctx, thisE);
                var tv1 = ctx.TopStackDst(thisE);
                var tv2 = ctx.TopStackDst(thisCopy);
                objE.AppendList(thisE);
                objE.AppendList(thisCopy);
                var vtbl = ctx.Extract(objE, tv1, ctx.PtrType, 8, 0, 0, mark200: false);
                var offVal = callee.val;
                var slotAddr = offVal == 0
                    ? m.copy(ctx.MakeTmp(objE, 0x510, ctx.PtrType, vtbl).dst)
                    : m.copy(ctx.MakeTmp(objE, 0x52c, ctx.PtrType, vtbl, m.num(ctx.PtrType, offVal)).dst);
                thisArg = ctx.MakeTmp(objE, 0x50d, tv2.type, tv2).dst;
                callee = ctx.Extract(objE, slotAddr, ctx.PtrType, 8, 0, 0, mark200: true);
            } else {
                var tv = ctx.TopStackDst(thisE);
                objE.AppendList(thisE);
                thisArg = ctx.MakeTmp(objE, 0x50d, tv.type, tv).dst;
            }
        }
        // the temporary of the result is made before the arguments are read (1014a7e9; a big object: the pointer to it)
        long retType = node.type;
        long retCls = retType >> 12 & 0x1f;
        long retSz = retCls is 6 or 7 ? node.size : (retType & 0xfff);
        var held = retType == ctx.VoidType ? null : m.temp(retCls is 6 or 7 && retSz is not (1 or 2 or 4 or 8) ? ctx.PtrType : retType);

        // Read arguments via nested drive until 0x4c (02.5.1 point 2)
        int savedDepth = ctx.stack.Count;
        RdrGetTuples.DriveSub(ctx);
        var args = new List<TupEntry>();
        while (ctx.stack.Count > savedDepth) args.Add(ctx.stack.Pop());
        // Stack had args pushed in stream order (last arg first), so popping gives source order (first arg at index 0)!
        // Wait: in list order, arguments are evaluated last-first (reverse of source order).
        var callE = new TupEntry(m);
        var callSrcs = new List<Tu> { callee };
        var argPosts = new List<TupEntry>();

        // Emit arg evaluation in stream order (args[Count-1] down to args[0])
        foreach (var ae in args) argPosts.AddRange(ae.post);   // 1014c3e3: the entry on top first, the older ones' behind it
        for (int i = args.Count - 1; i >= 0; i--) {
            var ae = args[i];
            callE.pre.AddRange(ae.pre);
            ae.post.Clear();
            var av = ctx.TopStackDst(ae);
            callE.AppendList(ae);
            // Put in callSrcs in source order later
            args[i].Append(av);
        }
        // Append callee list and pre/post
        callE.pre.AddRange(calleeE.pre);
        argPosts.AddRange(calleeE.post);
        callE.AppendList(calleeE);

        // Handle member/virtual `this` object (02.5.1 point 1): emitted BEHIND other args, stands FIRST in call's arg list
        callE.pre.AddRange(objPre); argPosts.AddRange(objPost); callE.AppendList(objE);

        // Collect call srcs in source order: [thisArg], args[0], args[1], ...
        if (thisArg is not null) callSrcs.Add(m.copy(thisArg));
        for (int i = 0; i < args.Count; i++) {
            callSrcs.Add(args[i].last);
        }

        // Handle post lists of arguments (02.5.1 point 5)
        bool postsAfter = (m.u32(ctx.func + 0xe4) & 0x4800000) == 0 && argPosts.All(postOnlyLocals);
        if (!postsAfter) {
            foreach (var p in argPosts) {
                ctx.InsertPrelists(p);
                ctx.AppendPostlists(p);
                callE.AppendList(p);
            }
            argPosts.Clear();
        }

        Tu callIns;
        if (retType == ctx.VoidType) {
            callIns = ctx.MakeNoDst(callE, 0xe, 0x545, retType, callSrcs.ToArray());
            callE.Append(m.num(ctx.IntType, 0));
        } else if (retCls is 6 or 7 && retSz is not (1 or 2 or 4 or 8)) {
            // RdrStrParam 101abf60 (02.5.1 point 3): hidden local variable, its address as first 0x50d arg, call returns pointer, value is [t]
            bool mustAl = (node.flags & 0x2000) != 0;
            var lv = ctx.MakeLocalVar(retType, retSz, mustAl && node.align != 0 && node.align != 0xff ? node.align : 0, mustAl);
            var hiddenArg = ctx.MakeTmp(callE, 0x50d, ctx.PtrType, ctx.DataAddr(lv));
            callSrcs.Insert(1, m.copy(hiddenArg.dst));
            callIns = Held(ctx, callE, 0x545, held!, callSrcs);
            callIns.kind = 0xe;
            var res = ctx.Extract(callE, m.copy(callIns.dst), retType, retSz, 0, 0);
            callE.Append(res);
        } else {
            callIns = Held(ctx, callE, 0x545, held!, callSrcs);
            callIns.kind = 0xe;
        }
        // RdrFunction 1014a5a0 lines 281, 298, 388, 738-741: call+0x40 calling convention / varargs byte
        long cc40 = node.extra & 0xff;
        if (cc40 == 0 && callSrcs.Skip(1).Any(s => s.kind is 1 or 2 && !s.sym.def.no && m.u16(s.sym.def.p + 0x24) != 0)) cc40 = 0x1c;
        m.w8(callIns.p + 0x40, cc40);
        if (popped is not null) states(ctx, callE, callIns, popped);
        if (postsAfter) callE.post.AddRange(argPosts);

        // RdrFunction 1014a5a0 lines 467-475: func+0xe4 |= 0x100 unless callee is direct, defined, non-dllimport, bit 21 set
        long fe4 = m.u32(ctx.func + 0xe4);
        if ((fe4 & 0x100) == 0) {
            long cfe = callee.kind == 4 ? m.u32(callee.p + 0x24) : 0;
            bool skip = cfe != 0 && m.u8(cfe + 0x34) == 4 &&
                ((m.u32(cfe + 0x3b) >> 15) & 1) != 0 &&
                ((m.u32(cfe + 0x3b) >> 10) & 1) == 0 &&
                ((m.u32(cfe + 0x3b) >> 21) & 1) != 0;
            if (!skip) m.w32(ctx.func + 0xe4, fe4 | 0x100);
        }

        // Callee that never returns, RdrFunction 1014a5a0: a function, or an imported one called through its pointer, whose record says so
        // (+0x20 bit 7); of a function compiled before, its summary (+0x8a bit 3). The jump 0x54e goes to the end label, all of it in front.
        bool noReturn = false;
        long target = callee.kind == 4 ? m.u32(callee.p + 0x24) : 0;
        if (callee.kind is >= 1 and <= 3) {
            target = m.u32(callee.sym.@base.p + 4);
            if (target != 0 && (m.u32(target + 0x3b) & 0x400) == 0) target = 0;
        }
        if (target != 0) {
            noReturn = (m.u32(target + 0x20) & 0x80) != 0;
            if (!noReturn && m.u8(target + 0x34) == 4 && (m.u32(target + 0x3b) & 0x8000) != 0 && m.glob(0x103e5f30) != 0 && m.T(0xdcf8 + 8) == 0) {
                long cg = m.u32(target + 0x58);
                if (cg != 0 && (m.u8(cg + 0x8a) & 8) != 0) noReturn = true;
            }
        }
        if (noReturn) {
            if (!callE.Empty && callE.last.kind == 7) callE.RemoveLast();
            long endFe = ctx.endLabel != 0 ? m.u32(ctx.endLabel + 0x2c) : m.u32(ctx.NewLabel().p + 0x2c);
            ctx.MakeNoDst(callE, 0x11, 0x54e, 0, ctx.CodeAddr(endFe));
            ctx.hasEndLabel = true;
            ctx.Hoist(callE);
            callE.Append(m.num(ctx.IntType, 0));
        }
        ctx.stack.Push(callE);
    }

    /// <summary>RdrProcessPushState 101a2c20: is the tuple a counted state, and does it fall away because nothing is thrown?</summary>
    static bool pushed(Mem m, long func, Tu x) {
        if (!x.instr || x.op != 0x579) return false; long r = m.u32(x.p + 0x3c); if ((m.u8(r + 0x10) & 1) == 0) return false; bool gone = (m.u32(r + 8) & 0x10) != 0;
        bool quiet(long f) => f != 0 && (m.u32(f + 0xe4) & 0x800000) == 0 && CxxEhCanon.IsFuncNoThrow(m, f);
        if (!gone && (m.u32(func + 0xe4) & 0x20) != 0 && (quiet(func) || quiet(m.T(0xdccc)))) { gone = true; m.w32(r + 8, m.u32(r + 8) | 0x10); }
        m.w8(r + 0x10, m.u8(r + 0x10) & 0xfe); return gone;
    }

    /// <summary>the end of RdrFunction 1014a5a0 with fix_function_popstate_early_ivmbarg 101a2bc0: the call ends the states left over, their number is its first argument</summary>
    static void states(RdrCtx ctx, TupEntry callE, Tu call, Tu end) {
        var m = ctx.m; long r = m.u32(end.p + 0x3c), n = m.i32(r); foreach (var e in callE.pre) if (!e.Empty && pushed(m, ctx.func, e.last)) n--;
        for (var x = call.prev; !x.no && !x.prev.no; x = x.prev) if (pushed(m, ctx.func, x)) n--;
        if (n == 0) return; m.w32(r, unchecked((uint)n));
        var s = m.temp(ctx.IntType); var d = m.reg(ctx.IntType, s); d.phys = s; s.def = end; end.next = m.tu(0); end.prev = m.tu(0); end.appendDst(d); end.after(call.prev);
        var use = m.use(m.copy(d)); use.next = call.src.next; call.src.next = use;
    }

    /// <summary>MscProcessIntrinsic 100b7520, 0xac: a memcpy of 1 to 4095 bytes is a block copy, its value the address of the target in a variable</summary>
    static void block(RdrCtx ctx, TupEntry e, List<Tu> A, long size) {
        var m = ctx.m; long T = 6 << 12 | size; byte code(int i) => A.Count > 4 ? (byte)Math.Min(4, 1 + (int)Math.Log2(Math.Max(1, A[i].src.val))) : (byte)0;
        Tu before(Tu x, Tu at) { x.cut(); x.before(at); return x; }
        // MscOpcodeAddr 101aaa30
        Tu place(Tu a, byte align) {
            var s = a.src; if (s.kind == 3) return ctx.SymLeaf(m.part(s.sym, 0, T, size), T);
            if (s.kind > 2) { var t = before(m.tmp(0x510, a.type, m.tu(0), m.copy(s)), a); s = t.dst; }
            var r = m.ea(6, 0x4fe, T, m.sy(0), m.copy(s), m.tu(0), 0, 1); m.w8(r.p + 0x3c, align); return r;
        }
        var v = ctx.MakeCompVar(A[0].src.type); before(m.ins(0x510, A[0].src.type, v, m.tu(0), m.copy(A[0].src)), A[0]); A[0].replace(A[0].src, m.copy(v));
        var to = place(A[0], code(3)); var from = place(A[1], code(4)); ctx.MakeIns(e, 0x525, T, to, from).kind = 0xd;
        foreach (var a in A) a.remove(); e.Append(m.copy(v));
    }

    /// <summary>Intrinsics (0x40, 02.5.1 point 6 + MscProcessIntrinsic 02.5.5).</summary>
    static void Intrinsic(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        var idE = ctx.stack.Pop();
        var idC = ctx.TopStackDst(idE);
        long id = idC.val;
        // RdrGetTuples 10129be0 lines 1424-1446: intrinsic flags on func+0xe4 / func+0xe8
        if (id == 0xd8) {
            m.w32(ctx.func + 0xe4, m.u32(ctx.func + 0xe4) | 0x1000);
            if ((m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(ctx.func + 0x68) == 0 && (m.u32(m.u32(ctx.func) + 0x20) & 0x10000400) == 0)
                GSShadowPtrParams.MakeArrayPad(m, ctx.func);
        }
        else if (id is 0xdb or 0x11e or 0x14c) m.w32(ctx.func + 0xe4, m.u32(ctx.func + 0xe4) | 0x800);
        else if (id == 0x5fd) m.w32(ctx.func + 0xe8, m.u32(ctx.func + 0xe8) | 0x1800000);

        // MscGetIntrinReturnType (1018d5f0)
        long retType = node.type;
        long rtOverride = 0;
        if (id == 0x17c) {
            rtOverride = m.glob(0x103e8170);
        } else if (m.T(0x123f4) == 0 && id != 0x21b && id != 0x220) {
            long iattrs = m.glob(0x102e7678 + id * 0x18);
            if ((iattrs & 0x20) == 0) {
                rtOverride = m.glob(0x102e7680 + id * 0x18);
            } else {
                for (int k = 0; k < 512; k++) {
                    long entry = 0x102e3028 + k * 0x28;
                    long eid = m.glob(entry) & 0xffff;
                    if (eid == 0) break;
                    if (eid == id) { rtOverride = m.glob(entry + 4); break; }
                }
            }
        }
        if (rtOverride != 0) retType = rtOverride;
        var held = node.type == ctx.VoidType ? null : m.temp(retType);          // made before the arguments are read
        if (held is not null) held.def = ctx.listTail; // RdrFunction 1014a5a0 line 178: held is a temp reg (def != 0), never a compiler var
        // RdrFunction 1014a5a0 (lines 183-205): for hoisted 0xde, MakeLocalVar runs BEFORE reading arguments
        Sy? lvDe = null;
        if (id == 0xde && m.T(0x123f4) == 0) {
            long sz = node.size != 0 ? node.size : (node.type & 0xfff);
            lvDe = ctx.MakeLocalVar(node.type, sz);
        }
        int savedDepth = ctx.stack.Count;
        RdrGetTuples.DriveSub(ctx);
        var args = new List<TupEntry>();
        while (ctx.stack.Count > savedDepth) args.Add(ctx.stack.Pop());

        // RdrRevArgs 101aca50: intrinsics marked so take their arguments in the other order
        if ((m.glob(0x102e7688 + id * 0x18) & 0x20) != 0) args.Reverse();

        var callE = new TupEntry(m);
        var argVals = new List<Tu>();
        for (int i = args.Count - 1; i >= 0; i--) {
            var ae = args[i];
            callE.pre.AddRange(ae.pre);
            var av = ctx.TopStackDst(ae);
            callE.AppendList(ae);
            ae.Append(av);
        }
        for (int i = 0; i < args.Count; i++) {
            argVals.Add(args[i].last);
        }

        // 0xde: allocate/hoist copy-constructed argument slot (MdmHoistIntrinsicCalls(0xde) == 1 on native x64)
        if (lvDe is not null) {
            var lvSym = ctx.SymLeaf(lvDe, node.type);
            lvDe.bb |= 6; // RdrFunction 1014a5a0 line 1190
            var intr = ctx.MakeIns(callE, 0x553, node.type, lvSym, argVals.ToArray());
            intr.kind = 0x12;
            m.w16(intr.p + 0x48, 0xde);
            ctx.Hoist(callE);
            callE.Append(m.copy(lvSym));
            ctx.stack.Push(callE);
            return;
        }

        // 0xdf: RdrProcessMbArg (1018f0a0)
        if (id == 0xdf && m.T(0x123f4) == 0) {
            bool hasFlag = argVals.Count >= 4;
            bool passAddr = false;
            if (hasFlag && argVals[0].kind == 1 && !argVals[0].sym.def.no && argVals[0].sym.def.src.kind == 7 && argVals[0].sym.def.src.val == 1) {
                passAddr = true;
            }
            var ctorArgAv = argVals[hasFlag ? 1 : 0];
            var ctorArgDef = ctorArgAv.sym.def;
            var ctorVal = m.copy(ctorArgDef.src);

            // Find hoisted 0xde in callE.pre and replace with `510 target <- &local`
            for (int pi = 0; pi < callE.pre.Count; pi++) {
                var pe = callE.pre[pi];
                if (!pe.Empty && pe.last.op == 0x553 && m.u16(pe.last.p + 0x48) == 0xde) {
                    var deT = pe.last;
                    var localSym = deT.dst.sym;
                    // arg1 of 0xde is target pointer (50d <- &target)
                    var deSrcs = deT.srcs().ToList();
                    if (deSrcs.Count >= 2 && deSrcs[1].kind == 1 && !deSrcs[1].sym.def.no) {
                        var tgtAddr = deSrcs[1].sym.def.src;
                        Tu tgtOp = tgtAddr.kind == 3 ? ctx.SymLeaf(tgtAddr.sym, ctx.PtrType) : m.copy(tgtAddr);
                        var localAddr = ctx.DataAddr(localSym);
                        // Remove 0xde and its 50d args from pe (1018f0a0: RemoveDst clears localSym.def before SduRemoveNoEffect)
                        if (!deT.dst.no) deT.dropDst(deT.dst);
                        pe.RemoveLast();
                        foreach (var ds in deSrcs) {
                            if (ds.kind == 1 && !ds.sym.def.no) {
                                var d = ds.sym.def;
                                var fs = ds.sym.@base;
                                if (pe.last == d) pe.RemoveLast(); else d.remove();
                                if (fs.cls == 3) m.free(fs);
                            }
                        }
                        ctx.MakeIns(pe, 0x510, ctx.PtrType, tgtOp, localAddr);
                    }
                    break;
                }
            }

            // Check if ctorVal has a def (1018f0a0 lines 180-194): replace its dst with a fresh tmp reg
            if (ctorVal.kind is 1 or 2 && !ctorVal.sym.def.no) {
                var def = ctorVal.sym.def;
                if (def.op == 0x579) {
                    long aux = m.u32(def.p + 0x3c);
                    m.w8(aux + 0x10, m.u8(aux + 0x10) | 1);
                }
                if (!def.dst.no) {
                    Sy fs = m.temp(def.dst.type);
                    Tu fresh = m.reg(def.dst.type, fs);
                    m.w32(fresh.p + 0x28, fs.p);
                    fs.def = def;
                    Tu oldDst = def.dst;
                    def.replaceDst(oldDst, fresh);
                    ctorVal = m.copy(fresh);
                }
            }

            // Remove all 0xdf's 50d/524 argument tuples and free their temp regs (SduRemoveNoEffect)
            foreach (var av in argVals) {
                if (av.kind is 1 or 2 && !av.sym.def.no) {
                    var ad = av.sym.def;
                    var fs = av.sym.@base;
                    if (callE.last == ad) callE.RemoveLast(); else ad.remove();
                    if (fs.cls == 3) m.free(fs);
                }
            }

            if (passAddr) {
                callE.Append(ctorVal);
            } else {
                var indir = m.ea(6, 0x4fe, node.type, null, ctorVal, m.tu(0), 0, 1);
                if (node.align != 0 && node.align != 0xff) m.w8(indir.p + 0x3c, node.align);
                callE.Append(indir);
            }
            ctx.stack.Push(callE);
            return;
        }

        // Base class casts 0x736..0x73b (MscCxxIntrin 100b81a0, 02.5.5)
        if (id is >= 0x736 and <= 0x73b) {
            var objArg = argVals[0].sym.def;
            var offArg = argVals[1].sym.def;
            var objVal = m.copy(objArg.src);
            var offVal = m.copy(offArg.src);
            // Remove all 0x50d argument instructions for this intrinsic
            foreach (var av in argVals) {
                var ad = av.sym.def;
                if (callE.last == ad) callE.RemoveLast(); else ad.remove();
            }
            if (id is 0x739 or 0x73b) throw new NotImplementedException($"MscCxxIntrin: virtual base cast 0x{id:x}");
            long offNum = offVal.kind == 7 ? offVal.val : 0;
            if (id == 0x73a && argVals.Count > 2 && argVals[2].sym.def.src.kind == 7) {
                offNum += argVals[2].sym.def.src.val;
            }
            // MscCxxGenAdjustHelper 100b8600: both ways mark the address as one that may lead into a union
            if (offNum == 0) {
                if (objVal.kind != 1 || objVal.sym.def.no) ReaderOps.UnionAccess(m, objVal);
                callE.Append(objVal);
            } else if (id is 0x736 or 0x73a) {
                // also for the address of a variable: only RdrExtract makes the variable's part of the sum, when it is read through
                ReaderOps.UnionAccess(m, Held(ctx, callE, 0x52c, held!, [objVal, m.num(ctx.PtrType, offNum)]));
            } else {
                // 0x737 (p ? p + c : 0) or 0x738 (p ? p - c : 0)
                long binOp = id == 0x738 ? 0x52d : 0x52c;
                var resVar = ctx.MakeCompVar(ctx.PtrType); resVar.sym.bb |= 6;     // MscHoistIntrinTuple 1018f3c0: 0x737 and 0x738 with a distance
                var lblNull = ctx.NewLabel();
                var lblEnd = ctx.NewLabel();
                // MscCxxGetSDMUSrc 101a4350: a pointer loaded through a calculated address and a value that must not be calculated twice go into a
                // variable; any other calculated value is calculated again for the sum (MscCxxReplicateSrc 101adef0)
                var srcVar = objVal;
                bool made(Tu x) => x.no || x.kind is 1 or 2 && !x.sym.def.no;
                bool again = objVal.kind == 1 && !objVal.sym.def.no && !CantReplicate(objVal.sym.def);
                if (objVal.kind == 6 ? made(objVal.@base) && made(objVal.index) : !again && objVal.kind is 1 or 2 && !objVal.sym.def.no) {
                    srcVar = ctx.MakeCompVar(objVal.type);
                    ctx.MakeIns(callE, 0x510, objVal.type, srcVar, objVal);
                }
                var cmpS = m.temp(0x9000);
                var cmpR = m.reg(0x9000, cmpS);
                m.w32(cmpR.p + 0x28, cmpS.p);
                var cmp = ctx.MakeIns(callE, 0x53d, ctx.PtrType, cmpR, ctx.AddCvts(callE, m.copy(srcVar), ctx.PtrType), m.num(ctx.PtrType, 0));
                cmpS.def = cmp;
                var br = ctx.MakeNoDst(callE, 0x11, 0x546, 0, ctx.CodeAddr(m.u32(lblNull.p + 0x2c)), m.copy(cmpR));
                br.cc = 1; // == 0 -> null
                br.asks(cmp);
                var moved = again ? ReplicatePure(ctx, callE, objVal.sym.def) : m.copy(srcVar);
                ReaderOps.UnionAccess(m, ctx.MakeIns(callE, binOp, ctx.PtrType, m.copy(resVar), moved, m.num(ctx.PtrType, offNum)));
                ctx.MakeNoDst(callE, 0x11, 0x547, 0, ctx.CodeAddr(m.u32(lblEnd.p + 0x2c)));
                callE.Append(lblNull);
                ctx.MakeIns(callE, 0x510, ctx.PtrType, m.copy(resVar), m.num(ctx.PtrType, 0));
                callE.Append(lblEnd);
                ctx.Hoist(callE);
                callE.Append(m.copy(resVar));
            }
            ctx.stack.Push(callE);
            return;
        }


        // MscTypeIntrinArgs (1018e100)
        if (id != 0xb1 && id != 0xdb && id != 0x220 && argVals.Count > 0) {
            long noChange = m.glob(0x103e8180);
            long iattrs = m.glob(0x102e7678 + id * 0x18);
            long diffEntry = 0;
            if ((iattrs & 0x20) != 0) {
                for (int k = 0; k < 512; k++) {
                    long entry = 0x102e3028 + k * 0x28;
                    long eid = m.glob(entry) & 0xffff;
                    if (eid == 0) break;
                    if (eid == id) { diffEntry = entry; break; }
                }
            }
            for (int idx = 0; idx < argVals.Count; idx++) {
                long wantT = diffEntry != 0
                    ? m.glob(diffEntry + 8 + Math.Min(idx, 7) * 4)
                    : m.glob(0x102e7680 + id * 0x18);
                if (wantT == 0 || wantT == noChange) continue;
                var av = argVals[idx];
                if (av.kind != 1 || av.sym.def.no) continue;
                var ad = av.sym.def;
                if (ad.op != 0x50d) continue;
                var src = ad.src;
                if (src.type == wantT) continue;
                if (src.kind == 7) {
                    src.type = wantT;
                } else {
                    // Insert conversion before `ad`
                    var tmpE = new TupEntry(m);
                    var cvt = ctx.AddCvts(tmpE, m.copy(src), wantT);
                    if (!tmpE.Empty) {
                        for (var t = tmpE.head.next; !t.no; ) {
                            var nxt = t.next;
                            t.remove();
                            t.before(ad);
                            t = nxt;
                        }
                    }
                    ad.replace(src, cvt);
                }
                ad.type = wantT;
                ad.dst.type = wantT;
                av.type = wantT;
                av.sym.type = wantT;
                av.sym.size = wantT & 0xfff;
            }
        }

        if (id is 0x151 or 0x152 or 0x223) {
            // MscProcessIntrinsic 100b7520: a throw is a call of the library, a filter's value and the end of a filter are marks of their own
            if (id == 0x151) {
                if (argVals.Count > 2) { var named = argVals[0].sym.def; if (callE.last == named) callE.RemoveLast(); else named.remove(); argVals.RemoveAt(0); }
                var thrown = argVals[0].sym.def.src;
                if (thrown.kind == 3) { var v = thrown.sym.@base; m.w8(v.p + 0xa, (m.u8(v.p + 0xa) & ~4L) | (m.u32(ctx.func + 0xe4) >> 23 & 1) << 2); }
                long lib = m.entry("_CxxThrowException");
                m.w32(lib + 0x20, (m.u32(lib + 0x20) | 0x80) & ~0x800L);
                argVals.Insert(0, ctx.CodeAddr(lib));
                ctx.MakeNoDst(callE, 0xe, 0x545, ctx.VoidType, argVals.ToArray());
            } else if (id == 0x152) {
                var given = argVals[0].sym.def; var value = m.copy(given.src);
                if (callE.last == given) callE.RemoveLast(); else given.remove();
                ctx.MakeNoDst(callE, 0x14, 0x584, value.type, value);
            } else ctx.MakeNoDst(callE, 0x14, 0x585, 0);
            callE.Append(m.num(ctx.IntType, 0));
            // RdrFunction: control does not come back behind these three
            var never = new TupEntry(m);
            long endFe = ctx.endLabel != 0 ? m.u32(ctx.endLabel + 0x2c) : m.u32(ctx.NewLabel().p + 0x2c);
            ctx.MakeNoDst(never, 0x11, 0x54e, 0, ctx.CodeAddr(endFe));
            ctx.hasEndLabel = true;
            callE.post.Insert(0, never);
        } else if (id == 0xac && argVals[2].sym.def.src is { kind: 7 or 8, val: >= 1 and <= 0xfff } size) {
            block(ctx, callE, argVals.Select(a => a.sym.def).ToList(), size.val);
        } else if (retType == ctx.VoidType) {
            var intr = ctx.MakeNoDst(callE, 0x12, 0x553, retType, argVals.ToArray());
            m.w16(intr.p + 0x48, id);
            callE.Append(m.num(ctx.IntType, 0));
        } else if (id is 0xa3 or 0xa4 or 0x34b or 0x34c) {
            // MscHoistIntrinTuple (1018f3c0: never for 0x73c to 0x741) / MdmHoistIntrinsicCalls (1018f410)
            var cv = ctx.MakeCompVar(retType);
            cv.sym.bb |= 6;
            var intr = ctx.MakeIns(callE, 0x553, retType, cv, argVals.ToArray());
            intr.kind = 0x12;
            m.w16(intr.p + 0x48, id);
            ctx.Hoist(callE);
            callE.Append(m.copy(cv));
        } else if (id is 0x73c or 0x73d) {
            // 100b7a9a: dynamic_cast is a call of the library with two numbers more: the distance of the virtual table (always 0) and whether a reference is wanted
            Tu given(Tu of, long number) {
                long type = m.glob(0x103e8168); var at = of.sym.def; var side = new TupEntry(m); ctx.MakeTmp(side, 0x50d, type, m.num(type, number));
                var x = side.last; side.RemoveLast(); x.before(at); return m.copy(x.dst);
            }
            var wanted = given(argVals[2], id == 0x73d ? 1 : 0); var table = given(argVals[0], 0);
            var call = ctx.MakeTmp(callE, 0x545, retType, ctx.CodeAddr(m.entry("__RTDynamicCast")), argVals[0], table, argVals[1], argVals[2], wanted);
            call.kind = 0xe;
        } else if (id is >= 0x750 and <= 0x755 or >= 0x84b and <= 0x856) {
            // MscProcessIntrinsic 100b7520 (102abc10): the casts between vector types are conversions
            var given = argVals[0].sym.def; var from = m.copy(given.src); if (callE.last == given) callE.RemoveLast(); else given.remove();
            ctx.MakeTmp(callE, 0x514, retType, from);
        } else if (id == 0x756) {
            // MscProcessIntrinsic 100b7520 line 495: 0x756 gets a compiler variable destination (not hoisted)
            var cv = ctx.MakeCompVar(retType);
            var intr = ctx.MakeIns(callE, 0x553, retType, cv, argVals.ToArray());
            intr.kind = 0x12;
            m.w16(intr.p + 0x48, id);
        } else {
            var intr = Held(ctx, callE, 0x553, held!, argVals);
            intr.kind = 0x12;
            m.w16(intr.p + 0x48, id);
        }
        ctx.stack.Push(callE);
    }
}
