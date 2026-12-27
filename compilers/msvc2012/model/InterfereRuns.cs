namespace model;

/// <summary>Last part of ItfBuildInterference 10052840, ItfCSERefineInfo 100a42e0: places reached through a loaded pointer are told apart when their addresses are equal, or a constant apart, inside one straight run of instructions (ch05.md 05.10)</summary>
public sealed partial class Interference {
    enum What : byte { None, Constant, Symbol, Operation, Code, Data, Load }
    /// <summary>one noted access: its leaf, how far it lies behind the first one, those equal to it, those at a distance</summary>
    sealed class Noted(Tu leaf) { public readonly Tu leaf = leaf; public int far; public Noted? equal, apart; }

    readonly (What what, long a, long b, long c)[] values = new (What, long, long, long)[256]; int nextValue = 1; readonly List<Sy> valued = []; readonly List<Noted> noted = [];
    long val(Sy v) => m.u32(v.p + 0x38); bool only(long table, long n) { if (n >= T(0xec48)) n = m.u32(T(0xec1c) + (n - T(0xec48)) * 16); return m.u8(T(table) + n) == 1; }
    int free() => nextValue < 0xff ? nextValue++ : 0; int entered(What w, long a, long b = 0, long c = 0) { int n = free(); if (n != 0) values[n] = (w, a, b, c); return n; }
    int seek(What w, Func<(What what, long a, long b, long c), bool> same) { for (int i = 1; i < nextValue; i++) if (values[i].what == w && same(values[i])) return i; return 0; }

    /// <summary>ItfCSEGetLeafVal 100a6090 with its helpers: a load is known by the value of its base and its type, NOT by its distance</summary>
    int value(Tu o) {
        switch (o.kind) {
            case 1 or 2: int n = (int)val(o.sym); if (n == 0 && (n = entered(What.Symbol, o.sym.p)) != 0) { m.w32(o.sym.p + 0x38, n); valued.Insert(0, o.sym); } return n;
            case 3: return seek(What.Data, z => o.sym.cmp(m.sy(z.a)) == 0) is var d && d != 0 ? d : entered(What.Data, o.sym.p);
            case 4: long f = m.u32(o.p + 0x24); return seek(What.Code, z => z.a == f) is var c && c != 0 ? c : entered(What.Code, f);
            case 5 or 6: if (o.@base.no) return 0; int b = value(o.@base); return b == 0 ? 0 : seek(What.Load, z => z.a == b && m.tu(z.b).type == o.type) is var l && l != 0 ? l : entered(What.Load, b, o.p);
            case 7 or 8: return seek(What.Constant, z => o.cmp(m.tu(z.a)) == 0) is var k && k != 0 ? k : entered(What.Constant, o.p);
            default: return 0;
        }
    }
    /// <summary>ItfCSEClearInfo 100e4ed0, ItfCSEClearSymValueInfo 100e4f90, ItfCSETypeIsKilled 100e53d0: what a store into variable `v` or place `o` takes away. `mode` 1: a pointer is written, 2: a float</summary>
    void killed(Sy? v, Tu? o, int mode) {
        foreach (var s in valued) if (s.cls != 3 && val(s) != 0 && (v is null || m.overlaps(v, s)) && (o is null || m.member(s, o.aset)) && ((s.bb & 0x20) == 0 || mode != 2) && ((s.type >> 12 & 0x1f) != 5 || mode != 1)) m.w32(s.p + 0x38, 0);
        for (int i = 1; i < nextValue; i++) if (values[i].what == What.Load && m.tu(values[i].b) is var l && (v is null || m.member(v, l.aset)) && (o is null || o.meets(l)) && (!only(0xec10, l.aset) || mode != 2) && (!only(0xec0c, l.aset) || mode != 1)) values[i].what = What.None;
    }
    /// <summary>ItfCSEConstDiff 100a49f0: how far value `a` lies behind value `b`; two different sums on one base are not recognised</summary>
    bool distance(int a, int b, out int far) {
        far = 0; if (a == b) return true; bool sum(int n) => values[n].what == What.Operation && values[n].a is 0x52c or 0x52d;
        int of(int s, int other) { bool minus = values[s].a == 0x52d; long k = values[s].b == other ? values[s].c : !minus && values[s].c == other ? values[s].b : 0; return k != 0 && values[k].what == What.Constant ? unchecked((minus ? -1 : 1) * (int)m.tu(values[k].a).val) : int.MinValue; }
        if (sum(a)) return (far = of(a, b)) != int.MinValue; if (sum(b)) { far = of(b, a); if (far == int.MinValue) return false; far = -far; return true; } return false;
    }
    /// <summary>ItfCSERememberEqIndir 100a4850: the accesses of a run whose address has a value and whose number is a worst set. False: 1024 are noted</summary>
    bool remember(Tu from, Tu to) {
        for (var x = from; ; x = x.next) {
            if (x.instr) foreach (var o in x.dsts().Concat(x.srcs())) {
                if (o.kind != 6 || o.@base.no || o.@base.kind is not (1 or 2) || o.@base.sym.cls != 3) continue; int v = (int)val(o.@base.sym); long n = o.aset; if (n == 1 || n >= T(0xec60) || v == 0) continue; var z = new Noted(o); int far = 0;
                int k = noted.FindIndex(q => distance(v, (int)val(q.leaf.@base.sym), out far) && q.leaf.type == o.type && q.leaf.aset == n);
                if (k < 0) { if (noted.Count == 0x400) return false; noted.Add(z); } else if (far == 0) { m.hit("runs: the same address"); z.equal = noted[k]; noted[k] = z; } else { m.hit("runs: a constant apart"); z.far = far; z.equal = noted[k].apart; noted[k].apart = z; }
            }
            if (x == to) return true;
        }
    }

    /// <summary>ItfCSERefineInfo 100a42e0, ItfCSERewriteInterf 10199d80</summary>
    public void fifth() {
        if (T(0xec70) != 0) return; foreach (var v in live) m.w32(v.p + 0x38, 0); Tu? start = null; static bool commutes(long op) => op is 0x52c or 0x52e or 0x531 or 0x532 or 0x533 or 0x53f or 0x540;
        foreach (var x in m.list()) {
            bool ends = true; start ??= x; var d = x.instr ? x.dst : m.tu(0);
            if (!d.no && (d.next.no || d.next.kind == 0xb)) {
                int n = 0; long op = x.op;
                if (op == 0x510) n = value(x.src);
                else if (op is 0x50d or >= 0x512 and <= 0x517) { int a = value(x.src); if (a != 0) n = seek(What.Operation, z => z.a == op && z.b == a && z.c == 0) is var k && k != 0 ? k : entered(What.Operation, op, a); }
                else if (op is >= 0x52c and <= 0x537 or 0x53d) { int a = value(x.src); if (a != 0) { int b = value(x.src.next); n = b == 0 ? a : seek(What.Operation, z => z.a == op && (z.b == a && z.c == b || commutes(op) && z.b == b && z.c == a)) is var k && k != 0 ? k : entered(What.Operation, op, a, b); } }
                if (n != 0) {
                    ends = false; if (d.kind is 1 or 2 && d.sym.cls == 3) { if (val(d.sym) == 0) valued.Insert(0, d.sym); m.w32(d.sym.p + 0x38, n); }
                    else if (d.kind is 1 or 2) killed(d.sym, null, (d.sym.bb & 0x20) != 0 ? 1 : (d.sym.type >> 12 & 0x1f) == 5 ? 2 : 0); else if (d.kind == 6) killed(null, d, only(0xec10, d.aset) ? 1 : only(0xec0c, d.aset) ? 2 : 0); else killed(null, null, 0);
                }
            }
            if (!ends && !(!x.next.no && x.next.kind == 0xe)) continue; remember(start, x); foreach (var v in valued) m.w32(v.p + 0x38, 0); valued.Clear(); nextValue = 1; start = null;
        }
        foreach (var z in noted) {
            if (z.equal is null && z.apart is null) continue; long size = z.leaf.size, old = z.leaf.aset, root = T(0xec9c) + 1; set(0xec9c, root); long n = Alias.part(m, old, root, old, 0, size, root);
            for (var q = z; q is not null; q = q.equal) { q.leaf.aset = n; for (var w = q.apart; w is not null; w = w.equal) w.leaf.aset = m.piece(n, w.far, size); }
        }
    }
}

/// <summary>ItfBuildInterference 10052840 as a whole</summary>
public static class ItfBuildInterference {
    public static void run(Mem m) { var i = new Interference(m); i.begin(); i.second(); i.third(); i.fourth(); i.fifth(); }
    public static IEnumerable<string> check(Mem a, Mem b) => InterferenceMap.tables(a, b);
}
