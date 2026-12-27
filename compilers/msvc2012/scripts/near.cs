namespace scripts;

/// <summary>near TAG MAXROWS [MINROWS] [ADDR..]: the differing rows of the best texts that are close, one block per function</summary>
public static class near {
    public static void main(Lst<string> argv) {
        string tag = argv[0]; long mx = int64(argv[1]), lo = argv.Count > 2 ? int64(argv[2]) : 1;
        var only = set(argv.Cut(3));
        var R = new Dict<string, Obj>();
        foreach (var l in lines(rcpath.in_project($"runs/low/{tag}.jsonl"))) { var r = Json.loads(l).As<Obj>()!; R[r.Str("addr")] = r; }
        var Q = sorted(R.Items.Where(q => q.v.Get("rows").IsInt && lo <= q.v.Long("rows") && q.v.Long("rows") <= mx && (!on(only) || only.Has(q.k))).Select(q => (n: q.v.Long("rows"), z: q.v.Long("size"), a: q.k)));
        foreach (var (n, z, a) in Q) {
            var r = R[a];
            var x = rcbatch.run([("k", r.Str("text"), int64(a, 16), z)], new(r["flags"].As<Lst<Val>>()!.Select(f => (string)f).Where(f => f != "/TC")))["k"];
            print("==", a, z, "rows", n, "how", str(r.Get("how")).Cut(0, 150));
            string f(Lst<rccmp.GI> L) => " | ".Join(L.Select(i => str(i).Cut(-60)));
            foreach (var (t, g, o) in x.diff.Cut(0, 6)) { print("   G", f(g).Cut(0, 230)); print("   O", f(o).Cut(0, 230)); }
        }
    }
}
