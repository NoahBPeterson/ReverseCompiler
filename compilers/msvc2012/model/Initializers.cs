namespace model;

/// <summary>What the compiler knows of the first contents of a variable of the file: the list behind the front end's record (+0x37). A head (kind 0: +0xc distance, +0x10 key), then one record after the other
/// (+4 next): 1 = data (+8 kind, +0xc bytes of one element, +0x1a how often, +0xe the value or the place of the bytes), 2 = an address (+8 key, +0xc distance, +0x10 bytes), 8 = a hole (+8 bytes)</summary>
static class Contents {
    static bool whole(long T) => (T >> 12 & 0x1f) is >= 1 and <= 4; static bool real(long T) => (T >> 12 & 0x1f) == 5;
    internal static Tu number(Mem m, long T, double v, bool small) { var c = m.make(8, 0x4f9, T); Num.real(c, v); m.w16(c.p + 0x2e, small ? 4 : 8); return c; }
    /// <summary>symtablook 1011fba0 through SsrInitSymLookup 1012d3b0: the front end's record with a key, first the function's own names, then those of the file</summary>
    internal static long record(Mem m, long key) {
        foreach (long table in new[] { m.u32(m.func + 0x18), m.at(0x103e4e58) }) if (table != 0) for (long s = m.u32(table + (key & 0x3ff) * 4); s != 0; s = m.u32(s)) if (m.u32(s + 0x28) == key) return m.u8(s + 0x34) == 0x21 ? record(m, m.u32(s + 0x37)) : s;
        return 0;
    }
    /// <summary>GoptFindCopyInitValue 1012d020: the value a variable of the file starts with. `marked`: only when the symbol has the bit 0x80 of +0xb</summary>
    internal static Tu value(Mem m, Sy s, long type, bool marked) {
        var none = m.tu(0); long f = m.u32(s.@base.p + 4); if (f == 0) return none;
        if (m.u8(f + 0x34) == 1 && (m.u8(f + 0x3f) >> 1 & 7) == 6) { m.hit("contents: nothing but zeros"); return real(type) ? number(m, type, 0, (type & 0xfff) == 4) : whole(type) ? m.num(type, 0) : none; }
        if ((m.u32(f + 0x20) & 0x480) == 0 || !whole(type) && !real(type) || marked && (s.bb & 0x80) == 0) return none; long r = m.u32(f + 0x37); if (r == 0 || m.u32(r) != 0) return none;
        long want = s.off - s.@base.off, at = 0;
        for (r = m.u32(r + 4); r != 0; r = m.u32(r + 4)) {
            long n = m.u16(r + 0xc), address = unchecked((sbyte)m.u8(r + 0x10));
            switch (m.u32(r)) {
                case 1:
                    for (long i = m.i32(r + 0x1a); i > 0; i--, at += n) {
                        if (at > want || want + s.size > at + n) continue; long p = (m.u32(r + 8) == 6 ? m.u32(r + 0xe) : r + 0xe) + want - at; m.hit("a constant object"); if (whole(type)) return m.num(type, m.i64(p));
                        bool small = (type & 0xfff) == 4; return number(m, type, small ? BitConverter.Int32BitsToSingle(unchecked((int)m.u32(p))) : BitConverter.Int64BitsToDouble(m.i64(p)), small);
                    }
                    break;
                case 2:
                    if (at == want && s.size == address && record(m, m.u32(r + 8)) is var to && to != 0 && (!new Lowering(m).user(to).no || m.T(0xebc0) == 0)) {
                        if (m.u8(to + 0x34) == 4) return none;
                        var v = new Interference(m).variable(to); long far = m.i32(r + 0xc); if (far < 0) return none; if (far != 0) v = m.part(v, far, s.type, s.size);
                        m.hit("contents: an address"); var a = m.make(3, m.addresses(v), m.T(0xdca0)); a.sym = v; return a;
                    }
                    at += address; break;
                case 8: at += m.u32(r + 8); break; case 0x10: at += n; break; default: at += address; break;
            }
        }
        return none;
    }
}

/// <summary>the compiler makes no code for this function: every chain of passes ends here</summary>
public sealed class NoCode : Exception;

/// <summary>MscGlobalCtorOpt 100f3900: a function that only fills variables of the file before `main` (`??__E..`). What it stores as a constant into a variable of the file becomes the variable's first contents, and the
/// instruction goes. Left for the part that writes the object file (22): the section of the variable, the order of what is written, the list of such functions. `gone`: nothing is left, no code is made</summary>
public static class MscGlobalCtorOpt {
    public const long at = 0x100f3900;
    /// <summary>MscInitializerOptsAreAllowed 1004eeb0</summary>
    internal static bool allowed(Mem m) { long f = m.u32(m.func); return m.glob(0x103e5f30) != 0 && (m.u8(f + 0x8d) & 8) != 0 && (m.u32(f + 0x5c) & 0x400000) == 0 && (m.u8(m.T(0x850) + 0x398) & 1) == 0; }
    static long before(Mem m) => m.T(0xf5f0);
    /// <summary>GoptTrackInitializerReferenced 1016a340, MscInterferesWithInitializers 1016a400: a variable of the file that is read here and that no earlier function of this kind can have changed</summary>
    internal static void track(Mem m, Tu a) {
        var s = a.kind is 5 or 6 ? a.@base.sym : a.sym; if (s.cls is not (7 or 8) || (m.u32(m.u32(m.func) + 0x5c) & 0x400000) != 0) return; long f = m.u32(s.@base.p + 4), fl = m.u32(f + 0x20), kind = m.u32(f + 0x3b) >> 5 & 0xf;
        if ((fl & 0x4000) == 0 && (fl & 0x2000) != 0 || kind is not (1 or 4) || (fl & 0x1000000) != 0 || m.has(m.T(0xde7c), s.id)) return; if (before(m) != 0 && m.tu(before(m)).dsts().Any(d => d.meets(a))) { m.hit("initializer: an earlier one may change it"); return; }
        m.hit("initializer: a variable that is read"); m.put(m.T(0xde7c), s.id);
    }
    /// <summary>new_init 101159e0; the lists' free records are not used again here</summary>
    static long fresh(Mem m, long kind) { long r = m.alloc(0x20); m.w32(r, kind); return r; }
    static long data(Mem m, long size, long count, long kind) { long r = fresh(m, 1); m.w32(r + 0x1a, count); m.w16(r + 0xc, size); m.w32(r + 8, kind); return r; }
    static long zeros(Mem m, long n) => data(m, 1, n, 2);
    /// <summary>MscDoInitIl 100f2430: the records for a value; `link` is the field that has to point to them, the field behind the last one comes back</summary>
    static long records(Mem m, long link, Tu v, long size, long count) {
        if (size * count == 0) return link; long r;
        if (v.kind == 7) { r = data(m, size, count, Moves.kind(v.type)); m.w64(r + 0xe, v.val); }
        else if (v.kind == 8) { r = data(m, size, count, Moves.kind(v.type)); if (v.size == 4) m.w32(r + 0xe, unchecked((uint)BitConverter.SingleToInt32Bits((float)Num.real(v)))); else m.w64(r + 0xe, m.i64(v.p + 0x24)); }
        else if (v.kind is 3 or 4) { long f = v.kind == 4 ? m.u32(v.p + 0x24) : m.u32(v.sym.@base.p + 4); r = fresh(m, 2); m.w32(r + 0xc, v.kind == 4 ? 0 : unchecked((uint)v.sym.off)); m.w8(r + 0x10, size); m.w32(r + 8, m.u32(f + 0x28)); }
        else {
            long f = m.u32(v.sym.p + 4);
            if ((m.u32(f + 0x20) & 0x480) != 0) { for (long q = m.u32(m.u32(f + 0x37) + 4); q != 0; q = m.u32(q + 4)) { r = m.alloc(0x20); for (int i = 0; i < 0x1e; i += 2) m.w16(r + i, m.u16(q + i)); m.w32(r + 4, 0); m.w32(link, r); link = r + 4; } return link; }
            r = data(m, size, count, 6); m.w32(r + 0xe, m.alloc(size));
        }
        m.w32(link, r); return r + 4;
    }
    static long length(Mem m, long r) => m.u32(r) switch { 1 => m.u16(r + 0xc) * m.i32(r + 0x1a), 8 => m.i32(r + 8), _ => unchecked((sbyte)m.u8(r + 0x10)) };
    /// <summary>the value put into the list of a variable that has contents already; no: it does not fit</summary>
    static bool put(Mem m, long g, long off, Tu v, long size, long count) {
        long head = m.u32(g + 0x37), first = head + 4, link = first, start = m.i32(head + 0xc), end = start, all = size * count, prior = 0;
        for (long r = m.u32(link); r != 0 && end <= off; r = m.u32(link)) { end += length(m, r); prior = link; link = r + 4; }
        void fill(ref long at, long n) { if (n <= 0) return; long z = zeros(m, n); m.w32(at, z); at = z + 4; }
        if (link == first) { long gap = start - all - off; if (gap < 0) return false; long rest = m.u32(first), t = records(m, first, v, size, count); fill(ref t, gap); m.w32(t, rest); m.w32(head + 0xc, unchecked((uint)off)); m.hit("initializer: in front of the contents"); return true; }
        if (end <= off) { long rest = m.u32(link); fill(ref link, off - end); m.w32(records(m, link, v, size, count), rest); m.hit("initializer: behind the contents"); return true; }
        long old = m.u32(prior), kind = m.u32(old); if (kind is not (1 or 8)) return false; long n = length(m, old);
        if (end < off + all || kind == 1 && m.u32(old + 0xe) != 0 && n != v.size) return false; end -= n; fill(ref prior, off - end);
        long tail = records(m, prior, v, size, count), left = n - all - off + end; if (left > 0) { if (kind == 1) { m.w32(old + 0x1a, left); m.w16(old + 0xc, 1); } else m.w32(old + 8, left); m.w32(tail, old); } else m.w32(tail, m.u32(old + 4)); m.hit("initializer: inside the contents"); return true;
    }
    /// <summary>nothing is left of the function</summary>
    internal static bool gone(Mem m) {
        long me = m.u32(m.func), left = 0; var L = m.blocks().ToList(); var end = L[^1]; var b = L[0]; Tu next; bool global(Sy s) => s.cls is 7 or 8;
        for (var x = m.first.next; x != m.last; x = next) {
            next = x.next; if (x.kind == 0x19) { b = new(m, m.u32(x.p + 0x28)); continue; } if (!x.instr) continue; left++; bool fill = x.kind == 0x12 && m.u16(x.p + 0x48) == 0xad; if (x.op is not (0x510 or 0x525) && !fill) continue;
            Tu to, v, from; long size, count;
            if (fill) { to = x.src.sym.def.src; if (to.kind != 3) continue; v = x.src.next.sym.def.src; var n = x.src.next.next.sym.def; from = n.prev; if (n.src.kind != 7) continue; size = 1; count = unchecked((int)n.src.val); }
            else { to = x.dst; v = x.src; size = to.size; count = 1; if (to.kind != 2 || m.T(0x123f4) != 0 && v.kind == 4) continue; from = x.prev; }
            if (v.kind is not (7 or 8 or 3 or 4 or 2) || v.kind is 3 or 4 && size != 8 || !global(to.sym)) continue; long g = m.u32(to.sym.@base.p + 4), fl = m.u32(g + 0x20), of = 0;
            if ((fl & 0x200) != 0 && (m.u8(m.u32(g + 0xc) + 0x4c) == 3 || (m.u8(m.u32(g + 0xc) + 0x52) & 0x80) != 0) || (fl & 0x20000000) != 0 || (fl & 0x800) != 0 && (fl & 0x480) == 0 || (m.u8(g + 0x36) & 2) != 0) { m.hit("initializer: a variable in a section of its own"); continue; }
            if (v.kind == 3 && !global(v.sym)) continue;
            if (v.kind == 2) {
                of = m.u32(v.sym.@base.p + 4); if (v.sym.@base != v.sym || !global(v.sym) || (m.u32(of + 0x3b) >> 5 & 0xf) is 2 or 3) continue; bool constant = (m.u8(of + 0x3f) >> 1 & 7) == 4;
                if (!constant && ((m.u32(of + 0x20) & 0x4000) == 0 && (m.u32(of + 0x20) & 0x2000) != 0 || before(m) != 0 && m.tu(before(m)) is var c && (c.srcs().Any(o => o.meets(v)) || c.dsts().Any(o => o.meets(v))))) continue;
            }
            if (!end.under(b)) { m.hit("initializer: not on every way"); continue; }
            if (before(m) != 0 && (m.T(0xf5f4) == 0 || to.sym.@base.p != m.u32(m.T(0xf5f4) + 0xc)) && !MscConvertVolatileOps.movable(m, m.tu(before(m)), m.tu(before(m)), x) || !MscConvertVolatileOps.movable(m, m.first, from, x)) { m.hit("initializer: something in front of it"); continue; }
            if ((fl & 0x480) == 0) {
                if (!(v.kind == 7 && v.val == 0) && !(v.kind == 2 && (m.u32(of + 0x20) & 0x480) == 0)) {
                    long r = fresh(m, 0); m.w32(r + 0x10, m.u32(g + 0x28)); m.w32(r + 0xc, unchecked((uint)to.sym.off)); records(m, r + 4, v, size, count); m.w32(g + 0x37, r); fl |= 0x80;                       // put_init 1011e160
                    if ((fl & 0x200) == 0 || (m.u8(m.u32(g + 0xc) + 0x52) & 0x80) != 0) { m.w8(g + 0x3f, m.u8(g + 0x3f) & 0xf5 | 4); m.w32(g + 0xc, m.glob(0x103e731c)); } if (m.u8(g + 0x34) == 1) fl &= ~0x4000L; m.w32(g + 0x20, fl); m.hit("initializer: first contents"); // SsrSegmap 10123a30, SsrRemoveFromDynamicInit 100f3350
                } else m.hit("initializer: a zero");
            } else if (!put(m, g, to.sym.off, v, size, count)) { m.hit("initializer: does not fit into the contents"); continue; }
            left -= x.op == 0x510 || x.op == 0x525 ? 1 : 4; if (!x.dst.no) x.dropDst(x.dst); m.useless(x);
        }
        if (left != 0) return false; m.w8(me + 0x8d, m.u8(me + 0x8d) & ~8); m.hit("initializer: no code is left"); return true;
    }
    public static void run(Mem m) { m.answer = gone(m) ? 1 : 0; }
    /// <summary>the contents of every variable of the file the function knows</summary>
    public static IEnumerable<string> check(Mem a, Mem b) {
        string list(Mem m, long g) {
            var o = new List<string> { $"{m.u32(g + 0x20) & 0x480:x} {m.u8(g + 0x3f):x} {m.u32(g + 0xc):x}" }; if ((m.u32(g + 0x20) & 0x480) == 0) return o[0]; long r = m.u32(g + 0x37); if (r != 0) o.Add($"at {m.i32(r + 0xc)} key {m.u32(r + 0x10):x}");
            for (r = r == 0 ? 0 : m.u32(r + 4); r != 0; r = m.u32(r + 4)) o.Add(m.u32(r) switch { 1 => $"{m.u32(r + 8)}:{m.u16(r + 0xc)}*{m.i32(r + 0x1a)}={(m.u32(r + 8) == 6 ? string.Concat(Enumerable.Range(0, (int)m.u16(r + 0xc)).Select(i => m.u8(m.u32(r + 0xe) + i).ToString("x2"))) : m.i64(r + 0xe).ToString("x"))}", 2 => $"address {m.u32(r + 8):x}+{m.i32(r + 0xc)}:{m.u8(r + 0x10)}", 8 => $"hole {m.i32(r + 8)}", var k => $"kind {k}" }); return string.Join(" ", o);
        }
        foreach (long g in b.symbols().Where(v => v.cls is 7 or 8).Select(v => b.u32(v.p + 4)).Where(g => g != 0).Distinct()) if (list(a, g) != list(b, g)) yield return $"{b.text(b.u32(g + 4), 40)}: model {list(a, g)}, real {list(b, g)}";
        if (a.answer != b.answer) yield return $"nothing left: model {a.answer}, real {b.answer}";
    }
}
