namespace scripts;
using model;

/// <summary>births SAMPLE|ADDR.. [LO HI] [text=FILE.json] [out=NAME]: which pass made the instructions that the text has too much. For the first text of each function (or the stored one) the machine code is matched with the function's; every
/// instruction of ours without a partner is followed back through the compiler's lists to the first one that holds it: the front end's list (GlobalOptimize 1009c270), the optimized one (dop2_Codegen 100971a0), the lowered one
/// (dop2_PostLowerPreRegAllocGlobalOpts 10081d70), the one in front of the register allocator (NColor 10066390), or none of them (the allocator and what follows). From the bytes alone</summary>
public static class births {
    static readonly (long at, string name)[] POINTS = [(0x1009c270, "front"), (0x100971a0, "optimizer"), (0x10081d70, "lowering"), (0x10066390, "late optimizer")];
    static readonly Lazy<Dictionary<string, string>> TEXTS = new(() => { var D = new Dictionary<string, string>(); if (env("BI_TEXT") is { Length: > 0 } p) foreach (var (k, v) in Json.loads(read(p)).As<Obj>()!.Items) if (v.IsStr) D[(string)k!] = (string)v!; return D; });
    static string blind(rccmp.GI g) => rcread.REG.sub("R", System.Text.RegularExpressions.Regex.Replace(g.key, @"\[(rsp|rbp)[^\]]*\]", "[F]"));
    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]);
        try {
            long va = Convert.ToInt64(a[2..], 16), size = game.functions().First(z => z.va == va).size; string text = TEXTS.Value.TryGetValue(a, out var t0) ? t0 : rcread.start(a); var fl = new Lst<string>(game.flags(a)); var r = rcbatch.run(new([((Val)0L, text, va, size)]), fl).Get((Val)0L);
            if (r is null || r.ok != true || r.O is null || r.G is null) { res["state"] = "text"; return res; } res["rows"] = r.rows; res["size"] = size; if (r.rows == 0) { res["state"] = "exact"; return res; }
            var O = new Lst<rccmp.GI>(r.O.Where(g => !filler(g))); var G = new Lst<rccmp.GI>(r.G.Where(g => !filler(g)));
            var seen = new Dictionary<long, (int k, long op, long line, string say)>(); List<long>? L = null; var t = new rctrace.Tracer(); string left = "not met"; var last = new HashSet<int>();
            for (int k = 0; k < POINTS.Length; k++) { int at = k; t.on(POINTS[k].at, (q, c) => {
                var m = new Mem(q, c); if (last.Contains(at) || q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; last.Add(at); var here = new HashSet<long>();
                foreach (var x in m.list()) if (x.instr) { here.Add(x.p); if (!seen.ContainsKey(x.p)) seen[x.p] = (at, x.op, x.line, ""); }
                foreach (long p in seen.Keys.Where(p => !here.Contains(p)).ToList()) seen.Remove(p);                          // the place in memory was given back
                if (at == POINTS.Length - 1) { var w = new ColorWhy(m, Z => { L = Z; return null; }); try { w.objects((_, _) => ""); left = ""; } catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException) { left = errname(e) + " " + e.Message.Cut(0, 80); } }
                return 1; }, (q, c, s) => { }); }
            t.run(text, fl, timeout: 100); if (L is null || L.Count != O.Count) { res["state"] = "no list"; res["err"] = left + " " + (L?.Count ?? 0) + " " + O.Count; return res; }
            var of = O.Select(blind).ToLst(); var gf = G.Select(blind).ToLst(); var extra = new Lst<object?>(); var miss = new Lst<object?>();
            foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(of, gf, autojunk: false).get_opcodes()) {
                if (tag == "equal") continue; var A = range(i1, i2).ToList(); var B = range(j1, j2).ToList(); foreach (long i in A.ToList()) if (B.FindIndex(j => gf[j] == of[i]) is >= 0 and var z) { A.Remove(i); B.RemoveAt(z); }   // only in another order
                foreach (long i in A) { var s = seen.TryGetValue(L[(int)i], out var q) ? q : (POINTS.Length, 0, 0, ""); extra.Add(new Lst<object?>([of[i], s.Item1 < POINTS.Length ? POINTS[s.Item1].name : "registers and later", s.Item2, s.Item3])); }
                foreach (long j in B) miss.Add(gf[j]);
            }
            res["state"] = "ok"; res["ours"] = O.Count; res["all"] = Val.Of(new Obj(L.GroupBy(p => seen.TryGetValue(p, out var q) ? POINTS[q.k].name : "registers and later").Select(g => (g.Key, (Val)(long)g.Count())).ToArray())); res["text"] = text; res["extra"] = Val.Of(extra); res["miss"] = Val.Of(miss);
        } catch (Exception e) { res["state"] = "error"; res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = argv.Where(x => !x.Contains('=')).SelectMany(n => n.StartsWith("0x") ? [n] : System.IO.File.Exists(n) ? read(n).Split((char[])['\n', '\r', ' '], StringSplitOptions.RemoveEmptyEntries).ToList() : rcprint.sample(n)).Distinct().ToList(); var all = new List<Obj>();
        foreach (var z in Pool.map("scripts.births.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        foreach (var g in all.GroupBy(o => o.Str("state") + (o.Get("err").IsStr ? " " + o.Str("err").Split(' ')[0] : "")).OrderByDescending(g => g.Count())) print($"{g.Count(),4} {g.Key}  {string.Join(" ", g.Take(4).Select(o => o.Str("addr")))}");
        if (argv.FirstOrDefault(x => x.StartsWith("out=")) is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name[4..]}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
