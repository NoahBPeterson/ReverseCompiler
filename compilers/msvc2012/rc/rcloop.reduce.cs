using System; using System.Linq; using System.Collections.Generic;

/// <summary>The way back of LurUnrollReduction 1016ff90 with two copies (ch11b 11.281, 11.321 points 4 and 6, 11.340): a loop `s += e(i)` becomes a loop behind `n >= 2` whose body adds e(i) to s and e(i + 1) to a second sum, steps i by 2
/// up to n - 1, then one pass without a loop adds e(i) to a third sum when i < n, and the three are added where s is read.  The reader prints that shape (probes runs/low/claude/leafold/ur.cpp u3, iv.cpp i1); here it goes back
/// to one loop with one sum behind the test `0 < n`, as the lifter prints a counted loop (the loop rewrite turns it further).  Only sums with `+` whose two copies read the same expression but for the next element</summary>
public static partial class rcloop {
    static readonly Rx RDGUARD = re.compile(@"^if \((.+) >= 2(?:i64)?\) \{$"), RDLIM = re.compile(@"^(v\d+) = (.+) \+ -1(?:i64)?;$"), RDEND = re.compile(@"^\} while \((?:\(s8\))?(v\d+) < (v\d+)\);$"),
        RDSTEP = re.compile(@"^(v\d+) = (?:\(P\)\(\(s8\))?\1 \+ 2(i64)?\)?;$"), RDACC = re.compile(@"^(v\d+) = \1 \+ (.+);$"), RDACCW = re.compile(@"^(v\d+) = \((?:P|s8|u8|s4|u4)\)\(\((?:s8|u8)\)\1 \+ (.+)\);$"),
        RDSET = re.compile(@"^(v\d+) = (.+);$"), RDCAST = re.compile(@"\((?:s|u)[1248]\)|\(P\)"), RDLEAD = re.compile(@"^(\((?:s|u)[1248]\)|\(P\))");
    static string bare(string e) { string x = RDCAST.sub("", e).Replace(" ", "").Replace("-0i64", "").Replace("+0i64", ""); while (x.StartsWith("(") && x.EndsWith(")") && pclose(x, 0) == x.Length - 1) x = x[1..^1]; return x; }
    /// <summary>the terms of a sum at its top, sums in parentheses opened</summary>
    static List<string>? terms(string x) {
        // an operator that binds more weakly than `+` at the top: no sum to split (review 10, finding 4)
        { int dd = 0; foreach (char c in x) { if (c == '(') dd++; else if (c == ')') dd--; else if (dd == 0 && c is '<' or '>' or '&' or '|' or '^' or '?' or ':' or ',' or '=' or '!') return null; } }
        var R = new List<string>(); int d = 0, st = 0; for (int k = 0; k <= x.Length; k++) { if (k == x.Length || x[k] == '+' && d == 0) { string t = x[st..k]; if (t.StartsWith("(") && t.EndsWith(")") && pclose(t, 0) == t.Length - 1 && t.Contains('+')) { if (terms(t[1..^1]) is not { } tt) return null; R.AddRange(tt); } else if (t.Length > 0) R.Add(t); st = k + 1; } else if (x[k] == '(') d++; else if (x[k] == ')') d--; }
        return R;
    }
    static readonly Rx RDWIDE = re.compile(@"\((?:s8|u8|P)\)"), RDWIDEV = re.compile(@"\((?:s8|u8|P)\)(?=[av]\d+\b)"), RDID = re.compile(@"^[av]\d+$"), RDCALL = re.compile(@"\w\(");
    /// <summary>a form where extensions to 8 bytes no longer hide the width of a sum (review 11, finding 2: `(s8)(a2 + a3)` is a 4-byte sum made wide, `(s8)a2 + (s8)a3` an 8-byte sum): a variable under
    /// 8-byte casts only is E(v), its value extended by its own type whatever the casts say; an 8-byte cast of a group whose terms are all 8 bytes wide goes (it only reinterprets)</summary>
    static string kw(Src s, string x) {
        x = sp(x);
        // the sign of an 8-byte value matters under a shift, a quotient or a compare: nothing is merged then (review 12, finding 3)
        if (System.Text.RegularExpressions.Regex.IsMatch(x, @">>|<<|/|%|<|>|==|!=") && System.Text.RegularExpressions.Regex.IsMatch(x, @"\((?:s8|u8|P)\)")) return x;
        x = System.Text.RegularExpressions.Regex.Replace(x, @"(?:\((?:s8|u8|P)\))+([av]\d+)\b", m => "E(" + m.Groups[1].Value + ")");
        x = System.Text.RegularExpressions.Regex.Replace(x, @"\((?:s8|u8|P)\)(?=\((?:s8|u8|P)\))", "");      // an 8-byte cast of an 8-byte cast: the same bits (only sums are compared here)
        bool w8(string t) {
            while (t.StartsWith("(") && pclose(t, 0) == t.Length - 1) t = t[1..^1];
            if (t.StartsWith("E(") && pclose(t, 1) == t.Length - 1) return true;
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^-?\d+u?i64$")) return true;
            if (RDID.Has(t)) { string? ty = t[0] == 'a' ? s.formals().Get(t) : s.type(t).Item1; return ty is "s8" or "u8" or "P"; }
            var T = terms(t); return T is not null && T.Count > 1 && T.All(w8);
        }
        for (bool ch = true; ch;) {
            ch = false;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(x, @"\((?:s8|u8|P)\)\(")) {
                int o = m.Index + m.Length - 1, c = pclose(x, o); if (c < 0) continue;
                if (w8(x[o..(c + 1)])) { x = x[..m.Index] + x[o..]; ch = true; break; }
            }
        }
        return x;
    }
    /// <summary>spaces and a zero offset out, outer parentheses opened; every cast kept (review 10, findings 4 and 11: bare() lost narrowing casts)</summary>
    static string sp(string e) { string x = e.Replace(" ", "").Replace("-0i64", "").Replace("+0i64", ""); while (x.StartsWith("(") && x.EndsWith(")") && pclose(x, 0) == x.Length - 1) x = x[1..^1]; return x; }
    /// <summary>a term that is one variable under widening casts only is that variable</summary>
    static string tnorm(string t) { string k = sp(RDWIDE.sub("", t)); return RDID.Has(k) ? k : t; }
    static List<string>? nterms(string x) => terms(sp(x))?.Select(tnorm).OrderBy(y => y, StringComparer.Ordinal).ToList();
    /// <summary>spaces out, a variable alone in parentheses and doubled parentheses opened: two expressions written out from temporaries compared as text</summary>
    /// Also forms that are the same value by the rules of the language: `(s8)(i+1)*n` is `(s8)i*n+ni64` (the index never overflows in a counted loop), a sum in parentheses next to `& | ^` needs none,
    /// and a load `*(T*)(..)` in parentheses needs none (unary operators bind tighter than any binary one).
    static string cz(string x) {
        x = sp(x); string y;
        do {
            y = x;
            x = System.Text.RegularExpressions.Regex.Replace(x, @"\(([av]\d+)\)", "$1"); x = System.Text.RegularExpressions.Regex.Replace(x, @"\(\(([^()]*)\)\)", "($1)");
            // only where a sum may be opened: after `(` or `+`, before `)`, `+` or `-` (review 12, finding 4)
            x = System.Text.RegularExpressions.Regex.Replace(x, @"(?<=[(+])\(s8\)\(([av]\d+)\+1\)\*(\d+)(?=[)+-])", "(s8)$1*$2+$2i64");
            // a sum needs no parentheses between operators that bind more weakly on both sides
            x = System.Text.RegularExpressions.Regex.Replace(x, @"(?<=[(&|^]|^)\(([av]\d+\+\d+)\)(?=[&|^])|(?<=[&|^])\(([av]\d+\+\d+)\)(?=[)&|^;]|$)", m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
            for (int p = x.IndexOf("(*(", StringComparison.Ordinal); p >= 0; p = x.IndexOf("(*(", p + 1, StringComparison.Ordinal)) {
                int c = pclose(x, p), g1 = pclose(x, p + 2); if (c < 0 || g1 < 0 || g1 + 1 >= c || x[g1 + 1] != '(' || pclose(x, g1 + 1) != c - 1) continue;
                x = x[..p] + x[(p + 1)..c] + x[(c + 1)..]; break;
            }
        } while (x != y);
        return x;
    }
    static readonly Rx RDACCK = re.compile(@"^(v\d+) = \1 ([+-]) (\d+(?:i64)?) \+ (.+);$");
    /// <summary>a sum as terms with their counts, constants added up under "" (operands of + and - at the top, sums in parentheses opened with their sign); null when an operator binding more weakly stands at the top</summary>
    static Dictionary<string, long>? lin(string x) {
        var R = new Dictionary<string, long>(); if (!add(x, 1)) return null; foreach (var k in R.Where(q => q.Value == 0).Select(q => q.Key).ToList()) R.Remove(k); return R;
        bool add(string t, long sg) {
            while (t.StartsWith("(") && pclose(t, 0) == t.Length - 1) t = t[1..^1];
            var parts = new List<(long, string)>(); int d = 0, st = 0; long cur = sg;
            for (int k = 0; k <= t.Length; k++) {
                if (k < t.Length) { char c = t[k]; if (c == '(') { d++; continue; } if (c == ')') { d--; continue; } if (d > 0) continue; if (c is '<' or '>' or '&' or '|' or '^' or '?' or ':' or ',' or '=' or '!') return false; if (!(c is '+' or '-') || k == st) continue; if (t[k - 1] is '*' or '/' or '%' or '(') continue; }
                string part = t[st..k]; if (part.Length == 0) return false; parts.Add((cur, part)); if (k < t.Length) { cur = t[k] == '-' ? -sg : sg; st = k + 1; }
            }
            if (parts.Count == 1 && parts[0].Item2 == t) {
                string u = t.EndsWith("i64") ? t[..^3] : t; if (long.TryParse(u, out long v)) { R[""] = R.GetValueOrDefault("") + sg * v; return true; }
                R[t] = R.GetValueOrDefault(t) + sg; return true;
            }
            foreach (var (g, part) in parts) if (!add(part, g)) return false;
            return true;
        }
    }
    static int pclose(string e, int open) { int d = 0; for (int i = open; i < e.Length; i++) { if (e[i] == '(') d++; else if (e[i] == ')' && --d == 0) return i; } return -1; }
    /// <summary>The sum rules on the text as written; when none takes a loop, once more on the copy normalised by normmod (rcloop.fixed.cs: compares of two constants, code behind a return,
    /// `s = e + s`, a copy of the counter), kept only when a rule then takes one (probe runs/low/review16/h1.cpp h3)</summary>
    public static Src sums(Src s) {
        var r = sums0(s); if (!ReferenceEquals(r, s)) return r;
        var n = normmod(s); if (ReferenceEquals(n, s)) return s;
        var r2 = sums0(n); return ReferenceEquals(r2, n) ? s : r2;
    }

    static Src sums0(Src s) {
        var B = s.body;
        // is v set to 0 once in front of line at, with nothing else setting it before the line (the index's start)
        bool zeroAt(string v, int at) { var D = Enumerable.Range(0, at).Where(q => B[q].StartsWith(v + " = ")).ToList(); return D.Count == 1 && re.compile(@"^(?:\(\w+\))*0(?:u?i64)?$").Has(B[D[0]][(v.Length + 3)..^1]); } if (Environment.GetEnvironmentVariable("RC_WHY") == "red") { Console.Error.WriteLine(string.Join("\n", s.decl)); Console.Error.WriteLine(string.Join("\n", B)); }
        for (int i = 0; i + 1 < B.Count; i++) {
            if (RDGUARD.match(B[i]) is not { } gm) continue; string N = bare(gm.g(1));
            int d = 1, e = i + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count || B[e] != "}") continue;
            int h = i + 1; if (RDLIM.match(B[h]) is not { } lm || bare(lm.g(2)) != N) continue; string lim = lm.g(1); h++;
            // values the same in every pass that the code motion put in front of the loop (GoptInvariantCodeMotion 1015c7c0): read in the body only (probe ss.cpp e2: a[i] of `s += a[i] + k`)
            var hoist = new Dictionary<string, string>(); while (h < e && B[h] != "do {" && RDSET.match(B[h]) is { } hm && !hm.g(2).Contains("(")) { hoist[hm.g(1)] = hm.g(2); h++; }
            while (h < e && B[h] != "do {" && RDSET.match(B[h]) is { } hm2 && !word(hm2.g(1)).Has(hm2.g(2)) && !RDCALL.Has(hm2.g(2))) { hoist[hm2.g(1)] = hm2.g(2); h++; }
            if (h - (i + 2) != hoist.Count) continue;
            if (B[h] != "do {" || RDEND.match(B[e - 1]) is not { } em || em.g(2) != lim) continue; string I = em.g(1);
            var body = Enumerable.Range(h + 1, e - 2 - h).ToList(); if (body.Any(k => B[k].EndsWith("{") || B[k] == "}")) continue;
            // a moved value reads nothing the loop writes (review 10, finding 3: a call or the running sum would be evaluated again in every pass)
            var setIn = body.Select(k => RDSET.match(B[k])?.g(1)).Where(x => x is not null).Select(x => x!).ToList(); if (hoist.Values.Any(he => setIn.Any(v => word(v).Has(he)))) continue;
            // a second counter beside the index: an 8-byte twin that starts at 0 with the same step and is read only extended, as the address of the elements (the extension of the index taken out of the
            // loop, LurHoistConverts 10049d40): it is the index, extended (probe runs/low/claude/leafold/ul2.cpp m1 to m4)
            if (s.type(I).Item1 is "s4" or "u4" && RDSTEP.match(B[body.FirstOrDefault(k => RDSTEP.match(B[k]) is { } q && q.g(1) == I, h)]) is { } im0) {
                foreach (int k in body) {
                    if (RDSTEP.match(B[k]) is not { } tm || tm.g(1) == I || tm[2] != "i64" || s.type(tm.g(1)).Item1 is not ("P" or "s8" or "u8")) continue; string J = tm.g(1);
                    var js = Enumerable.Range(0, B.Count).Where(q => B[q].StartsWith(J + " = ")).ToList(); if (js.Count != 2 || !js.Contains(k) || js[0] >= i) continue;
                    // nothing reads either counter between the two steps (review 12, finding 5: a read there would be one step apart)
                    // (a read of the index between them is no matter: it stays the index)
                    int si = body.First(q => RDSTEP.match(B[q]) is { } qi && qi.g(1) == I); if (Enumerable.Range(Math.Min(si, k) + 1, Math.Abs(si - k) - 1).Any(q => word(J).Has(B[q]))) continue;
                    if (!re.compile(@"^(?:\(P\))?(?:\(s8\))?0(?:u?i64)?$").Has(B[js[0]][(J.Length + 3)..^1]) || !zeroAt(I, js[0])) continue;
                    var rx = re.compile($@"\(s8\){J}\b"); if (Enumerable.Range(0, B.Count).Any(q => !js.Contains(q) && word(J).findall(B[q]).Count != rx.findall(B[q]).Count)) continue;
                    var o2 = s.copy(); var L2 = o2.body; L2[js[0]] = ""; L2[k] = ""; for (int q = 0; q < L2.Count; q++) L2[q] = rx.sub($"(s8){I}", L2[q]);
                    o2.decl = new(o2.decl.Where(x => !re.compile($@"\b{J};$").Has(x.Strip()))); o2.body = new(L2.Where(l => l != ""));
                    var r2 = sums(o2); if (!ReferenceEquals(r2, o2)) return r2;      // only together with the sums it serves (the loop with a twin compiles to another code than with its two counters)
                }
            }
            var sk = body.Where(k => RDSTEP.match(B[k]) is { } sm && sm.g(1) == I).ToList(); if (sk.Count != 1 || body.Any(k => k > sk[0] && word(I).Has(B[k]))) continue; string one =       /* the index is read in front of its step only: each copy's element as written (review 9, hw2.cpp k8) */ RDSTEP.match(B[sk[0]])![2] is { Length: > 0 } ? "1i64" : "1";
            // each copy's element: the additions to its sum, several when the expression optimizer split `s += x + y`, temporaries written out (each set once, in front of its readers)
            var temps = new Dictionary<string, string>(); var accs = new List<(string S, string E, int k)>(); bool ok = true;
            string expand(Dictionary<string, string> T, string x) { foreach (var (tn, te) in T) if (word(tn).Has(x)) x = x == tn ? te : word(tn).sub("(" + te + ")", x); return x; }
            foreach (int k in body) {
                if (k == sk[0]) continue; string l = B[k];
                if ((RDACCW.match(l) ?? RDACC.match(l)) is { } am && !temps.ContainsKey(am.g(1))) accs.Add((am.g(1), expand(temps, am.g(2)), k));
                // a constant the expression optimizer moved in front (`s = s - 1 + t` for `s += t - 1`)
                else if (RDACCK.match(l) is { } ak && !temps.ContainsKey(ak.g(1))) accs.Add((ak.g(1), "(" + expand(temps, ak.g(4)) + ") " + ak.g(2) + " " + ak.g(3), k));
                else if (RDSET.match(l) is { } tm && !temps.ContainsKey(tm.g(1)) && !word(tm.g(1)).Has(tm.g(2))) temps[tm.g(1)] = expand(temps, tm.g(2)); else { ok = false; break; }
            }
            var sv = accs.Select(a => a.S).Distinct().ToList();
            if (!ok || sv.Count != 2 || temps.Keys.Any(t => sv.Contains(t)) || accs.Any(a => sv.Any(v => word(v).Has(a.E)))) continue;
            if (temps.Keys.Any(t => Enumerable.Range(0, B.Count).Any(k => (k <= h || k >= e) && word(t).Has(B[k])))) continue;
            var acc = sv.Select(v => { var A = accs.Where(a => a.S == v).ToList(); return (S: v, E: A.Count == 1 ? A[0].E : string.Join(" + ", A.Select(a => "(" + a.E + ")")), k: A[0].k); }).ToList();
            bool viaTemp0 = !B[acc[0].k].Contains(acc[0].E);
            string unh(string x) { foreach (var (hv, he) in hoist) x = word(hv).sub("(" + he + ")", x); return x; }
            if (hoist.Keys.Any(hv => Enumerable.Range(0, B.Count).Any(k => (k < i + 2 || k >= h) && !(k > h && k < e) && word(hv).Has(B[k])))) continue;      // finding 5: its one set is its only mention outside the body
            // a load written out through a temporary stands in parentheses that change nothing (`(*(s4*)(..)) * 3`): taken away for the comparison
            static string dp(string x) { for (string y = ""; y != x;) { y = x; x = re.sub(@"\((\*\(\w+\*\)\((?:[^()]|\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))*\))\)", m => m.g(1), x); } return x; }
            string e0 = dp(sp(unh(acc[0].E))), e1 = dp(sp(unh(acc[1].E))); var sz = re.compile($@"\b{I}\*(\d+)\)").search(e0);
            bool byaddr = sz is not null && (e1 == e0.Replace($"{I}*{sz.g(1)})", $"{I}*{sz.g(1)}+{sz.g(1)}i64)") || e1 == e0.Replace($"{I}*{sz.g(1)})", $"{I}*{sz.g(1)}+{sz.g(1)})"));
            // the second copy is the first with the index one further, written out (the unroller copies the body with i + 1: 11.281): probe runs/low/claude/leafold/ul2.cpp k3
            string sub1 = word(I).sub("(" + I + " + " + one + ")", unh(acc[0].E));
            bool bysub = cz(unh(acc[1].E)) == cz(sub1) || lin(cz(unh(acc[1].E))) is { } la && lin(cz(sub1)) is { } lb && la.Count == lb.Count && la.All(q => lb.TryGetValue(q.Key, out long c) && c == q.Value);
            // the element as a value of the index: e(i + 1) = e(i) + 1 when i is a term of the sum e(i) (ss.cpp e2)
            // casts kept but widening ones on a lone variable, and no other term reads the index (review 10, finding 4: `(u1)(i + c)` is no value of i plus c)
            var t0 = nterms(e0); var t1 = nterms(e1); bool byval = t0 is not null && t1 is not null && t0.Count(x => x == I) == 1 && !t0.Any(x => x != I && word(I).Has(x)) && t1.SequenceEqual(t0.Append("1").OrderBy(x => x, StringComparer.Ordinal));
            if (!byaddr && !byval && !bysub) continue;
            // the one pass: temporaries, then the third sum set
            if (e + 3 >= B.Count || bare(B[e + 1]) != $"if({I}<{N}){{") continue;
            int rend = e + 2; while (rend < B.Count && B[rend] != "}" && !B[rend].EndsWith("{")) rend++; if (rend >= B.Count || B[rend] != "}" || rend < e + 3) continue;
            var rtemps = new Dictionary<string, string>(); bool rok = true;
            for (int k = e + 2; k < rend - 1; k++) { if (RDSET.match(B[k]) is { } q && !rtemps.ContainsKey(q.g(1)) && !word(q.g(1)).Has(q.g(2))) rtemps[q.g(1)] = expand(rtemps, q.g(2)); else { rok = false; break; } }
            if (!rok || RDSET.match(B[rend - 1]) is not { } rm || rtemps.ContainsKey(rm.g(1))) continue;
            if (rtemps.Keys.Any(t => Enumerable.Range(0, B.Count).Any(k => (k <= e + 1 || k >= rend) && word(t).Has(B[k])))) continue;
            string r3raw = expand(rtemps, rm.g(2));
            string S3 = rm.g(1), r3 = sp(r3raw); if (r3.StartsWith("0+")) r3 = r3[2..]; if (r3 != e0 && kw(s, r3) != kw(s, e0) && cz(r3) != cz(unh(acc[0].E)) && !(nterms(cz(r3raw)) is { } ta && nterms(cz(unh(acc[0].E))) is { } tb && ta.SequenceEqual(tb)) && (t0 is null || nterms(r3) is not { } t3 || !t3.SequenceEqual(t0))) continue;     // the same element up to extensions of lone variables
            string S1 = acc[0].S, S2 = acc[1].S; var w1 = word(S1); var w2 = word(S2); var w3 = word(S3); if (S3 == S1 || S3 == S2 || S3 == I) continue;     // finding 6
            // whole numbers only, one class of width for the three (11.281: float sums never get this form; finding 5 of review 9)
            static string cls(string? t) => t is "s8" or "u8" or "P" ? "8" : t is "s4" or "u4" ? "4" : "?";
            if (new[] { S1, S2, S3 }.Select(v => cls(s.type(v).Item1)).Distinct().Count() != 1 || cls(s.type(S1).Item1) == "?" || e0.Contains("f4") || e0.Contains("f8")) continue;
            // the second and third sum and the index start at 0, set once in front of the test (11.321 point 4: w0, w1 set to 0); the index has no other write (findings 1, 2)
            static bool zero(string x) => bare(x).TrimEnd('i', '6', '4', 'u').TrimEnd('u') == "0";
            bool zeroed(string v) { var D = Enumerable.Range(0, B.Count).Where(k => RDSET.match(B[k]) is { } q && q.g(1) == v).ToList(); var inside = D.Where(k => k > i && k <= rend).ToList(); var outside = D.Except(inside).ToList(); return outside.Count == 1 && outside[0] < i && zero(RDSET.match(B[outside[0]])!.g(2)); }
            // the third sum may be the source's own sum, which the meet adds the two others to (LurRenameReductions 101ac130 renames the copies only, LurFinalReductionCode 101b1120 writes
            // `s = s + (w1 + w0)`): then it has one more set, the meet, and is read behind it as the result (probes runs/low/review16/h1.cpp h3, runs/low/review19/p3.cpp t4)
            int meet = Enumerable.Range(rend + 1, B.Count - rend - 1).FirstOrDefault(k => w1.Has(B[k]) || w2.Has(B[k]) || w3.Has(B[k]), -1); if (meet < 0) continue;
            bool own = RDSET.match(B[meet]) is { } om && om.g(1) == S3 && B[meet].StartsWith($"{S3} = {S3} + ");
            // the source's sum: set to 0 once in front, nothing between the loop and the meet; what the source does with it behind the meet is its own
            bool zeroedown(string v) { var D = Enumerable.Range(0, B.Count).Where(k => RDSET.match(B[k]) is { } q && q.g(1) == v).ToList(); var front = D.Where(k => k < i).ToList(); return front.Count == 1 && zero(RDSET.match(B[front[0]])!.g(2)) && !D.Any(k => k > rend && k < meet); }
            if (!zeroed(S2) || !(zeroed(S3) || own && zeroedown(S3)) || !zeroed(I)) continue;
            // where the three meet: a return or an assignment whose value is the three added, nothing else
            string ml = B[meet]; string head = ml.StartsWith("return ") ? "return " : RDSET.match(ml) is { } mm ? mm.g(1) + " = " : ""; if (head == "" || !ml.EndsWith(";")) continue;
            string X = ml[head.Length..^1]; string rest = bare(X).Replace("+", ""); foreach (var v in new[] { S1, S2, S3 }) { int at = rest.IndexOf(v, StringComparison.Ordinal); if (at < 0) { rest = "!"; break; } rest = rest.Remove(at, v.Length); }
            if (rest.Trim('(', ')') != "" || new[] { S1, S2, S3 }.Any(v => Enumerable.Range(rend + 1, B.Count - rend - 1).Any(k => k != meet && word(v).Has(B[k]) && !(own && v == S3 && k > meet)))) continue;
            if (own && (RDLEAD.match(ml[head.Length..^1]) is not null || Enumerable.Range(meet + 1, B.Count - meet - 1).Any(k => RDSET.match(B[k]) is { } q && q.g(1) == S1))) continue;
            if (Enumerable.Range(rend + 1, B.Count - rend - 1).Any(k => word(I).Has(B[k])) || Enumerable.Range(0, B.Count).Any(k => (k < i || k > rend) && word(lim).Has(B[k]))) continue;
            // nothing reads the three sums in front of the test either (review 10, finding 2: inside an outer loop such a read sees the last pass's parts)
            if (new[] { S1, S2, S3 }.Any(v => Enumerable.Range(0, i).Any(k => word(v).Has(B[k]) && !(RDSET.match(B[k]) is { } q && q.g(1) == v && !word(v).Has(q.g(2)))))) continue;
            string lead = RDLEAD.match(X) is { } ld ? ld.g(1) : "";
            var o = s.copy(); var L = o.body;
            for (int k = i; k <= rend; k++) L[k] = "";
            string step1 = RDSTEP.match(B[sk[0]])!.g() is var g0 && g0.Contains("(P)") ? $"{I} = (P)((s8){I} + {one});" : $"{I} = {I} + {one};"; var test = word(lim).sub(gm.g(1), B[e - 1])[2..^1];
            string Nt = gm.g(1).Replace(" - 0i64", "").Replace(" + 0i64", ""); test = test.Replace(gm.g(1), Nt);
            // a test `0 < n` already stands around it (the vectorized main loop's, whose loop the lifter took away): the loop needs no second one
            bool outer = i > 0 && B[i - 1].StartsWith("if (") && B[i - 1].EndsWith(" {") && bare(B[i - 1][4..^3]) == bare($"0 < {Nt}");
            string add0 = hoist.Count > 0 ? $"{S1} = {S1} + ({r3raw});" : viaTemp0 ? $"{S1} = {S1} + {(acc[0].E.Contains(' ') ? "(" + acc[0].E + ")" : acc[0].E)};" : B[acc[0].k];
            foreach (var hv in hoist.Keys) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{hv};$").Has(x.Strip()))); }
            L[i] = outer ? $"do {{\n{add0}\n{step1}\n}} {test};" : $"if (0 < {Nt}) {{\ndo {{\n{add0}\n{step1}\n}} {test};\n}}";
            L[meet] = own ? "" : head + lead + S1 + ";";
            // the source's own sum is the one that stays: it holds the value on every way, also where the loop is not reached
            if (own) L[i] = w1.sub(S3, L[i]);
            foreach (var v in own ? new[] { S1, S2, lim } : new[] { S2, S3, lim }) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int k = 0; k < L.Count; k++) if (RDSET.match(L[k]) is { } dm && dm.g(1) == v) L[k] = ""; }
            foreach (var t in body.Select(k => RDSET.match(B[k])?.g(1)).Where(t => t is not null && t != S1 && t != S2 && t != I).Concat(rtemps.Keys)) o.decl = new(o.decl.Where(x => !re.compile($@"\b{t};$").Has(x.Strip())));
            o.body = new(L.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sums(o);
        }
        return sumsfixed(sumsjoined(sumsdown(s)));
    }
    static readonly Rx RDPINIT = re.compile(@"^(v\d+) = \(P\)\(\(s8\)(\w+) \+ (.+) \* (\d+)\);$"), RDCNT = re.compile(@"^(v\d+) = \(P\)\(s8\)\(\(\(u8\)(.+) \+ 18446744073709551614ui64 >> 1\) \+ 1ui64\);$"),
        RDREST = re.compile(@"^(v\d+) = \(u8\)\(\(s8\)(v\d+) \+ \(s8\)\2\);$"), RDLD0 = re.compile(@"^(v\d+) = \1 \+ (\*\((\w+)\*\)\(s8\)(v\d+));$"), RDLD1 = re.compile(@"^(v\d+) = \1 \+ \*\((\w+)\*\)\(\(s8\)(v\d+) \+ (\d+)i64\);$"),
        RDPSTEP = re.compile(@"^(v\d+) = \(P\)\(\(s8\)\1 \+ (\d+)i64\);$"), RDCSTEP = re.compile(@"^(v\d+) = \(P\)\(\(s8\)\1 - 1i64\);$"), RDCEND = re.compile(@"^\} while \(\(s8\)(v\d+) != 0i64\);$"), RDTOK = re.compile(@"\b[av]\d+\b");
    /// <summary>The same with the main loop counted down (LoptCountedLoop 10157900, 11.154 C) over a stepped pointer (LoptStrengthReduce 1015e900): in front of the loop p = base + k * size, the count c = (n - 2) / 2 + 1 and the rest's
    /// index r = c + c; the body adds *p and *(p + size), steps p by 2 * size and counts c down to 0; the one pass reads base[k + r] when r < n (probe runs/low/claude/leafold/sw.cpp r1).  Back to one loop over the rest's own element with r
    /// as the index from 0</summary>
    public static Src sumsdown(Src s) {
        var B = s.body;
        for (int i = 0; i + 1 < B.Count; i++) {
            if (RDGUARD.match(B[i]) is not { } gm) continue; string N = bare(gm.g(1));
            int d = 1, e = i + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count || B[e] != "}") continue;
            if (e - i != 10 || RDPINIT.match(B[i + 1]) is not { } pm || RDCNT.match(B[i + 2]) is not { } cm || RDREST.match(B[i + 3]) is not { } rm || B[i + 4] != "do {") continue;
            string P = pm.g(1), bas = pm.g(2), idx = pm.g(3), SZ = pm.g(4), C = cm.g(1), R = rm.g(1); if (bare(cm.g(2)) != N || rm.g(2) != C) continue;
            if (RDLD0.match(B[i + 5]) is not { } l0 || RDLD1.match(B[i + 6]) is not { } l1 || RDPSTEP.match(B[i + 7]) is not { } ps || RDCSTEP.match(B[i + 8]) is not { } cs || RDCEND.match(B[i + 9]) is not { } ce) continue;
            if (l0.g(4) != P || l1.g(3) != P || l1.g(4) != SZ || l0.g(3) != l1.g(2) || ps.g(1) != P || ps.g(2) != (2 * long.Parse(SZ)).ToString() || cs.g(1) != C || ce.g(1) != C || l0.g(1) == l1.g(1)) continue;
            string S1 = l0.g(1), S2 = l1.g(1), T = l0.g(3);
            // the one pass: base[k + r] into a third sum
            if (e + 3 >= B.Count || bare(B[e + 1]) != $"if({R}<{N}){{" || B[e + 3] != "}" || RDSET.match(B[e + 2]) is not { } r3) continue; string S3 = r3.g(1), E3 = r3.g(2);
            if (S3 == S1 || S3 == S2) continue;
            // the rest reads base[k + r] as a whole: the same base, size and type, its index the main loop's k plus r, term by term (review 10, finding 1: names alone let `p[a * b + r]` through for `p[a + b + j]`)
            if (re.compile($@"^\*\({T}\*\)\((?:E\({bas}\)|{bas})\+\((.+)\)\*{SZ}\)$").match(kw(s, E3)) is not { } xm || nterms(xm.g(1)) is not { } tx || nterms(kw(s, idx)) is not { } ti || !tx.SequenceEqual(ti.Append(R).OrderBy(x => x, StringComparer.Ordinal))) continue;
            static string cls(string? t) => t is "s8" or "u8" or "P" ? "8" : t is "s4" or "u4" ? "4" : "?";
            if (new[] { S1, S2, S3 }.Select(v => cls(s.type(v).Item1)).Distinct().Count() != 1 || cls(s.type(S1).Item1) == "?") continue;
            static bool zero(string x) => bare(x).TrimEnd('i', '6', '4', 'u').TrimEnd('u') == "0";
            bool zeroed(string v) { var D = Enumerable.Range(0, B.Count).Where(k => RDSET.match(B[k]) is { } q && q.g(1) == v).ToList(); var outside = D.Where(k => k < i || k > e + 3).ToList(); return outside.Count == 1 && outside[0] < i && zero(RDSET.match(B[outside[0]])!.g(2)); }
            if (!zeroed(S2) || !zeroed(S3) || !zeroed(R)) continue;
            var w1 = word(S1); var w2 = word(S2); var w3 = word(S3);
            int meet = Enumerable.Range(e + 4, B.Count - e - 4).FirstOrDefault(k => w1.Has(B[k]) || w2.Has(B[k]) || w3.Has(B[k]), -1); if (meet < 0) continue;
            string ml = B[meet]; string head = ml.StartsWith("return ") ? "return " : RDSET.match(ml) is { } mm ? mm.g(1) + " = " : ""; if (head == "" || !ml.EndsWith(";")) continue;
            string X = ml[head.Length..^1]; string rest = bare(X).Replace("+", ""); foreach (var v in new[] { S1, S2, S3 }) { int at = rest.IndexOf(v, StringComparison.Ordinal); if (at < 0) { rest = "!"; break; } rest = rest.Remove(at, v.Length); }
            if (rest.Trim('(', ')') != "" || new[] { S1, S2, S3 }.Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(k => k != meet && word(v).Has(B[k])))) continue;
            if (new[] { P, C, R }.Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(k => word(v).Has(B[k])) || Enumerable.Range(0, i).Any(k => word(v).Has(B[k]) && !(RDSET.match(B[k]) is { } q && q.g(1) == v)))) continue;
            if (new[] { S1, S2, S3 }.Any(v => Enumerable.Range(0, i).Any(k => word(v).Has(B[k]) && !(RDSET.match(B[k]) is { } q && q.g(1) == v && !word(v).Has(q.g(2)))))) continue;     // finding 2
            string lead = RDLEAD.match(X) is { } ld ? ld.g(1) : "";
            var o = s.copy(); var L = o.body; for (int k = i; k <= e + 3; k++) L[k] = "";
            L[i] = $"if (0 < {gm.g(1)}) {{\ndo {{\n{S1} = {S1} + {E3};\n{R} = {R} + 1ui64;\n}} while ((s8){R} < {gm.g(1)});\n}}";
            L[meet] = head + lead + S1 + ";";
            foreach (var v in new[] { S2, S3, P, C }) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int k = 0; k < L.Count; k++) if (RDSET.match(L[k]) is { } dm && dm.g(1) == v) L[k] = ""; }
            o.body = new(L.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sumsdown(o);
        }
        return s;
    }

    static readonly Rx RJDIFF = re.compile(@"^(v\d+) = \(P\)\(\(s8\)(\w+) - \(s8\)(\w+)\);$"), RJPINIT = re.compile(@"^(v\d+) = \(P\)\(\(s8\)(\w+) \+ (\d+)i64\);$"),
        RJCNT = re.compile(@"^(v\d+) = (?:\(P\)\(s8\)\()?\(\(u8\)(.+?) (?:- 2ui64|\+ 18446744073709551614ui64) >> 1\) \+ 1ui64\)?;$"),
        RJREST = re.compile(@"^(v\d+) = (?:(v\d+) \* 2ui64|\(u8\)\(\(s8\)(v\d+) \+ \(s8\)\3\));$"),
        RJPSTEP = re.compile(@"^(v\d+) = \(P\)\(\(s8\)\1 \+ (\d+)i64\);$"), RJCSTEP = re.compile(@"^(v\d+) = (?:\1 - 1ui64|\(P\)\(\(s8\)\1 - 1i64\));$"),
        RJCEND = re.compile(@"^\} while \((?:\(s8\))?(v\d+) != (?:\(u8\))?0(?:u)?i64\);$"),
        RJACC = re.compile(@"^(v\d+) = (?:\1 \+ (.+)|\((?:P|s8|u8|s4|u4)\)\(\((?:s8|u8)\)\1 \+ (.+)\));$"), RJTMP = re.compile(@"^(v\d+) = (.+);$");

    /// <summary>The same as sumsdown when the element reads two arrays that LoptCombineInductionVariables 1015f1c0 (11.153 step 2) joined into one stepped pointer p over the one array and
    /// the difference d of the other to it (ch11b 11.281, 11.340 with 11a): behind `n - k >= 2` the count c = (n - k - 2) / 2 + 1 and the rest's index r = 2c; the body adds E(2j) to one
    /// sum and E(2j + 1) to a second (through temporaries or not), where every access of E goes through p (the array p started on, p = base + C) or d + p (the other array), steps p by two
    /// elements (where the scheduler put the step: the accesses behind it carry its correction, SchmdBreakDep 100e5fa0) and counts c down to 0; the one pass adds E(r) to a third sum when
    /// r &lt; n.  Back to one loop over the rest's own element E(r) with r as the index from 0.  Probes runs/low/claude/leafold/vr2.cpp vs3 (the rest of a vectorized dot product),
    /// vr3.cpp (sums the vectorizer does not take)</summary>
    public static Src sumsjoined(Src s) {
        var B = s.body;
        for (int i = 0; i + 1 < B.Count; i++) {
            if (RDGUARD.match(B[i]) is not { } gm) continue; string N = gm.g(1);
            int d = 1, e = i + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count || B[e] != "}") continue;
            int dol = Enumerable.Range(i + 1, e - i - 1).FirstOrDefault(q => B[q] == "do {", -1); if (dol < 0) continue;
            // in front of the loop, in any order: the differences, the pointer's start, the count, the rest's index
            var diffs = new Dictionary<string, (string X, string Y)>(); string? P = null, bas = null, C = null, R = null, CN = null; long C0 = 0; bool badpre = false;
            for (int q = i + 1; q < dol; q++) {
                if (RJDIFF.match(B[q]) is { } dm) diffs[dm.g(1)] = (dm.g(2), dm.g(3));
                else if (P is null && RJPINIT.match(B[q]) is { } pm) { P = pm.g(1); bas = pm.g(2); C0 = long.Parse(pm.g(3)); }
                else if (C is null && RJCNT.match(B[q]) is { } cm) { C = cm.g(1); CN = cm.g(2); }
                else if (R is null && RJREST.match(B[q]) is { } rm) { R = rm.g(1); if ((on(rm[2]) ? rm.g(2) : rm.g(3)) != C) badpre = true; }
                else badpre = true;
            }
            if (badpre || P is null || C is null || R is null || bas is null || diffs.Values.Any(q => q.Y != bas)) continue;
            // the count's limit may stand in a variable set once in front (`v5 = (s8)a2`)
            string once(string x) => RDTOK.sub(m => Enumerable.Range(0, i).Where(q => RDSET.match(B[q]) is { } qm && qm.g(1) == m.g(0)).ToList() is { Count: 1 } one && Enumerable.Range(0, B.Count).Count(q => RDSET.match(B[q]) is { } qm2 && qm2.g(1) == m.g(0)) == 1 ? "(" + RDSET.match(B[one[0]])!.g(2) + ")" : m.g(0), x);
            if (bare(once(CN!)) != bare(once(N)) && bare(CN!) != bare(N)) continue;
            // the body: sum lines and temporaries, the pointer's step anywhere, the count's step, the end
            int b0 = dol + 1, de = Enumerable.Range(b0, e - b0).FirstOrDefault(q => B[q].StartsWith("} while"), -1);
            if (de < 0 || RJCEND.match(B[de]) is not { } ce || ce.g(1) != C || de + 1 != e || RJCSTEP.match(B[de - 1]) is not { } cs || cs.g(1) != C) continue;
            var steps = Enumerable.Range(b0, de - 1 - b0).Where(q => RJPSTEP.match(B[q]) is { } pq && pq.g(1) == P).ToList(); if (steps.Count != 1) continue;
            int pst = steps[0]; long step = long.Parse(RJPSTEP.match(B[pst])!.g(2));
            // behind the step an access through p reads offset + step of the pass's p in front of it
            var PO = re.compile($@"\(s8\){P}(?: \+ (-?\d+)i64)?\)");
            string fixoff(string l) => PO.sub(m => { long o = (on(m[1]) ? long.Parse(m.g(1)) : 0) + step; return o == 0 ? $"(s8){P})" : $"(s8){P} + {o}i64)"; }, l);
            var body = new List<string>(); for (int q = b0; q < de - 1; q++) if (q != pst) body.Add(q > pst ? fixoff(B[q]) : B[q]);
            var tmp = new Dictionary<string, string>(); var acc = new List<(string S, string E)>(); bool bad = false;
            foreach (var l0 in body) {
                string l = l0;
                foreach (var (tv, te) in tmp) l = word(tv).sub(_ => "(" + te + ")", l);
                if (RJACC.match(l) is { } am) { acc.Add((am.g(1), on(am[2]) ? am.g(2) : am.g(3))); }
                else if (RJTMP.match(l) is { } tm && !word(tm.g(1)).Has(tm.g(2))) tmp[tm.g(1)] = tm.g(2);
                else { bad = true; break; }
            }
            if (bad || acc.Count != 2 || acc[0].S == acc[1].S) continue;
            // every temporary was read by the sums only
            if (tmp.Keys.Any(tv => Enumerable.Range(0, B.Count).Where(q => q < b0 || q >= de).Any(q => word(tv).Has(B[q])))) continue;
            // the one pass: E(r) into a third sum
            if (e + 3 >= B.Count || !B[e + 1].StartsWith($"if ((s8){R} < ") || B[e + 3] != "}" || RDSET.match(B[e + 2]) is not { } r3) continue;
            string S3 = r3.g(1), E3 = r3.g(2);
            if (RDLEAD.match(E3) is { } e3z && E3.StartsWith(e3z.g(1) + "(") && pclose(E3, e3z.g(1).Length) == E3.Length - 1) E3 = E3[e3z.g(1).Length..];
            if (re.match(@"^\(?(?:\((?:s|u)[1248]\))?0(?:u?i64)? \+ (.+?)\)?$", E3) is { } z3 && (E3[0] != '(' || pclose(E3, 0) == E3.Length - 1)) E3 = z3.g(1);       // the third sum's start 0 added to its element
            if (RDLEAD.match(E3) is { } e3c && E3.StartsWith(e3c.g(1) + "(") && pclose(E3, e3c.g(1).Length) == E3.Length - 1) E3 = E3[e3c.g(1).Length..];     // the third sum's own cast
            var AX = re.compile($@"\*\((\w+)\*\)\(\(s8\)(\w+) \+ \(s8\){R} \* (\d+)\)");
            long SZ = -1; bool okx = true;
            string at(string e3, long j) => AX.sub(m => {
                long sz = long.Parse(m.g(3)); if (SZ < 0) SZ = sz; if (sz != SZ) okx = false;
                long off = j * sz - C0; string o = off == 0 ? "" : $" + {off}i64";
                string X = m.g(2);
                if (X == bas) return off == 0 ? $"*({m.g(1)}*)(s8){P}" : $"*({m.g(1)}*)((s8){P}{o})";
                var dv = diffs.FirstOrDefault(q => q.Value.X == X).Key; if (dv is null) { okx = false; return m.g(0); }
                return $"*({m.g(1)}*)((s8){dv} + (s8){P}{o})";
            }, e3);
            string x0 = at(E3, 0), x1 = at(E3, 1);
            if (!okx || SZ <= 0 || step != 2 * SZ || !AX.Has(E3)) continue;
            // the two copies: the same expression for the elements 2j and 2j + 1, in either sum; compared as sums of terms with parentheses opened (the temporaries were put in as groups)
            // a value alone in parentheses needs none: a load put in for a temporary, `(E(v))` from `((s8)v)`
            string nx(string x) {
                x = sp(kw(s, x));
                for (string y = ""; y != x;) { y = x; x = re.sub(@"\((E\(v\d+\)|\(s8\)v\d+)\)", m => m.g(1), x); x = re.sub(@"\((\*\(\w+\*\)\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))\)", m => m.g(1), x); }
                return string.Join("+", nterms(x) ?? new List<string> { x });
            }
            int which = nx(acc[0].E) == nx(x0) && nx(acc[1].E) == nx(x1) ? 0 : nx(acc[1].E) == nx(x0) && nx(acc[0].E) == nx(x1) ? 1 : -1;
            if (which < 0) { if (WHY) Console.Error.WriteLine($"sums joined refused: {nx(acc[0].E)} | {nx(x0)} | {nx(acc[1].E)} | {nx(x1)}"); continue; }
            string S1 = acc[which].S, S2 = acc[1 - which].S; if (S3 == S1 || S3 == S2) continue;
            static bool zero(string x) => bare(x).TrimEnd('i', '6', '4', 'u').TrimEnd('u') == "0";
            bool zeroed(string v) { var D0 = Enumerable.Range(0, B.Count).Where(q => RDSET.match(B[q]) is { } qm && qm.g(1) == v).ToList(); var outside = D0.Where(q => q < i || q > e + 3).ToList(); return outside.Count == 1 && outside[0] < i && zero(RDSET.match(B[outside[0]])!.g(2)); }
            if (!zeroed(S1) && !zeroed(S2) || !zeroed(S2) || !zeroed(S3) || !zeroed(R)) continue;
            var w1 = word(S1); var w2 = word(S2); var w3 = word(S3);
            int meet = Enumerable.Range(e + 4, B.Count - e - 4).FirstOrDefault(q => w1.Has(B[q]) || w2.Has(B[q]) || w3.Has(B[q]), -1); if (meet < 0) continue;
            string ml = B[meet]; string head = ml.StartsWith("return ") ? "return " : RDSET.match(ml) is { } mm ? mm.g(1) + " = " : ""; if (head == "" || !ml.EndsWith(";")) continue;
            string X2 = ml[head.Length..^1]; string rest = bare(X2).Replace("+", ""); foreach (var v in new[] { S1, S2, S3 }) { int at0 = rest.IndexOf(v, StringComparison.Ordinal); if (at0 < 0) { rest = "!"; break; } rest = rest.Remove(at0, v.Length); }
            if (rest.Trim('(', ')') != "" || new[] { S1, S2, S3 }.Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(q => q != meet && word(v).Has(B[q])))) continue;
            var gone = new List<string> { P, C }; gone.AddRange(diffs.Keys);
            if (gone.Append(R).Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(q => word(v).Has(B[q])) || Enumerable.Range(0, i).Any(q => word(v).Has(B[q]) && !(RDSET.match(B[q]) is { } qm && qm.g(1) == v)))) continue;
            if (new[] { S1, S2, S3 }.Any(v => Enumerable.Range(0, i).Any(q => word(v).Has(B[q]) && !(RDSET.match(B[q]) is { } qm && qm.g(1) == v && !word(v).Has(qm.g(2)))))) continue;
            string lead = RDLEAD.match(X2) is { } ld ? ld.g(1) : "";
            var o = s.copy(); var L = o.body; for (int q = i; q <= e + 3; q++) L[q] = "";
            // the compiler's copy of the first test (LgZtripTest1 100496c0) may already enclose the block: `if (0 < n) { .. }` around it asks the same, and a second guard is none of the source's
            int g0 = -1; for (int q = i - 1, dq = 0; q >= 0; q--) { if (B[q] == "}" || B[q].StartsWith("} ")) dq++; if (B[q].EndsWith("{")) { if (dq == 0) { g0 = q; break; } dq--; } }
            bool guarded = g0 >= 0 && re.match(@"^if \(0 < (.+)\) \{$", B[g0]) is { } gg && bare(gg.g(1)) == bare(N);
            // the element's address reads the index with a sign, `(s8)r`: the source's index had one; r is declared so (the rest's own `r = c * 2` made it unsigned)
            bool signedix = E3.Contains($"(s8){R}");
            string loop = $"do {{\n{S1} = {S1} + {E3};\n{R} = {R} + 1i64;\n}} while ({(signedix ? "" : "(s8)")}{R} < {N});";
            L[i] = guarded ? loop : $"if (0 < {N}) {{\n{loop}\n}}";
            L[meet] = head + lead + S1 + ";";
            var drop = new List<string> { S2, S3 }; drop.AddRange(gone); drop.AddRange(tmp.Keys);
            foreach (var v in drop.Distinct()) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int q = 0; q < L.Count; q++) if (RDSET.match(L[q]) is { } dm2 && dm2.g(1) == v) L[q] = ""; }
            if (signedix) { o.decl = new(o.decl.Select(x => re.compile($@"^\s*(?:u8|P) {R};$").Has(x) ? re.compile($@"(?:u8|P) {R};").sub($"s8 {R};", x) : x)); for (int q = 0; q < L.Count; q++) if (RDSET.match(L[q]) is { } zq && zq.g(1) == R && zero(zq.g(2))) L[q] = $"{R} = 0i64;"; }
            if (WHY) Console.Error.WriteLine($"sums joined {S1} {E3}");
            o.body = new(L.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sumsjoined(o);
        }
        return s;
    }

}
