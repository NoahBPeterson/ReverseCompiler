/// <summary>rcloop: the optimizer's loop phase undone, and a probe table that asks the compiler what this phase does.
///
/// What the phase does to a counted loop `for (T i = A; i &lt; N; i += D) .. base + i * S ..` (compiler routines in brackets):
///   - the test is copied in front of the loop: if (A &lt; N) do { .. } while (..)                      [LgZtripTest1]
///   - an address that is linear in i becomes a variable of its own: p = base + A * S + K in front of the loop,
///     p += S at its end, uses `p + d`                          [LoptFindCandidates, LoptStrengthReduce, LoptInsertIVUpdates]
///   - i is replaced by a count that runs down to 0 when nothing but its own step and the test reads it:
///     c = N - A, --c, `c > 0` unsigned                                       [LoptCalcLoopCount, LoptCountedLoop]
///   - what does not change inside the loop is computed once in front of it           [GoptInvariantCodeMotion]
/// `counted` turns the result back into the loop with an index; the reader offers it as an alternative (rcalt).
///
///   rc rcloop run [part of a name ..]      probe table: printed optimizer list compiled again, straight and undone
///   rc rcloop show NAME                     source, code, printed list, undone text, their codes</summary>
public static partial class rcloop {
    const string DOC = """
        rcloop: the optimizer's loop phase undone, and a probe table that asks the compiler what this phase does.

        What the phase does to a counted loop `for (T i = A; i < N; i += D) .. base + i * S ..` (compiler routines in brackets):
          - the test is copied in front of the loop: if (A < N) do { .. } while (..)                      [LgZtripTest1]
          - an address that is linear in i becomes a variable of its own: p = base + A * S + K in front of the loop,
            p += S at its end, uses `p + d`                          [LoptFindCandidates, LoptStrengthReduce, LoptInsertIVUpdates]
          - i is replaced by a count that runs down to 0 when nothing but its own step and the test reads it:
            c = N - A, --c, `c > 0` unsigned                                       [LoptCalcLoopCount, LoptCountedLoop]
          - what does not change inside the loop is computed once in front of it           [GoptInvariantCodeMotion]
        `counted` turns the result back into the loop with an index; the reader offers it as an alternative (rcalt).

          rc rcloop run [part of a name ..]      probe table: printed optimizer list compiled again, straight and undone
          rc rcloop show NAME                     source, code, printed list, undone text, their codes

        """;
    public const string V = @"[av]\d+";
    public const string NUM = @"-?\d+(?:u|i64|ui64)?";
    /// <summary>an assignment, not a store through the variable (the name goes in for %s)</summary>
    public const string SETS = @"(?<![\w.)])%s = (?!=)";
    public static readonly Rx CASTS = re.compile(@"\((?:[suf]\d|PC?)\)");
    public static readonly Dict<string, string> WIDE = new([("s4", "(s8)%s"), ("u4", "(s8)(u8)%s"), ("s8", "%s"), ("u8", "(s8)%s")]);
    public static readonly Dict<string, string> ONE = new([("s4", "1"), ("u4", "1u"), ("s8", "1i64"), ("u8", "1ui64")]);
    public static readonly Lst<string> ZERO = ["0", "0i64", "0u", "0ui64"];
    public static readonly Dict<string, string> NIL = new([("s4", "0"), ("u4", "0u"), ("s8", "0i64"), ("u8", "0ui64")]);

    static Rx sets(string v) => re.compile($@"(?<![\w.)]){v} = (?!=)");
    static Rx word(string v) => re.compile($@"\b{v}\b");
    static readonly Rx LEAD = re.compile(@"-?\d+");
    // rcloop.py:34
    public static Int num(string x) => int128(LEAD.match(x)!.g());

    static readonly Rx SINGLE = re.compile($@"(?<![\w*])\(({V}|{NUM})\)");
    /// <summary>an expression without casts and without brackets around a single operand</summary>
    // rcloop.py:38
    public static string plain(string e) {
        e = CASTS.sub("", e);
        while (true) {
            string n = SINGLE.sub(@"\1", e);
            if (e.StartsWith('(') && rcalt.match(e, 0) == e.Length - 1) n = e.Cut(1, -1);
            if (n == e) return e;
            e = n;
        }
    }

    static readonly Rx STEP = re.compile($@"^(v\d+) ([+-]) ({NUM})$");
    /// <summary>(variable, step) of a statement `v = v + C`</summary>
    // rcloop.py:50
    public static (string v, Int d)? step(string ln) {
        var m = rcalt.DEF.match(ln);
        if (m is null || m.g(1)[0] != 'v') return null;
        var x = STEP.match(plain(m.g(2)));
        if (x is null || x[1] != m[1]) return null;
        return (m.g(1), num(x.g(3)) * (x[2] == "+" ? 1 : -1));
    }

    static readonly Rx TCAST = re.compile(@"^\(([suf]\d|P)\)"), TLOAD = re.compile(@"^\*\((?:volatile )?([suf]\d)\*\)"), TNAME = re.compile($"^{V}$"), TPAR = re.compile(@"^\((.*)\)$");
    // rcloop.py:61
    public static string? @typeof(Src s, string e) {
        var m = TCAST.match(e) ?? TLOAD.match(e);
        if (m is not null) return m[1];
        if (TNAME.Is(e)) return e[0] == 'a' ? s.formals().Get(e) : s.type(e).Item1;
        m = TPAR.match(e);
        return m is not null ? @typeof(s, m.g(1)) : null;
    }

    /// <summary>sum of atoms with constant factors: {key: [factor, text]}, constant.  key = the atom without casts</summary>
    // rcloop.py:74
    public partial class Lin {
        public Dict<string, (Int n, string t)> at;
        public Int c;

        // rcloop.py:77
        public Lin(Dict<string, (Int, string)>? at = null, Int c = default) => (this.at, this.c) = (at ?? new(), c);
        // rcloop.py:80
        public Lin add(Lin o, Int k) {
            var r = at.Copy();
            foreach (var (x, (n, t)) in o.at.Items) r[x] = r.TryGet(x, out var y) ? (y.n + n * k, y.t) : (n * k, t);
            return new(new(r.Items.Where(p => p.v.n != 0)), c + o.c * k);
        }
        // rcloop.py:89
        public bool same(Lin o) {
            var d = add(o, -1);
            return d.at.Count == 0 && d.c == 0;
        }
        /// <summary>the atoms as an address sum, without the constant; None when there is none</summary>
        // rcloop.py:93
        public string? text() => at.Count == 0 ? null : " + ".Join(at.Values.Select(p => p.n == 1 ? p.t : $"{p.t} * {p.n}i64"));
    }

    public static readonly Rx SUM = re.compile($@"\s*(\(|\)|\+|-(?!\d)|\*(?!\()|{NUM}\b)");

    static readonly Rx OPERAND = re.compile(@"&?[A-Za-z_]\w*(?:\.\w+)*"), NUMB = re.compile(NUM + @"\b"), SIZED = re.compile(@"\([suf][1248]\)"), ISV = re.compile(@"^v\d+$"),
        SUMS = re.compile(@"^[()\w\s+*-]*$"), OPS = re.compile($@" [+*] |^(?:\(P\))?\(s8\)(?:\(u8\))?{V}$"), NAMED = re.compile(V), PLUS = re.compile(" ([+-]) ");
    /// <summary>linear form of an address or index text; deep: casts of a sum are looked through.  Variables with one definition are
    /// replaced by it when that is a sum itself (a variable that holds a loaded value stays: the loop may change the place)</summary>
    // rcloop.py:101
    public static Lin lin(Src s, string e, bool deep = false, long depth = 4) {
        long pos = 0;

        // a cast chain with its operand, a name, or a load
        string atom() {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();       // "*(" without its closing bracket leads back to the start
            long i = pos;
            while (CASTS.match(e, pos) is M c) pos = c.end();
            if (e.StartsAt("*(", pos)) {                      // *(T*) operand
                pos = rcalt.match(e, pos + 1) + 1;
                atom();
            }
            else if (e.StartsAt("(", pos)) pos = rcalt.match(e, pos) + 1;
            else {
                var m = OPERAND.match(e, pos);
                if (m is null) throw new ValueError(e.Cut(pos));
                pos = m.end();
                if (e.StartsAt("(", pos)) pos = rcalt.match(e, pos) + 1;
            }
            return e.Cut(i, pos);
        }

        Lin factor() {
            while (e.StartsAt(" ", pos)) pos++;
            long i = pos;
            while (CASTS.match(e, pos) is M c) pos = c.end();
            var m = NUMB.match(e, pos);
            if (m is not null) {
                pos = m.end();
                return new(c: num(m.g()));
            }
            string cast = e.Cut(i, pos);
            if (e.StartsAt("(", pos) && (deep || !SIZED.Has(cast.Replace("(s8)", "").Replace("(u8)", "")) && !narrow(s, e.Cut(pos, rcalt.match(e, pos) + 1)))) {
                long z = rcalt.match(e, pos);
                var x = lin(s, e.Cut(pos + 1, z), deep, depth);
                pos = z + 1;
                return x;
            }
            pos = i;
            string t = atom(), k = plain(t);
            if (ISV.Is(k) && depth != 0) {
                var D = s.body.Where(y => y.StartsWith(k + " = ")).Select(y => rcalt.DEF.match(y)).Where(d => d is not null).Select(d => d!.g(2)).ToLst();
                if (D.Count == 1 && !D[0].Contains("*(") && SUMS.Is(D[0]) && OPS.Has(D[0]) && (deep || s.type(k).Item1 is "P" or "s8" or "u8") &&
                    all(NAMED.findall(D[0]).Prepend(k), x => { var rx = sets(x); return count(s.body, y => rx.Has(y)) == (x[0] == 'v' ? 1 : 0); }))
                    return linear(s, D[0], deep, depth - 1) ?? new Lin(new([(k, ((Int)1, t))]));
            }
            return new(new([(k, ((Int)1, t))]));
        }

        Lin term() {
            var x = factor();
            while (e.StartsAt(" * ", pos)) {
                pos += 3;
                var y = factor();
                if (y.at.Count == 0) x = new(new(x.at.Items.Select(p => (p.k, (p.v.n * y.c, p.v.t)))), x.c * y.c);
                else if (x.at.Count == 0) x = new(new(y.at.Items.Select(p => (p.k, (p.v.n * x.c, p.v.t)))), x.c * y.c);
                else throw new ValueError("product");
            }
            return x;
        }

        var r = term();
        while (pos < e.Length) {
            var m = PLUS.match(e, pos);
            if (m is null) throw new ValueError(e.Cut(pos));
            pos = m.end();
            r = r.add(term(), m[1] == "+" ? 1 : -1);
        }
        return r;
    }

    static readonly Rx NARROWV = re.compile($@"^\(+(?:\([su]\d\))*({V})\b"), NARROWC = re.compile(@"^\(+(?:\([su][124]\)|\*\([suf][124]\*\))");
    /// <summary>is the bracket a sum of 4-byte values (its cast to 8 bytes extends the finished sum)</summary>
    // rcloop.py:182
    public static bool narrow(Src s, string e) {
        var m = NARROWV.match(e);
        return NARROWC.Is(e) || m is not null && @typeof(s, m.g(1)) is "s4" or "u4" or "s2" or "u2" or "s1" or "u1" && !e.StartsWith("((s8)") && !e.StartsWith("((u8)");
    }

    static readonly Rx OUTCAST = re.compile(@"^\((?:PC?|s8|u8)\)(?=\()");
    // rcloop.py:189
    public static Lin? linear(Src s, string e, bool deep = false, long depth = 4) {
        try {
            e = OUTCAST.sub("", e);
            while (e.StartsWith('(') && rcalt.match(e, 0) == e.Length - 1) e = e.Cut(1, -1);
            return lin(s, e, deep, depth);
        } catch (Exception x) when (isValue(x)) { return null; }
    }
    /// <summary>the text outside of all brackets</summary>
    // rcloop.py:199
    public static string outer(string e) {
        var @out = new System.Text.StringBuilder(); long d = 0;
        foreach (char c in e) {
            d += c == '(' ? 1 : 0;
            if (d == 0) @out.Append(c);
            d -= c == ')' ? 1 : 0;
        }
        return @out.ToString();
    }

    /// <summary>every read of the address variable v gets v + k instead</summary>
    // rcloop.py:210
    public static string shifted(string ln, string v, Int k) {
        if (k == 0) return ln;
        return re.sub($@"(\(s8\))?\b({v})\b(?: \+ (-?\d+)i64)?", m => {
            Int c = (on(m[3]) ? int128(m.g(3)) : 0) + k;
            string x = (m[1] ?? "") + m[2];
            return on(m[3]) && c != 0 ? $"{x} + {c}i64" : on(m[3]) ? $"({x} + 0i64)" : $"({x} + {c}i64)";
        }, ln);
    }

    static readonly Rx DOEND = re.compile(@"^\} while \((.*)\);$");
    /// <summary>what is known about a do loop of the text tree: node, its list and place, the enclosing guard</summary>
    // rcloop.py:222
    public partial class Loop {
        public bool ok;
        public Src s;
        public Lst<Nd> t;
        /// <summary>the list the loop stands in and its place there</summary>
        public Lst<Nd> L = null!;
        public long i;
        public Nd n = null!;
        /// <summary>(list, index) of the guard in front of the loop</summary>
        public (Lst<Nd> L, long i)? G;
        public Lst<string> all = null!, inside = null!;
        public string test = null!;
        /// <summary>variable -> (step, index in the body, init line)</summary>
        public Dict<string, (Int d, long j, string ini)> iv = null!;

        // rcloop.py:225
        public Loop(Src s, Lst<Nd> t, string key) {
            (this.s, this.t) = (s, t);
            var P = rcalt.walk(t).Where(w => !w.L[w.i].line && w.L[w.i].h == "do {" && w.L[w.i].z == key).ToLst();
            if (P.Count != 1) return;
            read(P[0].L, P[0].i);
        }
        /// <summary>variables of iv whose start stands further away than right in front of the loop or its guard</summary>
        public Set<string> far = [];
        /// <summary>the loop at one place of the tree; its index may start further away: FgTryHeadMerge 100b4540 (rc_passes 44.3) puts equal heads of two arms in front of their branch,
        /// and the constant start of an index stays where the source wrote it</summary>
        public Loop(Src s, Lst<Nd> t, Lst<Nd> L, long i) {
            (this.s, this.t) = (s, t);
            read(L, i);
            foreach (var (j, x) in enumerate(n.b!)) {
                if (!x.line || step(x.h) is not var (v, d) || iv.Has(v)) continue;
                var rx = rcloop.sets(v); var w = word(v);
                if (count(inside, y => rx.Has(y)) != 1 || any(rcalt.lines(n.b!.Cut(j + 1)), y => w.Has(y)) || start(v) is not string a) continue;
                iv[v] = (d, j, a); far.Add(v);
            }
        }
        /// <summary>the one definition of v that reaches the loop from outside: the last one in the lists around it, not across a loop, a label or an arm that sets v</summary>
        public string? start(string v) => start(v, L, i);
        /// <summary>the one definition of v that reaches a place of the tree</summary>
        public string? start(string v, Lst<Nd> l, long k) {
            var rx = rcloop.sets(v);
            while (true) {
                for (long z = k - 1; z >= 0; z--) {
                    var y = l[z];
                    if (y.line && rx.Has(y.h)) return rcalt.DEF.Is(y.h) ? y.h : null;
                    if (y.line && y.h.EndsWith(": ;") || !y.line && any(rcalt.lines(new([y])), u => rx.Has(u))) return null;
                }
                var up = rcalt.walk(t).Where(p => !p.L[p.i].line && (ReferenceEquals(p.L[p.i].b, l) || ReferenceEquals(p.L[p.i].e, l))).ToLst();
                if (up.Count != 1 || !rcalt.isif(up[0].L[up[0].i])) return null;
                (l, k) = (up[0].L, up[0].i);
            }
        }
        void read(Lst<Nd> L, long i) {
            (this.L, this.i) = (L, i);
            string key = L[i].z!;
            n = L[i];
            foreach (var (l, k, _) in rcalt.walk(t)) if (rcalt.isif(l[k]) && ReferenceEquals(l[k].b, L) && l[k].e is null) G = (l, k);
            all = rcalt.lines(t);
            test = DOEND.match(key)?.g(1) ?? "";
            inside = rcalt.lines(n.b!);
            iv = new();
            foreach (var (j, x) in enumerate(n.b!)) {
                if (!x.line || step(x.h) is not var (v, d)) continue;
                var rx = rcloop.sets(v);
                var sets = all.Where(y => rx.Has(y)).ToLst();
                var ini = sets.Where(y => y != x.h).ToLst();
                if (sets.Count != 2 || ini.Count != 1 || !rcalt.DEF.Is(ini[0])) continue;
                if (!L.Cut(null, i).Concat(G is var (gl, gi) ? gl.Cut(null, gi) : []).Any(y => y.line && y.h == ini[0])) continue;
                var w = word(v);
                if (!any(rcalt.lines(n.b!.Cut(j + 1)), y => w.Has(y))) iv[v] = (d, j, ini[0]);
            }
            ok = !any(inside, y => y == "continue;" || y.EndsWith(" continue;"));
        }
        // rcloop.py:256
        public string init(string v) => rcalt.DEF.match(iv[v].ini)!.g(2);
        /// <summary>is v read outside of the loop</summary>
        // rcloop.py:259
        public bool after(string v) {
            var rx = word(v);
            return count(all, y => rx.Has(y)) > count(inside, y => rx.Has(y)) + 1 + (rx.Has(n.z!) ? 1 : 0);
        }
    }

    /// <summary>a counted loop: i = variable or None, T = type, a = first value (text), rel, n = limit (text), gone = [variables]</summary>
    public sealed record Bounds(string? i, string T, string a, string rel, string n, Lst<string> gone);

    static readonly Rx NOUGHT = re.compile(@"\b0(?:u|i64|ui64)\b"), DOWN = re.compile($"^({V}) (!=|>) 0$"), DOWN0 = re.compile($"^({V}) >= 0$"), UPTO = re.compile(@"^(.*?) (<|!=) (.*)$"), WIDEN = re.compile(@"^\(s8\)(.*)$");
    // rcloop.py:265
    public static Bounds? bounds(Loop q) {
        var s = q.s;
        string test = NOUGHT.sub("0", plain(q.test));
        var m = DOWN.match(test);
        if (m is not null && q.iv.TryGet(m.g(1), out var iv) && iv.d == -1) {                 // a count that runs down to 0
            string c = m.g(1);
            var rx = word(c);
            if (q.after(c) || count(q.inside, y => rx.Has(y)) != 1) return null;
            var C = linear(s, q.init(c), true);
            if (C is null) return null;
            if (C.at.Count == 0) return new(null, "s4", "0", "<", str(C.c), [c]);
            if (q.G is not var (gl, gi) || guard(s, rcalt.cond(gl[gi])) is not var (a, rel, n, T)) return null;
            Lin? A = linear(s, a, true), N = linear(s, n, true);
            if (A is null || N is null || !N.add(A, -1).add(new Lin(c: rel == "<=" ? 1 : 0), 1).same(C)) return null;
            return new(null, T, a, rel, n, [c]);
        }
        m = DOWN0.match(test);
        if (m is not null && q.iv.TryGet(m.g(1), out iv) && iv.d == -1) {                     // an index that runs down to 0
            string v = m.g(1), a = q.init(v);
            var w = WIDEN.match(a);
            string? T = s.type(v).Item1;
            if (w is not null && @typeof(s, w.g(1)) == "s4" && T == "s8") return new(null, "s4", w.g(1), ">=", "0", []);
            return T is "s4" or "s8" ? new(v, T, a, ">=", "0", []) : null;
        }
        m = UPTO.match(q.test);
        if (m is not null) {                                  // an index that runs up to a limit
            string v = plain(m.g(1));
            if (q.iv.TryGet(v, out iv) && iv.d == 1 && s.type(v).Item1 is string T && WIDE.Has(T)) {
                var w = WIDEN.match(m.g(3));
                string a = q.init(v);
                if (w is not null && @typeof(s, w.g(1)) == "s4" && T == "s8" && linear(s, a, true) is { at.Count: 0 } A) return new(null, "s4", str(A.c), m.g(2), w.g(1), []);
                return new(v, T, a, m.g(2), m.g(3), []);
            }
        }
        return null;
    }

    const string zero = @"(?:\([su]\d\))*0(?:u|i64|ui64)?";
    static readonly Rx AGAINST0 = re.compile($"^(.*) (>|!=|>=) {zero}$"), LESS = re.compile(@"^(.*?) (<=?) (.*)$"), ISZERO = re.compile($"^{zero}$"), W8 = re.compile(@"^\(s8\)");
    /// <summary>the copied test: (first value, relation, limit, type of the index)</summary>
    // rcloop.py:306
    public static (string, string, string, string)? guard(Src s, string c) {
        var m = AGAINST0.match(c);
        string a, rel, n;
        if (m is not null) (a, rel, n) = ("0", m[2] == ">" ? "<" : m[2] == ">=" ? "<=" : "!=", m.g(1));
        else {
            m = LESS.match(c);
            if (m is null || m.g(1).CountOf("(") != m.g(1).CountOf(")")) return null;
            (a, rel, n) = (m.g(1), m.g(2), m.g(3));
            if (ISZERO.Is(a)) a = "0";
        }
        string? T = @typeof(s, n);
        if (!on(T)) T = @typeof(s, a);
        var w = WIDEN.match(n);                               // (s8)n of an int n: the index was widened
        if (w is not null && @typeof(s, w.g(1)) == "s4") {
            (n, T) = (w.g(1), "s4");
            a = W8.sub("", a);
        }
        if (T is null || !WIDE.Has(T)) return null;
        if (T[0] == 'u' && rel == "!=") rel = "<";
        return (a, rel, n, T);
    }

    static readonly Rx LEAVES = re.compile(@"\b(?:break|goto|return)\b"), GOLABEL = re.compile(@"^goto (L\d+);$");
    /// <summary>the do loop with the closing line k gets its index back; first = the addresses it starts from are computed in front of
    /// the loop, not in it</summary>
    // rcloop.py:331
    public static Alt counted(string k, bool first = false, string? ty = null) => s => {
        var t = rcalt.parse(s.body);
        var q = new Loop(s, t, k);
        if ((q.ok ? bounds(q) : null) is not { } b) return null;
        string? i = b.i; string T = b.T; long d0 = b.rel == ">=" ? -1 : 1; var extra = new Lst<string>();
        var A = linear(s, b.a);
        if (A is null) return null;
        if (i is null)                                        // an existing index, or a new one
            foreach (var (v, (d, _, _)) in q.iv.Items) {
                var x = linear(s, q.init(v));
                if (d == d0 && !b.gone.Contains(v) && s.type(v).Item1 == T && x is not null && x.same(A)) {
                    i = v;
                    break;
                }
            }
        if (i is null) {
            if (on(ty)) T = ty!;
            i = s.@new();
            extra.Add($"{T} {i};");
        }
        else if (q.after(i) && any(rcalt.lines(q.n.b!.Cut(q.iv[i].j + 1)), y => LEAVES.Has(y))) return null;
        var ctx = rcmem.of(s);
        Lst<string> sub = new(b.gone.Append(i).Where(v => q.iv.Has(v))), pre = [], defs = [];
        var body = q.n.b!.Copy();
        foreach (var (v, (d, _, _)) in q.iv.Items) {
            string? tv = s.type(v).Item1; var L = linear(s, q.init(v));
            if (sub.Contains(v) || tv is not ("P" or "s8" or "u8" or "s4" or "u4") || q.after(v) || L is null || mod(d, d0) != 0) continue;
            L = L.add(new Lin(new(A.at.Items.Select(p => (p.k, (p.v.n, "?")))), A.c), -d * d0);              // value at i = 0
            if (any(L.at.Values, p => p.t == "?")) continue;
            bool wide = tv is "P" or "s8" or "u8";
            string ix = wide ? WIDE[T].Replace("%s", i) : T is "s4" or "u4" ? i : "(s4)" + i;
            string x = d * d0 == 1 ? ix : $"{ix} * {d * d0}{(wide ? "i64" : "")}";
            string? e = L.text()?.Replace("(P)", "(s8)");                          // an address sum: no arithmetic on P
            if (e is not null) {
                if ((first || any(q.inside, y => rcmem.kills(y, e, rcmem.refs(e, ctx), ctx))) && L.at.Count + (e[0] == '*' ? 1 : 0) > 1) {
                    string w = "v" + str(int64(s.@new().Cut(1)) + extra.Count);
                    extra.Add($"s8 {w};");
                    pre.Add($"{w} = {e};");
                    e = w;
                }
                x = $"{e} + {x}";
            }
            Int c = L.c;
            if (!wide && c != 0) (x, c) = ($"{x} + {c}", 0);
            sub.Add(v);
            body = new(body.Select(y => y.line ? new Nd(shifted(y.h, v, c)) : deep(y, v, c)));
            defs.Add(tv == "P" ? $"{v} = (P)({x});" : $"{v} = {(tv == "u8" ? $"(u8)({x})" : x)};");
        }
        var gone = new Set<long>(sub.Where(v => q.iv.Has(v)).Select(v => q.iv[v].j));
        body = new(defs.Select(y => new Nd(y)).Concat(body.Where((_, j) => !gone.Has(j))));
        var inits = new Set<string>(sub.Where(v => q.iv.Has(v)).Select(v => q.iv[v].ini));
        body.Add(new Nd($"{i} = {i} {(d0 < 0 ? '-' : '+')} {ONE[T]};"));
        var node = new Nd($"while ({i} {b.rel} {b.n}) {{", body, null, "}");
        var start = new Nd($"{i} = {b.a};");
        var front = pre.Select(y => new Nd(y)).ToLst();

        Lst<Nd> rid(Lst<Nd> L) => new(L.Where(y => !(y.line && inits.Has(y.h))));
        if (q.G is not var (GL, _)) {
            Lst<Nd> ahead = rid(q.L.Cut(0, q.i)), behind = q.L.Cut(q.i + 1);        // the old start lines go before the new one comes: both may have the same text
            q.L.SetCut(null, null, [.. ahead, .. front, start, node, .. behind]);
        }
        else {
            Lst<Nd> rest = rid(q.L.Cut(null, q.i)), tail = q.L.Cut(q.i + 1);
            GL.SetCut(null, null, rid(GL));
            long gi = next(range(GL.Count).Where(n => !GL[n].line && ReferenceEquals(GL[n].b, q.L)));
            var moved = rest.Where(y => {
                if (!rcalt.isset(y)) return false;
                var m = rcalt.DEF.match(y.h)!; var rx = sets(m.g(1));
                return !any(q.inside, z => rcmem.kills(z, m.g(2), rcmem.refs(m.g(2), ctx), ctx)) && count(q.all, z => rx.Has(z)) == 1;
            }).ToLst();
            var j = tail.Count > 0 && tail[0].line ? GOLABEL.match(tail[0].h) : null;
            bool @out = gi + 1 < GL.Count && j is not null && GL[gi + 1].line && GL[gi + 1].h == j[1] + ": ;";      // both ways out of the loop lead there
            if (tail.Count > 0 && !@out || moved.Count != rest.Count) q.L.SetCut(null, null, [.. rest, .. front, start, node, .. tail]);
            else {
                body.InsertRange(0, moved);
                GL.SetCut(gi, gi + 1, [.. front, start, node, .. tail]);
            }
        }
        return rcalt.made(s, t, extra);
    };

    public static readonly Rx PSTEP = re.compile(@"^(a\d+) = \1 ([+-]) (\d+)(?:u|i64|ui64)?;$");

    /// <summary>addresses that are stepped next to a counter which stays in the loop, whose start value holds this counter and stands between
    /// the loop's test and the loop: LoptInsertIVUpdates puts the start value of `base + i * S` there, step by step (extension, factor,
    /// base), so the address was computed in the loop.  -> [(closing line, address, its start statement, the one for the loop's top)]</summary>
    // rcloop.py:418
    public static Lst<(string key, string p, string ini, string top)> stepped(Src s) {
        var t = rcalt.parse(s.body);
        var @out = new Lst<(string, string, string, string)>(); var seen = new Set<string>();
        foreach (var (L, k, _) in rcalt.walk(t)) {
            var n = L[k];
            if (n.line || n.h != "do {" || !seen.Add(n.z!)) continue;
            var q = new Loop(s, t, n.z!);
            if (!q.ok || q.G is null) continue;
            var up = new Set<string>();                       // counters that go up by one, once, at the top level
            foreach (var x in q.n.b!) {
                if (!x.line) continue;
                var z = step(x.h); var m = PSTEP.match(x.h);
                string? v = z is not null && z.Value.d == 1 ? z.Value.v : m is not null && m[2] == "+" && m[3] == "1" ? m[1] : null;
                if (v is null) continue;
                var rx = sets(v);
                if (count(q.inside, y => rx.Has(y)) == 1 && (v[0] == 'a' ? s.formals().Get(v) : s.type(v).Item1) is string T && WIDE.Has(T)) up.Add(v);
            }
            var front = new Set<string>(q.L.Cut(null, q.i).Where(y => y.line).Select(y => y.h));
            foreach (var (p, (d, _, ini)) in q.iv.Items) {
                if (!front.Has(ini) || q.after(p) || s.type(p).Item1 is not ("P" or "s8" or "u8")) continue;
                var x = linear(s, q.init(p), true);
                var f = new Dict<string, Int>();
                if (x is not null) foreach (var (a, (m, _)) in x.at.Items) f[plain(a)] = m;
                if (any(up, i => i != p && f.TryGet(i, out Int m) && m == d)) @out.Add((n.z!, p, ini, $"{p} = {q.init(p)};"));
            }
        }
        return @out;
    }

    /// <summary>all lines of a parsed block</summary>
    // rcloop.py:451
    public static IEnumerable<string> flatten(Lst<Nd> L) {
        foreach (var y in L) {
            yield return y.h;
            if (y.line) continue;
            foreach (string x in flatten(y.b!)) yield return x;
            if (y.e is not null) foreach (string x in flatten(y.e)) yield return x;
            yield return y.z ?? "";
        }
    }

    static readonly Rx STATE = re.compile(@"FUN_e0[0-9a-f]{2}\(");
    /// <summary>the text with these addresses computed at the top of their loop</summary>
    // rcloop.py:464
    public static Src indexed(Src s) {
        var t = rcalt.parse(s.body); var by = new Dict<string, Lst<(string key, string p, string ini, string top)>>();
        foreach (var x in stepped(s)) by.SetDefault(x.key, []).Add(x);
        foreach (var (key, D) in by.Items.ToList()) {
            var q = new Loop(s, t, key);
            if (flatten(q.n.b!).Any(y => STATE.Has(y))) {
                by.Del(key);                                  // a state change inside: no loop optimization (rclow.Lift.barred)
                continue;
            }
            var gone = new Set<long>(D.Select(x => q.iv[x.p].j)); var inits = new Set<string>(D.Select(x => x.ini));
            q.n.b!.SetCut(null, null, D.Select(x => new Nd(x.top)).Concat(q.n.b!.Where((_, j) => !gone.Has(j))).ToList());
            q.L.SetCut(null, null, q.L.Where(y => !(y.line && inits.Has(y.h))).ToList());
        }
        return by.Count > 0 ? rcalt.made(s, t) : s;
    }
    // rcloop.py:480
    public static Nd deep(Nd n, string v, Int c) {
        Lst<Nd> all(Lst<Nd> L) => new(L.Select(y => y.line ? new Nd(shifted(y.h, v, c)) : deep(y, v, c)));
        return new(shifted(n.h, v, c), all(n.b!), n.e is null ? null : all(n.e), shifted(n.z!, v, c));
    }
    /// <summary>closing lines of the do loops that can get an index back</summary>
    // rcloop.py:486
    public static Lst<string> places(Src s) {
        var t = rcalt.parse(s.body);
        var @out = new Lst<string>();
        foreach (var (L, i, _) in rcalt.walk(t)) {
            var n = L[i];
            if (!n.line && n.h == "do {" && !@out.Contains(n.z!)) {
                var q = new Loop(s, t, n.z!);
                if (q.ok && bounds(q) is not null) @out.Add(n.z!);
            }
        }
        return @out;
    }

    // ---- probes
    public const string HEAD = "typedef signed char s1; typedef short s2; typedef int s4; typedef __int64 s8;\n" +
        "typedef unsigned char u1; typedef unsigned short u2; typedef unsigned int u4; typedef unsigned __int64 u8;\n" +
        "typedef float f4; typedef double f8; struct P_; typedef P_* P; typedef char* PC;\n" +
        "extern \"C\" void g1(s8); extern \"C\" void g2(s8, s8); extern \"C\" s4 k1(s8);\n";
    public static readonly Lst<string> FLAGS = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
    public static readonly Dict<string, string> BODY = new([
        ("two", "*(s8*)(q) = x; *(s4*)(q + 8) = (s4)x;"),
        ("call", "g1(q);"),
        ("field", "g1(*(s8*)(q + 8));"),
        ("sum", "r += *(s4*)(q + 4);"),
        ("find", "if (*(s4*)(q + 4) == (s4)x) return (s4)i;"),
        ("index", "g2(q, (s8)i);"),
        ("copy", "*(s8*)(b + %(S)d * (s8)i + 8) = *(s8*)(x + %(S)d * (s8)i + 8);"),
        ("null", "if (q) { *(s8*)q = 0; *(s1*)(q + 9) = 0; }"),
    ]);

    /// <summary>{name: source of one function named rt_fn}</summary>
    // rcloop.py:519
    public static Dict<string, string> probes() {
        var @out = new Dict<string, string>();
        foreach (string T in new[] { "s4", "u4", "s8", "u8" })
            foreach (long S in new[] { 8L, 24 })
                foreach (var (nm, b) in BODY.Items)
                    @out[$"{T}_{S}_{nm}"] = $"extern \"C\" s4 rt_fn(s8 b, {T} n, s8 x)\n{{\n    s4 r = 0;\n    for ({T} i = 0; i < n; i++) {{\n" +
                        $"    s8 q = b + (s8)i * {S};\n    {b.Replace("%(S)d", str(S))}\n    }}\n    return r;\n}}\n";
        foreach (long S in new[] { 8L, 24 })
            foreach (string nm in new[] { "two", "call", "field", "sum" }) {
                string b = BODY[nm];
                @out[$"ptr_{S}_{nm}"] = "extern \"C\" s4 rt_fn(s8 b, s8 e, s8 x)\n{\n    s4 r = 0;\n" +
                    $"    for (char* q_ = (char*)b; q_ != (char*)e; q_ += {S}) {{\n    s8 q = (s8)q_;\n    {b}\n    }}\n    return r;\n}}\n";
                @out[$"down_{S}_{nm}"] = "extern \"C\" s4 rt_fn(s8 b, s4 n, s8 x)\n{\n    s4 r = 0;\n" +
                    $"    while (n--) {{\n    s8 q = b;\n    {b}\n    b += {S};\n    }}\n    return r;\n}}\n";
                @out[$"back_{S}_{nm}"] = "extern \"C\" s4 rt_fn(s8 b, s4 n, s8 x)\n{\n    s4 r = 0;\n" +
                    $"    for (s4 i = n - 1; i >= 0; i--) {{\n    s8 q = b + (s8)i * {S};\n    {b}\n    }}\n    return r;\n}}\n";
            }
        return @out;
    }

    static readonly Rx SCOPE = re.compile(@"^\{ (.*;)$"), VNUM = re.compile(@"\bv(\d+)\b"), TNUM = re.compile(@"\bt(\d+)\b");
    /// <summary>a printed optimizer list in the form of the reader's text: names v&lt;n>, all declarations at the top</summary>
    // rcloop.py:540
    public static string named(string t) {
        Lst<string> D = [], @out = []; var up = new Lst<bool>();
        foreach (string x in t.SplitBy("\n")) {
            string y = x.Strip();
            var m = SCOPE.match(y);
            if (m is not null || y == "{ ;") {
                D.Extend((m is not null ? m.g(1) : "").SplitBy(";").Where(d => on(d.Strip())).Select(d => "    " + d.Strip() + ";"));
                up.Add(true);
            }
            else if (y.EndsWith('{') && x != "{") {
                up.Add(false);
                @out.Add(x);
            }
            else if (y.StartsWith('}') && up.Count > 0 && x != "}") {
                if (!up[-1L]) @out.Add(x);
                if (!y.EndsWith('{')) up.Pop();
            }
            else @out.Add(x);
        }
        if (D.Count > 0) {
            long i = @out.Index("{") + 1;
            @out.SetCut(i, i, D);
        }
        t = "\n".Join(@out);
        long n = maxOr(VNUM.findall(t).Select(x => int64(x)), 0);
        return TNUM.sub(m => $"v{n + int64(m.g(1))}", t);
    }
    /// <summary>the text with every loop that allows it counted again</summary>
    // rcloop.py:568
    public static string undone(string t) {
        var s = new Src(named(t));
        foreach (string k in places(s)) s = counted(k)(s) ?? s;
        return s.text();
    }
    // rcloop.py:578
    public static rcprint.Code? code(string text) => rcprint.objcode(text, FLAGS, "rt_fn").Item1;

    /// <summary>(code of the source, [(form, text, code, rows)])</summary>
    // rcloop.py:584
    public static (rcprint.Code? A, Lst<(string form, string t, rcprint.Code? B, long? d)> R) one(string src) {
        var c = rcil0.capture(HEAD + src, FLAGS, point: "GlobalOptimize:leave");
        var F = c.funcs.Get("rt_fn");
        var A = code(HEAD + src);
        if (F is null || A is null) return (A, [("", (c.@out ?? "").Cut(-300), null, null)]);
        var @out = new Lst<(string form, string t, rcprint.Code? B, long? d)>();
        foreach (string form in new[] { "", "loops", "flat" }) {
            string t, f = form == "" ? "blocks" : form;
            try { t = new rcil2c.Printer(rcun.undo(F), form: form).text(); }
            catch (rcil2c.Unsupported e) {
                @out.Add((form, "Unsupported " + e.Message, null, null));
                continue;
            }
            if (any(@out, x => x.t == t)) continue;
            long? d = null;
            foreach (var (nm, x) in new[] { (f, t), (f + " undone", undone(t)) }) {
                if (nm.EndsWith("undone") && x == named(t)) continue;
                var B = code(x);
                d = null;
                if (B is not null)
                    d = rcprint.same_code(A, B) ? 0 : count(difflib.unified_diff(rcprint.dis(A), rcprint.dis(B), lineterm: "", n: 0), z => z[0] is '+' or '-' && z.Cut(null, 3) is not ("---" or "+++"));
                @out.Add((nm, x, B, d));
            }
            if (d == 0) break;
        }
        return (A, @out);
    }
    // rcloop.py:618
    public static (string form, string t, rcprint.Code? B, long? d) best(Lst<(string form, string t, rcprint.Code? B, long? d)> R) {
        var G = R.Where(x => x.d is not null).ToLst();
        return G.Count > 0 ? min(G, x => x.d!.Value) : R[0];
    }

    // rcloop.py:623
    public static void main(Lst<string> a) {
        var P = probes();
        if (a.Cut(null, 1) == ["run"]) {
            long n = 0, z = 0;
            foreach (var (nm, src) in P.Items) {
                if (a.Count > 1 && !any(a.Cut(1), x => nm.Contains(x))) continue;
                var (_, R) = one(src);
                var b = best(R);
                n++;
                z += b.d == 0 ? 1 : 0;
                print(F("%-14s %s", nm, b.d is not null ? "  ".Join(R.Select(x => $"{x.form}: {(x.d == 0 ? "same" : str(x.d))}")) : b.t.Cut(null, 120)));
            }
            print("same", z, "of", n);
        }
        else if (a.Cut(null, 1) == ["show"]) {
            var (A, R) = one(P[a[1]]);
            print(P[a[1]]);
            print("\n".Join(rcprint.dis(A!)));
            foreach (var (form, t, B, d) in R) {
                print("==", form == "" ? "blocks" : form, d);
                print(t.Contains("rt_fn(") ? t.Cut(t.Index("rt_fn(") - 14) : t);
                if (B is not null && d != 0) print("\n".Join(rcprint.dis(B)));
            }
        }
        else print(DOC);
    }
}
