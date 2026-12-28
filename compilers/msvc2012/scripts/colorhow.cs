namespace scripts;
using model;

/// <summary>colorhow SAMPLE.. [out=NAME]: how the register allocator chooses in known functions (the model at NColDeterminePhysregAvail 10069570, proven): for each choice the registers it passed over, and by which rule</summary>
public static class colorhow {
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]);
        try {
            string? text = null; Lst<string>? fl = null; string name = ""; var S = new Lst<object?>(); var d = rcprint.truth_cap(a); if (d?.name is null) return null; (text, fl, name) = (d.text, d.flags, d.name); bool done = false; var t = new rctrace.Tracer();
            t.on(0x10066390, (q, c) => {
                if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != name) return 1; done = true; var K = m.mark();
                NColor.look = new() { choose = (l, R, set, s, e, h) => { var x = Life.at(m, s); S.Add($"{l.no} {s}-{e} {x.op:x} line {x.line} | {string.Join(", ", Pick.reasons(l, R, set, s, e, h).Select(z => z.register + " " + z.why))}"); } };
                try { NColor.run(m); } finally { NColor.look = null; m.reset(K); } return 1;
            }, (q, c, s) => { }); t.run(text, fl, timeout: 60); res["choices"] = Val.Of(S); if (!done) res["err"] = "not met";
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = argv.Where(x => !x.Contains('=')).SelectMany(n => n.StartsWith("0x") ? [n] : rcprint.sample(n)).Distinct().ToList(); var N = new Dictionary<string, (int n, HashSet<string> who)>(); long all = 0; var keep = new List<object?>();
        foreach (var z in Pool.map("scripts.colorhow.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } r && r.Has("choices")) {
                keep.Add(Val.Of(r)); foreach (var w in r["choices"].As<Lst<Val>>()!) { all++; string l = (string)w!; if (S.Count < 4) print(r.Str("addr") + " " + l); var W = l[(l.IndexOf('|') + 2)..].Split(", ").Select(q => q[(q.IndexOf(' ') + 1)..]).ToList(); string k = string.Join(", ", W.Distinct()); if (!N.TryGetValue(k, out var v)) v = N[k] = (0, []); v.who.Add(r.Str("addr")); N[k] = (v.n + 1, v.who); }
            }
        print($"{all} choices"); foreach (var (k, v) in N.OrderByDescending(q => q.Value.n).Take(30)) print($"{v.n,5} in {v.who.Count,4} functions  {k}  {string.Join(" ", v.who.Take(3))}");
        if (argv.FirstOrDefault(x => x.StartsWith("out=")) is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name[4..]}.json"), Json.dumps(new Lst<Val>(keep.Select(o => Val.Of(o)))));
    }
}
