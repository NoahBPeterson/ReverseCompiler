namespace scripts;

/// <summary>clus2 OUT TOP [MINROWS MAXROWS]: misses grouped by the normalized differing rows (addresses, numbers, registers' names kept by class)</summary>
public static class clus2 {
    const string R = "rax|rbx|rcx|rdx|rsi|rdi|rbp|r8|r9|r10|r11|r12|r13|r14|r15";
    static readonly Rx AT = re.compile(@"^[0-9a-f]{6,9} "), RIP = re.compile(@"\[rip( \+ 0x[0-9a-f]+)?\]"), NUM = re.compile(@"0x[0-9a-f]+|\b\d+\b"), D32 = re.compile(@"\b(e(ax|bx|cx|dx|si|di|bp)|r\d+d)\b"),
        Q64 = re.compile($@"\b({R})\b"), B8 = re.compile(@"\b([abcd]l|[sd]il|bpl|r\d+b)\b"), XMM = re.compile(@"\bxmm\d+\b"), W16 = re.compile(@"\b([abcd]x|[sd]i|bp|r\d+w)\b"), DIGITS = re.compile(@"0x[0-9a-f]+|\d+");
    public static string nm(string t) {
        t = AT.sub("", t);
        t = RIP.sub("[G]", t); t = NUM.sub("N", t);
        t = D32.sub("D", t); t = Q64.sub("Q", t);
        t = B8.sub("B", t); t = XMM.sub("X", t); t = W16.sub("W", t);
        return t.Replace("qword ptr ", "q").Replace("dword ptr ", "d").Replace("byte ptr ", "b").Replace("word ptr ", "w").Replace(" + N", "+");
    }
    public static void main(Lst<string> argv) {
        var D = clus.load(argv[0]); long TOP = int64(argv[1]);
        var (lo, hi) = argv.Count > 3 ? (int64(argv[2]), int64(argv[3])) : (1, 9999);
        var G = new Counter<string>(); var gx = new Dict<string, Lst<(long z, string a, long r)>>(() => []);
        foreach (var (a, z, r_, err, d) in D) {
            if (r_ is not long r || r == 0) continue;
            string k;
            if (r > 99999) k = "NO CODE " + DIGITS.sub("N", on(err) ? err! : "?").Cut(0, 140);
            else if (!(lo <= r && r <= hi)) continue;
            else k = " / ".Join(d.Cut(0, 3).Select(x => $"{"; ".Join(x.o.Cut(0, 4).Select(nm))} => {"; ".Join(x.g.Cut(0, 4).Select(nm))}")).Cut(0, 250);
            G[k]++; gx[k].Add((z, a, r));
        }
        print(G.Values.Sum(), "misses", G.Count, "forms");
        foreach (var (k, n) in G.MostCommon(TOP)) print(n, k, "|", " ".Join(sorted(gx[k]).Cut(0, 4).Select(q => $"{q.a}({q.z}):{q.r}")));
    }
}
