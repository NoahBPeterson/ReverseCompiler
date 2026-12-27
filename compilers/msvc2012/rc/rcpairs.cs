/// <summary>rcpairs: the place catalogue. Where, and why, the reader's text compiles to other instructions than the game's.
/// 
/// For one function with a verified stored truth (rctruth verified(): a text that compiles to the game's
/// bytes under a flag set F):
///   T = the truth text, compiled under F: byte-identical to the game, so T's instruction i IS the game's instruction i
///       and carries T's source line (the /FAsc listing of rccl names the line of every instruction);
///   R = the reader's best text (the benchmark record's best_opts re-decompiled by rcdec), compiled under F.
/// The game's instructions and R's are aligned by the exact comparer (rccmp); every differing row is
/// classified, and runs of differing rows form PLACES.
/// 
/// ROWS (one per row the comparer counts; inside an unaligned run the shorter side is paired with the longer one by
/// a small dynamic programme that prefers similar instructions, so the row count equals the comparer's):
///   same     identical instruction text (an unaligned run paired it; its bytes are equal)
///   reg      same instruction shape, only register names differ (register sizes equal)
///   frame    same shape, only an rsp- / rbp-relative displacement differs (registers may differ too)
///   const    same shape, an immediate or displacement differs, or the same instruction refers to another target
///            (call / jump / global)
///   kind     different instruction
///   game     game-only instruction;  ours   ours-only instruction
/// PLACE = maximal run of differing rows (one equal row bridged). Classes, first that applies:
///   reg      all rows reg / same                                           (ripple)
///   frame    all rows reg / same / frame, at least one frame               (ripple)
///   prolog   every row is a prologue / epilogue instruction (saved registers, frame size, homes), or reg / frame;
///            all prolog places of a function count as ONE root place of their own kind
///   order    the multisets of the game's and ours' instruction texts are equal (pure reordering)
///   commute  equal up to the operands of a commutative instruction or base and index of an address (+ reg rows)
///   root     every other place;  `structural` = a root place with more than 12 rows or more than 2 distinct source
///            lines on either side (counted and listed by size, not clustered)
/// SIGNATURES of a root place:
///   primary  the machine-level difference: the multiset difference of `mnemonic operand-classes` tokens, game side
///            minus ours | ours minus game (operand classes r8 r16 r32 r64 x (xmm) i (immediate) L (branch inside)
///            T (call / jump target) and memory m / g (rip global) / s (stack) with the access size)
///   coarse   roll-up into 14 kinds (stack store, stack load, copy, memory load, memory store, lea, arithmetic,
///            compare, jump, setcc / cmov, call, zero, constant, other): multisets game side | ours side
///   source   T lines | R lines (the distinct source lines of the place), identifiers -> I, numbers -> N; a line of
///            another function of the same text (an inlined helper) is marked
/// PLACE DENSITY = root places per 1,000 instructions over the measurable functions of a sample (exact ones, at 0
/// places, plus the analysed ones): the progress measure for classes where exact counts are near 0.
/// 
///   rc rcpairs one ADDR [--show] [--sample S]   one function (record from rcbench_&lt;S>.jsonl, else the
///                                                              first current benchmark file that holds the address)
///   rc rcpairs run SAMPLE.. [--procs 2] [--tag T] [--bench B]
///                               every non-exact function (status ok) of rcbench_&lt;SAMPLE>[_B].jsonl whose truth
///                               verifies; output runs/pairs[_T]/&lt;addr>.json
///   rc rcpairs table SAMPLE.. [--tag T] [--bench B] [--summary] [--top 25]
///                               the summary per sample, then the signature lists over all given samples
///                               (--summary: counts only, no places: the only use allowed on validation pools)
///   rc rcpairs catalogue OUT.md GROUP=S1,S2 .. [--tag T] [--bench B]   one markdown section per group</summary>
public static partial class rcpairs {
    const string DOC = """
        rcpairs: the place catalogue. Where, and why, the reader's text compiles to other instructions than the game's.

        For one function with a verified stored truth (rctruth verified(): a text that compiles to the game's
        bytes under a flag set F):
          T = the truth text, compiled under F: byte-identical to the game, so T's instruction i IS the game's instruction i
              and carries T's source line (the /FAsc listing of rccl names the line of every instruction);
          R = the reader's best text (the benchmark record's best_opts re-decompiled by rcdec), compiled under F.
        The game's instructions and R's are aligned by the exact comparer (rccmp); every differing row is
        classified, and runs of differing rows form PLACES.

        ROWS (one per row the comparer counts; inside an unaligned run the shorter side is paired with the longer one by
        a small dynamic programme that prefers similar instructions, so the row count equals the comparer's):
          same     identical instruction text (an unaligned run paired it; its bytes are equal)
          reg      same instruction shape, only register names differ (register sizes equal)
          frame    same shape, only an rsp- / rbp-relative displacement differs (registers may differ too)
          const    same shape, an immediate or displacement differs, or the same instruction refers to another target
                   (call / jump / global)
          kind     different instruction
          game     game-only instruction;  ours   ours-only instruction
        PLACE = maximal run of differing rows (one equal row bridged). Classes, first that applies:
          reg      all rows reg / same                                           (ripple)
          frame    all rows reg / same / frame, at least one frame               (ripple)
          prolog   every row is a prologue / epilogue instruction (saved registers, frame size, homes), or reg / frame;
                   all prolog places of a function count as ONE root place of their own kind
          order    the multisets of the game's and ours' instruction texts are equal (pure reordering)
          commute  equal up to the operands of a commutative instruction or base and index of an address (+ reg rows)
          root     every other place;  `structural` = a root place with more than 12 rows or more than 2 distinct source
                   lines on either side (counted and listed by size, not clustered)
        SIGNATURES of a root place:
          primary  the machine-level difference: the multiset difference of `mnemonic operand-classes` tokens, game side
                   minus ours | ours minus game (operand classes r8 r16 r32 r64 x (xmm) i (immediate) L (branch inside)
                   T (call / jump target) and memory m / g (rip global) / s (stack) with the access size)
          coarse   roll-up into 14 kinds (stack store, stack load, copy, memory load, memory store, lea, arithmetic,
                   compare, jump, setcc / cmov, call, zero, constant, other): multisets game side | ours side
          source   T lines | R lines (the distinct source lines of the place), identifiers -> I, numbers -> N; a line of
                   another function of the same text (an inlined helper) is marked
        PLACE DENSITY = root places per 1,000 instructions over the measurable functions of a sample (exact ones, at 0
        places, plus the analysed ones): the progress measure for classes where exact counts are near 0.

          rc rcpairs one ADDR [--show] [--sample S]   one function (record from rcbench_<S>.jsonl, else the
                                                                     first current benchmark file that holds the address)
          rc rcpairs run SAMPLE.. [--procs 2] [--tag T] [--bench B]
                                      every non-exact function (status ok) of rcbench_<SAMPLE>[_B].jsonl whose truth
                                      verifies; output runs/pairs[_T]/<addr>.json
          rc rcpairs table SAMPLE.. [--tag T] [--bench B] [--summary] [--top 25]
                                      the summary per sample, then the signature lists over all given samples
                                      (--summary: counts only, no places: the only use allowed on validation pools)
          rc rcpairs catalogue OUT.md GROUP=S1,S2 .. [--tag T] [--bench B]   one markdown section per group

        """;
    public static readonly string OUT = rcpath.in_project("runs");

    // ---------------------------------------------------------------- instruction text helpers
    public static readonly Dict<string, string> _REGS = regs();
    static Dict<string, string> regs() {
        Dict<string, string> R = new();
        foreach (var (q, d, w, b) in ((string, string, string, string)[])[("rax", "eax", "ax", "al"), ("rbx", "ebx", "bx", "bl"), ("rcx", "ecx", "cx", "cl"),
                     ("rdx", "edx", "dx", "dl"), ("rsi", "esi", "si", "sil"), ("rdi", "edi", "di", "dil"),
                     ("rbp", "ebp", "bp", "bpl"), ("rsp", "esp", "sp", "spl")])
            R.Update([(q, "r64"), (d, "r32"), (w, "r16"), (b, "r8")]);
        foreach (long n in range(8, 16)) R.Update([($"r{n}", "r64"), ($"r{n}d", "r32"), ($"r{n}w", "r16"), ($"r{n}b", "r8")]);
        foreach (string h in (string[])["ah", "bh", "ch", "dh"]) R[h] = "r8";
        foreach (long n in range(16)) {
            R[$"xmm{n}"] = "x";
            R[$"ymm{n}"] = "y";
        }
        return R;
    }
    public static readonly Rx _REG_RE = re.compile(@"\b(" + "|".Join(sorted(_REGS, k => (long)k.Length, reverse: true)) + @")\b");
    public static readonly Rx _NUM_RE = re.compile(@"(?<![\w$])-?(?:0x[0-9a-f]+|\d+)\b");
    public static readonly Dict<string, string> _SIZE = new([("byte", "8"), ("word", "16"), ("dword", "32"), ("qword", "64"), ("xmmword", "128"), ("tbyte", "80"), ("ymmword", "256")]);
    public static readonly Set<string> CALLEE = ["rbx", "rbp", "rsi", "rdi", "r12", "r13", "r14", "r15"];
    public static readonly Set<string> HOMES = ["rcx", "rdx", "r8", "r9", "ecx", "edx", "r8d", "r9d"];
    public static readonly Set<string> COMMUT = ["add", "imul", "and", "or", "xor", "test", "addss", "addsd", "mulss", "mulsd", "andps", "orps", "xorps",
        "andpd", "orpd", "xorpd", "addps", "mulps", "minss", "maxss", "pand", "por", "pxor", "paddd", "adc"];
    public static readonly Set<string> ARITH = ["add", "sub", "imul", "mul", "idiv", "div", "and", "or", "xor", "shl", "shr", "sar", "rol", "ror", "neg",
        "not", "inc", "dec", "adc", "sbb", "cdq", "cqo", "cdqe", "cwde", "bswap", "btr", "bts", "btc", "andn"];

    // rcpairs.py:87
    public static Lst<string> _ops(string s) => on(s.Strip()) ? new(s.SplitBy(",").Select(x => x.Strip())) : [];

    // rcpairs.py:91
    public static bool _is_stack(string op) => re.search(@"\[(rsp|rbp)\b", op) is not null;

    /// <summary>operand class token: r8 / r16 / r32 / r64 / x / i / L / T / m&lt;size> / g&lt;size> (rip) / s&lt;size> (stack)</summary>
    // rcpairs.py:95
    public static string opclass(string op, rccmp.GI? g = null) {
        op = op.Strip();
        if (_REGS.Has(op)) return _REGS[op];
        if (op.Contains('[')) {
            var m = re.match(@"(\w+) ptr", op);
            string sz = m is not null ? _SIZE.Get(m.g(1), m.g(1)) : "";
            if (op.Contains("rip")) return "g" + sz;
            return (_is_stack(op) ? "s" : "m") + sz;
        }
        if (g is not null && g.kind == "jin") return "L";
        if (g is not null && g.kind == "ext") return "T";
        return "i";
    }

    /// <summary>mnemonic + operand classes; `xor r, r` (same register) is the zero idiom `zero`</summary>
    // rcpairs.py:113
    public static string token(rccmp.GI g) {
        var ops = _ops(g.ops);
        if (g.mn is "xor" or "xorps" or "xorpd" or "pxor" && ops.Count == 2 && ops[0] == ops[1]) return "zero " + opclass(ops[0]);
        if (g.kind is "jin" or "ext" && g.mn.StartsWith(["j", "call"])) return F("%s %s", g.mn, g.kind == "jin" ? "L" : "T");
        return (g.mn + " " + ",".Join(ops.Select(o => opclass(o, g)))).Strip();
    }

    // rcpairs.py:123
    public static string coarse(rccmp.GI g) {
        string mn = g.mn; var ops = _ops(g.ops);
        if (mn is "xor" or "xorps" or "xorpd" or "pxor" && ops.Count == 2 && ops[0] == ops[1]) return "zero";
        if (mn == "call") return "call";
        if (mn.StartsWith('j')) return "jump";
        if (mn.StartsWith(["set", "cmov"])) return "setcc/cmov";
        if (mn is "cmp" or "test" or "comiss" or "comisd" or "ucomiss" or "ucomisd" or "bt") return "compare";
        if (mn == "lea") return "lea";
        bool movs = mn.StartsWith("mov", StringComparison.Ordinal) || mn is "cvtsi2ss" or "cvtsi2sd" or "cvttss2si" or "cvtss2sd" or "cvtsd2ss";
        if (movs && ops.Count == 2) {
            var (d, s) = (ops[0], ops[1]);
            if (d.Contains('[')) return _is_stack(d) ? "stack store" : "memory store";
            if (s.Contains('[')) return _is_stack(s) ? "stack load" : "memory load";
            if (_REGS.Has(s)) return "copy";
            return "constant";
        }
        if (ARITH.Has(mn) || mn.EndsWith(["ss", "sd", "ps", "pd"]) && mn.Cut(0, 3) is "add" or "sub" or "mul" or "div" or "min" or "max" or "sqr" or "and" or "xor") return "arithmetic";
        return "other";
    }

    // rcpairs.py:153
    public static string _abs_regs(string s) => _REG_RE.sub(m => _REGS[m.g(1)], s);

    // rcpairs.py:157
    public static string _abs_nums(string s) => _NUM_RE.sub("N", s);

    /// <summary>rsp / rbp-relative displacements blanked (on the raw text, before registers are abstracted)</summary>
    // rcpairs.py:161
    public static string _abs_stack(string s) => re.sub(@"\[(rsp|rbp)( [+-] (?:0x[0-9a-f]+|\d+))?\]", "[STK]", s);

    /// <summary>key with the operands of a commutative instruction sorted and base / index of an address sorted</summary>
    // rcpairs.py:166
    public static string _norm_commute(rccmp.GI g) {
        var ops = _ops(g.ops);
        Lst<string> ops2 = [];
        foreach (string o0 in ops) {
            string o = o0;
            var m = re.match(@"^(.*\[)([^\]]*)(\].*)$", o);
            if (m is not null) {
                Lst<string> parts = new(m.g(2).SplitBy("+").Select(p => p.Strip()));
                Lst<string> regs = new(parts.Where(p => _REGS.Has(p)));
                Lst<string> rest = new(parts.Where(p => !_REGS.Has(p)));
                o = m.g(1) + " + ".Join(sorted(regs) + rest) + m.g(3);
            }
            ops2.Add(o);
        }
        if (COMMUT.Has(g.mn) && ops2.Count == 2) ops2 = sorted(ops2);
        return g.mn + " " + ", ".Join(ops2);
    }

    public static readonly Set<string> RIPPLE = ["reg", "same", "frame", "jtarget"];

    // rcpairs.py:186
    public static string pair_kind(rccmp.GI g, rccmp.GI o, bool target = false) {
        if (g.key == o.key) {
            if (g.kind == "jin" && o.kind == "jin") return "jtarget";
            return target ? "const" : "same";
        }
        if (g.mn != o.mn) return "kind";
        var (a, b) = (g.mn + " " + g.ops, o.mn + " " + o.ops);
        if (g.kind == "rip" || o.kind == "rip") (a, b) = (g.key, o.key);
        var (ra, rb) = (_abs_regs(a), _abs_regs(b));
        if (ra == rb) return "reg";
        if (_abs_nums(ra) != _abs_nums(rb)) return "kind";
        if (_abs_regs(_abs_stack(a)) == _abs_regs(_abs_stack(b))) return "frame";
        return "const";
    }

    // rcpairs.py:206
    public static long _sim(rccmp.GI g, rccmp.GI o) {
        if (g.key == o.key) return 8;
        string k = pair_kind(g, o);
        if (k is "reg" or "frame") return 6;
        if (k == "const") return 5;
        if (g.mn == o.mn) return 3;
        if (coarse(g) == coarse(o)) return 2;
        return 0;
    }

    /// <summary>pair the shorter run with the longer one (order kept, exactly min(len) pairs): [(g or None, o or None)];
    /// a prologue / epilogue instruction prefers a partner of the same role (gm / om: ids of those of each side)</summary>
    // rcpairs.py:221
    public static Lst<(rccmp.GI? g, rccmp.GI? o)> _pairup(Lst<rccmp.GI> gs, Lst<rccmp.GI> os_, Set<Id>? gm = null, Set<Id>? om = null) {
        gm ??= []; om ??= [];
        if (gs.Count == 0) return new(os_.Select(o => ((rccmp.GI?)null, (rccmp.GI?)o)));
        if (os_.Count == 0) return new(gs.Select(g => ((rccmp.GI?)g, (rccmp.GI?)null)));
        bool flip = os_.Count > gs.Count;
        var (L, S) = flip ? (os_, gs) : (gs, os_);
        long nl = L.Count, ns = S.Count;
        const long NEG = -1L << 30;
        var f = new long[nl + 1, ns + 1]; var bk = new long[nl + 1, ns + 1];
        foreach (long a in range(nl + 1)) foreach (long b in range(ns + 1)) f[a, b] = NEG;
        f[0, 0] = 0;
        foreach (long i1 in range(1, nl + 1))
            foreach (long j1 in range(0, min(i1, ns) + 1)) {
                if (i1 - j1 > nl - ns) continue;
                long best = NEG, how = 0;
                if (f[i1 - 1, j1] > NEG && i1 - 1 - j1 <= nl - ns) (best, how) = (f[i1 - 1, j1], 1);              // long side alone
                if (j1 != 0 && f[i1 - 1, j1 - 1] > NEG) {
                    var (g, o) = !flip ? (L[i1 - 1], S[j1 - 1]) : (S[j1 - 1], L[i1 - 1]);
                    long s = f[i1 - 1, j1 - 1] + 2 * _sim(g, o) + (gm.Has(new Id(g)) == om.Has(new Id(o)) ? 1 : 0);
                    if (s >= best) (best, how) = (s, 2);
                }
                (f[i1, j1], bk[i1, j1]) = (best, how);
            }
        Lst<(rccmp.GI?, rccmp.GI?)> @out = [];
        long i = nl, j = ns;
        while (i > 0) {
            if (bk[i, j] == 2) {
                @out.Add(flip ? (S[j - 1], L[i - 1]) : (L[i - 1], S[j - 1]));
                (i, j) = (i - 1, j - 1);
            } else {
                @out.Add(flip ? (null, L[i - 1]) : (L[i - 1], null));
                i -= 1;
            }
        }
        return @out.Step(null, null, -1);
    }

    /// <summary>ids of the prologue and epilogue instructions of one side</summary>
    // rcpairs.py:260
    public static Set<Id> _marks(Lst<rccmp.GI> I) {
        Set<Id> @out = [];
        Set<string> based = ["rsp"];
        Set<long?> targets = new(I.Where(x => x.kind == "jin").Select(x => x.target));
        foreach (var (n, x) in enumerate(I)) {                   // prologue: the saves of the entry block
            string mn = x.mn; var ops = _ops(x.ops);
            if (n != 0 && targets.Has(x.addr)) break;
            if (mn.StartsWith('j') || mn is "call" or "ret") break;
            bool ok = false;
            if (mn == "push" && on(ops) && _REGS.Has(ops[0])) ok = true;
            else if (mn == "sub" && on(ops) && ops[0] == "rsp") ok = true;
            else if (mn == "mov" && ops.Count == 2 && ops[1] == "rsp" && ops[0] is "rax" or "r11") {
                based.Add(ops[0]);
                ok = true;
            } else if (mn is "mov" or "movaps" or "movdqa" && ops.Count == 2 && ops[0].Contains('[') &&
                       re.search(F(@"\[(%s)\b", "|".Join(based)), ops[0]) is not null &&
                       (CALLEE.Has(ops[1]) || HOMES.Has(ops[1]) || re.match(@"xmm([6-9]|1[0-5])$", ops[1]) is not null || ops[1] is "-2" or "0xfffffffffffffffe")) ok = true;
            else if (mn == "lea" && on(ops) && ops[0] == "rbp") ok = true;
            if (ok) @out.Add(new Id(x));
        }
        foreach (var x in I) {                                   // saves placed later (shrink-wrapped): callee-saved
            var ops = _ops(x.ops);                               // register stored to an rsp-based slot
            if (x.mn == "mov" && ops.Count == 2 && CALLEE.Has(ops[1]) && re.match(@"qword ptr \[rsp\b", ops[0]) is not null) @out.Add(new Id(x));
        }
        foreach (var (k, x) in enumerate(I)) {                   // epilogues: the tail block of each ret / external jump
            if (!(x.mn == "ret" || x.mn == "jmp" && x.kind == "ext")) continue;
            long n = k - 1;
            while (n >= 0) {
                var y = I[n];
                var ops = _ops(y.ops);
                if (y.mn.StartsWith('j') || y.mn is "call" or "ret") break;
                if (y.mn == "pop" || y.mn == "add" && on(ops) && ops[0] == "rsp" ||
                    y.mn is "lea" or "mov" && ops.Count == 2 && ops[0] is "rsp" or "r11" &&
                    re.search(@"\b(rsp|r11)\b", ops[1]) is not null ||
                    y.mn is "mov" or "movaps" or "movdqa" && ops.Count == 2 &&
                    (CALLEE.Has(ops[0]) || re.match(@"xmm([6-9]|1[0-5])$", ops[0]) is not null) &&
                    re.search(@"\[(rsp|rbp|r11)\b", ops[1]) is not null) @out.Add(new Id(y));
                if (targets.Has(y.addr)) break;
                n -= 1;
            }
        }
        return @out;
    }

    // ---------------------------------------------------------------- source side
    public static readonly Set<string> _KW = new((@"if else for while do return switch case default break continue goto sizeof static_cast reinterpret_cast
const_cast dynamic_cast new delete this true false nullptr const volatile unsigned signed int char short long float
double bool void auto struct class union enum typedef static inline extern operator template typename __int64
__int8 __int16 __int32 virtual public private protected namespace using throw try catch").Words());

    // rcpairs.py:320
    public static string src_norm(string s) {
        s = re.sub(@"""(?:\\.|[^""\\])*""", "S", s);
        s = re.sub(@"'(?:\\.|[^'\\])*'", "N", s);
        s = re.sub(@"\b(?:0x[0-9a-fA-F]+|\d+\.?\d*(?:[eE][-+]?\d+)?)[uUlLfF]*\b", "N", s);
        s = re.sub(@"\b[A-Za-z_]\w*\b", m => _KW.Has(m.g(0)) ? m.g(0) : "I", s);
        s = re.sub(@"\bI(?:\s*::\s*I)+\b", "I", s);
        return re.sub(@"\s+", " ", s).Strip();
    }

    /// <summary>comments and literals blanked (newlines kept)</summary>
    // rcpairs.py:329
    public static string _clean_code(string text) {
        var @out = new System.Text.StringBuilder(text.Length);
        void blank(long a, long b) { foreach (char ch in text.Cut(a, b)) @out.Append(ch == '\n' ? '\n' : ' '); }
        long i = 0, n = text.Length;
        while (i < n) {
            char c = text.At(i);
            if (text.StartsAt("//", i)) {
                long j = text.Find("\n", i);
                j = j < 0 ? n : j;
                @out.Append(" ".Times(j - i));
                i = j;
            } else if (text.StartsAt("/*", i)) {
                long j = text.Find("*/", i + 2);
                j = j < 0 ? n : j + 2;
                blank(i, j);
                i = j;
            } else if (c is '"' or '\'') {
                long j = i + 1;
                while (j < n && text.At(j) != c) j += text.At(j) == '\\' ? 2 : 1;
                j = min(n, j + 1);
                blank(i, j);
                i = j;
            } else {
                @out.Append(c);
                i += 1;
            }
        }
        return @out.ToString();
    }

    /// <summary>t.count("\n", 0, to)</summary>
    static long lines_before(string t, long to) => t.Cut(0, to).CountOf("\n");

    /// <summary>[(first line, last line, name)] of the function bodies of a text (1-based lines)</summary>
    // rcpairs.py:358
    public static Lst<(long a, long b, string name)> functions_of(string text) {
        string t = _clean_code(text);
        Lst<(long, long, string)> res = [];
        long depth = 0;
        (long, string, long)? infn = null;
        Lst<char> stack = [];
        long last_stmt = 0;
        long i = 0;
        while (i < t.Length) {
            char c = t.At(i);
            if (c == '{') {
                if (infn is null) {
                    string head = t.Cut(last_stmt, i);
                    string h = re.sub(@"\s+", " ", head).Strip();
                    if (re.search(@"\)\s*(const|override|noexcept|throw\s*\(\s*\)|volatile|\s)*$", h) is not null && h.Contains('(')
                        && re.match(@"^(namespace|struct|class|union|enum|extern)\b", h) is null) {
                        string hh = re.search(@"\)\s*:\s*\w", h) is not null ? re.sub(@"\s*:\s*[^:].*$", "", h) : h;
                        hh = re.sub(@"<[^<>()]*>", "", re.sub(@"<[^<>()]*>", "", hh));   // template arguments
                        var m = re.search(@"((?:[A-Za-z_~]\w*\s*::\s*)*(?:operator\s*\S+?|~?[A-Za-z_]\w*))\s*\(", hh);
                        string nm = m is not null ? re.sub(@"\s+", "", m.g(1)) : "?";
                        infn = (lines_before(t, last_stmt + head.Length - head.LStrip().Length) + 1, nm, depth);
                    }
                }
                stack.Add(c);
                depth += 1;
                last_stmt = i + 1;
            } else if (c == '}') {
                depth -= 1;
                if (on(stack)) stack.Pop();
                if (infn is var (first, name, at) && depth == at) {
                    res.Add((first, lines_before(t, i) + 1, name));
                    infn = null;
                }
                last_stmt = i + 1;
            } else if (c == ';' && infn is null) {
                last_stmt = i + 1;
            } else if (c == '#' && infn is null) {
                long j = t.Find("\n", i);
                j = j < 0 ? t.Length : j;
                last_stmt = j;
                i = j;
                continue;
            }
            i += 1;
        }
        return res;
    }

    // rcpairs.py:405
    public static (long a, long b, string name)? _fn_at(Lst<(long a, long b, string name)> fns, long line) {
        foreach (var (a, b, nm) in fns)
            if (a <= line && line <= b) return (a, b, nm);
        return null;
    }

    // ---------------------------------------------------------------- one function
    // rcpairs.py:413
    public static (string?, Obj?) _bench_record(string addr, string? sample = null, string bench = "") {
        Lst<string> names = on(sample) ? [sample!] : sorted(listdir(rcpath.in_project("data/samples")).Where(n => n.StartsWith("sample_", StringComparison.Ordinal) && n.EndsWith(".txt", StringComparison.Ordinal)).Select(n => n.Cut("sample_".Length, -4)));
        foreach (string s in names) {
            string p = path(OUT, F("rcbench_%s%s.jsonl", s, on(bench) ? "_" + bench : ""));
            if (!File.Exists(p)) continue;
            foreach (string l in read(p).Split('\n'))
                if (on(l.Strip()) && l.Contains(F("\"%s\"", addr))) {
                    var r = Json.loads(l).As<Obj>()!;
                    if (r.Get("addr") == addr) return (s, r);
                }
        }
        return (null, null);
    }

    /// <summary>compile, pick the function, compare: -> (res with G / O / name, {our address: listing file}) or (err, None)</summary>
    // rcpairs.py:427
    public static (rccmp.Res res, Dict<long, string?>? files) _compile_listing(string text, Lst<string> flags, long va, long size, string? name = null, rccmp.IL? G = null) {
        var r = rccl.compile_text(text, [.. flags.Where(f => f != "/w"), "/w"], want_obj: true);
        if (r.rc != 0 || r.obj is null || r.obj.Count == 0) return (new rccmp.Res { ok = false, err = (r.@out ?? "").Cut(-400) }, null);
        G ??= rccmp.game(va, size);
        Lst<string?> cands = [];
        if (on(name)) cands.Add(r.funcs.Has(name!) ? name : rccl.pick(r.funcs, name!));
        cands.Add(rccl.pick(r.funcs, "FUN_" + x(va)));
        cands.Add(rcwhy.pick_target(r.funcs, G, va));
        var obj = new rccoff.Obj(r.obj);
        (rccmp.Res, Dict<long, string?>?)? best = null;
        foreach (string? nm in cands) {
            if (!on(nm)) continue;
            var O = rccmp.ours(r.funcs[nm!], obj, nm!, va);
            var res = rccmp.compare(G, O, obj);
            if (best is null || res.rows < best.Value.Item1.rows) {
                (res.ok, res.G, res.O, res.name) = (true, G, O, nm);
                best = (res, dict(r.funcs[nm!].ins.Select(q => (va + q.off, q.file))));
            }
            if (on(name) && nm == cands[0] && res.rows == 0) break;
        }
        if (best is null) return (new rccmp.Res { ok = false, err = "function not in the listing" }, null);
        return best.Value;
    }

    /// <summary>Counter.elements()</summary>
    static IEnumerable<string> elements(Counter<string> c) => c.Items.SelectMany(q => range(q.v).Select(_ => q.k));
    /// <summary>dict(Counter)</summary>
    static Val counts(Counter<string> c) => Val.Of(new Obj(c.Items.Select(q => (q.k, (Val)q.v))));
    static Val texts(IEnumerable<string> s) => Val.Of(new Lst<Val>(s.Select(q => (Val)q)));

    /// <summary>rows and places of one comparison. tline(g) / rline(o) -> (line, text, where) or None</summary>
    // rcpairs.py:460
    public static Obj analyse(Lst<rccmp.GI> G, Lst<rccmp.GI> O, rccmp.Res res, Func<rccmp.GI, (long ln, string t, string w)?>? tline = null, Func<rccmp.GI, (long ln, string t, string w)?>? rline = null) {
        Lst<string> a = new(G.Select(g => g.key));
        Lst<string> b = new(O.Select(o => o.key));
        var ops = new SequenceMatcher<string>(a, b, autojunk: false).get_opcodes();
        Set<Id> targets = [];
        foreach (var (tag, gs, _) in res.diff)
            if (tag == "target") targets.Update(gs.Select(g => new Id(g)));
        Lst<(string kind, rccmp.GI? g, rccmp.GI? o)> rows = [];
        var (gm, om) = (_marks(G), _marks(O));
        foreach (var (tag, i1, i2, j1, j2) in ops) {
            if (tag == "equal") {
                foreach (long k in range(i2 - i1)) {
                    var (g, o) = (G[i1 + k], O[j1 + k]);
                    if (!targets.Has(new Id(g))) rows.Add(("eq", g, o));
                    else rows.Add((g.kind == "jin" && o.kind == "jin" ? "jtarget" : "const", g, o));
                }
            } else {
                foreach (var (g, o) in _pairup(G.Cut(i1, i2), O.Cut(j1, j2), gm, om)) {
                    if (g is null) rows.Add(("ours", null, o));
                    else if (o is null) rows.Add(("game", g, null));
                    else rows.Add((pair_kind(g, o), g, o));
                }
            }
        }
        long nrows = Py.count(rows, r => r.kind != "eq");
        Lst<long> idx = new(enumerate(rows).Where(q => q.x.kind != "eq").Select(q => q.i));
        Lst<Lst<long>> groups = [];
        foreach (long k in idx) {
            if (on(groups) && k - groups[-1L][-1L] <= 2) groups[-1L].Add(k);
            else groups.Add([k]);
        }
        Lst<Val> places = [];
        foreach (var grp in groups) {
            Lst<(string kind, rccmp.GI? g, rccmp.GI? o)> R0 = new(grp.Select(k => rows[k]));
            bool ispro((string kind, rccmp.GI? g, rccmp.GI? o) r) => !RIPPLE.Has(r.kind) && (r.g is null || gm.Has(new Id(r.g))) && (r.o is null || om.Has(new Id(r.o)));
            Lst<(string kind, rccmp.GI? g, rccmp.GI? o)> pro = new(R0.Where(ispro));
            Lst<(string kind, rccmp.GI? g, rccmp.GI? o)> R = new(R0.Where(r => !ispro(r)));          // the rest is classified
            Lst<rccmp.GI> gs = new(R.Where(r => r.g is not null).Select(r => r.g!));
            Lst<rccmp.GI> os_ = new(R.Where(r => r.o is not null).Select(r => r.o!));
            var ks = set(R.Select(r => r.kind));
            string cls;
            if (ks <= (Set<string>)["reg", "same", "jtarget"]) cls = on(pro) ? "prolog" : "reg";
            else if (ks <= RIPPLE) cls = on(pro) ? "prolog" : "frame";
            else if (R.Count >= 2 && new Counter<string>(gs.Select(g => g.key)) == new Counter<string>(os_.Select(o => o.key))) cls = "order";
            else if (all(R, r => r.g is not null && r.o is not null && (RIPPLE.Has(r.kind) || _norm_commute(r.g) == _norm_commute(r.o))) &&
                     any(R, r => !RIPPLE.Has(r.kind))) cls = "commute";
            else cls = "root";
            if (cls == "prolog") {                               // signatures of the prologue / epilogue rows
                gs = new(pro.Where(r => r.g is not null).Select(r => r.g!));
                os_ = new(pro.Where(r => r.o is not null).Select(r => r.o!));
            }
            Lst<rccmp.GI> all_g = new(R0.Where(r => r.g is not null).Select(r => r.g!));
            Lst<rccmp.GI> all_o = new(R0.Where(r => r.o is not null).Select(r => r.o!));
            // the address window: the game's instructions of the place, else the next game instruction
            var nxt_g = next(range(grp[-1L] + 1, rows.Count).Where(k => rows[k].g is not null).Select(k => rows[k].g), null);
            var nxt_o = next(range(grp[-1L] + 1, rows.Count).Where(k => rows[k].o is not null).Select(k => rows[k].o), null);
            Lst<long> win = on(all_g) ? [all_g[0L].addr, all_g[-1L].addr] : nxt_g is not null ? [nxt_g.addr, nxt_g.addr] : [0, 0];
            Lst<(long ln, string t, string w)> tl = [], rl = [];
            foreach (var q in on(gs) ? gs : nxt_g is not null ? [nxt_g] : [])
                if (tline?.Invoke(q) is var (ln, t, w) && !tl.Contains((ln, t, w))) tl.Add((ln, t, w));
            foreach (var q in on(os_) ? os_ : nxt_o is not null ? [nxt_o] : [])
                if (rline?.Invoke(q) is var (ln, t, w) && !rl.Contains((ln, t, w))) rl.Add((ln, t, w));
            tl.Sort(v => (v.w != "own", v.ln));
            rl.Sort(v => (v.w != "own", v.ln));
            var cg = new Counter<string>(gs.Select(token));
            var co = new Counter<string>(os_.Select(token));
            var (dg, @do) = (cg - co, co - cg);
            string or_(string s) => on(s) ? s : "-";
            string prim;
            if (on(dg) || on(@do)) prim = F("%s | %s", or_(" + ".Join(sorted(elements(dg)))), or_(" + ".Join(sorted(elements(@do)))));
            else {                                               // same tokens: the values (or order) differ
                var vk = sorted(R.Where(r => r.kind is "const" or "kind" && r.g is not null).Select(r => F("%s (%s)", token(r.g!), r.kind)));
                prim = "= " + (on(vk) ? " + ".Join(vk) : "order of " + " + ".Join(sorted(elements(cg))));
            }
            var kg = new Counter<string>(gs.Select(coarse));
            var ko = new Counter<string>(os_.Select(coarse));
            string multi(Counter<string> c) => or_(", ".Join(sorted(c.Items).Select(q => F("%s%s", q.Item1, q.Item2 > 1 ? F("*%d", q.Item2) : ""))));
            string csig = F("%s | %s", multi(kg), multi(ko));
            string normed(Lst<(long ln, string t, string w)> l) => or_(" ; ".Join(l.Select(q => (q.w != "own" ? "^" : "") + src_norm(q.t))));
            string ssig = F("%s | %s", normed(tl), normed(rl));
            bool structural = cls == "root" && (R.Count > 12 || tl.Count > 2 || rl.Count > 2);
            places.Add(Val.Of(new Obj([("cls", cls), ("structural", structural), ("rows", texts(R0.Select(r => r.kind))), ("prolog_rows", pro.Count), ("win", texts(win.Select(w => hex(w)))),
                ("g", texts(all_g.Select(g => F("%x %s %s", g.addr, g.mn, g.ops)))),
                ("o", texts(all_o.Select(o => F("%s %s", o.mn, o.ops)))),
                ("pr", Val.Of(new Lst<Val>(R0.Select(r => texts([r.g is not null ? F("%x %s %s", r.g.addr, r.g.mn, r.g.ops) : "",
                    r.o is not null ? F("%s %s", r.o.mn, r.o.ops) : "", r.kind]))))),
                ("tl", Val.Of(new Lst<Val>(tl.Select(q => Val.Of(q))))), ("rl", Val.Of(new Lst<Val>(rl.Select(q => Val.Of(q))))), ("prim", prim), ("coarse", csig), ("ssig", ssig),
                ("ctx", !on(gs) || !on(os_))])));
        }
        return new([("nrows", nrows), ("places", Val.Of(places)),
            ("row_kinds", counts(new Counter<string>(rows.Where(r => r.kind != "eq").Select(r => r.kind))))]);
    }

    // rcpairs.py:563
    public static Obj summarise(Lst<Val> places) {
        Lst<Obj> P = new(places.Select(p => p.As<Obj>()!));
        Lst<Obj> root = new(P.Where(p => p.Str("cls") == "root"));
        bool prolog = any(P, p => p.Str("cls") == "prolog" || on(p.Get("prolog_rows")));
        long n_root = root.Count + (prolog ? 1 : 0);
        return new([("root_places", n_root), ("prolog", prolog),
            ("rows_root", sum(P.Where(p => p.Str("cls") is "root" or "prolog"), p => p.List("rows").Count)),
            ("rows_ripple", sum(P.Where(p => p.Str("cls") is not ("root" or "prolog")), p => p.List("rows").Count)),
            ("classes", counts(new Counter<string>(P.Select(p => p.Str("cls")))))]);
    }

    /// <summary>the last part of a path</summary>
    static string base_of(string p) => p.Replace('\\', '/').TrimEnd('/').SplitBy("/")[-1L];

    // rcpairs.py:572
    public static Obj one(string addr, Obj? rec = null, string? sample = null, string bench = "") {
        double t0 = time();
        addr = hex(int128(addr, 16));
        if (rec is null) (sample, rec) = _bench_record(addr, sample, bench);
        if (rec is null) return new([("addr", addr), ("status", "norecord")]);
        Obj @out = new([("addr", addr), ("sample", sample), ("size", rec.Get("size")), ("n", rec.Get("n")), ("bench_rows", rec.Get("best_rows")),
            ("bench_flags", rec.Get("flags")), ("best_opts", rec.Get("best_opts")), ("best_label", rec.Get("best_label"))]);
        if (rec.Get("status") != "ok") {
            @out["status"] = "noreader";
            return @out;
        }
        var v = rctruth.verified(addr).As<Obj>();
        if (v is null || v.Count == 0) {
            @out["status"] = "notruth";
            return @out;
        }
        Lst<string> fl = new(v.List("flags").Select(f => (string)f));
        @out.Update([("flags", " ".Join(fl)), ("origin", v["origin"]), ("tname", v.Get("name"))]);
        @out["same_flags"] = @out["flags"] == rec.Get("flags");
        long va = int64(addr, 16), size = (long)rec.Get("size");
        var G = rccmp.game(va, size);
        string truth = v.Str("text");
        var (tres, tfiles) = _compile_listing(truth, fl, va, size, v.StrOr("name"), G);
        if (tres.ok != true || tres.rows != 0) {
            @out.Update([("status", "truthfail"), ("err", on(tres.err) ? tres.err : F("truth at %s rows", tres.ok == true ? tres.rows : null))]);
            return @out;
        }
        Obj o = new((rec.Get("best_opts").As<Obj>() ?? new()).Items);
        if (on(o.Get("flip"))) o["flip"] = Val.Of(flips(o["flip"]));
        string rtext;
        try {
            rtext = rcdec.decompile(addr, o).Item1;
        } catch (Exception ex) {
            @out.Update([("status", "readerfail"), ("err", F("%s: %s", errname(ex), ex.Message.Cut(null, 200)))]);
            return @out;
        }
        var (rres, rfiles) = _compile_listing(rtext, fl, va, size, "FUN_" + x(va), G);
        if (rres.ok != true) {
            @out.Update([("status", "nobuild"), ("err", rres.err)]);
            return @out;
        }
        Lst<string> T_lines = new(truth.Replace("\r\n", "\n").Split('\n'));
        Lst<string> R_lines = new(rtext.Replace("\r\n", "\n").Split('\n'));
        var (tf, rf) = (functions_of(truth), functions_of(rtext));
        var TO = tres.O!;
        var gline = dict(enumerate(G).Select(q => (new Id(q.x), (ln: TO[q.i].line, f: tfiles!.Get(TO[q.i].addr)))));
        long? first = next(G.Select(g => gline[new Id(g)].ln).Where(ln => on(ln)), null);
        var own_t = on(first) ? _fn_at(tf, first!.Value) : null;
        long? firsto = next(rres.O!.Where(q => on(q.line)).Select(q => q.line), null);
        var own_r = on(firsto) ? _fn_at(rf, firsto!.Value) : null;
        string? main_file_t = on(TO) ? tfiles!.Get(TO[0L].addr) : null;
        string? main_file_r = on(rres.O) ? rfiles!.Get(rres.O![0L].addr) : null;

        // own / inl:NAME (the line lies in another function of the text) / call:NAME (a line of the function that
        // calls a helper defined in the text: the listing gives an inlined helper's instructions the CALL's line) /
        // hdr:FILE
        string where(Lst<(long a, long b, string name)> fns, (long a, long b, string name)? own, long ln, string? fl_, string? main, Lst<string> lines) {
            if (on(fl_) && on(main) && fl_ != main) return "hdr:" + base_of(fl_!);
            var f = _fn_at(fns, ln);
            if (own is not null && f is not null && f != own) return "inl:" + f.Value.name;
            string txt = 0 < ln && ln <= lines.Count ? lines[ln - 1] : "";
            foreach (string nm in sorted(set(fns.Where(q => q != own).Select(q => q.name.SplitBy("::")[-1L])), n => (long)n.Length, reverse: true))
                if (on(nm) && !nm.StartsWith("operator", StringComparison.Ordinal) && nm != "?" && re.search(F(@"\b%s\s*(<[^;]*?>)?\s*\(", re.escape(nm)), txt) is not null) return "call:" + nm;
            return "own";
        }

        (long, string, string)? tline(rccmp.GI g) {
            var (ln0, f) = gline.Get(new Id(g), (null, null));
            if (!on(ln0)) return null;
            long ln = ln0!.Value;
            string w = where(tf, own_t, ln, f, main_file_t, T_lines);
            string txt = !w.StartsWith("hdr:", StringComparison.Ordinal) && 0 < ln && ln <= T_lines.Count ? T_lines[ln - 1].Strip() : _hdr_line(f, ln);
            return (ln, txt, w);
        }

        (long, string, string)? rline(rccmp.GI q) {
            if (!on(q.line)) return null;
            long ln = q.line!.Value;
            string w = where(rf, own_r, ln, rfiles!.Get(q.addr), main_file_r, R_lines);
            string txt = 0 < ln && ln <= R_lines.Count && !w.StartsWith("hdr", StringComparison.Ordinal) ? R_lines[ln - 1].Strip() : _hdr_line(rfiles!.Get(q.addr), ln);
            return (ln, txt, w);
        }

        var an = analyse(G, rres.O!, rres, tline, rline);
        @out.Update([("status", "ok"), ("rows", rres.rows), ("nrows", an["nrows"]), ("places", an["places"]), ("row_kinds", an["row_kinds"]),
            ("tfunc", own_t?.name), ("secs", round(time() - t0, 1))]);
        @out.Update(summarise(an.List("places")));
        return @out;
    }
    /// <summary>[tuple(f) for f in flips]</summary>
    static Lst<Val> flips(Val v) => new((v.Obj as IEnumerable<Val> ?? []).Select(f => f.As<Lst<Val>>() is Lst<Val> l ? new Tup([.. l]) : f));

    public static readonly Dict<string, Lst<string>> _HDR = new();

    // rcpairs.py:666
    public static string _hdr_line(string? f, long ln) {
        if (!on(f)) return "";
        if (!_HDR.Has(f!)) {
            try {
                _HDR[f!] = new(read(f!).Split('\n'));
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
                _HDR[f!] = [];
            }
        }
        var L = _HDR[f!];
        return 0 < ln && ln <= L.Count ? L[ln - 1].Strip() : "";
    }

    // rcpairs.py:678
    public static Obj _one_safe(string a, Obj rec, string sample, string outdir) {
        Obj r;
        try {
            r = one(a, rec, sample);
        } catch (Exception ex) {
            r = new([("addr", a), ("sample", sample), ("status", "error"), ("err", F("%s: %s", errname(ex), ex.Message.Cut(null, 200))),
                ("tb", (ex.StackTrace ?? "").Cut(-800))]);
        }
        save(path(outdir, a + ".json"), Json.dumps(r));
        return r;
    }
    /// <summary>_one_safe for a worker process: x = (address, record, sample, folder)</summary>
    public static Val _job(Val a) => Val.Of(_one_safe((string)a[0], a[1].As<Obj>()!, (string)a[2], (string)a[3]));

    // rcpairs.py:688
    public static Lst<Obj> _bench_rows(string s, string bench = "") {
        string p = path(OUT, F("rcbench_%s%s.jsonl", s, on(bench) ? "_" + bench : ""));
        return new(read(p).Split('\n').Where(l => on(l.Strip())).Select(l => Json.loads(l).As<Obj>()!));
    }

    // rcpairs.py:693
    public static string _outdir(string tag) {
        string d = path(OUT, on(tag) ? F("pairs_%s", tag) : "pairs");
        Directory.CreateDirectory(d);
        return d;
    }

    // rcpairs.py:699
    public static void run(Lst<string> samples, long procs = 2, string tag = "", string bench = "") {
        string d = _outdir(tag);
        Lst<(string a, Obj r, string s)> jobs = [];
        foreach (string s in samples)
            foreach (var r in _bench_rows(s, bench))
                if (r.Get("status") == "ok" && r.Long("best_rows", 0) > 0) jobs.Add((r.Str("addr"), r, s));
        double t0 = time();
        print(F("%d non-exact functions with a reader text in %s", jobs.Count, " ".Join(samples)));
        flush();
        Lst<Obj> res = [];

        void say(Obj r) {
            print(F("%s %-10s %s", r["addr"], r.Get("status"), r.Get("status") == "ok" ? F("rows %s (bench %s) root places %s classes %s %.0fs",
                r.Get("rows"), r.Get("bench_rows"), r.Get("root_places"), r.Get("classes"), r.Get("secs", 0))
                : (r.StrOr("err") ?? "").Cut(null, 120).Replace("\n", " ")));
            flush();
        }
        if (procs > 1) {
            foreach (var v in Pool.map("rcpairs._job", jobs.Select(j => (object?)new Tup(j.a, Val.Of(j.r), j.s, d)), procs)) {
                res.Add(v.As<Obj>()!);
                say(res[-1L]);
            }
        } else {
            foreach (var (a, r, s) in jobs) {
                res.Add(_one_safe(a, r, s, d));
                say(res[-1L]);
            }
        }
        var st = new Counter<string>(res.Select(r => r.Str("status")));
        print(F("done %.0f s: %s", time() - t0, st));
        flush();
    }

    // ---------------------------------------------------------------- tables
    /// <summary>-> {sample: (bench rows, {addr: pairs record})}</summary>
    // rcpairs.py:730
    public static Dict<string, (Lst<Obj> B, Dict<string, Obj> P)> load(Lst<string> samples, string tag = "", string bench = "") {
        string d = _outdir(tag);
        Dict<string, (Lst<Obj>, Dict<string, Obj>)> @out = new();
        foreach (string s in samples) {
            var B = _bench_rows(s, bench);
            Dict<string, Obj> P = new();
            foreach (var r in B)
                if (r.Get("status") == "ok" && r.Long("best_rows", 0) > 0) {
                    string addr = r.Str("addr");
                    string p = path(d, addr + ".json");
                    if (File.Exists(p)) {
                        var x = Json.loads(read(p)).As<Obj>()!;
                        if (x.Get("best_opts") == r.Get("best_opts") && x.Get("bench_rows") == r.Get("best_rows")) P[addr] = x;
                        else P[addr] = new([("addr", addr), ("status", "stale")]);
                    }
                }
            @out[s] = (B, P);
        }
        return @out;
    }

    public static readonly Lst<(long lo, long hi, string nm)> BINS = [(0, 0, "0"), (1, 1, "1"), (2, 3, "2-3"), (4, 10, "4-10"), (11, 1L << 30, ">10")];

    /// <summary>the numbers of one sample (stats)</summary>
    public sealed class Stats {
        public long n, ne, ne_ok, an, notruth, noroot, ins, meas, rows_ripple, rows_root, same_flags_ok, same_flags;
        public Counter<string> other = new(), classes = new(); public Lst<long> rp = []; public double density; public Dict<string, long> bins = new();
    }

    // rcpairs.py:753
    public static Stats stats(Lst<Obj> B, Dict<string, Obj> P) {
        Lst<Obj> ok = new(B.Where(r => r.Get("status") == "ok"));
        Lst<Obj> exact = new(ok.Where(r => r["best_rows"] == 0));
        Lst<Obj> ne = new(B.Where(r => !(r.Get("status") == "ok" && r["best_rows"] == 0) && r.Get("status") != "thunk"));
        Lst<Obj> ne_ok = new(ok.Where(r => r["best_rows"] > 0));
        Val status(Obj r, Val dflt = default) => P.TryGet(r.Str("addr"), out var q) ? q.Get("status", dflt) : dflt;
        Lst<Obj> an = new(ne_ok.Where(r => status(r) == "ok").Select(r => P[r.Str("addr")]));
        Lst<long> rp = new(an.Select(x => x.Long("root_places")));
        long ins = sum(exact, r => r.Long("n")) + sum(an, x => x.Long("n"));
        Counter<string> bins = new();
        foreach (long v in (Lst<long>)[0] * exact.Count + rp)
            foreach (var (lo, hi, nm) in BINS)
                if (lo <= v && v <= hi) bins[nm] += 1;
        long meas = exact.Count + an.Count;
        Counter<string> classes = new();
        foreach (var x in an) {
            Counter<string> c = new();
            foreach (var (k, v) in x.Sub("classes").Items) c[k] = (long)v;
            classes = classes + c;
        }
        return new Stats { n = B.Count, ne = ne.Count, ne_ok = ne_ok.Count, an = an.Count,
            notruth = Py.count(ne_ok, r => status(r) == "notruth"),
            other = new(ne_ok.Where(r => status(r) != "ok" && status(r) != "notruth").Select(r => str(status(r, "missing")))),
            noroot = Py.count(rp, v => v == 0), rp = rp, ins = ins, meas = meas,
            density = ins != 0 ? 1000.0 * sum(rp) / ins : 0.0,
            rows_ripple = sum(an, x => x.Long("rows_ripple")), rows_root = sum(an, x => x.Long("rows_root")),
            bins = dict(BINS.Select(q => (q.nm, bins[q.nm]))),
            same_flags_ok = Py.count(an, x => on(x.Get("same_flags")) && x["nrows"] == x["bench_rows"]),
            same_flags = Py.count(an, x => on(x.Get("same_flags"))),
            classes = classes };
    }

    // rcpairs.py:780
    public static Lst<string> summary_lines(Dict<string, (Lst<Obj> B, Dict<string, Obj> P)> data) {
        Lst<string> L = [F("| sample | functions | not exact | with reader text | analysed (truth verifies) | no truth | no root place | " +
            "root places / fn (median, mean, max) | place density (root / 1,000 ins, %s) | rows ripple : root | " +
            "functions by root places 0 / 1 / 2-3 / 4-10 / >10 (exact = 0) | rows == bench (same flags) |", "measurable"),
            "|---|---|---|---|---|---|---|---|---|---|---|---|"];
        foreach (var (s, (B, P)) in data.Items) {
            var x = stats(B, P);
            var rp = x.rp;
            L.Add(F("| %s | %d | %d | %d | %d | %d | %d | %s | %.2f (%d fn, %d ins) | %d : %d | %s | %d / %d |",
                s, x.n, x.ne, x.ne_ok, x.an, x.notruth, x.noroot,
                on(rp) ? F("%.0f, %.1f, %d", median(rp.Select(v => (double)v)), mean(rp.Select(v => (double)v)), max(rp)) : "-",
                x.density, x.meas, x.ins, x.rows_ripple, x.rows_root,
                " / ".Join(BINS.Select(q => F("%.0f %%", 100.0 * x.bins[q.nm] / max(1, x.meas)))),
                x.same_flags_ok, x.same_flags));
        }
        return L;
    }

    // rcpairs.py:797
    public static string _fmt_lines(Val ls) {
        string s = " ; ".Join((ls.Obj as IEnumerable<Val> ?? []).Select(q => ((string)q[2] != "own" ? F("[%s] ", q[2]) : "") + F("L%d `%s`", q[0], ((string)q[1]).Cut(null, 110))));
        return on(s) ? s : "-";
    }

    // rcpairs.py:801
    public static Lst<string> signature_lines(Dict<string, (Lst<Obj> B, Dict<string, Obj> P)> data, long top = 25) {
        Lst<(string a, Obj p)> roots = [], orders = [], structural = []; Counter<string> classes = new();
        long nfun = 0;
        long distinct(Lst<(string a, Obj p)> l) => set(l.Select(q => q.a)).Count;
        IEnumerable<string> strs(Val v, long n) => v.As<Lst<Val>>()!.Cut(null, n).Select(q => (string)q);
        foreach (var (_, (_, P)) in data.Items)
            foreach (var (a, x) in P.Items) {
                if (x.Get("status") != "ok") continue;
                nfun += 1;
                foreach (var pv in x.List("places")) {
                    var p = pv.As<Obj>()!;
                    classes[p.Str("cls") + (on(p.Get("structural")) ? "/structural" : "")] += 1;
                    if (p.Str("cls") == "root") (on(p["structural"]) ? structural : roots).Add((a, p));
                    else if (p.Str("cls") == "order") orders.Add((a, p));
                }
            }
        Lst<string> L = ["", F("Places by class over %d analysed functions: %s", nfun, ", ".Join(
            sorted(classes.Items, kv => -kv.v).Select(kv => F("%s %d", kv.k, kv.v)))), ""];
        Dict<string, Lst<(string a, Obj p)>> by = new(() => []);
        foreach (var (a, p) in roots) by[p.Str("prim")].Add((a, p));
        L.Add(F("### The %d most frequent primary signatures (root places, structural ones left out: %d clustered)", top, roots.Count));
        L.Add("");
        L.Add("| # | primary signature (game | ours) | places | functions | coarse (most frequent) |");
        L.Add("|---|---|---|---|---|");
        var order_ = sorted(by.Items, kv => (-(long)kv.v.Count, -distinct(kv.v), kv.k));
        foreach (var (k, (sig, lst)) in enumerate(order_.Cut(null, top))) {
            string cs = new Counter<string>(lst.Select(q => q.p.Str("coarse"))).MostCommon(1)[0L].k;
            L.Add(F("| %d | `%s` | %d | %d | %s |", k + 1, sig.Replace("|", "\\|"), lst.Count, distinct(lst), cs.Replace("|", "\\|")));
        }
        L.Add("");
        foreach (var (k, (sig, lst)) in enumerate(order_.Cut(null, top))) {
            L.Add(F("#### %d. `%s` (%d places, %d functions)", k + 1, sig, lst.Count, distinct(lst)));
            Dict<string, Lst<(string a, Obj p)>> ss = new(() => []);
            foreach (var (a, p) in lst) ss[p.Str("ssig")].Add((a, p));
            foreach (var (s2, l2) in sorted(ss.Items, kv => -(long)kv.v.Count).Cut(null, 3)) {
                var (a, p) = l2[0L];
                L.Add(F("- %d x source `%s`", l2.Count, s2.Cut(null, 300)));
                L.Add(F("  - e.g. %s at %s: T %s | R %s", a, p["win"][0], _fmt_lines(p["tl"]), _fmt_lines(p["rl"])));
                L.Add(F("  - game: %s", " ; ".Join(strs(p["g"], 8).Select(q => q.SplitBy(" ", 1)[1L]))));
                L.Add(F("  - ours: %s", " ; ".Join(strs(p["o"], 8))));
            }
            L.Add("");
        }
        L.Add("### Coarse roll-up (root places, structural left out): 15 most frequent");
        L.Add("");
        var cc = new Counter<string>(roots.Select(q => q.p.Str("coarse")));
        foreach (var (sig, n) in cc.MostCommon(15)) L.Add(F("- %d x `%s`", n, sig));
        L.Add("");
        L.Add(F("### Order places (equal instruction multisets): line pairs clustered, 15 most frequent of %d", orders.Count));
        L.Add("");
        Dict<string, Lst<(string a, Obj p)>> oc = new(() => []);
        foreach (var (a, p) in orders) oc[p.Str("ssig")].Add((a, p));
        foreach (var (s2, l2) in sorted(oc.Items, kv => -(long)kv.v.Count).Cut(null, 15)) {
            var (a, p) = l2[0L];
            L.Add(F("- %d x `%s`; e.g. %s at %s: T %s | R %s; game: %s",
                l2.Count, s2.Cut(null, 250), a, p["win"][0], _fmt_lines(p["tl"]), _fmt_lines(p["rl"]),
                " ; ".Join(strs(p["g"], 6).Select(q => q.SplitBy(" ", 1)[1L]))));
        }
        L.Add("");
        L.Add(F("### Structural root places (more than 12 rows or more than 2 source lines on a side): %d", structural.Count));
        Counter<string> hist = new();
        foreach (var (_, p) in structural) {
            long n = p.List("rows").Count;
            hist[n <= 12 ? "1-12" : n <= 30 ? "13-30" : n <= 100 ? "31-100" : ">100"] += 1;
        }
        L.Add("");
        L.Add("by rows: " + ", ".Join(((string[])["1-12", "13-30", "31-100", ">100"]).Select(k => F("%s: %d", k, hist[k]))));
        L.Add("");
        foreach (var (a, p) in sorted(structural, ap => -(long)ap.p.List("rows").Count).Cut(null, 15))
            L.Add(F("- %s at %s: %d rows, T lines %d, R lines %d, primary `%s`",
                a, p["win"][0], p.List("rows").Count, p.List("tl").Count, p.List("rl").Count, p.Str("prim").Cut(null, 160)));
        return L;
    }

    // rcpairs.py:874
    public static Lst<string> table(Lst<string> samples, string tag = "", string bench = "", bool only_summary = false, long top = 25) {
        var data = load(samples, tag, bench);
        var L = summary_lines(data);
        if (!only_summary) L.Extend(signature_lines(data, top));
        print("\n".Join(L));
        return L;
    }

    // rcpairs.py:883
    public static void catalogue(string path, Lst<string> groups, string tag = "", string bench = "") {
        Lst<string> L = [F("# Place catalogue (rcpairs; reader vs stored truth, %s)", strftime("%Y-%m-%d %H:%M")), "",
            "Generated by `rc rcpairs catalogue`. Method: docstring of rcpairs. Game source " +
            "lines are quoted from the stored truths (private file).", ""];
        Lst<string> allS = [];
        Dict<string, (Lst<Obj> B, Dict<string, Obj> P)> data;
        foreach (string g in groups) {
            var q = g.SplitBy("=", 1);
            string nm = q[0L];
            var ss = q[1L].SplitBy(",");
            allS.Extend(ss);
            L.Add(F("## %s (%s)", nm, ", ".Join(ss)));
            L.Add("");
            data = load(ss, tag, bench);
            L.Extend(summary_lines(data));
            L.Extend(signature_lines(data));
            L.Add("");
        }
        L.Add(F("## all (%s)", ", ".Join(allS)));
        L.Add("");
        data = load(allS, tag, bench);
        L.Extend(summary_lines(data));
        L.Extend(signature_lines(data));
        save(path, "\n".Join(L) + "\n");
        print(F("written %s (%d lines)", path, L.Count));
    }

    // rcpairs.py:907
    public static void show(Obj r) {
        if (r.Get("status") != "ok") {
            print(Json.dumps(new Obj(r.Items.Where(q => q.k != "tb")), indent: 1).Cut(null, 2000));
            return;
        }
        print(F("%s size %s n %s flags %s (bench %s) truth %s, function %s: rows %d (bench %s), root places %d, classes %s",
            r["addr"], r["size"], r["n"], r["flags"], r["bench_flags"], r["origin"], r.Get("tfunc"), r["rows"],
            r["bench_rows"], r["root_places"], r["classes"]));
        foreach (var pv in r.List("places")) {
            var p = pv.As<Obj>()!;
            print(F("-- %s%s at %s..%s rows %s", p["cls"], on(p["structural"]) ? " (structural)" : "", p["win"][0],
                p["win"][1], " ".Join(p.List("rows").Select(k => (string)k))));
            print(F("   primary %s   | coarse %s", p["prim"], p["coarse"]));
            print(F("   T: %s", _fmt_lines(p["tl"])));
            print(F("   R: %s", _fmt_lines(p["rl"])));
            foreach (var q in p.List("pr").Cut(null, 30)) print(F("     %-7s %-46s | %s", q[2], q[0], q[1]));
        }
    }

    // rcpairs.py:924
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(2);
        }
        string? opt(string k, string? d = null) => argv.Contains(k) ? argv[argv.Index(k) + 1] : d;
        string cmd = argv[0L];
        if (cmd == "one") {
            var r = one(argv[1L], sample: opt("--sample"), bench: opt("--bench", "")!);
            if (argv.Contains("--show")) show(r);
            else print(Json.dumps(new Obj(((string[])["addr", "status", "rows", "bench_rows", "same_flags",
                "root_places", "classes", "err"]).Select(k => (k, r.Get(k))))));
        } else if (cmd == "run") {
            Lst<string> ss = new(argv.Cut(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal) && a != opt("--procs") && a != opt("--tag") && a != opt("--bench")));
            run(ss, int64(opt("--procs", "2")!), opt("--tag", "")!, opt("--bench", "")!);
        } else if (cmd == "table") {
            Lst<string> ss = new(argv.Cut(1).Where(a => !a.StartsWith("--", StringComparison.Ordinal) && a != opt("--tag") && a != opt("--bench") && a != opt("--top")));
            table(ss, opt("--tag", "")!, opt("--bench", "")!, argv.Contains("--summary"), int64(opt("--top", "25")!));
        } else if (cmd == "catalogue") {
            Lst<string> gs = new(argv.Cut(2).Where(a => a.Contains('=')));
            catalogue(argv[1L], gs, opt("--tag", "")!, opt("--bench", "")!);
        }
    }
}
