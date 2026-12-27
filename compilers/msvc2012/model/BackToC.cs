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
            var lf = new rcil.Leaf {
                p = p,
                k = kind,
                next = o.next.p,
                size = ty & 0xfff,
                cls = ty >> 12 & 0x1f,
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
                cls = type >> 12 & 0x1f,
                tsize = type & 0xfff,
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
