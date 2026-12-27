namespace scripts;

/// <summary>keepwall TEXTS.json: exact texts that hold `v = v ? v : v;` (rcread.keep). Every such line replaced by a barrier `__assume(1);`, by an assumption that reads the variable, or taken out: how many stay exact.
/// GoptSingleUseCopyProp 1010c770: an assumption (tuple 0x58d) refuses every pending definition of the block</summary>
public static class keepwall {
    static readonly Rx KEEP = re.compile(@"^(\s*)(v\d+) = \2 \? \2 : \2;$", re.M);

    public static void main(Lst<string> argv) {
        var T = Json.obj(argv[0]).Items.Select(x => (a: (string)x.Item1, t: (string)x.Item2)).ToLst();
        var V = new (string n, Func<string, string> f)[] {
            ("as it is", t => t), ("line taken out", t => KEEP.sub("", t)), ("__assume(1)", t => KEEP.sub(@"\1__assume(1);", t)), ("__assume(v == v)", t => KEEP.sub(@"\1__assume(\2 == \2);", t)),
        };
        var C = new Dict<string, Lst<string>>();
        foreach (var B in T.GroupBy(x => string.Join(" ", game.flags(x.a)))) {
            var fl = game.flags(B.First().a); var items = new Lst<(Val, string, long, long)>();
            foreach (var (a, t) in B) foreach (var (n, f) in V) items.Add(((Val)$"{a} {n}", f(t), int64(a, 16), rctruth.size(a)));
            var X = rcbatch.run(items, fl);
            foreach (var (k, _, _, _) in items) { var (a, n) = (((string)k).Split(' ')[0], ((string)k).Split(' ', 2)[1]); if (X.TryGet(k, out var r) && r is not null && rcread.dist(r) == 0) C.SetDefault(n, []).Add(a); }
        }
        foreach (var (n, _) in V) print(n, C.Get(n, [])!.Count, "of", T.Count);
        print("exact with the line, not with __assume(1):", string.Join(" ", C.Get("as it is", [])!.Except(C.Get("__assume(1)", [])!).Take(20)));
    }
}
