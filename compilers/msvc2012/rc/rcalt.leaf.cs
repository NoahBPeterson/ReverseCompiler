using System; using System.Linq; using System.Collections.Generic;

/// <summary>What the order of two operands says about the source.  OptLeftWeightTree 100abf60 and FactCanonSort 100ac2c0 sort the operands of an operation by falling weight; of the vector operations those whose word in the compiler's table of
/// intrinsics has bit 0x800000 (32 of the 174 with two operands of one type, each one probed: runs, 30 December).  An expression that is worked out for this place only is a tree and weighs more than every variable or place in memory, whatever the source
/// wrote first; so `movaps a,[load]; mulps a,t` with nobody else reading t shows that t was no tree when the operands were sorted.  A value read once stays a leaf when its variable is an array or its address went out before the inliner was through
/// (GoptSingleUseCopyProp 1010c770 leaves it alone; a plain variable, a member of a struct, a union do not: probes), or when something with an effect stands between.  The text gets an array of one.
/// Operations that are not sorted (min, max, sub, shuffle ..) keep the order of the source, there the bytes say it themselves</summary>
public static partial class rcalt {
    static readonly HashSet<string> SORTED = ["_mm_add_ps", "_mm_mul_ps", "_mm_and_ps", "_mm_or_ps", "_mm_xor_ps", "_mm_cmpeq_ps", "_mm_cmpneq_ps", "_mm_add_pd", "_mm_mul_pd", "_mm_and_pd", "_mm_or_pd", "_mm_xor_pd", "_mm_cmpeq_pd", "_mm_cmpneq_pd",
        "_mm_add_epi8", "_mm_add_epi16", "_mm_add_epi32", "_mm_add_epi64", "_mm_adds_epi8", "_mm_adds_epi16", "_mm_adds_epu8", "_mm_adds_epu16", "_mm_mulhi_epu16", "_mm_mulhi_epi16", "_mm_mullo_epi16", "_mm_mul_epu32", "_mm_and_si128", "_mm_or_si128",
        "_mm_xor_si128", "_mm_cmpeq_epi8", "_mm_cmpeq_epi16", "_mm_cmpeq_epi32"];
    static readonly Rx MMCALL = re.compile(@"\b(_mm_\w+)\("), SETANY = re.compile(@"^(?:auto )?(v\d+) = (.*);$"), PLACE16 = re.compile(@"^\*\(__m128[id]?(?: const)?\*\)"), LEAFLIKE = re.compile(@"^(?:v\d+(?:\.\w+|\[\d+\])+|DAT_\w+|g_\w+|-?\d\w*)$"), CASTED = re.compile(@"^\(__m128[id]?\)\(");
    static int closes(string e, int open) { int d = 0; for (int i = open; i < e.Length; i++) { if (e[i] is '(' or '[') d++; else if (e[i] is ')' or ']' && --d == 0) return i; } return -1; }
    static string leafbare(string e) { for (e = e.Trim(); ;) { if (e.StartsWith('(') && closes(e, 0) == e.Length - 1) e = e[1..^1].Trim(); else if (CASTED.match(e) is { } m && closes(e, m.g(0).Length - 1) == e.Length - 1) e = e[m.g(0).Length..^1].Trim(); else return e; } }
    static List<(int from, int to)> argsof(string e, int open, int close) { var L = new List<(int, int)>(); int d = 0, a = open + 1; for (int i = a; i <= close; i++) { if (i == close || e[i] == ',' && d == 0) { L.Add((a, i)); a = i + 1; } else if (e[i] is '(' or '[') d++; else if (e[i] is ')' or ']') d--; } return L; }
    static (int at, string e)? readonce(Src s, string v) {                       // set once, read once, in the statements straight behind
        int at = -1, reads = 0, user = -1; for (int i = 0; i < s.body.Count; i++) { if (!names(s.body[i], v)) continue; if (SETANY.match(s.body[i]) is { } m && m.g(1) == v) { if (at >= 0 || names(m.g(2), v)) return null; at = i; } else { reads += re.compile($@"\b{v}\b").findall(s.body[i]).Count(); user = i; } }
        if (at < 0 || reads != 1 || user < at) return null; for (int i = at + 1; i < user; i++) if (!straight(s.body[i]) || !(SETANY.match(s.body[i]) is { } q && computes(q.g(2)))) return null; return (at, SETANY.match(s.body[at])!.g(2));
    }
    /// <summary>the weight's first part: 0 for a leaf; an operation has one more than two equal operands, an intrinsic five on top.  Nothing: not known</summary>
    static int? treerank(Src s, string e, int deep = 0) {
        e = leafbare(e); if (deep > 40) return null; if (MMCALL.match(e) is { } m && closes(e, m.g(0).Length - 1) == e.Length - 1) {
            var L = new List<int>(); foreach (var (a, b) in argsof(e, m.g(0).Length - 1, e.Length - 1)) { if (treerank(s, e[a..b], deep + 1) is not { } r) return null; L.Add(r); } if (L.Count == 0) return null; if (SORTED.Contains(m.g(1))) L = L.OrderByDescending(x => x).ToList();
            int d = L[0]; foreach (int r in L.Skip(1)) d = d < r || d == r ? (d < r ? r : d) + 1 : d; return d + 5;
        }
        if (PLACE16.match(e) is not null) return e.Contains(" * ") || e.Contains("<<") ? null : 0; if (LEAFLIKE.match(e) is not null) return 0;
        if (re.compile(@"^v\d+$").match(e) is not null) return readonce(s, e) is { } o ? treerank(s, o.e, deep + 1) : s.body.Any(l => SETANY.match(l) is { } q && q.g(1) == e) ? 0 : null; if (re.compile(@"^a\d+$").match(e) is not null) return 0; return null;
    }
    static string vtype(string f) => f.EndsWith("_ps") ? "__m128" : f.EndsWith("_pd") ? "__m128d" : "__m128i";
    static readonly Rx INSIDE = re.compile(@"&&|\|\||\?");
    /// <summary>the operands that stand second although they would be the heavier ones as trees: (line, from, to, type)</summary>
    static IEnumerable<(int line, int a, int b, string type)> misplaced(Src s) {
        for (int i = 0; i < s.body.Count; i++) {
            string l = s.body[i]; if (!l.Contains("_mm_") || !(straight(l) || l.StartsWith("if (") || l.StartsWith("return ")) || INSIDE.search(l) is not null) continue;
            foreach (var m in MMCALL.finditer(l).Reverse()) {                    // the inner ones first
                if (!SORTED.Contains(m.g(1))) continue; int open = (int)m.end() - 1, close = closes(l, open); if (close < 0) continue; var P = argsof(l, open, close); if (P.Count != 2) continue;
                if (treerank(s, l[P[0].from..P[0].to]) is { } x && treerank(s, l[P[1].from..P[1].to]) is { } y && x < y) yield return (i, P[1].from, P[1].to, vtype(m.g(1)));
            }
        }
    }
    static Src? leafed(Src s, (int line, int a, int b, string type) q) {
        string l = s.body[q.line], e = leafbare(l[q.a..q.b]); var o = s.copy(); if (re.compile(@"^v\d+$").match(e) is not null) {          // the variable itself becomes the array
            if (readonce(s, e) is not { } w) return null; int d = o.decl.ToList().FindIndex(x => DECL1.match(x) is { } m && m.g(3) == e); if (d >= 0) o.decl[d] = $"{q.type} {e}[1];"; else o.decl.Add($"{q.type} {e}[1];"); var rx = re.compile($@"\b{e}\b"); o.body[w.at] = $"{e}[0] = {w.e};"; o.body[q.line] = rx.sub(_ => e + "[0]", l); return o;
        }
        if (!computes(e)) return null; long n = 1; foreach (string x in s.decl.Concat(s.body)) foreach (var m in re.compile(@"\bv(\d+)\b").finditer(x)) n = Math.Max(n, long.Parse(m.g(1)) + 1); string v = "v" + n;
        o.decl.Add($"{q.type} {v}[1];"); o.body[q.line] = l[..q.a] + (l[q.a] == ' ' ? " " : "") + v + "[0]" + l[q.b..]; o.body.Insert(q.line, $"{v}[0] = {e};"); return o;
    }
    /// <summary>every such operand as a leaf</summary>
    public static Src leaves(Src s) { for (int k = 0; k < 200; k++) { Src? o = null; foreach (var q in misplaced(s)) if ((o = leafed(s, q)) is not null) break; if (o is null) break; s = o; } return s; }
    /// <summary>steps of the search: all of them, and one at a time</summary>
    static IEnumerable<(string, string, Alt)> leafsteps(Src s) {
        var L = misplaced(s).Select(q => leafbare(s.body[q.line][q.a..q.b])).Distinct().ToList(); if (L.Count == 0) yield break; yield return ("leaf", "every operand that stands second as a value of its own", u => { var o = leaves(u); return ReferenceEquals(o, u) ? null : o; });
        if (L.Count > 1) foreach (string e in L.Take(40)) yield return ("leaf", $"{(e.Length > 60 ? e[..60] : e)} as a value of its own", u => { foreach (var q in misplaced(u)) if (leafbare(u.body[q.line][q.a..q.b]) == e) return leafed(u, q); return null; });
    }
}
