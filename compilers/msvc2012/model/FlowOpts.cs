using System; using System.Collections.Generic; using System.Linq;
namespace model;
using E = FgDoEarlyLateFlowOptsOnce;

/// <summary>FgSimpleBranchPredict 1018e9a0 (17.2): of `if (c) goto A; goto B;` the way back to an earlier block becomes the one with the condition. A block's number is its place in the depth-first order</summary>
public static class FgSimpleBranchPredict {
    public static void run(Mem m) {
        foreach (var b in m.blocks().ToList()) {
            var x = b.end.prev; if (!plain(x)) continue; Tu c, j; if (!E.always(x)) { if (b.next.no) continue; c = x; j = b.next.first.next; if (!plain(j) || !E.always(j)) continue; } else { c = x.prev; j = x; if (!plain(c) || E.always(c)) continue; }
            long at(Tu y) => new Bl(m, m.u32(y.label().p + 0x28)).id; long here = b.id, A = at(c), B = at(j); if (B > here || !(A > here || A < B)) continue;
            m.hit("late flow: the way back gets the condition"); var la = c.label(); E.turn(c); E.move(c, j.label()); E.move(j, la);
        }
    }
    static bool plain(Tu x) => x.kind == 0x11 && !x.label().no && !E.marked(x);
}

/// <summary>FgDoLateFlowOptsOnce 100b3600 (17.3): one walk over the finished instructions. `how` 0 = only jumps and labels, 2 = equal pieces of code are joined as well</summary>
public static class FgDoLateFlowOptsOnce {
    public static IEnumerable<string> check(Mem a, Mem b) { if (a.answer != b.answer) yield return $"answer: model {a.answer}, real {b.answer}"; foreach (string s in Flow.compare(a, b)) yield return s; }
    public static void run(Mem m) => m.answer = Late.once(m, (int)m.arg[1]) ? 1 : 0;
}

public static class Late {
    static bool optimizing(Mem m) => m.T(0xdcf4) != 0 && m.glob(0x103f99a4) == 0;
    static bool branch(Tu x) => x.kind == 0x11 && !E.always(x);
    static long bit(Mem m, long table, long cc, long other) => m.u32(m.at(table) + 4 * (cc & 0x1f)) >> (int)(other & 0x1f) & 1;
    /// <summary>TupCCChain 100026c0: when the first condition holds the second one holds too. TupCCExclude 10002720: then the second one cannot hold</summary>
    static bool implies(Tu a, Tu b) => bit(a.m, 0x100026c0, a.cc, b.cc) != 0; static bool excludes(Tu a, Tu b) => bit(a.m, 0x10002720, a.cc, b.cc) != 0;
    static Sy flags(Tu x) => x.src.next is { no: false } f ? f.phys : x.m.sy(0);
    static Tu stop(Tu x) { do x = x.next; while (!x.no && !x.instr && x.kind != 0x1a); return x; }
    /// <summary>may the walk between two labels go past this mark? The ends of prologue and epilogue only in machine code, the mark of a piece of code never</summary>
    static bool passed(Tu x) => x.kind == 0x16 && x.op != 0x59f && (x.op is not (0x595 or 0x597) || x.m.T(0xdd28) == 0);

    public static bool once(Mem m, int how) {
        if (m.T(0x1073c) != 0) throw new NotImplementedException("late flow optimizations with a profile"); bool changed = false; var end = m.blocks().Last().end;
        for (var x = m.blocks().First().first.next; x != end;) {
            var nx = x.next; Load.line(m, x.line); bool back = false; switch (x.kind) {
                case 0xc: if (how != 2) break; if (Tails.strings(x)) { if (Tails.indexed(x) is { no: false } y0) back = Tails.compares(x, y0, ref nx); } else if (x.op is >= 0x22 and <= 0x31 && Tails.writer(x, false) is { no: false } c && Tails.setter(c)) back = Tails.compares(c, x, ref nx); break;
                case 0xf: if (how == 2 && nx.op != 0x54e && E.dead(m, x) != 0) { nx = x; back = true; } break;
                case 0x13: if (E.dead(m, x) != 0) { nx = x; back = true; } break;
                case 0x11: back = jump(m, x, how, ref nx, out bool again); if (again) { changed = true; x = nx; continue; } break;
                case 0x1a: back = label(m, x, how, ref nx, out bool done); if (done) { changed = true; x = nx; continue; } break;
            }
            if (back) {
                changed = true; if (m.T(0xdc5c) != 0) throw new NotImplementedException("FgRemoveDeadRelocatedLabels"); var y = nx.no ? nx : nx.prev; while (!y.no && y.kind is not (0x1a or 0x11)) y = y.prev; if (!y.no) nx = y;          // PrevLabelOrBranch 10188be0
            }
            x = nx;
        }
        return changed;
    }
    /// <summary>`again` = the same jump is looked at once more</summary>
    static bool jump(Mem m, Tu x, int how, ref Tu nx, out bool again) {
        again = false; bool dead = E.always(x) && E.dead(m, x) != 0; if (dead) nx = x.next; if (x.label().no || E.marked(x)) return dead;
        var after = x.next; if (E.next(x)) { while (!nx.no && nx.op is 0x54e or 0x54c) nx = nx.next; return true; }
        if (E.ahead(x.label()) is { no: false, op: 0x54e or 0x54c }) throw new NotImplementedException("FgAdjustJumpToExitGoto"); if (!optimizing(m)) return dead;
        if (E.always(x)) { if (how == 2) { if (Tails.falling(x)) { nx = x; return true; } if (Tails.crossing(x) is { no: false } to2) { nx = to2; return true; } } return dead; }
        if (redundant(x) is { no: false } to) { nx = to; return true; } if (E.around(x) || onward(x)) { again = true; nx = x; return false; }
        if (how == 2) { if (Tails.heads(x) || Tails.turning(x)) return true; if (Tails.writer(x, false) is { no: false } c && Tails.setter(c)) return Tails.compares(c, x, ref nx) || dead; } return dead;
    }
    /// <summary>FgRemoveRedundantJcc 101c2520 (17.6): the jump and the one behind it have the same goal, or one decides about the other. The answer is where the walk goes on</summary>
    static Tu redundant(Tu x) {
        var m = x.m; var no = m.tu(0); bool code = false; var f = m.sy(m.T(0x113f4) + 0x89e4); for (var y = stop(x); !y.no; y = stop(y)) {
            if (y.kind == 0x1a && !(m.u32(E.name(y) + 0x3f) == 0 && !E.shared(y))) return no;
            if (y.kind is 0xf or 0x11 or 0x13) {
                if (!code) {
                    if (E.always(y) && !y.label().no && y.op is not (0x54e or 0x54c) && y.label() == x.label()) { m.hit("late flow: both ways lead to one goal"); var n = x.next; E.drop(x); return n; }
                    if (y.op is 0x54e or 0x54c) throw new NotImplementedException("FgRemoveRedundantJcc: a way out behind a call that does not come back");
                }
                if (!branch(y)) return no; Sy a = flags(x), b = flags(y); if (implies(y, x) && (a.no || b.no || m.covers(a, b))) { m.hit("late flow: a second jump that is never taken"); E.drop(y); return x; }
                if (m.u8(m.at(0x100025a4) + (y.cc & 0x1f)) != (x.cc & 0x1f)) return no; m.hit("late flow: a second jump that is always taken"); var j = m.jump(y.label(), y); j.op = 0x103; E.drop(y); return j;
            }
            if (y.instr) { if (Free.touches(y.dsts(), f)) return no; code = true; }
        }
        return no;
    }
    /// <summary>FgFixJccToJcc 100b4240 (17.8): a jump to a jump that the same flags decide. At most four steps; after the fourth the change is made and not told</summary>
    static bool onward(Tu x) {
        var m = x.m; var y = E.ahead(x.label()); if (y.no || !branch(y) || y == x) return false;
        if (excludes(x, y)) { m.hit("late flow: a jump to a jump that is not taken"); var n = y.next; while (n.kind == 0x19) n = n.next; if (n.kind != 0x1a) n = m.label(y, new Bl(m, 0)); E.move(x, n); return true; }
        var to = m.tu(0); int left = 4; do { if (y.no || !branch(y) || y == x || !implies(x, y)) break; if (y.label().no) throw new NotImplementedException("FgFixJccToJcc: a jump to a function"); to = y.label(); y = E.ahead(to); } while (--left > 0);
        if (to.no || to.p == m.T(0xdc68) && x.p == m.T(0xdc64)) return false; m.hit("late flow: a jump to a jump that is taken"); E.move(x, to); m.w32(m.tls + 0xdc68, to.p); m.w32(m.tls + 0xdc64, x.p); return left > 0;
    }
    /// <summary>FgCoalesceLabel 101a32e0: whoever leads to `a` leads to `b` from now on</summary>
    static void join(Tu a, Tu b) { var m = a.m; long f = m.u16(E.name(a) + 0x47), t = E.name(b) + 0x47; if ((f & 4) != 0) m.w16(t, m.u16(t) | 4 | f & 0x10); hand(a, b); }
    /// <summary>FgTransferLabelRefs 101a3310</summary>
    static void hand(Tu a, Tu b) { foreach (var u in E.users(a).ToList()) E.move(u, b); if (E.kept(a)) { if (E.shared(a)) throw new NotImplementedException("FgCoalesceNBRefs"); return; } a.dropLabel(); }
    /// <summary>`done` = the walk goes on at once, without a step back</summary>
    static bool label(Mem m, Tu l, int how, ref Tu nx, out bool done) {
        done = false; if (!E.kept(l)) {
            if (E.users(l).ToList() is [var only] && only == l.prev && only.op == 0x547) { only.unhook(); only.remove(); m.hit("late flow: a jump to the label behind it"); }
            if (m.u32(E.name(l) + 0x3f) == 0) { m.hit("late flow: a label nobody uses"); l.dropLabel(); nx = nx.prev; done = true; return false; }
            var y = nx; while (!y.no && passed(y)) y = y.next; nx = y; long c = m.u8(E.name(l) + 0x35);
            if (y.kind == 0x1a && c is not (0 or 0x5a)) { m.hit("late flow: two labels at one place"); if (l != y.prev) { y.cut(); y.before(l); } join(l, y); done = true; return false; }
            var z = l.prev; while (!z.no && passed(z)) z = z.prev; if (z.kind == 0x1a) { m.hit("late flow: a label with a name goes to the one in front"); nx = z; join(l, z); done = true; return false; }
        }
        if (!optimizing(m) || m.u32(l.p + 0x30) == 0) return false; var j = E.ahead(l);
        if (!j.no && E.always(j) && !j.label().no && j.label() != l && !E.marked(j) && !E.users(l).Any(E.marked)) {
            m.hit("late flow: a label in front of a jump"); if (E.shared(l)) throw new NotImplementedException("FgDoLateFlowOptsOnce: a label with other references"); hand(l, j.label()); return true;
        }
        if (how == 2 && (Tails.ends(l) || Tails.starts(l))) { nx = l; return true; } if (how == 1) throw new NotImplementedException("FgTryEpilogMerge"); return false;
    }
}
