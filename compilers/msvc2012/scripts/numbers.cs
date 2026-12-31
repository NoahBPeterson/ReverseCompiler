using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>numbers OUT @LIST [n=N] [FOLDER]: how much hangs on the numbers of the variables alone.  Every new variable takes the next number (SymMakeSym), and the parts of a sum are ordered by a hash that is made of numbers (FactCanonSort 100ac2c0, model Expr.sort), so
/// variables that are never used in front of all others shift the rest.  Each text is compiled with 0 .. N of them: exact without, exact with some, how many of the counts are exact, how many different codes there are.  The text is the one printed from the TRUE first list
/// (letter A), or ADDR.cpp of FOLDER</summary>
public static class numbers {
    static readonly string FROM = env("NB_FROM") is { Length: > 0 } p ? rcpath.in_project(p) : ""; static readonly int N = (int)(env("NB_N") is { Length: > 0 } n ? long.Parse(n) : 32);
    /// <summary>k unused variables in front of everything in the function</summary>
    public static string? shifted(string t, int k) {
        var L = t.Split('\n').ToList(); int h = L.FindIndex(l => l.Contains(" rt_fn(") && !l.EndsWith(";")); if (h < 0) return null; int b = L.FindIndex(h, l => l.Trim() == "{"); if (b < 0) return null;
        L.Insert(b + 1, "    " + string.Join(" ", Enumerable.Range(1, k).Select(i => $"s8 zz{i};")) + " " + string.Join(" ", Enumerable.Range(1, k).Select(i => $"(void)zz{i};"))); return string.Join("\n", L);
    }
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]); try {
            long va = Convert.ToInt64(a[2..], 16), size = game.functions().First(z => z.va == va).size; res["size"] = size; string? t = FROM.Length > 0 ? read($"{FROM}/{a}.cpp") : rcprint.roundtrip(a)?.Get("text").As<string>(); if (t is null) { res["err"] = "no text"; return res; }
            var J = new List<(Val, string, long, long)> { ((Val)0L, t, va, size) }; for (int k = 1; k <= N; k++) if (shifted(t, k) is { } x) J.Add(((Val)(long)k, x, va, size));
            var Z = rcbatch.run(new(J), game.flags(a)); res["rows"] = Val.Of(new Lst<Val>(J.Select(j => (Val)rcread.dist(Z[j.Item1])))); if (Z[(Val)0L].ok != true) res["err"] = Z[(Val)0L].err ?? "";
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    public static void main(Lst<string> argv) {
        var S = argv.Skip(1).SelectMany(n => n.StartsWith("0x") ? [n] : read(n[1..]).Words().Where(x => x.StartsWith("0x")).ToList()).Distinct().ToList(); var all = Pool.map("scripts.numbers.f", S.Select(x => (object?)x), game.procs).Select(z => z.As<Obj>()!).ToList();
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o))))); var R = all.Where(o => o.Has("rows") && !o.Has("err")).Select(o => (a: (string)o["addr"]!, size: (long)o["size"]!, r: o["rows"].As<Lst<Val>>()!.Select(x => (long)x!).ToList())).ToList();
        foreach (var (a, size, r) in R) print($"{a} {size,5} B  as it is {r[0],4}  best {r.Min(),4} with {r.IndexOf(r.Min()),2}  exact for {r.Count(x => x == 0),2} of {r.Count}  different results {r.Distinct().Count()}");
        print($"{all.Count} functions, {all.Count - R.Count} without a result; exact as they are {R.Count(x => x.r[0] == 0)}, with a shift {R.Count(x => x.r.Min() == 0)}; nearer with a shift {R.Count(x => x.r.Min() < x.r[0])}; the shift changes nothing in {R.Count(x => x.r.Distinct().Count() == 1)}");
    }
}
