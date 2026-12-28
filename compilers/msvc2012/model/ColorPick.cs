using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>The choice of the register for one region (ch16b 16.100 to 16.107): which registers it may use, which it would like, in which order they are tried and when one is taken</summary>
public static class Pick {
    static long f(Sy v, long at) => v.m.u32(v.p + at); static void set(Sy v, long at, long to) => v.m.w32(v.p + at, to);
    static IEnumerable<Region> parts(Life L) => NColBuildInfo.chain(L.m, L.p + 8).Select(c => new Region(L.m, c));
    /// <summary>NColMdGetInitialRegisters 100693b0 (16.104): where the set of all registers for a type stands</summary>
    static long master(long type) => (type >> 12 & 0x1f, type & 0xfff) switch {
        (0xc or 0xd or 0xe, 0x20) => 0x11984, (0xc, 4) => 0x11990, (0xc, 8) => 0x1198c, (0xc, 0x10) => 0x11988, (0xd, 8) => 0x119a4, (0xd, 0x10) => 0x119a0, (0xe, 4) => 0x1199c, (0xe, 8) => 0x11998, (0xe, 0x10) => 0x11994, (0xf, _) => 0x11980,
        (5, 4) => 0x119ac, (5, 8) => 0x119b0, (1 or 2 or 3 or 6, 1) => 0x1197c, (1 or 2 or 3 or 6, 2) => 0x11978, (1 or 2 or 3 or 6, 4) => 0x11974, (1 or 2 or 3 or 6, 8) => 0x11970, _ => throw new NotImplementedException($"no registers for the type {type:x}") };
    /// <summary>NColMdTrimUseableRegisters 10069320 (16.103): r13 holds the frame of a function with handlers</summary>
    static void trim(long S, Tu x) {
        var m = x.m; if (m.u32(m.func + 0x84) == m.u32(m.func + 0x80)) return; long R = x.fl; while (R != 0 && m.u32(R + 4) is not (2 or 5 or 6 or 7 or 8)) R = m.u32(R + 0x10);
        if ((m.u32(m.func + 0xe4) & 0x80000) == 0 && (R == 0 || m.u32(R + 4) == 2)) return; m.hit("r13 is not free in a handler"); foreach (long r in new long[] { 0xe, 0x1e, 0x2e, 0x3e }) m.take(S, r);
    }
    /// <summary>NColMdAddToPreferences 10069010 (16.101): registers that make an address longer. As a base r12 needs one byte more when there is no index, rbp and r13 when there is no distance. The note stands at the operand's own symbol</summary>
    static void dear(Tu o, Tu x) {
        var m = x.m; if (o.sym.no) return; Tu a; bool place(Tu q) => !q.no && q.kind is 5 or 6; bool on(Tu q) => q.@base == o;
        if (x.op == 0x114) { if (x.dst == o) return; a = x.src; if (a.kind != 5 || !on(a) && (!a.@base.no || a.index != o || (a.fl & 0xf) != 1)) return; } else if (x.op == 0x13b) { a = x.dst; if (!(place(a) && on(a))) { a = x.src; if (a.no) return; if (!(place(a) && on(a))) { a = a.next; if (!place(a) || !on(a)) return; } } } else return;
        long S = f(o.sym, 0x44); if (a.index.no) S = S == 0 ? m.T(0x119c8) : S == m.T(0x119cc) ? m.T(0x119d0) : S; if (a.disp == 0) S = S == 0 ? m.T(0x119cc) : S == m.T(0x119c8) ? m.T(0x119d0) : S; set(o.sym, 0x44, S);
    }
    /// <summary>the registers of the list of wishes, which runs through their records</summary>
    public static List<Sy> wishes(Sy head) { var L = new List<Sy>(); for (var r = head; !r.no; r = r.m.sy(f(r, 0x34))) L.Add(r); return L; }
    /// <summary>NColAddToPreferences 100691f0 (16.100): the register at the other side of a copy, when that side has one already. A register stands in the list once</summary>
    static Sy wish(Tu o, long t, long S, Sy head, bool last) {
        var m = o.m; if (o.kind != 1) return head; var r = o.phys.no ? Again.register(Life.of(o), t) : o.phys; if (r.no || !m.has(S, r.id)) return head; var L = wishes(head); if (L.Contains(r)) return head; set(r, 0x38, t);
        if (!last || L.Count == 0) { set(r, 0x34, last ? 0 : head.p); return r; } set(r, 0x34, 0); set(L[^1], 0x34, r.p); return head;
    }
    /// <summary>NColDeterminePhysregUseable 10068d50 (16.102): the registers the region may use, and the list of wishes: the sources of the copies that make it, the last one first, then the target of a copy at the last use, then what an address calculation would like</summary>
    public static long usable(Region R, Sy v, long wishAt, long badAt) {
        var m = R.m; long S = m.emptySet(8); m.fill(S, [.. m.members(m.T(master(v.type)))]); long was = 0; var o = m.tu(0); var U = R.uses; Tu again(Tu q) { do q = q.next; while (q.kind != 1 || q.sym.@base != v); return q; }
        foreach (long t in R.defs) { var x = Life.at(m, t); o = t == was ? again(o) : Life.find(x.dsts(), v); trim(S, x); if (!m.members(S).Any()) { m.w32(badAt, t); return S; } dear(o, x); was = t; } was = 0;
        foreach (long t in U) { var x = Life.at(m, t); o = t == was ? again(o) : Life.find(x.srcs(), v); if (m.u32(o.p + 0x18) is var k && k != 0) x = Life.at(m, k); trim(S, x); if (!m.members(S).Any()) { m.w32(badAt, t); return S; } dear(o, x); was = t; }
        var head = m.sy(0); if (U.Count > 0) { var x = Life.at(m, U[^1]); bool c = NColBuildInfo.copy(x); if (c || x.op == 0x114 && x.src.op is 0x4fe or 0x501) head = wish(x.dst, U[^1], S, head, !c); }
        foreach (long t in R.defs) { var x = Life.at(m, t); if (NColBuildInfo.copy(x)) head = wish(x.src, t, S, head, false); else if (x.op == 0x114 && x.src.op is 0x4fe or 0x501) { var q = x.src.op == 0x4fe ? x.src.@base : x.src.index; if (!q.no) head = wish(q, t, S, head, true); } }
        m.w32(wishAt, head.p); return S;
    }

    static readonly long[] FIRST = [1, 2, 3, 4, 8, 7, 6], SECOND = [9, 10, 11, 12, 15, 16, 13, 14];
    /// <summary>MscGetCorrespondingXMMRegister 1006d040: the whole register; of a vector register the lower 16 bytes</summary>
    public static Sy whole(Sy r) { if (r.@base.id is < 0x70 or > 0x7f || r.size > 0x80) return r.@base.id is >= 0x70 and <= 0x7f ? r : r.@base; if (r.off >= 0x80) return r.@base; for (var s = r.@base; !s.no; s = s.part) if (s.size == 0x80 && s.off == 0) return s; return r.m.sy(0); }
    /// <summary>table 10001a40: does a function that uses it have to put its old value back?</summary>
    public static bool saved(Sy r) => (r.m.glob(0x10001a40 + whole(r).id * 4) & 1) != 0;
    static bool costly(Sy v, long id) => f(v, 0x44) is var S && S != 0 && v.m.has(S, id);
    /// <summary>NColMdGetRegOrder 1009e410, NColMdGetPrefRegOrder 1009e500 (16.105): vector registers in ascending order; whole numbers in five rounds: free to use, those that make addresses longer at the very end</summary>
    public static List<long> order(Sy v) {
        var m = v.m; long c = v.type >> 12 & 0x1f, n = v.type & 0xfff; if (c == 0xf) return [.. Enumerable.Range(0, 8).Select(i => 0x68L + i)];
        if (c is not (1 or 2 or 3 or 6)) { long row = (c, n) switch { (5, 4) => 0x150, (5, 8) => 0x140, (_, 0x20) => 0x70, (0xc, 0x10) => 0x90, (0xd, 0x10) => 0xa0, (0xe, 0x10) => 0xb0, (0xc, 8) => 0xf0, (0xd, 8) => 0x100, (0xe, 8) => 0x110, (0xc, 4) => 0x120, (0xe, 4) => 0x130, _ => throw new NotImplementedException($"no order for the type {v.type:x}") }; return [.. Enumerable.Range(0, 16).Select(i => row + i)]; }
        bool keep(long r) => (m.glob(0x10001a40 + r * 4) & 1) != 0; bool used(long r) => (NColMdPerFuncInit.register(m, r).b9 & 0x10) != 0; long more = n switch { 8 => 0, 4 => 0x10, 2 => 0x20, _ => 0x30 }; bool bad(long r) => costly(v, r);
        return [.. FIRST.Where(r => !bad(r) && (!keep(r) || used(r))).Concat(SECOND.Where(r => !bad(r) && !keep(r))).Concat(FIRST.Where(r => !bad(r) && keep(r) && !used(r))).Concat(SECOND.Where(r => !bad(r) && keep(r))).Concat(FIRST.Concat(SECOND).Where(bad)).Select(r => r + more)];
    }
    /// <summary>NColPhysregInOprList 1006b7b0: does one of the operands stand in the register at instruction t, or in a set that has a part of it?</summary>
    public static bool holds(IEnumerable<Tu> L, long t, Sy r) => L.Any(o => o.kind == 1 ? (o.phys.no ? Again.register(Life.of(o), t) : o.phys) is var q && !q.no && Free.over(q, r) : o.kind == 0xa && Free.parts(r).Any(s => r.m.has(r.m.u32(o.p + 0x24), s.id)));
    /// <summary>NColDetermineCovered 1018f620 (16.107): does each range lie in one free stretch of the register? At a border both share the instruction: it may not read the value (or change only a part of it) and the register, nor write both</summary>
    public static bool covered(List<long[]> R, long c, Life? L, Sy r) {
        var m = r.m; foreach (var w in R) {
            while (true) { if (w[1] < m.u32(c + 8)) return false; if (w[0] <= m.u32(c + 0xc) || w[0] <= m.u32(c + 8)) break; c = m.u32(c); if (c == 0) throw new InvalidOperationException("the free stretches end before the range"); } long a = m.u32(c + 8), b = m.u32(c + 0xc); if (w[0] < a || b < w[1]) return false; if (L is null) continue;
            if (w[0] == a && Life.at(m, a) is var x && x.instr && (!Life.find(x.srcs(), L.sym).no || !L.sets(a)) && holds(x.srcs(), a, r)) return false; if (w[1] == b && Life.at(m, b) is var y && y.instr && holds(y.dsts(), b, r) && !Life.find(y.dsts(), L.sym).no) return false;
        }
        return true;
    }
    /// <summary>NColDeterminePhysregAvail 10069570 (16.106): the register for a region whose first and last instructions are s and e. First the wishes, then the fixed order; `full` says that it is free everywhere in the region</summary>
    public static Sy choose(Life L, Region R, long S, long s, long e, Sy head, out bool full, out List<Piece> parts) {
        var m = L.m; NColor.look?.choose?.Invoke(L, R, S, s, e, head); var v = L.sym; var W = R.life; long one = 0, two = 0; bool free(Sy r) => Free.first(r, s, e) is var c && c != 0 && covered(W, c, L, r); full = true; parts = [];
        foreach (bool bad in new[] { false, true }) foreach (var r in wishes(head)) if (costly(v, r.id) == bad) { if (one == 0) one = r.id; else two = r.id; if (free(r)) { m.hit(bad ? "a wish that makes addresses longer" : "a wish comes true"); return r; } }
        Sy none = m.sy(0), lent = none, forced = none, spare = none; long best = -1; foreach (long id in order(v)) {
            if (!m.has(S, id) || id == one || id == two) continue; var r = NColMdPerFuncInit.register(m, id); if (!free(r)) continue; if (id is >= 0x76 and <= 0x7f) { if (forced.no) forced = r; continue; }
            if (m.T(0xdcf4) != 0 && r.@base.p != L.partner) { bool taken = false; for (long q = m.u32(m.T(0xf6a0) + r.@base.id * 4); q != 0 && m.u32(q + 8) <= W[0][1]; q = m.u32(q)) if (W[0][0] < m.u32(q + 0xc) && m.u32(q + 8) < W[0][1]) taken = true;
                if (taken) { if (saved(r)) { if (forced.no) forced = r; } else if (lent.no) lent = r; m.hit("another value wants the register"); continue; } }
            if (saved(r)) { m.hit("a register that has to be saved"); return spare.no ? r : spare; } long gap = s - m.u32(Free.first(r, s, e) + 8); if (gap >= ((r.type >> 12 & 0x1f) is >= 1 and <= 4 ? 1 : 3)) return r; if (best < 0 || best < gap) { spare = r; best = gap; }
        }
        var x = !spare.no ? spare : !lent.no ? lent : forced; if (!x.no) { m.hit("the best of those with a drawback"); return x; } full = false; m.hit("no register for the whole region"); parts = new(); var C = new Cover(L, R, s, e); var (z, P) = C.best(S); parts = C.fill(P); return z;
    }
    /// <summary>for ColorWhy: why each register in front of the one that is taken was not taken, by the rules of `choose`. taken = the register</summary>
    public static List<(string register, string why)> reasons(Life L, Region R, long S, long s, long e, Sy head) {
        var m = L.m; var v = L.sym; var W = R.life; var o = new List<(string, string)>(); bool free(Sy r) => Free.first(r, s, e) is var c && c != 0 && covered(W, c, L, r); var H = wishes(head);
        foreach (var r in H) if (free(r)) { o.Add((ColorWhy.name(r), "wish")); return o; } else o.Add((ColorWhy.name(r), "wish, not free")); foreach (long id in order(v)) {
            if (!m.has(S, id)) { o.Add(("?" + id.ToString("x"), "not allowed")); continue; } if (H.Any(h => h.id == id)) continue; var r = NColMdPerFuncInit.register(m, id); string n = ColorWhy.name(r); if (!free(r)) { o.Add((n, "not free")); continue; } if (id is >= 0x76 and <= 0x7f) { o.Add((n, "vector")); continue; }
            if (r.@base.p != L.partner) { bool taken = false; for (long q = m.u32(m.T(0xf6a0) + r.@base.id * 4); q != 0 && m.u32(q + 8) <= W[0][1]; q = m.u32(q)) if (W[0][0] < m.u32(q + 0xc) && m.u32(q + 8) < W[0][1]) taken = true; if (taken) { o.Add((n, "wanted")); continue; } }
            if (saved(r)) { o.Add((n, "saved")); return o; } long gap = s - m.u32(Free.first(r, s, e) + 8); if (gap >= ((r.type >> 12 & 0x1f) is >= 1 and <= 4 ? 1 : 3)) { o.Add((n, "free")); return o; } o.Add((n, "just freed"));
        }
        return o;
    }
    public static IEnumerable<string> compare(Mem a, Mem b) {
        string row(Mem m) => m.answer == 0 ? "-" : string.Join(" ", m.members(m.answer).Select(r => $"{r:x}")); if (row(a) != row(b)) yield return $"registers: model {row(a)}, real {row(b)}"; string L(Mem m) => string.Join(" ", wishes(m.sy(m.u32(a.arg[2]))).Select(r => $"{r.id:x}@{f(r, 0x38)}"));
        if (row(b) != "-" && L(a) != L(b)) yield return $"wishes: model {L(a)}, real {L(b)}"; foreach (var (x, y) in Life.all(a).Zip(Life.all(b))) if (!x.sym.no && !y.sym.no && f(x.sym, 0x44) != f(y.sym, 0x44)) yield return $"registers with longer addresses of {x.no}: model {f(x.sym, 0x44):x}, real {f(y.sym, 0x44):x}";
    }
}
public static class NColDeterminePhysregUseable { public static IEnumerable<string> check(Mem a, Mem b) => Pick.compare(a, b); public static void run(Mem m) => m.answer = Pick.usable(new(m, m.arg[0]), m.sy(m.arg[1]), m.arg[2], m.arg[3]); }
public static class NColDetermineCovered { public static long run(Mem m) { long c = m.alloc(4); m.w32(c, m.arg[0]); return Pick.covered(Life.ranges(m, c), m.arg[1], m.arg[2] == 0 ? null : new Life(m, m.arg[2]), m.sy(m.arg[3])) ? 1 : 0; } }
public static class NColDeterminePhysregAvail {
    public static IEnumerable<string> check(Mem a, Mem b) { if (a.u32(a.arg[6]) != b.u32(a.arg[6])) yield return $"free everywhere: model {a.u32(a.arg[6])}, real {b.u32(a.arg[6])}"; if (a.answer != b.answer) yield return $"register: model {(a.answer == 0 ? 0 : a.sy(a.answer).id):x}, real {(b.answer == 0 ? 0 : b.sy(b.answer).id):x}"; else if (a.u32(a.arg[6]) == 0 && a.answer != 0) foreach (string s in Cover.check(a, b, 7)) yield return s; }
    public static void run(Mem m) { m.answer = Pick.choose(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[2], m.arg[3], m.arg[4], m.sy(m.arg[5]), out bool full, out var P).p; m.w32(m.arg[6], full ? 1 : 0); if (!full) { m.w32(m.arg[7], P.Count); Piece.write(m, 0xf668, P); } }
}
