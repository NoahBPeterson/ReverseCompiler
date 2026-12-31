/// <summary>rclow: a power of two that puts bits in their place is a shift of the source, not a product</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many products composed() wrote as shifts</summary>
        public long shls;
        /// <summary>`(a &lt;&lt; 28 | b) &lt;&lt; 32 | c`: the lifter holds every left shift by a constant as a product (one form for sums and addresses).  Up to AddrModes the compiler keeps the two apart.  OptTdCanonTree 1004c1f0 takes a shift over an `|`, `&amp;` or `^` into
        /// the operands (OptDistrib 1004ca30), and Factoring 100ae870 takes the common factor out again for operands that all are shifts (FactConst 100af4d0); with a product below, the two constants become one product (`a * 2^60 | b &lt;&lt; 32`) and there is nothing
        /// common left.  So two shifts one behind the other in the bytes with an `|` between them were two shifts in the source.  Alone, the two forms give the same code; the bits of an `|` or `^` are written with shifts in C.
        /// Option shlo: "0" off (default: no gain on the big functions), "1" operands of `|` and `^` and a shifted `|`, "2" operands of `&amp;` with a constant as well</summary>
        void composed() {
            shls = 0; string how = opts.Get("shlo") is { IsNone: false } f ? (string)f : env("RC_SHLO") ?? "0"; if (how == "0") return; scan();
            static N bare(N n) { while (n.op == "cv" && n.a.Count == 1 && n.a[0] is N m && n.T.c != 5 && m.T.c != 5) n = m; return n; }
            bool power(N n, out long k) { k = 0; if (n is not { op: "b" } || n.i != MUL || n.T.c == 5 || n.a[1] is not { op: "c" } c) return false; Int v = (Int)c.x; if (n.T.n < 8) v &= ((Int)1 << (int)(8 * n.T.n)) - 1; else if (v < 0) v += (Int)1 << 64;
                if (v < 2 || (v & (v - 1)) != 0) return false; while (v > 1) { v >>= 1; k++; } return true; }
            void turn(N n) { if (power(n, out long k)) { n.x = SHL; n.a[1] = C(k, 4); shls++; } }
            bool holder(N n) => n.op == "b" && n.T.c != 5 && (n.i is OR or XOR || how == "2" && n.i == AND && n.a[1] is { op: "c" });
            IEnumerable<N> leaves(N n, long op) { foreach (var a in n.a) if (a is not null) { var m = bare(a); if (m.op == "b" && m.i == op) foreach (var l in leaves(m, op)) yield return l; else yield return m; } }
            bool factor(N n) => power(n, out _) || n.op == "r" && n.isi && dfn.Get(n.i, []) is { Count: 1 } D && D[0].Item3.e is N e && power(bare(e), out _);
            var V = new HashSet<long>(); var bad = new HashSet<long>();                                     // variables that only operands of an `|` read
            foreach (var s in sts()) {
                var below = new HashSet<N>(ReferenceEqualityComparer.Instance);
                foreach (var n in s.nodes()) if (holder(n)) foreach (var a in n.a) if (a is not null) below.Add(bare(a));
                // every operand a multiple of a power of two and still not factored: as shifts Factoring 100ae870 would have taken the common one out (`(a << 7 | b) << 1`), so one of them was a product
                foreach (var n in s.nodes()) if (holder(n)) { var L = leaves(n, n.i).ToList(); if (L.All(factor)) foreach (var l in L) { below.Remove(l); if (l.op == "r" && l.isi) bad.Add(l.i); } }
                foreach (var n in s.nodes()) {
                    if (n.op == "r" && n.isi) (below.Contains(n) ? V : bad).Add(n.i);
                    if (below.Contains(n) || power(n, out _) && n.a[0] is N o && bare(o) is { op: "b" } b && b.i is OR or XOR) turn(n);
                }
            }
            foreach (long v in V) if (!bad.Contains(v) && dfn.Get(v, []) is { Count: 1 } D && !pweb.Contains(v) && D[0].Item3.e is N e) turn(bare(e));
        }
    }
}
