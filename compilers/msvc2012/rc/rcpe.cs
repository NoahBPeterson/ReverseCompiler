/// <summary>The game image as data: bytes of a function, its unwind record and whether it has C++ exception handling.
/// 
/// Why EH matters (read from c2.dll, checked with the scheduler switched off, docs/compiler/rc_passes.md): a function
/// whose tagFUNC flags have 0xa00000 set is not scheduled (dop2_PreEncode) and gets no FgCodeMotion / FgCoalesceLabels
/// (dop2_FinalFlowOpts): its emitted instruction order is the code generator's order.</summary>
public static partial class rcpe {
    static Image? _PE;
    /// <summary>another project in the place of the game (rcext.use), null: the game</summary>
    public static rcext.Project? EXT;
    static Set<long>? _CXX;

    // rcpe.py:20
    public partial class Image {
        public Bytes b;
        public long nsec, @base, pdata_rva, pdata_size;
        /// <summary>(name, address, size in memory, place in the file, size in the file)</summary>
        public Lst<(string, long, long, long, long)> secs = [];
        /// <summary>exception directory: (begin, end, unwind record) of every function</summary>
        public Lst<(long, long, long)> rf = [];
        public Lst<long> rf_begin;

        // rcpe.py:21
        public Image(string path) {
            b = readBytes(path);
            long e = b.U32(0x3c);
            nsec = b.U16(e + 6);
            long opt = b.U16(e + 20);
            @base = (long)b.U64(e + 24 + 24);
            long s = e + 24 + opt;
            foreach (var i in range(nsec)) {
                string name = b.Cut(s + i * 40, s + i * 40 + 8).Latin1().RStrip("\0");
                var (vsz, rva, rsz, raw) = (b.U32(s + i * 40 + 8), b.U32(s + i * 40 + 12), b.U32(s + i * 40 + 16), b.U32(s + i * 40 + 20));
                secs.Add((name, rva, vsz, raw, rsz));
            }
            // exception directory (index 3)
            long dd = e + 24 + 112;
            (pdata_rva, pdata_size) = (b.U32(dd + 3 * 8), b.U32(dd + 3 * 8 + 4));
            long o = off(pdata_rva), n = fdiv(pdata_size, 12);
            foreach (var i in range(n)) rf.Add((b.U32(o + i * 12), b.U32(o + i * 12 + 4), b.U32(o + i * 12 + 8)));
            rf_begin = new(rf.Select(r => r.Item1));
        }

        // rcpe.py:41
        public long off(long rva) {
            foreach (var (_, r, vsz, raw, rsz) in secs)
                if (r <= rva && rva < r + max(vsz, rsz)) return rva - r + raw;
            throw new ValueError(F("rva %x", rva));
        }

        /// <summary>VA of the start of the section holding va (None outside the image)</summary>
        // rcpe.py:47
        public long? section_start(long va) {
            long rva = va - @base;
            foreach (var (_, r, vsz, _, rsz) in secs)
                if (r <= rva && rva < r + max(vsz, rsz)) return @base + r;
            return null;
        }

        // rcpe.py:55
        public Bytes read(long va, long n) {
            long o = off(va - @base);
            return b.Cut(o, o + n);
        }

        // rcpe.py:59
        public (long, long, long)? runtime_function(long va) {
            long rva = va - @base, i = bisect_right(rf_begin, rva) - 1;
            if (i >= 0 && rf[i].Item1 <= rva && rva < rf[i].Item2) return rf[i];
            return null;
        }

        /// <summary>{"flags", "handler_rva", "prolog", "codes", "frame_reg", "chained"} of the function at va, or None.</summary>
        // rcpe.py:66
        public Unwind? unwind(long va) {
            if (runtime_function(va) is not (long, long, long) f) return null;
            long o = off(f.Item3);
            var (vf, prolog, ncodes, fr) = (b.U8(o), b.U8(o + 1), b.U8(o + 2), b.U8(o + 3));
            long flags = vf >> 3;
            var res = new Unwind { flags = flags, prolog = prolog, codes = ncodes, frame_reg = fr & 15, handler_rva = null, begin = f.Item1, end = f.Item2, lsda_rva = null };
            long p = o + 4 + ((ncodes + 1) & ~1L) * 2;
            if ((flags & 3) != 0) {
                res.handler_rva = b.U32(p);
                res.lsda_rva = f.Item3 + (p + 4 - o);
            }
            return res;
        }

        /// <summary>runtime function records inside [va, va+size): the main body and its funclets do not share one</summary>
        // rcpe.py:82
        public Lst<(long, long, long)> chunks(long va, long size) {
            long rva = va - @base, i = bisect_left(rf_begin, rva);
            Lst<(long, long, long)> @out = [];
            while (i < rf.Count && rf[i].Item1 < rva + size) {
                @out.Add(rf[i]);
                i += 1;
            }
            return @out;
        }
    }

    // rcpe.py:93
    public static Image image() => EXT is not null ? EXT.image() : _PE ??= new Image(rcpath.IMAGE);

    /// <summary>RVAs of the C++ EH personality routines (__CxxFrameHandler3 and its GS variant): the handlers whose language
    /// data starts with a FuncInfo magic 0x19930520..22 (read through the first dword of the RVA the LSDA points to).</summary>
    // rcpe.py:105
    public static Set<long> cxx_handlers() {
        if (EXT is not null) return EXT.handlers;
        if (_CXX is null) {
            var im = image(); Dict<long, (long, long)> cnt = new();
            foreach (var r in im.rf) {
                long o;
                try { o = im.off(r.Item3); } catch (ValueError) { continue; }
                long vf = im.b.U8(o), ncodes = im.b.U8(o + 2);
                if (((vf >> 3) & 3) == 0) continue;
                long p = o + 4 + ((ncodes + 1) & ~1L) * 2, h = im.b.U32(p), fi = im.b.U32(p + 4), magic;
                try { magic = im.b.U32(im.off(fi)); } catch (Exception e) when (e is ValueError or StructError) { magic = 0; }
                var c = cnt.Get(h, (0, 0));
                cnt[h] = (c.Item1 + 1, c.Item2 + (0x19930520 <= magic && magic <= 0x19930522 ? 1 : 0));
            }
            _CXX = new(cnt.Items.Where(x => x.v.Item2 * 2 > x.v.Item1 && x.v.Item1 > 20).Select(x => x.k));
        }
        return _CXX;
    }

    // rcpe.py:135
    public static bool has_cxx_eh(long va) => image().unwind(va) is Unwind u && u.handler_rva is long h && cxx_handlers().Has(h);

    // rcpe.py:145
    public static void main(Lst<string> argv) {
        var im = image();
        print("image", rcpath.IMAGE, F("base %x", im.@base), "runtime functions", im.rf.Count, "C++ EH handlers", new Lst<string>(cxx_handlers().Select(h => x(h))));
        foreach (var a in argv) {
            long va = int64(a, 16);
            print(a, im.unwind(va), "C++ EH:", has_cxx_eh(va));
        }
    }
}
