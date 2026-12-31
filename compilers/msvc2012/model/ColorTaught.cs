using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Every decision of the register allocator judged on its own.  NColor 10066390 gives registers one value after the other, and one wrong register changes what is free for all that follow.  Here every value gets the register of the machine code
/// as soon as the model has said which one it would take: so the next decision is asked under the conditions the compiler had when it made the machine code, and what differs is a wrong decision and not the consequence of one</summary>
public sealed partial class ColorWhy {
    /// <summary>one wrong decision: the value, the instructions it appears in, the register the model takes, the one of the machine code; why: "taken" the right one is not free (two values live at the same time that do not in the source),
    /// "other" it is free, but another one is preferred (order of the values, a wish), "mixed" the machine code has several registers for it</summary>
    public sealed record Wrong(long no, string name, List<long> lines, string got, string goal, string why, int seen, double gap = 1) { public List<Turn> turns = []; }
    /// <summary>from this line on the machine code has the value in another register; other: the variable of ours that has that register there, or empty; lines: the lines up to the next turn that use the value</summary>
    public sealed record Turn(long line, string register, string other, List<long> lines);
    List<Turn> turned = [];
    public List<Wrong> wrongs = []; public int decisions;
    readonly Dictionary<(long, long), string> goalat = [];
    /// <summary>the register an instruction's operand has in the machine code, from the run whose finished code was compared</summary>
    void learn(List<One> L, Dictionary<long, long> T, Dictionary<long, Dictionary<string, string>> pairs) {
        foreach (var o in L) { bool all = true, any = false; foreach (var p in o.parts) foreach (long t in p.at) if (T.TryGetValue(t, out long x) && pairs.TryGetValue(x, out var d) && rcrun.seat(d, p.got, o.writes.Contains(t) && !o.reads.Contains(t), out var w) && w != "") { goalat[(o.no, t)] = w; any = true; if (w != p.got) all = false; } if (any && all) fits.Add(o.no); }
    }
    /// <summary>the values that have the registers of the machine code at every instruction already when nothing is taught.  The allocator asks for a register for a whole live range first and divides it afterwards (NColSplitRegion 10222880):
    /// the machine code then has several registers for the range, and that is no wrong decision when the model ends with the same ones</summary>
    readonly HashSet<long> fits = [];
    public void taught(Func<List<(long line, string from)>, List<long>, string>? named) {
        namer = named; Dictionary<long, Dictionary<string, string>>? P = null; var ask = compare; keepPairs = d => P = d; m.enter(); try { double t0 = time(); var order = NColor.front(m); took[0] += time() - t0; var L = trial(null, true, out bool same, order); keepPairs = null; lives = L; if (!same || P is null) { left = "not the same instructions"; return; } t0 = time(); learn(L, tuple, P); decide(L, [.. order.Select(l => new Life(m, l.p))]); took[4] += time() - t0; } finally { keepPairs = null; m.leave(); } left = "asked";
    }
    /// <summary>seconds in front of the decisions, in them, behind the allocator, in the comparison, in the taught run</summary>
    internal static readonly double[] took = new double[5];
    void decide(List<One> L, List<Life> order) {
        var name1 = L.ToDictionary(o => o.no); m.enter(); var old = NColor.look; try {
            bool strayed = false; NColor.look = new() { teach = (l, R, r, free) => {
                var G = R.defs.Concat(R.uses).Distinct().Select(t => goalat.GetValueOrDefault((l.no, t), "")).Where(g => g != "").Distinct().ToList(); if (G.Count == 0) return r; decisions++; string got = name(r); if (G.Count == 1 && G[0] == got || fits.Contains(l.no) && (!strayed || G.Count > 1)) return r;
                var o = name1.GetValueOrDefault(l.no); void add(string goal, string why, double gap = 1) => wrongs.Add(new(l.no, o?.name ?? "", o?.lines ?? [], got, goal, why, R.defs.Count + R.uses.Count, gap) { turns = why.StartsWith("mixed") ? turned : [] }); if (G.Count > 1) { add(string.Join("+", G.Order()), "mixed" + turns(l, R)); return r; }
                var want = Pick.order(l.sym).Where(id => id != 0).Select(id => NColMdPerFuncInit.register(m, id)).FirstOrDefault(q => name(q) == G[0]); if (want.no) { add(G[0], "other class"); return r; } if (!free(want)) { string h = holding(l, G[0], out double g1); add(G[0], "taken" + h, g1); return r; } string w = rival(l, got, out double g2); add(G[0], "other" + w, g2); strayed = true; return want;
            } }; NColor.rest(m, order, true);
        } finally { NColor.look = old; m.leave(); }
    }
    Action<Dictionary<long, Dictionary<string, string>>>? keepPairs;
    /// <summary>Why the machine code did not take the free register that ours takes: a value that lives at the same time and has that register there, but is handled after this one in ours ("order": class and priority of both), or none ("alone").
    /// gap (0 to 1): how far the decision is from turning over: the difference of the two priorities against their size, the instructions that two lives lie apart or overlap; 1 where nothing gradual decides</summary>
    string rival(Life l, string got, out double gap) {
        gap = 1; int i = lives.FindIndex(o => o.no == l.no); if (i < 0) return "[?]"; var a = lives[i]; var R = lives.Skip(i + 1).Where(o => o.goal == got && meet(o.life, a.life)).ToList(); if (R.Count == 0) { var N = lives.Where(o => o != a && o.goal == got).Select(o => (o, d: Math.Min(Math.Abs(o.first - a.last), Math.Abs(a.first - o.last)))).OrderBy(q => q.d).ToList(); if (N.Count > 0) gap = Math.Min(1, N[0].d / 48.0); return N.Count == 0 ? "[alone]" : $"[alone near {N[0].d}]"; }
        var y = R[0]; if (classof(a) == classof(y)) gap = Math.Min(1, 4.0 * Math.Abs(a.prio - y.prio) / (Math.Abs(a.prio) + Math.Abs(y.prio) + 1.0)); return $"[order {kindof(a)} {a.prio} {kindof(y)} {y.prio} {(y.name != "" ? y.name : "@" + y.lines.FirstOrDefault())}]"; string kindof(One o) => (o.cls == 0 ? "b" : "g") + (o.type >> 12 & 0x1f).ToString("x"); string classof(One o) => (o.cls == 0 ? "b" : "g") + ((o.type >> 12 & 0x1f) is >= 1 and <= 4 ? "i" : (o.type >> 12 & 0x1f).ToString("x"));
    }
    /// <summary>the wanted register is used by an instruction itself (argument, result, what a call destroys) while the value lives: by how many instructions the life would have to be shorter, at its end or at its start, to be free of it</summary>
    int fixedin(Life l, One a, string goal) {
        long lo = a.life.Min(p => p[0]), hi = a.life.Max(p => p[1]); var P = new List<long>(); for (long t = lo; t <= hi; t++) {
            if (t < 1 || t >= m.T(0xf67c)) continue; var x = Life.at(m, t); if (x.no || !x.instr) continue; bool hit = false;
            foreach (var o in x.dsts().Concat(x.srcs())) { if (o.kind == 1 && !o.phys.no && o.phys.cls != 2 && name(o.phys) == goal) hit = true; else if (o.kind == 0xa) foreach (long r in m.members(m.u32(o.p + 0x24))) if (name(m.sy(m.T(0x113f4) + r * 100)) == goal) { hit = true; break; } if (hit) break; }
            if (hit && a.life.Any(p => p[0] <= t && t <= p[1])) P.Add(t);
        }
        return P.Count == 0 ? 0 : (int)Math.Min(hi - P[0] + 1, P[^1] - lo + 1);
    }
    /// <summary>who has the wanted register while this value lives, and by how many instructions the two meet</summary>
    string holding(Life l, string goal, out double gap) { gap = 1;
        var a = lives.FirstOrDefault(o => o.no == l.no); if (a is null) return "[?]"; var H = lives.Where(o => o != a && o.goal == goal && meet(o.life, a.life)).ToList(); if (H.Count == 0) { int d = fixedin(l, a, goal); if (d > 0) gap = Math.Min(1, d / 48.0); if (d == 0 && lives.FirstOrDefault(o => o != a && o.goal is "many" or "?" && o.got.Split('+').Contains(goal) && meet(o.life, a.life)) is { } z) { gap = 0; return $"[follows {(z.name != "" ? z.name : "@" + z.lines.FirstOrDefault())} {z.goal}]"; } return $"[fixed by {d}]"; }
        var y = H[0]; long over = a.life.Sum(p => y.life.Sum(q => Math.Max(0, Math.Min(p[1], q[1]) - Math.Max(p[0], q[0])))); gap = Math.Min(1, over / 48.0); return $"[meets {over} of {a.life.Sum(p => p[1] - p[0])} and {y.life.Sum(p => p[1] - p[0])} {(y.name != "" ? y.name : "@" + y.lines.FirstOrDefault())}]";
    }
    /// <summary>which other value of ours has the register the machine code uses for this one at instruction t: one that lives there ("="), one that ended before ("&lt;"), one that begins later ("&gt;"), none ("+")</summary>
    string holder(Life l, long t, string g) {
        (long no, long a, long b)? at = null, was = null, next = null; foreach (var G in goalat.Where(q => q.Key.Item1 != l.no && q.Value == g).GroupBy(q => q.Key.Item1)) {
            long a = G.Min(q => q.Key.Item2), b = G.Max(q => q.Key.Item2); if (a <= t && t <= b) { if (at is null || b - a < at.Value.b - at.Value.a) at = (G.Key, a, b); } else if (b < t) { if (was is null || b > was.Value.b) was = (G.Key, a, b); } else if (next is null || a < next.Value.a) next = (G.Key, a, b);
        }
        return at is { } x ? "=" + say(x.no) : was is { } y ? "<" + say(y.no) : next is { } z ? ">" + say(z.no) : "+"; string say(long n) => lives.FirstOrDefault(o => o.no == n) is { } o ? o.name != "" ? o.name : "@" + o.lines.FirstOrDefault() : "?";
    }
    /// <summary>where one value of ours changes its register in the machine code: "side" at an instruction that works on its first operand, where the machine code goes on in the register of the other one (a + b against b + a); "copy" anywhere else</summary>
    string turns(Life l, Region R) {
        var o = new List<string>(); string was = ""; turned = []; foreach (long t in R.defs.Concat(R.uses).Distinct().Order()) {
            if (!goalat.TryGetValue((l.no, t), out var g)) continue; if (was != "" && g != was) { var x = Life.at(m, t); string k = "copy"; foreach (var q in x.srcs()) if (q.kind == 1 && q.phys.no && !q.sym.no && Life.of(q) is var z && z.no != l.no && goalat.GetValueOrDefault((z.no, t)) == was) k = "side"; o.Add($"{k}:{x.op:x}{(x.kind is 0x11 or 0x13 ? "j" : "")}{holder(l, t, g)}"); string h = holder(l, t, g); turned.Add(new(x.line, g, h.StartsWith("=") && h.Length > 1 && h[1] is 'v' or 'a' ? h[1..] : "", [])); } if (turned.Count > 0) turned[^1].lines.Add(Life.at(m, t).line); was = g;
        }
        return "[" + string.Join(",", o) + "]";
    }
}
