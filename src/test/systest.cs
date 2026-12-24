// the parts of the base library that talk to the system: programs started, workers, files, the database reader
using System.Diagnostics;

/// <summary>rc systest [DB.sqlite ROWS.json]: programs started (ends, streams, time limit), workers (order, errors, a dying one), files, database rows against those Python read</summary>
public static class systest {
    static long n, bad;
    static void Is(string what, Val got, Val want) { n++; if (repr(got) != repr(want)) { bad++; print($"WRONG {what}: {repr(got).Cut(0, 200)} instead of {repr(want).Cut(0, 200)}"); } }
    static string Err(Action f) { try { f(); return "none"; } catch (Exception e) { return errname(e); } }
    static object? job(Val x) {
        long i = (long)x[0]; Thread.Sleep((int)(i * 7 % 23));
        if ((string)x[1] == "bad" && i == 5) throw new ValueError("five");
        if ((string)x[1] == "dies" && i == 5) Environment.Exit(3);
        if (i % 10 == 0) print("said", i);
        return new Lst<Val>([i * i, F("%d", i), 0.5 * i, default(Val)]);
    }
    static long pings() => Process.GetProcessesByName("PING").Length;

    public static void main(Lst<string> argv) {
        string d = path(Path.GetTempPath(), "rcsystest" + Environment.ProcessId); Directory.CreateDirectory(d);
        try {
            // programs
            var r = run(["cmd", "/c", "echo a& echo b 1>&2& exit 3"]); Is("exit code", r.returncode, 3); Is("stdout", r.stdout, "a\n"); Is("stderr", r.stderr.Strip(), "b");
            r = run(["cmd", "/c", "echo a& echo b 1>&2"], merge: true); Is("merged", r.stdout.Words().Count, 2); Is("merged stderr", r.stderr, "");
            string big = path(d, "big.txt"), line = "x".Times(98); save(big, string.Concat(Enumerable.Repeat(line + "\n", 30000)));
            string w = big.Replace('/', '\\'); r = run(["cmd", "/c", $"type {w}& type {w} 1>&2"]); Is("large streams", new Lst<long>([r.stdout.Length, r.stderr.Length]) is var q ? q[0] + q[1] : 0, 2 * 99 * 30000);
            Is("input", run(["sort"], input: "b\r\na\r\n").stdout, "a\nb\n"); Is("cwd", run(["cmd", "/c", "cd"], cwd: d).stdout.Strip().Replace('\\', '/').ToLowerInvariant(), Path.GetFullPath(d).Replace('\\', '/').ToLowerInvariant());
            Is("env", run(["cmd", "/c", "echo %RCQ%"], env: [("RCQ", "q 1"), ("SystemRoot", env("SystemRoot")!), ("ComSpec", env("ComSpec")!), ("PATH", env("PATH")!)]).stdout.Strip(), "q 1");
            long p0 = pings(); double t = time(); Is("time limit", Err(() => run(["cmd", "/c", "ping -n 30 127.0.0.1"], timeout: 1)), "TimeoutExpired"); t = time() - t;
            Is("time limit: seconds", t is > 0.9 and < 6, true); Thread.Sleep(300); Is("time limit: children left", pings() - p0, 0); Is("no such program", Err(() => run(["nosuchprogram.exe"])), "FileNotFoundError");
            // workers
            var X = range(60).Select(i => (object?)new Lst<Val>([i, "ok"])).ToList(); Is("workers in order", Val.Of(new Lst<Val>(Pool.map("systest.job", X, 6))), Val.Of(new Lst<Val>(range(60).Select(i => Val.Of(new Lst<Val>([i * i, F("%d", i), 0.5 * i, default(Val)]))))));
            foreach (var (how, want) in new[] { ("bad", "ValueError: five"), ("dies", "a worker process ended") }) {
                long seen = 0; string said = "none";
                try { foreach (var v in Pool.map("systest.job", range(60).Select(i => (object?)new Lst<Val>([i, how])), 4)) seen++; } catch (Exception e) { said = e.Message; }
                Is("workers, " + how, seen, 5); Is("workers, " + how + ": message", said.StartsWith(want) || how == "dies" && said.Contains("pipe", StringComparison.OrdinalIgnoreCase), true);
            }
            foreach (var v in Pool.map("systest.job", X, 4)) break;
            // files
            string f = path(d, "a.txt"); save(f, "a\nö\n"); Is("bytes written", readBytes(f).Hex(), "610d0ac3b60d0a"); append(f, "c\n", crlf: false); Is("read", read(f), "a\nö\nc\n"); Is("lines", string.Join("|", lines(f)), "a|ö|c");
            using (var s = writer(f, more: true)) s.WriteLine("d"); Is("writer", read(f), "a\nö\nc\nd\n"); Is("listdir", string.Join(" ", listdir(d)), "a.txt big.txt");
            File.WriteAllBytes(f, [0xef, 0xbb, 0xbf, (byte)'x', 13, 10, (byte)'y']); Is("byte order mark", new Lst<Val>([read(f), lines(f).First()]) is var m ? Val.Of(m) : default, Val.Of(new Lst<Val>(["\ufeffx\ny", "\ufeffx"])));
            Is("zlib", decompress(compress(readBytes(big))).Equals(readBytes(big)), true);
            // database
            string b = path(d, "t.sqlite");
            using (var c = new Sql(b)) {
                c.executescript("CREATE TABLE t (i INTEGER, r REAL, s TEXT, b BLOB); CREATE INDEX x ON t (i)");
                c.executemany("INSERT INTO t VALUES (?, ?, ?, ?)", range(1000).Select(i => new Tup(i, i / 8.0, i % 3 == 0 ? default(Val) : "ä" + str(i), Val.Of(new Bytes([(byte)(i & 255), 0, 1]))))); c.commit();
            }
            using (var c = new Sql(b, ro: true)) {
                Is("rows", c.execute("SELECT * FROM t").Count, 1000); Is("row", Val.Of(c.one("SELECT i, r, s, b FROM t WHERE i = ?", 7)!), Val.Of(new Tup(7, 0.875, "ä7", Val.Of(new Bytes([7, 0, 1])))));
                Is("no row", c.one("SELECT i FROM t WHERE i = ?", -1) is null, true); Is("sum", c.one("SELECT sum(i), count(s) FROM t")![0], 499500); Is("read only", Err(() => c.execute("DELETE FROM t")), "SqlError"); Is("bad query", Err(() => c.execute("SELECT nosuch FROM t")), "SqlError");
            }
            Is("no such file", Err(() => new Sql(path(d, "none.sqlite"), ro: true)), "SqlError");
            if (argv.Count > 1) {
                var L = Json.loads(read(argv[1])).As<Obj>()!;
                using var c = new Sql(argv[0], ro: true);
                foreach (var (tab, want) in L.Items) {
                    long k = 0; var h = new System.Text.StringBuilder(); string all = "";
                    using var o = argv.Count > 2 ? writer(argv[2], crlf: false) : null;
                    foreach (var row in c.rows($"SELECT * FROM {tab} ORDER BY rowid")) { k++; o?.WriteLine(repr(Val.Of(row))); h.Append(repr(Val.Of(row))); if (k % 1000 == 0) { all = sha1(all + sha1(h.ToString())); h.Clear(); } }
                    Is("table " + tab, new Tup(k, sha1(all + sha1(h.ToString()))) is var g ? Val.Of(new Lst<Val>([g[0], g[1]])) : default, want);
                }
            }
        }
        finally { Directory.Delete(d, true); }
        print(F("%d checks, %d wrong", n, bad)); if (bad > 0) throw new SystemExit(1);
    }
}
