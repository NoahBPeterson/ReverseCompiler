namespace scripts;
using model;

/// <summary>trips OUT NAME LIST.tsv [K] [E]: the round trip of the probe files, asked for decisions.  NAME = result of `first` over the probes, LIST = address, size, file (below runs/low).  For every file the K smallest
/// probes whose first text is not exact and E exact ones (control) are taken: the file is compiled once, the reader's texts one by one, both stopped at the optimizer (GlobalOptimize 1009c270); from there the proven model goes
/// on to the bytes and notes every branch it takes (as in `decisions`).  runs/low/OUT.json: [address, size, rows, {file.method:branch: [times for the source, for the text]} or none, why none, file].
/// The probes were written branch by branch for the forward model, so a branch only the source takes is a decision the reader cannot take back.  Needs RCEXT=probe</summary>
public static class trips {
    static Dictionary<string, Dictionary<string, long>> marks(string text, Lst<string> flags, HashSet<string> names, Lst<string>? inc, out string err) {
        var got = new Dictionary<string, Dictionary<string, long>>(); string e = ""; var t = new rctrace.Tracer(); Mem.placed = true;
        t.on(0x1009c270, (q, c) => {
            var m = new Mem(q, c); string n = q.cstr(q.u32(q.u32(m.func) + 4), 400); if (!names.Contains(n) || got.ContainsKey(n)) return 1; Mem.hits.Clear();
            try { BytesFromOptimizer.run(m); } catch (NoCode) { } catch (Exception x) { e = errname(x) + " " + x.Message.Cut(0, 120); return 1; }
            got[n] = Mem.hits.ToDictionary(z => z.Key, z => z.Value); return 1;
        }, (q, c, s) => { });
        var r = t.run(text, flags, inc, timeout: 60); if (got.Count == 0 && e == "") e = (long)r["rc"] != 0 ? "does not compile" : "not stopped"; err = e; return got;
    }
    /// <summary>[file, [[address, size, rows, name in the object]]]</summary>
    public static object? f(Val q) {
        string file = (string)q[0]; var P = q[1].As<Lst<Val>>()!; var R = new Lst<Val>(); string root = rcpath.in_project("local/vs2012/");
        Val no(Val p, string why) => Val.Of(new Lst<Val> { p[0], p[1], p[2], Val.None, why, file });
        try {
            string text = System.Text.Encoding.Latin1.GetString(System.IO.File.ReadAllBytes(rcpath.in_project("runs/low/" + file))); var m = re.compile(@"(?m)^//\s*flags?:?\s*(/[^\r\n]*)$").search(text);
            Lst<string> fl = ["/nologo", "/c", "/O2", "/Gy", "/GS-", "/MD", "/EHsc", "/GR", "/W0", .. (m is null ? [] : m.g(1).Split(' ', StringSplitOptions.RemoveEmptyEntries))];
            Lst<string> inc = [root + "Program Files/Microsoft Visual Studio 11.0/VC/include", root + "Windows Kits/8.0/Include/shared", root + "Windows Kits/8.0/Include/um"];
            var T = marks(text, fl, P.Select(p => (string)p[3]).ToHashSet(), inc, out string e1);
            foreach (var p in P) {
                if (!T.TryGetValue((string)p[3], out var t)) { R.Add(no(p, "source: " + e1)); continue; }
                string mine; try { mine = rcread.start((string)p[0]); } catch (Exception e) { R.Add(no(p, "reader: " + errname(e) + " " + e.Message.Cut(0, 100))); continue; }
                var M = marks(mine, [.. rcpe.EXT!.flags, "/w"], ["rt_fn"], null, out string e2); if (!M.TryGetValue("rt_fn", out var u)) { R.Add(no(p, "text: " + e2)); continue; }
                var o = new Obj(); foreach (string k in t.Keys.Union(u.Keys).Order(StringComparer.Ordinal)) o[k] = Val.Of(new Lst<Val> { t.GetValueOrDefault(k), u.GetValueOrDefault(k) });
                R.Add(Val.Of(new Lst<Val> { p[0], p[1], p[2], Val.Of(o), "", file }));
            }
        } catch (Exception e) { foreach (var p in P.Cut(R.Count)) R.Add(no(p, errname(e) + " " + e.Message.Cut(0, 160))); }
        return R;
    }
    public static void main(Lst<string> argv) {
        int K = argv.Count > 3 ? (int)int64(argv[3], 10) : 6, E = argv.Count > 4 ? (int)int64(argv[4], 10) : 2; var F = new Dictionary<string, string>(); foreach (string l in System.IO.File.ReadLines(argv[2])) { var c = l.Split('\t'); F[c[0]] = c[2]; }
        var by = new Dictionary<string, List<Val>>(); foreach (var r in Json.load(rcpath.in_project($"runs/low/{argv[1]}.json")).As<Lst<Val>>()!) if (F.TryGetValue((string)r[0], out var f)) { if (!by.TryGetValue(f, out var l)) by[f] = l = []; l.Add(r); }
        var W = new List<object?>(); foreach (var (f, l) in by) {
            var bad = l.Where(r => !r[2].IsNone && (long)r[2] != 0).OrderBy(r => (long)r[1]).Take(K); var good = l.Where(r => !r[2].IsNone && (long)r[2] == 0).OrderByDescending(r => (long)r[1]).Take(E);
            var P = new Lst<Val>(); foreach (var r in bad.Concat(good)) if (rcpe.EXT!.c.one("select deco from fn where addr=?", int64((string)r[0], 16)) is { } n && n[0].IsStr) P.Add(Val.Of(new Lst<Val> { r[0], r[1], r[2], ((string)n[0]).SplitBy("@@p")[0] })); if (P.Count > 0) W.Add(new Tup(f, Val.Of(P)));
        }
        heavy.turn(); double t0 = time(); var A = new Lst<Val>(); foreach (var r in Pool.map("scripts.trips.f", W, game.procs, 200)) if (r.As<Lst<Val>>() is { } l) foreach (var x in l) A.Add(x);
        Json.dump(A, rcpath.in_project($"runs/low/{argv[0]}.json")); print($"{W.Count} files, {A.Count} probes, {A.Count(x => !x[3].IsNone)} compared, {time() - t0:0} s");
    }
}
