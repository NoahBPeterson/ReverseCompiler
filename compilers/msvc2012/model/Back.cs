namespace model;

/// <summary>The way back. A backward step gives, for the list behind a pass, a list in front of it that the pass turns into the same result; what the pass has destroyed stays open and is said with it.
/// First question for every pass: is its own output such a list? (`PV_TWICE=1 rc prove PASS ..`: the model of the pass runs twice.) These classes ask it for several passes at once</summary>
/// <summary>behind the frame's code: flow, final lowering, late optimizer, flow again, clean-up and scheduler</summary>
public static class TailBehindFrame { public const long at = 0x10091c10; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 4, 8); }
/// <summary>TailBehindFrame with backward steps applied before re-running passes 4..8.</summary>
public static class TailBehindFrameBack {
    public const long at = 0x10091c10; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true;
    public static void run(Mem m) { ToBytes.from(m, 4, 8); LoFinalRunAtEndBack.back(m); ScheduleBack.back(m); MscCleanBack.back(m); MdmOptimizePrologBack.back(m); LateGlobalOptimizeBack.back(m); ToBytes.from(m, 4, 8); }
}
/// <summary>the same without the first flow steps: from the final lowering on</summary>
public static class TailFromFinish { public const long at = 0x10091c90; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 5, 8); }
/// <summary>the last flow steps, clean-up and scheduler</summary>
public static class TailFromFlow { public const long at = 0x100486d0; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true; public static void run(Mem m) => ToBytes.from(m, 6, 8); }
/// <summary>TailFromFlow with LoFinalRunAtEndBack + ScheduleBack + MscCleanBack applied before re-running passes 6..8.</summary>
public static class TailFromFlowBack {
    public const long at = 0x100486d0; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true;
    public static void run(Mem m) { ToBytes.from(m, 6, 8); LoFinalRunAtEndBack.back(m); ScheduleBack.back(m); MscCleanBack.back(m); ToBytes.from(m, 6, 8); }
}
/// <summary>dop2_EncodeAndRelated 1011b150 backwards: undo branch shortening, padding, condition-code encoding, hot-patch nop, int 3 padding, and symbol offset shifts.</summary>
public static class EncodeBack {
    public const long at = 0x1011b150; public const string until = "UWCreateUnwindInfo";
    public static IEnumerable<string> check(Mem a, Mem b) => dop2_EncodeAndRelated.check(a, b);
    public static void run(Mem m) { dop2_EncodeAndRelated.run(m); back(m); dop2_EncodeAndRelated.run(m); }
    const long ENCODE = 0x10002668;
    public static void back(Mem m) {
        if ((m.u32(m.func + 0xe4) & 0x80000) != 0) return;
        // Build inverse condition-code table (EncCondCodes 1011b890)
        var inv = new long[32];
        for (int i = 0; i < 32; i++) inv[i] = -1;
        for (int c = 1; c < 32; c++) {
            long e = m.u8(m.at(ENCODE + 4 * c));
            if (e < 32 && inv[e] < 0) inv[e] = c;
        }
        long local = unchecked((sbyte)m.u8(m.func + 0x54)), parameter = unchecked((sbyte)m.u8(m.func + 0x55));
        long padType = m.glob(0x103e7350), hotType = m.glob(0x103fa824), int3Type = m.glob(0x103fa814);
        long was = m.T(0xdccc);
        var all = Rgn.functions(m).ToList();
        foreach (long f in all) {
            m.w32(m.tls + 0xdccc, f);
            m.on(f, () => {
                foreach (var x in m.list().ToList()) {
                    if (x.op == Emit.PAD && (x.type == padType || x.type == hotType)) { x.remove(); continue; }
                    if (x.op == Emit.NOP && x.type == int3Type && !x.src.no && x.src.kind == 7 && x.src.val == 3) {
                        var nx = x.next;
                        bool endInt3 = !nx.no && nx.op == 0x54e;
                        if (!endInt3) {
                            bool tail = true;
                            for (var t = nx; !t.no; t = t.next) if (t.instr && t.op is not (0x54e or 0x54d) && !(t.op == Emit.NOP && t.type == int3Type)) { tail = false; break; }
                            endInt3 = tail;
                        }
                        if (endInt3) { x.remove(); continue; }
                    }
                    if (!x.instr) continue;
                    if (x.kind == 0x11 && !x.label().no) {
                        if (x.op == Emit.SHORT_JCC) x.op = Emit.JCC;
                        else if (x.op == Emit.SHORT_JMP) x.op = Emit.JMP;
                    }
                    if (x.op != 0x54d && x.kind == 0x11 && (m.u32(x.p + 0x3c) != 0 || FlowGraph.on(x))) {
                        long cc = m.u8(x.p + 0xf) & 0x1f;
                        if (inv[cc] >= 0) m.w8(x.p + 0xf, (m.u8(x.p + 0xf) & 0xe0) | inv[cc]);
                    }
                }
            });
        }
        m.w32(m.tls + 0xdccc, was);
        // Undo SymSetOffsets (1011ab50)
        foreach (var s in m.symbols().ToList()) {
            if (s.@base != s || s.cls is not (3 or 4 or 5) || s.cls == 3 && (s.b9 & 0x20) == 0) continue;
            long fe = m.u32(s.p + 4), d;
            if (s.cls == 3) d = m.i32(s.p + 0x2c) + local;
            else { d = m.i32(fe + 0x18); m.w32(fe + 0x18, d - (s.cls == 4 ? local : parameter)); }
            for (var p = s; !p.no; p = p.part) p.off -= d;
        }
    }
}

/// <summary>dop2_PreEncode 10092050 backwards (MscClean + Schedule + LoFinalRunAtEnd).</summary>
public static class PreEncodeBack {
    public const long at = 0x10092050; public const string until = "dop2_EncodeAndRelated"; public const bool chain = true;
    public static void run(Mem m) { dop2_PreEncode.run(m); LoFinalRunAtEndBack.back(m); ScheduleBack.back(m); MscCleanBack.back(m); dop2_PreEncode.run(m); }
}

/// <summary>MdmOptimizeProlog 100487a0 backwards: remove `mov rax/r11, rsp` and restore `[rax/r11 + disp]` back to `[rsp + disp + moved]`.</summary>
public static class MdmOptimizePrologBack {
    const int RSP = 5, RAX = 1, R11 = 0xc;
    static bool push(Tu x) => x.op is 0x81 or 0x1fd or 0x1fe;
    static bool sub(Tu x) => x.op == 0x29e && x.dst.kind == 1 && x.dst.phys is { no: false, cls: 1, id: RSP };
    static bool isPhys(Tu o, long id) => !o.no && o.kind == 1 && o.phys is { no: false, cls: 1 } p && p.id == id && o.sym == o.phys;
    public static void back(Mem m) {
        long type = m.glob(0x103fa808);
        Tu fixedreg(long n) { var r = m.sy(m.T(0x113f4) + 100 * n); var o = m.reg(type, r); o.phys = r; return o; }
        Tu mov = m.tu(0); long reg = 0;
        for (var x = m.first; !x.no; x = x.next) {
            if (x.kind == 0xe || x.kind == 0x1a && (m.u32(x.p + 0x30) != 0 || FgDoEarlyLateFlowOptsOnce.shared(x))) break;
            if (!x.instr) continue;
            if (x.op == 0x13b && isPhys(x.src, RSP) && (isPhys(x.dst, RAX) || isPhys(x.dst, R11))) { mov = x; reg = x.dst.phys.id; break; }
        }
        if (mov.no) return;
        var r = m.sy(m.T(0x113f4) + 100 * reg);
        long moved = 0;
        for (var x = mov.next; !x.no; x = x.next) {
            if (x.kind == 0xe || x.kind == 0x1a && (m.u32(x.p + 0x30) != 0 || FgDoEarlyLateFlowOptsOnce.shared(x))) break;
            if (!x.instr || x.op == 0x577) continue;
            if (sub(x)) { var n = x.srcs().ElementAt(1); if (n.kind != 7) break; moved += n.val; continue; }
            if (push(x)) { moved += 8; continue; }
            foreach (bool source in new[] { true, false }) {
                for (var o = source ? x.src : x.dst; !o.no;) {
                    var next = o.next;
                    if (o.kind is 5 or 6 && !o.@base.no && isPhys(o.@base, reg)) {
                        var n = m.copy(o); var b = m.use(fixedreg(RSP)); b.fl |= 0x80; n.@base = b; n.disp = o.disp + moved;
                        if (source) m.swapSrc(x, o, n); else m.swapDst(x, o, n);
                        next = source ? x.src : x.dst;
                    }
                    o = next;
                }
            }
            if (Free.touches(x.dsts(), r)) break;
        }
        mov.remove();
    }
}

/// <summary>LateGlobalOptimize 1007bac0 backwards: undo LgoTrackZero.zeroed (inserted `xorps` + implicit full XMM second source on scalar conversions/roots).</summary>
public static class LateGlobalOptimizeBack {
    static bool isZeroConv(long op) => op is 0x65 or 0x66 or 0x67 or 0x68 or 0x296 or 0x297 or 0x414 or 0x415 or 0x416 or 0x417 or 0x41a or 0x41b;
    public static void back(Mem m) {
        for (var x = m.first.next; !x.no && x != m.last; x = x.next) {
            if (!x.instr || !isZeroConv(x.op) || x.dst.no || !Phys.xmm(x.dst)) continue;
            var s2 = x.src.no ? m.tu(0) : x.src.next;
            if (s2.no || !Phys.xmm(s2) || s2.size != 16 || Pick.whole(s2.phys) != Pick.whole(x.dst.phys)) continue;
            var whole = Pick.whole(x.dst.phys);
            x.drop(s2);
            for (var p = x.prev; !p.no && p.kind is not (0x19 or 0x1a or 0xe or 0x11); p = p.prev) {
                if (!p.instr) continue;
                if (p.op == 0x2b7 && !p.dst.no && Phys.xmm(p.dst) && Pick.whole(p.dst.phys) == whole && !p.src.no && !p.src.next.no && Phys.xmm(p.src) && Phys.xmm(p.src.next) && Pick.whole(p.src.phys) == whole && Pick.whole(p.src.next.phys) == whole) {
                    p.remove();
                    break;
                }
                if (p.srcs().Concat(p.dsts()).Any(o => Phys.xmm(o) && Pick.whole(o.phys) == whole)) break;
            }
        }
    }
}

/// <summary>MscClean 1013fa90 backwards: when MscClean would modify an instruction after ScheduleBack, reorder within the stretch (respecting DAG dependences) so MscClean leaves it alone and Schedule still produces the same result.</summary>
public static class MscCleanBack {
    static string sig(Tu t) => $"{t.op:x}:{t.type:x}:{string.Join(",", t.srcs().Select(o => $"{o.kind:x}:{(o.kind == 1 ? o.phys.p : o.kind == 7 ? o.val : o.kind == 6 ? o.disp : o.sym.p):x}"))}";
    static HashSet<long> modified(Mem m) {
        var before = new Dictionary<long, string>();
        foreach (var t in m.list()) if (t.instr) before[t.p] = sig(t);
        var keep = m.mark();
        MscClean.run(m);
        var after = new Dictionary<long, string>();
        foreach (var t in m.list()) if (t.instr) after[t.p] = sig(t);
        m.reset(keep);
        var diff = new HashSet<long>();
        foreach (var (p, s) in before) if (!after.TryGetValue(p, out var s2) || s2 != s) diff.Add(p);
        return diff;
    }
    public static void back(Mem m) {
        var dirty = modified(m);
        if (dirty.Count == 0) return;
        Schedule.initialize(m); var P = new Schedule.Edges(m);
        var last = m.first; while (last.op != Schedule.PROLOGUE) last = last.next;
        var x = last.next;
        while (x.op != Schedule.END) {
            var first = x; var tail = Schedule.end(first); x = tail.next;
            if (Schedule.worth(first, tail)) {
                var list = new List<Tu>(); for (var t = first; ; t = t.next) { list.Add(t); if (t == tail) break; }
                if (list.Any(t => dirty.Contains(t.p))) tail = fixStretch(m, P, last, list, tail.next, dirty);
            }
            Schedule.tie(last, first = last.next); last = tail;
        }
        Schedule.tie(last, x); P.restore();
    }
    static Tu fixStretch(Mem m, Schedule.Edges P, Tu last, List<Tu> cur, Tu next, HashSet<long> dirty) {
        void link(List<Tu> L) { var p = last; foreach (var t in L) { Schedule.tie(p, t); p = t; } Schedule.tie(p, next); }
        List<Tu> forward(List<Tu> L) {
            link(L); var keep = m.mark(); var got = new List<Tu>();
            var z = new Stretch(m, new Dag(m, L[0], L[^1], true), P.saves).order(last);
            for (var t = last.next; ; t = t.next) { got.Add(t); if (t == z || got.Count > L.Count) break; }
            m.reset(keep); return got;
        }
        var want = forward(cur);
        static int same(List<Tu> a, List<Tu> b) { int i = 0; while (i < a.Count && i < b.Count && a[i] == b[i]) i++; return i; }
        int stretchDirty(List<Tu> L) {
            link(L);
            var keep = m.mark();
            P.restore();
            var d = modified(m);
            m.reset(keep);
            return L.Count(t => d.Contains(t.p));
        }
        var after = new Dictionary<Tu, HashSet<Tu>>();
        { link(cur); var keep = m.mark(); var g = new Dag(m, cur[0], cur[^1], true); foreach (var n in g.nodes) if (!n.none) after[n.at] = n.outs.Where(e => !e.to.none).Select(e => e.to.at).ToHashSet(); m.reset(keep); }
        bool may(Tu a, Tu b) => !(after.TryGetValue(a, out var S) && S.Contains(b));

        int curDirty = cur.Count(t => dirty.Contains(t.p));
        int curSame = same(forward(cur), want);
        for (int round = 0; round < 6 && curDirty > 0; round++) {
            link(cur);
            var keepD = m.mark(); P.restore(); var dNow = modified(m); m.reset(keepD);
            bool improved = false;
            var bestL = cur; int bestDirty = curDirty; int bestSame = curSame;
            var targets = new List<int>();
            for (int i = 0; i < cur.Count; i++) if (dNow.Contains(cur[i].p)) targets.Add(i);
            var candIdx = new HashSet<int>(targets);
            foreach (int ti in targets) for (int j = 0; j < ti; j++) candIdx.Add(j);
            foreach (int a in candIdx) {
                foreach (int way in new[] { 1, -1 }) {
                    var L = cur.ToList(); int c = a;
                    while (c + way >= 0 && c + way < L.Count && Math.Abs(c - a) < 48 && (way < 0 ? may(L[c - 1], L[c]) : may(L[c], L[c + 1]))) {
                        (L[c], L[c + way]) = (L[c + way], L[c]); c += way;
                        int sd = stretchDirty(L);
                        if (sd > bestDirty) continue;
                        int sc = same(forward(L), want);
                        if (sd < bestDirty || sc > bestSame) {
                            bestL = L.ToList(); bestDirty = sd; bestSame = sc; improved = true;
                            if (bestDirty == 0 && bestSame == want.Count) break;
                        }
                    }
                    if (bestDirty == 0 && bestSame == want.Count) break;
                }
                if (bestDirty == 0 && bestSame == want.Count) break;
            }
            if (!improved) break;
            cur = bestL; curDirty = bestDirty; curSame = bestSame;
        }
        // If clean but tie-break shifted, try restoring tie-break while staying clean
        if (curDirty == 0 && curSame < want.Count) {
            var A = cur.ToList(); var seen = new HashSet<string>();
            for (int k = 0; k < 100; k++) {
                if (!seen.Add(string.Join(",", A.Select(t => t.p)))) break;
                var got = forward(A); int i = same(got, want);
                if (i == want.Count) { cur = A; break; }
                if (i >= got.Count) break;
                int px = A.IndexOf(got[i]), py = A.IndexOf(want[i]); if (py < px) break;
                var early = want.Take(i + 1).ToHashSet(); var move = A.Skip(px).Take(py - px + 1).Where(early.Contains).ToList();
                var cand = A.Take(px).Concat(move).Concat(A.Skip(px).Where(t => !move.Contains(t))).ToList();
                if (stretchDirty(cand) == 0) A = cand; else break;
            }
        }
        link(cur); return cur[^1];
    }
}
/// <summary>The register allocator on its own result with the registers taken away again: does the list behind it, every value a variable without a register, get the same registers once more? (dop2_GlobalRegAlloc 1016a620, NColor 10066390)</summary>
public static class RegistersAgain {
    public const long at = 0x1016a620; public const string until = "dop2_GlobalRegAlloc:leave"; public const bool chain = true;
    static void operands(Mem m, Action<Tu> f) { void leaf(Tu o) { if (o.no) return; f(o); if (o.kind is 5 or 6) { leaf(o.@base); leaf(o.index); } } foreach (var x in m.list()) if (x.instr) foreach (var o in x.srcs().Concat(x.dsts())) leaf(o); }
    public static void run(Mem m) {
        var tied = new Dictionary<long, long>(); operands(m, o => { if (o.kind == 1 && m.u32(o.p + 0x28) is var r && r != 0) tied[o.sym.p] = r; });      // arguments, results, shift counts: their registers stand in the list already
        dop2_GlobalRegAlloc.run(m);
        operands(m, o => { if (o.kind == 1 && o.cls != 9 && o.sym.cls is 3 or 4 or 5) m.w32(o.p + 0x28, tied.GetValueOrDefault(o.sym.p)); });
        dop2_GlobalRegAlloc.run(m);
    }
}
/// <summary>LoFinalRunAtEnd 100e0760 backwards: undo the peepholes of Last.cs so running LoFinalRunAtEnd forward reproduces the exact same list.</summary>
public static class LoFinalRunAtEndBack {
    public const long at = 0x100e0760; public const string until = "LoFinalRunAtEnd:leave";
    public static void run(Mem m) { LoFinalRunAtEnd.run(m); back(m); LoFinalRunAtEnd.run(m); }
    static bool equal(Sy a, Sy b) => a == b || a.@base == b.@base && a.size == b.size && a.off == b.off;
    static bool asks(Mem m, Tu x, long r) => Free.touches(x.srcs(), m.sy(m.T(0x113f4) + 100 * r));
    static bool sets(Mem m, Tu x, long r) => Free.touches(x.dsts(), m.sy(m.T(0x113f4) + 100 * r));
    public static void back(Mem m) {
        for (Tu t = m.first.next, next; t != m.last; t = next) {
            next = t.next;
            if (t.op == 0x597) {
                // Undo TailCall (LoFinalTryCallRetToJmp 1016cba0): jmp target behind epilogue -> call before epilogue + ret
                Tu e = t.next;
                while (!e.no && e != m.last && e.kind != 0x1a && e.kind != 0xf && e.op != 0x597 && e.op is not (0x103 or 0x104)) e = e.next;
                if (!e.no && e != m.last && (e.op == 0x104 || e.op == 0x103 && e.src.kind == 4 && m.u8(m.u32(e.src.p + 0x24) + 0x34) == 4)) {
                    var c = m.make(0xe, 0x18, 0); c.bd = 1; c.line = e.line;
                    var fl = m.reg(m.glob(0x103fa810), m.sy(m.T(0x113f4) + 100 * 0x161)); fl.phys = fl.sym;
                    c.dst = fl;
                    c.src = e.src; e.src = m.tu(0);
                    m.w8(c.p + 0x38, m.u8(e.p + 0x38) & 1);
                    if (c.srcs().Any(Mem.readsVolatile)) m.volatilize(c);
                    c.before(t);
                    var r = m.make(0xf, 0x212, 0); r.bd = 1; r.line = e.line;
                    r.src = m.num(m.glob(0x103fa654), 0);
                    r.before(e);
                    if (next == e) next = r.next;
                    e.remove();
                }
                continue;
            }
            if (!t.instr) continue;
            switch (t.op) {
                case 0x13b when t.size == 4 && t.dst.kind == 1 && t.src.kind == 1 && equal(t.dst.phys, t.src.phys):
                    t.op = 0x161;
                    break;
                case 0x160 or 0x162 when t.type == m.glob(0x103fa654) && t.dst.kind == 1 && t.dst.size == 4 && t.dst.sym.size == 4 && t.src.kind == 1 && t.dst.phys.@base != t.src.phys.@base && (t.op == 0x162 && t.src.size == 2 || t.op == 0x160 && t.src.size == 1 && m.T(0xdd08) != 0):
                    t.op = 0x13b;
                    t.type = t.src.type;
                    t.dst.type = t.src.type;
                    t.dst.phys = Write.part(t.dst.phys, t.src.size << 3, 0);
                    break;
                case 0x213:
                    t.op = 0x212;
                    break;
                case 0x1b:
                    t.op = 0x15c;
                    break;
                case 0x71:
                    t.op = 0x15d;
                    break;
                case 0x12 when t.src.kind == 1 && t.src.next is { no: false, kind: 7 } c && c.val is >= 0 and < 64: {
                    var x = t.next;
                    for (; !x.no && x.kind is not (0x19 or 0x1a); x = x.next) {
                        if (!x.instr) continue;
                        if (asks(m, x, 0x161)) break;
                        if (sets(m, x, 0x16a)) { x = m.tu(0); break; }
                    }
                    if (!x.no && x.instr) {
                        long cc = Peeps.asks(x);
                        if (cc is 0xa or 7) {
                            Peeps.change(x, cc == 0xa ? 1 : 2);
                            t.replace(c, m.num(t.type, 1L << (int)c.val));
                            t.op = 0x2a4;
                        }
                    }
                    break;
                }
                case 0x13 or 0x14 or 0x15 when t.src.next is { no: false, kind: 7 } c && c.val is >= 7 and < 64: {
                    long bit = 1L << (int)c.val;
                    if (t.op == 0x14) { bit = ~bit; if (t.size == 4) bit &= 0xffffffffL; }
                    t.replace(c, m.num(t.type, bit));
                    t.op = t.op == 0x13 ? 0x2b5 : t.op == 0x14 ? 0x0a : 0x16d;
                    break;
                }
            }
        }
    }
}

/// <summary>Schedule 100bf7e0 backwards. The scheduler takes the ready instruction of the highest priority and, among equal ones, the one that stood first (SchAddToReadyList 100e5ea0); the priorities follow from the dependences alone. So every choice
/// of the result says "this one stood in front of that one", and an order that fulfils all of it gives the same result again. What stays open: every other order that does. Found by trying: the first place where the result differs names the pair</summary>
public static class ScheduleBack {
    public const long at = 0x100bf7e0; public const string until = "Schedule:leave";
    public static void run(Mem m) { Schedule.run(m); back(m); Schedule.run(m); }
    /// <summary>puts an order in front of the scheduler in the place of the scheduled list</summary>
    public static void back(Mem m) {
        Schedule.initialize(m); var P = new Schedule.Edges(m); var last = m.first; while (last.op != Schedule.PROLOGUE) last = last.next; var x = last.next;
        while (x.op != Schedule.END) { var first = x; var tail = Schedule.end(first); x = tail.next; if (Schedule.worth(first, tail)) tail = stretch(m, P, last, first, tail); Schedule.tie(last, first = last.next); last = tail; }
        Schedule.tie(last, x); P.restore();
    }
    static Tu stretch(Mem m, Schedule.Edges P, Tu last, Tu first, Tu tail) {
        var want = new List<Tu>(); for (var t = first; ; t = t.next) { want.Add(t); if (t == tail) break; } var next = tail.next; var A = want.ToList(); var seen = new HashSet<string>();
        void link(List<Tu> L) { var p = last; foreach (var t in L) { Schedule.tie(p, t); p = t; } Schedule.tie(p, next); }
        List<Tu> forward(List<Tu> L) {                    // what the scheduler makes of an order; the memory stays as it was
            link(L); var keep = m.mark(); var got = new List<Tu>(); var z = new Stretch(m, new Dag(m, L[0], L[^1], true), P.saves).order(last); for (var t = last.next; ; t = t.next) { got.Add(t); if (t == z || got.Count > want.Count) break; } m.reset(keep); return got;
        }
        int same(List<Tu> got) { int i = 0; while (i < want.Count && i < got.Count && got[i] == want[i]) i++; return i; }
        int reached = 0;
        for (int k = 0; k < 400; k++) {
            if (!seen.Add(string.Join(",", A.Select(t => t.p)))) break;
            var got = forward(A); int i = reached = same(got); if (i == want.Count) { m.hit(k == 0 ? "order: the result itself" : "order: found"); return A[^1]; } if (i >= got.Count) { m.hit("order: something left the stretch"); break; }
            int px = A.IndexOf(got[i]), py = A.IndexOf(want[i]); if (py < px) break;
            var early = want.Take(i + 1).ToHashSet(); var move = A.Skip(px).Take(py - px + 1).Where(early.Contains).ToList(); A = [.. A.Take(px), .. move, .. A.Skip(px).Where(t => !move.Contains(t))];
        }
        // the priorities themselves are others: they hold the number of dependences, and which of them the graph writes down depends on the order (DagBuildGraph 100e29e0). One instruction after the other to another place, as long as nothing it depends on is passed
        link(want); var after = new Dictionary<Tu, HashSet<Tu>>(); { var keep = m.mark(); var g = new Dag(m, first, tail, true); foreach (var n in g.nodes) if (!n.none) after[n.at] = n.outs.Where(e => !e.to.none).Select(e => e.to.at).ToHashSet(); m.reset(keep); }
        bool may(Tu a, Tu b) => !(after.TryGetValue(a, out var S) && S.Contains(b));      // b directly behind a may go in front of it
        A = want.ToList(); reached = same(forward(A)); seen.Clear(); int tries = 0;
        for (bool on = true; on && tries < 3000;) {
            on = false; var best = A; int far = reached;
            for (int a = 0; a < A.Count && tries < 3000; a++) foreach (int way in new[] { -1, 1 }) {
                    var L = A.ToList(); int c = a; while (c + way >= 0 && c + way < L.Count && Math.Abs(c - a) < 12 && (way < 0 ? may(L[c - 1], L[c]) : may(L[c], L[c + 1]))) {
                        (L[c], L[c + way]) = (L[c + way], L[c]); c += way; if (!seen.Add(string.Join(",", L.Select(t => t.p)))) continue; tries++; int i = same(forward(L));
                        if (i == want.Count) { m.hit("order: found with other dependences"); link(L); return L[^1]; } if (i > far) { far = i; best = L.ToList(); on = true; }
                    }
                }
            A = best; reached = far;
        }
        // Iteratively undo SchmdBreakDep (kinds 5/6, 1/3/b/c, 10/11/13/14/15/16) greedily as long as prefix match improves
        static bool sameReg(Tu a, Tu b) => a.no == b.no && (a.no || a.kind == 1 && b.kind == 1 && !a.phys.no && !b.phys.no && a.phys == b.phys);
        static Tu? memOf(Tu x) => x.srcs().Concat(x.dsts()).Where(o => o.kind == 6).Cast<Tu?>().FirstOrDefault();
        static long wrap32(long v) => unchecked((int)v);
        static bool const2(Tu x, out long v) { v = 0; var s = x.srcs().Skip(1).Cast<Tu?>().FirstOrDefault(); if (s is not { no: false, kind: 7 } c) return false; v = wrap32(c.val); return true; }
        var keepAll = m.mark();
        var cur = want.ToList();
        int curScore = same(forward(cur));
        for (int round = 0; round < 6; round++) {
            bool improved = false;
            for (int ip = 0; ip < cur.Count && !improved; ip++) {
                Tu p = cur[ip];
                if (!p.instr || p.dst.no || p.dst.kind != 1 || p.dst.phys.no) continue;
                Sy pr = p.dst.phys;
                // Kind 5/6/7/8/9/10: lea r, [ea] with earlier user
                if (p.op == 0x114 && p.srcs().Where(o => o.kind == 5).Cast<Tu?>().FirstOrDefault() is { } l) {
                    for (int iu = ip - 1; iu >= 0; iu--) {
                        Tu u = cur[iu];
                        if (!u.instr || memOf(u) is not { } a) continue;
                        // Kind 5/6: exact same base/index/scale
                        if (a.op == l.op && (a.fl & 0xf) == (l.fl & 0xf) && sameReg(a.@base, l.@base) && sameReg(a.index, l.index)) {
                            long newDisp = wrap32(a.disp - l.disp);
                            var keepU = m.mark();
                            foreach (var o in new[] { a.@base, a.index }) if (!o.no) u.drop(o);
                            a.@base = m.tu(0); a.index = m.tu(0);
                            var nb = m.copy(p.dst); nb.fl |= 0x80; u.append(nb); nb.fl |= 0x40;
                            a.@base = nb; a.op = 0x4fe; a.fl &= ~0xfL; a.disp = newDisp; m.w32(a.p + 0x2c, 0);
                            var cand = cur.ToList();
                            cand.RemoveAt(iu);
                            cand.Insert(ip, u);
                            int sc = same(forward(cand));
                            if (sc == want.Count) { m.hit("order: found by unbreaking kind 5"); link(cand); return cand[^1]; }
                            if (sc > curScore) { cur = cand; curScore = sc; improved = true; break; }
                            m.reset(keepU);
                        }
                        // Kind 7/8: lea r, [lb + d] folded into a.@base (with a.index present)
                        Tu lb = l.@base.no ? l.index : l.@base;
                        if (!lb.no && (l.@base.no || l.index.no) && !a.@base.no && sameReg(a.@base, lb)) {
                            var keepU = m.mark();
                            m.w32(a.@base.p + 0x24, m.u32(p.dst.p + 0x24)); a.@base.phys = p.dst.phys;
                            a.disp = wrap32(a.disp - l.disp);
                            var cand = cur.ToList();
                            cand.RemoveAt(iu);
                            cand.Insert(ip, u);
                            int sc = same(forward(cand));
                            if (sc == want.Count) { m.hit("order: found by unbreaking kind 7/8"); link(cand); return cand[^1]; }
                            if (sc > curScore) { cur = cand; curScore = sc; improved = true; break; }
                            m.reset(keepU);
                        }
                        // Kind 9/10: lea r, [lb + d] folded into a.index
                        if (!lb.no && (l.@base.no || l.index.no) && !a.index.no && sameReg(a.index, lb)) {
                            var keepU = m.mark();
                            m.w32(a.index.p + 0x24, m.u32(p.dst.p + 0x24)); a.index.phys = p.dst.phys;
                            a.disp = wrap32(a.disp - (l.disp << (int)(a.fl & 0xf)));
                            var cand = cur.ToList();
                            cand.RemoveAt(iu);
                            cand.Insert(ip, u);
                            int sc = same(forward(cand));
                            if (sc == want.Count) { m.hit("order: found by unbreaking kind 9/10"); link(cand); return cand[^1]; }
                            if (sc > curScore) { cur = cand; curScore = sc; improved = true; break; }
                            m.reset(keepU);
                        }
                    }
                }
                if (improved) break;
                // Kinds 1/3/b/c and 10/11/13/14/15/16
                long delta = 0; bool hasDelta = false;
                if (p.op == 3 && const2(p, out long cAdd)) { delta = cAdd; hasDelta = true; }
                else if (p.op == 0x29e && const2(p, out long cSub)) { delta = -cSub; hasDelta = true; }
                else if (p.op == 0xf7) { delta = 1; hasDelta = true; }
                else if (p.op == 0x75) { delta = -1; hasDelta = true; }
                else if (p.op == 0x114 && p.srcs().Where(o => o.kind == 5).Cast<Tu?>().FirstOrDefault() is { } lea && lea.op == 0x4fe && !lea.@base.no && lea.@base.kind == 1 && lea.@base.phys == pr) { delta = lea.disp; hasDelta = true; }
                if (hasDelta && delta != 0) {
                    for (int iu = ip - 1; iu >= 0; iu--) {
                        Tu u = cur[iu];
                        if (!u.instr || memOf(u) is not { } a) continue;
                        bool hb = !a.@base.no && a.@base.kind == 1 && a.@base.phys == pr;
                        bool hi = !a.index.no && a.index.kind == 1 && a.index.phys == pr;
                        if (!hb && !hi) continue;
                        long shift = (hb ? delta : 0) + (hi ? delta << (int)(a.fl & 0xf) : 0);
                        var keepU = m.mark();
                        a.disp = wrap32(a.disp - shift);
                        var cand = cur.ToList();
                        cand.RemoveAt(iu);
                        cand.Insert(ip, u);
                        int sc = same(forward(cand));
                        if (sc == want.Count) { m.hit("order: found by unbreaking kind 1/3/b/c"); link(cand); return cand[^1]; }
                        if (sc > curScore) { cur = cand; curScore = sc; improved = true; break; }
                        m.reset(keepU);
                    }
                    if (improved) break;
                    for (int iu = ip + 1; iu < cur.Count; iu++) {
                        Tu u = cur[iu];
                        if (!u.instr || memOf(u) is not { } a) continue;
                        bool hb = !a.@base.no && a.@base.kind == 1 && a.@base.phys == pr;
                        bool hi = !a.index.no && a.index.kind == 1 && a.index.phys == pr;
                        if (!hb && !hi) continue;
                        long shift = (hb ? delta : 0) + (hi ? delta << (int)(a.fl & 0xf) : 0);
                        var keepU = m.mark();
                        a.disp = wrap32(a.disp + shift);
                        var cand = cur.ToList();
                        cand.RemoveAt(iu);
                        cand.Insert(ip, u);
                        int sc = same(forward(cand));
                        if (sc == want.Count) { m.hit("order: found by unbreaking kind 10-16"); link(cand); return cand[^1]; }
                        if (sc > curScore) { cur = cand; curScore = sc; improved = true; break; }
                        m.reset(keepU);
                    }
                }
            }
            if (!improved) break;
            // After a greedy unbreak improved the prefix, try fixing tie-breaks on the rest
            var A2 = cur.ToList(); var seen2 = new HashSet<string>();
            for (int k = 0; k < 200; k++) {
                if (!seen2.Add(string.Join(",", A2.Select(t => t.p)))) break;
                var got2 = forward(A2); int i2 = same(got2);
                if (i2 == want.Count) { m.hit("order: found after greedy unbreak"); link(A2); return A2[^1]; }
                if (i2 >= got2.Count) break;
                int px = A2.IndexOf(got2[i2]), py = A2.IndexOf(want[i2]); if (py < px) break;
                var early = want.Take(i2 + 1).ToHashSet(); var move = A2.Skip(px).Take(py - px + 1).Where(early.Contains).ToList();
                A2 = [.. A2.Take(px), .. move, .. A2.Skip(px).Where(t => !move.Contains(t))];
            }
        }
        m.reset(keepAll);
        m.hit("order: none found");
        link(want); return tail;
    }
}
