using System; using System.Linq; using System.Collections.Generic;

/// <summary>rcloop: the fixed form of an unrolled sum.  LurDetermineReductionUnrollAmount 101a0240 (ch11b 11.222) gives a sum loop with a known count above the complete limit the first
/// of 4, 3, 2 copies that divides the count; LurUnrollDoFixedAmount 10173b60 (11.274) writes the K copies into one body that steps the counter by K, and LurUnrollReduction 1016ff90 with
/// LurRenameReductions 101ac130 (11.281, fixed form) gives every copy but the first a sum of its own, set to 0 at the end of the pad, and adds them to the first one behind the loop
/// (LurFinalReductionCode 101b1120): `s = 0; w = 0; i = 0; do { s += e(i); w += e(i + 1); i += 2; } while (i &lt; N); .. s + w`.  A pointer the loop steps (LoptStrengthReduce 1015e900) steps by
/// K elements, copy j reads it j elements further on.  Back to one loop over e(i) that steps the counter by 1 and the pointer by one element.  Probe runs/low/claude/leafold/ur2.cpp u14</summary>
public static partial class rcloop {
    static readonly Rx FXEND = re.compile(@"^\} while \((v\d+) < (\d+)\);$"), FXIST = re.compile(@"^(v\d+) = \1 \+ ([234]);$"), FXPST = re.compile(@"^(\w+) = \(P\)\(\(s8\)\1 \+ (\d+)i64\);$"),
        FXACC = re.compile(@"^(v\d+) = \1 \+ (.+);$"), FXSET = re.compile(@"^(v\d+) = (.+);$");

    /// <summary>a loop around the statement at k (a `do`, `while` or `for` block): a pointer or value the inner loop steps goes on over the passes of the outer one unless it is set anew
    /// inside it, which the rules below must see (review 15, finding 1: the inner loop read the same first row in every outer pass).
    /// The index of the nearest loop header around k, -1 when there is none.  A value set anew inside that loop in front of the inner one starts again in every outer pass and is safe</summary>
    static int around(Lst<string> B, int k) {
        for (int q = k - 1, d = 0; q >= 0; q--) {
            if (B[q] == "}" || B[q].StartsWith("} ")) d++;
            if (B[q].EndsWith("{")) { if (d == 0) { if (B[q] == "do {" || B[q].StartsWith("while (") || B[q].StartsWith("for (")) return q; } else d--; }
        }
        return -1;
    }

    public static Src sumsfixed(Src s) {
        var B = s.body;
        for (int d0 = 0; d0 < B.Count; d0++) {
            if (B[d0] != "do {") continue;
            int depth = 1, e = d0 + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) depth++; if (B[e] == "}" || B[e].StartsWith("} ")) { depth--; if (depth == 0) break; } }
            if (e >= B.Count || FXEND.match(B[e]) is not { } em) continue;
            int outer = around(B, d0);
            string I = em.g(1); long N = long.Parse(em.g(2));
            var body = Enumerable.Range(d0 + 1, e - d0 - 1).ToList();
            var ist = body.Where(q => FXIST.match(B[q]) is { } im && im.g(1) == I).ToList(); if (ist.Count != 1) continue;
            int ik = ist[0]; long K = long.Parse(FXIST.match(B[ik])!.g(2)); if (N % K != 0) continue;
            // at most one stepped pointer, stepped by K elements
            var pst = body.Where(q => FXPST.match(B[q]) is not null).ToList(); if (pst.Count > 1) continue;
            string? P = pst.Count == 1 ? FXPST.match(B[pst[0]])!.g(1) : null; long pstep = pst.Count == 1 ? long.Parse(FXPST.match(B[pst[0]])!.g(2)) : 0;
            if (P is not null && pstep % K != 0) continue; long SZ = P is null ? 0 : pstep / K;
            // inside a loop the counter must start anew in it; a pointer that goes on over the outer passes keeps its step (only a parameter that starts anew could become `a[i]`)
            bool fresh(string v) => Enumerable.Range(outer + 1, d0 - outer - 1).Any(q => B[q].StartsWith(v + " = "));
            if (outer >= 0 && !fresh(I)) continue;
            // the lines behind a step read the stepped value: the access through p corrected by the step, the counter as i - K
            var PO = P is null ? null : re.compile($@"\(s8\){P}(?: \+ (-?\d+)i64)?\)");
            string fix(string l, int q) {
                if (P is not null && q > pst[0]) l = PO!.sub(m => { long o = (on(m[1]) ? long.Parse(m.g(1)) : 0) + pstep; return o == 0 ? $"(s8){P})" : $"(s8){P} + {o}i64)"; }, l);
                if (q > ik) l = word(I).sub(_ => $"({I} - {K})", l);
                return l;
            }
            var tmp = new Dictionary<string, string>(); var acc = new List<(string S, string E)>(); bool bad = false;
            foreach (int q in body) {
                if (q == ik || P is not null && q == pst[0]) continue;
                string l = fix(B[q], q);
                foreach (var (tv, te) in tmp) l = word(tv).sub(_ => "(" + te + ")", l);
                if (FXACC.match(l) is { } am && !tmp.ContainsKey(am.g(1))) acc.Add((am.g(1), am.g(2)));
                else if (FXSET.match(l) is { } tm && !word(tm.g(1)).Has(tm.g(2))) tmp[tm.g(1)] = tm.g(2);
                else { bad = true; break; }
            }
            if (bad || acc.Count != K || acc.Select(a => a.S).Distinct().Count() != K || acc.Any(a => a.S == I || a.S == P)) continue;
            if (tmp.Keys.Any(tv => Enumerable.Range(0, B.Count).Where(q => q <= d0 || q >= e).Any(q => word(tv).Has(B[q])))) continue;
            // the element of copy j: the one of copy 0 with the counter j further and the pointer j elements further
            var PA = P is null ? null : re.compile($@"\*\((\w+)\*\)(?:\(s8\){P}\b|\(\(s8\){P}(?: \+ (-?\d+)i64)\))");
            string shift(string x, long j) {
                if (j == 0) return x;
                x = word(I).sub(_ => $"({I} + {j})", x);
                if (P is not null) x = PA!.sub(m => { long o = (on(m[2]) ? long.Parse(m.g(2)) : 0) + j * SZ; return o == 0 ? $"*({m.g(1)}*)(s8){P}" : $"*({m.g(1)}*)((s8){P} + {o}i64)"; }, x);
                return x;
            }
            string nx(string x) {
                x = sp(kw(s, x));
                for (string y = ""; y != x;) { y = x; x = re.sub(@"\((E\(v\d+\)|\(s8\)v\d+|v\d+)\)", m => m.g(1), x); x = re.sub(@"\((\*\(\w+\*\)\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))\)", m => m.g(1), x); }
                return string.Join("+", nterms(x) ?? new List<string> { x });
            }
            // which sum is copy 0, and the order of the others
            int first = -1; var order = new int[K];
            for (int c = 0; c < K && first < 0; c++) {
                var used = new HashSet<int> { c }; bool all = true; order[0] = c;
                for (long j = 1; j < K && all; j++) {
                    int hit = Enumerable.Range(0, (int)K).FirstOrDefault(x => !used.Contains(x) && nx(acc[x].E) == nx(shift(acc[c].E, j)), -1);
                    if (hit < 0) all = false; else { used.Add(hit); order[j] = hit; }
                }
                if (all) first = c;
            }
            if (first < 0) { if (WHY) Console.Error.WriteLine($"sums fixed refused: {string.Join(" | ", acc.Select(a => nx(a.E)))}"); continue; }
            string S0 = acc[first].S; var others = acc.Select(a => a.S).Where(v => v != S0).ToList();
            // every sum and the counter start at 0 in front of the loop and nowhere else; the sums meet once behind it
            static bool zero(string x) => bare(x).TrimEnd('i', '6', '4', 'u').TrimEnd('u') == "0";
            bool zeroed(string v) { var D = Enumerable.Range(0, B.Count).Where(q => FXSET.match(B[q]) is { } qm && qm.g(1) == v).ToList(); var outside = D.Where(q => q < d0 || q > e).ToList(); return outside.Count == 1 && outside[0] < d0 && zero(FXSET.match(B[outside[0]])!.g(2)); }
            if (!acc.All(a => zeroed(a.S)) || !zeroed(I)) continue;
            int meet = Enumerable.Range(e + 1, B.Count - e - 1).FirstOrDefault(q => acc.Any(a => word(a.S).Has(B[q])), -1); if (meet < 0) continue;
            string ml = B[meet]; string head = ml.StartsWith("return ") ? "return " : FXSET.match(ml) is { } mm ? mm.g(1) + " = " : ""; if (head == "" || !ml.EndsWith(";")) continue;
            string X = ml[head.Length..^1]; string rest = bare(X).Replace("+", ""); foreach (var v in acc.Select(a => a.S)) { int at0 = rest.IndexOf(v, StringComparison.Ordinal); if (at0 < 0) { rest = "!"; break; } rest = rest.Remove(at0, v.Length); }
            if (rest.Trim('(', ')') != "" || acc.Any(a => Enumerable.Range(e + 1, B.Count - e - 1).Any(q => q != meet && word(a.S).Has(B[q])))) continue;
            if (Enumerable.Range(e + 1, B.Count - e - 1).Any(q => word(I).Has(B[q]))) continue;        // the counter's last value is read behind the loop: K steps there
            string lead = RDLEAD.match(X) is { } ld ? ld.g(1) : "";
            var o = s.copy(); var L = o.body;
            for (int q = d0 + 1; q < e; q++) L[q] = "";
            // a parameter the loop steps and nothing reads behind it was the base of `p[i]`: LoptStrengthReduce 1015e900 made the stepped pointer of the index's product, so the access goes
            // back to base + i * size and the step goes (the counter started at 0)
            string E0 = acc[first].E; bool indexed = false;
            if (P is not null && re.match(@"^a\d+$", P) is not null && outer < 0 && !Enumerable.Range(e + 1, B.Count - e - 1).Any(q => word(P).Has(B[q])) && zero(FXSET.match(B[Enumerable.Range(0, d0).Last(q => FXSET.match(B[q]) is { } zq && zq.g(1) == I)])!.g(2))) {
                E0 = PA!.sub(m => { long off = on(m[2]) ? long.Parse(m.g(2)) : 0; return $"*({m.g(1)}*)((s8){P} + (s8){I} * {SZ}" + (off == 0 ? "" : $" + {off}i64") + ")"; }, E0);
                indexed = true;
            }
            L[d0 + 1] = $"{S0} = {S0} + {E0};" + (P is null || indexed ? "" : $"\n{P} = (P)((s8){P} + {SZ}i64);") + $"\n{I} = {I} + 1;";
            L[meet] = head + lead + S0 + ";";
            // the loop was unrolled, so it had the copied first test in front (LurClassifyLoop 10088700 rule 4: a loop without flag 2, a `do` loop, gets class 0xf and is never
            // unrolled); with constant ends the test was decided and left no trace: the source's loop tested at the top
            L[d0] = $"while ({I} < {N}) {{"; L[e] = "}";
            foreach (var v in others.Concat(tmp.Keys).Distinct()) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int q = 0; q < L.Count; q++) if (FXSET.match(L[q]) is { } dm && dm.g(1) == v) L[q] = ""; }
            if (WHY) Console.Error.WriteLine($"sums fixed {S0} x{K} {acc[first].E}");
            o.body = new(L.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sumsfixed(o);
        }
        return sumsfixeddown(s);
    }

    static readonly Rx FDEND = re.compile(@"^\} while \((?:\(s8\))?(v\d+) != (?:\(u8\))?0u?i64\);$"), FDCST = re.compile(@"^(v\d+) = (?:\1 - 1ui64|\(P\)\(\(s8\)\1 - 1i64\));$"),
        FDIV = re.compile(@"^(\w+) = (?:\(P\)\(\(s8\)\1 \+ (-?\d+)i64\)|\1 \+ (-?\d+)(?:u?i64)?);$"), FDACC = re.compile(@"^(v\d+) = (?:\1 \+ (.+)|\((?:P|s8|u8)\)\(\((?:s8|u8)\)\1 \+ (.+)\));$"),
        FDNUM = re.compile(@"^(?:\((?:P|s8|u8|s4|u4)\))*\(?(\d+)u?i?6?4?\)?$");

    /// <summary>The fixed form counted down: with a known count LoptCountedLoop 10157900 (11.154) replaces the counter by a count c = N / K that goes down to 0, and LoptStrengthReduce 1015e900
    /// has made every value of the counter a variable of its own that steps by K times its step (a pointer p by K elements, `k + i` by K).  Copy j reads each of them j steps further on.  Back
    /// to one loop `i = 0; while (i &lt; N) { s += e(i); i++; }` with every stepped value written as its start plus i times its step.  Probe runs/low/claude/leafold/ur3.cpp w14, w12</summary>
    public static Src sumsfixeddown(Src s) {
        var B = s.body;
        for (int d0 = 0; d0 < B.Count; d0++) {
            if (B[d0] != "do {") continue;
            int depth = 1, e = d0 + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) depth++; if (B[e] == "}" || B[e].StartsWith("} ")) { depth--; if (depth == 0) break; } }
            if (e >= B.Count || FDEND.match(B[e]) is not { } em) continue;
            int outer = around(B, d0);
            string C = em.g(1);
            if (FDCST.match(B[e - 1]) is not { } cm || cm.g(1) != C) continue;
            // the count's start: one constant in front of the loop
            var cdef = Enumerable.Range(0, B.Count).Where(q => FXSET.match(B[q]) is { } qm && qm.g(1) == C).ToList(); if (cdef.Count != 2 || cdef[0] >= d0) continue;      // the start and the step
            if (FDNUM.match(FXSET.match(B[cdef[0]])!.g(2)) is not { } nm) continue; long M = long.Parse(nm.g(1));
            var body = Enumerable.Range(d0 + 1, e - 2 - d0).ToList();
            // the stepped values: one step each in the body, one start in front
            var steps = new Dictionary<string, (int at, long by)>();
            foreach (int q in body) if (FDIV.match(B[q]) is { } im) { string X = im.g(1); long by = long.Parse(on(im[2]) ? im.g(2) : im.g(3)); if (steps.ContainsKey(X)) { steps[X] = (-1, 0); } else steps[X] = (q, by); }
            if (steps.Count == 0 || steps.Values.Any(v => v.at < 0)) continue;
            var start = new Dictionary<string, string>(); bool badiv = false;
            foreach (var X in steps.Keys) {
                var D = Enumerable.Range(0, B.Count).Where(q => FXSET.match(B[q]) is { } qm && qm.g(1) == X).ToList();
                if (re.match(@"^a\d+$", X) is not null) { if (B.Count(l => l.StartsWith(X + " = ")) != 1) badiv = true; start[X] = X; continue; }        // a parameter: it starts with itself, its step is its only write
                if (D.Count != 2 || D[0] >= d0) { badiv = true; continue; }
                start[X] = FXSET.match(B[D[0]])!.g(2);
            }
            if (badiv) continue;
            // inside a loop every stepped value and the count start anew in it, in front of the inner loop
            if (outer >= 0 && steps.Keys.Append(C).Any(X => !Enumerable.Range(outer + 1, d0 - outer - 1).Any(q => B[q].StartsWith(X + " = ")))) continue;
            // the lines of the body with every read of a stepped value at its value at the start of the pass
            string fix(string l, int q) {
                foreach (var (X, (at, by)) in steps) {
                    if (q <= at) continue;
                    string Xm = "QQ_" + X;      // a mark keeps what is moved from being moved again (review 15: an access at offset 0 behind the step)
                    l = re.compile($@"\*\((\w+)\*\)\(s8\){X}\b").sub(m => $"*({m.g(1)}*)((s8){Xm} + {by}i64)", l);
                    l = re.compile($@"\(s8\){X}(?: \+ (-?\d+)i64)?\)").sub(m => { long o = (on(m[1]) ? long.Parse(m.g(1)) : 0) + by; return o == 0 ? $"(s8){Xm})" : $"(s8){Xm} + {o}i64)"; }, l);
                    l = re.compile($@"\(s8\){X}\b").sub(_ => $"((s8){Xm} + {by}i64)", l);
                    l = l.Replace(Xm, X);
                }
                return l;
            }
            var tmp = new Dictionary<string, string>(); var acc = new List<(string S, string E)>(); bool bad = false;
            foreach (int q in body) {
                if (steps.Values.Any(v => v.at == q)) continue;
                string l = fix(B[q], q);
                foreach (var (tv, te) in tmp) l = word(tv).sub(_ => "(" + te + ")", l);
                if (FDACC.match(l) is { } am && !tmp.ContainsKey(am.g(1))) {
                    string ex = on(am[2]) ? am.g(2) : am.g(3);
                    // the value made as wide as the sum: `(u8)(e)` of an 8-byte sum is e (the cast only reinterprets)
                    if (re.match(@"^\((?:u8|s8|P)\)\(", ex) is not null && pclose(ex, ex.IndexOf(')') + 1) == ex.Length - 1) ex = ex[(ex.IndexOf(')') + 1)..];
                    else if (re.match(@"^\((?:u8|s8|P)\)v\d+$", ex) is not null) ex = ex[(ex.IndexOf(')') + 1)..];
                    acc.Add((am.g(1), ex));
                }
                else if (FXSET.match(l) is { } tm && !word(tm.g(1)).Has(tm.g(2))) tmp[tm.g(1)] = tm.g(2);
                else { bad = true; break; }
            }
            long K = acc.Count;
            if (bad || K < 2 || K > 4 || acc.Select(a => a.S).Distinct().Count() != K || acc.Any(a => steps.ContainsKey(a.S) || a.S == C)) continue;
            // a read of a stepped value that is no access through it must be a whole-number value read as `(s8)X` or X; reads after its step were put back to the pass's start above
            if (steps.Values.Any(v => v.by % K != 0)) continue;
            if (tmp.Keys.Any(tv => Enumerable.Range(0, B.Count).Where(q => q <= d0 || q >= e).Any(q => word(tv).Has(B[q])))) continue;
            if (steps.Keys.Append(C).Any(X => Enumerable.Range(e + 1, B.Count - e - 1).Any(q => word(X).Has(B[q])))) continue;      // read behind the loop
            // read in front of the loop other than in its own start (it and its declaration go below: review 15, by reading)
            if (steps.Keys.Append(C).Any(X => Enumerable.Range(0, d0).Any(q => word(X).Has(B[q]) && !(FXSET.match(B[q]) is { } qm && qm.g(1) == X) && !B[q].StartsWith(X + " = ")))) continue;
            // every read of a stepped value in a form the shift below moves: a bare read would pass the comparison of the copies unmoved (review 15, finding 3)
            if (acc.Any(a => steps.Keys.Any(X => word(X).Has(re.compile($@"\*\(\w+\*\)\(s8\){X}\b|\(\(s8\){X}(?: \+ -?\d+i64)?\)|\(s8\){X}\b").sub(_ => "", a.E))))) continue;
            // copy j: every stepped value j steps further on
            // one pass per value, a mark keeps what is done from being moved again: `*(T*)(s8)x`, an access `((s8)x + o)`, any other read `(s8)x`
            string shift(string x, long j) {
                if (j == 0) return x;
                foreach (var (X, (_, by)) in steps) {
                    long d = by / K * j; string Xm = "#" + X;
                    x = re.compile($@"\*\((\w+)\*\)\(s8\){X}\b").sub(m => $"*({m.g(1)}*)((s8){Xm} + {d}i64)", x);
                    x = re.compile($@"\(\(s8\){X}(?: \+ (-?\d+)i64)?\)").sub(m => { long o = (on(m[1]) ? long.Parse(m.g(1)) : 0) + d; return o == 0 ? $"((s8){Xm})" : $"((s8){Xm} + {o}i64)"; }, x);
                    x = re.compile($@"\(s8\){X}\b").sub(_ => $"((s8){Xm} + {d}i64)", x);
                    x = x.Replace(Xm, X);
                }
                return x;
            }
            string nx(string x) {
                x = sp(kw(s, x));
                for (string y = ""; y != x;) { y = x; x = re.sub(@"\((E\(v\d+\)|\(s8\)v\d+|v\d+|a\d+)\)", m => m.g(1), x); x = re.sub(@"\((\*\(\w+\*\)\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))\)", m => m.g(1), x); x = re.sub(@"\((\*\(\w+\*\)(?:\(s8\)|E)\w+)\)", m => m.g(1), x); x = re.sub(@"\((\*\(\w+\*\)E\(\w+\))\)", m => m.g(1), x); }
                return string.Join("+", nterms(x) ?? new List<string> { x });
            }
            int first = -1; var order = new int[K];
            for (int c = 0; c < K && first < 0; c++) {
                var used = new HashSet<int> { c }; bool all = true; order[0] = c;
                for (long j = 1; j < K && all; j++) {
                    int hit = Enumerable.Range(0, (int)K).FirstOrDefault(x => !used.Contains(x) && nx(acc[x].E) == nx(shift(acc[c].E, j)), -1);
                    if (hit < 0) all = false; else { used.Add(hit); order[j] = hit; }
                }
                if (all) first = c;
            }
            if (first < 0) { if (WHY) Console.Error.WriteLine($"sums fixed down refused: {string.Join(" | ", acc.Select(a => nx(a.E)))} || {nx(shift(acc[0].E, 1))}"); continue; }
            string S0 = acc[first].S; var others = acc.Select(a => a.S).Where(v => v != S0).ToList();
            static bool zero(string x) => bare(x).TrimEnd('i', '6', '4', 'u').TrimEnd('u') == "0";
            bool zeroed(string v) { var D = Enumerable.Range(0, B.Count).Where(q => FXSET.match(B[q]) is { } qm && qm.g(1) == v).ToList(); var outside = D.Where(q => q < d0 || q > e).ToList(); return outside.Count == 1 && outside[0] < d0 && zero(FXSET.match(B[outside[0]])!.g(2)); }
            if (!acc.All(a => zeroed(a.S))) continue;
            int meet = Enumerable.Range(e + 1, B.Count - e - 1).FirstOrDefault(q => acc.Any(a => word(a.S).Has(B[q])), -1); if (meet < 0) continue;
            string ml = B[meet]; string head = ml.StartsWith("return ") ? "return " : FXSET.match(ml) is { } mm ? mm.g(1) + " = " : ""; if (head == "" || !ml.EndsWith(";")) continue;
            string X2 = ml[head.Length..^1]; string rest = bare(X2).Replace("+", ""); foreach (var v in acc.Select(a => a.S)) { int at0 = rest.IndexOf(v, StringComparison.Ordinal); if (at0 < 0) { rest = "!"; break; } rest = rest.Remove(at0, v.Length); }
            if (rest.Trim('(', ')') != "" || acc.Any(a => Enumerable.Range(e + 1, B.Count - e - 1).Any(q => q != meet && word(a.S).Has(B[q])))) continue;
            // the element with the index: each stepped value as its start plus i times its step per element
            string ix = s.@new(); string E0 = acc[first].E; var keptstart = new HashSet<string>();
            foreach (var (X, (_, by)) in steps) {
                // a mark keeps the start (which may be the parameter itself) from being replaced again
                // a start that calls or loads stays in front of the loop, and the variable, no longer stepped, holds it (review 15, finding 2: the call ran in every pass)
                bool keep = re.search(@"FUN_|\*\(\w+ ?\*\)", start[X]) is not null; if (keep) keptstart.Add(X);
                long d = by / K; string st = (keep ? X : re.sub(@"^\(P\)", "", start[X])).Replace(X, "QQ_" + X); string st8 = re.match(@"^(?:QQ_)?[av]\d+$", st) is not null ? $"(s8){st}" : $"(s8)({st})";
                string times = d == 1 ? "" : $" * {d}";
                E0 = re.compile($@"\*\((\w+)\*\)\(s8\){X}\b").sub(m => $"*({m.g(1)}*)({st8} + (s8){ix}{times})", E0);
                E0 = re.compile($@"\(\(s8\){X}(?: \+ (-?\d+)i64)?\)").sub(m => $"({st8} + (s8){ix}{times}" + (on(m[1]) ? $" + {m.g(1)}i64" : "") + ")", E0);
                E0 = re.compile($@"\(s8\){X}\b").sub(_ => $"({st8} + (s8){ix}{times})", E0);
                E0 = word(X).sub(_ => $"({st} + {ix}{times})", E0);
                E0 = E0.Replace("QQ_" + X, X);
            }
            string lead = RDLEAD.match(X2) is { } ld ? ld.g(1) : "";
            var o = s.copy(); var L = o.body;
            for (int q = d0; q <= e; q++) L[q] = "";
            L[d0] = $"{ix} = 0;\nwhile ({ix} < {M * K}) {{\n{S0} = {S0} + {E0};\n{ix} = {ix} + 1;\n}}";
            L[meet] = head + lead + S0 + ";";
            o.decl = new(o.decl.Append($"    s4 {ix};"));
            foreach (var v in others.Concat(tmp.Keys).Concat(steps.Keys.Where(X => re.match(@"^a\d+$", X) is null && !keptstart.Contains(X))).Append(C).Distinct()) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int q = 0; q < L.Count; q++) if (FXSET.match(L[q]) is { } dm && dm.g(1) == v) L[q] = ""; }
            if (WHY) Console.Error.WriteLine($"sums fixed down {S0} x{K} {E0}");
            o.body = new(L.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sumsfixeddown(o);
        }
        return sumsmodconst(s);
    }

    static readonly Rx MCEND = re.compile(@"^\} while \((?:\(s8\))?(v\d+) < (\d+)(?:i64)?\);$"), MCREST = re.compile(@"^if \((?:\(s8\))?(v\d+) < (\d+)(?:i64)?\) \{$"),
        MCIST = re.compile(@"^(v\d+) = (?:\(P\)\(\(s8\)\1 \+ 2i64\)|\1 \+ 2(?:i64)?);$");

    /// <summary>The modulo form of a sum of a known count that none of 4, 3, 2 divides: LurDetermineReductionUnrollAmount 101a0240 (11.222 rule 6) gives 2 copies, LurUnrollModuloDoLoop (11.273)
    /// writes the loop up to n - 1 and one pass more when i &lt; n, with a sum of its own for the second copy and one for the pass (LurRenameReductions 101ac130, LurFinalReductionCode 101b1120);
    /// with constant ends the guard `n >= 2` and the limit n - 1 are decided and folded.  Back to `while (i &lt; n) { s += (e(i)); i++; }`; the meet keeps its casts with the other sums as 0.
    /// Inside a loop every sum and the counter start anew in it; a sum read anywhere but at its start, in its copy and where they meet is refused (review 16).  Probe ur4.cpp m13</summary>
    /// <summary>sumsmodconst on the text as written; when it takes no loop, once more on a normalised copy, and only when it then takes one the copy is kept.  Normalised: compares of two constants
    /// decided (FgSimpleFoldCmps 100b31b0, 03.12: the compiler folds them at set-up, so the text means and compiles the same), code behind a `return` of the same block dropped, `s = e + s` of an
    /// integer sum written `s = s + e` (OptLeftWeightTree 100abf60 sorts the two the same way, 07.94), and a copy of the counter that only the rest test and the pass read replaced by the counter.
    /// These forms come from a loop whose packed part was taken back (rcfn.cs unroll: its counter then starts at a constant): probe runs/low/claude/leafold/ur2.cpp u9</summary>
    public static Src sumsmodconst(Src s) {
        var r = sumsmodconst0(s); if (!ReferenceEquals(r, s)) return r;
        var n = normmod(s); if (ReferenceEquals(n, s)) return s;
        var r2 = sumsmodconst0(n); return ReferenceEquals(r2, n) ? s : r2;
    }

    static readonly Rx CIF = re.compile(@"^if \((?:\(\w+\))?(-?\d+)(?:u?i64)? (<|<=|>|>=|==|!=) (?:\(\w+\))?(-?\d+)(?:u?i64)?\) \{$"),
        SUMLAST = re.compile(@"^(v\d+) = (.+) \+ \1;$"), ZTERM = re.compile(@"(?<=[\w)]) [-+] 0(?:u?i64)?(?=[);,]| [<>=!])"), CCOPY = re.compile(@"^(v\d+) = ((?:\(s8\))?v\d+);$");

    /// <summary>does x hold, outside parentheses, an operator that binds weaker than `+` (`k << x + s` is `k << (x + s)`: review 20)?</summary>
    static bool weak(string x) {
        int d = 0;
        for (int i = 0; i < x.Length; i++) {
            char c = x[i]; if (c == '(') d++; else if (c == ')') d--;
            else if (d == 0 && (c is '<' or '>' or '&' or '|' or '^' or '?' or '=' or '!' or ',')) return true;
        }
        return false;
    }

    internal static Src normmod(Src s) {
        var L = s.body.ToList(); bool changed = false;
        // the end of the block opened at line i: its `}` or its `} else {` (review 20: `} else {` counts as a close and an open)
        int close(int i) { int d = 1; for (int q = i + 1; q < L.Count; q++) { if (L[q] == "") continue; bool cl = L[q] == "}" || L[q].StartsWith("} "), op = L[q].EndsWith("{"); if (cl) { d--; if (d == 0) return q; } if (op) d++; } return -1; }
        // compares of two constants
        for (int i = 0; i < L.Count; i++) {
            if (CIF.match(L[i]) is not { } m) continue;
            int c = close(i); if (c < 0 || L[c] != "}" && L[c] != "} else {") continue;
            int c2 = c; if (L[c] == "} else {") { c2 = close(c); if (c2 < 0 || L[c2] != "}") continue; }
            long x = long.Parse(m.g(1)), y = long.Parse(m.g(3));
            bool t = m.g(2) switch { "<" => x < y, "<=" => x <= y, ">" => x > y, ">=" => x >= y, "==" => x == y, _ => x != y };
            if (Enumerable.Range(i + 1, c2 - i - 1).Any(q => L[q].EndsWith(":") || L[q].EndsWith(": ;"))) continue;
            // true: the first branch stays, the else goes; false: the else stays
            if (t) { L[i] = ""; for (int q = c; q <= c2; q++) L[q] = ""; if (c == c2) L[c] = ""; }
            else { for (int q = i; q <= c; q++) L[q] = ""; if (c2 != c) L[c2] = ""; }
            changed = true;
        }
        // code behind a return in the same block
        for (int i = 0; i < L.Count; i++) {
            if (!L[i].StartsWith("return ") && L[i] != "return;") continue;
            int d = 0; var dead = new List<int>(); bool ok = true;
            for (int q = i + 1; q < L.Count; q++) {
                if (L[q] == "") continue;
                if (d == 0 && (L[q] == "}" || L[q].StartsWith("} "))) break;
                if (L[q].EndsWith(":") || L[q].EndsWith(": ;") || L[q].Contains("goto ")) { ok = false; break; }
                if (L[q].StartsWith("} ") && L[q].EndsWith("{")) { } else if (L[q].EndsWith("{")) d++; else if (L[q] == "}") d--;
                dead.Add(q);
            }
            if (ok && dead.Count > 0 && d == 0) { foreach (var q in dead) L[q] = ""; changed = true; }
        }
        var L2 = L.Where(l => l != "").ToList();
        // a constant 0 added or taken away (the start of the rest, a constant once the packed part is gone): folded by the compiler as well (OptApplyIntArith 10061980, 07.12)
        for (int i = 0; i < L2.Count; i++) { var y = ZTERM.sub("", L2[i]); if (y != L2[i]) { L2[i] = y; changed = true; } }
        bool integer(string v) => s.decl.Any(x => re.match($@"^(?:s1|s2|s4|s8|u1|u2|u4|u8) {v};$", x.Strip()) is not null);
        // a sum written last
        for (int i = 0; i < L2.Count; i++)
            if (SUMLAST.match(L2[i]) is { } m && integer(m.g(1)) && !word(m.g(1)).Has(m.g(2)) && !weak(m.g(2))) { L2[i] = $"{m.g(1)} = {m.g(1)} + ({m.g(2)});"; changed = true; }
        // a copy of the counter behind a do loop, read only by the next test and its pass
        for (int i = 1; i + 3 < L2.Count; i++) {
            if (!L2[i - 1].StartsWith("} while (") || CCOPY.match(L2[i]) is not { } m) continue;
            string v = m.g(1); int c = -1; int d = 0;
            if (!L2[i + 1].StartsWith("if (") || !L2[i + 1].EndsWith("{")) continue;
            for (int q = i + 2; q < L2.Count; q++) { if (L2[q].EndsWith("{")) d++; if (L2[q] == "}") { if (d == 0) { c = q; break; } d--; } }
            if (c < 0) continue;
            if (Enumerable.Range(0, L2.Count).Any(q => (q < i || q > c) && word(v).Has(L2[q])) || L2.Count(l => l.StartsWith(v + " = ")) != 1) continue;
            // the counter itself is not changed up to the copy's last reader (review 21, nm2.cpp z4: `v8 = (s8)v1; if (..) { v1 = v1 * 5; b[v8] = v1; }`)
            string cv = re.match(@"v\d+", m.g(2).Replace("(s8)", ""))!.g();
            if (Enumerable.Range(i + 1, c - i).Any(q => L2[q].StartsWith(cv + " = ") || L2[q].Contains("&" + cv))) continue;
            for (int q = i + 1; q <= c; q++) L2[q] = word(v).sub(_ => m.g(2), L2[q]);
            L2[i] = ""; changed = true;
        }
        if (!changed) return s;
        var o = s.copy(); o.body = new(L2.Where(l => l != "")); return o;
    }

    static Src sumsmodconst0(Src s) {
        var B = s.body;
        for (int d0 = 0; d0 < B.Count; d0++) {
            if (B[d0] != "do {") continue;
            int depth = 1, e = d0 + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) depth++; if (B[e] == "}" || B[e].StartsWith("} ")) { depth--; if (depth == 0) break; } }
            if (e + 3 >= B.Count || MCEND.match(B[e]) is not { } em || MCREST.match(B[e + 1]) is not { } rm || B[e + 3] != "}") continue;
            string I = em.g(1); long N = long.Parse(rm.g(2));
            if (rm.g(1) != I || long.Parse(em.g(2)) != N - 1 || N < 3) continue;
            int outer = around(B, d0);
            // inside another loop this form came from a source that wrote the two sums itself (review 16: m9.cpp R1 to R6, m5.cpp Q3, m4.cpp P12 lost their matches): not taken
            if (outer >= 0) continue;
            var body = Enumerable.Range(d0 + 1, e - d0 - 1).ToList();
            var ist = body.Where(q => MCIST.match(B[q]) is { } im && im.g(1) == I).ToList(); if (ist.Count != 1) continue; int ik = ist[0];
            if (body.Any(q => q > ik && word(I).Has(B[q]))) continue;
            var tmp = new Dictionary<string, string>(); var acc = new List<(string S, string E)>(); bool bad = false;
            foreach (int q in body) {
                if (q == ik) continue;
                string l = B[q];
                foreach (var (tv, te) in tmp) l = word(tv).sub(_ => "(" + te + ")", l);
                if (FDACC.match(l) is { } am && !tmp.ContainsKey(am.g(1))) {
                    string ex = on(am[2]) ? am.g(2) : am.g(3);
                    if (re.match(@"^\((?:u8|s8|P)\)\(", ex) is not null && pclose(ex, ex.IndexOf(')') + 1) == ex.Length - 1) ex = ex[(ex.IndexOf(')') + 1)..];
                    acc.Add((am.g(1), ex));
                }
                else if (FXSET.match(l) is { } tm && !word(tm.g(1)).Has(tm.g(2))) tmp[tm.g(1)] = tm.g(2);
                else { bad = true; break; }
            }
            if (bad || acc.Count != 2 || acc[0].S == acc[1].S || acc.Any(a => a.S == I)) continue;
            if (tmp.Keys.Any(tv => Enumerable.Range(0, B.Count).Where(q => q <= d0 || q >= e).Any(q => word(tv).Has(B[q])))) continue;
            if (FXSET.match(B[e + 2]) is not { } r3) continue; string S3 = r3.g(1), E3 = r3.g(2);
            // the pass may add to a sum that already holds a value set once in front (the packed part of a vectorized loop in front of its rest: probe ur2.cpp u12): `r = r + e(i)`
            bool carried = E3.StartsWith(S3 + " + ") && !word(S3).Has(E3[(S3.Length + 3)..]);
            if (carried) E3 = E3[(S3.Length + 3)..];
            if (RDLEAD.match(E3) is { } e3c && E3.StartsWith(e3c.g(1) + "(") && pclose(E3, e3c.g(1).Length) == E3.Length - 1) E3 = E3[e3c.g(1).Length..];
            var AX = re.compile($@"\(s8\){I} \* (\d+)\)");
            string shift(string x, long j) => AX.sub(m => $"(s8){I} * {m.g(1)} + {long.Parse(m.g(1)) * j}i64)", x);
            if (!AX.Has(E3) || word(I).finditer(E3).Count() != AX.finditer(E3).Count()) continue;
            string nx(string x) {
                x = sp(kw(s, x));
                for (string y = ""; y != x;) { y = x; x = re.sub(@"\((E\(v\d+\)|\(s8\)v\d+|v\d+|a\d+)\)", m => m.g(1), x); x = re.sub(@"\((\*\(\w+\*\)\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))\)", m => m.g(1), x); }
                return string.Join("+", nterms(x) ?? new List<string> { x });
            }
            int first = nx(acc[0].E) == nx(E3) && nx(acc[1].E) == nx(shift(E3, 1)) ? 0 : nx(acc[1].E) == nx(E3) && nx(acc[0].E) == nx(shift(E3, 1)) ? 1 : -1;
            if (first < 0) continue;
            string S1 = acc[first].S, S2 = acc[1 - first].S; if (S3 == S1 || S3 == S2) continue;
            var sums = new[] { S1, S2, S3 };
            // no sum read in the copies' elements or the pass's
            if (sums.Any(v => acc.Any(a => word(v).Has(a.E)) || word(v).Has(E3))) continue;
            static bool zero(string x) => bare(x).TrimEnd('i', '6', '4', 'u').TrimEnd('u') == "0";
            int lo = outer >= 0 ? outer + 1 : 0;        // inside a loop: started anew in it
            bool zeroed(string v) { var D = Enumerable.Range(0, B.Count).Where(q => FXSET.match(B[q]) is { } qm && qm.g(1) == v).ToList(); var outside = D.Where(q => q < d0 || q > e + 3).ToList(); return outside.Count == 1 && outside[0] < d0 && outside[0] >= lo && zero(FXSET.match(B[outside[0]])!.g(2)); }
            // the counter starts at a constant (0, or where a packed part in front stopped); with a carried pass the third sum starts with its value, set once in front
            bool once(string v, bool constant) { var D = Enumerable.Range(0, B.Count).Where(q => FXSET.match(B[q]) is { } qm && qm.g(1) == v).ToList(); var outside = D.Where(q => q < d0 || q > e + 3).ToList(); return outside.Count == 1 && outside[0] < d0 && outside[0] >= lo && (!constant || re.match(@"^(?:\(\w+\))*\d+(?:u?i64)?$", FXSET.match(B[outside[0]])!.g(2)) is not null); }
            // a carried third sum: set once in front (its meet behind the loop adds to it again)
            bool oncefront(string v) => Enumerable.Range(lo, d0 - lo).Count(q => FXSET.match(B[q]) is { } qm && qm.g(1) == v) == 1 && Enumerable.Range(0, lo).All(q => !(FXSET.match(B[q]) is { } qm && qm.g(1) == v));
            // the pass's sum may be the source's own sum, which the meet adds the two copies' sums to (LurRenameReductions 101ac130 renames the copies only, LurFinalReductionCode 101b1120 writes
            // `s = s + (w + v)`): it is set once more at the meet and read behind it as the result (probe runs/low/review19/p3.cpp t4)
            int meet0 = Enumerable.Range(e + 4, B.Count - e - 4).FirstOrDefault(q => sums.Any(v => word(v).Has(B[q])), -1);
            bool ownm = !carried && meet0 >= 0 && B[meet0].StartsWith($"{S3} = {S3} + ") && B[meet0].EndsWith(";") && bare(B[meet0][(S3.Length * 2 + 6)..^1]).Replace("+", "") is var om0 && (om0 == S1 + S2 || om0 == S2 + S1);
            // the source's sum: set to 0 once in front, nothing between the loop and the meet; what the source does with it behind the meet is its own (review 20: o.cpp k12 `s ^= b[j]` behind)
            bool zeroedx(string v) { var D = Enumerable.Range(0, B.Count).Where(q => FXSET.match(B[q]) is { } qm && qm.g(1) == v).ToList(); var front = D.Where(q => q < d0).ToList(); return front.Count == 1 && front[0] >= lo && zero(FXSET.match(B[front[0]])!.g(2)) && !D.Any(q => q > e + 3 && q < meet0); }
            if (!zeroed(S1) || !zeroed(S2) || !(carried ? oncefront(S3) : zeroed(S3) || ownm && zeroedx(S3)) || !(zeroed(I) || carried && once(I, true))) continue;
            // the do loop runs at least once: a counter that starts at n - 1 or behind it would make the while loop skip a pass (review 18, by reading)
            if (carried && Enumerable.Range(0, d0).Where(q => B[q].StartsWith(I + " = ")).Select(q => re.match(@"(\d+)(?:u?i64)?;$", B[q])).LastOrDefault() is { } cs0 && long.Parse(cs0.g(1)) >= N - 1) continue;
            // in front of the loop a sum is read only where it is set
            if (sums.Any(v => Enumerable.Range(0, d0).Any(q => word(v).Has(B[q]) && !(FXSET.match(B[q]) is { } qm && qm.g(1) == v && !word(v).Has(qm.g(2)))))) continue;
            int meet = Enumerable.Range(e + 4, B.Count - e - 4).FirstOrDefault(q => sums.Any(v => word(v).Has(B[q])), -1); if (meet < 0) continue;
            if (carried) {
                // the meet adds the two copies' sums to the third: `r = r + (w + s)`; r is read on behind it
                if (RJACC.match(B[meet]) is not { } cm || cm.g(1) != S3 || bare(cm.g(2) ?? "").Replace("+", "") is var t2 && !(t2 == S1 + S2 || t2 == S2 + S1)) continue;
                if (new[] { S1, S2 }.Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(q => q != meet && word(v).Has(B[q])))) continue;
                if (Enumerable.Range(e + 4, B.Count - e - 4).Any(q => word(I).Has(B[q]))) continue;
                var oc = s.copy(); var LC = oc.body;
                for (int q = d0; q <= e + 3; q++) LC[q] = "";
                string stepc = B[ik].Contains("(P)") ? $"{I} = (P)((s8){I} + 1i64);" : $"{I} = {I} + 1;";
                LC[d0] = $"while ((s8){I} < {N}i64) {{\n{S3} = {S3} + ({E3});\n{stepc}\n}}";
                LC[meet] = "";
                foreach (var v in new[] { S1, S2 }.Concat(tmp.Keys).Distinct()) { oc.decl = new(oc.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int q = 0; q < LC.Count; q++) if (FXSET.match(LC[q]) is { } dm && dm.g(1) == v) LC[q] = ""; }
                if (WHY) Console.Error.WriteLine($"sums modulo carried {S3} {N} {E3}");
                oc.body = new(LC.Where(l => l != "").SelectMany(l => l.Split("\n")));
                // only together with the packed part in front (review 18: the rest alone as one loop is unrolled or vectorized again by the compiler, rows grow)
                var done = sumsmodconst(oc); var pp = packedprefix(done); if (ReferenceEquals(pp, done)) continue; return pp;
            }
            if (ownm && meet == meet0) {
                // the copies' sums are read nowhere but at the meet; the counter not behind the loop
                if (new[] { S1, S2 }.Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(q => q != meet && word(v).Has(B[q])))) continue;
                if (Enumerable.Range(e + 4, B.Count - e - 4).Any(q => word(I).Has(B[q]))) continue;
                var ow = s.copy(); var LW = ow.body;
                for (int q = d0; q <= e + 3; q++) LW[q] = "";
                string stepw = B[ik].Contains("(P)") ? $"{I} = (P)((s8){I} + 1i64);" : $"{I} = {I} + 1;";
                LW[d0] = $"while ((s8){I} < {N}i64) {{\n{S3} = {S3} + ({E3});\n{stepw}\n}}";
                LW[meet] = "";
                foreach (var v in new[] { S1, S2 }.Concat(tmp.Keys).Distinct()) { ow.decl = new(ow.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int q = 0; q < LW.Count; q++) if (FXSET.match(LW[q]) is { } dm && dm.g(1) == v) LW[q] = ""; }
                if (WHY) Console.Error.WriteLine($"sums modulo own {S3} {N} {E3}");
                ow.body = new(LW.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sumsmodconst(ow);
            }
            if (!sums.All(v => word(v).finditer(B[meet]).Count() == 1) || sums.Any(v => Enumerable.Range(e + 4, B.Count - e - 4).Any(q => q != meet && word(v).Has(B[q])))) continue;
            if (Enumerable.Range(e + 4, B.Count - e - 4).Any(q => word(I).Has(B[q]))) continue;
            // the meet must add the three: each stands as a term of a sum (with casts) at the top
            string X2 = B[meet]; string rest = bare(X2.Contains(" = ") ? X2[(X2.IndexOf(" = ") + 3)..] : X2.StartsWith("return ") ? X2[7..] : "!").TrimEnd(';').Replace("+", "");
            foreach (var v in sums) { int at0 = rest.IndexOf(v, StringComparison.Ordinal); if (at0 < 0) { rest = "!"; break; } rest = rest.Remove(at0, v.Length); }
            if (rest.Trim('(', ')') != "") continue;
            var o = s.copy(); var L = o.body;
            for (int q = d0; q <= e + 3; q++) L[q] = "";
            string step = B[ik].Contains("(P)") ? $"{I} = (P)((s8){I} + 1i64);" : $"{I} = {I} + 1;";
            L[d0] = $"while ((s8){I} < {N}i64) {{\n{S1} = {S1} + ({E3});\n{step}\n}}";
            L[meet] = word(S3).sub(_ => "0", word(S2).sub(_ => "0", B[meet]));
            foreach (var v in new[] { S2, S3 }.Concat(tmp.Keys).Distinct()) { o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); for (int q = 0; q < L.Count; q++) if (FXSET.match(L[q]) is { } dm && dm.g(1) == v) L[q] = ""; }
            if (WHY) Console.Error.WriteLine($"sums modulo {S1} {N} {E3}");
            o.body = new(L.Where(l => l != "").SelectMany(l => l.Split("\n"))); return sumsmodconst(o);
        }
        return s;
    }

    /// <summary>The packed part of a vectorized sum of a known count in front of its scalar rest (LOOP_StripMine 101a6a10, 09B.35: the packed loop for the first elements, the copy for the
    /// rest; with a known count the packed loop is unrolled completely): 16-byte loads of the array at 0, 16, .. added, the lanes added together into the rest's sum, and the rest's counter
    /// starting behind them.  Plain 4-byte elements only (`_mm_add_epi32` of `_mm_loadu_si128`): the packed sum of elements 0 .. 4k - 1.  Back to the sum starting at 0 and the counter at 0.
    /// The routine that writes the adding of the lanes: not verified in the code.  Probe runs/low/claude/leafold/ur2.cpp u12</summary>
    static Src packedprefix(Src s) {
        var B = s.body;
        var HS = re.compile(@"^(v\d+) = \(s4\)_mm_cvtsi128_si32\(_mm_add_epi32\((v\d+), _mm_srli_si128\(\2, \(int\)4\)\)\);$");
        for (int h = 0; h < B.Count; h++) {
            if (HS.match(B[h]) is not { } hm) continue; string S = hm.g(1), V5 = hm.g(2);
            var d5 = Enumerable.Range(0, h).Where(q => B[q].StartsWith(V5 + " = ")).ToList(); if (d5.Count != 1) continue;
            var m5 = re.match($@"^{V5} = _mm_add_epi32\((v\d+), _mm_srli_si128\(\1, \(int\)8\)\);$", B[d5[0]]); if (m5 is null) continue; string V4 = m5.g(1);
            var d4 = Enumerable.Range(0, d5[0]).Where(q => B[q].StartsWith(V4 + " = ")).ToList(); if (d4.Count != 1) continue;
            string t4 = B[d4[0]][(V4.Length + 3)..^1];
            // the tree: only adds, zeros and loads of one base at offsets 0, 16, ..
            var LD = re.compile(@"_mm_loadu_si128\(\(__m128i const\*\)(?:\(\(s8\)(a\d+) \+ (\d+)i64\)|\(s8\)(a\d+))\)");
            string rest = LD.sub(_ => "L", t4).Replace("_mm_setzero_si128()", "Z").Replace("_mm_add_epi32", "").Replace(" ", "").Replace(",", "").Replace("(", "").Replace(")", "");
            if (rest.Trim('L', 'Z') != "" || !rest.Contains('L')) continue;
            var offs = LD.finditer(t4).Select(m => (b: on(m[1]) ? m.g(1) : m.g(3), o: on(m[2]) ? long.Parse(m.g(2)) : 0)).ToList();
            if (offs.Select(x => x.b).Distinct().Count() != 1) continue; string bas = offs[0].b;
            var os = offs.Select(x => x.o).OrderBy(x => x).ToList(); if (!os.SequenceEqual(Enumerable.Range(0, os.Count).Select(k => 16L * k))) continue;
            long first = 4L * os.Count;
            // behind it the one loop over the rest: its counter starts at `first`, its element is the 4-byte element of the same base
            int w = Enumerable.Range(h + 1, B.Count - h - 1).FirstOrDefault(q => B[q].StartsWith("while ("), -1); if (w < 0 || w + 3 >= B.Count) continue;
            var wm = re.match(@"^while \(\(s8\)(v\d+) < (\d+)i64\) \{$", B[w]); if (wm is null) continue; string I = wm.g(1);
            if (B[w + 1] != $"{S} = {S} + (*(s4*)((s8){bas} + (s8){I} * 4));" || !B[w + 2].StartsWith(I + " = ") || B[w + 3] != "}") continue;
            var di = Enumerable.Range(0, w).Where(q => B[q].StartsWith(I + " = ")).ToList(); if (di.Count != 1) continue;
            if (re.match(@"^(?:\(\w+\))*(\d+)(?:u?i64)?$", B[di[0]][(I.Length + 3)..^1]) is not { } im || long.Parse(im.g(1)) != first) continue;
            if (new[] { V4, V5 }.Any(v => Enumerable.Range(0, B.Count).Any(q => q != d4[0] && q != d5[0] && q != h && word(v).Has(B[q])))) continue;
            // between the packed loads and the loop only plain sets of variables: a store or a call there would come in front of the loop's reads (review 18, by reading)
            if (Enumerable.Range(d4[0] + 1, w - d4[0] - 1).Any(q => !(re.match(@"^v\d+ = ", B[q]) is not null && !B[q].Contains("FUN_") && !B[q].Contains("__") ))) continue;
            var o = s.copy(); var L = o.body;
            // the start's constant alone is set to 0 (review 18: a text replace over the line also changed `v8` and `(s8)`)
            L[h] = $"{S} = 0;"; L[d4[0]] = ""; L[d5[0]] = ""; L[di[0]] = re.sub($@"\b{im.g(1)}(u?i64)?;$", m => "0" + (on(m[1]) ? m.g(1) : "") + ";", B[di[0]]);
            foreach (var v in new[] { V4, V5 }) o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip())));
            if (WHY) Console.Error.WriteLine($"packed prefix {S} {first}");
            o.body = new(L.Where(l => l != "")); return o;
        }
        return s;
    }

}
