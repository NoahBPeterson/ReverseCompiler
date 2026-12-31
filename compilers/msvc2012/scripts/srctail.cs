namespace scripts;

/// <summary>srctail ADDR [N]: the last N lines (default 90) of the true source of a known function (TEST SET viewing tool of the flow agent)</summary>
public static class srctail {
    public static void main(Lst<string> argv) {
        string t = (rcprint.truth_cap(argv[0]) ?? throw new ValueError("no source")).text; var L = t.SplitBy("\n"); long n = argv.Count > 1 ? int64(argv[1]) : 90;
        print("\n".Join(L.Cut(Math.Max(0, L.Count - n)).Select(x => x.Cut(null, 170))));
    }
}
