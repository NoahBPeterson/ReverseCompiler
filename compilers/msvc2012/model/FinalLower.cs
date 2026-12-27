using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>LoFinalLower 100b00b0: one walk behind the register allocator. Every instruction is looked at once; addresses, additions, masks and constants get their final form</summary>
public class LoFinalLower(Mem m) {
    const long MOV = 0x13b, ADD = 3, SUB = 0x29e, LOCK = 0x11f, AND = 0xa, OR = 0x16d, XOR = 0x2b5, TEST = 0x2a4, CMP = 0x32, LEA = 0x114, INC = 0xf7, DEC = 0x75, SHL = 0x288, FLAGS = 0x161;
    readonly Peeps peeps = new(m); readonly Lowering low = new(m); readonly bool optimize = m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0, speed = m.T(0xdd08) != 0; readonly long I4 = m.glob(0x103fa654);
    /// <summary>the flags that the walk stands behind while somebody still reads them</summary>
    Sy? live;
    Sy register(long n) => m.sy(m.T(0x113f4) + 100 * n); Tu fixedreg(Sy r, long type) { var o = m.reg(type, r); o.phys = r; return o; }
    static bool reg(Tu o) => o is { no: false, kind: 1 }; static bool number(Tu o) => o is { no: false, kind: 7 }; static bool same(Tu a, Tu b) => a.phys == b.phys;
    static bool equal(Sy a, Sy b) => a == b || a.@base == b.@base && a.size == b.size && a.off == b.off;
    Tu flags(IEnumerable<Tu> L) => L.FirstOrDefault(o => Free.touches([o], register(FLAGS)), m.tu(0));
    /// <summary>somebody reads what stands in this flags operand</summary>
    static bool used(Tu f) => f is { no: false, kind: 1 or 2 } && !f.sym.def.no;
    bool asked(Tu x) => used(flags(x.dsts())); static long scale(Tu o) => o.fl & 0xf; static bool isvolatile(Tu o) => o.kind is >= 1 and <= 6 && o.isvolatile;

    public static void run(Mem m) => new LoFinalLower(m).go();
    void go() {
        var end = m.last; Tu? label = null;
        for (Tu t = m.first.next, next; t != end; t = next) {
            next = t.next; if (!t.instr) continue; Load.line(m, t.line);
            if (used(flags(t.srcs()))) live = null; if (flags(t.dsts()) is var f && used(f)) live = f.sym;
            if (!t.src.no) { doubled(t, t.src); turned(t, t.src); if (!t.src.next.no) turned(t, t.src.next); if (!t.dst.no) turned(t, t.dst); }
            if (t.op == 0x54e) {
                if (optimize || (m.u32(m.func + 0xe4) & 0xa00000) != 0) { m.hit("final: a way out behind a call"); if (label is null) { var exit = m.last; while (exit.kind != 0x18) exit = exit.prev; label = m.label(exit.prev, new(m, 0)); } t.lead(label); } else t.remove();
                continue;
            }
            if (t.op == 0x577) continue;
            if (step(ref t, ref next)) nothing(t);
        }
        m.volatiles();
    }
    /// <summary>`[r*2+d]` is `[r+r+d]`</summary>
    void doubled(Tu t, Tu o) { if (o.kind is 5 or 6 && o.op == 0x501 && scale(o) == 1 && o.msym.no) { m.hit("final: r*2 as r+r"); t.replace(o, address(o, o.index, o.index)); } }
    /// <summary>`[rbp+r]` is `[r+rbp]`: rbp as base needs a distance</summary>
    void turned(Tu t, Tu o) {
        if (o.kind is not (5 or 6) || o.op != 0x4ff || scale(o) != 0 || o.@base.phys != register(6)) return; m.hit("final: rbp as index");
        var n = address(o, o.index, o.@base); if (t.srcs().Any(x => x == o)) t.replace(o, n); else t.replaceDst(o, n);
    }
    Tu address(Tu o, Tu a, Tu b) { var n = m.ea(o.kind, 0x4ff, o.type, null, a, b, o.disp, 1); m.w32(n.p + 0x2c, m.u32(o.p + 0x2c)); if (o.kind == 6) { m.w32(n.p + 0x28, m.u32(o.p + 0x28)); m.w8(n.p + 0x3c, m.u8(o.p + 0x3c)); } n.fl = n.fl & ~0x100L | o.fl & 0x100; return n; }

    /// <summary>false: nothing more to do for this instruction</summary>
    bool step(ref Tu t, ref Tu next) {
        switch (t.op) {
            case MOV: {
                var s = t.src; if (s.kind is 3 or 4 && !(s.kind == 3 && m.u32(s.sym.p + 4) is var fe && fe != 0 && m.u8(fe + 0x34) == 1 && (m.u32(fe + 0x20) & 0x1000) != 0)) { m.hit("final: lea of an address"); t.op = LEA; return false; }
                if (!reg(t.dst)) return true; if (live is null && s.kind == 7 && s.val == 0) { m.hit("final: xor for 0"); clear(t, true); return true; }
                if (reg(s) && same(t.dst, s)) t = away(t); return true;
            }
            case CMP: {
                peeps.live = live; peeps.compare(t, true); next = peeps.follow; live = peeps.live; if (peeps.gone) { m.hit("final: a comparison is not needed"); return false; }
                if (t.op == CMP && reg(t.src) && number(t.src.next) && t.src.next.val == 0) { m.hit("final: test for cmp with 0"); t.op = TEST; t.replace(t.src.next, t.src); } return true;
            }
            case 0x10a: { var rest = t.src; t.op = 0x21b; three(t); t.src.next.next = rest; if (rest.no) t.appendDst(fixedreg(register(FLAGS), m.glob(0x103fa63c))); return true; }
            case 0x10b: { var rest = t.src.next; t.op = 2; three(t); t.src.next.next = rest; return true; }
            case 0x10c: t.remove(); return false;
            case 0x10f: { m.hit("final: all ones"); var rest = t.src; three(t); t.src.next.next = rest; t.op = wide(t) ? 0x364 : 0x1ac; return true; }
            case 0x110: clear(t, false); return true;
            case 0x111: three(t); t.op = wide(t) ? 0x3e9 : 0x1ff; return true;
            case 0x112: three(t); t.op = wide(t) ? 0x3e8 : 0x2b6; return true;
            case 0x113: three(t); t.op = wide(t) ? 0x3e9 : 0x2b7; return true;
            case LEA: return lea(t, ref next);
            case ADD or LOCK or SUB: return sum(t, ref next);
            case AND or OR or TEST: return mask(t, next);
            case 0x159 or 0x13c or 0x13d or 0x142 or 0x143 or 0x154 or 0x15e or 0x15f or 0x326 or 0x327 or 0x32a or 0x32b or 0x344 or 0x345:
                if (t.op == 0x159 && reg(t.dst) && reg(t.src) && !vector(t.dst.type) && !vector(t.src.type)) { m.hit("final: movaps for movss"); t.op = 0x13d; long T = m.glob(0x103fa658); foreach (var o in new[] { t.src, t.dst }) { o.type = T; o.phys = Pick.whole(o.phys); o.sym = o.phys; } }
                if (reg(t.dst) && reg(t.src) && equal(t.dst.phys, t.src.phys)) t = away(t); return true;
            case 0x33e or 0x342: if (xmm(t.dst) && xmm(t.src) && equal(t.dst.phys, t.src.phys)) t = away(t); return true;
            case 0x33f or 0x343: if (equal(t.dst.phys, t.src.phys) && equal(t.src.phys, t.src.next.phys)) t = away(t); return true;
            case 0x215 or 0x216: if (m.u16(m.T(0x850) + 0x35c) == 2 && m.u8(m.T(0x850) + 0x364) != 0 && live is null && reg(t.src) && t.src.size >= 2 && number(t.src.next)) { m.hit("final: shld for rol"); t.op = t.op == 0x215 ? 0x289 : 0x28b; var c = m.copy(t.src); c.next = t.src; t.src = c; } return true;
            case SHL: if (optimize && reg(t.src) && number(t.src.next) && t.src.next.val == 1) { m.hit("final: add for shl"); t.op = ADD; t.replace(t.src.next, t.src); } return true;
        }
        return true;
    }
    bool vector(long type) => LoFinalRunAtEnd.vector(m, type); static bool xmm(Tu o) => reg(o) && o.phys.id is >= 0x90 and <= 0x15f;
    bool wide(Tu t) => new[] { 0x103e8184L, 0x103e8188, 0x103e818c }.Any(g => ((m.glob(g) ^ t.type) & 0x1ffff) == 0);
    Tu away(Tu t) { m.hit("final: a move to itself"); var p = t.prev; t.remove(); return p; }
    void three(Tu t) { var a = m.copy(t.dst); a.next = m.copy(t.dst); t.src = a; }
    /// <summary>LoFinalXorRegReg 10141f30: a temporary of 1 or 2 bytes is cleared with 4</summary>
    void clear(Tu t, bool set) {
        t.op = XOR; var d = t.dst;
        if (reg(d) && d.sym.cls == 3 && d.phys is { no: false, cls: 1, off: 0 } && d.size == d.sym.@base.size && d.size < 4) { m.hit("final: xor of 4 bytes for a small temporary"); long T = d.type & 0x1f000 | 4; t.type = T; m.retype(d, 0, T); }
        if (!t.src.no) t.replace(t.src, d); else t.append(d); var a = m.use(d); a.next = t.src; t.src = a; if (set) low.flags(t);
    }
    /// <summary>add, sub</summary>
    bool sum(Tu t, ref Tu next) {
        if (live is not null) { if (!number(t.src.next) || !harmless(t)) return true; }
        else {
            if (!next.no && next.op == (t.op == ADD ? SUB : ADD) && Again.leaf(t.dst, next.dst) && !isvolatile(t.dst) && !isvolatile(next.dst) && Again.leaf(t.src.next, next.src.next) && !isvolatile(t.src.next) && !isvolatile(next.src.next) && !asked(next)) {
                m.hit("final: an addition and its opposite"); var p = t.prev; t.remove(); next.remove(); next = p.next; return false;
            }
            if (!number(t.src.next)) return true;
        }
        long v = t.src.next.val; if (v is not (1 or -1)) return true; m.hit(live is null ? "final: inc, dec" : "final: inc, dec although the flags are read"); t.drop(t.src.next);
        t.op = t.op == LOCK ? v == 1 ? 0x123 : 0x124 : t.op == ADD == (v == 1) ? INC : DEC; return true;
    }
    /// <summary>LoFinalAddSubToIncDecWithLiveCCIsOk 101a4dd0: the reader does not ask for the carry</summary>
    bool harmless(Tu t) {
        var f = flags(t.dsts()); if (f.no || f.kind is not (1 or 2) || f.sym.def.no || f.sym.@base != live!.@base) return false; var s = f.sym;
        for (var x = t.next; !x.no; x = x.next) if (x.instr && x.srcs().FirstOrDefault(o => o.kind is 1 or 2 && (o.sym == s || o.sym.@base == s.@base && o.sym.off < s.off + s.size && s.off < o.sym.off + o.sym.size)) is { } r) {
            if (x.op != 0xff) return false; if ((x.cc & 0x1f) is 1 or 2) return true; var all = register(0x162); return all.off <= r.sym.off && all.off + all.size >= r.sym.off + r.sym.size;
        }
        return false;
    }
    /// <summary>and, or, test</summary>
    bool mask(Tu t, Tu next) {
        if (t.op == AND && optimize && reg(t.src) && number(t.src.next)) {
            if (extend(t)) return true; long v = t.src.next.val;
            if (t.size == 8 && m.num(I4, v).val == v) { m.hit("final: and of 4 bytes"); long T = t.type & 0x1f000 | 4; m.retype(t.dst, 0, T); m.retype(t.src, 0, T); m.retype(t.src.next, 0, T); t.type = T; return true; }
        }
        if (t.op is AND or OR && optimize) {
            if (next.op == t.op && number(t.src.next) && number(next.src.next) && Again.leaf(t.src, next.src)) { m.hit("final: two masks as one"); long a = next.src.next.val, b = t.src.next.val; next.src.next.val = m.num(next.type, t.op == OR ? a | b : a & b).val; t.remove(); return false; }
            if (t.op == AND && reg(t.src) && number(t.src.next) && t.src.next.val == 0) { m.hit("final: xor for and with 0"); clear(t, false); return false; }
        }
        if (t.op == TEST) sign(t); return true;
    }
    /// <summary>a mask of 1, 2 or 4 bytes is an extension</summary>
    bool extend(Tu t) {
        var f = flags(t.dsts()); if (used(f)) return false; long v = t.src.next.val; var (g, op) = v switch { 0xff => (0x103fa64cL, 0x160L), 0xffff => (0x103fa650, 0x162), 0xffffffff => (0x103fa654, 0x161), _ => (0, 0) }; if (g == 0) return false;
        long T = m.glob(g); if (((t.type ^ T) & 0xfff) == 0) op = MOV; if (Write.partOf(t.src.phys, (T & 0xfff) << 3, 0) is not { } r) return false;
        m.hit($"final: extension {op:x} for a mask"); if (!f.no) t.dropDst(f); t.drop(t.src.next); t.src.phys = r; m.recast(t.src, T); t.op = op; return true;
    }
    /// <summary>TrySignBitTestPeep 101a3b10: a test of the highest bit alone</summary>
    void sign(Tu t) {
        if (!reg(t.src) || !number(t.src.next)) return; long T = 0x2000 | t.src.size; if (m.num(T, t.src.next.val).val != m.num(T, 0x80L << (int)(t.src.size * 8 - 8)).val) return;
        var x = t.next; for (; ; x = x.next) { if (x.no) return; if (x.kind is 0x11 or 0x1a) break; if (x.instr && (!flags(x.dsts()).no || !flags(x.srcs()).no)) return; }
        if (x.kind != 0x11 || x.op != 0xff || (x.cc & 0x1f) is not (1 or 2)) return; m.hit("final: test of the sign"); t.replace(t.src.next, t.src); Peeps.change(x, (x.cc & 0x1f) == 1 ? 12 : 11);
    }
    /// <summary>addresses that need no `lea`</summary>
    bool lea(Tu t, ref Tu next) {
        Tu s = t.src, d = t.dst; if (s.kind != 5 || !s.msym.no) return true;
        if (s.disp == 0 && scale(s) == 0 && s.@base.no != s.index.no) {                                                    // LoFinalLEAtoMOV 101a3a80
            var r = s.@base.no ? s.index : s.@base; if (same(r, d)) { m.hit("final: lea of the register itself"); t.remove(); return false; } m.hit("final: mov for lea"); t.op = MOV; t.replace(s, r); return false;
        }
        if (live is not null) return true;
        if (s.op == 0x4fe && same(s.@base, d)) {
            long n = s.disp; m.hit("final: add for lea"); t.replace(s, d); if (n is 1 or -1) t.op = n == 1 ? INC : DEC; else { t.op = ADD; t.append(m.num(t.type, n)); } low.flags(t); return true;
        }
        if (optimize && s.op == 0x4ff && next.op == ADD && reg(next.src) && reg(next.src.next) && same(next.src.next, d) && same(s.@base, s.index) && scale(s) == 0 && !same(d, next.dst) && !asked(next)) {
            m.hit("final: lea of a sum with a double"); var a = m.ea(5, 0x4ff, s.type, null, next.src, s.index, s.disp, 2); a.fl = a.fl & ~0x100L | s.fl & 0x100; var made = m.ins(LEA, next.type, next.dst, t, a); next.remove(); next = made;
        }
        if (s.op == 0x4ff && s.disp == 0 && scale(s) == 0) {
            var other = same(s.@base, d) ? s.index : same(s.index, d) ? s.@base : m.tu(0);
            if (other.no) {
                if (next.no || next.op != SUB || !reg(next.src.next) || !Again.leaf(d, next.dst) || asked(next)) return true; var x = next.src.next; var left = same(s.@base, x) ? s.index : same(s.index, x) ? s.@base : m.tu(0); if (left.no) return true;
                m.hit("final: a sum less one of its parts"); t.op = MOV; t.replace(s, fixedreg(left.phys, m.glob(0x103fa638))); m.retype(t.src, 0, t.type); next.remove(); next = t; return true;
            }
            m.hit("final: add for lea of two registers"); var q = other.phys; t.replace(s, d); t.op = ADD; t.append(fixedreg(q, m.glob(0x103fa638))); m.retype(t.src.next, 0, t.type); next = t; low.flags(t); return true;
        }
        if (s.op == 0x501 && scale(s) > 1 && s.disp == 0 && !(optimize && speed)) {
            m.hit("final: shl for lea"); long n = scale(s); if (!same(s.index, d)) m.ins(MOV, t.type, d, t, s.index); t.replace(s, d); t.op = SHL; t.append(m.num(t.type, n)); low.flags(t);
        }
        return true;
    }
    /// <summary>LoFinalNoopInst: an instruction that changes nothing</summary>
    void nothing(Tu t) {
        if (t.op is not (ADD or SUB or AND or OR) || !number(t.src.next)) return; var c = t.src.next; if (c.val != m.num(c.type, t.op == AND ? -1 : 0).val || live is not null) return; m.hit("final: an operation that changes nothing"); t.remove();
    }
}
