namespace scripts;
using model;

/// <summary>stretchends SAMPLE.. [show=N]: what ends the stretches of the scheduler (Schedule 100bf7e0) in the known functions: the tuple the next one begins with or this one ends with, and which marks stand in the list at that time</summary>
public static class stretchends {
    public static object? f(Val a) {
        var o = new Lst<string>(); try {
            var d = rcprint.truth_cap((string)a); if (d?.name is null) return null; var t = new rctrace.Tracer(); bool done = false;
            t.on(0x100bf7e0, (q, c) => { if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != d.name) return 1; done = true;
                var L = m.list().ToList(); bool code = false; for (int i = 0; i < L.Count; i++) { var x = L[i]; if (x.instr) { code = true; if (x.op == 0x577) o.Add("instr 577"); continue; } int k = i + 1; while (k < L.Count && !L[k].instr && L[k].kind != 0x1a) k++; o.Add($"kind {x.kind:x} op {x.op:x}" + (x.kind == 0x1a ? $" {(m.u32(x.p + 0x30) == 0 ? "no jump leads there" : "jumped to")}" : "") + (code ? "" : " (front)")); }
                return 1; }, (q, c, s) => { });
            t.run(d.text, d.flags, timeout: 60);
        } catch (Exception e) { o.Add("error " + errname(e)); }
        return new Lst<object?> { a, o };
    }
    public static void main(Lst<string> argv) {
        int show = 3; var S = argv.Where(x => !x.Contains('=')).SelectMany(n => rcprint.sample(n)).Distinct().ToList(); var N = new Dictionary<string, (int n, HashSet<string> who)>();
        foreach (var z in Pool.map("scripts.stretchends.f", S.Select(x => (object?)x), game.procs)) if (z.As<Lst<Val>>() is { } r) foreach (var w in r[1].As<Lst<Val>>()!) { string k = (string)w!; if (!N.TryGetValue(k, out var v)) v = N[k] = (0, []); v.who.Add((string)r[0]!); N[k] = (v.n + 1, v.who); }
        foreach (var (k, v) in N.OrderByDescending(q => q.Value.who.Count)) print($"{v.n,5} in {v.who.Count,4} functions  {k}  {string.Join(" ", v.who.Take(show))}");
    }
}
