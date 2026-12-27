using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>What the last steps in front of the byte writer share</summary>
static class Emit {
    internal const long DATA = 0x74, NOP = 0xfb, PAD = 0x16a, JCC = 0xff, SHORT_JCC = 0x100, JMP = 0x103, SHORT_JMP = 0x107;
    internal static Tu put(Mem m, Tu at, long op, long type, params Tu[] src) { var x = m.make(0xc, op, type); x.bd |= 1; foreach (var o in src) x.append(m.use(o)); x.line = m.line; x.before(at); return x; }
    internal static bool aligned(Mem m) => m.T(0xdd08) != 0 && m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0;
    internal static void whole(Mem m) { if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code"); if (m.T(0x1073c) != 0) throw new NotImplementedException("the end with a profile"); }
    internal static IEnumerable<string> lengths(Mem a, Mem b) {
        foreach (var (x, y) in a.list().Zip(b.list())) {
            if (x.instr && a.u8(x.p + 0x24) != b.u8(y.p + 0x24)) yield return $"length of {x.op:x}: model {a.u8(x.p + 0x24)}, real {b.u8(y.p + 0x24)}";
            if (x.kind == 0x1a && where(x) != where(y)) yield return $"place of a label: model {where(x):x}, real {where(y):x}";
        }
        foreach (long f in new long[] { 0x6c, 0x74, 0x78, 0x7c }) if (a.u32(a.func + f) != b.u32(b.func + f)) yield return $"F+{f:x}: model {a.u32(a.func + f):x}, real {b.u32(b.func + f):x}";
    }
    static long where(Tu l) => l.m.i32(l.m.u32(l.p + 0x2c) + 0x18);
}

/// <summary>FgLowerSwitches 1011b380, SwMdLowerJumpTable 101023f0: the jump through the table, and behind the function the table itself</summary>
public static class FgLowerSwitches {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) { foreach (var x in m.list().ToList()) if (x.op == 0x550) { m.line = x.line; one(m, x); } }

    static void one(Mem m, Tu x) {
        if (m.T(0x107fc) != 0) throw new NotImplementedException("a switch in a function of several pieces");
        var C = new List<long>(); for (long c = m.u32(x.p + 0x40); c != 0; c = m.u32(c + 4)) C.Add(c); Tu to(long c) => m.tu(m.u32(c + 0x18)); var other = m.tu(m.u32(x.p + 0x3c)); bool open = (m.u8(x.p + 0x50) & 2) == 0;
        foreach (long c in C) { long s = m.u32(to(c).p + 0x2c); m.w16(s + 0x47, m.u16(s + 0x47) | 1); }
        var end = m.list().Last(t => t.kind == 0x18); var s0 = new Lowering(m).image(); long four = m.glob(0x103fa868), one = m.glob(0x103fa86c);
        var j = m.make(0x11, Emit.JMP, 0); j.bd |= 1; j.append(m.use(x.src)); j.line = m.line; j.before(x);
        void leads(Tu l) { for (long r = m.u32(l.p + 0x30); r != 0; r = m.u32(r + 4)) if (m.u32(r + 0x10) == j.p) return; Flow.hook(j, l); }
        void entry(Tu l) { var a = m.make(4, 0x506, 0); m.w32(a.p + 0x24, m.u32(l.p + 0x2c)); Emit.put(m, end, Emit.DATA, four, a, m.copy(s0)); } void number(long type, long n) => Emit.put(m, end, Emit.DATA, type, m.num(type, n));
        var table = m.tu(m.u32(x.p + 0x48)); var bytes = m.tu(m.u32(x.p + 0x44)); table.before(end); Flow.hook(j, table); if (!bytes.no) Flow.hook(j, other); foreach (long c in C) leads(to(c)); m.line = end.line; long i = 0;
        if (bytes.no) {
            m.hit("switch: one table"); foreach (long c in C) { for (; i < m.i32(c + 0x10); i++) if (open) { leads(other); entry(other); } else { m.hit("switch: a gap without default"); number(four, 0); } for (; i <= m.i32(c + 0x14); i++) entry(to(c)); }
        } else {
            m.hit("switch: two tables"); var N = new Dictionary<long, long>(); foreach (long c in C) N.TryAdd(to(c).p, N.Count); foreach (var (l, n) in N) { m.w16(l + 0x24, n); entry(m.tu(l)); }
            if (C.Zip(C.Skip(1)).Any(p => m.i32(p.First + 0x14) != m.i32(p.Second + 0x10) - 1)) { if (open) entry(other); else number(four, 0); }
            bytes.before(end); Flow.hook(j, bytes); foreach (long c in C) { for (; i < m.i32(c + 0x10); i++) number(one, N.Count); for (; i <= m.i32(c + 0x14); i++) number(one, N[to(c).p]); }
        }
        x.unhook(); m.w32(x.p + 0x40, 0); x.cut();
    }
}

/// <summary>MdmEnsureNotIllegalEnd 101046e0: no call may be the last instruction; int 3 stands behind it</summary>
public static class MdmEnsureNotIllegalEnd {
    public static void run(Mem m) {
        if (m.T(0x107f4) != 0) throw new NotImplementedException("a function of several pieces"); Tu nop() => Emit.put(m, m.list().Last(), Emit.NOP, m.glob(0x103fa814), m.num(m.glob(0x103fa80c), 3));
        void like(Tu n, Tu x) { m.w32(n.p + 0x1c, m.u32(x.p + 0x1c)); m.w32(n.p + 0x2c, m.u32(x.p + 0x2c)); }
        foreach (var x in m.list().Where(t => t.op == 0x54e).ToList()) { var y = x.prev; while (!y.no && !y.instr && y.kind != 0x19) y = y.prev; if (y.no || y.kind != 0xe) continue; m.hit("end: int 3 behind a call that does not come back"); var n = nop(); n.cut(); n.before(x); like(n, y); }
        // MdmEnsureSegNotIllegalEnd 10105020, from the last tuple backwards
        var last = m.list().Last(); var label = m.tu(0); var t = last; for (; !t.no && !(t.instr && t.op is not (0x54e or 0x54d)); t = t.prev) if (t.kind == 0x1a && label.no) label = t;
        if (!t.no) {
            if (t.kind == 0xe) { m.hit("end: int 3 behind the last call"); var n = nop(); n.cut(); n.after(t); like(n, t); t = n; }
            long r = m.u32(t.p + 0x1c); if (r == 0 || m.u32(r + 4) != 3) return; m.hit("end: int 3 behind a guarded stretch");          // its end has to lie inside the function
        } else m.hit("end: int 3 in an empty function");
        var e = nop(); e.cut(); e.after(!label.no ? label : t.no ? last.prev : t); m.w32(e.p + 0x1c, m.u32(m.func + 0x2c)); m.w32(e.p + 0x2c, 0xffffffff);
    }
}

/// <summary>EncCondCodes 1011b890: the conditions get the numbers of the machine code; the label behind a call that does not come back is needed from outside</summary>
public static class EncCondCodes {
    public static void run(Mem m) {
        var end = m.tu(0); void needed(Tu l) { long s = m.u32(l.p + 0x2c); m.w16(s + 0x47, m.u16(s + 0x47) | 3); }
        foreach (var x in m.list().Skip(1).ToList()) {
            if (x.op == 0x54e) { end = m.tu(m.u32(m.u32(x.src.p + 0x24) + 0x37)); var y = x; while (!y.no && !y.instr) y = y.prev; if (!y.no && FlowGraph.on(y)) { m.hit("end: label behind a way out"); var l = m.label(x, new Bl(m, 0)); needed(l); } }
            else if (x.op != 0x54d && x.kind == 0x11 && (m.u32(x.p + 0x3c) != 0 || FlowGraph.on(x))) m.w8(x.p + 0xf, m.u8(x.p + 0xf) & 0xe0 | m.u8(m.at(ENCODE + 4 * (m.u8(x.p + 0xf) & 0x1f))));
        }
        if (!end.no) needed(end);
    }
    const long ENCODE = 0x10002668;
}

/// <summary>
/// EncProcessSymbols 1011ccc0, the part that changes the list: a label written in the source, until now only a mark (0x59e), becomes a label again, with a copy of its
/// symbol when the first one has its label already (copied code). From here on it counts for the nop at the start and as the end of what stands in front of it
/// </summary>
public static class EncProcessSymbols {
    public static void run(Mem m) {
        foreach (var x in m.list().ToList()) {
            if (x.kind != 0x16 || x.op != 0x59e) continue; long s = m.u32(x.p + 0x28);
            if (m.u32(s + 0x37) != 0) { m.hit("labels: a second copy of a written label"); long copy = m.alloc(0x70); for (int i = 0; i < 0x68; i += 4) m.w32(copy + i, m.u32(s + i)); m.w32(copy + 0x37, 0); s = copy; } else m.hit("labels: a written label");
            var l = m.make(0x1a, 0x590, 0); m.w32(l.p + 0x2c, s); m.w32(s + 0x37, l.p); m.w16(l.p + 0x20, 0); l.after(x); x.remove();
        }
    }
}

/// <summary>SymSetOffsets 1011ab50: the final distances of the variables; F+0x54 for locals, F+0x55 for parameters</summary>
public static class SymSetOffsets {
    public static IEnumerable<string> check(Mem a, Mem b) { foreach (var (x, y) in a.symbols().Zip(b.symbols())) if (x.cls is 3 or 4 or 5 && x.off != y.off) yield return $"place of a variable of class {x.cls}: model {x.off}, real {y.off}"; }
    public static void run(Mem m) {
        long local = unchecked((sbyte)m.u8(m.func + 0x54)), parameter = unchecked((sbyte)m.u8(m.func + 0x55));
        foreach (var s in m.symbols().ToList()) {
            if (s.@base != s || s.cls is not (3 or 4 or 5) || s.cls == 3 && (s.b9 & 0x20) == 0) continue; long fe = m.u32(s.p + 4), d;
            if (s.cls == 3) d = m.i32(s.p + 0x2c) + local; else { d = m.i32(fe + 0x18) + (s.cls == 4 ? local : parameter); m.w32(fe + 0x18, d); }
            for (var p = s; !p.no; p = p.part) p.off += d;
        }
    }
}

/// <summary>MdmEnsureFuncHotPatchable 1011a7f0: the first instruction has two bytes at least</summary>
public static class MdmEnsureFuncHotPatchable {
    public static void run(Mem m) {
        if (m.T(0x123f4) != 0) return; var x = m.list().FirstOrDefault(t => t.instr || t.kind == 0x1a); if (x is null || x.no) return;
        if (x.kind != 0x1a && (Encode.size(m, x) != 1 || x.op is 0x81 or 0x82 or 0x1fd or 0x1fe or 0x212)) return;
        m.hit(x.kind == 0x1a ? "start: nop in front of a label" : "start: nop in front of a single byte"); Emit.put(m, x, Emit.PAD, m.glob(0x103fa824));
    }
}

/// <summary>MdPrepAdjustBranchLength 100c0780: every jump starts in its short form; the length of every instruction</summary>
public static class MdPrepAdjustBranchLength {
    public static IEnumerable<string> check(Mem a, Mem b) => Emit.lengths(a, b);
    public static void run(Mem m) {
        long aligned = m.u32(m.func + 0x74);
        foreach (var x in m.list()) {
            if (x.kind == 0x1a) { m.w8(x.p + 0x24, 0); if (m.u8(m.u32(x.p + 0x2c) + 0x35) is 0x54 or 0x55) throw new NotImplementedException("a label that changes the base register"); continue; }
            if (!x.instr) continue; if (x.kind == 0x11 && !x.label().no) x.op = x.op switch { Emit.JCC => Emit.SHORT_JCC, Emit.JMP => Emit.SHORT_JMP, var o => o };
            long op = x.op; long? plain = op switch { 0x7e => 0x13b, 0x80 => 0x1d4, 0x81 => 0x1fd, 0x82 => 0x212, 0x141 => 0x13d, _ => null }; if (plain is { } p) x.op = p; long n = Encode.size(m, x); if (plain != null) x.op = op; m.w8(x.p + 0x24, n);
        }
        m.w32(m.func + 0x74, aligned);
    }
}

/// <summary>EncSetOffsets 1011bd10: the place of every label; the second time with the padding in front of labels</summary>
public static class EncSetOffsets {
    public static IEnumerable<string> check(Mem a, Mem b) => Emit.lengths(a, b);
    /// <summary>AlignmentWins 101965f0: it pays when the label stands behind the middle of its 16 bytes, or when at most four of the next instructions would fit and not all of them do</summary>
    internal static bool wins(Tu l, long at) {
        if (at > 8) return true; long bytes = 0; int seen = 0, fit = 0;
        for (var x = l.next; !x.no; x = x.next) { long n = x.instr ? x.m.u8(x.p + 0x24) : 0; if (n != 0) { bytes += n; at += n; if (bytes > 16) break; seen++; if (at <= 16) fit++; } if (x.kind is 0x11 or 0x13 or 0xe or 0xf || bytes > 15) break; }
        return seen > fit && fit < 5;
    }
    /// <summary>how many bytes stand in front of a label</summary>
    internal static long gap(Mem m, Tu l, long at) {
        long s = m.u32(l.p + 0x2c), f = m.u16(s + 0x47); if ((f & 4) != 0 && (f & 0x10) == 0 && Emit.aligned(m) && at % 16 > 0 && wins(l, at % 16)) return -at & 0xf;
        return m.u8(s + 0x35) == 2 && !l.next.no && l.next.op == Emit.DATA && l.next.size == 4 ? -at & 3 : 0;
    }
    public static void run(Mem m) {
        Emit.whole(m); long F = m.func, S = m.u32(F), at = -1, start = 0; bool insert = (m.arg[1] & 0xff) != 0, first = false, open = false; void pad(Tu t, long n) { var p = Emit.put(m, t, Emit.PAD, m.glob(0x103e7350)); p.line = 0; m.w8(p.p + 0x24, n); }
        foreach (var x in m.list().ToList()) {
            if (x.instr || x.kind == 0x1f) { at += m.u8(x.p + 0x24); continue; }
            switch (x.kind) {
                case 0x16:
                    if (x.op is 0x595 or 0x596 && first) { m.hit("offsets: end of the prologue"); first = false; m.w32(S + 0x70, at - m.i32(S + 0x18)); } else if (x.op == 0x597) { open = false; m.w32(S + 0x74, at - m.i32(S + 0x18)); }
                    else if (x.op == 0x59c) { long k = m.u32(x.p + 0x28), n = k - at & k - 1; if (n != 0 && insert) pad(x, n); at += n; } else if (x.op == 0x59f) throw new NotImplementedException("a function of several pieces"); break;
                case 0x17:
                    long segment = m.u32(S + 0xc), Fl = m.u32(F + 0xe8) & 0x40000000; bool later = (m.glob(0x103e7f6d) & 0xff) != 0; if (Fl == 0) throw new NotImplementedException("a function that shares its section");
                    start = at = later ? 0 : m.i32(segment + 0x18); if (!later && at != 0) throw new NotImplementedException("a function behind another one"); if (!later) m.w32(S + 0x18, at); first = true; break;
                case 0x18: m.w32(F + 0x6c, at - m.i32(S + 0x18)); if (open) m.w32(S + 0x74, m.u32(F + 0x6c)); break;
                case 0x1a: long g = gap(m, x, at); if (g != 0) { m.hit(g < 4 && m.u8(m.u32(x.p + 0x2c) + 0x35) == 2 ? "offsets: padding in front of a table" : "offsets: padding in front of a label"); if (insert) pad(x, g); at += g; } open = true; m.w32(m.u32(x.p + 0x2c) + 0x18, at); break;
            }
        }
        m.w32(m.tls + 0xdcb0, 0);
    }
}

/// <summary>EncLengthenBranches 1011b560, MdAdjustBranchLength 1011b7e0: jumps that do not reach get the long form, until nothing changes</summary>
public static class EncLengthenBranches {
    public static IEnumerable<string> check(Mem a, Mem b) => Emit.lengths(a, b);
    public static void run(Mem m) {
        Emit.whole(m); long at = 0; var L = m.list().ToList();
        for (long round = 1; ; round++) {
            bool changed = false; long shift = 0;
            foreach (var x in L) {
                if (x.kind == 0x17) at = m.i32(m.u32(m.u32(x.p + 0x28)) + 0x18); else if (x.kind == 0x16) { if (x.op == 0x59c) { long k = m.u32(x.p + 0x28); at = at - 1 + k & ~(k - 1); } }
                else if (x.instr) at += m.u8(x.p + 0x24);
                else if (x.kind == 0x1a) {
                    long s = m.u32(x.p + 0x2c), g = EncSetOffsets.gap(m, x, at); at += g; long old = m.i32(s + 0x18); bool table = m.u8(s + 0x35) == 2 && x.next.op == Emit.DATA && x.next.size == 4; if (old != at && (g != 0 || table)) changed = true;
                    if (g != 0 && !table) { long d = old - at + shift; if (d > 0) shift -= d; if (shift < 0) shift = 0; } m.w32(s + 0x18, at); m.w8(x.p + 0x24, round & 0xff);
                }
                if (x.kind == 0x11 && !x.label().no) {
                    var l = x.label(); long d = m.i32(m.u32(l.p + 0x2c) + 0x18); if (m.u8(l.p + 0x24) != (round & 0xff)) d += shift; d -= at; if (d is >= -0x80 and <= 0x7f || x.op is not (Emit.SHORT_JCC or Emit.SHORT_JMP)) continue;
                    m.hit(round > 1 ? "jumps: longer in a later round" : "jumps: longer"); long before = m.u8(x.p + 0x24); x.op = x.op == Emit.SHORT_JCC ? Emit.JCC : Emit.JMP; long n = Encode.size(m, x); m.w8(x.p + 0x24, n); shift += n - before; at += n - before; changed = true;
                }
            }
            if (!changed) break;
        }
    }
}

/// <summary>UWCreateUnwindInfo 101139a0, only what it does to the list: UWExtendProlog 10114d30 (saves of wrapped registers right behind the prologue belong to it), UWCleanup 10113bb0 (the saves get their plain opcodes); the tables themselves: Tables.cs</summary>
public static class UWCreateUnwindInfo {
    /// <summary>for the function with all its handlers</summary>
    internal static void whole(Mem m) { extend(m); Tables.build(m); foreach (long f in Rgn.functions(m).ToList()) m.on(f, () => clean(m)); }
    static void extend(Mem m) {
        long F = m.func; var mark = m.tu(0); bool plain = true; foreach (var x in m.list()) { if (x.instr) plain = false; if (x.op == 0x595) { mark = x; break; } }
        if (plain && !mark.no && m.u32(F + 0xac) != 0) for (;;) {
            var t = mark.next; while (!t.no && !t.instr) t = t.next; if (t.no || t.op is not (0x7e or 0x141)) break; m.hit("unwind: a wrapped save belongs to the prologue"); m.w32(F + 0xac, m.u32(F + 0xac) & ~Saved.bit(m, t.src.phys.id)); mark.cut(); mark.after(t);
        }
    }
    static void clean(Mem m) {
        foreach (var x in m.list()) if (x.op switch { 0x82 => 0x212, 0x80 => 0x1d4, 0x81 => 0x1fd, 0x16b => 0x16a, 0x7e => 0x13b, 0xfb => 0xfa, 0x141 => 0x13d, _ => 0 } is > 0 and var op) x.op = op;
    }
}

/// <summary>Encode 100c0a30: the bytes of the whole function, jumps with their distances; places filled in by the linker stay open (-1)</summary>
public static class EncodeFunction {
    public const long at = 0x100c0a30;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mem, Dictionary<long, List<int>>> kept = [];
    public static IEnumerable<string> check(Mem a, Mem b) => compare(a, b);
    /// <summary>the bytes of the function and of every function a handler became</summary>
    internal static IEnumerable<string> compare(Mem a, Mem b) { long n = Rgn.functions(a).Count(), k = Rgn.functions(b).Count(); var all = Rgn.functions(b).ToList(); return n != k ? [$"functions: model {n}, real {k}"] : Rgn.compare(a, b, (x, y) => one(x, y, all)); }
    static IEnumerable<string> one(Mem a, Mem b, List<long> whole) {
        if (!kept.TryGetValue(a, out var all) || !all.TryGetValue(a.func, out var K)) yield break; if (a.func != a.arg[0]) b.hit("bytes of a handler compared"); long segment = b.u32(b.u32(b.func) + 0xc), q = b.T(0xca04); while (q != 0 && b.u32(q + 0x18) != segment) q = b.u32(q); if (q == 0) { yield return "no buffer with the bytes"; yield break; }
        long place(long f) => b.i32(b.u32(f) + 0x18); long from = place(b.func), end = whole.Where(f => b.u32(b.u32(f) + 0xc) == segment && place(f) > from).Select(place).DefaultIfEmpty(b.u32(q + 4)).Min(), n = end - from, data = b.u32(q + 0xc) + from; if (n != K.Count) { int i = 0; while (i < Math.Min(K.Count, n) && (K[i] < 0 || K[i] == b.u8(data + i))) i++; string row(Func<int, long> at, long end) => string.Join(" ", Enumerable.Range(Math.Max(0, i - 4), Environment.GetEnvironmentVariable("PV_BYTES") is null ? 16 : 999).Where(j => j < end).Select(j => at(j) < 0 ? "??" : at(j).ToString("x2"))); yield return $"bytes: model {K.Count}, real {n}, from byte {i:x} on: {row(j => K[j], K.Count)} | {row(j => b.u8(data + j), n)}"; yield break; }
        b.hit("bytes compared"); for (int i = 0; i < n; i++) if (K[i] >= 0 && K[i] != b.u8(data + i)) { yield return $"byte {i:x} of {n:x}: model {K[i]:x2}, real {b.u8(data + i):x2}, in {string.Join(" ", K.Skip(i - 4).Take(12).Select(k => k < 0 ? "??" : k.ToString("x2")))} | {string.Join(" ", Enumerable.Range(Math.Max(i - 4, 0), 12).Select(k => b.u8(data + k).ToString("x2")))}"; yield break; }
    }
    public static void run(Mem m) { keep(m); m.w32(m.tls + 0xdcb0, 0); }
    internal static List<int> bytes(Mem m) {
        var K = new List<int>(); long start = m.i32(m.u32(m.func) + 0x18);
        foreach (var x in m.list()) {
            if (!x.instr && x.kind != 0x1f) continue; var c = new Encode(m, x).code.ToList(); K.AddRange(c); if (x.op is not (Emit.SHORT_JCC or Emit.SHORT_JMP or Emit.JCC or Emit.JMP) || x.label().no) continue;
            long d = m.i32(m.u32(x.label().p + 0x2c) + 0x18) - start - K.Count; int n = x.op is Emit.SHORT_JCC or Emit.SHORT_JMP ? 1 : 4; for (int i = 0; i < n; i++) K[K.Count - n + i] = (int)(d >> 8 * i & 0xff);
        }
        return K;
    }
    internal static void keep(Mem m) => kept.GetValue(m, _ => [])[m.func] = bytes(m);
}

/// <summary>EncEmitFunc 1011b9b0 behind the exception parts, up to the unwind tables: jumps, places, padding</summary>
public static class EncEmitFunc {
    public const string until = "UWCreateUnwindInfo";
    public static IEnumerable<string> check(Mem a, Mem b) => Emit.lengths(a, b);
    public static void run(Mem m) {
        Emit.whole(m); if ((m.u32(m.func + 0xe4) & 0x80000) != 0) return; if ((m.u32(m.func + 0xe4) & 0x40) != 0) throw new NotImplementedException("inline assembler"); RgnMdCompleteFunclets.run(m);
        long was = m.T(0xdccc); var all = Rgn.functions(m).ToList(); void each(Action step) { foreach (long f in all) { m.w32(m.tls + 0xdccc, f); m.on(f, step); } m.w32(m.tls + 0xdccc, was); } var a = m.arg.ToArray(); void with(long insert) => m.arg[1] = insert;
        each(() => { m.w32(m.func + 0xe8, m.u32(m.func + 0xe8) | 0x40000000); EncCondCodes.run(m); }); each(() => EncProcessSymbols.run(m)); SymSetOffsets.run(m); MdmEnsureFuncHotPatchable.run(m);
        each(() => { MdPrepAdjustBranchLength.run(m); with(0); EncSetOffsets.run(m); EncLengthenBranches.run(m); }); with(1); each(() => EncSetOffsets.run(m)); m.arg[1] = a[1];
    }
}

/// <summary>dop2_EncodeAndRelated 1011b150: handlers become functions of their own, the tables of the switches, the end, the bytes. Each handler goes through it too (RgnMdCompleteFunclets)</summary>
public static class dop2_EncodeAndRelated {
    public const string until = "UWCreateUnwindInfo";
    public static IEnumerable<string> check(Mem a, Mem b) => Rgn.compare(a, b, EncEmitFunc.check);
    public static void run(Mem m) {
        Emit.whole(m); long e4 = m.u32(m.func + 0xe4); bool piece = (e4 & 0x80000) != 0; void line() => m.w32(m.tls + 0xdcbc, 0); line();
        if ((e4 & 0x5a00000) != 0) {
            if (Chain2.optimizing(m)) { RgnDeadRegionElimination.run(m); line(); } if (!piece) { FlowGraph.minimal(m); if ((e4 & 0xa00000) != 0) { line(); EhSetEhStates.run(m); } line(); RgnMdFindFunclets.run(m); line(); } FgDoLateFlowOpts.go(m, 0); line(); RgnMdPadEh.run(m); line();
        }
        FgLowerSwitches.run(m); line(); if (Chain2.optimizing(m)) MdmEnsureNotIllegalEnd.run(m); line(); EncEmitFunc.run(m); line();
    }
}

/// <summary>MscRemoveAcyclicScopeEntryKills 100822e0: the marks that end the life of locals at the start of their scope stay only inside loops</summary>
public static class MscRemoveAcyclicScopeEntryKills {
    public static void run(Mem m) {
        long F = m.func, f = m.u32(F + 0xe4); if (f >> 31 == 0) return; f &= 0x7fffffff;
        foreach (var b in m.blocks()) foreach (var x in b.list().Where(t => t.op == 0x577 && (m.u8(t.p + 0x3c) & 1) != 0).ToList()) if (b.loop.no) x.cut(); else f |= 0x80000000;
        m.w32(F + 0xe4, f);
    }
}

/// <summary>dop2_PostLowerPreRegAllocGlobalOpts 10081d70: peepholes on the machine instructions, flow graph and loops anew</summary>
public static class dop2_PostLowerPreRegAllocGlobalOpts {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) { m.line = 0; Peeps.run(m); m.w32(m.tls + 0xdcbc, 0); FgBuildFlowGraph.run(m); m.w32(m.tls + 0xdcbc, 0); FgLoopRecog.run(m); MscRemoveAcyclicScopeEntryKills.run(m); m.w32(m.tls + 0xdcbc, 0); }
}
/// <summary>dop2_GlobalRegAlloc 1016a620: ends of functions doubled (for speed), candidates for registers, registers</summary>
public static class dop2_GlobalRegAlloc {
    public static IEnumerable<string> check(Mem a, Mem b) => NColor.check(a, b);
    public static void run(Mem m) {
        if (m.T(0xdd08) != 0 && m.T(0x1073c) != 1) { m.w32(m.tls + 0xdcbc, 0); FgEarlyTailDup.run(m); } m.w32(m.tls + 0xdcbc, 0); if (m.u8(m.tls + 0xf6d8) != 0) return; Globregs.run(m); m.w32(m.tls + 0xdcbc, 0); if (m.u8(m.tls + 0xf6d8) == 0) NColor.run(m); m.w32(m.tls + 0xdcbc, 0);
    }
}

/// <summary>The steps of EmitFunction 10093810 one after the other, every model working on what the last one left; compared are the bytes, where Encode 100c0a30 returns</summary>
static class ToBytes {
    /// <summary>`step` = the first one that runs, `until` = the first one that does not</summary>
    internal static void from(Mem m, int step, int until = 99) {
        if (!Chain2.optimizing(m)) throw new NotImplementedException("without optimization");
        static Action<Mem> each(Action<Mem> step) => m => { long was = m.T(0xdccc); foreach (long f in Rgn.functions(m).ToList()) { m.w32(m.tls + 0xdccc, f); m.on(f, () => step(m)); } m.w32(m.tls + 0xdccc, was); };
        Action<Mem>[] A = [dop2_Codegen.run, dop2_PostLowerPreRegAllocGlobalOpts.run, dop2_GlobalRegAlloc.run, dop2_CodegenUpdate.run, dop2_PostCodegenFlowOpts.run, dop2_CodegenFinish.run, dop2_FinalFlowOpts.run, dop2_PreEncode.run, dop2_EncodeAndRelated.run, UWCreateUnwindInfo.whole, each(EncodeFunction.keep)];
        foreach (var a in A.Take(until).Skip(step)) { a(m); m.watch?.Invoke("behind " + a.Method.DeclaringType!.Name); }
    }
}
public static class BytesFromLowering { public const long at = 0x100971a0; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true; public static void run(Mem m) => ToBytes.from(m, 0); public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b)); }
public static class BytesFromMachineCode { public const long at = 0x10081d70; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true; public static void run(Mem m) => ToBytes.from(m, 1); public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b)); }
public static class BytesFromRegisters { public const long at = 0x10092120; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true; public static void run(Mem m) => ToBytes.from(m, 3); public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b)); }
public static class BytesFromFrame { public const long at = 0x10091c10; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true; public static void run(Mem m) => ToBytes.from(m, 4); public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b)); }
/// <summary>The same chain stopped earlier, with the whole list compared: in front of the register allocator, and behind it</summary>
public static class ListBeforeRegisters { public const long at = 0x100971a0; public const string until = "dop2_GlobalRegAlloc"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 0, 2); public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(NColor.symbols(a, b)); }
public static class ListBehindRegisters { public const long at = 0x100971a0; public const string until = "dop2_CodegenUpdate"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 0, 3); public static IEnumerable<string> check(Mem a, Mem b) => NColor.check(a, b); }
public static class ListBehindFrame { public const long at = 0x100971a0; public const string until = "dop2_PostCodegenFlowOpts"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ListBehindLateFlow.marks(a, b)); public static void run(Mem m) => ToBytes.from(m, 0, 4); }
public static class ListBehindFlow { public const long at = 0x100971a0; public const string until = "dop2_CodegenFinish"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ListBehindLateFlow.marks(a, b)); public static void run(Mem m) => ToBytes.from(m, 0, 5); }
public static class ListBehindFinish { public const long at = 0x100971a0; public const string until = "dop2_FinalFlowOpts"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ListBehindLateFlow.marks(a, b)); public static void run(Mem m) => ToBytes.from(m, 0, 6); }
public static class ListBehindLateFlow { public const long at = 0x100971a0; public const string until = "FgCodeMotion"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(marks(a, b));
    /// <summary>what the flow steps ask besides the list: marks of instructions, class and marks of labels, switches of the function</summary>
    internal static IEnumerable<string> marks(Mem a, Mem b) {
        int i = 0; foreach (var (x, y) in a.list().Zip(b.list())) {
            i++; if (x.bd != y.bd) yield return $"{i} {x.op:x} marks: model {x.bd:x}, real {y.bd:x}"; string leaves(Tu z) => string.Join(" ", z.srcs().Append(z.m.tu(0)).Concat(z.dsts()).Select(o => o.no ? "|" : $"{o.kind:x}:{o.type:x}:{(o.kind is 0xb or 6 ? o.kind == 6 ? o.aset + (o.msym.no ? 0 : 1000000 * o.msym.id) + (z.m.u32(o.p + 0x3c) << 40) : z.m.u32(o.p + 0x24) : o.kind == 0xa ? 0 : o.kind == 1 ? o.sym.id : 0):x}{(o.kind is 1 or 2 ? $"/{o.sym.cls}/{o.sym.@base.id}/{o.sym.off}/{o.sym.size}/{o.sym.type:x}/{o.sym.@base.b9:x}" : "")}:{o.fl & ~0x40L:x}")); if (x.instr && y.instr && leaves(x) != leaves(y)) yield return $"{i} {x.op:x} operands: model {leaves(x)}, real {leaves(y)}";
            if (x.instr && y.instr && x.op is > 0 and < 0x4f5 && y.op == x.op && Encode.size(a, x) is var n && Encode.size(b, y) is var k && n != k) yield return $"{i} {x.op:x} length: model {n}, real {k}";
            if (x.kind != 0x1a || y.kind != 0x1a) continue; long p = a.u32(x.p + 0x2c), q = b.u32(y.p + 0x2c);
            foreach (long f in new[] { 0x35L, 0x47 }) if (a.u8(p + f) != b.u8(q + f)) yield return $"{i} label +{f:x}: model {a.u8(p + f):x}, real {b.u8(q + f):x}";
        }
        foreach (long f in new[] { 0xdd08L, 0xdd28, 0xdcf4, 0x123f4, 0xdd18, 0xdd44 }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f):x}, real {b.T(f):x}"; foreach (long f in new[] { 0x5cL, 0xa2, 0xe4, 0xe8 }) if (a.u32(a.func + f) != b.u32(b.func + f)) yield return $"function +{f:x}: model {a.u32(a.func + f):x}, real {b.u32(b.func + f):x}";
    }
    public static void run(Mem m) { ToBytes.from(m, 0, 6); m.w32(m.tls + 0xdcbc, 0); FgDoLateFlowOpts.go(m, 2); m.w32(m.tls + 0xdcbc, 0); } }
public static class ListBehindMotion { public const long at = 0x100971a0; public const string until = "MdmOptimizeProlog"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ListBehindLateFlow.marks(a, b)); public static void run(Mem m) { ListBehindLateFlow.run(m); if ((m.u32(m.func + 0xe4) & 0x4a00000) == 0) FgCodeMotion.run(m); m.w32(m.tls + 0xdcbc, 0); } }
public static class ListBehindFinalFlow { public const long at = 0x100971a0; public const string until = "MscClean"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ListBehindLateFlow.marks(a, b)); public static void run(Mem m) { ToBytes.from(m, 0, 7); } }
public static class ListBehindClean { public const long at = 0x100971a0; public const string until = "Schedule"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ListBehindLateFlow.marks(a, b)); public static void run(Mem m) { ListBehindFinalFlow.run(m); m.w32(m.tls + 0xdcbc, 0); MscClean.run(m); m.w32(m.tls + 0xdcbc, 0); } }
public static class ListBehindSchedule { public const long at = 0x100971a0; public const string until = "LoFinalRunAtEnd"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(ListBehindLateFlow.marks(a, b)); public static void run(Mem m) { ListBehindClean.run(m); if ((m.u32(m.func + 0xe4) & 0x4a00000) == 0 && (m.u32(m.T(0x850) + 0x394) & 0x4000000) == 0) Schedule.run(m); m.w32(m.tls + 0xdcbc, 0); } }
public static class ListAtTheEnd { public const long at = 0x100971a0; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b); public static void run(Mem m) => ToBytes.from(m, 0, 8); }
/// <summary>From the new alias sets on (the end of ItfFuncInterf2 100ddd30), through the rest of dop2_PreLowerGlobalOpts; ReadFunction 10094830 then takes the marks 0x5b0 to 0x5b5 out, ProcessFunction 10095cf0 calls dop2_Codegen</summary>
static class Between {
    /// <summary>What stands between GlobalOptimize and the register candidates: SymGarbageCollection 10090610, the steps up to ItfFuncInterf2, and ItfFuncInterf2 1004fff0 itself: it writes a summary for the functions that call this one, and changes only calls of the function to itself</summary>
    internal static void behind(Mem m) {
        m.line = 0; NColCanon.garbage(m); ChainToAlias.run(m); m.line = 0; ItfFuncInterf2.run(m);
    }
    internal static void run(Mem m) { ChainToLower.run(m); foreach (var x in m.list().Where(x => x.kind == 0x16 && x.op is >= 0x5b0 and <= 0x5b5).ToList()) { m.hit("a mark 5b0..5b5 goes"); x.remove(); } }
}
public static class ListBeforeCodegen { public const long at = ChainToLower.at; public const string until = "dop2_Codegen"; public const bool chain = true; public static void run(Mem m) => Between.run(m); public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(State.compare(a, b)); }
public static class BytesFromAliases { public const long at = ChainToLower.at; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true; public static void run(Mem m) { Between.run(m); ToBytes.from(m, 0); } public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b)); }
public static class BytesFromValueTable { public const long at = 0x100a4b80; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true; public static void run(Mem m) { ChainFromTable.run(m); Between.behind(m); Between.run(m); ToBytes.from(m, 0); } public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b)); }
public static class BytesFromOptimizer { public const long at = 0x1009c270; public const string until = "SymbolEmission::CreateEHTables:leave"; public const bool only = true, chain = true; public static void run(Mem m) { GlobalOptimize.run(m); Between.behind(m); Between.run(m); ToBytes.from(m, 0); } public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.compare(a, b).Concat(Tables.compare(a, b)); }
public static class ListFromValueTable { public const long at = 0x100a4b80; public const string until = "ItfFuncInterf2"; public const bool chain = true; public static void run(Mem m) { ChainFromTable.run(m); m.line = 0; NColCanon.garbage(m); ChainToAlias.run(m); } public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(State.compare(a, b)); }
public static class LoweringFromValueTable { public const long at = 0x100a4b80; public const string until = "dop2_Codegen"; public const bool chain = true; public static void run(Mem m) { ChainFromTable.run(m); Between.behind(m); Between.run(m); } public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b).Concat(State.compare(a, b)); }
public static class RawFromValueTable { public const long at = 0x100a4b80; public const string until = "dop2_PostLowerPreRegAllocGlobalOpts"; public const bool chain = true; public static void run(Mem m) { ChainFromTable.run(m); Between.behind(m); Between.run(m); ToBytes.from(m, 0, 1); } public static IEnumerable<string> check(Mem a, Mem b) => NColor.symbols(a, b).Concat(State.compare(a, b)); }
public static class RegistersFromValueTable { public const long at = 0x100a4b80; public const string until = "dop2_CodegenUpdate"; public const bool chain = true; public static void run(Mem m) { ChainFromTable.run(m); Between.behind(m); Between.run(m); ToBytes.from(m, 0, 3); } public static IEnumerable<string> check(Mem a, Mem b) => NColor.symbols(a, b).Concat(State.compare(a, b)); }
public static class EndFromValueTable { public const long at = 0x100a4b80; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static void run(Mem m) { ChainFromTable.run(m); Between.behind(m); Between.run(m); ToBytes.from(m, 0, 8); } public static IEnumerable<string> check(Mem a, Mem b) => NColor.symbols(a, b).Concat(State.compare(a, b)); }
