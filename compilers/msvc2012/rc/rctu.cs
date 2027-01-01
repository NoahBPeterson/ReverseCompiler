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
                foreach (var r in c.rows("select distinct fn, target from call where kind in ('call', 'jmp')")) {       // a tail jump to a function of the same file as well (review 13, finding 6)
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
    /// <summary>RC_KNOWNLIB: further folders of first texts (`rc reach`), asked after the library</summary>
    static readonly Lst<string> MORE = new((env("RC_KNOWNLIB") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => rcpath.in_project(x.Trim())));
    static string lib(long g) { string f = Path.Combine(LIB, $"0x{g:x}.cpp"); if (File.Exists(f)) return f; foreach (var d in MORE) { string h = Path.Combine(d, $"0x{g:x}.cpp"); if (File.Exists(h)) return h; } return f; }
    static readonly Regex DECL_IN = new(@"^extern (?:__declspec\(\w+\) )*(.+?) (FUN_[0-9a-f]+)\((.*)\);$", RegexOptions.Compiled);
    const int DEPTH = 3, MAX = 40;
    /// <summary>RC_KNOWNEXACT=FILE: only the functions of the file (those whose first text compiles to the program's bytes, so that its summary is the original's) are
    /// put in front; a text that is not exact can give the compiler a summary the original did not have (measured: layer A lost 7 of 12, la_kn2)</summary>
    static readonly Set<long>? EXACT = env("RC_KNOWNEXACT") is { Length: > 0 } ef ? new(File.ReadAllLines(rcpath.in_project(ef)).Where(l => l.Trim().StartsWith("0x")).Select(l => Convert.ToInt64(l.Trim()[2..], 16))) : null;

    /// <summary>a definition for one declaration of FUN_x (its declared types) that calls x's own body k_x::kbody, kept from expansion; null when an argument or the
    /// result would change class</summary>
    static string? wrapper(string ret, long x, Lst<string> pars, (string ret, Lst<string> pars) own, bool c, bool stat = false) {
        // a caller that drops the result declares the callee void; the callee keeps its own result, so the wrapper does too (its declaration goes: review 13, k8)
        if (ret.Trim() == "void" && own.ret.Trim() != "void" && (stat || !c)) ret = own.ret;
        if (pars.Count != own.pars.Count || cls(ret) != cls(own.ret) || cls(ret) == "s" || range(pars.Count).Any(i => cls(pars[i]) != cls(own.pars[i]) || cls(pars[i]) == "s")) return null;
        string ns = $"k_{x:x}", args = string.Join(", ", range(pars.Count).Select(i => $"({qualify(own.pars[i], ns)})a{i}")), call = $"{ns}::kbody({args})";
        // a callee the caller relied on to leave scratch registers alone was a static function of the file (class 4, LoAddCallScratchRegs 100be5f0): static, C++ linkage
        if (stat) return $"static __declspec(noinline) {ret} FUN_{x:x}({string.Join(", ", range(pars.Count).Select(i => $"{pars[i]} a{i}"))}) {{ {(ret == "void" ? call + ";" : $"return ({ret}){call};")} }}";
        return $"{(c ? "extern \"C\" " : "")}__declspec(noinline) {ret} FUN_{x:x}({string.Join(", ", range(pars.Count).Select(i => $"{pars[i]} a{i}"))}) {{ {(ret == "void" ? call + ";" : $"return ({ret}){call};")} }}";
    }

    /// <summary>the text with the known callees of va in front of it: the closure of the same-file callees (DEPTH levels, MAX functions, each with a first text in the
    /// library), callees before callers; every declaration of a member, in the caller's text and in the members' texts, becomes a definition that calls the member's own
    /// body, so every call between them reaches a known function.  The text itself when there are none (or the option is off)</summary>
    public static string known(string text, long va) {
        if (!ON || LIB == "") return text;
        var order = new Lst<long>(); var seen = new Set<long> { va }; var frontier = new Lst<long> { va };
        for (int d = 0; d < DEPTH && frontier.Count > 0 && order.Count < MAX; d++) {
            var next = new Lst<long>();
            foreach (var f in frontier) foreach (var g in same(f)) if (order.Count < MAX && !seen.Has(g) && (EXACT is null || EXACT.Has(g)) && File.Exists(lib(g))) { seen.Add(g); order.Add(g); next.Add(g); }
            frontier = next;
        }
        if (order.Count == 0) return text;
        var head = new Lst<string>(); var T = new Dict<long, (string ret, Lst<string> pars, Lst<string> body)>();
        foreach (long g in order) {
            var body = new Lst<string>(); string? gret = null; Lst<string>? gpars = null;
            foreach (string raw in File.ReadAllLines(lib(g))) {
                string l = raw.TrimEnd('\r');
                if (l.StartsWith("#include")) { head.Add(l); continue; }                // pragmas stay where they are: a namespace may hold them
                if (DEF.Match(l) is { Success: true } d) { gret = d.Groups[1].Value; gpars = types(d.Groups[2].Value); body.Add($"__forceinline {gret} kbody({d.Groups[2].Value})"); continue; }      // not rt_fn: that name marks the function the reader compares (rcbatch FN)
                l = Regex.Replace(l, @"\brt_fn\(", "kbody(");                                 // a member that calls itself
                body.Add(l.StartsWith("extern \"C\" ") ? "extern " + l[11..] : l);
            }
            if (gret is not null && gpars is not null) T[g] = (gret, gpars, body);
        }
        var front = new Lst<string>(); var done = new Set<long>();
        // a callee the caller relies on has a register set of its own only when every function it calls was known to the compiler as well (the set of a call to an unknown
        // function is all scratch registers: LoAddCallScratchRegs 100be5f0, 13.53): the closure of the static callees over their own calls is static too (review 13, k5: `tj` jumps on to `divr`)
        var stat0 = rcfn.KNOWNBY.TryGetValue(va, out var kb0) ? kb0 : new HashSet<long>();
        var need = new HashSet<long>(stat0.Where(T.Has));
        for (bool grew = true; grew;) {
            grew = false;
            foreach (long g in need.ToList()) foreach (string l in T[g].body)
                if (DECL_IN.Match(l) is { Success: true } mm && Convert.ToInt64(mm.Groups[2].Value[4..], 16) is long xx && T.Has(xx) && need.Add(xx)) grew = true;
        }
        foreach (long g in order.AsEnumerable().Reverse()) {                                 // the deepest first: a member's callees stand in front of it
            if (!T.TryGet(g, out var t)) continue;
            front.Add($"namespace k_{g:x} {{");
            foreach (string l in t.body) {
                if (DECL_IN.Match(l) is { Success: true } m && !m.Groups[3].Value.Contains("...") && Convert.ToInt64(m.Groups[2].Value[4..], 16) is long x && done.Has(x)
                    && wrapper(m.Groups[1].Value, x, types(m.Groups[3].Value), (T[x].ret, T[x].pars), false, need.Contains(g) && need.Contains(x)) is string w) front.Add(w);
                else front.Add(l);
            }
            front.Add("}");
            done.Add(g);
        }
        var lines = text.Split('\n'); var stat = rcfn.KNOWNBY.TryGetValue(va, out var kb) ? kb : new HashSet<long>();
        var wrote = new HashSet<long>();                                                     // the static callees whose wrapper was written
        foreach (string l0 in lines) {                                                       // the caller's own declarations of members
            string l = l0.TrimEnd('\r');
            if (DECL.Match(l) is { Success: true } m && !m.Groups[3].Value.Contains("...") && Convert.ToInt64(m.Groups[2].Value[4..], 16) is long x && done.Has(x)
                && wrapper(m.Groups[1].Value, x, types(m.Groups[3].Value), (T[x].ret, T[x].pars), true, stat.Contains(x)) is string w) { front.Add(w); if (stat.Contains(x)) wrote.Add(x); }
        }
        // the extern "C" declaration of a callee made static goes: a static definition may not follow it.  Only where the wrapper was written (review 13: a caller that passes
        // other arguments or ignores the result gets no wrapper, and then keeps its declaration)
        if (wrote.Count > 0) lines = lines.Where(l => !(DECL.Match(l.TrimEnd('\r')) is { Success: true } m2 && !m2.Groups[3].Value.Contains("...") && Convert.ToInt64(m2.Groups[2].Value[4..], 16) is long x2 && wrote.Contains(x2))).ToArray();
        // the caller's own declarations (types, the members' extern "C" declarations) come first: the definitions go behind the last declaration line
        int last = -1;
        for (int i = 0; i < lines.Length; i++) { string l = lines[i].TrimEnd('\r'); if (DEF.IsMatch(l)) break; last = i; }
        var outp = new Lst<string>(head.Distinct());
        for (int i = 0; i <= last; i++) outp.Add(lines[i].TrimEnd('\r'));
        outp.AddRange(front);
        for (int i = last + 1; i < lines.Length; i++) outp.Add(lines[i].TrimEnd('\r'));
        return string.Join("\n", outp);
    }
}
