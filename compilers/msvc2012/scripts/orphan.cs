namespace scripts;

/// <summary>orphan N SEED: jumps nothing leads to (behind a return or a jump, no jump goes there), and what goes to the same target.
/// MdmOptimizeRedundantMoveZero 10140f50 takes `xor r,r` out of the way a `test r,r` has found 0 and leads the jump on</summary>
public static class orphan {
    public static Lst<object?> f(Val a) {
        Lst<object?> R = [];
        foreach (var t in a.As<Lst<Val>>()!) {
            long va = (long)t[0], size = (long)t[1];
            try {
                var fn = new rcfn.Fn(va, size); var goal = new HashSet<long>();
                foreach (var x in fn.ins) if (x.mn.StartsWith('j') && x.ops.Count == 1 && x.ops[0].k == "i") goal.Add(x.ops[0].val);
                for (int i = 1; i < fn.ins.Count; i++) {
                    var (p, x) = (fn.ins[i - 1], fn.ins[i]);
                    if (x.mn != "jmp" || !(p.mn is "ret" or "jmp" or "int3") || goal.Contains(x.addr) || x.ops[0].k != "i") continue;
                    var to = x.ops[0].val; var W = fn.ins.Where(q => q != x && q.mn.StartsWith('j') && q.ops[0].k == "i" && q.ops[0].val == to).Select(q => q.mn).ToLst();
                    R.Add($"{(W.Count == 0 ? "alone" : W.Contains("je") ? "je" : W[0])}|{hex(x.addr)}|{size}");
                }
            }
            catch (Exception) { }
        }
        return R;
    }
    public static void main(Lst<string> argv) {
        var S = game.pick(int64(argv[0]), int64(argv[1]));
        Lst<string> A = [.. Pool.map("scripts.orphan.f", new Lst<object?>(game.chunks(S, 40).Select(x => (object?)x)), game.procs).SelectMany(v => ((Val)v!).As<Lst<Val>>()!).Select(v => (string)v)];
        foreach (var g in A.GroupBy(x => x.SplitBy("|")[0]).OrderByDescending(g => g.Count())) print(g.Count(), g.Key, " ".Join(g.OrderBy(x => int64(x.SplitBy("|")[2])).Take(12).Select(x => x.SplitBy("|")[1] + ":" + x.SplitBy("|")[2])));
    }
}
