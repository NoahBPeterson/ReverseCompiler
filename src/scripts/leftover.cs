using System; using System.Linq; using System.Collections.Generic;
namespace scripts;
/// <summary>leftover FILE.jsonl [MAXROWS]: the texts of a reader run that are not exact, by what still differs in the whole function:
/// order (the same instructions, registers included, in another order), reg (the same sequence but for register names), reg+order,
/// frame (stack places too), other (instructions that only one side has, with their number)</summary>
public static class leftover {
    static string line(rccmp.GI g) => g.mn + " " + g.ops;
    static string noreg(string t) => rcdefects._blank(t, "reg");
    static string noframe(string t) => rcdefects._blank(t, "frame");
    public static Obj f(Val x) {
        var r = x.As<Obj>()!; rccmp.Res res;
        try { res = rccmp.compile_and_compare(r.Str("text"), r.List("flags").Select(z => z.ToString()).ToLst(), Convert.ToInt64(r.Str("addr"), 16), r.Long("size"), "rt_fn"); } catch (Exception e) { return new Obj([("a", r.Str("addr")), ("k", "error " + e.Message.Cut(0, 60)), ("n", 0L), ("size", r.Long("size"))]); }
        if (res.ok != true) return new Obj([("a", r.Str("addr")), ("k", "nobuild"), ("n", 0L), ("size", r.Long("size"))]);
        var G = res.diff.SelectMany(d => d.Item2).Select(line).ToList(); var O = res.diff.SelectMany(d => d.Item3).Select(line).ToList();
        static int apart(IEnumerable<string> a, IEnumerable<string> b) { var C = new Dictionary<string, int>(); foreach (var z in a) C[z] = C.GetValueOrDefault(z) + 1; foreach (var z in b) C[z] = C.GetValueOrDefault(z) - 1; return C.Values.Sum(Math.Abs); }
        string k; int n = apart(G.Select(z => noframe(noreg(z))), O.Select(z => noframe(noreg(z))));
        if (G.Count == 0 && O.Count == 0) k = "exact";
        else if (apart(G, O) == 0) k = "order";
        else if (G.Select(noreg).SequenceEqual(O.Select(noreg))) k = "reg";
        else if (apart(G.Select(noreg), O.Select(noreg)) == 0) k = "reg+order";
        else if (n == 0) k = "frame";
        else k = "other";
        static string only(IEnumerable<string> a, IEnumerable<string> b) { var L = b.ToList(); var W = new List<string>(); foreach (var z in a) if (!L.Remove(z)) W.Add(z); return string.Join("; ", W); }
        string bare(string z) => noframe(noreg(z)); string w = "- " + only(G.Select(bare), O.Select(bare)) + "  + " + only(O.Select(bare), G.Select(bare));
        return new Obj([("w", w), ("a", r.Str("addr")), ("k", k), ("n", (long)n), ("size", r.Long("size"))]);
    }
    public static void main(Lst<string> argv) {
        long most = argv.Count > 1 && long.TryParse(argv[1], out long q0) ? q0 : 1 << 20; var J = new Lst<object?>();
        foreach (string l in System.IO.File.ReadLines(argv[0])) { var o = Json.loads(l).As<Obj>()!; long rows = o.Long("rows", 1 << 19); if (rows != 0 && o.Get("text").As<string>() is not null && rows <= most) J.Add(o); }
        var C = new Dictionary<string, List<(string a, long n, long size)>>(); var W = new List<Obj>();
        foreach (var z in Pool.map("scripts.leftover.f", J, 2)) { var t = z.As<Obj>()!; W.Add(t); string k = t.Str("k"); if (!C.TryGetValue(k, out var L)) C[k] = L = []; L.Add((t.Str("a"), t.Long("n"), t.Long("size"))); }
        if (argv.Contains("show")) { foreach (var o in W.Where(o => o.Str("k") == "other").OrderBy(o => o.Long("n"))) print($"{o.Str("a")} {o.Long("size")} {o.Long("n")}: {o.Str("w").Cut(0, 170)}"); return; }
        foreach (var (k, L) in C.OrderByDescending(z => z.Value.Count)) print($"{L.Count,5} {k}  sizes {string.Join(" ", L.Select(z => z.size).Order())}\n      {string.Join(" ", L.OrderBy(z => z.n).Take(40).Select(z => z.a + (z.n > 0 ? ":" + z.n : "")))}");
    }
}
