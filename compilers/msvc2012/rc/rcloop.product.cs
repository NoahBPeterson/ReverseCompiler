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
            string T0 = T; foreach (var (v, c) in inits) T0 = word(v).sub(c, T0); if (T0 != C && flip(T0) != C) continue;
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
