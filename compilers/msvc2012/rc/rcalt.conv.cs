public static partial class rcalt {
    static readonly Rx CONVIF = re.compile(@"^\s*if \((?:\(s8\))?([av]\d+) != 0i64\) \{$"), CONVSET = re.compile(@"^\s*(v\d+ =|return) (?:\((?:P|s8|u8)\))?\(?(?:\(s8\))?([av]\d+) \+ (-?\d+)i64\)?;$"),
        CONVNULL = re.compile(@"^\s*return (?:\((?:P|s8|u8)\))?0u?i64;$");
    /// <summary>the classes of a cast: Bb lies N bytes behind the beginning of Dd (rcil2c, `need` Dd)</summary>
    public const string CASTTYPES = "template<int N> struct Pd { char p[N]; }; struct Bb { char f; }; template<int N> struct Dd : Pd<N>, Bb {};";

    /// <summary>The conversion of a pointer to a class into a pointer to one of its bases, or back: the front end writes the test itself, `p ? p + offset : 0` (a null pointer stays null).  RdrQuestionOp
    /// 10112720 makes branches of it, the text of the lifter has `v = 0; if (p) { v = p + 24; } f(v);`.  As a cast in the place where v is read the operands in front of it are computed first, and
    /// `this + 24` of the same call is no value the stores behind the test share (GoptCanCopyValue 1010f280 treats a variable and a temporary differently).  Only for a variable set twice, to null and
    /// to the tested pointer + constant: read once, by the next statement, it is written there, else the variable stays and is set by the cast; and for the value of the function (option conv)</summary>
    public static string conversions(string text) {
        if (!text.Contains(" != 0i64) {\n")) return text;
        var B = text.SplitBy("\n").ToLst();
        long top = next(range(B.Count).Where(i => B[i] == "{"), -1);
        if (top < 0) return text;
        bool hit = false, O2 = env("RC_CONV") != "1";
        static string cast(string x, long k) => k > 0 ? $"(s8)static_cast<Bb*>((Dd<{k}>*)(s8){x})" : $"(s8)static_cast<Dd<{-k}>*>((Bb*)(s8){x})";
        for (long i = B.Count - 1; i > top; i--) {
            if (i + 3 >= B.Count || CONVIF.match(B[i]) is not { } c || CONVSET.match(B[i + 1]) is not { } s || s[2] != c[1]) continue;
            string x = c.g(1), v = s.g(1).Words()[0]; long k = int64(s.g(3)), end;
            if (k == 0) continue;
            if (v == "return") {
                if (B[i + 2].Strip() != "}" || !CONVNULL.Is(B[i + 3])) continue;
                B[i] = re.sub(@"\S.*$", _ => $"return {(B[i + 3].Contains("(P)") ? "(P)" : "")}{cast(x, k)};", B[i]);
                foreach (var _ in range(3)) B.RemoveAt((int)i + 1);
                hit = true;
                continue;
            }
            var sets = range(top + 1, B.Count).Where(j => j != i + 1 && re.match($@"^\s*{v} = (?:\((?:P|s8)\))?0i64;$", B[j]) is not null).ToLst();
            if (sets.Count != 1) continue;
            if (B[i + 2].Strip() == "}" && sets[0] < i) end = i + 3;                                   // the null value was stored in front of the test
            else if (B[i + 2].Strip() == "} else {" && sets[0] == i + 3 && i + 4 < B.Count && B[i + 4].Strip() == "}") end = i + 5;
            else continue;
            var all = range(top + 1, B.Count).Where(j => re.search($@"\b{v}\b", B[j]) is not null).ToLst();
            long d = next(all.Where(j => re.match($@"^\s*(?:s8|P|u8) {v};$", B[j]) is not null), -1);
            if (d < 0 || end >= B.Count || sets[0] < i && any(all, j => sets[0] < j && j < i)) continue;
            string p = B[d].Strip().StartsWith("P") ? "(P)" : "";
            if (all.Count != 4 || B[end].Strip() is var use && (use.StartsWith("}") || use.StartsWith("while (") || use.StartsWith("do {") || use.StartsWith("for (")) || re.findall($@"\b{v}\b", B[end]).Count != 1
                || re.search($@"(&&|\|\||\?).*\b{v}\b", B[end]) is not null) {                                                     // behind `&&` the conversion would be made later than the bytes have it
                if (O2 && !any(all, j => re.search($@"&{v}\b", B[j]) is not null)) {                                       // read more than once: a variable of the source, set by the cast
                    B[i] = re.sub(@"\S.*$", _ => $"{v} = {p}{cast(x, k)};", B[i]);
                    foreach (long j in sorted(range(i + 1, end).Append(sets[0]).Distinct()).AsEnumerable().Reverse()) B.RemoveAt((int)j);
                    hit = true; i = min(i, B.Count);
                }
                continue;
            }
            B[end] = re.sub($@"\b{v}\b", _ => p + cast(x, k), B[end]);
            foreach (long j in sorted(range(i, end).Append(sets[0]).Append(d).Distinct()).AsEnumerable().Reverse()) B.RemoveAt((int)j);
            hit = true; i = min(i, B.Count);
        }
        if (!hit) return text;
        if (!text.Contains("struct Bb {")) {
            long at = next(range(B.Count).Where(j => B[j].StartsWith("typedef ")), -1);
            B.Insert((int)at + 1, CASTTYPES);
        }
        return "\n".Join(B);
    }
}
