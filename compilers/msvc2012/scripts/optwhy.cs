namespace scripts;
using model;

/// <summary>optwhy ADDR ..: the optimizer asked backwards (model.OptWhy) for the first text of each function.
/// Proposes the source forms that flip GoptOptimizeBlock / GoptRehashValue / GoptSingleUseCopyProp
/// (a value kept or read again, a variable of its own or the expression again) and checks each one
/// with the real compiler against the target instructions.</summary>
public static class optwhy {
    public static object? f(Val H) {
        string a = (string)H; long va = Convert.ToInt64(a[2..], 16); var res = new Obj([("addr", a)]);
        try {
            string t = rcread.start(a); var fl = game.flags(a); long size = rctruth.size(a);
            var r = rccmp.compile_and_compare(t, fl, va, size, "rt_fn");
            if (r.ok != true) { res["err"] = "text"; return res; }
            res["rows"] = r.rows;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var A = OptWhy.alternatives(t, r);
            var P = OptWhy.ask(t, fl, va, size, r);
            res["alts"] = A.Count; res["secs"] = (long)sw.Elapsed.TotalSeconds;
            res["proposals"] = string.Join("; ", P.Take(8).Select(p => $"{p.name} -> {p.rows} ({p.gate})"));
            res["after"] = P.Count > 0 ? P[0].rows : r.rows;
            res["text"] = P.Count > 0 ? P[0].text : t;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); }
        return res;
    }
    public static void main(Lst<string> argv) {
        var A = argv.Where(x => x.StartsWith("0x")).ToLst();
        var R = new List<Obj>();
        foreach (var z in Pool.map("scripts.optwhy.f", A.Select(x => (object?)x).ToList(), game.procs))
            if (z.As<Obj>() is { } o) {
                R.Add(o);
                print(o.Str("addr"), o.Has("err") ? o.Str("err") :
                    $"rows {o["rows"]} -> {o["after"]} | alts {o["alts"]} | {o.Str("proposals").Cut(0, 160)} | {o["secs"]} s");
            }
        var T = R.Where(o => !o.Has("err")).ToList();
        print($"{R.Count} functions, {T.Count} asked, closer {T.Count(o => (long)o["after"]! < (long)o["rows"]!)}, exact {T.Count(o => (long)o["after"]! == 0)}");
    }
}
