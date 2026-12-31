using System; using System.Linq; using System.Collections.Generic; using Rgx = System.Text.RegularExpressions.Regex;

/// <summary>One object of the text that was several in the source.  StackPack::ColorStackElements 100e1b40 gives an object the place of another one when the two never conflict (StackPack 10052ec0, conflicts block by block) and the place is at least half as large; both then start at its first byte.
/// The lifter sees one place and writes one object.  That is more than a name: when one of them has its address taken, the optimizer takes every field of the one object for changed by a call, keeps them in memory, and the values get other numbers.
/// Steps: the object is another one from a line on, or inside a block, where it is filled before it is read (`fresh`); or two objects side by side, cut where an address of its own is taken (nothing in the bytes says that two neighbours are one object)</summary>
public static partial class rcalt {
    sealed record Field(string name, long at, long size, string type);
    static readonly Rgx UNIONDECL = new(@"^union (U_\w+) \{ (.*?)(?:char all\[(\d+)\]; )?\};$"), UNIONPART = new(@"struct \{ (?:char p\[(\d+)\]; )?((?:__declspec\(align\(\d+\)\) )?\w+) f; \} (m(\d+)_(\d+)_(\d+));");
    static (List<Field> F, long all)? layout(Src s, string type) {
        foreach (var h in s.head) if (h.StartsWith("union " + type + " {") && UNIONDECL.Match(h.Trim()) is { Success: true } m) return (UNIONPART.Matches(m.Groups[2].Value).Select(q => new Field(q.Groups[3].Value, long.Parse(q.Groups[4].Value), long.Parse(q.Groups[6].Value), q.Groups[2].Value)).ToList(), m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0); return null;
    }
    /// <summary>the uses of an object in a line, in order: field, offset, is it written, is its address taken</summary>
    static IEnumerable<(long at, long size, bool set, bool addr)> uses(string l, string v) {
        foreach (System.Text.RegularExpressions.Match m in Rgx.Matches(l, $@"(&?)\b{v}\b(?:\.m(\d+)_\d+_(\d+)(?:\.f)?)?( = (?!=))?")) { bool whole = !m.Groups[2].Success; yield return (whole ? 0 : long.Parse(m.Groups[2].Value), whole ? 1 << 20 : Math.Max(1, long.Parse(m.Groups[3].Value)), m.Groups[4].Success, m.Groups[1].Value == "&" || !whole && m.Groups[3].Value == "0"); }
    }
    /// <summary>is every read of the object in these statements behind a write of that field, or behind the place where its address went to a function that fills it?  An assignment reads its right side first</summary>
    static bool fresh(IEnumerable<Nd> L, string v) {
        var W = new List<(long from, long to)>(); bool ok = true, any = false; void line(string h) {
            if (!ok || !named(h, v)) return; any = true; var U = uses(h, v).ToList(); foreach (var u in U.Where(u => !u.set)) { if (u.addr) { W.Add((u.at, 1 << 20)); continue; } if (!W.Any(w => w.from <= u.at && u.at + u.size <= w.to) && !covered(u.at, u.at + u.size)) { ok = false; return; } } foreach (var u in U.Where(u => u.set)) W.Add((u.at, u.at + u.size));
        }
        bool covered(long a, long b) { long p = a; while (p < b) { var w = W.Where(w => w.from <= p && w.to > p).OrderByDescending(w => w.to).FirstOrDefault(); if (w.to <= p) return false; p = w.to; } return true; }
        // behind an `if` only what both ways have written is there (a way that leaves does not count); a loop that tests at its head may not run at all
        static bool leaves(Lst<Nd> B) => B.Count > 0 && B[^1] is { line: true, h: var h } && (h.StartsWith("return") || h.StartsWith("goto ") || h is "break;" or "continue;");
        void go(IEnumerable<Nd> N) { foreach (var n in N) { if (!ok) return; if (n.h != "do {") line(n.h); if (n.line) continue; var before = W.ToList(); go(n.b!); if (n.h != "do {") { var one = W; W = before.ToList(); if (n.e is not null) go(n.e); var two = W; bool l1 = leaves(n.b!), l2 = n.e is not null && leaves(n.e); if (l1 && !l2) W = two; else if (l2 && !l1) W = one; else { bool isin(List<(long from, long to)> K, (long from, long to) q) { var was = W; W = K; bool c = q.to >= 1 << 20 ? K.Any(k => k.from <= q.from && k.to >= q.to) : covered(q.from, q.to); W = was; return c; } W = one.Where(q => isin(two, q)).Concat(two.Where(q => isin(one, q))).Distinct().ToList(); } } if (n.z is { } z) line(z); } } go(L); return ok && any;
    }
    /// <summary>fields written in these statements that nothing has read by their end.  Another object cannot begin there: the writes would have been for nothing, and GoptDeadStores 1009cb80 takes those away</summary>
    static bool pending(Lst<Nd> T, Lst<Nd> L, int i, string v) {
        var W = new HashSet<long>(); bool done = false; void line(string h) { if (done || !named(h, v)) return; var U = uses(h, v).ToList(); foreach (var u in U.Where(u => !u.set)) W.RemoveWhere(w => u.addr || w >= u.at && w < u.at + u.size); foreach (var u in U.Where(u => u.set)) W.Add(u.at); }
        void go(Lst<Nd> N) { for (int k = 0; k < N.Count && !done; k++) { if (ReferenceEquals(N, L) && k == i) { done = true; return; } var n = N[k]; if (n.h != "do {") line(n.h); if (n.line) continue; go(n.b!); if (!done && n.e is not null) go(n.e); if (!done && n.z is { } z) line(z); } if (ReferenceEquals(N, L) && i >= N.Count) done = true; } go(T); return W.Count > 0;
    }
    static List<Lst<Nd>> blocks(Lst<Nd> T) { var R = new List<Lst<Nd>>(); void go(Lst<Nd> L) { R.Add(L); foreach (var n in L) if (!n.line) { go(n.b!); if (n.e is { } e) go(e); } } go(T); return R; }
    /// <summary>where another object can begin: (block, first statement of the later part; 0: the whole block).  The later part fills what it reads.  Whether something behind the block still reads what was filled in it is not tested here: such a text calculates something else, and the measure of the search (rcrun) refuses it</summary>
    static List<(int block, int from)> turnsof(Lst<Nd> T, string v) {
        var R = new List<(int, int)>(); var B = blocks(T); int total = countlines(T, l => named(l, v)); for (int k = 0; k < B.Count; k++) {
            var L = B[k]; var at = Enumerable.Range(0, L.Count).Where(i => countlines([L[i]], l => named(l, v)) > 0).ToList(); if (at.Count == 0) continue; int inside = countlines(L, l => named(l, v));
            // the whole block, when the object is used outside of it too
            if (k > 0 && inside < total && fresh(L, v) && !pending(T, L, 0, v)) R.Add((k, 0)); foreach (int i in at.Skip(1)) if (inside - countlines(L.Take(i), l => named(l, v)) is var n && n > 0 && fresh(L.Skip(i), v) && (k == 0 || fresh(L, v) || inside == total) && !pending(T, L, i, v)) R.Add((k, i));
        }
        return R;
    }
    static List<long> cutsof(Src s, string v, List<Field> F, bool any = false) { var U = s.body.SelectMany(l => uses(l, v)).ToList(); return U.Where(u => (u.addr || any) && u.at > 0).Select(u => u.at).Distinct().Where(x => U.Any(u => u.at < x) && U.All(u => u.at >= x || u.size == 1 << 20 || u.at + u.size <= x)).Order().ToList(); }
    /// <summary>[(kind, name, step)] for every object of the text</summary>
    public static Lst<(string, string, Alt)> objectsteps(Src s) {
        var M = new Lst<(string, string, Alt)>(); if (env("RC_OBJSPLIT") == "0") return M; Lst<Nd>? T = null; foreach (string d in s.decl.Concat(s.body)) if (OBJDECL.match(d.Trim()) is M m && m.g(1).StartsWith("U_") && layout(s, m.g(1)) is var (F, all)) {
            string v = m.g(2); T ??= tree(s); var P = turnsof(T, v); for (int i = 0; i < P.Count && i < 12; i++) foreach (bool trim in s.body.Any(l => uses(l, v).Any(u => u.addr)) ? new[] { true, false } : [true]) { var (b, f) = P[i]; bool t1 = trim; M.Add(("objects", $"other object for {v} from {b}.{f}{(trim ? "" : ", same size")}", q => otherobject(q, v, b, f, t1))); }
            foreach (long x in cutsof(s, v, F).Take(6)) { long x0 = x; M.Add(("objects", $"object {v} cut at {x}", q => cutobject(q, v, x0))); }
        }
        return M;
    }
    static string? typeof1(Src s, string v) => s.decl.Concat(s.body).Select(d => OBJDECL.match(d.Trim())).FirstOrDefault(q => q is not null && q.g(2) == v)?.g(1);
    static string newobject(Src s) => $"v{maxOr(re.findall(@"\bv(\d+)\b", "\n".Join(s.body) + "\n" + "\n".Join(s.decl)).Select(q => int64(q)), 0) + 1}";
    static void framed(Src r, string v, string w, long shift, long size) { for (int i = 0; i < r.head.Count; i++) if (r.head[i].StartsWith("// frame ") && Rgx.Match(r.head[i], $@"\b{v}:(-?\d+):(\d+)") is { Success: true } m) { long at = long.Parse(m.Groups[1].Value), n = long.Parse(m.Groups[2].Value); r.head[i] = r.head[i].Replace(m.Value, $"{v}:{at}:{(shift > 0 ? shift : n)}") + $" {w}:{at + shift}:{(shift > 0 ? n - shift : size)}"; } }
    static Src? otherobject(Src s, string v, int block, int from, bool trim) {
        if (typeof1(s, v) is not { } type || layout(s, type) is not var (F, all)) return null; var T = tree(s); if (!turnsof(T, v).Contains((block, from))) return null; string w = newobject(s); var L = blocks(T)[block]; for (int i = from; i < L.Count; i++) L[i] = renamed(L[i], l => Rgx.Replace(l, $@"\b{v}\b", w));
        var r = s.copy(); r.body = lines(T); string own = type; if (trim) { var U = r.body.SelectMany(l => uses(l, w)).ToList(); if (U.Any(u => u.size == 1 << 20)) return null; if (part(F, U.Select(u => u.at).ToHashSet(), 0, 0, $"U_{w}") is not { } h) return null; own = $"U_{w}"; r.head = s.head.Copy(); r.head.Insert(r.head.FindIndex(q => q.StartsWith("union " + type + " {")) + 1, h); } else r.head = s.head.Copy();
        framed(r, v, w, 0, all); r.decl = used([.. s.decl, $"{own} {w};"], r.body); return r;
    }
    static string? part(List<Field> F, HashSet<long> at, long shift, long all, string name) { var K = F.Where(f => at.Contains(f.at)).ToList(); if (K.Count == 0) return null; return $"union {name} {{ {string.Join(" ", K.Select(f => $"struct {{ {(f.at > shift ? $"char p[{f.at - shift}]; " : "")}{f.type} f; }} m{f.at - shift}_{f.name.Split('_')[1]}_{f.size};"))} {(all > 0 ? $"char all[{all}]; " : "")}}};"; }
    static Src? cutobject(Src s, string v, long x, bool any = false) {
        if (typeof1(s, v) is not { } type || layout(s, type) is not var (F, all) || all <= x || !cutsof(s, v, F, any).Contains(x)) return null; string w = newobject(s); var U = s.body.SelectMany(l => uses(l, v)).ToList();
        string change(string l) => Rgx.Replace(l, $@"\b{v}\.m(\d+)_(\d+)_(\d+)", m => long.Parse(m.Groups[1].Value) is var a && a >= x ? $"{w}.m{a - x}_{m.Groups[2].Value}_{m.Groups[3].Value}" : m.Value);
        if (part(F, U.Where(u => u.at >= x).Select(u => u.at).ToHashSet(), x, all - x, $"U_{w}") is not { } hi || part(F, U.Where(u => u.at < x).Select(u => u.at).ToHashSet(), 0, x, type) is not { } lo) return null; var r = s.copy(); r.body = new(s.body.Select(change)); r.head = s.head.Copy(); int k = r.head.FindIndex(q => q.StartsWith("union " + type + " {")); r.head[k] = lo; r.head.Insert(k + 1, hi);
        framed(r, v, w, x, 0); r.decl = used([.. s.decl, $"U_{w} {w};"], r.body); return r;
    }
}
