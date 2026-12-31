using System.Text.RegularExpressions;

/// <summary>The inliner undone from the program's own functions (chapter 04, rc_passes.md 99.8).
/// A function the compiler expanded often stands alone in the program too.  Its body, lifted by itself, is looked for as a run of lines in a big text: the same shapes, the same variables in the same places, one shift of the offsets per pointer.
/// The run becomes the call of a __forceinline function with that body.  Which arguments get a variable without a name is then the compiler's own decision: ExamineInlinee 100bb180 (a calculated value or a place in memory at its second reading, any value
/// whose leaf the body changes) and ActualsToFormals 10060930 (last argument first).  From the bytes alone: the library is a folder with the first texts of the program's small functions (RC_LIBRARY, `rc reach`) and an index of them (`rc rcuninl index FOLDER`).
/// Not verified in the code: that the source called this function at this place; a step of the search, not a rule</summary>
public static class rcuninl {
    static readonly string DIR = Environment.GetEnvironmentVariable("RC_LIBRARY") is { Length: > 0 } p ? p == "0" ? "" : rcpath.in_project(p) : rcpath.in_project("runs/library");
    static readonly int LEAST = int.TryParse(Environment.GetEnvironmentVariable("RC_UNINLLEAST"), out int le) ? le : 3; const int MOST = 40, SAME = 24;
    static readonly Regex ADDR = new(@"\(\(s8\)([av]\d+) \+ (-?\d+)i64\)|\*\(([\w ]+\*)\)\(s8\)([av]\d+)\b(?!\.)", RegexOptions.Compiled), VAR = new(@"\b([av]\d+)\b", RegexOptions.Compiled), VC = new(@"\bVC\d+\b", RegexOptions.Compiled);
    static readonly Regex DECL = new(@"^(?:__declspec\(align\(\d+\)\) )?(?:struct |union )?(\w+\*?) (\*?)(v\d+)((?:\[\d+\])*);$", RegexOptions.Compiled), SLOT = new(@"^struct (VC\d+) : VB<(\d+)> \{ (.*) \};", RegexOptions.Compiled);
    static readonly Regex NAME = new(@"\b((?:FUN|DAT|g)_[0-9a-f]+)", RegexOptions.Compiled), SIG = new(@"^extern ""C"" (?:__declspec\(\w+\) )*(.*?) rt_fn\((.*)\)", RegexOptions.Compiled), LEAVES = new(@"\breturn\b|\bgoto\b|^L\w+:|\brt_fn\(", RegexOptions.Compiled);

    /// <summary>a text with the shape of every line: addresses without offset, variables without name, virtual calls by their place in the table</summary>
    sealed class Body {
        public required Src s; public string[] shape = []; public (string v, long? k)[][] uses = []; public Dictionary<string, string> types = [], ext = [], slot = []; public List<(string t, string n)> par = []; public string ret = ""; public int n; public string? result;
        public static Body of(Src s) {
            var b = new Body { s = s }; foreach (string d in s.decl) if (DECL.Match(d) is { Success: true } m) b.types[m.Groups[3].Value] = m.Groups[1].Value + m.Groups[2].Value + m.Groups[4].Value;
            foreach (string h in s.head) { if (SLOT.Match(h) is { Success: true } m) b.slot[m.Groups[1].Value] = m.Groups[2].Value + "|" + m.Groups[3].Value; else if (h.StartsWith("extern \"C\"") && !h.Contains("rt_fn(") && NAME.Match(h) is { Success: true } q) b.ext[q.Value] = h; }
            if (SIG.Match(s.head[^1]) is { Success: true } g) { b.ret = g.Groups[1].Value; foreach (string x in g.Groups[2].Value.Split(", ")) if (x.LastIndexOf(' ') is > 0 and var i) b.par.Add((x[..i].Trim(), x[(i + 1)..])); }
            b.n = s.body.Count; b.shape = new string[b.n]; b.uses = new (string, long?)[b.n][]; for (int i = 0; i < b.n; i++) (b.shape[i], b.uses[i]) = b.shaped(s.body[i]); return b;
        }
        (string, (string, long?)[]) shaped(string l) {
            l = VC.Replace(l, m => "VC{" + slot.GetValueOrDefault(m.Value, "?" + m.Value) + "}"); var A = new List<(string, long?)>(); var P = new List<(string, long?)>();
            l = ADDR.Replace(l, m => { if (m.Groups[1].Success) { A.Add((m.Groups[1].Value, long.Parse(m.Groups[2].Value))); return "<@>"; } A.Add((m.Groups[4].Value, 0)); return $"*({m.Groups[3].Value})<@>"; });
            l = VAR.Replace(l, m => { P.Add((m.Value, null)); return "<v>"; }); return (l, [.. A, .. P]);
        }
    }
    static ulong line(string s) { ulong h = 14695981039346656037; foreach (char c in s) h = unchecked((h ^ c) * 1099511628211); return h; }
    static ulong next(ulong h, ulong l) => unchecked((System.Numerics.BitOperations.RotateLeft(h, 23) ^ l) * 11400714819323198485);

    // ------------------------------------------------------------------ the library
    static Dictionary<ulong, uint[]>? INDEX; static HashSet<int> LENGTHS = []; static readonly Dictionary<ulong, List<(string f, Body b)>> HAVE = [];
    /// <summary>a library function's body without its last return; null when it cannot stand for a run of lines</summary>
    static Body? entry(string file) {
        Body b; try { b = Body.of(new Src(read(file))); } catch (Exception) { return null; }
        if (b.ret == "") return null; if (b.n > 0 && b.s.body[^1].StartsWith("return")) { b.result = b.s.body[^1]; b.n--; } if (b.n == 0 || b.ret != "void" && b.result is null) return null;
        for (int i = 0; i < b.n; i++) if (LEAVES.IsMatch(b.s.body[i])) return null; if (b.types.Values.Any(t => t.StartsWith("U_")) || b.s.head.Any(h => h.StartsWith("union"))) return null; return b;
    }
    static bool ready() {
        if (INDEX is not null) return INDEX.Count > 0; INDEX = []; string f = DIR.Length > 0 ? System.IO.Path.Combine(DIR, "index.tsv") : ""; if (f == "" || !System.IO.File.Exists(f)) { if (DIR.Length > 0) Console.Error.WriteLine($"rcuninl: no library at {DIR} (RC_LIBRARY): bodies of inlined functions are not looked for"); return false; }
        foreach (string l in System.IO.File.ReadLines(f)) { var P = l.Split('\t'); INDEX[Convert.ToUInt64(P[0], 16)] = [.. P[2].Split(',').Select(a => (uint)(Convert.ToInt64(a, 16) - 0x140000000))]; LENGTHS.Add(int.Parse(P[1])); } return INDEX.Count > 0;
    }
    static List<(string f, Body b)> found(ulong h) {
        if (!INDEX!.TryGetValue(h, out var A)) return []; if (HAVE.TryGetValue(h, out var r)) return r; if (HAVE.Count > 4000) HAVE.Clear(); r = [];
        foreach (uint a in A.Take(SAME)) { string n = $"0x{0x140000000 + a:x}"; if (entry(System.IO.Path.Combine(DIR, n + ".cpp")) is { } b) r.Add((n, b)); } return HAVE[h] = r;
    }

    // ------------------------------------------------------------------ one place
    /// <summary>which variable of the text stands for which of the body, one to one, and the shift of the offsets per pointer</summary>
    static (Dictionary<string, string> M, Dictionary<string, long> D)? bind(Body L, Body T, int at) {
        var M = new Dictionary<string, string>(); var I = new Dictionary<string, string>(); var D = new Dictionary<string, long>();
        for (int q = 0; q < L.n; q++) {
            if (L.shape[q] != T.shape[at + q] || L.uses[q].Length != T.uses[at + q].Length) return null;
            for (int z = 0; z < L.uses[q].Length; z++) {
                var ((x, k), (y, j)) = (L.uses[q][z], T.uses[at + q][z]); if (M.TryGetValue(x, out var y0) ? y0 != y : I.ContainsKey(y)) return null; M[x] = y; I[y] = x;
                if (k is { } a && j is { } b) { if (D.TryGetValue(x, out long d) && d != b - a) return null; D[x] = b - a; }
            }
        }
        return (M, D);
    }
    static bool uses(string t, string v) => Regex.IsMatch(t, $@"\b{v}\b");
    sealed record Place(int at, string f, Body L, string[] args, string? res);
    static Place? place(Body T, int at, string f, Body L) {
        if (L.n >= T.n || bind(L, T, at) is not var (M, D)) return null; var P = L.par.Select(p => p.n).ToHashSet(); string core = string.Join("\n", L.s.body.Take(L.n)), rest = string.Join("\n", T.s.body.Take(at).Concat(T.s.body.Skip(at + L.n)));
        bool set(string x) => Regex.IsMatch(core, $@"\b{x}\+\+|(?<!\))\b{x} = ");                    // (`*(s8*)(s8)a0 = ..` stores through it)
        foreach (var (_, n) in L.par) if (!M.ContainsKey(n) && L.result is { } r && uses(r, n) && r != $"return (s8){n};") return null;
        foreach (var (n, k) in D) if (k != 0 && (!P.Contains(n) || set(n) || uses(ADDR.Replace(core, ""), n))) return null;
        string? res = null; if (L.result is { } e && Regex.Match(e, @"^return (?:\(\w+\*?\))?(v\d+);$") is { Success: true } m && M.TryGetValue(m.Groups[1].Value, out var y0)) res = m.Groups[1].Value; else if (L.result is { } e1 && Regex.IsMatch(e1, @"FUN_|->|_Interlocked|_mm_")) return null;
        foreach (var (x, y) in M) {
            if (P.Contains(x) ? set(x) && uses(rest, y) : x != res && uses(rest, y)) return null;                                     // what the body changes must not be asked for outside
            if (T.types.TryGetValue(y, out var ty) && (L.types.TryGetValue(x, out var tx) ? tx : L.par.FirstOrDefault(p => p.n == x).t) is { } t0 && !same(t0, ty)) return null;
            if (T.types.TryGetValue(y, out var t) && (t.StartsWith("U_") || P.Contains(x) && t.Contains('['))) return null;
        }
        foreach (var (n, d) in L.ext) if (T.ext.TryGetValue(n, out var o) && o.Split(';')[0] != d.Split(';')[0]) return null;
        return new(at, f, L, [.. L.par.Select(p => !M.TryGetValue(p.n, out var y) ? "0" : D.GetValueOrDefault(p.n) is not 0 and var k ? $"({p.t})((s8){y} + {k}i64)" : p.t.StartsWith('P') ? $"({p.t})(s8){y}" : $"({p.t}){y}")], res is null ? null : M[res]);
    }
    /// <summary>may a variable of this type stand for one of that type without a conversion that changes the value or how it is compared?</summary>
    static bool same(string a, string b) { static bool ptr(string t) => t.StartsWith('P') || t.EndsWith('*'); if (a == b || ptr(a) && ptr(b)) return true; long n(string t) => ptr(t) ? 8 : rctype.SIZE.Has(t) ? rctype.SIZE[t] : 0; return (ptr(a) || ptr(b)) && n(a) == 8 && n(b) == 8; }
    static readonly bool SAY = Environment.GetEnvironmentVariable("RC_UNINLSAY") == "1";
    /// <summary>where a body's objects begin: the smallest offsets it uses, summed over its pointers.  Several functions have the same lines at different offsets of a larger object; the one that begins lowest is the function of the object itself</summary>
    static long first(Body b) => b.uses.Take(b.n).SelectMany(u => u).Where(u => u.k is not null).GroupBy(u => u.v).Sum(g => Math.Abs(g.Min(u => u.k!.Value)));
    /// <summary>the places of a text, the longest bodies first, none over another</summary>
    static List<Place> places(Body T) {
        var R = new List<Place>(); if (!ready()) return R; var L = T.shape.Select(line).ToArray(); var used = new bool[T.n]; var C = new List<(int w, int i, ulong h)>();
        for (int i = 0; i < T.n; i++) { ulong h = 0; for (int w = 1; w <= MOST && i + w <= T.n; w++) { h = next(h, L[i + w - 1]); if (w >= LEAST && LENGTHS.Contains(w) && INDEX!.ContainsKey(h)) C.Add((w, i, h)); } }
        foreach (var (w, i, h) in C.OrderByDescending(c => c.w).ThenBy(c => c.i)) {
            if (used.AsSpan(i, w).Contains(true)) continue; if (SAY) print($"line {i}, {w} lines: {T.s.body[i]} | {string.Join(", ", found(h).Select(q => q.f + (place(T, i, q.f, q.b) is null ? " no" : " yes") + " " + first(q.b)))}");
            if (found(h).Where(q => q.b.n == w).OrderBy(q => first(q.b)).Select(q => place(T, i, q.f, q.b)).FirstOrDefault(p => p is not null) is { } p) { R.Add(p); used.AsSpan(i, w).Fill(true); }
        }
        return [.. R.OrderBy(p => p.at)];
    }
    /// <summary>the text with these places written as calls</summary>
    static Src written(Body T, List<Place> C) {
        var s = T.s.copy(); var head = T.s.head.ToList(); string sig = head[^1]; head.RemoveAt(head.Count - 1); var names = new Dictionary<string, string>(); var ext = new HashSet<string>(T.ext.Keys); var fns = new List<string>(); var body = new List<string>(); int at = 0, no = head.Count(h => h.StartsWith("static __forceinline"));
        foreach (var c in C) {
            if (!names.TryGetValue(c.f, out var n)) {
                n = names[c.f] = $"inl_{no + names.Count}"; string own(string l) => VC.Replace(l, m => c.L.slot.ContainsKey(m.Value) ? m.Value + "_" + n : m.Value);
                foreach (string l in c.L.s.head.SkipLast(1)) {
                    if (SLOT.IsMatch(l)) fns.Add(own(l)); else if (l.StartsWith("extern \"C\"") && NAME.Match(l) is { Success: true } q) { if (ext.Add(q.Value)) fns.Add(l); }
                    else if (l.StartsWith("#include") && !head.Contains(l)) head.Insert(0, l); else if (l.StartsWith("template<int N>") && !head.Contains(l)) head.Insert(head.FindIndex(x => x.StartsWith("typedef float")) + 1, l);
                }
                fns.Add($"static __forceinline {c.L.ret} {n}({string.Join(", ", c.L.par.Select(p => p.t + " " + p.n))})"); fns.Add("{"); fns.AddRange(c.L.s.decl.Select(d => "    " + d)); fns.AddRange(c.L.s.body.Select(l => "    " + own(l))); fns.Add("}");
            }
            body.AddRange(T.s.body.Skip(at).Take(c.at - at)); string call = $"{n}({string.Join(", ", c.args)});"; body.Add(c.res is null ? call : $"{c.res} = ({T.types.GetValueOrDefault(c.res, "s8")}){call}"); at = c.at + c.L.n;
        }
        body.AddRange(T.s.body.Skip(at)); string all = string.Join("\n", body); s.head = new([.. head, .. fns, sig]); s.body = new(body); s.decl = new(T.s.decl.Where(d => DECL.Match(d) is not { Success: true } m || uses(all, m.Groups[3].Value))); return s;
    }
    /// <summary>steps of the search: all places together, and each one alone</summary>
    public static IEnumerable<(string, Alt)> steps(Src s) {
        if (!ready()) yield break; var C = places(Body.of(s)); if (C.Count == 0) yield break; if (C.Count > 1) yield return ("bodies, all", x => { var T = Body.of(x); var P = places(T); return P.Count == 0 ? null : written(T, P); });
        foreach (var g in C.GroupBy(c => c.f)) for (int k = 0; k < g.Count(); k++) { string f = g.Key; int nth = k; yield return ($"body {f} {k}", x => { var T = Body.of(x); var P = places(T).Where(q => q.f == f).Skip(nth).Take(1).ToList(); return P.Count == 0 ? null : written(T, P); }); }
    }
    /// <summary>the text with every place written as a call; null: none</summary>
    public static string? all(string text) { if (!ready()) return null; var T = Body.of(new Src(text)); var P = places(T); return P.Count == 0 ? null : written(T, P).text(); }

    /// <summary>rcuninl index FOLDER: the index of a library folder.  rcuninl texts FOLDER OUT: every text of a folder with all places written as calls; only the ones that change are written</summary>
    public static void main(Lst<string> argv) {
        if (argv[0] == "index") {
            string d = rcpath.in_project(argv[1]); var X = new System.Collections.Concurrent.ConcurrentDictionary<ulong, (int n, List<long> a)>(); int n = 0;
            System.Threading.Tasks.Parallel.ForEach(System.IO.Directory.EnumerateFiles(d, "0x*.cpp"), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, f => {
                if (entry(f) is not { } b || b.n < LEAST || b.n > MOST) return; System.Threading.Interlocked.Increment(ref n); ulong h = 0; for (int i = 0; i < b.n; i++) h = next(h, line(b.shape[i]));
                var e = X.GetOrAdd(h, _ => (b.n, [])); lock (e.a) e.a.Add(Convert.ToInt64(System.IO.Path.GetFileNameWithoutExtension(f)[2..], 16));
            });
            using var w = new System.IO.StreamWriter(System.IO.Path.Combine(d, "index.tsv")) { NewLine = "\n" }; foreach (var (h, e) in X.OrderBy(q => q.Key)) w.WriteLine($"{h:x16}\t{e.n}\t{string.Join(",", e.a.Order().Take(24).Select(a => a.ToString("x")))}"); print($"{n} bodies, {X.Count} different"); return;
        }
        string to = rcpath.in_project(argv[2]); System.IO.Directory.CreateDirectory(to); int c = 0, q = 0; foreach (string f in System.IO.Directory.GetFiles(rcpath.in_project(argv[1]), "0x*.cpp")) { q++; if (all(read(f)) is { } t) { c++; System.IO.File.WriteAllText(System.IO.Path.Combine(to, System.IO.Path.GetFileName(f)), t); } } print($"{q} texts, {c} with bodies of the library");
    }
}
