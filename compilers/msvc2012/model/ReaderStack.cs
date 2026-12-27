using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>One entry on the reader's tuple stack (tagTUPSTACK, 02.0 / 02.2).</summary>
public sealed class TupEntry {
    public Tu head;                     // dummy BLOCK tuple at head of this entry's list
    public Tu last;                     // last tuple in this entry's list (value = leaf or instr)
    public int flags;                   // 1 pending &&/||, 2 || (true-jump), 4 bitfield, 0x20 assigned, 0x40 no C4706, 0x80 folded, 0x100 sized bitfield
    public readonly List<Tu> extra = new();  // pending &&/|| labels, or bitfield (width, pos)
    public readonly List<TupEntry> pre = new();
    public readonly List<TupEntry> post = new();
    public long bitSize;                // for 0x37 with size (flag 0x100)

    public TupEntry(Mem m) {
        head = m.make(0x19, 0x591, 0);
        last = head;
    }

    public bool Empty => last == head;

    public void Append(Tu t) {
        t.prev = last;
        t.next = t.m.tu(0);
        last.next = t;
        last = t;
    }

    public void AppendList(TupEntry other) {
        if (other.Empty) return;
        var first = other.head.next;
        first.prev = last;
        last.next = first;
        last = other.last;
        other.head.next = first.m.tu(0);
        other.last = other.head;
    }

    public void PrependList(TupEntry other) {
        if (other.Empty) return;
        var oFirst = other.head.next;
        var oLast = other.last;
        if (Empty) {
            head.next = oFirst;
            oFirst.prev = head;
            last = oLast;
        } else {
            var myFirst = head.next;
            head.next = oFirst;
            oFirst.prev = head;
            oLast.next = myFirst;
            myFirst.prev = oLast;
        }
        other.head.next = oFirst.m.tu(0);
        other.last = other.head;
    }

    public void RemoveLast() {
        if (Empty) return;
        var p = last.prev;
        p.next = last.m.tu(0);
        last.prev = last.m.tu(0);
        last.next = last.m.tu(0);
        last = p;
    }
}

/// <summary>Core reader state, symbol lookup/creation, type arithmetic, tuple stack operations, and value/address extraction (02.2, 02.3).</summary>
public sealed class RdrCtx {
    public readonly Mem m;
    public readonly long func;
    public readonly IlStream stream;
    public readonly Stack<TupEntry> stack = new();
    public readonly Dictionary<long, Tu> labels = new(); // feSym -> LABEL tuple
    public readonly Dictionary<long, Sy> allotemps = new(); // 0x9b key -> local Sy
    public Tu? switchDefault;
    public readonly List<(long lo, long hi, Tu lbl)> switchCases = new();
    public Tu listTail;
    public int nest;
    public bool topLevel = true;
    /// <summary>distance of `this` to the object: value of node 0x99 (1012ae3b), taken over at the entry (T+0x108e4)</summary>
    public long nextDistance, thisDistance;
    public bool hasEndLabel;
    public long endLabel;      // LABEL tuple at TLS+0x108c8
    public long curScope;      // TLS+0x108bc
    public long excScope;      // TLS+0x108c0
    public long pendingObj;    // 0x99 / 0x9a / 0xbb pending kind
    public readonly List<TupEntry> argStack = new();

    public RdrCtx(Mem m, long func, IlStream stream, Tu head, int nest) {
        this.m = m;
        this.func = func;
        this.stream = stream;
        this.listTail = head;
        this.nest = nest;
        this.endLabel = m.T(0x108c8);
        this.curScope = m.T(0x108bc);
        this.excScope = m.T(0x108c0);
    }

    public long IntType => m.glob(0x103ea4bc);    // 0x1004
    public long UIntType => m.glob(0x103ea4b4);   // 0x2004
    public long PtrType => m.T(0xdca0);           // 0x3008 while reading
    public long UPtrType => m.T(0xdca4);          // 0x4008 while reading
    public long VoidType => m.glob(0x103ea4b8);
    public long NoType => m.glob(0x103ea4cc);
    public bool Optimizing => m.T(0xdcf4) != 0;
    public bool ForSpeed => m.T(0xdd08) != 0;

    public TupEntry PushNew() { var e = new TupEntry(m); stack.Push(e); return e; }
    public TupEntry PushLeaf(Tu leaf) { var e = PushNew(); e.Append(leaf); return e; }

    /// <summary>Insert a tuple into an entry's list at its tail.</summary>
    public Tu Emit(TupEntry e, Tu t) { e.Append(t); return t; }

    /// <summary>Emit a tuple directly into the output function list.</summary>
    public Tu EmitOut(Tu t) {
        if (!listTail.next.no) {
            t.after(listTail);
        } else {
            t.prev = listTail;
            t.next = m.tu(0);
            listTail.next = t;
        }
        listTail = t;
        return t;
    }

    /// <summary>Make an instruction with no destination (return, branch, goto, void call) and append it to an entry.</summary>
    public Tu MakeNoDst(TupEntry? e, long kind, long op, long type, params Tu[] srcs) {
        var x = m.make(kind, op, type);
        x.bd = 1;
        Tu? last = null;
        foreach (var s in srcs) {
            var y = m.use(s);
            if (last is null) x.src = y; else last.next = y;
            last = y;
        }
        foreach (var o in srcs.Length > 0 ? x.srcs().ToList() : []) m.regsOf(x, o);
        x.line = m.line;
        e?.Append(x);
        // the end of Tuple::MakeBranch 10111740: the jump enters the list of its label
        if (kind == 0x11 && op is >= 0x548 and <= 0x54f) x.bd |= 8;
        if (kind == 0x11 && x.src.kind == 4) Flow.hook(x, LabelFor(m.u32(x.src.p + 0x24)));
        return x;
    }

    /// <summary>Make an instruction and append it to an entry (not yet in the function list).</summary>
    public Tu MakeIns(TupEntry e, long op, long type, Tu dst, params Tu[] srcs) {
        var x = m.ins(op, type, dst, m.tu(0), srcs);
        e.Append(x);
        return x;
    }

    /// <summary>MakeTmpMbUnary 1016e170 (02.7): block of 1, 2, 4, 8 bytes gets a tree temporary, others a compiler variable.</summary>
    public Tu MakeTmpMb(TupEntry e, long op, long type, long size, Tu src) {
        long sz = size != 0 ? size : (type & 0xfff);
        Tu x;
        if (sz is 1 or 2 or 4 or 8) {
            x = MakeTmp(e, op, type, src);
        } else {
            var cv = MakeCompVar(type);
            x = MakeIns(e, op, type, cv, src);
            cv.sym.def = x;
        }
        x.kind = 0xd;
        return x;
    }

    /// <summary>Make an instruction with a fresh tree temporary destination and append it to an entry.</summary>
    public Tu MakeTmp(TupEntry e, long op, long type, params Tu[] srcs) {
        var x = m.tmp(op, type, m.tu(0), srcs);
        e.Append(x);
        return x;
    }

    /// <summary>Make a compiler variable (SYM leaf, class 3, no def link).</summary>
    public Tu MakeCompVar(long type) => m.variable(type);

    /// <summary>do_allotemp 10116630: reuse or create a nameless local variable keyed by node.extra (0x9b).</summary>
    public Sy AlloTemp(long key, long type, long size, long align, bool mustAlign = false) {
        if (key != 0 && allotemps.TryGetValue(key, out var existing)) return existing;
        // 10116630 line 25: look up existing FE symbol in func->symtab (func+0x18) by key before allocating a new one
        long fe = 0;
        if (key != 0) {
            long symtab = m.u32(func + 0x18);
            if (symtab != 0) {
                for (long p = m.u32(symtab + (key & 0x3ff) * 4); p != 0; p = m.u32(p)) {
                    if (m.u32(p + 0x28) == key) { fe = p; break; }
                }
            }
        }
        Sy v;
        if (fe != 0) {
            v = UserVar(fe);
            long node = m.alloc(8);
            m.w32(node, m.T(0x108c0));
            m.w32(node + 4, fe);
            m.w32(m.tls + 0x108c0, node);
        } else {
            v = MakeLocalVar(type, size, align, mustAlign);
        }
        if (key != 0) allotemps[key] = v;
        return v;
    }

    /// <summary>Make a user variable (class 4) for structs/temps (do_allotemp / newnametab).</summary>
    public Sy MakeLocalVar(long type, long size = 0, long align = 0, bool mustAlign = false) {
        if (size == 0) size = type & 0xfff;
        long natAl = (long)Math.Log2(Math.Clamp(size, 1, 8)) + 1;
        long effAl = align != 0 ? align : natAl;
        long fe = Moves.name(m, Moves.kind(type), size, 0, mustAlign ? effAl : 0);
        if (!mustAlign && effAl != natAl) m.w8(fe + 0x40, (m.u8(fe + 0x40) & 0xf) | (((effAl - 1) & 0xf) << 4));
        if (mustAlign) m.w8(fe + 0x42, m.u8(fe + 0x42) | 0x20);
        var v = m.fresh(4);
        m.w32(v.p + 4, fe);
        Moves.stands(m, fe, v);
        v.cls = 4;
        v.@base = v;
        v.type = type;
        v.size = size;
        v.align = effAl;
        if (mustAlign) v.bb |= 0x10;
        if (((type >> 12) & 0x1f) is 3 or 4) { v.ba |= 8; v.bb |= 0x20; }
        long node = m.alloc(8);
        m.w32(node, m.T(0x108c0));
        m.w32(node + 4, fe);
        m.w32(m.tls + 0x108c0, node);
        return v;
    }

    /// <summary>SymMakeUserVar 100a8210: get or create the back-end Sy for a front-end tagSYMBOL*.</summary>
    public Sy UserVar(long f) {
        long at = m.tls + 0x858 + (m.u32(f + 0x28) & 0x3ff) * 4;
        long e = m.u32(at);
        while (e != 0 && m.u32(e + 4) != f) e = m.u32(e);
        if (e != 0 && m.u32(e + 8) is var have && have != 0) return m.sy(have);

        long kind = m.u8(f + 0x34);
        long k = m.u16(f + 0x3b) & 0x1f;
        long L = m.u32(f + 0x3b) >> 5 & 0xf;
        long size = kind == 4 ? m.u32(f + 0x44) : m.u32(f + 0x1c);
        long c = kind switch {
            1 => (m.u8(f + 0x3f) >> 1 & 7) switch {
                1 => 4,
                2 or 6 => L == 4 ? 8 : 7,
                3 => 5,
                4 or 7 => L is 1 or 2 ? 7 : L == 4 ? 8 : 9,
                5 => (m.u32(f + 0x20) & 0x20) != 0 ? 7 : 5,
                _ => 0,
            },
            2 => 4,
            3 => 0xb,
            4 => 0xa,
            _ => 0,
        };
        var v = m.fresh(c);
        Moves.stands(m, f, v);
        m.w32(v.p + 4, f);
        v.cls = c;
        v.@base = v;
        long n = size & 0xfff;
        long type;
        if (kind == 3) {
            type = m.glob(0x103f33a4);
            size = 4;
        } else {
            v.align = (kind is 1 or 2 or 8 ? m.u8(f + 0x40) >> 4 : kind == 4 ? 3 : 0) + 1;
            type = k switch {
                0 => m.glob(0x103e7378),
                1 or 2 => n | k << 12,
                3 or 0xb or 0xc => (m.T(0xdca0) & 0x1f000) | n,
                4 => (m.T(0xdca4) & 0x1f000) | n,
                5 or 0xa => n | 0x5000,
                6 => 0x6000 | (size < 0x1000 ? n : 0),
                7 => size == 0 ? m.glob(0x103e7394) : (0x6000 | (size < 0x1000 ? n : 0)),
                0xe => m.glob(0x103e7398),
                0x11 => m.glob(0x103e7384),
                0x12 => m.glob(0x103e7380),
                0x13 => m.glob(0x103e737c),
                0x14 => m.glob(0x103e7388),
                0x15 => m.glob(0x103e7390),
                0x16 => m.glob(0x103e738c),
                _ => throw new NotImplementedException($"SymMakeUserVar: type {k:x}"),
            };
        }
        v.type = type;
        v.size = size;
        v.bb = (v.bb & 0xef) | (kind == 1 ? (m.u8(f + 0x42) >> 1 & 0x10) : 0);
        if (k == 0xc) m.w8(v.p + 0x31, m.u8(v.p + 0x31) | 1);
        if (c is 7 or 8) {
            long sec = m.u32(f + 0xc);
            bool ro = sec != 0 && (m.u32(sec + 0x52) is var cc && (cc == 0 || (cc & 0x80000000) == 0)) && m.u8(sec + 0x4c) is 0 or 4 or 5 or 0x1b or 0x1f or 0x20 or 0x23;
            if (ro) v.bb |= 0x80;
            else m.put(m.u32(m.T(0x11534) + 0x48), v.id);
        }
        if (kind == 1 && k is 3 or 0xc or 4) { v.ba |= 8; v.bb |= 0x20; }
        return v;
    }

    /// <summary>Get or create the LABEL tuple for a front-end label tagSYMBOL* (02.4.5).</summary>
    public Tu LabelFor(long feSym) {
        if (labels.TryGetValue(feSym, out var l)) return l;
        long existing = m.u32(feSym + 0x37);
        if (existing != 0) { l = m.tu(existing); labels[feSym] = l; return l; }
        l = m.make(0x1a, 0x590, 0);
        m.w32(l.p + 0x2c, feSym);
        m.w32(feSym + 0x37, l.p);
        labels[feSym] = l;
        return l;
    }

    /// <summary>Create a fresh internal LABEL tuple (funcnewlabel 1008cf40 -> newlabel 101231f0).</summary>
    public Tu NewLabel() {
        long s = m.alloc(0x60), k = m.key();
        m.w8(s + 0x34, 3);
        m.w8(s + 0x35, 0x20);
        m.w32(s + 0x28, k);
        long tab = m.u32(func + 0x18);
        if (tab != 0) { long b = tab + (k & 0x3ff) * 4; m.w32(s, m.u32(b)); m.w32(b, s); }
        var l = m.make(0x1a, 0x590, 0);
        m.w32(l.p + 0x2c, s);
        m.w32(s + 0x37, l.p);
        return l;
    }

    /// <summary>Make a CODEADDR operand pointing to a label or function symbol.</summary>
    public Tu CodeAddr(long feSym) {
        var a = m.make(4, 0x506, feSym != 0 && m.u8(feSym + 0x34) == 3 ? 0 : PtrType);
        m.w32(a.p + 0x24, feSym);
        return a;
    }

    /// <summary>Make a DATAADDR operand for a variable symbol (MakeUserAddr 10048030).</summary>
    public Tu DataAddr(Sy v, long off = 0) {
        var a = m.make(3, m.addresses(v), PtrType);
        a.sym = v;
        if (off != 0) m.w32(a.p + 0x28, off);
        return a;
    }

    /// <summary>Make a SYM operand for a variable symbol.</summary>
    public Tu SymLeaf(Sy v, long type = 0) {
        long t = type != 0 ? type : v.type;
        var a = m.make(2, m.reads(v), t);
        a.sym = v;
        return a;
    }

    /// <summary>Make a float constant operand (MakeFloatConst).</summary>
    public Tu FloatConst(double val, int sz, long type) {
        var c = m.make(8, 0x4f9, type);
        Num.real(c, sz == 4 ? (float)val : val);
        m.w16(c.p + 0x2e, sz);
        return c;
    }

    /// <summary>type_aryth 10163160 (02.3.1 point 2).</summary>
    public long TypeAryth(long a, long b) {
        long ca = a >> 12 & 0x1f, cb = b >> 12 & 0x1f;
        long sa = a & 0xfff, sb = b & 0xfff;
        bool pa = ca is 3 or 4, pb = cb is 3 or 4;
        if (pa && pb) return 0x1000 | Math.Max(sa, sb);
        if (pa) return a;
        if (pb) return b;
        if (ca == 5 && cb == 5) return sa >= sb ? a : b;
        if (ca == 5) return a;
        if (cb == 5) return b;
        if (sa != sb) return sa > sb ? a : b;
        return ca == 2 ? a : b;
    }

    /// <summary>RdrAddCvts 10149ae0 (02.3.2): convert operand `a` to type `T`, appending any new CONV to `e`.</summary>
    public Tu AddCvts(TupEntry e, Tu a, long T) {
        long kt = T >> 12 & 0x1f, ka = a.cls;
        long nt = T & 0xfff, na = a.size;
        if (a.isvolatile) {
            Tu load;
            if (ka is 6 or 7) {
                load = MakeTmp(e, 0x527, a.type, a);
                load.kind = 0xd;
            } else {
                load = MakeTmp(e, 0x511, a.type, a);
            }
            a = m.copy(load.dst);
        }
        if (T == a.type) return a;
        if (a.kind == 7 && kt is >= 1 and <= 4) return m.num(T, a.val);
        if (kt is 6 or 7 || ka is 6 or 7) { m.recast(a, T); return a; }
        if (kt == 5) {
            if (ka == 5) {
                if (na == nt) { m.recast(a, T); return a; }
                return m.copy(MakeTmp(e, 0x514, T, a).dst);
            }
            if (na < 4) a = m.copy(MakeTmp(e, 0x514, IntType, a).dst);
            return m.copy(MakeTmp(e, 0x514, T, a).dst);
        }
        if (ka == 5) {
            // RdrAddCvts 10149ae0: a rounding (0x517) in front of the conversion to a whole number falls away
            var d = a.kind == 1 && a.phys.p != 0 && a.sym.cls == 3 ? a.sym.def : m.tu(0);
            if (!d.no && d.op == 0x517) { a = m.copy(d.src); if (e.last == d) e.RemoveLast(); else d.remove(); }
            return m.copy(MakeTmp(e, 0x514, T, a).dst);
        }
        // Check folding two conversions (02.3.2)
        if (a.kind == 1 && !a.sym.def.no && a.sym.def.op == 0x514) {
            var d = a.sym.def;
            var f = d.src;
            if (na >= nt && f.size >= nt && f.cls is >= 1 and <= 4 && f.size <= 8) {
                if (e.last == d) e.RemoveLast(); else d.remove();
                m.free(d.dst.sym.@base);
                a = m.copy(f);
                a.fl &= ~0x40L;
                na = a.size;
                ka = a.cls;
                if (T == a.type) return a;
            } else if (f.size <= na && !(ka == 2 && f.cls == 1) && f.cls != 5) {
                m.free(a.sym.@base);
                var s = m.temp(T);
                var r = m.reg(T, s);
                m.w32(r.p + 0x28, s.p);
                d.replaceDst(d.dst, r);
                d.type = T;
                m.defines(s, d);
                return m.copy(r);
            }
        }
        if (nt == na || (nt < na && na <= 8 && m.T(0xdcd8) == 0)) {
            m.recast(a, T);
            return a;
        }
        if (nt > 8 && na < 8) a = m.copy(MakeTmp(e, 0x514, IntType, a).dst);
        return m.copy(MakeTmp(e, 0x514, T, a).dst);
    }

    /// <summary>10148bbc: the sum behind a calculated address, when it is the address of a variable + a constant (symbol without the mark +0xa bit 6)</summary>
    static Tu? Sum(Tu addr) {
        var m = addr.m; var x = addr.sym.def;
        if (x.no || x.op != 0x52c || x.src.kind != 3) return null;
        var c = x.src.next;
        return c.kind == 7 && m.i32(c.p + 0x28) >= 0 && (m.u8(x.src.sym.p + 0xa) & 0x40) == 0 ? x : null;
    }

    /// <summary>RdrExtract 10148a80 (02.3.9): address -> object operand.</summary>
    public Tu Extract(TupEntry e, Tu addr, long type, long size, int nodeFlags, byte align, bool mark200 = false) {
        Tu res;
        if (addr.kind == 3) {
            // Address of a variable (+ optional offset) -> SymMakeEquiv
            long off = m.i32(addr.p + 0x28);
            if (off >= 0) {
                var eq = m.part(addr.sym, off, type, size != 0 ? size : type & 0xfff);
                res = SymLeaf(eq, type);
            } else {
                res = m.ea(6, 0x4fe, type, null, addr, m.tu(0), 0, 1);
            }
        } else if (addr.kind == 7) {
            var mv = MakeTmp(e, 0x510, addr.type, addr);
            res = m.ea(6, 0x4fe, type, null, m.copy(mv.dst), m.tu(0), 0, 1);
        } else if (addr.kind == 6) {
            var mv = MakeTmp(e, 0x510, addr.type, addr);
            res = m.ea(6, 0x4fe, type, null, m.copy(mv.dst), m.tu(0), 0, 1);
        } else if (addr.kind == 1 && Sum(addr) is Tu sum) {
            // 10148d50: address of a variable + a constant that is not negative = a part of the variable; the sum goes, and with it a union mark on its result
            var at = sum.src;
            res = SymLeaf(m.part(at.sym, m.i32(at.next.p + 0x28), type, size != 0 ? size : type & 0xfff), type);
            if (e.last == sum) e.RemoveLast(); else sum.remove();
            if ((nodeFlags & 0x800) != 0) res.fl |= 0x100;
            if (mark200) res.fl |= 0x200;
            return res;
        } else {
            res = m.ea(6, 0x4fe, type, null, addr, m.tu(0), 0, 1);
        }
        if ((nodeFlags & 0x800) != 0) res.fl |= 0x100;
        if (res.kind == 2 && (addr.fl & 0x40000) != 0) res.fl |= 0x40000;
        if (mark200) res.fl |= 0x200;
        if (res.kind == 6 && align != 0 && align != 0xff) m.w8(res.p + 0x3c, align);
        return res;
    }

    /// <summary>RdrUnextract 10177c20 (02.3.9): object operand -> address.</summary>
    public Tu Unextract(TupEntry e, Tu obj) {
        if (obj.kind == 6 && !obj.@base.no) return m.copy(obj.@base);
        if (obj.kind == 2) return DataAddr(obj.sym, 0);
        var v = MakeLocalVar(obj.type, obj.size);
        var vs = SymLeaf(v);
        if (obj.cls is 6 or 7) { var c = MakeIns(e, 0x525, obj.type, vs, obj); c.kind = 0xd; }
        else MakeIns(e, 0x510, obj.type, vs, obj);
        return DataAddr(v);
    }

    /// <summary>RdrInsertPrelist 10113480: move all pre lists in front of entry's own list.</summary>
    public void InsertPrelists(TupEntry e) {
        for (int i = e.pre.Count - 1; i >= 0; i--) {
            InsertPrelists(e.pre[i]);
            e.PrependList(e.pre[i]);
        }
        e.pre.Clear();
    }

    /// <summary>RdrAppendPostList 1016cb50: move all post lists behind entry's own list.</summary>
    public void AppendPostlists(TupEntry e) {
        foreach (var p in e.post) {
            InsertPrelists(p);
            AppendPostlists(p);
            e.AppendList(p);
        }
        e.post.Clear();
    }

    /// <summary>Tuple::MakeExcept 100bb850: an exception mark, in the reader always of the type int; with a record of 0x1c bytes where the mark describes a state</summary>
    public Tu Except(int op, bool record = false) {
        var x = m.make(0x14, op, IntType);
        x.bd = 1; m.w8(x.p + 0xe, 1); x.line = m.line;
        if (record) m.w32(x.p + 0x3c, m.alloc(0x1c));
        return x;
    }

    /// <summary>RdrHoistTupStack 10177bd0: move entry's own list to its last pre list.</summary>
    public void Hoist(TupEntry e) {
        var moved = new TupEntry(m);
        moved.AppendList(e);
        e.pre.Add(moved);
    }

    /// <summary>RdrTopStackDst 1014a330 (02.2.3): turn top entry's value into an operand.</summary>
    public Tu TopStackDst(TupEntry e, bool allowCond = false, long wantType = 0) {
        e.flags &= ~(0x20 | 0x80);
        if ((e.flags & 4) != 0) {
            ReaderOps.BitAccess(this, e);
            return TopStackDst(e, allowCond, wantType);
        }
        if (e.Empty) throw new Exception("RdrTopStackDst: empty entry");
        var last = e.last;
        if (last.leaf) {
            e.RemoveLast();
            return last;
        }
        if ((e.flags & 1) != 0 || (!allowCond && last.op == 0x53d)) {
            long qt = (wantType != 0 && (wantType >> 12 & 0x1f) is >= 1 and <= 4) ? wantType : IntType;
            bool wasTop = stack.Count > 0 && stack.Peek() == e;
            if (!wasTop) stack.Push(e);
            PushLeaf(m.num(qt, 1));
            PushLeaf(m.num(qt, 0));
            ReaderControl.QuestionOp(this, null, qt);
            var ne = stack.Pop();
            if (ne != e) {
                e.head = ne.head; e.last = ne.last; e.flags = ne.flags;
                e.pre.Clear(); e.pre.AddRange(ne.pre);
                e.post.Clear(); e.post.AddRange(ne.post);
                e.extra.Clear(); e.extra.AddRange(ne.extra);
            }
            if (wasTop) stack.Push(e);
            return TopStackDst(e, allowCond: false, wantType: wantType);
        }
        var d = last.dst;
        if (d.no) return m.num(IntType, 0);
        if (d.kind != 6) return m.copy(d);
        // Memory destination (02.2.3 point 5b/5c)
        bool baseIsTreeTemp = !d.@base.no && d.@base.kind == 1 && !d.@base.sym.def.no;
        bool idxIsTreeTemp = d.index.no || (d.index.kind == 1 && !d.index.sym.def.no);
        if (baseIsTreeTemp && idxIsTreeTemp && last.op == 0x510 && (last.src.kind == 7 || (last.src.kind is 1 or 2 && !last.src.isvolatile))) {
            var src = last.src;
            if (src.kind == 1 && !src.sym.def.no) {
                // ChangeSDSUtoSDMU: tree temp read twice becomes compiler variable
                src.sym.def = m.tu(0);
                src.kind = 2;
                src.op = 0x4fc;
                for (var t = e.head.next; !t.no; t = t.next) {
                    if (t.instr && !t.dst.no && t.dst.sym == src.sym) { t.dst.kind = 2; t.dst.op = 0x4fc; break; }
                }
            }
            return m.copy(src);
        }
        // Plain pointer variable [p] -> read back (02.2.3 point 5c)
        if (!d.@base.no && d.@base.kind == 2 && d.index.no) {
            if (d.@base.isvolatile) throw new NotImplementedException("RdrTopStackDst: volatile base");
            return m.copy(d);
        }
        if (baseIsTreeTemp && idxIsTreeTemp) {
            var copyAddr = ReaderCalls.ReplicateTree(this, e, d.@base.sym.def);
            var dup = m.ea(6, 0x4fe, d.type, null, copyAddr, m.tu(0), d.disp, 1);
            m.w8(dup.p + 0x3c, m.u8(d.p + 0x3c));
            return dup;
        }
        throw new NotImplementedException("RdrTopStackDst: replicate memory dst");
    }

    /// <summary>RdrTopStackMerge 10176540 (02.2.4): merge top two stack entries into one.</summary>
    public (TupEntry entry, Tu left, Tu right) TopStackMerge(bool listsOnly = false) {
        var rightE = stack.Pop();
        var leftE = stack.Pop();
        Tu r = listsOnly ? m.tu(0) : TopStackDst(rightE);
        Tu l = listsOnly ? m.tu(0) : TopStackDst(leftE);
        leftE.AppendList(rightE);
        leftE.pre.AddRange(rightE.pre);
        // Post lists: right's, then left's!
        var combinedPost = new List<TupEntry>(rightE.post);
        combinedPost.AddRange(leftE.post);
        leftE.post.Clear();
        leftE.post.AddRange(combinedPost);
        stack.Push(leftE);
        return (leftE, l, r);
    }

    /// <summary>RdrTupStackGen 101137d0 (02.2.2): clean unread value of an entry and emit into output list.</summary>
    public void GenEntry(TupEntry e) {
        long tempScope = topLevel ? m.T(0x108c0) : 0;
        if (tempScope != 0) {
            var p598 = Moves.pragma(m, 0x598, tempScope);
            m.w8(p598.p + 0x24, 1);
            p598.line = 0;
            EmitOut(p598);
        }
        if (!e.Empty) {
            var last = e.last;
            if ((e.flags & 0x20) != 0) {
                RemoveTree(e, last);
            } else {
                RemoveNoEffect(e, last);
            }
        }
        InsertPrelists(e);
        AppendPostlists(e);
        for (var t = e.head.next; !t.no; ) {
            var nx = t.next;
            EmitOut(t);
            t = nx;
        }
        e.head.next = m.tu(0);
        e.last = e.head;
        if (tempScope != 0) {
            var p599 = Moves.pragma(m, 0x599, tempScope);
            m.w8(p599.p + 0x24, 1);
            p599.line = m.line;
            EmitOut(p599);
            m.w32(m.tls + 0x108c0, 0);
        }
    }

    /// <summary>SduRemoveTree / SduRemoveNoEffect on an entry's unread value (02.6.1).</summary>
    public void RemoveNoEffect(TupEntry e, Tu x) {
        if (x.no || x == e.head) return;
        if (x.leaf) {
            e.RemoveLast();
            if (x.isvolatile) {
                if (x.cls is 6 or 7) {
                    var c = MakeTmp(e, 0x525, x.type, x);
                    c.kind = 0xd;
                    MakeNoDst(e, 0x14, 0x577, x.type, m.copy(c.dst));
                } else {
                    var v = MakeCompVar(x.type);
                    MakeIns(e, 0x510, x.type, v, x);
                }
                return;
            }
            if (x.kind is 1 or 2 && !x.sym.def.no) RemoveNoEffect(e, x.sym.def);
            else if (x.kind == 6 && !x.@base.no && x.@base.kind is 1 or 2 && !x.@base.sym.def.no) RemoveNoEffect(e, x.@base.sym.def);
            return;
        }
        if (x.kind is 0xe or 0x14 || (x.kind == 0x12 && x.effect(false))) {
            // Call / side-effecting intrinsic / except stays, loses destination if tree temp
            if (!x.dst.no && x.dst.kind == 1 && !x.dst.sym.def.no) {
                var s = x.dst.sym;
                x.dropDst(x.dst);
                m.free(s.@base);
            }
            return;
        }
        if (!x.dst.no && x.dst.kind == 1 && x.dst.sym.cls == 3 && !x.dst.sym.def.no) {
            var srcs = x.srcs().ToList();
            var s = x.dst.sym;
            if (e.last == x) e.RemoveLast(); else x.remove();   // RemoveEx: the symbol stays, only remove_tmpreg 100607b0 frees one
            foreach (var a in srcs) {
                if (a.kind is 1 or 2 && !a.sym.def.no) RemoveNoEffect(e, a.sym.def);
                else if (a.isvolatile) {
                    var v = MakeCompVar(a.type);
                    MakeIns(e, 0x511, a.type, v, m.copy(a));
                }
            }
        }
    }

    void RemoveTree(TupEntry e, Tu x) {
        RemoveNoEffect(e, x);
    }

    /// <summary>RdrEndOfExpr 101785a0 (02.1.3).</summary>
    public void EndOfExpr(TupEntry e) {
        if ((e.flags & 1) != 0) {
            foreach (var l in e.extra) e.Append(l);
            e.extra.Clear();
            e.flags &= ~3;
        }
        // RdrEndOfExpr 101785a0
        if (!e.Empty && (e.flags & 0x20) == 0 && !e.last.instr && e.last.cls is 6 or 7 && !e.Empty && !e.last.instr && e.last.isvolatile && e.last.size == 0xfff) throw new NotImplementedException("RdrEndOfExpr 101785a0 (102b45cd): a large volatile object that is only read");
        unread(e);
        if (e.pre.Count > 0 && !e.Empty && e.head.next == e.last && !e.last.instr) {
            // the only value is the variable a call or an intrinsic in front has filled: it is not kept
            var v = e.last; var s = v.kind == 2 ? v.sym : v.kind == 6 && v.@base.kind == 2 ? v.@base.sym : m.sy(0); var P = e.pre[^1];
            if (!s.no && s.cls == 3 && s.def.no && !P.Empty) {
                var t = P.last; if (!t.instr) t = t.prev;
                if (t.kind is 0xe or 0x12 && !t.dst.no && t.dst.kind is 1 or 2 && t.dst.sym == s) { t.dropDst(t.dst); if (t != P.last) P.RemoveLast(); e.RemoveLast(); }
            }
        }
        InsertPrelists(e);
    }

    /// <summary>RdrEndOfExpr 101785a0: a block copy whose target's address is not read any more writes to the place itself</summary>
    void unread(TupEntry e) {
        if (e.Empty || e.last.kind is not (1 or 2) || e.last.sym.cls != 3) return; var v = e.last.sym; var x = e.last.prev; if (x.no || !x.instr || x.op != 0x525 || x.dst.kind != 6 || x.dst.@base.no || x.dst.@base.sym != v) return;
        var a = x.prev; if (a.no || !a.instr || a.op != 0x510 || a.dst.kind is not (>= 1 and <= 4) || a.dst.sym != v) return;
        byte align = (byte)m.u8(x.dst.p + 0x3c); var from = m.copy(a.src); e.RemoveLast(); e.RemoveLast(); e.RemoveLast(); x.next = m.tu(0);
        var to = Extract(e, from, x.type, x.size, 0, align); x.replaceDst(x.dst, to); e.Append(x);
    }
}
