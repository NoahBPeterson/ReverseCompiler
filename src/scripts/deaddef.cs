namespace scripts;

/// <summary>deaddef N SEED [first=first6] : register definitions of the game's code nobody reads (liveness over the whole function), by instruction and by what
/// follows.  The optimizer deletes dead values; one that is still there lost its reader behind it (copied endings, late flow changes).
/// A call counts as reading rcx rdx r8 r9 xmm0-3, a return rax xmm0 and the callee-saved registers, so only certain cases are counted</summary>
public static class deaddef {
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

    // deaddef.py:37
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
        const long REG = capstone.X86_OP_REG, IMM = capstone.X86_OP_IMM, MEM = capstone.X86_OP_MEM;
        var A = game.pick(int64(argv[0]), int64(argv[1]));
        var K = dict(argv.Cut(2).Where(a => a.Contains('=')).Select(a => { var p = a.SplitBy("=", 1); return (p[0], p[1]); }));
        var im = rcpe.image();
        var C = new Counter<(string, string)>(); Dict<(string, string), Lst<string>> EX = new(() => []); long nf = 0, nd = 0;
        foreach (var (va, z) in A) {
            var I = md.disasm(im.read(va, z), va);
            if (I.Count == 0 || I.Any(x => x.mnemonic == "jmp" && x.operands[0].type != IMM)) continue;
            nf += 1;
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
            bool hit = false;
            foreach (var (k, x) in enumerate(I)) {
                if (!PURE.Has(x.mnemonic) || x.operands.Count == 0 || x.operands[0].type != REG) continue;
                string? d = fam(x.operands[0].reg);
                var o = after(k);
                if (on(d) && !o.Has(d!) && S[k].Count > 0 && I[k].mnemonic is not ("add" or "sub" or "inc" or "dec" or "and" or "or" or "shl" or "shr" or "neg") && !S[k].Any(t => D[t].Has("rflags"))) {
                    var src = x.operands.Count > 1 ? x.operands[1] : null;
                    string kind = x.mnemonic + (src is not null && src.type == IMM ? " imm" : src is not null && src.type == MEM ? " mem" : " reg");
                    if (kind == "xor reg" && x.op_str.SplitBy(", ")[0] != x.op_str.SplitBy(", ")[1]) continue;
                    long j = k; string how = "end";
                    while (S[j].Count == 1) {                         // what comes first on the straight way
                        j = S[j][0];
                        if (D[j].Has(d!)) {
                            how = "written again";
                            break;
                        }
                        if (I[j].mnemonic.StartsWith("ret", StringComparison.Ordinal)) {
                            how = "return";
                            break;
                        }
                        if (j <= k) break;
                    }
                    C[(kind, how)] += 1;
                    EX[(kind, how)].Add(F("%#x", va));
                    hit = true;
                }
            }
            nd += hit ? 1 : 0;
        }
        print(F("%d functions, %d (%.1f %%) with a dead definition", nf, nd, nf == 0 ? throw new ZeroDivisionError("float division by zero") : 100.0 * nd / nf));
        var ok = new Dict<string, Val>();
        try { ok = new(Json.load(rcpath.in_project($"runs/low/{K.Get("first", "first6")}.json")).As<Lst<Val>>()!.Select(r => ((string)r[0], r[2]))); }
        catch (Exception) { }
        foreach (var (q, c) in C.MostCommon(24)) {
            var B = sorted(set(EX[q]));
            print(F("%5d %-14s %-14s functions %4d  in first6: exact %d, missed %d  %s",
                c, q.Item1, q.Item2, B.Count, B.Count(a => ok.Get(a, Val.None) == 0), B.Count(a => ok.Has(a) && ok[a] != 0), B.Where(rctruth.has_truth).ToLst().Cut(null, 5)));
        }
    }
}
