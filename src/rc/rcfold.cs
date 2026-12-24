/// <summary>rcfold: register or memory operand?  The allocator's fold decision for every candidate, recorded inside the real
/// compiler (own tracer).
///
/// The rule as read from the compiler (NColProcessCandidate, NColProcessCandidateRegion, NColBenefitOfUsesInRange,
/// MdmDefCost; text in docs/compiler/rc_passes.md section 12):
///   * a candidate whose FIRST definition is a foldable load (NColMdIsFoldableDef) that can be recomputed
///     (NColCanRecalc) gets a benefit per use (NColMdNoFoldBenefit: what the use gains from reading a register instead
///     of repeating the definition's source as its own operand; 0x7fffffff = this use cannot take it);
///   * if every use in the region can take it:  benefit = sum of use benefits, each &lt;&lt; 2 x loop depth of the use;
///     cost = MdmDefCost(def) &lt;&lt; 2 x loop depth of the def, x number of definitions in the region
///     (MdmDefCost is 1 in a function with loops);
///     cost &lt; benefit: the candidate gets a register, otherwise NColFoldAwayRegion: the load disappears and every use
///     reads the source directly (a constant becomes a memory operand);
///   * a candidate with more than one definition gets flag 0x40.
///
///     rc rcfold ADDR [--src FILE] [--flags "..."] [--name PATTERN[,PATTERN]] [--all]</summary>
public static partial class rcfold {
    const string DOC = """
        rcfold: register or memory operand?  The allocator's fold decision for every candidate, recorded inside the real
        compiler (own tracer).

        The rule as read from the compiler (NColProcessCandidate, NColProcessCandidateRegion, NColBenefitOfUsesInRange,
        MdmDefCost; text in docs/compiler/rc_passes.md section 12):
          * a candidate whose FIRST definition is a foldable load (NColMdIsFoldableDef) that can be recomputed
            (NColCanRecalc) gets a benefit per use (NColMdNoFoldBenefit: what the use gains from reading a register instead
            of repeating the definition's source as its own operand; 0x7fffffff = this use cannot take it);
          * if every use in the region can take it:  benefit = sum of use benefits, each << 2 x loop depth of the use;
            cost = MdmDefCost(def) << 2 x loop depth of the def, x number of definitions in the region
            (MdmDefCost is 1 in a function with loops);
            cost < benefit: the candidate gets a register, otherwise NColFoldAwayRegion: the load disappears and every use
            reads the source directly (a constant becomes a memory operand);
          * a candidate with more than one definition gets flag 0x40.

            rc rcfold ADDR [--src FILE] [--flags "..."] [--name PATTERN[,PATTERN]] [--all]

        """;
    public const long NOFOLD = 0x7fffffff;

    /// <summary>the give-up pass: does the function have loops, (index, register, benefit total) of the registers, what was tried with those below the threshold</summary>
    public sealed class Postspill { public long loops; public Lst<(long i, long rid, long v)> totals = []; public Lst<Giveup> given_up = []; }
    /// <summary>one attempt to free a register: the lifetimes in it in scan order, what happened, the lifetime the scan stops at with its field +0x24</summary>
    public sealed class Giveup { public long? reg; public Lst<(long i, string name)> scan = []; public Lst<Tup> events = []; public (long i, string name, long v24)? stop; }

    static string nameof_(rcil.Sym? sy) => sy is not null ? rcncol.symname(sy) : "?";

    // rcfold.py:31
    public partial class Fold : rcwhy.Why {
        public Giveup? _gu;

        // rcfold.py:32
        public Fold(string target, Dict<(long, long, long), long>? force = null, string? patch = null, Lst<Lst<long>>? order = null, bool prio = true, Dict<long, Lst<(string, long, long)>>? fix = null)
            : base(target, force, patch, order, prio, fix) {
            t.on("NColMdIsFoldableDef", enter: (t, c) => c.ecx, leave: _foldable);
            t.on("NColCanRecalc", enter: (t, c) => new Tup(c.ecx, c.edx), leave: _recalc);
            t.on("NColMdNoFoldBenefit", enter: (t, c) => new Tup(c.ecx, c.edx), leave: _usebenefit);
            t.on("NColCheckCanUseLoadedMemOpr", enter: _note("loaded-mem-operand check"));
            t.on("NColRecalcUsesExtraReg", enter: (t, c) => 1, leave: _extra);
            t.on("NColBenefitOfUsesInRange", enter: (t, c) => new Tup(c.edx, t.arg(c, 0), t.arg(c, 1)), leave: _benefit);
            t.on("MdmDefCost", enter: (t, c) => 1, leave: _cost);
            t.on("NColFoldAwayRegion", enter: _note("FOLDED AWAY"));
            t.on("NColProcessCandidateRegion", enter: (t, c) => c.edx, leave: _region);
            foreach (string nm in new[] { "NColTryFoldUses", "NColDoReplaceWithMem", "NColDoLoadFold", "NColHandleFolds", "NColFoldRecalcs",
                    "NColTryToImproveAllocation", "NColMakePhysregAvail" })
                t.on(nm, enter: _note(nm));
            t.on("NColPostspill", enter: _postspill);
            t.on("NColSpillAllocatedReg", enter: _giveup, leave: _giveup_out);
            t.on("NColUpdatePhysregAvail", enter: _avail);
            t.on("NColAddComponentUses", enter: _component);
            _gu = null;
        }

        /// <summary>every time a region is given a register its net benefit is added to that register's total (a region
        /// that cannot fold makes the total 'cannot fold' for good); recorded in call order</summary>
        // rcfold.py:53
        public Val _avail(rctrace.Tracer t, rctrace.Ctx c) {
            var cur = this.cur;
            if (cur is null) return default;
            try {
                long rid = mainreg(t.u32(c.ecx + 0x20));
                long net = t.i32(c.edx + 0x34);
                long lt = t.arg(c, 0);
                var sy = sym(t.u32(lt + 4));
                long rg = t.u32(c.edx + 0x10);
                long? lo = rg != 0 ? t.u32(rg + 8) : null;
                long? hi = null;
                long k = 0;
                while (rg != 0 && k < 256) {
                    hi = t.u32(rg + 0xc);
                    rg = t.u32(rg);
                    k += 1;
                }
                (cur.avail ??= []).Add((rid, nameof_(sy), net, lo, hi));
            } catch (MemoryError) {
            }
            return default;
        }

        /// <summary>NColAddComponentUses(lifetime, load, def tuple): the value of this lifetime is RECOMPUTED at a later
        /// point (its defining instruction is run again) instead of being kept; the inputs of that instruction get
        /// a 'component' mark, which is what stops the give-up scan</summary>
        // rcfold.py:78
        public Val _component(rctrace.Tracer t, rctrace.Ctx c) {
            var cur = this.cur;
            if (cur is null) return default;
            try {
                var sy = sym(t.u32(c.ecx + 4));
                (cur.recalc ??= []).Add((nameof_(sy), t.arg(c, 0)));
            } catch (MemoryError) {
            }
            return default;
        }

        /// <summary>the give-up pass: per callee-saved register the benefit total of everything allocated to it; a total
        /// below the threshold (3 in a function with loops, else 10 integer / 12 xmm) frees the register again</summary>
        // rcfold.py:93
        public Val _postspill(rctrace.Tracer t, rctrace.Ctx c) {
            var cur = this.cur;
            if (cur is null) return default;
            long tls = t.tls();
            long attr = t.va(0x10001a40);
            long tab = t.u32(tls + 0x113f4);
            long tot = t.u32(tls + 0xf6d0);
            long loops = t.u32(tls + 0xdd08);
            Lst<(long, long, long)> rows = [];
            foreach (long i in range(1, 364)) {
                long v, rid;
                try {
                    if ((t.u8(attr + 4 * i) & 1) == 0) continue;
                    v = t.i32(tot + 4 * i);
                    if (v == 0) continue;
                    rid = t.u32(tab + 100 * i + 0x20);
                } catch (MemoryError) {
                    break;
                }
                rows.Add((i, rid, v));
            }
            cur.postspill = new() { loops = loops, totals = rows, given_up = [] };
            return default;
        }

        /// <summary>NColSpillAllocatedReg(register): walks the lifetimes in index order and folds away every region that
        /// sits in this register; it STOPS for good at the first lifetime whose field +0x24 is set, and at the first
        /// use that cannot take the definition's source as its own operand.  So "below the threshold" is only an
        /// attempt: what it reached is recorded here.</summary>
        // rcfold.py:119
        public Val _giveup(rctrace.Tracer t, rctrace.Ctx c) {
            var cur = this.cur;
            if (cur is null || cur.postspill is null) return default;
            Giveup g = new() { reg = null, scan = [], events = [], stop = null };
            try {
                g.reg = t.u32(c.ecx + 0x20);
                long tls = t.tls();
                long n = t.u32(tls + 0xf6b8);
                long @base = t.u32(tls + 0xf640);
                foreach (long i in range(1, n + 1)) {
                    long lt = @base + 0x5c * i;
                    long v24 = t.u32(lt + 0x24);
                    if (v24 != 0) {
                        var sy = sym(t.u32(lt + 4));
                        g.stop = (i, nameof_(sy), v24);
                        break;
                    }
                    long r = t.u32(lt + 8);
                    long k = 0;
                    while (r != 0 && k < 64) {
                        long rs = t.u32(r + 0x1c);
                        if (rs != 0 && mainreg(t.u32(rs + 0x20)) == mainreg(g.reg.Value)) {
                            var sy = sym(t.u32(lt + 4));
                            g.scan.Add((i, nameof_(sy)));
                        }
                        r = t.u32(r);
                        k += 1;
                    }
                }
            } catch (MemoryError) {
            }
            cur.postspill.given_up.Add(g);
            _gu = g;
            return 1;
        }

        // rcfold.py:155
        public void _giveup_out(rctrace.Tracer t, rctrace.Ctx c, Val a) => _gu = null;

        // rcfold.py:158
        public Lst<Tup>? _d() {
            var cur = this.cur;
            if (cur is null || !on(cur.order)) return null;
            var d = cur.order[-1];
            if (d.flags_after is not null) return null;                                  // between candidates
            return d.fold ??= [];
        }

        // rcfold.py:167
        public long? _tnum(long p) {
            var cur = this.cur!;
            cur._tnum ??= new((cur.tuples ?? []).Select(r => (r.p, r.i)));
            return cur._tnum.TryGet(p, out long i) ? i : null;
        }

        // rcfold.py:174
        public Func<rctrace.Tracer, rctrace.Ctx, Val> _note(string text) => (t, c) => {
            if (_gu is not null) {
                _gu.events.Add(new Tup(text));
                return default;
            }
            _d()?.Add(new Tup(text));
            return default;
        };

        // rcfold.py:185
        public void _foldable(rctrace.Tracer t, rctrace.Ctx c, Val tup) => _d()?.Add(new Tup("foldable def", _tnum((long)tup), c.eax));

        // rcfold.py:190
        public void _recalc(rctrace.Tracer t, rctrace.Ctx c, Val a) => _d()?.Add(new Tup("can recalc", a[1], c.eax));

        // rcfold.py:195
        public void _usebenefit(rctrace.Tracer t, rctrace.Ctx c, Val a) {
            if (_gu is not null) {
                _gu.events.Add(new Tup("use", _tnum((long)a[0]), c.eax));
                return;
            }
            _d()?.Add(new Tup("use", _tnum((long)a[0]), c.eax));
        }

        // rcfold.py:203
        public void _extra(rctrace.Tracer t, rctrace.Ctx c, Val a) => _d()?.Add(new Tup("recalc needs an extra register", c.eax));

        // rcfold.py:208
        public void _benefit(rctrace.Tracer t, rctrace.Ctx c, Val a) => _d()?.Add(new Tup("benefit", a[0], a[1], c.eax, on(a[2]) ? t.u32((long)a[2]) : default(Val)));

        // rcfold.py:213
        public void _cost(rctrace.Tracer t, rctrace.Ctx c, Val a) => _d()?.Add(new Tup("def cost", c.eax));

        // rcfold.py:218
        public void _region(rctrace.Tracer t, rctrace.Ctx c, Val reg) {
            var f = _d();
            if (f is not null && on(reg))
                try {
                    f.Add(new Tup("region net", t.i32((long)reg + 0x34)));
                } catch (MemoryError) {
                }
        }
    }

    /// <summary>scalar-float aliases 336..351 are the same registers as 144..159 (xmm0..xmm15)</summary>
    // rcfold.py:227
    public static long mainreg(long r) => 336 <= r && r <= 351 ? r - 192 : r;

    /// <summary>why a callee-saved register that holds only foldable constants keeps them -> (kind, text)</summary>
    // rcfold.py:232
    public static (string, string) kept_reason(rcncol.Rec rec, long rid) {
        rid = mainreg(rid);
        var ps = rec.postspill;
        if (ps is null) return ("?", "no give-up record");
        Lst<(long rid, string name, long net, long? lo, long? hi)> hist = new((rec.avail ?? []).Where(a => a.rid == rid));
        long? tot = null;
        foreach (var (_, r, v) in ps.totals)
            if (mainreg(r) == rid) tot = v;
        long thr = ps.loops != 0 ? 3 : rid >= 0x70 ? 12 : 10;
        if (tot is null) return ("unused", "register has no total (never allocated)");
        if (tot == NOFOLD) {
            Lst<(long rid, string name, long net, long? lo, long? hi)> first = new(hist.Where(a => a.net == NOFOLD).Take(1));
            return ("sticky", "total is 'cannot fold'" + (on(first) ? F(": first set by %s (%s..%s)", first[0].name, first[0].lo, first[0].hi)
                                                         : ": preset before allocation"));
        }
        if (tot >= thr)
            return ("total", F("total %d >= threshold %d: %s", tot, thr, ", ".Join(hist.Select(a => F("%s %+d", a.name, a.net)))));
        var g = next(ps.given_up.Where(x => mainreg(x.reg!.Value) == rid), null!);
        if (g is null) return ("?", F("total %d below %d but no attempt recorded", tot, thr));
        if (g.stop is (long, string, long) stop) {
            var rc = rec.recalc ?? [];
            string s = ", ".Join(rc.Cut(0, 6).Select(x => F("%s (def %s)", x.name, x.def)));
            return ("component", F("attempt stopped at lifetime #%d %s; recomputed values: %s",
                stop.i, stop.name, on(s) ? s : "none recorded"));
        }
        Lst<string> ev = new(g.events.Select(e => (string)e[0]));
        if (ev.Contains("FOLDED AWAY")) return ("folded", F("total %d below %d: folded away", tot, thr));
        if (any(g.events, e => e[0] == "use" && e[2] == NOFOLD)) return ("use", "attempt ended at a use that cannot take the memory operand");
        return ("?", F("attempt made, nothing folded: %s", ev.Cut(0, 6)));
    }

    /// <summary>what record gives: ok with the function's name and the allocator's record, or err</summary>
    public sealed class Result { public bool ok; public string? err; public string target = ""; public rcncol.Rec rec = null!; }

    // rcfold.py:267
    public static Result record(string src, Lst<string> flags, long va, long size, string? target = null) {
        var G = rccmp.game(va, size);
        Lst<string> fl = [.. flags.Where(f => f != "/w"), "/w"];
        if (!on(target)) {
            var r0 = rccl.compile_text(src, fl);
            if (r0.rc != 0) return new() { ok = false, err = (r0.@out ?? "").Cut(-600) };
            target = rcwhy.pick_target(r0.funcs, G, va);
            if (!on(target)) return new() { ok = false, err = "target function not found in the listing" };
        }
        Fold w = new(target!);
        var r = w.t.run(src, fl, want_obj: true);
        if (r.Long("rc") != 0 || w.rec is null) return new() { ok = false, err = (r.StrOr("out") ?? "").Cut(-600) };
        return new() { ok = true, target = target!, rec = w.rec };
    }

    // rcfold.py:284
    public static string verdict(rcncol.Life d) {
        var ev = d.fold ?? [];
        Lst<string> kinds = new(ev.Select(e => (string)e[0]));
        if (kinds.Contains("FOLDED AWAY")) return "folded";
        if (kinds.Contains("NColDoReplaceWithMem")) return "memory";
        return any(d.tries, x => x.reg != 0) ? "register" : "none";
    }

    // rcfold.py:294
    public static string show(rcncol.Rec rec, Lst<string>? pats = null, bool every = false) {
        Dict<long, long> depth = new((rec.tuples ?? []).Select(r => (r.i, r.depth)));
        Lst<string> @out = [];
        Lst<string> at(Lst<long> L) => new(L.Select(n => F("%d@d%d", n, depth.Get(n, 0))));
        foreach (var (j, d) in enumerate(rec.order)) {
            string nm = rcncol.symname(d.sym!);
            var ev = d.fold ?? [];
            Lst<Tup> uses = new(ev.Where(e => e[0] == "use"));
            if (on(pats)) {
                if (!any(pats!, p => nm.Contains(p))) continue;
            } else if (!every && !on(uses)) continue;
            @out.Add(F("#%d %s  defs %s uses %s  flags %#x -> %#x  %s",
                j, nm, at(d.defs),
                at(d.uses), d.flags, d.flags_after ?? 0, verdict(d).ToUpperInvariant()));
            foreach (var e in ev) {
                string e0 = (string)e[0];
                if (e0 == "use") @out.Add(F("      use %s: benefit %s", e[1], e[2] == NOFOLD ? "cannot fold" : e[2]));
                else if (e0 == "benefit") @out.Add(F("      benefit of uses in %s..%s = %s  (all can fold: %s)", e[1], e[2], e[3], e[4]));
                else if (e0 is "foldable def" or "can recalc") @out.Add(F("      %s (%s): %s", e0, e[1], e[2]));
                else if (e.Count == 2) @out.Add(F("      %s: %s", e0, e[1]));
                else @out.Add(F("      %s", e0));
            }
        }
        var ps = rec.postspill;
        if (ps is not null) {
            @out.Add(F("give-up pass: function has loops = %s, threshold %s",
                ps.loops != 0, ps.loops != 0 ? "3" : "10 integer / 12 xmm"));
            Dict<long, Giveup> gu = new(ps.given_up.Select(g => (g.reg!.Value, g)));
            foreach (var (_, rid, v) in ps.totals) {
                if (v == NOFOLD && !gu.Has(rid) && !every) continue;
                @out.Add(F("      %-6s total %s%s", rcncol.regname(rid), v == NOFOLD ? "cannot fold" : str(v),
                    gu.Has(rid) ? "   below the threshold: fold attempt" : ""));
                Lst<(long rid, string name, long net, long? lo, long? hi)> hist = new((rec.avail ?? []).Where(a => a.rid == mainreg(rid)));
                if (on(hist) && (v != NOFOLD || every))
                    @out.Add(F("          given to this register, in order: %s", ", ".Join(
                        hist.Cut(0, 12).Select(a => F("%s %s (%s..%s)", a.name, a.net == NOFOLD ? "cannot-fold" : F("%+d", a.net), a.lo, a.hi)))));
                if (!gu.TryGet(rid, out var g)) continue;
                string s = ", ".Join(g.scan.Select(x => F("#%d %s", x.i, x.name)));
                @out.Add(F("          lifetimes in this register, in scan order: %s", on(s) ? s : "none reached"));
                if (g.stop is (long, string, long) stop) @out.Add(F("          scan stops at lifetime #%d %s (field +0x24 = %#x)", stop.i, stop.name, stop.v24));
                foreach (var e in g.events)
                    if (e[0] == "use") @out.Add(F("          use %s: %s", e[1], e[2] == NOFOLD ? "cannot fold -> attempt ends" : F("benefit %s", e[2])));
                    else @out.Add(F("          %s", e[0]));
            }
        }
        var rc = rec.recalc ?? [];
        if (on(rc))
            @out.Add(F("recomputed values (definition run again at a later point): %s", ", ".Join(
                rc.Cut(0, 20).Select(x => F("%s (def %s)", x.name, x.def)))));
        return "\n".Join(@out);
    }

    // rcfold.py:355
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(2);
        }
        string addr = F("0x%x", int64(argv[0], 16));
        string? src = null; Lst<string>? fl = null, pats = null;
        long i = 1;
        while (i < argv.Count) {
            if (argv[i] == "--src") {
                src = read(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--flags") {
                fl = argv[i + 1].Words();
                i += 1;
            } else if (argv[i] == "--name") {
                pats = argv[i + 1].SplitBy(",");
                i += 1;
            }
            i += 1;
        }
        long? size = (pdbfull.get(addr) ?? new()).Opt("size") ?? rctruth.size_of(addr);          // a function without a debug record: size from the list of functions
        if (!on(src)) {
            (src, var fl0) = rcwhy.draft_of(addr);
            fl = on(fl) ? fl : fl0;
        } else if (!on(fl))
            try {
                fl = rcwhy.draft_of(addr).Item2;
            } catch (Exception e) when (e is not SystemExit) {
                fl = null;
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
        print(show(R.rec, pats, argv.Contains("--all")));
    }
}

public static partial class rcncol {
    public sealed partial class Life {
        /// <summary>of rcfold.Fold: what happened while this candidate was processed, (text, values ..)</summary>
        public Lst<Tup>? fold;
    }
    public sealed partial class Rec {
        // ---- of rcfold.Fold
        /// <summary>(register, symbol, net benefit, first and last position) of every region that got a register</summary>
        public Lst<(long rid, string name, long net, long? lo, long? hi)>? avail;
        /// <summary>(symbol, tuple of the definition) of every value that is computed again</summary>
        public Lst<(string name, long def)>? recalc;
        public rcfold.Postspill? postspill;
        [Skip] public Dict<long, long>? _tnum;
    }
}
