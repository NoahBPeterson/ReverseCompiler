namespace scripts;

/// <summary>stagel FILE.cpp NAME POINT [POINT ..]: the instruction list of one function of a probe at routines of the compiler (POINT = `Routine:enter` or `Routine:leave`)</summary>
public static class stagel {
    public static void main(Lst<string> argv) {
        foreach (var pt in argv.Cut(2)) {
            var r = rcil0.capture(read(argv[0]), rcil0.DEFAULT_FLAGS, pt);
            print("=== " + pt, "rc", r.rc, "functions", r.funcs.Count);
            foreach (var (nm, Fn) in r.funcs.Items) {
                if (nm != argv[1]) continue;
                foreach (string ln in rcil0.lines(Fn, false)) print("  " + ln);
                foreach (var w in Fn.rows.Where(z => z.cases is not null)) print("  cases", " ".Join(w.cases!.Select(c => c.Item1 == c.Item2 ? $"{c.Item1}>{c.Item3 & 0xffff:x}" : $"{c.Item1}..{c.Item2}>{c.Item3 & 0xffff:x}")), "default", w.@default is long d ? $"{d & 0xffff:x}" : "none", "flags", w.table);
            }
        }
    }
}
