using System; using System.Linq; using System.Collections.Generic;

/// <summary>The way back of LurUnrollReduction 1016ff90 with two copies (ch11b 11.281, 11.321 points 4 and 6, 11.340): a loop `s += e(i)` becomes a loop behind `n >= 2` whose body adds e(i) to s and e(i + 1) to a second sum, steps i by 2
/// up to n - 1, then one pass without a loop adds e(i) to a third sum when i < n, and the three are added where s is read.  The reader prints that shape (probes runs/low/claude/leafold/ur.cpp u3, iv.cpp i1); here it goes back
/// to one loop with one sum behind the test `0 < n`, as the lifter prints a counted loop (the loop rewrite turns it further).  Only sums with `+` whose two copies read the same expression but for the next element</summary>
public static partial class rcloop {
    static readonly Rx RDGUARD = re.compile(@"^if \((.+) >= 2(?:i64)?\) \{$"), RDLIM = re.compile(@"^(v\d+) = (.+) \+ -1(?:i64)?;$"), RDEND = re.compile(@"^\} while \((?:\(s8\))?(v\d+) < (v\d+)\);$"),
        RDSTEP = re.compile(@"^(v\d+) = (?:\(P\)\(\(s8\))?\1 \+ 2(i64)?\)?;$"), RDACC = re.compile(@"^(v\d+) = \1 \+ (.+);$"), RDACCW = re.compile(@"^(v\d+) = \((?:P|s8|u8|s4|u4)\)\(\((?:s8|u8)\)\1 \+ (.+)\);$"),
        RDSET = re.compile(@"^(v\d+) = (.+);$"), RDCAST = re.compile(@"\((?:s|u)[1248]\)|\(P\)"), RDLEAD = re.compile(@"^(\((?:s|u)[1248]\)|\(P\))");
    static string bare(string e) { string x = RDCAST.sub("", e).Replace(" ", "").Replace("-0i64", "").Replace("+0i64", ""); while (x.StartsWith("(") && x.EndsWith(")") && pclose(x, 0) == x.Length - 1) x = x[1..^1]; return x; }
    static int pclose(string e, int open) { int d = 0; for (int i = open; i < e.Length; i++) { if (e[i] == '(') d++; else if (e[i] == ')' && --d == 0) return i; } return -1; }
    public static Src sums(Src s) {
        var B = s.body; if (Environment.GetEnvironmentVariable("RC_WHY") == "red") { Console.Error.WriteLine(string.Join("\n", s.decl)); Console.Error.WriteLine(string.Join("\n", B)); }
        for (int i = 0; i + 1 < B.Count; i++) {
            if (RDGUARD.match(B[i]) is not { } gm) continue; string N = bare(gm.g(1));
            int d = 1, e = i + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count || B[e] != "}") continue;
            int h = i + 1; if (RDLIM.match(B[h]) is not { } lm || bare(lm.g(2)) != N) continue; string lim = lm.g(1); h++;
            if (B[h] != "do {" || RDEND.match(B[e - 1]) is not { } em || em.g(2) != lim) continue; string I = em.g(1);
            var body = Enumerable.Range(h + 1, e - 2 - h).ToList(); if (body.Any(k => B[k].EndsWith("{") || B[k] == "}")) continue;
            var sk = body.Where(k => RDSTEP.match(B[k]) is { } sm && sm.g(1) == I).ToList(); if (sk.Count != 1 || body.Any(k => k > sk[0] && word(I).Has(B[k]))) continue; string one =       /* the index is read in front of its step only: each copy's element as written (review 9, hw2.cpp k8) */ RDSTEP.match(B[sk[0]])![2] is { Length: > 0 } ? "1i64" : "1";
            var temps = new Dictionary<string, string>(); var acc = new List<(string S, string E, int k)>(); bool ok = true;
            foreach (int k in body) {
                if (k == sk[0]) continue; string l = B[k];
                if ((RDACCW.match(l) ?? RDACC.match(l)) is { } am) { string x = am.g(2); if (temps.Remove(x, out var tv)) x = tv; acc.Add((am.g(1), x, k)); }
                else if (RDSET.match(l) is { } tm) temps[tm.g(1)] = tm.g(2); else { ok = false; break; }
            }
            if (!ok || temps.Count != 0 || acc.Count != 2 || acc[0].S == acc[1].S) continue;
            bool viaTemp0 = !B[acc[0].k].Contains(acc[0].E);
            string e0 = bare(acc[0].E), e1 = bare(acc[1].E); var sz = re.compile($@"\b{I}\*(\d+)\)").search(e0); if (sz is null) continue; string st = sz.g(1);
            if (e1 != e0.Replace($"{I}*{st})", $"{I}*{st}+{st}i64)") && e1 != e0.Replace($"{I}*{st})", $"{I}*{st}+{st})")) continue;
            if (e + 3 >= B.Count || bare(B[e + 1]) != $"if({I}<{N}){{" || B[e + 3] != "}" || RDSET.match(B[e + 2]) is not { } rm) continue;
            string S3 = rm.g(1), r3 = bare(rm.g(2)); if (r3.StartsWith("0+")) r3 = r3[2..]; if (r3 != e0) continue;
            string S1 = acc[0].S, S2 = acc[1].S; var w1 = word(S1); var w2 = word(S2); var w3 = word(S3);
            // whole numbers only, one class of width for the three (11.281: float sums never get this form; finding 5 of review 9)
            static string cls(string? t) => t is "s8" or "u8" or "P" ? "8" : t is "s4" or "u4" ? "4" : "?";
            if (new[] { S1, S2, S3 }.Select(v => cls(s.type(v).Item1)).Distinct().Count() != 1 || cls(s.type(S1).Item1) == "?" || e0.Contains("f4") || e0.Contains("f8")) continue;
            // the second and third sum and the index start at 0, set once in front of the test (11.321 point 4: w0, w1 set to 0); the index has no other write (findings 1, 2)
            static bool zero(string x) => bare(x).TrimEnd('i', '6', '4', 'u').TrimEnd('u') == "0";
            bool zeroed(string v) { var D = Enumerable.Range(0, B.Count).Where(k => RDSET.match(B[k]) is { } q && q.g(1) == v).ToList(); var inside = D.Where(k => k > i && k <= e + 3).ToList(); var outside = D.Except(inside).ToList(); return outside.Count == 1 && outside[0] < i && zero(RDSET.match(B[outside[0]])!.g(2)); }
            if (!zeroed(S2) || !zeroed(S3) || !zeroed(I)) continue;
            // where the three meet: a return or an assignment whose value is the three added, nothing else
            int meet = Enumerable.Range(e + 4, B.Count - e - 4).FirstOrDefault(k => w1.Has(B[k]) || w2.Has(B[k]) || w3.Has(B[k]), -1); if (meet < 0) continue;
            string ml = B[meet]; string head = ml.StartsWith("return ") ? "return " : RDSET.match(ml) is { } mm ? mm.g(1) + " = " : ""; if (head == "" || !ml.EndsWith(";")) continue;
            string X = ml[head.Length..^1]; string rest = bare(X).Replace("+", ""); foreach (var v in new[] { S1, S2, S3 }) { int at = rest.IndexOf(v, StringComparison.Ordinal); if (at < 0) { rest = "!"; break; } rest = rest.Remove(at, v.Length); }
            if (rest.Trim('(', ')') != "" || new[] { S1, S2, S3 }.Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(k => k != meet && word(v).Has(B[k])))) continue;
            if (Enumerable.Range(e + 4, B.Count - e - 4).Any(k => word(I).Has(B[k])) || Enumerable.Range(0, B.Count).Any(k => (k < i || k > e + 3) && word(lim).Has(B[k]))) continue;
            if (new[] { S2, S3 }.Any(v => Enumerable.Range(0, i).Any(k => word(v).Has(B[k]) && !(RDSET.match(B[k]) is { } q && q.g(1) == v)))) continue;
            string lead = RDLEAD.match(X) is { } ld ? ld.g(1) : "";
            var o = s.copy(); var L = o.body;
            for (int k = i; k <= e + 3; k++) L[k] = "";
            string step1 = RDSTEP.match(B[sk[0]])!.g() is var g0 && g0.Contains("(P)") ? $"{I} = (P)((s8){I} + {one});" : $"{I} = {I} + {one};"; var test = word(lim).sub(gm.g(1), B[e - 1])[2..^1];
            string Nt = gm.g(1).Replace(" - 0i64", "").Replace(" + 0i64", ""); test = test.Replace(gm.g(1), Nt);
            // a test `0 < n` already stands around it (the vectorized main loop's, whose loop the lifter took away): the loop needs no second one
            bool outer = i > 0 && B[i - 1].StartsWith("if (") && B[i - 1].EndsWith(" {") && bare(B[i - 1][4..^3]) == bare($"0 < {Nt}");
            string add0 = viaTemp0 ? $"{S1} = {S1} + {acc[0].E};" : B[acc[0].k];
            L[i] = outer ? $"do {{\n{add0}\n{step1}\n}} {test};" : $"if (0 < {Nt}) {{\ndo {{\n{add0}\n{step1}\n}} {test};\n}}";
            L[meet] = head + lead + S1 + ";";
            foreach (var v in new[] { S2, S3, lim }) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int k = 0; k < L.Count; k++) if (RDSET.match(L[k]) is { } dm && dm.g(1) == v) L[k] = ""; }
            foreach (var t in body.Select(k => RDSET.match(B[k])?.g(1)).Where(t => t is not null && t != S1 && t != S2 && t != I)) o.decl = new(o.decl.Where(x => !re.compile($@"\b{t};$").Has(x.Strip())));
            o.body = new(L.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sums(o);
        }
        return s;
    }
}
