namespace scripts;

/// <summary>symwords ADDR [CLASS]: known function: the raw words of the symbols (class 4 = locals) of the true first list and of the printed text's, side by side
/// symwords FILE.cpp [CLASS]: the same for every function of a probe</summary>
public static class symwords {
    public static void main(Lst<string> argv) {
        string a = argv[0]; long c = argv.Count > 1 ? int64(argv[1]) : 4;
        void show(string n, rcil.Fun F) {
            foreach (var s in F.syms.Values.Where(s => s.kind == c && s.hex is not null).OrderBy(s => s.id).Take(9))
                print($"{n} id {s.id,4} " + string.Join(" ", enumerate(rcprint.words(s.hex!)).Where(q => q.Item1 * 4 is >= 8 and < 0x60 && (q.Item2 != 0 || q.Item1 * 4 == 0x28)).Select(q => $"{q.Item1 * 4:x}:{q.Item2:x}")));
        }
        if (a.EndsWith(".cpp")) {
            foreach (var (n, F) in rcil0.capture(read(a), (Lst<string>)["/O2"]).funcs!.Items) show(n, F);
            return;
        }
        rcprint.roundtrip(a);
        show("true", rcprint.truth_cap(a)!.F!);
        show("ours", rcprint.stored<rcil.Fun>($"{rcprint.RT}/{a}.il0")!);
    }
}
