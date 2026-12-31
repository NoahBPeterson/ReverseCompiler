using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Chapter 16: the register allocator. NColZeroSymScratch 10179100 (ch16 16.3)</summary>
public static class NColZeroSymScratch {
    public static IEnumerable<string> check(Mem a, Mem b) => NColInitializeSyms.scratch(a, b, 0x38, 0x3c, 0x40, 0x44);
    public static void run(Mem m) { foreach (var v in m.symbols()) if (v.cls != 0x10) foreach (long f in new[] { 0x38L, 0x3c, 0x40, 0x44 }) m.w32(v.p + f, 0); }
}

/// <summary>NColCanon 1008fed0 (16.9): one symbol for each thing that shall get a register. Two registers of chapter 15 that came from one variable are two symbols from here on</summary>
public static class NColCanon {
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (var s in Grg.operands(a, b)) yield return s; if (a.T(0x1196c) != b.T(0x1196c)) yield return $"references to the frame: model {a.T(0x1196c)}, real {b.T(0x1196c)}"; string text(Sy v) => $"{v.id}:{v.cls:x}:{v.type:x}:{v.size}+{v.off} of {v.@base.id}"; var A = a.symbols().Where(v => v.cls != 0x10).Select(text).ToHashSet(); var B = b.symbols().Where(v => v.cls != 0x10).Select(text).ToHashSet();
        if (!A.SetEquals(B)) yield return $"symbols: only model {string.Join(" ", A.Except(B).Take(5))}; only real {string.Join(" ", B.Except(A).Take(5))}"; IEnumerable<long> free(Mem m, long at) { int n = 0; for (long s = m.u32(m.T(0x11534) + at); s != 0 && n++ < 5000; s = m.u32(s + 0x2c)) yield return m.u32(s + 0x20); }
        foreach (long at in new[] { 0x2cL, 0x30 }) if (!free(a, at).SequenceEqual(free(b, at))) yield return $"free symbols {at:x}: model {string.Join(",", free(a, at).Take(8))}, real {string.Join(",", free(b, at).Take(8))}";
    }
    static Tu find(IEnumerable<Tu> L, Sy r) => L.FirstOrDefault(o => o.kind == Grg.REG && !o.phys.no && o.phys == r);
    public static void run(Mem m) {
        var own = new Dictionary<long, Sy>(); var L = new Lowering(m); bool fast = m.T(0xdcf4) != 0; void clear(Tu o) => m.w32(o.p + 0x28, 0);
        if (fast) for (long i = 0; i < 1024; i++) for (long g = m.T(0xca20 + i * 4); g != 0; g = m.u32(g + 0x34)) {
            var v = m.sy(m.u32(g + 4)); long f = m.u32(v.@base.p + 4); Sy s; if (f == 0 || m.u8(f + 0x34) != 1) { m.hit("a register of a temporary or a constant"); s = m.temp(v.type); }
            else {
                m.hit("a register of a variable: a new variable"); m.w32(v.@base.p + 0x3c, m.u32(v.@base.p + 0x3c) + 1); long n = m.alloc(0x80); for (long k = 0; k < 0x80; k += 4) m.w32(n + k, m.u32(f + k)); m.w32(n + 0x28, m.key()); m.w32(n + 0x37, v.p); if (m.u32(f + 4) is var name && name != 0) { string text = m.text(name) + "$" + m.u32(v.@base.p + 0x3c); long c = m.alloc(text.Length + 1); for (int k = 0; k < text.Length; k++) m.w8(c + k, text[k]); m.w32(n + 4, c); } s = m.fresh(4); s.cls = 4; s.type = v.type; s.size = v.size; s.off = 0; s.@base = s; m.w32(s.p + 4, n);
                if ((v.b9 & 2) != 0) m.exposed(s);
                // newnametabwithname: a variable of its own size, with a first place on the stack (datalloc 100649a0) that StkStackAlloc replaces later if anything mentions it
                bool must = (v.bb & 0x10) != 0; long log = must ? v.align - 1 : (long)Math.Log2(Math.Clamp(v.size, 1, 8)); m.w32(n + 0x1c, v.size); m.w32(n + 0x20, 0x2000); m.w8(n + 0x3f, m.u8(n + 0x3f) & ~0xeL | 2); m.w8(n + 0x40, m.u8(n + 0x40) & 0xf | log << 4); m.w8(n + 0x42, must ? 0x20 : 0); s.align = log + 1; s.bb = s.bb & ~0x10L | (must ? 0x10L : 0); m.w32(n + 0x18, StkStackAlloc.place(m, v.size, 1L << (int)log));
            }
            own[g] = s;
        }
        if (fast) foreach (var x in m.list().ToList()) { Load.line(m, x.line); if (x.op is not (0x518 or 0x519)) continue; x.op = L.move(x.op == 0x518 ? x.src : x.dst); L.legal(x); }
        for (var x = m.blocks().Last().end; !x.no; x = x.prev) {
            if (!x.instr) continue;
            foreach (var o in x.srcs().ToList()) {
                if (o.kind != Grg.REG || o.phys.no) continue; var r = o.phys;
                if (r.cls == 3) {
                    if (r.def.no) { clear(o); continue; }
                    if (find(x.dsts(), r) is null) {
                        m.hit("a chain of two-address instructions"); var d = o.sym.def; long n = Math.Max(o.size, find(d.dsts(), r).size); while (find(d.srcs(), r) is { } t) { n = Math.Max(n, t.size); d = t.sym.def; n = Math.Max(n, find(d.dsts(), r).size); } m.w32(r.p + 0x34, m.temp(Grg.K(r.type) << 12 | n).p);
                    }
                    clear(o); o.sym = same(o.sym, m.sy(m.u32(r.p + 0x34)));
                } else if (r.cls == 1) {
                    var v = o.sym; if (v.cls == 1 || r.id >= 0x161 || r.id is >= 0x53 and <= 0x57 || v.def.no) continue; if (v.@base.part.no) { v.def = m.tu(0); continue; }
                    m.hit("a part of a value in a fixed register"); var d = v.def.dsts().First(t => t.kind is 1 or 2 && t.sym.@base == v.@base && (t.sym == v || Grg.over(t.sym, v))); var wide = v.size < d.size ? d.sym : v; var s = m.temp(wide.type); long at = v.off - wide.off, to = d.sym.off - wide.off; o.sym = m.part(s, at, o.type, o.size); d.sym = m.part(s, to, d.type, d.size);
                } else { clear(o); globreg(o, r, true); }
            }
            foreach (var o in x.dsts().ToList()) {
                if (o.kind != Grg.REG || o.phys.no) continue; var r = o.phys; if (r.cls == 3) { clear(o); if (!r.def.no) o.sym = same(o.sym, m.sy(m.u32(r.p + 0x34))); } else if (r.cls == 2) { clear(o); globreg(o, r, false); }
            }
        }
        void globreg(Tu o, Sy g, bool source) { var s = own[g.p]; var v = m.sy(m.u32(g.p + 4)); if (o.sym != v) o.sym = m.part(s, o.sym.off - v.off, o.type, o.size); else o.sym = source && v.cls == 0xd ? m.part(s, 0, o.type, o.size) : s; }
        Sy same(Sy v, Sy s) => v.size == s.size ? s : m.part(s, 0, v.type, v.size);
        if ((m.u32(m.func + 0xe4) & 0x20000) == 0) { foreach (var v in m.symbols()) if (v.cls != 0x10) m.w8(v.p + 0xa, m.u8(v.p + 0xa) & 0xfd); garbage(m); }
        long frame = 0; foreach (var x in m.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) if (o.kind is 5 or 6 && o.msym is { no: false } p && p.cls is >= 3 and <= 6) frame += 6; else if (o.op is 0x4fc or 0x500) frame += (o.sym.@base.b9 & 2) == 0 ? 1 : 6; m.w32(m.tls + 0x1196c, m.T(0x1196c) + frame);
    }
    /// <summary>SymWalkFunction 10090730: every symbol the function mentions</summary>
    internal static HashSet<long> mentioned(Mem m) {
        var seen = new HashSet<long>();
        void walk(Tu o) {                                                                                                            // SymWalkTuples 100907e0: a list with everything below it; the condition of an __assume stands beside the list
            for (; !o.no; o = o.next) switch (o.kind) {
                case 1: seen.Add(o.sym.p); if (!o.phys.no) seen.Add(o.phys.p); break; case 2 or 3: seen.Add(o.sym.p); break; case 5 or 6: if (!o.msym.no) seen.Add(o.msym.p); break;
                case >= 0xc and <= 0x16: if (o.op == 0x579) { m.hit("symbols of a list beside the function"); long r = m.u32(o.p + 0x3c), h = m.u32(r + 4); walk(m.tu(m.u32(r))); if (h != 0 && m.u32(h + 0x34) is var f && f != 0) walk(m.tu(m.u32(m.u32(m.u32(f + 8)) + 0x1c))); } if (o.op == 0x58d) { m.hit("symbols of an __assume"); walk(m.tu(m.u32(o.p + 0x3c))); } if (o.instr) { walk(o.src); walk(o.dst); } break;
            }
        }
        walk(m.blocks().First().first); return seen;
    }
    /// <summary>SymGarbageCollection 10090610: temporaries nothing mentions give their numbers back</summary>
    internal static void garbage(Mem m) {
        if ((m.u32(m.func + 0xe4) & 0x80000) != 0 && m.T(0x123f4) == 0) return; var seen = mentioned(m); long S = m.T(0x11534); foreach (var v in m.symbols()) if (v.cls != 0x10 && seen.Contains(v.p)) v.ba |= 2;       // SymMarkVisited 100909f0; a mark from an earlier round stays
        foreach (var v in m.symbols().ToList()) if (v.cls == 3 && v.@base == v) { if (Grg.parts(v).Any(y => (y.ba & 2) != 0)) { foreach (var y in Grg.parts(v)) y.ba &= ~2L; continue; } m.hit("a temporary nothing mentions"); foreach (var y in Grg.parts(v).ToList()) { y.cls = 0x10; m.w32(y.p + 0x2c, m.u32(S + 0x2c)); m.w32(S + 0x2c, y.p); } }
    }
}

/// <summary>NColInitializeSyms 1017a350 (16.11): the lifetimes get their numbers in the order of their first appearance, targets of an instruction in front of its sources</summary>
public static class NColInitializeSyms {
    public static IEnumerable<string> check(Mem a, Mem b) => scratch(a, b, 0x38, 0x40).Concat(a.T(0xf6a4) != b.T(0xf6a4) ? [$"end of the prologue: model {a.T(0xf6a4)}, real {b.T(0xf6a4)}"] : []);
    public static IEnumerable<string> scratch(Mem a, Mem b, params long[] at) { var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id); foreach (var v in a.symbols()) if (v.cls != 0x10 && B.TryGetValue(v.id, out var w)) foreach (long f in at) if (a.u32(v.p + f) != b.u32(w.p + f)) yield return $"symbol {v.id} +{f:x}: model {a.u32(v.p + f)}, real {b.u32(w.p + f)}"; }
    public static void run(Mem m) => all(m);
    public static (long lifetimes, long pieces, long tuples) all(Mem m) {
        long M = 0, P = 0, N = 0; bool loop = false; for (var x = m.blocks().First().first; !x.no; x = x.next) {
            N++; if (!x.instr) { if (x.kind == 0x17) m.w32(m.tls + 0xf6a8, x.p); else if (x.op == 0x595) m.w32(m.tls + 0xf6a4, N); else if (x.kind == 0x19 && m.u32(x.p + 0x28) is var b && b != 0) loop = m.u32(b + 0xac) != 0; continue; }
            foreach (var o in x.dsts().Concat(x.srcs())) if (o.kind == 1) { long s = o.sym.@base.p; if (m.u32(s + 0x38) != 0) continue; if (o.phys.no) m.w32(s + 0x38, ++M); else if (m.sy(s).cls != 1) m.w32(s + 0x38, ++P); } else if (o.kind == 2) { long s = o.sym.@base.p; m.w32(s + 0x40, m.u32(s + 0x40) + (loop ? 2 : 1)); }
        }
        return (M, P, N);
    }
}

/// <summary>NColDoLiveness 10221640 (16.12): the tables by number of the instruction, and in which blocks a lifetime lives. At a border it lives only where a use can follow AND a write or read can have come before</summary>
public static class NColDoLiveness {
    public const long LIFE = 0x5c, PIECE = 0xc, BLOCK = 0x34;
    public static long life(Mem m, long n) => m.T(0xf640) + n * LIFE;
    public static long piece(Mem m, long n) => m.T(0xf644) + n * PIECE;
    public static long record(Mem m, long b) => m.T(0xf648) + b * BLOCK;
    /// <summary>a fixed register the allocator looks after: not the stack pointer's parts and nothing behind the flags</summary>
    public static bool watched(Sy r) => r.id < 0x161 && r.id is < 0x53 or > 0x57 and < 0x161;
    public static string sets(Mem m, long at) => m.u32(at) == 0 ? "none" : string.Join(",", m.members(m.u32(at)));
    public static IEnumerable<string> check(Mem a, Mem b) => tables(a, b, a.arg[1], a.arg[2], [0, 4, 0x18, 0x1c, 0x20]);
    /// <summary>the tables of the allocator, field by field</summary>
    public static IEnumerable<string> tables(Mem a, Mem b, long M, long N, long[] at) {
        foreach (var (t, name) in new[] { (0xf650L, "block"), (0xf654, "instruction"), (0xf670, "loop depth"), (0xf674, "weight") }) for (long i = 1; i <= N; i++) if (a.u32(a.T(t) + i * 4) is var x && b.u32(b.T(t) + i * 4) is var y && x != y) yield return $"{name} of number {i}: model {x:x}, real {y:x}";
        for (long i = 1; i <= M; i++) foreach (long f in new[] { 4L, 0x40, 0x44, 0x58 }) if ((f == 0x58 ? a.u16(life(a, i) + f) : a.u32(life(a, i) + f)) is var x && (f == 0x58 ? b.u16(life(b, i) + f) : b.u32(life(b, i) + f)) is var y && x != y) yield return $"lifetime +{f:x}: number {i}, model {x:x}, real {y:x}";
        long P = a.symbols().Where(v => v.cls != 0x10 && a.list().Any(x => x.instr && x.srcs().Concat(x.dsts()).Any(o => o.kind == 1 && !o.phys.no && o.sym.@base.p == v.p))).Select(v => a.u32(v.p + 0x38)).DefaultIfEmpty(0).Max();
        for (long i = 1; i <= P; i++) foreach (long f in new[] { 0L, 4, 8 }) if (a.u32(piece(a, i) + f) is var x && b.u32(piece(b, i) + f) is var y && x != y) yield return $"piece +{f:x}: number {i}, model {x:x}, real {y:x}";
        for (long i = 0; i < 0x161; i++) if (a.u32(a.T(0xf6d0) + i * 4) is var x && b.u32(b.T(0xf6d0) + i * 4) is var y && x != y) yield return $"benefit of register {i:x}: model {x:x}, real {y:x}";
        for (long i = 0; i < a.T(0xf690); i++) {
            foreach (long f in at) if (sets(a, record(a, i) + f) is var x && sets(b, record(b, i) + f) is var y && x != y) yield return $"block +{f:x}: number {i}, model {x}, real {y}";
            foreach (long f in new[] { 0x24L, 0x28, 0x2c }) if (a.u32(record(a, i) + f) is var x && b.u32(record(b, i) + f) is var y && x != y) yield return $"block +{f:x}: number {i}, model {x:x}, real {y:x}";
        }
    }
    static bool dominated(Mem m, long block, long s) => (m.u32(m.u32(m.u32(block + 0x9c)) + (s >> 5) * 4) >> (int)(s & 31) & 1) != 0;
    static void put(Mem m, long at, IEnumerable<long> what) { long s = m.emptySet(8); m.fill(s, [.. what.Order()]); m.w32(at, s); }
    public static void run(Mem m) {
        long M = m.arg[1], N = m.arg[2]; foreach (long t in new[] { 0xf650L, 0xf654, 0xf670, 0xf674 }) m.w32(m.tls + t, m.alloc(N * 4 + 4)); void table(long t, long i, long v) => m.w32(m.T(t) + i * 4, v);
        long n = 0, b = -1, depth = 0, weight = 0, s = 0; var L = new List<Tu>(); for (var x = m.blocks().First().first; !x.no; x = x.next) {
            L.Add(x); n++; table(0xf654, n, x.p); if (!x.instr && x.kind == 0x19 && m.u32(x.p + 0x28) is var k && k != 0) {
                b++; depth = Math.Min(5, m.u16(k + 0xbe)); long r = record(m, b), zone = m.u32(k + 0xb4); m.w32(r + 0x24, n); m.w32(r + 0x28, depth);
                if (s != 0 && !dominated(m, m.u32(m.T(0xf64c) + b * 4), s)) s = 0;
                if (s != 0 && depth != 0 && zone != 0 && m.u32(m.u32(m.u32(k + 0xac) + 0x14) + 0xb8) <= s) { m.hit("an arm of a switch in a loop counts as outside"); zone = m.u32(zone); }
                weight = zone == 0 ? 0 : m.u32(zone + 0x18); m.w32(r + 0x2c, weight);
            }
            table(0xf650, n, b); table(0xf670, n, depth); table(0xf674, n, weight); if (!x.instr) continue; if (x.kind == 0x13 && s == 0 && m.T(0xdcf4) != 0) s = b;
            foreach (var o in x.dsts().Concat(x.srcs())) {
                if (o.kind != 1) continue; var v = o.sym.@base; long own = m.u32(v.p + 0x38);
                if (o.phys.no) { long l = life(m, own); if (m.u32(l + 0x40) == 0) { m.w32(l + 0x40, n); m.w32(l + 4, v.p); } m.w32(l + 0x44, n); long old = m.u16(l + 0x58); m.w16(l + 0x58, old == 0 ? o.size : Math.Min(old, o.size)); }
                else if (v.cls != 1 && watched(o.phys)) {
                    long q = piece(m, own); if (m.u32(q + 4) == 0) m.w32(q + 4, n); m.w32(q + 8, n); var was = m.sy(m.u32(q)); if (was.no || !(was.off < o.phys.off || o.phys.off + o.phys.size < was.off + was.size)) m.w32(q, o.phys.p);
                }
            }
        }
        long B = b + 1; HashSet<long>[] W = sets(), R = sets(), U = sets(); HashSet<long>[] sets() => [.. Enumerable.Range(0, (int)B).Select(_ => new HashSet<long>())]; bool any = false;
        for (int i = L.Count - 1; i >= 0; i--) {
            var x = L[i]; if (!x.instr) continue; long k = m.u32(m.T(0xf650) + (i + 1) * 4);
            foreach (var o in x.dsts()) if (across(o, true) is var c && c != 0) { W[k].Add(c); U[k].Add(c); R[k].Remove(c); }
            foreach (var o in x.srcs()) if (across(o, false) is var c && c != 0) { U[k].Add(c); R[k].Add(c); }
        }
        for (long k = 0; k < B; k++) { long r = record(m, k); put(m, r + 0x18, W[k]); put(m, r + 0x20, U[k]); put(m, r + 0x1c, R[k]); }
        var into = R.Select(z => z.ToHashSet()).ToArray(); var outof = sets(); var I = sets(); var O = sets();
        if (any) {
            m.hit("lifetimes that cross a border of blocks"); for (bool more = true; more;) { more = false; for (long k = B - 2; k > 0; k--) { var o = ways(k, false).SelectMany(z => into[z]).ToHashSet(); if (o.SetEquals(outof[k])) continue; outof[k] = o; into[k] = [.. o.Except(W[k]).Concat(R[k])]; more = true; } }
            for (long k = 0; k < B; k++) O[k] = [.. U[k].Intersect(outof[k])];
            for (bool more = true; more;) { more = false; for (long k = 0; k < B; k++) { var o = ways(k, true).SelectMany(z => O[z]).Intersect(into[k]).ToHashSet(); if (o.SetEquals(I[k])) continue; I[k] = o; O[k] = [.. o.Except(W[k]).Concat(U[k]).Intersect(outof[k])]; more = true; } }
        }
        for (long k = 0; k < B; k++) { put(m, record(m, k), I[k]); put(m, record(m, k) + 4, O[k]); }
        IEnumerable<long> ways(long k, bool back) { long z = m.u32(m.T(0xf64c) + k * 4); for (long e = m.u32(z + (back ? 8 : 0xc)); e != 0; e = m.u32(e + (back ? 4 : 0))) yield return m.u32(m.u32(e + (back ? 8 : 0xc)) + 0xb8); }
        long across(Tu o, bool target) {
            if (o.kind != 1) return 0; var v = o.sym.@base; long own = m.u32(v.p + 0x38), l; if (o.phys.no) l = life(m, own) + 0x40;
            else { if (v.cls == 1 || !watched(o.phys)) return 0; if (target) { m.hit("a value written into a fixed register that is kept"); table(0xf6d0, o.phys.@base.id, 0x7fffffff); } l = piece(m, own) + 4; own += M; }
            if (m.u32(m.T(0xf650) + m.u32(l) * 4) == m.u32(m.T(0xf650) + m.u32(l + 4) * 4)) return 0; any = true; return own;
        }
    }
}

/// <summary>NColBlockInfo 10081e50 (16.4): the graph again, the blocks in depth-first order, a zone for each loop, empty blocks around the loops, and the tables by number of the block</summary>
public static class NColBlockInfo {
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in FlowGraph.loops(a, b)) yield return s; if (a.T(0xf690) != b.T(0xf690)) { yield return $"number of blocks: model {a.T(0xf690)}, real {b.T(0xf690)}"; yield break; }
        string zones(Mem m) => string.Join(" ", new Zone(m, m.T(0xf6ac)).row().Select(z => z.text())); if (zones(a) != zones(b)) yield return $"zones: model {zones(a)}, real {zones(b)}";
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) {
            foreach (long f in new[] { 0xa0L, 0xa8 }) { string A = bits(a, x.p + f), B = bits(b, y.p + f); if (A != B) yield return $"block +{f:x}: number {x.id}, model {A}, real {B}"; }
            if (a.u32(a.T(0xf64c) + x.id * 4) != x.p || b.u32(b.T(0xf64c) + y.id * 4) != y.p) yield return "block by number"; if (new Zone(a, a.u32(x.p + 0xb4)).text() is var s && new Zone(b, b.u32(y.p + 0xb4)).text() is var t && s != t) yield return $"zone of block {x.id}: model {s}, real {t}";
        }
    }
    static string bits(Mem m, long at) { long s = m.u32(at); if (s == 0) return "none"; long w = m.u32(s); return string.Join(",", Enumerable.Range(0, (int)m.T(0xf690)).Where(i => (m.u32(w + (i >> 5) * 4) >> (i & 31) & 1) != 0)); }
    /// <summary>a set of block numbers as the compiler keeps it: the size and a kind, then the bits</summary>
    static void dense(Mem m, long at, ulong[] bits, int n) { long s = m.alloc(8), w = m.alloc((n + 63) / 64 * 8); m.w32(s, w); m.w32(s + 4, (long)n << 8 | 2); for (int k = 0; k < bits.Length; k++) if (bits[k] != 0) { m.w32(w + k * 8, (long)(bits[k] & 0xffffffff)); m.w32(w + k * 8 + 4, (long)(bits[k] >> 32)); } m.w32(at, s); }
    public static void run(Mem m) {
        if (m.T(0xdcf4) == 0) { m.hit("allocator without the optimizer"); FlowGraph.minimal(m); FlowGraph.number(m); }          // functions made for destructors (EhMdGenFunclet)
        else { FlowGraph.build(m); FlowGraph.reorder(m, true); FlowGraph.single(m); zones(m); if (pads(m, new Zone(m, m.T(0xf6ac)))) { FlowGraph.number(m); FlowGraph.dominators(m); } reachable(m); after(m); }
        var B = m.blocks().ToList(); m.w32(m.tls + 0xf690, B.Count); foreach (var (t, n) in new[] { (0xf648L, 0x34L), (0xf64c, 4), (0xf68c, 0x10), (0xf69c, 4), (0xf680, 0x18), (0xf684, 4) }) m.w32(m.tls + t, m.alloc(B.Count * n)); for (int i = 0; i < B.Count; i++) m.w32(m.T(0xf64c) + i * 4, B[i].p);
    }
    /// <summary>a stretch of blocks with one weight, here always a loop: +0 the one around it, +4 the first inside, +8 the next beside it, +0xc and +0x10 first and last block, +0x14 the blocks it is left from, +0x18 weight, +0x20 no empty blocks around it</summary>
    public sealed class Zone(Mem m, long p) {
        public readonly Mem m = m; public readonly long p = p; public bool no => p == 0; Zone zone(long f) => new(m, m.u32(p + f)); Bl bl(long f) => new(m, m.u32(p + f));
        public Zone outer => zone(0); public Zone inner => zone(4); public Zone next => zone(8); public Bl first { get => bl(0xc); set => m.w32(p + 0xc, value.p); } public Bl last => bl(0x10); public Lp loop => last.loop; public bool bad { get => m.u32(p + 0x20) != 0; set => m.w32(p + 0x20, value ? 1 : 0); }
        public IEnumerable<Zone> row() { for (var z = this; !z.no; z = z.next) yield return z; } public IEnumerable<Bl> exits() { for (long c = m.u32(p + 0x14); c != 0; c = m.u32(c + 4)) yield return new(m, m.u32(c)); }
        /// <summary>NColHotZoneIsParent 10082270: is it `z` or one of the zones around `z`?</summary>
        public bool holds(Bl b) { for (long z = m.u32(b.p + 0xb4); z != 0; z = m.u32(z)) if (z == p) return true; return false; }
        public string text() => no ? "-" : $"[{first.id}..{last.id} w{m.u32(p + 0x18)} {(bad ? "bad " : "")}out {string.Join(",", exits().Select(b => b.id))}{string.Concat(inner.row().Select(z => " " + z.text()))}]";
    }
    /// <summary>NColBuildHotZones 10082040, NColEnterHotZone 101a4120, NColLeaveLoopZone 101a0470, NColFindHotZoneEntryExits 10082180 (16.5, 16.6), without a profile</summary>
    static void zones(Mem m) {
        var z = new Zone(m, 0); var B = m.blocks().ToList(); Zone leave(Zone z, Bl first) { z.first = first; return z.outer; }
        for (int i = B.Count - 1; i >= 0; i--) {
            if (i + 1 < B.Count && B[i + 1] is var h && !h.loop.no && h.loop.head == h && !z.no && h.id <= z.loop.head.id) { while (!z.no && z.loop != h.loop) { m.hit("a zone that reaches behind the one around it"); z = leave(z, h); } while (!z.no && z.loop == h.loop) z = leave(z, h); }
            if (!B[i].loop.no && B[i].loop.tail == B[i]) { long n = m.alloc(0x28), at = z.no ? m.tls + 0xf6ac : z.p + 4; m.w32(n, z.p); m.w32(n + 0x10, B[i].p); m.w32(n + 0x18, Math.Min(5, m.u16(B[i].p + 0xbe))); m.w32(n + 8, m.u32(at)); m.w32(at, n); z = new Zone(m, n); }
            m.w32(B[i].p + 0xb4, z.p);
        }
        while (!z.no) z = leave(z, B[0]);
        foreach (var o in new Zone(m, m.T(0xf6ac)).row()) for (var b = o.first; !b.no; b = b.next) {
                foreach (var a in b.to()) for (var s = new Zone(m, m.u32(b.p + 0xb4)); !s.no && !s.holds(a.to); s = s.outer) if (!s.exits().Contains(b)) { long c = m.alloc(0xc); m.w32(c, b.p); m.w32(c + 4, m.u32(s.p + 0x14)); m.w32(s.p + 0x14, c); if (!b.under(s.first)) { m.hit("a zone with a second way in"); s.bad = true; } }
                if (m.u16(b.p + 0xc0) != 0) for (var s = new Zone(m, m.u32(b.p + 0xb4)); !s.no; s = s.outer) { m.hit("a zone in a guarded region"); s.bad = true; } if (b == o.last) break;
            }
    }
    /// <summary>NColZoneIsProblematic 10082120: no way out, or one that does not lead to the block behind the zone</summary>
    public static bool alone(Zone z) => z.bad || !z.exits().Any() || z.exits().Any(b => b.to().Any(a => a.to != z.last.next && !z.holds(a.to)));
    /// <summary>NColForceSinkAndLandingPads 10082290, NColForceSinkPadsAux 101a2a10, NColForceLandingPadsAux 101a4190 (16.7)</summary>
    static bool pads(Mem m, Zone list) {
        bool made = false; foreach (var z in list.row()) {
            made |= pads(m, z.inner);
            if (!alone(z) && z.last.next is var to && to.from().Any(a => !z.holds(a.from))) { m.hit("an empty block behind a loop"); var (n, l) = empty(z.last, to, z.last); foreach (var b in z.exits()) turn(b.to().First(a => a.to == to), n, l, to); m.way(n, to); made = true; }
            if (!alone(z) && z.first is var h && h.prev is var pv && pv.to().Any(a => !z.holds(a.to))) { m.hit("an empty block in front of a loop"); var (n, l) = empty(pv, h, h); foreach (var a in h.from().ToList()) if (!z.holds(a.from)) turn(a, n, l, h); m.way(n, h); made = true; }
        }
        return made;
        (Bl, Tu) empty(Bl before, Bl behind, Bl like) {
            var n = FlowGraph.split(before, behind.first); n.loop = like.loop.no ? like.loop : like.loop.parent; m.w16(n.p + 0xbe, unchecked((short)m.u16(like.p + 0xbe)) < 1 ? 0 : m.u16(like.p + 0xbe) - 1); long z = m.u32(like.p + 0xb4); m.w32(n.p + 0xb4, z == 0 ? 0 : m.u32(z)); return (n, m.label(n.first, n));
        }
        // FgChangeSink 100b7280: the way leads to the new block, and so does the jump at the end of the block it starts from
        void turn(Arc a, Bl n, Tu label, Bl was) {
            var from = a.from; long kind = m.u32(a.p + 0x10); a.remove(); m.w32(m.way(from, n).p + 0x10, kind); var l = was.first.next; if (l.kind != 0x1a) return; var j = from.end.prev;
            if (j.kind == 0x11) { if (m.u32(j.src.p + 0x24) == m.u32(l.p + 0x2c)) j.lead(label); } else if (j.kind == 0x13) j.leadCases(l, label);
        }
    }
    /// <summary>LgFindReachableGraph 100834d0 (16.8): from which blocks each block can be reached</summary>
    static void reachable(Mem m) {
        var B = m.blocks().ToList(); int n = B.Count, z = (n + 63) / 64; var F = B.Select(b => b.from().Select(a => (int)a.from.id).ToArray()).ToArray(); var S = new ulong[n][]; for (int i = 0; i < n; i++) (S[i] = new ulong[z])[i >> 6] = 1UL << (i & 63);
        for (bool more = true; more;) { more = false; for (int i = 0; i < n; i++) { var s = S[i]; foreach (int f in F[i]) { var o = S[f]; for (int k = 0; k < z; k++) if ((o[k] & ~s[k]) != 0) { s[k] |= o[k]; more = true; } } } }
        for (int i = 0; i < n; i++) dense(m, B[i].p + 0xa8, S[i], n);
    }
    /// <summary>FgFindPostDominators 1006ebd0 (16.8): the blocks every way from here to the last block of the list passes; ways that never get there do not count</summary>
    static void after(Mem m) {
        var B = m.blocks().ToList(); int n = B.Count, z = (n + 63) / 64; long w = m.u32(m.u32(B[n - 1].p + 0xa8)); bool gets(int i) => (m.u32(w + (i >> 5) * 4) >> (i & 31) & 1) != 0; var F = B.Select(b => b.to().Select(a => (int)a.to.id).ToArray()).ToArray();
        ulong[] all() { var a = new ulong[z]; Array.Fill(a, ulong.MaxValue); if ((n & 63) != 0) a[z - 1] = (1UL << (n & 63)) - 1; return a; } var S = new ulong[n][]; for (int i = 0; i < n; i++) if (i < n - 1 && gets(i)) S[i] = all(); else (S[i] = new ulong[z])[i >> 6] = 1UL << (i & 63);
        for (bool more = true; more;) { more = false; for (int i = n - 2; i >= 0; i--) { var s = all(); foreach (int f in F[i]) for (int k = 0; k < z; k++) s[k] &= S[f][k]; s[i >> 6] |= 1UL << (i & 63); if (!s.AsSpan().SequenceEqual(S[i])) { S[i] = s; more = true; } } }
        for (int i = 0; i < n; i++) { S[i][i >> 6] &= ~(1UL << (i & 63)); dense(m, B[i].p + 0xa0, S[i], n); }
    }
}

/// <summary>NColMdPerFuncInit 100925b0 (16.10): which registers this function may use, and whether rbp becomes a second register for the frame</summary>
public static class NColMdPerFuncInit {
    static readonly (long at, long own)[] SETS = [(0x11970, 0x103fa678), (0x11974, 0x103fa67c), (0x11978, 0x103fa680), (0x1197c, 0x103fa684)], SHARED = [(0x11980, 0x103fa688), (0x11984, 0x103fa68c), (0x11988, 0x103fa690), (0x1198c, 0x103fa694), (0x11990, 0x103fa698), (0x11994, 0x103fa69c),
        (0x11998, 0x103fa6a0), (0x1199c, 0x103fa6a4), (0x119a0, 0x103fa6a8), (0x119a4, 0x103fa6ac), (0x119a8, 0x103fa6b0), (0x119b0, 0x103fa6b4), (0x119ac, 0x103fa6b8), (0x119b4, 0x103fa6bc), (0x119b8, 0x103fa6c0), (0x119bc, 0x103fa6c4), (0x119c0, 0x103fa6c8), (0x119c8, 0x103fa6cc), (0x119cc, 0x103fa6d0), (0x119d0, 0x103fa6d4)];
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s; foreach (var (at, _) in SETS.Concat(SHARED)) if (NColDoLiveness.sets(a, a.tls + at) is var x && NColDoLiveness.sets(b, b.tls + at) is var y && x != y) yield return $"registers {at:x}: model {x}, real {y}";
        foreach (long f in new[] { 0x4cL, 0x58, 0x5c, 0x74, 0x78, 0x7c, 0x80, 0x84, 0xe8 }) if (a.u32(a.func + f) != b.u32(b.func + f)) yield return $"function +{f:x}: model {a.u32(a.func + f):x}, real {b.u32(b.func + f):x}"; for (long i = 1; i < 0x161; i++) if (register(a, i).b9 != register(b, i).b9) yield return $"register {i:x} +9: model {register(a, i).b9:x}, real {register(b, i).b9:x}";
        if (a.T(0x116c8) != b.T(0x116c8)) yield return "T+116c8";
    }
    public static Sy register(Mem m, long n) => m.sy(m.T(0x113f4) + n * 100);
    public static void run(Mem m) {
        foreach (var (at, own) in SETS) { long s = m.emptySet(0); m.fill(s, [.. m.members(m.glob(own))]); m.w32(m.tls + at, s); } foreach (var (at, own) in SHARED) m.w32(m.tls + at, m.glob(own)); m.w32(m.tls + 0x119c4, m.alloc(0x40));
        long f = m.func, fe = m.u32(f), e4 = m.u32(f + 0xe4), e8 = m.u32(f + 0xe8), rsp = register(m, 5).p;
        dop2_CodegenUpdate.align(m); MdmInsertEntryExit.bases(m); e8 = m.u32(f + 0xe8); m.w32(m.tls + 0x116c8, m.u8(f + 0x5c) & 1); bool named = (m.u32(fe + 0x20) & 0x400) != 0, alloca = (e4 >> 12 & 1) != 0 || (e8 & 0x100) != 0; if (alloca) m.hit("the frame hangs on rbp (alloca)");
        allow(m, 6, true); if ((e4 & 0x4801000) != 0 || (e8 & 0x100) != 0) allow(m, 6, false); if (m.T(0x1073c) == 1) throw new NotImplementedException("an instrumented function"); foreach (long r in new[] { 0xcL, 0xb, 0xd }) allow(m, r, true);
        bool all = (e8 & 0x1000) == 0; if (!all) m.hit("r12 to r15 are not used"); foreach (var ((at, _), more) in SETS.Zip(new[] { 0x119b4L, 0x119b8, 0x119bc, 0x119c0 })) { var s = m.members(m.T(at)).ToHashSet(); if (all) s.UnionWith(m.members(m.T(more))); else s.ExceptWith(m.members(m.T(more))); m.fill(m.T(at), [.. s.Order()]); }
        foreach (long at in new[] { 0x7cL, 0x74, 0x78 }) if (m.u32(f + at) != rsp) allow(m, m.sy(m.u32(f + at)).id, false); if ((e8 & 0x4000000) != 0) allow(m, 6, false); var bp = register(m, 6);
        if (m.u32(f + 0x84) != m.u32(f + 0x80) && (e4 & 0x80000) == 0) { m.hit("an aligned frame: the region of every block"); RgnPropagateRegionsThruFlowGraph.run(m); }
        if (m.T(0xdcf4) == 0 || (e8 & 0x4000080) != 0 || (e4 & 0x80000) != 0 || named || new[] { 0x74L, 0x78, 0x7c }.Any(at => m.u32(f + at) != rsp) || m.T(0x1196c) < (m.T(0xdd08) != 0 ? 144 : 72) || !m.has(m.T(0x11970), 6) || (bp.b9 & 0x10) != 0) return;
        m.hit("rbp becomes the frame register"); m.w32(f + 0x58, 6); bp.b9 |= 0x10; allow(m, 6, false); var at0 = m.blocks().First().first; while (at0.kind != 0x16) at0 = at0.next; var x = m.make(0x14, 0x577, 0x8000); x.bd |= 1; x.line = at0.line; var o = m.reg(bp.type, bp); m.w32(o.p + 0x28, bp.p); x.append(o); x.after(at0);
    }
    /// <summary>NColMdSetAvailReg 100928c0, NColMdClrAvailReg 10197f00: a register with all its parts</summary>
    static void allow(Mem m, long n, bool yes) { for (var r = register(m, n); !r.no; r = r.part) { long s = m.T(r.size switch { 8 => 0x1197c, 0x10 => 0x11978, 0x20 => 0x11974, _ => 0x11970 }); if (yes) m.put(s, r.id); else m.take(s, r.id); } }
}

/// <summary>NColBuildInfo 100d7220 (16.13): of each lifetime its ranges, definitions and uses, of each block its pressure, of each fixed register the stretches in which it is free. The walk goes from the last instruction to the first</summary>
public static class NColBuildInfo {
    const long REGS = 0x16c, NODE = 0x10;
    public static IEnumerable<string> check(Mem a, Mem b) {
        long N = a.arg[1], M = a.arg[2]; foreach (string s in Grg.operands(a, b)) yield return s; foreach (string s in NColDoLiveness.tables(a, b, M, N, [0, 4, 8, 0xc])) yield return s;
        for (long i = 1; i <= M; i++) if (life(a, i) is var x && life(b, i) is var y && x != y) yield return $"lifetime {i}: model {x}, real {y}";
        for (long i = 0; i < a.T(0xf690); i++) if (a.u32(a.T(0xf69c) + i * 4) is var x && b.u32(b.T(0xf69c) + i * 4) is var y && x != y) yield return $"pressure of block {i}: model {x}, real {y}"; if (a.T(0xf698) != b.T(0xf698)) yield return $"highest pressure: model {a.T(0xf698)}, real {b.T(0xf698)}";
        foreach (string s in stretches(a, b)) yield return s;
    }
    /// <summary>where the fixed registers are free</summary>
    public static IEnumerable<string> stretches(Mem a, Mem b) {
        for (long r = 1; r < REGS; r++) { if (free(a, r) is var x && free(b, r) is var y && x != y) yield return $"register {r:x} is free: model {x}, real {y}"; for (long i = 0; i < a.T(0xf690); i++) if (entry(a, i, r) is var u && entry(b, i, r) is var v && u != v) yield return $"entry of block {i}, register {r:x}: model {u}, real {v}"; if (r < 0x161 && NColMdPerFuncInit.register(a, r).b9 != NColMdPerFuncInit.register(b, r).b9) yield return $"register {r:x} is used"; }
    }
    public static IEnumerable<long> chain(Mem m, long at) { for (long c = m.u32(at); c != 0; c = m.u32(c)) yield return c; }
    static string life(Mem m, long i) { long l = NColDoLiveness.life(m, i); string row(long f) => string.Join(" ", chain(m, l + f).Select(c => m.u32(c + 4))); return $"[{string.Join(" ", chain(m, l + 0x10).Select(c => $"{m.u32(c + 8)}-{m.u32(c + 0xc)}"))}] d {row(0x14)} u {row(0x18)} all {row(0x1c)} with {(m.u32(l + 0x38) is var p && p != 0 ? m.u32(p + 0x20) : 0):x} at {m.u32(l + 0x54)}, {m.u32(l + 0x50)}"; }
    static string free(Mem m, long r) => string.Join(" ", chain(m, m.T(0xf658) + r * 4).Select(c => $"{m.u32(c + 8)}-{m.u32(c + 0xc)}")); static string entry(Mem m, long b, long r) => m.u32(m.T(0xf65c) + (b * REGS + r) * 4) is var c && c != 0 ? $"{m.u32(c + 8)}-{m.u32(c + 0xc)}" : "-";
    /// <summary>InitNColPhsyregOverlapsBvs 10188390: the registers that share bytes with `r`, itself included</summary>
    public static HashSet<long> overlaps(Mem m, long r) { var a = NColMdPerFuncInit.register(m, r); var o = new HashSet<long>(); for (var b = a.@base; !b.no; b = b.part) if (a == b || a.off < b.off + b.size && b.off < a.off + a.size) o.Add(b.id); return o; }
    /// <summary>NColMdIsCopyInstr 10069170 (16.14)</summary>
    public static bool copy(Tu x) => x.op is 0x13b or 0x13c or 0x13d or 0x142 or 0x143 or 0x326 or 0x327 or 0x32a or 0x32b || x.op is 0x154 or 0x159 or 0x33e or 0x342 && x.cls == 5;
    static Tu find(IEnumerable<Tu> L, Sy v) => L.FirstOrDefault(o => o.kind is 1 or 2 && (o.sym == v || o.sym.@base == v.@base && Grg.over(o.sym, v)), v.m.tu(0));
    static Sy pure(Tu o) => o.no || o.kind != 1 || o.phys.no || o.phys.cls != 1 ? o.m.sy(0) : o.phys;
    public static void run(Mem m) {
        long N = m.arg[1], M = m.arg[2]; long[] head = new long[REGS]; var shared = new Dictionary<long, HashSet<long>>(); HashSet<long> over(long r) => shared.TryGetValue(r, out var s) ? s : shared[r] = overlaps(m, r); void note(long at, long n) { long c = m.alloc(8); m.w32(c, m.u32(at)); m.w32(c + 4, n); m.w32(at, c); }
        long table = m.alloc(REGS * 4); m.w32(m.tls + 0xf658, table); long node(long r, long from, long to) { long c = m.alloc(NODE), was = m.u32(table + r * 4); m.w32(c, was); m.w32(c + 8, from); m.w32(c + 0xc, to); if (was != 0) m.w32(was + 4, c); m.w32(table + r * 4, c); return c; }
        for (long r = 1; r < REGS; r++) { node(r, N, N); node(r, 0, N); }                                                                        // NColInitializeAvailability 10108c80
        void ends(IEnumerable<long> what, long t) { foreach (long r in what) { long c = m.u32(table + r * 4); if (m.u32(c + 8) == 0) m.w32(c + 8, t); } }
        void range(long l, long t) { long c = m.alloc(NODE), was = m.u32(l + 0x10); m.w32(c, was); m.w32(c + 8, t); m.w32(c + 0xc, t); if (was != 0) m.w32(was + 4, c); m.w32(l + 0x10, c); }
        void put(long at, IEnumerable<long> what) { long s = m.emptySet(8); m.fill(s, [.. what.Order()]); m.w32(at, s); }
        void used(long r) { if ((m.glob(0x10001a40 + NColMdPerFuncInit.register(m, r).@base.id * 4) & 2) != 0) return; foreach (var v in new[] { NColMdPerFuncInit.register(m, r).@base, NColMdPerFuncInit.register(m, r) }) v.b9 |= 0x10; }
        HashSet<long> L = [], R = [], S = [], into = []; long b = m.T(0xf690) - 1, count = 0, t = N; m.w32(m.tls + 0xf698, 0); long reg(long k) => m.sy(m.u32(NColDoLiveness.piece(m, k - M))).id;
        // NColStartAvailability 10108870: what nothing that lives and nothing the instruction reads shares bytes with is free up to here
        void starts(Tu x, long t) { foreach (long r in R) S.ExceptWith(over(r)); if (!x.no) foreach (var o in x.srcs()) if (o.kind == 1 && !o.phys.no) S.ExceptWith(over(o.phys.id)); foreach (long r in S.Order()) node(r, 0, t); S.Clear(); }
        for (var x = m.blocks().Last().end; !x.no; x = x.prev, t--) {
            if (!x.instr) {
                if (x.kind != 0x19 || m.u32(x.p + 0x28) is not (var own and not 0) || b == 0) continue; m.w32(m.T(0xf69c) + b * 4, count); if (m.T(0xf698) < count) m.w32(m.tls + 0xf698, count);
                b--; long rec = NColDoLiveness.record(m, b); bool flows = new Bl(m, m.u32(m.T(0xf64c) + b * 4)).to().Any(a => a.to.p == own); into = [.. m.members(m.u32(rec))]; var O = m.members(m.u32(rec + 4)).ToHashSet();
                foreach (long k in O.Except(L).Where(k => k > M).Order()) { m.hit("a fixed register lives out of the block in front"); ends(over(reg(k)), t); R.Add(reg(k)); } foreach (long k in L.Except(O).Where(k => k > M)) { m.hit("a fixed register does not live out of the block in front"); S.UnionWith(over(reg(k))); R.Remove(reg(k)); }
                foreach (long k in L) if (k <= M && !(flows && O.Contains(k))) m.w32(m.u32(NColDoLiveness.life(m, k) + 0x10) + 8, t); foreach (long k in O.Order()) if (k <= M && !(flows && L.Contains(k))) range(NColDoLiveness.life(m, k), t - 1);
                if (S.Count != 0) starts(m.tu(0), t - 1); L = O.ToHashSet(); count = L.Count; m.fill(m.u32(rec), [.. into.Where(k => k <= M).Order()]); put(rec + 8, into.Where(k => k > M).Select(reg)); m.fill(m.u32(rec + 4), [.. O.Where(k => k <= M).Order()]); put(rec + 0xc, O.Where(k => k > M).Select(reg)); continue;
            }
            foreach (var o in x.dsts()) {
                if (o.kind == 0xa) { foreach (long r in m.members(m.u32(o.p + 0x24))) { used(r); if (r < 0x161 && r is < 0x53 or > 0x57) S.UnionWith(over(r)); } continue; } if (o.kind != 1) continue; var v = o.sym; long k = m.u32(v.@base.p + 0x38);
                bool whole(long i) => find(x.srcs(), v).no && (v.@base == v || !into.Contains(i) && !written(x, v.@base));
                if (o.phys.no) {
                    long l = NColDoLiveness.life(m, k); if (m.u32(l + 0x50) is var f && f != 0) { m.hit("marks of a last use"); x.src.fl = x.src.fl & ~0x1c00L | f << 10 & 0x1c00; } if (L.Add(k)) range(l, t);
                    if (whole(k)) { L.Remove(k); if (copy(x) && pure(x.src) is { no: false } p) { m.w32(l + 0x38, p.@base.p); m.w32(l + 0x54, t); } }
                    m.w32(m.u32(l + 0x10) + 8, t); if (m.u32(l + 0x44) == 0) m.w32(l + 0x44, t); m.w32(l + 0x40, t); note(l + 0x14, t); note(l + 0x1c, t);
                } else if (NColDoLiveness.watched(o.phys)) { used(o.phys.id); if (v.cls == 1) S.UnionWith(over(o.phys.id)); else if (whole(M + k)) { long r = reg(M + k); L.Remove(M + k); R.Remove(r); S.UnionWith(over(r)); } }
            }
            if (S.Count != 0) { ends(S, t + 1); starts(x, t); }
            foreach (var o in x.srcs()) {
                if (o.kind != 1) continue; var v = o.sym.@base; long k = m.u32(v.p + 0x38);
                if (o.phys.no) {
                    long l = NColDoLiveness.life(m, k); m.w32(l + 0x50, o.fl >> 10 & 7); o.fl &= 0xffffe3ff; m.w32(o.p + 0x18, 0);
                    if (L.Add(k)) { count++; range(l, t); if (copy(x) && pure(x.dst) is { no: false } p) { m.w32(l + 0x38, p.@base.p); m.w32(l + 0x54, t); } } else m.w32(m.u32(l + 0x10) + 8, t);
                    if (m.u32(l + 0x44) == 0) m.w32(l + 0x44, t); m.w32(l + 0x40, t); note(l + 0x18, t); note(l + 0x1c, t);
                } else if (v.cls != 1 && NColDoLiveness.watched(o.phys) && L.Add(M + k)) { count++; long r = reg(M + k); ends(over(r), t); R.Add(r); }
            }
        }
        // NColCreateAvailabilityBlockMaps 10108100: for each block the stretch in front of the first one that starts in it or behind it
        long B = m.T(0xf690), map = m.alloc(B * REGS * 4); m.w32(m.tls + 0xf65c, map); long block(long c) => m.u32(m.T(0xf650) + m.u32(c + 8) * 4);
        for (long r = 1; r < REGS; r++) { long c = node(r, 0, 0); m.w32(map + r * 4, c); for (long n = m.u32(c); n != 0; c = n, n = m.u32(n)) for (long i = block(c) + 1; i <= block(n); i++) m.w32(map + (i * REGS + r) * 4, c); }
    }
    /// <summary>NColSymHasPrecedingDefInSameBlock 101a5640</summary>
    static bool written(Tu x, Sy v) { for (x = x.prev; x.kind != 0x19; x = x.prev) if (x.instr && !find(x.dsts(), v).no) return true; return false; }
}
