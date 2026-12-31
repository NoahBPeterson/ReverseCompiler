using System; using System.Linq; using System.Collections.Generic; using Rgx = System.Text.RegularExpressions.Regex;

/// <summary>The index in place of a stepped pointer.  LoptStrengthReduce 1015e900 makes `t = base + i * S` in front of a loop and `t += S` next to `i += 1`, one t for each address it meets (LoptFindCandidates 1010e7f0), and LoptCombineInductionVariables 1015f1c0 joins those that differ by a constant.
/// The first text undoes that where the bytes show it (rcloop.natural); where both can be, it keeps the pointer.  The steps here are the other side of that choice, for every loop that still has a counter and pointers which go with it:
/// each read of the pointer becomes base + counter * S + constant.  A second pointer that always has the value of the first plus a constant (`q = p + S` in the loop, `q = p` in front of it) is the same address and goes with it</summary>
public static partial class rcalt {
    static readonly Rgx COUNTS = new(@"^(v\d+) = \(?\1 ([+-]) (\d+)u?(?:i64)?\)?;$"), WALKS = new(@"^(v\d+) = \(P\)\(\(s8\)\1 \+ (-?\d+)i64\);$"), GIVEN1 = new(@"^(v\d+) = (.*);$");
    sealed record Walker(string v, int at, long early, long late, string start, string rest, long off);      // value in front of the line `at`: start + turns * step + early, behind it: + late
    /// <summary>an address without casts and brackets as variable + number</summary>
    static (string v, long n)? plain(string e) { string t = Rgx.Replace(e, @"\((?:P|s8|u8)\)|[() ]", ""); var m = Rgx.Match(t, @"^([va]\d+)(?:\+(-?\d+)i64)?$"); return m.Success ? (m.Groups[1].Value, m.Groups[2].Success ? long.Parse(m.Groups[2].Value) : 0) : null; }
    static bool named(string l, string v) => Rgx.IsMatch(l, $@"\b{v}\b");
    static bool gives(string l, string v) => Rgx.IsMatch(l, $@"(?:^|[(,] ?|&& \(+){v} (?:=|\+=|-=) ") || l.Contains("&" + v + ")") || l.Contains("&" + v + ",");
    static int countlines(IEnumerable<Nd> L, Func<string, bool> f) => L.Sum(n => (f(n.h) ? 1 : 0) + (n.line ? 0 : countlines(n.b!, f) + (n.e is null ? 0 : countlines(n.e, f)) + (n.z is { } z && f(z) ? 1 : 0)));
    static bool turning(Nd n) => !n.line && (n.h == "do {" || n.h.StartsWith("while (") || n.h.StartsWith("for ("));
    /// <summary>the last line in front of place i of the list that sets v, when nothing in between can set it</summary>
    static int before(Lst<Nd> L, int i, string v) { for (int j = i - 1; j >= 0; j--) { if (L[j].line) { if (LABLINE.Is(L[j].h)) return -1; if (Rgx.IsMatch(L[j].h, $@"^{v} = ")) return j; if (gives(L[j].h, v)) return -1; } else if (countlines([L[j]], l => gives(l, v) || l.StartsWith(v + " = ")) > 0) return -1; } return -1; }
    /// <summary>the loops of a text tree, in its order</summary>
    static List<(Lst<Nd> L, int i)> loops(Lst<Nd> T) { var R = new List<(Lst<Nd>, int)>(); void go(Lst<Nd> L) { for (int i = 0; i < L.Count; i++) { if (L[i].line) continue; if (turning(L[i])) R.Add((L, i)); go(L[i].b!); if (L[i].e is { } e) go(e); } } go(T); return R; }
    /// <summary>the counters of a loop (variable, step, place of the step, first value) and the pointers that go with its turns</summary>
    static (List<(string v, long d, int at, long a)> C, List<Walker> P) walkers(Lst<Nd> T, Lst<Nd> L, int i) {
        var n = L[i]; var B = n.b!; var C = new List<(string, long, int, long)>(); var P = new List<Walker>(); int sets(string v) => countlines([n], l => l.StartsWith(v + " = ") || gives(l, v)); bool outside(string v, int own) { int all = countlines(T, l => named(l, v)), inn = countlines([n], l => named(l, v)); return all - inn > own; }
        for (int j = 0; j < B.Count; j++) if (B[j].line && COUNTS.Match(B[j].h) is { Success: true } m && sets(m.Groups[1].Value) == 1 && before(L, i, m.Groups[1].Value) is >= 0 and var b && Rgx.Match(L[b].h, @"= \(?(?:\((?:s4|u4|s8|u8)\))?\(?(-?\d+)u?(?:i64|ui64)?\)?\)?;$") is { Success: true } a) C.Add((m.Groups[1].Value, (m.Groups[2].Value == "-" ? -1 : 1) * long.Parse(m.Groups[3].Value), j, long.Parse(a.Groups[1].Value)));
        if (C.Count == 0) return (C, P);
        for (int j = 0; j < B.Count; j++) if (B[j].line && WALKS.Match(B[j].h) is { Success: true } m && sets(m.Groups[1].Value) == 1 && before(L, i, m.Groups[1].Value) is >= 0 and var b) {
            string v = m.Groups[1].Value; long c = long.Parse(m.Groups[2].Value); if (c == 0) continue; var S = plain(L[b].h.Substring(L[b].h.IndexOf(" = ") + 3).TrimEnd(';')); var Q = new List<Walker>(); int uses = 1;
            // the pointers with the same value plus a constant
            for (int k = 0; k < B.Count; k++) if (k != j && B[k].line && GIVEN1.Match(B[k].h) is { Success: true } q && q.Groups[1].Value is var w && w != v && plain(q.Groups[2].Value) is var (pv, pn) && pv == v && sets(w) == 1 && before(L, i, w) is >= 0 and var bw && plain(L[bw].h.Substring(L[bw].h.IndexOf(" = ") + 3).TrimEnd(';')) is var (sv, sn)) {
                long e; if (sv == v && bw > b) { e = sn; uses++; } else if (S is var (s0, n0) && sv == s0) e = sn - n0; else continue; long next = pn + (k > j ? c : 0); if (next - c != e || outside(w, 1)) { if (sv == v) uses--; continue; } Q.Add(new(w, k, e, next, "", v, c));
            }
            if (outside(v, uses)) continue; string start = S is var (x, y) && !x.Equals(v) && sets(x) == 0 && !Enumerable.Range(b + 1, i - b - 1).Any(k => countlines([L[k]], l => l.StartsWith(x + " = ") || gives(l, x)) > 0) ? x : ""; P.Add(new(v, j, 0, c, start, "", start == "" ? 0 : S!.Value.n)); P.AddRange(Q);
        }
        return (C, P);
    }
    /// <summary>[(kind, name, step)]: every loop with a counter and pointers that go with it: all pointers at once, or one with its copies; the base written out, or kept in the variable</summary>
    public static Lst<(string, string, Alt)> indexes(Src s) {
        var M = new Lst<(string, string, Alt)>(); if (env("RC_INDEXED") == "0" || !s.body.Any(l => WALKS.IsMatch(l.Trim()))) return M; var T = tree(s); var A = loops(T);
        for (int k = 0; k < A.Count; k++) {
            var (C, P) = walkers(T, A[k].L, A[k].i); int k0 = k; var V = P.Where(p => p.rest == "").Select(p => p.v).ToList(); if (V.Count == 0) continue;
            foreach (var c in C) foreach (bool keep in new[] { false, true }) foreach (string? one in V.Count == 1 ? new string?[] { null } : [null, .. V]) if (P.Where(p => p.rest == "" && (one is null || p.v == one)).Any(p => keep || p.start != "")) { string? o1 = one; bool k1 = keep; string cv = c.v; M.Add(("index", $"index {(one ?? string.Join(" ", V))} by {cv}{(keep ? ", base kept" : "")}", q => byindex(q, k0, cv, o1, k1))); }
        }
        return M;
    }
    static Src? byindex(Src s, int k, string counter, string? one, bool keep) {
        var T = tree(s); var A = loops(T); if (k >= A.Count) return null; var (L, i) = A[k]; var (C, P) = walkers(T, L, i); if (C.FirstOrDefault(c => c.v == counter) is not { v: not null } c0) return null; string? type = s.decl.Select(d => Rgx.Match(d, $@"^(\w+) {counter};$")).FirstOrDefault(m => m.Success)?.Groups[1].Value; if (type is not ("s4" or "u4" or "s8" or "u8")) return null; string ix = type == "u4" ? $"(s8)(u8){counter}" : $"(s8){counter}";
        var n = L[i]; var gone = new HashSet<(Lst<Nd>, int)>(); var how = new List<(Walker w, Walker root)>(); foreach (var w in P) { var root = w.rest == "" ? w : P.First(p => p.v == w.rest && p.rest == ""); if (one is not null && root.v != one || !keep && root.start == "" || root.late % c0.d != 0) continue; how.Add((w, root)); } if (how.Count == 0) return null;
        // the value at a place of the body: the counter may have made its step already
        string at(string l, int j) {
            foreach (var (w, root) in how) {
                long size = root.late / c0.d, add = (j > w.at ? w.late : w.early) - c0.a * size - (j > c0.at ? root.late : 0) + (keep ? 0 : root.off); string b = $"(s8){(keep ? root.v + "_" : root.start)} + {ix} * {size}i64"; string sum(long x) => x == 0 ? $"({b})" : $"({b} + {x}i64)";
                l = Rgx.Replace(l, $@"\(\(s8\){w.v} \+ (-?\d+)i64\)", m => sum(long.Parse(m.Groups[1].Value) + add)); l = Rgx.Replace(l, $@"\(s8\){w.v}\b", _ => sum(add)); l = Rgx.Replace(l, $@"\b{w.v}\b", _ => "((P)" + sum(add) + ")");
            }
            return l;
        }
        var B = n.b!; var N = new Lst<Nd>(); for (int j = 0; j < B.Count; j++) { if (how.Any(h => h.w.at == j)) continue; int j0 = j; N.Add(renamed(B[j], l => at(l, j0))); }
        bool foot = n.h == "do {"; var nn = new Nd(foot ? n.h : at(n.h, -1), N, null, foot ? at(n.z!, B.Count) : n.z!); var W = new Lst<Nd>(); var starts = how.Select(h => (before(L, i, h.w.v), h.w)).ToList();
        for (int j = 0; j < L.Count; j++) { if (j == i) { W.Add(nn); continue; } if (starts.Any(q => q.Item1 == j && !(keep && q.w.rest == ""))) continue; W.Add(L[j]); } L.Clear(); L.AddRange(W);
        var r = s.copy(); r.body = new(lines(T).Select(l => Rgx.Replace(l, @"\b(v\d+)_\b", "$1"))); r.decl = used(r.decl, r.body); return r;
    }
}
