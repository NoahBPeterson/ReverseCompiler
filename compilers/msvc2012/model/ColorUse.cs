using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>A value gets one more reader, because a definition that reads it is repeated somewhere else (ch16 16.47, 16.48)</summary>
public static class Reader {
    /// <summary>NColBlIsSucc 10187420 for a block and the one behind it: is there a way from b to b + 1?</summary>
    static bool falls(Mem m, long b) { var n = Life.bl(m, b).next; return !n.no && Life.bl(m, b).to().Any(w => w.to == n); }
    /// <summary>NColBreakUpTups 10186fa0: a range is cut wherever no way leads from one block to the next</summary>
    static List<long[]> cut(Mem m, long[] w) { var R = new List<long[]>(); long a = w[0]; for (long b = Life.block(m, a); b < Life.block(m, w[1]); b++) if (!falls(m, b)) { m.hit("a range that is cut between two blocks"); long h = Cover.head(m, b + 1); R.Add([a, h - 1]); a = h; } R.Add([a, w[1]]); return R; }
    /// <summary>NColFindNearestRange 10187480: the last range that starts at t or in front of it, else the first one</summary>
    static int near(List<long[]> W, long t) { int i = 0; while (i + 1 < W.Count && W[i + 1][0] <= t) i++; return i; }
    static long[] enter(List<long[]> W, long a, long b) { long[] w = [a, b]; W.Insert(near(W, a) + 1, w); return w; }
    /// <summary>NColExtendLiveness 10186880: a value without a register lives on until u. Backwards from there, up to the blocks in which it appears</summary>
    static void extend(Life L, long u) {
        var m = L.m; long no = L.no, x = Life.block(m, u); long set(long b, long f) => m.u32(NColDoLiveness.record(m, b) + f); var W = L.life; var todo = new SortedSet<long>(); var through = new SortedSet<long>();
        void before(long b) { foreach (var w in Life.bl(m, b).from()) if (!m.has(set(w.from.id, 4), no)) { m.put(set(w.from.id, 4), no); todo.Add(w.from.id); } }
        m.put(set(x, 0), no); before(x); enter(W, Cover.head(m, x), u); var held = L.seen.Select(t => Life.block(m, t)).Append(x).ToHashSet();
        while (todo.Count > 0) { long b = todo.Min; todo.Remove(b); if (held.Contains(b)) { W[near(W, Cover.tail(m, b))][1] = Cover.tail(m, b); continue; } through.Add(b); m.put(set(b, 0), no); before(b); }
        long[]? last = null; foreach (long b in through) { m.hit("a value lives on through a whole block"); if (last is null || last[1] + 1 != Cover.head(m, b) || !falls(m, b - 1)) last = enter(W, Cover.head(m, b), Cover.tail(m, b)); else last[1] = Cover.tail(m, b); }
        for (int i = 0; i + 1 < W.Count;) if (W[i][1] + 1 == W[i + 1][0] && falls(m, Life.block(m, W[i][1]))) { W[i][1] = W[i + 1][1]; W.RemoveAt(i + 1); } else i++; Life.write(m, L.p + 0x10, W);
    }
    static void sorted(List<long> L, long t) { int i = L.FindIndex(x => x >= t); L.Insert(i < 0 ? L.Count : i, t); }
    /// <summary>NColInsertUse 10186d20 (16.47): instruction u reads the value from now on</summary>
    public static void insert(Life L, long u) {
        var m = L.m; foreach (long f in new[] { 0x18L, 0x1c }) { var N = L.numbers(f); sorted(N, u); L.write(f, N); } if (L.last < u) L.last = u; var W = L.life; bool on(long[] w) => w[0] <= u && u <= w[1]; var parts = NColBuildInfo.chain(m, L.p + 8).Select(c => new Region(m, c)).ToList();
        if (!W.Any(on)) {
            var w = W.Where(r => r[1] < u).MaxBy(r => r[1])!; long x = Life.block(m, w[1]), y = Life.block(m, u); if (parts.Count == 0 && x != y) { m.hit("a value without a register lives on into another block"); extend(L, u); return; }
            w[1] = u; if (parts.Count == 0) { Life.write(m, L.p + 0x10, W); return; } if (x != y) { m.hit("a finished value lives on into another block"); int i = W.IndexOf(w); W.RemoveAt(i); W.InsertRange(i, cut(m, w)); for (long b = x; b <= y; b++) { if (b > x) m.put(m.u32(NColDoLiveness.record(m, b)), L.no); if (b < y) m.put(m.u32(NColDoLiveness.record(m, b) + 4), L.no); } } Life.write(m, L.p + 0x10, W);
        }
        if (parts.Count == 0) return; if (parts.FirstOrDefault(P => P.life.Any(on)) is Region Q) { var N = Q.uses; sorted(N, u); Q.uses = N; if (Q.last < u) Q.last = u; return; }
        Region? R = null; int at = 0; long end = 0; foreach (var P in parts) { var V = P.life; for (int i = 0; i < V.Count; i++) if (end < V[i][1] && V[i][1] < u) { R = P; at = i; end = V[i][1]; } } if (R is null) return;
        m.hit("a finished value keeps its register until the new reader"); var T = R.life; var z = T[at]; z[1] = u; T.RemoveAt(at); T.InsertRange(at, cut(m, z)); R.life = T; R.last = u; var U = R.uses; sorted(U, u); R.uses = U; L.fl |= 0x100; var S = Region.fresh(m); S.life = [[end, u]]; Free.use(R.register, S, L, true);
    }
    /// <summary>NColAddComponentUses 10186b60 (16.48): what definition d reads is read at the place of the load as well. The instruction there gets the register as one more source, so that nobody else takes it</summary>
    public static void components(Life V, Fetch f, long d) {
        var m = V.m; bool apart = (f.fl & 0xb) != 0; long t = f.at; Tu x = Life.at(m, t), D = Life.at(m, d); for (var o = D.src; !o.no;) {
            var next = o.next; if (o.kind == 2) { long c = o.sym.@base.p + 0x40; m.w32(c, m.u32(c) + 1); } if (o.kind != 1) { o = next; continue; }
            var X = Life.of(o); if (!apart && m.u32(X.p + 8) == 0 && X.defs is [var e]) {
                var E = Life.at(m, e); bool changed(Life L) => E.srcs().Any(s => s.kind is 2 or 6 && Fold.changed(s, L, L.sym)); if (Fold.def(E) && Fold.cost(D, E, X.sym, false) != Fold.NEVER && !E.srcs().Any(s => s.kind == 1) && !changed(V) && !changed(X)) {
                    m.hit("the repeated definition takes in another one"); bool both = (o.fl & 0x80) != 0 && !next.no && (next.fl & 0x80) != 0; Fold.into(D, o, E); X.forget(0x18, d); X.forget(0x1c, d); o = both ? D.src : next; continue;
                }
            }
            insert(X, t); if (apart) X.fl |= 0x10; else m.w32(x.append(o).p + 0x18, d); if (m.u32(X.p + 0x24) == 0) m.w32(X.p + 0x24, m.emptySet(8)); m.put(m.u32(X.p + 0x24), t); o = next;
        }
    }
    /// <summary>NColCleanupLoad 100c64b0 with NColRemoveDummyComponentUses 100ca640: a repeated definition goes again, and with it what its place reads for it</summary>
    public static void clear(Fetch f) { var m = f.m; if ((f.fl & 0xf) != 4) return; m.hit("a repeated definition is given up"); dummies(Life.at(m, f.at), m.tu(m.u32(f.p + 8)), f.at); }
    /// <summary>NColRemoveDummyComponentUses 100ca640: the sources that x has only for the definition D that is repeated in front of it</summary>
    public static void dummies(Tu x, Tu D, long t) {
        var m = x.m; if (x.op != 0x577) foreach (var o in D.srcs().Where(o => o.kind == 1).ToList()) { var X = Life.of(o); x.drop(x.srcs().Last(s => s.kind == 1 && (s.fl & 0x80) == 0 && Life.of(s) == X)); if (t == 0) continue; X.forget(0x18, t); X.forget(0x1c, t); if (m.u32(X.p + 8) != 0) X.regionUse(t); }
    }
    /// <summary>NColAddLoad 100c9960</summary>
    public static Fetch load(Region R, long t, long from, long to, long fl) {
        var m = R.m; long c = m.alloc(0x20); m.w32(c + 0x14, t); m.w32(c + 0xc, from); m.w32(c + 0x10, to); m.w32(c + 0x1c, (fl & 9) == 0 && Life.at(m, t).kind == 0x19 ? fl | 2 : fl); m.w32(c, m.u32(R.p + 0x20)); m.w32(R.p + 0x20, c); return new(m, c);
    }
}
public static class NColInsertUse { public static IEnumerable<string> check(Mem a, Mem b) => Life.compare(a, b).Concat(NColBuildInfo.stretches(a, b)); public static void run(Mem m) => Reader.insert(new(m, m.arg[0]), m.arg[1]); }
public static class NColAddComponentUses { public static IEnumerable<string> check(Mem a, Mem b) => Life.compare(a, b).Concat(NColBuildInfo.stretches(a, b)); public static void run(Mem m) => Reader.components(new(m, m.arg[0]), new(m, m.arg[1]), m.arg[2]); }
public static class NColCleanupLoad { public static IEnumerable<string> check(Mem a, Mem b) => Life.compare(a, b); public static void run(Mem m) => Reader.clear(new(m, m.arg[0])); }
