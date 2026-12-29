using System.Text.RegularExpressions;

/// <summary>rclow: the order of the operands of a commutative operation, which the source has only in the order its variables are named first</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>(variable with the higher number, variable with the lower number)</summary>
        public Lst<(long hi, long lo)> sorts = [];
        /// <summary>the same with the names of the text</summary>
        public List<(string hi, string lo)> named = [];
        /// <summary>how many operands were a parameter's copy (param)</summary>
        public long named1;
        /// <summary>the first operand is a parameter, though a parameter has a lower number than every variable (rc_passes.md 8), and the second one is its copy: the two changed places, the copy is the one that gets another value and the parameter stays</summary>
        // probe: read2/ch19a/q2b.cpp 15 (0x1401e0660)
        bool param(N? a, N? b, St s, long first, Func<long, long?> copyof) {
            while (a is { op: "cv" } && a.a[0]!.T.n == a.T.n) a = a.a[0]; while (b is { op: "cv" } && b.a[0]!.T.n == b.T.n) b = b.a[0];
            if (a is not { op: "r", isi: true } u || b is not { op: "r", isi: true } w || !pweb.Contains(u.i) || copyof(u.i) is not long c) return false; long v = u.i; if (c != w.i || dfn[c].Count != 1) return false;
            var d = dfn[c].First(d => d.Item1 == first).Item3; var S = B[first].S; int at = S.IndexOf(d);
            if (!dfn.Has(v) || cls.Get(v, 0) != cls.Get(c, 0) || S.Take(at).Any(t => t.kind == "def" && t.d.IsInt && t.dw == v)) return false;
            foreach (var t in sts()) { if (ReferenceEquals(t, d)) continue; foreach (var n in t.nodes()) if (n.op == "r" && n.isi && (n.i == v || n.i == c)) n.x = n.i == v ? c : v; if (t.kind == "def" && t.d.IsInt && t.dw == v) t.d = c; }
            scan(); return true;
        }
        /// <summary>how many tests widetest() changed</summary>
        public long widens;
        /// <summary>`test r8,r8` of a one-byte variable without sign and a wider value: C++ calculates `x & (1 &lt;&lt; n)` in 4 bytes, and the compiler takes the narrow test because the upper bits of one side are zero.  Written with a one-byte value on both sides the
        /// conversion is an operation of its own and has another place in the sorted order (OptLeftWeightTree 100abf60).  Option ntst: "0" off</summary>
        // probes: main/lw/bt.cpp 148 (0x140006c50); the narrowing itself: not verified in the code (which routine makes the one-byte test was not found)
        void widetest() {
            widens = 0; if (opts.Get("ntst") == "0") return;
            foreach (var s in sts().ToList()) foreach (var c in s.nodes().Where(n => n.op == "cmp" && n.i is 1 or 2).ToList()) {
                var z = c.a[1]!; while (z is { op: "cv" }) z = z.a[0]!; if (z.op != "c" || !z.x.IsInt || (Int)z.x != 0) continue; var b = c.a[0]!; while (b is { op: "cv", T.n: 1 } && b.a[0] is { T.n: 1 } u) b = u; if (b is not { op: "b", T.n: 1 } || b.i != AND) continue;
                N? wide(N? n) { while (n is { op: "cv" }) n = n.a[0]; return n is { op: "r", isi: true } && size.Get(n.i, 0) == 4 ? n : null; } bool thin(N? n) { while (n is { op: "cv", T.n: 1 }) n = n.a[0]; return n is { op: "r", isi: true, T.n: 1 } && size.Get(n.i, 0) == 1 && cls.Get(n.i, 0) == 2; }
                int at = thin(b.a[0]) && wide(b.a[1]) is not null ? 1 : thin(b.a[1]) && wide(b.a[0]) is not null ? 0 : -1; if (at < 0) continue; var w = wide(b.a[at])!; var o = b.a[1 - at]!;
                w = w.copy(); w.T = (1, 4); var L = new N("b", at == 0 ? [w, new N("cv", [o], (1, 4))] : [new N("cv", [o], (1, 4)), w], (1, 4), AND); c.a[0] = L; c.a[1] = new N("c", [], (1, 4), z.x); c.T = (1, 4); widens++;
            }
            if (widens > 0) scan();
        }
        /// <summary>`a op b` and `b op a` are one expression: FactCanonSort 100ac2c0 and OptLeftWeightTree 100abf60 sort the operands by falling keys, and of two plain variables the one with the higher symbol number has the higher key, inside one block of 2,048 numbers (full formula: rc_passes.md 8).
        /// Variables get their numbers in the order the body names them first.  The bytes show the sorted order where both variables stay alive: `mov r,a; op r,b`, `lea r,[a+b]`; `test a,b` has it the other way round.
        /// No evidence: a `lea` with rbp or r13 as index (LoFinalLower 100b00b0 and PpSsaSplitComplexLea 100e7920 exchange the registers then), and one whose result stays in the register of an operand (PpSsaMovAddToLea 100e7380
        /// may have made it from `mov; add`, base and index the other way round).  Option numb: "0" off</summary>
        // probes: runs/low/claude/pr/f25.txt (0x141797200), main/lw/e1.cpp 13, main/lw/bt.cpp 148
        void numbers() {
            sorts = []; if (opts.Get("numb") == "0") return; scan(); widetest(); long first = order[0];
            // a parameter has a lower number than every variable, and of two parameters the later one has the lower
            long? copyof(long v) { foreach (var (c, D) in dfn.Items) if (c != v && D.Count > 0 && !pweb.Contains(c)) { var d = D.FirstOrDefault(d => d.Item1 == first && d.Item3 is { kind: "def", e: { op: "r", isi: true } e } && e.i == v && size.Get(c, 0) == size.Get(v, 0)); if (d.Item3 is not null) return c; } return null; }
            void pair(N? a, N? b, bool turn) { while (a is { op: "cv", T.n: var m } && a.a[0] is { } u && u.T.n == m) a = u; while (b is { op: "cv", T.n: var m1 } && b.a[0] is { } u1 && u1.T.n == m1) b = u1; if (a is not { op: "r", isi: true } || b is not { op: "r", isi: true } || a.i == b.i || pweb.Contains(a.i) || pweb.Contains(b.i)) return; var p = turn ? (b.i, a.i) : (a.i, b.i); if (!sorts.Contains(p)) sorts.Add(p); }
            var K = new SortedSet<long>(sts().Where(s => s.k >= 0).Select(s => s.k));
            foreach (var s in sts().ToList()) {
                if (s.k < 1 || s.k >= ins.Count) continue; var V = K.GetViewBetween(0, s.k - 1); long a = V.Count == 0 ? -1 : V.Max; if (s.k - a > 40) continue; N? one = null; bool more = false; int many = 0;
                foreach (var n in s.nodes()) {
                    N? l = n.a.Count > 0 ? n.a[0] : null, m = n.a.Count > 1 ? n.a[1] : null; if (l is null || m is null || l.op is "c" or "ga" || m.op is "c" or "ga" || !(n.op == "b" && (n.i == ADD || n.i == AND || n.i == OR || n.i == XOR || n.i == MUL) || n.op == "ea" && n.mem is { s: 0, d: 0, va: null, so: null })) continue;
                    if (one is not null) more = true; one = n;
                }
                if (one is null || more) continue; long at = -1; bool turn = false;
                for (long j = a + 1; j <= s.k; j++) {
                    var x = ins[j]; if (x.ops.Count != 2 || x.ops[0].k != "r") continue;
                    if (x.mn == "lea" && x.ops[1] is { k: "m" } g && g.@base is not null && g.index is not null && g.scale == 1 && g.disp == 0) { if (g.index is "rbp" or "r13" || g.@base == x.ops[0].reg || g.index == x.ops[0].reg) many = 2; at = j; many++; }
                    else if (x.ops[1].k == "r" && x.ops[0].reg != x.ops[1].reg && x.mn == "test") { at = j; many++; turn = true; }
                    else if (x.ops[1].k == "r" && x.ops[0].reg != x.ops[1].reg && x.mn is "add" or "and" or "or" or "xor" or "imul") { many++; for (long q = j - 1; q >= 0 && q >= a && q > j - 4; q--) if (ins[q].mn == "mov" && ins[q].ops[0].k == "r" && ins[q].ops[0].reg == x.ops[0].reg) { if (ins[q].ops[1].k == "r") at = j; break; } }
                }
                if (at >= 0 && many == 1) { if (!turn && param(one.a[0], one.a[1], s, first, copyof)) named1++; pair(one.a[0], one.a[1], turn); }
            }
        }
    }
    static readonly Regex NAMED = new(@"\b[av]\d+\b"), PLAINV = new(@"^\s*(?:[su][1248]|P) (v\d+);$");
    /// <summary>names variables in front of the body in the order that gives them the numbers the bytes ask for (Lift.numbers): the order they have, with the fewest moved.  `(void)v;` makes no code, it takes the number</summary>
    public static rcread.Src numbered(rcread.Src t, List<(string hi, string lo)> sorts) {
        var own = t.decl.Select(d => PLAINV.Match(d)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet(); var seen = new List<string>();
        foreach (var x in t.body) foreach (Match m in NAMED.Matches(x)) if (m.Value[0] == 'v' && !seen.Contains(m.Value)) seen.Add(m.Value);
        var P = sorts.Where(p => own.Contains(p.hi) && own.Contains(p.lo) && seen.Contains(p.hi) && seen.Contains(p.lo)).ToList(); P = P.Where(p => !P.Contains((p.lo, p.hi))).ToList();
        if (P.Count == 0 || P.All(p => seen.IndexOf(p.lo) < seen.IndexOf(p.hi))) return t;
        var was = seen.ToList(); int turns = 0;
        while (P.Where(p => seen.IndexOf(p.lo) > seen.IndexOf(p.hi)).ToList() is { Count: > 0 } W) { if (++turns > 50) return t; var (hi, lo) = W[0]; seen.Remove(lo); seen.Insert(seen.IndexOf(hi), lo); }
        int last = seen.Count - 1; while (last >= 0 && seen[last] == was[last]) last--; int first = 0; while (seen[first] == was[first]) first++;
        // everything in front of the first moved one keeps its place by being named too
        var M = seen.Take(last + 1).ToList(); if (M.Any(v => !own.Contains(v) && M.IndexOf(v) >= first)) M = M.Where(own.Contains).ToList();
        var r = t.copy(); r.body = new(M.Where(own.Contains).Select(v => "    (void)" + v + ";").Concat(r.body)); return r;
    }
}
