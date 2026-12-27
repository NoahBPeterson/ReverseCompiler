using System.Text;
namespace model;

/// <summary>Fourth part of ItfBuildInterference 10052840: what the function does for its callers, the final number of every place, the table of numbers that touch, the end of the scopes (ch05.md 05.9, 05.3)</summary>
public sealed partial class Interference {
    // ---------------------------------------------------------------- 05.9.1, 05.9.2: the summary for callers
    long node => m.u32(m.u32(m.func) + 0x58); IEnumerable<Sy> given_ { get { for (long a = m.u32(entry.p + 0x2c); a != 0; a = m.u32(a + 4)) yield return m.sy(m.u32(a + 0x24)); } }
    /// <summary>a pointer parameter whose address nobody takes and whose value has not gone outside</summary>
    bool judged(Sy v) => (v.b9 & 2) == 0 && v.@base.part.no && fe(v) is var f && pointer(f) && !defs[m.u32(info(v) + 4)].outside;

    /// <summary>ItfFlagParamsGoingGlobal 10051b90: which pointer parameters stay inside. A value is outside when a copy of it is</summary>
    void inside() {
        bool hidden = m.u32(m.func + 4) != 0; if (!given_.Any(judged)) { if (hidden) { long s = m.emptySet(5); m.put(s, 0); m.w32(node + 0x64, s); } return; }
        for (bool more = true; more;) { more = false; for (long d = first; d < total; d++) if (m.has(T(0xec88), d) && defs[d].copied is { } c) foreach (int k in c.all()) if (!m.has(T(0xec88), k)) { m.put(T(0xec88), k); more = true; } }
        var W = new Queue<int>(); for (int d = (int)first; d < total; d++) if (defs[d].outside) W.Enqueue(d); while (W.TryDequeue(out int d)) if (defs[d].copied is { } c) foreach (int k in c.all()) if (!defs[k].outside) { m.hit("summary: a copy goes outside"); defs[k].outside = true; W.Enqueue(k); }
        long stays = m.emptySet(5); if (hidden) m.put(stays, 0); int n = hidden ? 1 : 0; foreach (var v in given_) { if (judged(v)) m.put(stays, n); n++; } m.w32(node + 0x64, stays);
    }

    /// <summary>ItfSummarizeFuncInterf 1004f680: what is written and read through which parameter, and whether anything outside is</summary>
    void summary() {
        long hidden = m.u32(m.func + 4); var result = hidden == 0 ? m.sy(0) : m.sy(m.u32(own(hidden) + 8)); bool given = !result.no; int start = given ? 1 : 0; var P = given_.Select(v => v.@base).ToList();
        long kills = m.emptySet(5), reads = m.emptySet(5), returned = m.emptySet(5), F = m.u32(m.func); m.w32(node + 0x6c, kills); m.w32(node + 0x70, reads); m.w32(node + 0x68, returned);
        int n = start + P.Count; var through = new HashSet<long>(); set(0xecd4, n); if (n > 0) { long t = m.alloc(n * 4); set(0xecd0, t); for (int i = 0; i < n; i++) m.w32(t + i * 4, m.emptySet(0)); } void reached(int k, long number) => m.put(m.u32(T(0xecd0) + k * 4), number);
        if (given) { foreach (var r in of(result)) { through.Add(r.number); reached(0, r.number); } m.put(kills, 0); m.put(returned, 0); m.put(reads, 0); }
        for (int i = 0; i < P.Count; i++) {
            var v = P[i]; int k = start + i; if (!pointer(fe(v))) continue; void both() { m.put(kills, k); m.put(reads, k); }
            if ((m.u32(F + 0x20) & 0x400) != 0 || (v.b9 & 2) != 0 || !v.part.no) { both(); continue; }
            long d = entered(v); if (m.has(T(0xec88), d)) m.put(returned, k); bool killed = m.has(T(0xec94), d), read = m.has(T(0xec98), d); if (killed) m.put(kills, k); if (read) m.put(reads, k);
            var mine = definitions(v); long stays = m.u32(node + 0x64);
            if (stays == 0 || !m.has(stays, k)) both(); else if (!(killed && read)) for (long x = first; x < total; x++) if (!mine[x] && defs[x].copied is { } c && c.copy().and(mine).count > 0) { m.hit("summary: another variable copies the parameter"); both(); break; }
            if (mine.all().Any(x => defs[x].at is { } t && m.u8(t.p + 0x25) == 0 && !(t.op == COPY && tied(t.src) && t.src.sym.def is { op: 0x52c } a && a.src.kind == 2 && a.src.sym == v))) { m.hit("summary: a parameter that is changed"); continue; }
            foreach (var r in of(v)) { through.Add(r.number); reached(k, r.number); } foreach (var r in several) { if (r.defs.copy().and(mine).count > 0) through.Add(r.number); reached(k, r.number); }
        }
        long far = T(0xec84); bool foreign(long k) => k < T(0xec68) || k >= T(0xec2c) && !through.Contains(k);
        for (long a = T(0xecd8); a != 0; a = m.u32(a)) { var L = m.members(m.u32(a + 8)).ToList(); bool all = L.Any(foreign), some = m.has(far, m.u32(a + 4)); if (L.Any(k => m.has(far, k))) { some = true; m.put(far, m.u32(a + 4)); } m.w8(a + 0x10, m.u8(a + 0x10) & 0xfc | (all ? 1 : 0) | (some ? 2 : 0)); }
        bool written = false, seen = false, global = false, looked = false;
        void place(long k, ref bool unknown, ref bool outer) {
            if (k < T(0xec68)) { unknown = true; return; } if (k < T(0xec2c)) return;
            if (T(0xecdc) != 0 && m.has(T(0xecdc), k)) { long a = T(0xecd8); while (a != 0 && m.u32(a + 4) != k) a = m.u32(a); long w = a == 0 ? 3 : m.u8(a + 0x10); unknown |= (w & 1) != 0; outer |= (w & 2) != 0; } else if (!through.Contains(k)) unknown = true; else outer |= m.has(far, k);
        }
        bool assumed = false;
        foreach (var x in code) {
            if (x.op == 0x58d) { assumed = !assumed; continue; } if (assumed || x.kind == 0xe && x.callee() == F) continue; if (T(0x1073c) == 1) throw new NotImplementedException("alias sets: a profile is made");
            if (m.u8(x.p + 0x24) == 0) foreach (var o in x.dsts()) { if (o.kind is 6 or 2 && (o.fl & 0x100) != 0) written = true; if (o.kind == 6) place(o.aset, ref written, ref global); else if (o.kind == 0xb) place(m.u32(o.p + 0x24), ref written, ref global); else if (o.kind == 2) global |= o.sym.cls is 7 or 8; }
            if (m.u8(x.p + 0x25) == 0) foreach (var o in x.srcs()) { if (o.kind is 6 or 2 && (o.fl & 0x100) != 0) global = true; if (o.kind == 6) place(o.aset, ref seen, ref looked); else if (o.kind == 0xb) place(m.u32(o.p + 0x24), ref seen, ref looked); else if (o.kind == 2) looked |= o.sym.cls is 7 or 8; }
        }
        m.w8(node + 0x89, m.u8(node + 0x89) & 0x7c | (written ? 0 : 1) | (seen ? 0 : 2) | (written || global ? 0 : 0x80)); m.w8(node + 0x8a, m.u8(node + 0x8a) & 0xfe | (seen || looked ? 0 : 1)); m.line = 0;
    }

    // ---------------------------------------------------------------- 05.9.5: the shape of an address
    /// <summary>GetShapeAndOffset 10055b00: which variables and factors stand in an address (as text), and its constant part. False: not known</summary>
    bool form(Tu t, StringBuilder to, ref int off, ref int variables) {
        bool text(char c, string s) { if (to.Length + 1 + s.Length > 0x1fe) return false; to.Append(c).Append(s); return true; }
        if (t.kind == 7) { off = unchecked((int)t.val); return true; } if (t.kind == 3) return text('A', $"{number(record(t.sym))}"); if (t.kind is not (1 or 2)) return false; var d = t.sym.def;
        if (d.no) { if (!tracked(t.sym)) return false; variables++; return text('S', $"{m.u32(info(t.sym) + 4)}"); }
        if (d.op == 0x514) return d.dst.cls is >= 1 and <= 4 && d.src.cls is >= 1 and <= 4 && d.src.size <= d.dst.size && form(d.src, to, ref off, ref variables);
        if (d.op is not (0x52c or 0x52d or 0x52e)) { if (d.op == 0x553 && m.T(0x123f4) != 0) throw new NotImplementedException("managed code"); return false; }
        Tu a = d.src, b = a.next; bool l = a.kind == 7, r = b.kind == 7; if (d.op == 0x52d && l) return false; int x = 0, y = 0; if (!form(a, to, ref x, ref variables) || !form(b, to, ref y, ref variables)) return false; char sign;
        unchecked {
            if (d.op == 0x52c) { off = x + y; if (l || r) return true; sign = '+'; } else if (d.op == 0x52d) { off = x - y; if (l || r) return true; sign = '-'; } else { if (l || r) { off = x * y; if (!(l && r) && !text('C', $"{(l ? x : y)}")) return false; } else if ((x | y) != 0) return false; sign = '*'; }
        }
        if (to.Length == 0x1ff) return false; to.Append(sign); return true;
    }

    // ---------------------------------------------------------------- 05.9.4: the final numbers
    /// <summary>a piece "text + offset, size bytes" of what a number stands for. `same`: which text, 0 for a plain pointer</summary>
    sealed class Part { public string? text; public long same, off, size, number; }
    /// <summary>MapPointsAtSets 100541f0</summary>
    void places() {
        long count = T(0xec48), own_ = T(0xec2c), low = T(0xec68), spare = T(0xec40); var parts = new Dictionary<long, List<Part>>(); var at = new Dictionary<long, Part>(); var changed = new HashSet<long>(); long made = 0; bool full = false;
        foreach (var x in code) {
            if (x.op == 0x525) foreach (var o in x.dsts()) if (o.kind == 2 && o.sym.def.no && record(o.sym) != 0) take(o.sym);
            if (x.op == 0x524 || x.op is 0x525 or 0x583 && x.src.cls is 6 or 7) { var o = x.src; if (o.kind == 2 && o.sym.def.no && !(o.sym.cls == 3 && (o.sym.bb & 8) != 0) && m.T(0x123ec) == 0 && record(o.sym) != 0) { m.hit("numbers: a struct as a whole"); take(o.sym); } }
            full |= made >= 0x17b8 - count;
            for (int part = 0; part < 2; part++) foreach (var o in part == 0 ? x.dsts() : x.srcs()) {
                if (o.kind != 6) continue; m.w32(o.p + 0x24, 0); m.w32(o.p + 0x18, 0); if (full) continue; long n = o.aset; int index = 0;
                if (n < own_) { if (n < low || !tied(o.@base) || (index = (int)m.u8(o.@base.sym.def.p + 0x24)) == 0) continue; } else if ((o.fl & 0x200) != 0) continue;
                var s = new StringBuilder(); int off = 0, variables = 0; if (!form(o.@base, s, ref off, ref variables)) continue; if (n < own_) { if (s.Length + 2 >= 0x1ff) continue; m.hit("numbers: a piece of an array"); s.Append('V').Append((char)index); variables++; }
                string t = s.ToString(); bool plain = variables == 1 && t[0] == 'S' && t.Skip(1).All(char.IsAsciiDigit); long place = unchecked(off + (int)o.disp), size = o.size; parts.TryGetValue(n, out var L); Part? e = null; string? name = null; long same = 0;
                if (!plain) { if (L is not null) { if (L.FirstOrDefault(z => z.text == t) is { } z) { name = z.text; same = z.same; } else same = L.Max(z => z.same) + 1; } }
                if (plain || name is not null) { int k = L is null ? -1 : L.FindIndex(z => z.text == name && z.off == place && z.size == size); if (k >= 0) at[o.p] = e = L![k]; if ((k >= 0 ? k : L?.Count ?? 0) >= 0x60) { m.hit("numbers: too many pieces"); continue; } } else name = t;
                if (e is null) { if (L is null) parts[n] = L = []; made++; L.Insert(0, e = new() { text = name, same = same, off = place, size = size }); at[o.p] = e; if (!plain) m.hit("numbers: a shape with a text"); } if (part == 0) changed.Add(n);
            }
        }
        // equal sets share a number; what is only read is not split
        long added = 0; var renamed = new Dictionary<long, long>(); var known = new List<(long number, string bits, bool floats, bool pointers)>(); string words(long s) { var t = new StringBuilder(); for (long i = 0, n = (m.u32(s + 4) >> 8) + 63 >> 6; i < n * 2; i++) t.Append(m.u32(m.u32(s) + i * 4)).Append(' '); return t.ToString(); }
        bool apart(long n) => T(0xecf0) != 0 && m.has(T(0xecf0), n);
        for (long i = 7; i < count; i++) {
            if (bits(i) == 0 || i == spare) continue; if (parts.TryGetValue(i, out var L)) if (changed.Contains(i)) foreach (var e in L) e.number = count + added++; else parts.Remove(i);
            if (i < own_ && i >= low) continue; string w = words(bits(i)); bool f = m.has(T(0xec04), i), p = m.has(T(0xec08), i); int k = known.FindIndex(z => z.floats == f && z.pointers == p && !apart(z.number) && z.bits == w);
            if (k < 0 || apart(i)) { known.Insert(0, (i, w, f, p)); continue; }
            long to = known[k].number; m.hit("numbers: equal sets"); renamed[i] = to; for (long q = 0; q < T(0xecd4); q++) { long s = m.u32(T(0xecd0) + q * 4); if (m.has(s, i)) m.put(s, to); } list(i, 0); bits(i, 0);
        }
        set(0xebc4, count - 1 + added); long room = added == 0 ? 10 : (added >> 2) + added, table = m.alloc(room * 16), names = own_, row = table; set(0xec20, room); set(0xec1c, table);
        for (long k = low; k < count; k++) if (parts.TryGetValue(k, out var L)) { names++; foreach (var e in L) { m.w32(row, renamed.GetValueOrDefault(k, k)); m.w32(row + 4, e.same + names); m.w32(row + 8, e.size); m.w32(row + 0xc, e.off); row += 16; } names += L.Max(e => e.same); }
        set(0xec9c, names); long memory = T(0xec00), variable = T(0xebfc); foreach (long g in new[] { 0x103e7a94L, 0x103e7a98 }) { long k = number(m.glob(g)); m.put(memory, k); m.put(variable, k); }
        var values = new HashSet<long>();
        foreach (var x in code) {
            m.w8(x.p + 0x24, 0); if (x.op == 0x555) throw new NotImplementedException("alias sets: inline assembler");
            for (int part = 0; part < 2; part++) {
                var here = new HashSet<long>();
                foreach (var o in (part == 0 ? x.dsts() : x.srcs()).ToList()) {
                    if (o.kind is 1 or 2 or 3) {
                        var v = o.sym.@base; long f = fe(v); if (v.cls is 7 or 8 || (v.b9 & 2) != 0) m.put(variable, number(f));
                        if (f != 0 && (m.u32(f + 0x20) & 0x80) != 0 && (v.bb & 0x80) != 0) foreach (long key in initial(f)) if (values.Add(key) && keyed(key) is var g && g != 0 && number(g) is var k && k != 0) { m.hit("numbers: an address in a constant table"); m.put(variable, k); }
                    } else if (o.kind == 6) {
                        long n = o.aset; if (parts.ContainsKey(n) && at.TryGetValue(o.p, out var e)) n = e.number; else if (renamed.TryGetValue(n, out long r)) n = r; o.aset = n; if (n >= count) m.put(memory, m.u32(table + (n - count) * 16)); m.put(memory, n);
                    } else if (o.kind == 0xb) {
                        long n = m.u32(o.p + 0x24); if (renamed.TryGetValue(n, out long r)) m.w32(o.p + 0x24, n = r); if (x.kind != 0x12 && here.Contains(n)) { m.hit("numbers: a set stands twice"); if (part == 0) x.dropDst(o); else x.drop(o); } else { here.Add(n); m.put(memory, n); }
                    }
                }
            }
        }
        foreach (long s in new[] { variable, memory }) foreach (long k in m.members(s).ToList()) m.put(T(0xebf8), k);
    }
    /// <summary>the front-end record with this key, when the function has a symbol for it</summary>
    long keyed(long key) { for (long e = m.u32(m.tls + 0x858 + (key & 0x3ff) * 4); e != 0; e = m.u32(e)) if (m.u32(m.u32(e + 4) + 0x28) == key && m.u32(e + 8) != 0) return m.u32(e + 4); return 0; }
    /// <summary>ItfGetInitValues 1012d2d0: the keys of all variables whose address stands in the initial value, also through other constant tables. An answer kept from an earlier function is taken as it is</summary>
    HashSet<long> initial(long f, HashSet<long>? into = null) {
        for (long r = m.glob(0x103e7aa0 + (m.u32(f + 0x28) & 0xff) * 4); r != 0; r = m.u32(r + 8)) if (m.u32(r) == f) { var K = into ?? []; K.UnionWith(m.members(m.u32(r + 4))); return K; }
        into ??= []; long v = m.u32(f + 0x37); if (v == 0 || m.u32(v) != 0) return into;
        while ((v = m.u32(v + 4)) != 0) if (m.u32(v) == 2 && keyed(m.u32(v + 8)) is var g && g != 0 && data(g) && into.Add(m.u32(g + 0x28)) && (m.u32(g + 0x20) & 0x80) != 0 && (m.u8(m.u32(own(g) + 8) + 0xb) & 0x80) != 0) initial(g, into);
        return into;
    }

    // ---------------------------------------------------------------- 05.9.6, 05.9.7
    /// <summary>BuildPasTypeTables 10052730, BuildPASLists 10052670, BuildPASListForIndex 100de1f0</summary>
    void touching() {
        long n = T(0xec48), top = T(0xebc4), f = m.alloc(n), p = m.alloc(n); for (long i = 0; i < n; i++) if (m.has(T(0xec04), i)) m.w8(f + i, 1); else if (m.has(T(0xec08), i)) m.w8(p + i, 1); set(0xec0c, f); set(0xec10, p);
        long room = top + 1 + (top >> 2), t = m.alloc(room * 4); set(0xebd0, room); set(0xebc8, t); long low = T(0xec68), high = T(0xec2c); bool used(long i) => m.has(T(0xebf8), i) && (i >= n || bits(i) != 0); bool variable(long i) => i >= low && i < high; var U = new List<long>(); for (long i = 1; i <= top; i++) if (used(i)) U.Add(i);
        long of(long i) { long s = m.u32(t + i * 4); if (s == 0) m.w32(t + i * 4, s = m.emptySet(0)); return s; }
        for (int i = 0; i < U.Count; i++) { long s = of(U[i]); m.put(s, U[i]); for (int k = i + 1; k < U.Count; k++) if (!(variable(U[i]) && variable(U[k])) && m.meets(U[i], U[k])) { m.put(s, U[k]); m.put(of(U[k]), U[i]); } }
    }

    // ---------------------------------------------------------------- 05.3.4, 05.3.5
    /// <summary>StkIsScopeSensitiveLocal 100cc8f0: a local bigger than 16 bytes whose address is taken</summary>
    bool sensitive(Sy v) { v = v.@base; return fe(v) != 0 && v.cls == 4 && (v.b9 & 2) != 0 && !new[] { 0x103f3398L, 0x103f339c, 0x103f33a0 }.Any(g => (m.glob(g) & 0x1ffff) == (v.type & 0x1ffff)) && !((v.type >> 12 & 0x1f) is 0xc or 0xd or 0xe && (v.type & 0xfff) <= 16) && v.size > 16; }
    /// <summary>ItfRemoveScopes 100cc6d0: at the start of its scope such a variable is "undefined here"; the marks go</summary>
    void unscope() {
        foreach (var t in m.list().ToList()) {
            if (t.kind != 0x16) continue; m.line = m.u16(t.p + 0x20);
            if (t.op == OPEN && t.prev.op != 0x592) for (long a = m.u32(t.p + 0x28); a != 0; a = m.u32(a)) {
                long f = m.u32(a + 4); var v = m.sy(m.u32(own(f) + 8)); if (v.no || !sensitive(v) || !m.has(variables_, number(f))) continue; m.hit("scopes: undefined at the start");
                var x = m.make(0x14, 0x577, m.glob(0x103e7a9c)); x.bd |= 1; x.line = m.line; m.w8(x.p + 0x3c, 1); var before = t.prev; while (!before.no && !before.instr) before = before.prev; var behind = t.next; while (!behind.no && !behind.instr) behind = behind.next;
                Tu to = m.tu(0); if (!behind.no && behind.kind == 0x11 && !before.no && before.op == 0x53d) { to = behind.next; while (!to.no && !to.instr) to = to.next; } if (to.no) x.after(t); else { m.hit("scopes: undefined behind the branch"); x.before(to); }
                var o = m.make(2, m.reads(v), v.type); o.sym = v; x.appendDst(o); x.type = v.type; m.w32(m.func + 0xe4, m.u32(m.func + 0xe4) | 0x80000000);
            }
            if (t.op is OPEN or CLOSE) t.remove();
        }
        m.line = 0;
    }
    long variables_ => T(0xebfc);

    /// <summary>from the sets to the end of the scopes</summary>
    public void fourth() {
        if (m.glob(0x103e5f30) != 0 && T(0xdd00) == 0) { inside(); summary(); set(0xebcc, 1); foreach (long f in new[] { 0xec88L, 0xec94, 0xec98 }) set(f, 0); }
        places(); touching(); for (long a = T(0xec80); a != 0; a = m.u32(a)) m.tu(m.u32(a + 4)).remove(); set(0xec80, 0); assumptions(false); unscope(); set(0xebc0, 1);
    }
}

/// <summary>four parts, up to ItfCSERefineInfo 100a42e0</summary>
public static class InterferenceMap {
    public const long at = 0x10052840; public const string until = "ItfCSERefineInfo"; public const bool chain = true;
    public static void run(Mem m) { var i = new Interference(m); i.begin(); i.second(); i.third(); i.fourth(); Interference.kept.AddOrUpdate(m, i); }
    public static IEnumerable<string> check(Mem a, Mem b) => tables(a, b);
    internal static IEnumerable<string> tables(Mem a, Mem b) {
        foreach (long f in new[] { 0xec48L, 0xebc4, 0xec9c, 0xec20, 0xebd0, 0xecd4, 0xebcc, 0xebc0, 0xec80 }) if (a.T(f) != b.T(f)) yield return $"T+{f:x}: model {a.T(f):x}, real {b.T(f):x}";
        static string set(Mem m, long s) => s == 0 ? "" : string.Join(" ", m.members(s)); foreach (long f in new[] { 0xebf8L, 0xebfc, 0xec00, 0xec84 }) if (set(a, a.T(f)) is var x && set(b, b.T(f)) is var y && x != y) yield return $"set T+{f:x}: model {x}, real {y}";
        long n = b.T(0xec48), top = b.T(0xebc4); static string row(Mem m, long i) { long r = m.T(0xec1c) + i * 16; return $"{m.u32(r)} root {m.u32(r + 4)} size {m.u32(r + 8)} at {m.i32(r + 0xc)}"; }
        for (long i = 0; i <= top - n; i++) if (row(a, i) is var x && row(b, i) is var y && x != y) yield return $"piece {n + i}: model {x}, real {y}";
        static string touch(Mem m, long k) => set(m, m.u32(m.T(0xebc8) + k * 4)); for (long k = 1; k <= top; k++) if (touch(a, k) is var x && touch(b, k) is var y && x != y) yield return $"{k} touches: model {x}, real {y}";
        for (long k = 0; k < n; k++) { string x = InterferenceSets.list(a, a.u32(a.T(0xebf0) + k * 4)), y = InterferenceSets.list(b, b.u32(b.T(0xebf0) + k * 4)); if (x != y) yield return $"list {k}: model {x}, real {y}"; if (a.u8(a.T(0xec0c) + k) != b.u8(b.T(0xec0c) + k) || a.u8(a.T(0xec10) + k) != b.u8(b.T(0xec10) + k)) yield return $"{k}: only floats or only pointers"; }
        for (long k = 0; k < b.T(0xecd4); k++) if (set(a, a.u32(a.T(0xecd0) + k * 4)) is var x && set(b, b.u32(b.T(0xecd0) + k * 4)) is var y && x != y) yield return $"through parameter {k}: model {x}, real {y}";
        long p = a.u32(a.u32(a.func) + 0x58), q = b.u32(b.u32(b.func) + 0x58); if (q != 0) { foreach (long f in new[] { 0x64L, 0x68, 0x6c, 0x70 }) if (set(a, a.u32(p + f)) is var x && set(b, b.u32(q + f)) is var y && x != y) yield return $"summary +{f - 0x50:x}: model {x}, real {y}"; if ((a.u8(p + 0x89) ^ b.u8(q + 0x89)) != 0 || ((a.u8(p + 0x8a) ^ b.u8(q + 0x8a)) & 1) != 0) yield return $"summary flags: model {a.u8(p + 0x89):x} {a.u8(p + 0x8a):x}, real {b.u8(q + 0x89):x} {b.u8(q + 0x8a):x}"; }
        foreach (var (v, w) in a.symbols().Zip(b.symbols())) if (w.cls != 0x10 && (v.b9 != w.b9 || v.cls != w.cls || v.id != w.id)) yield return $"symbol {w.id}: model {v.cls:x} {v.b9:x}, real {w.cls:x} {w.b9:x}"; if (a.u32(a.func + 0xe4) != b.u32(b.func + 0xe4)) yield return $"function flags: model {a.u32(a.func + 0xe4):x}, real {b.u32(b.func + 0xe4):x}";
    }
}
