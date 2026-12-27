using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>What the steps on regions share. Kinds of a region (+4): 2 the function, 3 a `try`, 5 `finally`, 6 the filter of `except`, 7 the function of a destructor, 8 a `catch`. 5 to 8 have a function of their own (+0x48)</summary>
static class Rgn {
    internal static long kind(Mem m, long r) => m.u32(r + 4);
    internal static bool handler(Mem m, long r) => kind(m, r) is >= 5 and <= 8;
    /// <summary>the region around one: around a handler stands its `try`, and the handler does not belong to that</summary>
    internal static long outside(Mem m, long r) => m.u32(kind(m, r) is 2 or 3 or 7 ? r + 0x10 : m.u32(r + 0x10) + 0x10);
    /// <summary>RgnIs1ContainedBy2 101036f0</summary>
    internal static bool within(Mem m, long a, long b) { for (; a != 0; a = outside(m, a)) if (a == b) return true; return false; }
    /// <summary>RgnFindContainingKind 10104ff0</summary>
    internal static long around(Mem m, long r, long k) { while (r != 0 && kind(m, r) != k) r = outside(m, r); return r; }
    internal static long of(Tu x) => x.m.u32(x.p + 0x1c);
    internal static void set(Tu x, long r) => x.m.w32(x.p + 0x1c, x.m.T(0x123f4) != 0 ? 0 : r);
    internal static bool stop(Tu x) => x.instr || x.kind == 0x1a;
    internal static Tu ahead(Tu x) { do x = x.next; while (!x.no && !stop(x)); return x; }
    internal static Tu back(Tu x) { do x = x.prev; while (!x.no && !stop(x)); return x; }
    /// <summary>GetRegion 101056e0: of the next label or instruction that knows its region, else of the last one in front</summary>
    internal static long find(Tu x) { var y = x; while (!y.no && of(y) == 0) y = ahead(y); if (y.no) { y = x; while (!y.no && of(y) == 0) y = back(y); } return y.no ? 0 : of(y); }
    internal static IEnumerable<long> children(Mem m, long r) { for (long c = m.u32(r + 0xc); c != 0; c = m.u32(c + 4)) yield return m.u32(c); }
    /// <summary>all regions with a function of their own, and the function itself</summary>
    /// <summary>the lists of the function and of all functions that handlers became, one behind the other</summary>
    internal static List<Tu> lists(Mem m) { var L = m.list().ToList(); foreach (long f in functions(m).Skip(1).ToList()) m.on(f, () => L.AddRange(m.list())); return L; }
    internal static IEnumerable<long> functions(Mem m) => m.func == 0 ? [] : new[] { m.func }.Concat(regions(m).Where(r => handler(m, r) && m.u32(r + 0x48) != 0).Select(r => m.u32(r + 0x48)));
    /// <summary>the comparison of a pass that works on all these functions</summary>
    internal static List<string> compare(Mem a, Mem b, Func<Mem, Mem, IEnumerable<string>> how) { var o = new List<string>(); foreach (var (f, g) in functions(a).ToList().Zip(functions(b).ToList())) a.on(f, () => b.on(g, () => o.AddRange(how(a, b).ToList()))); return o; }
    internal static IEnumerable<long> regions(Mem m) { for (long c = m.u32(m.func + 0x30); c != 0; c = m.u32(c + 4)) yield return m.u32(c); }
    /// <summary>MoveRangeBefore: the tuples from a to z stand in front of `at` from now on</summary>
    internal static void move(Tu at, Tu a, Tu z) { a.prev.next = z.next; z.next.prev = a.prev; a.prev = at.prev; at.prev.next = a; z.next = at; at.prev = z; }
    /// <summary>RgnWalkRegionBoundaries 101050b0, RgnWalkRegionPath 10106030: along the list, `open` where a region begins and `close` where one ends. known: tuples without a region do not count; inside: the function's own region is open from the start; labels: labels count too</summary>
    internal static void walk(Mem m, Action<Tu, long> open, Action<Tu, long> close, bool known, bool inside, bool labels) {
        long root = m.u32(m.func + 0x2c), now = inside ? root : 0;
        for (var t = m.first; !t.no; t = t.next) {
            if (!(t.instr || labels && t.kind == 0x1a || t.op == 0x59f) || of(t) == now || known && of(t) == 0) continue;
            while (now != 0 && !within(m, find(t), now)) { close(t, now); now = outside(m, now); }
            for (long r = find(t); r != 0 && r != now; r = outside(m, r)) open(t, r); now = find(t);
        }
        var x = m.last; while (!x.no && x.kind != 0x18) x = x.prev; while (now != 0 && (!inside || now != root)) { close(x, now); now = outside(m, now); }
    }
    internal static Tu reg(Mem m, long r, long type = 0) => Phys.leaf(m, Saved.register(m, r), m.glob(type == 0 ? 0x103fa848 : type));
    internal static Tu put(Mem m, Tu at, long op, long type, Tu? dst, params Tu[] src) { var x = m.make(0xc, op, type); x.bd |= 1; foreach (var o in src) x.append(o); if (dst is not null) x.appendDst(dst); x.line = m.line; x.after(at); return x; }
    /// <summary>[register + distance], a place the frame keeps for the exception handling</summary>
    internal static Tu kept(Mem m, long r, long disp, long align) { var o = m.ea(6, 0x4fe, m.glob(0x103fa848), null, reg(m, r), m.tu(0), disp, 1); m.w32(o.p + 0x28, 1); m.w8(o.p + 0x3c, align); return o; }
    internal static Tu jump(Mem m, Tu label, Tu at) { var j = m.jump(label, at); j.op = 0x103; return j; }
    internal static Tu code(Mem m, long symbol) { var a = m.make(4, 0x505, m.T(0xdca0)); m.w32(a.p + 0x24, symbol); return a; }
    internal static Tu target(Tu x) => x.m.tu(x.m.u32(x.m.u32(x.src.p + 0x24) + 0x37));
    /// <summary>a machine instruction: FindNextLoweredInstr, FindPrevLoweredInstr</summary>
    internal static bool machine(Tu x) => x.op is > 0 and < 0x4f5;
    internal static Tu later(Tu x) { do x = x.next; while (!x.no && !(x.instr && machine(x))); return x; }
    internal static Tu earlier(Tu x) { do x = x.prev; while (!x.no && !(x.instr && machine(x))); return x; }
}

/// <summary>RgnDeadRegionElimination 10187770: a `try` without an instruction left goes together with its handlers, a handler nobody needs goes too</summary>
public static class RgnDeadRegionElimination {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    static void down(Mem m, long r, Action<long> step) { step(r); foreach (long c in Rgn.children(m, r)) down(m, c, step); }
    /// <summary>RgnKillDeadRegionsInList 101878e0</summary>
    static void sweep(Mem m, long at) { while (m.u32(at) is var c && c != 0) if ((m.u8(m.u32(c) + 0x5c) & 1) == 0) m.w32(at, m.u32(c + 4)); else at = c + 4; }
    public static void run(Mem m) {
        if ((m.u32(m.func + 0xe4) & 0x80000) != 0) return; long root = m.u32(m.func + 0x2c); void live(long r) => m.w32(r + 0x5c, m.u32(r + 0x5c) | 1); void killed(long r, long to) => down(m, r, q => { m.w32(q + 0x5c, m.u32(q + 0x5c) | 2); m.w32(q + 0x60, to); });
        foreach (long r in Rgn.regions(m)) { m.w32(r + 0x60, 0); m.w32(r + 0x5c, m.u32(r + 0x5c) & ~3L); } foreach (var t in m.list()) if (t.instr && Rgn.of(t) != 0) live(Rgn.of(t)); live(root); foreach (long r in Rgn.regions(m)) if (Rgn.kind(m, r) == 7) live(r);
        down(m, root, r => {          // RgnDREHandleRegion 101878b0
            if (m.u32(r + 0x60) != 0 || (m.u8(r + 0x5c) & 3) != 0) return; long up = m.u32(r + 0x10); if (Rgn.kind(m, r) == 3) { m.hit("regions: a try without code"); killed(r, up); return; }
            m.hit("regions: a handler without code"); long n = m.i32(up + 0x28); long list = m.u32(up + 0x2c); if (n > 0) { int i = 0; while (i < n && m.u32(list + 4 * i) != r) i++; for (; i < n - 1; i++) m.w32(list + 4 * i, m.u32(list + 4 * i + 4)); m.w32(up + 0x28, --n); }
            long to = m.u32(up + 0x10); if (n == 0) { down(m, up, q => { m.w32(q + 0x5c, m.u32(q + 0x5c) & ~2L); m.w32(q + 0x60, to); }); m.w32(up + 0x5c, m.u32(up + 0x5c) & ~1L); } killed(r, to);
        });
        var end = m.last; for (Tu t = m.first.next, nx; t != end; t = nx) {
            nx = t.next; bool label = t.kind == 0x1a; if (!t.instr && !label || Rgn.of(t) is var r && r == 0) continue; long to = m.u32(r + 0x60);
            if (label) { if (to != 0) Rgn.set(t, to); continue; } if ((m.u8(r + 0x5c) & 2) != 0) { t.unhook(); t.remove(); continue; } if (to == 0) continue;
            if (t.op == 0x54f && (Rgn.of(Rgn.target(t)) == to || Rgn.kind(m, to) == 8)) t.op = 0x103; else Rgn.set(t, to);
        }
        // RgnMdOptimize 10187900: a filter that only says 1 (RgnMdIsExcept1 10253890) needs no function
        if (m.T(0x1073c) != 1) {
            foreach (long r in Rgn.regions(m)) if (Rgn.kind(m, r) == 6 && (m.u8(r + 0x5c) & 1) != 0 && one(m, r)) { m.hit("regions: the filter is always 1"); m.w32(r + 0x5c, m.u32(r + 0x5c) & ~1L); m.w32(m.u32(r + 0x24) + 0x2c, 0); }
            for (Tu t = m.first.next, nx; t != end; t = nx) { nx = t.next; if ((t.instr || t.kind == 0x1a) && Rgn.of(t) is var r && r != 0 && (m.u8(r + 0x5c) & 1) == 0) { if (t.kind == 0x1a) t.dropLabel(); else { t.unhook(); t.remove(); } } }
        }
        down(m, root, r => sweep(m, r + 0xc)); sweep(m, m.func + 0x30);
    }
    static bool one(Mem m, long r) {
        if ((m.u8(r + 0x2c) & 3) != 0) return false; var x = m.tu(m.u32(r + 8)).next; if (x.op != 0x13b || x.src.kind != 7 || x.dst.kind != 1 || x.dst.phys.id != 0x11 || x.src.val != 1) return false; var y = x.next; return y.op == 0x574 && y.src.phys == x.dst.phys;
    }
}

/// <summary>EhSetEhStates 10085040: each instruction learns in which state of the exception handling it stands (+0x2c)</summary>
public static class EhSetEhStates {
    public static IEnumerable<string> check(Mem a, Mem b) { int i = 0; foreach (var (x, y) in a.list().Zip(b.list())) { if (x.instr && a.u32(x.p + 0x2c) != b.u32(y.p + 0x2c)) yield return $"{i} {x.op:x}: state model {a.i32(x.p + 0x2c)}, real {b.i32(y.p + 0x2c)}"; i++; } }
    public static void run(Mem m) {
        foreach (var x in m.list()) if (x.instr) m.w32(x.p + 0x2c, -2 & 0xffffffff); if ((m.u32(m.func + 0xe4) & 0xa00000) == 0) return;
        FlowGraph.number(m); var states = new Stack<long>(); states.Push(-1); foreach (var b in m.blocks()) { b.fl &= ~1L; m.w32(b.p + 0x70, 0xfffffffe); } static bool moves(Tu t) => t.op is 0x581 or 0x57e or 0x548;
        void walk(Bl b) {          // EhRenameStates 10085130
            bool gone = false; b.fl |= 1; m.w32(b.p + 0x70, states.Peek() & 0xffffffff); var T = new List<Tu>(); for (var t = b.first.next; t != b.end; t = t.next) T.Add(t);
            foreach (var t in T) {
                if (moves(t)) states.Push(t.op == 0x581 ? m.i32(t.src.p + 0x28) : t.op == 0x57e ? m.i32(info(m, t) + 0x14) : m.i32(info(m, m.tu(m.u32(Rgn.around(m, Rgn.find(t), 8) + 8))) + 0x18));          // EhPushState 10085280
                if (t.instr) m.w32(t.p + 0x2c, states.Peek() & 0xffffffff); if (t.op == 0x54e) gone = true;
            }
            if (!gone) foreach (var a in b.to().ToList()) if ((a.to.fl & 1) == 0 || m.i32(a.to.p + 0x70) < states.Peek()) walk(a.to); foreach (var t in T) if (moves(t)) states.Pop();
        }
        walk(m.blocks().First());
    }
    /// <summary>the record of the state a mark belongs to</summary>
    static long info(Mem m, Tu mark) => m.u32(m.u32(mark.p + 0x3c) + 4);
}

/// <summary>RgnMdFindFunclets 101040f0: the code of every handler leaves the function and becomes one of its own</summary>
public static class RgnMdFindFunclets {
    public static IEnumerable<string> check(Mem a, Mem b) => Rgn.compare(a, b, frames);
    /// <summary>and the frame of each</summary>
    static IEnumerable<string> frames(Mem a, Mem b) => Flow.compare(a, b).Concat(new long[] { 0x28, 0x48, 0x70, 0xa4, 0xa8, 0xe4 }.Where(o => a.u32(a.func + o) != b.u32(b.func + o)).Select(o => $"function +{o:x}: model {a.u32(a.func + o):x}, real {b.u32(b.func + o):x}"));
    public static void run(Mem m) {
        RgnPropagateRegionsThruFlowGraph.run(m); rethread(m); m.w32(m.tls + 0x119e8, 0); foreach (long r in Rgn.regions(m).ToList()) if (Rgn.kind(m, r) == 7) prepare(m, r); if (m.T(0x1073c) != 0) throw new NotImplementedException("handlers with a profile");
        Rgn.walk(m, (t, r) => open(m, t, r), (t, r) => close(m, t, r), false, false, true); long main = m.func; lower(m, main); foreach (long r in Rgn.regions(m).ToList()) if (Rgn.handler(m, r)) m.on(m.u32(r + 0x48), () => lower(m, main));
        // PogoMdLEAFixup 10103750: the address of a label in another function
        long n = 0; var at = new Dictionary<long, long>(); var all = Rgn.functions(m).ToList(); foreach (long f in all) { n++; m.on(f, () => { foreach (var x in m.list()) if (x.kind == 0x1a) { m.w16(x.p + 0x24, n); at[x.p] = n; } }); }
        n = 0; foreach (long f in all) { n++; m.on(f, () => { foreach (var x in m.list()) if (x.op == 0x114 && x.src.kind == 4 && m.u8(m.u32(x.src.p + 0x24) + 0x34) == 3 && Rgn.target(x) is var l && Rgn.of(l) != 0 && m.u16(l.p + 0x24) != n) x.src.op = 0x506; }); }
    }
    /// <summary>RgnRethreadRegions 10103d20, RgnRethreadRegion 10177f10: the pieces of a handler are put behind its first piece, inner ones first</summary>
    static void rethread(Mem m) {
        FlowGraph.one(m); if ((m.u32(m.func + 0xe4) & 0x4800000) == 0) return; m.w32(m.tls + 0x11404, 1); up(m.u32(m.func + 0x2c));
        void up(long r) {
            foreach (long c in Rgn.children(m, r)) up(c); if (Rgn.kind(m, r) is not (5 or 6 or 8)) return; Tu a = m.tu(0), z = a, last = a; Tu next(Tu t) { do t = Rgn.ahead(t); while (!t.no && !Rgn.within(m, Rgn.find(t), r)); return t; }
            void gather() { if (a.no) return; m.hit("regions: a handler in several pieces"); Rgn.move(z.next, a, last); }
            for (var t = next(m.first); !t.no; t = next(t)) { if (!last.no && Rgn.back(t) != last) { gather(); a = t; z = last; } last = t; } gather(); m.w32(r + 0x5c, a.p); m.w32(r + 0x60, z.p);
        }
    }
    /// <summary>RgnMdOpenFunclet 10106170: a handler begins; one in a `catch` or in another handler needs that one's frame</summary>
    static void open(Mem m, Tu t, long r) {
        if (!Rgn.handler(m, r)) return; m.w32(r + 0x5c, t.p); long q = Rgn.outside(m, r); while (q != 0 && Rgn.kind(m, q) is 2 or 3) q = Rgn.outside(m, q); if (q == 0) return;
        if (Rgn.kind(m, q) != 8) m.hit("handlers: one in a finally"); else m.hit("handlers: one in a catch"); m.w8(r + 0x58, m.u8(r + 0x58) | 2); m.w8(q + 0x58, m.u8(q + 0x58) | 1);
    }
    /// <summary>RgnMdCloseFunclet 10106070 with RgnMakeScopedName 10193d00, RgnMakeFuncletEntry 101164f0, EhMakeFunclet 100457c0: what stands between the start and here becomes a function</summary>
    static void close(Mem m, Tu t, long r) {
        long k = Rgn.kind(m, r); if (!Rgn.handler(m, r)) { m.w32(r + 0x5c, 0); return; } string part = k == 5 ? "fin" : k == 6 ? "filt" : "catch"; long n = m.T(0x119e8), main = m.T(0xdccc); m.w32(m.tls + 0x119e8, n + 1); string own = m.text(m.u32(m.u32(main) + 4)), name = own.StartsWith('?') ? $"?{part}${n}@?0?{own}@4HA" : $"{own}${part}${n}";
        long fe = m.alloc(0x90), s = m.alloc(name.Length + 1); for (int i = 0; i < name.Length; i++) m.w8(s + i, name[i]); m.w32(fe + 4, s); m.w8(fe + 0x34, 4); m.w32(fe + 0xc, m.u32(m.u32(main) + 0xc));
        long f = m.alloc(0x120), g = m.alloc(0x34); m.w32(f, fe); m.w32(f + 0x18, m.u32(main + 0x18)); m.w32(f + 0xe4, 0x80000); m.w32(f + 8, g); m.w32(g + 0x14, 0xe0); m.w32(g + 0x18, 0x38); var b = new Bl(m, m.alloc(0xe0)); Tu a = m.make(0x19, 0x591, 0), z = m.make(0x19, 0x591, 0); a.next = z; z.prev = a;
        m.w32(g, b.p); m.w32(g + 4, b.p); m.w32(b.p + 0x1c, a.p); m.w32(b.p + 0x20, z.p); m.w16(b.p + 0xc0, 0xffff); m.w32(b.p + 0xb8, 0xffffffff); m.w32(a.p + 0x28, b.p); m.w32(m.tls + 0xdc50, 0); m.w32(m.tls + 0xdc48, 0);
        var last = t.prev; if (last.kind == 0x16 && last.op == 0x59f) last = last.prev; Rgn.move(z, m.tu(m.u32(r + 0x5c)), last); m.w32(f + 0x2c, r); m.w32(r + 0x48, f); prepare(m, r); m.w32(r + 0x5c, 0);
    }
    /// <summary>RgnMdPrepFunclet 10112300: marks, frame, prologue and epilogue of such a function</summary>
    static void prepare(Mem m, long r) {
        long f = m.u32(r + 0x48), main = m.T(0xdccc), k = Rgn.kind(m, r); m.line = 0;
        m.on(f, () => {
            Tu entry = m.make(0x17, 0x592, 0), exit = m.make(0x18, 0x593, 0), a = m.make(0x16, 0x595, 0), z = m.make(0x16, 0x597, 0); a.after(m.first); z.before(m.last); entry.after(m.first); exit.before(m.last); m.w32(entry.p + 0x28, f); m.w32(exit.p + 0x28, f);
            m.w32(f + 0x28, m.u32(main + 0x28)); m.w32(f + 0xa4, m.u32(main + 0xa4)); m.w8(f + 0x5c, m.u8(f + 0x5c) & ~1L | m.u8(main + 0x5c) & 1); MdmInsertEntryExit.bases(m); MdmCalculateFrameInfo.run(m);
            if (k == 5) {
                m.w32(r + 0x28, 0); var last = m.tu(0); for (Tu t = m.last.prev, p; t != m.first; t = p) {
                    p = t.prev; if (t.op == 0x54a) { m.w32(r + 0x28, Rgn.target(t).p); if (!last.no) { m.hit("handlers: the end of a finally is not its last instruction"); var l = m.label(new Bl(m, 0)); l.after(last); Rgn.jump(m, l, t); } t.remove(); break; } if (last.no && t.instr) last = t;
                }
            }
            void home(long reg, long at) { var x = Rgn.put(m, entry, 0x13b, m.glob(0x103fa848), MdmInsertEntryExit.place(m, m.glob(0x103fa848), 5, at, 1), Rgn.reg(m, reg)); x.dst.fl |= 0x100; m.volatilize(x); } if (m.T(0x116b8) != 0 || k == 8) { home(3, 0x10); if (m.T(0x116b8) != 0) home(2, 8); }
            MdmInsertEntryExit.run(m); clean(m, r, main); if (m.glob(0x103e78cc) == 0) LoFinalRunAtEnd.run(m);
            if (m.u32(r + 0xc) != 0) m.w32(f + 0xe4, m.u32(f + 0xe4) | (m.u32(m.u32(m.u32(r + 0xc)) + 0x24) == 2 ? 0x800000 : 0x4000000));
            if ((m.u32(f + 0xe4) & 0x800000) != 0 ? m.u32(r + 0x34) != m.u32(r + 0x38) : m.list().Any(t => t.instr && m.u32(t.p + 0x2c) != 0)) m.w32(f + 0xe4, m.u32(f + 0xe4) | 0x1200000);
        });
    }
    /// <summary>RgnMdCleanFunclets 101890e0: the line of the entry, the value a filter returns, labels nobody uses in the function of a destructor</summary>
    static void clean(Mem m, long r, long main) {
        m.w32(m.func + 0x48, m.u32(main + 0x48)); bool head = true; var end = m.last;
        for (Tu t = m.first.next, nx; t != end; t = nx) {
            nx = t.next; if (t.kind is >= 0xc and <= 0x1b or 0x1d or 0x1f && t.line is var n && n != 0) { if (head && Rgn.kind(m, r) is 8 or 5) { var e = m.first; while (e.kind != 0x17) e = e.next; e.line = n; } head = false; }
            if (t.op == 0x574) {
                var v = t.src; t.drop(v); v.fl &= ~0x40L; long to = v.size switch { 1 => 0x31, 2 => 0x21, 4 => 0x11, _ => 1 }; if (v.kind == 1 && !v.phys.no && v.phys.cls == 1 && v.phys.id == to) continue;
                m.hit("handlers: the value of a filter"); long T = v.type; var x = m.make(0xc, 0x13b, T); x.bd |= 1; x.append(v); x.appendDst(Phys.leaf(m, Saved.register(m, to), T)); x.after(t); x.line = t.line; t.remove(); t = x;
            }
            if (t.kind == 0x1a && Rgn.kind(m, r) == 7 && m.u32(t.p + 0x2c) is var s && (m.u16(s + 0x47) & 1) != 0 && m.u32(s + 0x3f) == 0) t.dropLabel();
        }
    }
    /// <summary>RgnMdLowerRemainingEH 101041b0: the end of a `catch` gives back where to go on, a `finally` is called</summary>
    static void lower(Mem m, long main) {
        if (m.func != main) frame(m, main); long own = m.u32(m.func + 0x2c); if (m.u32(own + 0xc) == 0 && Rgn.kind(m, own) != 8) return; Tu back = m.tu(0), end = m.last; long T = m.glob(0x103fa848), I = 0x103fa83c;
        for (Tu t = m.first.next, nx; t != end; t = nx) {
            nx = t.next; if (t.op == 0x577) { t.remove(); continue; } if (t.op is not (0x548 or 0x549)) continue; m.line = t.line; long r = Rgn.of(t);
            if (t.op == 0x548) {
                m.hit("handlers: a catch ends"); long s = m.u32(t.src.p + 0x24); m.w16(s + 0x47, m.u16(s + 0x47) | 1); var x = Rgn.put(m, t, 0x114, T, Rgn.reg(m, 1, I), Rgn.code(m, s)); Rgn.set(x, r);
                if (back.no) { back = m.label(new Bl(m, 0)); var mark = end; while (!(mark.kind == 0x16 && mark.op == 0x597)) mark = mark.prev; back.before(mark); } Rgn.set(Rgn.jump(m, back, x), r); t.unhook(); t.remove(); continue;
            }
            m.hit("handlers: a finally is called"); long h = m.u32(r + 0x28), f = m.u32(h + 0x48), up = Rgn.outside(m, h), q = m.u32(h + 0x10); Tu fr() => Phys.leaf(m, m.sy(m.u32(m.T(0xdccc) + 0x7c)), T);
            var zero = Rgn.put(m, t.prev, 0x2b5, T, Rgn.reg(m, 2, I), Rgn.reg(m, 2, I), Rgn.reg(m, 2, I)); Rgn.set(zero, m.u32(h + 0x24)); while (q != 0 && !Rgn.handler(m, q) && Rgn.kind(m, q) != 2) q = m.u32(q + 0x10); long by = Rgn.kind(m, q) == 2 ? m.i32(q + 0x38) : 0;
            var x1 = by != 0 ? Rgn.put(m, t.prev, 0x114, T, Rgn.reg(m, 3), m.ea(5, 0x4fe, T, null, fr(), m.tu(0), -by, 1)) : Rgn.put(m, t.prev, 0x13b, T, Rgn.reg(m, 3), fr()); Rgn.set(x1, up);
            var call = m.make(0xe, 0x18, m.glob(I)); call.bd |= 1; call.line = m.line; call.append(Rgn.code(m, m.u32(f))); call.appendDst(Rgn.reg(m, 0x161, 0x103fa84c)); call.after(t.prev); Rgn.set(call, up);
            new Lowering(m).destroyed(call); var set = call.dst.next; for (long i = 1; i <= 8; i++) m.put(m.u32(set.p + 0x24), i); call.append(m.copy(set)); t.unhook(); t.remove();
            var goal = m.tu(m.u32(h + 0x28)); for (var y = call; ;) { y = Rgn.ahead(y); if (y.no || y.kind != 0x1a) { if (y != goal && !goal.no) { m.hit("handlers: a jump behind the call of a finally"); Rgn.jump(m, goal, call); } break; } if (y == goal) break; }
        }
    }
    /// <summary>RgnMdHandleFuncletIssues 10104330: the handler gets the frame of the function in rdx; from it come the registers its code reaches the variables by</summary>
    static void frame(Mem m, long main) {
        long f = m.func, r = m.u32(f + 0x2c), T = m.glob(0x103fa848), fl = m.u8(r + 0x58); bool aligned = (m.u8(main + 0x5c) & 1) != 0, inCatch = Rgn.kind(m, r) == 8; Sy first = m.sy(m.u32(f + 0x80)), second = m.sy(m.u32(f + 0x84)); Tu leaf(Sy s) => Phys.leaf(m, s, T); Tu rdx() => Rgn.reg(m, 3);
        long root = Rgn.around(m, r, 2); if (root == 0) root = m.u32(main + 0x2c); var entry = m.first; while (entry.kind != 0x17) entry = entry.next; m.line = entry.line; var mark = entry; while (mark.op != 0x595) mark = mark.next; long off = m.i32(root + 0x38) + (aligned ? m.i32(main + 0x4c) : 0); var last = mark;
        Tu lea(Tu at, Sy to, long by) => Rgn.put(m, at, 0x114, T, leaf(to), m.ea(5, 0x4fe, T, null, rdx(), m.tu(0), by, 1)); Tu mov(Tu at, Sy to) => Rgn.put(m, at, 0x13b, T, leaf(to), rdx()); bool pushed = false; for (var t = entry.next; t != mark; t = t.next) if (t.op == 0x81 && t.src.phys == first) pushed = true;
        if (pushed) {
            if (((m.u8(f + 0x5c) & 1) != 0 || (fl & 2) == 0 || inCatch) && off != 0) {
                last = lea(mark, first, off);
                if (aligned) { m.hit("handlers: an aligned frame"); Rgn.put(m, last, 0xa, T, leaf(first), leaf(first), m.num(T, -m.i32(main + 0x4c))); long by = 0, e8 = m.u32(main + 0xe8); if ((m.u32(main + 0xe4) & 0x1000) != 0 || (e8 & 0x100) != 0) by = (e8 & 0x4000000) != 0 && m.sy(m.u32(main + 0x7c)).id == 6 ? 0 : m.i32(root + 0x38); last = by != 0 ? lea(mark, second, by) : mov(mark, second); }
            } else { last = mov(mark, first); if (aligned) last = mov(last, second); }
        } else {
            m.hit("handlers: without a frame register"); if ((fl & 3) != 0) throw new InvalidOperationException("assertion rgnmd.c 7ea");
            for (var t = mark.next; !t.no; t = t.next) if (t.instr) foreach (var o in t.srcs().ToList()) {
                        if (o.kind is 5 or 6 && o.op is 0x4fe or 0x4ff && o.@base.phys.id == first.id) o.@base = rdx();
                        if (o.kind == 3 && o.op is 0x4fc or 0x500) { t.replace(o, m.ea(5, 0x4fe, T, o.sym, rdx(), m.tu(0), off, 1)); break; }
                        if (o.kind == 2 && o.op is 0x4fc or 0x500) { var n = m.ea(6, 0x4fe, T, o.sym, rdx(), m.tu(0), off, 1); m.w32(n.p + 0x28, 1); m.w8(n.p + 0x3c, 3); t.replace(o, n); break; }
                    }
        }
        long pointer = aligned || second != first ? second.id : first.id; long place(long g) => m.i32(g + 0x70) + 0x10 + m.i32(g + 0xa8);
        if ((fl & 2) != 0 && !inCatch) { m.hit("handlers: the frame from the handler around"); long q = m.u32(r + 0x10); while (q != 0 && !Rgn.handler(m, q) && Rgn.kind(m, q) != 2) q = m.u32(q + 0x10); long owner = q == root ? m.u32(q + 0x20) : m.u32(q + 0x48); last = Rgn.put(m, last, 0x13b, T, Rgn.reg(m, pointer), Rgn.kept(m, pointer, place(owner), 3)); }
        if ((fl & 1) != 0 && !inCatch) { m.hit("handlers: the frame is kept for a handler inside"); var x = Rgn.put(m, last, 0x13b, T, Rgn.kept(m, 5, place(f), 3), Rgn.reg(m, pointer)); x.dst.fl |= 0x100; m.volatilize(x); }
        foreach (var t in m.list()) if (t.kind is >= 0xc and <= 0x1b or 0x1d or 0x1f) { if (Rgn.of(t) != 0) break; Rgn.set(t, r); }
    }
}

/// <summary>RgnMdPadEh 10118bf0: the marks that leave a `try` become jumps or go; where the state changes directly behind a call a nop stands, because the return address has to lie in the state of the call</summary>
public static class RgnMdPadEh {
    public static IEnumerable<string> check(Mem a, Mem b) => EhSetEhStates.check(a, b).Concat(Flow.compare(a, b));
    /// <summary>RgnMdInsertNopAfter 1004d6c0</summary>
    static Tu nop(Mem m, Tu at, long state, long region) { m.hit("handlers: a nop behind a call"); var x = m.make(0xc, 0x16b, m.glob(0x103fa844)); x.bd |= 1; x.after(at); x.line = 0; m.w32(x.p + 0x2c, state); Rgn.set(x, region); return x; }
    static Tu nop(Mem m, Tu call) => nop(m, call, m.u32(call.p + 0x2c), Rgn.of(call));
    public static void run(Mem m) {
        foreach (var x in m.list()) m.w16(x.p + 0x24, 0); leave(m); long e4 = m.u32(m.func + 0xe4); bool piece = (e4 & 0x80000) != 0; static Tu ahead(Tu x) { do x = x.next; while (!x.no && !x.instr); return x; }
        if ((e4 & 0xa00000) != 0 || piece && Rgn.kind(m, m.u32(m.func + 0x2c)) == 8) {
            if (!piece) Tables.stateTable(m);
            long state(Tu x) => m.u32(x.p + 0x2c); void change(Tu x) { var p = Rgn.earlier(x); if (!p.no && p.op == 0x18) nop(m, p); } bool left = false; var prev = ahead(m.first);
            for (var t = prev.next; !t.no; t = t.next) { if (!t.instr) { if (t.op == 0x597) left = true; continue; } if (state(t) != state(prev)) change(t); else if (left && state(prev) != 0xffffffff) { change(t); left = false; } prev = t; }
            if (state(prev) != 0xffffffff && prev.op is not (0xfb or 0x54e or 0xfa)) { m.hit("handlers: int 3 behind the last state"); var x = Rgn.put(m, prev, 0xfb, m.glob(0x103fa840), null, m.num(m.glob(0x103fa83c), 3)); Rgn.set(x, Rgn.of(prev)); m.w32(x.p + 0x2c, state(prev)); }
        } else if ((e4 & 0x4000000) != 0) Rgn.walk(m, (t, r) => pad(m, t, r, false), (t, r) => pad(m, t, r, true), piece, piece, false);
        // RgnMdFixUnwindLabels 10119020: a label the run time jumps to
        var end = m.last; for (Tu t = m.first.next, nx; t != end; t = nx) {
            nx = t.next; if (t.kind != 0x1a || (m.u16(m.u32(t.p + 0x2c) + 0x47) & 8) == 0) continue; var after = Rgn.later(t); m.hit("handlers: a label the run time jumps to");
            if (Rgn.of(t) != Rgn.of(after)) nop(m, t, m.u32(after.p + 0x2c), Rgn.of(t)); var before = Rgn.earlier(t); if (!before.no && Rgn.of(t) != Rgn.of(before)) nop(m, t.prev, m.u32(after.p + 0x2c), Rgn.of(t));
        }
    }
    /// <summary>RgnMdPadEhCommon 101b2d20</summary>
    static void pad(Mem m, Tu t, long r, bool close) {
        var prev = Rgn.earlier(t); if (prev.no) return; var next = Rgn.machine(t) || t.kind == 0x18 ? t : Rgn.later(t); if (prev.op == 0x18) prev = nop(m, prev);
        if (!close || Rgn.kind(m, r) != 3 || m.u32(r + 0x24) != 0 || m.u32(r + 0x10) == Rgn.of(next)) return; var p = t.prev; while (p != prev && (!p.instr || Rgn.of(p) != r)) p = p.prev; if (!p.no && p.instr) prev = p; nop(m, prev, m.u32(next.p + 0x2c), m.u32(r + 0x10));
    }
    /// <summary>RgnRemoveOpleave 10118dd0: a mark that leaves a region (0x54f) goes when what follows is its goal anyway or when nothing reaches it, and becomes a jump otherwise</summary>
    static void leave(Mem m) {
        var end = m.last; static Tu ahead(Tu x) { do x = x.next; while (!x.no && !x.instr); return x; } static Tu back(Tu x) { do x = x.prev; while (!x.no && x.kind != 0x1a && !x.instr); return x.no || x.kind == 0x1a ? x.m.tu(0) : x; }
        for (Tu t = m.first.next, nx; t != end; t = nx) {
            nx = t.next; if (t.op != 0x54f) continue;
            if (!t.label().no) {
                var goal = t.label(); var p = back(t); while (!p.no && p.op == 0x54d) p = back(p); var after = ahead(t);
                if (Rgn.kind(m, m.u32(m.func + 0x2c)) == 6 || Rgn.kind(m, Rgn.of(t)) == 5 || after == ahead(goal) || !p.no && (!FlowGraph.on(p) || p.kind == 0xe && p.src.kind == 4 && m.u8(p.src.sym.p + 0x34) == 4 && final(m, p.src.sym.p))) {
                    m.hit("regions: a leave nobody needs"); t.unhook(); t.remove(); long s = m.u32(goal.p + 0x2c); if (m.u32(s + 0x3f) == 0 && (m.u16(s + 0x47) & 1) == 0) { if (nx == goal) nx = goal.next; goal.dropLabel(); } continue;
                }
                if (!p.no && p.kind == 0x11 && !FgDoEarlyLateFlowOptsOnce.always(p) && !p.label().no && (p.cc & 0x1f) is > 0 and < 0x11 && ahead(p.label()) == after) { m.hit("regions: a jump around a leave"); FgDoEarlyLateFlowOptsOnce.turn(p); p.lead(goal); t.unhook(); t.remove(); continue; }
                if (Rgn.ahead(t) == goal) { t.unhook(); t.remove(); continue; }
            }
            m.hit("regions: a leave becomes a jump"); t.op = 0x103; t.bd &= ~8L;
        }
    }
    /// <summary>does the function called never come back?</summary>
    static bool final(Mem m, long f) => (m.u8(f + 0x20) & 0x80) != 0 || Effects.noreturn(m, f) || m.text(m.u32(f + 4)) == "_local_unwind";
}

/// <summary>RgnMdCompleteFunclets 1011a8b0: the functions of the handlers go through the steps in front of the byte writer; then the marks of the regions go out of all lists</summary>
public static class RgnMdCompleteFunclets {
    public static IEnumerable<string> check(Mem a, Mem b) => Rgn.compare(a, b, Flow.compare);
    public static void run(Mem m) {
        long main = m.func, was = m.T(0xdccc), fast = m.T(0xdcf4), slow = m.T(0xdd00);
        foreach (long r in Rgn.regions(m).ToList()) {
            if (!Rgn.handler(m, r)) continue; long f = m.u32(r + 0x48); bool optimizing = Chain2.optimizing(m); m.w32(m.tls + 0xdccc, f); m.w32(f + 0x74, m.u32(f + 0x80)); m.w32(f + 0x7c, m.u32(f + 0x84)); m.w32(f + 0x78, m.u32(f + 0x84)); if (Rgn.kind(m, r) == 7) { m.w32(m.tls + 0xdd00, 1); m.w32(m.tls + 0xdcf4, 0); }
            m.on(f, () => { RgnMdPadEh.run(m); if (Chain2.optimizing(m)) MdmEnsureNotIllegalEnd.run(m); dop2_EncodeAndRelated.run(m); }); m.w32(m.tls + 0xdd00, optimizing ? 0 : 1); m.w32(m.tls + 0xdcf4, optimizing ? 1 : 0);
        }
        m.w32(m.tls + 0xdccc, was);
        foreach (long f in Rgn.functions(m).ToList()) m.on(f, () => {
            var end = m.last; for (Tu t = m.first.next, nx; t != end; t = nx) {
                nx = t.next; if (t.kind != 0x14 && t.op != 0x54d) continue; if (t.op == 0x571) m.w32(m.u32(t.p + 0x1c) + 8, Rgn.back(t).p);
                if (t.op == 0x56d && named(t)) { m.hit("handlers: a nop where a named label meets a try"); var x = m.make(0xc, 0x16a, m.glob(0x103fa844)); x.bd |= 1; x.line = m.line; x.before(t); } if (t.op is 0x579 or 0x57d) t.op = 0x4f6; t.unhook(); t.remove();
            }
        });
    }
    /// <summary>SehShouldMaterializeTuple 101b4420: a label the source names stands directly in front</summary>
    static bool named(Tu t) { var m = t.m; for (t = t.prev; !t.no && !t.instr; t = t.prev) { long s = t.kind == 0x1a ? m.u32(t.p + 0x2c) : t.kind == 0x16 && t.op == 0x59e ? m.u32(t.p + 0x28) : 0; if (s != 0 && m.u8(s + 0x35) == 0) return true; } return false; }
}

/// <summary>
/// EhMdGenFunclet 100989d0: the function that runs a destructor while unwinding, made once for each mark's state (+0xe4 bit 20 of the function says that it exists).
/// It is finished here at once, without the optimizer, and gets a region of its own (kind 7, +0x20 the destructor's name) at the front of the list of the function it belongs to.
/// </summary>
public static class EhMdGenFunclet {
    public static IEnumerable<string> check(Mem a, Mem b) {
        if (a.answer != b.answer) yield return $"answer: model {a.answer}, real {b.answer}"; long f = a.func, R = a.u32(f + 0x2c), S = b.u32(f + 0x2c); if (a.answer == 0) yield break;
        foreach (long at in new long[] { 0xe4, 0x54, 0x55, 0x70, 0xa0, 0xa4, 0xa8, 0xac }) if (a.u32(f + at) != b.u32(f + at)) yield return $"function +{at:x}: model {a.u32(f + at):x}, real {b.u32(f + at):x}";
        foreach (long at in new long[] { 0, 4, 8, 0xc, 0x10, 0x20, 0x48 }) if (a.u32(R + at) != b.u32(S + at)) yield return $"region +{at:x}: model {a.u32(R + at):x}, real {b.u32(S + at):x}"; if ((a.u32(R + 0x58) & 3) != (b.u32(S + 0x58) & 3)) yield return "region +58";
        long first(Mem m) => m.u32(m.u32(m.T(0xdccc) + 0x30)); if (first(a) != R || first(b) != S) yield return "not at the front of the list"; foreach (long t in new long[] { 0xdcf4, 0xdd00, 0xdd44 }) if (a.T((int)t) != b.T((int)t)) yield return $"state +{t:x}: model {a.T((int)t)}, real {b.T((int)t)}";
    }
    public static void run(Mem m) {
        long state = m.u32(m.u32(m.arg[0] + 0x3c) + 4), f = m.u32(state + 0x34), main = m.T(0xdccc), flags = m.u32(f + 0xe4); void set(long at, long v) => m.w32(m.tls + at, v); m.func = f; m.answer = 0; if ((flags & 0x100000) != 0) return;
        m.w32(f + 0xe4, flags | 0x100000); set(0xdcb0, 0); set(0xdcbc, 0); MscConvertVolatileOps.run(m); set(0xdd44, 1); bool fast = Chain2.optimizing(m); set(0xdd00, 1); set(0xdcf4, 0); set(0xdccc, f);
        foreach (var step in new Action<Mem>[] { Lower.run, NColor.run, FgDoLateFlowOpts.run, LoFinalLower.run, LoFinalRunAtEnd.run }) { m.arg[0] = f; m.arg[1] = 0; step(m); }
        set(0xdccc, main); set(0xdd00, fast ? 0 : 1); set(0xdcf4, fast ? 1 : 0); m.hit("a function for a destructor");
        long node = m.alloc(8), r = m.alloc(0x68); m.w32(node, r); m.w32(node + 4, m.u32(main + 0x30)); m.w32(main + 0x30, node); m.w32(r + 4, 7); m.w32(r + 8, m.first.p); m.w32(r + 0x20, m.u32(state + 0x20)); m.w32(r + 0x48, f); m.w32(f + 0x2c, r); m.answer = 1;
    }
}
