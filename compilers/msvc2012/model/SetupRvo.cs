using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>MscRVOCleanup 100954f0 (03.5): clear +0x2c on every instruction (and one level inside 0x579).</summary>
public static class MscRVOCleanup {
    public const long at = 0x100954f0;
    public static void run(Mem m) => clean(m, m.arg[0]);

    internal static void clean(Mem m, long func) {
        long head = m.u32(m.u32(m.u32(func + 8)) + 0x1c);
        for (var x = m.tu(head); !x.no; x = x.next) {
            if (!x.instr) continue;
            m.w32(x.p + 0x2c, 0);
            if (x.op == 0x579) {
                long sub = m.u32(m.u32(x.p + 0x3c));
                for (var y = m.tu(sub); !y.no; y = y.next) {
                    if (y.instr) m.w32(y.p + 0x2c, 0);
                }
            }
        }
    }
}

/// <summary>MscRVOProcessFunc 10095540 (03.147–03.150): return value optimization (copy elision into hidden result pointer).</summary>
public static class MscRVOProcessFunc {
    public const long at = 0x10095540;
    public static void run(Mem m) => process(m, m.arg[0]);

    static Sy lookupBe(Mem m, long fe) {
        long at = m.tls + 0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4;
        for (long e = m.u32(at); e != 0; e = m.u32(e)) {
            if (m.u32(e + 4) == fe) return m.sy(m.u32(e + 8));
        }
        return m.sy(0);
    }

    static bool isDefTemp(Tu a) => a.kind is 1 or 2 && !a.sym.def.no;

    /// <summary>MscIsCopyConstructorForRVO 10197b00 (03.148).</summary>
    static bool isCopyCtorForRvo(Mem m, Tu x, Sy resBase, out Sy cand) {
        cand = m.sy(0);
        if (x.op == 0x525 && !x.dst.no && x.dst.kind == 6) {
            var b = x.dst.@base;
            if (!b.no && b.kind == 2 && b.sym == resBase) {
                if (!x.src.no && x.src.kind == 2) {
                    var s = x.src.sym;
                    if (s.cls is 3 or 4 && s.off == 0 && s.@base.size == (x.type & 0xfff)) {
                        cand = s.@base;
                    }
                }
                return true;
            }
            return false;
        }
        if (x.kind == 0xe) {
            bool seenRes = false;
            Sy other = m.sy(0);
            foreach (var a in x.srcs()) {
                if (!isDefTemp(a)) continue;
                var d = a.sym.def;
                if (d.op is not (0x50d or 0x524)) continue;
                var s = d.src;
                if (s.kind == 2 && s.sym == resBase) {
                    seenRes = true;
                } else {
                    if (s.kind != 3) return seenRes;
                    if (!other.no) return seenRes;
                    if (s.sym.cls is not (3 or 4)) return seenRes;
                    if (s.sym.off != 0) return seenRes;
                    other = s.sym;
                }
            }
            if (!seenRes) return false;
            if (!other.no) cand = other.@base;
            return true;
        }
        return false;
    }

    /// <summary>MscIsConstructorForRVO 1019ff60.</summary>
    static bool isCtorForRvo(Mem m, Tu x, Sy candBase) {
        if (x.kind != 0xe) return false;
        var s0 = x.src;
        if (s0.no || s0.kind != 4) return false;
        if ((m.u8(m.u32(s0.p + 0x24) + 0x3f) & 1) == 0) return false;
        var s1 = s0.next;
        if (s1.no || !isDefTemp(s1)) return false;
        var d = s1.sym.def;
        if (d.op is not (0x50d or 0x524)) return false;
        var a = d.src;
        return !a.no && a.kind == 3 && a.sym.@base == candBase;
    }

    /// <summary>MscDestructorForSym 10193300.</summary>
    static bool isDtorForSym(Mem m, Tu list, Sy candBase) {
        Tu lastInstr = m.tu(0);
        for (var t = list; !t.no; t = t.next) {
            if (t.instr) lastInstr = t;
        }
        if (lastInstr.no || lastInstr.kind != 0xe) return false;
        var s1 = lastInstr.src.no ? m.tu(0) : lastInstr.src.next;
        if (s1.no || !isDefTemp(s1)) return false;
        var d = s1.sym.def;
        if (d.op is not (0x50d or 0x524)) return false;
        var a = d.src;
        return !a.no && a.kind is 2 or 3 && a.sym.@base == candBase;
    }

    static Tu symLeaf(Mem m, Sy s, long type) {
        var r = m.make(2, m.reads(s), type);
        r.sym = s;
        return r;
    }

    /// <summary>MscNewLeafForLVO 10193410 (03.150).</summary>
    static Tu? newLeafForLvo(Mem m, Tu owner, Tu leaf, Sy candBase, Sy resBase) {
        if (leaf.kind == 2 && leaf.sym.@base == candBase) {
            long ptrT = m.T(0xdca0);
            var p = symLeaf(m, resBase, ptrT);
            long off = leaf.sym.off;
            if (off != 0) {
                var add = m.tmp(0x52c, ptrT, owner, p, m.num(ptrT, off));
                p = m.copy(add.dst);
            }
            long al = leaf.sym.align;
            long fe = m.u32(leaf.sym.@base.p + 4);
            if (fe != 0) {
                int feExp = (int)((m.u8(fe + 0x42) >> 1) & 0xf);
                if ((1L << feExp) < 16 && al > 0 && (1L << (int)(al - 1)) >= 16) {
                    al = feExp + 1;
                }
            }
            var ind = m.ea(6, 0x4fe, leaf.type, null, p, m.tu(0), 0, 1);
            m.w8(ind.p + 0x3c, al);
            if ((leaf.fl & 0x80) != 0) {
                var mv = m.tmp(0x510, leaf.type, owner, ind);
                return m.copy(mv.dst);
            }
            return ind;
        }
        if (leaf.kind == 3 && leaf.sym.@base == candBase) {
            var p = symLeaf(m, resBase, leaf.type);
            long off = leaf.sym.off + m.i32(leaf.p + 0x28);
            if (off != 0) {
                var add = m.tmp(0x52c, leaf.type, owner, p, m.num(leaf.type, off));
                return m.copy(add.dst);
            }
            return p;
        }
        return null;
    }

    /// <summary>MscReplaceLeafsForLVO 10193380 (03.149).</summary>
    static bool replaceLeafsForLvo(Mem m, Tu owner, Sy candBase, Sy resBase) {
        bool changed = false;
        foreach (var s in owner.srcs().ToList()) {
            var rep = newLeafForLvo(m, owner, s, candBase, resBase);
            if (rep is not null) { owner.replace(s, rep); changed = true; }
        }
        foreach (var d in owner.dsts().ToList()) {
            var rep = newLeafForLvo(m, owner, d, candBase, resBase);
            if (rep is not null) { owner.replaceDst(d, rep); changed = true; }
        }
        return changed;
    }

    internal static void process(Mem m, long func) {
        if (m.T(0xdcf4) == 0) return;
        if (m.glob(0x103e78c8) != 0) return; // _FWvmSafe

        long retFe = m.u32(func + 4);
        long firstP = m.u32(m.u32(m.u32(func + 8)) + 0x1c);
        long lastP = m.u32(m.u32(m.u32(func + 8) + 4) + 0x20);
        Tu entry = m.tu(0);
        Sy resBase;
        if (retFe == 0) {
            if ((m.u32(m.u32(func) + 0x5c) & 0x100000) == 0) return;
            // EntryHasReturnUDT fallback
            for (var t = m.tu(firstP); !t.no; t = t.next) {
                if (t.kind == 0x17) { entry = t; break; }
            }
            if (entry.no) return;
            resBase = m.sy(0);
            var p = m.tu(m.u32(entry.p + 0x2c));
            for (int i = 0; i < 2 && !p.no; i++, p = p.next) {
                long pfe = m.u32(p.sym.@base.p + 4);
                long np = pfe != 0 ? m.u32(pfe + 4) : 0;
                if (np != 0) {
                    var sb = new System.Text.StringBuilder();
                    for (int k = 0; k < 32; k++) { byte ch = (byte)m.u8(np + k); if (ch == 0) break; sb.Append((char)ch); }
                    string nm = sb.ToString();
                    if (nm.Length > 10 && "__$ReturnUdt".IndexOf(nm, StringComparison.Ordinal) is >= 0 and < 2) {
                        resBase = p.sym.@base; break;
                    }
                }
            }
            if (resBase.no) return;
        } else {
            var be = lookupBe(m, retFe);
            if (be.no) return;
            resBase = be.@base;
        }

        Sy candBase = m.sy(0);
        int matchCount = 0;
        Tu lastMatch = m.tu(0);
        long funcFlags = m.u32(func + 0xe4);
        for (var t = m.tu(firstP); !t.no; t = t.next) {
            if (!t.instr) continue;
            m.w16(t.p + 0x24, 0);
            if (isCopyCtorForRvo(m, t, resBase, out var c)) {
                if (c.no) return;
                if (candBase.no) candBase = c;
                else if (candBase != c) return;
                matchCount++;
                m.w8(t.p + 0x24, 1);
                lastMatch = t;
                if (matchCount > 1 && (funcFlags & 0x1a00000) != 0) return;
            }
        }
        if (candBase.no) return;

        // Alignment veto on final 0x525
        if (lastMatch.op == 0x525 && lastMatch.dst.kind == 6) {
            long cfe = m.u32(candBase.p + 4);
            if (cfe != 0 && ((m.u8(cfe + 0x42) >> 5) & 1) != 0 && m.u8(lastMatch.dst.p + 0x3c) < candBase.align) {
                return;
            }
        }

        // Inline asm veto (F+e4 & 0x40)
        if ((funcFlags & 0x40) != 0) {
            for (var t = m.tu(firstP); !t.no; t = t.next) {
                if (t.instr && t.op == 0x555) throw new NotImplementedException("MscRVOProcessFunc: 0x555 asm");
            }
        }

        // EH anchor scan
        Tu anchor = m.tu(0);
        if ((funcFlags & 0x1a00000) != 0) {
            bool hasSub4 = false;
            for (var t = m.tu(firstP); !t.no; t = t.next) {
                if (!t.instr) continue;
                if (isCtorForRvo(m, t, candBase)) {
                    if (!t.next.no && t.next.op == 0x579 && isDtorForSym(m, m.tu(m.u32(m.u32(t.next.p + 0x3c))), candBase)) {
                        continue;
                    }
                    if (!anchor.no) {
                        if (anchor.op != 0x579) return;
                    } else {
                        anchor = t;
                    }
                } else if (t.op == 0x579) {
                    if ((m.u32(m.u32(t.p + 0x3c) + 8) & 7) == 4) hasSub4 = true;
                    if (isDtorForSym(m, m.tu(m.u32(m.u32(t.p + 0x3c))), candBase)) {
                        if (!anchor.no) return;
                        anchor = t;
                    }
                }
            }
            if (hasSub4 && (anchor.no || anchor.op != 0x579)) return;
        }

        // Commit RVO
        m.w32(func + 0xe8, m.u32(func + 0xe8) | 0x200000);
        m.line = 0;
        var end = m.tu(lastP);
        for (var t = m.tu(firstP).next; !t.no && t != end; ) {
            var next = t.next;
            if (t.instr) {
                if (m.u8(t.p + 0x25) == 1) {
                    t.remove();
                } else if (t.op == 0x579) {
                    long aux = m.u32(t.p + 0x3c);
                    var subHead = m.tu(m.u32(aux));
                    if (isDtorForSym(m, subHead, candBase)) {
                        m.w32(aux + 8, m.u32(aux + 8) | 0x10);
                        if (!subHead.no) {
                            var nop = m.make(0x14, 0x577, 0x8000);
                            nop.bd = 1; m.w8(nop.p + 0xe, 1);
                            m.w32(aux, nop.p);
                        }
                    } else {
                        for (var y = subHead; !y.no; y = y.next) {
                            if (y.instr) replaceLeafsForLvo(m, y, candBase, resBase);
                        }
                    }
                } else if (m.u8(t.p + 0x24) != 0) {
                    if (!next.no && next.op == 0x579) {
                        var push = next;
                        next = push.next;
                        var ps = push.src;
                        if (!ps.no && isDefTemp(ps)) {
                            // ChangeSDSUtoSDMU
                            var def = ps.sym.def;
                            ps.sym.def = m.tu(0);
                            ps.kind = 2; ps.op = 0x4fc;
                            if (!def.dst.no && def.dst.sym == ps.sym) { def.dst.kind = 2; def.dst.op = 0x4fc; }
                        }
                        if (!anchor.no) { push.cut(); push.before(anchor); }
                    }
                    foreach (var s in t.srcs().ToList()) {
                        if (isDefTemp(s)) m.useless(s.sym.def);
                    }
                    long linked = m.u32(t.p + 0x2c);
                    if (linked != 0) m.w8(linked + 0x25, 1);
                    t.remove();
                } else {
                    replaceLeafsForLvo(m, t, candBase, resBase);
                }
            }
            t = next;
        }
    }
}
