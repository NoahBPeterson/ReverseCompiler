using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>GdfResetRegionConstants 1017b360: the marks "stays the same in the loop" (operand +0x1c, 0x20000) go</summary>
public static class GdfResetRegionConstants {
    public static void run(Mem m) { foreach (var x in m.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) o.fl &= ~0x20000L; }
    public static IEnumerable<string> check(Mem a, Mem b) => Regions.marks(a, b);
}

/// <summary>GdfMarkRegionConstants 100861a0, GdfMarkRegionConstantsLoop 10099830: which operands have the same value in every pass of the innermost loop around them? Every loop also gets the set of the source's variables nothing in it writes (+0x34)</summary>
public static class GdfMarkRegionConstants {
    public static void run(Mem m) {
        long top = m.u32(m.func + 0xc); if (top == 0) return; long pool = m.T(0x11534); var user = m.members(m.u32(pool + 0x40)).Concat(m.members(m.u32(pool + 0x44))).ToHashSet(); m.w32(m.tls + 0xdd70, set(m, user, 8));          // GdfCalcUserSyms 10086230
        var been = new HashSet<long>(); foreach (var l in new Lp(m, top).row()) loop(l, [], [], been, user);
        foreach (var b in m.blocks()) b.fl = b.fl & ~1L | (been.Contains(b.p) ? 1L : 0);
    }
    static long set(Mem m, IEnumerable<long> members, long pool) { long s = m.alloc(8); m.w32(s + 4, pool); m.fill(s, members); return s; }
    static bool same(Sy a, Sy b) => a == b || a.off < b.off + b.size && b.off < a.off + a.size;
    static IEnumerable<Sy> parts(Sy v) { for (var y = v.@base; !y.no; y = y.part) yield return y; }
    /// <summary>`written` and `sets` go on from one inner loop to the next: what the first one writes also counts for the second</summary>
    static void loop(Lp l, HashSet<long> written, HashSet<long> sets, HashSet<long> been, HashSet<long> user) {
        var m = l.m; if (!l.child.no) foreach (var c in l.child.row()) loop(c, written, sets, been, user); if ((l.fl & 1) != 0) { m.w32(l.p + 0x34, set(m, [], 3)); return; }
        var B = GoptUpdateDataFlow.body(l).Where(b => !been.Contains(b.p)).ToList(); void write(Sy v) { foreach (var y in parts(v)) if (same(y, v)) written.Add(y.id); }
        foreach (var x in B.SelectMany(b => b.list())) if (x.instr) foreach (var d in x.dsts()) { if (d.kind < 3) { if (d.sym.def.no) write(d.sym); } else { long n = d.kind == 6 ? d.aset : m.u32(d.p + 0x24); if (sets.Add(n)) foreach (var v in m.inside(n)) write(v); } }
        m.w32(l.p + 0x34, set(m, user.Where(n => !written.Contains(n)), 3));
        bool stays(Tu o) {
            if (o.kind is 1 or 2) return o.sym.def.no && !written.Contains(o.sym.id); if (o.kind is 3 or 4 or 7 or 8 or 9) return true; if (o.kind is not (5 or 6)) return false;
            if (o.kind == 6 && m.inside(o.aset).Any(v => parts(v).Any(y => written.Contains(y.id)))) return false; if (o.op != 0x4fe) return true; var b = o.@base; return !Ssa.once(b) && !written.Contains(m.sy(m.u32(b.p + 0x24)).id);
        }
        foreach (var x in B.SelectMany(b => b.list())) if (x.instr) foreach (var o in x.srcs()) { o.fl &= ~0x20000L; if (stays(o)) o.fl |= 0x20000; }
        foreach (var b in B) { foreach (var x in b.list()) if (x.instr && Ssa.once(x.dst) && (x.dst.fl & 0x20000) == 0 && x.srcs().All(o => (o.fl & 0x20000) != 0)) { x.dst.fl |= 0x20000; x.user(out var by); by.fl |= 0x20000; } been.Add(b.p); }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Regions.marks(a, b).Concat(Regions.sets(a, b));
}

/// <summary>GoptSortRegionConstants 10185ba0: `(a + i) + b` with a and b that stay the same in the loop is written as `(a + b) + i`, so that a + b can leave the loop</summary>
public static class GoptSortRegionConstants {
    public static void run(Mem m) {
        if (m.u32(m.func + 0xc) == 0) return; static bool mark(Tu o) => (o.fl & 0x20000) != 0;
        for (var x = m.first.next; x != m.last;) {
            var next = x.next; if (x.op != 0x52c || m.u8(x.p + 0x25) == 0x12 || !Ssa.once(x.dst)) { x = next; continue; } m.line = x.line; if (x.line != 0) m.w32(m.tls + 0xdcb0, x.line + m.u32(m.func + 0x48));
            var u = x.user(); if (u.op != 0x52c) { x = next; continue; } if (x.dst.cmp(u.src) != 0) u.swap(); if (x.dst.cmp(u.src) != 0) { x = next; continue; }
            Tu a = x.src, b = a.next, c = u.src.next; if (!mark(c) || mark(a) == mark(b)) { x = next; continue; } var v = mark(a) ? b : a; if (v.kind != 2) { x = next; continue; }
            m.hit("a value that stays the same goes first"); x.drop(v); v.fl &= ~0x40L; u.drop(c); c.fl &= ~0x40L; c = x.append(c); v = u.append(v); x.dst.fl |= 0x20000; u.src.fl |= 0x20000; next = x.next;
            bool needV = Ssa.once(v), needC = Ssa.once(c); if (needV || needC) for (var y = next; y != u; y = y.next) { if (y.dst.no) continue; if (needV && y.dst.cmp(v) == 0) needV = false; if (needC && y.dst.cmp(c) == 0) needC = false; if (needV || needC) continue; m.hit("the sum goes behind what it needs"); x.cut(); x.after(y); break; }
            x = next;
        }
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Regions.marks(a, b);
}

static class Regions {
    public static IEnumerable<string> marks(Mem a, Mem b) { foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) foreach (var (o, q) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (((o.fl ^ q.fl) & 0x20000) != 0) yield return $"stays in the loop, {x.op:x} kind {o.kind}: real {(q.fl & 0x20000) != 0}"; }
    public static IEnumerable<string> sets(Mem a, Mem b) {
        IEnumerable<Lp> all(Mem m) { IEnumerable<Lp> down(Lp l) => l.no ? [] : l.row().SelectMany(x => new[] { x }.Concat(down(x.child))); return down(new(m, m.u32(m.func + 0xc))); }
        foreach (var (p, q) in all(a).Zip(all(b))) { var s = a.members(a.u32(p.p + 0x34)).ToList(); var t = b.members(b.u32(q.p + 0x34)).ToList(); if (!s.SequenceEqual(t)) yield return $"loop at block {p.head.id} +34: only model {string.Join(" ", s.Except(t).Take(20))}; only real {string.Join(" ", t.Except(s).Take(20))}"; }
    }
}
