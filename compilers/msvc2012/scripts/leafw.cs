namespace scripts;

/// <summary>leafw FILE.cpp [NAME]: every operand record of the first list of a probe with its flag words (+0xc, +0x18, +0x1c, +0x3c) and the flag words of new symbols (+8, +0x30, +0x44)</summary>
public static class leafw {
    static string at(string? h, int o) => on(h) && h!.Length >= 2 * o + 8 ? F("%x", Bytes.FromHex(h.Substring(2 * o, 8)).U32(0)) : "-";
    public static void main(Lst<string> argv) {
        var r = rcil0.capture(read(argv[0]), rcil0.DEFAULT_FLAGS);
        if (r.funcs.Count == 0) { print(r.@out.Cut(0, 800)); return; }
        foreach (var (nm, Fn) in r.funcs.Items) {
            if (argv.Count > 1 && nm != argv[1]) continue;
            print("==", nm);
            var L = rcil0.lines(Fn, false); var seen = new Set<long>();
            foreach (var x in Fn.rows.Where(x => (x.fl & 1) != 0)) {
                print(F("  %3d op %03x", x.i!.Value, x.op));
                foreach (var (k, l) in new[] { ("src", x.src!), ("dst", x.dst!) })
                    foreach (var o in l) {
                        var s = o.sym is long v ? Fn.syms.Get(v) : null;
                        print($"        {k} kind {o.k} type {o.cls}:{o.size} {s?.name}{(o.val is { } c ? c.ToString() : "")}  +c {at(o.hex, 0xc)} +18 {at(o.hex, 0x18)} +1c {at(o.hex, 0x1c)}{(o.k is 5 or 6 ? " +3c " + at(o.hex, 0x3c) : "")}" +
                            (s is not null && !seen.Has(o.sym!.Value) ? $"   symbol kind {s.kind} +8 {at(s.hex, 8)} +30 {at(s.hex, 0x30)} +44 {at(s.hex, 0x44)}" : ""));
                        if (o.sym is long q) seen.Add(q);
                    }
            }
        }
    }
}
