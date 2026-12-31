using System; using System.Linq; using System.Collections.Generic; using U = System.UInt128;

/// <summary>rcrun: which instruction of the machine code calculates what an instruction of ours calculates, and in which register does it keep each value?  Both codes run on the same made-up inputs; instructions that saw the same values in all runs belong together, wherever they stand and
/// whichever registers they use.  So the wish for the register allocator (NColor 10066390) does not hang on two listings lying side by side: [a + b] against [b + a] or two loads the other way round give the right register for every value</summary>
public static partial class rcrun {
    /// <summary>one instruction in all runs: what it did, and for every register it names the values before and behind it</summary>
    sealed class Seen { public string mn = ""; public ulong key; public int n, seed; public bool jump; public ulong cond; public string[] regs = []; public ulong[] was = [], then = []; public int fresh = -1; /* registers that are only the address of an operand in memory: its value counts, not where it lies */ public int[] only = []; /* the place in the frame it reads or writes, the one it takes the address of */ public ulong at, takes; /* a register of the caller is put away or brought back */ public bool saves; }
    static readonly Dictionary<string, string> SHORTREG = named();
    static Dictionary<string, string> named() { var D = new Dictionary<string, string>(); for (int i = 0; i < 16; i++) { D[N64[i]] = "r" + i; D["xmm" + i] = "x" + i; } return D; }
    /// <summary>a jump that went one way so many times in a row goes the other way once: a loop over a made-up count would take all the steps</summary>
    static readonly int LONG = (int)int64(env("RC_RUNLONG") ?? "40");
    const int RUNS = 400, TURN = 20; static readonly int PER = (int)int64(env("RC_RUNPER") ?? "16");
    /// <summary>which runs are made: the made-up input and the conditional jumps that go the other way than they would (address in the program, the how manieth time it is met in the run; at a jump through a table also which way, above bit TURN).  Runs come in waves; behind each one stands what the jumps had seen until then, so that the
    /// other code can tell which of its jumps are meant: a jump more or less in it does not shift the others</summary>
    sealed class Plan { public readonly List<(int seed, (ulong at, int time)[] turned)> runs = []; public readonly List<(int upto, List<(ulong at, ulong full, ulong tag)> jumps)> waves = []; }
    static List<(ulong at, ulong full, ulong tag)> jumpsof(Dictionary<ulong, Seen> S) => [.. S.Where(q => q.Value.jump).OrderBy(q => q.Key).Select(q => (q.Key, unchecked(q.Value.key * 31 + q.Value.cond), q.Value.key))];
    /// <summary>their jump -> ours: the same runs and the same numbers compared, then the same runs alone; several of one kind in the order they stand in</summary>
    static Dictionary<ulong, ulong> meant(List<(ulong at, ulong full, ulong tag)> theirs, List<(ulong at, ulong full, ulong tag)> ours) {
        var D = new Dictionary<ulong, ulong>(); var free = ours.ToList(); foreach (bool full in new[] { true, false }) { ulong key((ulong at, ulong full, ulong tag) q) => full ? q.full : q.tag; var G = free.GroupBy(key).ToDictionary(g => g.Key, g => new Queue<(ulong at, ulong full, ulong tag)>(g)); foreach (var t in theirs) if (!D.ContainsKey(t.at) && G.TryGetValue(key(t), out var F) && F.TryDequeue(out var o)) { D[t.at] = o.at; free.Remove(o); } } return D;
    }
    /// <summary>an instruction where it stands, with all that is the same every time it is run</summary>
    sealed class Site {
        public Step i; public bool jump; public ulong to; public Seen? q; public Func<Mach, ulong>[] read = []; public Func<Mach, ulong>? twice; public int again = -1; public bool call; public (bool x, int k)? from, into; public ulong last; public int run, time, row; public bool way; public ulong[]? ways;
        internal static bool entry(Mach m, (bool x, int k)? o) => o is { } e && (e.x ? e.k >= 6 && m.x[e.k] == Mach.KEPTX + (U)e.k : e.k >= 0 && m.r[e.k] == 0xdead0000 + (ulong)e.k);
    }
    static ulong plain(ulong v) => frame(v) ? 0xf7a3eUL : v;
    /// <summary>how the value of one entry of Seen.regs is read (`#` a number, `$` an operand in memory, `@` a place in the frame, `>` the target of an instruction that also reads the register)</summary>
    static Func<Mach, ulong> reader(rcfn.Ins I, ulong next, Seen q, string r) {
        if (r[0] == '#') { ulong v = ulong.Parse(r[1..]); return _ => v; }
        if (r[0] == '$') { var z = place(I.ops[int.Parse(r[1..])], next); if (z.n <= 8) return m => plain(z.g(m)); return m => { var zv = z.gx(m); return (ulong)(zv & LOW) ^ mix((ulong)(zv >> 64)); }; }
        bool target = r[0] == '>', source = !target && q.fresh >= 0 && q.regs[q.fresh][0] == '>' && q.regs[q.fresh].AsSpan(1).SequenceEqual(r); if (target) r = r[1..];
        if (r[0] == '@') { int c = r.IndexOf(':'); ulong sa = Convert.ToUInt64(r[1..c], 16); int sw = int.Parse(r[(c + 1)..]); return sw > 8 ? m => m.rd(sa, 8) ^ mix(m.rd(sa + 8, 8)) : m => plain(m.rd(sa, sw)); }
        int w = I.mn == "lea" ? (int)(I.ops[0].w / 8) : 8; foreach (var o in target ? I.ops.Take(1) : source ? I.ops.Skip(1) : I.ops) if (o.k == "r" && o.reg == r) w = (int)(o.w / 8);
        if (r[0] == 'x') { int x = int.Parse(r[3..]); if (I.mn.EndsWith("sd")) return m => (ulong)(m.x[x] & LOW); if (I.mn.EndsWith("ss")) return m => (ulong)(m.x[x] & (U)0xffffffff); return m => { var v = m.x[x]; return (ulong)(v & LOW) ^ mix((ulong)(v >> 64)); }; }
        int j = Array.IndexOf(N64, r); ulong k = mask(Math.Min(w, 8)); return m => { ulong v = m.r[j]; return frame(v) ? 0xf7a3eUL : v & k; };
    }
    /// <summary>where a jump through a table can go (`mov r,[image + i*4 + table]; add r,image; jmp r`), entry by entry; empty: no such jump.  Nothing made up would hit the few numbers the table has, so the ways are taken one by one like the two ways of a condition.  A way is an entry, not a place: which entries share a place differs between two texts of one switch (a joined exit), the entry is the case itself</summary>
    static ulong[] waysof(Code code, ulong pc, rcfn.Ins jump, Site?[] A, Mach m) {
        if (jump is not { mn: "jmp" } || jump.ops.Count != 1 || jump.ops[0].k != "r" || !TABLES) return []; string to = jump.ops[0].reg!; int seen = 0;
        for (long o = (long)(pc - code.at) - 1; o >= 0 && o > (long)(pc - code.at) - 64 && seen < 6; o--) {
            if (A[o]?.i.ins is not { } i) continue; seen++; if (i.mn != "mov" || i.ops.Count != 2 || i.ops[1].k != "m" || i.ops[1].index is null || i.ops[1].scale != 4 || i.ops[1].w != 32 || i.ops[1].@base is null) continue; if (i.ops[0].reg != to && i.ops[1].@base != to) continue;
            const ulong IMAGE = 0x140000000; ulong at = unchecked(IMAGE + (ulong)i.ops[1].disp); if (!code.inside(at)) return []; var L = new List<ulong>(); for (int k = 0; k < 1024 && code.inside(at + (ulong)k * 4 + 3); k++) { ulong t = unchecked(IMAGE + (ulong)(long)(int)m.rd(at + (ulong)k * 4, 4)); if (!code.inside(t) || t >= at) break; L.Add(t); } return L.Distinct().Count() > 1 ? [.. L] : [];
        }
        return [];
    }
    /// <summary>which variable outside the function is written belongs to the calculation</summary>
    static readonly bool GLOBALS = env("RC_RUNGLOBALS") != "0";
    static readonly bool TABLES = env("RC_RUNTABLES") != "0";
    /// <summary>runs the code after a plan.  grow: the plan is made here, until every jump has gone both ways as far as that can be had: so also what no made-up input reaches is run, in the same impossible state in both codes</summary>
    static Dictionary<ulong, Seen> watch(Code code, Part[] own, Dictionary<ulong, string[]> protos, Plan plan, bool grow, Dictionary<ulong, HashSet<ulong>> flow, bool over = false) {
        var S = new Dictionary<ulong, Seen>(); static ulong add(ulong h, ulong v) { unchecked { return mix(h ^ mix(v + 0x9e3779b97f4a7c15)) * 31 + 7; } } var A = new Site?[code.size];
        ulong kept(rcfn.Op o, Mach m) { if (!SLOTS || o.@base is not ("rsp" or "rbp") || o.index is not null || o.seg is not null) return 0; ulong v = unchecked((ulong)o.disp + m.r[o.@base == "rsp" ? 4 : 5]); if (!frame(v) || v >= ENTRY) return 0; foreach (var (reg, d) in code.leas()) { ulong s = unchecked(m.r[reg] + (ulong)d); if (s <= v && v - s < 128) return 0; } return v; }
        Site site(ulong pc) { var i = code.get(pc); var w = new Site { i = i }; if (i.ins is { } I && I.mn[0] == 'j' && I.mn != "jmp" && I.ops.Count == 1 && I.ops[0].k == "i" && code.inside((ulong)I.ops[0].val)) { w.jump = true; w.to = (ulong)I.ops[0].val; } return w; }
        // the first time an instruction is run: what it names, and how that is read
        Seen fresh(Site w, ulong pc, Mach m) {
            var I = w.i.ins!; var L = new List<string>(); foreach (var o in I.ops) { if (o.k == "r") L.Add(o.reg!); else if (o.k == "m") { if (kept(o, m) is var sl and not 0 && I.mn != "lea") { L.Add("@" + sl.ToString("x") + ":" + (o.w / 8)); continue; } if (folded(I, o)) L.Add("$" + I.ops.IndexOf(o)); if (o.@base is { } b && b != "rip") L.Add(b); if (o.index is { } x) L.Add(x); if (GLOBALS && o.@base == "rip" && o == I.ops[0] && I.mn != "lea" && I.mn[0] != 'j' && I.mn != "call" && o.target is { } gt) L.Add("#" + (ulong)gt); } } bool zero = I.mn == "test" && I.ops.Count == 2 && I.ops[0].k == "r" && I.ops[1].k == "r" && I.ops[0].reg == I.ops[1].reg; if (CONSTS && zero) L.Add("#0"); if (CONSTS && I.mn[0] != 'j' && I.mn != "call" && alike(I.mn) != "add") foreach (var o in I.ops.Skip(1)) if (o.k == "i") L.Add("#" + (unchecked((ulong)o.val) & mask((int)Math.Min(I.ops[0].w / 8, 8))));
            var q = S[pc] = new() { mn = CONSTS && zero ? "cmp" : setting(I) ? "mov" : I.mn, regs = [.. L.Where(x => x[0] is '@' or '#' or '$' || SHORTREG.ContainsKey(x)).Distinct()] }; q.was = new ulong[q.regs.Length]; if (remade(I) is { } od && Array.IndexOf(q.regs, od) >= 0) { q.regs = [.. q.regs, ">" + od]; q.fresh = q.regs.Length - 1; q.was = new ulong[q.regs.Length]; } q.then = new ulong[q.regs.Length]; if (made(I) is { } d) q.fresh = Array.IndexOf(q.regs, d); if (I.ops.FirstOrDefault(o => o.k == "m") is { } fo && folded(I, fo)) q.only = [.. q.regs.Select((x, k) => (x, k)).Where(z => (z.x == fo.@base || z.x == fo.index) && !I.ops.Any(o => o.k == "r" && o.reg == z.x)).Select(z => z.k)];
            foreach (var o in I.ops) if (o.k == "m" && o.@base is { } mb && mb != "rip" && o.seg is null) { ulong v = unchecked((ulong)o.disp + m.r[Array.IndexOf(N64, mb)] + (o.index is { } mx && Array.IndexOf(N64, mx) is var xi and >= 0 ? m.r[xi] * (ulong)o.scale : 0)); if (frame(v)) { if (I.mn == "lea") q.takes = v; else q.at = v; } }
            w.q = q; w.call = I.mn == "call"; w.read = [.. q.regs.Select(r => reader(I, w.i.next, q, r))]; if (q.fresh >= 0 && q.regs[q.fresh][0] == '>') { string t = q.regs[q.fresh][1..]; w.twice = reader(I, w.i.next, q, t); w.again = Array.IndexOf(q.regs, t); }
            if (I.mn.StartsWith("mov") && I.ops.Count == 2 && q.at != 0) { static (bool, int)? reg(rcfn.Op o) => o.k != "r" ? null : o.reg![0] == 'x' ? (true, int.Parse(o.reg[3..])) : (false, Array.IndexOf(N64, o.reg)); w.from = reg(I.ops[1]); w.into = reg(I.ops[0]); } return q;
        }
        var far = new Dictionary<(ulong, int), int>(); var gone = new HashSet<(ulong, int)>(); var open = new Dictionary<(ulong, int), (int seed, (ulong, int)[] turned)>(); var R = plan.runs; if (grow) for (int k = 0; k < 24; k++) R.Add((k, [])); int wave = 0; Dictionary<ulong, ulong>? ours = null; var held = new ulong[16];
        for (int s = 0; s < R.Count; s++) {
            var (seed, turned) = R[s]; var turn = new HashSet<(ulong, int)>(turned.Select(q => (grow ? q.at : ours!.GetValueOrDefault(q.at), q.time))); int jumps = 0; var m = new Mach(own, (ulong)seed, protos) { over = over, code = code }; m.start(code); ulong pc = code.at, tag = (ulong)(s + 1) * 0x51ed270b; Site? was = null; ulong wasat = 0; int n = 0; try {
                while (n++ < SHORT) {
                    ulong off = unchecked(pc - code.at); if (off >= (ulong)A.Length) code.get(pc); var w = A[off] ??= site(pc); if (was is not null && was.last != pc) { was.last = pc; if (!flow.TryGetValue(wasat, out var F)) flow[wasat] = F = []; F.Add(pc); } was = w; wasat = pc; if (w.i.ins is not { } I) { ulong u = w.i.f(m); pc = u == 0 ? w.i.next : u; continue; }
                    if (w.jump) {
                        int time = w.run == s + 1 ? w.time : 0; w.run = s + 1; w.time = time + 1; bool yes = w.i.f(m) != 0, went = yes != (turn.Count > 0 && turn.Contains((pc, time))); if (time == 0 || w.way != went) (w.way, w.row) = (went, 1); else if (w.row >= LONG) { went = !went; (w.way, w.row) = (went, 1); } else w.row++;
                        if (grow) { int g1 = went ? 1 : 0, g0 = 1 - g1; gone.Add((pc, g1)); open.Remove((pc, g1)); if (!gone.Contains((pc, g0)) && (!far.TryGetValue((pc, g0), out int f0) || jumps < f0)) { far[(pc, g0)] = jumps; open[(pc, g0)] = (seed, [.. turned, (pc, time)]); } } jumps++;
                        var j = w.q ??= S[pc] = new() { mn = I.mn, jump = true }; j.key = add(j.key, tag); if (j.n++ < 4 * KEPT) j.cond = add(j.cond, m.fk == 1 ? unchecked(mix(m.fa) + mix(m.fb)) : m.fk == 0 ? 1UL : mix(m.fr)); pc = went ? w.to : w.i.next; continue;
                    }
                    if (I.mn == "jmp" && (w.ways ??= waysof(code, pc, I, A, m)) is { Length: > 1 } W) {
                        int time = w.run == s + 1 ? w.time : 0; w.run = s + 1; w.time = time + 1; ulong v = m.r[Array.IndexOf(N64, I.ops[0].reg)]; int way = Math.Max(0, Array.IndexOf(W, v)); foreach (var (ta, tt) in turn) if (ta == pc && tt >> TURN > 0 && (tt & (1 << TURN) - 1) == time && (tt >> TURN) - 1 < W.Length) way = (tt >> TURN) - 1;
                        if (grow) { gone.Add((pc, 2 + way)); open.Remove((pc, 2 + way)); for (int k = 0; k < W.Length; k++) if (k != way && Array.IndexOf(W, W[k]) == k && !gone.Contains((pc, 2 + k)) && (!far.TryGetValue((pc, 2 + k), out int f0) || jumps < f0)) { far[(pc, 2 + k)] = jumps; open[(pc, 2 + k)] = (seed, [.. turned, (pc, time | k + 1 << TURN)]); } } jumps++;
                        var j = w.q ??= S[pc] = new() { mn = I.mn, jump = true }; j.key = add(j.key, tag); if (j.n++ < 4 * KEPT) j.cond = add(j.cond, 0x7ab1e); pc = W[way]; continue;
                    }
                    var q = w.q ?? fresh(w, pc, m); if (q.seed != s + 1) (q.seed, q.n) = (s + 1, 0); if (q.n++ >= KEPT) { ulong u = w.i.f(m); pc = u == 0 ? w.i.next : u; continue; }
                    var read = w.read; unchecked { for (int k = 0; k < read.Length; k++) if (k != q.fresh) q.was[k] = add(q.was[k], read[k](m) + tag); } ulong before = w.twice is null ? 0 : w.twice(m); if (w.call) { if (held.Length < read.Length) held = new ulong[read.Length]; for (int k = 0; k < read.Length; k++) held[k] = read[k](m); } bool put = Site.entry(m, w.from); ulong t = w.i.f(m); if (put || Site.entry(m, w.into)) q.saves = true;
                    unchecked { for (int k = 0; k < read.Length; k++) q.then[k] = add(q.then[k], (k == w.again ? before : w.call ? held[k] : read[k](m)) + tag); } q.key = add(q.key, tag); pc = t == 0 ? w.i.next : t;
                }
            } catch (Halt) { }
            if (grow && s == R.Count - 1 && R.Count < Math.Max(RUNS, code.size / PER)) { plan.waves.Add((s, jumpsof(S))); var more = open.Where(q => !gone.Contains(q.Key)).OrderBy(q => q.Key.Item1).Take(24).ToList(); foreach (var q in more) { R.Add(q.Value); open.Remove(q.Key); gone.Add(q.Key); } }
            if (!grow && wave < plan.waves.Count && plan.waves[wave].upto == s) ours = meant(plan.waves[wave++].jumps, jumpsof(S));
        }
        // the same calculation: equal inputs and an equal result.  Which of the two operands is overwritten (`add a, b` or `add b, a`, `lea`) is settled with the registers (NColSubsumption 1009ab40, PpSsaALUToLea 10077c70)
        var V = new ulong[16]; foreach (var q in S.Values) {
            if (V.Length < q.regs.Length) V = new ulong[q.regs.Length]; ulong h = q.key; unchecked {
                int c = 0; for (int k = 0; k < q.regs.Length; k++) if (k != q.fresh && Array.IndexOf(q.only, k) < 0) V[c++] = q.was[k]; Array.Sort(V, 0, c); for (int k = 0; k < c; k++) if (k == 0 || V[k] != V[k - 1]) h = mix(h * 31 + V[k]); h = mix(h + 0x1d);
                c = 0; for (int k = 0; k < q.regs.Length; k++) if (changes(q, k)) V[c++] = q.then[k]; Array.Sort(V, 0, c); for (int k = 0; k < c; k++) if (k == 0 || V[k] != V[k - 1]) h = mix(h * 31 + V[k] + 5); foreach (char x in alike(q.mn)) h = h * 131 + x;
            } q.key = h;
        }
        return S;
    }
    /// <summary>our register and the program's for one operand; the target of an instruction that also reads it (`mov rcx, [rcx+8]`) stands under ">" + register, as the program may use two registers there</summary>
    static void seated(Dictionary<string, string> D, Seen p, int k, Seen q) {
        if (p.regs[k][0] is '@' or '#' or '$') return; string bare(string r) => SHORTREG[r[0] == '>' ? r[1..] : r]; string x = bare(p.regs[k]); bool ok(int z) => z < q.regs.Length && q.regs[z][0] is not ('@' or '#' or '$');
        int find(Func<int, bool> f) => ok(k) && f(k) ? k : Enumerable.Range(0, q.regs.Length).Where(z => ok(z) && f(z)).DefaultIfEmpty(-1).First();
        if (k != p.fresh && find(z => z != q.fresh && q.was[z] == p.was[k]) is var r and >= 0) D[x] = bare(q.regs[r]);
        if (changes(p, k) && find(z => changes(q, z) && q.then[z] == p.then[k]) is var w and >= 0) { if (!D.TryGetValue(x, out var y)) D[x] = bare(q.regs[w]); else if (y != bare(q.regs[w])) D[">" + x] = bare(q.regs[w]); }
    }
    /// <summary>does the instruction give this register a new value?</summary>
    static bool changes(Seen q, int k) => k == q.fresh || q.then[k] != q.was[k];
    /// <summary>the program's register for one of ours at an instruction, read or written</summary>
    public static bool seat(IReadOnlyDictionary<string, string> D, string reg, bool write, out string there) { if (write && D.TryGetValue(">" + reg, out there!)) return true; return D.TryGetValue(reg, out there!); }
    /// <summary>the target of an instruction that gives it a wholly new value and reads the old one as an address or as the source</summary>
    static string? remade(rcfn.Ins i) { if (i.ops.Count == 0 || i.ops[0].k != "r" || made(i) is not null || i.ops.Count == 2 && i.ops[1].k == "r" && i.ops[1].reg == i.ops[0].reg && i.mn is "xor" or "xorps" or "pxor" or "sub") return null; string mn = i.mn; return mn.StartsWith("mov") && !(mn is "movss" or "movsd" or "movhlps" or "movlhps" && i.ops[1].k == "r") || mn is "lea" or "pshufd" || mn.StartsWith("cvt") || mn.StartsWith("sqrt") || mn == "imul" && i.ops.Count == 3 ? i.ops[0].reg : null; }
    /// <summary>`or x, -1` and `and x, 0` set a constant (PpSsaMovMinusOne, PpSsaMovZero): what stood there before plays no part</summary>
    static bool setting(rcfn.Ins i) => i.ops.Count == 2 && i.ops[1].k == "i" && (i.mn == "or" && (unchecked((ulong)i.ops[1].val) & mask((int)Math.Min(i.ops[0].w / 8, 8))) == mask((int)Math.Min(i.ops[0].w / 8, 8)) || i.mn == "and" && i.ops[1].val == 0);
    /// <summary>the register an instruction gives a new value to without reading the old one: what stood there before says nothing</summary>
    static string? made(rcfn.Ins i) {
        if (i.ops.Count == 0 || i.ops[0].k != "r") return null; string mn = i.mn, d = i.ops[0].reg!; if (i.ops.Count == 2 && i.ops[1].k == "r" && i.ops[1].reg == d && mn is "xor" or "xorps" or "pxor" or "sub") return d;
        if (setting(i)) return d; return (mn.StartsWith("mov") || mn is "lea" or "pop" or "pshufd" || mn.StartsWith("cvt") || mn.StartsWith("set") || mn.StartsWith("sqrt") || mn == "imul" && i.ops.Count == 3) && !i.ops.Skip(1).Any(o => o.k == "r" && o.reg == d || o.@base == d || o.index == d) ? d : null;
    }
    /// <summary>values the allocator keeps in the frame followed through their place (RC_RUNSLOTS=1): measured on 60 texts, 698 places instead of 667, so it is off</summary>
    static readonly bool SLOTS = env("RC_RUNSLOTS") == "1";
    /// <summary>an operand read from memory by the operation itself.  Whether a value that is used once is loaded first or read there is the allocator's (NColSourceOfLoadCanBeFolded 100cad40, NColDoLoadFold), so it is taken by its value like a register</summary>
    static bool folded(rcfn.Ins i, rcfn.Op o) => FOLDS && o.k == "m" && o.seg is null && o.w is > 0 and <= 128 && i.mn is var mn && !mn.StartsWith("mov") && !mn.StartsWith("cmov") && !i.rep && mn is not ("lea" or "call" or "push" or "pop") && mn[0] != 'j' && !mn.StartsWith("prefetch") && !mn.StartsWith("set") && !mn.StartsWith("lock") && !mn.StartsWith("nop") && (i.ops[0] != o || mn is "cmp" or "test" || mn.StartsWith("ucom") || mn.StartsWith("com"));
    static readonly bool FOLDS = env("RC_RUNFOLDS") != "0";
    static string alike(string mn) => mn is "movups" or "movdqa" or "movdqu" ? "movaps" : SUMS && mn is "add" or "lea" or "inc" or "dec" or "sub" or "shl" or "sal" ? "add" : mn;
    static readonly bool SUMS = env("RC_RUNSUMS") != "0";
    /// <summary>a constant in an instruction and a register that holds it are the same operand: the allocator chooses (NColProcessCandidateRegion, ch16.35), and `cmp r, 0` and `test r, r` are one compare</summary>
    static readonly bool CONSTS = env("RC_RUNCONSTS") != "0";
    public sealed partial class Against {
        Dictionary<ulong, Seen>? theirs, theirs2; readonly Plan plan = new(), plan2 = new(); Dictionary<ulong, Seen>? ourseen; Dictionary<ulong, HashSet<ulong>> ourflow = [];
        static readonly bool TWICE = env("RC_RUNTWICE") != "0";
        Dictionary<ulong, (ulong at, Dictionary<string, string> regs)>? last;
        /// <summary>our instructions (offsets) at a place of the text asked about last: its own ones, and for an instruction only the program has the nearest ones in front of it and behind it that have a partner</summary>
        public IEnumerable<ulong> around(Cut c) {
            foreach (ulong x in c.at) yield return x; if (c.what != "theirs" || last is null) yield break; foreach (ulong t in c.there) { ulong? a = null, b = null; foreach (var (o, (g, _)) in last) { if (g < t && (a is null || last[a.Value].at < g)) a = o; if (g > t && (b is null || last[b.Value].at > g)) b = o; } if (a is { } x) yield return x; if (b is { } y) yield return y; }
        }
        public int runs2 => plan.runs.Count;
        /// <summary>where the time of one text goes (rcrun pairs)</summary>
        /// <summary>share of the program's bytes that were run (tables and handlers of exceptions count as not run), and the number of runs: no difference in code that no run came to says nothing</summary>
        public (double share, int runs) reached() { long n = 0; foreach (ulong pc in (theirs?.Keys ?? Enumerable.Empty<ulong>()).Union(theirs2?.Keys ?? Enumerable.Empty<ulong>())) n += (long)(code.get(pc).next - pc); return (n / (double)Math.Max(1, code.size), plan.runs.Count); }
        internal void parts(rccoff.Obj o, string name) { for (int z = 0; z < 2; z++) { var L = linked(o, name)!.Value; var t = System.Diagnostics.Stopwatch.StartNew(); var S = watch(L.code, L.own, protos, plan, false, []); double a = t.Elapsed.TotalMilliseconds; watch(L.code, L.own, protos, plan, false, []); double b = t.Elapsed.TotalMilliseconds - a; var fl = new Dictionary<ulong, HashSet<ulong>>(); watch(L.code, L.own, protos, plan2, false, fl, true); double c = t.Elapsed.TotalMilliseconds - a - b; webs(L.code, ourflow, ourseen!); double d = t.Elapsed.TotalMilliseconds - a - b - c; print($"  watch cold {a:0.0}, warm {b:0.0}, with written objects {c:0.0} ({plan2.runs.Count} runs), webs {d:0.0} ms"); } }
        /// <summary>for our instructions, by their number in the function: the one of the machine code (its address) and our register -> the register there.  null: no answer</summary>
        public Dictionary<ulong, (ulong at, Dictionary<string, string> regs)>? partners(rccoff.Obj o, string name) {
            try {
                if (linked(o, name) is not { } L) return null; theirs ??= watch(code, [], protos, plan, true, theirflow); ourflow = []; var M = ourseen = watch(L.code, L.own, protos, plan, false, ourflow); var R = new Dictionary<ulong, (ulong, Dictionary<string, string>)>();
                var a = M.OrderBy(q => q.Key).ToList(); var b = theirs.OrderBy(q => q.Key).ToList(); var free = new Dictionary<ulong, List<int>>(); for (int j = 0; j < b.Count; j++) { if (!free.TryGetValue(b[j].Value.key, out var F)) free[b[j].Value.key] = F = []; F.Add(j); }
                var mine = a.GroupBy(q => q.Value.key).ToDictionary(g => g.Key, g => g.Count()); double run = 0; for (int i = 0; i < a.Count; i++) {
                    if (!free.TryGetValue(a[i].Value.key, out var F) || F.Count == 0) continue; int j = F.Count == mine[a[i].Value.key] && F.Count == 1 ? F[0] : F.Count == mine[a[i].Value.key] ? F[0] : F.OrderBy(x => Math.Abs(x - i - run)).First(); mine[a[i].Value.key]--; F.Remove(j); run = j - i;
                    var p = a[i].Value; var q = b[j].Value; var D = new Dictionary<string, string>(); for (int k = 0; k < p.regs.Length; k++) {
                        seated(D, p, k, q);
                    }
                    R[a[i].Key - L.code.at] = (b[j].Key, D);
                }
                // what is left once more with calls that write the objects they are given: an object that lies where another one was before (StackPack) keeps bytes of that one else, and that is a matter of the frame alone
                if (R.Count < a.Count(q => !q.Value.jump) && TWICE) {
                    var got = R.Values.Select(q => q.Item1).ToHashSet(); theirs2 ??= watch(code, [], protos, plan2, true, new(), true); var M2 = watch(L.code, L.own, protos, plan2, false, new(), true); var f2 = new Dictionary<ulong, Queue<ulong>>(); foreach (var (at, q) in theirs2.OrderBy(q => q.Key)) if (!got.Contains(at)) { if (!f2.TryGetValue(q.key, out var F)) f2[q.key] = F = new(); F.Enqueue(at); }
                    foreach (var (x, p) in M2.OrderBy(q => q.Key)) if (!R.ContainsKey(x - L.code.at) && f2.TryGetValue(p.key, out var F) && F.TryDequeue(out ulong at)) {
                        var q = theirs2[at]; var D = new Dictionary<string, string>(); for (int k = 0; k < p.regs.Length; k++) { seated(D, p, k, q); }
                        R[x - L.code.at] = (at, D);
                    }
                }
                last = R; return R;
            } catch (Unknown e) { why = e.Message; return null; }
        }
    }
    static void pairsof(string addr, string text) {
        long va = int64(addr, 16), size = rctruth.size_of(addr)!.Value; var A = new Against(va, size, text); var R = rcbatch.run([(0L, text, va, size)], rcread.L0_flags(addr)[0])[0L]; if (R.obj is null || R.O is null || R.G is null) { print("does not compile", R.err); return; }
        if (A.partners(R.obj, R.name!) is not { } P) { print("no answer:", A.why); return; } var at = R.G.ToDictionary(g => (ulong)g.addr); long b0 = R.O[0].addr; int n = 0, other = 0;
        foreach (var o in R.O) { bool got = P.TryGetValue((ulong)(o.addr - b0), out var p); if (got) n++; string regs = got ? string.Join(" ", p.regs.Where(q => q.Key != q.Value).Select(q => q.Key + ">" + q.Value)) : ""; if (regs != "") other++; print($"{o.addr - b0,5:x} {(o.mn + " " + o.ops).Cut(0, 46),-46} | {(got && at.TryGetValue(p.at, out var g) ? $"{g.addr & 0xffff:x} {(g.mn + " " + g.ops).Cut(0, 46)}" : "-"),-52} {regs}"); }
        if (A.cuts(R.obj, R.name!) is { } C) foreach (var c in C) print("  " + c); var t0 = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 5; k++) A.cuts(R.obj, R.name!); print($"{t0.Elapsed.TotalMilliseconds / 5:0} ms per text, {A.runs2} runs"); void took(string what, Action f) { var t = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 10; k++) f(); print($"  {t.Elapsed.TotalMilliseconds / 10:0.0} ms {what}"); } took("link", () => linked(R.obj, R.name!)); took("link and pair", () => A.partners(R.obj, R.name!)); took("all", () => A.cuts(R.obj, R.name!)); A.parts(R.obj, R.name!);
        print($"{R.rows} rows; {n} of {R.O.Count} ours paired, {R.G.Count} in the machine code; {other} with another register");
    }
}
