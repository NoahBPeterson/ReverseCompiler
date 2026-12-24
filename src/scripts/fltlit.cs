namespace scripts;

/// <summary>fltlit: every scalar float operand of the game that lies in read-only data, by value.  The linker keeps one copy of each `__real@..` (a
/// COMDAT per value), so a second address with the same value is a variable (`static const float`, `extern const float`), not a literal.</summary>
public static class fltlit {
    static readonly Rx P4 = re.compile(@"\xf3[\x40-\x4f]?\x0f[\x10\x51\x58\x59\x5c-\x5f\x5a][\x05\x0d\x15\x1d\x25\x2d\x35\x3d]", re.S),
        P8 = re.compile(@"\xf2[\x40-\x4f]?\x0f[\x10\x51\x58\x59\x5c-\x5f\x5a][\x05\x0d\x15\x1d\x25\x2d\x35\x3d]", re.S),
        C4 = re.compile(@"\x0f[\x2e\x2f][\x05\x0d\x15\x1d\x25\x2d\x35\x3d]", re.S);

    public static void main(Lst<string> argv) {
        var im = rcpe.image();
        Dict<string, (long r, long v, long raw, long s)> S = new(im.secs.Select(q => (q.Item1, (q.Item2, q.Item3, q.Item4, q.Item5))));
        var (r, v, _, s) = S[".text"];
        var T = im.read(im.@base + r, min(v, s)); string t1 = T.Latin1();
        long lo = im.@base + S[".rdata"].r, hi = lo + S[".rdata"].v;
        Dict<long, Counter<long>> A = new([(4, new()), (8, new())]);
        foreach (var (P, w) in new[] { (P4, 4L), (P8, 8L), (C4, 0L) })
            foreach (var m in P.finditer(t1)) {
                long e = m.end(), b = m.start();
                if (e + 4 > T.Count) continue;
                long t = im.@base + r + e + 4 + T.I32(e);
                if (lo <= t && t < hi && mod(t, 4) == 0) {
                    long n = w != 0 ? w : b != 0 && T[b - 1] == 0x66 || b > 1 && T[b - 2] == 0x66 && 0x40 <= T[b - 1] && T[b - 1] < 0x50 ? 8 : 4;
                    A[n][t] += 1;
                }
            }
        var @out = new Obj();
        foreach (var w in new long[] { 4, 8 }) {
            Dict<Bytes, Lst<(long n, long t)>> V = new(() => []);
            foreach (var (t, n) in A[w].Items) V[im.read(t, w)].Add((n, t));
            var many = V.Values.Where(x => x.Count > 1).ToLst();
            long top = sum(V.Values, x => max(x).n), al = sum(V.Values, x => sum(x, q => q.n));
            print("size", w, "addresses", A[w].Count, "values", V.Count, "values with several addresses", many.Count, "references", al, "to the commonest address of a value", top);
            foreach (var x0 in sorted(many, x => -sum(x, q => q.n)).Cut(null, 14)) {
                var x = sorted(x0, reverse: true); var q = im.read(x[0].t, w);
                print(F("  %-14.8g", w == 4 ? q.F32(0) : q.F64(0)), x.Count, x.Cut(null, 5).Select(y => (y.n, hex(y.t))).ToLst());
            }
            @out[str(w)] = Val.Of(new Obj(A[w].Items.Select(q => (hex(q.k), (Val)q.v))));
        }
        Json.dump(@out, rcpath.in_project("runs/low/fltlit.json"));
    }
}
