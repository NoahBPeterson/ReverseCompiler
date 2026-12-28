namespace model;

/// <summary>dop2_CodegenUpdate 10092120. back() accepts only the resulting list, frame and symbol tables.
/// A preimage can omit the discarded 577 marker and leave register moves behind 595.</summary>
public static class FrameBack {
    public const long at = 0x10092120;
    public const string until = "dop2_CodegenUpdate:leave";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => dop2_CodegenUpdate.check(a, b);
    public static void run(Mem m) {
        dop2_CodegenUpdate.run(m);
        back(m);
        dop2_CodegenUpdate.run(m);
    }

    static bool physical(Tu o) => !o.no && o.kind == 1 && !o.phys.no && o.sym == o.phys;
    static bool saved(Tu x) => x.op == x.m.vex(0x7e) || x.op == x.m.vex(0x141);

    // MdmInsertEntryExit 100922a0 shifts every parameter and each member sharing its home.
    // The local displacement depends on the argument area and the bias of the frame register.
    static void unshift(Mem m) {
        long f = m.func, bias = m.i32(f + 0xb8), args = m.i32(f + 0xa4);
        long reg(long at) => m.sy(m.u32(f + at)).id;
        long up = m.u32(f + 0x70) + m.T(0x11964) * 8 - (reg(0x78) == 5 ? 0 : bias);
        void undo(long fe, long by) => m.w32(fe + 0x18, m.i32(fe + 0x18) - by);
        void shift(Sy v, long by) {
            if (v.cls == 3) m.w32(v.p + 0x2c, m.i32(v.p + 0x2c) - by);
            else undo(m.u32(v.p + 4), by);
        }
        HashSet<long> shared = [];
        foreach (var p in MdmInitParamShadowUsage.parameters(m)) {
            if (m.T(0xebdc) != 0) foreach (var v in m.sharers(p.sym)) if (v.cls != 5) { shared.Add(v.p); shift(v, up); }
            undo(m.u32(p.sym.@base.p + 4), up);
        }
        bool moving = (m.u32(f + 0xe4) & 0x1000) != 0 || (m.u32(f + 0xe8) & 0x100) != 0;
        foreach (var v in m.symbols()) if (v.cls != 0x10) {
            if ((m.u8(f + 0x5c) & 1) != 0 && v.@base == v && m.u32(v.p + 4) is var fe && fe != 0 &&
                m.u8(fe + 0x34) == 1 && (m.u8(fe + 0x42) & 0x80) != 0)
                undo(fe, m.i32(f + 0x4c) + (!moving && reg(0x7c) == 5 ? bias : 0));
            if ((reg(0x74) == 5 || bias != args) && !shared.Contains(v.p) &&
                (v.cls == 3 && (v.b9 & 0x20) != 0 || v.cls == 4 && v.@base == v))
                shift(v, bias != args ? args - bias : bias);
        }
    }

    // MdmAddDummyParams 1008fb20. Return the artificial tail to the symbol pool in reverse order.
    static void parameters(Mem m) {
        int n = (int)m.u32(m.func + 0x90);
        if (n == 0) return;
        var ps = MdmInitParamShadowUsage.parameters(m).ToList();
        int first = ps.Count - n;
        if (first < 0 || first != m.i32(m.func + 0x8c)) throw new InvalidOperationException("MdmAddDummyParams: parameter count");
        if (first == 0) m.w32(MdmInitParamShadowUsage.entry(m).p + 0x2c, 0);
        else ps[first-1].next = m.tu(0);
        m.w32(m.tls + 0xdd18, m.T(0xdd18) - 8 * n);
        for (int i = ps.Count - 1; i >= first; i--) m.free(ps[i].sym);
    }

    // CollectStackElements 10091550 counts the home store before MdmUsesOneParamHomeLocation
    // 1008fc00 drops it. Its address-taken bit survives, even when no operand mentions it.
    static void unusedHomes(Mem m, Tu mark) {
        if (m.T(0x116b8) != 0) return;
        var ps = MdmInitParamShadowUsage.parameters(m).Take(4).ToArray();
        long[] regs = [2, 3, 9, 10];
        for (int i = ps.Length - 1; i >= 0; i--) {
            var p = ps[i];
            if (p.kind != 2 || (p.sym.@base.b9 & 2) == 0) continue;
            bool names(Tu o) => o.kind switch {
                2 or 3 => o.sym.@base == p.sym.@base,
                5 or 6 => !o.msym.no && o.msym.@base == p.sym.@base,
                _ => false
            };
            if (m.list().Any(x => x.instr && (x.srcs().Any(names) || x.dsts().Any(names)))) continue;
            var d = m.make(2, 0x4fc, p.type);
            d.sym = p.sym;
            var r = new Lowering(m).low(p.cls == 5 ? 0x140 + i : regs[i], p.type & 0xfff);
            m.ins(m.vex(Lowering.by(p.type, true)), p.type, d, mark, Phys.leaf(m, r, p.type));
        }
    }

    public static void back(Mem m) {
        long f = m.func, region = m.u32(f + 0x2c);
        if ((m.u32(m.u32(f) + 0x20) & 0x400) != 0) throw new NotImplementedException("MdmInsertEntryExit 100922a0: naked function");
        if ((m.u32(f + 0xe4) & 0x80000) == 0) unshift(m);
        var all = m.list().ToList();
        var mark = all.First(t => t.kind == 0x16 && t.op == 0x595);
        var exit = all.Last(t => t.kind == 0x18);
        // MdmGenEpilog 100af9f0 appends its return in the final block immediately before exit (possibly followed by a noreturn label).
        var ret = exit.prev;
        while (!ret.no && ret.kind is 0x19 or 0x1a) ret = ret.prev;
        if (ret.op != 0x82) throw new InvalidOperationException("MdmGenEpilog 100af9f0: return");
        var end = ret.prev;
        while (!end.no && end.kind != 0x19) end = end.prev;
        bool cookie = (m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(f + 0x68) != 0;
        for (var t = ret; !t.no && t != end && t.instr;) {
            if (!saved(t) && t.op is not (0x82 or 0x80 or 3 or 0x114 or 0x13b) &&
                !(cookie && t.op is 0x18 or 0x2b5))
                throw new NotImplementedException($"MdmGenEpilog 100af9f0: opcode {t.op:x}");
            var prev = t.prev; t.cut(); t = prev;
        }

        // RestoreCallees 1006bdc0 puts moves before the release. With no release they can precede the block marker.
        while (!end.prev.no && saved(end.prev) && physical(end.prev.dst) && end.prev.src.kind == 6) end.prev.cut();
        // MdmAdjustRegParams 1015d430 rewrites stores of register arguments to [rsp+8*(index+1)].
        var ps = MdmInitParamShadowUsage.parameters(m).ToArray();
        var hidden = m.sy(0);
        foreach (var t in all.TakeWhile(x => x != mark)) if (t.instr) {
            if (region != 0 && (m.u32(f + 0xe4) & 0xa80000) is 0x200000 or 0x800000 or 0xa00000 &&
                t.op == 0x13b && t.dst.kind == 2 && t.dst.sym.cls == 4 &&
                m.u32(t.dst.sym.p + 4) == m.u32(region + 0x34)) hidden = t.dst.sym;
            if (!t.dst.no && t.dst.kind == 6 && !physical(t.src) && physical(t.dst.@base) &&
                t.dst.index.no && t.dst.msym.no && t.dst.@base.phys.id == 5 &&
                t.dst.disp is >= 8 and <= 32 && t.dst.disp % 8 == 0) {
                var p = ps[t.dst.disp / 8 - 1];
                var d = m.make(2, 0x4fc, t.dst.type);
                d.sym = p.sym;
                t.replaceDst(t.dst, d);
                continue;
            }
            // MdmGenProlog 10092c80 inserts pushes, frame setup, register saves and the cookie before 595.
            if (!saved(t) && t.op is not (0x81 or 0x29e or 0x114 or 0x13b) && !(cookie && t.op == 0x2b5))
                throw new NotImplementedException($"MdmGenProlog 10092c80: opcode {t.op:x}");
            t.cut();
        }
        if (region != 0 && (m.u32(region + 4) switch { 2 => m.u32(region + 0x24), 5 => m.u32(region + 0x2c), _ => 0 }) != 0) {
            if (mark.next.op != 0x13b || !physical(mark.next.src) || mark.next.src.phys.id != 5)
                throw new InvalidOperationException("MdmGenProlog 10092c80: missing stack pointer for handler");
            mark.next.cut();
        }

        // MdmGenRegSave 10086410 and MdmGenRegRestore 100864f0 also occur inside the body.
        long wrapped = m.u32(f + 0xac);
        if (wrapped != 0) {
            foreach (var x in m.list().Where(saved).ToList()) {
                var r = physical(x.src) ? x.src : x.dst;
                if (physical(r) && (wrapped & Saved.bit(m, r.phys.id)) != 0) x.cut();
            }
            m.w32(f + 0xac, 0); m.w32(f + 0xb0, 0);
        }
        parameters(m);
        // RgnMdInitializeUWHelper 10103370 allocates its local before the dummy parameters.
        if (!hidden.no) { m.free(hidden); m.w32(region + 0x34, 0); }
        unusedHomes(m, mark);
    }
}

/// <summary>Start directly from the native post-frame list. dop2_PostCodegenFlowOpts 10091c10 only
/// resets two thread fields before FgSimpleBranchPredict, leaving the list available for comparison.</summary>
public static class FrameFromResult {
    public const long at = 0x10091c10;
    public const string until = "FgSimpleBranchPredict";
    public const bool chain = true;
    public static IEnumerable<string> check(Mem a, Mem b) => FrameBack.check(a, b);
    public static void run(Mem m) { FrameBack.back(m); dop2_CodegenUpdate.run(m); }
}
