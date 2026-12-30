using System.ComponentModel;
using System.Runtime.InteropServices;

/// <summary>rctrace: the real compiler under the Win32 debug API, with hooks at c2.dll functions.
///
/// Own instrument of the RC core (no third-party tracer, no c2scope code): a breakpoint at a function's entry (VA from
/// the decompile index, image base 0x10000000), an optional hook at its return, and readers for the compiler's own
/// records.  It OBSERVES what the real compiler decides; rules read from the decompile are checked against it.
///
///     var t = new rctrace.Tracer();
///     t.on("NColProcessCandidate", enter: (t, c) => .., leave: (t, c, saved) => ..);
///     var res = t.run(source_text, ["/O2"]);     // like rccl.compile_text, with the hooks fired on the way
///
/// In a hook: c.ecx / c.edx / c.eax / c.esp ... (registers), t.u32(a) / t.i32(a) / t.u16(a) / t.u8(a) / t.mem(a, n) /
/// t.cstr(a), t.arg(c, i) (stack argument i >= 0 of a __fastcall function, at its entry), t.tls() (c2's thread data
/// block of the current thread), t.va(x) (preferred VA -> address in the process).  `enter` may return a value; it is
/// handed to `leave` as `saved` (an object goes through Val.Of and comes back with As&lt;T>()).
///
/// CLI:  rctrace count FILE.cpp NAME [NAME ...]     how often each function is entered (smoke test)</summary>
public static unsafe partial class rctrace {
    const string DOC = """
        rctrace: the real compiler under the Win32 debug API, with Python hooks at c2.dll functions.

        Own instrument of the RC core (no third-party tracer, no c2scope code): a breakpoint at a function's entry (VA from
        the decompile index, image base 0x10000000), an optional hook at its return, and readers for the compiler's own
        records.  It OBSERVES what the real compiler decides; rules read from the decompile are checked against it.

            t = Tracer(patch=None)
            t.on("NColProcessCandidate", enter=lambda t, c: ..., leave=lambda t, c, saved: ...)
            res = t.run(source_text, ["/O2"])          # like rccl.compile_text, with the hooks fired on the way

        In a hook: c.ecx / c.edx / c.eax / c.esp ... (registers), t.u32(a) / t.i32(a) / t.u16(a) / t.u8(a) / t.mem(a, n) /
        t.cstr(a), t.arg(c, i) (stack argument i >= 0 of a __fastcall function, at its entry), t.tls() (c2's thread data
        block of the current thread), t.va(x) (preferred VA -> address in the process).  `enter` may return a value; it is
        handed to `leave` as `saved`.

        CLI:  rctrace count FILE.cpp NAME [NAME ...]     how often each function is entered (smoke test)

        """;
    public const long PREF_BASE = 0x10000000;
    public const long DEBUG_ONLY_THIS_PROCESS = 0x2;
    public const long EXCEPTION_DEBUG_EVENT = 1, CREATE_THREAD_DEBUG_EVENT = 2, CREATE_PROCESS_DEBUG_EVENT = 3;
    public const long EXIT_THREAD_DEBUG_EVENT = 4, EXIT_PROCESS_DEBUG_EVENT = 5, LOAD_DLL_DEBUG_EVENT = 6;
    public const long DBG_CONTINUE = 0x00010002, DBG_EXCEPTION_NOT_HANDLED = 0x80010001;
    public const long STATUS_BREAKPOINT = 0x80000003, STATUS_SINGLE_STEP = 0x80000004;
    public const long STATUS_WX86_BREAKPOINT = 0x4000001F, STATUS_WX86_SINGLE_STEP = 0x4000001E;
    public const long WOW64_CONTEXT_ALL = 0x00010007;      // i386 | control | integer | segments

    /// <summary>DEBUG_EVENT of 64-bit Windows: the part behind offset 16 depends on the code</summary>
    [StructLayout(LayoutKind.Explicit, Size = 176)] struct DEBUG_EVENT {
        [FieldOffset(0)] public uint code; [FieldOffset(4)] public uint pid; [FieldOffset(8)] public uint tid;
        [FieldOffset(16)] public uint xcode; [FieldOffset(20)] public uint xflags; [FieldOffset(24)] public ulong xrec; [FieldOffset(32)] public ulong xaddr;      // EXCEPTION
        [FieldOffset(16)] public nint hfile; [FieldOffset(24)] public nint hproc; [FieldOffset(32)] public nint hthread;                                          // CREATE_PROCESS
        [FieldOffset(16)] public nint thread;                                                                                                                     // CREATE_THREAD
        [FieldOffset(24)] public ulong @base;                                                                                                                     // LOAD_DLL, behind hfile
        [FieldOffset(16)] public uint exit;                                                                                                                       // EXIT_PROCESS
    }
    /// <summary>WOW64_CONTEXT: the registers of a 32-bit thread</summary>
    [StructLayout(LayoutKind.Explicit, Size = 716)] public struct WOW64_CONTEXT {
        [FieldOffset(0)] public uint flags; [FieldOffset(144)] public uint fs;
        [FieldOffset(156)] public uint edi; [FieldOffset(160)] public uint esi; [FieldOffset(164)] public uint ebx;
        [FieldOffset(168)] public uint edx; [FieldOffset(172)] public uint ecx; [FieldOffset(176)] public uint eax;
        [FieldOffset(180)] public uint ebp; [FieldOffset(184)] public uint eip; [FieldOffset(192)] public uint eflags; [FieldOffset(196)] public uint esp;
    }

    [DllImport("kernel32", SetLastError = true)] static extern int WaitForDebugEvent(DEBUG_EVENT* ev, uint ms);
    [DllImport("kernel32", SetLastError = true)] static extern int ContinueDebugEvent(uint pid, uint tid, uint how);
    [DllImport("kernel32", SetLastError = true)] static extern int ReadProcessMemory(nint proc, nint a, void* buf, nint n, nint* got);
    [DllImport("kernel32", SetLastError = true)] static extern int WriteProcessMemory(nint proc, nint a, void* buf, nint n, nint* got);
    [DllImport("kernel32", SetLastError = true)] static extern int FlushInstructionCache(nint proc, nint a, nint n);
    [DllImport("kernel32", SetLastError = true)] static extern int Wow64GetThreadContext(nint thread, WOW64_CONTEXT* c);
    [DllImport("kernel32", SetLastError = true)] static extern int Wow64SetThreadContext(nint thread, WOW64_CONTEXT* c);
    [DllImport("kernel32", SetLastError = true)] static extern int Wow64GetThreadSelectorEntry(nint thread, uint selector, void* entry);
    [DllImport("kernel32", SetLastError = true)] static extern int GetThreadSelectorEntry(nint thread, uint selector, void* entry);
    [DllImport("kernel32", SetLastError = true)] static extern uint GetFinalPathNameByHandleW(nint file, char* buf, uint n, uint flags);
    [DllImport("kernel32", SetLastError = true)] static extern int CloseHandle(nint h);
    [DllImport("kernel32", SetLastError = true)] static extern int TerminateProcess(nint proc, uint code);
    [DllImport("kernel32", SetLastError = true)] static extern uint SuspendThread(nint thread);
    [DllImport("kernel32", SetLastError = true)] static extern uint ResumeThread(nint thread);
    [DllImport("kernel32", SetLastError = true)] static extern int DebugActiveProcessStop(uint pid);
    [DllImport("kernel32", SetLastError = true)] static extern uint WaitForSingleObject(nint h, uint ms);
    [DllImport("kernel32", SetLastError = true)] static extern int GetExitCodeProcess(nint h, uint* code);

    /// <summary>32-bit register state of the stopped thread (a WOW64_CONTEXT).</summary>
    // rctrace.py:66
    public sealed class Ctx {
        public WOW64_CONTEXT buf; public bool dirty;
        public static readonly Dict<string, long> _OFF = new([("fs", 144), ("edi", 156), ("esi", 160), ("ebx", 164), ("edx", 168), ("ecx", 172), ("eax", 176), ("ebp", 180),
            ("eip", 184), ("eflags", 192), ("esp", 196)]);

        // rctrace.py:71
        public Ctx() { buf.flags = (uint)WOW64_CONTEXT_ALL; }

        /// <summary>a register by its name (getattr(c, "edi")); AttributeError when there is none of that name</summary>
        // rctrace.py:76
        public long __getattr__(string k) {
            if (!_OFF.TryGet(k, out long o)) throw new AttributeError(k);
            fixed (WOW64_CONTEXT* p = &buf) return *(uint*)((byte*)p + o);
        }
        public long fs => buf.fs; public long edi => buf.edi; public long esi => buf.esi; public long ebx => buf.ebx; public long edx => buf.edx; public long ecx => buf.ecx;
        public long eax => buf.eax; public long ebp => buf.ebp; public long eip => buf.eip; public long eflags => buf.eflags; public long esp => buf.esp;

        /// <summary>change a register; a hook's change is written back to the thread when the hook returns</summary>
        // rctrace.py:82
        public void set(string k, long v) {
            long o = _OFF[k];
            fixed (WOW64_CONTEXT* p = &buf) *(uint*)((byte*)p + o) = (uint)(v & 0xffffffff);
            dirty = true;
        }
    }

    /// <summary>Preferred VA of the module's _tls_index, from its PE TLS directory.</summary>
    // rctrace.py:88
    public static long tls_index_va(string dll) {
        var pe = readBytes(dll);
        long e = pe.U32(0x3c);
        long opt = e + 24;
        long @base = pe.U32(opt + 28);
        long rva = pe.U32(opt + 96 + 9 * 8);
        if (rva == 0) throw new ValueError(F("no TLS directory in %s", dll));
        long off = rccl._va2off(pe, @base + rva);
        return pe.U32(off + 8);
    }

    /// <summary>the compiler process (subprocess.Popen): stdout and stderr go into a file</summary>
    public sealed class Child : IDisposable {
        readonly nint h; public readonly uint pid;
        public long? returncode;
        public Child(IEnumerable<string> args, Dict<string, string> env, string cwd, string outfile) => (h, pid) = rccl.start(args, env, cwd, outfile, (uint)DEBUG_ONLY_THIS_PROCESS);
        /// <summary>the exit code, null while it runs</summary>
        public long? poll() {
            uint c = 0;
            if (returncode is null && WaitForSingleObject(h, 0) == 0 && GetExitCodeProcess(h, &c) != 0) returncode = c;
            return returncode;
        }
        public void kill() { if (returncode is null) TerminateProcess(h, 1); }
        public void wait(double seconds) { if (WaitForSingleObject(h, (uint)(seconds * 1000)) == 0) poll(); }
        public void Dispose() => CloseHandle(h);
    }

    /// <summary>a breakpoint: the byte that was there; kind "entry": of the function at va, "ret": at a return address, n calls wait for it</summary>
    public sealed class Bp { public byte orig; public string kind = ""; public long va, n; }
    /// <summary>a thread is between "byte restored" and "byte put back": the breakpoint, the threads that are held meanwhile</summary>
    public sealed class Step { public long tid, addr; public Lst<long> susp = []; }

    // rctrace.py:101
    public sealed class Tracer {
        public readonly string? patch; public readonly Lst<(long, Bytes)>? extra;
        /// <summary>preferred VA -> [(enter, leave)]</summary>
        public readonly Dict<long, Lst<(Func<Tracer, Ctx, Val>? enter, Action<Tracer, Ctx, Val>? leave)>> hooks = new();
        /// <summary>hooked addresses whose breakpoint waits for arm()</summary>
        public readonly Set<long> unarmed = new();
        public Lst<Lst<string>>? _rows;
        public long hits, _tlsidx, deferred, delta;
        /// <summary>number of the thread the event is about; 0 before the first</summary>
        public long tid;
        /// <summary>exceptions handed back to the compiler (code, address, thread, hits so far)</summary>
        public Lst<(long code, long addr, long tid, long hits)> passed = [];
        public Set<long> tids = new(), ever = new();
        public Step? step;
        /// <summary>handle of the compiler process, 0 before it is there</summary>
        public long hproc;
        public Dict<long, nint> threads = new(); public Dict<long, Bp> bps = new(); public Dict<long, long> pending = new();
        public Dict<long, Lst<(long esp, long ret, Action<Tracer, Ctx, Val> leave, Val saved)>> frames = new();
        public Dict<long, long> _tls = new();
        public long? c2base;
        /// <summary>the hooks have what they wanted: the compiler is ended instead of finishing its work (rc -8); listing: false = no listing is written and read</summary>
        public bool enough; public bool listing = true;

        // rctrace.py:102
        public Tracer(string? patch = null, Lst<(long, Bytes)>? extra = null) { this.patch = patch; this.extra = extra; }

        // ---- setup
        /// <summary>the index of the decompiled compiler: [address, size, name, callers, callees]; read once</summary>
        static Lst<Lst<string>>? index;

        // rctrace.py:110
        public long addr(string name) {
            _rows ??= index ??= c2read.load().rows;
            Lst<Lst<string>> hits = new(_rows.Where(r => r[2] == name));
            if (hits.Count == 0) hits = c2read.find(_rows, name);
            if (hits.Count != 1) throw new KeyError(repr(F("%s: %d functions (%s)", name, hits.Count, ", ".Join(hits.Cut(0, 6).Select(h => h[0])))));
            return int64(hits[0][0], 16);
        }
        public long addr(long name) => name;

        /// <summary>armed=False: the hook exists but its breakpoint is only put in by arm() (from another hook)</summary>
        // rctrace.py:120
        public void on(long name, Func<Tracer, Ctx, Val>? enter = null, Action<Tracer, Ctx, Val>? leave = null, bool armed = true) {
            long va = addr(name);
            hooks.SetDefault(va, () => []).Add((enter, leave));
            if (!armed) unarmed.Add(va);
        }
        public void on(string name, Func<Tracer, Ctx, Val>? enter = null, Action<Tracer, Ctx, Val>? leave = null, bool armed = true) => on(addr(name), enter, leave, armed);
        /// <summary>with an `enter` that hands nothing to `leave`</summary>
        public void on(long name, Action<Tracer, Ctx> enter, Action<Tracer, Ctx, Val>? leave = null, bool armed = true) => on(name, (t, c) => { enter(t, c); return default; }, leave, armed);
        public void on(string name, Action<Tracer, Ctx> enter, Action<Tracer, Ctx, Val>? leave = null, bool armed = true) => on(addr(name), enter, leave, armed);

        /// <summary>put a hook's breakpoint in; call from another address's hook (never while this address is being
        /// stepped over). A hit costs two debug events and a suspend / resume of every other thread, so a hook that
        /// matters only inside one function is armed while that function is compiled.</summary>
        // rctrace.py:127
        public void arm(long name) {
            long va = addr(name);
            long a = va + delta;
            if (!bps.Has(a)) {
                bps[a] = new Bp { orig = (byte)mem(a, 1)[0], kind = "entry", va = va };
                ever.Add(a);
                _write(a, [0xcc]);
            }
        }
        public void arm(string name) => arm(addr(name));

        // rctrace.py:138
        public void disarm(long name) {
            long va = addr(name);
            long a = va + delta;
            var bp = bps.Get(a);
            if (bp is not null && bp.kind == "entry") {
                if (!pending.Values.Contains(a)) _write(a, [bp.orig]);
                bps.Del(a);
            }
        }
        public void disarm(string name) => disarm(addr(name));

        // ---- memory of the compiler process
        void Read(long a, void* p, long n) {
            nint got = 0;
            if (ReadProcessMemory((nint)hproc, (nint)a, p, (nint)n, &got) == 0 || got != n) throw new MemoryError(F("read %#x + %d", a, n));
        }

        // rctrace.py:148
        public Bytes mem(long a, long n) {
            var buf = new byte[n];
            fixed (byte* p = buf) Read(a, p, n);
            return new Bytes(buf);
        }

        // rctrace.py:155
        public long u32(long a) { uint v; Read(a, &v, 4); return v; }

        // rctrace.py:158
        public long i32(long a) { int v; Read(a, &v, 4); return v; }

        // rctrace.py:161
        public long u16(long a) { ushort v; Read(a, &v, 2); return v; }

        // rctrace.py:164
        public long u8(long a) { byte v; Read(a, &v, 1); return v; }

        // rctrace.py:167
        public string cstr(long a, long maxlen = 200) {
            Bytes b;
            try {
                b = mem(a, maxlen);
            } catch (MemoryError) {
                var L = new List<byte>();
                foreach (long i in range(maxlen)) {
                    byte ch;
                    try {
                        ch = (byte)u8(a + i);
                    } catch (MemoryError) {
                        break;
                    }
                    L.Add(ch);
                    if (ch == 0) break;
                }
                b = new Bytes(L.ToArray());
            }
            long z = b.Find([0]);
            return (z < 0 ? b : b.Cut(0, z)).Latin1();
        }

        // rctrace.py:182
        public void _write(long a, ReadOnlySpan<byte> b) {
            nint got = 0;
            fixed (byte* p = b) if (WriteProcessMemory((nint)hproc, (nint)a, p, b.Length, &got) == 0 || got != b.Length) throw new MemoryError(F("write %#x", a));
            FlushInstructionCache((nint)hproc, (nint)a, b.Length);
        }

        /// <summary>write bytes into the compiler's memory (data, not code under a breakpoint)</summary>
        // rctrace.py:188
        public void poke(long a, ReadOnlySpan<byte> b) => _write(a, b);

        // rctrace.py:192
        public void poke32(long a, long v) { uint x = (uint)(v & 0xffffffff); _write(a, new ReadOnlySpan<byte>(&x, 4)); }

        // rctrace.py:195
        public long va(long x) => x + delta;

        // rctrace.py:198
        public long arg(Ctx c, long i) => u32(c.esp + 4 + 4 * i);

        // rctrace.py:201
        public long tls(long? tid = null) {
            long id = tid is long q && q != 0 ? q : this.tid;
            if (!_tls.Has(id)) {
                var c = _getctx(id);
                byte* ldt = stackalloc byte[8];
                if (Wow64GetThreadSelectorEntry(threads[id], (uint)c.fs, ldt) == 0 && GetThreadSelectorEntry(threads[id], (uint)c.fs, ldt) == 0)
                    throw new IOException($"selector entry (fs={c.fs:x}, err={Marshal.GetLastPInvokeError()})");
                long blo = *(ushort*)(ldt + 2), bmid = ldt[4], bhi = ldt[7];
                long teb = blo | bmid << 16 | bhi << 24;
                _tls[id] = u32(u32(teb + 0x2c) + 4 * u32(va(_tlsidx)));
            }
            return _tls[id];
        }

        // ---- the run
        /// <summary>-> {"rc", "out", "listing" (text or None), "funcs" (Dict&lt;string, rccl.Func> of rccl.parse_listing), "obj" (Bytes, when want_obj and there is one)}</summary>
        // rctrace.py:214
        public Obj run(string text, IEnumerable<string> flags, IEnumerable<string>? inc = null, double timeout = 300, bool want_obj = false) {
            var (d, env) = rccl.bin_dir(patch, extra);
            _tlsidx = tls_index_va(d + @"\c2.dll");
            using var T = new rccl.Temp("rctr-");
            string t = T.path;
            save(t + @"\c.cpp", text, crlf: false);
            Lst<string> I = new(inc ?? []);
            Lst<string> args = [d + @"\cl.exe", "/nologo", "/c", "/W3", .. flags, .. (I.Count > 0 ? I : rccl.INC).Select(i => "/I" + i),
                .. (listing ? new[] { "/FAsc", "/Fa" + t + @"\c.asm" } : []), "/Fo" + t + @"\c.obj", t + @"\c.cpp"];
            long rc;
            using (var p = new Child(args, env, t, t + @"\out.txt")) {
                try {
                    rc = _loop(p, timeout);
                } finally {
                    if (p.poll() is null) {
                        p.kill();
                        // a hook that raised leaves the compiler stopped inside a debug event: it cannot die until
                        // the debugger lets go, and p.wait() would block for ever (seen 2026-12-22)
                        DebugActiveProcessStop(p.pid);
                    }
                    p.wait(20);
                }
            }
            string @out = read(t + @"\out.txt");
            string? lst = File.Exists(t + @"\c.asm") ? readBytes(t + @"\c.asm").Latin1().Replace("\r\n", "\n").Replace('\r', '\n') : null;
            var r = new Obj([("rc", rc), ("out", @out), ("listing", lst), ("funcs", Val.Of(lst is { Length: > 0 } ? rccl.parse_listing(lst) : new Dict<string, rccl.Func>()))]);
            if (want_obj && File.Exists(t + @"\c.obj")) r["obj"] = Val.Of(readBytes(t + @"\c.obj"));
            return r;
        }

        // rctrace.py:245
        public Ctx _getctx(long tid) {
            var c = new Ctx();
            fixed (WOW64_CONTEXT* p = &c.buf) if (Wow64GetThreadContext(threads[tid], p) == 0) throw new IOException(F("get context: %d", Marshal.GetLastPInvokeError()));
            return c;
        }
        bool Setctx(long tid, Ctx c) { fixed (WOW64_CONTEXT* p = &c.buf) return Wow64SetThreadContext(threads[tid], p) != 0; }

        // rctrace.py:251
        public long _loop(Child p, double timeout) {
            (passed, tids) = ([], new());
            (step, ever, deferred) = (null, new(), 0);
            (hproc, threads, bps, pending, frames) = (0, new(), new(), new(), new());
            (_tls, delta, c2base) = (new(), 0, null);
            DEBUG_EVENT ev; char* path = stackalloc char[600];
            double deadline = time() + timeout;
            long? rc = null;
            while (true) {
                if (WaitForDebugEvent(&ev, 500) == 0) {
                    if (time() > deadline && hproc != 0) {
                        TerminateProcess((nint)hproc, 9);
                        rc = -9;
                    }
                    if (p.poll() is long ended && hproc == 0) return ended;
                    continue;
                }
                long code = ev.code, tid = ev.tid;
                this.tid = tid;
                long cont = DBG_CONTINUE;
                if (code == CREATE_PROCESS_DEBUG_EVENT) {
                    hproc = ev.hproc;
                    threads[tid] = ev.hthread;
                    if (ev.hfile != 0) CloseHandle(ev.hfile);
                } else if (code == CREATE_THREAD_DEBUG_EVENT) {
                    threads[tid] = ev.thread;
                    if (step is not null && SuspendThread(threads[tid]) != 0xffffffff) step.susp.Add(tid);
                } else if (code == EXIT_THREAD_DEBUG_EVENT) {
                    threads.Pop(tid, 0);
                } else if (code == LOAD_DLL_DEBUG_EVENT) {
                    long @base = (long)ev.@base;
                    string name = "";
                    if (ev.hfile != 0) {
                        uint n = GetFinalPathNameByHandleW(ev.hfile, path, 600, 0);
                        if (n is > 0 and < 600) name = new string(path, 0, (int)n);
                        CloseHandle(ev.hfile);
                    }
                    if (name.ToLowerInvariant().EndsWith(@"\c2.dll", StringComparison.Ordinal)) {
                        (c2base, delta) = (@base, @base - PREF_BASE);
                        foreach (long va in hooks) {
                            if (unarmed.Has(va)) continue;
                            long a = va + delta;
                            bps[a] = new Bp { orig = (byte)mem(a, 1)[0], kind = "entry", va = va };
                            ever.Add(a);
                            _write(a, [0xcc]);
                        }
                    }
                } else if (code == EXCEPTION_DEBUG_EVENT) {
                    long xcode = ev.xcode, xaddr = (long)ev.xaddr;
                    if (xcode is STATUS_WX86_BREAKPOINT or STATUS_BREAKPOINT && bps.Has(xaddr)) {
                        _hit(tid, xaddr);
                        if (enough && rc is null) { TerminateProcess((nint)hproc, 8); rc = -8; }
                    } else if (xcode is STATUS_WX86_BREAKPOINT or STATUS_BREAKPOINT && ever.Has(xaddr)) {
                        // our breakpoint was removed after this thread had already run into it: run the real byte
                        var c = _getctx(tid);
                        c.set("eip", xaddr);
                        Setctx(tid, c);
                        deferred += 1;
                    } else if (xcode is STATUS_WX86_BREAKPOINT or STATUS_BREAKPOINT) {
                        // the loader's own breakpoints
                    } else if (xcode is STATUS_WX86_SINGLE_STEP or STATUS_SINGLE_STEP && pending.Has(tid)) {
                        long a = pending.Pop(tid);
                        if (bps.Has(a)) _write(a, [0xcc]);
                        var st = step;
                        step = null;
                        foreach (long t2 in st is not null ? st.susp : []) if (threads.Has(t2)) ResumeThread(threads[t2]);
                    } else {
                        cont = DBG_EXCEPTION_NOT_HANDLED;
                        if (passed.Count < 50) passed.Add((xcode, xaddr, tid, hits));         // exceptions handed back to the compiler (diagnosis)
                    }
                } else if (code == EXIT_PROCESS_DEBUG_EVENT) {
                    rc ??= ev.exit;
                    ContinueDebugEvent(ev.pid, ev.tid, (uint)DBG_CONTINUE);
                    return rc.Value;
                }
                ContinueDebugEvent(ev.pid, ev.tid, (uint)cont);
            }
        }

        // rctrace.py:329
        public void _hit(long tid, long addr) {
            var c = _getctx(tid);
            c.set("eip", addr);
            if (step is not null) {
                // another thread is between "byte restored" and "byte put back": this one waits and hits again
                if (!Setctx(tid, c)) throw new IOException(F("set context: %d", Marshal.GetLastPInvokeError()));
                if (!step.susp.Contains(tid) && SuspendThread(threads[tid]) != 0xffffffff) step.susp.Add(tid);
                deferred += 1;
                return;
            }
            hits += 1;
            tids.Add(tid);
            var bp = bps[addr];
            step = new Step { tid = tid, addr = addr, susp = new(threads.Items.Where(q => q.k != tid && SuspendThread(q.v) != 0xffffffff).Select(q => q.k)) };
            _write(addr, [bp.orig]);
            c.set("eflags", c.eflags | 0x100);
            pending[tid] = addr;
            if (!Setctx(tid, c)) throw new IOException(F("set context: %d", Marshal.GetLastPInvokeError()));
            c.dirty = false;
            var fr = frames.SetDefault(tid, () => []);
            if (bp.kind == "entry") {
                var H = hooks[bp.va];
                for (int i = 0; i < H.Count; i++) {
                    var (enter, leave) = H[i];
                    Val saved = enter is not null ? enter(this, c) : default;
                    if (leave is not null) {
                        long ret = u32(c.esp);
                        fr.Add((c.esp, ret, leave, saved));
                        var b = bps.Get(ret);
                        if (b is null) {
                            bps[ret] = new Bp { orig = (byte)mem(ret, 1)[0], kind = "ret", n = 1 };
                            ever.Add(ret);
                            _write(ret, [0xcc]);
                        } else if (b.kind == "ret") b.n += 1;
                    }
                }
            } else {
                while (fr.Count > 0 && fr[-1].esp < c.esp) {
                    var (_, ret, leave, saved) = fr.Pop();
                    var b = bps.Get(ret);
                    if (b is not null && b.kind == "ret") {
                        b.n -= 1;
                        if (b.n <= 0) {
                            if (ret != addr) _write(ret, [b.orig]);
                            bps.Del(ret);
                        }
                    }
                    if (ret == addr) leave(this, c, saved);
                }
            }
            if (c.dirty && !Setctx(tid, c)) throw new IOException(F("set context: %d", Marshal.GetLastPInvokeError()));
        }
    }

    // rctrace.py:381
    public static void main(Lst<string> argv) {
        if (argv.Count >= 3 && argv[0] == "count") {
            var t = new Tracer();
            var n = new Dict<string, long>();
            foreach (string name in argv.Cut(2)) {
                n[name] = 0;
                t.on(name, enter: (t, c) => { n[name] += 1; });
            }
            double t0 = time();
            var r = t.run(read(argv[1]), ["/O2"]);
            print("rc", r["rc"], "functions", r["funcs"].As<Dict<string, rccl.Func>>()!.Count, "hits", t.hits, F("%.2f s", time() - t0));
            foreach (var (k, v) in n.Items) print(F("  %-36s %d", k, v));
            if (r["rc"].Truth) print(r.Str("out").Cut(0, 600));
            return;
        }
        print(DOC);
        throw new SystemExit(2);
    }
}

public static unsafe partial class rccl {
    /// <summary>starts a program whose stdout and stderr go into a file -> (handle of the process, its number); how: further flags of CreateProcess</summary>
    internal static (nint, uint) start(IEnumerable<string> args, Dict<string, string> env, string cwd, string outfile, uint how) {
        static IOException error(string what) => new(what + ": " + new Win32Exception(Marshal.GetLastPInvokeError()).Message);
        var sa = new SA { n = sizeof(SA), inherit = 1 };
        nint nul = CreateFileW("NUL", 0x80000000, 3, ref sa, 3, 0, 0), file = CreateFileW(outfile, 0x40000000, 3, ref sa, 2, 0x80, 0), size = 0;
        if (file == -1) throw error(outfile);
        InitializeProcThreadAttributeList(0, 1, 0, ref size); nint list = Marshal.AllocHGlobal(size);
        try {
            if (InitializeProcThreadAttributeList(list, 1, 0, ref size) == 0) throw error("attribute list");
            nint* give = stackalloc nint[] { nul, file };
            if (UpdateProcThreadAttribute(list, 0, 0x20002, give, 2 * sizeof(nint), 0, 0) == 0) throw error("attribute list");     // only these two handles go to the new process
            var si = new SI { cb = sizeof(SI), flags = 0x100, stdin = nul, stdout = file, stderr = file, list = list };
            string block = string.Concat(env.Items.OrderBy(e => e.k, StringComparer.OrdinalIgnoreCase).Select(e => e.k + "=" + e.v + "\0")) + "\0";
            PI pi;
            fixed (char* c = cmdline(args) + "\0", e = block) if (CreateProcessW(null, c, 0, 0, 1, 0x00080400 | HIDDEN | how, e, cwd, ref si, out pi) == 0) throw error("CreateProcess");
            DeleteProcThreadAttributeList(list); CloseHandle(pi.thread);
            return (pi.process, pi.pid);
        } finally { Marshal.FreeHGlobal(list); CloseHandle(file); CloseHandle(nul); }
    }
}
