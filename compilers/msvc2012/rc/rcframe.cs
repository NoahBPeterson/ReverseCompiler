/// <summary>rcframe: the frame of a game function read backwards through StackPack (rc_passes.md section 9).
///
/// The compiler gives out the local area from its lowest offset upwards in the order of its colours: while the colours' sizes,
/// each rounded up to 16, add up to at most 0x80, they stand in the order of the element list (size ascending, inside a size
/// reference count descending, ties in the order in which the counts were reached); above that they are sorted by
/// count * 1000 / size, descending, with the compiler's own quicksort.  An object therefore ends where the next one begins (less
/// the alignment of that one), and the order of the offsets says which cells cannot be objects of their own.
///
///   rcframe show ADDR ..       cells of the local area with counts, and the partitions that fit</summary>
public static partial class rcframe {
    const string DOC = @"rcframe: the frame of a game function read backwards through StackPack (rc_passes.md section 9).

The compiler gives out the local area from its lowest offset upwards in the order of its colours: while the colours' sizes,
each rounded up to 16, add up to at most 0x80, they stand in the order of the element list (size ascending, inside a size
reference count descending, ties in the order in which the counts were reached); above that they are sorted by
count * 1000 / size, descending, with the compiler's own quicksort.  An object therefore ends where the next one begins (less
the alignment of that one), and the order of the offsets says which cells cannot be objects of their own.

  rcframe show ADDR ..       cells of the local area with counts, and the partitions that fit
";

    public static long LIMIT = 0x80;

    /// <summary>one offset of the local area: used bytes, references, position of the last one, address taken, read, written, and the
    /// number of the object whose parts are written one by one and read as a whole</summary>
    // rcframe.py:20
    public partial class Cell : IRepr {
        public long off, w, n, at;
        public bool esc, hold;
        public long rd, wr, mix;
        /// <summary>register classes (1 integer, 2 xmm) and widths (sum of the powers of two) of the accesses</summary>
        public long classes, widths;

        // rcframe.py:25
        public Cell(long off) => (this.off, w, n, at, esc, rd, wr, mix) = (off, 0, 0, 0, false, 0, 0, 0);

        // rcframe.py:28
        public string Repr() => F("%d:%d x%d%s%s%s", off, w, n, esc ? "&" : "", rd != 0 ? "r" : "", wr != 0 ? "w" : "");
    }

    /// <summary>(offset of the area's lowest byte, its size, cells with offsets relative to it); references are counted the way
    /// AddStackElement does: blocks in list order, source operands before destinations</summary>
    // rcframe.py:32
    public static (long, long, Lst<rcframe.Cell>) cells(rclow.Lift L) {
        var call = list(L.args.Keys.Where(k => L.ins[k].mn == "call" && L.fn.rsp.Get(k) is not null).Select(k => L.fn.rsp[k]!.Value + 0x20));
        long floor = max(call + list(L.args.Values.SelectMany(A => A).Where(t => t.Item1.IsTup && (long)t.Item1[1] < 0).Select(t => (long)t.Item1[1] + 8)) + L.jumpargs() + [-L.fn.frame]);
        floor += mod(floor + 8, 16) != 0 ? mod(-(floor + 8), 16) : 0;    // rsp is a multiple of 16 behind the prologue
        Dict<long, rcframe.Cell> C = new(); long n = 0; L.touch.Clear();
        Set<string> named = new(L.ins.SelectMany(x => x.ops).SelectMany(o => new[] { o.k == "r" ? o.reg : null, o.@base, o.index }).Where(r => on(r)).Select(r => r!));
        var (free, xfree) = (INT.Any(r => !named.Has(r)), range(6, 16).Any(i => !named.Has("xmm" + i)));
        foreach (var b in sorted(L.fn.blocks, b => b.start))
            for (long k = b.start; k < b.end; k++) {
                var x = L.ins[k];
                for (long i = x.ops.Count - 1; i >= 0; i--) {
                    var o = x.ops[i];
                    if (o.k != "m") continue;
                    long? off = L.soff(o, k);
                    if (off is null && on(o.index) && L.fr.Get(k) is not null) {
                        var st = L.fr[k];
                        off = o.@base == "rsp" ? L.fn.rsp.Get(k) : st.TryGet(o.@base!, out long v) ? v : st.TryGet(o.index!, out long u) ? u : null;
                        off = off is null ? null : off + o.disp;
                    }
                    if (off is null || L.saves.Has(off.Value) || !(floor <= off && off < 0)) continue;
                    n += 1;
                    var c = C.SetDefault(off.Value, new Cell(off.Value - floor));
                    var T = L.touch.SetDefault(b.idx, () => []);
                    T.Add(new(b.idx, (int)n, x.mn == "lea" || on(o.index) ? 'e' : i == 0 && x.mn.StartsWith("mov") ? 's' : 'l', off.Value - floor, max(fdiv(o.w, 8), 1)));
                    if (x.mn == "lea" || on(o.index)) c.esc = true;
                    else {
                        c.w = max(c.w, fdiv(o.w, 8));
                        bool r = i > 0 || !x.mn.StartsWith("mov", "set");
                        c.rd += r ? 1 : 0;
                        c.wr += i == 0 && !x.mn.StartsWith("cmp", "test", "ucomi", "comi", "call", "jmp", "push", "div", "idiv", "mul") ? 1 : 0;
                        bool xmm = x.ops.Any(p => p.k == "r" && p.reg!.StartsWith("xmm"));
                        c.hold = c.hold || (xmm ? xfree : free);
                        c.classes |= xmm ? 2L : x.ops.Any(p => p.k == "r") ? 1L : 0L;
                        c.widths |= fdiv(o.w, 8);
                    }
                    c.n += 1;
                    c.at = n;
                }
            }
        foreach (var (o, z) in (L.odds ?? new()).Items)        // set in parts and read whole: these cells are one object
            foreach (var (off, c) in C.Items)
                if (o <= off && off < o + z) c.mix = o - floor + 1;
        var s = list((L.saves | L.fn.wall).Where(o => floor < o && o < 0));
        long top = (on(s) ? min(s) : 0) - floor;
        var A = list(sorted(C.Keys).Select(o => C[o]));
        // GrgIdentifyCandidates 100de7e0 makes every operand of a variable whose address is not taken a register candidate, so two operands on the same bytes meet in a register only when they have one size, one offset and one
        // register class; else the value goes through the cell although registers are free: `*(s4*)&f`, a struct of 4 or 8 bytes written whole and read by members
        if (L.opts.Get("nospill") != "1")
            foreach (var (i, c) in enumerate(A))
                if (c.classes == 3 || (c.widths & c.widths - 1) != 0 || i > 0 && A[i - 1].off + A[i - 1].w > c.off || i + 1 < A.Count && c.off + c.w > A[i + 1].off) c.hold = false;
        long end = max(list(A.Select(c => c.off + max(c.w, 1))) + [0]);
        return (floor, fdiv(top, 16) * 16 >= end ? fdiv(top, 16) * 16 : top, A);    // the local area is a multiple of 16 bytes
    }

    /// <summary>offsets the compiler gives to objects [(size, align, count, position)] -> list of offsets in the order given</summary>
    // rcframe.py:75
    public static Lst<long> lay(Lst<(long, long, long, long)> O) {
        var E = sorted(range(O.Count), i => (O[i].Item1, -O[i].Item3, O[i].Item4));
        if (sum(E, i => -fdiv(-O[i].Item1, 16) * 16) > LIMIT) {
            var cols = list(E.Select(i => new Obj([("size", O[i].Item1), ("count", O[i].Item3), ("gs", 0), ("i", i)])));
            rcstack.qsort(Val.Of(cols), 0, cols.Count - 1, 1);
            E = list(cols.Select(c => c.Long("i")));
        }
        long at = 0; var @out = new Lst<long>([0]) * O.Count;
        foreach (long i in E) {
            var (z, a, _, _) = O[i];
            at = -fdiv(-at, a) * a;
            @out[i] = at;
            at += -fdiv(-z, a) * a;
        }
        return @out;
    }

    /// <summary>the integer registers a call leaves alone</summary>
    static readonly string[] INT = ["rbx", "rbp", "rsi", "rdi", "r12", "r13", "r14", "r15"];

    // -log2 of how often a cell begins an object of its own / belongs to the object in front of it, counted on the true sources of
    // 70 functions, by (kind of cell, the object in front holds an address that is taken)
    public static readonly Dict<(string, long), double> NEW = new([(("&", 1), 0.5), (("&", 0), 0.5), (("ro", 1), 7.0), (("ro", 0), 5.0), (("wo", 1), 6.2), (("wo", 0), 3.2), (("rw", 1), 3.8), (("rw", 0), 0.1)]);
    public static readonly Dict<(string, long), double> SAME = new([(("&", 1), 1.9), (("&", 0), 1.9), (("ro", 1), 0.0), (("ro", 0), 0.1), (("wo", 1), 0.0), (("wo", 0), 0.2), (("rw", 1), 0.1), (("rw", 0), 3.7)]);

    // rcframe.py:97
    public static string kind(rcframe.Cell c) => c.esc ? "&" : c.rd != 0 && c.wr != 0 ? "rw" : c.rd != 0 ? "ro" : "wo";

    /// <summary>price of an object of z bytes with num references, the last one at pos, behind `last` in the list of AddStackElement 10091770: sizes going up, in one size the references going down, then the
    /// earlier one first.  null: a larger object in front</summary>
    static double? after((long, long, long)? last, long z, long num, long pos) =>
        last is not (long, long, long) q ? 0.0 : q.Item1 > z ? null : q.Item1 == z && (q.Item2 < num || q.Item2 == num && q.Item3 > pos) ? min(2.0 + (num - q.Item2), 6.0) : 0.0;

    /// <summary>references of the cells i .. j as one object, and as several objects of different scopes in one place (Lift.apart): the one with the most comes first in the list and takes the place, the others find it free
    /// (colorElemental 10052ec0).  The second only when the order asks for it</summary>
    static Lst<(long, long, double)> refs(Func<long, long, (long, long)>? most, long i, long j, long cnt, long at) =>
        most is not null && most(i, j) is var (c, p) && c < cnt ? [(cnt, at, 0.0), (c, p, 0.5)] : [(cnt, at, 0.0)];

    /// <summary>the objects of a layout whose place in the order fits only when the cells held several objects</summary>
    public static Lst<int> apart(Lst<rcframe.Cell> C, Lst<(long, long, long, long, long)> O, Func<long, long, (long, long)> most) {
        if (O.Sum(o => -fdiv(-o.Item4, 16) * 16) > LIMIT) return [];
        Lst<(double, (long, long, long)?, Lst<int>)> S = [(0.0, null, [])];
        foreach (var (k, (i, n, s, z, a)) in enumerate(O)) {
            var L = range(i, i + n).Select(x => C[x]).ToLst(); Lst<(double, (long, long, long)?, Lst<int>)> T = [];
            foreach (var (num, pos, w) in refs(L.Any(c => c.esc) ? most : null, i, i + n - 1, L.Sum(c => c.n), L.Max(c => c.at)))
                foreach (var (w0, last, M) in S)
                    if (after(last, z, num, pos) is double wo) T.Add((w0 + w + wo, (z, num, pos), w > 0 ? M + [(int)k] : M));
            S = T;
        }
        return S.Count == 0 ? [] : S.MinBy(q => q.Item1).Item3;
    }

    /// <summary>partitions of the cells into objects that StackPack would have laid out like the game: [(cost, [(first cell, number of
    /// cells, offset, size, alignment)])], cheapest first.  said = {offset: size known from a prototype}.  The reference counts
    /// seen in the final code are those of frame time only as long as no later pass changes them, so they weigh, sizes decide.</summary>
    // rcframe.py:101
    public static Lst<(double, Lst<(long, long, long, long, long)>)> fit(long area, Lst<rcframe.Cell> C, Dict<long, long>? said = null, long keep = 300, long best = 12, double table = 4.0, double more = 4.0, Func<long, long, (long, long)>? most = null, bool whole8 = true) {
        said = on(said) ? said : new();
        long n = C.Count;
        if (n == 0) return [];
        // states at cell i grow with the number of (i, j) pairs: narrow the beam on large frames so the
        // partition stays bounded (with the default width of 300, frames of up to 57 cells are unchanged)
        keep = min(keep, max(4, 1000000 / max(1, n * n)));
        Lst<(double, Lst<(long, long, long, long, long)>)> @out = [];
        foreach (bool dense in new[] { false, true }) {
            // next cell -> (cost, last (size, count, at), sum, objects, end, escaped)
            Dict<long, Lst<(double, (long, long, long)?, long, Lst<(long, long, long, long, long)>, long, bool)>> S = new([(0, [(0.0, null, 0, [], 0, false)])]);
            for (long i = 0; i < n; i++) {
                var P = S.Pop(i, []);
                if (!on(P)) continue;
                P.Sort(p => p.Item1);
                P = P.Cut(null, keep);
                long f = C[i].off;
                long ext = 0, held = 0; bool esc = false, whole = false; long cnt = 0, at = 0; double w = 0.0;    // ext: first byte behind the bytes used
                for (long j = i; j < n; j++) {
                    var c = C[j];
                    if (j > i) w += SAME[(kind(c), esc ? 1 : 0)];
                    ext = max(ext, c.off + max(c.w, 1));
                    esc |= c.esc;
                    // NColProcessCandidateRegion 10068680: a register candidate stays in memory only when no register is left for a part of its life.  A cell that is written and read (one width, one register class) although
                    // a register a call leaves alone is never named in the function belongs to an object whose address is taken, or to a volatile one
                    whole |= c.mix != 0;
                    held += c.hold && c.rd != 0 && c.wr != 0 ? 1 : 0;
                    cnt += c.n;
                    at = max(at, c.at);
                    long top = j == n - 1 ? area : C[j + 1].off;
                    if (ext > top || c.mix != 0 && j < n - 1 && C[j + 1].mix == c.mix) continue;    // overlaps the next cell, or belongs together with it
                    long wide = min(max(new Lst<long>([1]) + list(range(i, j + 1).Select(k => C[k].w))), 16);
                    var R = refs(dense || !esc || ext - f > LIMIT ? null : most, i, j, cnt, at);
                    foreach (var p in P) {
                        double ws = w + (i != 0 ? NEW[(kind(C[i]), p.Item6 ? 1 : 0)] : 0.0) + (esc || whole ? 0.0 : 6.0 * held);
                        var q = p.Item2;
                        foreach (long a in new long[] { 1, 2, 4, 8, 16 }) {
                            long s = -fdiv(-p.Item5, a) * a;       // where the next free place with this alignment is
                            if (a < wide || s > f || s < f && (i == j && !esc && s + ext - f > f)) continue;
                            double below = s == f || i == 0 ? 0.0 : 3.0;    // its first bytes are never touched
                            if (s == f && p.Item5 < f && a > 1 && -fdiv(-p.Item5, fdiv(a, 2)) * fdiv(a, 2) == s && fdiv(a, 2) >= wide) below += 0.1;    // more alignment than needed
                            long g = top - s;
                            Dict<long, double> Z;
                            if (i == j && !esc && s == f && c.mix == 0) Z = new([(ext - s, 0.0)]);    // a plain variable: exactly its width
                            else {
                                Z = new();
                                foreach (long z in new[] { g, -fdiv(-(ext - s), 16) * 16, -fdiv(-(ext - s), 8) * 8, -fdiv(-(ext - s), 4) * 4, ext - s, g - 4, g - 8, g - 12 })
                                    if (ext - s <= z && z <= g && g - z < 16 && !Z.Has(z)) Z[z] = z == g ? 0.0 : 0.3;
                            }
                            foreach (var (z, wz) in Z.Items) {
                                long end = s + -fdiv(-z, a) * a;
                                if (end > top) continue;
                                long m = whole8 ? min(wide, 8) : 1;    // the size of a type is a multiple of its alignment, and a member of 8 bytes gives 8
                                if (mod(z, m) != 0) continue;
                                double c1 = ws + wz + below + (said.Has(s) && -fdiv(-said[s], m) * m != z ? 2.0 : 0);
                                // MdmSizeBasedAlignment 10197f60, asked by getsym 10123ee0 for every automatic the front end hands over with a name (its own `$S1` too): 2..7 bytes lie at a multiple of 4, 8..63 at one
                                // of 8, more at one of 16.  Less has only a nameless temporary of the front end (do_allotemp 10116630: its type's own alignment), one of the back end (newnametabwithname
                                // 10122d40: at most 8), or a local declared with an alignment.  That is an order of the layouts, no proof: any weight from 2 to 4 gives the same first texts
                                if (table > 0 && a < rcil2c.Printer.bysize(z)) c1 += p.Item4.Any(o => o.Item5 < rcil2c.Printer.bysize(o.Item4)) ? min(0.5, table) : table;
                                // MORE than the table, although the size is no multiple of it, has no type: the size of a struct is a multiple of its alignment.  Left are the parameter of an expanded function, a number of
                                // 1 to 4 bytes in a slot of 8 (ActualsToFormals 10060930), and the temporary for a struct handed over by value (MdmTransformArgs 100dfda0: at least 16), which the function never reads;
                                // else the object in front is larger than what is touched of it
                                if (more > 0 && a > rcil2c.Printer.bysize(z) && mod(z, a) != 0 && !(a == 8 && z is 1 or 2 or 4) && range(i, j + 1).Any(k => C[k].rd != 0)) c1 += more;
                                if (dense && q is (long, long, long) last) {
                                    var (d0, d) = (fdiv(last.Item2 * 1000, last.Item1), fdiv(cnt * 1000, z));
                                    if (d0 < d) {
                                        if (d0 * 2 < d && last.Item2 + 2 < cnt) continue;
                                        c1 += 3.0;
                                    }
                                }
                                long t = p.Item3 + -fdiv(-z, 16) * 16;
                                if (!dense && t > LIMIT) continue;
                                foreach (var (num, pos, wr) in R)
                                    if (dense) S.SetDefault(j + 1, () => []).Add((p.Item1 + c1, (z, cnt, at), t, p.Item4 + [(i, j - i + 1, s, z, a)], end, esc));
                                    else if (after(q, z, num, pos) is double wo) S.SetDefault(j + 1, () => []).Add((p.Item1 + c1 + wo + wr, (z, num, pos), t, p.Item4 + [(i, j - i + 1, s, z, a)], end, esc));
                            }
                        }
                    }
                }
            }
            @out.Extend(S.Get(n, []).Where(p => dense == (p.Item3 > LIMIT)).Select(p => (p.Item1, list(p.Item4))));
        }
        @out.Sort(x => (x.Item1, x.Item2.Count));
        Lst<(double, Lst<(long, long, long, long, long)>)> res = []; Set<Tup> seen = [];
        foreach (var (c, O) in @out) {
            var k = new Tup(O.Select(o => (Val)new Tup(o.Item1, o.Item2)).ToArray());
            if (!seen.Has(k)) {
                seen.Add(k);
                res.Add((c, O));
                if (res.Count >= best) break;
            }
        }
        return res;
    }

    // rcframe.py:183
    public static void main(Lst<string> argv) {
        if (argv.Cut(0, 1) != ["show"]) { print(DOC); return; }
        foreach (string a in argv.Cut(1)) {
            var L = new rclow.Lift(a, new Obj());
            var (f, z, C) = cells(L);
            print("==", a, "area", z, " ".Join(C.Select(c => repr(c))));
            var said = dict(L.said.Items.Where(t => t.k < 0).Select(t => (t.k - f, t.v)));
            foreach (var (c, O) in fit(z, C, said, most: L.most(C)).Cut(null, 6))
                print(F("  %.1f", c), " ".Join(O.Select(o => F("[%d:%d %s]", o.Item3, o.Item4, "+".Join(range(o.Item1, o.Item1 + o.Item2).Select(k => str(C[k].off)))))), "split " + " ".Join(apart(C, O, L.most(C)).Select(k => str(O[k].Item3))));
        }
    }
}
