using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>combo OUT @LIST FOLDER [SECONDS]: do two steps together solve what no single one does, when one of the two leaves the finished code as it is?  Level 2 (rcplace.registers) pairs only steps that change the code.  A silent step counts when it changes the list in front of the register
/// allocator (NColor 10066390); one of each different list is put together with every step that changes the code, then with the other silent ones.  From the bytes alone; result {addr, size, rows, best, exact, silent, lists, visible, texts}, the best text in runs/low/co_OUT</summary>
public static class combo {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1], to = (string)H[3]; double secs = (long)H[2]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]); var clock = System.Diagnostics.Stopwatch.StartNew(); bool over() => clock.Elapsed.TotalSeconds > secs;
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); var fl = game.flags(a); string at = s.text(); var W = new rcplace.Work(va, size, fl, at); W.judge([at]); var S = W.known[at]!; res["rows"] = S.rows; res["left"] = (long)S.all;
            var T = rcread.places(s, va, size, fl, W.ask, true, false).Concat(rcplace.asked2(s, va, size, fl)).DistinctBy(t => t.text).ToList(); foreach (var p in T.Chunk(240)) W.judge(p.Select(t => t.text)); T = T.Where(t => W.known.GetValueOrDefault(t.text) is { } q && q.all <= S.all + 2).ToList();
            var E = T.Where(t => W.known[t.text]!.code != S.code).OrderBy(t => W.known[t.text]!.rows).DistinctBy(t => W.known[t.text]!.code).ToList(); var Q = T.Where(t => W.known[t.text]!.code == S.code).ToList(); res["steps"] = clock.Elapsed.TotalSeconds;
            string key(string t) => prelist.list(t, fl, "rt_fn") is { } L ? string.Join("\n", L) : ""; var lists = new HashSet<string> { key(at) }; var N = new List<(string name, Alt f, string text)>(); foreach (var t in Q.Select((t, i) => (t, i)).OrderBy(q => q.i % 7).Select(q => q.t)) { if (clock.Elapsed.TotalSeconds > secs / 3) break; if (key(t.text) is { Length: > 0 } k && lists.Add(k)) N.Add(t); }
            res["silent"] = (long)Q.Count; res["lists"] = (long)N.Count; res["visible"] = (long)E.Count; res["listed"] = clock.Elapsed.TotalSeconds; string best = at; long br = S.rows; string how = ""; int texts = 0; long alone = T.Count == 0 ? S.rows : T.Min(t => W.known[t.text]!.rows); res["alone"] = alone;
            void put(IEnumerable<(string name, string text)> P) { foreach (var part in P.Where(p => !W.known.ContainsKey(p.text)).DistinctBy(p => p.text).Chunk(120)) { if (over() || br == 0) return; W.judge(part.Select(p => p.text)); texts += part.Length; foreach (var p in part) if (W.known.GetValueOrDefault(p.text) is { } k && k.rows < br) { br = k.rows; best = p.text; how = p.name; } } }
            IEnumerable<(string name, string text)> two(IEnumerable<((string name, Alt f, string text) a, (string name, Alt f, string text) b)> P) { foreach (var (x, y) in P) { if (over()) yield break; if ((rcplace.apply(s, [x.f, y.f]) ?? rcplace.apply(s, [y.f, x.f])) is { } u) yield return (x.name + " + " + y.name, u.text()); } }
            // the visible steps that leave few lines first, against every silent list
            put(two(E.Chunk(12).SelectMany(c => N.SelectMany(n => c.Select(e => (n, e)))))); res["first"] = br; put(two(N.SelectMany((n, i) => N.Skip(i + 1).Select(m => (n, m))))); res["best"] = br; res["how"] = how; res["texts"] = (long)texts; res["secs"] = clock.Elapsed.TotalSeconds; res["whole"] = over() ? 0L : 1L; System.IO.File.WriteAllText($"{to}/{a}.cpp", best);
        } catch (Exception e) when (e is not SystemExit) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); } return res;
    }
    public static void main(Lst<string> argv) {
        string from = System.IO.Path.GetFullPath(argv[2]).Replace('\\', '/'); long secs = argv.Count > 3 ? int64(argv[3]) : 300; var A = read(argv[1].TrimStart('@')).Words().Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).ToList(); var R = new Lst<Val>(); string to = rcpath.in_project($"runs/low/co_{argv[0]}"); System.IO.Directory.CreateDirectory(to);
        foreach (var z in Pool.map("scripts.combo.f", A.Select(a => (object?)new Lst<Val> { a, from, secs, to }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(Val.Of(o)); print($"{o["addr"]} {o["size"]} B: rows {o.Get("rows")}, best single {o.Get("alone")}, with a silent one {o.Get("first")}, best {o.Get("best")}; silent {o.Get("silent")} ({o.Get("lists")} lists), visible {o.Get("visible")}, {o.Get("texts")} texts{((o.Get("whole") as object)?.ToString() == "0" ? " (time)" : "")}; {((o.Get("how") as object)?.ToString() ?? "").Cut(0, 150)} {o.Get("err")}"); }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(Val.Of(R)));
    }
}
