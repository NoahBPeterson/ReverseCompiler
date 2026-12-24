namespace scripts;

/// <summary>crosstest N SEED [MIN MAX]: the inverse of FgCrossJumpRemove on every place it fits: rows of the first text without it
/// (0), with it behind the compare only ("") and everywhere ("all"); grouped by where the assignment stands</summary>
public static class crosstest {
    public static void main(Lst<string> argv) {
        var (LO, HI) = argv.Count > 3 ? (int64(argv[2]), int64(argv[3])) : (20, 900);
        var A = new Lst<(long va, long size)>(game.functions().Where(f => LO <= f.size && f.size <= HI));
        A = new Rand(int64(argv[1])).sample(A, min(A.Count, int64(argv[0])));
        var C = new Counter<Val>(); Dict<Val, Lst<string>> E = new(() => []); long n = 0;
        foreach (var (va, z) in A) {
            string a = hex(va); rcfn.Fn X;
            try { X = new rcfn.Fn(va, z); } catch (Exception) { continue; }
            // the bare object: crossed() needs nothing else of it
            var L = (rclow.Lift)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(rclow.Lift));
            (L.opts, L.fn, L.ins, L.B0) = (new Obj { { "cross", "all" } }, X, X.ins, new(X.blocks.Select(b => (b.idx, b))));
            Dict<long, (long h, bool first)> P;
            try { P = L.crossed(); }
            catch (Exception e) { C["error " + errname(e)] += 1; continue; }
            if (P.Count == 0) continue;
            n += 1;
            Set<string> W = [];
            foreach (var (i, (h, first)) in P.Items) {
                long j = L.B0[i].end - 1, c = next(range(j - 1, L.B0[i].start - 1, -1).Where(k => rclow.Lift.SETS.Has(X.ins[k].mn)));
                W.Add((h > c ? "behind" : h == c - 1 ? "in front, next to it" : "in front") + (first ? "" : ", second arm"));
            }
            var key = new Tup(" + ".Join(sorted(W)), X.eh is not null ? "eh" : "");
            var T = new Dict<string, string?>();
            foreach (var o in new[] { "0", "", "all" })
                try { T[o] = rcread.start(a, on(o) ? new Obj { { "cross", o } } : new Obj()); }
                catch (Exception) { T[o] = null; }
            var R = rcbatch.run(new(T.Items.Where(q => on(q.v)).Select(q => ((Val)q.k, q.v!, va, z))), game.flags(a));
            long? rows(string o) => R.TryGet(o, out var r) && r.ok == true ? r.rows : null;
            var (v0, v1, v2) = (rows("0"), rows(""), rows("all"));
            C[key + new Tup("functions")] += 1;
            foreach (var (o, x) in new[] { ("without", v0), ("behind only", v1), ("all", v2) }) C[key + new Tup("exact " + o)] += x == 0 ? 1 : 0;
            string k2 = v2 is not null && (v0 is null || v2 < v0) ? "all better" : v0 is not null && (v2 is null || v2 > v0) ? "all worse" : "same";
            C[key + new Tup(k2)] += 1;
            if (E[key + new Tup(k2)].Count < 7) E[key + new Tup(k2)].Add(F("%s:%s/%s/%s", a, v0, v1, v2));
        }
        print(A.Count, "functions,", n, "with a place");
        foreach (var (k, v) in sorted(C.Items, q => str((q.k, q.v)))) print(F("%5d  %s   %s", v, k.IsTup ? " | ".Join(((Tup)k).Select(x => (string)x)) : (string)k, " ".Join(E.Get(k, []))));
    }
}
