namespace scripts;

/// <summary>pr FILE.cpp [f=FLAG,FLAG] [NAME ..]: compact code of the functions of a probe file</summary>
public static class pr {
    /// <summary>(flags of the compiler, names asked for) of the arguments behind the file</summary>
    public static (Lst<string>, Lst<string>) arguments(Lst<string> argv) {
        Lst<string> fl = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"], W = [];
        foreach (var x in argv)
            if (x.StartsWith("f=")) fl.Extend(x.Cut(2).SplitBy(",").Select(y => "/" + y));
            else W.Add(x);
        return (fl, W);
    }

    public static void main(Lst<string> argv) {
        var (fl, W) = arguments(argv.Cut(1));
        var r = rccl.compile_text(read(argv[0]), fl);
        if (r.rc != 0) print((r.@out ?? "").Cut(-800));
        foreach (var (k, v) in r.funcs.Items) {
            if (W.Count > 0 && !W.Any(w => k.Contains(w))) continue;
            print("--", k); var lab = dict(v.labels.Items.Select(q => (q.v, q.k)));
            var @out = new Lst<string>();
            foreach (var x in v.ins) {
                string t = x.text.Replace(" PTR", "").Replace("DWORD", "d").Replace("QWORD", "q").Replace("BYTE", "b").Replace("SHORT ", "");
                t = re.sub(@"\?(\w+)@@\S+", @"\1", t); t = re.sub(@"\$LN(\d+)@\w+", @"L\1", t);
                @out.Add((lab.Has(x.off) && re.search(@"\d+", lab[x.off]) is { } m ? $"L{m.g()}: " : "") + t);
            }
            print("   " + " | ".Join(@out));
        }
    }
}
