namespace model;

/// <summary>FgSimpleFoldCmps 100b31b0: a comparison of two constants decides its jump, a jump to what stands directly behind it goes</summary>
public static class FgSimpleFoldCmps {
    public static void run(Mem m) {
        var end = m.blocks().Last().end; if (m.T(0x1073c) != 0) throw new NotImplementedException("FgSimpleFoldCmps: a profile");
        for (var x = m.blocks().First().first.next; x.p != end.p;) {
            var next = x.next; if (x.kind != 0x11 || (x.bd & 8) != 0) { x = next; continue; } m.line = x.line;
            if (SsaSearchCmovs.asks(x)) {
                var c = x.src.next.sym.def; if (c.op != 0x53d || c.src.kind != 7 || c.src.next.kind != 7) { x = next; continue; }
                bool yes = ConstFold.holds(x.cc & 0x1f, c.type, c.src.val, c.src.next.val); m.hit($"front: a comparison of constants is {yes}"); m.w32(x.p + 0x3c, 0); c.remove();
                if (!yes) { x.unhook(); x.remove(); x = next; continue; } x.op = 0x547; x.drop(x.src.next); x.cc &= 0xe0;
            }
            var to = x.label(); if (to.no) { x = next; continue; } var behind = x.next; while (!behind.no && !behind.instr && behind.kind != 0x1a) behind = behind.next;
            if (!behind.no && behind.p == to.p) { m.hit("front: a jump to the next place"); var before = x.prev; x.unhook(); x.remove(); x = before.no ? next : next.prev; } else x = next;
        }
        m.line = 0;
    }
}

/// <summary>MscRemoveDeadArguments 100e15b0: an argument that a function compiled earlier never reads (map at +0x7c of its call-graph node, bit 0 = valid)</summary>
public static class MscRemoveDeadArguments {
    public static void run(Mem m) {
        foreach (var x in m.list()) {
            if (x.kind != 0xe || x.callee() is var f && (f == 0 || m.u8(f + 0x34) != 4 || (m.u16(f + 0x3b) & 0x8000) == 0)) continue; if (m.glob(0x103e5f30) == 0 || m.T(0xdd00) != 0) continue; long map = m.u32(m.u32(f + 0x58) + 0x7c); if ((map & 1) == 0) continue; int n = 1;
            for (var a = x.src.next; !a.no && n < 32; a = a.next) if (a.kind is 1 or 2 && !a.sym.def.no && a.sym.def.op is 0x50d or 0x524) { if ((map >> n & 1) == 0) throw new NotImplementedException("MscRemoveDeadArgument 1019a320"); n++; }
        }
    }
}

/// <summary>FgEliminateTailRecursions 10189220: a call of the function itself at its very end becomes a jump to the start, the arguments go through temporaries into the parameters</summary>
public static class FgEliminateTailRecursions {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) { long f = m.u32(m.func + 0xe4); if (m.u32(m.func + 4) != 0 || (f & 0x800) != 0 || (f & 0x20) == 0 && (f & 0x800000) != 0 || (f & 0x4000000) != 0) return; before(m, m.blocks().Last()); }
    static void before(Mem m, Bl b) { foreach (var a in b.from().ToList()) look(m, a.from); }
    static bool skipped(Tu x) => x.kind == 0x14 && x.op == 0x58f || x.kind == 0x16 && x.op is not (0x598 or 0x599); static bool jump(Tu x) => x.kind == 0x11 && !SsaSearchCmovs.asks(x);
    static Tu back(Tu x) { while (!x.no && skipped(x)) x = x.prev; return x; }
    /// <summary>FgBlockHasOnlyFlow 10189450</summary>
    static bool empty(Bl b) { var x = b.first.next; while (!x.no && skipped(x)) x = x.next; var y = back(b.end.prev); if (x.kind != 0x1a) return false; if (x.p == y.p) return true; if (!jump(y)) return false; x = x.next; while (!x.no && skipped(x)) x = x.next; return x.p == y.p; }
    /// <summary>FgEliminateTailRecursionInBlock 101892a0</summary>
    static void look(Mem m, Bl b) {
        if (empty(b)) { before(m, b); return; } var none = m.tu(0); Tu x = back(b.end.prev), last = none, result = none; if (jump(x)) { last = x; x = back(x.prev); }
        if (x.kind == 0xf) { result = x; x = back(x.prev); if (x.kind != 0xe || x.dst.no || result.src.no || x.dst.kind is not (1 or 2) || result.src.kind is not (1 or 2) || x.dst.sym != result.src.sym || x.dst.sym.cls != 3) return; } else if (x.kind != 0xe) return;
        if (x.src.kind != 4 || m.u32(x.src.p + 0x24) != m.u32(m.func) || !turned(m, b, x)) return; if (!result.no) result.remove(); if (!last.no) { m.w32(last.p + 0x3c, 0); last.unhook(); last.remove(); }
    }
    /// <summary>FgConvertTailRecursionToLoop 10189530</summary>
    static bool turned(Mem m, Bl b, Tu call) {
        var entry = m.list().First(x => x.kind == 0x17); var P = new List<Tu>(); for (long p = m.u32(entry.p + 0x2c); p != 0; p = m.u32(p + 4)) P.Add(m.tu(p)); int n = 0; var a = call.src.next;
        for (; !a.no && n < P.Count && a.kind != 0xb; a = a.next) if ((a.fl & 0x80) == 0) { if (a.cls is 6 or 7 && a.sym.def.src is { kind: 1 or 2 } s && !s.sym.def.no) throw new NotImplementedException("tail recursion: a struct argument 1029c733"); n++; }
        if (n < P.Count || !a.no && a.kind != 0xb) return false; for (; !a.no; a = a.next) if (a.kind == 0xb && held(m, m.u32(a.p + 0x24)).Any(v => v.cls is 4 or 5)) { m.hit("tail recursion: a local can be reached"); return false; }
        if (m.T(0x1073c) != 0) throw new NotImplementedException("tail recursion: a profile"); m.hit("tail recursion: a loop"); m.line = call.line; int k = 0;
        foreach (var o in call.srcs().Skip(1).TakeWhile(o => o.kind != 0xb).Where(o => (o.fl & 0x80) == 0).ToList()) {
            var p = P[k++]; var d = o.sym.def; var t = m.variable(p.type); t.sym.bb |= 4;
            if (p.cls is 6 or 7) { var size = m.num(m.glob(0x103e7358), p.size); m.ins(0x525, p.type, t, d, d.src, size); m.ins(0x525, p.type, p, call, t, size); } else { m.ins((p.type & 0x1ffff) == (o.type & 0x1ffff) ? 0x510 : 0x514, p.type, t, d, d.src); m.ins(0x510, p.type, p, call, t); }
            d.remove();
        }
        b.to().First().remove(); var start = m.blocks().First().to().First().to; var label = start.first.next; if (label.kind != 0x1a) label = m.label(start.first, start);
        while (call.next.kind == 0x16) { var y = call.next; y.cut(); y.before(call); } var place = call.prev; call.remove(); var j = m.jump(label, place); j.op = 0x547; m.way(b, start); return true;
    }
    static IEnumerable<Sy> held(Mem m, long set) { if (set >= m.T(0xec48)) set = m.u32(m.T(0xec1c) + (set - m.T(0xec48)) * 16); for (long c = m.u32(m.T(0xebf0) + set * 4); c != 0; c = m.u32(c)) { var v = m.sy(m.u32(c + 4)); if (v.cls != 0xc) yield return v; else for (long i = m.u32(v.p + 0x38); i != 0; i = m.u32(i)) yield return m.sy(m.u32(i + 4)); } }
}

/// <summary>MdmFlagUnsafeForStackPackParams 10072750: a parameter that is not read on every way to the end may not share its home place</summary>
public static class MdmFlagUnsafeForStackPackParams {
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (var (v, w) in a.symbols().Zip(b.symbols())) if ((v.ba & 4) != (w.ba & 4)) yield return $"symbol {w.id}: model {v.ba:x}, real {w.ba:x}"; }
    public static void run(Mem m) {
        if ((m.u8(m.u32(m.func) + 0x20) & 0x1c) != 0) return; var entry = m.list().First(x => x.kind == 0x17); var left = new HashSet<long>(); for (long p = m.u32(entry.p + 0x2c); p != 0; p = m.u32(p + 4)) left.Add(m.tu(p).sym.@base.p); var last = m.blocks().Last();
        foreach (var b in m.blocks()) if (last.under(b)) foreach (var x in b.list()) if (x.instr && x.op is not (0x50d or 0x524)) foreach (var o in x.srcs()) if (o.kind == 2 && o.sym.@base is { cls: 5 } v) left.Remove(v.p);
        foreach (long p in left) { m.hit("front: a parameter that is not read on every way"); m.sy(p).ba |= 4; }
    }
}
