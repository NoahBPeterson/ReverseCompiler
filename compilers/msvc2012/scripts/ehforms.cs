namespace scripts;

/// <summary>ehforms OUT WHY [N]: exception functions of a first-text run that got no objects for the reason WHY, by the code of their clean-up pieces:
/// offsets, addresses and constants left out; frame places of the parent (off rdx) as [F]</summary>
public static class ehforms {
    static readonly Rx NUM = re.compile(@"0x[0-9a-f]+|\b\d+\b"), FRAME = re.compile(@"\[rdx \+ [^\]]*\]"), RIP = re.compile(@"\[rip [^\]]*\]");
    /// <summary>ehforms all [N] [KIND]: the same over every exception function of the program (functions counted once per form)</summary>
    static void all(long top, string kind) {
        Dict<string, Lst<string>> C = new(() => []);
        long n = 0;
        foreach (var f0 in game.functions()) {
            long va = f0.va;
            if (rceh.info(va) is not { } i) continue;
            n += 1;
            var forms = new Set<string>();
            foreach (var s in i.states)
                if (s.act != 0) {
                    var f = rceh.funclet(s.act);
                    if (kind != "" && str(f.Item1) != kind) { forms.Add($"{f.Item1}"); continue; }
                    forms.Add($"{f.Item1} " + "; ".Join(f.Item4.Select(x => NUM.sub("#", RIP.sub("[G]", FRAME.sub("[F]", str(x).Words(1)[-1]))))).Cut(null, 210));
                }
            foreach (var x in forms) C[x].Add($"{hex(va)}");
        }
        print($"{n} functions with exception states");
        foreach (var k in sorted(C, k => -C[k].Count).Cut(null, top)) print(F("%5d %s | %s", C[k].Count, k, " ".Join(C[k].Cut(null, 3))));
    }
    /// <summary>ehforms by OUT [N]: per form of a clean-up piece the functions of a first-text run that have it: all, exact, raised but not exact, and the most frequent reasons of the others</summary>
    static void by(string name, long top) {
        var R = Json.load(rcpath.in_project($"runs/low/{name}.json")).As<Lst<Val>>()!;
        Dict<string, long[]> C = new(() => new long[3]); Dict<string, Dict<string, long>> W = new(() => new(() => 0)); Dict<string, Lst<string>> E = new(() => []);
        foreach (var r in R) {
            string a = (string)r[0]; long va = int64(a, 16);
            if (rceh.info(va) is not { } i) continue;
            bool ok = (long)r[2] == 0; string why = "";
            if (!ok) {
                string t;
                try { t = rcread.start(a); } catch (Exception) { continue; }
                rcobj.raised(t, va); why = rcobj.WHY.Has(va) ? rcobj.WHY.Get(va) ?? "" : "";
            }
            var forms = new Set<string>();
            foreach (var s in i.states)
                if (s.act != 0) {
                    var f = rceh.funclet(s.act);
                    forms.Add(str(f.Item1) != "body" ? str(f.Item1) : $"{f.Item1} " + "; ".Join(f.Item4.Select(x => NUM.sub("#", RIP.sub("[G]", FRAME.sub("[F]", str(x).Words(1)[-1])))).Where(x => !x.StartsWith("push rbp") && !x.StartsWith("pop rbp") && !x.StartsWith("ret") && !x.StartsWith("sub rsp") && !x.StartsWith("add rsp") && x != "mov rbp, rdx")).Cut(null, 170));
                }
            if (i.tries.Count > 0) forms.Add("try");
            foreach (var x in forms) { C[x][0]++; if (ok) C[x][1]++; else if (why == "") C[x][2]++; else W[x][why.Cut(null, 34)]++; if (!ok) E[x].Add($"{a}:{r[1]}:{r[2]}"); }
        }
        foreach (var k in sorted(C, k => C[k][1] - C[k][0]).Cut(null, top))
            print(F("%4d exact %4d raised %4d | %s | %s | %s", C[k][0], C[k][1], C[k][2], k, ", ".Join(sorted(W[k], w => -W[k][w]).Cut(null, 4).Select(w => $"{w} {W[k][w]}")), " ".Join(E[k].Cut(null, 3))));
    }
    public static void main(Lst<string> argv) {
        if (argv.Count > 1 && argv[0] == "by") { by(argv[1], argv.Count > 2 ? int64(argv[2]) : 25); return; }
        if (argv.Count > 0 && argv[0] == "all") { all(argv.Count > 1 ? int64(argv[1]) : 40, argv.Count > 2 ? argv[2] : ""); return; }
        var R = Json.load(rcpath.in_project($"runs/low/{argv[0]}.json")).As<Lst<Val>>()!; long top = argv.Count > 2 ? int64(argv[2]) : 20;
        Dict<string, Lst<string>> C = new(() => []);
        foreach (var r in R) {
            string a = (string)r[0]; long va = int64(a, 16);
            if (rceh.info(va) is not { } i) continue;
            string t;
            try { t = rcread.start(a); } catch (Exception) { continue; }
            rcobj.raised(t, va);
            if (!rcobj.WHY.Has(va) || !(rcobj.WHY.Get(va) ?? "").Contains(argv[1])) continue;
            var forms = new Set<string>();
            foreach (var s in i.states)
                if (s.act != 0) {
                    var f = rceh.funclet(s.act);
                    forms.Add($"{f.Item1} " + "; ".Join(f.Item4.Select(x => NUM.sub("#", RIP.sub("[G]", FRAME.sub("[F]", str(x).Words(1)[-1]))))).Cut(null, 210));
                }
            foreach (var x in forms) C[x].Add($"{a}:{r[1]}:{r[2]}");
        }
        foreach (var k in sorted(C, k => -C[k].Count).Cut(null, top)) print(F("%3d %s | %s", C[k].Count, k, " ".Join(C[k].Cut(null, 4))));
    }
}
