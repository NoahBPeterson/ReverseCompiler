namespace scripts;
using model;

/// <summary>decisions OUT PROJECT:ADDR|PROJECT@FILE|PROJECT@FILE.jsonl ..: which decisions of the compiler the reader's text does not repeat.  The function's own source and the reader's text (its first one, or that of a result file) are stopped in front of the optimizer
/// (GlobalOptimize 1009c270); from there the proven model goes on to the bytes, and every branch it takes leaves a mark.  runs/low/OUT.json: [[project:address, size, rows the text is off, {file.method: branch: [times for the source, times for the text]}, error]].
/// A branch the source takes and the text does not is a decision without a way back.  A test set: it ranks the routines to read</summary>
public static class decisions {
    internal static Dictionary<string, long>? marks(string text, Lst<string> flags, string name, out string err) {
        Dictionary<string, long>? got = null; string e = ""; var t = new rctrace.Tracer(); Mem.placed = true;
        t.on(0x1009c270, (q, c) => {
            var m = new Mem(q, c); if (got is not null || q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; Mem.hits.Clear();
            try { BytesFromOptimizer.run(m); } catch (NoCode) { } catch (Exception x) { e = errname(x) + " " + x.Message.Cut(0, 120); } got = Mem.hits.ToDictionary(z => z.Key, z => z.Value); return 1;
        }, (q, c, s) => { });
        var r = t.run(text, flags, timeout: 40); if (got is null && e == "") e = (long)r["rc"] != 0 ? "does not compile" : "not stopped"; err = e; return got;
    }
    /// <summary>[project, address, text or none, rows]</summary>
    public static object? f(Val q) {
        string p = (string)q[0]; long a = int64((string)q[1], 16); string at = p + ":" + hex(a); levels.turn(p); long z = levels.size(p, a); Tup no(string why) => new(at, z, Val.None, Val.None, why);
        try {
            var t = levels.truths(p, [(Val)a])[a]; if (t.first is null || t.rows != 0) return no("no list"); if (t.first.rows.Any(y => y.op is 0x579 or 0x57d)) return no("exception states"); var fl = t.flags! + ["/w"];
            string text; Val rows = q[3]; if (q[2].IsStr) text = (string)q[2]; else { text = rcread.start(hex(a)); var r = rcbatch.run([((Val)0L, text, a, z)], p == "game" ? game.flags(hex(a)) : rcpe.EXT!.flags)[0L]; rows = r.G is null || r.O is null ? Val.None : rcread.dist(r); }
            var T = marks(t.text!, fl, t.name!, out string e1); if (T is null || e1 != "") return no("source: " + e1); var M = marks(text, fl, "rt_fn", out string e2); if (M is null || e2 != "") return no("text: " + e2);
            var o = new Obj(); foreach (string k in T.Keys.Union(M.Keys).Order(StringComparer.Ordinal)) o[k] = Val.Of(new Lst<Val> { T.GetValueOrDefault(k), M.GetValueOrDefault(k) }); return new Tup(at, z, rows, Val.Of(o), "");
        } catch (Exception e) { return no(errname(e) + " " + e.Message.Cut(0, 160)); }
    }
    public static void main(Lst<string> argv) {
        var W = new List<object?>(); foreach (string x in argv.Cut(1)) {
            if (x.Contains('@')) { var p = x.SplitBy("@", 1); foreach (string l in System.IO.File.ReadLines(p[1])) { if (l.Trim() == "") continue; if (p[1].EndsWith(".jsonl")) { var r = Json.loads(l).As<Obj>()!; if (r.Get("text").IsStr) W.Add(new Tup(p[0], r.Str("addr"), r.Str("text"), r.Get("rows"))); } else W.Add(new Tup(p[0], l.Trim().SplitBy(" ")[0], Val.None, Val.None)); } }
            else { var p = x.SplitBy(":"); W.Add(new Tup(p[0], p[1], Val.None, Val.None)); }
        }
        heavy.turn(); double t0 = time(); var R = Pool.map("scripts.decisions.f", W, game.procs, 90).ToLst(); Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json"));
        print($"{R.Count} functions, {R.Count(r => r.As<Lst<Val>>() is { Count: > 3 } l && !l[3].IsNone)} compared, {time() - t0:0} s");
    }
}
