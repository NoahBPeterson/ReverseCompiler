namespace scripts;
using model;

/// <summary>hidden OUT @LIST FOLDER [SECONDS]: the texts of a folder (ADDR.cpp) through level 2 (rchidden.best); the texts it ends with go to runs/low/hid_OUT.  From the bytes alone</summary>
public static class hidden {
    public static object? f(Val H) {
        string a = (string)H[0], file = (string)H[1], to = (string)H[3]; double secs = (long)H[2]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a)]);
        try {
            string t = new rcread.Src(read(file)).text(); var fl = game.flags(a); var r = rcbatch.run([(0L, t, va, size)], fl)[0L]!; if (r.ok != true) { res["err"] = "text"; return res; } res["rows"] = r.rows; if (r.rows == 0) { res["after"] = 0L; return res; }
            if (secs == 0) { var w = rchidden.ask(t, fl, r.G!, r.O!, 60, true, r.obj, r.name); res["after"] = r.rows; if (w is null) { res["err"] = "no list"; return res; } res["left"] = w.left; res["n"] = w.decisions; res["wrong"] = w.wrongs.Count; res["lives"] = w.lives.Count(o => o.goal is not ("?" or "many") && o.goal != o.got) + w.lives.Count(o => o.goal == "many");
                res["log"] = $" {w.left} {w.decisions} decisions, {w.wrongs.Count} wrong: " + string.Join("; ", w.wrongs.Select(x => $"{x.why} {x.name}@{string.Join(",", x.lines.Take(2))} {x.got}>{x.goal} ({x.seen})")); return res; }
            var (u, q, log) = rchidden.best(t, va, size, fl, r, secs); res["after"] = q.rows; res["log"] = log; System.IO.File.WriteAllText($"{to}/{a}.cpp", u);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); if (env("PV_STACK") == "1") res["at"] = e.StackTrace; }
        return res;
    }
    /// <summary>the list in front of the allocator of one text: values and where they sit</summary>
    static (List<Dictionary<(string, bool), long>> at, List<ColorWhy.One> lives, List<long> lines, List<string> list)? seats(string text, Lst<string> fl, string name) {
        var t = new rctrace.Tracer(); (List<Dictionary<(string, bool), long>>, List<ColorWhy.One>, List<long>, List<string>)? res = null; bool done = false; string why = "";
        t.on(0x10066390, (q, c) => { if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 4000) != name) return 1; done = true; try { var all = prelist.lines(m); var w = new ColorWhy(m, _ => []); var (x, y) = w.seats(); res = (x, y, w.lineof, all); } catch (Exception e) when (e is NotImplementedException or MemoryError or InvalidOperationException) { why = e.Message; } return 1; }, (q, c, s) => { });
        t.run(text, fl, timeout: 200); return res;
    }
    /// <summary>hidden truth OUT @LIST FOLDER: the values of our text beside the ones of the known source, in front of the register allocator.  runs/low/OUT.json: {addr, rows, n, paired, ours: [no, first, last, seen, prio, type, got, name], true: [..], pairs: [ours, true, how often], olist / tlist: the two lists}</summary>
    public static object? g(Val H) {
        string a = (string)H[0], file = (string)H[1]; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var res = new Obj([("addr", a), ("size", size)]);
        try {
            if (rctruth.whole(a) is not { } W) { res["err"] = "no source"; return res; } string t = new rcread.Src(read(file)).text(); var fl = game.flags(a); var r = rcbatch.run([(0L, t, va, size)], fl)[0L]; if (r?.obj is null || r.G is null || r.O is null) { res["err"] = "text"; return res; } res["rows"] = r.rows;
            if (new rcrun.Against(va, size, t).partners(r.obj, r.name!) is not { } P) { res["err"] = "no pairs"; return res; } if (seats(t, new(fl), "rt_fn") is not { } M) { res["err"] = "no list of ours"; return res; } if (seats(System.IO.File.ReadAllText(W.file), W.flags + ["/w"], W.name) is not { } S) { res["err"] = "no true list"; return res; }
            bool fill(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop"); var G = r.G.Where(g => !fill(g)).ToList(); var O = r.O.Where(g => !fill(g)).ToList(); res["n"] = (long)O.Count; if (G.Count != S.at.Count || O.Count != M.at.Count) { res["err"] = $"lists {G.Count}/{S.at.Count} {O.Count}/{M.at.Count}"; return res; }
            var ig = new Dictionary<ulong, int>(); for (int i = 0; i < G.Count; i++) ig[(ulong)G[i].addr] = i; var N = new Dictionary<(long, long), long>(); long paired = 0;
            for (int j = 0; j < O.Count; j++) if (P.TryGetValue((ulong)(O[j].addr - r.O[0].addr), out var x) && ig.TryGetValue(x.at, out int i)) { paired++; foreach (var ((reg, w), no) in M.at[j]) if (rcrun.seat(x.regs, reg, w, out var y) && S.at[i].TryGetValue((y, w), out long b)) N[(no, b)] = N.GetValueOrDefault((no, b)) + 1; }
            // the places that differ, with the lines of both sources they come from
            var Q = new rcrun.Against(va, size, t); if (Q.cuts(r.obj, r.name!) is { } C) {
                var oj = new Dictionary<ulong, int>(); for (int j = 0; j < O.Count; j++) oj[(ulong)(O[j].addr - r.O[0].addr)] = j; Val V(IEnumerable<long> X) => Val.Of(new Lst<Val>(X.Select(x => (Val)x)));
                res["cuts"] = Val.Of(new Lst<Val>(C.Select(c => Val.Of(new Lst<Val> { c.what, V(c.at.Where(oj.ContainsKey).Select(a => (long)oj[a])), V(c.there.Where(ig.ContainsKey).Select(a => (long)ig[a])), V(Q.around(c).Where(oj.ContainsKey).Select(a => (long)oj[a])), c.weight, (Q.starts(c) ? "" : "(follows) ") + Q.kind(c) })))); res["oline"] = V(M.lines); res["tline"] = V(S.lines);
                res["otext"] = Val.Of(new Lst<Val>(O.Select(g => (Val)(g.mn + " " + g.ops)))); res["ttext"] = Val.Of(new Lst<Val>(G.Select(g => (Val)(g.mn + " " + g.ops))));
            }
            Val list(List<ColorWhy.One> L) => Val.Of(new Lst<Val>(L.Select(o => Val.Of(new Lst<Val> { o.no, o.first, o.last, o.seen, o.prio, o.type, o.got, o.tag, o.partner, Val.Of(new Lst<Val>(o.lines.Distinct().Select(x => (Val)x))) }))));
            res["file"] = W.file; res["name"] = W.name; res["paired"] = paired; res["g"] = (long)G.Count; res["ours"] = list(M.lives); res["true"] = list(S.lives); res["olist"] = Val.Of(new Lst<Val>(M.list.Select(l => (Val)l))); res["tlist"] = Val.Of(new Lst<Val>(S.list.Select(l => (Val)l))); res["pairs"] = Val.Of(new Lst<Val>(N.Select(q => Val.Of(new Lst<Val> { q.Key.Item1, q.Key.Item2, q.Value }))));
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 200); if (env("PV_STACK") == "1") res["at"] = e.StackTrace; }
        return res;
    }
    public static void main(Lst<string> argv) {
        if (argv[0] == "truth") {
            var B = argv[2].StartsWith("0x") ? [argv[2]] : read(argv[2].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); var Q = Pool.map("scripts.hidden.g", B.Where(a => System.IO.File.Exists($"{argv[3]}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, System.IO.Path.GetFullPath($"{argv[3]}/{a}.cpp") }).ToList(), game.procs).ToLst();
            Json.dump(Q, rcpath.in_project($"runs/low/{argv[1]}.json")); print($"{Q.Count} texts"); return;
        }
        var A = argv[1].StartsWith("0x") ? [argv[1]] : read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); long secs = argv.Count > 3 ? long.Parse(argv[3]) : 60; var R = new List<Obj>(); string to = rcpath.in_project($"runs/low/hid_{argv[0]}"); System.IO.Directory.CreateDirectory(to);
        foreach (var z in Pool.map("scripts.hidden.f", A.Where(a => System.IO.File.Exists($"{argv[2]}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, System.IO.Path.GetFullPath($"{argv[2]}/{a}.cpp"), secs, to }).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(o); print($"{o["addr"]} {o.Get("rows")} -> {o.Get("after")} {o.Get("err")}{o.Get("log")}"); }
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o))))); var T = R.Where(o => o.Has("after")).ToList(); print($"{R.Count} texts, exact {T.Count(o => (long)o["rows"]! == 0)} -> {T.Count(o => (long)o["after"]! == 0)}, nearer {T.Count(o => (long)o["after"]! < (long)o["rows"]!)}, rows {T.Sum(o => (long)o["rows"]!)} -> {T.Sum(o => (long)o["after"]!)}");
    }
}
