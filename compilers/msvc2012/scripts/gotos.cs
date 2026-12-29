namespace scripts;

/// <summary>gotos OUT LISTFILE: every `goto` of the first texts on its own: the code behind its label copied to it (rcways.dup, the inverse of FgDoCommonTailMerge 100b4e10 and FgTryTailMerge 100b6d60), compiled and compared; with what kind of end it is</summary>
public static class gotos {
    static readonly System.Text.RegularExpressions.Regex JUMP = new(@"goto (L\d+);");
    public static object? f(Val H) {
        string a = (string)H; long va = Convert.ToInt64(a[2..], 16), size = rctruth.size(a); var o = new Obj([("addr", a)]); var W = new Lst<Val>();
        try {
            var s = new rcread.Src(rcread.start(a)); var fl = game.flags(a); var T = new Lst<(Val, string, long, long)> { ((Val)0L, s.text(), va, size) }; var I = new List<(string lab, long k, string end, int n, bool flat, string from)>();
            foreach (var (b, k) in rcways.spots(s)) {
                string end = ""; int n = 0; bool flat = true; string from = ""; long c = -1; foreach (string x in s.body) if (JUMP.Match(x) is { Success: true } m && m.Groups[1].Value == b && ++c == k) { from = x.Trim().StartsWith("if") ? "if" : "end"; break; }
                var q = rcways.dup(b, k, 40, code => { var L = rcalt.lines(code).ToList(); n = L.Count; end = n == 0 ? "" : L[^1].StartsWith("return") ? "return" : L[^1] is "break;" or "continue;" ? "break" : "meet"; flat = !L.Any(x => x.Contains('{')); return true; })(s);
                if (q is null) { W.Add(Val.Of(new Lst<Val> { b, k, "no copy", 0L, true, from, -1L })); continue; } I.Add((b, k, end, n, flat, from)); T.Add(((Val)(long)I.Count, q.text(), va, size));
            }
            if (I.Count > 0) { var R = rcbatch.run(T, fl); o["rows"] = rcread.dist(R[0L]); for (int i = 0; i < I.Count; i++) W.Add(Val.Of(new Lst<Val> { I[i].lab, I[i].k, I[i].end, (long)I[i].n, I[i].flat, I[i].from, rcread.dist(R[(long)(i + 1)]) })); }
        } catch (Exception e) { o["err"] = errname(e) + ": " + e.Message.Cut(0, 120); }
        o["jumps"] = Val.Of(W); return o;
    }
    public static void main(Lst<string> argv) {
        var A = read(argv[1]).Words().Where(x => x.StartsWith("0x")).Select(x => (object?)x).ToList(); var R = new Lst<Val>(); foreach (var z in Pool.map("scripts.gotos.f", A, game.procs)) R.Add(z); Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json")); print(R.Count, "functions");
    }
}
