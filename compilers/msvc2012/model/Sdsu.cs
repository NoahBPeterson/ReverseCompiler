namespace model;

/// <summary>GoptRebuildSdsu 1009b970: every temporary that is written, read once behind that in the same block and not needed any more afterwards is joined with its reader: it gets a definition link. The later passes see an expression
/// tree there and may fold it; a temporary without a link stays a value in a register of its own</summary>
public static class GoptRebuildSdsu {
    public static void run(Mem m) { m.w8(m.tls + 0xde62, 0); new DeadStores(m).everywhere(); new Sdsu(m).all(); m.w8(m.tls + 0xde61, 1); m.line = 0; }
    /// <summary>besides the list: the four sets of every block, the mark "not needed any more" of every operand, the notes and marks of the symbols</summary>
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) foreach (long at in new[] { 0x2cL, 0x30, 0x3c, 0x40 }) { var (S, R) = (a.members(a.u32(x.p + at)).ToList(), b.members(b.u32(y.p + at)).ToList()); if (!S.SequenceEqual(R)) yield return $"block {x.id} +{at:x}: only model {Global.names(a, S.Except(R))}, only real {Global.names(b, R.Except(S))}"; }
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) foreach (var (s, t) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (s.leaf && (s.fl & 0xffff) != (t.fl & 0xffff)) yield return $"flags of {s} in {x.op:x} line {x.line}: model {s.fl & 0xffff:x}, real {t.fl & 0xffff:x}";
        foreach (var (s, t) in a.symbols().Zip(b.symbols())) if (s.cls != 0x10) { if (a.u16(s.p + 0x38) != b.u16(t.p + 0x38)) yield return $"marks of {s.id}: model {a.u16(s.p + 0x38):x}, real {b.u16(t.p + 0x38):x}"; if ((a.u16(s.p + 0x3a) & 0x200) != (b.u16(t.p + 0x3a) & 0x200)) yield return $"made here, {s.id}: real {b.u16(t.p + 0x3a):x}"; if (a.u32(s.p + 0x5c) != 0 != (b.u32(t.p + 0x5c) != 0)) yield return $"note of {s.id}"; }
        foreach (long f in new[] { 0xde61L, 0xde62 }) if (a.u8(a.tls + f) != b.u8(b.tls + f)) yield return $"T+{f:x}: real {b.u8(b.tls + f)}";
    }
}

public sealed class Sdsu(Mem m) {
    const long LAST = 0x4000, NEVER = 4, HERE = 0x200, ASM = 0x555, COPY = 0x510;
    HashSet<long> live = new(), below = new();
    static bool named(Tu a) => a.kind is 1 or 2;
    static IEnumerable<Sy> parts(Sy v) { for (var x = v.@base; !x.no; x = x.part) yield return x; }
    static bool holds(Sy a, Sy b) => a.off <= b.off && b.off + b.size <= a.off + a.size;
    static bool overlap(Sy a, Sy b) => a == b || a.off < b.off + b.size && b.off < a.off + a.size;
    bool alive(Sy v) => v.def.no ? live.Contains(v.id) : m.u8(v.p + 0x38) != 0;
    /// <summary>the one reader below that is known, and the operand</summary>
    void note(Sy v, long x, long a) { m.w32(v.p + 0x5c, x); m.w32(v.p + 0x60, a); }

    /// <summary>GdfBuildSdsu 100db9a0: the blocks from the last to the first, each from its end to its start. "Read below" begins empty in every block, so a link never leaves its block</summary>
    public void all() {
        foreach (var s in m.symbols()) if (s.cls != 0x10) { note(s, 0, 0); m.w16(s.p + 0x3a, m.u16(s.p + 0x3a) & ~(long)HERE); m.w16(s.p + 0x38, 0); }
        m.w8(m.tls + 0xdd84, 0);
        foreach (var b in m.blocks().Reverse().ToList()) {
            live = new(m.members(m.u32(b.p + 0x30))); below = new(); var x = b.end.prev;
            while (x != b.first) { var p = x.prev; if (x.instr && x.op != ASM) step(x); x = p; }
        }
        again();
    }
    /// <summary>GdfInstrSdsu 100dbb80</summary>
    void step(Tu x) {
        join(x);
        foreach (var d in x.dsts()) if (named(d)) {
                var v = d.sym; d.fl &= ~LAST; if (!alive(v)) d.fl |= LAST;
                foreach (var y in parts(v)) if (holds(v, y)) { if (v.def.no) live.Remove(y.id); else m.w16(y.p + 0x38, 0x100); }
                note(v, 0, 0);
            }
        foreach (var a in x.srcs()) {
            if (a.kind == 6) aliased(a.aset); else if (a.kind == 0xb) aliased(m.u32(a.p + 0x24)); if (!named(a)) continue;
            var v = a.sym; a.fl &= ~LAST; below.Add(v.id); if (alive(v)) note(v, 0, 0); else { note(v, x.p, a.p); a.fl |= LAST; }
            if (v.def.no) live.Add(v.id); else { m.w8(v.p + 0x38, 1); foreach (var y in parts(v)) if (overlap(y, v)) m.w8(y.p + 0x39, 0); }
        }
    }
    /// <summary>GdfSetAliasSymsLive 1016e980: a read through an alias set reads every variable that may be in it</summary>
    void aliased(long set) { foreach (var v in m.inside(set)) if (!alive(v)) live.Add(v.id); }

    /// <summary>the first target only: a temporary of which exactly one part is needed below, that part is read once in the block, and nothing on the way to the reader is in the way. Written and read twice over, each value gets a link of its own</summary>
    void join(Tu x) {
        var d = x.dst; if (d.no || !named(d)) return; var v = d.sym; if (v.cls != 3 || !v.def.no || (v.bb & NEVER) != 0) return; Sy one = m.sy(0);
        foreach (var y in parts(v)) if (live.Contains(y.id)) { if (!one.no) { m.hit("a two parts are needed"); return; } if (!below.Contains(y.id)) { m.hit("a needed in another block"); return; } if (m.u32(y.p + 0x5c) == 0) { m.hit("a read twice"); return; } one = y; }
        if (one.no) { m.hit("a not needed"); return; } var u = m.tu(m.u32(one.p + 0x5c)); var by = m.tu(m.u32(one.p + 0x60));
        if (!MscConvertVolatileOps.movable(m, x.next, u.prev, x)) { m.hit("a something in the way"); return; } if (!suits(d.type, one.type)) { m.hit("a types"); return; }
        foreach (var y in parts(v)) if (holds(v, y)) live.Remove(y.id); note(one, 0, 0); below.Remove(one.id); m.hit(one == v ? "a joined" : "a joined, a part is read");
        var t = m.temp(d.type); var n = m.reg(d.type, t); m.w32(n.p + 0x28, t.p); x.replaceDst(d, n); t.def = x; m.w8(t.p + 0x38, 1); m.w16(t.p + 0x3a, m.u16(t.p + 0x3a) | HERE);
        long type = by.type; var r = m.copy(n); m.w32(r.p + 0x28, t.p); r = u.replace(by, r); r.type = type; if (type != t.type) { m.hit("a another type is read"); r.sym = m.part(t, one.off - one.@base.off, type, type & 0xfff); } r.fl |= LAST;
    }
    /// <summary>SduTypesCompatible 100db850: whole numbers and addresses of any size with each other and with objects, small vectors with each other, everything else only with its own class</summary>
    bool suits(long a, long b) {
        long A = a >> 12 & 0x1f, B = b >> 12 & 0x1f; if (A == B) return true; bool whole(long k) => k is >= 1 and <= 4; if (whole(A)) { if (whole(B) || B is 6 or 7) return true; } else if (whole(B) && A is 6 or 7) return true;
        bool vector(long t, long k) => t == m.glob(0x103f3370) || t == m.glob(0x103f3374) || t == m.glob(0x103f3378) || k is >= 0xc and <= 0xe && (t & 0xfff) <= 0x10; return vector(a, A) && vector(b, B);
    }

    // ---------------------------------------------------------------- the second look
    /// <summary>GdfSDSUInterf 1016c1c0: a link made for an operand pulls more into the tree above it. Where something between a value and its reader writes what any part of the value's tree reads, the link is broken again</summary>
    void again() { foreach (var x in m.list().ToList()) if (x.instr && x.op != ASM && !x.dst.no && named(x.dst) && !x.dst.sym.def.no && (m.u16(x.dst.sym.p + 0x3a) & HERE) != 0 && torn(x)) { m.hit("b broken again"); plain(x, user(x)); } }
    /// <summary>ChangeSDSUtoSDMU 1016c6a0</summary>
    void plain(Tu x, Tu by) { foreach (var a in new[] { x.dst, by }) if (a.kind != 2) { a.kind = 2; a.op = 0x4fc; } m.defines(x.dst.sym, m.tu(0)); }
    Tu user(Tu x) { x.user(out var by); return by; }
    /// <summary>GdfSDSUInterfInstr 1016c230</summary>
    bool torn(Tu x) {
        var u = x.user(out var by);
        if ((by.fl & 0x80) == 0 && (u.no || u.kind is 0xd or 0xe or 0xf or >= 0x11 and <= 0x14 || u.op == COPY && u.cls is 6 or 7)) { m.hit("b a reader that is not asked"); return false; }
        if (x.kind == 0x12 && m.u16(x.p + 0x48) is 0xba5 or 0xba6 || x.next == u) return false; return written(x, x, u);
    }
    /// <summary>GdfSDSUInterfHelper 1016c350, ItfDefInRange 1016c3c0</summary>
    bool written(Tu x, Tu from, Tu to) {
        foreach (var a in x.srcs()) {
            if (a.kind is 7 or 8) continue; if (named(a) && !a.sym.def.no) { if (written(a.sym.def, from, to)) return true; continue; }
            for (var y = from.next; y != to; y = y.next) if (y.instr) foreach (var d in y.dsts()) if (d.meets(a)) return true;
        }
        return false;
    }
}
