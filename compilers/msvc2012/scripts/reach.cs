using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>reach OUT @LIST [KIND ..]: writes the first texts of a list to runs/low/tx_OUT without compiling them, and counts in how many functions a kind of step of the search is offered.  Asked before a rule is worked on: does it concern many functions or one?</summary>
public static class reach {
    public static object? f(Val H) {
        string a = (string)H[0], to = (string)H[1]; var r = new Obj([("addr", a)]);
        try { r["size"] = rctruth.size(a); string t = rcread.start(a); System.IO.File.WriteAllText($"{to}/{a}.cpp", t); r["kinds"] = Val.Of(new Lst<Val>(rcread.alternatives(new rcread.Src(t)).Select(q => q.Item1).GroupBy(k => k).Select(g => (Val)$"{g.Key} {g.Count()}"))); } catch (Exception e) { r["err"] = errname(e); }
        return r;
    }
    public static void main(Lst<string> argv) {
        string to = rcpath.in_project($"runs/low/tx_{argv[0]}"); System.IO.Directory.CreateDirectory(to); var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).ToList(); var R = Pool.map("scripts.reach.f", A.Select(a => (object?)new Lst<Val> { a, to }).ToList(), game.procs).Select(z => z.As<Obj>()).Where(o => o is not null).ToList();
        var C = new Dictionary<string, (int f, int n)>(); foreach (var o in R) if (o!.Get("kinds").As<Lst<Val>>() is { } K) foreach (string k in K.Select(x => (string)x)) { int i = k.LastIndexOf(' '); var c = C.GetValueOrDefault(k[..i]); C[k[..i]] = (c.f + 1, c.n + int.Parse(k[(i + 1)..])); }
        print($"{A.Count} functions, no text {R.Count(o => !o!.Get("err").IsNone)}"); foreach (var (k, c) in C.Where(q => argv.Count < 3 || argv.Contains(q.Key)).OrderByDescending(q => q.Value.f)) print($"{c.f,4} functions {c.n,6} steps  {k}");
    }
}
