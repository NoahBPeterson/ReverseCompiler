namespace model;

/// <summary>Vectorize_Finish 1009b380: runs once for every function, behind the vectorizer or instead of it. It takes out the marks earlier passes needed and builds all expressions anew</summary>
public static class Vectorize_Finish {
    /// <summary>besides the list: the switch for expression trees, and what is left in the symbols</summary>
    public static IEnumerable<string> check(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s; if (a.u8(a.tls + 0xf5b4) != b.u8(b.tls + 0xf5b4)) yield return "T+f5b4";
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.instr) foreach (var (s, t) in x.srcs().Concat(x.dsts()).Zip(y.srcs().Concat(y.dsts()))) if (s.kind is 1 or 2 && t.kind is 1 or 2)
                        foreach (long f in new[] { 0x2cL, 0x34, 0x3c, 0x48, 0x50, 0x5c, 0x60 }) if (a.u32(s.sym.p + f) != b.u32(t.sym.p + f)) yield return $"symbol +{f:x}, {x.op:x}: model {a.u32(s.sym.p + f):x}, real {b.u32(t.sym.p + f):x}";
    }
    static IEnumerable<Tu> inner(Mem m) { for (var x = m.first.next; !x.no && x != m.last;) { var nx = x.next; yield return x; x = nx; } }
    public static void run(Mem m) {
        foreach (var x in inner(m)) if (x.kind == 0x16 && x.op is >= 0x5b0 and <= 0x5b5) { m.hit("hint for a loop"); x.remove(); }
        m.w8(m.tls + 0xf5b4, 1);
        foreach (var x in inner(m)) if (x.instr) member(m, x);
        foreach (var x in m.list()) if (x.instr) { m.w32(x.p + 0x2c, 0); m.w8(x.p + 0x24, 0); foreach (var c in x.srcs()) if (c.kind == 7 && (c.cc & 0x1f) is 0x1e or 0x1f && c.kind == 7) c.cc &= 0xe0; }
        VNF_SimpleDeadStores.run(m); GoptLocalCopyPropagation.run(m); new Expr(m) { mode = 1 }.all(); GoptSimpleConstantFoldFunc.run(m); new Canon(m, false).all(); m.w32(m.tls + 0xde70, 0xffffffff);
        foreach (var s in m.symbols()) if (s.cls != 0x10) foreach (long f in new[] { 0x34L, 0x5c, 0x60, 0x2c, 0x50 }) m.w32(s.p + f, 0);
    }
    /// <summary>`v + 0`, the first member of an object: the vectorizer wanted to see the 0. Now it is `v`, and who read the sum reads v</summary>
    static void member(Mem m, Tu x) {
        bool gone = false;
        foreach (var c in x.srcs().ToList()) {
            if (c.kind != 7 || (c.cc & 0x1f) != 0x1e || c.val != 0 || x.src.kind != 2) continue;
            var v = x.src; x.drop(c); x.op = 0x510; if (x.dst.def.no) { m.hit("first member of a variable, kept as a copy"); continue; }
            m.hit("first member of a variable"); var u = x.user(out var by); v.sym = m.part(v.sym, 0, by.type, by.type & 0xfff); v.type = by.type; u.replace(by, v); gone = true;
        }
        if (gone) x.remove();
    }
}

/// <summary>VNF_SimpleDeadStores 101791d0: inside each block, from its end to its start, what sets only temporaries nobody behind it reads. A temporary that is read in a later block counts as not read: there are none</summary>
public static class VNF_SimpleDeadStores {
    public static void run(Mem m) {
        foreach (var b in m.blocks()) {
            var read = new HashSet<long>();
            for (var x = b.end.prev; x != b.first;) {
                var up = x.prev; if (x.instr) {
                    if (!x.dst.no && x.dsts().All(d => !d.def.no && !read.Contains(d.sym.@base.id))) { m.hit("a temporary nobody reads"); x.remove(); }
                    else foreach (var a in x.srcs()) if (!a.def.no) read.Add(a.sym.@base.id);
                }
                x = up;
            }
        }
    }
}

/// <summary>GoptLocalCopyPropagation 100623b0: loads and copies between temporaries disappear, forwards into the next instruction or backwards into the one that calculated the value</summary>
public static class GoptLocalCopyPropagation {
    const long COPY = 0x510, PROTECTED = 0x511, LOAD = 0x512, PAREN = 0x517;
    static bool named(Tu a) => a.kind is 1 or 2;
    /// <summary>+0x1c of a symbol: its entry in the hash table; only variables of the source and the optimizer's own values have one</summary>
    static bool entered(Tu a) => a.m.u32(a.sym.p + 0x1c) != 0;
    /// <summary>the operand stands for the whole symbol</summary>
    static bool whole(Tu a) => (a.kind != 1 || a.sym == a.phys) && a.sym.@base == a.sym;
    public static void run(Mem m) {
        for (var x = m.first.next; !x.no && x != m.last;) {
            var nx = x.next;
            bool around = x.op == PAREN && !x.dst.def.no && named(x.src) && entered(x.src); if (around) m.hit("parentheses around a value");
            if (x.op == LOAD || around) { x.op = x.srcs().Any(a => a.isvolatile) ? PROTECTED : COPY; if (x.src.kind == 7 || x.src.isvolatile) { x = nx; continue; } }
            if (x.op == COPY && !forward(m, x)) reverse(m, x);
            x = nx;
        }
    }
    static void gone(Mem m, Tu x) { for (long at = m.tls + 0xde44, c = m.u32(at); c != 0; at = c, c = m.u32(c)) if (m.u32(c + 4) == x.p) { m.w32(at, m.u32(c)); break; } x.remove(); }
    static void free(Mem m, Sy v) { if (m.u32(v.p + 0x3c) == 0 && m.u32(v.p + 0x48) == 0) m.free(v); }
    /// <summary>GoptLocalForwardCopyPropagation 100624b0: `t = s` and the next instruction reads t: it reads s</summary>
    public static bool forward(Mem m, Tu x) {
        if (x.dst.def.no) return false; var t = x.dst.sym; Tu u = m.tu(0), by = m.tu(0);
        for (var y = x.next; !y.no && u.no; y = y.next) if (y.instr) foreach (var a in y.srcs()) if (named(a) && (a.sym == t || a.sym.@base == t.@base && a.sym.off < t.off + t.size && t.off < a.sym.off + a.sym.size)) { u = y; by = a; break; }          // FindUseSym 100621d0
        var nx = x.next; while (!nx.no && !nx.instr) nx = nx.kind == 0x19 ? m.tu(0) : nx.next;
        if (u != nx || u.no || !Leaves.compatible(m, x.type, by.type) || u.op == 0x577 || !whole(by) || by.sym != t || (by.fl & 0x80) != 0 && x.src.kind != 1) return false;
        if (m.T(0x123f4) != 0) throw new NotImplementedException("managed code"); m.hit("copy forwards"); long T = by.type; var s = u.replace(by, x.src); if (s.type != T) m.recast(s, T); gone(m, x); free(m, t); return true;
    }
    /// <summary>GoptLocalReverseCopyPropagation 10064210: `t = a + b; v = t`: the sum goes into v directly. When v can be written several times, only from one instruction to the next</summary>
    public static bool reverse(Mem m, Tu x) {
        var s = x.src; var d = x.dst; if (s.kind != 1 || !named(d) || !entered(d) && d.def.no || s.def.no) return false; var y = s.def;
        if (d.def.no) { var p = x.prev; while (!p.no && !p.instr) p = p.kind == 0x19 ? m.tu(0) : p.prev; if (p != y) return false; }
        var o = y.dst; if (!Leaves.compatible(m, x.type, y.type) || y.kind != 0xc || !whole(o) || o.sym != s.sym) return false; m.hit("copy backwards"); var t = o.sym;
        var r = y.replaceDst(o, d); if (!r.def.no) m.defines(r.sym, y); m.recast(r, y.type); gone(m, x); free(m, t); return true;
    }
}
