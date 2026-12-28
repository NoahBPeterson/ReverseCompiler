namespace scripts;
using model;

/// <summary>pairlists FILE.jsonl OUT [n=N] [at=VA,VA..]: the text the reader started from and the exact text it reached (results of `shrink`): the compiler's list at the given routines (default: end of the optimizer = begin of the lowering, and in front of the
/// register allocator) for both, as lines.  Only our own texts take part, no known source: which facts of the list does a change of the text stand for</summary>
public static class pairlists {
    static Dictionary<long, List<string>> lists(string text, IEnumerable<string> flags, string name, long[] at) {
        var D = new Dictionary<long, List<string>>(); var t = new rctrace.Tracer();
        foreach (long va in at) t.on(va, (q, c) => { if (D.ContainsKey(va)) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; D[va] = prelist.lines(m); return 1; }, (q, c, s) => { });
        t.run(text, new Lst<string>(flags)); return D;
    }
    public static object? f(Val H) {
        var r = H[0].As<Obj>()!; string a = r.Str("addr"); var at = H[1].As<Lst<Val>>()!.Select(x => (long)x).ToArray(); var o = new Obj { { "addr", a }, { "size", r["size"] }, { "need", r.Get("need") } };
        try {
            var fl = game.flags(a); var A = lists(rcread.start(a, r["how"].As<Obj>()), fl, "rt_fn", at); var B = lists(r.Str("text"), fl, "rt_fn", at);
            foreach (long va in at) { o[$"A{va:x}"] = Val.Of(new Lst<object?>(A[va])); o[$"B{va:x}"] = Val.Of(new Lst<object?>(B[va])); }
        } catch (Exception e) { o["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return o;
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); var at = (opt("at") ?? "10066390").Split(',').Select(x => (object?)Convert.ToInt64(x, 16)).ToList();
        var R = lines(W[0]).Select(l => Json.loads(l)).Where(r => r.As<Obj>()!.Has("need")).Take(int.Parse(opt("n") ?? "100000")).ToList(); int bad = 0;
        using var w = writer(rcpath.in_project($"runs/low/{W[1]}.jsonl"), more: false, crlf: false);
        foreach (var z in Pool.map("scripts.pairlists.f", R.Select(r => (object?)Val.Of(new Lst<object?> { r, new Lst<object?>(at) })), game.procs)) { if (z.As<Obj>()!.Has("err")) { bad++; print(z.As<Obj>()!.Str("addr"), z.As<Obj>()!.Str("err")); } w.WriteLine(Json.dumps(z)); }
        print(R.Count, "functions,", bad, "errors");
    }
}
