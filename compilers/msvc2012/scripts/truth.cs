namespace scripts;

/// <summary>truth ADDR..: the function itself (last part) of a true source that compiles to the game's bytes</summary>
public static class truth {
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            string t;
            try { t = (rcprint.truth_cap(a) ?? throw new TypeError("'NoneType' object is not subscriptable")).text; }
            catch (Exception e) { print("=====", a, "none", e.Message.Cut(null, 80)); continue; }
            long k = t.Find("// src"); k = k >= 0 ? k : 0;
            var L = t.SplitBy("\n"); long n = next(enumerate(L).Where(q => q.x.Contains("FUN_" + a.Cut(2)) && !q.x.Contains("extern") && !q.x.Contains(';')).Select(q => q.i), 0);
            long j = k != 0 ? t.Cut(null, k).CountOf("\n") : n;
            print("=====", a, L.Count); print("\n".Join(L.Cut(max(0, j - 14), j + 75).Select(x => x.Cut(null, 170))));
        }
    }
}
