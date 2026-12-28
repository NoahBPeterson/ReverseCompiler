namespace scripts;
using model;

/// <summary>colorwhy FILE.json KEY,KEY.. [n=N] [show=N] [out=NAME]: functions whose first text gives the right instructions with other registers (FILE: key -> [[rows, size, address], ..]).  The register allocator is asked backwards
/// (model.ColorWhy): which lifetime has the first wrong register, and what has to be different in front of the allocator.  No known source is needed</summary>
public static class colorwhy {
    static readonly string[] WHOLE = ["rax", "rcx", "rdx", "rbx", "rsp", "rbp", "rsi", "rdi"]; static readonly Dictionary<string, string> NAMES = names();
    static Dictionary<string, string> names() {
        var D = new Dictionary<string, string>(); string[] n4 = ["eax", "ecx", "edx", "ebx", "esp", "ebp", "esi", "edi"], n2 = ["ax", "cx", "dx", "bx", "sp", "bp", "si", "di"], n1 = ["al", "cl", "dl", "bl", "spl", "bpl", "sil", "dil"];
        for (int i = 0; i < 8; i++) { D[WHOLE[i]] = D[n4[i]] = D[n2[i]] = D[n1[i]] = "r" + i; } for (int i = 0; i < 4; i++) D[new[] { "ah", "ch", "dh", "bh" }[i]] = "r" + i;
        for (int i = 8; i < 16; i++) foreach (string e in new[] { "", "d", "w", "b" }) D[$"r{i}{e}"] = "r" + i; for (int i = 0; i < 16; i++) D["xmm" + i] = D["ymm" + i] = "x" + i; return D;
    }
    static readonly System.Text.RegularExpressions.Regex WORD = new(@"[a-z][a-z0-9]*");
    /// <summary>the registers of an instruction from left to right</summary>
    public static List<string> registers(rccmp.GI g) => [.. WORD.Matches(g.ops).Select(w => NAMES.GetValueOrDefault(w.Value, "")).Where(w => w != "")];
    /// <summary>for each instruction: which register of the text stands where which one of the machine code stands; null when they are not the same instructions</summary>
    public static Dictionary<long, Dictionary<string, string>>? pairs(List<long> L, List<rccmp.GI> G, List<rccmp.GI> O) {
        if (L.Count != G.Count || G.Count != O.Count) return null; var D = new Dictionary<long, Dictionary<string, string>>();
        for (int i = 0; i < L.Count; i++) { if (G[i].mn != O[i].mn) return null; var a = registers(G[i]); var b = registers(O[i]); if (a.Count != b.Count) return null; var d = D[L[i]] = []; foreach (var (x, y) in a.Zip(b)) d[x] = d.TryGetValue(x, out var z) && z != y ? "" : y; }
        return D;
    }
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16); var res = new Obj([("addr", a), ("size", size)]);
        try {
            string text = rcread.start(a); var fl = game.flags(a); var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn"); if (r.ok != true) { res["err"] = "text: " + (r.err ?? "").Cut(0, 100); return res; }
            bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop"); var O = r.O!.Where(g => !filler(g)).ToList(); var G = r.G!.Where(g => !filler(g)).ToList();
            schedwhy.stop(text, fl, 0x10066390, m => {
                bool first = true; var w = new ColorWhy(m, L => { if (first) { first = false; var p = pairs(L, O, G); if (p is null) res["count"] = $"{L.Count} {O.Count} {G.Count}"; return p; } return []; }); if (env("CW_PADS") == "1") { w.longer(); res["pads"] = Val.Of(new Lst<object?>(w.pads.Select(q => (object?)$"{q.n} before {w.tuple.First(z => z.Value == q.at).Key} line {m.tu(q.at).line}"))); res["best"] = $"{w.best}/{w.all}"; res["tried"] = w.tried; } else if (env("CW_PADS") == "2") { w.moved(); res["pads"] = Val.Of(new Lst<object?>(w.moves.Select(q => (object?)$"{q.what} {q.register}"))); res["best"] = $"{w.best}/{w.all}"; res["tried"] = w.tried; } else w.run();
                string one(ColorWhy.One o) => $"{o.no} s{o.sym.id} t{o.sym.type:x} c{o.cls} p{o.prio} n{o.seen} {o.first}-{o.last} got {o.got} goal {o.goal}{(o.partner != 0 ? " partner " + ColorWhy.name(m.sy(o.partner)) + "@" + o.partnerAt : "")} lines {string.Join(",", o.parts.SelectMany(p => p.at).Distinct().Order().Select(t => m.tu(w.tuple[t]).line).Distinct())} | {string.Join(", ", o.why.Select(q => q.register + " " + q.why))}";
                res["solved"] = w.solved; res["left"] = w.left; res["runs"] = w.runs; res["wrong"] = w.wrong; res["lives"] = Val.Of(new Lst<object?>(w.lives.Select(o => (object?)one(o)))); res["facts"] = Val.Of(new Lst<object?>(w.facts.Select(q => (object?)$"{q.what} {q.a} {q.b} {q.register}"))); if (w.stuck is { } s) res["stuck"] = one(s);
            });
            res["rows"] = Val.Of(new Lst<object?>(O.Zip(G).Where(q => q.First.key != q.Second.key).Select(q => (object?)$"{q.First.mn} {q.First.ops}   |   {q.Second.mn} {q.Second.ops}"))); res["text"] = text;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); }
        return res;
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); var J = Json.loads(read(W[0])).As<Obj>()!; var A = new List<object?>(); foreach (string k in W[1].Split(',')) foreach (var z in J[k].As<Lst<Val>>()!) A.Add(new Lst<Val>([z[2], z[1]]));
        if (opt("n") is { } n) A = A.Take(int.Parse(n)).ToList(); int show = int.Parse(opt("show") ?? "0"); var all = new List<Obj>(); foreach (var z in Pool.map("scripts.colorwhy.f", A, game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        var bad = all.Where(o => o.Has("err")).ToList(); print($"{all.Count} functions, {bad.Count} without an answer: " + string.Join("; ", bad.GroupBy(o => o.Str("err").Cut(0, 60)).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} {g.Key}")));
        var T = all.Where(o => !o.Has("err")).ToList(); print($"another order of the lifetimes is enough: {T.Count(o => (bool)o["solved"]!)} of {T.Count}");
        foreach (var g in T.GroupBy(o => ((bool)o["solved"]! ? o.Has("pads") ? "solved with instructions more" : $"solved with {o["facts"].As<Lst<Val>>()!.Count} changes" : o.Str("left"))).OrderByDescending(g => g.Count())) print($"{g.Count(),4} {g.Key}   {string.Join(" ", g.Take(4).Select(o => o.Str("addr")))}");
        foreach (var o in T.Take(show)) { print($"---- {o.Str("addr")} {o["size"]} {o.Str("left")}"); foreach (var l in o["lives"].As<Lst<Val>>()!) print("   " + (string)l!); foreach (var l in o["facts"].As<Lst<Val>>()!) print("   > " + (string)l!); if (o.Has("stuck")) print("   ? " + o.Str("stuck")); if (o.Has("pads")) print("   pads: " + string.Join("; ", o["pads"].As<Lst<Val>>()!.Select(q => (string)q!))); foreach (var l in o["rows"].As<Lst<Val>>()!) print("   = " + (string)l!); }
        if (opt("out") is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
