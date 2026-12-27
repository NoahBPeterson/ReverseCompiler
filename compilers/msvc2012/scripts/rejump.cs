namespace scripts;

/// <summary>rejump N SEED: conditional jumps whose target begins with the very compare they have just used.  FgCompareMerge 100b4910 sends such a jump past the compare,
/// so one that is left had something else at its target at that time (a second label, an instruction that vanished later)</summary>
public static class rejump {
    public static Lst<object?> f(Val a) {
        Lst<object?> R = [];
        foreach (var t in a.As<Lst<Val>>()!) {
            long va = (long)t[0], size = (long)t[1];
            try {
                var fn = new rcfn.Fn(va, size);
                foreach (var b in fn.blocks) {
                    if (b.end - b.start < 2) continue;
                    var (c, j) = (fn.ins[b.end - 2], fn.ins[b.end - 1]);
                    if (!(c.mn is "test" or "cmp") || !j.mn.StartsWith('j') || j.mn == "jmp" || b.succ.Count != 2) continue;
                    foreach (var q in fn.blocks) {
                        if (!b.succ.Contains(q.idx) || q.idx == b.idx + 1 || q.end - q.start < 1) continue;
                        var d = fn.ins[q.start];
                        if (d.text != c.text) continue;
                        string g = q.end - q.start > 1 ? fn.ins[q.start + 1].mn : "-", v = b.end - 3 >= b.start ? fn.ins[b.end - 3].mn : "-";
                        R.Add($"{c.mn}|{j.mn}|{g}|{q.pred.Count}|{hex(va)}|{hex(j.addr)}|{size}|{v}");
                    }
                }
            }
            catch (Exception) { }
        }
        return R;
    }
    public static void main(Lst<string> argv) {
        var S = game.pick(int64(argv[0]), int64(argv[1]));
        Lst<string> A = [.. Pool.map("scripts.rejump.f", new Lst<object?>(game.chunks(S, 40).Select(x => (object?)x)), game.procs).SelectMany(v => ((Val)v!).As<Lst<Val>>()!).Select(v => (string)v)];
        foreach (var g in A.GroupBy(x => " ".Join(x.SplitBy("|").Cut(0, 3))).OrderByDescending(g => g.Count()).Take(12)) print(g.Count(), g.Key, " ".Join(g.OrderBy(x => int64(x.SplitBy("|")[6])).Take(6).Select(x => x.SplitBy("|")[5] + ":" + x.SplitBy("|")[6])));
        print("functions:", set(A.Select(x => x.SplitBy("|")[4])).Count, "of", S.Count);
    }
}
