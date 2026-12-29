using Piece = (long o, long w, long i, long j, string x, string y);

/// <summary>rcwhole: neighbouring member copies of a printed text put back into one struct copy.
///
/// Inverse of LoMBAssign 10045f80 (called from Lower): the copy of a class object is ONE row 0x525 up to the end of the
/// optimizer and is cut into moves behind it, so the optimizer never sees the pieces and the scheduler gets them side by side.
/// How it is cut depends on the alignment and the size of the type (measured, sizes 2..136):
///   1, 2, 4, 8 bytes            one move (LoTrulySmallMB)
///   alignment 1 or 2            moves of 8 bytes, then one of 4, 2, 1 for the rest
///   alignment 4                 moves of 4 bytes
///   alignment 8                 moves of 8 bytes
///   alignment 16                movaps
///   64 bytes into or out of a local object: movups, two loads in front of two stores
/// A float member copied by hand or by a constructor goes through an xmm register, so f4 / f8 copies are never such pieces.
/// A local struct that is set member by member and copied whole (a pointer to a member function and its 4-byte offset, for
/// example) keeps in memory only what is read back in another width; a member read in the width it was set in is forwarded
/// behind the optimizer and its cell never appears: a store of a plain value next to such pieces is that member.</summary>
public static partial class rcwhole {
    public static readonly Dict<string, long> SIZE = new([("s1", 1), ("u1", 1), ("s2", 2), ("u2", 2), ("s4", 4), ("u4", 4), ("s8", 8), ("u8", 8), ("P", 8), ("__m128", 16), ("__m128i", 16)]);
    public static readonly Rx CASTS = re.compile(@"^(?:\((?:P|[su]\d)\))*");
    public static readonly Rx FIELD = re.compile(@"^(v\d+)\.(?:m(\d+)_(\w+?)_(\d+)\.f|o(\d+))$");
    public static readonly Rx PLACE = re.compile(@"^\*\((\w+)\*\)(.*)$");
    public static readonly Rx ASSIGN = re.compile(@"^(?:auto )?(.+?) = (?!=)(.+);$");
    public static readonly Rx MOVUPS = re.compile(@"^_mm_storeu_ps\(\(float ?\*\)(.+), _mm_loadu_ps\(\(float const ?\*\)(.+)\)\);$");
    /// <summary>other statements between two pieces, at most</summary>
    public const long LOOK = 4;

    static readonly Rx NAME = re.compile(@"^&?\w+$"), GLOBAL = re.compile(@"^DAT_([0-9a-f]+)$");
    /// <summary>is e one operand: casts, then a name or one bracket</summary>
    // rcwhole.py:29
    public static bool whole(string e) {
        string x = e.Cut(CASTS.match(e)!.end());
        return NAME.Is(x) || x.StartsWith('(') && rcmem.close(x, 0) == x.Length - 1;
    }

    /// <summary>(address text, width) of a plain place in memory</summary>
    // rcwhole.py:35
    public static (string, long)? place(string e, rcmem.Ctx? ctx = null) {
        var m = GLOBAL.match(e);
        if (m is not null) return ctx is not null && ctx.gs.Get(m.g(1), 0) is long n and not 0 ? ("(s8)&" + e, n) : null;
        m = PLACE.match(e);
        if (m is not null) return SIZE.Has(m.g(1)) && whole(m.g(2)) ? (m.g(2), SIZE[m.g(1)]) : null;
        m = FIELD.match(e);
        if (m is not null && m[3] != "5")
            return ($"((s8)&{m[1]} + {(on(m[2]) ? m[2] : m[5])}i64)", on(m[4]) ? int64(m.g(4)) : ctx is not null ? ctx.wide!(m.g(1), int64(m.g(5))) : 1);
        return null;
    }

    static readonly Rx FLOWS = re.compile(@"^(return|goto|break|continue|L\d+:|\}|\{|do\b|for\b|while\b|if\b|switch|case|default)");
    // rcwhole.py:49
    public static bool simple(string ln) => ln.EndsWith(';') && !FLOWS.Is(ln);

    static readonly Rx READS = re.compile(@"(?<![\w.&])v\d+\b"), ISV = re.compile(@"^v\d+$");
    /// <summary>copies of one place to another: (stretch, load line, store line, source, target, width, kind); stores of values</summary>
    // rcwhole.py:53
    public static (Lst<(long st, long i, long j, string x, string y, long w, string k)>, rcmem.Ctx, Lst<(long st, long i, string y, long w)>) pieces(Src s) {
        var B = s.body; var @out = new Lst<(long, long, long, string, string, long, string)>(); var val = new Dict<string, (long i, (string x, long w) p)>(); var n = new Dict<string, long>(); long st = 0;
        var sets = new Lst<(long, long, string, long)>();
        var ctx = new rcmem.Ctx(s.head, B, s.decl);
        ctx.wide = (v, o) => member(s, v, o);
        foreach (string ln in B) foreach (string v in READS.findall(ln)) n[v] = n.Get(v, 0) + 1;
        foreach (var (i, ln) in enumerate(B)) {
            if (!simple(ln)) {
                (st, val) = (st + 1, new());
                continue;
            }
            var m = MOVUPS.match(ln);
            if (m is not null && whole(m.g(1)) && whole(m.g(2))) {
                @out.Add((st, i, i, m.g(2), m.g(1), 16, "u"));
                continue;
            }
            m = ASSIGN.match(ln);
            if (m is null) continue;
            string d = m.g(1), e = m.g(2).Cut(CASTS.match(m.g(2))!.end());
            var p = place(e, ctx);
            if (ISV.Is(d)) {
                if (p is not null && n[d] == 2) val[d] = (i, p.Value);
                continue;
            }
            var q = place(d, ctx);
            if (q is null) continue;
            var (y, w) = q.Value;
            if (!d.SplitBy("*")[0].Contains('f')) sets.Add((st, i, y, w));
            if (p is not null && p.Value.Item2 == w) @out.Add((st, i, i, p.Value.Item1, y, w, ""));
            else if (val.TryGet(e, out var l) && l.p.w == w) @out.Add((st, l.i, i, l.p.x, y, w, ""));
        }
        return (@out, ctx, sets);
    }

    /// <summary>does LoMBAssign cut a struct into pieces of these widths: name of the member type</summary>
    // rcwhole.py:88
    public static string? cuts(Lst<long> W) {
        if (W.Count < 2) return null;
        if (all(W, w => w == 4)) return W.Count > 2 ? "s4" : null;
        if (all(W, w => w == 8)) return "s8";
        if (all(W, w => w == 16)) return "__m128";
        long k = 0;
        while (k < W.Count && W[k] == 8) k++;
        var r = W.Cut(k);
        return r == sorted(set(r), reverse: true) && all(r, w => w is 4 or 2 or 1) ? "char" : null;
    }

    static readonly Rx MEMBERS = re.compile(@"(?<![\w&])(v\d+)\.(?:\w+\.)*?(?:m(\d+)_\w+?_(\d+)|o(\d+))\b");
    /// <summary>[(pieces of one struct copy, member type)]</summary>
    // rcwhole.py:105
    public static Lst<(Lst<Piece>, string)> groups(Src s) {
        var (P, ctx, sets) = pieces(s);
        var G = new Dict<(long, string, string, long, string), Lst<Piece>>();
        foreach (var (st, i, j, x, y, w, k) in P) {
            var (a, b) = (ctx.addr(x), ctx.addr(y));
            G.SetDefault((st, a.Item1, b.Item1, b.Item2 - a.Item2, k), []).Add((a.Item2, w, i, j, x, y));
        }
        var @out = new Lst<(Lst<Piece>, string)>();
        var used = new Dict<string, Set<long>>();
        foreach (string ln in s.body) {
            foreach (var (_, a, o, n) in rcmem.refs(ln, ctx)) if (a.StartsWith('L')) used.SetDefault(a, new Set<long>()).Update(range(o, o + n));
            foreach (var m in MEMBERS.finditer(ln)) {
                long o = int64(on(m[2]) ? m.g(2) : m.g(4));
                used.SetDefault("L" + m[1], new Set<long>()).Update(range(o, o + (on(m[3]) ? int64(m.g(3)) : 1)));
            }
        }
        foreach (var ((st, a, b, d, k), L0) in G.Items) {
            var L = L0;
            if (a.StartsWith('L') && k == "") {               // members of the local struct that never reached memory
                long n = span(s, a.Cut(1));
                foreach (var (t, i, y, w) in sets) {
                    var o = ctx.addr(y);
                    if (t == st && o.Item1 == b && 0 <= o.Item2 - d && o.Item2 - d < n && !(used.TryGet(a, out var U) && any(range(o.Item2 - d, o.Item2 - d + w), z => U.Has(z))))
                        L.Add((o.Item2 - d, w, i, i, "", y));
                }
            }
            L = sorted(L);
            Lst<Lst<Piece>> R = [[L[0]]];
            foreach (var p in L.Cut(1)) {
                var q = R[-1L][-1L];
                if (p.o == q.o + q.w && abs(p.j - q.j) <= LOOK + 1) R[-1L].Add(p);
                else R.Add([p]);
            }
            foreach (var r in R) {
                var C = new Lst<Lst<Piece>>();
                if (k == "u") {
                    if (r.Count > 3) foreach (long x in range(0, r.Count - 3, 4)) C.Add(r.Cut(x, x + 4));
                    if (a.StartsWith('L') || b.StartsWith('L')) foreach (var c in C) @out.Add((c, "s8"));
                    continue;
                }
                if (cuts(widths(r)) is not null) C.Add(r);
                Lst<Lst<Piece>> u = [[r[0]]];
                foreach (var p in r.Cut(1)) {
                    if (p.w == u[-1L][-1L].w) u[-1L].Add(p);
                    else u.Add([p]);
                }
                foreach (var c in u) {
                    if (c != r && cuts(widths(c)) is not null) C.Add(c);
                    foreach (long m in c[0].w == 4 && c.Count > 5 ? new[] { 3L, 4 } : c[0].w == 8 && c.Count > 3 ? [2, 3] : [])
                        if (mod(c.Count, m) == 0) foreach (long x in range(0, c.Count, m)) C.Add(c.Cut(x, x + m));
                }
                foreach (var c in C) @out.Add((c, cuts(widths(c))!));
            }
        }
        return @out;
    }
    static Lst<long> widths(Lst<Piece> c) => new(c.Select(p => p.w));

    /// <summary>size of the frame object v</summary>
    // rcwhole.py:165
    public static long span(Src s, string v) {
        var rx = re.compile($@"^// frame.*\b{v}:-?\d+:(\d+)");
        foreach (string ln in s.head) if (rx.search(ln) is M m) return int64(m.g(1));
        return 0;
    }

    static readonly Rx TAIL = re.compile(@"[+-] -?\d+i64\)$"), TAIL0 = re.compile(@"\+ \d+i64\)$");
    /// <summary>address of the copied struct</summary>
    // rcwhole.py:174
    public static string source(Lst<Piece> c) {
        var p = next(c.Where(p => p.x != ""));
        return p.o == c[0].o ? p.x : TAIL.sub($"+ {c[0].o}i64)", p.x);
    }
    /// <summary>stores of plain values alone are no copy</summary>
    static bool copied(Lst<Piece> c) => any(c, p => p.x != "");
    // rcwhole.py:180
    public static (string, string, Tup) key(Lst<Piece> c) => (source(c), c[0].y, new Tup(c.Select(p => (Val)p.w).ToArray()));

    /// <summary>the group with key k becomes one struct copy; how: at the last piece, at the first, or through a local object</summary>
    // rcwhole.py:184
    public static Alt one((string, string, Tup) k, string how) => s => {
        Lst<Piece>? c = null; string t = "";
        foreach (var g in groups(s))
            if (copied(g.Item1) && key(g.Item1) == k) {
                (c, t) = g;
                break;
            }
        if (c is null) return null;
        var B = s.body;
        var lines = new Set<long>(c.Select(p => p.i).Concat(c.Select(p => p.j)));
        long lo = min(lines), hi = max(lines);
        var other = range(lo, hi).Where(i => !lines.Has(i)).ToLst();
        var ctx = new rcmem.Ctx(s.head, B, s.decl);
        long n = sum(c, p => p.w);
        long w = t switch { "char" => 1, "s4" => 4, "s8" => 8, "__m128" => 16, _ => throw new KeyError(t) };
        string T = $"C{w}_{fdiv(n, w)}";
        string x = source(c), y = c[0].y;
        var mem = new Dict<long, Piece>(c.Where(p => p.x == "").Select(p => (p.i, p)));                      // stores of values: into the local struct
        var @new = new Dict<long, string>();
        if (how == "through") {
            long a = max(c.Select(p => p.i)), b = min(c.Select(p => p.j));
            if (mem.Count > 0 || a >= b || any(c, p => any(other, o => p.i < o && o < a && rcmem.clash(B[p.i], B[o], ctx))) ||
                any(c, p => any(other, o => b < o && o < p.j && rcmem.clash(B[p.j], B[o], ctx)))) return null;
            string v = s.@new();
            @new[a] = $"auto {v} = *({T}*){x};";
            @new[b] = $"*({T}*){y} = {v};";
        }
        else {
            long at = how == "late" ? hi : lo;
            foreach (long i in lines) foreach (long o in other) if (min(i, at) < o && o < max(i, at) && rcmem.clash(B[i], B[o], ctx)) return null;
            if (mem.Count > 0 && how != "late") return null;
            foreach (var (i, p) in mem.Items) {
                var e = ASSIGN.match(B[i])!;
                string m = p.w switch { 1 => "s1", 2 => "s2", 4 => "s4", 8 => "s8", 16 => "__m128", _ => throw new KeyError(str(p.w)) };
                @new[i] = $"*({m}*){TAIL0.sub($"+ {p.o}i64)", x)} = {e.g(2)};";
            }
            string z = $"*({T}*){y} = *({T}*){x};";
            @new[at] = @new.TryGet(at, out string? had) && had != "" ? had + "\n" + z : z;
        }
        var r = s.copy();
        r.body = new(enumerate(B).Where(p => @new.Has(p.i) || !lines.Has(p.i)).SelectMany(p => @new.Get(p.i, p.x).SplitBy("\n")));
        string d = $"struct {T} {{ {t} m[{fdiv(n, w)}]; }};";
        if (!r.head.Contains(d)) {
            long at = maxOr(range(r.head.Count).Where(i => r.head[i].StartsWith("typedef")), -1) + 1;
            r.head = [.. r.head.Cut(null, at), d, .. r.head.Cut(at)];
        }
        return r;
    };

    static readonly Rx CELLS = re.compile(@"(?<![\w&])(v\d+)\.(?:m(\d+)_\w+?_(\d+)\.f|o(\d+))"), LOCAL = re.compile(@"^\(\(s8\)&(v\d+) \+ (\d+)i64\)$");
    /// <summary>the text with the copies the frame proves: a member of a local struct is read wider than it was set, or read
    /// without having been set, only when the struct is copied whole</summary>
    // rcwhole.py:232
    public static Src certain(Src s) {
        foreach (long _ in range(8)) {
            var sets = new Dict<string, Set<(long, long)>>();
            foreach (string ln in s.body) {
                var m = ASSIGN.match(ln);
                foreach (var f in CELLS.finditer(ln)) {
                    if (!(m is not null && f.start() == 0 && m[1] == f.g())) continue;                   // (what is read is not asked for)
                    long w = on(f[3]) ? int64(f.g(3)) : 0;
                    if (w == 0) w = member(s, f.g(1), int64(f.g(4)));
                    sets.SetDefault(f.g(1), new Set<(long, long)>()).Add((int64(on(f[2]) ? f.g(2) : f.g(4)), w));
                }
            }
            Src? done = null;
            foreach (var (c, _) in groups(s)) {
                foreach (var p in c) {
                    var m = LOCAL.match(p.x);
                    if (m is null) continue;
                    string a = m.g(1); long o = int64(m.g(2));
                    var L = sets.TryGet(a, out var S) ? S.Where(q => q.Item1 < o + p.w && o < q.Item1 + q.Item2).ToList() : [];
                    if (L.Count > 0 ? all(L, q => q.Item2 >= p.w && q.Item1 <= o) : any(s.body, ln => ln.Takes(a))) continue;
                    var r = one(key(c), "late")(s);
                    if (r is not null && r.body != s.body) {
                        done = r;
                        break;
                    }
                }
                if (done is not null) break;
            }
            if (done is null) break;
            s = done;
        }
        return s;
    }

    /// <summary>the text with every run of neighbouring member copies as one struct copy, the longest runs first</summary>
    // rcwhole.py:264
    public static Src every(Src s, long least = 2) {
        foreach (long _ in range(12)) {
            bool hit = false;
            foreach (var (c, _) in sorted(groups(s), g => -g.Item1.Count)) {
                if (c.Count < least || any(c, p => p.x == "")) continue;
                var r = one(key(c), "late")(s);
                if (r is not null && r.body != s.body) {
                    (s, hit) = (r, true);
                    break;
                }
            }
            if (!hit) break;
        }
        return s;
    }

    static readonly Rx UNION = re.compile(@"^(?:struct \{ )?(U_v\d+)");
    /// <summary>width of the member o&lt;o> of the frame object v</summary>
    // rcwhole.py:279
    public static long member(Src s, string v, long o) {
        var rx = re.compile($@"\b{v};");
        string? d = s.decl.FirstOrDefault(d => rx.Has(d));
        var m = d is not null ? UNION.match(d.Strip()) : null;
        if (m is not null) {
            Rx name = re.compile($@"\b{m[1]} \{{(.*)"), at = re.compile($@"\b(\w+) o{o};");
            foreach (string ln in s.head) if (name.Has(ln) && at.search(ln) is M q) return SIZE.Get(q.g(1), 8);
        }
        return 8;
    }

    /// <summary>[(kind, name, function)]</summary>
    // rcwhole.py:290
    public static Lst<(string, string, Alt)> alternatives(Src s) {
        var M = new Lst<(string, string, Alt)>(); var had = new Set<(string, string, Tup)>();
        foreach (var (c, _) in groups(s)) {
            if (!copied(c)) continue;
            var k = key(c);
            if (had.Has(k)) continue;
            had.Add(k);
            var lines = new Set<long>(c.Select(p => p.i).Concat(c.Select(p => p.j)));
            bool gap = lines.Count <= max(lines) - min(lines);
            string nm = $"{k.Item2.Cut(null, 24)} <- {k.Item1.Cut(null, 24)} {"".Join(c.Select(p => p.w < 16 ? Py.x(p.w) : "x"))}";
            M.Add(("whole", "whole " + nm, one(k, "late")));
            if (gap) {
                M.Add(("whole", "whole early " + nm, one(k, "early")));
                if (any(c, p => p.i != p.j)) M.Add(("whole", "whole through " + nm, one(k, "through")));
            }
        }
        return M;
    }
}
