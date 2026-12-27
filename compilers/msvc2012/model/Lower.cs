using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoLowerTuple 10146070: one instruction of the optimizer becomes machine instructions. The walk over the function (Lower 10144c70) goes from its end to its start</summary>
public static class LoLowerTuple {
    public static void run(Mem m) => new Lowering(m).tuple(m.tu(m.arg[0]));
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s; long reg(Tu o) => o.kind == 1 && !o.phys.no ? o.phys.cls * 100000 + o.phys.id : 0;
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) { if ((x.kind == 0x11 || x.kind == 0x10) && (x.cc & 0x3f) != (y.cc & 0x3f)) yield return $"condition of {x.op:x}: model {x.cc:x}, real {y.cc:x}"; foreach (var (o, q) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (reg(o) != reg(q)) yield return $"register in {x.op:x}: model {reg(o)}, real {reg(q)}"; }
        foreach (string s in LoptInsertIVUpdates.free(a, b)) yield return s;
    }
}

/// <summary>Lower 10144c70: the whole function, three walks; the first from its end to its start</summary>
public static class Lower {
    public static IEnumerable<string> check(Mem a, Mem b) => LoLowerTuple.check(a, b);
    public static void run(Mem m) {
        foreach (long o in new[] { 0x116a8L, 0x116ac, 0x116b0, 0x116b4 }) m.w32(m.tls + o, 0); m.w32(m.tls + 0x116b8, (m.u32(m.T(0x850) + 0x394) & 0x8000000) != 0 || m.T(0xdcdc) != 0 ? 1 : 0); long f = m.func;
        if ((m.u32(f + 0xe4) & 0x80000) == 0) for (long l = m.u32(f + 0x30); l != 0; l = m.u32(l + 4)) if ((m.u32(m.u32(l) + 0x14) & 1) != 0) { m.hit("lower: a __finally that something leaves by a jump"); FlowGraph.minimal(m); RgnPropagateRegionsThruFlowGraph.run(m); break; }
        if (m.T(0xdcf4) != 0 && (m.u32(f + 0xe4) & 0x80) != 0) LoTurnFloatIntoInt.run(m);
        void line(Tu x) { m.line = x.line; if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(f + 0x48)); } var L = new Lowering(m); var last = m.last; for (var x = last; !x.no; x = x.prev) if (x.instr) { line(x); L.unlink(x); x = L.tuple(x); }
        for (Tu x = m.first, n; !x.no; x = n) { n = x.next; if (x.instr) { if (x.op == 0x4f6) x.remove(); else { line(x); L.legal(x); } } } foreach (var x in m.list()) if (x.instr) { line(x); L.flags(x); if (x.kind == 0xe) { m.w32(f + 0xe4, m.u32(f + 0xe4) | 0x4000); if (x.callee() is not 0 and var to && m.u8(to + 0x34) == 4 && (m.u32(to + 0x3b) & 0x8000) != 0 && to == m.u32(f)) { m.hit("lower: a call of the function itself"); m.w32(f + 0xe8, m.u32(f + 0xe8) | 0x1000); } } }
    }
}
/// <summary>LoTurnFloatIntoInt 1014dfb0: a real number that only goes from one place in memory to another, or a constant that goes into memory, is moved as an integer. It counts the constants 0.0 too</summary>
public static class LoTurnFloatIntoInt {
    public static IEnumerable<string> check(Mem a, Mem b) => LoLowerTuple.check(a, b);
    public static void run(Mem m) {
        foreach (var x in m.list()) {
            if (x.cls != 5) continue; foreach (var o in x.srcs()) if (o.kind == 8 && (m.i64(o.p + 0x24) & long.MaxValue) == 0) m.w32(m.tls + 0x116a8, m.T(0x116a8) + 1); if (x.op != 0x510 || x.dst.kind != 6) continue; var d = x.dst; var s = x.src; long T = 0x2000 | x.size;
            if (s.kind == 8) { m.hit("lower: a real constant is stored as an integer"); double v = System.BitConverter.Int64BitsToDouble(m.i64(s.p + 0x24)); x.type = T; d.type = T; x.replace(s, m.num(T, x.size == 8 ? System.BitConverter.DoubleToInt64Bits(v) : System.BitConverter.SingleToInt32Bits((float)v))); }
            else if (s.kind == 6) { m.hit("lower: a real number goes from memory to memory"); x.type = T; d.type = T; s.type = T; }
            else if (s.kind is 1 or 2 && !s.sym.def.no && s.sym.def.op == 0x510 && s.sym.def.src.kind == 6) { m.hit("lower: a real number goes from memory to memory through a variable"); var y = s.sym.def; s.sym.type = T; foreach (var z in new[] { x, y }) { z.type = T; z.src.type = T; z.dst.type = T; } }
        }
    }
}

public sealed partial class Lowering(Mem m) {
    const long COPY = 0x510, CONVERT = 0x514, MOV = 0x13b, LEA = 0x114, BYTE = 0x1001, FLAGS = 0x89e4; readonly Tu none = m.tu(0);
    static bool number(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4; static bool real(long type) => (type >> 12 & 0x1f) == 5; static Exception todo(string what) => new NotImplementedException("lowering: " + what);
    /// <summary>LoMakeTmpVarReg: a new variable of the compiler that will live in a register</summary>
    internal Tu fresh(long type) => m.reg(type, m.temp(type));
    /// <summary>an instruction leaves its result in a fixed register, a copy behind it takes it over</summary>
    void given(Tu x, long index) { m.hit($"lower: given in register {index}"); var d = x.dst; var r = m.reg(d.type, m.temp(d.type)); r.phys = physical(index); m.ins(0x13b, d.type, d, m.tu(0), r).after(x); x.replaceDst(d, r); }
    Sy physical(long index) => m.sy(m.T(0x113f4) + index * 100);

    public Tu tuple(Tu x) {
        if (x.op is > 0 and < 0x4f5) return x; if ((m.u32(m.T(0x850) + 0x398) & 0x40) == 0) for (var y = widen(x); !y.no && y != x; y = y.next) tuple(y);
        if (x.instr) { bool vector = false; foreach (var o in x.srcs().Concat(x.dsts())) { if (o.cls is >= 0xc and <= 0xe && o.size <= 16) { vector = true; break; } if (o.cls == 5) m.w32(m.tls + 0x116b0, m.T(0x116b0) | 1); } if (vector) m.w32(m.tls + 0x116ac, m.T(0x116ac) | 1); }
        switch (x.op) {
            case 0x4f6 or 0x548 or >= 0x54a and <= 0x54f or 0x551 or 0x56d or 0x56e or 0x570 or 0x572 or >= 0x575 and <= 0x579 or >= 0x57b and <= 0x57f or 0x581 or 0x582: return x;
            case COPY: return assign(x);
            case 0x515: x.op = 0x16c; return x;
            case 0x516: if (real(x.type)) return bits(x, x.src, 0x2b6, 0x2b7, true); if (x.cls >= 0xc) throw todo("negating a vector"); x.op = 0x169; return x;
            case 0x517: x.op = move(x.src); return x;
            case 0x528: return result(x);
            case CONVERT: return convert(x);
            case 0x545: return call(x);
            case 0x52c: x.op = arithmetic(x, 3, 6, 7); return x;
            case 0x52d: x.op = arithmetic(x, 0x29e, 0x2a1, 0x2a2); return x;
            case 0x52e: x.op = number(x.type) && x.size == 1 ? 0xf4 : arithmetic(x, 0xf5, 0x166, 0x167); return x;
            case 0x530: count(x); x.op = 0x288; return x;
            case 0x537: count(x); x.op = x.cls == 1 ? 0x21a : 0x28a; return x;
            case 0x531: return and(x);
            case 0x532: x.op = 0x16d; return x;
            case 0x533: x.op = 0x2b5; return x;
            case 0x53d: return compare(x);
            case 0x53e: m.hit("lower: a bit test"); x.dst.phys = physical(0x161); x.op = 0x12; return x;
            case 0x546: return branch(x);
            case 0x552: return select(x);
            case 0x525 or 0x523: return block(x);
            case 0x553: return intrinsic(x);
            case 0x550: return choose(x);
            case 0x534 or 0x535 or 0x536: return divide(x);
            case 0x52f: return high(x);
            case 0x547: x.op = 0x103; return x;
            case 0x549: m.w32(m.func + 0xa4, Math.Max(m.u32(m.func + 0xa4), 0x20)); return x;
            // what a filter, a handler or a `finally` is given stands in a fixed register: cl, eax, rcx. region +0x30, +0x2c: the function asks for it
            case 0x56f: if ((m.u8(Rgn.of(x) + 0x30) & 1) != 0) given(x, 50); return x;
            case 0x571: if ((m.u8(Rgn.of(x) + 0x30) & 1) != 0) given(x, 17); return x;
            case 0x573: if ((m.u8(Rgn.of(x) + 0x2c) & 3) != 0) given(x, 2); return x;
            case 0x574: {
                m.hit("lower: the value of a filter"); if (x.src.kind is 5 or 6) registers(x, x.src, m.tu(0)); long T = x.src.type; var a = m.reg(T, m.temp(T)); a.phys = physical(x.src.size switch { 1 => 49, 2 => 33, 4 => 17, 8 => 1, _ => throw todo("the value of a filter: size") });
                m.ins(0x13b, T, a, m.tu(0), x.src).before(x); x.replace(x.src, a); return x;
            }
            case 0x57a: if (!x.dst.no) { m.hit("lower: a state ends, its reader loses the operand"); var y = x.user(out var by); if (!y.no) y.drop(by); x.dropDst(x.dst); } x.op = 0x581; return x;
            case 0x58f: if (!x.src.no && x.src.size != 8) { m.hit("lower: an exception state of another size"); operand(x, x.src); } return x;
            case 0x580 or 0x58d: { var n = x.next; x.remove(); return n; }
            default: if (x.kind is 0x16 or 0x17 or 0x18 or 0x19 or 0x1a) return x; throw todo($"{x.op:x}");
        }
    }
    /// <summary>the first thing Lower does with an instruction: from here on registers are written, not values, so the links from a variable to the one instruction that made it go. Arguments keep theirs</summary>
    public void unlink(Tu x) { foreach (var o in x.srcs()) loose(o); }
    void loose(Tu o) {
        if (!(o.kind is 1 or 2 && !o.sym.def.no && o.type != m.glob(0x103fa6fc) && (o.cls is not (6 or 7) || o.size is 1 or 2 or 4 or 8) && o.sym.def is var d && d.op is not (0x50d or 0x524))) return;
        if (o.kind == 1 && !o.phys.no && o.phys.cls != 1) { var q = d.dsts().FirstOrDefault(t => t.kind is 1 or 2 && t.sym.@base == o.sym.@base && t.sym.off < o.sym.off + o.sym.size && o.sym.off < t.sym.off + t.sym.size); if (q is not null) q.phys = m.sy(0); o.phys = m.sy(0); }
        m.defines(o.sym, none);                                                     // SymSetSyDef 101137a0: every part that overlaps
    }
    static long arithmetic(Tu x, long whole, long eight, long four) => number(x.type) || x.cls is 6 or 7 ? whole : real(x.type) ? x.size == 8 ? eight : four : throw todo($"a vector in {x.op:x}");

    /// <summary>SmdWidenImmediate 10146ad0: a constant of 2 bytes would need a prefix that slows the decoder down: it goes into a register as 4 bytes, unless it fits in one byte</summary>
    Tu widen(Tu x) {
        if (x.kind is not (0xc or 0xe or 0xf) || real(x.type) || x.size > 8 || !x.src.no && (x.src.size > 8 || real(x.src.type))) return none; m.line = x.line; if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(m.T(0xdccc) + 0x48)); var first = none; bool small(Tu o) { long v = m.i32(o.p + 0x28); return v == unchecked((sbyte)v); }
        for (var o = x.src; !o.no;) {
            var n = o.next; if (o.kind != 7 || o.size != 2 || x.op is 0x52c or 0x52e or 0x531 or 0x532 or 0x533 && small(o) || x.op is 0x52d or 0x53d && o == x.src.next && small(o) || x.op is 0x530 or 0x537 && o == x.src.next) { o = n; continue; } m.hit("lower: a constant of 2 bytes");
            long old = o.type, wide = old & 0x1f000 | 4; var c = m.copy(o); c.type = wide; var t = m.tmp(COPY, wide, x, c); var r = m.copy(t.dst); r = m.retype(r, 0, old); x.replace(o, r); if (first.no) first = t; o = n;
        }
        return first;
    }

    // ---------------------------------------------------------------- moving values
    /// <summary>LoMoveOpcode 10147070, LoUnalignedMoveOpcode 10153950</summary>
    /// <summary>LoMoveOpcode 10147070 and LoUnalignedMoveOpcode 10153950</summary>
    internal static long by(long type, bool aligned) {
        long k = type >> 12 & 0x1f, n = type & 0xfff; if (n == 32 && k is 0xc or 0xd or 0xe) return aligned ? k switch { 0xc => 0x327, 0xd => 0x326, _ => 0x32a } : k switch { 0xc => 0x345, 0xd => 0x344, _ => 0x32b };
        return k switch { 5 => n == 4 ? 0x159 : 0x154, 0xc => n == 16 ? aligned ? 0x13d : 0x15f : n == 4 ? 0x159 : 0x154, 0xd => n == 16 ? aligned ? 0x13c : 0x15e : 0x154, 0xe => !aligned || n == 16 ? aligned ? 0x142 : 0x143 : n == 4 ? 0x13e : 0x151, 0xf => n == 4 ? 0x13e : 0x151, _ => MOV };
    }
    /// <summary>LoMOVorLEA 10146e50: the operation that moves this operand</summary>
    internal long move(Tu o) {
        if (o.kind == 3) return o.sym.cls is >= 3 and <= 6 ? LEA : MOV; if (o.kind == 5 && o.op is not (0x502 or 0x503)) return LEA; if (o.kind == 6) return by(o.type, o.size <= 1L << (int)m.u8(o.p + 0x3c) - 1); if (o.kind == 2) return by(o.type, o.sym.align == 0 || o.size <= 1L << (int)o.sym.align - 1); return by(o.type, true);
    }
    /// <summary>LoAssign 10146d30</summary>
    internal Tu assign(Tu x) {
        Tu d = x.dst, s = x.src; if (d.kind is 5 or 6 && s.kind is 5 or 6 && number(x.type)) { x.op = move(s); return x; } long op = move(s); if (op != LEA && move(d) != op) op = by(x.type, false); x.op = op; return x;
    }
    /// <summary>LoReturn 1018d940: the value goes into the register of its type</summary>
    Tu result(Tu x) {
        long k = x.cls, n = x.size; if (n == 0) throw todo("returning nothing"); long index = k == 0xf ? 1 : k >= 0xc ? n <= 16 ? 0x90 : 0x70 : k == 5 ? low(0x140, n).id : n switch { 8 => 1, 4 => 0x11, 2 => 0x21, 1 => 0x31, _ => throw todo("returning " + n) }; m.w32(m.tls + 0x116b4, index);
        var r = m.reg(x.type, physical(index)); m.w32(r.p + 0x28, physical(index).p); long op = move(x.src); var v = m.copy(x.src); var y = m.ins(op, x.type, r, none, v); y.line = x.line; y.after(x); foreach (var o in x.dsts()) y.appendDst(m.copy(o)); foreach (var o in x.srcs().Skip(1)) if ((o.fl & 0x80) == 0) y.append(m.copy(o)); x.remove(); return y;
    }

    // ---------------------------------------------------------------- calculating
    /// <summary>LoForceOprToType 10153fe0 for a shift: the count has one byte</summary>
    void count(Tu x) {
        var o = x.src.next; if (o.size == 1) return; if (o.kind == 7) { o.val = Expr.fix(BYTE, o.val); o.type = BYTE; return; } var c = m.copy(o); c.fl &= ~0x40L; var t = fresh(o.type); m.ins(MOV, o.type, t, x, c); x.replace(o, m.reg(BYTE, m.part(t.sym, 0, BYTE, 1)));
    }
    /// <summary>`x &amp; 255` is a zero extension from the low part</summary>
    Tu and(Tu x) {
        var k = x.src.next; if (x.src.kind is 1 or 2 && k.kind == 7 && k.val is 0xff or 0xffff or 0xffffffff && m.T(0xdcf4) != 0) { m.hit("lower: and becomes movzx"); long n = k.val == 0xff ? 1 : k.val == 0xffff ? 2 : 4; if (x.src.size > n) { var o = m.retype(m.copy(x.src), 0, 0x2000 | n); x.replace(x.src, o); x.drop(k); x.op = n == 1 ? 0x160 : n == 2 ? 0x162 : 0x161; return x; } }
        x.op = 0xa; return x;
    }

    // ---------------------------------------------------------------- comparing
    static readonly long[] UNSIGNED = [0, 1, 2, 7, 8, 9, 10, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16], REVERSE = [0, 1, 2, 4, 3, 6, 5, 8, 7, 10, 9, 11, 12, 13, 14, 15, 16];
    /// <summary>the part of the flags a condition reads: e ne, l ge, g le, b ae, a be, s ns, p np, o no</summary>
    static readonly long[] PART = [0x161, 0x169, 0x169, 0x164, 0x163, 0x163, 0x164, 0x16a, 0x168, 0x168, 0x16a, 0x165, 0x165, 0x167, 0x167, 0x166, 0x166];
    /// <summary>CCPChangeCC: another condition, and for a machine jump the part of the flags that belongs to it</summary>
    internal void change(Tu u, long cc) {
        if (asks(u) == cc) return; if (u.op is > 0 and < 0x4f5) foreach (var o in u.srcs()) if (o.kind == 1 && !o.phys.no && o.phys.p == m.T(0x113f4) + FLAGS) { m.w32(o.p + 0x28, physical(PART[cc]).p); break; }
        if (u.kind == 0x10) m.w8(u.p + 0x3c, cc); else if (u.kind == 0x11) u.cc = u.cc & ~0x1fL | cc; else u.op = (u.op < 0x32 ? CMOV : SETCC) + ENCODE[cc];
    }
    /// <summary>CCPTupCondcode 10081320</summary>
    long asks(Tu u) => u.op is >= CMOV and < CMOV + 16 ? System.Array.IndexOf(ENCODE, u.op - CMOV, 1) : u.op is >= SETCC and < SETCC + 16 ? System.Array.IndexOf(ENCODE, u.op - SETCC, 1) : u.kind == 0x10 ? m.u8(u.p + 0x3c) : u.cc & 0x1f;
    const long CMOV = 0x22, SETCC = 0x276;
    /// <summary>the machine's order of the conditions: o no b ae e ne be a s ns p np l ge le g</summary>
    static readonly long[] ENCODE = [-1, 4, 5, 12, 15, 14, 13, 2, 7, 6, 3, 8, 9, 10, 11, 0, 1];
    static readonly long[] INVERSE = [0, 2, 1, 6, 5, 4, 3, 10, 9, 8, 7, 12, 11, 14, 13, 16, 15];
    static void condition(Tu u, long[] table) { if (u.kind == 0x10) { long c = u.m.u8(u.p + 0x3c); u.m.w8(u.p + 0x3c, table[c]); } else u.cc = u.cc & ~0x1fL | table[u.cc & 0x1f]; }
    /// <summary>LoCmp 101860b0 for whole numbers; the flags belong to the instruction behind it that reads them</summary>
    Tu compare(Tu x) {
        m.w32(x.dst.p + 0x28, m.T(0x113f4) + FLAGS); var u = reader(x); bool carry = u.op is 2 or >= 0x10a and < 0x10d or 0x21b; if (real(x.type)) return compareReal(x, u, carry); if (x.src.kind == 7 && !carry) { m.hit("lower: the constant goes to the right"); x.swap(); change(u, REVERSE[asks(u)]); } x.op = 0x32; return x;
    }
    /// <summary>the same for real numbers, LoCorrectRelativeCCForNanCompare 10186360: in the precise model every relation is asked so that a NaN goes the way the source says</summary>
    Tu compareReal(Tu x, Tu u, bool carry) {
        long c = UNSIGNED[asks(u)]; void set(long to) => change(u, to); bool equal = c is 1 or 2, precise = (m.u32(m.T(0x850) + 0x394) & 0x80000000) != 0 && !Num.allowed(m, 3); x.op = (equal ? 0x2a5 : 0x57) + (x.size == 4 ? 1 : 0);
        if (precise) { if (equal) return unordered(x, u, c); if (u.kind != 0x11) return x; if ((u.cc & 0x20) != 0 ? c is 7 or 9 : c is 8 or 10) { m.hit("lower: exchanged for a NaN"); x.swap(); c = REVERSE[c]; } set(c); return x; }
        if (!carry && (x.src.kind == 6 || x.src.kind == 8 && x.src.next.kind != 6)) { x.swap(); c = REVERSE[c]; } set(c); return x;
    }
    /// <summary>LoCmp for == and != in the precise model: a NaN makes the comparison `equal` too, so a jump on the parity flag stands in front: it leads where `!=` leads, or past the jump of `==`</summary>
    Tu unordered(Tu x, Tu u, long c) {
        m.hit("lower: a jump for the NaN"); var f = u.src.next; Tu to; if (c == 2) to = u.label(); else to = m.label(u, new Bl(m, 0)); long T = x.dst.type; Tu flags() { var r = fresh(T); r.phys = physical(0x161); return r; }
        var second = flags(); x.appendDst(second); u.drop(f); var j = m.jump(to, u.prev); j.op = 0xff; j.cc = 13; j.src.next = m.use(m.copy(x.dst)); j.asks(x); var y = m.make(0xc, 0x10c, T); y.bd = 1; y.line = m.line; y.before(u); y.append(m.copy(second)); var t = flags(); y.appendDst(t); t.sym.def = y; u.append(m.copy(t)); change(u, c); return x;
    }
    // ---------------------------------------------------------------- choosing
    /// <summary>QuestionLower 10046840: `c ? a : b` is written with the cheapest of three patterns; the last instruction written comes back</summary>
    Tu select(Tu x) {
        var f = x.src; var c = f.sym.def; adjacent(x, c); Tu a = f.next, b = a.next; long T = x.type, cc = m.u8(x.p + 0x3c); var q = new Quest(m); int way = q.cheapest(c, a, b, cc, T); var d = m.copy(x.dst); f = m.copy(f); f.fl &= ~0x40L; m.w32(f.p + 0x28, m.T(0x113f4) + FLAGS);
        a = loose(a); b = loose(b); if (c.cls is 2 or 5) cc = UNSIGNED[cc]; bool written = m.u8(x.p + 0x3d) == 0; Tu put(long op, Tu to, params Tu[] s) => at(op, x, to, s); Tu at(long op, Tu place, Tu to, params Tu[] s) { var y = m.ins(op, to.type, to, place, s); y.line = x.line; return y; }
        Tu loose(Tu o) { o = m.copy(o); o.fl &= ~0x40L; return o; } void turn() { cc = INVERSE[cc]; written = !written; } void real() { if (c.cls != 5) return; if (written ? cc is 7 or 9 : cc is 8 or 10) { m.hit("lower: exchanged for a NaN"); c.swap(); cc = REVERSE[cc]; } }
        Tu n(long v) => m.num(T, Expr.fix(T, v)); Tu last;
        if (way == 0) {
            long form = q.carry(c, a, b, m.u8(x.p + 0x3c), out var A, out var B, out bool high); m.hit($"lower: a select from the carry, form {form:x}");
            if (cc is 1 or 2) {
                foreach (var o in c.srcs()) this.loose(o); Tu p = loose(c.src), r = loose(c.src.next); long C = c.src.type; var v = fresh(C); at(MOV, c, v, p); if (!(r.kind == 7 && r.val == 0)) at(0x29e, c, v, p, r); var g = at(0x169, c, v, v); g.appendDst(f); f.sym.def = g; c.remove();
            } else if (high) c.swap();
            var t = fresh(T); put(0x10a, t, f);
            if (form is 0xc or 0xd or 0x10) put(0x169, t, t); if (form == 0x11) put(0x16c, t, t); if (form == 0x12) put(0xa, t, t, n(unchecked(A.val - B.val)));
            switch (form) { case 0xb: put(3, t, t, n(1)); break; case 0xd: put(0x29e, t, t, n(1)); break; case 0xe or 0x10: put(3, t, t, B); break; case 0xf: put(0xa, t, t, A); break; case 0x11: put(0xa, t, t, B); break; case 0x12: put(3, t, t, n(B.val)); break; }
            last = put(MOV, d, t);
        } else if (way == 1) {
            long form = q.flag(a, b, T, out bool turned); m.hit($"lower: a select from a flag, form {form:x}"); Tu X = b, Y = a; if (turned) { turn(); (X, Y) = (a, b); } if (form == 8 && a.val < b.val) turn(); real();
            var t = fresh(T); var low = m.reg(0x2001, m.part(t.sym, 0, 0x2001, 1)); put(SETCC + ENCODE[cc], low, f); if ((T & 0xfff) != 1) at(MOV, c, t, n(0));
            if (form is 2 or 5 or 7) put(0x29e, t, t, n(1)); if (form == 3) put(3, t, t, n(1)); if (form == 4) put(3, t, t, X); if (form == 5) put(0xa, t, t, X); if (form == 7) { put(0xa, t, t, n(unchecked(X.val - Y.val))); put(3, t, t, Y); }
            if (form == 8) { long by = System.Math.Abs(a.val - b.val); last = put(LEA, d, m.ea(5, 0x501, T, m.sy(0), none, t, System.Math.Min(a.val, b.val), by == 2 ? 1 : by == 4 ? 2 : 3)); } else last = put(MOV, d, t);
        } else {
            m.hit("lower: a conditional move"); if (a.kind == 3) { turn(); (a, b) = (b, a); } real(); bool small = (T & 0xfff) == 1; long W = small ? 0x2004 : T; Tu t1 = fresh(W), t2 = fresh(W);
            foreach (var (t, o) in new[] { (t1, b), (t2, a) }) if (!small) at(MOV, c, t, o); else if (o.kind == 7) at(MOV, c, t, m.num(W, Expr.fix(W, o.val))); else at(0x160, c, t, o);
            var y = put(CMOV + ENCODE[cc], t1, t2); y.append(f); y.append(m.copy(t1)); last = put(MOV, d, small ? m.reg(T, m.part(t1.sym, 0, T, 1)) : t1);
        }
        if (d.kind is 1 or 2 && d.sym.def == x) d.sym.def = last; x.remove(); return last;
    }
    // ---------------------------------------------------------------- converting
    Tu control() { var r = m.reg(0x1004, physical(0x160)); m.w32(r.p + 0x28, physical(0x160).p); return r; }
    Tu limit(long T, long at) { var k = m.make(8, 0x4f9, T); m.w64(k.p + 0x24, m.i64(m.at(at))); m.w16(k.p + 0x2e, m.u16(m.at(at) + 10)); return k; }
    /// <summary>the part of LoConvert for a real number that becomes unsigned 8 bytes: 2 to the 63 is taken off first when the number reaches it, and put back as the highest bit</summary>
    Tu above(Tu x, Tu s) {
        m.hit("lower: a real number becomes unsigned 8 bytes"); long T = s.type; bool small = s.size == 4; var high = fresh(U64); var v = fresh(T); act(x, 0x110, U64).appendDst(high); m.ins(small ? 0x159 : 0x154, T, v, x, m.copy(s)); x.replace(s, m.copy(v)); var end = mark();
        void ask(long cc) { var f = m.reg(0x9000, m.temp(0x9000)); f.phys = physical(0x161); var y = m.ins(small ? 0x58 : 0x57, T, f, x, m.copy(v), limit(T, 0x10304d54)); f.sym.def = y; asks(x, cc, end, f, y); }
        ask(7); m.ins(small ? 0x2a2 : 0x2a1, T, m.copy(v), x, m.copy(v), limit(T, 0x10304d54)); ask(10); m.ins(3, U64, m.copy(high), x, m.copy(high), m.num(U64, long.MinValue)); end.before(x); return high;
    }
    /// <summary>LoConvert 101547d0</summary>
    Tu convert(Tu x) {
        var s = x.src; long from = s.type, to = x.type; if (s.kind is 7 or 8 && Num.cvt(s, to)) { m.hit("lower: a converted constant"); x.op = by(to, true); return x; }
        if (number(from) && number(to)) { x.op = s.cls == 1 ? s.size switch { 1 => 0x15b, 2 => 0x15d, _ => 0x15c } : s.size switch { 1 => 0x160, 2 => 0x162, _ => 0x161 }; return x; }
        if (real(from) && real(to)) { x.op = s.size == 4 ? 0x68 : 0x65; x.append(control()); return x; }
        if (number(from) && real(to)) {
            if (s.cls != 2) { x.op = x.size == 4 ? 0x67 : 0x66; x.append(control()); return x; } if (s.size == 4) { long wide = 0x2008; var t = fresh(wide); var c = m.copy(s); c.fl &= ~0x40L; var y = m.ins(0x161, wide, t, x, c); y.line = x.line; x.replace(s, m.copy(t)); x.op = x.size == 4 ? 0x67 : 0x66; x.append(control()); return x; }
            {
                m.hit("lower: unsigned 8 bytes become a real number"); var v = fresh(U64); m.ins(MOV, U64, v, x, m.copy(s)); x.replace(s, m.copy(v)); x.op = x.size == 4 ? 0x67 : 0x66; x.append(control());
                var f = m.reg(0x9000, m.temp(0x9000)); f.phys = physical(0x161); var test = m.ins(0x2a4, U64, f, none, m.copy(v), m.copy(v)); test.after(x); f.sym.def = test; var end = mark(); var add = m.ins(x.size == 4 ? 7 : 6, to, m.copy(x.dst), none, m.copy(x.dst), limit(to, 0x10304d60)); add.after(test); constant(add, add.src.next); asks(add, 6, end, f, test); end.after(add); return x;
            }
        }
        if (real(from) && number(to)) {
            long op = s.size == 4 ? 0x6f : 0x6e; if (x.cls == 1 && x.size >= 4) { x.op = op; return x; } var high = x.cls != 1 && x.size == 8 ? above(x, s) : none; long wide = x.cls == 1 ? 0x1004 : 0x1008; var d = x.dst; var t = fresh(wide); d.fl &= ~0x40L; x.replaceDst(d, t); x.op = op; x.type = wide; var y = m.ins(MOV, to, d, none, m.reg(to, m.part(t.sym, 0, to, to & 0xfff))); y.line = x.line; y.after(x); if (!high.no) { var z = m.ins(3, U64, m.copy(t), none, m.copy(t), m.copy(high)); z.after(x); } return x;
        }
        if (vec(from) && vec(to)) {
            m.hit("lower: one vector as another"); bool short0(long T) => (T >> 12 & 0x1f) is >= 0xc and <= 0xe && (T & 0xfff) <= 16;
            Tu whole16(Tu o) { x.op = 0x13d; o.type = x.type; if (o.kind is 1 or 2 && !(o.kind == 1 && !o.phys.no && o.phys.cls == 1)) o.sym = m.part(o.sym, 0, x.type, 16); return x; }
            if (ymm(to) && short0(from)) { x.type = to & 0x1f000 | from & 0xfff; return whole16(x.dst); } if (short0(to) && ymm(from)) return whole16(s); x.op = ymm(to) ? 0x327 : 0x13d; return x;
        }
        throw todo($"converting {from:x} to {to:x}");
    }
    // ---------------------------------------------------------------- calling
    static readonly long[] WHOLE = [2, 3, 9, 10], SCRATCH = [1, 2, 3, 9, 10, 11, 12];
    /// <summary>RegGetSubReg: the low part of a register; 4 bytes of an xmm register are found with the entry 0x10 further on</summary>
    internal Sy low(long index, long bytes) {
        var r = physical(index >= 0x140 && bytes <= 4 ? index + 0x10 : index); for (long q = m.u32(r.p + 0xc); q != 0; q = m.u32(q + 0x10)) if (m.u32(q + 0x24) == bytes * 8 && m.u32(q + 0x28) == 0 && ((m.u32(q) ^ m.u32(r.p)) & 0x1f000) == 0) return m.sy(q); throw todo($"no part of {bytes} bytes in register {index:x}");
    }
    static void into(Tu o, Sy r) { o.kind = 1; o.op = 0x4fb; o.phys = r; }
    /// <summary>LoLowerCall 100bdc80: the value a call gives comes in rax or xmm0 and is copied behind it</summary>
    Tu call(Tu x) {
        x.op = 0x18; Tu back = x; var t = x.dst; if (x.src.kind == 3) throw todo("a call through the address of data");
        if (!t.no && t.kind is 1 or 2) {
            long T = t.type; bool wide = (T & 0xfff) == 32;                                                // a vector comes in xmm0 (0x90) or ymm0 (0x70), an __m64 in 0x68
            if (t.cls >= 0xc) m.hit("lower: a call that gives a vector"); long index = t.cls switch { 5 => 0x140, 0xf => 0x68, >= 0xc => wide ? 0x70 : 0x90, _ => 1 };
            var r = fresh(m.glob(t.cls switch { 5 => 0x103fa7d8, 0xc => wide ? 0x103fa7c4 : 0x103fa7d4, 0xd => wide ? 0x103fa7c8 : 0x103fa7e0, 0xe => wide ? 0x103fa7cc : 0x103fa7e4, 0xf => 0x103fa7dc, _ => 0x103fa7b8 })); r.phys = physical(index); var link = t.sym.def; x.replaceDst(t, r); t = m.copy(t);
            var a = m.reg(T, m.part(r.sym, 0, T, T & 0xfff)); a.phys = low(index, T & 0xfff); var y = m.ins(by(T, true), T, t, none, a); y.after(x); if (link == x) t.sym.def = y; back = y;
        }
        arguments(x); destroyed(x); var rsp = m.reg(0x1008, physical(5)); rsp.phys = physical(5); x.append(rsp); return back;
    }
    /// <summary>LoProcessArgs 10147180: the arguments are made in front of the call from the last to the first; four go into registers, the others into the caller's own stack from rsp + 32 on</summary>
    void arguments(Tu x) {
        var A = x.srcs().Skip(1).Where(o => o.kind is 1 or 2 && !o.sym.def.no).ToList(); // a source without a maker (the object a destructor's state reads) is no argument
        var D = A.Select(o => o.sym.def).ToList(); var at = x; foreach (var d in D) { d.remove(); d.before(at); at = d; } m.w32(x.p + 0x48, 8 * A.Count); long stack = 0;
        for (int i = 0; i < A.Count; i++) {
            var d = D[i]; foreach (var o in d.srcs().ToList()) loose(o); A[i].sym.def = none; if (i < 4) { register(x, A[i], d, i); continue; }
            var s = d.src; var rsp = m.reg(0x1008, physical(5)); rsp.phys = physical(5); var to = m.make(6, 0x4fe, d.type); to.@base = rsp; to.disp = 0x20 + 8 * stack++; to.aset = 3; m.hit("lower: an argument on the stack"); var y = m.ins(by(d.type, true), d.type, to, none, m.copy(s)); y.after(d); d.remove(); x.drop(A[i]);
        }
        m.w32(m.func + 0xa4, Math.Max(m.u32(m.func + 0xa4), 0x20 + 8 * stack));
    }
    /// <summary>LoLoadArgIntoReg 10147ae0: no copy is made, the argument's own instruction writes the register. Without a prototype a real number goes into both registers</summary>
    void register(Tu x, Tu a, Tu d, int i) {
        long how = m.u8(x.p + 0x40); bool open = (how & 0x40) != 0 || how == 0x1c; var t = d.dst;
        bool vector = a.cls is 0xc or 0xd or 0xe && a.size <= 16; if (a.cls is >= 0xc && !vector) throw todo("a vector of another size as an argument"); if (vector) m.hit("lower: a vector as an argument");
        if (a.cls != 5 && !vector) {
            m.w8(x.p + 0x41, m.u8(x.p + 0x41) | 0x20); if (d.op == 0x524) { d.kind = 0xc; long T = 0x2000 | d.size; d.type = T; foreach (var o in d.srcs().Concat(d.dsts())) if ((o.fl & 0x80) == 0) o.type = T; } d.op = move(d.src);
            if (open && a.size < 4) { var v = m.temp(0x1004); foreach (var o in new[] { a, t }) { o.sym = v; o.type = 0x1004; } d.type = 0x1004; d.op = CONVERT; convert(d); }
            var r = low(WHOLE[i], a.size); into(t, r); into(a, r); return;
        }
        var f = low((vector ? 0x90 : 0x140) + i, a.size);                                       // 100068f8, 100068e8
        t.phys = f; a.phys = f; d.op = move(d.src); if (!open) return; m.hit("lower: a real number without a prototype"); long N = 0x2000 | d.size; var n = fresh(N); n.phys = low(WHOLE[i], d.size); var y = m.ins(0x13e, N, n, none, m.copy(a)); y.after(d); x.append(m.copy(n));
    }
    /// <summary>LoAddCallScratchRegs 100be5f0: the registers the call destroys; of a function whose code is known already only those it writes</summary>
    internal void destroyed(Tu x) {
        var o = x.src; var f = m.sy(0); if (o.kind == 4) f = o.sym; else if (o.kind is 1 or 2 or 3) { long e = m.u32(m.u32(o.sym.p + 0xc) + 4); if (e != 0 && (m.u32(e + 0x3b) >> 10 & 1) != 0) f = m.sy(e); }
        long known = 0; if (!f.no && m.u8(f.p + 0x34) == 4 && (m.u32(f.p + 0x3b) >> 15 & 1) != 0 && m.glob(0x103e5f30) != 0 && m.T(0xdd00) == 0 && DecideScore.IsReadDeterministic(m, f.p) && m.u32(f.p + 0x58) is var node && m.u32(node + 0x60) != 0 && (m.u8(m.func + 0xe8) & 0x20) == 0) { known = m.u32(node + 0x60); m.hit("lower: the callee's registers are known"); }
        var S = m.emptySet(1); bool free(Sy r) => !x.dsts().Any(d => d.kind == 1 && !d.phys.no && m.u32(d.phys.p + 0xc) == m.u32(r.p + 0xc) && (d.phys == r || m.i32(d.phys.p + 0x28) < m.i32(r.p + 0x24) + m.i32(r.p + 0x28) && m.i32(r.p + 0x28) < m.i32(d.phys.p + 0x24) + m.i32(d.phys.p + 0x28)));
        foreach (long k in SCRATCH.Concat(Enumerable.Range(0x70, 16).Select(k => (long)k))) if ((known == 0 || m.has(known, k)) && free(physical(k))) m.put(S, k);
        if (!m.has(S, 0x70) && (known == 0 || m.has(known, 0x70)) && !x.dsts().Any(d => d.kind == 1 && !d.phys.no && meets(d.phys, physical(0x80)))) { var r = m.reg(0xe010, physical(0x80)); r.phys = physical(0x80); x.appendDst(r); } if (m.u32(S) == 0) return; var L = m.make(0xa, 0x50b, 0); m.w32(L.p + 0x24, S); x.appendDst(L);
    }
    Tu reader(Tu x) { for (var y = x.next; !y.no; y = y.next) if (y.instr && y.srcs().Any(o => o.kind is 1 or 2 && o.sym == x.dst.sym)) return y; return none; }
    /// <summary>LoBranch 10044ee0, LoMakeCmpAdjacent 10044f60: the comparison has to stand directly in front of the jump</summary>
    Tu branch(Tu x) {
        var f = x.src.next; var c = f.sym.def; if (c.cls == 2) condition(x, UNSIGNED); m.w32(f.p + 0x28, m.T(0x113f4) + FLAGS); x.op = 0xff; adjacent(x, c); return x;
    }
    internal void adjacent(Tu u, Tu c) {
        if (u.prev == c || c.op != 0x53d) return; m.hit("lower: the comparison moves to its jump"); foreach (var o in new[] { c.src, c.src.next }) if (o.kind is 1 or 2 or 6) { var t = fresh(o.type); var s = m.copy(o); s.fl &= ~0x40L; m.ins(by(o.type, true), o.type, t, c, s); c.replace(o, m.copy(t)); } c.cut(); c.before(u);
    }
}
