/// <summary>rcloop, third part: loops the compiler gave to one block operation</summary>
public static partial class rcloop {
    static readonly Rx FILLS = re.compile(@"^__stos([bwdq])\((.*)\);$"), MOVES = re.compile(@"^(?:\(void\))?(?:\([^()]*\(\*\)\([^()]*\)\))?\(?FUN_([0-9a-f]+)\)?\((.*)\);$"),
        DOWNBY = re.compile(@"^(.*) >> (\d)$"), MASKED = re.compile(@"\((?:\(u8\)(?:\(u4\))?)?([va]\d+) & (?:1152921504606846975|576460752303423487|288230376151711743)(?:i64|ui64)\)"), HELD2 = re.compile(@"\*\(\w+ ?\*\)|FUN_"), HELD = re.compile(@"\*\(|\bDAT_|FUN_|&");
    /// <summary>how the value of every `rep stos` was made as wide as the register, in the order of the code: "s" with its sign, "u" without, "" not to be seen</summary>
    public static readonly ThreadLocal<Lst<string>> EXTENDED = new(() => []);

    /// <summary>the operands of a call</summary>
    static Lst<string> operands(string e) {
        var L = new Lst<string>(); long d = 0, k = 0;
        for (long i = 0; i <= e.Length; i++) {
            char c = i < e.Length ? e.At(i) : ',';
            if (c == '(') d++;
            else if (c == ')') d--;
            else if (c == ',' && d == 0) { L.Add(e.Cut(k, i).Strip()); k = i + 1; }
        }
        return L;
    }

    /// <summary>LoptBlockMoveInit 10158ea0: a loop with a count whose pointer steps by the size of what it stores becomes one fill (`rep stos`) or move (`memcpy`) in the landing pad, behind the copied first test
    /// (LgZtripTest1 100496c0); LoptCalcBlockLength 10157cc0 makes the length: passes * size, 8 bytes without a sign.  The extension of the limit is LurHoistConverts' (10049d40) and stands in front of the test; written in
    /// the source it is moved behind it.  So `if (a &lt; n) fill(p + a * S, x, (n - a) * S)` was `for (i = a; i &lt; n; i++) p[i] = x`.  Several operations with one count come from one loop: LoptFindCandidates 1010e7f0 hands
    /// the last statement out first, so they stand in turned order.  A length S above the unit of the fill: the loop around an inner loop of constant length, whose fill went the same way out (`for i for j m[i][j] = 0`).
    /// The value was extended with the sign of the element's type (`fitted`, LoptGenerateBlockMoveInit 10157e20).  A move needs two places the alias test keeps apart (LoptCheckBlockMoveInitInterf 10158520): two variables of the program</summary>
    // probes: read2/ch11a/q1.cpp e01 e05 e08 e10 e14 e15 e17, q2.cpp g19 g45, q4.cpp k33, read2/ch09a/a4.cpp k46, read2/ch09b/loops.cpp constfill
    public static Src blocks(Src s0) {
        var signs = EXTENDED.Value!; var K = rccmp.kit_symbols(); long mc = K.Get("memcpy", 0), mm = K.Get("memmove", 0); long skip = 0; var s = s0;
        while (true) {
            var t = rcalt.parse(s.body);
            var W = rcalt.walk(t).Where(w => rcalt.isif(w.L[w.i]) && w.L[w.i].e is null).Select(w => (w.L, w.i)).ToLst();
            if (skip >= W.Count) return s;
            var (L, at) = W[skip]; skip++;
            if (filled(s, t, L, at) is Src o) { s = o; }
        }
        Src? filled(Src s, Lst<Nd> t, Lst<Nd> L, long at) {
            var B = L[at].b!; long k0 = next(range(B.Count).Where(k => B[k].line && FILLS.Has(B[k].h)), -1L);
            bool moves = k0 < 0;
            if (moves) k0 = next(range(B.Count).Where(k => B[k].line && MOVES.match(B[k].h) is M m && int64(m.g(1), 16) is var f && f != 0 && (f == mc || f == mm)), -1L);
            // in front of the fill only copies; a float put into the bytes of a whole number is the value of a fill of floats (below)
            static bool pun(Nd y) => y.line && re.match(@"^\*\(f[48]\*\)&v\d+ = [^;]*;$", y.h) is not null;
            if (k0 < 0 || B.Cut(0, k0).Any(y => !pun(y) && (!rcalt.isset(y) || HELD.Has(rcalt.DEF.match(y.h)!.g(2))))) return null;
            if (compared(rcalt.cond(L[at])) is not var (l, rel, r)) return null;
            if (rel is ">" or ">=") (l, rel, r) = (r, TURN[rel], l);
            if (rel == "!=" && NIL0.Is(plain(l))) (l, r) = (r, l);
            if (rel is not ("<" or "<=" or "!=") || rel == "!=" && !NIL0.Is(plain(r))) return null;
            var (a, n) = rel == "!=" ? (r, l) : (l, r);
            // the limit: 4 bytes, extended in front of the test, or 8 bytes
            string? def(string v) { var rx = sets(v); var D = s.body.Where(y => rx.Has(y)).ToLst(); return D.Count == 1 ? rcalt.DEF.match(D[0])?.g(2) : null; }
            string pn = plain(n); (string T, string e)? lim = null; string? wide = null;
            if (ISV.Is(pn) && s.type(pn).Item1 is not ("s4" or "u4") && linear(s, a, true) is { at.Count: > 0 } && def(pn) is string dn && extended(s, dn) is ("s4" or "u4", _) and var y1) (lim, wide) = (y1, pn);
            lim ??= kindof(s, n) is ("s4" or "u4" or "s8" or "u8") and string tn ? (tn, open(n)) : kindof(s, n) == "P" ? ("s8", "(s8)" + open(n)) : null;
            if (lim is not var (T, e)) return null;
            if (rel == "!=") { if (T == "s4" || T == "s8") T = "u" + T[1]; rel = "<"; }
            if (linear(s, a, true) is not Lin A || linear(s, n, true) is not Lin N || A.at.Count > 0 && extended(s, a) is null) return null;
            var P = N.add(A, -1).add(new Lin(c: rel == "<=" ? 1 : 0), 1);
            if (P.at.Count == 0) return null;
            string i = s.@new(); long fresh = int64(i.Cut(1)) + 1; var extra = new Lst<string> { $"{T} {i};" };
            string ix = WIDE[T].Replace("%s", i), a1 = A.at.Count == 0 ? number(A.c, T) : typed(s, shortened(s, a), T);
            Lst<Nd> body = [], front = []; long k = k0;
            for (; k < B.Count && B[k].line; k++) {
                bool fill = FILLS.match(B[k].h) is not null; var m = fill ? FILLS.match(B[k].h)! : MOVES.match(B[k].h);
                if (m is null || fill == moves || operands(m.g(2)) is not { Count: 3 } O) break;
                if (!fill && int64(m.g(1), 16) is var f && f != mc && f != mm) break;
                Int U = fill ? m.g(1) switch { "b" => 1, "w" => 2, "d" => 4, _ => 8 } : 1;
                string len = open(re.sub(@"^\(size_t\)", "", O[2])); Int by = U;
                if (DOWNBY.match(len) is M q && outer(q.g(1)) is var o1 && !o1.Contains(" >> ") && 1L << (int)int64(q.g(2)) == U) (len, by) = (q.g(1), 1);
                len = MASKED.sub(_ => _.g(1), len);
                if (linear(s, len, true) is not Lin X || X.at.Count == 0) return null;
                X = new Lin().add(X, by); Int S = X.at.Values.First().n;
                // a count without a sign behind a guard with one: no address read (s8)i, `while (n > 0) { *p++ = 0; n--; }` (probe q1 e18).  Around an inner loop of constant length the outer
                // count is made without a sign all the same (probe runs/low/claude/leafold/sb.cpp sb2): only a fill of one element per pass is refused
                bool nosign = T == "s4" && (O[2].Contains("(u8)(u4)") || O[2].Contains("(u8)((u4)"));
                string pk = X.at.Items.First().k;
                if (!P.at.TryGet(pk, out var pv) || pv.n == 0 || mod(S, pv.n) != 0) return null;
                S = fdiv(S, pv.n);
                if (S <= 0 || S > 4096 || !new Lin().add(P, S).same(X) || mod(S, U) != 0) return null;
                if (nosign && S == U) return null;
                Lin? at1(string p) => linear(s, re.sub(@"^\((?:unsigned )?\w+(?: \w+)* \*\)", "", p)) is Lin D ? D.add(A, -S) : null;
                string? place(string p, Int off, string more = "") {
                    if (at1(p) is not Lin D) return null;
                    string own = open(re.sub(@"^\((?:unsigned )?\w+(?: \w+)* \*\)", "", p)), e0;
                    if (A.at.Count == 0 && A.c == 0 && off == 0) (e0, D) = (own.Contains(' ') && !own.StartsWith("(s8)") ? $"({own})" : own, new Lin());          // from 0 on: the address as it stands
                    else { D = D.add(new Lin(c: off), 1); e0 = (D.text() ?? "").Replace("(P)", "(s8)"); }
                    if (HELD2.Has(e0)) return null;                                             // a load or a call in the address: it would stand in the loop
                    return (e0 == "" ? "" : e0 + " + ") + (S == 1 ? ix : $"{ix} * {S}i64") + more + (D.c == 0 ? "" : $" + {D.c}i64");
                }
                if (fill) {
                    long nth = s.body.Cut(0, s.body.Index(B[k].h)).Count(y => FILLS.Has(y)) ;
                    string sg = signs.Count == s0.body.Count(y => FILLS.Has(y)) && s.body.Count(y => FILLS.Has(y)) is var left && nth + signs.Count - left is var z0 && z0 >= 0 && z0 < signs.Count ? signs[z0] : "";
                    string Te = (sg == "u" ? "u" : "s") + U, val = open(re.sub(@"^\((?:unsigned )?\w+(?: \w+)*\)", "", O[1]));
                    string x = val;
                    // a fill of floats goes through the bits of the float (LoptGenerateBlockMoveInit 10157e20: the value is stored and loaded as a whole number of its size); the reader prints
                    // that as a variable whose only definition is the float put into its bytes: the element is the float (probe runs/low/claude/leafold/sb.cpp sb2)
                    string? fl = U == 4 ? "f4" : U == 8 ? "f8" : null; string? punned = null;
                    // The float is read once: a plain variable or parameter stands for itself; anything else (a call, a load, a computation) is put into a variable of its own in front
                    // of the loop, and only when the line that put it into the bytes stands between the guard and the fill, where the loop takes its place (review 14, finding 1: `getf()`
                    // was called in every pass)
                    if (fl is not null && ISV.Is(val) && s.body.Where(y => y.StartsWith($"*({fl}*)&{val} = ")).ToLst() is { Count: 1 } PD && !s.body.Any(y => y.StartsWith(val + " = "))
                        && s.body.Count(y => word(val).Has(y)) == 2) {
                        string X0 = PD[0].Cut(($"*({fl}*)&{val} = ").Length, -1); bool inpad = B.Cut(0, k0).Any(y => y.line && y.h == PD[0]);
                        if (re.match(@"^[av]\d+$", plain(X0)) is not null || NUMB.match(X0) is M nb && nb.end() == X0.Length) { x = plain(X0); Te = fl; punned = val; }
                        // a load or a call would run on the way that skips the loop as well
                        else if (inpad && !HELD2.Has(X0) && !HELD.Has(X0)) { string v = "v" + str(fresh++); extra.Add($"{fl} {v};"); front.Add(new Nd($"{v} = {X0};")); x = v; Te = fl; punned = val; }
                        // otherwise the whole number with the float's bits is the element, read once where it stands (as before)
                    }
                    if (punned is null && (NUMB.match(val) is not M w0 || w0.end() != val.Length)) {
                        string tv = @typeof(s, val) ?? "";
                        if (!(ISV.Is(val) || ISAR.Is(val)) || tv != Te) {      // read once, in front of the loop: a load inside it would be read again after every store
                            string v = "v" + str(fresh++); extra.Add($"{Te} {v};"); front.Add(new Nd($"{v} = {(tv == Te ? val : $"({Te})" + (ISV.Is(val) || ISAR.Is(val) ? val : $"({val})"))};")); x = v;
                        }
                    }
                    if (S == U) { if (place(O[0], 0) is not string d) return null; body.Insert(0, new Nd($"*({Te}*)({d}) = {x};")); }
                    else {
                        string j = "v" + str(fresh++); extra.Add($"s4 {j};");
                        if (place(O[0], 0, U == 1 ? $" + (s8){j}" : $" + (s8){j} * {U}i64") is not string d) return null;
                        body.InsertRange(0, [new Nd($"{j} = 0;"), new Nd($"while ({j} < {fdiv(S, U)}) {{", [new Nd($"*({Te}*)({d}) = {x};"), new Nd($"{j} = {j} + 1;")], null, "}")]);
                    }
                }
                else {
                    // LoptCheckBlockMoveInitInterf 10158520: two different objects are copied with memcpy, two parts of one object that meet when the distances are left out with memmove
                    string g(string p) => at1(p) is Lin D && D.at.Count == 1 && re.match(@"^(?:\(\w+\))*&?((?:DAT_|v)\w+)$", D.at.Values.First().t) is M u && (u.g(1)[0] == 'D' || D.at.Values.First().t.Contains("&")) ? u.g(1) : "";
                    if (g(O[0]) == "" || g(O[1]) == "" || g(O[0]) == g(O[1]) != (int64(m.g(1), 16) == mm) || place(O[0], 0) is not string d || place(O[1], 0) is not string c) return null;
                    if (S == 1 || S == 2 || S == 4 || S == 8) body.Insert(0, new Nd($"*(s{S}*)({d}) = *(s{S}*)({c});"));
                    else {
                        long u = S % 8 == 0 ? 8 : S % 4 == 0 ? 4 : S % 2 == 0 ? 2 : 1; string M0 = $"M{S / u}s{u}", decl = $"struct {M0} {{ s{u} q[{S / u}]; }};";
                        if (!s.head.Contains(decl)) { s = s.copy(); s.head = s.head.Copy(); s.head.Insert(s.head.Count - 1, decl); }
                        body.Insert(0, new Nd($"*({M0}*)({d}) = *({M0}*)({c});"));
                    }
                }
            }
            if (body.Count == 0) return null;
            Lst<Nd> tail = B.Cut(k), rest = L.Cut(at + 1); bool gives = false;
            if (tail.Count > 0) {
                // the index handed back: its last value was worked out in front of the loop (LoptHoistFinalValues 10157220), the way past the loop returns its start
                static string? given(Nd y) => y.line && y.h.StartsWith("return ") ? y.h.Cut(7, -1) : null;
                if (tail.Count == 1 && rest.Count > 0 && given(tail[0]) is string g1 && given(rest[0]) is string g2 && linear(s, g1, true) is Lin G1 && G1.same(N) && linear(s, g2, true) is Lin G2 && G2.same(A)) gives = true;
                else if (!ends(tail, rest, ReferenceEquals(L, t))) return null;
            }
            foreach (var y in B.Cut(0, k0)) if (!pun(y) && tail.Count > 0 && !gives && rcalt.lines(tail).Any(z => word(rcalt.DEF.match(y.h)!.g(1)).Has(z))) return null;
            body.Add(new Nd($"{i} = {i} + {ONE[T]};"));
            var put = new Lst<Nd>(front) { new Nd($"{i} = {a1};"), new Nd($"while ({i} {rel} {typed(s, e, T)}) {{", body, null, "}") };
            if (gives) { rest[0] = new Nd($"return {i};"); }
            L.SetCut(at, null, [.. put, .. rest]);
            if (wide is not null && rcalt.lines(t).Count(y => word(wide).Has(y)) == 1)                // nothing reads the extended limit any more
                foreach (var (l1, j, _) in rcalt.walk(t).ToLst()) if (l1[j].line && sets(wide).Has(l1[j].h)) { l1.RemoveAt((int)j); break; }
            if (WHY) Console.Error.WriteLine($"block {FOR.Value} {(moves ? "move" : "fill")}");
            return rcalt.made(s, t, extra);
        }
    }
}
