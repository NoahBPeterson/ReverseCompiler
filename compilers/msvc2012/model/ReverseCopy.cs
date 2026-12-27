namespace model;

/// <summary>GoptReverseCopyProp 1015dd70: a value that is made in two branches into a temporary and then copied into a variable is written into the variable in the branches. Then the helper copies of the canonical form go again. It works on the lists
/// GoptCanonicalize made (see Canon.enter)</summary>
public static class GoptReverseCopyProp {
    public static void run(Mem m) => new ReverseCopy(m).all();
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s;
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr && ((x.bd ^ y.bd) & 0x40) != 0) yield return $"own copy, {x.op:x} line {x.line}: model {x.bd:x}, real {y.bd:x}"; else if (x.instr && a.u32(x.p + 0x2c) != b.u32(y.p + 0x2c)) yield return $"block of {x.op:x} line {x.line}";
    }
}

public sealed class ReverseCopy(Mem m) {
    const long END = 0xffffffff;
    static long K(long t) => t >> 12 & 0x1f; static bool whole(long t) => K(t) is >= 1 and <= 4; static bool obj(long t) => K(t) is 6 or 7;
    static bool made(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;
    Bl at(Tu x) => new(m, m.u32(x.p + 0x2c));
    IEnumerable<long> chain(Sy s, long off) { for (long c = m.u32(s.p + off); c != 0; c = m.u32(c)) yield return m.u32(c + 4); }

    public void all() {
        long head = m.tls + 0xde34; if (m.u32(head) == END) return;
        long b = 0; foreach (var x in m.list()) { if (x.kind == 0x19) b = m.u32(x.p + 0x28); if (x.instr) m.w32(x.p + 0x2c, b); }
        while (m.u32(head) != END) {                                                // a round: what waits for another temporary of the list is put off to the next one
            long s = m.u32(head); m.w32(head, END);
            while (s != END) {
                var t = m.sy(s); s = m.u32(t.p + 0x34); if (chain(t, 0x50).Any(o => m.u32(o + 0x34) != 0)) { m.hit("2 put off"); m.w32(t.p + 0x34, m.u32(head)); m.w32(head, t.p); continue; }
                one(t); foreach (long f in new long[] { 0x34, 0x60, 0x5c, 0x50 }) m.w32(t.p + f, 0);
            }
        }
        for (var x = m.blocks().First().first.next; x != m.last;) { var n = x.next; if (x.instr) m.w32(x.p + 0x2c, 0); if ((x.bd & 0x40) != 0) { x.bd &= ~0x40L; back(x); } x = n; }
    }

    /// <summary>T = a; .. T = b; .. V = T becomes V = a; .. V = b, when that is the only reader of T and V a variable</summary>
    void one(Sy t) {
        var reads = chain(t, 0x60).ToList(); var sets = chain(t, 0x5c).Select(m.tu).ToList(); if (reads.Count != 1 || sets.Count == 0) return;
        var u = m.tu(reads[0]); var v = u.dst; if (v.kind != 2 || !v.sym.def.no || u.effect(true)) return; m.hit("3 candidate");
        foreach (var d in sets) {
            if (!behind(u, d)) { m.hit("4 a branch on the way"); return; }
            if (touched(d.next, u.prev, v)) { m.hit("4 variable used on the way"); return; } if (touched(d.next, u.prev, u.src)) { m.hit("4 set again on the way"); return; }
            if (!Leaves.compatible(m, d.dst.type, u.type)) { if (d.src.kind is not (1 or 2 or 6 or 7) || !narrows(d.dst.type, u.type)) { m.hit("4 types"); return; } m.hit("4 narrower"); }
        }
        foreach (var d in sets) {
            var x = d.src; m.hit("5 done"); if (x.type != u.type) m.hit("5 other type, kind " + x.kind); d.replaceDst(d.dst, v);
            if (x.kind is 1 or 2) { if (whole(d.type) && u.size < d.size && (d.size > 8 || m.T(0x123f4) == 0 && m.T(0xdcd8) != 0)) throw new NotImplementedException("RdrAddCvts"); x.sym = m.part(x.sym, 0, u.type, 0); }
            else if (x.kind == 7) recast(x, u.type);
            x.type = u.type; d.type = u.type;
        }
        u.remove();
    }
    /// <summary>GoptConvertConstant 10192ca0 for whole numbers: a constant that loses bits is marked (flag 0x10000)</summary>
    void recast(Tu x, long type) { if (!whole(type)) throw new NotImplementedException("GoptConvertConstant to type " + type.ToString("x")); long v = m.num(type, x.val).val; if (v != x.val) { m.hit("5 constant cut"); x.fl |= 0x10000; } x.val = v; }
    /// <summary>GoptQuickInstrPostDominates 1015d830: does `u` stand behind `d`, with no branch on the way?</summary>
    bool behind(Tu u, Tu d) {
        Bl b = at(u), c = at(d); if (b == c) { for (var x = d; !x.no && x.kind != 0x19; x = x.next) if (x == u) return true; return false; }
        while (true) { var w = c.to().Take(2).ToList(); if (b.id < c.id || w.Count != 1) return false; c = w[0].to; if (c == b) return true; }
    }
    /// <summary>GoptReferencedInFlow 1015f550, ItfUseOrDefInRange 10160b40: is `v` read or written from `x` to `last`?</summary>
    bool touched(Tu x, Tu last, Tu v) {
        for (Bl b = block(x), e = block(last); ; b = b.to().First().to, x = b.first) { for (var stop = (b == e ? last : b.end).next; x != stop; x = x.next) if (x.instr && x.srcs().Concat(x.dsts()).Any(a => m.touches(a, v))) return true; if (b == e) return false; }
        Bl block(Tu y) { while (y.kind != 0x19) y = y.prev; return new(m, m.u32(y.p + 0x28)); }
    }
    /// <summary>GoptEquivable 10196ba0: a whole number or an object holds one that is not larger</summary>
    public static bool narrows(long a, long b) => a == b || (whole(a) && (whole(b) || obj(b)) || obj(a)) && (b & 0xfff) <= (a & 0xfff);

    /// <summary>a helper copy goes: r = T, the reader of r reads T again; T = r, the operation sets T again, but not a call. The operand keeps the type it had</summary>
    void back(Tu x) {
        Sy r; if (made(x.dst)) {
            r = x.dst.sym; var u = x.user(out var by); if (by.no || by.sym != r) { m.hit("6 read by a part"); return; }
            m.hit("6 read again"); long t = by.type; u.replace(by, x.src).type = t;
        } else {
            if (!made(x.src)) { m.hit("6 other"); return; } r = x.src.sym; var d = r.def; if (d.kind == 0xe) { m.hit("6 call"); return; } if (d.dst.sym != r) { m.hit("6 set as a part"); return; }
            m.hit("6 set again"); long t = d.dst.type; var n = d.replaceDst(d.dst, x.dst); n.type = n.type & ~0x1ffffL | t & 0x1ffff;
        }
        x.remove(); if (m.u32(r.p + 0x3c) == 0 && m.u32(r.p + 0x48) == 0) m.free(r);
    }
}
