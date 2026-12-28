using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Bridge from a model Mem tuple list (e.g. output of GlobalOptimizeBack) to rcil.Fun -> rcil2c C++ source text.</summary>
public static class BackToC {
    public const long at = GlobalOptimizeBack.at;
    public const string until = GlobalOptimizeBack.until;
    public const bool chain = true;
    public const bool only = true;
    [ThreadStatic] static string? lastCpp;
    [ThreadStatic] static string? lastErr;

    public static IEnumerable<string> check(Mem a, Mem b) {
        if (lastErr is { } err) yield return err;
        else if (string.IsNullOrEmpty(lastCpp)) yield return "empty C++ output";
    }

    public static void run(Mem m) {
        lastCpp = null;
        lastErr = null;
        GlobalOptimize.run(m);
        GlobalOptimizeBack.back(m);
        try {
            lastCpp = emit(m);
        } catch (Exception ex) {
            lastErr = $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    /// <summary>Emit compilable C++ text from a pre-GlobalOptimize Mem tuple list via rcil2c.Printer.</summary>
    public static string emit(Mem m, string? funcName = null) {
        var F = toFun(m, funcName);
        return new rcil2c.Printer(F).text();
    }

    /// <summary>Convert a Mem tuple list into an rcil.Fun record compatible with rcil2c.Printer.</summary>
    public static rcil.Fun toFun(Mem m, string? funcName = null) {
        long f = m.func;
        string nm = funcName ?? safeCstr(m, m.u32(m.u32(f) + 4), 400);
        if (string.IsNullOrEmpty(nm)) nm = "rt_fn";

        long pb = m.T(0x113f4);
        var syms = new Dict<long, rcil.Sym>();
        var labels = new Dict<long, long>();
        var rows = new Lst<rcil.Row>();
        var formals = new Lst<rcil.Leaf>();
        var need = new HashSet<long>();

        // First pass: collect labels and build rows
        long idx = 0;
        var tupleList = m.list().ToList();
        foreach (var t in tupleList) {
            if (t.kind == 0x1a) {
                long n = new HashSet<long>(labels.Values).Count + 1;
                labels[t.p] = n;
                long lrec = m.u32(t.p + 0x2c);
                if (lrec != 0) labels[lrec] = n;
            }
        }

        rcil.Leaf readLeaf(Tu o) {
            long p = o.p;
            long ty = o.type;
            long kind = o.kind;
            long lcls = ty >> 12 & 0x1f, lsize = ty & 0xfff;
            if (lcls == 0 && lsize == 0 && kind is 1 or 2 or 3 or 5 or 6 or 7) { lcls = 2; lsize = 8; }
            else if (lcls == 3) lcls = 2;
            var lf = new rcil.Leaf {
                p = p,
                k = kind,
                next = o.next.p,
                size = lsize,
                cls = lcls,
                def = m.u32(p + 0x18),
                lfl = m.u32(p + 0x1c),
                hex = readHex(m, p, 0x40),
            };
            if (kind == 1) {
                lf.sym = m.u32(p + 0x24);
                long ph = m.u32(p + 0x28);
                if (ph != 0) {
                    try { lf.phys = m.u32(ph + 0x20); } catch { }
                }
                if (lf.sym is long sp && sp != 0) need.Add(sp);
            } else if (kind is 2 or 3) {
                lf.sym = m.u32(p + 0x24);
                if (lf.sym is long sp && sp != 0) need.Add(sp);
            } else if (kind == 4) {
                long to = m.u32(p + 0x24);
                lf.target = to;
                if (labels.TryGet(to, out long l)) lf.label = l;
                else if (to != 0) {
                    string cn = safeCstr(m, m.u32(to + 4), 400);
                    lf.callee = !string.IsNullOrEmpty(cn) && cn.All(ch => ch > 32 && ch < 127) ? cn : "?" + to.ToString("x");
                    try {
                        long vow = m.u32(to + 0x20) & 0xc000000;
                        if (vow != 0) lf.vow = vow;
                    } catch { }
                }
            } else if (kind is 5 or 6) {
                lf.disp = m.i32(p + 0x38);
                lf.scale = m.u32(p + 0x1c) & 0xf;
                lf.msym = m.u32(p + 0x2c);
                lf.@base = m.u32(p + 0x30);
                lf.index = m.u32(p + 0x34);
                if (kind == 6) lf.al = m.u32(p + 0x28);
                if (lf.msym is long ms && ms != 0) need.Add(ms);
            } else if (kind == 7) {
                lf.val = m.i64(p + 0x28);
            } else if (kind == 8) {
                lf.fbytes = readHex(m, p + 0x24, 0x10);
            } else if (kind == 0xb) {
                lf.val = m.u32(p + 0x24);
            }
            return lf;
        }

        Lst<rcil.Leaf> readLeaves(Tu first) {
            var list = new Lst<rcil.Leaf>();
            int guard = 0;
            for (var o = first; !o.no && guard < 200; o = o.next, guard++) list.Add(readLeaf(o));
            return list;
        }

        foreach (var t in tupleList) {
            idx++;
            long p = t.p;
            long fl = m.u8(p + 0xd);
            var r = new rcil.Row {
                i = idx,
                p = p,
                kind = t.kind,
                fl = fl,
                op = t.op,
                line = t.line,
                ty = t.type,
                cc = m.u8(p + 0xf),
                e = m.u8(p + 0xe),
                sz = m.u32(p + 0x24),
                hex = readHex(m, p, 0x40),
            };
            if ((fl & 1) != 0) {
                r.src = readLeaves(t.src);
                r.dst = readLeaves(t.dst);
            } else if (t.kind == 0x1a) {
                r.label = m.u32(p + 0x28);
                long lrec = m.u32(p + 0x2c);
                if (lrec != 0) r.lrec = readHex(m, lrec, 0x60);
            }
            if (t.kind == 0x17 && formals.Count == 0) {
                long fp = m.u32(p + 0x2c);
                if (fp != 0) formals = readLeaves(m.tu(fp));
            }
            if ((fl & 1) != 0) {
                if (t.kind == 0x12) {
                    r.intr = m.u32(p + 0x48);
                } else if (t.kind == 0x13) {
                    long d = m.u32(p + 0x3c);
                    r.@default = labels.TryGet(d, out long dl) ? dl : null;
                    r.table = m.u8(p + 0x50) & 1;
                    long q = m.u32(p + 0x40);
                    var cs = new Lst<(Int, Int, long?)>();
                    while (q != 0 && cs.Count < 4000) {
                        long tg = m.u32(q + 0x18);
                        cs.Add((m.i32(q + 0x10), m.i32(q + 0x14), labels.TryGet(tg, out long cl) ? cl : null));
                        q = m.u32(q + 4);
                    }
                    r.cases = cs;
                }
            }
            rows.Add(r);
        }

        rcil.Sym readSym(long s) {
            bool phys = pb != 0 && pb <= s && s < pb + 0x16c * 100;
            long type = m.u32(s);
            long fe = m.u32(s + 4);
            long kind = m.u8(s + 8);
            long scls = type >> 12 & 0x1f, stsize = type & 0xfff;
            if (scls == 0 && stsize == 0) { scls = 2; stsize = 8; }
            else if (scls == 3) scls = 2;
            var d = new rcil.Sym {
                p = s,
                id = m.u32(s + 0x20),
                type = type,
                fl = m.u32(s + 8),
                @base = m.u32(s + 0xc),
                size = m.u32(s + 0x24),
                off = m.u32(s + 0x28),
                lt = m.u32(s + 0x38),
                phys = phys ? 1 : 0,
                hex = readHex(m, s, 0x64),
                kind = kind,
                f9 = m.u8(s + 9),
                f31 = m.u8(s + 0x31),
                deflink = m.u32(s + 0x18),
                cls = scls,
                tsize = stsize,
            };
            if (fe != 0 && !phys) {
                string sn = safeCstr(m, m.u32(fe + 4), 120);
                if (!string.IsNullOrEmpty(sn) && sn.All(ch => ch > 32 && ch < 127)) d.name = sn;
                if (kind is 3 or 4 or 5) {
                    try { if ((m.u8(fe + 0x3f) & 1) != 0) d.vow = 1; } catch { }
                }
            }
            return d;
        }

        foreach (long s in need.OrderBy(x => x)) {
            try {
                syms[s] = readSym(s);
                long b = syms[s].@base ?? 0;
                if (b != 0 && b != s && !syms.Has(b)) syms[b] = readSym(b);
            } catch { }
        }

        return new rcil.Fun {
            name = nm,
            rows = rows,
            syms = syms,
            labels = labels,
            formals = formals,
            opt = Chain2.optimizing(m),
        };
    }

    static string safeCstr(Mem m, long addr, int max) {
        if (addr == 0) return "";
        try {
            var chars = new List<char>();
            for (int i = 0; i < max; i++) {
                long b = m.u8(addr + i);
                if (b == 0) break;
                chars.Add((char)b);
            }
            return new string(chars.ToArray());
        } catch {
            return "";
        }
    }

    static string readHex(Mem m, long addr, int len) {
        try {
            var buf = new byte[len];
            for (int i = 0; i < len; i++) buf[i] = (byte)m.u8(addr + i);
            return Convert.ToHexString(buf).ToLowerInvariant();
        } catch {
            return "";
        }
    }
}

/// <summary>End-to-end backward pipeline from post-Encode machine code all the way to C++:
///   ToBytes (forward 0..8) -> BackChain.undoAll (backward 8..0) -> ChainToLowerBack -> GlobalOptimizeBack -> BackToC.emit.</summary>
public static class FullBackToC {
    public const long at = CodegenToBytesBack.at;
    public const string until = "Encode:leave";
    public const bool chain = true;
    public const bool only = true;
    [ThreadStatic] static string? lastCpp;
    [ThreadStatic] static string? lastErr;

    public static IEnumerable<string> check(Mem a, Mem b) {
        if (lastErr is { } err) yield return err;
        else if (string.IsNullOrEmpty(lastCpp)) yield return "empty C++ output";
    }

    static long mapIrCc(long cc) => (cc & 0x1f) switch {
        1 => 1, 2 => 2, 3 => 3, 4 => 4, 5 => 5, 6 => 6,
        7 => 4, 8 => 3, 9 => 6, 10 => 5,
        _ => 2
    };

    static void normalizeForC(Mem m) {
        // Strip dead/placeholder 0x577 marks, NOPs (0x16a, 0x16b), and prefetches (0x1d7..0x1dc)
        foreach (var x in m.list().Where(t => t.instr && (t.op is 0x577 or 0x16a or 0x16b or >= 0x1d7 and <= 0x1dc)).ToList()) x.remove();

        // Lift any residual machine opcodes (< 0x4f5) left by LowerBack into IR opcodes accepted by rcil2c.Printer
        foreach (var x in m.list().Where(t => t.instr && t.op < 0x4f5).ToList()) {
            // Strip implicit FLAGS dsts
            foreach (var d in x.dsts().ToList()) {
                if (d.kind == 1 && !d.phys.no && d.sym == d.phys && d.phys.@base.id == 0x161) x.dropDst(d);
            }
            switch (x.op) {
                case 0x07e or 0x13b or 0x141 or 0x154 or 0x159 or 0x13c or 0x13d or 0x142 or 0x143 or 0x15e or 0x15f or 0x13e or 0x151 or 0x326 or 0x327 or 0x32a or 0x32b or 0x344 or 0x345:
                    x.op = 0x510;
                    break;
                case 0x114 when !x.src.no && x.src.kind is 3 or 4:
                    x.op = 0x510;
                    break;
                case 0x114 when !x.src.no && x.src.kind == 5 && !x.src.@base.no && x.src.index.no: {
                    var b = m.copy(x.src.@base); b.fl &= ~0xc0L;
                    long disp = x.src.disp;
                    if (disp == 0) {
                        x.replace(x.src, b);
                        x.op = 0x510;
                    } else {
                        x.replace(x.src, b);
                        x.append(m.num(x.type, disp));
                        x.op = 0x52c;
                    }
                    break;
                }
                case 0x114 when !x.src.no && x.src.kind == 5:
                    x.op = 0x510;
                    break;
                case 0x032 or 0x057 or 0x058 or 0x2a5 or 0x2a6:
                    x.op = 0x53d;
                    break;
                case 0x2a4 when !x.src.no && !x.src.next.no: {
                    var a = x.src; var b = x.src.next;
                    if (a.cmp(b) == 0) {
                        x.replace(b, m.num(a.type, 0));
                        x.op = 0x53d;
                    } else {
                        var t = m.tmp(0x531, x.type, x, m.copy(a), m.copy(b));
                        t.line = x.line;
                        x.replace(a, m.use(t.dst));
                        x.replace(x.src.next, m.num(x.type, 0));
                        x.op = 0x53d;
                    }
                    break;
                }
                case 0x0ff or 0x100:
                    x.op = 0x546;
                    if (!x.src.no && !x.src.next.no && x.src.next.kind == 1 && !x.src.next.sym.no) {
                        x.src.next.sym = x.src.next.sym.@base;
                        x.src.next.type = 0x9000;
                    }
                    break;
                case 0x103 or 0x107:
                    if (!x.src.no && x.src.kind == 4 && x.src.op != 0x506) {
                        // Tail call: lift to 0x545 (CALL) after dropping non-attached rsp/set/scratch operands
                        foreach (var d in x.dsts().ToList()) {
                            if ((d.fl & 0x80) == 0 && (d.kind == 0xa || d.kind == 0xb || d.kind == 1 && !d.phys.no && d.sym == d.phys && d.phys.id is 0x80 or 0x161)) x.dropDst(d);
                        }
                        foreach (var s in x.srcs().Skip(1).ToList()) {
                            if ((s.fl & 0x80) == 0 && (s.kind == 0xb || s.kind == 1 && !s.phys.no && s.sym == s.phys && s.phys.id == 5)) x.drop(s);
                        }
                        x.op = 0x545;
                        x.kind = 0xe;
                        if (x.type == 0) x.type = 0x8000;
                    } else {
                        x.op = 0x547;
                    }
                    break;
                case 0x296 or 0x297:
                    x.op = 0x553;
                    x.kind = 0x12;
                    m.w16(x.p + 0x48, x.size == 8 ? 0xe5 : 0xe6);
                    break;
                case >= 0x022 and <= 0x031 when !x.src.no && !x.src.next.no && !x.src.next.next.no: {
                    // CMOVcc dst <- src1, flags, src2 -> SELECT (0x552) dst <- flags, src1, src2
                    long origOp = x.op;
                    var s1 = m.copy(x.src); s1.fl &= ~0xc0L;
                    var fl = m.copy(x.src.next); fl.fl &= ~0xc0L;
                    if (fl.kind == 1 && !fl.sym.no) { fl.sym = fl.sym.@base; fl.type = 0x9000; }
                    var s2 = m.copy(x.src.next.next); s2.fl &= ~0xc0L;
                    while (!x.src.no) x.drop(x.src);
                    x.append(fl); x.append(s1); x.append(s2);
                    x.op = 0x552;
                    x.kind = 0x10;
                    long cc = Array.IndexOf(Peeps.ENCODE, origOp - 0x22, 1);
                    m.w8(x.p + 0x3c, mapIrCc(cc > 0 ? cc : 1));
                    break;
                }
                case >= 0x278 and <= 0x286 when !x.src.no: {
                    // SETcc dst <- flags -> SELECT (0x552) dst <- flags, #1, #0
                    var fl = m.copy(x.src); fl.fl &= ~0xc0L;
                    if (fl.kind == 1 && !fl.sym.no) { fl.sym = fl.sym.@base; fl.type = 0x9000; }
                    while (!x.src.no) x.drop(x.src);
                    x.append(fl); x.append(m.num(x.type, 1)); x.append(m.num(x.type, 0));
                    x.op = 0x552;
                    x.kind = 0x10;
                    m.w8(x.p + 0x3c, 1);
                    break;
                }
                case 0x003 or 0x006 or 0x007 or 0x126:
                    x.op = 0x52c;
                    while (!x.dst.no && !x.dst.next.no) x.dropDst(x.dst.next);
                    { var tops = x.srcs().Where(s => (s.fl & 0x80) == 0).ToList(); foreach (var s in tops.Skip(2)) x.drop(s); }
                    break;
                case 0x29e or 0x2a1 or 0x2a2:
                    x.op = 0x52d;
                    break;
                case 0x0f4 or 0x0f5 or 0x0f6 or 0x0f7 or 0x163 or 0x166 or 0x167:
                    x.op = 0x52e;
                    while (!x.dst.no && !x.dst.next.no) x.dropDst(x.dst.next);
                    {
                        var tops = x.srcs().Where(s => (s.fl & 0x80) == 0).ToList();
                        if (tops.Count == 1 && !x.dst.no) { var c = m.copy(x.dst); c.fl &= ~0xc0L; x.append(c); }
                        else foreach (var s in tops.Skip(2)) x.drop(s);
                    }
                    break;
                case 0x00a or 0x120:
                    x.op = 0x531;
                    break;
                case 0x16d or 0x125:
                    x.op = 0x532;
                    break;
                case 0x2b5 or 0x2b6 or 0x2b7 or 0x1dd or 0x127:
                    x.op = 0x533;
                    break;
                case 0x288:
                    x.op = 0x530;
                    break;
                case 0x21a or 0x28a:
                    x.op = 0x537;
                    break;
                case 0x05b or 0x15b or 0x15c or 0x15d or 0x160 or 0x161 or 0x162 or 0x065 or 0x066 or 0x067 or 0x068 or 0x06e or 0x06f:
                    x.op = 0x514;
                    { var tops = x.srcs().Where(s => (s.fl & 0x80) == 0).ToList(); foreach (var s in tops.Skip(1)) x.drop(s); }
                    break;
                case 0x121: {
                    // LOCK CMPXCHG -> COPY dst <- src
                    while (!x.dst.no && !x.dst.next.no) x.dropDst(x.dst.next);
                    var tops = x.srcs().Where(s => (s.fl & 0x80) == 0).ToList();
                    foreach (var s in tops.Skip(1)) x.drop(s);
                    x.op = 0x510;
                    break;
                }
                case 0x075 or 0x124 when !x.src.no:
                    x.append(m.num(x.type, 1));
                    x.op = 0x52d;
                    break;
                case 0x0f8 or 0x123 when !x.src.no:
                    x.append(m.num(x.type, 1));
                    x.op = 0x52c;
                    break;
                case 0x018: {
                    // Lift residual CALL (0x018 -> 0x545): drop non-attached rsp/set/scratch operands, keep callee + args
                    foreach (var d in x.dsts().ToList()) {
                        if ((d.fl & 0x80) == 0 && (d.kind == 0xa || d.kind == 0xb || d.kind == 1 && !d.phys.no && d.sym == d.phys && d.phys.id is 0x80 or 0x161)) x.dropDst(d);
                    }
                    var srcs = x.srcs().ToList();
                    foreach (var s in srcs.Skip(1)) {
                        if ((s.fl & 0x80) == 0 && (s.kind == 0xb || s.kind == 1 && !s.phys.no && s.sym == s.phys && s.phys.id == 5)) x.drop(s);
                    }
                    x.op = 0x545;
                    break;
                }
            }
        }

        // Normalize already-lifted 0x546 branches (collapse flags sub-symbol to base, map cc to 1..6, synthesize 0x53d if defined by ALU)
        // and 0x547 tail calls (set void type 0x8000 if 0).
        foreach (var x in m.list().ToList()) if (x.instr) {
            if (x.op == 0x546) {
                x.cc = (x.cc & ~0x1fL) | mapIrCc(x.cc);
                if (!x.src.no && !x.src.next.no && x.src.next.kind == 1 && !x.src.next.sym.no) {
                    x.src.next.sym = x.src.next.sym.@base;
                    x.src.next.type = 0x9000;
                    var flSym = x.src.next.sym;
                    // Find defining instruction of flSym in this block
                    Tu def = m.tu(0);
                    for (var p = x.prev; !p.no && p.kind is not (0x19 or 0x1a); p = p.prev) {
                        if (p.instr && p.dsts().Any(d => d.kind == 1 && !d.sym.no && d.sym.@base == flSym)) { def = p; break; }
                    }
                    if (!def.no && def.op != 0x53d && !def.dst.no) {
                        // ALU op set flags directly (e.g. DEC/SUB/OR): drop flags dst from def and emit explicit `0x53d fl <- def.dst, #0`
                        foreach (var d in def.dsts().ToList()) if (d.kind == 1 && !d.sym.no && d.sym.@base == flSym) def.dropDst(d);
                        if (!def.dst.no) {
                            var nf = m.temp(0x9000);
                            var nr = m.reg(0x9000, nf);
                            m.w32(nr.p + 0x28, nf.p);
                            var valCopy = m.copy(def.dst); valCopy.fl &= ~0xc0L;
                            var cmp = m.ins(0x53d, valCopy.type, nr, x, valCopy, m.num(valCopy.type, 0));
                            cmp.line = x.line;
                            nf.def = cmp;
                            x.src.next.sym = nf;
                        }
                    }
                }
            } else if (x.op == 0x552) {
                m.w8(x.p + 0x3c, mapIrCc(m.u8(x.p + 0x3c)));
            } else if (x.op == 0x545 && x.type == 0) {
                x.type = !x.dst.no && x.dst.type != 0 ? x.dst.type : 0x8000;
            } else if (x.op == 0x547 && !x.src.no && x.src.kind == 4 && (x.src.op != 0x506 || !x.src.next.no)) {
                foreach (var d in x.dsts().ToList()) {
                    if ((d.fl & 0x80) == 0 && (d.kind == 0xa || d.kind == 0xb || d.kind == 1 && !d.phys.no && d.sym == d.phys && d.phys.id is 0x80 or 0x161)) x.dropDst(d);
                }
                foreach (var s in x.srcs().Skip(1).ToList()) {
                    if ((s.fl & 0x80) == 0 && (s.kind == 0xb || s.kind == 1 && !s.phys.no && s.sym == s.phys && s.phys.id == 5)) x.drop(s);
                }
                x.op = 0x545;
                x.kind = 0xe;
                if (x.type == 0) x.type = 0x8000;
            }
        }

        // Ensure 0x52e (MUL) always has exactly 2 top-level sources (e.g. 1-op imul or 3-op imul)
        foreach (var x in m.list()) if (x.instr && x.op == 0x52e) {
            while (!x.dst.no && !x.dst.next.no) x.dropDst(x.dst.next);
            var tops = x.srcs().Where(s => (s.fl & 0x80) == 0).ToList();
            if (tops.Count == 1 && !x.dst.no) { var c = m.copy(x.dst); c.fl &= ~0xc0L; x.append(c); }
            else foreach (var s in tops.Skip(2)) x.drop(s);
        }

        // Rebuild def/use counts so only true single-def, single-use cls==3 temps stay kind==1 (REG);
        // everything else (promoted cls==4/5, physical cls==1, undefined/multi-def cls==3) becomes kind==2 (SYM).
        var defs = new Dictionary<long, List<Tu>>();
        var uses = new Dictionary<long, int>();
        foreach (var x in m.list()) if (x.instr) {
            foreach (var d in x.dsts()) if (d.kind == 1 && !d.sym.no) {
                if (!defs.TryGetValue(d.sym.p, out var dl)) defs[d.sym.p] = dl = [];
                dl.Add(x);
            }
            foreach (var o in x.srcs()) if (o.kind == 1 && !o.sym.no) {
                uses[o.sym.p] = uses.GetValueOrDefault(o.sym.p) + 1;
            }
        }
        foreach (var x in m.list()) if (x.instr) {
            foreach (var o in x.srcs().Concat(x.dsts())) {
                if (o.kind != 1 || o.sym.no) continue;
                if (o.sym.cls == 3 && defs.TryGetValue(o.sym.p, out var dl) && dl.Count == 1 && uses.GetValueOrDefault(o.sym.p) == 1) {
                    o.sym.def = dl[0];
                    o.phys = m.sy(0);
                } else {
                    o.kind = 2;
                    o.op = 0x4fc;
                    o.phys = m.sy(0);
                    if (o.sym.cls == 3) o.sym.def = m.tu(0);
                }
            }
        }
    }

    public static void run(Mem m) {
        lastCpp = null;
        lastErr = null;
        ToBytes.from(m, 0, 9);
        try {
            BackChain.undoAll(m);
            ChainToLowerBack.back(m);
            GlobalOptimizeBack.back(m);
            normalizeForC(m);
            lastCpp = BackToC.emit(m);
        } catch (Exception ex) {
            lastErr = $"{ex.GetType().Name}: {ex.Message}";
        }
    }
}
