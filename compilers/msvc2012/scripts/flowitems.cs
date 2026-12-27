namespace scripts;

/// <summary>flowitems ADDR: the flow of a known function's true first list as the printer sees it: as listed, with the parts of the loops taken back
/// (breaks), with the tests joined; other statements are folded</summary>
public static class flowitems {
    static string line(Lst<Val> x) => (string)x[0] switch {
        "lab" => $"L{(long)x[1]}:",
        "goto" => $"  goto L{(long)x[1]}" + (x[2] == 0x103 ? " (made)" : ""),
        "if" => $"  if {str(x[1]).Cut(null, 90)} -> L{(long)x[2]} {(string)x[3]}{(x.Count > 5 ? " early" : "")}",
        _ => "  " + str(x[1]).Cut(null, 60)
    };

    public static void main(Lst<string> argv) {
        var P = new rcil2c.Printer((rcprint.truth_cap(argv[0]) ?? throw new ValueError("no true list")).F!);
        P.watch = (name, L) => {
            print("==", name);
            long n = 0;
            foreach (var x in L) {
                if (x[0] == "txt") { n++; continue; }
                if (n > 0) print($"    ..{n}");
                n = 0;
                print(line(x));
            }
            if (n > 0) print($"    ..{n}");
        };
        P.text();
    }
}
