namespace model;

/// <summary>GrgIdentifyCandidates 100de7e0: a variable of the source (or a temporary without a link to its definition) may live in a register from here on, when its type fits one: its operands become registers without a number (+0x28 = the thread's
/// mark TLS+0xdf34). Volatile operands and the function a call goes to stay as they are</summary>
public static class GrgIdentifyCandidates {
    public static void run(Mem m) {
        long mark = m.tls + 0xdf34; m.w32(m.tls + 0xdf40, mark); if (m.T(0x123f4) != 0 || m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0) return;
        foreach (var x in m.list()) if (x.instr && (x.op != 0x577 || (m.u8(x.p + 0x3c) & 2) == 0)) foreach (var a in x.srcs().Concat(x.dsts())) {
                    if (a.kind != 2 || x.kind == 0xe && a == x.src || (a.fl & 0x100) != 0) continue; var v = a.sym;
                    if (m.u32(v.@base.p + 4) == 0 && !(v.cls == 3 && v.def.no) || v.cls == 10 || !register(m, a.type)) continue;
                    a.kind = 1; a.op = 0x4fb; a.phys = m.sy(mark);
                }
    }
    /// <summary>TyMdCanEnReg 100e0170 (objects of 1, 2, 4 and 8 bytes) or the table 0x10002820 by TupleType::GetIndex 100e0460</summary>
    public static bool register(Mem m, long type) { long k = type >> 12 & 0x1f, s = type & 0xfff; return k is 6 or 7 && s is 1 or 2 or 4 or 8 && m.T(0x123f4) == 0 || m.glob(0x10002820 + 4 * index(type)) != 0; }
    public static long index(long type) {
        long s = type & 0xfff; return (type >> 12 & 0x1f) switch {
            0 => 0, 1 => s switch { 1 => 1, 2 => 2, 3 => 3, 4 => 4, 6 => 5, _ => 6 }, 2 => s switch { 1 => 7, 2 => 8, 3 => 9, 4 => 10, 6 => 11, _ => 12 }, 3 => s switch { 4 => 0x10, 6 => 0x12, _ => 0x13 }, 4 => s switch { 4 => 0x11, 6 => 0x12, _ => 0x13 },
            5 => s switch { 4 => 13, 8 => 14, _ => 15 }, 6 => s switch { 1 => 0x14, 2 => 0x15, 4 => 0x16, 8 => 0x17, _ => 0x18 }, 7 => 0x19, 8 => 0x29, 9 => 0x26, 10 => 0x27, 11 => 0x28,
            12 => s switch { 8 => 0x1c, 4 => 0x1b, 16 => 0x1d, _ => 0x23 }, 13 => s switch { 8 => 0x21, 16 => 0x22, _ => 0x24 }, 14 => s switch { 8 => 0x1f, 4 => 0x1e, 16 => 0x20, _ => 0x25 }, 15 => 0x1a, _ => 0x1f };
    }
}

/// <summary>FgDoEarlyLateFlowOptsOnce 100b2f40, repeated until nothing is left to do: labels nobody jumps to, labels in front of a jump, code nobody reaches behind a jump, jumps to what follows anyway, a jump around a jump</summary>
public static class FgDoEarlyLateFlowOptsOnce {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) => once(m);
    /// <summary>a jump without a condition</summary>
    public static bool always(Tu x) => x.kind == 0x11 && x.m.u32(x.p + 0x3c) == 0 && x.op != 0x54d && x.op is < 0x5bc or > 0x71c or 0x627 or 0x63f or 0x6ae or 0x6af;
    internal static bool marked(Tu x) => (x.bd & 8) != 0;
    internal static long name(Tu l) => l.m.u32(l.p + 0x2c);
    internal static bool shared(Tu l) => (l.m.u16(name(l) + 0x47) & 1) != 0;
    internal static Tu ahead(Tu x) { do x = x.next; while (!x.no && !x.instr); return x; }
    internal static Tu back(Tu x) { do x = x.prev; while (!x.no && !x.instr); return x; }
    internal static IEnumerable<Tu> users(Tu l) { for (long r = l.m.u32(l.p + 0x30); r != 0; r = l.m.u32(r + 4)) yield return l.m.tu(l.m.u32(r + 0x10)); }

    public static long once(Mem m) {
        if (m.T(0x1073c) != 0) throw new NotImplementedException("flow optimizations with a profile"); long total = 0; bool optimize = m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0;
        for (var b = m.blocks().First(); !b.no;) {
            long n = 0; var x = b.first.next; if (x.kind == 0x1a && labels(m, x)) n = 1;
            x = b.end.prev;
            if (x.kind == 0x11) {
                if (always(x) && dead(m, x) != 0) n++;
                else if (!x.label().no && !marked(x)) { if (next(x)) n++; else if (optimize && !always(x) && (twice(x) || around(x))) n++; }
            } else if (x.kind == 0x13 && dead(m, x) != 0) n++;
            if (n != 0) total += n; else b = b.next;
        }
        return total;
    }
    /// <summary>FgCantCoalesceLabel 100b2e60: is a label kept although nobody needs it?</summary>
    public static bool kept(Tu l) { var m = l.m; if (shared(l)) return true; long c = m.u8(name(l) + 0x35); return c is 0 or 5 or 6 or 7 or 0xc or 0x5a && m.T(0xdca8) != 0; }
    /// <summary>FgRemoveLabelIfUnused 10048d00, FgCanRemoveLabel 10048d50</summary>
    internal static bool idle(Tu l) {
        var m = l.m; if (kept(l)) return false;
        if (users(l).ToList() is [var only] && only == l.prev && only.op == 0x547) { only.unhook(); only.remove(); m.hit("flow: jump to the label behind it"); }
        if (m.u32(name(l) + 0x3f) != 0 || shared(l)) return false; l.dropLabel(); m.hit("flow: label nobody uses"); return true;
    }
    /// <summary>the label at the start of a block. True when something was done</summary>
    static bool labels(Mem m, Tu l) {
        if (idle(l)) return true;
        if (m.u32(l.p + 0x30) == 0) return false; var y = ahead(l); if (y.no || !always(y) || y.label().no || y.label() == l || marked(y) || users(l).Any(marked)) return false;
        if (shared(l)) throw new NotImplementedException("FgDoEarlyLateFlowOptsOnce: a label with other references");
        m.hit("flow: label in front of a jump"); foreach (var u in users(l).ToList()) move(u, y.label());          // FgTransferLabelRefs 101a3310: whoever comes here goes where the jump leads
        if (!kept(l)) { l.dropLabel(); if (back(y) is { no: false, kind: 0xe } c && c.callee() is var f && f != 0 && ((m.u8(f + 0x20) & 0x80) != 0 || Effects.noreturn(m, f))) { y.unhook(); y.remove(); m.hit("flow: jump behind a call that does not come back"); } }
        return true;
    }
    /// <summary>ReplaceBranchTarget 10048ab0, ReplaceSwitchCaseTarget 10183b00</summary>
    public static void move(Tu u, Tu to) { if (u.kind == 0x11) { if (u.label().no) throw new NotImplementedException("ReplaceJumpTableTarget"); u.lead(to); } else u.leadCase(to); }
    /// <summary>FgRemoveDeadCodeAfterBranchOrReturn 100b4030: what stands behind a jump up to the next label</summary>
    public static long dead(Mem m, Tu x) {
        if (m.T(0x123f4) == 0 && m.T(0xdcf4) == 0) return 0; long n = 0;
        for (var y = x.next; !y.no;) {
            var nx = y.next; if (y.kind is 0x15 or 0x18 or 0x1a) break;
            if (y.kind == 0x16) { if (y.op == 0x59f) throw new NotImplementedException("a mark for a part of the code"); if (y.op == 0x59e) { y.remove(); n++; } }
            else if (y.kind == 0x11) { if (x.kind == 0xf && (m.u32(m.func + 0xe4) & 0x4800000) != 0) { y = nx; continue; } y.unhook(); y.remove(); n++; }
            else if (y.kind == 0x13) { y.unhook(); y.remove(); n++; }
            else if (y.kind is 0x10 or 0x14) { if (y.op is 0x56d or 0x57d) break; y.remove(); n++; }
            else if (y.kind <= 0x12) { y.remove(); n++; }
            y = nx;
        }
        if (n != 0) m.hit("flow: code behind a jump"); return n;
    }
    /// <summary>FgRemoveJumpToNextInstr 100b33f0: only labels and marks up to the goal. 0x54e, 0x54c (the way out behind a call that does not come back) go with the jump</summary>
    internal static bool next(Tu x) {
        var m = x.m; bool seen = false, gone = false; var goal = x.label(); var from = x.next;
        for (var y = from; !y.no; y = y.next) {
            if (!seen && y.op is 0x54e or 0x54c) gone = true; else if (y.instr) return false; if (y.kind == 0x16 && y.op == 0x59f) return false; if (y.kind != 0x1a) continue;
            if (y == goal) { m.hit("flow: jump to what follows"); drop(x); if (gone) for (var z = from; z != y;) { var nz = z.next; if (z.op is 0x54e or 0x54c) z.remove(); z = nz; } return true; }
            if (m.u32(name(y) + 0x3f) != 0) seen = true;
        }
        return false;
    }
    /// <summary>FgRemoveBranch 1007cd00 with FgRemoveDeadCodeBeforeBranch 10184900: the comparison goes with the jump</summary>
    public static void drop(Tu x) { if (!always(x)) condition(x); x.unhook(); x.remove(); }
    /// <summary>FgRemoveDeadCodeBeforeBranch 10184900: what was calculated only for this jump or switch</summary>
    public static void condition(Tu x) {
        var m = x.m; if (back(x) is { no: false } p) {
            if (m.T(0xdd28) == 0) { machine(x, p); return; } if (p.op == 0x577 && (p.bd & 0x10) != 0 && !p.src.no && !p.src.phys.no) throw new NotImplementedException("FgRemoveDeadCodeBeforeBranch: 0x577");
            foreach (var a in x.srcs().ToList()) if (a.kind is 1 or 2 && !a.sym.def.no) { m.unused(a); if ((a.fl & 0x80) == 0) x.drop(a); }
        }
    }
    /// <summary>the same in machine code: the instruction directly in front goes when the flags this jump reads are the only thing it makes</summary>
    static void machine(Tu x, Tu p) {
        if (x.kind == 0x13) return; var m = x.m; var f = x.srcs().Skip(1).First().phys; if (f.no) return; var d = p.dsts().FirstOrDefault(o => o.kind == 1 ? !o.phys.no && Free.over(o.phys, f) : o.kind == 0xa && m.has(m.u32(o.p + 0x24), f.@base.id)); if (d is null || !p.dst.next.no || d.type != m.glob(0x103e7364)) return;
        if (p.op == 0x12) throw new NotImplementedException("FgRemoveDeadCodeBeforeBranch: a bit test"); m.hit("flow: the comparison goes with its jump"); p.remove();
    }
    /// <summary>InvertCBranch 10048300. A jump of the machine reads the flags as one register for each condition; it changes with it (LoInvertCBranch 10048380, LoCorrectCBranch 10081d20)</summary>
    public static void turn(Tu x) {
        long cc = x.m.u8(x.m.at(0x100025a4) + (x.cc & 0x1f)) & 0x1f; correct(x, cc); x.cc = (x.cc & 0xe0 | cc) ^ 0x20;
    }
    /// <summary>ReverseCBranch 101863a0: the same question with its two sides exchanged</summary>
    internal static void mirror(Tu x) { long cc = x.m.u8(x.m.at(0x10002654) + (x.cc & 0x1f)) & 0x1f; correct(x, cc); x.cc = x.cc & 0xe0 | cc; }
    static void correct(Tu x, long cc) {
        var m = x.m; if (x.op is > 0 and < 0x4f5) { long regs = m.T(0x113f4), flags = regs + 0x89e4; var a = x.srcs().First(o => o.kind == 1 && !o.phys.no && m.u32(o.phys.p + 0xc) == m.u32(flags + 0xc)); m.w32(a.p + 0x28, regs + 100 * m.u32(m.at(0x100125f8) + 4 * m.u32(m.at(0x10002668) + 4 * cc))); }
    }
    /// <summary>FgRemoveChainCondUncondBranches 100b34b0: `if (c) goto L; goto L;`</summary>
    static bool twice(Tu x) {
        for (var y = x.next; !y.no && y.kind != 0x1a; y = y.next) { if (always(y) && !y.label().no && !marked(y) && y.label() == x.label()) { x.m.hit("flow: both ways to one label"); drop(x); return true; } if (y.instr) return false; } return false;
    }
    /// <summary>FgFixInvertedBranches 100b4140: `if (c) goto A; goto B; A:` is `if (!c) goto B; A:`. Bit 5 behind the condition (what an unordered comparison does) changes with it (InvertCBranchCondCode 10048330)</summary>
    internal static bool around(Tu x) {
        static void over(Tu x, Tu y) {          // a jump to another function: its target and what it reads go over (TransferSrcs 1016d4d0, TransferDsts 10177fc0)
            var m = x.m; x.unhook(); var o = y.src; y.drop(o); o.fl &= ~0x40; x.replace(x.src, o); hand(0x30); hand(0x34); m.w8(x.p + 0x38, m.u8(x.p + 0x38) | m.u8(y.p + 0x38) & 1); m.hit("flow: jump around a jump to a function");
            void hand(long at) { long c = x.p + at; while (m.u32(c) != 0) c = m.u32(c) + 4; m.w32(c, m.u32(y.p + at)); m.w32(y.p + at, 0); }
        }
        var m = x.m; for (var y = x.next; !y.no; y = y.next) {
            if (always(y) && !marked(y)) {
                for (var z = y.next; !z.no; z = z.next) {
                    if (z.kind == 0x1a && z == x.label() && y.src.kind == 4) {
                        turn(x); if (y.label().no) over(x, y); else { x.lead(y.label()); y.unhook(); } if (x.line == 0) x.line = y.line; y.remove(); m.hit("flow: jump around a jump"); return true;
                    }
                    if (z.instr || z.op == 0x59f) return false;
                }
                return false;
            }
            if (y.instr || y.kind == 0x1a) return false;
        }
        return false;
    }
}
