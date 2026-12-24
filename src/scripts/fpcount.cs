namespace scripts;

/// <summary>fpcount OUT[,OUT] : functions whose frame register differs between the game and the first text (rows of the prologue)</summary>
public static class fpcount {
    static readonly Rx FRAME = re.compile(@"(mov rbp, rsp|lea rbp, \[rsp)");
    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        Lst<(long? n, long size, string a)> A = [], B = [];
        foreach (var o in argv[0].SplitBy(","))
            foreach (var r in Json.load(W + o + ".json").As<Lst<Val>>()!) {
                string a = (string)r[0]; long size = (long)r[1]; long? n = r[2].IsNone ? null : (long)r[2]; var D = r[4].As<Lst<Val>>()!.Cut(null, 6);
                bool has(long side) => D.SelectMany(d => d[side].As<Lst<Val>>()!).Any(t => FRAME.match(((string)t).SplitBy(" ", 1)[-1]) is not null);
                if (has(1) && !has(2)) A.Add((n, size, a));
                else if (has(2) && !has(1)) B.Add((n, size, a));
            }
        foreach (var (nm, L0) in new[] { ("frame register only in the game", A), ("only in ours", B) }) {
            var L = L0.Where(x => x.n is not null).ToLst();
            print(nm, L.Count, "| nearest:", " ".Join(sorted(L).Cut(null, 14).Select(x => F("%s:%d/%d", x.a, x.n, x.size))));
        }
    }
}
