/// <summary>rctriple: small float vectors in a printed text.  Three loose floats that are calculated alike from neighbouring places (offsets +0, +4, +8 of the same bases) were the members of one object.
///
/// GoptSingleUseCopyProp 1010c770 never moves a definition that sets its variable only in part: a member keeps its place and is copied where it is read, a loose value is folded into its reader.
/// The members are candidates of one aggregate for the allocator (NColPrioritizeCandidates 10184d70)</summary>
public static partial class rctriple {
    /// <summary>a float read: the text of its base, its offset, where it stands</summary>
    record struct Leaf(string b, long k, int at, int n);

    static Rx word(string v) => re.compile($@"\b{v}\b");
    static readonly Rx DEFN = re.compile(@"^(v\d+) = (.+);$"), LOOSE = re.compile(@"(?<!&)\bv\d+\b(?!\.)"), DISP = re.compile(@"^\(\((s8)\)(.+) \+ (-?\d+)i64\)$");

    /// <summary>end of the bracket that opens at i</summary>
    static int close(string t, int i) {
        int d = 0;
        for (; i < t.Length; i++) { if (t[i] == '(') d++; else if (t[i] == ')' && --d == 0) return i; }
        return t.Length - 1;
    }

    /// <summary>shape of an expression with a hole for every float that is read from a place; T: variables that are members already</summary>
    static (string shape, Lst<Leaf> L) parts(string e, Dict<string, (string V, long k)> T) {
        var L = new Lst<Leaf>(); var b = new System.Text.StringBuilder(); int i = 0; const string F4 = "*(f4*)";
        while (i < e.Length) {
            if (string.CompareOrdinal(e, i, F4, 0, F4.Length) == 0) {
                int j = i + F4.Length; string x;
                if (j < e.Length && e[j] == '(' && string.CompareOrdinal(e, j, "(s8)", 0, 4) != 0) { int c = close(e, j); x = e[j..(c + 1)]; j = c + 1; }
                else { int c = j; if (string.CompareOrdinal(e, j, "(s8)", 0, 4) == 0) c += 4; int s = c; while (c < e.Length && (char.IsLetterOrDigit(e[c]) || e[c] is '_' or '&' or '.')) c++; x = e[j..c]; j = c; }
                var m = DISP.match(x);
                string bs = m is not null ? "(s8)" + m.g(2) : x.StartsWith("((s8)") && x.EndsWith(")") ? x[1..^1] : x;
                L.Add(new(bs, m is not null ? int64(m.g(3)) : 0, i, j - i)); b.Append('#'); i = j; continue;
            }
            if (e[i] == 'v' && (i == 0 || !char.IsLetterOrDigit(e[i - 1]) && e[i - 1] is not ('_' or '&' or '.'))) {
                int j = i + 1; while (j < e.Length && char.IsDigit(e[j])) j++;
                if (j > i + 1 && (j == e.Length || !char.IsLetterOrDigit(e[j]) && e[j] != '_')) {
                    string v = e[i..j];
                    if (j + 2 < e.Length && e[j] == '.' && e[j + 1] == 'o' && char.IsDigit(e[j + 2])) {
                        int q = j + 2; while (q < e.Length && char.IsDigit(e[q])) q++;
                        if (q == e.Length || e[q] != '.') { L.Add(new(v, int64(e[(j + 2)..q]), i, q - i)); b.Append('#'); i = q; continue; }
                    }
                    else if (T.TryGet(v, out var w)) { L.Add(new(w.V, w.k, i, j - i)); b.Append('#'); i = j; continue; }
                }
                b.Append(e, i, j - i); i = j; continue;
            }
            if (e[i] == 'D' && string.CompareOrdinal(e, i, "DAT_1", 0, 5) == 0 && (i == 0 || e[i - 1] is not '&' && !char.IsLetterOrDigit(e[i - 1]))) {
                int j = i + 4; while (j < e.Length && char.IsAsciiHexDigitLower(e[j]) | (j < e.Length && char.IsDigit(e[j]))) j++;
                if (j == e.Length || e[j] is not ('[' or '_' or '.')) { L.Add(new("DAT", int64(e[(i + 4)..j], 16), i, j - i)); b.Append('#'); i = j; continue; }
            }
            b.Append(e[i++]);
        }
        return (b.ToString(), L);
    }

    /// <summary>q stands k bytes behind p in every place that moves; at least one does</summary>
    static bool behind(Lst<Leaf> p, Lst<Leaf> q, long k) {
        if (p.Count != q.Count) return false;
        bool moved = false;
        for (int i = 0; i < p.Count; i++) {
            if (p[i].b != q[i].b) return false;
            long d = q[i].k - p[i].k;
            if (d == k) moved = true; else if (d != 0) return false;
        }
        return moved;
    }

    static bool edge(string x) => x.EndsWith("{") || x.StartsWith("}") || x.StartsWith("goto ") || x.EndsWith(":") || x.StartsWith("return") || x.StartsWith("if ") || x.StartsWith("while ") || x.StartsWith("do ") || x == "break;" || x == "continue;";

    /// <summary>how: "m" the members are set where the values were calculated, "b" the values are calculated first and the object is built behind the last of them (arguments of a constructor); "c" also plain copies</summary>
    public static rcread.Src objects(rcread.Src s, string how) {
        var floats = set(s.decl.Where(x => x.StartsWith("f4 ") && x.EndsWith(";")).Select(x => x.Cut(3, -1)));
        if (floats.Count < 3) return s;
        var defs = new Dict<string, long>(); var bad = new HashSet<string>();
        for (int i = 0; i < s.body.Count; i++) {
            if (DEFN.match(s.body[i]) is { } m && floats.Has(m.g(1))) { if (defs.Has(m.g(1))) bad.Add(m.g(1)); defs[m.g(1)] = i; }
            foreach (var a in re.finditer(@"&(v\d+)\b", s.body[i])) bad.Add(a.g(1));
        }
        var T = new Dict<string, (string V, long k)>(); var O = new Lst<(string V, long[] at, string[] v)>(); var o = s.copy();
        for (int i = 0; i < s.body.Count;) {
            if (edge(s.body[i])) { i++; continue; }
            int j = i; while (j < s.body.Count && !edge(s.body[j])) j++;
            var C = new Lst<(string v, int at, string shape, Lst<Leaf> L)>();
            for (int k = i; k < j; k++) if (DEFN.match(s.body[k]) is { } m && floats.Has(m.g(1)) && !bad.Contains(m.g(1))) { var (sh, L) = parts(m.g(2), T); if (L.Count > 0 && (sh != "#" || how.Contains('c'))) C.Add((m.g(1), k, sh, L)); }
            bool more = true;
            while (more) {
                more = false;
                foreach (var a in C) {
                    if (T.Has(a.v)) continue;
                    var y = C.Where(q => !T.Has(q.v) && q.v != a.v && q.shape == a.shape && behind(a.L, q.L, 4)).ToLst(); if (y.Count == 0) continue;
                    var z = C.Where(q => !T.Has(q.v) && q.v != a.v && q.shape == a.shape && behind(a.L, q.L, 8)).ToLst(); if (z.Count == 0) continue;
                    var (Y, Z) = (y.MinBy(q => Math.Abs(q.at - a.at)), z.MinBy(q => Math.Abs(q.at - a.at)));
                    string V = o.@new(); O.Add((V, [a.at, Y.at, Z.at], [a.v, Y.v, Z.v]));
                    o.decl.Add($"struct {{ f4 o0, o4, o8; }} {V};");
                    (T[a.v], T[Y.v], T[Z.v]) = ((V, 0), (V, 4), (V, 8)); more = true;
                    // the shapes behind it change: its members are places now
                    C = new(C.Select(q => { var (sh, L) = parts(DEFN.match(s.body[q.at])!.g(2), T); return (q.v, q.at, sh, L); }));
                    break;
                }
            }
            i = j;
        }
        if (O.Count == 0) return s;
        var last = new Dict<long, Lst<string>>(); var keep = new HashSet<string>(); var from = new Dict<string, long>();
        if (how.Contains('b'))
            foreach (var (V, at, v) in O) {
                long e = at.Max(), f = at.Min(); bool early = false;
                for (long k = f; k <= e; k++) if (!at.Contains(k) && v.Any(w => word(w).search(s.body[k]) is not null)) early = true;
                if (early) continue;
                last[e] = [$"{V}.o0 = {v[0]};", $"{V}.o4 = {v[1]};", $"{V}.o8 = {v[2]};"];
                foreach (string w in v) { keep.Add(w); from[w] = e; }
            }
        var B = new Lst<string>();
        for (int k = 0; k < s.body.Count; k++) {
            B.Add(LOOSE.sub(m => T.TryGet(m.g(0), out var w) && !(from.TryGet(m.g(0), out long e) && k <= e) ? $"{w.V}.o{w.k}" : m.g(0), s.body[k]));
            if (last.TryGet(k, out var X)) B.AddRange(X);
        }
        o.body = B; o.decl = new(o.decl.Where(x => !(x.StartsWith("f4 ") && T.Has(x.Cut(3, -1)) && !keep.Contains(x.Cut(3, -1)))));
        return o;
    }
}
