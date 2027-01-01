namespace model;

// At the LateGlobalOptimize exit the flow graph is still available.
// The older back(m) step also works for callers without that graph.
public static partial class LateGlobalOptimizeBack {
    public const long at = 0x1007bac0;
    public const string until = "LateGlobalOptimize:leave";
    public const bool chain = true;
    public static void fromResult(Mem m) => BackLate.choose(m, false);
    public static void run(Mem m) {
        LateGlobalOptimize.run(m);
        fromResult(m);
        LateGlobalOptimize.run(m);
    }
}

/// <summary>Find one possible input from the result alone. The optimizer
/// and the scheduler discard liveness and order information. Prefer the
/// existing inverse when it already reproduces the observed list.</summary>
public static class BackLate {
    // Compare temporaries by first use. Register parts, address components,
    // condition codes, and branch targets must survive the round trip as well.
    static List<long> shape(Mem m) {
        List<long> a = [];
        Dictionary<long, int> temps = [];
        void name(Sy s) {
            if (s.no) { a.Add(0); return; }
            var b = s.@base.no ? s : s.@base;
            if (b.cls != 3) { a.Add(s.p); return; }
            if (!temps.TryGetValue(b.p, out int id)) temps[b.p] = id = temps.Count + 1;
            a.Add(-id); a.Add(s == b ? 0 : s.type); a.Add(s.off - b.off);
        }
        void leaf(Tu o) {
            if (o.no) { a.Add(0); return; }
            a.Add(o.kind); a.Add(o.type & 0x1ffff); a.Add(o.fl & ~0xc0);
            switch (o.kind) {
                case 1: name(o.sym); name(o.phys); break;
                case 2 or 3: name(o.sym); break;
                case 4 or 0xb: a.Add(m.u32(o.p + 0x24)); break;
                case 5 or 6:
                    name(o.msym); leaf(o.@base); leaf(o.index);
                    a.Add(o.scale); a.Add(o.disp); if (o.kind == 6) a.Add(o.aset);
                    break;
                case 7: a.Add(o.val); a.Add(o.cc & 31); break;
                case 8: a.Add(m.i64(o.p + 0x24)); break;
                case 0xa: a.AddRange(m.members(m.u32(o.p + 0x24))); a.Add(-3); break;
            }
        }
        foreach (var t in m.list()) {
            a.Add(t.kind);
            if (t.instr || t.kind == 0x16) a.Add(t.op);
            if (!t.instr) continue;
            a.Add(t.cc & 31); a.Add(t.type & 0x1ffff); a.Add(t.fl);
            foreach (var o in t.dsts()) leaf(o);
            a.Add(-1);
            foreach (var o in t.srcs()) leaf(o);
            a.Add(-2);
        }
        return a;
    }

    public static void back(Mem m) => choose(m, true);

    internal static void choose(Mem m, bool tail) {
        var want = shape(m);
        var order = m.list().ToList();
        var ops = order.Select(t => t.op).ToArray();
        int at = -1;
        if (tail) {
            LoFinalRunAtEndBack.back(m);
            ScheduleBack.back(m);
            MscCleanBack.back(m);
            MdmOptimizePrologBack.back(m);
            // dop2_CodegenFinish 10091c90 clears the early flow mode (T+0xdd28) on exit; it is 1 at the entry of the tail in all 467 known functions (review 17): a fixed step of the inverse
            m.w32(m.tls + 0xdd28, 1);
        }
        LateGlobalOptimizeBack.back(m);
        var args = m.arg.ToArray(); var answer = m.answer; var watch = m.watch;
        // Only the baseline replay identifies a possible order difference.
        // Leave the candidate in memory for the caller's independent pass.
        bool replay() {
            var pre = m.mark();
            try {
                m.watch = null;
                if (tail) ToBytes.from(m, 4, 8);
                else LateGlobalOptimize.run(m);
                if (shape(m).SequenceEqual(want)) return true;
                if (tail && at == -1) {
                    var got = m.list().Select(t => t.op).ToArray();
                    at = -2;
                    if (!got.SequenceEqual(ops) && got.Order().SequenceEqual(ops.Order())) {
                        at = 0;
                        while (got[at] == ops[at]) at++;
                    }
                }
                return false;
            } catch (NotImplementedException) { return false; }
            finally {
                m.reset(pre);
                args.CopyTo(m.arg, 0); m.answer = answer; m.watch = watch;
            }
        }
        if (replay()) return;
        var basic = m.mark();
        bool attempt(string why, Func<bool> change) {
            if (change() && replay()) {
                m.hit("back late: " + why);
                return true;
            }
            m.reset(basic);
            return false;
        }
        if (tail) {
            if (attempt("prologue", () => saves(m))) return;
            if (attempt("test before lea", () => gap(m))) return;
            if (attempt("short load", () => shortLoads(m))) return;
        } else if (attempt("comparison with zero", () => zero(m))) return;
        if (attempt("scaled index", () => combine(m))) return;
        // The candidates "live flags", "live results", "live results and flags" and "ordering constraint" (barrier marks that pin values or order) were taken out on integration
        // (review 17): they gave inputs no compile produces, 26 to 178 marks where the real list has at most one, and the marks reached the printed C++ as made-up globals
    }

    // CleanSsaMdSubstConst 1013f7e0 can replace an immediate with a
    // register. Try zero for a memory comparison. CleanSsaProveDef1EqLeaf
    // 1013f8b0 must find the value and replay must select that very register.
    static bool zero(Mem m) {
        bool changed = false;
        foreach (var t in m.list()) {
            if (t.op != 0x32 || t.src.kind is not (2 or 6)) continue;
            var r = t.src.next;
            if (r.no || r.kind != 1 || r.size > 8 || (r.fl & 0x80) != 0) continue;
            t.replace(r, m.num(t.type, 0));
            changed = true;
        }
        return changed;
    }

    // CgiReadWriteBarrier 101b4470 emits a 577 with alias sets. LmdEnd
    // 1021ee50 retains these, SchmdTupEndsSchBlock 101889a0 ends the
    // scheduling stretch and LoFinalRunAtEnd 100e0760 drops the marker.
    // The particular set was lost. Try the function's general memory set.
    static bool barrier(Mem m, Tu t) {
        long memory = m.T(0xec40);
        if (memory == 0) return false;
        Tu set() {
            var o = m.make(0xb, 0x50c, m.glob(0x103f3874));
            m.w32(o.p + 0x24, memory);
            return o;
        }
        var b = m.make(0x14, 0x577, m.glob(0x103fa5ec));
        b.bd = 1; b.line = t.line;
        b.append(set()); b.appendDst(set()); b.after(t);
        return true;
    }

    // LoFinalRunAtEnd 100e0760 can widen a byte or word memory load
    // to MOVZX. Restore the low register part before PpSsaMOVZX 1019af00
    // decides whether a later extension is redundant.
    static bool shortLoads(Mem m) {
        bool changed = false;
        foreach (var t in m.list()) {
            if (t.op is not (0x160 or 0x162) || t.dst.kind != 1 || t.size != 4 || t.dst.phys.no ||
                t.src.kind is not (2 or 6) || t.src.size is not (1 or 2)) continue;
            if (t.src.size == 1 && m.T(0xdd08) == 0 || t.src.kind == 6 && t.src.op == 0x504) continue;
            t.type = t.dst.type = t.src.type;
            t.dst.phys = Write.part(t.dst.phys, t.size * 8, 0);
            t.op = 0x13b;
            changed = true;
        }
        return changed;
    }

    // MdmGetLoadedImmed 101410b0 learns a zero only for an adjacent
    // test/jne. SchmdShouldDelayForMacroFusion 100e5a30 can bring them
    // together after cleanup. Try moving an independent LEA back in between.
    static bool gap(Mem m) {
        bool changed = false;
        foreach (var t in m.list().ToList()) {
            if (t.op != 0x2a4 || t.next.op != 0xff || (t.next.cc & 31) != 2 || t.prev.op != 0x114) continue;
            var a = t.prev;
            if (a.dst.kind != 1 || a.dst.phys.no || Free.touches(t.srcs(), a.dst.phys)) continue;
            a.cut(); a.after(t); changed = true;
        }
        return changed;
    }

    // PpSsaSplitComplexLea 100e7920 and PpSsaHoistAddImmed 1021f1b0:
    // a displacement divisible by the scale can move onto the index.
    static bool combine(Mem m) {
        bool changed = false;
        foreach (var p in m.list().ToList()) {
            if (p.op != 0x114 || p.prev.op != 0x114) continue;
            var q = p.prev; var e = p.src; var a = q.src;
            if (e.kind != 5 || a.kind != 5 || e.op != 0x4ff || a.op != 0x4fe ||
                e.disp != 0 || !e.msym.no || !a.msym.no || e.scale is < 1 or > 3 ||
                e.index.no || e.@base.no || a.@base.no || q.dst.kind != 1 ||
                q.dst.sym != e.index.sym || q.dst.phys != e.index.phys ||
                e.@base.phys == q.dst.phys || a.disp == 0) continue;
            long displacement = a.disp << (int)e.scale;
            if (displacement is < int.MinValue or > int.MaxValue) continue;
            var joined = m.ea(5, 0x4ff, e.type, null, e.@base, a.@base, displacement, 1L << (int)e.scale);
            p.replace(e, joined);
            q.remove(); changed = true;
        }
        return changed;
    }

    // LmdInsertExitLiveOut 10079cd0 represents a use by a source-only
    // 577. LmdEnd 1021ee50 removes it. Reconstruct possible liveness
    // constraints, including the flag reads tested by PpCcLiveAtTuple
    // 1008e130 in PpSsaLea 1008d760 and PpSsaMovMinusOne 100762b0.
    static bool live(Mem m, bool results, bool flags) {
        bool changed = false;
        foreach (var t in m.list().ToList()) {
            if (!t.instr || t.kind is 0xe or 0xf or 0x11 || t.op == 0x577) continue;
            void read(Sy r) {
                var x = m.make(0x14, 0x577, r.type); x.bd = 1;
                x.append(Phys.leaf(m, r, r.type)); x.after(t); changed = true;
            }
            if (flags && (t.op == 0x114 || t.op == 0x13b && t.src.kind == 7))
                read(m.sy(m.T(0x113f4) + 0x89e4));
            if (results) foreach (var o in t.dsts()) if (o.kind == 1 && !o.phys.no) read(o.phys);
        }
        return changed;
    }

    // SchmdAdjustProEpi 10192790 takes up to ten saves into the first
    // scheduling stretch. SchmdRestoreProEpi 10196210 restores 595 after
    // the last save, potentially enclosing instructions from the body.
    static bool saves(Mem m) {
        var mark = m.list().FirstOrDefault(x => x.op == 0x595);
        if (mark is null) return false;
        bool save(Tu t) => t.instr && (t.op == m.vex(0x141) || t.op == m.vex(0x7e)) &&
            t.src.kind == 1 && t.src.phys == t.src.sym && t.dst.kind == 6;
        if (!save(mark.prev)) return false;
        var body = new List<Tu>();
        for (var t = mark.prev; t.instr; t = t.prev) {
            if (save(t)) continue;
            if (t.op is 0x81 or 0x1fd or 0x1fe || t.op == 0x29e && t.dst.kind == 1 && t.dst.phys.id == 5) break;
            body.Add(t);
        }
        foreach (var t in body) { t.cut(); t.after(mark); }
        return body.Count != 0;
    }
}
