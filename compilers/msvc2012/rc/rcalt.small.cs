/// <summary>A member of struct type with one, 4 or 8 bytes copied from place to place.  Source: `a->pos = b->pos` with `struct { float x, y; }` or a handle class.  The front end writes it as a copy of a block (0x525) and it stays one until LoMBAssign 10045f80 finds it
/// small enough (LoTrulySmallMB) and turns it into the two `mov` a number would have had.  Up to there no pass that works on values sees it: the loaded value is not kept for a later read, not taken from an earlier store, and does not move away from its
/// store.  The lifter writes a number; here it becomes the struct</summary>
public static partial class rcalt {
    static readonly Rx MOVE = re.compile(@"^\*\(([su])([48])\*\)(.+?) = \*\(\1\2\*\)(.+);$"), FETCH = re.compile(@"^(v\d+) = (?:\(P\))?\*\(([su])([48])\*\)(.+);$");
    /// <summary>is e one operand: brackets closed, no operator outside of them</summary>
    static bool operand(string e) { int d = 0; for (int i = 0; i < e.Length; i++) { char c = e[i]; if (c is '(' or '[') d++; else if (c is ')' or ']') { if (--d < 0) return false; } else if (d == 0 && c == ' ') return false; } return d == 0 && !e.Contains("->v("); }
    static Src block(Src s, string n) { string T = n == "8" ? "struct B8 { s8 q[1]; };" : "struct B4 { s4 q[1]; };"; if (!s.head.Any(x => x.StartsWith(T[..10]))) { var H = s.head.Copy(); long at = next(range(H.Count).Where(j => H[j].StartsWith("typedef ") && !H.Skip((int)j + 1).Any(x => x.StartsWith("typedef "))), -1); H.Insert((int)at + 1, T); s.head = H; } return s; }
    static int near(Src s, int i, string ln) { var B = s.body; for (int d = 0; d < B.Count; d++) { if (i + d < B.Count && B[i + d] == ln) return i + d; if (i - d >= 0 && i - d < B.Count && B[i - d] == ln) return i - d; } return -1; }
    public static Lst<(string kind, string name, Alt f)> small(Src s) {
        var M = new Lst<(string, string, Alt)>(); var L = new List<(int i, int j, string ln, string to, string n)>(); var B = s.body;
        foreach (int i in range(B.Count)) {
            if (MOVE.match(B[i]) is { } m && operand(m.g(3)) && operand(m.g(4)) && m.g(3) != m.g(4)) L.Add((i, i, B[i], $"*(B{m.g(2)}*){m.g(3)} = *(B{m.g(2)}*){m.g(4)};", m.g(2)));
            else if (FETCH.match(B[i]) is { } f && operand(f.g(4))) {
                string v = f.g(1); var rx = word(v); if (B.Sum(l => rx.findall(l).Count) != 2) continue; var st = re.compile($@"^\*\([su]{f.g(3)}\*\)(.+?) = (?:\([su]\d\))?\(?{v}\)?;$");
                for (int j = i + 1; j < Math.Min(B.Count, i + 8); j++) if (st.match(B[j]) is { } q && operand(q.g(1))) { L.Add((i, j, B[i], $"*(B{f.g(3)}*){q.g(1)} = *(B{f.g(3)}*){f.g(4)};", f.g(3))); break; } else if (B[j].StartsWith('}') || B[j].EndsWith('{')) break;
            }
        }
        Alt one(IEnumerable<(int i, int j, string ln, string to, string n)> P) => s0 => {
            var o = s0.copy(); bool hit = false; foreach (var (i0, j0, ln, to, n) in P.Reverse()) { int i = near(o, i0, ln), j = i + j0 - i0; if (i < 0 || j >= o.body.Count || i != j && !re.compile($@"= [^;]*\b{FETCH.match(ln)!.g(1)}\b\)?;$").Has(o.body[j])) continue; if (i != j) { o.body[j] = to; o.body.RemoveAt(i); } else o.body[i] = to; o = block(o, n); hit = true; }
            return hit ? o : null;
        };
        foreach (var p in L) M.Add(("small", $"struct copy {p.to.Cut(0, 60)} {p.i}", one([p])));
        foreach (string n in new[] { "8", "4" }) { var P = L.Where(p => p.n == n).ToList(); if (P.Count > 1) M.Add(("small", $"struct copies of {n} bytes", one(P))); } return M;
    }
}
