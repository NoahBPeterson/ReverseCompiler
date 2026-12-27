/// <summary>rccall: the calls of a printed text, their arguments and results in the other forms the source may have had
/// (alternatives: functions Src -> Src or None, listed by `alternatives`)
///
/// join     the same statements at the end of both arms stood once behind them.  FgTryTailMerge 100b6d60 / FgTryCommonTailMerge
///          100b4d10 make one of two, FgEarlyTailDup 1016b3f0 two of one: the text may have either
/// differ   the last statements of both arms are the same but for one value: a variable set in the arms and one statement behind
///          them, or `c ? a : b` inside the statement
/// twice    the reverse for a call: `f(c ? a : b)` was a call in each arm, its result in a variable
/// comma    `c &amp;&amp; f(x)`: `c &amp;&amp; (w = x, f(w))`
/// held     the value of an object with an address (or of a field) is read once into a variable, which is used behind calls</summary>
public static partial class rccall {
    public static readonly Rx DEF = rcalt.DEF, JUMP = rcalt.JUMP, CALL = rcalt.CALL;
    public static readonly Rx LABEL = re.compile(@"^L\d+:");
    public static string ARITY = env("RC_ARITY", "1");
    public static readonly Dict<string, long> SIZE = new([("s1", 1), ("u1", 1), ("s2", 2), ("u2", 2), ("s4", 4), ("u4", 4), ("f4", 4), ("s8", 8), ("u8", 8), ("f8", 8), ("P", 8)]);

    /// <summary>`x in SIZE` for a type that may be unknown</summary>
    static bool sized([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? T) => T is not null && SIZE.Has(T);
    /// <summary>is the last statement of the list a jump</summary>
    static bool jumps(Lst<Nd> A) => A.Count > 0 && A[-1].line && JUMP.Is(A[-1].h);
    static Rx word(string v) => re.compile($@"\b{v}\b");
    static Lst<Nd> plain(IEnumerable<string> L) => new(L.Select(x => new Nd(x)));
    /// <summary>`except (ValueError, AssertionError, IndexError)` around rcread.nodes</summary>
    static bool unread(Exception x) => isValue(x) || x is AssertionError || isIndex(x);

    // ---- arms
    /// <summary>the arm without the jump J at its end; None when it leaves another way</summary>
    // rccall.py:25
    public static Lst<Nd>? cut(Lst<Nd> A, string J) {
        if (jumps(A)) return A[-1].h == J ? A.Cut(null, -1) : null;
        return rcalt.falls(A) ? A.Copy() : null;
    }

    /// <summary>(arm, other arm, what stands behind both) of the test L[i], the statements behind it being an arm as well when the
    /// first one leaves; None = no two ways that meet</summary>
    // rccall.py:32
    public static (Lst<Nd>, Lst<Nd>, Lst<Nd>)? split(Lst<Nd> L, long i, Nd? up) {
        var n = L[i];
        if (!rcalt.isif(n)) return null;
        if (n.e is not null) {
            Lst<Nd> A = n.b!, B = n.e, rest = L.Cut(i + 1);
            string? a = jumps(A) ? A[-1].h : null, b = jumps(B) ? B[-1].h : null;
            if (a is null && b is null) return (A.Copy(), B.Copy(), rest);
            string J = on(a) ? a : b!;
            var (x, y) = (cut(A, J), cut(B, J));
            if (x is null || y is null || !on(rest) && up != J && !(on(A) && on(B) && A[-1] == B[-1] && B[-1] == J) || on(rest) && !(A.Cut(-1) == B.Cut(-1))) return null;
            return (x, y, on(rest) ? rest : up != J ? [J] : []);
        } else {
            var A = n.b!;
            string? J = jumps(A) ? A[-1].h : null;
            if (J is null) return null;
            var B = L.Cut(i + 1);
            if (any(B, x => x.line && LABEL.Is(x.h))) return null;
            if (jumps(B)) {
                if (B[-1].h != J) return null;
                return (A.Cut(null, -1), B.Cut(null, -1), [J]);
            }
            if (up != J) return null;
            return (A.Cut(null, -1), B, []);
        }
    }

    /// <summary>[(list, index)] of the statements that run last on the ways through A; None when one way has none or leaves</summary>
    // rccall.py:64
    public static Lst<(Lst<Nd>, long)>? leaves(Lst<Nd> A) {
        if (!on(A)) return null;
        var x = A[-1];
        if (x.line) return JUMP.Is(x.h) || LABEL.Is(x.h) ? null : [(A, A.Count - 1)];
        if (rcalt.isif(x) && x.e is not null) {
            var (a, b) = (leaves(x.b!), leaves(x.e));
            return a is null || b is null ? null : a + b;
        }
        return null;
    }

    // rccall.py:77
    public static Lst<Nd> deep(Lst<Nd> A) => new(A.Select(x => x.line ? x : new Nd(x.h, deep(x.b!), x.e is not null ? deep(x.e) : null, x.z!)));

    public static readonly Rx NIL = re.compile(@"^!?\(?(?:\((?:[su]\d|P)\))*\(*([av]\d+)\)* (!=|==) (?:\((?:[su]\d|P)\))*0(?:i64|ui64|u)?\)?$");
    static readonly Rx ZERO = re.compile(@"^(?:\((?:[su]\d|P)\))*0(?:i64|ui64|u)?$");

    /// <summary>do two statements say the same, one of them in an arm where the variable `zero` is 0</summary>
    // rccall.py:84
    public static string? same(string x, string y, string? zero) {
        if (x == y) return x;
        if (on(zero)) {
            var rx = re.compile($@"(?:\((?:[su]\d|P)\))*\(*\b{zero}\b\)*");
            var (m, n) = (DEF.match(x), DEF.match(y));
            if (m is not null && n is not null && m[1] == n[1] && !CALL.Has(x) && rx.fullmatch(m.g(2)) is not null && ZERO.Is(n.g(2))) return x;
        }
        return null;
    }

    /// <summary>the statements at the end that all ways through both arms have in common (the text of the first arm)</summary>
    // rccall.py:97
    public static Lst<string> common(Lst<Nd> a, Lst<Nd> b, string? zero = null) {
        Lst<string> k = [];
        while (true) {
            var (P, Q) = (leaves(a), leaves(b));
            if (P is null || Q is null) break;
            string X = P[0].Item1[P[0].Item2].h;
            if (any(P, q => q.Item1[q.Item2].h != X) || any(Q, q => same(X, q.Item1[q.Item2].h, zero) is null)) break;
            k.Insert(0L, X);
            foreach (var (M, j) in P + Q) M.Del(j);
        }
        return k;
    }

    /// <summary>(variable, which arm it is 0 in) of a test against 0</summary>
    // rccall.py:113
    public static (string?, long?) nil(string c) {
        var m = NIL.match(c);
        if (m is null) return (null, null);
        bool eq = m[2] == "==" != c.StartsWith("!(");
        return (m[1], eq ? 0 : 1);
    }

    /// <summary>the test with what is left of its arms, then S, then the rest</summary>
    // rccall.py:122
    public static bool dropped(Lst<Nd> L, long i, Lst<Nd> a, Lst<Nd> b, Lst<string> S, Lst<Nd> rest) {
        string c = rcalt.cond(L[i]);
        Lst<Nd>? n;
        if (on(a)) n = [new Nd($"if ({c}) {{", a, on(b) ? b : null, "}")];
        else if (on(b)) n = [new Nd($"if ({rcalt.deny(c)}) {{", b, null, "}")];
        else n = CALL.Has(c) ? null : [];
        if (n is null) return false;
        L.SetCut(i, null, n + plain(S) + rest);
        return true;
    }

    // rccall.py:137
    public static long canjoin(Lst<Nd> L, long i, Nd? up) {
        if (split(L, i, up) is not var (a, b, _)) return 0;
        var (v, z) = nil(rcalt.cond(L[i]));
        (a, b) = (deep(a), deep(b));
        return (z == 0 ? common(b, a, v) : common(a, b, v)).Count;
    }

    /// <summary>the statements both arms end with stand once behind the test</summary>
    // rccall.py:146
    public static Alt join((string, long) k, long most = 99) => s => {
        var t = rcalt.tree(s);
        if (rcalt.at(t, k, (l, j, u) => canjoin(l, j, u) != 0) is not var (L, i, up)) return null;
        var (a, b, rest) = split(L, i, up)!.Value;
        (a, b) = (deep(a), deep(b));
        var (v, z) = nil(rcalt.cond(L[i]));
        var S = z == 0 ? common(b, a, v) : common(a, b, v);
        if (S.Count > most) {
            foreach (var M in new[] { a, b }) M.Extend(plain(S.Cut(null, -most)));                           // the first ones stay in the arms
            S = S.Cut(-most);
        }
        return dropped(L, i, a, b, S, rest) ? rcalt.made(s, t) : null;
    };

    // ---- one value apart
    static readonly Rx KCAST = re.compile(@"^\((\w+)\)"), KLOAD = re.compile(@"^\*\((?:volatile )?(\w+)\*\)"), KINT = re.compile(@"^\(?-?\d+(u?i64|u)?\)?$"), KF4 = re.compile(@"^-?\d+\.\d*(e[-+]?\d+)?f$"),
        KF8 = re.compile(@"^-?\d+\.\d*(e[-+]?\d+)?$"), KVAR = re.compile(@"^([av]\d+)$"), KNAME = re.compile(@"^(FUN_\w+|DAT_\w+)(\(|$)");
    /// <summary>the type of the value of an expression as far as its text tells</summary>
    // rccall.py:167
    public static string? kind(Src s, string e) {
        e = e.Strip();
        while (e.StartsWith('(') && rcalt.match(e, 0) == e.Length - 1) e = e.Cut(1, -1);
        var m = KCAST.match(e) ?? KLOAD.match(e);
        if (m is not null && SIZE.Has(m.g(1))) return m[1];
        m = KINT.match(e);
        if (m is not null) return m[1] switch { "i64" => "s8", "ui64" => "u8", "u" => "u4", _ => "s4" };
        if (KF4.Is(e)) return "f4";
        if (KF8.Is(e)) return "f8";
        m = KVAR.match(e);
        if (m is not null) {
            var (T, arr) = s.type(m.g(1));
            T = on(T) ? T : s.formals().Get(m.g(1));
            return sized(T) && !arr ? T : null;
        }
        m = KNAME.match(e);
        if (m is not null) {
            var h = re.search($@"\bextern ""C"" (?:volatile )?(\w+) {m[1]}\b", "\n".Join(s.head));
            return h is not null && SIZE.Has(h.g(1)) ? h[1] : null;
        }
        return null;
    }

    /// <summary>[(start, end)] of the expressions of a statement one of which may be a variable</summary>
    // rccall.py:194
    public static Lst<(long, long, string)> slots(string x) {
        Lst<(long, long, string)> @out = [];
        string y = x.EndsWith(';') ? x : x + ";";
        foreach (var (col, e, _) in !x.StartsWith("return ") ? rcread.spans(y) : [(7, x.Cut(7, -1), "use")]) {
            Lst<(string kind, long a, long b, string? up)> L;
            try { L = rcread.nodes(e); } catch (Exception q) when (unread(q)) { continue; }
            @out.Extend(L.Select(n => (col + n.a, col + n.b, n.kind)));
        }
        return @out;
    }

    static readonly Rx LASTCAST = re.compile(@"\((?:[suf]\d|P)\)$");
    /// <summary>(start, end in x, start, end in y): the only value two statements differ in</summary>
    // rccall.py:208
    public static (long, long, long, long)? apart(string x, string y) {
        if (x == y) return null;
        long p = 0;
        while (p < min(x.Length, y.Length) && x.At(p) == y.At(p)) p += 1;
        long q = 0;
        while (q < min(x.Length, y.Length) - p && x.At(-1 - q) == y.At(-1 - q)) q += 1;
        Dict<(long, long), string> P = new(), Q = new();
        foreach (var (a0, b0, k) in slots(x)) if (a0 <= p && b0 >= x.Length - q) P[(a0, x.Length - b0)] = k;
        foreach (var (a0, b0, k) in slots(y)) if (a0 <= p && b0 >= y.Length - q) Q[(a0, y.Length - b0)] = k;
        var B = sorted(P.Keys.Where(r => Q.Has(r)), r => (-r.Item1, -r.Item2));
        B = new(B.Where(r => P[r] != "par" || Q[r] != "par"));
        if (!on(B)) return null;
        var (a, b) = B[0];
        var m = DEF.match(x);
        if (x.Contains(" = ") && (m is not null && a < x.Index(" = ") + 3 || x.StartsWith("*(") && a < x.Index(" = ") + 3)) return null;
        while (LASTCAST.search(x.Cut(null, a)) is M c && x.Cut(null, a) == y.Cut(null, a)) a = c.start();                      // with the casts in front of it
        return (a, x.Length - b, a, y.Length - b);
    }

    // rccall.py:233
    public static (long, long, long, long)? candiffer(Lst<Nd> L, long i, Nd? up) {
        if (split(L, i, up) is not var (a, b, _)) return null;
        var (P, Q) = (leaves(a), leaves(b));
        if (P is null || Q is null || P.Count != 1 || Q.Count != 1) return null;
        string x = P[0].Item1[P[0].Item2].h, y = Q[0].Item1[Q[0].Item2].h;
        if (!(CALL.Has(x) || rcalt.STORE.Is(x)) || x.StartsWith("auto ") || y.StartsWith("auto ")) return null;
        return apart(x, y);
    }

    static readonly Rx DEST = re.compile(@"^\*\((\w+)\*\)");
    /// <summary>`if (c) S(a); else S(b);`: v = a / v = b, S(v) behind (put: S(c ? a : b))</summary>
    // rccall.py:246
    public static Alt differ((string, long) k, bool put = false) => s => {
        var t = rcalt.tree(s);
        if (rcalt.at(t, k, (l, j, u) => candiffer(l, j, u) is not null) is not var (L, i, up)) return null;
        var (a, b, rest) = split(L, i, up)!.Value;
        (a, b) = (deep(a), deep(b));
        var ((P, p), (Q, q)) = (leaves(a)![0], leaves(b)![0]);
        string x = P[p].h, y = Q[q].h;
        var (a0, a1, b0, b1) = apart(x, y)!.Value;
        string e = x.Cut(a0, a1), g = y.Cut(b0, b1);
        string? T = kind(s, e) ?? kind(s, g);
        if (DEST.Is(x) && a0 == x.Index(" = ") + 3 && x.Contains(" = ")) T = DEST.match(x)!.g(1);
        if (!sized(T)) return null;
        if (put) {
            if (a.Count > 1 || b.Count > 1) return null;
            string z = $"({rcalt.cond(L[i])} ? ({T})({e}) : ({T})({g}))";
            L.SetCut(i, null, new Lst<Nd> { x.Cut(null, a0) + z + x.Cut(a1) } + rest);
            return rcalt.made(s, t);
        }
        string v = s.@new();
        (P[p], Q[q]) = ($"{v} = {e};", $"{v} = {g};");
        L.SetCut(i, null, new Lst<Nd> { new Nd($"if ({rcalt.cond(L[i])}) {{", a, b, "}"), x.Cut(null, a0) + v + x.Cut(a1) } + rest);
        return rcalt.made(s, t, [$"{T} {v};"]);
    };

    /// <summary>`if (c) return f(a); return f(b);`</summary>
    // rccall.py:278
    public static (long, long, long, long)? canreturn(Lst<Nd> L, long i, Nd? up) {
        var n = L[i];
        if (!rcalt.isif(n) || !on(n.b) || !n.b[-1].line || !n.b[-1].h.StartsWith("return ")) return null;
        var B = n.e ?? L.Cut(i + 1);
        if (!on(B) || !B[-1].line || !B[-1].h.StartsWith("return ") || n.e is not null && on(L.Cut(i + 1))) return null;
        string x = n.b[-1].h, y = B[-1].h;
        return CALL.Has(x) && CALL.Has(y) ? apart(x, y) : null;
    }

    // rccall.py:290
    public static Alt onereturn((string, long) k, bool put = false) => s => {
        var t = rcalt.tree(s);
        if (rcalt.at(t, k, (l, j, u) => canreturn(l, j, u) is not null) is not var (L, i, up)) return null;
        var n = L[i];
        var (A, B) = (n.b!.Copy(), (n.e ?? L.Cut(i + 1)).Copy());
        string x = A[-1].h, y = B[-1].h;
        var (a0, a1, b0, b1) = apart(x, y)!.Value;
        string e = x.Cut(a0, a1), g = y.Cut(b0, b1);
        string? T = kind(s, e) ?? kind(s, g);
        if (!sized(T)) return null;
        if (put) {
            if (A.Count > 1 || B.Count > 1) return null;
            L.SetCut(i, null, [x.Cut(null, a0) + $"({rcalt.cond(n)} ? ({T})({e}) : ({T})({g}))" + x.Cut(a1)]);
            return rcalt.made(s, t);
        }
        string v = s.@new();
        (A[-1], B[-1]) = ($"{v} = {e};", $"{v} = {g};");
        L.SetCut(i, null, [new Nd($"if ({rcalt.cond(n)}) {{", A, B, "}"), x.Cut(null, a0) + v + x.Cut(a1)]);
        return rcalt.made(s, t, [$"{T} {v};"]);
    };

    // ---- a call in each arm
    /// <summary>(start, end) of the only call in the text h that has the variable v among its arguments</summary>
    // rccall.py:318
    public static (long, long)? callof(string h, string v) {
        Lst<(string kind, long a, long b, string? up)> L;
        try { L = rcread.nodes(h); } catch (Exception q) when (unread(q)) { return null; }
        var rx = re.compile($@"(?<![\w.&]){v}\b");
        var R = L.Where(n => n.kind == "call" && rx.Has(h.Cut(n.a, n.b))).Select(n => (n.a, n.b)).ToLst();
        return on(R) ? min(R, r => r.b - r.a) : null;
    }

    /// <summary>`if (c) v = a; else v = b;  if (f(.., v) ..)`: the variable that only hands the value over</summary>
    // rccall.py:329
    public static (string, (long, long))? cantwice(Lst<Nd> L, long i, Nd? up) {
        var n = L[i];
        if (!rcalt.isif(n) || i + 1 >= L.Count || !on(n.b)) return null;
        var x = L[i + 1];
        if (x.line) return null;
        if (!rcalt.isif(x)) return null;
        var P = leaves(n.b);
        var Q = n.e is not null ? leaves(n.e) : null;
        if (P is null || P.Count != 1 || Q is null || Q.Count != 1) return null;
        var (m, q) = (DEF.match(P[0].Item1[P[0].Item2].h), DEF.match(Q[0].Item1[Q[0].Item2].h));
        if (m is null || q is null || m[1] != q[1] || m.g(1)[0] != 'v') return null;
        string v = m.g(1), c = rcalt.cond(x);
        var rx = word(v);
        return callof(c, v) is var (a, b) && rx.findall(c).Count == rx.findall(c.Cut(a, b)).Count ? (v, (a, b)) : null;
    }

    /// <summary>the call in both arms with the value written into it, its result in a variable</summary>
    // rccall.py:351
    public static Alt twice((string, long) k) => s => {
        var t = rcalt.tree(s);
        if (rcalt.at(t, k, (l, j, u) => cantwice(l, j, u) is not null) is not var (L, i, _up)) return null;
        var (v, (a, b)) = cantwice(L, i, _up)!.Value;
        Nd n = L[i], x = L[i + 1];
        string c = rcalt.cond(x);
        string g = c.Cut(a, b);
        string? T = kind(s, g), V = s.type(v).Item1;
        var rx = word(v);
        if (!sized(T) || !sized(V) || sum(s.body, y => rx.findall(y).Count) != 2 + rx.findall(g).Count) return null;
        string r = s.@new();
        var (A, B) = (deep(n.b!), deep(n.e!));
        foreach (var M in new[] { A, B }) {
            var L1 = leaves(M)!;
            assert(L1.Count == 1);
            var (P, p) = L1[0];
            string e = DEF.match(P[p].h)!.g(2);
            P[p] = $"{r} = {rx.sub(_ => $"(({V})({e}))", g)};";
        }
        L[i] = new Nd(n.h, A, B, n.z!);
        L[i + 1] = new Nd($"if ({c.Cut(null, a) + r + c.Cut(b)}) {{", x.b!, x.e, x.z!);
        return rcalt.made(s, t, [$"{T} {r};"]);
    };

    public const string SEL = " ? ";

    /// <summary>[(line, start, end of the call, start, end of the choice)]: calls with `c ? a : b` among the arguments</summary>
    // rccall.py:381
    public static Lst<(long, long, long, long, long)> picks(Src s) {
        Lst<(long, long, long, long, long)> @out = [];
        foreach (var (i, ln) in enumerate(s.body)) {
            if (!ln.Contains(SEL) || !CALL.Has(ln)) continue;
            foreach (var (col, e, _) in rcread.spans(ln)) {
                Lst<(string kind, long a, long b, string? up)> N;
                try { N = rcread.nodes(e); } catch (Exception q) when (unread(q)) { continue; }
                var C = N.Where(n => n.kind == "call").Select(n => (n.a, n.b)).ToLst();
                foreach (var (k, a, b, _) in N) {
                    if (k != "sel") continue;
                    var R = C.Where(c => c.a < a && b < c.b).ToLst();
                    if (on(R)) {
                        var c = min(R, r => r.b - r.a);
                        @out.Add((i, col + c.a, col + c.b, col + a, col + b));
                    }
                }
            }
        }
        return @out;
    }

    /// <summary>c, a, b of `c ? a : b`</summary>
    // rccall.py:404
    public static (string, string, string)? three(string e) {
        long d = 0;
        for (long i = 0; i < e.Length; i++) {
            char ch = e.At(i);
            d += ch is '(' or '[' ? 1 : ch is ')' or ']' ? -1 : 0;
            if (ch == '?' && d == 0) {
                long q = 0;
                foreach (long j in range(i + 1, e.Length)) {
                    d += e.At(j) is '(' or '[' ? 1 : e.At(j) is ')' or ']' ? -1 : 0;
                    if (e.At(j) == '?' && d == 0) q += 1;
                    if (e.At(j) == ':' && d == 0) {
                        if (q == 0) return (e.Cut(null, i).Strip(), e.Cut(i + 1, j).Strip(), e.Cut(j + 1).Strip());
                        q -= 1;
                    }
                }
            }
        }
        return null;
    }

    /// <summary>`S(f(c ? a : b))` came from the call in each arm of a test</summary>
    // rccall.py:422
    public static Alt twocalls((long, long, long, long, long) m) => s => {
        if (!picks(s).Contains(m)) return null;
        var (i, a, b, p, q) = m;
        string ln = s.body[i];
        if (three(ln.Cut(p, q)) is not var (c, x, y)) return null;
        string g = ln.Cut(a, b);
        string A = g.Cut(null, p - a) + x + g.Cut(q - a), B = g.Cut(null, p - a) + y + g.Cut(q - a);
        var o = s.copy();
        var d = DEF.match(ln);
        if (d is not null && !ln.StartsWith("auto ") && ln.Cut(ln.Index(" = ") + 3, -1) == g) {
            o.body.SetCut(i, i + 1, [$"if ({c}) {{", $"{d[1]} = {A};", "} else {", $"{d[1]} = {B};", "}"]);
            return o;
        }
        if (ln == g + ";") {
            o.body.SetCut(i, i + 1, [$"if ({c}) {{", A + ";", "} else {", B + ";", "}"]);
            return o;
        }
        string? T = kind(s, g);
        if (!sized(T) || ln.StartsWith("}", "while")) return null;
        string r = s.@new();
        o.body.SetCut(i, i + 1, [$"if ({c}) {{", $"{r} = {A};", "} else {", $"{r} = {B};", "}", ln.Cut(null, a) + r + ln.Cut(b)]);
        o.decl.Add($"{T} {r};");
        return o;
    };

    // ---- an argument in a variable, inside a condition
    public static readonly Rx SPLIT = re.compile(@" (?:&&|\|\||\?) ");

    /// <summary>[(start, end)] of the arguments of the call e[a:b]</summary>
    // rccall.py:457
    public static Lst<(long, long)> handed(string e, long a, long b) {
        long d = 0, j = b - 1;
        while (j >= a) {
            d += e.At(j) is ')' or ']' ? 1 : e.At(j) is '(' or '[' ? -1 : 0;
            if (d == 0) break;
            j -= 1;
        }
        Lst<(long, long)> @out = []; long i0 = j + 1;
        d = 0;
        foreach (long i in range(j + 1, b)) {
            if (e.At(i) is '(' or '[') d += 1;
            else if (e.At(i) is ')' or ']') d -= 1;
            if (e.At(i) == ',' && d == 0 || i == b - 1) {
                string x = e.Cut(i0, i);
                if (on(x.Strip())) {
                    long p = i0 + x.Length - x.LStrip().Length;
                    @out.Add((p, i));
                }
                i0 = i + 1;
            }
        }
        return @out;
    }

    static readonly Rx SHORT = re.compile(@"^(?:\(\w+\))*\(*(?:[av]\d+|&\w+|-?[\d.]+\w*|DAT_\w+|FUN_\w+)\)*$");
    /// <summary>[(line text, start, end of the call, start, end of the argument)]: computed arguments of calls that run only when an
    /// earlier part of the condition lets them, or in the condition of a loop: no statement can stand in front of them</summary>
    // rccall.py:479
    public static Lst<(string, long, long, long, long)> commas(Src s) {
        Lst<(string, long, long, long, long)> @out = [];
        foreach (string ln in once(s.body)) {
            if (!CALL.Has(ln)) continue;
            foreach (var (col, e, _) in rcread.spans(ln)) {
                bool loop = ln.StartsWith("} while (");
                if (!loop && !SPLIT.Has(e)) continue;
                Lst<(string kind, long a, long b, string? up)> N;
                try { N = rcread.nodes(e); } catch (Exception q) when (unread(q)) { continue; }
                foreach (var (k, a, b, _) in N) {
                    if (k != "call" || !loop && !SPLIT.Has(e.Cut(null, a))) continue;
                    foreach (var (p, q) in handed(e, a, b)) {
                        string x = e.Cut(p, q);
                        if (SHORT.Is(x) || x.Contains(" = ")) continue;
                        if (sized(kind(s, x))) @out.Add((ln, col + a, col + b, col + p, col + q));
                    }
                }
            }
        }
        return @out;
    }

    /// <summary>`c &amp;&amp; f(x)`: `c &amp;&amp; (w = x, f(w))`, what an expanded function in a condition leaves of its variables</summary>
    // rccall.py:507
    public static Alt comma((string, long, long, long, long) m) => s => {
        var (ln, a, b, p, q) = m;
        var at = range(s.body.Count).Where(i => s.body[i] == ln).ToLst();
        if (at.Count != 1) return null;
        var o = s.copy(); string w = s.@new();
        string x = ln.Cut(p, q);
        o.body[at[0]] = $"{ln.Cut(null, a)}({w} = {x}, {ln.Cut(a, p)}{w}{ln.Cut(q, b)}){ln.Cut(b)}";
        o.decl.Add($"{kind(s, x) ?? "None"} {w};");
        return o;
    };

    // ---- parameters that are handed on in the registers they came in
    public static readonly Rx EXT = re.compile(@"^(extern ""C"" (?:[\w ]+?[ *]+))(FUN_\w+)\(([^()]*)\);$");
    static readonly Rx CALLEE = re.compile(@"\b(FUN_\w+)\)?\(");

    /// <summary>[(name of the callee, statement)] of the calls no other call stands in front of on the way from the start: rcx, rdx, r8, r9 may
    /// still hold what the caller of the function left there</summary>
    // rccall.py:526
    public static Lst<(string, string)> fresh(Src s) {
        Lst<(string, string)> @out = [];

        bool one(string x, bool seen) {
            var N = CALLEE.findall(x);
            if (CALL.Has(x)) {
                if (!seen && on(N) && CALL.findall(x).Count == 1) @out.Add((N[0], x));
                return true;
            }
            return seen;
        }

        bool run(Lst<Nd> L, bool seen) {
            foreach (var n in L) {
                if (n.line) seen = one(n.h, seen);
                else {
                    seen = one(n.h, seen);
                    bool a = run(n.b!, seen);
                    bool b = n.e is not null ? run(n.e, seen) : seen;
                    bool fa = !jumps(n.b!);
                    seen = a && fa || b && (n.e is null || !jumps(n.e)) || seen;
                }
            }
            return seen;
        }
        run(rcalt.tree(s), false);
        return @out;
    }

    /// <summary>the end of the bracket that opens behind c in x; None when it stays open</summary>
    static long? closed(string x, long c) {
        long d = 0;
        foreach (long j in range(x.Index("(", c), x.Length)) {
            d += (x.At(j) == '(' ? 1 : 0) - (x.At(j) == ')' ? 1 : 0);
            if (d == 0) return j + 1;
        }
        return null;
    }
    /// <summary>the parameter types of a prototype</summary>
    static Lst<string> kinds(string p) => new(p.SplitBy(",").Select(t => t.Strip()).Where(t => on(t) && t != "void"));

    /// <summary>[(callee, how many arguments, wanted number)]: a last argument that is the function's own parameter in the same register may be
    /// dropped, a parameter behind the last argument may be handed on as well</summary>
    // rccall.py:554
    public static Lst<(string, long, long)> arities(Src s) {
        Dict<string, M> H = new();
        foreach (string y in s.head) if (EXT.match(y) is M m) H[m.g(2)] = m;
        var P = list(s.formals());
        var F = fresh(s); Lst<(string, long, long)> @out = [];
        foreach (string f in once(F.Select(q => q.Item1))) {
            var m = H.Get(f);
            if (m is null || m.g(3).Contains("...")) continue;
            long n = kinds(m.g(3)).Count;
            var rx = word(f);
            var L = s.body.Where(y => rx.Has(y)).ToLst();
            if (L.Count != 1 || n > 4) continue;              // one prototype for all calls
            string x = L[0];
            long c = x.Index(f);
            long b = closed(x, c) ?? throw new TypeError("unsupported operand type(s) for -: 'NoneType' and 'int'");
            var A = handed(x, c, b).Select(q => x.Cut(q.Item1, q.Item2)).ToLst();
            if (A.Count != n) continue;
            long k = n;
            while (k != 0 && k <= P.Count && re.fullmatch($@"(?:\(\w+\))*a{k - 1}", A[k - 1]) is not null) {
                k -= 1;
                @out.Add((f, n, k));
            }
            foreach (long j in range(n + 1, min(P.Count, 4) + 1))
                if (!any(s.body, y => y.StartsWith($"a{j - 1} = ")) && P[j - 1] == $"a{j - 1}") @out.Add((f, n, j));
        }
        return @out;
    }

    /// <summary>the call gets k arguments instead of n</summary>
    // rccall.py:590
    public static Alt arity((string, long, long) m) => s => {
        if (!arities(s).Contains(m)) return null;
        var (g, n, k) = m;
        var T = s.formals();
        var o = s.copy();
        o.head = list(s.head);
        var rx = word(g);
        long i = next(range(o.body.Count).Where(j => rx.Has(o.body[j])));
        string x = o.body[i];
        long c = x.Index(g);
        long b = closed(x, c) ?? throw new TypeError("unsupported operand type(s) for -: 'NoneType' and 'int'");
        var R = handed(x, c, b);
        long h = next(range(o.head.Count).Where(j => EXT.match(o.head[j]) is M y && y[2] == g));
        var e = EXT.match(o.head[h])!;
        var Q = kinds(e.g(3));
        if (k < n) {
            long e0 = k != 0 ? R[k - 1].Item2 : x.Index("(", c) + 1;
            o.body[i] = x.Cut(null, e0) + x.Cut(b - 1);
            Q = Q.Cut(null, k);
        } else {
            var @new = range(n, k).Select(j => $"a{j}").ToLst();
            o.body[i] = x.Cut(null, b - 1) + (n != 0 ? ", " : "") + ", ".Join(@new) + x.Cut(b - 1);
            Q.Extend(range(n, k).Select(j => T[$"a{j}"]).ToLst());
        }
        o.head[h] = $"{e[1]}{g}({", ".Join(Q)});";
        return o;
    };

    // ---- a value held
    static readonly Rx LOCAL = re.compile(@"^(\w+) (v\d+);$"), BLOCKEND = re.compile(@"^(\} else|\}|while)");
    /// <summary>v itself: no member of something else, no member of it, not its address</summary>
    static Rx whole(string v) => re.compile($@"(?<![\w.&]){v}\b(?!\.)");

    /// <summary>locals with an address that are read as plain values, with their types</summary>
    // rccall.py:626
    public static Dict<string, string> shown(Src s) {
        Dict<string, string> @out = new();
        foreach (string d in s.decl) {
            var m = LOCAL.match(d);
            if (m is not null && SIZE.Has(m.g(1)) && any(s.body, x => x.Contains("&" + m[2]))) @out[m.g(2)] = m.g(1);
        }
        return @out;
    }

    /// <summary>lines that read the plain value of v and do not write it</summary>
    // rccall.py:636
    public static Lst<long> reads(Src s, string v) {
        var rx = whole(v); var def = re.compile($@"^(?:auto )?{v} = ");
        return new(range(s.body.Count).Where(i => rx.Has(def.sub("", s.body[i]))));
    }

    /// <summary>[(variable, first line, last line)]: runs of reads one of which stands behind a call</summary>
    // rccall.py:642
    public static Lst<(string, long, long)> helds(Src s) {
        Lst<(string, long, long)> @out = [];
        foreach (string v in shown(s)) {
            var R = reads(s, v);
            var W = range(s.body.Count).Where(i => s.body[i].StartsWith(v + " = ") || s.body[i].Contains("&" + v)).ToLst();
            foreach (var (p, i) in enumerate(R))
                foreach (long q in range(p + 1, R.Count)) {
                    long j = R[q];
                    if (any(W, w => i <= w && w < j)) break;
                    if (any(range(i, j), n => CALL.Has(s.body[n]))) @out.Add((v, i, j));
                }
        }
        return @out;
    }

    /// <summary>a variable gets the value of v in front of line i and is what the lines i .. j read</summary>
    // rccall.py:658
    public static Alt held(string v, long i, long j) => s => {
        if (!helds(s).Contains((v, i, j))) return null;
        var o = s.copy(); string w = s.@new();
        var rx = whole(v);
        foreach (long n in range(i, j + 1)) o.body[n] = rx.sub(w, o.body[n]);
        long k = i;
        while (k > 0 && BLOCKEND.Is(o.body[k])) k -= 1;
        o.body.Insert(k, $"{w} = {v};");
        o.decl.Add($"{shown(s)[v]} {w};");
        return o;
    };

    // rccall.py:676
    public static Lst<(string, string, Alt)> alternatives(Src s) {
        Lst<(string, string, Alt)> M = [];
        var t = rcalt.tree(s);
        foreach (var (k, (L, i, up)) in rcalt.places_of(t).ToLst()) {
            string nm = k.Item1.Cut(null, 44) + (k.Item2 != 0 ? $" #{k.Item2}" : "");
            if (!rcalt.isif(L[i])) continue;
            long n = canjoin(L, i, up);
            if (n != 0) {
                M.Add(("join", $"join {nm}", join(k)));
                if (n > 1) M.Add(("join", $"join 1 {nm}", join(k, 1)));
            }
            if (candiffer(L, i, up) is not null) {
                M.Add(("differ", $"differ {nm}", differ(k)));
                M.Add(("differ", $"differ {nm}, put", differ(k, true)));
            }
            if (canreturn(L, i, up) is not null) {
                M.Add(("differ", $"one return {nm}", onereturn(k)));
                M.Add(("differ", $"one return {nm}, put", onereturn(k, true)));
            }
            if (cantwice(L, i, up) is not null) M.Add(("twice", $"twice {nm}", twice(k)));
        }
        foreach (var m in picks(s)) M.Add(("twice", "two calls " + s.body[m.Item1].Cut(m.Item4, m.Item5).Cut(null, 44), twocalls(m)));
        foreach (var m in commas(s).Cut(null, 24)) M.Add(("comma", "comma " + m.Item1.Cut(m.Item4, m.Item5).Cut(null, 44), comma(m)));
        if (ARITY != "0")
            foreach (var m in arities(s).Cut(null, 8)) M.Add(("arity", $"arity {m.Item1} {m.Item2} -> {m.Item3}", arity(m)));
        var H = helds(s);
        foreach (var (v, i, j) in H.Cut(null, 24)) M.Add(("held", $"held {v} {i} {j}", held(v, i, j)));
        return M;
    }
}
