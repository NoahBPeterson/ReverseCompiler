namespace scripts;

/// <summary>flowseq FILE.cpp POINT[,POINT..] [NAME]: every call of the points in time order up to the first GlobalOptimize, canonical lines (probe tool of the flow agent)</summary>
public static class flowseq {
    public static void main(Lst<string> argv) {
        string text = read(argv[0]); var fl = new Lst<string>(["/O2", "/GS-", "/MD", "/GR"]);
        var c = rcil0.capture(text, fl, seq: argv[1].SplitBy(","));
        foreach (var (pt, nm, F) in c.seq) {
            if (argv.Count > 2 && !nm.Contains(argv[2])) continue;
            var L = new rcprint.Canon(F).lines; print($"== {pt} {nm}: {L.Count} lines"); foreach (var l in L) print("   " + l);
        }
    }
}
