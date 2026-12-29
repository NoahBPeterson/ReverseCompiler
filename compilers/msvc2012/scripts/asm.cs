namespace scripts;

/// <summary>asm ADDR [FROM TO] | list=FILE: the instructions of a function of the game, or of all whose addresses stand in the file (one "== ADDR" line in front of each)</summary>
public static class asm {
    public static void main(Lst<string> argv) {
        if (argv[0].StartsWith("list=")) {
            foreach (string w in System.IO.File.ReadAllText(argv[0].Cut(5)).Split()) {
                if (w == "") continue;
                print("== " + w);
                try { foreach (var x in new rcfn.Fn(int64(w, 16), rctruth.size_of(w) ?? throw new rcfn.Unsupported("no size")).ins) print(str(x)); }
                catch (rcfn.Unsupported e) { print("-- " + e.Message); }
            }
            return;
        }
        long at = int64(argv[0], 16);
        var L = new rcfn.Fn(at, rctruth.size_of(argv[0]) ?? throw new rcfn.Unsupported("no size"));      // decoding only: works where the lifter gives up
        long a = argv.Count > 1 ? int64(argv[1], 16) : 0, z = argv.Count > 2 ? int64(argv[2], 16) : long.MaxValue;
        foreach (var x in L.ins) if (x.addr >= a && x.addr <= z) print(str(x));
    }
}
