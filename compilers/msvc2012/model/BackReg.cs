namespace model;

/// <summary>Inverse of dop2_GlobalRegAlloc 1016a620. back works on the post-pass
/// list and its live symbols. Some assignments must stay as constraints because
/// NColor 10066390 has discarded the copies that determined their priority.</summary>
public static class RegistersBack {
    public const long at = 0x1016a620;
    public const string until = "dop2_GlobalRegAlloc:leave";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => dop2_GlobalRegAlloc.check(a, b);
    public static void run(Mem m) {
        dop2_GlobalRegAlloc.run(m);
        RegistersFromResult.run(m);
    }
    // False means no tested preimage matched. Leave the structural candidate for
    // the forward comparison. The caller must still check the graph and symbols.
    public static bool back(Mem m) {
        var target = shape(m);
        // FgFlowOpts 100b6600 inverts a jump around a lone jump. A copy removed by
        // NColor may have kept this block nonempty. NColRemovePlaceholders 1018a510
        // discards an operand-free 577 after rewriting.
        foreach (var b in m.blocks()) {
            var x = b.first.next;
            bool label = x.kind == 0x1a && x.next == b.end;
            if (x.op != 0x103 && !(x == b.end && x.next.kind == 0x19) && !label) continue;
            var at = label ? x.next : x;
            var pad = m.make(0x14, 0x577, 0x8000);
            pad.bd |= 1; pad.line = at.line; pad.before(at);
        }
        if (m.blocks().Any(b => m.u32(b.p + 0x9c) == 0)) { FlowGraph.number(m); FlowGraph.dominators(m); }
        floats(m);
        var plain = m.mark();
        bool reordered = arcs(m);
        var ordered = m.mark();
        if (missing(m)) {
            if (choices(m, target)) return m.hit("inverse: dead definitions");
            m.reset(ordered);
        }
        if (reordered) {
            if (choices(m, target)) return m.hit("inverse: fallthrough order");
            m.reset(plain);
        }
        if (choices(m, target)) return m.hit("inverse: assignments");
        if (moves(m) && choices(m, target)) return m.hit("inverse: explicit moves");
        m.reset(plain);
        if (slots(m) && choices(m, target)) return m.hit("inverse: temporary definitions");
        m.reset(plain);
        if (spills(m)) {
            if (choices(m, target)) return m.hit("inverse: spills");
            if (moves(m) && choices(m, target)) return m.hit("inverse: spills and moves");
        }
        m.reset(plain);
        m.hit("inverse: unresolved");
        return false;
    }

    // NColCanon 1008fed0 clears the visited marks and SymMarkVisited 100909f0
    // sets them on references. A marked local with no reference left had a
    // use or definition before rewriting. Try a dead definition at entry.
    // NColRewriteCandidate 10066600 removes a definition with no uses.
    static bool missing(Mem m) {
        if ((m.u32(m.func + 0xe4) & 0x20000) != 0) return false;
        var seen = NColCanon.mentioned(m);
        var mark = m.list().FirstOrDefault(t => t.op == 0x595);
        if (mark is null) return false;
        bool any = false;
        foreach (var v in m.symbols()) {
            if (v.cls != 4 || (v.ba & 2) == 0 || seen.Contains(v.p) ||
                v.@base != v || !GrgIdentifyCandidates.register(m, v.type)) continue;
            var x = m.make(0x14, 0x577, 0x8000);
            x.bd |= 1; x.line = mark.line; x.appendDst(m.reg(v.type, v)); x.after(mark);
            any = true;
        }
        return any;
    }

    // FgAddAllArcs 101099a0 visits the branch list before fallthrough. When
    // fallthrough is the first of two incoming arcs, represent it as an explicit
    // first branch. FgFlowOpts 100b6600 removes the jump to the next block.
    static bool arcs(Mem m) {
        bool changed = false;
        foreach (var b in m.blocks().Skip(1)) {
            var label = b.first.next;
            if (label.kind != 0x1a || b.prev.no) continue;
            var incoming = b.from().ToList();
            if (incoming.Count != 2 || incoming[0].from != b.prev || incoming[1].from == b.prev) continue;
            var last = b.first.prev;
            if (!last.instr || last.kind is 0x11 or 0x13 or 0xf || b.prev.to().Count() != 1) continue;
            long first = m.u32(label.p + 0x30);
            if (first == 0 || m.u32(first + 4) != 0) continue;
            var branch = m.tu(m.u32(first + 0x10));
            if (branch.kind != 0x11 || branch != incoming[1].from.end.prev) continue;
            branch.unhook();
            FlowGraph.jump(m, label, last);
            Flow.hook(branch, label);
            changed = true;
        }
        return changed;
    }

    // NColCanon 1008fed0 lowers 518 loads and 519 stores to typed moves.
    // Keep an already materialized constant or reload from being promoted again.
    static bool moves(Mem m) {
        bool any = false;
        var lower = new Lowering(m);
        foreach (var t in m.list()) if (t.instr && Grg.copy(t) && t.dst.kind == 1 &&
            t.src.kind is 2 or 3 or 7 && t.op == lower.move(t.src)) {
            t.op = 0x518; any = true;
        } else if (t.instr && Grg.copy(t) && t.dst.kind == 2 &&
            t.src.kind == 7 && t.op == lower.move(t.dst)) {
            t.op = 0x519; any = true;
        }
        return any;
    }

    // EnumerateSymbols 100e01d0 distinguishes a temporary with a definition from a
    // memory candidate. Restore the link when the store names the temporary.
    static bool slots(Mem m) {
        bool any = false;
        foreach (var t in m.list()) if (t.instr && Grg.copy(t) && t.dst.kind == 2 &&
            t.dst.sym.cls == 3 && t.src.kind == 1 && t.src.sym == t.dst.sym) {
            t.dst.sym.def = t;
            any = true;
        }
        return any;
    }

    // NColMdInsertCandStore 1004b9d0 and NColMdInsertCandLoad 1004d120
    // move between the named and register forms of one value. A parameter
    // can supply the home of its register copy (NColAttemptToReuseParamHome 10065930).
    static bool spills(Mem m) {
        var homes = new Dictionary<long, long>();
        var regs = new List<Tu>();
        foreach (var t in m.list().Where(x => x.instr).ToList()) {
            if (Grg.copy(t) && t.src.kind == 1 && t.dst.kind == 2 &&
                (t.src.sym == t.dst.sym || t.dst.sym.cls == 5 && t.src.sym.cls == 4)) {
                homes[t.dst.sym.p] = t.src.sym.p;
                t.cut(); continue;
            }
            if (Grg.copy(t) && t.src.kind == 2 && t.dst.kind == 1 &&
                homes.GetValueOrDefault(t.src.sym.p) == t.dst.sym.p) { t.cut(); continue; }
            regs.AddRange(t.dsts().Concat(t.srcs()).Where(o => o.kind == 1));
        }
        var spilled = homes.Values.ToHashSet();
        foreach (var o in regs) if (spilled.Contains(o.sym.p)) o.phys = m.sy(0);
        return homes.Count != 0;
    }

    // Screen choices using list order, register and symbol identities, operand
    // flags and branch destinations. The independent prove drivers compare the
    // native result as well, including metadata outside this signature.
    static List<long> shape(Mem m) {
        List<long> result = [];
        var labels = m.list().Where(x => x.kind == 0x1a).Select((x,i) => (x.p,i)).ToDictionary(x => x.p,x => x.i);
        foreach (var t in m.list()) {
            result.Add(t.kind);
            if (t.kind == 0x16) result.Add(t.op);
            if (!t.instr) continue;
            if (t.kind == 0x11) result.Add(labels.GetValueOrDefault(t.label().p, -1));
            result.Add(t.op); result.Add(t.cc); result.Add(t.type); result.Add(t.fl);
            result.Add(t.dsts().Count()); result.Add(t.srcs().Count());
            foreach (var o in t.dsts().Concat(t.srcs())) {
                result.Add(o.kind); result.Add(o.type); result.Add(o.fl);
                if (o.kind is 1 or 2 or 3) result.Add(o.sym.p);
                if (o.kind == 1) result.Add(o.phys.p);
                if (o.kind == 7) result.Add(o.val);
                if (o.kind is 5 or 6) { result.Add(o.msym.p); result.Add(o.disp); result.Add(o.aset); }
            }
        }
        return result;
    }

    // NColInitializeSyms 1017a350 assigns one lifetime per base symbol. Undo
    // NColRewriteCandidate 10066600 for a whole lifetime at once. For a split or
    // coalesced value retain a register constraint if replay chooses differently.
    static bool choices(Mem m, List<long> target) {
        Dictionary<long, List<(Tu op, long reg)>> groups = [];
        HashSet<long> fixedUses = [];
        foreach (var t in m.list()) if (t.instr) foreach (var o in t.dsts().Concat(t.srcs())) {
            if (o.kind != 1 || o.sym.cls is not (3 or 4 or 5) || o.cls == 9) continue;
            var v = o.sym.@base.p;
            if (t.op == 0x577 || t.kind == 0xe || o.phys.no || !NColDoLiveness.watched(o.phys)) fixedUses.Add(v);
            if (!groups.TryGetValue(v, out var g)) groups[v] = g = [];
            g.Add((o, o.phys.p));
        }
        foreach (var v in fixedUses) groups.Remove(v);
        var snapshot = m.mark(); var args = m.arg.ToArray(); var answer = m.answer; var watch = m.watch;
        void clear() {
            foreach (var g in groups.Values) foreach (var (o, _) in g) m.w32(o.p + 0x28, 0);
        }
        for (int attempt = 0; ; attempt++) {
            bool matches;
            List<long> pin;
            try {
                clear(); m.watch = null;
                dop2_GlobalRegAlloc.run(m);
                matches = target.SequenceEqual(shape(m));
                pin = groups.Where(g => g.Value.Any(p => p.op.phys.p != p.reg)).Select(g => g.Key).ToList();
            } catch (NotImplementedException) { matches = false; pin = []; }
            finally {
                m.reset(snapshot); args.CopyTo(m.arg, 0); m.answer = answer; m.watch = watch;
            }
            if (matches) {
                clear();
                if (groups.Count > 0) m.hit("back: released register lifetimes");
                else m.hit("back: fixed register constraints");
                return true;
            }
            if (groups.Count == 0) return false;
            // Bound speculative replay on large functions. Try the remaining
            // assignments fixed if four rounds do not recover the original order.
            if (pin.Count == 0 || attempt >= 3) groups.Clear();
            else foreach (long v in pin) groups.Remove(v);
        }
    }

    // GrgAvoidFpConstantLoads 1016ad10. The typed part and the constant record
    // distinguish a float store from an integer constant that Globregs could share.
    static void floats(Mem m) {
        Dictionary<long, Sy>? constants = null;
        foreach (var t in m.list().Where(x => x.op == 0x13b).ToList()) {
            if (t.dst.kind != 2 || t.src.kind != 7 || t.type != m.glob(0x103e7938)) continue;
            var v = Grg.parts(t.dst.sym).FirstOrDefault(s => s.size == 4 && Grg.K(s.type) == 5 && s.off == t.dst.sym.off);
            if (v is null) continue;
            if (constants == null) {
                constants = [];
                foreach (var s in m.symbols()) if (s.cls is 7 or 8 && s.size == 4 && Grg.K(s.type) == 5) {
                    var o = m.make(2, 0x4fd, s.type); o.sym = s;
                    if (Grg.known(o) is { } bits) constants[bits.Item1] = s;
                }
            }
            if (!constants.TryGetValue(t.src.val, out var c)) continue;
            var src = m.make(2, 0x4fd, c.type); src.sym = c;
            var dst = m.copy(t.dst); dst.sym = v; dst.type = v.type;
            var store = m.ins(0x159, v.type, dst, t, src); store.line = t.line;
            t.remove();
        }
    }
}

/// <summary>Start directly from the native allocation result. In an optimized
/// function dop2_CodegenUpdate 10092120 reaches StkSetStackAlignment before
/// changing the list or running another allocator.</summary>
public static class RegistersFromResult {
    public const long at = 0x10092120;
    public const string until = "StkSetStackAlignment";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => RegistersBack.check(a, b);
    public static void run(Mem m) {
        RegistersBack.back(m);
        dop2_GlobalRegAlloc.run(m);
    }
}
