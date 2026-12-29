/// <summary>rcagg: aggregates in a printed text: objects returned by value, struct copies cut into fields and fields put into structs,
/// objects built on the frame and copied whole, 16-byte copies written with load / store intrinsics.
///
/// returned   the function returns a class through a hidden pointer.  The pointer is no pointer for the compiler's points-to
///            sets: a store through it hits nothing that is read through a parameter or another pointer (probe a7.cpp), so
///            loads cross the stores, and `mov rax, &lt;pointer>` stands early.  Written as pointer parameter that comes back
///            (`return (s8)a0;`) every store ends the values read through the other parameters.</summary>
public static partial class rcagg {
    public static readonly Dict<string, long> SIZE = new([("s1", 1), ("u1", 1), ("s2", 2), ("u2", 2), ("s4", 4), ("u4", 4), ("f4", 4), ("s8", 8), ("u8", 8), ("f8", 8), ("P", 8), ("__m128", 16), ("__m128i", 16), ("__m128d", 16)]);
    public static readonly Rx SIG = re.compile(@"^(extern ""C"" )(?:__declspec\(\w+\) )?s8 rt_fn\((.*)\)$");
    public static readonly Rx CS = re.compile(@"\*\((C(\d+)_(\d+))\*\)");

    /// <summary>number of the parameter every return hands back, None = none</summary>
    // rcagg.py:19
    public static long? back(rcread.Src s) {
        if (!on(s.head)) return null;
        var m = SIG.match(s.head[-1]);
        var R = set(s.body.Where(ln => re.search(@"\breturn\b", ln) is not null));
        var q = list(R.Select(ln => re.search(@"\breturn \(s8\)(a[01]);$", ln)));
        if (m is null || !on(R) || any(q, x => x is null) || set(q.Select(x => x!.g(1))).Count != 1) return null;
        string v = q[0]!.g(1);
        var P = list(m.g(2).SplitBy(",").Select(p => p.Strip()));
        long k = int64(v.Cut(1));
        if (k >= P.Count || re.match(F(@"^(?:P|s8) a%d$", k), P[k]) is null || any(s.body, ln => re.match(F(@"^(?:auto )?%s = ", v), ln) is not null)) return null;
        if (k == 1 && re.match(@"^\w+ a0$", P[0]) is null || re.search(F(@"\n\*\(\w+\*\)(?:\(s8\)%s|\(\(s8\)%s \+ \d+i64\)) = ", v, v), "\n" + "\n".Join(s.body)) is null) return null;
        if (k == 1 && any(s.body, ln => re.search(@"(?<![\w.])a0 = ", ln) is not null)) return null;
        return k;
    }

    /// <summary>bytes of the object the pointer v leads to, as far as the text writes or reads it through v itself</summary>
    // rcagg.py:40
    public static long extent(rcread.Src s, string v) {
        long n = 1;
        foreach (string ln in s.body)
            foreach (var m in re.finditer(F(@"\*\((?:volatile )?(\w+)\*\)(?:\(s8\)%s\b|\(\(s8\)%s \+ (\d+)i64\))", v, v), ln)) {
                var q = CS.match(F("*(%s*)", m.g(1)));
                long w = q is not null ? int64(q.g(2)) * int64(q.g(3)) : SIZE.Get(m.g(1), 8);
                n = max(n, int64(on(m[2]) ? m[2]! : "0") + w);
            }
        return n;
    }

    /// <summary>the function returns the object its parameter a0 (a1: a member function) leads to</summary>
    // rcagg.py:51
    public static Alt returned(bool pod = false) {
        rcread.Src? f(rcread.Src s) {
            if (back(s) is not long k) return null;
            string v = F("a%d", k);
            long n = extent(s, v);
            if (pod && n <= 8) return null;
            var (o, x) = (s.copy(), s.@new());
            string r = "U_" + x;
            var ACC = re.compile(F(@"(?<![\w.)])\*\((\w+)\*\)(?:\(s8\)%s\b|\(\(s8\)%s \+ (\d+)i64\))", v, v));
            var F_ = sorted(set(s.body.SelectMany(ln => ACC.finditer(ln)).Select(m => (int64(on(m[2]) ? m[2]! : "0"), m.g(1)))));
            long w = any(F_, t => t.Item2.StartsWith("__m128")) ? 16 : n % 8 == 0 ? 8 : n % 4 == 0 ? 4 : 1;
            Lst<string> M; bool own;
            if (all(F_, t => SIZE.Has(t.Item2)) && all(zip(F_, F_.Cut(1)), t => t.a.Item1 + SIZE[t.a.Item2] <= t.b.Item1) && all(F_, t => t.Item1 % SIZE[t.Item2] == 0)) {
                (M, long at, own) = ([], 0, true);
                foreach (var (a, t) in F_) {
                    if (at < a) M.Add(F("char p%d[%d];", at, a - at));
                    M.Add(F("%s o%d;", t, a));
                    at = a + SIZE[t];
                }
                if (at < (n + w - 1) / w * w) M.Add(F("char p%d[%d];", at, (n + w - 1) / w * w - at));
            } else {
                own = false;
                M = [F("%s m[%d];", w switch { 16 => "__m128", 8 => "__int64", 4 => "int", _ => "char" }, max(1, (n + w - 1) / w))];
            }
            string d = F("struct %s { %s%s };", r, " ".Join(M), pod ? "" : F(" %s() {}", r));
            var P = list(SIG.match(s.head[-1])!.g(2).SplitBy(",").Select(p => p.Strip()));
            var L = list(s.body.Select(ln => re.sub(F(@"\breturn \(s8\)%s;$", v), F("return %s;", x), ln)));
            if (own) L = list(L.Select(ln => ACC.sub(m => F("%s.o%s", x, on(m[2]) ? m[2] : "0"), ln)));
            L = list(L.Select(ln => re.sub(F(@"\(s8\)%s\b", v), "(s8)&" + x, ln)));
            L = list(L.Select(ln => re.sub(F(@"(?<![\w.])%s\b", v), "(P)(s8)&" + x, ln)));
            if (k == 1) {
                L = list(L.Select(ln => re.sub(@"\(s8\)a0\b", "(s8)this", ln)));
                string c = P[0].Words()[0];
                L = list(L.Select(ln => re.sub(@"(?<![\w.])a0\b", c == "P" ? "(P)this" : F("(%s)(s8)this", c), ln)));
                string q = ", ".Join(P.Cut(2));
                o.head = s.head.Cut(null, -1) + [d, F("struct Q_ { %s rt_fn(%s); };", r, q), F("%s Q_::rt_fn(%s)", r, q)];
            } else
                o.head = s.head.Cut(null, -1) + [d, F(@"extern ""C"" %s rt_fn(%s)", r, ", ".Join(P.Cut(1)))];
            o.decl.Add(F("%s %s;", r, x));
            o.body = L;
            return o;
        }
        return f;
    }

    public static readonly Rx FIELD = re.compile(@"^(v\d+)\.o(\d+) = ");

    /// <summary>neighbouring stores into the returned object in the order of its members: the scheduler took them apart</summary>
    // rcagg.py:103
    public static rcread.Src lined(rcread.Src s) {
        var m = next(s.body.Where(ln => ln.StartsWith("return v")).Select(ln => re.match(@"^return (v\d+);$", ln)), null);
        if (m is null || re.search(F(@"^U_%s |^\S*U_%s Q_::|\"" U_%s rt_fn", m.g(1), m.g(1), m.g(1)), s.head[-1].Replace(@"extern ""C""", "\"")) is null) return s;
        var (v, B, ctx) = (m.g(1), list(s.body), rcmem.of(s));

        long? at(string ln) {
            var q = FIELD.match(ln);
            return q is not null && q.g(1) == v ? int64(q.g(2)) : null;
        }
        bool again = true;
        while (again) {
            again = false;
            foreach (long i in range(B.Count - 1)) {
                var (a, b) = (at(B[i]), at(B[i + 1]));
                if (a is not null && b is not null && b < a && !rcmem.clash(B[i], B[i + 1], ctx)) {
                    (B[i], B[i + 1]) = (B[i + 1], B[i]);
                    again = true;
                }
            }
        }
        if (B == s.body) return s;
        var o = s.copy();
        o.body = B;
        return o;
    }

    // ---- copies
    public static readonly Rx CLINE = re.compile(@"^\*\((C(\d+)_(\d+))\*\)(.+) = \*\(\1\*\)(.+);$");
    public static readonly Rx PLAIN = re.compile(@"^\*\((\w+)\*\)(\(s8\)&?\w+|\(\(s8\)&?\w+ \+ -?\d+i64\)) = \*\((\w+)\*\)(\(s8\)&?\w+|\(\(s8\)&?\w+ \+ -?\d+i64\));$");
    public static readonly Rx STORE = re.compile(@"^\*\((\w+)\*\)(\(s8\)&?\w+|\(\(s8\)&?\w+ \+ -?\d+i64\)) = (.+);$");
    public static readonly Rx VCOPY = re.compile(@"^\*\(__m128\*\)(\(s8\)&?\w+|\(\(s8\)&?\w+ \+ -?\d+i64\)|\(.+\)) = \*\(__m128\*\)(\(s8\)&?\w+|\(\(s8\)&?\w+ \+ -?\d+i64\)|\(.+\));$");

    public static readonly Rx VSTORE = re.compile(@"^\*\((__m128)\*\)(.+?) = (_mm_.+);$");

    /// <summary>(name with cast, offset) of a plain address text</summary>
    // rcagg.py:138
    public static (string, long)? @base(string x) {
        var m = re.match(@"^\(\((s8)\)(&?\w+) \+ (-?\d+)i64\)$", x);
        if (m is not null) return ("(s8)" + m.g(2), int64(m.g(3)));
        return re.match(@"^\(s8\)&?\w+$", x) is not null ? (x, 0) : null;
    }

    /// <summary>the address text x moved by k bytes</summary>
    // rcagg.py:146
    public static string plus(string x, long k) {
        if (@base(x) is not var (b, o)) return k != 0 ? F("(%s + %di64)", x, k) : x;
        k += o;
        return k != 0 ? F("(%s + %di64)", b, k) : b;
    }

    /// <summary>a struct copy becomes copies of its members: LoMBAssign 10045f80 cuts the copy into the same moves, but behind the
    /// optimizer; members copied one by one are values it knows (read again behind the copy they need no load).  An address
    /// that is more than a variable and an offset gets a pointer first (`p = &amp;a[n]; .. = p->x; .. = p->y`)</summary>
    // rcagg.py:155
    public static Alt cut(string ln, bool f4 = false) {
        rcread.Src? f(rcread.Src s) {
            var m = CLINE.match(ln);
            if (m is null || !s.body.Contains(ln) || !rcwhole.whole(m.g(4)) || !rcwhole.whole(m.g(5))) return null;
            var (w, n) = (int64(m.g(2)), int64(m.g(2)) * int64(m.g(3)));
            Lst<(long, string)> T = []; long at = 0;
            while (at < n) {
                long z = w > 1 ? w : next(new long[] { 8, 4, 2, 1 }.Where(z => z <= n - at));
                T.Add((at, z switch { 16 => "__m128", 8 => "s8", 4 => f4 ? "f4" : "s4", 2 => "s2", 1 => "s1", _ => throw new KeyError(str(z)) }));
                at += z;
            }
            if (f4 && w != 4) return null;
            var o = s.copy();
            long k = o.body.Index(ln);
            Lst<string> N = [], X = [];
            foreach (string x_ in new[] { m.g(4), m.g(5) }) {
                string x = x_;
                if (@base(x) is null) {
                    if (rcmem.CALL.Has(x)) return null;
                    string v = o.@new();
                    o.decl.Add(F("P %s;", v));
                    N.Add(F("%s = (P)%s;", v, x));
                    x = "(s8)" + v;
                }
                X.Add(x);
            }
            o.body.SetCut(k, k + 1, N + list(T.Select(t => F("*(%s*)%s = *(%s*)%s;", t.Item2, plus(X[0], t.Item1), t.Item2, plus(X[1], t.Item1)))));
            return o;
        }
        return f;
    }

    /// <summary>[[body lines]] of neighbouring statements that match rx, continue one another in memory and share key</summary>
    // rcagg.py:188
    public static Lst<Lst<long>> runs_<K>(rcread.Src s, Rx rx, Func<M, bool> ok, Func<M, K> key) {
        Lst<Lst<(string, long, long, K, long)>> @out = []; Lst<(string, long, long, K, long)>? cur = null;
        foreach (var (i, ln) in enumerate(s.body)) {
            var m = rx.match(ln);
            var q = m is not null && ok(m) ? @base(m.g(2)) : null;
            if (q is null || !SIZE.Has(m!.g(1))) {
                cur = null;
                continue;
            }
            var x = (q.Value.Item1, q.Value.Item2, SIZE[m.g(1)], key(m), i);
            if (on(cur) && cur[-1].Item1 == x.Item1 && cur[-1].Item2 + cur[-1].Item3 == x.Item2 && EqualityComparer<K>.Default.Equals(cur[-1].Item4, x.Item4))
                cur.Add(x);
            else {
                cur = [x];
                @out.Add(cur);
            }
        }
        return list(@out.Where(r => r.Count > 1).Select(r => list(r.Select(x => x.Item5))));
    }

    // rcagg.py:206
    public static (string, long)? shift(M m) {
        var (a, c) = (@base(m.g(2)), @base(m.g(4)));
        return c is not null ? (c.Value.Item1, c.Value.Item2 - a!.Value.Item2) : null;
    }

    /// <summary>4-byte members copied from place to place are floats: the same bytes (an f4 that only goes from memory to memory moves
    /// through an integer register), another list</summary>
    // rcagg.py:211
    public static Alt floats(Lst<string> lines) {
        rcread.Src? f(rcread.Src s) {
            if (any(lines, x => !s.body.Contains(x))) return null;
            var o = s.copy();
            o.body = list(s.body.Select(x => lines.Contains(x) ? re.sub(@"\*\([su]4\*\)", "*(f4*)", x) : x));
            return o;
        }
        return f;
    }

    /// <summary>16-byte copies written _mm_store_ps(_mm_load_ps()): each intrinsic leaves a place-holder tuple behind, so a register is
    /// free for 4 tuples instead of 2 between two copies and NColDeterminePhysregAvail 10069570 (3 for vectors) hands xmm0 out
    /// again; plain copies alternate between two registers</summary>
    // rcagg.py:223
    public static Alt intrinsics(Lst<string> lines, bool load = true, bool store = true) {
        rcread.Src? f(rcread.Src s) {
            if (any(lines, x => !s.body.Contains(x))) return null;
            var o = s.copy();

            string g(string x) {
                var m = re.match(@"^\*\(__m128\*\)(.+?) = (.+);$", x);
                if (store && m is not null && rcwhole.whole(m.g(1))) x = F("_mm_store_ps((float*)%s, %s);", m.g(1), m.g(2));
                return load ? loads(x) : x;
            }
            o.body = list(s.body.Select(x => lines.Contains(x) ? g(x) : x));
            return o.body != s.body ? o : null;
        }
        return f;
    }

    /// <summary>the whole text with 16-byte accesses by intrinsics: how = store, load, both, copy; "" = what the registers say of the copies</summary>
    // rcagg.py:242
    public static string vectors(string t, string? how, Lst<rcfn.Ins> ins) {
        if (!t.Contains("*(__m128*)")) return t;
        var s = new rcread.Src(t);
        var V = list(once(s.body).Where(x => x.Contains("*(__m128*)") && x.EndsWith(";") && !x.StartsWith("return")));
        var C = list(V.Where(x => VCOPY.Is(x)));
        rcread.Src? r;
        if (how is "" or null) r = on(C) && reused(ins) ? intrinsics(C)(s) : null;
        else if (how == "copy") r = on(C) ? intrinsics(C)(s) : null;
        else r = on(V) ? intrinsics(V, load: how is "load" or "both", store: how is "store" or "both")(s) : null;
        return r is null ? t : r.text();
    }

    /// <summary>do neighbouring 16-byte copies go through one register, again and again?  Plain ones take xmm0 and xmm1 in turn</summary>
    // rcagg.py:259
    public static bool reused(Lst<rcfn.Ins> ins) {
        Lst<(long, string?)> P = [];
        foreach (long k in range(ins.Count - 1)) {
            var (x, y) = (ins[k], ins[k + 1]);
            if (x.mn == "movaps" && y.mn == "movaps" && x.ops[0].k == "r" && x.ops[1].k == "m" && y.ops[0].k == "m" && y.ops[1].k == "r" &&
                x.ops[0].reg == y.ops[1].reg && x.ops[1].@base != "rsp" && y.ops[0].@base != "rsp")
                P.Add((k, x.ops[0].reg));
        }
        var N = list(zip(P, P.Cut(1)).Where(t => t.b.Item1 - t.a.Item1 <= 3));
        return on(N) && all(N, t => t.a.Item2 == t.b.Item2);
    }

    /// <summary>*(__m128*)p read by a statement -> _mm_load_ps((float const*)p)</summary>
    // rcagg.py:271
    public static string loads(string x) {
        string @out = ""; long i = 0;
        foreach (var m in re.finditer(@"\*\(__m128\*\)", x)) {
            if (m.start() < i || m.start() == 0) continue;
            long j = m.end();
            var c = rcwhole.CASTS.match(x.Cut(j))!;
            j += c.end();
            if (x.Cut(j, j + 1) == "(") j = rcmem.close(x, j) + 1;
            else j += re.match(@"&?\w*(?:\.\w+)*", x.Cut(j))!.end();
            @out += x.Cut(i, m.start()) + F("_mm_load_ps((float const*)%s)", x.Cut(m.end(), j));
            i = j;
        }
        return @out + x.Cut(i);
    }

    /// <summary>the only run of n neighbouring 8-byte zero stores of the text becomes a local object, set member by member and copied (option bz, proof in Lift.ranked).  With two such runs the text stays</summary>
    public static string zeros(string t, long n) {
        var s = new rcread.Src(t); var G = new Dict<string, List<(long off, string x)>>();
        foreach (string x in s.body) if (STORE.match(x) is M m && m.g(1) == "s8" && m.g(3) == "0i64" && @base(m.g(2)) is { } q) G.SetDefault(q.Item1, () => []).Add((q.Item2, x));
        var R = G.Values.Where(q => q.Count == n && Enumerable.Range(1, q.Count - 1).All(i => q.OrderBy(z => z.off).ElementAt(i).off == q.Min(z => z.off) + 8 * i)).ToList();
        return R.Count == 1 && built(list(R[0].Select(z => z.x)))(s) is { } o ? o.text() : t;
    }

    /// <summary>stores of values that continue one another become one local object, set member by member and copied whole behind the
    /// last one (a temporary T(a, b), a result kept in an object first).  Other statements may stand between them.  early: the
    /// members are set further up, 1 = in front of the call before, 2 = as far up as their values allow</summary>
    // rcagg.py:289
    public static Alt built(Lst<string> at, long early = 0) {
        rcread.Src? f(rcread.Src s) {
            if (any(at, x => s.body.CountOf(x) != 1)) return null;
            var I = list(at.Select(x => s.body.Index(x)));
            var M = list(at.Select(x => STORE.match(x)));
            if (I != sorted(I)) return null;
            var Q = sorted(range(at.Count), k => @base(M[k]!.g(2))!.Value.Item2);
            var (w0, n) = (max(M.Select(m => SIZE[m!.g(1)])), sum(M.Select(m => SIZE[m!.g(1)])));
            if (n % w0 != 0 && w0 < 8) return null;
            var (o, v) = (s.copy(), s.@new()); Dict<long, (long, string, string)> F_ = new(); long k = 0;
            foreach (long q in Q) {
                string t = M[q]!.g(1);
                if (k % SIZE[t] != 0) return null;
                F_[q] = (k, F("%s o%d;", t, k), F("%s.o%d = %s;", v, k, M[q]!.g(3)));
                k += SIZE[t];
            }
            string y = F("*(U_%s*)%s = %s;", v, M[Q[0]]!.g(2), v);
            if (early != 0) {
                var head = list(s.body.Cut(null, I[0]));
                long? J = up(head, list(M.Select(m => m!.g(3))), early);
                if (J is null || I[-1] - I[0] != I.Count - 1) return null;
                o.body = head.Cut(null, J) + list(range(at.Count).Select(q => F_[q].Item3)) + head.Cut(J) + [y] + s.body.Cut(I[-1] + 1);
            } else {
                o.body = [];
                foreach (var (z, ln) in enumerate(s.body))
                    if (I.Contains(z)) {
                        o.body.Add(F_[I.Index(z)].Item3);
                        if (z == I[-1]) o.body.Add(y);
                    } else o.body.Add(ln);
            }
            o.decl.Add(F("U_%s %s;", v, v));
            string d = F("struct U_%s { %s };", v, " ".Join(Q.Select(q => F_[q].Item2)));
            long p = maxOr(enumerate(o.head).Where(t => t.x.StartsWith("typedef")).Select(t => t.i), -1) + 1;
            o.head = o.head.Cut(null, p) + [d] + o.head.Cut(p);
            return o;
        }
        return f;
    }

    /// <summary>place in head in front of which the values E can be taken: over statements and whole blocks that do not set them</summary>
    // rcagg.py:335
    public static long? up(Lst<string> head, Lst<string> E, long how) {
        long j = head.Count; long? best = null;
        while (j != 0) {
            var (x, k) = (head[j - 1], j - 1);
            if (x.StartsWith("}")) {
                long n = 0;
                while (k >= 0) {                              // the whole block, with its else
                    n += head[k].CountOf("}") - head[k].CountOf("{");
                    if (n <= 0 && !head[k].StartsWith("}")) break;
                    k -= 1;
                }
                if (k < 0) break;
            } else if (!rcwhole.simple(x)) break;
            var H = head.Cut(k, j);
            if (any(H, ln => any(E, e => hides(ln, e))) || any(H, ln => re.match(@"^L\d+:|^goto |^return", ln) is not null)) break;
            bool called = any(H, ln => rcmem.CALL.Has(ln));
            j = k;
            if (called) {
                best = j;
                if (how == 1) break;
            }
        }
        return best;
    }

    /// <summary>[stores that continue one another at one address, in one stretch without a call, a label or a branch between]</summary>
    // rcagg.py:362
    public static Lst<Lst<(long, (string, long), long, string)>> gathered(rcread.Src s) {
        Lst<Lst<(long, (string, long), long, string)>> @out = []; Lst<(long, (string, long), long, string)> cur = [];

        void flush() {
            Dict<string, Lst<(long, (string, long), long, string)>> G = new(() => []);
            foreach (var x in cur) G[x.Item2.Item1].Add(x);
            foreach (var L in G.Values) {
                L.Sort(x => x.Item2.Item2);
                var r = L.Cut(null, 1);
                foreach (var x in L.Cut(1))
                    if (x.Item2.Item2 == r[-1].Item2.Item2 + r[-1].Item3) r.Add(x);
                    else {
                        @out.Add(r);
                        r = [x];
                    }
                @out.Add(r);
            }
            cur.DelCut();
        }
        foreach (var (i, ln) in enumerate(s.body)) {
            var m = STORE.match(ln);
            var q = m is not null && SIZE.Has(m.g(1)) ? @base(m.g(2)) : null;
            if (q is not null) cur.Add((i, q.Value, SIZE[m!.g(1)], ln));
            else if (!rcwhole.simple(ln) || rcmem.CALL.Has(ln)) flush();
        }
        flush();
        return list(@out.Where(r => r.Count > 1));
    }

    /// <summary>does the statement set a variable of e, or could it change a place e reads (a call, a store)</summary>
    // rcagg.py:392
    public static bool hides(string ln, string e) {
        var m = rcwhole.ASSIGN.match(ln);
        if (m is not null && re.match(@"^v\d+$", m.g(1)) is not null && re.search(F(@"\b%s\b", m.g(1)), e) is not null) return true;
        return (e.Contains("*(") || e.Replace("&DAT_", "").Contains("DAT_")) && (rcmem.CALL.Has(ln) || re.match(@"^\*\(|^DAT_|^v\d+\.", ln) is not null);
    }

    /// <summary>the values of neighbouring stores are computed into variables first and stored behind each other; obj: into the
    /// members of small local objects (a vector class with one __m128), which the single use does not take back</summary>
    // rcagg.py:400
    public static Alt values(Lst<string> at, bool obj = false) {
        rcread.Src? f(rcread.Src s) {
            if (any(at, x => !s.body.Contains(x))) return null;
            var I = list(at.Select(x => s.body.Index(x)));
            if (I != list(range(I[0], I[0] + I.Count))) return null;
            var o = s.copy(); Lst<string> D = [], S = [];
            foreach (string x in at) {
                var m = (STORE.match(x) ?? VSTORE.match(x))!;
                string e = m.g(3);
                if (re.match(@"^(?:\(\w+\))*(?:v\d+|a\d+|-?[\d.]+\w*)$", e) is not null) {
                    S.Add(x);
                    continue;
                }
                string v = o.@new();
                o.body = o.body + [F("auto %s = 0;", v)];      // (takes the name)
                string t = m.g(1);
                if (obj) {
                    o.decl.Add(F("struct { %s o; } %s;", t, v));
                    D.Add(F("%s.o = %s;", v, e));
                    S.Add(F("*(%s*)%s = %s.o;", t, m.g(2), v));
                    continue;
                }
                D.Add(F("auto %s = %s;", v, t is "f4" or "f8" or "__m128" ? e : F("(%s)(%s)", t, e)));
                S.Add(F("*(%s*)%s = %s;", t, m.g(2), v));
            }
            o.body = s.body.Cut(null, I[0]) + D + S + s.body.Cut(I[0] + I.Count);
            return on(D) ? o : null;
        }
        return f;
    }

    /// <summary>is the local v, set in this stretch, read for the last time in the statement ln</summary>
    // rcagg.py:431
    public static bool dies(rcread.Src s, string ln, string v) {
        var (B, i) = (s.body, s.body.Index(ln));
        var rx = re.compile(F(@"(?<![\w.&])%s\b", v));
        var D = list(enumerate(B).Where(t => re.match(F(@"^%s = ", v), t.x) is not null).Select(t => t.i));
        if (!on(D) || max(D) > i || any(B, x => x.Contains("&" + v)) || any(B.Cut(i + 1), x => rx.Has(x))) return false;
        return !any(B.Cut(max(D), i), x => re.match(@"^(?:do|while|for)\b|^L\d+:|^\} while", x) is not null);
    }

    /// <summary>the value goes into the variable it was computed from and is stored from there (`v.transform(m, v); *p = v;`): the
    /// variable has two definitions, so the only use does not take the value back (GoptOptimizeBlock folds single ones)</summary>
    // rcagg.py:441
    public static Alt inplace(string ln, string v) {
        rcread.Src? f(rcread.Src s) {
            if (s.body.CountOf(ln) != 1 || !dies(s, ln, v)) return null;
            var m = (VSTORE.match(ln) ?? STORE.match(ln))!;
            var o = s.copy();
            long k = o.body.Index(ln);
            o.body.SetCut(k, k + 1, [F("%s = %s;", v, m.g(3)), F("*(%s*)%s = %s;", m.g(1), m.g(2), v)]);
            return o;
        }
        return f;
    }

    /// <summary>the stored value is computed before another one that is stored behind it (`a = f(x); b = g(y); *p = a; *q = b;`): a
    /// value whose only use stands behind another definition stays a variable.  q: the statement it goes in front of, None =
    /// as far up as its operands allow; own: the value goes back into this variable, one of its operands
    /// (`v.transform(m, v)`); thru: it is set through the variable's address, what an inlined member function or a reference
    /// parameter does: such a variable is no candidate of GoptSingleUseCopyProp 1010c770, its only use leaves it alone</summary>
    // rcagg.py:455
    public static Alt sooner(string ln, string? q = null, string? own = null, bool thru = true) {
        rcread.Src? f(rcread.Src s) {
            if (s.body.CountOf(ln) != 1 || on(own) && !dies(s, ln, own!)) return null;
            var m = (VSTORE.match(ln) ?? STORE.match(ln))!;
            long i = s.body.Index(ln), j = i;
            var (e, ctx) = (m.g(3), rcmem.of(s));
            while (j != 0 && rcwhole.simple(s.body[j - 1]) && !rcmem.clash(s.body[j - 1], F("v0_ = %s;", e), ctx) && !hides(s.body[j - 1], e)) {
                j -= 1;
                if (s.body[j] == q) break;
            }
            if (j == i || q is not null && s.body[j] != q) return null;
            if (on(own) && any(s.body.Cut(j, i), x => re.search(F(@"(?<![\w.&])%s\b", own), x) is not null)) return null;
            var o = s.copy();
            string v = on(own) ? own! : o.@new();
            if (!on(own)) o.decl.Add(F("%s %s;", m.g(1), v));
            o.body = s.body.Cut(null, j) + [F("%s = %s;", thru ? F("(&%s)[0]", v) : v, e)] + s.body.Cut(j, i) + [F("*(%s*)%s = %s;", m.g(1), m.g(2), v)] + s.body.Cut(i + 1);
            return o;
        }
        return f;
    }

    /// <summary>the local v is set through its address (an out parameter or `this` of an inlined function): it keeps its value,
    /// GoptSingleUseCopyProp 1010c770 does not move it to its only use</summary>
    // rcagg.py:484
    public static Alt through(string v) {
        rcread.Src? f(rcread.Src s) {
            var (T, rx) = (s.type(v), re.compile(F(@"^(auto )?%s = (.+);$", v)));
            var at = list(enumerate(s.body).Where(t => rx.Is(t.x)).Select(t => t.i));
            if (!on(at) || T.Item2) return null;
            var o = s.copy();
            foreach (long k in at) {
                var m = rx.match(s.body[k])!;
                if (on(m[1])) {
                    if (at.Count > 1) return null;
                    string? t = m.g(2).StartsWith("_mm_", "*(__m128*)") && re.match(@"^_mm_cvts\w\d*_|^_mm_extract|^_mm_movemask", m.g(2)) is null ? "__m128" :
                        re.match(@"^\*?\((\w+)\*?\)", m.g(2))?[1];
                    if (t is null || !SIZE.Has(t)) return null;
                    o.decl.Add(F("%s %s;", t, v));
                }
                o.body[k] = F("(&%s)[0] = %s;", v, m[2]);
            }
            return o;
        }
        return f;
    }

    /// <summary>the line x with the address X in place of the pointer v</summary>
    // rcagg.py:508
    public static string moved(string x, string v, string X) {
        x = re.sub(F(@"\(\(s8\)%s \+ (-?\d+)i64\)", v), m => plus(X, int64(m.g(1))), x);
        return re.sub(F(@"\(s8\)%s\b", v), m => X, x);
    }

    /// <summary>[(first line of a tail in front of a return, its length, first line of the same statements at the end of the function, v, X)]:
    /// equal but for a pointer v that is X in the first</summary>
    // rcagg.py:514
    public static Lst<(long, long, long, string, string)> lasts(rcread.Src s) {
        var B = s.body; Lst<(long, long, long, string, string)> @out = [];
        long e = B.Count;
        while (e != 0 && B[e - 1] == "}") e -= 1;
        string fin = e != 0 && B[e - 1].StartsWith("return") ? B[e - 1] : "return;";
        e -= e != 0 && B[e - 1].StartsWith("return") ? 1 : 0;
        foreach (long r in list(enumerate(B.Cut(null, max(0, e - 1))).Where(t => t.x == fin).Select(t => t.i))) {
            (long, long, long, string, string)? best = null;
            foreach (long n in range(1, 7)) {
                if (r - n < 0 || e - n <= r || !rcwhole.simple(B[r - n]) || !rcwhole.simple(B[e - n])) break;
                var (S, T) = (B.Cut(r - n, r), B.Cut(e - n, e));
                foreach (string v in once(re.findall(@"\(s8\)(v\d+)\b", " ".Join(T)))) {
                    if (s.type(v).Item1 != "P") continue;
                    long k = next(range(n).Where(k => S[k] != T[k]), -1);
                    var m = k != -1 ? re.search(F(@"\(s8\)%s\b", v), T[k]) : null;
                    if (m is null || !on(T[k].Cut(m.end())) || !S[k].StartsWith(T[k].Cut(null, m.start()))) continue;
                    long j = rcwhole.CASTS.match(S[k].Cut(m.start()))!.end() + m.start();
                    j = S[k].Cut(j, j + 1) == "(" ? rcmem.close(S[k], j) + 1 : j + re.match(@"&?\w*", S[k].Cut(j))!.end();
                    string X = S[k].Cut(m.start(), j);
                    if (on(X) && rcwhole.whole(X) && all(zip(S, T), t => moved(t.b, v, X) == t.a)) best = (r - n, n, e - n, v, X);
                }
            }
            if (best is not null) @out.Add(best.Value);
        }
        return @out;
    }

    /// <summary>two ways end with the same statements for another object: the source set the pointer and went on to the common end
    /// (`p = next; } .. p->next = -2; --n;`); FgEarlyTailDup copied the end and the pointer's value went into the copy.
    /// named: the address was in a pointer from its first use on (`next = &amp;a[k]; *p = *next; p = next;`)</summary>
    // rcagg.py:546
    public static Alt onetail((long, long, long, string, string) q, bool named = false) {
        rcread.Src? f(rcread.Src s) {
            if (!lasts(s).Contains(q)) return null;
            var (i, n, t, v, X) = q;
            var (o, B) = (s.copy(), s.body);
            var m = re.match(@"^(L\d+): ;$", B[t - 1]);
            string L = m is not null ? m.g(1) : F("L%d", 1 + maxOr(re.findall(@"\bL(\d+)\b", "\n".Join(B)).Select(x => int64(x)), 0));
            var (A, S) = (B.Cut(null, i), X);
            if (named) {
                var c = re.match(@"^\((.*) \+ (-?\d+)i64\)$", X);
                var (E, k) = c is not null && rcwhole.whole(c.g(1)) ? (c.g(1), int64(c.g(2))) : (X, 0);
                long j = i;
                while (j != 0 && rcwhole.simple(B[j - 1])) j -= 1;
                var at = list(range(j, i).Where(g => B[g].Contains(E)));
                if (!on(at) || re.match(@"^\(s8\)&?\w+$", E) is not null) return null;
                string w = o.@new();
                o.decl.Add(F("P %s;", w));
                S = "(s8)" + w;

                string f1(string x) {
                    x = re.sub(re.escape("(" + E) + @" \+ (-?\d+)i64\)", z => plus(S, int64(z.g(1)) - k), x);
                    return x.Replace(E, plus(S, -k));
                }
                A = B.Cut(null, at[0]) + [F("%s = (P)%s;", w, X)] + list(B.Cut(at[0], i).Select(x => f1(x)));
            }
            o.body = A + [F("%s = (P)%s;", v, S), F("goto %s;", L)] + B.Cut(i + n + 1, t) + (m is not null ? [] : [L + ": ;"]) + B.Cut(t);
            return o;
        }
        return f;
    }

    /// <summary>[(kind, name, function)]</summary>
    // rcagg.py:580
    public static Lst<(string, string, Alt)> alternatives(rcread.Src s) {
        Lst<(string, string, Alt)> M = [];
        foreach (var q in lasts(s)) {
            M.Add(("tail", F("one end for two, %s = %s", q.Item4, q.Item5.Cut(null, 40)), onetail(q)));
            M.Add(("tail", F("one end for two, pointer for %s = %s", q.Item4, q.Item5.Cut(null, 40)), onetail(q, true)));
        }
        if (back(s) is not null) {
            M.Add(("byret", "returned by value", returned()));
            M.Add(("byret", "returned by value, plain", returned(true)));
        }
        var B = s.body;
        foreach (string ln in once(B)) {
            var m = CLINE.match(ln);
            if (m is not null) {
                M.Add(("whole", "fields " + m.g(4).Cut(null, 30), cut(ln)));
                if (m[2] == "4") M.Add(("whole", "fields f4 " + m.g(4).Cut(null, 30), cut(ln, true)));
            }
        }
        var R = runs_(s, PLAIN, m => m[1] == m[3] && m[1] is "s4" or "u4" && @base(m.g(4)) is not null, shift);
        foreach (var r in R) M.Add(("copyf", "floats " + B[r[0]].Cut(null, 40), floats(list(r.Select(i => B[i])))));
        var F_ = list(B.Where(x => PLAIN.match(x) is M m && m[1] == m[3] && m[1] is "s4" or "u4"));
        if (F_.Count > (R.Count == 1 ? R[0].Count : 0)) M.Add(("copyf", "all copies floats", floats(F_)));
        var V = list(once(B).Where(x => x.Contains("*(__m128*)") && x.EndsWith(";") && !x.StartsWith("return")));
        if (on(V)) {
            var C = list(V.Where(x => VCOPY.Is(x)));
            if (on(C)) M.Add(("mmcopy", "copies by intrinsics", intrinsics(C)));
            if (V.Count > C.Count) {
                M.Add(("mmcopy", "all by intrinsics", intrinsics(V)));
                M.Add(("mmcopy", "loads by intrinsics", intrinsics(V, store: false)));
            }
            if (1 < V.Count && V.Count < 9)
                foreach (string x in V) {
                    M.Add(("mmcopy", "by intrinsics " + x.Cut(null, 40), intrinsics([x])));
                    M.Add(("mmcopy", "load by intrinsic " + x.Cut(null, 40), intrinsics([x], store: false)));
                }
        }
        foreach (string v in once(B.Select(x => re.match(@"^(?:auto )?(v\d+) = ", x)).Where(m => m is not null).Select(m => m!.g(1)))) {
            string? t = s.type(v).Item1;
            if (!any(B, x => x.Contains("&" + v)) && (t is "f4" or "f8" or "__m128" || t is null && any(B, x => re.match(F(@"^auto %s = (?:_mm_|\*\(__m128\*\)|\*?\(f[48]\*?\))", v), x) is not null)))
                M.Add(("thru", F("%s set through its address", v), through(v)));     // (numbers: `keep` does the same)
        }
        foreach (var r in gathered(s)) {
            var L = list(r.Select(x => x.Item4));
            if (set(L).Count < L.Count || L.Count > 8) continue;
            var P = new Lst<Lst<string>> { L } + (L.Count < 6 ? list(range(2, L.Count).Select(k => L.Cut(null, k))) + list(range(1, L.Count - 1).Select(k => L.Cut(k))) : []);
            foreach (var q_ in P) {
                var q = sorted(q_, x => B.Index(x));
                if (!all(q, x => PLAIN.Is(x))) {
                    M.Add(("built", F("built %d %s", q.Count, q[0].Cut(null, 40)), built(q)));
                    M.Add(("built", F("built early %d %s", q.Count, q[0].Cut(null, 40)), built(q, 1)));
                    M.Add(("built", F("built first %d %s", q.Count, q[0].Cut(null, 40)), built(q, 2)));
                }
            }
        }
        foreach (var r in runs_(s, STORE, m => SIZE.Has(m.g(1)), m => 0L)) {
            var L = list(r.Select(i => B[i]));
            if (set(L).Count < L.Count || L.Count > 8) continue;
            if (any(L, x => re.match(@"^(?:\(\w+\))*(?:v\d+|a\d+|-?[\d.]+\w*)$", STORE.match(x)!.g(3)) is null)) M.Add(("values", "values first " + L[0].Cut(null, 40), values(L)));
        }
        foreach (string x in once(B)) {
            var m = VSTORE.match(x);
            if (m is not null && rcwhole.whole(m.g(2))) M.Add(("object", "value in an object " + x.Cut(null, 60), values([x], true)));
            m = m ?? STORE.match(x);
            if (m is not null && m[1] is "__m128" or "f4" && re.match(@"^v\d+$", m.g(3)) is null && rcwhole.whole(m.g(2))) {
                M.Add(("early", "value first " + x.Cut(null, 50), sooner(x)));
                long k = B.Index(x);
                foreach (string y in list(B.Cut(max(0, k - 12), k).Where(y => re.match(@"^(?:auto )?v\d+ = _mm_", y) is not null)).Cut(-3))
                    M.Add(("early", F("value of %s before %s", x.Cut(null, 40), y.Cut(null, 24)), sooner(x, y)));
                foreach (string v in once(re.findall(@"(?<![\w.&])v\d+\b(?!\.)", m.g(3))).Cut(null, 6))
                    if (s.type(v).Item1 == m[1] && dies(s, x, v)) {
                        M.Add(("object", F("back into %s, %s", v, x.Cut(null, 50)), inplace(x, v)));
                        M.Add(("early", F("first back into %s, %s", v, x.Cut(null, 50)), sooner(x, null, v)));
                        foreach (string y in list(B.Cut(max(0, k - 12), k).Where(y => re.match(@"^(?:auto )?v\d+ = _mm_", y) is not null)).Cut(-3))
                            M.Add(("early", F("back into %s before %s", v, y.Cut(null, 24)), sooner(x, y, v)));
                    }
            }
        }
        return M;
    }
}
