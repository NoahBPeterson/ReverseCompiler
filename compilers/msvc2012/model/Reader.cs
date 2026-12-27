using System;
using System.Collections.Generic;
namespace model;

/// <summary>RdrGetTuples 10129be0 (02.1.2): reads the front-end IL postfix stream and builds the first tuple list.</summary>
public static class RdrGetTuples {
    public const long at = 0x10129be0;
    public static long who(Mem m) => m.u32(m.arg[1]);
    public static long over(Mem m) => m.arg[3];

    public static void run(Mem m) {
        long ilmap = m.arg[0];
        long func = m.arg[1];
        var head = m.tu(m.arg[3]);
        int nest = unchecked((int)m.arg[4]);
        if (head.no || nest >= 0 || m.arg[5] == 0) return; // recursive call inside RdrFunction/switch: handled by top-level call
        runWith(m, ilmap, func, head, nest, true);
    }

    internal static void runWith(Mem m, long ilmap, long func, Tu head, int nest, bool topLevel = true) {
        var stream = new IlStream(m, ilmap, func);
        var ctx = new RdrCtx(m, func, stream, head, nest) { topLevel = topLevel };
        drive(ctx);
        stream.SyncBack();
    }

    /// <summary>the reader calls itself with its last argument 0 (the body of a switch, the arguments of a call): only a statement of the outermost list closes the scope of the temporaries</summary>
    public static void DriveSub(RdrCtx ctx) { bool top = ctx.topLevel; ctx.topLevel = false; drive(ctx); ctx.topLevel = top; }

    /// <summary>RDR_NODES=file: every node of the front end's stream is written there</summary>
    static readonly string? nodes = Environment.GetEnvironmentVariable("RDR_NODES");
    static string nameOf(Mem m, long fe) { try { return fe == 0 ? "-" : m.text(m.u32(fe + 4), 60); } catch (Exception) { return $"{fe:x}"; } }
    static void drive(RdrCtx ctx) {
        var m = ctx.m; bool summed = false, follows;
        while (true) {
            var node = ctx.stream.Next();
            if (node is null) break;
            follows = summed; summed = node.op == 0x2c && (node.type >> 12 & 0x1f) is 3 or 4 && node.op == 0x2c;      // 1012ad5e: the node before was a 0x2c with a pointer type
            int op = node.op;
            if (nodes is not null) System.IO.File.AppendAllText(nodes, $"{op:x} type {node.type:x} flags {node.flags:x} size {node.size:x} val {node.val:x} extra {node.extra:x} sym {nameOf(m, node.sym)}\n");
            int attrib = ctx.stream.NodeAttrib(op);

            // Post lists before branch/switch/return (02.1.2 point 1)
            if ((attrib & 0x8000) != 0 && op is not (0x3e or 0xbd) && ctx.stack.Count > 0 && ctx.stack.Peek().post.Count > 0) {
                ReaderCalls.EmitPostList(ctx, op, node);
            }

            switch (op) {
                case 0x02: ReaderOps.BinaryOp(ctx, 0x52c, node); break; // +
                case 0x03: ReaderOps.BinaryOp(ctx, 0x52d, node); break; // -
                case 0x04: ReaderOps.BinaryOp(ctx, 0x52e, node); break; // *
                case 0x05: ReaderOps.BinaryOp(ctx, 0x534, node); break; // /
                case 0x06: ReaderOps.BinaryOp(ctx, 0x535, node); break; // %
                case 0x08: ReaderOps.UnaryOp(ctx, 0x516); break;        // unary -
                case 0x09: ReaderOps.BinaryOp(ctx, 0x530, node); break; // <<
                case 0x0a: ReaderOps.BinaryOp(ctx, 0x537, node); break; // >>
                case 0x0b: ReaderOps.BinaryOp(ctx, 0x531, node); break; // &
                case 0x0c: ReaderOps.BinaryOp(ctx, 0x532, node); break; // |
                case 0x0d: ReaderOps.BinaryOp(ctx, 0x533, node); break; // ^
                case 0x0e: ReaderOps.UnaryOp(ctx, 0x515); break;        // ~

                case 0x0f: case 0x10: case 0x11: case 0x12: case 0x13:
                case 0x15: case 0x16: case 0x17: case 0x18: case 0x19:
                    ReaderCalls.OpEq(ctx, op, node);
                    break;

                case 0x35:
                case 0x36:
                    ReaderCalls.PostIncDec(ctx, op, node);
                    break;

                case 0x3e:
                case 0xbd:
                case 0x40:
                    ReaderCalls.Call(ctx, op, node);
                    break;

                case 0x55:
                    ReaderCalls.Argument(ctx, node);
                    break;

                case 0x1b:
                case 0x1c:
                    ReaderControl.ShortCircuit(ctx, op, node);
                    break;

                case 0x42:
                    ReaderControl.QuestionOp(ctx, node);
                    break;

                case 0x43: // colon of ?: (no work)
                    break;

                case 0x1a: { // !
                    var e = ctx.stack.Peek();
                    if ((e.flags & 1) != 0) {
                        e.flags ^= 2;
                    } else {
                        var (cc, inv) = ReaderOps.GetCondCode(ctx, node);
                        var dst = ctx.stack.Peek().last.dst;
                        int ncc = ReaderOps.InvertCC(cc);
                        dst.fl = (dst.fl & ~(0xfL << 14)) | ((long)ncc << 14);
                        dst.fl ^= 1;
                    }
                    break;
                }

                case 0x1f: case 0x20: case 0x21: case 0x22: case 0x23: case 0x24:
                    ReaderOps.CompareOp(ctx, op, node);
                    break;

                case 0x26:
                case 0xba:
                    ReaderOps.OpName(ctx, node);
                    break;

                case 0xb9: { // value of a name (RdrOpName + RdrExtract)
                    ReaderOps.OpName(ctx, node);
                    var e = ctx.stack.Peek();
                    var addr = ctx.TopStackDst(e);
                    var leaf = ctx.Extract(e, addr, node.type, node.size, node.flags, node.align);
                    e.Append(leaf);
                    // 10129fe6..1012af2a: from every `this` (symbol +9 bit 0) the distance to the object is taken off (T+0x108e4, value of node 0x99). RdrBinaryOp
                    // folds a distance of 0 away again, but not inside an index
                    if (m.u32(m.T(0x850) + 0x354) != 0 && leaf.kind == 2 && (leaf.sym.b9 & 1) != 0) {
                        ctx.PushLeaf(m.num(ctx.IntType, ctx.thisDistance));
                        ReaderOps.BinaryOp(ctx, 0x52d, node);
                    }
                    break;
                }

                case 0x27: ReaderOps.OpField(ctx, node); break;
                case 0x28: ReaderOps.OpIndex(ctx, node); break;

                case 0x29: { // label
                    var l = ctx.LabelFor(node.sym);
                    l.line = m.line;
                    ctx.PushLeaf(l);
                    break;
                }

                case 0x2c:
                case 0x34: { // conversion
                    var e = ctx.stack.Peek();
                    var v = ctx.TopStackDst(e, wantType: node.type);
                    v = ctx.AddCvts(e, v, node.type);
                    e.Append(v);
                    break;
                }

                case 0x30:
                case 0x5a: { // load through address (*)
                    var e = ctx.stack.Peek();
                    int bfFlags = e.flags & (4 | 0x100);
                    e.flags &= ~(4 | 0x100);
                    var addr = ctx.TopStackDst(e);
                    var leaf = ctx.Extract(e, addr, node.type, node.size, node.flags, node.align, mark200: op == 0x5a);
                    e.Append(leaf);
                    if ((bfFlags & 4) != 0) {
                        e.flags |= bfFlags;
                        ReaderOps.BitAccess(ctx, e);
                    }
                    break;
                }

                case 0x32:
                    ReaderOps.Assign(ctx, node);
                    if (follows && ctx.stack.Peek().last is { op: 0x510, dst: { kind: 2 } } to) to.dst.sym.bb |= 1;      // 1012af77
                    break;

                case 0x33: { // constant
                    if ((node.type >> 12 & 0x1f) == 5) {
                        ctx.PushLeaf(ctx.FloatConst(node.fval, node.fsize, node.type));
                    } else {
                        ctx.PushLeaf(m.num(node.type, node.val));
                    }
                    break;
                }
                case 0x66: ctx.PushLeaf(m.num(ctx.IntType, 0)); break;
                case 0x67: ctx.PushLeaf(m.num(ctx.IntType, node.val)); break;

                case 0x37: { // bit field: pops width (top) and position (below), hangs into extra, sets flag 4 (and 0x100 if size)
                    var widthE = ctx.stack.Pop();
                    var posE = ctx.stack.Pop();
                    var widthC = ctx.TopStackDst(widthE);
                    var posC = ctx.TopStackDst(posE);
                    var baseE = ctx.stack.Peek();
                    baseE.extra.Add(widthC);
                    baseE.extra.Add(posC);
                    baseE.flags |= 4;
                    if (node.size != 0) { baseE.flags |= 0x100; baseE.bitSize = node.size; }
                    break;
                }

                case 0x3b:
                    ReaderControl.Switch(ctx, node);
                    break;

                case 0x3c: { // switch default case
                    if (ctx.stack.Count > 0) ctx.stack.Pop();
                    ctx.switchDefault = ctx.LabelFor(node.sym);
                    break;
                }

                case 0x3d: { // switch case value
                    var ce = ctx.stack.Pop();
                    var cv = ctx.TopStackDst(ce);
                    ctx.switchCases.Add((cv.val, cv.val, ctx.LabelFor(node.sym)));
                    break;
                }

                case 0x38:
                case 0x39: { // conditional branch
                    var (cc, inv) = ReaderOps.GetCondCode(ctx, node);
                    if (op == 0x39) { cc = ReaderOps.InvertCC(cc); inv = !inv; }
                    var e = ctx.stack.Peek();
                    var cmp = e.last.op == 0x53d ? e.last : e.last.sym.def;
                    var cond = ctx.TopStackDst(e, allowCond: true);
                    // the jump reads a copy that keeps the mark of a `!`; only the compare's own result loses it
                    cmp.dst.fl &= ~((0xfL << 14) | 1L);
                    cond.fl &= ~(0xfL << 14);
                    var lbl = ctx.LabelFor(node.sym);
                    var br = ctx.MakeNoDst(e, 0x11, 0x546, 0, ctx.CodeAddr(node.sym), cond);
                    br.cc = (cc & 0x1f) | (inv ? 0x20 : 0);
                    br.asks(cmp);
                    break;
                }

                case 0x3a: { // goto
                    var e = ctx.PushNew();
                    ctx.MakeNoDst(e, 0x11, 0x547, 0, ctx.CodeAddr(node.sym));
                    break;
                }

                case 0x41: ReaderOps.Return(ctx, node); break;

                case 0x44: { // comma: a, b
                    // RdrGetTuples 10129be0, node 0x44: with the object of a member call on top, the first operand stands below the function's address
                    var b = ctx.stack.Pop(); var between = ctx.pendingObj != 0 ? ctx.stack.Pop() : null;
                    var a = ctx.stack.Pop(); if (between is not null) ctx.stack.Push(between);
                    ctx.EndOfExpr(a);
                    if (!a.Empty) ctx.RemoveNoEffect(a, a.last);
                    ctx.InsertPrelists(a);
                    ctx.AppendPostlists(a);
                    b.pre.Insert(0, a);
                    ctx.stack.Push(b);
                    break;
                }

                case 0x46: ReaderOps.Entry(ctx); ctx.thisDistance = ctx.nextDistance; ctx.nextDistance = 0; break;
                case 0x47: { // exit
                    if (ctx.hasEndLabel && ctx.endLabel != 0) {
                        var el = m.tu(ctx.endLabel);
                        el.line = m.line;
                        ctx.EmitOut(el);
                    }
                    var ex = m.make(0x18, 0x593, 0);
                    ex.line = m.line;
                    ctx.EmitOut(ex);
                    break;
                }

                case 0x4b: { // end of expression
                    if (ctx.stack.Count > 0) {
                        var e = ctx.stack.Pop();
                        ctx.EndOfExpr(e);
                        ctx.GenEntry(e);
                    }
                    break;
                }

                case 0x4c: // end of list
                    return;

                case 0x4f: ReaderOps.Pragma(ctx, node); break;
                case 0x56: Lines.file(m, node.sym); break;

                case 0x53: { // scope begin
                    ctx.nest++;
                    if (ctx.nest >= 2) {
                        // the marks carry the variables of the scope record T+0x108bc (+0 list, +4 next scope in the order of the text, +8 the one around it)
                        long inner = m.u32(m.T(0x108bc) + 4); m.w32(m.tls + 0x108bc, inner);
                        var p = Moves.pragma(m, 0x598, m.u32(inner));
                        p.line = 0;
                        ctx.EmitOut(p);
                    }
                    break;
                }
                case 0x54: { // scope end
                    if (ctx.nest >= 2) {
                        long done = m.T(0x108bc), around = m.u32(done + 8), follow = m.u32(done + 4);
                        var p = Moves.pragma(m, 0x599, m.u32(done));
                        m.w32(m.tls + 0x108bc, around); m.w32(around + 4, follow); if (follow != 0) m.w32(follow + 8, around);
                        p.line = m.line;
                        ctx.EmitOut(p);
                    }
                    ctx.nest--;
                    if (node.val == 0) return;
                    break;
                }

                case 0x99:
                case 0x9a:
                    ctx.pendingObj = op;
                    if (op == 0x99 && m.u32(m.T(0x850) + 0x354) != 0) ctx.nextDistance = (int)node.val;
                    break;

                case 0xa0: ReaderControl.Assume(ctx, node); break;

                case 0x9b: { // nameless object of the front end (do_allotemp 10116630)
                    long sz = (node.type >> 12 & 0x1f) is 6 or 7 ? node.size : (node.type & 0xfff);
                    var v = ctx.AlloTemp(node.extra, node.type, sz, node.align != 0 && node.align != 0xff ? node.align : 0, (node.flags & 0x2000) != 0);
                    ctx.PushLeaf(ctx.DataAddr(v));
                    break;
                }

                case 0x59: { // take the value now (barrier, 02.1.2)
                    var e = ctx.stack.Peek();
                    var v = ctx.TopStackDst(e);
                    if (v.isvolatile) v = m.copy(ctx.MakeTmp(e, 0x511, v.type, v).dst);
                    if (e.Empty && v.leaf) e.Append(v);
                    else ctx.MakeTmp(e, 0x517, v.type, v);
                    break;
                }

                case 0x5c:
                    ReaderOps.OpPushState(ctx, node);
                    break;

                case 0x5d:
                case 0x5e: {
                    var ex = ctx.Except(op == 0x5d ? 0x57a : 0x57b, record: true);
                    m.w32(m.u32(ex.p + 0x3c), node.val);
                    m.w32(m.u32(ex.p + 0x3c) + 8, node.extra);
                    ctx.PushLeaf(ex);
                    break;
                }

                case 0x60:
                case 0x62:
                    ctx.PushLeaf(ctx.Except(op == 0x60 ? 0x57d : 0x57f, record: true));
                    break;

                case 0x61: {
                    var ex = ctx.Except(0x57e, record: true);
                    long aux = m.u32(ex.p + 0x3c);
                    m.w32(aux, node.val);
                    m.w32(aux + 4, node.sym);
                    m.w32(aux + 8, node.extra);
                    // the variable that takes the thrown object is reached through the frame of the function around
                    if (node.val != 0) m.w8(node.val + 0x42, m.u8(node.val + 0x42) | 0x80);
                    ctx.PushLeaf(ex);
                    break;
                }

                case 0x8d: { // the condition of an __except: opened in front of the whole expression, closed by its value
                    var e = ctx.stack.Peek();
                    var open = new TupEntry(m); open.Append(ctx.Except(0x573)); e.pre.Insert(0, open);
                    var v = ctx.AddCvts(e, ctx.TopStackDst(e), ctx.IntType);
                    var close = ctx.Except(0x574); close.append(v); e.Append(close);
                    break;
                }

                case 0x8e:
                    if ((m.u8(ctx.func + 0xe8) & 2) != 0) throw new NotImplementedException("RdrGetTuples 102b5ccd: handler of managed code (0x586)");
                    ctx.PushLeaf(ctx.Except(0x56f));
                    break;

                case 0x8f: ctx.PushLeaf(ctx.Except(0x56d)); break;
                case 0x90: ctx.PushLeaf(ctx.Except(0x56e)); break;

                case 0xbc:
                    ReaderOps.OverflowCheck(ctx, node);
                    break;

                case 0x68: ReaderOps.BinaryOp(ctx, 0x52c, node, noFold: true); break;
                case 0x8b: ReaderOps.BinaryOp(ctx, 0x52d, node, noFold: true); break;

                default:
                    throw new NotImplementedException($"RdrGetTuples: op 0x{op:x}");
            }

            if ((attrib & 0x1000) != 0 && op is not (0x4b or 0x46 or 0x47 or 0x4c or 0x53 or 0x54) && ctx.stack.Count > 0) {
                var e = ctx.stack.Pop();
                ctx.GenEntry(e);
            }
        }
    }
}

/// <summary>End-to-end Chapter 02 chain: RdrGetTuples (10129be0) + RdrFinalCleanup (100debc0), compared at RdrReadProc:leave (the B/C handoff boundary).</summary>
public static class RdrFromStream {
    public const long at = 0x10129be0;
    public const bool chain = true;
    public const string until = "RdrReadProc:leave";
    public static long who(Mem m) => m.u32(m.arg[1]);
    public static long over(Mem m) => m.arg[3];

    public static void run(Mem m) {
        var head = m.tu(m.arg[3]);
        if (head.no || unchecked((int)m.arg[4]) >= 0 || m.arg[5] == 0) return;
        RdrGetTuples.runWith(m, m.arg[0], m.arg[1], head, -1);
        long p = (m.T(0xdca0) & 0xfff) | 0x1000;
        m.w32(m.tls + 0xdca0, p);
        m.w32(m.tls + 0xdca4, (p & 0xfff) | 0x2000);
        RdrFinalCleanup.clean(m, m.arg[1], head, 0, 0);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => SymbolTable.compare(a, b);
}
