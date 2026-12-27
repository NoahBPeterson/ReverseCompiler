using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>GdfCalcLoopAvail 1015ce80, GdfUpdateLoopAvail 1015cf70: what was known in front of a block on every way that stays in the loop (+0x5c at its start, +0x60 at its end); what the block calculates itself does not count</summary>
public static class GdfCalcLoopAvail {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]), m.arg[1] != 0);
    /// <summary>GdfQueryCodeMotionInNestedLoops 1015d190: did an inner loop get code into its block in front or behind?</summary>
    static bool moved(Lp l) => !l.no && l.row().Any(x => filled(x.pad) || filled(x.sink) || moved(x.child)); static bool filled(Bl b) => !b.no && b.list().Any(x => x.instr);
    public static void at(Lp l, bool again) {
        var m = l.m; if (again || moved(l.child)) new Avail(m).all(l.before, l.tail); HashSet<long> get(Bl b, long f) => m.members(m.u32(b.p + f)).ToHashSet();
        foreach (var a in l.head.from().ToList()) if (a.from.loop == l) m.fill(m.u32(a.from.p + 0x60), get(a.from, 0x54));
        bool first = true; for (bool more = true; more; first = false) {
            more = false; foreach (var b in GoptUpdateDataFlow.body(l)) {
                if (first && b != l.head && !b.loop.no && b.loop.head == b) foreach (var a in b.from()) if (a.from.loop == b.loop) { var s = get(a.from, 0x60); s.UnionWith(get(b.prev, 0x60)); m.fill(m.u32(a.from.p + 0x60), s); }
                if ((b.fl & 0x100000) == 0 && b.from().Any()) { HashSet<long>? s = null; foreach (var a in b.from()) if (b != l.head || a.from.loop == l) { if (s is null) s = get(a.from, 0x60); else s.IntersectWith(get(a.from, 0x60)); } m.fill(m.u32(b.p + 0x5c), s ?? []); }
                var end = get(b, 0x5c); end.ExceptWith(get(b, 0x48)); if (!end.SetEquals(get(b, 0x60))) { more = true; m.fill(m.u32(b.p + 0x60), end); }
            }
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) {
        string show(IEnumerable<long> s) => string.Join(" ", s.Order().Take(30));
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) foreach (long f in new[] { 0x44L, 0x48, 0x4c, 0x50, 0x54, 0x5c, 0x60 }) { var p = a.members(a.u32(x.p + f)).ToHashSet(); var q = b.members(b.u32(y.p + f)).ToHashSet(); if (!p.SetEquals(q)) yield return $"block {x.id} +{f:x}: only model {show(p.Except(q))}; only real {show(q.Except(p))}"; }
    }
}

/// <summary>GoptCalcLoopDataFlow 1015cdd0: what the loop phase knows about a loop. T+de18/de38 = live / dead behind the block in front of the loop, de20 = live behind the loop, de14 = touched in it, de30 = known on every way out, de1c empty</summary>
public static class GoptCalcLoopDataFlow {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]), m.arg[1] != 0);
    public static void at(Lp l, bool again) {
        var m = l.m; GdfCalcLoopAvail.at(l, again); var pad = l.head.prev; m.w32(m.tls + 0xde18, m.u32(pad.p + 0x30)); m.w32(m.tls + 0xde38, m.u32(pad.p + 0x3c)); live(l, m.T(0xde20)); GoptLimitCsesFromLoop.altered(l); known(l); m.fill(m.T(0xde1c), []);
    }
    /// <summary>the blocks the loop is left from (cells at +0x24)</summary>
    public static IEnumerable<Bl> exits(Lp l) { for (long c = l.m.u32(l.p + 0x24); c != 0; c = l.m.u32(c + 4)) yield return new(l.m, l.m.u32(c)); }
    /// <summary>GoptCalcLoopLiveOut 1015d0e0</summary>
    public static void live(Lp l, long set) { var m = l.m; m.fill(set, exits(l).SelectMany(b => b.to()).Where(a => a.to.loop != l).SelectMany(a => m.members(m.u32(a.to.p + 0x2c))).ToHashSet()); }
    /// <summary>GoptCalcLoopExitAvailOut 1015d140; a loop nobody leaves keeps what stood there</summary>
    public static void known(Lp l) { var m = l.m; HashSet<long>? s = null; foreach (var b in exits(l)) { var e = m.members(m.u32(b.p + 0x60)); if (s is null) s = e.ToHashSet(); else s.IntersectWith(e); } if (s is not null) m.fill(m.T(0xde30), s); }
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in GdfCalcLoopAvail.check(a, b)) yield return s;
        foreach (long f in new[] { 0xde14L, 0xde18, 0xde1c, 0xde20, 0xde30, 0xde38 }) if (!a.members(a.T(f)).SequenceEqual(b.members(b.T(f)))) yield return $"T+{f:x}: only model {string.Join(" ", a.members(a.T(f)).Except(b.members(b.T(f))).Take(20))}; only real {string.Join(" ", b.members(b.T(f)).Except(a.members(a.T(f))).Take(20))}";
    }
}

/// <summary>LoptOptimizeBlocks 1015eef0: the sweep over the blocks of one loop. mask 1: with the block in front, 4: as in the second sweep (only copies are known at the start), otherwise as in the first</summary>
public static class LoptOptimizeBlocks {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]), m.arg[2]);
    /// <summary>LoptGetLastBlock 10106a00: the block behind the loop belongs to it, and the next one too when nothing else leads there</summary>
    public static Bl last(Lp l) { var b = !l.sink.no ? l.sink : l.tail; var n = b.next; return !n.no && b.to().Any(a => a.to == n) && b.to().Count() == 1 && n.from().Count() == 1 ? n : b; }
    static bool inside(Lp x, Lp l) { for (; !x.no; x = x.parent) if (x == l) return true; return false; }
    public static void at(Lp l, long mask) {
        var m = l.m; var first = (mask & 1) != 0 ? l.pad : l.head; var stop = last(l).next; bool second = (mask & 4) != 0; var held = m.members(m.T(0xddb0)).ToList();
        void hold(Lp x, bool on) { foreach (var a in x.head.from()) if (x == l || a.from.loop == x) { long s = m.u32(a.from.p + 0x54); foreach (long n in held) if (on) m.put(s, n); else m.take(s, n); } if (!x.child.no) foreach (var c in x.child.row()) hold(c, on); }          // with LoptNestedInit 101b2bf0
        if (held.Count > 0) { m.hit("loop sweep: held values"); hold(l, true); }
        if (!second) m.w8(m.tls + 0xde60, 1); else { long s = m.u32(first.prev.p + 0x54); m.fill(s, m.members(s).Where(n => m.has(m.T(0xe2a8), n)).ToList()); m.w8(m.tls + 0xde58, 1); }
        for (var b = first; b != stop; b = b.next) { m.w32(m.tls + 0xde24, inside(b.loop, l) ? 0 : 1); new Sweep(m).block(b); m.w32(m.tls + 0xde24, 0); }
        m.w8(m.tls + (second ? 0xde58 : 0xde60), 0);
        for (var b = first; b != stop; b = b.next) foreach (var x in b.list()) if (x.op == 0x510 && m.u32(x.p + 0x2c) is var v && v != 0 && x.dst.kind is 1 or 2 && m.has(m.T(0xdd8c), x.dst.sym.id)) m.put(m.T(0xddb4), m.sy(v).id);
        if (held.Count > 0) hold(l, false);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b).Concat(GdfCalcLoopAvail.check(a, b)).Concat(a.members(a.T(0xddb4)).SequenceEqual(b.members(b.T(0xddb4))) ? [] : ["T+ddb4"]);
}

/// <summary>LoptDeadStores 10106240: dead stores in the blocks of one loop. mask 1: with the block in front, 2: TLS+0xde62 is set (what the loop phase made is judged too)</summary>
public static class LoptDeadStores {
    public static void run(Mem m) => at(new Lp(m, m.arg[0]), m.arg[1]);
    public static void at(Lp l, long mask) { var m = l.m; if ((mask & 2) != 0) m.w8(m.tls + 0xde62, 1); new DeadStores(m).range((mask & 1) != 0 ? l.pad : l.head, LoptOptimizeBlocks.last(l)); m.w8(m.tls + 0xde62, 0); }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptDeadStores.check(a, b);
}

/// <summary>GoptCodeMotionBlock 1015c650: what a loop calculates anew in every pass although the value is the same goes to the end of the block in front of it</summary>
public static class GoptCodeMotionBlock {
    public static void run(Mem m) => at(new Bl(m, m.arg[0]), new Lp(m, m.arg[1]));
    static HashSet<long> get(Bl b, long f) => b.m.members(b.m.u32(b.p + f)).ToHashSet();
    public static void at(Bl b, Lp l) {
        var m = b.m; var ways = (b == l.head ? b.from().Where(a => a.from.loop == b.loop) : (b.fl & 0x100000) == 0 ? b.from() : []).Select(a => a.from).ToList();
        if (ways.Count > 0) { var s = get(ways[0], 0x60); foreach (var a in ways.Skip(1)) s.IntersectWith(get(a, 0x60)); m.fill(m.u32(b.p + 0x5c), s); }
        m.w32(m.tls + 0xde08, m.u32(b.p + 0x60)); var S = new Sweep(m) { running = get(b, 0x5c) }; bool all = GoptCalcLoopDataFlow.exits(l).All(e => e.under(b)), had = false;                    // LoptBlockDominatesAllExits 1015cc90
        for (var x = b.first.next; x != b.end;) {
            var next = x.next; m.w32(m.tls + 0xde40, next.p);
            if (x.instr) { m.line = x.line; if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(m.func + 0x48)); had |= x.kind == 0xc; if (!move(x, l, all, S)) S.follow(x); } x = next;
        }
        m.fill(m.u32(b.p + 0x60), S.running); if (had && !b.list().Any(x => x.kind == 0xc)) { m.hit("motion: nothing left in the block"); m.w8(m.tls + 0xde50, 1); }
    }
    /// <summary>GoptEquivClassIsLive 1015ccc0: is the variable, or a part that overlaps it, still wanted from in front of the loop?</summary>
    static bool wanted(Mem m, Sy v) {
        long live = m.T(0xde18), dead = m.T(0xde38); if (m.has(live, v.id)) return true; bool any = false; for (var y = v.@base; !y.no && !any; y = y.part) any = y != v && y.off < v.off + v.size && v.off < y.off + y.size && m.has(live, y.id); if (!any) return false;
        long size = v.@base.size; if (size >= 0x21) return true; uint left = 0xffffffff; for (var y = v.@base; !y.no; y = y.part) if (m.has(dead, y.id)) for (long i = y.off; i < y.off + y.size; i++) left &= ~(1u << (int)(i & 31)); return (left & unchecked((1u << (int)(size & 31)) - 1)) != 0;
    }
    /// <summary>GoptInvariantCodeMotion 1015c7c0</summary>
    static bool move(Tu x, Lp l, bool all, Sweep S) {
        var m = x.m; var d = x.dst; if (d.no || d.kind is not (1 or 2)) return false; Sy A; long entry(Sy v) => m.u32(v.p + 0x1c); bool valued(Tu o) => o.kind is 1 or 2 && entry(o.sym) != 0;
        if (x.op == 0x510) { if (!d.sym.def.no) return false; A = m.sy(m.u32(x.p + 0x2c)); if (wanted(m, d.sym)) return false; if (A.no) throw new NotImplementedException("GoptInvariantCodeMotion: a copy without a value variable"); } else { A = d.sym; if (entry(A) == 0) return false; }
        long n = A.id; bool has(long off, long i) => m.T(off) is var s && s != 0 && m.has(s, i); if (!S.running.Contains(n) || !(all && has(0xde30, n) || has(0xde28, n) || has(0xde2c, n)) || x.effect(true)) return false;
        if (x.op == 0x553 && m.T(0x1073c) == 1) throw new NotImplementedException("GoptInvariantCodeMotion 102a1ed0: an intrinsic, with a profile");
        if (!d.next.no) return false; var y = x.next; if (x.op is 0x52c or 0x52d && y.op == 0x510 && d.cmp(y.src) == 0 && (y.dst.cmp(x.src) == 0 || y.dst.cmp(x.src.next) == 0)) { m.hit("motion: the step of a counter stays"); return false; }
        bool ok(Tu o) => has(0xde28, o.sym.id) && (has(0xde1c, o.sym.id) || !has(0xde14, o.sym.id));                                                                           // GoptInvariantCodeMotionOk 1015b830
        if (x.kind is 0x12 or 0x10) { for (var o = m.tu(m.u32(entry(A) + 0xc)); !o.no; o = o.next) if (valued(o) && !ok(o)) return false; }
        else foreach (var o in x.srcs()) { if (valued(o)) { if (!ok(o)) return false; } else if (o.kind == 6 && !o.@base.no && !all && !has(0xde28, n)) { long i = o.@base.sym.id; if (GoptUpdateDataFlow.body(l).Any(b => m.has(m.u32(b.p + 0x4c), i))) { m.hit("motion: the address may change"); return false; } } }
        if (m.u8(x.p + 0x25) == 0x12) return false; var end = m.tu(m.T(0xde54)); if (m.u8(x.p + 0x25) == 3) { m.hit("motion: a cheap one is calculated twice"); x = new Expr(m).clone(x); } else x.cut();
        if (x.kind is 0x12 or 0x10) foreach (var o in x.srcs()) if (Ssa.once(o)) { var t = o.sym.def; t.cut(); t.before(end); } x.before(end); m.hit(x.op == 0x510 ? "motion: a copy" : "motion: a calculation");
        void gen(long i) { m.put(m.u32(l.head.p + 0x50), i); m.put(m.T(0xde28), i); m.put(m.T(0xde1c), i); } gen(n); if (x.op != 0x510) x.line = 0; else if (valued(d)) gen(d.sym.id); return true;
    }
    public static IEnumerable<string> check(Mem a, Mem b) => GoptOptimizeBlock.check(a, b).Concat(GoptCalcLoopDataFlow.check(a, b));
}
