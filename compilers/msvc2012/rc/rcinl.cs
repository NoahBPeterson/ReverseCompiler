using static rcread;

/// <summary>rcinl: forms of the source that only an expanded call leaves (area inl, tables in agents/inl/notes.md)
///
/// refs(v, c, z, n)   `f(x.m)` with a reference or `this` parameter: the formal is read more than once, so `ExamineInlinee` 100bb180 (L220-228: the formal was read
///                    already, or it is the base of a memory operand) refuses the address `v + c` and `ActualsToFormals` 10060930 L78-198 makes it a variable of
///                    its own, `p = v + c`.  Its accesses end where the object handed over ends: windows of the size of the object (two, three floats ..), and
///                    several objects of one size that follow each other (the operands of an operator) at once</summary>
public static class rcinl {
    static readonly Rx OFF = re.compile(@"\*\((?:volatile )?([sfu]\d|__m128)\*\)\(\(s8\)([av]\d+) \+ (\d+)i64\)");
    static long width(string t) => t == "__m128" ? 16 : int64(t.Cut(1));

    /// <summary>n objects of z bytes from v + c on, every one through a variable of its own</summary>
    public static Alt refs(string v, long c, long z, long n) => s => {
        Src? o = s;
        for (long k = 0; k < n && o is not null; k++) o = based(v, c + k * z, z)(o);
        return o;
    };

    public static Lst<(string, string, Alt)> alternatives(Src s) {
        var M = new Lst<(string, string, Alt)>();
        var U = new Dict<string, Dict<long, long>>();                                 // variable -> offset -> largest width read or written there
        foreach (string ln in s.body)
            foreach (var m in OFF.finditer(ln)) {
                var q = U.SetDefault(m.g(2), () => new()); long c = int64(m.g(3));
                q[c] = max(q.Get(c, 0), width(m.g(1)));
            }
        foreach (var (v, q) in U.Items) {
            var K = sorted(q);
            foreach (long c in K) {
                if (c == 0) continue;
                foreach (long z in new long[] { 8, 12, 24, 32 }) {
                    // the window ends with an access and none crosses its end
                    bool fits(long lo) => K.Any(k => k == lo) && K.Count(k => lo <= k && k < lo + z) > 1 && K.All(k => k >= lo + z || k < lo || k + q[k] <= lo + z);
                    if (!fits(c)) continue;
                    M.Add(("base", $"object {v}+{c} {z}", refs(v, c, z, 1)));
                    if (fits(c + z)) M.Add(("base", $"objects {v}+{c} {z} 2", refs(v, c, z, 2)));
                    if (fits(c + z) && fits(c + 2 * z)) M.Add(("base", $"objects {v}+{c} {z} 3", refs(v, c, z, 3)));
                }
            }
        }
        return M;
    }
}
