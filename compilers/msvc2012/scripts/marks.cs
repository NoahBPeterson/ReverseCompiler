namespace scripts;
using model;

/// <summary>marks OUT @LIST: known functions, their true sources: which marks (tuples of kind 0x14 other than 0x577, and 0x548) are still in the list when CleanSsa 1007c5b0 begins, and on which source line. At such a mark CleanSsaCollectLocalInfo
/// 100671c0 forgets what every register holds, so a constant behind it is written although a register has it</summary>
public static class marks {
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]);
        try {
            var d = rcprint.truth_cap(a); if (d?.name is null) return null; string[] text = d.text.Split('\n'); var L = new Lst<object?>(); bool seen = false; var t = new rctrace.Tracer();
            t.on(0x1007c5b0, (q, c) => { if (seen) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != d.name) return 1; seen = true; foreach (var x in m.list()) if (x.kind == 0x14 && x.op != 0x577 || x.op == 0x548) L.Add($"{x.op:x} {x.line}"); return 1; }, (q, c, s) => { });
            t.run(d.text, d.flags); res["seen"] = seen; res["marks"] = Val.Of(L); res["lines"] = (long)text.Length;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var S = argv.Skip(1).SelectMany(n => n.StartsWith("@") ? read(n[1..]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) : [n]).Distinct().ToList(); var all = new Lst<Val>(); foreach (var z in Pool.map("scripts.marks.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } o) all.Add(Val.Of(o));
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(all)); print($"{all.Count} functions");
    }
}
