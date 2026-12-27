using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>The bytes of one machine instruction: decode 100c0f50 with makeEA 100c2d20, immed 100c36d0, value 100c3f00, get_mod 100c3c80, encodeAVXPrefix 10250aa0.
/// Each opcode has up to five forms, tried in order; the first whose operands fit is written. -1 stands for a byte the model leaves open (places and labels, the inner bytes of an AVX prefix).</summary>
public sealed class Encode {
    readonly Mem m; readonly Tu x; readonly List<int> front = [], body = []; int rex, main; long w, op, count; Tu a, b, c, d; int plain;
    public readonly List<int> code = [];
    public static int size(Mem m, Tu x) => new Encode(m, x).code.Count;

    int low4(Tu t) => (int)m.i32(t.p + 0x28);
    int u8(long at) => (int)m.u8(at);
    long low => m.glob(0x10009fd8 + 8 * op); long high => m.glob(0x10009fdc + 8 * op); int second => u8(m.at(0x1000e550 + op)); int digit => unchecked((sbyte)second) >> 3;
    static NotImplementedException open(string what) => new("decode: " + what);
    /// <summary>Encodings the table still has from the 32-bit compiler. Nothing hands them to the encoder: no routine that makes or changes an instruction names an x87 opcode (0x7c, 0x84 to 0xed; all constants of the
    /// code scanned) and neither do the tables of the intrinsics (102faf58) and of the AVX forms (1000c788); jumps have 1 or 4 bytes; segment registers only stand in moves</summary>
    static NotSupportedException never(string what) => new("made by no routine of this compiler: " + what);
    static long id(Tu t) => t.phys.id;
    long number(Tu t) => m.u32(t.phys.p + 0x2c);
    long full(Tu t) => t.phys.@base.id;
    static bool reg(Tu t) => t.op == 0x4fb;
    static bool xmm(Tu t) => t.kind == 1 && id(t) is >= 0x70 and <= 0x7f or >= 0x90 and <= 0x15f;
    static bool wide(Tu t) => t.kind == 1 && id(t) is >= 0x90 and <= 0x15f;
    static bool mmx(Tu t) => t.kind == 1 && id(t) is >= 0x68 and <= 0x6f;
    static bool x87(Tu t) => reg(t) && id(t) is >= 0x53 and <= 0x5f;
    static bool whole8(Tu t) => t.cls is >= 1 and <= 4 && t.size == 8;
    bool accumulator(Tu t) => reg(t) && full(t) == 1 && id(t) != 0x41;
    static bool number(long kind, long o) => kind is 7 or 4 || kind == 3 && o != 0x4fc || kind == 5 && o is 0x502 or 0x503;
    static bool constant(Tu t) => number(t.kind, t.op);
    static bool small(long v) => v is >= -128 and <= 127;

    public Encode(Mem m, Tu x) {
        this.m = m; this.x = x; op = x.op; a = b = c = d = m.tu(0); if (op is 0 or > 0x4f4) return;
        w = x.kind switch { 0xc => x.size, 0xe => 4, 0xf => 0, 0x11 => op is 0x100 or 0x102 or 0x107 ? 1 : op is >= 0xfb and <= 0xff or 0x103 or 0x104 ? 4 : throw open($"jump {op:x}"), _ => throw open($"kind {x.kind:x}") };
        count = unchecked((sbyte)u8(m.at(0x1000db60 + op))); var nil = m.tu(0); Tu after(Tu t) => t.no ? nil : t.next;
        if ((low & 0x800) != 0) { a = x.dst; b = x.src; } else { a = x.src; b = after(a); } c = after(b); d = after(c); var e = after(d);
        sides(); if ((low & 0x8000000) != 0) three(e);
        if ((high & 0x200) != 0) front.Add(op < 0x4ec ? 0xf2 : 0xf3); if ((low & 0x10000) != 0) front.Add(0xf0); if ((low & 0x200) != 0) front.Add(0x9b); if (w == 2 && (low & 0x21) == 0) front.Add(0x66);
        long part = count > 0 && !a.no ? a.fl >> 10 & 7 : 0; if (part == 0 && count > 1 && !b.no) part = b.fl >> 10 & 7;
        if (part != 0) front.Add(part < 5 ? 0x26 | (int)(m.u32(m.T(0x113f4) + (part + 0x44) * 100 + 0x2c) & 3) << 3 : part == 5 ? 0x64 : 0x65);
        width(); bool avx = (low & 0x4000000) != 0 || (high & 1) != 0; if (!avx) escape(); plain = body.Count; int form = 0, k = 0; bool now = (low & 0x20000) != 0;
        for (;; k++) {
            body.RemoveRange(plain, body.Count - plain); if (!now) { body.Add(u8(m.at(0x10010810 + 6 * op + k))); if ((high & 0x100) != 0) body.Add(second); } main = body.Count - 1;
            form = u8(m.at(0x1000ea48 + 6 * op + k)); if (form == 0 || k > 5) throw open($"no form for {op:x}"); if (write(form, k)) break;
        }
        if ((low & 1) == 0 && (form & 0x80) != 0 && w != 1) body[main] |= 1; if (now) body.Add(u8(m.at(0x10010810 + 6 * op + k))); if (last) body.Add(low4(b.next) & 0xff);
        if (avx) { bool two = (low & 0x60000000) == 0 && (high & 1) == 0 && (rex & 0xb) == 0 && !wbit(); front.AddRange(prefix(two)); rex = 0; behind(); }
        code.AddRange(front); if (rex != 0) { if ((form & 0x1f) == 0x11) { code.Add(body[0]); body[0] = rex; } else code.Add(0x40 | rex); } code.AddRange(body);
    }
    bool last;

    /// <summary>the bit W where the opcode asks for it (102d7b98, 100c265e), and which operand of FMA4 and XOP may be the one in memory (102d7bdc): the order says it in W</summary>
    void sides() {
        wbyte = op switch { 0x2fd or 0x302 or 0x307 or 0x308 => x.size == 8, 0x2ff or 0x300 => c.size == 8, 0x415 or 0x416 => b.size == 8, 0x46b or 0x46c => true, _ => (high & 0x20) != 0 ? x.src.size == 8 : (high & 0x40) != 0 }; if ((high & 1) == 0 && op is not (0x46d or 0x46e)) return;
        if (op is 0x46d or 0x46e) { wbyte = x.src.size == 8; a = b; return; } if ((high & 8) == 0) return;
        if (count == 3) { wbyte = c.kind != 1; if (!wbyte) (b, c) = (c, b); } else { wbyte = d.kind != 1; if (wbyte) (c, d) = (d, c); } m.hit(wbyte ? "encode: the last factor is in memory" : "encode: the last factor is a register");
    }
    bool wbyte; long seen;                                                             // vmovq (0x33c) is vmovd or its store for the prefix (102d8740)
    /// <summary>encodeAVXPrefix 10250aa0: the prefix of an AVX, FMA4 (c4) or XOP (8f) instruction</summary>
    int[] prefix(bool two) {
        bool big(Tu t) => !t.no && (t.type == m.glob(0x103e8184) || t.type == m.glob(0x103e8188) || t.type == m.glob(0x103e818c)); bool vector(Tu t) => !t.no && t.kind == 1 && id(t) is >= 0x90 and <= 0x15f;
        var v = m.tu(0); if ((low & 0x8000000) != 0) v = op switch {
            >= 0x44c and <= 0x457 => x.src.next.kind == 1 ? x.src.next : x.src, 0x3b1 or >= 0x3b3 and <= 0x3b7 or 0x3b9 or 0x3ba => constant(x.src.next) ? x.dst : x.src,
            0x3b2 or 0x3b8 or >= 0x479 and <= 0x47b or >= 0x47d and <= 0x485 => x.dst, >= 0x4d8 and <= 0x4df => x.src.next.next, 0x476 or 0x4e0 or >= 0x4e5 and <= 0x4e7 => x.src.next, 0x4e1 => x.dst.next, _ => (high & 0x80) != 0 ? x.src.next : x.src };
        if (op is >= 0x414 and <= 0x417 or 0x41a or 0x41b) v = x.dst.cls == 5 && vector(x.src) ? x.src : x.dst;
        else if ((op is 0x33e or 0x342) && vector(x.dst) && vector(x.src)) v = x.dst.cls == 5 ? x.src : x.dst;
        bool L = op != 0x3eb && (op is 0x4db or 0x4de ? big(x.src.next.index) : big(x) || big(x.dst) || big(x.src));
        long pp = seen != 0 ? m.u32(m.at(0x10009fd8 + 8 * seen)) : low; int tail = (v.no ? 15 : ~(int)number(v) & 15) << 3 | (L ? 4 : 0) | ((pp & 0x100000) != 0 ? 1 : (pp & 0x8000) != 0 ? 2 : (pp & 0x200000) != 0 ? 3 : 0), R = (rex & 4) != 0 ? 0 : 0x80; if (two) return [0xc5, R | tail];
        int map = (low & 0x20000000) != 0 ? 2 : (low & 0x40000000) != 0 ? 3 : (low & 0x10) != 0 ? 1 : (high & 2) != 0 ? 8 : (high & 4) != 0 ? 9 : 10;
        return [(high & 1) != 0 && op is not (>= 0x41c and <= 0x431) ? 0x8f : 0xc4, R | ((rex & 2) != 0 ? 0 : 0x40) | ((rex & 1) != 0 ? 0 : 0x20) | map, ((wbit() ? wbyte : (rex & 8) != 0) ? 0x80 : 0) | tail];
    }

    /// <summary>AVX with three operands: the first source travels in the prefix</summary>
    void three(Tu e) {
        var nil = m.tu(0);
        switch (op) {
            case 0x3b2 or 0x3b8: a = b; break;
            case 0x3b1 or >= 0x3b3 and <= 0x3b7 or 0x3b9 or 0x3ba: if (constant(c)) a = b; break; // a shift by a constant: the prefix has the target
            case 0x476 or >= 0x4d8 and <= 0x4e1 or >= 0x4e5 and <= 0x4e7: count--; c = nil; break;
            case >= 0x479 and <= 0x47b or >= 0x47d and <= 0x485: count--; a = b; return;
        }
        if (count > 2) { count--; b = c; c = d; d = e; }
    }

    /// <summary>The bit for 8 bytes and the empty prefix (100c1611..100c1192)</summary>
    void width() {
        if (x.cls == 5 || x.cls is 0xc or 0xd or 0xe && x.size < 0x11) { if (op == 0x256 || op is 0x66 or 0x67 && b.size == 8 || op is 0x13e or 0x328 && w == 8 && b.size == 8) rex = 0x48; return; }
        bool start() { for (var t = x.prev; !t.no && t.kind != 0x17; t = t.prev) if (t.instr) return false; return true; }
        if (w == 8) switch (op) {
            case 0x74 or 0xe7 or 0xe9 or 0x11a or 0x160 or 0x1d4 or >= 0x226 and <= 0x229 or >= 0x22d and <= 0x230 or 0x28e or >= 0x2c5 and <= 0x2c7 or 0x4e8: return;
            case 0xe8 or 0xea or >= 0x2c8 and <= 0x2ca: rex = 8; return;
            case 0x158: if (!x87(a) && !x87(b)) rex = 0x48; return;
            case 0x1fd: if (a.kind == 1 && start()) rex = 0x40; return;
            default: rex = 0x48; return;
        }
        if (op == 0x1fe) { if (start()) rex = 0x40; } else if (op is >= 0x2c8 and <= 0x2ca or 0xea or 0xe8) rex = 8; else if (op == 0x104) rex = 0x48;
    }

    /// <summary>The bytes in front of the opcode</summary>
    void escape() {
        if ((low & 0x400000) != 0 && !mmx(a) && !mmx(b)) front.Add(0x66);
        if ((low & 0x10) != 0) body.Add(0xf);
        else if ((low & 0x8000) != 0) { if (op is 0x46f or 0x470 or 0x472 or 0x473) body.Add(0xf3); else front.Add(0xf3); body.Add(0xf); }
        else if ((low & 0x20000) != 0) body.AddRange([0xf, 0xf]);
        else if ((low & 0x100000) != 0) { front.Add(0x66); body.Add(0xf); }
        else if ((low & 0x200000) != 0) { front.Add(0xf2); body.Add(0xf); }
        else if ((low & 0x2000000) != 0) body.AddRange([0xf, 1]);
        else if ((low & 0x80000) != 0) {
            last = op is 0x23d or 0x241 or 0x242 or >= 0x245 and <= 0x248 or 0x24a or 0x24d or >= 0x26e and <= 0x275 or 0x2d4 or 0x2d5;
            body.AddRange([0xf, last || op is >= 0x250 and <= 0x252 or >= 0x254 and <= 0x256 ? 0x3a : 0x38]);
        }
    }

    bool write(int form, int k) {
        int alternative() => u8(m.at(0x10010810 + 6 * op + k + 1)); bool done(int bits = 0) { body[main] |= bits; return true; }
        void shorter(long n) => body[main] |= n >= 0 ? (int)n : 0; bool general() {
            if (count == 1) ea(a, digit); else if (reg(a)) { ea(b, number(a)); if ((form & 0x40) != 0) body[main] |= 2; } else ea(a, number(b)); return true; }
        bool three() { ea(a, number(b)); immed(x.src.next, 1, 0); return true; } bool third() { ea(b, number(a)); immed(x.src.next.next, 1, 0); return true; }
        switch (form & 0x1f) {
            case 1: return general();
            case 2: if (!constant(b)) return false; ea(a, digit); if (w > 4 && (op != 0x13b || !reg(a))) w = 4; shorter(immed(b, w, form & 0x20)); return true;
            case 3: { bool load = accumulator(a) && b.op == 0x504; var t = load ? b : a; if (!load && !(accumulator(b) && a.op == 0x504) || t.@base.no) return false; immed(t.@base, 8, 0); return done(load ? 0 : 2); }
            case 4: if (!constant(a)) return false; shorter(immed(a, w, 1)); return true;
            case 5: { if (!reg(a) || !constant(b)) return false; if (w == 8 && op == 0x13b && b.kind == 7 && b.val is < 0 and >= int.MinValue) return false; plus(a); if (w > 1) body[main] |= 8; immed(b, w, 0); return true; }
            case 6: { if (!reg(a) || w == 1) return false; long n = number(a); if (n > 7) rex |= 1; return done((int)(n & 7)); }
            case 7: if (second != 0) body.Add(second); return true;
            case 8: if (w != 1 || a.kind != 4 && a.op is not (0x508 or 0x502)) return false; body.Add(-1); return true;
            case 9: if (w >= 5 || a.kind != 4 && a.op is not (0x508 or 0x502)) return false; unknown(4); return true;
            case 0xa: if (w == 6) throw never("a far jump"); return false;
            case 0xb: if (reg(a) && id(a) is >= 0x45 and <= 0x4a) { ea(b, number(a) & 7); return done(2); } if (reg(b) && id(b) is >= 0x45 and <= 0x4a) { ea(a, number(b)); return true; } return false;
            case 0xc: if (reg(a) && id(a) is >= 0x45 and <= 0x4a) throw never("a segment register on the stack"); return false;
            case 0xd: return special(k);
            case >= 0xe and <= 0x10 or 0x15: throw never("x87");
            case 0x11: body.Add(second); main++; return true;
            case 0x12: ea(a, digit); if (reg(b)) return done(alternative()); if (low4(b) == 1) return done(0x10); body.Add(low4(b) & 0xff); return true;
            case 0x13: ea(a, digit); return true;
            case 0x14: { if (!accumulator(a) || !constant(b)) return false; if ((form & 0x20) != 0 && b.op == 0x4f7 && small(low4(b)) && (w > 3 || w == 2 && (m.u32(m.T(0x850) + 0x398) & 0x40) == 0)) return false; immed(b, w, 0); return true; }
            case 0x16: if (b.kind != 7) { body[main] = alternative(); return general(); } ea(a, digit); body.Add(low4(b) & 0xff); return true;
            case 0x17: ea(b, number(a)); body.Add(second); return true;
            case 0x18: ea(a, number(b)); return true;
            case 0x19: return three();
            case 0x1a: return third();
            case 0x1b: body[main] |= (int)(op + 0x8a) & 0xff; return general();
            case 0x1c: return count1();
            case 0x1d: return store();
            case 0x1e: return exchange();
            case 0x1f: last = true; return general();
        }
        throw open($"form {form:x}");
        bool count1() { ea(a, number(b)); if (reg(b.next)) return done(1); body.Add(low4(b.next) & 0xff); return true; }
        bool store() { ea(a, number(b)); return done(w != 1 ? 1 : 0); }
        bool exchange() {
            if (w == 1) return false; if (accumulator(a) && reg(b)) return low3(b, 4); if (accumulator(b) && reg(a)) return low3(a, 1); return false;
            bool low3(Tu t, int bit) { long n = number(t); if (n > 0xf) { n -= 0xf; rex |= 0x40; } else if (n > 7) rex |= bit; return done((int)(n & 7)); }
        }
        // forms that belong to single opcodes (100c1a5e and behind)
        bool special(int k) {
            if (op == 0x100) { body[main] |= (int)(u8(x.p + 0xf) & 0x1f); body.Add(-1); return true; }
            if (op == 0x212) return leave(); if (op == 0x121) return store();
            if (op < 0x122) {
                switch (op is >= 0x12 and <= 0xff ? u8(m.at(0x100c2b02 + op)) : 0x10) {
                    case 0: if (b.kind == 7) { ea(a, digit); body.Add(low4(b) & 0xff); return true; } body[main] = alternative(); ea(a, number(b)); return true;
                    case 1: return store(); case 2: return general(); case 5: return leave(); case 0xc: ea(b, number(a)); body[main] |= (int)immed(b.next, w, 1); return true;
                    case 3: body.Clear(); if (a.kind == 4) unknown(4); else value(low4(a), w == 8 ? 4 : w); return true; case 4: value(low4(a), 2); body.Add(low4(b) & 0xff); return true;
                    case 0xb: if (b.kind != 7) return false; body.Clear(); body.Add(u8(m.at(0x10010810 + 6 * op + k))); main = 0; ea(a, number(a)); body[0] |= (int)immed(b, w, 1); return true;
                    case 0xe: if (low4(a) != 3) { body[main] |= 1; body.Add(low4(a) & 0xff); } return true;
                    case 0xf: body[main] = 0xf; body.Add((int)(u8(x.p + 0xf) & 0x1f) | alternative()); if (a.kind == 4) unknown((int)w); else immed(a, w, 0); return true;
                    case 0xd: return port(b); case 0x10: return false; default: throw never($"x87, opcode {op:x}");
                }
            }
            if (op >= 0x22e) {
                if (op is >= 0x378 or >= 0x375 and < 0x378) { if (op is >= 0x375 and < 0x378 or 0x379 or 0x475) return three(); if (op > 0x4eb) switch (op) { case 0x4ed or 0x4ee: return store(); case 0x4ef: ea(a, number(b)); return true; case 0x4f0: value(0, 4); return true; case 0x4f2: body.Add(low4(a) & 0xff); return true; case 0x4f3 or 0x4f4: return true; default: throw open($"opcode {op:x}"); } if (op > 0x4e9) return store(); if (op is 0x46d or 0x46e) { ea(a, digit); immed(b, 4, 0); return true; } if (op < 0x46f) return third(); ea(a, number(b)); return true; }
                switch (u8(m.at(0x100c2511 + op))) {
                    case 0: ea(a, number(b)); return true; case 1: return three(); case 2: return third(); case 3: body[main] |= (int)(op + 0x8a) & 0xff; return general(); case 4: return count1(); case 5: return store();
                    case 6: return exchange(); case 7: last = true; return general(); case 8: ea(a, 0); immed(b, 1, 0); immed(c, 1, 0); return true; case 9: ea(b, number(a)); immed(c, 1, 0); immed(d, 1, 0); return true;
                    case 0xa: if (a.kind != 1) body[main] += 2; return general(); case 0xb: if (!xmm(a)) body[main]++; return general(); case 0xc: return whole(); case 0xd: if (!xmm(a)) body[main] |= 0x10; return general();
                    case 0xe: if (!wide(a)) body[main] |= 1; return general();
                    case 0xf: if (a.kind == 1 && (!xmm(a) || b.kind == 1 && !xmm(b))) { body[main] = 0x6e; seen = 0x328; return whole(); } if (a.kind != 1) { body[main] = 0xd6; seen = 0x33d; } return general();
                }
                return general();
            }
            if (op == 0x22d) { ea(a, number(b)); return true; }
            switch (u8(m.at(0x100c287e + op))) {
                case 0: return store(); case 1: if (!wide(a)) body[main] |= 1; return general(); case 2: return turned(); case 3: if (!wide(a)) body[main] |= 0x10; return general();
                case 4:
                    if (wide(a)) { if (b.kind == 1 && b.size == 8 && id(b) is < 0xf0 or > 0x11f) { rex = 0x48; body[main] = 0x6e; } else { front[^1] = 0xf3; body[main] = 0x7e; } return general(); }
                    if (!wide(b)) return turned(); if (a.kind == 1 && a.size == 8) { (a, b) = (b, a); rex = 0x48; body[main] = 0x7e; } else body[main] = 0xd6; return general();
                case 6: { body.RemoveAt(body.Count - 1); long n = w == 0 ? u8(x.p + 0x24) : w; for (; n > 0; n -= 0xf) for (int i = 0; i < Math.Min(n, 0xf); i++) body.Add(n >= 0xf ? BIG[i] : u8(m.glob(0x10002760 + n * 4) + i)); main = Math.Max(0, body.Count - 1); plain = -1; return true; }
                case 5: return control(); case 0xb: body[main] |= 8; return leave(); case 7: return port(a);
                case 8: ea(b, number(a)); immed(x.src.next, 1, 0); return true; case 9: return third(); case 0xa: body.Clear(); body.AddRange([0xf3, 0xc3]); main = 0; return true;
            }
            return general();
        }
        // in and out: the number of the port or dx
        bool port(Tu t) { if (t.op == 0x4f7) { body[main] = alternative(); body.Add(low4(t) & 0xff); } if ((low & 1) == 0 && w != 1) body[main] |= 1; return true; }
        // cr, dr and tr from and to a register of 8 bytes
        bool control() {
            Tu from = b, to = a; if (reg(a) && id(a) is >= 0x53 and <= 0x67) { body[main] |= 2; (from, to) = (a, b); } long n = id(from); if (n == 0x57) rex |= 4; if (full(to) >= 9) rex |= 1; if (n is >= 0x58 and <= 0x5f) body[main] |= 1; else if (n is >= 0x60 and <= 0x67) body[main] |= 4;
            body.Add((int)(0xc0 | (m.u32(from.phys.p + 0x2c) & 7) << 3 | m.u32(to.phys.p + 0x2c) & 7)); return true;
        }
        bool leave() { bool lone = x.prev is { no: false } e && e.op == 0x597 && e.prev is { no: false } s && s.op == 0x595 && s.prev is { no: false } t && t.kind == 0x17; if (!lone && low4(a) == 0) return done(1); value(low4(a), 2); return true; }
        bool turned() { if (b.kind == 1 && id(b) is >= 0x68 and <= 0x6f || wide(b)) { if (a.kind == 1) (a, b) = (b, a); body[main] |= 0x10; } return general(); }
        bool whole() { if (whole8(a) || whole8(b)) rex = 0x48; if (wide(b)) { if (a.kind == 1) (a, b) = (b, a); body[main] |= 0x10; } return general(); }
    }
    static readonly int[] BIG = [0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0x66, 0xf, 0x1f, 0x84, 0, 0, 0, 0, 0];

    /// <summary>A register inside the opcode</summary>
    void plus(Tu t) { long n = number(t); if (n > 0xf) { n -= 0xf; rex |= 0x40; } else if (n > 7) rex |= 1; body[main] |= (int)(n & 7); }
    void unknown(int n) { for (int i = 0; i < n; i++) body.Add(-1); }
    void value(long v, long n) { for (int i = 0; i < n; i++) body.Add((int)(v >> 8 * i & 0xff)); }

    /// <summary>immed 100c36d0: a constant behind the instruction; 2 when it could be cut to one byte</summary>
    long immed(Tu t, long n, long cut) {
        if (t.op == 0x4f7) {
            long v = n < 5 ? low4(t) : t.val; if (cut != 0 && n >= 2 && small(low4(t))) { body.Add(low4(t) & 0xff); return 2; }
            value(v, n == 8 && !(op == 0x13b && body[main - 0] is int o && (o & 0xf0) is 0xb0 or 0xa0) ? 4 : n); return 0;
        }
        if (t.op is 0x4fc or 0x500) { place(t, out long at); value(at, n == 8 ? 4 : n); return 0; }
        unknown((int)(n == 8 && !(op == 0x13b && (body[main] & 0xf0) is 0xb0 or 0xa0) ? 4 : n)); return 0;
    }

    /// <summary>get_local_base_reg: the register and the distance a place on the stack is reached with</summary>
    Sy place(Tu t, out long at) {
        var v = t.op == 0x4fc ? t.sym : t.msym; at = (t.op == 0x4fc ? 0 : t.disp) + v.off; long f = m.T(0xdccc), fe = m.u32(v.@base.p + 4), regs = m.T(0x113f4);
        var r = m.sy(m.u32(f + (v.cls == 5 || fe != 0 && (u8(fe + 0x42) & 0x80) != 0 ? 0x78 : 0x74)));
        if (m.u32(f + 0x58) is not 0 and var n) { long e = at - m.i32(f + 0x50); if (!small(at) || small(e)) { at = e; r = m.sy(regs + n * 100); } }
        else if ((m.u32(f + 0xe4) & 0x80000) == 0 && (m.u32(f + 0xe8) & 0x4000000) != 0 && (u8(f + 0x5c) & 1) == 0 && r.p != regs + 600) { long e = at - m.i32(f + 0xc0); if (!small(at) && small(e)) { at = e; r = m.sy(regs + 600); } }
        return r;
    }

    /// <summary>makeEA 100c2d20: register or memory, with the number that stands beside it</summary>
    void ea(Tu t, long n) {
        int more = n > 7 ? n >= 0x10 ? 0x40 : 4 : 0; if (n > 0xf) n -= 0xf; int mid = (int)(n & 7) << 3; long num(Sy s) => m.u32(s.p + 0x2c);
        void memory(Sy r, long size, Sy? index = null) {
            int mod = size == 0 ? 0 : size == 1 ? 0x40 : 0x80; long k = num(r);
            if (index is { } i) { body.Add(mod | mid | 4); body.Add((int)((t.scale << 3 | num(i) & 7) << 3 | k & 7)); if (num(i) > 7) more |= 2; }
            else if ((k & 7) == 4) { body.Add(mod | mid | 4); body.Add((int)((k & 7) << 3 | k & 7)); } else body.Add(mod | mid | (int)(k & 7));
            if (k > 7) more |= 1;
        }
        Sy reached(Tu r) => r.cls is 0xc or 0xd or 0xe && r.size <= 16 ? r.phys : r.phys.@base; /* a gather's index: 16 bytes stand for themselves */ bool special(long number) => number is 6 or 0xe;
        long size; long at = 0; Sy? root = null; bool local = t.op is 0x4fc or 0x500; if (local) { root = place(t, out at); size = at != 0 || special(root.id) ? small(at) ? 1 : 4 : 0; }
        else if (t.op is 0x4fe or 0x4ff) {
            if (t.op == 0x4ff && reached(t.index).id == 5) (t.@base, t.index) = (t.index, t.@base);
            root = t.@base.phys.@base; at = t.disp; size = t.msym.no ? at != 0 || special(root.id) ? small(at) ? 1 : 4 : 0 : 4; if (!t.msym.no && m.u32(t.msym.@base.p + 4) is not 0 and var fe && (m.u32(fe + 0x20) & 0x1000) != 0 && m.u32(fe + 0xc) == m.glob(0x103e733c)) size = 1;
        } else size = 4;
        switch (t.op) {
            case 0x4fb: { long k = number(t); if (k > 7) { if (k >= 0x10) { k -= 0xf; more |= 0x40; } else more |= 1; } body.Add((int)(k & 7) | mid | 0xc0); rex |= more; return; }
            case 0x4fc: memory(root!, size); break; case 0x4fe: memory(root!, size); break; case 0x4ff or 0x500: memory(root!, size, reached(t.index)); break;
            case 0x4fd or 0x502 or 0x505 or 0x506: body.Add(mid | 5); break; case 0x504: body.Add(mid | 4); body.Add(0x25); break;
            case 0x501: { long k = num(reached(t.index)); body.Add(mid | 4); body.Add((int)((t.scale << 3 | k & 7) << 3 | 5)); if (k > 7) more |= 2; break; }
            default: throw open($"operand {t.op:x}");
        }
        rex |= more; if (local || t.op is 0x4fe or 0x4ff && t.msym.no) value(at, size); else unknown((int)size);
    }

    /// <summary>RequiresWbit 10250920</summary>
    bool wbit() => op is 0x307 or 0x308 or 0x2fd or 0x2ff or 0x300 or 0x302 or 0x415 or 0x416 or >= 0x46b and <= 0x46e || ((high & 0x20) != 0 ? x.src.size == 8 : (high & 0x48) != 0);
    /// <summary>What stands behind an AVX instruction</summary>
    void behind() {
        switch (op) {
            case 0x2e1 or 0x371 or 0x373 or 0x3ab: if (c.op == 0x4f7) body.Add(low4(c) & 0xff); break;
            case 0x2e6 or 0x2e7 or >= 0x2ed and <= 0x2f0 or >= 0x30d and <= 0x310 or 0x315 or 0x316 or 0x346 or 0x35c or 0x362 or 0x363 or 0x368 or 0x369 or >= 0x36e and <= 0x370 or 0x378 or 0x3ac or 0x3ad or >= 0x3cf and <= 0x3d2 or >= 0x432 and <= 0x439 or >= 0x448 and <= 0x44b or >= 0x4c2 and <= 0x4c4 or 0x4cb or 0x4cc or 0x4ce or 0x4e4:
                body.Add(low4(c) & 0xff); break;
            case 0x2e8 or 0x2e9 or 0x361 or >= 0x41e and <= 0x431 or >= 0x43a and <= 0x447: body.Add((int)number(c) << 4 & 0xff); break;
            case 0x41c or 0x41d: body.Add(((int)number(c) << 4 | low4(d)) & 0xff); break; case 0x47c: value(low4(c), 4); break;
        }
    }
}

/// <summary>100494b0: how many bytes an instruction has</summary>
public static class csize { public static long run(Mem m) => Encode.size(m, m.tu(m.arg[1])); }

/// <summary>100c0f50: the bytes themselves; places and labels are filled in by others and not compared</summary>
public static class decode {
    public static IEnumerable<string> check(Mem a, Mem b) {
        var x = a.tu(a.arg[1]); if (kept is not { } c) yield break; long at = a.arg[2]; var real = Enumerable.Range(0, (int)Math.Clamp(b.answer, 0, 64)).Select(i => (int)b.u8(at + i)).ToList();
        if (real.Count != c.Count || real.Zip(c).Any(p => p.Second >= 0 && p.First != p.Second)) yield return $"{x.op:x}: model {string.Join(" ", c.Select(i => i < 0 ? "??" : i.ToString("x2")))} | real {string.Join(" ", real.Select(i => i.ToString("x2")))}";
    }
    [ThreadStatic] static List<int>? kept;
    public static void run(Mem m) { kept = null; kept = new Encode(m, m.tu(m.arg[1])).code; }
}
