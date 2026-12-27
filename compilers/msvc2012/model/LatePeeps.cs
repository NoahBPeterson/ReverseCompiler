using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>what the peepholes of the late optimizer share (19a.13 to 19a.23). Every one of them is asked (instruction, out) and answers whether it changed something; out = where the walk goes on</summary>
public static class Peep {
    public static Bl block(Tu x) => new(x.m, x.m.u32(x.p + 0x2c));
    public static bool physical(Tu o) => o.kind == 1 && o.phys is { no: false, cls: 1 };
    public static bool xmm(Tu o) => (o.type >> 12 & 0x1f) >= 0xc;
    /// <summary>is it a register-sized move of a value (scalar moves of 16 bytes keep the upper part and do not count)</summary>
    public static bool move(Tu x) => x.op switch {
        0x151 or 0x33c => x.src.kind != 0 && xmm(x.src) && xmm(x.dst), 0x154 or 0x159 or 0x33e or 0x342 => (x.type & 0xfff) < 16,
        0x13b or 0x13c or 0x13d or 0x142 or 0x143 or 0x15e or 0x15f or 0x326 or 0x327 or 0x32a or 0x32b or 0x344 or 0x345 => true, _ => false };
    public static Tu definition(Tu o) => Ssa.operand(o) && Ssa.link(o) is { no: false } d ? Ssa.link(d) : o.m.tu(0);
    /// <summary>PpDstUse 100dcf10: does the instruction write the operand, or the address of the place?</summary>
    public static bool writes(Tu x, Tu o) => x.dsts().Any(d => d.meets(o) || o.kind == 6 && (!o.@base.no && d.meets(o.@base) || !o.index.no && d.meets(o.index)));

    // ---- places
    static Sy? symbol(Tu o) => o.msym.no ? null : o.msym;
    /// <summary>PpSsaIndir1Compatible2 100a3060: the same symbol, and base and index from the same definitions</summary>
    public static bool compatible(Tu a, Tu b) {
        if ((a.fl & 0x1c0f) != (b.fl & 0x1c0f) || symbol(a)?.@base.p != symbol(b)?.@base.p) return false;
        bool same(Tu x, Tu y) => x.no == y.no && (x.no || Ssa.operand(x) && Ssa.operand(y) && !Ssa.link(x).no && Ssa.link(x) == Ssa.link(y)); return same(a.@base, b.@base) && same(a.index, b.index);
    }
    public static long start(Tu o) => o.disp + (symbol(o)?.off ?? 0);
    static long size(Tu o) => o.type & 0xfff;
    /// <summary>PpSsaIndir1Covers2 100722f0</summary>
    public static bool covers(Tu a, Tu b) => compatible(a, b) && start(a) <= start(b) && start(a) + size(a) >= start(b) + size(b);
    /// <summary>PpSsaIndir1Overlaps2 1019ab30</summary>
    public static bool overlaps(Tu a, Tu b) => !compatible(a, b) || start(a) < start(b) + size(b) && start(b) < start(a) + size(a);
    /// <summary>PpSsaTupDominatesIndir 10073580</summary>
    public static bool before(Tu a, Tu b, Tu place) {
        if (block(a) != block(b)) return block(b).under(block(a)); int n = 0;
        for (var x = a; !x.no; x = x.next) { if (x == b) return true; if (++n > 100) return false; if ((x.kind == 0xe || x.instr && move(x) && x.src.kind == 1 && x.dst.kind == 6) && x != a && x.dsts().Any(d => d.meets(place))) return false; }
        return false;
    }

    // ---- may a value be used further down?
    /// <summary>PpSsaDefInRange 100dd970: the first instruction from `first` to `last` that writes the operand</summary>
    public static bool changed(Tu first, Tu last, Tu o) => written(first, last, o);
    /// <summary>PpCcLiveAtTuple 1008e130: are the flags read before the next label or the next instruction that sets them?</summary>
    public static bool flags(Tu x) { var f = x.m.sy(x.m.T(0x113f4) + 0x89e4); for (x = x.next; !x.no && x.kind != 0x1a; x = x.next) if (x.instr) { if (Free.touches(x.srcs(), f)) return true; if (Free.touches(x.dsts(), f)) return false; } return false; }
    static bool written(Tu first, Tu last, Tu o) {
        for (var x = first; x != last.next; x = x.next) {
            if (o.kind == 1 && physical(o)) { if (x.op is 0x548 || x.kind == 0x14 && x.op is 0x56f or 0x571 or 0x573 or 0x575 or 0x576 or 0x57e or 0x586 or 0x587 or 0x589) return true; if (x.kind == 0x14 && x.op != 0x577) continue; }
            if (!x.instr && x.op != 0x577) continue;
            foreach (var d in x.dsts()) if (d.meets(o) && (o.kind != 6 || d.kind != 6 || overlaps(d, o)) || o.kind == 6 && (!o.@base.no && d.meets(o.@base) || !o.index.no && d.meets(o.index))) return true;
        }
        return false;
    }
    /// <summary>PpCanPropagateForward 100dcb00: may `to` use the value of the operand as `from` knows it?</summary>
    public static bool reaches(Tu o, Tu from, Tu to) {
        if (o.kind is 7 or 8) return true; if (to.op is 0x529 or 0x52a) return false; var a = from;
        if (move(from) && from.src.kind == 1 && from.dst.kind is 2 or 6) a = from.next; else if (Ssa.link(o) == from) { if (from.dsts().Any(d => from.srcs().Any(s => d.meets(s)))) return false; a = from.next; }
        var (A, B) = (block(from), block(to)); if (A == B) return !written(a, a != to && to.op != 0x51b ? to.prev : to, o);
        if (written(a, A.end, o) || written(B.first, to.op != 0x51b ? to.prev : to, o)) return false;
        var seen = new HashSet<long> { A.p }; var work = new Stack<Bl>(); void ways(Bl b) { foreach (var w in b.from()) if (seen.Add(w.from.p)) work.Push(w.from); }
        for (ways(B); work.Count > 0;) { var b = work.Pop(); if (written(b.first, b.end, o)) return false; ways(b); }
        return true;
    }

    // ---- registers
    /// <summary>MscCanResizeRegisterToSize 10074e50 (it compares the size in bits with the size asked for in bytes)</summary>
    public static bool resizes(Sy r, long bytes) { long n = r.@base.id; if (r.size == bytes) return true; if (n is >= 0x68 and <= 0x6f or >= 0x90 and <= 0x15f) return false; return bytes switch { 1 => n is >= 1 and <= 4, 2 or 4 or 8 => true, _ => false }; }
    static long price(Sy r) { long n = r.@base.id; return n is >= 1 and <= 4 or >= 0x70 and <= 0x77 ? 1 : 2; }
    /// <summary>PpSsaMdRegCopySubstWorthIt 100755c0</summary>
    public static bool worth(Tu u, Tu o, Tu n) {
        if (!physical(o) || !physical(n) || o.phys.@base == n.phys.@base) return true; if (u.dst is { no: false } d && physical(d) && d.phys.@base == n.phys.@base) return true;
        return !tail(u) && price(n.phys) <= price(o.phys);
    }
    /// <summary>PpSsaMdSubstWorthIt 10081ba0, PpSsaIsTailMergeCand 10081c60: equal ends of several ways into a join stay equal, the tail merge behind needs them</summary>
    internal static bool tail(Tu u) {
        var d = u.dst; if (d.no || !Ssa.operand(d) || Uses.count(d) != 1) return false; var phi = Uses.of(d).First().x; if (phi.op != 0x529) return false;
        return phi.srcs().All(o => { var v = definition(o); if (v.no) return false; if (v == u) return true; if (v.op != u.op || v.next.no || u.next.no) return false; if (v.srcs().Any(s => !same(s, u.src))) return false; return !v.next.instr || !u.next.instr || v.next.op == u.next.op; });
        static bool same(Tu a, Tu b) => a.kind == b.kind && (physical(a) ? physical(b) && a.phys.@base == b.phys.@base : a.kind == 7 ? a.val == b.val : a.kind == 2 && a.sym == b.sym);
    }

    // ---- upper halves
    /// <summary>PpSsaSimpleHigh32BitsZero 101a38f0: the instruction that sets a register with 4 bytes, so that the upper half is 0</summary>
    public static Tu simple(Tu o) {
        var none = o.m.tu(0); var v = definition(o); if (v.no || v.op == 0x529) return none;
        if (v.op is 0x53f or 0x540 && physical(v.dst) && physical(v.src.next) && v.dst.phys.id == v.src.next.phys.id) v = definition(v.src.next); if (v.no) return none;
        if (v.op is 0xf or 0x10 or 0x161 && (v.type & 0xfff) >= 4 && physical(v.dst)) return v; if ((v.type & 0xfff) != 4) return none;
        return v.op is 2 or 3 or 0xa or 0x13 or 0x14 or 0x15 or >= 0x22 and <= 0x31 or 0x75 or 0x76 or >= 0xf3 and <= 0xf7 or 0x114 or 0x13b or 0x15b or 0x15c or 0x15d or 0x160 or 0x161 or 0x162 or 0x169 or 0x16c or 0x16d or 0x215 or 0x216 or 0x21a or 0x21b or 0x288 or 0x28a or 0x29e or 0x2b5 or 0x4e1 ? v : none;
    }
    /// <summary>PpSsaHigh32BitsZero 10081a60: the same through joins, at most 100 of them; `moves` = the plain movs it depends on</summary>
    public static bool zero(Tu o, out List<Tu> moves) {
        moves = []; var v = definition(o); if (v.no) return false; var phis = new List<Tu>();
        if (v.op != 0x529) { v = simple(o); if (v.no) return false; if (v.op == 0x13b) moves.Add(v); return true; }
        phis.Add(v); for (int i = 0; i < phis.Count; i++) foreach (var s in phis[i].srcs()) {
            v = definition(s); if (v.no) return false; if (v.op != 0x529) { v = simple(s); if (v.no) return false; if (v.op != 0x13b) continue; }
            var L = v.op == 0x529 ? phis : moves; if (L.Contains(v)) continue; if (L.Count >= 100) return false; L.Add(v);
        }
        return true;
    }

    // ---- changes
    /// <summary>a copy of an operand that keeps its definition</summary>
    public static Tu twin(Tu o) { var m = o.m; var c = m.copy(o); m.w32(c.p + 0x14, m.u32(o.p + 0x14)); m.w32(c.p + 0x18, m.u32(o.p + 0x18)); return c; }
    /// <summary>PpSsaTupReplaceSrc 10062270</summary>
    public static Tu exchange(Tu x, Tu old, Tu neu) {
        var m = x.m; Uses.remove(x); if ((neu.fl & 0x40) != 0) neu = twin(neu);
        if (x.op is 0x248 or 0x316 && old.kind == 1 && neu.kind != 1) { var lane = x.src.next.next; m.retype(neu, (lane.val >> 6 & 3) * 4, m.glob(0x103fa2d0)); m.w32(lane.p + 0x28, lane.val & 0x3f); }
        else if (size(neu) != size(old) && neu.kind != 7) m.retype(neu, physical(old) ? old.phys.off / 8 : 0, old.type);
        if (m.T(0xec38) != 0 && Mem.readsVolatile(old) != Mem.readsVolatile(neu)) throw new NotImplementedException("PpSsaTupReplaceSrc: a volatile place"); neu = x.replace(old, neu); Uses.add(x); return neu;
    }
    /// <summary>PpSsaMdCanDelete 101a4460</summary>
    public static bool removable(Tu x) => !(x.m.u32(x.m.func + 0x58) is > 0 and var f && x.dst is { no: false } d && physical(d) && d.phys.@base.id == f);
    /// <summary>PpSsaTupRemove 100814e0: with the instruction go all those only it needed</summary>
    public static void remove(Tu x) {
        var L = x.srcs().ToList(); foreach (var o in L) {
            if (definition(o) is not { no: false } v) continue; var d = Ssa.link(o); Uses.removeOne(x, o); if (Uses.count(d) != 0 || !free(v)) continue;
            foreach (var e in v.dsts()) if (Ssa.operand(e) && Uses.count(e) > 0) { var u = Uses.of(e).First().x; Uses.remove(u); u.remove(); } remove(v);
        }
        x.remove();
    }
    static bool free(Tu v) => v.instr && !v.effect(true) && removable(v) && v.dsts().All(d => Ssa.operand(d) && d.kind != 6 && (d.m.u32(d.p + 0x14) & 3) == 2 && Uses.count(d) is var n && (n == 0 || n == 1 && Uses.of(d).First().x.op == 0x577));

    // ---- proof
    public static void done(Mem m, Tu? next, int o = 1) { m.answer = next is null ? 0 : 1; if (next is not null) m.w32(m.arg[o], next.p); }
    public static IEnumerable<string> check(Mem a, Mem b, int o = 1) {
        foreach (var x in a.blocks().Concat(b.blocks())) x.fl &= ~0x100000L;                       // the visit mark of PpCanPropagateForward
        if ((a.answer != 0) != (b.answer != 0)) yield return $"answer: model {a.answer}, real {b.answer}"; foreach (string s in Flow.compare(a, b)) yield return s; foreach (string s in Uses.check(a, b)) yield return s; if (b.answer == 0) yield break;
        string at(Mem m) => Ssa.places(m).GetValueOrDefault(m.u32(a.arg[o]), "?"); if (at(a) != at(b)) yield return $"out: model {at(a)}, real {at(b)}";
    }
}

/// <summary>PpSsaRegCopy 10074ed0: r1 = r2; the readers of r1 read r2</summary>
public static class PpSsaRegCopy {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var (m, d, s) = (x.m, x.dst, x.src); Tu? next = null; if (!d.next.no || (m.u32(m.func + 0xe8) & 0x4000000) != 0 && d.phys.p == m.u32(m.func + 0x7c)) return null; var B = Peep.block(x);
        for (int i = 0; i < Uses.count(d);) {
            var (o, u) = Uses.of(d).ElementAt(i);
            if (Peep.physical(o) && Peep.xmm(o) == Peep.xmm(s) && u.op is not (0x529 or 0x577 or 0x52a or 0x53f or 0x540) && Peep.resizes(s.phys, o.type & 0xfff) && Clean.register(u, o) && (o.type & 0xfff) <= (d.type & 0xfff)
                && !Peep.writes(x, s) && (Peep.worth(u, o, s) || Uses.count(d) <= 1) && Peep.reaches(s, x, u)) { m.hit("late: a copy is passed on"); Peep.exchange(u, o, s); next = B.end; }
            if (i < Uses.count(d) && Uses.of(d).ElementAt(i).leaf == o) i++;
        }
        if (Uses.count(d) == 0 && Peep.removable(x)) { m.hit("late: a copy goes"); next = x.next; Peep.remove(x); }
        return next;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaMov 10076630: mov and movzxd between registers. What was not worth it for PpSsaRegCopy is done here for addresses, and in the same block for instructions that take any register; a store to a variable nobody reads goes</summary>
public static class PpSsaMov {
    static long size(Tu o) => o.type & 0xfff;
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    public static Tu? go(Tu x) {
        var (m, d, s) = (x.m, x.dst, x.src); if (!Peep.physical(s) || !Ssa.operand(d) || Ssa.link(d).no || Ssa.link(s).no) return null;
        if (!Peep.physical(d)) {
            if (d.kind != 2 || (d.fl & 0x2100) != 0 || Uses.count(d) != 0 || !Peep.removable(x) || d.sym.cls != 4 || (d.sym.b9 & 2) != 0) return null;
            m.hit("late: a store to a variable nobody reads"); var after = x.next; Peep.remove(x); return after;
        }
        if (Peep.writes(x, s)) return null; long f = m.u32(m.func + 0x58); if (f != 0 && d.phys.id == f || (m.u32(m.func + 0xe8) & 0xc000000) != 0 && d.phys.p == m.T(0x113f4) + 600) return null;
        bool addresses = x.op != 0x161 || !Peep.simple(s).no || Peep.zero(s, out var by) && by.Count == 0, some = false; var value = Ssa.link(s);
        for (int i = 0; i < Uses.count(d);) {
            var (o, u) = Uses.of(d).ElementAt(i); bool address = (o.fl & 0x80) != 0;
            if (fits()) {
                m.hit(address ? "late: an address reads the older register" : "late: an operand reads the older register"); Uses.remove(u);
                if (!address && size(o) > size(s)) { m.hit("late: a mov becomes movzxd"); u.op = 0x161; var a = u.src; m.recast(a, m.glob(0x103fa300)); a.phys = Write.part(a.phys.@base, 0x20, 0)!; }
                foreach (var p in u.srcs().ToList()) if (Ssa.operand(p) && Ssa.link(p) == d && ((p.fl & 0x80) != 0 || p == o)) {
                    long type = p.type; var c = m.copy(s); m.w32(c.p + 0x14, 0); m.w32(c.p + 0x18, value.p); if ((type & 0xfff) != size(c)) m.retype(c, 0, type); u.replace(p, c); some = true;
                }
                Uses.add(u);
            }
            if (i < Uses.count(d) && Uses.of(d).ElementAt(i).leaf == o) i++;
            bool fits() => !(size(o) > size(s) && (size(s) != 4 || x.op != 0x161 || u.op != 0x13b && !address)) && (address && addresses || any(u, o) && (Peep.physical(u.dst) || x.op == 0x13b && Uses.count(d) == 1) && Peep.block(x) == Peep.block(u)) && Peep.reaches(s, x, u);
        }
        Tu? next = some ? x.next : null; if (Uses.count(d) == 0) { next = x.next; Peep.remove(x); } return next;
    }
    /// <summary>PpSsaCanReplaceByAnotherRegister 100756b0</summary>
    public static bool any(Tu u, Tu o) {
        if ((o.fl & 0x80) != 0) return false; var a = u.src;
        switch (u.op) {
            case 0x32 or 0x2a4 or 0x15b or 0x15c or 0x15d or 0x160 or 0x162 or 0xf6: return true;
            case 0x13b or 0x161: return !(u.src is { kind: 6, op: 0x504 } || u.dst is { kind: 6, op: 0x504 });
            case 0x76 or 0xf3 or 0xf4 or 0x163 or >= 0x22 and <= 0x31: return o == a;
            case 2 or 3 or 0xa or 0xf5 or 0x16d or 0x21b or 0x29e or 0x2b5: return !(Peep.physical(a) && Peep.physical(a.next) && a.phys.id == a.next.phys.id) && o == a.next;
            default: return false;
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}

/// <summary>PpSsaIndirLoad 10073630 and PpSsaIndirStore 100730b0: a place that was loaded or stored through the same address register is not read again</summary>
public static class PpSsaIndirLoad {
    public static void run(Mem m) => Peep.done(m, go(m.tu(m.arg[0])));
    static bool real(Tu x) => (x.type >> 12 & 0x1f) == 5; static long size(Tu o) => o.type & 0xfff; static bool high(Tu r) => r.phys.off != 0;
    /// <summary>is the instruction (not its operand) one on a vector of at most sixteen bytes?</summary>
    static bool lanes(Tu x) => Peep.xmm(x) && size(x) < 0x11;
    static bool steady(Tu o) => (o.fl & 0x100) == 0; static bool usable(Tu o) => !o.no && Ssa.operand(o) && !Ssa.link(o).no;
    static Tu address(Tu o) => usable(o.@base) ? o.@base : usable(o.index) ? o.index : o.m.tu(0);
    static bool place(Tu a, Tu b) => Peep.compatible(a, b) && Peep.start(a) == Peep.start(b);
    public static Tu? go(Tu x) {
        var (m, r, p) = (x.m, x.dst, x.src); if (!steady(p)) return null; var a = address(p); if (a.no) return null; a = Ssa.link(a); if (Uses.count(a) > 64) return null;
        foreach (var (leaf, t) in Uses.of(a).ToList()) {
            if (t == x || t.kind != 0xc) continue; Tu d = t.dst, s = t.src; bool moves = Peep.move(t);
            if (moves && !d.no && d.kind == 1 && s.kind == 6) {
                if (Peep.covers(s, p) && place(s, p) && steady(s) && size(t) <= size(x) && lanes(t) == lanes(x) && Clean.memory(x, p, 0) && real(t) == real(x) && !high(d) && Peep.before(t, x, p) && !Peep.writes(x, p) && Peep.reaches(d, t, x) && Peep.reaches(p, t, x)
                    && Uses.count(d) > 0 && Peep.resizes(Uses.of(d).First().leaf.phys, size(r))) { m.hit("late: loaded before"); Peep.exchange(x, p, Uses.of(d).First().leaf); return x; }
            }
            if (moves && !d.no && d.kind == 6 && s.kind == 1 && usable(s)) {
                if (leaf != s && size(t) <= size(x) && Peep.resizes(s.phys, size(p)) && place(d, p) && real(t) == real(x) && real(d) == real(p) && lanes(t) == lanes(x) && Clean.memory(x, p, 0) && !high(s) && Peep.covers(d, p) && Peep.before(t, x, p) && !Peep.writes(x, p)
                    && Peep.reaches(s, t, x) && Peep.reaches(p, t, x)) { m.hit("late: stored before"); Peep.exchange(x, p, s); return x; }
            }
            foreach (var q in t.srcs()) {
                if (q.kind != 6 || !steady(q)) continue;
                if (size(t) <= size(x) && Peep.resizes(r.phys, size(q)) && real(t) == real(x) && Clean.memory(t, q, r.phys.id) && place(p, q) && lanes(t) == lanes(x) && Peep.covers(p, q) && !Peep.writes(x, p) && Peep.before(x, t, p)
                    && Peep.reaches(r, x, t) && Peep.reaches(p, x, t)) { m.hit("late: a later read takes the register"); Peep.exchange(t, q, linked(r)); return x; }
            }
        }
        return null;
    }
    /// <summary>a use of the value of a target operand</summary>
    internal static Tu linked(Tu d) { var c = d.m.copy(d); d.m.w32(c.p + 0x14, 0); d.m.w32(c.p + 0x18, d.p); return c; }
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);

    public static Tu? store(Tu x) {
        var (m, p, r) = (x.m, x.dst, x.src); if (!usable(r) || (p.fl & 0x2100) != 0) return null; var a = address(p); if (a.no) return null; a = Ssa.link(a); if (Uses.count(a) > 256) return null; Tu? next = null;
        foreach (var (_, t) in Uses.of(a).ToList()) {
            if (t == x || t.kind != 0xc) continue;
            foreach (var q in t.srcs().ToList()) {
                if (q.kind != 6 || !steady(q)) continue;
                if (size(t) <= size(x) && real(t) == real(x) && (q.type >> 12 & 0x1f) == 5 == ((p.type >> 12 & 0x1f) == 5) && Peep.xmm(q) == Peep.xmm(r) && Peep.covers(p, q) && place(p, q) && Clean.memory(t, q, 0) && Peep.resizes(r.phys, size(q))
                    && Peep.before(x, t, p) && Peep.reaches(r, x, t) && Peep.reaches(p, x, t)) { m.hit("late: a read behind a store takes the register"); Peep.exchange(t, q, r); next = x; }
            }
        }
        return next;
    }
}
public static class PpSsaIndirStore {
    public static void run(Mem m) => Peep.done(m, PpSsaIndirLoad.store(m.tu(m.arg[0])));
    public static IEnumerable<string> check(Mem a, Mem b) => Peep.check(a, b);
}
