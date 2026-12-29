namespace scripts;

/// <summary>backfirst NAME OUT [max=ROWS] [n=N]: the misses of a sample (runs/low/NAME.json, made by `first`), each first text put through the passes asked backwards (rcback.settle): no search, only the answers of the
/// pass.  Counted: exact ones, nearer ones, texts compiled.  runs/low/OUT.json: [address, size, rows before, rows after, what went in, texts, error, reasons that stay]</summary>
public static class backfirst {
    public static object? f(Val H) {
        string a = (string)H[0]!; long size = (long)H[1], va = Convert.ToInt64(a[2..], 16);
        if (env("BF_LOG") is { Length: > 0 } log0) System.IO.File.AppendAllText($"{log0}.{Environment.ProcessId}", a + "\n");
        try {
            string text = new rcread.Src(rcread.start(a)).text(); var fl = game.flags(a); var r = rcbatch.run([((Val)0L, text, va, size)], fl)[0L]; long d = rcread.dist(r); if (r.ok != true) return new Lst<Val>([a, size, d, d, "", 0, (r.err ?? "").Cut(0, 80)]);
            var (e, t, log, n) = rcback.settle(text, fl, va, size, r); var why = new Lst<Val>();
            if (e > 0 && e < 1 << 20) foreach (string w in rcback.open(t, fl, t == text ? r : rcbatch.run([((Val)0L, t, va, size)], fl)[0L], va)) why.Add(w);
            return new Lst<Val>([a, size, d, e, "; ".Join(log), n, "", Val.Of(why)]);
        } catch (Exception e) { return new Lst<Val>([a, size, 1 << 20, 1 << 20, "", 0, errname(e) + ": " + e.Message.Cut(0, 120) + (env("PV_STACK") == "1" ? e.StackTrace : "")]); }
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.Where(x => x.StartsWith(k + "=")).Select(x => x[(k.Length + 1)..]).FirstOrDefault();
        var W = argv.Where(x => !x.Contains('=')).ToList(); long most = long.Parse(opt("max") ?? "1000000"); var A = new List<object?>();
        foreach (var z in Json.loads(read(rcpath.in_project($"runs/low/{W[0]}.json"))).As<Lst<Val>>()!) if (z[2].IsInt && (long)z[2] is > 0 and var d && d <= most) A.Add(new Lst<Val>([z[0], z[1]]));
        if (opt("n") is { } n) A = A.Take(int.Parse(n)).ToList(); var R = new List<Lst<Val>>(); foreach (var z in Pool.map("scripts.backfirst.f", A, game.procs)) if (z.As<Lst<Val>>() is { } o) R.Add(o);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{W[1]}.json"), Json.dumps(new Lst<Val>(R.Select(o => Val.Of(o)))));
        var K = R.Where(o => ((string)o[6]!) == "" && (long)o[2] > 0).ToList(); print($"{W[0]}: {A.Count} misses, {K.Count} asked; exact now {K.Count(o => (long)o[3] == 0)}, nearer {K.Count(o => (long)o[3] > 0 && (long)o[3] < (long)o[2])}, rows {K.Sum(o => (long)o[2])} -> {K.Sum(o => (long)o[3])}, texts {K.Sum(o => (long)o[5])}");
        foreach (var g in K.Where(o => o.Count > 7).SelectMany(o => o[7].As<Lst<Val>>()!.Select(w => (string)w!)).GroupBy(w => w).OrderByDescending(g => g.Count()).Take(24)) print($"  {g.Count(),5} {g.Key}");
        foreach (var g in R.Where(o => ((string)o[6]!) != "").GroupBy(o => ((string)o[6]!).Cut(0, 60)).OrderByDescending(g => g.Count()).Take(4)) print($"  {g.Count()} {g.Key}");
    }
}
