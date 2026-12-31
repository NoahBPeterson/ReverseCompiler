using System; using System.Linq; using System.Collections.Generic;
namespace scripts;

/// <summary>formtry OUT @LIST|SAMPLE ..: a change of the whole text, applied to every first text and compiled: differing lines before and after, for each form.  Says for a general rule in one run on how many functions it does anything, how many it brings nearer, how many further</summary>
public static class formtry {
    static readonly (string name, Func<rcread.Src, rcread.Src?> f)[] FORMS = [("read the copy", s => rcalt.newest(s, 0)), ("and join parameters", s => rcalt.newest(s, 1)), ("and join all", s => rcalt.newest(s, 2)), ("only join", rcalt.once_copied), ("home", s => rcalt.homed(s, false)), ("home, whole", s => rcalt.homed(s, true)), ("points", s => rcvars.points(s)), ("fresh", s => rcalt.fresh(s)), ("16 load", s => rcalt.load16(s, "l")), ("16 load given", s => rcalt.load16(s, "v")), ("16 store", s => rcalt.load16(s, "s")), ("16 both", s => rcalt.load16(s, "ls"))];
    /// <summary>FT_WRITE=FOLDER with FT_ONLY=FORM: writes the changed texts there.  FT_FROM=FOLDER: the texts of a folder (ADDR.cpp) in place of the first texts; FT_TRUTH=1: TEST SET, also how far the list in front of the register allocator is from the one of the known source, before and after (tuples only one side has)</summary>
    static readonly string FROM = env("FT_FROM") is { Length: > 0 } p ? rcpath.in_project(p) : ""; static readonly bool TRUTH = env("FT_TRUTH") == "1";
    static readonly string ONLY = env("FT_ONLY") ?? "";
    public static object? f(Val H) {
        string a = (string)H!; var res = new Obj([("addr", a)]); try {
            long va = Convert.ToInt64(a[2..], 16), size = game.functions().First(z => z.va == va).size; res["size"] = size; string t = FROM.Length > 0 ? read($"{FROM}/{a}.cpp") : rcread.start(a); t = new rcread.Src(t).text(); var fl = game.flags(a); var X = FORMS.Select(q => { try { return ONLY.Length > 0 && !q.name.StartsWith(ONLY) ? null : q.f(new rcread.Src(t))?.text(); } catch (Exception e) { if (env("RC_HOMESAY") == "1") print("home failed " + e.Message.Cut(0, 200) + " " + (e.StackTrace ?? "").Split('\n')[0].Cut(0, 160)); return null; } }).ToList();
            var J = new List<(Val, string, long, long)> { ((Val)(-1L), t, va, size) }; for (int k = 0; k < X.Count; k++) if (X[k] is { } x && x != t) J.Add(((Val)(long)k, x, va, size)); var Z = rcbatch.run(new(J), fl); res["was"] = rcread.dist(Z[(Val)(-1L)]); for (int k = 0; k < X.Count; k++) if (J.Any(j => (long)j.Item1 == k)) res[FORMS[k].name] = rcread.dist(Z[(Val)(long)k]);
        if (env("FT_WRITE") is { Length: > 0 } to && ONLY.Length > 0) { string dir = rcpath.in_project(to); System.IO.Directory.CreateDirectory(dir); System.IO.File.WriteAllText($"{dir}/{a}.cpp", X.FirstOrDefault(x => x is not null) ?? t); }
        for (int k = 0; k < X.Count; k++) if (X[k] is { } y && y != t) { var had = t.Split('\n').ToHashSet(); res["new " + FORMS[k].name] = Val.Of(new Lst<Val>(y.Split('\n').Where(l => !had.Contains(l)).Select(l => (Val)l.Trim().Cut(0, 160)))); }
        if (TRUTH && rctruth.whole(a) is { } W && silent.truth(W) is { } B) { if (silent.far(t, fl, B) is { } d0) res["d"] = (long)d0; for (int k = 0; k < X.Count; k++) if (X[k] is { } x && x != t && silent.far(x, fl, B) is { } d1) res["d " + FORMS[k].name] = (long)d1; }
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160); } return res;
    }
    public static void main(Lst<string> argv) {
        var S = argv.Skip(1).SelectMany(n => n.StartsWith("0x") ? [n] : n.StartsWith("@") ? read(n[1..]).Words().Where(x => x.StartsWith("0x")).ToList() : rcprint.sample(n)).Distinct().ToList(); var all = new List<Obj>(); foreach (var z in Pool.map("scripts.formtry.f", S.Select(x => (object?)x), game.procs)) if (z.As<Obj>() is { } o) all.Add(o);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(all.Select(o => Val.Of(o))))); print($"{all.Count} functions, errors {all.Count(o => o.Has("err"))}");
        if (TRUTH) foreach (var (n, _) in FORMS) { var A = all.Where(o => o.Has("d") && o.Has("d " + n)).Select(o => ((long)o["d"]!, (long)o["d " + n]!)).ToList(); if (A.Count > 0) print($"   list: {n,-22} {A.Count,4} compared, nearer to the source {A.Count(q => q.Item2 < q.Item1)}, further {A.Count(q => q.Item2 > q.Item1)}, tuples {A.Sum(q => q.Item1)} -> {A.Sum(q => q.Item2)}"); }
        foreach (var (n, _) in FORMS) { var A = all.Where(o => o.Has(n)).Select(o => ((long)o["was"]!, (long)o[n]!)).ToList(); print($"{n,-22} changes {A.Count,4}  nearer {A.Count(q => q.Item2 < q.Item1),4}  further {A.Count(q => q.Item2 > q.Item1),4}  exact now {A.Count(q => q.Item2 == 0 && q.Item1 > 0),3}  exact lost {A.Count(q => q.Item1 == 0 && q.Item2 > 0),3}  lines {A.Sum(q => Math.Min(q.Item1, 9999))} -> {A.Sum(q => Math.Min(q.Item2, 9999))}"); }
    }
}
