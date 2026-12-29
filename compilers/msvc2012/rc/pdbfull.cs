using System.Text;

/// <summary>The full PDB of the 2019-10-20 PC development build (PC_PDB_2019, allowed by the standards for names and layouts):
/// per-function skeletons for the prompts (owner 2026-12-04).
///
/// The library's PDB facts (rc/pdbinfo.py) carry names only. The PDB itself (local/game/pc_dev_2019/Fallout4.pdb, private,
/// never packaged) also has every type record (1.3 million), every local with its type and frame offset, and the line
/// table of every function: which code offsets come from which source line, including the lines of inlined helpers in
/// their header files. 8,953 of the 9,123 open functions (2026-12-04) are tier "high": the same bytes as 1.10.163 up to
/// relocations, so their line tables and frames describe our target exactly.
///
///   rc pdbfull build           index the debug file, write local/pdbfull/&lt;addr>.json for every function in
///                                        local/pdbfull_map.json (pairs of our address and the developer build's)
///   rc pdbfull show &lt;addr>     print the skeleton block of one function
///   rc pdbfull type &lt;name>     print one type's layout
///
/// Use: pdbfull.block(addr) -> prompt text or ""; pdbfull.line_marks(addr) -> {code offset: "File.cpp:123"}.
/// Only base file names leave this module (standards Q10: no internal paths in submissions).</summary>
public static partial class pdbfull {
    public static readonly string PDB = rcpath.in_project("local/game/pc_dev_2019/Fallout4.pdb"), OUT = rcpath.in_project("local/pdbfull");
    public const long IMAGE_BASE = 0x140000000;

    // --------------------------------------------------------------------------- MSF

    // pdbfull.py:33
    public partial class MSF {
        readonly FileStream f;
        public Lst<long> sizes;
        public Lst<Lst<long>> blocks;
        public long bs;

        // pdbfull.py:34
        public MSF(string path) {
            f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var sb = read(56);
            if (sb.Cut(0, 24) != "Microsoft C/C++ MSF 7.00".Encode()) throw new ValueError("not an MSF 7.00 file");
            bs = sb.U32(32);
            long ndir = sb.U32(44), bmap = sb.U32(52);
            long nblk = (ndir + bs - 1) / bs;
            f.Position = bmap * bs;
            var dblocks = read(4 * nblk);
            var dir = new MemoryStream();
            foreach (long i in range(nblk)) dir.Write(_blk(dblocks.U32(4 * i)));
            var d = new Bytes(dir.ToArray()).Cut(0, ndir);
            long n = d.U32(0);
            sizes = new(range(n).Select(i => d.U32(4 + 4 * i)));
            long off = 4 + 4 * n;
            blocks = [];
            foreach (long s in sizes) {
                long k = s == 0xFFFFFFFF ? 0 : (s + bs - 1) / bs;
                blocks.Add(new(range(k).Select(i => d.U32(off + 4 * i))));
                off += 4 * k;
            }
        }
        /// <summary>the next n bytes of the file, fewer at its end</summary>
        Bytes read(long n) {
            var r = new byte[n];
            int k = f.ReadAtLeast(r, (int)n, false);
            return new(k == n ? r : r[..k]);
        }
        // pdbfull.py:53
        public Bytes _blk(long b) {
            f.Position = b * bs;
            return read(bs);
        }
        // pdbfull.py:57
        public Bytes stream(long i) {
            long s = sizes[i];
            if (s == 0xFFFFFFFF) return Bytes.Empty;
            var r = new byte[s];
            var bl = blocks[i];
            long j = 0, at = 0;
            while (j < bl.Count) {                                  // read runs of consecutive blocks in one go
                long k = j;
                while (k + 1 < bl.Count && bl[k + 1] == bl[k] + 1) k += 1;
                f.Position = bl[j] * bs;
                long n = min((k - j + 1) * bs, s - at);
                at += f.ReadAtLeast(r.AsSpan((int)at, (int)n), (int)n, false);
                j = k + 1;
            }
            return new(at == s ? r : r[..(int)at]);
        }
    }

    /// <summary>CodeView numeric leaf at b[o:] -> (value, new offset).</summary>
    // pdbfull.py:74
    public static (Int, long) _numeric(Bytes b, long o) {
        long v = b.U16(o);
        if (v < 0x8000) return (v, o + 2);
        return v switch {
            0x8000 => ((b.U8(o + 2) ^ 0x80) - 0x80, o + 3),
            0x8001 => (b.I16(o + 2), o + 4),
            0x8002 => (b.U16(o + 2), o + 4),
            0x8003 => (b.I32(o + 2), o + 6),
            0x8004 => (b.U32(o + 2), o + 6),
            0x8009 => (b.I64(o + 2), o + 10),
            0x800a => (b.U64(o + 2), o + 10),
            _ => (0, o + 2)
        };
    }

    // pdbfull.py:85
    public static (string, long) _cstr(Bytes b, long o) {
        long e = b.Index([0], o);
        return (Encoding.Latin1.GetString(b.b, (int)o, (int)(e - o)), e + 1);
    }

    // --------------------------------------------------------------------------- types

    public static readonly Dict<long, string> BUILTIN = new() {
        [0x00] = "void", [0x03] = "void", [0x08] = "HRESULT", [0x10] = "signed char", [0x20] = "unsigned char", [0x70] = "char",
        [0x71] = "wchar_t", [0x11] = "short", [0x21] = "unsigned short", [0x12] = "long", [0x22] = "unsigned long",
        [0x13] = "__int64", [0x23] = "unsigned __int64", [0x74] = "int", [0x75] = "unsigned int", [0x76] = "__int64",
        [0x77] = "unsigned __int64", [0x72] = "short", [0x73] = "unsigned short", [0x68] = "signed char",
        [0x69] = "unsigned char", [0x40] = "float", [0x41] = "double", [0x42] = "long double", [0x30] = "bool", [0x31] = "short",
        [0x32] = "int", [0x33] = "__int64", [0x7a] = "char16_t", [0x7b] = "char32_t" };
    public static readonly Dict<string, long> BSIZE = new() {
        ["void"] = 0, ["HRESULT"] = 4, ["signed char"] = 1, ["unsigned char"] = 1, ["char"] = 1, ["wchar_t"] = 2, ["short"] = 2,
        ["unsigned short"] = 2, ["long"] = 4, ["unsigned long"] = 4, ["__int64"] = 8, ["unsigned __int64"] = 8, ["int"] = 4,
        ["unsigned int"] = 4, ["float"] = 4, ["double"] = 8, ["long double"] = 8, ["bool"] = 1, ["char16_t"] = 2, ["char32_t"] = 4 };
    /// <summary>is the record a class, struct, union or enum?</summary>
    public static bool UDT(long? kind) => kind is 0x1504 or 0x1505 or 0x1506 or 0x1507;

    /// <summary>a class, struct, union or enum record; vshape: class and struct only, utype: the number type of an enum</summary>
    public sealed record Udt(string kind, long prop, long field, long size, string name, long? vshape = null, long? utype = null);
    /// <summary>an entry of a field list.  kind: member (name, typ, n offset), base (typ, n offset), vbase (typ), vfptr, static (name, typ), methods (name, typ the method list, n their number),
    /// method (name, typ, n attributes), nested (name, typ), enumerate (name, n value)</summary>
    public readonly record struct Field(string kind, string name = "", long typ = 0, Int n = default);

    // pdbfull.py:104
    public partial class Types {
        public Bytes t;
        public Lst<long> offs = [];
        /// <summary>(is an enum, name) -> the defining record</summary>
        public Dict<(bool, string), long>? _full;
        public long tb, te;
        readonly MSF _msf;
        Dict<long, (long, long, string)>? _ipi;

        // pdbfull.py:105
        public Types(MSF msf) {
            t = msf.stream(2);
            long hsz = t.U32(4);
            (tb, te) = (t.U32(8), t.U32(12));
            long o = hsz;
            while (o < t.Count) {
                long ln = t.U16(o);
                offs.Add(o + 2);
                o += 2 + ln;
            }
            _msf = msf;
        }

        /// <summary>IPI id (S_INLINESITE inlinee) -> 'Class::name' from LF_FUNC_ID (0x1601) / LF_MFUNC_ID (0x1602).</summary>
        // pdbfull.py:118
        public string? func_id(long i) {
            if (_ipi is null) {
                _ipi = new();
                try {
                    var s = _msf.stream(4);
                    long o = s.U32(4), ti = s.U32(8);
                    while (o + 4 <= s.Count) {
                        long ln = s.U16(o), kd = s.U16(o + 2);
                        if (kd is 0x1601 or 0x1602) {
                            long c = s.U32(o + 4);
                            var (n, _) = _cstr(s, o + 12);
                            _ipi[ti] = (kd, c, n);
                        }
                        (o, ti) = (o + 2 + ln, ti + 1);
                    }
                }
                catch (Exception) { }
            }
            if (!_ipi.TryGet(i, out var k)) return null;
            var (kind, a, nm) = k;
            if (kind == 0x1602)
                try { return $"{decl(a)}::{nm}"; }
                catch (Exception) { return nm; }
            return nm;
        }

        // pdbfull.py:146
        public (long?, Bytes, long) rec(long ti) {
            if (ti < tb || ti >= te) return (null, Bytes.Empty, 0);
            long o = offs[ti - tb];
            return (t.U16(o), t, o + 2);
        }

        /// <summary>-> dict for LF_CLASS/STRUCTURE/UNION/ENUM (property, field list, size, name).</summary>
        // pdbfull.py:154
        public Udt? udt(long ti) {
            var (kind, b, o) = rec(ti);
            if (kind is 0x1504 or 0x1505) {
                long prop = b.U16(o + 2), field = b.U32(o + 4), vshape = b.U32(o + 12);
                var (size, o2) = _numeric(b, o + 16);
                var (name, _) = _cstr(b, o2);
                return new(kind == 0x1504 ? "class" : "struct", prop, field, (long)size, name, vshape: vshape);
            }
            if (kind == 0x1506) {
                long prop = b.U16(o + 2), field = b.U32(o + 4);
                var (size, o2) = _numeric(b, o + 8);
                var (name, _) = _cstr(b, o2);
                return new("union", prop, field, (long)size, name);
            }
            if (kind == 0x1507) {
                long prop = b.U16(o + 2), utype = b.U32(o + 4), field = b.U32(o + 8);
                var (name, _) = _cstr(b, o + 12);
                return new("enum", prop, field, size(utype), name, utype: utype);
            }
            return null;
        }

        /// <summary>the defining record of a forward reference (same name), or ti itself.</summary>
        // pdbfull.py:175
        public long full(long ti) {
            var u = udt(ti);
            if (u is null || (u.prop & 0x80) == 0) return ti;
            if (_full is null) index();
            return _full!.Get((u.kind == "enum", u.name), ti);
        }
        void index() {
            _full = new();
            foreach (long i in range(tb, te)) {
                var (k, _, _) = rec(i);
                if (UDT(k)) {
                    var v = udt(i);
                    if (v is not null && (v.prop & 0x80) == 0) _full.SetDefault((v.kind == "enum", v.name), i);
                }
            }
        }

        // pdbfull.py:190
        public long size(long ti) {
            if (ti < 0x1000) {
                if ((ti & 0xf00) != 0) return 8;
                return BSIZE.Get(BUILTIN.Get(ti & 0xff, ""), 0);
            }
            var (kind, b, o) = rec(ti);
            if (kind == 0x1001) return size(b.U32(o));
            if (kind == 0x1002) return 8;
            if (kind == 0x1503) return (long)_numeric(b, o + 8).Item1;
            if (UDT(kind)) return udt(full(ti)) is Udt u ? u.size : 0;
            if (kind == 0x1205) return size(b.U32(o));
            return 0;
        }

        // pdbfull.py:209
        public Lst<long> args(long ti) {
            var (kind, b, o) = rec(ti);
            if (kind != 0x1201) return [];
            long n = b.U32(o);
            return new(range(n).Select(i => b.U32(o + 4 + 4 * i)));
        }

        /// <summary>C++ declaration of `inner` with type ti (inner may be "" for a bare type name).</summary>
        // pdbfull.py:216
        public string decl(long ti, string inner = "") {
            string sp = inner != "" && !(inner[0] is '[' or '(') ? " " + inner : inner;
            if (ti < 0x1000) {
                string @base = BUILTIN.Get(ti & 0xff, "T" + x(ti));
                if ((ti & 0xf00) != 0) return decl(ti & 0xff, "*" + inner);
                return @base + sp;
            }
            var (kind, b, o) = rec(ti);
            if (kind == 0x1001) {
                long u = b.U32(o), attr = b.U16(o + 4);
                string q = ((attr & 1) != 0 ? "const " : "") + ((attr & 2) != 0 ? "volatile " : "");
                long? uk = u >= 0x1000 ? rec(u).Item1 : null;
                if (uk == 0x1002 || u < 0x1000 && (u & 0xf00) != 0) return decl(u, inner != "" ? q.Strip() + " " + inner : q.Strip());
                return q + decl(u, inner);
            }
            if (kind == 0x1002) {
                long u = b.U32(o), attr = b.U32(o + 4);
                long mode = (attr >> 5) & 7;
                string star = mode switch { 0 => "*", 1 => "&", 4 => "&&", _ => "*" };
                if ((attr & (1 << 10)) != 0) star += "const";
                if ((attr & (1 << 12)) != 0) star += " __restrict";
                long? uk = u >= 0x1000 ? rec(u).Item1 : null;
                string core = star + (inner != "" && star.Cut(-1).IsAlpha() ? " " + inner : inner);
                if (uk is 0x1503 or 0x1008 or 0x1009) core = "(" + core + ")";
                return decl(u, core);
            }
            if (kind == 0x1503) {
                long elem = b.U32(o);
                Int total = _numeric(b, o + 8).Item1;
                long es = size(elem) is long z && z != 0 ? z : 1;
                return decl(elem, inner + $"[{fdiv(total, es)}]");
            }
            if (kind is 0x1008 or 0x1009) {
                long rv = b.U32(o), al = kind == 0x1008 ? b.U32(o + 8) : b.U32(o + 16);
                string a = ", ".Join(args(al).Select(q => decl(q)));
                if (a == "") a = "void";
                return decl(rv, inner + "(" + a + ")");
            }
            if (UDT(kind)) return (udt(ti) is Udt w ? w.name : "?") + sp;
            if (kind == 0x1205) return decl(b.U32(o), inner);
            return "T" + x(ti) + sp;
        }

        /// <summary>members of field list fl -> [(kind, ...)]</summary>
        // pdbfull.py:264
        public Lst<Field> fields(long fl) {
            var (kind, b, o) = rec(fl);
            var r = new Lst<Field>();
            if (kind != 0x1203) return r;
            long end = offs[fl - tb] + t.U16(offs[fl - tb] - 2);
            while (o < end) {
                long lk = b.U16(o), typ;
                Int off; string name;
                o += 2;
                if (lk == 0x150d) {                                 // LF_MEMBER
                    typ = b.U32(o + 2);
                    (off, o) = _numeric(b, o + 6);
                    (name, o) = _cstr(b, o);
                    r.Add(new("member", name, typ, off));
                }
                else if (lk == 0x1400) {                            // LF_BCLASS
                    typ = b.U32(o + 2);
                    (off, o) = _numeric(b, o + 6);
                    r.Add(new("base", typ: typ, n: off));
                }
                else if (lk is 0x1401 or 0x1402) {                  // LF_VBCLASS / LF_IVBCLASS
                    long bt = b.U32(o + 2);
                    (_, o) = _numeric(b, o + 10);
                    (_, o) = _numeric(b, o);
                    r.Add(new("vbase", typ: bt));
                }
                else if (lk == 0x1409) {                            // LF_VFUNCTAB
                    o += 6;
                    r.Add(new("vfptr"));
                }
                else if (lk == 0x150e) {                            // LF_STMEMBER
                    typ = b.U32(o + 2);
                    (name, o) = _cstr(b, o + 6);
                    r.Add(new("static", name, typ));
                }
                else if (lk == 0x150f) {                            // LF_METHOD
                    long cnt = b.U16(o), ml = b.U32(o + 2);
                    (name, o) = _cstr(b, o + 6);
                    r.Add(new("methods", name, ml, cnt));
                }
                else if (lk == 0x1511) {                            // LF_ONEMETHOD
                    long attr = b.U16(o);
                    typ = b.U32(o + 2);
                    o += 6;
                    if (((attr >> 2) & 7) is 4 or 6) o += 4;
                    (name, o) = _cstr(b, o);
                    r.Add(new("method", name, typ, attr));
                }
                else if (lk == 0x1510) {                            // LF_NESTTYPE
                    typ = b.U32(o + 2);
                    (name, o) = _cstr(b, o + 6);
                    r.Add(new("nested", name, typ));
                }
                else if (lk == 0x1502) {                            // LF_ENUMERATE
                    Int val;
                    (val, o) = _numeric(b, o + 2);
                    (name, o) = _cstr(b, o);
                    r.Add(new("enumerate", name, n: val));
                }
                else if (lk == 0x1404) {                            // LF_INDEX: continuation
                    long nxt = b.U32(o + 2);
                    r.Extend(fields(nxt));
                    o += 6;
                }
                else break;
                while (o < end && b[o] >= 0xf0) o += b[o] & 0x0f;   // LF_PAD
            }
            return r;
        }

        /// <summary>[(attr, type)] of an LF_METHODLIST</summary>
        // pdbfull.py:324
        public Lst<(long, long)> vmethods(long ml, long cnt) {
            var (_, b, o) = rec(ml);
            var r = new Lst<(long, long)>();
            foreach (long _ in range(cnt)) {
                long attr = b.U16(o), typ = b.U32(o + 4);
                o += 8;
                if (((attr >> 2) & 7) is 4 or 6) o += 4;
                r.Add((attr, typ));
            }
            return r;
        }

        /// <summary>text layout of a UDT: header line + one line per base / vfptr / field, offsets in hex.</summary>
        // pdbfull.py:336
        public string? layout(long ti) {
            ti = full(ti);
            var u = udt(ti);
            if (u is null) return null;
            if (u.kind == "enum") {
                var vals = new Lst<Field>(fields(u.field).Where(f => f.kind == "enumerate"));
                string body = ", ".Join(vals.Cut(null, 40).Select(f => $"{f.name} = {f.n}")) + (vals.Count > 40 ? " ..." : "");
                return $"enum {u.name} : {decl(u.utype!.Value)} {{ {body} }};";
            }
            var lines = new Lst<string> { $"{u.kind} {u.name}  // size 0x{x(u.size)}" };
            var virt = new Lst<string>();
            foreach (var f in fields(u.field)) {
                if (f.kind == "base") lines.Add($"  +0x{x(f.n)} base {decl(f.typ)}");
                else if (f.kind == "vbase") lines.Add($"  virtual base {decl(f.typ)}");
                else if (f.kind == "vfptr") lines.Add("  +0x0 vtable pointer");
                else if (f.kind == "member") {
                    var (kind, b, o) = f.typ >= 0x1000 ? rec(f.typ) : (null, Bytes.Empty, 0);
                    if (kind == 0x1205) {
                        long bt = b.U32(o), ln = b.U8(o + 4), pos = b.U8(o + 5);
                        lines.Add($"  +0x{x(f.n)} {decl(bt, f.name)} : {ln}  // bits {pos}-{pos + ln - 1}");
                    }
                    else lines.Add($"  +0x{x(f.n)} {decl(f.typ, f.name)};");
                }
                else if (f.kind == "method" && (((long)f.n >> 2) & 7) is 1 or 4 or 5 or 6) virt.Add(f.name);
                else if (f.kind == "methods") {
                    if (any(vmethods(f.typ, (long)f.n), q => ((q.Item1 >> 2) & 7) is 1 or 4 or 5 or 6)) virt.Add(f.name);
                }
            }
            if (on(virt)) lines.Add("  virtual: " + ", ".Join(once(virt)));
            return "\n".Join(lines);
        }

        // pdbfull.py:371
        public long? find(string name) {
            if (_full is null) {
                if (te > tb) full(tb);
                if (_full is null) index();
            }
            return _full!.TryGet((false, name), out long ti) || _full.TryGet((true, name), out ti) ? ti : null;
        }

        /// <summary>UDT type indices reached from ti (through pointers, modifiers, arrays), up to `depth` levels of fields.
        /// (Overridden with nothing where no layouts are wanted: rcext.build.)</summary>
        // pdbfull.py:384
        public virtual Lst<long> referenced(long ti, Lst<long> @out, long depth = 1) {
            var seen = new Set<long>();
            void walk(long t, long d) {
                if (t < 0x1000 || seen.Has(t)) return;
                seen.Add(t);
                var (kind, b, o) = rec(t);
                if (kind is 0x1001 or 0x1002 or 0x1205) walk(b.U32(o), d);
                else if (kind == 0x1503) walk(b.U32(o), d);
                else if (UDT(kind)) {
                    long f = full(t);
                    if (!@out.Contains(f)) @out.Add(f);
                    if (d > 0) {
                        var u = udt(f);
                        if (u is not null && u.kind != "enum")
                            foreach (var m in fields(u.field)) {
                                if (m.kind == "member") walk(m.typ, d - 1);
                                else if (m.kind == "base") walk(m.typ, d - 1);
                            }
                    }
                }
            }
            walk(ti, depth);
            return @out;
        }
    }

    // --------------------------------------------------------------------------- modules: procs, locals, lines

    /// <summary>the table of file names scan reads; rcext.build puts another function here for a while, which keeps the whole paths</summary>
    public static Func<MSF, Bytes> NAMES = _names;

    // pdbfull.py:415
    public static Bytes _names(MSF msf) {
        var info = msf.stream(1);
        long o = 28;
        long sz = info.U32(o);
        var buf = info.Cut(o + 4, o + 4 + sz);
        o += 4 + sz;
        long cap = info.U32(o + 4);
        o += 8;
        long nw = info.U32(o), at = o + 4;
        var words = new Lst<long>(range(nw).Select(i => info.U32(at + 4 * i)));
        o += 4 + 4 * nw;
        long nd = info.U32(o);
        o += 4 + 4 * nd;
        Lst<long> present = nw != 0 ? new(range(cap).Where(i => ((words[i / 32] >> (int)(i % 32)) & 1) != 0)) : [];
        foreach (long _ in present) {
            long k = info.U32(o), v = info.U32(o + 4);
            o += 8;
            var (nm, _) = _cstr(buf, k);
            if (nm == "/names") {
                var s = msf.stream(v);
                long ln = s.U32(8);
                return s.Cut(12, 12 + ln);
            }
        }
        return Bytes.Empty;
    }

    /// <summary>the first address of every section of the image</summary>
    // pdbfull.py:440
    public static Lst<long> _sections(MSF msf, Bytes dbi) {
        long modsz = dbi.I32(24), secsz = dbi.I32(28), secmap = dbi.I32(32), srcinfo = dbi.I32(36), tsm = dbi.I32(40), dbghdr = dbi.U32(48), ecsz = dbi.I32(52);
        long o = 64 + modsz + secsz + secmap + srcinfo + tsm + ecsz;
        var idx = new Lst<long>(range(dbghdr / 2).Select(i => dbi.U16(o + 2 * i)));
        var sh = msf.stream(idx[5]);
        return new(range(0, sh.Count, 40).Select(i => sh.U32(i + 12)));
    }

    /// <summary>an object file of the image: its name, its symbol stream and the sizes of the parts of that stream (symbols, old and new line tables)</summary>
    public sealed record Module(string module, string obj, long stream, long sym, long c11, long c13);

    // pdbfull.py:448
    public static (Bytes, Lst<Module>) modules(MSF msf) {
        var dbi = msf.stream(3);
        long modsz = dbi.I32(24);
        long off = 64;
        var r = new Lst<Module>();
        while (off < 64 + modsz) {
            long ss = dbi.U16(off + 34), sb = dbi.U32(off + 36), c11 = dbi.U32(off + 40), c13 = dbi.U32(off + 44);
            var (mn, o) = _cstr(dbi, off + 64);
            (string on, o) = _cstr(dbi, o);
            r.Add(new(mn, on, ss, sb, c11, c13));
            off = (o + 3) & ~3L;
        }
        return (dbi, r);
    }

    /// <summary>CodeView compressed unsigned integer -> (value, next index); (None, i) on a bad lead byte.</summary>
    // pdbfull.py:461
    public static (long?, long) _cv_uint(Bytes b, long i) {
        if (i >= b.Count) return (null, i);
        long x = b[i];
        if ((x & 0x80) == 0) return (x, i + 1);
        if ((x & 0xC0) == 0x80 && i + 1 < b.Count) return (((x & 0x3F) << 8) | b[i + 1], i + 2);
        if ((x & 0xE0) == 0xC0 && i + 3 < b.Count) return (((x & 0x1F) << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3], i + 4);
        return (null, i);
    }

    // pdbfull.py:475
    public static long _cv_sint(long v) => (v & 1) != 0 ? -(v >> 1) : v >> 1;

    /// <summary>S_INLINESITE binary annotations -> ([[lo, hi), ...] code offsets in the parent function, first line delta).
    /// Opcodes (cvinfo.h BinaryAnnotationOpcode): 1 CodeOffset, 2 ChangeCodeOffsetBase, 3 ChangeCodeOffset,
    /// 4 ChangeCodeLength, 5 ChangeFile, 6 ChangeLineOffset, 7 ChangeLineEndDelta, 8 ChangeRangeKind,
    /// 9 ChangeColumnStart, 10 ChangeColumnEndDelta, 11 ChangeCodeOffsetAndLineOffset,
    /// 12 ChangeCodeLengthAndCodeOffset, 13 ChangeColumnEnd. A code offset change starts a point; a length closes it,
    /// else the next point does. A length does not move the offset: the next delta counts from the previous range's
    /// start (2026-12-21: 13,598 of 13,598 range ends on retail instruction boundaries over 15 tier-high functions,
    /// 7,092 when a length moved the offset; work/liftraise/deinline/ann_probe.py).</summary>
    // pdbfull.py:479
    public static (Lst<(long, long)>, long?) _site_ranges(Bytes s, long start, long end) {
        var b = s.Cut(start, end);
        long i = 0, off = 0, line = 0;
        long? line0 = null;
        var pts = new Lst<(long, long?)>();                         // [start, length or None]
        while (i < b.Count) {
            (long? op, i) = _cv_uint(b, i);
            if (!on(op)) break;                                     // 0 = padding / end
            long? v;
            if (op is (>= 1 and <= 10) or 13) {
                (v, i) = _cv_uint(b, i);
                if (v is null) break;
                if (op == 1) {
                    off = v.Value;
                    pts.Add((off, null));
                }
                else if (op == 3) {
                    off += v.Value;
                    pts.Add((off, null));
                }
                else if (op == 4) {
                    if (pts.Count > 0 && pts[-1].Item2 is null) pts[-1] = (pts[-1].Item1, v);
                }
                else if (op == 6) {
                    line += _cv_sint(v.Value);
                    line0 ??= line;
                }
            }
            else if (op == 11) {
                (v, i) = _cv_uint(b, i);
                if (v is null) break;
                off += v.Value & 0xF;
                line += _cv_sint(v.Value >> 4);
                line0 ??= line;
                pts.Add((off, null));
            }
            else if (op == 12) {
                (long? ln_, i) = _cv_uint(b, i);
                (long? d, i) = _cv_uint(b, i);
                if (ln_ is null || d is null) break;
                off += d.Value;
                pts.Add((off, ln_));
            }
            else break;
        }
        var rg = new Lst<(long, long)>();
        foreach (var (k, (lo, n)) in enumerate(pts)) {
            long? hi = n is not null ? lo + n : k + 1 < pts.Count ? pts[k + 1].Item1 : null;
            if (hi is null || hi <= lo) continue;
            if (rg.Count > 0 && rg[-1].Item2 == lo) rg[-1] = (rg[-1].Item1, hi.Value);
            else rg.Add((lo, hi.Value));
        }
        return (rg, line0);
    }

    /// <summary>a function of the debug file (scan).  rva: null when its section is unknown; callsites: (offset in the function, type of the called function); lines: (offset, file, line), sorted</summary>
    public sealed class Proc {
        public string name = "", obj = "";
        public long type, len, seg, off, blocks;
        public long? rva;
        public bool @static;
        public Lst<Local> locals = [];
        public Lst<(long at, long type)> callsites = [];
        public Lst<Site>? sites;
        public Lst<RegLocal>? reglocals;
        public Lst<(long at, string file, long line)>? lines;
    }
    /// <summary>a variable in the frame: base register (-1: S_BPREL32), offset, number of blocks around it, the inline sites around it (ItemId, record offset),
    /// its block (offset in the function, length)</summary>
    public sealed record Local(string name, long type, long reg, long off, long depth, Lst<(long id, long site)> inl, (long at, long len)? block);
    /// <summary>an inline site: ItemId of the inlined function, offset of its record, depth, record offset of the site around it, its code ranges, first line delta</summary>
    public sealed record Site(long id, long site, long depth, long? parent, Lst<(long lo, long hi)> ranges, long? line0);
    /// <summary>a variable with places (S_LOCAL)</summary>
    public sealed record RegLocal(string name, long type, long flags, Lst<Place> places, Lst<(long id, long site)> inl, long depth);
    /// <summary>where a variable lives: loc the register or frame place, start and length of the code range, kind of the record, gaps (start, length).
    /// A frame place for the whole function: loc "frame", start its offset, the rest None</summary>
    public sealed record Place(string loc, long? start, long? len, long? kind, Lst<(long, long)> gaps);

    /// <summary>{rva: proc dict} for every S_GPROC32 / S_LPROC32 (only rvas in `want` when given).</summary>
    // pdbfull.py:542
    public static Dict<long, Proc> scan(MSF msf, Set<long>? want = null) {
        var (dbi, mods) = modules(msf);
        var secs = _sections(msf, dbi);
        var names = NAMES(msf);
        var procs = new Dict<long, Proc>();
        foreach (var m in mods) {
            if (m.stream == 0xFFFF || m.sym <= 4) continue;
            var s = msf.stream(m.stream);
            long o = 4;
            var stack = new Lst<(string k, Proc? p, long a, long b)>();        // proc; block (offset, length); inl (inlinee ItemId, site record offset)
            Proc? cur = null;
            var here = new Dict<(long, long), Proc>();
            Lst<(long, long)> inlines() => new(stack.Where(q => q.k == "inl").Select(q => (q.a, q.b)));
            long nblocks() => count(stack, q => q.k == "block");
            while (o + 4 <= m.sym) {
                long ln = s.U16(o), kind = s.U16(o + 2);
                long body = o + 4;
                if (kind is 0x1110 or 0x110f or 0x1146 or 0x1147) {
                    long plen = s.U32(body + 12), typ = s.U32(body + 24), poff = s.U32(body + 28), seg = s.U16(body + 32);
                    var (name, _) = _cstr(s, body + 35);
                    long? rva = 0 < seg && seg <= secs.Count ? secs[seg - 1] + poff : null;
                    cur = new Proc { name = name, type = typ, len = plen, rva = rva, seg = seg, off = poff, obj = m.obj, @static = kind is 0x110f or 0x1146 };
                    stack.Add(("proc", cur, 0, 0));
                }
                else if (kind == 0x1103) {                          // S_BLOCK32: keep the code range (scope placement)
                    long blen = s.U32(body + 8), boff = s.U32(body + 12);
                    stack.Add(("block", null, boff, blen));
                    if (cur is not null) cur.blocks += 1;
                }
                else if (kind is 0x114d or 0x115d) {                // S_INLINESITE(2): locals inside belong to an inlinee
                    long inl_id = s.U32(body + 8);
                    if (cur is not null) {                          // 2026-12-15: the site's code ranges (binary annotations)
                        long ann = body + 12 + (kind == 0x115d ? 4 : 0);
                        long depth = count(stack, q => q.k == "inl");
                        long? parent = null;
                        foreach (var q in reversed(stack)) if (q.k == "inl") { parent = q.b; break; }
                        var (rg, line0) = _site_ranges(s, ann, o + 2 + ln);
                        (cur.sites ??= []).Add(new(inl_id, o, depth, parent, rg, line0));
                    }
                    stack.Add(("inl", null, inl_id, o));
                }
                else if (kind == 0x114e) {                          // S_INLINESITE_END
                    if (stack.Count > 0 && stack[-1].k == "inl") stack.Pop();
                }
                else if (kind is 0x1111 or 0x110b && cur is not null) {        // S_REGREL32 / S_BPREL32
                    long roff = s.I32(body), typ = s.U32(body + 4), reg;
                    string name;
                    if (kind == 0x1111) {
                        reg = s.U16(body + 8);
                        (name, _) = _cstr(s, body + 10);
                    }
                    else {
                        reg = -1;
                        (name, _) = _cstr(s, body + 8);
                    }
                    (long, long)? blk = null;
                    foreach (var q in reversed(stack)) if (q.k == "block") { blk = (q.a - cur.off, q.b); break; }
                    cur.locals.Add(new(name, typ, reg, roff, nblocks(), inlines(), blk));
                }
                else if (kind == 0x113e && cur is not null) {       // S_LOCAL: named local with live ranges (optimised debug info)
                    long typ = s.U32(body), lfl = s.U16(body + 4);
                    var (name, _) = _cstr(s, body + 6);
                    (cur.reglocals ??= []).Add(new(name, typ, lfl, [], inlines(), nblocks()));
                }
                else if (kind is 0x1141 or 0x1142 or 0x1143 or 0x1144 or 0x1145 && cur is not null && on(cur.reglocals)) {
                    long end_rec = o + 2 + ln;                      // S_DEFRANGE_*: where the last S_LOCAL lives
                    if (kind == 0x1144)                             // FRAMEPOINTER_REL_FULL_SCOPE: frame offset, whole scope
                        cur.reglocals![-1].places.Add(new("frame", s.I32(body), null, null, []));
                    else {
                        string loc; long p;
                        string rn(long reg) => REGNAME.Get(reg, "r" + reg);
                        if (kind == 0x1141) (loc, p) = (rn(s.U16(body)), body + 4);
                        else if (kind == 0x1143) (loc, p) = ($"{rn(s.U16(body))}@{s.U32(body + 4) & 0xFFF}", body + 8);
                        else if (kind == 0x1142) (loc, p) = (F("frame%+#x", s.I32(body)), body + 4);
                        else (loc, p) = (F("%s%+#x", rn(s.U16(body)), s.I32(body + 4)), body + 8);        // REGISTER_REL: base register + offset (spilled)
                        long rs = s.U32(p), rsec = s.U16(p + 4), rcb = s.U16(p + 6);
                        long? st = 0 < rsec && rsec <= secs.Count && cur.rva is not null ? secs[rsec - 1] + rs - cur.rva : null;
                        var gaps = new Lst<(long, long)>(range(p + 8, end_rec - 3, 4).Select(q => (s.U16(q), s.U16(q + 2))));
                        cur.reglocals![-1].places.Add(new(loc, st, rcb, kind, gaps));
                    }
                }
                else if (kind == 0x1139 && cur is not null)         // S_CALLSITEINFO
                    cur.callsites.Add((s.U32(body), s.U32(body + 8)));
                else if (kind == 0x0006) {                          // S_END
                    if (stack.Count > 0) {
                        var (k, p, _, _) = stack.Pop();
                        if (k == "proc") {
                            if (p!.rva is long at && (want is null || want.Has(at))) {
                                here[(p.seg, p.off)] = p;
                                procs[at] = p;
                            }
                            cur = null;
                            foreach (var q in reversed(stack)) if (q.k == "proc") { cur = q.p; break; }
                        }
                    }
                }
                o += 2 + ln;
            }
            if (!on(here) || m.c13 == 0) continue;
            var c = s.Cut(m.sym + m.c11, m.sym + m.c11 + m.c13);
            var files = new Dict<long, string>();
            var subs = new Lst<(long, long, long)>();
            o = 0;
            while (o + 8 <= c.Count) {
                long k = c.U32(o), ln = c.U32(o + 4);
                subs.Add((k, o + 8, ln));
                o = (o + 8 + ln + 3) & ~3L;
            }
            foreach (var (k, at, ln) in subs)
                if (k == 0xF4) {
                    long p = at;
                    while (p < at + ln) {
                        long noff = c.U32(p), cs = c.U8(p + 4);
                        string nm = noff < names.Count ? _cstr(names, noff).Item1 : "?";
                        files[p - at] = nm[(nm.LastIndexOfAny(['\\', '/']) + 1)..];
                        p = (p + 6 + cs + 3) & ~3L;
                    }
                }
            foreach (var (k, at, ln) in subs) {
                if (k != 0xF2) continue;
                long offc = c.U32(at), segc = c.U16(at + 4);
                long p = at + 12;
                if (!here.TryGet((segc, offc), out var proc)) continue;
                var rows = proc.lines ??= [];
                while (p < at + ln) {
                    long fid = c.U32(p), nl = c.U32(p + 4), cb = c.U32(p + 8);
                    long q = p + 12;
                    foreach (long i in range(nl)) {
                        long lo = c.U32(q + 8 * i), lf = c.U32(q + 8 * i + 4);
                        rows.Add((lo, files.Get(fid, "?"), lf & 0xFFFFFF));
                    }
                    p += cb;
                }
                rows.Sort();
            }
        }
        return procs;
    }

    // --------------------------------------------------------------------------- skeletons

    /// <summary>CV_AMD64 register ids (rsp=335)</summary>
    public static readonly Dict<long, string> REGS = new() { [335] = "rsp", [334] = "rbp", [332] = "rsi", [331] = "rdx", [330] = "rcx" };

    /// <summary>CV_AMD64 register ids -> names (cvconst.h).</summary>
    // pdbfull.py:671
    public static Dict<long, string> _regnames() {
        var m = new Dict<long, string>();
        foreach (var (i, n) in enumerate("al cl dl bl ah ch dh bh ax cx dx bx sp bp si di eax ecx edx ebx esp ebp esi edi".Words())) m[1 + i] = n;
        foreach (long i in range(8)) {
            m[154 + i] = "xmm" + i;
            m[252 + i] = "xmm" + (8 + i);
        }
        foreach (var (i, n) in enumerate("sil dil bpl spl rax rbx rcx rdx rsi rdi rbp rsp".Words())) m[324 + i] = n;
        foreach (long i in range(8)) (m[336 + i], m[344 + i], m[352 + i], m[360 + i]) = ($"r{8 + i}", $"r{8 + i}b", $"r{8 + i}w", $"r{8 + i}d");
        return m;
    }

    public static readonly Dict<long, string> REGNAME = _regnames();

    static Val list_(IEnumerable<Val> s) => Val.Of(new Lst<Val>(s));
    static Val pairs(IEnumerable<(long, long)> s) => list_(s.Select(q => list_([q.Item1, q.Item2])));

    /// <summary>the prompt-facing record of one proc.</summary>
    // pdbfull.py:689
    public static Obj skeleton(Types T, Proc p, string? main_file = null) {
        long rv = 0;
        var (kind, b, o) = p.type >= 0x1000 ? T.rec(p.type) : (null, Bytes.Empty, 0);
        Lst<long> @params = [];
        long cls = 0, this_t = 0;
        if (kind == 0x1009) {
            (rv, cls, this_t) = (b.U32(o), b.U32(o + 4), b.U32(o + 8));
            @params = T.args(b.U32(o + 16));
        }
        else if (kind == 0x1008) {
            rv = b.U32(o);
            @params = T.args(b.U32(o + 8));
        }
        var lines = p.lines ?? [];
        var files = new Counter<string>(lines.Select(l => l.file));
        string? main = on(main_file) ? main_file : files.Count > 0 ? max(files.Items, q => q.v).k : null;
        var seq = new Lst<Val>();
        (string, long)? last = null;
        foreach (var (lo, f, ln) in lines) {
            var key = (f, ln);
            if (key != last) {
                seq.Add(list_([lo, f, ln]));
                last = key;
            }
        }
        var loc = new Lst<Obj>();
        foreach (var r in p.locals) {
            string at = (r.reg >= 0 ? REGS.Get(r.reg, "r" + r.reg) : "") + F("%+#x", r.off);
            var e = new Obj([("name", r.name), ("type", T.decl(r.type, r.name)), ("frame", at), ("depth", r.depth), ("size", T.size(r.type))]);
            if (on(r.inl)) e["inlinee"] = pairs(r.inl);             // nested inline sites, outer first: [IPI ItemId, site id]
            if (r.block is (long, long) z) e["block"] = list_([z.Item1, z.Item2]);        // [code offset in the function, length]
            loc.Add(e);
        }
        var refs = new Lst<long>();
        foreach (long t in (long[])[cls, rv, .. @params, .. p.locals.Select(r => r.type)])
            if (t != 0) T.referenced(t, refs, depth: 1);
        var layouts = new Lst<Val>();
        foreach (long t in refs.Cut(null, 24)) {
            string? lay = T.layout(t);
            if (on(lay) && !lay!.SplitBy("\n")[0].Contains("<lambda_", StringComparison.Ordinal)) layouts.Add(lay);
        }
        Val reglocal(RegLocal r) {
            var e = new Obj([("name", r.name), ("type", T.decl(r.type, r.name)), ("param", (r.flags & 1) != 0),
                ("ranges", list_(r.places.Select(q => list_([q.loc, q.start, q.len, q.kind, pairs(q.gaps)]))))]);
            if (on(r.inl)) {
                e["inlinee"] = pairs(r.inl);
                e["inline"] = list_(r.inl.Select(q => (Val)T.func_id(q.id)));
            }
            if (r.depth != 0) e["depth"] = r.depth;
            return Val.Of(e);
        }
        return new Obj([
            ("name", p.name), ("static", p.@static), ("size", p.len),
            ("return", rv != 0 ? T.decl(rv) : null),
            ("class", cls != 0 ? T.decl(cls) : null),
            ("this_const", this_t != 0 && T.rec(this_t).Item1 == 0x1002 && T.decl(this_t).Contains("const", StringComparison.Ordinal)),
            ("params", list_(@params.Select(q => (Val)T.decl(q)))),
            ("locals", list_(loc.Select(q => Val.Of(q)))),
            // S_LOCAL + S_DEFRANGE_*: named locals with where they live over which code ranges (offsets in the
            // dev build's function): [location, start, length, record kind, gaps [[gap start, gap length]]]
            ("reglocals", list_((p.reglocals ?? []).Select(reglocal))),
            // 2026-12-15: inline sites with their code ranges (S_INLINESITE binary annotations): which bytes of the
            // function each inlined helper produced. [code offsets lo, hi) in the dev build's function = retail's
            // for tier high. site = record offset (the reglocals' inlinee chain names the same ids), parent likewise.
            ("sites", list_((p.sites ?? []).Select(q => Val.Of(new Obj([("helper", T.func_id(q.id)), ("id", q.id), ("site", q.site), ("depth", q.depth),
                ("parent", q.parent), ("ranges", pairs(q.ranges)), ("line", q.line0)]))))),
            ("file", main), ("obj", p.obj[(p.obj.LastIndexOfAny(['\\', '/']) + 1)..]),
            ("lines", Val.Of(seq)), ("blocks", p.blocks),
            ("types", Val.Of(layouts)),
        ]);
    }

    /// <summary>{address offset in the developer build: (our address, how sure the pairing is)}, from local/pdbfull_map.json</summary>
    // pdbfull.py:752
    public static Dict<long, (string, string)> _targets() =>
        new(Json.obj(rcpath.in_project("local/pdbfull_map.json")).Items.Select(q => (int64((string)q.v[0], 16), (q.k, (string)q.v[1]))));

    // pdbfull.py:757
    public static void build() {
        Directory.CreateDirectory(OUT);
        var msf = new MSF(PDB);
        var T = new Types(msf);
        var tg = _targets();
        var procs = scan(msf, set(tg.Keys));
        long n = 0;
        foreach (var (rva, (addr, tier)) in tg.Items) {
            if (!procs.TryGet(rva, out var p)) continue;
            var sk = skeleton(T, p);
            sk["tier"] = tier;
            sk["dev_rva"] = "0x" + x(rva);
            Json.dump(sk, $"{OUT}/{addr}.json");
            n += 1;
        }
        print("skeletons", n, "of", tg.Count, "targets;", procs.Count, "procs found");
    }

    // --------------------------------------------------------------------------- prompt side (no PDB needed)

    static readonly Dict<string, Obj> _CACHE = new();

    // pdbfull.py:781
    /// <summary>RC_NOPDB=1: the game without its debug file, as a program nobody has records of: no prototype of the function, none of its callees (devcalls goes through `get`)</summary>
    static readonly bool NONE = env("RC_NOPDB", "0") == "1";
    public static Obj? get(Val addr) {
        if (rcpe.EXT is rcext.Project P) return P.get(addr);
        if (NONE) return null;
        string a;
        try { a = hex(addr.IsInt ? (Int)addr : int128(str(addr), 16)); }
        catch (ValueError) { return null; }
        if (!_CACHE.Has(a)) {
            if (_CACHE.Count > 4096) _CACHE.Clear();
            try { _CACHE[a] = Json.loads(read($"{OUT}/{a}.json")).As<Obj>()!; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ValueError) { return null; }                    // not cached: a later build may write it
        }
        return _CACHE[a];
    }

    /// <summary>{code offset: "File.cpp:123"} at each change of source line (the instruction listing can carry them).</summary>
    // pdbfull.py:796
    public static Dict<long, string> line_marks(string addr) {
        var sk = get(addr);
        if (!on(sk)) return new();
        return new((on(sk!.Get("lines")) ? sk.List("lines") : []).Select(l => ((long)l[0], $"{str(l[1])}:{(long)l[2]}")));
    }

    static Obj? _THIS;

    /// <summary>A class function without `this` (devcalls build's _hasthis.json; "static" in a skeleton means file-local).</summary>
    // pdbfull.py:807
    public static bool _static_member(Obj sk) {
        if (rcpe.EXT is rcext.Project P) return P.static_member(sk);
        if (_THIS is null)
            try { _THIS = Json.loads(read(OUT + "/_hasthis.json")).As<Obj>()!; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ValueError) { _THIS = new(); }
        var dv = sk.Get("dev_rva");
        return on(dv) && _THIS.TryGet(int64((string)dv, 16).ToString("x"), out var v) && v == 0;
    }

    // pdbfull.py:818
    public static string block(string addr, long max_chars = 6000) {
        var sk = get(addr);
        if (!on(sk)) return "";
        string trust = sk!.Get("tier") == "high" ? "same machine code as the target, so trust them" :
            "the code changed since, so treat them as hints";
        var r = new Lst<string> { "", $"From the game's full debug symbols (the development build's PDB; {trust}):" };
        Lst<Val> items(string k) => on(sk.Get(k)) ? sk.List(k) : [];
        if (!sk.Get("return").IsNone || on(sk.Get("params"))) {
            string ps = ", ".Join(items("params").Select(q => (string)q));
            r.Add(F("- Exact types: returns %s; parameters (%s)%s%s.",
                on(sk.Get("return")) ? sk["return"] : "void", ps != "" ? ps : "none",
                on(sk.Get("class")) ? F(_static_member(sk) ? "; static member of %s (no this)" : "; member of %s", sk["class"]) : "",
                on(sk.Get("this_const")) ? " (const method)" : ""));
        }
        if (on(sk.Get("locals"))) {
            var loc = sorted(sk.List("locals").Select(q => q.As<Obj>()!), q => q.Str("frame"));
            r.Add("- Stack locals the compiler kept in the frame (declare these, with these types; " +
                "register-only locals are not listed):");
            foreach (var q in loc.Cut(null, 30)) r.Add($"    {q.Str("type")};   // {q.Str("frame")}{(on(q.Get("depth")) ? ", inner block" : "")}");
        }
        var ls = items("lines");
        if (on(ls)) {
            var main = sk.Get("file");
            var mine = new Lst<long>(ls.Where(l => l[1] == main).Select(l => (long)l[2]));
            var other = new Dict<string, Set<long>>();
            foreach (var l in ls) if (l[1] != main) other.SetDefault((string)l[1], () => []).Add((long)l[2]);
            r.Add($"- Source: {str(main)}, lines {(on(mine) ? min(mine) : 0)}-{(on(mine) ? max(mine) : 0)}; {ls.Count} line changes in the code; the listing below carries " +
                "`; File:line` marks where each line starts.");
            if (on(other))
                r.Add($"- Code inlined from other files (helpers or inline methods written there): {"; ".Join(
                    list(other.Items).Cut(null, 10).Select(q => $"{q.k} lines {",".Join(sorted(q.v).Cut(null, 12).Select(n => str(n)))}"))}.");
        }
        if (on(sk.Get("types"))) {
            r.Add("- The game's layouts of the types it uses (offsets in hex):");
            foreach (var lay in sk.List("types")) r.Add("    " + ((string)lay).Replace("\n", "\n    "));
        }
        string text = "\n".Join(r);
        if (text.Length > max_chars) text = text.Cut(null, max_chars).RSplitBy("\n", 1)[0] + "\n    ... (more layouts cut)";
        return text;
    }

    // pdbfull.py:861
    public static void main(Lst<string> a) {
        if (a.Count == 0 || a[0] == "build") build();
        else if (a[0] == "show") {
            string t = block(a[1], 100000);
            print(t != "" ? t : "no skeleton");
        }
        else if (a[0] == "type") {
            var msf = new MSF(PDB);
            var T = new Types(msf);
            long? ti = T.find(a[1]);
            print(ti is long i ? T.layout(i) : "not found");
        }
    }
}
