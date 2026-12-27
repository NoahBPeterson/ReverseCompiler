/// <summary>rcreg: why a text with the right instructions gets other registers than the game.
/// 
/// The real compiler runs the text under the recorder (rcncol); every emitted instruction is traced back to its tuple, every
/// register of the tuple to the allocator's lifetime, and the game's instruction at the same place tells which register that
/// lifetime has in the game.  The first lifetime in the allocator's own processing order (NColProcessCandidate) with another
/// register is the ROOT, the later ones are consequences.
/// 
///     study([(key, text, va, size)], flags) -> {key: report}     report = {"reg": True, "root": {...}, ...} or {"why": ..}
///     rcreg ADDR [k=v ..] [all]       first text of the lifter: the root and the lifetimes around it</summary>
public static partial class rcreg {
    public static readonly Lst<string> R64 = "rax rcx rdx rbx rsp rbp rsi rdi r8 r9 r10 r11 r12 r13 r14 r15".Words();
    public static readonly Dict<string, string> CANON = canon();
    public static readonly Rx TOK = re.compile(@"\b(?:" + "|".Join(sorted(CANON, k => (long)k.Length, reverse: true)) + @")\b|\[|\]");
    public static readonly Set<string> SAVED = new(["rbx", "rbp", "rsi", "rdi", "r12", "r13", "r14", "r15", .. range(6, 16).Select(i => $"xmm{i}")]);
    public static readonly Set<string> RO = new(["cmp", "test", "push", "comiss", "ucomiss", "comisd", "ucomisd", "bt", "jmp", "call"]);
    public static readonly Set<string> WO = new(["mov", "lea", "movzx", "movsx", "movsxd", "movss", "movsd", "movaps", "movups", "movd", "movq", "movdqa", "movdqu", "cvtsi2ss",
        "cvttss2si", "cvtss2sd", "cvtsd2ss", "cvtsi2sd", "cvttsd2si", "pop"]);
    public static readonly Dict<long, string> PNAME = new();
    static readonly Rx FNO = re.compile(@"@N(\d+)_@@"), RIP = re.compile(@"\[rip[^\]]*\]"), ADDR = re.compile(@"^\s*[0-9a-f]{4,} ");

    static Dict<string, string> canon() {
        var C = new Dict<string, string>();
        foreach (long n in range(16)) foreach (var t in new[] { rcil.R64, rcil.R32, rcil.R16, rcil.R8 }) C[t[n]] = rcil.R64[n];
        (C["ah"], C["ch"], C["dh"], C["bh"]) = ("rax", "rcx", "rdx", "rbx");
        foreach (long i in range(16)) C[$"xmm{i}"] = $"xmm{i}";
        return C;
    }

    /// <summary>a report of study.  With `reg` (only registers differ): the record of the allocator, A {lifetime: {(our register, game register): [instruction numbers]}}, both instruction
    /// lists, game {lifetime: {register in the game: how often}}, root and first: numbers in rec.order; else `why`.  rows: rows that differ.
    /// Filled by reason(): at, ro, rg: instruction, our register, the game's register of the root; y: the lifetime that has our register in the game and meets the root; ny: the nearest that
    /// does not meet it; z: the one that has the game's register in ours; free: free stretches of our register</summary>
    public sealed partial class Rep {
        public bool reg; public string? why; public long? rows, root, first;
        public rcncol.Rec? rec; public Dict<long, Dict<(string, string), Lst<long>>>? A; public rccmp.IL? G, O; public Dict<long, Dict<string, long>>? game;
        public long? at; public string? ro, rg; public rcncol.Life? y, ny, z; public Lst<(long lo, long hi)>? free;
    }

    /// <summary>canonical name of a physical register number of the compiler (sub registers map to the 64-bit one)</summary>
    // rcreg.py:36
    public static string pname(long i) {
        if (rcil.REGNAME.TryGet(i, out var n)) return CANON[n];
        return PNAME.TryGet(i, out var p) ? p : $"reg{i}";
    }

    /// <summary>[(register, inside brackets)] of an instruction text</summary>
    // rcreg.py:47
    public static Lst<(string, long)> toks(string text) {
        var @out = new Lst<(string, long)>(); long d = 0;
        foreach (var m in TOK.finditer(text.Partition(" ").Item3)) {
            string t = m.g();
            if (t == "[") d = 1;
            else if (t == "]") d = 0;
            else @out.Add((CANON[t], d));
        }
        return @out;
    }

    /// <summary>rcncol with the place of every register operand and the final offset of every tuple; functions named rt_fn only</summary>
    // rcreg.py:61
    public class Rec : rcncol.NCol {
        public readonly rcil.IL il;
        public readonly Dict<string, rcncol.Rec> by = new();

        // rcreg.py:64
        public Rec() {
            il = new rcil.IL(t);
            t.on("EncEmitFunc", leave: (t, c, s) => _emitted(t, c));
            t.on("NColMdGetRegOrder", enter: (t, c) => true, leave: (t, c, s) => _walk(t, c));
        }

        // rcreg.py:71
        public override rcncol.Try? _avail_in(rctrace.Tracer t, rctrace.Ctx c) {
            var r = base._avail_in(t, c);
            if (cur is not null && cur.order.Count > 0) cur.trying = (t.arg(c, 1), t.arg(c, 2));
            return r;
        }

        // rcreg.py:77
        public override void _avail_out(rctrace.Tracer t, rctrace.Ctx c, rcncol.Try? s) {
            base._avail_out(t, c, s);
            if (s is not null) {
                s.walk = cur!.walk;
                (cur.walk, cur.trying) = (null, null);
            }
        }

        /// <summary>the fixed order asked for: for every register its free stretch around the lifetime and the preference windows</summary>
        // rcreg.py:83
        public void _walk(rctrace.Tracer t, rctrace.Ctx c) {
            if (cur is null || cur.trying is null || on(cur.walk)) return;
            var (a, e) = cur.trying.Value;
            long tls = t.tls();
            long blk = t.u32(t.u32(tls + 0xf650) + 4 * a), av = t.u32(tls + 0xf65c), win = t.u32(tls + 0xf6a0);
            long pb = t.u32(tls + 0x113f4);
            var @out = new Lst<(long, Lst<(long, long)>, Lst<(long, long)>)>();
            foreach (long j in range(20)) {
                long r = t.u32(c.eax + 4 * j);
                if (r == 0) break;
                long S = pb + r * 100;
                long i4 = t.u32(S + 0x20);
                var free = new Lst<(long, long)>(); var seen = new Set<long>();
                long p = t.u32(av + 4 * (blk * 0x16c + i4));
                foreach (long _ in range(400)) {                          // the list of a register runs over the block borders
                    if (p == 0 || seen.Has(p)) break;
                    seen.Add(p);
                    var b = t.mem(p, 16);
                    long nx = b.U32(0), pv = b.U32(4), lo = b.U32(8), hi = b.U32(12);
                    if (lo > e) {
                        p = pv;
                        if (p != 0 && t.u32(p + 0xc) < a) break;
                        continue;
                    }
                    if (hi >= a) free.Add((lo, hi));
                    p = hi < e || free.Count == 0 ? nx : 0;
                }
                var W = new Lst<(long, long)>();
                p = t.u32(win + 4 * t.u32(t.u32(S + 0xc) + 0x20));
                foreach (long _ in range(200)) {
                    if (p == 0) break;
                    var b = t.mem(p, 16);
                    long nx = b.U32(0), lo = b.U32(8), hi = b.U32(12);
                    if (lo < e && hi > a) W.Add((lo, hi));
                    p = nx;
                }
                @out.Add((r, sorted(new Set<(long, long)>(free)), W));
            }
            cur.walk = @out;
        }

        // rcreg.py:125
        public string _name() => t.cstr(t.u32(t.u32(il.func()) + 4), 400);

        // rcreg.py:130
        public override void _liveness(rctrace.Tracer t, rctrace.Ctx c) {
            string nm = _name();
            cur = null;
            if (!nm.Contains("rt_fn")) return;
            base._liveness(t, c);
            cur!.name = nm;
            il.reset();
            by[nm] = cur;
        }

        // rcreg.py:140
        public override void _best(rctrace.Tracer t, rctrace.Ctx c) {
            if (cur is not null && cur.order.Count > 0) cur.order[-1].best = (cur.order[-1].best ?? 0) + 1;
        }

        // rcreg.py:144
        public override void _prio(rctrace.Tracer t, rctrace.Ctx c) {
            base._prio(t, c);
            if (cur is not null) cur.ops = _ops();                        // lifetimes and tuple numbers as the allocator sees them
        }

        /// <summary>{tuple pointer: ([(lifetime, physical register, name)] destinations, sources, opcode, line)}</summary>
        // rcreg.py:151
        public Dict<long, (Lst<(long lt, long ph, string? name)> D, Lst<(long lt, long ph, string? name)> S, long op, long line)> _ops() {
            var @out = new Dict<long, (Lst<(long, long, string?)>, Lst<(long, long, string?)>, long, long)>();
            var lt = cur!.lts ??= new();

            void leaf(rcil.Leaf o, Lst<(long, long, string?)> L) {
                if (o.k == 1) {
                    long s = o.sym!.Value;
                    if (!lt.Has(s)) {
                        long b = t.u32(s + 0xc);
                        if (b == 0) b = s;
                        lt[s] = (on(il.sym(s).phys) ? 0 : t.u32(b + 0x38), il.sym(s));
                    }
                    var (n, y) = lt[s];
                    L.Add((n, on(o.phys) ? o.phys!.Value : on(y.phys) ? y.id!.Value : 0, y.name));
                } else if (o.k is 5 or 6)
                    foreach (var k in new[] { o.@base, o.index })
                        if (on(k)) leaf(il.leaf(k!.Value), L);
            }
            foreach (var r in il.read())
                if ((r.fl & 1) != 0) {
                    Lst<(long, long, string?)> D = [], S = [];
                    foreach (var o in r.dst!) leaf(o, o.k == 1 ? D : S);
                    foreach (var o in r.src!) leaf(o, S);
                    @out[r.p!.Value] = (D, S, r.op, r.line!.Value);
                }
            return @out;
        }

        // rcreg.py:177
        public override void _done(rctrace.Tracer t, rctrace.Ctx c, Val s) {
            if (cur is not null)
                try {
                    cur.final = _ops();
                } catch (MemoryError) {
                    cur.final = null;
                }
            cur = null;
        }

        // rcreg.py:185
        public void _emitted(rctrace.Tracer t, rctrace.Ctx c) {
            rcncol.Rec? r;
            try {
                r = by.Get(_name());
            } catch (MemoryError) {
                return;
            }
            if (r is null) return;
            r.at = new(il.read().Where(x => (x.fl & 1) != 0 && 0 < x.sz && x.sz < 32).Select(x => (x.p!.Value, x.sz!.Value)));
        }
    }

    /// <summary>the texts of one compiler run (as rcbatch.objects makes it)</summary>
    // rcreg.py:195
    public static string joined(Lst<(Val, string, long, long)> items) {
        var head = new Lst<string>(); var seen = new Set<string>(); var P = new Lst<string>();
        foreach (var (_, x, va, _) in items) {
            var (h, b) = rcbatch.parts(rcobj.raised(x, va));
            foreach (string ln in h)
                if (!seen.Has(ln)) {
                    seen.Add(ln);
                    head.Add(ln);
                }
            P.Add(rcbatch._EXT.sub(m => b.Cut(m.end()).SplitBy("\n", 1)[0].Contains(';') ? "extern " : "", b));
        }
        return "\n".Join(head + new Lst<string>(enumerate(P).Select(q => $"namespace N{q.i}_ {{\n{q.x}\n}}"))) + "\n";
    }

    /// <summary>{key: allocator record} of texts that are known to compile</summary>
    // rcreg.py:209
    public static Dict<Val, rcncol.Rec> record(Lst<(Val, string, long, long)> items, Lst<string> flags) {
        var R = new Rec();
        var r = R.trace(joined(items), flags);
        var @out = new Dict<Val, rcncol.Rec>();
        if (r["rc"].Truth) return @out;
        foreach (var (nm, f) in R.by.Items) {
            var m = FNO.search(nm);
            if (m is not null) @out[items[int64(m[1]!)].Item1] = f;
        }
        return @out;
    }

    /// <summary>an instruction without its registers and without what the linker fills in</summary>
    // rcreg.py:223
    public static string plainkey(rccmp.GI x) {
        string t = body(x);
        if (t.At(0) == 'j' || t.StartsWith("call 0x")) return t.Words()[0];
        t = RIP.sub(m => "[rip]", t);
        return TOK.sub(m => m.g() is "[" or "]" ? m.g() : "R", t);
    }

    /// <summary>{our instruction number: the game's}, None when the instructions are not the same.  Order may differ inside a
    /// stretch without jumps, labels and calls (the scheduler)</summary>
    // rcreg.py:232
    public static Dict<long, long>? pairing(rccmp.IL G, rccmp.IL O) {
        if (G.Count != O.Count) return null;
        Lst<string> g = new(G.Select(plainkey)), o = new(O.Select(plainkey));
        var @out = new Dict<long, long>(); long i = 0, n = G.Count;
        while (i < n) {
            long j = i;
            while (j < n && !(g[j].At(0) == 'j' || g[j].StartsWith("call", "ret"))) j += 1;
            if (j < n && g[j] != o[j]) return null;
            Lst<long> A = new(range(i, j)), B = new(range(i, j));
            if (sorted(g.Cut(i, j)) != sorted(o.Cut(i, j))) return null;
            foreach (bool exact in new[] { true, false })                 // the same registers first, then the nearest place
                foreach (long q in B.Copy()) {
                    Lst<long> C = new(A.Where(k => g[k] == o[q] && (!exact || toks(body(G[k])) == toks(body(O[q])))));
                    if (C.Count > 0) {
                        long k = min(C, k => abs(k - q));
                        @out[q] = k;
                        A.Remove(k);
                        B.Remove(q);
                    }
                }
            if (j < n) @out[j] = j;
            i = j + 1;
        }
        return @out;
    }

    // rcreg.py:262
    public static string body(rccmp.GI x) => ADDR.sub(m => "", x.Repr());

    /// <summary>{lifetime: {(our register, game register): [instruction numbers]}}</summary>
    // rcreg.py:266
    public static Dict<long, Dict<(string, string), Lst<long>>> assign(rcncol.Rec rec, rccmp.IL G, rccmp.IL O) {
        var @out = new Dict<long, Dict<(string, string), Lst<long>>>();
        var fin = rec.final ?? new(); Lst<long> at = new((rec.at ?? []).Select(q => q.p));
        rec.fit = (at.Count, O.Count);
        rec.num = new();
        var M = pairing(G, O)!;
        foreach (var (i, o) in enumerate(O)) {
            var g = G[M[i]];
            if (i >= at.Count || !fin.Has(at[i])) continue;
            long p = at[i];
            rec.num[p] = i;
            var (D, S, _, _) = fin[p];
            var (a, b) = (toks(body(o)), toks(body(g)));
            if (a.Count != b.Count) continue;
            string mn = o.mn;
            foreach (var (j, ((r, m), (q, _))) in enumerate(zip(a, b))) {
                var L = m != 0 || j != 0 || RO.Has(mn) ? S : D + (WO.Has(mn) ? [] : S);
                foreach (var (lt, ph, _) in L)
                    if (lt != 0 && pname(ph) == r) @out.SetDefault(lt, () => new()).SetDefault((r, q), () => []).Add(i);
            }
        }
        return @out;
    }

    /// <summary>reports for texts with the flags of one compiler run</summary>
    // rcreg.py:292
    public static Dict<Val, Rep> study(Lst<(Val, string, long, long)> items, Lst<string> flags) {
        var X = rcbatch.run(items, flags);
        var @out = new Dict<Val, Rep>(); var todo = new Lst<(Val, string, long, long)>();
        foreach (var it in items) {
            var r = X.Get(it.Item1);
            if (r is null || r.ok != true) @out[it.Item1] = new Rep { why = "error" };
            else if (rcread.dist(r) == 0) @out[it.Item1] = new Rep { why = "exact" };
            else if (pairing(r.G!, r.O!) is null) @out[it.Item1] = new Rep { why = "other instructions", rows = rcread.dist(r) };
            else todo.Add(it);
        }
        if (todo.Count > 0) {
            var T = record(todo, flags);
            foreach (var it in todo) {
                var f = T.Get(it.Item1);
                var r = X[it.Item1];
                if (f is null || !on(f.final) || !on(f.at)) @out[it.Item1] = new Rep { why = "no record" };
                else {
                    var q = root(f, r.G!, r.O!);
                    @out[it.Item1] = q;
                    q.rows = rcread.dist(r);
                }
            }
        }
        return @out;
    }

    // rcreg.py:319
    public static Rep root(rcncol.Rec rec, rccmp.IL G, rccmp.IL O) {
        var A = assign(rec, G, O);
        var @out = new Rep { reg = true, rec = rec, A = A, G = G, O = O, root = null };
        var game = new Dict<long, Dict<string, long>>();
        foreach (var (lt, V) in A.Items) {
            var n = new Dict<string, long>();
            foreach (var ((r, q), I) in V.Items) n[q] = n.Get(q, 0) + I.Count;
            game[lt] = n;
        }
        @out.game = game;
        foreach (var (k, d) in enumerate(rec.order)) {
            var V = A.Get(d.idx);
            if (!on(V)) continue;
            var got = new Set<string>(d.tries.Select(x => pname(x.reg)));
            Lst<(string r, string q)> bad = new(V.Where(z => z.Item1 != z.Item2));
            if (bad.Count > 0 && @out.root is null) {
                @out.first ??= k;
                if (any(bad, z => got.Has(z.r))) {                        // a register the allocator gave, not one a later step put in
                    @out.root = k;
                    break;
                }
            }
        }
        return @out;
    }

    // rcreg.py:343
    public static void show(Rep rep, bool every = false) {
        if (!rep.reg) {
            print(rep.rows is long n ? new Obj([("why", rep.why), ("rows", n)]) : new Obj([("why", rep.why)]));
            return;
        }
        var (rec, A) = (rep.rec!, rep.A!);
        foreach (var (k, d) in enumerate(rec.order)) {
            var V = A.Get(d.idx) ?? new();
            string mark = k == rep.root ? "ROOT" : any(V, z => z.Item1 != z.Item2) ? " diff" : "";
            if (!every && rep.root is not null && k > rep.root + 12 && mark == "") continue;
            var s = d.sym!;
            var tb = dict(rec.tuples!.Select(r => (r.i, r.blk)));
            print(F("#%-3d lt%-3d %-8s sz%d %s prio %-5d [%d..%d] b%d..%d %s ap %s%s ours>game %s  %s",
                k, d.idx, on(s.name) ? s.name : $"t{s.id}", s.size, tb[d.start] == tb[d.end] ? "one" : "many", d.prio, d.start,
                d.end, tb[d.start], tb[d.end], d.ranges.Count > 1 ? d.ranges : "", d.apps.Cut(0, 12),
                d.partner is long pa ? " partner " + pname(pa) : "",
                " ".Join(V.Items.Select(z => $"{z.k.Item1}>{z.k.Item2}@{",".Join(z.v.Cut(0, 4).Select(i => str(i)))}")), mark));
            if (mark != "")
                foreach (var x in d.tries) {
                    print(F("        [%d..%d] offered %s -> %s%s", x.start, x.end, new Lst<string>(x.pref.Select(pname)), pname(x.reg),
                        x.full != 0 ? "" : " (partial)"));
                    if (on(x.walk))
                        print("          walk", "; ".Join(x.walk!.Cut(0, 9).Select(z => pname(z.reg) + repr(z.free) + (z.win.Count > 0 ? " win" + repr(z.win) : ""))));
                }
        }
    }

    // rcreg.py:369
    public static bool meet(Lst<(long, long)> A, Lst<(long, long)> B) {
        foreach (var (a, b) in A) foreach (var (c, d) in B) if (a < d && c < b) return true;
        return false;
    }

    /// <summary>tuples between two lifetimes that do not meet</summary>
    // rcreg.py:373
    public static long near(Lst<(long, long)> A, Lst<(long, long)> B) => min(A.SelectMany(p => B.Select(q => max(q.Item1 - p.Item2, p.Item1 - q.Item2))));

    public static readonly Rx PAIR = re.compile(@"\[(r\w+) \+ (r\w+)(?=[ \]])");

    // rcreg.py:381
    public static string sameaddr(string t) => PAIR.sub(m => "[" + " + ".Join(sorted(m.groups()).Select(g => g!)), t);

    /// <summary>(class, details) of the root</summary>
    // rcreg.py:385
    public static (string, string) reason(Rep rep) {
        var (G, O) = (rep.G!, rep.O!);
        if (rep.root is not null) {
            var M = pairing(G, O)!;
            if (all(enumerate(O).Where(q => q.x.mn.At(0) != 'j' && q.x.mn != "call"), q => sameaddr(body(q.x)) == sameaddr(body(G[M[q.i]]))))
                return ("address operands swapped", "");                  // [a+b] and [b+a]: no decision of the allocator
        }
        if (rep.root is null) {
            var M = pairing(G, O)!;
            if (rep.first is not null) return ("changed after the allocator", "");
            return (any(M.Items, q => q.k != q.v) ? "order of instructions only" : "no register seen", "");
        }
        long k = rep.root.Value;
        var (rec, A, game) = (rep.rec!, rep.A!, rep.game!);
        var d = rec.order[k];
        var got = new Set<string>(d.tries.Select(x => pname(x.reg)));
        var bad = sorted(A[d.idx].Items.Where(z => z.k.Item1 != z.k.Item2 && got.Has(z.k.Item1)).Select(z => (z.v[0], z.k.Item1, z.k.Item2)));
        var (at, ro, rg) = bad[0];
        (rep.ro, rep.rg, rep.at) = (ro, rg, at);
        var tb = dict(rec.tuples!.Select(r => (r.i, r.blk)));
        bool one(rcncol.Life q) => tb[q.start] == tb[q.end];
        if (any(d.tries, q => q.full == 0) || d.tries.Count > 1) return ("split", $"{ro}>{rg}");
        if (d.tries.Count == 0) return ("no try", "");
        var x = d.tries[-1];
        if (x.reg == 0 || pname(x.reg) != ro) return ("other register recorded", $"{pname(x.reg)} {ro}");
        Lst<string> off = new(x.pref.Select(pname));
        string most(rcncol.Life q) => game.TryGet(q.idx, out var n) ? max(n.Items, v => v.v).k : "";
        Lst<rcncol.Life> late = new(rec.order.Cut(k + 1).Where(q => most(q) == ro));
        Lst<rcncol.Life> Y = new(late.Where(q => meet(q.ranges, d.ranges)));
        bool fl = ro.StartsWith("xmm");
        string t = fl ? "f " : SAVED.Has(ro) && SAVED.Has(rg) ? "s " : "";
        if (Y.Count > 0) {
            var y = Y[0]; string w, c;
            rep.y = y;
            if (one(y) && one(d)) {
                w = y.prio == d.prio ? "tie" : F("one block, priority %+d", y.prio - d.prio);
                c = y.prio == d.prio ? "order tie" : "order one-block";
            } else {
                w = $"{(one(d) ? "one" : "many")}/{(one(y) ? "one" : "many")} prio {d.prio} {y.prio}";
                c = !one(d) && !one(y) ? "order many" : "order mixed";
            }
            if (off.Contains(ro)) c += " (ours partner)";
            if (off.Contains(rg)) c += " (game partner)";
            return (t + c, $"{ro}>{rg} {w} y={(on(y.sym!.name) ? y.sym.name : $"t{y.sym.id}")}");
        }
        if (off.Contains(rg)) return (t + "partner blocked in ours", $"{ro}>{rg}");
        long a = d.ranges[0].a, e = d.ranges[-1].e;
        var W = new Dict<string, (long n, Lst<(long lo, long hi)> F, Lst<(long lo, long hi)> w)>();
        foreach (var (n, (r, fr, w)) in enumerate(x.walk ?? [])) W[pname(r)] = (n, fr, w);
        Lst<rcncol.Life> N = new(late.Where(q => near(q.ranges, d.ranges) <= 12));
        var ny = N.Count > 0 ? min(N, q => near(q.ranges, d.ranges)) : null;
        rep.ny = ny;
        if (off.Contains(ro)) return (t + "ours partner", $"{ro}>{rg}{(ny is not null ? $" later {near(ny.ranges, d.ranges)}" : "")}");
        if (W.Has(rg) && W.Has(ro)) {
            var (n, fr, w) = W[rg];
            bool cov = all(d.ranges, r => any(fr, f => f.lo <= r.a && f.hi >= r.e));
            if (cov && w.Count > 0) return (t + "window in ours", $"{ro}>{rg}");
            if (cov && a - min(fr.Where(f => f.hi >= a).Select(f => f.lo)) < 1 && n < W[ro].n) return (t + "gap in ours", $"{ro}>{rg}");
            if (n > W[ro].n && !(SAVED.Has(rg) && !SAVED.Has(ro))) {
                Lst<(long lo, long hi)> free = new(W[ro].F.Where(f => f.lo <= a && f.hi >= e));
                rep.free = free;
                return (t + "ours free, busy in game", $"{ro}>{rg} {repr(new Lst<(long, long)>(free.Select(f => (a - f.lo, f.hi - e))))}{(ny is not null ? $" y {near(ny.ranges, d.ranges)}" : "")}");
            }
            if (!cov) {
                Lst<rcncol.Life> Z = new(rec.order.Cut(0, k).Where(q => most(q) == rg && meet(q.ranges, d.ranges)));
                rep.z = Z.Count > 0 ? Z[0] : null;
                return (t + "busy in ours", $"{ro}>{rg} by {(Z.Count > 0 ? on(Z[0].sym!.name) ? Z[0].sym!.name : $"t{Z[0].sym!.id}" : "a fixed register")}");
            }
            return (t + "free in both", $"{ro}>{rg} {repr(fr)}");
        }
        return (t + "not in the walk", $"{ro}>{rg}");
    }

    /// <summary>numbers of our instructions that the root decision is about -> (first ring, second ring)
    /// 
    /// First ring: the root lifetime and the one that holds its register in the game's text (the later one of the two decisions).
    /// Second ring: what lies in front when the tuple numbers decide (preference window, gap).</summary>
    // rcreg.py:461
    public static (Set<long>, Set<long>)? roots(Rep rep) {
        if (!rep.reg || rep.root is null) return null;
        string c;
        try {
            c = reason(rep).Item1;
        } catch (Exception) {
            return null;
        }
        var A = rep.A!;
        Set<long> at(rcncol.Life? e) => e is null || !A.TryGet(e.idx, out var V) ? new() : new(V.Values.SelectMany(I => I));
        var d = rep.rec!.order[rep.root.Value];
        var one = at(d) | at(rep.y) | at(rep.z);
        if (one.Count == 0) one = new([rep.at ?? 0]);
        var two = at(rep.ny);
        if (c.Contains("window") || c.Contains("gap") || c.Contains("free") || c.Contains("partner"))
            two.Update(range(max(0, min(one) - 16), min(one)));
        return (one, two - one);
    }

    /// <summary>lines of the text behind the root of a pure register difference -> (first ring, second ring), None: other differences</summary>
    // rcreg.py:484
    public static Lst<Set<long>>? lines(string text, long va, long size, Lst<string> flags) {
        Rep rep;
        try {
            rep = study([(0, text, va, size)], new(flags))[0];
        } catch (Exception) {
            return null;
        }
        if (roots(rep) is not var (one, two)) return null;
        var O = rep.O!;
        return new(new[] { one, two }.Select(r => new Set<long>(r.Where(i => i < O.Count && on(O[i].line)).Select(i => O[i].line!.Value))));
    }

    // rcreg.py:497
    public static void main(Lst<string> argv) {
        string a = argv[0];
        var o = new Obj(argv.Cut(1).Where(x => x.Contains('=')).Select(x => x.SplitBy("=", 1)).Select(x => (x[0], (Val)x[1])));
        string t = rcread.start(a, o);
        long? size = rctruth.size_of(a);
        long i = t.Index("rt_fn(");
        print(t.Cut(t.RIndex("\n", 0, i) + 1));
        var rep = study([(0, t, int64(a, 16), size!.Value)], new(rcread.L0_flags(a)[0]))[0];
        if (rep.reg) {
            var nu = new Dict<long, long>();
            var rec = rep.rec!;
            foreach (var r in rec.tuples!)
                if (rec.num!.TryGet(r.p, out long n)) nu.SetDefault(n, r.i);
            foreach (var (k, (g, q)) in enumerate(zip(rep.G!, rep.O!)))
                print(F("%3d t%-4s %-44s %s", k, nu.TryGet(k, out long n) ? str(n) : "", body(q), body(g) == body(q) ? "" : body(g)));
            print("reason", reason(rep));
        }
        show(rep, argv.Contains("all"));
    }
}
