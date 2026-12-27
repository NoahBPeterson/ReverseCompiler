namespace scripts;

/// <summary>chkgrep N SEED REGEX [RUN] [k=v ..]: first texts of a random sample that hold a pattern, with the rows of the run</summary>
public static class chkgrep {
    public static object? f(Val H) {
        var o = new Lst<Tup>(); var X = H.As<Lst<Val>>()!; string p = (string)X[0]; var O = X[1].As<Obj>()!;
        foreach (var h in X.Skip(2)) {
            string a = (string)h;
            try {
                string t = rcread.start(a, O); var m = re.search(p, t);
                if (m is not null) o.Add(new(a, re.findall(p, t).Count, m.g(0)));
            } catch (Exception) { }
        }
        return o;
    }
    public static void main(Lst<string> argv) {
        heavy.turn();
        var O = new Obj(argv.Cut(3).Where(x => x.Contains('=')).Select(x => x.SplitBy("=", 1)).Select(x => (x[0], (Val)x[1]))); string run = argv.Cut(3).FirstOrDefault(x => !x.Contains('=')) ?? "first_go1";
        var A = new Lst<string>(game.pick(int64(argv[0]), int64(argv[1])).Select(f => hex(f.va)));
        var rows = dict(Json.load(rcpath.in_project($"runs/low/{run}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2].IsNone ? -1 : (long)r[2])));
        var Q = flat(Pool.map("scripts.chkgrep.f", range(0, A.Count, 40).Select(i => (object?)new Lst<Val>([(Val)argv[2], Val.Of(O), .. A.Cut(i, i + 40).Select(x => (Val)x)])), game.procs).Select(q => q.As<Lst<Val>>()!));
        long d(Val q) => rows.Get((string)q[0], -1);
        print(Q.Count, "functions, exact", Q.Count(q => d(q) == 0));
        foreach (var q in Q.OrderBy(d)) print($"{d(q),8} {(string)q[0]} {(long)q[1]} {((string)q[2]).Replace("\n", " ").Cut(0, 150)}");
    }
}
