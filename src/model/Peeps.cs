using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Peeps 100805c0: one walk over the machine instructions behind the lowering. Moves are taken out by renaming, comparisons whose result the instruction in front has left in the flags go, addresses become named places</summary>
public sealed class Peeps(Mem m) {
    const long MOV = 0x13b, LEA = 0x114, CMP = 0x32, AND = 0xa, TEST = 0x2a4, DEF = 0x38, LAST = 0x3c, DEFS = 0x40, USES = 0x44, SIZE = 0x48;
    internal static readonly long[] INVERSE = [0, 2, 1, 6, 5, 4, 3, 0xa, 9, 8, 7, 0xc, 0xb, 0xe, 0xd, 0x10, 0xf], ENCODE = [-1, 4, 5, 12, 15, 14, 13, 2, 7, 6, 3, 8, 9, 10, 11, 0, 1];
    readonly Lowering low = new(m); readonly Tu none = m.tu(0);
    // the five fields of a variable that count here stand at its base symbol
    long g(Sy v, long f) => m.u32(v.@base.p + f); void s(Sy v, long f, long to) => m.w32(v.@base.p + f, to);
    static bool named(Tu o) => o.kind is 1 or 2; static bool free(Tu o) => named(o) && o.sym.cls == 3 && o.sym.def.no; static bool empty(Tu o) => o.kind == 1 && o.phys.no; static long K(long type) => type >> 12 & 0x1f;
    static bool over(Sy a, Sy b) => a.@base == b.@base && (a == b || a.off < b.off + b.size && b.off < a.off + a.size);
    /// <summary>FindSrcSym 10060880, FindDstSym 10069360: the first operand that is a part of the same variable and overlaps it</summary>
    static Tu? reads(Tu x, Sy v) => x.srcs().FirstOrDefault(o => named(o) && over(o.sym, v)); static Tu? writes(Tu x, Sy v) => x.dsts().FirstOrDefault(o => named(o) && over(o.sym, v));
    /// <summary>the first instruction behind, without a label in between, that reads the variable: does it read it as an address?</summary>
    static bool address(Tu x, Sy v) { for (var y = x.next; !y.no && y.instr; y = y.next) if (reads(y, v) is { } o) return (o.fl & 0x80) != 0; return false; }
    static bool instr(Tu x) => x.instr;

    public static void run(Mem m) => new Peeps(m).all();
    void all() {
        gather(); Tu next;
        for (var x = m.first; !x.no; x = next) {
            next = x.next; if (!x.instr) continue;
            switch (x.op) {
                case MOV or 0x155 or 0x154 or 0x159 or 0x15a:
                    if (fold(x)) break; segment(x); if (expand(x)) break; if (x.size < 4 && x.src.kind == 7) lengthen(x); move(x); break;
                case LEA: fold(x); break;
                case >= 4 and <= 7 or >= 0x164 and <= 0x167 or 0x2d6 or 0x2d7: commute(x); break;
                case 0x160 or 0x161 or 0x162: next = extend(x, next); break;
                case CMP: if (bit(x) is { } on) { next = on; break; } compare(x); next = follow; break;
            }
        }
        images(); if (m.T(0xdcf4) != 0) stores();
    }
    /// <summary>PpGatherInfo 1017b110</summary>
    void gather() {
        foreach (var v in m.symbols()) { m.w32(v.p + DEFS, 0); m.w32(v.p + USES, 0); m.w32(v.p + SIZE, v.@base.no ? v.size : v.@base.size); }
        foreach (var x in m.list().Where(instr)) {
            foreach (var o in x.srcs()) {
                if (o.kind == 3) { if (o.sym == o.sym.@base || !x.dst.no && x.dst.kind == 1 && address(x, x.dst.sym)) s(o.sym, USES, g(o.sym, USES) + 1); }
                else if (free(o)) { s(o.sym, LAST, x.p); s(o.sym, USES, g(o.sym, USES) + 1); }
            }
            foreach (var d in x.dsts()) if (free(d)) { s(d.sym, DEF, x.p); s(d.sym, DEFS, g(d.sym, DEFS) + 1); }
        }
    }
    /// <summary>PpAddrFold 10080760: memory behind an address that is known is the named place itself</summary>
    bool fold(Tu x) {
        var a = x.src; var t = x.dst; if (x.op is not (MOV or LEA) || a.kind != 3 || t.no || !empty(t) || t.sym.cls != 3 || !t.sym.@base.part.no) return false; var v = t.sym; long n = g(v, USES); if (n == 0 || g(v, DEFS) != 1) return false;
        var P = new List<(Tu x, Tu o, bool to)>(); for (var y = m.tu(g(v, LAST)); n > 0; y = y.prev) {
            if (y.no) return false; if (!y.instr) continue; var R = y.srcs().Where(o => named(o) && o.sym.@base == v.@base).ToList(); if (R.Count == 0) continue;
            foreach (var r in R) {
                var e = y.srcs().Concat(y.dsts()).FirstOrDefault(o => o.kind is 5 or 6 && (o.@base == r || o.index == r)); if ((r.fl & 0x80) == 0 || e is null || e.kind != 6 || e.op != 0x4fe || !e.msym.no || e.disp < 0 || e.@base != r) return false; P.Add((y, e, y.dsts().Any(d => d == e))); n--;
            }
        }
        m.hit("peeps: an address becomes a named place"); foreach (var (y, e, to) in P) {
            var z = m.part(a.sym, e.disp, e.type, e.size); var o = m.make(2, z.cls is 7 or 8 ? 0x4fd : 0x4fc, e.type); o.sym = z; o.fl |= e.fl & 0x100; if (to) y.replaceDst(e, o); else y.replace(e, o);
        }
        x.remove(); return true;
    }
    /// <summary>PpCreateSegOff 10080950 (102ddc57, 102ddd5f): an absolute address of more than 32 bits, loaded for this one access, goes into the instruction itself. That form of mov only knows rax: the value read, or the value written, is bound to it</summary>
    void segment(Tu x) {
        if (x.op != MOV) return; const long PLACE = 0x504; var a = x.src; var t = x.dst;
        bool once(Sy v) => g(v, USES) == 1 && g(v, DEFS) == 1; bool plain(Tu o) => o.kind == 6 && o.op == 0x4fe && o.disp == 0 && o.@base.sym.@base is { cls: 3 } v && once(v); bool loads(Tu d, Sy v) => !d.no && d.op == MOV && d.dst.kind == 1 && d.dst.sym == v && d.src.kind == 7;
        void inside(Tu o, Tu d) { var b = o.@base; b.fl &= ~0x80L; x.drop(b); var k = x.append(m.copy(d.src)); k.fl |= 0x80; o.@base = k; o.op = PLACE; d.remove(); }
        if (a.kind == 6) {
            if (!plain(a)) return; var d = x.prev; if (!loads(d, a.@base.sym.@base)) return; var v = t.sym.@base; if (v.cls is not (1 or 3) || !t.phys.no && v.id != 1) return; Tu? reader = null;
            if (v.cls == 3) { if (!once(v) || !x.next.instr) return; reader = reads(x.next, v); if (reader is null) return; }
            m.hit("peeps: a value from an absolute address"); inside(a, d); if (reader is not null) { t.phys = low.low(1, t.size); reader.phys = low.low(1, reader.size); }
        } else if (!t.no && t.kind == 6) {
            if (!plain(t)) return; var v = t.@base.sym.@base; var d = m.tu(g(v, DEF)); if (!loads(d, v)) return; m.hit("peeps: a value to an absolute address"); inside(t, d);
            var r = m.reg(x.type, m.temp(x.type)); r.phys = low.low(1, r.size); var y = m.ins(MOV, x.type, r, x, m.copy(a)); if (Mem.readsVolatile(a)) { m.hit("peeps: a volatile value to an absolute address"); m.volatilize(y); x.replace(a, m.copy(r)); m.lessVolatile(x); } else x.replace(a, m.copy(r));
            s(r.sym, DEFS, 1); s(r.sym, USES, 1); s(r.sym, DEF, y.p); s(r.sym, LAST, x.p); s(r.sym, SIZE, r.size); move(y);
        }
    }
    /// <summary>PpExpandAddrMov 10080a40: the parts of one variable are reached from one address</summary>
    bool expand(Tu x) {
        var a = x.src; if (a.kind != 3 || x.op != MOV) return false; long off = a.sym.off - a.sym.@base.off; if (off == 0) { a.sym = a.sym.@base; return false; } if (g(a.sym, USES) <= 1 || x.dst.kind != 1 || !address(x, x.dst.sym)) return false;
        m.hit("peeps: a part's address from the whole variable's"); var t = m.reg(x.type, m.temp(x.type)); var b = m.copy(a); b.sym = a.sym.@base; m.ins(MOV, x.type, t, x, b); m.ins(LEA, x.type, m.copy(x.dst), x, m.ea(5, 0x4fe, x.type, m.sy(0), m.copy(t), none, off, 1)); x.remove(); return true;
    }
    /// <summary>PpRetypeTmpVar 1019bfa0: another width; a part wider than the variable becomes its base and takes the counts over</summary>
    void retype(Tu o, long type) {
        var b = o.sym.@base; long[] F = [DEF, LAST, DEFS, USES, SIZE]; var v = F.Select(f => m.u32(b.p + f)).ToArray(); o.sym = m.part(o.sym, 0, type, type & 0xfff); o.type = type; if (o.sym.@base != b) for (int i = 0; i < 5; i++) m.w32(o.sym.@base.p + F[i], v[i]);
    }
    /// <summary>PpLengthenImmeds 101a26d0</summary>
    void lengthen(Tu x) {
        var d = x.dst; if (d.no || !empty(d) || d.sym.cls != 3 || d.sym != d.sym.@base) return; m.hit("peeps: a small constant gets 32 bits"); long T = x.type & 0x1f000 | 4; long v = Expr.fix(x.type, x.src.val); retype(d, T); x.type = T; x.src.val = Expr.fix(T, v); x.src.type = T;
    }
    /// <summary>PpEliminateMoves 10080b40</summary>
    void move(Tu x) {
        if (x.dst.no) return; var D = x.dst; var S = x.src;
        // may `o`, read or written as another type, name the variable v instead?
        bool fits(Tu v, Tu o, Tu by) {
            if (v.sym.cls != 3 && v.sym.align != 0 && 1L << (int)v.sym.align - 1 is var A && A >= x.size && A < by.size) return false;
            if (free(v)) return v.sym.size >= o.size || K(o.type) is >= 1 and <= 4; return v.sym.cls == 1 || v.sym.size >= o.size;
        }
        if (empty(D) && free(D)) {
            if (g(D.sym, USES) == 0) { m.hit("peeps: a move nobody reads"); x.remove(); return; }
            if (g(D.sym, DEFS) == 1 && g(D.sym, USES) == 1 && empty(S)) {
                var U = m.tu(g(D.sym, LAST)); var o = reads(U, D.sym); bool ok = o is not null; for (var y = x; ok && y != U; y = y.next) ok = !y.no && y.instr && !y.dsts().Any(d => x.srcs().Any(d.meets));
                if (ok && fits(S, o!, U)) {
                    m.hit("peeps: the reader takes the move's source"); bool same = o!.type == D.type; var n = m.copy(S); n.fl &= ~0xc0L; if (!same) { n.fl = 0; retype(n, o.type); } U.replace(o, n); if (free(S) && g(S.sym, LAST) == x.p) s(S.sym, LAST, U.p);
                    if (same && S.sym.cls == 3 && free(S) && g(S.sym, DEF) != 0) fold(m.tu(g(S.sym, DEF))); x.remove(); return;
                }
            }
        }
        if (!empty(S) || !free(S) || g(S.sym, DEFS) != 1 || g(S.sym, USES) != 1 || D.kind != 1) return; var P = m.tu(g(S.sym, DEF)); var p = P.no ? null : writes(P, S.sym); if (p is null) return;
        if (D.phys == D.sym && D.phys.cls == 1 || D.sym.cls != 3 && P.size != x.size) return;
        for (var y = P; y != x; y = y.next) if (y.no || !y.instr || y.srcs().Concat(y.dsts()).Any(o => meets(D, o))) return;
        if (!fits(D, p, P)) return; m.hit("peeps: the maker writes the move's target"); bool alike = p.type == D.type; var t = m.copy(D); if (!alike) { t.fl = 0; retype(t, p.type); if (!t.phys.no && t.phys.cls == 1) t.phys = low.low(t.phys.@base.id, p.size); }
        bool link = D.sym.def == x; bool lone = free(D); var old = D.sym; P.replaceDst(p, t); if (lone) s(t.sym, DEF, P.p); if (link) old.def = P; if (D.sym.cls == 3 && alike) fold(P); x.remove();
    }
    bool meets(Tu D, Tu o) => o.kind == 0xa ? !D.phys.no && D.phys.cls == 1 && m.has(m.u32(o.p + 0x24), D.phys.@base.id) : o.kind is 1 or 2 or 6 or 0xb && D.meets(o);
    /// <summary>PpCommutativePeep 10199810 with PpIsStoreDstSameAsSrc2 101998f0</summary>
    void commute(Tu x) {
        var A = x.src; var B = A.next; if (A.kind != 1 || B.no || B.kind != 1 || A.sym == B.sym) return; var P = x.prev; if (P.no || !P.instr || !Peep.move(P) && P.op is not (0x155 or 0x15a) || P.dst.no || P.dst.kind != 1 || P.dst.sym != A.sym) return; var X = P.src;
        if (X.kind == 1 && !back(x, B.sym) || g(A.sym, USES) >= 2 && x.dst.sym != A.sym) return; m.hit("peeps: a factor changes its place"); var b = m.copy(B); b.fl &= ~0x40L; var n = m.copy(X); n.fl &= ~0x40L; P.replace(X, b); x.replace(B, n);
        static bool back(Tu x, Sy v) { bool to(Tu y) => y.dst.kind == 1 && y.dst.sym == v; var y = x.next; if (y.no || !y.instr || !Peep.move(y)) return false; if (to(y)) return true; y = y.next; return !y.no && y.instr && Peep.move(y) && to(y); }
    }
    /// <summary>PpZeroExtendPeep 1019bd80: the value is widened where it is made</summary>
    Tu extend(Tu x, Tu next) {
        var D = x.dst; var S = x.src; if (D.no || !named(D)) return next; if (free(D) && g(D.sym, USES) == 0) { m.hit("peeps: an extension nobody reads"); x.remove(); return next; } if (D.kind != 1 || S.kind != 1 || !free(D) || !free(S)) return next;
        var P = x.prev; for (; !P.no && P.kind != 0x19; P = P.prev) if (P.instr && writes(P, S.sym) is not null) break; if (P.no || P.kind == 0x19 || P.op is not (MOV or 0x160 or 0x161 or 0x162)) return next; var p = writes(P, S.sym)!;
        if (P.op != x.op && p.sym != S.sym || P.src.kind is 7 or 8 || S.sym.size != g(S.sym, SIZE)) return next; for (var y = P; y != x; y = y.next) if (y.instr && y.dsts().Any(d => P.srcs().Any(o => o.kind is 1 or 2 or 6 && d.meets(o)))) return next;
        m.hit("peeps: a value is extended where it is made"); long wide = S.sym.type & 0x1f000 | D.size; if (P.size < D.size) { P.op = P.src.size switch { 1 => 0x160, 2 => 0x162, _ => 0x161 }; P.type = D.type; retype(p, wide); } retype(S, wide); S.fl &= ~0x4000L; x.op = MOV; return P;
    }
    /// <summary>PpGenBitTest 10080fb0: `(1 &lt;&lt; n) &amp; x` against 0 becomes a bit test. Only an equal or unequal asks, the masked value has no other reader; the answer is where the walk goes on</summary>
    Tu? bit(Tu x) {
        var a = x.src; var U = reader(x); if (U is null || asks(U) is not (1 or 2) || a.next is not { kind: 7, val: 0 } || !named(a) || a.size == 1 || own(a, DEFS) != 2 || own(a, USES) != 2) return null;
        var y = before(x, a.sym); if (y.no || y.op != AND || y.src.next.kind == 7) return null; if (m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0) return null;
        var L = new List<Tu>(); var tested = y.src.next; var n = one(y, y.src, L, out var shift); if (n is null) { tested = y.src; n = one(y, y.src.next, L, out shift); if (n is null) return null; }
        if (tested.kind is not (1 or 2 or 5 or 6) || n.size > a.size) return null; m.hit("peeps: a bit test"); long T = a.type; change(U, asks(U) == 1 ? 0xa : 7); x.op = 0x12;
        Tu taken(Tu v, long op, Tu at, bool behind) {
            var t = m.reg(T, m.temp(T)); var c = m.ins(op, T, t, behind ? none : at, m.copy(v)); if (behind) c.after(at); if (Mem.readsVolatile(v)) m.volatilize(c); s(t.sym, DEFS, 1); s(t.sym, USES, 1); s(t.sym, DEF, c.p); s(t.sym, LAST, x.p); return m.copy(t);
        }
        var k = taken(n, Leaves.compatible(m, T, n.type) ? MOV : n.size == 1 ? 0x160 : n.size == 2 ? 0x162 : 0x161, shift, true); if (tested.kind != 1 || !tested.phys.no && tested.phys.cls is 1 or 2) { m.hit(tested.kind != 1 ? "peeps: a bit test of memory loads it first" : "peeps: a bit test of a machine register"); tested = taken(tested, MOV, y, false); }
        m.swapSrc(x, x.src, m.copy(tested)); x.replace(x.src.next, k); foreach (var d in L) { unused(d); d.remove(); } var back = y.prev; unused(y); y.remove(); return back;
    }
    long own(Tu a, long f) => m.u32(a.sym.p + f);
    /// <summary>PpNullUseTup 101aecc0: the variables an instruction read have no last reader any more</summary>
    void unused(Tu x) { foreach (var o in x.srcs()) if (o.kind == 1 && o.sym.cls == 3) s(o.sym, LAST, 0); }
    Tu before(Tu x, Sy v) { for (var y = x.prev; !y.no; y = y.prev) if (y.instr && writes(y, v) is not null) return y; return none; }
    /// <summary>PpFindUniqueDef 1019f7a0: the only place that writes the operand; a second one may only be the instruction itself or stand in front of it</summary>
    Tu unique(Tu I, Tu a) { if (!named(a) || own(a, DEFS) is not (1 or 2) || own(a, DEFS) != own(a, USES)) return none; var d = before(I, a.sym); return d.no || own(a, DEFS) == 1 || !I.dst.no && named(I.dst) && I.dst.sym == a.sym || !d.src.no && named(d.src) && d.src.sym == a.sym ? d : none; }
    /// <summary>PpFindUniqueDefSequence 1019f720: back through at most eight copies, all of them written down; with `machine` only out of machine registers</summary>
    Tu along(Tu I, Tu a, List<Tu> L, bool machine = false) {
        for (; ; ) {
            var d = unique(I, a); if (d.no) return none; if (machine && d.op != MOV) return I; if (L.Count > 7) return none; L.Add(d); if (d.op != MOV) return d; a = d.src; if (a.no) return none; if (machine && !hard(a)) return d; I = d; if (a.kind == 7) return d;
        }
    }
    static bool hard(Tu a) => a.kind == 1 && !a.phys.no && a.phys.cls == 1;
    /// <summary>PpIs1ShiftLeft 1019f650: does the operand come from `1 &lt;&lt; n`? The answer is n</summary>
    Tu? one(Tu x, Tu o, List<Tu> L, out Tu shift) {
        shift = none; L.Clear(); var z = along(x, o, L); if (z.no || z.op != 0x288 || z.size != x.size) return null; shift = z; var e = along(z, z.src, L); if (e.no || e.op != MOV || e.src is not { kind: 7, val: 1 }) return null;
        var n = z.src.next; if (!hard(n)) return n; var q = along(z, n, L, true); return q.no ? null : q == z ? n : q.op == MOV ? q.src : null;
    }
    // ---------------------------------------------------------------- the flags
    static bool flag(Tu o) => o.kind == 1 && !o.phys.no && o.phys.cls == 1 && o.phys.@base.id == 0x161;
    Tu? sets(Tu x) => x.dsts().FirstOrDefault(flag); static Tu? asked(Tu x) => x.srcs().FirstOrDefault(flag);
    Tu? reader(Tu x) { for (var y = x.next; !y.no; y = y.next) { if (y.kind == 0x1a || y.op is 0x10a or 0x10b) return null; if (y.instr && asked(y) is not null) return y; if (y.instr && sets(y) is not null) return null; } return null; }
    internal static long asks(Tu u) => u.op is >= 0x22 and < 0x32 ? Array.IndexOf(ENCODE, u.op - 0x22, 1) : u.op is >= 0x276 and < 0x286 ? Array.IndexOf(ENCODE, u.op - 0x276, 1) : u.kind == 0x10 ? 0 : u.cc & 0x1f;
    /// <summary>CCPChangeCC 10081650 with LoCorrectCBranch 10081d20</summary>
    internal static void change(Tu u, long c) {
        var m = u.m; if (asks(u) == c) return; asked(u)!.phys = m.sy(m.T(0x113f4) + 100 * m.glob(0x100125f8 + m.glob(0x10002668 + c * 4) * 4)); if (u.op is >= 0x22 and < 0x32) u.op = 0x22 + ENCODE[c]; else if (u.op is >= 0x276 and < 0x286) u.op = 0x276 + ENCODE[c]; else u.cc = u.cc & ~0x1fL | c;
    }
    /// <summary>PpExtraCompare 100b17c0: the instruction in front has left the answer in the flags. Asked once more by LoFinalLower (`late`), where no result may be dropped. `live`: the flags that are read behind, `gone`: the comparison was not needed</summary>
    internal Sy? live; internal bool gone; internal Tu follow = null!;
    internal void compare(Tu x, bool late = false) {
        gone = false; follow = x.next;
        if (m.T(0xdcf4) == 0) return; var a = x.src; var b = a.next; if (!named(a)) return; bool zero = b.kind == 7 && b.val == 0, power = b.kind == 7 && b.val > 0 && (b.val & b.val - 1) == 0; Tu? copy = null; var W = a; var I = x.prev;
        for (; ; I = I.prev) {
            if (I.no || I.kind is 0x1a or 0x19 or 0xe || I.op is 0x58f or 0x555) return; if (!I.instr) continue; if (sets(I) is not null) break;
            if (copy is null && writes(I, a.sym) is { } made) { if (I.op == MOV && (made.cmp(a) == 0 || I.src.cmp(a) == 0)) { copy = I; W = I.src; if (asked(I) is not null) break; continue; } break; }
            if (W.kind is 1 or 2 or 6 && I.dsts().Any(d => meets(W, d) || W.kind == 6 && new[] { W.@base, W.index }.Any(r => !r.no && meets(r, d)))) break; if (asked(I) is not null) break;
        }
        if (I.op is 0x13 or 0x14 or 0x15 or 0x126 or 0x4eb or 0x4ee or 0x51b) return; bool swap = I.op is 0x121 or 0x4ea or 0x4ed;
        if (!swap && !zero && !power || !swap && !zero && !(I.op == AND && I.src.next.kind == 7 && I.src.next.val == b.val)) return; var f = sets(I); if (f is null && !(zero && I.op is >= 0x276 and < 0x286)) return;
        var w = copy is null ? a : copy.src; var to = copy is not null ? swap ? I.dst.next : I.dst : I.op is 0x126 or 0x2b2 or 0x4eb or 0x4ee ? I.dst : writes(I, a.sym) ?? none; if (to.no || to.cmp(w) != 0) return; var U = reader(x); if (U is null) return; long c = asks(U);
        if (swap && (late || !exchanged(x, I, c))) return;
        if (!zero && !swap) { if (U.op != 0xff || c is not (1 or 2)) return; c = INVERSE[c]; }
        if (f is null) {
            if (late || copy is not null || c is not (1 or 2) || !free(I.dst) || g(I.dst.sym, DEFS) != 1 || g(I.dst.sym, USES) != 1 || !named(I.src) || I.src.sym.def.no || !I.src.next.no) return;
            m.hit("peeps: a setcc that only a jump asks for"); long was = asks(I); c = c == 1 ? INVERSE[was] : was; var set = I; I = I.src.sym.def; f = sets(I); set.remove(); if (f is null || c == 0) return; to = none;
        } else
        if (!swap && I.op is not (AND or 0x16d or 0x2b5 or TEST)) {
            if (I.op is 0xf or 0x10 or 0x12 or 0x18 or 0x76 or 0xf3 or 0xf4 or 0xf5 or 0xf6 or 0x163 or 0x200 or 0x203 or 0x215 or 0x216 or 0x289 or 0x28b or 0x10a or 0x10b) return;
            if (I.op is 0x288 or 0x28a or 0x21a && !(I.src.next.kind == 7 && I.src.next.val is >= 1 and <= 31 && (I.src.next.val == 1 || m.u32(m.T(0x850) + 0x35c) == 1))) return;
            switch (c) { case 5 or 4: return; case 3: c = 0xb; break; case 6: c = 0xc; break; case 7 or 0xa: { // below 0 never, not below 0 always
                    if (U.kind != 0x11) return; m.hit($"peeps: a jump on unsigned {(c == 7 ? "below" : "not below")} 0"); if (c == 7) { if (U == follow) follow = U.next; FgDoEarlyLateFlowOptsOnce.drop(U); } else { var goal = Flow.label(U); follow = U.next; FgDoEarlyLateFlowOptsOnce.drop(U); m.jump(goal, follow.prev).op = 0x103; } live = null; return; } case 8: c = 2; break; case 9: c = 1; break; default: if (I.op is 0xf7 or 0x75 && c is 7 or 0xa) return; break; }
        }
        m.hit("peeps: a comparison with 0 is not needed"); change(U, c); var t = sets(x)!; f.sym = t.sym; f.type = t.type; if (m.T(0xdd28) != 0) f.sym.def = I; gone = true; live = t.sym; asked(U)!.sym = t.sym; bool both = !late && copy is null && !to.no && free(I.dst) && g(I.dst.sym, DEFS) == 2 && g(I.dst.sym, USES) == 2; x.remove();
        if (both) { if (!I.dst.phys.no && I.dst.phys.cls == 1) { m.hit("peeps: the result stays in its register"); I.dst.sym = I.dst.phys; } else if (I.op == AND && I.dsts().Count() == 2) I.dropDst(I.dst); }
        if (I.op == AND && I.dst == f) { m.hit("peeps: and becomes test"); I.op = TEST; tests(I); }
    }
    /// <summary>The part of PpExtraCompare for a compare-exchange `I`: the comparison `x` asks again whether the old value is the expected one. The value the exchange expects was moved into its register from
    /// the comparison's second operand, and what the comparison looks at is what the exchange found</summary>
    bool exchanged(Tu x, Tu I, long c) {
        if (c is not (1 or 2)) return false; var want = I.src.next.next; var F = named(want) ? before(I, want.sym) : none; if (F.no || F.op != MOV) return false; var b = x.src.next; if (F.src.cmp(b) != 0) return false;
        if (b.kind == 2 && (b.sym.b9 & 2) != 0) return false; var found = before(x, x.src.sym); return !found.no && I.dst.next.cmp(found.src) == 0;
    }
    /// <summary>PpTestFold 101a37f0: two tests of the same value in a row, each with its jump to the same place: one test of all the bits</summary>
    void tests(Tu x) {
        var j = x.next; if (j.op != 0xff || (j.cc & 0x1f) is not (1 or 2) || x.src.next.kind != 7) return; long goal(Tu b) => Flow.label(b).p;
        for (var at = x.prev; ;) {
            var p = at; while (!p.no && !p.instr) { if (p.kind != 0x19) return; p = p.prev; } if (p.no || p.op != 0xff) return; var t = p.prev; at = t.prev; if (t.op != TEST || (p.cc & 0x1f) != 2) return;
            var l = j.next; while (!l.no && !l.instr && l.kind != 0x1a) l = l.next; if ((j.cc & 0x1f) == 2 ? goal(p) != goal(j) : l.kind != 0x1a || goal(p) != l.p) return;
            var o = t.src.next; if (t.src.cmp(x.src) != 0 || o.kind != 7) continue; m.hit("peeps: two tests of one value become one"); o.val |= x.src.next.val; var b = x.prev; while (!b.instr) b = b.prev; long c = j.cc & 0x1f, was = b.cc & 0x1f;
            if (was != c && was != INVERSE[c]) return; if (goal(b) == goal(j)) b.cc = b.cc & 0xe0 | c; else { if (goal(b) != l.p) return; b.cc = b.cc & 0xe0 | INVERSE[was]; b.lead(Flow.label(j)); }
            if (follow == j) follow = j.next; x.remove(); j.unhook(); j.remove(); x = t; j = p;
        }
    }
    // ---------------------------------------------------------------- the two passes at the end
    /// <summary>PpOptimizeGlobalAddrs 100e8410: two or more objects with an index are reached from the image's start</summary>
    void images() {
        var A = m.list().Where(x => x.instr && x.op == MOV && x.src.kind == 3 && !x.dst.no).ToList(); long base0 = m.glob(0x103fa6d8); bool image(Sy v) => m.u32(v.p + 4) == base0; var bits = new Dictionary<long, int>(); long n = 0; bool seen = false;
        bool used(Tu x) => x.dst.kind == 1 && address(x, x.dst.sym);
        foreach (var x in A) { var v = x.src.sym; if (v.@base.cls is not (7 or 8)) continue; if (image(v)) { if (!seen) n++; seen = true; continue; } int b = bits.GetValueOrDefault(v.p), c = b | (used(x) ? 1 : 2); if (b != 1 && c == 1) n++; if (b == 1 && c == 3) n--; bits[v.p] = c; }
        if (n < 2) return; foreach (var x in A) {
            var v = x.src.sym; if (v.@base.cls is not (7 or 8) || image(v) || (bits[v.p] & 2) != 0 || !used(x)) continue; m.hit("peeps: an object from the image's start"); long T = x.type; var t = m.reg(T, m.temp(T)); m.ins(MOV, T, t, x, low.image()); m.ins(LEA, T, m.copy(x.dst), x, m.ea(5, 0x4fe, T, v, m.copy(t), none, 0, 1)); x.remove();
        }
    }
    /// <summary>PpLocalCSE 10082390: what was stored through a pointer is not loaded again</summary>
    void stores() {
        var S = new List<(Tu to, Tu from)>(); foreach (var x in m.list().ToList()) {
            if (x.kind == 0x1a) S.Clear(); if (!x.instr) continue;
            if (S.Count > 0 && x.op is > 0 and <= 0x4f4) foreach (var o in x.srcs().Where(o => o.kind == 6 && (o.fl & 0x100) == 0).ToList()) if (S.FindIndex(e => e.to.type == o.type && e.to.cmp(o) == 0) is >= 0 and var i) { if (x.op is not LEA) { m.hit("peeps: a stored value is not loaded again"); x.replace(o, m.copy(S[i].from)); } break; }
            foreach (var d in x.dsts()) S.RemoveAll(e => d.kind is 1 or 0xa && new[] { e.to.@base, e.to.index }.Any(r => !r.no && meets(r, d)) || d.kind is not 0xa && d.meets(e.to) || meets(e.from, d));
            if (x.op is MOV or 0x154 or 0x159 && !x.dst.no && x.dst.kind == 6 && x.src.kind == 1) S.Insert(0, (x.dst, x.src));
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => [];
}
