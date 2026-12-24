// SQLite through Windows' own winsqlite3.dll, as far as the project needs Python's sqlite3.
using System.Runtime.InteropServices;
using System.Text;

public sealed class SqlError(string m) : PyError(m);

public sealed unsafe partial class Sql : IDisposable {
    const string D = "winsqlite3.dll";
    [LibraryImport(D)] private static partial int sqlite3_open_v2(byte* name, nint* db, int flags, byte* vfs);
    [LibraryImport(D)] private static partial int sqlite3_close_v2(nint db);
    [LibraryImport(D)] private static partial byte* sqlite3_errmsg(nint db);
    [LibraryImport(D)] private static partial int sqlite3_prepare_v2(nint db, byte* sql, int n, nint* st, byte** tail);
    [LibraryImport(D)] private static partial int sqlite3_step(nint st);
    [LibraryImport(D)] private static partial int sqlite3_reset(nint st);
    [LibraryImport(D)] private static partial int sqlite3_finalize(nint st);
    [LibraryImport(D)] private static partial int sqlite3_column_count(nint st);
    [LibraryImport(D)] private static partial int sqlite3_column_type(nint st, int i);
    [LibraryImport(D)] private static partial long sqlite3_column_int64(nint st, int i);
    [LibraryImport(D)] private static partial double sqlite3_column_double(nint st, int i);
    [LibraryImport(D)] private static partial byte* sqlite3_column_blob(nint st, int i);
    [LibraryImport(D)] private static partial byte* sqlite3_column_text(nint st, int i);
    [LibraryImport(D)] private static partial int sqlite3_column_bytes(nint st, int i);
    [LibraryImport(D)] private static partial int sqlite3_bind_null(nint st, int i);
    [LibraryImport(D)] private static partial int sqlite3_bind_int64(nint st, int i, long v);
    [LibraryImport(D)] private static partial int sqlite3_bind_double(nint st, int i, double v);
    [LibraryImport(D)] private static partial int sqlite3_bind_text(nint st, int i, byte* v, int n, nint free);
    [LibraryImport(D)] private static partial int sqlite3_bind_blob(nint st, int i, byte* v, int n, nint free);
    [LibraryImport(D)] private static partial int sqlite3_busy_timeout(nint db, int ms);

    nint db; bool open;
    /// <summary>sqlite3.connect(path), read only: connect("file:..?mode=ro", uri=True)</summary>
    public Sql(string path, bool ro = false) {
        nint d; int e; fixed (byte* p = Z(path)) e = sqlite3_open_v2(p, &d, ro ? 1 : 6, null);
        db = d; if (e != 0) throw new SqlError("unable to open database file " + path);
        sqlite3_busy_timeout(db, 5000);
    }
    static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");
    SqlError Err() => new(Marshal.PtrToStringUTF8((nint)sqlite3_errmsg(db))!);
    void Bind(nint st, IReadOnlyList<Val> a) {
        for (int i = 0; i < a.Count; i++) {
            int e; object? x = a[i].Obj;
            switch (x) {
                case null: e = sqlite3_bind_null(st, i + 1); break;
                case long v: e = sqlite3_bind_int64(st, i + 1, v); break;
                case bool v: e = sqlite3_bind_int64(st, i + 1, v ? 1 : 0); break;
                case double v: e = sqlite3_bind_double(st, i + 1, v); break;
                case string v: { var b = Z(v); fixed (byte* p = b) e = sqlite3_bind_text(st, i + 1, p, b.Length - 1, -1); break; }
                case Bytes v: { var b = v.b.Length == 0 ? new byte[1] : v.b; fixed (byte* p = b) e = sqlite3_bind_blob(st, i + 1, p, v.b.Length, -1); break; }
                default: throw new SqlError($"type {x.GetType().Name} is not supported");
            }
            if (e != 0) throw Err();
        }
    }
    nint Prepare(string q) { nint st; fixed (byte* p = Z(q)) if (sqlite3_prepare_v2(db, p, -1, &st, null) != 0) throw Err(); return st; }
    Tup? Step(nint st) {
        int e = sqlite3_step(st); if (e == 101) return null; if (e != 100) throw Err();
        var r = new Val[sqlite3_column_count(st)];
        for (int i = 0; i < r.Length; i++)
            r[i] = sqlite3_column_type(st, i) switch {
                1 => sqlite3_column_int64(st, i), 2 => sqlite3_column_double(st, i),
                3 => Encoding.UTF8.GetString(sqlite3_column_text(st, i), sqlite3_column_bytes(st, i)),
                4 => Val.Of(new Bytes(new ReadOnlySpan<byte>(sqlite3_column_blob(st, i), sqlite3_column_bytes(st, i)))), _ => default
            };
        return new Tup(r);
    }
    static bool Writes(string q) { string w = q.TrimStart().Split(' ', 2)[0].ToUpperInvariant(); return w is "INSERT" or "UPDATE" or "DELETE" or "REPLACE"; }
    void Begin(string q) { if (open || !Writes(q)) return; open = true; Run("BEGIN"); }
    void Run(string q) { nint st = Prepare(q); try { while (Step(st) is not null) { } } finally { sqlite3_finalize(st); } }
    /// <summary>c.execute(q, args): all rows, read at once.  A writing statement opens a transaction that commit() ends</summary>
    public Lst<Tup> execute(string q, params Val[] args) {
        Begin(q); nint st = Prepare(q); var L = new Lst<Tup>();
        try { Bind(st, args); while (Step(st) is Tup t) L.Add(t); } finally { sqlite3_finalize(st); }
        return L;
    }
    /// <summary>c.execute(q, args) walked row by row, for large tables</summary>
    public IEnumerable<Tup> rows(string q, params Val[] args) { nint st = Prepare(q); try { Bind(st, args); while (Step(st) is Tup t) yield return t; } finally { sqlite3_finalize(st); } }
    /// <summary>c.execute(q, args).fetchone(): the first row or None</summary>
    public Tup? one(string q, params Val[] args) { foreach (var t in rows(q, args)) return t; return null; }
    public void executemany(string q, IEnumerable<Tup> s) {
        Begin(q); nint st = Prepare(q);
        try { foreach (var t in s) { Bind(st, [.. t]); while (Step(st) is not null) { } sqlite3_reset(st); } } finally { sqlite3_finalize(st); }
    }
    public void executescript(string q) { commit(); foreach (string s in q.Split(';')) if (s.Trim().Length > 0) Run(s); }
    public void commit() { if (!open) return; open = false; Run("COMMIT"); }
    public void close() { if (db != 0) sqlite3_close_v2(db); db = 0; }
    public void Dispose() => close();
}
