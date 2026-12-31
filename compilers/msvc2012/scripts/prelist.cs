namespace scripts;
using model;

/// <summary>prelist FILE.cpp NAME..: the list in front of the register allocator for functions of a source file. prelist SAMPLE|ADDR.. [out=NAME] [show=N]: known functions whose first text from the bytes gives the same operations with other registers or in another order: the list in front of the register allocator (NColor 10066390) from
/// the true source and from the text, side by side.  A test set: it says which kinds of differences in front of the allocator matter, never what the source has to be</summary>
public static class prelist {
    /// <summary>the list with variables numbered by their first place</summary>
    public static List<string> lines(Mem m) {
        var N = new Dictionary<long, int>(); string v(Sy s) { long b = s.@base.p; if (!N.TryGetValue(b, out int n)) N[b] = n = N.Count + 1; return $"v{n}{(s.off != 0 ? "+" + s.off : "")}"; }
        string leaf(Tu o) => o.no ? "" : o.kind switch { 1 => (o.phys.no || o.phys.cls == 2 ? v(o.sym) : ColorWhy.name(o.phys)) + ":" + o.size, 2 => $"[{(o.sym.cls is >= 3 and <= 6 ? "s" + o.sym.off : $"k{o.sym.cls:x}")}]:{o.size}", 3 or 4 => o.sym.cls is >= 3 and <= 6 ? "&s" + o.sym.off : $"&k{o.sym.cls:x}", 7 => "#" + o.val, 5 or 6 => $"{(o.kind == 5 ? "&" : "")}[{(o.msym.no ? "" : o.msym.cls is 7 or 8 ? "global " : "s" + o.msym.off + " ")}{leaf(o.@base)}{(o.index.no ? "" : "+" + leaf(o.index) + "*" + (1 << (int)(o.fl & 0xf)))}{(o.disp != 0 ? (o.disp > 0 ? "+" : "") + o.disp : "")}]:{o.size}", 0xa => "{}", 0xb => "<>", _ => $"k{o.kind:x}" };
        var L = new List<string>(); foreach (var x in m.list()) L.Add(x.instr ? $"{x.op:x} {string.Join(",", x.dsts().Select(leaf))} <- {string.Join(",", x.srcs().Where(o => (o.fl & 0x80) == 0 || o.kind != 1).Select(leaf))}" : $"-- {x.kind:x} {x.op:x}"); return L;
    }
    /// <summary>PL_TEXT=FILE.jsonl: the texts of a result file in place of the first texts</summary>
    static readonly Lazy<Dictionary<string, string>> TEXTS = new(() => { var D = new Dictionary<string, string>(); if (env("PL_TEXT") is { Length: > 0 } p) foreach (string l in System.IO.File.ReadLines(p)) { var r = Json.loads(l).As<Obj>()!; if (r.Get("text").IsStr) D[r.Str("addr")] = r.Str("text"); } return D; });
    /// <summary>PL_AT=ADDRESS: in front of another routine than NColor</summary>
    static readonly long AT = env("PL_AT") is { Length: > 0 } p ? Convert.ToInt64(p, 16) : 0x10066390;
    /// <summary>the source line of every tuple of the last list</summary>
    [ThreadStatic] internal static List<long>? at;
    internal static List<string>? list(string text, IEnumerable<string> flags, string name) {
        List<string>? L = null; var t = new rctrace.Tracer(); t.on(AT, (q, c) => { if (L is not null) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; L = lines(m); at = [.. m.list().Select(x => x.line)]; return 1; }, (q, c, s) => { }); t.run(text, new Lst<string>(flags), timeout: 60); return L;
    }
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]);
        try {
            var d = rcprint.truth_cap(a); if (d?.name is null) return null; long va = Convert.ToInt64(a[2..], 16), size = game.functions().First(f => f.va == va).size; string text = TEXTS.Value.TryGetValue(a, out var t0) ? t0 : rcread.start(a); var fl = game.flags(a); var r = rccmp.compile_and_compare(text, fl, va, size, "rt_fn"); res["size"] = size;
            if (r.ok != true) { res["state"] = "text"; return res; } if (r.diff.Count == 0) { res["state"] = "exact"; return res; }
            bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop"); var O = r.O!.Where(g => !filler(g)).Select(g => g.mn).ToList(); var G = r.G!.Where(g => !filler(g)).Select(g => g.mn).ToList(); res["state"] = O.SequenceEqual(G) ? "registers" : O.Order().SequenceEqual(G.Order()) ? "order" : "operations";
            if (list(d.text, d.flags, d.name) is not { } T || list(text, fl, "rt_fn") is not { } M) { res["state"] = "no list"; return res; } res["true"] = Val.Of(new Lst<object?>(T)); res["mine"] = Val.Of(new Lst<object?>(M)); res["text"] = text; res["source"] = d.text; res["rows"] = Val.Of(new Lst<object?>(r.O!.Zip(r.G!).Where(q => q.First.key != q.Second.key).Select(q => (object?)$"{q.First.mn} {q.First.ops}   |   {q.Second.mn} {q.Second.ops}")));
        } catch (Exception e) { res["state"] = "error"; res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        if (argv[0].EndsWith(".cpp")) { foreach (string n in argv.Skip(1)) { print("== " + n); foreach (string l in list(read(argv[0]), ["/O2", "/GS-", "/MD", "/EHsc", "/GR"], n) ?? []) print("   " + l); } return; }
        var S = argv.Where(x => !x.Contains('=')).SelectMany(n => n.StartsWith("0x") ? [n] : rcprint.sample(n)).Distinct().ToList(); var all = new List<Obj>(); foreach (var z in Pool.map("scripts.prelist.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        foreach (var g in all.GroupBy(o => o.Str("state")).OrderByDescending(g => g.Count())) print($"{g.Count(),4} {g.Key}  {string.Join(" ", g.Take(4).Select(o => o.Str("addr")))}");
        if (argv.FirstOrDefault(x => x.StartsWith("out=")) is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name[4..]}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
