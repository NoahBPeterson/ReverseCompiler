namespace scripts;

/// <summary>deadload N SEED : loads whose register is written again in the same block without a read in between (dead loads of the game's code), by register pair</summary>
public static class deadload {
    /// <summary>name of a register or of a part of it -> the 64-bit register</summary>
    static readonly Dict<string, string> FAM = families();
    static Dict<string, string> families() {
        var FAM = new Dict<string, string>();
        foreach (var r in new[] { "ax", "bx", "cx", "dx" }) foreach (var n in new[] { "r" + r, "e" + r, r, r.Cut(0, 1) + "l", r.Cut(0, 1) + "h" }) FAM[n] = "r" + r;
        foreach (var r in new[] { "si", "di", "bp" }) foreach (var n in new[] { "r" + r, "e" + r, r, r + "l" }) FAM[n] = "r" + r;
        foreach (var k in range(8, 16)) foreach (var n in new[] { $"r{k}", $"r{k}d", $"r{k}w", $"r{k}b" }) FAM[n] = $"r{k}";
        return FAM;
    }
    static readonly Rx RG = re.compile(@"\b(" + "|".Join(sorted(FAM, n => (long)n.Length, reverse: true)) + @")\b"), LOAD = re.compile(@"^(\w+), (qword|dword) ptr \[(.*)\]$");

    public static void main(Lst<string> argv) {
        var A = game.pick(int64(argv[0]), int64(argv[1]));
        var C = new Counter<string>(); Dict<string, Lst<string>> X = new(() => []);
        long n = 0;
        static Lst<string> regs(string t) => new(RG.findall(t).Select(x => FAM[x]));
        foreach (var (va, z) in A) {
            string a = hex(va); rccmp.IL G;
            try { G = rccmp.game(va, z); } catch (Exception) { continue; }
            n += 1;
            foreach (var (i, x) in enumerate(G)) {
                var m = x.mn == "mov" ? LOAD.match(x.ops) : null;
                if (m is null || !FAM.Has(m.g(1))) continue;
                string d = FAM[m.g(1)];
                foreach (var y in G.Cut(i + 1, i + 12)) {
                    if (y.mn.At(0) == 'j' || y.mn is "ret" or "call") {
                        if (y.mn == "call" && d == "rax" && !y.ops.Contains("rax")) C["dead"] += 1;
                        break;
                    }
                    var o = y.ops.SplitBy(", ", 1);
                    var R = regs(y.ops);
                    if (!R.Contains(d) && y.mn is not ("cdq" or "cqo" or "mul" or "div" or "idiv" or "rep" or "cdqe")) continue;
                    bool w = y.mn is "mov" or "lea" or "movzx" or "movsx" or "movsxd" && FAM.Get(o[0]) == d && !regs(o[1]).Contains(d) && o[0].Length > 2 ||
                        y.mn == "xor" && o[0] == o[1] && FAM.Get(o[0]) == d;
                    if (w) {
                        var b = regs(m.g(3)); bool same = b.Count > 0 && b[0] == d;
                        string k = $"{(same ? "same" : d)} <- [{(same ? "same" : "other")}]{(i != 0 && G[i - 1].mn == "call" ? " after call" : "")}";
                        C[k] += 1;
                        X[k].Add(a);
                    }
                    break;
                }
            }
        }
        print(n, "functions");
        foreach (var (k, c) in C.MostCommon(20)) print(F("%5d %s  truth: %s", c, k, X[k].Where(rctruth.has_truth).ToLst().Cut(null, 6)));
    }
}
