namespace scripts;
using model;

/// <summary>listfacts FILE.json KEY,KEY.. [n=N] [skip=N] [show=N] [out=NAME] [depth=N]: functions whose first text gives nearly the right bytes (FILE: key -> [[rows, size, address], ..]): which facts of the list in front of the register allocator explain the
/// difference (model.ListFacts). No known source is needed; the game's bytes are the only judge</summary>
public static class listfacts {
    static int rows(List<string> a, List<string> b) {
        if (a.SequenceEqual(b)) return 0; int n = 0; foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(new Lst<string>(a), new Lst<string>(b), autojunk: false).get_opcodes()) if (tag != "equal") n += (int)Math.Max(i2 - i1, j2 - j1); return n;
    }
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16); int depth = (int)(long)H[2]; var res = new Obj([("addr", a), ("size", size)]);
        try {
            string text = H.As<Lst<Val>>()!.Count > 3 ? (string)H[3]! : rcread.start(a); var fl = game.flags(a); var raw = rcpe.image().read(va, size); var G = rccmp.game(va, size); static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop"); var want = G.Where(g => !filler(g)).Select(g => g.key).ToList();
            schedwhy.stop(text, fl, 0x10066390, m => {
                int runs = 0; var w = new ListFacts(m, K => {
                    var code = new Bytes(K.Select(k => (byte)Math.Max(k, 0)).ToArray()); var have = rccmp.MD.disasm(code, va).Select(i => rccmp._mk(i, va, va + K.Count)).Where(g => !filler(g)).Select(g => g.key).ToList(); if (runs++ == 0 && env("LF_SHOW") == "1") { var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn"); var obj = r.O!.Where(g => !filler(g)).Select(g => g.key).ToList(); print($"model against object: {rows(obj, have)} rows"); print("   " + string.Join(" ", K.Select(k => k < 0 ? "??" : k.ToString("x2")))); print("   " + string.Join(" ", r.O!.SelectMany(g => g.raw.b).Select(b => b.ToString("x2")))); foreach (var (x, y) in obj.Zip(have)) if (x != y) print($"   object {x}   |   model {y}"); } int n = rows(want, have); bool same = n == 0 && K.Count == size;
                    if (same) for (int i = 0; i < K.Count; i++) if (K[i] >= 0 && K[i] != raw[i]) { same = false; break; } if (n == 0 && !same) n = 1; return (n, same);
                });
                if (env("LF_SHOW") == "1") w.watch = q => print("   " + q); w.run(depth); res["solved"] = w.solved; res["first"] = w.first; res["best"] = w.best; res["tried"] = w.tried; res["failed"] = w.failed; res["found"] = Val.Of(new Lst<object?>(w.found.Select(x => (object?)x))); if (w.error != "") res["error"] = w.error;
            }); res["text"] = text;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); }
        return res;
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault(); long depth = long.Parse(opt("depth") ?? "4"); double t0 = time();
        var W = argv.Where(x => !x.Contains('=')).ToList(); var A = new List<object?>(); if (W[0].StartsWith("0x")) foreach (string a in W) A.Add(new Lst<Val>([a, game.functions().First(f => f.va == Convert.ToInt64(a[2..], 16)).size, depth]));
        else { var J = Json.loads(read(W[0])).As<Obj>()!; foreach (string k in W[1].Split(',')) foreach (var z in J[k].As<Lst<Val>>()!) A.Add(new Lst<Val>([z[2], z[1], depth])); }
        A = A.Skip(int.Parse(opt("skip") ?? "0")).Take(int.Parse(opt("n") ?? "100000")).ToList(); int show = int.Parse(opt("show") ?? "0"); var all = new List<Obj>(); foreach (var z in Pool.map("scripts.listfacts.f", A, game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        var bad = all.Where(o => o.Has("err")).ToList(); print($"{all.Count} functions, {bad.Count} without an answer: " + string.Join("; ", bad.GroupBy(o => o.Str("err").Cut(0, 60)).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}")));
        var T = all.Where(o => !o.Has("err")).ToList(); print($"explained: {T.Count(o => (bool)o["solved"]!)} of {T.Count}, right already {T.Count(o => o.Long("first") == 0)}, nearer {T.Count(o => !(bool)o["solved"]! && o.Long("best") < o.Long("first"))}, tries {T.Sum(o => o.Long("tried"))}, failed {T.Sum(o => o.Long("failed"))}, {time() - t0:0} s");
        foreach (var g in T.Where(o => (bool)o["solved"]!).GroupBy(o => string.Join(" + ", o["found"].As<Lst<Val>>()!.Select(x => string.Join(" ", ((string)x!).Split(' ').TakeWhile(q => !q.StartsWith('v') && !q.StartsWith('#') && !q.StartsWith('@') && q != "memory"))))).OrderByDescending(g => g.Count()).Take(24)) print($"  {g.Count(),4} {g.Key}   {g.First().Str("addr")}");
        foreach (var o in T.Take(show)) print($"{o.Str("addr")} {o["size"]} rows {o["first"]} -> {o["best"]} tried {o["tried"]} failed {o["failed"]}: {string.Join(" ; ", o["found"].As<Lst<Val>>()!.Select(x => (string)x!))}   {(o.Has("error") ? o.Str("error").Cut(0, 120) : "")}");
        if (opt("out") is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
