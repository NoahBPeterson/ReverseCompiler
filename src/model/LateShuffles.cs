using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>PpSsaShuffleToScalar 101ae5c0 (19b.45): a shuffle of which only the lowest lane is read becomes a load of that lane or a move</summary>
public static class PpSsaShuffleToScalar {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
    internal static bool vector(Tu x) => x.cls is 0xc or 0xd or 0xe && x.size <= 0x10;
    /// <summary>what the shuffle puts into the lowest lane: which lane of the first source, and how wide a lane is</summary>
    static (long lane, long wide)? low(Tu x, long control) => x.op switch { 0x28c or 0x3d5 => (control & 1, 8), 0x28d or 0x3d6 => (control & 3, 4), 0x2a8 or 0x3e4 => (1, 8), 0x2aa or 0x3e6 => (0, 8), _ => null };
    internal static void only(Tu x, Tu value, long type) { Uses.remove(x); foreach (var o in x.srcs().ToList()) x.drop(o); value.next = x.src; x.src = value; x.m.regsOf(x, value); Uses.add(x); x.op = Lowering.by(type, true); }
    public static Tu? go(Tu x) {
        if (!vector(x)) return null; var m = x.m; Tu a = x.src, b = a.next, c = b.no ? b : b.next, d = x.dst; if (b.no || !c.no && c.kind != 7) return null;
        if (low(x, c.no ? 0 : c.val & 0xff) is not (long lane, long wide) || d.kind != 1 || !Ssa.operand(d) || Ssa.link(d).no || d.phys.no || d.phys.cls != 1) return null;
        foreach (var (o, u) in Uses.of(d)) if (u.op == 0x52a || o.phys.off != 0 || (Peep.move(u) ? u.size : o.size) > wide) return null;
        var from = Peep.definition(a); if (from.no) return null; Tu s = from.src; bool load = Peep.move(from) && s.kind is 2 or 6 && (s.fl & 0x100) == 0 && s.size >= (lane + 1) * wide && Peep.reaches(s, from, x);
        int count = Uses.count(d); var by = count == 0 ? m.tu(0) : Uses.of(d).First().x; Uses.remove(x); bool still = Uses.count(from.dst) != 0; Uses.add(x);
        // SSE4.1 can store a lane other than the first
        if (m.u8(m.T(0x850) + 0x363) != 0 && lane != 0 && (!load || still) && count == 1 && Peep.move(by) && by.src.kind == 1 && by.dst.kind is 2 or 6 && (x.next == by || Peep.reaches(a, x.next, by))) {
            m.hit("late: the store takes a lane without the shuffle"); Uses.remove(by); by.drop(by.src); var v0 = m.use(a); Tu? k = wide == 4 ? m.num(m.glob(0x103fa2e0), lane) : null; if (k is not null) { k.next = by.src; by.src = k; } v0.next = by.src; by.src = v0;
            by.op = wide == 4 ? 0x247 : 0x145; Uses.add(by); Peep.remove(x); return by.next;
        }
        if (!load) { if (lane != 0) return null; m.hit("late: a shuffle is a move"); only(x, m.use(a), x.type); return x.next; }
        m.hit("late: a shuffle is a load of one lane"); long type = Phys.type(x.cls, wide); var v = m.use(s); m.retype(v, lane * wide, type); only(x, v, type); return x.next;
    }
}
/// <summary>PpSsaShuffleToBroadcast 101b0a50: a shuffle that spreads one lane of a value that is spread already becomes a move</summary>
public static class PpSsaShuffleToBroadcast {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
    static bool twice(Tu x) => x.src is { kind: 1 } a && a.next is { no: false, kind: 1 } b && !Ssa.link(a).no && Ssa.link(a) == Ssa.link(b);
    static bool same(Tu x) => x.src is { kind: 1 } a && a.next is { no: false, kind: 1 } b && Pick.whole(a.phys) == Pick.whole(b.phys);
    /// <summary>PpSsaIsBroadcast 10171fd0 for 16 bytes</summary>
    internal static bool spread(Tu x) => x.op switch {
        0x13f or 0x329 => true, 0x1ff or 0x2b6 or 0x2b7 => same(x), 0x28c or 0x3d5 => twice(x) && (x.src.next.next.val & 3) is 0 or 3, 0x28d or 0x3d6 => twice(x) && (x.src.next.next.val & 0xff) is 0 or 0x55 or 0xaa or 0xff,
        0x2a8 or 0x2aa or 0x3e4 or 0x3e6 => twice(x), 0x2eb or 0x2ec => true, 0x315 => same(x) && x.src.next.next is { kind: 7, val: 1 }, 0x3cc or 0x3e8 or 0x3e9 => same(x), _ => false };
    public static Tu? go(Tu x) {
        var m = x.m; Tu a = x.src, b = a.next, c = b.no ? b : b.next; if (b.no || !c.no && c.kind != 7 || !PpSsaShuffleToScalar.vector(x) || !spread(x)) return null;
        var from = Peep.definition(a); if (from.no) return null;
        if (spread(from) && from.type == x.type) { m.hit("late: a spread value is spread again"); Uses.without(x, b); if (!c.no) Uses.without(x, c); x.op = Lowering.by(x.type, true); return x.next; }
        if (m.u8(m.T(0x850) + 0x363) == 0) return null; long lane = c.no ? 0 : c.val & 0xff; Tu s = from.src; Tu value; long op;
        bool loaded(long wide) => s.kind is 2 or 6 && (s.fl & 0x100) == 0 && s.size >= (lane + 1) * wide && Peep.block(from) == Peep.block(x) && Peep.reaches(s, from, x);
        Tu part(long wide) { var v = m.use(s); m.retype(v, lane * wide, v.type & 0x1f000 | wide); return v; }
        switch (x.op) {
            case 0x28c or 0x3d5 or 0x2a8 or 0x3e4 or 0x2aa or 0x3e6:
                lane = x.op is 0x2a8 or 0x3e4 ? 1 : lane & 1; if ((Peep.move(from) || from.op is 0x33e or 0x154) && loaded(8)) value = part(8); else { if (lane != 0) return null; value = m.use(a); m.retype(value, 0, value.type & 0x1f000 | 8); }
                op = (m.u32(m.at(0x10009fd8 + 8 * x.op)) & 0x4000000) != 0 ? 0x329 : 0x13f; m.hit("late: a shuffle spreads eight bytes"); break;
            case 0x3d6: lane &= 3; if (!(Peep.move(from) || from.op == 0x342) || !loaded(4)) return null; value = part(4); op = 0x2ec; m.hit("late: a shuffle spreads four bytes from memory"); break;
            default: return null;
        }
        Uses.remove(x); foreach (var o in x.srcs().ToList()) x.drop(o); value.next = x.src; x.src = value; m.regsOf(x, value); Uses.add(x); x.op = op; return x.next;
    }
}
/// <summary>PpSsaShuffleToBlend 101b2430: with SSE4.1 or /arch:AVX a shuffle that leaves every lane in its place becomes a blend; so do two forms of the exchange of halves of 32 bytes</summary>
static class PpSsaShuffleToBlend {
    internal static Tu? go(Tu x) {
        var m = x.m; if (m.u8(m.T(0x850) + 0x363) == 0 || x.src.no || x.src.next.no || x.src.next.next is not { no: false, kind: 7 } k) return null;
        bool big = x.type == m.glob(0x103e8184) || x.type == m.glob(0x103e8188) || x.type == m.glob(0x103e818c), vex = (m.glob(0x10009fd8 + 8 * x.op) & 0x4000000) != 0; long take, op;
        switch (x.op) {
            case 0x28c or 0x3d5: take = k.val & (big ? 0xf : 3); if (take != (big ? 10 : 2)) return null; op = vex ? 0x2e6 : 0x241; break;
            case 0x28d or 0x3d6: if ((k.val & 0xff) != 0xe4) return null; take = big ? 0xcc : 0xc; op = vex ? 0x2e7 : 0x242; break;
            case 0x370: if ((k.val & 0xbb) == 0x30) take = 0xc; else if ((k.val & 0xbb) == 0x12) take = 3; else return null; op = 0x2e6; break;
            default: return null;
        }
        m.hit("late: a shuffle becomes a blend"); k.val = take; x.op = m.vex(op); return x.next;
    }
}
/// <summary>PpSsaExtract 101b1cf0, 102cbef4: a store of the upper half, or a lane taken out, of what a shuffle has made reads the shuffle's own source instead; the lowest lane needs no lane number</summary>
static class Extract {
    internal static Tu? go(Tu x) {
        var m = x.m; bool half = x.op is 0x145 or 0x146 or 0x32d or 0x32f; if (!half && x.op is not (0x247 or 0x310) || x.src.no || half && x.dst.kind is not (2 or 6)) return null;
        var o = x.src; Tu? k = o.next is { no: false, kind: 7 } c ? c : null; var d = Peep.definition(o); if (d.no || d.src.no || d.src.next.no) return null; Tu a = d.src, b = a.next, v = b; bool vex = (m.glob(0x10009fd8 + 8 * x.op) & 0x4000000) != 0; long op = x.op, lane = 0;
        if (half) {
            long from; switch (d.op) { case 0x28c or 0x3d5: from = b.next.val & 2; break; case 0x2a8 or 0x3e4: from = 2; break; case 0x2aa or 0x3e6: from = 0; break; default: return null; } if (from == 0) op = vex ? 0x33e : 0x154;
        } else {
            if (d.op is not (0x28d or 0x3d6)) return null; long i = (k is null ? 0 : k.val) & 3; if (i < 2) v = a; lane = (b.next.val & 0xff) >> (int)(2 * i) & 3; if (lane == 0) op = vex ? 0x342 : 0x159;
        }
        if (!Peep.physical(v) || !Ssa.operand(v) || Ssa.link(v).no) return null; var at = Uses.count(Ssa.link(o)) == 1 ? d.next : d; if (at != x && !Peep.reaches(v, at, x)) return null;
        m.hit(half ? "late: half of a shuffle stored without it" : "late: a lane of a shuffle taken without it"); Peep.exchange(x, o, v); if (k is not null) { if (lane != 0) k.val = lane; else Uses.without(x, k); } x.op = m.vex(op); return x.next;
    }
}
