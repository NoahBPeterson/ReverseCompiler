using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>The register allocator asked backwards (NColor 10066390, NColPrioritizeCandidates 10184d70, NColDeterminePhysregAvail 10069570). Given: the list in front of it and the registers the machine code has. Wanted: what has to be
/// different so that each lifetime gets its register. The allocator goes through the lifetimes in one fixed order and each takes the first register that is free for it; so the first one that has a wrong register names the decision:
/// the register it took was taken by somebody else at that moment, or the one it should have was a wish, or was free</summary>
public sealed partial class ColorWhy {
    /// <summary>before: lifetime a is handled before lifetime b; taken: the register a took was not free for it, and no lifetime of the list explains it; wish: a took a register because of a copy</summary>
    public sealed record Fact(string what, long a, long b, string register);
    /// <summary>one lifetime behind the allocator: its regions with the instructions that write and read them</summary>
    public sealed class One { public long no, prio, cls, first, last, partner, partnerAt, seen; public Sy sym; public List<(List<long> at, List<long[]> life, string got, long gain)> parts = []; public string goal = "?", got = "", name = ""; public List<(long at, string reg, bool from)> copies = []; public List<long> lines = []; public long type; public HashSet<long> writes = [], reads = []; public string tag = ""; public bool free, whole; public List<long[]> life = []; public List<(string register, string why)> why = []; }
    readonly Mem m; readonly Func<List<long>, Dictionary<long, Dictionary<string, string>>?> compare;
    public List<One> lives = []; public List<Fact> facts = []; public string left = ""; public bool solved; public int runs, wrong;
    public Dictionary<long, long> tuple = [];
    /// <summary>compare: gets the instructions of the finished list, says for each which register of the text stands where another one stands in the machine code; null when the two are not the same instructions</summary>
    public ColorWhy(Mem m, Func<List<long>, Dictionary<long, Dictionary<string, string>>?> compare) { this.m = m; this.compare = compare; }

    /// <summary>a register without its size: r0 (rax) .. r15, x0 .. x15</summary>
    public static string name(Sy r) => r.no ? "-" : r.id >= 0x70 ? "x" + (r.id & 0xf) : "r" + ((r.id - 1) & 0xf);
    static bool meet(List<long[]> A, List<long[]> B) => A.Any(a => B.Any(b => a[0] < b[1] && b[0] < a[1]));

    /// <summary>A lifetime's number is the place of its first appearance in the list (NColInitializeSyms 1017a350), so moving a statement or adding an instruction gives other lifetimes that number.  Everything known about a lifetime (its register in
    /// the machine code above all) is kept under the number it had in the list as it came; `own` leads there from the number in the present run, by the instructions that write and read it.  One that was not there gets a number below zero</summary>
    List<(long no, long sym, HashSet<long> at)>? home; Dictionary<long, long> own = [];
    void same0(IEnumerable<Life> O, Dictionary<long, long> T) {
        var A = O.Select(l => (l.no, sym: l.sym.@base.p, at: l.defs.Where(T.ContainsKey).Select(t => T[t] * 2).Concat(l.seen.Where(T.ContainsKey).Select(t => T[t] * 2 + 1)).ToHashSet())).ToList(); own = []; if (home is null) { home = A; foreach (var a in A) own[a.no] = a.no; return; }
        var by = new Dictionary<long, List<int>>(); for (int i = 0; i < home.Count; i++) foreach (long x in home[i].at) { if (!by.TryGetValue(x, out var L)) by[x] = L = []; L.Add(i); }
        var P = new List<(double score, int a, int h)>(); for (int i = 0; i < A.Count; i++) { var n = new Dictionary<int, int>(); foreach (long x in A[i].at) if (by.TryGetValue(x, out var L)) foreach (int h in L) n[h] = n.GetValueOrDefault(h) + 1; foreach (var (h, k) in n) P.Add((2.0 * k / (A[i].at.Count + home[h].at.Count) + (A[i].sym == home[h].sym ? 0.5 : 0), i, h)); }
        var used = new HashSet<int>(); foreach (var (_, a, h) in P.OrderByDescending(q => q.score).ThenBy(q => q.a).ThenBy(q => q.h)) if (!own.ContainsKey(A[a].no) && used.Add(h)) own[A[a].no] = home[h].no; foreach (var a in A) if (!own.ContainsKey(a.no)) own[a.no] = -a.no;
    }

    /// <summary>one run of the allocator, with the lifetimes in the order that `change` makes of the compiler's; `whole`: and of everything behind it, to see which register each instruction should have</summary>
    List<One> trial(Func<List<long>, List<long>>? change, bool whole, out bool same, List<Life>? ready = null) {
        runs++; var L = new List<One>(); var T = new Dictionary<long, long>(); m.enter(); same = true; NColor.look = new() {
            order = O => { for (long t = 1; t < m.T(0xf67c); t++) T[t] = Life.at(m, t).p; same0(O, T); if (change is null) return O; var N = change([.. O.Select(l => own[l.no])]); return [.. N.Select(n => O.First(l => own[l.no] == n))]; },
            before = l => { var o = new One { no = own[l.no], prio = m.i32(l.p + 0x48), first = l.first, last = l.last, partnerAt = l.partnerAt, partner = l.partner, sym = l.sym, seen = l.seen.Count, life = l.life, cls = Life.block(m, l.first) == Life.block(m, l.last) ? 0 : 1, type = l.sym.type, name = namer is null ? "" : cname(l, T) is { Length: > 0 } cn ? cn : namer([.. l.defs.Select(t => m.tu(T[t])).Select(x => (x.line, x.src is { no: false, kind: 1 } q && !q.phys.no ? name(q.phys) : ""))], [.. l.seen.Select(t => m.tu(T[t]).line)]) }; L.Add(o); o.lines = [.. l.defs.Order().Select(t => m.tu(T[t]).line).Distinct()];
                foreach (long t in l.seen.Distinct()) { var x = m.tu(T[t]); if (x.src is not { no: false, kind: 1 } a || x.dst is not { no: false, kind: 1 } b || !x.src.next.no) continue; bool A = !a.sym.no && a.sym.cls == 3 || a.sym.no && !a.phys.no, B = !b.sym.no && b.sym.cls == 3 || b.sym.no && !b.phys.no; if (A != B) o.copies.Add((t, name(A ? a.phys.no ? a.sym : a.phys : b.phys.no ? b.sym : b.phys), A)); } },
            choose = whole ? (l, R, S, s, e, h) => L[^1].why = Pick.reasons(l, R, S, s, e, h) : null,
            behind = l => { var o = L[^1]; foreach (long c in NColBuildInfo.chain(m, l.p + 8)) { var R = new Region(m, c); if (keepSeats) { o.writes.UnionWith(R.defs); o.reads.UnionWith(R.uses); } o.parts.Add(([.. R.defs.Concat(R.uses).Distinct().Order()], R.life, name(R.register), R.gain)); } o.got = string.Join("+", o.parts.Select(p => p.got).Distinct()); if (keepSeats) o.tag = tagged(l, T); } };
        double t0 = time(); try { if (ready is not null) NColor.rest(m, ready); else NColor.run(m); } catch { m.leave(); throw; } finally { NColor.look = null; } took[1] += time() - t0; t0 = time(); if (!whole) { m.leave(); return L; }
        tuple = T; try { m.w32(m.tls + 0xdcbc, 0); ToBytes.from(m, 3, 8); finished = [.. m.list().Where(x => x.instr).Select(x => x.p)]; } catch { m.leave(); throw; } took[2] += time() - t0; t0 = time(); var pairs = goals.Count > 0 ? [] : compare(finished); m.leave(); took[3] += time() - t0; if (pairs is null) { same = false; return L; } keepPairs?.Invoke(pairs);
        foreach (var o in L) {
            var W = new HashSet<string>(); foreach (var p in o.parts) foreach (long t in p.at) if (pairs.TryGetValue(T[t], out var d) && rcrun.seat(d, p.got, o.writes.Contains(t) && !o.reads.Contains(t), out var w)) W.Add(w == "" ? "" : p.got + ">" + w); W.Remove("");
            if (goals.TryGetValue(o.no, out var g)) { o.goal = g; continue; } var G = W.Select(w => w[(w.IndexOf('>') + 1)..]).Distinct().ToList(); o.goal = W.Count == 0 ? "?" : G.Count == 1 && o.parts.Count(p => p.got != "-") == 1 ? G[0] : W.All(w => w.Split('>') is var q && q[0] == q[1]) ? o.got : "many"; goals[o.no] = o.goal;
        }
        return L;
    }
    /// <summary>the variable of the text that a value belongs to, from the lines (counted from the head of the function) that write it and all that mention it; behind the optimizer the values themselves have no names</summary>
    public Func<List<(long line, string from)>, List<long>, string>? namer;
    static readonly System.Text.RegularExpressions.Regex CNAME = new(@"^[av]\d+$", System.Text.RegularExpressions.RegexOptions.Compiled);
    /// <summary>the name the text gives a variable or parameter that is still itself here (its address is taken, or the optimizer left it alone): the operands of a register candidate keep their variable next to the register
    /// (RewriteAsGlobregs 100e1f70); the name stands in the front end's record of the variable (symbol +4, name +4), with `$n` behind it for its n-th live range (CreateGlobregs 100e18c0).  Lives of several variables that were joined have none</summary>
    string cname(Life l, Dictionary<long, long> T) {
        string one = ""; foreach (long t in l.defs.Concat(l.seen).Distinct()) { var x = m.tu(T[t]); foreach (var o in x.dsts().Concat(x.srcs())) {
            if (o.no || o.kind != 1 || o.sym.no || (o.phys.no ? o.sym.p : o.phys.p) != l.sym.p || o.sym.@base is not { no: false } b || b.cls is not (4 or 5)) continue; string n = "";
            try { long fe = m.u32(b.p + 4), at = fe == 0 ? 0 : m.u32(fe + 4); for (int i = 0; at != 0 && i < 16 && m.u8(at + i) is not (0 or 0x24) and var c; i++) n += (char)c; } catch (MemoryError) { return ""; }
            if (!CNAME.IsMatch(n) || one != "" && one != n) return ""; one = n; } }
        return one;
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

    /// <summary>NColPrioritizeCandidates 10184d70 backwards, for one kind of decision: values of a class type stand in front of all whole numbers.  For each variable of the text (all its lives together): how many lives get the register the
    /// machine code has when it is an object?  The best one is taken, then the next, as long as more come out right.  Works on a list that matches the machine code only in parts</summary>
    public List<(string name, int right)> objects(Func<List<(long line, string from)>, List<long>, string> named, int most = 8, int limit = 400) {
        namer = named; var chosen = new List<(string, int)>(); var L = trial(null, true, out bool same); lives = L; if (!same) { left = "not the same instructions"; return chosen; }
        // a value that is calculated on the way (the address of a thread variable) begins on the same line as the variable the line writes: the one written last is the variable
        long begun(One o) => tuple.TryGetValue(o.first, out var tp) ? m.tu(tp).line : -1; foreach (var g in L.Where(o => o.name != "" && o.name[0] == 'v').GroupBy(o => (o.name, begun(o))).Where(g => g.Count() > 1)) foreach (var o in g.OrderByDescending(o => o.first).Skip(1)) o.name = "";
        all = L.Count; best = right(L); int weigh(List<One> Q) => Q.Sum(o => goals.GetValueOrDefault(o.no, "?") is var g && (g is "?" or "many" || g == o.got) ? (int)o.seen : 0); int now = weigh(L); wrong = L.Count(o => o.goal is not ("?" or "many") && o.goal != o.got);
        static bool whole(One o) => (o.type >> 12 & 0x1f) is >= 1 and <= 4; var N = L.GroupBy(o => o.name).Where(g => g.Key != "").ToDictionary(g => g.Key, g => g.ToList()); var rank = L.Select((o, i) => (o.no, i)).ToDictionary(q => q.no, q => q.i); var front = new HashSet<long>(); var back = new HashSet<long>();
        // S: served in front of all whole numbers; B: objects of the text that go back among the whole numbers of their class
        // an approximation: 10184d70 sorts the objects among themselves by the same rules as the whole numbers (one block before several); here the new ones stand in front of all others.  Only a suggestion: the text is compiled and compared
        List<long> order(List<long> O, HashSet<long> S, HashSet<long> B) {
            var R = O.Where(n => !S.Contains(n) && !B.Contains(n)).ToList(); foreach (long n in B.OrderByDescending(n => L[rank[n]].prio)) { var o = L[rank[n]]; int i = R.FindIndex(q => L[rank[q]] is var z && whole(z) && (z.cls > o.cls || z.cls == o.cls && z.prio < o.prio)); R.Insert(i < 0 ? R.Count : i, n); }
            return [.. O.Where(S.Contains).OrderBy(n => L[rank[n]].cls).ThenByDescending(n => L[rank[n]].prio), .. R];
        }
        if (Environment.GetEnvironmentVariable("OBJ_SHOW") == "1") foreach (var o in L.Where(o => o.goal is not ("?" or "many") && o.goal != o.got)) print($"OBJ wrong {o.no} '{o.name}' type {o.type:x} class {o.cls} prio {o.prio} got {o.got} goal {o.goal} tuples {o.first}-{o.last} lines {string.Join(",", o.parts.SelectMany(q => q.at).Select(t => tuple.TryGetValue(t, out var tp) ? m.tu(tp).line : -1).Distinct().Take(8))} why {string.Join(" ", o.why.Select(w => w.register + ":" + w.why))}"); if (Environment.GetEnvironmentVariable("OBJ_SHOW") == "1") foreach (var o in L.Where(o => o.partner != 0)) print($"OBJ partner {o.no} {o.name} with {name(m.sy(o.partner))} at {o.partnerAt} life {o.first}-{o.last} got {o.got} ranges {string.Join(" ", o.life.Select(q => q[0] + "-" + q[1]))}");
        follow(L, N, order, [], [], now, weigh, whole, limit);
        for (int round = 0; round < most; round++) {
            string? pick = null; int top = now; HashSet<long>? with = null, less = null; foreach (var (name, G) in N.OrderBy(q => q.Key[0] == 'a' ? 1 : 0)) {
                if (name[0] == 'a' && pick is not null) break;          // a parameter only when no local explains anything
                bool own = G.All(o => (o.type >> 12 & 0x1f) == 6); if (chosen.Any(c => c.Item1.TrimStart('-') == name) || !own && !G.All(whole) || !G.Any(o => o.goal is not ("?" or "many") && o.goal != o.got)) continue; if (++tried > limit) return chosen;
                var S = own ? front : front.Concat(G.Select(o => o.no)).ToHashSet(); var B = own ? back.Concat(G.Select(o => o.no)).ToHashSet() : back; List<One> Q; try { Q = trial(O => order(O, S, B), false, out _); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError) { continue; } int r = weigh(Q); if (Environment.GetEnvironmentVariable("OBJ_SHOW") == "1") print($"OBJ try {name} {now} -> {r}"); if (r > top) (top, pick, with, less) = (r, (own ? "-" : "") + name, S, B);
            }
            if (pick is null) break; chosen.Add((pick, top - now)); now = top; front = with!; back = less!; var P = trial(O => order(O, front, back), false, out _); best = right(P); foreach (var o in P) if (N.Values.SelectMany(g => g).FirstOrDefault(z => z.no == o.no) is { } z) z.got = o.got;
        }
        { var Q = trial(O => order(O, front, back), false, out _); foreach (var o in Q) o.goal = goals.GetValueOrDefault(o.no, "?"); left = reason(Q);
            foreach (var x in Q.Where(o => o.goal is not ("?" or "many") && o.goal != o.got)) if (robbed(Q, x) is { partner: not 0 } h && h.lines.Count > 1 && !joins.Contains(h.lines)) joins.Add(h.lines);
            foreach (var x in Q.Where(o => o.goal is not ("?" or "many") && o.goal != o.got)) if (Q.FirstOrDefault(o => o != x && o.name.Length > 1 && o.partner != 0 && name(m.sy(o.partner)) == x.goal && o.copies.Any(c => c.at == o.partnerAt && c.from && c.at <= x.last && x.first <= c.at + 15) && o.copies.Any(c => c.from && c.reg == x.goal && c.at > x.last)) is { } h && !parts.Contains(h.name)) parts.Add(h.name); }
        return chosen;
    }
    /// <summary>sets of objects that are only right together: (names, a '-' in front: a plain variable again; appearances with the right register), best first</summary>
    public List<(List<string> names, int right)> chains = [];
    /// <summary>One object in front of the whole numbers takes the register that another one had, so a single step can make more decisions wrong although both are needed.  A search over sets of objects inside the model: the first decision that is wrong (in the order of the allocator) names who may be changed: a value that holds
    /// the register ours takes in the machine code and is served later (it has to come earlier), an object of ours that took the wanted register (it is none), and the value itself.  The set with the most right registers is followed first.  Runs of the model only</summary>
    void follow(List<One> L, Dictionary<string, List<One>> N, Func<List<long>, HashSet<long>, HashSet<long>, List<long>> order, HashSet<long> S0, HashSet<long> B0, int now, Func<List<One>, int> weigh, Func<One, bool> whole, int limit) {
        var nm = L.ToDictionary(o => o.no, o => o.name); string goal(One o) => goals.GetValueOrDefault(o.no, "?"); bool wrong(One o) => goal(o) is not ("?" or "many") && goal(o) != o.got; bool own(string n) => N[n].All(o => (o.type >> 12 & 0x1f) == 6); bool free(string n) => n != "" && N.ContainsKey(n) && (own(n) || N[n].All(whole));
        IEnumerable<string> named(List<One> Q) {          // who may be changed because of the first wrong decision; when it has no name to offer, of the next one
            for (int i = 0; i < Q.Count; i++) if (Q[i] is var x && wrong(x)) {
                    var o = new List<string>(); foreach (var y in Q.Skip(i + 1)) if (goal(y) == x.got && free(y.name) && !own(y.name) && meet(x.life, y.life)) o.Add(y.name); foreach (var z in Q.Take(i)) if (z.got == goal(x) && free(z.name) && own(z.name) && meet(x.life, z.life)) o.Add("-" + z.name);
                    if (free(x.name) && !own(x.name)) o.Add(x.name); if (o.Count > 0) return o.Distinct().Take(8); }
            return [];
        }
        var been = new HashSet<string>(); var open = new PriorityQueue<(List<string> names, List<One> Q), (int, int)>(); foreach (var o in L) o.name = nm[o.no]; open.Enqueue(([], L), (-now, 0)); int runs0 = 0, most = Math.Min(limit, 160);
        while (open.TryDequeue(out var at, out _) && runs0 < most) {
            if (at.names.Count >= 6) continue; foreach (string n in named(at.Q)) {
                string b = n.TrimStart('-'); if (at.names.Any(z => z.TrimStart('-') == b)) continue; var names = at.names.Append(n).ToList(); if (!been.Add(string.Join(" ", names.Order()))) continue; if (++runs0 > most) break; tried++;
                var S = new HashSet<long>(S0); var B = new HashSet<long>(B0); foreach (string z in names) (z[0] == '-' ? B : S).UnionWith(N[z.TrimStart('-')].Select(o => o.no)); List<One> Q; try { Q = trial(O => order(O, S, B), false, out _); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError) { continue; }
                foreach (var o in Q) o.name = nm.GetValueOrDefault(o.no, ""); int r = weigh(Q); if (r > now) chains.Add((names, r)); open.Enqueue((names, Q), (-r, names.Count));
            }
        }
        chains = [.. chains.OrderByDescending(c => c.right).ThenBy(c => c.names.Count)];
    }
    /// <summary>lines that write one value whose wish is its second copy (NColBuildInfo: the first copy of the list counts; joined values keep the wish of the later variable), while the first one would have kept a register free that is free in the
    /// machine code: one variable of the source instead of several</summary>
    public List<List<long>> joins = [];
    /// <summary>the opposite: variables set by several calls that keep the register of a result free for the 15 instructions behind the first call, though the machine code uses it there: the settings up to there were another variable (rcalt.handed)</summary>
    public List<string> parts = [];
    static One? robbed(List<One> L, One x) => L.FirstOrDefault(o => o != x && o.copies.Any(c => c.reg == x.got && (c.from ? c.at <= x.first && x.first <= c.at + 15 : x.last <= c.at && c.at - 15 <= x.last) && o.partnerAt != c.at));
    /// <summary>why the first wrong lifetime is wrong: who should have had the register it took, or what kept its own from it</summary>
    static string reason(List<One> L) {
        static bool known(One o) => o.goal is not ("?" or "many"); int k = L.FindIndex(o => known(o) && o.goal != o.got); if (k < 0) return "none"; var x = L[k]; string who = $"{x.no} {(x.cls == 0 ? "one" : "many")} {x.prio} got {x.got} goal {x.goal} '{x.name}'";
        var Y = L.Skip(k + 1).Where(y => known(y) && y.goal == x.got && meet(y.life, x.life)).ToList(); if (Y.Count > 0) { var y = Y.MaxBy(y => y.prio)!; return $"order[{(y.cls == x.cls ? "same class" : "other class")} {(x.prio > 0 ? 100 * y.prio / x.prio : -1)}%{(x.partner != 0 ? " partner" : "")}] {who} after {y.no} {y.prio} '{y.name}'"; }
        if (L.Take(k).Any(z => z.got == x.goal && meet(z.life, x.life))) return $"own register taken[{(L.Take(k).First(z => z.got == x.goal && meet(z.life, x.life)) is var z0 && known(z0) ? "by a right one" : "by one the code does not show")}] {who}";
        if (robbed(L, x) is { } h) return $"window lost to another wish[{(h.partner == 0 ? "none" : "other")}] {who} held {h.no} '{h.name}' {string.Join(" ", h.copies.Select(c => (c.from ? "from " : "to ") + c.reg + "@" + c.at))} partner @{h.partnerAt}";
        return $"nobody has what it took[{(x.partner != 0 ? "partner" : "no partner")}{(L.Skip(k + 1).Any(y => !known(y) && meet(y.life, x.life)) ? ", unknown ones meet it" : "")}] {who}";
    }
}
