namespace scripts;

/// <summary>symal FILE.cpp [NAME ..]: the variables of each function's first list with class, size and alignment (symbol +0x30: log2 + 1)</summary>
public static class symal {
    public static void main(Lst<string> argv) {
        var W = argv.Cut(1);
        foreach (var (nm, F) in rcil0.capture(read(argv[0]), ["/O2", "/GS-", "/MD", "/EHsc", "/GR"]).funcs.Items) {
            if (W.Count > 0 && !W.Any(w => nm == w)) continue;
            var L = new Lst<string>();
            foreach (var (b, y) in F.syms.Items) if (y.kind is 4 or 5 && (y.hex ?? "").Length >= 0x68) L.Add(Fmt.F("%s%d class %d size %d align %d", y.kind == 5 ? "P" : "L", b, y.cls, y.tsize, 1L << (int)(Bytes.FromHex(y.hex!).U32(0x30) - 1)));
            print(nm.PadRight(5) + " " + string.Join("; ", L));
        }
    }
}
