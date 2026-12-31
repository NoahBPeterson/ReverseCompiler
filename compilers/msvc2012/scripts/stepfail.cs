using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>stepfail OUT @LIST FOLDER: every step the search can take from the texts of a folder (ADDR.cpp), carried out once without compiling: how often each kind gives a new text, nothing, or stops with an error.  The search takes an error for "does not apply",
/// so a mistake in a step is not seen there</summary>
public static class stepfail {
    public static object? f(Val H) {
        string a = (string)H[0], from = (string)H[1]; var res = new Obj([("addr", a)]); var C = new Dictionary<string, long[]>(); var E = new Dictionary<string, long>();
        try {
            var s = new rcread.Src(read($"{from}/{a}.cpp")); string t = s.text(); foreach (var (kind, name, g) in rcalt.alternatives(s)) {
                if (!C.TryGetValue(kind, out var c)) C[kind] = c = new long[3];
                try { c[g(new rcread.Src(t)) is { } v && v.text() != t ? 0 : 1]++; } catch (Exception e) when (e is not SystemExit) { c[2]++; string at = (e.StackTrace ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Contains(" rc") && !x.Contains("Rx.")) ?? ""; string k = $"{kind}: {errname(e)} {e.Message.Cut(0, 60)} | {at.Cut(0, 90)}"; E[k] = E.GetValueOrDefault(k) + 1; }
            }
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); }
        res["kinds"] = Val.Of(new Lst<Val>(C.Select(q => Val.Of(new Lst<Val> { q.Key, q.Value[0], q.Value[1], q.Value[2] })))); res["errors"] = Val.Of(new Lst<Val>(E.Select(q => Val.Of(new Lst<Val> { q.Key, q.Value })))); return res;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1].TrimStart('@')).Words().Where(x => x.StartsWith("0x")).Distinct().ToList(); string from = System.IO.Path.GetFullPath(argv[2]); var R = Pool.map("scripts.stepfail.f", A.Where(a => System.IO.File.Exists($"{from}/{a}.cpp")).Select(a => (object?)new Lst<Val> { a, from }).ToList(), game.procs).Select(z => z.As<Obj>()!).ToList();
        var K = new Dictionary<string, (long w, long n, long e, long f)>(); var X = new Dictionary<string, (long n, long f)>();
        foreach (var o in R) { foreach (var x in o["kinds"].As<Lst<Val>>()!) { string k = (string)x[0]; var c = K.GetValueOrDefault(k); K[k] = (c.w + (long)x[1], c.n + (long)x[2], c.e + (long)x[3], c.f + 1); } foreach (var x in o["errors"].As<Lst<Val>>()!) { string k = (string)x[0]; var c = X.GetValueOrDefault(k); X[k] = (c.n + (long)x[1], c.f + 1); } }
        print($"{R.Count} texts, steps {K.Values.Sum(c => c.w + c.n + c.e)}: new text {K.Values.Sum(c => c.w)}, nothing {K.Values.Sum(c => c.n)}, error {K.Values.Sum(c => c.e)}"); foreach (var (k, c) in K.Where(q => q.Value.e > 0 || q.Value.w == 0).OrderByDescending(q => q.Value.e)) print($"  {k,-24} new {c.w,6} nothing {c.n,6} error {c.e,6} in {c.f} texts");
        foreach (var (k, c) in X.OrderByDescending(q => q.Value.n).Take(40)) print($"  {c.n,6} in {c.f,3}  {k}"); System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
    }
}
