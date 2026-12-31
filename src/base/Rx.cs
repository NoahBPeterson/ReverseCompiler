// Regular expressions with the names and the results of Python's re.
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>a match.  m[1], m["name"]: the text of a group, null when it took no part</summary>
public sealed class M {
    readonly System.Text.RegularExpressions.Match? m; readonly Rx r; public readonly string s; readonly int at, len;   // m null: a word found without a regular expression
    internal M(System.Text.RegularExpressions.Match m, Rx r, string s) { this.m = m; this.r = r; this.s = s; }
    internal M(int at, int len, Rx r, string s) { this.at = at; this.len = len; this.r = r; this.s = s; }
    Group G(int g) => m is null || g < 0 || g >= m.Groups.Count ? throw new IndexError("no such group") : m.Groups[g];
    int N(string name) => r.names.TryGetValue(name, out int g) ? g : throw new IndexError("no such group");
    /// <summary>m.group(g) that can be None</summary>
    public string? this[int g] => m is null && g == 0 ? s.Substring(at, len) : G(g) is { Success: true } x ? x.Value : null;
    public string? this[string name] => this[N(name)];
    /// <summary>m.group(g) of a group that always takes part (InvalidOperation otherwise)</summary>
    public string g(int g = 0) => this[g] ?? throw new TypeError($"group {g} took no part in the match");
    public string g(string name) => this[name] ?? throw new TypeError($"group {name} took no part in the match");
    /// <summary>m.start(g), -1 when the group took no part</summary>
    public long start(int g = 0) => m is null && g == 0 ? at : G(g) is { Success: true } x ? x.Index : -1;
    public long end(int g = 0) => m is null && g == 0 ? at + len : G(g) is { Success: true } x ? x.Index + x.Length : -1;
    public (long, long) span(int g = 0) => (start(g), end(g));
    /// <summary>m.groups()</summary>
    public Lst<string?> groups() { var L = new Lst<string?>(); if (m is not null) for (int i = 1; i < m.Groups.Count; i++) L.Add(this[i]); return L; }
    /// <summary>m.groups(dflt)</summary>
    public Lst<string> groups(string dflt) => new(groups().Select(x => x ?? dflt));
    /// <summary>m.lastindex: the group that closed last, null when none took part</summary>
    public long? lastindex { get { long? b = null; if (m is not null) for (int i = 1; i < m.Groups.Count; i++) if (m.Groups[i].Success && (b is not long k || end(i) > end((int)k) || end(i) == end((int)k) && r.closed[i] > r.closed[(int)k])) b = i; return b; } }
    /// <summary>m.expand(template)</summary>
    public string expand(string t) => r.Template(t)(this);
    // `var (a, b) = m`: the first groups
    public void Deconstruct(out string? a, out string? b) => (a, b) = (this[1], this[2]);
    public void Deconstruct(out string? a, out string? b, out string? c) => (a, b, c) = (this[1], this[2], this[3]);
    public void Deconstruct(out string? a, out string? b, out string? c, out string? d) => (a, b, c, d) = (this[1], this[2], this[3], this[4]);
    public void Deconstruct(out string? a, out string? b, out string? c, out string? d, out string? e) => (a, b, c, d, e) = (this[1], this[2], this[3], this[4], this[5]);
}

/// <summary>a compiled pattern (re.compile)</summary>
public sealed class Rx {
    public readonly string pattern; public readonly Dictionary<string, int> names = [];
    internal readonly Dictionary<int, int> closed = [];                                   // group -> which one its closing bracket is
    readonly string net; readonly RegexOptions opt; int uses;
    Regex? search_, match_, full_;
    readonly Dictionary<string, Func<M, string>> templates = [];

    public Rx(string pattern, long flags = 0) {
        this.pattern = pattern; opt = RegexOptions.CultureInvariant;
        if ((flags & re.I) != 0) opt |= RegexOptions.IgnoreCase; if ((flags & re.M) != 0) opt |= RegexOptions.Multiline; if ((flags & re.S) != 0) opt |= RegexOptions.Singleline;
        net = Net(pattern); (needle, word) = Needle(pattern, flags);
    }
    /// <summary>needle: a piece of text every match contains (null: none known), looked for before a regular expression is made or run.  word: the pattern is nothing but \b, a name and \b, which needs no regular expression</summary>
    readonly string? needle; readonly bool word;
    static readonly bool CHECK = Environment.GetEnvironmentVariable("RC_RXCHECK") == "1";
    static bool W(char c) => c == '_' || char.IsLetterOrDigit(c);
    static (string?, bool) Needle(string p, long flags) {
        if ((flags & re.I) != 0 || p.Contains("(?i") || p.Contains("(?x")) return (null, false);
        if (p.Length > 4 && p.StartsWith("\\b", StringComparison.Ordinal) && p.EndsWith("\\b", StringComparison.Ordinal) && p.AsSpan(2, p.Length - 4) is var mid && !mid.ContainsAnyExcept(NAME)) return (mid.ToString(), true);
        string best = ""; var run = new StringBuilder(); int deep = 0; void flush() { if (run.Length > best.Length) best = run.ToString(); run.Clear(); }
        for (int i = 0; i < p.Length; i++) {
            char c = p[i];
            if (c == '\\') {
                if (++i >= p.Length) return (null, false); char d = p[i];
                if (char.IsLetterOrDigit(d) || deep > 0) {
                    flush();                                                          // an escape with an argument: the argument is no text of the match (review 6: `\xNN` gave "NN")
                    if (d == 'x') i += 2; else if (d == 'u') i += 4; else if (d == 'c') i += 1;
                    else if (d is 'k' or 'p' or 'P' && i + 1 < p.Length && p[i + 1] is '<' or '\'' or '{') { char close = p[i + 1] == '<' ? '>' : p[i + 1] == '{' ? '}' : '\''; int e = p.IndexOf(close, i + 2); if (e < 0) return (null, false); i = e; }
                    else if (char.IsDigit(d)) while (i + 1 < p.Length && char.IsDigit(p[i + 1])) i++;
                } else run.Append(d);
                continue;
            }
            if (c == '[') { flush(); i++; if (i < p.Length && p[i] == '^') i++; if (i < p.Length && p[i] == ']') i++; while (i < p.Length && p[i] != ']') i += p[i] == '\\' ? 2 : 1; continue; }
            if (c == '(') { flush(); deep++; continue; } if (c == ')') { deep--; run.Clear(); continue; }
            if (deep > 0) continue; if (c == '|') return (null, false);
            if (c is '.' or '^' or '$') flush(); else if (c == '+') flush(); else if (c is '*' or '?' or '{') { if (run.Length > 0) run.Length--; flush(); if (c == '{') while (i < p.Length && p[i] != '}') i++; } else run.Append(c);
        }
        flush(); return (best.Length == 0 ? null : best, false);
    }
    static readonly System.Buffers.SearchValues<char> NAME = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");
    /// <summary>can no match begin at or behind pos?</summary>
    bool none(string s, long pos) {
        if (needle is null || s.AsSpan((int)Math.Clamp(pos, 0, s.Length)).IndexOf(needle) >= 0) return false;
        if (CHECK && S.Match(s, (int)Math.Clamp(pos, 0, s.Length)).Success) throw new InvalidOperationException($"Rx: '{needle}' is not in every match of {pattern}: {s}"); return true;
    }
    /// <summary>the next place of the word at or behind p, -1: none</summary>
    int next(string s, int p) {
        for (; (p = s.IndexOf(needle!, p, StringComparison.Ordinal)) >= 0; p++) if ((p == 0 || !W(s[p - 1])) && (p + needle!.Length == s.Length || !W(s[p + needle.Length]))) return p; return -1;
    }
    int find(string s, long pos) { int p = (int)Math.Clamp(pos, 0, s.Length), at = next(s, p); if (CHECK && (S.Match(s, p) is { Success: true } m ? m.Index : -1) != at) throw new InvalidOperationException($"Rx: word {needle} in {s}"); return at; }
    /// <summary>Python's way of writing a pattern as .NET's: named groups become numbered ones (.NET numbers them after the others), \Z, {,n}, (?P=n)</summary>
    string Net(string p) {
        var b = new StringBuilder(p.Length + 8); int g = 0; bool cls = false; var open = new Stack<int>();
        for (int i = 0; i < p.Length; i++) {
            char c = p[i];
            if (c == '\\' && i + 1 < p.Length) {
                char d = p[++i];
                if (d == 'Z' && !cls) b.Append("\\z");
                else if (d == '_') b.Append('_');
                else if (d == '\'' || d == '"') b.Append(d);
                else if (d is >= '1' and <= '9' && !cls) { int k = d - '0'; if (i + 1 < p.Length && char.IsAsciiDigit(p[i + 1])) k = k * 10 + p[++i] - '0'; b.Append("\\k<").Append(k).Append('>'); }
                else b.Append('\\').Append(d);
            }
            else if (cls) { if (c == ']') cls = false; else if (c == '[') { b.Append("\\["); continue; } b.Append(c); }
            else if (c == '[') { cls = true; b.Append(c); if (i + 1 < p.Length && p[i + 1] == '^') b.Append(p[++i]); if (i + 1 < p.Length && p[i + 1] == ']') { b.Append("\\]"); i++; } }
            else if (c == '(') {
                if (i + 1 < p.Length && p[i + 1] == '?') {
                    if (string.CompareOrdinal(p, i, "(?P<", 0, 4) == 0) { int e = p.IndexOf('>', i); names[p[(i + 4)..e]] = ++g; open.Push(g); b.Append('('); i = e; }
                    else if (string.CompareOrdinal(p, i, "(?P=", 0, 4) == 0) { int e = p.IndexOf(')', i); b.Append("\\k<").Append(names[p[(i + 4)..e]]).Append('>'); i = e; }
                    else { open.Push(0); b.Append(c); }
                }
                else { open.Push(++g); b.Append(c); }
            }
            else if (c == ')') { if (open.TryPop(out int k) && k > 0) closed[k] = i; b.Append(c); }
            else if (c == '{' && i + 1 < p.Length && p[i + 1] == ',') b.Append("{0");
            else b.Append(c);
        }
        return b.ToString();
    }
    // a pattern used often is compiled to code, a pattern made for one name is not
    Regex Get(ref Regex? r, string pre, string post) {
        if (r is not null && uses != 300) { uses++; return r; }
        uses++; return r = new Regex(pre + net + post, uses > 300 ? opt | RegexOptions.Compiled : opt);
    }
    Regex S => Get(ref search_, "", ""); Regex A => Get(ref match_, "\\G(?:", ")"); Regex Z => Get(ref full_, "\\G(?:", ")\\z");
    M? Of(Regex r, string s, long pos) { var m = r.Match(s, (int)Math.Clamp(pos, 0, s.Length)); return m.Success ? new M(m, this, s) : null; }

    /// <summary>p.match(s, pos): at that place</summary>
    public M? match(string s, long pos = 0) => none(s, pos) ? null : Of(A, s, pos);
    public M? search(string s, long pos = 0) => word ? find(s, pos) is >= 0 and var at ? new M(at, needle!.Length, this, s) : null : none(s, pos) ? null : Of(S, s, pos);
    public M? fullmatch(string s) => none(s, 0) ? null : Of(Z, s, 0);
    public bool Is(string s) => !none(s, 0) && A.IsMatch(s, 0);
    public bool Has(string s) => word ? find(s, 0) >= 0 : !none(s, 0) && S.IsMatch(s);
    public IEnumerable<M> finditer(string s, long pos = 0) {
        if (word) { for (int p = find(s, pos); p >= 0; p = find(s, p + needle!.Length)) yield return new M(p, needle!.Length, this, s); yield break; }
        if (none(s, pos)) yield break;
        for (var m = S.Match(s, (int)Math.Clamp(pos, 0, s.Length)); m.Success; m = m.NextMatch()) yield return new M(m, this, s);
    }
    /// <summary>p.findall(s) of a pattern with one group or none; a group that took no part gives ""</summary>
    public Lst<string> findall(string s, long pos = 0) { var L = new Lst<string>(); foreach (var m in finditer(s, pos)) { var q = m.groups(); L.Add(q.Count switch { 0 => m.g(), 1 => q[0] ?? "", _ => throw new TypeError("findall with more than one group: use findall2 / findall3 / finditer") }); } return L; }
    public Lst<(string, string)> findall2(string s) => new(finditer(s).Select(m => (m[1] ?? "", m[2] ?? "")));
    public Lst<(string, string, string)> findall3(string s) => new(finditer(s).Select(m => (m[1] ?? "", m[2] ?? "", m[3] ?? "")));
    public string sub(Func<M, string> f, string s, long count = 0) => subn(f, s, count).Item1;
    public (string, long) subn(Func<M, string> f, string s, long count = 0) {
        StringBuilder? b = null; int p = 0; long n = 0;
        foreach (var m in finditer(s)) { if (count > 0 && n == count) break; b ??= new(); b.Append(s, p, (int)m.start() - p).Append(f(m)); p = (int)m.end(); n++; }
        return b is null ? (s, 0) : (b.Append(s, p, s.Length - p).ToString(), n);
    }
    /// <summary>p.sub(template, s, count): \1, \g&lt;1>, \g&lt;name>, \\, \n in the template</summary>
    public string sub(string t, string s, long count = 0) => subn(Template(t), s, count).Item1;
    public (string, long) subn(string t, string s, long count = 0) => subn(Template(t), s, count);
    internal Func<M, string> Template(string t) {
        if (!t.Contains('\\')) return _ => t;
        lock (templates) {
            if (templates.TryGetValue(t, out var f)) return f;
            var L = new List<object>(); var b = new StringBuilder();
            void Put(int g) { if (b.Length > 0) { L.Add(b.ToString()); b.Clear(); } L.Add(g); }
            for (int i = 0; i < t.Length; i++) {
                if (t[i] != '\\' || i + 1 == t.Length) { b.Append(t[i]); continue; }
                char c = t[++i];
                if (c == 'g') { int e = t.IndexOf('>', i); string n = t[(i + 2)..e]; Put(int.TryParse(n, out int k) ? k : names.TryGetValue(n, out k) ? k : throw new IndexError("unknown group name " + n)); i = e; }
                else if (c == '0') b.Append('\0');
                else if (char.IsAsciiDigit(c)) { int k = c - '0'; if (i + 1 < t.Length && char.IsAsciiDigit(t[i + 1])) k = k * 10 + t[++i] - '0'; Put(k); }
                else b.Append(c switch { 'n' => "\n", 't' => "\t", 'r' => "\r", 'f' => "\f", 'v' => "\v", 'a' => "\a", 'b' => "\b", '\\' => "\\", _ => char.IsAsciiLetter(c) ? throw new ValueError("bad escape \\" + c) : "\\" + c });
            }
            if (b.Length > 0) L.Add(b.ToString());
            return templates[t] = m => string.Concat(L.Select(x => x is int g ? m[g] ?? "" : (string)x));
        }
    }
    /// <summary>p.split(s, max): groups come into the list, null when they took no part</summary>
    public Lst<string?> split(string s, long max = 0) {
        var L = new Lst<string?>(); int p = 0; long n = 0;
        foreach (var m in finditer(s)) { if (max > 0 && n == max) break; L.Add(s[p..(int)m.start()]); L.AddRange(m.groups()); p = (int)m.end(); n++; }
        L.Add(s[p..]); return L;
    }
}

/// <summary>module re: the functions with a pattern as text; compiled patterns are kept</summary>
public static class re {
    public const long I = 1, M = 2, S = 4;
    static readonly ConcurrentDictionary<(string, long), Rx> kept = new();
    public static Rx compile(string p, long flags = 0) {
        if (kept.TryGetValue((p, flags), out var r)) return r;
        if (kept.Count > 60000) kept.Clear();                           // patterns with names in them never end
        return kept[(p, flags)] = new Rx(p, flags);
    }
    public static M? match(string p, string s, long flags = 0) => compile(p, flags).match(s);
    public static M? search(string p, string s, long flags = 0) => compile(p, flags).search(s);
    public static M? fullmatch(string p, string s, long flags = 0) => compile(p, flags).fullmatch(s);
    public static IEnumerable<M> finditer(string p, string s, long flags = 0) => compile(p, flags).finditer(s);
    /// <summary>findall of a pattern with one group or none; findall2, findall3 for two and three</summary>
    public static Lst<string> findall(string p, string s, long flags = 0) => compile(p, flags).findall(s);
    public static Lst<(string, string)> findall2(string p, string s, long flags = 0) => compile(p, flags).findall2(s);
    public static Lst<(string, string, string)> findall3(string p, string s, long flags = 0) => compile(p, flags).findall3(s);
    public static string sub(string p, string t, string s, long count = 0, long flags = 0) => compile(p, flags).sub(t, s, count);
    public static string sub(string p, Func<M, string> f, string s, long count = 0, long flags = 0) => compile(p, flags).sub(f, s, count);
    public static (string, long) subn(string p, string t, string s, long count = 0, long flags = 0) => compile(p, flags).subn(t, s, count);
    public static Lst<string?> split(string p, string s, long max = 0, long flags = 0) => compile(p, flags).split(s, max);
    /// <summary>re.escape: a backslash before the special characters</summary>
    public static string escape(string s) {
        if (s.AsSpan().IndexOfAny("()[]{}?*+-|^$\\.&~# \t\n\r\v\f") < 0) return s;
        var b = new StringBuilder(); foreach (char c in s) { if ("()[]{}?*+-|^$\\.&~# \t\n\r\v\f".Contains(c)) b.Append('\\'); b.Append(c); } return b.ToString();
    }
}
