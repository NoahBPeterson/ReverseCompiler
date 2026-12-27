using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>LoSwitch 10155030: a switch becomes a jump through a table of distances from the image's start, or a chain of comparisons</summary>
public sealed partial class Lowering {
    IEnumerable<long> cases(Tu x) { for (long c = m.u32(x.p + 0x40); c != 0; c = m.u32(c + 4)) yield return c; }
    /// <summary>LoForceOprToType 10153fe0 to eight bytes: a smaller value is extended into a temporary of its own</summary>
    Tu whole(Tu x, Tu o, long T) {
        if (o.kind == 7) return m.num(T, Expr.fix(T, o.val)); if (o.size == 8) return o;
        var t = fresh(T); var c = m.copy(o); c.fl &= ~0x40L; convert(m.ins(CONVERT, T, t, x, c)); return t;
    }
    Tu choose(Tu x) {
        long T = m.glob(0x103fa7b8); Tu v; if (x.src.kind is 6 or 7) { v = fresh(T); m.ins(MOV, T, v, x, whole(x, x.src, T)); } else v = whole(x, x.src, T); if ((m.u8(x.p + 0x50) & 1) != 0) return chain(x);
        m.hit("lower: a jump through a table"); var B = fresh(T); m.ins(MOV, T, B, x, image());
        if (twice(x)) { m.hit("lower: a table of bytes in front of the jump table"); var one = table(x, 0x44, m.glob(0x103fa7ac), B, v); v = fresh(T); m.ins(0x160, T, v, x, one); }
        var L = table(x, 0x48, m.glob(0x103fa7c0), B, v); L.fl = L.fl & 0xfffffff2 | 2; var t = fresh(T); m.ins(0x161, T, t, x, L); m.w32(x.p + 0x4c, 0); m.ins(3, T, m.copy(t), x, m.copy(t), m.copy(B)); x.replace(x.src, m.copy(t)); return x;
    }
    internal Tu image() { long f = m.glob(0x103fa6d8); var s = user(f); if (s.no) { s = m.fresh(7); s.@base = s; s.cls = 7; s.type = 0x8000; s.align = 1; named(f, s); } var a = m.make(3, 0x4fd, m.glob(0x103fa7b8)); a.sym = s; return a; }
    /// <summary>a new label that stands in no list: the tables are written behind the function</summary>
    Tu table(Tu x, long at, long T, Tu B, Tu v) {
        var l = m.make(0x1a, 0x590, 0); long s = m.alloc(0x60); m.w8(s + 0x34, 3); m.w8(s + 0x35, 2); m.w32(s + 0x28, m.key()); m.w8(s + 0x47, 1); m.w32(s + 0x37, l.p); m.w32(l.p + 0x2c, s); m.w32(x.p + at, l.p);
        var y = m.fresh(0xb); y.@base = y; y.cls = 0xb; y.type = 0x1004; y.size = 4; m.w32(y.p + 4, s); var e = m.ea(6, 0x4ff, T, y, m.copy(B), m.copy(v), 0, 1); e.aset = 6; m.w8(e.p + 0x3c, (T & 0xfff) == 1 ? 1 : 3); return e;
    }
    /// <summary>SwMdTwoLevelJumpTable 10155540: two tables when the bytes and the short table together are smaller than one table of all values</summary>
    bool twice(Tu x) {
        var C = cases(x).ToList(); long n = C.Select(c => m.u32(c + 0x18)).Distinct().Count(), range = unchecked((uint)(m.i32(C[^1] + 0x14) + 1 - m.i32(C[0] + 0x10))); return n < 0x100 && (uint)(range + 4 * n + 16 + (speed ? 25 : 0)) < (uint)(range * 4);
    }
    /// <summary>SwMdLowerSubSwitch 10155690, 102e01a9: every case takes the distance from the one before away and compares with 0</summary>
    Tu chain(Tu x) {
        long T = x.type, before = 0; var v = fresh(T); m.hit("lower: a switch as a chain"); var last = m.ins(MOV, T, v, x, m.copy(x.src)); last.cut(); last.after(x); bool open = (m.u8(x.p + 0x50) & 2) == 0; var fall = m.tu(m.u32(x.p + 0x3c));
        void behind(long op, params Tu[] s) { var y = m.ins(op, T, m.copy(v), x, s); y.cut(); y.after(last); var f = m.reg(0x9000, physical(0x161)); f.phys = physical(0x161); y.appendDst(f); last = y; }
        foreach (long c in cases(x).ToList()) {
            var to = m.tu(m.u32(c + 0x18)); if (m.u32(c + 4) == 0 && !open) { m.hit("lower: the last case of a chain needs no comparison"); last = tuple(m.jump(to, last)); return end(); }
            long d = unchecked((int)(m.i32(c + 0x10) - before)); if (d == 1) behind(0x75, m.copy(v)); else if (d != 0) behind(0x29e, m.copy(v), m.num(T, d)); before = m.i32(c + 0x10);
            long F = m.glob(0x103f3870); var r = m.reg(F, m.temp(F)); var q = m.ins(0x53d, T, r, x, m.copy(v), m.num(T, 0)); r = q.dst; r.sym.def = q; q.cut(); q.after(last);
            var j = m.jump(to, q); j.op = 0x546; j.cc = 1; j.append(m.copy(r)); j.asks(q); last = j; tuple(j); tuple(q);
        }
        last = tuple(m.jump(fall, last)); return end();
        Tu end() { var n = x.next; x.unhook(); x.remove(); return n; }
    }
}
