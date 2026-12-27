using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Decode raw x86-64 function bytes (via Capstone) into a post-Encode Mem tuple list,
/// verified by re-encoding with EncodeFunction.bytes and comparing byte-for-byte against c2.dll.</summary>
public static class DecodeBack {
    public const long at = EncodeFunction.at;
    public const bool only = true;
    public static IEnumerable<string> check(Mem a, Mem b) => EncodeFunction.check(a, b);

    public static void run(Mem m) {
        try {
            // Extract ONLY the raw bytes of the function (relocation holes -1 become 0), then wipe the list and rebuild purely from bytes.
            var orig = EncodeFunction.bytes(m);
            var raw = new byte[orig.Count];
            for (int i = 0; i < orig.Count; i++) raw[i] = orig[i] < 0 ? (byte)0 : (byte)orig[i];
            fromBytes(m, raw);
            EncodeFunction.keep(m);
            m.w32(m.tls + 0xdcb0, 0);
        } catch (Exception ex) {
            throw new InvalidOperationException(ex.Message + " @ " + string.Join(" <- ", (ex.StackTrace ?? "").Split('\n').Take(4).Select(s => s.Trim())));
        }
    }

    /// <summary>Rebuild m's tuple list purely from raw x86-64 bytes.</summary>
    public static void fromBytes(Mem m, byte[] raw) {
        long start = m.i32(m.u32(m.func) + 0x18);
        var entry = m.list().First(t => t.kind == 0x17);
        var end = m.list().Last(t => t.kind == 0x18);
        for (var t = entry.next; !t.no && t != end;) {
            var nx = t.next;
            t.remove();
            t = nx;
        }
        if (raw.Length == 0) return;

        var insns = new List<rcfn.Ins>();
        var rawInsns = new List<CsInsn>();
        long idx = 0;
        foreach (var ci in rcfn.MD.disasm(new Bytes(raw), 0)) {
            rawInsns.Add(ci);
            insns.Add(rcfn._ins(ci, idx++));
        }

        // Build physical register lookup from c2.dll's own table at TLS+0x113f4
        var gpr64 = new Dictionary<long, Sy>();
        var xmm128 = new Dictionary<long, Sy>();
        long regBase = m.T(0x113f4);
        for (long id = 1; id < 0x16c; id++) {
            var r = m.sy(regBase + 100 * id);
            long num = m.u32(r.p + 0x2c);
            if (id is >= 1 and <= 0x10 && r.@base == r) gpr64[num] = r;
            else if (id is >= 0x90 and <= 0x9f) xmm128[num] = r;
        }
        var gprByNum = new Dictionary<(long num, long size, bool hi), Sy>();
        foreach (var (num, r64) in gpr64) {
            gprByNum[(num, 8, false)] = r64;
            foreach (long sz in new[] { 4L, 2L, 1L }) {
                for (var s = r64.@base; !s.no; s = s.part) {
                    if (s.size == sz * 8 && s.off == 0) gprByNum.TryAdd((num, sz, false), s);
                    if (sz == 1 && s.size == 8 && s.off == 8) gprByNum.TryAdd((num, 1, true), s);
                }
            }
        }
        var xmmByNum = new Dictionary<(long num, long size), Sy>();
        foreach (var (num, rx) in xmm128) {
            xmmByNum[(num, 16)] = rx;
            xmmByNum[(num, 8)] = Write.part(rx, 64, 0);
            xmmByNum[(num, 4)] = Write.part(rx, 32, 0);
        }

        // Collect internal jump targets (offsets within [0, raw.Length])
        var labels = new Dictionary<long, Tu>();
        Tu getLabel(long off) {
            if (labels.TryGetValue(off, out var l)) return l;
            long sym = m.alloc(0x70);
            m.w8(sym + 0x34, 3);
            m.w8(sym + 0x35, 0x20);
            m.w32(sym + 0x18, start + off);
            l = m.make(0x1a, 0x590, 0);
            m.w32(l.p + 0x2c, sym);
            m.w32(sym + 0x37, l.p);
            labels[off] = l;
            return l;
        }
        long emptyStr = m.alloc(8);
        long extSym = m.alloc(0x60);
        m.w8(extSym + 0x34, 4);
        m.w32(extSym + 4, emptyStr);
        var relocSy = m.temp(intType(4));
        m.w32(relocSy.p + 4, 0);

        foreach (var ins in insns) {
            if (isBranch(ins.mn) && ins.ops.Count == 1 && ins.ops[0].k == "i") {
                long tgt = ins.ops[0].val;
                if (tgt >= 0 && tgt <= raw.Length) getLabel(tgt);
            }
        }

        for (int ii = 0; ii < insns.Count; ii++) {
            var ins = insns[ii];
            var ci = rawInsns[ii];
            if (labels.TryGetValue(ins.addr, out var lbl)) lbl.before(end);
            var tu = buildTuple(m, ins, ci, raw.Length, getLabel, extSym, relocSy, gprByNum, xmmByNum);
            if (!tu.no) {
                tu.bd |= 1;
                tu.before(end);
                try { _ = new Encode(m, tu); }
                catch (Exception ex) { throw new InvalidOperationException($"Encode failed for '{ins.text}' (op=0x{tu.op:x}): {ex.Message}"); }
            }
        }
        if (labels.TryGetValue(raw.Length, out var endLbl)) endLbl.before(end);
    }

    static bool isBranch(string mn) => mn == "jmp" || jccCode(mn) >= 0;

    static int jccCode(string mn) => mn switch {
        "jo" => 0, "jno" => 1,
        "jb" or "jc" or "jnae" => 2, "jae" or "jnb" or "jnc" => 3,
        "je" or "jz" => 4, "jne" or "jnz" => 5,
        "jbe" or "jna" => 6, "ja" or "jnbe" => 7,
        "js" => 8, "jns" => 9,
        "jp" or "jpe" => 10, "jnp" or "jpo" => 11,
        "jl" or "jnge" => 12, "jge" or "jnl" => 13,
        "jle" or "jng" => 14, "jg" or "jnle" => 15,
        _ => -1,
    };

    static int gprIndex(string name) => name switch {
        "rax" => 0, "rcx" => 1, "rdx" => 2, "rbx" => 3,
        "rsp" => 4, "rbp" => 5, "rsi" => 6, "rdi" => 7,
        "r8" => 8, "r9" => 9, "r10" => 10, "r11" => 11,
        "r12" => 12, "r13" => 13, "r14" => 14, "r15" => 15,
        _ => -1,
    };

    static long intType(long bytes) => 0x1000 | bytes;
    static long fltType(long bytes) => bytes == 16 ? 0xc010 : 0x5000 | bytes;

    static Tu makeReg(Mem m, Sy r, long type) {
        var o = m.reg(type, r);
        o.phys = r;
        return o;
    }

    static Tu makeOp(
        Mem m, rcfn.Op op, long defaultType, bool isXmmOp,
        Dictionary<(long num, long size, bool hi), Sy> gprByNum,
        Dictionary<(long num, long size), Sy> xmmByNum
    ) {
        long sz = op.w / 8;
        if (op.k == "r") {
            if (op.reg!.StartsWith("xmm")) {
                long xn = long.Parse(op.reg[3..]);
                long xsz = isXmmOp ? (defaultType & 0xfff) : 16;
                if (xsz is not (4 or 8 or 16)) xsz = 16;
                var r = xmmByNum.GetValueOrDefault((xn, xsz), xmmByNum[(xn, 16)]);
                return makeReg(m, r, xsz == 16 ? 0xc010 : fltType(xsz));
            }
            long gn = gprIndex(op.reg!);
            var gr = gprByNum[(gn, sz, op.hi)];
            return makeReg(m, gr, intType(sz));
        }
        if (op.k == "i") {
            long t = sz > 0 ? intType(sz) : defaultType;
            return m.num(t, op.val);
        }
        long mtype = sz > 0 ? (isXmmOp && sz is 4 or 8 or 16 ? fltType(sz) : intType(sz)) : defaultType;
        if (op.@base == "rip") {
            var ea = m.make(6, 0x4fd, mtype);
            ea.disp = op.disp;
            return ea;
        }
        bool hasBase = !string.IsNullOrEmpty(op.@base);
        bool hasIndex = !string.IsNullOrEmpty(op.index);
        long eaOp = hasBase && hasIndex ? 0x4ff : hasBase ? 0x4fe : hasIndex ? 0x501 : 0x504;
        var mem = m.make(6, eaOp, mtype);
        if (hasBase) {
            var br = gprByNum[(gprIndex(op.@base!), 8, false)];
            var bTu = makeReg(m, br, intType(8)); bTu.fl |= 0x80;
            mem.@base = bTu;
        }
        if (hasIndex) {
            var ir = gprByNum[(gprIndex(op.index!), 8, false)];
            var iTu = makeReg(m, ir, intType(8)); iTu.fl |= 0x80;
            mem.index = iTu;
            long sc = op.scale switch { 2 => 1, 4 => 2, 8 => 3, _ => 0 };
            mem.fl = (mem.fl & ~0xfL) | sc;
        }
        mem.disp = op.disp;
        if (!string.IsNullOrEmpty(op.seg)) {
            long segPart = op.seg switch { "fs" => 5, "gs" => 6, _ => 0 };
            if (segPart != 0) mem.fl |= segPart << 10;
        }
        return mem;
    }

    static Tu buildTuple(
        Mem m, rcfn.Ins ins, CsInsn ci, int codeLen,
        Func<long, Tu> getLabel, long extSym, Sy relocSy,
        Dictionary<(long num, long size, bool hi), Sy> gprByNum,
        Dictionary<(long num, long size), Sy> xmmByNum
    ) {
        Tu extRef() { var r = m.make(4, 0x502, 0); m.w32(r.p + 0x24, extSym); return r; }
        string mn = ins.mn;
        if (mn == "nop") {
            var p = m.make(0xc, Emit.PAD, m.glob(0x103e7350));
            m.w8(p.p + 0x24, ins.size);
            return p;
        }
        if (mn == "int3") {
            var p = m.make(0xc, 0x0fa, m.glob(0x103fa814));
            p.append(m.num(m.glob(0x103fa80c), 3));
            return p;
        }
        if (mn == "ret") {
            bool repRet = ci.mnemonic.StartsWith("rep");
            var r = m.make(0xf, repRet ? 0x213 : 0x212, 0);
            long imm = ins.ops.Count > 0 && ins.ops[0].k == "i" ? ins.ops[0].val : 0;
            r.append(m.num(intType(4), imm));
            return r;
        }
        int cc = jccCode(mn);
        if (cc >= 0 && ins.ops.Count == 1 && ins.ops[0].k == "i") {
            bool isShort = ins.size == 2;
            var j = m.make(0x11, isShort ? Emit.SHORT_JCC : Emit.JCC, 0);
            m.w8(j.p + 0xf, (m.u8(j.p + 0xf) & 0xe0) | (uint)cc);
            long tgt = ins.ops[0].val;
            if (tgt >= 0 && tgt <= codeLen) {
                var lbl = getLabel(tgt);
                var refOp = m.make(4, 0x506, 0);
                m.w32(refOp.p + 0x24, m.u32(lbl.p + 0x2c));
                j.append(refOp);
            } else {
                j.append(extRef());
            }
            return j;
        }
        if (mn == "jmp" && ins.ops.Count == 1) {
            if (ins.ops[0].k == "i") {
                bool isShort = ins.size == 2;
                var j = m.make(0x11, isShort ? Emit.SHORT_JMP : Emit.JMP, 0);
                long tgt = ins.ops[0].val;
                if (tgt >= 0 && tgt <= codeLen) {
                    var lbl = getLabel(tgt);
                    var refOp = m.make(4, 0x506, 0);
                    m.w32(refOp.p + 0x24, m.u32(lbl.p + 0x2c));
                    j.append(refOp);
                } else {
                    j.append(extRef());
                }
                return j;
            }
            bool rexJmp = ins.rexw;
            var ji = m.make(0x11, rexJmp ? 0x104 : 0x103, 0);
            ji.append(makeOp(m, ins.ops[0], intType(8), false, gprByNum, xmmByNum));
            return ji;
        }
        if (mn == "call" && ins.ops.Count == 1) {
            var c = m.make(0xe, 0x018, 0);
            if (ins.ops[0].k == "i") {
                c.append(extRef());
            } else {
                c.append(makeOp(m, ins.ops[0], intType(8), false, gprByNum, xmmByNum));
            }
            return c;
        }

        if (mn == "imul" && ins.ops.Count == 3) {
            bool same = ins.ops[0].k == "r" && ins.ops[1].k == "r" && ins.ops[0].reg == ins.ops[1].reg && ins.ops[0].w == ins.ops[1].w;
            long imulOp = same ? 0x0f5 : 0x0f6;
            bool imHasDst = (m.glob(0x10009fd8 + 8 * imulOp) & 0x800) != 0;
            long imulType = inferType(ins, false);
            var im = m.make(0xc, imulOp, imulType);
            var o0 = makeOp(m, ins.ops[0], imulType, false, gprByNum, xmmByNum);
            if (imHasDst) im.dst = o0; else im.append(o0);
            if (!same) im.append(makeOp(m, ins.ops[1], imulType, false, gprByNum, xmmByNum));
            im.append(makeOp(m, ins.ops[2], imulType, false, gprByNum, xmmByNum));
            return im;
        }

        var (op, isXmm, typeOverride) = mapOpcode(ins);
        if (op == 0) {
            var found = searchOpcode(m, ins, gprByNum, xmmByNum);
            if (!found.no) return found;
            throw new NotSupportedException($"DecodeBack: unmapped mnemonic '{ci.mnemonic}' ({ins.text})");
        }

        long low = m.glob(0x10009fd8 + 8 * op);
        bool hasDst = (low & 0x800) != 0;
        long tType = typeOverride != 0 ? typeOverride : inferType(ins, isXmm);
        var x = m.make(0xc, op, tType);

        if (op == 0x114 && ins.ops.Count == 2) {
            x.dst = makeOp(m, ins.ops[0], tType, false, gprByNum, xmmByNum);
            var ea = makeOp(m, ins.ops[1], tType, false, gprByNum, xmmByNum);
            m.w8(ea.p + 0xc, 5);
            x.append(ea);
            return x;
        }

        if (op is 0x1fd or 0x1d4 && ins.ops.Count == 1) {
            var o0 = makeOp(m, ins.ops[0], intType(8), false, gprByNum, xmmByNum);
            if (hasDst) x.dst = o0; else x.append(o0);
            return x;
        }

        if (op is 0x15b or 0x15c or 0x15d or 0x160 or 0x162 && ins.ops.Count == 2) {
            long dsz = ins.ops[0].w / 8;
            long ssz = ins.ops[1].w / 8;
            x.type = intType(dsz);
            x.dst = makeOp(m, ins.ops[0], intType(dsz), false, gprByNum, xmmByNum);
            x.append(makeOp(m, ins.ops[1], intType(ssz), false, gprByNum, xmmByNum));
            return x;
        }

        if (op is 0x288 or 0x28a or 0x21a && ins.ops.Count == 2) {
            var o0 = makeOp(m, ins.ops[0], tType, false, gprByNum, xmmByNum);
            var o1 = makeOp(m, ins.ops[1], intType(1), false, gprByNum, xmmByNum);
            if (hasDst) { x.dst = o0; x.append(o1); } else { x.append(o0); x.append(o1); }
            return x;
        }

        if (op == 0x2a4 && ins.ops.Count == 2 && ins.ops[0].k == "r" && ins.ops[1].k == "r") {
            x.append(makeOp(m, ins.ops[1], tType, false, gprByNum, xmmByNum));
            x.append(makeOp(m, ins.ops[0], tType, false, gprByNum, xmmByNum));
            return x;
        }

        Tu? memOp = null;
        for (int i = 0; i < ins.ops.Count; i++) {
            var o = makeOp(m, ins.ops[i], tType, isXmm, gprByNum, xmmByNum);
            if (o.kind == 6 && o.op is 0x4fe or 0x4ff && o.disp == 0) memOp = o;
            if (i == 0 && hasDst) x.dst = o;
            else x.append(o);
        }
        if (memOp is { } mo && Encode.size(m, x) + 4 == ins.size) mo.msym = relocSy;
        return x;
    }

    static long inferType(rcfn.Ins ins, bool isXmm) {
        if (ins.ops.Count == 0) return intType(4);
        long sz = ins.ops[0].w / 8;
        if (sz == 0 && ins.ops.Count > 1) sz = ins.ops[1].w / 8;
        if (sz == 0) sz = 4;
        return isXmm ? fltType(sz) : intType(sz);
    }

    static Tu searchOpcode(
        Mem m, rcfn.Ins ins,
        Dictionary<(long num, long size, bool hi), Sy> gprByNum,
        Dictionary<(long num, long size), Sy> xmmByNum
    ) {
        var raw = ins.raw;
        var rawSet = new HashSet<int>();
        for (int i = 0; i < raw.Count; i++) rawSet.Add((int)raw[i]);
        bool hasXmm = ins.ops.Any(o => o.k == "r" && o.reg!.StartsWith("xmm"));
        long[] candTypes = hasXmm ? [0xc010, fltType(4), fltType(8), inferType(ins, false)] : [inferType(ins, false)];
        for (long op = 1; op < 0x4f5; op++) {
            int b0 = (int)m.u8(m.at(0x10010810 + 6 * op));
            if (!rawSet.Contains(b0)) continue;
            long cnt = unchecked((sbyte)m.u8(m.at(0x1000db60 + op)));
            if (cnt != ins.ops.Count) continue;
            long low = m.glob(0x10009fd8 + 8 * op);
            bool hasDst = (low & 0x800) != 0;
            foreach (long tt in candTypes) {
                var mark = m.mark();
                try {
                    var x = m.make(0xc, op, tt);
                    x.bd |= 1;
                    for (int i = 0; i < ins.ops.Count; i++) {
                        var o = makeOp(m, ins.ops[i], tt, hasXmm, gprByNum, xmmByNum);
                        if (i == 0 && hasDst) x.dst = o;
                        else x.append(o);
                    }
                    var code = new Encode(m, x).code;
                    if (code.Count == raw.Count && Enumerable.Range(0, raw.Count).All(k => code[k] < 0 || code[k] == raw[k])) return x;
                } catch { }
                m.reset(mark);
            }
        }
        return m.tu(0);
    }

    static (long op, bool isXmm, long typeOverride) mapOpcode(rcfn.Ins ins) {
        string mn = ins.mn;
        if (ins.@lock) {
            return mn switch {
                "cmpxchg" => (0x121, false, 0),
                "inc" => (0x123, false, 0),
                "dec" => (0x124, false, 0),
                "xadd" => (0x126, false, 0),
                "add" => (0x11d, false, 0),
                "and" => (0x11e, false, 0),
                "or" => (0x125, false, 0),
                "sub" => (0x127, false, 0),
                "xor" => (0x128, false, 0),
                "bts" => (0x120, false, 0),
                "btr" => (0x11f, false, 0),
                "btc" => (0x11c, false, 0),
                _ => (0, false, 0),
            };
        }
        return mn switch {
            "mov" or "movabs" => (0x13b, false, 0),
            "lea" => (0x114, false, 0),
            "push" => (0x1fd, false, intType(8)),
            "pop" => (0x1d4, false, intType(8)),
            "add" => (0x003, false, 0),
            "sub" => (0x29e, false, 0),
            "and" => (0x00a, false, 0),
            "or" => (0x16d, false, 0),
            "xor" => (0x2b5, false, 0),
            "cmp" => (0x032, false, 0),
            "test" => (0x2a4, false, 0),
            "inc" => (0x0f7, false, 0),
            "dec" => (0x075, false, 0),
            "neg" => (0x169, false, 0),
            "not" => (0x16c, false, 0),
            "shl" or "sal" => (0x288, false, 0),
            "shr" => (0x28a, false, 0),
            "sar" => (0x21a, false, 0),
            "rol" => (0x215, false, 0),
            "ror" => (0x216, false, 0),
            "imul" => (ins.ops.Count == 1 ? 0x0f4 : 0x0f5, false, 0),
            "mul" => (0x163, false, 0),
            "idiv" => (0x0f2, false, 0),
            "div" => (0x076, false, 0),
            "cdq" => (0x01a, false, intType(4)),
            "cqo" => (0x01a, false, intType(8)),
            "cdqe" => (0x01b, false, intType(8)),
            "cwde" => (0x071, false, intType(4)),
            "movzx" => (ins.ops.Count > 1 && ins.ops[1].w == 16 ? 0x162 : 0x160, false, 0),
            "movsx" => (ins.ops.Count > 1 && ins.ops[1].w == 16 ? 0x15d : 0x15b, false, 0),
            "movsxd" => (0x15c, false, 0),
            "bt" => (0x012, false, 0),
            "btc" => (0x013, false, 0),
            "btr" => (0x014, false, 0),
            "bts" => (0x015, false, 0),
            "xchg" => (0x2b3, false, 0),
            "sbb" => (0x21b, false, 0),
            "adc" => (0x002, false, 0),
            "mfence" => (0x135, false, 0),
            "rdtsc" => (0x207, false, 0),
            "prefetchnta" => (0x1d8, false, 0),
            "prefetchw" => (0x1dc, false, 0),
            "seto" => (0x276, false, intType(1)), "setno" => (0x277, false, intType(1)),
            "setb" or "setc" or "setnae" => (0x278, false, intType(1)), "setae" or "setnb" or "setnc" => (0x279, false, intType(1)),
            "sete" or "setz" => (0x27a, false, intType(1)), "setne" or "setnz" => (0x27b, false, intType(1)),
            "setbe" or "setna" => (0x27c, false, intType(1)), "seta" or "setnbe" => (0x27d, false, intType(1)),
            "sets" => (0x27e, false, intType(1)), "setns" => (0x27f, false, intType(1)),
            "setp" or "setpe" => (0x280, false, intType(1)), "setnp" or "setpo" => (0x281, false, intType(1)),
            "setl" or "setnge" => (0x282, false, intType(1)), "setge" or "setnl" => (0x283, false, intType(1)),
            "setle" or "setng" => (0x284, false, intType(1)), "setg" or "setnle" => (0x285, false, intType(1)),
            "cmovo" => (0x022, false, 0), "cmovno" => (0x023, false, 0),
            "cmovb" or "cmovc" or "cmovnae" => (0x024, false, 0), "cmovae" or "cmovnb" or "cmovnc" => (0x025, false, 0),
            "cmove" or "cmovz" => (0x026, false, 0), "cmovne" or "cmovnz" => (0x027, false, 0),
            "cmovbe" or "cmovna" => (0x028, false, 0), "cmova" or "cmovnbe" => (0x029, false, 0),
            "cmovs" => (0x02a, false, 0), "cmovns" => (0x02b, false, 0),
            "cmovp" or "cmovpe" => (0x02c, false, 0), "cmovnp" or "cmovpo" => (0x02d, false, 0),
            "cmovl" or "cmovnge" => (0x02e, false, 0), "cmovge" or "cmovnl" => (0x02f, false, 0),
            "cmovle" or "cmovng" => (0x030, false, 0), "cmovg" or "cmovnle" => (0x031, false, 0),
            "movss" => (0x159, true, fltType(4)),
            "movsd" => (0x154, true, fltType(8)),
            "movaps" => (0x13d, true, 0xc010),
            "movups" => (0x15f, true, 0xc010),
            "movdqa" => (0x142, true, 0xc010),
            "movdqu" => (0x143, true, 0xc010),
            "movd" => (0x13e, true, intType(4)),
            "movq" => (0x151, true, intType(8)),
            "movhlps" => (0x144, true, 0xc010),
            "movlhps" => (0x147, true, 0xc010),
            "movmskps" => (0x14b, true, intType(4)),
            "addss" => (0x007, true, fltType(4)),
            "addsd" => (0x006, true, fltType(8)),
            "addps" => (0x005, true, 0xc010),
            "subss" => (0x2a2, true, fltType(4)),
            "subsd" => (0x2a1, true, fltType(8)),
            "subps" => (0x2a0, true, 0xc010),
            "mulss" => (0x167, true, fltType(4)),
            "mulsd" => (0x166, true, fltType(8)),
            "mulps" => (0x165, true, 0xc010),
            "divss" => (0x07a, true, fltType(4)),
            "divsd" => (0x079, true, fltType(8)),
            "divps" => (0x078, true, 0xc010),
            "xorps" => (0x2b7, true, 0xc010),
            "xorpd" => (0x2b6, true, 0xc010),
            "pxor" => (0x1ff, true, 0xc010),
            "andps" => (0x00e, true, 0xc010),
            "andnps" => (0x00c, true, 0xc010),
            "orps" => (0x16f, true, 0xc010),
            "comiss" => (0x058, true, fltType(4)),
            "comisd" => (0x057, true, fltType(8)),
            "ucomiss" => (0x2a6, true, fltType(4)),
            "ucomisd" => (0x2a5, true, fltType(8)),
            "cvtsi2ss" => (0x067, true, fltType(4)),
            "cvtsi2sd" => (0x066, true, fltType(8)),
            "cvttss2si" => (0x06f, true, intType(ins.ops[0].w / 8)),
            "cvttsd2si" => (0x06e, true, intType(ins.ops[0].w / 8)),
            "cvtss2sd" => (0x06a, true, fltType(8)),
            "cvtsd2ss" => (0x065, true, fltType(4)),
            "cvtps2pd" => (0x062, true, 0xc010),
            "cvtdq2ps" => (0x05b, true, 0xc010),
            "cvttps2dq" => (0x06c, true, 0xc010),
            "shufps" => (0x28d, true, 0xc010),
            "pshufd" => (0x1de, true, 0xc010),
            "minss" => (0x139, true, fltType(4)),
            "minps" => (0x137, true, 0xc010),
            "maxss" => (0x134, true, fltType(4)),
            "maxps" => (0x132, true, 0xc010),
            "sqrtss" => (0x297, true, fltType(4)),
            "sqrtps" => (0x295, true, 0xc010),
            "rsqrtps" => (0x218, true, 0xc010),
            "rcpps" => (0x201, true, 0xc010),
            "unpcklps" => (0x2ab, true, 0xc010),
            "unpckhps" => (0x2a9, true, 0xc010),
            "cmpeqps" => (0x034, true, 0xc010),
            "cmpltps" => (0x03c, true, 0xc010),
            "cmpleps" => (0x038, true, 0xc010),
            "pcmpeqd" => (0x1ad, true, 0xc010),
            "pinsrw" => (0x1c8, true, 0xc010),
            "pslld" => (0x1e2, true, 0xc010),
            "pslldq" => (0x1e3, true, 0xc010),
            "psrld" => (0x1e8, true, 0xc010),
            "psrldq" => (0x1e9, true, 0xc010),
            "punpckhbw" => (0x1f5, true, 0xc010),
            "punpckhdq" => (0x1f6, true, 0xc010),
            "punpckhqdq" => (0x1f7, true, 0xc010),
            "punpckhwd" => (0x1f8, true, 0xc010),
            "punpcklbw" => (0x1f9, true, 0xc010),
            "punpckldq" => (0x1fa, true, 0xc010),
            "punpcklqdq" => (0x1fb, true, 0xc010),
            "punpcklwd" => (0x1fc, true, 0xc010),
            _ => (0, false, 0),
        };
    }
}
