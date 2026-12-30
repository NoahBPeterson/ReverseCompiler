using System; using System.Linq; using System.Collections.Generic;

/// <summary>The search for big functions.  A function of 1 to 2 KB has some forty places where the text takes another way than the source, and nearly every place has a step of its own that puts it right (measured on 80 open functions: 50 helping steps each).
/// The search in rounds (rcread.search) takes the best few of 200 steps at a time and its clock runs out.  Here every step is tried once, alone, and all that help are written into one text, each kept when it still helps there; then again from that text</summary>
public static partial class rcread {
    /// <summary>from this size on (bytes) the reader sweeps first and searches in rounds from there; RC_BIG=SIZE</summary>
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
        var T = new List<(string kind, string name, Alt f, string text)>(); foreach (var (kind, name, f) in more.Concat(alternatives(s)).Concat(rcvars.alternatives(s))) { string? t; try { t = f(s)?.text(); } catch (Exception e) when (e is not SystemExit) { continue; } if (t is not null && had.Add(t)) T.Add((kind, name, f, t)); }
        return T.GroupBy(x => x.kind).SelectMany(g => g.Select((x, i) => (i, x))).OrderBy(p => p.i).Select(p => (p.x.name, p.x.f, p.x.text)).ToList();
    }
    /// <summary>(text, what was done, texts compiled): the text s brought nearer in at most secs seconds</summary>
    public static (Src s, long rows, List<string> log, int n) sweep(Src s, long va, long size, Lst<string> flags, double secs, int rounds = 12) {
        double t0 = time(); bool over() => time() - t0 > secs; var cost = new Dictionary<string, (long rows, long ops)>(); bool ops = false; int trips = 0, tidy = 0; var been = new HashSet<string>(); var log = new List<string>(); int n = 0;
        // the rows of every text; texts that are left when the time is over count as far off
        void judge(IEnumerable<string> T) { foreach (var part in T.Where(t => !cost.ContainsKey(t)).Distinct().Chunk(80)) { if (over()) return; var R = rcbatch.run(new(part.Select((t, i) => ((Val)(long)i, t, va, size))), flags); n += part.Length; foreach (int i in range(part.Length)) cost[part[i]] = R.TryGet((long)i, out var r) && r is not null && dist(r) is < 1 << 20 and var d ? (d, skeleton(r)) : (1 << 20, 1 << 20); } }
        // rows, or first the operations that are missing or too many (registers, places in the frame and order left out) and then the rows
        long rowsof(string t) => cost.TryGetValue(t, out var d) ? d.rows : 1 << 20; long of(string t) => !cost.TryGetValue(t, out var d) || d.rows >= 1 << 20 ? 1L << 40 : ops ? (d.ops << 20) + d.rows : d.rows;
        var idle = new HashSet<string>(); var cur = s; string at = s.text(); judge([at]); if (rowsof(at) == 1 << 20) return (s, 1 << 20, log, n); (Src s, string t, List<string> log) top = (cur, at, []); var way = new List<(string name, Alt f)>(); var start = s;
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
        for (int round = 0; round < rounds && of(at) > 0 && !over(); round++) {
            var more = new List<(string, string, Alt)>(); try {
                var r = rccmp.compile_and_compare(at, new(flags), va, size, "rt_fn"); if (r.ok == true && r.rows != 0) {     // the allocator, the scheduler and the inliner asked backwards
                    foreach (var (q, t) in rcobjs.texts(at, flags, r)) more.Add(("object", "objects " + q, change(at, t))); foreach (var (q, t) in rcback.steps(at, flags, va, r)) more.Add(("order", q, change(at, t)));
                    if (round == 0) foreach (var (q, t) in rcinl2.texts(at, flags, r)) more.Add(("inline", q, change(at, t)));
                }
            } catch (Exception e) when (e is not SystemExit) { }
            var A = rcbatch.timed("steps", () => tries(cur, [at], more)); long d0 = of(at); string was = at; int help = 0, seen = 0;
            // a part of the steps at a time, each on the text that the part before has left: what one step has put right need not be judged again for every other. A step that changed no row the last time it was tried comes only when the others are done and none of them helped
            foreach (bool late in new[] { false, true }) {
                if (of(at) < d0) break; var L = A.Where(a => idle.Contains(a.name) == late).ToList();
                for (int i = 0; i < L.Count && !over() && of(at) > 0; i += SLICE) {
                    var T = L.Skip(i).Take(SLICE).Select(a => { if (at == was) return a; try { return (a.name, a.f, text: a.f(cur)?.text() ?? at); } catch (Exception e) when (e is not SystemExit) { return (a.name, a.f, text: at); } }).Where(a => a.text != at).ToList();
                    judge(T.Select(a => a.text)); foreach (var a in T) if (cost.TryGetValue(a.text, out var c)) { if (c == cost[at]) idle.Add(a.name); else idle.Remove(a.name); } seen += T.Count;
                    var H = T.Where(a => of(a.text) < of(at)).OrderBy(a => of(a.text)).ToList(); help += H.Count; if (H.Count > 0) together(H);
                }
            }
            if (SAY) print($"sweep round {round}: {rowsof(was)} -> {rowsof(at)} rows, {cost[was].ops} -> {cost[at].ops} operations, {seen} steps, {help} help, {time() - t0:0} s"); if (of(at) < d0 || over()) continue;
            // nothing brings it nearer: a step taken early may stand in the way now. The way again without each of them, and without all that are not missed
            if (way.Count > 1 && way.Count != tidy) { tidy = way.Count; if (without()) { tidy = way.Count; continue; } }
            // the text may have the right rows for the wrong reason. The steps that put operations right are taken although registers and frame move away, then again by rows; twice at most, and the nearest text of all stays the result
            if (trips++ >= 3 || !been.Add(at)) break; ops = true; d0 = of(at); var O = A.Where(a => of(a.text) < d0).OrderBy(a => of(a.text)).Take(120).ToList(); if (O.Count > 0) together(O); bool on = of(at) < d0; ops = false; if (SAY) print($"by operations: {rowsof(was)} -> {rowsof(at)} rows, {cost[was].ops} -> {cost[at].ops} operations, {time() - t0:0} s"); if (!on) break;
        }
        if (SAY) print($"sweep: {n} texts in {time() - t0:0} s, rows {rowsof(s.text())} -> {rowsof(top.t)}, operations {cost[s.text()].ops} -> {cost[top.t].ops}; " + string.Join(", ", rcbatch.spent.OrderByDescending(p => p.Value).Take(12).Select(p => $"{p.Key} {p.Value:0.0}")));
        return (top.s, rowsof(top.t), top.log, n);
    }
}
