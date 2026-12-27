/// <summary>rcwhy: a draft against the game's code, allocator decision by allocator decision, inside the real compiler.
///
/// No simulator.  The draft is compiled under the tracer (rctrace); the register allocator's own records give every
/// decision in processing order (rcncol); the final tuple list with encoded sizes (EncEmitFunc leave) ties each
/// lifetime to the emitted instructions; the game's instructions aligned by SHAPE (registers blanked) give the
/// register the game has for that lifetime.  The first decision that differs is forced to the game's register in the
/// real compiler (return value of NColDeterminePhysregAvail) and the compile repeated: rows that vanish are explained
/// by that one decision.
///
///     explain(src, flags, va, size, name, max_force) -> Answer (rows0, steps, rows, forced)
/// CLI:  rcwhy ADDR [--src FILE] [--max K] [--show]      (source default: best pool draft; flags: the function's own)</summary>
public static partial class rcwhy {
    const string DOC = """
        rcwhy: a draft against the game's code, allocator decision by allocator decision, inside the real compiler.

        No simulator.  The draft is compiled under the tracer (rctrace); the register allocator's own records give every
        decision in processing order (rcncol); the final tuple list with encoded sizes (EncEmitFunc leave) ties each
        lifetime to the emitted instructions; the game's instructions aligned by SHAPE (registers blanked) give the
        register the game has for that lifetime.  The first decision that differs is forced to the game's register in the
        real compiler (return value of NColDeterminePhysregAvail) and the compile repeated: rows that vanish are explained
        by that one decision.

            explain(src, flags, va, size, name=None, max_force=12) -> {"rows0", "steps": [...], "rows", "forced": [...]}
        CLI:  rcwhy ADDR [--src FILE] [--max K] [--show]      (source default: best pool draft; flags: the function's own)

        """;
    public static readonly Dict<string, (long, string)> NAME2 = name2();
    static Dict<string, (long, string)> name2() {
        Dict<string, (long, string)> r = new();
        foreach (var i in range(16))
            foreach (var (c, tab) in new[] { ("q", rcil.R64), ("d", rcil.R32), ("w", rcil.R16), ("b", rcil.R8) }) r[tab[i]] = (i + 1, c);
        foreach (var (n, b) in new[] { ("ah", 1L), ("ch", 2L), ("dh", 3L), ("bh", 4L) }) r[n] = (b, "h");
        return r;
    }
    public static readonly Rx REG_RE = re.compile(@"\b(r(?:1[0-5]|[89])[dwb]?|[re]?(?:ax|bx|cx|dx|si|di|bp|sp)|[abcd][lh]|sil|dil|bpl|spl|[xy]mm\d+)\b");
    public static readonly Lst<long> ORDER = [1, 2, 3, 9, 10, 11, 12, 4, 8, 7, 6, 15, 16, 13, 14];                    // fixed order without "used callee-saved first"

    /// <summary>compiler register number -> 64-bit base number (1..16), None for non-integer registers</summary>
    // rcwhy.py:37
    public static long? base_of(long rid) => 1 <= rid && rid <= 64 ? mod(rid - 1, 16) + 1 : null;

    /// <summary>register names of an operand string in textual order -> [(base or name, class)], rsp left out</summary>
    // rcwhy.py:42
    public static Lst<(Val, string)> regs(string ops) {
        Lst<(Val, string)> @out = [];
        foreach (var m in REG_RE.finditer(ops)) {
            string n = m.g(1);
            if (n.Cut(1, 3) == "mm") @out.Add((n, "x"));
            else if (NAME2[n].Item1 != 5) @out.Add(NAME2[n]);
        }
        return @out;
    }

    static readonly Rx FRAME = re.compile(@"\[rsp \+ (?:0x[0-9a-f]+|\d+)\]");
    // rcwhy.py:54
    public static string shape(rccmp.GI g) {
        static string f(M m) {
            string n = m.g(1);
            if (n.Cut(1, 3) == "mm") return "X";
            var (b, c) = NAME2[n];
            return b == 5 ? n : "R" + c;
        }
        string s = REG_RE.sub(f, g.key);
        s = FRAME.sub("[rsp + D]", s);
        if (g.mn is "sub" or "add" && g.ops.StartsWith("rsp,")) s = g.mn + " rsp, I";
        return s;
    }

    // ---- what Why notes of a function (keys of the allocator's record in Python)
    /// <summary>an instruction in front of the scheduler: tuple, opcode, source line, kind, place in the list</summary>
    public sealed record Pre(long p, long op, long line, long kind, long pos);
    /// <summary>a memory operand of a tuple: list ("src", "dst"), ordinal in it, displacement, base leaf, index leaf</summary>
    public sealed record Mem(string w, long n, long disp, long? @base, long? index);
    /// <summary>an emitted instruction: tuple, offset and size in bytes, opcode, its registers (symbol, register number, is it a physical register), its memory operands</summary>
    public sealed record Fin(long p, long off, long sz, long op, Lst<(long symp, long rid, bool isphys)> regs, Lst<Mem> mem);

    // rcwhy.py:68
    public partial class Why : rcncol.NCol {
        public string target; public Dict<(long, long, long), long> force;
        /// <summary>[[pre-schedule instruction indices in the wanted order], ...]</summary>
        public Lst<Lst<long>>? order;
        /// <summary>{pre-schedule index: [("src"|"dst", n, displacement)]}</summary>
        public Dict<long, Lst<(string, long, long)>>? fix;
        public rcil.IL il; public rcncol.Rec? rec; public long? sched_tid; public long applied;

        // rcwhy.py:69
        public Why(string target, Dict<(long, long, long), long>? force = null, string? patch = null, Lst<Lst<long>>? order = null, bool prio = true, Dict<long, Lst<(string, long, long)>>? fix = null) : base(patch: patch) {
            (this.target, this.force) = (target, force is null ? new() : force.Copy());
            this.order = order;
            this.fix = fix;
            il = new rcil.IL(t);
            rec = null;
            sched_tid = null;
            applied = 0;
            t.on("EncEmitFunc", enter: (t, c) => 1, leave: _emitted);
            // the list is read (and an order injected) once the scheduler has moved its prologue / epilogue markers
            t.on("SchmdAdjustProEpi", enter: (t, c) => c.ecx, leave: _sched_in);
            t.on("Schedule", enter: (t, c) => 1, leave: _sched_out);
            t.on("DagBuildGraph", enter: _unit);
            t.on("SchmdBreakDep", enter: _broke);
            if (prio) t.on("SchAddToReadyList", enter: _ready);
        }

        // ---- the scheduler: the tuple list it is given, its units, each node's priority; optional injected order
        // rcwhy.py:88
        public virtual void _sched_in(rctrace.Tracer t, rctrace.Ctx c, Val func) {
            var rec = this.rec;
            if (rec is null || func != rec.func || rec.pre is not null) return;
            var il = this.il;
            il.reset();
            var rows = il.read((long)func);
            Lst<long> ins = new(enumerate(rows).Where(q => (q.x.fl & 1) != 0).Select(q => q.i));
            rec.pre = new(ins.Select(k => new Pre(rows[k].p!.Value, rows[k].op, rows[k].line ?? 0, rows[k].kind, k)));
            rec.prepos = new(enumerate(rows).Select(q => (q.x.p!.Value, q.i)));
            rec.premem = new(ins.Select(k => _mem(rows[k])));
            if (fix is not null)
                foreach (var (e, lst) in fix.Items)
                    foreach (var (which, n, disp) in lst) {
                        var lf = which == "src" ? rows[ins[e]].src! : rows[ins[e]].dst!;
                        if (n < lf.Count && lf[n].k is 5 or 6 && lf[n].disp != disp) t.poke32(lf[n].p!.Value + 0x38, disp & 0xffffffff);
                    }
            (rec.units, rec.sch, rec.breaks) = ([], new(), []);
            sched_tid = t.tid;
            if (!on(order)) return;
            Lst<long> seq = new(rows.Select(r => r.p!.Value));
            var (lo, hi) = ((long)seq.Count, -1L);
            foreach (var grp in order!) {
                var slots = sorted(grp.Select(e => ins[e]));
                foreach (var (n, pos) in enumerate(slots)) seq[pos] = rows[ins[grp[n]]].p!.Value;
                (lo, hi) = (min(lo, slots[0]), max(hi, slots[-1]));
            }
            if (hi < 0 || lo < 1 || hi + 1 >= seq.Count) return;
            foreach (var k in range(lo - 1, hi + 1)) {
                t.poke32(seq[k] + 4, seq[k + 1]);
                t.poke32(seq[k + 1] + 0x18, seq[k]);
            }
            applied = order.Count;
        }

        /// <summary>memory operands of a tuple -> [(list, ordinal, displacement, base leaf, index leaf)]</summary>
        // rcwhy.py:124
        public static Lst<Mem> _mem(rcil.Row row) => new(new[] { ("src", row.src), ("dst", row.dst) }.SelectMany(q =>
            enumerate(q.Item2 ?? []).Where(e => e.x.k is 5 or 6).Select(e => new Mem(q.Item1, e.i, e.x.disp!.Value, e.x.@base, e.x.index))));

        /// <summary>displacements the scheduler rewrote (a broken dependency): {pre index: [(list, ordinal, final disp)]}</summary>
        // rcwhy.py:130
        public static Dict<long, Lst<(string, long, long)>> disp_fix(rcncol.Rec rec) {
            Dict<long, Lst<Mem>> fm = new((rec.fin ?? []).Select(ft => (ft.p, ft.mem)));
            Dict<long, Lst<(string, long, long)>> @out = new();
            foreach (var (e, pr) in enumerate(rec.pre!)) {
                var (a, b) = (rec.premem![e], fm.Get(pr.p));
                if (b is null || a.Count != b.Count) continue;
                Lst<(string, long, long)> ch = new(zip(a, b).Where(q => (q.a.w, q.a.n) == (q.b.w, q.b.n) && q.a.disp != q.b.disp).Select(q => (q.b.w, q.b.n, q.b.disp)));
                if (on(ch)) @out[e] = ch;
            }
            return @out;
        }

        // rcwhy.py:143
        public virtual void _sched_out(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            if (sched_tid == t.tid) sched_tid = null;
        }

        // rcwhy.py:147
        public virtual void _unit(rctrace.Tracer t, rctrace.Ctx c) {
            if (sched_tid == t.tid && rec is not null) {
                long tl = t.tls();                                  // the driver keeps the unit's first and last tuple here
                rec.units.Add((t.u32(tl + 0x11414), t.u32(tl + 0x11418)));
            }
        }

        // rcwhy.py:152
        public virtual void _broke(rctrace.Tracer t, rctrace.Ctx c) {
            if (sched_tid == t.tid && rec is not null) {
                long e = c.ecx;
                rec.breaks.Add((t.u32(t.u32(e + 8) + 0x1c), t.u32(t.u32(e + 0xc) + 0x1c), t.u8(e + 0x16) & 0x1f));
            }
        }

        /// <summary>per scheduling unit, the pre-schedule instruction indices in the order the scheduler emitted them</summary>
        // rcwhy.py:158
        public static Lst<Lst<long>> unit_groups(rcncol.Rec rec) {
            var (pre, pos) = (rec.pre!, rec.prepos!);
            Dict<long, long> fin_at = new(enumerate(rec.fin ?? []).Select(q => (q.x.p, q.i)));
            Lst<Lst<long>> @out = [];
            foreach (var (a, b) in rec.units) {
                if (!pos.Has(a) || !pos.Has(b)) continue;
                var es = enumerate(pre).Where(q => pos[a] <= q.x.pos && q.x.pos <= pos[b] && fin_at.Has(q.x.p)).Select(q => q.i);
                @out.Add(sorted(es, e => fin_at[pre[e].p]));
            }
            return @out;
        }

        // rcwhy.py:170
        public virtual void _ready(rctrace.Tracer t, rctrace.Ctx c) {
            if (sched_tid == t.tid && rec is not null) {
                long n = c.ecx;
                long tp = t.u32(n + 0x1c);
                if (!rec.sch.Has(tp)) rec.sch[tp] = (t.u32(n + 0x30), t.u16(n + 0x3a));
            }
        }

        // rcwhy.py:177
        public (long, string) _fname() {
            try {
                long f = t.u32(t.tls() + 0xdccc);
                return (f, t.cstr(t.u32(t.u32(f) + 4), 400));
            } catch (MemoryError) {
                return (0, "");
            }
        }

        // rcwhy.py:185
        public override void _liveness(rctrace.Tracer t, rctrace.Ctx c) {
            var (f, nm) = _fname();
            if (nm != target) {
                cur = null;
                return;
            }
            base._liveness(t, c);
            (cur!.func, cur.name) = (f, nm);
            rec = cur;
        }

        // rcwhy.py:194
        public override void _avail_out(rctrace.Tracer t, rctrace.Ctx c, rcncol.Try? s) {
            if (s is null) return;
            base._avail_out(t, c, s);
            var d = cur!.order[-1];
            s.key = (d.idx, s.start, s.end);
            long w = force.Get(s.key.Value, 0);
            long nat = s.reg;
            if (w != 0 && nat != 0 && nat <= 64) {
                long @new = w + fdiv(nat - 1, 16) * 16;
                if (@new != nat) {
                    c.set("eax", _pb + @new * 100);
                    s.forced = @new;
                }
            }
        }

        // rcwhy.py:208
        public virtual void _emitted(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            var rec = this.rec;
            if (rec is null || rec.fin is not null) return;
            var (f, nm) = _fname();
            if (f != rec.func) return;
            var il = this.il;
            il.reset();
            Lst<Fin> fin = []; long off = 0;
            foreach (var r in il.read(f)) {
                if ((r.fl & 1) == 0 || !on(r.sz)) continue;
                Set<long> seen = []; Lst<(long, long, bool)> rg = [];
                foreach (var o in r.src! + r.dst!)
                    foreach (var q in o.k == 1 ? [o] : o.k is 5 or 6 ? new Lst<rcil.Leaf>(new[] { o.@base, o.index }.Where(x => on(x)).Select(x => il.leaf(x!.Value))) : [])
                        if (q.k == 1 && !seen.Has(q.p!.Value)) {
                            seen.Add(q.p.Value);
                            var sy = il.sym(q.sym!.Value);
                            long rid = on(sy.phys) ? sy.id!.Value : q.phys ?? 0;
                            rg.Add((q.sym.Value, rid, on(sy.phys)));
                        }
                fin.Add(new(r.p!.Value, off, r.sz!.Value, r.op, rg, _mem(r)));
                off += r.sz.Value;
            }
            rec.fin = fin;
        }
    }

    /// <summary>decorated name of the draft's function for the game's instruction list G</summary>
    // rcwhy.py:235
    public static string? pick_target(Dict<string, rccl.Func> funcs, rccmp.IL G, long va) {
        string? nm = rccl.pick(funcs, "FUN_" + x(va));
        if (on(nm)) return nm;
        Lst<string> gm = new(G.Select(g => g.mn));
        (double, string?) best = (0, null);
        foreach (var (k, f) in funcs.Items) {
            Lst<string> om = new(f.ins.Select(i => next(i.text.Words(), "")));
            if (abs((long)om.Count - gm.Count) > max(8, fdiv(gm.Count, 3))) continue;
            double q = new SequenceMatcher<string>(gm, om, autojunk: false).ratio();
            if (q > best.Item1) best = (q, k);
        }
        return best.Item2;
    }

    /// <summary>straight-line runs of an instruction list -> [(a, b)]: a new run starts at every branch target and after
    /// every jump or return (the scheduler never moves an instruction out of such a run)</summary>
    // rcwhy.py:252
    public static Lst<(long, long)> segments(Lst<rccmp.GI> I) {
        Dict<long, long> idx = new(enumerate(I).Select(q => (q.x.addr, q.i)));
        Set<long> lead = [0];
        foreach (var (k, x) in enumerate(I))
            if (x.mn.StartsWith('j') || x.mn is "ret" or "int3") {
                lead.Add(k + 1);
                if (x.kind == "jin" && idx.Has(x.target!.Value)) lead.Add(idx[x.target.Value]);
            }
        var ls = sorted(lead.Where(l => l < I.Count));
        return new(enumerate(ls).Select(q => (q.x, q.i + 1 < ls.Count ? ls[q.i + 1] : I.Count)));
    }

    /// <summary>a run of our instructions ja..jb whose instructions are the game's (from ia on) in another order: want our indices in the game's order, group the same as pre-schedule indices,
    /// first the first place where the orders part</summary>
    public sealed class Reordered { public long ja, jb, ia; public Lst<long> want = []; public Lst<long>? group; public Obj first = new(); }
    /// <summary>what sched_diff gives: the runs in another order, and how many runs there are of each sort</summary>
    public sealed class Sched { public Lst<Reordered> runs = []; public Dict<string, long> stat = new(); }

    /// <summary>runs whose instructions are the game's in another order -> [{"ja","jb","ia","want","group","first"}]
    /// want = our instruction indices in the game's order; group = the same as pre-schedule tuple indices (the order
    /// to inject at Schedule entry); first = the first position where the orders part, with both nodes' priority,
    /// pre-schedule position and source line.</summary>
    // rcwhy.py:266
    public static Sched? sched_diff(Lst<rccmp.GI> G, Lst<rccmp.GI> O, rcncol.Rec rec, Dict<long, long> p2j) {
        var pre = rec.pre;
        if (!on(pre)) return null;
        Dict<long, long> j2e = new();
        foreach (var (e, pr) in enumerate(pre!))
            if (p2j.TryGet(pr.p, out long j)) j2e[j] = e;
        SequenceMatcher<string> sm = new(new Lst<string>(G.Select(g => g.key)), new Lst<string>(O.Select(o => o.key)), autojunk: false);
        Dict<long, long> o2g = new();
        foreach (var (tag, i1, i2, j1, j2) in sm.get_opcodes())
            if (tag == "equal")
                foreach (var k in range(i2 - i1)) o2g[j1 + k] = i1 + k;
        var gseg = segments(G);
        Dict<long, long> gs_of = new();
        foreach (var (n, (a, b)) in enumerate(gseg))
            foreach (var i in range(a, b)) gs_of[i] = n;
        Lst<Reordered> @out = []; var sch = rec.sch;
        Dict<string, long> stat = new([("runs", 0), ("same", 0), ("order", 0), ("other", 0), ("order_rows", 0), ("shape_order", 0)]);
        foreach (var (ja, jb) in segments(O)) {
            stat["runs"] += 1;
            Dict<long, long> cnt = new();
            foreach (var j in range(ja, jb))
                if (o2g.TryGet(j, out long i)) cnt[gs_of[i]] = cnt.Get(gs_of[i], 0) + 1;
            if (!on(cnt)) {
                stat["other"] += 1;
                continue;
            }
            var (ia, ib) = gseg[max(cnt.Keys, k => cnt[k])];
            Lst<string> ok = new(range(ja, jb).Select(j => O[j].key)), gk = new(range(ia, ib).Select(i => G[i].key));
            if (ok == gk) {
                stat["same"] += 1;
                continue;
            }
            if (sorted(ok) != sorted(gk)) {
                stat["other"] += 1;
                if (sorted(range(ja, jb).Select(j => shape(O[j]))) == sorted(range(ia, ib).Select(i => shape(G[i])))) stat["shape_order"] += 1;
                continue;
            }
            Dict<string, Lst<long>> byk = new();
            foreach (var j in range(ja, jb)) byk.SetDefault(O[j].key, () => []).Add(j);
            Lst<long> want = new(gk.Select(k => byk[k].Pop(0)));
            stat["order"] += 1;
            stat["order_rows"] += sum(enumerate(want).Select(q => q.x != ja + q.i));
            Reordered d = new() { ja = ja, jb = jb, ia = ia, want = want, group = all(want, j2e.Has) ? new(want.Select(j => j2e[j])) : null };
            long at = next(enumerate(want).Where(q => q.x != ja + q.i).Select(q => q.i));
            Obj f = new([("k", at), ("have", ja + at), ("want", want[at])]);
            foreach (var (nm, j) in new[] { ("have", ja + at), ("want", want[at]) }) {
                long? e = j2e.TryGet(j, out long e0) ? e0 : null;
                (long, long)? ps = e is not null && sch.TryGet(pre![e0].p, out var s) ? s : null;
                (f[nm + "_pre"], f[nm + "_prio"], f[nm + "_pos"]) = (e, ps?.Item1, ps?.Item2);
                f[nm + "_line"] = e is not null ? pre![e0].line : default(Val);
                f[nm + "_text"] = F("%s %s", O[j].mn, O[j].ops);
            }
            d.first = f;
            @out.Add(d);
        }
        return new() { runs = @out, stat = stat };
    }

    /// <summary>a decision of the allocator: the n-th lifetime (its name, priority, partner, ranges, calls of NColBestCoverage), the stretch start..end a register was searched for, the registers offered first,
    /// raw: the register the allocator took, forced: the one it was made to take, took: the 64-bit base number of the two; want: the register of the game by the most votes, votes: game register -> count</summary>
    public sealed class Dec {
        public long n, start, end, prio, raw, full, best; public (long idx, long start, long end) key; public string name = "";
        public Lst<long> pref = []; public long? took, forced, partner; public Val want; public Dict<Val, long> votes = new(); public Lst<(long a, long e)> ranges = [];
    }
    /// <summary>what once gives: rows that differ from the game, instructions of the game and of ours, the comparison, the allocator's record, our instructions; aligned: instructions with a partner by shape,
    /// unmapped: tuples without an instruction, applied: injected orders, p2j: tuple -> our instruction, sched: sched_diff, dec: the decisions</summary>
    public sealed class Once {
        public bool ok; public string? err, note; public long rows, ng, no; public rccmp.Res? res; public rcncol.Rec? rec; public rccmp.IL? O;
        public long? aligned, unmapped, applied; public Dict<long, long>? p2j; public Sched? sched; public Lst<Dec>? dec;
    }
    static Lst<string> nowarn(Lst<string> flags) => [.. flags.Where(f => f != "/w"), "/w"];

    /// <summary>one traced compile -> rows vs the game, the decisions, the game's register per decision</summary>
    // rcwhy.py:333
    public static Once once(string src, Lst<string> flags, long va, long size, string target, rccmp.IL G, Dict<(long, long, long), long> force, Lst<Lst<long>>? order = null,
            Dict<long, Lst<(string, long, long)>>? fix = null) {
        var w = new Why(target, force, order: order, fix: fix);
        var r = w.t.run(src, nowarn(flags), want_obj: true);
        var funcs = r["funcs"].As<Dict<string, rccl.Func>>()!;
        if (on(r["rc"]) || !on(r.Get("obj")) || !funcs.Has(target)) return new() { ok = false, err = (r.StrOr("out") ?? "").Cut(-600) };
        var obj = new rccoff.Obj(r["obj"].As<Bytes>()!);
        var O = rccmp.ours(funcs[target], obj, target, va);
        var res = rccmp.compare(G, O, obj);
        var rec = w.rec;
        Once @out = new() { ok = true, rows = res.rows, ng = G.Count, no = O.Count, res = res, rec = rec, O = O };
        if (rec is null || !on(rec.fin)) {
            @out.note = "no allocator record for the target";
            return @out;
        }
        // final tuple -> our instruction (by offset), our instruction -> game instruction (by shape)
        Dict<long, long> by_off = new(enumerate(O).Select(q => (q.x.addr - va, q.i)));
        SequenceMatcher<string> sm = new(new Lst<string>(G.Select(shape)), new Lst<string>(O.Select(shape)), autojunk: false);
        Dict<long, long> o2g = new();
        foreach (var (tag, i1, i2, j1, j2) in sm.get_opcodes())
            if (tag == "equal")
                foreach (var k in range(i2 - i1)) o2g[j1 + k] = i1 + k;
        @out.aligned = o2g.Count;
        Dict<long, long> tnum = new((rec.tuples ?? []).Select(r_ => (r_.p, r_.i)));                // tuple pointer -> allocator tuple number
        Dict<long, Lst<(long? n, long ours, Val game)>> votes = new();                             // symbol pointer -> [(n, ours, game)]
        long miss = 0;
        foreach (var ft in rec.fin!) {
            if (!by_off.TryGet(ft.off, out long j) || O[j].raw.Count != ft.sz) {
                miss += 1;
                continue;
            }
            if (!o2g.TryGet(j, out long i)) continue;
            var (ro, rg) = (regs(O[j].ops), regs(G[i].ops));
            if (ro.Count != rg.Count) continue;
            foreach (var (symp, rid, isphys) in ft.regs) {
                long? b = rid != 0 ? base_of(rid) : null;
                if (isphys || b is null or 5) continue;
                Set<Val> got = new(range(ro.Count).Where(k => ro[k].Item1 == b).Select(k => rg[k].Item1));
                if (got.Count == 1) votes.SetDefault(symp, () => []).Add((tnum.TryGet(ft.p, out long n) ? n : null, b.Value, got.Pop()));
            }
        }
        @out.unmapped = miss;
        @out.applied = w.applied;
        Dict<long, long> p2j = new(rec.fin.Where(ft => by_off.Has(ft.off)).Select(ft => (ft.p, by_off[ft.off])));
        @out.p2j = p2j;
        @out.sched = sched_diff(G, O, rec, p2j);
        Lst<Dec> dec = [];
        foreach (var (n, d) in enumerate(rec.order))
            foreach (var s in d.tries) {
                long nat = on(s.forced) ? s.forced!.Value : s.reg;
                var v = (votes.Get(d.sym!.p!.Value) ?? []).Where(x => x.n is null || s.start <= x.n && x.n <= s.end);
                Dict<Val, long> cnt = new();
                foreach (var (_, _, gme) in v) cnt[gme] = cnt.Get(gme, 0) + 1;
                Val want = on(cnt) ? max(cnt.Keys, k => cnt[k]) : default;
                dec.Add(new() {
                    n = n, key = s.key!.Value, name = rcncol.symname(d.sym.id!.Value, false, d.sym.name),
                    start = s.start, end = s.end, prio = d.prio, pref = s.pref,
                    took = nat != 0 ? base_of(nat) : null, raw = s.reg, forced = s.forced,
                    want = want, votes = cnt, partner = d.partner, ranges = d.ranges,
                    full = s.full, best = d.best ?? 0
                });
            }
        @out.dec = dec;
        return @out;
    }

    /// <summary>more than half of the votes are for the register wanted</summary>
    static bool most(Dec x) => x.votes.Get(x.want, 0) * 2 > sum(x.votes.Values);
    /// <summary>the register taken is not the one the game has by most of the votes</summary>
    static bool bad(Dec x) => x.want.IsInt && x.took is not null && x.took != x.want && most(x);

    // rcwhy.py:400
    public static Dec? first_div(Lst<Dec> dec, Set<(long, long, long)> skip) {
        foreach (var x in dec) {
            if (skip.Has(x.key) || x.took is null || !x.want.IsInt) continue;
            if (x.took != x.want && most(x)) return x;
        }
        return null;
    }

    /// <summary>what cause gives: the lifetime, its stretch, priority and turn, the register taken and the game's, the registers offered first, the earlier lifetimes that hold the game's register (name, start, end, turn),
    /// which of the two registers comes first in the fixed order</summary>
    public sealed class Cause {
        public string lifetime = "", took = "", game = "", fixed_order = ""; public (long, long) range; public long prio, order_pos;
        public Lst<string> offered_first = []; public Lst<(string, long, long, long)> game_reg_held_by = [];
    }
    /// <summary>facts about a diverging decision, read from the allocator's own records</summary>
    // rcwhy.py:409
    public static Cause cause(Dec x, Lst<Dec> dec) {
        var (w, tk) = ((long)x.want, x.took!.Value);
        var hold = dec.Where(y => y.n < x.n && y.took == w &&
            any(on(y.ranges) ? y.ranges : [(y.start, y.end)], q => q.a <= x.end && x.start <= q.e));
        Dict<long, long> oi = new(enumerate(ORDER).Select(q => (q.x, q.i)));
        return new() {
            lifetime = x.name, range = (x.start, x.end), prio = x.prio, order_pos = x.n,
            took = rcil.R64[tk - 1], game = rcil.R64[w - 1],
            offered_first = new(x.pref.Select(p => rcil.regname(p))),
            game_reg_held_by = new(hold.Select(y => (y.name, y.start, y.end, y.n))),
            fixed_order = F("game's register %s ours", oi.Get(w, 99) < oi.Get(tk, 99) ? "before" : "after")
        };
    }

    /// <summary>a step of explain: what was forced, rows before and after it (None: it did not compile)</summary>
    public sealed record Step(Cause cause, long rows_before, long? rows_after);
    /// <summary>what explain, structural and layers give: ok or err; rows0: rows of the plain compile, rows: at the end, forced: decisions forced, ndec: decisions, voted: those with a known game register, final: the last
    /// compile.  explain: steps, note, aligned, unmapped.  structural: stopped.  layers: hist (stage, rows), rows_alloc and rows_sched after the allocator and the scheduler, runs: runs put into the game's order, sched0 and
    /// sched: sched_diff's counts before and after, first: the places where the orders part, req: alloc_requirements, force and order: what was injected, breaks: broken dependencies</summary>
    public sealed class Answer {
        public bool ok; public string? err, target, note, stopped; public long rows0, rows, ng, no, ndec, voted, forced, rows_alloc, rows_sched, runs, breaks; public long? aligned, unmapped;
        public Lst<Step> steps = []; public Once? final; public Lst<(string, long)> hist = []; public Dict<string, long>? sched0, sched; public Lst<Obj> first = [], req = [];
        public Dict<(long, long, long), long>? force; public Lst<Lst<long>>? order;
    }
    static Answer failed(string? err) => new() { ok = false, err = err };

    // rcwhy.py:423
    public static Answer explain(string src, Lst<string> flags, long va, long size, string? name = null, long max_force = 12, Action<Step>? log = null) {
        var G = rccmp.game(va, size);
        var r0 = rccl.compile_text(src, nowarn(flags), want_obj: false);
        if (r0.rc != 0) return failed((r0.@out ?? "").Cut(-600));
        string? target = on(name) ? name : pick_target(r0.funcs, G, va);
        if (!on(target)) return failed("target function not found in the listing");
        Dict<(long, long, long), long> force = new(); Lst<Step> steps = []; Set<(long, long, long)> tried = [];
        var cur = once(src, flags, va, size, target!, G, force);
        if (!cur.ok) return failed(cur.err);
        Answer @out = new() {
            ok = true, target = target, rows0 = cur.rows, ng = cur.ng, no = cur.no,
            aligned = cur.aligned, unmapped = cur.unmapped, note = cur.note,
            ndec = cur.dec?.Count ?? 0, steps = steps
        };
        while (on(cur.dec) && cur.rows != 0 && force.Count < max_force) {
            var x = first_div(cur.dec!, tried);
            if (x is null) break;
            tried.Add(x.key);
            var f2 = force.Copy();
            f2[x.key] = (long)x.want;
            var nxt = once(src, flags, va, size, target!, G, f2);
            Step st = new(cause(x, cur.dec!), cur.rows, nxt.ok ? nxt.rows : null);
            steps.Add(st);
            log?.Invoke(st);
            if (nxt.ok && nxt.rows <= cur.rows) (force, cur) = (f2, nxt);
            // a force that makes it worse is not kept; the next diverging decision is tried on the old state
        }
        @out.rows = cur.rows;
        @out.forced = force.Count;
        @out.final = cur;
        return @out;
    }

    /// <summary>rows left when every allocator decision with a known game register is forced to it at once (repeated while
    /// it improves).  -> {"ok", "rows0", "rows", "forced", "voted", "ndec", "final"}: rows0 - rows are register rows
    /// the allocator alone explains; `rows` are differences of the instruction stream itself or of the schedule.</summary>
    // rcwhy.py:460
    public static Answer structural(string src, Lst<string> flags, long va, long size, string? name = null, long rounds = 3) {
        var G = rccmp.game(va, size);
        string? target = name;
        if (!on(target)) {
            var r0 = rccl.compile_text(src, nowarn(flags));
            if (r0.rc != 0) return failed((r0.@out ?? "").Cut(-600));
            target = pick_target(r0.funcs, G, va);
            if (!on(target)) return failed("target function not found in the listing");
        }
        var cur = once(src, flags, va, size, target!, G, new());
        if (!cur.ok) return failed(cur.err);
        Answer @out = new() {
            ok = true, target = target, rows0 = cur.rows, ndec = cur.dec?.Count ?? 0, forced = 0,
            voted = sum((cur.dec ?? []).Select(x => x.want.IsInt))
        };
        Dict<(long, long, long), long> force = new();
        foreach (var _ in range(rounds)) {
            var f2 = force.Copy();
            foreach (var x in cur.dec ?? [])
                if (bad(x)) f2[x.key] = (long)x.want;
            if (f2 == force) break;
            var nxt = once(src, flags, va, size, target!, G, f2);
            if (!nxt.ok || nxt.rows >= cur.rows) {
                @out.stopped = nxt.ok ? "worse" : "compile failed under forcing";
                break;
            }
            (force, cur) = (f2, nxt);
        }
        (@out.rows, @out.forced, @out.final) = (cur.rows, force.Count, cur);
        return @out;
    }

    /// <summary>the allocator mismatches of one compile as requirements, roots only.
    /// A lifetime L that took T where the game has W:
    ///   order      - W was free; in the game T is held over L's range by a lifetime M that our compile processes
    ///                AFTER L.  The game's allocator met M first: M must be processed before L (class, then priority
    ///                descending, then first appearance).
    ///   preference - W was free and nothing of the game holds T there: the game's walk skipped T (a preference
    ///                window, the free-gap rule) or was offered W first (a partner copy).
    ///   overlap    - W is held in our compile by an earlier lifetime the game also has in W (or whose game register
    ///                is unknown): the two do not overlap in the game, so the lifetimes themselves differ.
    /// Mismatches that follow from an earlier one (their register was taken by a lifetime that is itself wrong) are
    /// listed under that root as "follows".</summary>
    // rcwhy.py:496
    public static Lst<Obj> alloc_requirements(Lst<Dec> dec) {
        static bool over(Dec x, Dec y) => x.start <= y.end && y.start <= x.end;

        static Obj brief(Dec x) => new([("name", x.name), ("n", x.n), ("prio", x.prio), ("range", Val.Of(new Lst<long> { x.start, x.end })),
            ("took", on(x.took) ? rcil.R64[x.took!.Value - 1] : null),
            ("game", x.want.IsInt ? rcil.R64[(long)x.want - 1] : null), ("key", Val.Of(new Lst<long> { x.key.idx, x.key.start, x.key.end }))]);
        static void follow(Obj root, Dec x) => root["follows"].As<Lst<Obj>>()!.Add(brief(x));
        Lst<Obj> roots = []; Dict<(long, long, long), Obj> by_key = new();
        foreach (var x in dec) {
            if (!bad(x)) continue;
            var (T, W) = (x.took!.Value, (long)x.want);
            Lst<Dec> holders = new(dec.Where(y => y.n < x.n && y.took == W && over(x, y)));
            var up = holders.FirstOrDefault(y => bad(y) && by_key.Has(y.key));
            if (up is not null) {
                follow(by_key[up.key], x);
                by_key[x.key] = by_key[up.key];
                continue;
            }
            var r = brief(x);
            r["follows"] = Val.Of(new Lst<Obj>());
            if (on(holders)) (r["kind"], r["other"]) = ("overlap", Val.Of(brief(holders[0])));
            else {
                Lst<Dec> m = new(dec.Where(y => !ReferenceEquals(y, x) && y.want == T && over(x, y)));
                Lst<Dec> later = new(m.Where(y => y.n > x.n));
                Lst<Dec> earlier = new(m.Where(y => y.n < x.n && bad(y) && by_key.Has(y.key)));
                if (on(earlier)) {
                    follow(by_key[earlier[0].key], x);
                    by_key[x.key] = by_key[earlier[0].key];
                    continue;
                }
                if (on(later)) {
                    var y = later[0];
                    (r["kind"], r["other"]) = ("order", Val.Of(brief(y)));
                    r["why"] = y.prio == x.prio ? F("equal priority %d: first appearance decides", x.prio) : F("priority %d against %d", y.prio, x.prio);
                } else {
                    r["kind"] = "preference";
                    r["offered"] = Val.Of(new Lst<string>(x.pref.Select(q => rcil.regname(q))));
                }
            }
            roots.Add(r);
            by_key[x.key] = r;
        }
        return roots;
    }

    /// <summary>rows left when the compiler is made to take the game's decisions, pass by pass:
    /// natural -> every allocator decision with a known game register forced -> every straight-line run that holds the
    /// game's instructions in another order given to the scheduler in the game's order.
    /// -> {"ok", "rows0", "rows_alloc", "rows_sched", "forced", "runs", "hist", "final"}</summary>
    // rcwhy.py:555
    public static Answer layers(string src, Lst<string> flags, long va, long size, string? name = null, long rounds = 3) {
        var G = rccmp.game(va, size);
        string? target = name;
        if (!on(target)) {
            var r0 = rccl.compile_text(src, nowarn(flags));
            if (r0.rc != 0) return failed((r0.@out ?? "").Cut(-600));
            target = pick_target(r0.funcs, G, va);
            if (!on(target)) return failed("target function not found in the listing");
        }
        var cur = once(src, flags, va, size, target!, G, new());
        if (!cur.ok) return failed(cur.err);
        Answer @out = new() {
            ok = true, target = target, rows0 = cur.rows, ng = cur.ng, no = cur.no,
            ndec = cur.dec?.Count ?? 0, hist = [("natural", cur.rows)],
            req = alloc_requirements(cur.dec ?? []),
            voted = sum((cur.dec ?? []).Select(x => x.want.IsInt))
        };

        (Once, Dict<(long, long, long), long>) alloc(Once cur, Dict<(long, long, long), long> force, Lst<Lst<long>>? order) {
            foreach (var _ in range(rounds)) {
                var f2 = force.Copy();
                foreach (var x in cur.dec ?? [])
                    if (bad(x)) f2[x.key] = (long)x.want;
                if (f2 == force) break;
                var nxt = once(src, flags, va, size, target!, G, f2, order: order);
                if (!nxt.ok || nxt.rows >= cur.rows) break;
                (force, cur) = (f2, nxt);
            }
            return (cur, force);
        }

        (cur, var force) = alloc(cur, new(), null);
        (@out.rows_alloc, @out.forced) = (cur.rows, force.Count);
        @out.hist.Add(("allocator", cur.rows));
        @out.sched0 = cur.sched?.stat;
        @out.first = new((cur.sched?.runs ?? []).Select(d => d.first));
        Lst<Lst<long>> order = []; long npre = cur.rec?.pre?.Count ?? 0;
        foreach (var _ in range(rounds)) {
            var sd = cur.sched;
            Lst<Lst<long>> @new = new((sd?.runs ?? []).Where(d => on(d.group)).Select(d => d.group!));
            if (!on(@new)) break;
            var used = set(@new.SelectMany(g => g));
            var o2 = new Lst<Lst<long>>(order.Where(g => !on(used & set(g)))) + @new;
            var nxt = once(src, flags, va, size, target!, G, force, order: o2);
            if (!nxt.ok || nxt.rows >= cur.rows) break;
            (order, cur) = (o2, nxt);
        }
        (@out.rows_sched, @out.runs) = (cur.rows, order.Count);
        @out.hist.Add(("scheduler", cur.rows));
        if (on(order) && (cur.rec?.pre?.Count ?? 0) == npre) {
            var (c2, f2) = alloc(cur, force, order);
            if (c2.rows < cur.rows && (c2.rec?.pre?.Count ?? 0) == npre) {
                (cur, force) = (c2, f2);
                @out.hist.Add(("allocator 2", cur.rows));
            }
        }
        (@out.rows, @out.forced, @out.final, @out.force, @out.order) = (cur.rows, force.Count, cur, force, order);
        @out.sched = cur.sched?.stat;
        @out.breaks = cur.rec?.breaks.Count ?? 0;
        return @out;
    }

    /// <summary>(source, flags) of the known source of a function (rctruth)</summary>
    // rcwhy.py:625
    public static (string, Lst<string>) draft_of(string addr) {
        var d = rcprint.truth_cap(addr);
        if (d is null || !on(d.text)) throw new SystemExit(1, F("no known source for %s: name a source file", addr));
        return (d.text, d.flags.Copy());
    }

    /// <summary>rcwhy batch [--procs N] [--cap SECONDS] [--out FILE] [ADDR ...]: layers() for every open function with a
    /// pool draft (or the given ones), one JSON line each, appended to runs/why_layers.jsonl</summary>
    // rcwhy.py:634
    public static void batch(Lst<string> argv) {
        long procs = 2, cap = 600; string @out = rcpath.in_project("runs/why_layers.jsonl"); Lst<string> addrs = [];
        long i = 0;
        while (i < argv.Count) {
            if (argv[i] == "--procs") {
                procs = int64(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--cap") {
                cap = int64(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--out") {
                @out = argv[i + 1];
                i += 1;
            } else addrs.Add(F("0x%x", int64(argv[i], 16)));
            i += 1;
        }
        if (!on(addrs)) throw new SystemExit(1, "name the functions: the pool of drafts belonged to the older pipeline");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(@out))!);
        var gate = new object();

        Obj one(string a) {
            double t0 = time();
            Obj d;
            try {
                var q = run([Environment.ProcessPath!, "rcwhy", a, "--layers", "--json"], timeout: cap);
                Lst<string> ln = new(q.stdout.SplitBy("\n").Where(x => x.StartsWith('{')));
                d = on(ln) ? Json.loads(ln[-1]).As<Obj>()! : new([("addr", a), ("ok", false), ("err", (on(q.stderr) ? q.stderr : q.stdout).Cut(-300))]);
            } catch (TimeoutExpired) {
                d = new([("addr", a), ("ok", false), ("err", F("timeout %d s", cap))]);
            } catch (Exception e) {
                d = new([("addr", a), ("ok", false), ("err", F("%s(%r)", errname(e), e.Message).Cut(0, 200))]);
            }
            d.SetDefault("secs", round(time() - t0, 1));
            lock (gate) {
                append(@out, Json.dumps(d) + "\n");
                print(F("%s %s", a, d.Bool("ok") ? F("rows %s", " -> ".Join(d["hist"].As<Lst<Val>>()!.Select(h => F("%s %d", h[0], h[1]))))
                    : "FAILED " + str(d.Get("err")).Cut(-120).Replace("\n", " ")));
                flush();
            }
            return d;
        }
        var res = new Obj[addrs.Count]; int at = -1;
        Lst<Thread> ex = new(range(min(procs, addrs.Count)).Select(_ => new Thread(() => {
            int k;
            while ((k = Interlocked.Increment(ref at)) < res.Length) res[k] = one(addrs[k]);
        })));
        foreach (var th in ex) th.Start();
        foreach (var th in ex) th.Join();
        Lst<Obj> ok = new(res.Where(d => d.Bool("ok")));
        print(F("done: %d functions, %d ok; rows natural %d, after allocator %d, after scheduler %d, end %d",
            res.Length, ok.Count, sum(ok.Select(d => d.Long("rows0"))), sum(ok.Select(d => d.Long("rows_alloc"))),
            sum(ok.Select(d => d.Long("rows_sched"))), sum(ok.Select(d => d.Long("rows")))));
    }

    // rcwhy.py:684
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(2);
        }
        if (argv[0] == "batch") {
            batch(argv.Cut(1));
            return;
        }
        string addr = F("0x%x", int64(argv[0], 16));
        string? src = null; long mx = 12; bool show = false;
        long i = 1;
        while (i < argv.Count) {
            if (argv[i] == "--src") {
                src = read(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--max") {
                mx = int64(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--show") show = true;
            i += 1;
        }
        long? size = rctruth.size_of(addr);
        Lst<string>? fl = null;
        if (!on(src)) (src, fl) = draft_of(addr);
        else {
            // a source file is nearly always an edit of the pool draft: compile it with the draft's own flag set,
            // not the default one (0x14166f750: default flags gave 3,237 rows where the draft's give 55)
            if (argv.Contains("--flags")) fl = argv[argv.Index("--flags") + 1].Words();
            else
                try {
                    fl = draft_of(addr).Item2;
                } catch (Exception) {
                    fl = null;
                }
        }
        if (!on(src) || !on(size)) {
            print("no source or size for", addr);
            throw new SystemExit(1);
        }
        fl = on(fl) ? fl! : rcbase.flags_for(addr);

        static void log(Step st) {
            var c = st.cause;
            print(F("  force %-14s %s -> %s  rows %s -> %s | range %s prio %s pos %s offered %s held by %s (%s)",
                c.lifetime, c.took, c.game, st.rows_before, st.rows_after, c.range, c.prio,
                c.order_pos, on(c.offered_first) ? ",".Join(c.offered_first) : "-", on(c.game_reg_held_by) ? c.game_reg_held_by : "-", c.fixed_order));
        }
        if (argv.Contains("--layers")) {
            double t0 = time();
            var q = layers(src!, fl, int64(addr, 16), size!.Value);
            if (argv.Contains("--json")) {
                if (!q.ok) {
                    print(Json.dumps(new Obj([("addr", addr), ("ok", false), ("err", (q.err ?? "").Cut(-300))])));
                    throw new SystemExit(1);
                }
                Lst<Obj> fd = new((q.final!.dec ?? []).Where(x => on(x.forced)).Select(x => new Obj([("name", x.name), ("took", x.raw), ("to", x.forced), ("prio", x.prio), ("start", x.start),
                    ("end", x.end), ("pref", Val.Of(x.pref)), ("votes", Val.Of(x.votes))])));
                print(Json.dumps(new Obj([("addr", addr), ("ok", true), ("size", size), ("t", (long)t0), ("secs", round(time() - t0, 1)),
                    ("flags", Val.Of(fl)), ("ng", q.ng), ("no", q.no), ("hist", Val.Of(q.hist)), ("rows0", q.rows0),
                    ("rows_alloc", q.rows_alloc), ("rows_sched", q.rows_sched), ("rows", q.rows),
                    ("forced", q.forced), ("runs", q.runs), ("ndec", q.ndec), ("voted", q.voted),
                    ("sched0", Val.Of(q.sched0)), ("sched", Val.Of(q.sched)), ("breaks", q.breaks),
                    ("first", Val.Of(q.first)), ("decisions", Val.Of(fd)), ("req", Val.Of(q.req)),
                    ("scheduled", on(q.final.rec?.pre))])));
                return;
            }
            if (!q.ok) {
                print("failed:", q.err);
                throw new SystemExit(1);
            }
            print(F("%s: %d game instructions; rows %s; %d allocator decisions forced, %d runs reordered; runs %s",
                addr, q.ng, " -> ".Join(q.hist.Select(h => F("%s %d", h.Item1, h.Item2))), q.forced, q.runs, q.sched));
            foreach (var z in q.req) {
                var o = z.Get("other").As<Obj>();
                print(F("  alloc %-10s %-16s took %s, game %s (prio %s, turn %s)%s%s; %d more follow",
                    z["kind"], z.Str("name").Cut(0, 16), z["took"], z["game"], z["prio"], z["n"],
                    on(o) ? F("  vs %s (game %s, prio %s, turn %s)", o!.Str("name").Cut(0, 16), o["game"], o["prio"], o["n"]) : "",
                    on(z.Get("why")) ? "  " + z.Str("why") : z["kind"] == "preference" ? "  offered " + ",".Join(z.Get("offered").As<Lst<string>>() ?? []) : "", z["follows"].As<Lst<Obj>>()!.Count));
            }
            foreach (var f in q.first.Cut(0, 12))
                print(F("  order: have [%s] (prio %s, pre %s, line %s)  want [%s] (prio %s, pre %s, line %s)",
                    f.Str("have_text").Cut(0, 40), f["have_prio"], f["have_pre"], f["have_line"],
                    f.Str("want_text").Cut(0, 40), f["want_prio"], f["want_pre"], f["want_line"]));
            if (show) print(rccmp.show(q.final!.res!));
            return;
        }
        if (argv.Contains("--all")) {
            var q = structural(src!, fl, int64(addr, 16), size!.Value);
            if (!q.ok) {
                print("failed:", q.err);
                throw new SystemExit(1);
            }
            print(F("%s: rows %d -> %d with %d decisions forced at once (decisions %d, with a game register %d) %s",
                addr, q.rows0, q.rows, q.forced, q.ndec, q.voted, q.stopped ?? ""));
            if (show) print(rccmp.show(q.final!.res!));
            return;
        }
        var r = explain(src!, fl, int64(addr, 16), size!.Value, max_force: mx, log: log);
        if (!r.ok) {
            print("failed:", r.err);
            throw new SystemExit(1);
        }
        print(F("%s %s: rows %d -> %d with %d forced decisions (game %d ins, ours %d, aligned %s, decisions %d, unmapped %s) %s",
            addr, r.target!.Cut(0, 50), r.rows0, r.rows, r.forced, r.ng, r.no,
            r.aligned, r.ndec, r.unmapped, r.note ?? ""));
        if (show) print(rccmp.show(r.final!.res!));
    }
}

public static partial class rcncol {
    public sealed partial class Rec {
        // ---- of rcwhy.Why
        /// <summary>address of the function in the compiler</summary>
        public long func;
        /// <summary>the instructions in front of the scheduler, None before it ran; place of a tuple in the list; the memory operands of each instruction</summary>
        public Lst<rcwhy.Pre>? pre; public Dict<long, long>? prepos; public Lst<Lst<rcwhy.Mem>>? premem;
        /// <summary>first and last tuple of each scheduling unit; tuple -> (priority, position) of its node; dependencies that were broken (tuple, tuple, kind)</summary>
        public Lst<(long a, long b)> units = []; public Dict<long, (long prio, long pos)> sch = new(); public Lst<(long, long, long)> breaks = [];
        /// <summary>the emitted instructions</summary>
        public Lst<rcwhy.Fin>? fin;
    }
    public sealed partial class Try {
        // ---- of rcwhy.Why
        /// <summary>the decision: (number of the lifetime, start, end)</summary>
        public (long idx, long start, long end)? key;
        /// <summary>the register it was made to take in place of reg</summary>
        public long? forced;
    }
}
