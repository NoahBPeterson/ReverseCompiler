using System; using System.Linq; using System.Collections.Generic;

/// <summary>The way back of LoptStrengthReduce 1015e900 for a product of the counter used as a value (ch11a 11.153 step 1, `i*c` as a plain value: stepped unless c is a power of two with one use): the compiler makes a new variable s,
/// starts it at the end of the loop's pad, behind the zero-trip test (11.83 step 2), and steps it beside the counter (step 3).  A variable of the source that is stepped the same way starts where the source sets it, in front of the
/// test, and gives other code (probe runs/low/claude/leafold/iv2.cpp: p2 / q2, p6 / q6).  So `s = 0` inside the test's block, directly in front of the loop, with `s = s + k` in the body and the counter starting at 0 with step 1,
/// is `k * i` at every read of s in front of the two steps.  anywhere: also when the reader wrote the loop as a `while` and the start stands in front of it (the pad is not visible there; for the search)</summary>
public static partial class rcloop {
    static readonly Rx PRSTEP = re.compile(@"^(v\d+) = \1 \+ ((?:[av]\d+)|(?:-?\d+));$"), PRINIT = re.compile(@"^(v\d+) = 0;$"), PRWHILE = re.compile(@"^while \((.+)\) \{$");
    public static Src products(Src s, bool anywhere = false) {
        var B = s.body; Src? o = null;
        for (int h = 0; h < B.Count; h++) {
            bool isdo = B[h] == "do {", iswhile = PRWHILE.Is(B[h]); if (!isdo && !iswhile) continue;
            int d = 1, e = h + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count) continue;
            // the pad: init lines directly in front of the loop, and for the strict form a guard `if (..) {` in front of them
            int p = h - 1; while (p >= 0 && PRINIT.Is(B[p])) p--; bool guarded = p >= 0 && B[p].StartsWith("if (") && B[p].EndsWith("{"); if (!guarded && !anywhere) continue;
            var inits = Enumerable.Range(p + 1, h - p - 1).ToList(); if (inits.Count < 2) continue;
            // body lines at depth 1
            var top = new List<int>(); int dd = 0; for (int k = h + 1; k < e; k++) { if (dd == 0) top.Add(k); if (B[k].EndsWith("{")) dd++; if (B[k] == "}" || B[k].StartsWith("} ")) dd--; }
            var steps = top.Select(k => (k, m: PRSTEP.match(B[k]))).Where(q => q.m is not null).ToList();
            var counters = steps.Where(q => q.m!.g(2) == "1" && inits.Any(i => PRINIT.match(B[i])!.g(1) == q.m.g(1))).ToList(); if (counters.Count != 1) continue; var (ck, cm) = counters[0]; string c = cm!.g(1);
            // every pass runs the two steps once: no jump, no label and no second write of the counter in the loop or anywhere else (review 8: a second step of the counter in an `if` gave another value)
            if (Enumerable.Range(h + 1, e - h - 1).Any(k => B[k].StartsWith("goto ") || B[k] is "break;" or "continue;" || B[k].EndsWith(": ;") || B[k].StartsWith("return"))) continue;
            if (Enumerable.Range(0, B.Count).Count(k => B[k].StartsWith(c + " = ")) != 2) continue; var Tc = s.type(c);
            foreach (var (vk, vm) in steps) {
                string v = vm!.g(1), K = vm.g(2); if (v == c || !inits.Any(i => PRINIT.match(B[i])!.g(1) == v)) continue; var wv = word(v);
                if (s.type(v) != Tc || K[0] is 'a' or 'v' && (K[0] == 'v' ? s.type(K) : (s.formals().Get(K), false)) != Tc) continue;       // one type for the three: the product is worked in it
                if (K[0] is 'a' or 'v' && Enumerable.Range(h, e - h + 1).Any(k => B[k].StartsWith(K + " = "))) continue;
                if (Enumerable.Range(0, B.Count).Count(k => B[k].StartsWith(v + " = ")) != 2) continue;
                var reads = Enumerable.Range(0, B.Count).Where(k => k != vk && !PRINIT.Is(B[k]) && wv.Has(B[k])).ToList();
                if (reads.Count == 0 || reads.Any(k => k <= h || k >= e || k > Math.Min(vk, ck))) continue;
                o ??= s.copy(); string prod = $"({K} * {c})";
                foreach (int k in reads) o.body[k] = wv.sub(prod, o.body[k]); o.body[vk] = ""; o.body[inits.First(i => PRINIT.match(B[i])!.g(1) == v)] = "";
                o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip())));
            }
        }
        if (o is null) return s; o.body = new(o.body.Where(l => l != "")); return o;
    }
    /// <summary>A start `v = c;` that the loop rewrite put inside a guard `if (..) {` in front of the loop, of a variable that the code behind the guard reads as well (the one pass of an unrolled loop's rest reads the index: probe
    /// runs/low/claude/leafold/ur.cpp u3): on the way past the guard it had no value.  The machine code sets it in front of the guard; a constant start there changes nothing inside</summary>
    public static Src inits(Src s) {
        var B = s.body; Src? o = null;
        for (int i = 0; i < B.Count; i++) {
            if (PRIF.match(B[i]) is null) continue; int d = 1, e = i + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count || B[e] != "}") continue;
            // only a guard without else whose block holds a loop tested at its end, the starts standing in front of that loop
            int dz = 0, doat = -1; bool other = false; for (int k = i + 1; k < e; k++) { if (dz == 0 && B[k] == "do {" && doat < 0) doat = k; if (dz == 0 && B[k].StartsWith("} else")) other = true; if (B[k].EndsWith("{")) dz++; if (B[k] == "}" || B[k].StartsWith("} ")) dz--; }
            if (other || doat < 0) continue;
            for (int k = i + 1; k < doat && !B[k].EndsWith("{"); k++) {
                if (PRCONST.match(B[k]) is not { } cm) continue; string v = cm.g(1); var w = word(v); if (Enumerable.Range(0, i).Any(q => B[q].StartsWith(v + " = "))) continue;
                int first = Enumerable.Range(e + 1, B.Count - e - 1).FirstOrDefault(q => w.Has(B[q]), -1); if (first < 0 || B[first].StartsWith(v + " = ") && !w.Has(B[first][(v.Length + 3)..])) continue;       // the first mention behind the guard reads the value
                o ??= s.copy(); o.body[k] = ""; o.body[i] = B[k] + "\n" + o.body[i];
            }
        }
        if (o is null) return s; o.body = new(o.body.Where(l => l != "").SelectMany(l => l.Split("\n"))); return o;
    }
    static readonly Rx PJSTEP = re.compile(@"^(v\d+) = \(P\)\(\(s8\)\1 \+ (\d+)i64\);$"), PJINIT = re.compile(@"^(v\d+) = \(P\)(a\d+|v\d+);$"), PJDIFF = re.compile(@"^(v\d+) = (?:\(P\))?\(?(a\d+|v\d+) - (a\d+|v\d+)\)?;$"),
        PJCNT = re.compile(@"^(v\d+) = \1 \+ 1;$"), PJWHILE = re.compile(@"^while \((v\d+) < (.+)\) \{$");
    /// <summary>The way back of LoptCombineInductionVariables 1015f1c0 (ch11a 11.153 step 2) in a loop the lifter wrote as a `while`: two stepped addresses of one step become one pointer p and the difference d of their starts,
    /// `*p` and `*(d + p)`; back to `a[i]` and `b[i]` with the counter i that steps by 1 from 0, p starting at a and d = b - a (probe runs/low/claude/leafold/vz.cpp z1: the scalar rest of a vectorized loop)</summary>
    public static Src unjoined(Src s, bool packed = false) {
        var B = s.body; Src? o = null; if (Environment.GetEnvironmentVariable("RC_WHY") == "unj") Console.Error.WriteLine(string.Join("\n", B));
        for (int h = 0; h < B.Count; h++) {
            if (PJWHILE.match(B[h]) is not { } wm) continue; string I = wm.g(1);
            int d = 1, e = h + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count) continue;
            var body = Enumerable.Range(h + 1, e - h - 1).ToList(); if (body.Any(k => B[k].EndsWith("{") || B[k] == "}")) continue;
            var ps = body.Where(k => PJSTEP.Is(B[k])).ToList(); var cs = body.Where(k => PJCNT.match(B[k]) is { } c && c.g(1) == I).ToList(); if (ps.Count != 1 || cs.Count != 1) continue;
            var pm = PJSTEP.match(B[ps[0]])!; string P = pm.g(1), SZ = pm.g(2);
            int pi = Enumerable.Range(0, h).LastOrDefault(k => B[k].StartsWith(P + " = "), -1); int ci = Enumerable.Range(0, h).LastOrDefault(k => B[k].StartsWith(I + " = "), -1);
            if (pi < 0 || ci < 0 || PJINIT.match(B[pi]) is not { } im || B[ci] != $"{I} = 0;") continue; string A = im.g(2);
            if (Enumerable.Range(pi + 1, h - pi - 1).Any(k => k != ci && (B[k].EndsWith("{") || B[k] == "}" || word(P).Has(B[k]) || word(I).Has(B[k])))) continue;
            // the counter's start, the pointer's start and the loop in one straight run, no label between (review 11, finding 7)
            if (Enumerable.Range(Math.Min(pi, ci) + 1, h - Math.Min(pi, ci) - 1).Any(k => B[k].EndsWith("{") || B[k] == "}" || B[k].EndsWith(":") || B[k].EndsWith(": ;"))) continue;
            // a single pointer without a difference: only in a function the vectorizer worked on, whose scalar rest loop got the pointer from the joined counters (a pointer of the source stays)
            var dl = body.Concat(Enumerable.Range(0, h)).Where(k => PJDIFF.match(B[k]) is { } dm && dm.g(3) == A).Distinct().ToList(); if (dl.Count == 0 && !packed) continue; var Ds = dl.Select(k => (D: PJDIFF.match(B[k])!.g(1), Bb: PJDIFF.match(B[k])!.g(2))).ToList();
            if (Ds.Any(q => Enumerable.Range(0, B.Count).Count(k => B[k].StartsWith(q.D + " = ")) != 1) || Enumerable.Range(0, B.Count).Count(k => B[k].StartsWith(P + " = ")) != 2) continue;
            if (Enumerable.Range(e + 1, B.Count - e - 1).Any(k => word(P).Has(B[k]) || Ds.Any(q => word(q.D).Has(B[k])))) continue;
            // a difference is read nowhere but in the loop, and neither start is written from the pointer's start on (review 11, finding 7)
            if (Ds.Any(q => Enumerable.Range(0, h).Any(k => !dl.Contains(k) && word(q.D).Has(B[k])))) continue;
            // the loop's own test reads neither, the counter is set only at its start and by its step, a difference set in front stands in the same straight run (review 12, finding 6)
            if (word(P).Has(B[h]) || Ds.Any(q => word(q.D).Has(B[h])) || Enumerable.Range(0, B.Count).Count(k => B[k].StartsWith(I + " = ")) != 2) continue;
            if (dl.Where(k => k < h).Any(k0 => Enumerable.Range(k0 + 1, h - k0 - 1).Any(k => B[k].EndsWith("{") || B[k] == "}" || B[k].EndsWith(":") || B[k].EndsWith(": ;")))) continue;
            if (Enumerable.Range(Math.Min(pi, dl.DefaultIfEmpty(pi).Min()) , e - Math.Min(pi, dl.DefaultIfEmpty(pi).Min())).Any(k => k != pi && !dl.Contains(k) && (B[k].StartsWith(A + " = ") || Ds.Any(q => B[k].StartsWith(q.Bb + " = "))))) continue;
            string ix = $"(s8){I} * {SZ}"; bool ok = true; var nb = new Dictionary<int, string>();
            // 1-byte elements as a subscript: only `a[i]` carries the product the vectorizer reads as an element address, `*(a + i)` has none (VECT_LoopIsGoodCandidate 10163320, 09.32: all addresses understood; probe runs/low/claude/pa/kx/z3h.cpp h3 against h1, h2, z3i.cpp h4 to h6)
            string elem(string T, string bas) => $"(({T}*)(s8){bas})[{I}]";
            foreach (int k in body) {
                if (k == ps[0] || dl.Contains(k) || k == cs[0]) continue; string l = B[k];
                // behind the pointer's step the access carries -size (the scheduler's correction, SchmdBreakDep 100e5fa0): the element of the pass, while the counter is not yet stepped (probe vz.cpp z2)
                if (k > ps[0] && k < cs[0]) { foreach (var q in Ds) l = l.Replace($"((s8){q.D} + (s8){P} + -{SZ}i64)", $"((s8){q.Bb} + {ix})"); l = l.Replace($"((s8){P} + -{SZ}i64)", $"((s8){A} + {ix})"); }
                if (k > ps[0] && word(P).Has(l)) { ok = false; break; }
                // behind the counter's step the access belongs to i - 1: not written as a[i] (review 11, finding 1: runs/low/review11/uj.cpp j2)
                if (k > cs[0] && (word(P).Has(l) || Ds.Any(q => word(q.D).Has(l)))) { ok = false; break; }
                // the two operands in either order, the difference with or without its extension (it is 8 bytes wide already: probe vz.cpp z4)
                foreach (var q in Ds) foreach (var f in new[] { $"((s8){q.D} + (s8){P})", $"((s8){P} + (s8){q.D})", $"((s8){P} + {q.D})", $"({q.D} + (s8){P})" }) l = l.Replace(f, $"((s8){q.Bb} + {ix})"); l = re.compile($@"(\*\(\w+\*\))\(s8\){P}\b").sub(m => m.g(1) + $"((s8){A} + {ix})", l);
                // only an access of one byte is the element a[i] of a step of one (review 13, finding 8: `*(s4*)(a + i)` is not `((s4*)a)[i]`)
                if (SZ == "1") l = re.compile($@"\*\(([su]1|bool)\*\)\(\(s8\)(\w+) \+ \(s8\){I} \* 1\)").sub(m => elem(m.g(1), m.g(2)), l);
                if (word(P).Has(l) || Ds.Any(q => word(q.D).Has(l))) { ok = false; break; } nb[k] = l;
            }
            if (!ok || nb.Count == 0) continue;
            o ??= s.copy(); var L = o.body; foreach (var (k, l) in nb) L[k] = l; L[ps[0]] = ""; foreach (int k in dl) L[k] = ""; L[pi] = "";
            foreach (var v in Ds.Select(q => q.D).Append(P)) o.decl = new(o.decl.Where(x => !re.compile($@"\b{v};$").Has(x.Strip()))); o.body = L;
        }
        if (o is null) return s; o.body = new(o.body.Where(l => l != "")); return o;
    }
    static readonly Rx PRFGUARD = re.compile(@"^if \((\w+) > 0\) \{$|^if \(0 < (\w+)\) \{$"), PRFV = re.compile(@"^(v\d+) = (\w+)(?: \* (-?\d+|[av]\d+))?;$");
    /// <summary>The way back of LoptHoistFinalValues 10157220 with LoptRemoveEmptyLoop 101844c0 (ch11a 11.155, 11.157 rows 20 to 22): a loop whose body only steps its variables (`while (i < n) { s += k; i++; }`) goes, and each variable gets its
    /// final value behind the loop's test: `if (n > 0) { i = n; s = n * k; }`.  Back to the loop when every variable started at 0 in front of the test and gets n times its step (the counter n itself).  Probe
    /// runs/low/claude/leafold/fv.cpp fv4 (fv1, fv2, fv3 give the same code either way)</summary>
    public static Src emptied(Src s) {
        var B = s.body; Src? o = null;
        for (int i = 0; i + 3 < B.Count; i++) {
            if (PRFGUARD.match(B[i]) is not { } gm) continue; string N = gm[1] ?? gm[2]!; int e = i + 1; var fv = new List<(string v, string? k)>();
            while (e < B.Count && PRFV.match(B[e]) is { } fm && fm.g(2) == N) { fv.Add((fm.g(1), fm[3])); e++; } if (e >= B.Count || B[e] != "}" || fv.Count < 2) continue;
            var cnt = fv.Where(f => f.k is null).ToList(); if (cnt.Count != 1) continue; string I = cnt[0].v;
            bool zeroed(string v) { int q = i - 1; while (q >= 0 && !B[q].StartsWith(v + " = ")) { if (word(v).Has(B[q]) || B[q].EndsWith("{") || B[q] == "}" || B[q].EndsWith(":") || B[q].EndsWith(": ;")) return false; q--; } return q >= 0 && B[q] == $"{v} = 0;"; }
            if (!fv.All(f => zeroed(f.v)) || s.type(I).Item1 is not ("s4" or "u4")) continue;
            // a step that is a variable keeps one value over the loop: set nowhere from the first start on (review 11, finding 5)
            int z0 = fv.Min(f => Enumerable.Range(0, i).Last(q => B[q].StartsWith(f.v + " = ")));
            if (fv.Any(f => f.k is string kv && kv[0] is 'v' or 'a' && Enumerable.Range(z0, e - z0).Any(q => B[q].StartsWith(kv + " = ")))) continue;
            o ??= s.copy(); var L = o.body; L[i] = $"while ({I} < {N}) {{"; int k = i + 1;
            foreach (var f in fv.Where(f => f.k is not null)) L[k++] = $"{f.v} = {f.v} + {f.k};"; L[k++] = $"{I} = {I} + 1;"; while (k < e) L[k++] = ""; o.body = L;
        }
        if (o is null) return s; o.body = new(o.body.Where(l => l != "")); return o;
    }
    static readonly Rx PRCOPY = re.compile(@"^(v\d+) = (?:\((?:s|u)[1248]\)|\(P\))*([av]\d+);$");
    static readonly Rx PRDOEND = re.compile(@"^\} while \((.+)\);$"), PRIF = re.compile(@"^if \((.+)\) \{$"), PRREL = re.compile(@"^(\S+) (<|<=|>|>=|==|!=) (\S+)$"), PRCONST = re.compile(@"^(v\d+) = (-?\d+(?:i64)?);$");
    static string? flip(string c) { var m = PRREL.match(c); if (m is null) return null; string op = m.g(2) switch { "<" => ">", ">" => "<", "<=" => ">=", ">=" => "<=", _ => m.g(2) }; return $"{m.g(3)} {op} {m.g(1)}"; }
    /// <summary>The front end writes a loop tested at the top as the test in front and the loop tested at its end; LoptCalcLoopCount 1015d1e0 counts its passes only then (11.154 D), and the count down `dec rcx; jne` is the sign of it:
    /// the same loop written as `if (T0) { i = 0; do { .. } while (T); }` keeps its counter (probe runs/low/claude/leafold/iv3.cpp r1, r2 against r3).  So `if (C) { inits; do { B } while (T); }` with C the test T at the start values is
    /// `inits; while (T) { B }`; a `return x;` behind the loop inside the block, where the code behind the block returns the value x has when C fails, becomes one return behind the loop.  For the search (axis rot)</summary>
    public static Src rotated(Src s) {
        var B = s.body; Src? o = null;
        for (int i = 0; i < B.Count; i++) {
            if (PRIF.match(B[i]) is not { } im) continue; string C = im.g(1); int h = i + 1; var inits = new Dictionary<string, string>();
            while (h < B.Count && PRCONST.match(B[h]) is { } cm) { inits[cm.g(1)] = cm.g(2); h++; } if (h >= B.Count || B[h] != "do {") continue;
            int d = 1, e = h + 1; for (; e < B.Count; e++) { if (B[e].EndsWith("{")) d++; if (B[e] == "}" || B[e].StartsWith("} ")) { d--; if (d == 0) break; } } if (e >= B.Count || PRDOEND.match(B[e]) is not { } em) continue; string T = em.g(1);
            string T0 = T; foreach (var (v, c) in inits) T0 = word(v).sub(c, T0); if (T0 != C && flip(T0) != C) {
                // the same test up to casts and copies made once in front (v = (s8)a; `0 < (s4)v` is `0 < a`: probe runs/low/claude/leafold/ur.cpp u4)
                // a copy stands for its whole right side when neither side is written between it and the test (review 10, finding 10: rt2.cpp p3); casts stay but those that give a variable its own type again (finding 11: `(s1)n > 0` is not `n > 0`)
                string canon(string x) {
                    foreach (var q in Enumerable.Range(0, i)) if (PRCOPY.match(B[q]) is { } cp && B.Count(l => l.StartsWith(cp.g(1) + " = ")) == 1 && !Enumerable.Range(q + 1, i - q - 1).Any(k => B[k].StartsWith(cp.g(2) + " = "))) x = word(cp.g(1)).sub("(" + B[q][(cp.g(1).Length + 3)..^1] + ")", x);
                    x = x.Replace(" ", ""); string y;
                    do {
                        y = x; x = System.Text.RegularExpressions.Regex.Replace(x, @"(?<![\w\]])\(((?:\((?:s|u)[1248]\)|\(P\))*[av]\d+)\)", "$1");
                        x = System.Text.RegularExpressions.Regex.Replace(x, @"\((s[1248]|u[1248]|P)\)((?:\((?:s8|u8|P)\))*)([av]\d+)\b", m => (m.Groups[3].Value[0] == 'a' ? s.formals().Get(m.Groups[3].Value) : s.type(m.Groups[3].Value).Item1) == m.Groups[1].Value && (m.Groups[2].Value == "" || m.Groups[1].Value is "s4" or "u4") ? m.Groups[3].Value : m.Value);      // 8-byte casts between extend a 4-byte value by its own type: the low half is the value again
                    } while (x != y);
                    while (x.StartsWith("(") && x.EndsWith(")") && pclose(x, 0) == x.Length - 1) x = x[1..^1]; return x;
                }
                string c0 = canon(C), t0 = canon(T0); if (c0 != t0 && (flip(T0) is not { } ft || canon(ft) != c0)) continue;
            }
            int j = e + 1; string? ret = null; if (j < B.Count && B[j].StartsWith("return ") && j + 1 < B.Count && B[j + 1] == "}") { ret = B[j]; j++; } if (j >= B.Count || B[j] != "}") continue;
            if (ret is not null) {
                string x = ret["return ".Length..^1]; if (j + 1 >= B.Count || !B[j + 1].StartsWith("return ")) continue; string y = B[j + 1]["return ".Length..^1];
                int q = i - 1; while (q >= 0 && !B[q].StartsWith(x + " = ")) q--; if (q < 0 || B[q] != $"{x} = {y};" || inits.ContainsKey(x) || Enumerable.Range(q + 1, i - q - 1).Any(k => word(x).Has(B[k]) || y[0] is 'a' or 'v' && B[k].StartsWith(y + " = "))) continue;
            }
            // the starts now run on the way that skips the loop as well: none may be read there (review 8)
            if (inits.Keys.Any(v => Enumerable.Range(j + 1, B.Count - j - 1).Any(k => word(v).Has(B[k])))) continue;
            o ??= s.copy(); var L = o.body; L[i] = ""; L[h] = $"while ({T}) {{"; L[e] = "}"; L[j] = ""; if (ret is not null) { L[j - 1] = ""; L[j + 1] = ret; } o.body = L;
        }
        if (o is null) return s; o.body = new(o.body.Where(l => l != "")); return o;
    }
}
