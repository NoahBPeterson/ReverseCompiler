namespace model;

/// <summary>SwGenSwitch 101655d0: the list of cases becomes comparisons, a chain of subtractions or a jump through a table (ch02 02.4.4)</summary>
public static class ReaderSwitch {
    sealed class Case { public long lo, hi; public Tu label = null!; }

    sealed class Work { public RdrCtx ctx = null!; public Mem m = null!; public TupEntry e = null!; public Tu value = null!, other = null!; public bool closed; }

    static Tu after(Tu x) => CxxEhCanon.FindNextInstr(x);
    static bool plain(Tu x) => !x.no && x.kind == 0x11 && x.op == 0x547;
    static long aim(Tu jump) => m32(jump.src);
    static long m32(Tu code) => code.m.u32(code.p + 0x24);
    static long own(Tu label) => label.m.u32(label.p + 0x2c);
    static bool nothing(Mem m, Tu assume) {      // __assume(0)
        for (long c = m.u32(assume.p + 0x3c); c != 0; c = m.u32(c + 4)) { var a = m.tu(c); if (a.op == 0x58e && a.src is var s && !s.no && s.kind == 7 && s.val == 0) return true; if (a.kind == 7 && a.val == 0) return true; }
        return false;
    }

    public static void run(RdrCtx ctx, TupEntry e, Tu value, List<(long value, Tu label)> list, Tu other) {
        var m = ctx.m; var w = new Work { ctx = ctx, m = m, e = e, value = value, other = other };
        // SwNoDefault 10165830: the default cannot be reached
        w.closed = ctx.Optimizing && !other.next.no && other.next.op == 0x58d && nothing(m, other.next);
        var C = tidy(ctx, list.Select(c => new Case { lo = c.value, hi = c.value, label = c.label }).ToList(), other);
        if (w.closed && collapse(C, other)) throw new NotImplementedException("SwChooseMethod 10165880: a default that cannot be reached and a case that only goes where it leads (101e6490)");
        choose(w, C);
    }

    /// <summary>SwTidyCases 10165660: cases that end where the default ends fall away, neighbours with one label become a range</summary>
    static List<Case> tidy(RdrCtx ctx, List<Case> C, Tu other) {
        var first = after(other); if (!first.no && first.op == 0x54e) first = after(first); long to = plain(first) ? aim(first) : 0; var R = new List<Case>();
        foreach (var c in C) {
            var x = after(c.label); if (!x.no && x.kind == 0x14 && x.op == 0x58f && ctx.m.u32(ctx.m.u32(x.p + 0x28) + 4) == 5) x = x.next;
            if (ctx.Optimizing && !x.no && x.op == 0x58d) {
                if (nothing(ctx.m, x)) continue;
                do x = after(x); while (!x.no && x.op == 0x58d && !x.next.no); if (!x.no && x.op == 0x54e) x = after(x);
            }
            if (c.label == other || plain(x) && (aim(x) == own(other) || to != 0 && aim(x) == to)) continue;
            if (R.Count > 0 && R[^1].label == c.label && R[^1].hi == c.lo - 1) R[^1].hi = c.hi; else R.Add(c);
        }
        return R;
    }

    /// <summary>SwNoDefPossibleCollapseCount 101e6490</summary>
    static bool collapse(List<Case> C, Tu other) {
        var x = after(after(other)); if (x.no) return false; if (x.op == 0x54e) x = after(x); if (!plain(x)) return false; long to = aim(x);
        foreach (var c in C) {
            var y = after(c.label); while (!y.no && y.op == 0x58d && !y.next.no) y = after(y); if (!y.no && y.op == 0x54e) y = after(y); if (plain(y) && aim(y) == to) return true;
        }
        return false;
    }

    // Switch_Parameters 10016360: comparisons from which on a table is asked for, the largest hole inside a table
    static int most(Work w) => w.ctx.ForSpeed ? 6 : 10;
    const int HOLE = 3;

    /// <summary>SwChooseMethod 10165880 with SwNumCases 10165ad0 and SwSelectType 10165a40</summary>
    static void choose(Work w, List<Case> C) {
        if (C.Count == 0) { jump(w, w.other); return; }
        long compares = C.Sum(c => c.hi != c.lo && !w.closed ? 2 : 1); ulong range = unchecked((ulong)(C[^1].hi - C[0].lo)); long labels = C.Select(c => c.label.p).Distinct().Count(); int kind = 2;
        if (compares < most(w)) kind = 0;
        else if (w.value.size < 9) {
            if (w.ctx.ForSpeed) { if (range < 0xff || range <= unchecked((ulong)(uint)(compares << 2)) && range >> 32 == 0) kind = 1; }
            else if (range >> 32 == 0 && table((uint)range, labels) < search(w, C)) kind = 1;
        }
        if (kind == 0) { linear(w, C); return; }
        if (kind == 1) {
            // SwChooseMethod 10165880 (117-118) marks the current function before SwJumpTable.
            long flags = w.ctx.func + 0xe4;
            w.m.w32(flags, w.m.u32(flags) | 0x8000);
            jumpTable(w, C);
            return;
        }
        int at = split(w, C) - 1; if (at == C.Count) at = C.Count / 2; var c0 = C[at]; var right = w.ctx.NewLabel();      // SwSplitList 10167470, SwBinarySearch 10167360
        branch(w, c0.hi, 4, right); branch(w, c0.lo, c0.hi == c0.lo ? 1 : 6, c0.label);
        choose(w, C.GetRange(0, at)); w.e.Append(right); choose(w, C.GetRange(at + 1, C.Count - at - 1));
    }

    /// <summary>SwMdJumpTableSize 10254150</summary>
    static uint table(uint range, long labels) { if (range >= 0x20000000) return 0x1fffffff; uint a = range << 2, b = labels < 0x100 ? unchecked(range + (uint)(labels + 4) * 4) : a; return unchecked(Math.Min(a, b) + 0x22 + (range > 0xff ? 3u : 0)); }

    /// <summary>SwMdLinearSearchSize 102541a0</summary>
    static uint search(Work w, List<Case> C) {
        int one(long v) => v is >= 0 and <= 127 ? 3 : 6; long n = 0; foreach (var c in C) { n += one(c.lo) + 2; if (c.lo != c.hi) n += one(c.hi) + 2; }
        return unchecked((uint)(n - chained(w, C, w.m.glob(0x103fa864))));
    }

    /// <summary>SwMdDoCmpAsSub 10165bb0: what a chain of subtractions saves, 0 when it cannot be made</summary>
    static long chained(Work w, List<Case> C, long type) {
        if (!w.ctx.Optimizing || (type & 0xfff) > 8) return 0; long n = 0, before = 0;
        foreach (var c in C) {
            if (c.lo != c.hi || c.lo < before || c.lo != unchecked((int)c.lo)) return 0; long step = c.lo - before; if (step == 1) n++;
            if (c.lo != unchecked((sbyte)c.lo) && step == unchecked((sbyte)step)) n += (type & 0xfff) - 1; before = c.lo;
        }
        return n;
    }

    static void linear(Work w, List<Case> C) {      // SwLinearSearch 10164fd0
        if (chained(w, C, w.value.type) != 0) { list(w, C, 1); return; }
        narrow(w, C);
        for (int i = 0; i < C.Count; i++) {
            var c = C[i]; if (w.closed && i == C.Count - 1) { jump(w, c.label); return; }
            if (c.lo == c.hi) { branch(w, c.lo, 1, c.label); continue; }
            if (!w.closed) { if (c.lo == 0 || i == 0 && c.lo != 1) branch(w, c.lo, 3, w.other); else branch(w, c.lo - 1, 5, w.other); }
            if (c.hi == -1 && w.value.cls == 1) branch(w, 0, 3, c.label); else branch(w, c.hi, 5, c.label);
        }
        jump(w, w.other);
    }

    /// <summary>SmdByteSwitch 10166040: a value that was a byte is compared as a byte when all cases fit</summary>
    static void narrow(Work w, List<Case> C) {
        var x = w.e.last; if (x.op != 0x510 || x.dst.kind is not (1 or 2) || x.dst.sym.cls != 3) return; var s = x.src; if (s.kind != 1 || s.phys.no || s.sym.cls != 3 || s.sym.def.no) return;
        var d = x.prev; if (d.no || d != s.sym.def || d.op != 0x514 || d.src.size != 1) return; bool signed = d.src.cls == 1; long T = d.src.type;
        foreach (var c in C) if (signed ? c.lo < -128 || c.hi > 127 : c.lo < 0 || c.hi > 255) return;
        var m = w.m; m.hit("switch: compared as a byte"); d.op = 0x510; d.type = T; m.retype(d.dst, 0, T); m.retype(x.dst, 0, T); m.retype(x.src, 0, T); x.type = T;
    }

    /// <summary>SwSplit 101674b0: how many cases stand in front of the middle one, plus 1</summary>
    static int split(Work w, List<Case> C) {
        if (w.ctx.ForSpeed) return parts(w, C); long first = C[0].lo, before = first; int taken = 1;
        for (int i = 1; i < C.Count; i++) {
            long v = C[i].lo; if (v - before > HOLE && i != C.Count - 1 && 2 * v - before <= C[i + 1].lo) break;
            if (taken * HOLE < v - first + 1) break; before = v; taken++;
        }
        return taken <= most(w) ? C.Count + 1 : taken + 1;
    }

    /// <summary>SwJumpTableSplit 101674f0: groups of cases that stand close together</summary>
    static int parts(Work w, List<Case> C) {
        var G = new List<(long first, long last, int n)>(); long before = C[0].lo, first = before; int n = 1;
        for (int i = 1; ; i++) {
            if (i == C.Count) { G.Add((first, before, n)); break; } long v = C[i].lo;
            if (v - before > HOLE && i != C.Count - 1 && 2 * v - before <= C[i + 1].lo || (long)n * HOLE < v - first + 1) { G.Add((first, before, n)); if (G.Count > 0x6d) throw new NotImplementedException("SwJumpTableSplit 101674f0: more than 109 groups"); first = v; n = 0; }
            n++; before = v;
        }
        if (G.Count == 1) return C.Count + 1;
        for (int i = 0; i < G.Count; i++) {
            int merged = 0, sum = 0; for (int j = i + 1; j < G.Count; j++) { if (G[j].last - G[i].first >= 0xff) break; sum += G[j].n; merged++; }
            if (G[i].n + sum < 10) merged = 0; if (merged != 0) { G[i] = (G[i].first, G[i + merged].last, G[i].n + sum); G.RemoveRange(i + 1, merged); }
        }
        if (G.Count <= 1) return C.Count + 1; int big = G.Max(g => g.n); if (big < most(w)) return C.Count + 1; if (G[0].n >= most(w)) return G[0].n + 1;
        int front = 0; foreach (var g in G) { if (front + g.n > C.Count / 2) { if (front == 0) front = g.n; break; } front += g.n; }
        return front + 1;
    }

    static void jumpTable(Work w, List<Case> C) {      // SwJumpTable 101662b0
        var m = w.m; long low = C[0].lo, range = C[^1].hi - low, T = w.value.type;
        if (low != 0) { var d = w.ctx.MakeTmp(w.e, 0x52d, T, m.copy(w.value), m.num(T, low)); w.ctx.MakeIns(w.e, 0x510, T, m.copy(w.value), m.copy(d.dst)); foreach (var c in C) { c.lo -= low; c.hi -= low; } }
        if (m.T(0xf700) != 0 && !w.closed) { long U = 2 << 12 | T & 0xfff; var u = m.copy(w.value); m.recast(u, U); compare(w, U, u, range, 4, w.other); }
        list(w, C, 0);
    }

    /// <summary>MakeSwitch 101664c0 with SwMakeCaseList 10048120: a record for every case, the lowest first</summary>
    static void list(Work w, List<Case> C, int sparse) {
        var m = w.m; var x = w.ctx.MakeNoDst(w.e, 0x13, 0x550, w.value.type, m.copy(w.value)); m.w32(x.p + 0x3c, w.other.p); Flow.hook(x, w.other); m.w8(x.p + 0x50, sparse | (w.closed ? 2 : 0));
        for (int i = C.Count - 1; i >= 0; i--) {
            long c = m.alloc(0x24); m.w8(c + 0xc, 0x1d); m.w32(c + 4, m.u32(x.p + 0x40)); m.w32(c + 0x10, unchecked((uint)C[i].lo)); m.w32(c + 0x14, unchecked((uint)C[i].hi)); m.w32(c + 0x18, C[i].label.p); m.w32(c + 0x1c, x.p); m.w32(x.p + 0x40, c); Flow.hook(m.tu(c), C[i].label);
        }
    }

    static void jump(Work w, Tu to) => w.ctx.MakeNoDst(w.e, 0x11, 0x547, 0, w.ctx.CodeAddr(own(to)));
    static void branch(Work w, long value, long cc, Tu to) => compare(w, w.value.type, w.m.copy(w.value), value, cc, to);
    static void compare(Work w, long T, Tu a, long value, long cc, Tu to) {
        var m = w.m; var s = m.temp(0x9000); var r = m.reg(0x9000, s); r.phys = s; var x = w.ctx.MakeIns(w.e, 0x53d, T, r, a, m.num(T, value)); s.def = x;
        var j = w.ctx.MakeNoDst(w.e, 0x11, 0x546, 0, w.ctx.CodeAddr(own(to)), m.copy(r)); j.cc = cc; j.asks(x);
    }
}
