/// <summary>rcstage: two sources of one function compared INSIDE the compiler, pass boundary by pass boundary.
/// 
/// The reverse compiler is a chain of inverse passes (bytes -> machine tuples -> tuples before the scheduler -> before
/// the register allocator -> before lowering -> before the optimizer -> C++).  This tool says which link is wrong.
/// Both sources are compiled under the tracer (rctrace); at every pass boundary the function's own instruction list
/// (the compiler's tuples, read by rcil) is turned into a canonical form: opcode, condition code, type, operand kinds,
/// sizes and constants (the SHAPE) plus the symbols each operand names.  Per boundary the two lists are
/// 
///     =     the same shapes in the same order, the symbols map one to one, and the map keeps the order of the symbol
///           numbers inside every numbering class (nothing the next pass can see differs)
///     o     the same shapes and a one-to-one symbol map, but the symbol NUMBERS are ordered differently or a symbol
///           sits in another numbering class (hidden state: ties in later passes can fall the other way)
///     ~     the same shapes, but the symbols do not map one to one (one variable here is two there)
///     p     the same shapes in another order
///     &lt;n>   n tuples differ (difflib over the shapes)
/// 
/// For a matched function the first source is the TRUE one (the submitted match) and the second a candidate of the
/// bytes -> source reader (rcdec): the first boundary from which the two stay different names the pass whose inverse
/// the reader gets wrong, and the last boundary at which they are still '=' / 'o' / '~' bounds it from the other side.
/// 
///     rc rcstage one ADDR [--cand FILE] [--opts JSON] [--show POINT] [--ctx N]
///     rc rcstage run SAMPLE [--max-rows N] [--procs 2] [--only A,B] [--exact]
///                                    reads runs/rcbench_SAMPLE.jsonl; --exact: the exact matches too (control group)
///     rc rcstage report SAMPLE
/// Results: runs/stage_SAMPLE.jsonl; opcode names learnt on the way: data/opnames.json.</summary>
public static partial class rcstage {
    const string DOC = """
        rcstage: two sources of one function compared INSIDE the compiler, pass boundary by pass boundary.

        The reverse compiler is a chain of inverse passes (bytes -> machine tuples -> tuples before the scheduler -> before
        the register allocator -> before lowering -> before the optimizer -> C++).  This tool says which link is wrong.
        Both sources are compiled under the tracer (rctrace); at every pass boundary the function's own instruction list
        (the compiler's tuples, read by rcil) is turned into a canonical form: opcode, condition code, type, operand kinds,
        sizes and constants (the SHAPE) plus the symbols each operand names.  Per boundary the two lists are

            =     the same shapes in the same order, the symbols map one to one, and the map keeps the order of the symbol
                  numbers inside every numbering class (nothing the next pass can see differs)
            o     the same shapes and a one-to-one symbol map, but the symbol NUMBERS are ordered differently or a symbol
                  sits in another numbering class (hidden state: ties in later passes can fall the other way)
            ~     the same shapes, but the symbols do not map one to one (one variable here is two there)
            p     the same shapes in another order
            <n>   n tuples differ (difflib over the shapes)

        For a matched function the first source is the TRUE one (the submitted match) and the second a candidate of the
        bytes -> source reader (rcdec): the first boundary from which the two stay different names the pass whose inverse
        the reader gets wrong, and the last boundary at which they are still '=' / 'o' / '~' bounds it from the other side.

            rc rcstage one ADDR [--cand FILE] [--opts JSON] [--show POINT] [--ctx N]
            rc rcstage run SAMPLE [--max-rows N] [--procs 2] [--only A,B] [--exact]
                                           reads runs/rcbench_SAMPLE.jsonl; --exact: the exact matches too (control group)
            rc rcstage report SAMPLE
        Results: runs/stage_SAMPLE.jsonl; opcode names learnt on the way: data/opnames.json.

        """;
    public static readonly string OUT = rcpath.in_project("runs");
    public static string OPN = rcpath.in_compiler("data/opnames.json");
    // pass boundaries in pipeline order (docs/compiler/rc_passes.md section 1); a boundary a function does not pass
    // (Schedule with exception handling, ...) is simply absent
    public static readonly Lst<string> POINTS = ["dop2_InitialOptsAndSetup:enter", "GlobalOptimize:enter", "GlobalOptimize:leave", "Lower:enter",
        "Lower:leave", "Peeps:leave", "NColor:enter", "NColor:leave", "MdmInsertEntryExit:leave",
        "LoFinalLower:leave", "LateGlobalOptimize:leave", "Schedule:enter", "Schedule:leave",
        "EncEmitFunc:enter"];
    public static readonly Dict<string, string> SHORT = new([("dop2_InitialOptsAndSetup:enter", "read"), ("GlobalOptimize:enter", "opt<"), ("GlobalOptimize:leave", "opt>"),
        ("Lower:enter", "low<"), ("Lower:leave", "low>"), ("Peeps:leave", "peep"), ("NColor:enter", "reg<"),
        ("NColor:leave", "reg>"), ("MdmInsertEntryExit:leave", "frame"), ("LoFinalLower:leave", "flow"),
        ("LateGlobalOptimize:leave", "late"), ("Schedule:enter", "sch<"), ("Schedule:leave", "sch>"),
        ("EncEmitFunc:enter", "emit")]);
    public static readonly Set<string> POST = set(POINTS.Cut(POINTS.Index("NColor:leave")));      // physical registers are assigned from here on

    // ------------------------------------------------------------------------------------------------ capture
    /// <summary>a row of a snapshot.  ins: an instruction (op, cc, ty, kind, line, dst, src), else a mark (kind, label).
    /// An operand is a tuple: ("R", size, class, register), ("r", size, class, register or 0, symbol), ("s" or "&amp;", size, class, symbol), ("@L", label), ("@f", symbol),
    /// ("ea" or "m", size, class, displacement, scale, symbol, base, index), ("#", value), ("#f", bytes), ("kN",); a symbol is its place in syms, -1: none</summary>
    public sealed record SRow(bool ins, long op, long cc, long ty, long kind, long line, Lst<Tup> dst, Lst<Tup> src, long label);
    /// <summary>a snapshot; err: the memory could not be read</summary>
    public sealed class Snap {
        public Lst<SRow> rows = []; public Lst<(long id, long fl, string name, long size, long type, long off, long @base)> syms = []; public string? err;
    }

    /// <summary>snapshots of ONE function (decorated name) at the boundaries, resolved to plain data while the compiler
    /// is stopped</summary>
    // rcstage.py:61
    public partial class Cap {
        public string want;
        public rctrace.Tracer t;
        public rcil.IL il;
        /// <summary>point -> [snapshot, ...] in hit order</summary>
        public Dict<string, Lst<Snap>> snaps = new();
        /// <summary>points whose function the image does not have, with the reason</summary>
        public Lst<string> missing = [];
        /// <summary>decorated names seen (diagnostics)</summary>
        public Counter<string> seen = new();
        /// <summary>(op, size) of the emitted tuples, for the opcode names</summary>
        public Lst<(long op, long sz)>? final;

        // rcstage.py:65
        public Cap(string want, Lst<string>? points = null, string? patch = null) {
            this.want = want;
            t = new rctrace.Tracer(patch: patch);
            il = new rcil.IL(t);
            Dict<string, Dict<string, string>> by = new(() => new());
            foreach (string pt in on(points) ? points! : POINTS) {
                var L = pt.SplitBy(":");
                if (L.Count != 2) throw new ValueError(F("%s values to unpack (expected 2)", L.Count > 2 ? "too many" : "not enough"));
                by[L[0L]][L[1L]] = pt;
            }
            foreach (var (nm, w) in by.Items) {
                try {
                    t.on(nm, enter: _enter(w.Get("enter"), w.Has("leave")),
                        leave: w.Has("leave") ? _leave(w["leave"]) : null);
                } catch (Exception ex) {                         // a name the image does not have
                    missing.Add(F("%s: %s", nm, ex.Message));
                }
            }
            Func<rctrace.Tracer, rctrace.Ctx, Val> one = (_, _) => 1;
            t.on("EncEmitFunc", enter: one, leave: _emitted);
        }

        // rcstage.py:84
        public (long, string) _name() {
            try {
                long f = il.func();
                return (f, t.cstr(t.u32(t.u32(f) + 4), 400));
            } catch (MemoryError) {
                return (0, "");
            }
        }

        // rcstage.py:92
        public Func<rctrace.Tracer, rctrace.Ctx, Val> _enter(string? pt, bool arm) => (t, c) => {
            if (on(pt)) _snap(pt!);
            return arm ? 1 : default(Val);
        };

        // rcstage.py:99
        public Action<rctrace.Tracer, rctrace.Ctx, Val> _leave(string pt) => (t, c, saved) => _snap(pt);

        // rcstage.py:105
        public void _emitted(rctrace.Tracer t, rctrace.Ctx c, Val saved = default) {
            var (f, nm) = _name();
            if (nm != want) return;
            try {
                il.reset();
                final = new(il.read(f).Where(r => (r.fl & 1) != 0 && on(r.sz)).Select(r => (r.op, r.sz!.Value)));
            } catch (MemoryError) {
            }
        }

        // rcstage.py:116
        public void _snap(string pt) {
            var (f, nm) = _name();
            seen[nm] += 1;
            if (nm != want) return;
            var L = snaps.SetDefault(pt, () => []);
            try {
                il.reset();
                L.Add(_resolve(il.read(f)));
            } catch (MemoryError ex) {
                L.Add(new Snap { err = ex.Message });
            }
        }

        // rcstage.py:127
        public Snap _resolve(Lst<rcil.Row> rows) {
            var snap = new Snap(); var syms = snap.syms;
            Dict<long, long> sidx = new();
            Dict<long, long> labels = new();
            foreach (var r in rows)
                if (r.kind == 0x1a) labels[r.p!.Value] = labels.Count;

            long sym(long p) {
                if (sidx.Has(p)) return sidx[p];
                var d = il.sym(p);
                long b = on(d.@base) ? il.sym(d.@base!.Value).id!.Value : -1;
                sidx[p] = syms.Count;
                syms.Add((d.id!.Value, (d.fl ?? 0) & 0xff, d.name ?? "", d.size ?? 0,
                    (d.type ?? 0) & 0x1ffff, d.off ?? 0, b));
                return sidx[p];
            }

            Tup leaf(rcil.Leaf o, Dict<long, rcil.Leaf> by_p) {
                long k = o.k;
                if (k == 1) {
                    var d = il.sym(o.sym!.Value);
                    if (on(d.phys)) return new("R", o.size, o.cls, d.id);
                    return new("r", o.size, o.cls, o.phys ?? 0, sym(o.sym!.Value));
                }
                if (k is 2 or 3) return new(k == 2 ? "s" : "&", o.size, o.cls, sym(o.sym!.Value));
                if (k == 4) {
                    long target = o.target!.Value;
                    if (labels.Has(target)) return new("@L", labels[target]);
                    return new("@f", target != 0 ? sym(target) : -1);
                }
                if (k is 5 or 6) {
                    var b = on(o.@base) ? by_p.Get(o.@base!.Value) ?? il.leaf(o.@base!.Value) : null;
                    var x = on(o.index) ? by_p.Get(o.index!.Value) ?? il.leaf(o.index!.Value) : null;
                    return new(k == 5 ? "ea" : "m", o.size, o.cls, o.disp, o.scale,
                        on(o.msym) ? sym(o.msym!.Value) : -1, b is not null ? leaf(b, by_p) : null,
                        x is not null ? leaf(x, by_p) : null);
                }
                if (k == 7) return new("#", o.val);
                if (k == 8) return new("#f", o.fbytes);
                return new(F("k%x", k));
            }

            foreach (var r in rows) {
                if ((r.fl & 1) == 0) {
                    if (r.kind != 0x16) snap.rows.Add(new(false, 0, 0, 0, r.kind, 0, [], [], labels.Get(r.p!.Value, -1)));
                    continue;
                }
                var ops = r.src! + r.dst!;
                var by_p = dict(ops.Select(o => (o.p!.Value, o)));
                Set<long?> inner = [];
                foreach (var o in ops)
                    if (o.k is 5 or 6) {
                        inner.Add(o.@base);
                        inner.Add(o.index);
                    }
                Lst<Tup> d = new(r.dst!.Where(o => !inner.Has(o.p) && o.k is not (0xa or 0xb)).Select(o => leaf(o, by_p)));
                Lst<Tup> s = new(r.src!.Where(o => !inner.Has(o.p) && o.k is not (0xa or 0xb)).Select(o => leaf(o, by_p)));
                snap.rows.Add(new(true, r.op, r.cc!.Value, r.ty & 0x1ffff, r.kind, r.line!.Value, d, s, 0));
            }
            return snap;
        }

        // rcstage.py:188
        public Obj run(string text, Lst<string> flags, long timeout = 300) {
            var r = t.run(text, list(flags), timeout: timeout, want_obj: true);
            r["snaps"] = Val.Of(snaps);
            r["final"] = Val.Of(final);
            return r;
        }
    }

    /// <summary>the snapshot of a boundary: the first hit of an :enter point, the last of a :leave point</summary>
    // rcstage.py:195
    public static Snap? pick(Dict<string, Lst<Snap>> snaps, string pt) {
        var v = snaps.Get(pt);
        if (!on(v)) return null;
        return pt.EndsWith(":enter", StringComparison.Ordinal) ? v![0L] : v![-1L];
    }

    // ------------------------------------------------------------------------------------------------ canonical form
    public const long FLAGS0 = 353;               // register numbers from here on are the condition-code pseudo registers

    /// <summary>[(shape, (symbol index, ...))] per tuple.
    /// Always: integer constants are cut to the tuple's operand size, a branch keeps only its condition (the 0x20
    /// bit of the byte differs between sources that give the same bytes).
    /// relax: signed and unsigned integers are one class; condition-code pseudo registers are left out; of a call
    /// only the target counts after register allocation (before it: target and arguments, not the returned value).
    /// Everything relax drops was seen to differ between two sources with identical bytes (the control group of
    /// `run --exact`), so it cannot decide the encoding.</summary>
    // rcstage.py:207
    public static Lst<(Tup shape, Lst<long> refs)> shapes(Snap snap, bool post, bool relax = false) {
        long cls(long c) => relax && c == 2 ? 1 : c;

        long ty(long w) => w & 0xfff | cls(w >> 12 & 0x1f) << 12;

        Lst<(Tup, Lst<long>)> @out = [];
        foreach (var row in snap.rows) {
            if (!row.ins) {
                @out.Add((new("N", row.kind), []));
                continue;
            }
            var (_, op, cc, tw, kind, _, dst, src, _) = row;
            Lst<long> refs = [];
            long size = tw & 0xfff;
            Int mask = size is 1 or 2 or 4 ? Py.mask(8 * size) : Py.mask(64);

            Tup? lf(Tup o) {
                string t = (string)o[0];
                if (t == "R") {
                    if (relax && (long)o[3] >= FLAGS0) return null;
                    return new("R", o[1], cls((long)o[2]), o[3]);
                }
                if (t == "r") {
                    if (post && on(o[3])) {              // allocated: the lifetime's own symbol no longer matters
                        if (relax && (long)o[3] >= FLAGS0) return null;
                        return new("R", o[1], cls((long)o[2]), o[3]);
                    }
                    refs.Add((long)o[4]);
                    return new("r", o[1], cls((long)o[2]), 0);
                }
                if (t is "s" or "&") {
                    refs.Add((long)o[3]);
                    return new(t, o[1], cls((long)o[2]));
                }
                if (t == "@L") return new("@L", o[1]);
                if (t == "@f") {
                    if ((long)o[1] >= 0) refs.Add((long)o[1]);
                    return new("@f");
                }
                if (t is "m" or "ea") {
                    if ((long)o[5] >= 0) refs.Add((long)o[5]);
                    return new(t, o[1], cls((long)o[2]), o[3], o[4], (long)o[5] >= 0, on(o[6]) ? lf((Tup)o[6]) : null,
                        on(o[7]) ? lf((Tup)o[7]) : null);
                }
                if (t == "#") return new("#", (Int)o[1] & mask);
                return o;
            }
            if (kind == 0x11) cc &= 0xf;
            if (relax && kind == 0xe) {
                (dst, tw) = ([], 0);
                if (post) src = src.Cut(null, 1);
            }
            Tup d = new([.. dst.Select(lf).Where(x => x is not null).Select(x => (Val)x)]);
            Tup sr = new([.. src.Select(lf).Where(x => x is not null).Select(x => (Val)x)]);
            @out.Add((new(op, cc, ty(tw), kind, d, sr), refs));
        }
        return @out;
    }

    /// <summary>two snapshots of one boundary -> {"st", "na", "nb", "diff", "first", "sig", "inv", "cls", "sign"}.
    /// Signed and unsigned integers count as one class here (a difference in signedness alone is "sign": it shows as
    /// another opcode or condition code after lowering whenever it matters)</summary>
    // rcstage.py:273
    public static Obj compare(Snap a, Snap b, bool post) {
        Obj res = new([("na", a.rows.Count), ("nb", b.rows.Count)]);
        var (A, B) = (shapes(a, post, true), shapes(b, post, true));
        Lst<Tup> sa = new(A.Select(q => q.shape)), sb = new(B.Select(q => q.shape));
        res["sign"] = new Lst<Tup>(shapes(a, post).Select(q => q.shape)) != new Lst<Tup>(shapes(b, post).Select(q => q.shape));
        if (sa != sb) {
            var sm = new SequenceMatcher<Tup>(sa, sb, autojunk: false);
            long d = 0; long? first = null; Lst<Val> sig = [];
            Val keys(Lst<Tup> s) => Val.Of(new Lst<Val>(s.Select(q => (Val)_ok(q))).Cut(null, 8));
            foreach (var (tag, i1, i2, j1, j2) in sm.get_opcodes())
                if (tag != "equal") {
                    d += max(i2 - i1, j2 - j1);
                    first ??= i1;
                    if (sig.Count < 24) sig.Add(Val.Of((Lst<Val>)[keys(sa.Cut(i1, i2)), keys(sb.Cut(j1, j2))]));
                }
            res.Update([("diff", d), ("first", first), ("sig", Val.Of(sig))]);
            res["st"] = new Counter<Tup>(sa) == new Counter<Tup>(sb) ? "p" : str(d);
            return res;
        }
        Dict<long, long> fw = new(), bw = new(); bool iso = true;
        foreach (var ((_, ra), (_, rb)) in zip(A, B))
            foreach (var (x, y) in zip(ra, rb))
                if (fw.SetDefault(x, y) != y || bw.SetDefault(y, x) != x) iso = false;
        res["diff"] = 0;
        if (!iso) {
            res["st"] = "~";
            return res;
        }
        // the symbol numbers: same numbering class, and the same order inside each class
        Dict<long, Lst<(long ia, long ib, long ca, long cb)>> by = new(() => []);
        long clsmis = 0;
        foreach (var (x, y) in fw.Items) {
            var (ia, ca) = (a.syms[x].id, a.syms[x].fl);
            var (ib, cb) = (b.syms[y].id, b.syms[y].fl);
            if (ca != cb) clsmis += 1;
            by[ca].Add((ia, ib, ca, cb));
        }
        long inv = 0;
        foreach (var v in by.Values) {
            v.Sort();
            foreach (long k in range(v.Count - 1))
                if (v[k + 1].ib < v[k].ib) inv += 1;
        }
        res.Update([("inv", inv), ("cls", clsmis)]);
        res["st"] = inv == 0 && clsmis == 0 ? "=" : "o";
        return res;
    }

    /// <summary>short key of a shape for difference signatures: opcode (hex) with the condition code, or the row kind</summary>
    // rcstage.py:323
    public static string _ok(Tup sh) {
        if (sh[0] == "N") return F("N%x", sh[1]);
        return F("%03x", sh[0]) + (on(sh[1]) ? F(".%x", sh[1]) : "");
    }

    // ------------------------------------------------------------------------------------------------ one function
    // rcstage.py:331
    public static string? truth_source(string addr) {
        using var db = new Sql(rcpath.in_project("local/truth/ours.sqlite"), ro: true);
        var r = db.one("select source from items where addr=? and source is not null and state in " +
            "('submitted','taken')", addr);
        return r is not null ? (string)r[0] : null;
    }

    // rcstage.py:338
    public static Lst<string> flags_of(string addr) => rcbase.flags_for(addr);

    /// <summary>plain compile: (decorated name of the function, rows against the game, error text)</summary>
    // rcstage.py:343
    public static (string? nm, long? rows, string? err) build(string text, Lst<string> flags, long va, long size, string? hint) {
        var r = rccl.compile_text(text, [.. flags.Where(f => f != "/w"), "/w"], want_obj: true);
        if (r.rc != 0 || r.obj is null || r.obj.Count == 0) return (null, null, (r.@out ?? "").Cut(-400));
        var G = rccmp.game(va, size);
        string? nm = on(hint) ? rccl.pick(r.funcs, hint!) : null;
        if (!on(nm)) nm = rcwhy.pick_target(r.funcs, G, va);
        if (!on(nm)) return (null, null, "function not in the listing");
        var O = rccmp.ours(r.funcs[nm!], new rccoff.Obj(r.obj), nm!, va);
        return (nm, rccmp.compare(G, O, new rccoff.Obj(r.obj)).rows, null);
    }

    /// <summary>opcode number -> mnemonic from the emitted tuples, which are the listing's instructions one to one</summary>
    // rcstage.py:359
    public static void learn(Lst<(long op, long sz)>? final, Dict<string, rccl.Func> funcs, string nm) {
        var ins = funcs.Get(nm)?.ins ?? [];
        if (!on(final) || final!.Count != ins.Count) return;
        Obj tab;
        try {
            tab = Json.loads(read(OPN)).As<Obj>()!;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException || isValue(e)) {
            tab = new();
        }
        bool ch = false;
        foreach (var ((op, _), x) in zip(final, ins)) {
            var w = (x.text ?? "").Words();
            if (!on(w)) continue;
            string mn = w[0L] is "lock" or "rep" or "repne" && w.Count > 1 ? w[1L] : w[0L];
            if (mn.StartsWith('j') && mn != "jmp") mn = "jcc";
            string k = F("%03x", op);
            var c = tab.SetDefault(k, () => Val.Of(new Obj())).As<Obj>()!;
            c[mn] = c.Long(mn, 0) + 1;
            ch = true;
        }
        if (ch) save(OPN, Json.dumps(tab, sort: true));
    }

    // rcstage.py:384
    public static Obj staged(string text, Lst<string> flags, string name, Lst<string>? points = null) {
        var c = new Cap(name, points);
        var r = c.run(text, flags);
        if (on(r.Get("funcs"))) learn(c.final, r["funcs"].As<Dict<string, rccl.Func>>()!, name);
        return r;
    }

    /// <summary>the truth and a candidate of one matched function, boundary by boundary</summary>
    // rcstage.py:392
    public static Obj vector(string addr, string cand, string? truth = null, Lst<string>? flags = null, Lst<string>? points = null, bool keep = false) {
        long va = int64(addr, 16);
        Val size = rctruth.size(addr);
        var fl = on(flags) ? flags! : flags_of(addr);
        string? T = on(truth) ? truth : truth_source(addr);
        Obj row = new([("addr", addr), ("size", size)]);
        if (!on(T)) {
            row["status"] = "no truth";
            return row;
        }
        var (tn, trows, err) = build(T!, fl, va, (long)size, rcbase.target_name(addr, T!));
        if (on(err) || tn is null) {
            row.Update([("status", "truth does not build"), ("err", (err ?? "").Cut(-200))]);
            return row;
        }
        row["truth_rows"] = trows;
        (string? cn, long? crows, err) = build(cand, fl, va, (long)size, "FUN_" + x(va));
        if (on(err) || cn is null) {
            row.Update([("status", "candidate does not build"), ("err", (err ?? "").Cut(-200))]);
            return row;
        }
        row["cand_rows"] = crows;
        var ta = staged(T!, fl, tn, points);
        var tb = staged(cand, fl, cn, points);
        if (on(ta["rc"]) || on(tb["rc"])) {
            row["status"] = "traced compile failed";
            return row;
        }
        Lst<Obj> vec = [];
        foreach (string pt in on(points) ? points! : POINTS) {
            var (a, b) = (pick(snaps_of(ta["snaps"]), pt), pick(snaps_of(tb["snaps"]), pt));
            if (a is null || b is null) continue;
            var c = compare(a, b, POST.Has(pt));
            c["pt"] = pt;
            vec.Add(c);
        }
        row.Update([("status", "ok"), ("vec", Val.Of(new Lst<Val>(vec.Select(c => Val.Of(c)))))]);
        row.Update(verdict(vec));
        if (keep) (row["_a"], row["_b"]) = (ta["snaps"], tb["snaps"]);
        return row;
    }
    static Dict<string, Lst<Snap>> snaps_of(Val v) => v.As<Dict<string, Lst<Snap>>>()!;
    static bool same_shapes(Val st) => "=o~".Contains((string)st, StringComparison.Ordinal);
    static Lst<Obj> vec_of(Obj row) => new(row.List("vec").Select(c => c.As<Obj>()!));

    /// <summary>where the two part for good: 'pass' = the pass after the last boundary with the same shapes</summary>
    // rcstage.py:434
    public static Obj verdict(Lst<Obj> vec) {
        Lst<long> same = new(enumerate(vec).Where(q => same_shapes(q.x["st"])).Select(q => q.i));
        if (!on(vec)) return new([("verdict", "no boundary")]);
        if (!on(same))
            return new([("verdict", "never the same"), ("at", SHORT.Get(vec[0L].Str("pt"))), ("d_opt", _d(vec, "GlobalOptimize:leave")),
                ("d_reg", _d(vec, "NColor:enter"))]);
        long k = same[-1L];
        if (k == vec.Count - 1) return new([("verdict", "same to the end"), ("state", vec[k]["st"])]);
        return new([("verdict", "parts after"), ("at", SHORT.Get(vec[k].Str("pt"))), ("next", SHORT.Get(vec[k + 1].Str("pt"))),
            ("state", vec[k]["st"]), ("inv", vec[k].Get("inv")), ("cls", vec[k].Get("cls")),
            ("d_next", vec[k + 1].Get("diff"))]);
    }

    // rcstage.py:450
    public static Val _d(Lst<Obj> vec, string pt) {
        foreach (var c in vec)
            if (c["pt"] == pt) return c.Get("diff");
        return default;
    }

    // rcstage.py:457
    public static string line(Obj row) {
        if (row.Get("status") != "ok") return F("%s %s %s", row["addr"], row.Get("status"), (row.StrOr("err") ?? "").Cut(-90).Replace("\n", " "));
        string v = " ".Join(vec_of(row).Select(c => F("%s:%s", SHORT.Get(c.Str("pt"), c.Str("pt")), c["st"])));
        return F("%s truth %s cand %3s | %s | %s %s", row["addr"], row.Get("truth_rows"), row.Get("cand_rows"), v,
            row.Get("verdict"), row.StrOr("at") ?? "");
    }

    // ------------------------------------------------------------------------------------------------ text
    // rcstage.py:466
    public static Dict<long, string> opnames() {
        Obj tab;
        try {
            tab = Json.loads(read(OPN)).As<Obj>()!;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException || isValue(e)) {
            return new();
        }
        return dict(tab.Items.Select(q => (int64(q.k, 16), max(q.v.As<Obj>()!.Items, kv => (long)kv.v).k)));
    }

    public static readonly Lst<string> CC = ["o", "no", "b", "ae", "e", "ne", "be", "a", "s", "ns", "p", "np", "l", "ge", "le", "g"];

    /// <summary>readable lines of a snapshot; symbols by their order of first appearance (v1, v2, ...), so that two
    /// snapshots that differ only in names print the same (srcnames: the source's own names are added)</summary>
    // rcstage.py:477
    public static Lst<string> text(Snap snap, bool post, Dict<long, string>? names = null, bool srcnames = false) {
        names ??= opnames();
        Dict<long, long> order = new();

        string sy(long i) {
            if (i < 0) return "?";
            var s = snap.syms[i];
            long n = order.SetDefault(i, order.Count + 1);
            return F("v%d", n) + (srcnames && on(s.name) ? F("'%s", s.name.Cut(null, 14)) : "");
        }

        string sized(Val size, Val cls) => F(":%d%s", size, cls == 2 ? "u" : "");

        string lf(Tup o) {
            string t = (string)o[0];
            if (t == "R") return rcil.regname((long)o[3]);
            if (t == "r") {
                if (post && on(o[3])) return rcil.regname((long)o[3]);
                return sy((long)o[4]) + sized(o[1], o[2]);
            }
            if (t is "s" or "&") return (t == "&" ? "&" : "") + sy((long)o[3]) + sized(o[1], o[2]);
            if (t == "@L") return F("@L%d", o[1]);
            if (t == "@f") return "@" + sy((long)o[1]);
            if (t is "m" or "ea") {
                Lst<string> p = [];
                if ((long)o[5] >= 0) p.Add(sy((long)o[5]));
                if (on(o[6])) p.Add(lf((Tup)o[6]));
                if (on(o[7])) p.Add(lf((Tup)o[7]) + F("*%d", 1L << (int)(long)o[4]));
                if (on(o[3]) || !on(p)) p.Add(F("%d", o[3]));
                return (t == "ea" ? "lea" : "") + "[" + "+".Join(p) + "]" + sized(o[1], o[2]);
            }
            if (t == "#") return F("#%d", o[1]);
            if (t == "#f") return "#f" + ((string)o[1]).Cut(null, 16);
            return t;
        }
        Lst<string> @out = [];
        foreach (var row in snap.rows) {
            if (!row.ins) {
                long k = row.kind;
                @out.Add(k == 0x1a ? F("L%d:", row.label) : F("  -- %s", rcil.NONINSTR.Get(k, F("kind%x", k))));
                continue;
            }
            var (_, op, cc, tw, kind, _, dst, src, _) = row;
            string nm = names.Get(op, F("op_%03x", op));
            if (kind == 0x11 && (cc & 0xf) != 0 && nm == "jcc") nm = "j" + CC[cc & 0xf];
            else if (cc != 0) nm += F(".%x", cc);
            @out.Add(F("  %-9s %s%s%s", nm + F(":%d%s", tw & 0xfff, (tw >> 12 & 0x1f) == 2 ? "u" : ""),
                ", ".Join(dst.Select(lf)), on(dst) || on(src) ? " <- " : "",
                ", ".Join(src.Select(lf))));
        }
        return @out;
    }

    // rcstage.py:538
    public static string show(Obj row, string pt, long ctx = 2) {
        var (a, b) = (pick(snaps_of(row["_a"]), pt), pick(snaps_of(row["_b"]), pt));
        if (a is null || b is null) return F("no snapshot at %s", pt);
        bool post = POST.Has(pt);
        var (ta, tb) = (text(a, post), text(b, post));
        Lst<string> @out = [];
        foreach (string l in difflib.unified_diff(ta, tb, "truth", "candidate", n: ctx, lineterm: "")) @out.Add(l);
        string s = "\n".Join(@out);
        return on(s) ? s : "(the same text)";
    }

    // ------------------------------------------------------------------------------------------------ batch
    // rcstage.py:551
    public static string candidate(string addr, Obj? opts) {
        Obj o = new((opts ?? new()).Items);
        if (on(o.Get("flip"))) o["flip"] = Val.Of(new Lst<Val>((o["flip"].Obj as IEnumerable<Val> ?? []).Select(f => f.As<Lst<Val>>() is Lst<Val> l ? new Tup([.. l]) : f)));
        return rcdec.decompile(addr, o).Item1;
    }

    // rcstage.py:559
    public static Val _job(Val a) {
        string addr = (string)a[0];
        double t0 = time();
        Obj row;
        try {
            row = vector(addr, candidate(addr, a[1].As<Obj>()));
        } catch (Exception ex) {
            row = new([("addr", addr), ("status", "error"), ("err", F("%s: %s", errname(ex), ex.Message.Cut(null, 160))),
                ("tb", (ex.StackTrace ?? "").Cut(-500))]);
        }
        row["bench_rows"] = a[2];
        row["secs"] = round(time() - t0, 1);
        return Val.Of(row);
    }

    // rcstage.py:572
    public static void run(string sample, long? max_rows = null, long procs = 2, Set<string>? only = null, bool exact = false) {
        string src = path(OUT, F("rcbench_%s.jsonl", sample));
        Lst<Tup> jobs = [];
        foreach (string l in read(src).Split('\n')) {
            if (!on(l.Strip())) continue;
            var r = Json.loads(l).As<Obj>()!;
            if (r["status"] != "ok" || on(only) && !only!.Has(r.Str("addr"))) continue;
            if (!on(only) && (r["best_rows"] == 0 && !exact || max_rows is not null && r["best_rows"] > max_rows)) continue;
            jobs.Add(new(r["addr"], on(r.Get("best_opts")) ? r["best_opts"] : Val.Of(new Obj()), r["best_rows"]));
        }
        string @out = path(OUT, F("stage_%s.jsonl", sample));
        Dict<string, Obj> done = new();
        if (File.Exists(@out) && !on(only))
            foreach (string l in read(@out).Split('\n'))
                if (on(l.Strip())) {
                    var d = Json.loads(l).As<Obj>()!;
                    done[d.Str("addr")] = d;
                }
        Lst<Tup> todo = new(jobs.Where(j => !done.Has((string)j[0])));
        print(F("%d functions, %d already done", jobs.Count, jobs.Count - todo.Count));
        flush();
        double t0 = time();
        foreach (var v in procs > 1 && todo.Count > 1 ? Pool.map("rcstage._job", todo, procs) : todo.Select(j => _job(j))) {
            var row = v.As<Obj>()!;
            done[row.Str("addr")] = row;
            print(line(row), F("%.0fs", row["secs"]));
            flush();
            if (!on(only)) append(@out, Json.dumps(row) + "\n");
        }
        print(F("%.0f s", time() - t0));
        report(list(done.Values));
    }

    // rcstage.py:617
    public static void report(Lst<Obj> rows) {
        Lst<Obj> ok = new(rows.Where(r => r.Get("status") == "ok"));
        print(F("functions %d, compared %d; not compared: %s",
            rows.Count, ok.Count, new Counter<Val>(rows.Where(r => r.Get("status") != "ok").Select(r => r.Get("status")))));
        Lst<Obj> bad = new(ok.Where(r => on(r.Get("truth_rows"))));
        if (on(bad)) print(F("truth does not reproduce the game here (left out): %d", bad.Count));
        ok = new(ok.Where(r => !on(r.Get("truth_rows"))));
        Counter<string> c = new();
        foreach (var r in ok) {
            if (r["verdict"] == "parts after") c[F("parts in the pass after %s (state %s)", r["at"], r["state"])] += 1;
            else c[r.Str("verdict")] += 1;
        }
        foreach (var (k, v) in c.MostCommon()) print(F("  %3d  %s", v, k));
        // per boundary: how many are still the same there
        Counter<(string, string)> tot = new();
        foreach (var r in ok)
            foreach (var x in vec_of(r)) tot[(x.Str("pt"), same_shapes(x["st"]) ? "same" : x["st"] == "p" ? "perm" : "diff")] += 1;
        foreach (string pt in POINTS) {
            long n = sum((string[])["same", "perm", "diff"], k => tot[(pt, k)]);
            if (n != 0) print(F("  %-6s same %3d  order %3d  differ %3d", SHORT[pt], tot[(pt, "same")], tot[(pt, "perm")],
                tot[(pt, "diff")]));
        }
    }

    // rcstage.py:645
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(2);
        }
        string cmd = argv[0L];

        string? opt(string k, string? d = null) => argv.Contains(k) ? argv[argv.Index(k) + 1] : d;
        if (cmd == "one") {
            string addr = argv[1L];
            string cand = on(opt("--cand")) ? read(opt("--cand")!) : candidate(addr, Json.loads(opt("--opts", "{}")!).As<Obj>());
            var row = vector(addr, cand, keep: true);
            print(line(row));
            if (row.Get("status") == "ok") {
                foreach (var c in vec_of(row))
                    print(F("  %-6s %-3s tuples %3d / %3d  differ %s  inversions %s  class changes %s%s",
                        SHORT[c.Str("pt")], c["st"], c["na"], c["nb"], c.Get("diff"), c.Get("inv"), c.Get("cls"),
                        on(c.Get("sign")) ? "  (signedness differs)" : ""));
                if (on(opt("--show"))) {
                    Lst<string> full = new(POINTS.Where(p => SHORT[p] == opt("--show") || p == opt("--show")));
                    print(show(row, on(full) ? full[0L] : opt("--show")!, int64(opt("--ctx", "2")!)));
                }
            }
        } else if (cmd == "run") {
            var only = on(opt("--only")) ? set(opt("--only")!.SplitBy(",")) : null;
            run(argv[1L], on(opt("--max-rows")) ? int64(opt("--max-rows")!) : null, int64(opt("--procs", "2")!), only,
                argv.Contains("--exact"));
        } else if (cmd == "report") {
            string p = path(OUT, F("stage_%s.jsonl", argv[1L]));
            report(new(read(p).Split('\n').Where(l => on(l.Strip())).Select(l => Json.loads(l).As<Obj>()!)));
        }
    }
}
