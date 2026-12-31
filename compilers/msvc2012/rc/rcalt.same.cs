/// <summary>A variable of our text that is always equal to an object in the frame is that object.  A value whose address is handed out lives in the frame; between two calls RewriteAsGlobregs 100e1f70 keeps it in a register: an enter load (0x518) behind each call that may have changed it, an exit store (CmdInsertExit 10186800) behind a definition whose place is read
/// later on.  The finished code shows `mov reg,[rsp+n]` and `mov [rsp+n],reg` like loads and stores of a second variable, and the lifter writes one: `v = E; S = v;` in one branch, `f(&S); v = S;` in the other, v read where they meet.  For NColor 10066390 this is one candidate more with ordinary moves.
/// The rule: v and S are equal behind `v = S` and behind `S = v`, until one of them is written; what is equal on every way to a read may be read from S.  `homed` (rcalt.homed.cs) knows one store only</summary>
public static partial class rcalt {
    const string PLACED = @"[av]\d+(?:\.o\d*|\.m\d+_\d+_\d+\.f)?", CASTSEQ = @"(?:\((?:s8|u8|s4|u4|s2|u2|s1|u1|P|f4|f8)\))*";
    static readonly Rx EQUALS = re.compile($@"^({PLACED}) = ({CASTSEQ})({PLACED});$");
    static bool addressed(string B, string x) { string r = x.Split('.')[0]; return B.Takes(r) || re.compile($@"&\(?{r}\b").Has(B); }
    static string? typeat(Src s, string x) => x.Contains('.') ? kindof(s, x) : x[0] == 'a' ? s.formals().Get(x) : s.type(x) is (string a, false) ? a : null;
    static bool same(Src s, string v, string S, string casts) => typeat(s, v) is { } a && typeat(s, S) is { } b && rctype.SIZE.Has(a) && rctype.SIZE.Has(b) && rctype.SIZE[a] == rctype.SIZE[b] && CASTS0.findall(casts).All(c => rctype.SIZE.Has((string)c) && rctype.SIZE[(string)c] == rctype.SIZE[a]);
    /// <summary>[(variable, object in the frame)]: one is copied into the other somewhere, only the second one's address is taken</summary>
    internal static List<(string v, string S)> twins(Src s) {
        string B = "\n".Join(s.body); var o = new List<(string, string)>(); foreach (string x in s.body) {
            if (EQUALS.match(x) is not { } m) continue; string l = m.g(1), r = m.g(3); bool tl = addressed(B, l), tr = addressed(B, r); if (tl == tr) continue; var p = tr ? (l, r) : (r, l); if (!o.Contains(p) && same(s, p.Item1, p.Item2, m.g(2))) o.Add(p);
        }
        return o;
    }
    /// <summary>v read from S wherever the two are equal; whole: only when nobody reads v any more afterwards</summary>
    public static Src? asplace(Src s, string v, string S, bool whole) {
        string B = "\n".Join(s.body), U = typeat(s, v) ?? "", root = S.Split('.')[0]; var rx = new Rx(@"(?<![\w.&])" + re.escape(v) + @"(?![\w.])"); if (U == "" || !v.Contains('.') && v[0] == 'v' && rx.findall(B).Count == 0) return null;
        bool writes(string x) => FILLEDAT.match(x) is M m && m.g(1) == v; int all = System.Text.RegularExpressions.Regex.Matches(B, @"(?<![\w.&])" + re.escape(v) + @" (?:[-+*/&|^%]|<<|>>)?= (?!=)").Count; if (all != count(s.body, writes) || re.compile(@"(?:\+\+|--)" + re.escape(v) + @"\b|" + re.escape(v) + @"(?:\+\+|--)").Has(B)) return null;      // written inside a condition, or by v++
        var t = tree(s); var fl = new Flow(t); var named = word(root); bool kills(string x) => EFFECT.Has(x) || CALL.Has(x) || STORE.Is(x) || named.Has(x) && System.Text.RegularExpressions.Regex.IsMatch(x, @"(?<![\w&])" + root + @"[\w.]* (?:[-+*/&|^%]|<<|>>)?= (?!=)");
        bool pair(string x) => EQUALS.match(x) is M m && (m.g(1) == v && m.g(3) == S || m.g(1) == S && m.g(3) == v); int n = fl.text.Count; var eq = new bool?[n]; Lst<long> todo = [fl.first]; eq[fl.first] = false;
        while (todo.Count > 0) { long k = todo.Pop(); string x = fl.text[k]; bool e = pair(x) || !writes(x) && !kills(x) && eq[k] == true; foreach (long q in fl.succ[k]) { bool? was = eq[q]; bool now = was is null ? e : was.Value && e; if (was != now) { eq[q] = now; todo.Add(q); } } }
        int did = 0, left = 0; string to = $"(({U}){S})"; for (int k = 0; k < n; k++) {
            if (fl.@ref[k] is not var (L, i, part)) continue; int j = (int)i; string h = part is 1 ? L[j].z ?? "" : L[j].h; if (L[j].line && pair(h)) continue; bool def = L[j].line && writes(h); string rest = def ? FILLEDAT.match(h)!.g(2) : h; if (!rx.Has(rest)) continue; if (eq[k] != true || !ahead(rest, rx)) { left++; continue; }
            string w = rx.sub(to, rest); if (def) L[j] = new Nd($"{v} = {w};"); else if (L[j].line) L[j] = new Nd(w); else if (part is 1) L[j].z = w; else L[j].h = w; did++;
        }
        if (did == 0 || whole && left > 0) return null; if (left > 0) return made(s, t, []);
        // nobody reads v but the stores into S: a value goes straight into its place
        var Z = walk(t).Where(q => q.L[q.i].line).Select(q => (q.L, nd: q.L[q.i])).ToList(); var gone = new List<(Lst<Nd> L, Nd nd)>(); foreach (var (L, nd) in Z) {
            if (EQUALS.match(nd.h) is not { } m || !pair(nd.h)) continue; if (m.g(1) == v) { gone.Add((L, nd)); continue; } int i = L.FindIndex(q => ReferenceEquals(q, nd)); bool done = false; for (int k = i - 1; k >= 0 && L[k].line; k--) {
                if (ISLABEL.Is(L[k].h) || JUMP.Is(L[k].h) || L[k].h.Contains("*(") && !writes(L[k].h)) break;   // review 6: a label may be reached from elsewhere; a read through a pointer may be of S
                if (writes(L[k].h)) { string X = FILLEDAT.match(L[k].h)!.g(2); if (!rx.Has(X)) { L[k] = new Nd($"{S} = {m.g(2)}({X});"); gone.Add((L, nd)); done = true; } break; } if (rx.Has(L[k].h) || named.Has(L[k].h) || EFFECT.Has(L[k].h) || STORE.Is(L[k].h)) break;
            }
            if (!done) left++;
        }
        if (whole && left > 0) return null; foreach (var (L, nd) in gone) { int i = L.FindIndex(q => ReferenceEquals(q, nd)); if (i >= 0) L.SetCut(i, i + 1, []); }
        return made(s, t, []);
    }
    static readonly Rx FILLEDAT = re.compile($@"^({PLACED}) = (?!=)(.*);$");
    /// <summary>steps for the search: every pair, whole and where it holds, and all pairs of the text at once</summary>
    public static IEnumerable<(string, Alt)> sameplaces(Src s) {
        var P = twins(s).Take(40).ToList(); foreach (var (v, S) in P) { yield return ($"home {v} is {S}", q => asplace(q, v, S, true)); yield return ($"home {v} is {S} in part", q => asplace(q, v, S, false)); }
        if (P.Count > 1) yield return ("home all that are a place", q => { var o = q; foreach (var (v, S) in P) if (asplace(o, v, S, true) is { } u) o = u; return ReferenceEquals(o, q) ? null : o; });
    }
    /// <summary>An object of the frame whose address is handed out, declared in a block of its own around the statements that use it: the local of an expanded function, or a temporary.  The alias sets of a call hold such an object as long as its block is open (ItfRepairScopes, ItfRemoveScopes: rc_passes 24.3); with one of them in its set the last call of a
    /// function stays a call (LoCheckCallRetToJmp 1016cfe0), and behind the end of the block its place is free for another object (StackPack::ColorStackElements 100e1b40).  The lifter keeps the block of these objects open up to a return when the value read from one of them last is used behind a call (rcread.ended), and at the top else</summary>
    public static Src? closed(Src s, string v) => safely(() => rcinl2.inner(v)(hoisted(s, v)));
    /// <summary>steps for the search: each object, and all of them</summary>
    public static IEnumerable<(string, Alt)> closings(Src s) {
        string B = "\n".Join(s.body); bool kept(string v) => s.body.Any(x => x.Contains(" = ") && System.Text.RegularExpressions.Regex.IsMatch(x[(x.IndexOf(" = ") + 3)..], @"&" + v + @"\b") && !x.TrimStart().StartsWith("(void)"));
        var V = rcread.frame(s).Items.Select(q => q.k).Where(v => v[0] == 'v' && addressed(B, v) && !kept(v)).Take(40).ToList(); foreach (string v in V) yield return ($"close {v}", q => closed(q, v));   // review 6: an address kept in a variable or in memory is not followed; review 7: neither by "close all"
        if (V.Count > 1) yield return ("close all", q => { var o = q; foreach (string v in V) if (closed(o, v) is { } u) o = u; return ReferenceEquals(o, q) ? null : o; });
    }
}
