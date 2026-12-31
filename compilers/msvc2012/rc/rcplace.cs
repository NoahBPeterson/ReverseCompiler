using System; using System.Linq; using System.Collections.Generic;

/// <summary>Level 1 of the way back, place by place.  The text's machine code and the program's are paired by what they calculate (rcrun.partners); what is left over, and every value that is cut differently (rcrun.cuts), is one place that was decided in front of the register allocator (NColor 10066390).
/// Registers, the frame and the order do not count.  So a right change removes its place and touches no other one: changes of different places are judged each for itself and written in together.  From the bytes alone</summary>
public static partial class rcplace {
    static readonly bool SAY = env("RC_PLACESAY") == "1", DEEP = env("RC_PLACEDEEP") != "0", FRAMES = env("RC_PLACEFRAMES") != "0", LAZY = env("RC_PLACELAZY") != "0"; static readonly int DEPTH = (int)int64(env("RC_PLACEDEPTH") ?? "3"), WIDTH = (int)int64(env("RC_PLACEWIDTH") ?? "4");
    public sealed class State { public Dictionary<string, int> cuts = []; public long rows; public int all, elsewhere, frame; public ulong code; public bool? sound; }
    public sealed class Work(long va, long size, Lst<string> fl, string first) {
        public readonly rcrun.Against ask = new(va, size, first); public readonly Dictionary<string, State?> known = []; public int n, again; readonly Dictionary<ulong, State?> seen = []; public readonly System.Diagnostics.Stopwatch cl = new(), run = new(), list = new();
        /// <summary>a text judged already whose bytes are the wanted ones; the walk may have had no time left to take it</summary>
        /// <summary>does the text still do what the program does (rcrun.Against.keeps: the seeds in which the first text did)?  Asked before a text is taken; one that does not is judged no more</summary>
        public bool sound(string t) {
            if (known.GetValueOrDefault(t) is not { } k) return false; if (k.rows == 0) return true; if (k.sound is { } b) return b; if (!begun) { begun = true; if (rcbatch.run([(0L, first, va, size)], fl)[0L] is { obj: not null } r0) ask.begin(r0.obj, r0.name!); }
            bool s = rcbatch.run([(0L, t, va, size)], fl)[0L] is { obj: not null } r && ask.keeps(r.obj, r.name!); k.sound = s; if (!s) { known[t] = null; refused++; } return s;
        }
        bool begun; public int refused;
        public string? exact() => known.FirstOrDefault(q => q.Value is { rows: 0 }).Key;
        public void judge(IEnumerable<string> T) {
            foreach (var part in T.Where(t => !known.ContainsKey(t)).Distinct().ToList().Chunk(80)) {
                foreach (string t in part) known[t] = null; cl.Start(); var R = rcbatch.run(new(part.Select((t, i) => ((Val)(long)i, t, va, size))), fl); cl.Stop(); n += part.Length; run.Start();
                for (int i = 0; i < part.Length; i++) if (R.TryGet((long)i, out var r) && r is not null && r.obj is not null && rcread.dist(r) < 1 << 20) {
                    ulong own = same(r.obj, r.name!); if (seen.TryGetValue(own, out var old)) { known[part[i]] = old; again++; continue; } if (ask.cuts(r.obj, r.name!) is not { } C) { seen[own] = null; continue; } var s = new State { rows = rcread.dist(r), elsewhere = ask.elsewhere, code = hash(r.O!), frame = misplaced(r)?.wrong ?? 0 }; if (s.rows > 0) foreach (var c in C) s.cuts[c.id] = s.cuts.GetValueOrDefault(c.id) + c.weight; s.all = s.cuts.Values.Sum(); known[part[i]] = seen[own] = s; }
                run.Stop();
            }
        }
    }
    /// <summary>machine code with what it refers to: the same code has the same places</summary>
    static ulong same(rccoff.Obj o, string name) { ulong h = 11; if (rcprint.codebytes(o, name) is not { } c) return 0; unchecked { foreach (byte b in c.code.b) h = (h ^ b) * 0x100000001b3; foreach (var q in c.rel) { h = (h ^ (ulong)q.o ^ (ulong)q.add) * 0x100000001b3; foreach (char k in q.y.at.IsStr ? (string)q.y.at : ((long)q.y.at).ToString()) h = (h ^ k) * 0x100000001b3; } } return h; }
    static ulong hash(Lst<rccmp.GI> O) { ulong h = 7; unchecked { foreach (var g in O) { foreach (char c in g.mn) h = h * 131 + c; foreach (char c in g.key) h = h * 131 + c; } } return h; }
    /// <summary>one change that was written in, and the others that removed the same places: which of them the source has only the registers, the frame and the order can tell</summary>
    public sealed record Chosen(string name, Alt f, List<(string name, Alt f)> others);
    /// <summary>what ended with an error, by place and kind: a question without an answer must not look like one that found nothing.  Stands at the end of the log of a function</summary>
    static readonly SortedDictionary<string, int> lost = []; internal static void missed(string where, Exception e) { string k = where + " " + errname(e); lost[k] = lost.GetValueOrDefault(k) + 1; if (SAY) print($"  lost: {where}: {errname(e)}: {e.Message.Cut(0, 160)}"); } static string losses() => "lost: " + string.Join(", ", lost.Select(q => $"{q.Key} {q.Value}"));
    internal static Src? apply(Src s, IEnumerable<Alt> F) { foreach (var f in F) { Src? v; try { v = f(s); } catch (Exception e) when (e is not SystemExit) { missed("step", e); return null; } if (v is null) return null; s = v; } return s; }
    /// <summary>a step by the lines it takes out and puts in: the same step in the next round's text.  One that did nothing at any place waits until nothing else helps; then all are asked once more</summary>
    static Func<string, string> differs(string at) {
        var H = new Dictionary<string, int>(); foreach (var l in at.Split('\n')) H[l] = H.GetValueOrDefault(l) + 1; if (!LAZY) return _ => "";
        return t => { var D = new Dictionary<string, int>(); var b = new System.Text.StringBuilder(); foreach (var l in t.Split('\n')) { int n = D[l] = D.GetValueOrDefault(l) + 1; if (n > H.GetValueOrDefault(l)) b.Append('+').Append(l).Append('\n'); } foreach (var (l, n) in H) for (int k = D.GetValueOrDefault(l); k < n; k++) b.Append('-').Append(l).Append('\n'); return b.ToString(); };
    }
    /// <summary>places a change removes, and places it makes</summary>
    static (int gone, int made) change(State a, State b) { int g = 0, m = 0; foreach (var (k, n) in a.cuts) g += Math.Max(0, n - b.cuts.GetValueOrDefault(k)); foreach (var (k, n) in b.cuts) m += Math.Max(0, n - a.cuts.GetValueOrDefault(k)); return (g, m); }
    /// <summary>the text the walk begins with: the first text, and the lifter's own open choices tried against the bytes (rcread.lifted; among them the ways to cut the local area, StackPack::StackPacking 10091a70 backwards); the one with the fewest wrong calculations, then the fewest differing rows.  RC_BEGIN=0: always the first text; RC_BEGINSECS: seconds for the choices (60)</summary>
    /// <summary>RC_SETTLEMAX: level 2 is only asked when at most this many wrong calculations are left (4): registers and order of a wrong calculation say nothing about the source</summary>
    static readonly int SETTLEMAX = env("RC_SETTLEMAX") is { Length: > 0 } sm ? int.Parse(sm) : 4;
    /// <summary>RC_EVERY=0: level 1 never asks steps away from the wrong calculations</summary>
    static readonly bool EVERY = env("RC_EVERY") != "0";
    /// <summary>RC_SETTLE=1: level 2 judged by lines (settle) instead of by the allocator (registers)</summary>
    static readonly bool SETTLE = env("RC_SETTLE") == "1";
    static readonly double BEGINSECS = env("RC_BEGINSECS") is { Length: > 0 } bs ? double.Parse(bs, System.Globalization.CultureInfo.InvariantCulture) : 60;
    public static string begin(string addr, long va, long size, Lst<string> fl) {
        string t = rcread.start(addr); if (env("RC_BEGIN") == "0") return t; var L = new List<(long r, string t)>(); try { L.AddRange(rcread.lifted(addr, 4, BEGINSECS).Item1.Select(v => (v.r, v.t))); } catch (Exception e) when (e is not SystemExit) { missed("open choices", e); return t; } if (L.Count == 0 || L[0].r >= 1 << 20) return t;
        var W = new Work(va, size, fl, t); var T = new List<string> { t }; T.AddRange(L.Where(v => v.r <= L[0].r * 1.5 + 6).Select(v => new Src(v.t).text()).Distinct().Take(16)); W.judge(T); if (T.Where(x => W.known[x] is not null).OrderBy(x => W.known[x]!.all).ThenBy(x => W.known[x]!.rows).FirstOrDefault() is not { } b) return t;
        // frame variables that hold several objects of the source, divided where neither the frame nor the lines get worse (rcplace.parts.cs)
        if (DIVIDED && W.known[b]!.rows > 0) try { if (divided(new Src(b), va, size, fl, true) is { } d) { string u = d.s.text(); W.judge([u]); if (W.known[u] is { } k && k.all <= W.known[b]!.all && W.sound(u)) return u; } } catch (Exception e) when (e is not SystemExit) { missed("division", e); }
        return b;
    }
    public static (Src s, State? first, State? last, List<string> log, int n) solve(Src s, long va, long size, Lst<string> fl, double secs, double more = 0) {
        var clock = System.Diagnostics.Stopwatch.StartNew(); double until = secs; bool over() => clock.Elapsed.TotalSeconds > until; string at = s.text(); lost.Clear(); var W = new Work(va, size, fl, at); W.judge([at]); var log = new List<string>(); if (W.known[at] is not { } S0) return (s, null, null, log, W.n); var S = S0; var start = s; var way = new List<Chosen>(); var idle = new HashSet<string>(); var quiet = new HashSet<string>();
        // review 6: keep level 2's text only when it is not worse (the comment stood inside the line and hid the RC_SETTLE branch behind it: review 7)
        structure(); if (more > 0 && S.all <= SETTLEMAX && !SETTLE) { if (S.rows > 0) { var (u, z, l) = registers(s, va, size, fl, more); if (z.all < S.all || z.all == S.all && z.rows <= S.rows) (s, at, S) = (u, u.text(), z); else l.Add("level 2 ended worse than its input: input kept"); log.AddRange(l); } } else if (more > 0 && S.all <= SETTLEMAX) for (int turn = 0; turn < 6 && S.rows > 0; turn++) { double left = secs + more - clock.Elapsed.TotalSeconds; if (turn > 0 && left < 5) break; int was = S.all; long rows = S.rows; settle(Math.Max(left, turn == 0 ? more / 2 : 0)); if (S.all == 0 || S.all == was && S.rows == rows) break; until = secs + more; int then = S.all; structure(); if (S.all == then) break; }
        if (SAY) print($"{W.n} texts ({W.again} with a code met before): compiler {W.cl.Elapsed.TotalSeconds:0.0} s, runs {W.run.Elapsed.TotalSeconds:0.0} s, lists of steps {W.list.Elapsed.TotalSeconds:0.0} s");
        if (W.refused > 0) log.Add($"{W.refused} texts refused: they calculate something else"); if (lost.Count > 0) log.Add(losses()); if (S.rows > 0 && W.exact() is { } hit) { log.Add("exact among the texts judged"); return (new Src(hit), S0, W.known[hit]!, log, W.n); }
        return (s, S0, S, log, W.n);

        // Level 1: the calculations.  Level 2 may take a place away too (order, frame), then this one gets another turn
        // the steps at the lines and variables of the wrong calculations first; when none of them helps every step there is, once: the type of a parameter, the width of the result, one form for all floats belong to no line of the place (scripts/filterloss.cs)
        void structure() { bool inlined = false, full = false, every = false; for (int round = 0; round < 30 && S.all > 0 && !over(); round++) try {
            W.list.Start(); var T = rcread.places(s, va, size, fl, W.ask, every, inlined); W.list.Stop(); var key = differs(at); var U = full ? T : T.Where(t => !idle.Contains(key(t.text))).ToList(); foreach (var part in U.Chunk(240)) { if (over()) break; W.judge(part.Select(t => t.text)); }
            foreach (var t in U) if (W.known.TryGetValue(t.text, out var kq) && (kq is null || change(S, kq).gone == 0)) idle.Add(key(t.text)); if (!LAZY) idle.Clear();
            var H = T.DistinctBy(t => t.name).Where(t => W.known.GetValueOrDefault(t.text) is not null).Select(t => (t, c: change(S, W.known[t.text]!))).Where(q => q.c.gone > q.c.made).OrderBy(q => q.c.made > 0).ThenByDescending(q => q.c.gone - q.c.made).ThenBy(q => Math.Abs(q.t.text.Length - at.Length)).ToList();
            if (SAY) { print($"round {round}: {S.all} places, {S.rows} rows; {T.Count} steps, {U.Count} asked, {H.Count(q => q.c.made == 0)} remove places and make none, {H.Count(q => q.c.made > 0)} remove more than they make; {clock.Elapsed.TotalSeconds:0} s"); foreach (var q in H.Take(8)) print($"    -{q.c.gone} +{q.c.made} rows {W.known[q.t.text]!.rows}: {q.t.name}"); }
            if (H.Count == 0) { if (!full && !every && U.Count < T.Count) { full = true; continue; } if (!inlined) { inlined = true; continue; } if (!every && EVERY) { (every, full) = (true, false); continue; } if (!DEEP) break; H = deeper(T); if (H.Count == 0) break; } inlined = full = every = false; bool any = false; var L = H.Select(q => (q.t.name, q.t.f)).ToList(); var gone = H.ToDictionary(q => q.t.name, q => string.Join(" ", S.cuts.Where(c => W.known[q.t.text]!.cuts.GetValueOrDefault(c.Key) < c.Value).Select(c => c.Key).Order()), StringComparer.Ordinal);
            List<(string name, Alt f)> alike(string name) => H.Where(q => q.t.name != name && q.c.made == 0 && gone[q.t.name] == gone.GetValueOrDefault(name)).DistinctBy(q => W.known[q.t.text]!.code).Take(12).Select(q => (q.t.name, q.t.f)).ToList(); void took(IEnumerable<(string name, Alt f)> P) { foreach (var (name, f) in P) { log.Add(name); way.Add(new(name, f, alike(name))); } }
            // all of them in one text, one after the other; a change stays when the text then has fewer places than before it.  What only helped because of a place that is gone by now falls out here
            for (int wave = 0; wave < 3 && L.Count > 0 && !over(); wave++) {
                var P = new List<(string name, Alt f, Src s, string t)>(); var u = s; string ut = at; foreach (var (name, f) in L.Take(60)) { Src? v; try { v = f(u); } catch (Exception e) when (e is not SystemExit) { missed("step", e); continue; } if (v is null || v.text() is var vt && vt == ut) continue; (u, ut) = (v, v.text()); P.Add((name, f, u, ut)); }
                W.judge(P.Select(p => p.t)); var good = new List<(string, Alt)>(); int d = S.all; int best = -1; for (int i = 0; i < P.Count; i++) { int e = W.known[P[i].t]?.all ?? 1 << 20; if (e < d) good.Add((P[i].name, P[i].f)); d = e; if (e < (best < 0 ? S.all : W.known[P[best].t]!.all)) best = i; }
                if (good.Count == L.Count || wave == 2 || good.Count == 0) { if (best >= 0 && W.sound(P[best].t)) { (s, at) = (P[best].s, P[best].t); S = W.known[at]!; took(P.Take(best + 1).Select(p => (p.name, p.f))); any = true; } break; }
                if (best >= 0 && best == P.Count - 1 && good.Count == P.Count && W.sound(P[best].t)) { (s, at) = (P[best].s, P[best].t); S = W.known[at]!; took(P.Select(p => (p.name, p.f))); any = true; break; } L = good;
            }
            if (!any) { var q = H[0]; if (!W.sound(q.t.text)) continue; Src? v = q.t.f(s); if (v is null) break; (s, at) = (v, q.t.text); S = W.known[at]!; took([(q.t.name, q.t.f)]); }
        } catch (Exception e) when (e is not SystemExit) { missed("level 1", e); break; } }

        // The branches of each place kept side by side: a place that needs two or three facts at once is not removed by one step, which leaves it or makes others.  For every place the nearest texts that lack it stay open
        // and get the steps at the places they made; a chain counts when it leaves fewer places than there were
        List<((string name, Alt f, string text) t, (int gone, int made) c)> deeper(List<(string name, Alt f, string text)> T) {
            var found = new List<((string name, Alt f, string text) t, (int gone, int made) c)>(); var done = new HashSet<string>(); var codes = new HashSet<ulong> { S.code }; var clock3 = System.Diagnostics.Stopwatch.StartNew();
            var front = T.DistinctBy(t => t.name).Where(t => W.known.GetValueOrDefault(t.text) is { } q && q.code != S.code).DistinctBy(t => W.known[t.text]!.code).Select(t => (t, s: (Src?)null, from: S)).ToList();
            for (int depth = 2; depth <= DEPTH && !over(); depth++) {
                // the best few for each place, one place after the other
                var by = S.cuts.Keys.Where(k => !done.Contains(k)).Select(k => front.Where(q => W.known[q.t.text]!.cuts.GetValueOrDefault(k) < S.cuts[k]).OrderBy(q => W.known[q.t.text]!.all).ThenBy(q => W.known[q.t.text]!.rows).Take(WIDTH).ToList()).Where(l => l.Count > 0).ToList();
                var order = new List<((string name, Alt f, string text) t, Src? s, State from)>(); for (int i = 0; i < WIDTH; i++) foreach (var l in by) if (i < l.Count && codes.Add(W.known[l[i].t.text]!.code)) order.Add(l[i]); if (SAY) print($"  depth {depth}: {by.Count} places with a branch, {order.Count} branches; {clock3.Elapsed.TotalSeconds:0} s"); var next = new List<((string name, Alt f, string text) t, Src? s, State from)>();
                foreach (var b in order) {
                    if (over()) break; var B = W.known[b.t.text]!; var mine = S.cuts.Where(c => B.cuts.GetValueOrDefault(c.Key) < c.Value).Select(c => c.Key).ToList(); if (mine.All(done.Contains)) continue; var made = B.cuts.Where(c => c.Value > S.cuts.GetValueOrDefault(c.Key)).Select(c => c.Key).ToHashSet(); if (made.Count == 0) continue;
                    if (apply(s, [b.t.f]) is not { } u || u.text() != b.t.text) continue; W.list.Start(); var N = rcread.places(u, va, size, fl, W.ask, false, false, made); W.list.Stop(); foreach (var part in N.Chunk(160)) { if (over()) break; W.judge(part.Select(t => t.text)); }
                    var K = N.Where(t => W.known.GetValueOrDefault(t.text) is not null).Select(t => (t: (name: b.t.name + " + " + t.name, f: (Alt)(x => apply(x, [b.t.f, t.f])), t.text), c: change(S, W.known[t.text]!))).ToList(); var good = K.Where(q => q.c.gone > q.c.made).OrderBy(q => q.c.made > 0).ThenByDescending(q => q.c.gone - q.c.made).ThenBy(q => Math.Abs(q.t.text.Length - b.t.text.Length)).Take(4).ToList();
                    if (good.Count > 0) { found.AddRange(good); foreach (var k in S.cuts.Keys.Where(k => W.known[good[0].t.text]!.cuts.GetValueOrDefault(k) < S.cuts[k])) done.Add(k); if (SAY) print($"    -{good[0].c.gone} +{good[0].c.made}: {good[0].t.name}"); continue; }
                    next.AddRange(K.Where(q => W.known[q.t.text]!.all < B.all && q.c.gone > 0).DistinctBy(q => W.known[q.t.text]!.code).OrderBy(q => W.known[q.t.text]!.all).Take(6).Select(q => (q.t, (Src?)null, B)));
                }
                if (next.Count == 0) break; front = next;
            }
            if (SAY) print($"  {found.Count} chains for {done.Count} of {S.cuts.Count} places; {clock3.Elapsed.TotalSeconds:0} s"); return found.OrderBy(q => q.c.made > 0).ThenByDescending(q => q.c.gone - q.c.made).ToList();
        }
        // Level 2: fewer places first (a right change can make more lines differ), then fewer lines; the other ways to remove a place are among them, and what the frame model proposes (FrameWhy: StackPack::StackPacking 10091a70 asked backwards)
        void settle(double limit) {
            var c2 = System.Diagnostics.Stopwatch.StartNew(); bool late() => c2.Elapsed.TotalSeconds > limit; bool full = false; static bool nearer(State q, State o) => q.all < o.all || q.all == o.all && q.rows < o.rows; for (int round = 0; round < 12 && S.rows > 0 && !late(); round++) try {
                var T = rcread.places(s, va, size, fl, W.ask, true, false).Concat(FRAMES ? frames(s, va, size, fl) : []).Select(t => (t.name, f: (Func<Src?>)(() => apply(s, [t.f])), t.text, alt: (Alt?)t.f)).ToList(); var had = T.Select(t => t.text).Append(at).ToHashSet();
                if (way.Count > 0 && apply(start, way.Select(w => w.f))?.text() == at) for (int i = 0; i < way.Count; i++) foreach (var o in way[i].others) { int k = i; var u = apply(start, way.Select((w, j) => j == k ? o.f : w.f)); if (u is not null && had.Add(u.text())) T.Add(("instead " + o.name, () => u, u.text(), null)); }
                var key = differs(at); var U = full ? T : T.Where(t => !quiet.Contains(key(t.text))).ToList(); foreach (var part in U.OrderBy(t => !t.name.StartsWith("instead")).Chunk(240)) { if (late()) break; W.judge(part.Select(t => t.text)); }
                foreach (var t in U) if (W.known.TryGetValue(t.text, out var kq) && (kq is null || kq.code == S.code && kq.all == S.all || kq.all > S.all)) quiet.Add(key(t.text)); if (!LAZY) quiet.Clear();
                var N = T.Where(t => W.known.GetValueOrDefault(t.text) is { } q && q.all <= S.all && q.code != S.code).DistinctBy(t => W.known[t.text]!.code).OrderBy(t => W.known[t.text]!.rows).ToList(); if (!full && U.Count < T.Count && !N.Any(t => nearer(W.known[t.text]!, S))) { full = true; continue; } full = false; var B = N.Where(t => nearer(W.known[t.text]!, S)).OrderBy(t => W.known[t.text]!.all).ThenBy(t => W.known[t.text]!.rows).ToList();
                if (SAY) { print($"level 2 round {round}: {S.all} places, {S.rows} rows, {S.elsewhere} values elsewhere; {T.Count} steps, {U.Count} asked, {N.Count} other codes without a new place, {B.Count} nearer; {c2.Elapsed.TotalSeconds:0} s"); foreach (var q in T.Where(t => t.name.StartsWith("frame"))) print($"    {q.name}: {(W.known.GetValueOrDefault(q.text) is { } z ? $"rows {z.rows}, places {z.all} {string.Join(" ", z.cuts.Keys.Where(k => !S.cuts.ContainsKey(k)).Take(4))}, {(z.code == S.code ? "same code" : "other code")}" : "no text")}"); foreach (var q in B.Take(6)) print($"    rows {W.known[q.text]!.rows} elsewhere {W.known[q.text]!.elsewhere}: {q.name}"); }
                if (B.Count > 0) {
                    var (bs, bt, bn) = (B[0].f()!, B[0].text, new List<(string, Alt?)> { (B[0].name, B[0].alt) }); var u = bs; string ut = bt; var P = new List<(Src s, string t, List<(string, Alt?)> n)>(); var names = bn.ToList(); foreach (var q in B.Skip(1).Where(q => q.alt is not null).Take(30)) if (apply(u, [q.alt!]) is { } v && v.text() != ut) { (u, ut) = (v, v.text()); names.Add((q.name, q.alt)); P.Add((u, ut, names.ToList())); }
                    W.judge(P.Select(p => p.t)); foreach (var p in P) if (W.known[p.t] is { } q && nearer(q, W.known[bt]!)) (bs, bt, bn) = (p.s, p.t, p.n); if (W.sound(bt)) take(bs, bt, bn); continue;
                }
                // two changes at once: each alone leaves the lines as they are or makes them more
                var K = N.Where(t => t.alt is not null).Take(28).ToList(); var D = new List<(Src s, string t, List<(string, Alt?)> n)>(); for (int i = 0; i < K.Count; i++) for (int j = 0; j < K.Count; j++) if (i != j && apply(s, [K[i].alt!, K[j].alt!]) is { } v && had.Add(v.text())) D.Add((v, v.text(), [(K[i].name, K[i].alt), (K[j].name, K[j].alt)]));
                foreach (var part in D.Chunk(160)) { if (late()) break; W.judge(part.Select(d => d.t)); } var E = D.Where(d => W.known.GetValueOrDefault(d.t) is { } q && nearer(q, S)).OrderBy(d => W.known[d.t]!.all).ThenBy(d => W.known[d.t]!.rows).ToList(); if (SAY) print($"    {D.Count} pairs, {E.Count} nearer{(E.Count > 0 ? ", " + W.known[E[0].t]!.rows + ": " + string.Join(" + ", E[0].n.Select(x => x.Item1)) : "")}; {c2.Elapsed.TotalSeconds:0} s");
                E = E.SkipWhile(d => !W.sound(d.t)).ToList(); if (E.Count == 0) break; take(E[0].s, E[0].t, E[0].n);
            } catch (Exception e) when (e is not SystemExit) { missed("settle", e); break; }
            void take(Src v, string t, List<(string name, Alt? f)> n) { (s, at) = (v, t); S = W.known[t]!; log.AddRange(n.Select(x => "2: " + x.name)); if (n.All(x => x.f is not null)) way.AddRange(n.Select(x => new Chosen(x.name, x.f!, []))); else way.Clear(); }
        }
    }
}
