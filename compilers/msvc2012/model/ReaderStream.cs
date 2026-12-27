using System;
using System.Collections.Generic;
namespace model;

/// <summary>Decoded node from the front-end IL postfix stream (tagNODE, 0x38 bytes, made by getattrib 10128b50).</summary>
public sealed class IlNode {
    public int op;
    public long type;
    public long richType;
    public int flags;     // 0x800 volatile, 0x1000 managed ptr, 0x2000 temp, 0x4000 union member
    public long size;     // block size in bytes (+0x10)
    public long val;      // 64-bit integer constant (+0x18)
    public double fval;   // float constant value (+0x18)
    public int fsize;     // 4 or 8 for float constants
    public long sym;      // tagSYMBOL* (+0x28)
    public long extra;    // second number / pragma kind / label / etc. (+0x2c)
    public byte align;    // alignment (+0x30)
    public string? text;  // string literal (0xa2 / pragma)
    public IlTree? tree;  // expression tree node (+0x34)
}

/// <summary>Expression tree node built by ILReader::RdrReadNextILExpression (101285c0, tagILTREE).</summary>
public sealed class IlTree {
    public int op;
    public IlTree? parent;
    public IlNode? node;
    public IlTree? right; // +0xc: last operand (or callee for arity 3)
    public IlTree? left;  // +0x10: first operand (or arg list head for arity 3)
    public List<IlTree>? args;
}

/// <summary>Front-end IL stream reader: models ILReader (101285c0), getattrib (10128b50), do_type (1007d490), read_pragma_info (101278c0), symtablook (1011fba0), rtread (1012cfc0), ParsePackLength (101c2b90).</summary>
public sealed class IlStream {
    readonly Mem m;
    readonly long func;
    readonly long symtab;
    readonly long mod;
    readonly long ilmap;
    long pos;
    bool eof;
    readonly Queue<IlNode> pending = new();
    readonly Stack<IlTree> treeStack = new();

    public IlStream(Mem m, long ilmap, long func) {
        this.m = m;
        this.ilmap = ilmap;
        this.func = func;
        this.symtab = m.u32(func + 0x18);
        this.mod = m.T(0x850);
        this.pos = m.u32(ilmap);
    }

    public long Pos => pos;
    public void SyncBack() => m.w32(ilmap, pos);

    public int NodeAttrib(int op) => (int)m.u16(m.at(0x100062f8) + op * 2);
    int IlAttrib(int op) => (int)m.u8(m.at(0x10006490) + op);

    byte u8() => (byte)m.u8(pos++);
    sbyte i8() => unchecked((sbyte)u8());

    short shread() {
        sbyte b = i8();
        if (b != -128) return b;
        byte lo = u8(), hi = u8();
        return unchecked((short)(lo | (hi << 8)));
    }

    int loread() {
        sbyte b = i8();
        if (b != -128) return b;
        byte b0 = u8(), b1 = u8(), b2 = u8(), b3 = u8();
        return unchecked(b0 | (b1 << 8) | (b2 << 16) | (b3 << 24));
    }

    long keyread() {
        unchecked {
            byte b0 = u8();
            sbyte b1 = i8();
            uint v = (uint)(b0 | ((byte)b1 << 8));
            if (b1 < 0) {
                byte b2 = u8(), b3 = u8();
                uint hi = (uint)(b2 | (b3 << 8));
                v = (v & 0x7fff) | (hi << 15);
            }
            return v;
        }
    }

    uint varint() {
        unchecked {
            uint v = 0;
            int sh = 0;
            while (true) {
                byte b = u8();
                v |= (uint)(b & 0x7f) << (sh & 31);
                sh += 7;
                if ((b & 0x80) == 0) break;
            }
            return v;
        }
    }

    void tiskip() {
        while ((u8() & 0x80) != 0) { }
    }

    /// <summary>symtablook 1011fba0: look up a front-end symbol by key in function symtab, then Symtab0.</summary>
    long symtablook(long key) {
        long s = lookupIn(symtab, key);
        if (s != 0) return s;
        return lookupIn(m.at(0x103e4e58), key);
    }

    long lookupIn(long tab, long key) {
        if (tab == m.at(0x103e4e58) && m.glob(0x103e78a4) != 0)
            throw new NotImplementedException("symtablook: LTCG");
        for (long p = m.u32(tab + (key & 0x3ff) * 4); p != 0; p = m.u32(p)) {
            if (m.u32(p + 0x28) == key) {
                if (m.u8(p + 0x34) == 0x21)
                    throw new NotImplementedException("symtablook: symlook alias 0x21");
                return p;
            }
        }
        return 0;
    }

    long parsePackLength(uint sz) => sz switch {
        8 => 0x6008,
        0x10 => m.glob(0x103e737c),
        0x11 => m.glob(0x103e7380),
        0x12 => m.glob(0x103e7384),
        0x1d => m.glob(0x103e7388),
        0x1e => m.glob(0x103e738c),
        0x1f => m.glob(0x103e7390),
        _ => m.glob(0x103e7378),
    };

    static bool keepsRichType(int op) => op is
        (>= 0xf and <= 0x19) or 0x27 or 0x2c or 0x30 or 0x31 or 0x32 or 0x33 or 0x34 or 0x35 or 0x36 or
        0x3c or 0x3e or 0x40 or 0x41 or 0x55 or 0x5a or 0x5c or 0x77 or 0x8d or 0x99 or 0x9a or 0x9b or
        0xa0 or 0xb9 or 0xbd;

    /// <summary>do_type 1007d490: decode type word, size, alignment, volatile/union flags.</summary>
    void doType(IlNode n) {
        byte b0 = u8();
        uint w;
        if ((b0 & 0x80) == 0) {
            w = b0;
        } else {
            byte b1 = u8();
            if ((b0 & 0x40) == 0) {
                w = ((uint)(b0 & 0x7f) << 8) | b1;
            } else {
                byte b2 = u8();
                w = ((((uint)(b1 & 0x7f) << 8) | (uint)(b0 & 0x7f)) << 8) | b2;
            }
        }
        int baseKind = (int)(w & 0xf);
        if ((w & 0x1000) != 0 && (NodeAttrib(n.op) & 0x400) != 0) n.flags |= 0x800;
        if (n.op == 0x27) n.flags |= 0x4000;
        if (baseKind == 0xc) {
            n.flags |= 0x1000;
            if ((m.u8(mod + 0x398) & 2) == 0) baseKind = 3;
            else throw new NotImplementedException("do_type: managed pointer");
        }
        uint sz = (w >> 4) & 0x1f;
        if (baseKind == 6 && sz == 0) sz = (uint)loread();
        if (m.u32(mod + 0x354) != 0) {
            if (keepsRichType(n.op)) n.richType = varint();
            else tiskip();
        }
        if (n.op == 0x27) return;
        byte al = (byte)((w >> 9) & 7);
        long t = baseKind switch {
            0 => m.glob(0x103e7378),
            1 => (sz & 0xfff) | 0x1000,
            2 => (sz & 0xfff) | 0x2000,
            3 or 0xb or 0xc => (sz & 0xfff) | ((m.T(0xdca0) >> 12 & 0x1f) << 12),
            4 => (sz & 0xfff) | ((m.T(0xdca4) >> 12 & 0x1f) << 12),
            5 or 0xa => (sz & 0xfff) | 0x5000,
            6 => sz < 0x1000 ? (sz & 0xfff) | 0x6000 : 0x6000,
            7 => sz == 0 ? m.glob(0x103e7394) : ((sz & 0xfff) | 0x6000),
            0xd => parsePackLength(sz),
            0xe => m.glob(0x103e7398),
            _ => throw new NotImplementedException($"do_type: baseKind {baseKind}"),
        };
        n.type = t;
        n.align = al;
        if ((w & 0x10000) != 0) n.flags |= 0x2000;
        long cls = t >> 12 & 0x1f;
        if (cls is 6 or 7) n.size = sz;
    }

    /// <summary>read_pragma_info 101278c0: read pragma payload according to Pragma_attrs table at 0x10006580.</summary>
    void readPragmaInfo(IlNode n) {
        sbyte pk = unchecked((sbyte)n.extra);
        long attrPtr = m.u32(m.at(0x10006580) + pk * 8);
        if (attrPtr == 0) return;
        for (; ; attrPtr++) {
            byte attr = (byte)m.u8(attrPtr);
            if (attr == 0) break;
            switch (attr) {
                case 0x6c: // line number
                    if (m.glob(0x103ea460) == 0) n.val = (ushort)shread();
                    else n.val = loread();
                    break;
                case 0x14:
                case 0x1f:
                    n.val = loread();
                    break;
                case 0x15:
                case 0x1d:
                    n.val = shread();
                    break;
                case 0xe:
                    n.val = shread();
                    break;
                case 0x73: { // source file key
                    long k = keyread();
                    long p = m.u32(mod + 0x2c + (k % 0x7f) * 4);
                    while (p != 0 && m.u32(p + 4) != k) p = m.u32(p);
                    n.sym = p;
                    n.op = 0x56;
                    break;
                }
                case 0x1e: { // warning pragma
                    sbyte c = i8();
                    while (c != 0xf) {
                        keyread();
                        while (loread() != 0) { }
                        c = i8();
                    }
                    break;
                }
                case 0x1a: {
                    short cnt = shread();
                    n.size = cnt;
                    for (int i = 0; i < cnt; i++) { keyread(); shread(); }
                    break;
                }
                case 0xc: {
                    short len = shread();
                    pos += len;
                    break;
                }
                default:
                    throw new NotImplementedException($"read_pragma_info: attr 0x{attr:x} for pragma 0x{(byte)pk:x}");
            }
        }
    }

    /// <summary>getattrib 10128b50: read one node from the IL stream.</summary>
    IlNode getattrib(int op) {
        var n = new IlNode { op = op, type = m.glob(0x103e81d4) };
        int kind = IlAttrib(op);
        switch (kind) {
            case 0: break;
            case 1: doType(n); break;
            case 2:
                if (m.glob(0x103ea450) != 0 || op != 0x42) n.sym = symtablook(keyread());
                break;
            case 3:
                n.sym = symtablook(keyread());
                doType(n);
                pos += 2;
                break;
            case 4:
                n.sym = symtablook(keyread());
                pos += 1;
                break;
            case 5:
                doType(n);
                pos += 1;
                break;
            case 6: {
                doType(n);
                if ((n.type & 0x1f000) == 0x5000) {
                    byte[] rb = new byte[8];
                    for (int i = 0; i < 8; i++) rb[i] = u8();
                    ushort rsz = (ushort)(u8() | (u8() << 8));
                    n.type = (5L << 12) | (rsz & 0xfff);
                    double d = BitConverter.ToDouble(rb, 0);
                    if (n.type == m.glob(0x103e7374)) { n.fval = (float)d; n.fsize = 4; }
                    else { n.fval = d; n.fsize = 8; }
                } else if ((n.type & 0xfff) == 8) {
                    sbyte b = i8();
                    if (b != -128) n.val = b;
                    else {
                        byte[] qb = new byte[8];
                        for (int i = 0; i < 8; i++) qb[i] = u8();
                        n.val = BitConverter.ToInt64(qb, 0);
                    }
                } else {
                    n.val = loread();
                }
                break;
            }
            case 7:
                doType(n);
                n.sym = symtablook(keyread());
                break;
            case 8:
                n.sym = symtablook(keyread());
                break;
            case 9:
                doType(n);
                n.extra = u8();
                break;
            case 10:
                n.extra = u8();
                break;
            case 0xc:
                n.extra = (ushort)shread();
                readPragmaInfo(n);
                break;
            case 0xd:
                n.val = loread();
                break;
            case 0xe:
                doType(n);
                n.sym = symtablook(keyread());
                n.extra = symtablook(keyread());
                break;
            case 0xf:
                shread();
                break;
            case 0x11:
                n.val = loread();
                break;
            case 0x12:
                doType(n);
                n.extra = keyread();
                break;
            case 0x13:
                doType(n);
                n.extra = loread();
                break;
            case 0x14:
                n.val = loread();
                n.extra = loread();
                break;
            case 0x15:
                n.val = symtablook(keyread());
                n.sym = symtablook(keyread());
                n.extra = shread();
                break;
            case 0x17: {
                int len = loread();
                var chars = new char[len];
                for (int i = 0; i < len; i++) chars[i] = (char)u8();
                u8(); // NUL
                n.text = new string(chars);
                break;
            }
            case 0x18:
                n.sym = symtablook(keyread());
                doType(n);
                break;
            case 0x19:
                doType(n);
                n.extra = u8();
                n.richType = m.glob(0x103ea420) == 0 ? shread() : loread();
                break;
            case 0x1a: {
                int cnt = loread();
                for (int i = 0; i < cnt; i++) while ((u8() & 0x80) != 0) { }
                break;
            }
            case 0x1b:
                n.val = loread();
                n.sym = symtablook(keyread());
                break;
            case 0x1c:
                doType(n);
                if (m.u32(mod + 0x354) != 0) n.val = loread();
                break;
            case 0x1d:
                n.size = m.glob(0x103ea478) != 0 ? i8() : 0;
                break;
            default:
                throw new NotImplementedException($"getattrib: kind 0x{kind:x} for op 0x{op:x}");
        }
        return n;
    }

    /// <summary>ILReader::RdrReadNextILExpression 101285c0: read one full expression/statement into the pending queue while building its IlTree.</summary>
    IlTree? readExpr() {
        while (true) {
            IlNode? n;
            if (!eof) {
                byte op = u8();
                if (op == 0xff) throw new Exception("ILReader: unexpected 0xff");
                if (op == 0x4d) { eof = true; n = null; }
                else n = getattrib(op);
            } else {
                n = null;
            }
            if (n is null) return null;
            pending.Enqueue(n);
            var t = new IlTree { op = n.op, node = n };
            n.tree = t;
            if ((t.op is 0x3c or 0x3d) && treeStack.Count > 0) treeStack.Pop();
            int arity = NodeAttrib(t.op) & 3;
            switch (arity) {
                case 2: // 0 operands (leaf)
                    treeStack.Push(t);
                    break;
                case 1: // 1 operand
                    if (treeStack.Count > 0) { t.right = treeStack.Pop(); t.right.parent = t; }
                    treeStack.Push(t);
                    break;
                case 0: // 2 operands
                    if (treeStack.Count > 0) { t.left = treeStack.Pop(); t.left.parent = t; }
                    if (treeStack.Count > 0) { t.right = treeStack.Pop(); t.right.parent = t; }
                    treeStack.Push(t);
                    break;
                case 3: { // call / list
                    if (treeStack.Count > 0) { t.right = treeStack.Pop(); t.right.parent = t; }
                    var sentinel = new IlTree { op = 0x57 };
                    treeStack.Push(sentinel);
                    var end = readExpr();
                    if (end is null || end.op != 0x4c) throw new Exception("ILReader: expected 0x4c");
                    treeStack.Push(end);
                    t.args = new();
                    while (true) {
                        var item = treeStack.Pop();
                        item.parent = t;
                        if (item.op == 0x57) break;
                        t.args.Add(item);
                    }
                    treeStack.Push(t);
                    break;
                }
            }
            if (t.op == 0x4b || (NodeAttrib(t.op) & 0x1000) != 0) {
                return treeStack.Count > 0 ? treeStack.Pop() : t;
            }
        }
    }

    public IlNode? Next() {
        if (pending.Count == 0) {
            treeStack.Clear();
            readExpr();
        }
        return pending.Count > 0 ? pending.Dequeue() : null;
    }

    /// <summary>an operator `?:` (0x42) stands above the node</summary>
    public static bool InQuestion(IlNode n) { for (var p = n.tree?.parent; p != null; p = p.parent) if (p.op == 0x42) return true; return false; }

    /// <summary>True when node is 0x27 (member) or lies under a 0x28 subscript (02.3.1 point 6).</summary>
    public static bool InKeptTree(IlNode n) {
        if (n.op == 0x27) return true;
        var cur = n.tree;
        while (cur?.parent is { } p) {
            if (p.op == 0x28 && p.left == cur) return true; // the index, not the array (probe sb1.cpp)
            cur = p;
        }
        return false;
    }
}
