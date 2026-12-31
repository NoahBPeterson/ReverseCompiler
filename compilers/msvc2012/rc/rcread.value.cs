using System; using System.Linq; using System.Collections.Generic; using System.Globalization;

/// <summary>What the instructions work out, compared without registers, order, copies and places in the frame.  The passes behind the optimizer give values registers (NColor 10066390), an order (Schedule 100bf7e0) and places in the frame (StackPack::colorElemental 10052ec0):
/// one wrong decision there or before changes many rows at once, and a step that puts a decision right can raise the rows.  Here every instruction is a value: the operation and the values it reads, followed back through copies, spills and additions of constants some levels deep; the count is how many values only one side has</summary>
public static partial class rcread {
    sealed class Vn { public ulong[] h = new ulong[DEPTH + 1]; public long off; public bool sp; }
    const int DEPTH = 3;
    static ulong mix(ulong a, ulong b) { unchecked { a ^= b + 0x9e3779b97f4a7c15UL + (a << 6) + (a >> 2); a *= 0xff51afd7ed558ccdUL; return a ^ (a >> 33); } }
    static ulong hashed(string s) { unchecked { ulong h = 1469598103934665603UL; foreach (char c in s) { h ^= c; h *= 1099511628211UL; } return h; } }
    static Vn leaf(string s) { var v = new Vn(); ulong w = hashed(s); for (int i = 0; i <= DEPTH; i++) v.h[i] = w; return v; }
    static readonly Dictionary<string, string> REG64 = regs64();
    static Dictionary<string, string> regs64() {
        var D = new Dictionary<string, string>(); foreach (var r in new[] { "ax", "bx", "cx", "dx" }) { D["r" + r] = D["e" + r] = D[r] = D[r[0] + "l"] = D[r[0] + "h"] = "r" + r; } foreach (var r in new[] { "si", "di", "bp", "sp" }) { D["r" + r] = D["e" + r] = D[r] = D[r + "l"] = "r" + r; }
        for (int i = 8; i < 16; i++) D["r" + i] = D["r" + i + "d"] = D["r" + i + "w"] = D["r" + i + "b"] = "r" + i; for (int i = 0; i < 16; i++) D["xmm" + i] = D["ymm" + i] = "xmm" + i; return D;
    }
    static readonly HashSet<string> COPY1 = ["mov", "movaps", "movups", "movapd", "movupd", "movdqa", "movdqu", "movss", "movsd", "movq", "movd", "movabs"], EITHER = ["add", "addss", "addsd", "addps", "addpd", "mulss", "mulsd", "mulps", "mulpd", "imul", "and", "or", "xor", "andps", "orps", "xorps", "paddd", "pand", "por", "pxor"],
        CMP = ["cmp", "test", "comiss", "ucomiss", "comisd", "ucomisd", "bt", "ptest"], UNARY = ["pshufd", "sqrtss", "sqrtsd", "sqrtps", "rcpps", "rsqrtps", "rcpss", "rsqrtss", "movzx", "movsx", "movsxd", "pshuflw", "bsf", "bsr"], ZERO = ["xor", "xorps", "xorpd", "pxor", "sub"];
    /// <summary>the values of one side, one list for every depth</summary>
    static List<ulong>[] worked(Lst<rccmp.GI> G, List<(ulong value, bool turned)>? sides = null) {
        var M = new List<ulong>[DEPTH + 1]; for (int i = 0; i <= DEPTH; i++) M[i] = new(); var R = new Dictionary<string, Vn>(); var F = new Dictionary<long, Vn>(); var sp = leaf("frame"); sp.sp = true; R["rsp"] = sp; Vn flags = leaf("flags");
        Vn reg(string r) => R.TryGetValue(r, out var v) ? v : leaf(r.StartsWith('x') ? "fin" : "in"); void item(Vn v) { for (int i = 0; i <= DEPTH; i++) M[i].Add(v.h[i]); }
        Vn op(string name, params Vn[] A) { var v = new Vn(); ulong n = hashed(name); v.h[0] = n; for (int d = 1; d <= DEPTH; d++) { ulong h = n; foreach (var a in A) h = mix(h, mix(a.h[d - 1], unchecked((ulong)a.off))); v.h[d] = h; } return v; }
        Vn plus(Vn a, long k) { var v = new Vn { off = unchecked(a.off + k), sp = a.sp }; a.h.CopyTo(v.h, 0); return v; }
        long num(string s) { bool neg = s.StartsWith('-'); if (neg) s = s[1..].Trim(); long n = s.StartsWith("0x") ? unchecked((long)ulong.Parse(s[2..], NumberStyles.HexNumber)) : long.TryParse(s, out var q) ? q : 0; return neg ? unchecked(-n) : n; }
        // the address in the brackets: base, index and constant
        Vn address(string m) {
            int i = m.IndexOf('['), j = m.IndexOf(']'); string e = m[(i + 1)..j]; if (e.StartsWith("rip")) return leaf("global"); Vn? b = null; long k = 0; foreach (var part in e.Replace("- ", "+ -").Split('+')) {
                string p = part.Trim(); if (p == "") continue; if (p.Contains('*')) { var w = p.Split('*'); var x = op("times" + w[1].Trim(), reg(REG64.GetValueOrDefault(w[0].Trim(), w[0]))); b = b is null ? x : op("index", b, x); } else if (REG64.TryGetValue(p, out var r)) { var x = reg(r); b = b is null ? x : op("index", b, x); } else k = unchecked(k + num(p)); }
            return plus(b ?? leaf("absolute"), k);
        }
        Vn read(string o) { if (o.Contains('[')) { var a = address(o); if (a.sp) return F.TryGetValue(a.off, out var s) ? s : leaf("slot"); int i = o.IndexOf(" ptr"); var v = op("load " + (i > 0 ? o[..i] : ""), a); item(v); return v; } if (REG64.TryGetValue(o, out var r)) return reg(r); var c = leaf("constant " + num(o)); return c; }
        void write(string o, Vn v) { if (o.Contains('[')) { var a = address(o); if (a.sp) { F[a.off] = v; return; } int i = o.IndexOf(" ptr"); item(op("store " + (i > 0 ? o[..i] : ""), a, v)); } else if (REG64.TryGetValue(o, out var r)) R[r] = v; }
        foreach (var g in G) {
            string mn = g.mn; var O = g.ops == "" ? [] : g.ops.Split(',').Select(x => x.Trim()).ToArray(); try {
                if (mn == "call") { item(op("call")); foreach (var r in new[] { "rax", "rcx", "rdx", "r8", "r9", "r10", "r11", "xmm0", "xmm1", "xmm2", "xmm3", "xmm4", "xmm5" }) R[r] = leaf(r is "rax" or "xmm0" ? "answer" : "lost"); continue; }
                if (mn is "ret" or "nop" or "pop" or "leave" or "int3") continue; if (mn == "push") { R["rsp"] = plus(R["rsp"], -8); continue; } if (mn == "jmp") continue; if (mn[0] == 'j') { item(op("jump", flags)); continue; }
                if (CMP.Contains(mn)) { var (a, b) = (read(O[0]), read(O[1])); if (a.h[DEPTH] > b.h[DEPTH]) (a, b) = (b, a); flags = op("compare", a, b); continue; }
                if (mn.StartsWith("set") && O.Length == 1) { var v = op("set", flags); item(v); write(O[0], v); continue; } if (mn.StartsWith("cmov")) { var (a, b) = (read(O[0]), read(O[1])); if (a.h[DEPTH] > b.h[DEPTH]) (a, b) = (b, a); var v = op("choice", a, b, flags); item(v); write(O[0], v); continue; }
                if (mn == "lea") { write(O[0], address(O[1])); continue; } if (O.Length == 2 && COPY1.Contains(mn)) { write(O[0], read(O[1])); continue; }
                if (O.Length == 2 && O[0] == O[1] && ZERO.Contains(mn)) { write(O[0], leaf("constant 0")); continue; }
                if (O.Length == 2 && mn is "add" or "sub" && O[0] is var d && !d.Contains('[') && O.Length == 2 && (char.IsDigit(O[1][0]) || O[1][0] == '-')) { var v = plus(read(d), mn == "add" ? num(O[1]) : -num(O[1])); flags = v; write(d, v); continue; } if (mn is "inc" or "dec" && !O[0].Contains('[')) { var v = plus(read(O[0]), mn == "inc" ? 1 : -1); flags = v; write(O[0], v); continue; }
                if (O.Length >= 2 && (UNARY.Contains(mn) || mn.StartsWith("cvt")) || O.Length == 3 && mn == "imul") { var v = op(mn, O.Skip(1).Select(read).ToArray()); item(v); write(O[0], v); continue; }
                if (O.Length == 1 && mn is "mul" or "imul" or "div" or "idiv") { var v = op(mn, reg("rax"), read(O[0])); item(v); R["rax"] = v; R["rdx"] = op("high", v); continue; }
                if (O.Length == 0) { var v = op(mn, reg("rax")); if (mn is "cdq" or "cqo") R["rdx"] = v; else if (mn is "cdqe" or "cwde") R["rax"] = v; item(v); continue; }
                { var A = O.Select(read).ToArray(); bool turned = false; if (A.Length == 2 && EITHER.Contains(mn) && A[0].h[DEPTH] > A[1].h[DEPTH]) { (A[0], A[1]) = (A[1], A[0]); turned = true; } var v = op(mn, A); if (A.Length == 2 && EITHER.Contains(mn) && A[0].h[DEPTH] != A[1].h[DEPTH]) sides?.Add((v.h[DEPTH], turned)); item(v); flags = v; write(O[0], v); }
            } catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or FormatException or OverflowException) { item(op(mn)); }
        }
        return M;
    }
    /// <summary>operations whose two sides may change places (sums, products, ..): how many both codes work out, and how many of these with the sides the other way round.  OptLeftWeightTree 100abf60 puts the heavier side first; for a plain variable the weight is its number, for a load the number of its pointer</summary>
    public static (long both, long other) sides(rccmp.Res r) {
        if (r.G is null || r.O is null) return (0, 0); var A = new List<(ulong value, bool turned)>(); var B = new List<(ulong value, bool turned)>(); worked(r.G, A); worked(r.O, B); long n = 0, k = 0; var H = B.GroupBy(x => x.value).ToDictionary(g => g.Key, g => (yes: g.Count(x => x.turned), no: g.Count(x => !x.turned)));
        foreach (var g in A.GroupBy(x => x.value)) if (H.TryGetValue(g.Key, out var h)) { int yes = g.Count(x => x.turned), no = g.Count() - yes; int all = Math.Min(yes + no, h.yes + h.no), same = Math.Min(yes, h.yes) + Math.Min(no, h.no); n += all; k += Math.Max(0, all - same); } return (n, k);
    }
    /// <summary>values that only one side has, by how far they are followed back (0: the operation alone)</summary>
    public static long[] values(rccmp.Res r) {
        if (r.G is null || r.O is null) return [1 << 20, 1 << 20, 1 << 20, 1 << 20]; var (A, B) = (worked(r.G), worked(r.O)); var N = new long[DEPTH + 1];
        for (int d = 0; d <= DEPTH; d++) { var C = new Dictionary<ulong, int>(); foreach (ulong x in A[d]) C[x] = C.GetValueOrDefault(x) + 1; foreach (ulong x in B[d]) C[x] = C.GetValueOrDefault(x) - 1; N[d] = C.Values.Sum(x => (long)Math.Abs(x)); } return N;
    }
}
