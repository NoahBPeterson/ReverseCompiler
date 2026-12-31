using System.Text.RegularExpressions;

/// <summary>Library functions the compiler knows by name.  CgiLowerIntrin 10151f20 turns the built-in functions it has no instructions for into a call of the library at the very end (CgiChangeToCall 10151710): the mathematical ones always, sqrt, floor and ceil unless the float model allows more,
/// the memory and string ones when the size is unknown or large.  In front of that the whole optimizer saw a built-in operation (tuple 0x553), not a call: it touches no variable, a memory function only what its arguments point at (WpaTupIsNoAliasIntrinsicCall 100cf840), and an argument is put in
/// where it is used.  So a call of such an import is written with its own name and the library's own types.  The name stands in the program's import table.
/// What the compiler would have expanded was no built-in function there: strcmp, strlen, strcpy, strcat and a memcmp of a constant size always (CgiStringCompare 1014ff60, CgiMemcmp), a memcpy up to 128 bytes (CgiMemcpy 10152e80), a memset in up to 9 pieces (CgiBestBlockIntrinExpansionMethod 101533f0):
/// a piece is 8 bytes for a pointer to char or short and else the alignment of the type pointed to, so a memset of 40 to 79 bytes that is a call had a pointer to something aligned to 4.
/// The value of a built-in memset or memcpy is its first argument, which the compiler makes again behind the call; so a call whose rax is read on was no built-in function and stays as it is (84 such first texts in the program: 76 exact as a plain call, 0 with the name)</summary>
public static class rccallee {
    static readonly bool ON = env("RC_CRTNAME") != "0";
    static readonly Dictionary<string, (string ret, string[] pars)> KNOWN = made();
    static Dictionary<string, (string, string[])> made() {
        var D = new Dictionary<string, (string, string[])>();
        foreach (string n in "sin cos tan asin acos atan sinh cosh tanh exp log log10 sqrt floor ceil".Split(' ')) { D[n] = ("double", ["double"]); D[n + "f"] = ("float", ["float"]); }
        foreach (string n in "pow fmod atan2".Split(' ')) { D[n] = ("double", ["double", "double"]); D[n + "f"] = ("float", ["float", "float"]); }
        D["memset"] = ("void*", ["void*", "int", "unsigned __int64"]); D["memcpy"] = ("void*", ["void*", "const void*", "unsigned __int64"]); D["memcmp"] = ("int", ["const void*", "const void*", "unsigned __int64"]); return D;
    }
    static readonly Regex PROTO = new(@"^extern ""C"" (?:__declspec\(\w+\) )*([\w ]+?\*?) FUN_([0-9a-f]+)\(([^()]*)\);[^\n]*$", RegexOptions.Multiline);
    static bool real(string t) => t is "f4" or "f8" or "float" or "double";
    /// <summary>the text with the names of the built-in library functions it calls</summary>
    public static string named(string text) {
        if (!ON) return text; var done = new Dictionary<string, string>(); var mem = new Dictionary<string, (string n, (string ret, string[] pars) k)>(); string r = PROTO.Replace(text, m => {
            string f = "FUN_" + m.Groups[2].Value; string? n = rcpe.called(int64(m.Groups[2].Value, 16)); if (n is null || !KNOWN.TryGetValue(n, out var k)) return m.Value; var P = m.Groups[3].Value.Split(',').Select(x => x.Trim()).Where(x => x != "").ToArray(); string ret = m.Groups[1].Value.Trim();
            // the call as it stands must hand over what the library function takes, the same kind of value in every place
            if (P.Length != k.pars.Length || P.Zip(k.pars).Any(q => real(q.First) != real(q.Second)) || ret != "void" && real(ret) != real(k.ret)) return m.Value;
            string decl = $"extern \"C\" {k.ret} __cdecl {n}({string.Join(", ", k.pars)});"; if (P.All(real)) { done[f] = n; return decl; }
            var C = calls(text, f); if (C.Count == 0 || C.All(c => pointer(n, c.args) is null)) return m.Value; mem[f] = (n, k); return m.Value + "\n" + decl;
        });
        foreach (var (f, n) in done) r = Regex.Replace(r, $@"\b{f}\b", n);
        foreach (var (f, (n, k)) in mem) foreach (var (at, end, A) in calls(r, f).AsEnumerable().Reverse()) if (pointer(n, A) is { } p) {
            string before = r[..at].TrimEnd(); bool alone = before.EndsWith(';') || before.EndsWith('{') || before.EndsWith('}') || before.EndsWith(')') && r[end..].StartsWith(";") && !before.EndsWith("(s8)"); if (!alone && n != "memcmp") continue; string c = $"{n}(({(n == "memset" ? p : k.pars[0])})({A[0]}), {(n == "memset" ? $"(int)({A[1]})" : $"({k.pars[1]})({A[1]})")}, (unsigned __int64)({A[2]}))";
            r = r[..at] + (alone ? c : $"((s4){c})") + r[end..];
        }
        return r;
    }
    /// <summary>type of the pointer a memory function that stayed a call was given; null: the compiler would have expanded it (so it was no built-in function there)</summary>
    static string? pointer(string n, List<string> A) {
        if (A.Count != 3) return null; if (!Regex.IsMatch(A[2], @"^\(?(?:0x[0-9a-fA-F]+|\d+)(?:u|ui64|i64)?\)?$")) return "void*"; string d = Regex.Match(A[2], @"0x[0-9a-fA-F]+|\d+").Value; long size = d.StartsWith("0x") ? Convert.ToInt64(d[2..], 16) : long.Parse(d);
        return n switch { "memcpy" => size > 128 ? "void*" : null, "memset" => size >= 80 ? "void*" : size >= 40 ? "int*" : null, _ => null };
    }
    /// <summary>the calls of a function in a text: start, end behind the bracket, arguments</summary>
    static List<(int at, int end, List<string> args)> calls(string t, string f) {
        var R = new List<(int, int, List<string>)>(); for (int i = t.IndexOf(f + "(", StringComparison.Ordinal); i >= 0; i = t.IndexOf(f + "(", i + 1, StringComparison.Ordinal)) {
            int line = t.LastIndexOf('\n', i) + 1; if (string.CompareOrdinal(t, line, "extern", 0, 6) == 0) continue; int d = 0, k = i + f.Length, from = k + 1; var A = new List<string>(); for (; k < t.Length; k++) { char c = t[k]; if (c == '(') d++; else if (c == ')' && --d == 0 || c == ',' && d == 1) { A.Add(t[from..k].Trim()); from = k + 1; if (c == ')') break; } } R.Add((i, k + 1, A));
        }
        return R;
    }
    /// <summary>rccallee FOLDER OUT: every text of a folder with the names; only the ones that change are written</summary>
    public static void main(Lst<string> argv) {
        if (argv[0] == "arms") { rcalt.armsof(argv[1]); return; }
        System.IO.Directory.CreateDirectory(argv[1]); int n = 0; foreach (string f in System.IO.Directory.GetFiles(argv[0], "0x*.cpp")) { string t = read(f), u = named(t); if (u == t) continue; n++; System.IO.File.WriteAllText(System.IO.Path.Combine(argv[1], System.IO.Path.GetFileName(f)), u); } print(n, "texts call a built-in library function");
    }
}
