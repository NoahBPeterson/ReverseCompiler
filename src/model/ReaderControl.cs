using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Chapter 02 control flow: RdrShortCircuit (02.4.1), RdrQuestionOp (02.4.2), RdrCmpToSub (02.4.3), SwGenSwitch (02.4.4).</summary>
public static class ReaderControl {
    /// <summary>RdrShortCircuit 1008bca0 (02.4.1): 0x1b (||) and 0x1c (&&) used as a value.</summary>
    public static void ShortCircuit(RdrCtx ctx, int op, IlNode node) {
        bool isOr = op == 0x1b;
        var rightE = ctx.stack.Pop();
        var leftE = ctx.stack.Pop();
        // RdrGetTuples 10129be0: a right side that is a chain of the same kind already lends its label to the left side
        bool same = (rightE.flags & 1) != 0 && (rightE.flags & 2) != 0 == isOr;
        side(ctx, leftE, same ? rightE.extra : null, isOr, node);
        side(ctx, rightE, leftE.extra, isOr, node);
        if (rightE.extra[0].p == leftE.extra[0].p) { leftE.extra.AddRange(rightE.extra.Skip(1)); }
        else leftE.extra.InsertRange(1, rightE.extra);
        rightE.extra.Clear();
        // RdrTopStackMerge 10176540
        leftE.AppendList(rightE);
        leftE.pre.AddRange(rightE.pre);
        leftE.post.InsertRange(0, rightE.post);
        leftE.flags = rightE.flags & 3 | leftE.flags & ~3;
        ctx.stack.Push(leftE);
    }

    /// <summary>RdrShortCircuit 1008bca0 for one side: a plain condition becomes a jump to the chain's label (`to`, or a new one); a chain of
    /// the other kind gets its last jump turned round to that label, and its own labels go behind the jump.</summary>
    static void side(RdrCtx ctx, TupEntry e, List<Tu>? to, bool isOr, IlNode node) {
        var m = ctx.m;
        ctx.stack.Push(e);
        if ((e.flags & 1) == 0) {
            var (cc, inv) = ReaderOps.GetCondCode(ctx, node);
            e = ctx.stack.Peek();
            var cmp = e.last;
            var cond = ctx.TopStackDst(e, allowCond: true);
            if (cmp.leaf) cmp = cond.sym.def;
            // the jump reads a copy that keeps the mark of a `!`; only the compare's own result loses it
            cond.fl &= ~(0xfL << 14);
            cmp.dst.fl &= ~((0xfL << 14) | 1L);
            Tu label = to is { Count: > 0 } ? to[0] : ctx.NewLabel();
            var labels = to is { Count: > 0 } ? new List<Tu>(to) : new List<Tu> { label };
            ctx.InsertPrelists(e);
            ctx.AppendPostlists(e);
            var br = ctx.MakeNoDst(e, 0x11, 0x546, 0, ctx.CodeAddr(m.u32(label.p + 0x2c)), cond);
            br.cc = ((isOr ? ReaderOps.InvertCC(cc) : cc) & 0x1f) | ((isOr ? !inv : inv) ? 0x20 : 0);
            br.asks(cmp);
            e.flags = (e.flags & ~2) | 1 | (isOr ? 2 : 0);
            e.extra.Clear(); e.extra.AddRange(labels);
        } else if ((e.flags & 2) != 0 != isOr) {
            var behind = new List<Tu>();
            var br = e.last;
            while (br.kind == 0x1a) { behind.Insert(0, br); br = br.prev; }
            List<Tu> labels;
            if (behind.Count > 0) {
                br.next = m.tu(0); behind[0].prev = m.tu(0); e.last = br;
                labels = behind;
                if (to is { Count: > 0 }) { labels = new List<Tu>(to); labels.InsertRange(1, behind); }
            } else labels = to is { Count: > 0 } ? new List<Tu>(to) : new List<Tu> { ctx.NewLabel() };
            br.lead(labels[0]);          // ReplaceBranchTarget: out of the old label's list, into the new one's
            br.cc = (ReaderOps.InvertCC((int)(br.cc & 0x1f)) & 0x1f) | (~br.cc & 0x20);
            foreach (var l in e.extra) e.Append(l);
            e.extra.Clear(); e.extra.AddRange(labels);
            e.flags ^= 2;
        }
        ctx.stack.Pop();
    }

    static bool isUnsafeLeaf(Mem m, Tu o) {
        if (o.kind <= 4) {
            if (m.T(0xdce0) != 0 && o.kind is 1 or 2 && !o.sym.no && !o.sym.@base.no && m.u32(o.sym.@base.p + 4) != 0 && o.sym.cls == 4) return true;
            return o.isvolatile;
        }
        if (o.kind is 5 or 6) {
            if (o.isvolatile) return true;
            if ((m.u8(o.p + 0x3d) & 1) == 0) return true;
            return false;
        }
        return false;
    }

    static bool isUnsafeArm(Mem m, TupEntry e) {
        if (e.pre.Count > 0 || e.post.Count > 0) return true;
        for (var x = e.head.next; !x.no; x = x.next) {
            if (x.leaf) {
                if (isUnsafeLeaf(m, x)) return true;
                continue;
            }
            if (x.kind is 0xd or >= 0x16) continue;
            if (x.kind is not (0xc or 0x10)) return true;
            if (x.op is 0x534 or 0x510 or 0x535) return true;
            foreach (var d in x.dsts()) if (isUnsafeLeaf(m, d)) return true;
            foreach (var s in x.srcs()) if (isUnsafeLeaf(m, s)) return true;
        }
        return false;
    }

    /// <summary>RdrGetTuples, node 0xa0 (102b5d6e): `__assume(x)`. The value goes into the private list of a mark 0x58d, closed by its use 0x58e. A state or a list behind the value: nothing is left.
    /// `a && b`: every condition becomes an assume of its own; any other value with lists in front loses them</summary>
    public static void Assume(RdrCtx ctx, IlNode node) {
        var m = ctx.m; var e = ctx.stack.Pop(); bool state = false;
        for (var t = e.head.next; !t.no; t = t.next) state |= t.kind == 0x14;
        if (state || e.post.Count > 0) { ctx.stack.Push(new TupEntry(m)); return; }
        var v = ctx.TopStackDst(e);
        if (v.kind is 1 or 2 && v.sym.cls == 3 && v.sym.def.no && e.Empty && e.pre.Count > 0 && Chain(e.pre[0], v) is List<Tu> tests) {
            var sum = new TupEntry(m); sum.Append(m.make(0x19, 0x591, 0)); ctx.stack.Push(sum);          // the entry that collects them begins with a block mark, which stays in the list
            foreach (var b in tests) {
                var set = m.tu(m.u32(m.u32(b.p + 0x3c) + 0x10));
                if (e.pre[0].last == b) e.pre[0].last = b.prev;
                b.cut();
                var one = new TupEntry(m); one.Append(b);
                m.moveTree(set, b);
                var c = m.copy(b.prev.dst); c.fl = (c.fl & ~0x3c000L) | (long)(b.cc & 0xf) << 14;
                one.RemoveLast(); one.last = set; one.Append(c);
                ctx.stack.Push(one);
                ctx.PushLeaf(m.num(ctx.IntType, 1)); ctx.PushLeaf(m.num(ctx.IntType, 0));
                QuestionOp(ctx, null);
                var top = ctx.stack.Peek();
                Wrap(ctx, top, node.type, ctx.TopStackDst(top));
                ctx.TopStackMerge(listsOnly: true);
            }
            return;
        }
        e.pre.Clear();
        Wrap(ctx, e, node.type, v);
        if (v.kind == 7 && v.val == 0) {
            long end = ctx.endLabel != 0 ? m.u32(ctx.endLabel + 0x2c) : m.u32(ctx.NewLabel().p + 0x2c);
            ctx.MakeNoDst(e, 0x11, 0x54e, 0, ctx.CodeAddr(end));
            ctx.hasEndLabel = true;
            if (IlStream.InQuestion(node)) e.Append(m.num(ctx.IntType, 0));          // an arm of `?:` still needs a value
        }
        ctx.stack.Push(e);
    }

    /// <summary>the value and its use become the private list of the mark</summary>
    static void Wrap(RdrCtx ctx, TupEntry e, long type, Tu v) {
        var m = ctx.m; var use = ctx.Except(0x58e); m.w32(use.p + 0x10, type); use.append(v); e.Append(use);
        var inner = m.make(0x19, 0x591, 0); var first = e.head.next; inner.next = first; first.prev = inner;
        e.head.next = m.tu(0); e.last = e.head;
        var x = ctx.Except(0x58d); m.w32(x.p + 0x3c, inner.p); e.Append(x);
    }

    /// <summary>the tests of a chain `a && b` whose value is `t = 1`, .., label, `t = 0`, label: all have to lead to the label in front of `t = 0`; none = it is no such chain</summary>
    static List<Tu>? Chain(TupEntry l, Tu v) {
        if (l.last.kind != 0x1a) return null;
        var zero = l.last.prev; if (zero.op != 0x510 || zero.dst.cmp(v) != 0 || zero.src.kind != 7 || zero.src.val != 0) return null;
        var no = zero.prev; if (no.kind != 0x1a) return null;
        var o = new List<Tu>();
        for (var t = l.head.next; !t.no; t = t.next)
            if (t.kind == 0x11 && t.op is not 0x547 and not 0x54e) { if (t.m.u32(t.src.sym.p + 0x37) != no.p && t.src.label() != no) return null; o.Add(t); }
        return o;
    }

    /// <summary>RdrQuestionOp 10112720 (02.4.2): c ? A : B, also compare / && / || / ! as value (A = 1, B = 0).</summary>
    public static void QuestionOp(RdrCtx ctx, IlNode? node, long wantType = 0) {
        var m = ctx.m;
        var falseE = ctx.stack.Pop();
        var trueE = ctx.stack.Pop();
        var condE = ctx.stack.Pop();

        // Point 1: pending || exchanges the two arms
        bool pendingBranch = (condE.flags & 1) != 0;
        bool pendingOr = (condE.flags & 2) != 0;
        if (pendingBranch && pendingOr) {
            (trueE, falseE) = (falseE, trueE);
        }

        bool condHasPost = condE.post.Count > 0;
        bool armsUnsafe = pendingBranch || condHasPost || isUnsafeArm(m, trueE) || isUnsafeArm(m, falseE);

        // Determine arm values first (falseE then trueE, matching RdrQuestionOp 10112720 lines 74, 88) before GetCondCode (line 100)
        var fv = falseE.Empty ? m.tu(0) : ctx.TopStackDst(falseE);
        var tv = trueE.Empty ? m.tu(0) : ctx.TopStackDst(trueE);

        // Determine condition
        Tu cmp = m.tu(0);
        Tu condLeaf = m.tu(0);
        int cc = 1;
        bool inv = false;
        if (!pendingBranch) {
            ctx.stack.Push(condE);
            (cc, inv) = ReaderOps.GetCondCode(ctx, node ?? new IlNode());
            cmp = condE.last.leaf ? condE.last.sym.def : condE.last;
            condLeaf = ctx.TopStackDst(condE, allowCond: true);
            ctx.stack.Pop();
        }

        // Common type (point 4)
        long resType;
        if (wantType != 0) resType = wantType;
        else if (tv.no || tv.type == ctx.VoidType || fv.no || fv.type == ctx.VoidType) resType = ctx.VoidType;
        else if (tv.type == fv.type) resType = tv.type;
        else resType = ctx.TypeAryth(tv.type, fv.type);

        if (resType != ctx.VoidType) {
            tv = ctx.AddCvts(trueE, tv, resType);
            fv = ctx.AddCvts(falseE, fv, resType);
        }

        // Point 2: RdrCmpToSub 10198e60 (02.4.3): a != b ? a - b : const (speed) -> v = a - b; v != 0 ? v : const
        if (!armsUnsafe && !pendingBranch && !cmp.no && ctx.Optimizing && ctx.ForSpeed && fv.kind == 7 && cc is 1 or 2 &&
            tv.kind == 1 && !tv.sym.def.no && tv.sym.def.op == 0x52d && tv.sym.def.type == cmp.type) {
            var subDef = tv.sym.def;
            var s1 = subDef.src;
            var s2 = s1.no ? m.tu(0) : s1.next;
            var c1 = cmp.src;
            var c2 = c1.no ? m.tu(0) : c1.next;
            if (!s2.no && !c2.no && s1.cmp(c1) == 0 && s2.cmp(c2) == 0 && trueE.head.next == subDef && subDef == trueE.last) {
                var sv = ctx.MakeCompVar(subDef.type);
                subDef.replaceDst(subDef.dst, sv);
                trueE.RemoveLast();
                // Insert subDef BEFORE cmp in condE
                subDef.before(cmp);
                cmp.replace(c1, m.copy(sv));
                cmp.replace(c2, m.num(subDef.type, 0));
                tv = m.copy(sv);
            }
        }

        // Point 5: MscIsQuestionable (100ce380) + MscQuestionToAbs (1018ed30)
        long resCls = resType >> 12 & 0x1f;
        var quest = new Quest(m);
        bool canQuestion = !armsUnsafe && !pendingBranch && !cmp.no && resType != ctx.VoidType &&
            quest.able(cmp, tv, resType, fv, cc, same: false);
        if (canQuestion) {
            int qcc = ReaderOps.InvertCC(cc);
            var absVal = quest.abs(cmp, tv, fv, qcc);
            if (!absVal.no && resType == cmp.type) {
                long intrinId = (resType & 0x1ffff) switch {
                    0x1001 => 0xd,
                    0x1002 or 0x2002 => 0xe,
                    0x1004 or 0x2004 => 0xf,
                    0x1008 or 0x2008 => 0x32f,
                    0x5004 => 0x10,
                    0x5008 => 0x11,
                    _ => 0
                };
                if (intrinId != 0) {
                    var s1 = cmp.src;
                    var s2 = s1.no ? m.tu(0) : s1.next;
                    static bool isZeroLeaf(Tu o) => !o.no && ((o.kind == 7 && o.val == 0) || (o.kind == 8 && Num.real(o) == 0.0));
                    bool zeroFirst = isZeroLeaf(s1);
                    Tu valCmp = zeroFirst ? s2 : s1;
                    bool tvNeg = absVal == fv;
                    int effQcc = zeroFirst ? qcc switch { 3 => 4, 4 => 3, 5 => 6, 6 => 5, _ => qcc } : qcc;
                    bool negateAbs = (tvNeg && effQcc is 4 or 6) || (!tvNeg && effQcc is 3 or 5);
                    var argVal = m.copy(valCmp);
                    if (condE.last == cmp) condE.RemoveLast(); else cmp.remove();
                    var argT = ctx.MakeTmp(condE, 0x50d, resType, argVal);
                    var intr = ctx.MakeTmp(condE, 0x553, resType, m.copy(argT.dst));
                    intr.kind = 0x12;
                    m.w16(intr.p + 0x48, intrinId);
                    if (negateAbs) {
                        ctx.MakeTmp(condE, 0x516, resType, m.copy(intr.dst));
                    }
                    ctx.stack.Push(condE);
                    return;
                }
            }
            // 0x552 MakeTmpQuestion: relation = written one (inverse of leaf's false-way cc)
            condE.AppendList(trueE);
            condE.AppendList(falseE);
            var q = ctx.MakeTmp(condE, 0x552, resType, condLeaf, tv, fv);
            q.kind = 0x10;
            m.w8(q.p + 0x3c, qcc);
            m.w8(q.p + 0x3d, inv ? 1 : 0);
            ctx.stack.Push(condE);
            return;
        }

        // Point 6: branching diamond hoisted to pre lists
        var resE = new TupEntry(m);
        ctx.InsertPrelists(condE);
        if (condHasPost) ctx.AppendPostlists(condE);
        resE.AppendList(condE);

        Tu lblFalse;
        if (pendingBranch) {
            lblFalse = condE.extra[^1];
        } else {
            lblFalse = ctx.NewLabel();
            cmp.dst.fl &= ~((0xfL << 14) | 1L);
            condLeaf.fl &= ~(0xfL << 14);
            var br = ctx.MakeNoDst(resE, 0x11, 0x546, 0, ctx.CodeAddr(m.u32(lblFalse.p + 0x2c)), condLeaf);
            br.cc = (cc & 0x1f) | (inv ? 0x20 : 0);
            br.asks(cmp);
        }
        var lblEnd = ctx.NewLabel();

        Tu resVar = m.tu(0);
        if (resType != ctx.VoidType) {
            if (resCls is 6 or 7) {
                var lv = ctx.MakeLocalVar(resType, resType & 0xfff);
                resVar = ctx.SymLeaf(lv);
            } else {
                resVar = ctx.MakeCompVar(resType);
            }
        }

        // True arm
        ctx.InsertPrelists(trueE);
        resE.AppendList(trueE);
        ctx.AppendPostlists(trueE);
        if (!resVar.no) {
            if (resCls is 6 or 7) { var c = ctx.MakeIns(resE, 0x525, resType, m.copy(resVar), tv); c.kind = 0xd; }
            else ctx.MakeIns(resE, 0x510, resType, m.copy(resVar), tv);
        }
        ctx.MakeNoDst(resE, 0x11, 0x547, 0, ctx.CodeAddr(m.u32(lblEnd.p + 0x2c)));

        // False label(s) + False arm
        if (pendingBranch) {
            foreach (var l in condE.extra) resE.Append(l);
        } else {
            resE.Append(lblFalse);
        }
        ctx.InsertPrelists(falseE);
        resE.AppendList(falseE);
        ctx.AppendPostlists(falseE);
        if (!resVar.no) {
            if (resCls is 6 or 7) { var c = ctx.MakeIns(resE, 0x525, resType, m.copy(resVar), fv); c.kind = 0xd; }
            else ctx.MakeIns(resE, 0x510, resType, m.copy(resVar), fv);
        }
        resE.Append(lblEnd);

        // Hoist diamond to pre list, leave value as leaf
        var outE = new TupEntry(m);
        outE.pre.Add(resE);
        outE.Append(resVar.no ? m.num(ctx.IntType, 0) : m.copy(resVar));
        ctx.stack.Push(outE);
    }

    /// <summary>SwGenSwitch 101655d0 (02.4.4): switch dispatch (linear, sparse 0x550, jump table 0x550, binary).</summary>
    public static void Switch(RdrCtx ctx, IlNode node) {
        var m = ctx.m;
        var e = ctx.stack.Pop();
        var val = ctx.TopStackDst(e);
        var swVar = ctx.MakeCompVar(val.type);
        ctx.MakeIns(e, 0x510, val.type, swVar, val);

        long own = m.line;          // the dispatch carries the line of the switch, not that of its last statement
        // Read switch body into a separate list (recursive drive until 0x4c)
        var savedTail = ctx.listTail;
        var savedDef = ctx.switchDefault;
        var savedCases = new List<(long lo, long hi, Tu lbl)>(ctx.switchCases);
        ctx.switchDefault = null;
        ctx.switchCases.Clear();

        var bodyHead = m.make(0x19, 0x591, 0);
        ctx.listTail = bodyHead;
        RdrGetTuples.DriveSub(ctx);

        var defLbl = ctx.switchDefault;
        var rawCases = new List<(long lo, long hi, Tu lbl)>(ctx.switchCases);
        ctx.listTail = savedTail;
        ctx.switchDefault = savedDef;
        ctx.switchCases.Clear();
        ctx.switchCases.AddRange(savedCases);
        ctx.stack.Push(e);

        if (defLbl is null) throw new NotImplementedException("SwGenSwitch: missing default label");

        long reached = m.line; m.line = own;
        ReaderSwitch.run(ctx, e, swVar, rawCases.Select(c => (c.lo, c.lbl)).ToList(), defLbl); m.line = reached;

        // Append body behind dispatch
        for (var t = bodyHead.next; !t.no; ) {
            var nx = t.next;
            e.Append(t);
            t = nx;
        }
    }
}
