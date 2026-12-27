namespace scripts;

/// <summary>asmof FILE.cpp [NAME ..] [flags=/O2,/GS-,..]: machine code the real compiler makes of a probe file, one line per function and block of up to 6 instructions (names as in the source)</summary>
public static class asmof {
    public static void main(Lst<string> argv) {
        var fl = argv.FirstOrDefault(x => x.StartsWith("flags="))?[6..].Split(',').ToLst() ?? new Lst<string>(["/O2", "/GS-", "/MD", "/EHsc", "/GR"]);
        var W = argv.Cut(1).Where(x => !x.StartsWith("flags=")).ToLst();
        var r = rccl.compile_text(File.ReadAllText(argv[0]), fl);
        if (r.rc != 0) { print((r.@out ?? "").Cut(-1500)); return; }
        foreach (var (n, f) in r.funcs.Items) {
            if (W.Count > 0 && !W.Any(w => n.Contains(w))) continue;
            print("== " + n); var L = f.ins.Select(i => i.text.Strip()).ToList();
            for (int i = 0; i < L.Count; i += 6) print("   " + string.Join(" ; ", L.Skip(i).Take(6).Select(x => System.Text.RegularExpressions.Regex.Replace(x, @"\s+", " "))));
        }
    }
}
