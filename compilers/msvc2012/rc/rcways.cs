using A = rcalt;

/// <summary>rcways: arrangements of if / else / goto / return in the source that end as the same blocks (alternatives, see rcalt).
///
/// The compiler joins what the source wrote several times, any size, in three places:
///   FgTryTailMerge 100b6d60        equal instructions at the end of two ways that meet, in any order the dependencies allow
///   FgDoCommonTailMerge 100b4e10   two jumps to one label: a whole block, or more than 20 bytes, in strict order
///   FgDoCommonHeadMerge 10177ff0   two jumps to a label nothing falls into: the common end in front of the jumps, one instruction is enough
/// and FgEarlyTailDup 1016b3f0 / FgCodeMotion 10048d90 copy a short end again.  A person writes no goto (6 of 158 true sources of 120-900
/// bytes hold one, 51 of 158 best texts of the reader), so a jump into another arm stands for a copy of the code there.
///
///   dup    `goto L;` -> the statements behind L up to the place where both ways meet
///   fork   `if (C) { v = X; } else { v = Y; } S(v);` -> S at the end of both arms, S = a block with its test as well
///   hole   returns that differ in one operand: `V = X1;` .. `V = X2;` and one `return f(V);`
///   into   returns on several ways: the variable that one of them returns takes all the others</summary>
public static partial class rcways {
    public static readonly Rx LABEL = re.compile(@"^(L\d+): ;$");
    public static readonly Rx GOTO = re.compile(@"\bgoto (L\d+);");
    public static readonly Rx AUTO = re.compile(@"^auto (v\d+) = ");

    // ---- where a list hangs, where the flow goes
    /// <summary>{id of a list: (the list its node stands in, index, 1 first body / 2 else)}</summary>
    // rcways.py:26
    public static Dict<Id, (Lst<Nd> L, long k, long j)> hung(Lst<Nd> t) {
        Dict<Id, (Lst<Nd> L, long k, long j)> @out = new();
        void go(Lst<Nd> L) {
            foreach (var (k, n) in enumerate(L)) {
                if (n.line) continue;
                foreach (var (j, x) in new[] { (1L, n.b), (2L, n.e) })
                    if (x is not null) {
                        @out[new Id(x)] = (L, k, j);
                        go(x);
                    }
            }
        }
        go(t);
        return @out;
    }

    /// <summary>a loop or a switch</summary>
    // rcways.py:42
    public static bool loopy(Nd n) => !n.line && !A.isif(n) && !n.h.StartsWith('{');

    /// <summary>(list, index) of the innermost loop or switch around a list, or None</summary>
    // rcways.py:47
    public static (Lst<Nd> L, long k)? around(Dict<Id, (Lst<Nd> L, long k, long j)> par, Lst<Nd> L) {
        while (par.TryGet(new Id(L), out var p)) {
            if (loopy(p.L[p.k])) return (p.L, p.k);
            L = p.L;
        }
        return null;
    }

    // rcways.py:57
    public static Dict<string, (Lst<Nd> L, long i)> labels(Lst<Nd> t) {
        Dict<string, (Lst<Nd> L, long i)> @out = new();
        foreach (var (M, j, _) in A.walk(t)) if (M[j].line && LABEL.match(M[j].h) is M m) @out[m.g(1)] = (M, j);
        return @out;
    }

    static readonly Rx JUMPS = re.compile(@"^goto (L\d+);$");
    public static bool cased(Nd n) => n.line && (n.h.StartsWith("case ") || n.h.StartsWith("default:"));
    /// <summary>where the flow goes from position i of the list L on: (list, index) of a statement that does something, None = the end
    /// of the function, round: (list, index) of a loop, the end of its body</summary>
    /// a `case` in a switch body is a label like any other (the way falls into it)
    // rcways.py:61
    public static (bool round, Lst<Nd> L, long i)? place(Dict<Id, (Lst<Nd> L, long k, long j)> par, Dict<string, (Lst<Nd> L, long i)> labs, Lst<Nd> L, long i) {
        Set<string> had = [];
        while (true) {
            while (i >= L.Count) {
                if (!par.TryGet(new Id(L), out var p)) return null;
                L = p.L;
                if (loopy(L[p.k])) return (true, L, p.k);
                i = p.k + 1;
            }
            var x = L[i];
            if (x.line && (LABEL.Is(x.h) || cased(x))) {
                i += 1;
                continue;
            }
            var m = x.line ? JUMPS.match(x.h) : null;
            if (m is not null && labs.Has(m.g(1)) && !had.Has(m.g(1))) {
                had.Add(m.g(1));
                (L, i) = labs[m.g(1)];
                continue;
            }
            return (false, L, i);
        }
    }

    // rcways.py:85
    public static (bool, Id, long)? key((bool round, Lst<Nd> L, long i)? q) => q is null ? null : (q.Value.round, new Id(q.Value.L), q.Value.i);

    // rcways.py:89
    public static long size(Nd n) => n.line ? 1 : 1 + sum(n.b! + (n.e ?? []), size);

    static readonly Rx LEAVES = re.compile(@"\) (break|continue);$");
    /// <summary>does a block hold a `break` or `continue` that belongs to a loop around it?</summary>
    // rcways.py:93
    public static bool loose(Nd n) => n.line ? n.h is "break;" or "continue;" || LEAVES.Has(n.h) : !loopy(n) && any(n.b! + (n.e ?? []), loose);

    /// <summary>does the way through the statements leave them at the end?  (A.falls takes every `for (;;)` for endless)</summary>
    // rcways.py:100
    public static bool onwards(Lst<Nd> L) {
        if (!on(L)) return true;
        var x = L[-1L];
        if (x.line) return !A.JUMP.Is(x.h);
        if (A.isif(x)) return x.e is null || onwards(x.b!) || onwards(x.e);
        return !x.h.StartsWith("for (;;") || any(x.b!, loose);
    }

    /// <summary>the statements with f applied to every line (None = left out)</summary>
    // rcways.py:112
    public static Lst<Nd> each(Lst<Nd> L, Func<string, string?> f) {
        Lst<Nd> @out = [];
        foreach (var n in L) {
            if (n.line) {
                string? y = f(n.h);
                if (y is not null) @out.Add(y);
            } else @out.Add(new Nd(f(n.h)!, each(n.b!, f), n.e is null ? null : each(n.e, f), f(n.z!)!));
        }
        return @out;
    }

    static readonly Rx LABELS = re.compile(@"\bL(\d+)\b"), INSIDE = re.compile(@"^(L\d+): ;$", re.M);
    /// <summary>a second copy of statements: labels and `auto` variables get names of their own, labels nobody inside jumps to go</summary>
    // rcways.py:125
    public static Lst<Nd> fresh(Src s, Lst<Nd> t, Lst<Nd> code) {
        string txt = "\n".Join(A.lines(code));
        string whole = "\n".Join(A.lines(t));
        var inside = set(INSIDE.findall(txt));
        var goes = set(GOTO.findall(txt));
        long n = maxOr(LABELS.findall(whole).Select(x => int64(x)), 0);
        Dict<string, string> ren = new();
        foreach (var b in sorted(inside & goes)) {
            n += 1;
            ren[b] = $"L{n}";
        }
        long m = int64(s.@new().Cut(1));
        foreach (var v in once(txt.SplitBy("\n").Select(x => AUTO.match(x)).Where(x => x is not null).Select(x => x!.g(1)))) {
            ren[v] = $"v{m}";
            m += 1;
        }
        var rx = on(ren) ? re.compile($@"\b({"|".Join(ren.Keys)})\b") : null;

        string? f(string x) {
            var q = LABEL.match(x);
            if (q is not null && !ren.Has(q.g(1))) return null;
            return rx is not null ? rx.sub(w => ren[w.g(1)], x) : x;
        }
        return each(code, f);
    }

    /// <summary>without labels nobody jumps to</summary>
    // rcways.py:150
    public static void used(Lst<Nd> t) {
        var goes = set(GOTO.findall("\n".Join(A.lines(t))));

        void go(Lst<Nd> L) {
            L.SetCut(null, null, L.Where(n => !(n.line && LABEL.match(n.h) is M m && !goes.Has(m.g(1)))));
            foreach (var n in L)
                if (!n.line) {
                    go(n.b!);
                    if (n.e is not null) go(n.e);
                }
        }
        go(t);
    }

    /// <summary>`goto L;` = a copy of the code behind L up to the place where the ways meet again</summary>
    // rcways.py:164
    public static Alt dup(string lab, long n, long cap = 40, Func<Lst<Nd>, bool>? only = null) => s => {
        var t = A.tree(s);
        var W = A.walk(t).Where(w => w.L[w.i].line && w.L[w.i].h == $"goto {lab};").Select(w => (w.L, w.i)).ToLst();
        var labs = labels(t);
        if (n >= W.Count || !labs.Has(lab)) return null;
        var (G, g) = W[n];
        bool amid = g + 1 < G.Count && cased(G[g + 1]);              // the end of a case, others behind it (FgDoCommonTailMerge 100b4e10 joins them like any two ends)
        if (g != G.Count - 1 && !amid) return null;
        var par = hung(t);
        Dict<(bool, Id, long)?, string?> goal = new(); (Lst<Nd> P, long k)? arm = null;
        if (amid) goal[key(place(par, labs, G, g + 1))] = null;
        else if (par.Has(new Id(G))) {
            var (P, k, side) = par[new Id(G)];
            if (A.isif(P[k]) && side == 1 && P[k].e is null) {
                arm = (P, k);                                 // the rest of the list becomes the other arm
                goal[key(place(par, labs, P, P.Count))] = null;
            } else goal[key(place(par, labs, G, G.Count))] = null;
        }
        var r = around(par, G);
        if (r is not null) {
            goal.SetDefault(key(place(par, labs, r.Value.L, r.Value.k + 1)), "break;");
            if (!r.Value.L[r.Value.k].h.StartsWith("switch")) goal.SetDefault((true, new Id(r.Value.L), r.Value.k), "continue;");
        }
        bool @void = t.up is not null;
        Lst<Nd> code = []; long num = 0;
        var (L, i) = labs[lab];
        while (true) {
            var q = place(par, labs, L, i);
            if (goal.Has(key(q))) {
                if (on(goal[key(q)])) code.Add(goal[key(q)]!);
                break;
            }
            if (q is null) {
                if (!@void) return null;
                code.Add("return;");
                break;
            }
            if (q.Value.round) return null;
            (_, L, i) = q.Value;
            var x = L[i];
            if (loose(x) && (r is null || around(par, L) is not (Lst<Nd> Q, long j) || !ReferenceEquals(r.Value.L, Q) || r.Value.k != j)) return null;
            code.Add(x.deepcopy());
            num += size(x);
            if (num > cap) return null;
            if (!onwards([x])) break;
            i += 1;
        }
        if (only is not null && !only(code)) return null;
        code = fresh(s, t, code);
        G.SetCut(g, g + 1, code);
        if (arm is not null && onwards(code)) {
            var (P, k) = arm.Value;
            var R = P.Cut(k + 1);
            P.DelCut(k + 1);
            if (on(G)) P[k].e = on(R) ? R : null;
            else if (on(R)) P[k] = new Nd($"if ({A.deny(A.cond(P[k]))}) {{", R, null, "}");
        }
        used(t);
        return A.made(s, t);
    };

    /// <summary>[(label, which goto)] of the jumps written as gotos</summary>
    // rcways.py:231
    public static Lst<(string, long)> spots(Src s) {
        Lst<(string, long)> @out = []; Dict<string, long> had = new();
        foreach (var x in A.lines(A.tree(s)))
            foreach (var b in GOTO.findall(x)) {
                long k = had[b] = had.Get(b, -1) + 1;
                @out.Add((b, k));
            }
        return @out;
    }

    /// <summary>every goto that can be</summary>
    // rcways.py:241
    public static Src? dups(Src s) {
        var o = s; long n0 = s.body.Count;
        foreach (var _ in range(40)) {
            bool found = false;
            foreach (var (b, k) in spots(o)) {
                var q = dup(b, k)(o);
                if (q is not null && q.body.Count < 3 * n0 + 20) {
                    o = q;
                    found = true;
                    break;
                }
            }
            if (!found) break;
        }
        return !ReferenceEquals(o, s) ? o : null;
    }

    // ---- a block behind an if that uses what the arms set
    static readonly Rx SETS = re.compile(@"(?<![\w.)])(v\d+(?:\.\w+)?) = (?!=)");
    /// <summary>variables a list of statements assigns on its own level or below</summary>
    // rcways.py:256
    public static Set<string> sets(Lst<Nd>? L) => new(A.lines(L ?? []).SelectMany(x => SETS.finditer(x)).Select(m => m.g(1)));

    static readonly Rx ANYLABEL = re.compile(@"^L\d+: ;$", re.M);
    /// <summary>(statements behind the if up to the first block, up to the end of the list, default in front) or None</summary>
    // rcways.py:261
    public static Lst<(long, string?)>? canfork(Lst<Nd> L, long i, long cap = 30) {
        var n = L[i];
        if (!A.isif(n) || i + 1 >= L.Count || !(onwards(n.b!) && (n.e is null || onwards(n.e)))) return null;
        string? d = null;
        if (n.e is null && i != 0 && A.isset(L[i - 1])) {
            string v = A.DEF.match(L[i - 1].h)!.g(1);
            if (sets(n.b).Has(v) && re.search($@"\b{v}\b", A.cond(n)) is null && !AUTO.Is(L[i - 1].h)) d = L[i - 1].h;
        }
        var V = sets(n.b) | sets(n.e);
        long j = next(range(i + 1, L.Count).Where(q => !L[q].line || A.JUMP.Is(L[q].h)), L.Count - 1) + 1;
        if (any(L.Cut(i + 1, j), x => x.line && LABEL.Is(x.h))) return null;
        Lst<(long, string?)> @out = [];
        foreach (long e in new[] { j, L.Count }) {
            var R = L.Cut(i + 1, e);
            string txt = "\n".Join(A.lines(R));
            if (on(R) && sum(R, size) <= cap && !ANYLABEL.Has(txt) && any(V, v => re.search($@"\b{re.escape(v)}\b", txt) is not null) &&
                (j - i > 2 || !R[0].line || e > j || d is not null) && !any(@out, o => o.Item1 == e)) @out.Add((e, d));
        }
        return on(@out) ? @out : null;
    }

    /// <summary>`if (C) { A } else { B } R` -> R at the end of both arms (FgTryTailMerge).  m: 0 = up to the first block behind the if, 1 = the
    /// whole rest of the list; turn: the arms change places</summary>
    // rcways.py:285
    public static Alt fork((string, long) k, long m, bool turn) => s => {
        var t = A.tree(s);
        var w = A.at(t, k);
        if (w is null) return null;
        var (L, i, _) = w.Value;
        var c = canfork(L, i);
        if (c is null || m >= c.Count) return null;
        var (e, d) = c[m];
        var (n, R) = (L[i], L.Cut(i + 1, e));
        var a = n.b! + R;
        var b = (d is not null ? [d] : n.e ?? []) + fresh(s, t, new(R.Select(x => x.deepcopy())));
        var node = turn ? new Nd($"if ({A.deny(A.cond(n))}) {{", b, a, "}") : new Nd(n.h, a, b, "}");
        L.SetCut(i - (d is not null ? 1 : 0), e, [node]);
        return A.made(s, t);
    };

    // ---- returns that differ in one operand
    /// <summary>`auto v = E; v = v ? v : v; return g(v);` at the end of a list -> (index of the first line, the return with E written in)</summary>
    // rcways.py:308
    public static (long, string)? kept(Lst<Nd> L, long i) {
        var m = L[i].line ? A.RET.match(L[i].h) : null;
        if (m is null) return null;
        if (i > 1 && L[i - 1].line && L[i - 2].line) {
            var (q, d) = (A.KEEP.match(L[i - 1].h), AUTO.match(L[i - 2].h));
            if (q is not null && d is not null && q[1] == d[1] && re.search($@"\b{d[1]}\b", m.g(1)) is not null) {
                string e = A.DEF.match(L[i - 2].h)!.g(2);
                return (i - 2, re.sub($@"\b{d[1]}\b", _ => "(" + e + ")", m.g(1)));
            }
        }
        return (i, m.g(1));
    }

    // rcways.py:321
    public static bool even(string x) {
        long d = 0;
        foreach (char c in x) {
            d += (c == '(' ? 1 : 0) - (c == ')' ? 1 : 0);
            if (d < 0) return false;
        }
        return d == 0;
    }

    static readonly Rx WORD = re.compile(@"[\w.]");
    /// <summary>the texts E differ in one operand: (front, back, [operand ..]) or None</summary>
    // rcways.py:330
    public static (string, string, Lst<string>)? hole(Lst<string> E) {
        long a = 0;
        while (all(E, x => x.Length > a && x.At(a) == E[0].At(a))) a += 1;
        long b = 0;
        while (all(E, x => x.Length - b > a && x.At(-1 - b) == E[0].At(-1 - b))) b += 1;

        Lst<string> mids() => new(E.Select(x => x.Cut(a, x.Length - b)));
        bool word(char c) => WORD.Is(c.ToString());
        while (a != 0 && any(mids(), x => on(x) && word(x.At(0))) && word(E[0].At(a - 1))) a -= 1;
        while (b != 0 && any(mids(), x => on(x) && word(x.At(-1))) && word(E[0].At(E[0].Length - b))) b -= 1;
        bool done = false;
        foreach (var _ in range(200)) {
            var M = mids();
            if (all(M, x => even(x) && on(x.Strip()))) {
                done = true;
                break;
            }
            if (a != 0 && any(M, x => x.CountOf(")") > x.CountOf("(") || !even(x) && !x.StartsWith('('))) {
                a -= 1;
                while (a != 0 && word(E[0].At(a)) && word(E[0].At(a - 1))) a -= 1;
            } else if (b != 0) b -= 1;
            else return null;
        }
        if (!done) return null;
        return (E[0].Cut(null, a), E[0].Cut(E[0].Length - b), mids());
    }

    static readonly Rx CASTED = re.compile(@"^\((?:[su]\d)\)\((.*)\)$");
    /// <summary>the casts of a returned value, which say nothing about the place that is read</summary>
    // rcways.py:363
    public static string plainer(string e) {
        while (true) {
            var m = CASTED.match(e);
            if (m is null || !even(m.g(1))) return e;
            e = m.g(1);
        }
    }

    static readonly Rx WORDS = re.compile(@"[\w.]+"), CASTS = re.compile(@"\((?:[suf]\d|P)\)"), LOADS = re.compile(@"\*\([suf]\d\*\)(?:\(s8\))?$");
    /// <summary>[(front, back)] of the returns that are one statement with one operand open</summary>
    // rcways.py:372
    public static Lst<(string, string)> holes(Src s) {
        var t = A.tree(s);
        Dict<string, Lst<string>> G = new();
        foreach (var (L, i, _) in A.walk(t)) {
            var q = kept(L, i);
            if (q is not null) {
                string e = plainer(q.Value.Item2);
                string sk = WORDS.sub("w", CASTS.sub("", e));
                G.SetDefault(sk.Cut(-12), () => []).Add(e);
            }
        }
        Lst<(string, string)> @out = [];
        foreach (var E0 in G.Values) {
            var E = once(E0);
            if (E.Count < 2 || min(E.Select(x => (long)x.Length)) < 12) continue;
            var h = hole(E);
            if (h is not null && h.Value.Item1.Length + h.Value.Item2.Length >= 10 && LOADS.Has(h.Value.Item1)) @out.Add((h.Value.Item1, h.Value.Item2));
        }
        return @out;
    }

    static readonly Rx VAR = re.compile(@"^v\d+(\.o)?$"), SIGNS = re.compile(@"^((?:\([su]\d\))*)");
    /// <summary>`return f(X1);` .. `return f(X2);` -> `V = X1; goto L;` .. `V = X2; L: return f(V);`: one statement behind ways that each set a
    /// pointer; copied per way afterwards (FgCodeMotion: at most 20 bytes)</summary>
    // rcways.py:393
    public static Alt onehole(string front, string back) => s => {
        var t = A.tree(s);
        Lst<(Lst<Nd>, long, long, string)> W = [];
        foreach (var (L, i, _) in A.walk(t)) {
            var q = kept(L, i);
            if (q is null) continue;
            string e = plainer(q.Value.Item2);
            if (e.StartsWith(front, StringComparison.Ordinal) && e.EndsWith(back, StringComparison.Ordinal) && e.Length > front.Length + back.Length) {
                string x = e.Cut(front.Length, e.Length - back.Length);
                if (even(x)) W.Add((L, q.Value.Item1, i, x));
            }
        }
        if (W.Count < 2) return null;
        string V = s.@new();
        string lab = $"L{1 + maxOr(LABELS.findall("\n".Join(s.body)).Select(x => int64(x)), 0)}";
        Dict<Id, long> moved = new();                             // how far a list has grown through the returns replaced in it before
        foreach (var (z, (L, a0, i0, x)) in enumerate(W)) {
            long far = moved.Get(new Id(L), 0), a = a0 + far, i = i0 + far;
            bool last = z == W.Count - 1;
            string m = A.RET.match(L[i].s)!.g(1);
            string y = A.bare2(x);
            Lst<Nd> @new = [$"{V} = (P){(x.StartsWith('(') && even(x.Cut(1, -1)) && x.EndsWith(')') ? x : $"({x})")};"];
            if (VAR.Is(y) && a != 0 && L[a - 1].line && L[a - 1].h.StartsWith(y + " = ", StringComparison.Ordinal) && y.Contains('.')) {
                string e = L[a - 1].h.Cut(y.Length + 3, -1);
                if (re.findall($@"\b{re.escape(y)}\b", "\n".Join(A.lines(t))).Count == 2) (@new, a) = ([$"{V} = (P){e};"], a - 1);
            }
            if (last) {
                string c = SIGNS.match(m)!.g(1);
                @new.Extend([$"{lab}: ;", $"return {c}({front}(s8){V}{back});"]);
            } else @new.Add($"goto {lab};");
            L.SetCut(a, i + 1, @new);
            moved[new Id(L)] = far + @new.Count - (i + 1 - a);
        }
        return A.made(s, t, [$"    P {V};"]);
    };

    // ---- the variable that one return hands over takes all the others
    static readonly Rx RTYPE = re.compile(@"^(?:extern ""C"" )?(\w+) rt_fn\("), RETURN = re.compile(@"\breturn (.*);$"), VNAME = re.compile(@"^(v\d+)(\.o)?$"), HOLDER = re.compile(@"^struct \{ (\w+) o; \}$");
    /// <summary>variables of the return type that some way returns</summary>
    // rcways.py:432
    public static Lst<string> takers(Src s) {
        var m = RTYPE.match(s.head[-1L]);
        if (m is null || !A.SIZE.Has(m.g(1))) return [];
        Lst<string> @out = [];
        foreach (var x in s.body) {
            var r = RETURN.search(x);
            string y = r is not null ? A.bare2(r.g(1)) : "";
            var q = VNAME.match(y);
            if (q is null || @out.Contains(y)) continue;
            var (T, arr) = s.type(q.g(1));
            if (on(q[2])) {
                var w = on(T) ? HOLDER.match(T!) : null;
                T = w is not null ? w.g(1) : null;
            }
            if (T is not null && A.SIZE.Has(T) && !arr && A.SIZE[T] == A.SIZE[m.g(1)] && (T[0] == 'f') == (m.g(1)[0] == 'f')) @out.Add(y);
        }
        return @out;
    }

    static readonly Rx JUMPING = re.compile(@"\bgoto\b");
    /// <summary>returns on several ways = one variable V, which one of them returns already, handed over at the end</summary>
    // rcways.py:453
    public static Alt into(string V) => s => {
        Lst<Nd>? t; var self = re.compile($@"^{re.escape(V)} = (?:\([suf]\d\)|\()*{re.escape(V)}\)*;$");
        if (any(s.body, JUMPING.Has)) {
            var b = A.leaving(s, V, null, false);
            if (b is null) return null;
            t = A.parse(new(b.Where(x => !self.Is(x))));
        } else {
            t = A.ends(A.tree(s), V);
            if (t is null) return null;
            foreach (var x in once(A.lines(t).Where(self.Is))) t = A.without(t, x);
            t.Add($"return {V};");
        }
        var o = A.made(s, t);
        return o.body != s.body ? o : null;
    };

    static readonly Rx RHEAD = re.compile(@"^((?:extern ""C"" )?)([us])([124]) rt_fn\("), RLINE = re.compile(@"\s*(?:.*\) )?return .*;$"), DECL = re.compile(@"\s*(\w+) (v\d+);$"),
        WIDER = re.compile(@"\([us]4\)(v\d+)$"), NUMBER = re.compile(@"((?:\([us]4\))?-?\d+u?)$"), BARENUM = re.compile(@"\(\w+\)|u$"), ISV = re.compile(@"v\d+$"),
        RNAME = re.compile(@"\b[us]\d rt_fn\("), RWHOLE = re.compile(@"\breturn .*;$");
    /// <summary>the other width of the returned value: a function that returns a byte and one that returns the same byte as int write the
    /// same `movzx eax, r8` when the value lies in a register (the byte form is widened by the return itself), so the lifter's
    /// axis `rb` can only choose at the lift; here the same step from any text the search stands on</summary>
    // rcways.py:473
    public static Src? retwidth(Src s) => width(s);

    static readonly Rx AHEAD = re.compile(@"^((?:extern ""C"" )?[\w ]+\*? rt_fn\()([^()]*)\)$"), HOME = re.compile(@"&a(\d+)\b"), PARAM = re.compile(@"\ba(\d+)\b");
    /// <summary>The function itself as one with `...`: MdmGenProlog 10092c80 stores the registers of the open parameters to their home places in front of
    /// everything else, and the first open one is read only through its address (va_start 0xdd: address of the last named one + 8)</summary>
    public static Src? dots(Src s) {
        var m = AHEAD.match(s.head[-1L]);
        if (m is null) return null;
        var P = m.g(2).SplitBy(",").Select(x => x.Strip()).ToLst();
        var H = new HashSet<long>(s.body.SelectMany(y => HOME.finditer(y)).Select(q => int64(q.g(1))));
        if (H.Count != 1) return null;
        long k = H.First();
        if (k < 1 || k >= P.Count) return null;
        Lst<string> B = [];
        foreach (string y in s.body) {
            string z = y.Strip();
            if (range(k, P.Count).Any(j => z == $"a{j} = a{j};")) continue;
            string w = y.Replace($"(s8)&a{k}", $"((s8)&a{k - 1} + 8i64)");
            if (PARAM.finditer(w).Any(q => int64(q.g(1)) >= k)) return null;
            B.Add(w);
        }
        var o = s.copy(); o.head = list(s.head); o.body = B;
        o.head[-1L] = $"{m.g(1)}{", ".Join(P.Cut(0, k) + ["..."])})";
        return o;
    }

    static Src? width(Src s) {
        var m = RHEAD.match(s.head[-1L]);
        if (m is null) return null;
        var R = range(s.body.Count).Where(i => RLINE.Is(s.body[i])).ToLst();
        if (!on(R)) return null;
        var E = R.Select(i => RETURN.search(s.body[i])!.g(1)).ToLst();
        Dict<string, string> ty = new();
        foreach (var d in s.decl) {
            var q = DECL.match(d);
            if (q is not null) ty[q.g(2)] = q.g(1);
        }
        string w; Lst<string> N;
        if (m[3] == "4") {
            Set<string?> T = new(E.Select(e => WIDER.match(e)).Where(q => q is not null).Select(q => ty.Get(q!.g(1))));
            if (T.Count != 1 || !(T <= new Set<string?> { "u1", "s1", "u2", "s2" })) return null;
            w = T.Pop()!;
            N = [];
            foreach (var e in E) {
                var q = WIDER.match(e) ?? NUMBER.match(e);
                if (q is null) return null;
                N.Add(q.g(1)[0] == 'v' ? q.g(1) : $"({w}){BARENUM.sub("", q.g(1))}");
            }
        } else {
            w = m[2] + "4";
            N = new(E.Select(e => !ISV.Is(e) ? $"({w})({e})" : $"({w}){e}"));
        }
        var z = s.copy();
        z.head = s.head.Cut(null, -1) + new Lst<string> { RNAME.sub(w + " rt_fn(", s.head[-1L], 1) };
        foreach (var (i, e) in zip(R, N)) z.body[i] = RWHOLE.sub(_ => $"return {e};", z.body[i]);
        return z;
    }

    /// <summary>[(kind, name, function)]</summary>
    // rcways.py:510
    public static Lst<(string, string, Alt)> alternatives(Src s, Lst<Nd>? t = null) {
        Lst<(string, string, Alt)> M = [];
        var J = spots(s);
        foreach (var (b, k) in J) M.Add(("dup", $"dup {b} #{k}", dup(b, k)));
        if (J.Count > 1) M.Add(("dup", "dup all", dups));
        t ??= A.tree(s);
        foreach (var (k, (L, i, _)) in A.places_of(t).ToLst()) {
            var c = A.isif(L[i]) ? canfork(L, i) : null;
            foreach (long m in range(c?.Count ?? 0))
                foreach (bool turn in new[] { false, true })
                    M.Add(("fork", $"fork{" all".Times(m)}{(turn ? " turned" : "")} {k.Item1.Cut(null, 44)}{(k.Item2 != 0 ? $" #{k.Item2}" : "")}", fork(k, m, turn)));
        }
        long n = count(s.body, x => x.Contains("return "));
        if (n != 0) M.Add(("retw", "other width of the return", retwidth));
        if (dots(s) is not null) M.Add(("dots", "variadic", dots));
        if (n > 1) {
            foreach (var (a, b) in holes(s)) M.Add(("hole", "one return, operand open " + a.Cut(null, 30), onehole(a, b)));
            foreach (var v in takers(s)) M.Add(("result", "result into " + v, into(v)));
        }
        return M;
    }
}
