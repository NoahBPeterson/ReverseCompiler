namespace model;

/// <summary>The exception records follow what the passes throw away: when a mark, a `try` or the label of a handler goes, its record is dead, and with the last one the function counts as one without exceptions
/// (function +0xe4 bit 0x200000: states of destructors, 0x800000: C++ try). Called from Free 100aa660 and RemoveLabel 100b2bc0. While T+0x12428 is set nothing is noted.
/// Record of a state (list T+0xdb3c): +4 next, +0x10 kind in the low byte (6 try, 7 catch), bit 0x400 dead, +0x1c what belongs to a try, +0x34 the function of its destructor (+0x64: how many marks need it).
/// What belongs to a try (list T+0xdb38): +0 next, +8 its record, +0x1c number of handlers, +0x20 the handlers (+0 next, +0x10 label), +0x28 the mark 0x57d, +0x30 the label behind it all, +0x40 (+4 label)</summary>
internal static class Records {
    /// <summary>a tuple goes</summary>
    public static void free(Tu x) {
        if (x.kind == 0x14 && x.op == 0x579) state(x); else if (x.kind == 0x14 && x.op == 0x57d) attempt(x); else if (x.op == 0x549) call(x); else if (x.op == 0x54a) end(x);
    }
    static bool silent(Mem m) => m.T(0x12428) != 0;
    static void clear(Mem m, long bit, long other) {
        long f = m.T(0xdccc); m.w32(f + 0xe4, m.u32(f + 0xe4) & ~bit); if ((m.u32(f + 0xe4) & other) == 0) { m.w32(m.tls + 0xdd1c, 0); m.w32(m.tls + 0xdd20, 0); }
    }
    /// <summary>EhFreeOPPUSHSTATE 1007c690</summary>
    static void state(Tu x) {
        var m = x.m; if (silent(m)) return; long mine = m.u32(m.u32(x.p + 0x3c) + 4); if (mine == 0) return; long f = m.u32(mine + 0x34); if (f == 0) return;
        m.w32(f + 0x64, m.u32(f + 0x64) - 1); if (m.u32(f + 0x64) != 0) return; m.hit("records: a destructor nobody needs any more");
        for (long at = m.T(0xdccc) + 0x30, l; (l = m.u32(at)) != 0; at = l + 4) if (m.u32(m.u32(l) + 4) == 7 && m.u32(m.u32(l) + 0x48) == f) { m.w32(at, m.u32(l + 4)); break; }
        bool dead = true; for (long i = m.T(0xdb3c); i != 0; i = m.u32(i + 4)) { long fl = m.u32(i + 0x10); if ((fl & 0xff) is 6 or 7 || i != mine) dead &= (fl & 0x400) != 0; else m.w32(i + 0x10, fl | 0x400); }
        if (dead) { m.hit("records: no destructor is left"); clear(m, 0x200000, 0x800000); }
    }
    /// <summary>EhFreeOPEHTRY 1019f080</summary>
    static void attempt(Tu x) {
        var m = x.m; if (silent(m)) return; long own = m.u32(m.u32(x.p + 0x3c) + 0x10), rec = m.u32(own + 8); m.w32(own + 0x28, 0); m.w32(m.tls + 0xdb30, m.T(0xdb30) - 1); m.hit("records: a try goes");
        for (long at = m.tls + 0xdb38, l; (l = m.u32(at)) != 0; at = l) if (l == own) { m.w32(at, m.u32(l)); break; }
        if ((m.u32(rec + 0x10) & 0x400) == 0) { long h = m.u32(own + 0x20); label(m, h == 0 ? m.u32(m.u32(own + 0x40) + 4) : m.u32(h + 0x10)); }
    }
    /// <summary>RemoveNBRefLabel 1019f0f0: a label the source does not know, reached by the run time</summary>
    public static void label(Mem m, long s, long kind) { if (kind == 0x56) label(m, s); else if (kind == 0x53) guarded(m, s); }
    /// <summary>EhFreeLabel 1019f110: the label of a handler goes; with its last handler the try goes, too</summary>
    static void label(Mem m, long s) {
        if (silent(m)) return; bool dead = true;
        for (long i = m.T(0xdb3c); i != 0; i = m.u32(i + 4)) {
            long own = m.u32(i + 0x1c); if ((m.u32(i + 0x10) & 0xff) != 6 || own == 0) continue; void mark() { m.w32(i + 0x10, m.u32(i + 0x10) | 0x400); if (m.T(0x123f4) != 0) throw new NotImplementedException("ComEHCleanupDeadTuples"); }
            long at = own + 0x20, l; bool first = true; while ((l = m.u32(at)) != 0 && m.u32(l + 0x10) != s) { at = l; first = false; }
            if (l != 0) {
                m.hit("records: a handler goes"); m.w32(at, m.u32(l)); m.w32(own + 0x1c, m.u32(own + 0x1c) - 1);
                if (first && m.u32(l) == 0) {
                    if ((m.u32(i + 0x10) & 0x400) != 0) continue; m.hit("records: a try without handlers goes"); mark(); var x = m.tu(m.u32(own + 0x28)); if (x.no) continue; var goal = m.tu(m.u32(m.u32(own + 0x30) + 0x37)); x.next.remove();
                    if (!goal.no) { var y = goal; while (!y.next.no && y.next.kind == 0x1a) y = y.next; y = y.next; while (!y.no && !y.instr && y.kind != 0x1a) y = y.next; if (!y.no && y.op == 0x581) y.remove(); }
                    long r = m.u32(x.p + 0x1c); if (r != 0) { long to = m.u32(r + 0x10); for (var y = x.next; !y.no && y != goal; y = y.next) if (m.u32(y.p + 0x1c) == r) Rgn.set(y, to); region(m, r); }
                    x.remove(); continue;
                }
            }
            long fe = m.u32(own + 0x40); if (fe == 0 || m.u32(fe + 4) != s) dead &= (m.u32(i + 0x10) & 0x400) != 0; else if ((m.u32(i + 0x10) & 0x400) == 0) { mark(); var x = m.tu(m.u32(own + 0x28)); if (!x.no) x.remove(); }
        }
        if (dead) { m.hit("records: no try is left"); long f = m.T(0xdccc); m.w32(f + 0xe8, m.u32(f + 0xe8) & ~2L); clear(m, 0x800000, 0x200000); }
    }
    /// <summary>RgnDeleteTryRegion 1019f310: what stood in the try stands in the region around it, except its handlers</summary>
    static void region(Mem m, long r) {
        long to = m.u32(r + 0x10); for (long l = m.u32(r + 0xc); l != 0; l = m.u32(l + 4)) m.w32(m.u32(l) + 0x10, to); long at = to + 0xc, own; while ((own = m.u32(at)) != 0 && m.u32(own) != r) at = own + 4;
        for (long from = r + 0xc, l; (l = m.u32(from)) != 0;) { if (m.u32(m.u32(l) + 4) == 8) { from = l + 4; continue; } m.w32(from, m.u32(l + 4)); m.w32(at, l); at = l + 4; m.w32(at, 0); }
        m.w32(at, own == 0 ? 0 : m.u32(own + 4));
    }
    /// <summary>SehFreeOPFINALLYCALL 10225b30: the call of a `__finally` goes (records T+0xdbf4: +4 = 2 for a `__finally`, +0x54 its calls, +0x58 its end)</summary>
    static void call(Tu x) {
        var m = x.m; if ((m.u32(m.T(0xdccc) + 0xe8) & 2) != 0) return;
        for (long q = m.T(0xdbf4); q != 0; q = m.u32(q)) if (m.u32(q + 4) == 2) for (long c = m.u32(q + 0x54); c != 0; c = m.u32(c)) if (m.u32(c + 4) == x.p) { m.w32(c + 4, 0); return; }
    }
    /// <summary>SehFreeOPFINALLYRET 10225b80</summary>
    static void end(Tu x) {
        var m = x.m; if ((m.u32(m.T(0xdccc) + 0xe8) & 2) != 0) return; for (long q = m.T(0xdbf4); q != 0; q = m.u32(q)) if (m.u32(q + 4) == 2 && m.u32(q + 0x58) == x.p) { m.w32(q + 0x58, 0); return; }
    }
    /// <summary>free_seh_label 10225ca0: no record of a `__try` names the label any more</summary>
    static void guarded(Mem m, long s) { for (long q = m.u32(m.T(0xdccc) + 0x1c); q != 0; q = m.u32(q)) foreach (long k in new[] { 7, 8, 9, 10, 11, 12, 13 }) if (m.u32(q + 4 * k) == s) m.w32(q + 4 * k, 0); }
}
