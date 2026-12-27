namespace scripts;

/// <summary>funforms [N=24]: the cleanup / catch pieces that are functions of the index, grouped by their instruction form (operands blanked)</summary>
public static class funforms {
    public static void main(Lst<string> argv) {
        var P = Json.obj(rcpath.in_project("data/ehparent.json"));
        var A = dict(game.functions());
        var C = new Counter<(string, string)>(); Dict<(string, string), Lst<Tup>> E = new(); Dict<(string, string), Set<string>> PF = new(() => []);
        foreach (var (a, q) in P.Items) {
            var (p, kind, k) = ((string)q[0], (string)q[1], q[2]);
            long v = int64(a, 16);
            if (!A.Has(v)) continue;
            var T = new Lst<string>();
            foreach (var i in rccmp.MD.disasm(rcpe.image().read(v, A[v]), v)) {
                string x = i.mnemonic + " " + i.op_str;
                x = re.sub(@"\[rbp ?[+-] ?0x[0-9a-f]+\]", "[F]", x); x = re.sub(@"\[rip ?[+-] ?0x[0-9a-f]+\]", "[G]", x);
                x = re.sub(@"\[r[a-z0-9]+ ?\+ ?0x[0-9a-f]+\]", "[r+N]", x); x = re.sub(@"0x1[0-9a-f]{8}", "T", x); x = re.sub(@"0x[0-9a-f]{3,}|\b\d{3,}\b", "N", x);
                x = x.Replace(" ptr", "").Replace("qword ", "q").Replace("dword ", "d");
                T.Add(x);
            }
            string s = "; ".Join(T);
            s = s.Replace("push rbp; sub rsp, 0x20; mov rbp, rdx; ", "<< ").Replace("add rsp, 0x20; pop rbp; ret ", ">>").Replace("add rsp, 0x20; pop rbp; ret", ">>");
            var key = (kind, T.Count < 16 ? s : $"long {T.Count / 10 * 10}");
            C[key] += 1; E.SetDefault(key, () => []).Add(new(a, p, k)); PF[key].Add(p);
        }
        print(sum(C.Values), "pieces,", C.Count, "forms");
        foreach (var (k, n) in C.MostCommon(argv.Count > 0 ? int64(argv[0]) : 24)) print(F("%4d %3d parents %-7s %s   %s", n, PF[k].Count, k.Item1, k.Item2.Cut(null, 230), E[k][0]));
    }
}
