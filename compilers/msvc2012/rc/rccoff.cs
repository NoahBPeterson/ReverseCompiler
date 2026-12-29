/// <summary>COFF object reader for the comparer: sections, symbols and relocations of an x64 .obj written by cl.
/// 
/// Only what rcbench needs: where a function's bytes are, which symbol each relocated field of an
/// instruction names, and the bytes of a constant the compiler emitted into the object (float / xmm literals, strings).</summary>
public static partial class rccoff {
    // rccoff.py:9
    public partial class Sym : IRepr {
        public string name;
        public long value, sec, type, cls, naux, index;

        // rccoff.py:12
        public Sym(string name, long value, long sec, long typ, long cls, long naux, long index) =>
            (this.name, this.value, this.sec, this.type, this.cls, this.naux, this.index) = (name, value, sec, typ, cls, naux, index);

        // rccoff.py:15
        public string Repr() => F("Sym(%s sec %d +%x)", name, sec, value);
    }

    // rccoff.py:19
    public partial class Sec {
        public string name;
        public Bytes data;
        /// <summary>(place in the section, number of the symbol, type)</summary>
        public Lst<(long, long, long)> relocs;
        public long flags, index;

        // rccoff.py:22
        public Sec(string name, Bytes data, Lst<(long, long, long)> relocs, long flags, long index) =>
            (this.name, this.data, this.relocs, this.flags, this.index) = (name, data, relocs, flags, index);
    }

    // rccoff.py:26
    public partial class Obj {
        public Bytes b;
        /// <summary>index -> Sym</summary>
        public Dict<long, Sym> syms;
        public Dict<string, Sym> by_name;
        public Lst<Sec> secs;
        /// <summary>names only the compiler gives (guard of a local static, its exit function) -> the address they stand for, bound by the first use of a comparison</summary>
        public Dict<string, Int> bound = new();

        // rccoff.py:27
        public Obj(Bytes b) {
            this.b = b;
            var (mach, nsec, _, symptr, nsym, opt, _) = (b.U16(0), b.U16(2), b.U32(4), b.U32(8), b.U32(12), b.U16(16), b.U16(18));
            if (mach != 0x8664) throw new ValueError(F("not an x64 object (machine %x)", mach));
            long strtab = symptr + nsym * 18;

            string sname(Bytes raw) {
                if (raw.Cut(0, 4) == new Bytes([0, 0, 0, 0])) {
                    long o = raw.U32(4);
                    long e = b.Index([0], strtab + o);
                    return b.Cut(strtab + o, e).Latin1();
                }
                return raw.Latin1().RStrip("\0");
            }

            syms = new();
            by_name = new();
            long i = 0;
            while (i < nsym) {
                var raw = b.Cut(symptr + i * 18, symptr + i * 18 + 18);
                var (value, sec, typ, cls, naux) = (raw.U32(8), raw.I16(12), raw.U16(14), raw.U8(16), raw.U8(17));
                var s = new Sym(sname(raw.Cut(0, 8)), value, sec, typ, cls, naux, i);
                syms[i] = s;
                if (cls is 2 or 3 && !by_name.Has(s.name)) by_name[s.name] = s;
                i += 1 + naux;
            }
            secs = [];
            long at = 20 + opt;
            foreach (var k in range(nsec)) {
                var name = b.Cut(at, at + 8); string nm;
                var (rsz, rptr, relptr, nrel, flags) = (b.U32(at + 16), b.U32(at + 20), b.U32(at + 24), b.U16(at + 32), b.U32(at + 36));
                if (name.Cut(0, 1) == new Bytes([(byte)'/'])) {
                    long so = int64(name.Cut(1).Latin1().RStrip("\0"));
                    long e = b.Index([0], strtab + so);
                    nm = b.Cut(strtab + so, e).Latin1();
                } else nm = name.Latin1().RStrip("\0");
                var data = rptr != 0 && (flags & 0x80) == 0 ? b.Cut(rptr, rptr + rsz) : new Bytes(new byte[rsz]);
                Lst<(long, long, long)> rel = [];
                var (cnt, rp) = (nrel, relptr);
                if ((flags & 0x01000000) != 0 && nrel == 0xffff) {                                                  // IMAGE_SCN_LNK_NRELOC_OVFL
                    cnt = b.U32(relptr) - 1;
                    rp = relptr + 10;
                }
                foreach (var r in range(cnt)) rel.Add((b.U32(rp + r * 10), b.U32(rp + r * 10 + 4), b.U16(rp + r * 10 + 8)));
                secs.Add(new Sec(nm, data, sorted(rel), flags, k + 1));
                at += 40;
            }
        }

        /// <summary>(section, offset) of a function symbol</summary>
        // rccoff.py:75
        public (Sec, long)? func(string name) {
            var s = by_name.Get(name);
            if (s is null || s.sec <= 0) return null;
            return (secs[s.sec - 1], s.value);
        }

        /// <summary>bytes of a symbol defined in this object from its value to the end of its section, or None</summary>
        // rccoff.py:82
        public Bytes? data_of(Sym sym) {
            if (sym.sec <= 0) return null;
            return secs[sym.sec - 1].data.Cut(sym.value);
        }
    }
}
