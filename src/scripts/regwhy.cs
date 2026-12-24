namespace scripts;

/// <summary>regwhy OUT [n=N] [out=NAME] : the functions of a stored run that miss only in registers, by the reason of the first register
/// decision of the compiler that goes another way (rcreg.reason)</summary>
public static class regwhy {
    public static void main(Lst<string> argv) {
        string W = rcpath.in_project("runs/low/");
        var opt = dict(argv.Cut(1).Where(a => a.Contains('=')).Select(a => a.SplitBy("=", 1)).Select(a => (a[0], a[1])));
        var REG = re.compile($@"\b(?:{"|".Join(sorted(rcreg.CANON, x => x.Length, reverse: true))})\b");
        string mask(string t) => REG.sub("R", t.Cut(0, 1).IsDigit() ? t.SplitBy(" ", 1)[-1] : t);
        var L = new Lst<(string a, long size, long n)>();
        foreach (var (a, size, n, err, D) in clus.load(argv[0]))
            if (on(n) && D.Count > 0 && all(D, x => sorted(x.g.Select(mask)) == sorted(x.o.Select(mask))) && D.Count < 14) L.Add((a, size, n!.Value));
        L = L.Cut(0, int64(opt.Get("n", "100000")));
        var by = new Dict<string, (Lst<string> fl, Lst<(Val, string, long, long)> I)>();
        foreach (var (a, size, n) in L)
            try {
                string t = rclow.text(a, new Obj());
                var fl = game.flags(a);
                by.SetDefault("\n".Join(fl), (fl, [])).I.Add((a, t, int64(a, 16), size));
            }
            catch (Exception) { }
        var C = new Counter<string>(); var X = new Dict<string, Lst<(string a, long size, string w)>>(); var o = new Lst<Tup>();
        foreach (var (fl, I) in by.Values)
            foreach (var k in range(0, I.Count, 40)) {
                Dict<Val, rcreg.Rep> R;
                try { R = rcreg.study(I.Cut(k, k + 40), new(fl)); }
                catch (Exception e) { print("study failed", errname(e), e.Message.Cut(0, 100)); continue; }
                foreach (var (a, _, _, size) in I.Cut(k, k + 40)) {
                    var r = R.Get(a) ?? new rcreg.Rep { why = "nothing" };
                    string c, w;
                    try { (c, w) = r.reg ? rcreg.reason(r) : ("- " + (r.why ?? "None").Cut(0, 40), ""); }
                    catch (Exception e) { (c, w) = ("- reason: " + errname(e), ""); }
                    C[c]++;
                    X.SetDefault(c, []).Add(((string)a, size, w));
                    o.Add(new(a, size, c, w));
                }
            }
        Json.dump(o, W + opt.Get("out", "regwhy") + ".json");
        print(L.Count, "functions that miss only in registers");
        foreach (var (c, n) in C.MostCommon()) print(F("%4d %-40s %s", n, c, " ".Join(sorted(X[c], x => x.size).Cut(0, 4).Select(x => $"{x.a}:{x.size} {x.w};")).Cut(0, 200)));
    }
}
