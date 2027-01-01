using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Level 2 of the way back (docs/BACKWARD.md): the properties of the source that leave no trace in front of the register allocator and only show in registers and order are solved for in memory.  The list the compiler has in front of NColor
/// 10066390 for our own text is changed step by step, allocator and scheduler run on it, and the result is held against the machine code.  Only steps that C++ can express are tried: a statement at another place, a variable that is a class object
/// (NColPrioritizeCandidates 10184d70).  Led by what is wrong: a step has to touch a value with a wrong register or one that competes with it, or an instruction at a wrong place</summary>
public sealed partial class ColorWhy {
    /// <summary>move: the statement of line a in front of the one of line b, or behind it; object: variable `name` is a class object with one member; split: the two-operand instruction at `to` (line a) writes a variable of its own, b = 1: the other source is the copied one</summary>
    public sealed record Step(string kind, long a, long b, string name) { internal List<long> moved = []; internal long to; public override string ToString() => kind == "object" ? $"object {name}" : $"{kind} {a} {b}"; }
    /// <summary>steps, appearances of values with a wrong register, values with a wrong register, instructions out of order</summary>
    public sealed class State { public List<Step> steps = []; public int off, bad, order; public int cost => off + order; internal string key = ""; }
    /// <summary>the place in the machine code of each instruction of our finished list, where it is known</summary>
    public Func<List<long>, Dictionary<long, int>>? places; Dictionary<long, int> place = [];
    public State? start; public List<State> found = [];
    /// <summary>RC_SPLIT=1: the split step is among the candidates</summary>
    static readonly bool SPLIT = Environment.GetEnvironmentVariable("RC_SPLIT") == "1";
    int disorder(List<long> F) {
        var S = F.Where(place.ContainsKey).Select(p => place[p]).ToList(); var tails = new List<int>(); foreach (int x in S) { int i = tails.BinarySearch(x); if (i < 0) i = ~i; if (i == tails.Count) tails.Add(x); else tails[i] = x; } return S.Count - tails.Count;
    }
    /// <summary>the instructions that stand out of order: outside of one longest ordered run</summary>
    HashSet<long> strays(List<long> F) {
        var S = F.Where(place.ContainsKey).ToList(); int n = S.Count; var len = new int[n]; var back = new int[n]; int at = -1; for (int i = 0; i < n; i++) { len[i] = 1; back[i] = -1; for (int j = Math.Max(0, i - 200); j < i; j++) if (place[S[j]] < place[S[i]] && len[j] + 1 > len[i]) (len[i], back[i]) = (len[j] + 1, j); if (at < 0 || len[i] > len[at]) at = i; }
        var keep = new HashSet<long>(); for (; at >= 0; at = back[at]) keep.Add(S[at]); return S.Where(p => !keep.Contains(p)).ToHashSet();
    }
    void act(Step s) {
        if (s.kind == "object") { foreach (var o in lives.Where(o => o.name == s.name)) if ((o.type >> 12 & 0x1f) is >= 1 and <= 4) { var v = o.sym; v.type = o.type & ~0x1f000L | 0x6000; } return; }
        if (s.kind == "split") { split(m.tu(s.to), s.b == 1); return; }
        if (s.kind == "join") { join(m.tu(s.to)); return; }
        put(s.moved.Select(p => m.tu(p)).ToList(), m.tu(s.to));
    }
    long dope(Tu x) => m.glob(0x10009fd8 + 8 * x.op);
    static bool reads(Tu x, Sy S) => x.instr && x.srcs().Any(o => o.kind == 1 && o.sym == S);
    static bool writes(Tu x, Sy S) => x.instr && x.dsts().Any(o => o.kind == 1 && o.sym == S);
    /// <summary>x = x op y: the target is the first source (opcode property bit 0x40 of 10009fd8, "opeq" in ch13), both the register operand of S</summary>
    bool inplace(Tu x, Sy S) => x.instr && (dope(x) & 0x40) != 0 && x.dst is { no: false, kind: 1 } d && d.sym == S && x.src is { no: false, kind: 1 } a && a.sym == S && (a.fl & 0x80) == 0;
    static Bl blockOf(Tu x) { for (var y = x; !y.no; y = y.prev) if (y.kind == 0x19) return new Bl(x.m, x.m.u32(y.p + 0x28)); return new Bl(x.m, 0); }
    /// <summary>the instructions whose reading of S the value written at `from` reaches (entry: the value S has when the function starts), and the two-operand instructions on the way that carry it on;
    /// over the blocks of the flow graph, a definition that is not a two-operand one ends a way, and so does `cut`</summary>
    (HashSet<long> read, HashSet<long> carry) reach(Tu from, Sy S, bool entry, Tu cut) {
        var R = new HashSet<long>(); var C = new HashSet<long>(); var done = new HashSet<long>(); var work = new Stack<Bl>();
        bool scan(IEnumerable<Tu> L) { foreach (var x in L) { if (!x.instr) continue; if (reads(x, S)) R.Add(x.p); if (writes(x, S)) { if (x != cut && inplace(x, S)) { C.Add(x.p); continue; } return false; } } return true; }
        static IEnumerable<Tu> rest(Tu x, Tu end) { for (var y = x; !y.no && y != end; y = y.next) yield return y; }
        var b0 = blockOf(from); if (b0.no) throw new InvalidOperationException("split: no block");
        if (entry ? scan(b0.list()) : scan(rest(from.next, b0.end))) foreach (var a in b0.to()) work.Push(a.to);
        while (work.Count > 0) { var b = work.Pop(); if (b.no || !done.Add(b.p)) continue; if (scan(b.list())) foreach (var a in b.to()) work.Push(a.to); }
        return (R, C);
    }
    /// <summary>the two-operand chain of chapter 13 around d: `T <- x; T = op T, y; w <- T` (or with an exchangeable opcode `T <- y; T = op T, x`), T a temporary tied by +0x28, x and w variables with register candidates of their own, x read by nobody behind the chain</summary>
    (Tu cin, Tu cout, Tu X, Tu W, bool other)? chain(Tu d) {
        if (d.no || !d.instr || d.op == 0x13b || d.dst is not { no: false, kind: 1 } t || t.sym.cls != 3 || !inplace(d, t.sym)) return null; var T = t.sym;
        Tu prev(Tu x) { for (var y = x.prev; !y.no; y = y.prev) if (y.instr) return y; else if (y.kind is 0x19 or 0x1a) break; return m.tu(0); }
        Tu next(Tu x) { for (var y = x.next; !y.no; y = y.next) if (y.instr) return y; else if (y.kind is 0x19 or 0x1a) break; return m.tu(0); }
        var cin = prev(d); var cout = next(d); if (cin.no || cout.no || cin.op != 0x13b || cout.op != 0x13b) return null;
        bool var(Tu o) => o is { no: false, kind: 1 } && (o.fl & 0x80) == 0 && o.sym.@base == o.sym && o.sym.cls is 4 or 5 && (o.sym.b9 & 2) == 0 && o.phys is { no: false, cls: 2 };
        if (cin.dst is not { no: false, kind: 1 } a || a.sym != T || !a.next.no || !var(cin.src) || cout.src is not { no: false, kind: 1 } b || b.sym != T || !var(cout.dst) || !cout.dst.next.no) return null;
        var X = cin.src; bool other = false;
        if (reach(cin, X.sym, false, cin).read.Count > 0) { if (d.src.next is { no: false, kind: 1 } y && var(y) && (dope(d) & 0x1000) != 0 && y.sym != X.sym && reach(d, y.sym, false, d).read.Count == 0) { other = true; X = y; } else return null; }
        if (cout.dst.sym == X.sym) return null; return (cin, cout, X, cout.dst, other);
    }
    /// <summary>is X written while the value w of register candidate G, written at `from`, is still read later?  NColSubsumption 1009ab40 joins two sides only when neither is written while the other lives (16.16 step 3e, 3f):
    /// over the blocks from `from`, a way carries whether X was written on it, and a read of G on a way where it was is the overlap.  A definition of G that is not in place ends a way (review 8: the test before only
    /// found an instruction that read both)</summary>
    bool overlaps(Tu from, Sy G, Sy X, Tu skip1, Tu skip2) {
        bool readsG(Tu x) => x.instr && x.srcs().Any(o => o.kind == 1 && o.phys == G); bool writesG(Tu x) => x.instr && x.dsts().Any(o => o.kind == 1 && o.phys == G);
        var done = new HashSet<(long, bool)>(); var work = new Stack<(Bl b, bool w)>();
        int scan(IEnumerable<Tu> L, ref bool w) { foreach (var x in L) { if (!x.instr) continue; if (w && readsG(x)) return 1; if (x != skip1 && x != skip2 && writes(x, X)) w = true; if (writesG(x) && !(x.src is { no: false, kind: 1 } a && a.phys == G)) return 2; } return 0; }
        static IEnumerable<Tu> rest(Tu x, Tu end) { for (var y = x; !y.no && y != end; y = y.next) yield return y; }
        var b0 = blockOf(from); if (b0.no) return true; bool w0 = false; int r0 = scan(rest(from.next, b0.end), ref w0); if (r0 == 1) return true; if (r0 == 0) foreach (var a in b0.to()) work.Push((a.to, w0));
        while (work.Count > 0) { var (b, w) = work.Pop(); if (b.no || !done.Add((b.p, w))) continue; bool ww = w; int rr = scan(b.list(), ref ww); if (rr == 1) return true; if (rr == 0) foreach (var a in b.to()) work.Push((a.to, ww)); }
        return false;
    }
    /// <summary>join, the way back of split: `w = x op y` with x dead behind it becomes `x = x op y`, and w's readers read x.  The chain of chapter 13 goes, the instruction works in place, and every operand of w's register candidate
    /// is x's.  Refused when x is read behind the chain, or another definition of x reaches one of w's readers (they would overlap)</summary>
    void join(Tu d) {
        if (chain(d) is not var (cin, cout, Xo, Wo, other)) throw new InvalidOperationException("join: no two-operand chain");
        var X = Xo.sym; var GX = Xo.phys; var W = Wo.sym; var GW = Wo.phys; var L = m.list().ToList();
        foreach (var x in L) if (x.instr) foreach (var o in x.dsts().Concat(x.srcs())) if (o.kind is 1 or 2 && !o.sym.no && (o.sym.@base == X && (o.sym != X || o.kind == 2 || o.phys != GX) || o.sym.@base == W && (o.sym != W || o.kind == 2)) || o.kind is 5 or 6 && !o.msym.no && (o.msym.@base == X || o.msym.@base == W)) throw new InvalidOperationException("join: parts of a variable or its home");
        if (overlaps(cout, GW, X, cin, d)) throw new InvalidOperationException("join: x is written while w lives");
        Tu held(Tu o, Sy g) { m.w32(o.p + 0x28, g.p); return o; }
        var Y = other ? cin.src : d.src.next; held(d.dst, GX).sym = X; held(d.src, GX).sym = X; if (other) { d.src.next.sym = Y.sym; held(d.src.next, Y.phys); }
        Schedule.unlink(cin); Schedule.unlink(cout);
        foreach (var x in m.list()) if (x.instr) foreach (var o in x.dsts().Concat(x.srcs())) if (o.kind == 1 && o.phys == GW) { o.sym = X; held(o, GX); }
    }
    /// <summary>the split step on its own, for probes</summary>
    public static void splitAt(Mem m, Tu d, bool other) => new ColorWhy(m, _ => null).split(d, other);
    public static void joinAt(Mem m, Tu d) => new ColorWhy(m, _ => null).join(d);
    bool chained(Tu x) { try { return chain(x) is not null; } catch (Exception e) when (e is InvalidOperationException or MemoryError or KeyNotFoundException) { return false; } }
    public static bool joinable(Mem m, Tu d) => new ColorWhy(m, _ => null).chain(d) is not null;
    /// <summary>split: `x = x op y` becomes `w = x op y` with a variable w of its own, and the readers that only this definition of x reaches read w.  From the text `w = x op y` chapter 13 makes the two-operand
    /// form `T <- x; T = op T, y; w <- T` (ch13 13.x rule 3: LoMdGetOpeqPairs; with an exchangeable opcode, property bit 0x1000, the source that the optimizer put first is copied: b = 1 the other one);
    /// the three operands of T are one chain by their tie +0x28 (NColor 10066390 step 3, ch16 16.2).  NColSubsumption 1009ab40 joins the copies again when neither side is written while the other lives (16.16);
    /// the joined lifetime keeps the index of the survivor w (16.16 step 4), and a joined copy keeps its number as 0x577: both change the order of 16.30.  Probes runs/low/claude/leafold/s1.cpp, s2.cpp</summary>
    void split(Tu d, bool other) {
        if (d.no || !d.instr || d.op == 0x13b || !inplace(d, d.dst.sym)) throw new InvalidOperationException("split: no two-operand instruction");
        var S = d.dst.sym; var B = S.@base; if (B != S || B.cls is not (4 or 5) || (B.b9 & 2) != 0) throw new InvalidOperationException("split: not a variable in a register");
        var L = m.list().ToList();
        foreach (var x in L) if (x.instr) foreach (var o in x.dsts().Concat(x.srcs())) if (o.kind is 1 or 2 && !o.sym.no && o.sym.@base == B && (o.sym != S || o.kind == 2 || !o.phys.no && o.phys.cls != 2) || o.kind is 5 or 6 && !o.msym.no && o.msym.@base == B) throw new InvalidOperationException("split: parts of the variable or its home");
        var (R, C) = reach(d, S, false, d); if (R.Count == 0) throw new InvalidOperationException("split: nobody reads the value");
        var entryBlock = L.FirstOrDefault(x => x.kind == 0x19) ?? m.tu(0);
        foreach (var O in L.Where(x => x != d && !C.Contains(x.p) && writes(x, S)).Select(x => reach(x, S, false, d).read).Append(reach(entryBlock, S, true, d).read)) if (O.Overlaps(R)) throw new InvalidOperationException("split: readers that another definition reaches too");
        var Y = d.src.next; if (other && ((dope(d) & 0x1000) == 0 || Y.no || Y.kind != 1 || (Y.fl & 0x80) != 0 || Y.sym == S || Y.phys.no || Y.phys.cls != 2)) throw new InvalidOperationException("split: no other source to copy");
        var G = d.dst.phys; if (G.no || G.cls != 2) throw new InvalidOperationException("split: the variable is no register candidate");
        long ty = d.dst.type; var T = m.temp(S.type); var W = m.fresh(4); W.type = S.type; W.size = S.size; W.@base = W; W.off = 0; W.align = S.align; W.b9 = S.b9 & ~2L; W.ba = S.ba; W.bb = S.bb; if (B.cls == 4) m.w32(W.p + 4, m.u32(S.p + 4)); var GW = Grg.register(W);
        Tu tied(Tu o) { o.sym = T; m.w32(o.p + 0x28, T.p); return o; }
        Tu held(Tu o, Sy g) { m.w32(o.p + 0x28, g.p); return o; }
        var cin = m.ins(0x13b, ty, tied(m.reg(ty, T)), d, other ? held(m.reg(Y.type, Y.sym), Y.phys) : held(m.reg(ty, S), G)); cin.line = d.line; T.def = cin;
        tied(d.dst); tied(d.src); if (other) { Y.sym = S; held(Y, G); }
        var cout = m.ins(0x13b, ty, held(m.reg(ty, W), GW), d.next, tied(m.reg(ty, T))); cout.line = d.line;
        foreach (long p in R) foreach (var o in m.tu(p).srcs()) if (o.kind == 1 && o.sym == S) { o.sym = W; held(o, GW); }
        foreach (long p in C) foreach (var o in m.tu(p).dsts()) if (o.kind == 1 && o.sym == S) { o.sym = W; held(o, GW); }
    }
    static bool tellable(string g) => g is not ("?" or "many");
    State judged(List<Step> steps, List<One> Q, List<long> F) { var s = new State { steps = steps }; foreach (var o in Q) if (goals.GetValueOrDefault(o.no, "?") is var g && tellable(g) && g != o.got) { s.bad++; s.off += (int)o.seen; } s.order = disorder(F); s.key = $"{s.off} {s.order} " + string.Join(",", Q.Where(o => goals.GetValueOrDefault(o.no, "?") is var g && tellable(g) && g != o.got).Select(o => o.no + o.got)); return s; }
    /// <summary>the best sets of steps, the nearest first</summary>
    public void solve(Func<List<(long line, string from)>, List<long>, string> named, double seconds, int width = 4, int depth = 8) {
        var clock = System.Diagnostics.Stopwatch.StartNew(); bool over() => clock.Elapsed.TotalSeconds > seconds; namer = named; var L = trial(null, true, out bool same); lives = L; if (!same) { left = "not the same instructions"; return; } place = places!(finished); start = judged([], L, finished); full = L.Sum(o => (int)o.seen);
        if (start.cost == 0) { left = "right already"; return; } var beam = new List<State> { start }; var been = new HashSet<string> { start.key }; int top = start.cost;
        for (int go = 0; go < depth && beam.Count > 0 && !over() && top > 0; go++) {
            var next = new List<State>(); foreach (var b in beam) {
                if (over()) break; m.enter(); try {
                    foreach (var s in b.steps) act(s); var Q = trial(null, true, out _); var F = finished.ToList(); var T = tuple; foreach (var (st, n) in candidates(b, Q, F, T).ToList()) {
                        if (over()) break; tried++; m.enter(); try { act(st); var R = trial(null, true, out _); var x = judged([.. b.steps, st], R, finished); if (x.cost < b.cost && been.Add(x.key)) next.Add(x); } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException) { } finally { m.leave(); }
                    }
                } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException) { } finally { m.leave(); }
            }
            beam = next.OrderBy(x => x.cost).ThenBy(x => x.steps.Count).Take(width).ToList(); found.AddRange(next.OrderBy(x => x.cost).Take(40)); if (beam.Count > 0) top = Math.Min(top, beam[0].cost);
        }
        found = found.OrderBy(x => x.cost).ThenBy(x => x.steps.Count).ToList(); spent = clock.Elapsed.TotalSeconds; left = found.Count == 0 ? "open" : found[0].cost == 0 ? "solved" : "nearer";
    }
    /// <summary>split and join at the two-operand definitions of these values (each place tested on its own: a place the tests cannot read is left out)</summary>
    List<(Step s, int n)> regrouped(State b, HashSet<One> near, Dictionary<long, long> T) {
        var R = new List<(Step, int)>(); var cut = b.steps.Where(s => s.kind is "split" or "join").Select(s => s.to).ToHashSet();
        foreach (var o in near) for (long t = o.first; t <= o.last; t++) {
            if (!T.TryGetValue(t, out long p) || cut.Contains(p)) continue;
            try {
                var x = m.tu(p); if (!x.instr || !o.lines.Contains(x.line)) continue;
                if (x.op is not (0x13b or 3) && !x.src.no && x.src.next is { no: false, kind: 1 } && x.dst is { no: false, kind: 1 } xd && inplace(x, xd.sym)) { cut.Add(p); R.Add((new Step("split", x.line, 0, "") { to = p }, 0)); if ((dope(x) & 0x1000) != 0) R.Add((new Step("split", x.line, 1, "") { to = p }, 0)); }
                else if (chain(x) is not null) { cut.Add(p); R.Add((new Step("join", x.line, 0, "") { to = p }, 0)); }
            } catch (Exception e) when (e is InvalidOperationException or MemoryError or KeyNotFoundException or NotImplementedException) { }
        }
        return R;
    }
    /// <summary>the steps worth trying in this state: they touch a value with a wrong register, one that competes with it, or an instruction at a wrong place</summary>
    IEnumerable<(Step s, int n)> candidates(State b, List<One> Q, List<long> F, Dictionary<long, long> T) {
        string goal(One o) => goals.GetValueOrDefault(o.no, "?"); var bad = Q.Where(o => tellable(goal(o)) && goal(o) != o.got).ToList(); var near = new HashSet<One>(bad); foreach (var x in bad) foreach (var y in Q) if (y != x && (goal(y) == x.got || y.got == goal(x)) && y.first <= x.last + 16 && x.first <= y.last + 16) near.Add(y);
        var had = b.steps.Where(s => s.kind == "object").Select(s => s.name).ToHashSet(); foreach (string v in near.Select(o => o.name).Where(v => v != "" && !had.Contains(v)).Distinct()) if (Q.Where(o => o.name == v).All(o => (o.type >> 12 & 0x1f) is >= 1 and <= 4)) yield return (new Step("object", 0, 0, v), 0);
        // one variable or two: a two-operand definition of such a value gets a variable of its own (split).  Not for add: from `w = v + x` the compiler makes a lea (AddrModes 10062620, 12.6; probe leafold/s1.cpp),
        // and only with a register as second source (constants: not verified in the code)
        if (SPLIT) foreach (var c in regrouped(b, near, T)) yield return c;
        // the ends of these values' lives and the instructions out of order: a move has to pass one of them
        var hot = strays(F); foreach (var o in near) { foreach (long t in o.life.SelectMany(q => q).Concat([o.first, o.last])) if (T.TryGetValue(t, out long p)) hot.Add(p); }
        foreach (var (A, to, what) in shifts(12).ToList()) {
            var a = A[0]; long n = 0; bool touches = A.Any(x => hot.Contains(x.p)); bool behind = what.Contains("behind"); var other = behind ? to.prev : to; if (!touches) for (var y = behind ? A[^1].next : to; n++ < 60 && !y.no && y.p != (behind ? to.p : a.p); y = y.next) if (hot.Contains(y.p)) { touches = true; break; } if (!touches) continue;
            var w = what.Split(' '); yield return (new Step(behind ? "behind" : "before", long.Parse(w[1]), long.Parse(w[3]), "") { moved = A.Select(x => x.p).ToList(), to = to.p }, 1);
        }
    }
}
