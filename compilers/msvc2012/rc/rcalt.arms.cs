/// <summary>One object for each arm.  `const T& x = c ? T(..) : *q` (and every `?:` of class type) makes a temporary in each arm and goes on with the ADDRESS of the one it made; what follows reads through that pointer.
/// With one object in both arms, or a pointer that has one value, the optimizer puts the object itself in place of the pointer, and the bytes read the frame directly; with two objects it cannot.  StackPack gives the two one place in the frame, and FgTryTailMerge 100b6d60 joins the
/// ends of the arms, the `lea` with them, so the bytes look like one object whose address is taken for nothing: `lea r, [frame]; mov .., [r]`.
/// The step: X filled in both arms of an `if` (and in the lines right behind it) -> a variable of its own in each arm, a pointer to it, and the reads behind the arms go through the pointer.
/// Seen on probes (one object: read directly; two objects: through the pointer; the constructor form and the statement form give the same code); the one-valued pointer is folded by GoptCopyPropagation 1005aca0, step 2).
/// Where the bytes prove it (Lift.mergedplaces) the first text has the form at once (`merged`); elsewhere it is a step of the search</summary>
public static partial class rcalt {
    static readonly Rx OBJDECL = re.compile(@"^((?:struct |union )?[A-Z]\w*) (v\d+);$");
    /// <summary>[(kind, name, step)]: every `if` whose arms both write to one object</summary>
    public static Lst<(string, string, Alt)> armobjects(Src s) {
        var M = new Lst<(string, string, Alt)>(); if (env("RC_ARMOBJ") == "0") return M; foreach (string d in s.decl) if (OBJDECL.match(d) is M m && m.g(1) != "P") {
            string x = m.g(2); int n = armed(tree(s), x).Count; for (int k = 0; k < n; k++) { int k0 = k; M.Add(("arms", $"arms {x} {k}", q => twoobjects(q, x, k0))); }
        }
        return M;
    }
    static bool writes(string l, string x) => l.StartsWith(x + ".") && l.Contains(" = ") || l.StartsWith(x + " = ") || l.Contains(", " + x + ".") && l.Contains(" = ");
    static bool takes(string l, string x) => re.compile($@"\b{x}\b").Has(l);
    static bool anyline(IEnumerable<Nd> L, Func<string, bool> f) => L.Any(n => f(n.h) || !n.line && (anyline(n.b!, f) || n.e is not null && anyline(n.e, f)));
    /// <summary>(list, index) of every `if` with an `else` whose arms both write to x</summary>
    static List<(Lst<Nd> L, int i)> armed(Lst<Nd> T, string x) {
        var R = new List<(Lst<Nd>, int)>(); void go(Lst<Nd> L) { for (int i = 0; i < L.Count; i++) { var n = L[i]; if (n.line) continue; if (n.e is not null && n.h.StartsWith("if ") && anyline(n.b!, l => writes(l, x)) && anyline(n.e, l => writes(l, x))) R.Add((L, i)); go(n.b!); if (n.e is not null) go(n.e); } } go(T); return R;
    }
    static Nd renamed(Nd n, Func<string, string> f) => n.line ? new Nd(f(n.h)) : new Nd(f(n.h), new(n.b!.Select(q => renamed(q, f))), n.e is null ? null : new(n.e.Select(q => renamed(q, f))), n.z!);
    static readonly Rx ANYDECL = re.compile(@"^((?:struct |union )?\w+) (v\d+);$");
    /// <summary>every field of x that is read behind the arms: written in both of them or in their joined end, or nowhere else in the text.  A field set in front of the `if` would be read from an object that never got it</summary>
    static bool both(Lst<Nd> T, Nd n, IEnumerable<Nd> joined, IEnumerable<Nd> reads, string x) {
        HashSet<string> put(IEnumerable<Nd> B) { var W = new HashSet<string>(); foreach (var q in B) if (q.line) { if (re.compile($@"&{x}\b(?!\.)").Has(q.h) || q.h.StartsWith(x + " = ")) W.Add("*"); foreach (var m in re.findall($@"\b{x}\.(m\w+)(?:\.\w+)* = (?!=)", q.h)) W.Add(m); } else if (q.e is { Count: > 0 } && q.h.StartsWith("if ")) { var (a, b) = (put(q.b!), put(q.e)); W.UnionWith(a.Contains("*") ? b : b.Contains("*") ? a : a.Intersect(b)); if (a.Contains("*") && b.Contains("*")) W.Add("*"); } return W; }
        var (A, B2, J) = (put(n.b!), put(n.e!), put(joined)); bool sure(string f) => J.Contains(f) || J.Contains("*") || (A.Contains(f) || A.Contains("*")) && (B2.Contains(f) || B2.Contains("*"));
        var own = new HashSet<Nd>(joined.Append(n), ReferenceEqualityComparer.Instance); var W2 = new HashSet<string>(); void other(IEnumerable<Nd> N) { foreach (var q in N) { if (own.Contains(q)) continue; foreach (var l in q.line ? [q.h] : new[] { q.h, q.z ?? "" }) { if (re.compile($@"&{x}\b(?!\.)").Has(l) || l.StartsWith(x + " = ")) W2.Add("*"); foreach (var m in re.findall($@"\b{x}\.(m\w+)(?:\.\w+)* = (?!=)", l)) W2.Add(m); } if (!q.line) { other(q.b!); if (q.e is not null) other(q.e); } } } other(T); if (W2.Count == 0) return true;
        var R = new HashSet<string>(); void read(IEnumerable<Nd> N) { foreach (var q in N) { foreach (var l in q.line ? [q.h] : new[] { q.h, q.z ?? "" }) { foreach (var m in re.findall($@"\b{x}\.(m\w+)", l)) R.Add(m); if (re.compile($@"\b{x}\b(?!\.)").Has(l)) R.Add("*"); } if (!q.line) { read(q.b!); if (q.e is not null) read(q.e); } } } read(reads);
        return R.All(f => sure(f) || f != "*" && !W2.Contains(f) && !W2.Contains("*"));
    }
    static Src? twoobjects(Src s, string x, int k, bool any = false) {
        var T = tree(s); var A = armed(T, x); if (k >= A.Count) return null; var (L, i) = A[k]; var n = L[i]; if (s.decl.Select(d => (any ? ANYDECL : OBJDECL).match(d)).FirstOrDefault(q => q is not null && q.g(2) == x) is not { } dm || dm.g(1) == "P") return null; string type = dm.g(1);
        long nv = maxOr(re.findall(@"\bv(\d+)\b", "\n".Join(s.body) + "\n" + "\n".Join(s.decl)).Select(q => int64(q)), 0); string a = $"v{nv + 1}", b = $"v{nv + 2}", p = $"v{nv + 3}"; var word = re.compile($@"\b{x}\b");
        // the lines behind the arms that still fill the object belong to both (the joined end): everything up to the last line that writes it before the first one that reads it
        int tail = i; for (int j = i + 1; j < L.Count && j <= i + 8; j++) { if (!L[j].line || L[j].h.StartsWith("goto ") || L[j].h.StartsWith("return") || LABLINE.Is(L[j].h)) break; if (writes(L[j].h, x) && !takes(L[j].h.Cut(L[j].h.IndexOf(" = ")), x)) tail = j; else if (takes(L[j].h, x)) break; }
        // the reads: up to the next line that fills the object again
        int end = tail; for (int j = tail + 1; j < L.Count; j++) { if (L[j].line ? writes(L[j].h, x) : anyline([L[j]], l => writes(l, x))) break; if (anyline([L[j]], l => takes(l, x))) end = j; } if (end == tail) return null;
        if (!both(T, n, L.Skip(i + 1).Take(tail - i), L.Skip(tail + 1).Take(end - tail), x)) return null;
        var behind = new Lst<Nd>(L.Skip(i + 1).Take(tail - i)); Lst<Nd> arm(Lst<Nd> B, string v) => [.. B.Concat(behind).Select(q => renamed(q, l => word.sub(v, l))), new Nd($"{p} = &{v};")];
        string through(string l) => word.sub($"(*{p})", re.compile($@"\b{x}\.").sub(p + "->", re.compile($@"&{x}\b(?!\.)").sub(p, l)));
        var N = new Nd(n.h, arm(n.b!, a), arm(n.e!, b), n.z!); var W = new Lst<Nd>(L.Take(i)) { N }; for (int j = tail + 1; j < L.Count; j++) W.Add(j <= end ? renamed(L[j], through) : L[j]); L.Clear(); L.AddRange(W);
        var r = s.copy(); r.body = lines(T);
        // a variable the text uses for several objects is a union of all their fields: the arms' objects get the fields they use
        if (type.StartsWith("U_") && s.head.FindIndex(q => q.StartsWith($"union {type} {{")) is var hi and >= 0) {
            string all = "\n".Join(r.body); var F = re.findall($@"\b(?:{a}\.|{b}\.|{p}->)(m\w+)", all).ToSet(); var K = new Lst<string>(); foreach (var q in re.finditer(@"struct \{[^{}]*\} (m\w+);", s.head[hi])) if (F.Has(q.g(1))) K.Add(q.g(0));
            if (K.Count > 0 && K.Count == F.Count && !re.compile($@"\b(?:{a}|{b})\b(?!\.)").Has(re.compile($@"{p} = &(?:{a}|{b});").sub("", all))) { string own = $"U_{a}"; r.head = s.head.Copy(); r.head.Insert(hi + 1, $"union {own} {{ {" ".Join(K)} }};"); type = own; }
        }
        r.decl = used([.. s.decl, $"{type} {a};", $"{type} {b};", $"{type}* {p};"], r.body); return r;
    }
    /// <summary>the text with a pointer to one object per arm for every place of the frame the bytes read through its address (Lift.mergedplaces): the object is cut out of a larger one first when it lies inside</summary>
    public static Src merged(Src s, IEnumerable<long> at) {
        foreach (long off in at) {
            if (holder(s, off) is not { } h) continue; string x = h.v;
            if (off > h.off) { if (cutobject(s, x, off - h.off, true) is not { } c || holder(c, off) is not { } w) continue; s = c; x = w.v; }
            for (int n = 0; n < 8; n++) { Src? r = null; int m = armed(tree(s), x).Count; for (int k = 0; k < m && r is null; k++) r = twoobjects(s, x, k, true); if (r is null) break; s = r; }
        }
        return s;
    }
    static (string v, long off)? holder(Src s, long off) { foreach (var (v, o, size) in places(s)) if (o <= off && off < o + size) return (v, o); return null; }
    /// <summary>arms FILE.cpp: the texts the step makes</summary>
    public static void armsof(string file) { var s = new Src(read(file)); foreach (var (_, n, f) in armobjects(s) + indexes(s) + objectsteps(s)) { var r = f(s); print("=====", n); if (r is not null) System.IO.File.WriteAllText(file.Replace(".cpp", $"_{n.Replace(' ', '_').Replace(",", "")}.cpp"), r.text()); } }
}
