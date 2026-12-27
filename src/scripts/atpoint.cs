namespace scripts;

/// <summary>atpoint FILE.cpp FUNCTION POINT.. [--flags "/O2 .."]: the instruction list of a function each time the compiler passes a point (ROUTINE:enter or
/// ROUTINE:leave) before its first GlobalOptimize; a list equal to the one before is only named</summary>
public static class atpoint {
    public static void main(Lst<string> argv) {
        long k = argv.Contains("--flags") ? argv.Index("--flags") : -1;
        var flags = new Lst<string>((k >= 0 ? argv[k + 1] : "/O2 /Ob2 /Oi /GS- /GR- /MT").SplitBy(" "));
        var A = k >= 0 ? new Lst<string>(argv.Where((_, i) => i != k && i != k + 1)) : argv;
        var R = rcil0.capture(read(A[0]), flags, seq: A.Cut(2), only: n => n.Contains(A[1]));
        if (R.rc != 0) print(R.@out);
        string last = "";
        foreach (var (point, name, F) in R.seq!) {
            string text = "\n".Join(rcil0.lines(F, false));
            print("==", point, name, text == last ? "(same)" : "");
            if (text != last) print(text);
            last = text;
        }
    }
}
