using System; using System.Linq; using System.Collections.Generic; using U = System.UInt128;

/// <summary>rcrun: do two machine codes do the same?  Both are run by a small interpreter in the same made-up memory: a place nobody wrote holds a value that depends only on its address and the seed, a call is an event that
/// gives back a made-up value and may have changed every place outside the frame: what is read behind it is another value than what was read in front of it (the compiler moves no load over a call, so that is a decision of the source).
/// Compared are the calls and their arguments, what stands in memory outside the frame at every call, and the result.  Places of the frame count as equal wherever they lie, floats up to rounding.
/// A text that does something else than the program is a wrong reading, however few lines differ: no step that keeps the meaning leads from it to the source.
///
///     rcrun ADDR FILE.cpp [SEEDS]     the text against the program, seed by seed</summary>
public static partial class rcrun {
    const ulong ENTRY = 0x7ffff00000, RETURN = 0x7ffffffff000, LO = ENTRY - 0x200000, HI = ENTRY + 0x1000; const int LIMIT = 20000;
    sealed class Halt(string why) : Exception { public string why = why; }
    /// <summary>an instruction the interpreter does not know: no answer</summary>
    public sealed class Unknown(string what) : Exception(what);

    static ulong mix(ulong a) { unchecked { a = (a ^ (a >> 30)) * 0xbf58476d1ce4e5b9; a = (a ^ (a >> 27)) * 0x94d049bb133111eb; return a ^ (a >> 31); } }
    static readonly uint[] FB = new float[] { 0f, 0.5f, 1f, -1f, 2f, 3.5f, -0.25f, 100f, 0f, 1.5f, -2f, 0.1f, 10f, -3f, 0.75f, 4f }.Select(BitConverter.SingleToUInt32Bits).ToArray();
    /// <summary>a made-up value: null, an address, a small number, two floats, a few flags</summary>
    static ulong made(ulong a, ulong seed) {
        unchecked {
            ulong h = mix(a * 0x9e3779b97f4a7c15 + seed * 0xd1342543de82ef95 + 0x632be59bd9b4e019); int k = (int)(h & 15); h >>= 4;
            if (k < 4) return 0; if (k < 8) return 0x2000000000 + ((h & 0xffffff) << 8); if (k < 10) return (h & 3) | ((h >> 2 & 3) << 32); if (k < 14) return FB[h & 15] | ((ulong)FB[h >> 4 & 15] << 32);
            if (k < 15) { ulong v = 0; for (int i = 0; i < 8; i++) v |= (h >> i & 1) << (8 * i); return v; }
            return (h & 0xff) | ((h >> 8 & 0xff) << 32);
        }
    }
    static byte[] bytes(Bytes b) => ((ReadOnlySpan<byte>)b).ToArray();
    static ulong mask(int n) => n >= 8 ? ulong.MaxValue : (1UL << (8 * n)) - 1;
    static long sx(ulong v, int n) => n switch { 1 => unchecked((sbyte)v), 2 => unchecked((short)v), 4 => unchecked((int)v), _ => unchecked((long)v) };
    static float f4(ulong v) => BitConverter.UInt32BitsToSingle(unchecked((uint)v)); static ulong b4(float x) => BitConverter.SingleToUInt32Bits(x);
    static double f8(ulong v) => BitConverter.UInt64BitsToDouble(v); static ulong b8(double x) => BitConverter.DoubleToUInt64Bits(x);

    /// <summary>a piece of memory with known content</summary>
    public readonly record struct Part(ulong lo, ulong hi, byte[] data);
    static ulong word(byte[] d, ulong o) { if (o + 8 <= (ulong)d.Length) return BitConverter.ToUInt64(d, (int)o); ulong v = 0; for (int i = 0; i < 8 && o + (ulong)i < (ulong)d.Length; i++) v |= (ulong)d[o + (ulong)i] << (8 * i); return v; }
    static (rcpe.Image im, Part[] parts)? _image;
    /// <summary>the sections of the program nobody writes</summary>
    static Part[] program() {
        var im = rcpe.image(); if (_image is { } q && ReferenceEquals(q.im, im)) return q.parts; var P = new List<Part>(); long head = im.b.U32(0x3c), at = head + 24 + im.b.U16(head + 20);
        foreach (var (i, (_, rva, vsz, raw, rsz)) in enumerate(im.secs)) if ((im.b.U32(at + i * 40 + 36) & 0x80000000) == 0) P.Add(new((ulong)(im.@base + rva), (ulong)(im.@base + rva + max(vsz, rsz)), bytes(im.b.Cut(raw, raw + rsz))));
        var r = P.ToArray(); _image = (im, r); return r;
    }

    public sealed record Call(ulong to, ulong[] r, ulong[] x, bool hasthis, ulong?[] stack, Dictionary<ulong, (ulong was, ulong now)> wrote);
    /// <summary>one run: registers, memory, events</summary>
    public sealed class Mach {
        public ulong[] r = new ulong[16]; public U[] x = new U[16]; public Dictionary<ulong, ulong> mem = new(); Part[] own, prog; public ulong seed; ulong self; Dictionary<ulong, string[]> protos;
        public List<Call> ev = []; Dictionary<ulong, (ulong, ulong)> seg = new(); public Dictionary<ulong, (ulong was, ulong now)> end = new(); public string how = "limit"; public bool newthis = true; public ulong tsc, spread; /* over: a call writes the whole object behind every address of the frame it is given */ internal bool over; internal Code? code;
        // flags: kind 0 = given one by one, 1 sub, 2 add, 3 logic, 4 inc, 5 dec
        public int fk, fn; public ulong fa, fb, fr; public bool c, z, s, o, p;
        /// <summary>what the registers a function has to give back hold at its start</summary>
        internal static readonly U KEPTX = ((U)0x7fc0de0000000000 << 64) + 0x7fc0de0000; internal bool entry(string reg) => reg[0] == 'x' ? int.Parse(reg[3..]) is var i && i >= 6 && x[i] == KEPTX + (U)i : Array.IndexOf(N64, reg) is var k && k >= 0 && r[k] == 0xdead0000 + (ulong)k;
        internal Mach(Part[] own, ulong seed, Dictionary<ulong, string[]> protos) {
            (this.own, this.seed, this.protos, prog) = (own, seed, protos, program()); unchecked {
                for (int i = 0; i < 16; i++) r[i] = 0xdead0000 + (ulong)i; r[4] = ENTRY; int j = 0;
                foreach (int i in new[] { 1, 2, 8, 9 }) { ulong h = mix(seed * 31 + (ulong)j * 7 + 1); r[i] = (h & 7) != 0 ? 0x3000000000 + ((ulong)j << 32) + ((h >> 8 & 0xffff) << 8) : h >> 4 & 3; j++; }
                for (int i = 0; i < 4; i++) x[i] = FB[mix(seed * 37 + (ulong)i * 11 + 5) & 15]; for (int i = 6; i < 16; i++) x[i] = KEPTX + (U)i;
                ulong g = mix(seed * 41 + 3), d = (g & 7) switch { 0 or 1 => 0, 2 => 1, 3 => FB[g >> 8 & 15], 4 => 2, 5 => 1, 6 => FB[g >> 12 & 15], _ => 3 }; spread = d | d << 32;
            }
        }
        ulong first(ulong a) {
            if (LO <= a && a < ENTRY || ENTRY + 8 <= a && a < ENTRY + 0x28) return spread;
            foreach (var q in own) if (q.lo <= a && a < q.hi) return word(q.data, a - q.lo); foreach (var q in prog) if (q.lo <= a && a < q.hi) return word(q.data, a - q.lo);
            if (!EPOCH) return made(a, seed); if (a == THREAD + 0x58) return THREAD + 0x1000; if (a >> 32 == THREAD >> 32) return 0x2100000000 + ((a & 0xfff) << 16);      // the table of the thread's variables: the same for the whole run
            if (slot() != 0 && a == (slot() & ~7UL)) return made(a, seed) & ~(0xffffffffUL << (int)(8 * (slot() & 7))) | 1UL << (int)(8 * (slot() & 7)); return made(a, unchecked(seed + epoch * 0x100000001b3));
        }
        /// <summary>how many calls there were; places outside the frame read or written since the last one</summary>
        ulong epoch; readonly List<ulong> far = [];
        ulong q8(ulong a) { if (mem.TryGetValue(a, out var v)) return v; v = first(a); if (!(LO <= a && a < ENTRY + 0x28)) { mem[a] = v; far.Add(a); } return v; }
        static void near(ulong a) { if ((a & 0xffffffffff) >> 24 == ENTRY >> 24 && !(LO <= a && a < HI)) throw new Halt("wild"); }
        public ulong rd(ulong a, int n) {
            near(a); int o = (int)(a & 7); if (o + n <= 8) return q8(a - (ulong)o) >> (8 * o) & mask(n);
            unchecked { ulong v = 0; for (int i = 0; i < n;) { ulong b = a + (ulong)i; o = (int)(b & 7); int k = Math.Min(8 - o, n - i); v |= (q8(b - (ulong)o) >> (8 * o) & mask(k)) << (8 * i); i += k; } return v; }
        }
        public void wr(ulong a, int n, ulong v) {
            near(a); unchecked {
                for (int i = 0; i < n;) {
                    ulong b = a + (ulong)i; int o = (int)(b & 7), k = Math.Min(8 - o, n - i); ulong q = b - (ulong)o, old = q8(q), mk = mask(k) << (8 * o), now = old & ~mk | (v >> (8 * i) << (8 * o)) & mk;
                    if (!(LO <= q && q < HI)) { seg.TryAdd(q, (old, 0)); far.Add(q); } mem[q] = now; i += k;
                }
            }
        }
        public U rdx(ulong a, int n) => n <= 8 ? rd(a, n) : new U(rd(unchecked(a + 8), 8), rd(a, 8));
        public void wrx(ulong a, int n, U v) { if (n <= 8) wr(a, n, (ulong)(v & ulong.MaxValue)); else { wr(a, 8, (ulong)(v & ulong.MaxValue)); wr(unchecked(a + 8), 8, (ulong)(v >> 64)); } }
        public void flags(int k, ulong a, ulong b, ulong res, int n) => (fk, fa, fb, fr, fn) = (k, a, b, res, n);
        public void raw(bool c, bool z, bool s, bool o, bool p) { fk = 0; (this.c, this.z, this.s, this.o, this.p) = (c, z, s, o, p); }
        public bool carry() => fk switch { 0 => c, 1 => fa < fb, 2 => fr < fa, 3 => false, _ => c };
        public bool cond(string k) {
            bool C = carry(), Z, S, O, P;
            if (fk == 0) (Z, S, O, P) = (z, s, o, p);
            else {
                int t = 8 * fn - 1; Z = fr == 0; S = (fr >> t & 1) != 0; P = (System.Numerics.BitOperations.PopCount(fr & 0xff) & 1) == 0;
                O = fk switch { 1 => (((fa ^ fb) & (fa ^ fr)) >> t & 1) != 0, 2 => ((~(fa ^ fb) & (fa ^ fr)) >> t & 1) != 0, 3 => false, 4 => fr == 1UL << t, _ => fr == (1UL << t) - 1 };
            }
            return k switch {
                "e" or "z" => Z, "ne" or "nz" => !Z, "b" or "c" or "nae" => C, "ae" or "nb" or "nc" => !C, "be" or "na" => C || Z, "a" or "nbe" => !C && !Z, "s" => S, "ns" => !S, "l" or "nge" => S != O, "ge" or "nl" => S == O,
                "le" or "ng" => Z || S != O, "g" or "nle" => !Z && S == O, "o" => O, "no" => !O, "p" or "pe" => P, "np" or "po" => !P, _ => throw new Unknown("condition " + k)
            };
        }
        Dictionary<ulong, (ulong, ulong)> stretch() { var d = new Dictionary<ulong, (ulong, ulong)>(seg.Count); foreach (var (q, v) in seg) d[q] = (v.Item1, mem[q]); return d; }
        public void call(ulong to) {
            if (to == self) to = 0; if (unchecked((long)to) == guard()) return; ulong sp = r[4]; var st = new ulong?[4]; for (int i = 0; i < 4; i++) { ulong a = unchecked(sp + 0x20 + 8 * (ulong)i); st[i] = mem.ContainsKey(a) ? rd(a, 8) : null; }
            ev.Add(new(to, [r[1], r[2], r[8], r[9]], [(ulong)(x[0] & ulong.MaxValue), (ulong)(x[1] & ulong.MaxValue), (ulong)(x[2] & ulong.MaxValue), (ulong)(x[3] & ulong.MaxValue)], newthis, st, stretch()));
            if (EPOCH) { epoch++; foreach (ulong q in far) if (!(LO <= q && q < HI)) mem.Remove(q); far.Clear(); }
            unchecked {
                int no = ev.Count - 1; int args = protos.TryGetValue(to, out var pr) ? Math.Min(4, pr.Length) : 1; int[] A = [1, 2, 8, 9];
                for (int j = 0; j < args; j++) { ulong v = r[A[j]]; if (LO <= v && v < HI) { ulong g = mix(seed * 61 + (ulong)no * 19 + (ulong)A[j]); if ((g & 1) != 0) wr(v, 1, (g >> 4 & 7) switch { 1 or 2 or 6 => 1, 3 => 2, 4 => 3, 7 => 255, _ => 0 }); } }
                if (over && code is not null) {
                    var S = code.leas().Select(q => r[q.reg] + (ulong)q.disp).Where(a => LO <= a && a < HI).Distinct().Order().ToList(); int all = protos.TryGetValue(to, out var pq) ? pq.Length : 1;
                    for (int j = 0; j < all && j < 12; j++) {
                        ulong v = j < 4 ? r[A[j]] : rd(sp + 0x20 + 8 * (ulong)(j - 4), 8); if (!(LO <= v && v < HI)) continue; ulong top = v < ENTRY ? ENTRY : v + 8, e = Math.Min(v + 128, top); foreach (ulong s2 in S) if (s2 > v) { e = Math.Min(e, s2); break; }
                        for (ulong k = 0; v + k < e; k += 4) { ulong g = mix(seed * 67 + (ulong)no * 23 + (ulong)j * 5 + k * 131); wr(v + k, (int)Math.Min(4, e - v - k), (g & 3) == 0 ? spread : (g & 3) == 1 ? g >> 8 & 3 : FB[g >> 8 & 15]); }
                    }
                }
                seg = new(); newthis = false; ulong h = mix(seed * 53 + (ulong)no * 17 + 9); foreach (int i in new[] { 1, 2, 8, 9, 10, 11 }) r[i] = 0xbad00000 + (ulong)i; for (int i = 0; i < 6; i++) x[i] = 0x7fc00bad;
                r[0] = made(h, seed); x[0] = FB[h >> 9 & 15];
            }
        }
        internal void start(Code code) { self = code.at; wr(ENTRY, 8, RETURN); seg = new(); }
        internal Mach run(Code code) {
            start(code); ulong pc = self; int n = 0;
            try { while (n < LIMIT) { var i = code.get(pc); ulong t = i.f(this); pc = t == 0 ? i.next : t; n++; } } catch (Halt e) { how = e.why; }
            end = stretch(); return this;
        }
    }
    const ulong THREAD = 0x6000000000; static readonly bool EPOCH = env("RC_EPOCH") != "0"; static (rcpe.Image im, ulong a)? _slot;
    /// <summary>where the program keeps its number in the table of thread variables (_tls_index, data directory 9)</summary>
    static ulong slot() { var im = rcpe.image(); if (_slot is { } q && ReferenceEquals(q.im, im)) return q.a; long at = im.b.U32(0x3c) + 24 + 112 + 9 * 8, rva = im.b.U32(at); ulong a = 0; if (rva != 0) a = (ulong)im.b.I64(im.off(rva) + 16); _slot = (im, a); return a; }
    static long guard() => _guard ??= rcpe.guard().check; static long? _guard;

    public readonly record struct Step(Func<Mach, ulong> f, ulong next, Probe? see = null, rcfn.Ins? ins = null);
    /// <summary>a machine code, decoded where it is run</summary>
    internal sealed class Code(byte[] b, ulong at) {
        public readonly ulong at = at; public int size => b.Length; readonly Dictionary<ulong, Step> I = new();
        rcfn.Ins? one(ulong pc) { long o = (long)(pc - at); if (o < 0 || o >= b.Length) return null; var L = rccmp.MD.disasm(b.AsSpan((int)o, Math.Min(16, b.Length - (int)o)), (long)pc, 1); return L.Count == 0 ? null : rcfn._ins(L[0], 0); }
        public bool inside(ulong a) => at <= a && a < at + (ulong)b.Length;
        List<(int reg, long disp)>? L;
        /// <summary>the addresses of the frame the code makes: register (rsp or rbp) and distance</summary>
        internal List<(int reg, long disp)> leas() { if (L is not null) return L; var R = new HashSet<(int, long)>(); for (ulong pc = at; inside(pc);) { rcfn.Ins? i; try { i = one(pc); } catch (rcfn.Unsupported) { i = null; } if (i is null) { pc++; continue; } if (i.mn == "lea" && i.ops[1].index is null && i.ops[1].@base is "rsp" or "rbp" && i.ops[0].reg is not ("rsp" or "rbp" or "r11")) R.Add((i.ops[1].@base == "rsp" ? 4 : 5, i.ops[1].disp)); pc += (ulong)i.size; } return L = [.. R]; }
        internal Step get(ulong pc) {
            if (I.TryGetValue(pc, out var g)) return g; rcfn.Ins i; try { i = one(pc) ?? throw new Unknown("bytes"); } catch (rcfn.Unsupported e) { throw new Unknown(e.Message); } ulong next = pc + (ulong)i.size;
            if (i.mn == "call" && one(next) is { mn: "sub" } y && y.ops[0].reg == "rsp" && y.ops[1].k == "r") return I[pc] = new(_ => 0, next);      // __chkstk
            return I[pc] = new(build(i, next, inside), next, probe(i, next), i);
        }
    }
    /// <summary>readers and writers of one operand</summary>
    internal readonly record struct Place(int n, bool xmm, bool imm, Func<Mach, ulong> g, Action<Mach, ulong> w, Func<Mach, U> gx, Action<Mach, U> wx, Func<Mach, ulong>? a);
    static ulong within(ulong a, ulong b, ulong x) => (LO <= b && b < HI || LO <= x && x < HI) && !(LO <= a && a < HI) ? throw new Halt("wild") : a;      // a made-up number added to an address of the frame
    static Place place(rcfn.Op o, ulong next) {
        int n = (int)(o.w / 8);
        if (o.k == "i") { ulong v = unchecked((ulong)o.val) & mask(n); return new(n, false, true, _ => v, null!, _ => v, null!, null); }
        if (o.k == "r") {
            if (o.w == 128) { int k = int.Parse(o.reg![3..]); return new(16, true, false, m => (ulong)(m.x[k] & ulong.MaxValue), (m, v) => m.x[k] = v, m => m.x[k], (m, v) => m.x[k] = v, null); }
            int j = Array.IndexOf(N64, o.reg); bool me = j == 1; int sh = o.hi ? 8 : 0; ulong mk = mask(n) << sh;
            Action<Mach, ulong> w = n == 8 ? (m, v) => { m.r[j] = v; if (me) m.newthis = true; } : n == 4 ? (m, v) => { m.r[j] = v & 0xffffffff; if (me) m.newthis = true; } : (m, v) => { m.r[j] = m.r[j] & ~mk | (v << sh) & mk; if (me) m.newthis = true; };
            Func<Mach, ulong> g = n == 8 ? m => m.r[j] : m => m.r[j] >> sh & mask(n); return new(n, false, false, g, w, m => g(m), (m, v) => w(m, (ulong)(v & ulong.MaxValue)), null);
        }
        Func<Mach, ulong> A; ulong d = unchecked((ulong)o.disp); int s = (int)o.scale;
        if (o.@base == "rip") { ulong t = (ulong)o.target!.Value; A = _ => t; } else if (o.seg is "gs" or "fs") A = _ => unchecked(0x6000000000 + d);
        else {
            int b = o.@base is { } q ? Array.IndexOf(N64, q) : -1, x = o.index is { } e ? Array.IndexOf(N64, e) : -1;
            A = x < 0 ? b < 0 ? _ => d : m => unchecked(m.r[b] + d) : b < 0 ? m => unchecked(m.r[x] * (ulong)s + d) : m => unchecked(within(m.r[b] + m.r[x] * (ulong)s + d, m.r[b], m.r[x]));
        }
        return new(n, false, false, m => m.rd(A(m), Math.Min(n, 8)), (m, v) => m.wr(A(m), Math.Min(n, 8), v), m => m.rdx(A(m), n), (m, v) => m.wrx(A(m), n, v), A);
    }
    static readonly string[] N64 = "rax rcx rdx rbx rsp rbp rsi rdi r8 r9 r10 r11 r12 r13 r14 r15".Split(' ');
    static readonly U LOW = ulong.MaxValue; static uint lane(U v, int i) => unchecked((uint)(ulong)(v >> (32 * i) & 0xffffffff)); static U four(ulong a, ulong b, ulong c, ulong d) => new U(c | d << 32, a | b << 32);
    static float fold(string o, float a, float b) => o switch { "add" => a + b, "sub" => a - b, "mul" => a * b, "div" => a / b, "min" => a < b ? a : b, _ => a > b ? a : b };
    static double fold(string o, double a, double b) => o switch { "add" => a + b, "sub" => a - b, "mul" => a * b, "div" => a / b, "min" => a < b ? a : b, _ => a > b ? a : b };
    static float root(string o, float a) => o switch { "sqrt" => MathF.Sqrt(a), "rcp" => 1f / a, _ => (float)(1.0 / Math.Sqrt(a)) };
    static bool test(string o, double a, double b) => o switch { "eq" => a == b, "lt" => a < b, "le" => a <= b, "unord" => double.IsNaN(a) || double.IsNaN(b), "neq" => !(a == b), "nlt" => !(a < b), "nle" => !(a <= b), _ => !double.IsNaN(a) && !double.IsNaN(b) };
    static ulong whole(double x, int n) { double lim = Math.Pow(2, 8 * n - 1); return double.IsNaN(x) || x >= lim || x < -lim ? 1UL << (8 * n - 1) : unchecked((ulong)(long)x) & mask(n); }
    static bool even(ulong v) => (System.Numerics.BitOperations.PopCount(v & 0xff) & 1) == 0;
    static Func<Mach, ulong> does(Action<Mach> f) => m => { f(m); return 0; };
    static readonly System.Text.RegularExpressions.Regex ARITH = new("^(add|sub|mul|div|min|max)(ss|ps|sd|pd)$"), ROOT = new("^(sqrt|rcp|rsqrt)(ss|ps|sd)$"), COMPARE = new("^cmp(eq|lt|le|unord|neq|nlt|nle|ord)(ss|ps|sd|pd)$"), SHIFT = new("^p(sll|srl|sra)(w|d|q)$"), PACKED = new("^p(add|sub|cmpeq|cmpgt)(b|w|d|q)$"), UNPACK = new("^punpck(l|h)(bw|wd)$");

    static U each(U a, U b, int z, Func<ulong, ulong, ulong> f) { U o = 0; for (int j = 0; j < 16; j += z) o |= (U)(f((ulong)(a >> (8 * j) & mask(z)), (ulong)(b >> (8 * j) & mask(z))) & mask(z)) << (8 * j); return o; }

    /// <summary>one instruction as a function that gives the next address (0: the one behind it)</summary>
    static Func<Mach, ulong> build(rcfn.Ins i, ulong next, Func<ulong, bool> inside) {
        unchecked {
            string mn = i.rep && i.mn.StartsWith("rep") ? i.mn[(i.mn.IndexOf(' ') + 1)..] : i.mn; if (mn.StartsWith("nop") || mn.StartsWith("prefetch") || mn is "mfence" or "sfence" or "lfence" or "pause" or "emms") return _ => 0; if (mn is "int3" or "ud2") return _ => throw new Halt("trap"); if (mn == "ret") return _ => throw new Halt("ret");
            var O = i.ops.Select(o => place(o, next)).ToArray(); Place a = O.Length > 0 ? O[0] : default, b = O.Length > 1 ? O[1] : default; int n = a.n; ulong K = mask(Math.Min(Math.Max(n, 1), 8)); int top = 8 * Math.Min(Math.Max(n, 1), 8) - 1; bool vec = a.xmm || b.xmm;
            switch (mn) {
                case "mov": case "movabs": case "movzx": return does(m => a.w(m, b.g(m)));
                case "lea": return does(m => a.w(m, b.a!(m)));
                case "movsx": case "movsxd": return does(m => a.w(m, (ulong)sx(b.g(m), b.n) & K));
                case "cdqe": return does(m => m.r[0] = (ulong)sx(m.r[0], 4)); case "cwde": return does(m => m.r[0] = (ulong)sx(m.r[0], 2) & 0xffffffff);
                case "cdq": return does(m => m.r[2] = (m.r[0] >> 31 & 1) != 0 ? 0xffffffff : 0); case "cqo": return does(m => m.r[2] = m.r[0] >> 63 != 0 ? ulong.MaxValue : 0);
                case "push": return does(m => { ulong v = a.g(m); m.r[4] -= 8; m.wr(m.r[4], 8, n < 8 ? (ulong)sx(v, n) : v); }); case "pop": return does(m => { ulong v = m.rd(m.r[4], 8); m.r[4] += 8; a.w(m, v); });
                case "leave": return does(m => { m.r[4] = m.r[5]; m.r[5] = m.rd(m.r[4], 8); m.r[4] += 8; });
                case "add": return does(m => { ulong x = a.g(m), y = b.g(m), r = x + y & K; a.w(m, r); m.flags(2, x, y, r, n); }); case "sub": return does(m => { ulong x = a.g(m), y = b.g(m), r = x - y & K; a.w(m, r); m.flags(1, x, y, r, n); });
                case "cmp": return does(m => { ulong x = a.g(m), y = b.g(m); m.flags(1, x, y, x - y & K, n); }); case "test": return does(m => m.flags(3, 0, 0, a.g(m) & b.g(m), n));
                case "and": return does(m => { ulong r = a.g(m) & b.g(m); a.w(m, r); m.flags(3, 0, 0, r, n); }); case "or": return does(m => { ulong r = a.g(m) | b.g(m); a.w(m, r); m.flags(3, 0, 0, r, n); });
                case "xor" when i.ops[1].k == "r" && i.ops[1].reg == "rsp": return does(m => { ulong r = a.g(m) ^ 0x5A5A5A5A5A5A5A5AUL; a.w(m, r); m.flags(3, 0, 0, r, n); });      // the stack protection value (MdmGenProlog 10092c80, MdmGenEpilog 100af9f0): rsp only says how large the frame is
                case "xor": return does(m => { ulong r = a.g(m) ^ b.g(m); a.w(m, r); m.flags(3, 0, 0, r, n); });
                case "adc": case "sbb": return does(m => {
                    ulong x = a.g(m), y = b.g(m); U c = m.carry() ? 1u : 0u, s = mn == "adc" ? (U)x + y + c : (U)x - y - c; ulong r = (ulong)(s & K); a.w(m, r);
                    m.raw(s > K, r == 0, (r >> top & 1) != 0, ((mn == "adc" ? ~(x ^ y) & (x ^ r) : (x ^ y) & (x ^ r)) >> top & 1) != 0, even(r));
                });
                case "inc": case "dec": return does(m => { bool c = m.carry(); ulong r = (mn == "inc" ? a.g(m) + 1 : a.g(m) - 1) & K; a.w(m, r); m.flags(mn == "inc" ? 4 : 5, 0, 0, r, n); m.c = c; });
                case "not": return does(m => a.w(m, ~a.g(m) & K)); case "neg": return does(m => { ulong x = a.g(m), r = 0 - x & K; a.w(m, r); m.flags(1, 0, x, r, n); });
                case "shl": case "sal": case "shr": case "sar": case "rol": case "ror": return does(m => {
                    int c = (int)((O.Length > 1 ? b.g(m) : 1) & (n == 8 ? 63u : 31u)), w = 8 * n; ulong x = a.g(m), r; bool cf; if (c == 0) { a.w(m, x); return; }
                    if (mn is "rol" or "ror") { c %= w; r = c == 0 ? x : (mn == "rol" ? x << c | x >> (w - c) : x >> c | x << (w - c)) & K; a.w(m, r); return; }
                    if (mn is "shl" or "sal") { r = c >= w ? 0 : x << c & K; cf = c <= w && (x >> (w - c) & 1) != 0; } else if (mn == "shr") { r = c >= w ? 0 : x >> c; cf = c <= w && (x >> (c - 1) & 1) != 0; } else { long v = sx(x, n); r = (ulong)(v >> Math.Min(c, 63)) & K; cf = (v >> Math.Min(c - 1, 63) & 1) != 0; }
                    a.w(m, r); bool sg = (r >> top & 1) != 0; m.raw(cf, r == 0, sg, mn == "shr" ? (x >> top & 1) != 0 : sg != cf, even(r));
                });
                case "imul" when O.Length > 1: {
                    bool three = O.Length > 2; Place c = three ? O[2] : a; return does(m => { Int128 p = (Int128)sx(b.g(m), b.n) * sx(c.g(m), c.n); ulong r = (ulong)(long)(p & (Int128)ulong.MaxValue) & K; a.w(m, r); bool o = sx(r, n) != p; m.raw(o, r == 0, (r >> top & 1) != 0, o, false); });
                }
                case "imul": case "mul": return does(m => {
                    ulong x = a.g(m); U p = mn == "imul" ? (U)((Int128)sx(x, n) * sx(m.r[0], n)) : (U)x * (m.r[0] & K); if (n == 1) { m.r[0] = m.r[0] & ~0xffffUL | (ulong)(p & 0xffff); return; }
                    m.r[0] = (ulong)(p & K); m.r[2] = (ulong)(p >> (8 * n) & K); bool c = m.r[2] != 0; m.raw(c, false, false, c, false);
                });
                case "div": case "idiv": return does(m => {
                    if (n == 1) throw new Unknown("div8"); ulong x = a.g(m); if (x == 0) throw new Halt("div0"); U d = (U)(m.r[2] & K) << (8 * n) | m.r[0] & K;
                    if (mn == "div") { m.r[0] = (ulong)(d / x & K); m.r[2] = (ulong)(d % x); return; }
                    Int128 v = (Int128)d; if (n < 8 && (d >> (16 * n - 1) & 1) != 0) v -= (Int128)1 << (16 * n); Int128 y = sx(x, n), q = v / y, s = v - q * y; m.r[0] = (ulong)((U)q & K); m.r[2] = (ulong)((U)s & K);
                });
                case "xchg": return does(m => { ulong x = a.g(m), y = b.g(m); a.w(m, y); b.w(m, x); }); case "xadd": return does(m => { ulong x = a.g(m), y = b.g(m), r = x + y & K; b.w(m, x); a.w(m, r); m.flags(2, x, y, r, n); });
                case "cmpxchg": return does(m => { ulong x = a.g(m), c = m.r[0] & K; m.flags(1, c, x, c - x & K, n); if (x == c) a.w(m, b.g(m)); else m.r[0] = n >= 4 ? x : m.r[0] & ~K | x; });
                case "bt": case "bts": case "btr": case "btc": return does(m => { ulong x = a.g(m); int k = (int)(b.g(m) % (ulong)(8 * n)); bool z = m.cond("e"); if (mn != "bt") a.w(m, mn == "bts" ? x | 1UL << k : mn == "btr" ? x & ~(1UL << k) : x ^ 1UL << k); m.raw((x >> k & 1) != 0, z, false, false, false); });
                case "bsf": case "bsr": return does(m => { ulong x = b.g(m); if (x != 0) a.w(m, (ulong)(mn == "bsf" ? System.Numerics.BitOperations.TrailingZeroCount(x) : 63 - System.Numerics.BitOperations.LeadingZeroCount(x))); m.raw(false, x == 0, false, false, false); });
                case "bswap": return does(m => a.w(m, n == 8 ? System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(a.g(m)) : System.Buffers.Binary.BinaryPrimitives.ReverseEndianness((uint)a.g(m))));
                case "popcnt": return does(m => { ulong r = (ulong)System.Numerics.BitOperations.PopCount(b.g(m)); a.w(m, r); m.raw(false, r == 0, false, false, false); }); case "rdtsc": return does(m => { m.tsc++; m.r[0] = m.tsc * 1000; m.r[2] = 0; });
                case "jmp": {
                    if (a.imm) { ulong t = (ulong)i.ops[0].val; return inside(t) ? _ => t : m => { m.call(t); throw new Halt("ret"); }; }
                    return m => { ulong v = a.g(m); if (inside(v)) return v; m.call(v); throw new Halt("ret"); };
                }
                case "call": { if (a.imm) { ulong t = (ulong)i.ops[0].val; return does(m => m.call(t)); } bool rip = i.ops[0].k == "m" && i.ops[0].@base == "rip"; return does(m => m.call(rip ? a.a!(m) : a.g(m))); }
                case "stosb": case "stosw": case "stosd": case "stosq": case "movsb": case "movsw": case "movsq": case "movsd" when !vec: {
                    int z = mn[4] switch { 'b' => 1, 'w' => 2, 'd' => 4, _ => 8 }; return does(m => { ulong c = i.rep ? m.r[1] : 1; if (c > 4096) throw new Halt("long"); for (ulong k = 0; k < c; k++) { m.wr(m.r[7], z, mn[0] == 's' ? m.r[0] : m.rd(m.r[6], z)); m.r[7] += (ulong)z; if (mn[0] == 'm') m.r[6] += (ulong)z; } if (i.rep) m.r[1] = 0; });
                }
                case "movaps": case "movups": case "movdqa": case "movdqu": case "movapd": case "movupd": case "movntps": case "movntdq": return does(m => a.wx(m, b.gx(m)));
                case "movss": case "movsd": case "movd": case "movq": {
                    int z = mn is "movss" or "movd" ? 4 : 8; U w = mask(z); if (a.xmm && b.xmm && mn is "movss" or "movsd" && a.xmm && b.xmm) return does(m => a.wx(m, a.gx(m) & ~w | b.gx(m) & w)); return does(m => a.wx(m, b.gx(m) & w));
                }
                case "movlhps": return does(m => a.wx(m, a.gx(m) & LOW | (b.gx(m) & LOW) << 64)); case "movhlps": return does(m => a.wx(m, a.gx(m) >> 64 << 64 | b.gx(m) >> 64));
                case "movlps": case "movlpd": return a.xmm ? does(m => a.wx(m, a.gx(m) >> 64 << 64 | b.gx(m) & LOW)) : does(m => a.w(m, b.g(m))); case "movhps": case "movhpd": return a.xmm ? does(m => a.wx(m, a.gx(m) & LOW | (b.gx(m) & LOW) << 64)) : does(m => a.w(m, (ulong)(b.gx(m) >> 64)));
                case "xorps": case "pxor": case "xorpd": return does(m => a.wx(m, a.gx(m) ^ b.gx(m))); case "andps": case "pand": case "andpd": return does(m => a.wx(m, a.gx(m) & b.gx(m))); case "orps": case "por": case "orpd": return does(m => a.wx(m, a.gx(m) | b.gx(m)));
                case "andnps": case "pandn": case "andnpd": return does(m => a.wx(m, ~a.gx(m) & b.gx(m)));
                case "comiss": case "ucomiss": return does(m => { float x = f4(a.g(m)), y = f4(b.g(m)); bool u = float.IsNaN(x) || float.IsNaN(y); m.raw(u || x < y, u || x == y, false, false, u); }); case "comisd": case "ucomisd": return does(m => { double x = f8(a.g(m)), y = f8(b.g(m)); bool u = double.IsNaN(x) || double.IsNaN(y); m.raw(u || x < y, u || x == y, false, false, u); });
                case "cvttss2si": return does(m => a.w(m, whole(f4(b.g(m)), n))); case "cvttsd2si": return does(m => a.w(m, whole(f8(b.g(m)), n))); case "cvtss2si": return does(m => a.w(m, whole(Math.Round(f4(b.g(m)), MidpointRounding.ToEven), n)));
                case "cvtsi2ss": return does(m => a.wx(m, a.gx(m) >> 32 << 32 | b4((float)sx(b.g(m), b.n)))); case "cvtsi2sd": return does(m => a.wx(m, a.gx(m) >> 64 << 64 | b8(sx(b.g(m), b.n))));
                case "cvtss2sd": return does(m => a.wx(m, a.gx(m) >> 64 << 64 | b8(f4(b.g(m))))); case "cvtsd2ss": return does(m => a.wx(m, a.gx(m) >> 32 << 32 | b4((float)f8(b.g(m)))));
                case "cvtps2pd": return does(m => { U v = b.gx(m); a.wx(m, new U(b8(f4(lane(v, 1))), b8(f4(lane(v, 0))))); }); case "cvtpd2ps": return does(m => { U v = b.gx(m); a.wx(m, four(b4((float)f8((ulong)(v & LOW))), b4((float)f8((ulong)(v >> 64))), 0, 0)); });
                case "cvtdq2ps": return does(m => a.wx(m, each(b.gx(m), 0, 4, (x, _) => b4((float)(int)x)))); case "cvttps2dq": return does(m => a.wx(m, each(b.gx(m), 0, 4, (x, _) => whole(f4(x), 4)))); case "cvtdq2pd": return does(m => { U v = b.gx(m); a.wx(m, new U(b8((int)lane(v, 1)), b8((int)lane(v, 0)))); });
                case "shufps": case "pshufd": { int k = (int)i.ops[2].val; return does(m => { U H = b.gx(m), L = mn == "shufps" ? a.gx(m) : H; a.wx(m, four(lane(L, k & 3), lane(L, k >> 2 & 3), lane(H, k >> 4 & 3), lane(H, k >> 6 & 3))); }); }
                case "unpcklps": case "punpckldq": return does(m => { U x = a.gx(m), y = b.gx(m); a.wx(m, four(lane(x, 0), lane(y, 0), lane(x, 1), lane(y, 1))); }); case "unpckhps": case "punpckhdq": return does(m => { U x = a.gx(m), y = b.gx(m); a.wx(m, four(lane(x, 2), lane(y, 2), lane(x, 3), lane(y, 3))); });
                case "shufpd": { int k = (int)i.ops[2].val; return does(m => { U x = a.gx(m), y = b.gx(m); a.wx(m, ((k & 1) != 0 ? x >> 64 : x & LOW) | ((k & 2) != 0 ? y >> 64 : y & LOW) << 64); }); }
                case "punpckhqdq": case "unpckhpd": return does(m => a.wx(m, a.gx(m) >> 64 | b.gx(m) >> 64 << 64)); case "pshufb": return does(m => { U v = a.gx(m), k = b.gx(m), r = 0; for (int j = 0; j < 16; j++) { int q = (int)(uint)(k >> 8 * j & 0xff); if (q < 128) r |= (v >> 8 * (q & 15) & 0xff) << 8 * j; } a.wx(m, r); });
                case "punpcklqdq": case "unpcklpd": return does(m => a.wx(m, a.gx(m) & LOW | (b.gx(m) & LOW) << 64)); case "movmskpd": return does(m => { U v = b.gx(m); a.w(m, (ulong)(v >> 63 & 1) | (ulong)(v >> 127) << 1); }); case "movmskps": return does(m => { U v = b.gx(m); ulong r = 0; for (int j = 0; j < 4; j++) r |= (ulong)(lane(v, j) >> 31) << j; a.w(m, r); });
                case "psrldq": return does(m => { int c = (int)Math.Min(b.g(m), 16); a.wx(m, c == 16 ? 0 : a.gx(m) >> (8 * c)); }); case "pslldq": return does(m => { int c = (int)Math.Min(b.g(m), 16); a.wx(m, c == 16 ? 0 : a.gx(m) << (8 * c)); });
                case "pinsrw": { int k = 16 * ((int)i.ops[2].val & 7); return does(m => a.wx(m, a.gx(m) & ~((U)0xffff << k) | (U)(b.g(m) & 0xffff) << k)); } case "pextrw": { int k = 16 * ((int)i.ops[2].val & 7); return does(m => a.w(m, (ulong)(b.gx(m) >> k & 0xffff))); }
            }
            if (mn.StartsWith("set")) { string c = mn[3..]; return does(m => a.w(m, m.cond(c) ? 1u : 0u)); } if (mn.StartsWith("cmov")) { string c = mn[4..]; return does(m => { ulong v = b.g(m); a.w(m, m.cond(c) ? v : a.g(m)); }); }
            if (mn[0] == 'j' && a.imm && mn is not ("jrcxz" or "jecxz")) { string c = mn[1..]; ulong t = (ulong)i.ops[0].val; return inside(t) ? m => m.cond(c) ? t : 0 : m => { if (!m.cond(c)) return 0; m.call(t); throw new Halt("ret"); }; }
            if (ARITH.Match(mn) is { Success: true } q1) {
                string o = q1.Groups[1].Value; switch (q1.Groups[2].Value) {
                    case "ss": return does(m => a.wx(m, a.gx(m) >> 32 << 32 | b4(fold(o, f4(a.g(m)), f4(b.g(m)))))); case "sd": return does(m => a.wx(m, a.gx(m) >> 64 << 64 | b8(fold(o, f8(a.g(m)), f8(b.g(m))))));
                    case "ps": return does(m => a.wx(m, each(a.gx(m), b.gx(m), 4, (x, y) => b4(fold(o, f4(x), f4(y)))))); default: return does(m => a.wx(m, each(a.gx(m), b.gx(m), 8, (x, y) => b8(fold(o, f8(x), f8(y))))));
                }
            }
            if (ROOT.Match(mn) is { Success: true } q2) { string o = q2.Groups[1].Value; return q2.Groups[2].Value switch { "ss" => does(m => a.wx(m, a.gx(m) >> 32 << 32 | b4(root(o, f4(b.g(m)))))), "sd" => does(m => a.wx(m, a.gx(m) >> 64 << 64 | b8(Math.Sqrt(f8(b.g(m)))))), _ => does(m => a.wx(m, each(b.gx(m), 0, 4, (x, _) => b4(root(o, f4(x)))))) }; }
            if (COMPARE.Match(mn) is { Success: true } q3) { string o = q3.Groups[1].Value; return q3.Groups[2].Value switch { "ss" => does(m => a.wx(m, a.gx(m) >> 32 << 32 | (test(o, f4(a.g(m)), f4(b.g(m))) ? 0xffffffffu : 0u))), "sd" => does(m => a.wx(m, a.gx(m) >> 64 << 64 | (test(o, f8(a.g(m)), f8(b.g(m))) ? LOW : 0))), "pd" => does(m => a.wx(m, each(a.gx(m), b.gx(m), 8, (x, y) => test(o, f8(x), f8(y)) ? ulong.MaxValue : 0UL))), _ => does(m => a.wx(m, each(a.gx(m), b.gx(m), 4, (x, y) => test(o, f4(x), f4(y)) ? 0xffffffffu : 0u))) }; }
            if (SHIFT.Match(mn) is { Success: true } q4) { int z = q4.Groups[2].Value switch { "w" => 2, "d" => 4, _ => 8 }; string o = q4.Groups[1].Value; return does(m => { int c = (int)(b.g(m) & 0xff); a.wx(m, each(a.gx(m), 0, z, (x, _) => o == "sra" ? (ulong)(sx(x, z) >> Math.Min(c, 8 * z - 1)) : c >= 8 * z ? 0 : o == "sll" ? x << c : x >> c)); }); }
            if (PACKED.Match(mn) is { Success: true } q5) { int z = q5.Groups[2].Value switch { "b" => 1, "w" => 2, "d" => 4, _ => 8 }; string o = q5.Groups[1].Value; return does(m => a.wx(m, each(a.gx(m), b.gx(m), z, (x, y) => o switch { "add" => x + y, "sub" => x - y, "cmpeq" => x == y ? ulong.MaxValue : 0, _ => sx(x, z) > sx(y, z) ? ulong.MaxValue : 0 }))); }
            if (UNPACK.Match(mn) is { Success: true } q6) { int z = q6.Groups[2].Value == "bw" ? 1 : 2, s = q6.Groups[1].Value == "l" ? 0 : 64; return does(m => { ulong x = (ulong)(a.gx(m) >> s & LOW), y = (ulong)(b.gx(m) >> s & LOW); U o = 0; for (int j = 0; j < 8; j += z) o |= ((U)(x >> (8 * j) & mask(z)) | (U)(y >> (8 * j) & mask(z)) << (8 * z)) << (16 * j); a.wx(m, o); }); }
            if (mn == "packssdw") return does(m => { U x = a.gx(m), y = b.gx(m), o = 0; for (int j = 0; j < 8; j++) o |= (U)(ushort)(short)Math.Clamp((int)lane(j < 4 ? x : y, j & 3), -32768, 32767) << (16 * j); a.wx(m, o); });
            throw new Unknown(mn);
        }
    }

    // ------------------------------------------------------------------------------------------------ comparison
    static bool odd(uint a) => a is 0x7fc00000 or 0xffc00000 or 0x7f800000 or 0xff800000 or 0x7fc00bad;
    static bool close(uint a, uint b) {
        if (a == b || odd(a) || odd(b)) return true; double x = f4(a), y = f4(b); if (double.IsNaN(x) || double.IsNaN(y)) return double.IsNaN(x) && double.IsNaN(y); if (x == y) return true; if (double.IsInfinity(x) || double.IsInfinity(y)) return false;
        if (Math.Abs(x) < 1e-30 && Math.Abs(y) < 1e-30) return a is 0 or 0x80000000 || b is 0 or 0x80000000; return Math.Abs(x - y) <= 2e-3 * Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), 1e-3);
    }
    static bool frame(ulong v) => LO <= v && v < HI;
    static byte[]? known(Part[] own, ulong v) { foreach (var P in new[] { own, program() }) foreach (var q in P) if (q.lo <= v && v < q.hi) { long o = (long)(v - q.lo); return o >= q.data.Length ? [] : q.data.AsSpan((int)o, (int)Math.Min(16, q.data.Length - o)).ToArray(); } return null; }
    static bool same(Part[] own, ulong? p, ulong? q) {
        if (p is not { } a || q is not { } b || a == b || frame(a) && frame(b)) return true;
        if (known([], a) is { } x && known(own, b) is { } y) { int i = Array.IndexOf(x, (byte)0), j = Array.IndexOf(y, (byte)0); if (i < 0) i = x.Length; if (j < 0) j = y.Length; return x.AsSpan().SequenceEqual(y) || i > 1 && x.AsSpan(0, i).SequenceEqual(y.AsSpan(0, j)); }
        return unchecked(close((uint)a, (uint)b) && close((uint)(a >> 32), (uint)(b >> 32)));
    }
    static string? stores(Part[] own, Mach p, Mach q, Dictionary<ulong, (ulong was, ulong now)> s, Dictionary<ulong, (ulong was, ulong now)> t) {
        foreach (var (k, v) in s) { if (t.TryGetValue(k, out var w)) { if (!same(own, v.now, w.now)) return $"[{k:x}] {v.now:x} / {w.now:x}"; } else if (v.was != v.now && !same(own, v.now, v.was)) return $"[{k:x}] {v.now:x} / not written"; }
        foreach (var (k, w) in t) if (!s.ContainsKey(k) && w.was != w.now && !same(own, w.was, w.now)) return $"[{k:x}] not written / {w.now:x}"; return null;
    }
    static ulong width(string t) => t switch { "u1" or "s1" or "bool" => 0xff, "u2" or "s2" => 0xffff, "u4" or "s4" => 0xffffffff, _ => ulong.MaxValue };
    /// <summary>the first difference of two runs, null: none</summary>
    static string? differ(Part[] own, Mach p, Mach q, string result, Dictionary<ulong, string[]> protos) {
        int n = Math.Min(p.ev.Count, q.ev.Count); for (int i = 0; i < n; i++) {
            var (s, t) = (p.ev[i], q.ev[i]); if (stores(own, p, q, s.wrote, t.wrote) is { } d) return $"store before call {i}: {d}"; if (s.to != t.to) return $"call {i}: {s.to:x} / {t.to:x}";
            if (!protos.TryGetValue(s.to, out var P)) { if (s.hasthis && t.hasthis && !same(own, s.r[0], t.r[0]) && !close(unchecked((uint)s.r[0]), unchecked((uint)t.r[0]))) return $"this of call {i}: {s.r[0]:x} / {t.r[0]:x}"; continue; }
            for (int j = 0; j < P.Length && P[j] != "..."; j++) {
                string ty = P[j]; if (ty is "f4" or "f8" or "float" or "double") { ulong? x = j < 4 ? s.x[j] : j < 8 ? s.stack[j - 4] : null, y = j < 4 ? t.x[j] : j < 8 ? t.stack[j - 4] : null; if (x is { } u && y is { } v && ty is "f4" or "float" && x is { } u1 && y is { } v1 && !close(unchecked((uint)u1), unchecked((uint)v1))) return $"float argument {j + 1} of call {i}: {u1:x} / {v1:x}"; continue; }
                if (ty.Length > 0 && ty[0] is '_' or 'B' or 'U' or 'V') continue; ulong w = width(ty); ulong? a = j < 4 ? s.r[j] : j < 8 ? s.stack[j - 4] : null, b = j < 4 ? t.r[j] : j < 8 ? t.stack[j - 4] : null; if (a is { } a1 && b is { } b1 && !same(own, a1 & w, b1 & w)) return $"argument {j + 1} of call {i}: {a1 & w:x} / {b1 & w:x}";
            }
        }
        if (p.how == "wild" || q.how == "wild") return null; if (p.how == "limit" || q.how == "limit") return p.how == q.how ? null : $"length: {p.how} / {q.how}"; if (p.how != q.how) return $"end: {p.how} / {q.how}"; if (p.how != "ret") return null;
        if (p.ev.Count != q.ev.Count) return $"calls: {p.ev.Count} / {q.ev.Count}"; if (stores(own, p, q, p.end, q.end) is { } e) return "store: " + e; if (result == "float") return close(unchecked((uint)(p.x[0] & 0xffffffff)), unchecked((uint)(q.x[0] & 0xffffffff))) ? null : "result";
        return result == "" || same(own, p.r[0] & width(result), q.r[0] & width(result)) ? null : $"result: {p.r[0]:x} / {q.r[0]:x}";
    }

    static readonly System.Text.RegularExpressions.Regex PROTO = new(@"^extern ""C"" [\w \*]+? (?:__\w+ )?FUN_([0-9a-f]+)\(([^()]*)\);", System.Text.RegularExpressions.RegexOptions.Multiline), RESULT = new(@"^(?:extern ""C"" )?((?!extern)[A-Za-z_][\w \*]*?)\s*(?:__fastcall |__vectorcall )?(?:[A-Za-z_]\w*::)?rt_fn\w*\s*\(", System.Text.RegularExpressions.RegexOptions.Multiline);

    /// <summary>the code of a function of an object with all it reads from the object, placed at addresses near the program</summary>
    static (Code code, Part[] own)? linked(rccoff.Obj o, string name) {
        if (o.func(name) is not { } f) return null; const long BASE = 0x160000000, STRANGE = 0x170000000; var home = new Dictionary<long, long>(); var todo = new Queue<rccoff.Sec>(); long free = BASE; var strange = new Dictionary<string, long>(); var P = new List<Part>();
        long at(rccoff.Sec s) { if (home.TryGetValue(s.index, out long h)) return h; home[s.index] = h = free; free += (s.data.Count + 0xffff) / 0x10000 * 0x10000 + 0x10000; todo.Enqueue(s); return h; }
        at(f.Item1); while (todo.Count > 0) {
            var s = todo.Dequeue(); long h = home[s.index]; var d = bytes(s.data); foreach (var (off, sym, typ) in s.relocs) {
                var y = o.syms[sym]; long t = y.sec > 0 && !y.name.StartsWith("??_7") ? at(o.secs[y.sec - 1]) + y.value : rccmp._sym_addr(y) ?? (strange.TryGetValue(y.name, out long g) ? g : strange[y.name] = STRANGE + strange.Count * 0x1000); var S = d.AsSpan((int)off); unchecked {
                    if (typ == 1) BitConverter.TryWriteBytes(S, BitConverter.ToInt64(S) + t); else if (typ == 3) BitConverter.TryWriteBytes(S, (int)(BitConverter.ToInt32(S) + t - 0x140000000)); else if (typ is >= 4 and <= 9) BitConverter.TryWriteBytes(S, (int)(BitConverter.ToInt32(S) + t - (h + off + 4 + (typ - 4))));
                    else if (typ == 11 && rcpe.image().section_start(t) is long b) BitConverter.TryWriteBytes(S, (int)(BitConverter.ToInt32(S) + t - b));
                }
            }
            P.Add(new((ulong)h, (ulong)(h + s.data.Count), d));
        }
        var own = P[0]; return (new Code(own.data.AsSpan((int)f.Item2).ToArray(), own.lo + (ulong)f.Item2), P.ToArray());
    }

    /// <summary>the program's function, run once per seed; texts are compared with it</summary>
    public sealed partial class Against {
        readonly Code code; readonly Dictionary<ulong, string[]> protos = new(); readonly string result; readonly List<Mach?> runs = []; public readonly int seeds;
        /// <summary>seeds whose run in the first text was the same: only these count</summary>
        public List<int> good; public string? why;
        public Against(long va, long size, string text, int seeds = 24) {
            this.seeds = seeds; code = new(bytes(rcpe.image().read(va, size)), (ulong)va); foreach (System.Text.RegularExpressions.Match m in PROTO.Matches(text)) protos[Convert.ToUInt64(m.Groups[1].Value, 16)] = m.Groups[2].Value.Trim() is { Length: > 0 } a ? a.Split(',').Select(x => x.Trim()).ToArray() : [];
            string t = RESULT.Matches(text) is { Count: > 0 } R ? R[^1].Groups[1].Value.Trim() : "void"; result = t is "void" or "f8" ? "" : t is "f4" or "float" ? "float" : "usPbf".Contains(t[0]) ? t : ""; good = Enumerable.Range(0, seeds).ToList();
        }
        Mach real(int s) { while (runs.Count <= s) runs.Add(null); return runs[s] ??= new Mach([], (ulong)s, protos).run(code); }
        /// <summary>per seed of S the first difference or null; null: no answer (an unknown instruction, no such function)</summary>
        public List<string?>? differences(rccoff.Obj o, string name, IEnumerable<int> S, bool all) {
            try { if (linked(o, name) is not { } L) return null; var D = new List<string?>(); foreach (int s in S) { var d = differ(L.own, real(s), new Mach(L.own, (ulong)s, protos).run(L.code), result, protos); D.Add(d); if (d is not null && !all) break; } return D; } catch (Unknown e) { why = e.Message; return null; }
        }
        /// <summary>does the text do what the program does, for every seed where the first text did?  No answer counts as yes</summary>
        public bool keeps(rccoff.Obj o, string name) => good.Count == 0 || differences(o, name, good, false) is not { } D || D.All(d => d is null);
        /// <summary>takes the seeds in which this text does the same as the ones to ask</summary>
        public void begin(rccoff.Obj o, string name) { var D = differences(o, name, Enumerable.Range(0, seeds), true); good = D is null ? [] : Enumerable.Range(0, seeds).Where(s => D[s] is null).ToList(); }
    }

    public static void main(Lst<string> argv) {
        if (argv[0] == "pairs") { pairsof(argv[1], System.IO.File.ReadAllText(argv[2])); return; }                                   // rcrun pairs ADDR FILE.cpp: our instructions beside the ones of the machine code that calculate the same
        long va = int64(argv[0], 16); string text = System.IO.File.ReadAllText(argv[1]); var A = new Against(va, rctruth.size_of(argv[0])!.Value, text, argv.Count > 2 ? (int)int64(argv[2]) : 24); var r = rccmp.compile_and_compare(text, rcread.L0_flags(argv[0])[0], va, rctruth.size_of(argv[0])!.Value, "rt_fn");
        var R = rcbatch.run([(0L, text, va, rctruth.size_of(argv[0])!.Value)], rcread.L0_flags(argv[0])[0])[0L]; if (R.obj is null) { print("does not compile", R.err); return; }
        A.differences(R.obj, R.name!, Enumerable.Range(0, A.seeds), true); double t0 = time(); var D = A.differences(R.obj, R.name!, Enumerable.Range(0, A.seeds), true); if (D is null) { print("no answer:", A.why); return; } foreach (int s in Enumerable.Range(0, A.seeds)) if (D[s] is { } d) print($"seed {s}: {d}"); print($"{D.Count(d => d is null)} of {D.Count} the same, {(time() - t0) * 1000:0} ms"); A.early(R.obj, R.name!); t0 = time(); print($"{A.early(R.obj, R.name!)} instructions of the passes in front of the allocator, and loads and stores of the frame, on one side only, {(time() - t0) * 1000:0} ms");
    }
}
