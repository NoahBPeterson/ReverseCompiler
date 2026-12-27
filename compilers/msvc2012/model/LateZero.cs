using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>small things all steps of the late optimizer use</summary>
public static class Phys {
    public static bool xmm(Tu o) => o.kind == 1 && o.phys is { no: false, id: >= 0x70 and <= 0x7f or >= 0x90 and <= 0x15f };
    /// <summary>TupleType::Init 1007da70</summary>
    public static long type(long cls, long size) => size & 0xfff | (cls & 0x1f) << 12;
    /// <summary>MakePhysReg: an operand that is a machine register</summary>
    public static Tu leaf(Mem m, Sy r, long type) { var o = m.reg(type, r); o.phys = r; return o; }
    /// <summary>the whole xmm register of an operand (MscGetCorrespondingXMMRegister 1006d040)</summary>
    public static Tu full(Mem m, Tu o, long type) => leaf(m, Pick.whole(o.phys), type);
    /// <summary>InsertSrc2 1019ef00: a new second source</summary>
    public static void second(Tu x, Tu o) { var a = x.src; o = x.m.use(o); o.next = a.next; a.next = o; }
}

/// <summary>LgoEvaluateUpperBits 1021e6e0 (only with /arch:AVX): are the upper halves of the ymm registers in use? In front of a call, a jump out of the function and the end of the function they are cleared by vzeroupper</summary>
public sealed class UpperHalves(Mem m) {
    long kept; readonly Tu none = m.tu(0);
    static bool wide(Tu o) => Phys.xmm(o) && o.size > 16; static bool any(Tu o) { for (; !o.no; o = o.next) if (wide(o)) return true; return false; }
    bool type(long t) => new[] { 0x103e7370L, 0x103e736c, 0x103e7368 }.Any(a => ((t ^ m.glob(a)) & 0x1ffff) == 0) && (t & 0xfff) > 16;
    bool result(Tu x) => type(x.type) || !x.dst.no && wide(x.dst);
    /// <summary>the function itself returns a whole ymm register: the kinds of p2type 100be420 that become a 32-byte type (kind 0xd: by the size code, ParsePackLength 101c2b90)</summary>
    bool given() { long f = m.u32(m.func); return (m.u8(f + 0x3b) & 0x1f) switch { 0xd => m.u32(f + 0x44) is 0x1d or 0x1e or 0x1f, 0x14 or 0x15 or 0x16 => true, _ => false }; }
    void clear(Tu x) {
        m.hit("zero: vzeroupper is put in"); var z = m.make(0xc, 0x3eb, m.glob(0x103fa2c0)); z.bd |= 1; z.line = m.line; z.before(x);
        for (int r = 0x80; r <= 0x8f; r++) z.appendDst(Phys.leaf(m, m.sy(m.T(0x113f4) + 100 * r), m.glob(0x103fa2b8)));
        if (kept == 0) { kept = m.emptySet(1); for (int r = 0x70; r <= 0x7f; r++) m.put(kept, r); } var s = m.make(0xa, 0x50b, 0); m.w32(s.p + 0x24, kept); z.append(s);
    }
    /// <summary>one block; the answer: upper halves in use at its end</summary>
    public bool block(Bl b, bool dirty) {
        var waiting = none; Tu end = b.end, next;
        for (var x = b.first.next; x != end; x = next) {
            next = x.next;
            switch (x.op) {
                case 0x18:
                    waiting = none; if (dirty) { if (!result(x)) dirty = false; if (!any(x.src.next)) clear(x); continue; }
                    if (result(x)) { dirty = true; continue; } goto default;
                case 0x103: if (b.to().Any() || !dirty || any(x.src.next)) continue; clear(x); return false;
                case 0x3ea: if (!dirty && !waiting.no) { m.hit("zero: vzeroupper in front of vzeroall goes"); waiting.remove(); } waiting = none; dirty = false; continue;
                case 0x3eb: if (!dirty) { m.hit("zero: a second vzeroupper goes"); x.remove(); } else { waiting = x; dirty = false; } continue;
                case 0x592: for (var o = m.tu(m.u32(x.p + 0x2c)); !o.no; o = o.next) if (wide(o)) { dirty = true; break; } continue;
                case 0x82: case 0x212: case 0x597: if (dirty && !given()) { clear(x); return false; } return dirty;
                default: if (!dirty && x.instr && (type(x.type) || any(x.dst))) dirty = true; continue;
            }
        }
        return dirty;
    }
}

/// <summary>LgoTrackZero 1006ef20 (19b.30): which 32-bit lanes of the xmm registers are certainly zero. With that a scalar conversion becomes a packed one, zeroing is dropped or becomes xorps</summary>
public sealed class LgoTrackZero(Mem m) {
    sealed class State { public ulong came, left; public bool seen, writes, camedirty, leftdirty; public List<Tu> open = []; }
    readonly long F4 = m.glob(0x103fa2b8), F8 = m.glob(0x103fa2bc), I16 = m.glob(0x103fa2c0); ulong now;

    public static void run(Mem m) => new LgoTrackZero(m).go();
    void go() {
        bool avx = m.u8(m.T(0x850) + 0x364) != 0;
        var B = m.blocks().ToList(); for (int i = 0; i < B.Count; i++) m.w32(B[i].p + 0xb8, i); var S = B.ToDictionary(b => b.p, _ => new State()); bool some = false, changed;
        do {
            changed = false; foreach (var b in B) {
                var s = S[b.p]; ulong came = ulong.MaxValue; bool any = false, dirty = false; foreach (var a in b.from()) { any = true; came &= S[a.from.p].left; dirty |= S[a.from.p].leftdirty; } if (!any) came = 0;
                if (avx && (!s.seen || dirty != s.camedirty)) { s.camedirty = dirty; if (!s.seen || dirty) dirty = new UpperHalves(m).block(b, dirty); changed |= dirty != s.leftdirty; s.leftdirty = dirty; }
                if (s.seen && came == s.came) continue; s.came = now = came;
                if (!s.seen || s.writes) { block(b, s); some |= s.writes; }
                changed |= now != s.left; s.left = now; s.seen = true;
            }
        } while (some && changed);
        foreach (var b in B) foreach (var x in S[b.p].open) clear(x);
    }
    /// <summary>LgoPostProcess 1019ee90</summary>
    void clear(Tu x) => zeroed(x, x.dst.size == 8 ? F8 : F4);
    void zeroed(Tu x, long type) { m.hit("zero: xorps in front of a conversion"); var d = x.dst; m.ins(0x2b7, type, Phys.full(m, d, type), x, Phys.full(m, d, type), Phys.full(m, d, type)); Phys.second(x, Phys.full(m, d, type)); }

    static int number(Sy r) => (int)(r.@base.id - 0x70);
    int lanes(Tu o) => Phys.xmm(o) ? (int)(now >> 4 * number(o.phys) & 15) : 0;
    static int pairs(int a) => ((a & 12) == 12 ? 12 : 0) | ((a & 3) == 3 ? 3 : 0);

    /// <summary>LgoEvaluateZero 1006d150 (19b.31)</summary>
    void block(Bl b, State s) {
        s.open.Clear(); Tu end = b.end, next;
        for (var x = b.first.next; x != end; x = next) {
            next = x.next; if (!x.instr) continue; Tu then;
            for (var d = x.dst; !d.no; d = then) {
                then = d.next; if (d.kind == 0xa) { ulong gone = 0; foreach (long r in m.members(m.u32(d.p + 0x24))) if (r is >= 0x70 and <= 0x7f or >= 0x90 and <= 0x15f) { gone |= 15ul << 4 * number(m.sy(m.T(0x113f4) + 100 * r)); s.writes = true; } now &= ~gone; continue; }
                if (!Phys.xmm(d)) continue; s.writes = true; int n = 4 * number(d.phys); var (kill, make) = step(x, d, then, s); now = now & ~(unchecked((ulong)kill) << n) | unchecked((ulong)make) << n;
            }
        }
    }
    /// <summary>which lanes are unknown behind the instruction and which are zero. The groups of opcodes: byte table 1006e754</summary>
    (int, int) step(Tu x, Tu d, Tu then, State s) {
        Tu none = m.tu(0), p = x.src, q = p.no ? none : p.next; bool zero = !p.no && Grg.zero(p); int A = p.no ? 0 : lanes(p), D = lanes(d), make = 0; int B = q.no ? 0 : lanes(q); Tu r3 = q.no ? none : q.next; int C = r3.no ? 0 : lanes(r3);
        void wipe() { if (!wiped(x, d)) return; make = 15; }          // the rule for a loaded zero
        long g = x.op is >= 4 and < 0x476 ? m.u8(m.at(0x1006e754 + x.op - 4)) : 0x29;
        switch (g) {
            case 0x00: return (15, pairs(A) & pairs(B));
            case 0x01: return (15, A & B);
            case 0x02: return (3, 0);
            case 0x03: return (1, 0);
            case 0x04: return (15, pairs(A) | pairs(B));
            case 0x05: return (15, (A & 2) != 0 ? 12 : 0);
            case 0x06: case 0x0c: make = g == 6 ? A : pairs(A); if (zero && d.size <= 16) wipe(); return (15, make);
            case 0x07: return (3, 12 | ((A & 12) == 12 ? 2 : 0));
            case 0x08: case 0x0b: return convert(x, d, s, g == 8 ? 1 : 3);
            case 0x09: case 0x0a: return convert(x, d, s, g == 10 ? 1 : 3);
            case 0x0d when p.size == 4: whole(x, d, I16); make = 14; if (zero) wipe(); return (1, make);
            case 0x0d: case 0x11: if (Phys.xmm(p) && p.phys.@base == d.phys.@base && (A & 12) == 12 && then.no) { m.hit("zero: movq to itself"); x.remove(); return (0, 0); } goto case 0x12;
            case 0x12: whole(x, d, I16); make = 12; if (zero) wipe(); return (3, make);
            case 0x0e: if (d.size < 32 && (zero || (A & 3) == 3)) wipe(); return (15, make);
            case 0x0f: return (12, 0);
            case 0x10: return (3, zero ? 3 : 0);
            case 0x13: case 0x15: {
                int low = g == 0x13 ? 3 : 1, high = 15 & ~low;
                if (Phys.xmm(p)) { make = A & low; if ((D & high) == high && (A & high) == high) register(x); } else { make = high; if (x.dst.size < 16) whole(x, x.dst, g == 0x13 ? F8 : F4); }
                if (zero) wipe(); return (low, make);
            }
            case 0x14: if (d.size < 32 && (zero || A == 15)) wipe(); return (15, make);
            case 0x16: if (Phys.xmm(p) && Phys.xmm(q) && p.phys.@base == q.phys.@base && p.phys.@base == d.phys.@base) wipe(); return (15, make);
            // three factors: FMA4 (0x1f to 0x22) and XOP
            case 0x1f: m.hit("zero: three factors"); return (15, A & B & C);
            case 0x20: m.hit("zero: three factors"); return (15, pairs(A) & pairs(B) & pairs(C));
            case 0x21: m.hit("zero: three factors"); return (1, 14 | A & B & C & 1);
            case 0x22: m.hit("zero: three factors"); return (3, 12 | ((A & B & C & 3) == 3 ? 3 : 0));
            case 0x23: return (15, 0);
            case 0x24: case 0x26: return (15, A);
            case 0x25: return (15, pairs(A));
            case 0x27: return (1, A & 1);
            case 0x28: return (3, A & 3);
            // FMA3 (102caeb6): the compiler has the two halves exchanged. The forms with one number (dope bit 0x10000000) count as writing everything, the packed ones as writing the lowest lanes only
            case 0x29 when x.op is > 0 and < 0x4f5 && (m.u32(m.at(0x10009fdc + 8 * x.op)) & 0x80) != 0: {
                m.hit("zero: a fused multiply and add"); bool two = x.type == m.glob(0x103fa2b0) || (x.type >> 12 & 0x1f) == 0xd && (x.type & 0xfff) <= 16;
                if ((m.u32(m.at(0x10009fd8 + 8 * x.op)) & 0x10000000) == 0) return (two ? 3 : 1, 0); return (15, !Phys.xmm(r3) ? 0 : two ? pairs(A) & pairs(B) & pairs(C) : A & B & C);
            }
            case 0x29: return (15, 0);
            // the forms with a source of their own for the upper lanes (/arch:AVX)
            case 0x17: case 0x1a: return (15, A & 12);
            case 0x18: return (15, A & 14);
            case 0x19: if (p.size >= 32) return (15, 0); goto case 0x07;
            case 0x1b: return (15, A & 3);
            case 0x1c: make = A & 12 | B & 3; if (Phys.xmm(q) && (A & B & 12) == 12) { register(x); make |= 12; } if (!q.no && Grg.zero(q)) make |= 3; return (15, make);
            case 0x1d: make = A & 14 | B & 1; if ((A & B & 14) == 14) register(x); return (15, make);
            case 0x1e: now = ulong.MaxValue; return (0, 0);
            default: throw new NotImplementedException($"LgoEvaluateZero: group {g:x}");
        }
    }
    void whole(Tu x, Tu d, long type) => x.replaceDst(d, Phys.full(m, d, type));

    /// <summary>LgoRemoveOrConvertToXor 101a7180 (19b.33): an instruction that writes zero goes, or becomes xorps</summary>
    bool wiped(Tu x, Tu d) {
        d = x.dst; if (new[] { 0x103e8184L, 0x103e8188, 0x103e818c }.Any(g => m.glob(g) == x.type) || !d.next.no) return false;
        if (lanes(d) == 15) m.hit("zero: zero already"); else { m.hit("zero: xorps for a zero"); m.ins(0x2b7, F4, Phys.full(m, d, F4), x, Phys.full(m, d, F4), Phys.full(m, d, F4)); }
        x.remove(); return true;
    }
    /// <summary>LgoMakeFullRegMov 101a7da0: the whole register moves, or the move to itself goes</summary>
    void register(Tu x) {
        if (x.op is not (0x154 or 0x159 or 0x33e or 0x342)) x.drop(x.src); else if (!x.src.next.no && Phys.xmm(x.src.next)) x.drop(x.src.next); Tu d = Phys.full(m, x.dst, F4), s = Phys.full(m, x.src, F4);
        if (d.phys == s.phys) { m.hit("zero: a register to itself"); x.remove(); return; }
        m.hit("zero: movaps for a scalar move"); x.op = 0x13d; x.replaceDst(x.dst, d); x.replace(x.src, s);
    }
    /// <summary>LgoCheckNConvertToPackedOperation 1019e9e0 (19b.32)</summary>
    (int, int) convert(Tu x, Tu d, State s, int low) {
        if ((m.u32(m.T(0x850) + 0x398) & 0x40) != 0 || d.cls != 5) return (15, 0);
        var p = x.src; bool reg = Phys.xmm(p), wide = d.size == 8; int A = lanes(p), high = wide ? 12 : 14; long load = 0, op;
        switch (x.op) {
            case 0x68: case 0x417: if (reg && (A & 2) == 0) return open(); if (!reg) load = 0x159; op = 0x62; high = 12; break;
            case 0x65: case 0x414: if (reg && (A & 12) != 12) return open(); if (!reg) load = 0x154; op = 0x5e; high = 14; break;
            case 0x66: case 0x67: case 0x415: case 0x416: if (p.size == 8) { zeroed(x, wide ? F8 : F4); return (low, high); } load = 0x13e; op = wide ? 0x5a : 0x5b; break;
            case 0x202: case 0x219: case 0x418: case 0x419: if (!reg) load = 0x159; op = x.op is 0x202 or 0x418 ? 0x201 : 0x218; low = 15; high = 0; break;
            case 0x296: case 0x41a: if (reg && (A & 12) != 12) return open(); if (!reg) load = 0x154; op = 0x294; high = 12; break;
            case 0x297: case 0x41b: if (reg && (A & 14) != 14) return open(); if (!reg) load = 0x159; op = 0x295; high = 14; break;
            default: throw new NotImplementedException("LgoCheckNConvertToPackedOperation: " + x.op.ToString("x"));
        }
        m.hit("zero: packed conversion");
        if (load != 0) {
            long type = load == 0x13e ? I16 : load == 0x154 ? F8 : F4; var y = m.ins(load, type & ~0xfffL | p.size, Phys.full(m, d, type), x, p); x.replace(p, Phys.full(m, d, p.type));
            if (m.T(0xec38) != 0 && y.srcs().Any(o => o.isvolatile)) { m.volatilize(y); m.lessVolatile(x); }
        }
        x.op = op; if (d.size != 16) whole(x, d, wide ? F8 : F4); return (low, high);
        (int, int) open() { if (reg && p.phys.@base == d.phys.@base) return (low, 0); if (reg && m.u8(m.T(0x850) + 0x364) != 0) return (15, A & high0()); s.open.Insert(0, x); return (low, high0()); }
        int high0() => wide ? 12 : 14;
    }
}
