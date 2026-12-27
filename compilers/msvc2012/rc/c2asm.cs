/// <summary>c2asm: disassembly of one function of the compiler back end (c2.dll, 32-bit), call targets named.
///
/// The Ghidra text (c2read) loses return values that travel in eax through a tail of jumps; this shows them.
///
///   rc c2asm NAME [--from 0xVA] [--n 200] [--grep TEXT]</summary>
public static partial class c2asm {
    const string DOC = """
        c2asm: disassembly of one function of the compiler back end (c2.dll, 32-bit), call targets named.

        The Ghidra text (c2read) loses return values that travel in eax through a tail of jumps; this shows them.

          rc c2asm NAME [--from 0xVA] [--n 200] [--grep TEXT]

        """;
    public static readonly string DLL = rcpath.in_project("local/c2decomp/bin/c2.dll");

    static (Bytes b, long @base, Lst<(long, long, long)> secs)? _pe;

    // c2asm.py:22
    public static (Bytes b, long @base, Lst<(long, long, long)> secs) pe() {
        if (_pe is null) {
            var b = readBytes(DLL);
            long e = b.U32(0x3c);
            long nsec = b.U16(e + 6);
            long opt = b.U16(e + 20);
            long @base = b.U32(e + 24 + 28);
            Lst<(long, long, long)> secs = [];
            long o = e + 24 + opt;
            foreach (long i in range(nsec)) {
                var (vsz, va, rsz, raw) = (b.U32(o + 8), b.U32(o + 12), b.U32(o + 16), b.U32(o + 20));
                secs.Add((va, max(vsz, rsz), raw));
                o += 40;
            }
            _pe = (b, @base, secs);
        }
        return _pe.Value;
    }

    // c2asm.py:40
    public static Bytes read(long va, long n) {
        var (b, @base, secs) = pe();
        long rva = va - @base;
        foreach (var (sva, sz, raw) in secs)
            if (sva <= rva && rva < sva + sz) return b.Cut(raw + rva - sva, raw + rva - sva + n);
        return Bytes.Empty;
    }

    /// <summary>(rows of functions.tsv, {address: name})</summary>
    // c2asm.py:49
    public static (Lst<Lst<string>> rows, Dict<long, string> names) names() {
        var (_, rows, _) = c2read.load();
        Dict<long, string> @out = new();
        foreach (var r in rows)
            try {
                @out[int64(r[0], 16)] = r[2];
            } catch (Exception e) when (isValue(e)) {
            }
        return (rows, @out);
    }

    // c2asm.py:60
    public static (long va, long size, Lst<string> @out) disasm(string name, long? start = null, long count = 1000000000) {
        var (rows, nm) = names();
        var hits = c2read.find(rows, name);
        if (!on(hits)) throw new SystemExit(1, "no such function: " + name);
        long va = int64(hits[0][0], 16), size = int64(hits[0][1]);
        var md = new Cs(32);
        var code = read(va, size);
        Lst<string> @out = [];
        foreach (var ins in md.disasm(code, va)) {
            if (start is not null && ins.address < start) continue;
            string ops = ins.op_str;
            string note = "";
            if (ins.mnemonic is "call" or "jmp" && ops.StartsWith("0x")) {
                long t = int64(ops, 16);
                if (nm.Has(t)) note = "  ; " + nm[t];
                else if (!(va <= t && t < va + size)) note = "  ; (outside)";
            }
            @out.Add(F("%08x  %-7s %s%s", ins.address, ins.mnemonic, ops, note));
            if (@out.Count >= count) break;
        }
        return (va, size, @out);
    }

    // c2asm.py:86
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(1);
        }
        string name = argv[0];
        long? start = argv.Contains("--from") ? int64(argv[argv.Index("--from") + 1], 16) : null;
        long n = argv.Contains("--n") ? int64(argv[argv.Index("--n") + 1]) : 1000000000;
        string? g = argv.Contains("--grep") ? argv[argv.Index("--grep") + 1] : null;
        var (va, size, @out) = disasm(name, start, n);
        print(F("=== %08x %s size=%d", va, name, size));
        foreach (var l in @out)
            if (g is null || l.Contains(g)) print(l);
    }
}
