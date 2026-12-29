namespace scripts;

/// <summary>vbforms [N]: constructors of classes with virtual bases in the image (a clean-up piece that destroys at `this + N` when a bit of the "most derived" flag is set): per function the kinds
/// of its states and where the bases stand; N: that many lines</summary>
public static class vbforms {
    public static void main(Lst<string> argv) {
        long show = argv.Count > 0 ? int64(argv[0]) : 0; var K = new Counter<string>(); long n = 0;
        foreach (long va in once(rceh.pieces().Values.Select(p => p.Item1))) {
            if (rceh.info(va) is not { } x) continue;
            Lst<rcobj.State> S;
            try { S = x.states.Select(s => new rcobj.State(s.to, s.act, rceh.depth(va))).ToLst(); } catch (Exception e) when (e is not SystemExit) { continue; }
            if (!any(S, s => s.kind == "vbase")) continue;
            n += 1; string k = " ".Join(S.Select((s, i) => s.kind == "vbase" ? F("V%d", s.n) : s.kind == "none" ? "-" : s.kind)); K[k] += 1;
            if (n <= show) print(hex(va), rctruth.size_of(hex(va)), F("cell %s flag %s", S.First(s => s.kind == "vbase").cell, S.First(s => s.kind == "vbase").place), " ".Join(S.Select(s => F("%s+%d>%d", s.kind, s.add, s.to))));
        }
        print(n, "constructors with a virtual base"); foreach (var (k, c) in K.MostCommon(25)) print(c, k);
    }
}
