using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>PpSsaBlockSIMD 1007e0e0 for real numbers: four floats or two doubles that lie side by side and are made the same way are loaded, calculated and stored as one vector. A row is one store with the chain of instructions that makes its value (column 0 = the store), the column the same step of every row</summary>
public sealed class Rows {
    readonly Mem m; readonly List<List<Tu>> rows = []; readonly long n, type, total; readonly bool avx; int low, high, cols; readonly Tu[] first = new Tu[10], last = new Tu[10]; readonly Tu?[] packed = new Tu?[10]; Tu? result;
    /// <summary>PpSsaInitChaintbl 1007eb50: 16 bytes together; with /arch:AVX two vectors of 16 bytes become one of 32</summary>
    Rows(Tu x) { m = x.m; avx = Avx(m); n = Tests.size(x.dst); total = n == 16 ? 32 : 16; type = n == 16 ? x.dst.type & 0x1f000 | 32 : m.glob(n == 8 ? 0x103fa2f8 : 0x103fa2f4); }
    static bool Avx(Mem m) => m.u8(m.T(0x850) + 0x364) != 0;
    long dope(Tu x) => m.glob(0x10009fd8 + 8 * x.op);
    /// <summary>one source only: moves, square roots</summary>
    bool single(Tu x) => (dope(x) & 0x800) != 0 && m.u8(m.at(0x1000db60) + x.op) == 2;
    bool commutes(Tu x) => (dope(x) & 0x1000) != 0;
    static bool place(Tu o) => PpSsaCombineStores.place(o); static long start(Tu o) => o.kind == 6 ? Peep.start(o) : o.sym.off;
    static bool known(Tu o) => Peep.physical(o) && Ssa.operand(o) && !Ssa.link(o).no; static int uses(Tu o) => Uses.count(Ssa.link(o));
    /// <summary>PpSsaHasMemLeaf 101a3830</summary>
    static Tu? memory(Tu x) => !x.dst.no && place(x.dst) ? x.dst : x.srcs().FirstOrDefault(place);
    /// <summary>PpSsaAreMemsCompatible 1007db50; `room` = 0: the distance does not count</summary>
    static bool near(Tu a, Tu b, long room) => place(a) && place(b) && (a.kind == 6) == (b.kind == 6) && (a.kind == 6 ? Peep.compatible(a, b) : a.sym.@base == b.sym.@base) && (room == 0 || Tests.size(a) == Tests.size(b) && Math.Abs(start(a) - start(b)) < room);
    /// <summary>PpSsaTup1Dominates2 1007da90 inside one block</summary>
    static bool before(Tu a, Tu b) { for (var x = a; !x.no; x = x.next) if (x == b) return true; return false; }
    static bool changed(Tu a, Tu b, Tu o) => Peep.changed(a, b, o);
    /// <summary>MscIsMisAligned 10171b90 for 16 or 32 bytes</summary>
    bool crooked(Tu o) => (o.kind == 6 ? Math.Max(1, o.m.u8(o.p + 0x3c)) : o.kind == 2 ? o.m.u8(o.sym.p + 0x30) : total == 32 ? 6 : 5) < (total == 32 ? 6 : 5);
    /// <summary>MscIsFloatOrVectorConstant 10068180: the bytes of a constant of the pool</summary>
    static byte[]? constant(Tu o) => Grg.bytes(o) is { } v ? v.Length < 32 ? [.. v, .. new byte[32 - v.Length]] : v : null;
    /// <summary>PpSsaGetPackedOpcode 10171740: the same operation on a whole vector, 0 when there is none</summary>
    long twin(Tu x) {
        switch (x.op) {
            case 6: return 4; case 7: return 5; case 0x79: return 0x77; case 0x7a: return 0x78; case 0x166: return 0x164; case 0x167: return 0x165; case 0x294 or 0x296: return 0x294; case 0x295 or 0x297: return 0x295; case 0x2a1: return 0x29f; case 0x2a2: return 0x2a0;
            case 0x2d6 or 0x2d8: return 0x2d6; case 0x2d7 or 0x2d9: return 0x2d7; case 0x309 or 0x30b: return 0x309; case 0x30a or 0x30c: return 0x30a; case 0x347 or 0x349: return 0x347; case 0x348 or 0x34a: return 0x348; case 0x3d7 or 0x3d9: return 0x3d7; case 0x3d8 or 0x3da: return 0x3d8;
            case 0x3dc or 0x3de: return 0x3dc; case 0x3dd or 0x3df: return 0x3dd; case 0xd or 0xe or 0x2b6 or 0x2b7 or 0x2e4 or 0x2e5 or 0x3e8 or 0x3e9: return x.op;
        }
        if (!Peep.move(x)) return 0; if ((x.type >> 12 & 0x1f) is >= 1 and <= 4) return 0x13b; var o = Peep.physical(x.src) ? x.dst : x.src; return crooked(o) && constant(o) is null ? 0x15f : 0x13d;
    }

    // ---- collecting
    /// <summary>PpSsaFindChainFromStore 1007dac0</summary>
    bool follow(Tu store, int row) {
        if (!add(store, row)) return false; int c = uses(store.src); return c == 1 ? climb(Peep.definition(store.src), row) : n * c >= total;
    }
    /// <summary>PpSsaAddStoreToChaintbl 1007dc00</summary>
    bool add(Tu x, int row) {
        if (row >= 4) return false; int c = uses(x.src); if (row != 0 && c != uses(rows[0][0].src)) return false;
        if (c != 1) { if (n * c < total) return false; if (row == 0) { if (!spreads(Peep.definition(x.src))) return false; } else if (Ssa.link(x.src) != Ssa.link(rows[0][0].src)) return false; }
        if (row == 0) { rows.Add([x]); cols = 1; low = high = 0; first[0] = last[0] = x; return true; }
        long at = start(x.dst), a = start(rows[low][0].dst); if (at < a) { low = row; a = at; } long b = start(rows[high][0].dst); if (at > b) { high = row; b = at; }
        if (b - a <= 0 || b - a >= total || (at - a) % n != 0 || (b - at) % n != 0 || rows.Any(r => start(r[0].dst) == at)) return false;
        if (before(x, first[0])) first[0] = x; if (before(last[0], x)) last[0] = x; rows.Add([x]); return true;
    }
    /// <summary>PpSsaFindChainFromStoreHelper 10171530: up from the stored value as long as it is used once</summary>
    bool climb(Tu x, int row) {
        for (int i = 1; ; i++) {
            if (x.no || Peep.block(x) != Peep.block(rows[row][0]) || twin(x) == 0) return false; var o = memory(x); if (o is not null && ((o.fl & 0x100) != 0 || Tests.size(o) != n)) return false;
            if (!single(x)) { var b = x.src.next; if (known(b)) { if (uses(b) * n < total || row == 0 && !spreads(Peep.definition(b))) return false; } else if (o is null || o != b) return false; }
            var a = x.src; if (o is null || o != a) {
                if (!known(a)) return false; int c = uses(a); if (c * n < total) { if (c != 1 || !enter(x, row, i)) return false; x = Peep.definition(a); continue; }
                if (row == 0 && !spreads(Peep.definition(a))) return false;
            }
            return enter(x, row, i);
        }
    }
    /// <summary>PpSsaAddTupleToChaintbl 101718e0: the step has to be the one the first row has there</summary>
    bool enter(Tu x, int row, int i) {
        var top = rows[0]; if (row == 0) { if (cols >= 10) return false; first[cols] = last[cols] = x; top.Add(x); cols++; return true; } if (i >= cols) return false;
        long d = start(top[0].dst) - start(rows[row][0].dst); var y = top[i]; if (Peep.block(y) != Peep.block(x) || y.op != x.op && !(Peep.move(y) && Peep.move(x))) return false;
        if (single(x)) { if (!alike(y.src, x.src, d)) { if (!crossed(top[i - 1], rows[row][i - 1]) || !alike(top[i - 1].src.next, x.src, d)) return false; m.hit("late: a group of floats, the loads of a pair exchanged"); } }
        else {
            if (!alike(y.src, x.src, d)) return false; if (!alike(y.src.next, x.src.next, d)) { if (i + 1 >= cols || !crossed(y, x) || !alike(top[i + 1].src, x.src.next, d)) return false; }
        }
        if (before(x, first[i])) first[i] = x; if (before(last[i], x)) last[i] = x; rows[row].Add(x); return true;
    }
    /// <summary>PpSsaAreSrcsCompatible 10171cf0</summary>
    bool alike(Tu a, Tu b, long d) {
        if (Peep.physical(b)) { if (!Peep.physical(a) || !known(b) || !known(a)) return false; int c = uses(b); return c == uses(a) && (n * c < total || Ssa.link(a) == Ssa.link(b)); }
        return !a.no && !b.no && place(a) && place(b) && (constant(a) is not null && constant(b) is not null || near(a, b, total) && d == start(a) - start(b));
    }
    /// <summary>PpSsaAreBinaryOpsMatched 10172560: a + b beside b + a, where both first operands are loads</summary>
    bool crossed(Tu a, Tu b) {
        if (!commutes(a) || !commutes(b) || a.op != b.op) return false; Tu p = b.src.next, q = a.src.next, f = Peep.definition(b.src), g; if (f.no || !Peep.move(f) || uses(b.src) != 1) return false; g = Peep.definition(a.src); if (g.no || uses(a.src) != 1) return false;
        if (known(p)) { if (!Peep.move(g) || !known(g.src) || Ssa.link(g.src) != Ssa.link(p)) return false; } else if (!place(p) || !near(g.src, p, total)) return false;
        if (known(q)) { if (!known(f.src) || Ssa.link(f.src) != Ssa.link(q)) return false; } else if (!place(q) || !near(f.src, q, total)) return false;
        return !(changed(f, b.prev, f.src) || changed(f, b.prev, p) || changed(g, a.prev, g.src) || changed(g, a.prev, q));
    }

    // ---- one value in every lane
    static bool same(Tu a) => a.kind == 1 && a.next.kind == 1 && known(a) && Ssa.link(a) == Ssa.link(a.next);
    static bool twice(Tu a) => a.kind == 1 && a.next.kind == 1 && Pick.whole(a.phys) == Pick.whole(a.next.phys);
    /// <summary>PpSsaIsBroadcast 10171fd0: every lane of 16 or 32 bytes holds the same already</summary>
    bool spread(Tu x) {
        switch (x.op) {
            case 0x2eb or 0x2ec: return true; case 0x3cc or 0x3e8 or 0x3e9: return twice(x.src); case 0x315: return twice(x.src) && x.src.next.next is { kind: 7, val: 1 };
        }
        if (total == 16) switch (x.op) {
            case 0x13f or 0x329: return true; case 0x1ff or 0x2b6 or 0x2b7: return twice(x.src); case 0x28c or 0x3d5: return same(x.src) && (x.src.next.next.val & 3) is 0 or 3;
            case 0x28d or 0x3d6: return same(x.src) && (x.src.next.next.val & 0xff) is 0 or 0x55 or 0xaa or 0xff; case 0x2a8 or 0x2aa or 0x3e4 or 0x3e6: return same(x.src);
        }
        return false;
    }
    bool repeats(byte[] v, long n) { for (long i = n; i < total; i++) if (v[i] != v[i - n]) return false; return true; }
    /// <summary>PpSsaCanBroadcast 10171e80</summary>
    bool spreads(Tu x) {
        if (x.no) throw new NotImplementedException("PpSsaCanBroadcast of a value from outside"); if (spread(x)) return true; if (Peep.move(x) && constant(x.src) is { } v && Grg.bytes(x.src)!.Length >= total && repeats(v, n)) return true;
        foreach (var (o, u) in Uses.of(x.dst)) { if (u.op == 0x52a) return false; if (u.op == 0x529 && !(Peep.move(u) && u.dst.kind == 1 && u.src.kind == 1)) continue; if ((Peep.move(u) && u.dst.kind == 1 && u.src.kind == 1 ? Tests.size(u) : Tests.size(o)) > n) return false; }
        return true;
    }
    /// <summary>every reader of a definition but one reads another one from now on (each one leaves all its lists and goes to their ends)</summary>
    static void redirect(Tu from, Tu to, Tu? but) {
        for (int i = 0; i < Uses.count(from);) { var (o, u) = Uses.of(from).ElementAt(i); if (but is null || u != but) { Uses.remove(u); o.m.w32(o.p + 0x18, to.p); Uses.add(u); } if (i < Uses.count(from) && Uses.of(from).ElementAt(i).leaf == o) i++; }
    }
    /// <summary>the load of four bytes a shuffle in its own register spreads, when the memory still holds the same behind it</summary>
    static Tu? four(Tu x) {
        var a = x.src; if (!same(a) || a.next.next is not { kind: 7, val: 0 } || Pick.whole(x.dst.phys) != Pick.whole(a.phys)) return null;
        var y = Ssa.link(Ssa.link(a)); return Peep.move(y) && place(y.src) && !changed(y.next, x, y.src) ? y : null;
    }
    /// <summary>the register of all 16 or 32 bytes</summary>
    Sy full(Tu o) => total == 32 ? o.phys.@base : Pick.whole(o.phys);
    void widen(Tu o, long type) { o.type = type; o.phys = full(o); }
    /// <summary>PpSsaBroadcast 101b4380: the definition the vector operand reads</summary>
    Tu lanes(Tu o) {
        var x = Peep.definition(o); var d = Ssa.link(o); if (spread(x)) return d;
        if (Peep.move(x) && constant(x.src) is { } v) {
            long size = Grg.bytes(x.src)!.Length; if (size < total || !repeats(v, n)) { for (long i = n; i < total; i++) v[i] = v[i - n]; var k = pack(v); Uses.without(x, x.src); x.append(k); }
            m.hit("late: a constant in every lane"); x.op = 0x13d; x.type = type; m.recast(x.src, type); widen(d, type); return d;
        }
        if (x.op == 0x52a) { var s = Ssa.link(x.src); redirect(d, s, null); d = s; x = Ssa.link(s); m.hit("late: a value through a rho in every lane"); }
        bool xmm = total == 16;
        if (xmm && m.u8(m.T(0x850) + 0x363) != 0 && Peep.move(x) && x.src.kind != 1 && Tests.size(x.src) == 8) { m.hit("late: eight bytes in both lanes with one instruction"); x.op = m.vex(0x13f); x.type = type; d.type = type; return d; }
        if (!xmm && x.op == 0x329) { m.hit("late: eight bytes in all four lanes with one instruction"); x.op = m.vex(0x2eb); x.type = type; widen(d, type); return d; }
        if (!xmm && x.op == 0x3d6 && four(x) is { } b) { m.hit("late: four bytes in all eight lanes with one instruction"); x.op = m.vex(0x2ec); x.type = type; widen(d, type); for (int i = 0; i < 3; i++) Uses.without(x, x.srcs().Last()); x.append(m.copy(b.src)); Uses.add(x); return d; }
        m.hit(xmm ? "late: a value in every lane" : "late: sixteen bytes in both halves");
        Tu leaf() { var r = Phys.leaf(m, full(o), type); m.w32(r.p + 0x14, 0); m.w32(r.p + 0x18, d.p); return r; }
        bool small = type == m.glob(0x103fa2e4) || (type >> 12 & 0x1f) == 0xc; var y = m.ins(!xmm ? 0x315 : small ? 0x28d : 0x2aa, type, leaf(), x.next, leaf(), leaf()); if (!xmm) { y.append(m.num(m.glob(0x103fa2f0), 1)); var h = y.src.next; h.type = x.type; h.phys = Pick.whole(h.phys); } else if (small) y.append(m.num(m.glob(0x103fa2f0), 0)); y.line = x.line; m.w32(y.p + 0x2c, m.u32(x.p + 0x2c)); Uses.define(y.dst, y); Uses.add(y); redirect(d, y.dst, y); return y.dst;
    }

    // ---- may it be done?
    /// <summary>PpSsaInterferenceCheckChainTable 101a3870: the places of a step stay as they are between its first and its last instruction</summary>
    bool still() { for (int i = 1; i < cols; i++) foreach (var r in rows) if (r[i] != first[i] && memory(r[i]) is { } o && changed(first[i], r[i].prev, o)) return false; return true; }
    /// <summary>PpSsaCanCreatePackedRegLeafChainTable 101a3550: one of the registers is free all the way</summary>
    bool register() {
        foreach (var r in rows) {
            var o = r[0].src; bool free = true; for (var x = first[cols - 1]; free && x != last[0].next; x = x.next) if (rows.Any(q => q.Contains(x))) { var b = x.src.next; free = !(!b.no && Ssa.operand(b) && !Ssa.link(b).no && uses(b) * n >= total && b.meets(o)); } else free = !(changed(x, x, o) || PpSsaCombineStores.read(x, x, o));
            if (free) { result = o; return true; }
        }
        return false;
    }
    Tu pack(byte[] v) => new Lowering(m).pack(type, v[..(int)total]);
    /// <summary>PpSsaCanCreatePackedMemLeavesChainTable 10171ad0: the place of every step as a whole; it has to be aligned to 16 bytes, constants become one constant</summary>
    bool places() {
        for (int i = 0; i < cols; i++) {
            var x = rows[low][i]; if (memory(x) is not { } o) continue;
            if (constant(o) is { } v) { long at = start(rows[low][0].dst); foreach (var r in rows) if (r != rows[low]) { if (memory(r[i]) is not { } q || constant(q) is not { } w) return false; Array.Copy(w, 0, v, start(r[0].dst) - at, Tests.size(q)); } packed[i] = pack(v); m.hit("late: a group of float constants"); continue; }
            if (crooked(o) && !(avx && m.u8(m.T(0x850) + 0x363) != 0 && total <= 16)) { if (!avx && m.u8(m.T(0x850) + 0x363) != 0) throw new NotImplementedException("PpSsaBlockSIMD: a place that is not aligned"); m.hit("late: a group of floats that is not aligned"); return false; }
            packed[i] = PpSsaCombineStores.wide(o, type, total);
        }
        return true;
    }
    /// <summary>PpSsaStoreForwardingCheckChainTable 101a4a40: a store in front that covers a load only in part would make it slow</summary>
    bool forwards() {
        for (int i = 1; i < cols; i++) if (packed[i] is { } o) {
            long a = start(o), b = a + Tests.size(o); bool done = false; for (var y = first[i].prev; !y.no && !done; y = y.prev) {
                if (!y.instr) continue; if (Peep.block(y) != Peep.block(first[i])) break;
                foreach (var s in y.dsts()) if (s.meets(o)) { if (!near(s, o, 0)) { done = true; break; } long c = start(s), e = c + Tests.size(s); if (c <= a) { if (e <= a) continue; if (e < b) return false; done = true; break; } if (b <= c) continue; m.hit("late: a group of floats not loaded because of a store in front"); return false; }
            }
        }
        return true;
    }

    // ---- writing it
    Tu build() {
        Tu? made = null, head = null; for (int i = cols - 1; i >= 0; i--) {
            var x = rows[low][i]; var y = m.make(0xc, twin(x), type); y.bd = 1; y.line = x.line; y.before(i == 0 && cols > 1 ? last[0] : first[i]); m.w32(y.p + 0x2c, m.u32(x.p + 0x2c));
            Tu leaf(Tu o, Sy r, Tu? d) { var q = Phys.leaf(m, Pick.whole(r), type); m.w32(q.p + 0x14, 0); m.w32(q.p + 0x18, d?.p ?? 0); return q; }
            Tu operand(Tu o, bool chained) { if (!Peep.physical(o)) return packed[i]!; if (chained && uses(o) == 1) return leaf(o, result!.phys, made); made = lanes(o); return leaf(o, o.phys, made); }
            y.append(operand(x.src, true)); if (!single(x)) y.append(operand(x.src.next, false));
            if (Peep.physical(x.dst)) { y.appendDst(leaf(x.dst, result!.phys, null)); Uses.define(y.dst, y); made = y.dst; } else y.appendDst(packed[i]!); Uses.add(y); head ??= y;
        }
        foreach (var r in rows) Peep.remove(r[0]); m.hit($"late: a group of floats, {cols} steps"); return head!;
    }
    /// <summary>the store and those behind it in its block</summary>
    public static Tu? go(Tu x) {
        var m = x.m; if (!(Tests.size(x.dst) is 4 or 8 || Tests.size(x.dst) == 16 && Avx(m))) return null; var T = new Rows(x); int seen = 0, row = 0; if (!T.follow(x, row++)) return null;
        for (var y = x.next; !y.no; y = y.next) {
            if (!y.instr) continue; if (Peep.block(y) != Peep.block(x) || seen++ > 0x32) break; if (y.op != x.op || Tests.size(y) != Tests.size(x) || !PpSsaCombineStores.candidate(y) || !near(x.dst, y.dst, T.total)) continue; if (!T.follow(y, row++)) return null;
            if (T.cols == 1) { if (changed(x, y.prev, y.dst) || PpSsaCombineStores.read(x, y.prev, y.dst)) return null; } else foreach (var r in T.rows) if (changed(r[0].next, y, r[0].dst) || PpSsaCombineStores.read(r[0].next, y, r[0].dst)) return null;
            if (T.n * T.rows.Count == T.total) break;
        }
        if ((m.u32(m.T(0x850) + 0x398) & 0x40) != 0) throw new NotImplementedException("PpSsaBlockSIMD with a switch for old processors");
        return T.n * T.rows.Count == T.total && T.still() && T.register() && T.places() && T.forwards() ? T.build() : null;
    }
}
