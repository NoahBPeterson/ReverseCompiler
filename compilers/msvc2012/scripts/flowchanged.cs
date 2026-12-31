namespace scripts;

/// <summary>flowchanged @LIST OUT OPT[,OPT..]: the texts the printer makes from the true first lists with the options on and with them "0"; writes runs/low/OUT.txt with the
/// addresses whose texts differ (tool of the flow agent, for measuring only where a rule changes something)</summary>
public static class flowchanged {
    public static object? f(Val H) {
        string a = (string)H[0]; var opts = ((string)H[1]).SplitBy(",");
        try {
            if (rcfix.truth(a, "first") is not { } d || d["F"].As<rcil.Fun>() is not { } T) return null;
            foreach (var o in opts) Environment.SetEnvironmentVariable("RCPR_" + o, null);
            string on = new rcil2c.Printer(T).text();
            foreach (var o in opts) Environment.SetEnvironmentVariable("RCPR_" + o, "0");
            string off = new rcil2c.Printer(T).text();
            foreach (var o in opts) Environment.SetEnvironmentVariable("RCPR_" + o, null);
            return on == off ? null : a;
        } catch (Exception e) when (e is not SystemExit) { return null; }
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[0].TrimStart('@')).Words().ToList(); var R = new List<string>();
        foreach (var z in Pool.map("scripts.flowchanged.f", A.Select(a => (object?)new Lst<Val> { a, argv[2] }).ToList(), game.procs)) if (z.As<string>() is { } s) R.Add(s);
        System.IO.File.WriteAllText(rcpath.in_project($"runs/low/{argv[1]}.txt"), string.Join("\n", R) + "\n");
        print($"{A.Count} functions, {R.Count} texts differ");
    }
}
