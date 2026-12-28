using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>What stood in front of the register allocator (NColor 10066390) and left no instruction of its own: an address in a variable, a copy, a value that went through a variable on its way into an argument or an operation. The allocator folds
/// these back (NColFoldTooCheap 16.26, NColProcessCandidateRegion 16.35: a definition whose uses can all take it costs nothing) or joins them, but only after they were counted: in the number of appearances, in the length of the other lives, in the
/// pressure and in the order. So the registers of the finished code show them. Each kind of fact can be put into the list or taken out of it; the forward model runs from there to the bytes, and the bytes are compared with the wanted ones</summary>
public sealed class ListFacts {
    public sealed record Fact(string kind, string what, Action apply) { public string name => kind + " " + what; }
    readonly Mem m; readonly Func<List<int>, (int rows, bool same)> judge; public int tried, failed, first, best; public bool solved; public List<string> found = []; public string error = "";
    /// <summary>judge: gets the bytes of the finished function (-1 = filled in by the linker), says how many instructions differ from the wanted ones and whether all bytes are the same</summary>
    public ListFacts(Mem m, Func<List<int>, (int, bool)> judge) { this.m = m; this.judge = judge; }

    /// <summary>from the list in front of the allocator to the bytes</summary>
    (int rows, bool same) outcome() { NColor.run(m); m.w32(m.tls + 0xdcbc, 0); ToBytes.from(m, 3); var K = EncodeFunction.bytes(m); code = string.Join(' ', K); return judge(K); }
    (int rows, bool same)? test(Fact f) {
        tried++; var K = m.mark(); try { f.apply(); return outcome(); }
        catch (Exception e) when (e is NotImplementedException or InvalidOperationException or MemoryError or ArgumentException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException) { failed++; if (error == "") error = f.name + ": " + e.GetType().Name + " " + e.Message; return null; } finally { m.reset(K); }
    }
    public Action<string>? watch;

    // ---- the list
    sealed class Place { public int at; public Tu x, o, ea; public int role; }           // role 0: the value itself, 1: base, 2: index of a memory operand or an address
    static bool variable(Tu o) => o.kind == 1 && !o.sym.no && o.sym.cls is >= 3 and <= 6 && (o.phys.no || o.phys.cls == 2) && o.sym == o.sym.@base && o.sym.part.no;
    static bool integer(long type) => (type >> 12 & 0x1f) is 1 or 2 && (type & 0xfff) is 1 or 2 or 4 or 8;
    List<Tu> X = []; List<int> B = []; Dictionary<long, List<Place>> D = [], U = [];
    void read() {
        X = []; B = []; D = []; U = []; int b = 0; void put(Dictionary<long, List<Place>> W, Place p) { if (!W.TryGetValue(p.o.sym.p, out var l)) W[p.o.sym.p] = l = []; l.Add(p); }
        foreach (var x in m.list()) {
            if (!x.instr) { if (x.kind != 0x16) b++; continue; } int i = X.Count; X.Add(x); B.Add(b); if (x.kind is 0x11 or 0x13) b++;
            foreach (var o in x.dsts()) if (variable(o)) put(D, new() { at = i, x = x, o = o }); foreach (var o in x.srcs()) if (variable(o) && (o.fl & 0x80) == 0) put(U, new() { at = i, x = x, o = o });
            foreach (var e in x.srcs().Concat(x.dsts())) if (e.kind is 5 or 6) { if (!e.@base.no && variable(e.@base)) put(U, new() { at = i, x = x, o = e.@base, ea = e, role = 1 }); if (!e.index.no && variable(e.index)) put(U, new() { at = i, x = x, o = e.index, ea = e, role = 2 }); }
        }
    }
    string at(int i) => $"@{X[i].line}.{i}"; static string v(Tu o) => "v" + o.sym.id.ToString("x");
    /// <summary>a new instruction in front of X[i]</summary>
    Tu make(long op, long type, Tu dst, int i, params Tu[] src) { long was = m.line; m.line = X[i].line; var y = m.ins(op, type, dst, X[i], src); y.line = X[i].line; m.line = was; return y; }
    Tu fresh(long type) { var s = m.temp(type); return m.reg(type, s); }
    static void rename(Place p, Tu to) { p.o.sym = to.sym; p.o.phys = to.phys; }
    long pointer(long type) => (type & 0xfff) == 8 ? type : m.glob(0x103fa808);

    /// <summary>every single fact that can be added to the list or taken out of it</summary>
    public List<Fact> facts() {
        read(); var F = new List<Fact>(); var none = m.tu(0);
        foreach (var (key, all) in U.ToList()) {
            var s = m.sy(key); if (!D.TryGetValue(key, out var defs)) continue; bool once = defs.Count == 1; int def = defs[0].at; var uses = all.OrderBy(p => p.at).ToList(); long type = uses[0].o.type; if (!integer(type)) continue;
            // the address of a part of what the variable points to, in a variable of its own: all accesses from a distance on
            if (once && uses.Any(p => p.role == 1) && (type & 0xfff) == 8) foreach (long d in uses.Where(p => p.role == 1 && p.ea.disp > 0 && p.at > def).Select(p => p.ea.disp).Distinct().Order()) {
                    var W = uses.Where(p => p.role == 1 && p.ea.disp >= d && p.at > def).ToList(); int f = W[0].at; foreach (int place in new[] { def + 1, f }.Distinct()) if (place < X.Count && (place == f || X[def].kind == 0xc && B[place] == B[def])) F.Add(new("address", $"{v(uses[0].o)}+{d} {at(place)} uses {W.Count}", () => address(uses[0].o, d, place, W)));
                }
            // a copy: from one use on, or for one use only
            foreach (var p in uses.Where(p => p.at > def || !once)) {
                if (p.x.kind == 0x13) continue; F.Add(new("copy", $"{v(p.o)} {at(p.at)} for one", () => copied(p.o, p.at, uses.Where(q => q.at == p.at).ToList())));
                if (once && uses.Count(q => q.at > p.at) > 0) F.Add(new("copy", $"{v(p.o)} {at(p.at)} from here", () => copied(p.o, p.at, uses.Where(q => q.at >= p.at).ToList())));
            }
            if (!once) continue; var y = defs[0].x; if (y.kind != 0xc || y.dsts().Count() != 1) continue; var src = y.src;
            // the way back: a copy, an address, a value in a variable that was none
            if (y.op is 0x13b or 0x518 && src.kind == 1 && variable(src) && src.sym.p != key && D.TryGetValue(src.sym.p, out var sd) && sd.All(q => q.at < def)) F.Add(new("no copy", $"{v(uses[0].o)} of {v(src)} {at(def)}", () => { foreach (var p in uses) rename(p, src); y.remove(); }));
            if (y.op == 0x114 && src.kind == 5 && !src.@base.no && src.index.no && src.msym.no && variable(src.@base) && uses.All(p => p.role == 1)) F.Add(new("no address", $"{v(uses[0].o)} {at(def)}", () => { foreach (var p in uses) { long d = src.disp; rename(p, src.@base); p.ea.disp += d; } y.remove(); }));
            if (y.op is 0x13b or 0x518 && src.kind is 6 or 7 && uses.Count == 1 && uses[0].role == 0) { var p = uses[0]; F.Add(new("direct", $"{v(p.o)} {at(def)}", () => { p.x.replace(p.o, m.copy(src)); y.remove(); })); }
            // read again in the source or kept in a variable: the operation of the load tells (0x518: made by the optimizer)
            if (y.op is 0x13b or 0x518 && src.kind is 6 or 7) F.Add(new(y.op == 0x13b ? "written again" : "a variable", $"{v(uses[0].o)} {at(def)}", () => y.op = y.op == 0x13b ? 0x518 : 0x13b));
        }
        // a value on its way into an operation or an argument goes through a variable
        for (int i = 0; i < X.Count; i++) {
            var x = X[i]; if (x.kind is not (0xc or 0x11)) continue; int begin = i; while (begin > 0 && B[begin - 1] == B[i] && X[begin - 1].line == x.line) begin--;
            foreach (var o in x.srcs().Where(o => (o.fl & 0x80) == 0).ToList()) {
                if (!integer(o.type)) continue; if (o.kind is not (6 or 7)) continue; if (x.op is 0x13b or 0x518 && variable(x.dst)) continue; int k = i;
                foreach (int place in new[] { i, begin }.Distinct()) F.Add(new("through", $"{(o.kind == 6 ? "memory" : "#" + o.val)} {at(k)}{(place == k ? "" : " from " + at(place))}", () => { var t = fresh(o.type); make(0x13b, o.type, t, place, m.copy(o)); X[k].replace(o, m.copy(t)); }));
            }
        }
        // an argument narrower than the parameter: the value stands in a variable of its own, and a conversion (0x161 without, 0x15c with sign) takes it into the register; or it has the parameter's width and is made in the register itself
        for (int i = 0; i < X.Count - 1; i++) {
            var x = X[i]; if (x.kind != 0xc) continue; var d = x.dst; if (d.no || d.kind != 1 || !integer(d.type)) continue; int k = i; bool number(Tu o) => !o.phys.no && o.phys.cls == 1 && o.sym == o.phys && o.phys.@base.id < 0x100;
            if (number(d) && (d.type & 0xfff) == 4 && x.op is not (0x161 or 0x15c) && !(x.src is { no: false, kind: 7 })) foreach (var (op, type) in new[] { (0x161L, 0x2008L), (0x15cL, 0x1008L) }) F.Add(new("wider", $"{ColorWhy.name(d.phys)} {at(k)} {op:x}", () => {
                var r = Write.part(d.phys.@base, 64, 0); var to = m.reg(type, r); to.phys = r; bool move = x.op == 0x13b && x.src is { kind: 1 } && variable(x.src); if (move) { make(op, type, to, k, m.copy(x.src)); x.remove(); return; }
                var t = fresh(d.type); d.sym = t.sym; d.phys = t.phys; make(op, type, to, k + 1, m.copy(t));
            }));
            if (number(d) && (d.type & 0xfff) == 8 && x.op is 0x161 or 0x15c && x.src is { no: false, kind: 1 } q && variable(q) && D.TryGetValue(q.sym.p, out var qd) && qd.Count == 1 && U[q.sym.p].Count == 1 && qd[0].x.kind == 0xc) F.Add(new("not wider", $"{ColorWhy.name(d.phys)} {at(k)}", () => {
                var r = Write.part(d.phys.@base, 32, 0); var y = qd[0].x; y.dst.sym = r; y.dst.phys = r; x.remove();
            }));
        }
        // one constant for several places
        var N = new Dictionary<(long, long), List<(int at, Tu o)>>(); for (int i = 0; i < X.Count; i++) if (X[i].kind == 0xc) foreach (var o in X[i].srcs()) if (o.kind == 7 && (o.fl & 0x80) == 0 && integer(o.type)) { var k = (o.val, o.type & 0xfff); if (!N.TryGetValue(k, out var l)) N[k] = l = []; l.Add((i, o)); }
        foreach (var (k, L) in N) if (L.Count > 1) foreach (int from in Enumerable.Range(0, Math.Min(L.Count - 1, 3))) { var W = L.Skip(from).ToList(); foreach (int place in new[] { W[0].at, first0() }.Distinct()) F.Add(new("one constant", $"#{k.Item1}:{k.Item2} {at(place)} uses {W.Count}", () => { var t = fresh(W[0].o.type); make(0x518, W[0].o.type, t, place, m.copy(W[0].o)); foreach (var (i, o) in W) X[i].replace(o, m.copy(t)); })); }
        foreach (var (A, to, what) in new ColorWhy(m, _ => null).shifts()) F.Add(new("order", what, () => ColorWhy.shift(A, to)));
        return F;
    }
    /// <summary>behind the instructions that take over the arguments</summary>
    int first0() { int i = 0; while (i < X.Count - 1 && B[i] == B[0]) i++; return i; }
    void address(Tu b, long d, int place, List<Place> W) {
        long P = pointer(b.type); var t = fresh(P); make(0x114, P, t, place, m.ea(5, 0x4fe, P, null, m.copy(clean(b)), m.tu(0), d, 1)); foreach (var p in W) { rename(p, t); p.ea.disp -= d; }
    }
    void copied(Tu o, int place, List<Place> W) { var t = fresh(o.type); make(0x13b, o.type, t, place, m.copy(clean(o))); foreach (var p in W) rename(p, t); }
    /// <summary>the register of a memory operand as an operand of its own</summary>
    Tu clean(Tu o) { var x = m.copy(o); x.fl &= ~0x40c0L; return x; }

    sealed record State((Dictionary<long, byte[]> pages, long top) K, int rows, List<string> names);
    /// <summary>one fact after the other. From each of the `width` best lists all facts are tried; of those that give the same bytes two of different kinds stay, because they may differ in what comes next</summary>
    public void run(int depth = 4, int width = 5, int limit = 4000) {
        var K0 = m.mark(); (int rows, bool same) now; try { now = outcome(); } finally { m.reset(K0); } first = best = now.rows; if (now.same) { solved = true; return; }
        var beam = new List<State> { new(K0, now.rows, []) }; var seen = new HashSet<string>();
        for (int n = 0; n < depth && beam.Count > 0; n++) {
            var C = new List<(State s, int f, string kind, int rows, string code)>();
            foreach (var st in beam) {
                m.reset(st.K); var F = facts(); for (int i = 0; i < F.Count; i++) {
                    if (tried >= limit) break; if (test(F[i]) is not { } q) continue; watch?.Invoke($"{string.Join(" ; ", st.names.Append(F[i].name))}: {q.rows}");
                    if (q.same) { found = [.. st.names, F[i].name]; solved = true; best = 0; m.reset(K0); return; } C.Add((st, i, F[i].kind, q.rows, code));
                }
            }
            var next = new List<State>(); var had = new Dictionary<string, HashSet<string>>();
            foreach (var c in C.OrderBy(c => c.rows).ThenBy(c => c.f)) {
                if (next.Count >= width || c.rows > c.s.rows) break; if (seen.Contains(c.code)) continue; if (!had.TryGetValue(c.code, out var kinds)) had[c.code] = kinds = []; if (kinds.Count >= 2 || !kinds.Add(c.kind)) continue;
                m.reset(c.s.K); var F = facts(); var f = F[c.f]; f.apply(); next.Add(new(m.mark(), c.rows, [.. c.s.names, f.name])); if (c.rows < best) { best = c.rows; found = next[^1].names; }
            }
            foreach (string k in had.Keys) seen.Add(k); beam = next; if (tried >= limit) break;
        }
        m.reset(K0);
    }
    string code = "";
}
