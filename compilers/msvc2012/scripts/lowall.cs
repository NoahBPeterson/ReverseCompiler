namespace scripts;

/// <summary>lowall OUT OLDTAG[,OLDTAG]: best straight rows (all lifter axes, no search) of every pool function -> comparison</summary>
public static class lowall {
    /// <summary>address -> [address, rows, choices that are not the default], [address, None, None | error]</summary>
    public static object? one(Val q) {
        string a = (string)q;
        try {
            var (L, size, d) = rcread.lifted(a);
            return L.Count > 0 ? new Tup(a, L[0].r, Val.Of(new Obj(L[0].q.Items.Where(x => x.v != d.Get(x.k)).Select(x => (x.k, (Val)x.v))))) : new Tup(a, Val.None, Val.None);
        }
        catch (Exception e) { return new Tup(a, Val.None, $"{errname(e)}: {e.Message.Cut(0, 90)}"); }
    }
    public static void main(Lst<string> argv) {
        string P = rcpath.in_project("runs/low/");
        var old = new Dict<string, Obj>();
        foreach (var t in argv[1].SplitBy(","))
            foreach (var l in lines(P + t + ".jsonl")) { var r = Json.loads(l).As<Obj>()!; old[r.Str("addr")] = r; }
        var N = new Dict<string, (Val n, Val h)>();
        foreach (var x in Pool.map("scripts.lowall.one", sorted(old, a => on(old[a].Get("size")) ? -old[a].Long("size") : 0).Select(a => (object?)a), 2)) N[(string)x[0]] = (x[1], x[2]);
        Json.dump(new Obj(N.Items.Select(q => (q.k, Val.Of(new Lst<Val> { q.v.n, q.v.h })))), P + argv[0] + ".json");
        var both = N.Where(a => !N[a].n.IsNone && !old[a].Get("low").IsNone).Select(a => ((long)old[a]["low"], (long)N[a].n, a)).ToLst();
        var up = sorted(both.Where(x => x.Item2 < x.Item1));
        var dn = sorted(both.Where(x => x.Item2 > x.Item1));
        var lost = N.Where(a => N[a].n.IsNone && !old[a].Get("low").IsNone).Select(a => new Tup(a, N[a].h)).ToLst();
        print("exact straight: old", old.Values.Count(r => r.Get("low") == 0), "new", N.Values.Count(x => x.n == 0));
        print("better", up.Count, up.Cut(0, 40)); print("worse", dn.Count, dn.Cut(0, 40)); print("no text now", lost.Cut(0, 20));
    }
}
