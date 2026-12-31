namespace scripts;

/// <summary>listprobe FILE.cpp [POINT]: the canonical first list (GlobalOptimize:enter, or POINT) of every function of a probe, and the code size</summary>
public static class listprobe {
    public static void main(Lst<string> argv) {
        string text = read(argv[0]); var fl = new Lst<string>(["/O2", "/GS-", "/MD", "/GR"]); var c = rcil0.capture(text, fl, point: argv.Count > 1 ? argv[1] : "GlobalOptimize:enter");
        foreach (var (name, F) in c.funcs.Items.OrderBy(q => q.k)) { var L = new rcprint.Canon(F).lines; print($"== {name}: {L.Count} lines"); foreach (var l in L) print("   " + l); }
    }
}
