/// <summary>rcloop, second part: the loops of the first text get back the index they had (option `loopix`, "0" = off).  What is undone, and what shows it:
///   LgZtripTest1 100496c0        the first test of a loop stands in front of it as well: a guard that asks for the start value what the closing test asks for the next value
///   LurHoistConverts 10049d40    the extension of a 4-byte index and of its limit leaves the loop: an index of 8 bytes behind a guard that compares 4 bytes
///   LoptCountedLoop 10157900     an index that only its step and the test read becomes a counter down to 0; LoptMakeLoopCountTemp 10157b50 makes it 8 bytes wide
///   LoptStrengthReduce 1015e900  base + index * S becomes a variable of its own; LoptInsertIVUpdates 1015e410 puts its start between the guard and the loop
///   GoptCodeMotionBlock          a value the loop does not change is computed between the guard and the loop</summary>
public static partial class rcloop {
    static readonly Rx RELAT = re.compile(@" (<=|>=|==|!=|<|>) "), NIL0 = re.compile(@"^-?0(?:u|i64|ui64)?$"), LEADS = re.compile(@"^if \((.*)\) \{\} else break;$");
    static readonly Dict<string, string> TURN = new([("<", ">"), (">", "<"), ("<=", ">="), (">=", "<="), ("==", "=="), ("!=", "!=")]);

    /// <summary>a text without the brackets around the whole of it</summary>
    static string open(string e) {
        while (e.StartsWith('(') && rcalt.match(e, 0) == e.Length - 1) e = e.Cut(1, -1);
        return e;
    }

    /// <summary>(left, relation, right) of a comparison that is not part of something larger</summary>
    public static (string a, string rel, string b)? compared(string c) {
        c = open(c);
        long d = 0; (long i, long j, string r)? at = null;
        for (long i = 0; i < c.Length; i++) {
            char x = c.At(i);
            if (x == '(') d++;
            else if (x == ')') d--;
            else if (d == 0 && x == ' ') {
                if (c.StartsAt(" && ", i) || c.StartsAt(" || ", i) || c.StartsAt(" ? ", i) || c.StartsAt(" & ", i) || c.StartsAt(" | ", i) || c.StartsAt(" ^ ", i)) return null;
                if (RELAT.match(c, i) is M m) {
                    if (at is not null) return null;
                    at = (i, m.end(), m.g(1));
                }
            }
        }
        return at is var (i0, j0, r0) ? (c.Cut(0, i0), r0, c.Cut(j0)) : null;
    }

    /// <summary>left - right and the relation of a comparison, casts looked through</summary>
    static (Lin x, string rel)? difference(Src s, string c) {
        if (compared(c) is not var (a, rel, b)) return null;
        return linear(s, a, true) is Lin A && linear(s, b, true) is Lin B ? (A.add(B, -1), rel) : null;
    }

    /// <summary>do two comparisons ask the same; pos: the values have no sign, so 0 != n is 0 less than n</summary>
    static bool alike((Lin x, string rel) p, (Lin x, string rel) q, bool pos) {
        bool turned = p.x.add(q.x, 1) is { at.Count: 0 } z && z.c == 0;
        if (p.x.same(q.x) && p.rel == q.rel || turned && TURN[p.rel] == q.rel) return true;
        return pos && (p.rel == "!=" && q.rel is "<" or ">" || q.rel == "!=" && p.rel is "<" or ">") && (turned || p.x.same(q.x));
    }

    /// <summary>type of a value; of a sum the type of its first operand</summary>
    static string? kindof(Src s, string e) {
        e = open(e);
        if (@typeof(s, e) is string t) return t;
        long d = 0;
        for (long i = 0; i < e.Length; i++) {
            char x = e.At(i);
            if (x == '(') d++;
            else if (x == ')') d--;
            else if (d == 0 && x == ' ') return i > 0 ? kindof(s, e.Cut(0, i)) : null;
        }
        return null;
    }

    /// <summary>(type, text) of the 4-byte value an extension to 8 bytes was made from; an 8-byte value stands for itself</summary>
    static (string T, string e)? extended(Src s, string x) {
        string e = open(x);
        if (e.StartsWith("(P)")) e = open(e.Cut(3));
        foreach (string c in new[] { "(s8)(u8)", "(u8)", "(s8)" }) {
            if (!e.StartsWith(c)) continue;
            string y = open(e.Cut(c.Length));
            string? t = kindof(s, y);
            if (t is "s4" or "u4") return (t, y);
            return t is "s8" or "u8" or "P" ? (t == "P" ? "s8" : t, y) : null;
        }
        string? k = kindof(s, e);
        return k is "s8" or "u8" ? (k, e) : k == "P" ? ("s8", "(s8)" + (ISV.Is(e) || e[0] == 'a' ? e : $"({e})")) : null;
    }

    static string number(Int c, string T) => str(c) + (T switch { "u4" => "u", "s8" => "i64", "u8" => "ui64", _ => "" });
    static string typed(Src s, string e, string T) => kindof(s, e) == T || NUMB.match(e) is M m && m.end() == e.Length ? e : $"({T})" + (ISV.Is(e) || ISAR.Is(e) ? e : $"({open(e)})");
    static readonly Rx ISAR = re.compile(@"^a\d+$");

    /// <summary>how a do loop counts: v = the variable that is the index (null: a new one), T its type, a first value, rel relation, n limit, d step, gone = counters that vanish,
    /// wide = the 8-byte variable whose reads are (s8)index, lim, low = the variables that only held the extended limit and start, own: the guard is the loop's first test, always: it runs at least once</summary>
    public sealed record Index(string? v, string T, string a, string rel, string n, Int d, Lst<string> gone, string? wide, string? lim, bool own, bool always, string? rest, bool zero = false, string? low = null);

    /// <summary>the only definition of a variable, and whether it stands in front of the loop</summary>
    static string? single(Loop q, string v) {
        var rx = sets(v);
        var D = q.all.Where(y => rx.Has(y)).ToLst();
        if (D.Count != 1 || rcalt.DEF.match(D[0]) is not M m || any(q.inside, y => rx.Has(y))) return null;
        return m.g(2);
    }

    /// <summary>the conjuncts of a condition; the last one is what the printer put behind the others</summary>
    static (string? first, string last) conjunct(string c) {
        c = open(c);
        if (!c.StartsWith('(')) return (null, c);
        long k = rcalt.match(c, 0);
        return c.StartsAt(" && ", k + 1) ? (c.Cut(1, k), c.Cut(k + 5)) : (null, c);
    }

    static readonly System.Text.RegularExpressions.Regex COPY1 = new(@"^(v\d+) = ((?:\((?:s|u)[1248]\)|\(P\))*[av]\d+);$");
    /// <summary>the casts of two conditions that may change a value (narrower, the other sign at the same width, a signed value widened without sign, anything cast from an expression but a widening with
    /// sign), copies made once written out and casts that give a variable its own type again taken away: a guard and a loop test that differ in them are two tests whatever their linear forms say
    /// (LgZtripTest1 100496c0 copies the test as it is; review 10, review 11 finding 3: casts on expressions, on a definition written out, on another cast)</summary>
    static bool castsdiffer(Src s, string g, string t) {
        string? ty(string v) => v[0] == 'a' ? s.formals().Get(v) : s.type(v).Item1;
        static int wid(string? t) => t switch { "s1" or "u1" => 1, "s2" or "u2" => 2, "s4" or "u4" => 4, "s8" or "u8" or "P" => 8, _ => 0 };
        static bool uns(string t) => t[0] == 'u' || t == "P";
        string ex(string x) {
            for (int round = 0; round < 3; round++) foreach (var l in s.body) if (COPY1.Match(l) is { Success: true } m && word(m.Groups[1].Value).Has(x) && s.body.Count(z => z.StartsWith(m.Groups[1].Value + " = ")) == 1) x = word(m.Groups[1].Value).sub("(" + m.Groups[2].Value + ")", x);
            x = x.Replace(" ", ""); string y;
            do {
                y = x; x = System.Text.RegularExpressions.Regex.Replace(x, @"(?<![\w\]])\(((?:\((?:s|u)[1248]\)|\(P\))*[av]\d+)\)", "$1");
                x = System.Text.RegularExpressions.Regex.Replace(x, @"\((s[1248]|u[1248]|P)\)((?:\((?:s8|u8|P)\))*)([av]\d+)\b", m => ty(m.Groups[3].Value) == m.Groups[1].Value && (m.Groups[2].Value == "" || m.Groups[1].Value is "s4" or "u4") ? m.Groups[3].Value : m.Value);      // 8-byte casts between extend a 4-byte value by its own type: the low half is the value again
            } while (x != y);
            return x;
        }
        HashSet<string> odd(string x0) {
            string x = ex(x0); var R = new HashSet<string>();
            for (int k = 0; k < x.Length; k++) {
                if (CAST1.Match(x, k) is not { Success: true } cm || cm.Index != k) continue;
                string c = cm.Groups[1].Value; int o = k + cm.Length; string opnd;
                // the operand: further casts, then a variable, a number or a group in parentheses
                int o2 = o; while (CAST1.Match(x, o2) is { Success: true } c2 && c2.Index == o2) o2 += c2.Length;
                if (o2 < x.Length && x[o2] == '(') { int d = 0, q = o2; for (; q < x.Length; q++) { if (x[q] == '(') d++; else if (x[q] == ')' && --d == 0) break; } opnd = x[o..Math.Min(q + 1, x.Length)]; }
                else { int q = o2; while (q < x.Length && (char.IsLetterOrDigit(x[q]) || x[q] == '_')) q++; opnd = x[o..q]; }
                // casts to 1, 2 or 4 bytes: a narrower value, or the other sign at the same width; an 8-byte cast of a variable only when it changes the sign (review 12: `v < (u8)a0` for an 8-byte a0, d5)
                bool lone = RDIDB.IsMatch(opnd); string? tv = lone ? ty(opnd) : null; int wc = wid(c), wv = wid(tv);
                if (wc == 8) { if (lone && wv == 8 && uns(c) != uns(tv!) || lone && wv is 1 or 2 or 4 && tv![0] == 's' && uns(c)) R.Add(c + opnd); continue; }
                if (wc is not (1 or 2 or 4)) continue;
                if (!lone || wv == 0 || wc < wv || wc == wv && uns(c) != uns(tv!)) R.Add(c + opnd);
            }
            return R;
        }
        // a sum or difference computed in 4 bytes on one side and in 8 on the other: two tests, whatever their linear forms (review 12: `a0 + 1 > 0` against `(s8)a0 + 1i64`, d3, d8)
        HashSet<int> widths(string x0) {
            string x = ex(x0); var W = new HashSet<int>();
            foreach (var side in System.Text.RegularExpressions.Regex.Split(x, @"<=|>=|==|!=|<|>|&&|\|\|")) {
                string t = side; while (t.StartsWith("(") && t.EndsWith(")") && rcloop_pclose(t, 0) == t.Length - 1) t = t[1..^1];
                var terms = new List<string>(); int d = 0, st = 0;
                for (int k = 0; k <= t.Length; k++) { if (k < t.Length) { char ch = t[k]; if (ch == '(') d++; else if (ch == ')') d--; if (d != 0 || !(ch is '+' or '-') || k == st || t[k - 1] is '*' or '/' or '(') continue; } terms.Add(t[st..k]); st = k + 1; }
                if (terms.Count < 2) continue;
                bool e8(string u) => System.Text.RegularExpressions.Regex.IsMatch(u, @"^\((?:s8|u8|P)\)") || u.EndsWith("i64") || RDIDB.IsMatch(u) && wid(ty(u)) == 8;
                W.Add(terms.Any(e8) ? 8 : 4);
            }
            return W;
        }
        var wg = widths(g); var wt = widths(t);
        if (wg.Count > 0 && wt.Count > 0 && !wg.SetEquals(wt)) return true;
        return !odd(g).SetEquals(odd(t));
    }
    static int rcloop_pclose(string e, int open) { int d = 0; for (int i = open; i < e.Length; i++) { if (e[i] == '(') d++; else if (e[i] == ')' && --d == 0) return i; } return -1; }
    static readonly System.Text.RegularExpressions.Regex CAST1 = new(@"\(((?:s|u)[1248]|P)\)"), RDIDB = new(@"^[av]\d+$");
    static readonly Rx FRONT = re.compile(@"^\((?:s8|u8|s4|u4)\)(?=\()"), ONEMORE = re.compile(@"^(.*) \+ 1(?:u|i64|ui64)?$"), BYSTEP = re.compile(@"^(.*) (>>|/) (\d+)(?:u|i64|ui64)?$");
    /// <summary>the count of a loop with a step d above 1 (LoptCountCalculator 1008b4c0): (n - a - 1) / d + 1 without a sign, d a power of two as a shift; for `<=` with a constant start (n - a + d) / d.
    /// -> (what is divided, what makes it the count of the loop with step 1, d)</summary>
    static (string e, Int c, Int d)? bystep(string x) {
        static string bare(string y) {
            for (string z = ""; z != y;) {
                z = y; y = FRONT.sub("", y);
                if (y.StartsWith('(') && rcalt.match(y, 0) == y.Length - 1) y = y.Cut(1, -1);
            }
            return y;
        }
        x = bare(x);
        bool one = ONEMORE.match(x) is M m && outer(m.g(1)) is var o1 && !o1.Contains(" >> ") && !o1.Contains(" + ");
        if (one) x = bare(ONEMORE.match(x)!.g(1));
        if (BYSTEP.match(x) is not M p) return null;
        string e = p.g(1), sums = outer(e);
        if (p[2] == "/" && (sums.Contains(" + ") || sums.Contains(" - "))) return null;
        Int k = num(p.g(3)), d = p[2] == ">>" ? (Int)1 << (int)k : k;
        return d < 2 ? null : (bare(e), one ? 1 : 1 - d, d);
    }

    /// <summary>is v a counter whose guard is `v > 0` and whose loop test is `v != 0`, started once and read nowhere else?  The source's own `for (; n > 0; --n)` tests `n > 0` in the loop as well: two different tests
    /// are the pass's (LoptCountedLoop 10157900).  The index started at 0, so the count is the limit itself, extended to 8 bytes in front of the guard (LurHoistConverts 10049d40)</summary>
    // probe: runs/low/claude/pr/B_neg3.cpp z1, z2
    static readonly Rx STEPS = re.compile(@"^(v\d+) = \(P\)\(\(s8\)(v\d+) \+ \d+i64\);$");
    static bool raised(Src s, string v) {
        var rw = word(v); var U = s.body.Where(y => rw.Has(y)).ToLst();
        if (U.Count != 4 || !U[0].StartsWith($"{v} = (s8)") || U[1] != $"if ({v} > 0i64) {{" || U[2] != $"{v} = {v} - 1i64;" || U[3] != $"}} while ({v} != 0i64);") return false;
        // the index was widened because the address of a load or store read (s8)i; an address that is only handed on leaves a 4-byte count (z1), so the 8 bytes would be the source's own (z2)
        long e = s.body.Index(U[3]), a = range(e, -1, -1).FirstOrDefault(k => s.body[k] == "do {", 0);
        return s.body.Cut(a, e).Any(y => STEPS.match(y) is M m && m[1] == m[2] && re.compile($@"\*\(\w+\*\)\(*(?:\(s8\))?{m.g(1)}\b") is var D && s.body.Cut(a, e).Any(z => D.Has(z)));
    }
    /// <summary>the extended limit of such a loop gets a 4-byte variable: the value was read once, in front of the loop (an argument of an expanded function: `copy(0, size(), p)`)</summary>
    static Src widelimit(Src s) {
        foreach (string d in s.decl.ToLst()) {
            if (d.StartsWith("s8 ") && plain(d.Cut(3, -1)) is var v && ISV.Is(v) && raised(s, v)) {
                long i = range(s.body.Count).First(k => s.body[k].StartsWith($"{v} = "));
                if (extended(s, rcalt.DEF.match(s.body[i])!.g(2)) is not ("s4", var e) || ISV.Is(plain(e))) continue;
                var o = s.copy(); string n = o.@new();
                o.decl.Add($"s4 {n};"); o.body[i] = $"{n} = {e};"; o.body.Insert((int)i + 1, $"{v} = (s8){n};");
                s = o;
            }
        }
        return s;
    }

    static readonly Rx NARROW = re.compile(@"^\(([su][12])\)(?:\([su][12]\))?(\d+) (<=|>=|==|!=|<|>) (?:\([su][12]\))?\*\(([su][12])\*\)(.*)$"), FIELD = re.compile(@"^\(([su]4)\)\*\(([su][12])\*\)(.*)$");
    static Index? index(Loop q, Func<string, bool> use, out string why) {
        var s = q.s; why = "";
        string? gc = q.G is var (gl, gi) ? rcalt.cond(gl[gi]) : null;
        if (compared(q.test) is not var (l, rel, r)) { why = "test"; return null; }

        // SzoResizeCmp 10142bc0: `0 < (unsigned)p->n` with a field of 1 or 2 bytes is asked in the width of the field in front of the loop, where the index is a constant; the test in the loop keeps 4 bytes
        if (gc is not null && use("size") && NARROW.match(gc) is M m0 && r.Replace("volatile ", "") is var f0 && FIELD.match(f0) is M m1 && m1.g(2)[1] == m0.g(1)[1] && m1.g(3) == m0.g(5)) { gc = $"({m1[1]}){m0[2]} {m0[3]} {f0}"; r = f0; }
        // the guard (or its last conjunct) against the comparison `a rel n`; names of variables that go away are written out
        (bool own, string? rest) guards(string a, string rl, string n, bool pos, params (string v, string e)[] known) {
            if (gc is null) return (false, null);
            foreach (bool whole in new[] { true, false }) {
                var (f, c0) = whole ? (null, gc) : conjunct(gc);
                if (!whole && f is null) break;
                foreach (long k in range(1, known.Length + 1)) {   // the index's start alone, then the limit's definition as well: on both sides
                    string c = c0, n1 = n;
                    foreach (var (v, e) in known.Take((int)k)) { var rx = word(v); (c, n1) = (rx.sub(_ => $"({e})", c), rx.sub(_ => $"({e})", n1)); }
                    if (castsdiffer(s, c, $"{a} {rl} {n1}")) continue;         // review 10: a cast that changes a variable's value on one side only makes two tests (runs/low/review10/rt.cpp q2-q5, rt4.cpp p6-p9)
                    if (difference(s, c) is var (x, gr) && linear(s, a, true) is Lin A && linear(s, n1, true) is Lin N && alike((x, gr), (A.add(N, -1), rl), pos)) return (true, f);
                }
            }
            return (false, null);
        }

        // the 4-byte value of an extended one, also when the extended one stands in a variable
        (string T, string e)? first(string e) => extended(s, e) is ("s4" or "u4", _) and var y1 ? y1 : ISV.Is(plain(e)) && single(q, plain(e)) is string d1 && extended(s, d1) is ("s4" or "u4", _) and var y2 ? y2 : null;
        string lv = plain(l);
        // LoptCountedLoop 10157900 makes a counter of its own: started in the landing pad, read by its step and the test alone. Read anywhere else, or started further away,
        // the variable is the source's index and runs down to 0 itself (limit 0 and step -1: the pass leaves such a loop alone).
        // An 8-byte variable whose start is the zero extension of 4 bytes is the pass's counter in any case: LurLinearTestWithAnalysis 10088d90 takes no `!=` (only for the vectorizer, flag tls+0xf5ad set
        // by VNF_Init 10164c60), so LurHoistConverts widens no unsigned index that runs to `!= 0`
        // .. or the start stands in front of the guard, which reads the counter itself: `n = (s8)limit; if (n > 0) { do { .. n = n - 1; } while (n != 0); }` (`widelimit`)
        bool counter(string v) { var rw = word(v); return (use("far") && raised(s, v) || !q.far.Has(v) && !q.after(v)) && count(q.inside, y => rw.Has(y)) == 1; }
        if (NIL0.Is(plain(r)) && rel == "!=" && q.iv.TryGet(lv, out var iv) && iv.d == -1 && s.type(lv).Item1 is "P" or "s8" or "u8" && (counter(lv) || !use("self") || extended(s, q.init(lv)) is ("u4", _))) {
            var rx = word(lv);
            if (q.far.Has(lv) && !(use("far") && raised(s, lv))) { why = "count starts further away"; return null; }
            if (!counter(lv)) { why = "count is read"; return null; }
            string x = q.init(lv); Int step = 1, plus = 0; bool by = false;
            if (bystep(x) is var (xe, xc, xd)) (x, plus, step, by) = (xe, xc, xd, true);
            if (linear(s, x, true)?.add(new Lin(c: plus), 1) is not Lin X) { why = "count start"; return null; }
            if ((by || use("pair")) && X.c > (Int)long.MaxValue) X = X.add(new Lin(c: (Int)1 << 64), -1);        // n + 0xffffffffffffffff is n - 1
            else if (X.c > int.MaxValue && (by ? kindof(s, x) is "u4" : use("pair") && extended(s, x) is ("u4", _))) X = X.add(new Lin(c: (Int)1 << 32), -1);
            if (X.at.Count == 0) return new(null, "s4", "0", "<", str(X.c), 1, [lv], null, null, false, X.c > 0, null);
            if ((extended(s, x) ?? (by && kindof(s, x) is ("s4" or "u4") and string k4 ? (k4, open(x)) : null)) is not var (T, e)) { why = "count type"; return null; }
            bool zero = T == "u4";                                 // LoptInit 1015bbf0 counts in 8 bytes without a sign: a 4-byte count gets a zero extension there.
            if (gc is null) { why = "count without guard"; return null; }
            foreach (bool whole in new[] { true, false }) {
                var (f, c) = whole ? (null, gc) : conjunct(gc);
                if (!whole && f is null) break;
                bool self = rx.Has(c);
                if (compared(self ? rx.sub(_ => $"({x})", c) : c) is not var (ga, gr, gb)) continue;
                foreach (var (a, rl, n) in new[] { (ga, gr, gb), (gb, TURN[gr], ga) }) {
                    if (rl is not ("<" or "<=" or "!=") || linear(s, a, true) is not Lin A || linear(s, n, true) is not Lin N) continue;
                    // LoptCalcLoopLength 10162900: `!=` has a count when the step is 1 or -1, whatever start and limit are (LoptOverflowIV 1015b100 only decides whether the index may be widened).
                    // From 0 the guard is the same as that of `<` without a sign; a count with a sign extension is an index with a sign, which `<` would show in the guard
                    string rr = rl;
                    if (rl == "!=" && A.at.Count == 0 && A.c == 0 && T != "s4") (T, rr) = (T == "s8" ? "u8" : T, "<");
                    else if (rl == "!=" && (!use("noteq") || step != 1)) continue;
                    if (!N.add(A, -1).add(new Lin(c: rl == "<=" ? 1 : 0), 1).same(X)) continue;
                    // with a step the guard reads the extended limit and the count takes it apart: the extension is LurWidenComparison's
                    if (by && T is "s8" or "u8" && ISV.Is(plain(n)) && single(q, plain(n)) is string dn && extended(s, dn) is ("s4" or "u4", _) and var (tn, en) && (A.at.Count == 0 || first(a) is var (tm2, _) && tm2 == tn))
                        return new(null, tn, A.at.Count == 0 ? str(A.c) : typed(s, first(a)!.Value.e, tn), rr, typed(s, en, tn), step, [lv], null, plain(n), true, false, f, false);
                    // start and limit are both sign extensions of 4-byte values: LurHoistConverts 10049d40 widened an index with a sign, the count was made from the widened ends
                    if (!by && T == "s8" && use("pair") && first(n) is ("s4", var e4) && (A.at.Count == 0 || first(a) is ("s4", _)))
                        return new(null, "s4", A.at.Count == 0 ? str(A.c) : typed(s, first(a)!.Value.e, "s4"), rr, typed(s, e4, "s4"), step, [lv], null, ISV.Is(plain(n)) ? plain(n) : null, true, false, f, false,
                            A.at.Count > 0 && ISV.Is(plain(a)) ? plain(a) : null);
                    // a sign extension was there before: LurWidenComparison 1019b800 made it because an address of a load or store read (s8)i
                    // with a step and a guard on 4 bytes with a sign the count's extension is most likely LurHoistConverts' as well.  No proof: the widening makes guard and test 8 bytes wide, and PpSsaSrcTest 1007fd00 / PpSsaCmp 1007ec40
                    // cut the guard back to 4, for an 8-byte index of the source too (probes ch09a m11, v2, y2)
                    if (by && T == "s8" && use("narrow") && kindof(s, n) == "s4" && extended(s, x) is null or ("s8", _) && (A.at.Count == 0 || first(a) is ("s4", _)))
                        return new(null, "s4", A.at.Count == 0 ? str(A.c) : typed(s, first(a)!.Value.e, "s4"), rr, typed(s, open(n), "s4"), step, [lv], null, null, true, false, f, false);
                    if (by && rl == "!=") zero = false;            // n != 0 in front of the loop: the index has no sign, so its extension is the loop's own
                    if (zero && kindof(s, n) is "s4" && !self && (rl != "!=" || !use("noteq"))) T = "s4";
                    string a1 = A.at.Count == 0 ? str(A.c) : typed(s, shortened(s, a), T), n1 = self ? typed(s, e, T) : typed(s, shortened(s, n), T);
                    return new(null, T, a1, rr, n1, step, [lv], null, null, true, false, f, zero);
                }
            }
            why = "count and guard differ"; return null;
        }
        foreach (var (x, rl, y) in new[] { (l, rel, r), (r, TURN[rel], l) }) {
            string v = plain(x);
            if (!q.iv.TryGet(v, out iv) || s.type(v).Item1 is not string tv || tv is not ("P" or "s8" or "u8" or "s4" or "u4")) continue;
            string a = q.init(v), n = y, T = tv == "P" ? "s8" : tv; string? lim = null, wide = null;
            var A = linear(s, a, true);
            if (A is null) { why = "start"; return null; }
            if (q.far.Has(v)) { if (tv == "P") { why = "pointer"; return null; } }
            else if (tv is "P" or "s8" or "u8") {                  // LurHoistConverts: both sides were 4 bytes wide
                string m = open(y), pm = plain(y);
                if (ISV.Is(pm) && s.type(pm).Item1 is not ("s4" or "u4") && single(q, pm) is string dm) (m, lim) = (dm, pm);      // a 4-byte limit that is a variable is the source's own
                if (linear(s, m, true) is not Lin M) { why = "limit"; return null; }
                if (M.at.Count == 0) {
                    if (A.at.Count == 0) (T, n, a, wide) = ("s4", str(M.c), str(A.c), v);
                    else if (extended(s, a) is ("s4" or "u4", _) and var (ta, ea)) (T, n, a, wide) = (ta, str(M.c), ea, v);
                    else if (tv == "P") { why = "pointer"; return null; }
                }
                else if (extended(s, m) is ("s4" or "u4", _) and var (tm, em)) {
                    string? ea = A.at.Count == 0 ? str(A.c) : extended(s, a) is var (ta, e2) && ta == tm ? e2 : null;
                    if (ea is null) { why = "wide start"; return null; }
                    (T, n, a, wide) = (tm, em, ea, v);
                }
                else {
                    if (tv == "P" && A.at.Count > 0) { why = "pointer"; return null; }
                    lim = null; n = typed(s, y, T); a = A.at.Count == 0 ? str(A.c) : a;
                    if (tv == "P") wide = v;
                }
            }
            var known = new Lst<(string, string)> { (v, q.init(v)) };
            if (ISV.Is(plain(y)) && single(q, plain(y)) is string ly) known.Add((plain(y), ly));
            var (own, rest) = guards(q.init(v), rl, n, T[0] == 'u', [.. known]);
            bool always = linear(s, n, true) is { at.Count: 0 } K && A.at.Count == 0 && rl switch { "<" => A.c < K.c, "<=" => A.c <= K.c, "!=" => A.c != K.c, ">" => A.c > K.c, ">=" => A.c >= K.c, _ => false };
            return new(wide is null ? v : null, T, a, rl, n, iv.d, [v], wide, lim, own, always, rest);
        }
        why = "no index: " + hidden(q, l, r); return null;
    }

    /// <summary>why the sides of a test hold no index, for the census</summary>
    static string hidden(Loop q, string l, string r) {
        string best = "no variable";
        foreach (string x in new[] { plain(l), plain(r) }) {
            if (!ISV.Is(x) && !ISAR.Is(x)) continue;
            var rx = sets(x); var D = q.inside.Where(y => rx.Has(y)).ToLst();
            string w = D.Count == 0 ? "" : D.Count > 1 ? "several definitions" : SDEF.match(D[0]) is not M m ? "definition with a call or in a test" :
                ASTEP.match(plain(m.g(2))) is not M p || p[1] != x ? "no constant step" : !q.n.b!.Any(y => y.line && y.h == D[0]) ? "step in a branch" : "";
            if (D.Count == 1 && w == "") {
                var ini = q.all.Where(y => rx.Has(y) && y != D[0]).ToLst(); long j = next(range(q.n.b!.Count).Where(k => q.n.b![k].line && q.n.b[k].h == D[0]));
                var rw = word(x);
                Nd? around = null; foreach (var (L, i, _) in rcalt.walk(q.t)) if (rcalt.isif(L[i]) && (ReferenceEquals(L[i].b, q.L) || ReferenceEquals(L[i].e, q.L))) around = L[i];
                bool jump = q.L.Cut(max(0, q.i - 6), q.i).Any(y => rcalt.isif(y) && y.e is null && y.b!.Count == 1 && y.b[0].line && y.b[0].h.StartsWith("goto "));
                w = any(rcalt.lines(q.n.b!.Cut(j + 1)), y => rw.Has(y)) ? "read behind its step" : ini.Count != 1 ? $"{(ini.Count == 0 ? "no" : "several")} starts" :
                    around?.e is not null ? "guard with an else" : jump ? "guard is a jump" : "start further away";
            }
            if (w != "") best = w;
        }
        return best;
    }
    /// <summary>the 4-byte value itself where only its extension stands</summary>
    static string shortened(Src s, string e) => extended(s, e) is ("s4" or "u4", _) and var (_, x) ? x : open(e);

    /// <summary>elements of size 1: was the address base + i + k written at each access?  LoptStrengthReduce 1015e900 and LoptCombineInductionVariables 1015f1c0 leave the stepped pointer on another offset than for
    /// `p = base + i` with p[k] at each access: a variable: on the second offset that is not 0, in the order of the block, or on 0 when there is only one of them; written out: on the first one, with two arrays on 0.
    /// For elements of 2, 4 and 8 bytes both give the same bytes (probe unr/size.cpp, 24 pairs)</summary>
    static bool written(Lst<(long u, Nd n)> body, string v, Int c, Int D, long j) {
        var rx = re.compile($@"(\*\([suf]\d\*\)\(*(?:\(s8\))?)?\b{v}\b(?: \+ (-?\d+)i64)?"); var M = new Lst<Int>();
        foreach (var (u, n) in body)
            foreach (string z in rcalt.lines(new([n])))
                foreach (var m in rx.finditer(z)) {
                    if (m[1] is null) return false;
                    Int k = c + (u > j ? D : 0) + (on(m[2]) ? int128(m.g(2)) : 0);
                    if (k != 0 && !M.Contains(k)) M.Add(k);
                }
        return M.Count > 0 && c != (M.Count > 1 ? M[1] : 0);
    }

    /// <summary>the reads of an address variable written out: v = base + index * S + c</summary>
    static string spelled(string ln, string v, string t, string e, Int c) => re.sub($@"(\(s8\))?\b({v})\b(?: \+ (-?\d+)i64)?", m => {
        Int k = c + (on(m[3]) ? int128(m.g(3)) : 0);
        string x = k == 0 ? $"({e})" : $"({e} + {k}i64)";
        return on(m[1]) || t == "s8" ? x : t == "P" ? $"((P){x})" : $"(({t}){x})";
    }, ln);
    static Nd every(Nd n, Func<string, string> f) => n.line ? new(f(n.h)) : new(f(n.h), new(n.b!.Select(y => every(y, f))), n.e is null ? null : new(n.e.Select(y => every(y, f))), f(n.z!));

    /// <summary>do two ways end alike: the statements behind the loop inside its guard are the ones behind the guard (tail merging undone in the text)</summary>
    static bool ends(Lst<Nd> tail, Lst<Nd> rest, bool last) {
        if (tail.Count == 0) return true;
        if (tail.Count == 1 && tail[0].line && GOLABEL.match(tail[0].h) is M m) return rest.Count > 0 && rest[0].line && rest[0].h == m[1] + ": ;";
        var T = tail.Copy();
        if (last && T[-1L].line && T[-1L].h == "return;" && !(rest.Count > 0 && rest[-1L].line && rest[-1L].h == "return;")) T.Pop();
        else if (!(T[-1L].line && (T[-1L].h.StartsWith("return") || T[-1L].h.StartsWith("goto ")))) return false;
        else if (rest.Count > T.Count) rest = rest.Cut(0, T.Count);
        return T.Count == rest.Count && rcalt.lines(T) == rcalt.lines(rest);
    }

    /// <summary>`if (..) goto L;`</summary>
    static bool jumps(Nd y) => rcalt.isif(y) && y.e is null && y.b!.Count == 1 && y.b[0].line && y.b[0].h.StartsWith("goto ");
    /// <summary>do the statements behind the loop inside its guard do nothing when the loop is skipped?  GoptConstantFoldCompareBlk 101119f0 leads a way past a later compare whose answer
    /// it knows: `v = -1; for (..) ..; if (v != -1) ..` with the start value of v on the way that skips the loop.  So they stand behind the guard</summary>
    static bool idle(Loop q, Lst<Nd> tail) {
        if (tail.Count == 0 || q.G is not var (gl, gi)) return false;
        foreach (var y in tail) {
            string? c = rcalt.isif(y) && y.e is null ? rcalt.cond(y) : null;
            if (c is null) return false;
            c = open(c); bool no = false;
            while (c.StartsWith("!(") && rcalt.match(c, 1) == c.Length - 1) { c = open(c.Cut(1)); no = !no; }
            if (difference(q.s, c) is not var (x, rel) || rel is not ("==" or "!=")) return false;
            foreach (var (k, (n, _)) in x.at.Items.ToLst()) {
                if (!ISV.Is(k) || q.start(k, gl, gi) is not string a || linear(q.s, rcalt.DEF.match(a)!.g(2), true) is not { at.Count: 0 } z) return false;
                x = new(new(x.at.Items.Where(p => p.k != k)), x.c + n * z.c);
            }
            if ((x.c == 0) == (rel == "==") != no) return false;       // the answer has to be no
        }
        return true;
    }

    /// <summary>a variable with one constant step per turn: step, place of the step in the body, first value, the line that sets it (null: a parameter)</summary>
    sealed record Moving(Int D, long j, string a, string? ini);
    static readonly Rx EXITS = re.compile(@"\b(?:return|goto)\b"), MOVE = re.compile($"^{V}$"), BASE = re.compile($@"^(?:{V}|&\w+)$"), VARS = re.compile($@"\b{V}\b"), ASTEP = re.compile($@"^({V}) ([+-]) ({NUM})$"), SDEF = re.compile($"^({V}) = (.*);$");
    static Dict<string, Moving> moving(Loop q) {
        var r = new Dict<string, Moving>();
        foreach (var (j, x) in enumerate(q.n.b!)) {
            if (!x.line || SDEF.match(x.h) is not M m || ASTEP.match(plain(m.g(2))) is not M p || p[1] != m[1]) continue;
            string v = m.g(1); var rx = sets(v);
            Int d = num(p.g(3)) * (p[2] == "+" ? 1 : -1);
            if (count(q.inside, y => rx.Has(y)) != 1) continue;
            var ini = q.all.Where(y => rx.Has(y) && y != x.h).ToLst();
            if (v[0] == 'a') { if (ini.Count == 0 && !any(q.all, y => y.Takes(v))) r[v] = new(d, j, "(s8)" + v, null); continue; }
            if (ini.Count != 1 || rcalt.DEF.match(ini[0]) is not M k) continue;
            if (!q.L.Cut(null, q.i).Concat(q.G is var (gl, gi) ? gl.Cut(null, gi) : []).Any(y => y.line && y.h == ini[0])) continue;
            r[v] = new(d, j, k.g(2), ini[0]);
        }
        foreach (string v in q.far) r[v] = new(q.iv[v].d, q.iv[v].j, q.init(v), q.iv[v].ini);
        return r;
    }

    static Src? indexed(Loop q, Src s, Lst<Nd> b, string v, string w, Int c, long at, long j) {
        var M = moving(q); var dv = sets(v); var (rv, rw) = (word(v), word(w));
        var ini = s.body.Where(y => dv.Has(y) && !q.inside.Contains(y)).ToLst();
        if (ini.Count != 1 || SDEF.match(ini[0]) is not M z || !(plain(z.g(2)) is "0" or "0i64" or "0ui64") || c <= 0) return null;
        string? i = M.Items.Where(x => x.v.D == 1 && s.type(x.k).Item1 is "u4" or "s4" && plain(x.v.a) is "0" or "0u").Select(x => x.k).FirstOrDefault();
        if (i is null || count(s.body, y => rv.Has(y)) != count(q.inside, y => rv.Has(y)) + 1) return null;
        string I = s.type(i).Item1 == "u4" ? $"(s4){i}" : i, T = s.type(v).Item1!, one = $"(({T})((s8)({I}) * {c}i64))", next1 = $"(({T})((s8)({I} + 1) * {c}i64))";
        if (range(M[i].j, at).Any(x => x > M[i].j && flatten([b[x]]).Any(y => rv.Has(y) || rw.Has(y)))) return null;
        var o = s.copy(); var gone = new HashSet<string> { ini[0], b[j].h, b[at].h };
        o.body = new(o.body.Where(y => !gone.Contains(y)).Select(y => rv.sub(_ => one, rw.sub(_ => next1, y))));
        o.decl = new(o.decl.Where(y => !rv.Has(y) && !rw.Has(y)));
        return o;
    }
    /// <summary>`w = v + c; .. reads of w ..; v = w;` in a loop: the next value stands in a register of its own.  LoptCombineInductionVariables 1015f1c0 writes the address of the next
    /// element as the stepped variable + c, the step takes the same sum (GoptOptimizeBlock).  A constant behind the extension of the index would stand in the address instead: the source extended the
    /// sum, `a[(int)i + 1]`.  With a counter i of 4 bytes that starts at 0 and steps by 1 the index is written out, else v + c at every read, v = v + c at the end</summary>
    static Src unchained(Src s) {
        var t = rcalt.parse(s.body);
        foreach (var (L, i, _) in rcalt.walk(t).Where(w => !w.L[w.i].line && w.L[w.i].h == "do {").ToLst()) {
            var b = L[i].b!; Lst<string> inside = [.. flatten(b)];
            foreach (var (j, x) in enumerate(b)) {
                if (!x.line || SDEF.match(x.h) is not M m || ASTEP.match(plain(m.g(2))) is not M p || p[1] == m[1]) continue;
                string w = m.g(1), v = p.g(1); if (w[0] != 'v') continue;
                var (rw, dw, dv) = (word(w), sets(w), sets(v));
                if (count(s.body, y => dw.Has(y)) != 1 || count(inside, y => dv.Has(y)) != 1 || count(s.body, y => rw.Has(y)) != count(inside, y => rw.Has(y)) + (rw.Has(L[i].z ?? "") ? 1 : 0)) continue;
                long at = next(range(b.Count).Where(j => b[j].line && SDEF.match(b[j].h) is M q && q[1] == v && plain(q.g(2)) == w), -1L);
                if (at < 0 || range(at + 1, b.Count).Any(j => flatten([b[j]]).Any(y => rw.Has(y))) || rw.Has(L[i].z ?? "")) continue;
                if (flatten(b.Cut(0, j)).Any(y => rw.Has(y)) || s.type(w) is not (string T, false)) continue;
                var o = s.copy(); string rep = $"(({T})({m.g(2)}))"; Int c = num(p.g(3)) * (p[2] == "+" ? 1 : -1);
                if (new Loop(s, t, L, i) is { ok: true } q && indexed(q, s, b, v, w, c, at, j) is Src n) return unchained(n);
                long d = next(range(o.body.Count).Where(k => dw.Has(o.body[k])));
                o.body = new(o.body.Select((y, k) => k == d ? y : rw.sub(_ => rep, y))); o.body.Del(d); o.decl = new(o.decl.Where(y => !rw.Has(y)));
                return unchained(o);
            }
        }
        return s;
    }

    /// <summary>a 4-byte sum as an address holds it: extended as a whole, one atom</summary>
    static Lin? whole(Src s, string e) { try { return lin(s, $"(s8)({e})"); } catch (Exception x) when (isValue(x)) { return null; } }
    /// <summary>a read of the address v with its offset</summary>
    static Rx rx0(string v) => re.compile($@"(?:\(s8\))?\b{v}\b(?: \+ (-?\d+)i64)?");
    /// <summary>can the stepped pointer v come from an index?  LoptFindCandidates 1010e7f0 makes every element address + constant of a load or store a stepped variable of its own (kind 1),
    /// LoptInsertIVUpdates 1015e410 writes the starts to the end of the landing pad, the last one found first; LoptCombineInductionVariables 1015f1c0 takes them from the end of the pad
    /// (a stack, GoptListPush / GoptListPop): the address in hand absorbs the next one only when that has fewer uses, the step counts as one, else the next one absorbs it and goes on with the
    /// uses of both.  The element's own address comes last.  known: c is the place of the pointer in the element, else the element may start anywhere.
    /// D: the step; the scheduler may have put it in front of some reads, whose offsets are smaller by it.  A struct copy is one address for the pass (kind 3)</summary>
    static bool chosen(Loop q, string v, Int c, Int D, bool known) => chosen(q, v, c, D, known, false) || chosen(q, v, c, D, known, true);
    static readonly Rx COPY = re.compile(@"^\*\(\w+\*\)[^=]* = \*\(\w+\*\)[^=]*;$"), LOADED = re.compile($@"^({V}) = \*\(\w+\*\)[^=]*;$"), STORED = re.compile($@"^\*\(\w+\*\)[^=]* = ({V});$");
    static bool chosen(Loop q, string v, Int c, Int D, bool known, bool whole) {
        var rx = rx0(v); var st = sets(v); bool behind = false;
        Lst<Int> order = []; var uses = new Dict<Int, long>(); var part = new Set<Int>();
        var held = new Set<string>(q.inside.Select(y => LOADED.match(y)?.g(1) ?? "").Where(x => x != "" && q.inside.Any(y => STORED.match(y)?.g(1) == x)));      // a value only carried from place to place
        foreach (string y in q.inside) {
            if (st.Has(y)) { behind = true; continue; }
            bool copy = whole && (COPY.Has(y) || LOADED.match(y) is M l && held.Has(l.g(1)) || STORED.match(y) is M w && held.Has(w.g(1)));
            foreach (M m in rx.finditer(y)) {
                Int r = (on(m[1]) ? int128(m.g(1)) : 0) + (behind ? D : 0);
                if (!uses.Has(r)) { uses[r] = 0; order.Add(r); }
                uses[r]++;
                if (copy) part.Add(r);
            }
        }
        if (whole) {                                               // the fields of a copy belong to its first one
            if (part.Count < 2) return false;
            Int first = part.Min();
            foreach (Int r in part.Where(r => r != first).ToLst()) { uses.Pop(r); order = new(order.Where(z => z != r)); }
        }
        if (order.Count < 2 && uses.Has(0)) return true;
        foreach (Int? el in known ? [(Int?)-c] : order.Select(r => (Int?)r).Append(null)) {
            Int? hand = null; long n = 0;
            foreach (Int? r in order.Where(r => r != el).Select(r => (Int?)r).Append(el)) {
                if (r is not Int k) continue;
                long u = uses.Get(k, 0) + 1;
                if (hand is null) (hand, n) = (k, u);
                else if (u < n) n += u - 1;
                else (hand, n) = (k, n + u - 1);
            }
            if (hand == 0) return true;
        }
        return false;
    }

    static readonly Rx NEGATED = re.compile(@"^\(?-((?:\(s8\))?\(?(?:\(s8\))?[av]\d+\)?)\)?$"), NEGATED2 = re.compile(@"^-(\d+)i64 - ((?:\(s8\))?\(?(?:\(s8\))?[av]\d+\)?)$");
    /// <summary>-base, or -K - base (the stepped address kept a member's distance K, which went into the difference): the sum behind the minus</summary>
    static Lin? negated(Src s, string e) => NEGATED.match(e) is M m ? linear(s, m.g(1)) : NEGATED2.match(e) is M n && linear(s, n.g(2)) is Lin X ? X.add(new Lin { c = int64(n.g(1)) }, 1) : null;
    /// <summary>the sum of a difference d and the stepped address v; bare: two operands of a longer sum</summary>
    static string paired(string d, string v, bool bare) => $@"{(bare ? @"(?<=[(] ?|[+] )" : @"\(")}(?:\(s8\))?({d}|{v}) \+ (?:\(s8\))?({d}|{v})\b(?: \+ (-?\d+)i64)?{(bare ? @"(?! \*)" : @"\)")}";
    /// <summary>one do loop as the source had it, null with the reason when it does not show what it was</summary>
    static readonly Rx BRANCH = re.compile(@"^\}? ?(?:if|while|else if) \("), ISVS = re.compile(@"\b[av]\d+\b"), LOADP = re.compile(@"(?:\((?:P|s8)\))?\*\(s8\*\)"), FSTORE = re.compile(@"^\*\(f[48]\*\)"), GVAL = re.compile(@"(?<!&)\bDAT_\w+\b");
    /// <summary>the loads of e as loads of pointers</summary>
    static string pointed(string e) => LOADP.sub("*(PC*)", e);
    static Src? back(Src s, Lst<Nd> t, Lst<Nd> L0, long at, Func<string, bool> use, out string why) {
        var n0 = L0[at];
        // `do { } while (A && (S, .., test))`: the second test at the top of the body leaves the loop (LgZtripTest1 copies the first one only)
        string? lead = null;
        if (n0.b!.Count == 0 && DOEND.match(n0.z!)?.g(1) is string zt && conjunct(zt) is (string f, var g) && open(g) is var h) {
            var P = new Lst<string>(); long d = 0, k = 0;
            for (long i = 0; i < h.Length; i++) {
                char c = h.At(i);
                if (c == '(') d++;
                else if (c == ')') d--;
                else if (c == ',' && d == 0) { P.Add(h.Cut(k, i).Strip()); k = i + 1; }
            }
            if (P.Count > 0 && use("search")) {
                lead = f;
                L0[at] = new Nd("do {", new([new Nd($"if ({f}) {{}} else break;"), .. P.Select(x => new Nd(x + ";"))]), null, $"}} while ({open(h.Cut(k).Strip())});");
            }
        }
        // a start in the landing pad that is read by the next one there (the difference of two addresses, LoptCombineInductionVariables 1015f1c0) stands in its place written out
        if (use("ptr")) for (long k = 0; k < at; k++) if (rcalt.isset(L0[k]) && rcalt.DEF.match(L0[k].h) is M mk && mk.g(1) is var vk && s.type(vk).Item1 is "P" or "s8" && word(vk) is var wk && !wk.Has(mk.g(2)) && n0.b!.Any(y => y.line && sets(vk).Has(y.h)))
            for (long k2 = k + 1; k2 < at && rcalt.isset(L0[k2]) && rcalt.DEF.match(L0[k2].h) is M m2 && m2[1] != vk && !word(m2.g(1)).Has(mk.g(2)); k2++)
                if (wk.Has(m2.g(2)) && (mk.g(2).Contains("*(") || MOVE.Is(plain(mk.g(2))) || MOVE.Is(plain(m2.g(2))))) L0[k2] = new Nd($"{m2[1]} = {re.sub($@"(\(\w+\))?\b{vk}\b", m => m[1] == "(s8)" && mk.g(2).StartsWith("(P)") ? $"(s8)({mk.g(2).Cut(3)})" : $"{m[1]}({mk[2]})", m2.g(2))};");
        var q = new Loop(s, t, L0, at);
        if (!q.ok) { why = "continue"; return null; }
        if (index(q, use, out why) is not { } x) return null;
        if (x.gone.Count == 1 && q.far.Has(x.gone[0]) && x.lim is null) x = x with { lim = x.gone[0] };        // its start is the extended limit: nothing reads it any more
        var ctx = rcmem.of(s); var extra = new Lst<string>();
        string kind = x.gone.Count > 0 && x.v is null && x.wide is null ? "down" : x.wide is not null ? "wide" : "keep";
        if (!use(kind)) { why = "off"; return null; }
        // a constant count over p[i], elements of 1, 2, 4, 8 bytes: with a signed index LurHoistConverts and LoptBuildAddressModes 10161000 leave [base + i * 8] and count up
        if (kind == "down" && NUMB.match(x.n) is not null && x.T == "s4" && moving(q) is var W0 && W0.Items.Any(p => !x.gone.Contains(p.k) && (p.v.D == 1 || p.v.D == 2 || p.v.D == 4 || p.v.D == 8) &&
                re.compile($@"\*\([suf]\d\*\)(?:\(s8\)|\(\(s8\)){p.k}\b") is var rm && word(p.k) is var rw0 && q.inside.Sum(y => rm.findall(y).Count) == q.inside.Sum(y => rw0.findall(y).Count) - 2)) x = x with { T = "u4" };
        // LoptCalcLoopLength 10162900 exchanges start and limit when the step is below 0: the count does not say which way the index ran, an address that starts at the limit and runs down does.
        // Down to 0 the loop would have kept its index (LoptCountedLoop 10157900 leaves limit 0 with step -1 alone)
        if (kind == "down" && x.d == 1 && use("turn") && linear(s, x.n, true) is Lin Nn && Nn.at.Count > 0 && linear(s, x.a, true) is Lin Aa && (Aa.at.Count > 0 || Aa.c != 0)) {
            bool meets(Moving w, string from, Int S) => linear(s, w.a) is Lin X0 && new[] { linear(s, from, true), use("atom") ? whole(s, from) : null }.Any(
                f => f is not null && f.at.Count > 0 && f.at.Items.All(p => X0.at.TryGet(p.k, out var y) && y.n == p.v.n * S));
            var M = moving(q).Items.Where(p => !x.gone.Contains(p.k)).ToLst();
            if (M.Any(p => p.v.D < 0 && meets(p.v, x.n, -p.v.D)) && !M.Any(p => p.v.D > 0 && meets(p.v, x.a, p.v.D))) x = x with { a = x.n, n = x.a, rel = TURN[x.rel], d = -1 };
        }
        var A = linear(s, x.a, true)!;
        string? iv = x.v; bool made = false;
        if (iv is null)                                       // the source's index may live on next to the counter, for its value
            foreach (var (v, (d, _, _)) in q.iv.Items)
                if (d == x.d && !x.gone.Contains(v) && s.type(v).Item1 == x.T && linear(s, q.init(v), true) is Lin y && y.same(A)) { iv = v; break; }
        if (iv is null) {
            iv = s.@new(); made = true;
            extra.Add($"{x.T} {iv};");
        }
        else if (q.after(iv) && any(rcalt.lines(q.n.b!.Cut(q.iv[iv].j + 1)), y => LEAVES.Has(y))) { why = "read behind a way out"; return null; }
        long fresh = int64(s.@new().Cut(1)) + 1;

        // ItfPasInterf 100de4f0: a store of a float and a load of a pointer do not meet when every access of the one kind is a float and every one of the other a pointer (BuildPasTypeTables 10052730): `p->a[i] = x`
        // reads p->a once, in the landing pad.  The load must have the type of a pointer, `*(PC*)`; probes pr/e_ptr1.cpp, e_ptr2.cpp.  True: only float stores of the loop touch what e reads, and e reads only pointers
        var holders = new Set<string>();
        bool apart(string e) {
            if (!LOADP.Has(e) || LOADP.sub("", e).Contains("*(")) return false;
            var Q = rcmem.refs(e, ctx); bool hit = false;
            foreach (var y in q.inside) if (rcmem.kills(y, e, Q, ctx)) { if (!FSTORE.Has(y)) return false; hit = true; }
            // the mark belongs to the pointer variable with all its accesses in the function, at every distance (IndirPas 100d3830): one of another size and it is gone
            if (hit) foreach (var m in ISVS.finditer(e)) { var ra = re.compile($@"\*\((\w+)\*\)\(*(?:\((?:s8|P)\)\(*)*{m.g(0)}\b"); if (s.body.Any(y => ra.finditer(y).Any(u => u.g(1) is not ("P" or "s8" or "u8" or "PC")))) return false; }
            if (hit) foreach (var m in GVAL.finditer(e)) holders.Add(m.g(0));
            return hit;
        }

        // addresses that move with the index
        var pad = new Set<string>(q.L.Cut(null, q.i).Where(y => y.line).Select(y => y.h));
        var W = moving(q); var n0b = q.n.b!;                     // q.iv: nothing reads the index behind its step, so the step may stand at the end
        var before = (q.G is var (g1, g2) ? g1.Cut(null, g2) : []).Concat(q.L.Cut(null, q.i)).ToLst();
        Lst<string> sub = new(x.gone), pre = [], defs = []; var word1 = new Lst<(string v, string t, string e, Int c, Int D, long j)>();
        if (!made) sub.Add(iv);
        string ix = WIDE[x.T].Replace("%s", iv); bool shown = false; var folds = new Lst<string>(); var based = new Lst<(string old, string now)>();
        var QN = rcmem.refs(x.n, ctx); bool vary = any(q.inside, y => rcmem.kills(y, x.n, QN, ctx));
        // an unsigned index leaves the loop as an extended one only behind a guard the compiler copied, or with constant ends (LurIVMayOverflow 1004a470)
        var behind = q.L.Cut(q.i + 1); bool skipped = x.own && q.G is not null && use("idle") && idle(q, behind);
        bool copied = x.own && q.G is var (g3, g4) && (skipped || ends(behind, g3.Cut(g4 + 1), ReferenceEquals(g3, t)));
        long reads(string v) { var rx = word(v); return enumerate(n0b).Where(y => !(W.TryGet(v, out var w) && w.j == y.Item1)).Sum(y => rcalt.lines(new([y.Item2])).Sum(z => rx.findall(z).Count)); }
        var clean = (extra: extra.Copy(), sub: sub.Copy(), fresh); bool bound = false, above = false, atop = false;
        var basis = new Dict<string, Lin>();                       // the start of a stepped address without the index's own start
    again:
        foreach (var (v, w) in W.Items) {
            string? tv = v[0] == 'a' ? s.formals().Get(v) : s.type(v).Item1; var rv = word(v);
            if (bound) break;
            if (sub.Contains(v) || q.far.Has(v) || tv is not ("P" or "s8" or "u8") || mod(w.D, x.d) != 0 || !use("move") || rv.Has(q.test) || reads(v) == 0) continue;
            long outer = count(q.all, y => rv.Has(y)) - count(q.inside, y => rv.Has(y)), front1 = count(before, y => y.line && rv.Has(y.h));
            if (outer != (w.ini is null ? front1 : 1)) continue;       // read elsewhere as well; in front of the loop a parameter still is the base (LoptCombineInductionVariables 10159a80)
            if (w.ini is not null && !pad.Has(w.ini) && !(q.G is not null && ISAR.Is(plain(w.a)) && !any(q.all, y => sets(plain(w.a)).Has(y)))) continue;   // the pass writes the start into the landing pad
            Int S = w.D / x.d;
            if (linear(s, w.a) is not Lin X || linear(s, x.a) is not Lin A0) continue;
            if (use("atom") && x.T[1] == '4' && x.a != "?" && whole(s, x.a) is Lin A2 && !A0.same(A2) && A2.at.Items.All(p => X.at.Has(p.k))) A0 = A2;     // a 4-byte sum that was extended as a whole
            string own = !made ? iv : x.wide ?? ""; bool seen = A0.at.Count > 0;         // seen: the start holds the index's own start value
            if (own != "" && X.at.TryGet(own, out var o1) && o1.n == S) { X = new(new(X.at.Items.Where(p => p.k != own)), X.c); seen = true; }
            else {
                X = X.add(new Lin(new(A0.at.Items.Select(p => (p.k, (p.v.n, "?")))), A0.c), -S);
                if (any(X.at.Values, p => p.t == "?")) continue;
            }
            // LoptInsertIVUpdates 1015e410 steps it where the index is stepped, behind its uses; a step in front of them was written in the source
            // (the order of the two steps themselves is no evidence: the scheduler swaps them; asked for, it cost 4 of 39 exact functions)
            // .. unless the index itself is stepped at the top (`while (i--) p[i]`): then all its addresses are, and nothing else reads the index. Only a start that holds the index's own start says so:
            // the destructor loop of an array has a pointer of its own that runs from the end. Its test is `>= 0`: an index stepped at the top would be used down to -1
            bool ahead = !any(n0b.Cut(0, w.j), y => rcalt.lines(new([y])).Any(z => rv.Has(z)));
            if (ahead && (!seen || x.rel is ">=" or "<=" || made && x.wide is null || !use("atop") || kind == "down" || q.inside.Sum(y => word(x.wide ?? iv).findall(y).Count) != 2) || word1.Count > 0 && ahead != atop) continue;
            // p[k - i]: LoptInit 1015bbf0 writes `constant - i` as i * -1 + constant (probe rev.cpp: five spellings, the same bytes). An address that runs against the index may as well be the source's own
            // pointer (a constructor loop counts down and goes up): only a start that holds the limit, scaled, says p[n - 1 - i]. The pass adds a constant to the base first, (base + C) + n * S;
            // n * S + C + base is a pointer base + n * S of the source with C added in the landing pad (probe rev2.cpp, E16_*_p2 against E16_*_ix, _down)
            if (S < 0 && !seen && (!use("neg") || linear(s, x.n, true) is not { at.Count: > 0 } Nx || !Nx.at.Items.All(p => X.at.TryGet(p.k, out var y) && y.n == p.v.n * -S) ||
                X.c != 0 && re.search(@" \* \d+i64 \+ -?\d+i64 \+ ", w.a) is not null)) continue;
            // LoptLFTRCmp 1015ab80: with a constant limit and a constant base (LoptBoundOk 101a8d60) the test would ask the address itself
            var rm = re.compile($@"\*\([suf]\d\*\)\(*(?:\(s8\))?{v}\b"); long mem = q.inside.Sum(y => rm.findall(y).Count), rest = reads(v) - mem;
            if (mem > 0 && NUMB.match(x.n) is not null && X.at.Values.All(p => !VARS.Has(p.t) && rcmem.refs(p.t, ctx).Count == 0)) continue;
            // the 4-byte index is still there: LurHoistConverts 10049d40 and LurWidenComparison 1019b800 would have made it 8 bytes wide for a load or store of p[i], unless the limit changes in the loop
            if (mem > 0 && kind == "keep" && x.T == "s4" && !vary) continue;
            // an unsigned index of 4 bytes gets its extension out of the loop only with the linear test (LurIVMayOverflow 1004a470 -> LurLinearTestWithAnalysis 10088d90): the limit does not
            // change in the loop (0x1d, 0x1e), the step is +-1 and stands in the tail block (LurPostIncremented 10089e70). Other ways out of the loop do not matter there; LoptCalcLoopCount
            // 1015d1e0, which wants the tail to be the only one, would widen it without them, but only with a constant limit as well
            if (kind == "keep" && x.T == "u4" && (vary || !copied && !x.always || x.d != 1 && x.d != -1 || n0b.Cut(W[iv].j + 1).Any(y => !y.line))) continue;
            // LurLinearTestWithAnalysis takes `<` `<=` for a step above 0 and `>` `>=` for one below; `!=` only for the vectorizer (flag tls+0xf5ad, set by VNF_Init 10164c60 alone). `i > 0` without a sign is
            // tested as `!= 0` in the end (`dec; jne`), so an index that runs down to 0 next to a stepped address was written with `>` (probes hoist.cpp c_dn, u4.cpp a_ne)
            if (kind == "keep" && x.T == "u4" && x.rel == "!=" && use("above")) { if (x.d != -1 || linear(s, x.n, true) is not { at.Count: 0 } N0 || N0.c != 0) continue; above = true; }
            // LoptBuildAddressModes 10161000: while the test reads the 8-byte index, base + i * 1, 2, 4, 8 goes back into the memory operands when the base is a variable and nothing is added,
            // but not a value with one definition that the loop phase brought in front of the loop (`s->p[i]`; probes k37, k39, k42, k44)
            bool inpad(string b) => q.L.Cut(null, q.i).Any(y => y.line && rcalt.DEF.match(y.h) is M mb && mb.g(1) == b && mb.g(2).Contains("*("));
            bool fold = rest == 0 && (kind == "wide" || kind == "down" && (x.d == 1 || x.d == -1 || !use("narrow") || X.at.Values.All(p => !inpad(plain(p.t)))) && !x.zero && (x.T[1] == '4' || use("fold8")) && x.a != "?" && NUMB.match(x.n) is null) && (S == 1 || S == 2 || S == 4 || S == 8) && X.c == 0 && X.at.Values.All(p => p.n == 1 && BASE.Is(plain(p.t)));
            if (fold) folds.Add(v);
            if (ahead && fold) { folds.Remove(v); continue; }
            if (!fold && use("pick") && !chosen(q, v, X.c, ahead ? 0 : w.D, X.c == 0 || X.at.Values.Any(p => ISV.Is(plain(p.t)) || p.t.Contains("*(")))) continue;
            shown |= seen;
            string e1 = (X.text() ?? "").Replace("(P)", "(s8)");
            if (e1 != "" && use("ptr") && X.at.Values.Count(p => p.t.Contains("*(")) == 1 && X.at.Values.All(p => p.n == 1 || !p.t.Contains("*(")) && apart(e1)) e1 = pointed(e1);
            else if (e1 != "" && any(q.inside, y => rcmem.kills(y, e1, rcmem.refs(e1, ctx), ctx) && !(rcalt.DEF.match(y) is M dm && word(dm.g(1)).Has(e1) && W.Has(dm.g(1)) && W[dm.g(1)].ini is null && dm[1] == v))) {
                if (x.own) continue;                                  // a load the loop may change does not leave the loop: the source had this address behind the test
                string b = "v" + str(fresh++);
                extra.Add($"s8 {b};");
                if (w.ini is null) pre.Add($"{b} = {e1};");
                else based.Add((w.ini, $"{b} = {e1};"));
                e1 = b;
            }
            string e = S == 1 ? ix : $"{ix} * {S}i64";
            sub.Add(v);
            basis[v] = X;
            word1.Add((v, tv, e1 == "" ? e : $"{e1} + {e}", ahead ? X.c - w.D : X.c, w.D, w.j));
            atop = ahead;
        }
        // a zero extension of a signed count says that no address of a load or store read (s8)i: the source stepped these addresses itself (LurHoistConverts would have widened the index and the count
        // would hold the sign). An address that is only handed on gives the same bytes from an index as from a pointer that steps by itself (probes b_s4 / b_ptrs, b_ptr2 / b_ptr3)
        // The source's own start stands in front of the guard: one that is computed behind it (no plain copy, which shows nothing) contradicts this reading, and so does a difference to a start in the
        // landing pad: LoptCombineInductionVariables 1015f1c0 makes it when one address takes the place of another
        if (x.zero && !shown && !bound && use("alone") && !W.Items.Any(p => !x.gone.Contains(p.k) && p.k != iv && p.v.ini is not null && reads(p.k) > 0 &&
                (MOVE.Is(plain(p.v.a)) ? pad.Any(y => rcalt.DEF.match(y) is M m1 && re.search($@"- ?(?:\(\w+\))*{plain(p.v.a)}\b", m1.g(2)) is not null) : pad.Has(p.v.ini)))) {
            bound = true;
            (extra, sub, fresh) = (clean.extra.Copy(), clean.sub.Copy(), clean.fresh); word1 = []; pre = []; based = []; folds = [];
            goto again;
        }
        if (above && word1.Count > 0) x = x with { rel = ">" };
        // LoptCombineInductionVariables: the difference of two starts plus the one address that is left is the other address
        // (`lp_twin`: the starts hold the index's own start value, which drops out of the difference.  `lp_nega`: LoptGetCommonBase 10159c60, second way, takes the negated start of the
        // address as the difference when the other stepped value is the bare index * S, because the source's base is read in the loop: `p = &d[i]; if (p) *p = a->m[i]`, probe pr/B_neg1.cpp)
        var twin = new Lst<(string d, string v, string e, Int c, Int D, long j)>();
        var link = new Lst<(string w, string d, string v, string e, Int c, Int D, long j)>();      // w = base + d, read as w + v only: the address of the other element had a variable (a reference)
        foreach (var y in before.Where(y => rcalt.isset(y))) {
            var m = rcalt.DEF.match(y.h)!; string d = m.g(1); var rd = word(d);
            if (word1.Count == 0 || single(q, d) is null) continue;
            bool bare = use("nega") && negated(s, m.g(2)) is not null;                                   // 0 - start: only the index times S is left
            if ((bare ? negated(s, m.g(2)) is Lin X9 ? new Lin().add(X9, -1) : null : linear(s, m.g(2))) is not Lin X || X.at.Count != 2 && X.at.Count != 1 && !bare) continue;
            foreach (var (v, _, e, c, D, j) in word1.Copy()) {
                if ((use("twin") ? basis[v] : linear(s, W[v].a)) is not Lin A1) continue;
                var both = X.add(A1, 1);
                if (bare ? both.at.Count != 0 : both.at.Count != 1 || both.at.Values.First().n != 1 || X.at.Values.All(p => p.n > 0)) continue;
                var P1 = re.compile(paired(d, v, bare));
                long all1 = q.inside.Sum(z => rd.findall(z).Count), hit = q.inside.Sum(z => P1.finditer(z).Count(u => u[1] != u[2]));
                var ws = new Lst<string>();
                if (bare && all1 != hit) foreach (var z in q.inside) {
                    if (!rd.Has(z) || P1.Has(z)) continue;
                    if (rcalt.DEF.match(z) is not M mw || word(mw.g(1)) is var rw && count(q.all, y => sets(mw.g(1)).Has(y)) != 1 | !re.compile($@"^\(P\)\(.* \+ (?:\(s8\))?{d}\)$").Is(mw.g(2)) || rd.findall(z).Count != 1) { ws.Clear(); break; }
                    var P2 = re.compile(paired(mw.g(1), v, true));
                    if (q.all.Sum(y => rw.findall(y).Count) != 1 + q.inside.Sum(y => P2.finditer(y).Count(u => u[1] != u[2]))) { ws.Clear(); break; }
                    ws.Add(mw.g(1));
                }
                if (all1 == 0 || all1 != hit + ws.Count) continue;
                foreach (string w in ws) link.Add((w, d, v, W[v].D / x.d is var S1 && S1 == 1 ? ix : $"{ix} * {S1}i64", c - A1.c + both.c, D, j));
                string e2 = bare ? "" : both.text()!.Replace("(P)", "(s8)");
                if (!bare && use("ptr") && both.at.Values.First().t.Contains("*(") && apart(e2)) e2 = pointed(e2);
                else if (!bare && any(q.inside, z => rcmem.kills(z, e2, rcmem.refs(e2, ctx), ctx))) continue;
                Int S = W[v].D / x.d;
                twin.Add((d, v, $"{(bare ? "" : e2 + " + ")}{(S == 1 ? ix : $"{ix} * {S}i64")}", c - A1.c + both.c, D, j));
                break;
            }
        }
        foreach (string v in folds) if (!twin.Any(y => y.v == v)) { sub.Remove(v); word1 = new(word1.Where(y => y.v != v)); }
        if (kind == "down" && !x.zero && NUMB.match(x.n) is null && x.T[1] == '4' && word1.Count == 0 && !use("force")) { why = "sign extension without an address"; return null; }
        if (x.zero && !shown && !bound && !use("force")) { why = "zero extension"; return null; }
        if (kind == "keep" && word1.Count == 0 && !x.own && !(use("force") && q.G is not null)) { why = "nothing to do"; return null; }

        // what stands between the guard and the loop
        var gone = new HashSet<Nd>(ReferenceEqualityComparer.Instance);
        foreach (string v in sub) if (W.TryGet(v, out var r)) gone.Add(n0b[r.j]);
        var inits = new Set<string>(sub.Where(v => W.Has(v) && W[v].ini is not null && !(v == iv && !made)).Select(v => W[v].ini!));
        foreach (var (d, _, _, _, _, _) in twin) inits.Add(q.all.First(y => rcalt.DEF.match(y)?[1] == d));
        bool drop = x.own && q.G is not null;
        // the guard reads the 8-byte count itself (`n = (s8)limit; if (n > 0) { do .. n = n - 1; while (n != 0); }`: LoptCountedLoop 10157900 counts in 8 bytes, LurHoistConverts 10049d40 put the
        // extension in front of the guard), and code in front of the loop may read it too: the new index starts where the count started, in front of all of them (review 19, runs/low/review19/p1.cpp p7:
        // `if ((s8)v7 > 0)` in front of `v7 = a2`)
        string? wini0 = x.wide is not null && x.wide != iv && W.Has(x.wide) ? W[x.wide].ini : null;
        bool frontread = made && !drop && wini0 is not null && q.G is var (gl1, gi1) && word(x.wide!).Has(gl1[(int)gi1].h);
        if (frontread) { inits.Remove(wini0!); foreach (var (l1, k1, _) in rcalt.walk(t).ToLst()) if (l1[k1].line && l1[k1].h == wini0) { l1[k1].h = $"{iv} = {x.a};"; break; } }
        Lst<Nd> front = [], top = [], tail = q.L.Cut(q.i + 1);
        var (GL, _) = q.G ?? (q.L, 0); long gx = q.G is null ? -1 : q.G.Value.i;
        // without its guard the starts run on the way that skips the loop too: a variable set in front of the loop inside the guard (the index's start among them) that the code behind the guard reads would lose the value
        // it had there (review 8, runs/low/review8/lq.cpp: `i = a1; if (n > 0) { i = 0; do .. } f(i)` became f(0) for n <= 0); then the guard stays
        if (drop && gx >= 0) {
            var setin = new Set<string>(rcalt.lines(new(q.L.Cut(0, q.i))).Select(l => rcread.DEF.match(l)?.g(1)).Where(v => v is not null).Select(v => v!)); setin.Add(iv);
            // a read anywhere outside the guard counts, also in front of it inside an enclosing loop or behind an enclosing block (review 9, runs/low/review9/gd.cpp g1, g2); a plain assignment that does not read it does not
            var all = rcalt.lines(t).ToList(); var inG = rcalt.lines(new([GL[(int)gx]])).ToList();
            bool readOutside(string v) { var rx = word(v); int n = all.Count(l => rx.Has(l) && !(rcread.DEF.match(l) is { } dm && dm.g(1) == v && !rx.Has(dm.g(2)))); int m = inG.Count(l => rx.Has(l) && !(rcread.DEF.match(l) is { } dm && dm.g(1) == v && !rx.Has(dm.g(2)))); return n > m; }
            if (setin.Any(readOutside)) { why = "start read outside the guard"; return null; }
        }
        Lst<Nd> late = [];
        if (drop && skipped) (late, tail) = (tail, []);
        else if (drop && !copied) {
            if (x.wide is null && word1.Count == 0 && !use("force")) { why = "tail"; return null; }
            drop = false;
        }
        // `do { .. } while (i < n)` of the source with a 4-byte index: widened the same way (LurHoistConverts 10049d40 -> LurTryWidenComparison 1004a170 -> LurWidenComparison 1019b800), the limit's extension shows it.
        // Without a guard only an index with a sign (LurIVMayOverflow 1004a470), and only when the address of a load or store reads the extended index
        if (!drop && !x.always && !x.own && !use("force") && (kind != "keep" || !use("bare")) && (kind != "wide" || !use("barew") || x.T != "s4" || q.G is not null || !q.inside.Any(z => re.search($@"\*\(\w+\*\)\([^;=]*\b{x.wide ?? iv}\b", z) is not null) && word1.Count == 0)) { why = "guard"; return null; }
        string pres = " ".Join(pre); var steps = new Dict<long, string>(); var back1 = new Lst<(string v, string b, Int c)>();
        foreach (var y in drop ? q.L.Cut(null, q.i) : []) {
            if (y.line && inits.Has(y.h)) continue;
            if (y.line && !made && q.iv.TryGet(iv, out var own) && own.ini == y.h) continue;                  // the index starts right in front of the loop
            if (!rcalt.isset(y)) { why = "statement between guard and loop"; return null; }
            var m = rcalt.DEF.match(y.h)!; string v = m.g(1); var rs = sets(v); var rw = word(v);
            if (v == x.lim && !any(q.inside, z => rw.Has(z))) continue;
            bool typed1 = use("ptr") && s.type(v).Item1 == "P" && apart(m.g(2));
            bool still = count(q.all, z => rs.Has(z)) == 1 && lead is null && !rw.Has(pres) && (typed1 || !any(q.inside, z => rcmem.kills(z, m.g(2), rcmem.refs(m.g(2), ctx), ctx))) &&
                count(q.all, z => rw.Has(z)) == 1 + count(q.inside, z => rw.Has(z));
            if (!still && WHY) Console.Error.WriteLine($"  between {FOR.Value}: {y.h}  stepped with the index: {" ".Join(word1.Select(w => w.v))}");
            if (!still && !use("force") && rcmem.refs(m.g(2), ctx).Count > 0) { why = "load between guard and loop"; return null; }   // the source read it behind the test
            if (!still && linear(s, m.g(2)) is Lin Z && Z.c != 0 && W.TryGet(v, out var wz) && wz.ini == y.h && Z.text() is string z0 && z0 != "" && s.type(v).Item1 is string tz && lead is null) {
                // LoptFindCandidates 1010e7f0, kind 1: stepped variable + constant became a variable of its own; the start of the stepped variable needs no code
                // .. unless that one is there as well: LoptBuildAddressModes 10161000 puts pointer + constant back into its loads and stores when the pointer is read in the loop anyway
                if (use("same") && plain(z0) is var u0 && u0 != v && W.TryGet(u0, out var wu) && wu.D == wz.D && !sub.Contains(u0)) { why = "pointer + constant next to the pointer"; return null; }
                string b = "v" + str(fresh++);
                extra.Add($"{tz} {b};");
                front.Add(new Nd($"{b} = {(tz == "P" ? "(P)" : tz == "u8" ? "(u8)" : "")}({z0});"));
                // every read is a load or store: the constant in the start is LoptCombineInductionVariables' choice among the offsets, the source had the offsets themselves
                var rm = re.compile($@"\*\([suf]\d\*\)\(*(?:\(s8\))?{v}\b");
                if (use("bias") && (reads(v) == q.inside.Sum(z => rm.findall(z).Count) || use("over"))) back1.Add((v, b, Z.c));
                else top.Add(new Nd($"{v} = {(tz == "P" ? "(P)" : tz == "u8" ? "(u8)" : "")}((s8){b} + {Z.c}i64);"));
                steps[wz.j] = $"{b} = {(tz == "P" ? "(P)" : tz == "u8" ? "(u8)" : "")}((s8){b} + {wz.D}i64);";
                continue;
            }
            if (!still && !use("force") && !MOVE.Is(plain(m.g(2)))) { why = "value between guard and loop"; return null; }            // it would be computed in front of the test
            (still ? top : front).Add(still && typed1 ? new Nd($"{v} = (P){pointed(m.g(2))};") : y);
        }

        foreach (var y in front) foreach (string v in sub.Where(v => v != iv).Append(x.wide ?? "").Where(v => v != "")) if (word(v).Has(y.h)) { why = "a start reads the counter"; return null; }

        // the loop
        string w0(string y, long u) {
            if (x.wide is not null && x.wide != iv) y = re.sub($@"(\(s8\))?\b{x.wide}\b", m => on(m[1]) || s.type(x.wide).Item1 != "P" ? (s.type(x.wide).Item1 == "u8" ? $"((u8){iv})" : ix) : $"((P){ix})", y);
            // LurWidenComparison 1019b800: a comparison of the 4-byte index with a 4-byte value is made 8 bytes wide with the index; the other side gets its extension in front of the loop
            // Only the comparison in front of a block's branch (LurIsWideningComparison 1004a240), and only while nothing but addresses, steps and comparisons reads the 4-byte index
            if (x.T == "s4" && use("cmpw") && y.Contains(ix) && BRANCH.Has(y) && !q.inside.Any(z => z.Contains($"(s4){x.wide ?? iv}"))) {
                string? narrow(string o) => ISV.Is(plain(o)) && single(q, plain(o)) is string d && re.compile($@"\b{plain(o)} (?:<=|>=|==|!=|<|>) | (?:<=|>=|==|!=|<|>) (?:\(s8\))?{plain(o)}\b|\(s4\){plain(o)}\b") is var ro && word(plain(o)) is var wo && s.body.Count(y => wo.Has(y)) == 1 + s.body.Count(y => ro.Has(y)) && extended(s, d) is ("s4", var z) ? typed(s, z, "s4") : null;
                y = re.sub($@"(?<=\(|&& |\|\| |= |\? |return )\(s8\){iv} (<=|>=|==|!=|<|>) ((?:\(s8\))?v\d+)\b(?! [-*+/&]|\.)", m => narrow(m.g(2)) is string z ? $"{iv} {m[1]} {z}" : m.g(0), y);
                y = re.sub($@"(?<=\(|&& |\|\| |= |\? |return )((?:\(s8\))?v\d+) (<=|>=|==|!=|<|>) \(s8\){iv}\b(?! [-*+/&]|\.)", m => narrow(m.g(1)) is string z ? $"{z} {m[2]} {iv}" : m.g(0), y);
            }
            foreach (var (w, d, v, e, c, D, j) in link) {
                y = re.sub($@"^({w} = \(P\)\(.* \+ )(?:\(s8\))?{d}\);$", m => $"{m.g(1)}{e}{(c == 0 ? "" : $" + {c}i64")});", y);
                y = re.sub(paired(w, v, true), m => m[1] == m[2] ? m.g(0) : $"(s8){w}{((u > j ? D : 0) + (on(m[3]) ? int128(m.g(3)) : 0) is var k && k == 0 ? "" : $" + {k}i64")}", y);
            }
            foreach (var (d, v, e, c, D, j) in twin)
                y = re.sub(paired(d, v, e.StartsWith(ix)), m => {
                    Int k = c + (u > j ? D : 0) + (on(m[3]) ? int128(m.g(3)) : 0);
                    return m[1] == m[2] ? m.g(0) : e.StartsWith(ix) ? k == 0 ? e : $"{e} + {k}i64" : k == 0 ? $"({e})" : $"({e} + {k}i64)";
                }, y);
            return y;
        }
        // a variable that goes into the index (its 8-byte twin) and is read behind the index's own step had the value of the index BEFORE that step there: the scheduler moved the step up (the twin's
        // access was corrected by its displacement, SchmdBreakDep 100e5fa0), so the step goes to the end (review 8 note, runs/low/claude/leafold/ul.cpp k1: the store landed in a[i + 1])
        bool lateuse = W.TryGet(iv, out var wiv) && sub.Count > 0 && enumerate(n0b).Any(y => y.Item1 > wiv.j && rcalt.lines(new([y.Item2])).Any(z => sub.Any(g => word(g).Has(z))));
        bool stay = !made && word1.Count == 0 && twin.Count == 0 && !lateuse;                          // nothing else is written with the index: its step keeps its place (`while (n--)`: at the top)
        if (stay) gone.Remove(n0b[q.iv[iv].j]);
        var body = enumerate(n0b).Where(y => !gone.Contains(y.Item2) && !(lead is not null && y.Item1 == 0)).Select(y => (u: y.Item1, n: steps.TryGet(y.Item1, out var y1) ? new Nd(y1) : every(y.Item2, z => w0(z, y.Item1)))).ToLst();
        if (lead is not null) lead = w0(lead, -1);
        foreach (var (v, b, c) in back1) { var rv = word(v); body = new(body.Select(y => (y.u, every(y.n, z => rv.sub(_ => b, shifted(z, v, c)))))); }
        foreach (var (v, tv, e, c, D, j) in word1) {
            var rx = word(v); long hits = body.Sum(y => rcalt.lines(new([y.n])).Sum(z => rx.findall(z).Count)) + (lead is null ? 0 : rx.findall(lead).Count);
            if (hits == 0) continue;
            // p[i], p[i + 1] .. of one element size: the constant goes into the subscript. Probes only (pr/e_y2.cpp b2, b3: the two spellings give another order of the stores). Not verified in the code: LoptFindCandidates 1010e7f0
            // and LoptStrengthReduce 1015e900 probably make a stepped variable of each different sum, and LoptCombineInductionVariablesConstantDiff 10159d70 joins them again. The limit |k| <= 16 is a choice of the reader
            Int S9 = x.d == 0 ? 0 : D / x.d; var acc = re.compile($@"\*\((\w+)\*\)(?<o>\()*\(s8\){v}\b(?: \+ (-?\d+)i64)?(?<-o>\))*(?(o)(?!))");
            if (use("subs") && lead is null && S9 > 0 && kind is "wide" or "down" && e.EndsWith(S9 == 1 ? ix : $"{ix} * {S9}i64") && body.SelectMany(y => rcalt.lines(new([y.n])).SelectMany(z => acc.finditer(z).Select(m => (y.u, m)))).ToLst() is var A9 && A9.Count == hits &&
                    A9.All(p => rcmem.SIZE.Get(p.m.g(1), 0) == S9 && mod(off9(p.u, p.m[2]), S9) == 0 && fdiv(off9(p.u, p.m[2]), S9) is var q8 && q8 <= 16 && q8 >= (x.T[0] == 'u' ? 0 : -16)) && A9.Select(p => off9(p.u, p.m[2])).Distinct().Count() > 1) {
                string e9 = e.Cut(0, e.Length - (S9 == 1 ? ix : $"{ix} * {S9}i64").Length);
                body = new(body.Select(y => (y.u, every(y.n, z => acc.sub(m => {
                    Int q9 = fdiv(off9(y.u, m[2]), S9); string i9 = q9 == 0 ? ix : WIDE[x.T].Replace("%s", $"({iv} {(q9 < 0 ? '-' : '+')} {number(q9 < 0 ? -q9 : q9, x.T)})");
                    return $"*({m[1]}*)({e9}{(S9 == 1 ? i9 : $"{i9} * {S9}i64")})";
                }, z)))));
                continue;
            }
            Int off9(long u, string? k) => c + (u > j ? D : 0) + (on(k) ? int128(k!) : 0);
            if (lead is not null || hits == 1 && use("in") || use("vec") || (D == x.d || D == -x.d) && use("byte") && written(body, v, c, D, j)) {
                body = new(body.Select(y => (y.u, every(y.n, z => spelled(z, v, tv, e, c + (y.u > j ? D : 0))))));
                if (lead is not null) lead = spelled(lead, v, tv, e, c);
                continue;
            }
            string b = v;
            if (v[0] == 'a') { b = "v" + str(fresh++); extra.Add($"{tv} {b};"); }                               // the parameter itself is the base
            // LoptCombineInductionVariables 1015f1c0: every address base + i * S + c of a load or store is stepped by itself, of two with a constant difference the one with more uses
            // stays: the constant in the stepped pointer is the pass's choice, the source had the element's address and a constant at each read
            // (one offset alone: base + i * S + c is one expression and stays the pointer; the address of a member that gets a variable of its own, as `this` of an inlined function, stays
            // as well: axis value "c".  Which addition is an expression of its own for the pass is not verified in the code)
            Int c1 = use("elem") && once(body.SelectMany(y => rcalt.lines(new([y.n]))).SelectMany(z => rx0(v).finditer(z).Select(m => m[1] ?? "0"))).Count() > 1 ? c : 0;
            defs.Add($"{b} = {(tv == "P" ? "(P)" : tv == "u8" ? "(u8)" : "")}({e}{(c - c1 == 0 ? "" : $" + {c - c1}i64")});");
            body = new(body.Select(y => (y.u, every(y.n, z => rx.sub(_ => b, shifted(z, v, c1 + (y.u > j ? D : 0)))))));
        }
        var B = new Lst<Nd>(top.Concat(defs.Select(y => new Nd(y))).Concat(body.Select(y => y.n)));
        if (!stay) B.Insert(atop && word1.Count > 0 ? 0 : B.Count, new Nd($"{iv} = {iv} {(x.d < 0 ? '-' : '+')} {number(x.d < 0 ? -x.d : x.d, x.T)};"));

        // the limit is read where the loop stands, unless something in between or in the loop changes it: then it had a variable
        string lm = x.n; var Q = rcmem.refs(lm, ctx); (Nd at, string line)? wider = null;             // the extended limit is read elsewhere too: it is made from the new variable
        if (kind != "keep" || x.wide is not null) {
            long from = x.lim is null ? before.Count : next(range(before.Count).Where(y => before[y].line && sets(x.lim).Has(before[y].h)), -1);
            if (from < 0) { why = "limit set in a branch"; return null; }
            bool moved = any(before.Cut(from + 1), y => rcalt.lines(new([y])).Any(z => rcmem.kills(z, lm, Q, ctx)));
            if (moved || any(q.inside, y => rcmem.kills(y, lm, Q, ctx))) {
                string b = "v" + str(fresh++);
                extra.Add($"{x.T} {b};");
                if (moved) { var y = before[from]; y.h = $"{b} = {typed(s, lm, x.T)};"; wider = (y, $"{x.lim} = ({s.type(x.lim!).Item1}){b};"); }
                else pre.Add($"{b} = {typed(s, lm, x.T)};");
                lm = b;
            }
        }
        string test = $"{iv} {x.rel} {lm}";
        var node = drop || x.always ? new Nd(lead is null ? $"while ({test}) {{" : $"while (({test}) && ({lead})) {{", B, null, "}")
            : new Nd("do {", lead is null ? B : [new Nd($"if ({lead}) {{}} else break;"), .. B], null, $"}} while ({test});");
        var put = new Lst<Nd>(front.Concat(pre.Select(y => new Nd(y))));
        if (made && !frontread) put.Add(new Nd($"{iv} = {x.a};"));
        else if (drop && pad.Has(q.iv[iv].ini)) { if (any(put, y => word(iv).Has(y.h))) put.Insert(0, new Nd(q.iv[iv].ini)); else put.Add(new Nd(q.iv[iv].ini)); }
        put.Add(node);
        foreach (var y in before.Concat(put)) if (y.line) foreach (var (old, now) in based) if (y.h == old) { y.h = now; break; }      // read where the start stood
        Lst<Nd> rid(IEnumerable<Nd> P) => new(P.Where(y => !(y.line && inits.Has(y.h))));
        if (drop) {
            if (late.Count > 0 && jumps(late[0]))                    // the same way out inside the loop: it leaves the loop and is led past the test behind it
                foreach (var y in node.b!) if (jumps(y) && y.h == late[0].h && y.b![0].h == late[0].b![0].h) y.b[0].h = "break;";
            if (x.rest is not null) put = [new Nd($"if ({x.rest}) {{", put, null, "}")];
            GL.SetCut(null, null, [.. rid(GL.Cut(0, gx)), .. put, .. late, .. GL.Cut(gx + 1)]);
        }
        else {
            q.L.SetCut(null, null, [.. rid(q.L.Cut(0, q.i)), .. put, .. tail]);
            if (q.G is not null) GL.SetCut(null, null, rid(GL));
        }
        if (x.wide is not null && q.after(x.wide)) t.SetCut(null, null, new Lst<Nd>(t.Select(y => every(y, z => w0(z, -1)))));
        if (wider is var (wat, wln)) foreach (var (l, k, _) in rcalt.walk(t).ToLst()) if (ReferenceEquals(l[k], wat)) { l.Insert((int)k + 1, new Nd(wln)); break; }
        foreach (string? z in new[] { x.lim, x.low })
            if (z is not null && rcalt.lines(t).Count(y => word(z).Has(y)) == 1)                             // nothing reads the extended limit any more
                foreach (var (l, k, _) in rcalt.walk(t).ToLst()) if (l[k].line && sets(z).Has(l[k].h)) { l.RemoveAt((int)k); break; }
        var o = rcalt.made(s, t, extra);
        // a variable of the program that holds such a pointer is one itself: its number is among the pointers by the type of the symbol (Interfere, +0xec08)
        foreach (string held in holders) {
            string was = $"extern \"C\" s8 {held};"; var rg = re.compile($@"\b{held}\b");
            if (!o.head.Contains(was) || o.body.Any(y => re.search($@"&{held}\b|\b{held} [-+*/|&^]?= ", y) is not null)) continue;
            o.head = new(o.head.Select(y => y == was ? $"extern \"C\" PC {held};" : y)); o.body = new(o.body.Select(y => rg.sub(_ => $"(s8){held}", y)));
        }
        return o;
    }

    /// <summary>a variable all of whose definitions are one and the same load, which nothing changes before a read: SsaGoptPartial 1008eb30 / SsaPotentialPRE 1008ee20 load a place
    /// that is only partly known (before the loop, and again behind the call that may change it); the source read the place itself where the variable is read</summary>
    static Src reloaded(Src s, string? one = null) {
        var by = new Dict<string, Lst<string>>();
        foreach (string y in s.body) if (rcalt.DEF.match(y) is M m && m.g(1)[0] == 'v') { if (!by.Has(m.g(1))) by[m.g(1)] = []; by[m.g(1)].Add(m.g(2)); }
        foreach (var (v, E) in by.Items) {
            if (one is not null && v != one || E.Count < 2 || E.Any(e => e != E[0]) || rcmem.CALL.Has(E[0]) || word(v).Has(E[0])) continue;
            var ctx = rcmem.of(s); var P = rcmem.refs(E[0], ctx);
            if (P.Count == 0 || s.type(v) is not (string T, false) || any(s.body, y => y.Takes(v))) continue;
            var fl = new rcalt.Flow(rcalt.parse(s.body)); var rx = word(v); string ln = $"{v} = {E[0]};"; bool good = true;
            foreach (long d in range(fl.text.Count).Where(k => fl.text[k] == ln)) {
                var seen = new Set<(long, bool)>(); var todo = new Lst<(long, bool)>(fl.succ[d].Select(k => (k, false)));
                while (good && todo.Count > 0) {
                    var (k, dirty) = todo.Pop();
                    if (seen.Has((k, dirty)) || fl.text[k] == ln) continue;
                    seen.Add((k, dirty));
                    if (dirty && rx.Has(fl.text[k])) good = false;
                    dirty = dirty || rcmem.kills(fl.text[k], E[0], P, ctx);
                    foreach (long z in fl.succ[k]) todo.Add((z, dirty));
                }
            }
            if (!good) continue;
            var o = s.copy(); string e1 = @typeof(s, E[0]) == T ? E[0] : $"(({T}){E[0]})";
            o.body = new(s.body.Where(y => y != ln).Select(y => rx.sub(_ => e1, y)));
            if (!any(o.body, y => rx.Has(y))) o.decl = new(o.decl.Where(d => !rx.Has(d)));
            s = o;
        }
        return s;
    }

    /// <summary>`v = *p; while (.. v ..) { p = v; v = *v; }`: the source reads the place through p each time, `while (.. *p ..) p = *p;`.  The load is known from the turn before and from the front of the loop on all ways but
    /// the first (SsaGoptPartial 1008eb30 / SsaPotentialPRE 1008ee20): one value kept over the back edge.  Behind `p = v` the loads *v and *p are the same, so all definitions of v are one load of p, and
    /// `reloaded` writes the place itself where v is read</summary>
    // probe: runs/low/claude/pr/B_rep1.cpp w2 (written through p) against w1, w3 (a variable of its own: other registers and a `repz ret`)
    public static Src walked(Src s) {
        foreach (long i in range(1, s.body.Count).ToLst()) {
            if (i >= s.body.Count || rcalt.DEF.match(s.body[i]) is not M m || rcalt.DEF.match(s.body[i - 1]) is not M c || m.g(1)[0] != 'v' || !m.g(2).Contains("*(")) continue;
            string v = m.g(1), p = c.g(1); var rv = word(v);
            if (v == p || plain(c.g(2)) != v || !rv.Has(m.g(2)) || word(p).Has(m.g(2)) || s.type(v).Item1 != "P") continue;
            string e = rv.sub(_ => p, m.g(2)); var rs = sets(v);
            var D = s.body.Where(y => rs.Has(y)).ToLst();
            if (D.Count != 2 || !D.Contains($"{v} = {e};")) continue;
            if (s.body.Skip((int)i + 1).Any(y => rv.Has(y))) continue;   // read behind the loop as well: a variable of the source (six functions of the programs lose their match otherwise)
            var o = s.copy(); o.body[i] = $"{v} = {e};";
            var u = reloaded(o, v);
            if (!ReferenceEquals(u, o)) s = u;
        }
        return s;
    }

    static readonly Rx MEMBER = re.compile(@"^\*\((\w+)\*\)\(?\(s8\)([av]\d+)(?: \+ (\d+)i64\))? = \*\(\1\*\)\(?\(s8\)([av]\d+)(?: \+ (\d+)i64)?\)?;$"), STEPPED = re.compile(@"\(s8\)(v\d+) \* (\d+)i64\)$");
    /// <summary>an element of an array copied piece by piece, all of it: `*(T*)d = *(T*)s; *(T*)(d + 4) = *(T*)(s + 4); ..` with `d = &amp;a[i]`, `s = &amp;b[i]` and the pieces as long as one element is `*d = *s` of a struct.
    /// LoMBAssign 10045f80 (step 4) makes the block copy from the two addresses, so the stepped pointer stands at the start of the element; with one statement per member each address is a candidate of its own and
    /// LoptGetCommonBase 10159c60 takes one from the middle (`lea r,[p-8]; test r,r`)</summary>
    // probe: runs/low/claude/pr/B_neg2.cpp n3, m1 (struct) against n2, m2 (members)
    public static Src elements(Src s) {
        foreach (long i in range(s.body.Count).ToLst()) {
            if (i >= s.body.Count || MEMBER.match(s.body[i]) is not M m || on(m[3]) || on(m[5]) || (m.g(1) == "__m128" ? 16 : rcread.SIZE.Get(m.g(1), 0)) is var n && n == 0) continue;
            string T = m.g(1), d = m.g(2), e = m.g(4); long k = 1;
            while (i + k < s.body.Count && MEMBER.match(s.body[i + k]) is M q && q[1] == T && q[2] == d && q[4] == e && on(q[3]) && on(q[5]) && int64(q.g(3)) == k * n && int64(q.g(5)) == k * n) k++;
            if (k < 3) continue;
            // the address of element i, or a pointer that steps from element to element (std::vector: `for (; p != e; ++q, ++p) if (q) new (q) T(*p)`)
            bool whole(string v) => s.body.Where(y => sets(v).Has(y)).ToLst() is var D && (D.Count == 1 && STEPPED.search(rcalt.DEF.match(D[0])!.g(2)) is M z && int64(z.g(2)) == k * n ||
                D.Any(y => y == $"{v} = (P)((s8){v} + {k * n}i64);" || y == $"{v} = (P)((s8){v} - {k * n}i64);"));
            if (!whole(d) || !whole(e)) continue;
            string S = $"M{k}{T.Replace("_", "")}", decl = $"struct {S} {{ {T} q[{k}]; }};";
            var o = s.copy();
            if (!o.head.Contains(decl)) { o.head = o.head.Copy(); o.head.Insert(o.head.Count - 1, decl); }
            o.body[i] = $"*({S}*)(s8){d} = *({S}*)(s8){e};";
            o.body.RemoveRange((int)i + 1, (int)k - 1);
            s = o;
        }
        return s;
    }

    /// <summary>RC_WHY=1: every loop with what became of it goes to stderr</summary>
    public static readonly bool WHY = Environment.GetEnvironmentVariable("RC_WHY") is not null;
    public static readonly ThreadLocal<string> FOR = new(() => "");
    /// <summary>the text with every loop turned back that shows what it was; use(rule) switches parts off, log gets (closing line, reason) of the loops that stay</summary>
    public static Src natural(Src s, Func<string, bool> use, Lst<(string, string)>? log = null, long? only = null) {
        long skip = 0;
        if (use("again")) s = reloaded(s);
        if (use("chain")) s = unchained(s);
        if (use("far")) s = widelimit(s);
        while (true) {
            var t = rcalt.parse(s.body);
            var W = rcalt.walk(t).Where(w => !w.L[w.i].line && w.L[w.i].h == "do {").ToLst();
            if (skip >= W.Count) return s;
            var (L, i, _) = W[W.Count - 1 - skip];            // the inner loops first
            string key = L[i].z!, why; Src? o;
            if (only is long pick && skip != pick) { if (skip++ > pick) return s; continue; }
            try { o = back(s, t, L, i, use, out why); if (env("RC_WHY") == "back" && o is not null) Console.Error.WriteLine("--- back before\n" + s.text() + "\n--- back after\n" + o.text()); }
            catch (Exception e) when (isValue(e) || e is KeyError or IndexError) { (o, why) = (null, errname(e)); }
            if (WHY) Console.Error.WriteLine($"loop {FOR.Value} {key} {(o is null ? "stays: " + why : "back")}");
            if (o is null) { skip++; log?.Add((key, why)); }
            else {
                s = o; log?.Add((key, "back"));
                if (only is not null) return s;
                if (s.body.Count(y => y == "do {") >= W.Count) skip++;      // it stays a do loop: done as well
            }
        }
    }

    /// <summary>the loops `natural` leaves alone for want of evidence, as options: the counted loop it would write when the refusal is lifted.  The refusals: a value or a load between guard and loop that would be computed in
    /// front of the test, statements behind the loop inside its guard, a count that is a sign or zero extension without an address that shows the index.  All of these also arise from a counted loop of the source
    /// (GoptCodeMotionBlock puts values between the copied test of LgZtripTest1 100496c0 and the loop, LoptCountedLoop 10157900 extends the count), so both forms are offered and the judges of the search decide</summary>
    public static IEnumerable<(string name, Func<Src, Src?> f)> forced(Src s) {
        static bool plainly(string w) => w != "vec" && w != "force"; static bool force(string w) => w != "vec"; if (!s.body.Contains("do {")) yield break;
        var sure = new Lst<(string, string)>(); var may = new Lst<(string, string)>(); string t0 = s.text(); natural(s.copy(), plainly, sure); var all = natural(s.copy(), force, may);
        long n = s.body.Count(y => y == "do {"); var one = new List<(string, Func<Src, Src?>)>();
        for (long k = 0; k < n; k++) { long at = k; if (natural(s.copy(), force, null, at) is var o && o.text() != t0) { string key = rcalt.walk(rcalt.parse(s.body)).Where(w => !w.L[w.i].line && w.L[w.i].h == "do {").ToLst() is var W && W.Count > at ? W[W.Count - 1 - at].L[W[W.Count - 1 - at].i].z! : ""; one.Add(($"counted loop {at} {key.Cut(0, 40)}", q => natural(q.copy(), force, null, at) is var y && y.text() != q.text() ? y : null)); } }
        if (one.Count > 1 && all.text() != t0) yield return ("counted loops, all", q => natural(q.copy(), force) is var y && y.text() != q.text() ? y : null);
        foreach (var x in one) yield return x;
    }
}
