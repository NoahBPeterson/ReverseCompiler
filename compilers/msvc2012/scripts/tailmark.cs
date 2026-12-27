namespace scripts;

/// <summary>tailmark N SEED [SHOW]: how often `test r, r` stands directly behind an instruction that has set the flags for r already, by the kind
/// of the block. PpSsaTest 1007ff90 removes such a test inside a block, so one that is left was in another block at that time:
/// FgDoCommonTailMerge 100b4e10 has pulled the equal ends of the ways above it down later</summary>
public static class tailmark {
    static readonly Lst<string> ALU = ["and", "or", "xor", "add", "sub", "neg", "shr", "shl", "sar", "inc", "dec"];
    public static Lst<object?> f(Val a) {
        Lst<object?> R = [];
        foreach (var t in a.As<Lst<Val>>()!) {
            long va = (long)t[0], size = (long)t[1];
            try {
                var fn = new rcfn.Fn(va, size);
                foreach (var b in fn.blocks)
                    for (long i = b.start; i + 1 < b.end; i++) {
                        var (x, y) = (fn.ins[i], fn.ins[i + 1]);
                        if (y.mn != "test" || y.ops.Count != 2 || y.ops[0].k != "r" || y.ops[1].k != "r" || y.ops[0].reg != y.ops[1].reg) continue;
                        if (!ALU.Contains(x.mn) || x.ops[0].k != "r" || x.ops[0].reg != y.ops[0].reg || x.ops[0].w != y.ops[0].w) continue;
                        string user = i + 2 < b.end ? fn.ins[i + 2].mn : "-";
                        long far = b.pred.Count(p => fn.blocks.First(q => q.idx == p).succ.Count == 1);
                        R.Add($"{x.mn}|{user}|{(b.pred.Count > 1 ? far == b.pred.Count ? "join of plain ways" : "join" : "one way")}|{hex(va)}|{hex(x.addr)}");
                    }
            }
            catch (Exception) { }
        }
        return R;
    }
    public static void main(Lst<string> argv) {
        var S = game.pick(int64(argv[0]), int64(argv[1]));
        Lst<string> A = [.. Pool.map("scripts.tailmark.f", new Lst<object?>(game.chunks(S, 40).Select(x => (object?)x)), game.procs).SelectMany(v => ((Val)v!).As<Lst<Val>>()!).Select(v => (string)v)];
        foreach (var g in A.GroupBy(x => x.SplitBy("|")[2] + " " + x.SplitBy("|")[0]).OrderByDescending(g => g.Count())) print(g.Count(), g.Key, " ".Join(g.Take(5).Select(x => x.SplitBy("|")[4] + ":" + x.SplitBy("|")[1])));
        print("functions with the mark:", set(A.Select(x => x.SplitBy("|")[3])).Count, "of", S.Count);
    }
}
