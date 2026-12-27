using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>what the peepholes for comparisons share (ch19b.md section 2)</summary>
static class Tests {
    public static long size(Tu o) => o.type & 0xfff;
    public static long cls(Tu o) => o.type >> 12 & 0x1f;
    public static bool signed(Tu v) => v.op is 0x15b or 0x15c or 0x15d;
    public static bool zeroed(Tu v) => v.op is 0x160 or 0x161 or 0x162;
    /// <summary>the only reader of the flags the instruction makes, null when there is none or more than one</summary>
    public static Tu? reader(Tu x) { var f = x.dst; return Uses.count(f) == 1 ? Uses.of(f).First().x : null; }
    public static long cut(Mem m, long type, long v) => m.num(type, v).val;
    /// <summary>PpSsaIsIntConst 1007e8e0: every definition of the register loads the same constant</summary>
    public static long? constant(Tu o) {
        if (o.kind == 7) return o.val; if (!Peep.physical(o)) return null; var v = Peep.definition(o); if (v.no) return null;
        if (value(v) is { } c) return c.no ? null : c.n; if (v.op != 0x529) return null; long? all = null; var L = new List<Tu> { v };
        for (int i = 0; i < L.Count; i++) foreach (var s in L[i].srcs()) {
            var u = Peep.definition(s); if (u.no) return null; if (u.op == 0x529) { if (!L.Any(w => w.p == u.p)) L.Add(u); continue; }
            if (value(u) is not { no: false } k || all is not null && all != k.n) return null; all = k.n;
        }
        return all;
    }
    static (bool no, long n)? value(Tu v) => v.op == 0x13b ? v.src.kind == 7 ? (false, v.src.val) : (true, 0) : v.op == 0x2b5 && v.src.cmp(v.src.next) == 0 ? (false, 0) : null;
}

/// <summary>PpSsaCmp 1007ec40 (19b.11): extended values are compared in their own size</summary>
public static class PpSsaCmp {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, b = a.next; if (part(x, a) is not { } p || part(x, b) is not { } q || p.no && q.no) return null; if (!p.no && !q.no && (p.op != q.op || Tests.size(p.src) != Tests.size(q.src))) return null;
        bool sign = Tests.signed(p.no ? q : p), both = !p.no && !q.no && p.src.kind != 1 && q.src.kind != 1; foreach (var v in new[] { p, q }) if (!v.no && Peep.changed(both ? v : v.next, x.prev, v.src)) return null;
        long type = (q.no ? p : q).src.type; if ((type & 0xfff) > Tests.size(x)) type = x.type; if (Tests.reader(x) is not { } j) return null;
        switch (Peeps.asks(j)) { case 1 or 2: break; case >= 3 and <= 6: if (!sign) return null; break; case >= 7 and <= 0xa: if (sign) return null; break; default: return null; }
        long same = Phys.type(sign ? 1 : 2, type & 0xfff); foreach (var c in new[] { a, b }) if (c.kind == 7 && Tests.cut(m, same, c.val) != c.val) return null;
        if (both && (Write.partOf(a.phys, (type & 0xfff) * 8, 0) is null || Write.partOf(b.phys, (type & 0xfff) * 8, 0) is null)) return null;
        m.hit(both ? "late: two loads are compared without their extensions" : sign ? "late: a comparison without sign extension" : "late: a comparison without zero extension"); x.type = a.type = b.type = type;
        foreach (var (o, v) in new[] { (a, p), (b, q) }) {
            if (v.no) o.val = Tests.cut(m, type, o.val); else if (both) { v.type = v.dst.type = type; v.dst.phys = Write.partOf(v.dst.phys, (type & 0xfff) * 8, 0)!; o.phys = Write.partOf(o.phys, (type & 0xfff) * 8, 0)!; v.op = m.vex(0x13b); } else { Peep.exchange(x, o, v.src); Peep.remove(v); }
        }
        return x;
    }
    /// <summary>the extension behind an operand, none for a constant, null when the operand is neither</summary>
    static Tu? part(Tu x, Tu o) { if (o.kind == 7) return x.m.tu(0); if (!Peep.physical(o)) return null; var v = Peep.definition(o); return v.no || Peep.block(v) != Peep.block(x) || Uses.count(Ssa.link(o)) != 1 || !Tests.signed(v) && !Tests.zeroed(v) ? null : v; }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaExtraCompare 1018b170 (19b.12): a comparison with 0 behind an instruction that has the answer in the flags already</summary>
public static class PpSsaExtraCompare {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, b = a.next; bool test = x.op == 0x2a4; var end = Peep.block(x).end;
        if (test) { if (a.kind != 1 || b.no || b.kind != 1 || a.cmp(b) != 0 || !Adds.whole(b)) return null; Peep.exchange(x, b, m.num(b.type, 0)); x.op = m.vex(0x32); }
        else if (a.kind == 1 && b.kind == 1 && Tests.constant(b) == 0 && free(x)) { m.hit("late: a comparison with a register that is 0"); Uses.remove(x); x.replace(b, Peep.twin(a)); x.op = m.vex(0x2a4); Uses.add(x); return end; }
        if (extra(x)) return end; if (test) { x.op = m.vex(0x2a4); Peep.exchange(x, x.src.next, x.src); } return null;
    }
    static bool free(Tu x) {
        int n = Uses.count(x.dst); if (n != 1) return n == 0; var u = Uses.of(x.dst).First().x;
        switch (Peeps.asks(u)) { case 1 or 2 or 4 or 5: return true; case 6: Peeps.change(u, 0xc); return true; case 3: Peeps.change(u, 0xb); return true; case 8: Peeps.change(u, 2); return true; case 9: Peeps.change(u, 1); return true; default: return false; }
    }
    static bool named(Tu o) => o.kind is 1 or 2;
    static bool over(Sy a, Sy b) => a.@base == b.@base && (a == b || a.off < b.off + b.size && b.off < a.off + a.size);
    static Tu? writes(Tu x, Sy v) => x.dsts().FirstOrDefault(o => named(o) && over(o.sym, v));
    static bool single(Tu o) => named(o) && o.sym.cls != 1 && !Ssa.link(o).no && Uses.count(o) <= 1;
    /// <summary>PpExtraCompare 100b17c0 in SSA form: only behind and, or, xor, test, and behind a setcc of a nameless value</summary>
    static bool extra(Tu x) {
        var m = x.m; Tu a = x.src, b = a.next; if (m.T(0xdcf4) == 0 || m.glob(0x103f99a4) != 0 || !named(a) || b.kind != 7 || b.val != 0) return false; Tu? copy = null, f = null; Tu I = x.prev, W = a;
        for (; ; I = I.prev) {
            if (I.no || I.kind is 0x1a or 0x19 or 0xe || I.op is 0x58f or 0x555) return false; if (!I.instr) continue; if ((f = Adds.condition(I)) is not null) break;
            if (copy is null && writes(I, a.sym) is { } d) { if (I.op != 0x13b || d.cmp(a) != 0 && I.src.cmp(a) != 0) break; copy = W = I.src; }
            else if (I.dsts().Any(o => o.meets(W) || W.kind == 6 && (!W.@base.no && o.meets(W.@base) || !W.index.no && o.meets(W.index)))) break;
            if (asked(I) is not null) break;
        }
        if (I.op is 0x13 or 0x14 or 0x15 or 0x126 or 0x4eb or 0x4ee or 0x51b or 0x121 or 0x4ea or 0x4ed) return false; Tu? setter = null;
        if (f is null && I.op is < 0x276 or > 0x285) { if (I.op != 0x160 || I.src is not { } s || !named(s) || s.sym.cls == 1) return false; var w = Peep.definition(s); if (w.no || !single(w.dst) || !single(I.dst) || w.op is < 0x276 or > 0x285) return false; copy = s; setter = I = w; }
        Tu made = copy is not null ? I.dst : I.op == 0x2b2 ? I.dst : writes(I, a.sym) ?? m.tu(0); if (made.no || made.cmp(copy ?? a) != 0) return false;
        Tu u = x.next; while (!u.no && u.kind is not (0x1a or 0x19) && !(u.instr && asked(u) is not null)) u = u.next; if (u.no || u.kind is 0x1a or 0x19 || u.op is 0x10a or 0x10b) return false; long c = Peeps.asks(u); var from = asked(u)!;
        if (I.op is >= 0x276 and <= 0x285) {
            if (copy is not null && setter is null || !single(I.dst) || I.src is not { } q || Ssa.link(q).no || Uses.count(Ssa.link(q)) != 1 || !named(I.dst) || I.dst.sym.cls != 3 || !I.dst.sym.def.no || c is not (1 or 2) || !I.src.next.no) return false;
            long k = Peeps.asks(I); if (c == 1) k = Peeps.INVERSE[k]; I = Peep.definition(q); if (I.no) return false; f = Adds.condition(I); c = k; m.hit("late: the condition of a setcc is asked directly");
        } else if (I.op is not (0xa or 0x16d or 0x2a4 or 0x2b5)) return false; else m.hit("late: a comparison with 0 is not needed");
        if (c == 0 || f is null) return false; Peeps.change(u, c); var g = m.copy(f); m.w32(g.p + 0x14, 0); m.w32(g.p + 0x18, f.p); Peep.exchange(u, from, g); Peep.remove(x); return true;
    }
    static Tu? asked(Tu x) { var f = x.m.sy(x.m.T(0x113f4) + 0x89e4); return x.srcs().FirstOrDefault(o => Free.touches([o], f)); }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaLengthenCompare 1019c060 (19b.13): a comparison of 2 bytes gets 4</summary>
public static class PpSsaLengthenCompare {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, b = a.next; if (Tests.size(x) != 2 || b.kind != 7 || !Peep.physical(a)) return null; var v = Peep.definition(a); if (v.no || Tests.size(Ssa.link(a)) < 4) return null; long c = b.val;
        if (v.op is 0xa or 0x160 or 0x162) { if (v.op == 0xa && !(v.src.next.kind == 7 && v.src.next.val is >= 0 and <= 127) || c is < 0 or > 127 || Tests.cls(x) == 1) return null; } else if (v.op is not (0x15b or 0x15d) || c < 0 || Tests.cls(x) == 2) return null;
        m.hit("late: a comparison of 2 bytes gets 4"); x.type = a.type = b.type = Phys.type(Tests.cls(x), 4); a.phys = Write.part(a.phys.@base, 32, 0)!; return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaTest 1007ff90 (19b.15): the flags of the arithmetic instead of a test</summary>
public static class PpSsaTest {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src; if (Adds.profile(m) || !twice(x) || Tests.reader(x) is not { } j) return null; var v = Peep.definition(a); if (v.no) return null; var d = Ssa.link(a);
        bool locked = v.op is 0xf7 or 0x75 && Peep.definition(v.src) is { no: false, op: 0x11f or 0x123 or 0x124 or 0x126 or 0x2b2 }; if (!PpSsaAddImmed.signs(x.dst, locked)) return null; bool z = Peeps.asks(j) is 1 or 2, amd = m.u32(m.T(0x850) + 0x35c) == 1; long n = Tests.size(x);
        for (; ; ) {
            if (Peep.block(v) != Peep.block(x)) return null; if (Tests.size(v) != n) { if (Tests.size(v) < n || !z || !amd || v.op != 0x28a || v.src.next.kind != 7 || n * 8 + v.src.next.val != Tests.size(v) * 8) return null; n = Tests.size(v); break; }
            if (v.op != 0x13b) { if (!Tests.signed(v) && !(z && Tests.zeroed(v))) break; n = Tests.size(v.src); }
            var s = v.src; v = Peep.definition(s); if (v.no) return null; d = Ssa.link(s);
        }
        if (v.op is 0x21a or 0x288 or 0x28a) { if (v.src.next.kind != 7) return null; int c = unchecked((int)v.src.next.val); if (c <= 0 || c >= n * 8 || c != 1 && !amd) return null; } else if (v.op is not (3 or 0xa or 0x75 or 0xf7 or 0x169 or 0x16d or 0x29e or 0x2b5)) return null;
        var b = v.src.next; var f = Adds.condition(v)!;
        if (!b.no && b.kind is 5 or 6 || read(v.next, x.prev, d) || !b.no && Peep.changed(v.next, x.prev, b) || Uses.count(f) != 0) {
            Tu next; for (Tu p = v.next, end = x; p != end; p = next) {
                next = p.next; if (!p.instr || Adds.condition(p) is null) continue; if (p.op != 0x2b5 || p.src.kind != 1 || p.src.next.kind != 1 || p.src.phys.id != p.src.next.phys.id || Uses.count(f) != 0) return null;
                if (PpSsaTryRemoveMOV.touched(v, p.prev, p.dst) || PpSsaTryRemoveMOV.touched(next, x.prev, p.dst)) return null; m.hit("late: a zero goes in front of the arithmetic"); p.cut(); p.before(v);
            }
        } else { m.hit("late: the arithmetic goes down to its test"); v.cut(); v.before(x); }
        if (Uses.count(f) != 0) return null; m.hit("late: a test is not needed"); var g = Adds.condition(x)!; x.dropDst(g); g.fl &= ~0x40L; v.replaceDst(f, g); m.w32(g.p + 0x18, v.p); var behind = x.next; Peep.remove(x); return behind;
    }
    /// <summary>ItfUseInRange: is the operand read between the two?</summary>
    static bool read(Tu a, Tu b, Tu o) { for (var end = b.next; a != end; a = a.next) if (a.instr && a.srcs().Any(s => s.meets(o))) return true; return false; }
    /// <summary>`test r,r` of a register with a known definition</summary>
    internal static bool twice(Tu x) { Tu a = x.src, b = a.next; return a.kind == 1 && !b.no && b.kind == 1 && a.cmp(b) == 0 && Ssa.operand(a) && !Ssa.link(a).no; }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaSrcTest 1007fd00 (19b.16): the test asks the value in front of its extension</summary>
public static class PpSsaSrcTest {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src; if (Adds.profile(m) || !PpSsaTest.twice(x) || Tests.reader(x) is not { } j) return null; var v = Peep.definition(a); if (v.no) return null; var d = Ssa.link(a); if (Tests.size(d) < Tests.size(x)) return null;
        bool sign = Tests.signed(v); if (!sign && !Tests.zeroed(v) || v.op is 0x15d or 0x162 && Uses.count(d) != 2) return null; var s = v.src; if (!Peep.physical(s)) return null;
        switch (Peeps.asks(j)) { case 1 or 2 or 0xd or 0xe: break; case >= 3 and <= 6 or 0xb or 0xc: if (!sign) return null; break; case >= 7 and <= 0xa: if (sign) return null; break; default: return null; }
        if (Tests.size(s) > Tests.size(a) || Peep.writes(v, s) || !Peep.reaches(s, v, x)) return null; m.hit("late: a test in front of the extension"); x.type = a.type = a.next.type = s.type;
        Peep.exchange(x, x.src, s); Peep.exchange(x, x.src.next, s); if (Uses.count(d) == 0) Peep.remove(v); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaRemoveMovSxdBeforeBt 101aa830 (19b.17): the number of the bit without its extension</summary>
public static class PpSsaRemoveMovSxdBeforeBt {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, b = a.next; Tu p = Peep.definition(a), q = Peep.definition(b); if (p.no || q.no || p.op != 0x13b || p.src.kind != 7 || Uses.count(Ssa.link(a)) != 1 || q.op != 0x71 && !Tests.signed(q) && !Tests.zeroed(q)) return null;
        var s = q.src; var d = Ssa.link(b); if (!Peep.physical(s) || Uses.count(d) != 1) return null; m.hit("late: a bit is asked without extending its number"); var r = d.phys; Peep.exchange(x, b, s); if (p.dst.phys.@base == s.phys.@base) p.dst.phys = x.src.phys = r; return x.prev;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}
