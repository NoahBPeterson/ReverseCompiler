namespace scripts;

/// <summary>rownorm: the shape of one instruction row: registers by size, numbers as N, stack places as [S], memory as [M] (clus, classlist, missclass)</summary>
public static class rownorm {
    static readonly string[] R64 = "rax rcx rdx rbx rsi rdi rbp r8 r9 r10 r11 r12 r13 r14 r15".Split(), R32 = "eax ecx edx ebx esi edi ebp r8d r9d r10d r11d r12d r13d r14d r15d".Split(),
        R16 = "ax cx dx bx si di bp r8w r9w r10w r11w r12w r13w r14w r15w".Split(), R8 = "al cl dl bl sil dil bpl r8b r9b r10b r11b r12b r13b r14b r15b ah bh ch dh".Split();
    static readonly Dictionary<string, string> K = R64.Select(r => (r, "r64")).Concat(R32.Select(r => (r, "r32"))).Concat(R16.Select(r => (r, "r16"))).Concat(R8.Select(r => (r, "r8"))).ToDictionary(q => q.Item1, q => q.Item2);
    static readonly Rx AT = re.compile(@"^\s*[0-9a-f]+ "), ST = re.compile(@"\[rsp[^\]]*\]"), NUM = re.compile(@"0x[0-9a-f]+|\b\d+\b"), WORD = re.compile(@"\b[a-z][a-z0-9]*\b"), XMM = re.compile(@"^xmm\d+$"), MEM = re.compile(@"\[r64[^\]]*\]");
    public static string norm(string t) {
        t = AT.sub("", t);
        var (m, _, o) = t.Partition(" ");
        o = ST.sub("[S]", o); o = NUM.sub("N", o);
        o = WORD.sub(x => K.TryGetValue(x.g(), out var k) ? k : XMM.sub("xmm", x.g()), o);
        o = o.Replace("qword ptr ", "q").Replace("dword ptr ", "d").Replace("word ptr ", "w").Replace("byte ptr ", "b");
        o = MEM.sub("[M]", o);
        if (m.StartsWith("j", StringComparison.Ordinal) || m == "call") o = !o.Contains('[') ? "N" : "[M]";
        return (m + " " + o).Strip();
    }
}
