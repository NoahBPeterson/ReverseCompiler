/// <summary>rcbase: small helpers shared by the reader's tools.
/// 
/// target_name(addr, src)   name of the function a source text defines for this address
/// fnsize(addr)             size of the function in the checker's index
/// true_source(addr)        a known source of the function, or None
/// flags_for(addr)          compiler flags of a function: stored (data/flags.json), else measured with its known source, else read from its code
/// code_lines(lines)        indices of the statement lines inside function bodies</summary>
public static partial class rcbase {
    public static string A_FLAGS = rcpath.in_project("data/flags.json");
    static readonly Dict<string, Val> _FLAGS = new();
    static readonly Dict<string, long> _FNSIZE = new();

    // rcbase.py:19
    public static string A(Val addr) => hex(int128(str(addr), 16));
    // rcbase.py:23
    public static string base_name(string n) {
        long depth = 0; var r = new System.Text.StringBuilder();
        foreach (char ch in n) {
            if (ch == '<') depth++;
            else if (ch == '>') depth--;
            else if (depth == 0) r.Append(ch);
        }
        return r.ToString().Split("::")[^1].Strip();
    }
    // rcbase.py:36
    public static long? fnsize(Val a) {
        if (_FNSIZE.Count == 0)
            foreach (var f in Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions").Select(q => q.As<Obj>()!)) _FNSIZE[f.Str("address").ToLowerInvariant()] = f.Long("size");
        return _FNSIZE.TryGet(A(a), out long n) ? n : null;
    }
    static readonly Rx _DEF = re.compile(@"(?m)^[^\s#/}][^;\n]*?\b([A-Za-z_][\w:~]*)\s*\([^;{]*\)\s*(?:const\s*)?\n?\{");
    static readonly Rx _NODEF = re.compile(@"\s*(struct|class|union|namespace|enum|extern|typedef|template)\b");
    /// <summary>FUN_&lt;addr> when the source defines it, else the last component of the last column-0 definition (an answer
    /// that names the target by its real name; as permuter._target_name; review 2026-12-02 section 4).</summary>
    // rcbase.py:43
    public static string _guess_name(Val addr, string src) {
        string f = "FUN_" + A(addr).Cut(2);
        if (re.search(@"\b" + f + @"\s*\(", src) is not null) return f;
        var ms = new Lst<M>(_DEF.finditer(src).Where(m => _NODEF.match(m.g(0)) is null));
        return ms.Count > 0 ? ms[-1].g(1).Split("::")[^1] : f;
    }
    /// <summary>FUN_&lt;addr> when the source defines it, else the PDB name's last component when the source defines that (a
    /// template definition `name&lt;...>(...)` too, which c2hint's pattern misses), else c2hint's guess.</summary>
    // rcbase.py:54
    public static string target_name(string addr, string src) {
        string f = "FUN_" + A(addr).Cut(2);
        if (re.search(@"\b" + f + @"\s*\(", src) is not null) return f;
        var nm = (pdbfull.get(A(addr)) ?? new()).Get("name");
        string n = base_name(on(nm) ? (string)nm : "");
        if (n == "operator()" || n.StartsWith("operator", StringComparison.Ordinal)) {
            // a call operator (a lambda the draft writes as a named class): its decorated prefix ??R<Class>@@, which
            // listing_proc / func_match find as a substring (2026-12-18: "no listing for operator()")
            var m = re.search(@"\b(\w+)::operator\s*\(\s*\)\s*\(", src);
            if (m is not null && n == "operator()") return $"??R{m.g(1)}@@";
        }
        if (n != "" && re.search(@"(?m)^[^;\n]*\b" + re.escape(n) + @"\s*(<[^;{()]*>)?\s*\([^;]*$", src) is not null) return n;
        return _guess_name(A(addr), src);
    }
    // rcbase.py:73
    public static string? true_source(string addr) {
        foreach (var (k, s) in rctruth.truths(addr)) if (k.StartsWith("ours:", StringComparison.Ordinal)) return s;
        return null;
    }
    /// <summary>the flags under which the known source gives the game's bytes. A first question about a function compiles its source under every flag set
    /// its code allows (rcbench.guess_sets) and stores the answer; without a known source, or when no set fits, the first allowed set (not stored).</summary>
    // rcbase.py:79
    public static Lst<string> flags_for(string addr) {
        if (_FLAGS.Count == 0 && File.Exists(A_FLAGS)) foreach (var (k, v) in Json.load(A_FLAGS).As<Obj>()!.Items) _FLAGS[k] = v;
        if (_FLAGS.Has(addr)) return texts(_FLAGS[addr]);
        var G = rccmp.game(int64(addr, 16), rctruth.size_of(addr)!.Value);
        var sets = rcbench.guess_sets(addr, G);
        string? src = true_source(addr);
        foreach (var fl in on(src) ? sets : []) {
            if (fl.Any(f => f.StartsWith("/compiler:", StringComparison.Ordinal))) continue;
            rctruth.Built r;
            try { r = rctruth.build(addr, src!, new(fl), G); }
            catch (Exception) { continue; }                                          // a source this comparer cannot read
            if (r.ok && r.rows == 0) {
                _FLAGS[addr] = Val.Of(new Lst<Val>(fl.Select(f => (Val)f)));
                string tmp = $"{A_FLAGS}.{Environment.ProcessId}";
                save(tmp, Json.dumps(_FLAGS, 0));
                File.Move(tmp, A_FLAGS, true);
                break;
            }
        }
        return _FLAGS.Has(addr) && on(_FLAGS[addr]) ? texts(_FLAGS[addr]) : new(sets[0]);
    }
    static Lst<string> texts(Val v) => new(v.As<Lst<Val>>()!.Select(f => (string)f));
    static readonly Rx _WORD = re.compile(@"(return|case|default|break|continue|goto|else|public|private|protected)\b"), _INIT = re.compile(@"=\s*$"),
        _HEAD = re.compile(@"\)\s*(const)?\s*(throw\(\))?\s*$"), _TYPE = re.compile(@"(struct|class|union|enum|namespace)\b");
    /// <summary>Indices of statement lines inside function bodies (not struct / class / enum / namespace / initialiser
    /// blocks): a dead local may be inserted before each of them.</summary>
    // rcbase.py:110
    public static Lst<long> code_lines(Lst<string> L) {
        var r = new Lst<long>(); var stack = new Lst<bool>();
        string prev = "";
        foreach (var (i, l) in enumerate(L)) {
            string s = l.Strip();
            bool code = stack.Count > 0 && stack[-1];
            if (code && s.EndsWith(';') && l.Cut(0, 1) is " " or "\t" && _WORD.match(s) is null
                && (prev.EndsWith(';') || prev.EndsWith('{') || prev.EndsWith('}')) && !(s.StartsWith('}') || s.StartsWith('{') || s.StartsWith('#'))) r.Add(i);
            foreach (char ch in s) {
                if (ch == '{') {
                    string head = s.Cut(0, s.IndexOf('{')).Strip(); if (head == "") head = prev;
                    stack.Add(code ? _INIT.search(head) is null : _HEAD.search(head) is not null && _TYPE.match(head) is null);
                }
                else if (ch == '}' && stack.Count > 0) stack.Pop();
            }
            if (s != "") prev = s;
        }
        return r;
    }
}
