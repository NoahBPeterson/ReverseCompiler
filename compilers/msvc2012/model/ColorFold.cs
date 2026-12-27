using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Putting a definition back into the instructions that read it: the questions of ch16 16.20-16.24 and the change itself (16.25). u = the instruction that reads, d = the definition, v = the symbol of the lifetime</summary>
public static class Fold {
    const int REG = 1, SYM = 2, DATA = 3, CODE = 4, EA = 5, MEM = 6, CONST = 7; const long MOV = 0x13b, LEA = 0x114, CMP = 0x32;
    public const long NEVER = 0x7fffffff;
    static bool small(long n) => n is >= -0x80 and <= 0x7f; static bool int32(long n) => n is >= int.MinValue and <= int.MaxValue; static long bytes(Tu x) => x.type & 0xfff; static bool speed(Mem m) => m.u8(m.tls + 0xdd08) != 0;
    static bool own(Tu o, Sy v) => o.kind == REG && o.sym.@base == v; static long dope(Tu x) => x.m.glob(0x10009fd8 + x.op * 8); static bool address(Tu o) => o.kind is EA or MEM; static bool touches(Tu o) => o.kind is SYM or EA or MEM;
    static Tu read(Tu u, Sy v) => u.srcs().FirstOrDefault(o => o.kind is REG or SYM && o.sym.@base == v, v.m.tu(0));
    static Tu place(Tu x) { var o = x.srcs().FirstOrDefault(address, x.m.tu(0)); return !o.no ? o : address(x.dst) ? x.dst : x.m.tu(0); }

    /// <summary>NColMdIsFoldableDef 10066310 (16.20): a constant, an address, a memory operand or an address calculation of 8 bytes</summary>
    public static bool def(Tu d) => d.op switch {
        LEA => d.src.kind == EA && bytes(d) == 8, MOV or 0x13c or 0x13d or 0x142 or 0x326 or 0x327 or 0x32a => d.src.kind != REG, 0x154 or 0x159 or 0x33e or 0x342 => d.src.kind != REG && bytes(d) < 16, _ => false
    };

    /// <summary>NColCanRecalc 1009ae10 (16.21): would the definition give the same value anywhere in the lifetime? t = 0: all definitions, else this one</summary>
    public static bool again(Life L, long t) {
        var m = L.m; var D = L.defs; var d = Life.at(m, t != 0 ? t : D[0]);
        if (t == 0 && D.Count > 1) { if (d.srcs().Count() != 1 || d.src.kind is not (DATA or CODE or CONST)) return false; if (D.Skip(1).Any(u => !new Expr(m).same(d, Life.at(m, u)))) return false; }
        if (d.dsts().Count() != 1) return false; if (d.effect(true) && !(D.Count == 1 && L.uses is { Count: 1 } U && U[0] == D[0] + 1)) return false;
        if (D.Count > 1 && d.dst.kind == REG && d.dst.size != L.sym.size) return false; var mem = m.tu(0); if (t == 0) t = D[0];
        foreach (var s in d.srcs()) switch (s.kind) {
                case REG:
                    if (!s.phys.no) return false; var X = Life.of(s); if (NColBuildInfo.chain(m, X.p + 8).Any(r => NColBuildInfo.chain(m, r + 0x20).Any(l => m.u32(l + 0x14) == t && (m.u32(l + 0x1c) & 4) != 0)) || X.written(L, 0, false)) return false; break;
                case DATA or CODE or EA or CONST: break;
                case SYM or MEM: if (!mem.no) return false; mem = s; if (once(s)) return false; break;
                default: return false;
            }
        return mem.no || !changed(mem, L, m.sy(0));
    }

    /// <summary>MscAvoidGlobalRefetching 1009b080: with /kernel a place may be read only where the source reads it</summary>
    public static bool once(Tu o) => (o.m.u32(o.m.T(0x850) + 0x398) & 0x4000) != 0 && (o.kind == MEM ? true : throw new NotImplementedException("MscAvoidGlobalRefetching: /kernel"));
    /// <summary>NColMemOprModifiedInLife 100dd150: may the place be written while L lives? A copy of `store` into exactly this place does not count</summary>
    public static bool changed(Tu o, Life L, Sy store) {
        var m = o.m; foreach (var r in L.life) for (long t = r[0]; t <= r[1]; t++) {
                var x = Life.at(m, t); if (!x.instr) continue;
                foreach (var d in x.dsts()) {
                    if (o.meets(d)) { if (o.kind == SYM && !store.no && Grg.copy(x) && x.src.kind == REG && x.src.sym == store && x.dst.cmp(o) == 0) continue; return true; }
                    if (o.kind != SYM || d.kind != REG || !d.phys.no) continue; long l = Life.of(d).p, home = m.u32(l + 0x30); if (home == 0) continue; var h = m.tu(home).sym;
                    if (h.@base == o.sym.@base && (h == o.sym || Grg.over(h, o.sym)) && m.u32(l + 0x20) is var w && w != 0 && m.has(w, t)) { m.hit("a store will be put there"); return true; }
                }
            }
        return false;
    }

    /// <summary>NColCanReplaceCandWithImmed 100caee0 (16.23): may a constant stand there?</summary>
    public static bool constant(Tu u, Sy v) {
        if (u.op is <= 0 or > 0x4f4 || Grg.K(u.type) == 5 || u.kind == 0xe || never(u.op) || (u.m.glob(0x10009fdc + u.op * 8) & 1) != 0) return false; Tu a = u.src, b = a.no ? a : a.next;
        if (u.op is CMP or 0x2a4 && !a.no && own(a, v) || u.op is 0x289 or 0x28b && !b.no && own(b, v)) return false; return !u.srcs().Concat(u.dsts()).Any(o => own(o, v) && (o.fl & 0x80) != 0);
    }
    static bool never(long op) => op is 8 or 9 or >= 0xf and <= 0x15 or >= 0x22 and <= 0x31 or 0x54 or 0x56 or >= 0x5a and <= 0x6f or 0x76 or >= 0xee and <= 0xf1 or >= 0xf3 and <= 0xf6 or 0x10d or >= 0x110 and <= 0x113 or 0x121 or 0x122 or 0x126 or 0x12c or 0x13a or >= 0x13c and <= 0x13f or 0x145 or 0x148
        or 0x14d or 0x151 or 0x154 or >= 0x156 and <= 0x159 or >= 0x15b and <= 0x163 or 0x168 or 0x1c8 or 0x220 or 0x221 or >= 0x223 and <= 0x229 or >= 0x22d and <= 0x230 or >= 0x254 and <= 0x256 or 0x2b2 or >= 0x2bd and <= 0x2c1 or 0x2cd or 0x2ce or 0x2e6 or 0x2e7 or >= 0x2ed and <= 0x2f0 or 0x2ff or 0x300
        or >= 0x30d and <= 0x30f or >= 0x315 and <= 0x317 or >= 0x31a and <= 0x31d or >= 0x326 and <= 0x32b or 0x33c or >= 0x33e and <= 0x343 or 0x370 or 0x371 or 0x373 or >= 0x381 and <= 0x384 or 0x415 or 0x416 or 0x46f or 0x470 or >= 0x472 and <= 0x47b or >= 0x47d and <= 0x485 or 0x4c2 or 0x4c3
        or 0x4cb or 0x4cc or >= 0x4ce and <= 0x4d2 or 0x4e1 or 0x4ea or 0x4eb or >= 0x4ed and <= 0x4ef;

    /// <summary>NColMdCanReplaceCandWithMem 100cb900 (16.24): may the operand be a place in memory?</summary>
    public static bool memory(Tu u, Sy v) {
        var m = u.m; Tu p = read(u, v), d = u.dst, a = u.src, b = a.no ? a : a.next; bool whole(Tu o) => Grg.K(o.type) is >= 1 and <= 4;
        if (p.no) { if (d.no || !own(d, v) || Grg.K(d.type) == 5 && u.op is not (0x154 or 0x159)) return false; p = d; }
        else { if ((p.fl & 0x80) != 0) return false; for (var o = p.next; !o.no; o = o.next) if (own(o, v)) return false; if (!d.no && own(d, v) && (p != a || (dope(u) & 0x40) == 0 || Grg.vector(p.type))) return false; }
        if (u.op is < 4 or >= 0x590) return common(); int kind = (int)m.u8(m.at(0x100cbcc8) + u.op);
        switch (kind) {
            case 0: return p == b;
            case 1: return p != d && !(!d.no && own(d, v));
            case 2: return false;
            case 3 or 4: return !(kind == 3 && b.kind != CONST) && p != b && !touches(b);
            case 5: return p == a;
            case 6: if (p == a) return false; break;
            case 7: return true;
            case 8: return p != a && p != d;
            case 9: if (p == a && own(d, v) || a.kind is DATA or CODE || bytes(u) == 8 && a.kind == CONST && !int32(m.i64(a.p + 0x28))) return false; break;
            case 10: if (p == a && d.kind == REG && whole(d) || p == d && a.kind == REG && whole(a) || p == d && bytes(u) > 8) return false; break;
            case 11: if (p == a && own(d, v)) return false; break;
            case 12: return p == d;
            default:
                bool pair(Tu one) { var two = one.next; return p == one && two.kind == REG || p == two && one.kind == REG; }           // of two operands one may lie in memory when the other is a register
                if (u.op == 0x475) return p == d && a.size == 32; if (u.op is >= 0x44c and <= 0x457) return pair(a); if (u.op is >= 0x41c and <= 0x431 or 0x43a or 0x43b) return pair(b);
                if (u.op is 0x32b or 0x33e or 0x342 or 0x344 or 0x345 or >= 0x4f5 || (dope(u) & 0x4000000) == 0) break; m.hit("AVX: one source may lie in memory");
                return p == (unchecked((sbyte)m.u8(m.at(0x1000db60) + u.op)) == 2 ? a : (m.glob(0x10009fdc + u.op * 8) & 0x80) != 0 ? b.next : b);
        }
        return common();
        bool common() { if ((dope(u) & 0x800) == 0) return p == b ? !touches(a) : b.no || !touches(b); return p == d ? !touches(a) : !touches(d) && p != b; }
    }
    /// <summary>NColMdCanReplaceCandWithMemWithAlignment 100cb8d0</summary>
    public static bool memory(Tu u, Sy v, long align) => memory(u, v) && Grg.fits(u.op, v, unchecked((sbyte)u.m.u8(u.m.at(0x1000db60) + u.op)), align);

    /// <summary>MdmOprEncodeCost 10253610: the bytes behind the ModRM byte</summary>
    public static long encode(Tu o) {
        if (o.kind is SYM or DATA) return o.sym.cls is >= 3 and <= 6 ? 2 : 3; if (o.index.no && o.op != 0x500) return o.disp == 0 ? 0 : small(o.disp) ? 1 : 4;
        return !o.msym.no ? o.op == 0x500 ? 2 : 5 : o.disp == 0 ? 1 : small(o.disp) ? 2 : 5;
    }
    /// <summary>MdmDefCost 1019bc00: what the definition itself costs</summary>
    public static long price(Tu d) { if (speed(d.m)) return 1; var s = d.src; return d.op == LEA ? 2 + encode(place(d)) : s.kind == CONST ? d.m.i64(s.p + 0x28) == 0 ? 2 : bytes(d) + 1 : s.kind is DATA or CODE ? 9 : 2 + encode(s); }

    /// <summary>NColMdNoFoldBenefit 100cb140 (16.22): what does it cost to put the definition into this instruction? NEVER = not possible</summary>
    public static long cost(Tu u, Tu d, Sy v, bool fewer) {
        var m = u.m; Tu s = d.src, p = read(u, v), to = u.dst; bool fast = speed(m); bool reg(Tu o) => !o.no && o.kind == REG;
        if (d.op == LEA) return address(u, place(d), v, fewer);
        if (s.kind == CONST) {
            long n = m.i64(s.p + 0x28); if (s.size > 4 && !int32(n) || !constant(u, v)) return NEVER; if (bytes(d) != 2 && !p.no && p.size == 2 && (m.u32(m.T(0x850) + 0x398) & 0x40) == 0) return NEVER;
            if (fast) return n == 0 && u.op == MOV && bytes(u) is 4 or 8 && !reg(to) ? 1 : 0; if (n == 0) return u.op == MOV ? reg(to) ? 0 : 1 : u.op == CMP ? reg(u.src) ? 0 : 1 : 1; return u.op == MOV ? bytes(u) - 1 : small(n) ? 1 : bytes(u);
        }
        if (s.kind is DATA or CODE) {
            if (s.kind == DATA && !p.no && (p.fl & 0x80) != 0) { var M = place(u); if (M.no) M = to; return M.kind == MEM && M.op == 0x4fe && M.msym.no && M.disp >= 0 ? 0 : NEVER; }
            if (u.op != MOV || bytes(u) != 8 || u.src.kind != REG || u.src.sym != v || to.kind != REG) return NEVER; if (!fast) return 4;
            bool pure = !to.phys.no && to.phys.cls == 1; long fe = m.u32(s.sym.p + 4); return pure || s.kind == CODE || fe != 0 && (m.u32(fe + 0x20) & 0x400) != 0 ? 0 : 1;
        }
        if (Grg.known(s) is { } bits) { if (!memory(u, v, s.sym.align)) return NEVER; if (bits == (0, 0)) return Grg.copy(u) ? 0 : 5; return fast ? 1 : 4; }
        if ((s.kind == MEM || Grg.vector(u.src.type)) && u.src.size > s.size) return NEVER;
        if (!memory(u, v, s.kind == SYM ? s.sym.align : s.op == 0x504 || s.@base.no || s.@base.kind == CONST ? 1 : m.u8(s.p + 0x3c))) return NEVER; if (s.kind == SYM && s.sym.@base.size < v.size) return NEVER;
        return fast ? 1 : encode(s) + (u.op == CMP && other(u, p) is { no: false } c && c.kind == CONST && m.i64(c.p + 0x28) == 0 ? 1 : 0);
    }
    /// <summary>part E: an address calculation goes into the address operands of its users only</summary>
    static long address(Tu u, Tu A, Sy v, bool fewer) {
        var m = u.m; var L = u.srcs().Where(o => own(o, v) && o.phys.no).ToList(); if (L.Any(o => (o.fl & 0x80) == 0)) return NEVER; bool mine(Tu o) => !o.no && L.Any(l => l == o); var M = u.srcs().FirstOrDefault(o => address(o) && (mine(o.@base) || mine(o.index)), u.dst);
        long n = (mine(M.@base) ? 1 : 0) + (mine(M.index) ? 1 : 0); if (n == 2 && (A.scale != 0 || !A.msym.no)) return NEVER; int k = (A.@base.no ? 0 : 1) + (A.index.no ? 0 : 1) + (A.op == 0x500 ? 1 : 0); long r = (M.@base.no ? 0 : 1) + (M.index.no ? 0 : 1) - n + (M.op == 0x500 ? 1 : 0);
        if (mine(M.index) && M.scale != 0 && (k > 1 || !A.msym.no)) return NEVER; int f = fewer && (m.u32(m.func + 0xe4) & 0x80) == 0 && m.T(0x1073c) != 1 ? 1 : 0; if (f + r + k * n > 2) return NEVER;
        if (A.scale != 0 && M.scale != 0 || !A.msym.no && !M.msym.no || !int32(A.disp + M.disp)) return NEVER; if (speed(m)) return 0; long q = k - 1, a = A.disp, o = M.disp;
        if (!A.msym.no && A.op != 0x500) return q + (o == 0 ? 4 : small(o) ? 3 : 0); return a == 0 ? q : o == 0 ? q + (small(a) ? 1 : 4) : !small(o) || small(a + o) ? q : q + 3;
    }
    /// <summary>NColInstrContainsImmed 102222b0: another source that is a constant, itself or through a register that is set once</summary>
    public static Tu other(Tu u, Tu p) {
        var m = u.m; foreach (var o in u.srcs()) {
            if (o == p) continue; if (o.kind == CONST) return o; if (o.kind == REG && (o.fl & 0x80) == 0 && o.phys.no && Life.of(o).defs is { Count: 1 } D && Life.at(m, D[0]).src is { no: false } s && s.kind is CONST or DATA or CODE) return s;
        }
        return m.tu(0);
    }

    /// <summary>NColMdFoldDef 100990f0 (16.25): the definition takes the place of operand o of x</summary>
    public static void into(Tu x, Tu o, Tu d) {
        var m = x.m; Tu s = d.src;
        if (d.op == LEA) {
            var M = x.srcs().Concat(x.dsts()).First(a => address(a) && (a.@base == o || a.index == o)); o.fl &= ~0x80L; x.drop(o); Tu enter(Tu r) { var c = m.copy(r); c.fl = c.fl & ~0x40L | 0x80; return c; }
            if (s.@base.no) { if (M.@base == o) M.@base = m.tu(0); }
            else { var c = enter(s.@base); if (M.@base == o) M.@base = c; else { if (M.scale != 0) M.disp = unchecked((int)(M.disp + ((1L << (int)M.scale) - 1) * s.disp)); M.index = c; } x.append(c); m.volatilize(x); }
            if (!s.index.no) { if (!M.index.no && M.index != o) M.@base = M.index; var c = enter(s.index); M.index = c; x.append(c); M.fl = M.fl & ~0xfL | s.fl & 0xf; m.volatilize(x); }
            M.disp = unchecked((int)(M.disp + s.disp)); if (!s.msym.no) M.msym = s.msym; M.op = !M.@base.no ? M.index.no ? 0x4fe : 0x4ff : !M.msym.no && M.msym.cls is >= 3 and <= 6 ? 0x500 : 0x501; return;
        }
        if (s.kind is CONST or DATA or CODE) {
            if ((o.fl & 0x80) == 0) { if (Grg.K(o.type) is 6 or 7) o.type = 0x1000 | o.type & 0xfff; x.replace(o, s.kind == CONST ? m.num(o.type, m.i64(s.p + 0x28)) : m.copy(s)); return; }
            var M = x.srcs().FirstOrDefault(a => a.kind == MEM, x.dst); m.hit("an address becomes a named place"); var v = m.part(s.sym, M.disp, M.type, M.size); var n = m.make(SYM, v.cls is >= 3 and <= 6 ? 0x4fc : 0x4fd, v.type); n.sym = v; n.fl |= M.fl & 0x100; if (M == x.dst) x.replaceDst(M, n); else x.replace(M, n); return;
        }
        long off = o.sym.off, type = o.type; var y = x.replace(o, s); if (y.size == (type & 0xfff)) return; m.hit("memory of another size"); y.type = type; if (y.kind == SYM) y.sym = m.part(y.sym, off, type, type & 0xfff); else y.disp += off;
    }
}

public static class NColMdIsFoldableDef { public static long run(Mem m) => Fold.def(m.tu(m.arg[0])) ? 1 : 0; }
public static class NColCanRecalc { public static long run(Mem m) => Fold.again(new(m, m.arg[0]), m.arg[1]) ? 1 : 0; }
public static class NColMemOprModifiedInLife { public static long run(Mem m) => Fold.changed(m.tu(m.arg[0]), new(m, m.arg[1]), m.sy(m.arg[2])) ? 1 : 0; }
public static class NColCanReplaceCandWithImmed { public static long run(Mem m) => Fold.constant(m.tu(m.arg[0]), m.sy(m.arg[1])) ? 1 : 0; }
public static class NColMdCanReplaceCandWithMem { public static long run(Mem m) => Fold.memory(m.tu(m.arg[0]), m.sy(m.arg[1])) ? 1 : 0; }
public static class NColMdNoFoldBenefit { public static long run(Mem m) => Fold.cost(m.tu(m.arg[0]), m.tu(m.arg[1]), m.sy(m.arg[2]), (m.arg[3] & 0xff) != 0); }
public static class MdmDefCost { public static long run(Mem m) => Fold.price(m.tu(m.arg[0])); }
public static class MdmOprEncodeCost { public static long run(Mem m) => Fold.encode(m.tu(m.arg[0])); }

/// <summary>NColFoldTooCheap 10066040 (16.26): an address calculation that every user can do itself goes into all of them. Constants, addresses and places in memory wait until their turn comes</summary>
public static class NColFoldTooCheap {
    public static IEnumerable<string> check(Mem a, Mem b) => Life.compare(a, b);
    public static void run(Mem m) {
        long M = m.arg[0]; bool fewer = m.u8(m.tls + 0xdd08) != 0;
        for (long i = 1; i <= M; i++) {
            var L = Life.of(m, i); var D = L.defs; if (D.Count == 0) continue; var d = Life.at(m, D[0]); if (!Fold.def(d) || D.Skip(1).Any(t => !new Expr(m).same(d, Life.at(m, t))) || !Fold.again(L, D[0])) continue;
            if (d.srcs().Any(o => o.kind == 6)) continue; var R = d.srcs().Where(o => o.kind == 1).Select(Life.of).ToList(); if (R.Count == 0) continue; var v = L.sym; var U = L.uses;
            if (U.Any(u => Fold.cost(Life.at(m, u), d, v, fewer) == Fold.NEVER)) { m.hit("an address calculation stays"); continue; } m.hit("an address calculation goes into its users");
            foreach (long u in U) { var x = Life.at(m, u); Fold.into(x, x.srcs().First(o => o.kind == 1 && o.phys.no && o.sym.@base == v), d); foreach (var X in R) { X.add(0x18, [u]); X.add(0x1c, [u]); if (X.last < u) X.last = u; } }
            foreach (var X in R) X.also(L); foreach (long t in D) { foreach (var X in R) X.unuse(t); Life.drop(m, t, false); }
            for (long f = 0; f < NColDoLiveness.LIFE; f += 4) m.w32(L.p + f, 0);
        }
    }
}
