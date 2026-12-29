/// <summary>rcblock - what a differing straight-line region COMPUTES, game against draft.
/// 
/// Two instruction runs that differ row by row can still compute the same values (then only the order differs: the
/// order of the statements, of the operands, or the scheduler's), or different values (then the source expression is
/// wrong). This tool executes both runs symbolically - every register and memory cell starts as a named input - and
/// compares, per store and per register left behind, the expression trees:
/// 
///   same        identical tree, operand for operand
///   commuted    same tree once the operands of + * and or xor min max are sorted (operand order differs)
///   DIFFERENT   another value (wrong expression / other inputs)
/// 
/// and it prints the order in which the stores happen on each side (statement order) and the first-operand choice of
/// every commutative operation (which operand the compiler loaded into the destination register).
/// 
///   rcblock ADDR [--src FILE] [--ctx N]            every differing region of the draft (pool draft by default)
/// No third-party lifter; operands are read from the instruction text of the game and of our object code.</summary>
public static partial class rcblock {
    const string DOC = """
        rcblock - what a differing straight-line region COMPUTES, game against draft.

        Two instruction runs that differ row by row can still compute the same values (then only the order differs: the
        order of the statements, of the operands, or the scheduler's), or different values (then the source expression is
        wrong). This tool executes both runs symbolically - every register and memory cell starts as a named input - and
        compares, per store and per register left behind, the expression trees:

          same        identical tree, operand for operand
          commuted    same tree once the operands of + * and or xor min max are sorted (operand order differs)
          DIFFERENT   another value (wrong expression / other inputs)

        and it prints the order in which the stores happen on each side (statement order) and the first-operand choice of
        every commutative operation (which operand the compiler loaded into the destination register).

          rcblock ADDR [--src FILE] [--ctx N]            every differing region of the draft (pool draft by default)
        No third-party lifter; operands are read from the instruction text of the game and of our object code.

        """;
    public static readonly Set<string> COMM = new(["add", "mul", "and", "or", "xor", "min", "max", "fadd", "fmul", "pand", "por", "pxor", "padd"]);
    public static readonly Set<string> COPY = new(["mov", "movss", "movsd", "movaps", "movups", "movapd", "movupd", "movdqa", "movdqu", "movq", "movd", "movzx",
        "movsx", "movsxd", "movlps", "movhps"]);
    public static readonly Dict<string, string> NAME = new() {
        ["addss"] = "fadd", ["addsd"] = "fadd", ["addps"] = "fadd", ["addpd"] = "fadd", ["mulss"] = "fmul", ["mulsd"] = "fmul",
        ["mulps"] = "fmul", ["mulpd"] = "fmul", ["subss"] = "fsub", ["subsd"] = "fsub", ["subps"] = "fsub", ["subpd"] = "fsub",
        ["divss"] = "fdiv", ["divsd"] = "fdiv", ["divps"] = "fdiv", ["divpd"] = "fdiv", ["andps"] = "and", ["andpd"] = "and",
        ["orps"] = "or", ["orpd"] = "or", ["xorps"] = "xor", ["xorpd"] = "xor", ["pxor"] = "xor", ["pand"] = "and", ["por"] = "or",
        ["minss"] = "min", ["maxss"] = "max", ["minps"] = "min", ["maxps"] = "max", ["imul"] = "mul" };
    public static readonly Set<string> NOWRITE = new(["cmp", "test", "comiss", "ucomiss", "comisd", "ucomisd", "bt", "prefetcht0", "prefetcht1", "prefetcht2", "prefetchnta", "nop"]);
    public static readonly Set<string> END = new(["call", "ret", "jmp", "int3"]);
    /// <summary>register name -> the whole register it is a part of</summary>
    public static readonly Dict<string, string> SUB = sub();
    static Dict<string, string> sub() {
        Dict<string, string> r = new();
        foreach (string n in "rax rcx rdx rbx rsp rbp rsi rdi".Words()) {
            r[n] = n;
            r["e" + n.Cut(1)] = n;
            r[n.Cut(1)] = n;
        }
        foreach (var (a, b) in new[] { ("al", "rax"), ("cl", "rcx"), ("dl", "rdx"), ("bl", "rbx"), ("spl", "rsp"), ("bpl", "rbp"),
                ("sil", "rsi"), ("dil", "rdi"), ("ah", "rax"), ("ch", "rcx"), ("dh", "rdx"), ("bh", "rbx") }) r[a] = b;
        foreach (var i in range(8, 16))
            foreach (string s in new[] { "", "d", "w", "b" }) r[F("r%d%s", i, s)] = F("r%d", i);
        foreach (var i in range(16)) r[F("xmm%d", i)] = F("xmm%d", i);
        return r;
    }

    // rcblock.py:49
    public static Lst<string> split_ops(string s) {
        Lst<string> @out = [];
        string cur = "";
        long d = 0;
        foreach (char ch in s) {
            if (ch == '[') d += 1;
            else if (ch == ']') d -= 1;
            if (ch == ',' && d == 0) {
                @out.Add(cur.Strip());
                cur = "";
            } else cur += ch;
        }
        if (on(cur.Strip())) @out.Add(cur.Strip());
        return @out;
    }

    static readonly Rx SIGN = re.compile(@"\s*([+\-])\s*"), PART = re.compile(@"^(\w+)(?:\*(\d+))?$");

    /// <summary>symbolic execution of one straight-line run; a value is a tree of tuples: ("in", register), ("load", cell), ("imm", text),
    /// ("lea", cell), ("zero",), (operation, operand, ..); a cell is (size, ((sign, value, scale) or (sign, text), ..))</summary>
    // rcblock.py:66
    public partial class Run {
        public Dict<string, Tup> reg = new();
        public Dict<Tup, Tup> mem = new();
        public Lst<(Tup cell, Tup v, long i)> stores = [];                       // (cell text, tree, instruction index)
        public Lst<(string op, Tup a, Tup b, long i)> comm = [];                         // (op, first operand tree, second operand tree, instruction index)
        public long n = 0;

        // rcblock.py:76
        public Tup r(string name) {
            string k = SUB[name];
            if (!reg.Has(k)) reg[k] = new Tup("in", k);
            return reg[k];
        }

        /// <summary>memory operand -> a canonical cell key built from the VALUES of its address registers</summary>
        // rcblock.py:82
        public Tup cell(string text) {
            string inner = text.Cut(text.Index("[") + 1, text.RIndex("]"));
            var parts = SIGN.split(inner);
            Lst<Val> key = [];
            string sign = "+";
            foreach (string? p in parts) {
                if ("+-".Contains(p!)) {
                    sign = p!;
                    continue;
                }
                var m = PART.match(p!);
                if (m is not null && SUB.Has(m.g(1))) key.Add(new Tup(sign, r(m.g(1)), on(m[2]) ? m[2] : "1"));
                else key.Add(new Tup(sign, p!.ToLowerInvariant()));
            }
            string size = text.SplitBy("[")[0L].Replace("ptr", "").Strip().ToLowerInvariant();
            return new Tup(size, new Tup([.. key]));
        }

        // rcblock.py:100
        public Tup get(string op) {
            if (SUB.Has(op)) return r(op);
            if (op.Contains('[')) {
                var c = cell(op);
                if (!mem.Has(c)) mem[c] = new Tup("load", c);
                return mem[c];
            }
            return new Tup("imm", op.ToLowerInvariant());
        }

        // rcblock.py:110
        public void put(string op, Tup v, long i) {
            if (SUB.Has(op)) reg[SUB[op]] = v;
            else if (op.Contains('[')) {
                var c = cell(op);
                mem[c] = v;
                stores.Add((c, v, i));
            }
        }

        // rcblock.py:118
        public void step(string mn, string ops, long i) {
            var o = split_ops(ops);
            if (NOWRITE.Has(mn) || mn.StartsWith("j")) return;
            if (mn == "lea") {
                put(o[0L], new Tup("lea", cell(o[1L])), i);
                return;
            }
            if (COPY.Has(mn) && o.Count == 2) {
                var v = get(o[1L]);
                if (mn is "movzx" or "movsx" or "movsxd") v = new Tup(mn, v);
                put(o[0L], v, i);
                return;
            }
            if (mn is "xorps" or "pxor" or "xor" or "xorpd" && o.Count == 2 && o[0L] == o[1L]) {
                put(o[0L], new Tup("zero"), i);
                return;
            }
            string name = NAME.Get(mn, mn);
            if (o.Count == 2) {
                var (a, b) = (get(o[0L]), get(o[1L]));
                if (COMM.Has(name)) comm.Add((name, a, b, i));
                put(o[0L], new Tup(name, a, b), i);
            } else if (o.Count == 3) put(o[0L], new Tup(name, get(o[1L]), get(o[2L])), i);
            else if (o.Count == 1) put(o[0L], new Tup(name, get(o[0L])), i);
        }
    }

    // rcblock.py:146
    public static Val canon(Val t) {
        if (!t.IsTup) return t;
        var u = (Tup)t;
        if (u.Count == 3 && u[0].IsStr && COMM.Has((string)u[0])) {
            Val a = canon(u[1]), b = canon(u[2]);
            var s = sorted(new[] { a, b }, x => repr(x));
            return new Tup(u[0], s[0L], s[1L]);
        }
        return new Tup([.. u.Select(canon)]);
    }

    static readonly Dict<string, string> SYM = new() { ["fadd"] = "+", ["fmul"] = "*", ["fsub"] = "-", ["fdiv"] = "/", ["add"] = "+", ["sub"] = "-", ["mul"] = "*", ["and"] = "&",
        ["or"] = "|", ["xor"] = "^" };

    // rcblock.py:155
    public static string show(Val v, Func<Tup, string> names) {
        if (!v.IsTup) return str(v);
        var t = (Tup)v;
        string t0 = (string)t[0];
        if (t0 == "in") return (string)t[1] + "'";
        if (t0 == "load") return names((Tup)t[1]);
        if (t0 == "imm") return (string)t[1];
        if (t0 == "zero") return "0";
        if (t0 == "lea") return "&" + names((Tup)t[1]);
        string? sym = SYM.Get(t0);
        if (on(sym) && t.Count == 3) return F("(%s %s %s)", show(t[1], names), sym, show(t[2], names));
        return F("%s(%s)", t0, ", ".Join(t.Cut(1).Select(x => show(x, names))));
    }

    // rcblock.py:175
    public static string cellname(Tup c) {
        string s = "";
        foreach (var q in (Tup)c[1]) {
            var k = (Tup)q;
            string sign = (string)k[0];
            if (k.Count == 3) {
                var b = (Tup)k[1];
                string @base = b[0] == "in" ? (string)b[1] + "'" : F("<%s>", show(b, cellname));
                s += (on(s) || sign == "-" ? sign : "") + @base + (k[2] == "1" ? "" : "*" + (string)k[2]);
            } else s += sign + (string)k[1];
        }
        return F("[%s]", s);
    }

    /// <summary>the aligned listings as rows (mark, game instruction or None, our instruction or None); mark " " = equal</summary>
    // rcblock.py:187
    public static Lst<(string mark, rccmp.GI? g, rccmp.GI? o)> rows_of(rccmp.Res res) {
        var (G, O) = (res.G!, res.O!);
        Set<Id> bad_g = new(), bad_o = new();
        foreach (var (_, gs, os_) in res.diff) {
            bad_g.Update(gs.Select(g => new Id(g)));
            bad_o.Update(os_.Select(o => new Id(o)));
        }
        Lst<(string, rccmp.GI?, rccmp.GI?)> rows = [];
        var sm = new SequenceMatcher<string>(new Lst<string>(G.Select(g => g.key)), new Lst<string>(O.Select(o => o.key)), autojunk: false);
        foreach (var (tag, i1, i2, j1, j2) in sm.get_opcodes())
            foreach (var k in range(max(i2 - i1, j2 - j1))) {
                var g = i1 + k < i2 ? G[i1 + k] : null;
                var o = j1 + k < j2 ? O[j1 + k] : null;
                string mark = " ";
                if (tag != "equal") mark = "!";
                else if (g is not null && bad_g.Has(new Id(g)) || o is not null && bad_o.Has(new Id(o))) mark = "~";
                rows.Add((mark, g, o));
            }
        return rows;
    }

    /// <summary>differing regions as (lo, hi) index ranges over the rows; "~" rows (same instruction, other target) are
    /// not regions of their own</summary>
    // rcblock.py:210
    public static Lst<(long lo, long hi)> regions(Lst<(string mark, rccmp.GI? g, rccmp.GI? o)> rows, long gap = 6) {
        Lst<long> idx = new(enumerate(rows).Where(q => q.x.mark == "!").Select(q => q.i));
        if (!on(idx)) return [];
        Lst<(long, long)> @out = [];
        long lo = idx[0L], hi = lo;
        foreach (var i in idx.Cut(1)) {
            if (i - hi <= gap && !any(range(hi, i), k => flow(rows[k].g) || flow(rows[k].o))) hi = i;
            else {
                @out.Add((lo, hi));
                lo = hi = i;
            }
        }
        @out.Add((lo, hi));
        return @out;
    }

    // rcblock.py:228
    public static bool flow(rccmp.GI? ins) => ins is not null && (END.Has(ins.mn) || ins.mn.StartsWith("j"));

    /// <summary>grow [lo, hi] outward over equal rows to the enclosing straight-line run, execute both sides</summary>
    // rcblock.py:232
    public static (long a, long b, Run g, Run o) analyse(Lst<(string mark, rccmp.GI? g, rccmp.GI? o)> diff, long lo, long hi) {
        long a = lo;
        while (a > 0 && diff[a - 1].mark != "!" && !flow(diff[a - 1].g)) a -= 1;
        long b = hi;
        while (b + 1 < diff.Count && diff[b + 1].mark != "!" && !flow(diff[b + 1].g)) b += 1;
        Run g = new(), o = new();
        long gi = 0, oi = 0;
        foreach (var d in diff.Cut(a, b + 1)) {
            if (d.g is not null && !flow(d.g)) {
                g.step(d.g.mn, d.g.ops, gi);
                gi += 1;
            }
            if (d.o is not null && !flow(d.o)) {
                o.step(d.o.mn, d.o.ops, oi);
                oi += 1;
            }
        }
        return (a, b, g, o);
    }

    // rcblock.py:252
    public static Obj report(Lst<(string mark, rccmp.GI? g, rccmp.GI? o)> diff, long lo, long hi, Action<string>? @out = null) {
        @out ??= s => print(s);
        var (a, b, g, o) = analyse(diff, lo, hi);
        var part = diff.Cut(a, b + 1);
        var first = next(part.Where(d => d.g is not null).Select(d => d.g), null);
        @out(F("region rows %d..%d (run %d..%d, from game %#x): game %d instructions, ours %d",
            lo, hi, a, b, first is not null ? first.addr : 0, g.n != 0 ? g.n : count(part, d => d.g is not null),
            count(part, d => d.o is not null)));
        Dict<Tup, (Tup v, long i)> gs = new();
        foreach (var (c, v, i) in g.stores) gs[c] = (v, i);
        Dict<Tup, (Tup v, long i)> os_ = new();
        foreach (var (c, v, i) in o.stores) os_[c] = (v, i);
        Dict<string, long> res = new() { { "same", 0 }, { "commuted", 0 }, { "different", 0 }, { "only_game", 0 }, { "only_ours", 0 } };
        string tree(Tup v) => show(v, cellname);
        foreach (var c in sorted(set(gs.Keys) | set(os_.Keys), c => gs.TryGet(c, out var q) ? q.i : os_[c].i)) {
            if (!os_.Has(c)) {
                res["only_game"] += 1;
                @out(F("  store %-22s ONLY IN THE GAME   %s", cellname(c), tree(gs[c].v)));
            } else if (!gs.Has(c)) {
                res["only_ours"] += 1;
                @out(F("  store %-22s ONLY IN OURS       %s", cellname(c), tree(os_[c].v)));
            } else if (gs[c].v == os_[c].v) {
                res["same"] += 1;
                @out(F("  store %-22s same      %s", cellname(c), tree(gs[c].v)));
            } else if (canon(gs[c].v) == canon(os_[c].v)) {
                res["commuted"] += 1;
                @out(F("  store %-22s commuted  game %s", cellname(c), tree(gs[c].v)));
                @out(F("        %-22s           ours %s", "", tree(os_[c].v)));
            } else {
                res["different"] += 1;
                @out(F("  store %-22s DIFFERENT game %s", cellname(c), tree(gs[c].v)));
                @out(F("        %-22s           ours %s", "", tree(os_[c].v)));
            }
        }
        long same = 0, commuted = 0;
        Lst<string> different = [];
        foreach (string k in sorted(set(g.reg.Keys) | set(o.reg.Keys))) {
            Tup gv = g.reg.Get(k) ?? new Tup("in", k), ov = o.reg.Get(k) ?? new Tup("in", k);
            if (gv == ov) same += 1;
            else if (canon(gv) == canon(ov)) commuted += 1;
            else different.Add(k);
        }
        @out(F("  registers left behind: %d same, %d commuted, different: %s",
            same, commuted, on(different) ? " ".Join(different) : "none"));
        foreach (string k in different) {
            @out(F("      %-6s game %s", k, tree(g.reg.Get(k) ?? new Tup("in", k)).Cut(null, 150)));
            @out(F("      %-6s ours %s", "", tree(o.reg.Get(k) ?? new Tup("in", k)).Cut(null, 150)));
        }
        @out(F("  store order game: %s", " ".Join(g.stores.Select(q => cellname(q.cell)))));
        @out(F("  store order ours: %s", " ".Join(o.stores.Select(q => cellname(q.cell)))));
        Lst<(string n, Val x, Val y)> go = new(g.comm.Select(q => (q.op, canon(q.a), canon(q.b))));
        Lst<(string n, Val x, Val y)> oo = new(o.comm.Select(q => (q.op, canon(q.a), canon(q.b))));
        long sw = count(go, t => oo.Contains((t.n, t.y, t.x)) && !oo.Contains(t));
        @out(F("  commutative operations: game %d, ours %d; with the two operands the other way round: %d",
            go.Count, oo.Count, sw));
        return new Obj([.. res.Items.Select(q => (q.k, (Val)q.v)), ("regs_different", Val.Of(different)), ("swapped_ops", sw),
            ("store_order_same", new Lst<Tup>(g.stores.Select(q => q.cell)) == new Lst<Tup>(o.stores.Select(q => q.cell)))]);
    }

    /// <summary>compile SRC (default: the pool draft) with the draft's own flags and align it with the game.
    /// -> (compare result with G, O, name; aligned rows; None) or (None, None, error text)</summary>
    // rcblock.py:310
    public static (rccmp.Res? r, Lst<(string mark, rccmp.GI? g, rccmp.GI? o)>? rows, string? err) compile_rows(string addr, string? src = null, Lst<string>? flags = null) {
        addr = "0x" + x(int128(addr, 16));
        long va = int64(addr, 16);
        var fl = flags;
        string? dsrc = null;
        if (fl is null || src is null) {
            try {
                (dsrc, var dfl) = rcwhy.draft_of(addr);            // the pool draft's own flag set, also for --src
                fl = on(fl) ? fl : dfl;
            } catch (Exception e) when (e is not SystemExit) { }
        }
        src ??= dsrc;
        fl = on(fl) ? fl : rcbase.flags_for(addr);
        fl = [.. fl!.Where(f => f != "/w"), "/w"];
        long size = rctruth.size(addr);
        var c = rccl.compile_text(src!, fl, want_obj: true);
        if (c.rc != 0 || !on(c.obj)) return (null, null, F("compile failed: %s", (c.@out ?? "").Cut(-300)));
        var G = rccmp.game(va, size);
        string? nm = rcwhy.pick_target(c.funcs, G, va);
        if (nm is null || !c.funcs.Has(nm)) return (null, null, F("the target function is not in the object (%d functions)", c.funcs.Count));
        var obj = new rccoff.Obj(c.obj!);
        var O = rccmp.ours(c.funcs[nm], obj, nm, va);
        var r = rccmp.compare(G, O, obj);
        (r.G, r.O, r.name) = (G, O, nm);
        return (r, rows_of(r), null);
    }

    // rcblock.py:348
    public static Lst<Obj>? run(string addr, string? src = null, long ctx = 0, Action<string>? @out = null) {
        @out ??= s => print(s);
        addr = "0x" + x(int128(addr, 16));
        var (r, rows, err) = compile_rows(addr, src);
        if (r is null) {
            @out(err!);
            return null;
        }
        @out(F("%s: %d rows differ", addr, r.rows));
        Lst<Obj> res = [];
        foreach (var (lo, hi) in regions(rows!)) res.Add(report(rows!, lo, hi, @out));
        return res;
    }

    // rcblock.py:361
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            return;
        }
        string? src = null;
        if (argv.Contains("--src")) src = read(argv[argv.Index("--src") + 1]);
        run(argv[0L], src);
    }
}
