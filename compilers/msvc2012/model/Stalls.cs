namespace model;

/// <summary>MscAvoidStoreForwardStalls 10179940: a processor cannot hand a stored value on to a load that begins in the middle of the stored bytes. So a part of a variable that has just been written as a whole is not read from memory but shifted out of
/// the register: `t.b` is `(type of the whole)t >> 8`. One walk over all instructions, across the borders of blocks; what was written in front of the last call or loop label does not count</summary>
public static class MscAvoidStoreForwardStalls {
    const long MARK = 4;
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) foreach (var (s, t) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (s.kind is 1 or 2 && t.kind is 1 or 2) {
                        if (((s.sym.bb ^ t.sym.bb) & MARK) != 0) yield return $"mark of {s.sym.id}, {x.op:x}"; if (a.u32(s.sym.p + 0x3c) != b.u32(t.sym.p + 0x3c)) yield return $"writer of {s.sym.id}, {x.op:x}";
                    }
    }
    public static void run(Mem m) => all(m);
    /// <summary>+0x3c of a symbol: the last instruction that wrote it (or the entry, for a parameter); +0x18 of the target of that instruction: its number</summary>
    static Tu writer(Sy v) => v.m.tu(v.m.u32(v.p + 0x3c));
    static long when(Tu w) => w.instr ? w.m.u32(w.dst.p + 0x18) : 0;
    static bool meet(Sy a, Sy b) => a == b || a.off < b.off + b.size && b.off < a.off + a.size;
    static IEnumerable<Sy> parts(Sy v) { for (var x = v.@base; !x.no; x = x.part) yield return x; }
    static void written(Mem m, Tu x, long n) {
        var d = x.dst; if (d.no) return; if (d.kind == 2) { m.w32(d.sym.p + 0x3c, x.p); m.w32(d.p + 0x18, n); }
        else if (d.kind == 6 && m.only(d.aset) is { } v) foreach (var p in parts(v)) m.w32(p.p + 0x3c, 0);            // through a pointer: nobody knows any more
    }
    public static bool all(Mem m) {
        long n = 0, wall = 0; bool any = false;
        for (var x = m.first; !x.no; x = x.next) {
            if (!x.instr) {
                if (x.kind == 0x17) for (var a = m.tu(m.u32(x.p + 0x2c)); !a.no; a = a.next) m.w32(a.sym.p + 0x3c, x.p);
                else if (x.kind == 0x1a && (m.u8(m.u32(x.p + 0x2c) + 0x47) & 4) != 0) { wall = n; around(m, x, n); }
                continue;
            }
            n++; if (x.kind == 0xe) wall = n; written(m, x, n);
            for (var a = x.src; !a.no; a = a.next) {
                if (a.kind != 2 || a.cls == 5 || (a.fl & 0x100) != 0) continue; var v = a.sym;
                var y = x.op == 0x514 && x.dst.kind is 1 or 2 && !x.dst.def.no && x.op == 0x514 ? x.next : x;
                if (y.op == 0x537 && !writer(v).no && when(writer(v)) >= wall) { m.hit("stall: the variable is only shifted"); mark(m, v); }
                if (a.size is not (1 or 2 or 4) || v.@base.part.no || v.off == 0) continue;
                var w = m.sy(0); long t = 0; foreach (var p in parts(v)) if (meet(p, v) && !writer(p).no) { if (!writer(p).instr) { t = 0; w = p; break; } if (t < when(writer(p))) { t = when(writer(p)); w = p; } }
                if (t < wall || w.no || w.size <= v.size || w.off >= v.off || v.off + v.size > w.off + w.size) continue;
                if (piece(m, w, v.size, v.off - w.off, out long far) is not { no: false } q) continue; long T = (w.type >> 12 & 0x1f) is 5 or 6 or 7 ? 0x2000 | q.size : w.type;
                if (parts(v).Any(p => meet(p, q) && !writer(p).no && writer(p).instr && when(writer(p)) > t)) { m.hit("stall: a part was written later"); continue; }
                if ((T >> 12 & 0x1f) is >= 0xc and <= 0xe || T == m.glob(0x103e8184) || T == m.glob(0x103e8188) || T == m.glob(0x103e818c)) { m.hit("stall: a part of a vector stays"); continue; }
                m.hit("stall: a part is shifted out"); mark(m, q); var o = m.make(2, m.glob(0x100025b8 + 4 * q.cls), T); o.sym = q; m.line = x.line;
                var s = m.temp(T); var r = m.reg(T, s); m.w32(r.p + 0x28, s.p); var c = m.ins(0x537, T, r, x, o, m.num(m.glob(0x103e8168), 8 * far)); s.def = c;
                var b = m.reg(a.type, m.part(s, 0, a.type, a.size)); m.w32(b.p + 0x28, s.p); a = x.replace(a, b); any = true;
            }
        }
        foreach (var v in m.symbols()) if (v.cls != 0x10) m.w32(v.p + 0x3c, 0); return any;
    }
    static void mark(Mem m, Sy v) => m.w8(v.p + 0xb, m.u8(v.p + 0xb) | MARK);
    /// <summary>the whole number that is read instead of the part `far` bytes behind the start of `w`. Of an object with more than 8 bytes only the 8 bytes around the part, of a real number its bits as a number</summary>
    static Sy? piece(Mem m, Sy w, long size, long at, out long far) {
        far = at; long n = w.type & 0xfff, c = w.type >> 12 & 0x1f; Sy cut(long off, long bytes) => m.part(w, off, 0x2000 | bytes, bytes);
        if (c == 5) return (m.u8(m.T(0x850) + 0x398) & 0x40) != 0 ? null : cut(0, n); if (c is not (6 or 7)) return w;
        if (n < 9) return n is 1 or 2 or 4 or 8 ? cut(0, n) : null;
        if (at > 0x20 || (at & 7) == 0) return null; long o = 0; if (at > 8) { o = (at - 9 & ~7L) + 8; at -= o; } far = at; long left = n - o;
        if (left >= 8) return size + at < 9 ? cut(o, 8) : null;
        if (left < 4) return at == 1 && size == 1 ? cut(o, 2) : null;
        if (size == 4) return null; if (at < 5) return size + at < 5 ? cut(o, 4) : null;
        far = at -= 4; return at != 0 && size != 2 && left - 4 > 1 && at == 1 ? cut(o + 4, 2) : null;
    }
    /// <summary>MscAvoidBackArcStoreForwardStall 1017a060: what is written at the end of a loop counts at its start too, as far back as 200 instructions without a call</summary>
    static void around(Mem m, Tu l, long n) {
        var x = l; while (x.kind != 0x19) x = x.prev; long loop = m.u32(m.u32(x.p + 0x28) + 0xac); if (loop == 0 || (m.u8(loop + 0x4c) & 1) != 0) return;
        var end = m.tu(m.u32(m.u32(loop + 0x18) + 0x20)).prev; var y = end; if (!y.instr) return; int k = 0; while (y.instr && y.kind != 0xe && ++k <= 200) y = y.prev; if (!y.instr) y = y.next;
        for (; y != end; y = y.next) if (y.instr) written(m, y, n);
    }
}
