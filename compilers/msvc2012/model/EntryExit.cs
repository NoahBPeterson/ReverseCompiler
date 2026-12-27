using System; using System.Collections.Generic; using System.Linq; namespace model;

/// <summary>MdmInsertEntryExit 100922a0: the instructions that make the frame and take it away again, and with them the final place of everything on the stack</summary>
public static class MdmInsertEntryExit {
    const long RAX = 1, RCX = 2, RSP = 5, RBP = 6, FLAGS = 0x161;
    static long U64(Mem m) => m.glob(0x103fa808);
    static Tu reg(Mem m, long r, long T = 0) => Phys.leaf(m, Saved.register(m, r), T == 0 ? U64(m) : T);
    static Tu flags(Mem m) => reg(m, FLAGS, m.glob(0x103fa810));
    static Tu num(Mem m, long type, long v) { var o = m.num(type, v); return o; }
    static Tu lea(Mem m, long b, long disp) => m.ea(5, 0x4fe, U64(m), null, reg(m, b), m.tu(0), disp, 1);
    /// <summary>MakeIndir 100643e0 without a known alignment: the one of the type</summary>
    internal static Tu place(Mem m, long T, long b, long disp, long set) { var o = m.ea(6, 0x4fe, T, null, reg(m, b), m.tu(0), disp, 1); m.w32(o.p + 0x28, set); m.w8(o.p + 0x3c, Mem.alignment(T)); return o; }
    static Tu put(Mem m, Tu at, long op, long type, Tu dst, params Tu[] src) { var x = m.ins(op, type, dst, m.tu(0), src); x.after(at); return x; }
    /// <summary>MdmPatchSetJmps 10253690: setjmp wants the stack pointer of the function, not the register that stands `off` above it: `lea rdx, [rdx - off]` in front of the call</summary>
    static void setjmps(Mem m, long off) {
        foreach (var x in m.list().Where(x => x.instr && x.op == 0x18 && (m.u8(x.p + 0x41) & 0x10) != 0).ToList()) {
            m.hit("entry: setjmp with a moving stack"); var o = x.srcs().First(o => o.kind == 1 && o.phys.p == Saved.register(m, 3).p); m.ins(0x114, o.type, m.copy(o), x, m.ea(5, 0x4fe, o.type, null, m.copy(o), m.tu(0), -off, 1));
        }
    }
    static Tu protect(Mem m, Tu x) { m.volatilize(x, true); return x; }
    /// <summary>LoMakePushReg 100c0610, LoMakePopReg; the ones of kept registers (0x81, 0x80) tell the unwind tables</summary>
    static Tu push(Mem m, long r, Tu at) { long T = m.glob(0x103fa7b8); return put(m, at, 0x81, T, reg(m, RSP, T), reg(m, r, T), reg(m, RSP, T)); }
    static Tu pop(Mem m, long r, Tu at) { long T = m.glob(0x103fa7b8); var x = put(m, at, 0x80, T, reg(m, r, T), reg(m, RSP, T)); x.appendDst(reg(m, RSP, T)); return x; }
    static bool moving(Mem m) => (m.u32(m.func + 0xe4) & 0x1000) != 0 || (m.u32(m.func + 0xe8) & 0x100) != 0;
    static bool aligned(Mem m) => (m.u8(m.func + 0x5c) & 1) != 0;
    static long id(Mem m, long at) => m.sy(m.u32(m.func + at)).id;
    static long count(Mem m) => m.T(0x11964);

    /// <summary>MdmSetFramePointerRegs: from which register locals (+0x74), parameters (+0x78) and the rest (+0x7c) are reached</summary>
    public static void bases(Mem m) {
        long F = m.func; void set(long l, long p, long o) { m.w32(F + 0x74, Saved.register(m, l).p); m.w32(F + 0x78, Saved.register(m, p).p); m.w32(F + 0x7c, Saved.register(m, o).p); }
        bool named = (m.u32(m.u32(F) + 0x20) & 0x400) != 0, al = aligned(m), mo = moving(m);
        if (named) set(RBP, RBP, RBP); else if (!mo) { if (al) set(RBP, RSP, RSP); else set(RSP, RSP, RSP); } else if (al) set(RBP, 0xe, 0xe); else set(RBP, RBP, RBP);
        if (m.glob(0x103e78f8) != 0) {
            m.hit("a chain of frames"); long e8 = m.u32(F + 0xe8) | 0x4000000; if (named) set(RBP, RBP, RBP); else if (!mo) { if (al) set(0xe, RSP, RSP); else set(RSP, RSP, RSP); } else { set(al ? 0xe : RBP, RBP, RBP); e8 = e8 & ~0x4000000L | 0x8000000; } m.w32(F + 0xe8, e8);
        }
        m.w32(F + 0x80, Saved.register(m, RBP).p); m.w32(F + 0x84, Saved.register(m, al ? 0xe : RBP).p);
    }
    /// <summary>SymMakeUserVar 100a8210 for a plain variable, Tuple::MakeUserVar</summary>
    internal static Tu variable(Mem m, long fe) {
        var L = new Lowering(m); var v = L.user(fe);
        if (v.no) {
            long kind = m.u16(fe + 0x3b) & 0x1f, size = m.u32(fe + 0x1c); long cls = m.u8(fe + 0x34) != 1 ? 0 : (m.u8(fe + 0x3f) >> 1 & 7) switch { 1 => 4, 2 or 6 => 7, 3 => 5, _ => 0 }; if (cls == 0 || kind is not (1 or 2 or 3 or 4)) throw new NotImplementedException("SymMakeUserVar of an unusual variable");
            v = m.fresh(cls); L.named(fe, v); v.@base = v; v.cls = cls; v.type = size & 0xfff | (kind > 2 ? m.T(0xdca0) >> 12 & 0x1f : kind) << 12; v.size = size; v.align = (m.u8(fe + 0x40) >> 4) + 1;
        }
        var o = m.make(2, m.u32(m.at(0x100025b8 + 4 * v.cls)), v.type); o.sym = v; m.w32(o.p + 0x28, Math.Max(1, MdmOptimizeProlog.number(m, fe))); return o;
    }

    /// <summary>SavePushCallees 100933b0: frame registers first, then kept registers in the order of their numbers, as far as no home place takes them</summary>
    static Tu pushes(Mem m, Tu at, long home) {
        long F = m.func, wrapped = m.u32(F + 0xac), e8 = m.u32(F + 0xe8); m.w32(F + 0x98, e8 >> 7 & 1); foreach (long r in low(m)) if ((wrapped & Saved.bit(m, r)) != 0) home--;
        void one(long r) { at = push(m, r, at); m.w32(m.tls + 0x11964, count(m) + 1); m.w32(F + 0x98, m.u32(F + 0x98) + 1); }
        if ((e8 & 0x14000000) != 0) throw new NotImplementedException("a chain of frames");
        if (m.u32(F + 0x58) != 0) { m.hit("entry: a frame register is pushed"); one(m.u32(F + 0x58)); } if (id(m, 0x78) != RSP) { m.hit("entry: the parameters' register is pushed"); one(id(m, 0x78)); }
        if (id(m, 0x74) != RSP && id(m, 0x74) != id(m, 0x78)) { m.hit("entry: the locals' register is pushed"); one(id(m, 0x74)); }
        foreach (long r in low(m)) if ((wrapped & Saved.bit(m, r)) == 0) { if (home > 0) home--; else { m.hit("entry: a kept register is pushed"); one(r); } }
        return at;
    }
    static List<long> low(Mem m) => [.. Enumerable.Range(1, 16).Select(r => (long)r).Where(r => Saved.kept(m, r) && Saved.used(m, r) && !MdmCalculateFrameInfo.frame(m, r))];
    static List<long> high(Mem m) => [.. Enumerable.Range(0x140, 16).Select(r => (long)r).Where(r => Saved.kept(m, r) && Saved.used(m, Pick.whole(Saved.register(m, r)).id))];

    /// <summary>the place `off` bytes above the frame's lower end, from the register that reaches it</summary>
    static Tu slot(Mem m, long off, long T) {
        long F = m.func, b = aligned(m) ? id(m, 0x78) : id(m, 0x74); if (b != RSP) { off -= m.i32(F + 0xb8); if (aligned(m) && !moving(m)) off -= m.i32(F + 0x4c); } return place(m, T, b, off, 6);
    }
    /// <summary>the save or restore that shrink wrapping has put in for this register</summary>
    static Tu? wrapped(Mem m, long r, long op, bool save) { op = m.vex(op); foreach (var x in m.list()) if (x.op == op && (save ? x.src : x.dst) is { no: false, kind: 1 } o && !o.phys.no && o.phys.id == r) return x; return null; }
    /// <summary>MdmSaveIntReg 10198b50, MdmSaveFloatReg 101a30d0. A home place is written before anything is pushed, seen from the stack pointer at the entry</summary>
    static Tu save(Mem m, long r, Tu at, ref Tu? early, long off, bool home) {
        long F = m.func; bool real = r > 0x10; long T = real ? m.glob(0x103fa818) : U64(m), op = real ? 0x141 : 0x7e, whole = real ? Pick.whole(Saved.register(m, r)).id : r; var o = slot(m, off, T); bool gone = (m.u32(F + 0xac) & Saved.bit(m, whole)) != 0;
        if (gone && wrapped(m, whole, op, true) is { } w) { m.hit("entry: a wrapped save gets its place"); w.replaceDst(w.dst, o); protect(m, w); return at; }
        if (!real && o.@base.phys.id == RSP && o.disp >= m.u32(F + 0xa8) + m.u32(F + 0x70) && !gone && m.u32(m.u32(F + 0x2c) + 0x34) == 0) {
            m.hit("entry: a kept register goes to a home place first of all"); if (early is null) { var t = m.blocks().First().first; do t = t.next; while (!t.instr && t.kind != 0x16 && (t.kind != 0x1a || t.src.no)); early = t.prev; }
            o.disp -= m.u32(F + 0x70) + m.u32(F + 0xa8); early = protect(m, put(m, early, op, T, o, reg(m, r, T))); return at;
        }
        m.hit(real ? "entry: an xmm register is saved" : "entry: a kept register is saved by mov"); return protect(m, put(m, at, op, T, o, reg(m, whole, T)));
    }
    /// <summary>MdmRestoreIntReg 10103420, MdmRestoreFloatReg 101a0c90</summary>
    static Tu restore(Mem m, long r, Tu at, long off) {
        bool real = r > 0x10; long T = real ? m.glob(0x103fa818) : U64(m), op = real ? 0x141 : 0x7e, whole = real ? Pick.whole(Saved.register(m, r)).id : r; var o = slot(m, off, T);
        if ((m.u32(m.func + 0xac) & Saved.bit(m, whole)) != 0 && wrapped(m, whole, op, false) is { } w) { m.hit("exit: a wrapped restore gets its place"); w.replace(w.src, o); if (!real) protect(m, w); return at; }
        m.hit("exit: a restore"); var x = put(m, at, op, T, reg(m, whole, T), o); return real ? x : protect(m, x);
    }
    /// <summary>the places of the kept registers, the same way for saving (SaveCallees 1006c270) and restoring (RestoreCallees 1006bdc0): wrapped ones first, home places before the frame, xmm registers below</summary>
    static IEnumerable<(long r, long off, bool home)> places(Mem m, long homes) {
        long F = m.func, off = m.u32(F + 0x70), W = m.u32(F + 0xac), all = m.u8(F + 0x9d), pushed = m.u32(F + 0x98); long next() { long n = m.u8(F + 0x9e + all - homes); homes--; return off + (n + 1 + pushed) * 8; }
        foreach (long r in low(m)) if ((W & Saved.bit(m, r)) != 0) { if (homes != 0) yield return (r, next(), true); else yield return (r, off -= 8, false); }
        foreach (long r in low(m)) if ((W & Saved.bit(m, r)) == 0 && homes != 0) yield return (r, next(), true);
        foreach (long r in high(m)) { off -= off % 16; yield return (r, off -= 16, false); }
    }

    /// <summary>MdmGenProlog 10092c80</summary>
    static void prologue(Mem m) {
        long F = m.func, fe = m.u32(F); var t = m.blocks().First().first.next; while (t.kind != 0x16) t = t.next; while (t.op is not (0x595 or 0x596)) t = t.next; var at = t.prev; Load.line(m, at.line);
        if ((m.u32(fe + 0x20) & 0x40) != 0) { long off = m.T(0x116c0); long[] R = [2, 3, 9, 0xa]; for (long n = m.T(0x116c4); n < 4; n++, off += 8) { m.hit("entry: a parameter register of a function with any number of parameters"); at = put(m, at, 0x13b, U64(m), place(m, U64(m), RSP, off, 1), reg(m, R[n])); } m.w32(m.tls + 0x116bc, Math.Max(4, m.T(0x116c4))); }
        long e8 = m.u32(F + 0xe8); if ((e8 & 0xc000000) != 0) throw new NotImplementedException("a chain of frames: its switch 103e78f8 is written by nobody"); m.w32(m.tls + 0x11964, e8 >> 7 & 1);
        if ((e8 & 0x80) != 0) { m.hit("entry: the caller's flags are pushed first"); at = put(m, at, 0x1fe, m.glob(0x103fa804), reg(m, RSP), reg(m, RSP), flags(m)); } at = pushes(m, at, m.u8(F + 0x9d));
        long size = m.u32(F + 0x70), args = m.u32(F + 0xa4);
        if (m.u32(F + 0x58) is var fr && fr != 0) {
            long off = size; if (size > 0x100) off = args > 0x80 ? args + 0x80 : 0x100; else if (size > 0x80) { long up = Math.Max(0x20, 8 * MdmInitParamShadowUsage.parameters(m).Count()) + 8 + m.u32(F + 0x98) * 8; off = size - 0x87 + Math.Min(up, 0x80); }
            m.w32(F + 0x50, off); m.hit(size > 0x100 ? "entry: frame register, large frame" : size > 0x80 ? "entry: frame register, middle frame" : "entry: frame register, small frame"); at = off == size ? put(m, at, 0x13b, U64(m), reg(m, fr), reg(m, RSP)) : put(m, at, 0x114, U64(m), reg(m, fr), lea(m, RSP, off - size));
        }
        if (size != 0) {
            if (size >= m.glob(0x103fa668)) { m.hit("entry: the stack is touched page by page"); at = probe(m, at, size); }
            else { at = put(m, at, 0x29e, U64(m), reg(m, RSP), reg(m, RSP), num(m, U64(m), size)); at.appendDst(flags(m)); }
        }
        long region = m.u32(F + 0x2c); bool piece = (m.u32(F + 0xe4) & 0x80000) != 0; if (id(m, 0x78) != RSP) {
            long off = m.i32(F + 0xb8); if (off != 0 && (m.u32(F + 0xe4) & 0x800) != 0) setjmps(m, off); m.hit("entry: the register of a moving stack"); at = off != 0 ? put(m, at, 0x114, U64(m), reg(m, id(m, 0x78)), lea(m, RSP, off)) : put(m, at, 0x13b, U64(m), reg(m, id(m, 0x78)), reg(m, RSP)); if (!piece) m.w32(region + 0x38, off);
        } else if (aligned(m) && !piece) m.w32(region + 0x38, m.u32(F + 0xb8));
        var mark = at.next; if (mark.op == 0x596) { var o = mark; while (mark.op != 0x595) mark = mark.next; o.remove(); }
        var last = mark.prev; Tu? early = null; foreach (var (r, off, home) in places(m, m.u8(F + 0x9d))) last = save(m, r, last, ref early, off, home);
        if (aligned(m) && !piece) {
            m.hit("entry: the frame is aligned"); long b = id(m, 0x74); last = put(m, last, 0x114, U64(m), reg(m, b), lea(m, RSP, m.i32(F + 0xb8) + m.i32(F + 0x4c))); last = put(m, last, 0xa, U64(m), reg(m, b), reg(m, b), num(m, U64(m), -m.i32(F + 0x4c))); last.appendDst(flags(m));
        }
        if (m.T(0xdcdc) != 0) throw new NotImplementedException("run-time checks");
        if ((m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(F + 0x68) is var c && c != 0) {
            m.hit("entry: the cookie"); last = put(m, last, 0x13b, U64(m), reg(m, RAX), variable(m, m.glob(0x103e73c4))); last = put(m, last, 0x2b5, U64(m), reg(m, RAX), reg(m, RAX), reg(m, id(m, 0x7c))); last.appendDst(flags(m)); last = put(m, last, 0x13b, U64(m), variable(m, c), reg(m, RAX)); last.dst.fl |= 0x100; m.volatilize(last, true);
        }
        if (region != 0 && (m.u32(region + 4) switch { 2 => m.u32(region + 0x24), 5 => m.u32(region + 0x2c), _ => 0 }) is var kept && kept != 0) { m.hit("entry: the stack pointer is kept for the handlers"); put(m, mark, 0x13b, U64(m), variable(m, kept), reg(m, RSP)); }
    }
    /// <summary>MdmGenChkstk: a frame of a page and more is touched by __chkstk first</summary>
    static Tu probe(Mem m, Tu at, long size) {
        var a = m.reg(U64(m), m.temp(U64(m))); a.phys = Saved.register(m, RAX); var x = put(m, at, 0x13b, U64(m), a, num(m, U64(m), size));
        var call = function(m, "__chkstk", U64(m), 0); call.appendDst(flags(m)); call.after(x); call.append(m.copy(a)); call.appendDst(reg(m, 0xb)); call.appendDst(reg(m, 0xc)); var sub = put(m, call, 0x29e, U64(m), reg(m, RSP), reg(m, RSP), m.copy(a)); sub.appendDst(flags(m)); return sub;
    }
    /// <summary>libentry 10118780 and Tuple::MakeCall 10047c20</summary>
    internal static Tu function(Mem m, string name, long type, long how) {
        long f = m.entry(name); var to = m.make(4, 0x505, m.T(0xdca0)); to.sym = m.sy(f); var x = m.make(0xe, 0x18, type); x.bd |= 1; x.line = m.line; x.append(to); m.w8(x.p + 0x40, how); return x;
    }

    /// <summary>MdmGenEpilog 100af9f0</summary>
    static void epilogue(Mem m) {
        long F = m.func, e8 = m.u32(F + 0xe8), size = m.u32(F + 0x70); var at = m.blocks().Last().end.prev; while (at.kind != 0x18) at = at.prev; Load.line(m, at.line); at = at.prev; var body = at; if (m.T(0xdcdc) != 0 || m.T(0xdce0) != 0) throw new NotImplementedException("run-time checks");
        if ((m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(F + 0x68) is var c && c != 0) {
            m.hit("exit: the cookie"); at = put(m, at, 0x13b, U64(m), reg(m, RCX), variable(m, c)); at.src.fl |= 0x100; m.volatilize(at, true); at = put(m, at, 0x2b5, U64(m), reg(m, RCX), reg(m, RCX), reg(m, id(m, 0x7c))); at.appendDst(flags(m));
            var call = function(m, "__security_check_cookie", m.glob(0x103fa814), 4); call.after(at); at = call; at.appendDst(flags(m)); at.append(reg(m, RCX));
        }
        Tu? release = null;
        if (size != 0 && (aligned(m) && !moving(m) || id(m, 0x74) == RSP)) { at = put(m, at, 3, U64(m), reg(m, RSP), reg(m, RSP), num(m, m.glob(0x103fa80c), size)); at.appendDst(flags(m)); release = at; }
        else if (id(m, 0x74) != RSP) { m.hit("exit: the stack pointer comes back from a register"); long off = size - m.i32(F + 0xb8); at = off != 0 ? put(m, at, 0x114, U64(m), reg(m, RSP), lea(m, id(m, 0x78), off)) : put(m, at, 0x13b, U64(m), reg(m, RSP), reg(m, id(m, 0x78))); }
        at = callees(m, at, m.u8(F + 0x9d));
        if ((e8 & 0x80) != 0) { m.hit("exit: the caller's flags are taken off the stack"); at = put(m, at, 0x1d4, m.glob(0x103fa804), reg(m, RCX), reg(m, RSP)); at.appendDst(reg(m, RSP)); }
        var back = m.make(0xf, 0x82, m.glob(0x103fa80c)); back.bd |= 1; back.line = m.line; back.append(num(m, m.glob(0x103fa80c), 0)); back.after(at); back.appendDst(flags(m));
        if (m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0 && release is not null) shorter(m, release, size);
        long region = m.T(0x123f4) != 0 ? 0 : m.u32(F + 0x2c); for (var t = body.next; !t.no; t = t.next) if (t.kind == 0x1a || t.instr) m.w32(t.p + 0x1c, region);
        if (m.u32(F + 0xac) != 0) { var mark = m.blocks().Last().end; while (mark.op != 0x597) mark = mark.prev; var t = mark.prev; while (!t.no && kept(t)) t = t.prev; if (!t.no && t.next is var first && kept(first)) { m.hit("exit: the mark goes in front of the restores"); mark.cut(); mark.before(first); } }
    }
    static bool kept(Tu x) => x.op == x.m.vex(0x7e) || x.op == x.m.vex(0x141);
    /// <summary>MdmWillSaveEpilogBytes 101a0b20</summary>
    static long gain(Tu x, long size) { long v = x.src.disp, w = v - size; bool a = v is >= -0x80 and <= 0x7f, b = w is >= -0x80 and <= 0x7f; if (x.op == x.m.vex(0x141) && x.dst.phys.id < 0x98) return b && !a ? 3 : 0; return b && !a ? 4 : a == b ? 1 : 0; }
    /// <summary>the second half of MdmGenEpilog: r11 takes the end of the frame when that makes the restores shorter</summary>
    static void shorter(Mem m, Tu release, long size) {
        var from = release.prev; long b = 0, n = -4; while (kept(from)) { if (b == 0) b = from.src.@base.phys.id; n += gain(from, size); from = from.prev; } long less = b == RSP || b != id(m, 0x78) ? size : size - m.i32(m.func + 0xb8);
        if (n < (m.T(0xdd08) != 0 ? 4 : 1)) return; m.hit("exit: r11 points behind the frame"); put(m, from, 0x114, U64(m), reg(m, 0xc), lea(m, RSP, size));
        for (var t = release.prev; kept(t); t = t.prev) if (gain(t, size) > 0) { var o = t.src; var r = m.use(reg(m, 0xc)); r.fl |= 0x80; var old = o.@base; t.drop(old); o.@base = r; m.regsOf(t, o); o.disp -= less; t.append(reg(m, RSP)); }
        put(m, release.prev, 0x13b, U64(m), reg(m, RSP), reg(m, 0xc), reg(m, RSP)); release.remove();
    }
    /// <summary>RestoreCallees 1006bdc0: pops in reverse order behind the freed frame, moves in front of it</summary>
    static Tu callees(Mem m, Tu at, long homes) {
        long F = m.func, W = m.u32(F + 0xac); var start = at; var R = low(m); long moved = R.Count(r => (W & Saved.bit(m, r)) != 0), n = R.Count - moved; if (homes > moved) n = homes - moved >= n ? 0 : n + moved - homes;
        foreach (long r in Enumerable.Reverse(R)) if ((W & Saved.bit(m, r)) == 0 && n > 0) { n--; at = pop(m, r, at); }
        if (id(m, 0x74) != RSP && id(m, 0x74) != id(m, 0x78)) at = pop(m, id(m, 0x74), at); if (id(m, 0x78) != RSP) at = pop(m, id(m, 0x78), at); if (m.u32(F + 0x58) != 0) at = pop(m, m.u32(F + 0x58), at);
        var tail = start.prev; foreach (var (r, off, _) in places(m, homes)) tail = restore(m, r, tail, off); return at;
    }

    public static void run(Mem m) {
        long F = m.func, region = m.u32(F + 0x2c); bool piece = (m.u32(F + 0xe4) & 0x80000) != 0;
        if (region != 0 && m.u32(region + 0x1c) is var L && L != 0) { Saved.clear(m); for (; m.u32(L) != 0; L += 4) Saved.use(m, m.u32(L)); }
        if ((m.u32(m.u32(F) + 0x20) & 0x400) != 0) { m.hit("a naked function"); return; } bases(m);
        long e4 = m.u32(F + 0xe4); m.w32(F + 0xe4, e4 & ~0x2000L | (!moving(m) && !aligned(m) && (e4 & 0x800) == 0 ? 0x2000 : 0)); prologue(m); epilogue(m); if (piece) return;
        long up = m.u32(F + 0x70) + count(m) * 8; if (id(m, 0x78) != RSP) up -= m.i32(F + 0xb8); var S = m.symbols().Where(v => v.cls != 0x10).ToList(); foreach (var v in S) v.ba &= ~2L; void shift(long fe, long by) => m.w32(fe + 0x18, m.i32(fe + 0x18) + by);
        foreach (var p in MdmInitParamShadowUsage.parameters(m)) {
            if (m.T(0xebdc) != 0) foreach (var v in m.sharers(p.sym)) if (v.cls != 5) { v.ba |= 2; if (v.cls == 3) m.w32(v.p + 0x2c, m.i32(v.p + 0x2c) + up); else shift(m.u32(v.p + 4), up); } shift(m.u32(p.sym.@base.p + 4), up);
        }
        if (aligned(m)) { long by = m.i32(F + 0x4c) + (!moving(m) && id(m, 0x7c) == RSP ? m.i32(F + 0xb8) : 0); foreach (var v in S) if (v.@base == v && v.cls != 0x10 && m.u32(v.p + 4) is var fe && fe != 0 && m.u8(fe + 0x34) == 1 && (m.u8(fe + 0x42) & 0x80) != 0) shift(fe, by); }
        long e8 = m.u32(F + 0xe8); if ((e8 & 0x40) != 0) m.w32(m.T(0x115b4) + 0x18, up); if ((e8 & 0x80) != 0) m.w32(m.T(0x115b8) + 0x18, up - ((e8 & 0xc000000) != 0 ? 0x10 : 8)); // (the ways with rbp and the flag 0x4000000 belong to naked functions, which end above)
        long b8 = m.i32(F + 0xb8), a4 = m.i32(F + 0xa4); if (id(m, 0x74) == RSP || b8 != a4) { long by = b8 != a4 ? a4 - b8 : b8; foreach (var v in S) if ((v.ba & 2) == 0) { if (v.cls == 3) { if ((v.b9 & 0x20) != 0) m.w32(v.p + 0x2c, m.i32(v.p + 0x2c) + by); } else if (v.cls == 4 && v.@base == v) shift(m.u32(v.p + 4), by); } }
        if (m.T(0xebdc) != 0) for (long q = m.T(0x11500); q != 0; q = m.u32(q + 0xc)) { var v = m.sy(m.u32(m.u32(q + 8) + 4)); m.w32(q, v.cls == 3 ? m.i32(v.p + 0x2c) : m.i32(m.u32(v.p + 4) + 0x18)); }
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (long f in new long[] { 0x50, 0x70, 0x98, 0xb8, 0xc0, 0xe4, 0xe8 }) if (a.u32(a.func + f) != b.u32(b.func + f)) yield return $"function +{f:x}: model {a.u32(a.func + f):x}, real {b.u32(b.func + f):x}"; if (a.T(0x11964) != b.T(0x11964)) yield return $"pushes: model {a.T(0x11964)}, real {b.T(0x11964)}";
        long back(Mem m) => m.u32(m.func + 0x2c) is var r && r != 0 ? m.i32(r + 0x38) : 0; if (back(a) != back(b)) yield return $"region +38: model {back(a)}, real {back(b)}"; foreach (long f in new long[] { 0x74, 0x78, 0x7c }) if (id(a, f) != id(b, f)) yield return $"base register +{f:x}"; foreach (var s in StkStackAlloc.check(a, b)) yield return s;
    }
}
