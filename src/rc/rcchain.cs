/// <summary>rcchain - operand order of commutative chains (GlobalOptimize: Factoring / FactCanonSort), recorded from the
/// running compiler, recomputed with the rule read from the compiler's own code, and turned round.
///
/// The optimizer keeps `a + b + c` (and * &amp; | ^ and the SSE and/or forms) as ONE node and sorts its operands by a 32-bit
/// key, descending, stable. The key of a plain variable comes from its symbol number, the key of an expression from its
/// operands' keys (docs/compiler/rc_passes.md section 8). Source operand order is therefore erased; what decides is
/// the numbering of the symbols. This tool
///
///   rcchain ADDR [--src FILE] [--flags "..."] check      records every node the compiler hashes while it compiles
///                                                            the draft, recomputes each key with the model and reports
///                                                            where model and compiler disagree (the model's proof)
///   rcchain ADDR [--src FILE] [--flags "..."] shift [--max K] [--keep N] [--show M]
///                                                            which sorted chains change their operand order when every
///                                                            symbol number above N grows by K (K dead locals declared
///                                                            first in the function body do exactly that)
///   rcchain ADDR ... dump [--op 0x53f]                    the recorded chains
/// ADDR may be `-` with --src (a plain probe file, flags default /O2). Records are cached in runs/chain/.
/// --lw switches every command from the factoring sort to the expression optimizer's sort (OptFuncExpr ->
/// OptLeftWeightTree): same key scheme, and it also sorts the operands of commutative INTRINSICS (the SSE and/or/add
/// forms), which the factoring sort never sees.</summary>
public static partial class rcchain {
    const string DOC = """
        rcchain - operand order of commutative chains (GlobalOptimize: Factoring / FactCanonSort), recorded from the
        running compiler, recomputed with the rule read from the compiler's own code, and turned round.

        The optimizer keeps `a + b + c` (and * & | ^ and the SSE and/or forms) as ONE node and sorts its operands by a 32-bit
        key, descending, stable. The key of a plain variable comes from its symbol number, the key of an expression from its
        operands' keys (docs/compiler/rc_passes.md section 8). Source operand order is therefore erased; what decides is
        the numbering of the symbols. This tool

          rcchain ADDR [--src FILE] [--flags "..."] check      records every node the compiler hashes while it compiles
                                                                   the draft, recomputes each key with the model and reports
                                                                   where model and compiler disagree (the model's proof)
          rcchain ADDR [--src FILE] [--flags "..."] shift [--max K] [--keep N] [--show M]
                                                                   which sorted chains change their operand order when every
                                                                   symbol number above N grows by K (K dead locals declared
                                                                   first in the function body do exactly that)
          rcchain ADDR ... dump [--op 0x53f]                    the recorded chains
        ADDR may be `-` with --src (a plain probe file, flags default /O2). Records are cached in runs/chain/.
        --lw switches every command from the factoring sort to the expression optimizer's sort (OptFuncExpr ->
        OptLeftWeightTree): same key scheme, and it also sorts the operands of commutative INTRINSICS (the SSE and/or/add
        forms), which the factoring sort never sees.

        """;
    public static readonly Set<long> SORTED_OPS = [0x52c, 0x52e, 0x531, 0x532, 0x533, 0x53f, 0x540];
    public static readonly string CACHE = rcpath.in_project("runs/chain");

    // ---------------------------------------------------------------- the records (dictionaries in Python: a key that can be missing is a field that can be null)
    /// <summary>an operand: p its address, kind, op, key as the compiler stored it; sid, cls: number and class byte of its symbol, phys: a physical register; defd: the tree that defines
    /// the symbol, with its key, byte +0x24 and operation; memory: disp, msym (it has a symbol), base, index, scale; val, fb: a constant.  A base or index that could not be read has kind -1</summary>
    public sealed class Leaf {
        public long p, kind; public long? op, key, sid, cls, phys, defd, defkey, defb24, defop, disp, msym;
        public Leaf? @base, index; public long? scale, val; public string? fb;
        public Obj json() {
            Obj d = new([("p", p), ("kind", kind)]);
            void put(string k, long? v) { if (v is not null) d[k] = v; }
            put("op", op); put("key", key); put("sid", sid); put("cls", cls); put("phys", phys); put("defd", defd); put("defkey", defkey); put("defb24", defb24); put("defop", defop);
            put("disp", disp); put("msym", msym);
            if (@base is not null) d["base"] = Val.Of(@base.json());
            if (index is not null) d["index"] = Val.Of(index.json());
            put("scale", scale); put("val", val);
            if (fb is not null) d["fb"] = fb;
            return d;
        }
        public static Leaf of(Obj d) => new() {
            p = d.Long("p"), kind = d.Long("kind"), op = d.Opt("op"), key = d.Opt("key"), sid = d.Opt("sid"), cls = d.Opt("cls"), phys = d.Opt("phys"), defd = d.Opt("defd"), defkey = d.Opt("defkey"),
            defb24 = d.Opt("defb24"), defop = d.Opt("defop"), disp = d.Opt("disp"), msym = d.Opt("msym"), @base = d.Has("base") ? of(d.Sub("base")) : null, index = d.Has("index") ? of(d.Sub("index")) : null,
            scale = d.Opt("scale"), val = d.Opt("val"), fb = d.StrOr("fb") };
    }
    /// <summary>a node the compiler sorted: g the group (one per function read), cur the function record current then, before: its operands' addresses in front of the sort, ops: the operands
    /// behind it, ei: number of the sort in its group, ps: the optimizer pass, mi: number of the merge sort in the group, inum, attr: number and table entry of an intrinsic, fn: the function</summary>
    public sealed class Rec {
        public long g; public string cur = ""; public long node, op, kind, key, b24, ln; public Lst<long> before = []; public Lst<Leaf> ops = [];
        public long ei, ps; public long? mi, inum, attr; public string fn = "";
        public Obj json() {
            Obj d = new([("g", g), ("cur", cur), ("node", node), ("op", op), ("kind", kind), ("key", key), ("b24", b24), ("ln", ln), ("before", Val.Of(before)),
                ("ops", Val.Of(new Lst<Val>(ops.Select(o => Val.Of(o.json()))))), ("ei", ei), ("ps", ps)]);
            if (mi is not null) d["mi"] = mi;
            if (inum is not null) d["inum"] = inum;
            if (attr is not null) d["attr"] = attr;
            d["fn"] = fn;
            return d;
        }
        public static Rec of(Obj d) => new() {
            g = d.Long("g", 0), cur = d.Str("cur"), node = d.Long("node"), op = d.Long("op"), kind = d.Long("kind"), key = d.Long("key"), b24 = d.Long("b24"), ln = d.Long("ln"),
            before = new(d.List("before").Select(x => (long)x)), ops = new(d.List("ops").Select(o => Leaf.of(o.As<Obj>()!))), ei = d.Long("ei"), ps = d.Long("ps", 0), mi = d.Opt("mi"),
            inum = d.Opt("inum"), attr = d.Opt("attr"), fn = d.Str("fn") };
    }
    /// <summary>what a recording gave; flipped, flip_fn: with inverted sorts, obj, funcs, out: with want_obj</summary>
    public sealed class Recording {
        public long rc; public Lst<Rec> recs = []; public string err = "";
        public long? flipped; public string? flip_fn;
        public Bytes? obj; public Dict<string, rccl.Func>? funcs; public string? @out;
        public Obj json() => new([("rc", rc), ("recs", Val.Of(new Lst<Val>(recs.Select(r => Val.Of(r.json()))))), ("err", err)]);
        public static Recording of(Obj d) => new() { rc = d.Long("rc", 0), recs = new(d.List("recs").Select(r => Rec.of(r.As<Obj>()!))), err = d.StrOr("err") ?? "" };
    }
    /// <summary>what a forced compile gave (flip_run)</summary>
    public sealed class FlipRun {
        public long rc; public Bytes? obj; public Dict<string, rccl.Func>? funcs; public string? @out;
        public string err = ""; public long hits, flipped, unstable; public string? flip_fn;
    }

    // ---------------------------------------------------------------- recording
    public static readonly Dict<string, string> HOOK = new([("fact", "FactCanonSort"), ("lw", "OptLeftWeightTree")]);
    public const long MERGE_SORT = 0x1016ede0;            // MscMergeSort<Tuple>(ecx = first operand, edx = comparator)
    public const long LW_SORT_RET = 0x100ac148;           // return address of OptLeftWeightTree's call of it (edi = the sorted node)
    public const long FACT_SORT_DONE = 0x100ac61f;        // FactCanonSort: its inline merge sort is done (eax = sorted head, ebx = node)
    public const long INTRIN_ATTRS = 0x102e7678;          // c2.dll Intrin_attrs, 24 bytes an entry; bit 0x800000 of the first dword =
    public static readonly Dict<long, bool> _attrs = new();      // "operands may be sorted" (read in OptLeftWeightTree)
    static Bytes? _pe;

    /// <summary>True when OptLeftWeightTree sorts the operands of intrinsic number `inum` (read from the compiler's table)</summary>
    // rcchain.py:44
    public static bool intrin_comm(long? inum) {
        if (inum is not long n) return false;
        if (!_attrs.Has(n)) {
            _pe ??= readBytes(path(rccl.stock().Item1, "c2.dll"));
            var pe = _pe;
            try {
                long o = rccl._va2off(pe, INTRIN_ATTRS + n * 24);
                _attrs[n] = (pe.U32(o) & 0x800000) != 0;
            } catch (Exception e) when (isValue(e)) {
                _attrs[n] = false;
            }
        }
        return _attrs[n];
    }

    /// <summary>a sort between its entry and its return: the node (null: it could not be read), its operands, group and number</summary>
    sealed record Sorting(long? node, Lst<long>? before, long g, long ei);

    /// <summary>flips: set of enter indexes ("ei") of sorts in group number flip_group (the "#N" of the function's record name;
    /// the whole per-function work, optimizer included, runs inside ReadFunction, so the name is not known while the
    /// sorts happen); the comparator's answer is inverted for these sorts (the forced-order oracle of rcflip).
    /// want_obj: also return the object.</summary>
    // rcchain.py:61
    public static Recording record(string src, Lst<string> flags, long timeout = 900, string mode = "fact", Set<long>? flips = null, long? flip_group = null, bool want_obj = false) {
        rctrace.Tracer t = new();
        rcil.IL il = new(t);
        Lst<Rec> recs = [];
        Dict<long, Lst<long>> stack = new(); Dict<long, long> last = new(); Dict<long, string> gname = new(); long seq = 0;
        Dict<long, long> ecount = new(), pcount = new(); Dict<long, Lst<(long g, long ei)>> active = new(); long flipped = 0;
        Dict<long, long> mcount = new(); Dict<(long, long), long> mi_of = new();

        long group() {
            var st = stack.Get(t.tid);
            return on(st) ? st![-1] : last.Get(t.tid, 0);
        }

        string fname() {
            long f;
            try {
                f = il.func();
            } catch (MemoryError) {
                return "?";
            }
            // never cache by the record's address: the compiler reuses the same record for the next function
            // (2026-12-22: the group of MovieImpl::Advance carried the name of an inlinee read earlier)
            try {
                return t.cstr(t.u32(t.u32(f) + 4), 300);
            } catch (Exception) {
                return F("?%x", f);
            }
        }

        void symof(Leaf d, long s) {
            var b = t.mem(s, 0x24);
            var (sid, cls) = (b.U32(0x20), b[8]);
            long tab = t.u32(t.tls() + 0x113f4);          // physical-register symbols live in one table per compiler thread; it moves from function to function, so its address is never kept
            (d.sid, d.cls) = (sid, cls);
            if (tab <= s && s < tab + 0x16c * 100) {
                d.phys = 1;
                return;
            }
            long dd = b.U32(0x18);
            if (dd != 0)
                try {
                    var tb = t.mem(dd, 0x28);
                    d.defd = dd;
                    d.defkey = tb.U32(0x18);
                    d.defb24 = tb[0x24];
                    d.defop = tb.U16(8);
                } catch (MemoryError) {
                }
        }

        Leaf leaf(long p, bool sub = false) {
            var b = t.mem(p, 0x40);
            long g(long o) => b.U32(o);
            long kind = b[0xc];
            Leaf d = new() { p = p, kind = kind, op = b.U16(8), key = g(0x18) };
            if (kind is 1 or 2 or 3) {
                long s = g(0x24);
                if (s != 0)
                    try {
                        symof(d, s);
                    } catch (MemoryError) {
                    }
            } else if (kind is 5 or 6 && !sub) {
                d.disp = b.I32(0x38);
                d.msym = g(0x2c) != 0 ? 1 : 0;
                foreach (var (nm, off) in new[] { ("base", 0x30L), ("index", 0x34L) }) {
                    long q = g(off);
                    if (q != 0) {
                        Leaf x;
                        try {
                            x = leaf(q, true);
                        } catch (MemoryError) {
                            x = new() { p = q, kind = -1 };
                        }
                        if (nm == "base") d.@base = x;
                        else d.index = x;
                    }
                }
                d.scale = g(0x1c) >> 10 & 7;
            } else if (kind == 7) {
                d.val = b.I64(0x28);
            } else if (kind == 8) {
                d.fb = b.Cut(0x24, 0x34).Hex();
            }
            return d;
        }

        Lst<long> chain(long node) {
            Lst<long> @out = []; long p = t.u32(node + 0x30), n = 0;
            while (p != 0 && n < 96) {
                @out.Add(p);
                p = t.u32(p + 4);
                n += 1;
            }
            return @out;
        }

        Val enter(rctrace.Tracer t_, rctrace.Ctx c) {
            long g = group();
            long ei = ecount.Get(g, 0) + 1;
            ecount[g] = ei;
            active.SetDefault(t.tid, () => []).Add((g, ei));
            try {
                return Val.Of(new Sorting(c.ecx, chain(c.ecx), g, ei));
            } catch (MemoryError) {
                return Val.Of(new Sorting(null, null, g, ei));
            }
        }

        void leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved) {
            if (saved.As<Sorting>() is not Sorting sv) return;
            var (node_, before, g_, ei) = sv;
            var ac = active.Get(t.tid);
            while (on(ac) && ac![-1] != (g_, ei)) ac.Pop();
            if (on(ac)) ac!.Pop();
            if (node_ is not long node) return;
            Bytes b; Lst<Leaf> ops;
            try {
                b = t.mem(node, 0x28);
                ops = new(chain(node).Select(p => leaf(p)));
            } catch (MemoryError) {
                return;
            }
            recs.Add(new() { g = g_, cur = fname(), node = node,
                op = b.U16(8), kind = b[0xc],
                key = b.U32(0x18), b24 = b[0x24],
                ln = b.U32(0x20), before = before!, ops = ops,
                ei = ei, ps = pcount.Get(g_, 0) });
            if (mi_of.TryGet((g_, ei), out long mi)) {
                mi_of.Del((g_, ei));
                recs[-1].mi = mi;                     // index of this node's merge sort among the group's (flip_run)
            }
            if (b[0xc] == 0x12)
                try {
                    long n = t.u16(node + 0x48);
                    recs[-1].inum = n;
                    recs[-1].attr = t.u32(t.va(INTRIN_ATTRS + n * 24));      // the live table: the truth
                } catch (MemoryError) {
                }
        }

        Val rf_enter(rctrace.Tracer t_, rctrace.Ctx c) {
            // one group of records per function the compiler reads and optimizes on a thread. The name is known only
            // when the read returns; `cur` (the function record current at a node) can be an inlinee's.
            seq += 1;
            stack.SetDefault(t.tid, () => []).Add(seq);
            return seq;
        }

        void rf_leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved_) {
            long saved = (long)saved_;
            var st = stack.Get(t.tid);
            if (on(st) && st!.Contains(saved)) {
                while (on(st) && st[-1] != saved) st.Pop();
                st.Pop();
            }
            last[t.tid] = saved;
            gname[saved] = fname();
        }

        Val pass_enter(rctrace.Tracer t_, rctrace.Ctx c) {
            long g = group();
            pcount[g] = pcount.Get(g, 0) + 1;
            return default;
        }

        Val ms_enter(rctrace.Tracer t_, rctrace.Ctx c) {
            try {
                if (t.u32(c.esp) != t.va(LW_SORT_RET)) return default;
            } catch (MemoryError) {
                return default;
            }
            return fs_done(t_, c);
        }

        Val fs_done(rctrace.Tracer t_, rctrace.Ctx c) {
            long g = group();
            mcount[g] = mcount.Get(g, 0) + 1;
            var ac = active.Get(t.tid);
            if (on(ac) && ac![-1].g == g) mi_of[ac[-1]] = mcount[g];
            return default;
        }

        Val cmp_enter(rctrace.Tracer t_, rctrace.Ctx c) {
            var ac = active.Get(t.tid);
            if (!on(ac)) return default;
            var (g, ei) = ac![-1];
            if (g == flip_group && flips!.Has(ei)) return true;
            return default;
        }

        void cmp_leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved) {
            if (on(saved)) {
                flipped += 1;
                c.set("eax", -c.eax & 0xffffffff);
            }
        }

        t.on("ReadFunction", enter: rf_enter, leave: rf_leave);
        t.on(HOOK[mode], enter: enter, leave: leave);
        if (mode == "lw") {
            t.on("OptFuncExpr", enter: pass_enter);
            t.on(MERGE_SORT, enter: ms_enter);
        } else t.on(FACT_SORT_DONE, enter: fs_done);
        if (on(flips)) t.on("OptCmpHashVal", enter: cmp_enter, leave: cmp_leave);
        var r = t.run(src, flags, timeout: timeout, want_obj: want_obj);
        foreach (var x in recs) x.fn = gname.TryGet(x.g, out var nm) ? nm : F("?%d", x.g);
        long rc = r.Long("rc");
        Recording @out = new() { rc = rc, recs = recs, err = rc != 0 ? (r.StrOr("err") ?? "").Cut(-400) : "" };
        if (on(flips)) {
            @out.flipped = flipped;
            @out.flip_fn = flip_group is long fg && gname.TryGet(fg, out var fn) ? fn : "?";
        }
        if (want_obj) (@out.obj, @out.funcs, @out.@out) = (r.Get("obj").As<Bytes>(), r.Get("funcs").As<Dict<string, rccl.Func>>(), r.StrOr("out"));
        return @out;
    }

    /// <summary>the order a list takes when every run of operands with the same rank and count is reversed (the only
    /// orders symbol numbers can produce differ inside such runs) -> positions into the sorted list</summary>
    // rcchain.py:267
    public static Lst<long> tie_reverse(Lst<long> keys) {
        Lst<long> order = []; long i = 0, n = keys.Count;
        while (i < n) {
            long j = i;
            while (j + 1 < n && keys[j + 1] >> 16 == keys[i] >> 16) j += 1;
            order.Extend(range(j, i - 1, -1));
            i = j + 1;
        }
        return order;
    }

    /// <summary>The forced-order compile, light: only ReadFunction and the two places where a sorted operand list is stored
    /// back into its node are hooked (a 10 KB function: seconds, against a minute for a recording run).
    /// targets = {"lw": {mi: (signature or None, perm)}, "fact": {mi: (signature or None, perm)}}: for these sorts of
    /// group `group_no` the sorted list is relinked before the compiler stores it: perm None = every run of operands
    /// with equal rank and count reversed (tie_reverse), "rev" = the whole list reversed, a list = the new order as
    /// positions into the compiler's sorted order. Everything after the sort (the node's own key, common
    /// subexpressions, code selection) then runs on the forced order, as it would with keys that sort this way.
    /// keep_keys: the operands' keys are exchanged with them, which keeps the node's own key at its unforced value;
    /// without it a forced list changes its node's key and the lists above may turn round on their own.
    /// A target whose node does not have the recorded signature (operation, operand shapes) is left alone and counted
    /// as unstable: an earlier forced list changed what the optimizer does afterwards.
    /// -> {"rc", "obj", "funcs", "out", "flipped", "unstable", "flip_fn"}</summary>
    // rcchain.py:280
    public static FlipRun flip_run(string src, Lst<string> flags, long group_no, Dict<string, Dict<long, (Lst<long>? sig, Val perm)>> targets, long timeout = 900, bool keep_keys = true) {
        rctrace.Tracer t = new();
        rcil.IL il = new(t);
        Dict<long, Lst<long>> stack = new(); Dict<long, long> last = new(); Dict<long, string> gname = new(); long seq = 0;
        long flipped = 0, unstable = 0;
        Lst<long> sites = [];

        string fname() {
            try {
                long f = il.func();
                return t.cstr(t.u32(t.u32(f) + 4), 300);
            } catch (Exception) {
                return "?";
            }
        }

        Val rf_enter(rctrace.Tracer t_, rctrace.Ctx c) {
            seq += 1;
            stack.SetDefault(t.tid, () => []).Add(seq);
            if (seq == group_no)                               // the sort sites cost two debug events a hit: only
                foreach (long va in sites) t.arm(va);          // while the target function is compiled
            return seq;
        }

        void rf_leave(rctrace.Tracer t_, rctrace.Ctx c, Val saved_) {
            long saved = (long)saved_;
            var s_ = stack.Get(t.tid);
            if (on(s_) && s_!.Contains(saved)) {
                while (on(s_) && s_[-1] != saved) s_.Pop();
                s_.Pop();
            }
            last[t.tid] = saved;
            gname[saved] = fname();
            if (saved == group_no)
                foreach (long va in sites) t.disarm(va);
        }

        Func<rctrace.Tracer, rctrace.Ctx, Val> site(string mode, string node_reg) {
            var tg = targets.Get(mode) ?? new();
            Dict<long, long> cnt = new();

            Val hook(rctrace.Tracer t_, rctrace.Ctx c) {
                var s_ = stack.Get(t.tid);
                long g = on(s_) ? s_![-1] : last.Get(t.tid, 0);
                if (g != group_no) return default;
                long mi = cnt.Get(g, 0) + 1;
                cnt[g] = mi;
                if (!tg.Has(mi)) return default;
                var (sig, perm) = tg[mi];
                Lst<long> ps, keys, got;
                try {
                    long node = c.__getattr__(node_reg);
                    ps = []; long q = c.eax;
                    while (q != 0 && ps.Count < 96) {
                        ps.Add(q);
                        q = t.u32(q + 4);
                    }
                    keys = new(ps.Select(x => t.u32(x + 0x18)));
                    got = new Lst<long> { t.u16(node + 8) } + sorted(keys.Select(k => k >> 16));
                } catch (MemoryError) {
                    unstable += 1;
                    return default;
                }
                if (sig is not null && got != sig) {
                    unstable += 1;
                    return default;
                }
                Lst<long> order;
                if (perm.IsNone) order = tie_reverse(keys);
                else if (perm == "rev") order = new(range(ps.Count - 1, -1, -1));
                else order = perm.As<Lst<long>>()!.Copy();
                Lst<long> plain = new(range(ps.Count));
                if (sorted(order) != plain || order == plain) return default;
                Lst<long> @new = new(order.Select(i => ps[i]));
                foreach (var (x, y) in zip(@new, @new.Cut(1))) t.poke32(x + 4, y);
                t.poke32(@new[-1] + 4, 0);
                if (keep_keys)
                    // the key stays with the POSITION, so the node's own key (computed from its operands' keys in list
                    // order right after this point) is the one of the unforced order: lists above this node sort as in
                    // the base compile, and "reversed" means reversed against the base, not against a side effect
                    foreach (var (i, x) in enumerate(@new))
                        if (keys[i] != keys[order[i]]) t.poke32(x + 0x18, keys[i]);
                c.set("eax", @new[0]);
                flipped += 1;
                return default;
            }
            return hook;
        }

        t.on("ReadFunction", enter: rf_enter, leave: rf_leave);
        if (on(targets.Get("lw"))) {
            t.on(LW_SORT_RET, enter: site("lw", "edi"), armed: false);
            sites.Add(LW_SORT_RET);
        }
        if (on(targets.Get("fact"))) {
            t.on(FACT_SORT_DONE, enter: site("fact", "ebx"), armed: false);
            sites.Add(FACT_SORT_DONE);
        }
        var r = t.run(src, flags, timeout: timeout, want_obj: true);
        long rc = r.Long("rc");
        return new() { rc = rc, obj = r.Get("obj").As<Bytes>(), funcs = r.Get("funcs").As<Dict<string, rccl.Func>>(), @out = r.StrOr("out"),
            err = rc != 0 ? (r.StrOr("err") ?? "").Cut(-400) : "", hits = t.hits,
            flipped = flipped, unstable = unstable, flip_fn = gname.TryGet(group_no, out var nm) ? nm : "?" };
    }

    /// <summary>the signature flip_run checks for a recorded list: operation and the sorted operand shapes (rank, count)</summary>
    // rcchain.py:392
    public static Lst<long> lw_sig(Rec r) => new Lst<long> { r.op } + sorted(r.ops.Select(o => (o.key ?? 0) >> 16));

    /// <summary>the recorded nodes of one function (default: the function with the most nodes), cached by source + flags</summary>
    // rcchain.py:397
    public static (string? name, Lst<Rec> recs, Recording d) records(string src, Lst<string> flags, string? fn = null, bool fresh = false, string mode = "fact") {
        Directory.CreateDirectory(CACHE);
        string ver = mode == "fact" ? "v5 " : "lw5 ";
        string h = sha1(ver + " ".Join(flags) + "\0" + src).Cut(0, 16);
        string f = path(CACHE, h + ".json");
        Recording d;
        if (File.Exists(f) && !fresh) d = Recording.of(Json.obj(f));
        else {
            d = record(src, flags, mode: mode);
            save(f, Json.dumps(d.json()));
        }
        Dict<string, Lst<Rec>> by = new();
        foreach (var r in d.recs) by.SetDefault(F("%s #%d", r.fn, r.g), () => []).Add(r);
        if (!on(by)) return (null, [], d);
        string? name;
        if (on(fn)) {
            Lst<string> names = new(by.Keys.Where(n => n.Contains(fn!)));
            name = on(names) ? max(names, n => (long)by[n].Count) : null;
        } else name = max(by.Keys, n => (long)by[n].Count);
        return (name, name is not null ? by[name] : [], d);
    }

    // ---------------------------------------------------------------- the model (as read from FactCanonSort / OptHashNode)
    // rcchain.py:422
    public static long vhash(long sid) {
        long x = ((sid >> 16) ^ (sid & 0xffff)) & 0xffffffff;
        return ((((x << 5) & 0xffffffff) >> 16) ^ ((x & 0x7ff) << 5)) & 0xffff;
    }

    // rcchain.py:427
    public static long fold16(long v) {
        v &= 0xffffffff;
        return ((v >> 16) ^ v) & 0xffff;
    }

    static readonly Dict<long, long> NOKEYS = new();

    /// <summary>OptHashNode of a leaf: 16 bits, or None when a case is not modelled. Read from the compiler:
    /// symbol leaf (kinds 1, 2, 3): with a defining tree -> that tree's hash; register class (symbol class byte 3:
    /// physical registers and enregistered values) -> (number &amp; 0x3ff) &lt;&lt; 6; kind 3 -> the folded number; else
    /// ((x &lt;&lt; 5) >> 16) ^ ((x &amp; 0x7ff) &lt;&lt; 5) with x = the number folded to 16 bits.
    /// memory leaf: opcode - 0x4f6 + folded displacement + 256 * hash(base); the index is not hashed.
    /// integer constant: the value folded to 16 bits.</summary>
    // rcchain.py:432
    public static long? hash_leaf(Leaf o, Dict<long, long> mk, Func<long, long> ren) {
        long k = o.kind;
        if (k is 1 or 2 or 3) {
            if (o.sid is null) return null;
            if (k != 3 && on(o.defd)) {
                long? dk = mk.TryGet(o.defd!.Value, out long dk0) ? dk0 : o.defkey;
                return dk is null ? null : dk & 0xffff;
            }
            long sid = on(o.phys) ? o.sid.Value : ren(o.sid.Value);
            if (k != 3 && o.cls == 3) return (sid & 0x3ff) << 6;
            long x = ((sid >> 16) ^ (sid & 0xffff)) & 0xffffffff;
            if (k == 3) return x & 0xffff;
            return ((((x << 5) & 0xffffffff) >> 16) ^ ((x & 0x7ff) << 5)) & 0xffff;
        }
        if (k is 5 or 6) {
            long h = o.op!.Value - 0x4f6 + fold16(o.disp ?? 0);
            var b = o.@base;
            if (b is not null) {
                long? hb = b.kind >= 0 ? hash_leaf(b, mk, ren) : null;
                if (hb is null) return null;
                h += hb.Value * 256;
            }
            return h & 0xffff;
        }
        if (k == 7) {
            ulong v = unchecked((ulong)o.val!.Value);
            return fold16((long)(v >> 32) ^ (long)(v & 0xffffffff));
        }
        if (k == 8 && on(o.fb)) return fold16(Bytes.FromHex(o.fb!.Cut(0, 8)).U32(0));
        return null;
    }

    public static readonly Dict<long, string> CAT = new([(1, "var"), (2, "var"), (3, "kind3"), (5, "mem"), (6, "mem"), (7, "const"), (8, "fconst")]);
    static string cat_of(long k) => CAT.TryGet(k, out var c) ? c : F("kind%d", k);
    /// <summary>the tree that defines a base or index that is a symbol leaf</summary>
    static bool has_def(Leaf? x) => x is not null && x.kind is 1 or 2 && on(x.defd);

    /// <summary>(model key or None, category): the key FactCanonSort gives one operand.
    /// A. symbol leaf with a defining tree D: D's stored key if D's byte +0x24 is 2, else 0
    /// B. memory leaf whose base or index is such a symbol: stored key of the base's tree OR-ed with the index's
    /// C. operator: its own key (rank, count, hash), computed by recursion
    /// D. any other leaf: its hash, plus 0x10000 unless it is a constant</summary>
    // rcchain.py:473
    public static (long?, string) opkey(Leaf o, Dict<long, long> mk, Func<long, long> ren) {
        long k = o.kind;
        if (k is 1 or 2 && on(o.defd)) {
            if (o.defb24 != 2) return (0, "temp");
            return (mk.TryGet(o.defd!.Value, out long v) ? v : o.defkey, "temp");
        }
        if (k is 5 or 6) {
            var (b, i) = (o.@base, o.index);
            var (bd, idd) = (has_def(b), has_def(i));
            if (bd || idd) {
                long key = 0;
                if (bd) key = mk.Get(b!.defd!.Value, b.defkey ?? 0);
                if (idd) key |= mk.Get(i!.defd!.Value, i.defkey ?? 0);
                return (key, "mem-temp");
            }
        }
        if (k >= 12) return (mk.Get(o.p, o.key!.Value), "node");
        long? h = hash_leaf(o, mk, ren);
        string cat = cat_of(k);
        if (h is null) return (null, cat);
        return (h | (k is 7 or 8 ? 0L : 0x10000L), cat);
    }

    // rcchain.py:504
    public static long nodekey(long op, long kind, Lst<long> keys) {
        long h = op - 0x4f6, cnt = 1; long? rank_ = null;
        foreach (var (i, k) in enumerate(keys)) {
            h += (k & 0xffff) << (int)(i % 8);
            cnt += (k >> 16) & 0xff;
            long r = k >> 24;
            if (rank_ is null) rank_ = r;
            else if (rank_ < r) rank_ = r + 1;
            else if (rank_ == r) rank_ += 1;
        }
        long rank = rank_ ?? 0;
        if (kind == 0xe) rank += 7;
        else if (kind == 0x12) rank += 5;
        return ((rank & 0xff) << 24) | ((cnt & 0xff) << 16) | (h & 0xffff);
    }

    public static readonly Func<long, long> IDENT = x => x;

    // rcchain.py:527
    public static bool is_sorted(Rec r) {
        if (SORTED_OPS.Has(r.op)) return true;
        if (r.kind != 0x12) return false;
        if (r.attr is long a) return (a & 0x800000) != 0;
        return intrin_comm(r.inum);
    }

    /// <summary>where the key of an operand comes from: ('l', o), ('r', j), ('o', js), ('c', key), see build</summary>
    public sealed class KeySrc { public char t; public Leaf? o; public long j, key; public Lst<long>? js; }
    /// <summary>a record as the model sees it: its operands' key sources in source order, sorted or not, the sorted order as positions into them, the operands' addresses in source order</summary>
    public sealed class Node { public long op, kind; public Lst<KeySrc> srcs = []; public bool chain; public Lst<long> idx = [], ps = []; }
    public sealed class Agree { public long model, @const; }

    /// <summary>One pass over the records in the compiler's order. For every node: its operands in SOURCE order, each with
    /// the source of its key: ("l", leaf) a leaf whose key the model computes from the symbol number, ("r", j) the key
    /// of an earlier record (a nested expression, or the defining tree of a temp), ("or", [j..]) rule B, or
    /// ("c", key) the compiler's stored key taken as a constant (the model disagrees or does not cover the case).
    /// A link is used only where the model's key for the earlier record equals what the compiler stored, so the
    /// baseline reproduces the compiler by construction and every count below is a measured agreement.</summary>
    // rcchain.py:537
    public static (Lst<Node> G, Lst<long> mk, Dict<string, Agree> st) build(Lst<Rec> recs, string mode = "fact") {
        Dict<long, long> last = new(); Lst<long> mk = []; Lst<Node> G = [];
        Dict<string, Agree> st = new();

        void note(string cat, bool model) {
            var d = st.SetDefault(cat, () => new());
            if (model) d.model += 1;
            else d.@const += 1;
        }

        foreach (var (i, r) in enumerate(recs)) {
            Dict<long, Leaf> byp = new(r.ops.Select(o => (o.p, o)));
            Lst<long> order = new(r.before.Where(byp.Has));
            if (order.Count != r.ops.Count) order = new(r.ops.Select(o => o.p));
            bool chain = mode == "lw" ? is_sorted(r) : SORTED_OPS.Has(r.op);
            Lst<KeySrc> srcs = [];
            foreach (long q in order) {
                var o = byp[q];
                long k = o.kind;
                KeySrc? src = null; string cat = cat_of(k);
                var (b, ix) = (o.@base, o.index);
                bool bd = k is 5 or 6 && has_def(b);
                bool idd = k is 5 or 6 && has_def(ix);
                if (k is 1 or 2 && on(o.defd)) {
                    cat = "temp";
                    if (mode != "lw" && o.defb24 != 2) src = o.key == 0 ? new() { t = 'c', key = 0 } : null;
                    else if (last.TryGet(o.defd!.Value, out long j) && mk[j] == o.key) src = new() { t = 'r', j = j };
                } else if (bd || idd) {
                    cat = "mem-temp";
                    Lst<long?> js = new(new[] { (b, bd), (ix, idd) }.Where(q => q.Item2).Select(q => last.TryGet(q.Item1!.defd!.Value, out long j) ? j : (long?)null));
                    if (mode == "lw") js = js.Cut(0, 1);                       // OptLeftWeightTree: the base's tree, else the index's
                    if (all(js, j => j is not null)) {
                        long v = 0;
                        foreach (var j in js) v |= mk[j!.Value];
                        if (v == o.key) src = new() { t = 'o', js = new(js.Select(j => j!.Value)) };
                    }
                } else if (k >= 12) {
                    cat = "node";
                    if (last.TryGet(q, out long j) && mk[j] == o.key) src = new() { t = 'r', j = j };
                } else {
                    long? h = hash_leaf(o, NOKEYS, IDENT);
                    if (h is not null && (h | (k is 7 or 8 ? 0L : 0x10000L)) == o.key) src = new() { t = 'l', o = o };
                }
                if (src is null) {
                    note((chain ? "chain " : "other ") + cat, false);
                    src = new() { t = 'c', key = o.key!.Value };
                } else note((chain ? "chain " : "other ") + cat, true);
                srcs.Add(src);
            }
            Lst<long> keys = new(srcs.Select(sr => keyof(sr, j => mk[j], IDENT)));
            Lst<long> idx = new(range(srcs.Count));
            if (chain) idx.Sort(n => -keys[n]);                      // stable: equal keys keep source order
            mk.Add(nodekey(r.op, r.kind, new(idx.Select(n => keys[n]))));
            G.Add(new() { op = r.op, kind = r.kind, srcs = srcs, chain = chain, idx = idx, ps = new(order.Select(q => byp[q].p)) });
            last[r.node] = i;
        }
        return (G, mk, st);
    }

    // rcchain.py:609
    public static long keyof(KeySrc src, Func<long, long> mk, Func<long, long> ren) {
        char t = src.t;
        if (t == 'c') return src.key;
        if (t == 'r') return mk(src.j);
        if (t == 'o') {
            long v = 0;
            foreach (long j in src.js!) v |= mk(j);
            return v;
        }
        var o = src.o!;
        return hash_leaf(o, NOKEYS, ren)!.Value | (o.kind is 7 or 8 ? 0L : 0x10000L);
    }

    /// <summary>chains whose order can depend on symbol numbers: two operands share rank and count, and not both are fixed</summary>
    // rcchain.py:624
    public static Lst<long> movable(Lst<Node> G, Lst<long> mk) {
        Lst<long> @out = [];
        foreach (var (i, g) in enumerate(G)) {
            if (!g.chain || g.srcs.Count < 2) continue;
            Dict<long, Lst<KeySrc>> seen = new();
            foreach (var sr in g.srcs) {
                long k = keyof(sr, j => mk[j], IDENT);
                seen.SetDefault(k >> 16, () => []).Add(sr);
            }
            if (any(seen.Values, v => v.Count > 1 && any(v, x => x.t != 'c' && !(x.t == 'l' && x.o!.kind is 7 or 8)))) @out.Add(i);
        }
        return @out;
    }

    // rcchain.py:640
    public static Lst<long> closure(Lst<Node> G, IEnumerable<long> roots) {
        Set<long> need = []; Lst<long> todo = new(roots);
        while (on(todo)) {
            long i = todo.Pop();
            if (need.Has(i)) continue;
            need.Add(i);
            foreach (var sr in G[i].srcs)
                if (sr.t == 'r') todo.Add(sr.j);
                else if (sr.t == 'o') todo.Extend(sr.js!);
        }
        return sorted(need);
    }

    /// <summary>orders of the movable chains under a renumbering: {record: order} for those that differ from the baseline</summary>
    // rcchain.py:655
    public static Dict<long, Lst<long>> whatif(Lst<Node> G, Lst<long> mk0, Lst<long> need, IEnumerable<long> roots, Func<long, long> ren) {
        Dict<long, long> mk = new();
        Dict<long, Lst<long>> @out = new();
        Set<long> rs = new(roots);
        long m(long j) => mk.TryGet(j, out long v) ? v : mk0[j];
        foreach (long i in need) {
            var g = G[i];
            Lst<long> keys = new(g.srcs.Select(sr => keyof(sr, m, ren)));
            Lst<long> idx = new(range(g.srcs.Count));
            if (g.chain) idx.Sort(n => -keys[n]);
            mk[i] = nodekey(g.op, g.kind, new(idx.Select(n => keys[n])));
            if (rs.Has(i) && idx != g.idx) @out[i] = idx;
        }
        return @out;
    }

    // ---------------------------------------------------------------- reports
    // rcchain.py:678
    public static string otext(Leaf o) {
        long k = o.kind;
        if (k is 1 or 2 or 3)
            return F("%s%d%s", on(o.phys) ? "r" : on(o.defd) ? "t" : o.cls == 3 ? "e" : "v",
                o.sid ?? -1, on(o.defd) && o.defop is long dp ? F("(op%x)", dp) : "");
        if (k is 5 or 6) {
            var (b, i) = (o.@base, o.index);
            return F("[%s%s%+d]", b is not null ? otext(b) : "", i is not null ? "+" + otext(i) : "", o.disp ?? 0);
        }
        if (k == 7) return F("#%d", o.val!.Value);
        if (k >= 12) return F("(op%x %08x)", o.op!.Value, o.key!.Value);
        return F("k%d", k);
    }

    // rcchain.py:693
    public static string rtext(Rec r, Node? G_i = null, Lst<long>? idx = null) {
        Dict<long, Leaf> byp = new(r.ops.Select(o => (o.p, o)));
        Lst<Leaf> seq;
        if (G_i is not null) {
            var ps = G_i.ps;
            seq = new((idx ?? G_i.idx).Select(n => byp[ps[n]]));
        } else seq = r.ops;
        return F("op%x ln %d: %s", r.op, r.ln, " | ".Join(seq.Select(otext)));
    }

    // rcchain.py:703
    public static (Lst<Node> G, Lst<long> mk) check(Lst<Rec> recs, string mode = "fact") {
        var (G, mk, st) = build(recs, mode);
        print(F("%d nodes", recs.Count));
        foreach (string cat in sorted(st.Keys)) {
            var d = st[cat];
            print(F("  operand %-16s model = compiler %6d   taken as constant %5d", cat, d.model, d.@const));
        }
        static Lst<long> addrs(Rec r) => new(r.ops.Select(o => o.p));
        long nk = count(enumerate(recs), q => mk[q.i] == q.x.key);
        Lst<long> so = new(enumerate(recs).Where(q => G[q.i].chain && q.x.ops.Count > 1).Select(q => q.i));
        long oo = count(so, i => new Lst<long>(G[i].idx.Select(n => G[i].ps[n])) == addrs(recs[i]));
        long mv = count(so, i => recs[i].before != addrs(recs[i]));
        var mvb = movable(G, mk);
        print(F("  node keys agree %d of %d; sorted chains %d (compiler moved operands in %d), model order agrees in %d; "
            + "chains whose order can depend on symbol numbers: %d", nk, recs.Count, so.Count, mv, oo, mvb.Count));
        long shown = 0;
        foreach (var (i, r) in enumerate(recs))
            if (mk[i] != r.key && shown < 5) {
                shown += 1;
                print(F("      node model %08x compiler %08x kind %x  %s", mk[i], r.key, r.kind, rtext(r).Cut(0, 130)));
            }
        return (G, mk);
    }

    /// <summary>-> [(k_first, k_last, {record: order})]: the chains that change order when every symbol number above `keep`
    /// grows by K</summary>
    // rcchain.py:724
    public static Lst<(long a, long b, Dict<long, Lst<long>> fl)> shift(Lst<Rec> recs, long kmax = 2048, long keep = 0, long show = 12, bool quiet = false, string mode = "fact") {
        var (G, mk0, st) = build(recs, mode);
        var roots = movable(G, mk0);
        var need = closure(G, roots);
        Lst<(long a, long b, Dict<long, Lst<long>> fl)> groups = []; Lst<(long, Lst<long>)>? prev = null; long start = 1;
        foreach (long k in range(1, kmax + 1)) {
            var fl = whatif(G, mk0, need, roots, s => s > keep ? s + k : s);
            Lst<(long, Lst<long>)> sig = sorted(fl.Items.Select(q => (q.k, q.v)), q => q.k);
            if (sig != prev) {
                if (prev is not null) groups.Add((start, k - 1, new(prev)));
                (prev, start) = (sig, k);
            }
        }
        groups.Add((start, kmax, new(prev!)));
        if (quiet) return groups;
        print(F("%d chains can change (%d nodes feed them); shift of every symbol number above %d by K:",
            roots.Count, need.Count, keep));
        foreach (var (a, b, fl) in groups) {
            print(F("  K %4d..%-4d  %d chains change", a, b, fl.Count));
            if (0 < fl.Count && fl.Count <= show)
                foreach (long n in sorted(fl.Keys))
                    print(F("        %s\n     -> %s", rtext(recs[n], G[n]).Cut(0, 150), rtext(recs[n], G[n], fl[n]).Cut(0, 150)));
        }
        return groups;
    }

    // rcchain.py:751
    public static void main(Lst<string> argv) {
        if (argv.Count < 2) {
            print(DOC);
            throw new SystemExit(2);
        }
        string addr = argv[0]; string? src = null; Lst<string>? flags = null; string? cmd = null, fn = null;
        long kmax = 2048, keep = 0, show = 12; long? opf = null; bool fresh = false; string mode = "fact";
        long i = 1;
        while (i < argv.Count) {
            string a = argv[i];
            if (a == "--src") { src = read(argv[i + 1]); i += 1; }
            else if (a == "--flags") { flags = argv[i + 1].Words(); i += 1; }
            else if (a == "--max") { kmax = int64(argv[i + 1]); i += 1; }
            else if (a == "--keep") { keep = int64(argv[i + 1]); i += 1; }
            else if (a == "--show") { show = int64(argv[i + 1]); i += 1; }
            else if (a == "--op") { opf = int64(argv[i + 1], 16); i += 1; }
            else if (a == "--fn") { fn = argv[i + 1]; i += 1; }
            else if (a == "--fresh") fresh = true;
            else if (a == "--lw") mode = "lw";
            else cmd = a;
            i += 1;
        }
        if (addr != "-") {
            addr = F("0x%x", int64(addr, 16));
            var (dsrc, dfl) = rcwhy.draft_of(addr);
            src = on(src) ? src : dsrc;
            flags = on(flags) ? flags : dfl;
            if (!on(flags)) flags = rcbase.flags_for(addr);
        }
        flags = on(flags) ? flags! : ["/O2"];
        if (!on(src)) {
            print("no source");
            throw new SystemExit(1);
        }
        var (name, recs, d) = records(src!, flags, fn, fresh, mode);
        if (d.rc != 0) print("compile failed:", d.err);
        print(F("function %s: %d nodes (%d in the whole file)", (on(name) ? name! : "?").Cut(0, 90), recs.Count, d.recs.Count));
        if (cmd == "check") check(recs, mode);
        else if (cmd == "shift") rcchain.shift(recs, kmax, keep, show, mode: mode);
        else if (cmd == "dump")
            foreach (var r in recs)
                if (r.ops.Count > 1 && (opf is null || r.op == opf)) {
                    bool mv = r.before != new Lst<long>(r.ops.Select(o => o.p));
                    print(F("%08x %s %s%s", r.key, mv ? "moved" : "     ",
                        r.inum is long inum ? F("i%d ", inum) : "", rtext(r).Cut(0, 170)));
                }
    }
}
