namespace scripts;

/// <summary>asm ADDR [FROM TO]: the instructions of a function of the game</summary>
public static class asm {
    public static void main(Lst<string> argv) {
        var L = new rclow.Lift(argv[0]);
        long a = argv.Count > 1 ? int64(argv[1], 16) : 0, z = argv.Count > 2 ? int64(argv[2], 16) : long.MaxValue;
        foreach (var x in L.ins) if (x.addr >= a && x.addr <= z) print(str(x));
    }
}
