namespace model;

/// <summary>FgBuildFlowGraph 10108b80: the list is cut into blocks from scratch</summary>
public static class FgBuildFlowGraph {
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.compare(a, b);
    public static void run(Mem m) => FlowGraph.build(m);
}
/// <summary>FgLoopRecog 10081e10: what cannot be reached goes, blocks get their numbers and dominators, loops are looked for, blocks that belong together become one</summary>
public static class FgLoopRecog {
    public static IEnumerable<string> check(Mem a, Mem b) => FlowGraph.loops(a, b);
    public static void run(Mem m) { FlowGraph.recognize(m); if (m.arg[1] != 0) FlowGraph.single(m); }
}
/// <summary>GoptRebuildFlowGraph 10164e90: the optimizer has cut a way (TLS+0xde50), the graph is made anew</summary>
public static class GoptRebuildFlowGraph {
    public static IEnumerable<string> check(Mem a, Mem b) => (a.arg[1] & 0xff) == 0 ? FlowGraph.loops(a, b) : FlowGraph.loops(a, b).Concat(Values.check(a, b));
    public static void run(Mem m) => again(m, (m.arg[1] & 0xff) != 0);
    /// <summary>copies: behind the first sweep, which has changed copies and compares: they get their entries in the table of values</summary>
    public static void again(Mem m, bool copies = false) {
        FlowGraph.build(m); FlowGraph.recognize(m); m.w8(m.tls + 0xde50, 0); if (!copies) return;
        var V = new Values(m); foreach (var x in m.list()) if (x.op == 0x510) V.assign(x, false); else if (x.op == 0x53d) V.compare(x); V.union();
    }
}

public static partial class FlowGraph {
    const long BRANCH = 0x11, SWITCH = 0x13, MARK = 0x16, ENTRY = 0x17, EXIT = 0x18, BLOCK = 0x19, LABEL = 0x1a, GOTO = 0x547;
    static long name(Tu l) => l.m.u32(l.p + 0x2c); static long flags(Tu l) => l.m.u16(name(l) + 0x47); static void flag(Tu l, long bit) => l.m.w16(name(l) + 0x47, flags(l) | bit);
    static IEnumerable<Tu> users(Tu l) { for (long r = l.m.u32(l.p + 0x30); r != 0; r = l.m.u32(r + 4)) yield return l.m.tu(l.m.u32(r + 0x10)); }
    static bool conditional(Tu x) => !FgDoEarlyLateFlowOptsOnce.always(x);
    static Bl last(Mem m) => new(m, m.u32(m.u32(m.func + 8) + 4));
    /// <summary>EhFirstCatch 101a3c60: of the catch blocks behind one `try` the first one</summary>
    static bool firstCatch(Tu x) { var m = x.m; long i = m.u32(x.p + 0x3c); return m.u32(i) == m.u32(m.u32(i + 0x10) + 0x20); }
    /// <summary>is this the head of a loop?</summary>
    static bool top(Bl b) => !b.no && !b.loop.no && b.loop.head == b;

    /// <summary>the same with the loops; they are only right behind FgLoopRecog</summary>
    public static IEnumerable<string> loops(Mem a, Mem b) {
        foreach (string s in compare(a, b)) yield return s; string L(Mem m) => string.Join(" ", new Lp(m, m.u32(m.func + 0xc)).row().Select(l => l.text())); if (L(a) != L(b)) yield return $"loops: model {L(a)}, real {L(b)}"; if (a.T(0xed00) != b.T(0xed00) || a.T(0xed04) != b.T(0xed04)) yield return "T+ed00, T+ed04";
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) if (x.loop.text() != y.loop.text()) yield return $"loop of block {x.id}: model {x.loop.text()}, real {y.loop.text()}";
    }
    public static IEnumerable<string> compare(Mem a, Mem b) {
        foreach (string s in Flow.compare(a, b)) yield return s; Dictionary<long, int> places(Mem m) => m.list().Select((x, i) => (x.p, i)).ToDictionary(z => z.p, z => z.i); var P = places(a); var Q = places(b); int at(Dictionary<long, int> D, Tu x) => D.TryGetValue(x.p, out int i) ? i : -1;
        var A = a.blocks().ToList(); var B = b.blocks().ToList(); if (A.Count != B.Count) yield return $"{A.Count} blocks, real {B.Count}"; if (a.T(0xdc50) != b.T(0xdc50)) yield return $"T+dc50: model {a.T(0xdc50)}, real {b.T(0xdc50)}";
        foreach (var (x, y) in A.Zip(B)) {
            if (x.id != y.id) yield return $"number of a block: model {x.id}, real {y.id}"; if (at(P, x.first) != at(Q, y.first) || at(P, x.end) != at(Q, y.end)) yield return $"block {x.id} from {at(P, x.first)} to {at(P, x.end)}, real {at(Q, y.first)} to {at(Q, y.end)}";
            foreach (long f in new[] { 0xbeL, 0xc0 }) if (a.u16(x.p + f) != b.u16(y.p + f)) yield return $"block {x.id} +{f:x}: model {a.u16(x.p + f):x}, real {b.u16(y.p + f):x}"; if (x.fl != y.fl) yield return $"flags of block {x.id}: model {x.fl:x}, real {y.fl:x}";
            bool sets = b.u32(y.p + 0x9c) != 0; if (sets != (a.u32(x.p + 0x9c) != 0)) yield return "dominators"; else if (sets && A.Any(z => x.under(z) != y.under(B[A.IndexOf(z)]))) yield return $"dominators of block {x.id}";
        }
        foreach (var (x, y) in a.list().Zip(b.list())) if (x.kind == LABEL && y.kind == LABEL && (new Bl(a, a.u32(x.p + 0x28)).id != new Bl(b, b.u32(y.p + 0x28)).id || (flags(x) & 0x17) != (flags(y) & 0x17))) yield return "block or marks of a label";
    }

    // ---------------------------------------------------------------- FgBuildFlowGraph
    public static void build(Mem m) { if (m.T(0x1073c) != 0) throw new NotImplementedException("flow graph with a profile"); one(m); m.w32(m.tls + 0xdc4c, 0); labels(m); unused(m); blocks(m); ways(m); cases(m); }
    /// <summary>FgBuildFlowGraphMinimal 100aa060: only blocks and ways, labels stay as they are</summary>
    internal static void minimal(Mem m) { one(m); m.w32(m.tls + 0xdc4c, 1); blocks(m); ways(m); }
    /// <summary>LgBuildLoopGraphMinimal 10109910: loops, their ways out and their blocks in front; nothing is tidied up</summary>
    internal static void plain(Mem m) {
        m.w32(m.tls + 0xed00, 0); if (!m.blocks().Any(b => b.from().Any(a => a.from.id >= b.id))) { m.w32(m.func + 0xc, 0); return; }
        find(m, false); foreach (var b in m.blocks().Skip(1)) b.fl &= 0xe7ffffff; var l = new Lp(m, m.u32(m.func + 0xc)); if (!l.no) { exits(l, 1); pads(l); }
    }
    /// <summary>FgFreeExistingGraph 100aa370: all marks between blocks go, one block holds everything</summary>
    internal static void one(Mem m) {
        Tu first = m.first, end = m.last; for (var x = first.next; x != end;) { var nx = x.next; if (x.kind == BLOCK) x.remove(); x = nx; }
        long g = m.alloc(0x34); m.w32(g + 0x10, 3); m.w32(g + 0x14, 0xe0); m.w32(g + 0x18, 0x38); m.w32(m.func + 8, g); m.w32(m.tls + 0xdc50, 0); m.w32(m.tls + 0xdc48, 0);
        var b = new Bl(m, m.alloc(0xe0)); m.w32(g, b.p); m.w32(g + 4, b.p); m.w32(b.p + 0x1c, first.p); m.w32(b.p + 0x20, end.p); m.w16(b.p + 0xc0, 0xffff); m.w32(b.p + 0xb8, 0xffffffff); m.w32(first.p + 0x28, b.p);
    }
    /// <summary>FgCantCoalesceLabel 100b2e60</summary>
    static bool kept(Tu l) => FgDoEarlyLateFlowOptsOnce.kept(l);
    static bool named(Tu l) => l.m.u8(name(l) + 0x35) is 0 or 0x5a;
    /// <summary>FgCoalesceLabels 100b2c30: labels with nothing but marks between them become one. Which one stays: the last with a name in the source, the first if none has one; one that must be kept ends the group in front of the next such one</summary>
    internal static void labels(Mem m) {
        Tu none = m.tu(0), from = none, keep = none, to = none; bool open = false, hard = false;
        for (var x = m.first; !x.no;) {
            var nx = x.next;
            if (x.kind == LABEL) {
                if (!open) { open = true; from = keep = x; to = none; hard = kept(x) || named(x); }
                else {
                    bool stays = kept(x); if ((flags(x) & 1) != 0 && (flags(keep) & 1) == 0) keep = x;
                    if (!stays && !named(x)) to = x;
                    else if (hard && stays) { if (!to.no) group(from, to, keep); from = keep = x; to = none; }
                    else { hard = true; keep = to = x; }
                }
            } else if (open && (x.kind != MARK || x.op is 0x597 or 0x59f or 0x5b8 or 0x5b9)) { if (!to.no) group(from, to, keep); open = false; }
            x = nx;
        }
    }
    /// <summary>FgCoalesceLabelGroup 100b2b10</summary>
    internal static void group(Tu from, Tu to, Tu keep) {
        var m = from.m; if (from == keep) from = from.next; else { if (to == keep) to = to.prev; keep.remove(); keep.before(from); }
        var stop = to.next; for (var x = from; x != stop;) {
            var nx = x.next; if (x.kind == LABEL) {
                if ((flags(x) >> 2 & 1) != 0) { flag(keep, 4); if ((flags(x) >> 4 & 1) != 0) flag(keep, 0x10); }
                foreach (var u in users(x).ToList()) FgDoEarlyLateFlowOptsOnce.move(u, keep); if (!kept(x)) x.dropLabel(); else if ((flags(x) & 1) != 0 && kept(x)) { } m.hit("graph: labels that stand together");
            }
            x = nx;
        }
    }
    /// <summary>FgDeleteUnusedLabels 10108be0: labels nobody jumps to, and a jump to the label right behind it when it is the only one</summary>
    static void unused(Mem m) { for (var x = m.first.next; x != m.last;) { var nx = x.next; if (x.kind == LABEL) idle(x); x = nx; } }
    static bool idle(Tu l) {
        if (users(l).ToList() is [var only] && only == l.prev && only.op == GOTO) { l.m.hit("graph: jump to the label behind it"); only.unhook(); only.remove(); }
        if (l.m.u32(name(l) + 0x3f) != 0 || (flags(l) & 1) != 0) return false; l.m.hit("graph: label nobody uses"); l.dropLabel(); return true;
    }
    /// <summary>FgInsertBlock: a block that begins at `x`, behind the block `b`</summary>
    internal static Bl split(Bl b, Tu x) {
        var m = b.m; var k = m.make(BLOCK, 0x591, 0); k.before(x); var n = new Bl(m, m.alloc(0xe0)); long nx = b.next.p, g = m.u32(m.func + 8); m.w32(n.p, nx); m.w32(n.p + 4, b.p); m.w32(b.p, n.p); m.w32(nx == 0 ? g + 4 : nx + 4, n.p);
        m.w32(n.p + 0x20, b.end.p); m.w32(n.p + 0x1c, k.p); m.w32(n.p + 0xb8, 0xffffffff); m.w32(k.p + 0x28, n.p); m.w32(b.p + 0x20, k.p); m.w16(n.p + 0xbe, m.u16(b.p + 0xbe)); m.w16(n.p + 0xc0, m.u16(b.p + 0xc0)); if (x.kind == LABEL) m.w32(x.p + 0x28, n.p); return n;
    }
    /// <summary>FgBuildBasicBlocks 10108e80: a block begins at a label, at the exit, at the start of a guarded region and behind a jump, a switch and the entry. In the optimizer a `return` does not end one, in machine code it does</summary>
    static void blocks(Mem m) {
        var b = m.blocks().First(); bool after = false; long region = 0; bool early = m.T(0xdd28) != 0;
        for (var x = b.first.next; x != m.last;) {
            var nx = x.next;
            // FgBuildBasicBlocks 10108e80 processes scope marks specially only
            // in a full graph. The minimal graph keeps them in their places.
            if (x.kind == MARK && m.T(0xdc4c) == 0 && x.op is 0x598 or 0x599) {
                if (m.u32(x.p + 0x28) == 0) x.remove(); else if (x.prev is { kind: BRANCH or SWITCH } j) { m.hit("graph: mark of a scope behind a jump"); x.remove(); x.before(j); } x = nx; continue;
            }
            if (x.kind == MARK && m.T(0xdc4c) == 0 && x.op is 0x59b or 0x5a1 or 0x5b6 or 0x5b7) { x = nx; continue; }
            bool cut = after || x.kind is LABEL or EXIT || x.op == 0x59f; if (!cut && x.op is >= 0x56d and <= 0x573 or 0x575 or 0x57d) { var y = x.prev; while (y.op == 0x54d) y = y.prev; cut |= y.kind != LABEL; }
            if (cut) { b = split(b, x); m.w16(b.p + 0xc0, region); } after = false;
            switch (x.kind) {
                case 0xf: if (!early) { after = true; while (nx.kind == MARK && nx.op != 0x59f || nx.op == 0x16a) nx = nx.next; } break;
                case BRANCH or SWITCH or ENTRY: if (m.T(0xdc54) == 0 || x.op != 0x54d) { after = true; if (x.op == 0x548) b.fl |= 0x1000000; } break;
                case 0x14:
                    after = x.op == 0x57e; if (!early || m.u8(m.tls + 0x1159c) != 0) break;
                    if (x.op is 0x56d or 0x57d) m.w16(b.p + 0xc0, ++region); else if (x.op is 0x56f or 0x571 or 0x586) region--; else if (x.op == 0x57e && firstCatch(x)) { m.hit("graph: the first catch ends the region"); region--; } break;
                case MARK: if (x.op == 0x59d) after = true; break;
                case LABEL: m.w32(x.p + 0x28, b.p); for (long l = m.u32(x.p + 0x34); l != 0; l = m.u32(l + 4)) m.w32(l + 0x28, b.p); break;
            }
            x = nx;
        }
    }
    /// <summary>FgAddAllArcs 101099a0: target by target, first the jumps to its label in their order, then the block in front when it runs on. A new way stands in front of the others of the block it leaves, so the ways out of a block are sorted by
    /// their goal, the last one in the list first</summary>
    static void ways(Mem m) {
        bool on = false; foreach (var b in m.blocks()) {
            var t = b.first.next; bool label = t.kind == LABEL;
            if (label) foreach (var u in users(t).ToList()) { var j = u.kind == 0x1d ? m.tu(m.u32(u.p + 0x1c)) : u; if ((j.bd & 2) != 0) continue; if (m.T(0xdc54) != 0) throw new NotImplementedException("FgAddAllArcs: T+dc54"); m.way(new Bl(m, m.u32(j.next.p + 0x28)).prev, b); }
            if (on && !(label && name(t) != 0 && (flags(t) >> 1 & 1) != 0)) m.way(b.prev, b);
            long to = 0; for (long a = m.u32(b.p + 8); a != 0;) { long nx = m.u32(a + 4); m.w32(a + 4, to); to = a; a = nx; } m.w32(b.p + 8, to);
            var z = b.end.prev; while (z.kind == MARK && z.op != 0x59f || z.op == 0x16a) z = z.prev;
            on = z.kind switch { 0xf => m.T(0xdd28) != 0, BRANCH => conditional(z), SWITCH or EXIT => false, _ => true };
        }
    }
    /// <summary>FgSortFlow 10108b20, FgCaseArcs 101a6050: the ways out of a switch in the order of its cases, `default` last</summary>
    static void cases(Mem m) {
        foreach (var b in m.blocks()) if (b.end.prev is { kind: SWITCH } x && (m.u8(x.p + 0x50) & 1) != 0) {
                m.hit("graph: ways of a switch"); Bl goal(long at) => new(m, m.u32(m.u32(at) + 0x28)); void again(long c) { if (c == 0) return; var g = goal(c + 0x18); leave(b, g); again(m.u32(c + 4)); m.way(b, g); } var d = goal(x.p + 0x3c); leave(b, d); m.way(b, d); again(m.u32(x.p + 0x40));
            }
    }
    /// <summary>FgDeleteArcBlks 10106a70: the first way from one block to another</summary>
    internal static void leave(Bl b, Bl to) => b.to().FirstOrDefault(a => a.to == to)?.remove();

    // ---------------------------------------------------------------- FgLoopRecog
    public static void recognize(Mem m) { reach(m); number(m); dominators(m); loops(m); }
    /// <summary>FgThreadDFOAndFreeDeadCode 10108620 with GrInitDFOWalk 101086b0: what no way from the start leads to goes away, except the exit</summary>
    internal static void reach(Mem m) {
        var B = m.blocks().ToList(); foreach (var b in B) b.fl &= ~1L; var todo = new Stack<Bl>(); B[0].fl |= 1; todo.Push(B[0]); while (todo.Count > 0) foreach (var a in todo.Pop().to()) if ((a.to.fl & 1) == 0) { a.to.fl |= 1; todo.Push(a.to); }
        var D = B.Where(b => (b.fl & 1) == 0 && b != B[^1]).ToList(); foreach (var b in D) empty(b, false); foreach (var b in D) { m.hit("graph: a block nobody reaches"); empty(b, true); delete(b); }
    }
    /// <summary>FgDFOReorderLoopRecogEx 10107f20: the blocks stand in depth-first order from here on, the end of the function (from its last epilogue on) at the end; then the loops. Runs directly behind FgBuildFlowGraph: no block knows a loop yet</summary>
    public static void reorder(Mem m, bool epilogue, long options = 0) {
        reach(m); var done = finished(m); long g = m.u32(m.func + 8); var old = last(m); var end = old.end; var stay = old;
        if (epilogue) { var x = old.end; do x = x.prev; while (!x.no && x.op != 0x597); if (!x.no) { m.hit("order: the epilogue stays at the end"); while (x.kind != BLOCK) x = x.prev; stay = new Bl(m, m.u32(x.p + 0x28)); } }
        Bl front = new(m, 0), rear = new(m, 0); foreach (var b in done) {                                                 // FgChangeNextToDFOEx 10107f80: what is finished first ends up last
            var was = b.next; if (front.no) m.w32(g + 4, b.p); if (was == front) { if (!front.no) m.w32(front.p + 4, b.p); } else follow(b, was, front); front = b;
        }
        rear = new(m, m.u32(g + 4));                                                                                          // the block finished first may run on into another one (when the exit is never reached): the jump block made for it is the last one then
        if (old != rear) {
            m.hit("order: the last block was not the last one"); var pv = stay.prev; if (!pv.no && pv.next == stay) { var z = old.end.prev; move(pv, old.next); m.w32(old.p + 0x20, end.p); tie(z, end); }
            m.w32(old.p, 0); move(rear, stay); rear = old;
        }
        m.w32(g, front.p); m.w32(g + 4, rear.p); number(m); dominators(m); loops(m, options);
        void move(Bl b, Bl to) { var was = b.next; if (was == to) { if (!to.no) m.w32(to.p + 4, b.p); } else follow(b, was, to); }                    // FgMoveBlock 1004b190
        void follow(Bl b, Bl was, Bl to) {
            var z = b.first.next; while (z.next.kind != BLOCK) z = z.next; m.w32(b.p, to.p); if (!to.no) { m.w32(to.p + 4, b.p); m.w32(b.p + 0x20, to.first.p); tie(z, to.first); } broken(b, was, z);
        }
        void tie(Tu a, Tu b) { m.w32(a.p + 4, b.p); m.w32(b.p + 0x18, a.p); }
        // FgBreakFallThrough 101070e0: a block that ran on into the next one gets a jump there, in a block of its own
        void broken(Bl b, Bl was, Tu z) {
            if (was.no || !b.to().Any() || z.kind == BRANCH && !conditional(z) || z.kind == SWITCH || z.kind == 0x12 && m.u16(z.p + 0x48) == 0xb98 || z.kind == 0x14 && z.op == 0x528) return;
            m.hit("order: a jump to the block that stood behind"); var l = was.first.next; if (l.kind != LABEL) l = m.label(was.first, was); Load.line(m, b.end.prev.line); var j = m.jump(l, b.end.prev); j.op = 0x103; var n = split(b, j); n.loop = was.loop; leave(b, was); m.way(b, n); m.way(n, was);
        }
    }
    /// <summary>GrInitDFOWalk 101086b0: the blocks in the order in which the walk leaves them</summary>
    internal static List<Bl> finished(Mem m) {
        var o = new List<Bl>(); var seen = new HashSet<long>(); var S = new Stack<(Bl b, Queue<Bl> to)>(); void open(Bl b) { seen.Add(b.p); S.Push((b, new(b.to().Select(a => a.to)))); } open(m.blocks().First());
        while (S.Count > 0) { var (b, to) = S.Peek(); Bl? next = null; while (next is null && to.Count > 0) if (to.Dequeue() is var t && !seen.Contains(t.p)) next = t; if (next is null) { o.Add(b); S.Pop(); } else open(next); } return o;
    }
    /// <summary>FgDeleteTuples 1017e5d0</summary>
    static void empty(Bl b, bool all) {
        for (var x = b.first.next; x != b.end;) {
            var nx = x.next; if (x.kind != LABEL) { x.unhook(); x.remove(); } else if (all) { x.dropLabel(); if (nx.prev is { op: 0x59e } y) y.remove(); }
            x = nx;
        }
    }
    /// <summary>FgDeleteBlock 100b70d0: the block goes, what stands in it belongs to the next one</summary>
    static void delete(Bl b) {
        var m = b.m; b.end.remove(); foreach (var a in b.to().ToList()) a.remove(); foreach (var a in b.from().ToList()) a.remove();
        var n = b.next; if (!n.no) { m.w32(n.p + 0x1c, b.first.p); m.w32(b.first.p + 0x28, n.p); }
        long g = m.u32(m.func + 8); m.w32(b.prev.no ? g : b.prev.p, n.p); m.w32(n.no ? g + 4 : n.p + 4, b.prev.p);
    }
    /// <summary>FgNumberBlocksHelper 1010b900</summary>
    public static void number(Mem m) { long n = 0; foreach (var b in m.blocks()) m.w32(b.p + 0xb8, n++); m.w32(m.tls + 0xdc50, n); }
    /// <summary>FgFindDominatorsGraph 101094f0, FgComputeDominatorsGraph 101096a0</summary>
    public static void dominators(Mem m) {
        var B = m.blocks().ToList(); int n = B.Count; var D = B.Select((b, i) => i == 0 ? new HashSet<int> { 0 } : new HashSet<int>(Enumerable.Range(0, n))).ToList();
        for (bool more = true; more;) { more = false; for (int i = 1; i < n; i++) { var I = B[i].from().Select(a => (int)a.from.id).ToList(); if (I.Count == 0) continue; var s = new HashSet<int>(D[I[0]]); foreach (int j in I.Skip(1)) s.IntersectWith(D[j]); s.Add(i); if (!s.SetEquals(D[i])) { D[i] = s; more = true; } } }
        for (int i = 0; i < n; i++) { long s = m.alloc(8), w = m.alloc((n + 63) / 64 * 8); m.w32(s, w); m.w32(s + 4, (long)n << 8 | 2); foreach (int j in D[i]) { long at = w + (j >> 6) * 8 + ((j & 32) != 0 ? 4 : 0); m.w32(at, m.u32(at) | 1L << (j & 31)); } m.w32(B[i].p + 0x9c, s); }
    }
    /// <summary>FgRemoveDuplicateArcs 10081fc0: of several ways from one block to the same goal the last one stays</summary>
    public static void single(Mem m) { foreach (var b in m.blocks()) foreach (var a in b.to().ToList()) for (var c = a.next; c is not null; c = c.next) if (c.to == a.to) { m.hit("graph: two ways to one goal"); a.remove(); break; } }
    /// <summary>LgBuildLoopGraph 100b63f0 without options: loops are found, get one jump back and one way in, blocks that do not belong to a loop leave it, then the flow is tidied up</summary>
    internal static void loops(Mem m, long options = 0) {
        bool done = false, guarded = (m.u32(m.func + 0xe4) & 0x4800000) != 0; m.w32(m.tls + 0xed00, 0); m.w32(m.func + 0xc, 0); Lp all() => new(m, m.u32(m.func + 0xc));
        if (m.blocks().Any(b => b.from().Any(a => a.from.id >= b.id))) done = find(m, guarded, (options & 4) != 0);                    // LgFlowGraphMayHaveLoops 100b6d20
        foreach (var b in m.blocks().Skip(1)) b.fl &= 0xe7ffffff; m.w32(m.tls + 0xed04, 0);
        if (!all().no) { tails(all()); if (m.T(0xed04) != 0) { done = true; number(m); if (guarded) foreach (var l in all().row()) tries(l); } }
        bool moved = false; foreach (var l in all().row()) moved |= outside(l.child) | strangers(l); if (moved) { done = true; number(m); }
        if ((options & 2) != 0) done |= turned(all()); else foreach (var l in all().row()) { tested(l.child); test(l); }
        done |= optimize(m); if (!all().no) { exits(all(), 1); done |= pads(all()); done |= sinks(all()); if ((options & 1) != 0) reach(m); } if (done) { number(m); dominators(m); } m.line = 0;
    }
    /// <summary>LgBuildLoopGraphMinimal 10109910: find loops and exit blocks without moving break blocks or adding landing pads</summary>
    internal static void minimalLoops(Mem m) {
        m.w32(m.tls + 0xed00, 0); m.w32(m.func + 0xc, 0);
        if (!m.blocks().Any(b => b.from().Any(a => a.from.id >= b.id))) return;
        find(m, false, false);
        foreach (var b in m.blocks().Skip(1)) b.fl &= 0xe7ffffff;
        var all = new Lp(m, m.u32(m.func + 0xc));
        if (!all.no) exits(all, 1);
    }
    /// <summary>LgFindLoops 10072360: block by block, a block some later block it dominates leads back to is the head of a loop. A loop that is also entered from somewhere else (T) is marked with 1. True when a block was added</summary>
    static bool find(Mem m, bool guarded, bool added = false) {
        foreach (var b in m.blocks().Skip(1)) m.w32(b.p + 0xac, 0); var tops = new Lp(m, m.alloc(0x50)); var tail = tops;
        for (var h = m.blocks().First(); !h.no; h = h.next) {
            var t = h; foreach (var a in h.from()) if (t.id < a.from.id && !(t == h && a.from.under(h)) && reaches(h, a.from)) t = a.from;
            Lp l; Bl fresh = h;
            if (t != h) { m.hit("loops: a loop with two entries"); l = new(m, m.alloc(0x50)) { fl = 1, before = h, head = h, tail = t }; }
            else {
                var back = h.from().FirstOrDefault(a => a.from.under(h) && a.from.id >= h.id); if (back is null) continue; var name0 = h.first.next;
                if (!added && (h.prev.loop.p != h.loop.p || h.from().Any(a => name0.kind == LABEL && !leads(a.from.end.prev, name0).no && (!a.from.under(h) || a.from.id < h.id)))) added = true;
                if (added) {                                                                                       // a block of its own in front of the head: everything that comes from outside goes there
                    m.hit("loops: a block in front of the head"); flag(name0, 4); var n = split(h.prev, label(m, h.first)); foreach (var a in h.from().ToList()) if ((a.from.id < h.id || !a.from.under(h)) && !transfer(a, n.first.next, name0)) sink(a, n);
                    m.way(n, h); fresh = n;
                }
                t = back.from; foreach (var a in h.from()) if (a.from.id > t.id) t = a.from; l = new(m, m.alloc(0x50)) { head = h, tail = t };
            }
            if (h.loop.no) { tail.next = l; tail = l; } else { var q = h.loop; if (q.child.no) q.child = l; else q.child.row().Last().next = l; l.parent = q; if (added) fresh.loop = q; }
            if (guarded) tries(l); if ((l.fl & 1) == 0) body(l, l.tail); else shared(l, h, l.tail, l.tail); if ((l.fl & 4) != 0) l.fl |= 1; if ((l.fl & 1) != 0) for (var q = l.parent; !q.no; q = q.parent) q.fl |= 1;
        }
        m.w32(m.func + 0xc, tops.next.p); return added;
    }
    /// <summary>LgB1ReachesB2 10086110: from `to` back to `h`, only through blocks between the two</summary>
    static bool reaches(Bl h, Bl to) {
        foreach (var b in h.m.blocks()) b.fl &= ~1L;
        bool back(Bl b) { if (b == h) return true; if ((b.fl & 1) != 0 || b.id < h.id || b.id > to.id) return false; b.fl |= 1; foreach (var a in b.from()) if ((a.from.loop.no || a.from.loop.before != a.from) && back(a.from)) return true; return false; } return back(to);
    }
    /// <summary>LgFindTryInLoop 10197380: something in the loop may lead out of it by an exception (marked with 4)</summary>
    static void tries(Lp l) {
        var m = l.m; for (var b = l.head; b != l.tail.next; b = b.next) foreach (var x in b.list())
            if (x.op is 0x54b or 0x54d or 0x54f or 0x551 or 0x578 || x.instr && x.dsts().Any(o => o.kind == 1 && ((o.fl & 0x2000) != 0 || (m.u8(m.u32(o.sym.p + 0xc) + 0xa) & 1) != 0))) { m.hit("loops: a way out by an exception"); l.fl |= 4; return; }
    }
    /// <summary>LgMarkLoopBody 1018d5b0</summary>
    static void body(Lp l, Bl b) { if (b.loop == l || b == l.head.prev) return; b.loop = l; foreach (var a in b.from()) body(l, a.from); }
    /// <summary>LgMarkNRFLoopBody 10198360</summary>
    static void shared(Lp l, Bl h, Bl t, Bl b) { if (b.loop == l || b.id < h.id || b.id > t.id) return; b.loop = l; foreach (var a in b.from()) shared(l, h, t, a.from); }
    /// <summary>LgFixupTails 10199f20: a loop whose last block lies in front of the last block of an inner loop gets a new last block with nothing but a jump to its head. Returns the last one of all</summary>
    static Bl tails(Lp list) {
        var m = list.m; var best = list.tail; foreach (var l in list.row()) {
            var t = l.tail; if (!l.child.no) {
                var c = tails(l.child); long n = c.id; if (t.id <= n) {
                    m.hit("loops: a jump back behind the inner loop"); var e = t.to().First(a => a.to == l.head); var old = l.head.first.next; if (!rest(c, c.next, c.end.prev).no) { c = c.next; c.loop = l; }
                    t = split(c, label(m, c.next.first)); transfer(e, t.first.next, old); t.loop = l; l.tail = t; m.w32(t.p + 0xb8, n); jump(m, old, t.end.prev); m.way(t, l.head); m.w32(m.tls + 0xed04, 1);
                }
            }
            if (best.id <= t.id) best = t;
        }
        return best;
    }
    /// <summary>LgRemoveBreakBlocks 1004a510</summary>
    static bool outside(Lp list) { bool done = false; foreach (var l in list.row()) done |= outside(l.child) | strangers(l); return done; }
    /// <summary>LgRemoveBreakBlocks1 1004a6b0: blocks that stand in a loop and do not belong to it go behind it, in front of the first later block that does not belong to it either</summary>
    static bool strangers(Lp l) {
        var m = l.m; if ((l.fl & 4) != 0) return false; bool done = false; var last = l.tail;
        if (!l.child.no && last.loop == l) { for (var b = l.tail; !b.no; b = b.next) if (b.loop == l) last = b; if (last != l.tail) { m.hit("loops: the last block moves behind the others"); var t = l.tail; var nx = last.next; move(t.prev, t.next); move(last, t); move(t, nx); last = t; } }
        for (var b = l.head; b != last; b = b.next) {
            var n = b.next; if (!n.from().Any() && !n.to().Any() || within(n.loop, l)) continue; var z = n; while (!within(z.next.loop, l)) z = z.next; m.hit("loops: a block that does not belong to the loop"); move(b, z.next);
            var at = last.next; while (!at.no && (within(at.loop, l) || !(n.id < at.id || at.id < 0 && n.id < known(at)))) at = at.next; if (at.no) at = last.next; move(at.prev, n); move(z, at); done = true;
        }
        return done;
    }
    /// <summary>LgSkipNewBlocks 101adfb0: the number of the next block that has one</summary>
    static long known(Bl b) { while (!b.no && b.id < 0) b = b.next; return b.no ? 0 : b.id; }
    /// <summary>LgIsParentLoop 1004ab50</summary>
    static bool within(Lp l, Lp outer) { for (; !l.no; l = l.parent) if (l == outer) return true; return false; }
    /// <summary>FgMoveBlock 1004b190: `b` stands behind `a` from now on. Where `a` ran on into the block behind it, a jump is needed</summary>
    static void move(Bl a, Bl b) {
        var m = a.m; var old = a.next; if (old == b) return; m.w32(a.p, b.p); var x = a.first.next; while (x.next.kind != BLOCK) x = x.next; if (!b.no) { var s = b.first; m.w32(b.p + 4, a.p); m.w32(a.p + 0x20, s.p); x.next = s; s.prev = x; }
        if (rest(a, old, x).no || a.loop.no || within(old.loop, a.loop) || !x.dst.no || x.op == 0x54d) return;
        m.hit("loops: the jump out of a loop is turned round"); var far = a.to().First(w => w.to != a.next).to; invert(a, x, a.next.first.next); a.next.loop = far.loop; if (far.loop.tail == a) far.loop.tail = a.next;   // LgInvertBreak 101a92e0
    }
    /// <summary>FgBreakFallThrough 101070e0: `x`, the last instruction of `b`, runs on into `to`: a block with a jump to it is put behind `b`</summary>
    static Bl rest(Bl b, Bl to, Tu x) {
        var m = b.m; if (to.no || !b.to().Any() || FgDoEarlyLateFlowOptsOnce.always(x) || x.kind == SWITCH || x.kind == 0x12 && m.u16(x.p + 0x48) == 0xb98 || x.kind == 0x14 && x.op == 0x528) return new(m, 0);
        var t = to.first.next; if (t.op != 0x590) { t = m.label(to.first, to); t.line = to.first.line; } m.line = b.end.prev.line; m.hit("graph: a jump instead of running on");
        var n = split(b, jump(m, t, b.end.prev)); n.loop = to.loop; leave(b, to); m.way(b, n); m.way(n, to); return n;
    }
    /// <summary>FgMakeGoto 10048440: outside of managed code this is the jump of the machine from the start, 0x103</summary>
    internal static Tu jump(Mem m, Tu label, Tu at) { var x = m.jump(label, at); if (m.T(0x123f4) == 0) x.op = 0x103; return x; }
    /// <summary>LgReexamineZtripTestFlags 1004a540</summary>
    internal static void tested(Lp list) { foreach (var l in list.row()) { tested(l.child); test(l); } }
    /// <summary>LgReexamineZtripTestFlags1 1004a600, LgHasZtripTest 1004a810: does a jump in front of the loop lead around it? (flag 2)</summary>
    static void test(Lp l) {
        var m = l.m; if (m.T(0xdcf4) == 0 || (l.fl & 1) != 0) return; var p = l.head.prev; if (p.to().Count() == 1 && p.from().Count() == 1) p = p.prev; var x = p.end.prev;
        if (x.kind != BRANCH || !conditional(x) || (x.bd & 8) != 0) return; var goal = new Bl(m, m.u32(x.label().p + 0x28)).loop; if (!within(goal, l) && (l.parent.no || goal == l.parent)) l.fl |= 2;
    }
    /// <summary>LgFindExitBlocks 10188fc0, LgFindExitBlocks1 10189010: depth of the blocks, and the blocks a way out of the loop begins at</summary>
    static void exits(Lp list, long depth) {
        var m = list.m; foreach (var l in list.row()) {
            exits(l.child, depth + 1); for (var b = l.head; b != l.tail.next; b = b.next) {
                if (b.loop == l) { m.w16(b.p + 0xbe, depth); if ((int)m.T(0xed00) < depth) m.w32(m.tls + 0xed00, depth); }
                if (b.to().Any(a => !within(a.to.loop, l))) { long c = m.alloc(0xc); m.w32(c, b.p); m.w32(c + 4, m.u32(l.p + 0x24)); m.w32(l.p + 0x24, c); }
            }
        }
    }
    /// <summary>LgMakeLandingPad 10106400, LgMakeLandingPad1 10106440: an empty block in front of every loop, for what is moved out of it</summary>
    static bool pads(Lp list) {
        var m = list.m; bool done = false; foreach (var l in list.row()) {
            done |= pads(l.child); if ((l.fl & 1) != 0) continue; var h = l.head; var p = h.prev; if (p.first.next == p.end && p.prev.loop == l.parent) { l.before = p.prev; l.pad = p; p.fl |= 0x8000000; continue; }
            Bl n; if (p.to().Any(a => a.to == h)) n = split(p, h.first); else { m.hit("loops: entered by a jump"); var x = h.first.prev; while (!x.instr) x = x.prev; n = split(p, x); h = p.to().Last(a => a.to.loop == l).to; }
            n.loop = l.parent; leave(p, h); m.way(p, n); m.way(n, h); l.pad = n; n.fl |= 0x8000000; l.before = p; done = true;
        }
        return done;
    }
    /// <summary>LgMakeSinkPad 10106ab0, LgMakeSinkPad1 10106ae0: an empty block behind a loop that is only left at its end</summary>
    static bool sinks(Lp list) {
        var m = list.m; bool done = false; foreach (var l in list.row()) {
            done |= sinks(l.child); long c = m.u32(l.p + 0x24); if ((l.fl & 1) != 0 || c == 0 || m.u32(c + 4) != 0 || m.u32(c) != l.tail.p) continue; var t = l.tail; var x = t.end.prev; if (x.instr && !on(x)) continue;
            var n = t.next; var s = split(t, n.first); m.w16(s.p + 0xbe, m.u16(n.p + 0xbe)); s.loop = l.parent; leave(t, n); m.way(t, s); m.way(s, n); s.fl |= 0x10000000; l.sink = s; done = true;
        }
        return done;
    }
    /// <summary>HasFallThrough 10106390</summary>
    internal static bool on(Tu x) => !FgDoEarlyLateFlowOptsOnce.always(x) && x.kind != SWITCH && (x.kind != 0xf || x.m.T(0xdd28) != 0);
    /// <summary>newlabel 101231f0 and MakeLabel 10113930, in front of `at`</summary>
    static Tu label(Mem m, Tu at) => m.label(at.prev, new(m, 0));
    /// <summary>FgIsTransferTarget 100485d0: the jump, the switch or the case of the switch that leads to this label</summary>
    internal static Tu leads(Tu x, Tu l) {
        var m = x.m; if (x.kind == BRANCH) return x.src.kind == 4 && m.u32(x.src.p + 0x24) == name(l) ? x : m.tu(0); if (x.kind != SWITCH) return m.tu(0);
        if (m.u32(x.p + 0x3c) == l.p) return x; for (long c = m.u32(x.p + 0x40); c != 0; c = m.u32(c + 4)) if (m.u32(c + 0x18) == l.p) return m.tu(c); return m.tu(0);
    }
    /// <summary>LgTransferDest 10048580: the way `a`, taken by a jump to `from`, leads to `to` from now on</summary>
    static bool transfer(Arc a, Tu to, Tu from) { var u = leads(a.from.end.prev, from); if (u.no) return false; sink(a, new(a.m, a.m.u32(to.p + 0x28))); FgDoEarlyLateFlowOptsOnce.move(u, to); return true; }
    /// <summary>the start and end of guarded regions and a few other marks: a block with one of them is not joined with its neighbour (table 100b6c20)</summary>
    static bool wall(long op) => op is 0x548 or 0x54a or 0x551 or >= 0x56d and <= 0x573 or 0x575 or 0x57d or 0x57e or 0x586 or 0x587 or 0x589;
    /// <summary>FgFlowOpts 100b6600, block by block from the second on; after most changes the block in front is looked at once more. True when something was done</summary>
    internal static bool optimize(Mem m) {
        bool done = false; var b = m.blocks().First().next;
        while (!b.no) {
            var n = b.next; var x = b.end.prev;
            if (!n.no && b.to().Any() && b.to().All(a => a.to == n)) {                                             // all ways lead to the next block: no jump is needed
                if (x.kind == BRANCH && (x.bd & 8) == 0) { m.hit("graph: jump to the next block"); if (conditional(x)) b.to().First().remove(); FgDoEarlyLateFlowOptsOnce.drop(x); done = true; continue; }
                if (x.kind == SWITCH && x.op != 0x551) { m.hit("graph: switch with one goal"); foreach (var a in b.to().ToList()) a.remove(); m.way(b, n); FgDoEarlyLateFlowOptsOnce.condition(x); x.unhook(); x.remove(); done = true; continue; }
            }
            if (!n.no && x.kind == BRANCH && conditional(x) && !x.label().no && (x.bd & 8) == 0) {                 // `if (c) goto A; goto B; A:`
                var y = n.first.next; while (!y.no && !y.instr && y.kind != LABEL) y = y.kind == BLOCK ? m.tu(0) : y.next;
                if (!y.no && FgDoEarlyLateFlowOptsOnce.always(y) && !y.label().no && (y.bd & 8) == 0 && b.to().Take(2).Any(a => a.to == n.next) && y.label() != x.label()) {
                    m.hit("graph: jump around a jump"); var l = n.loop; if (!l.no && l.tail == n && b.loop == l) { l.tail = b; n.loop = l.parent; }
                    invert(b, x, y); done = true; continue;
                }
            }
            Bl to = b, keep = b; bool seen = false;                                                                // blocks that hold nothing but a label
            for (var k = b; ;) {
                var l = k.first.next; if (l.kind != LABEL || top(k) || top(k.next)) break; bool shared = (flags(l) & 1) != 0;
                if (kept(l)) { if (seen) break; seen = true; keep = k; } if (shared) keep = k; to = k;
                bool only = true; for (var z = l.next; z != k.end; z = z.next) if (z.kind != MARK || z.op == 0x597) { only = false; break; } if (!only || k.next.no) break; k = k.next;
            }
            if (to != b) { together(b.first.next, to.first.next, keep.first.next); done = true; if (!b.prev.no) b = b.prev; continue; }
            if (b.first.next is { kind: LABEL } t && idle(t)) { done = true; if (!b.prev.no) b = b.prev; continue; }
            if (!top(n)) {
                if (b.first.next == b.end) { if ((b.fl & 0x10000000) == 0) { m.hit("graph: empty block"); merge(b, n); done = true; b = n.prev.no ? n : n.prev; continue; } }
                else if (!n.no && !b.list().Any(z => wall(z.op)) && !n.list().Any(z => wall(z.op)) && !b.prev.no && n != last(m) && n.first.next.kind != LABEL && n.from().FirstOrDefault() is { } w && w.from == b && b.to().Count() == 1) {
                    if (b.list().Concat(n.list()).Any(z => z.op == 0x58f)) throw new NotImplementedException("FgFlowOpts: probes of a profile"); m.hit("graph: two blocks become one"); merge(b, n); done = true;
                }
            }
            b = n;
        }
        return done;
    }
    /// <summary>FgJumpInvert 10048620</summary>
    static void invert(Bl b, Tu x, Tu y) {
        var m = b.m; var n = b.next; var a = b.to().First(); if (a.to == n) a = a.next!; var far = a.to; var there = far.first.next;
        FgDoEarlyLateFlowOptsOnce.turn(x); x.lead(y.label()); y.lead(there); var g = n.to().First(); sink(a, g.to); sink(g, far);
    }
    /// <summary>FgChangeSink 100b7280: a way leads elsewhere; it moves to the front on both sides</summary>
    internal static void sink(Arc a, Bl to) { var m = a.m; var from = a.from; a.remove(); m.w32(a.p, m.u32(from.p + 0xc)); m.w32(a.p + 4, m.u32(to.p + 8)); m.w32(a.p + 0xc, to.p); m.w32(from.p + 0xc, a.p); m.w32(to.p + 8, a.p); }
    /// <summary>FgMergeBlock 100b71c0: the block `b` is joined with the next one, `n`, which stays</summary>
    internal static void merge(Bl b, Bl n) {
        var m = b.m; number(m); foreach (var a in b.from().ToList()) sink(a, n);
        var l = b.loop; if (!l.no && n.loop == l) { if (l.before == b) l.before = n; if (l.head == b) l.head = n; if (l.tail == b) for (var q = l; !q.no && q.tail == b; q = q.parent) q.tail = n; }          // LgUpdateTails 10048480
        if (b.first.next is { kind: LABEL } t) m.w32(t.p + 0x28, n.p); delete(b);
    }
    /// <summary>FgCoalesceLabelGroupBlks 100484a0: all these labels become one; what jumped to them jumps to the one that stays</summary>
    static void together(Tu from, Tu to, Tu keep) {
        var m = from.m; m.hit("graph: blocks with nothing but labels"); var stop = to.next; bool behind = false, placed = false;
        for (var x = from; x != stop;) {
            var nx = x.next;
            if (x == keep) behind = placed = true;
            else if (x.kind == LABEL) {
                foreach (var a in new Bl(m, m.u32(x.p + 0x28)).from().ToList()) transfer(a, keep, x);
                foreach (var u in users(x).ToList()) FgDoEarlyLateFlowOptsOnce.move(u, keep); if ((flags(x) >> 2 & 1) != 0) flag(keep, 4);
                if (!behind) { x.remove(); x.after(keep); } if ((flags(x) & 1) != 0) throw new NotImplementedException("FgCoalesceNBRefs"); x.dropLabel(); placed = behind;
            } else if (x.op == 0x59e && !placed) { x.remove(); x.after(keep); placed = behind; }
            x = nx;
        }
    }
}
