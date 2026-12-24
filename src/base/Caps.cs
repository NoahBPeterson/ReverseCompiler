// capstone 5.0 (x86) with the names of its Python binding.  The DLL is the one of the Python package or local/capstone.dll (rcpath.CAPSTONE).
using System.Runtime.InteropServices;

public sealed class CsError(string m) : PyError(m);

/// <summary>memory operand: register numbers (0 = none), scale, displacement</summary>
public readonly record struct CsMem(long segment, long @base, long index, long scale, long disp);
public sealed class CsOp { public long type, reg, imm, size, access; public CsMem mem; }

public sealed unsafe class CsInsn {
    public long id, address, size, rex; public Bytes bytes = Bytes.Empty; public string mnemonic = "", op_str = "";
    public Lst<CsOp> operands = []; public byte[] groups = [], prefix = new byte[4], opcode = new byte[4]; public ulong eflags;
    internal nint h;
    public bool group(long g) => Array.IndexOf(groups, (byte)g) >= 0;
    public string? reg_name(long r) => capstone.Name(h, r);
    /// <summary>(registers read, registers written), implicit ones too</summary>
    public (Lst<long>, Lst<long>) regs_access() => capstone.Access(h, bytes, address);
    public CsInsn() { }
}

public static unsafe class capstone {
    public const long X86_OP_REG = 1, X86_OP_IMM = 2, X86_OP_MEM = 3, X86_REG_RIP = 41, CS_GRP_JUMP = 1, CS_GRP_CALL = 2, CS_GRP_RET = 3;
    static readonly nint lib = NativeLibrary.Load(rcpath.CAPSTONE);
    static nint F(string n) => NativeLibrary.GetExport(lib, n);
    static readonly delegate* unmanaged[Cdecl]<int, int, nint*, int> open = (delegate* unmanaged[Cdecl]<int, int, nint*, int>)F("cs_open");
    static readonly delegate* unmanaged[Cdecl]<nint, int, nuint, int> option = (delegate* unmanaged[Cdecl]<nint, int, nuint, int>)F("cs_option");
    static readonly delegate* unmanaged[Cdecl]<nint, nint> malloc = (delegate* unmanaged[Cdecl]<nint, nint>)F("cs_malloc");
    static readonly delegate* unmanaged[Cdecl]<nint, byte**, nuint*, ulong*, byte*, byte> iter = (delegate* unmanaged[Cdecl]<nint, byte**, nuint*, ulong*, byte*, byte>)F("cs_disasm_iter");
    static readonly delegate* unmanaged[Cdecl]<nint, uint, byte*> regname = (delegate* unmanaged[Cdecl]<nint, uint, byte*>)F("cs_reg_name");
    static readonly delegate* unmanaged[Cdecl]<nint, byte*, ushort*, byte*, ushort*, byte*, int> access = (delegate* unmanaged[Cdecl]<nint, byte*, ushort*, byte*, ushort*, byte*, int>)F("cs_regs_access");
    static readonly Dictionary<(nint, long), string?> names = [];
    static readonly Dictionary<nint, nint> one = [];                                  // a record of its own per handle

    internal static nint Open(int bits) {
        nint h = 0; if (open(3, bits == 64 ? 8 : 4, &h) != 0) throw new CsError("cs_open failed");
        option(h, 2, 3); one[h] = malloc(h); return h;                                    // CS_OPT_DETAIL = CS_OPT_ON
    }
    internal static string? Name(nint h, long r) {
        if (names.TryGetValue((h, r), out string? s)) return s;
        return names[(h, r)] = Marshal.PtrToStringUTF8((nint)regname(h, (uint)r));
    }
    static readonly Dictionary<string, string> kept = [];                               // mnemonics: one text object each
    static CsInsn Take(nint h, byte* i) {
        byte* d = *(byte**)(i + 240), x = d + 96; int size = *(ushort*)(i + 16);
        string mn = Marshal.PtrToStringUTF8((nint)(i + 42))!; if (!kept.TryGetValue(mn, out string? k)) kept[mn] = k = mn;
        var r = new CsInsn { h = h, id = *(uint*)i, address = (long)*(ulong*)(i + 8), size = size, bytes = new Bytes(new ReadOnlySpan<byte>(i + 18, size)), mnemonic = k, op_str = Marshal.PtrToStringUTF8((nint)(i + 74))!, rex = x[8], eflags = *(ulong*)(x + 56) };
        r.groups = new ReadOnlySpan<byte>(d + 83, d[91]).ToArray();
        for (int n = 0; n < 4; n++) { r.prefix[n] = x[n]; r.opcode[n] = x[4 + n]; }
        for (int n = 0; n < x[64]; n++) {
            byte* o = x + 72 + 48 * n; var q = new CsOp { type = *(uint*)o, size = o[32], access = o[33] };
            if (q.type == X86_OP_REG) q.reg = *(uint*)(o + 8); else if (q.type == X86_OP_IMM) q.imm = *(long*)(o + 8);
            else if (q.type == X86_OP_MEM) q.mem = new(*(uint*)(o + 8), *(uint*)(o + 12), *(uint*)(o + 16), *(int*)(o + 20), *(long*)(o + 24));
            r.operands.Add(q);
        }
        return r;
    }
    /// <summary>all instructions until the first bytes that are none (or count of them)</summary>
    internal static Lst<CsInsn> Dis(nint h, ReadOnlySpan<byte> code, long addr, long count) {
        var L = new Lst<CsInsn>(); byte* rec = (byte*)one[h];
        fixed (byte* s = code) {
            byte* p = s; nuint n = (nuint)code.Length; ulong at = (ulong)addr;
            while (n > 0 && (count == 0 || L.Count < count) && iter(h, &p, &n, &at, rec) != 0) L.Add(Take(h, rec));
        }
        return L;
    }
    internal static (Lst<long>, Lst<long>) Access(nint h, Bytes b, long addr) {
        byte* rec = (byte*)one[h];
        fixed (byte* s = b.b) {
            byte* p = s; nuint n = (nuint)b.Count; ulong at = (ulong)addr; if (iter(h, &p, &n, &at, rec) == 0) throw new CsError("no instruction");
            ushort* r = stackalloc ushort[64], w = stackalloc ushort[64]; byte nr = 0, nw = 0;
            if (access(h, rec, r, &nr, w, &nw) != 0) throw new CsError("cs_regs_access failed");
            var R = new Lst<long>(); var W = new Lst<long>(); for (int i = 0; i < nr; i++) R.Add(r[i]); for (int i = 0; i < nw; i++) W.Add(w[i]); return (R, W);
        }
    }
}

/// <summary>capstone.Cs(CS_ARCH_X86, CS_MODE_64 or CS_MODE_32) with detail on</summary>
public sealed class Cs(int bits = 64) {
    readonly nint h = capstone.Open(bits);
    public Lst<CsInsn> disasm(ReadOnlySpan<byte> code, long addr, long count = 0) => capstone.Dis(h, code, addr, count);
    public Lst<CsInsn> disasm(Bytes code, long addr, long count = 0) => capstone.Dis(h, code, addr, count);
    public string? reg_name(long r) => capstone.Name(h, r);
}
