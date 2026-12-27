using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>LoFinalRunAtEnd 100e0760: the last walk over the finished list, behind the scheduler. The order stays; instructions get their shorter forms</summary>
public class LoFinalRunAtEnd(Mem m) {
    const int RAX = 1, RDX = 3, RSP = 5, R11 = 0xc, FLAGS = 0x161, CARRY = 0x16a; const long ADD = 3, MOV = 0x13b, SUB = 0x29e, RET = 0x212, JMP = 0x103, JMPX = 0x104, LEA = 0x114, EPILOGUE = 0x597;
    readonly long I4 = m.glob(0x103fa654); readonly HashSet<long> zero = [];
    Sy register(long n) => m.sy(m.T(0x113f4) + 100 * n);
    static bool real(Tu o) => o is { kind: 1, phys: { no: false, cls: 1 } };
    static bool stack(Tu o) => real(o) && o.phys.id == RSP;
    static bool equal(Sy a, Sy b) => a == b || a.@base == b.@base && a.size == b.size && a.off == b.off;
    static bool twice(Tu x) => x.dst.kind == 1 && x.src.kind == 1 && equal(x.dst.phys, x.src.phys);
    static bool jump(Tu x) => x.kind == 0x11 && (x.m.u32(x.p + 0x3c) != 0 || x.op == 0x54d); static long m8(Tu x, long at) => x.m.u8(x.p + at);

    public static void run(Mem m) => new LoFinalRunAtEnd(m).go();
    void go() {
        bool made = false; var end = m.last;
        for (Tu t = m.first.next, next; t != end; t = next) {
            next = t.next; known(t);
            if (!t.instr) { if (t.kind == 0x1a) zero.Clear(); if (t.op == EPILOGUE) { made |= new TailCall(m).go(t); next = t.next; } continue; }
            step(t);
        }
        if (made) { if ((m.u32(m.func + 0xe4) & 0x80000) != 0) piece(); else area(); }
    }
    /// <summary>the registers whose upper 4 bytes the instruction in front of t has cleared</summary>
    void known(Tu t) {
        var p = t.prev; while (p.op == 0x3eb) p = p.prev; if (!p.instr) return;
        foreach (var d in p.dsts()) {
            if (real(d)) { long n = d.phys.@base.id; if (n is < 1 or > 16) continue; if (d.size == 4 && p.op is >= 1 and < 0x4f5 && p.kind != 0xe) zero.Add(n); else zero.Remove(n); }
            else if (d.kind == 0xa) foreach (long n in m.members(m.u32(d.p + 0x24))) zero.Remove(register(n).@base.id);
        }
    }
    /// <summary>MdmIsPlainMove: a move of a whole register, which does nothing when both are the same</summary>
    internal static bool plain(Tu x) => x.op switch {
        MOV or 0x13c or 0x13d or 0x142 or 0x143 or 0x15e or 0x15f or 0x326 or 0x327 or 0x32a or 0x32b or 0x344 or 0x345 => true,
        0x154 or 0x159 or 0x33e or 0x342 => x.size < 0x10, 0x151 or 0x33c => vector(x.m, x.src.type) && vector(x.m, x.dst.type) && x.size < 0x10, _ => false };
    internal static bool vector(Mem m, long type) => (type >> 12 & 0x1f) is 0xc or 0xd or 0xe && (type & 0xfff) <= 0x10 || new[] { 0x103e7370L, 0x103e736c, 0x103e7368 }.Any(g => ((m.glob(g) ^ type) & 0x1ffff) == 0);

    void step(Tu t) {
        if (t.op == 0x155) t.op = 0x154; else if (t.op == 0x15a) t.op = 0x159;
        if (plain(t) && twice(t)) { m.hit("last: a move of a register to itself"); t.remove(); return; }
        switch (t.op) {
            case MOV or (>= 0x23 and <= 0x31): move(t); break;
            case 0x0a: bit(t, 0x14); break;
            case 0x16d: bit(t, 0x15); break;
            case 0x2b5: bit(t, 0x13); if (t.op == 0x2b5 && t.dst.size == 8 && t.src.kind == 1 && t.src.next.kind == 1 && equal(t.src.phys, t.src.next.phys)) { m.hit("last: xor r,r of 8 bytes"); narrow(t, t.dst); m.retype(t.src, 0, I4); m.retype(t.src.next, 0, I4); } break;
            case 0x82 or RET: leave(t); break;
            case 0x2a4: test(t); break;
            case 0x577: t.remove(); break;
            case 0x154 or 0x159 or 0x33e or 0x342:
                if (twice(t)) t.remove();
                else if (Grg.zero(t.src)) { m.hit("last: xorps for zero"); t.op = 0x2b7; t.replace(t.src, t.dst); t.append(t.dst); }
                else if (t.dst.cls == 5 && t.src.kind == 1 && t.dst.kind == 1) { m.hit("last: movaps for movss/movsd"); t.op = 0x13d; } break;
            case 0x15c: if (rax(t, 8, 4)) { m.hit("last: cdqe"); t.op = 0x1b; } break;
            case 0x15d: if (rax(t, 4, 2)) { m.hit("last: cwde"); t.op = 0x71; } break;
            case 0x161: t.op = MOV; narrow(t, t.dst); break;
            case 0x160 when t.dst.size == 2 && t.dst.sym.cls == 3: m.hit("last: movzx of 2 bytes"); narrow(t, t.dst); break;
            case 0x160 or 0x162: if (t.dst.size == 8 && real(t.dst)) { m.hit("last: movzx of 8 bytes"); narrow(t, t.dst); } break;
        }
    }
    void narrow(Tu t, Tu o) { t.type = I4; m.retype(o, 0, I4); }
    static bool rax(Tu t, long to, long from) => real(t.dst) && real(t.src) && t.dst.size == to && t.src.size == from && t.dst.phys.@base.id == RAX && t.src.phys.@base.id == RAX;
    void move(Tu t) {
        Tu s = t.src, d = t.dst; bool mov = t.op == MOV; if (d.kind != 1) return;
        if (s.kind == 1 && s.phys == d.phys && (mov || t.size == 8)) { m.hit("last: cmov to itself"); t.remove(); return; }
        if (d.size != d.sym.@base.size && d.phys.@base.id is < 1 or > 16) return;
        if (s.kind == 7) { if (t.size == 8 && s.val == m.num(I4, s.val).val) { m.hit("last: a constant of 4 bytes"); long type = t.type & 0x1f000 | 4; t.type = type; half(d, type); m.recast(s, type); } return; }
        if (s.kind == 1 && t.size == 8 && zero.Contains(s.phys.@base.id) && (mov || zero.Contains(d.phys.@base.id))) { m.hit("last: the upper half is known"); long type = t.type & 0x1f000 | 4; t.type = type; half(d, type); half(s, type); return; }
        if (!mov || s.kind is not (6 or 1 or 2) || !(t.size == 2 || t.size == 1 && m.T(0xdd08) != 0) || s.kind == 6 && s.op == 0x504) return;
        m.hit("last: movzx for a short mov"); t.op = t.size == 1 ? 0x160 : 0x162; narrow(t, d);
    }
    void half(Tu o, long type) { o.phys = Write.part(o.phys, 0x20, 0); m.recast(o, type); }
    static bool power(ulong v, out int n) { n = System.Numerics.BitOperations.TrailingZeroCount(v); return System.Numerics.BitOperations.IsPow2(v); }
    bool asks(Tu x, long r) => Free.touches(x.srcs(), register(r)); bool sets(Tu x, long r) => Free.touches(x.dsts(), register(r));

    /// <summary>PpBitOp 10196070: and, or, xor with one bit from 7 on become btr, bts, btc when nobody asks for the flags</summary>
    void bit(Tu t, long op) {
        if (m.T(0xdd08) != 0 && t.src.kind != 1 || t.src.next is not { no: false, kind: 7 } c || t.size < 4) return;
        ulong v = unchecked((ulong)c.val); if (op == 0x14) { v = ~v; if (t.size == 4) v &= 0xffffffff; } if (!power(v, out int n) || n < 7) return;
        if (!t.dst.next.no) for (var x = t.next; x.kind is not (0x19 or 0x1a); x = x.next) if (x.instr) { if (asks(x, FLAGS)) return; if (sets(x, FLAGS)) break; }
        m.hit($"last: bit operation {op:x}"); t.replace(c, m.num(m.glob(0x103fa82c), n)); t.op = op;
    }
    /// <summary>LoTestToBitTestPeep 10196c20: test of one bit becomes bt when the only question is zero or not</summary>
    void test(Tu t) {
        if (t.src.kind != 1 || t.src.next.kind != 7 || t.src.size == 1 || !power(unchecked((ulong)t.src.next.val), out int n)) return;
        var x = t.next; for (; ; x = x.next) { if (x.no || x.kind is 0x19 or 0x1a) return; if (!x.instr) continue; if (asks(x, FLAGS)) break; if (sets(x, CARRY)) return; }
        if (jump(x) && (alive(x.label().next) || alive(x.next))) return; long c = Peeps.asks(x); if (c is not (1 or 2)) return;
        m.hit("last: bt for test"); Peeps.change(x, c == 1 ? 0xa : 7); t.replace(t.src.next, m.num(m.glob(0x103fa64c), n)); t.op = 0x12;
    }
    /// <summary>LoCheckCCLiveness 10196db0</summary>
    bool alive(Tu x) { for (; !x.no; x = x.next) if (x.instr) { if (asks(x, FLAGS)) return true; if (sets(x, FLAGS)) return false; } return false; }
    /// <summary>LoFinalOptimizeRet 100b5710: rep ret as the goal of a jump, or behind one</summary>
    void leave(Tu t) {
        bool goal() { for (var x = t.prev; ; x = x.prev) { while (!x.no && !x.instr && x.kind != 0x1a) x = x.prev; if (x.no || x.kind != 0x1a) return false; if (m.u32(x.p + 0x30) != 0) return true; } }
        if (m.T(0xdd08) != 0 && t.src.val == 0 && goal() || before(t) is { no: false } q && jump(q)) { m.hit("last: rep ret"); t.op = 0x213; }
    }
    static Tu before(Tu x) { do x = x.prev; while (!x.no && !x.instr); return x; }

    /// <summary>TryRemoveArgumentAreaFromStackFrame 1016d6d0: the only calls have become jumps, so the frame that held nothing but their argument area goes</summary>
    void area() {
        long f = m.func, size = m.i32(f + 0x70); if (!TailCall.only(m)) return;
        foreach (var x in m.list().Where(x => x.instr)) {
            if (x.kind == 0xe) return; if (!asks(x, RSP) || x.op is JMP or JMPX) continue;
            if (x.op is not (ADD or SUB) || !stack(x.src) || x.src.next.kind != 7 || (int)x.src.next.val != size) return;
        }
        m.hit("last: the argument area goes"); m.list().First(x => x.op == SUB).remove(); long save = m.T(0x115b4); if (save != 0) m.w32(save + 0x18, m.i32(save + 0x18) - size);
        for (Tu x = m.first.next, next; x != m.last; x = next) {
            next = x.next; if (x.op != ADD || !stack(x.dst)) continue; x.remove();
            var r = next; while (!r.no && r.op is not (RET or 0x82)) r = r.next; if (!r.no) leave(r);
            if (next.op is JMP or JMPX && before(next) is var q && !q.no && jump(q) && !q.label().no && FgDoEarlyLateFlowOptsOnce.around(q)) next = q.next;
        }
        void lower(long at) => m.w32(at, m.i32(at) - size);
        foreach (var v in TailCall.parameters(m)) {
            var b = v.@base; if (m.T(0x11500) != 0) foreach (var o in m.sharers(b).ToList()) if (o != b && o.cls != 5) lower(o.cls == 3 ? o.p + 0x2c : m.u32(o.p + 4) + 0x18);
            lower(m.u32(b.p + 4) + 0x18);
        }
        m.w32(f + 0x70, 0);
    }
    /// <summary>LoFinalCleanupFunclet 10193c70: the same for a piece of a function</summary>
    void piece() {
        long g = m.u32(m.func + 0x2c); if (m.u32(g + 4) == 5 || m.u32(m.func + 0x70) != 0x20 || (m.u32(g + 0x58) & 3) != 0 || m.list().Any(x => x.kind == 0xe)) return;
        m.hit("last: a piece without a frame"); var a = m.list().First(x => x.op == SUB); a.prev.remove(); a.remove(); var b = m.list().Last(x => x.op == ADD); b.next.remove(); b.remove(); m.w32(m.func + 0x70, 0);
    }
}

/// <summary>LoFinalTryCallRetToJmp 1016cba0: a call directly in front of the epilogue becomes a jump behind it</summary>
public class TailCall(Mem m) {
    const long MOV = 0x13b; readonly Dictionary<int, Tu> stores = [];
    static bool store(long op) => op is MOV or 0x154 or 0x159;
    /// <summary>StackHasOnlyArgumentArea</summary>
    public static bool only(Mem m) => ((m.i32(m.func + 0xa4) + 15) & ~15L) + 8 == m.i32(m.func + 0x70);
    public static IEnumerable<Sy> parameters(Mem m) { for (var a = m.tu(m.u32(m.list().First(x => x.kind == 0x17).p + 0x2c)); !a.no; a = a.next) yield return a.sym; }

    public bool go(Tu mark) {
        var c = mark.prev; bool shared = false;
        for (; !c.no; c = c.prev) { if (c.op is 0x7e or 0x141 && c.dst.kind == 1) continue; if (c.kind != 0x1a) break; shared |= m.u32(m.u32(c.p + 0x2c) + 0x3f) != 0; }
        if (c.kind != 0xe) return false; var end = check(mark, c); if (end is null) return false;
        bool piece = (m.u32(m.func + 0xe4) & 0x80000) != 0; if (piece && m.list().Any(x => x.instr && x.dst.kind == 1 && x.dst.phys.@base.id == 3)) return false;
        if (shared) {
            if (piece) return false; long n = 0; for (var x = c.next; x != end.next; x = x.next) if (x.instr) n += Encode.size(m, x); if (only(m)) n -= 4;
            if (n > (m.T(0xdd08) != 0 ? 7 : 0)) return false; m.hit("last: a copy of the epilogue behind the call"); var at = c.next;
            for (var x = at; ; x = x.next) { if (x.kind == 0x1a) continue; var y = new Expr(m).clone(x); y.before(at); if (x.kind == 0xf) { end = y; break; } }
        }
        if (c.srcs().Any(lost)) { m.hit("last: the target goes through rax"); var r = m.sy(m.T(0x113f4) + 100); var o = m.reg(c.src.type, r); o.phys = r; var x = m.ins(MOV, c.src.type, o, c, c.src); c.replace(c.src, x.dst); }
        arguments(c); m.hit(c.src.kind == 4 ? "last: jmp for call" : "last: jmp for a call through a pointer");
        Load.line(m, c.line); var to = c.src; c.drop(to); to.fl &= ~0x40L; var j = m.make(0x11, to.kind == 4 ? 0x103 : 0x104, 0); j.bd = 1; j.src = m.use(to); m.regsOf(j, to); j.before(end); j.line = m.line;
        var last = j.srcs().Last(); last.next = c.src; c.src = m.tu(0); m.w8(j.p + 0x38, m.u8(j.p + 0x38) | m.u8(c.p + 0x38) & 1);
        if (j.srcs().Any(Mem.readsVolatile)) m.volatilize(j); c.remove(); end.remove(); return true;
    }
    bool lost(Tu o) => o.kind == 1 && o.phys is { no: false, cls: 1 } && (m.glob(0x10001a40 + o.phys.id * 4) & 1) != 0 || o.kind == 2 && local(o.sym) || o.kind is 5 or 6 && !o.msym.no && local(o.msym);
    Tu place(Sy v, long type) { var o = m.make(2, m.glob(0x100025b8 + 4 * v.cls), type); o.sym = v; return o; }
    static bool local(Sy v) => v.cls is >= 3 and <= 6;
    /// <summary>arguments on the stack: their stores go into the function's own parameters; one that puts a parameter back where it came from goes, and its load too when nothing else reads it</summary>
    void arguments(Tu c) {
        var own = parameters(m).ToList(); var loads = new List<Tu>();
        foreach (var (slot, x) in stores.OrderBy(e => e.Key)) {
            if (same(x) is { } load) { m.hit("last: an argument that is the own parameter"); loads.Add(load); x.remove(); }
            else { m.hit("last: an argument into the own parameter"); x.replaceDst(x.dst, place(own[slot], x.type)); }
        }
        foreach (var x in loads) for (var y = x.next; !y.no; y = y.next) if (y.instr) {
            if (Free.touches(y.srcs(), x.dst.phys) || y.kind is 0x11 or 0x13) break;
            if (y.kind == 0xf || Free.touches(y.dsts(), x.dst.phys)) { x.remove(); break; }
        }
    }
    /// <summary>ArgumentIsSameSlotParameter 1016dad0</summary>
    Tu? same(Tu x) {
        if (x.src.kind != 1 || x.src.phys.no) return null; var y = x.prev; for (; !y.no; y = y.prev) { if (y.kind == 0x1a) return null; if (y.instr && Free.touches(y.dsts(), x.src.phys)) break; }
        return !y.no && y.size == x.size && store(y.op) && y.src is { kind: 2, sym.cls: 5 } a && m.i32(m.u32(a.sym.p + 4) + 0x18) - m.i32(m.func + 0xa8) - m.i32(m.func + 0x70) - 8 == x.dst.disp ? y : null;
    }
    /// <summary>LoCheckCallRetToJmp 1016cfe0: the return behind the epilogue when nothing speaks against the jump</summary>
    public Tu? check(Tu mark, Tu c) {
        long f = m.func, o = m.T(0x850), fe = m.u32(f);
        if (m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0 || (m.u32(o + 0x394) & 0x4100000) != 0 || (m.u32(f + 0xe4) & 0x1800) != 0 || (m.u32(f + 0xe8) & 0x100) != 0 || (m.u32(f + 0x5c) & 1) != 0 || m.T(0x1073c) == 1 || m.T(0x123f4) != 0 || (m.u32(o + 0x398) & 0x1400) != 0) return null;
        long area = m.u32(c.p + 0x48);
        if (area > 0x20) {
            if ((m.u32(fe + 0x20) & 0x40) != 0 || area > m.i32(f + 0x8c) * 8) return null; var wall = c.prev; while (!wall.no && !(wall.op is 0x595 or 0x590 || wall.kind is 0x11 or 0xe)) wall = wall.prev;
            var own = parameters(m).ToList();
            for (int off = 0x20; off < area; off += 8) {
                if (Effects.unused(c, off / 8 + 1)) continue; var x = c;
                for (; ; x = x.prev) { if (x == wall.prev) return null; if (store(x.op) && x.dst is { kind: 6, op: 0x4fe } d && d.@base.phys.@base.id == 5 && d.disp == off) break; }
                for (var y = x; y != c.next; y = y.next) if (y.instr && y.srcs().Any(s => m.touches(s, place(own[off / 8], x.type)))) return null; stores[off / 8] = x;
            }
        }
        if (c.srcs().Concat(c.dsts()).Any(a => a.kind == 0xb && m.inside(m.u32(a.p + 0x24)).Any(local))) return null;
        int saved = 0, back = 0; var e = mark.next;
        for (; !e.no && e.kind != 0xf; e = e.next) {
            if (e.kind == 0x1a) return null; if (!e.instr || e.dst.no) continue; if (e.dst.kind != 1) return null; var r = e.dst.phys; long n = r.@base.id;
            if (n == 0xc && e.op == 0x114 && e.src.kind == 5 && e.src.@base is { no: false, kind: 1 } b && b.phys.id == 5) { if (saved++ > 0) return null; continue; }
            if (n == 5 && e.op == MOV && e.src.kind == 1 && e.src.phys.id == 0xc) { if (back++ > 0) return null; continue; }
            if (!Pick.saved(r) && n != 5) return null;
        }
        return saved != back || saved > 0 && c.srcs().Any(s => s.kind == 1 && s.phys.id == 0xc) || e.no ? null : e;
    }
}
