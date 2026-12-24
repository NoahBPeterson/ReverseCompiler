namespace scripts;

/// <summary>signt ADDR..: rows of the first text with the sign of single variables changed (alternative `sign` of rcalt)</summary>
public static class signt {
    public static void main(Lst<string> argv) {
        foreach (var a in argv) {
            long va = int64(a, 16), size = rctruth.size_of(a)!.Value;
            var s = new Src(rcread.start(a));
            var fl = game.flags(a);
            var C = new Lst<(string n, Src? c)> { ("start", s) };
            foreach (var (k, n, f) in rcalt.alternatives(s)) if (k == "sign") C.Add((n, f(s)));
            C = new(C.Where(q => q.c is not null));
            var R = rcbatch.run(new(C.Select(q => ((Val)q.n, q.c!.text(), va, size))), fl);
            print(a, C.Select(q => (q.n, R[q.n].ok == true ? R[q.n].rows : (long?)null, R[q.n].err)).ToLst());
        }
    }
}
