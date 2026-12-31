using System.Numerics; using Rgx = System.Text.RegularExpressions.Regex;
/// <summary>Several objects of the source in one place of the frame.  StackPack::ComputeLocalLiveness 100d4540 and StackPack::colorElemental 10052ec0 give objects that never live at the same time the same place, so the bytes show one place that is filled, read, and later
/// filled again with something else (three one-byte results of a call, then an object of 40 bytes).  The lifter writes one variable for it.  Here the uses of such a variable are divided by liveness: a stretch begins where no byte is needed any more.  A member that is
/// stored ends the need for its bytes; an address handed to a call counts as the beginning of an object when nothing was stored since the last read, that is how a result by address and a constructor look.  Whether a call reads what it gets is not in the bytes, so every cut
/// is a step of the search and no default, and a text that calculates something else is refused (rcplace.Work.sound).  Each object stands in the smallest block around its uses</summary>
public static partial class rcalt {
    sealed class Web { public List<(int k, bool set)> at = new(); public BigInteger bytes; public bool handed, based; public HashSet<string> members = new(); }

    /// <summary>offset and size of the member `.o8`, `.m8_1_4.f`; of the whole object without one</summary>
    static (int at, int n)? extent(string member, string shape, int size) {
        if (member == "") return (0, size); if (Rgx.Match(member, @"^\.m(\d+)_\d+_(\d+)") is { Success: true } m) return (int.Parse(m.Groups[1].Value), Math.Max(1, int.Parse(m.Groups[2].Value)));
        if (Rgx.Match(member, @"^\.o(\d+)$") is not { Success: true } q) return null; int at = int.Parse(q.Groups[1].Value); var t = Rgx.Match(shape, $@"(\w+) o{at}(?:\[(\d+)\])?;"); if (!t.Success) return null;
        int n = t.Groups[1].Value switch { "B16" or "__m128" or "__m128i" or "__m128d" => 16, "char" => 1, var x => rctype.SIZE.Has(x) ? (int)rctype.SIZE[x] : 0 }; if (t.Groups[2].Success) n *= int.Parse(t.Groups[2].Value); return n > 0 ? (at, n) : null;
    }
    static readonly Rgx HOLD = new(@"^([vt]\d+) = (?:\(\w+\))*(?=&?v\d+[\w.]*;$)"), READS = new(@"\b(?:str\w+|wcs\w+|mem\w+)\(");
    /// <summary>the callee and the number of the argument that begins at this place of the line</summary>
    static string? signature(string x, int at) {
        int d = 0, n = 0; for (int i = at - 1; i >= 0; i--) { char c = x[i]; if (c == ')') d++; else if (c == '(') { if (d-- > 0) continue; d = 0; int e = i; while (e > 0 && (char.IsLetterOrDigit(x[e - 1]) || x[e - 1] == '_')) e--; if (e < i && !Rgx.IsMatch(x[e..i], @"^(?:s\d|u\d|P|f\d|if|while|for|return)$")) return x[e..i] + "#" + n; } else if (c == ',' && d == 0) n++; } return null;
    }
    static BigInteger mask(int at, int n) => ((BigInteger.One << n) - 1) << at;

    /// <summary>the stretches of the frame object v: null when its address is kept somewhere or a use is not understood; how: 0 a call that gets the address never begins a new object, 1 it does when the object was read by a statement last, 2 also when it is the first argument and the last use was a later argument of a call, 3 also when it is the call that filled the object first; 4: by the blocks alone, one object for each block beside another one
    /// (ItfRemoveScopes keeps for each object the block it was declared in, and 100d4540 lets it live from the first to the last use there): nothing in the bytes tells whether a call reads what it gets</summary>
    static List<Web>? webs(Src s, Lst<Nd> t, Flow fl, string v, string shape, int size, int how) {
        int N = fl.text.Count; var R = new BigInteger[N]; var W = new BigInteger[N]; var A = new bool[N]; var first = new bool[N]; var held = new bool[N]; var take = new bool[N]; var sign = new string?[N]; var holders = new HashSet<string>(); var names = new HashSet<string>[N, 2]; bool array = Rgx.IsMatch(shape, $@"\b{v}\[");
        var use = new Rgx($@"(&?)(?<![\w.]){v}\b((?:\.\w+)*)"); var left = new Rgx($@"^{v}((?:\.\w+)*) = (?!=)");
        for (int k = 0; k < N; k++) {
            string x = fl.text[k]; names[k, 0] = new(); names[k, 1] = new(); if (!x.Contains(v) || Rgx.IsMatch(x, $@"^(?!return)[\w<>]+(?:\([^)]*\))? {v}(?:\[\d+\])?;$")) continue; int from = 0;
            if (left.Match(x) is { Success: true } l) { if (extent(l.Groups[1].Value, shape, size) is not { } e) return null; W[k] = mask(e.at, e.n); names[k, 1].Add(l.Groups[1].Value); from = l.Length; }
            foreach (System.Text.RegularExpressions.Match m in use.Matches(x, from)) {
                if (m.Groups[1].Value == "&" || array) { if (HOLD.Match(x) is { Success: true } h && h.Index + h.Length >= m.Index) { holders.Add(h.Groups[1].Value); (how >= 2 && how < 4 ? take : held)[k] = true; names[k, 0].Add("&" + m.Groups[2].Value); continue; }
                    if (!EFFECT.Has(x) && !READS.IsMatch(x)) return null; A[k] = true; sign[k] ??= signature(x, m.Index); first[k] |= Rgx.IsMatch(x[..m.Index], @"[\w)]\((?:\(\w+\))*$") && !Rgx.IsMatch(x[..m.Index], @"(?:if|while|for|return) \((?:\(\w+\))*$"); names[k, 0].Add("&" + m.Groups[2].Value); continue; }
                if (extent(m.Groups[2].Value, shape, size) is not { } e) return null; R[k] |= mask(e.at, e.n); names[k, 0].Add(m.Groups[2].Value);
            }
        }
        if (holders.Count > 0) { if (holders.Any(h => s.body.Any(x => x.Contains("&" + h)))) return null; var H = new Rgx($@"(?<![\w.])(?:{string.Join("|", holders)})\b"); for (int k = 0; k < N; k++) if (!held[k] && !take[k] && H.IsMatch(HOLD.Replace(fl.text[k], "=", 1))) held[k] = true; }       // a pointer variable with the address: each of its uses may use the object
        if (how == 4) {
            var K = Enumerable.Range(0, N).Where(k => A[k] || held[k] || take[k] || !R[k].IsZero || !W[k].IsZero).ToList(); if (K.Count < 2) return null; var up4 = above(t); var P = K.Select(k => trail(fl, up4, k)).ToList(); if (P.Any(q => q.Count == 0)) return null;
            int dp = 0; while (P.All(q => q.Count > dp + 1 && ReferenceEquals(q[dp + 1].L, P[0][Math.Min(dp + 1, P[0].Count - 1)].L))) dp++;
            if (P.Any(q => q[dp].L[q[dp].i].line)) return null; var heads = P.Where(q => q.Count == dp + 1).Select(q => q[dp].i).ToHashSet();                                       // a use in the head of a statement belongs to the whole statement
            var B4 = K.Select((k, z) => (k, q: P[z])).GroupBy(x => (x.q[dp].i, heads.Contains(x.q[dp].i) ? default : new Id(x.q[dp + 1].L))).Select(g => { var w = new Web(); foreach (var (k, _) in g) for (int side = 0; side < 2; side++) { if (side == 0 ? !A[k] && !held[k] && !take[k] && R[k].IsZero : W[k].IsZero) continue; w.at.Add((k, side == 1)); w.bytes |= side == 0 ? R[k] : W[k]; w.handed |= side == 0 && (A[k] || held[k] || take[k]); w.based |= names[k, side].Contains("&"); w.members.UnionWith(names[k, side].Select(x => x.TrimStart('&')).Where(x => x != "")); } return w; }).OrderByDescending(w => w.at.Max(q => q.k)).ToList();
            for (int g = B4.Count - 1; g > 0; g--) { var w = B4[g]; var have = BigInteger.Zero; bool needs = false; foreach (var (k, set) in w.at.OrderByDescending(q => q.k).ThenBy(q => q.set)) if (set) have |= W[k]; else if (A[k] || held[k]) have = mask(0, size); else if (!(R[k] & ~have).IsZero) { needs = true; break; } if (!needs) continue; var o = B4[g - 1]; o.at.AddRange(w.at); o.bytes |= w.bytes; o.handed |= w.handed; o.based |= w.based; o.members.UnionWith(w.members); B4.RemoveAt(g); }      // it reads what the block in front of it has filled
            return B4.Count > 1 ? B4 : null;
        }
        string? opening = Enumerable.Range(0, N).Reverse().Where(k => A[k] || held[k] || take[k] || !R[k].IsZero || !W[k].IsZero).Select(k => A[k] && R[k].IsZero ? sign[k] : null).FirstOrDefault(); bool again(int k) => how == 3 && opening is not null && sign[k] == opening;                  // the call that filled the object first fills it again
        if (Enumerable.Range(0, N).Count(k => A[k] || !R[k].IsZero || !W[k].IsZero) < 2) return null;
        var all = mask(0, size); BigInteger[] since(Func<int, bool> read, Func<int, bool> given) {                                                                 // bytes stored (or handed to a call) since the last read
            var P = new BigInteger[N]; var been = new bool[N]; var todo = new Stack<int>(); todo.Push((int)fl.first); been[fl.first] = true;
            while (todo.Count > 0) { int k = todo.Pop(); var o = (given(k) ? all : read(k) ? BigInteger.Zero : P[k]) | W[k]; foreach (long q0 in fl.succ[k]) { int q = (int)q0; if (been[q] && (P[q] | o) == P[q]) continue; P[q] |= o; been[q] = true; todo.Push(q); } }
            return P;
        }
        var P1 = since(k => !R[k].IsZero, k => (A[k] || held[k] || take[k]) && R[k].IsZero); var P2 = since(k => !R[k].IsZero || A[k] || held[k] || take[k], k => A[k] && first[k]);
        var inn = new BigInteger[N]; var outs = new BigInteger[N]; bool more = true;
        while (more) {
            more = false; for (int k = 0; k < N; k++) {
                var o = BigInteger.Zero; foreach (long q in fl.succ[k]) o |= inn[q]; var i = o & ~W[k]; if (held[k]) i = all; else if (A[k] || take[k]) { var g = how == 0 ? all : again(k) ? BigInteger.Zero : how >= 2 && (first[k] || take[k] || !P2[k].IsZero) ? P2[k] : P1[k]; i = g.IsZero ? BigInteger.Zero : how <= 1 ? i | g : g; } i |= R[k]; if (i != inn[k] || o != outs[k]) { inn[k] = i; outs[k] = o; more = true; }
            }
        }
        var up = Enumerable.Range(0, 2 * N).ToArray(); int root(int x) { while (up[x] != x) x = up[x] = up[up[x]]; return x; } void one(int a, int b) => up[root(a)] = root(b);
        for (int k = 0; k < N; k++) { if (A[k] || held[k] || take[k] || !(outs[k] & ~W[k]).IsZero || W[k].IsZero) one(2 * k, 2 * k + 1); foreach (long q in fl.succ[k]) if (!inn[q].IsZero) one(2 * k + 1, 2 * (int)q); }
        var G = new Dictionary<int, Web>(); for (int k = 0; k < N; k++) for (int side = 0; side < 2; side++) {
            if (side == 0 ? !A[k] && !held[k] && !take[k] && R[k].IsZero : W[k].IsZero) continue; int r = root(2 * k + side); if (!G.TryGetValue(r, out var w)) G[r] = w = new(); w.at.Add((k, side == 1)); w.bytes |= side == 0 ? R[k] : W[k]; w.handed |= side == 0 && (A[k] || held[k] || take[k]); w.based |= names[k, side].Contains("&"); w.members.UnionWith(names[k, side].Select(x => x.TrimStart('&')).Where(x => x != ""));
        }
        foreach (var w in G.Values.Where(w => w.at.Count == 1 && w.handed && first[w.at[0].k] && !names[w.at[0].k, 0].Any(x => x.Length > 1)).ToList()) {                               // one call and nothing else: the destructor of the object in front of it, no object of its own
            int k = w.at[0].k; if (G.Values.Where(o => o != w).SelectMany(o => o.at.Select(q => (q.k, o))).Where(q => q.k > k).OrderBy(q => q.k).Select(q => q.o).FirstOrDefault() is not { } b) continue; b.at.AddRange(w.at); b.handed = b.based = true; G.Remove(G.First(q => q.Value == w).Key);
        }
        return G.Values.ToList();
    }

    static Dictionary<Id, (Lst<Nd> L, int i)> above(Lst<Nd> t) { var over = new Dictionary<Id, (Lst<Nd> L, int i)>(); void nest(Lst<Nd> L) { for (int i = 0; i < L.Count; i++) if (!L[i].line) { over[new Id(L[i].b!)] = (L, i); nest(L[i].b!); if (L[i].e is { } e) { over[new Id(e)] = (L, i); nest(e); } } } nest(t); return over; }
    /// <summary>the statements around node k, from the outermost block to its own</summary>
    static List<(Lst<Nd> L, int i)> trail(Flow fl, Dictionary<Id, (Lst<Nd> L, int i)> over, int k) { var o = new List<(Lst<Nd> L, int i)>(); if (fl.@ref[k] is not { } r) return o; o.Add((r.L, (int)r.i)); while (over.TryGetValue(new Id(o[^1].L), out var p)) o.Add(p); o.Reverse(); return o; }
    /// <summary>v declared at the top instead of in a block: the division gives every piece its own block afterwards</summary>
    static Src hoisted(Src s, string v) {
        var dead = new Rgx($@"\(void\){v}; ?"); if (s.body.Any(x => dead.IsMatch(x))) { var c = s.copy(); c.body = new(c.body.Select(x => (x, y: dead.Replace(x, ""))).Where(q => q.y.Trim() != "" || q.x.Trim() == "").Select(q => q.y)); s = c; }
        if (s.decl.Any(x => Rgx.IsMatch(x, $@"\b{v}(?:\[\d+\])?;$"))) return s; const string T = @"(?!return\b|goto\b)(?:struct \{[^}]*\}|\w+)"; var rx = new Rgx($@"^(\s*(?:\{{ ?)?(?:{T} v\d+(?:\[\d+\])?; ?)*?)({T} {v}(?:\[\d+\])?;) ?(.*)$");
        for (int i = 0; i < s.body.Count; i++) if (rx.Match(s.body[i]) is { Success: true } m) { var o = s.copy(); string y = m.Groups[1].Value + m.Groups[3].Value; if (y.Trim() == "") o.body.RemoveAt(i); else o.body[i] = y; o.decl.Add("    " + m.Groups[2].Value); return o; } return s;
    }
    /// <summary>the object v divided: only: the number of the one stretch that gets an object of its own (-1 all of them); narrow: a new object has only the members its stretch uses</summary>
    public static Src? parted(Src s, string v, int how, bool narrow, int only = -1) {
        s = hoisted(s, v); var fr = rcread.frame(s); if (!fr.Has(v) || fr[v].n is < 1 or > 4096) return null; string? d = s.decl.FirstOrDefault(x => Rgx.IsMatch(x, $@"\b{v}(?:\[\d+\])?;$")); if (d is null) return null;
        int u = Enumerable.Range(0, s.head.Count).FirstOrDefault(i => Rgx.IsMatch(s.head[i], $@"^(?:struct|union) U_{v} \{{"), -1); if (u < 0 && d.Contains($"U_{v} ")) return null; string shape = u >= 0 ? s.head[u] : d; int size = (int)fr[v].n;
        var t = tree(s); var fl = new Flow(t); if (webs(s, t, fl, v, shape, size, how) is not { Count: > 1 } G) return null; G = G.OrderByDescending(w => w.at.Max(q => q.k)).ToList();       // the nodes are numbered from the end of the text
        var keep = G.OrderByDescending(w => w.at.Count).ThenByDescending(w => w.bytes).First(); if (only >= G.Count || only >= 0 && G[only] == keep) return null;
        var over = above(t); List<(Lst<Nd> L, int i)> path(int k) => trail(fl, over, k);
        int number = 1 + (int)s.decl.Concat(s.body).SelectMany(x => Rgx.Matches(x, @"\bv(\d+)\b").Select(m => int.Parse(m.Groups[1].Value))).DefaultIfEmpty(0).Max(); var heads = new List<string>(); var cells = new List<string>(); var put = new List<(Lst<Nd> L, int lo, int hi, string d)>(); bool some = false; string left = d; string? gone = null;
        (Lst<Nd> L, int lo, int hi, bool mixed, int depth)? region(List<(int k, bool set)> at, IEnumerable<(int k, bool set)> others) {
            var paths = at.Select(q => path(q.k)).ToList(); if (paths.Any(p => p.Count == 0)) return null; int depth = 0; while (paths.All(p => p.Count > depth + 1 && ReferenceEquals(p[depth + 1].L, paths[0][Math.Min(depth + 1, paths[0].Count - 1)].L))) depth++;
            var L = paths[0][depth].L; int lo = paths.Min(p => p[depth].i), hi = paths.Max(p => p[depth].i); return (L, lo, hi, others.Any(q => path(q.k) is var p && p.Count > depth && ReferenceEquals(p[depth].L, L) && p[depth].i >= lo && p[depth].i <= hi), depth);
        }
        bool taken(Web w) => w != keep && (only < 0 || G[only] == w); var rest = G.Where(w => !taken(w)).SelectMany(w => w.at).ToList(); var restat = region(rest, G.Where(taken).SelectMany(w => w.at));
        // the declaration of an object that holds only these members, the first of them at its beginning; null: cannot be said
        (string head, string decl, int from, int size, string? plain)? cut(string x, HashSet<string> members, bool based) {
            if (members.Count == 0) return null; var E = members.Select(m => (m, e: extent(m, shape, size)!.Value)).ToList(); int from = based ? 0 : E.Min(q => q.e.at), to = E.Max(q => q.e.at + q.e.n); if (from == 0 && to >= size) return null;
            if (E.Count == 1 && E[0].e.at == from && kindof(s, v + E[0].m) is { } T && rctype.SIZE.Has(T)) return ("", $"{T} {x};", from, to - from, E[0].m); if (shape.IndexOf('{') is not (>= 0 and var a0)) return null; var F = new List<string>();
            if (u >= 0 && s.head[u].StartsWith("union ")) {
                foreach (System.Text.RegularExpressions.Match m in Rgx.Matches(shape[(a0 + 1)..], @"struct \{ (?:char p\[(\d+)\]; )?([^}]*)\} m(\d+)_(\w+);")) {
                    int at = int.Parse(m.Groups[3].Value); if (!members.Any(z => z.StartsWith($".m{at}_{m.Groups[4].Value}."))) continue; F.Add($"struct {{ {(at > from ? $"char p[{at - from}]; " : "")}{m.Groups[2].Value}}} m{at - from}_{m.Groups[4].Value};");
                }
                return F.Count == 0 ? null : ($"union U_{x} {{ {string.Join(" ", F)} }};", $"U_{x} {x};", from, to - from, null);
            }
            foreach (System.Text.RegularExpressions.Match m in Rgx.Matches(shape[(a0 + 1)..], @"((?:__declspec\(align\(\d+\)\) )?\w+) ([op])(\d+)((?:\[\d+\])?);")) { int at = int.Parse(m.Groups[3].Value); if (at >= from && at < to) F.Add($"{m.Groups[1].Value} {m.Groups[2].Value}{at - from}{m.Groups[4].Value};"); }
            string bodies = $"{{ {string.Join(" ", F)} }}"; return F.Count == 0 ? null : u >= 0 ? ($"struct U_{x} {bodies};", $"U_{x} {x};", from, to - from, null) : ("", $"struct {bodies} {x};", from, to - from, null);
        }
        void rename(IEnumerable<(int k, bool set)> at, string x, int from, string? plain) {
            foreach (var (k, set) in at) {
                var (M, i0, part) = fl.@ref[k]!.Value; int i = (int)i0; string y = part is null or 0 ? M[i].h : M[i].z!; int c = M[i].line && Rgx.Match(y, $@"^{v}(?:\.\w+)* = ") is { Success: true } q ? q.Length : 0;
                string ren(string z) => plain is not null ? Rgx.Replace(z, $@"(?<![\w.]){v}\b(?:{Rgx.Escape(plain)}(?!\w))?", x) : Rgx.Replace(z, $@"(?<![\w.]){v}\b(?:\.([mo])(\d+))?", m => x + (m.Groups[1].Success ? $".{m.Groups[1].Value}{int.Parse(m.Groups[2].Value) - from}" : ""));
                y = set ? ren(y[..c]) + y[c..] : y[..c] + ren(y[c..]); if (part is null or 0) M[i].h = y; else M[i].z = y;
            }
        }
        string? moved = null; for (int g = 0; g < G.Count; g++) {
            var w = G[g]; if (!taken(w)) continue; string x = "v" + number++; string decl = Rgx.Replace(d.Trim(), $@"\b(U_)?{v}\b", m => m.Groups[1].Value + x), head = u >= 0 ? s.head[u].Replace($"U_{v} ", $"U_{x} ") : ""; int own = size, from = 0; string? plain = null;
            if (region(w.at, G.Where(o => o != w).SelectMany(o => o.at)) is not var (L, lo, hi, mixed, depth)) return null; if (narrow && cut(x, w.members, w.based) is { } z) { (head, decl, from, own, plain) = z; some = true; }
            rename(w.at, x, from, plain); if (head != "") heads.Add(head); cells.Add($"{x}:{fr[v].o + from}:{own}"); if (mixed || depth == 0 && lo == 0 && hi == L.Count - 1) put.Add((t, 0, -1, decl)); else put.Add((L, lo, hi, decl));
        }
        if (narrow && put.Count > 0 && cut(v, G.Where(w => !taken(w)).SelectMany(w => w.members).ToHashSet(), G.Any(w => !taken(w) && w.based)) is { } y0) {                          // what is left of v as well
            some = true; rename(rest, v, y0.from, y0.plain); moved = $"{v}:{fr[v].o + y0.from}:{y0.size}"; left = "    " + y0.decl; if (u >= 0) { if (y0.head != "") heads.Add(y0.head); gone = s.head[u]; }
        }
        if (narrow && !some) return null;
        if (put.Count == 0) return null; bool inner = restat is { mixed: false } z0 && !(z0.depth == 0 && z0.lo == 0 && z0.hi == z0.L.Count - 1); if (inner) put.Add((restat!.Value.L, restat.Value.lo, restat.Value.hi, left.Trim()));      // what is left of v lives in its own block as well: at the top it would live as long as the others
        var extra = new Lst<string>(); foreach (var (_, _, hi, y) in put) if (hi < 0) extra.Add("    " + y);
        foreach (var p in put.Where(p => p.hi >= 0).OrderByDescending(p => p.lo)) {
            bool whole = p.lo == 0 && p.hi == p.L.Count - 1 || put.Count(q => ReferenceEquals(q.L, p.L)) == 0; if (whole && !ReferenceEquals(p.L, t)) { p.L.Insert(0, new Nd(p.d)); continue; }
            if (p.hi == p.lo && !p.L[p.lo].line && isif(p.L[p.lo]) && !Rgx.IsMatch(p.L[p.lo].h, $@"\b{Rgx.Match(p.d, @"\b(v\d+)(?:\[\d+\])?;$").Groups[1].Value}\b")) {
                var n = p.L[p.lo]; string y = Rgx.Match(p.d, @"\b(v\d+)(?:\[\d+\])?;$").Groups[1].Value; bool inb = lines(n.b!).Any(z => Rgx.IsMatch(z, $@"\b{y}\b")), ine = n.e is { } e0 && lines(e0).Any(z => Rgx.IsMatch(z, $@"\b{y}\b")); if (inb != ine) { (inb ? n.b! : n.e!).Insert(0, new Nd(p.d)); continue; }
            }
            var B = new Lst<Nd>([new Nd(p.d)]); for (int i = p.lo; i <= p.hi; i++) B.Add(p.L[i]); p.L.SetCut(p.lo, p.hi + 1, [new Nd("{", B, null, "}")]);
        }
        var r = made(s, t, extra); if (inner) r.decl.Remove(d); else if (left != d) { int q = r.decl.IndexOf(d); if (q >= 0) r.decl[q] = left; } r.head = list(r.head); if (heads.Count > 0) foreach (string h in heads) r.head.Insert(u, h); if (gone is not null) r.head.Remove(gone);
        for (int i = 0; i < r.head.Count; i++) if (r.head[i].StartsWith("// frame ")) r.head[i] = (moved is null ? r.head[i] : Rgx.Replace(r.head[i], $@"\b{v}:-?\d+:\d+", moved)) + " " + string.Join(" ", cells); return r;
    }

    /// <summary>every object of the frame divided at once</summary>
    public static Src? partedall(Src s, int how, bool narrow) { var o = s; bool any = false; foreach (string v in rcread.frame(s).Items.Where(q => q.k[0] == 'v').Select(q => q.k).ToList()) if (safely(() => parted(o, v, how, narrow)) is { } q) { o = q; any = true; } return any ? o : null; }
    static Src? safely(Func<Src?> f) { try { return f(); } catch (Exception e) when (e is KeyNotFoundException or ArgumentException or InvalidOperationException or NullReferenceException) { return null; } }

    /// <summary>the steps of kind "parts"</summary>
    public static IEnumerable<(string name, Alt f)> stretches(Src s) {
        var been = new HashSet<string>(); var all = new List<(string, Alt)>(); for (int h = 4; h >= 0; h--) foreach (bool narrow in new[] { false, true }) { int how = h; if (partedall(s, how, narrow) is { } x && been.Add(x.text())) yield return ($"parts of all {how}{(narrow ? " narrow" : "")}", q => partedall(q, how, narrow)); }
        foreach (var (v, c) in rcread.frame(s).Items) {
            if (v[0] != 'v') continue; var h0 = hoisted(s, v); var d = h0.decl.FirstOrDefault(x => Rgx.IsMatch(x, $@"\b{v}(?:\[\d+\])?;$")); if (d is null) continue; string shape = s.head.FirstOrDefault(h => Rgx.IsMatch(h, $@"^(?:struct|union) U_{v} \{{")) ?? d;
            for (int h = 4; h >= 0; h--) {
                int how = h, n = 0; try { var t0 = tree(h0); n = webs(h0, t0, new Flow(t0), v, shape, (int)c.n, how)?.Count ?? 0; } catch (Exception e) when (e is KeyNotFoundException or ArgumentException or OverflowException) { }
                if (n < 2) continue; for (int k = n > 2 ? Math.Min(n, 8) - 1 : -1; k >= -1; k--) foreach (bool narrow in new[] { false, true }) { int at = k; if (safely(() => parted(s, v, how, narrow, at)) is { } x && been.Add(x.text())) yield return ($"{(at < 0 ? "parts" : "part " + at)} of {v} {how}{(narrow ? " narrow" : "")}", q => parted(q, v, how, narrow, at)); }
            }
        }
    }
}
