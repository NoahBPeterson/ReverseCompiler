namespace scripts;

/// <summary>shared by the scripts: the functions of the game, random choices of them, the flags of the first text</summary>
static class game {
    /// <summary>(address, size) of every function in the order of the index (local/f4check/function_index.json); of an outside program (RCEXT) by address</summary>
    public static Lst<(long va, long size)> functions() => rcpe.EXT is rcext.Project p ? new(sorted(p.sizes.Items, q => q.k).Select(q => (q.k, q.v))) :
        new(Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions").Select(f => f.As<Obj>()!).Select(o => (o["address"].IsStr ? int64(o.Str("address"), 16) : o.Long("address"), o.Long("size"))));
    /// <summary>the first n functions of lo to hi bytes after random.Random(seed).shuffle: the choice every script makes</summary>
    public static Lst<(long va, long size)> pick(long n, long seed, long lo = 24, long hi = 900) {
        var F = new Lst<(long va, long size)>(functions().Where(f => lo <= f.size && f.size <= hi));
        new Rand(seed).shuffle(F);
        return F.Cut(0, n);
    }
    /// <summary>pieces of n for a pool of processes, each as a list of [address, size]</summary>
    public static Lst<Lst<Tup>> chunks(Lst<(long va, long size)> F, long n) => new(range(0, F.Count, n).Select(i => new Lst<Tup>(F.Cut(i, i + n).Select(f => new Tup(f.va, f.size)))));
    /// <summary>processes for a heavy run: RC_PROCS, 2 without it (more than 2 only while the owner is away)</summary>
    public static long procs => int64(env("RC_PROCS", "2"));
    /// <summary>list(rcread.L0_flags(a)[0])</summary>
    public static Lst<string> flags(string a) => new(rcread.L0_flags(a)[0]);
    /// <summary>"0", "1-3" ..: the class of a number of differing rows (null: no text, 1 &lt;&lt; 20 and more: does not compile)</summary>
    public static string rowclass(long? r) => r is null ? "none" : r >= 1 << 20 ? "error" : r == 0 ? "0" : r <= 3 ? "1-3" : r <= 8 ? "4-8" : r <= 20 ? "9-20" : "21+";
    /// <summary>the size classes the tables of the first text use</summary>
    public static readonly (long lo, long hi)[] SIZES = [(24, 32), (32, 60), (60, 120), (120, 300), (300, 901)];
}
