namespace scripts;

/// <summary>ddshow ADDR.. : the dead definitions of a function with the instructions around them (deaddef's liveness)</summary>
public static class ddshow {
    static readonly Cs md = new(64);
    /// <summary>name of a register or of a part of it -> the whole register</summary>
    static readonly Dict<string, string> FAM = families();
    static Dict<string, string> families() {
        var FAM = new Dict<string, string>();
        foreach (var r in new[] { "ax", "bx", "cx", "dx" }) foreach (var n in new[] { "r" + r, "e" + r, r, r.Cut(0, 1) + "l", r.Cut(0, 1) + "h" }) FAM[n] = "r" + r;
        foreach (var r in new[] { "si", "di", "bp", "sp" }) foreach (var n in new[] { "r" + r, "e" + r, r, r + "l" }) FAM[n] = "r" + r;
        foreach (var k in range(8, 16)) foreach (var n in new[] { $"r{k}", $"r{k}d", $"r{k}w", $"r{k}b" }) FAM[n] = $"r{k}";
        foreach (var k in range(16)) FAM[$"xmm{k}"] = $"xmm{k}";
        return FAM;
    }
    static readonly Dict<long, string?> NAME = new();
    static string? fam(long i) {
        if (!NAME.Has(i)) NAME[i] = md.reg_name(i) is string n ? FAM.Get(n) : null;
        return NAME[i];
    }
    static Set<string> fams(Lst<long> L) => new(L.Select(fam).Where(n => n is not null).Select(n => n!));

    static readonly Set<string> CALLR = ["rcx", "rdx", "r8", "r9", "xmm0", "xmm1", "xmm2", "xmm3", "rsp"];
    static readonly Set<string> CALLW = ["rax", "rcx", "rdx", "r8", "r9", "r10", "r11", "xmm0", "xmm1", "xmm2", "xmm3", "xmm4", "xmm5"];
    static readonly Set<string> RETR = ["rax", "xmm0", "rbx", "rsi", "rdi", "rbp", "rsp", "r12", "r13", "r14", "r15", .. range(6, 16).Select(k => $"xmm{k}")];
    static readonly Set<string> ALL = set(FAM.Values);
    static readonly Set<string> PURE = ["lea", "mov", "movzx", "movsx", "movsxd", "movaps", "movss", "movsd", "xor", "or", "add", "sub", "inc", "dec", "and", "movd", "movq", "shl", "shr", "neg", "xorps"];

    public static void main(Lst<string> argv) {
        const long REG = capstone.X86_OP_REG, IMM = capstone.X86_OP_IMM;
        var size = dict(game.functions().Where(f => 24 <= f.size && f.size <= 900));
        var im = rcpe.image();
        foreach (var (va, z) in argv.Select(a => (int64(a, 16), size[int64(a, 16)])).ToLst()) {
            var I = md.disasm(im.read(va, z), va);
            if (I.Count == 0 || I.Any(x => x.mnemonic == "jmp" && x.operands[0].type != IMM)) continue;
            Dict<long, long> at = new(enumerate(I).Select(q => (q.x.address, q.i)));
            Lst<Set<string>> U = [], D = []; Lst<Lst<long>> S = [];
            foreach (var (k, x) in enumerate(I)) {
                var (r_, w_) = x.regs_access();
                var (r, w) = (fams(r_), fams(w_));
                string m = x.mnemonic;
                Lst<long> nx = k + 1 < I.Count ? [k + 1] : [];
                if (m == "call") (r, w) = (r | CALLR, CALLW);
                else if (m.StartsWith("ret", StringComparison.Ordinal)) (r, w, nx) = (RETR, [], []);
                else if (m.At(0) == 'j') {
                    long? t = at.TryGet(x.operands[0].imm, out long t_) ? t_ : null;
                    if (t is null) r = r | RETR | CALLR;              // leaves the function
                    nx = (m == "jmp" ? [] : nx) + (t is long v ? new Lst<long> { v } : []);
                }
                else if (m is "xor" or "xorps" or "pxor" && x.operands.Count == 2 && x.op_str.SplitBy(", ")[0] == x.op_str.SplitBy(", ")[1]) r = [];
                else if (x.operands.Count > 0 && x.operands[0].type == REG && x.operands[0].size < 4 && m != "setcc") r = r | w;       // a part written: the rest lives on
                if (m.StartsWith("cmov", StringComparison.Ordinal)) r = r | w;
                U.Add(r);
                D.Add(w);
                S.Add(nx);
            }
            if (I[-1].mnemonic is not ("ret" or "jmp" or "int3") && S[-1].Count == 0) U[-1] = U[-1] | ALL;
            Lst<Set<string>> L = new(I.Select(_ => new Set<string>()));
            Set<string> after(long k) { Set<string> o = []; foreach (var t in S[k]) o.Update(L[t]); return o; }
            bool ch = true;
            while (ch) {
                ch = false;
                foreach (var k in range(I.Count - 1, -1, -1)) {
                    var n = U[k] | (after(k) - D[k]);
                    if (n != L[k]) {
                        L[k] = n;
                        ch = true;
                    }
                }
            }
            foreach (var (k, x) in enumerate(I)) {
                if (!PURE.Has(x.mnemonic) || x.operands.Count == 0 || x.operands[0].type != REG || x.mnemonic is "add" or "sub" or "inc" or "dec" or "and" or "or" or "shl" or "shr" or "neg") continue;
                string? d = fam(x.operands[0].reg);
                var o = after(k);
                if (on(d) && !o.Has(d!) && S[k].Count > 0 && !(x.mnemonic == "xor" && x.op_str.SplitBy(", ")[0] != x.op_str.SplitBy(", ")[1]))
                    print("==", hex(va), z, "|", " ; ".Join(range(max(0, k - 5), min(I.Count, k + 6)).Select(j => (j == k ? "** " : "") + I[j].mnemonic + " " +
                        I[j].op_str.Replace("dword ptr ", "d").Replace("qword ptr ", "q").Replace("xmmword ptr ", "x").Replace("byte ptr ", "b"))));
            }
        }
    }
}
