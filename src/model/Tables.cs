using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>
/// The tables next to the code: unwind data and function entries (UWCreateUnwindInfo 101139a0), the handler data of `__try`
/// (RgnMdEmitSehXdata 1019a620) and of C++ exceptions (RgnMdEmitCppFuncInfoStruct 10115390).
/// They are written down as text, one line for each function entry: where the code begins and ends, then the unwind data; a
/// reference to another table is followed and put into brackets. Places in the code are "f0+1c": f0 the function, f1 .. its handlers.
/// </summary>
public sealed class Tables {
    /// <summary>an instruction as the tables see it (UWSetRunningCodeSize 10114940): the distance behind it, its state, the bytes of nops behind it</summary>
    sealed class Spot { public Tu x = null!; public long behind, state, more, length, f; }
    /// <summary>one step of the prologue for the unwinder: distance behind the instruction, number, info, more 16 bit words</summary>
    sealed record Code(long offset, int op, long info, params long[] more) { public int slots => 1 + more.Length; }
    /// <summary>a stretch of code with unwind data of its own</summary>
    sealed class Piece {
        public Piece? up; public List<Piece> kids = []; public List<Code> codes = []; public int slots; public long start = -1, end = -1, mask, prologue, handler, words; public long reg, off; public bool allocated, seh, cpp, gone; public List<Tu> early = [];
        public Code[] added = [];
    }

    readonly Mem m; readonly long root; readonly List<Spot> spots = []; readonly Dictionary<long, int> index = []; readonly Dictionary<long, Code> saved = []; readonly Dictionary<long, (int at, Tu x)> body = []; readonly List<(long state, long region)> states = [];
    readonly List<long> F; readonly Dictionary<long, List<Piece>> pieces = []; readonly Dictionary<long, List<(int first, int last, long region)>> guarded = [];
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mem, List<string>> kept = [];

    Tables(Mem m) { this.m = m; root = m.func; F = Rgn.functions(m).ToList(); }
    public static void build(Mem m) {
        var t = new Tables(m); t.places(); t.states.AddRange(table(m, m.u32(t.root + 0x2c) + 0x28)); foreach (long f in t.F) m.on(f, () => t.information(f));
        if (m.u32(t.root + 0xac) != 0 && t.pieces[t.root].Count > 0) t.wrapped(); kept.AddOrUpdate(m, t.lines());
    }

    // ---- places -----------------------------------------------------------------------------------------------------------------------

    static Tu next(Tu x) { do x = x.next; while (!x.no && !x.instr); return x; }
    static Tu prev(Tu x) { do x = x.prev; while (!x.no && !x.instr); return x; }
    int spot(Tu x) => x.no || !index.TryGetValue(x.p, out int i) ? -1 : i;
    void places() {
        foreach (long f in F) m.on(f, () => {
            long off = 0, start = m.i32(m.u32(f) + 0x18);
            foreach (var x in m.list()) {
                long n = m.u8(x.p + 0x24);
                if (x.instr) {
                    if (x.op == 0x54e) index[x.p] = spots.Count - 1;
                    else if (x.op == 0x16a && spots.Count > 0) { off += n; index[x.p] = spots.Count - 1; spots[^1].more += n; }
                    else { off += n; index[x.p] = spots.Count; spots.Add(new() { x = x, behind = off, state = m.i32(x.p + 0x2c), length = n, f = f }); }
                } else if (x.op == 0x59f) throw new NotImplementedException("unwind data of code in several sections");
                else if (x.op == 0x590) off = m.i32(m.u32(x.p + 0x2c) + 0x18) - start;
            }
        });
    }
    string before(int i) => $"f{F.IndexOf(spots[i].f)}+{spots[i].behind - spots[i].length:x}";
    string behind(int i) => $"f{F.IndexOf(spots[i].f)}+{spots[i].behind + (spots[i].more & 0xf):x}";

    // ---- which handler -----------------------------------------------------------------------------------------------------------------

    /// <summary>RgnBuildStateTable 10182ac0, run by RgnMdPadEh for the function itself: every state with the region of its `try` or of its destructor's function (region +0x28 count, +0x2c entries)</summary>
    internal static void stateTable(Mem m) {
        long own = m.u32(m.func + 0x2c), count = m.T(0xdb2c), at = m.alloc(Math.Max(8, count * 8)); m.w32(own + 0x28, count); m.w32(own + 0x2c, at);
        for (long i = 0; i < count; i++) {
            long e = m.T((int)(0xdb50 + i % 0x20 * 4)); while (e != 0 && m.u32(e + 0x14) != i) e = m.u32(e); if (e == 0) throw new NotImplementedException("a state without a record"); long fl = m.u32(e + 0x10), r = 0;
            if ((fl & 0x400) != 0) m.hit("tables: a dead state"); else if ((fl & 0xff) == 6) { if (m.u32(e + 0x1c) != 0) r = m.u32(m.u32(m.u32(e + 0x1c) + 0x28) + 0x1c); } else r = Rgn.regions(m).FirstOrDefault(q => Rgn.kind(m, q) == 7 && m.u32(q + 0x20) == m.u32(e + 0x20));
            m.w32(at + i * 8, m.i32(e + 0x18)); m.w32(at + i * 8 + 4, r);
        }
    }
    static IEnumerable<(long state, long region)> table(Mem m, long at) { long n = m.u32(at), e = m.u32(at + 4); for (long i = 0; i < n; i++) yield return (m.i32(e + i * 8), m.u32(e + i * 8 + 4)); }
    /// <summary>RgnMdFindChildFlags: 1 a filter or a catch below, 2 something to run while unwinding</summary>
    long flags(long r, long fl) {
        long k = Rgn.kind(m, r); if (k == 8) return 3;
        foreach (long c in Rgn.children(m, r)) { long kc = Rgn.kind(m, c), h = m.u32(c + 0x24); if (kc == 3 && h is 2 or 0 ) fl |= 2; if (kc == 3 && h is 1 or 2 ) fl |= 1; if (fl != 3 && kc is not (5 or 6 or 7 or 8)) fl = flags(c, fl); }
        if ((fl & 2) == 0 && (k == 2 ? table(m, r + 0x28) : k is 5 or 6 or 7 ? table(m, r + 0x4c) : []).Any(s => s.region != 0 && Rgn.kind(m, s.region) == 7)) { m.hit("tables: only destructors"); fl |= 2; }
        return fl;
    }
    /// <summary>RgnMdDetermineEHType 101147c0</summary>
    (bool seh, bool cpp) type(long f, long fl) {
        if (fl == 0 && (m.u32(f + 0xe4) & 0x80000) == 0 && F.Count == 1) return (false, false); bool seh = false, cpp = false;
        for (long r = m.u32(f + 0x2c); r != 0 && !cpp && !seh; r = m.u32(r + 0x10)) switch (Rgn.kind(m, r)) {
            case 2: cpp = (m.u32(f + 0xe4) & 0xa00000) != 0; seh = (m.u32(f + 0xe4) >> 26 & 1) != 0; break;
            case 3: seh = m.u32(r + 0x24) is 0 or 1; cpp = m.u32(r + 0x24) == 2; break;
        }
        return (seh, cpp);
    }
    /// <summary>RgnMdFindSEHBoundaries: first and last instruction of every guarded stretch</summary>
    List<(int, int, long)> boundaries(long f) {
        foreach (long r in Rgn.regions(m).ToList()) if (Rgn.kind(m, r) == 4) body.Remove(r); var L = new List<(int, int, long)>(); var open = new Dictionary<long, Tu>();
        Rgn.walk(m, (t, r) => { if (!t.instr) t = next(t); if (Rgn.kind(m, r) == 3) open[r] = t; else if (Rgn.kind(m, r) == 4 && !body.ContainsKey(r) && spot(t) >= 0) body[r] = (spot(t), t); },
            (t, r) => { if (Rgn.kind(m, r) == 3) L.Add((spot(open.TryGetValue(r, out var o) ? o : m.tu(0)), spot(prev(t)), r)); }, true, (m.u32(f + 0xe4) & 0x80000) != 0, false);
        return L;
    }

    // ---- the prologue ------------------------------------------------------------------------------------------------------------------

    /// <summary>UWBuildUnwindInfo 10113c50</summary>
    void information(long f) {
        long fl = flags(m.u32(f + 0x2c), 0); var (seh, cpp) = type(f, fl); var p = new Piece { seh = seh, cpp = cpp && !seh }; if (seh) { var L = guarded[f] = boundaries(f); p.words = L.Count > 0 ? L.Count * 4 + 2 : 0; if (L.Count == 0) { m.hit("tables: no guarded stretch"); fl = 0; } } else p.words = cpp ? 2 : 0;
        p.handler = fl; prologue(f, p); p.start = spot(next(m.first)); p.end = spots.FindLastIndex(s => s.f == f); pieces[f] = p.words == 0 && p.slots == 0 && m.u8(f + 0xa2) == 0 ? [] : [p];
    }
    /// <summary>UWBuildUnwindCodes 10113e90</summary>
    void prologue(long f, Piece p) {
        long off = 0, last = 0; bool early = false; var x = m.first.next;
        for (; !x.no && x.op != 0x595; x = x.next) {
            if (x.op == 0x59f) throw new NotImplementedException("unwind data of code in several sections"); if (!x.instr || x.op is 0 or >= 0x4f5) continue; long n = m.u8(x.p + 0x24); off += n;
            if (x.op is 0x7e or 0x141 && x.srcs().FirstOrDefault() is { kind: 1 } s && !s.phys.no && s.phys.cls == 1 && (m.u32(f + 0xac) & Saved.bit(m, s.phys.id)) != 0) { m.hit("tables: a wrapped save in the prologue"); waiting(f, p, off - n); early = true; } else { step(f, x, p, off, false); if (!early) last = off; }
        }
        waiting(f, p, off); if (!x.no && p.slots > 0) p.prologue = last & 0xff; else { p.prologue = 0; p.slots = 0; }
    }
    void waiting(long f, Piece p, long off) { foreach (var x in p.early.ToList()) step(f, x, p, off, true); p.early.Clear(); }
    static void add(Piece p, Code c) { p.codes.Insert(0, c); p.slots += c.slots; }
    static bool register(Tu o) => o.kind == 1 && !o.phys.no && o.phys.cls == 1;
    long coded(Tu o) => m.u32(o.phys.p + 0x2c);
    /// <summary>UWInsertUnwindOpcode 10113ff0: what one instruction of the prologue means for the unwinder</summary>
    bool step(long f, Tu x, Piece p, long off, bool early) {
        long frame = m.u32(m.u32(f + 0x7c) + 0x20), size = m.i32(f + 0x70), pushed = m.i32(f + 0xa8); off &= 0xff; var s = x.srcs().FirstOrDefault(); var d = x.dsts().FirstOrDefault();
        switch (x.op) {
            case 0x29e: {
                if (s is null || !register(s) || s.phys.id != 5 || p.allocated) break; p.allocated = true; var o = s.next; if (o.kind != 7) { m.hit("tables: the size of the frame in a register"); var y = x.prev; while (!y.no && !(y.op == 0x13b && y.dst.kind == 1 && y.dst.phys.@base.id == 1)) y = y.prev; o = y.src; }
                long n = o.val; add(p, n <= 0x80 ? new(off, 2, (n - 8) / 8 & 0xf) : n < 0x80000 ? new(off, 1, 0, n / 8 & 0xffff) : new(off, 1, 1, n & 0xffff, n >> 16 & 0xffff)); waiting(f, p, off); return true;
            }
            case 0x13b: if (d is null || s is null || !register(d) || !register(s) || s.phys.id != 5 || d.phys.id != frame) break; m.hit("tables: rsp is the frame"); add(p, new(off, 3, 0)); p.off = 0; p.reg = coded(d) & 0xf; return true;
            case 0x114: {
                if (d is null || s is null || !register(d) || d.phys.id != frame || !register(s.@base) || s.@base.phys.id is not (5 or 1 or 0xb or 0xc)) break; long n = m.i32(s.p + 0x38); if (s.@base.phys.id != 5) n += pushed + size; n /= 16;
                add(p, new(off, 3, n & 0xf)); p.off = n & 0xf; p.reg = frame - 1 & 0xf; return true;
            }
            case 0x81: if (s is null || !register(s) || (Saved.attribute(m, s.phys.id) & 1) == 0) break; add(p, new(off, 0, coded(s) & 0xf)); return true;
            case 0x1fe: add(p, new(off, 2, 0)); return true;
            case 0x7e: case 0x141: {
                bool wide = x.op == 0x141; if (s is null || d is null || !register(s) || (Saved.attribute(m, s.phys.id) & 1) == 0 || d.kind != 6 || !register(d.@base)) break; long b = d.@base.phys.id, n = m.i32(d.p + 0x38); if (b != frame && b is not (1 or 5 or 0xb or 0xc)) break;
                if (b is 1 or 0xb or 0xc) { n += pushed + size; if (!wide && !p.allocated && (size != 0 || pushed != 0) && !early) { p.early.Add(x); break; } }
                else if (b == 5) { if (wide) { if (!p.allocated) n += size; } else if (early) n += pushed + size; else if (!p.allocated && (size != 0 || pushed != 0)) { p.early.Add(x); break; } }
                else n += p.off * 16;
                var c = wide ? n < 0x100000 ? new Code(off, 8, coded(s) & 0xf, n / 16 & 0xffff) : new Code(off, 9, coded(s) & 0xf, n & 0xffff, n >> 16 & 0xffff) : n < 0x80000 ? new Code(off, 4, coded(s) & 0xf, n / 8 & 0xffff) : new Code(off, 5, coded(s) & 0xf, n & 0xffff, n >> 16 & 0xffff);
                add(p, c); if ((m.u32(f + 0xe4) & 0x80000) == 0) saved.TryAdd(Saved.bit(m, s.phys.id), c with { offset = 0 }); return true;
            }
        }
        return false;
    }

    // ---- registers saved inside the function -------------------------------------------------------------------------------------------

    /// <summary>UWHandleShrinkWrapping 10190860: a stretch in which more registers are saved is a piece of its own below the one around it</summary>
    void wrapped() {
        m.hit("tables: registers saved inside the function"); FlowGraph.minimal(m); var B = m.blocks().ToList(); long wrap = m.u32(root + 0xac); var top = pieces[root][0]; var made = new Dictionary<long, long>(); var killed = new Dictionary<long, long>(); var entry = new Dictionary<long, long>(); var exit = new Dictionary<long, long>();
        // UWCalcLocalLiveRegs 10190920
        foreach (var b in B) {
            made[b.p] = killed[b.p] = entry[b.p] = exit[b.p] = 0;
            for (var x = b.first.next; !x.no && x != b.end && x.op != 0x597; x = x.next) {
                if (x.op is not (0x7e or 0x141)) continue; bool save = x.src.kind == 1; var o = save ? x.src : x.dst; long bit = Saved.bit(m, o.phys.id); if ((wrap & bit) == 0) continue;
                if (save) { made[b.p] |= bit; step(root, x, new() { allocated = true, off = top.off }, 0, false); } else killed[b.p] |= bit;
            }
        }
        // UWPropagateLiveRegs: which registers are saved at the start and at the end of a block
        foreach (var b in B) if (b.end.prev.op == 0x54e) foreach (var e in b.to().Take(1).ToList()) m.cut(b, e.to);
        for (bool again = true; again;) { again = false; foreach (var b in B) { long i = b.from().Aggregate(0L, (a, e) => a | exit[e.from.p]), o = (made[b.p] | i) & ~killed[b.p]; if (o != exit[b.p] || i != entry[b.p]) { again = true; exit[b.p] = o; entry[b.p] = i; } } }
        // UWGenerateChainedInfoTree 100481f0
        Piece? now = top; foreach (var b in B) {
            var t = b.first; if (!t.instr) { do t = t.next; while (!t.no && !t.instr && t.kind != 0x19); if (t.no || t.kind == 0x19) continue; } if (t.op == 0x54e || t.op == 0x16a && spot(t) != 0) continue; if (now is null) throw new NotImplementedException("a block behind the last piece");
            if (entry[b.p] != now.mask) now = different(b, now, entry[b.p]); if (made[b.p] != 0) now = save(b, now, made[b.p], entry[b.p]); if (killed[b.p] != 0) now = restore(b, now, exit[b.p]);
        }
        if (now is not null) now.end = spot(prev(B[^1].end)); empty(pieces[root]); collapse(pieces[root]);
    }
    /// <summary>UWGetTerminatingFuncLoc 10198630: calls and nops do not end a piece</summary>
    int ending(Tu x) { if (!x.instr) x = prev(x); while (x.op == 0x54e || x.op == 0x16a && spot(x) != 0 || x.kind == 0xe) x = prev(x); return spot(x); }
    bool goesOn(int at) { var x = next(spots[at].x); if (!x.no && x.op == 0x54e) x = next(x); return !x.no; }
    static Piece parent(Piece? p, long mask) { while ((p!.mask | mask) != mask) p = p.up; return p; }
    /// <summary>UWCreateNewWrapRegion</summary>
    static Piece piece(Piece up, long start, long mask, bool reuse) {
        if (up.start < 0 && reuse) { up.allocated = true; up.start = start; up.mask = mask; return up; }
        var p = new Piece { mask = mask, start = start, up = up, allocated = true }; up.kids.Insert(0, p); return p;
    }
    /// <summary>UWCreateWrapRegionDelta: a piece that begins with registers already saved repeats their steps at distance 0</summary>
    Piece repeated(Piece up, long added, long start, long mask) {
        m.hit("tables: a piece with registers saved before"); var p = piece(up, start, mask | added, false);
        for (long r = 1; r <= 0x9f; r = r == 16 ? 0x90 : r + 1) if ((Saved.attribute(m, r) & 3) == 1 && (added & Saved.bit(m, r)) != 0) { if (saved.TryGetValue(Saved.bit(m, r), out var c)) add(p, c); else throw new NotImplementedException("a wrapped register without a save"); }
        return p;
    }
    /// <summary>UWShrinkWrapLiveDiff</summary>
    Piece different(Bl b, Piece p, long live) {
        int end = ending(prev(b.first)); p.end = end; if (p.up is not null) p = parent(p.up, live); m.hit("tables: other registers saved at a block"); return p.mask != live ? repeated(p, ~p.mask & live, end + 1, live) : piece(p, end + 1, live, true);
    }
    /// <summary>UWShrinkWrapSave 10198670</summary>
    Piece save(Bl b, Piece p, long rest, long live) {
        var t = b.first; do {
            do t = t.next; while (t.op is not (0x7e or 0x141)); if (t.src.kind != 1) continue; long bit = Saved.bit(m, t.src.phys.id); if ((m.u32(root + 0xac) & bit) == 0) continue;
            rest &= ~bit; int at = spot(t); if (p.start == at) p.start = -1; else p.end = at - 1; live |= bit; p = piece(p, at, live, false); step(root, t, p, spots[at].length, false); p.prologue = spots[at].length;
        } while (rest != 0);
        return p;
    }
    /// <summary>UWShrinkWrapRestore 10198560</summary>
    Piece? restore(Bl b, Piece p, long mask) {
        int end = ending(b.end); p.end = end; if (p.up is not null) p = parent(p.up, mask); else if (p.mask != 0) p = pieces[root][0]; if (!goesOn(end)) return null;
        return p.mask != mask ? repeated(p, ~p.mask & mask, end + 1, mask) : piece(p, end + 1, mask, true);
    }
    /// <summary>UWHandleEmptyLinks 10190ba0</summary>
    void empty(List<Piece> L) {
        foreach (var p in L) { if (p.start > p.end || p.start < 0) { m.hit("tables: a piece without code"); foreach (var c in p.kids) { c.codes.AddRange(p.codes); c.slots += p.slots; } p.gone = true; } empty(p.kids); }
    }
    /// <summary>UWCollapseChains 10190a60: a piece whose only child follows directly is one with it</summary>
    void collapse(List<Piece> L) {
        foreach (var p in L) {
            if (p.kids.Count == 0) continue;
            if (p.start >= 0 && p.end >= 0 && p.kids.Count == 1 && !p.gone && p.kids[0] is var c && (p.mask | c.mask) == c.mask && p.end + 1 == c.start) {
                if (c.codes.Any(k => k.offset == 0)) continue; long by = spots[(int)c.start].behind - p_(p).behind - spots[(int)c.start].length + p_(p).length;
                if (c.prologue + by < 0xff) { m.hit("tables: two pieces become one"); c.start = p.start; c.up = p.up; c.codes = [.. c.codes.Select(k => k with { offset = k.offset + by & 0xff }), .. p.codes]; c.prologue = c.prologue + by & 0xff; c.slots += p.slots; p.gone = true; collapse(p.kids); continue; }
            }
            collapse(p.kids);
        }
        Spot p_(Piece p) => spots[(int)p.start];
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    static string n(long v) => (v & 0xffffffff).ToString("x");
    static Piece? alive(Piece? p) { while (p is not null && p.gone) p = p.up; return p; }
    /// <summary>UWEmitRecursiveUnwindInfo 1011d1c0</summary>
    List<string> lines() {
        var o = new List<string>(); foreach (long f in F) foreach (var top in pieces[f]) {
            var all = new List<Piece>(); void take(Piece p) { all.Add(p); foreach (var c in p.kids) take(c); } take(top); long frame = 0; foreach (var p in all.OrderBy(p => p.start).Where(p => !p.gone)) { if (alive(p.up) is not null) p.handler = 4; else if (p.up is not null) p.handler = 0; if ((p.reg | p.off << 4) != 0) frame = p.reg | p.off << 4; }
            foreach (var p in all.Where(p => !p.gone).OrderBy(p => p.start)) o.Add($"{before((int)p.start)} {behind((int)p.end)} {data(f, p, frame, top)}");
        }
        return o;
    }
    string data(long f, Piece p, long frame, Piece top) {
        long handler = p.handler; if (alive(p.up) is null && guard(f)) p.handler |= 3; var o = new List<string> { n(1 | p.handler << 3 | p.prologue << 8 | (long)p.slots << 16 | frame << 24) }; var w = p.codes.SelectMany(c => c.more.Prepend(c.offset | (long)c.op << 8 | c.info << 12)).ToList(); if ((w.Count & 1) != 0) w.Add(0); for (int i = 0; i < p.slots; i += 2) o.Add(n(w[i] | w[i + 1] << 16));
        if (alive(p.up) is { } u) o.AddRange([before((int)u.start), behind((int)u.end), $"[{data(f, u, frame, top)}]"]); else if (guard(f)) {
            // UWEmitGSHandlerChecks 1019a440: the check of the cookie stands in front of the other handler; where the cookie lies, with the kinds of handlers in the low bits
            m.hit("tables: the handler that checks the cookie"); o.Add(p.words == 0 ? "__GSHandlerCheck" : p.seh ? "__GSHandlerCheck_SEH " + structured(f) : $"__GSHandlerCheck_EH [{cpp()}]"); long fr = m.u32(f + 0x7c), reg = m.u32(fr + 0x20), own = m.i32(m.u32(f + 0x2c) + 0x38), v = m.i32(m.u32(f + 0x68) + 0x18);
            if (reg != 5 && fr == m.u32(f + 0x74) && ((m.u32(f + 0xe8) & 0x4000000) == 0 || reg != 6)) v += own; v |= handler & 3; if ((m.u8(f + 0x5c) & 1) != 0) { m.hit("tables: the cookie of an aligned frame"); o.Add(n(v | 4)); o.Add(n(own + m.i32(f + 0x4c))); o.Add(n(m.i32(f + 0x4c))); } else o.Add(n(v));
        } else if (p == top && p.words > 0) o.Add((p.seh ? "__C_specific_handler " + structured(f) : $"__CxxFrameHandler3 [{cpp()}]")); p.handler = handler; return string.Join(" ", o);
    }
    /// <summary>HasCookieCheck</summary>
    bool guard(long f) => (m.u8(m.T(0x850) + 0x396) & 1) != 0 && m.u32(f + 0x68) != 0;
    string function(long f, long off = 0) => $"f{F.IndexOf(f)}+{off:x}";
    /// <summary>RgnMdEmitSehXdata 1019a620</summary>
    string structured(long f) {
        var o = new List<string> { n(guarded[f].Count) }; foreach (var (a, z, r) in guarded[f]) {
            o.Add(before(a)); o.Add(behind(z)); long h = m.u32(r + 0x28); if (m.u32(r + 0x24) == 0) { o.Add(function(m.u32(h + 0x48))); o.Add(n(0)); continue; }
            long filter = m.u32(r + 0x2c); o.Add(filter != 0 ? function(m.u32(filter + 0x48)) : n(1)); if (body.TryGetValue(h, out var b)) o.Add(before(b.at)); else { m.hit("tables: a handler without a place"); var x = m.tu(m.u32(h + 8)); if (!x.instr) x = next(x); o.Add(before(spot(x))); }
        }
        return string.Join(" ", o);
    }
    /// <summary>where the variables of the function lie for a handler: distance from the frame register's place</summary>
    long bias { get { long r = m.u32(m.u32(root + 0x7c) + 0x20); return r == 5 || (m.u32(root + 0xe8) & 0x4000000) != 0 && r == 6 ? 0 : m.i32(m.u32(root + 0x2c) + 0x38); } }
    /// <summary>RgnMdEmitCppFuncInfoStruct 10115390: states, tries, code places with their states</summary>
    string cpp() {
        long own = m.u32(root + 0x2c); var o = new List<string> { n(0x19930522), n(states.Count) }; o.Add(states.Count == 0 ? n(0) : "[" + string.Join(" ", states.Select(s => n(s.state) + " " + (s.region != 0 && Rgn.kind(m, s.region) == 7 ? function(m.u32(s.region + 0x48)) : n(0)))) + "]");
        // RgnMdMakeTryBlockMap 1013b200 / RgnMdTrySortInvertedNesting 101ae570: the inner ones first, then by tryLow (+0x38)
        var T = states.Select(s => s.region).Where(r => r != 0 && Rgn.kind(m, r) == 3).ToList(); T.Sort((a, b) => a == b ? 0 : Rgn.within(m, a, b) ? -1 : Rgn.within(m, b, a) ? 1 : (int)(m.i32(a + 0x38) - m.i32(b + 0x38))); o.Add(n(T.Count)); o.Add(T.Count == 0 ? n(0) : "[" + string.Join(" ", T.Select(tried)) + "]");
        // RgnMdEmitIpToStateMap 10115060
        var S = new List<string>(); long now = -2; foreach (long f in F) m.on(f, () => { if (Rgn.kind(m, m.u32(f + 0x2c)) != 7) foreach (var x in m.list()) if (x.instr && spot(x) is >= 0 and var i && spots[i].state != now && spots[i].state != -2) { now = spots[i].state; S.Add($"f{F.IndexOf(f)}+{spots[i].behind - m.u8(x.p + 0x24):x} {n(now)}"); } });
        if (S.Count > 0) { o.Add(n(S.Count)); o.Add("[" + string.Join(" ", S) + "]"); } else { o.Add(n(0)); o.Add(n(0)); }
        long helper = m.u32(own + 0x34); o.Add(n(m.i32(helper + 0x18) + bias)); o.Add(n(0)); o.Add(n((m.u32(root + 0xe4) & 0x20) != 0 ? 1 : 0)); return string.Join(" ", o);
    }
    string tried(long r) {
        long k = m.u32(r + 0x28); var H = new List<string>(); for (long j = 0; j < k; j++) {
            long h = m.u32(m.u32(r + 0x2c) + j * 4), f = m.u32(h + 0x48), type = m.u32(h + 0x28), thing = m.u32(h + 0x2c); H.Add($"{n(m.u32(h + 0x30))} {(type != 0 ? named(m, type) : n(0))} {(thing != 0 ? n(m.i32(thing + 0x18) + bias) : n(0))} {function(f)} {n(m.i32(f + 0xa8) + 0x10 + (m.u32(root + 0x80) != m.u32(root + 0x84) ? 8 : 0) + m.i32(f + 0x70))}");
        }
        return $"{n(m.u32(r + 0x38))} {n(m.u32(r + 0x3c))} {n(m.u32(r + 0x40))} {n(k)} [{string.Join(" ", H)}]";
    }

    // ---- the real ones ----------------------------------------------------------------------------------------------------------------

    static string named(Mem m, long s) => m.u32(s + 4) is not 0 and var p ? m.text(p, 4000) : "#" + m.u32(s + 0x28).ToString("x");
    static long symbol(Mem b, long key) {
        for (long s = b.glob(0x103e4e58 + (key & 0x3ff) * 4); s != 0; s = b.u32(s)) if (b.u32(s + 0x28) == key) return s; long t = b.T(0xf704);
        if (t != 0) for (long s = b.u32(t + (key & 0x3ff) * 4); s != 0; s = b.u32(s)) if (b.u32(s + 0x28) == key) return b.u8(s + 0x34) == 0x21 ? symbol(b, b.u32(s + 0x37)) : s; return 0;
    }
    static readonly string[] own = ["$unwind$", "$chain$", "$cppxdata$", "$stateUnwindMap$", "$tryMap$", "$handlerMap$", "$ip2state$"];
    static string show(Mem b, long sym, List<long> F) {
        long i = b.u32(sym + 0x37); if (i == 0) return "?"; var o = new List<string>(); for (i = b.u32(i + 4); i != 0; i = b.u32(i + 4)) {
            long kind = b.u16(i); if (kind == 1) { for (long k = Math.Max(1, b.u16(i + 0x1a)); k > 0; k--) o.Add(n(b.u32(i + 0xe))); continue; } if (kind is not (2 or 0x12)) { o.Add("kind " + kind); continue; }
            long s = symbol(b, b.u32(i + 8)), off = b.i32(i + 0xc); if (s == 0) { o.Add("#" + b.u32(i + 8).ToString("x")); continue; } string name = named(b, s); if (own.Any(name.StartsWith)) { o.Add("[" + show(b, s, F) + "]"); continue; }
            int f = F.FindIndex(x => b.u32(x) == s || b.u8(s + 0x34) == 3 && b.u32(b.u32(x) + 0xc) == b.u32(s + 0xc) && b.i32(b.u32(x) + 0x18) == b.i32(s + 0x18)); o.Add(f >= 0 ? $"f{f}+{off:x}" : name);
        }
        return string.Join(" ", o);
    }
    /// <summary>the tables that hang at the functions' lists of unwind regions (+0xbc)</summary>
    static List<string> real(Mem b) {
        var o = new List<string>(); var F = Rgn.functions(b).ToList(); foreach (long f in F) {
            var L = new List<string>(); void entry(long sym) { string s = show(b, sym, F); int k = s.IndexOf(" ["); L.Add(k < 0 ? s : s[..k] + " " + s[(k + 2)..^1]); }
            // with several pieces the lists have been sorted into each other since: the entries are found by their names, $pdata$F and $pdata$1$F
            for (long node = b.u32(f + 0xbc); node != 0; node = b.u32(node)) {
                long r = b.u32(node + 4); if (b.u32(r + 0x14) == 0) { if ((b.u8(r + 0x58) & 8) == 0) entry(b.u32(r)); continue; } string name = named(b, b.u32(f));
                foreach (long tab in new[] { b.at(0x103e4e58), b.T(0xf704) }.Where(t => t != 0).Distinct()) for (int i = 0; i < 0x400; i++) for (long s = b.u32(tab + i * 4); s != 0; s = b.u32(s)) if (b.u32(s + 4) != 0 && named(b, s) is var t && t.StartsWith("$pdata$") && t.EndsWith("$" + name) && t[7..^name.Length].TrimEnd('$').All(char.IsDigit)) entry(s);
            } 
            o.AddRange(L.OrderBy(s => { var w = s.Split(' ')[0].Split('+'); return w.Length == 2 && long.TryParse(w[1], System.Globalization.NumberStyles.HexNumber, null, out long v) ? v : -1; }));
        }
        return o;
    }
    public static IEnumerable<string> compare(Mem a, Mem b) {
        if (!kept.TryGetValue(a, out var A)) yield break; var B = real(b); b.hit("tables compared"); if (A.Count != B.Count) yield return $"tables: model {A.Count} entries, real {B.Count}";
        for (int i = 0; i < Math.Max(A.Count, B.Count); i++) { string x = i < A.Count ? A[i] : "-", y = i < B.Count ? B[i] : "-"; if (x == y) continue; int k = 0; while (k < x.Length && k < y.Length && x[k] == y[k]) k++; k = Math.Max(0, k - 24); yield return $"table {i} at {k}: model {x[k..Math.Min(x.Length, k + 110)]} | real {y[k..Math.Min(y.Length, k + 110)]}"; }
    }
}

/// <summary>the tables alone, from the finished list to the end of SymbolEmission::CreateEHTables</summary>
public static class EHTables {
    public const long at = 0x101139a0; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true;
    public static void run(Mem m) => UWCreateUnwindInfo.whole(m);
    public static IEnumerable<string> check(Mem a, Mem b) => Tables.compare(a, b);
}
