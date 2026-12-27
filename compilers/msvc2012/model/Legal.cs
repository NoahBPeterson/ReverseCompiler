using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoLegalize 10145ae0: one machine instruction gets a form that the processor has. The second walk of Lower 10144c70, from the start of the function to its end</summary>
public static class LoLegalize {
    public static void run(Mem m) => new Lowering(m).legal(m.tu(m.arg[0]));
    public static IEnumerable<string> check(Mem a, Mem b) => LoLowerTuple.check(a, b);
}

/// <summary>CCSetUse 10145190: every instruction names the part of the flags that it reads or writes. The third walk of Lower 10144c70</summary>
public static class CCSetUse {
    public static void run(Mem m) => new Lowering(m).flags(m.tu(m.arg[0]));
    public static IEnumerable<string> check(Mem a, Mem b) => LoLowerTuple.check(a, b);
}

public sealed partial class Lowering {
    /// <summary>one of the 11 bytes the compiler has for every machine instruction (table 10006908): 0 more than the simple rules, 1 rule of the target, 2-4 rules of a constant as source, 5-7 rules of another source, 8 fixed registers, 9 targets, 10 sources</summary>
    int rule(long op, int i) => unchecked((sbyte)m.u8(m.at(0x10006908) + op * 11 + i));
    long property(long op) => m.glob(0x10009fd8 + op * 8);
    static bool same(Tu a, Tu b) => a.cmp(b) == 0;

    public void legal(Tu x) {
        long n = x.op; if (n == 0 || n >= 0x4f5) return; m.line = x.line;
        for (var d = x.dst; !d.no; d = d.next) { if (d.kind == 6) registers(x, d, x.srcs().FirstOrDefault(o => same(o, d)) ?? none); d = operand(x, d); }
        for (var s = x.src; !s.no; s = s.next) { if (s.kind is 5 or 6) registers(x, s, none); s = operand(x, s); }
        if (rule(n, 0) == 0) simple(x); else special(x); if ((property(x.op) & 0x40) == 0) return;
        long u = x.op; (int to, int from)[] pairs = u is > 0x21 and < 0x32 ? [(1, 3)] : u is 0x126 or 0x2b2 or 0x2b3 ? [(1, 1), (2, 2)] : [(1, 1)];
        foreach (var (to, from) in pairs.Reverse()) {
            var s = x.src; for (int i = from; --i > 0;) s = s.next; var d = x.dst; for (int i = to; --i > 0;) d = d.next; if (same(d, s)) continue;
            if ((property(u) & 0x1000) != 0 && s == x.src && same(d, s.next)) { m.hit("legal: the sources change places"); x.swap(); break; }
            m.hit("legal: target and source become one"); var t = load(x, s); var y = m.ins(move(t), d.type, m.copy(d), none, t); y.after(x); x.replaceDst(d, m.copy(t));
        }
    }
    /// <summary>LoRiscifyIndir 10196ab0: base and index of a memory operand are registers; a source that names the same place gets the same ones</summary>
    void registers(Tu x, Tu o, Tu twin) {
        if (!o.@base.no && o.@base.kind != 1) { var t = load(x, o.@base); o.@base = t; if (!twin.no) x.replace(twin.@base, m.copy(t)); } if (!o.index.no && o.index.kind != 1) { var t = load(x, o.index); o.index = t; if (!twin.no) x.replace(twin.index, m.copy(t)); }
    }
    /// <summary>LoMdLoadOprToReg 100c0550: an operand goes into a new register directly in front</summary>
    Tu load(Tu x, Tu o) {
        var t = fresh(o.type); m.hit("legal: an operand is loaded"); var c = m.ins(move(o), o.type, t, x, o); if (o.isvolatile) { m.hit("legal: a volatile operand is loaded"); m.volatilize(c); } operand(c, c.src); return x.replace(o, m.copy(t));
    }
    /// <summary>LoMdReplaceOperand 10145d10: what the kind of an operand asks for</summary>
    Tu operand(Tu x, Tu o) {
        Tu swapped(Tu t) => x.replace(o, m.copy(t)); long T = o.type;
        switch (o.kind) {
            case 2: if (x.op is 0x13d or 0x13c && o.sym.size <= 0xf) { m.hit("legal: a short variable is no vector"); x.op = x.op == 0x13d ? 0x159 : 0x154; } return o;
            case 3: {
                long f = m.u32(o.sym.p + 4); if (f != 0 && m.u8(f + 0x34) == 1 && (m.u32(f + 0x20) & 0x1000) != 0) { m.hit("legal: the place of a thread variable"); long P = m.glob(0x103fa7c0); var t = fresh(T); m.ins(MOV, P, t, x, o); return swapped(t); }
                if (o.size != 8) { m.hit("legal: a part of an address"); o.type = ADDR; o.sym = m.part(o.sym, 0, ADDR, 8); var t = fresh(ADDR); m.ins(move(o), ADDR, t, x, o); var r = x.replace(o, m.reg(T, m.part(t.sym, 0, T, T & 0xfff))); if (x.op == LEA) x.op = MOV; return r; }
                if (x.op == (o.op == 0x4fc ? LEA : MOV)) return o; m.hit("legal: an address"); var a = fresh(ADDR); m.ins(o.op == 0x4fc ? LEA : MOV, ADDR, a, x, o); return swapped(a);
            }
            case 4: {
                if (x.kind == 0x11) return o; if (o.size != 8) { o.type = ADDR; var t = fresh(ADDR); m.ins(MOV, ADDR, t, x, o); return x.replace(o, m.reg(T, m.part(t.sym, 0, T, T & 0xfff))); }
                if (x.kind == 0xe || x.op == MOV) return o; m.hit("legal: the address of a function"); var a = fresh(ADDR); m.ins(MOV, ADDR, a, x, o); return swapped(a);
            }
            case 7: if (o.size < 5 || o.val == unchecked((int)o.val) || x.op == MOV && x.dst.kind == 1) return o; m.hit("legal: a constant of 8 bytes"); return load(x, o);
            case 8: return constant(x, o);
            default: return o;
        }
    }
    /// <summary>MscFloatConst 100f4f70, MscFindFloatConst 100f51a0: a real constant is a variable of its own, one for every value and size</summary>
    readonly System.Collections.Generic.Dictionary<(long, long), Sy> constants = [];
    Tu constant(Tu x, Tu o) {
        long T = o.type, n = T & 0xfff; double v = BitConverter.Int64BitsToDouble(m.i64(o.p + 0x24)); if (n == 4) v = (float)v; long bits = BitConverter.DoubleToInt64Bits(v); var K = m.sy(0); long f = 0; m.hit("legal: a real constant");
        for (long e = m.glob(0x103e8008); e != 0; e = m.u32(e)) if (m.u32(e + 0x10) == n && m.i64(e + 4) == bits) { f = m.u32(e + 0x14); K = user(f); break; }
        if (K.no && !constants.TryGetValue((bits, n), out K!)) { K = kept(f, T, n, n == 8 ? 4 : 3); if (f == 0) listed(K, bits); constants[(bits, n)] = K; } var k = m.make(2, 0x4fd, T); k.sym = m.part(K, 0, T, n); k.sym.b9 |= 4; return x.replace(o, k);
    }
    /// <summary>LoMdLegalizeSimpleInstr 101468c0</summary>
    void simple(Tu x) {
        long n = x.op; if (rule(n, 9) != 0 && rule(n, 1) == 0 && x.dst.kind != 1) behind(x, x.dst, m.sy(0)); int many = rule(n, 10); if (many < 1) return; int want(Tu o, int i) => rule(n, 2 + i + (o.kind != 7 ? 3 : 0));
        var s = x.src; if (s.kind != 1 && want(s, 0) is var r && (r == 0 || r == 1 && x.dst.kind != 1 || r == 4 && s.kind is 3 or 4)) s = front(x, s, m.sy(0)); if (many < 2) return;
        s = s.next; if (s.kind != 1 && (want(s, 1) == 0 || want(s, 1) == 2 && x.src.kind != 1)) s = front(x, s, m.sy(0)); if (many < 3) return; s = s.next; if (s.kind != 1 && (want(s, 2) == 0 || want(s, 2) == 6 && x.src.next.kind != 1)) front(x, s, m.sy(0));
    }
    /// <summary>LoMdAddCopy 101429c0 in front of the instruction: it reads a new register, a fixed one if the processor wants that</summary>
    Tu front(Tu x, Tu o, Sy where) { m.hit(where.no ? "legal: a source goes into a register" : "legal: a source goes into a fixed register"); var t = m.reg(o.type, m.temp(o.type)); t.phys = where; m.ins(move(o), o.type, t, x, o); return x.replace(o, m.copy(t)); }
    Tu behind(Tu x, Tu o, Sy where) { m.hit(where.no ? "legal: a target comes from a register" : "legal: a target comes from a fixed register"); var t = m.reg(o.type, m.temp(o.type)); t.phys = where; var y = m.ins(move(t), o.type, m.copy(o), none, t); y.after(x); return x.replaceDst(o, m.copy(t)); }
    /// <summary>LoMdLegalizeNotSimpleInstr 10144830</summary>
    void special(Tu x) {
        long n = x.op; bool set = rule(n, 8) != 0; if (set) missing(x); int many = rule(n, 10), to = rule(n, 9); if (many < 0) many = x.size != 1 ? 3 : 2;
        var o = x.dst; for (int i = 0; i < to; i++, o = o.next) { if (o.kind == 1) { if (set && fixedTo(x, i) is var r && !r.no && o.phys != r) o = behind(x, o, r); } else if (targetMust(x, i)) o = behind(x, o, set ? fixedTo(x, i) : m.sy(0)); }
        o = x.src; for (int i = 0; i < many; i++, o = o.next) { if (o.kind == 1) { if (set && fixedFrom(x, i) is var r && !r.no && o.phys != r) o = front(x, o, r); } else if (sourceMust(x, o, i)) o = front(x, o, set ? fixedFrom(x, i) : m.sy(0)); }
    }
    /// <summary>LoMdDstMustBeReg 101aab60</summary>
    bool targetMust(Tu x, int i) { long n = x.op; int r = rule(n, 1); if (r == 0) return true; if (r == 3) return false; return n is > 0x122 and < 0x2b2 && n != 0x126 || n is 0x32d or 0x32f ? x.src.kind != 1 : i != 0; }
    /// <summary>LoMdSrcMustBeReg 101449e0</summary>
    bool sourceMust(Tu x, Tu o, int i) {
        if (i > 2) return false; long n = x.op; int r = rule(n, 2 + i + (o.kind != 7 ? 3 : 0)); switch (r) {
            case 0: return true; case 1: return x.dst.kind != 1; case 2: return x.src.kind != 1; case 3: return false; case 4: return o.kind is 3 or 4;
            case 5: if (n is 0xf8 or 0x170) return !(i == 0 && o.kind == 7 && o.val < 0x100); if (n != 0x13e) return x.src.next.kind != 1 && x.src.next.size != 4; return x.dst.kind != 1 || x.dst.cls is >= 1 and <= 4; default: return x.src.next.kind != 1;
        }
    }
    /// <summary>LoMdGetSrcRegConstraint 1019d480: the register the processor reads this source from</summary>
    Sy fixedFrom(Tu x, int i) {
        long z = x.size; switch (x.op) {
            case 0x19: return i == 0 ? low(1, 1) : m.sy(0); case 0x70: return i == 0 ? low(1, 2) : m.sy(0); case 0x1a: return i == 0 ? low(1, z) : m.sy(0);
            case 0x76 or 0xf3: return z == 1 ? i == 1 ? low(1, 2) : m.sy(0) : i == 1 ? low(3, z) : i == 2 ? low(1, z) : m.sy(0); case 0x163 or 0xf4: return i == 1 ? low(1, z) : m.sy(0);
            case 0x288 or 0x28a or 0x21a or 0x215 or 0x216 or 0x200 or 0x203: return i == 1 ? low(2, 1) : m.sy(0); case 0x289 or 0x28b: return i == 2 ? low(2, 1) : m.sy(0); case 0x54 or 0x121: return i == 2 ? low(1, z) : m.sy(0);
            case 0x18 or 0x206 or 0x207: return m.sy(0); case 0x209: return of(7, 8, 2); case 0x20a: return of(0x23, 8, 2); case 0x20b: return of(7, 2); case 0x20c: return of(8, 7, 2); case 0x20d: return of(0x23, 7, 2); case 0x153: return of(8, 7); case 0x128: return of(7);
            case 0x204 or 0x205 or 0x2cb: return of(0x12); case 0x20e: return of(1, 8, 2); case 0x21c: return of(1, 8); case 0x20f or 0x29c: return i == 1 ? low(1, x.src.next.size) : x.op == 0x20f ? of(8, 0, 2) : of(8);
            case 0x12f or 0x130 or 0x319: return i == 2 ? physical(8) : m.sy(0); case 0x13a: return of(1, 0x12, 0x13); case 0x168: return of(0x12, 0x11); case 0xf8: return of(0x23); case 0x170: return i == 1 ? low(1, z) : of(0x23); case 0x220: return of(1, 0x12); case 0x221: return of(0x11); case 0x223 or 0x224 or 0x225: return of(1);
            case 0x2b0 or 0x2cc: return of(0x12, 0x11, 0x13); case 0x2b1: return of(0x12, 1, 3); case 0x2c5 or 0x2c8: return i == 1 ? physical(0x11) : i == 2 ? physical(0x13) : m.sy(0); case 0x2c6 or 0x2c7 or 0x2c9 or 0x2ca: return of(0x11, 0x13); case 0x4e1: return i == 1 ? low(3, z) : m.sy(0); default: return m.sy(0);
        }
        Sy of(params int[] R) => i < R.Length ? physical(R[i]) : m.sy(0);
    }
    /// <summary>LoMdGetDstRegConstraint 1019e5d0</summary>
    Sy fixedTo(Tu x, int i) {
        long z = x.size; switch (x.op) {
            case 0x19: return i == 0 ? low(1, 2) : m.sy(0); case 0x70: return i == 0 ? low(1, 2) : i == 1 ? low(3, 2) : m.sy(0); case 0x1a: return i == 0 ? low(1, z) : i == 1 ? low(3, z) : m.sy(0);
            case 0x76 or 0xf3 or 0x163 or 0xf4: return z == 1 ? of(0x31, 0x41) : i == 0 ? low(1, z) : i == 1 ? low(3, z) : m.sy(0); case 0x54 or 0x121: return i == 1 ? low(1, z) : m.sy(0);
            case 0x288 or 0x28a or 0x21a or 0x215 or 0x216 or 0x200 or 0x203 or 0x289 or 0x28b or 0x18: return m.sy(0); case 0x209 or 0x20c: return of(8, 7, 2); case 0x20b: return of(1, 7, 2); case 0x20d: return of(7, 2);
            case 0x20a or 0x20e or 0x20f: return of(8, 2); case 0x21c or 0x29c: return of(8); case 0x2c4: return of(0x11, 0x13, 0x12); case 0x204 or 0x206 or 0x207 or 0x2cb: return of(0x11, 0x13); case 0x205: return of(1, 3); case 0x128: return of(1, 7);
            case 0x4f or 0x153: return of(8, 7); case 0x59: return of(0x11, 0x14, 0x12, 0x13); case 0xf8: return low(1, z); case 0x272 or 0x274 or 0x368 or 0x36e: return of(0x12); case 0x273 or 0x275 or 0x369 or 0x36f: return of(0x90); default: return m.sy(0);
        }
        Sy of(params int[] R) => i < R.Length ? physical(R[i]) : m.sy(0);
    }
    /// <summary>LoMdAddMissingDsts 101445f0, LoMdHasDstInPos 1019cbe0: the registers an instruction writes beside its result</summary>
    void missing(Tu x) {
        void has(int at, Sy r) {
            var o = x.dst; for (int i = at; --i > 0 && !o.no;) o = o.next; if (!o.no && o.kind is 1 or 2 or 6 && o.type != m.glob(0x103fa6fc)) return; m.hit("legal: a second result"); var n = m.use(m.reg(r.type, r)); n.phys = r;
            if (at == 1) { n.next = x.dst; x.dst = n; } else { var p = x.dst; for (int i = at - 2; i > 0; i--) p = p.next; n.next = p.next; p.next = n; }
        }
        switch (x.op) {
            case 0x18: if (m.T(0xdcf4) != 0 && (m.T(0x116ac) != 0 || m.T(0x116b0) != 0)) upper(x); if (m.T(0x116ac) != 0) halves(x); break;
            case 0x163 or 0xf4 or 0x76 or 0xf3: has(2, x.size == 1 ? physical(0x41) : low(3, x.size)); break; case 0x54 or 0x121: has(2, low(1, x.size)); break;
            case 0x4f or 0x153: has(1, physical(8)); has(2, physical(7)); break; case 0x59: has(1, physical(0x11)); has(2, physical(0x14)); has(3, physical(0x12)); has(4, physical(0x13)); break; case 0x128: has(2, physical(7)); break;
            case 0x204 or 0x206 or 0x207 or 0x2cb: has(1, physical(0x11)); has(2, physical(0x13)); break; case 0x205: has(1, physical(1)); has(2, physical(3)); break; case 0x2c4: has(1, physical(0x11)); has(2, physical(0x13)); has(3, physical(0x12)); break;
            case 0x209 or 0x20c: has(1, physical(8)); has(2, physical(7)); has(3, physical(2)); break; case 0x20b: has(2, physical(7)); has(3, physical(2)); break; case 0x20a or 0x20e or 0x20f: has(1, physical(8)); has(2, physical(2)); break;
            case 0x20d: has(1, physical(7)); has(2, physical(2)); break; case 0x21c or 0x29c: has(1, physical(8)); break;
        }
    }
    /// <summary>LoUseYMMXHRegsInCall 10142750: xmm6 to xmm15 survive a call; only their upper halves are destroyed</summary>
    void upper(Tu x) {
        var kept = Enumerable.Range(0x76, 10).Select(k => (long)k).ToList(); foreach (var o in x.dsts()) if (o.kind == 0xa) { long S = m.u32(o.p + 0x24); kept = kept.Where(k => m.has(S, k)).ToList(); for (long k = 0x76; k < 0x80; k++) if (m.has(S, k)) m.take(S, k); }
        long T = m.glob(0x103fa7e4); foreach (long k in kept) { var r = m.reg(T, physical(k + 0x10)); r.phys = physical(k + 0x10); x.appendDst(r); m.hit("legal: a call keeps xmm6 to xmm15"); }
    }
    /// <summary>LoAddCallXMMXHRegs 1019bcb0</summary>
    void halves(Tu x) {
        long S = m.emptySet(1); bool any = false; for (long k = 0xc0; k < 0xd0; k++) if ((m.glob(0x10001a40 + k * 4) & 3) != 1 && !written(x, physical(k))) { m.put(S, k); any = true; } if (!any) return; var L = m.make(0xa, 0x50b, 0); m.w32(L.p + 0x24, S); x.appendDst(L);
    }
    /// <summary>FindDstRegInterf: does a target of the instruction overlap this register?</summary>
    bool written(Tu x, Sy r) => x.dsts().Any(d => d.kind == 1 && !d.phys.no && meets(d.phys, r) || d.kind == 0xa && m.has(m.u32(d.p + 0x24), r.@base.id));
    // ---------------------------------------------------------------- the flags
    const long ALL = 0x161, NOCARRY = 0x162, CARRY = 0x16a;
    public void flags(Tu x) {
        if (!x.instr) return; long n = x.op, c = n is >= CMOV and < CMOV + 16 or >= SETCC and < SETCC + 16 ? Array.IndexOf(ENCODE, (n < SETCC ? n - CMOV : n - SETCC)) : n is 0xff or 0x100 or 0x546 ? x.cc & 0x1f : n == 0x552 ? m.u8(x.p + 0x3c) : 0;
        Tu reads() => x.srcs().FirstOrDefault(o => o.kind == 1 && !o.phys.no && meets(o.phys, physical(ALL))) ?? none; Tu whole(long r) { var f = m.reg(m.glob(0x103fa828), physical(r)); f.phys = physical(r); return f; }
        if (c != 0) { m.hit("flags: a condition"); reads().phys = physical(m.glob(0x100125f8 + m.glob(0x10002668 + c * 4) * 4)); return; }
        var w = x.dsts().FirstOrDefault(o => o.kind == 1 ? !o.phys.no && meets(o.phys, physical(ALL)) : o.kind == 0xa && m.has(m.u32(o.p + 0x24), m.u32(m.u32(physical(ALL).p + 0xc) + 0x20))) ?? none;
        switch (n) {
            case 2 or 0x21b or 0x10a or 0x10b: m.hit("flags: the carry is read"); reads().phys = physical(CARRY); x.appendDst(whole(ALL)); return;
            case 0xf7 or 0x75: m.hit("flags: all but the carry"); if (w.no) x.appendDst(whole(NOCARRY)); else w.phys = physical(NOCARRY); return;
            case 0x215 or 0x216 or 0x200 or 0x203: if (w.no) { m.hit("flags: only the carry"); x.appendDst(whole(CARRY)); } return;
            case 3 or 0x110 or 0x11f or 0x169 or 0x28a or 0x29e or 0xa or 0xf or 0x10 or 0x12 or 0x13 or 0x14 or 0x15 or 0x4f or 0x54 or 0x76 or 0x82 or 0xf3 or 0xf4 or 0xf5 or 0xf6 or 0x18 or 0x120 or 0x121 or 0x125 or 0x126 or 0x127 or 0x163 or 0x16d or 0x20e or 0x212 or 0x21a or 0x21c or 0x288 or 0x289 or 0x28b or 0x2a4 or 0x2b2 or 0x2b5 or 0x2c1 or 0x2cd:
                if (w.no) { m.hit("flags: all are written"); x.appendDst(whole(ALL)); } return;
            case >= 0x4e9 and <= 0x4ee: if (w.no) { m.hit("flags: all are written"); x.appendDst(whole(ALL)); } return;
            case 0x51b: if (x.src.val != 0xb9d) return; if (w.no) x.appendDst(whole(NOCARRY)); else w.phys = physical(NOCARRY); return;
        }
    }
    /// <summary>do two registers of the table share bits?</summary>
    bool meets(Sy a, Sy b) => m.u32(a.p + 0xc) == m.u32(b.p + 0xc) && (a == b || m.i32(a.p + 0x28) < m.i32(b.p + 0x24) + m.i32(b.p + 0x28) && m.i32(b.p + 0x28) < m.i32(a.p + 0x24) + m.i32(a.p + 0x28));
}
