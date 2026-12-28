namespace scripts;

/// <summary>texts NAME ..: the first text of every function in runs/low/NAME.json (result of `first`), saved as runs/low/claude/txt_NAME.json {address: [size, rows, text]}; nothing is compiled</summary>
public static class texts {
    /// <summary>[address, size, rows] -> [address, size, rows, text]</summary>
    public static object? f(Val x) {
        string a = (string)x[0]!, t;
        try { t = rcread.start(a); } catch (Exception e) { t = "! " + errname(e); }
        return new Lst<object?> { a, (long)x[1], x[2].IsNone ? null : (long)x[2], t };
    }

    public static void main(Lst<string> argv) {
        foreach (var n in argv) {
            var A = Json.load(rcpath.in_project($"runs/low/{n}.json")).As<Lst<Val>>()!;
            var o = new Dict<string, object?>();
            foreach (var z in Pool.map("scripts.texts.f", A.Select(r => (object?)new Lst<object?> { (string)r[0]!, (long)r[1], r[2].IsNone ? null : (long)r[2] }), game.procs))
                o[(string)z[0]!] = new Lst<object?> { z[1], z[2], z[3] };
            Json.dump(o, rcpath.in_project($"runs/low/claude/txt_{n}.json"));
            print(n, o.Count, "texts");
        }
    }
}
