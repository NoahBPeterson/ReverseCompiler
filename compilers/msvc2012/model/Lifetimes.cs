using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>InitLoopRefdSyms 1016ae80 (ch15 15.36): loop+0x38, the candidates a loop reads from memory or does not keep in a register all through</summary>
public static class InitLoopRefdSyms {
    public static IEnumerable<string> check(Mem a, Mem b) => Lives.loops(a, b);
    public static void run(Mem m) => all(m, new(m, m.arg[0]), m.arg[1]);
    static IEnumerable<Bl> exits(Lp l) { var m = l.m; for (long e = m.u32(l.p + 0x24); e != 0; e = m.u32(e + 4)) yield return new(m, m.u32(e)); }
    public static void all(Mem m, Lp l, long n) {
        for (; !l.no; l = l.next) {
            var S = new HashSet<long>(); for (long i = 0; i < n; i++) S.Add(i);
            if ((l.fl & 1) == 0 && !shared(l) && !odd(l)) {
                var stay = m.members(m.u32(l.head.p + 0x48)).ToHashSet(); foreach (var b in exits(l)) stay.IntersectWith(m.members(m.u32(b.p + 0x4c))); S.ExceptWith(stay); if (stay.Count > 0) m.hit("a loop with candidates in registers all through"); var h = l.head;
                if (h == l.tail) foreach (var x in h.list()) if (x.instr && !x.dst.no && x.dst.kind == Grg.INDIR && x.dst.op == 0x4fe && x.dst.@base is { no: false } p && !p.phys.no && p.phys.cls == 2 && Grg.number(p.sym) is var k && !m.has(m.u32(h.p + 0x34), k) && m.has(m.u32(h.p + 0x48), k)) { m.hit("a loop that stores through a pointer it does not change"); m.w32(l.p + 0x30, m.T(0xdf24)); m.w32(m.tls + 0xdf24, l.p); break; }
            }
            Grg.set(m, l.p + 0x38, S); all(m, l.child, n);
        }
    }
    /// <summary>LoopSharesExits 1016bbf0</summary>
    static bool shared(Lp l) { var E = exits(l).Select(b => b.p).ToHashSet(); for (var p = l.parent; !p.no; p = p.parent) if (exits(p).Any(b => E.Contains(b.p))) return true; return false; }
    /// <summary>LoopTailsBadFlow 1016bc30</summary>
    static bool odd(Lp l) => exits(l).Any(b => unchecked((int)b.id) < 0 || b.to().Any(a => l.m.u32(a.to.p + 0xac) != l.p && a.to.id < b.id));
}
/// <summary>PropagateRefsUp 1016b700 (15.40)</summary>
public static class PropagateRefsUp {
    public static IEnumerable<string> check(Mem a, Mem b) => Lives.loops(a, b);
    public static void run(Mem m) => all(m, new(m, m.arg[0]));
    public static void all(Mem m, Lp l) { for (; !l.no; l = l.next) { all(m, l.child); if (!l.parent.no) foreach (long k in m.members(m.u32(l.p + 0x38)).ToList()) m.put(m.u32(l.parent.p + 0x38), k); } }
}

/// <summary>what the lifetimes look like: record+0xc a list of nodes {+0 next, +4 set of numbers}, record+0x14 the number that is running, operand+0x18 the number of an operand</summary>
public static class Lives {
    public static IEnumerable<long> nodes(Mem m, Sy v) { for (long e = m.u32(Grg.record(v) + 0xc); e != 0; e = m.u32(e)) yield return e; }
    public static IEnumerable<string> loops(Mem a, Mem b) {
        IEnumerable<Lp> all(Mem m, Lp l) { for (; !l.no; l = l.next) { yield return l; foreach (var c in all(m, l.child)) yield return c; } } Lp top(Mem m) => new(m, m.u32(m.func + 0xc));
        foreach (var (x, y) in all(a, top(a)).Zip(all(b, top(b)))) { var p = a.members(a.u32(x.p + 0x38)).ToHashSet(); var q = b.members(b.u32(y.p + 0x38)).ToHashSet(); if (!p.SetEquals(q)) yield return $"loop at {x.head.id}: only model {string.Join(",", p.Except(q).Take(9))}; only real {string.Join(",", q.Except(p).Take(9))}"; }
    }
    /// <summary>the registers that are left, from the hash at T+0xca20, newest first</summary>
    public static IEnumerable<Sy> registers(Mem m) { for (long i = 0; i < 1024; i++) for (long g = m.T(0xca20 + i * 4), next; g != 0; g = next) { next = m.u32(g + 0x34); yield return m.sy(g); } }
    public static IEnumerable<string> table(Mem a, Mem b) {
        string text(Mem m, Sy g) { var v = m.sy(m.u32(g.p + 4)); long at(long f) => m.u32(g.p + f) is var p && p == 0 ? -1 : new Bl(m, p).id; return $"{g.id}={(v.cls == 0xd ? "c" + Grg.number(v) : v.id)} blocks {at(0x2c)}-{at(0x30)} sum {m.i32(g.p + 0x44)} last {m.u32(g.p + 0x48)}"; }
        var A = registers(a).Select(g => text(a, g)).ToList(); var B = registers(b).Select(g => text(b, g)).ToList(); if (!A.SequenceEqual(B)) { var x = A.Except(B).Take(3); var y = B.Except(A).Take(3); yield return $"registers: model {A.Count} {string.Join("; ", x)} | real {B.Count} {string.Join("; ", y)}"; }
        for (long i = 0; i < 8; i++) if (!a.members(a.T(0xdf00 + i * 4)).SequenceEqual(b.members(b.T(0xdf00 + i * 4)))) yield return $"registers of kind {i}"; if (a.T(0xdf98) != b.T(0xdf98)) yield return $"next register: model {a.T(0xdf98)}, real {b.T(0xdf98)}";
        IEnumerable<long> free(Mem m) { for (long g = m.T(0xdf20); g != 0; g = m.u32(g + 0x34)) yield return m.u32(g + 0x20); } if (!free(a).SequenceEqual(free(b))) yield return $"free registers: model {string.Join(",", free(a))}, real {string.Join(",", free(b))}";
    }
}

/// <summary>ComputeLifetimes 10057000 (15.37): appearances of a variable that are tied together through registers get one number each and are joined. From here on +0x30 and +0x34 of a block say what is read and written in memory</summary>
public static class ComputeLifetimes {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.sets(a, b, 0x2c, 0x30, 0x34, 0x38, 0x3c, 0x40, 0x44, 0x48, 0x4c)).Concat(Lives.loops(a, b)).Concat(numbers(a, b));
    static IEnumerable<string> numbers(Mem a, Mem b) {
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) foreach (var (o, q) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (Grg.open(o) && a.u32(o.p + 0x18) != b.u32(q.p + 0x18)) yield return $"number of {o.sym.id} in {x.op:x}: model {a.u32(o.p + 0x18)}, real {b.u32(q.p + 0x18)}";
        string text(Mem m, Sy v) => Grg.record(v) == 0 ? "" : string.Join(" | ", Lives.nodes(m, v).Select(e => string.Join(",", m.members(m.u32(e + 4))))) + $" set {string.Join(",", m.members(m.u32(Grg.record(v) + 4)))}"; var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id); foreach (var v in a.symbols()) if (v.cls != 0x10 && B.TryGetValue(v.id, out var w) && text(a, v) is var p && text(b, w) is var q && p != q) yield return $"lifetimes of {v.id}: model {p}, real {q}";
    }
    public static void run(Mem m) => all(m, new(m, m.arg[0]), m.arg[1]);
    public static long all(Mem m, Bl last, long constants) {
        List<long> part(Bl b, long at, bool of) => m.members(m.u32(b.p + at)).Where(k => k < constants == of).ToList();
        for (var b = last; !b.no; b = b.prev) { m.w32(b.p + 0x2c, 0); m.w32(b.p + 0x30, m.emptySet(9)); m.w32(b.p + 0x34, m.emptySet(9)); foreach (var (to, from) in new[] { (0x38L, 0x48L), (0x3c, 0x4c) }) { Grg.set(m, b.p + to, part(b, from, false)); Grg.set(m, b.p + from, part(b, from, true)); } }
        foreach (var v in m.symbols()) if (v.cls != 0x10 && Grg.record(v) is var r && r != 0 && m.u32(r + 4) is var s && s != 0) { foreach (var y in Grg.parts(v)) if (Grg.number(y) is var k && k != 0 && m.u32(Grg.record(y) + 8) == 0) m.take(s, k); if (!m.members(s).Any()) { m.hit("lifetimes: a variable others can reach is only read"); m.w32(r + 4, 0); } }
        long next = 1; var live = new List<Sy>(); long now(Sy v) => m.u32(Grg.record(v) + 0x14); void run(Sy v, long n) => m.w32(Grg.record(v) + 0x14, n);
        void fresh(Sy v) { long e = m.alloc(8), s = m.emptySet(9); m.put(s, next); m.w32(e + 4, s); m.w32(e, m.u32(Grg.record(v) + 0xc)); m.w32(Grg.record(v) + 0xc, e); run(v, next++); }
        // SetUpSyms 10053a80: these are in a register at the end of the block in front
        void enter(IEnumerable<long> what, long there) { foreach (long k in what) { var v = Grg.candidate(m, k); live.Insert(0, v); long n = -1; foreach (long e in Lives.nodes(m, v)) { n = m.members(m.u32(e + 4)).Where(x => m.has(there, x)).DefaultIfEmpty(-1).First(); if (n != -1) break; } if (n != -1) run(v, n); else { m.hit("lifetimes: a new one at the end of a block"); m.put(there, next); fresh(v); } } }
        m.w32(last.p + 0x44, m.emptySet(9));
        for (var b = last; ;) {
            long use = m.u32(b.p + 0x30), kill = m.u32(b.p + 0x34), l = m.u32(b.p + 0xac), loop = l == 0 ? 0 : m.u32(l + 0x38); void read(long k) { m.put(use, k); if (loop != 0) m.put(loop, k); }
            void lost(Sy v) { if (Grg.number(v) is var n && n != 0) { m.take(use, n); m.put(kill, n); } if (!v.@base.part.no) foreach (var y in Grg.parts(v)) if (y != v && v.off <= y.off && y.off + y.size <= v.off + v.size && Grg.number(y) is var k && k != 0) { m.take(use, k); m.put(kill, k); } }
            for (var x = b.end; x != b.first; x = x.prev) {
                if (!x.instr) continue;
                foreach (var o in x.dsts()) {
                    if (o.kind == Grg.SYM) { lost(o.sym); continue; } if (!Grg.open(o)) continue; var v = Grg.stands(o.sym); if (v.cls == 0xd) { m.w32(o.p + 0x28, m.u32(Grg.record(v) + 0xc)); m.w32(o.p + 0x18, 0); continue; }
                    if (now(v) == 0) { m.hit("lifetimes: written and not read"); fresh(v); live.Insert(0, v); } m.w32(o.p + 0x18, now(v)); if ((o.fl & 0xf) == 0) { run(v, 0); live.Remove(v); } lost(v);
                }
                foreach (var o in x.srcs()) switch (o.kind) {
                    case Grg.REG: { if (!Grg.open(o)) break; var v = Grg.stands(o.sym); long r = Grg.record(v); if (v.cls == 0xd) { m.w32(r + 0x14, m.u32(r + 0x14) + 1); m.w32(o.p + 0x28, m.u32(r + 0xc)); m.w32(o.p + 0x18, 0); break; } if (now(v) == 0) { fresh(v); live.Insert(0, v); } m.w32(o.p + 0x18, now(v)); break; }
                    case Grg.SYM: foreach (var y in Grg.parts(o.sym)) if ((y == o.sym || Grg.over(y, o.sym)) && Grg.number(y) is var k && k != 0 && m.i32(Grg.record(y) + 8) > 0) read(k); break;
                    case Grg.INDIR or Grg.SETS: foreach (var v in m.inside(o.kind == Grg.INDIR ? o.aset : m.u32(o.p + 0x24))) if (Grg.record(v) is var r && r != 0) foreach (long k in m.members(m.u32(r + 4)).ToList()) read(k); break;
                }
            }
            var here = live.Select(now).ToList(); Grg.set(m, b.p + 0x40, here); bool joined = false; var before = b.prev;
            foreach (var a in b.from()) {
                var P = a.from; if (P == before) joined = true; long there = m.u32(P.p + 0x44); if (there == 0) { Grg.set(m, P.p + 0x44, here); continue; }
                foreach (var v in live) {
                    long hit = Lives.nodes(m, v).FirstOrDefault(e => m.members(m.u32(e + 4)).Any(k => m.has(there, k))), n = now(v); if (hit == 0) { m.put(there, n); continue; } if (m.has(m.u32(hit + 4), n)) continue; m.hit("lifetimes: two become one");
                    long cell = Grg.record(v) + 0xc; while (!m.has(m.u32(m.u32(cell) + 4), n)) cell = m.u32(cell); long gone = m.u32(cell); foreach (long k in m.members(m.u32(gone + 4)).ToList()) m.put(m.u32(hit + 4), k); m.w32(cell, m.u32(gone));
                }
            }
            if (before.no) break;
            if (joined) { var mine = m.members(m.u32(b.p + 0x38)).ToHashSet(); enter(m.members(m.u32(before.p + 0x3c)).Where(k => !mine.Contains(k)).ToList(), m.u32(before.p + 0x44)); }
            else { m.hit("lifetimes: the block in front leads elsewhere"); foreach (var v in live) run(v, 0); live.Clear(); if (m.u32(before.p + 0x44) == 0) m.w32(before.p + 0x44, m.emptySet(9)); enter(m.members(m.u32(before.p + 0x3c)).ToList(), m.u32(before.p + 0x44)); }
            b = before;
        }
        foreach (long group in new[] { 0xec30L, 0xec34 }) for (long e = m.u32(m.T(group) + 0x38); e != 0; e = m.u32(e)) if (Grg.record(m.sy(m.u32(e + 4))) is var r && r != 0) foreach (long k in m.members(m.u32(r + 4)).ToList()) m.put(m.u32(last.p + 0x30), k);
        for (var b = last; !b.no; b = b.prev) foreach (var (to, from) in new[] { (0x38L, 0x48L), (0x3c, 0x4c) }) { m.w32(b.p + to, m.u32(b.p + from)); m.w32(b.p + from, 0); } return next;
    }
}

/// <summary>CreateGlobregs 100e18c0 (15.41): one register symbol per lifetime, in the order of the symbol table. The table leads from the number of a lifetime to its register</summary>
public static class CreateGlobregs {
    public static IEnumerable<string> check(Mem a, Mem b) => Lives.table(a, b);
    public static void run(Mem m) => all(m, m.arg[0]);
    public static void all(Mem m, long table) {
        for (long at = 0xdfa0; at < 0xe0a0; at += 4) for (long e = m.T(at); e != 0; e = m.u32(e)) {
            var v = m.sy(m.u32(e + 4)); long r = Grg.record(v); if (m.i32(r + 0x14) >= 1) continue; m.hit("registers: a constant nobody uses"); long g = m.u32(r + 0xc), kind = m.glob(0x10001670 + Grg.K(m.sy(m.u32(g + 4)).type) * 4); m.w32(r + 0xc, 0); remove(m, g); m.take(m.T(0xdf00 + kind * 4), m.u32(g + 0x20));
        }
        foreach (var v in m.symbols().ToList()) if (v.cls != 0x10 && Grg.record(v) != 0) foreach (long e in Lives.nodes(m, v).ToList()) { var g = Grg.register(v); foreach (long k in m.members(m.u32(e + 4))) m.w32(table + k * 4, g.p); }
    }
    /// <summary>ColRemoveGlobregFromHashTable 10197a70: its number is used again</summary>
    public static void remove(Mem m, long g) {
        long n = m.u32(g + 0x20), cell = m.tls + 0xca20 + (n & 0x3ff) * 4; while (m.u32(cell) != g) cell = m.u32(cell) + 0x34; m.w32(cell, m.u32(g + 0x34)); for (long i = 0; i < 100; i += 4) m.w32(g + i, 0); m.w32(g + 0x34, m.T(0xdf20)); m.w32(m.tls + 0xdf20, g); m.w32(g + 0x20, n);
    }
}

/// <summary>RewriteAsGlobregs 100e1f70 (15.42): the registers go into the operands, and a definition whose variable is read from memory later is followed by a store</summary>
public static class RewriteAsGlobregs {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.sets(a, b, 0x48, 0x4c)).Concat(Lives.table(a, b));
    public static void run(Mem m) => all(m, m.arg[1]);
    public static void all(Mem m, long table) {
        Sy register(long k) => m.sy(m.u32(table + k * 4)); void seen(Sy g, Bl b) { if (m.u32(g.p + 0x2c) == 0) m.w32(g.p + 0x2c, b.p); m.w32(g.p + 0x30, b.p); } long count = 0;
        foreach (var b in m.blocks().ToList()) {
            void border(long memory, long constants, long numbers) { var S = m.members(m.u32(b.p + constants)).ToHashSet(); foreach (long k in m.members(m.u32(b.p + numbers))) { var g = register(k); seen(g, b); S.Add(g.id); } m.w32(b.p + constants, 0); m.w32(b.p + numbers, 0); Grg.set(m, b.p + memory, S); }
            m.w32(b.p + 0x30, 0); m.w32(b.p + 0x34, 0); var needed = m.members(m.u32(b.p + 0x4c)).ToHashSet(); var keep = m.u32(b.p + 0x44); border(0x4c, 0x3c, 0x44); m.w32(b.p + 0x44, keep);
            void lost(Sy v) { needed.Remove(Grg.number(v)); if (!v.@base.part.no) foreach (var y in Grg.parts(v)) if (y != v && v.off <= y.off && y.off + y.size <= v.off + v.size) needed.Remove(Grg.number(y)); }
            for (Tu x = b.end.prev, before; x != b.first; x = before) {
                before = x.prev; if (!x.instr) continue; Load.line(m, x.line); count++;
                foreach (var o in x.dsts()) {
                    if (o.kind == Grg.SYM) { lost(o.sym); continue; } if (!Grg.open(o)) continue; var v = Grg.stands(o.sym); var g = register(m.u32(o.p + 0x18)); m.w32(o.p + 0x28, g.p); m.w32(g.p + 0x48, count); m.w32(o.p + 0x18, 0);
                    bool always = (o.fl & 0x2000) != 0 || (m.u8(v.@base.p + 0xa) & 1) != 0; if (x.op != 0x518 && (needed.Contains(Grg.number(v)) || always)) { m.hit("a store behind a definition"); var y = Store.exit(v, g, x); if (always) y.dst.fl |= 0x2000; } lost(v);
                }
                foreach (var o in x.srcs()) switch (o.kind) {
                    case Grg.REG: if (Grg.open(o)) { var g = register(m.u32(o.p + 0x18)); m.w32(o.p + 0x18, 0); m.w32(o.p + 0x28, g.p); seen(g, b); } break;
                    case Grg.SYM: foreach (var y in Grg.parts(o.sym)) if ((y == o.sym || Grg.over(y, o.sym)) && Grg.number(y) is var k && k != 0 && m.i32(Grg.record(y) + 8) > 0) needed.Add(k); break;
                    case Grg.INDIR or Grg.SETS: foreach (var v in m.inside(o.kind == Grg.INDIR ? o.aset : m.u32(o.p + 0x24))) if (Grg.record(v) is var r && r != 0) needed.UnionWith(m.members(m.u32(r + 4))); break;
                }
            }
            border(0x48, 0x38, 0x40); b.fl &= 0xfffffffe;
        }
        foreach (var b in m.blocks()) m.w32(b.p + 0x44, 0);
    }
}
public static class Store {
    /// <summary>CmdInsertExit 10186800 (15.43): a store of a register into its variable (0x519) behind an instruction</summary>
    public static Tu exit(Sy v, Sy g, Tu at) {
        var m = v.m; long t = v.type; if (t == m.glob(0x103fa628)) t = m.glob(0x103fa62c); var s = m.make(Grg.REG, 0x4fb, t); m.w32(s.p + 0x24, v.p); m.w32(s.p + 0x28, g.p); var d = m.make(Grg.SYM, v.cls is >= 3 and <= 6 ? 0x4fc : 0x4fd, t); d.sym = v; var x = m.ins(0x519, t, d, m.tu(0), s); x.after(at); return x;
    }
}

/// <summary>NColHandleWorthlessCandidates 10055f10 (15.44): registers that save nothing are given back</summary>
public static class NColHandleWorthlessCandidates {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.sets(a, b, 0x48, 0x4c)).Concat(Lives.table(a, b));
    public static void run(Mem m) {
        bool speed = m.T(0xdd08) != 0, special = false; long weight = 1, extra = 0; var b = new Bl(m, 0); void add(Tu o, long n) { long g = m.u32(o.p + 0x28); if (m.u32(g + 0x2c) == 0) m.w32(g + 0x2c, b.p); m.w32(g + 0x30, b.p); m.w32(g + 0x44, m.u32(g + 0x44) + n & 0xffffffff); }
        for (var x = m.blocks().First().first; !x.no; x = x.next) {
            if (!x.instr) {
                if (x.kind != 0x19 || m.u32(x.p + 0x28) == 0) continue; b = new(m, m.u32(x.p + 0x28)); extra = 0;
                if (!speed) { if ((m.u32(m.func + 0xe4) & 0x4000000) != 0 && ((b.fl & 0x200) != 0 || !x.next.no && x.next.op == 0x572)) { m.hit("worth: ways in and out of a try block"); special = true; extra = -10; } } else weight = m.u16(b.p + 0xbe) is var d && d < 5 ? 1L << (int)d : 32; continue;
            }
            foreach (var o in x.srcs()) if (o.kind == Grg.REG && !o.phys.no && o.phys.cls == 2) add(o, x.op == 0x519 ? extra - store(o.sym) * weight : load(o.sym) * weight); foreach (var o in x.dsts()) if (o.kind == Grg.REG && !o.phys.no && o.phys.cls == 2) add(o, x.op == 0x518 ? extra - load(o.sym) * weight : store(o.sym) * weight);
        }
        var gone = new List<long>(); foreach (var g in Lives.registers(m)) {
            long sum = m.i32(g.p + 0x44); bool one = m.u32(g.p + 0x2c) == m.u32(g.p + 0x30); if (special ? sum >= 0 || one : sum > 0 || sum == 0 && !one) continue; if (m.sy(m.u32(g.p + 4)).cls == 0xd) continue; m.hit("worth: a register that saves nothing"); if (!spill(m, g)) continue; gone.Add(g.id); CreateGlobregs.remove(m, g.p);
        }
        if (gone.Count > 0) foreach (var c in m.blocks()) foreach (long at in new[] { 0x48L, 0x4c }) foreach (long k in gone) m.take(m.u32(c.p + at), k);
    }
    /// <summary>CmdStoreCost 10055e70, CmdLoadCost 100561c0</summary>
    static long store(Sy v) => v.m.T(0xdd08) != 0 ? 2 : v.cls is >= 3 and <= 6 ? 3 : 6;
    static long load(Sy v) { var m = v.m; if (m.T(0xdd08) != 0) return v.cls == 0xd ? 1 : 2; if (v.cls != 0xd) return v.cls is >= 3 and <= 6 ? 3 : 6; var c = m.tu(m.u32(v.p + 0x2c)); return c.kind != Grg.CONST ? 5 : c.val == 0 ? 2 : c.val is >= -128 and < 128 ? 3 : 5; }
    /// <summary>NColSpillGlobreg 10186460 (15.46): true when it is nowhere in a register any more</summary>
    static bool spill(Mem m, Sy g) {
        long start = m.u32(g.p + 0x2c), last = m.u32(g.p + 0x30); if (start == 0) return false; bool all = true, fold = false, behind = false; var open = m.tu(0); bool mine(Tu o) => o.kind == Grg.REG && o.phys == g; var v = m.sy(m.u32(g.p + 4));
        void finish() { if (open.no) return; if (fold) { memory(open); new Lowering(m).legal(open); } else around(open); open = m.tu(0); }
        void memory(Tu x) {                                                                                                          // NColSpillGlobregInInstr 10186680
            bool plain = false, inside = false; foreach (var o in x.srcs().ToList()) if (mine(o)) { if ((o.fl & 0x80) == 0) plain = true; else inside = true; Grg.memory(o); } foreach (var o in x.dsts().ToList()) if (mine(o)) { Grg.memory(o); plain = true; }
            Load.line(m, x.line); m.hit("worth: an operand in memory"); if (plain) { new Lowering(m).legal(x); Grg.fit(x); } if (inside) new Lowering(m).legal(x);
        }
        void around(Tu x) { m.hit("worth: a load in front, a store behind"); Load.line(m, x.line); if (x.srcs().Any(mine)) Load.enter(v, x, g.p); if (x.dsts().Any(mine)) Store.exit(v, g, x); }  // NColAddGlobregLoadStores 10186760
        for (Tu x = new Bl(m, start).first, next; !x.no; x = next) {
            next = x.next; if (x.kind == 0x19 && m.u32(x.p + 0x28) is var at && at != 0) { if (behind) break; if (at == last) behind = true; continue; } if (x.kind == 0x1a) { finish(); continue; } if (!x.instr) continue;
            if (x.op == 0x519) { if (mine(x.src)) x.remove(); continue; } if (x.op == 0x518) { if (mine(x.dst)) { if (x.src.kind == Grg.INDIR) throw new NotImplementedException("NColSpillGlobreg: a load through a pointer"); x.remove(); finish(); } continue; }
            foreach (var o in x.srcs()) if (mine(o)) { if (open.no) { fold = true; open = x; } else { fold = false; all = false; } }
            foreach (var o in x.dsts().ToList()) if (mine(o)) { if (open.no) { fold = true; open = x; } else if (open != x) { if (o.sym == v) { finish(); open = x; fold = true; } else { m.hit("worth: another part is written"); all = false; fold = false; Store.exit(v, g, x); } } }
        }
        finish(); return all;
    }
}

/// <summary>GrgAvoidFpConstantLoads 1016ad10 (15.49): a float constant goes to memory as a whole number</summary>
public static class GrgAvoidFpConstantLoads {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b);
    public static void run(Mem m) {
        long I = m.glob(0x103e7938); foreach (var x in m.list().ToList()) {
            if (!x.instr || x.op != 0x159 || !value(x.src, out long n)) continue; var d = x.dst;
            if (d.kind == Grg.REG) { if (m.T(0xdd28) == 0 || d.sym.def.no) continue; var u = use(x); if (!u.no && u.op == 0x159 && u.dst.kind != Grg.REG) throw new NotImplementedException("GrgAvoidFpConstantLoads: over a register"); continue; }
            m.hit("a float constant is stored as a number"); var y = m.ins(Grg.MOV, I, m.copy(d), x, m.num(I, n)); if (y.dst.kind == Grg.SYM) y.dst.sym = m.part(y.dst.sym, 0, I, 4); y.dst.type = I; y.line = x.line; x.remove();
        }
    }
    /// <summary>MscIsFloatOrVectorConstant 10068180 for four bytes</summary>
    static bool value(Tu o, out long n) { var m = o.m; n = 0; if (o.kind is not (Grg.REG or Grg.SYM) || o.size != 4 || Grg.K(o.type) != 5) return false; long f = m.u32(o.sym.@base.p + 4); if (f != 0) for (long e = m.glob(0x103e8008); e != 0; e = m.u32(e)) if (m.u32(e + 0x14) == f && m.u32(e + 0x18) == o.sym.off && m.u32(e + 0x10) == 4) { n = BitConverter.SingleToInt32Bits((float)BitConverter.Int64BitsToDouble(m.i64(e + 4))); return true; } return false; }
    static Tu use(Tu x) { var v = x.dst.sym; for (var y = x.next; !y.no; y = y.next) if (y.instr && y.srcs().Any(s => s.kind is 1 or 2 && s.sym.@base == v.@base && (s.sym == v || Grg.over(s.sym, v)))) return y; return x.m.tu(0); }
}

/// <summary>MscVolatileCleanup 100640c0: an instruction carries the set of volatile places as source and target only as long as it touches a volatile place itself</summary>
public static class MscVolatileCleanup {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b);
    static bool mark(Tu o) => o.kind == Grg.SETS && (o.fl & 0x100) != 0;
    public static void run(Mem m) {
        foreach (var x in m.list()) {
            if (!x.instr) continue; bool to = x.dsts().Any(o => o.isvolatile), from = x.srcs().Any(o => o.isvolatile); if (to && !(x.srcs().Any(mark) && x.dsts().Any(mark)) || from && !x.dsts().Any(mark)) { m.hit("volatile: the sets are put back"); m.volatilize(x); continue; }
            if (!to) foreach (var o in x.srcs().Where(mark).ToList()) { m.hit("volatile: a source set goes"); x.drop(o); } if (!to && !from) foreach (var o in x.dsts().Where(mark).ToList()) { m.hit("volatile: a target set goes"); x.dropDst(o); }
        }
    }
}

/// <summary>Globregs 1016a6e0 (15.1): which values live in registers, front to back</summary>
public static class Globregs {
    public static IEnumerable<string> check(Mem a, Mem b) => Grg.operands(a, b).Concat(Grg.sets(a, b, 0x48, 0x4c)).Concat(Lives.table(a, b));
    public static void run(Mem m) {
        long T = m.tls; for (long i = 0; i < 8; i++) m.w32(T + 0xdf00 + i * 4, m.emptySet(9)); m.w32(T + 0xdf98, 1); m.w32(T + 0xdf20, 0); if (m.T(0xe0a0) == 0) m.w32(T + 0xe0a0, 1); for (long i = 0; i < 0x1000; i += 4) m.w32(T + 0xca20 + i, 0); for (long i = 0; i < 0x100; i += 4) m.w32(T + 0xdfa0 + i, 0);
        long constants = CmdIdentifyImmedCandidates.all(m); m.w32(T + 0xdf28, m.emptySet(9)); m.w8(T + 0xdf30, 0); long n = EnumerateSymbols.all(m, constants); GrgCollectEnterKilledLocal.run(m); m.w32(T + 0xdf9c, m.alloc(4 * n)); ReachingOccurGenKill.all(m, n); var top = new Lp(m, m.u32(m.func + 0xc));
        if (m.members(m.T(0xdf28)).Any()) GrgAvoidLousyLoadsInLoops.all(m, top.p); GrgPropagateSetsBackwards.run(m); GrgPropagateSetsForwards.all(m, true); GrgComputeMinimalSets.run(m); if ((m.u32(m.func + 0xe4) & 0x4800000) == 0) AvoidAirlocks.run(m); foreach (var b in m.blocks()) m.w32(b.p + 0x58, 0); Enterloads.run(m); m.w32(T + 0xdf24, 0);
        InitLoopRefdSyms.all(m, top, n); long numbers = ComputeLifetimes.all(m, m.blocks().Last(), constants); PropagateRefsUp.all(m, top); GrgPropagateSetsBackwards.run(m); long table = m.alloc(4 * numbers); CreateGlobregs.all(m, table); RewriteAsGlobregs.all(m, table); if (m.glob(0x103e785c) != 0) NColHandleWorthlessCandidates.run(m); GrgAvoidFpConstantLoads.run(m); if (m.T(0xec38) != 0) MscVolatileCleanup.run(m);
    }
}
