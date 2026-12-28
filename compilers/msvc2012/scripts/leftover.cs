namespace scripts;
using System.Text.RegularExpressions;

/// <summary>leftover FILE.jsonl [min=SIZE] [max=SIZE] [out=NAME]: what is left of a function after the search, sorted by the pass that decides it. The rows that differ are put together into places (three equal instructions between two places); a place is
/// "registers" (the same instructions, other registers: NColor 10066390), "frame" (other stack distances: dop2_CodegenUpdate 10092120), "order" (the same instructions in another order: Schedule 100bf7e0 or the list in front of it) or "operations" (other instructions:
/// everything in front of it, or the source)</summary>
public static class leftover {
    static readonly Regex REG = new(@"\b(r(1[0-5]|[89])[dwb]?|[re]?(ax|bx|cx|dx|si|di|bp)|[abcd]l|[abcd]h|(si|di|bp)l|[xy]mm\d+)\b", RegexOptions.Compiled), FRAME = new(@"\[r[sb]p( [+-] (0x)?[0-9a-f]+)?\]", RegexOptions.Compiled);
    public static string shape(rccmp.GI i) => i.mn[0] == 'j' ? i.mn : i.mn + " " + REG.Replace(FRAME.Replace(i.ops.ToString()!, "[frame]"), m => m.Value.Contains("mm") ? "x" : "r");
    static string framed(rccmp.GI i) => i.mn[0] == 'j' ? i.mn : i.mn + " " + REG.Replace(i.ops.ToString()!, m => m.Value.Contains("mm") ? "x" : "r");
    static bool bag(IEnumerable<string> a, IEnumerable<string> b) => a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal));
    public static object? f(Val H) {
        var r = H.As<Obj>()!; var res = new Obj([("addr", r["addr"]), ("size", r["size"]), ("rows", r["rows"])]);
        try {
            long va = int64(r.Str("addr"), 16), size = r.Long("size"); var fl = r["flags"].IsStr ? r.Str("flags").Words() : r.List("flags").Select(x => (string)x).ToLst();
            var q = rcbatch.run([(1, r.Str("text"), va, size)], fl)[1]; if (q.ok != true) { res["err"] = "text"; return res; }
            var P = new List<(List<rccmp.GI> G, List<rccmp.GI> O)>(); (List<rccmp.GI> G, List<rccmp.GI> O)? now = null; var AG = q.G!.ToList(); var AO = q.O!.ToList(); int endG = 0, endO = 0;
            foreach (var (tag, G, O) in q.diff) {                    // only the rows that differ are listed: the place in the function says how many equal ones stand between
                int g = G.Count > 0 ? AG.IndexOf(G[0]) : -1, o = O.Count > 0 ? AO.IndexOf(O[0]) : -1; int gap = g >= 0 ? g - endG : o - endO; if (g < 0) g = endG + gap; if (o < 0) o = endO + gap;
                if (now is { } n && gap >= 3) { P.Add(n); now = null; }
                if (now is null) now = ([], []); else { now.Value.G.AddRange(AG.GetRange(endG, Math.Max(0, g - endG))); now.Value.O.AddRange(AO.GetRange(endO, Math.Max(0, o - endO))); }
                now.Value.G.AddRange(G); now.Value.O.AddRange(O); endG = g + (int)G.Count; endO = o + (int)O.Count;
            }
            if (now is { } last) P.Add(last); var K = new Lst<Val>();
            foreach (var (G, O) in P) {
                string kind = G.Select(shape).SequenceEqual(O.Select(shape)) ? G.Select(framed).SequenceEqual(O.Select(framed)) ? "registers" : "frame" : bag(G.Select(shape), O.Select(shape)) ? "order" : "operations";
                K.Add(Val.Of(new Obj([("kind", kind), ("g", Val.Of(new Lst<object?>(G.Select(i => (object?)(i.mn + " " + i.ops))))), ("o", Val.Of(new Lst<object?>(O.Select(i => (object?)(i.mn + " " + i.ops)))))])));
            }
            res["places"] = Val.Of(K);
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        return res;
    }
    public static void main(Lst<string> argv) {
        long arg(string n, long d) => argv.FirstOrDefault(x => x.StartsWith(n + "=")) is { } a ? long.Parse(a[(n.Length + 1)..]) : d; long lo = arg("min", 0), hi = arg("max", 1L << 40);
        var J = System.IO.File.ReadLines(argv[0]).Select(l => Json.loads(l).As<Obj>()!).Where(r => on(r.Get("text")) && r.Get("rows") is { } n && !(n == 0) && r.Long("size") >= lo && r.Long("size") < hi).ToList(); var all = new List<Obj>();
        foreach (var z in Pool.map("scripts.leftover.f", J.Select(r => (object?)r), game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        var T = new Dictionary<string, (int n, HashSet<string> f)>(); int only = 0;
        foreach (var o in all) {
            if (!o.Has("places")) { print(o.Str("addr"), o.Get("err")); continue; } var K = o.List("places").Select(p => p.As<Obj>()!.Str("kind")).ToList();
            foreach (var g in K.GroupBy(k => k)) { var (n, s) = T.GetValueOrDefault(g.Key, (0, [])); s.Add(o.Str("addr")); T[g.Key] = (n + g.Count(), s); } if (!K.Contains("operations")) only++;
            print($"{o.Str("addr")} {o.Long("size"),5} rows {o.Long("rows"),4}: {string.Join(", ", K.GroupBy(k => k).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"))}");
        }
        foreach (var (k, (n, s)) in T.OrderByDescending(x => x.Value.n)) print($"{n,5} places {k,-11} in {s.Count,4} of {all.Count} functions"); print($"{only} functions without another operation");
        if (argv.FirstOrDefault(x => x.StartsWith("out=")) is { } name) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{name[4..]}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o)))));
    }
}
