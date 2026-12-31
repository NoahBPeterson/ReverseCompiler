/// <summary>rcil0: the compiler's instruction list as the optimizer receives it (IL0), captured with its symbols.
/// 
/// IL0 = the tuple list of a function at GlobalOptimize:enter: the front end's statements in order, inline expansion
/// already done (rc_passes section 21), nothing optimized yet.  Two sources with the same IL0 compile to the same code, and
/// text &lt;-> IL0 is close to syntax-directed, so IL0 is the level at which a reader's candidate and a true source can be
/// compared like for like, and the level a printer (rcprint) turns back into text.
/// 
///   capture(text, flags, point="GlobalOptimize:enter") -> {decorated name: FN}
///       FN = {"name", "rows": [row], "syms": {ptr: sym}, "formals": [leaf], "labels": {tuple ptr: n}}
///       row  = rcil row (i, p, kind, fl, op, cc, line, ty, src, dst) with every leaf extended by
///              "def" (the tuple that defines the leaf's value, 0 when none: tree edge of an expression),
///              "lfl" (leaf flags at +0x1c) and, for code addresses, "label" (n) or "callee" (name)
///       sym  = {"p", "id", "name", "size", "type", "cls", "kind", "base", "off", "f9", "f31", "fl"}
///              kind: the symbol's storage kind byte (+8): 5 = formal, 4 = local (others as the compiler set them)
///   CLI: rcil0 FILE.cpp [--flags "..."] [--name SUBSTR] [--raw]     list the IL0 of the functions of a file
///        --raw adds opcode numbers, condition codes and the size / class of every leaf (for the opcode dictionary)
///        --stmts prints the statements (tuples folded back into expression trees) instead of the tuples
///        rcil0 diff ADDR --bench B          true source against the reader's candidate, statement by statement
///        rcil0 census SAMPLE --bench B [--limit N]   the same for every non-exact function with a true source
///        rcil0 table --bench B              hunk classes by number of functions (ranks what to read next)</summary>
public static partial class rcil0 {
    const string DOC = """
        rcil0: the compiler's instruction list as the optimizer receives it (IL0), captured with its symbols.

        IL0 = the tuple list of a function at GlobalOptimize:enter: the front end's statements in order, inline expansion
        already done (rc_passes section 21), nothing optimized yet.  Two sources with the same IL0 compile to the same code, and
        text <-> IL0 is close to syntax-directed, so IL0 is the level at which a reader's candidate and a true source can be
        compared like for like, and the level a printer (rcprint) turns back into text.

          capture(text, flags, point="GlobalOptimize:enter") -> {decorated name: FN}
              FN = {"name", "rows": [row], "syms": {ptr: sym}, "formals": [leaf], "labels": {tuple ptr: n}}
              row  = rcil row (i, p, kind, fl, op, cc, line, ty, src, dst) with every leaf extended by
                     "def" (the tuple that defines the leaf's value, 0 when none: tree edge of an expression),
                     "lfl" (leaf flags at +0x1c) and, for code addresses, "label" (n) or "callee" (name)
              sym  = {"p", "id", "name", "size", "type", "cls", "kind", "base", "off", "f9", "f31", "fl"}
                     kind: the symbol's storage kind byte (+8): 5 = formal, 4 = local (others as the compiler set them)
          CLI: rcil0 FILE.cpp [--flags "..."] [--name SUBSTR] [--raw]     list the IL0 of the functions of a file
               --raw adds opcode numbers, condition codes and the size / class of every leaf (for the opcode dictionary)
               --stmts prints the statements (tuples folded back into expression trees) instead of the tuples
               rcil0 diff ADDR --bench B          true source against the reader's candidate, statement by statement
               rcil0 census SAMPLE --bench B [--limit N]   the same for every non-exact function with a true source
               rcil0 table --bench B              hunk classes by number of functions (ranks what to read next)

        """;
    public static readonly Lst<string> DEFAULT_FLAGS = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
    public static readonly Dict<long, string> BINOP = new([(0x52c, "+"), (0x52d, "-"), (0x52e, "*"), (0x530, "<<"), (0x531, "&"), (0x532, "|"), (0x533, "^"), (0x534, "/"), (0x535, "%"), (0x537, ">>")]);
    public static readonly Dict<long, string> UNOP = new([(0x515, "~"), (0x516, "-")]);
    public static readonly Dict<long, string> REL = new([(1, "=="), (2, "!="), (3, "<"), (4, ">"), (5, "<="), (6, ">=")]);
    public static readonly Dict<long, string> CLS = new([(1, "s"), (2, "u"), (5, "f"), (8, "v"), (9, "c")]);
    public static readonly Rx TYPE_RE = re.compile(@":[sufkcv]\d+|\([sufkcv]\d+\)|cmp[sufkcv]|(?<=[-+*/%&|^<>])[sufkcv]\d+(?= )");
    public static readonly Rx CONST_RE = re.compile(@"#f?-?[0-9a-f]+");

    /// <summary>flow graph of a function: one [original number, successors, predecessors] per block in layout order; the arcs in
    /// the order of the compiler's lists (FgAddArc puts a new one at the head of both), blocks as layout indices.
    /// Block: +0 next, +8 predecessor arcs, +0xc successor arcs, +0xb8 number; arc: +0 next of the source's list,
    /// +4 next of the sink's list, +8 source, +0xc sink.</summary>
    // rcil0.py:35
    public static Lst<(long n, Lst<long> to, Lst<long> from)>? flow(rctrace.Tracer t, long f) {
        var B = new Lst<long>(); long b = t.u32(t.u32(f + 8));
        try {
            while (b != 0 && B.Count < 20000) {
                B.Add(b);
                b = t.u32(b);
            }
            var at = dict(enumerate(B).Select(q => (q.x, q.i)));
            var G = new Lst<(long n, Lst<long> to, Lst<long> from)>();
            foreach (long B1 in B) {
                var su = new Lst<long>(); long a = t.u32(B1 + 0xc);
                while (a != 0 && su.Count < 5000) {
                    su.Add(at.Get(t.u32(a + 0xc), -1));
                    a = t.u32(a);
                }
                var pr = new Lst<long>(); a = t.u32(B1 + 8);
                while (a != 0 && pr.Count < 5000) {
                    pr.Add(at.Get(t.u32(a + 8), -1));
                    a = t.u32(a + 4);
                }
                G.Add((t.u32(B1 + 0xb8), su, pr));
            }
            return G;
        } catch (MemoryError) {
            return null;
        }
    }

    /// <summary>what capture gives: exit code and messages of the compiler, the lists by decorated name (funcs) or, when several points
    /// were asked for, by (name, point) (at), and every call in time order (seq)</summary>
    public sealed class Cap {
        public long rc;
        public string @out = "";
        public Dict<string, rcil.Fun> funcs = new();
        public Dict<(string, string), rcil.Fun> at = new();
        public Lst<(string, string, rcil.Fun)> seq = [];
        public static implicit operator Val(Cap c) => Val.Of(new Obj([("rc", c.rc), ("out", c.@out), ("funcs", Val.Of(c.funcs)), ("seq", Val.Of(c.seq))]));
    }

    /// <summary>instruction lists at a point of the compiler; seq = [points]: every call of every point in time order,
    /// result.seq = [(point, function, F)], up to the function's first GlobalOptimize; with span = (first routine,
    /// last routine, function name) from the entry of the one to the return of the other, for that function;
    /// only = test of a decorated name: the other functions of the file are not read; points = several points: the
    /// functions are in result.at under (name, point)</summary>
    // rcil0.py:62
    public static Cap capture(string text, IEnumerable<string>? flags = null, string point = "GlobalOptimize:enter", long timeout = 300, IEnumerable<string>? seq = null,
            (string first, string last, string name)? span = null, Func<string, bool>? only = null, IEnumerable<string>? points = null) {
        var R = new Cap(); var closed = new Set<string>(); var live = new Dict<string, long>();
        var t = new rctrace.Tracer();
        var il = new rcil.IL(t);
        var last = new Dict<long, (long, string)>();
        Lst<string> asked = new(seq ?? []);

        rcil.Sym symrec(long s) {
            var d = il.sym(s).copy();
            try {
                var b = t.mem(s, 0x64);
                d.hex = b.Hex();
                d.kind = b[8];
                d.f9 = b[9];
                d.f31 = b[0x31];
                d.deflink = b.U32(0x18);
                d.cls = d.type >> 12 & 0x1f;
                d.tsize = d.type & 0xfff;
                if (d.kind is 3 or 4 or 5 && b.U32(4) is var fe and not 0 && (t.mem(fe + 0x3f, 1)[0] & 1) != 0) d.vow = 1;
            } catch (MemoryError) {
                (d.kind, d.f9, d.f31, d.deflink, d.cls, d.tsize) = (-1, 0, 0, 0, 0, 0);
            }
            return d;
        }

        var scoped = new Dict<long, (long f, Lst<(rcil.Scope s, Lst<long> fe)> L)>();   // per thread: scopes of the function, read just before they go

        // the front end's scope markers (0x598 begin with its list of locals, 0x599 end) at ItfRemoveScopes
        Val scopes(rctrace.Tracer t, rctrace.Ctx c) {
            try {
                long f = il.func();
                long p = t.u32(t.u32(t.u32(f + 8)) + 0x1c), n = 0, k = 0;
                var st = new Lst<long>(); var L = new Lst<(rcil.Scope s, Lst<long> fe)>();
                while (p != 0 && n < 200000) {
                    n += 1;
                    var b = t.mem(p, 0x2c);
                    long op = b.U32(8) & 0xffff;
                    if (b[0xc] == 0x16 && op == 0x598) {
                        var fe = new Lst<long>(); long q = b.U32(0x28);
                        while (q != 0 && fe.Count < 4000) {
                            fe.Add(t.u32(q + 4));
                            q = t.u32(q);
                        }
                        L.Add((new rcil.Scope { up = st.Count > 0 ? st[-1] : null, n = fe.Count, lo = k }, fe));
                        st.Add(L.Count - 1);
                    } else if (b[0xc] == 0x16 && op == 0x599) {
                        if (st.Count > 0) L[st.Pop()].s.hi = k;
                    } else if ((b[0xd] & 1) != 0 && b[0xc] is not (0x17 or 0x18)) {
                        k += 1;
                        if (st.Count > 0) L[st[-1]].s.rows.Add(p);
                    }
                    p = b.U32(4);
                }
                foreach (var (x, _) in L) x.whole = x.up is null && x.lo == 0 && (x.hi ?? k) == k;   // the function's own scope holds every instruction
                scoped[t.tid] = (f, L);
            } catch (MemoryError) {
            }
            return default;
        }

        void hook(rctrace.Tracer t, rctrace.Ctx c, Val saved, string where) {
            long f; string nm;
            try {
                f = il.func();
                nm = t.cstr(t.u32(t.u32(f) + 4), 400);
            } catch (MemoryError) {
                return;
            }
            if (only is not null && !only(nm)) return;
            if (span is { } sp) {
                if (nm != sp.name) return;
                if (where == sp.first + ":enter") live[nm] = 1;
                if (live.Get(nm, 0) != 1) return;
                if (where == sp.last + ":leave") live[nm] = 2;
            }
            if (!last.TryGet(t.tid, out var was) || was != (f, nm)) {
                last[t.tid] = (f, nm);
                il.reset();
            }
            Lst<rcil.Row> rows;
            try {
                rows = il.read(f);
            } catch (MemoryError) {
                return;
            }
            var labels = new Dict<long, long>(); var syms = new Dict<long, rcil.Sym>(); var formals = new Lst<rcil.Leaf>();
            foreach (var r in rows)
                if (r.kind == 0x1a) {
                    long n = set(labels.Values).Count + 1;
                    labels[r.p!.Value] = n;
                    try {
                        labels[t.u32(r.p.Value + 0x2c)] = n;                          // the label record a branch's code-address leaf holds
                    } catch (MemoryError) {
                    }
                }
            var need = new Set<long>();

            void ext(rcil.Leaf o) {
                try {
                    var b = t.mem(o.p!.Value, 0x40);
                    o.hex = b.Hex();
                    o.def = b.U32(0x18);
                    o.lfl = b.U32(0x1c);
                    if (o.k == 6) o.al = b.U32(0x28);                                 // alias class of a memory operand
                } catch (MemoryError) {
                    (o.def, o.lfl) = (0, 0);
                }
                if (o.k is 1 or 2 or 3 && on(o.sym)) need.Add(o.sym!.Value);
                if (o.k is 5 or 6 && on(o.msym)) need.Add(o.msym!.Value);
                if (o.k == 4) {
                    long to = o.target!.Value;
                    if (labels.TryGet(to, out long l)) o.label = l;
                    else
                        try {                                                         // a function: the front end's record, name at +4
                            string nm2 = t.cstr(t.u32(to + 4), 400);
                            o.callee = nm2 != "" && all(nm2, ch => 32 < ch && ch < 127) ? nm2 : "?" + x(to);
                            long vow = t.u32(to + 0x20) & 0xc000000;
                            try {
                                // Tuple::QueryCallSideEffect 1010ab20 / Tuple::QueryCallSsrSideEffect 1010ad40:
                                // same-TU callee with empty mod-set -> GoptCanonicalize 10110030 drops void calls
                                if (t.u8(to + 0x34) == 4 && (t.u32(to + 0x3b) & 0x8000) != 0 && (t.u32(to + 0x5c) & 0x20000) == 0) {
                                    long cg = t.u32(to + 0x58);
                                    if (cg != 0 && (t.u8(cg + 0x89) & 0x80) != 0 && (t.u8(cg + 0x8b) & 2) == 0 && (t.u32(cg + 0xfc) & 0x100) == 0) {
                                        long mod = t.u32(cg + 0x6c);
                                        if (mod != 0 && t.u32(mod) == 0) vow |= 1;
                                    }
                                }
                            } catch (MemoryError) { }
                            if (vow != 0) o.vow = vow;
                        } catch (MemoryError) {
                            o.callee = "?" + x(to);
                        }
                }
            }

            foreach (var r in rows) {
                try {
                    r.hex = t.mem(r.p!.Value, 0x40).Hex();
                    if (r.kind == 0x1a) r.lrec = t.mem(t.u32(r.p.Value + 0x2c), 0x60).Hex();   // the label record a branch points at
                } catch (MemoryError) {
                    r.hex ??= "";
                }
                foreach (var o in (r.src ?? []).Concat(r.dst ?? [])) ext(o);
                if (r.kind == 0x17 && formals.Count == 0)
                    try {
                        formals = il.leaves(t.u32(r.p!.Value + 0x2c));
                        foreach (var o in formals) ext(o);
                    } catch (MemoryError) {
                        formals = [];
                    }
            }
            foreach (var r in rows) {
                if ((r.fl & 1) == 0) continue;
                long p = r.p!.Value;
                long? label(long d) => labels.TryGet(d, out long l) ? l : null;
                try {
                    if (r.kind == 0x12) r.intr = t.u32(p + 0x48);                     // intrinsic: its number
                    else if (r.kind == 0x13) {                                        // switch: default label, (low, high, label) per case range
                        long d = t.u32(p + 0x3c);
                        r.@default = label(d);
                        r.table = (long)t.u8(p + 0x50) & 1;
                        long q = t.u32(p + 0x40); var cs = new Lst<(Int, Int, long?)>();
                        while (q != 0 && cs.Count < 4000) {
                            cs.Add((t.i32(q + 0x10), t.i32(q + 0x14), label(t.u32(q + 0x18))));
                            q = t.u32(q + 4);
                        }
                        r.cases = cs;
                    }
                } catch (MemoryError) {
                }
            }
            foreach (long s in sorted(need))
                try {
                    syms[s] = symrec(s);
                    long b = syms[s].@base ?? 0;
                    if (b != 0 && b != s && !syms.Has(b)) syms[b] = symrec(b);        // the object a member symbol belongs to
                } catch (MemoryError) {
                }
            var fe = new Dict<long, long>(); var S = new Lst<rcil.Scope>();
            foreach (var (s, d) in syms.Items)
                if (!on(d.@base) || d.@base == s)
                    try {
                        fe[t.u32(s + 4)] = s;
                    } catch (MemoryError) {
                    }
            if (scoped.TryGet(t.tid, out var own) && own.f == f)
                S = new(own.L.Select(x => x.s with { syms = new(x.fe.Where(y => y != 0 && fe.Has(y)).Select(y => fe[y])) }));
            var Fn = new rcil.Fun { name = nm, rows = rows, syms = syms, formals = formals, labels = labels, scopes = S, cfg = flow(t, f) };
            if (points is not null) R.at[(nm, where)] = Fn;
            else R.funcs[nm] = Fn;
            if (asked.Count > 0 && !closed.Has(nm)) {
                R.seq.Add((where, nm, Fn));
                if (where == "GlobalOptimize:enter" && span is null) closed.Add(nm);
            }
        }

        var want = new Dict<string, Dict<string, string>>();
        foreach (string pt in asked.Count > 0 ? asked + (span is { } z ? [z.first + ":enter", z.last + ":leave"] : ["GlobalOptimize:enter"]) : points ?? [point]) {
            var w = pt.SplitBy(":");
            if (w.Count != 2) throw new ValueError($"a point is ROUTINE:enter or ROUTINE:leave, not {pt}");
            want.SetDefault(w[0], () => new())[w[1]] = pt;
        }

        void hang(string name, Dict<string, string> d) {
            Func<rctrace.Tracer, rctrace.Ctx, Val> e = d.TryGet("enter", out var into) ? (t, c) => {
                hook(t, c, default, into);
                return 1;
            } : (t, c) => 1;
            Action<rctrace.Tracer, rctrace.Ctx, Val>? l = null;
            if (d.TryGet("leave", out var from)) l = (t, c, sv) => hook(t, c, sv, from);
            if (name[0] == '@') t.hooks.SetDefault(int64(name.Cut(1), 16), () => []).Add((e, l));   // "@10065b40": a routine by address (overloaded names)
            else t.on(name, e, l);
        }
        if (!want.Has("ItfRemoveScopes")) t.on("ItfRemoveScopes", (Func<rctrace.Tracer, rctrace.Ctx, Val>)scopes);
        foreach (var (name, d) in want.Items) hang(name, d);
        Lst<string> args = new(flags ?? []);
        var r = t.run(text, args.Count > 0 ? args : DEFAULT_FLAGS.Copy(), timeout: timeout);
        (R.rc, R.@out) = ((long)r["rc"], r.StrOr("out", "")!);
        return R;
    }
    public static Val capture(string text, Val flags) => capture(text, flags.As<Lst<string>>());

    // rcil0.py:259
    public static string leaftext(rcil.Fun F, rcil.Leaf o, bool raw = false) {
        long k = o.k;
        string ty = raw ? $":{o.size}/{o.cls}" : "";
        string named(rcil.Sym? s) => on(s?.name) ? s!.name! : "t" + (s?.id ?? -1);
        if (k is 1 or 2 or 3) {
            var s = F.syms.Get(o.sym ?? 0);
            string nm = named(s);
            if (k == 1) return nm + ty + (on(o.def) ? "'" : "");
            return (k == 3 ? "&" : "") + nm + "." + o.size + ty + (raw ? $"{{k{s?.kind ?? -1}}}" : "");
        }
        if (k == 4) return o.label is long l ? "@L" + l : "@" + (o.callee ?? "None");
        if (k is 5 or 6) {
            var by_p = F._by_p ?? new();
            var parts = new Lst<string>();
            if (on(o.msym)) parts.Add(named(F.syms.Get(o.msym!.Value)));
            foreach (var (key, mul) in new[] { (o.@base, ""), (o.index, "*" + (1L << (int)o.scale!.Value)) })
                if (on(key)) parts.Add((by_p.Get(key!.Value) is { } q ? leaftext(F, q, raw) : "?" + x(key.Value)) + mul);
            if (on(o.disp) || parts.Count == 0) parts.Add(str(o.disp!.Value));
            return (k == 5 ? "lea" : "") + "[" + "+".Join(parts) + "]" + (raw ? ty : "." + o.size);
        }
        if (k == 7) return "#" + o.val!.Value + ty;
        if (k == 8) return "#f" + o.fbytes!.Cut(0, 16) + ty;
        return "k" + x(k);
    }

    // rcil0.py:291
    public static Lst<string> lines(rcil.Fun F, bool raw = false) {
        var @out = new Lst<string>();
        if (on(F.formals)) {
            F._by_p = new();
            @out.Add("  formals: " + ", ".Join(F.formals!.Select(o => leaftext(F, o, raw))));
        }
        foreach (var r in F.rows) {
            if ((r.fl & 1) == 0) {
                if (r.kind == 0x1a) @out.Add($"L{F.labels[r.p!.Value]}:" + (raw && on(r.hex) ? "    ; " + " ".Join(range(16, 112, 8).Select(i => r.hex!.Cut(i, i + 8))) : ""));
                else if (raw && r.kind == 0x16) @out.Add($"  -- pragma {r.op:x3}");
                continue;
            }
            var ops = r.src! + r.dst!;
            F._by_p = dict(ops.Select(o => (o.p!.Value, o)));
            var inner = new Set<long>();
            foreach (var o in ops)
                if (o.k is 5 or 6) {
                    inner.Add(o.@base ?? 0);
                    inner.Add(o.index ?? 0);
                }
            var d = new Lst<string>(r.dst!.Where(o => !inner.Has(o.p!.Value) && o.k is not (0xa or 0xb)).Select(o => leaftext(F, o, raw)));
            var s = new Lst<string>(r.src!.Where(o => !inner.Has(o.p!.Value) && o.k is not (0xa or 0xb)).Select(o => leaftext(F, o, raw)));
            string head = $"op_{r.op:x3}";
            if (raw) head += $" cc{r.cc!.Value} k{r.kind:x} ty{r.ty & 0xfff}/{r.ty >> 12 & 0x1f}";
            @out.Add($"  {head.LJust(10)} {", ".Join(d)}{(d.Count > 0 || s.Count > 0 ? " <- " : "")}{", ".Join(s)}    ; line {r.line!.Value}");
        }
        return @out;
    }

    // ---- statements: the tuple list folded back into expression trees
    // rcil0.py:329
    public static string tname(long size, long cls) => (CLS.Get(cls) ?? "k" + cls) + size;

    /// <summary>the statements of one function's IL0.  .out = [(kind, text, row)], kind in
    /// asg store tmp call if goto ret switch label other;  text is canonical: formals P0.., locals L1.., compiler
    /// temporaries with storage T1.., globals G1.. (name kept in .gname), callees by name; anon=True drops the numbers</summary>
    // rcil0.py:333
    public partial class Stmts {
        public rcil.Fun F;
        public bool anon;
        public Dict<long, rcil.Sym> syms;
        public Dict<long, string> names = new();
        public Dict<string, string> gname = new();
        public Dict<string, long> cnt = new([("L", 0), ("T", 0), ("G", 0), ("X", 0)]);
        /// <summary>which instruction defines each expression temporary, and how often it is used</summary>
        public Dict<long, rcil.Row> defs = null!;
        public Dict<long, long> uses = null!;
        public Lst<(string, string, rcil.Row)> @out = [];

        // rcil0.py:338
        public Stmts(rcil.Fun F, bool anon = false) {
            (this.F, this.anon) = (F, anon);
            syms = F.syms;
            foreach (var (i, o) in enumerate(F.formals!)) if (o.sym is long s) names[key(s)] = anon ? "P" : "P" + i;
            analyse();
            build();
        }

        /// <summary>which tuple defines each expression temporary, and how often it is used</summary>
        // rcil0.py:349
        public void analyse() {
            (defs, uses) = (new(), new());
            foreach (var r in F.rows) {
                if ((r.fl & 1) == 0) continue;
                var inn = inner(r);
                foreach (var o in r.dst!) if (o.k == 1 && !inn.Has(o.p ?? 0) && istemp(o)) defs[key(o.sym!.Value)] = r;
                foreach (var o in r.src!) if (o.k == 1 && istemp(o)) uses[key(o.sym!.Value)] = uses.Get(key(o.sym.Value), 0) + 1;
                foreach (var o in r.dst!) if (o.k == 1 && istemp(o) && (inn.Has(o.p ?? 0) || r.src!.Contains(o))) uses[key(o.sym!.Value)] = uses.Get(key(o.sym.Value), 0) + 1;
            }
        }

        // rcil0.py:364
        public Set<long> inner(Lst<rcil.Leaf> ops) {
            var s = new Set<long>();
            foreach (var o in ops) put(s, o);
            return s;
        }
        static Set<long> inner(rcil.Row r) {
            var s = new Set<long>();
            foreach (var o in r.src!) put(s, o);
            foreach (var o in r.dst!) put(s, o);
            return s;
        }
        static void put(Set<long> s, rcil.Leaf o) {
            if (o.k is not (5 or 6)) return;
            if (on(o.@base)) s.Add(o.@base!.Value);
            if (on(o.index)) s.Add(o.index!.Value);
        }

        // rcil0.py:373
        public long key(long s) => syms.Get(s)?.@base is long b && b != 0 ? b : s;

        // rcil0.py:377
        public bool istemp(rcil.Leaf o) => o.sym is long s && syms.Get(s) is { } d && !on(d.phys) && !on(d.name);

        // rcil0.py:381
        public virtual string symname(rcil.Leaf o) => symname(o.sym!.Value);
        string symname(long s) {
            var d = syms.Get(s);
            long k = key(s);
            if (!names.TryGet(k, out var nm)) {
                string c = d?.kind == 4 ? "L" : d?.kind == 3 ? "T" : d?.kind == 5 ? "P" : on(d?.name) ? "G" : "X";
                if (cnt.Has(c)) cnt[c] += 1;
                nm = names[k] = anon || c == "P" ? c : c + cnt[c];
                if (c == "G") gname[nm] = d!.name!;
            }
            long off = k != s ? d?.off ?? 0 : 0;
            return off != 0 ? $"{nm}+{off}" : nm;
        }

        // rcil0.py:397
        public virtual string leaf(rcil.Leaf o, Dict<long, rcil.Leaf> by_p, long depth = 0) {
            long k = o.k;
            string ty = tname(o.size, o.cls);
            if (k == 1) {
                if (!istemp(o)) return "reg";
                long key = this.key(o.sym!.Value);
                if (defs.Get(key) is not { } r) return "t?:" + ty;
                string e = uses.Get(key, 0) == 1 && depth < 60 ? expr(r, depth + 1) : tmpname(key);
                var d = r.dst!.FirstOrDefault(x => x.k == 1);
                if (d is not null && (d.size != o.size || d.sym != o.sym) && o.size < d.size) return $"({ty}){e}";   // a narrower part of the value: truncation
                return e;
            }
            if (k == 2) return $"{symname(o)}:{ty}";
            if (k == 3) return "&" + symname(o);
            if (k == 4) {
                if (o.label is long l) return anon ? "L" : "L" + l;
                return anon ? "@fn" : "@" + (o.callee ?? "None").SplitBy("@")[0].LStrip("?");
            }
            if (k is 5 or 6) {
                var parts = new Lst<string>();
                if (on(o.msym)) parts.Add(symname(new rcil.Leaf { sym = o.msym }));      // (rcprint.Canon has names of its own)
                if (on(o.@base)) parts.Add(by_p.Get(o.@base!.Value) is { } q ? leaf(q, by_p, depth + 1) : "?");
                if (on(o.index)) parts.Add((by_p.Get(o.index!.Value) is { } q ? leaf(q, by_p, depth + 1) : "?") + "*" + (1L << (int)o.scale!.Value));
                if (on(o.disp) || parts.Count == 0) parts.Add(str(o.disp!.Value));
                string a = "+".Join(parts);
                return k == 5 ? $"&[{a}]" : $"[{a}]:{ty}";
            }
            if (k == 7) return "#" + o.val!.Value;
            if (k == 8) return "#f" + o.fbytes!.Cut(0, 16);                           // kept as an 8-byte double for both sizes
            return "k" + x(k);
        }

        // rcil0.py:441
        public string tmpname(long key) {
            if (names.TryGet(key, out var nm)) return nm;
            cnt["X"] += 1;
            return names[key] = anon ? "t" : "t" + cnt["X"];
        }

        /// <summary>operands of an instruction without those that are parts of an address, and all of them by their number</summary>
        // rcil0.py:447
        public (Lst<rcil.Leaf>, Lst<rcil.Leaf>, Dict<long, rcil.Leaf>) tops(rcil.Row r) {
            var inn = inner(r); var by_p = new Dict<long, rcil.Leaf>();
            var src = new Lst<rcil.Leaf>(r.src!.Count); var dst = new Lst<rcil.Leaf>(r.dst!.Count);
            foreach (var o in r.src!) {
                by_p[o.p!.Value] = o;
                if (!inn.Has(o.p.Value) && o.k is not (0xa or 0xb)) src.Add(o);
            }
            foreach (var o in r.dst!) {
                by_p[o.p!.Value] = o;
                if (!inn.Has(o.p.Value) && o.k is not (0xa or 0xb)) dst.Add(o);
            }
            return (src, dst, by_p);
        }

        // rcil0.py:455
        public long relcode(rcil.Row r) {
            if (r.hex is null) return 0;
            try {
                return (long)Bytes.FromHex(r.hex).Cut(0x3c, 0x40).ToInt();
            } catch (ValueError) {
                return 0;
            }
        }

        /// <summary>the value a tuple computes, as text</summary>
        // rcil0.py:461
        public virtual string expr(rcil.Row r, long depth = 0) {
            var (src, _, by_p) = tops(r);
            var a = new Lst<string>(src.Select(o => leaf(o, by_p, depth)));
            long op = r.op;
            string ty = tname(r.ty & 0xfff, r.ty >> 12 & 0x1f);
            if (op is 0x510 or 0x50d && a.Count == 1) return a[0];
            if (op == 0x514 && a.Count == 1) return $"({ty}){a[0]}";
            if (a.Count == 1 && UNOP.TryGet(op, out var un)) return un + a[0];
            if (a.Count == 2 && BINOP.TryGet(op, out var bin)) return $"({a[0]} {bin}{(ty is "s4" or "s8" ? "" : ty)} {a[1]})";
            if (op == 0x53d && a.Count == 2) return $"cmp{ty[0]}({a[0]}, {a[1]})";
            if (op == 0x552 && a.Count == 3) return $"({a[0]} {REL.Get(relcode(r)) ?? "r" + relcode(r)} ? {a[1]} : {a[2]})";
            if (op == 0x545) return $"{(a.Count > 0 ? a[0] : "?")}({", ".Join(a.Skip(1))})";
            return $"op_{op:x3}({", ".Join(a)})";
        }

        // rcil0.py:483
        public void build() {
            foreach (var r in F.rows) {
                if ((r.fl & 1) == 0) {
                    if (r.kind == 0x1a) @out.Add(("label", anon ? "L:" : $"L{F.labels[r.p!.Value]}:", r));
                    continue;
                }
                var (src, dst, by_p) = tops(r);
                long op = r.op;
                if (dst.Count > 0 && dst[0].k == 1 && istemp(dst[0])) {
                    long key = this.key(dst[0].sym!.Value), n = uses.Get(key, 0);
                    if (n == 1) continue;                                             // folded into its one use
                    if (n == 0 && op == 0x545) @out.Add(("call", expr(r), r));
                    else {
                        string nm = tmpname(key);
                        @out.Add(("tmp", $"{nm} = {expr(r)}", r));
                    }
                    continue;
                }
                Lst<string> leaves() => new(src.Select(o => leaf(o, by_p)));
                if (op == 0x545) @out.Add(("call", expr(r), r));
                else if (op == 0x546) {
                    var a = leaves();
                    long cc = r.cc!.Value;
                    string rel = REL.Get(cc & 0x1f) ?? "r" + (cc & 0x1f);
                    @out.Add(("if", $"if{((cc & 0x20) != 0 ? "" : "N")} ({(a.Count > 0 ? a[-1] : "?")} {rel}) goto {(a.Count > 0 ? a[0] : "?")}", r));
                } else if (op is 0x547 or 0x103) {
                    var a = leaves();
                    @out.Add(("goto", $"goto {(a.Count > 0 ? a[0] : "?")}{(op == 0x547 ? "" : " (jmp)")}", r));
                } else if (op == 0x528) @out.Add(("ret", "ret " + ", ".Join(leaves()), r));
                else if (op == 0x550) @out.Add(("switch", "switch " + ", ".Join(leaves()), r));
                else if (dst.Count > 0) {
                    string to = leaf(dst[0], by_p);
                    @out.Add((dst[0].k == 6 ? "store" : "asg", $"{to} = {expr(r)}", r));
                } else @out.Add(("other", expr(r), r));
            }
        }

        // rcil0.py:525
        public Lst<string> text() => new(@out.Select(t => t.Item2));
    }

    // ---- like for like at IL0: a true source against the reader's candidate (a RANKING instrument: it says which kind
    // ---- of compiler input the reader gets wrong, so that the routine deciding it is read next; never a source of rules)
    // rcil0.py:535
    public static rcil.Fun? target(Dict<string, rcil.Fun> funcs, long? va = null, string? name = null) {
        if (name is not null && funcs.Has(name)) return funcs[name];
        if (va is not null) {
            var k = funcs.Keys.Where(n => n.ToLowerInvariant().Contains("fun_" + x(va.Value))).ToLst();
            if (k.Count > 0) return funcs[k[0]];
        }
        return funcs.Count > 0 ? max(funcs.Values, F => F.rows.Count) : null;
    }

    /// <summary>how two aligned statements of the same kind differ: type / const / type+const / shape</summary>
    // rcil0.py:545
    public static string pair_class(string a, string b) {
        if (TYPE_RE.sub("", a) == TYPE_RE.sub("", b)) return "type";
        var (ca, cb) = (CONST_RE.sub("#", a), CONST_RE.sub("#", b));
        if (ca == cb) return "const";
        if (TYPE_RE.sub("", ca) == TYPE_RE.sub("", cb)) return "type+const";
        return "shape";
    }

    static Lst<string> texts(Val v) => v.As<Lst<string>>() ?? new(v.As<Lst<Val>>()!.Select(x => (string)x));

    /// <summary>statement lists of the true source and of the reader's best candidate, aligned</summary>
    // rcil0.py:557
    public static Obj il0diff(string addr, string bench) {
        Obj fail(string s) => new([("addr", addr), ("err", s)]);
        var v = rctruth.verified(addr).As<Obj>();
        if (!on(v)) return fail("no verified text");
        Val cand = rcprov.candidate(addr, bench);
        if (cand.IsNone) return fail("no candidate");
        string name = v!.Str("name");
        var rt = capture(v.Str("text"), texts(v["flags"]).Where(x => x != "/w").ToLst() + ["/w"]);
        var Ft = rt.funcs.Has(name) ? target(rt.funcs, name: name) : null;
        if (Ft is null) return fail($"truth: target not captured (rc {rt.rc})");
        var rc_ = capture((string)cand[0], texts(cand[1]).Where(x => x != "/w").ToLst() + ["/w"]);
        var Fc = target(rc_.funcs, va: int64(addr, 16));
        if (Fc is null) return fail($"candidate: nothing captured (rc {rc_.rc})");
        var (St, Sc, At, Ac) = (new Stmts(Ft), new Stmts(Fc), new Stmts(Ft, anon: true), new Stmts(Fc, anon: true));
        var (a, b) = (At.text(), Ac.text());
        long same = 0; var hunks = new Lst<Val>();
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(a, b).get_opcodes()) {
            if (tag == "equal") {
                same += i2 - i1;
                continue;
            }
            var tk = new Lst<string>(St.@out.Cut(i1, i2).Select(q => q.Item1)); var ck = new Lst<string>(Sc.@out.Cut(j1, j2).Select(q => q.Item1));
            string cls = tk == ck ? "sub " + ",".Join(sorted(set(zip(tk, a.Cut(i1, i2), b.Cut(j1, j2)).Select(q => $"{q.a}:{pair_class(q.b, q.c)}"))))
                : $"T[{",".Join(tk)}] C[{",".Join(ck)}]";
            hunks.Add(Val.Of(new Obj([("cls", cls), ("t", Val.Of(St.text().Cut(i1, i2))), ("c", Val.Of(Sc.text().Cut(j1, j2)))])));
        }
        return new Obj([("addr", addr), ("rows", cand[2]), ("nT", a.Count), ("nC", b.Count), ("same", same), ("hunks", Val.Of(hunks)),
            ("tlocals", St.cnt["L"]), ("clocals", Sc.cnt["L"]), ("ttmp", St.cnt["X"]), ("ctmp", Sc.cnt["X"])]);
    }

    /// <summary>il0diff of every non-exact function of a sample that has a true source: runs/il0diff/&lt;addr>_&lt;bench>.json</summary>
    // rcil0.py:594
    public static long il0census(string sample, string bench, long? limit = null, (long, long)? part = null) {
        string @out = rcpath.in_project("runs/il0diff");
        Directory.CreateDirectory(@out);
        var rows = new Dict<string, Obj>();
        foreach (string ln in read(rcpath.in_project($"runs/rcbench_{bench}.jsonl")).Lines())
            if (ln.Strip() != "") {
                var r = Json.loads(ln).As<Obj>()!;
                rows[r.Str("addr")] = r;
            }
        var addrs = rcbench.sample(sample);
        if (part is var (first, step)) addrs = addrs.Step(first, null, step);
        long done = 0;
        foreach (string adr in addrs) {
            var r = rows.Get(adr);
            if (r is null || r.Get("status") != "ok" || r.Get("best_rows") == 0) continue;
            string f = $"{@out}/{adr}_{bench}.json";
            if (File.Exists(f)) continue;
            if (limit is not null && done >= limit) break;
            double t0 = time();
            Obj d;
            try {
                d = il0diff(adr, bench);
            } catch (Exception e) {
                d = new([("addr", adr), ("err", "exception " + e.Message.Cut(0, 160))]);
            }
            save(f, Json.dumps(d));
            done += 1;
            print(adr, on(d.StrOr("err")) ? d.Str("err") : F("rows %s  T %d C %d same %d hunks %d", d["rows"], d["nT"], d["nC"], d["same"], d.List("hunks").Count), F("%.1f s", time() - t0));
        }
        return done;
    }

    /// <summary>the census table: hunk classes by the number of functions that have them</summary>
    // rcil0.py:630
    public static void il0table(string bench, long top = 40) {
        var fn = new Counter<string>(); var hk = new Counter<string>(); long n = 0, err = 0, ident = 0;
        var ex = new Dict<string, string>();
        string dir = rcpath.in_project("runs/il0diff");
        foreach (string f in Directory.Exists(dir) ? listdir(dir).Where(f => f.EndsWith($"_{bench}.json")) : []) {
            var d = Json.obj(path(dir, f));
            if (on(d.StrOr("err"))) {
                err += 1;
                continue;
            }
            n += 1;
            var hunks = new Lst<string>(d.List("hunks").Select(h => h.As<Obj>()!.Str("cls")));
            if (hunks.Count == 0) ident += 1;
            foreach (string c in once(hunks)) {
                fn[c] += 1;
                ex.SetDefault(c, d.Str("addr"));
            }
            foreach (string h in hunks) hk[h] += 1;
        }
        print(F("functions %d (errors %d); identical statement lists %d", n, err, ident));
        foreach (var (c, k) in fn.MostCommon(top)) print(F("%4d fns %5d hunks  %-60s e.g. %s", k, hk[c], c.Cut(0, 60), ex[c]));
    }

    // rcil0.py:653
    public static void main(Lst<string> argv) {
        if (argv.Count == 0) {
            print(DOC);
            throw new SystemExit(2);
        }
        if (argv[0] is "diff" or "census" or "table") {
            string bench = argv[argv.Index("--bench") + 1];
            if (argv[0] == "diff") {
                var d = il0diff(argv[1], bench);
                if (on(d.StrOr("err"))) {
                    print(d["err"]);
                    throw new SystemExit(1);
                }
                print(F("rows %s  T %d C %d same %d  locals T %d C %d", d["rows"], d["nT"], d["nC"], d["same"], d["tlocals"], d["clocals"]));
                foreach (var h in d.List("hunks").Select(h => h.As<Obj>()!)) {
                    print("@@ " + h.Str("cls"));
                    foreach (string t in texts(h["t"])) print("  T " + t);
                    foreach (string t in texts(h["c"])) print("  C " + t);
                }
                return;
            }
            if (argv[0] == "census") {
                long? lim = argv.Contains("--limit") ? int64(argv[argv.Index("--limit") + 1]) : null;
                print("done", il0census(argv[1], bench, lim));
                return;
            }
            il0table(bench);
            return;
        }
        var flags = DEFAULT_FLAGS.Copy(); string? name = null; bool raw = false;
        long i = 1;
        while (i < argv.Count) {
            if (argv[i] == "--flags") {
                flags = argv[i + 1].Words();
                i += 1;
            } else if (argv[i] == "--name") {
                name = argv[i + 1];
                i += 1;
            } else if (argv[i] == "--raw") raw = true;
            i += 1;
        }
        var r = capture(read(argv[0]), flags);
        print("rc", r.rc, "functions", r.funcs.Count);
        if (r.rc != 0) print(r.@out.Cut(0, 600));
        bool stmts = argv.Contains("--stmts");
        foreach (var (nm, Fn) in r.funcs.Items) {
            if (name is not null && !nm.Contains(name)) continue;
            print("== " + nm);
            foreach (string ln in stmts ? new Stmts(Fn).text() : lines(Fn, raw)) print((stmts ? "  " : "") + ln);
        }
    }
}
