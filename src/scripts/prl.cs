namespace scripts;

/// <summary>prl FILE.cpp [f=FLAG,FLAG] [NAME ..]: the whole code of the functions of a probe file, one line per function</summary>
public static class prl {
    public static void main(Lst<string> argv) {
        var (fl, W) = pr.arguments(argv.Cut(1));
        var r = rccl.compile_text(read(argv[0]), fl);
        if (r.rc != 0) print((r.@out ?? "").Cut(-1200));
        foreach (var (k, v) in r.funcs.Items) {
            if (W.Count > 0 && !W.Any(w => k.Contains(w))) continue;
            print("--", k, "\n  ", "; ".Join(v.ins.Select(i => (on(i.text) ? i.text : str(i)).Strip().Replace("DWORD PTR ", "").Replace("QWORD PTR ", "q").Replace("XMMWORD PTR ", "x"))));
        }
    }
}
