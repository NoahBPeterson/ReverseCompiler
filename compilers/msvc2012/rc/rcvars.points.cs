/// <summary>Three or four neighbouring 4-byte fields read close together: a point, a colour, a plane.  The source hands the member as a whole to a small function (`a - b->pos`, a copy constructor), and the function that is put in for the call has its address in a parameter (BuildArgMap 100b9e10).  An address with one reader is folded
/// into it (GoptSingleUseCopyProp 1010c770); with several it stays a value of its own up to the register allocator, where NColFoldTooCheap folds it: the finished code shows nothing of it, but every life behind it has another number and there was one register less.
/// Which of the two the source has the bytes do not say.  On 364 known functions of 900 to 2,000 bytes (a test set; scripts/listgap.cs) three such fields go through a pointer 85 times and directly 25 times, four 18 and 6 times, two 9 and 93 times: so three floats are written with the pointer in the first text, four fields (and three integers) only when they are copied straight into another place, two are not</summary>
public static partial class rcvars {
    static readonly Rx FIELD4 = re.compile(@"\*\((f4|s4|u4)\*\)\(\(s8\)([av]\d+) \+ (\d+)i64\)");
    static readonly Rx STORED4 = re.compile(@"^(?:\*\(|v\d+\.).* = \*\(\w+\*\)\(\(s8\)[av]\d+ \+ \d+i64\);$");
    public static Src points(Src s, long window = 6) {
        var B = s.body; var A = new List<(long i, string v, long c, string T)>(); foreach (var (i, ln) in enumerate(B)) foreach (var m in FIELD4.finditer(ln)) if (m.start() > 0 || !ln.Cut(m.end()).StartsWith(" = ")) A.Add((i, m.g(2), int64(m.g(3)), m.g(1)));
        var used = new HashSet<(long, string, long)>(); var P = new List<(string v, long i, long c, long n)>();
        foreach (var a in A) {
            if (used.Contains((a.i, a.v, a.c))) continue; var (_, e) = rcread.span(s, rcread.block(s, new Set<long>([a.i]))); long end = a.i; while (end < Math.Min(e, a.i + window) - 1 && !sets(B[end], a.v)) end++;
            var near = A.Where(x => x.v == a.v && x.i >= a.i && x.i <= end && (x.T == "f4") == (a.T == "f4") && !used.Contains((x.i, x.v, x.c))).ToList(); var C = near.Select(x => x.c).ToHashSet(); long n = a.c, k = a.c; while (C.Contains(n - 4)) n -= 4; while (C.Contains(k + 4)) k += 4; long len = (k - n) / 4 + 1;
            if (len is not (3 or 4) || n <= 0) continue; if ((a.T != "f4" || len == 4) && near.Count(x => x.c >= n && x.c <= k && STORED4.Is(B[x.i])) < 3) continue; P.Add((a.v, a.i, n, len * 4)); foreach (var x in near) if (x.c >= n && x.c <= k) used.Add((x.i, x.v, x.c));
        }
        foreach (var (v, i, c, n) in Enumerable.Reverse(P)) if (part(v, i, c, n, false, false, B[i])(s) is { } o) s = o;
        return s;
    }
}
