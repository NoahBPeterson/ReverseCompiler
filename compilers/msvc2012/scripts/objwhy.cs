namespace scripts;
using model;

/// <summary>objwhy ADDR ..  or  objwhy OUT N: which variables of the first text are class objects, asked from the register allocator backwards (ColorWhy.objects) with the registers of all instructions that match the machine code; then the text with
/// these objects is compiled and compared.  From the bytes alone.  text=FILE: this text instead of the first one, for one function</summary>
public static class objwhy {
    public static object? f(Val H) {
        string a = (string)H, t; long va = Convert.ToInt64(a[2..], 16); var res = new Obj([("addr", a)]); long rows(string x) => rccmp.compile_and_compare(x, game.flags(a), va, rctruth.size(a), "rt_fn") is { ok: true } r ? r.rows : 9999;
        try {
            t = env("OBJ_TEXT") is { Length: > 0 } file ? read(file) : rcread.start(a); var fl = game.flags(a); var r = rccmp.compile_and_compare(t, fl, va, rctruth.size(a), "rt_fn"); if (r.ok != true) { res["err"] = "text"; return res; } res["rows"] = r.rows; var sw = System.Diagnostics.Stopwatch.StartNew();
            var (N, right, all, wrong, left, _, P, CH) = rcobjs.ask(t, fl, r.G!, r.O!); res["secs"] = (long)sw.Elapsed.TotalSeconds; res["chains"] = string.Join(" | ", CH.Select(q => string.Join(" ", q))); res["names"] = string.Join(" ", N.Select(n => $"{n.name}+{n.right}").Concat(P.Select(p => "two:" + p))); res["right"] = $"{right} of {all}, wrong {wrong} {left}"; string best = t; long top = r.rows; string u = t;
            foreach (var (v, _) in N) if (rcobjs.made(u, v) is { } x) { u = x; long k = rows(u); if (k < top) (top, best) = (k, u); } res["after"] = top; res["last"] = rows(u); var top1 = rcobjs.best(t, va, rctruth.size(a), fl, r); res["best"] = top1.r.rows; if (env("OBJ_SAVE") is { Length: > 0 } to) System.IO.File.WriteAllText($"{to}/{a}.cpp", top1.text); res["text"] = best;
        } catch (Exception e) { res["err"] = errname(e) + ": " + e.Message.Cut(0, 160) + (env("PV_STACK") == "1" ? e.StackTrace : ""); }
        return res;
    }
    public static void main(Lst<string> argv) {
        if (argv.FirstOrDefault(x => x.StartsWith("text=")) is { } tx) { Environment.SetEnvironmentVariable("OBJ_TEXT", tx[5..]); argv = argv.Where(x => x != tx).ToLst(); }
        var A = argv[0].StartsWith("0x") ? argv : new Lst<string>(read(argv[1]).Words().Where(x => x.StartsWith("0x"))); var R = new List<Obj>(); foreach (var z in Pool.map("scripts.objwhy.f", A.Select(x => (object?)x).ToList(), game.procs)) if (z.As<Obj>() is { } o) { R.Add(o); print(o.Str("addr"), o.Has("err") ? o.Str("err") : $"rows {o["rows"]} -> {o["after"]} (last {o["last"]}, all answers {o["best"]}) | chains {o.Str("chains").Cut(0, 90)} | {o.Str("names")} | right {o.Str("right")} | {o["secs"]} s"); }
        var T = R.Where(o => !o.Has("err")).ToList(); print($"{R.Count} functions, {T.Count} asked, closer {T.Count(o => (long)o["after"]! < (long)o["rows"]!)}, exact {T.Count(o => (long)o["after"]! == 0)}, last text further {T.Count(o => (long)o["last"]! > (long)o["rows"]!)}");
        if (!argv[0].StartsWith("0x")) System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[0]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
    }
}
