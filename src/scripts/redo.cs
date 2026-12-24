namespace scripts;

/// <summary>redo OUT PATTERN|@LIST.json [max=60]: first texts again (present code) for the functions of a stored first-text run (runs/low/OUT.json) whose
/// differing rows match a regular expression on the game's side or ours (or: that are on a list); prints rows before -> after.  PATTERN 'none' = functions that
/// had no text.</summary>
public static class redo {
    public static void main(Lst<string> argv) {
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!;
        string pat = argv[1];
        long mx = next(argv.Cut(2).Where(x => x.StartsWith("max=")).Select(x => int64(x.Cut(4))), 60);
        Lst<Val> Q;
        if (pat.At(0) == '@') {
            var L = Json.load(pat.Cut(1)).As<Lst<Val>>()!.Select(x => x.IsStr ? (string)x : (string)x[0]).ToSet();
            Q = R.Where(r => L.Has((string)r[0])).ToLst();
        }
        else if (pat == "none") Q = R.Where(r => r[2].IsNone || r[2] >= 1 << 20).ToLst();
        else {
            var p = re.compile(pat);
            Q = R.Where(r => on(r[2]) && r[4].As<Lst<Val>>()!.Any(t => (t[1].As<Lst<Val>>()! + t[2].As<Lst<Val>>()!).Any(x => p.Has((string)x)))).ToLst();
        }
        Q.Sort(r => r[1]); print(Q.Count, "functions"); Q = Q.Cut(null, mx);
        var @out = (Lst<Tup>)((Lst<object?>)first.f(Val.Of(new Lst<Val>(Q.Select(r => (Val)new Tup(int64((string)r[0], 16), r[1]))))) !)[0]!;
        var N = @out.ToDict(r => (string)r[0], r => r);
        var C = new Counter<string>();
        static string show(Val x) => x.IsNone ? "none" : x >= 1 << 20 ? "error" : str(x);
        foreach (var r in Q) {
            var n = N.Get((string)r[0]); Val b = n is not null ? n[2] : Val.None;
            long x = r[2].IsNone ? 1 << 21 : (long)r[2], y = b.IsNone ? 1 << 21 : (long)b;
            C[y == 0 && x != 0 ? "exact" : y < x ? "fewer" : y > x ? "more" : "same"] += 1;
            if (x != y || pat == "none")
                print(F("  %-12s %5d B  %6s -> %-6s %s", r[0], r[1], show(r[2]), show(b), !b.IsNone && b < 1 << 20 ? "" : (n is not null ? (string)n[3] : "").Cut(null, 90)));
        }
        print(dict(C.Items));
    }
}
