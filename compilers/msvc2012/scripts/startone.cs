using System; using System.Threading;
namespace scripts;

/// <summary>startone ADDR [SECONDS] [OUT.cpp]: the first text of one function, with the time of its three parts (lifting, axes, printing); ends after SECONDS wherever it stands.  Made for functions above 4 KB and for sampling (RC_PROCS does not matter, one thread)</summary>
public static class startone {
    public static void main(Lst<string> argv) {
        string a = argv[0]; int secs = argv.Count > 1 ? int.Parse(argv[1]) : 100; var clock = System.Diagnostics.Stopwatch.StartNew(); double at() => clock.Elapsed.TotalSeconds; string part = "lifting";
        var t = new Thread(() => {
            try {
                if (argv.Count < 3) {   // the parts apart, which costs one more lift
                    var L = new rclow.Lift(rceh.owner(a), new Obj()); print($"lifted {at():0.0} s, {L.turnsmost} rounds at most"); part = "axes"; var A = rclow.axes(L); print($"axes {at():0.0} s"); part = "printing";
                }
                string s = rcread.start(a); print($"text {at():0.0} s, {s.Split('\n').Length} lines"); if (argv.Count > 2) System.IO.File.WriteAllText(argv[2], s);
            } catch (Exception e) { print($"{part}: {errname(e)} {e.Message.Cut(0, 200)} after {at():0.0} s"); if (env("PV_STACK") == "1") print(e.StackTrace ?? ""); }
        }, 1 << 29); t.Start(); if (!t.Join(secs * 1000)) print($"stopped after {secs} s in: {part}"); warn("done"); Environment.Exit(0);
    }
}
