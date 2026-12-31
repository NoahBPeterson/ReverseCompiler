using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>repertoire OUT @LIST FOLDER [SECONDS]: TEST SET, measurement only.  Texts whose calculations are right and whose registers, frame or order are not: with the known source as the guide, how near do the steps we have come to its list in front of the register allocator (NColor 10066390)?
/// Every step that brings the list nearer is taken, whatever the lines say.  Near the end and exact: the steps suffice and the search lacks the guide.  Still far away: a source form is missing.  The text it ends with goes to runs/low/ro_OUT, only for listgap to show what is left over: it is made with the answer in hand, so it is no solution and never a start of the reader</summary>
public static class repertoire {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1], to = (string)H[3]; double secs = (long)H[2]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]); var clock = System.Diagnostics.Stopwatch.StartNew(); bool over() => clock.Elapsed.TotalSeconds > secs;
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); if (rctruth.whole(a) is not { } T0 || silent.truth(T0) is not { } B) { res["err"] = "no source"; return res; } string at = s.text(); var W = new rcplace.Work(va, size, fl, at); W.judge([at]); var S = W.known[at]!;
            int d0 = silent.far(at, fl, B) ?? -1, d = d0; res["rows"] = S.rows; res["all"] = (long)S.all; res["was"] = (long)d0; res["tuples"] = (long)B.Values.Sum(); if (d0 < 0) { res["err"] = "no list"; return res; } int taken = 0, single = 0, asked = 0; var names = new Lst<Val>(); bool full = true; long best = S.rows;
            for (int round = 0; round < 4 && !over() && d > 0; round++) {
                var T = rcread.places(s, va, size, fl, W.ask, true, false).Concat(rcplace.asked2(s, va, size, fl)).DistinctBy(t => t.text).ToList(); foreach (var part in T.Chunk(240)) W.judge(part.Select(t => t.text)); T = T.Where(t => W.known.GetValueOrDefault(t.text) is { } q && q.all <= S.all).ToList();
                var G = new List<(int gain, string name, Alt f)>(); foreach (var t in T.Select((t, i) => (t, i)).OrderBy(q => q.i % 11).Select(q => q.t)) { if (over()) { full = false; break; } asked++; if (silent.far(t.text, fl, B) is { } e && e < d) G.Add((d - e, t.name, t.f)); } if (round == 0) single = G.Count; if (G.Count == 0) break; int before = d;
                foreach (var g in G.OrderByDescending(g => g.gain)) { if (rcplace.apply(s, [g.f]) is not { } u || u.text() == at) continue; W.judge([u.text()]); if (W.known.GetValueOrDefault(u.text()) is not { } q || q.all > S.all || silent.far(u.text(), fl, B) is not { } e || e >= d) continue; (s, at, d) = (u, u.text(), e); taken++; names.Add(g.name); best = Math.Min(best, q.rows); if (q.rows == 0) break; }
                S = W.known[at]!; if (S.rows == 0 || d == before) break;
            }
            System.IO.File.WriteAllText($"{to}/{a}.cpp", at); res["now"] = (long)d; res["after"] = S.rows; res["best"] = best; res["single"] = (long)single; res["taken"] = (long)taken; res["asked"] = (long)asked; res["whole"] = full ? 1L : 0L; res["steps"] = Val.Of(names); res["secs"] = (long)clock.Elapsed.TotalSeconds;
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        string from = System.IO.Path.GetFullPath(argv[2]).Replace('\\', '/'); long secs = argv.Count > 3 ? int64(argv[3]) : 240; var A = read(argv[1].TrimStart('@')).Words().Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new Lst<Val>(); string to = rcpath.in_project($"runs/low/ro_{argv[0]}"); System.IO.Directory.CreateDirectory(to);
        foreach (var z in Pool.map("scripts.repertoire.f", A.Select(a => (object?)new Lst<Val> { a, from, secs, to }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(Val.Of(o)); print($"{o["addr"]} {o["size"]} B: list {o.Get("was")} -> {o.Get("now")} of {o.Get("tuples")}, rows {o.Get("rows")} -> {o.Get("after")} (best {o.Get("best")}), {o.Get("single")} steps nearer alone, {o.Get("taken")} taken, {o.Get("asked")} asked{((o.Get("whole") as object)?.ToString() == "0" ? " (time)" : "")}, {o.Get("secs")} s {o.Get("err")}"); }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(Val.Of(R)));
    }
}
