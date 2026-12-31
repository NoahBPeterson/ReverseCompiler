using System; using System.Linq; using System.Collections.Generic;

/// <summary>A loop's own steps, `p = p + 16`, stand at the end of its body: `for (..; ..; p += 16)`.  Schedule 100bf7e0 moves such an addition up to any place where it is ready, because nothing in the iteration waits for it, and the lifter writes it where the
/// bytes have it.  A step whose variable is not read again before the end of the body goes back there (choice: `*p++` in the middle gives the same bytes when the scheduler moves nothing).  Not verified in the code beyond the routines named</summary>
public static partial class rcalt {
    static readonly Rx STEPS = re.compile(@"^(v\d+) = (.*);$"), ANYNAME = re.compile(@"\b(?:[av]\d+|DAT_\w+)\b"), JUMPBACK = re.compile(@"^(?:if \(.*\) )?goto (L\d+);$");
    static string? stepof(string l) { if (STEPS.match(l) is not { } m) return null; string e = m.g(2), v = m.g(1); if (e.Contains("*(") || e.Contains("_mm_") || e.Contains("->") || e.Contains('?')) return null; bool own = false; foreach (var q in ANYNAME.finditer(e)) { if (q.g(0) != v) return null; own = true; } return own ? v : null; }
    public static Src atend(Src s) {
        Src? o = null; var labels = new HashSet<string>(); var heads = new Stack<string>();
        for (int j = 0; j < s.body.Count; j++) {
            string l = s.body[j]; if (l.EndsWith(": ;")) { labels.Add(l[..^3]); continue; } string head = ""; if (l.StartsWith('}') && heads.Count > 0) head = heads.Pop(); if (l.EndsWith('{')) heads.Push(l); bool back = l.StartsWith("} while (") || l == "}" && (head.StartsWith("while (") || head.StartsWith("for (")) || JUMPBACK.match(l) is { } g && labels.Contains(g.g(1)); if (!back) continue;
            var B = (o ?? s).body; int a = j; while (a > 0 && straight(B[a - 1])) a--; var S = new List<string>(); for (int i = a; i < j; i++) S.Add(B[i]);
            var late = new List<string>(); for (int i = S.Count - 1; i >= 0; i--) if (stepof(S[i]) is { } v && !S.Skip(i + 1).Any(x => names(x, v)) && !late.Any(x => names(x, v))) { late.Insert(0, S[i]); S.RemoveAt(i); }
            if (late.Count == 0) continue; S.AddRange(late); bool same = true; for (int i = a; i < j; i++) if (B[i] != S[i - a]) same = false; if (same) continue; o ??= s.copy(); for (int i = a; i < j; i++) o.body[i] = S[i - a];
        }
        return o ?? s;
    }
}
