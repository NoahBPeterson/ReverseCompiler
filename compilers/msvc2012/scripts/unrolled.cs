namespace scripts;

/// <summary>unrolled ADDR|@FILE ..: loops the compiler unrolled or vectorized (LurUnroll 100866b0, Vectorize 101637f0) as the reader sees them in the bytes: how many it takes back to one loop, and why it leaves the others (rcfn.Fn.unroll)</summary>
public static class unrolled {
    public static object? f(Val H) {
        string a = (string)H!;
        try { var fn = new rcfn.Fn(int64(a, 16), rctruth.size_of(a) ?? throw new rcfn.Unsupported("no size")); fn.unroll(true); return new Tup(a, fn.unrolls, Val.Of(new Lst<Val>(fn.refused.Select(x => (Val)x)))); }
        catch (Exception e) { return new Tup(a, -1L, Val.Of(new Lst<Val> { errname(e) + " " + e.Message.Cut(0, 80) })); }
    }
    public static void main(Lst<string> argv) {
        var A = argv.SelectMany(x => x.StartsWith("@") ? System.IO.File.ReadLines(x[1..]).Select(l => l.Trim().SplitBy(" ")[0]).Where(l => l != "").ToList() : [x]).Distinct().ToList(); long fns = 0, took = 0; var why = new Dictionary<string, List<string>>();
        foreach (var r in A.Count < 4 ? A.Select(x => (Val)Val.Of(f(x))) : Pool.map("scripts.unrolled.f", A.Select(x => (object?)x), game.procs)) {
            long n = (long)r[1]; if (n > 0) { fns++; took += n; }
            foreach (var g in r[2].As<Lst<Val>>()!.Select(x => (string)x).Distinct()) { string k = n < 0 ? g : g.SplitBy(" ", 1)[1]; if (!why.TryGetValue(k, out var L)) why[k] = L = []; L.Add((string)r[0] + "@" + g.SplitBy(" ")[0]); }
        }
        print($"{A.Count} functions, {fns} with {took} loops taken back"); foreach (var (k, L) in why.OrderByDescending(x => x.Value.Count)) print($"{L.Count,5} {k}   {string.Join(" ", L.Take(5))}");
    }
}
