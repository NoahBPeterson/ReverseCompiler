using System; using System.Collections.Generic; using System.Linq;
namespace model;

/// <summary>GoptCanonicalizeMinMaxOpquestion 1018af30: `*(c ? &amp;a : &amp;b)` is `c ? a : b` for the vectorizer. What the load knew about its place (alias set, alignment) goes along as two constants</summary>
public static class GoptCanonicalizeMinMaxOpquestion {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    internal static void retype(Tu o, long type) { var m = o.m; if (o.kind is 1 or 2) o.sym = m.part(o.sym, 0, type, 0); o.type = type; }                                                         // ChangeLeafType 10146cd0
    public static void run(Mem m) {
        for (var x = m.first.next; x != m.last;) {
            var nx = x.next; long T = x.type; if (x.op != 0x512 || !((T >> 12 & 0x1f) is >= 1 and <= 5 || (T & 0xfff) <= 8) || x.src.kind != 6) { x = nx; continue; }
            var p = x.src.@base; if (p.no || p.kind is not (1 or 2) || p.sym.def is not { no: false, op: 0x552 } q || q.src.next.kind != 3 || q.src.next.next.kind != 3) { x = nx; continue; }
            m.hit("min/max: a load through a selected address"); var a = q.src.next; var b = a.next; a.kind = 2; b.kind = 2; retype(a, T); retype(b, T); q.type = T; long I = m.glob(0x103e7930);
            q.append(m.num(I, x.src.aset)); q.append(m.num(I, m.u8(x.src.p + 0x3c))); var d = x.dst; x.dropDst(d); d.fl &= ~0x40L; d = q.replaceDst(q.dst, d); if (d.kind is 1 or 2 && !d.sym.def.no) m.defines(d.sym, q); x.remove(); x = nx;
        }
    }
}
/// <summary>GoptRevertMinMaxOpquestion 1018eb30: and back. Only the step above makes a select with a number behind its two values</summary>
public static class GoptRevertMinMaxOpquestion {
    public static IEnumerable<string> check(Mem a, Mem b) => Flow.compare(a, b);
    public static void run(Mem m) {
        for (var q = m.first.next; q != m.last;) {
            var nx = q.next; if (q.op != 0x552 || q.src.next.next.next is not { no: false, kind: 7 } set) { q = nx; continue; }
            m.hit("min/max: back to a load"); var a = q.src.next; var b = a.next; long P = m.T(0xdca0); a.kind = 3; b.kind = 3; a.type = P; b.type = P; q.type = P; var al = set.next; long s = set.val, n = al.val; q.drop(set); q.drop(al);
            var d = q.dst; var v = m.temp(P); var r = q.replaceDst(d, m.reg(P, v)); m.w32(r.p + 0x28, v.p); m.defines(v, q); d.fl &= ~0x40L;
            var at = m.ea(6, 0x4fe, d.type, null, m.reg(P, v), m.tu(0), 0, 1); at.aset = s; m.w8(at.p + 0x3c, n); var x = m.make(0xc, 0x512, d.type); x.bd |= 1; x.after(q); x.append(at); x.appendDst(d); d = x.dst; if (d.kind is 1 or 2 && !d.sym.def.no) m.defines(d.sym, x); q = nx;
        }
    }
}
/// <summary>SsaPruneAliasedPhis 1018a690: a phi where every way brings the same value, or the phi itself, is no phi. Its readers get that value, and a phi among them is looked at again</summary>
public static class SsaPruneAliasedPhis {
    static long number(Tu d) => d.m.u32(d.p + 0x14) >> 2;
    /// <summary>SsaIsUselessAliasedPhi</summary>
    static bool useless(Tu x) { long own = number(x.dst); return x.srcs().Select(o => number(Ssa.link(o))).Where(n => n != own).Distinct().Count() < 2; }
    public static IEnumerable<string> check(Mem a, Mem b) => Ssa.check(a, b).Concat(Uses.check(a, b));
    public static void run(Mem m) {
        IEnumerable<Tu> phis() { foreach (var b in m.blocks()) foreach (var x in b.list().TakeWhile(x => x.op == 0x529 || x.kind == 0x1a).Where(x => x.op == 0x529).ToList()) yield return x; }
        var work = new Queue<Tu>(); foreach (var x in phis()) { m.w8(x.p + 0x24, 0); if (useless(x)) work.Enqueue(x); }
        while (work.Count > 0) {
            var x = work.Dequeue(); if (m.u8(x.p + 0x24) != 0) continue; m.hit("a phi with one value"); long own = number(x.dst); var value = x.srcs().Select(Ssa.link).FirstOrDefault(d => number(d) != own) ?? m.tu(0);
            for (int i = 0; Uses.of(x.dst).Skip(i).Take(1).ToList() is [var (o, y)];) {
                if (y != x) { Uses.remove(y); m.w32(o.p + 0x18, value.p); if (y.op == 0x529 && m.u8(y.p + 0x24) == 0 && useless(y)) { m.hit("a phi with one value because of another"); work.Enqueue(y); } Uses.add(y); }
                if (Uses.of(x.dst).Skip(i).Take(1).ToList() is [var (p, _)] && p == o) i++;
            }
            m.w8(x.p + 0x24, 1);
        }
        foreach (var x in phis()) if (m.u8(x.p + 0x24) != 0) x.remove();
    }
}
