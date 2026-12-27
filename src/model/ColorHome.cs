using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>NColCheckCanUseLoadedMemOpr 10066cc0 (ch16 16.32): does the value of a lifetime stand in a named place anyway, because it is loaded from there or stored there right after it is made? That place becomes its home, and the loads from it leave the list</summary>
public static class NColCheckCanUseLoadedMemOpr {
    public static IEnumerable<string> check(Mem a, Mem b) => Life.compare(a, b);
    static bool place(Tu o) => o.kind is 2 or 6;
    public static void run(Mem m) => go(new Life(m, m.arg[0]));
    public static void go(Life L) {
        var m = L.m; if (L.uses.Count == 0 || Parameter.home(L)) return; var v = L.sym; var D = L.defs; var d = Life.at(m, D[0]); var to = d.dst; if (to.no || to.kind != 1 || to.sym != v) return;
        bool loads(Tu x) => Grg.copy(x) && x.dst.kind == 1 && place(x.src) && x.dst.next.no; Tu store(Tu x) { do x = x.next; while (x.op == 0x577); return x; } bool stores(Tu x) => Grg.copy(x) && x.src.kind == 1 && x.src.sym == v && place(x.dst);
        Tu M; if (loads(d)) M = d.src; else { var x = store(d); if (!stores(x)) return; M = x.dst; }
        if (M.kind != 2 || M.size != to.size || Grg.vector(M.sym.type) != Grg.vector(v.type) || M == d.src && Fold.once(M)) return; var h = M.sym.@base; if (m.u32(h.p + 0x38) != 0) return;
        if (m.u32(h.p + 0x40) != 1 || h.cls is not (>= 3 and <= 6) || (h.b9 & 2) != 0) foreach (long t in D) {          // somebody else may read or write the place: every definition has to come from it or go to it
                var x = Life.at(m, t); if (loads(x) && x.src.cmp(M) == 0) continue; var y = store(x); if (!stores(y) || y.dst.cmp(M) != 0) return;
            }
        if (Fold.changed(M, L, v)) return; var H = m.copy(M); m.w32(L.p + 0x30, H.p); m.w32(h.p + 0x40, 2); m.hit("a value has a home in memory");
        foreach (long t in D) {
            var x = Life.at(m, t); if (!loads(x) || x.src.cmp(H) != 0) continue; L.forget(0x14, t); L.forget(0x1c, t); if (L.first == t) L.first = L.seen[0]; if (L.last == t) L.last = L.seen[^1]; Life.drop(m, t, false);
            long c = m.alloc(0x20), b = Life.block(m, t); m.w32(c + 0x14, t); m.w32(c + 0xc, b); m.w32(c + 0x10, b); m.w32(c, m.u32(L.p + 0x34)); m.w32(L.p + 0x34, c); L.fl |= 8; m.hit("a load from home leaves the list");
        }
    }
}

public static class Parameter {
    /// <summary>NColAttemptToReuseParamHome 10065930 (16.33): the register variable of a parameter (`x$1` for x) gets the parameter's own place in the caller's frame as its home, once per parameter; not in a function with a security cookie</summary>
    public static bool home(Life L) {
        var m = L.m; if ((m.u8(m.T(0x850) + 0x396) & 1) != 0 && (m.u32(m.func + 0x68) != 0 || (m.u32(m.func + 0xe4) & 1) != 0)) return false; var D = L.defs; if (D.Count == 0 || D[0] > m.T(0xf6a4)) return false;
        var v = L.sym; long fe = m.u32(v.p + 4); if (v.cls != 4 || fe == 0) return false; var d = Life.at(m, D[0]); if (d.dst.kind != 1 || d.dst.sym != v || d.src.kind != 1 || d.src.phys.no || d.src.phys.cls != 1) return false;
        string? name = text(m, fe); if (name is not null) { int i = name.Length - 1; while (i > 0 && name[i] != '$' && char.IsAsciiDigit(name[i])) i--; if (i <= 0 || name[i] != '$') return false; name = name[..i]; }
        for (var p = m.tu(m.u32(m.T(0xf6a8) + 0x2c)); !p.no; p = p.next) if (p.kind is 1 or 2 && text(m, m.u32(p.sym.@base.p + 4)) == name) {
                var s = p.sym; if ((s.b9 & 2) != 0 || m.u32(s.p + 0x40) != 0) return false; m.w32(s.p + 0x40, 2); var h = m.make(2, 0x4fc, p.type); h.sym = s; m.w32(L.p + 0x30, h.p); L.fl |= 0x80; m.hit("a parameter goes back to its own place"); return true;
            }
        return false;
    }
    static string? text(Mem m, long fe) => fe == 0 || m.u32(fe + 4) == 0 ? null : m.text(m.u32(fe + 4));
}
public static class NColAttemptToReuseParamHome { public static long run(Mem m) => Parameter.home(new(m, m.arg[0])) ? 1 : 0; }

/// <summary>A region: the part of a lifetime that gets one place (ch16 part 4). Its record: +0x10 ranges, +0x14 definitions, +0x18 uses, +0x1c register, +0x20 loads, +0x38 marks</summary>
public sealed class Region(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p;
    long g(long f) => m.u32(p + f); void s(long f, long v) => m.w32(p + f, v); List<long> numbers(long f) => [.. NColBuildInfo.chain(m, p + f).Select(c => m.u32(c + 4))]; public static Region fresh(Mem m) => new(m, m.alloc(0x40));
    public List<long> defs { get => numbers(0x14); set => Life.write(m, p + 0x14, value); } public List<long> uses { get => numbers(0x18); set => Life.write(m, p + 0x18, value); } public List<long[]> life { get => Life.ranges(m, p + 0x10); set => Life.write(m, p + 0x10, value); }
    public Sy register { get => m.sy(g(0x1c)); set => s(0x1c, value.p); } public long next { get => g(0); set => s(0, value); } public long first { get => g(0x24); set => s(0x24, value); } public long last { get => g(0x28); set => s(0x28, value); } public long fl { get => g(0x38); set => s(0x38, value); }
    /// <summary>where its register is taken from and to, and what it brings</summary>
    public long from { get => g(0x2c); set => s(0x2c, value); } public long to { get => g(0x30); set => s(0x30, value); } public long gain { get => g(0x34); set => s(0x34, value); }
    public bool on(long t) => life.Any(w => w[0] <= t && t <= w[1]); public List<Fetch> loads => [.. NColBuildInfo.chain(m, p + 0x20).Select(c => new Fetch(m, c))]; public void bounds() { var S = defs.Concat(uses).ToList(); first = S.Count == 0 ? 0 : S.Min(); last = S.Count == 0 ? 0 : S.Max(); }
    public string text() => $"({string.Join(" ", life.Select(w => $"{w[0]}-{w[1]}"))}; d {string.Join(" ", defs)}; u {string.Join(" ", uses)}; r{(register.no ? 0 : register.id):x} f{fl:x} b{gain:x} {first}-{last} at {from}-{to}; loads {string.Join(" ", loads.Select(f => f.text()))})";
    /// <summary>NColCanReplaceWithMem 100cab20 (16.46): can every instruction of the region work on a place in memory instead? `kept` = uses that may not, home = the place, when it is known</summary>
    public bool memory(Sy v, long kept, Tu home) { long a = home.no ? v.align : home.kind == 2 ? home.sym.align : m.u8(home.p + 0x3c); return defs.All(t => Fold.memory(Life.at(m, t), v, a)) && uses.All(t => !(kept != 0 && m.has(kept, t)) && Fold.memory(Life.at(m, t), v, a)); }
    /// <summary>NColSourceOfLoadCanBeFolded 100cad40 (16.36): can the region live in the home of its lifetime? Loads from there are nothing to do; a store to there must follow directly on the instruction that makes the value</summary>
    public bool home(Life L) {
        long at = m.u32(L.p + 0x30); if (m.u32(L.p + 0x24) != 0 || at == 0) return false; var H = m.tu(at); var v = L.sym; long a = H.kind == 2 ? H.sym.align : H.op == 0x504 || H.@base.no || H.@base.kind == 7 ? 1 : m.u8(H.p + 0x3c); bool here(Tu o) => o.kind is 2 or 6 && o.cmp(H) == 0;
        foreach (long t in defs) { var x = Life.at(m, t); if (Grg.copy(x) && x.dst.kind == 1 && here(x.src) && x.dst.next.no) continue; if (!Fold.memory(x, v, a)) return false; }
        foreach (long t in uses) {
            var x = Life.at(m, t); if (!(Grg.copy(x) && x.src.kind == 1 && here(x.dst))) { if (!Fold.memory(x, v, a)) return false; continue; }
            var y = x.prev; while (y.op == 0x577) y = y.prev; if (!y.instr || y.dst.no || y.dst.kind != 1 || y.dst.sym.@base != v) return false;
        }
        return true;
    }
}
public static class NColCanReplaceWithMem { public static long run(Mem m) => new Region(m, m.arg[0]).memory(m.sy(m.arg[1]), m.arg[2], m.tu(m.arg[3])) ? 1 : 0; }
public static class NColSourceOfLoadCanBeFolded { public static long run(Mem m) => new Region(m, m.arg[0]).home(new(m, m.arg[1])) ? 1 : 0; }
