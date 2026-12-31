using System; using System.Linq; using System.Collections.Generic; using System.Text.RegularExpressions;

/// <summary>The stack frame as a judge.  StackPack::StackPacking 10091a70 (StackPack::ColorStackElements 100e1b40) and MdmCalculateFrameInfo 1006c4c0 give every object and every value kept in memory one place; the bytes say which.  A wrong place shows in every instruction that uses it, and one object too many
/// moves everything below it, so neither the number of differing lines nor the allocator says how many decisions are wrong.  Counted here: the places of our frame in the order they lie, measured from the stack pointer at entry, against the places the program's code uses at the same instructions; every change of the
/// distance from one place to the next is one decision (an object more or less, another size, another order), and so is a place of ours that the program has in two places, or two of ours that it has in one.  From the bytes alone</summary>
public static partial class rcplace {
    static readonly Regex HELD = new(@"\[(rsp|rbp)(?: ([+-]) (0x[0-9a-f]+|\d+))?\]", RegexOptions.Compiled), REGS = new(@"\b(?:r(?:[abcd]x|[sd]i|bp|\d+[dwb]?)|e(?:[abcd]x|[sd]i|bp)|[abcd][xhl]|[sd]il?|bpl?|xmm\d+)\b", RegexOptions.Compiled), NUM = new(@"^(?:rsp|rbp|r11), (?:\[rsp(?: ([+-]) )?)?(0x[0-9a-f]+|\d+)?\]?$", RegexOptions.Compiled);
    static long num(string h) => h == "" ? 0 : h.StartsWith("0x") ? Convert.ToInt64(h[2..], 16) : long.Parse(h);
    /// <summary>how far the stack pointer and rbp lie below the stack pointer at entry behind the prologue (MdmGenProlog 10092c80); rbp null: no frame register</summary>
    static (long sp, long? bp) bases(Lst<rccmp.GI> L) {
        long sp = 0; long? bp = null; long ax = 0; foreach (var g in L.Take(40)) {
            if (g.mn == "push") sp += 8; else if (g.mn == "mov" && g.ops.StartsWith("eax, ") && !g.ops.Contains('[') && char.IsDigit(g.ops[5])) ax = num(g.ops[5..]);
            else if (g.ops.StartsWith("rbp, rsp") && g.mn == "mov") bp = sp; else if (g.mn == "lea" && g.ops.StartsWith("rbp, [rsp") && NUM.Match(g.ops) is { Success: true } m) bp = sp - (m.Groups[1].Value == "-" ? -1 : 1) * num(m.Groups[2].Value);
            else if (g.mn == "sub" && g.ops.StartsWith("rsp, ")) return (sp + (g.ops == "rsp, rax" ? ax : num(g.ops[5..])), bp); }
        return (sp, bp);
    }
    static List<long> used(rccmp.GI g, (long sp, long? bp) b) { var L = new List<long>(); foreach (Match m in HELD.Matches(g.ops)) { long d = num(m.Groups[3].Value) * (m.Groups[2].Value == "-" ? -1 : 1); if (m.Groups[1].Value == "rsp") L.Add(d - b.sp); else if (b.bp is { } p) L.Add(d - p); } return L; }
    /// <summary>decisions about the frame that differ from the program's; pairs: our place and the program's place at the same instruction, with how often; null: no comparison</summary>
    public static (int wrong, List<(long ours, long theirs, int n)> pairs)? misplaced(rccmp.Res r) {
        if (r.G is null || r.O is null) return null; var G = new Lst<rccmp.GI>(r.G); var O = new Lst<rccmp.GI>(r.O); var bg = bases(G); var bo = bases(O);
        string key(rccmp.GI g, (long, long? bp) b) => g.mn + " " + REGS.Replace(HELD.Replace(g.ops, m => m.Groups[1].Value == "rsp" || b.bp is not null ? "[F]" : m.Value), "R"); var N = new Dictionary<(long, long), int>();
        // the same instruction with the same place a few lines away: another order (Schedule 100bf7e0), not another place
        string whole(rccmp.GI g, (long sp, long? bp) b) => g.mn + " " + HELD.Replace(g.ops, m => { long d = num(m.Groups[3].Value) * (m.Groups[2].Value == "-" ? -1 : 1); return m.Groups[1].Value == "rsp" ? $"[{d - b.sp}]" : b.bp is { } p ? $"[{d - p}]" : m.Value; }); var WG = G.Select(g => whole(g, bg)).ToList();
        bool moved(long i, string w) { for (long k = Math.Max(0, i - 16); k < Math.Min(WG.Count, i + 17); k++) if (WG[(int)k] == w) return true; return false; }
        foreach (var (tag, i1, i2, j1, _) in new SequenceMatcher<string>(new Lst<string>(G.Select(g => key(g, bg))), new Lst<string>(O.Select(o => key(o, bo))), autojunk: false).get_opcodes()) if (tag == "equal") for (long k = 0; k < i2 - i1; k++) {
            var a = used(O[j1 + k], bo); var c = used(G[i1 + k], bg); if (a.Count == 0 || a.Count != c.Count) continue; if (moved(i1 + k, whole(O[j1 + k], bo))) c = a; for (int q = 0; q < a.Count; q++) N[(a[q], c[q])] = N.GetValueOrDefault((a[q], c[q])) + 1; }
        if (N.Count == 0) return (bg.sp == bo.sp ? 0 : 1, []);
        // the program's place of each of ours is the one most instructions name; a second one with at least two instructions, or as often as the first, means that the program has two objects there
        var P = N.GroupBy(q => q.Key.Item1).Select(g => (ours: g.Key, L: g.OrderByDescending(q => q.Value).ToList())).OrderByDescending(p => p.ours).ToList(); int wrong = 0; long was = 0; var A = new List<(long, long, int)>(); var taken = new HashSet<long>();
        foreach (var (o, L) in P) { long to = L.Any(q => q.Key.Item2 - o == was && q.Value * 2 >= L[0].Value) ? o + was : L[0].Key.Item2; if (to - o != was) { wrong++; was = to - o; } if (!taken.Add(to)) wrong++; wrong += L.Count(q => q.Key.Item2 != to && q.Value >= 2); foreach (var q in L) A.Add((o, q.Key.Item2, q.Value)); }
        if (bo.sp - bg.sp != was && bo.sp != bg.sp) wrong += 1; return (wrong, A);
    }
}
