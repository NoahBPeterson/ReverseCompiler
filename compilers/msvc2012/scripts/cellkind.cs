using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>cellkind OUT @LIST|SAMPLE ..: known functions, TEST SET: every cell of the local area with what the registers know of it (rclow.Lift.mirrors) and what it is in truth in front of StackPack::StackPacking 10091a70: a value the allocator put there ("spill"), or something
/// that was in memory in front of NColor 10066390 ("object", "value").  Tells how far a rule about spills can be trusted</summary>
public static class cellkind {
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a), ("size", rctruth.size(a))]);
        try {
            if (rctruth.whole(a) is not { } W) { res["err"] = "no source"; return res; } if (frames.of(System.IO.File.ReadAllText(W.file), W.flags + ["/w"], W.name) is not { } T) { res["err"] = "no true frame"; return res; }
            var L = new rclow.Lift(a, new Obj()); var (floor, area, _) = rcframe.cells(L); res["area"] = area; res["tarea"] = T.area; var O = new Lst<Val>(); if (area != T.area) { res["err"] = "other area"; return res; }
            foreach (var (o, m) in L.mirrors().Items) {
                if (o < floor || o >= 0) continue; var K = T.E.Where(e => T.at.GetValueOrDefault(e.Key, -1) is var p && p >= 0 && p <= o - floor && o - floor < p + e.Value.size).Select(e => e.Value.spill ? "spill" : e.Value.address ? "object" : "value").Distinct().Order().ToList();
                O.Add(Val.Of(new Lst<Val> { o - floor, m.w, m.stores, m.loads, m.other, m.again, m.beside, K.Count == 0 ? "nothing" : string.Join("+", K), L.slots.Has(o) ? "slot" : L.inobj(o) is not null ? "in object" : "none" }));
            }
            res["cells"] = Val.Of(O);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    public static void main(Lst<string> argv) {
        var S = argv.Skip(1).SelectMany(n => n.StartsWith("@") ? read(n[1..]).Words().Where(x => x.StartsWith("0x")).ToList() : rcprint.sample(n)).Distinct().ToList(); var R = Pool.map("scripts.cellkind.f", S.Select(x => (object?)x), game.procs).Select(z => z.As<Obj>()!).ToList();
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o))))); foreach (var g in R.GroupBy(o => o.Has("err") ? o.Str("err").Cut(0, 60) : "compared").OrderByDescending(g => g.Count())) print($"{g.Count(),4} {g.Key}");
        foreach (var g in R.Where(o => o.Has("cells")).SelectMany(o => o["cells"].As<Lst<Val>>()!).GroupBy(c => $"{(string)c[8],-10}{((long)c[5] > 0 ? "loaded again" : "-"),-13} {((long)c[6] > 0 ? "register read beside" : "-"),-21} {(string)c[7]}").OrderBy(g => g.Key)) print($"{g.Count(),5}  {g.Key}");
    }
}
