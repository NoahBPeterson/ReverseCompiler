namespace model;

/// <summary>a block of the flow graph</summary>
public sealed class Bl(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p;
    public bool no => p == 0;
    public Bl next => new(m, m.u32(p)); public Bl prev => new(m, m.u32(p + 4));
    /// <summary>0x2000000: no way leads here any more, the passes step over it</summary>
    public long fl { get => m.u32(p + 0x18); set => m.w32(p + 0x18, value); }
    public bool dead => (fl & 0x2000000) != 0;
    /// <summary>its BLOCK mark, and the one of the block behind it</summary>
    public Tu first => m.tu(m.u32(p + 0x1c)); public Tu end => m.tu(m.u32(p + 0x20));
    /// <summary>its number in the order of the list; -1 for a new one</summary>
    public long id => unchecked((int)m.u32(p + 0xb8));
    public IEnumerable<Tu> list() { for (var x = first.next; !x.no && x != end; x = x.next) yield return x; }
    public IEnumerable<Arc> to() { for (long a = m.u32(p + 0xc); a != 0; a = m.u32(a)) yield return new(m, a); }
    public IEnumerable<Arc> from() { for (long a = m.u32(p + 8); a != 0; a = m.u32(a + 4)) yield return new(m, a); }
    /// <summary>bit sets of block numbers: a pointer to 64 bit words. +0x9c: the blocks every way to this one goes through</summary>
    bool among(long at, long n) { long set = m.u32(m.u32(p + at)); return (m.u32(set + (n >> 6) * 8 + ((n & 32) != 0 ? 4 : 0)) >> (int)(n & 31) & 1) != 0; }
    public bool under(Bl b) => among(0x9c, b.id);
    /// <summary>does a way lead to it from the block with that number?</summary>
    public bool reached(long n) => among(0xa8, n);
    /// <summary>the innermost loop it belongs to</summary>
    public Lp loop { get => new(m, m.u32(p + 0xac)); set => m.w32(p + 0xac, value.p); }
    public static bool operator ==(Bl a, Bl b) => a.p == b.p; public static bool operator !=(Bl a, Bl b) => a.p != b.p;
    public override bool Equals(object? o) => o is Bl t && t.p == p; public override int GetHashCode() => p.GetHashCode();
}
/// <summary>a loop: +0 the next one beside it, +4 the first inside it, +8 the one around it, +0xc the block in front of it, +0x10 the empty block made for it, +0x14 its head, +0x18 its last block, +0x1c the empty block behind it, +0x24 the blocks it is left from,
/// +0x4c flags: 1 more than one way in, 2 a jump in front leads around it, 4 left by an exception</summary>
public sealed class Lp(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p; public bool no => p == 0;
    Lp lp(long f) => new(m, m.u32(p + f)); Bl bl(long f) => new(m, m.u32(p + f));
    public Lp next { get => lp(0); set => m.w32(p, value.p); } public Lp child { get => lp(4); set => m.w32(p + 4, value.p); } public Lp parent { get => lp(8); set => m.w32(p + 8, value.p); }
    public Bl before { get => bl(0xc); set => m.w32(p + 0xc, value.p); } public Bl pad { get => bl(0x10); set => m.w32(p + 0x10, value.p); } public Bl head { get => bl(0x14); set => m.w32(p + 0x14, value.p); }
    public Bl tail { get => bl(0x18); set => m.w32(p + 0x18, value.p); } public Bl sink { get => bl(0x1c); set => m.w32(p + 0x1c, value.p); } public long fl { get => m.u32(p + 0x4c); set => m.w32(p + 0x4c, value); }
    /// <summary>this one and those beside it</summary>
    public IEnumerable<Lp> row() { for (var l = this; !l.no; l = l.next) yield return l; }
    public string text() {
        if (no) return "-"; string id(Bl b) => b.no ? "-" : b.id.ToString(); var o = new List<string>(); for (long c = m.u32(p + 0x24); c != 0; c = m.u32(c + 4)) o.Add(id(new(m, m.u32(c))));
        return $"[{id(head)}..{id(tail)} f{fl:x} in {id(before)} {id(pad)} out {id(sink)} {string.Join(",", o)}{string.Concat(child.no ? [] : child.row().Select(l => " " + l.text()))}]";
    }
    public static bool operator ==(Lp a, Lp b) => a.p == b.p; public static bool operator !=(Lp a, Lp b) => a.p != b.p; public override bool Equals(object? o) => o is Lp t && t.p == p; public override int GetHashCode() => p.GetHashCode();
}
/// <summary>a way from one block to another; it hangs in the list of the first (+0 next) and of the second (+4 next)</summary>
public sealed class Arc(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p; public Bl from => new(m, m.u32(p + 8)); public Bl to => new(m, m.u32(p + 0xc));
    /// <summary>GrDeleteEdge 100b7340</summary>
    public void remove() {
        void cut(long at, long nx) { for (long f = at; m.u32(f) != 0; f = m.u32(f) + nx) if (m.u32(f) == p) { m.w32(f, m.u32(p + nx)); return; } }
        cut(from.p + 0xc, 0); cut(to.p + 8, 4);
    }
    /// <summary>the next way out of the same block</summary>
    public Arc? next => m.u32(p) is var n && n != 0 ? new(m, n) : null;
}

public static class Flow {
    /// <summary>for the comparison of a model: the ways of every block in their order, dead blocks, the lines, the branches every label knows, T+0xde50 and the line for new tuples</summary>
    static long record(Sy s) => s.p != 0 && s.m.u32(s.@base.p + 4) is var f && f != 0 ? s.m.u32(f + 0x28) : -1;
    static List<long> records(Mem m) => m.list().Where(x => x.instr).SelectMany(x => x.srcs().Concat(x.dsts())).Select(o => o.kind is 1 or 2 ? record(o.sym) : o.kind == 6 && !o.msym.no ? record(o.msym) : -1).Where(k => k >= 0).Distinct().Order().ToList();
    /// <summary>the rank of the front-end key (+0x28 of the record) of the variable behind every register, variable and memory operand: SymCmpSym 100a2660 orders by it</summary>
    static string names(Tu x, List<long> order) { string one(Sy s) => record(s) is var k && k >= 0 ? $"{s.id}={order.BinarySearch(k)}" : $"{s.id}"; return string.Join(" ", x.srcs().Concat(x.dsts()).Select(o => o.kind is 1 or 2 ? one(o.sym) : o.kind == 6 && !o.msym.no ? one(o.msym) : ".")); }
    /// <summary>what a fill (0x97) or move (0x96) knows about itself: size of its elements, +0x4a elements of another size, +0x4b it was a loop. Of a call: how it is called (+0x40, +0x41) and the bytes of its arguments (+0x48)</summary>
    static string marks(Tu x) => x.kind == 0xe ? $"{x.m.u8(x.p + 0x40):x} {x.m.u8(x.p + 0x41):x} {x.m.u32(x.p + 0x48):x}" : x.m.u16(x.p + 0x48) is 0x96 or 0x97 ? $"{x.m.u16(x.p + 0x40):x} {x.m.u8(x.p + 0x4a):x} {x.m.u8(x.p + 0x4b):x}" : "";
    public static IEnumerable<string> compare(Mem a, Mem b) {
        string ways(IEnumerable<Arc> L, bool to) => string.Join(",", L.Select(w => to ? w.to.id : w.from.id)); Dictionary<long, int> places(Mem m) { var D = new Dictionary<long, int>(); int i = 0; foreach (var x in m.list()) D[x.p] = i++; return D; } var P = places(a); var Q = places(b); var R = records(a); var S = records(b);
        string users(Tu l, Dictionary<long, int> D) { var o = new List<string>(); for (long r = l.m.u32(l.p + 0x30); r != 0; r = l.m.u32(r + 4)) o.Add(D.TryGetValue(l.m.u32(r + 0x10), out int i) ? i.ToString() : "gone"); return string.Join(",", o) + " of " + l.m.u32(l.m.u32(l.p + 0x2c) + 0x3f); }
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) { if (ways(x.to(), true) != ways(y.to(), true)) yield return $"ways out of {x.id}: model {ways(x.to(), true)}, real {ways(y.to(), true)}"; if (ways(x.from(), false) != ways(y.from(), false)) yield return $"ways into {x.id}: model {ways(x.from(), false)}, real {ways(y.from(), false)}"; if (x.fl != y.fl) yield return $"flags of block {x.id}: model {x.fl:x}, real {y.fl:x}"; }
        foreach (var (x, y) in a.list().Zip(b.list())) { if (x.line != y.line) yield return $"line of {x.op:x}: model {x.line}, real {y.line}"; if (x.kind == 0x1a && users(x, P) != users(y, Q)) yield return $"branches to a label: model {users(x, P)}, real {users(y, Q)}"; if (x.op != y.op) yield return $"{x.op:x}, real {y.op:x}"; else if (x.kind is 0x12 or 0xe && marks(x) != marks(y)) yield return $"marks of a {(x.kind == 0xe ? "call" : "block intrinsic")} line {x.line}: model {marks(x)}, real {marks(y)}"; if (x.instr && y.instr && names(x, R) != names(y, S)) yield return $"source variables of {x.op:x}: model {names(x, R)}, real {names(y, S)}"; }
        if (a.u8(a.tls + 0xde50) != b.u8(b.tls + 0xde50)) yield return $"T+de50: real {b.u8(b.tls + 0xde50)}"; if (a.T(0xdcbc) != b.T(0xdcbc)) yield return $"T+dcbc: model {a.T(0xdcbc)}, real {b.T(0xdcbc)}";
    }
    public static IEnumerable<Bl> blocks(this Mem m) { for (var b = new Bl(m, m.u32(m.u32(m.func + 8))); !b.no; b = b.next) yield return b; }
    /// <summary>TLS+0xde50: a way was cut, the graph has to be built again</summary>
    public static bool torn(this Mem m) => m.u8(m.tls + 0xde50) != 0;
    /// <summary>the block a tuple stands in: the next BLOCK mark in front of it leads to the block; a label knows it itself (+0x28)</summary>
    public static Bl blockOf(this Mem m, Tu x) { if (x.kind == 0x1a && m.u32(x.p + 0x28) is var b && b != 0) return new(m, b); while (x.kind != 0x19) x = x.prev; return new(m, m.u32(x.p + 0x28)); }

    // ---------------------------------------------------------------- labels. +0x2c its symbol (there +0x37 leads back to the label, +0x3f counts the branches to it), +0x30 the branches to it (+4 next, +0x10 the branch, +0x14 of the first: the last)
    /// <summary>the label a branch or an address of code leads to</summary>
    public static Tu label(this Tu branch) { var m = branch.m; var a = branch.kind == 0x11 ? branch.src : branch; return a.kind == 4 && m.u8(m.u32(a.p + 0x24) + 0x34) == 3 ? m.tu(m.u32(m.u32(a.p + 0x24) + 0x37)) : m.tu(0); }
    static long count(Mem m, Tu label) => m.u32(label.p + 0x2c) + 0x3f;
    /// <summary>newlabel 101231f0, MakeLabel 10113930: a new label behind the BLOCK mark `at`, at the start of `b`</summary>
    public static Tu label(this Mem m, Tu at, Bl b) { var l = m.label(b); l.after(at); return l; }
    /// <summary>the same, not in the list yet</summary>
    public static Tu label(this Mem m, Bl b) {
        var l = m.make(0x1a, 0x590, 0); long s = m.alloc(0x60); m.w8(s + 0x34, 3); m.w8(s + 0x35, 0x20); m.w32(s + 0x28, m.key()); m.w32(s + 0x37, l.p); m.w32(l.p + 0x2c, s); m.w32(l.p + 0x28, b.p); return l;
    }
    /// <summary>ReplaceBranchTarget 10048ab0: a branch leads to another label from now on</summary>
    public static void lead(this Tu x, Tu to) { var m = x.m; x.unhook(); hook(x, to); var a = m.make(4, 0x506, 0); m.w32(a.p + 0x24, m.u32(to.p + 0x2c)); x.replace(x.src, m.use(a)); }
    /// <summary>ReplaceSwitchCaseTarget 10183b00: the same for one case of a switch (its entry in the list of cases) or, given the switch itself, for `default`</summary>
    public static void leadCase(this Tu c, Tu to) { var m = c.m; long at = c.p + (c.kind == 0x13 ? 0x3c : 0x18); forget(m.tu(m.u32(at)), c); m.w32(at, to.p); hook(c, to); }
    /// <summary>the same with its third argument set: `default` and every case that leads to `from`</summary>
    public static void leadCases(this Tu sw, Tu from, Tu to) {
        var m = sw.m; if (m.u32(sw.p + 0x3c) == from.p) sw.leadCase(to); for (var c = m.tu(m.u32(sw.p + 0x40)); !c.no; c = m.tu(m.u32(c.p + 4))) if (m.u32(c.p + 0x18) == from.p) c.leadCase(to);
    }
    /// <summary>FgAddArc 10106bd0: a new way, in front of the others on both sides</summary>
    public static Arc way(this Mem m, Bl from, Bl to) { long a = m.alloc(0x28); m.w32(a, m.u32(from.p + 0xc)); m.w32(a + 4, m.u32(to.p + 8)); m.w32(a + 8, from.p); m.w32(a + 0xc, to.p); m.w32(from.p + 0xc, a); m.w32(to.p + 8, a); return new(m, a); }
    /// <summary>AddToBranchList 10048b60</summary>
    internal static void hook(Tu x, Tu label) {
        var m = x.m; long r = m.alloc(0x1c), first = m.u32(label.p + 0x30); m.w8(r + 0xc, 0x1c); m.w32(r + 0x10, x.p);
        if (first == 0) m.w32(label.p + 0x30, r); else m.w32(m.u32(first + 0x14) + 4, r); m.w32(m.u32(label.p + 0x30) + 0x14, r); m.w32(count(m, label), m.u32(count(m, label)) + 1);
    }
    /// <summary>MakeBranch 10111740 for a jump without condition, behind `at`</summary>
    /// <summary>the end of Tuple::MakeBranch 10111740: a jump with a condition keeps a list of the instructions that set it. A jump without one counts as unconditional</summary>
    public static Tu asks(this Tu j, Tu setter) { var m = j.m; long c = m.alloc(0x14); m.w8(c + 0xc, 0x1e); m.w8(c + 0xe, 1); m.w32(c + 4, m.u32(j.p + 0x3c)); m.w32(c + 0x10, setter.p); m.w32(j.p + 0x3c, c); return j; }
    public static Tu jump(this Mem m, Tu label, Tu at) {
        var x = m.make(0x11, 0x547, 0); x.bd = 1; hook(x, label);
        var a = m.make(4, 0x506, 0); m.w32(a.p + 0x24, m.u32(label.p + 0x2c)); x.src = m.use(a); x.after(at); x.line = m.line; return x;
    }
    /// <summary>RemoveFromBranchList 10048b10</summary>
    static void forget(Tu l, Tu who) {
        var m = l.m;
        if (l.no) return; long prev = 0, r = m.u32(l.p + 0x30), last = r == 0 ? 0 : m.u32(r + 0x14); while (r != 0 && m.u32(r + 0x10) != who.p) { prev = r; r = m.u32(r + 4); } if (r == 0) return;
        if (prev == 0) { m.w32(l.p + 0x30, m.u32(r + 4)); if (m.u32(r + 4) != 0) m.w32(m.u32(r + 4) + 0x14, last); } else { m.w32(prev + 4, m.u32(r + 4)); if (r == last) m.w32(m.u32(l.p + 0x30) + 0x14, prev); }
        m.w32(count(m, l), m.u32(count(m, l)) - 1);
    }
    /// <summary>RemoveBranch 1007cda0, RemoveSwitch 10155870, the parts of Free 100aa660 that belong to them: the labels do not know the instruction any more</summary>
    public static void unhook(this Tu x) {
        var m = x.m; if (x.kind == 0x11) forget(x.label(), x);
        else if (x.kind == 0x13) { forget(m.tu(m.u32(x.p + 0x3c)), x); for (long c = m.u32(x.p + 0x40); c != 0; c = m.u32(c + 4)) forget(m.tu(m.u32(c + 0x18)), m.tu(c)); }
    }
    /// <summary>RemoveLabel 100b2bc0: of a label the source names (class 0 or 'Z' at +0x35 of its symbol) a mark 0x59e stays, in front of the next instruction</summary>
    public static void dropLabel(this Tu l) {
        var m = l.m; long s = m.u32(l.p + 0x2c); if (m.u8(s + 0x35) is 0 or 0x5a) { var y = m.make(0x16, 0x59e, 0); m.w32(y.p + 0x28, s); var at = l.next; while (!at.no && !at.instr) at = at.next; y.before(at.no ? l : at); }
        if ((m.u16(s + 0x47) & 1) != 0) Records.label(m, s, m.u8(s + 0x35)); for (long c = m.u32(l.p + 0x34); c != 0; c = m.u32(c + 4)) { long t = m.u32(c + 0x2c); Records.label(m, t, m.u8(t + 0x35)); }
        m.w32(s + 0x37, 0); l.remove();
    }

    // ---------------------------------------------------------------- the graph
    /// <summary>GoptDeleteFlowArc 10156f10: a way is cut. When it was the last one to its goal, the goal and all blocks that can only be reached through it are emptied and marked as dead. (The compiler asks the sets of dominators, which it
    /// brings up to date first when a way was cut before; what cannot be reached from the start any more is the same.)</summary>
    public static void cut(this Mem m, Bl from, Bl to) {
        if (!from.no) { var w = from.to().FirstOrDefault(a => a.to == to); if (w is null) throw new InvalidOperationException($"GrDeleteEdge: no way from block {m.u32(from.p + 0xb8)} to {m.u32(to.p + 0xb8)}, only to {string.Join(",", from.to().Select(a => m.u32(a.to.p + 0xb8)))}, flags {from.fl:x} {to.fl:x}"); w.remove(); }
        if (!to.from().Any()) {
            var seen = new HashSet<long>(); var todo = new Stack<Bl>(); var start = m.blocks().First(); seen.Add(start.p); todo.Push(start);
            while (todo.Count > 0) foreach (var a in todo.Pop().to()) if (seen.Add(a.to.p)) todo.Push(a.to);
            foreach (var b in m.blocks().ToList()) if (!b.dead && !seen.Contains(b.p)) { b.fl |= 0x2000000; empty(b); foreach (var a in b.to().ToList()) a.remove(); }
        }
        m.w8(m.tls + 0xde50, 1);
    }
    /// <summary>GoptDeleteTuples 10157000: returns stay, but lose their temporary; labels something still leads to stay</summary>
    static void empty(Bl b) {
        // the walk goes on with what stood behind the tuple before it went away: the mark a removed source label leaves in front of the next instruction is met (and removed) only when something stands between the two
        for (Tu x = b.first.next, n; x != b.end; x = n) {
            n = x.next; if (x.instr) x.m.swept.Add(x.p);
            if (x.kind is 0x11 or 0x13) { x.unhook(); x.remove(); }
            else if (x.kind is < 0x17 or > 0x1a) { if (x.op != 0x528) x.remove(); else if (!x.src.def.no) { x.m.defines(x.src.sym, x.m.tu(0)); x.src.kind = 2; } }
            else if (x.kind == 0x1a && x.m.u32(x.p + 0x30) == 0) x.dropLabel();
        }
    }
}
