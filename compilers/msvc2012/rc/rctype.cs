/// <summary>rctype: the type of one variable (or parameter) changed as a whole: its declaration, every definition, every use.
/// 
/// The registers show the width of every OPERATION; the width and the sign of the VARIABLE between them show only where a conversion
/// stands: at the definition (the variable is wide, `movsxd` / `movzx` / `mov r32,r32` behind the value) or at each use (the variable is narrow).
/// SizeOpt 10143160 and the conversion rules of the optimizer move or drop conversions, so both sources can end in the same bytes.
/// 
///   retype(v, T)   v has type T; a use keeps the type it was read with (`(old)v`), a conversion that says the same is dropped</summary>
public static partial class rctype {
    public static readonly Dict<string, long> SIZE = new([("s1", 1), ("u1", 1), ("s2", 2), ("u2", 2), ("s4", 4), ("u4", 4), ("s8", 8), ("u8", 8), ("P", 8), ("PC", 8)]);
    public static readonly Rx DEF = re.compile(@"^(auto )?([av]\d+) = (.*);$");
    public const string CASTS = @"(?:\((?:[su][1248]|P)\))*";
    public static readonly Rx NUM = re.compile(@"^(?:\((?:[su][1248])\))*\(?(-?\d+)(u?)(i64|ui64)?\)?$");

    // rctype.py:17
    public static string sign(string T) => T[0] == 's' ? "s" : "u";

    /// <summary>value of a constant text, None = no constant</summary>
    // rctype.py:21
    public static Int? number(string e) {
        var m = NUM.match(e);
        return m is not null ? int128(m.g(1)) : null;
    }

    /// <summary>the constant x written with type T</summary>
    // rctype.py:27
    public static string @const(Int x, string T) {
        long n = SIZE[T];
        x &= mask(8 * n);
        if (T[0] == 's' && shr(x, 8 * n - 1) != 0) x -= shl(1, 8 * n);
        if (T is "P" or "PC") return $"({T}){x}i64";
        return T switch { "s4" => $"{x}", "u4" => $"{x}u", "s8" => $"{x}i64", "u8" => $"{x}ui64", _ => $"({T}){x}" };
    }

    // rctype.py:38
    public static long close(string e, long i) {
        long d = 0;
        foreach (var j in range(i, e.Length)) {
            d += (e.At(j) == '(' ? 1 : 0) - (e.At(j) == ')' ? 1 : 0);
            if (d == 0) return j;
        }
        return -1;
    }

    static readonly Rx CAST = re.compile(@"^\(([su][1248]|P)\)");

    /// <summary>(type of the outermost cast that covers the whole expression, the rest) or (None, e)</summary>
    // rctype.py:47
    public static (string?, string) outer(string e) {
        var m = CAST.match(e);
        if (m is null) return (null, e);
        string r = e.Cut(m.end());
        return whole(r) ? (m[1], r) : (null, e);
    }

    static readonly Rx PREFIX = re.compile(@"\((?:volatile )?\w+ ?(?:volatile )?\*?\)|[*&~!-](?=[^ ])");
    static readonly Rx VARIABLE = re.compile(@"\([av]\d+\)");
    static readonly Rx PART = re.compile(@"[\w.]+(?:<\w+>)?|->\w+");

    /// <summary>is r one operand (so that a cast in front of it covers all of it)</summary>
    // rctype.py:56
    public static bool whole(string r) {
        long i = 0;
        while (i < r.Length) {
            var m = PREFIX.match(r, i);
            if (m is not null && !(m.g(0)[0] == '(' && m.end() == r.Length) && !VARIABLE.Is(m.g(0))) {
                i = m.end();
                continue;
            }
            break;
        }
        if (i >= r.Length) return false;
        while (i < r.Length) {
            if (r.At(i) is '(' or '[') {
                long j = r.At(i) == '(' ? close(r, i) : r.Find("]", i);
                if (j < 0) return false;
                i = j + 1;
            } else {
                var m = PART.match(r, i);
                if (m is null) return false;
                i = m.end();
            }
        }
        return true;
    }

    /// <summary>declared type of a variable or parameter, None when it has none of its own (auto, array, class)</summary>
    // rctype.py:81
    public static string? of(Src s, string v) {
        var (T, arr) = v[0] == 'v' ? s.type(v) : (s.formals().Get(v), false);
        return T is not null && SIZE.Has(T) && T != "PC" && !arr ? T : null;
    }

    static readonly Rx CONV = re.compile(@"\((\w+)\)");

    /// <summary>replacement for `&lt;casts>v` in a text where v had type T0 and has T1 now</summary>
    // rctype.py:87
    public static Func<string, string, string> use(string T0, string T1) {
        var (n0, n1) = (SIZE[T0], SIZE[T1]);

        string g(string m, string v) {
            var C = CONV.findall(m);
            if (!on(C)) return $"(({T0}){v})";
            var (X, rest) = (C[-1], string.Concat(C.Cut(null, -1).Select(c => $"({c})")));
            long n = SIZE[X];
            string t;
            if (n <= max(n0, n1) && (n <= min(n0, n1) || n1 < n0 && n <= n0 || n1 > n0 && sign(T1) == sign(T0))) t = X == T1 ? v : $"({X}){v}";
            else t = $"({X})({T0}){v}";
            return on(rest) ? rest + t : t[0] == '(' ? $"({t})" : t;
        }
        return g;
    }

    /// <summary>the right side of a definition of a variable that had type T0 and has T1 now</summary>
    // rctype.py:105
    public static string value(string e, string T0, string T1) {
        if (number(e) is Int c) {
            c &= mask(8 * SIZE[T0]);
            if (T0[0] == 's' && shr(c, 8 * SIZE[T0] - 1) != 0) c -= shl(1, 8 * SIZE[T0]);
            return @const(c, T1);
        }
        var (X, r) = outer(e);
        if (X is null) return e.Contains(' ') ? $"({T1})({e})" : $"({T1}){e}";
        if (X == T1) return e;
        if (SIZE[T1] <= SIZE[X]) {
            var (Y, q) = outer(r);                                                                                     // (s8)(s4)x -> (s4)x
            return Y == T1 ? r : $"({T1}){r}";
        }
        return $"({T1}){e}";
    }

    public static readonly Rx WRAP = re.compile(@"^\s*struct \{ ([su][1248]|P) o; \} (v\d+);$");

    /// <summary>the text with `struct { T o; } v` (alternative local: a variable that is no candidate of the optimizer) as a plain variable</summary>
    // rctype.py:127
    public static Src? unwrap(Src s, string v) {
        var d = next(s.decl.Where(d => WRAP.match(d) is M m && m.g(2) == v), null!);
        if (d is null || any(s.body, x => re.search(@"\b" + v + @"\b(?!\.o\b)", x) is not null)) return null;
        var o = s.copy();
        o.decl = new(s.decl.Select(x => !ReferenceEquals(x, d) ? x : $"{WRAP.match(d)!.g(1)} {v};"));
        o.body = new(s.body.Select(x => re.sub(@"\b" + v + @"\.o\b", v, x)));
        return o;
    }

    // rctype.py:138
    public static Src? wrap(Src? s, string v) {
        if (s is null) return null;
        var o = s.copy();
        o.decl = new(s.decl.Select(x => re.sub(@"^\s*(\w+) " + v + ";$", @"struct { \1 o; } " + v + ";", x)));
        o.body = new(s.body.Select(x => re.sub(@"\b" + v + @"\b", v + ".o", x)));
        return o;
    }

    /// <summary>a use of v with the casts in front of it</summary>
    static Rx uses(string v) => re.compile("(" + CASTS + @")(?<![\w.&])" + v + @"\b(?![.(\w])");
    /// <summary>v assigned inside a line</summary>
    static Rx sets(string v) => re.compile(@"(?<![\w.)])" + v + " = (?!=)");

    /// <summary>declaration, definitions and uses of v with type T</summary>
    // rctype.py:147
    public static Alt retype(string v, string T) {
        Src? f(Src s) {
            var w = unwrap(s, v);
            if (w is not null) return wrap(retype(v, T)(w), v);
            var T0 = of(s, v);
            if (T0 is null || T0 == T || any(s.body, x => x.Contains("&" + v))) return null;
            var o = s.copy();
            var rx = uses(v);
            var g = use(T0, T);
            foreach (var (i, ln) in enumerate(s.body)) {
                var m = DEF.match(ln);
                if (m is not null && on(m[1]))
                    if (m[2] == v) return null;
                if (m is not null && m[2] == v) {
                    string e = rx.sub(q => g(q.g(1), v), m.g(3));
                    o.body[i] = $"{v} = {value(e, T0, T)};";
                    continue;
                }
                if (sets(v).Has(ln)) {                                                                                 // assigned inside a condition: (v = X, ..)
                    Lst<string> @out = []; long k = 0;
                    foreach (var q in sets(v).finditer(ln)) {
                        long d = 0, j = q.end();
                        while (j < ln.Length) {
                            d += (ln.At(j) is '(' or '[' ? 1 : 0) - (ln.At(j) is ')' or ']' ? 1 : 0);
                            if (d < 0 || d == 0 && ln.At(j) == ',') break;
                            j += 1;
                        }
                        @out.Add(rx.sub(z => g(z.g(1), v), ln.Cut(k, q.start())) + q.g(0) + value(rx.sub(z => g(z.g(1), v), ln.Cut(q.end(), j)), T0, T));
                        k = j;
                    }
                    o.body[i] = string.Concat(@out) + rx.sub(z => g(z.g(1), v), ln.Cut(k));
                    continue;
                }
                o.body[i] = rx.sub(q => g(q.g(1), v), ln);
            }
            if (v[0] == 'v') o.decl = new(o.decl.Select(d => re.search(@"\b" + v + ";$", d) is not null ? re.sub(@"^.*?(?=\b" + v + ";$)", T + " ", d) : d));
            else {
                string h = s.head[-1];
                long i = h.Index("rt_fn(");
                o.head = s.head.Cut(null, -1) + new Lst<string> { h.Cut(null, i) + re.sub(@"\b" + T0 + " (?=" + v + @"\b)", T + " ", h.Cut(i)) };
            }
            return o;
        }
        return f;
    }

    static readonly Rx TRUTH = re.compile(@" [<>=!]=? | && | \|\| ");
    static readonly Rx LOAD = re.compile(@"\*\((?:volatile )?([su][1248])\*\)");
    static readonly Rx LOAD4 = re.compile(@"\*\((?:volatile )?([su]4)\*\)");
    static readonly Rx LOCAL = re.compile(@"^v\d+$");
    static readonly Rx DECLARED = re.compile(@"\b(v\d+);$");

    /// <summary>switch for `follow` (RC_FOLLOW=0: off)</summary>
    static readonly bool FOLLOW = (System.Environment.GetEnvironmentVariable("RC_FOLLOW") ?? "1") != "0";
    static readonly Rx NAMED = re.compile(@"^(?:\*?\(?&?)?(DAT_\w+|FUN_\w+(?=\())"), CALLEE = re.compile(@"\b(FUN_\w+|v)\("), VIRTUAL = re.compile(@"\(\((VC\d+)\*\)[^;]*?\)->$");
    /// <summary>the type a named global or the result of a named function is declared with; the type of another variable</summary>
    static string? declared(Src s, string e) {
        if (LOCAL.Is(e)) return s.type(e).Item1;
        if (NAMED.match(e) is not M m) return null;
        var rx = re.compile($@"^extern ""C"" (\w+) {m.g(1)}(?:;|\()");
        return s.head.Select(h => rx.match(h)).Where(h => h is not null).Select(h => h!.g(1)).FirstOrDefault();
    }

    /// <summary>retype, and the parameters v is handed to get its new type as well.  A narrow value handed to a wider parameter is extended in front of
    /// the call (chapter 02: the front end converts every argument to the type of the parameter); without that extension in the bytes the parameter is as narrow as the value</summary>
    public static Alt follow(string v, string T) => s0 => {
        if (retype(v, T)(s0) is not Src s || of(s0, v) is not string T0) return null;
        var o = s.copy(); o.head = list(s.head); bool some = false;
        string old = $"(({T0}){v})";
        foreach (long i in range(o.body.Count)) {
            foreach (var m in CALLEE.finditer(o.body[i]).ToLst().AsEnumerable().Reverse()) {
                string x = o.body[i]; long c = m.end() - 1, d = 0, b = -1;
                foreach (long j in range(c, x.Length)) {
                    d += (x.At(j) == '(' ? 1 : 0) - (x.At(j) == ')' ? 1 : 0);
                    if (d == 0) { b = j + 1; break; }
                }
                if (b < 0) continue;
                var A = rccall.handed(x, c, b);
                foreach (long k in range(A.Count)) {
                    if (x.Cut(A[k].Item1, A[k].Item2).Strip() is not string y || y != old && y != $"({T0}){v}") continue;
                    string? name = m.g(1) == "v" ? VIRTUAL.search(x.Cut(null, m.start()))?.g(1) : m.g(1);
                    if (name is null) continue;
                    var rx = re.compile(m.g(1) == "v" ? $@"^(struct {name} : .*? v\()([^()]*)(\).*)$" : $@"^(extern ""C"" .*\b{name}\()([^()]*)(\);)$");
                    foreach (long h in range(o.head.Count)) {
                        if (rx.match(o.head[h]) is not M q) continue;
                        var K = q.g(2).SplitBy(",").Select(z => z.Strip()).ToLst();
                        if (k >= K.Count || K[k] != T0) continue;
                        K[k] = T;
                        o.head[h] = q.g(1) + ", ".Join(K) + q.g(3);
                        o.body[i] = x.Cut(null, A[k].Item1) + v + x.Cut(A[k].Item2);
                        some = true;
                        break;
                    }
                }
            }
        }
        return some ? o : null;
    };

    /// <summary>the types v can have instead, from the conversions that stand at its definitions and at its uses, the likeliest first.
    /// 
    /// A conversion is written once in the source, the bytes show it at the place where it was needed: at the definition when the variable has
    /// the wide type, at each reader when it has the narrow one.  So every type that a definition converts from or a reader converts to is
    /// a type the variable itself can have.  Definitions that are only constants say nothing about the width (`mov r32, imm` and
    /// `xor r32, r32` serve 1, 2 and 4 bytes): such a flag can have 1 byte or 4</summary>
    // rctype.py:193
    public static Lst<string> kinds(Src s, string v, long most = 3) {
        s = unwrap(s, v) ?? s;
        var T0 = of(s, v);
        if (T0 is null || any(s.body, x => x.Contains("&" + v))) return [];
        Dict<string, long> C = new();
        long n0 = SIZE[T0];
        var rx = uses(v);

        void add(string T, long k = 1) {
            if (T != T0 && SIZE.Has(T) && T != "PC" && !(T == "P" || T0 == "P" && T is "s8" or "P")) C[T] = C.Get(T, 0) + k;
        }
        bool flag = true;
        foreach (var ln in s.body) {
            var m = DEF.match(ln);
            string e = ln;
            if (m is not null && m[2] == v) {
                if (on(m[1])) return [];
                e = m.g(3);
                if (number(e) is null) flag = flag && TRUTH.search(e) is not null;
                var (X, r) = outer(e);
                while (X is not null) {                                                                                // (s8)(s4)x: every type on the way
                    add(X);
                    (X, r) = outer(r);
                }
                var k = LOAD.match(r);
                if (k is not null && whole(r)) add(k.g(1));
                else if (whole(r) && declared(s, r) is string D) add(D);
            } else if (sets(v).Has(ln)) flag = false;
            foreach (var q in rx.finditer(e))
                foreach (var X in CONV.findall(q.g(1))) add(X);
        }
        if (flag) {                                                                                                    // only constants and truth values
            add(n0 is 1 or 2 ? "s4" : "u1", 1);
            if (n0 == 4) add("s1", 0);
        }
        if (n0 < 4) add(T0[0] == 'u' ? "u4" : "s4", 0);                                                                // loaded with an extension: movzx r32, m8 is the load of both
        if (T0 == "P") {
            var T = extends(s, v);                                                                                     // an address, or an index with no reader that shows its type
            C = on(T) ? new([(T, 1)]) : new();
        }
        return sorted(C, T => (-C[T], T)).Cut(null, most);
    }

    /// <summary>the 4-byte type when every definition of v (8 bytes) extends a value of it or is a constant, else None</summary>
    // rctype.py:245
    public static string? extends(Src s, string v) {
        if (!(of(s, v) is "s8" or "u8" or "P") || any(s.body, x => x.Contains("&" + v))) return null;
        Set<string?> K = new();
        foreach (var ln in s.body) {
            var m = DEF.match(ln);
            if (m is not null && m[2] == v) {
                var (X, r) = outer(m.g(3));
                string? k = null;
                while (X is not null && k is null) {
                    k = SIZE[X] == 4 ? X : null;
                    (X, r) = outer(r);
                }
                if (k is null && whole(r)) {
                    var m2 = LOAD4.match(r);
                    k = m2 is not null ? m2[1] : LOCAL.Is(r) && s.type(r).Item1 is "s4" or "u4" ? s.type(r).Item1 : null;
                }
                K.Add(number(m.g(3)) is not null ? "c" : k);
            } else if (sets(v).Has(ln)) K.Add(null);
        }
        K.Discard("c");
        return K.Count == 1 ? K.Pop() : null;
    }

    /// <summary>the names of the declared locals</summary>
    static Lst<string> locals(Src s) => new(s.decl.Select(d => DECLARED.search(d)).Where(m => m is not null).Select(m => m!.g(1)));

    /// <summary>every variable of 8 bytes whose definitions only extend 4-byte values (or are constants): -> [(name, 4-byte type)].  The extension
    /// is then at the readers.  A source writes its indexes one way: all of them together are one change</summary>
    // rctype.py:268
    public static Lst<(string, string)> narrowed(Src s) {
        Lst<(string, string?)> V = new(locals(s).Select(v => (v, extends(s, v))));
        return new(V.Where(q => on(q.Item2)).Select(q => (q.Item1, q.Item2!)));
    }

    // rctype.py:275
    public static Alt together(Lst<(string, string)> V) {
        Src? f(Src s) {
            foreach (var (v, T) in V) s = retype(v, T)(s) ?? s;
            return s;
        }
        return f;
    }

    /// <summary>[(kind, name, function)]: one variable, one other type</summary>
    // rctype.py:283
    public static Lst<(string, string, Alt)> alternatives(Src s) {
        Lst<(string, string, Alt)> M = [];
        var V = narrowed(s);
        if (V.Count > 1) M.Add(("type", "type all " + string.Join(" ", V.Select(q => q.Item1)), together(V)));
        foreach (var v in locals(s) + list(s.formals()))
            foreach (var T in kinds(s, v)) {
                M.Add(("type", $"type {v} {T}", retype(v, T)));
                if (FOLLOW) M.Add(("type", $"type {v} {T} and its parameters", follow(v, T)));
            }
        return M;
    }
}
