namespace model;

/// <summary>the memory of the compiler while it stands still at a breakpoint. Reads come from the process, page by page; what a model writes stays here. So the model of a pass works on the real data of a real function and
/// the compiler goes on as if nothing had happened</summary>
public sealed class Mem {
    readonly rctrace.Tracer t; readonly Dictionary<long, byte[]> page = new(); long top = 0xE0000000;
    /// <summary>data of the compiler's thread; the function it works on; the routine's arguments at its entry (first two in registers, the others on the stack)</summary>
    public readonly long tls; public long func; public readonly long[] arg = new long[8]; public long answer;
    public Mem(rctrace.Tracer t, rctrace.Ctx? c = null) {
        this.t = t; tls = t.tls(); func = u32(tls + 0xdccc);
        if (c is not null) { arg[0] = c.ecx; arg[1] = c.edx; for (int i = 2; i < 8; i++) try { arg[i] = u32(c.esp + 4 + 4 * (i - 2)); } catch (MemoryError) { }
            if (arg[0] != func && funclets().Contains(arg[0])) func = arg[0]; }
        at0 = -1;
    }
    /// <summary>the functions that handlers and destructors became (FUNC of a region, function +0x30)</summary>
    public IEnumerable<long> funclets() { if (func == 0) yield break; for (long c = u32(func + 0x30); c != 0; c = u32(c + 4)) if (u32(c) is var r && r != 0 && u32(r + 0x48) is var f && f != 0) yield return f; }
    /// <summary>a step on another function than the current one</summary>
    public void on(long f, System.Action step) { long old = func; func = f; try { step(); } finally { func = old; } }
    /// <summary>optional wall-clock deadline (Environment.TickCount64) to abort runaway replays cleanly; 0 = unlimited</summary>
    public long deadlineTicks;
    int ops;
    byte[] pg(long a) {
        if (deadlineTicks != 0 && (++ops & 0x3fff) == 0 && Environment.TickCount64 > deadlineTicks)
            throw new TimeoutException("Mem replay deadline exceeded");
        long k = a >> 12; if (k == at0) return pg0!;
        int h = (int)k & 255; if (nearno[h] == k) { at0 = k; return pg0 = near[h]!; }
        if (page.TryGetValue(k, out var b)) { at0 = nearno[h] = k; return pg0 = near[h] = b; }
        if (k << 12 >= 0xE0000000) b = new byte[4096];
        else { var x = t.mem(k << 12, 4096); b = new byte[4096]; for (int i = 0; i < 4096; i++) b[i] = (byte)x[i]; }
        at0 = nearno[h] = k; return pg0 = near[h] = page[k] = b;
    }
    long at0 = -1; byte[]? pg0;
    /// <summary>the pages looked at last, by the low part of their number</summary>
    readonly long[] nearno = Enumerable.Repeat(-1L, 256).ToArray(); readonly byte[]?[] near = new byte[256][]; void far() { Array.Fill(nearno, -1L); at0 = kept = -1; }
    /// <summary>steps that are tried, one inside the other: from `enter` on the old contents of every page that is written are kept, `leave` puts them back.  Much cheaper than mark and reset, which copy all pages</summary>
    public void enter() { tried.Push((new(), top)); kept = -1; }
    public void leave() { var (P, t) = tried.Pop(); foreach (var (k, b) in P) if (page.TryGetValue(k, out var c)) Array.Copy(b, c, 4096); else page[k] = b; top = t; far(); }
    readonly Stack<(Dictionary<long, byte[]> pages, long top)> tried = new(); long kept = -1;
    byte[] own(long a) { var b = pg(a); long k = a >> 12; if (k == kept || tried.Count == 0) return b; var P = tried.Peek().pages; if (!P.ContainsKey(k)) P[k] = (byte[])b.Clone(); kept = k; return b; }
    /// <summary>the memory as it is now, and back to it: for steps that are tried</summary>
    public (Dictionary<long, byte[]> pages, long top) mark() => (page.ToDictionary(q => q.Key, q => (byte[])q.Value.Clone()), top);
    public void reset((Dictionary<long, byte[]> pages, long top) k) { foreach (long a in page.Keys.ToList()) if (k.pages.TryGetValue(a, out var b)) Array.Copy(b, page[a], 4096); else page.Remove(a); top = k.top; far(); }
    /// <summary>the pages that were looked at so far</summary>
    public List<long> pages => page.Keys.ToList();
    /// <summary>what-if: the records of symbols change places (old address -> new address), so that they get each other's number; every pointer to them on the given pages goes along</summary>
    public void exchange(Dictionary<long, long> moved, IEnumerable<long> where) {
        var old = moved.Keys.ToDictionary(p => p, p => Enumerable.Range(0, 100).Select(i => u8(p + i)).ToArray()); foreach (var (p, q) in moved) for (int i = 0; i < 100; i++) if (i is < 0x20 or > 0x23) w8(q + i, old[p][i]);
        foreach (long k in where) if (k << 12 < 0xE0000000 && page.TryGetValue(k, out var b)) for (int i = 0; i < 4096; i += 4) { long v = b[i] | (long)b[i + 1] << 8 | (long)b[i + 2] << 16 | (long)b[i + 3] << 24; if (moved.TryGetValue(v, out long to)) { unchecked { b[i] = (byte)to; b[i + 1] = (byte)(to >> 8); b[i + 2] = (byte)(to >> 16); b[i + 3] = (byte)(to >> 24); } } }
    }
    /// <summary>every value that is read, one after the other (null: not written down); at the numbers in `tell` the place in the model is kept as well</summary>
    public List<long>? log; public Dictionary<int, (long at, string who)>? tell;
    long note(long a, long v) {
        if (tell is not null && tell.ContainsKey(log!.Count)) tell[log.Count] = (a, string.Join(" < ", new System.Diagnostics.StackTrace(2, true).GetFrames().Where(f => f.GetMethod()?.DeclaringType?.Namespace == "model" && f.GetMethod()!.DeclaringType != typeof(Mem)).Take(6).Select(f => $"{f.GetMethod()!.DeclaringType!.Name}.{f.GetMethod()!.Name}:{f.GetFileLineNumber()}")));
        log!.Add(v); return v;
    }
    /// <summary>is there a page of memory at this address that was looked at?</summary>
    public bool known(long a) => a >= 0x10000 && page.ContainsKey(a >> 12);
    public long u8(long a) { long v = pg(a)[a & 0xfff]; return log is null ? v : note(a, v); }
    public long u16(long a) => u8(a) | u8(a + 1) << 8;
    public long u32(long a) { int o = (int)(a & 0xfff); if (o > 4092) return u16(a) | u16(a + 2) << 16; long v = BitConverter.ToUInt32(pg(a), o); return log is null ? v : note(a, v); }
    public long i32(long a) => unchecked((int)(uint)u32(a));
    public long i64(long a) => unchecked((long)((ulong)u32(a) | (ulong)u32(a + 4) << 32));
    public void w8(long a, long v) => own(a)[a & 0xfff] = unchecked((byte)v);
    public void w16(long a, long v) { w8(a, v); w8(a + 1, v >> 8); }
    public void w32(long a, long v) { int o = (int)(a & 0xfff); if (o > 4092) { w16(a, v); w16(a + 2, v >> 16); } else BitConverter.TryWriteBytes(own(a).AsSpan(o, 4), unchecked((uint)v)); }
    public void w64(long a, long v) { w32(a, v); w32(a + 4, v >> 32); }
    /// <summary>new memory, all zero</summary>
    /// <summary>a text that ends with a zero byte</summary>
    public string text(long a, int limit = 200) { string r = ""; for (long c; r.Length < limit && (c = u8(a)) != 0; a++) r += (char)c; return r; }
    public long alloc(long n) { long a = top; top += n + 15 & ~15L; return a; }
    /// <summary>data of the compiler that all threads share, by its address in the file</summary>
    public long glob(long va) => u32(va + t.delta);
    /// <summary>where a table of the compiler stands in this process</summary>
    /// <summary>newkey 10116780: the number of a new front-end record or label (+0x28), from one counter of the whole compiler; SymCmpSym 100a2660 orders variables by it</summary>
    public long key() { long a = at(0x103e8214), k = u32(a); w32(a, k + 1); return k; }
    /// <summary>libentry 10118780: the record of a library function; one for each name in the whole file, found in a table of 128 places through the name's hash (ModHashName 101183e0: its low 7 bits are those of the last letter) and the places behind it</summary>
    /// <summary>a variable of the library (libname 1019cce0 with a class and a size) is kept in the same table</summary>
    public long entry(string name, int cls = 0, int size = 0) {
        long i = name[^1] & 0x7f; for (int n = 0; n < 0x80; n++, i = i + 1 & 0x7f) {
            long a = at(0x103ea220 + 4 * i), f = u32(a); if (f != 0) { if (text(u32(f + 4)) == name) return f; continue; }
            f = alloc(0x60); long s = alloc(name.Length + 1); for (int k = 0; k < name.Length; k++) w8(s + k, name[k]); w32(f + 0x28, key()); w32(f + 4, s); w8(f + 0x34, 4); if (size != 0) { w8(f + 0x34, 1); w8(f + 0x35, 0x59); w8(f + 0x36, 0x21); w16(f + 0x3b, cls | 0x2040); w8(f + 0x3f, 4); w8(f + 0x40, 0x20); w32(f + 0x1c, size); w32(f + 0x20, 0x2000); w32(f + 0x5c, 0x100); w32(f + 8, T(0x850)); } w32(a, f); return f;
        }
        throw new NotImplementedException("the table of library functions is full");
    }
    public long at(long va) => va + t.delta;
    /// <summary>fields of the thread's data</summary>
    public long T(long off) => u32(tls + off);
    /// <summary>which branches of a model were taken: `hit("name")` returns true, `prove .. cover=1` prints the counts</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> hits = new();
    /// <summary>switched off where a model is asked thousands of times (rchidden)</summary>
    public static bool counting = true;
    public bool hit(string name, [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerMemberName] string member = "") {
        if (!counting) return true;
        if (placed) name = file[(file.LastIndexOfAny(['/', '\\']) + 1)..].Replace(".cs", "") + "." + member + ": " + name; hits.AddOrUpdate(name, 1, (_, n) => n + 1); return true; }
    /// <summary>`decisions`: the marks carry the file and the method they stand in</summary>
    public static bool placed;
    /// <summary>instructions that went away with a block nobody reaches any more (GoptDeleteTuples 10157000 takes them off the work list TLS+0xde74 as well)</summary>
    public readonly HashSet<long> swept = new();
    public Tu tu(long p) => new(this, p);
    public Sy sy(long p) => new(this, p);
    /// <summary>the function's list</summary>
    public Tu first => tu(u32(u32(u32(func + 8)) + 0x1c));
    public Tu last => tu(u32(u32(u32(func + 8) + 4) + 0x20));
    public IEnumerable<Tu> list() { long n = 0; for (var x = first; !x.no && n++ < 200000; x = x.next) yield return x; }
    /// <summary>the line new instructions get (TLS+0xdcbc); the walks of the passes set it to the line of the instruction they are at</summary>
    public long line { get => T(0xdcbc); set { if (value == 0 && watch is not null) watch(""); w32(tls + 0xdcbc, value); } }
    /// <summary>asked at every step of the chain that begins with "no line" (whatif trail)</summary>
    public Action<string>? watch;

    // ---------------------------------------------------------------- what the passes build with
    /// <summary>bytes of a tuple by kind (table TupKindSize, read by Tuple::Copy 100dacf0)</summary>
    public long sizeOf(long kind) => kind switch { 1 => 0x2c, 2 => 0x2c, 3 => 0x30, 4 => 0x28, 5 or 6 => 0x40, 7 => 0x30, 8 => 0x38, 0xa or 0xb => 0x28, _ => 0x60 };
    long avx = -1;
    /// <summary>MapOpcode 100c0750, also in every constructor of an instruction: with /arch:AVX a machine instruction gets its three-operand form</summary>
    public long vex(long op) { if (op is <= 0 or > 0x4f4) return op; if (avx < 0) avx = u8(T(0x850) + 0x364); return avx == 0 ? op : glob(0x1000c788 + op * 4); }
    public Tu make(long kind, long op, long type) { var x = tu(alloc(0x60)); x.kind = kind; x.op = op; x.type = type; w8(x.p + 0xe, 1); return x; }
    /// <summary>MakeReg 10093320: a temporary as an operand</summary>
    public Tu reg(long type, Sy s) { var x = make(1, 0x4fb, type); x.sym = s; return x; }
    /// <summary>MakeIntConst 100ae7a0: the value cut to the type's width, with its sign for the signed classes</summary>
    public Tu num(long type, long v) {
        var x = make(7, 0x4f7, type); int bits = (int)(type & 0xfff) * 8; long cls = type >> 12 & 0x1f;
        if (bits is > 0 and < 64) v = cls is 2 or 4 ? v & (1L << bits) - 1 : v << 64 - bits >> 64 - bits;
        x.val = v; return x;
    }
    /// <summary>SymAlloc 100a8c60: the next free symbol for a class; each group of classes has its own list of freed symbols and its own block of 32. The number (+0x20) was given when the block was made (SymAllocPool 10093a80).
    /// Two groups are kept as sets too: +0x40 of the pool the variables of the function, +0x44 those that live longer</summary>
    public Sy fresh(long cls) { var s = alloc_(cls); if (group(cls) is var g && g != 0) this.put(u32(T(0x11534) + g), s.id); made?.Add((s.id, new System.Diagnostics.StackTrace(2, false))); return s; }
    static long group(long cls) => cls is 4 or 5 or 13 ? 0x40 : cls is 7 or 8 ? 0x44 : 0;
    /// <summary>the numbers of new symbols in their order, with the place in the model (only when Prove asks for them)</summary>
    public static List<(long id, System.Diagnostics.StackTrace by)>? made;
    Sy alloc_(long cls) {
        long pool = T(0x11534); var (list, block) = cls switch { 4 or 5 or 13 => (0x30, 0x18), 7 or 8 => (0x34, 0x1c), >= 9 and <= 11 => (0x38, 0x28), 15 => (0, 0x20), _ => (0x2c, 0x24) }; long s = list == 0 ? 0 : u32(pool + list);
        if (s != 0) { w32(pool + list, u32(s + 0x2c)); long id = u32(s + 0x20); for (long i = 0; i < 100; i += 4) w32(s + i, 0); w32(s + 0x20, id); return sy(s); }
        long q = u32(pool + block); s = q == 0 ? 0 : u32(q + 4);
        if (q == 0 || s >= u32(q + 8)) {
            q = alloc(0xc8c); s = q + 0xc; w32(q + 4, s); w32(q + 8, q + 0xc8c); w32(pool + block, q); w32(u32(pool + 0x10) == 0 ? pool + 0x10 : u32(pool + 0x14), q); w32(pool + 0x14, q);
            for (long x = s; x < q + 0xc8c; x += 100) { long id = u32(pool); w32(x + 0x20, id); w32(pool, id + 1); }
        }
        w32(q + 4, s + 100); return sy(s);
    }
    /// <summary>SymFree 10060ef0: a symbol and the parts behind it are free again; the next one of its class gets its number</summary>
    public void free(Sy s) {
        if (u32(s.p + 4) is var f && f != 0) Moves.stands(this, f, null); long c = s.cls, list = T(0x11534) + (c == 3 ? 0x2c : c < 6 ? 0x30 : c < 9 ? 0x34 : 0x38);
        while (!s.no) { var n = s.part; if (c != 3 && c < 9) this.take(u32(T(0x11534) + (c < 6 ? 0x40 : 0x44)), s.id); if (c is >= 6 and < 9) this.take(u32(T(0x11534) + 0x48), s.id); s.cls = 0x10; w32(s.p + 0x2c, u32(list)); w32(list, s.p); s = n; }
    }
    /// <summary>all symbols, free ones too (class 0x10); the blocks they stand in are linked from +0x10 of the pool</summary>
    public IEnumerable<Sy> symbols() { for (long q = u32(T(0x11534) + 0x10); q != 0; q = u32(q)) for (long s = q + 0xc; s < u32(q + 4); s += 100) yield return sy(s); }
    /// <summary>SymMakeTmpReg / SymMakeTmpVar: a new temporary</summary>
    public Sy temp(long type, long from = 3) {
        var y = fresh(from); y.type = type; y.size = type & 0xfff; y.cls = 3; y.@base = y; long n = type & 0xfff, a = 0;
        if (n == 0) a = 3; else for (long u = n * 2 - 1 >> 1; u != 0; u >>= 1) a++;
        if ((type >> 12 & 0x1f) is 6 or 7) a = Math.Min(a, 3);
        y.align = a + 1; return y;
    }
    /// <summary>T+0xeac4, a sorted tree in the compiler: for the number of a variable the numbers of the places whose address it is</summary>
    public Dictionary<long, HashSet<long>> places() {
        if (bases is not null) return bases; var B = bases = []; long map = T(0xeac4), head = map == 0 ? 0 : u32(map); if (head == 0) return B;
        void walk(long n) { if (n == 0 || u8(n + 0xd) != 0) return; walk(u32(n)); B[u32(n + 0x10)] = [.. this.members(u32(n + 0x14))]; walk(u32(n + 8)); }
        walk(u32(head + 4)); return B;
    }
    Dictionary<long, HashSet<long>>? bases; public void noPlaces() => bases = [];
    /// <summary>Tuple::Copy 100dacf0 of an operand: registers inside a memory operand are copied with it</summary>
    public Tu copy(Tu a) {
        var x = tu(alloc(0x60)); long n = sizeOf(a.kind); for (long i = 0; i < n; i += 4) w32(x.p + i, u32(a.p + i));
        x.next = tu(0); x.fl &= ~0x40L;
        if (a.kind is 5 or 6) {
            if (!a.@base.no) { x.@base = copy(a.@base); x.@base.fl |= 0xc0; }
            if (!a.index.no) { x.index = copy(a.index); x.index.fl |= 0xc0; }
        } else if (a.kind is not (3 or 4 or 7 or 8)) x.fl &= ~0x40c0L;
        return x;
    }
    /// <summary>UseLeaf: an operand that is in use already is copied, then marked as used</summary>
    public Tu use(Tu a) { if (a.leaf) { if ((a.fl & 0x40) != 0) a = copy(a); a.fl |= 0x40; } return a; }
    /// <summary>MakeUnary, MakeBinary and their relatives: a new instruction, in front of `at` when it is given</summary>
    public Tu ins(long op, long type, Tu dst, Tu at, params Tu[] src) {
        var x = make(0xc, op, type); w8(x.p + 0xd, 1);
        x.dst = use(dst); Tu? last = null;
        foreach (var s in src) { var y = use(s); if (last is null) x.src = y; else last.next = y; last = y; }
        foreach (var o in src.Length > 0 ? x.srcs().ToList() : []) regsOf(x, o);
        regsOf(x, x.dst);
        if (!at.no) x.before(at);
        x.line = line; return x;
    }
    /// <summary>AppendMemRefReg: the registers of a memory operand stand behind the sources of its instruction</summary>
    public void regsOf(Tu x, Tu o) {
        if (o.kind is not (5 or 6) || (o.fl & 0x8000) != 0) return;
        foreach (var r in new[] { o.@base, o.index }) if (!r.no && r.kind != 7) { r.fl |= 0xc0; var l = x.src; if (l.no) x.src = r; else { while (!l.next.no) l = l.next; l.next = r; } }
    }
    /// <summary>MakeIndir 100643e0 (kind 6), MakeEa 100e8640 (kind 5): a memory operand, an address</summary>
    /// <summary>SymSetAddrTaken 1015d690: the address of a variable is used; all its parts know it</summary>
    public void exposed(Sy v) { if ((v.b9 & 2) == 0) for (var p = v.@base; !p.no; p = p.part) p.b9 |= 2; }
    /// <summary>Tuple::MakeIndir 100643e0 when the caller does not know the alignment (0xff): 1 + log2 of the size, rounded up; for a struct 8 bytes at most</summary>
    public static long alignment(long type) { long n = 0; for (long s = (type & 0xfff) * 2 - 1; (s >>= 1) > 0;) n++; return (type >> 12 & 0x1f) is 6 or 7 && 1L << (int)n > 8 ? 4 : n + 1; }
    public Tu ea(long kind, long op, long type, Sy? v, Tu a, Tu b, long disp, long factor) {
        var x = make(kind, op, type); if (v is not null) x.msym = v;
        if (!a.no) { a = use(a); a.fl |= 0x80; x.@base = a; }
        if (!b.no) { b = use(b); b.fl |= 0x80; x.index = b; }
        x.disp = disp; x.fl |= factor switch { 1 => 0, 2 => 1, 4 => 2, _ => 3 }; return x;
    }
    /// <summary>AddrFixOffset 100e7290: a distance that does not fit 32 bits goes into a register, which becomes the index or, when there is one already, joins the base</summary>
    public void far(Tu o, long disp, Tu at) {
        long P = glob(0x103fa5ac); var r = copy(tmp(0x13b, P, at, num(P, disp)).dst);
        if (o.@base.no && o.op != 0x500) { o.@base = r; o.op = 0x4ff; }
        else if (o.index.no) { o.index = r; o.op = 0x4ff; }
        else if (o.op == 0x500) throw new NotImplementedException("AddrFixOffset 102d3b0c");
        else { r = copy(tmp(0x114, P, at, ea(5, 0x4ff, P, null, o.@base, r, 0, 1)).dst); o.@base = r; }
        r.fl |= 0x80; if ((o.fl & 0x40) == 0) r.fl |= 0x40; else at.append(r);
    }
    /// <summary>Volatilize 10099400: a copy that reads or writes a volatile place becomes a protected one (0x511, 0x527); the function's set of volatile places (number TLS+0xec40) stands behind the targets of every instruction that reads one and
    /// behind targets and sources of every instruction that writes one. Prologue and epilogue use the set 4 instead (AddVolatilePAS 101a2530)</summary>
    public void volatilize(Tu x, bool prologue = false) {
        if (T(0xdd44) == 0) { if (x.op == 0x510) x.op = 0x511; else if (x.op == 0x525) x.op = 0x527; }
        if (T(0xec38) == 0) return;
        long set = prologue ? 4 : T(0xec40); if (x.dsts().Any(a => a.isvolatile)) { mark(x, 0x34, set); mark(x, 0x30, set); return; }
        if (x.srcs().Any(a => a.isvolatile)) mark(x, 0x34, set); else unmark(x, 0x34);
        unmark(x, 0x30);
    }
    /// <summary>ReplaceSrcVolatile 101a24d0: a volatile load has left the instruction</summary>
    public void lessVolatile(Tu x) { if (T(0xec38) != 0 && !x.srcs().Concat(x.dsts()).Any(a => a.isvolatile)) unmark(x, 0x34); }
    /// <summary>ReadsVolatile 10064510: a volatile place, or one whose address register is volatile</summary>
    public static bool readsVolatile(Tu a) => a.isvolatile || a.kind is 5 or 6 && !a.@base.no && a.@base.isvolatile;
    /// <summary>ReplaceSrcMemOpt 1004d0b0: another source; the mark for volatile reads (targets of the instruction) follows</summary>
    public Tu swapSrc(Tu x, Tu old, Tu neu) {
        bool a = readsVolatile(old), b = readsVolatile(neu); var r = x.replace(old, neu);
        if (T(0xec38) != 0 && a != b) { if (a) lessVolatile(x); else mark(x, 0x34); } return r;
    }
    /// <summary>ReplaceDstMemOpt 1015d6d0, ReplaceDstVolatile 101a2440: another target; both marks follow</summary>
    public Tu swapDst(Tu x, Tu old, Tu neu) {
        bool any = T(0xec38) != 0 && (readsVolatile(old) || readsVolatile(neu)), o = old.isvolatile, n = neu.isvolatile; var r = x.replaceDst(old, neu); if (!any) return r;
        if (!x.srcs().Concat(x.dsts()).Any(a => a.isvolatile)) { unmark(x, 0x34); if (o) unmark(x, 0x30); }
        else { if (n) mark(x, 0x30); else unmark(x, 0x30); mark(x, 0x34); }
        return r;
    }
    static bool volset(Tu a) => a.kind == 0xb && (a.fl & 0x100) != 0;
    void mark(Tu x, long at, long set = 0) {
        if (set == 0) set = T(0xec40); long f = x.p + at; for (var a = tu(u32(f)); !a.no; f = a.p + 4, a = a.next) if (a.kind == 0xb && u32(a.p + 0x24) == set) { a.fl |= 0x100; return; }
        var y = make(0xb, 0x50c, glob(0x103f3874)); w32(y.p + 0x24, set); y.fl = 0x140; w32(f, y.p);
    }
    /// <summary>RemoveVolatilePASes 100994b0</summary>
    void unmark(Tu x, long at) { long f = x.p + at; for (var a = tu(u32(f)); !a.no; a = tu(u32(f))) if (volset(a)) w32(f, a.next.p); else f = a.p + 4; }
    /// <summary>MscVolatileCleanup 100640c0: the marks after instructions were joined</summary>
    public void volatiles() {
        if (T(0xec38) == 0) return;
        foreach (var x in list()) {
            if (!x.instr) continue;
            bool to = x.dsts().Any(a => a.isvolatile), from = x.srcs().Any(a => a.isvolatile);
            if (to && !x.srcs().Any(volset) || from && !x.dsts().Any(volset)) { volatilize(x); continue; }
            if (!to && x.srcs().Any(volset)) unmark(x, 0x30);
            if (!to && !from && x.dsts().Any(volset)) unmark(x, 0x34);
        }
    }
    /// <summary>ItfChangePasSymEquivBase 10180440: in every list of the alias sets a variable is replaced by its new base (not in the bit sets of T+0xebf4)</summary>
    void rebased(Sy old, Sy to) {
        if (T(0xebc0) == 0) return; void list(long c) { for (; c != 0; c = u32(c)) if (u32(c + 4) == old.p) w32(c + 4, to.p); }
        for (long i = 1; i < T(0xec48); i++) list(u32(T(0xebf0) + i * 4)); list(u32(T(0xec30) + 0x38)); list(u32(T(0xec34) + 0x38)); for (long r = T(0xec44); r != 0; r = u32(r + 0x34)) list(u32(r + 0x38));
        if (this.has(T(0xec14), old.id)) { hit("a variable of an alias set gets a new base"); this.take(T(0xec14), old.id); this.put(T(0xec14), to.id); }
    }
    /// <summary>SymMakeEquiv 10148340: the symbol for the part of an object that begins `off` bytes behind the start of `v`, made when there is none yet. Whole numbers of the same width share one symbol, signed or not (SymFindEquiv
    /// 10148610). A part that reaches over the end of its object becomes the new base: this is how a temporary or a variable gets wider</summary>
    public Sy part(Sy v, long off, long type, long size) {
        if ((type & 0xfff) != 0) size = type & 0xfff;
        static long K(long t) => t >> 12 & 0x1f; static bool whole(long t) => K(t) is >= 1 and <= 4; static bool obj(long t) => K(t) is 6 or 7; static bool small(long t) => (t & 0xfff) is 1 or 2 or 4 or 8;
        static bool fp(long t) => K(t) is >= 0xc and <= 0xe && (t & 0xfff) is <= 16 or 0x20;                        // vector types only: a plain float gets a part of its own
        bool same(long a, long b) => a == b || (a & 0xfff) == (b & 0xfff) && (whole(a) && (whole(b) || obj(b) && small(b)) || obj(a) && (whole(b) && small(a) || obj(b))) || fp(a) && fp(b);
        var b = v.@base; if (b.cls == 1) return Write.part(b, size << 3, off << 3); long at = v.off + off; Sy last;
        Sy big = sy(0);
        for (var x = b; ; x = x.part) {
            if (x.off == at && (size == 0 ? obj(x.type) && (big.no || x.size >= big.size) : x.size == size && same(x.type, type))) { if (size != 0) return x; big = x; }       // without a size: the largest object that begins there
            last = x; if (x.part.no || at > x.part.off) break;
        }
        if (!big.no) return big;
        { long f = u32(b.p + 4); if (size != 0 && f != 0 && u8(f + 0x34) == 1 && (u8(f + 0x3f) & 0xe) == 2 && u32(f + 4) == 0 && (u8(f + 0x40) & 1) != 0 && b.off == at && K(type) is 3 or 4) return b; }
        Sy fit(Sy from, long T, long n) {                                                                                       // SymNewEquiv 1018a390
            var z = fresh(b.cls); for (long i = 0; i < 0x34; i += 4) if (i != 0x20) w32(z.p + i, u32(b.p + i));
            z.bb &= 0xdf; z.ba &= 0xf7; z.def = from.def; z.size = n; z.type = T; z.off = at; w32(z.p + 4, 0); z.align = low(1L << (int)(b.align - 1 & 63) | at - b.off); if (b.cls is 7 or 8 && (z.bb & 0x80) == 0) this.put(u32(u32(tls + 0x11534) + 0x48), z.id); return z;
        }
        void behind(Sy top, Sy a, Sy z) { z.@base = top; z.part = a.part; a.part = z; }                                       // SymInsertEquivAt 101b2c70
        void wider(Sy z, Sy a) { if (a == b) z.part = b; else { a.part = b; z.part = b.part; b.part = sy(0); } for (var x = z; !x.no; x = x.part) x.@base = z; }           // SymNewBaseEquiv 1019de60
        var y = fit(v, type, size); long fe = u32(b.p + 4);
        if ((at < b.off || b.off + b.size < at + size) && fe != 0) {
            long end = at + size - b.off; bool vec = K(type) is >= 0xc and <= 0xe && size <= 16 && end is 1 or 2 or 4 or 8 or 16;
            if (b.cls is < 3 or > 6 || vec || end - u32(fe + 0x1c) <= 4) {
                if (b.size == 0) b.size = end;
                else if (at != 0) {                                                                                             // first an object that holds everything, then the part inside it
                    var top = part(b, 0, vec ? K(type) << 12 | end : 0x6000 | (end is < 0 or > 0xfff ? 0 : end), end).@base; behind(top, last == b && at >= 0 ? top : last, y); return y;
                } else {
                    var z = y; var a = last; if (obj(b.type) && !obj(type)) { behind(b, last, y); a = y; z = fit(b, 0x6000 | (end is < 0 or > 0xfff ? 0 : end), end); }
                    w32(z.p + 4, fe); w32(b.p + 4, 0); wider(z, a); rebased(b, z); return y;                                                 // the alias sets get the new base too (ItfChangePasSymEquivBase 10180440)
                }
            }
        }
        if (y.cls == 3 && b.size < size && at == 0) {
            wider(y, last); long n = 0; for (long u = size * 2 - 1 >> 1; u != 0; u >>= 1) n++;
            for (var x = y; !x.no; x = x.part) x.align = low(x.off - y.off | 1L << (int)n);                                     // SymChangeAlignment 10117090
        } else behind(b, last, y);
        return y;
        static long low(long v) => v == 0 ? 1 : System.Numerics.BitOperations.TrailingZeroCount(v) + 1;
    }
    /// <summary>SzoRetypeLeaf 10142170: an operand gets another type and begins `off` bytes later. The definition link goes with it</summary>
    public Tu retype(Tu a, long off, long type) {
        if (a.type == type) return a;
        if (a.kind <= 2) {
            var b = a.sym.@base; bool grows = (b.b9 & 0x20) != 0 && b.size < a.sym.off + (type & 0xfff); long place = u32(b.p + 0x2c); if (grows) b.b9 &= ~0x20;
            var d = a.sym.def; a.sym = part(a.sym, off, type, type & 0xfff); a.sym.def = d; if (grows) { b = a.sym.@base; b.b9 |= 0x20; if (b.cls == 3) w32(b.p + 0x2c, place - off); }
            if (a.kind == 1 && !a.phys.no && a.phys.cls == 1) a.phys = Write.part(a.phys, (type & 0xfff) << 3, off << 3);
        } else if (a.kind <= 6) a.disp += off; else if (a.kind == 7) a.val = num(type, a.val).val; else throw new NotImplementedException("SzoRetypeLeaf of kind " + a.kind);
        a.type = type; return a;
    }
    /// <summary>ChangeLeafType 10146cd0: the operand reads its symbol with another type, a constant is cut to it</summary>
    public void recast(Tu a, long type) { if (a.kind is 1 or 2) a.sym = part(a.sym, 0, type, type & 0xfff); else if (a.kind == 7) a.val = num(type, a.val).val; a.type = type; }
    /// <summary>SymSetSyDef 101137a0: `d` becomes the definition of a temporary and of all parts that overlap it</summary>
    public void defines(Sy v, Tu d) { for (var x = v.@base; !x.no; x = x.part) if (x == v || x.off < v.off + v.size && v.off < x.off + x.size) x.def = d; }
    /// <summary>ItfPartialInterf 100ddb70 for a variable or temporary `v`: may writing `d` change it?</summary>
    public bool touches(Tu d, Tu v) {
        if (d.p == v.p) return true;
        bool free(Tu a) => a.kind == 2 || a.kind == 1 && (a.phys.no || a.phys.cls == 2);
        if (v.kind is not (1 or 2)) throw new NotImplementedException("ItfPartialInterf of an operand of kind " + v.kind);
        if (!free(v)) {                                                             // a temporary or a machine register
            if (d.kind == 0xa) return v.phys.cls == 1 && Alias.has(this, u32(d.p + 0x24), v.phys.@base.id);
            return d.kind == 1 && !d.phys.no && d.phys.@base == v.phys.@base && (d.phys == v.phys || d.phys.off < v.phys.off + v.phys.size && v.phys.off < d.phys.off + d.phys.size);
        }
        if (d.kind is 1 or 2) return free(d) && this.overlaps(d.sym, v.sym);
        if (d.kind == 6) return this.resident(v.sym, d.aset);
        if (d.kind == 0xb) return this.resident(v.sym, u32(d.p + 0x24));
        return false;
    }
    /// <summary>ItfIsMemberOfPas 100de090: is the variable in the alias set?</summary>
    public bool member(Sy v, long set) {
        if (set == 1) return true;
        var b = v.@base; long n = T(0xec48); if (n <= set) set = u32(T(0xec1c) + (set - n) * 0x10);
        long list = u32(T(0xebf0) + set * 4); bool any(Func<long, bool> f) { for (long x = list; x != 0; x = u32(x)) if (f(u32(x + 4))) return true; return false; }
        if (b.cls is 7 or 8) {
            if ((b.b9 & 6) == 4) return false;
            long fe = u32(b.p + 4), all = fe != 0 && (u32(fe + 0x20) & 0x2000) == 0 ? T(0xec34) : T(0xec30);
            return any(x => x == b.p || x == all);
        }
        if (b.cls is not (4 or 5) || (b.b9 & 2) == 0) return false;
        if ((b.b9 & 4) != 0) return any(x => { if (u8(x + 8) != 0xc) return x == b.p; for (long y = u32(x + 0x38); y != 0; y = u32(y)) if (u32(y + 4) == b.p) return true; return false; });
        return set >= T(0xec60) && any(x => x == b.p);
    }
    /// <summary>MakeTmpUnary, MakeTmpBinary: the same with a new temporary as target, whose definition link it sets</summary>
    public Tu tmp(long op, long type, Tu at, params Tu[] src) { var s = temp(type); var r = reg(type, s); w32(r.p + 0x28, s.p); var x = ins(op, type, r, at, src); s.def = x; return x; }
}

/// <summary>a tuple: instruction, label, mark or operand. The names of the fields are ours, the offsets the compiler's</summary>
public sealed class Tu(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p;
    public bool no => p == 0;
    long g(long o) => m.u32(p + o); void s(long o, long v) => m.w32(p + o, v);
    public Tu next { get => m.tu(g(4)); set => s(4, value.p); }
    /// <summary>the instruction in front (instructions only)</summary>
    public Tu prev { get => m.tu(g(0x18)); set => s(0x18, value.p); }
    public long op { get => g(8); set => s(8, m.vex(value)); }
    public long kind { get => m.u8(p + 0xc); set => m.w8(p + 0xc, value); }
    /// <summary>byte +0xd: 1 instruction, 0x80 managed pointer; byte +0xf: condition of a branch, mark of a constant (low 5 bits)</summary>
    public long bd { get => m.u8(p + 0xd); set => m.w8(p + 0xd, value); }
    public long cc { get => m.u8(p + 0xf); set => m.w8(p + 0xf, value); }
    public bool instr => (bd & 1) != 0;
    /// <summary>an operand</summary>
    public bool leaf => kind is >= 1 and <= 0xb;
    public long type { get => g(0x10); set => s(0x10, value); }
    public long size => type & 0xfff;
    /// <summary>1 signed, 2 unsigned, 3 and 4 pointer, 5 float, 6 and 7 object, 0xc.. vector</summary>
    public long cls => type >> 12 & 0x1f;
    public long fl { get => g(0x1c); set => s(0x1c, value); }
    public long line { get => m.u16(p + 0x20); set => m.w16(p + 0x20, value); }
    // instruction
    public Tu src { get => m.tu(g(0x30)); set => s(0x30, value.p); }
    public Tu dst { get => m.tu(g(0x34)); set => s(0x34, value.p); }
    public IEnumerable<Tu> srcs() { for (var x = src; !x.no; x = x.next) yield return x; }
    public IEnumerable<Tu> dsts() { for (var x = dst; !x.no; x = x.next) yield return x; }
    // operand
    public Sy sym { get => m.sy(g(0x24)); set => s(0x24, value.p); }
    public Sy phys { get => m.sy(g(0x28)); set => s(0x28, value.p); }
    public long val { get => m.i64(p + 0x28); set => m.w64(p + 0x28, value); }
    /// <summary>memory operand: number of its alias set, variable, base and index register, factor, distance</summary>
    public long aset { get => g(0x28); set => s(0x28, value); }
    public Sy msym { get => m.sy(g(0x2c)); set => s(0x2c, value.p); }
    public Tu @base { get => m.tu(g(0x30)); set => s(0x30, value.p); }
    public Tu index { get => m.tu(g(0x34)); set => s(0x34, value.p); }
    /// <summary>the factor of the index: its logarithm stands in the low four bits of the flags (BuildAddr 10062eea, 10063596, 1006337f)</summary>
    public long scale => g(0x1c) & 0xf;
    public long disp { get => m.i32(p + 0x38); set => s(0x38, value); }
    public static bool operator ==(Tu a, Tu b) => a.p == b.p; public static bool operator !=(Tu a, Tu b) => a.p != b.p;
    public override bool Equals(object? o) => o is Tu t && t.p == p; public override int GetHashCode() => p.GetHashCode();

    /// <summary>InsertBefore 10111510</summary>
    public void before(Tu at) { prev = at.prev; at.prev = this; next = at; prev.next = this; }
    /// <summary>InsertAfter 100db600</summary>
    public void after(Tu at) { next = at.next; at.next = this; prev = at; next.prev = this; }
    /// <summary>Remove 100a9fd0: out of the list</summary>
    public void remove() { prev.next = next; if (!next.no) next.prev = prev; Records.free(this); }
    /// <summary>SwapSrcs 10186340</summary>
    public void swap() { Tu a = src, b = a.next, r = b.next; src = b; b.next = a; a.next = r; }
    /// <summary>AppendSrc 100bebc0: an ordinary operand stands in front of the auxiliary ones (registers of a memory operand, sets), those come last; at a call a machine register and everything auxiliary stands in front of the sets of volatile places</summary>
    public Tu append(Tu o) { o = m.use(o); var l = behind(srcs(), o); if (l.no) { o.next = src; src = o; } else { o.next = l.next; l.next = o; } m.regsOf(this, o); return o; }
    /// <summary>AppendDst 100bfc70: the same for a target</summary>
    public Tu appendDst(Tu o) { o = m.use(o); var l = behind(dsts(), o); if (l.no) { o.next = dst; dst = o; } else { o.next = l.next; l.next = o; } m.regsOf(this, o); return o; }
    Tu behind(IEnumerable<Tu> list, Tu o) {
        static bool auxiliary(Tu x) => x.leaf && (x.fl & 0x80) != 0 || x.kind is 0xa or 0xb; static bool wild(Tu x) => x.kind == 0xb && (x.fl & 0x100) != 0;
        bool plain = !auxiliary(o), call = kind == 0xe && (plain ? o.kind == 1 && !o.phys.no && o.phys.cls == 1 : !wild(o)); var l = m.tu(0); foreach (var x in list) { if (call ? wild(x) : plain && auxiliary(x)) break; l = x; } return l;
    }
    /// <summary>ReplaceDst 1015d800: `neu` takes the place of the target `old`</summary>
    public Tu replaceDst(Tu old, Tu neu) {
        neu = m.use(neu); neu.next = old.next;
        if (dst == old) dst = neu; else foreach (var x in dsts()) if (x.next == old) { x.next = neu; break; }
        old.next = m.tu(0);
        if (old.kind is 5 or 6) foreach (var r in new[] { old.@base, old.index }) if (!r.no && r.kind != 7) unlink(r);
        m.regsOf(this, neu); return neu;
    }
    /// <summary>RemoveDst: a target goes, with the registers of a memory operand</summary>
    public void dropDst(Tu o) {
        if (dst == o) dst = o.next; else foreach (var x in dsts()) if (x.next == o) { x.next = o.next; break; }
        o.next = m.tu(0); if (o.kind is 1 or 2 && o.sym.def == this) m.defines(o.sym, m.tu(0)); if (o.kind is 5 or 6) foreach (var r in new[] { o.@base, o.index }) if (!r.no && r.kind != 7) unlink(r);
    }
    /// <summary>FindUse 1009a570: the next instruction behind this one that reads what it sets, and the operand</summary>
    public Tu user() => user(out _);
    public Tu user(out Tu by) {
        var v = dst.sym; for (var x = next; !x.no; x = x.next) if (x.instr) foreach (var a in x.srcs()) if (a.kind is 1 or 2 && (a.sym == v || a.sym.@base == v.@base && a.sym.off < v.off + v.size && v.off < a.sym.off + a.sym.size)) { by = a; return x; }
        return by = m.tu(0);
    }
    /// <summary>HasVolatile 100641c0 of an operand</summary>
    public bool isvolatile => kind is >= 1 and <= 6 && (fl & 0x100) != 0;
    /// <summary>a register or variable with a definition link: the one instruction that sets it</summary>
    public Tu def => kind is 1 or 2 ? sym.def : m.tu(0);
    /// <summary>out of a chain of operands, with the registers of a memory operand (RemoveSrc 10098b30, UnlinkSrc 100b8590)</summary>
    public void drop(Tu o) {
        unlink(o); if (o.kind is 5 or 6) foreach (var r in new[] { o.@base, o.index }) if (!r.no && r.kind != 7) unlink(r);
    }
    void unlink(Tu o) {
        foreach (long at in new[] { 0x30L, 0x34L }) {
            long f = p + at;
            for (var x = m.tu(m.u32(f)); !x.no; f = x.p + 4, x = x.next) if (x == o) { m.w32(f, o.next.p); o.next = m.tu(0); return; }
        }
    }
    /// <summary>ReplaceSrc 100db620: `neu` takes the place of the source `old`, inside a memory operand too (ReplaceMemRefReg 10099560)</summary>
    public Tu replace(Tu old, Tu neu) {
        neu = m.use(neu); neu.next = old.next; old.next = neu;
        if ((old.fl & 0x80) != 0 && srcs().Concat(dsts()).FirstOrDefault(o => o.kind is 5 or 6 && (o.@base == old || o.index == old)) is { } mem) { if (mem.@base == old) mem.@base = neu; else mem.index = neu; old.fl &= ~0x80L; neu.fl |= 0x80; }
        if (src == old) src = neu; else foreach (var x in srcs()) if (x.next == old && x != neu) { x.next = neu; break; }
        old.next = m.tu(0); old.fl &= ~0x40L;
        if (old.kind is 5 or 6) foreach (var r in new[] { old.@base, old.index }) if (!r.no && r.kind != 7) unlink(r);
        m.regsOf(this, neu); return neu;
    }
}

/// <summary>a symbol: variable, parameter, member or temporary</summary>
public sealed class Sy(Mem m, long p) {
    public readonly Mem m = m; public readonly long p = p;
    public bool no => p == 0;
    long g(long o) => m.u32(p + o); void s(long o, long v) => m.w32(p + o, v);
    public long type { get => g(0); set => s(0, value); }
    /// <summary>3 temporary, 4 local, 5 parameter, 7 and 8 global and static</summary>
    public long cls { get => m.u8(p + 8); set => m.w8(p + 8, value); }
    public long b9 { get => m.u8(p + 9); set => m.w8(p + 9, value); }
    public long ba { get => m.u8(p + 0xa); set => m.w8(p + 0xa, value); }
    public long bb { get => m.u8(p + 0xb); set => m.w8(p + 0xb, value); }
    public Sy @base { get => m.sy(g(0xc)); set => s(0xc, value.p); }
    public Sy part { get => m.sy(g(0x10)); set => s(0x10, value.p); }
    /// <summary>the one instruction that sets it, while that is known</summary>
    public Tu def { get => m.tu(g(0x18)); set => s(0x18, value.p); }
    public long id => g(0x20);
    public long size { get => g(0x24); set => s(0x24, value); }
    public long off { get => m.i32(p + 0x28); set => s(0x28, value); }
    public long align { get => m.u8(p + 0x30); set => m.w8(p + 0x30, value); }
    public static bool operator ==(Sy a, Sy b) => a.p == b.p; public static bool operator !=(Sy a, Sy b) => a.p != b.p;
    public override bool Equals(object? o) => o is Sy t && t.p == p; public override int GetHashCode() => p.GetHashCode();
}
