/// <summary>rcmem: the memory places in a printed line (rcil2c / rclow text) and the compiler's rules about them.
/// 
/// One model for both questions the reader asks:
///   clash   may two neighbouring statements trade places?  (what Schedule may have done: a store and another access keep
///           their order unless they are known to be different places)
///   kills   does a statement end the life of a loaded value?  (what GoptOptimizeBlock does: a store through another
///           pointer or to a global may hit everything that was read through a pointer, one through the same pointer only
///           its own bytes; a call ends all of them)
/// 
/// What a pointer may reach is the compiler's own answer (ComputeReachesAndAliases; probed 2026-12-23, rc_passes 32.4),
/// independent of the order of the statements:
///   a parameter, also with an index, reaches everything but the function's own objects;
///   the address of an object or a global, also with an index, reaches only that one;
///   a pointer that was read from memory or returned by a call reaches also every local object whose address leaves the
///   function's variables anywhere in it (handed to a call, stored); so does an 8-byte number from memory added to a
///   parameter, scaled or not;
///   a variable reaches what all its definitions reach.
/// A call ends the reads of globals, of what pointers reach and of the objects whose address leaves; a local object whose
/// address stays in local variables outlives calls and stores through unknown pointers.</summary>
public static partial class rcmem {
    public static readonly Dict<string, long> SIZE = new([("s1", 1), ("u1", 1), ("s2", 2), ("u2", 2), ("s4", 4), ("u4", 4), ("f4", 4), ("s8", 8), ("u8", 8), ("f8", 8), ("P", 8), ("PR", 8), ("PC", 8)]);
    const string CALLS_ = @"\bFUN_[0-9a-f]+\)?\(|->v\(|\(\*\)\(|\b_(?!mm_)[A-Z_a-z]\w+\(|\b_mm_(?:prefetch|pause|[lsm]fence|stream|maskmove|[sg]etcsr|clflush)\w*\(|" +
        @"\bx\d+_\w*\(|\bmem\w+\(";
    public static readonly Rx CALL = re.compile(CALLS_ + @"|\bh\d+\(");
    public static readonly Rx CALLS = re.compile(CALLS_);     // without the inline helpers the reader writes itself
    public static readonly Rx REF = re.compile(@"\*\((?:volatile )?(\w+)\*\)");
    public static readonly Rx FLD = re.compile(@"(?<!&)\b(v\d+(?:\.(?:mv\d+|o\b(?!\d)))*)(?:\.m(\d+)_\w+?_(\d+)\.f\b|\.o(\d+)\b|(?<=\.o)(?![\w.]))");
    public static readonly Rx OBJ = re.compile(@"^&(v\d+(?:\.(?:mv\d+|o\b(?!\d)))*)");
    public static readonly Rx GLOB = re.compile(@"(?<!&)\bDAT_([0-9a-f]+)\b");
    public static readonly Rx DEF = re.compile(@"^(?:auto )?([av]\d+) = (.*);$");
    public static readonly Rx SET = re.compile(@"(?<![\w.)])([av]\d+(?:\.\w+)*) = (?!=)");
    public static readonly Rx CAST = re.compile(@"^\((?:[suf]\d|P|PC)\)");
    public static readonly Rx VAR = re.compile(@"\b[av]\d+\b");

    // rcmem.py:37
    public static long close(string e, long i) {
        long d = 0;
        for (long j = i; j < e.Length; j++) {
            d += (e.At(j) == '(' ? 1 : 0) - (e.At(j) == ')' ? 1 : 0);
            if (d == 0) return j;
        }
        return e.Length - 1;
    }

    /// <summary>without outer casts and brackets</summary>
    // rcmem.py:46
    public static string strip(string e) {
        while (true) {
            string q = CAST.sub("", e.Strip());
            if (q.StartsWith('(') && close(q, 0) == q.Length - 1) q = q.Cut(1, -1);
            if (q == e) return e;
            e = q;
        }
    }

    public static readonly Lst<string> SMALL = ["s1", "u1", "s2", "u2", "s4", "u4", "f4", "f8", "bool", "int", "float", "double", "char"];

    /// <summary>e cut at the operators seps that stand outside every bracket: [(operator in front, text)]</summary>
    // rcmem.py:60
    public static Lst<(string, string)> split(string e, Lst<string> seps) {
        Lst<(string, string)> @out = []; long d = 0, k = 0, i = 0; string op = "";
        while (i < e.Length) {
            char c = e.At(i);
            d += (c is '(' or '[' ? 1 : 0) - (c is ')' or ']' ? 1 : 0);
            if (d == 0 && c == ' ') {
                string? q = seps.FirstOrDefault(x => e.StartsAt(" " + x + " ", i));
                if (on(q)) {
                    @out.Add((op, e.Cut(k, i)));
                    (op, k) = (q, i + q.Length + 2);
                    i = k;
                    continue;
                }
            }
            i += 1;
        }
        @out.Add((op, e.Cut(k)));
        return @out;
    }

    /// <summary>what the declarations and the definitions of a text say about its names</summary>
    // rcmem.py:78
    public partial class Ctx {
        public Set<string> arr = [];
        public Dict<string, long> gs = new();
        public Dict<string, (string, long)> der = new();
        public Lst<string> head, body, decl;
        public Dict<string, string> pt = new();
        public Dict<string, Set<string>> points = new();
        public Set<string>? free;
        public Dict<string, Lst<string>> sets = null!;        // from prepare on
        public Dict<string, string> type = null!;
        /// <summary>width of a member of a frame object, set by rcwhole.pieces</summary>
        public Func<string, long, long>? wide;

        // rcmem.py:80
        public Ctx(Lst<string>? head = null, Lst<string>? body = null, Lst<string>? decl = null) {
            (this.head, this.body, this.decl) = (head ?? [], body ?? [], decl ?? []);
            foreach (var l in this.head) {
                var m = re.match(@"^extern ""C"" (?:__declspec\(\w+\) )?(\w+) DAT_([0-9a-f]+)(\[\])?;", l);
                if (m is not null) {
                    if (on(m[3])) arr.Add(m.g(2));
                    gs[m.g(2)] = !on(m[3]) ? SIZE.Get(m.g(1), 0) : 0;
                }
            }
            Dict<string, long> n = new(); Dict<string, string> d = new();
            foreach (var l in this.body) {
                foreach (var m in SET.finditer(l)) n[m.g(1)] = n.Get(m.g(1), 0) + 1;
                var q = DEF.match(l);
                if (q is not null) d[q.g(1)] = q.g(2);
            }
            foreach (var (v, e) in d.Items) {
                var m = re.match(@"^(.*) ([+-]) (-?\d+)i64$", strip(e));
                if (n[v] == 1 && v[0] == 'v' && m is not null) {
                    string b = strip(m.g(1));
                    if (re.match(@"^[av]\d+$", b) is not null && n.Get(b, 0) == (b[0] == 'v' ? 1 : 0)) der[v] = (b, int64(m.g(3)) * (m[2] == "+" ? 1 : -1));
                }
            }
        }

        /// <summary>(base, offset) of the address text e</summary>
        // rcmem.py:104
        public (string, long) addr(string e) {
            e = strip(e);
            long off = 0; M? m;
            foreach (var _ in range(6)) {
                m = re.match(@"^(.*) ([+-]) (-?\d+)i64$", e);
                if (m is not null && m.g(1).CountOf("(") == m.g(1).CountOf(")")) {
                    off += int64(m.g(3)) * (m[2] == "+" ? 1 : -1);
                    e = strip(m.g(1));
                    continue;
                }
                m = re.match(@"^(-?\d+)i64 \+ (.*)$", e);
                if (m is not null) {
                    off += int64(m.g(1));
                    e = strip(m.g(2));
                    continue;
                }
                if (der.Has(e)) {
                    off += der[e].Item2;
                    e = der[e].Item1;
                    continue;
                }
                break;
            }
            m = re.match(@"^(&?)DAT_([0-9a-f]+)$", e);
            if (m is not null && (on(m[1]) || arr.Has(m.g(2)))) return ("G", int64(m.g(2), 16) + off);
            m = OBJ.match(e);
            if (m is not null && re.match(@"^(?:\.\w+)*$", e.Cut(m.end())) is not null) {
                var q = re.match(@"^\.(?:m(\d+)_\w+|o(\d+))", e.Cut(m.end()));
                return ("L" + m.g(1), off + (q is not null ? int64(on(q[1]) ? q.g(1) : q.g(2)) : 0));
            }
            string b = re.sub(@"\((?:[suf]\d|P|PC)\)|[() ]", "", e);
            if (!pt.Has(b)) pt[b] = e;
            return (b, off);
        }

        // ---- what a pointer may reach
        /// <summary>definitions, types and the objects whose address leaves the function's own variables</summary>
        // rcmem.py:137
        public void prepare() {
            (free, sets, type) = ([], new(), new());
            foreach (var l in decl) {
                var m = re.match(@"^(.*?)\s*\b(v\d+)(\[[^\]]*\])?;", l);
                if (m is not null) type[m.g(2)] = m.g(1).Strip();
            }
            foreach (var l in head.Cut(-1))
                foreach (var m in re.finditer(@"(\w+) (a\d+)\b", l)) type[m.g(2)] = m.g(1);
            Lst<string> give = [];
            foreach (var l in body) {
                foreach (var m in SET.finditer(l)) {
                    long j = m.end(), d = 0;
                    while (j < l.Length && (d != 0 || !");,".Contains(l.At(j)))) {
                        d += (l.At(j) == '(' ? 1 : 0) - (l.At(j) == ')' ? 1 : 0);
                        j += 1;
                    }
                    if (m.g(1).Contains('.')) give.Add(l.Cut(m.end(), j));
                    else sets.SetDefault(m.g(1), () => []).Add(l.Cut(m.end(), j));
                }
                if (l.Cut(0, 2) == "*(" || l.StartsWith("DAT_")) give.Extend(split(l.RStrip(";"), ["="]).Cut(1).Select(x => x.Item2));
                if (l.Contains("&v") || VAR.Has(l))
                    foreach (var m in CALL.finditer(l)) {
                        if (m.g(0) == "(*)(") {               // call through a pointer: everything the line names
                            give.Extend(re.findall(@"&v\d+|(?<![\w.])[av]\d+\b", l));
                            continue;
                        }
                        long i = m.end() - 1;
                        give.Extend(split(l.Cut(i + 1, close(l, i)).Replace(",", " ,"), [","]).Select(x => x.Item2));
                    }
            }
            foreach (var e in give) free.Update(reach(e).Where(x => x[0] == 'v'));
        }

        /// <summary>set of what the address e may lie in: a parameter's world "F", anything "U", a global "G", own objects by name</summary>
        // rcmem.py:170
        public Set<string> reach(string e, Lst<string>? seen = null) {
            if (points.TryGet(e, out var had)) return had;
            var r = reach_(e, seen ?? []);
            if (!on(seen)) points[e] = r;
            return r;
        }

        // rcmem.py:179
        public Set<string> reach_(string e, Lst<string> seen) {
            M? m;
            while (true) {                                    // casts and brackets; a value cut to 4 bytes is no address
                e = e.Strip();
                m = re.match(@"^\((\w+)\)(?=[\w(*&~-])", e);
                if (m is not null && SIZE.Has(m.g(1)) && split(e, ["?", "|", "^", "&", "+", "-", "*", "/", "%", "<<", ">>"]).Count == 1) {
                    if (SMALL.Contains(m.g(1))) return [];
                    e = e.Cut(m.end());
                } else if (e.Cut(0, 1) == "(" && close(e, 0) == e.Length - 1) e = e.Cut(1, -1);
                else break;
            }
            var q = split(e, ["?", ":"]);
            if (q.Count == 3) return reach(q[1].Item2, seen) | reach(q[2].Item2, seen);
            if (split(e, ["||", "&&", "==", "!=", "<", ">", "<=", ">="]).Count > 1) return [];
            q = split(e, ["|", "^", "&", "+", "-", "*", "/", "%", "<<", ">>"]);
            if (q.Count > 1) {
                foreach (var (op, x) in q) {
                    string y = strip(x);
                    if (op is "" or "+" or "-" && (OBJ.match(y) is not null || re.match(@"^&?DAT_[0-9a-f]+$", y) is not null && (y[0] == '&' || arr.Has(y.Cut(4))))) return reach(y, seen);
                }
                Set<string> all = [];
                foreach (var (op, x) in q) if (op is not ("<<" or ">>")) all.Update(reach(x, seen));
                return all;
            }
            m = OBJ.match(e);
            if (m is not null) return [m.g(1).Split('.')[0]];
            m = re.match(@"^(&?)DAT_([0-9a-f]+)$", e);
            if (m is not null) return on(m[1]) || arr.Has(m.g(2)) ? ["G"] : gs.Get(m.g(2), 8) == 8 ? ["U"] : [];
            m = REF.match(e);
            if (m is not null) return SIZE.Get(m.g(1), 8) == 8 && m[1] != "f8" ? ["U"] : [];
            if (re.match(@"^[av]\d+$", e) is not null) {
                string? t = type.Get(e);
                if (t == "PR") return ["R" + e];              // unaliased: an object of its own (rc_passes 48)
                if (seen.Contains(e) || t is not null && SMALL.Contains(t)) return [];
                Set<string> r = e[0] == 'a' ? ["F"] : [];
                var D = sets.Get(e, []);
                if (D.Count == 0 && e[0] == 'v') return ["U"];
                foreach (var x in D) r.Update(reach(x, seen + new Lst<string> { e }));
                return r;
            }
            if (e == "this") return ["F"];                    // a member function (rcagg.returned)
            if (re.match(@"^-?\d", e) is not null || "!".Contains(e.Cut(0, 1))) return [];
            if ("~-".Contains(e.Cut(0, 1))) return reach(e.Cut(1), seen);
            return ["U"];
        }

        // rcmem.py:230
        public bool leaves(string v) {
            if (free is null) prepare();
            return free!.Has(v);
        }

        /// <summary>what the place with the base b (of refs) may lie in</summary>
        // rcmem.py:235
        public Set<string> behind(string b) {
            if (free is null) prepare();
            if (b.Length == 0) return ["U"];               // a place whose base has no name: anything
            if (b[0] == 'L') return [b.Cut(1).Split('.')[0]];
            if (b == "G") return ["G"];
            return reach(pt.Get(b, b));
        }
    }

    /// <summary>model of a source text (rcread.Src)</summary>
    // rcmem.py:246
    public static Ctx of(Src s) => new(s.head, s.body, s.decl);

    public static readonly Ctx NONE = new();

    static readonly Rx CASTAT = re.compile(@"\((?:[suf]\d|P|PC)\)"), NAMEAT = re.compile(@"&?\w+(?:\.\w+)*"), WORDAT = re.compile(@"&?\w*");
    public static readonly Rx VEC = re.compile(@"\b_mm_(load|store)[a-z1]*_(ps|pd|si128|ss|sd|pi)1?\(");

    /// <summary>[(written, base, offset, size)] of every memory place in a line</summary>
    // rcmem.py:257
    public static Lst<(bool, string, long, long)> refs(string ln, Ctx? ctx = null) {
        ctx ??= NONE;
        Lst<(bool, string, long, long)> @out = [];
        foreach (var m in REF.finditer(ln)) {
            long i = m.end(), j = i;
            while (true) {                                    // the operand of *: casts, then a name or a bracket
                var c = CASTAT.match(ln, j);
                if (c is null) break;
                j = c.end();
            }
            if (ln.Cut(j, j + 1) == "(") j = close(ln, j) + 1;
            else {
                var w = NAMEAT.match(ln, j);
                var r = REF.match(ln, j);
                if (r is not null) {                          // * of a loaded address: up to the end of that operand
                    long k = r.end();
                    while (CASTAT.match(ln, k) is M c) k = c.end();
                    j = ln.Cut(k, k + 1) == "(" ? close(ln, k) + 1 : k + WORDAT.match(ln, k)!.g(0).Length;
                } else j = w is not null ? w.end() : j;
            }
            var (b, o) = ctx.addr(ln.Cut(i, j));
            var q = re.match(@"^C(\d+)_(\d+)$", m.g(1));      // a struct copied whole (rcwhole)
            @out.Add((m.start() == 0 && ln.Cut(j, j + 3) == " = ", b, o, q is not null ? int64(q.g(1)) * int64(q.g(2)) : SIZE.Get(m.g(1), 16)));
        }
        foreach (var m in VEC.finditer(ln)) {                 // vector accesses written as intrinsics
            long i = m.end(), d = 0, j = i;
            while (j < ln.Length && (d != 0 || !",)".Contains(ln.At(j)))) {
                d += (ln.At(j) == '(' ? 1 : 0) - (ln.At(j) == ')' ? 1 : 0);
                j += 1;
            }
            var (b, o) = ctx.addr(re.sub(@"^\((?:float|double|__m128i|__m64)(?: const)? ?\*\)", "", ln.Cut(i, j)));
            @out.Add((m[1] == "store", b, o, m[2] switch { "ss" => 4, "sd" or "pi" => 8, _ => 16 }));
        }
        foreach (var m in GLOB.finditer(ln))
            if (!ctx.arr.Has(m.g(1))) @out.Add((m.start() == 0 && ln.Cut(m.end(), m.end() + 3) == " = ", "G", int64(m.g(1), 16), ctx.gs.Get(m.g(1), 0) is long z and not 0 ? z : 1));
        foreach (var m in FLD.finditer(ln)) {
            long n = on(m[3]) ? int64(m.g(3)) : 1;
            @out.Add((ln.Cut(m.end(), m.end() + 3) == " = ", "L" + m[1], int64(on(m[2]) ? m.g(2) : on(m[4]) ? m.g(4) : "0"), n));
        }
        return @out;
    }

    static readonly Set<string> far = ["F", "U", "G"];

    /// <summary>may the places p and q overlap</summary>
    // rcmem.py:300
    public static bool same((bool, string, long, long) p, (bool, string, long, long) q, Ctx? ctx = null) {
        ctx ??= NONE;
        if (p.Item2 == q.Item2) return p.Item3 < q.Item3 + q.Item4 && q.Item3 < p.Item3 + p.Item4;
        if (p.Item2.StartsWith('L') && q.Item2.StartsWith('L')) {         // parts of one object, or two objects
            var L = sorted(new Lst<Lst<string>> { p.Item2.Cut(1).SplitBy("."), q.Item2.Cut(1).SplitBy(".") }, x => x.Count);
            return L[1].Cut(0, L[0].Count) == L[0];
        }
        var (A, B) = (ctx.behind(p.Item2), ctx.behind(q.Item2));
        if (on((A & B).Count == 0 ? A - B : []) || !on(A) || !on(B)) {
            if (!on(A) || !on(B)) return !(p.Item2.StartsWith('L') || q.Item2.StartsWith('L'));                         // nothing known about one of them
            return on(A & far) && on(B & far) || A.Has("U") && any(B, x => !far.Has(x) && ctx.leaves(x)) || B.Has("U") && any(A, x => !far.Has(x) && ctx.leaves(x));
        }
        return true;
    }

    /// <summary>may the statements a and b not trade places</summary>
    // rcmem.py:317
    public static bool clash(string a, string b, Ctx? ctx = null) {
        ctx ??= NONE;
        Set<string> sa = new(SET.finditer(a).Select(m => m.g(1).Split('.')[0])), sb = new(SET.finditer(b).Select(m => m.g(1).Split('.')[0]));
        Set<string> da = new(sa.Where(x => re.search($@"(?<![\w.)]){x} = (?!=)", a) is not null)), db = new(sb.Where(x => re.search($@"(?<![\w.)]){x} = (?!=)", b) is not null));
        Set<string> va = new(VAR.findall(a)), vb = new(VAR.findall(b));
        if (on(da & vb) || on(db & va)) return true;
        var (A, B) = (refs(a, ctx), refs(b, ctx));
        var (ca, cb) = (CALL.Has(a), CALL.Has(b));
        if (ca && (cb || on(B)) || cb && on(A)) return true;
        foreach (var (x, X, Y) in new[] { (a, A, B), (b, B, A) })                                           // an object whose address is taken against its fields
            foreach (var v in re.findall(@"&(v\d+)\b(?!\.)", x))
                if (any(Y, p => p.Item2.Split('.')[0] == "L" + v && p.Item1) || any(X, p => p.Item2.Split('.')[0] == "L" + v && p.Item1) && any(Y, p => p.Item2.Split('.')[0] == "L" + v)) return true;
        return any(A, p => any(B, q => (p.Item1 || q.Item1) && same(p, q, ctx)));
    }

    /// <summary>does the text ln change the value of the expression e (P = refs(e))</summary>
    // rcmem.py:337
    public static bool kills(string ln, string e, Lst<(bool, string, long, long)> P, Ctx? ctx = null) {
        ctx ??= NONE;
        foreach (var m in SET.finditer(ln))
            if (!m.g(1).Contains('.') && re.search($@"\b{m[1]}\b", e) is not null) return true;
        if (!on(P)) return false;
        if (CALL.Has(ln))
            foreach (var q in P) {
                var R = ctx.behind(q.Item2);
                if (!on(R) || on(R & far) || any(R, x => x[0] == 'R' || ctx.leaves(x))) return true;
            }
        return any(refs(ln, ctx), p => p.Item1 && any(P, q => same(p, q, ctx)));
    }
}
