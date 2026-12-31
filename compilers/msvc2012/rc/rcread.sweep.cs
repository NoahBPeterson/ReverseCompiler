using System; using System.Linq; using System.Collections.Generic;

/// <summary>The search for big functions.  A function of 1 to 2 KB has some forty places where the text takes another way than the source, and nearly every place has a step of its own that puts it right (measured on 80 open functions: 50 helping steps each).
/// The search in rounds (rcread.search) takes the best few of 200 steps at a time and its clock runs out.  Here every step is tried once, alone, and all that help are written into one text, each kept when it still helps there; then again from that text</summary>
public static partial class rcread {
    /// <summary>from this size on (bytes) the reader sweeps first and searches in rounds from there; RC_BIG=SIZE</summary>
    static readonly int KICKS = (int)int64(env("RC_SWEEP_KICKS") ?? "2");
    static readonly string KICKBY = env("RC_SWEEP_KICKBY") ?? "or";
    static HashSet<string> vars(string l) { var V = new HashSet<string>(); for (int i = 0; i < l.Length; i++) if (l[i] == 'v' && i + 1 < l.Length && char.IsDigit(l[i + 1]) && (i == 0 || !char.IsLetterOrDigit(l[i - 1]) && l[i - 1] != '_')) { int j = i + 1; while (j < l.Length && (char.IsLetterOrDigit(l[j]) || l[j] == '_')) j++; V.Add(l[i..j]); i = j; } return V; }
    /// <summary>the variables in the lines a step changes, those that stand nearly everywhere left out</summary>
    static HashSet<string> touched(string[] here, string text, Dictionary<string, int> often) {
        var H = new Dictionary<string, int>(); foreach (var l in here) H[l] = H.GetValueOrDefault(l) + 1; var V = new HashSet<string>(); foreach (var l in text.Split('\n')) if (H.TryGetValue(l, out int n) && n > 0) H[l] = n - 1; else V.UnionWith(vars(l)); foreach (var (l, n) in H) if (n > 0) V.UnionWith(vars(l));
        V.RemoveWhere(v => often.GetValueOrDefault(v) > 24); return V;
    }
    static readonly bool LITS = env("RC_SWEEP_LITS") != "0";
    static readonly bool OPSFIRST = env("RC_SWEEP_OPS") != "0";
    static readonly bool FLOW = env("RC_SWEEP_FLOW") == "1", ADDR = env("RC_SWEEP_ADDR") == "1", COPY = env("RC_SWEEP_COPY") == "1";
    static readonly int SLICE = (int)int64(env("RC_SLICE") ?? "100000"); static readonly long BIG = int64(env("RC_BIG") ?? "700"); static readonly double SWEEPS = double.Parse(env("RC_SWEEP_S") ?? "60", System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>sweep and search in turn, as long as one of them finds something: the sweep takes what one step can do, the search what needs two or a step that changes nothing yet</summary>
    static (long, Src, long) steep(Src s, long va, long size, Lst<string> flags, Lst<(long, long, Lst<string>)> lg, double secs, long best = 1 << 20) {
        long n = 0, rows = 1 << 20; for (int k = 0; k < 4; k++) {
            var log = s.log; var w = sweep(s, va, size, flags, SWEEPS); n += w.n; if (k == 0 && w.rows >= 1 << 20) { var (b0, o0, m0) = search(s, va, size, flags, log: lg, secs: secs); return (b0, o0, n + m0); } if (w.rows >= rows) break;      // a text that does not compile: only the search in rounds mends that
            if (k == 0 && w.rows >= best) return (w.rows, w.s, n);      // a further start that the sweep does not bring below the first one's end: no search from it
            (s, rows) = (w.s, w.rows); s.log = log + new Lst<string>(w.log); if (rows == 0) break;
            var (b, o, m) = search(s, va, size, flags, log: lg, secs: secs); n += m; if (b >= rows) break; (s, rows) = (o, b); if (rows == 0) break;
        }
        return (rows, s, n);
    }
    /// <summary>every step for a text that needs nothing but the text, kinds in turn</summary>
    static List<(string name, Alt f, string text)> tries(Src s, HashSet<string> had, IEnumerable<(string kind, string name, Alt f)> more) {
        var T = new List<(string kind, string name, Alt f, string text)>(); bool tell = env("RC_TRIESSAY") == "1"; var spent = new Dictionary<string, (double s, int n, int t)>(); var sw = System.Diagnostics.Stopwatch.StartNew(); double was = 0; foreach (var (kind, name, f) in more.Concat(alternatives(s)).Concat(rcvars.alternatives(s))) {
            double t1 = sw.Elapsed.TotalSeconds; string? t; try { t = f(s)?.text(); } catch (Exception e) when (e is not SystemExit) { t = null; } bool fresh = t is not null && had.Add(t); if (fresh) T.Add((kind, name, f, t!));
            if (tell) { double t2 = sw.Elapsed.TotalSeconds; var q = spent.GetValueOrDefault("make " + kind); spent["make " + kind] = (q.s + t2 - t1, q.n + 1, q.t + (fresh ? 1 : 0)); q = spent.GetValueOrDefault("list " + kind); spent["list " + kind] = (q.s + t1 - was, q.n + 1, 0); was = t2; }
        }
        if (tell) foreach (var (k, q) in spent.OrderByDescending(q => q.Value.s).Take(14)) print($"      {q.s,6:0.00} s {q.n,5} {q.t,5} {k}");
        return T.GroupBy(x => x.kind).SelectMany(g => g.Select((x, i) => (i, x))).OrderBy(p => p.i).Select(p => (p.x.name, p.x.f, p.x.text)).ToList();
    }
    /// <summary>every step that needs nothing but the text</summary>
    internal static List<(string name, Alt f, string text)> reached(Src s) => tries(s, [s.text()], []);
    /// <summary>RC_LINES=0: only the line table of the object says which line an instruction belongs to</summary>
    static readonly bool LINES = env("RC_LINES") != "0";
    /// <summary>every step for a text that can change what is decided in front of the register allocator (rcplace)</summary>
    public static List<(string name, Alt f, string text)> places(Src s, long va, long size, Lst<string> flags, rcrun.Against? ask = null, bool late = false, bool inlined = true, HashSet<string>? only = null) {
        string at = s.text(); var more = new List<(string, string, Alt)>(); if (LITS) more.AddRange(rcalt.variables(new Src(at), va, size).Select(q => (q.kind, q.name, (Alt)(x => q.f(x))))); var r = rccmp.compile_and_compare(at, new(flags), va, size, "rt_fn"); if (inlined && r.ok == true && r.rows != 0) foreach (var (q, t) in rcinl2.texts(at, flags, r)) more.Add(("inline", q, change(at, t)));
        if (late && r.ok == true && r.rows != 0) { double t0 = time(); foreach (var (q, t) in rcobjs.texts(at, flags, r)) more.Add(("object", "objects " + q, change(at, t))); double t1 = time(); foreach (var (q, t) in rcback.steps(at, flags, va, r)) more.Add(("order", q, change(at, t))); if (env("RC_TRIESSAY") == "1") print($"      objects {t1 - t0:0.0} s, scheduler {time() - t1:0.0} s"); }
        var T = tries(s, [at], more); if (late || ask is null || r.ok != true || r.O is null || !rcbatch.run([(0L, at, va, size)], flags).TryGet(0L, out var rb) || rb?.obj is null || ask.cuts(rb.obj, rb.name!) is not { Count: > 0 } C) return only is null ? T : []; if (only is not null) C = C.Where(c => only.Contains(c.id)).ToList();
        // only steps at a place: they change a line of it, or a line with one of its variables
        var here = at.Split('\n'); var lines = new HashSet<int>(); var no = new Dictionary<ulong, int>(); foreach (var g in r.O) if (g.line is { } l) no[(ulong)(g.addr - r.O[0].addr)] = (int)l - 1; // the line table names the line a stretch of code begins with; the compiler's own list knows the line of every instruction, also of one the scheduler moved.  Both count
        var own = new Dictionary<ulong, int>(); if (LINES) try { if (rchidden.lines(at, flags, r.O) is { } D) foreach (var (k, l) in D) own[(ulong)(r.O[k].addr - r.O[0].addr)] = l; else if (env("RC_TRIESSAY") == "1") print("  no lines from the compiler's list"); } catch (Exception e) when (e is not SystemExit) { rcplace.missed("lines of the list", e); }
        foreach (var c in C) foreach (ulong o in ask.around(c)) { if (no.TryGetValue(o, out int l) && l >= 0 && l < here.Length) lines.Add(l); if (own.TryGetValue(o, out int l2) && l2 >= 0 && l2 < here.Length) lines.Add(l2); }
        var often = new Dictionary<string, int>(); foreach (var l in here) foreach (var v in vars(l)) often[v] = often.GetValueOrDefault(v) + 1; var V = new HashSet<string>(lines.SelectMany(l => vars(here[l])).Where(v => often[v] <= 24)); var texts = lines.Select(l => here[l]).ToHashSet();
        if (env("RC_TRIESSAY") == "1") { print($"  {C.Count} places: {string.Join("; ", C.Select(c => c.id + " at " + string.Join(",", ask.around(c).Take(9))))}"); print("    " + string.Join("  ", C.SelectMany(c => ask.around(c)).Distinct().Take(12).Select(o => $"{o}: table {(no.TryGetValue(o, out int x) ? x : -1)} list {(own.TryGetValue(o, out int y) ? y : -1)}")) + $"  ({own.Count} of {r.O.Count})"); foreach (int l in lines.Order()) print($"    line {l}: {here[l].Cut(0, 150)}"); print($"    variables {string.Join(" ", V)}"); }
        return T.Where(t => { var H = new Dictionary<string, int>(); foreach (var l in here) H[l] = H.GetValueOrDefault(l) + 1; foreach (var l in t.text.Split('\n')) if (H.TryGetValue(l, out int n) && n > 0) H[l] = n - 1; else if (vars(l).Overlaps(V)) return true; return H.Any(q => q.Value > 0 && (texts.Contains(q.Key) || vars(q.Key).Overlaps(V))); }).ToList();
    }
    /// <summary>every step the sweep would try on the text, with the rows and the code it gives (a question for tests)</summary>
    public static List<(string name, long rows, string code)> offered(Src s, long va, long size, Lst<string> flags) {
        string at = s.text(); var more = new List<(string, string, Alt)>(); var r = rccmp.compile_and_compare(at, new(flags), va, size, "rt_fn");
        if (r.ok == true && r.rows != 0) { foreach (var (q, t) in rcobjs.texts(at, flags, r)) more.Add(("object", "objects " + q, change(at, t))); if (LITS) more.AddRange(rcalt.variables(new Src(at), va, size).Select(q => (q.kind, q.name, (Alt)(x => q.f(x))))); foreach (var (q, t) in rcback.steps(at, flags, va, r)) more.Add(("order", q, change(at, t))); foreach (var (q, t) in rcinl2.texts(at, flags, r)) more.Add(("inline", q, change(at, t))); }
        var o = new List<(string, long, string)>(); foreach (var part in tries(s, [at], more).Chunk(80)) { var R = rcbatch.run(new(part.Select((t, i) => ((Val)(long)i, t.text, va, size))), flags); foreach (int i in range(part.Length)) if (R.TryGet((long)i, out var x) && x is not null && dist(x) < 1 << 20 && x.O is not null) o.Add((part[i].name, dist(x), string.Join("\n", x.O.Select(g => g.mn + " " + g.key)))); }
        return o;
    }
    /// <summary>(text, what was done, texts compiled): the text s brought nearer in at most secs seconds</summary>
    public static (Src s, long rows, List<string> log, int n) sweep(Src s, long va, long size, Lst<string> flags, double secs, int rounds = 40) {
        // a function that calculates with points has two texts to start from: loose floats, and statements over whole points (rctriple.flat.cs).  No step by step way leads from one to the other, so the start is chosen:
        // the points when their text has clearly fewer wrong operations.  (A trial of both costs more than it brings: 60 functions, 4,820 rows against 4,310 for one start; the tenth is a choice, taken from the same functions)
        if (!POINTS || rctriple.ways(s) is not { Count: > 0 } W) return swept(s, va, size, flags, secs, rounds);
        var T = W.Select(w => w.s.text()).Append(s.text()).ToList(); var R = rcbatch.run(new(T.Select((t, i) => ((Val)(long)i, t, va, size))), flags); long wrong(int i) => R.TryGet((Val)(long)i, out var x) && x is not null && dist(x) < 1 << 20 ? skeleton(x) : 1 << 20;
        int b = range(W.Count).Select(i => (int)i).OrderBy(wrong).ThenBy(i => R.TryGet((Val)(long)i, out var x) && x is not null ? dist(x) : 1 << 20).First(); if (SAY) print($"starts: points {W[b].style} {wrong(b)} operations wrong, loose floats {wrong(W.Count)}");
        if (wrong(b) >= 0.9 * wrong(W.Count)) return swept(s, va, size, flags, secs, rounds); var p = swept(W[b].s, va, size, flags, secs, rounds); p.log.Insert(0, "points " + W[b].style); return p;
    }
    /// <summary>texts a second of the budget stands for (0: the clock counts).  With it a measurement does not depend on what else the machine does</summary>
    static readonly double RATE = env("RC_SWEEP_RATE") is { Length: > 0 } rt ? double.Parse(rt, System.Globalization.CultureInfo.InvariantCulture) : 0;
    static readonly bool HELD = env("RC_SWEEP_HELD") == "1", EARLY = env("RC_SWEEP_EARLY") == "1", POINTS = env("RC_SWEEP_POINTS") != "0", KEEP = env("RC_SWEEP_KEEP") != "0", KEEPS = env("RC_KEEP") != "0";      // the check of rcrun in the sweep and in the search in rounds
    /// <summary>how many lines one wrong decision in front of the allocator counts for (rcrun.values); RC_SWEEP_EARLY: 0 not at all, 1 these decisions before everything else (measured: worse), a larger number the weight</summary>
    static readonly long AHEAD = env("RC_SWEEP_EARLY") is { Length: > 0 } ew && long.TryParse(ew, out long ewn) && ewn != 1 ? ewn : 0;
    static (Src s, long rows, List<string> log, int n) swept(Src s, long va, long size, Lst<string> flags, double secs, int rounds = 40) {
        double t0 = time(); int n = 0; bool over() => RATE > 0 ? n > secs * RATE || time() - t0 > 4 * secs : time() - t0 > secs; var cost = new Dictionary<string, (long rows, long ops)>(); bool ops = false; bool deep = false; int trips = 0, tidy = 0; var been = new HashSet<string>(); var log = new List<string>();
        // a step that lowers the count but makes the text do something else than the program is no step towards the source (rcrun): from there only a step back leads to it.  60 functions, 240 s each: 17 of the final texts did something else, of the first texts 1
        var cur = s; string at = s.text(), s0 = at; bool early = EARLY; long weigh = AHEAD; var ahead = new Dictionary<string, long>(); long extra(string t) => weigh * ahead.GetValueOrDefault(t); rcrun.Against? ask = null; int asked = 0, spoiled = 0; var wrong = new HashSet<string>(); void kept(string t, rccoff.Obj o, string name) {
            var c = cost[t]; if (c.rows == 0 || c.rows >= 1 << 20) return; if (ask is null || ask.good.Count == 0 && t == s0) { ask ??= new(va, size, t); ask.begin(o, name); if (SAY) print($"does the same as the program for {ask.good.Count} of {ask.seeds} inputs{(ask.why is { } w ? ", " + w : "")}"); return; }
            if (!(c.rows + extra(t) < cost[at].rows + extra(at) || c.ops < cost[at].ops)) return; asked++; if (!rcbatch.timed("keeps", () => ask.keeps(o, name))) { spoiled++; cost[t] = (1 << 20, 1 << 20); wrong.Add(t); }
        }
        // the decisions of the passes in front of the allocator that differ (rcrun.values) stand before the operations: a right step there lowers this count at once, while the rows often rise until the registers fit again
        void before(string t, rccoff.Obj o, string name) {
            var c = cost[t]; if (c.rows >= 1 << 20) return; if (ask is null) { ask = new(va, size, t); if (KEEP) ask.begin(o, name); } var (e, held) = rcbatch.timed("values", () => ask.early(o, name)); if (weigh > 0) { if (e >= 0) ahead[t] = e; else if (t == s0) weigh = 0; else cost[t] = (c.rows, 1 << 20); return; } if (e < 0) { if (t == s0) early = false; else cost[t] = (c.rows, 1 << 20); return; } cost[t] = (c.rows, e * 1000 + Math.Min(HELD ? held : c.ops, 999));
        }
        // the rows of every text; texts that are left when the time is over count as far off
        void judge(IEnumerable<string> T) { foreach (var part in T.Where(t => !cost.ContainsKey(t)).Distinct().Chunk(80)) { if (over()) return; var R = rcbatch.run(new(part.Select((t, i) => ((Val)(long)i, t, va, size))), flags); n += part.Length; foreach (int i in range(part.Length)) { cost[part[i]] = R.TryGet((long)i, out var r) && r is not null && dist(r) is < 1 << 20 and var d ? (d, skeleton(r)) : (1 << 20, 1 << 20); if ((KEEP || early || weigh > 0) && r?.obj is { } o) { if (early || weigh > 0) before(part[i], o, r.name!); if (KEEP) kept(part[i], o, r.name!); } } } }
        // rows, or first the operations that are missing or too many (registers, places in the frame and order left out) and then the rows
        long rowsof(string t) => cost.TryGetValue(t, out var d) ? d.rows : 1 << 20; long of(string t) => !cost.TryGetValue(t, out var d) || d.rows >= 1 << 20 ? 1L << 40 : ops ? (d.ops << 20) + d.rows + extra(t) : early && d.ops / 1000 > cost[at].ops / 1000 ? (d.ops / 1000 << 20) + d.rows : d.rows + extra(t);
        var idle = new HashSet<string>(); judge([at]); if (rowsof(at) == 1 << 20) return (s, 1 << 20, log, n); if (early) ops = deep = true; (Src s, string t, List<string> log) top = (cur, at, []); var way = new List<(string name, Alt f)>(); var start = s;
        // the steps of the way one by one left out; true when the text that remains is nearer
        bool without() {
            long d0 = of(at); string t0 = at; for (int go = 0; go < 6 && way.Count > 1 && !over(); go++) {
                var snap = new List<Src> { start }; foreach (var (_, f) in way) { Src? v = null; try { v = f(snap[^1]); } catch (Exception e) when (e is not SystemExit) { } if (v is null) break; snap.Add(v); } if (snap.Count != way.Count + 1 || snap[^1].text() != at) return at != t0;
                var V = new List<(int i, Src s, string t, List<(string, Alt)> way)>(); for (int i = 0; i < way.Count && !over(); i++) { var u = snap[i]; var w = way.Take(i).ToList(); for (int k = i + 1; k < way.Count; k++) { Src? v = null; try { v = way[k].f(u); } catch (Exception e) when (e is not SystemExit) { } if (v is null) continue; u = v; w.Add(way[k]); } V.Add((i, u, u.text(), w)); }
                judge(V.Select(v => v.t)); var b = V.Where(v => of(v.t) < of(at) || of(v.t) == of(at) && v.t.Length < at.Length).OrderBy(v => of(v.t)).ThenBy(v => v.t.Length).FirstOrDefault(); if (b.s is null) break;
                (cur, at, way) = (b.s, b.t, b.way); log = way.Select(q => q.name).ToList(); if (rowsof(at) <= rowsof(top.t)) top = (cur, at, log.ToList());
            }
            if (SAY && at != t0) print($"without some of the steps: {d0} -> {of(at)}, {way.Count} steps left"); return of(at) < d0;
        }
        // all of H in one text: one after the other, each kept when it still helps there; the others again, alone, on the new text
        void together(List<(string name, Alt f, string text)> H) {
            var used = new HashSet<string>(); for (int wave = 0; wave < 4 && H.Count > 0 && of(at) > 0; wave++) {
                (Src s, string t, List<(string name, Alt f)> names) best = (cur, at, []);
                List<(string name, Alt f)> chain(List<(string name, Alt f)> S) {
                    var P = new List<(string name, Alt f, Src s, string t)>(); var u = cur; string ut = at; foreach (var (name, f) in S) { Src? v; try { v = f(u); } catch (Exception e) when (e is not SystemExit) { continue; } if (v is null || v.text() is var vt && vt == ut) continue; (u, ut) = (v, v.text()); P.Add((name, f, u, ut)); }
                    judge(P.Select(p => p.t)); var good = new List<(string, Alt)>(); long d = of(at); for (int i = 0; i < P.Count; i++) { long e = of(P[i].t); if (e < d) good.Add((P[i].name, P[i].f)); d = e; if (e < of(best.t)) best = (P[i].s, P[i].t, P.Take(i + 1).Select(p => (p.name, p.f)).ToList()); }
                    return good;
                }
                var S0 = H.Select(h => (h.name, h.f)).ToList(); var G = chain(S0); if (G.Count > 0 && G.Count < S0.Count) { var G2 = chain(G); if (G2.Count > 0 && G2.Count < G.Count) chain(G2); }
                if (best.t == at) break; (cur, at) = (best.s, best.t); way.AddRange(best.names); log.AddRange(best.names.Select(q => q.name)); if (rowsof(at) < rowsof(top.t)) top = (cur, at, log.ToList()); used.UnionWith(best.names.Select(q => q.name)); if (over()) break;
                // the others again, alone, on the new text
                var Q = new List<(string name, Alt f, string text)>(); foreach (var (name, f, _) in H) if (!used.Contains(name)) { string? t; try { t = f(cur)?.text(); } catch (Exception e) when (e is not SystemExit) { continue; } if (t is not null && t != at) Q.Add((name, f, t)); }
                judge(Q.Select(q => q.text)); long d1 = of(at); H = Q.Where(q => of(q.text) < d1).OrderBy(q => of(q.text)).ToList();
            }
        }
        // stuck: what needs two changes at once.  A step that makes the text worse is taken, and with it every other step that touches one of its variables (pairs, judged together for several such steps at a time); where one of them helps, all that help are written in and every step is tried once more. The result stays only when it ends nearer than before
        var kicked = new HashSet<string>(); int nkick = 0; bool kick() {
            var A = tries(cur, [at], []); judge(A.Select(a => a.text)); if (over()) return false; var here = at.Split('\n'); var often = new Dictionary<string, int>(); foreach (var l in here) foreach (var v in vars(l)) often[v] = often.GetValueOrDefault(v) + 1;
            var V = A.Select(a => touched(here, a.text, often)).ToList(); long d0 = of(at); (Src s, string t, List<(string, Alt)> way, List<string> log) was = (cur, at, way.ToList(), log.ToList()); string mode = ops ? "o " : "r ";
            var K = range(A.Count).Where(i => cost.TryGetValue(A[(int)i].text, out var c) && c.rows < 1 << 20 && c != cost[at] && !kicked.Contains(mode + A[(int)i].text)).GroupBy(i => A[(int)i].name.Split(' ')[0]).SelectMany(g => g.OrderBy(i => of(A[(int)i].text)).Select((i, k) => (k, i: (int)i))).OrderBy(x => x.k).ThenBy(x => of(A[x.i].text)).Select(x => x.i).Take(KICKS * 30).ToList();
            for (int from = 0; from < K.Count && !over(); from += 8) {
                var P = new List<(int k, Src s, List<(string name, Alt f, string text)> B)>(); foreach (int k in K.Skip(from).Take(8)) {
                    kicked.Add(mode + A[k].text); Src? v; try { v = A[k].f(was.s); } catch (Exception e) when (e is not SystemExit) { continue; } if (v is null) continue; nkick++; var B = new List<(string name, Alt f, string text)>(); var had = new HashSet<string> { was.t, A[k].text };
                    for (int b = 0; b < A.Count; b++) if (b != k && V[b].Overlaps(V[k])) { string? t; try { t = A[b].f(v)?.text(); } catch (Exception e) when (e is not SystemExit) { continue; } if (t is not null && had.Add(t)) B.Add((A[b].name, A[b].f, t)); }
                    if (B.Count > 0) P.Add((k, v, B));
                }
                judge(P.SelectMany(p => p.B).Select(b => b.text));
                foreach (var (k, v, B) in P.Where(p => p.B.Any(b => of(b.text) < of(A[p.k].text))).OrderBy(p => p.B.Min(b => of(b.text)))) {
                    if (over()) break; long dk = of(A[k].text); (cur, at) = (v, A[k].text); way.Add((A[k].name, A[k].f)); log.Add(A[k].name); together(B.Where(b => of(b.text) < dk).OrderBy(b => of(b.text)).ToList());
                    if (of(at) >= d0 && !over()) { long d1 = of(at); var C = tries(cur, [at, was.t], []).Where(c => !idle.Contains(c.name)).ToList(); judge(C.Select(c => c.text)); var H = C.Where(c => of(c.text) < d1).OrderBy(c => of(c.text)).ToList(); if (H.Count > 0) together(H); }
                    if (of(at) < d0) { if (SAY) print($"after \"{A[k].name}\" ({rowsof(A[k].text)} rows, number {nkick}): {rowsof(was.t)} -> {rowsof(at)} rows, {cost[was.t].ops} -> {cost[at].ops} operations, {time() - t0:0} s"); return true; }
                    (cur, at, way, log) = (was.s, was.t, was.way.ToList(), was.log.ToList());
                }
            }
            if (SAY) print($"{K.Count} steps taken against the count by {(ops ? "operations" : "rows")}, none led nearer, {time() - t0:0} s"); return false;
        }
        for (int round = 0; round < rounds && of(at) > 0 && !over(); round++) {
            var more = new List<(string, string, Alt)>(); try {
                var r = rccmp.compile_and_compare(at, new(flags), va, size, "rt_fn"); if (r.ok == true && r.rows != 0) {     // the allocator, the scheduler and the inliner asked backwards
                    foreach (var (q, t) in rcobjs.texts(at, flags, r)) more.Add(("object", "objects " + q, change(at, t))); if (LITS) more.AddRange(rcalt.variables(new Src(at), va, size).Select(q => (q.kind, q.name, (Alt)(x => q.f(x))))); foreach (var (q, t) in rcback.steps(at, flags, va, r)) more.Add(("order", q, change(at, t)));
                    if (round == 0) foreach (var (q, t) in rcinl2.texts(at, flags, r)) more.Add(("inline", q, change(at, t)));
                    if (FLOW && round < 2) foreach (var x in rcbatch.timed("flow", () => rcflow2.steps(at, flags, r))) more.Add(x);
                    if (ADDR && round < 2) foreach (var x in rcbatch.timed("address", () => rcflow2.addresses(at, flags, r))) more.Add(x);
                    if (COPY && round < 2) foreach (var x in rcbatch.timed("copies", () => rccopy2.steps(at, flags, r))) more.Add(x);
                }
            } catch (Exception e) when (e is not SystemExit) { }
            var A = rcbatch.timed("steps", () => tries(cur, [at], more)); long d0 = of(at); string was = at; int help = 0, seen = 0;
            // a part of the steps at a time, each on the text that the part before has left: what one step has put right need not be judged again for every other. A step that changed no row the last time it was tried comes only when the others are done and none of them helped
            foreach (bool late in new[] { false, true }) {
                if (of(at) < d0) break; var L = A.Where(a => idle.Contains(a.name) == late).ToList();
                for (int i = 0; i < L.Count && !over() && of(at) > 0; i += SLICE) {
                    var T = L.Skip(i).Take(SLICE).Select(a => { if (at == was) return a; try { return (a.name, a.f, text: a.f(cur)?.text() ?? at); } catch (Exception e) when (e is not SystemExit) { return (a.name, a.f, text: at); } }).Where(a => a.text != at).ToList();
                    judge(T.Select(a => a.text)); if (SAY) foreach (var a in T) if (wrong.Remove(a.text)) print($"does something else: {a.name}"); foreach (var a in T) if (cost.TryGetValue(a.text, out var c)) { if (c == cost[at]) idle.Add(a.name); else idle.Remove(a.name); } seen += T.Count;
                    var H = T.Where(a => of(a.text) < of(at)).OrderBy(a => of(a.text)).ToList(); help += H.Count; if (H.Count > 0) together(H);
                }
            }
            if (SAY) print($"sweep round {round}: {rowsof(was)} -> {rowsof(at)} rows, {cost[was].ops} -> {cost[at].ops} operations, {seen} steps, {help} help, {time() - t0:0} s"); if (of(at) < d0 || over()) continue;
            // nothing brings it nearer: a step taken early may stand in the way now. The way again without each of them, and without all that are not missed
            if (way.Count > 1 && way.Count != tidy) { tidy = way.Count; if (without()) { tidy = way.Count; continue; } }
            // the text may have the right rows for the wrong reason.  The compiler settles operations first and registers after them, so the search goes on by operations until these are stuck too (rows only between equals), then by rows again; the nearest text of all stays the result
            // three times at most: the steps that lower the operations, written in together once, and on by rows from there
            if (!ops && !deep) {
                if (trips++ < 3 && been.Add(at)) { ops = true; d0 = of(at); var O = A.Where(a => of(a.text) < d0).OrderBy(a => of(a.text)).Take(120).ToList(); if (O.Count > 0) together(O); bool on = of(at) < d0; ops = false; if (SAY) print($"by operations: {rowsof(was)} -> {rowsof(at)} rows, {cost[was].ops} -> {cost[at].ops} operations, {time() - t0:0} s"); if (on) continue; }
                if (!OPSFIRST) break; deep = true; trips = 0; been.Clear(); if (rowsof(top.t) < rowsof(at)) (cur, at, way, log, start) = (top.s, top.t, [], top.log.ToList(), top.s);
            }
            if (OPSFIRST) {
                if (!ops) { if (been.Add(at)) { ops = true; continue; } }      // stuck by rows: from here by operations
                else {
                    if (SAY) print($"operations done: {rowsof(at)} rows, {cost[at].ops} operations, {time() - t0:0} s"); if (env("RC_SAYTEXT") is { Length: > 0 } sf) System.IO.File.WriteAllText($"{sf}.{trips}.cpp", at);
                    if (KICKBY.Contains('o') && cost[at].ops > 0 && kick()) continue; ops = false; if (been.Add("rows " + at) && trips++ < 6) continue;
                }
                if (KICKBY.Contains('r') && !over()) { if (!early && rowsof(top.t) < rowsof(at)) (cur, at, way, log, start) = (top.s, top.t, [], top.log.ToList(), top.s); if (kick()) continue; } break;
            }
            break;
        }
        if (SAY && KEEP) print($"{asked} texts asked, {spoiled} of them do something else"); if (SAY) print($"sweep: {n} texts in {time() - t0:0} s, rows {rowsof(s.text())} -> {rowsof(top.t)}, operations {cost[s.text()].ops} -> {cost[top.t].ops}; " + string.Join(", ", rcbatch.spent.OrderByDescending(p => p.Value).Take(12).Select(p => $"{p.Key} {p.Value:0.0}")));
        return (top.s, rowsof(top.t), top.log, n);
    }
}
