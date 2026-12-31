// Files, processes, time and the small helpers of Python's library the project uses.
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

public sealed class TimeoutExpired(string m) : PyError(m);
/// <summary>result of a finished process</summary>
public sealed record Done(long returncode, string stdout, string stderr, Bytes raw);

public static partial class Py {
    // ---- time

    static readonly DateTime ZERO = DateTime.UnixEpoch;
    /// <summary>time.time()</summary>
    public static double time() => (DateTime.UtcNow - ZERO).TotalSeconds;
    /// <summary>time.strftime(format) of now, with %Y %m %d %H %M %S</summary>
    public static string strftime(string f) { var t = DateTime.Now; return re.sub("%([YmdHMSyjb%])", m => m.g(1) switch { "Y" => t.ToString("yyyy"), "m" => t.ToString("MM"), "d" => t.ToString("dd"), "H" => t.ToString("HH"), "M" => t.ToString("mm"), "S" => t.ToString("ss"), "y" => t.ToString("yy"), "j" => t.DayOfYear.ToString("000"), "b" => t.ToString("MMM"), _ => "%" }, f); }

    // ---- environment and files

    /// <summary>os.environ.get(name)</summary>
    public static string? env(string name) => Environment.GetEnvironmentVariable(name);
    public static string env(string name, string dflt) => Environment.GetEnvironmentVariable(name) ?? dflt;
    /// <summary>a / b / c with forward slashes</summary>
    public static string path(params string[] p) => Path.Combine(p).Replace('\\', '/');
    /// <summary>open(p, encoding="utf-8").read(): line ends become "\n" as in Python's text mode, a byte order mark stays as "\ufeff"</summary>
    public static string read(string p) => new UTF8Encoding(false).GetString(File.ReadAllBytes(p)).Replace("\r\n", "\n").Replace('\r', '\n');
    public static Bytes readBytes(string p) => new(File.ReadAllBytes(p));
    /// <summary>open(p, "w", encoding="utf-8").write(s).  crlf: Python's text mode on Windows without newline="\n" writes "\r\n"</summary>
    public static void save(string p, string s, bool crlf = true) => File.WriteAllText(p, crlf ? s.Replace("\n", "\r\n") : s, new UTF8Encoding(false));
    /// <summary>open(p, "a", encoding="utf-8").write(s)</summary>
    public static void append(string p, string s, bool crlf = true) => File.AppendAllText(p, crlf ? s.Replace("\n", "\r\n") : s, new UTF8Encoding(false));
    /// <summary>open(p, mode) for writing many lines</summary>
    public static StreamWriter writer(string p, bool more = false, bool crlf = true) => new(p, more, new UTF8Encoding(false)) { NewLine = crlf ? "\r\n" : "\n" };
    /// <summary>the lines of a text file without their ends</summary>
    public static IEnumerable<string> lines(string p) { using var r = new StreamReader(p, new UTF8Encoding(false), false); while (r.ReadLine() is string l) yield return l; }
    /// <summary>os.listdir, sorted by code as sorted() of Python does</summary>
    public static Lst<string> listdir(string p) => sorted(Directory.EnumerateFileSystemEntries(p).Select(x => Path.GetFileName(x)!));

    // ---- processes

    /// <summary>subprocess.run(args, capture_output=True ..).  merge: stderr goes into stdout; timeout in seconds: the whole process tree ends, TimeoutExpired</summary>
    public static Done run(IEnumerable<string> args, string? cwd = null, IEnumerable<(string, string)>? env = null, double? timeout = null, bool merge = false, string? input = null, Encoding? enc = null) {
        var a = args.ToArray(); var si = new ProcessStartInfo(a[0]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        for (int i = 1; i < a.Length; i++) si.ArgumentList.Add(a[i]);
        if (cwd is not null) si.WorkingDirectory = cwd;
        if (env is not null) { si.Environment.Clear(); foreach (var (k, v) in env) si.Environment[k] = v; }
        Process Start() { try { return Process.Start(si)!; } catch (System.ComponentModel.Win32Exception x) when (x.NativeErrorCode is 2 or 3) { throw new FileNotFoundException(x.Message); } }
        using var p = Start(); var o = new MemoryStream(); var e = merge ? o : new MemoryStream();
        Task Pump(Stream from, MemoryStream to) => Task.Run(() => { var b = new byte[1 << 14]; int n; while ((n = from.Read(b)) > 0) lock (to) to.Write(b, 0, n); });
        var t1 = Pump(p.StandardOutput.BaseStream, o); var t2 = Pump(p.StandardError.BaseStream, e);
        if (input is not null) p.StandardInput.Write(input); p.StandardInput.Close();
        if (!p.WaitForExit(timeout is double s ? TimeSpan.FromSeconds(s) : Timeout.InfiniteTimeSpan)) { try { p.Kill(true); } catch (InvalidOperationException) { } p.WaitForExit(); throw new TimeoutExpired($"{a[0]} timed out after {timeout} seconds"); }
        Task.WaitAll(t1, t2); enc ??= Encoding.UTF8;
        string Text(MemoryStream m) => enc.GetString(m.ToArray()).Replace("\r\n", "\n").Replace('\r', '\n');
        return new(p.ExitCode, Text(o), merge ? "" : Text(e), new Bytes(o.ToArray()));
    }

    // ---- numbers in bytes (struct.pack)

    public static Bytes U16(long v) { var b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)v); return new(b); }
    public static Bytes U32(long v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)v); return new(b); }
    public static Bytes I32(long v) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, (int)v); return new(b); }
    public static Bytes U64(Int v) { var b = new byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(b, (ulong)v); return new(b); }
    public static Bytes I64(long v) { var b = new byte[8]; BinaryPrimitives.WriteInt64LittleEndian(b, v); return new(b); }
    /// <summary>v.to_bytes(n, "little")</summary>
    public static Bytes le(Int v, long n) { var b = new byte[n]; for (int i = 0; i < n; i++) { b[i] = (byte)(v & 255); v >>= 8; } return v == 0 || v == -1 ? new(b) : throw new OverflowException("int too big to convert"); }
    /// <summary>the 4 bytes of a float as a number: struct.unpack("&lt;I", struct.pack("&lt;f", x))</summary>
    public static long bitsF(double x) => BitConverter.SingleToUInt32Bits((float)x);
    public static Int bitsD(double x) => BitConverter.DoubleToUInt64Bits(x);
    /// <summary>struct.unpack("&lt;f", struct.pack("&lt;I", v))</summary>
    public static double asF(long v) => BitConverter.UInt32BitsToSingle((uint)v);
    public static double asD(Int v) => BitConverter.UInt64BitsToDouble((ulong)v);

    // ---- hashlib, zlib, bisect, itertools, statistics

    public static string sha1(Bytes b) => Convert.ToHexStringLower(SHA1.HashData(b.b));
    public static string sha1(string s) => sha1(s.Encode());
    public static string md5(Bytes b) => Convert.ToHexStringLower(MD5.HashData(b.b));
    public static string md5(string s) => md5(s.Encode());
    public static Bytes compress(Bytes b) { var m = new MemoryStream(); using (var z = new ZLibStream(m, CompressionLevel.Optimal)) z.Write(b.b); return new(m.ToArray()); }
    public static Bytes decompress(Bytes b) { using var z = new ZLibStream(new MemoryStream(b.b), CompressionMode.Decompress); var m = new MemoryStream(); z.CopyTo(m); return new(m.ToArray()); }
    /// <summary>bisect.bisect_left / bisect_right of a sorted list</summary>
    public static long bisect_left<T>(IReadOnlyList<T> a, T x) { int lo = 0, hi = a.Count; while (lo < hi) { int m = (lo + hi) / 2; if (cmp(a[m], x) < 0) lo = m + 1; else hi = m; } return lo; }
    public static long bisect_right<T>(IReadOnlyList<T> a, T x) { int lo = 0, hi = a.Count; while (lo < hi) { int m = (lo + hi) / 2; if (cmp(x, a[m]) < 0) hi = m; else lo = m + 1; } return lo; }
    /// <summary>itertools.product(*s): the last one changes fastest</summary>
    public static IEnumerable<Lst<T>> product<T>(params IReadOnlyList<T>[] s) {
        if (s.Any(x => x.Count == 0)) yield break; var i = new int[s.Length];
        while (true) { var r = new Lst<T>(); for (int k = 0; k < s.Length; k++) r.Add(s[k][i[k]]); yield return r; int p = s.Length - 1; while (p >= 0 && ++i[p] == s[p].Count) i[p--] = 0; if (p < 0) yield break; }
    }
    /// <summary>itertools.combinations(s, k)</summary>
    public static IEnumerable<Lst<T>> combinations<T>(IReadOnlyList<T> s, int k) {
        int n = s.Count; if (k > n) yield break; var i = Enumerable.Range(0, k).ToArray();
        while (true) { yield return new(i.Select(x => s[x])); int p = k - 1; while (p >= 0 && i[p] == p + n - k) p--; if (p < 0) yield break; i[p]++; for (int q = p + 1; q < k; q++) i[q] = i[q - 1] + 1; }
    }
    /// <summary>itertools.permutations(s)</summary>
    public static IEnumerable<Lst<T>> permutations<T>(IReadOnlyList<T> s) {
        if (s.Count == 0) { yield return []; yield break; }
        for (int i = 0; i < s.Count; i++) foreach (var r in permutations<T>([.. s.Where((_, k) => k != i)])) { r.Insert(0, s[i]); yield return r; }
    }
    public static double median(IEnumerable<double> s) { var a = sorted(s); int n = a.Count; return n == 0 ? throw new ValueError("no median for empty data") : n % 2 == 1 ? a[n / 2] : (a[n / 2 - 1] + a[n / 2]) / 2; }
    public static double mean(IEnumerable<double> s) => s.Average();
}

/// <summary>work spread over processes of this program (concurrent.futures.ProcessPoolExecutor): modules keep what they found in static tables, so no threads</summary>
public static class Pool {
    /// <summary>the functions a worker can be asked for, by name; argument and result have to go through JSON</summary>
    public static readonly Dictionary<string, Func<Val, object?>> jobs = [];
    /// <summary>RC_WORKERMB: memory in MB above which a worker is replaced by a new one between two jobs (1500).  RC_WORKERHEAP: a job that needs more than this many MB fails with an error (0: no limit)</summary>
    static readonly long LARGEST = long.TryParse(Environment.GetEnvironmentVariable("RC_WORKERMB"), out long mb) ? mb : 1500, HEAP = long.TryParse(Environment.GetEnvironmentVariable("RC_WORKERHEAP"), out long hp) ? hp : 0;
    /// <summary>[job(x) for x in items] on n processes, in the order of the items; an error in a job is raised at its place.  job: "module.function", a static method with one Val parameter; argument and
    /// result go through JSON (a tuple becomes a list: read it with v[0], v[1] ..).  With a limit in seconds an item that takes longer, or that ends its worker, gives [item, "no result: .."] and a new worker goes on</summary>
    public static IEnumerable<Val> map(string job, IEnumerable<object?> items, long n, double limit = 0) {
        var X = items.ToArray(); n = Math.Max(1, Math.Min(n, X.Length)); if (X.Length == 0) yield break;
        var R = new Val[X.Length]; var ok = new ManualResetEventSlim[X.Length]; for (int i = 0; i < ok.Length; i++) ok[i] = new(false);
        var bad = new string?[X.Length]; int next = -1; bool stop = false; var P = new List<Process>();
        for (int w = 0; w < n; w++) {
            var cl = Environment.GetCommandLineArgs();
            bool viaDotnet = Path.GetFileName(Environment.ProcessPath!) is "dotnet" or "dotnet.exe" && cl.Length > 0 && cl[0].EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            string[] cmd = viaDotnet ? [Environment.ProcessPath!, cl[0], "worker"] : [Environment.ProcessPath!, "worker"];
            var si = new ProcessStartInfo(cmd[0]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = new UTF8Encoding(false), StandardInputEncoding = new UTF8Encoding(false) };
            for (int k = 1; k < cmd.Length; k++) si.ArgumentList.Add(cmd[k]);
            if (HEAP > 0) si.Environment["DOTNET_GCHeapHardLimit"] = (HEAP << 20).ToString("x");
            var p = Process.Start(si)!; P.Add(p);
            void again() { try { p.Kill(true); } catch (InvalidOperationException) { } p = Process.Start(si)!; lock (P) P.Add(p); }
            new Thread(() => {
                int i; var looked = Stopwatch.StartNew();
                while (!stop && (i = Interlocked.Increment(ref next)) < X.Length) {
                    bool late = false; using var watch = limit <= 0 ? null : new Timer(_ => { late = true; try { p.Kill(true); } catch (InvalidOperationException) { } }, null, (long)(limit * 1000), Timeout.Infinite);
                    try {
                        p.StandardInput.Write(Json.dumps(new Obj([("job", job), ("x", Val.Of(X[i]))])) + "\n"); p.StandardInput.Flush();
                        while (true) {
                            string l = p.StandardOutput.ReadLine() ?? throw new IOException("a worker process ended"); var o = Json.loads(l).As<Obj>()!;
                            if (o.TryGet("out", out var t)) { lock (P) Py.write((string)t); continue; }
                            if (o.TryGet("error", out var e)) bad[i] = (string)e; else R[i] = o["v"];
                            break;
                        }
                    }
                    catch (IOException e) when (limit > 0 && !stop) { R[i] = Val.Of(new Tup(Val.Of(X[i]), "no result: " + (late ? F("more than %.0f s", limit) : e.Message))); again(); }
                    catch (Exception e) { bad[i] = e.Message; }
                    ok[i].Set();
                    if (looked.ElapsedMilliseconds > 1000) {                       // a worker keeps what it has read; one that has grown too big makes room for a new one
                        looked.Restart(); try { p.Refresh(); if (p.PrivateMemorySize64 >> 20 > LARGEST) { p.StandardInput.Close(); if (!p.WaitForExit(5000)) p.Kill(true); again(); } } catch (Exception e) when (e is InvalidOperationException or IOException) { }
                    }
                }
                try { p.StandardInput.Close(); } catch (IOException) { }
            }) { IsBackground = true }.Start();
        }
        try { for (int i = 0; i < X.Length; i++) { ok[i].Wait(); if (bad[i] is string e) throw new RuntimeError(e); yield return R[i]; } }
        finally { stop = true; Process[] all; lock (P) all = [.. P]; foreach (var p in all) { if (!p.HasExited && !p.WaitForExit(stop && next < X.Length ? 0 : 2000)) try { p.Kill(true); } catch (InvalidOperationException) { } p.Dispose(); } }
    }
    /// <summary>a job by its name: one put into `jobs`, or "module.function" of a static method with one Val parameter</summary>
    static Func<Val, object?> Job(string name) {
        if (jobs.TryGetValue(name, out var f)) return f;
        int k = name.LastIndexOf('.'); var A = typeof(Pool).Assembly; var m = k < 0 ? null : (A.GetType(name[..k]) ?? A.GetType(name[..k].Replace('.', '+')))?.GetMethod(name[(k + 1)..], System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, [typeof(Val)]);
        if (m is null) throw new RuntimeError("no job " + name + ": a static method with one parameter of type Val is needed");
        return jobs[name] = x => { try { return m.Invoke(null, [x]); } catch (System.Reflection.TargetInvocationException e) when (e.InnerException is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw(); throw; } };
    }
    /// <summary>`rc worker`: one job per line of stdin</summary>
    public static void Work() {
        var o = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true }; var i = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        Py.tap = s => o.WriteLine(Json.dumps(new Obj([("out", s)])));
        while (i.ReadLine() is string l) {
            var q = Json.loads(l).As<Obj>()!; string r;
            try { r = Json.dumps(new Obj([("v", Val.Of(Job((string)q["job"])(q["x"])))])); }
            catch (Exception e) { r = Json.dumps(new Obj([("error", $"{Py.errname(e)}: {e.Message}\n{e.StackTrace}")])); }
            o.WriteLine(r);
        }
    }
}
