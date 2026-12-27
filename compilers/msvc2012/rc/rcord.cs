/// <summary>rcord: the scheduler's own record of a compile, laid beside the game's order.
///
/// capture(text, flags) -> functions by name, each with its final list [(tuple, opcode, kind)] and its blocks (nodes in the order in front of the scheduler)
/// firsts(record(addr, text, flags)) -> the first pick of every block that differs, with the scheduler's reason
/// CLI: rcord ADDR [k=v ..]</summary>
public static partial class rcord {
    public const long CC = 0xff;                              // a conditional jump

    /// <summary>a node of the scheduler's graph: t tuple, i position, st static priority, h height, ns successors, np predecessors, fl flags,
    /// succ = [(node, latency, kind)], mem = [(alias number, its shape and offset, type word, flags)] of the memory operands</summary>
    public sealed class Node {
        public long p, t, i, st, h, ns, np, sp, fl, u, fu, op;
        public Lst<(long to, long lat, long kind)> succ = [];
        public Lst<(long al, (long, long, long, long)? z, long ty, long f)> mem = [];
    }
    /// <summary>ready = [(node picked or 0, [(node, dynamic priority, second key)])] of every cycle</summary>
    public sealed class Block { public Lst<Node> nodes = []; public Lst<(long, Lst<(long, long, long)>)> ready = []; }
    public sealed class Fun { public Lst<(long p, long op, long kind)> list = []; public Lst<Block> blocks = []; }
    public sealed class Cap { public long rc; public string @out = ""; public Dict<string, Fun> funcs = new(); }
    /// <summary>a compile with its record; f None: no record</summary>
    public sealed class Rec { public rccmp.Res r = null!; public Fun? f; public Lst<rccmp.GI> O = [], G = []; }

    // rcord.py:24
    public static Cap capture(string text, Lst<string> flags, long timeout = 300, string? only = null) {
        var t = new rctrace.Tracer();
        var il = new rcil.IL(t);
        Dict<string, Fun> @out = new();

        string fname() => t.cstr(t.u32(t.u32(il.func()) + 4), 400);

        void graph(rctrace.Tracer t, rctrace.Ctx c) {
            try {
                string n = fname();
                if (on(only) && !n.Contains(only)) return;
                long g = c.ecx;
                long head = t.u32(g), tail = t.u32(g + 4);
                Lst<Node> B = []; long p = head, k = 0;
                while (p != 0 && k < 200) {
                    var b = t.mem(p, 0x44);
                    var x = new Node { p = p, t = b.U32(0x1c), st = b.U32(0x2c), np = b.U16(0x24), ns = b.U16(0x26), sp = b.U16(0x28), h = b.U16(0x38), i = b.U16(0x3a), fl = b.U8(0x40), u = b.U8(0x3c), fu = b.U16(0x3e) };
                    long e = b.U32(0xc);
                    while (e != 0 && x.succ.Count < 400) {
                        var y = t.mem(e, 0x18);
                        x.succ.Add((y.U32(0xc), y.U16(0x14), y.U8(0x16)));
                        e = y.U32(0);
                    }
                    x.op = x.t != 0 ? t.u32(x.t + 8) & 0xffff : 0;
                    if (x.t != 0 && (t.u8(x.t + 0xd) & 1) != 0) {
                        var two = t.mem(x.t + 0x30, 8);
                        foreach (long q0 in new[] { two.U32(0), two.U32(4) }) {
                            long q = q0, m = 0;
                            while (q != 0 && m < 40) {
                                var y = t.mem(q, 0x40);
                                if (y.U8(0xc) == 6) {
                                    long al = y.U32(0x28);
                                    long lo = t.u32(t.tls() + 0xec48);
                                    var z = al >= lo ? t.mem(t.u32(t.tls() + 0xec1c) + 16 * (al - lo), 16) : null;
                                    x.mem.Add((al, z is not null ? (z.U32(0), z.U32(4), z.U32(8), z.I32(12)) : null, y.U32(0x10), y.U32(0x1c)));
                                }
                                (q, m) = (y.U32(4), m + 1);
                            }
                        }
                    }
                    B.Add(x);
                    if (p == tail) break;
                    p = b.U32(0);
                    k += 1;
                }
                @out.SetDefault(n, () => new()).blocks.Add(new Block { nodes = B });
            } catch (MemoryError) { }
        }

        // the ready list of a cycle with the dynamic priorities, in the order the picks are tried
        void ready(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            try {
                string n = fname();
                if (!@out.Has(n) || !on(@out[n].blocks)) return;
                long p = t.u32(t.tls() + 0x11420); Lst<(long, long, long)> R = [];
                while (p != 0 && R.Count < 100) {
                    var b = t.mem(p, 0x44);
                    R.Add((p, b.U32(0x30), b.U32(0x34)));
                    p = b.U32(0x10);
                }
                @out[n].blocks[-1].ready.Add(((long)saved, R));
            } catch (MemoryError) { }
        }

        void done(rctrace.Tracer t, rctrace.Ctx c, Val saved) {
            try {
                string n = fname();
                if (!@out.Has(n)) return;
                long f = il.func();
                long p = t.u32(t.u32(t.u32(f + 8)) + 0x1c); Lst<(long, long, long)> L = [];
                while (p != 0 && L.Count < 100000) {
                    var b = t.mem(p, 0x10);
                    if ((b.U8(0xd) & 1) != 0) L.Add((p, b.U32(8) & 0xffff, b.U8(0xc)));
                    p = b.U32(4);
                }
                @out[n].list = L;
            } catch (MemoryError) { }
        }
        t.on("SchSchedGraph", graph);
        t.on("SchmdComputeDynamicPriority", enter: (t, c) => c.edx + 1, leave: ready);
        t.on(0x100bf7e0, enter: (t, c) => 1, leave: done);
        var r = t.run(text, list(flags), timeout: timeout);
        return new Cap { rc = r.Long("rc"), @out = r.StrOr("out", "")!, funcs = @out };
    }

    public static readonly Lst<string> R64 = "rax rcx rdx rbx rsi rdi rbp r8 r9 r10 r11 r12 r13 r14 r15".Words();
    /// <summary>name of a register or of a part of it -> the 64-bit register</summary>
    public static readonly Dict<string, string> FAM = families();
    static Dict<string, string> families() {
        var F = new Dict<string, string>();
        foreach (string r in R64) {
            if (r.Cut(1).IsDigit()) {
                foreach (string s in new[] { "", "d", "w", "b" }) F[r + s] = r;
            } else {
                string b = r.Cut(1);
                foreach (string s in new[] { r, "e" + b, b, b + "l", b.Cut(0, 1) + "l" }) F.SetDefault(s, r);
            }
        }
        return F;
    }

    static readonly Rx PLACE = re.compile(@"^[0-9a-f]+ "), STACK = re.compile(@"\[rsp[^\]]*\]|\[rbp [^\]]*\]"), XMM = re.compile(@"\bxmm\d+\b"), NAME = re.compile(@"\b[a-z][a-z0-9]*\b"),
        GLOBAL = re.compile(@"\[(?:0x14[0-9a-f]{7}|rip[^\]]*)\]");
    // rcord.py:126
    public static string txt(rccmp.GI x) => PLACE.sub("", x.Repr().Strip());

    /// <summary>an instruction without registers (stack offsets too)</summary>
    // rcord.py:130
    public static string form(string s) {
        s = STACK.sub("[S]", s);
        s = XMM.sub("x", s);
        s = NAME.sub(m => FAM.Has(m.g(0)) ? "r" : m.g(0), s);
        if (s.StartsWith('j') || s.StartsWith("call 0x")) s = s.Words()[0];
        return GLOBAL.sub("[G]", s);
    }

    /// <summary>ld load, st store, fl compare / test, mv register copy, k constant, lea, call, j, alu</summary>
    // rcord.py:140
    public static string cls(string s) {
        var (m, _, o) = s.Partition(" ");
        var a = o.SplitBy(", ");
        if (m is "cmp" or "test" or "comiss" or "ucomiss" or "comisd" or "ucomisd" or "bt") return "fl";
        if (m == "lea") return "lea";
        if (m == "call" || m.At(0) == 'j') return m == "call" ? m.Cut(0, 4) : "j";
        if (a[0].Contains('[')) return "st";
        if (o.Contains('[')) return "ld";
        if (m is "mov" or "movaps" or "movzx" or "movsxd" or "movsx" && a.Count == 2) return char.IsDigit(a[1].At(0)) ? "k" : "mv";
        return m.StartsWith("xor") && a.ToSet().Count == 1 ? "k" : "alu";
    }

    /// <summary>game instruction -> our instruction, inside runs between common jumps / calls: equal text first, then equal form</summary>
    // rcord.py:159
    public static Dict<long, long> pair(Lst<rccmp.GI> G, Lst<rccmp.GI> O) {
        Lst<string> g = new(G.Select(txt)), o = new(O.Select(txt));
        Dict<long, long> M = new(); Set<long> used = new();
        foreach (var f in new Func<string, string>[] { s => s, form }) {
            Dict<string, Lst<long>> P = new(() => []);
            foreach (var (j, s) in enumerate(o))
                if (!used.Has(j)) P[f(s)].Add(j);
            foreach (var (i, s) in enumerate(g)) {
                string q = f(s);
                if (M.Has(i) || !on(P.Get(q))) continue;
                // the occurrence with the nearest neighbours
                long prev = maxOr(M.Keys.Where(k => k < i), -1);
                long want = prev < 0 ? i : M[prev] + i - prev;
                long j = min(P[q], j => abs(j - want));
                M[i] = j;
                used.Add(j);
                P[q].Remove(j);
            }
        }
        return M;
    }

    public static readonly Dict<long, string> KIND = new([(0, "none")]);

    /// <summary>why the scheduler took b (ours) and not a (the game's) when `picked` were out</summary>
    // rcord.py:184
    public static (string, Lst<Val>) reason(Block B, Set<long> picked, long a, long b) {
        var N = B.nodes.ToDict(n => n.p, n => n);
        Node A = N[a], C = N[b];
        Lst<Val> block = [];
        foreach (var n in B.nodes)
            foreach (var e in n.succ)
                if (e.to == a && !picked.Has(n.p) && n.t != 0) block.Add(new Tup(n.p, e.lat, e.kind));
        if (on(block)) return ("waits", block);               // follow to the root: which unpicked predecessors of a hold it
        if (A.st == C.st) return ("tie", []);
        long x = A.st ^ C.st;
        string w = x >> 23 != 0 ? "B" : (x >> 15 & 0xff) != 0 ? "L" : (x >> 10 & 31) != 0 ? "nsucc" : (x >> 5 & 31) != 0 ? "height" : "low";
        return ((C.st > A.st ? "prio " : "late ") + w, [A.st, C.st]);
    }

    // rcord.py:208
    public static Rec? record(string addr, string text, Lst<string> flags, long? size = null) {
        long va = int64(addr, 16);
        size = on(size) ? size : rctruth.size_of(addr);
        var r = rcbatch.run([(0, text, va, size!.Value)], flags)[0];
        if (r.ok != true) return null;
        var c = capture(text, flags);
        var f = next(c.funcs.Items.Where(x => x.k.Contains("rt_fn")).Select(x => (Fun?)x.v), null);
        if (f is null) return new Rec { r = r };
        return new Rec { r = r, f = f, O = new(r.O!.Where(x => !txt(x).StartsWith("nop"))), G = new(r.G!.Where(x => !txt(x).StartsWith("nop"))) };
    }

    /// <summary>[(block, game instruction, our instruction, reason, detail, state)] the first differing pick of every block; or a text: the record does not fit</summary>
    // rcord.py:224
    public static (string?, Lst<(long n, Node a, Node b, string w, Lst<Val> d, bool whole)>) firsts(Rec R) {
        var f = R.f ?? throw new KeyError("'f'"); var (O, G) = (R.O, R.G);
        var L = f.list.Where(x => x.kind is not (0x17 or 0x18 or 0x16)).ToLst();
        if (L.Count != O.Count) return (F("count %d tuples %d instructions", L.Count, O.Count), []);
        var at = dict(enumerate(L).Select(q => (q.x.p, q.i)));
        var M = pair(G, O);
        var back = dict(M.Items.Select(q => (q.v, q.k)));
        Lst<(long, Node, Node, string, Lst<Val>, bool)> @out = [];
        foreach (var (n, B) in enumerate(f.blocks)) {
            var T = B.nodes.Where(x => at.Has(x.t)).ToLst();
            if (T.Count < 2) continue;
            var ours = sorted(T, x => at[x.t]);
            var have = ours.Where(x => back.Has(at[x.t])).ToLst();
            var game = sorted(have, x => back[at[x.t]]);
            foreach (var (k, (a, b)) in enumerate(zip(game, have)))
                if (!ReferenceEquals(a, b)) {
                    var pk = have.Cut(null, k).Select(x => x.p).ToSet() | ours.Where(x => !have.Contains(x)).Select(x => x.p).ToSet();
                    var (w, d) = reason(B, pk, a.p, b.p);
                    var N = T.ToDict(x => x.p, x => x);
                    if (w == "waits") d = new(d.Select(e => (Val)new Tup(N.Has((long)e[0]) ? txt(O[at[N[(long)e[0]].t]]) : "?", e[1], F("%02x", (long)e[2]))));
                    @out.Add((n, a, b, w, d, have.Count == T.Count));
                    break;
                }
        }
        return (null, @out);
    }

    // rcord.py:254
    public static void show(string addr, Obj opts) {
        string t = rcread.start(addr, opts);
        var fl = list(rcread.L0_flags(addr)[0]);
        var R = record(addr, t, fl);
        long i = t.Index("rt_fn(");
        print(t.Cut(t.RIndex("\n", 0, i) + 1));
        print("rows", rcread.dist((R ?? throw new TypeError("'NoneType' object is not subscriptable")).r));
        var (err, F) = firsts(R);
        if (err is not null) {
            print(err);
            return;
        }
        var f = R.f!; var (O, G) = (R.O, R.G);
        var L = f.list.Where(x => x.kind is not (0x17 or 0x18 or 0x16)).ToLst();
        var at = dict(enumerate(L).Select(q => (q.x.p, q.i)));
        var M = dict(pair(G, O).Items.Select(q => (q.v, q.k)));
        foreach (var (n, a, b, w, d, whole) in F) {
            var B = f.blocks[n];
            print("block", n, $"game picks <{txt(O[at[a.t]])}>", $"ours <{txt(O[at[b.t]])}>", w, d, whole ? "" : "(partial)");
            var N = dict(enumerate(B.nodes).Select(q => (q.x.p, q.i)));
            foreach (var x in B.nodes)
                if (at.Has(x.t)) {
                    long j = at[x.t];
                    print(Fmt.F("   %2d ours %3d game %4s  st %06x h %2d ns %d fl %x fu %d u %d  %-46s -> %s", x.i, j, M.TryGet(j, out long g) ? g : (long?)null, x.st, x.h, x.ns, x.fl, x.fu, x.u, txt(O[j]).Cut(null, 46),
                        " ".Join(x.succ.Where(e => N.Has(e.to)).Select(e => Fmt.F("%d:%d/%02x", N[e.to], e.lat, e.kind)))) +
                        "".Join(x.mem.Select(e => Fmt.F("  {%d %s %x%s}", e.al, e.z, e.ty, (e.f & 0x2000) != 0 ? " vol" : ""))));
                }
        }
    }

    public static void main(Lst<string> argv) => show(argv[0], new Obj(argv.Cut(1).Select(x => x.SplitBy("=", 1)).Select(x => (x[0], (Val)x[1]))));
}
