/// <summary>rcwrap: where the compiler saves callee-saved registers LATE (shrink wrapping), recorded inside the real compiler.
///
/// The rule, read from the compiler (MscShrinkWrap and its helpers; text in docs/compiler/rc_passes.md section 11):
///   1. candidates: callee-saved registers the function uses (only with loops, optimise for speed);
///   2. a block "needs" a register when one of its instructions names it; the need is copied up the immediate-dominator
///      chain for as long as the using block post-dominates the ancestor (saving there costs no path anything);
///   3. the register's region = blocks that lie after some needing block AND before some needing block;
///   4. the save goes to the region's entry block; several entries, or an entry on an edge, add the register to the
///      nearest common dominator and the whole computation repeats.
///
/// This tool records every step for one function compiled under the tracer (rctrace) and says, per register, where the
/// save went and what stopped it from going higher.
///
///     rc rcwrap ADDR [--src FILE] [--flags "..."] [--reg xmm14,xmm13] [--json FILE]
///     rc rcwrap ADDR [--src FILE] --blocks 28-36      the blocks as the pass saw them</summary>
public static partial class rcwrap {
    const string DOC = """
        rcwrap: where the compiler saves callee-saved registers LATE (shrink wrapping), recorded inside the real compiler.

        The rule, read from the compiler (MscShrinkWrap and its helpers; text in docs/compiler/rc_passes.md section 11):
          1. candidates: callee-saved registers the function uses (only with loops, optimise for speed);
          2. a block "needs" a register when one of its instructions names it; the need is copied up the immediate-dominator
             chain for as long as the using block post-dominates the ancestor (saving there costs no path anything);
          3. the register's region = blocks that lie after some needing block AND before some needing block;
          4. the save goes to the region's entry block; several entries, or an entry on an edge, add the register to the
             nearest common dominator and the whole computation repeats.

        This tool records every step for one function compiled under the tracer (rctrace) and says, per register, where the
        save went and what stopped it from going higher.

            rc rcwrap ADDR [--src FILE] [--flags "..."] [--reg xmm14,xmm13] [--json FILE]
            rc rcwrap ADDR [--src FILE] --blocks 28-36      the blocks as the pass saw them

        """;
    public static readonly Lst<long> REGIDS = [.. range(1, 17), .. range(0x90, 0xa0)];

    // rcwrap.py:32
    public static string bitname(long b) => b < 16 ? rcil.R64[b] : F("xmm%d", b - 16);

    // rcwrap.py:36
    public static string idname(long rid) => rid <= 16 ? rcil.R64[rid - 1] : F("xmm%d", rid - 0x90);

    // rcwrap.py:40
    public static Lst<long> bits(long m) => new(range(32).Where(b => (m >> (int)b & 1) != 0));

    // ---- what Wrap notes (dictionaries in Python)
    /// <summary>a block as the pass saw it: address, number, first and last tuple, masks, flow by block numbers, dominators; ins: its instruction tuples</summary>
    public sealed class Block {
        public long p, num, first, last, mask, rin, rout, dom, pdom; public Lst<long?> preds = [], succs = [];
        public long? idom; public Lst<long>? pdoms, doms; public Lst<long> ins = [];
    }
    /// <summary>a place of a save or restore: a block, or the edge between two blocks</summary>
    public sealed record Place(long? blk, (long?, long?)? arc);
    public sealed class Iter { public Dict<long, long> mask = new(); public Dict<long, Lst<Place>> save = new(), restore = new(); }
    public sealed record Expand(long iter, long reg, long? blk, long ret);
    public sealed class Record {
        public long cand; public Lst<(long tup, long? blk, long mask)> gen = []; public Lst<Block>? blocks; public Lst<Iter> iters = []; public Lst<Expand> expand = [];
        public Lst<(long reg, long tup)> saves = []; public bool done; public Dict<long, string>? il;
    }

    // rcwrap.py:44
    public partial class Wrap : rcwhy.Why {
        public new sealed class State { public long func, idom; public bool gather; }
        public Record? wr; public Dict<long, State> _ws = new(); public Dict<long, long> _num = new();

        // rcwrap.py:45
        public Wrap(string target, Dict<(long, long, long), long>? force = null, string? patch = null, Lst<Lst<long>>? order = null, bool prio = true, Dict<long, Lst<(string, long, long)>>? fix = null)
            : base(target, force, patch, order, prio, fix) {
            wr = null;
            _ws = new();
            t.on("MscShrinkWrap", enter: _sw_in, leave: _sw_out);
            t.on("MscBuildIDomTree", enter: (t, c) => 1, leave: _idom);
            t.on("MdmAddToGenSet", enter: _gen_in, leave: _gen_out);
            t.on("MscSWGatherLiveness", enter: _gather_in, leave: _gathered);
            t.on("MscSWSaveRestoreLoc", enter: _loc_in, leave: _loc_out);
            t.on("MscExpandSaveLoc", enter: _exp_in, leave: _exp_out);
            t.on("MdmGenRegSave", enter: _gensave);
        }

        /// <summary>self._num.get(x)</summary>
        long? num(long? x) => x is long k && _num.TryGet(k, out long n) ? n : null;

        // ---- reading the flow graph
        // rcwrap.py:59
        public Lst<Block> _blocks(long func) {
            long b = t.u32(t.u32(func + 8));
            Lst<Block> @out = []; Set<long> seen = [];
            while (b != 0 && !seen.Has(b)) {
                seen.Add(b);
                var raw = t.mem(b, 0xbc);
                long u(long o) => raw.U32(o);
                Block d = new() { p = b, num = u(0xb8), first = u(0x1c), last = u(0x20), mask = u(0x24), rin = u(0x28),
                    rout = u(0x2c), dom = u(0x9c), pdom = u(0xa0) };
                long a = u(8);
                while (a != 0 && d.preds.Count < 4096) {
                    d.preds.Add(t.u32(a + 8));
                    a = t.u32(a + 4);
                }
                a = u(0xc);
                while (a != 0 && d.succs.Count < 4096) {
                    d.succs.Add(t.u32(a + 0xc));
                    a = t.u32(a);
                }
                @out.Add(d);
                b = u(0);
            }
            return @out;
        }

        // rcwrap.py:81
        public Lst<long>? _bitset(long bv, long n) {
            if (bv == 0) return null;
            Bytes raw;
            try {
                raw = t.mem(t.u32(bv), ((n >> 6) + 1) * 8);
            } catch (MemoryError) {
                return null;
            }
            return new(range(n + 1).Where(i => (raw[i >> 3] >> (int)(i & 7) & 1) != 0));
        }

        /// <summary>instruction tuples of a block: from its first tuple up to (not including) its last</summary>
        // rcwrap.py:90
        public Lst<long> _instrs(Block d) {
            Lst<long> @out = []; long p = d.first, n = 0;
            while (p != 0 && p != d.last && n < 50000) {
                var b = t.mem(p, 0x10);
                if ((b[0xd] & 1) != 0) @out.Add(p);
                p = b.U32(4);
                n += 1;
            }
            return @out;
        }

        // rcwrap.py:101
        public Dict<long, long> _masks(long func) {
            long b = t.u32(t.u32(func + 8));
            Dict<long, long> @out = new(); long n = 0;
            while (b != 0 && n < 100000) {
                var raw = t.mem(b, 0xbc);
                @out[raw.U32(0xb8)] = raw.U32(0x24);
                b = raw.U32(0);
                n += 1;
            }
            return @out;
        }

        // rcwrap.py:112
        public Dict<long, Lst<Place>> _lists(long @base) {
            var raw = t.mem(@base, 0xa0 * 4);
            Dict<long, Lst<Place>> @out = new();
            foreach (long rid in REGIDS) {
                long p = raw.U32(rid * 4);
                Lst<Place> lst = [];
                while (p != 0 && lst.Count < 64) {
                    var m = t.mem(p, 0x10);
                    var (nxt, blk, arc) = (m.U32(0), m.U32(4), m.U32(12));
                    lst.Add(new(blk != 0 ? num(blk) : null, arc != 0 ? (num(t.u32(arc + 8)), num(t.u32(arc + 0xc))) : null));
                    p = nxt;
                }
                if (on(lst)) @out[rid] = lst;
            }
            return @out;
        }

        // ---- hooks
        // rcwrap.py:131
        public State? _mine(rctrace.Tracer t, long? func = null) {
            var st = _ws.Get(t.tid);
            if (st is null || func is not null && st.func != func) return null;
            return st;
        }

        // rcwrap.py:137
        public Val _sw_in(rctrace.Tracer t, rctrace.Ctx c) {
            if (rec is null || c.ecx != rec.func || wr is not null) return default;
            _ws[t.tid] = new() { func = c.ecx, idom = 0, gather = false };
            wr = new();
            return 1;
        }

        // rcwrap.py:144
        public void _sw_out(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            if (on(saved) && _mine(t) is not null) {
                wr!.done = true;
                _ws.Del(t.tid);
            }
        }

        // rcwrap.py:149
        public void _idom(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            var st = _mine(t);
            if (st is not null) st.idom = c.eax;
        }

        // rcwrap.py:154
        public Val _gather_in(rctrace.Tracer t, rctrace.Ctx c) {
            var st = _mine(t, c.ecx);
            if (st is null) return default;
            st.gather = true;
            wr!.cand = t.arg(c, 0);
            return c.ecx;
        }

        // rcwrap.py:162
        public Val _gen_in(rctrace.Tracer t, rctrace.Ctx c) {
            var st = _mine(t);
            if (st is null || !st.gather) return default;
            return new Tup(c.ecx, c.edx, t.u32(c.edx + 0x24));
        }

        // rcwrap.py:168
        public void _gen_out(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            if (saved.IsNone || wr is null) return;
            var (tup, blk, before) = ((long)saved[0], (long)saved[1], (long)saved[2]);
            long added = t.u32(blk + 0x24) & ~before;
            if (added != 0) wr.gen.Add((tup, blk, added));
        }

        // rcwrap.py:176
        public void _gathered(rctrace.Tracer t, rctrace.Ctx c, Val func_) {
            var st = _mine(t);
            if (st is null || func_.IsNone) return;
            long func = (long)func_;
            st.gather = false;
            var bl = _blocks(func);
            _num = new(bl.Select(d => (d.p, d.num)));
            long mx = maxOr(bl.Select(d => d.num), 0);
            Bytes? ar;
            try {
                ar = st.idom != 0 ? t.mem(st.idom, 4 * (mx + 1)) : null;
            } catch (MemoryError) {
                ar = null;
            }
            foreach (var d in bl) {
                d.idom = ar is not null ? num(ar.U32(4 * d.num)) : null;
                d.pdoms = _bitset(d.pdom, mx);
                d.doms = _bitset(d.dom, mx);
                d.ins = _instrs(d);
                d.preds = new(d.preds.Select(num));
                d.succs = new(d.succs.Select(num));
            }
            wr!.blocks = bl;
            wr.gen = new(wr.gen.Select(q => (q.tup, num(q.blk), q.mask)));
            var il = this.il;                                          // the instructions as they stand at this point
            il.reset();
            Dict<long, string> txt = new();
            try {
                foreach (var r in il.read(func))
                    if ((r.fl & 1) != 0) txt[r.p!.Value] = il.text([r])[0].Strip();
            } catch (MemoryError) {
            }
            wr.il = txt;
        }

        // rcwrap.py:208
        public Val _loc_in(rctrace.Tracer t, rctrace.Ctx c) {
            var st = _mine(t, c.ecx);
            if (st is null) return default;
            return new Tup(c.ecx, c.edx, t.arg(c, 0));
        }

        // rcwrap.py:214
        public void _loc_out(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            if (saved.IsNone || wr is null) return;
            var (func, sv, rs) = ((long)saved[0], (long)saved[1], (long)saved[2]);
            wr.iters.Add(new() { mask = _masks(func), save = _lists(sv), restore = _lists(rs) });
        }

        // rcwrap.py:220
        public Val _exp_in(rctrace.Tracer t, rctrace.Ctx c) {
            var st = _mine(t, c.ecx);
            if (st is null) return default;
            Lst<long> a = new(range(3).Select(i => t.arg(c, i)));
            long reg = REGIDS.Contains(a[2]) ? a[2] : a[1];
            return new Tup(a[0], reg);
        }

        // rcwrap.py:228
        public void _exp_out(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            if (saved.IsNone || wr is null) return;
            var (lists, reg) = ((long)saved[0], (long)saved[1]);
            long? blk;
            try {
                blk = num(t.u32(t.u32(lists + 4 * reg) + 4));
            } catch (MemoryError) {
                blk = null;
            }
            wr.expand.Add(new(wr.iters.Count - 1, reg, blk, c.eax));
        }

        // rcwrap.py:238
        public Val _gensave(rctrace.Tracer t, rctrace.Ctx c) {
            var st = _mine(t);
            if (st is not null) wr!.saves.Add((c.edx, t.arg(c, 0)));
            return default;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    /// <summary>what record gives: ok, or err; wr: the shrink-wrap record (null: the pass did not run for the function), fin: the emitted instructions, O, G: ours and the game's, res: the comparison</summary>
    public sealed class Result { public bool ok; public string? err; public string target = ""; public Record? wr; public Lst<rcwhy.Fin>? fin; public rccmp.IL O = null!, G = null!; public long rows; public rccmp.Res res = null!; }

    /// <summary>one traced compile -> {"ok", "wr": the shrink-wrap record, "fin", "O", "rows", "res"}</summary>
    // rcwrap.py:245
    public static Result record(string src, Lst<string> flags, long va, long size, string? target = null) {
        var G = rccmp.game(va, size);
        Lst<string> fl = [.. flags.Where(f => f != "/w"), "/w"];
        if (!on(target)) {
            var r0 = rccl.compile_text(src, fl);
            if (r0.rc != 0) return new() { ok = false, err = (r0.@out ?? "").Cut(-600) };
            target = rcwhy.pick_target(r0.funcs, G, va);
            if (!on(target)) return new() { ok = false, err = "target function not found in the listing" };
        }
        Wrap w = new(target!);
        var r = w.t.run(src, fl, want_obj: true);
        var funcs = r["funcs"].As<Dict<string, rccl.Func>>()!;
        if (r.Long("rc") != 0 || r.Get("obj").As<Bytes>() is not Bytes ob || !on(ob) || !funcs.Has(target!)) return new() { ok = false, err = (r.StrOr("out") ?? "").Cut(-600) };
        rccoff.Obj obj = new(ob);
        var O = rccmp.ours(funcs[target!], obj, target!, va);
        var res = rccmp.compare(G, O, obj);
        return new() { ok = true, target = target!, wr = w.wr, fin = w.rec?.fin, O = O, G = G,
            rows = res.rows, res = res };
    }

    static Dict<long, string> optext(rccmp.IL O, long va) => new(O.Select(o => (o.addr - va, F("%s %s", o.mn, on(o.ops) ? o.ops : ""))));

    // rcwrap.py:267
    public static string report(Result R, long va, Set<string>? only = null) {
        var (wr, fin, O) = (R.wr, R.fin ?? [], R.O);
        if (wr is null || !on(wr.blocks)) return "no shrink wrapping in this function (no candidate register, or the pass is off for it)";
        Dict<long, long> off = new(fin.Select(f => (f.p, f.off)));
        var otext = optext(O, va);
        Dict<long, Block> B = new(wr.blocks!.Select(d => (d.num, d)));

        string where(long? n) {
            if (n is not long k || !B.TryGet(k, out var d)) return F("B%s", n);
            var os_ = sorted(d.ins.Where(off.Has).Select(p => off[p]));
            return on(os_) ? F("B%d@%x", k, va + os_[0]) : F("B%d", k);
        }

        string first_text(long? n) {
            var d = n is long k ? B.Get(k) : null;
            var os_ = sorted((d is not null ? d.ins : []).Where(off.Has).Select(p => off[p]));
            return on(os_) ? otext.Get(os_[0], "") : "";
        }

        // a path from block src_b to a block without successors that does not pass through `avoid`
        Lst<long>? escape(long src_b, long? avoid) {
            Dict<long, long?> prev = new([(src_b, null)]); Lst<long> todo = [src_b];
            while (on(todo)) {
                long x = todo.Pop(0);
                var d = B.Get(x);
                if (d is null) continue;
                if (!on(d.succs) && x != src_b) {
                    Lst<long> path = []; long? y = x;
                    while (y is long z) {
                        path.Add(z);
                        y = prev[z];
                    }
                    return path.Step(null, null, -1);
                }
                foreach (var s_ in d.succs)
                    if (s_ is long s && s != avoid && !prev.Has(s)) {
                        prev[s] = x;
                        todo.Add(s);
                    }
            }
            return null;
        }

        string place(Place e) {
            if (e.blk is not null) return where(e.blk);
            var (a, b) = e.arc ?? throw new KeyError("'arc'");
            return F("edge %s>%s", where(a), where(b));
        }
        static string or(string s, string dflt) => on(s) ? s : dflt;

        Lst<string> @out = [F("candidates: %s   blocks %d   iterations %d",
            " ".Join(bits(wr.cand).Select(bitname)), B.Count, wr.iters.Count)];
        Dict<long, long> tblk = new(wr.blocks!.SelectMany(d => d.ins.Select(p => (p, d.num))));
        long? tb(long p) => tblk.TryGet(p, out long n) ? n : null;
        foreach (long b in bits(wr.cand)) {
            string nm = bitname(b);
            if (on(only) && !only!.Has(nm)) continue;
            long rid = b < 16 ? b + 1 : 0x90 + b - 16;
            var direct = sorted(new Set<long?>(wr.gen.Where(q => (q.mask >> (int)b & 1) != 0 && tb(q.tup) == q.blk).Select(q => q.blk)));
            var hoist = sorted(new Set<long?>(wr.gen.Where(q => (q.mask >> (int)b & 1) != 0 && tb(q.tup) != q.blk).Select(q => q.blk)));
            @out.Add("");
            @out.Add(F("%s  named in %s", nm, or(", ".Join(direct.Select(where)), "-")));
            if (on(hoist)) @out.Add(F("    copied up to dominators: %s", ", ".Join(hoist.Select(where))));
            foreach (var n in direct) {
                long? x = n; Lst<(long dn, bool okp)> chain = [];
                while (true) {
                    long? dn = x is long y && B.Has(y) ? B[y].idom : null;
                    if (dn is not long q || q == 0 || !B.Has(q) || q == x) break;
                    bool okp = n is long k && (B[q].pdoms ?? []).Contains(k);
                    chain.Add((q, okp));
                    if (!okp) break;
                    x = q;
                }
                if (on(chain) && !chain[-1].okp) {
                    long dn = chain[-1].dn;
                    var p = escape(dn, n);
                    @out.Add(F("    use in %s: stops below %s (%s): a path from there ends without passing the use: %s",
                        where(n), where(dn), first_text(dn).Cut(0, 40), or(" -> ".Join((p ?? []).Cut(0, 8).Select(q => where(q))), "?")));
                } else if (on(chain)) @out.Add(F("    use in %s: copied up to %s (the top)", where(n), where(chain[-1].dn)));
            }
            foreach (var (k, it) in enumerate(wr.iters)) {
                var reg_blocks = sorted(it.mask.Items.Where(q => (q.v >> (int)b & 1) != 0).Select(q => q.k));
                var sv = it.save.Get(rid) ?? [];
                var rs = it.restore.Get(rid) ?? [];
                Lst<Expand> ex = new(wr.expand.Where(e => e.iter == k && e.reg == rid));
                @out.Add(F("    pass %d: region %d blocks (first %s); save at %s; restore at %s%s",
                    k + 1, reg_blocks.Count, on(reg_blocks) ? where(reg_blocks[0]) : "-",
                    or(", ".Join(sv.Select(place)), "-"),
                    or(", ".Join(rs.Cut(0, 4).Select(place)), "-"),
                    "".Join(ex.Select(e => F("; widened to %s", where(e.blk))))));
            }
            Lst<long> fs = new(wr.saves.Where(q => q.reg == rid).Select(q => q.tup));
            foreach (long tp in fs)
                @out.Add(F("    save emitted next to tuple at %s (block %s)",
                    off.Has(tp) ? F("%x", va + off[tp]) : "?", tblk.Has(tp) ? where(tblk[tp]) : "?"));
        }
        return "\n".Join(@out);
    }

    /// <summary>the blocks lo..hi as the shrink-wrap pass saw them: flow, each instruction, where it ended up</summary>
    // rcwrap.py:358
    public static string blocks_text(Result R, long va, long lo, long hi) {
        var (wr, fin, O) = (R.wr!, R.fin ?? [], R.O);
        Dict<long, long> off = new(fin.Select(f => (f.p, f.off)));
        var otext = optext(O, va);
        Lst<string> @out = [];
        foreach (var d in wr.blocks!) {
            if (!(lo <= d.num && d.num <= hi)) continue;
            @out.Add(F("B%d  idom B%s  from %s  to %s  mask %s",
                d.num, d.idom, ",".Join(d.preds.Select(x => F("B%s", x))), ",".Join(d.succs.Select(x => F("B%s", x))),
                " ".Join(bits(d.mask & wr.cand).Select(bitname))));
            foreach (long p in d.ins) {
                long? o = off.TryGet(p, out long o0) ? o0 : null;
                @out.Add(F("    %-9s %-62s | %s", o is not null ? F("%x", va + o.Value) : "(gone)",
                    (wr.il ?? new()).Get(p, "?").Cut(0, 62),
                    o is not null ? otext.Get(o.Value, "") : ""));
            }
        }
        return "\n".Join(@out);
    }

    // rcwrap.py:378
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(2);
        }
        string addr = F("0x%x", int64(argv[0], 16));
        string? src = null; Lst<string>? fl = null; Set<string>? only = null;
        long i = 1;
        while (i < argv.Count) {
            if (argv[i] == "--src") {
                src = read(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--flags") {
                fl = argv[i + 1].Words();
                i += 1;
            } else if (argv[i] == "--reg") {
                only = new(argv[i + 1].SplitBy(","));
                i += 1;
            }
            i += 1;
        }
        long? size = rctruth.size_of(addr);
        if (!on(src)) {
            (src, var fl0) = rcwhy.draft_of(addr);
            fl = on(fl) ? fl : fl0;
        }
        if (!on(src) || !on(size)) {
            print("no source or size for", addr);
            throw new SystemExit(1);
        }
        fl = on(fl) ? fl! : rcbase.flags_for(addr);
        var R = record(src!, fl, int64(addr, 16), size!.Value);
        if (!R.ok) {
            print("FAILED", R.err);
            throw new SystemExit(1);
        }
        print(F("%s: %d rows differ", R.target, R.rows));
        if (argv.Contains("--blocks")) {
            Lst<long> lh = new(argv[argv.Index("--blocks") + 1].SplitBy("-").Select(x => int64(x)));
            if (lh.Count != 2) throw new ValueError(lh.Count > 2 ? "too many values to unpack (expected 2)" : F("not enough values to unpack (expected 2, got %d)", lh.Count));
            print(blocks_text(R, int64(addr, 16), lh[0], lh[1]));
            return;
        }
        print(report(R, int64(addr, 16), only));
        if (argv.Contains("--json")) {
            var wr = R.wr;
            static Obj places(Dict<long, Lst<Place>> d) => new(d.Items.Select(q => (str(q.k), Val.Of(new Lst<Val>(q.v.Select(e => {
                Obj x = new([("blk", e.blk)]);
                if (e.arc is not null) x["arc"] = Val.Of(e.arc.Value);
                return Val.Of(x);
            }))))));
            save(argv[argv.Index("--json") + 1], Json.dumps(new Obj([("cand", wr?.cand), ("gen", Val.Of(wr?.gen)),
                ("iters", Val.Of(wr is null ? null : new Lst<Obj>(wr.iters.Select(it => new Obj([("mask", Val.Of(it.mask)), ("save", Val.Of(places(it.save))), ("restore", Val.Of(places(it.restore)))]))))),
                ("expand", Val.Of(wr is null ? null : new Lst<Obj>(wr.expand.Select(e => new Obj([("iter", e.iter), ("reg", e.reg), ("blk", e.blk), ("ret", e.ret)]))))),
                ("saves", Val.Of(wr?.saves)),
                ("blocks", Val.Of(new Lst<Obj>((wr?.blocks ?? []).Select(d => new Obj([("num", d.num), ("first", d.first), ("last", d.last), ("mask", d.mask), ("rin", d.rin), ("rout", d.rout),
                    ("preds", Val.Of(d.preds)), ("succs", Val.Of(d.succs)), ("idom", d.idom), ("pdoms", Val.Of(d.pdoms)), ("doms", Val.Of(d.doms)), ("ins", Val.Of(d.ins))])))))])));
        }
    }
}
