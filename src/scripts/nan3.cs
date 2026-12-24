namespace scripts;

/// <summary>nan3 FILE.cpp: the float compares of a probe file under /fp:precise and /fp:fast side by side</summary>
public static class nan3 {
    public static void main(Lst<string> argv) {
        string t = read(argv[0]);
        var O = new Dict<string, Lst<string>>();
        foreach (var fp in new[] { "/fp:precise", "/fp:fast" }) {
            var r = rccl.compile_text(t, ["/O2", "/Gy", "/GS-", fp]);
            if (r.rc != 0) print((r.@out ?? "").Cut(null, 800));
            foreach (var (n, f) in r.funcs.Items)
                O.SetDefault(n.SplitBy("@@")[0].Strip("?"), []).Add(" | ".Join(f.ins.Select(i => (on(i.text) ? i.text : str(i)).Strip().Replace("DWORD PTR ", "").Replace("QWORD PTR ", "q").Replace("XMMWORD PTR ", "x"))));
        }
        foreach (var n in sorted(O)) {
            if (O[n].Count != 2) throw new ValueError($"{n}: {O[n].Count} listings, 2 expected");
            var (p, q) = (O[n][0], O[n][1]);
            print(F("%-4s %s%s", n, p == q ? "both    " : "precise ", p.Cut(null, 300)));
            if (p != q) print("     fast    " + q.Cut(null, 300));
        }
    }
}
