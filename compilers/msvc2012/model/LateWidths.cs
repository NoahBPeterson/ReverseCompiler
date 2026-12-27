using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>PpSsaForwardHighZero 10077a30 (19b.18): behind a zero extension, a shift up and down again changes nothing</summary>
public static class PpSsaForwardHighZero {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; if (!Adds.whole(x) || Adds.profile(m) || !Tests.zeroed(x)) return null; Tu d = x.dst; long low = Tests.size(x.src) * 8, high = Tests.size(d) * 8; bool some = false;
        for (int i = 0; i < Uses.count(d); i++) {
            var u = Uses.of(d).ElementAt(i).x; long c; bool lea = u.op == 0x114;
            if (lea) { var e = u.src; if (e.op != 0x501 || !e.@base.no || e.disp != 0 || d.cmp(e.index) != 0 || (c = e.fl & 0xf) == 0) continue; } else if (u.op == 0x288 && u.src.next.kind == 7) c = u.src.next.val; else continue;
            var t = u.dst; if (!Adds.usable(t) || Uses.count(t) != 1) continue; var v = Uses.of(t).First().x; if (v.op != 0x28a || v.src.next.kind != 7 || v.src.next.val != c || !lea && Uses.count(t.next) != 0 || Uses.count(v.dst.next) != 0) continue;
            long bits = Tests.size(v) * 8; if (c != 0 && (bits - c < low || bits > high)) continue; m.hit("late: up and down again behind a zero extension"); some = true;
            Uses.remove(v); v.op = m.vex(0x13b); v.drop(v.src.next); v.dropDst(v.dst.next); Uses.add(v); Uses.remove(u); u.op = m.vex(0x13b); if (lea) u.replace(u.src, Peep.twin(u.src.index)); else { u.drop(u.src.next); u.dropDst(u.dst.next); } Uses.add(u);
        }
        return some ? Peep.block(x).end : null;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaSignZeroExtendProp 100816e0 (19b.19): of two extensions in a row the first does all the work</summary>
public static class PpSsaSignZeroExtendProp {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, d = x.dst; var p = Peep.definition(a); if (p.no || p.op != 0x13b && !(Tests.signed(p) || Tests.zeroed(p)) || p.op != 0x13b && Tests.signed(p) != Tests.signed(x)) return null; Tu r = p.dst, s = p.src; if (!Peep.physical(r) || !Adds.usable(r)) return null;
        if (p.op is 0x13b or 0x161 && (s.kind is 7 or 4 || s.kind == 3 && s.op != 0x4fc || s.kind == 5 && s.op is 0x502 or 0x503 || s.kind == 6 && s.op == 0x504)) return null; if (!Peep.physical(a) || !Adds.usable(a)) return null; bool some = false; long type = d.type;
        if (Tests.size(d) > Tests.size(r)) { m.hit("late: the first extension goes all the way"); p.op = m.vex((Tests.signed(x), Tests.size(s)) switch { (true, 1) => 0x15b, (true, 2) => 0x15d, (true, _) => 0x15c, (_, 1) => 0x160, (_, 2) => 0x162, _ => 0x161 }); r.type = p.type = type; r.phys = wide(r); some = true; }
        if (p.op != 0x13b && Tests.size(s) <= Tests.size(a) && Tests.size(r) >= Tests.size(d)) { m.hit("late: the second extension is a copy"); x.op = m.vex(0x13b); a.type = x.type = type; a.phys = wide(a); some = true; }
        return some ? x : null; Sy wide(Tu o) => Write.part(o.phys.@base, (type & 0xfff) * 8, 0)!;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaMovzxd 1019f570 (19b.20): the upper half is 0 already</summary>
public static class PpSsaMovzxd {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, d = x.dst; if (!Peep.physical(a) || !Peep.physical(d) || a.phys.@base != d.phys.@base || !Adds.usable(a) || !Peep.zero(a, out var moves)) return null;
        m.hit("late: the upper half is 0 already"); foreach (var v in moves) widen(v); x.op = m.vex(0x13b); x.type = Phys.type(Tests.cls(d), 4); m.recast(d, x.type); d.phys = Write.part(d.phys.@base, 32, 0)!; return x;
    }
    /// <summary>PpSsaExtendMov 101add10</summary>
    static void widen(Tu v) { var m = v.m; Tu r = v.dst; v.op = m.vex(0x161); v.type = Phys.type(Tests.cls(v), 8); r.phys = Write.part(r.phys.@base, 64, 0)!; m.retype(r, 0, v.type); }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaMOVZX 1019af00 (19b.21): a zero extension of a value that is small already</summary>
public static class PpSsaMOVZX {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, d = x.dst; if (Adds.profile(m) || !Peep.physical(d) || !Peep.physical(a) || !Adds.usable(a)) return null; var p = Peep.definition(a); if (p.no || Tests.size(p) < Tests.size(x)) return null;
        if (!(p.op == 0x160 && x.op is 0x160 or 0x162 || p.op == 0x162 && x.op == 0x162)) {
            if (p.op is not (0xa or 0x28a) || p.src.next.kind != 7) return null; long c = p.src.next.val; if (p.op == 0xa ? unchecked((ulong)c) >= (x.op == 0x160 ? 0x80ul : 0x8000ul) : Tests.size(a) * 8 + c != Tests.size(p) * 8) return null;
        }
        if (!a.sym.no && (a.sym.@base.b9 & 0x20) != 0) return null; m.hit("late: a zero extension of a small value is a copy"); x.op = m.vex(0x13b); m.recast(a, x.type); a.phys = Write.part(a.phys.@base, Tests.size(x) * 8, 0)!; return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaTrySignExtendA 1019a0e0 (19b.22): the value of an extension into rax is calculated there</summary>
public static class PpSsaTrySignExtendA {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        Tu a = x.src, d = x.dst; if (Adds.profile(x.m) || Tests.size(x) is not (4 or 8) || !Peep.physical(d) || !Peep.physical(a) || d.phys.@base.id != 1 || a.phys.@base.id == 1 || !PpSsaTryRemoveMOV.rewritten(x, a, d)) return null;
        x.m.hit("late: a value is calculated in rax for its extension"); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaSignExtend 1019a1c0 (19b.23): two sign extensions are one, and one of a value that cannot be negative is a zero extension</summary>
public static class PpSsaSignExtend {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src; if (!Adds.usable(a)) return null; var p = Peep.definition(a); if (p.no) return null;
        switch (p.op) {
            case 0x15b or 0x15d: var s = p.src; if (Tests.size(p.dst) != Tests.size(a) || s.kind != 1 || Peep.writes(p, s) || !Peep.reaches(s, p, x)) return null; m.hit("late: two sign extensions are one"); x.op = m.vex(p.op); Uses.remove(x); x.replace(a, Peep.twin(s)); Uses.add(x); return x;
            case 0x160 or 0x162: if (Tests.size(p.dst) > Tests.size(a)) return null; break;
            case 0x28a: if (p.src.next.kind != 7 || Tests.size(p.dst) != Tests.size(a)) return null; break;
            default: return null;
        }
        m.hit("late: a sign extension of a value that is not negative"); x.op = m.vex(x.op switch { 0x15b => 0x160, 0x15d => 0x162, _ => 0x161 }); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaExtendByteToWord 1019b320 (19b.24): an extension to 2 bytes goes to 4</summary>
public static class PpSsaExtendByteToWord {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu d = x.dst; m.hit("late: an extension to 2 bytes goes to 4"); long type = x.type = Phys.type(Tests.cls(d), 4); d.phys = Write.part(d.phys.@base, 32, 0)!; m.retype(d, 0, type); int n = Uses.count(d);
        for (int i = 0; i < n; i++) { var (o, u) = Uses.of(d).ElementAt(i); if (u.op != 0x52a || o != u.src || Peep.block(u) != Peep.block(x)) continue; m.hit("late: the join behind it goes"); Uses.hand(u.dst, d); Peep.remove(u); break; }
        return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaShl 1019a890 (19b.25): down and up again by the same number clears the low bits</summary>
public static class PpSsaShl {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu d = x.dst, a = x.src, c = a.next; if (!Peep.physical(d) || !Peep.physical(a) || d.phys.@base != a.phys.@base || c.kind != 7 || c.val < 0 || c.val >= Tests.size(x) * 8 || c.val > 0x1f || Uses.count(Adds.condition(x)!) != 0 || !Adds.usable(a)) return null;
        var p = Peep.definition(a); if (p.no || p.op is not (0x21a or 0x28a) || p.src.next.kind != 7 || p.src.next.val != c.val || Uses.count(Adds.condition(p)!) != 0 || Uses.count(p.dst) != 1) return null;
        m.hit("late: down and up again is an and"); x.op = m.vex(0xa); Peep.exchange(x, a, p.src); Peep.remove(p); x.replace(x.src.next, m.num(x.type, unchecked(-1L << (int)c.val))); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaFoldShl 1019c6d0 (19b.26): a shift only addresses ask for goes into their factor</summary>
public static class PpSsaFoldShl {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu d = x.dst, a = x.src; if (!Peep.physical(d) || !Peep.physical(a) || d.phys.@base != a.phys.@base || a.next.kind != 7) return null; int c = unchecked((int)a.next.val); if (c is < 0 or > 4 || Uses.count(Adds.condition(x)!) != 0) return null;
        foreach (var (o, u) in Uses.of(d)) {
            if (Tests.size(o) > Tests.size(x) || !Adds.address(o)) return null; var e = PpSsaAddReg.holder(u, o); Tu i = e.index; if (!i.no && (e.fl & 0xf) != 0 || c == 4 && i.no || !e.@base.no && !i.no && Ssa.link(e.@base) == Ssa.link(i)) return null;
            if (u.dst is { no: false } r && r.next is { no: false } n && n.kind is 1 or 2 && !n.sym.def.no) return null;
        }
        m.hit(c == 4 ? "late: a shift by 4 is a factor and a doubling" : "late: a shift is a factor"); var from = Ssa.link(a);
        for (int j = 0; j < Uses.count(d);) {
            var (o, u) = Uses.of(d).ElementAt(j); if (c != 4) Uses.remove(u);
            foreach (var e in u.dsts().Concat(u.srcs()).Where(e => e.kind is 5 or 6 && (e.fl & 0xf) == 0).ToList()) {
                Tu b = e.@base, i = e.index; if (!(!b.no && Ssa.link(b) == d) && !(!i.no && Ssa.link(i) == d)) continue; if (e.op == 0x4fe) { e.@base = m.tu(0); e.index = b; e.op = m.vex(0x501); } else if (e.op == 0x4ff && Ssa.link(b) == d) { e.@base = i; e.index = b; }
                e.fl = e.fl & ~0xfL | (c == 4 ? 3L : c); if (c == 4) continue; var old = e.index; long type = old.type; var neu = m.copy(from); u.replace(old, neu); if (Tests.size(neu) != (type & 0xfff)) { m.recast(neu, type); neu.phys = Write.part(neu.phys.@base, (type & 0xfff) * 8, 0)!; }
                m.w32(neu.p + 0x14, 0); m.w32(neu.p + 0x18, from.p);
            }
            if (c != 4) Uses.add(u); if (j < Uses.count(d) && Uses.of(d).ElementAt(j).leaf == o) j++;
        }
        if (c == 4) { x.op = m.vex(3); Uses.remove(x); x.replace(a.next, Peep.twin(a)); Uses.add(x); return x; } var next = x.next; Peep.remove(x); return next.prev;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaSar 101a85a0 (19b.27): for size, a signed field of one bit comes from the carry</summary>
public static class PpSsaSar {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu d = x.dst, a = x.src; long w = Tests.size(x) * 8; if (m.T(0xdd08) != 0 || !Peep.physical(d) || !Peep.physical(a) || d.phys.@base != a.phys.@base || a.next.kind != 7 || a.next.val != w - 1 || Uses.count(Adds.condition(x)!) != 0 || !Adds.usable(a)) return null;
        var p = Peep.definition(a); if (p.no || p.op != 0x288 || p.src.next.kind != 7 || Tests.size(p) * 8 != w || p.src.next.val == 0 || p.src.next.val >= w || Peep.block(p) != Peep.block(x)) return null; var f = Adds.condition(p)!; if (Uses.count(f) != 0 || PpSsaTryRemoveMOV.touched(p.next, x.prev, f) || Uses.count(p.dst) != 1) return null;
        m.hit("late: a signed bit comes from the carry"); p.op = m.vex(0x28a); p.src.next.val = w - p.src.next.val; Uses.remove(x); x.op = m.vex(0x21b); x.drop(x.src); x.drop(x.src); var c = m.copy(f); x.append(c); m.w32(c.p + 0x14, 0); m.w32(c.p + 0x18, f.p);
        for (int i = 0; i < 2; i++) { var r = m.use(Phys.leaf(m, d.phys, x.type)); r.next = x.src; x.src = r; } Uses.add(x); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaExtendRotateCFlags 1019e180 (19b.28): a rotation writes all flags when nobody asks</summary>
public static class PpSsaExtendRotateCFlags {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; var f = x.dst.next; if (f.no || !Peep.physical(f) || f.phys.id != 0x16a || Peep.flags(x)) return null; m.hit("late: a rotation writes all flags");
        var g = Phys.leaf(m, m.sy(m.T(0x113f4) + 0x89e4), m.glob(0x103fa2d8)); m.w32(g.p + 0x14, m.u32(f.p + 0x14) & ~3L | 2); if (!g.sym.no && !g.sym.def.no) g.sym = f.sym; x.replaceDst(f, g); m.w32(g.p + 0x18, x.p); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaXOR 1019f400 (19b.29): a register cleared in front of an instruction that writes it anyway</summary>
public static class PpSsaXOR {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; Tu d = x.dst, a = x.src, b = a.next; if (!Peep.physical(d) || !Peep.physical(a) || b.no || !Peep.physical(b) || a.phys.@base != b.phys.@base || a.phys.@base != d.phys.@base || !Adds.usable(d)) return null;
        foreach (var (o, u) in Uses.of(d)) switch (u.op) {
            case 0x5e or 0x62: if (u.dst.phys.no || u.dst.phys.@base != d.phys.@base || u.src == o) return null; break;
            case 0x13e or 0x151 or 0x154 or 0x159 or 0x328 or 0x33c or 0x33e or 0x342: if (u.src.kind == 1 || u.dst.kind != 1) return null; break;
            default: return null;
        }
        m.hit("late: a register is not cleared"); foreach (var (o, u) in Uses.of(d).ToList()) { Uses.removeOne(u, o); m.w32(o.p + 0x18, 0); } var next = x.next; Peep.remove(x); return next;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}
