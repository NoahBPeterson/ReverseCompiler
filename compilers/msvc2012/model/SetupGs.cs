using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>GSShadowPtrParams 100967f0 (03.104–03.112): protect pointer/index parameters in functions with /GS buffer candidates by copying them into local shadow variables.</summary>
public static class GSShadowPtrParams {
    public const long at = 0x100967f0;
    public static void run(Mem m) => shadow(m, m.arg[0]);

    /// <summary>GSMakeArrayPad 101a49c0: allocate __$ArrayPad security cookie for /GS</summary>
    public static void MakeArrayPad(Mem m, long func) {
        if (m.u32(func + 0x68) != 0) return;
        long savedF704 = m.T(0xf704);
        m.w32(m.tls + 0xf704, m.u32(func + 0x18));
        long fe = Moves.name(m, 1, 8, 0, 0);
        m.w32(m.tls + 0xf704, savedF704);
        long nameP = m.alloc(16);
        byte[] nm = System.Text.Encoding.ASCII.GetBytes("__$ArrayPad\0");
        for (int i = 0; i < nm.Length; i++) m.w8(nameP + i, nm[i]);
        m.w32(fe + 4, nameP);
        long scNode = m.alloc(8);
        m.w32(scNode, m.T(0x108c0));
        m.w32(scNode + 4, fe);
        m.w32(m.tls + 0x108c0, scNode);
        var s = m.fresh(4);
        m.w32(s.p + 4, fe);
        Moves.stands(m, fe, s);
        s.cls = 4;
        s.@base = s;
        s.type = 0x1008;
        s.size = 8;
        s.align = 4;
        s.ba |= 4;
        m.w32(func + 0xe4, m.u32(func + 0xe4) | 2);
        m.w32(func + 0x68, fe);
    }

    /// <summary>GSMakeArrayPadIfNeeded 1016e8d0</summary>
    public static void MakeArrayPadIfNeeded(Mem m, long func, long fe) {
        if (fe == 0 || m.u8(fe + 0x34) != 1) return;
        int stor = (int)((m.u8(fe + 0x3f) >> 1) & 7);
        if (stor is not (1 or 3)) return;
        if ((m.u8(m.T(0x850) + 0x396) & 1) == 0 || m.u32(func + 0x68) != 0) return;
        long fnFe = m.u32(func);
        if ((m.u32(func + 0xe4) & 0x80000) == 0) {
            if ((m.u8(fnFe + 0x20) & 0x80) != 0) return;
            if (DecideScore.HasNoReturn(m, fnFe)) return;
        }
        if ((m.u32(fnFe + 0x20) & 0x400) == 0 && gsBufferCandidate(m, func, fe)) {
            MakeArrayPad(m, func);
        }
    }

    /// <summary>GSOpt 1005f3f0 + GSOptAnalyzeFunc 10099dc0 + GSOptCheckUseIsSafe 1009a350</summary>
    public static void GSOpt(Mem m, long func, bool isInlinee) {
        if ((m.u8(func + 0xe6) & 1) != 0 || m.T(0xdcf4) == 0 || m.glob(0x103e78c8) != 0 || m.T(0x123f4) != 0) return;
        long head = m.u32(m.u32(m.u32(func + 8)) + 0x1c);
        Tu entry = m.tu(head);
        while (!entry.no && entry.kind != 0x17) entry = entry.next;
        if (entry.no) return;
        int paramCnt = 0;
        for (Tu p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) paramCnt++;
        if (paramCnt > 30) return;

        var unsafeSyms = new HashSet<long>();
        bool hasAlloca = false;

        bool tryConst(Tu o, out long v) {
            v = 0;
            if (o.no) return false;
            if (o.kind == 7) { v = o.val; return true; }
            if (o.kind is 1 or 2 && !o.sym.def.no && o.sym.def.op == 0x52e
                && tryConst(o.sym.def.src, out long a) && tryConst(o.sym.def.src.next, out long b)) {
                unchecked { v = a * b; }
                return true;
            }
            return false;
        }

        bool checkUseSafe(Tu ins, Tu leaf, out ulong off, out ulong scale) {
            off = 0; scale = 1;
            if ((leaf.fl & 0x80) != 0) {
                // Memory reference: safe on read; on write, safe up to leaf's memref size
                bool isDst = false;
                Tu mem = m.tu(0);
                foreach (var d in ins.dsts()) {
                    if (d.kind is 5 or 6 && (d.@base.p == leaf.p || d.index.p == leaf.p)) { mem = d; isDst = true; break; }
                }
                if (!isDst) {
                    foreach (var s in ins.srcs()) {
                        if (s.kind is 5 or 6 && (s.@base.p == leaf.p || s.index.p == leaf.p)) { mem = s; break; }
                    }
                }
                if (isDst && !mem.no) off = (ulong)(mem.type & 0xfff);
                return true;
            }
            long op = ins.op;
            if (op == 0x50d) {
                Tu u = ins.user(out Tu ul);
                if (u.no || ul.no) return false;
                if (u.kind == 0x12) {
                    int id = (int)m.u16(u.p + 0x48);
                    if (id is 0xa5 or 0xa7 or 0xdb or 0x34d or 0x34f) return true;
                    if (id is 0xa4 or 0xa6 or 0xac or 0xad or 0x34c or 0x34e) {
                        int idx = 1;
                        for (Tu a = u.src; !a.no && a.p != ul.p; a = a.next) idx++;
                        if (idx != 1) return true;
                        if (id is 0xac or 0xad) {
                            Tu a3 = u.src.no || u.src.next.no ? m.tu(0) : u.src.next.next;
                            if (!a3.no && a3.kind is 1 or 2 && !a3.sym.def.no && tryConst(a3.sym.def.src, out long sz)) {
                                off = (ulong)sz; scale = 1; return true;
                            }
                        }
                        return false;
                    }
                    return false;
                }
                if (u.kind == 0xe) {
                    if (m.glob(0x103e5f30) == 0 || m.T(0xdcf8) != 0) return false;
                    long calleeFe = getCallFeSym(m, u);
                    if (calleeFe == 0 || (m.u32(calleeFe + 0x3b) & 0x400) != 0 || (m.u32(calleeFe + 0x3b) & 0x8000) == 0) return false;
                    long cg = m.u32(calleeFe + 0x58);
                    if (cg == 0 || m.T(0xdd00) != 0) return false;
                    long bui = cg + 0x50;
                    // BottomUpInformation::CanReadRealValue (1010ae90)
                    if (m.T(0x6ec) != 0) {
                        long g = m.glob(0x103e81d0);
                        if (m.u8(g + 8) == 0 || (m.u32(m.T(0xdd24) + 0x20) & 0x400000) == 0) {
                            long bfe = m.u32(bui - 0x4c);
                            long bkt = m.T(0x858 + (m.u32(bfe + 0x28) & 0x3ff) * 4);
                            long e = bkt;
                            while (e != 0 && m.u32(e + 4) != bfe) e = m.u32(e);
                            if (e == 0 || (m.u8(e + 0xc) & 2) == 0) return false;
                        }
                    }
                    long infoArr = m.u32(bui + 0x24);
                    int cnt = (int)m.u8(bui + 0x38);
                    if (infoArr == 0 || cnt == 0) return false;
                    int argIdx = 1;
                    for (Tu a = u.src; !a.no && a.p != ul.p; a = a.next) {
                        if (a.kind is 1 or 2 && !a.sym.def.no && a.sym.def.op == 0x50d) argIdx++;
                    }
                    long entryP = 0;
                    for (int i = 0; i < cnt; i++) {
                        if ((m.u16(infoArr + i * 4) & 0x1f) == argIdx) { entryP = infoArr + i * 4; break; }
                    }
                    if (entryP == 0) return false;
                    if (!u.dst.no) {
                        long bv = m.u32(bui + 0x18);
                        bool retParam = bv == 0;
                        if (!retParam) {
                            int bit = argIdx - 1;
                            long baseW = bit & ~63;
                            for (long nd = m.u32(bv); nd != 0; nd = m.u32(nd + 0xc)) {
                                long nw = m.u32(nd);
                                if (nw == baseW) { retParam = (m.i64(nd + 4) & (1L << (bit & 63))) != 0; break; }
                                if (nw > baseW) break;
                            }
                        }
                        if (retParam) return false;
                    }
                    long w0 = m.u16(entryP);
                    long w1 = m.u16(entryP + 2);
                    if ((w0 & 0x3e0) == 0) {
                        unchecked {
                            off += (ulong)w1;
                            scale *= (ulong)(w0 >> 10);
                            if (scale < 1UL) scale = 1UL;
                        }
                        return true;
                    }
                    return false;
                }
                return false;
            }
            if (op == 0x528 || op == 0x53d) return true;
            if (op == 0x514 || op == 0x579) {
                if (ins.dst.no) return true;
                if (ins.dst.kind is 1 or 2 && !ins.dst.sym.def.no) {
                    Tu u = ins.user(out Tu ul);
                    if (!u.no && !ul.no) return checkUseSafe(u, ul, out off, out scale);
                }
                return false;
            }
            if (op == 0x52c && !ins.dst.no && ins.dst.kind is 1 or 2 && !ins.dst.sym.def.no) {
                Tu other = ins.src.p == leaf.p ? ins.src.next : ins.src;
                if (tryConst(other, out long cVal)) {
                    Tu u = ins.user(out Tu ul);
                    if (!u.no && !ul.no && checkUseSafe(u, ul, out ulong uOff, out ulong uScale)) {
                        unchecked { off = uOff + (ulong)cVal; scale = uScale; }
                        return true;
                    }
                }
                return false;
            }
            return false;
        }

        for (Tu x = m.tu(head); !x.no; x = x.next) {
            if (!x.instr) continue;
            if (x.kind == 0x12 && m.u16(x.p + 0x48) == 0xd8) hasAlloca = true;
            foreach (var d in x.dsts()) {
                if (d.kind != 2 || d.sym.no) continue;
                Sy b = d.sym.@base;
                long fe = m.u32(b.p + 4);
                if (fe == 0 || m.u8(fe + 0x34) != 1) continue;
                int stor = (int)((m.u8(fe + 0x3f) >> 1) & 7);
                if ((stor is 1 or 3) && gsBufferCandidate(m, func, fe)) {
                    long delta = d.sym.off - b.off;
                    if (delta < 0 || delta + (d.sym.type & 0xfff) > m.i32(fe + 0x1c)) unsafeSyms.Add(b.id);
                } else if (stor == 3) {
                    unsafeSyms.Add(b.id);
                }
            }
            foreach (var s in x.srcs()) {
                if (s.kind != 3 || (s.op is not (0x4fc or 0x500)) || s.sym.no) continue;
                Sy b = s.sym.@base;
                if (unsafeSyms.Contains(b.id)) continue;
                long fe = m.u32(b.p + 4);
                if (fe == 0) continue;
                if (m.u8(fe + 0x34) == 1 && ((m.u8(fe + 0x3f) >> 1) & 7) == 3) {
                    unsafeSyms.Add(b.id);
                } else if (gsBufferCandidate(m, func, fe)) {
                    if (!checkUseSafe(x, s, out ulong uOff, out ulong uScale) || uOff * uScale > (ulong)(long)m.i32(fe + 0x1c)) {
                        unsafeSyms.Add(b.id);
                    }
                }
            }
        }

        if (hasAlloca) m.w32(func + 0xe4, m.u32(func + 0xe4) | 0x10);
        else m.w32(func + 0xe4, m.u32(func + 0xe4) & ~0x10L);

        bool allSafe = (m.u32(func + 0xe4) & 0x10) == 0;
        long symtab = m.u32(func + 0x18);
        if (symtab != 0) {
            for (int b = 0; b < 1024; b++) {
                for (long fe = m.u32(symtab + b * 4); fe != 0; fe = m.u32(fe)) {
                    if (m.u8(fe + 0x34) != 1) continue;
                    int stor = (int)((m.u8(fe + 0x3f) >> 1) & 7);
                    if (stor is not (1 or 3)) continue;
                    long at = m.tls + 0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4;
                    long beP = 0;
                    for (long e = m.u32(at); e != 0; e = m.u32(e)) {
                        if (m.u32(e + 4) == fe) { beP = m.u32(e + 8); break; }
                    }
                    if (beP == 0 || m.u32(beP + 4) == 0) continue;
                    Sy baseSy = m.sy(beP).@base;
                    if (gsBufferCandidate(m, func, fe)) {
                        if (!unsafeSyms.Contains(baseSy.id)) {
                            m.w32(fe + 0x20, m.u32(fe + 0x20) & ~0x4000000L);
                        } else {
                            allSafe = false;
                        }
                    }
                }
            }
        }

        if (allSafe && (m.u32(func + 0xe4) & 0x1000) == 0) {
            long padFe = m.u32(func + 0x68);
            if (padFe != 0) {
                long at = m.tls + 0x858 + (m.u32(padFe + 0x28) & 0x3ff) * 4;
                for (long e = m.u32(at); e != 0; e = m.u32(e)) {
                    if (m.u32(e + 4) == padFe && m.u32(e + 8) != 0) {
                        m.free(m.sy(m.u32(e + 8)));
                        m.w32(e + 8, 0);
                        break;
                    }
                }
            }
            m.w32(func + 0x68, 0);
            m.w32(func + 0xe4, m.u32(func + 0xe4) & ~2L);
        } else {
            m.w32(func + 0xe4, m.u32(func + 0xe4) | 2);
        }
    }

    static bool gsBufferCandidate(Mem m, long func, long fe) {
        if ((m.u32(m.u32(func) + 0x20) & 0x10000000) != 0) return false;
        if ((m.u32(fe + 0x20) & 0x4000000) == 0) return false;
        if ((m.u8(func + 0xe4) & 8) != 0) return true;
        return m.i32(fe + 0x1c) > 4;
    }

    static bool isPtrParamCandFunc(Mem m, long func) {
        if ((m.u32(func + 0xe4) & 0x80000) != 0) return false;
        if (m.T(0x123f4) != 0) return false;
        if ((m.u32(m.u32(func) + 0x20) & 0x400) != 0) return false;
        // Walk symbol table F+0x18 (1024 hash buckets) for any mapped BE symbol with A + GSBufferCandidate
        long symtab = m.u32(func + 0x18);
        if (symtab == 0) return false;
        for (int b = 0; b < 1024; b++) {
            for (long fe = m.u32(symtab + b * 4); fe != 0; fe = m.u32(fe)) {
                if (m.u8(fe + 0x34) != 1) continue;
                int stor = (int)((m.u8(fe + 0x3f) >> 1) & 7);
                if (stor is not (1 or 3)) continue;
                if (!gsBufferCandidate(m, func, fe)) continue;
                // Check mapped BE record at tls+0x858
                long at = m.tls + 0x858 + (m.u32(fe + 0x28) & 0x3ff) * 4;
                for (long e = m.u32(at); e != 0; e = m.u32(e)) {
                    if (m.u32(e + 4) == fe && m.u32(e + 8) != 0) return true;
                }
            }
        }
        return false;
    }

    static bool gsIsPtr(Mem m, Sy s) {
        if ((s.ba & 8) != 0) return true;
        long fe = m.u32(s.@base.p + 4);
        if (fe == 0) return false;
        long k = m.u32(fe + 0x3b) & 0x1f;
        return k is 3 or 4 or 0xc;
    }

    static Sy symOf(Tu o) => o.kind switch {
        1 or 2 or 3 => o.sym,
        5 or 6 => o.m.sy(o.m.u32(o.p + 0x2c)),
        _ => o.m.sy(0),
    };

    static void markPtrSym(Tu o, HashSet<long> vuln) {
        if (o.no) return;
        if (o.kind == 1 && !o.phys.no && o.phys.cls == 1) return;
        var s = symOf(o);
        if (!s.no && !s.@base.no) vuln.Add(s.@base.id);
    }

    static Tu symLeaf(Mem m, Sy s, long type) {
        var r = m.make(2, m.reads(s), type);
        r.sym = s;
        return r;
    }

    static long getCallFeSym(Mem m, Tu call) {
        var s0 = call.src;
        if (s0.no) return 0;
        if (s0.kind == 4) return m.u32(s0.p + 0x24);
        if (s0.kind is 1 or 2 or 3) {
            long fe = m.u32(s0.sym.@base.p + 4);
            if (fe != 0 && (m.u32(fe + 0x3b) & 0x400) != 0) return fe;
        }
        return 0;
    }

    internal static void shadow(Mem m, long func) {
        long fnFe = m.u32(func);
        long fnFlags = m.u32(fnFe + 0x20);
        m.w32(func + 0xe4, m.u32(func + 0xe4) & ~1L);
        if (m.T(0xdcf4) == 0 || m.glob(0x103e78c8) != 0) return;

        // Walk symbol pool T+11534 -> +0x10: class != 0x10 && (+0xb & 0x20) sets +0xa |= 8
        long symMgr = m.T(0x11534);
        for (long blk = m.u32(symMgr + 0x10); blk != 0; blk = m.u32(blk)) {
            long endP = m.u32(blk + 4);
            for (long p = blk + 0xc; p < endP; p += 0x64) {
                if (m.u8(p + 8) != 0x10 && (m.u8(p + 0xb) & 0x20) != 0) {
                    m.w8(p + 0xa, m.u8(p + 0xa) | 8);
                }
            }
        }

        // LoRecordGSShadowFormalParams (10199010): first 4 formals set +0xa |= 8
        long firstP = m.u32(m.u32(m.u32(func + 8)) + 0x1c);
        Tu entry = m.tu(0);
        for (var t = m.tu(firstP); !t.no; t = t.next) {
            if (t.kind == 0x17) { entry = t; break; }
        }
        if (entry.no) return;
        int argIdx = 0;
        for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next, argIdx++) {
            if (argIdx < 4) p.sym.ba |= 8;
        }

        if ((m.u8(m.T(0x850) + 0x396) & 1) == 0) return;
        if (!isPtrParamCandFunc(m, func)) return;

        // GSInitShadowParams (10051040)
        bool isVararg = (fnFlags & 0x40) != 0;
        var tracked = new List<Sy>();
        var reach = new Dictionary<long, HashSet<long>>();
        var vuln = new HashSet<long>();
        var copyOf = new Dictionary<long, Sy>(); // orig base p -> copy base Sy

        for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) {
            if (isVararg && p.next.no) break;
            var b = p.sym.@base;
            if (gsIsPtr(m, b)) {
                tracked.Add(b);
                reach[b.p] = new HashSet<long> { b.id };
            }
        }

        // GSVisitAllAppearancesFwd (10051150): walk tuple list and recurse into 0x579 funclet lists and 0x555/0x58d sub-lists
        void visitFwd(Tu start, Action<Tu> cb) {
            for (var x = start; !x.no; x = x.next) {
                if (x.kind == 0x17 || !x.instr) continue;
                if (x.op == 0x579) {
                    long d = m.u32(x.p + 0x3c);
                    long sub = d != 0 ? m.u32(d + 4) : 0;
                    long childFunc = sub != 0 ? m.u32(sub + 0x34) : 0;
                    if (childFunc != 0) {
                        long childFirst = m.u32(m.u32(m.u32(childFunc + 8)) + 0x1c);
                        visitFwd(m.tu(childFirst), cb);
                        cb(x);
                        continue;
                    }
                }
                if ((x.kind == 0x15 && x.op == 0x555) || x.op == 0x58d) {
                    visitFwd(m.tu(m.u32(x.p + 0x3c)), cb);
                }
                cb(x);
            }
        }

        // GSVisitAllAppearancesFwd with GSMarkParamCands (100511e0)
        visitFwd(m.tu(firstP), x => {
            // Propagate reachability from srcs to non-reg dsts
            foreach (var d in x.dsts()) {
                var ds = symOf(d);
                if (ds.no || ds.@base.no || ds.@base.cls == 1) continue;
                foreach (var s in x.srcs()) {
                    var ss = symOf(s);
                    if (ss.no || ss.@base.no) continue;
                    foreach (var tp in tracked) {
                        if (reach[tp.p].Contains(ss.@base.id)) reach[tp.p].Add(ds.@base.id);
                    }
                }
            }
            long op = x.op;
            if (op > 0 && op < 0x4f5) {
                foreach (var s in x.srcs()) markPtrSym(s, vuln);
                foreach (var d in x.dsts()) markPtrSym(d, vuln);
            } else if (op is 0x510 or 0x525 && !x.dst.no && x.dst.kind == 6) {
                markPtrSym(x.dst.@base, vuln);
                markPtrSym(x.dst.index, vuln);
            } else if (x.kind == 0xe) {
                var s0 = x.src;
                if (!s0.no) {
                    markPtrSym(s0, vuln);
                    long calleeFe = getCallFeSym(m, x);
                    long secMask = 0;
                    if (calleeFe != 0 && m.u8(calleeFe + 0x34) == 4 && (m.u32(calleeFe + 0x3b) & 0x8000) != 0) {
                        long cg = m.u32(calleeFe + 0x58);
                        if (cg != 0 && m.u32(cg + 0x78) != 0) secMask = m.u32(cg + 0x78);
                    }
                    int ai = 0;
                    for (var a = s0.next; !a.no; a = a.next, ai++) {
                        if (ai >= 32 || (secMask & (1L << ai)) == 0) markPtrSym(a, vuln);
                    }
                }
            } else if (x.kind == 0x12) {
                long id = m.u16(x.p + 0x48);
                long iattrs = m.glob(0x102e7678 + id * 0x18);
                if ((iattrs & 0x4800) != 0) {
                    foreach (var a in x.srcs()) markPtrSym(a, vuln);
                }
            }
        });

        // GSPropagateVulnerable (10053200)
        var marked = new HashSet<long>();
        foreach (var tp in tracked) {
            if (reach[tp.p].Overlaps(vuln)) marked.Add(tp.p);
        }

        // Clear struct params (unless +0x20 & 0x40000000) and vararg last param
        for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) {
            var b = p.sym.@base;
            long pfe = m.u32(b.p + 4);
            if (pfe != 0 && (m.u32(pfe + 0x3b) & 0x1f) == 6 && (m.u32(pfe + 0x20) & 0x40000000) == 0) {
                marked.Remove(b.p);
            }
            if (isVararg && p.next.no) marked.Remove(b.p);
        }

        if (marked.Count == 0) return;

        // GSMakeProtectedCopy (1016e610) for each marked formal in entry order
        var anchor = entry.next;
        Tu sharedKill = m.tu(0);
        long ptrT = m.T(0xdca0);
        for (var p = m.tu(m.u32(entry.p + 0x2c)); !p.no; p = p.next) {
            var b = p.sym.@base;
            if (!marked.Contains(b.p)) continue;
            m.w32(func + 0xe4, m.u32(func + 0xe4) | 1);
            long pfe = m.u32(b.p + 4);
            long sz = p.cls is 6 or 7 ? b.size : (p.type & 0xfff);
            long feKind = pfe != 0 ? (m.u32(pfe + 0x3b) & 0x1f) : Moves.kind(p.type);
            long natAl = (long)Math.Log2(Math.Clamp(sz, 1, 8)) + 1;
            long fe = Moves.name(m, feKind, sz, pfe != 0 ? (m.u32(pfe + 0x20) & 0x44000000) : 0, 0);
            long scNode = m.alloc(8);
            m.w32(scNode, m.T(0x108c0));
            m.w32(scNode + 4, fe);
            m.w32(m.tls + 0x108c0, scNode);
            if (pfe != 0 && m.u32(pfe + 4) != 0) {
                m.w32(fe + 4, m.u32(pfe + 4));
                m.w32(fe + 0x37, b.p);
            }
            var copySy = m.fresh(4);
            m.w32(copySy.p + 4, fe);
            Moves.stands(m, fe, copySy);
            m.w32(b.p + 0x38, copySy.p);
            copySy.cls = 4;
            copySy.@base = copySy;
            copySy.type = b.type;
            copySy.size = sz;
            copySy.align = natAl;
            if (feKind is 3 or 4 or 0xc) { copySy.ba |= 8; copySy.bb |= 0x20; }
            copyOf[b.p] = copySy;

            var dstLeaf = symLeaf(m, copySy, p.type);
            if (p.cls is 6 or 7) {
                if (sz >= 0x1000) throw new NotImplementedException("GSMakeProtectedCopy: block >= 4096");
                var cp = m.ins(0x525, p.type, dstLeaf, anchor, m.copy(p));
                cp.kind = 0xd;
            } else {
                m.ins(0x510, p.type, dstLeaf, anchor, m.copy(p));
            }

            bool equivPtr = p.type == ptrT;
            if (equivPtr) {
                if (sharedKill.no) {
                    sharedKill = m.make(0x14, 0x577, p.type);
                    sharedKill.bd = 1; m.w8(sharedKill.p + 0xe, 1);
                    m.w8(sharedKill.p + 0x3c, 2);
                }
                sharedKill.appendDst(m.copy(p));
            } else {
                var kill = m.make(0x14, 0x577, p.type);
                kill.bd = 1; m.w8(kill.p + 0xe, 1);
                m.w8(kill.p + 0x3c, 2);
                kill.appendDst(m.copy(p));
                kill.before(anchor);
            }
            if (pfe != 0) MakeArrayPadIfNeeded(m, func, pfe);
        }

        if (!sharedKill.no) sharedKill.before(anchor);

        // GSReplaceVulnerableAppearances (10051840) starting at anchor
        visitFwd(anchor, x => {
            foreach (var o in x.srcs().Concat(x.dsts())) {
                var s = symOf(o);
                if (s.no || s.@base.cls != 5) continue;
                if (!copyOf.TryGetValue(s.@base.p, out var cp)) continue;
                var eq = m.part(cp, s.off - s.@base.off, s.type, s.size);
                if (o.kind < 4) o.sym = eq;
                else m.w32(o.p + 0x2c, eq.p);
            }
        });
    }
}
