using System; using System.Linq; using System.Collections.Generic;

/// <summary>The way back of FgReturnValueMerge 1019d8f0 (ch13 13.2): when a function is made for size, two ways that end with the same calculation of the return value share it: the first value goes into a new variable v in front of the first
/// return, the second way sets v and jumps to the shared piece.  The lifter prints that as an if / else whose arms end by setting v, and one `return R(v)` behind it.  Here the return goes back into each arm with the arm's value in
/// place of v.  Only for functions made for size (the routine leaves at once otherwise, +0xdd08 = 1).  Probe runs/low/claude/leafold/rv1.cpp rm2</summary>
public static partial class rcalt {
    static readonly Rx MEMREAD = re.compile(@"\*\(|\bDAT_|->|\[");
    public static Src returns2(Src s) {
        var B = s.body; Src? o = null;
        for (int r = 1; r < B.Count; r++) {
            if (!B[r].StartsWith("return ") || B[r - 1] != "}") continue;
            // the if / else chain that ends at r - 1: arms as [first, last] line numbers of their statements
            int depth = 0, at = r - 1, start = -1; var arms = new List<(int a, int b)>(); int end = r - 1;
            for (int i = r - 1; i >= 0; i--) {
                string l = B[i]; if (l == "}") { if (depth == 0) end = i; depth++; continue; }
                if (l.EndsWith("{")) { depth--; if (depth == 0) { arms.Add((i + 1, end - 1)); if (l.StartsWith("} else")) { end = i; depth = 1; continue; } if (l.StartsWith("if (")) { start = i; break; } break; } }
            }
            if (start < 0 || arms.Count < 2) continue;
            // every arm's last statement sets the same variable, and that variable is read by the return only
            string? v = null; var vals = new List<(int line, string e)>(); bool ok = true;
            foreach (var (a, b) in arms) { if (b < a || rcread.DEF.match(B[b]) is not { } m) { ok = false; break; } if (v is null) v = m.g(1); else if (v != m.g(1)) { ok = false; break; } vals.Add((b, m.g(2))); }
            if (!ok || v is null || v[0] != 'v') continue; var w = word(v);
            if (!w.Has(B[r])) continue;
            // the arm's value is computed in front of the shared piece (13.2 step 5): moved into the return it must not change the order of effects, so no call in it, and no read of memory when the return calls (review 8, probe rv8.cpp)
            bool calls = !rcread.pure(B[r]); if (vals.Any(q => !rcread.pure(q.e) || calls && MEMREAD.Has(q.e))) continue; int uses = 0; for (int i = 0; i < B.Count; i++) if (w.Has(B[i])) uses++; if (uses != arms.Count + 1) continue;
            o ??= s.copy(); string ret = B[r];
            foreach (var (line, e) in vals) { string x = rcread.pure(e) && !e.Contains(' ') ? e : "(" + e + ")"; o.body[line] = w.sub(x, ret); }
            o.body[r] = ""; o.decl = new(o.decl.Where(d => !re.compile($@"\b{v};$").Has(d.Strip())));
        }
        if (o is null) return s; o.body = new(o.body.Where(l => l != "")); unelse(o.body); ungoto(o.body); return o;
    }
    /// <summary>`if (A) { .. return X; } else { REST }` is `if (A) { .. return X; } REST`: the ways the compiler saw in the source (rm2 of rv1.cpp: the returns stand one behind the other)</summary>
    static void unelse(Lst<string> B) {
        for (int i = 1; i < B.Count; i++) {
            if (B[i] != "} else {" || !B[i - 1].StartsWith("return ")) continue; int d = 1, j = i + 1; for (; j < B.Count; j++) { if (B[j].EndsWith("{")) d++; if (B[j] == "}" || B[j].StartsWith("} ")) d--; if (d == 0) break; }
            if (j >= B.Count || B[j] != "}") continue; B[j] = ""; B[i] = "}";
        }
        for (int i = B.Count - 1; i >= 0; i--) if (B[i] == "") B.RemoveAt(i);
    }
    /// <summary>`if (!(C)) goto Lk; S .. return X; Lk: ;` with no other jump to Lk is `if (C) { S .. return X; }`</summary>
    static void ungoto(Lst<string> B) {
        for (int i = 0; i < B.Count; i++) {
            var m = System.Text.RegularExpressions.Regex.Match(B[i], @"^if \(!\((.*)\)\) goto (L\d+);$"); if (!m.Success) continue; string L = m.Groups[2].Value; int j = B.IndexOf(L + ": ;"); if (j <= i + 1 || !B[j - 1].StartsWith("return ")) continue;
            if (B.Count(l => l.Contains("goto " + L + ";")) != 1 || Enumerable.Range(i + 1, j - i - 1).Any(k => B[k].EndsWith("{") && !B[k].StartsWith("if (") || B[k].Contains(": ;"))) continue;
            int d = 0; for (int k = i + 1; k < j; k++) { if (B[k].EndsWith("{")) d++; if (B[k] == "}" || B[k].StartsWith("} ")) d--; } if (d != 0) continue;
            B[i] = $"if ({m.Groups[1].Value}) {{"; B[j] = "}";
        }
    }
}
