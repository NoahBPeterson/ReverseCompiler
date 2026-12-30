using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

/// <summary>The real compiler as an oracle, stock or with single passes switched off by a byte patch of c2.dll.
/// 
/// Nothing here models the compiler: it runs cl.exe 17.00.61030 (local/vs2012) and reads its own /FAsc listing.
/// A patch set is a copy of the compiler's bin directory (17 MB) under local/patched/bin/&lt;key>/ with bytes of c2.dll
/// replaced at given virtual addresses (image base 0x10000000, the addresses of local/c2decomp).
/// 
///   rc rccl FILE.cpp [--flags "/O2 /GS- ..."] [--patch nosched] [--func NAME]   listing of one function
/// 
/// PATCHES (each from the decompiled code, named in docs/compiler/rc_passes.md):
///   nosched   Schedule (100bf7e0, called only from dop2_PreEncode) returns at once: the emitted order is the
///             order the instructions had after register allocation and the late optimizer.
///   nolgo / nopeeps / nocodemotion / nolabels / noprolog / nofoldcheap / nosubsume: the pass named in PATCHES
///             returns at once (measured effect per pass: docs/compiler/rc_passes.md section 4).</summary>
public static unsafe partial class rccl {
    /// <summary>a path as the compiler gets it: with backslashes</summary>
    static string win(string p) => p.Replace('/', '\\');
    public static readonly string BIN = win(rcpath.in_project("local/patched/bin"));
    public static readonly Lst<string> INC = [win(rcpath.in_project("local/f4check/include"))];
    public static readonly Dict<string, Lst<(long, Bytes)>> PATCHES = new([
        ("nosched", [(0x100bf7e0, new([0xc3]))]),             // Schedule(func, int)
        ("nolgo", [(0x1007bac0, new([0xc2, 0x08, 0x00]))]),   // LateGlobalOptimize(func, int, int, int): two stack arguments
        ("nopeeps", [(0x100805c0, new([0xc3]))]),             // Peeps(func): the post-lowering peepholes
        ("nocodemotion", [(0x10048d90, new([0xc3]))]),        // FgCodeMotion(func)
        ("nolabels", [(0x100b2c30, new([0xc3]))]),            // FgCoalesceLabels(func)
        ("noprolog", [(0x100487a0, new([0xc3]))]),            // MdmOptimizeProlog(func)
        ("nofoldcheap", [(0x10066040, new([0xc3]))]),         // NColFoldTooCheap(n): register allocator's cheap-fold step
        ("nosubsume", [(0x1009ab40, new([0xc3]))]),           // NColSubsumption(n)
    ]);

    // rccl.py:44
    public static long _va2off(Bytes pe, long va) {
        long e_lfanew = pe.U32(0x3c);
        long nsec = pe.U16(e_lfanew + 6);
        long opt = pe.U16(e_lfanew + 20);
        long @base = pe.U32(e_lfanew + 24 + 28);
        long sec = e_lfanew + 24 + opt;
        foreach (var i in range(nsec)) {
            var (vsz, rva, rsz, raw) = (pe.U32(sec + i * 40 + 8), pe.U32(sec + i * 40 + 12), pe.U32(sec + i * 40 + 16), pe.U32(sec + i * 40 + 20));
            if (rva <= va - @base && va - @base < rva + max(vsz, rsz)) return va - @base - rva + raw;
        }
        throw new ValueError(F("va %x not in a section", va));
    }
    /// <summary>the same for bytes that are being changed</summary>
    public static long _va2off(byte[] pe, long va) => _va2off(new Bytes(pe), va);

    /// <summary>(folder of cl.exe, environment it runs in): F4_MSVC_ROOT names another place than local/vs2012</summary>
    // rccl.py:57
    public static (string, Dict<string, string>) stock() {
        string root = win(env("F4_MSVC_ROOT") is { Length: > 0 } r ? r : rcpath.in_project("local/vs2012")).TrimEnd('\\');
        string vs = root + @"\Program Files\Microsoft Visual Studio 11.0", kits = root + @"\Windows Kits\8.0", d = vs + @"\VC\bin\x86_amd64";
        if (!File.Exists(d + @"\cl.exe")) throw new SystemExit(1, F("no compiler at %s: put Visual C++ 2012 into local/vs2012 or name its folder in F4_MSVC_ROOT", d + @"\cl.exe"));
        Dict<string, string> E = new(Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().Select(e => (((string)e.Key).ToUpperInvariant(), (string?)e.Value ?? "")).OrderBy(e => e.Item1, StringComparer.Ordinal));
        E["INCLUDE"] = string.Join(";", vs + @"\VC\include", kits + @"\Include\shared", kits + @"\Include\um");
        E["PATH"] = string.Join(";", vs + @"\Common7\IDE", vs + @"\VC\bin", E.Get("PATH", ""));                       // the IDE folder holds mspdb*.dll / msobj*.dll / mspdbsrv.exe
        return (d, E);
    }

    /// <summary>set: what bin_dir answers instead (rcforce puts its own compiler folder there for one run)</summary>
    public static Func<string?, Lst<(long, Bytes)>?, (string, Dict<string, string>)>? bin_dir_as;

    /// <summary>Directory holding cl.exe: the stock one, or a patched copy (patch = a PATCHES key, or several joined by +;
    /// extra = [(va, bytes)] for an ad hoc patch, keyed by its hash).</summary>
    // rccl.py:62
    public static (string, Dict<string, string>) bin_dir(string? patch = null, Lst<(long, Bytes)>? extra = null) {
        if (bin_dir_as is not null) return bin_dir_as(patch, extra);
        // RC_CLPATCH="ADDR=HEX+ADDR=HEX": every compilation of this process with these bytes of c2.dll (a question to the compiler, never for a result)
        if (patch is null && extra is null && Environment.GetEnvironmentVariable("RC_CLPATCH") is { Length: > 0 } cp)
            extra = [.. cp.Split('+').Select(x => x.Split('=')).Select(x => (Convert.ToInt64(x[0], 16), Bytes.FromHex(x[1])))];
        var (sdir, env) = stock();
        Lst<(long, Bytes)> edits = [];
        foreach (var k in on(patch) ? patch.SplitBy("+") : []) edits.Extend(PATCHES[k]);
        edits.Extend(extra ?? []);
        if (!on(edits)) return (sdir, env);
        string key = (on(patch) ? patch : "x") + (!on(extra) ? "" : "_" + sha1(repr(extra)).Cut(0, 8));
        string d = BIN + "\\" + key;
        string mark = d + @"\.patched";
        string want = repr(sorted(edits));
        if (!File.Exists(mark) || read(mark) != want) {
            if (Directory.Exists(d)) Directory.Delete(d, true);
            copytree(sdir, d);
            var pe = File.ReadAllBytes(d + @"\c2.dll");
            foreach (var (va, b) in edits) {
                long o = _va2off(pe, va);
                b.b.CopyTo(pe, o);
            }
            File.WriteAllBytes(d + @"\c2.dll", pe);
            save(mark, want);
        }
        env = env.Copy();
        env["PATH"] = d + ";" + env.Get("PATH", "");
        return (d, env);
    }
    static void copytree(string from, string to) {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(from)) File.Copy(f, to + "\\" + Path.GetFileName(f));
        foreach (var f in Directory.EnumerateDirectories(from)) copytree(f, to + "\\" + Path.GetFileName(f));
    }

    // rccl.py:91
    public partial class Ins : IRepr {
        public long off;
        public Bytes raw;
        public string text;
        public long? line;
        public string? label, file;

        // rccl.py:94
        public Ins(long off, Bytes raw, string text, long? line, string? label = null, string? file = null) =>
            (this.off, this.raw, this.text, this.line, this.label, this.file) = (off, raw, text, line, label, file);

        // rccl.py:97
        public string Repr() => F("%04x L%s %s", off, line, text);
    }

    public static readonly Rx _INS = re.compile(@"^  ([0-9a-f]{5})\t((?:[0-9a-f]{2} ?)+?)\s*(?:\t ?(\S.*))?$");
    public static readonly Rx _CONT = re.compile(@"^\t((?:[0-9a-f]{2} ?)+?)\s*(?:\t+ ?(\S.*))?$");
    public static readonly Rx _LINE = re.compile(@"^; (\d+)\s+:");
    public static readonly Rx _LINE2 = re.compile(@"^; Line (\d+)");
    public static readonly Rx _FILE = re.compile(@"^; File (.*)$");
    public static readonly Rx _PROC = re.compile(@"^(\S+)\s+PROC\b");
    public static readonly Rx _ENDP = re.compile(@"^(\S+)\s+ENDP\b");
    public static readonly Rx _LAB = re.compile(@"^(\$\S+):");
    public static readonly Rx _SLOT = re.compile(@"^(\S+) = (-?\d+)");
    static readonly Rx BLANKS = re.compile(@"\s+");

    // rccl.py:112
    public static string _clean(string? t) => BLANKS.sub(" ", (t ?? "").Split(';')[0].Replace("\t", " ")).Strip();

    /// <summary>{decorated name: {"ins": [Ins], "slots": {name: frame offset}, "labels": {name: off}}} from a /FAsc listing.
    /// A long instruction is split over two lines (bytes, then the rest of the bytes with the text); a source line is
    /// announced as `; N : text` and holds for the instructions after it (several announced in a row: the last one,
    /// which is what the line table says; the earlier ones own no instruction).</summary>
    // rccl.py:116
    public static Dict<string, Func> parse_listing(string txt) {
        Dict<string, Func> @out = new();
        Func? cur = null;
        long? line = null;
        string? file = null;
        Dict<string, long> slots = new();
        string? pend_label = null;
        foreach (var raw0 in txt.Split('\n')) {
            string raw = raw0.RStrip("\r"); M? m;
            if (!raw.StartsWith(';')) {
                m = _PROC.match(raw);
                if (m is not null) {
                    cur = new Func { ins = [], slots = slots, labels = new() };
                    @out[m.g(1)] = cur;
                    slots = new();
                    line = null;
                    continue;
                }
                if (_ENDP.Is(raw)) {
                    cur = null;
                    continue;
                }
            }
            if (cur is null) {
                m = _SLOT.match(raw);
                if (m is not null) slots[m.g(1)] = int64(m.g(2));
                else if (raw.Contains("SEGMENT") && !raw.StartsWith(';')) slots = new();
                m = _FILE.match(raw);
                if (m is not null) file = m.g(1).Strip();
                continue;
            }
            m = _LINE.match(raw) ?? _LINE2.match(raw);
            if (m is not null) {
                line = int64(m.g(1));
                continue;
            }
            m = _FILE.match(raw);
            if (m is not null) {
                file = m.g(1).Strip();
                continue;
            }
            m = _LAB.match(raw);
            if (m is not null) {
                pend_label = m[1];
                continue;
            }
            m = _INS.match(raw);
            if (m is not null) {
                long off = int64(m.g(1), 16);
                var b = Bytes.FromHex(m.g(2).Replace(" ", ""));
                if (on(pend_label)) cur.labels[pend_label] = off;
                cur.ins.Add(new Ins(off, b, _clean(m[3]), line, pend_label, file));
                pend_label = null;
                continue;
            }
            m = _CONT.match(raw);
            if (m is not null && on(cur.ins)) {
                var x = cur.ins[-1];
                x.raw += Bytes.FromHex(m.g(1).Replace(" ", ""));
                if (on(m[2]) && !on(x.text)) x.text = _clean(m[2]);
            }
        }
        return @out;
    }

    /// <summary>a folder for one run of the compiler, gone at the end</summary>
    public sealed class Temp : IDisposable {
        public readonly string path;
        public Temp(string prefix) {
            do path = Path.GetTempPath().TrimEnd('\\') + "\\" + prefix + new string(System.Security.Cryptography.RandomNumberGenerator.GetItems<char>("abcdefghijklmnopqrstuvwxyz0123456789_", 8)); while (Directory.Exists(path));
            Directory.CreateDirectory(path);
        }
        public void Dispose() {
            for (int i = 0; ; i++)
                try { Directory.Delete(path, true); return; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i == 50) return; Thread.Sleep(20); }
        }
    }

    /// <summary>-> {"rc", "out", "listing" (text or None), "funcs" (parse_listing), "obj" (bytes, when want_obj)}</summary>
    // rccl.py:180
    public static Res compile_text(string text, Lst<string> flags, string? patch = null, Lst<(long, Bytes)>? extra = null, Lst<string>? inc = null, bool want_obj = false, long timeout = 300) {
        var (d, env) = bin_dir(patch, extra);
        using var T = new Temp("rccl-");
        string t = T.path;
        save(t + @"\c.cpp", text, crlf: false);
        Lst<string> args = [d + @"\cl.exe", "/nologo", "/c", "/W3", .. flags, .. (on(inc) ? inc : INC).Select(i => "/I" + i),
            "/FAsc", "/Fa" + t + @"\c.asm", "/Fo" + t + @"\c.obj", t + @"\c.cpp"];
        long rc; string @out;
        try {
            var p = call(args, env, t, timeout);
            (rc, @out) = (p.Item1, p.Item2.Utf8());
        } catch (TimeoutExpired) {
            return new Res { rc = -9, @out = "timeout", listing = null, funcs = new() };
        }
        string? lst = File.Exists(t + @"\c.asm") ? readBytes(t + @"\c.asm").Latin1().Replace("\r\n", "\n").Replace('\r', '\n') : null;
        var res = new Res { rc = rc, @out = @out, listing = lst, funcs = on(lst) ? parse_listing(lst) : new() };
        if (want_obj && File.Exists(t + @"\c.obj")) res.obj = readBytes(t + @"\c.obj");
        return res;
    }

    /// <summary>the function whose decorated name contains `name` (longest body on ties)</summary>
    // rccl.py:201
    public static string? pick(Dict<string, Func> funcs, string name) {
        Lst<(long, string)> c = new(funcs.Items.Where(q => q.k.Contains(name)).Select(q => ((long)q.v.ins.Count, q.k)));
        return on(c) ? max(c).Item2 : null;
    }

    // ---- one run of a program: stdout and stderr go into one pipe, so that their lines stay in the order they were written in
    [StructLayout(LayoutKind.Sequential)] struct SA { public int n; public nint sd; public int inherit; }
    [StructLayout(LayoutKind.Sequential)] struct SI {
        public int cb; public nint reserved, desktop, title; public int x, y, w, h, cx, cy, fill, flags; public short show, n2; public nint r2, stdin, stdout, stderr; public nint list;
    }
    [StructLayout(LayoutKind.Sequential)] struct PI { public nint process, thread; public uint pid, tid; }
    [DllImport("kernel32", SetLastError = true)] static extern int CreatePipe(out nint r, out nint w, ref SA sa, int size);
    [DllImport("kernel32", SetLastError = true)] static extern int SetHandleInformation(nint h, int mask, int flags);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern nint CreateFileW(string name, uint access, uint share, ref SA sa, uint how, uint flags, nint template);
    [DllImport("kernel32", SetLastError = true)] static extern int InitializeProcThreadAttributeList(nint list, int n, int flags, ref nint size);
    [DllImport("kernel32", SetLastError = true)] static extern int UpdateProcThreadAttribute(nint list, uint flags, nint attr, nint* value, nint size, nint prev, nint back);
    [DllImport("kernel32")] static extern void DeleteProcThreadAttributeList(nint list);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern int CreateProcessW(string? app, char* cmd, nint psa, nint tsa, int inherit, uint flags, char* env, string? cwd, ref SI si, out PI pi);
    [DllImport("kernel32", SetLastError = true)] static extern uint WaitForSingleObject(nint h, uint ms);
    [DllImport("kernel32", SetLastError = true)] static extern int GetExitCodeProcess(nint h, out uint code);
    [DllImport("kernel32")] static extern int CloseHandle(nint h);
    [DllImport("kernel32")] static extern uint GetConsoleCP();
    /// <summary>a program without a console starts others without a window; else they share its console (a console of their own costs time at every start)</summary>
    static readonly uint HIDDEN = GetConsoleCP() == 0 ? 0x08000000u : 0;

    /// <summary>arguments as one command line (subprocess.list2cmdline)</summary>
    public static string cmdline(IEnumerable<string> args) {
        var b = new System.Text.StringBuilder();
        foreach (var a in args) {
            if (b.Length > 0) b.Append(' ');
            bool q = a.Contains(' ') || a.Contains('\t') || a.Length == 0; int n = 0;
            if (q) b.Append('"');
            foreach (char c in a) {
                if (c == '\\') { n++; continue; }
                if (c == '"') b.Append('\\', 2 * n + 1); else b.Append('\\', n);
                n = 0; b.Append(c);
            }
            b.Append('\\', q ? 2 * n : n);
            if (q) b.Append('"');
        }
        return b.ToString();
    }
    /// <summary>runs a program and waits for its end: (exit code, everything it wrote); TimeoutExpired after that many seconds, it and what it started are ended then</summary>
    public static (long, Bytes) call(IEnumerable<string> args, Dict<string, string> env, string? cwd, double timeout) {
        static T ok<T>(T x) where T : System.Numerics.INumber<T> => x != T.Zero ? x : throw new IOException(new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);
        var sa = new SA { n = sizeof(SA), inherit = 1 };
        ok(CreatePipe(out nint r, out nint w, ref sa, 0)); using var rd = new SafeFileHandle(r, true);
        ok(SetHandleInformation(r, 1, 0));
        nint nul = CreateFileW("NUL", 0x80000000, 3, ref sa, 3, 0, 0), size = 0;
        InitializeProcThreadAttributeList(0, 1, 0, ref size); nint list = Marshal.AllocHGlobal(size); PI pi;
        try {
            ok(InitializeProcThreadAttributeList(list, 1, 0, ref size));
            nint* give = stackalloc nint[] { nul, w };
            ok(UpdateProcThreadAttribute(list, 0, 0x20002, give, 2 * sizeof(nint), 0, 0));                         // only these two handles go to the new process
            var si = new SI { cb = sizeof(SI), flags = 0x100, stdin = nul, stdout = w, stderr = w, list = list };
            string block = string.Concat(env.Items.OrderBy(e => e.k, StringComparer.OrdinalIgnoreCase).Select(e => e.k + "=" + e.v + "\0")) + "\0";
            fixed (char* c = cmdline(args) + "\0", e = block) ok(CreateProcessW(null, c, 0, 0, 1, 0x00080400 | HIDDEN, e, cwd, ref si, out pi));   // own handle list, Unicode environment
            DeleteProcThreadAttributeList(list);
        } finally { Marshal.FreeHGlobal(list); CloseHandle(w); CloseHandle(nul); }
        CloseHandle(pi.thread); bool late = false;
        try {
            using var clock = new Timer(_ => { late = true; try { using var p = System.Diagnostics.Process.GetProcessById((int)pi.pid); p.Kill(true); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } }, null, (long)(timeout * 1000), Timeout.Infinite);
            var o = new MemoryStream(); var b = new byte[1 << 14];
            using (var f = new FileStream(rd, FileAccess.Read, 0)) while (f.Read(b) is int n and > 0) o.Write(b, 0, n);
            WaitForSingleObject(pi.process, 0xffffffff);
            if (late) throw new TimeoutExpired($"timed out after {timeout} seconds");
            GetExitCodeProcess(pi.process, out uint code);
            return (code, new Bytes(o.ToArray()));
        } finally { CloseHandle(pi.process); }
    }

    // rccl.py:207
    public static void main(Lst<string> argv) {
        string f = argv[0];
        Lst<string> flags = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
        string? patch = null, func = null;
        long i = 1;
        while (i < argv.Count) {
            if (argv[i] == "--flags") {
                flags = argv[i + 1].Words();
                i += 2;
            } else if (argv[i] == "--patch") {
                patch = argv[i + 1];
                i += 2;
            } else if (argv[i] == "--func") {
                func = argv[i + 1];
                i += 2;
            } else i += 1;
        }
        var r = compile_text(read(f), flags, patch);
        if (r.rc != 0) {
            print(r.@out!.Cut(-2000));
            return;
        }
        Lst<string?> names = on(func) ? [pick(r.funcs, func)] : new(sorted(r.funcs.Keys, k => -(long)r.funcs[k].ins.Count).Cut(0, 1));
        foreach (var n in names) {
            if (!on(n)) continue;
            print(F("== %s: %d instructions", n, r.funcs[n].ins.Count));
            foreach (var x in r.funcs[n].ins) print(F("%05x L%-5s %-22s %s%s", x.off, x.line, x.raw.Hex().Cut(0, 22), on(x.label) ? x.label + ": " : "", x.text));
        }
    }
}
