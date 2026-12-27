using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>PpSsaSplitComplexLea 100e7920 (19b.6): a lea has two parts</summary>
public static class PpSsaSplitComplexLea {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    /// <summary>PpSsaOperandTupleIsLive 100e5300: is the value still read behind the instruction? 31 instructions are looked at, a block border counts as yes</summary>
    public static bool live(Tu x, Tu o) {
        var end = new Bl(x.m, x.m.u32(x.m.u32(x.m.func + 8) + 4)).end.next; int n = 0;
        for (var t = x.next; !t.no && t != end && t.kind != 0x19; t = t.next) { if (!t.instr) continue; if (t.srcs().Any(s => s.meets(o))) return true; if (t.dsts().Any(d => d.covers(o))) return false; if (++n > 30) break; }
        return true;
    }
    /// <summary>a new instruction in front of another one, with its own definition number</summary>
    internal static Tu fresh(Tu at, long op, long type, Tu d, Tu s) { var m = at.m; var x = m.ins(op, type, d, at, s); Uses.define(x.dst, x); m.w32(x.p + 0x2c, m.u32(at.p + 0x2c)); Uses.add(x); return x; }
    static void adds(Tu x) { x.op = x.m.vex(3); Uses.flags(x); }
    static void size(Tu o, long type) => PpSsaTryRemoveMOV.resize(o, type);
    public static Tu? go(Tu x) {
        var m = x.m; Tu d = x.dst, e = x.src, none = m.tu(0); if (m.T(0x115ac) == 0 || !Peep.physical(d) || !Adds.usable(d) || e.kind != 5) return null; Tu b = e.@base, i = e.index; var s = e.msym; long c = e.disp, type = x.type, k = e.fl & 0xf;
        Tu scaled(long op, long t, Sy? v, long dist, Tu a, Tu n, long f) { var z = m.ea(5, op, t, v, a, n, dist, 1); z.fl = z.fl & ~0xfL | f; return z; }
        void first(Tu o) { o = m.use(o); o.next = x.src; x.src = o; m.regsOf(x, o); }
        if (e.op == 0x500) {
            if (!Peep.physical(i) || c != 0) return null;
            if (i.phys.@base == d.phys.@base) { d = none; for (int n = 1; n <= 16 && d.no; n++) { var r = m.sy(m.T(0x113f4) + 100 * n); var o = Phys.leaf(m, r, m.glob(0x103fa2dc)); if (!live(x, o)) d = o; } if (d.no) return null; m.hit("late: a free register for an address"); size(d, type); }
            m.hit("late: symbol and index are two steps"); var a = m.make(3, 0x4fc, m.T(0xdca0)); a.sym = s; var y = fresh(x, 0x114, type, d, a); Uses.remove(x);
            if (k == 0 && !Peep.flags(x)) {
                if (i.phys.@base == x.dst.phys.@base) { adds(x); x.replace(e, i); size(x.src, type); x.append(y.dst); Adds.bind(x.src.next, y.dst); }
                else { adds(x); var o = m.copy(i); o.fl &= ~0x80L; x.replace(e, y.dst); Adds.bind(x.src, y.dst); x.append(o); size(x.src.next, type); }
            } else { var z = scaled(0x4ff, type, null, 0, y.dst, i, k); x.replace(e, z); Adds.bind(z.@base, y.dst); }
        } else {
            if (b.no || !Peep.physical(b) || b.phys.id == 5 || i.no) return null;
            if (c == 0 && s.no) {
                if (!Adds.dear(b)) return null; if (k == 0 && !Adds.dear(i)) { m.hit("late: base and index change places"); e.@base = i; e.index = b; return x; }
                if (k == 0 && b.phys.id == i.phys.id) { m.hit("late: a register twice is twice the register"); Uses.remove(x); x.replace(e, scaled(0x501, e.type, null, 0, none, i, 1)); }
                else {
                    if (Peep.flags(x) || Adds.size(b) != Adds.size(d)) return null; long n = d.phys.id;
                    if (k != 0) { if (n == b.phys.id) return null; m.hit("late: a scaled index and a base are two steps"); Uses.remove(x); adds(x); var y = fresh(x, 0x114, type, d, scaled(0x501, type, null, 0, none, i, k)); first(d); x.replace(e, b); Adds.bind(x.src, y.dst); }
                    else {
                        Uses.remove(x); adds(x); if (n == b.phys.id) { first(b); x.replace(e, i); } else if (n == i.phys.id) { first(i); x.replace(e, b); }
                        else { m.hit("late: two dear registers are mov and add"); var y = fresh(x, 0x13b, type, d, b); first(d); x.replace(e, i); Adds.bind(x.src, y.dst); }
                    }
                }
            } else if (Peep.physical(i) && b.phys.id == i.phys.id && k == 0) { m.hit("late: a register twice is twice the register"); Uses.remove(x); x.replace(e, scaled(0x501, e.type, s.no ? null : s, c, none, i, 1)); }
            else {
                m.hit("late: base, index and distance are two steps"); var y = m.ins(0x114, type, d, x, e); y.src.disp = 0; y.src.msym = m.sy(0); Uses.define(y.dst, y); m.w32(y.p + 0x2c, m.u32(x.p + 0x2c)); Uses.add(y); Uses.remove(x);
                if (s.no && !Peep.flags(x)) { adds(x); x.replace(e, y.dst); Adds.bind(x.src, y.dst); x.append(m.num(type, c)); } else { var z = m.ea(5, 0x4fe, type, s.no ? null : s, y.dst, none, c, 1); x.replace(e, z); Adds.bind(z.@base, y.dst); }
            }
        }
        Uses.add(x); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaRetargetAddImmed 10075800 (19b.8): (x + c) + y is (y + c) + x when x is ready later than y</summary>
public static class PpSsaRetargetAddImmed {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    /// <summary>PpSsaDependencyDepth 1007fc20</summary>
    static int depth(Tu o, int limit) {
        if (limit <= 0 || !Adds.usable(o)) return 0; var v = Peep.definition(o); if (v.no) return 0; if (!v.instr) return 1; if (v.op == 0x529) return 10; int cost = v.op != 0x52a ? 1 : 0; limit -= cost; if (limit <= 0) return cost; int most = 0;
        foreach (var s in v.srcs()) if (s.kind == 1 || Adds.address(s)) { most = Math.Max(most, depth(s, limit)); if (most >= limit) break; } return most > limit ? most : most + cost;
    }
    static bool written(Tu a, Tu b, Tu o) { for (var end = b.next; a != end; a = a.next) if (a.instr && a.dsts().Any(d => d.meets(o))) return true; return false; }
    static bool plain(Tu o) => !o.no && Adds.usable(o) && Peep.physical(o);
    public static Tu? go(Tu x) {
        var m = x.m; Tu d = x.dst, a = x.src, none = m.tu(0), k = a.next; long c; Sy? s = null; bool far = false;
        switch (x.op) {
            case 3 or 0x29e: if (k.kind != 7) return null; c = x.op == 3 ? k.val : unchecked(-k.val); break; case 0xf7: c = 1; break; case 0x75: c = -1; break;
            case 0x114: if (a.kind != 5) return null; c = a.disp; s = a.msym.no ? null : a.msym; if (c == 0 && s is null) return null; if (a.op == 0x4fe) a = a.@base; else if (a.op == 0x501) a = a.index; else return null; far = true; break;
            default: if (k.kind != 7) return null; c = unchecked(-k.val); break;
        }
        if (!plain(d) || d.phys.id == 5 || !plain(a) || far && d.phys.@base == a.phys.@base || Uses.count(d) != 1 || !far && !Adds.quiet(x)) return null; var (o, u) = Uses.of(d).First(); Tu y;
        if (u.op == 3) { if (!Adds.quiet(u) || o != u.src) return null; y = u.src.next; if (!plain(y) || y.phys.@base == d.phys.@base) return null; }
        else if (u.op == 0x114) { var p = u.src; if (p.kind != 5 || p.op != 0x4ff || far && x.src.op == 0x501 && (p.fl & 0xf) != 0) return null; y = o == p.@base ? p.index : p.@base; if (!plain(y)) return null; } else return null;
        if (Adds.size(y) != Adds.size(a) || Adds.size(x) < Adds.size(u) || Peep.block(u) != Peep.block(x)) return null; bool live(Tu z) => PpSsaSplitComplexLea.live(u, z);
        if (far) { if (written(x, u.prev, y) || written(x, u.prev, a)) return null; }
        else { if (live(y)) { var v = Ssa.link(y); if (Uses.count(v) != 1 || Ssa.link(v) is not { no: false, instr: true } w || Peep.block(w) != Peep.block(u)) return null; } if (PpSsaTryRemoveMOV.touched(x, u.prev, y)) return null; }
        int mine = depth(a, 8), other = depth(y, 8); if (live(a)) mine++; if (live(y)) other++; if (other >= mine) { m.hit("late: the constant is with the right addend"); return null; }
        m.hit(far ? "late: a constant in a lea goes to the other addend" : "late: a constant goes to the other addend"); Uses.remove(x); Uses.remove(u); long number = m.u32(d.p + 0x14);
        Tu sum(Tu old, Tu b, Tu i, long f, bool keep = true) { var z = m.ea(5, 0x4ff, old.type, keep && !old.msym.no ? old.msym : null, b, i, keep ? old.disp : 0, 1); z.fl = z.fl & ~0xfL | f; return z; }
        Tu loose(Tu z) { var w = m.copy(z); m.w32(w.p + 0x14, m.u32(z.p + 0x14)); m.w32(w.p + 0x18, m.u32(z.p + 0x18)); return w; }
        void defines(Tu r) { m.w32(r.p + 0x14, number); m.w32(r.p + 0x18, x.p); }
        if (u.op == 0x114) {
            var old = u.src; long f = old.fl & 0xf;
            if (far) {
                Tu z; if (x.src.op == 0x4fe && old.index == o) { var t = m.ea(5, 0x4fe, x.src.type, null, y, none, c << (int)f, 1); var w = loose(a); x.replace(x.src, t); z = sum(old, d, w, f); }
                else { Tu t; long g = 0; if (f != 0) { t = m.ea(5, 0x501, x.src.type, s, none, y, c, 1); t.fl = t.fl & ~0xfL | f; } else { t = m.ea(5, 0x4fe, x.src.type, s, y, none, c, 1); g = x.src.fl & 0xf; } var w = loose(a); x.replace(x.src, t); z = sum(old, d, w, g); }
                u.replace(old, z); Adds.bind(z.@base, d);
            } else if (f != 0 && y != old.@base) {
                m.hit("late: the other addend is scaled and gets the constant"); var r = x.replaceDst(d, y); x.dropDst(r.next); x.drop(a); a.fl &= ~0x40L; var t = m.ea(5, 0x501, x.type, null, none, r, c, 1); t.fl = t.fl & ~0xfL | f; if (x.op is 3 or 0x29e) x.drop(x.src); x.append(t); x.op = m.vex(0x114);
                var z = sum(old, r, a, 0); u.replace(old, z); defines(r); m.w32(z.@base.p + 0x18, r.p);
            } else {
                var r = x.replaceDst(d, y); x.drop(a); a.fl &= ~0x40L; first(x, r);
                if (f != 0) {
                    long n = c << (int)f; switch (x.op) { case 0xf7: x.append(m.num(x.type, n)); x.op = m.vex(3); break; case 3: x.replace(x.src.next, m.num(x.type, n)); break; case 0x75: x.append(m.num(x.type, -n)); x.op = m.vex(0x29e); break; default: x.replace(x.src.next, m.num(x.type, -n)); break; }
                    Adds.condition(x)!.phys = m.sy(m.T(0x113f4) + 0x89e4);
                }
                var z = sum(old, r, a, f); u.replace(old, z); defines(r); m.w32(z.@base.p + 0x18, r.p);
            }
        } else if (far) {
            var t = m.ea(5, 0x4fe, x.src.type, s, y, none, c, 1); long f = x.src.fl & 0xf;
            if (f != 0) { var w = loose(a); x.replace(x.src, t); var old = u.src; var z = sum(old, d, w, f, false); u.drop(y); u.replace(u.src, z); u.op = m.vex(0x114); u.dropDst(u.dst.next); Adds.bind(z.@base, d); }
            else { u.replace(y, a); x.replace(x.src, t); }
        } else { var r = x.replaceDst(x.dst, y); x.drop(a); a.fl &= ~0x40L; u.drop(y); y.fl &= ~0x40L; first(x, y); u.replace(u.src, r); first(u, a); defines(r); m.w32(u.src.next.p + 0x18, r.p); }
        Uses.add(x); Uses.add(u); return x;
        void first(Tu t, Tu z) { z = m.use(z); z.next = t.src; t.src = z; }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaHoistAddImmed 1021f1b0 (19b.9): a constant that is added at the end is added earlier</summary>
public static class PpSsaHoistAddImmed {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    static bool plain(Tu o) => !o.no && Adds.usable(o) && Peep.physical(o);
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, k = a.next, none = m.tu(0); long c = 0; Sy? s = null; bool far = false;
        switch (x.op) {
            case 3: if (k.kind == 7) c = unchecked((int)k.val); else if (k.kind == 3) s = k.sym; else return null; break; case 0x75: c = -1; break; case 0xf7: c = 1; break; case 0x29e: if (k.kind != 7) return null; c = unchecked((int)-k.val); break;
            case 0x114: if (a.kind != 5 || a.op != 0x4fe) return null; c = a.disp; s = a.msym.no ? null : a.msym; if (c == 0 && s is null) return null; far = true; break; default: return null;
        }
        var from = far ? a.@base : a; if (!plain(from) || x.dst.phys.id == 5 || !far && !Adds.quiet(x)) return null; var d = Ssa.link(from); if (Uses.count(d) > 1) return null; var p = Ssa.link(d);
        if (p.op == 0x114) {
            var e = p.src; if (e.kind != 5 || e.@base.no || e.index.no || e.disp != 0 || !e.msym.no || Adds.size(p) < Adds.size(x)) return null; int f = (int)(e.fl & 0xf); Tu b = e.@base, i = e.index; bool twice = f == 0 && Peep.physical(b) && Peep.physical(i) && b.phys.id == i.phys.id, byBase = false, dead = false, both = false, scaled = false;
            if (twice) { if (!Peep.reaches(b, p, x)) return null; }
            else {
                if (Adds.size(far ? from : x) != Adds.size(b)) return null;
                if (s is null && f != 0) { dead = p.dst.phys.p != i.phys.p && !PpSsaSplitComplexLea.live(p, i); if (i.phys.p == b.phys.p) both = c % ((1 << f) + 1) == 0; if (p.dst.phys.p != b.phys.p || dead) scaled = c % (1 << f) == 0; }
                byBase = Peep.reaches(b, p, x); if (!byBase && (f != 0 || !Peep.reaches(i, p, x))) return null;
            }
            if (x.op is 3 or 0x29e) x.drop(k); Uses.remove(p); Uses.remove(x); Tu scale(Tu z, long n) { z.fl = z.fl & ~0xfL | n; return z; }
            if (twice) { m.hit("late: twice a register and a constant are one lea"); x.op = 0x114; x.replace(x.src, scale(m.ea(5, 0x501, e.type, s, none, i, c, 1), 1)); p.remove(); }
            else if (!scaled && !both) {
                m.hit(byBase ? "late: the constant goes up, the base comes down" : "late: the constant goes up, the index comes down"); if (!far) x.op = 3; var down = byBase ? b : i; if (far) x.replace(x.src, m.ea(5, 0x4ff, x.src.type, null, from, down, 0, 1)); else { x.append(down); }
                p.replace(e, byBase ? f == 0 ? m.ea(5, 0x4fe, e.type, s, i, none, c, 1) : scale(m.ea(5, 0x501, e.type, s, none, i, c, 1), f) : m.ea(5, 0x4fe, e.type, s, b, none, c, 1)); Uses.add(p);
            } else {
                m.hit(both ? "late: the constant goes in front of both parts" : "late: the constant goes in front of the scale"); long part = c / ((1 << f) + (both ? 1 : 0)), type = i.type; bool own = dead && (both || i.phys.p != b.phys.p);
                var q = PpSsaSplitComplexLea.fresh(p, 0x114, type, own ? Ssa.link(i) : p.dst, m.ea(5, 0x4fe, type, null, i, none, part, 1)); var z = scale(m.ea(5, 0x4ff, type, null, both ? q.dst : b, q.dst, 0, 1), f); p.replace(e, z); Adds.bind(z.index, q.dst); if (both) Adds.bind(z.@base, q.dst); Uses.add(p);
                x.op = 0x13b; if (Adds.condition(x) is { } t) x.dropDst(t); if (far) { var w = m.copy(from); m.w32(w.p + 0x14, m.u32(from.p + 0x14)); m.w32(w.p + 0x18, d.p); w.fl &= ~0x80L; m.retype(w, 0, x.dst.type); x.replace(x.src, w); }
            }
        } else {
            if (p.op != 3) return null; var r = p.src.next; if (far ? r.kind != 1 : r.kind is not (>= 1 and <= 6)) return null; if (Adds.size(from) != Adds.size(r) || !Peep.reaches(r, p, x) || !Adds.quiet(p)) return null; m.hit("late: two additions change places"); Uses.remove(p); Uses.remove(x);
            if (!far) {
                p.drop(r); r.fl &= ~0x40L; if (x.op is 3 or 0x29e) { x.drop(k); k.fl &= ~0x40L; p.append(k); } x.append(r); p.op = m.vex(x.op); x.op = 3; Adds.condition(x)!.phys = m.sy(m.T(0x113f4) + 0x89e4);
            } else { x.replace(x.src, m.ea(5, 0x4ff, x.src.type, null, from, r, 0, 1)); if (s is null) p.replace(r, m.num(p.type, c)); else { m.hit("late: a symbol goes up"); var z = m.ea(5, 0x4fe, p.type, s, p.src, none, c, 1); p.drop(r); p.replace(p.src, z); p.op = 0x114; } }
            Uses.add(p);
        }
        Uses.add(x); return x;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaXADD 1019e230 (19b.10): the old value of an exchange-and-add is changed by the same amount, only the flags are read: a plain locked addition</summary>
public static class PpSsaXADD {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var m = x.m; var old = x.dst.next;
        foreach (var (o, u) in Uses.of(old)) {
            if (u.op is not (0xf7 or 0x75 or 3) || u.dst.kind != 1 || Uses.count(u.dst) != 0 || Peep.block(u) != Peep.block(x)) continue; Tu k = u.op == 3 ? o == u.src ? u.src.next : u.src : m.tu(0); if (u.op == 3 && k.kind != 7) continue;
            var v = Peep.definition(x.src.next); if (v.no) continue; while (v.op == 0x13b && v.src.kind == 1 && Peep.definition(v.src) is { no: false } w) v = w; if (!Peep.move(v) || v.src.kind != 7) continue; var c = v.src; if (u.op == 3 ? c.cmp(k) != 0 : c.val != (u.op == 0xf7 ? 1 : -1)) continue;
            Tu t = x.next; while (!t.no && !(t.instr && (t == u || Adds.condition(t) is not null))) t = t.next; if (t != u) continue;
            m.hit("late: a locked addition without the old value"); var f = Adds.condition(u)!; u.dropDst(f); f.fl &= ~0x40L; x.replaceDst(Adds.condition(x)!, f); m.w32(f.p + 0x18, x.p); Peep.remove(u); bool locks = x.op == 0x126;
            if (Uses.count(old) == 0) {
                x.dropDst(old); long op = locks ? 0x11f : 3; bool one = false; if (Uses.count(f) == 1 && Uses.of(f).First().x is { op: 0xff } j && c.val is 1 or -1 && (Peeps.asks(j) is 1 or 2)) { one = true; op = c.val == 1 ? locks ? 0x123 : 0xf7 : locks ? 0x124 : 0x75; }
                x.op = m.vex(op); if (one) { Uses.without(x, x.src.next); } else Peep.exchange(x, x.src.next, c); if (Uses.count(v.dst) == 0) Peep.remove(v);
            }
            return x.prev;
        }
        return null;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}
