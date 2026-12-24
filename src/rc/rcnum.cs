/// <summary>rcnum - how many dead locals put the operands of commutative operations in the game's order.
///
/// Why: the optimizer sorts the operands of sums / products by a key; equal shapes are ordered by a hash of the
/// operands' SYMBOL NUMBERS (rcchain). A symbol number is a pool slot (rcpool), so it moves when more symbols
/// are asked for earlier - e.g. by unused locals. The old lever tried pad sizes blindly (multiples of 8 up to 1024,
/// one compile each). This tool computes, from the compiler's own rules, which operand lists every pad size flips,
/// so only one compile per DISTINCT outcome is needed, and sizes off the old grid are found (0x1420fc250: 1,025).
///
///   rcnum ADDR [--src FILE] sets [--nmax 2048] [--max-sigs 6]      the distinct outcomes, smallest first
///   rcnum ADDR [--src FILE] try  [--nmax 2048] [--max-sigs 6] [--cap 24] [--out FILE]
///                                                                     compile one pad size per outcome, rows each
///   rcnum ADDR [--src FILE] at                                     where the pad block sits in the allocations
///
/// The pad block is the run of lines `int __kqN = 0; (void)__kqN;` (sortcheck's lever); without one, the block is
/// put at the last code line. Counts are TOTAL sizes of the block. The model is first order: it replays the recorded
/// allocations with the block resized; a flip can itself change later allocations, so every outcome is compiled.</summary>
public static partial class rcnum {
    const string DOC = """
        rcnum - how many dead locals put the operands of commutative operations in the game's order.

        Why: the optimizer sorts the operands of sums / products by a key; equal shapes are ordered by a hash of the
        operands' SYMBOL NUMBERS (rcchain). A symbol number is a pool slot (rcpool), so it moves when more symbols
        are asked for earlier - e.g. by unused locals. The old lever tried pad sizes blindly (multiples of 8 up to 1024,
        one compile each). This tool computes, from the compiler's own rules, which operand lists every pad size flips,
        so only one compile per DISTINCT outcome is needed, and sizes off the old grid are found (0x1420fc250: 1,025).

          rcnum ADDR [--src FILE] sets [--nmax 2048] [--max-sigs 6]      the distinct outcomes, smallest first
          rcnum ADDR [--src FILE] try  [--nmax 2048] [--max-sigs 6] [--cap 24] [--out FILE]
                                                                            compile one pad size per outcome, rows each
          rcnum ADDR [--src FILE] at                                     where the pad block sits in the allocations

        The pad block is the run of lines `int __kqN = 0; (void)__kqN;` (sortcheck's lever); without one, the block is
        put at the last code line. Counts are TOTAL sizes of the block. The model is first order: it replays the recorded
        allocations with the block resized; a flip can itself change later allocations, so every outcome is compiled.

        """;
    static readonly Rx PAD = re.compile(@"^(\s*)int __kq(\d+) = 0; \(void\)__kq\d+;\s*$");
    public const long MARKS = 4;
    public const string MARK = "__kq_mark%d";

    /// <summary>-> (first line index, count, indent) of the pad block, or None</summary>
    // rcnum.py:30
    public static (long at, long n, string ind)? pad_block(Lst<string> lines) {
        Lst<long> idx = new(enumerate(lines).Where(q => PAD.match(q.x) is not null).Select(q => q.i));
        if (!on(idx)) return null;
        if (idx != list(range(idx[0], idx[-1] + 1))) throw new ValueError("the pad block is not contiguous");
        return (idx[0], idx.Count, PAD.match(lines[idx[0]])!.g(1));
    }

    /// <summary>the source with a pad block of n locals (marks: followed by references to MARKS unused extern ints, whose
    /// class-7 allocations show where the block sits in the compiler's allocation order)</summary>
    // rcnum.py:40
    public static string with_pad(string src, long n, bool marks = false) {
        var L = src.SplitBy("\n");
        long i; string ind;
        if (pad_block(L) is var (at, k, ind_)) {
            (i, ind) = (at, ind_);
            L.DelCut(i, i + k);
        } else {
            var cl = rcbase.code_lines(L);
            if (!on(cl)) throw new ValueError("no code line for the pad block");
            i = cl[-1];
            ind = L[i].Cut(null, L[i].Length - L[i].LStrip().Length);
        }
        Lst<string> @new = new(range(n).Select(q => F("%sint __kq%d = 0; (void)__kq%d;", ind, q, q)));
        if (marks) @new.Add(ind + " ".Join(range(MARKS).Select(m => F("(void)%s;", F(MARK, m)))));
        L.SetCut(i, i, @new);
        string @out = "\n".Join(L);
        if (marks) @out = F("extern int %s;\n", ", ".Join(range(MARKS).Select(m => F(MARK, m)))) + @out;
        return @out;
    }

    /// <summary>event index of the first marker: the one run of MARKS consecutive class-7 allocations made by the reader</summary>
    // rcnum.py:65
    public static long mark_event(Lst<(string k, long cls, long num, long ph, long n)> ev) {
        Lst<(long, long)> runs = []; long i = 0;
        while (i < ev.Count) {
            if (ev[i].k == "A" && ev[i].cls == 7 && rcalloc.pname(ev[i].ph) == "ReadFunction") {
                long j = i;
                while (j < ev.Count && ev[j].k == "A" && ev[j].cls == 7) j += 1;
                if (j - i >= MARKS) runs.Add((i, j - i));
                i = j;
            } else i += 1;
        }
        if (runs.Count != 1) throw new ValueError(F("marker run not unique: %s", repr(runs.Cut(null, 5))));
        return runs[0].Item1 + runs[0].Item2 - MARKS;
    }

    // rcnum.py:84
    public partial class Model {
        public string addr, src; public Lst<string> flags; public long k0, at; public string? fn, name;
        public Lst<(string k, long cls, long num, long ph, long n)> ev; public rcpool.Layout L; public rcpool.Fast F;
        public Lst<rcchain.Rec> recs; public Lst<rcchain.Node> G; public Lst<long> mk0, roots, need, sids; public Dict<long, string> sig;

        // rcnum.py:85
        public Model(string addr, string? src = null, Lst<string>? flags = null, string? fn = null) {
            this.addr = "0x" + x(int64(addr, 16));
            string? dsrc = null; Lst<string>? dfl = null;
            try {
                (dsrc, dfl) = rcwhy.draft_of(this.addr);
            } catch (Exception e) when (e is not SystemExit) {
            }
            this.src = (on(src) ? src : dsrc)!;
            this.flags = (on(flags) ? flags : dfl)!;
            var pb = pad_block(this.src.SplitBy("\n"));
            k0 = pb is not null ? pb.Value.n : 0;
            string msrc = with_pad(this.src, k0, marks: true);
            if (fn is null)
                try {
                    fn = rcbase.target_name(this.addr, this.src);
                } catch (Exception e) when (e is not SystemExit) {
                    fn = null;
                }
            this.fn = fn;
            (name, ev, _) = rcalloc.records(msrc, this.flags, fn);
            if (!on(ev)) throw new ValueError(Fmt.F("no allocation record for %s", fn));
            at = mark_event(ev);
            L = new(ev);
            F = new(L);
            (_, recs, _) = rcchain.records(msrc, this.flags, name, false, "fact");
            (G, mk0, _) = rcchain.build(recs, "fact");
            roots = rcchain.movable(G, mk0);
            need = rcchain.closure(G, roots);
            sig = roots.ToDict(i => i, i => rcchain.rtext(recs[i], G[i]).SplitBy(": ", 1)[-1]);
            sids = symbols(need);
        }

        /// <summary>the symbol numbers in the operands of some records, sorted</summary>
        Lst<long> symbols(Lst<long> need) {
            Set<long> sids = [];
            foreach (long i in need)
                foreach (var o in recs[i].ops)
                    foreach (var q in (rcchain.Leaf?[])[o, o.@base, o.index])
                        if (q?.sid is long s) sids.Add(s);
            return sorted(sids);
        }

        /// <summary>signatures of the operand lists a block of TOTAL locals orders differently from the present block
        /// (extra: further inserts [(class, count)] at the block, e.g. (3, k) = k expression temps that stay)</summary>
        // rcnum.py:128
        public Set<string> flips(long total, IEnumerable<(long c, long k)>? extra = null) => moved(total, extra, need, roots, sids);

        Set<string> moved(long total, IEnumerable<(long c, long k)>? extra, Lst<long> need, Lst<long> roots, Lst<long> sids) {
            long d = total - k0;
            Lst<(long, long, long)> ins = d != 0 ? [(4, d, at)] : [];
            ins.Extend((extra ?? []).Where(q => q.k != 0).Select(q => (q.c, q.k, at)));
            if (!on(ins)) return [];
            var @new = F.numbers(ins, want: sids);
            var got = rcchain.whatif(G, mk0, need, roots, s => @new.Get(s, s));
            return set(got.Select(i => sig[i]));
        }

        /// <summary>a cheap test for some operand lists only -> f(total, extra) = the signatures among SIGS that flip</summary>
        // rcnum.py:139
        public Func<long, IEnumerable<(long c, long k)>?, Set<string>> subset(Set<string> sigs) {
            Lst<long> roots = new(this.roots.Where(i => sigs.Has(sig[i])));
            var need = rcchain.closure(G, roots);
            var sids = symbols(need);
            return (total, extra) => moved(total, extra, need, roots, sids);
        }

        /// <summary>-> [(signatures, [totals])] for every total 0..nmax, fewest signatures first</summary>
        // rcnum.py:161
        public Lst<(Set<string> s, Lst<long> ns)> outcomes(long nmax = 2048) {
            Dict<Set<string>, Lst<long>> by = new(() => []);
            foreach (long total in range(0, nmax + 1)) {
                if (total == k0) continue;
                by[flips(total)].Add(total);
            }
            return sorted(by.Items.Select(q => (s: q.k, ns: q.v)), key: kv => ((long)kv.s.Count, min(kv.ns.Select(t => abs(t - k0)))));
        }
    }

    // rcnum.py:171
    public static string ranges(IEnumerable<long> ns) {
        Lst<(long, long)> @out = []; long? a = null; long b = 0;
        foreach (long n in sorted(ns)) {
            if (a is null) a = b = n;
            else if (n == b + 1) b = n;
            else {
                @out.Add((a.Value, b));
                a = b = n;
            }
        }
        if (a is not null) @out.Add((a.Value, b));
        return " ".Join(@out.Select(q => q.Item1 == q.Item2 ? F("%d", q.Item1) : F("%d-%d", q.Item1, q.Item2)));
    }

    // rcnum.py:186
    public static void main(Lst<string> argv) {
        if (argv.Count < 1) {
            print(DOC);
            throw new SystemExit(2);
        }
        var a = argv;
        string addr = a[0];
        string? opt(string k) => a.Contains(k) ? a[a.Index(k) + 1] : null;
        string? src = a.Contains("--src") ? read(opt("--src")!) : null;
        long nmax = int64(opt("--nmax") ?? "2048"), maxs = int64(opt("--max-sigs") ?? "6"), cap = int64(opt("--cap") ?? "24");
        string cmd = next(a.Cut(1).Where(x => x is "sets" or "try" or "at"), "sets");
        var M = new Model(addr, src, fn: opt("--fn"));
        print(F("%s %s: pad block of %d at allocation event %d of %d; %d operand lists can move (%d symbols)",
            M.addr, (on(M.name) ? M.name! : "?").Cut(null, 50), M.k0, M.at, M.ev.Count, set(M.sig.Values).Count, M.sids.Count));
        if (cmd == "at") return;
        var @out = M.outcomes(nmax);
        print(F("%d distinct outcomes for block sizes 0..%d; with at most %d lists changed: %d",
            @out.Count, nmax, maxs, count(@out, q => 0 < q.s.Count && q.s.Count <= maxs)));
        var cands = new Lst<(Set<string> s, Lst<long> ns)>(@out.Where(q => 0 < q.s.Count && q.s.Count <= maxs));
        if (cmd == "sets") {
            foreach (var (s, ns) in cands.Cut(null, cap)) {
                print(F("  %d lists, sizes %s", s.Count, ranges(ns).Cut(null, 90)));
                foreach (string t in sorted(s).Cut(null, 6)) print("      " + t.Cut(null, 150));
            }
            return;
        }
        var (r0, _, _) = rcblock.compile_rows(M.addr, M.src, M.flags);
        long? @base = r0?.rows;
        print(F("present block: %s rows differ", @base));
        (long rows, long n) best = (@base ?? 1L << 30, M.k0);
        foreach (var (s, ns) in cands.Cut(null, cap)) {
            long n = min(ns, key: t => abs(t - M.k0));
            var (r, _, _) = rcblock.compile_rows(M.addr, with_pad(M.src, n), M.flags);
            long? got = r?.rows;
            print(F("  size %4d (%d lists; also %s): %s rows", n, s.Count, ranges(ns).Cut(null, 50), got));
            if (got is not null && got < best.rows) best = (got.Value, n);
            if (got == 0) break;
        }
        print(F("best: %d rows with a block of %d", best.rows, best.n));
        if (a.Contains("--out") && best.n != M.k0) {
            save(opt("--out")!, with_pad(M.src, best.n), crlf: false);
            print("written", opt("--out"));
        }
    }
}
