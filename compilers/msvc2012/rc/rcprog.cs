/// <summary>rcprog: the program pass of the way back.  The owner's order of 31 December 2026: the whole binary is the input, its debug file is optional, the
/// single function stays as a fallback.  The pass reads a binary once and writes its program table, runs/prog/NAME.db:
///
///     fn    every function: start, size, kind (body; piece = a part the exception tables call: unwind action, catch block, filter, __finally; leaf = a function
///           without an unwind record, named by the debug file, a call or jump, a virtual table, a relocated pointer or the exports; gap = code nobody names, cut
///           at the linker's padding), owner (the function a piece belongs to); with a debug file its name, object file and source file
///     part  every record of the exception directory: its range and the function it belongs to (a function cut into a hot and a cold part has two)
///     call  every direct call and jump that leaves the function: E8 and E9 with a target, a conditional jump to another function, a call or jump through a slot of
///           the import table (with the name), and the count of indirect calls
///     ref   every operand relative to rip: its target and what lies there (function, import slot, variable, read-only data, text, virtual table)
///     vt    the virtual tables found by their RTTI records (complete object locator -> type descriptor -> class name); slot: their entries; base: the base classes
///     inl   with a debug file: the inline sites of every function (inlined function, depth, code ranges)
///     mod   with a debug file: the object files with their command lines
///
/// What the layers of the way back take from it: docs/BACKWARD.md, section "The program pass".  Nothing here is a rule of the compiler; it is what the binary holds.
///
///     rc rcprog build NAME IMAGE [PDB]      the table of a binary (PDB: its debug file)
///     rc rcprog show NAME [ADDR ..]        counts; the rows of single functions</summary>
public static class rcprog {
    const long VERSION = 1;
    /// <summary>the program table of NAME</summary>
    public static string path(string name) => rcpath.in_project($"runs/prog/{name}.db");

    /// <summary>a record of the exception directory: range (rva), unwind record, the first record of its chain (the function it belongs to)</summary>
    public readonly record struct Part(long at, long end, long rec, long root);

    /// <summary>the start of the function a record of the exception directory belongs to: a record chained to another (UNW_FLAG_CHAININFO, or an unwind field with
    /// its low bit set) belongs to the function of the first record of the chain</summary>
    public static long root(rcpe.Image im, long begin, long rec, long depth = 0) {
        var b = im.b;
        if (depth > 32) return begin;
        if ((rec & 1) != 0) { long r = im.off(rec & ~1L); return root(im, b.U32(r), b.U32(r + 8), depth + 1); }
        long u = im.off(rec), flags = b.U8(u) >> 3, n = b.U8(u + 2);
        if ((flags & 4) == 0) return begin;
        long p = u + 4 + ((n + 1) & ~1L) * 2;
        return root(im, b.U32(p), b.U32(p + 8), depth + 1);
    }

    /// <summary>the parts of the exception directory with the start of their function</summary>
    public static Lst<Part> parts(rcpe.Image im) {
        var L = new Lst<Part>();
        foreach (var (at, end, rec) in im.rf) {
            if (at == 0) continue;
            long r; try { r = root(im, at, rec); } catch (ValueError) { r = at; }
            L.Add(new(at, end, rec, r));
        }
        return L;
    }

    /// <summary>the pieces the exception tables of a function call: unwind actions and catch blocks of C++ (FuncInfo 0x19930520 to 0x19930522), filters and __finally
    /// blocks of __try (the scope table of __C_specific_handler).  Returns piece -> the function whose tables name it (rva)</summary>
    public static Dict<long, long> pieces(rcpe.Image im, Lst<Part> P, Set<long> seh) {
        var b = im.b; var D = new Dict<long, long>();
        // the records come in address order: a function's own record comes before those of its funclets, which name the same tables (review 7): the first owner stays
        void own(long a, long o) { if (a != 0 && !D.Has(a)) D[a] = o; }
        foreach (var p in P) {
            if ((p.rec & 1) != 0 || p.rec == 0) continue;
            long o; try { o = im.off(p.rec); } catch (ValueError) { continue; }
            long flags = b.U8(o) >> 3; if ((flags & 3) == 0 || (flags & 4) != 0) continue;
            long q = o + 4 + ((b.U8(o + 2) + 1) & ~1L) * 2;
            try {
                if (seh.Has(b.U32(q))) {
                    foreach (var i in range(b.U32(q + 4))) { long h = b.U32(q + 8 + 16 * i + 8); if (h > 1) own(h, p.root); }
                    continue;
                }
                long f = im.off(b.U32(q + 4));
                if (b.U32(f) is < 0x19930520 or > 0x19930522) continue;
                if (b.U32(f + 8) != 0) { long m = im.off(b.U32(f + 8)); foreach (var i in range(b.U32(f + 4))) own(b.U32(m + 8 * i + 4), p.root); }
                if (b.U32(f + 16) != 0) {
                    long m = im.off(b.U32(f + 16));
                    foreach (var i in range(b.U32(f + 12))) {
                        long H = im.off(b.U32(m + 20 * i + 16));
                        foreach (var j in range(b.U32(m + 20 * i + 12))) own(b.U32(H + 20 * j + 12), p.root);
                    }
                }
            }
            catch (Exception e) when (e is ValueError or StructError or IndexOutOfRangeException or ArgumentException) { }
        }
        // a piece whose owner is a piece belongs to that piece's owner; a piece that owns itself has no owner here
        foreach (var a in D.Keys.ToLst()) { long o = D[a]; for (int k = 0; k < 8 && D.TryGet(o, out long o2) && o2 != o; k++) o = o2; D[a] = o; }
        return D;
    }

    /// <summary>the section an rva lies in: its name, or null</summary>
    static string? section(rcpe.Image im, long rva) {
        foreach (var (n, r, vsz, _, rsz) in im.secs) if (r <= rva && rva < r + Math.Max(vsz, rsz)) return n;
        return null;
    }

    /// <summary>is there a text of at least 4 printable characters (one byte each, or two with a zero high byte) at rva?</summary>
    static string? text(rcpe.Image im, long rva) {
        try {
            long o = im.off(rva); var b = im.b; long n = 0;
            while (n < 64 && o + n < b.Count && b.U8(o + n) is >= 0x20 and < 0x7f or 9 or 10 or 13) n++;
            if (n >= 4 && (n == 64 || o + n < b.Count && b.U8(o + n) == 0)) return "a";
            n = 0;
            while (n < 64 && o + 2 * n + 1 < b.Count && b.U8(o + 2 * n + 1) == 0 && b.U8(o + 2 * n) is >= 0x20 and < 0x7f or 9 or 10 or 13) n++;
            if (n >= 4 && (n == 64 || o + 2 * n + 1 < b.Count && b.U16(o + 2 * n) == 0)) return "w";
        }
        catch (Exception e) when (e is ValueError or ArgumentException) { }
        return null;
    }

    /// <summary>the RTTI records of the binary: complete object locators (x64: signature 1, own rva at +20), their type descriptors' names, the virtual tables
    /// that name them (the slot in front of a table holds the locator's address), the tables' entries up to the first one that is not code, and the base classes of
    /// each class hierarchy descriptor.  Returns (tables: va, locator rva, class name, offset in the object, slots), (classes: name -> base names)</summary>
    public static (Lst<(long va, long col, string cls, long off, Lst<long> slots)>, Dict<string, Lst<string>>) rtti(rcpe.Image im) {
        var b = im.b; long B = im.@base;
        var T = new Lst<(long, long, string, long, Lst<long>)>(); var bases = new Dict<string, Lst<string>>();
        string? name(long td) { try { long o = im.off(td + 16), n = o; while (n < b.Count && b.U8(n) != 0 && n - o < 4096) n++; return b.Cut(o, n).Latin1(); } catch (ValueError) { return null; } }
        bool code(long va) { long r = unchecked(va - B); return section(im, r) is string s && s.StartsWith(".text"); }
        var cols = new Dict<long, (long td, long chd, long off)>();
        foreach (var (n, rva, vsz, raw, rsz) in im.secs) {
            if (!n.StartsWith(".rdata")) continue;
            for (long i = 0; i + 24 <= Math.Min(vsz, rsz); i += 4)
                if (b.U32(raw + i) == 1 && b.U32(raw + i + 20) == rva + i) cols[rva + i] = (b.U32(raw + i + 12), b.U32(raw + i + 16), b.U32(raw + i + 4));
        }
        foreach (var (n, rva, vsz, raw, rsz) in im.secs) {
            if (!n.StartsWith(".rdata")) continue;
            for (long i = 0; i + 16 <= Math.Min(vsz, rsz); i += 8) {
                long v = unchecked(b.I64(raw + i) - B);
                if (v <= 0 || !cols.TryGet(v, out var c)) continue;
                var slots = new Lst<long>();
                for (long k = i + 8; k + 8 <= Math.Min(vsz, rsz); k += 8) { long s = b.I64(raw + k); if (!code(s)) break; slots.Add(s); }
                if (slots.Count == 0) continue;
                T.Add((B + rva + i + 8, v, name(c.td) ?? "?", c.off, slots));
            }
        }
        foreach (var (_, (td, chd, _)) in cols.Items) {
            string? me = name(td); if (me is null || bases.Has(me)) continue;
            var L = new Lst<string>();
            try {
                long h = im.off(chd), nb = b.U32(h + 8), arr = im.off(b.U32(h + 12));
                foreach (var j in range(1, nb)) { long bcd = im.off(b.U32(arr + 4 * j)); if (name(b.U32(bcd)) is string x) L.Add(x); }
            }
            catch (Exception e) when (e is ValueError or ArgumentException) { }
            bases[me] = L;
        }
        return (T, bases);
    }

    /// <summary>code addresses the binary itself names: the export table, and every 8-byte address the base relocations list that points into the code (pointers
    /// to functions in tables and variables, the virtual tables among them).  Returns rvas</summary>
    public static Set<long> pointed(rcpe.Image im) {
        var b = im.b; long dd = b.U32(0x3c) + 24 + 112, B = im.@base; var S = new Set<long>();
        try {
            long ex = b.U32(dd), exsz = b.U32(dd + 4);
            if (ex != 0 && exsz != 0) { long e = im.off(ex), n = b.U32(e + 20), f = im.off(b.U32(e + 28)); foreach (var i in range(n)) { long a = b.U32(f + 4 * i); if (a != 0 && !(ex <= a && a < ex + exsz)) S.Add(a); } }
        }
        catch (Exception e) when (e is ValueError or ArgumentException) { }
        try {
            long rl = b.U32(dd + 5 * 8), rlsz = b.U32(dd + 5 * 8 + 4);
            for (long o = rl != 0 ? im.off(rl) : 0, end = o + rlsz; rl != 0 && o + 8 <= end;) {
                long page = b.U32(o), size = b.U32(o + 4); if (size < 8) break;
                for (long k = o + 8; k + 2 <= o + size; k += 2) {
                    long e = b.U16(k); if (e >> 12 != 10) continue;
                    long v; try { v = unchecked(b.I64(im.off(page + (e & 0xfff))) - B); } catch (ValueError) { continue; }
                    if (section(im, v) is string sn && sn.StartsWith(".text")) S.Add(v);
                }
                o += size;
            }
        }
        catch (Exception e) when (e is ValueError or ArgumentException) { }
        return S;
    }

    /// <summary>build the program table of a binary (and of its debug file, when given)</summary>
    public static void build(string name, string image, string? pdb) {
        double t0 = time();
        // an outside project or a probe (RCEXT): its DLL as the reader sees it, moved to the game's base, so that the table's addresses are the reader's
        var im = env("RCEXT") is { Length: > 0 } pj && string.Equals(System.IO.Path.GetFullPath(image), System.IO.Path.GetFullPath(winpath.P(rcext.BUILD, pj, "link", pj + ".dll")), StringComparison.OrdinalIgnoreCase) ? rcext._image(pj) : new rcpe.Image(image); var b = im.b; long B = im.@base;
        // the import table: slot rva -> name
        var imp = new Dict<long, string>(); var seh = new Set<long>();
        static bool sehname(string n) => n is "__C_specific_handler" or "__GSHandlerCheck_SEH";
        {
            long dir = b.U32(b.U32(0x3c) + 24 + 112 + 8);
            string cstr(long rva) { long o = im.off(rva), n = o; while (b.U8(n) != 0) n++; return b.Cut(o, n).Latin1(); }
            for (long e = dir != 0 ? im.off(dir) : 0; e != 0 && b.U32(e + 12) != 0; e += 20)
                for (long k = 0, lookup = b.U32(e) != 0 ? b.U32(e) : b.U32(e + 16); ; k++) {
                    ulong v = (ulong)b.U64(im.off(lookup + 8 * k)); if (v == 0) break;
                    imp[b.U32(e + 16) + 8 * k] = v >> 63 == 0 ? cstr((long)v + 2) : "#" + (v & 0xffff);
                }
            foreach (var (s, n) in imp.Items) if (sehname(n)) seh.Add(s);
        }
        // a jump through an import slot (the linker's stub) has the import's name; the unwind records name the handler by its stub.  A stub stands in no record
        // and has no REX byte in front: `48 ff 25` inside a function is a tail jump through the slot, whose last bytes only look like a stub (review 7)
        var stubs = new Dict<long, string>();
        foreach (var (n, rva, vsz, raw, rsz) in im.secs.Where(q => q.Item1.StartsWith(".text")))
            for (long i = 0; i + 6 <= Math.Min(vsz, rsz); i++)
                if (b.U8(raw + i) == 0xff && b.U8(raw + i + 1) == 0x25 && !(i > 0 && b.U8(raw + i - 1) is >= 0x40 and <= 0x4f)
                    && imp.TryGet(rva + i + 6 + unchecked((int)b.U32(raw + i + 2)), out var nm) && im.runtime_function(B + rva + i) is null) stubs[rva + i] = nm;
        foreach (var (s, n) in stubs.Items) if (sehname(n)) seh.Add(s);
        // functions: the records of the exception directory, joined by their chains; the pieces of exception handling belong to the function that names them
        var P = parts(im);
        var piece = pieces(im, P, seh);
        var fn = new Dict<long, (long size, string kind, long owner)>();
        foreach (var p in P) if (p.root == p.at && !piece.Has(p.at)) fn[p.at] = (p.end - p.at, "body", p.at);
        foreach (var (a, o) in piece.Items) {
            long i = bisect_right(im.rf_begin, a) - 1;
            if (i >= 0 && im.rf[(int)i].Item1 == a) fn[a] = (im.rf[(int)i].Item2 - a, "piece", o);
        }
        var owner = new Dict<long, long>();                    // part start -> function start
        foreach (var p in P) owner[p.at] = piece.TryGet(p.root, out long po) ? po : p.root;
        // a function whose code is cut into several records (each region with its own saved registers, MscShrinkWrap 10085330, gets one) has the size of
        // the records that follow each other without a gap from its start
        foreach (var p in sorted(P, q => q.at)) {
            long f = owner[p.at];
            if (f != p.at && fn.TryGet(f, out var v) && f + v.size == p.at) fn[f] = (p.end - f, v.kind, v.owner);
        }
        // the debug file: names, object files, source files, inline sites; its functions without an unwind record are functions too
        var names = new Dict<long, (string name, string obj, string file, long len)>(); var inl = new Lst<Tup>(); var mods = new Lst<Tup>();
        var srcs = new Lst<Tup>(); var files = new Dict<string, long>();
        long fileid(string f) { if (!files.TryGet(f, out long i)) files[f] = i = files.Count; return i; }
        if (pdb is not null) {
            var msf = new pdbfull.MSF(pdb);
            var T = new pdbfull.Types(msf);
            var procs = pdbfull.scan(msf);
            foreach (var (rva, p) in procs.Items) {
                string file = p.lines is { Count: > 0 } L ? L[0].file.RSplitBy("\x01", 1)[-1] : "";
                names[rva] = (p.name, p.obj, file, p.len);
                if (p.sites is { } S) foreach (var x in S) foreach (var (lo, hi) in x.ranges) inl.Add(new([rva, x.id, T.func_id(x.id) ?? "?", x.depth, x.parent ?? -1, lo, hi]));
                // the line table cut into runs of one source file: code of an inline function defined in a header carries the header's lines
                if (p.lines is { Count: > 0 } R) {
                    for (int i = 0; i < R.Count;) {
                        int j = i + 1; string f = R[i].file.RSplitBy("\x01", 1)[-1];
                        while (j < R.Count && R[j].file.RSplitBy("\x01", 1)[-1] == f) j++;
                        long hi = j < R.Count ? R[j].at : p.len;
                        srcs.Add(new([rva, R[i].at, hi, fileid(f), R[i].line, R.Cut(i, j).Min(q => q.line), R.Cut(i, j).Max(q => q.line)]));
                        i = j;
                    }
                }
            }
            var (_, M) = pdbfull.modules(msf);
            foreach (var m in M) mods.Add(new([m.obj, m.module]));
        }
        // RTTI: the entries of the virtual tables are functions too
        var (vts, bases) = rtti(im);
        // the table is written while decoding: the game has millions of operands
        string db = path(name), tmp = db + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(db)!);
        File.Delete(tmp);
        var c = new Sql(tmp);
        c.execute("create table fn(addr integer primary key, size, kind, owner, name, obj, file)");
        c.execute("create table part(at integer primary key, size, fn)");
        c.execute("create table call(fn, at, target, kind, name)");
        c.execute("create table ref(fn, at, target, kind, op)");
        c.execute("create table vt(va integer primary key, col, cls, off, n)");
        c.execute("create table slot(vt, i, target)");
        c.execute("create table base(cls, i, base)");
        c.execute("create table inl(fn, item, name, depth, parent, lo, hi)");
        c.execute("create table mod(obj, module)");
        c.execute("create table src(fn, lo, hi, file, line, first, last)");
        c.execute("create table file(id integer primary key, path)");
        c.execute("create table kv(k primary key, v)");
        long ncalls = 0, nrefs = 0; var calls = new Lst<Tup>(); var refs = new Lst<Tup>();
        void flush(bool all = false) {
            if (!all && calls.Count + refs.Count < 200000) return;
            c.executemany("insert into call values(?,?,?,?,?)", calls.Select(t => new Tup([B + (long)t[0], B + (long)t[1], B + (long)t[2], t[3], t[4]])));
            c.executemany("insert into ref values(?,?,?,?,?)", refs.Select(t => new Tup([B + (long)t[0], B + (long)t[1], B + (long)t[2], t[3], t[4]])));
            c.commit(); ncalls += calls.Count; nrefs += refs.Count; calls.Clear(); refs.Clear();
        }
        // decode every part: calls, jumps out, rip-relative operands
        var cs = new Cs(64);
        var indirect = new Counter<long>(); var targets = new Set<long>(); var coderefs = new Set<long>();
        var starts = new Set<long>(fn.Keys); var begins = new Lst<long>(sorted(P.Select(p => p.at)));
        bool inside(long rva, long f) { long i = bisect_right(im.rf_begin, rva) - 1; return i >= 0 && rva < im.rf[(int)i].Item2 && owner.Get(im.rf[(int)i].Item1, -1) == f; }
        long ins = 0;
        void decode(long at, long end, long f) {
            Bytes code; try { code = b.Cut(im.off(at), im.off(at) + (end - at)); } catch (ValueError) { return; }
            foreach (var x in cs.disasm(code, B + at)) {
                ins++;
                long here = x.address - B; string m = x.mnemonic;
                bool isCall = m == "call", isJmp = m == "jmp", isJcc = m.StartsWith('j') && !isJmp;
                foreach (var op in x.operands) {
                    if (op.type == capstone.X86_OP_IMM && (isCall || isJmp || isJcc)) {
                        long t = op.imm - B;
                        if (isCall || !(at <= t && t < end) && !inside(t, f)) {
                            calls.Add(new([f, here, t, isCall ? "call" : isJmp ? "jmp" : "jcc", stubs.Get(t)]));
                            targets.Add(t);
                        }
                    }
                    else if (op.type == capstone.X86_OP_MEM && op.mem.@base == capstone.X86_REG_RIP && op.mem.index == 0) {
                        long t = x.address + x.size + op.mem.disp - B;
                        if ((isCall || isJmp) && imp.TryGet(t, out var n)) { calls.Add(new([f, here, t, isCall ? "call" : "jmp", n])); continue; }
                        if (isCall) indirect[f]++;                                                           // a call through a pointer in memory
                        string kind = imp.Has(t) ? "imp" : starts.Has(t) ? "fn" : section(im, t) is string s ? s.StartsWith(".text") ? "code" : s.StartsWith(".rdata") ? text(im, t) is string w ? "str" + w : "ro" : s.StartsWith(".data") || s.StartsWith(".bss") ? "var" : s : "?";
                        refs.Add(new([f, here, t, kind, m]));
                        if (kind is "code" or "fn") coderefs.Add(t);
                    }
                    else if (isCall && (op.type == capstone.X86_OP_REG || op.type == capstone.X86_OP_MEM)) indirect[f]++;
                }
            }
        }
        foreach (var p in P) { decode(p.at, p.end, owner[p.at]); flush(); }
        // functions without an unwind record (leaves): the debug file's, targets of calls and jumps out, entries of virtual tables, code addresses taken by an
        // operand, in the code and covered by no record; each runs to its length in the debug file, or else to the next known start without the int3 padding
        // in front of it.  Their own calls can name further ones: until nothing new comes
        var known = new Set<long>(P.Select(p => p.at)); foreach (var a in names.Keys) known.Add(a); foreach (var a in piece.Keys) known.Add(a);
        bool code(long t) => section(im, t) is string s && s.StartsWith(".text") && !stubs.Has(t) && im.runtime_function(B + t) is null;
        long leaves = 0;
        // the end of a function the binary gives no length for, at the latest `limit`: decoded from its start, it ends behind a `ret`, `jmp` or `int3` that no
        // jump of its own goes beyond, where the next byte is int3 (the linker's padding) or the next address a multiple of 16 (the next function)
        long cut(long at, long limit) {
            try {
                long o = im.off(at); var code = b.Cut(o, o + (limit - at)); long reach = at;
                foreach (var x in cs.disasm(code, B + at)) {
                    long here = x.address - B, next = here + x.size; string m = x.mnemonic;
                    if (m.StartsWith('j') && x.operands.Count == 1 && x.operands[0].type == capstone.X86_OP_IMM) { long t = x.operands[0].imm - B; if (at <= t && t < limit) reach = Math.Max(reach, t); }
                    if ((m is "jmp" or "int3" || m.EndsWith("ret")) && next > reach && (next >= limit || next % 16 == 0 || b.U8(o + (next - at)) == 0xcc)) return next;
                }
            }
            catch (ValueError) { }
            return limit;
        }
        // pieces of exception handling without a record of their own (most unwind actions): each runs to the next known start, and belongs to its function
        long loose = 0;
        {
            var all = new Lst<long>(sorted(known));
            foreach (var (a, o) in sorted(piece.Items, q => q.k)) {
                if (fn.Has(a) || !code(a)) continue;
                long z;
                if (names.TryGet(a, out var nm) && nm.len > 0) z = a + nm.len;
                else { long i = bisect_right(all, a); z = cut(a, i < all.Count ? all[(int)i] : a + 4096); }
                if (z <= a) continue;
                fn[a] = (z - a, "piece", o); owner[a] = o; starts.Add(a); loose++;
                decode(a, z, o); flush();
            }
        }
        var ptr = pointed(im);
        for (var cand = new Set<long>(names.Keys.Concat(targets).Concat(coderefs).Concat(ptr).Concat(vts.SelectMany(v => v.slots.Select(x => unchecked(x - B)))).Where(t => !fn.Has(t) && code(t)));
             cand.Count > 0;) {
            foreach (var t in cand) known.Add(t);
            var all = new Lst<long>(sorted(known));
            (targets, coderefs) = (new Set<long>(), new Set<long>());
            foreach (var t in sorted(cand)) {
                long z;
                if (names.TryGet(t, out var nm) && nm.len > 0) z = t + nm.len;
                else { long i = bisect_right(all, t); z = cut(t, i < all.Count ? all[(int)i] : t + 4096); }
                if (z <= t) continue;
                fn[t] = (z - t, "leaf", t); owner[t] = t; starts.Add(t); leaves++;
                decode(t, z, t); flush();
            }
            cand = new Set<long>(targets.Concat(coderefs).Where(t => !fn.Has(t) && !known.Has(t) && code(t)));
        }
        // code nobody names (a copy the linker kept although nothing calls it, e.g. of an inline function): the gaps between the known functions, cut where a
        // run of int3 ends at a multiple of 16 (the linker's padding between functions)
        long gaps = 0;
        {
            var cover = new Lst<(long a, long z)>(fn.Items.Select(q => (q.k, q.k + q.v.size)).Concat(P.Select(p => (p.at, p.end))).Concat(stubs.Keys.Select(k => (k, k + 6))));
            cover = sorted(cover);
            foreach (var (n, rva, vsz, raw, rsz) in im.secs.Where(q => q.Item1.StartsWith(".text"))) {
                long pos = rva, end = rva + Math.Min(vsz, rsz); int ci = 0;
                while (ci < cover.Count && cover[ci].z <= pos) ci++;
                while (pos < end) {
                    long stop = ci < cover.Count ? Math.Min(end, cover[ci].a) : end;
                    // pos .. stop is covered by nothing: cut it into pieces
                    long x = pos;
                    while (x < stop) {
                        while (x < stop && b.U8(raw + (x - rva)) == 0xcc) x++;
                        if (x >= stop) break;
                        long a0 = x; x = cut(a0, stop);
                        // a piece must start on a multiple of 16 behind padding, or right behind a covered range
                        if (a0 % 16 == 0 || a0 == pos) { fn[a0] = (x - a0, "gap", a0); owner[a0] = a0; starts.Add(a0); gaps++; decode(a0, x, a0); flush(); }
                    }
                    if (ci >= cover.Count) break;
                    pos = Math.Max(pos, cover[ci].z); ci++;
                    while (ci < cover.Count && cover[ci].z <= pos) ci++;
                }
            }
        }
        flush(true);
        // write the rest
        c.executemany("insert into fn values(?,?,?,?,?,?,?)", sorted(fn.Items, q => q.k).Select(q => {
            var (n, o, f, _) = names.TryGet(q.k, out var x) ? x : ("", "", "", 0L);
            return new Tup([B + q.k, q.v.size, q.v.kind, B + q.v.owner, n, o, f]);
        }));
        c.executemany("insert into part values(?,?,?)", P.Select(p => new Tup([B + p.at, p.end - p.at, B + owner[p.at]])));
        c.executemany("insert into vt values(?,?,?,?,?)", vts.Select(v => new Tup([v.va, B + v.col, v.cls, v.off, (long)v.slots.Count])));
        c.executemany("insert into slot values(?,?,?)", vts.SelectMany(v => v.slots.Select((s, i) => new Tup([v.va, (long)i, s]))));
        c.executemany("insert into base values(?,?,?)", bases.Items.SelectMany(q => q.v.Select((s, i) => new Tup([q.k, (long)i, s]))));
        c.executemany("insert into inl values(?,?,?,?,?,?,?)", inl.Select(t => new Tup([B + (long)t[0], t[1], t[2], t[3], t[4], t[5], t[6]])));
        c.executemany("insert into mod values(?,?)", mods);
        c.executemany("insert into src values(?,?,?,?,?,?,?)", srcs.Select(t => new Tup([B + (long)t[0], t[1], t[2], t[3], t[4], t[5], t[6]])));
        c.executemany("insert into file values(?,?)", files.Items.Select(q => new Tup([q.v, q.k])));
        Lst<(string, Val)> kv = [("version", VERSION), ("image", image), ("pdb", pdb), ("base", B), ("indirect", Json.dumps(new Obj(indirect.Items.Select(q => (hex(B + q.k), (Val)q.v))))),
            ("imports", Json.dumps(new Obj(imp.Items.Select(q => (hex(B + q.k), (Val)q.v))))), ("stubs", Json.dumps(new Obj(stubs.Items.Select(q => (hex(B + q.k), (Val)q.v)))))];
        foreach (var (k, v) in kv) c.execute("insert into kv values(?,?)", k, v);
        c.execute("update ref set kind = 'fn' where kind = 'code' and target in (select addr from fn)");     // functions found after the operand was decoded
        c.commit(); c.close();
        File.Move(tmp, db, true);
        print($"{name}: {fn.Count} functions ({count(fn.Values, v => v.kind == "body")} bodies, {count(fn.Values, v => v.kind == "piece")} pieces ({loose} without a record), {leaves} leaves, {gaps} from gaps), {P.Count} records, {ins} instructions,",
            $"{ncalls} calls and jumps out, {nrefs} rip operands, {vts.Count} virtual tables, {bases.Count} classes, {names.Count} named, {inl.Count} inline ranges, {mods.Count} modules;",
            $"{round(time() - t0, 1)} s -> {db}");
    }

    /// <summary>RC_PROG=NAME: the reader takes what the binary holds from the program table NAME (the size of a function, ..) in place of the debug data</summary>
    public static readonly string? USE = env("RC_PROG") is { Length: > 0 } u ? u : null;
    static Dict<string, long>? _SIZES;
    /// <summary>the size of the function at addr in the program table RC_PROG; null: not a function start there, or no table in use</summary>
    public static long? size(string addr) {
        if (USE is null) return null;
        if (_SIZES is null) {
            var D = new Dict<string, long>();
            using (var c = open(USE)) foreach (var r in c.rows("select addr, size from fn")) D[hex((long)r[0])] = (long)r[1];
            _SIZES = D;
        }
        return _SIZES.TryGet(addr.ToLowerInvariant(), out long n) ? n : null;
    }

    /// <summary>the program table of NAME, opened read-only</summary>
    public static Sql open(string name) => new(path(name), ro: true);

    public static void show(string name, Lst<string> addrs) {
        using var c = open(name);
        foreach (var t in new[] { "fn", "part", "call", "ref", "vt", "slot", "base", "inl", "mod" }) print(t, c.one($"select count(*) from {t}")![0]);
        foreach (var r in c.execute("select kind, count(*), sum(size) from fn group by kind")) print(" fn", r[0], r[1], r[2]);
        foreach (var r in c.execute("select kind, count(*) from call group by kind")) print(" call", r[0], r[1]);
        foreach (var r in c.execute("select kind, count(*) from ref group by kind")) print(" ref", r[0], r[1]);
        foreach (var a in addrs) {
            long va = int64(a, 16);
            print(a, c.one("select size, kind, owner, name, obj, file from fn where addr = ?", va));
            foreach (var r in c.execute("select at, target, kind, name from call where fn = ? order by at", va)) print("  call", hex((long)r[0]), hex((long)r[1]), r[2], r[3]);
            foreach (var r in c.execute("select at, target, kind, op from ref where fn = ? order by at", va)) print("  ref", hex((long)r[0]), hex((long)r[1]), r[2], r[3]);
            foreach (var r in c.execute("select name, depth, lo, hi from inl where fn = ? order by lo", va)) print("  inl", r[0], r[1], r[2], r[3]);
        }
    }

    public static void main(Lst<string> argv) {
        if (argv.Count >= 3 && argv[0] == "build") { build(argv[1], argv[2], argv.Count > 3 ? argv[3] : null); return; }
        if (argv.Count >= 2 && argv[0] == "show") { show(argv[1], argv.Cut(2)); return; }
        print("rc rcprog build NAME IMAGE [PDB]  |  rc rcprog show NAME [ADDR ..]");
    }
}
