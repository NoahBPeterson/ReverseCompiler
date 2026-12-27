using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>MscPreLowerPeeps 10097a90: three patterns are joined in front of the lowering, because the processor has one instruction for them</summary>
public static class MscPreLowerPeeps {
    const long COPY = 0x510, OBJECT = 0x525, SELECT = 0x552, INTRINSIC = 0x553, ADD = 0x52c, LEA = 0x114, ADC = 2, FLAGS = 0x89e4;
    static bool single(Tu a) => !a.no && a.kind is 1 or 2 && !a.sym.def.no; static bool adds(Tu x) => x.op is ADD or 3;
    /// <summary>FindSrcSym 10060880: the first operand that shares bytes with the variable</summary>
    static Tu? reads(Tu x, Sy v) => x.srcs().FirstOrDefault(o => o.kind is 1 or 2 && (o.sym == v || o.sym.@base == v.@base && o.sym.off < v.off + v.size && v.off < o.sym.off + o.sym.size));
    /// <summary>LoTrulySmallMB 10046470: an object that fits a register</summary>
    static bool small(long type) => (type >> 12 & 0x1f) is 6 or 7 && (type & 0xfff) is 1 or 2 or 4 or 8;
    public static void run(Mem m) {
        bool fast = m.T(0xdcf4) != 0; var last = m.last; Tu next; for (var x = m.first.next; !x.no && x != last; x = next) {
            next = x.next; if (!x.instr) continue;
            if (x.op == OBJECT) {
                var s = x.src; if (small(x.type) || !single(s) || (s.type >> 12 & 0x1f) is not (6 or 7)) continue; var d = s.sym.def; if (d.op != OBJECT || (d.src.fl & 0x100) != 0) continue; m.hit("peep: a struct is copied once"); x.replace(s, d.src); d.remove();
            } else if (x.op == SELECT && fast) carry(m, x, ref next);
            else if (x.op == INTRINSIC && fast) {
                long n = m.u16(x.p + 0x48); if (!single(x.dst)) continue; var r = x.user(); if (n is 0x345 or 0x346 or 0x69a or 0x69e && flips(m, x, n)) { next = x; continue; }
                if (r.op == 0x53d && (m.glob(0x102faf5c + n * 12) & 8) != 0 && r.src.next is { kind: 7, val: 0 or 1 } && single(r.dst) && r.user() is { op: 0x546 or SELECT } u && (u.op == SELECT ? m.u8(u.p + 0x3c) : u.cc & 0x1f) is 1 or 2) xmm(m, x, r, u);
            }
        }
    }
    /// <summary>CgiXmmCmpPeep 101a93e0: a jump or a choice on the 0 or 1 of a vector comparison takes the flags of the comparison itself; the comparison is lowered at once</summary>
    static void xmm(Mem m, Tu x, Tu r, Tu u) {
        long cc = System.Array.IndexOf(Peeps.ENCODE, m.glob(0x102faf60 + m.u16(x.p + 0x48) * 12) - 0x22, 1), asked = u.op == SELECT ? m.u8(u.p + 0x3c) : u.cc & 0x1f, k = r.src.next.val; bool inverted = asked == 2 ? k == 1 : k == 0;
        m.hit("peep: the flags of a vector comparison are used directly" + (inverted ? ", inverted" : "") + (u.op == SELECT ? ", choice" : ", jump")); var L = new Lowering(m); L.change(u, inverted ? Peeps.INVERSE[cc] : cc);
        long F = m.T(0x113f4) + FLAGS; var d = x.replaceDst(x.dst, r.dst); m.w32(d.p + 0x28, F); m.w32((u.op == SELECT ? u.src : u.src.next).p + 0x28, F); r.remove(); d.sym.def = x; L.intrinsic(x);
    }
    /// <summary>MscLockXorPeep 101a9410, 102ab46c: `_InterlockedXor(p, v) == v` asks whether the new value is 0, and the xor's own flags tell that</summary>
    static bool flips(Mem m, Tu x, long n) {
        var r = x.user(out var by); if (r.no) return false; Tu? copy = null; if (r.op == COPY) { copy = r; if (!single(r.dst)) return false; r = copy.user(out by); if (r.no) return false; }
        if (r.op != 0x53d || (by.fl & 0x80) != 0) return false; var o = r.src == by ? by.next : r.src; Tu made(Tu a) => a.sym.def.src;
        if (o.cmp(made(x.src)) != 0 && o.cmp(made(x.src.next)) != 0) return false;
        var u = r.user(); if (u.no || u.op != SELECT && !(u.kind == 0x11 && (m.u32(u.p + 0x3c) != 0 || u.op == 0x54d || u.op is >= 0x5bc and <= 0x71c and not (0x627 or 0x63f or 0x6ae or 0x6af)))) return false;
        if ((u.op == SELECT ? m.u8(u.p + 0x3c) : u.cc & 0x1f) is not (1 or 2)) return false;
        for (var y = x; y != u.next; y = y.next) if (y.kind == 0x19 || y.instr && y.dsts().Any(d => d.meets(o))) return false;
        if (copy is not null && Tails.killed(copy.next, u, by)) return false;
        m.hit("peep: the flags of a locked xor" + (copy is null ? "" : ", through a copy")); m.w16(x.p + 0x48, n switch { 0x345 => 0x61c, 0x346 => 0x61d, 0x69a => 0x6a2, _ => 0x6a3 }); long T = m.glob(0x103e817c);
        m.retype(x.dst, 0, T); r.type = T; r.replace(r.src.next, m.num(T, 0)); r.replace(r.src, x.dst); copy?.remove(); return true;
    }
    /// <summary>MscAddWithCarry 101a2330, 102aa29f: `(a unsigned-less b) + x + y` takes the carry of the comparison into the addition</summary>
    static void carry(Mem m, Tu x, ref Tu next) {
        if (!single(x.dst)) return; var t = x.dst.sym; var f = x.src; var c = f.sym.def; long cc = m.u8(x.p + 0x3c); var a = f.next; var b = a.next; if (c.cls != 2 || a.kind != 7 || b.kind != 7 || !(cc == 3 && a.val == 1 && b.val == 0 || cc == 6 && a.val == 0 && b.val == 1)) return;
        Tu? A = null; var U = x.next; for (; !U.no; U = U.next) { if (!U.instr) continue; if (reads(U, t) is not null) break; if (A is null && adds(U)) A = U; }
        if (U.no || !adds(U) && U.op != LEA || A is not null && !(single(A.dst) && reads(U, A.dst.sym) is not null) || U.op == LEA && !(U.src.op == 0x4ff && (U.src.fl & 0xf) == 0 && U.src.disp == 0)) return;
        A ??= U; x.drop(f); new Lowering(m).adjacent(A, c); long F = m.T(0x113f4) + FLAGS; f = m.copy(f); m.w32(f.p + 0x28, F); m.w32(c.dst.p + 0x28, F); long old = A.op; A.op = ADC;
        if (A != U) { m.hit("peep: add with carry, the addition before"); var y = m.ins(COPY, U.type, U.dst, U, A.dst); if (single(y.dst)) y.dst.sym.def = y; U.remove(); A.append(f); }
        else {
            var N = U.next; if (!N.no && old != LEA && adds(N) && single(U.dst) && reads(N, U.dst.sym) is { } o) { m.hit("peep: add with carry, the addition behind"); var r = reads(U, t)!; var w = U.src; if (w == r) w = w.next; N.append(f); N.replace(o, w); N.op = ADC; U.remove(); next = N; }
            else {
                m.hit("peep: add with carry of nothing"); A.append(f); var s = U.src; var r = reads(U, t)!; if (s.kind == 5) { var w = s.@base; if (w == r) w = s.index; U.replace(s, w); var z = m.use(m.num(U.type, 0)); z.next = U.src; U.src = z; } else U.replace(r, m.num(U.type, 0)); if (U.src.kind == 7) U.swap();
            }
        }
        x.remove();
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoLowerTuple.check(a, b);
}

/// <summary>which parameters does the function read? The answer stands in the front end's record (+0x20, bit 0x100)</summary>
public static class Parameters {
    const long KEEP = 0x577, INNER = 0x579, READ = 0x100; static Sy named(Tu o) => o.kind is 1 or 2 or 3 ? o.sym : o.kind is 5 or 6 ? o.msym : o.m.sy(0); static long record(Sy v) => v.m.u32(v.@base.p + 4) + 0x20;
    /// <summary>MscTrackParameterAndFunctionUsage 100975f0: a target of the mark 0x577 is no use; functions inside (0x579) are searched too</summary>
    public static void track(Mem m) {
        m.w32(m.tls + 0xf5e0, 0); if ((m.u32(m.func + 0xe4) & 0x80000) == 0 && m.T(0xdcf4) != 0) { var e = m.first; while (e.kind != 0x17) e = e.next; for (var o = m.tu(m.u32(e.p + 0x2c)); !o.no; o = o.next) { var v = o.sym.@base; if ((v.b9 & 2) == 0 && (v.ba & 0x10) == 0) m.w32(record(v), m.u32(record(v)) & ~READ); } }
        walk(m, m.func); if (m.T(0xf5e0) != 0) clean(m);
    }
    static void walk(Mem m, long f) {
        for (var x = m.tu(m.u32(m.u32(m.u32(f + 8)) + 0x1c)); !x.no; x = x.next) {
            if ((x.bd & 1) == 0 || x.kind == 0x17) continue; if (x.op == INNER) walk(m, m.u32(m.u32(m.u32(x.p + 0x3c) + 4) + 0x34));
            foreach (var o in x.srcs()) mark(o, false); foreach (var o in x.dsts()) mark(o, x.op == KEEP);
        }
    }
    static void mark(Tu o, bool dead) { var v = named(o); var m = o.m; if (v.no || v.@base.cls != 5) return; if (dead) m.w32(m.tls + 0xf5e0, 1); else m.w32(record(v), m.u32(record(v)) | READ); }
    /// <summary>MscCleanupParameterAppearances 101975c0: the marks forget parameters nobody reads; an empty mark goes, whoever made it</summary>
    static void clean(Mem m) {
        foreach (var x in m.list().Where(x => x.op == KEEP && x.src.no).ToList()) {
            foreach (var o in x.dsts().Where(o => o.kind is >= 1 and <= 3).ToList()) if (!o.sym.no && o.sym.@base.cls == 5 && (m.u32(record(o.sym)) & READ) == 0) { m.hit("codegen: a mark forgets a parameter nobody reads"); x.dropDst(o); }
            if (x.dst.no) { m.hit("codegen: an empty mark goes"); x.remove(); }
        }
    }
}

/// <summary>FgInsertPragmas 100979b0: the marks for the end of the prologue and the start of the epilogue</summary>
public static class FgInsertPragmas {
    public static void run(Mem m) {
        Tu mark(long op) { var x = m.make(0x16, op, 0); x.line = 0; return x; } var entry = m.list().First(x => x.kind == 0x17); mark(0x595).after(entry); var exit = m.list().Last(x => x.kind == 0x18); mark(0x597).before(exit);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => LoLowerTuple.check(a, b);
}

/// <summary>LoProcessFormalParams 100645c0: every one of the first four parameters is copied out of its register in front of the end of the prologue, the last one first; a mark behind the ENTRY names the registers</summary>
public static class LoProcessFormalParams {
    static readonly int[] WHOLE = [2, 3, 9, 0xa], REAL = [0x140, 0x141, 0x142, 0x143];
    public static void run(Mem m) {
        long f = m.func, fe = m.u32(f); var L = new Lowering(m); var entry = m.list().First(x => x.kind == 0x17);
        if (m.u32(f + 4) != 0) { var v = L.user(m.u32(f + 4)); if (v.no) throw new NotImplementedException("SymMakeUserVar of a new symbol"); m.hit("parameters: the place for the result comes first"); var s = m.make(2, 0x4fc, m.T(0xdca0)); s.sym = v; s.fl |= 0x40; s.next = m.tu(m.u32(entry.p + 0x2c)); m.w32(entry.p + 0x2c, s.p); }
        if ((m.u32(fe + 0x20) & 0x400) != 0) return; m.w32(m.tls + 0xdd18, (m.u32(fe + 0x20) & 2 | 4) * 2); long home = 8; int n = 0;
        var end = entry; while (end.op is not (0x595 or 0x596)) end = end.next; end = end.prev; Tu? named = null;
        for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no && n < 4; p = p.next) {
            var R = L.low(p.cls == 5 ? REAL[n] : WHOLE[n], p.size); n++; if (m.T(0xdcf4) == 0 || m.T(0x116b8) != 0) throw new NotImplementedException("LoAllocFormalArgReg: a home place on the stack");
            var r = m.reg(p.type, m.temp(p.type)); r.phys = R; m.line = entry.line; var y = m.ins(Lowering.by(p.type, true), p.type, p, m.tu(0), r); y.after(end); y.line = entry.line; if (named is null) { named = m.make(0x14, 0x577, m.glob(0x103fa7b8)); named.bd = 1; named.line = 0; } named.appendDst(m.copy(r)); home += 8;
        }
        if (named is not null) named.after(entry); for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) {          // datalloc 100649a0: the home places
            long s = m.u32(p.sym.@base.p + 4); if (s == 0 || (m.u32(s + 0x20) & 0x800) != 0) continue; m.w32(s + 0x18, m.T(0xdd18)); m.w32(s + 0x20, m.u32(s + 0x20) | 0x800); m.w32(m.tls + 0xdd18, m.T(0xdd18) + (m.u32(s + 0x1c) + 7 & ~7L));
        }
        m.w32(m.tls + 0x116bc, n); m.w32(m.tls + 0x116c0, home); m.w32(m.tls + 0x116c4, n);
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (var s in LoLowerTuple.check(a, b)) yield return s; foreach (long o in new[] { 0xdd18L, 0x116c0, 0x116c4 }) if (a.T(o) != b.T(o)) yield return $"T+{o:x}: model {a.T(o):x}, real {b.T(o):x}";
    }
}

/// <summary>FgReturnValueMerge 1019d8f0, only for size: two ways out that calculate their results in the same way share the calculation</summary>
public static class FgReturnValueMerge {
    const long GOTO = 0x547; public static IEnumerable<string> check(Mem a, Mem b) => LoLowerTuple.check(a, b);
    public static void run(Mem m) {
        if (m.T(0xdd08) != 0) return; long fe = m.u32(m.func), k = m.u8(fe + 0x3b) & 0x1f, n = m.u16(fe + 0x44) & 0xfff; if (k is 6 or 7 && n is not (1 or 2 or 4 or 8)) return;
        var l = m.last.prev; while (true) { l = l.prev; if (l.no || l.instr) return; if (l.kind == 0x1a) break; } if (m.u32(l.p + 0x30) == 0) return;
        static Tu instr(Tu x) { do x = x.prev; while (!x.no && !x.instr); return x; }
        var r = instr(l); if (r.kind == 0xf) { m.hit("return: the last way jumps to the end like the others"); m.line = r.line; m.jump(l, r); }
        m.w32(m.tls + 0xdd38, 0); m.w32(m.tls + 0xdd3c, 1); try { ways(m, l); } finally { m.w32(m.tls + 0xdd38, 1); m.w32(m.tls + 0xdd3c, 0); }
    }
    /// <summary>every two jumps to the end that stand next to each other in the label's list: what both calculate in front of `return` in the same way stays once; the results go through a new variable</summary>
    static void ways(Mem m, Tu l) {
        static bool wrong(Tu o) => o.kind is 1 or 2 && !o.sym.def.no || o.kind == 6; static bool merged(Tu x) => x.kind == 0x1a && m0(x) == 'X'; static long m0(Tu x) => x.m.u8(x.m.u32(x.p + 0x2c) + 0x35);
        static Tu instr(Tu x) { do x = x.prev; while (!x.no && !x.instr); return x; }
        var E = new Expr(m); Tu none = m.tu(0);
        Tu copy(Tu to, Tu from, Tu at, bool behind) { bool v = from.isvolatile; var y = m.ins(0x510, to.type, m.copy(to), none, from); if (behind) y.after(at); else y.before(at); if (v) m.volatilize(y); return y; }
        Tu join() { var t = m.label(new Bl(m, 0)); m.w8(m.u32(t.p + 0x2c) + 0x35, 'X'); return t; }
        for (long c = m.u32(l.p + 0x30); c != 0; c = m.u32(c + 4)) {
            var a = m.tu(m.u32(c + 0x10)); if (a.op != GOTO) continue; a = instr(a); if (a.kind != 0xf) continue; var s = a.src; if (wrong(s)) continue;
            Tu result = none; long o = c;
            while ((o = m.u32(o + 4)) != 0) {
                var j = m.tu(m.u32(o + 0x10)); if (j.op != GOTO) break; var b = instr(j); if (b.kind != 0xf) break; var s2 = b.src; if (wrong(s2) || E.same(a, b)) break;
                Tu moved = s, kept = none, t = a, u = b; int n = 0;
                while (true) {
                    u = u.prev; t = t.prev; if (!u.instr || u.op is 0x548 or 0x54a or 0x56f or 0x570 or 0x571 or 0x573 or 0x575 or 0x576 or 0x57e) break;                                  // FgMdDontEarlyMerge 101c23f0
                    if (merged(t)) { t = t.prev; if (t.op == 0x510 && !result.no && t.dst.cmp(result) == 0) { moved = t.src; kept = t; t = t.prev; } }
                    if (!t.instr || !(t.op == u.op && !t.dst.no && t.dst.kind is 1 or 2 && !t.dst.sym.def.no || E.same(t, u))) break;
                    if (t.dsts().Any(d => d.meets(moved)) || u.dsts().Any(d => d.meets(s2))) break; n++;                                                                            // ItfDefInRange 1016c3c0
                }
                s = moved; if (n == 0 || !whole(t.next, a.prev)) continue;
                m.hit("return: two calculations become one" + (kept.no ? "" : ", again")); Tails.places(u.next, b.prev, t.next, a.prev, kept); t = t.next; Tu goal;
                if (result.no) { result = m.variable(a.type); m.line = 0; var y = copy(result, s, t, false); goal = join(); goal.after(y); a.replace(a.src, m.copy(result)); }
                else if (!kept.no && kept != t) { m.hit("return: the shared part gets shorter"); kept.cut(); kept.before(t); goal = join(); goal.after(kept); }
                else if (t.kind == 0x1a) goal = t; else if (t == kept) goal = t.next; else { goal = join(); goal.before(t); }
                m.line = u.line; var z = copy(result, s2, u, true); var g = FlowGraph.jump(m, goal, z); for (var x = g.next; x != j; ) { var q = x.next; x.remove(); x = q; } j.unhook(); j.remove();
                o = c; s = a.src;
            }
        }
    }
    /// <summary>DbCheckSdsuRange 101bdd10: every temporary read in the stretch is set in it, and none is left over at a jump or at the end</summary>
    static bool whole(Tu from, Tu to) {
        var open = new HashSet<long>(); static bool made(Tu o) => o.kind is 1 or 2 && !o.sym.def.no;
        for (var x = from; x != to.next; x = x.next) {
            if (x.instr) { foreach (var o in x.srcs()) if (made(o) && !open.Remove(o.sym.p)) return false; foreach (var o in x.dsts()) if (made(o)) open.Add(o.sym.p); if (x.kind is not (0x11 or 0x13)) continue; }
            if (open.Count > 0) return false;
        }
        return open.Count == 0;
    }
}

/// <summary>dop2_Codegen 100971a0 (native, optimizing): from the optimizer's list to machine instructions with free registers. The routines in between only collect facts for callers (13.4, 13.6, 13.7)</summary>
public static class dop2_Codegen {
    public static IEnumerable<string> check(Mem a, Mem b) => LoProcessFormalParams.check(a, b).Concat(NColor.symbols(a, b)).Concat(State.compare(a, b));
    public static void run(Mem m) { m.line = 0; MscConvertVolatileOps.run(m); Effects.lost(m); FgReturnValueMerge.run(m); VECT_CgTranslateToMachineDependent.run(m); m.w32(m.tls + 0xdd44, 1); m.line = 0; Parameters.track(m); m.line = 0; MscPreLowerPeeps.run(m); FgInsertPragmas.run(m); Lower.run(m); m.volatiles(); LoProcessFormalParams.run(m); m.line = 0; foreach (var b in m.blocks()) b.fl |= 1; }
}
