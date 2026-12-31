using System.Text.RegularExpressions;

/// <summary>rctu: what the compiler knew of the callees in the same file (layer 05 with the program table; option RC_KNOWN=1).
///
/// c2 compiles a file callees first, wherever they stand in it (CgBuildCallGraph 10115bb0, CgBottomUpOrder 10136260; ch04 04.2,
/// MTDependencyGraph::MarkCalleesBottomupSafe 1010b320), and a caller knows every callee compiled before it: ItfBuildCallInterf 100d0d40
/// (ch05 05.7.14) takes the callee's summary in place of "touches everything" (memory read and written and through which parameters, parameters
/// that do not leave it, no throw, no return), and the inliner its size (04.9).  A text of one function declares every callee extern, so the
/// compiler sees none of them.
///
/// With RC_PROG naming a program table that has object files (built with the debug file) and RC_KNOWN=1, every direct callee in the caller's
/// object file whose first text is in the library (RC_LIBRARY) is put in front of the caller: its text in a namespace of its own (its own types
/// and declarations, C++ linkage, so nothing clashes with the caller's), its function made `__forceinline` there, and a definition of the
/// callee's own name with the caller's declared types that calls it, kept from expansion with `__declspec(noinline)` because the bytes show a
/// call.  The callee's summary is then the compiler's summary of that text.  Callees whose arguments or result change class (integer, float,
/// struct) between the two declarations are left extern.  Not verified on the compiler: that the summary of the library text equals the
/// original callee's.</summary>
public static class rctu {
    public static readonly bool ON = env("RC_KNOWN") == "1";
    static readonly string LIB = env("RC_LIBRARY") is { Length: > 0 } p && p != "0" ? rcpath.in_project(p) : "";
    static Dict<long, Lst<long>>? _SAME;
    static readonly object LOCK = new();

    /// <summary>direct callees of va in its own object file (program table RC_PROG with object files)</summary>
    public static Lst<long> same(long va) {
        if (rcprog.USE is null) return [];
        lock (LOCK) {
            if (_SAME is null) {
                var D = new Dict<long, Lst<long>>();
                using var c = rcprog.open(rcprog.USE);
                var obj = new Dict<long, string>();
                foreach (var r in c.rows("select addr, obj from fn where obj != ''")) obj[(long)r[0]] = (string)r[1];
                foreach (var r in c.rows("select distinct fn, target from call where kind = 'call'")) {
                    long f = (long)r[0], t = (long)r[1];
                    if (f != t && obj.TryGet(f, out var o) && obj.TryGet(t, out var q) && o == q) D.SetDefault(f, () => []).Add(t);
                }
                _SAME = D;
            }
            return _SAME.Get(va) ?? [];
        }
    }

    static readonly Regex DECL = new(@"^extern ""C"" (?:__declspec\(\w+\) )*(.+?) (FUN_[0-9a-f]+)\((.*)\);$", RegexOptions.Compiled),
        DEF = new(@"^extern ""C"" (?:__declspec\(\w+\) )*(.+?) rt_fn\((.*)\)$", RegexOptions.Compiled);

    /// <summary>integer, float, struct or void: the class an argument or result keeps through a cast</summary>
    static string cls(string t) {
        t = t.Trim();
        if (t == "void") return "void";
        if (t.EndsWith('*') || t is "P" or "PR" or "PC" or "PCR" or "PF") return "i";
        if (t is "f4" or "f8") return "f";
        if (t is "s1" or "s2" or "s4" or "s8" or "u1" or "u2" or "u4" or "u8" or "bool") return "i";
        return "s";
    }
    /// <summary>the type t of the library text, named from outside its namespace ns</summary>
    static string qualify(string t, string ns) {
        string bare = t.TrimEnd('*', ' ');
        if (bare is "s1" or "s2" or "s4" or "s8" or "u1" or "u2" or "u4" or "u8" or "f4" or "f8" or "P" or "PR" or "PC" or "PCR" or "PF" or "bool" or "void" or "char" or "int") return t;   // the common typedefs: the reader's compile moves them in front of all texts (rcbatch.parts)
        return t.StartsWith("struct ") ? "struct " + ns + "::" + t[7..] : t.StartsWith("union ") ? "union " + ns + "::" + t[6..] : ns + "::" + t;
    }
    static Lst<string> types(string pars) {
        var L = new Lst<string>(); if (pars.Trim() is "" or "void") return L;
        foreach (string x in pars.Split(',')) { string s = x.Trim(); int i = s.LastIndexOf(' '); L.Add(i > 0 && Regex.IsMatch(s[(i + 1)..], @"^[av]\d+$") ? s[..i].Trim() : s); }
        return L;
    }

    /// <summary>rc rctu ADDR OUT: the reader's first text of ADDR with its known callees in front, written to OUT, and its compile log</summary>
    public static void main(Lst<string> argv) {
        string addr = argv[0]; long va = int64(addr, 16);
        string text = known(rcread.start(addr), va);
        File.WriteAllText(argv[1], text);
        var r = rccl.compile_text(text, [.. rcread.L0_flags(addr)[0], "/w"], want_obj: true);
        print("rc", r.rc, (r.@out ?? "").Cut(-1500));
        long size = rctruth.size_of(addr) ?? 0;
        var b = rcbatch.run([((Val)0L, rcread.start(addr), va, size)], rcread.L0_flags(addr)[0])[0L];
        print("batch: ok", b.ok, "rows", b.rows, "err", (b.err ?? "").Cut(0, 600));
    }

    /// <summary>the text with the known callees of va in front of it; the text itself when there are none (or the option is off)</summary>
    public static string known(string text, long va) {
        if (!ON || LIB == "") return text;
        var callees = same(va); if (callees.Count == 0) return text;
        var lines = text.Split('\n'); var head = new Lst<string>(); var front = new Lst<string>();
        var declared = new Dict<long, (string ret, Lst<string> pars)>();
        foreach (string l in lines) if (DECL.Match(l.TrimEnd('\r')) is { Success: true } m) {
            if (m.Groups[3].Value.Contains("...")) continue;
            declared[Convert.ToInt64(m.Groups[2].Value[4..], 16)] = (m.Groups[1].Value, types(m.Groups[3].Value));
        }
        foreach (long g in callees) {
            if (!declared.TryGet(g, out var mine)) continue;
            string f = Path.Combine(LIB, $"0x{g:x}.cpp"); if (!File.Exists(f)) continue;
            string ns = $"k_{g:x}"; var body = new Lst<string>(); string? gret = null; Lst<string>? gpars = null;
            foreach (string raw in File.ReadAllLines(f)) {
                string l = raw.TrimEnd('\r');
                if (l.StartsWith("#include")) { head.Add(l); continue; }                // pragmas stay where they are: a namespace may hold them
                if (DEF.Match(l) is { Success: true } d) { gret = d.Groups[1].Value; gpars = types(d.Groups[2].Value); body.Add($"__forceinline {gret} kbody({d.Groups[2].Value})"); continue; }      // not rt_fn: that name marks the function the reader compares (rcbatch FN)
                l = Regex.Replace(l, @"\brt_fn\(", "kbody(");                                 // a callee that calls itself
                body.Add(l.StartsWith("extern \"C\" ") ? "extern " + l[11..] : l);
            }
            if (gret is null || gpars is null || gpars.Count != mine.pars.Count || cls(gret) != cls(mine.ret) || cls(gret) == "s"
                || range(gpars.Count).Any(i => cls(gpars[i]) != cls(mine.pars[i]) || cls(gpars[i]) == "s")) continue;
            front.Add($"namespace {ns} {{");
            front.AddRange(body);
            front.Add("}");
            string args = string.Join(", ", range(gpars.Count).Select(i => $"({qualify(gpars[i], ns)})a{i}"));
            string call = $"{ns}::kbody({args})";
            front.Add($"extern \"C\" __declspec(noinline) {mine.ret} FUN_{g:x}({string.Join(", ", range(mine.pars.Count).Select(i => $"{mine.pars[i]} a{i}"))}) {{ {(mine.ret == "void" ? call + ";" : $"return ({mine.ret}){call};")} }}");
        }
        if (front.Count == 0) return text;
        // the caller's own declarations (types, the callee's extern "C" declaration) must come first: the definitions go behind the last declaration line
        int last = -1;
        for (int i = 0; i < lines.Length; i++) { string l = lines[i].TrimEnd('\r'); if (DEF.IsMatch(l)) break; last = i; }
        var outp = new Lst<string>(head.Distinct());
        for (int i = 0; i <= last; i++) outp.Add(lines[i].TrimEnd('\r'));
        outp.AddRange(front);
        for (int i = last + 1; i < lines.Length; i++) outp.Add(lines[i].TrimEnd('\r'));
        return string.Join("\n", outp);
    }
}
