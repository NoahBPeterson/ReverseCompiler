using static rcalt;
using static rcread;

/// <summary>rcname: variables without a name.
///
/// The compiler asks whether a local variable has a name (front-end record +4): when a known value is put in the place of a copy (GoptCanCopyValue 1010f280, GoptCopyPropagation 1005aca0), when places of memory get their alias numbers
/// (all nameless ones share one), and when stores are removed.  A variable the source declares has one.  A parameter of an expanded function that is not replaced by its argument has none (ActualsToFormals 10060930 with newname 100a5c30),
/// and an argument that is calculated and read more than once is not replaced (ExamineInlinee 100bb180).
///
///   mark     which variables of a text have no name: an address that is calculated once and read more than once (`this` or a reference of an expanded function).  In the text they are declared `register`, a word this compiler ignores
///   expand   what is compiled: the statements from behind the setting to the last reading become a function that is expanded in place, the value is its parameter.  Everything else goes in under its own name, by reference when
///            the statements write it</summary>
public static class rcname {
    static readonly Rx DECL = re.compile(@"^((?:register )?)((?:__declspec\(align\(\d+\)\) )*)([^=(]*?)\s*\b([av]\d+)((?:\[[^\]]*\])*);$"), PARAM = re.compile(@"^\s*(.*?)\s*\b(a\d+)$"), HEAD = re.compile(@"^(.*?)\brt_fn\((.*)\)$"), WORD = re.compile(@"\b[av]\d+\b"),
        SET = re.compile(@"^(v\d+) = (.*);$"), CASTS = re.compile(@"^(?:\((?:P|s8|u8)\))+"), LABEL = re.compile(@"^(L\w+):"), GOTO = re.compile(@"\bgoto (L\w+);"), LOOP = re.compile(@"^(?:for|while|do)\b"), LEAVE = re.compile(@"\breturn\b"), SUM = re.compile(@"^\(.* [+-] .*\)$"), OWN = re.compile(@"\bnf\d+\(");
    static bool word(string w, string t) => re.compile($@"\b{w}\b").Has(t);
    static long count(string w, string t) => re.compile($@"\b{w}\b").findall(t).Count;
    static IEnumerable<string> all(Lst<Nd> L) => rcalt.lines(L);

    /// <summary>is a value calculated that is an address: not read from memory, not a call, not a plain copy</summary>
    static bool address(string x) {
        x = CASTS.sub("", x); if (x.StartsWith('&')) return true; if (!x.StartsWith('(') || !SUM.Is(x)) return false;
        int d = 0; for (int i = 0; i < x.Length; i++) { if (x[i] == '(') d++; else if (x[i] == ')' && --d == 0 && i < x.Length - 1) return false; else if (d == 1 && x[i] == ' ' && i + 2 < x.Length && x[i + 1] is '+' or '-' && x[i + 2] == ' ') return true; } return false;
    }

    static readonly bool WHY = env("RC_name_why") == "1";
    public static readonly bool ON = env("RC_name") == "1";
    /// <summary>the variables that get no name</summary>
    public static string mark(string text) {
        Src s; try { s = new Src(text); } catch (Exception) { return text; } var set = new Dictionary<string, (int n, string x)>(); foreach (string l in s.body) if (SET.match(l) is { } m) set[m.g(1)] = (set.TryGetValue(m.g(1), out var o) ? o.n + 1 : 1, m.g(2));
        string body = string.Join("\n", s.body); bool any = false;
        for (int i = 0; i < s.decl.Count; i++) {
            if (DECL.match(s.decl[i]) is not { } d || d.g(1) is { Length: > 0 } || d.g(3) is not ("P" or "s8" or "u8") || d.g(5) != "" || !set.TryGetValue(d.g(4), out var w) || w.n != 1 || !address(w.x)) continue; string v = d.g(4);
            if (count(v, body) < 3 || writes(v, body.Replace($"{v} = {w.x};", ""))) continue; s.decl[i] = "register " + s.decl[i]; any = true;
        }
        for (int i = 0; i < s.body.Count; i++) if (s.body[i].StartsWith("{ ")) {                    // the scope of an expanded function: what is set first in it are the parameters that were not replaced
                var D = scope(s.body[i]); if (D is null) continue; var given = new HashSet<string>(); for (int j = i + 1; j < s.body.Count && SET.match(s.body[j]) is { } m && D.Any(z => z.g(4) == m.g(1)) && given.Add(m.g(1)); j++) ;
                var H = D.Select(z => (given.Contains(z.g(4)) && z.g(5) == "" && z.g(1) == "" && set[z.g(4)].n == 1 && !writes(z.g(4), body.Replace($"{z.g(4)} = {set[z.g(4)].x};", "")) ? "register " : "") + z.g(0)).ToList(); string now = "{ " + string.Join(" ", H); if (now.Contains("register ")) { s.body[i] = now; any = true; }
            }
        return any ? s.text() : text;
    }
    /// <summary>a list that comes from the compiler says which variables have no name; the ones the printer made a function for itself are gone from the text by now.  Marked is what a function of ours gives back as a variable: set once, by
    /// something calculated or read from memory (a plain variable, a constant or the address of a variable goes into the places of the parameter, ExamineInlinee 100bb180), and never written again</summary>
    public static string marked(string text, HashSet<string> names) {
        Src s; try { s = new Src(text); } catch (Exception) { return text; } string body = string.Join("\n", s.body); bool any = false;
        bool fits(M d) {
            string v = d.g(4); if (d.g(1) != "" || d.g(5) != "" || !names.Contains(v)) return false; var w = s.body.Select(l => SET.match(l)).Where(m => m is not null && m.g(1) == v).ToList(); if (w.Count != 1) return false; string x = w[0]!.g(2);
            return !PLAIN.Is(CASTS.sub("", x)) && count(v, body) > 2 && !writes(v, body.Replace($"{v} = {x};", ""));
        }
        for (int i = 0; i < s.decl.Count; i++) if (DECL.match(s.decl[i]) is { } d && fits(d)) { s.decl[i] = "register " + s.decl[i]; any = true; }
        for (int i = 0; i < s.body.Count; i++) if (s.body[i].StartsWith("{ ") && scope(s.body[i]) is { } D && D.Any(fits)) { s.body[i] = "{ " + string.Join(" ", D.Select(d => (fits(d) ? "register " : "") + d.g(0))); any = true; }
        return any ? s.text() : text;
    }
    public static readonly bool STEPS = env("RC_nameless") == "1";
    /// <summary>steps of the search: a variable of the text loses its name or gets it back, and every step that makes a variable for an address or an expression also makes one without a name (M: those steps)</summary>
    public static Lst<(string, string, Alt)> alternatives(Src s, Lst<(string, string, Alt)> M) {
        Lst<(string, string, Alt)> R = []; string body = string.Join("\n", s.body);
        foreach (string d0 in s.decl) if (DECL.match(d0) is { } d && d.g(4)[0] == 'v' && d.g(5) == "") {
            string v = d.g(4); if (d.g(1) != "") { R.Add(("nameless", "a name for " + v, turned(v, false))); continue; }
            var w = s.body.Select(l => SET.match(l)).Where(m => m is not null && m.g(1) == v).ToList(); if (w.Count != 1 || PLAIN.Is(CASTS.sub("", w[0]!.g(2))) || count(v, body) < 3 || writes(v, body.Replace($"{v} = {w[0]!.g(2)};", ""))) continue; R.Add(("nameless", "no name for " + v, turned(v, true)));
        }
        foreach (var (kind, nam, g) in M) if (kind is "part" or "base" or "expr" or "share" or "name" && !nam.Contains(" wall")) R.Add(("nameless", "nameless: " + nam, s0 => {
            if (g(s0) is not { } t) return null; bool any = false; var had = s0.decl.ToHashSet(); if (ReferenceEquals(t, s0)) return null;
            for (int i = 0; i < t.decl.Count; i++) if (!had.Contains(t.decl[i]) && DECL.match(t.decl[i]) is { } d && d.g(1) == "" && d.g(5) == "") { t.decl[i] = "register " + t.decl[i]; any = true; }
            for (int i = 0; i < t.body.Count; i++) if (t.body[i].StartsWith("auto v") && !s0.body.Contains(t.body[i])) { t.body[i] = "register " + t.body[i]; any = true; }
            return any ? t : null;
        }));
        return R;
    }
    static Alt turned(string v, bool on) => s => { var o = s.copy(); for (int i = 0; i < o.decl.Count; i++) if (DECL.match(o.decl[i]) is { } d && d.g(4) == v && d.g(1) != "" != on) { o.decl[i] = on ? "register " + o.decl[i] : o.decl[i]["register ".Length..]; return o; } return null; };
    static readonly Rx AUTO = re.compile(@"^register auto (v\d+) = ");
    static readonly Rx PLAIN = re.compile(@"^(?:&?\(?[av]\d+\)?(?:\.\w+)*|-?[\dx.a-fA-FuUlL]+|\(\w+\)-?[\dx.a-fA-F]+)$");
    /// <summary>the variables declared at the start of a block</summary>
    static List<M>? scope(string line) { var D = line[2..].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(d => DECL.match(d.Trim() + ";")).ToList(); return D.Count == 0 || D.Any(d => d is null) ? null : D!; }
    static bool writes(string v, string t) => re.compile($@"(?<![\w.>]){v}\b(?:\.\w+|\[[^\]]*\])*\s*(?:=(?!=)|\+\+|--|[-+*/&|^%]=|<<=|>>=)|(?:\+\+|--)\s*\(?{v}\b|(?<![&\w)] )(?<!&)&{v}\b").Has(t);

    /// <summary>the text the compiler gets</summary>
    public static string expand(string text) {
        if (!text.Contains(" register ")) return text; var s = new Src(text); var type = new Dictionary<string, (string t, string dim, string decl)>(); var open = new HashSet<string>();
        for (int i = 0; i < s.decl.Count; i++) if (DECL.match(s.decl[i]) is { } d) { if (d.g(1) is { Length: > 0 }) { open.Add(d.g(4)); s.decl[i] = s.decl[i]["register ".Length..]; } type[d.g(4)] = (d.g(3), d.g(5), s.decl[i]); }
        string head = s.head[-1L]; if (HEAD.match(head) is { } h) foreach (string p in pieces(h.g(2))) if (PARAM.match(p) is { } q) type[q.g(2)] = (q.g(1), "", "");
        string result = HEAD.match(head) is { } h2 ? h2.g(1).Replace("extern \"C\"", "").Trim() : ""; var made = new List<string>(); var byref = new Dictionary<string, List<bool>>(); var root = rcalt.parse(s.body); int k = 0;

        foreach (string l in s.body) if (l.StartsWith("{ ") && scope(l) is { } D) foreach (var d in D) { if (d.g(1) != "") open.Add(d.g(4)); string bare = d.g(0)[d.g(1).Length..]; type[d.g(4)] = (d.g(3), d.g(5), bare); }
        for (int i = 0; i < s.body.Count; i++) if (AUTO.match(s.body[i]) is { } q) { open.Add(q.g(1)); type[q.g(1)] = ("T_", "", ""); }
        s.body = new(s.body.Select(l => l.StartsWith("{ ") ? l.Replace("register ", "") : l.StartsWith("register auto ") ? l["register auto ".Length..] : l)); root = rcalt.parse(s.body);
        void flat(Lst<Nd> L) { for (int i = 0; i < L.Count; i++) if (L[i].block) { flat(L[i].b!); if (L[i].e is not null) flat(L[i].e!); if (L[i].h == "{ ;") { var b = L[i].b!; L.RemoveAt(i); L.InsertRange(i, b); i += (int)b.Count - 1; } } }
        flat(root);                                                         // a scope whose variables all went into a function of the printer
        void gone(string w) { type.Remove(w); s.decl = new(s.decl.Where(d => !(DECL.match(d) is { } q && q.g(4) == w))); void drop(Lst<Nd> L) { foreach (var n in L) if (n.block) { if (n.h.StartsWith("{ ") && scope(n.h) is { } D && D.Any(d => d.g(4) == w)) { var K = D.Where(d => d.g(4) != w).Select(d => d.g(0)).ToList(); n.h = K.Count == 0 ? "{" : "{ " + string.Join(" ", K); } drop(n.b!); if (n.e is not null) drop(n.e); } } drop(root); }
        void turn(Lst<Nd> L) {
            foreach (var n in L) if (n.block) { turn(n.b!); if (n.e is not null) turn(n.e); }
            for (int i = L.Count - 1; i >= 0; i--) if (L[i].line && SET.match(L[i].h) is { } m && open.Contains(m.g(1)) && region(L, i, m.g(1), m.g(2)) is { } call) { L[i] = new Nd(call.text); L.RemoveRange(i + 1, call.n); }
        }
        (string, int)? no(int why, string v) { if (WHY) Console.Error.WriteLine($"rcname: {v} refused, test {why}"); return null; }
        (string text, int n)? region(Lst<Nd> L, int i, string v, string x) {
            int last = -1; for (int j = i + 1; j < L.Count; j++) if (all([L[j]]).Any(l => word(v, l))) last = j; if (last < 0) return no(1, v); var R = new Lst<Nd>(L.Skip(i + 1).Take(last - i)); var T = all(R).ToList(); string joined(IEnumerable<string> Z) => string.Join("\n", Z.Select(l => l.StartsWith("{ ") ? "{" : l)); string body = joined(T), whole = joined(all(root));
            if (count(v, whole) != count(v, body) + 1 || body.Contains("__asm") || word("this", body) || R.Any(n => n.line && (n.h.StartsWith("case ") || n.h.StartsWith("default:")))) return no(2, v);
            bool returns = false; if (LEAVE.Has(body)) { if (!ReferenceEquals(L, root) || last != L.Count - 1 || T.Count(LEAVE.Has) != 1 || !R[^1].line || !R[^1].h.StartsWith("return ")) return no(3, v); returns = true; }
            var labels = T.Select(l => LABEL.match(l)).Where(q => q is not null).Select(q => q!.g(1)).ToHashSet(); if (T.SelectMany(l => GOTO.findall(l)).Any(g => !labels.Contains(g))) return no(4, v); foreach (string g in labels) if (count("goto " + g, whole) != count("goto " + g, body)) return no(5, v); if (!stays(R, false, false)) return no(6, v);
            var par = new List<string> { type[v].t + " " + v }; var arg = new List<string> { x }; var own = new List<string>(); var refs = new List<bool> { false };
            foreach (string w in WORD.findall(body).Select(z => (string)z).Where(z => z != v).Distinct().OrderBy(z => (z[0], int.Parse(z[1..])))) {
                if (!type.TryGetValue(w, out var t)) { if (count(w, whole) != count(w, body)) return no(7, v); continue; }
                if (T.Any(l => l.StartsWith("{ ") && scope(l) is { } D && D.Any(d => d.g(4) == w))) continue; if (w[0] == 'v' && s.decl.Contains(t.decl) && count(w, whole) == count(w, body)) { own.Add(t.decl); continue; }
                bool by = t.dim != "" || !(t.t is "P" or "s8" or "u8" or "s4" or "u4" or "s2" or "u2" or "s1" or "u1" or "f4" or "f8" or "bool") || writes(w, body) || T.Any(l => given(l, w)); par.Add(by ? t.dim != "" ? $"{t.t} (&{w}){t.dim}" : $"{t.t}& {w}" : $"{t.t} {w}"); arg.Add(w); refs.Add(by);
            }
            string name = $"nf{++k}"; byref[name] = refs; made.Add($"{(type[v].t == "T_" ? "template<class T_> " : "")}static __forceinline {(returns ? result : "void")} {name}({string.Join(", ", par)})\n{{\n{string.Concat(own.Concat(T).Select(l => (LABEL.Is(l) ? "" : "    ") + l + "\n"))}}}"); foreach (string w in own.Select(d => DECL.match(d)!.g(4))) gone(w); gone(v); return ($"{(returns ? "return " : "")}{name}({string.Join(", ", arg)});", last - i);
        }
        bool given(string l, string w) {                                     // does a function made before write it?
            foreach (string f in OWN.findall(l).Select(z => ((string)z)[..^1])) { int at = l.IndexOf(f + "("); var A = pieces(l[(at + f.Length + 1)..l.LastIndexOf(')')]); for (int j = 0; j < A.Count; j++) if (A[j].Trim() == w && byref[f][j]) return true; } return false;
        }
        static bool stays(Lst<Nd> L, bool loop, bool turnout) => L.All(n => n.line ? !(n.h == "break;" && !loop && !turnout) && !(n.h == "continue;" && !loop) : !((re.compile(@"\bbreak;").Has(n.h) && !loop && !turnout) | (re.compile(@"\bcontinue;").Has(n.h) && !loop)) && stays(n.b!, loop || LOOP.Is(n.h), turnout || n.h.StartsWith("switch")) && (n.e is null || stays(n.e, loop, turnout)));
        turn(root); if (made.Count == 0) return s.text(); s.body = rcalt.lines(root); var H = s.head.Cut(null, -1); if (!H.Any(l => l.StartsWith("#pragma inline_depth"))) H.Add("#pragma inline_depth(255)"); foreach (string f in made) foreach (string l in f.Split('\n')) H.Add(l); H.Add(head); s.head = H; return s.text();
    }
    /// <summary>a list between commas, commas in brackets do not count</summary>
    static List<string> pieces(string x) { var R = new List<string>(); int d = 0, a = 0, angle = 0; for (int i = 0; i < x.Length; i++) { if (x[i] is '(' or '[' or '{' || x[i] == '<' && i > 0 && char.IsLetterOrDigit(x[i - 1])) { if (x[i] == '<') angle++; d++; } else if (x[i] is ')' or ']' or '}' || x[i] == '>' && angle > 0 && x[i - 1] != '-') { if (x[i] == '>') angle--; d--; } else if (x[i] == ',' && d == 0) { R.Add(x[a..i]); a = i + 1; } } if (x.Trim() != "") R.Add(x[a..]); return R; }
}
