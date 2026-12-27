using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>LoProcessFormalParams 100645c0 backwards: strip the entry 0x577 register-param mark and the prologue param-copy moves, free their temps, and clear datalloc bits.</summary>
public static class FormalParamsBack {
    public const long at = 0x100645c0;
    public const string until = "LoProcessFormalParams:leave";
    public static IEnumerable<string> check(Mem a, Mem b) => LoProcessFormalParams.check(a, b);
    public static void run(Mem m) { LoProcessFormalParams.run(m); back(m); LoProcessFormalParams.run(m); }

    public static void back(Mem m) {
        long f = m.func, fe = m.u32(f);
        var entry = m.list().First(x => x.kind == 0x17);
        if ((m.u32(fe + 0x20) & 0x400) == 0) {
            // Clear datalloc bit 0x800 on parameters
            for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) {
                long s = m.u32(p.sym.@base.p + 4);
                if (s != 0) m.w32(s + 0x20, m.u32(s + 0x20) & ~0x800L);
            }
            // Strip the 0x577 mark after entry (skipping any 0x19/0x1a block markers added by FgBuildFlowGraph) and the matching parameter-copy moves before 0x595/0x596
            var named = entry.next;
            while (!named.no && named.kind is 0x19 or 0x1a) named = named.next;
            if (!named.no && named.op == 0x577 && named.src.no) {
                var temps = named.dsts().Select(o => o.sym).ToList();
                var tempSet = temps.Select(s => s.p).ToHashSet();
                named.remove();
                var end = entry;
                while (!end.no && end.op is not (0x595 or 0x596)) end = end.next;
                for (var t = end.prev; !t.no && t != entry;) {
                    var prev = t.prev;
                    if (t.instr && !t.src.no && t.src.kind == 1 && tempSet.Contains(t.src.sym.p)) t.remove();
                    t = prev;
                }
                for (int i = temps.Count - 1; i >= 0; i--) m.free(temps[i]);
            } else {
                // When chained after FrameBack + NColor (which delete 0x595 and 0x577), identify formal-param copy moves
                // right after entry whose src is an undefined cls==3 temp or physical param reg and dst is a cls==5 param.
                var defined = new HashSet<long>();
                foreach (var x in m.list()) if (x.instr) foreach (var d in x.dsts()) if (d.kind is 1 or 2) defined.Add(d.sym.@base.p);
                var freed = new List<Sy>();
                bool seenInstr = false;
                for (var t = entry.next; !t.no;) {
                    var nx = t.next;
                    if (t.kind is 0x16 || (!seenInstr && t.kind is 0x19 or 0x1a)) { t = nx; continue; }
                    if (t.kind is 0x19 or 0x1a or 0x11 or 0x13 or 0xe or 0xf or 0x18) break;
                    if (t.instr) {
                        seenInstr = true;
                        if (!t.dst.no && !t.src.no && t.src.next.no) {
                            bool paramSrc = t.src.kind == 1 && (t.src.sym.cls == 3 && !defined.Contains(t.src.sym.@base.p) || t.src.sym.cls == 1);
                            if (paramSrc && t.dst.kind is 1 or 2 && t.dst.sym.@base.cls == 5) {
                                if (t.src.sym.cls == 3) freed.Add(t.src.sym);
                                t.remove();
                            }
                        }
                    }
                    t = nx;
                }
                foreach (var s in freed) m.free(s);
            }
            m.w32(m.tls + 0xdd18, 0);
            m.w32(m.tls + 0x116bc, 0);
            m.w32(m.tls + 0x116c0, 0);
            m.w32(m.tls + 0x116c4, 0);
        }
        // If hidden return-value parameter was prepended, pop it
        if (m.u32(f + 4) != 0) {
            var first = m.tu(m.u32(entry.p + 0x2c));
            if (!first.no) m.w32(entry.p + 0x2c, first.next.p);
        }
    }
}

/// <summary>Lower 10144c70 backwards: lift machine instructions back to IR ops (COPY, ADD, SUB, MUL, SHL, SHR, AND, OR, XOR, NOT, NEG, CONVERT, COMPARE+BRANCH, GOTO, BT) and strip implicit FLAGS dsts, verified list-to-list against Lower.run.</summary>
public static class LowerBack {
    public const long at = 0x10144c70;
    public const string until = "Lower:leave";
    public static IEnumerable<string> check(Mem a, Mem b) => Lower.check(a, b);
    public static void run(Mem m) { Lower.run(m); back(m); Lower.run(m); }

    static bool number(long type) => (type >> 12 & 0x1f) is >= 1 and <= 4;
    static bool real(long type) => (type >> 12 & 0x1f) == 5;
    static bool hasTwoByteImm(Tu x) => x.srcs().Any(o => o.kind == 7 && o.size == 2);

    public static void back(Mem m) {
        var L = new Lowering(m);
        long tlsP = m.glob(0x103fa7c0);
        for (var x = m.first.next; !x.no && x != m.last; x = x.next) {
            if (!x.instr) continue;

            // Undo LowerSwitch.choose (0x550 jump table): strip MOV B <- image(), optional 0x160 byte table, 0x161 jump table, ADD t <- t, B
            if (x.op == 0x550 && m.u32(x.p + 0x48) != 0) {
                var add = x.prev;
                var zxt = add.prev;
                if (!add.no && !zxt.no && add.op is 3 or 0x52c && zxt.op is 0x161 or 0x514 && !zxt.src.no && zxt.src.kind == 6 && !zxt.src.index.no) {
                    var origV = zxt.src.index;
                    var tSym = zxt.dst.sym;
                    Tu movB = zxt.prev;
                    Tu? zxb = null;
                    Sy? v1Sym = null;
                    if (m.u32(x.p + 0x44) != 0 && !movB.no && movB.op is 0x160 or 0x514 && !movB.src.no && movB.src.kind == 6 && !movB.src.index.no) {
                        zxb = movB;
                        origV = zxb.src.index;
                        v1Sym = zxb.dst.sym;
                        movB = zxb.prev;
                    }
                    if (!movB.no && movB.op is 0x13b or 0x510 && !movB.src.no && movB.src.kind == 3) {
                        var bSym = movB.dst.sym;
                        var nv = m.copy(origV); nv.fl &= ~0xc0L;
                        x.replace(x.src, nv);
                        add.remove();
                        zxt.remove();
                        if (zxb is { } zb) zb.remove();
                        movB.remove();
                        m.w32(x.p + 0x44, 0);
                        m.w32(x.p + 0x48, 0);
                        m.free(tSym);
                        if (v1Sym is { } vs) m.free(vs);
                        m.free(bSym);
                    }
                }
                continue;
            }

            if (x.op >= 0x4f5) continue;

            // Undo Legal.cs:50 (thread-local variable address load): MOV (type=tlsP) t <- &tls_var; next uses t -> inline &tls_var back into next
            if (x.op == 0x13b && x.type == tlsP && !x.dst.no && x.dst.kind == 1 && x.dst.phys.no && x.dst.sym.cls == 3 && !x.src.no && x.src.kind == 3) {
                long f = m.u32(x.src.sym.p + 4);
                if (f != 0 && m.u8(f + 0x34) == 1 && (m.u32(f + 0x20) & 0x1000) != 0 && !x.next.no && x.next.instr) {
                    var u = x.next.srcs().FirstOrDefault(o => o.kind == 1 && o.sym == x.dst.sym);
                    if (u is not null) {
                        var sym = x.dst.sym;
                        var addr = m.copy(x.src); addr.fl &= ~0xc0L;
                        x.next.replace(u, addr);
                        var prev = x.prev;
                        x.remove();
                        m.free(sym);
                        x = prev;
                        continue;
                    }
                }
            }

            // Strip implicit FLAGS dst (d.sym == d.phys, base id 0x161) added by L.flags(x)
            foreach (var d in x.dsts().ToList()) {
                if (d.kind == 1 && !d.phys.no && d.sym == d.phys && d.phys.@base.id == 0x161) x.dropDst(d);
            }

            // Skip ops with 2-byte immediates (SmdWidenImmediate would widen them on re-lowering)
            if (hasTwoByteImm(x)) continue;

            switch (x.op) {
                case 0x103:
                    x.op = 0x547;
                    break;
                case 0x12 when !x.dst.no && x.dst.kind == 1 && !x.dst.phys.no && x.dst.sym != x.dst.phys && x.dst.phys.@base.id == 0x161:
                    x.dst.phys = m.sy(0);
                    x.op = 0x53e;
                    break;
                case 0x16c:
                    x.op = 0x515;
                    break;
                case 0x169 when !real(x.type) && x.cls < 0xc:
                    x.op = 0x516;
                    break;
                case 3 when number(x.type) || x.cls is 6 or 7:
                case 6 when real(x.type) && x.size == 8:
                case 7 when real(x.type) && x.size == 4:
                    if (!x.src.no && !x.src.next.no && x.src.next.next.no) x.op = 0x52c;
                    break;
                case 0x29e when number(x.type) || x.cls is 6 or 7:
                case 0x2a1 when real(x.type) && x.size == 8:
                case 0x2a2 when real(x.type) && x.size == 4:
                    if (!x.src.no && !x.src.next.no && x.src.next.next.no) x.op = 0x52d;
                    break;
                case 0xf5 when (number(x.type) || x.cls is 6 or 7) && x.size != 1:
                case 0xf4 when number(x.type) && x.size == 1:
                case 0x166 when real(x.type) && x.size == 8:
                case 0x167 when real(x.type) && x.size == 4:
                    if (!x.src.no && !x.src.next.no && x.src.next.next.no) x.op = 0x52e;
                    break;
                case 0x288 when !x.src.no && !x.src.next.no && x.src.next.size == 1:
                    x.op = 0x530;
                    break;
                case 0x21a when x.cls == 1 && !x.src.no && !x.src.next.no && x.src.next.size == 1:
                case 0x28a when x.cls != 1 && !x.src.no && !x.src.next.no && x.src.next.size == 1:
                    x.op = 0x537;
                    break;
                case 0xa when !x.src.no && !x.src.next.no: {
                    var k = x.src.next;
                    bool becomesMovzx = x.src.kind is 1 or 2 && k.kind == 7 && k.val is 0xff or 0xffff or 0xffffffff && m.T(0xdcf4) != 0 && x.src.size > (k.val == 0xff ? 1 : k.val == 0xffff ? 2 : 4);
                    if (!becomesMovzx) x.op = 0x531;
                    break;
                }
                case 0x16d:
                    x.op = 0x532;
                    break;
                case 0x2b5:
                    x.op = 0x533;
                    break;
                case 0x15b or 0x15d or 0x15c when !x.src.no && x.src.kind is not (7 or 8) && number(x.src.type) && number(x.type) && x.src.cls == 1 && x.src.size == (x.op == 0x15b ? 1 : x.op == 0x15d ? 2 : 4):
                case 0x160 or 0x162 or 0x161 when !x.src.no && x.src.kind is not (7 or 8) && number(x.src.type) && number(x.type) && x.src.cls != 1 && x.src.size == (x.op == 0x160 ? 1 : x.op == 0x162 ? 2 : 4):
                    if (x.op == 0x161 && x.type == 0x1008 && !x.dst.no && x.dst.type == 0x2008 && x.src.kind == 3) x.dst.type = 0x1008;
                    x.op = 0x514;
                    break;
                case 0x65 when !x.src.no && real(x.src.type) && real(x.type) && x.src.size == 8 && x.src.next is { no: false, kind: 1 } c65 && !c65.phys.no && c65.phys.id == 0x160:
                case 0x68 when !x.src.no && real(x.src.type) && real(x.type) && x.src.size == 4 && x.src.next is { no: false, kind: 1 } c68 && !c68.phys.no && c68.phys.id == 0x160:
                case 0x66 when !x.src.no && number(x.src.type) && x.src.cls != 2 && real(x.type) && x.size == 8 && x.src.next is { no: false, kind: 1 } c66 && !c66.phys.no && c66.phys.id == 0x160:
                case 0x67 when !x.src.no && number(x.src.type) && x.src.cls != 2 && real(x.type) && x.size == 4 && x.src.next is { no: false, kind: 1 } c67 && !c67.phys.no && c67.phys.id == 0x160:
                    x.drop(x.src.next);
                    x.op = 0x514;
                    break;
                case 0x6e when !x.src.no && real(x.src.type) && x.src.size == 8 && number(x.type) && x.cls == 1 && x.size >= 4:
                case 0x6f when !x.src.no && real(x.src.type) && x.src.size == 4 && number(x.type) && x.cls == 1 && x.size >= 4:
                    x.op = 0x514;
                    break;
                case 0x57 or 0x58 or 0x2a5 or 0x2a6 when !x.dst.no && x.dst.kind == 1 && !x.dst.phys.no && x.dst.sym != x.dst.phys && x.dst.phys.@base.id == 0x161 && real(x.type) && !x.src.no && !x.src.next.no && !x.next.no && x.next.op == 0xff && !x.next.src.no && !x.next.src.next.no && x.next.src.next.kind == 1 && x.next.src.next.sym == x.dst.sym: {
                    var j = x.next;
                    long c = j.cc & 0x1f;
                    bool equal = c is 1 or 2;
                    bool precise = (m.u32(m.T(0x850) + 0x394) & 0x80000000) != 0 && !Num.allowed(m, 3);
                    long wantOp = (equal ? 0x2a5 : 0x57) + (x.size == 4 ? 1 : 0);
                    if (x.op != wantOp) break;
                    if (precise) {
                        if (equal || ((j.cc & 0x20) != 0 ? c is 7 or 9 : c is 8 or 10)) break;
                    } else {
                        if (x.src.kind == 6 || x.src.kind == 8 && x.src.next.kind != 6) break;
                    }
                    x.op = 0x53d;
                    x.dst.phys = m.sy(0);
                    x.dst.sym.def = x;
                    j.op = 0x546;
                    j.src.next.phys = m.sy(0);
                    break;
                }
                case 0x32 when !x.dst.no && x.dst.kind == 1 && !x.dst.phys.no && x.dst.sym != x.dst.phys && x.dst.phys.@base.id == 0x161 && !x.src.no && x.src.kind != 7 && !x.next.no && x.next.op == 0xff && !x.next.src.no && !x.next.src.next.no && x.next.src.next.kind == 1 && x.next.src.next.sym == x.dst.sym: {
                    var j = x.next;
                    x.op = 0x53d;
                    x.dst.phys = m.sy(0);
                    x.dst.sym.def = x;
                    j.op = 0x546;
                    j.src.next.phys = m.sy(0);
                    break;
                }
                case 0x18: {
                    // Lift CALL (0x18 -> 0x545) when non-varargs, no stack args (<=4 args), and all register args have adjacent defining moves
                    long how = m.u8(x.p + 0x40);
                    bool open = (how & 0x40) != 0 || how == 0x1c;
                    long argBytes = m.u32(x.p + 0x48);
                    if (open || argBytes > 32) break;
                    var srcs = x.srcs().ToList();
                    if (srcs.Count < 2) break;
                    var rsp = srcs[^1];
                    if (!(rsp.kind == 1 && !rsp.phys.no && rsp.sym == rsp.phys && rsp.phys.id == 5)) break;
                    var regArgs = srcs.Skip(1).Take(srcs.Count - 2).ToList();
                    if (regArgs.Count * 8 != argBytes) break;
                    // Match each regArg to its defining instruction in order directly before x (D[0] is x.prev, D[1] is D[0].prev, ...)
                    var argDefs = new List<Tu>();
                    var cur = x.prev;
                    bool okArgs = true;
                    for (int i = 0; i < regArgs.Count; i++) {
                        var a = regArgs[i];
                        if (!(a.kind == 1 && !a.phys.no && a.sym != a.phys && a.sym.cls == 3)) { okArgs = false; break; }
                        if (cur.no || !cur.instr || cur.dst.no || cur.dst.kind != 1 || cur.dst.sym != a.sym || cur.src.no || !cur.src.next.no) { okArgs = false; break; }
                        if (cur.op != 0x510 && cur.op != L.move(cur.src)) { okArgs = false; break; }
                        argDefs.Add(cur);
                        cur = cur.prev;
                    }
                    if (!okArgs) break;
                    // Check return value copy y right after x
                    Tu retCopy = m.tu(0);
                    Sy retTmp = m.sy(0);
                    if (!x.dst.no && x.dst.kind == 1 && !x.dst.phys.no && x.dst.sym != x.dst.phys && x.dst.sym.cls == 3 &&
                        x.dst.phys.id is 1 or 0x140 or 0x90 or 0x70 or 0x68) {
                        var y = x.next;
                        if (y.no || !y.instr || y.dst.no || y.src.no || !y.src.next.no || y.src.kind != 1 || y.src.sym.@base != x.dst.sym.@base) break;
                        if (y.op != Lowering.by(y.dst.type, true)) break;
                        retCopy = y;
                        retTmp = x.dst.sym;
                    }
                    // Strip rsp source, scratch dsts (0x50b and physical 0x80)
                    x.drop(rsp);
                    foreach (var d in x.dsts().ToList()) {
                        if (d.kind == 0xa || d.kind == 1 && !d.phys.no && d.sym == d.phys && d.phys.id == 0x80) x.dropDst(d);
                    }
                    // Restore return dst from retCopy
                    if (!retCopy.no) {
                        var origDst = m.copy(retCopy.dst); origDst.fl &= ~0xc0L;
                        x.replaceDst(x.dst, origDst);
                        if (origDst.kind is 1 or 2 && origDst.sym.def == retCopy) origDst.sym.def = x;
                        retCopy.remove();
                        m.free(retTmp);
                    }
                    // Restore argDefs (re-link sym.def, clear phys, op = 0x50d ARG)
                    for (int i = 0; i < regArgs.Count; i++) {
                        var a = regArgs[i];
                        var d = argDefs[i];
                        a.phys = m.sy(0);
                        d.dst.phys = m.sy(0);
                        d.op = 0x50d;
                        a.sym.def = d;
                    }
                    x.op = 0x545;
                    break;
                }
                case 0x13b or 0x114 or 0x154 or 0x159 or 0x13c or 0x13d or 0x142 or 0x143 or 0x15e or 0x15f or 0x13e or 0x151 or 0x326 or 0x327 or 0x32a or 0x32b or 0x344 or 0x345: {
                    if (x.dst.no || x.src.no || !x.src.next.no || !x.dst.next.no) break;
                    // Reverse LoFinalLower turning MOV dst, &global/@func (kind 3 or 4, op!=0x4fc) into LEA (0x114), otherwise Legal.cs:52 wraps it in an extra MOV + LEA r, [r]
                    if (x.op == 0x114 && x.src.kind is 3 or 4 && x.src.op != 0x4fc) x.op = 0x13b;
                    // Lift RETURN (MOV physRetReg <- val -> 0x528) when dst is the exact physical return reg for x.type
                    if (x.dst.kind == 1 && !x.dst.phys.no && x.dst.sym == x.dst.phys) {
                        long k = x.cls, n = x.size;
                        var nx = x.next;
                        while (!nx.no && nx.kind is 0x19 or 0x1a or 0x16) nx = nx.next;
                        if (n > 0 && x.op == L.move(x.src) && !nx.no && (nx.op is 0x548 or 0x547 or 0x103 || nx.kind == 0x18)) {
                            long idx = k == 0xf ? 1 : k >= 0xc ? (n <= 16 ? 0x90 : 0x70) : k == 5 ? L.low(0x140, n).id : n switch { 8 => 1, 4 => 0x11, 2 => 0x21, 1 => 0x31, _ => 0 };
                            if (idx != 0 && x.dst.phys.id == idx) {
                                x.dropDst(x.dst);
                                x.op = 0x528;
                            }
                        }
                        break;
                    }
                    // Check if Lowering.assign would reproduce the exact same opcode
                    long want = x.op;
                    long op = L.move(x.src);
                    if (!(x.dst.kind is 5 or 6 && x.src.kind is 5 or 6 && number(x.type)) && op != 0x114 && L.move(x.dst) != op) op = Lowering.by(x.type, false);
                    if (op == want) x.op = 0x510;
                    break;
                }
            }
        }
    }
}

/// <summary>dop2_Codegen 100971a0 backwards: FormalParamsBack + remove 0x595/0x597 pragmas + LowerBack, verified against dop2_Codegen.run.</summary>
public static class CodegenBack {
    public const long at = 0x100971a0;
    public const string until = "dop2_Codegen:leave";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => dop2_Codegen.check(a, b);
    public static void run(Mem m) { dop2_Codegen.run(m); back(m); dop2_Codegen.run(m); }

    public static void back(Mem m) {
        FormalParamsBack.back(m);
        foreach (var x in m.list().Where(x => x.kind == 0x16 && x.op is 0x595 or 0x597).ToList()) x.remove();
        LowerBack.back(m);
    }
}

/// <summary>Steps 0..1 of ToBytes backwards (dop2_Codegen + dop2_PostLowerPreRegAllocGlobalOpts = ListBeforeRegisters).</summary>
public static class BeforeRegistersBack {
    public const long at = 0x100971a0;
    public const string until = "dop2_GlobalRegAlloc";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => ListBeforeRegisters.check(a, b);
    public static void run(Mem m) {
        ToBytes.from(m, 0, 2);
        PeepsBack.back(m);
        CodegenBack.back(m);
        ToBytes.from(m, 0, 2);
    }
}
