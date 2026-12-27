using System.Runtime.InteropServices;

/// <summary>rcforce: the real compiler with single decisions turned round, to find out which decision the game's code needs.
/// 
/// A copy of the back end gets a stub in front of every yes / no routine (local/c2decomp, about a thousand: PpSsaCanSwapSrcs,
/// NColIsLousyCoverage, GoptCanCopyValue ..).  The stub counts the calls inside the function being compiled and can, for one
/// call, turn the answer round or leave the routine out.  Many copies of one text go into one compiler run, each with another
/// decision turned round, so one trial costs little more than one small compile.  Nothing is modelled: what comes out is the
/// code the compiler makes when it decides otherwise at that place.
/// 
///     record(text, flags)  -> [(routine, call number, answer)] of rt_fn in the order they were made
///     sweep(text, flags, va, size)  -> [(rows, routine, call number, mode)] for every decision, rows against the game's code
/// 
///     rcforce record FILE.cpp|TAG ADDR        the decisions, by routine
///     rcforce sweep TAG ADDR.. [cap=N] [procs=2]      which single turns bring the text closer to the game
///     rcforce args TAG ADDR ROUTINE N         what the routine looked at in that call
/// 
/// Modes: 0 = run it, answer turned round; 1 = not run, answer 0; 2 = not run, answer 1.</summary>
public static unsafe partial class rcforce {
    public static readonly string FN = rcpath.in_project("local/c2decomp/fn");
    /// <summary>folder of the patched copies (another one for trials that must not touch them)</summary>
    public static string OUT = rcpath.in_project("local/patched/force");
    public const long MAXF = 400, SLOTS = 8, LOGMAX = 1 << 20;
    public const string START = "ReadFunction";

    // ---- which routines
    static readonly Rx FILE = re.compile(@"([0-9a-f]{8})_(.+)\.c$"), RETURN = re.compile(@"\breturn\b\s*([^;]*);"),
        HEAD = re.compile(@"^(\w[\w ]*?)\s*\*?\s*(?:\n)?\s*(__\w+)\s*\n?\s*([\w:<>,\*~ ]+?)\s*\(", re.M);

    /// <summary>[(va, name, 1 when the answer is a byte)] of the routines whose decompiled text returns 0 and 1</summary>
    // rcforce.py:45
    public static Lst<(long va, string name, long @byte)> predicates() {
        string p = OUT + "/predicates.json";
        if (File.Exists(p)) return new(Json.load(p).As<Lst<Val>>()!.Select(x => ((long)x[0], (string)x[1], (long)x[2])));
        Lst<(long va, string name, long @byte)> @out = [];
        foreach (var f in listdir(FN)) {
            var m = FILE.match(f);
            if (m is null || m.g(2).StartsWith("FUN_")) continue;
            string t = read(FN + "/" + f);
            var h = HEAD.search(t);
            string ty = h is not null && on(h[1]) ? h.g(1).Words()[-1] : "";
            if (!ty.In("int", "bool", "uchar", "undefined1", "uint", "byte")) continue;
            Counter<string> k = new();
            foreach (var r_ in RETURN.findall(t)) {
                string r = r_.Strip().Strip("()");
                k[r is "0" or "false" or "'\\0'" ? "0" : r is "1" or "true" or "'\\x01'" ? "1" : "v"] += 1;
            }
            if (k["0"] != 0 && k["1"] != 0 || k["v"] != 0 && (k["0"] != 0 || k["1"] != 0))
                @out.Add((int64(m.g(1), 16), m.g(2), ty is "bool" or "uchar" or "undefined1" or "byte" ? 1 : 0));
        }
        Directory.CreateDirectory(OUT);
        save(p, Json.dumps(@out));
        return @out;
    }

    static long u16(byte[] b, long o) => BitConverter.ToUInt16(b, (int)o);
    static long u32(byte[] b, long o) => BitConverter.ToUInt32(b, (int)o);
    static void put32(byte[] b, long o, params ReadOnlySpan<long> v) {
        foreach (long x in v) {
            if (x < 0 || x > 0xffffffff) throw new StructError("argument out of range");
            BitConverter.TryWriteBytes(b.AsSpan((int)o, 4), (uint)x);
            o += 4;
        }
    }

    /// <summary>(directory rva, size, raw offset, set of addresses with an absolute address)</summary>
    // rcforce.py:71
    public static (long, long, long, Set<long>) relocs(byte[] b, long @base) {
        long e = u32(b, 0x3c);
        var (rva, sz) = (u32(b, e + 24 + 96 + 5 * 8), u32(b, e + 24 + 96 + 5 * 8 + 4));
        long o = rccl._va2off(b, @base + rva);
        Set<long> at = []; long p = o;
        while (p < o + sz) {
            var (page, n) = (u32(b, p), u32(b, p + 4));
            if (n == 0) break;
            foreach (long i in range(fdiv(n - 8, 2))) {
                long w = u16(b, p + 8 + 2 * i);
                if (w >> 12 == 3) at.Add(@base + page + (w & 0xfff));
            }
            p += n;
        }
        return (rva, sz, o, at);
    }

    static readonly Rx TARGET = re.compile(@"0x[0-9a-f]+$");

    /// <summary>[(va, name, byte, length of the moved head, bytes of stack arguments)] of the routines that can be hooked</summary>
    // rcforce.py:89
    public static Lst<(long va, string name, long @byte, long k, long args)> heads(Lst<(long va, string name, long @byte)> P, Set<long> at) {
        var md = new Cs(32);
        var rows = c2asm.names().Item1;
        Dict<long, long> size = new(rows.Where(r => r[0].Cut(0, 1) == "1").Select(r => (int64(r[0], 16), int64(r[1]))));
        Lst<(long va, string name, long @byte, long k, long args)> @out = [];
        foreach (var (va, name, @byte) in P) {
            long n = size.Get(va, 0);
            var code = c2asm.read(va, n);
            var I = md.disasm(code, va);
            long k = 0; bool bad = n < 8;
            foreach (var x in I) {
                if (k >= 5) break;
                if (x.mnemonic.At(0) == 'j' || x.mnemonic is "call" or "ret" || x.mnemonic.StartsWith("loop")) bad = true;
                k += x.size;
            }
            if (bad || k < 5 || any(range(-3, 5), j => at.Has(va + j))) continue;                          // an address under the jump itself
            if (any(I, x => x.mnemonic.At(0) == 'j' && TARGET.match(x.op_str) is not null && va < int64(x.op_str, 16) && int64(x.op_str, 16) < va + k)) continue;
            Set<long> r = new(I.Where(x => x.mnemonic == "ret").Select(x => on(x.op_str) ? int64(x.op_str, 16) : 0));
            @out.Add((va, name, @byte, k, r.Count == 1 ? r.Pop() : -1));
        }
        return @out;
    }

    // ---- the patched back end
    // rcforce.py:116
    public partial class Asm {
        public long va;
        public List<byte> b = [];
        public Dict<string, long> lab = new();
        public Lst<(long, string)> fix = [];
        public Lst<long> abs = [];

        // rcforce.py:117
        public Asm(long va) { this.va = va; }

        /// <summary>bytes in hex, then dwords</summary>
        // rcforce.py:120
        public void __call__(string h, params ReadOnlySpan<long> d) {
            b.AddRange(Bytes.FromHex(h).b);
            foreach (long x in d) b.AddRange(BitConverter.GetBytes((uint)(x & 0xffffffff)));
        }

        // rcforce.py:124
        public void label(string n) => lab[n] = b.Count;

        /// <summary>near jump / call to a label (op in hex, 4-byte distance)</summary>
        // rcforce.py:127
        public void j(string op, string n) {
            b.AddRange(Bytes.FromHex(op).b);
            fix.Add((b.Count, n));
            b.AddRange(new byte[4]);
        }

        /// <summary>instruction with an absolute address at its end</summary>
        // rcforce.py:133
        public void a(string h, long addr) {
            b.AddRange(Bytes.FromHex(h).b);
            abs.Add(va + b.Count);
            b.AddRange(U32(addr).b);
        }

        // rcforce.py:139
        public byte[] done() {
            var r = b.ToArray();
            foreach (var (o, n) in fix) I32(lab[n] - o - 4).b.CopyTo(r, o);
            return r;
        }
    }

    /// <summary>the layout of a patched copy: names, stack arguments and addresses of the hooked routines; places of the table and of the
    /// switches in the file; address of the new section, places of the counters and of the log in it</summary>
    public sealed class Lay {
        public Lst<string> names = []; public Lst<long> args = [], va = [];
        public long tab, rec, B, cnt, log, R;
        public Lay() { }
        public Lay(Obj d) {
            Lst<long> L(string k) => new(d.List(k).Select(x => (long)x));
            (names, args, va) = (new(d.List("names").Select(x => (string)x)), L("args"), L("va"));
            (tab, rec, B, cnt, log, R) = (d.Long("tab"), d.Long("rec"), d.Long("B"), d.Long("cnt"), d.Long("log"), d.Long("R"));
        }
        public Obj obj() => new([("names", Val.Of(names)), ("args", Val.Of(args)), ("va", Val.Of(va)), ("tab", tab), ("rec", rec), ("B", B), ("cnt", cnt), ("log", log), ("R", R)]);
    }

    static void copytree(string from, string to) {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(from)) File.Copy(f, to + "\\" + Path.GetFileName(f));
        foreach (var f in Directory.EnumerateDirectories(from)) copytree(f, to + "\\" + Path.GetFileName(f));
    }

    /// <summary>(directory, layout) of the patched copy for one worker</summary>
    // rcforce.py:145
    public static (string, Lay) patched(long slot) {
        string d = (OUT + F("/bin%d", slot)).Replace('/', '\\');
        string lay = OUT + F("/bin%d.json", slot);
        if (Directory.Exists(d) && File.Exists(lay)) return (d, new Lay(Json.obj(lay)));
        var (sdir, _) = rccl.stock();
        if (Directory.Exists(d)) Directory.Delete(d, true);
        Directory.CreateDirectory(OUT);
        copytree(sdir, d);
        var b = File.ReadAllBytes(d + @"\c2.dll");
        long e = u32(b, 0x3c);
        long nsec = u16(b, e + 6);
        long opt = u16(b, e + 20);
        long @base = u32(b, e + 24 + 28);
        var (salign, falign) = (u32(b, e + 24 + 32), u32(b, e + 24 + 36));
        long hdr = u32(b, e + 24 + 60);
        long st = e + 24 + opt;
        if (st + (nsec + 1) * 40 > hdr) throw new SystemExit(1, "no room for another section header");
        long end = max(range(nsec).Select(i => u32(b, st + i * 40 + 12) + max(u32(b, st + i * 40 + 8), u32(b, st + i * 40 + 16))));
        long rva = fdiv(end + salign - 1, salign) * salign;
        var (_, rsz, roff, at) = relocs(b, @base);
        var H = heads(predicates(), at);
        long R = H.Count;
        Dict<string, long> names = new(c2asm.names().Item2.Items.Select(q => (q.v, q.k)));
        long CNT = 0x840;
        long BT = CNT + 4 * R, ARGB = CNT + 8 * R;
        long TAB = CNT + 12 * R;
        long CODE = TAB + MAXF * SLOTS * 8;
        long B = @base + rva;
        var A = new Asm(B + CODE);
        void a(string h, params ReadOnlySpan<long> x) => A.__call__(h, x);
        void later(string h, string n) {                                               // a distance that is filled in at the end
            a(h);
            A.fix.Add((A.b.Count, n));
            a("", 0);
        }
        A.label("common");
        a("9c60fc8b742428"); A.a("bf", B);
        a("64a1240000003b4714"); A.j("0f85", "out");                                   // only the thread that compiles
        a("ff4f1c"); A.j("0f84", "boom");                                              // far more calls than the text ever makes: endless loop
        a("8b84b7", CNT); a("ff84b7", CNT);
        a("837f0c00"); A.j("0f85", "record");
        a("8b17c1e2068d9417", TAB);
        a("b9", SLOTS); a("8d6e01");
        A.label("loop");
        a("392a"); A.j("0f85", "next");
        a("8b5a0489de81e6", 0x3fffffff); a("39c6"); A.j("0f84", "hit");
        A.label("next");
        a("83c20849"); A.j("0f85", "loop");
        A.label("out");
        a("619dc20400");
        A.label("record");
        a("bb", 3L << 30); A.j("e9", "mode");
        A.label("hit");
        a("8d75ff");
        A.label("mode");
        a("c1eb1e83fb01"); A.j("0f84", "skip0"); a("83fb02"); A.j("0f84", "skip1");
        a("8b47048b4c242c894cc740c1e31009f3895cc744ff4704");
        later("8d8f", "retoff");
        a("894c242c"); A.j("e9", "out");
        A.label("skip1");
        a("bb", 1); A.j("e9", "sk");
        A.label("skip0");
        a("31db");
        A.label("sk");
        a("895c241c8b8cb7", ARGB); a("8b54242c8d440c2c8910894708619d"); A.a("8b25", B + 8); a("c3");
        A.label("ret");
        a("509c60fc"); A.a("bf", B);
        a("ff4f048b47048b4cc740894c24248b5cc7440fb7f3c1eb108b44241c83bcb7", BT); a("00"); A.j("0f84", "wide");
        a("0fb6c0");
        A.label("wide");
        a("31c983fb03"); A.j("0f84", "rec");
        a("85c00f94c1894c241c"); A.j("e9", "o2");
        A.label("rec");
        a("85c00f95c1c1e11009f18b47103d", LOGMAX); A.j("0f83", "o2");
        later("898c87", "log");
        a("ff4710");
        A.label("o2");
        a("619dc3");
        A.label("boom");
        a("0f0b");
        A.label("handler");                                                            // the worker's outermost handler: give the function up
        a("8b442404f7400406000000"); A.j("0f85", "search");
        a("57"); A.a("bf", B);
        a("648b0d240000003b4f14"); A.j("0f85", "search1");
        a("837f1800"); A.j("0f84", "search1");
        a("8b4c24108b47248981c40000008b47288981b40000008b472c8981a40000008b47308981a00000008b473489819c000000");
        later("8d87", "recoff");
        a("8981b800000033c05fc3");
        A.label("search1");
        a("5f");
        A.label("search");
        a("33c040c3");
        A.label("recover");                                                            // ReadFunction returns 0: no code for this function
        a("57"); A.a("bf", B);
        a("8b473864a300000000c7471800000000c7470400000000ff473c5f33c0fcc3");
        A.label("fstart");
        a("9c60fc"); A.a("bf", B);
        a("ff07c74710", 0); a("c74704", 0); a("64a124000000894714");
        a("8b4720"); a("89471c");                                                      // calls left
        a("8d442428894724896f28895f2c897730"); a("8b0424894734");
        a("64a100000000894738");
        later("8d8f", "handoff");
        a("894804c7471801000000");
        a("8dbf", CNT); a("b9", R); a("31c0f3ab619dc3");
        // the moved instructions with their addresses, then back into the routine
        void head(long va, long k) {
            A.abs.Extend(range(k).Where(j => at.Has(va + j)).Select(j => A.va + A.b.Count + j).ToArray());
            A.b.AddRange(c2asm.read(va, k).b);
            a("e9", va + k - (B + CODE + A.b.Count + 5));
        }
        Lst<(long, long, long)> jumps = [];
        foreach (var (i, (va, _, _, k_, _)) in enumerate(H)) {
            jumps.Add((va, k_, B + CODE + A.b.Count));
            a("68", i); A.j("e8", "common");
            head(va, k_);
        }
        long sva = names[START];
        var code = c2asm.read(sva, 32);
        long k = 0;
        foreach (var x in new Cs(32).disasm(code, sva)) {
            if (k >= 5) break;
            k += x.size;
        }
        if (any(range(-3, 5), j => at.Has(sva + j))) throw new SystemExit(1, "the start routine cannot be hooked");
        jumps.Add((sva, k, B + CODE + A.b.Count));
        A.j("e8", "fstart");
        head(sva, k);
        long raw = CODE + A.b.Count;
        long LOG = fdiv(raw + 0xfff, 0x1000) * 0x1000;
        Dict<string, string> OFF = new([("retoff", "ret"), ("handoff", "handler"), ("recoff", "recover")]);
        Lst<(long, string)> fix = new(A.fix.Where(f => OFF.Has(f.Item2) || f.Item2 == "log"));
        A.fix = new(A.fix.Where(f => !OFF.Has(f.Item2) && f.Item2 != "log"));
        var body = A.done();
        foreach (var (o_, n) in fix) put32(body, o_, OFF.Has(n) ? CODE + A.lab[OFF[n]] : LOG);
        byte[] sec = [.. new byte[CODE], .. body];
        foreach (var (i, (_, _, @byte, _, s)) in enumerate(H)) {
            put32(sec, BT + 4 * i, @byte);
            put32(sec, ARGB + 4 * i, max(s, 0));
        }
        // relocation directory: the old one with the new places behind it, in a section of its own
        var old = b[(int)roff..(int)(roff + rsz)];
        List<byte> @new = [];
        Dict<long, Lst<long>> pages = new(() => []);
        foreach (long x in A.abs) pages[(x - @base) & ~0xfffL].Add((x - @base) & 0xfff);
        foreach (long pg in sorted(pages)) {
            Lst<long> w = new(sorted(pages[pg]).Select(o => 0x3000 | o));
            if ((w.Count & 1) != 0) w.Add(0);
            @new.AddRange(U32(pg).b);
            @new.AddRange(U32(8 + 2 * w.Count).b);
            foreach (long x in w) @new.AddRange(U16(x).b);
        }
        long rrva = rva + fdiv(LOG + 4 * LOGMAX + salign - 1, salign) * salign;
        // an old relocation inside a moved head changes only filler bytes behind the jump
        long o = rccl._va2off(b, 0x100f2d30);                                          // FinalizeWorkerThreadCount: always one worker
        assert(b[o] == 0x74 && b[o + 1] == 0x38);
        b[o] = 0xeb;
        o = rccl._va2off(b, names["fatal_helper"]);                                    // an internal error of the compiler: an exception instead
        (b[o], b[o + 1]) = (0x0f, 0x0b);
        put32(b, e + 24 + 96 + 10 * 8, 0, 0);                                          // no load configuration: any handler is allowed
        foreach (var (va, n, to) in jumps) {
            o = rccl._va2off(b, va);
            b[o] = 0xe9;
            I32(to - va - 5).b.CopyTo(b, o + 1);
            b.AsSpan((int)o + 5, (int)n - 5).Fill(0xcc);
        }
        List<byte> all = [.. b];
        void pad() { while (all.Count % falign != 0) all.Add(0); }
        pad();
        long raw1 = all.Count;
        all.AddRange(sec);
        pad();
        long raw2 = all.Count;
        all.AddRange(old);
        all.AddRange(@new);
        pad();
        b = [.. all];
        void section(long at_, string name, params ReadOnlySpan<long> v) {             // name, size, rva, raw size, raw place, two pointers, two counts, flags
            var h = new byte[40];
            name.Encode().b.CopyTo(h, 0);
            put32(h, 8, v[0], v[1], v[2], v[3], 0, 0, 0, v[4]);
            h.CopyTo(b, at_);
        }
        section(st + nsec * 40, ".frc", LOG + 4 * LOGMAX, rva, raw2 - raw1, raw1, 0xe0000060);
        if (st + (nsec + 2) * 40 > hdr) throw new SystemExit(1, "no room for the relocation section header");
        long rl = old.Length + @new.Count;
        section(st + (nsec + 1) * 40, ".frl", rl, rrva, b.Length - raw2, raw2, 0x42000040);
        U16(nsec + 2).b.CopyTo(b, e + 6);
        put32(b, e + 24 + 96 + 5 * 8, rrva, rl);
        put32(b, e + 24 + 56, rrva + fdiv(rl + salign - 1, salign) * salign);          // SizeOfImage
        File.WriteAllBytes(d + @"\c2.dll", b);
        var L = new Lay {
            names = new(H.Select(h => h.name)), args = new(H.Select(h => h.args)), va = new(H.Select(h => h.va)), tab = raw1 + TAB, rec = raw1 + 0xc,
            B = B, cnt = CNT, log = LOG, R = R
        };
        save(lay, Json.dumps(L.obj()));
        return (d, L);
    }

    // ---- runs
    [DllImport("kernel32", SetLastError = true)] static extern nint OpenProcess(uint access, int inherit, uint pid);
    [DllImport("kernel32", SetLastError = true)] static extern int K32EnumProcessModulesEx(nint h, nint* M, uint n, uint* got, uint how);
    [DllImport("kernel32", SetLastError = true)] static extern uint K32GetModuleBaseNameW(nint h, nint m, char* name, uint n);
    [DllImport("kernel32", SetLastError = true)] static extern int ReadProcessMemory(nint h, nint a, void* buf, nint n, nint* got);
    [DllImport("kernel32", SetLastError = true)] static extern int CloseHandle(nint h);
    [DllImport("kernel32", SetLastError = true)] static extern uint WaitForSingleObject(nint h, uint ms);
    [DllImport("kernel32", SetLastError = true)] static extern int TerminateProcess(nint h, uint code);
    [DllImport("kernel32", SetLastError = true)] static extern int GetExitCodeProcess(nint h, uint* code);

    /// <summary>number of the function a running compiler is at</summary>
    // rcforce.py:332
    public static long? inside(uint pid, Lay L) {
        nint h = OpenProcess(0x410, 0, pid);
        if (h == 0) return null;
        try {
            nint* M = stackalloc nint[200];
            uint got = 0;
            if (K32EnumProcessModulesEx(h, M, (uint)(200 * sizeof(nint)), &got, 3) == 0) return null;
            char* nm = stackalloc char[300];
            for (int i = 0; i < Math.Min(200, got / sizeof(nint)); i++) {
                nm[0] = '\0';
                K32GetModuleBaseNameW(h, M[i], nm, 300);
                if (new string(nm).ToLowerInvariant() == "c2.dll") {
                    uint v = 0; nint n = 0;
                    if (ReadProcessMemory(h, (nint)(L.B - 0x10000000) + M[i], &v, 4, &n) != 0) return v;
                }
            }
            return null;
        } finally {
            CloseHandle(h);
        }
    }

    /// <summary>(what the compiler said, the object or None, None); a run that does not end: ("timeout", None, number of the function it is at)</summary>
    // rcforce.py:356
    public static (string msg, Bytes? obj, long? at) compile_in(string d, string text, IEnumerable<string> flags, double timeout = 30, Lay? L = null) {
        var env = rccl.stock().Item2.Copy();
        env["PATH"] = d + ";" + env.Get("PATH", "");
        using var T = new rccl.Temp("rcforce-");
        string t = T.path;
        save(t + @"\c.cpp", text, crlf: false);
        Lst<string> args = [d + @"\cl.exe", "/nologo", "/c", "/w", .. flags.Where(f => f != "/w"), .. rccl.INC.Select(i => "/I" + i), "/Fo" + t + @"\c.obj", t + @"\c.cpp"];
        var (h, pid) = rccl.start(args, env, t, t + @"\out.txt", 0);
        try {
            if (WaitForSingleObject(h, (uint)(timeout * 1000)) != 0) {
                long? f = L is not null ? inside(pid, L) : null;
                TerminateProcess(h, 1);
                WaitForSingleObject(h, 0xffffffff);
                return ("timeout", null, f);
            }
            uint code = 0;
            GetExitCodeProcess(h, &code);
            string o = t + @"\c.obj";
            return (readBytes(t + @"\out.txt").Utf8(), File.Exists(o) && code == 0 ? readBytes(o) : null, null);
        } finally {
            CloseHandle(h);
        }
    }

    // rcforce.py:378
    public static string copies(string text, long n) {
        var (h, b) = rcbatch.parts(text);
        Lst<string> head = [];
        foreach (var ln in h)
            if (!head.Contains(ln)) head.Add(ln);
        string b0 = b;
        b = rcbatch._EXT.sub(m => b0.Cut(m.end()).SplitBy("\n", 1)[0].Contains(';') ? "extern " : "", b);
        return "\n".Join(head) + "\n" + "".Join(range(n).Select(i => F("namespace N%d_ {\n%s\n}\n", i, b)));
    }

    /// <summary>end compilers of this copy that a killed run has left behind (only programs in this directory)</summary>
    // rcforce.py:388
    public static void free(string d) {
        string cmd = "Get-CimInstance Win32_Process -Filter \"name='cl.exe'\" | Where-Object { $_.ExecutablePath -like '" + d.Replace("/", "\\") + "*' } | " +
            "ForEach-Object { Stop-Process -Id $_.ProcessId -Force; $_.ProcessId }";
        run(["powershell", "-NoProfile", "-Command", cmd]);
        Thread.Sleep(500);
    }

    /// <summary>table: {number of the function in the run: [(routine index, call number, mode)]}</summary>
    // rcforce.py:396
    public static void write(string d, Lay L, Dict<long, Lst<(long, long, long)>> table, long rec = 0, long left = 0x7fffffff) {
        var t = new byte[MAXF * SLOTS * 8];
        foreach (var (f_, X) in table.Items)
            foreach (var (i, (r, n, m)) in enumerate(X.Cut(null, SLOTS))) put32(t, (f_ * SLOTS + i) * 8, r + 1, n | m << 30);
        FileStream open() => new(d + @"\c2.dll", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        FileStream f;
        try {
            f = open();
        } catch (Exception e) when (e is UnauthorizedAccessException || e is IOException && (e.HResult & 0xffff) is 5 or 32 or 33) {
            free(d);
            f = open();
        }
        using (f) {
            f.Seek(L.rec, SeekOrigin.Begin);
            f.Write(U32(rec));
            f.Seek(L.rec + 0x14, SeekOrigin.Begin);
            f.Write(U32(left));
            f.Seek(L.tab, SeekOrigin.Begin);
            f.Write(t);
        }
    }

    /// <summary>({number: function name}, {number: [(routine index, answer)]}, layout, what the run gave) of a run with n copies of the text</summary>
    // rcforce.py:416
    public static (Dict<long, string>, Dict<long, Lst<(long, long)>>, Lay, Obj) record(string text, IEnumerable<string> flags, long n = 1, long slot = 0, bool log = true) {
        var (d, L) = patched(slot);
        write(d, L, new(), log ? 1 : 0);
        var t = new rctrace.Tracer();
        var keep = rccl.bin_dir_as;
        var env = rccl.stock().Item2.Copy();
        env["PATH"] = d + ";" + env.Get("PATH", "");
        Dict<long, string> names = new(); Dict<long, Lst<(long, long)>> logs = new();
        long at = 0;

        void grab(rctrace.Tracer t) {
            if (at == 0 || !log) return;
            long B = L.B + t.delta;
            long k = t.u32(B + 0x10);
            var m = k != 0 ? t.mem(B + L.log, 4 * k) : Bytes.Empty;
            logs[at] = new(range(k).Select(i => m.U32(4 * i)).Select(x => (x & 0xffff, x >> 16 & 1)));
        }

        void enter(rctrace.Tracer t, rctrace.Ctx c) {
            grab(t);
            at += 1;
            names[at] = t.cstr(t.u32(c.ecx + 4), 400);
        }
        t.on(START, enter);
        t.on("DoMultithreadedCompilation", enter: (Func<rctrace.Tracer, rctrace.Ctx, Val>?)null, leave: (t, c, s) => grab(t));
        rccl.bin_dir_as = (patch, extra) => (d, env);
        Obj r;
        try {
            r = t.run(n != 0 ? copies(text, n) : text, flags, want_obj: true);
        } finally {
            rccl.bin_dir_as = keep;
            write(d, L, new(), 0);
        }
        return (names, logs, L, r);
    }

    static readonly Rx COPY = re.compile(@"@N(\d+)_@@");

    // rcforce.py:452
    public static long? copy_of(string name) {
        var m = COPY.search(name);
        return m is not null && name.SplitBy("@", 1)[0].Contains("rt_fn") ? int64(m.g(1)) : null;
    }

    /// <summary>rows of the text against the game's code for every trial (a list of (routine index, call number, mode));
    /// None = the compiler gave the function up</summary>
    // rcforce.py:457
    public static Lst<long?> trials(string text, Lst<string> flags, long va, long size, Lst<Lst<(long, long, long)>> T, long slot = 0, long left = 0x7fffffff, long per = 60, double? secs = null, Obj? stat = null) {
        var (d, L) = patched(slot);
        var G = rcbatch.game(va, size);
        Lst<long?> @out = new(T.Select(_ => (long?)null));
        var st = stat ?? new Obj();
        Lst<Lst<long>> todo = new(range(0, T.Count, per).Select(i => list(range(i, min(i + per, T.Count)))));
        Dict<long, Dict<long, long>> order = new();
        while (on(todo)) {
            var X = todo.Pop();
            long n = X.Count;
            string src = copies(text, n);
            if (!order.Has(n)) {                                                       // number of the copy compiled as the k-th function
                var nm_ = record(text, flags, n, slot, false).Item1;
                order[n] = new(nm_.Items.Where(q => copy_of(q.v) is not null).Select(q => (copy_of(q.v)!.Value, q.k)));
            }
            double t0;
            if (secs is null) {                                                        // time without any turned decision
                write(d, L, new(), 0);
                t0 = time();
                compile_in(d, src, flags, 60);
                secs = 2 + 6 * (time() - t0);
                st["base_s"] = round(time() - t0, 2);
            }
            write(d, L, new(enumerate(X).Select(q => (order[n][q.i], T[q.x]))), 0, left);
            t0 = time();
            var (msg, obj, stuck) = compile_in(d, src, flags, secs.Value, L);
            st["runs"] = st.Long("runs", 0) + 1;
            st["sec"] = (st.TryGet("sec", out var was) ? (double)was : 0) + time() - t0;
            if (msg == "timeout") {
                st["loops"] = st.Long("loops", 0) + 1;
                Lst<long> at = new(range(n).Where(i => order[n][i] == stuck));
                if (on(at)) {                                                          // that one never ends; the others once more
                    X = X.Cut(null, at[0]) + X.Cut(at[0] + 1);
                    if (on(X)) todo.Add(X);
                    continue;
                }
            }
            if (obj is null) {
                st["bad"] = st.Long("bad", 0) + 1;
                if (n > 1) todo.Extend([X.Cut(null, fdiv(n, 2)), X.Cut(fdiv(n, 2))]);
                continue;
            }
            var O = new rccoff.Obj(obj);
            Dict<long, string> nm = new(O.syms.Values.Where(s => s.sec > 0 && copy_of(s.name ?? "") is not null && !s.name!.Contains('$')).Select(s => (copy_of(s.name)!.Value, s.name)));
            foreach (var (i, x) in enumerate(X))
                if (nm.Has(i))
                    try {
                        @out[x] = rccmp.compare(G, rcbatch.code(O, nm[i], va)!, O).rows;
                    } catch (Exception e) {                                            // code that cannot be decoded
                        st["code"] = str(e);
                    }
        }
        return @out;
    }

    /// <summary>[(rows, routine, call number, answer, mode)] with fewer rows than the text itself, best first; and the base</summary>
    // rcforce.py:510
    public static (Lst<(long, string, long, long, long)>, long?) sweep(string text, Lst<string> flags, long va, long size, long cap = 6, long slot = 0, Obj? stat = null, Lst<string>? only = null) {
        var (names, log, L, _) = record(text, flags, 1, slot);
        long k = next(names.Items.Where(q => copy_of(q.v) == 0)).k;
        Counter<long> seen = new(); Dict<long, Lst<(long, long)>> D = new(() => []);
        foreach (var (x, a) in log[k]) {
            seen[x] += 1;
            D[x].Add((seen[x], a));
        }
        Lst<Lst<(long, long, long)>> T = [[]];
        foreach (var (x, V_) in D.Items) {
            var V = V_;
            if (on(only) && !only!.Contains(L.names[x])) continue;
            if (V.Count > cap) {                                                       // both answers, spread over the function
                Lst<Lst<(long, long)>> A = new(new long[] { 0, 1 }.Select(a => new Lst<(long, long)>(V_.Where(v => v.Item2 == a))));
                V = [];
                foreach (var (i, a) in enumerate(A)) {
                    long m = max(fdiv(cap, 2), cap - A[1 - i].Count);
                    V.Extend(a.Count <= m ? a : new Lst<(long, long)>(range(m).Select(j => a[fdiv(j * (a.Count - 1), max(m - 1, 1))])));
                }
            }
            T.Extend(V.Select(v => new Lst<(long, long, long)> { (x, v.Item1, 0) }));
        }
        var res = trials(text, flags, va, size, T, slot, 20 * log[k].Count + 10000, stat: stat);
        Dict<(long, long), long> ans = new(D.Items.SelectMany(q => q.v.Select(v => ((q.k, v.Item1), v.Item2))));
        long? @base = res[0];
        Lst<(long, string, long, long, long)> @out = [];
        foreach (var (t, q) in zip(T.Cut(1), res.Cut(1)))
            if (q is not null && @base is not null && q < @base) @out.Add((q.Value, L.names[t[0].Item1], t[0].Item2, ans[(t[0].Item1, t[0].Item2)], t[0].Item3));
        stat?.Update([("base", @base), ("decisions", log[k].Count), ("trials", T.Count - 1), ("crash", count(res.Cut(1), q => q is null)), ("same", count(res.Cut(1), q => q == @base))]);
        return (sorted(@out), @base);
    }

    /// <summary>the best stored text of the reader: (rows, text, flags, size)</summary>
    // rcforce.py:540
    public static (long rows, string text, Lst<string>? flags, long? size)? stored(string tags, string addr) {
        (long, string, Lst<string>?, long?)? best = null;
        foreach (var t in tags.SplitBy(",")) {
            string p = rcpath.in_project("runs/low/" + t + ".jsonl");
            if (!File.Exists(p)) p = rcpath.in_project("runs/" + t + ".jsonl");
            foreach (var l in lines(p)) {
                if (!l.Contains(addr)) continue;
                var r = Json.loads(l).As<Obj>()!;
                var n = r.TryGet("rows", out var q) ? q : r.Get("best_rows");
                if (r.Str("addr") == addr && on(r.Get("text")) && !n.IsNone && (best is null || (long)n < best.Value.Item1)) {
                    var f = r.Get("flags");
                    best = ((long)n, r.Str("text"), f.IsStr ? ((string)f).Words() : f.IsNone ? null : rcprint.texts(f), r.Opt("size"));
                }
            }
        }
        return best;
    }

    // rcforce.py:558
    public static Obj one(Val a) {
        string addr = (string)a[0], tags = (string)a[1]; long cap = (long)a[2], slot = (long)a[3];
        if (stored(tags, addr) is not { } b) return new([("addr", addr), ("err", "no text")]);
        long size = on(b.size) ? b.size!.Value : rctruth.size_of(addr)!.Value;
        Lst<string> flags = new(on(b.flags) ? b.flags! : rcread.L0_flags(addr)[0]);
        Obj st = new();
        double t0 = time();
        Lst<(long, string, long, long, long)> @out;
        try {
            (@out, _) = sweep(b.text, flags, int64(addr, 16), size, cap, slot, st);
        } catch (Exception e) when (e is not SystemExit) {
            return new([("addr", addr), ("err", F("%s(%r)", errname(e), e.Message) + F("%s\n%s: %s\n", e.StackTrace, errname(e), e.Message).Cut(-500))]);
        }
        st.Update([("addr", addr), ("size", size), ("stored", b.rows), ("out", Val.Of(@out)), ("wall", round(time() - t0, 1))]);
        return st;
    }

    /// <summary>[one(w) for w in W], every slot in a process of its own; the slots work side by side</summary>
    static IEnumerable<Obj> spread(Lst<(string, string, long, long)> W, long n) {
        var Q = range(n).Select(_ => new System.Collections.Concurrent.BlockingCollection<(Obj? r, Exception? e)>()).ToArray();
        foreach (long s in range(n))
            new Thread(() => {
                try {
                    foreach (var v in Pool.map("rcforce.one", W.Where(w => w.Item4 == s).Select(w => (object?)w), 1)) Q[s].Add((v.As<Obj>(), null));
                } catch (Exception e) {
                    Q[s].Add((null, e));
                }
            }) { IsBackground = true }.Start();
        foreach (var w in W) {
            var (r, e) = Q[w.Item4].Take();
            yield return r ?? throw e!;
        }
    }

    // rcforce.py:577
    public static void main(Lst<string> argv) {
        if (argv[0] == "build") {
            var (d, L) = patched(argv.Count > 1 ? int64(argv[1]) : 0);
            print("hooked", L.R, "of", predicates().Count, "routines in", d);
            return;
        }
        if (argv[0] == "record") {
            string text = read(argv[1]);
            double t0 = time();
            var (names, log, L, r) = record(text, ["/O2", "/GS-", "/MD", "/EHsc", "/GR"], argv.Count > 2 ? int64(argv[2]) : 1);
            print("rc", r["rc"], r.Str("out").Cut(-200), F("%.1f s", time() - t0));
            foreach (long k in sorted(log)) {
                Counter<string> c = new(log[k].Select(x => L.names[x.Item1]));
                print("function", k, names[k], "decisions", log[k].Count, "routines", c.Count, c.MostCommon(12));
            }
            return;
        }
        if (argv[0] == "sweep") {
            Dict<string, string> kv = new(argv.Where(x => x.Contains('=')).Select(x => x.SplitBy("=", 1)).Select(x => (x[0], x[1])));
            Lst<string> A = new(argv.Cut(2).Where(x => !x.Contains('=')));
            string? @out = kv.Get("out");
            using var f = on(@out) ? writer(OUT + "/" + @out + ".jsonl", more: true) : null;
            long n = int64(kv.Get("procs", "1"));
            Lst<(string, string, long, long)> W = new(enumerate(A).Select(q => (q.x, argv[1], int64(kv.Get("cap", "6")), mod(q.i, n))));
            var it = n == 1 ? W.Select(w => one(Val.Of(w))) : spread(W, n);
            foreach (var r in it) {
                if (f is not null) {
                    f.WriteLine(Json.dumps(r));
                    f.Flush();
                }
                if (on(r.Get("err"))) {
                    print(r["addr"], r.Str("err").Cut(0, 600));
                    flush();
                    continue;
                }
                print(r["addr"], r["size"], "stored", r["stored"], "base", r["base"], "decisions", r["decisions"], "trials",
                      r["trials"], "crash", r["crash"], "same", r["same"], "runs", r.Get("runs"), "bad", r.Get("bad", 0), "loops",
                      r.Get("loops", 0),
                      "wall", r["wall"]);
                flush();
                foreach (var x in Json.loads(Json.dumps(r["out"])).As<Lst<Val>>()!.Cut(0, int64(kv.Get("n", "8")))) {
                    print(F("    rows %d  %s call %d said %d", x[0], x[1], x[2], x[3]));
                    flush();
                }
            }
        }
    }
}
