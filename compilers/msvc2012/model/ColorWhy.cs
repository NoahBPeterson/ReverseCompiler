using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>The register allocator asked backwards (NColor 10066390, NColPrioritizeCandidates 10184d70, NColDeterminePhysregAvail 10069570). Given: the list in front of it and the registers the machine code has. Wanted: what has to be
/// different so that each lifetime gets its register. The allocator goes through the lifetimes in one fixed order and each takes the first register that is free for it; so the first one that has a wrong register names the decision:
/// the register it took was taken by somebody else at that moment, or the one it should have was a wish, or was free</summary>
public sealed class ColorWhy {
    /// <summary>before: lifetime a is handled before lifetime b; taken: the register a took was not free for it, and no lifetime of the list explains it; wish: a took a register because of a copy</summary>
    public sealed record Fact(string what, long a, long b, string register);
    /// <summary>one lifetime behind the allocator: its regions with the instructions that write and read them</summary>
    public sealed class One { public long no, prio, cls, first, last, partner, partnerAt, seen; public Sy sym; public List<(List<long> at, List<long[]> life, string got, long gain)> parts = []; public string goal = "?", got = ""; public bool free, whole; public List<long[]> life = []; public List<(string register, string why)> why = []; }
    readonly Mem m; readonly Func<List<long>, Dictionary<long, Dictionary<string, string>>?> compare;
    public List<One> lives = []; public List<Fact> facts = []; public string left = ""; public bool solved; public int runs, wrong;
    public Dictionary<long, long> tuple = [];
    /// <summary>compare: gets the instructions of the finished list, says for each which register of the text stands where another one stands in the machine code; null when the two are not the same instructions</summary>
    public ColorWhy(Mem m, Func<List<long>, Dictionary<long, Dictionary<string, string>>?> compare) { this.m = m; this.compare = compare; }

    /// <summary>a register without its size: r0 (rax) .. r15, x0 .. x15</summary>
    public static string name(Sy r) => r.no ? "-" : r.id >= 0x70 ? "x" + (r.id & 0xf) : "r" + ((r.id - 1) & 0xf);
    static bool meet(List<long[]> A, List<long[]> B) => A.Any(a => B.Any(b => a[0] < b[1] && b[0] < a[1]));

    /// <summary>one run of the allocator, with the lifetimes in the order that `change` makes of the compiler's; `whole`: and of everything behind it, to see which register each instruction should have</summary>
    List<One> trial(Func<List<long>, List<long>>? change, bool whole, out bool same) {
        runs++; var L = new List<One>(); var T = new Dictionary<long, long>(); var K = m.mark(); same = true; NColor.look = new() {
            order = O => { for (long t = 1; t < m.T(0xf67c); t++) T[t] = Life.at(m, t).p; if (change is null) return O; var N = change([.. O.Select(l => l.no)]); return [.. N.Select(n => O.First(l => l.no == n))]; },
            before = l => { var o = new One { no = l.no, prio = m.i32(l.p + 0x48), first = l.first, last = l.last, partnerAt = l.partnerAt, partner = l.partner, sym = l.sym, seen = l.seen.Count, life = l.life, cls = Life.block(m, l.first) == Life.block(m, l.last) ? 0 : 1 }; L.Add(o); },
            choose = whole ? (l, R, S, s, e, h) => L[^1].why = Pick.reasons(l, R, S, s, e, h) : null,
            behind = l => { var o = L[^1]; foreach (long c in NColBuildInfo.chain(m, l.p + 8)) { var R = new Region(m, c); o.parts.Add(([.. R.defs.Concat(R.uses).Distinct().Order()], R.life, name(R.register), R.gain)); } o.got = string.Join("+", o.parts.Select(p => p.got).Distinct()); } };
        try { NColor.run(m); } finally { NColor.look = null; } if (!whole) { m.reset(K); return L; }
        tuple = T; m.w32(m.tls + 0xdcbc, 0); ToBytes.from(m, 3, 8); finished = [.. m.list().Where(x => x.instr).Select(x => x.p)]; var pairs = goals.Count > 0 ? [] : compare(finished); m.reset(K); if (pairs is null) { same = false; return L; }
        foreach (var o in L) {
            var W = new HashSet<string>(); foreach (var p in o.parts) foreach (long t in p.at) if (pairs.TryGetValue(T[t], out var d) && d.TryGetValue(p.got, out var w)) W.Add(w == "" ? "" : p.got + ">" + w); W.Remove("");
            if (goals.TryGetValue(o.no, out var g)) { o.goal = g; continue; } var G = W.Select(w => w[(w.IndexOf('>') + 1)..]).Distinct().ToList(); o.goal = W.Count == 0 ? "?" : G.Count == 1 && o.parts.Count(p => p.got != "-") == 1 ? G[0] : W.All(w => w.Split('>') is var q && q[0] == q[1]) ? o.got : "many"; goals[o.no] = o.goal;
        }
        return L;
    }
    readonly Dictionary<long, string> goals = [];
    int right(List<One> L) => L.Count(o => goals.GetValueOrDefault(o.no, "?") is var g && (g is "?" or "many" || g == o.got));
    /// <summary>pads: so many instructions more in front of a place. Every instruction of the list counts, also a copy that the allocator joins afterwards: the length of a life decides its place in the order, and the 15 instructions next to a copy
    /// from or into a fixed register keep that register for it (16.27)</summary>
    public List<(long at, int n)> pads = []; public int tried;
    void pad(long at, int n) { var x = m.tu(at); for (int i = 0; i < n; i++) { var y = m.make(0x14, 0x577, 0x8000); y.line = x.line; y.after(x.prev); } }
    public void longer(int most = 3, int limit = 900) {
        var L = trial(null, true, out bool same); lives = L; if (!same) { left = "not the same instructions"; return; } wrong = L.Count(o => o.goal is not ("?" or "many") && o.goal != o.got); if (wrong == 0) { left = L.Any(o => o.goal == "many") ? "a life in pieces" : "right already"; return; }
        var P = m.list().Where(x => x.instr).Skip(1).Select(x => x.p).ToList(); best = right(L); all = L.Count; for (int n = 1; n <= most; n++) foreach (long p in P) {
                if (++tried > limit) { left = "too many tries"; return; } var K = m.mark(); List<One> Q; try { pad(p, n); Q = trial(null, false, out _); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError) { continue; } finally { m.reset(K); }
                int r = right(Q); if (r == Q.Count && Q.Count == L.Count) { pads.Add((p, n)); solved = true; } else if (r > best) best = r;
            }
        left = solved ? "" : best > right(L) ? "nearer" : "open";
    }
    public int best, all;

    // ---- another order of the statements
    /// <summary>instructions of one line that stand together: a statement, or the part of it that stayed</summary>
    List<List<Tu>> units(out List<int> block) {
        var U = new List<List<Tu>>(); block = []; int b = 0; Tu was = m.tu(0); foreach (var x in m.list()) {
            if (!x.instr || x.op == 0x577) { if (!x.instr) b++; was = m.tu(0); continue; } if (was.no || was.line != x.line) { U.Add([]); block.Add(b); } U[^1].Add(x); was = x; if (x.kind is 0x11 or 0x13) { b++; was = m.tu(0); }
        }
        return U;
    }
    static bool memory(Tu o) => o.kind is 2 or 6 or 0xb; IEnumerable<long> keys(Tu o) => o.kind == 1 ? o.phys.no ? [o.sym.@base.p] : [o.phys.@base.p] : o.kind == 0xa ? m.members(m.u32(o.p + 0x24)).Select(r => m.sy(m.T(0x113f4) + r * 100).@base.p) : [];
    static List<Tu> reads(Tu x) { var L = new List<Tu>(); foreach (var o in x.srcs().Concat(x.dsts().Where(d => d.kind is 6))) { if (!L.Contains(o)) L.Add(o); if (o.kind is 5 or 6) { if (!o.@base.no && !L.Contains(o.@base)) L.Add(o.@base); if (!o.index.no && !L.Contains(o.index)) L.Add(o.index); } } return L; }
    /// <summary>do the two have to keep their order: one writes what the other one reads or writes</summary>
    bool tied(List<Tu> A, List<Tu> B) {
        foreach (var a in A) foreach (var b in B) {
            if (a.kind is 0x11 or 0x13 or 0x15 || b.kind is 0x11 or 0x13 or 0x15) return true; bool fixedset(Tu x) => x.dsts().Any(o => o.kind == 0xa); if (fixedset(a) && fixedset(b)) return true;
            var ra = reads(a); var rb = reads(b); var wa = a.dsts().ToList(); var wb = b.dsts().ToList(); var KA = wa.SelectMany(keys).ToHashSet(); var KB = wb.SelectMany(keys).ToHashSet();
            if (ra.SelectMany(keys).Any(KB.Contains) || rb.SelectMany(keys).Any(KA.Contains) || KA.Overlaps(KB)) return true; bool call(Tu x) => fixedset(x); bool mem(Tu x) => x.srcs().Concat(x.dsts()).Any(memory);
            if (call(a) && mem(b) || call(b) && mem(a)) return true; foreach (var p in wa.Where(memory)) if (rb.Concat(wb).Any(q => memory(q) && p.meets(q))) return true; foreach (var p in wb.Where(memory)) if (ra.Any(q => memory(q) && p.meets(q))) return true;
        }
        return false;
    }
    /// <summary>moved: the statement that starts with instruction a stands in front of the one that starts with b (0: at the end of the block)</summary>
    public List<Fact> moves = [];
    static void put(List<Tu> A, Tu before) { foreach (var x in A) { Schedule.unlink(x); var p = before.prev; Schedule.tie(p, x); Schedule.tie(x, before); } }
    public void moved(int limit = 700) {
        var L = trial(null, true, out bool same); lives = L; if (!same) { left = "not the same instructions"; return; } wrong = L.Count(o => o.goal is not ("?" or "many") && o.goal != o.got); if (wrong == 0) { left = L.Any(o => o.goal == "many") ? "a life in pieces" : "right already"; return; }
        best = right(L); all = L.Count; var goal = finished; var U = units(out var B); for (int i = 0; i < U.Count; i++) foreach (int d in new[] { -1, 1 }) for (int j = i + d; j >= 0 && j < U.Count && B[j] == B[i]; j += d) {
                    if (tied(U[i], U[j])) break; if (++tried > limit) { left = "too many tries"; return; } var at = d < 0 ? U[j][0] : U[j][^1].next; var K = m.mark(); List<One> Q; bool full = false;
                    try { put(U[i], at); Q = trial(null, false, out _); int r = right(Q); if (r == Q.Count && Q.Count == L.Count) { full = true; trial(null, true, out _); } else if (r > best) best = r; } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError) { m.reset(K); continue; }
                    m.reset(K); if (full) { bool alike = goal.SequenceEqual(finished); moves.Add(new(alike ? "moved" : "moved, other order", U[i][0].p, d < 0 ? U[j][0].p : at.p, U[i][0].line + (d < 0 ? " before " : " behind ") + U[j][0].line)); solved |= alike; }
                }
        left = solved ? "" : moves.Count > 0 ? "registers right, other order" : best > right(L) ? "nearer" : "open";
    }
    List<long> finished = [];
    /// <summary>every way to put one statement of a block in front of or behind others of the block that it has nothing to do with: (its instructions, the instruction it then stands in front of, name)</summary>
    internal IEnumerable<(List<Tu> A, Tu to, string what)> shifts(int far = 6) {
        var U = units(out var B); for (int i = 0; i < U.Count; i++) foreach (int d in new[] { -1, 1 }) for (int j = i + d, n = 0; j >= 0 && j < U.Count && B[j] == B[i] && n < far; j += d, n++) { if (tied(U[i], U[j])) break; if (d == 1 && n == 0) continue; yield return (U[i], d < 0 ? U[j][0] : U[j][^1].next, $"line {U[i][0].line} {(d < 0 ? "before" : "behind")} {U[j][0].line}"); }
    }
    internal static void shift(List<Tu> A, Tu to) => put(A, to);

    public void run(int most = 40) {
        var before = new List<(long a, long b)>(); int at = -1; string last = "";
        List<long> change(List<long> O) { var N = O.ToList(); foreach (var (a, b) in before) { int i = N.IndexOf(a), j = N.IndexOf(b); if (i > j && j >= 0) { N.RemoveAt(i); N.Insert(j, a); } } return N; }
        for (int n = 0; n < most; n++) {
            var L = trial(change, n == 0, out bool same); if (!same) { left = n == 0 ? "not the same instructions" : "other instructions after: " + last; return; }
            if (n == 0) { lives = L; wrong = L.Count(o => o.goal is not "?" && o.goal != o.got); } else foreach (var o in L) o.goal = goals.GetValueOrDefault(o.no, "?");
            int k = L.FindIndex(o => o.goal is not ("?" or "many") && o.goal != o.got); if (k < 0) { solved = L.All(o => o.goal != "many"); left = solved ? "" : "a life in pieces"; return; }
            var x = L[k]; if (k < at) { left = $"goes back: {last}"; return; } at = k;
            // who has the register it took, in the machine code
            var Y = L.Skip(k + 1).Where(y => y.goal == x.got && meet(y.life, x.life)).ToList(); if (Y.Count == 0) {
                var Z = L.Take(k).Where(z => z.got == x.goal && meet(z.life, x.life)).ToList();
                left = (Z.Count > 0 ? "its register is taken by a right one" : "nobody has the register it took") + (x.partner != 0 ? name(m.sy(x.partner)) == x.got ? ", took its partner" : name(m.sy(x.partner)) == x.goal ? ", wants its partner" : ", has a partner" : ""); last = left; stuck = x; return;
            }
            var y0 = Y[0]; last = "before"; if (before.Contains((y0.no, x.no))) { left = "again the same"; return; } before.Add((y0.no, x.no)); facts.Add(new("before", y0.no, x.no, x.got));
        }
        left = "too many steps";
    }
    public One? stuck;
}
