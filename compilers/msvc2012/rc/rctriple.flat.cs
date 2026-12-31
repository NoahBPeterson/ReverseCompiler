using System; using System.Linq; using System.Collections.Generic;

/// <summary>rctriple, values put back: what GlobalOptimize 1009c270 made of statements over whole points is undone before the operators are looked for (style letters m, r).
///
/// The source works on objects of three floats that lie in memory: `d = a; d *= s; w = b; w *= t; d += w;`.  Every member is stored and read again.  GoptOptimizeBlock 1005a0d0 keeps the stored value in a variable and hands it to the next reader, GoptSingleUseCopyProp 1010c770
/// joins the parts, the scheduler mixes x, y and z.  Way back:
///   m   the calculation of a value stands in the statement that stores it; later readers of the value read the place; copies made with whole numbers (LoTurnFloatIntoInt 1014dfb0) are copies of floats; the n-th stores of x, y and z belong together
///   r   a float loaded once and used several times (common subexpression) is read again at every use, an object that is only a copy of a place is the place
///   k   the operators of the class work on a copy (`T r = a; r *= b; return r;`), rctriple.ops.cs</summary>
public static partial class rctriple {
    static readonly Rx SETV = re.compile(@"^(v\d+) = (.+);$"), INTCOPY = re.compile(@"^\*\(s4\*\)(.+?) = (?:\(s4\)\(\*\(s4\*\)(.+)\)|\*\(s4\*\)(.+));$"), INTLOAD = re.compile(@"^(v\d+) = \*\(s4\*\)(.+);$"), INTSTORE = re.compile(@"^\*\(s4\*\)(.+?) = (?:\(s4\))?\(?(v\d+)\)?;$"), FSTORE = re.compile(@"^(\*\(f4\*\).+?) = (.+);$"), F4CAST = re.compile(@"^\(\(f4\)\((.+)\)\)$"), CALLED = re.compile(@"FUN_|->v\(|\(\*\)|Interlocked|memset|memcpy|\bnf\d|\bx\d+_|_mm_prefetch");
    static int[] pieces(IList<string> B) { var P = new int[B.Count]; int p = 0; for (int i = 0; i < B.Count; i++) { if (edge(B[i])) p++; P[i] = p; if (edge(B[i])) p++; } return P; }
    static readonly Rx OMEMBER = re.compile(@"^(v\d+)\.o(\d+)$"), MMEMBER = re.compile(@"^(v\d+)\.m(\d+)_5_4\.f$");
    /// <summary>(base, offset) of one float; an object of the frame is "@v"</summary>
    static (string b, long k)? spot(string e) { if ((OMEMBER.match(e) ?? MMEMBER.match(e)) is { } o) return ("@" + o.g(1), int64(o.g(2))); return parts(e, new()) is { shape: "#", L: { Count: 1 } l } && l[0].at == 0 ? (l[0].b.StartsWith("(s8)&v") ? "@" + l[0].b[5..] : OBJ.match(l[0].b) is { } q ? "@" + q.g(1) : l[0].b, l[0].k) : null; }
    /// <summary>every float an expression reads from memory or from an object</summary>
    static List<(string b, long k)> sources(string e) => parts(e, new()).L.Select(l => (l.b.StartsWith("(s8)&v") ? "@" + l.b[5..] : OBJ.match(l.b) is { } q ? "@" + q.g(1) : OMEMBER.match(l.b + ".o0") is not null ? "@" + l.b : l.b, l.k)).Concat(re.compile(@"\b(v\d+)\.m(\d+)_5_4\.f\b").finditer(e).Select(m => ("@" + m.g(1), int64(m.g(2))))).ToList();

    public static rcread.Src flat(rcread.Src s, string style) {
        var o = s.copy(); if (style.Contains('m')) { loosen(o); ints(o); for (int n = 0; n < 200 && sink(o); n++) { } }
        if (style.Contains('r')) { o = copied(o); again(o); }
        o.decl = new(o.decl.Where(d => SCALAR.match(d) is not { } m || o.body.Any(l => word(m.g(1)).Has(l)))); return o;
    }
    static readonly Rx SCALAR = re.compile(@"^(?:f4|s4|U_v\d+) (v\d+);$");

    static readonly long BELOW = env("RC_LOOSE") is { Length: > 0 } q ? int64(q) : 8;
    /// <summary>an object smaller than a point that is only used member by member: loose floats again.  The lifter puts floats together that are calculated alike; which of them were one point is asked anew, with all three members</summary>
    static void loosen(rcread.Src o) {
        foreach (string d in o.decl.ToList()) {
            if (re.compile(@"^U_(v\d+) (v\d+);$").match(d) is not { } m || m.g(1) != m.g(2)) continue; string v = m.g(2); var all = word(v); var member = re.compile($@"\b{v}\.o(\d+)\b(?!\.)"); var U = o.body.Where(x => all.Has(x)).ToList(); if (U.Count == 0 || U.Any(x => all.finditer(x).Count() != member.finditer(x).Count() || re.compile($@"&\(?{v}\b").Has(x))) continue;
            var K = U.SelectMany(x => member.finditer(x).Select(q => q.g(1))).Distinct().ToList(); string? type = o.head.Concat(o.decl).FirstOrDefault(h => re.compile($@"\bU_{v} \{{").Has(h)); if (type is null || re.compile(@"\bo(\d+)\b").finditer(type).Any(q => int64(q.g(1)) >= BELOW) || K.Any(k => !re.compile($@"\bf4 (?:\w+, )*o{k}\b").Has(type))) continue;
            var N = K.ToDictionary(k => k, k => { string n = o.@new(); o.decl.Add($"f4 {n};"); return n; }); o.body = new(o.body.Select(x => member.sub(q => N[q.g(1)], x))); o.decl = new(o.decl.Where(x => x != d));
        }
    }

    /// <summary>three neighbouring copies made with whole numbers: copies of floats</summary>
    static void ints(rcread.Src o) {
        for (bool more = true; more;) {
            more = false; var P = pieces(o.body); var C = new List<(int i, int load, (string b, long k) d, (string b, long k) s)>();
            for (int i = 0; i < o.body.Count; i++) {
                string x = o.body[i]; if (INTCOPY.match(x) is { } m && spot("*(f4*)" + m.g(1)) is { } d && spot("*(f4*)" + (m[2] ?? m.g(3))) is { } q) { C.Add((i, -1, d, q)); continue; }
                if (FSTORE.match(x) is { } f && spot(f.g(1)) is { } fd && spot(f.g(2)) is { } fs) { C.Add((i, -2, fd, fs)); continue; }
                if (INTSTORE.match(x) is not { } t || spot("*(f4*)" + t.g(1)) is not { } e) continue; string v = t.g(2); var r = word(v); var N = Enumerable.Range(0, o.body.Count).Where(k => r.Has(o.body[k])).ToList();
                if (N.Count == 2 && N[1] == i && P[N[0]] == P[i] && INTLOAD.match(o.body[N[0]]) is { } l && l.g(1) == v && spot("*(f4*)" + l.g(2)) is { } s2) C.Add((i, N[0], e, s2));
            }
            foreach (var a in C) {
                var b = C.FirstOrDefault(z => z.d.b == a.d.b && z.d.k == a.d.k + 4 && z.s.b == a.s.b && z.s.k == a.s.k + 4 && P[z.i] == P[a.i]); var c = C.FirstOrDefault(z => z.d.b == a.d.b && z.d.k == a.d.k + 8 && z.s.b == a.s.b && z.s.k == a.s.k + 8 && P[z.i] == P[a.i]); if (b.d.b is null || c.d.b is null) continue;
                var T = new[] { a, b, c }; if (T.All(z => z.load == -2)) continue; var gone = new HashSet<int>();
                foreach (var z in T) { if (z.load == -2) continue; o.body[z.i] = $"*(f4*){address(z.d.b, z.d.k)} = *(f4*){address(z.s.b, z.s.k)};"; if (z.load >= 0) gone.Add(z.load); }
                o.body = new(o.body.Where((_, i) => !gone.Contains(i))); more = true; break;
            }
        }
    }

    /// <summary>does a line between i and j change what the expression e reads</summary>
    static bool changed(rcread.Src o, string e, int i, int j) {
        var L = sources(e); var V = LOOSE.finditer(e).Select(m => m.g()).ToHashSet();
        for (int k = i + 1; k < j; k++) { string x = o.body[k]; if (CALLED.Has(x) && L.Count > 0) return true; if (SETV.match(x) is { } m && V.Contains(m.g(1))) return true; int q = x.IndexOf(" = "); if (q > 0 && spot(x[..q]) is { } p && L.Any(l => l.b == p.b && l.k == p.k)) return true; }
        return false;
    }

    /// <summary>one value that is stored: its calculation goes into the store, its later readers read the place</summary>
    static bool sink(rcread.Src o) {
        var P = pieces(o.body); var loose = new Floats(o).loose;
        for (int pass = 0; pass < 2; pass++) for (int j = 0; j < o.body.Count; j++) {
            if (FSTORE.match(o.body[j]) is not { } m) continue; string v = m.g(2); if (F4CAST.match(v) is { } c) v = c.g(1); if (!loose.Contains(v) || spot(m.g(1)) is not { } p) continue; var r = word(v); var N = Enumerable.Range(0, o.body.Count).Where(k => r.Has(o.body[k])).ToList();
            var D = N.Where(k => SETV.match(o.body[k]) is { } q && q.g(1) == v).ToList(); if (D.Count != 1 || D[0] >= j || P[D[0]] != P[j]) continue; int i = D[0]; string e = SETV.match(o.body[i])!.g(2); if (r.Has(e) || changed(o, e, i, j)) continue; var U = N.Where(k => k != i && k != j).ToList();
            if (pass == 0 && U.Count > 0) continue; if (U.Any(k => k < i)) continue;
            // readers behind the store read the place, as long as nothing else is stored there
            int end = o.body.Count; for (int k = j + 1; k < o.body.Count; k++) { string x = o.body[k]; if (P[k] != P[j] && (x.EndsWith(":") || x.StartsWith("}") || x.StartsWith("do ") || x.StartsWith("while ") || x.StartsWith("for "))) { end = k; break; } if (CALLED.Has(x) && !x.StartsWith("if ")) { end = k + 1; break; } int q = x.IndexOf(" = "); if (q > 0 && spot(x[..q]) is { } w && w == p) { end = k + 1; break; } }
            if (U.Any(k => k < j || k >= end)) continue; o.body[j] = $"{m.g(1)} = {e};"; foreach (int k in U) o.body[k] = r.sub(m.g(1).Replace("\\", "\\\\"), o.body[k]); o.body.RemoveAt(i); return true;
        }
        return false;
    }

    static readonly Rx ANYSTORE = re.compile(@"^\*\(\w+\*\)(.+?) = "), TOPLACE = re.compile(@"^v3_\w+tov?\(\*\(V3\*\)");
    /// <summary>may the line x write to one of these places?  The compiler knows it of two offsets of one pointer, of two globals and of an object of the frame; of two pointers it knows nothing</summary>
    static bool mayset(string x, List<(string b, long k)> R) {
        if (CALLED.Has(x)) return true; string? to = ANYSTORE.match(x) is { } m ? m.g(1) : TOPLACE.match(x) is { } t && operands(x, x.IndexOf('(')) is { m: > 0 } q0 ? x[(int)t.end()..q0.m] : null; if (to is null) return false; if (spot("*(f4*)" + to) is not { } p) return true; if (p.b.StartsWith('@')) return false; return R.Any(q => !q.b.StartsWith('@') && (q.b == p.b ? q.k < p.k + 12 && p.k < q.k + 4 && (q.k == p.k || x.StartsWith("v3_") || x.StartsWith("*(V3") || x.StartsWith("*(C4")) : true));
    }
    /// <summary>which lines between i and u stand on the way from i to u: not the other arm of an if</summary>
    static bool[] between(IList<string> B, int i, int u) {
        var W = new bool[u - i + 1]; for (int k = u - 1; k > i; k--) { if (B[k] != "} else {" && !B[k].StartsWith("} else if")) { W[k - i] = true; continue; } W[k - i] = true; int d = 0; int j = k; for (j = k; j > i; j--) { if (j != k && B[j].EndsWith("{")) d--; if (B[j].StartsWith("}")) d++; if (d == 0 && j != k) break; } if (j <= i) break; k = j; W[k - i] = true; }
        return W;
    }
    /// <summary>A float that is only a copy of a place: the place is read at every use.  A load never passes a store that may write the same place (DagBuildGraph 100e29e0, and no common subexpression lives over one, GoptOptimizeInstr 1005a7a0), so a statement that uses the value
    /// behind such a store stood in front of it; where it cannot, the value is a variable of the source</summary>
    static void again(rcread.Src o) {
        var loose = new Floats(o).loose; var good = new List<(string v, string e)>(); var B = new Lst<string>(o.body);
        foreach (string x0 in o.body.ToList()) {
            if (SETV.match(x0) is not { } m || !loose.Contains(m.g(1)) || spot(m.g(2)) is not { } p || LOOSE.finditer(m.g(2)).Any()) continue; string v = m.g(1); var r = word(v); var T = new Lst<string>(B); var N = Enumerable.Range(0, T.Count).Where(k => r.Has(T[k])).ToList(); var R = new List<(string, long)> { p };
            if (N.Count < 2 || T[N[0]] != x0 || N.Any(k => k != N[0] && SETV.match(T[k]) is { } q && q.g(1) == v)) continue; int i = N[0]; bool ok = true;
            foreach (int u in N.Skip(1)) {
                int w = -1; var way = between(T, i, u); for (int k = i + 1; k < u; k++) if (way[k - i] && mayset(T[k], R)) { w = k; break; } if (w < 0) continue; if (SETV.match(T[u]) is null) { ok = false; break; }
                // the statement goes up in front of that store, and with it the calculations it needs; nothing that stays may touch what goes
                var H = new List<int> { u }; var need = LOOSE.finditer(T[u]).Select(x => x.g()).ToHashSet(); for (int k = u - 1; k >= w && ok; k--) { if (edge(T[k])) ok = false; else if (SETV.match(T[k]) is { } z && need.Contains(z.g(1)) && z.g(1) != SETV.match(T[u])!.g(1)) { H.Add(k); foreach (var y in LOOSE.finditer(z.g(2))) need.Add(y.g()); } } if (!ok) break;
                foreach (int h in H) { var d = SETV.match(T[h])!; var self = word(d.g(1)); var reads = sources(d.g(2)); for (int k = w; k < h && ok; k++) if (!H.Contains(k) && (self.Has(T[k]) || reads.Count > 0 && mayset(T[k], reads))) ok = false; }
                if (!ok) break; H.Sort(); var up = H.Select(h => T[h]).ToList(); foreach (int h in H.OrderByDescending(h => h)) T.RemoveAt(h); for (int k = 0; k < up.Count; k++) T.Insert(w + k, up[k]);
            }
            if (ok) { B = T; good.Add((v, m.g(2))); }
        }
        foreach (var (v, e) in good) { var r = word(v); for (int k = B.Count - 1; k >= 0; k--) if (SETV.match(B[k]) is { } q && q.g(1) == v) B.RemoveAt(k); else B[k] = r.sub(e.Replace("\\", "\\\\"), B[k]); } o.body = B;
    }

    /// <summary>an object of floats whose members are set once, each from the same place, and that is only read afterwards: the place itself</summary>
    static rcread.Src copied(rcread.Src o) {
        foreach (string d in o.decl.ToList()) {
            if (re.compile(@"^U_v\d+ (v\d+);$").match(d) is not { } m) continue; string v = m.g(1); var r = word(v); var N = Enumerable.Range(0, o.body.Count).Where(k => r.Has(o.body[k])).ToList(); var set = re.compile($@"^{v}\.o(\d+) = (.+);$"); var S = N.Where(k => set.match(o.body[k]) is not null).ToList();
            if (S.Count is < 2 or > 4 || N.Count == S.Count) continue; var Q = S.Select(k => (k: int64(set.match(o.body[k])!.g(1)), p: spot(set.match(o.body[k])!.g(2)))).ToList(); if (Q.Any(q => q.p is null) || Q.Select(q => q.k).Distinct().Count() != Q.Count || Q.Any(q => q.p!.Value.b != Q[0].p!.Value.b || q.p.Value.k - q.k != Q[0].p!.Value.k - Q[0].k)) continue;
            var use = re.compile($@"\b{v}\b(?!\.o\d+\b(?!\.))"); if (N.Any(k => use.Has(o.body[k])) || N.Where(k => !S.Contains(k)).Min() < S.Max()) continue; var c = o.copy(); long at = Q[0].p!.Value.k - Q[0].k; string b = Q[0].p!.Value.b; var mem = re.compile($@"\b{v}\.o(\d+)\b");
            foreach (int k in N) if (!S.Contains(k)) c.body[k] = mem.sub(x => $"*(f4*){address(b, at + int64(x.g(1)))}", c.body[k]); c.body = new(c.body.Where((_, i) => !S.Contains(i))); o = c;
        }
        return o;
    }
}
