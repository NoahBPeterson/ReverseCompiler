using Ty = (Val c, long n);
using X = (string t, (Val c, long n) T, long p);

public static partial class rcil2c {
    public partial class Printer {
        /// <summary>narrow bitfield extraction (size &lt; 4): c1xx lowers bitfield reads directly at the storage unit width
        /// (`(x >>u1 #S) &amp;u1 #M`, `x &amp;u1 #M`, `(x &lt;&lt;s1 #L) >>s1 #R`) without integer promotion to s4, whereas C++
        /// shift/mask expressions promote to int and leave extra 0x514 conversions. Using a local bitfield struct helper
        /// `bf&lt;T, S, W>(x)` recovers the exact narrow IL0 without extra copies or casts.</summary>
        public X? bitfield(rcil.Row r, Ty T, Lst<rcil.Leaf> src, Dict<long, rcil.Leaf> by_p) {
            if (on(F.low) || T.n >= 4 || src.Count != 2) return null;
            long bits = 8 * T.n;
            long c = cls(T);
            // Unsigned bitfield: `(x >> #S) & #M` or `x & #M` where M = (1 << W) - 1
            if (r.op == 0x531 && c == 2 && constval(src[1]) is Int mv && mv > 0) {
                ulong m = (ulong)mv;
                if ((m & (m + 1)) != 0) return null;
                int w = 0;
                for (ulong t = m; t != 0; t >>= 1) w++;
                if (w >= bits) return null;
                long sh = 0;
                rcil.Leaf xleaf = src[0];
                var xby = by_p;
                if (defrow(src[0]) is { op: 0x537 } q && rty(q) == T) {
                    var (qs, _, qby) = S.tops(q);
                    if (qs.Count == 2 && constval(qs[1]) is Int sv && sv > 0 && sv + w <= bits) {
                        sh = (long)sv;
                        xleaf = qs[0];
                        xby = qby;
                    }
                }
                if (sh + w > bits) return null;
                need.Add("bf");
                return ($"bf<{tn(T)}, {sh}, {w}>({cast(leaf(xleaf, xby), T).t})", T, 1);
            }
            // Signed bitfield: `(x << #L) >> #R` where R >= L and W = bits - R >= 1, S = R - L
            if (r.op == 0x537 && c == 1 && constval(src[1]) is Int rv && rv > 0 && rv < bits) {
                if (defrow(src[0]) is { op: 0x530 } q && rty(q) == T) {
                    var (qs, _, qby) = S.tops(q);
                    if (qs.Count == 2 && constval(qs[1]) is Int lv && lv >= 0 && rv >= lv) {
                        long w = bits - (long)rv;
                        long sh = (long)rv - (long)lv;
                        if (w >= 1 && sh + w <= bits) {
                            need.Add("bf");
                            return ($"bf<{tn(T)}, {sh}, {w}>({cast(leaf(qs[0], qby), T).t})", T, 1);
                        }
                    }
                }
            }
            return null;
        }

        /// <summary>true when `q` is an integer widening 0x514 whose target type has the same width (>= 4) as `want`
        /// with opposite signedness (e.g. `(u4)u2` stored into `s4`, or `(s8)s4` added to `u8`): c1xx folds the outer
        /// cast onto the inner widening, so `cv&lt;have>()` is required to preserve the 0x514 type.</summary>
        public bool isWide514(rcil.Row? q, Ty want) {
            if (on(F.low) || q is not { op: 0x514 }) return false;
            var have = rty(q);
            if (have.n < 4 || have.n != want.n || cls(have) is not (1 or 2) || cls(want) is not (1 or 2) || cls(have) == cls(want)) return false;
            var qs = S.tops(q).Item1;
            return qs.Count == 1 && qs[0].cls is 1 or 2 && qs[0].size < have.n;
        }

        /// <summary>unique narrow string literal of exact byte length `tsize - 1` for a `??_C@_0` symbol passed to
        /// CRT string intrinsics (strcmp, strlen, strcpy, strcat, memcmp). CgiBlockIntrin / CgiLowerIntrin 10151f20
        /// and GoptFoldConstantStrlen 10156070 inspect `SsrIsInConst 101562c0` and the literal's length to pick
        /// unrolled compares (&lt;=4 B), a counted loop (5..8 B), or an external call (&gt;=9 B).</summary>
        Dict<long, string> strlits = new();
        public string? strlit(rcil.Leaf o) {
            if (on(F.low)) return null;
            if (defrow(o) is { op: 0x50d } q && S.tops(q).Item1 is { Count: 1 } qs) o = qs[0];
            if (o.k != 3 || !on(o.sym)) return null;
            long b = @base(o.sym!.Value);
            if (b != o.sym!.Value || !syms.TryGet(b, out var d) || d.name is null || !d.name.StartsWith("??_C@_0")) return null;
            long sz = d.tsize ?? 0;
            if (sz < 1 || sz > 4096) return null;
            if (strlits.TryGet(b, out var got)) return got;
            long len = sz - 1;
            if (len == 0) return strlits[b] = "\"\"";
            const string A = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
            int id = strlits.Count;
            var ch = new char[len];
            for (long i = 0; i < len; i++) ch[i] = 'a';
            int v = id;
            for (long i = len - 1; i >= 0 && (i == len - 1 || v > 0); i--) { ch[i] = A[v % A.Length]; v /= A.Length; }
            return strlits[b] = "\"" + new string(ch) + "\"";
        }

        /// <summary>true when the expression tree of `o` reads an address-taken or struct-member local, where wrapping
        /// the argument of an intrinsic (`sqrtf`/`sqrt`, op_553) in `mv&lt;T>()` causes ExamineInlinee to materialize a
        /// spurious `op_510` temporary before `op_553`.</summary>
        public bool hasAddrLoad(rcil.Leaf o) {
            var q0 = defrow(o);
            if (q0 is null) return false;
            foreach (long i in tree(q0)) {
                var r = rowat(i);
                foreach (var l in r.src ?? []) {
                    if (l.k == 2 && on(l.sym)) {
                        long b = @base(l.sym!.Value);
                        if (syms.TryGet(b, out var d) && (((d.f9 ?? 0) & 2) != 0 || d.cls == 6)) return true;
                    }
                    if (l.k == 6) return true;
                }
            }
            return false;
        }

        /// <summary>plain 8-byte pointer/int locals (`kind` 3/4, `cls` 1/2, `tsize` 8) used as base of a flagged (`0x40000`)
        /// `op_52c` (`!(v + #c)`) inside a call/intrinsic argument list where `fr&lt;c>(v)` would take `&amp;v` and force
        /// ExamineInlinee/KilledBetween to hoist a spurious `V = !(v + #c)` temporary. Declaring such a local as a 1-field
        /// `union` (`union U_v { struct { P f; } m; char all[8]; }`) sets FE+0x3f bit 6 so RdrSetUnionAccess 100b8920
        /// sets `0x40000` inline with zero `fr` call, zero `&amp;v`, and zero hoisted temp.</summary>
        Set<long> flagbase = [];
        public void collectFlagBase() {
            flagbase = [];
            if (on(F.low)) return;
            var inCall = new Set<long>();
            foreach (var r in F.rows)
                if ((r.fl & 1) != 0 && r.op is 0x545 or 0x553)
                    foreach (long i in tree(r)) inCall.Add(i);
            foreach (var r in F.rows) {
                if ((r.fl & 1) == 0 || r.op != 0x52c || !inCall.Has(r.i!.Value) || r.dst is not { Count: > 0 } || ((r.dst[0].lfl ?? 0) & FLAG) == 0) continue;
                var (src, _, _) = S.tops(r);
                if (src.Count != 2 || src[0].k != 2 || !on(src[0].sym) || constval(src[1]) is not Int c || c < 0) continue;
                long b = @base(src[0].sym!.Value);
                if (b != src[0].sym!.Value || !syms.TryGet(b, out var d)) continue;
                if (d.kind is not (3 or 4) || d.cls is not (1 or 2) || d.tsize != 8 || ((d.f9 ?? 0) & 2) != 0 || vol.Get(b, 0) != 0) continue;
                if ((acc.Get(b) ?? []).All(a => a.Item1 == 0 && a.Item3 <= 8)) flagbase.Add(b);
            }
        }
    }
}
