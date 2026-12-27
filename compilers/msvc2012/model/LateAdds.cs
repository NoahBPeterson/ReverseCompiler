using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>what the peepholes for additions and addresses share (ch19b.md section 1)</summary>
public static class Adds {
    public static long size(Tu o) => o.type & 0xfff;
    public static bool whole(Tu o) => (o.type >> 12 & 0x1f) is >= 1 and <= 4;
    public static bool usable(Tu o) => !o.no && Ssa.operand(o) && !Ssa.link(o).no;
    public static bool atom(Mem m) => (m.u32(m.T(0x850) + 0x398) & 0x40) != 0;
    public static bool profile(Mem m) => m.T(0x1073c) == 1;
    static Sy flags(Mem m) => m.sy(m.T(0x113f4) + 0x89e4);
    /// <summary>the operand that takes the flags</summary>
    public static Tu? condition(Tu x) => x.dsts().FirstOrDefault(o => o.kind == 1 && !o.phys.no && Free.over(o.phys, flags(x.m)));
    /// <summary>nobody reads the flags of the instruction</summary>
    public static bool quiet(Tu x) => condition(x) is not { } f || Uses.count(f) == 0;
    public static bool address(Tu o) => (o.fl & 0x80) != 0;
    /// <summary>rbp, r13 and their lower halves: such a base costs a displacement byte</summary>
    public static bool dear(Tu o) => o.phys.id is 6 or 0x16 or 0xe or 0x1e;
    /// <summary>may two registers not stand in one address without displacement? (no-three-part flag T+0x115ac)</summary>
    public static bool clash(Tu a, Tu b) => a.m.T(0x115ac) != 0 && a.phys.id != b.phys.id && dear(a) && dear(b);
    /// <summary>a register operand gets another size</summary>
    public static void resize(Tu o, long type) { if (size(o) == (type & 0xfff)) return; o.m.recast(o, type); o.phys = Write.part(o.phys.@base, (int)(type & 0xfff) * 8, 0)!; }
    public static void bind(Tu o, Tu to) { o.m.w32(o.p + 0x14, 0); o.m.w32(o.p + 0x18, to.p); }
    public static bool small(long c) => c is >= int.MinValue and <= int.MaxValue;
    /// <summary>TupleType of an instruction with at least 4 bytes</summary>
    public static long four(long type) => (type & 0xfff) < 4 ? Phys.type(type >> 12 & 0x1f, 4) : type;
}

/// <summary>PpSsaAddReg 100e8cb0 (19b.2): r += q; the addresses with r get q as index</summary>
public static class PpSsaAddReg {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    internal static Tu holder(Tu u, Tu o) => u.dsts().Concat(u.srcs()).First(p => p.kind is 5 or 6 && (p.@base == o || p.index == o));
    public static Tu? go(Tu x) {
        var (m, d, a) = (x.m, x.dst, x.src); if (Adds.profile(m) || !Adds.quiet(x) || !Peep.physical(d) || !Peep.physical(a) || d.phys.@base != a.phys.@base || !Peep.physical(a.next) || !Adds.usable(a) || d.phys.id == 0x15 || Uses.count(d) > 3) return null;
        var q = a.next; foreach (var (o, u) in Uses.of(d)) { if (Adds.size(o) > Adds.size(x) || !Adds.whole(o) || !Adds.address(o)) return null; var p = holder(u, o); if (!p.index.no || !p.msym.no || !Peep.reaches(q, x, u)) return null; }
        Tu first = Ssa.link(a), second = Ssa.link(q); var end = Peep.block(x).end;
        for (int i = 0; i < Uses.count(d);) {
            var (o, u) = Uses.of(d).ElementAt(i); Uses.remove(u); m.hit("late: an added register becomes an index");
            foreach (var p in u.dsts().Concat(u.srcs()).ToList()) if (p.kind is 5 or 6 && !p.@base.no && Ssa.link(p.@base) == d) {
                long type = p.@base.type; bool target = u.dsts().Contains(p); var c = p.kind == 6 ? m.copy(p) : m.make(5, 0x4ff, p.type); Tu b = m.copy(a), n = m.copy(q); b.fl |= 0x80; n.fl |= 0x80; c.op = 0x4ff; c.@base = b; c.index = n; c.disp = p.disp; c.fl = p.kind == 6 ? p.fl & 0x2100 : 0;
                Adds.resize(b, type); Adds.resize(n, type); Adds.bind(b, first); Adds.bind(n, second); if (target) u.replaceDst(p, c); else u.replace(p, c);
            }
            Uses.add(u); if (i < Uses.count(d) && Uses.of(d).ElementAt(i).leaf == o) i++;
        }
        Peep.remove(x); return end;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaALUToLea 10077c70 (19b.3): a pointer that runs in a loop of one block is counted with lea</summary>
public static class PpSsaALUToLea {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    /// <summary>PpSsaIsAGUOperationCandidate 10078c20</summary>
    public static bool candidate(Tu x) {
        var m = x.m; var d = x.dst; if (!Peep.physical(d) && Adds.usable(d) || d.phys.id == 5) return false; bool atom = Adds.atom(m); bool others(Tu def) => Uses.of(def).Any(e => e.x != x && !Adds.address(e.leaf));
        foreach (var s in x.srcs()) if (Peep.physical(s) && Adds.usable(s)) { var v = Peep.definition(s); if (v.no || v.op is not (0x529 or 0x114)) return false; if (Peep.block(v) != Peep.block(x)) { if (!atom) return false; } else if (others(Ssa.link(s))) return false; }
        foreach (var (o, u) in Uses.of(d)) { if (Adds.address(o)) continue; if (u.op != 0x529) return false; if (Peep.block(u) != Peep.block(x)) { if (!atom) return false; } else if (others(u.dst)) return false; }
        if (!atom) { var b = Peep.block(x); for (var t = b.first.next; t != b.end; t = t.next) if (t.instr && t.op is >= 4 and <= 9 or >= 0xee and <= 0xf0 or >= 0x29f and <= 0x2a2) return false; } return true;
    }
    public static Tu? go(Tu x) {
        var (m, d, a) = (x.m, x.dst, x.src); if (Adds.size(x) < 4) return null; bool atom = Adds.atom(m); if (Adds.condition(x) is { } f ? Uses.count(f) != 0 : !d.next.no) return null; if (!Peep.physical(d) || !Peep.physical(a)) return null; var b = a.next;
        if (x.op == 3 && b.kind != 7) { if (!atom || !Peep.physical(b) || !Adds.usable(b)) return null; } else if (x.op == 0x29e && b.kind != 7) return null; if (!Adds.usable(a) || !candidate(x)) return null; long c = 0;
        switch (x.op) {
            case 3: if (b.kind == 7) { c = b.val; x.drop(b); } break;
            case 0x75 or 0xf7: if (!atom && m.T(0xdd08) == 0) return null; c = x.op == 0x75 ? -1 : 1; break;
            case 0x13b: if (d.phys.@base == a.phys.@base) return null; break;
            default: c = unchecked(-b.val); x.drop(b); break;
        }
        m.hit(x.op == 0x13b ? "late: a copy for addresses is a lea" : "late: a running pointer is counted with lea"); if (!d.next.no) x.dropDst(d.next); Tu e; if (!a.next.no) { b = a.next; e = m.ea(5, 0x4ff, a.type, null, a, b, 0, 1); Uses.removeOne(x, b); x.drop(b); } else e = m.ea(5, 0x4fe, x.type, null, a, m.tu(0), c, 1);
        Peep.exchange(x, a, e); x.op = m.vex(0x114); return x.next;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaTryRewriteLea 100793c0 (19b.5): the instruction that makes the base writes the target of the lea</summary>
public static class PpSsaTryRewriteLea {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var (m, d, e) = (x.m, x.dst, x.src); if (Adds.profile(m) || !Peep.physical(d) || e.kind is not (5 or 6) || (e.fl & 0xf) != 0) return null; Tu b = e.@base, i = e.index; if (!i.no && e.disp != 0 || !e.msym.no || b.no || !Peep.physical(b)) return null;
        var (B, D) = (b.phys.@base, d.phys.@base); if (B == D || !i.no && Peep.physical(i) && (i.phys.@base == B || i.phys.@base == D)) return null;
        if (PpSsaTryRemoveMOV.rewritten(x, b, d)) { m.hit("late: the base of a lea is made in its target"); return x; } i = e.index; if (i.no || !Peep.physical(i) || i.phys.@base == D || !PpSsaTryRemoveMOV.rewritten(x, i, d)) return null; m.hit("late: the index of a lea is made in its target"); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaMovAddToLea 100e7380 (19b.7): r = x; r += y is r = &amp;[x + y]</summary>
public static class PpSsaMovAddToLea {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var (m, d, a) = (x.m, x.dst, x.src); var y = a.next; bool number = !y.no && y.kind == 7; if (Adds.profile(m) || x.op == 0x29e && !number || !Adds.quiet(x) || !Peep.physical(d) || !Peep.physical(a) || d.phys.@base != a.phys.@base || !y.no && !number && !Peep.physical(y) || !Adds.usable(a)) return null;
        var c = Peep.definition(a); if (c.no || c.op != 0x13b || !c.dst.next.no || !Peep.physical(c.src)) return null; var s = c.src; if (s.phys.off != s.phys.@base.off || Peep.block(c) != Peep.block(x) || Uses.count(c.dst) > 1 || !y.no && Peep.physical(y) && Adds.clash(s, y)) return null;
        var next = x.next; if (c != x.prev && Peep.changed(c.next, x.prev, s)) { if (!y.no && (!Peep.physical(y) || Peep.changed(c.next, x.prev, y))) return null; m.hit("late: an addition goes up to its copy"); x.cut(); x.after(c); }
        long v = x.op switch { 3 => number ? y.val : 0, 0x29e => unchecked(-y.val), 0x75 => -1, 0xf7 => 1, _ => 0 }; if (!Adds.small(v)) return null; m.hit("late: a copy and an addition are a lea"); Uses.remove(x); long type = Adds.four(x.type); Tu e, from = Ssa.link(s);
        void set(Tu o) { if (Adds.size(o) == (type & 0xfff)) return; o.type = type; o.phys = Write.part(o.phys.@base, (int)(type & 0xfff) * 8, 0)!; } set(s);
        if (!y.no && !number) { set(y); var other = Ssa.link(y); e = m.ea(5, 0x4ff, type, null, y, s, v, 1); Adds.bind(e.@base, other); Adds.bind(e.index, from); } else { e = m.ea(5, 0x4fe, type, null, s, m.tu(0), v, 1); Adds.bind(e.@base, from); }
        if (!y.no) x.drop(y); x.replace(x.src, e); set(x.dst); x.type = type; if (Adds.condition(x) is { } f) x.dropDst(f); x.op = m.vex(0x114); Uses.add(x); Peep.remove(c); return next.prev;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaAddImmed 1007f040 (19b.1): the short form of an addition of a constant, and the constant goes into the readers</summary>
public static class PpSsaAddImmed {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    /// <summary>PpSsaNotUseCarryOverflow 10080510: does the reader of the flags get along without carry and overflow? l, ge, a, be become s, ns, ne, e</summary>
    public static bool signs(Tu f, bool order) {
        int n = Uses.count(f); if (n != 1) return n == 0; var u = Uses.of(f).First().x; long to;
        switch (Peeps.asks(u)) { case 1 or 2 or 0xb or 0xc or 0xd or 0xe: return true; case 4 or 5: return order; case 3: to = 0xb; break; case 6: to = 0xc; break; case 8: to = 2; break; case 9: to = 1; break; default: return false; }
        u.m.hit("late: a condition gets along with sign and zero"); Peeps.change(u, to); return true;
    }
    static bool top(Tu o) => o.kind == 1 && !o.phys.no && o.phys.id == 5;
    static void shorten(Tu x, long same, long other, long up, long down) {
        var m = x.m; var c = x.src.next; if (x.op != same || c.no || c.kind != 7) return; long v = c.val, n = Adds.size(x); var f = Adds.condition(x)!;
        if (v == 0x80 && Uses.count(f) == 0 && !top(x.dst)) { m.hit("late: 128 is -128 the other way round"); c.val = -0x80; x.op = m.vex(other); }
        else if (signs(f, true)) { bool minus = v == -1 || n == 1 && v == 0xff || n == 2 && v == 0xffff || n == 4 && v == 0xffffffff; if (v != 1 && !minus) return; m.hit("late: inc or dec"); x.op = m.vex(minus ? down : up); Uses.without(x, c); }
    }
    public static Tu? go(Tu x) {
        var m = x.m; var f = Adds.condition(x)!; if (x.op is 3 or 0x29e && Adds.size(x) == 1 && Peep.physical(x.dst)) return null; shorten(x, 3, 0x29e, 0xf7, 0x75); shorten(x, 0x29e, 3, 0x75, 0xf7);
        if (Uses.count(f) != 0) return null; Tu d = x.dst, a = x.src; if (!Peep.physical(d) || !Peep.physical(a) || d.phys.@base != a.phys.@base || x.op is 3 or 0x29e && a.next.kind != 7 || !Adds.usable(a) || d.phys.id == 5) return null;
        long c = x.op switch { 3 => a.next.val, 0xf7 => 1, 0x75 => -1, _ => unchecked(-a.next.val) }; if (m.T(0x115ac) != 0 && Uses.count(d) > 5 && c is < -128 or > 127) return null; int copies = 0;
        foreach (var (o, u) in Uses.of(d)) {
            if (Adds.size(o) > Adds.size(x) || !Adds.whole(o)) return null; long sum;
            if (Adds.address(o)) {
                var p = PpSsaAddReg.holder(u, o); sum = p.disp + (p.@base == o ? c : c << (int)(p.fl & 0xf)); if (m.T(0x115ac) != 0 && u.op == 0x114 && p.op == 0x4ff && sum != 0 && p.disp == 0 && p.msym.no) { m.hit("late: a constant stays, the lea has no room"); return null; }
            } else {
                switch (u.op) {
                    case 3 or 0x29e or 0x75 or 0xf7: if (u.op is 3 or 0x29e && u.src.next.kind is not (7 or 8) || !Peep.physical(u.dst) || !Peep.physical(u.src) || u.dst.phys.@base != u.src.phys.@base || !Adds.quiet(u)) return null; break;
                    case 0x13b: if (Adds.size(x) < Adds.size(u) || !Peep.physical(u.dst) || Adds.size(u) is not (4 or 8) || !u.dst.next.no || ++copies > 2) return null; break;
                    default: return null;
                }
                sum = u.op switch { 3 => u.src.next.val + c, 0x75 => 1 - c, 0xf7 => c + 1, 0x13b => c, _ => u.src.next.val - c };
            }
            if (!Adds.small(sum)) return null;
        }
        m.hit($"late: the constant goes into the readers"); var from = Ssa.link(a);
        for (int i = 0; i < Uses.count(d);) { var (o, u) = Uses.of(d).ElementAt(i); Uses.remove(u); into(u); Uses.add(u); if (i < Uses.count(d) && Uses.of(d).ElementAt(i).leaf == o) i++; }
        var next = x.next; Peep.remove(x); return next.prev;

        void into(Tu u) {
            int pass = 0; Tu o = u.dst, after; for (; !o.no || pass++ == 0 && !(o = u.src).no; o = after) {
                after = o.next;
                if (o.kind is 5 or 6) { if (!o.@base.no && Ssa.link(o.@base) == d) o.disp += c; if (!o.index.no && Ssa.link(o.index) == d) o.disp += c << (int)(o.fl & 0xf); continue; }
                if (!Adds.usable(o) || Ssa.link(o) != d) continue; long type = o.type;
                if (!Adds.address(o)) {
                    if (u.op == 0x13b) {
                        m.hit("late: a copy of a sum is a lea"); u.op = m.vex(0x114); var e = m.ea(5, 0x4fe, u.type, null, a, m.tu(0), c, 1); Adds.bind(e.@base, from); e = u.replace(u.src, e); var b = e.@base;
                        if (Adds.size(b) != 8) { long wide = Phys.type(b.type >> 12 & 0x1f, 8); m.retype(b, 0, wide); b.phys = Write.part(b.phys.@base, 64, 0)!; } continue;
                    }
                    var k = u.src.next; switch (u.op) {
                        case 3: k.val += c; break;
                        case 0x75: u.op = m.vex(0x29e); Phys.second(u, m.num(type, 1 - c)); break;
                        case 0xf7: u.op = m.vex(3); Phys.second(u, m.num(type, c + 1)); break;
                        default: k.val -= c; break;
                    }
                    m.hit("late: two constants are added"); Adds.condition(u)!.phys = m.sy(m.T(0x113f4) + 0x89e4); k = u.src.next;
                    if (k.val == 0) {
                        u.op = m.vex(0x13b); if (after == k) after = after.next; u.drop(k);
                        if (Adds.size(x) == 8 && Adds.size(u) == 4) { m.hit("late: a sum of 0 is an and of the register with itself"); u.op = m.vex(0xa); u.append(o); k = u.src.next; m.recast(k, type); k.phys = Write.part(k.phys.@base, (int)(type & 0xfff) * 8, 0)!; Adds.bind(k, from); }
                    }
                }
                var n = u.replace(o, a); Adds.resize(n, type); Adds.bind(n, from);
            }
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaSubToCmp 10196500: a difference nobody reads is a comparison</summary>
public static class PpSsaSubToCmp {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var d = x.dst; if (!Adds.usable(d) || !Peep.physical(d) || Uses.count(d) != 0 || d.phys.id == 5 || !PpSsaAddImmed.signs(Adds.condition(x)!, false)) return null;
        x.m.hit("late: a difference is a comparison"); x.op = x.m.vex(0x32); Uses.remove(x); x.dropDst(d); Uses.add(x); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaLea 1008d760 (19b.4): the addition behind a lea goes into it, a short lea becomes mov or add, and an address goes into its readers</summary>
public static class PpSsaLea {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    /// <summary>MdmOprEncodeCost 10253610: the bytes an address costs</summary>
    static int price(Tu p) {
        if (p.kind is 2 or 3) return p.sym.cls is 3 or 4 or 5 or 6 ? 2 : 3; bool near = p.disp is >= -128 and <= 127; if (p.index.no && p.op != 0x500) return p.disp == 0 ? 0 : near ? 1 : 4;
        return !p.msym.no ? p.op == 0x500 ? 2 : 5 : p.disp == 0 ? 1 : near ? 2 : 5;
    }
    static bool same(Tu x, Tu d, Sy r) => d.phys.id == r.id || Adds.size(x) == 4 && d.phys.id == Write.part(r.@base, 32, 0)!.id;
    static void resize(Tu o, long type) => PpSsaTryRemoveMOV.resize(o, type);
    public static Tu? go(Tu x) {
        var (m, d, e) = (x.m, x.dst, x.src); if (!Peep.physical(d) || !Adds.usable(d) || e.kind is not (5 or 6)) return null; Tu b = e.@base, i = e.index, none = m.tu(0); var s = e.msym; if (b.no || !Peep.physical(b) || b.phys.id == 5) return null; bool three = m.T(0x115ac) != 0;
        if (Uses.count(d) == 1 && Uses.of(d).First().x is var u && Adds.size(u) <= Adds.size(x) && u.dst is { no: false } t && Peep.physical(t) && (i.no || !three || e.disp != 0 || !s.no)) {
            long? sum = u.op switch { 3 when u.src.next.kind == 7 => e.disp + u.src.next.val, 0x29e when u.src.next.kind == 7 => e.disp - u.src.next.val, 0xf7 => e.disp + 1, 0x75 => e.disp - 1, _ => null };
            if (sum is { } n && Adds.small(n) && Adds.quiet(u)) {
                m.hit("late: the addition behind a lea goes into it"); long type = Adds.four(u.type); u.dropDst(t); t.fl &= ~0x40L; x.replaceDst(d, t); m.w32(t.p + 0x18, x.p); resize(t, type); u.remove(); e.disp = n;
                if (n == 0 && i.no && s.no) { m.hit("late: a lea that adds nothing"); var c = Peep.exchange(x, e, plain(b)); resize(c, type); x.type = type; x.op = m.vex(0x13b); } return x;
            }
        }
        if (!Adds.usable(b) || (e.fl & 0xf) != 0) return null; long own = d.type; var from = Ssa.link(b);
        if (s.no) {
            if (i.no) {
                if (e.disp == 0 && !PpSsaALUToLea.candidate(x)) { m.hit("late: a lea without distance is a copy"); Peep.exchange(x, e, plain(b)); x.op = m.vex(0x13b); resize(x.src, own); return x; }
                if (same(x, d, b.phys) && !Peep.flags(x) && !PpSsaALUToLea.candidate(x)) { m.hit("late: a lea on its own base is an addition"); long c = e.disp; Peep.exchange(x, e, plain(b)); x.append(m.num(x.type, c)); Uses.flags(x); x.op = m.vex(3); resize(x.src, own); return x; }
            } else {
                if (e.disp != 0) return null; Tu other; bool keep() => Adds.atom(m) && PpSsaALUToLea.candidate(x);
                if (same(x, d, b.phys) && !Peep.flags(x) && !keep()) { other = plain(i); Peep.exchange(x, e, plain(b)); } else { if (!same(x, d, i.phys) || Peep.flags(x) || keep()) return null; other = plain(b); Peep.exchange(x, e, plain(i)); }
                m.hit("late: a lea of two registers is an addition"); Uses.remove(x); x.append(other); Uses.add(x); Uses.flags(x); x.op = m.vex(3); resize(x.src, own); resize(x.src.next, own); return x;
            }
        } else if (!i.no) return null;
        if (m.T(0xdd08) == 0 && Uses.count(d) > 1) {
            var last = none; int most = price(e) + 2, all = 0; foreach (var (o, w) in Uses.of(d)) if (w.op is not (0x529 or 0x52a) && last != w) { all += Adds.address(o) ? Math.Max(0, price(e) - price(PpSsaAddReg.holder(w, o))) : price(e); if (most <= all) { m.hit("late: for size the lea stays"); return null; } last = w; }
        }
        if (three && Uses.count(d) > 5 && (e.disp is < -128 or > 127 || !s.no)) return null;
        foreach (var (o, w) in Uses.of(d)) {
            if (Adds.size(o) > Adds.size(x)) return null;
            if (Adds.address(o)) {
                var p = PpSsaAddReg.holder(w, o); if (!s.no && !p.msym.no) return null;
                if (three && w.op == 0x114 && (e.op is 0x4fe or 0x501 && p.op == 0x4ff && p.disp == 0 && p.msym.no && (e.disp != 0 || !s.no) || e.op == 0x4ff && e.disp == 0 && s.no && (p.disp != 0 || !p.msym.no))) return null;
            } else if (w.op != 0x13b || !Peep.physical(w.dst) || Adds.size(w) < 4) return null;
            if (!Peep.reaches(b, x, w)) return null;
        }
        bool some = false;
        for (int k = 0; k < Uses.count(d);) { var (o, w) = Uses.of(d).ElementAt(k); Uses.remove(w); into(w); Uses.add(w); if (k < Uses.count(d) && Uses.of(d).ElementAt(k).leaf == o) k++; }
        if (!some) return null; m.hit("late: an address goes into its readers"); var next = x.next; if (Uses.count(d) == 0) Peep.remove(x); return next;

        Tu plain(Tu o) { var c = m.copy(o); m.w32(c.p + 0x14, m.u32(o.p + 0x14)); m.w32(c.p + 0x18, m.u32(o.p + 0x18)); c.fl &= ~0x80L; return c; }
        void into(Tu w) {
            int pass = 0; Tu o = w.dst, after; for (; !o.no || pass++ == 0 && !(o = w.src).no; o = after) {
                after = o.next;
                if (o.kind is 5 or 6) { if (!o.@base.no && Ssa.link(o.@base) == d) { o.disp += e.disp; if (!s.no) o.msym = s; } if (!o.index.no && Ssa.link(o.index) == d) { o.disp += e.disp << (int)(o.fl & 0xf); if (!s.no) o.msym = s; } continue; }
                if (!Adds.usable(o) || Ssa.link(o) != d) continue; long type = o.type; some = true;
                if (Adds.address(o)) { var n = w.replace(o, b); Adds.resize(n, type); Adds.bind(n, from); }
                else { m.hit("late: a copy of an address is made anew"); w.op = m.vex(0x114); var n = w.replace(o, e); if (Adds.size(n) != (type & 0xfff)) { n.type = n.type & ~0x1ffffL | type & 0x1ffff; Adds.resize(n.@base, type); } Adds.bind(n.@base, from); }
            }
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}
