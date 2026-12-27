using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>the use lists of the late optimizer (TLS+0x114cc): 12 bytes per definition {count, room, pairs {address of the field that points to the operand, instruction}}. Their order decides what the peepholes see first</summary>
public static class Uses {
    static long number(Tu d) => d.m.u32(d.p + 0x14) >> 2;
    static long row(Tu d) => d.m.T(0x114cc) + 12 * number(d);
    public static int count(Tu d) => (int)d.m.u32(row(d));
    /// <summary>the readers of a definition in the order of the list</summary>
    public static IEnumerable<(Tu leaf, Tu x)> of(Tu d) { var m = d.m; long r = row(d), n = m.u32(r), l = m.u32(r + 8); for (long i = 0; i < n; i++) yield return (m.tu(m.u32(m.u32(l + 8 * i))), m.tu(m.u32(l + 8 * i + 4))); }
    /// <summary>is the operand kept in a list? (`constants`: a phi of a place has constants)</summary>
    static bool kept(Tu o, bool constants = false) => (Ssa.operand(o) || constants && o.kind == 7) && !Ssa.link(o).no;
    static IEnumerable<(long slot, Tu o)> sources(Tu x) { long s = x.p + 0x30; foreach (var o in x.srcs().ToList()) { yield return (s, o); s = o.p + 4; } }
    static void enter(Tu d, long slot, Tu x) {
        var m = d.m; long r = row(d), n = m.u32(r), room = m.u32(r + 4);
        if (n == room) { long more = n == 0 ? 1 : 2 * n, l = m.alloc(8 * more), old = m.u32(r + 8); for (long i = 0; i < 2 * n; i++) m.w32(l + 4 * i, m.u32(old + 4 * i)); m.w32(r + 8, l); m.w32(r + 4, more); }
        m.w32(r, n + 1); long at = m.u32(r + 8) + 8 * n; m.w32(at, slot); m.w32(at + 4, x.p);
    }
    /// <summary>SsaAddAllUses 100797e0: the sources of an instruction go to the ends of their lists</summary>
    public static void add(Tu x) { foreach (var (s, o) in sources(x)) if (kept(o)) enter(Ssa.link(o), s, x); }
    /// <summary>SsaAddForwardEdge 1008f680: a new definition with an empty list</summary>
    static long fresh(Mem m) {
        long n = m.T(0x114dc), t = m.T(0x114cc); if (n + 2 == m.T(0x114e0)) { long room = Math.Max(n + 12, 6 * (n + 2) / 5), l = m.alloc(12 * room); for (long i = 0; i < 3 * (n + 2); i++) m.w32(l + 4 * i, m.u32(t + 4 * i)); m.w32(m.tls + 0x114e0, room); m.w32(m.tls + 0x114cc, t = l); }
        m.w32(m.tls + 0x114dc, ++n); m.w32(t + 12 * n, 0); m.w32(t + 12 * n + 4, 2); m.w32(t + 12 * n + 8, m.alloc(16)); return n;
    }
    /// <summary>PpAddCcDst 1008ee60: the instruction sets the flags from now on</summary>
    public static void flags(Tu x) { var m = x.m; var d = Phys.leaf(m, m.sy(m.T(0x113f4) + 0x89e4), m.glob(0x103fa2d8)); x.appendDst(d); define(x.dsts().Last(), x); }
    /// <summary>the target gets a definition number of its own</summary>
    public static void define(Tu d, Tu x) { var m = x.m; m.w32(d.p + 0x14, fresh(m) << 2 | 2); m.w32(d.p + 0x18, x.p); }
    /// <summary>SsaRemoveAllUses 1007b6e0</summary>
    public static void remove(Tu x) => remove(x, null);
    /// <summary>every reader of `from` reads `to` from now on</summary>
    public static void hand(Tu from, Tu to) { foreach (var (o, x) in of(from).ToList()) { removeOne(x, o); from.m.w32(o.p + 0x18, to.p); enter(to, slot(x, o), x); } }
    static long slot(Tu x, Tu one) { foreach (var (s, o) in sources(x)) if (o == one) return s; throw new InvalidOperationException("the operand is not in its instruction"); }
    /// <summary>PpSsaTupRemoveSrc: a source leaves, the uses of the whole instruction go to the end of their lists</summary>
    public static void without(Tu x, Tu o) { remove(x); x.drop(o); add(x); }
    /// <summary>SsaRemoveUse 1019b520</summary>
    public static void removeOne(Tu x, Tu one) => remove(x, one);
    static void remove(Tu x, Tu? one) {
        var m = x.m; foreach (var (s, o) in sources(x)) {
            if (one is not null && one != o) continue;
            if (!kept(o, true) || number(Ssa.link(o)) == 0) continue; long r = row(Ssa.link(o)), n = m.u32(r), l = m.u32(r + 8), i = 0; while (m.u32(l + 8 * i) != s) if (++i >= n) throw new InvalidOperationException("SsaRemoveAllUses: the operand is in no list");
            for (; i + 1 < n; i++) { m.w32(l + 8 * i, m.u32(l + 8 * i + 8)); m.w32(l + 8 * i + 4, m.u32(l + 8 * i + 12)); } m.w32(r, n - 1);
        }
    }
    /// <summary>SsaComputeForwardEdges 10168f10, SsaFillForwardVects 10168f90: the blocks from last to first, each from top to bottom</summary>
    public static void fill(Mem m, long definitions) {
        long t = m.alloc(12 * (definitions + 2)); for (long i = 0; i < 3 * (definitions + 2); i++) m.w32(t + 4 * i, 0); m.w32(m.tls + 0x114cc, t); m.w32(m.tls + 0x114e0, definitions + 2);
        foreach (var b in m.blocks().Reverse()) foreach (var x in b.list()) if (Ssa.takes(x)) foreach (var (s, o) in sources(x)) if (kept(o, true)) enter(Ssa.link(o), s, x);
    }
    /// <summary>a removed phi stays in the lists of what it read: only readers that are still there count</summary>
    public static IEnumerable<string> check(Mem a, Mem b) {
        var A = Ssa.places(a); var B = Ssa.places(b); string show(Tu d, Dictionary<long, string> P) => string.Join(" ", of(d).Where(u => P.ContainsKey(u.x.p) && u.x.instr && u.x.srcs().Any(o => o == u.leaf)).Select(u => P.GetValueOrDefault(u.leaf.p, "?")));
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr && y.instr) foreach (var (d, e) in x.dsts().Zip(y.dsts())) if (Ssa.operand(d) && number(d) != 0 && number(d) == number(e) && show(d, A) is var s && show(e, B) is var r && s != r) yield return $"uses of {A[d.p]} ({x.op:x}): model {s}, real {r}";
    }
}

/// <summary>SsaPrunePhis 1007b2e0: a phi or rho no instruction reads, not even through others, goes</summary>
public static class SsaPrunePhis {
    const long PHI = 0x529, RHO = 0x52a;
    public static void run(Mem m) {
        var needed = new HashSet<long>(); var work = new Stack<Tu>(); bool joint(Tu x) => x.op is PHI or RHO;
        void from(Tu x) { foreach (var o in x.srcs()) if ((Ssa.operand(o) || o.kind == 7) && (m.u32(o.p + 0x14) & 3) == 0 && Ssa.link(o) is { no: false } d && (m.u32(d.p + 0x14) & 3) == 2 && Ssa.link(d) is { no: false } p && joint(p) && needed.Add(p.p)) work.Push(p); }
        foreach (var x in m.list()) if (x.instr && Ssa.takes(x) && !joint(x)) from(x);
        while (work.Count > 0) from(work.Pop());
        var gone = m.list().Where(x => joint(x) && !needed.Contains(x.p)).ToList(); foreach (var x in gone) Uses.remove(x);
        foreach (var x in gone) { m.hit("a phi nobody reads"); x.remove(); } foreach (long p in needed) m.w8(p + 0x24, 1);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Ssa.check(a, b).Concat(Uses.check(a, b));
}

/// <summary>LgoOptimizeBackward 1007b820: an extension whose upper part nobody reads becomes a mov</summary>
public sealed class LgoOptimizeBackward(Mem m) {
    readonly Dictionary<long, List<(Tu leaf, Tu x)>> readers = new(); readonly Dictionary<long, long> known = new();
    static long number(Tu d) => d.m.u32(d.p + 0x14) >> 2;
    List<(Tu leaf, Tu x)> of(Tu d) => readers.GetValueOrDefault(number(d)) ?? [];

    public static void run(Mem m) => new LgoOptimizeBackward(m).go();
    void go() {
        foreach (var x in m.list()) if (x.instr && Ssa.takes(x)) foreach (var o in x.srcs()) if (Ssa.operand(o) && m.u32(o.p + 0x14) == 0 && Ssa.link(o) is { no: false } d) { if (!readers.TryGetValue(number(d), out var l)) readers[number(d)] = l = []; l.Add((o, x)); }
        foreach (var x in m.list().Reverse().ToList()) if (x.instr && bits(x.op) is > 0 and var n && dead(x.dst) >= 64 - n && worth(x)) {
            m.hit("late: an extension becomes a mov"); x.op = 0x13b; x.type = Phys.type(x.type >> 12 & 0x1f, x.src.type & 0xfff); m.retype(x.dst, 0, x.type);
        }
    }
    static long bits(long op) => op switch { 0x15b or 0x160 => 8, 0x15d or 0x162 => 16, 0x15c or 0x161 => 32, _ => 0 };
    /// <summary>LgoGetDstHighDead 101994b0: how many of the upper bits no reader looks at</summary>
    long dead(Tu d) { if (known.TryGetValue(number(d), out long n)) return n; n = 64; foreach (var (o, x) in of(d)) { n = Math.Min(n, dead(o, x)); if (n == 0) break; } return known[number(d)] = n; }
    /// <summary>LmdComputeSrcHighDead 10199530</summary>
    long dead(Tu o, Tu x) {
        int at = x.srcs().ToList().FindIndex(s => s == o) + 1; var d = x.dst; bool reg(Tu a) => !a.no && a.kind == 1; if (bits(x.op) is > 0 and var n) return at == 1 ? Math.Max(dead(d), 64 - n) : 0;
        switch (x.op) {
            case 0x13b: return reg(d) && reg(x.src) && at == 1 ? dead(d) : 0;
            case 3 or 0xa or 0x16d or 0x2b5: return of(d.next).Count == 0 && reg(d) && reg(x.src) && (at == 1 || at == 2 && reg(x.src.next)) ? dead(d) : 0;
            case >= 0x22 and <= 0x31: return at is 1 or 3 ? dead(d) : 0;
            case 0x32: return (o.fl & 0x80) == 0 ? 8 * (8 - (x.type & 0xfff)) : 0;
            case 0x577: return d.no ? 8 * (8 - (o.type & 0xfff)) : 0;
            default: return 0;
        }
    }
    /// <summary>LmdDeadExtendToMoveWorthIt 101996f0</summary>
    bool worth(Tu x) {
        var (d, s) = (x.dst, x.src); if (d.kind == 1 && s.kind != 1 || (s.type & 0xfff) < 4 && s.phys.@base != d.phys.@base) return false;
        var l = of(d); return l.Count <= 1 || l.Any(u => u.x.op != x.op);
    }
    public static IEnumerable<string> check(Mem a, Mem b) => Ssa.check(a, b);
}
