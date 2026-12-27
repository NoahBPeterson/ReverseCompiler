using System;
using System.Collections.Generic;
using System.Linq;
using E = model.FgDoEarlyLateFlowOptsOnce;

namespace model;

/// <summary>FgCodeMotion 10048d90: the final order of the pieces of code. Three walks: code a jump leads to moves up behind the jump; short ends are copied to the jumps that lead there; code that runs into a call that does not come back moves to the end</summary>
public static class FgCodeMotion {
    const int CALL = 0xe, RETURN = 0xf, JUMP = 0x11, SWITCH = 0x13, EXIT = 0x18, BLOCK = 0x19, LABEL = 0x1a;

    public static void run(Mem m) {
        if (m.T(0x1073c) != 0 || m.T(0x107fc) != 0) throw new NotImplementedException("FgCodeMotion with a profile");
        up(m); copy(m); cold(m);
    }
    static bool leads(Tu x) => x.kind == JUMP && !x.label().no;
    /// <summary>FindPrevLabelOrInstr; with `inside` the walk ends at the start of the block (FindPrevLabelOrInstrBB)</summary>
    static Tu before(Tu x, bool inside) { for (x = x.prev; !x.no; x = x.prev) { if (x.instr || x.kind == LABEL) return x; if (inside && x.kind == BLOCK) break; } return x.m.tu(0); }
    /// <summary>MoveRangeBefore 101789e0; nothing happens when the range is empty</summary>
    internal static void shift(Tu place, Tu first, Tu last) {
        var m = place.m; if (last.next == first || place == first) return; Tu a = first.prev, b = last.next, p = place.prev;
        m.w32(a.p + 4, b.p); m.w32(b.p + 0x18, a.p); m.w32(p.p + 4, first.p); m.w32(first.p + 0x18, p.p); m.w32(last.p + 4, place.p); m.w32(place.p + 0x18, last.p);
    }
    static void gone(Tu x) { x.unhook(); x.remove(); }

    /// <summary>FgSafeLocation 10049620: a place where the code does not go on by itself</summary>
    static bool safe(Tu x) => (!E.marked(x) || x.op is 0x54e or 0x54c or 0x548) && x.op != 0x551 && !FlowGraph.on(x);
    /// <summary>FgCanMoveCode 10049530: the place behind which the code between the jump and its goal can go, when the goal stands further down and nothing falls into it</summary>
    static Tu can(Tu x, Tu goal) {
        var m = x.m; Tu none = m.tu(0); if (x.next.kind != LABEL || x.next == goal) return none; var p = E.back(goal); if (p.no || !safe(p)) return none;
        var y = x.next; while (!y.no && y != goal) y = y.next; if (y.no) return none;
        for (y = goal.next; !y.no; y = y.next) {
            if (y.op == 0x59f || y.kind == LABEL && m.u8(E.name(y) + 0x35) is 0x53 or 0x56 && y.kind == LABEL) return none;
            if (y.instr && safe(y)) return y;
        }
        if (m.T(0xdd28) != 0) return none; y = m.last.prev.prev; return y.kind != LABEL ? y : y == goal ? none : y.prev;
    }
    /// <summary>first walk</summary>
    static void up(Mem m) {
        Tu end = m.last, next; for (var x = m.first.next; x != end; x = next) {
            next = x.next; if (x.op is 0x56f or 0x56d or 0x573) throw new NotImplementedException("FgSkipExceptBlock"); if (!leads(x) || E.marked(x)) continue; Tu goal, at;
            if (!E.always(x)) {
                if (!E.always(next) || E.marked(next) || !leads(next)) continue; goal = next.label(); at = can(next, goal);
                if (at.no) {
                    goal = x.label(); at = can(next, goal); if (at.no) { next = next.next; continue; }
                    var other = next.label(); E.turn(x); E.move(x, other); E.move(next, goal); m.hit("motion: jumps exchanged");                       // FgInvertAndSwapBranches 1018eaa0
                }
                x = next; next = x.next;
            } else { goal = x.label(); at = can(x, goal); if (at.no) continue; }
            m.hit("motion: code between a jump and its goal goes behind the goal"); shift(at.next, x.next, goal.prev); gone(x);
            var l = before(goal, false); if (!l.no && l.kind == LABEL && !E.kept(l)) { if (E.shared(l)) { FlowGraph.group(l, goal, l); goal = l; } else FlowGraph.group(l, goal, goal); }
            next = goal.next;
        }
    }

    /// <summary>second walk</summary>
    static void copy(Mem m) {
        bool off = false; Tu end = m.last, next; for (var x = m.first.next; x != end; x = next) {
            next = x.next; if (!leads(x) || E.marked(x)) continue; if (!E.always(x)) { if (E.around(x)) next = x.next; continue; }
            var follow = next; while (follow.op is 0x54e or 0x54c) follow = follow.next; if (E.next(x)) { next = follow; continue; }
            if (tail(m, x, ref off) is { no: false } on) next = on;
        }
    }
    /// <summary>the end the jump leads to takes the place of the jump. Gives the tuple to go on at</summary>
    static Tu tail(Mem m, Tu x, ref bool off) {
        Tu none = m.tu(0), goal = x.label(), last; bool labels = false, speed = m.T(0xdd08) != 0;
        for (last = goal.next; !last.no; last = last.next) {
            if (last.op == 0x517) continue; if (last.instr && last.op is 0 or >= 0x4f5 && last.op != 0x577 && last.instr) return none; if (last.kind is RETURN or JUMP) break; if (last.kind is SWITCH or EXIT) return none;
            if (last.kind == LABEL) { labels = true; if (m.u8(E.name(last) + 0x35) is 0x53 or 0x56) off = true; if (off) return none; }
        }
        if (off || last.no || last == x) return none;
        if (last.kind == JUMP) { if (!E.always(last)) return none; if (last.label().no) { if (last.src.kind != 4) return none; } else if (last.label() == goal) return none; }
        var p = before(goal, true);
        if (!labels && !p.no && E.always(p) && !(leads(p) && p.label() == goal)) { m.hit("motion: the end moves to its jump"); shift(x.next, goal, last); gone(x); return last; }
        long limit = speed ? 20 : 2, size = 0;
        bool leaves(Tu c) => c is { no: false, kind: CALL } && new TailCall(m).check(goal.next, c) is not null;          // LoCheckCallRetToJmp 1016cfe0
        if (!speed && goal.next.op == 0x597 && last.kind == RETURN && (leaves(p) || leaves(before(x, true)))) { limit = 10; m.hit("motion: size, a call that may become a jump"); }
        for (var y = goal.next; ; y = y.next) { if (y.instr) size += Encode.size(m, y); if (size > limit) return none; if (y == last) break; }
        m.hit("motion: the end is copied to its jump"); var at = x; for (var y = goal.next; ; y = y.next) { if (y.kind != LABEL) { var c = new Expr(m).clone(y); if (leads(c)) Flow.hook(c, c.label()); c.after(at); at = c; } if (y == last) break; }
        var on = E.always(at) ? at : at.next; gone(x); return on;
    }

    /// <summary>third walk: what stands between a jump and a call that does not come back goes to the end of the function</summary>
    static void cold(Mem m) {
        long f = m.T(0xdd24); if ((m.u8(f + 0x20) & 0x80) != 0 || Effects.noreturn(m, f) || (m.u32(m.func + 0xe4) & 0x4a00000) != 0) return;
        var end = m.last; while (end.kind != EXIT) end = end.prev; while (end.prev.kind == LABEL) end = end.prev;
        Tu none = m.tu(0), stop = m.label(end.prev, new(m, 0)), jump = none, next;
        for (var x = m.first; x != stop; x = next) {
            next = x.next;
            if (x.kind == CALL && !jump.no && x.src.kind == 4 && x.callee() is var g && g != 0 && ((m.u8(g + 0x20) & 0x80) != 0 || Effects.noreturn(m, g))) {
                var first = jump.next; var l = x.next; while (!l.no && l.kind != LABEL) l = l.next; if (l.no) return; m.hit("motion: code in front of a call that does not come back"); shift(end, first, l.prev);
                if (FlowGraph.on(jump)) { var back = m.label(first.prev, new(m, 0)); var j = m.jump(back, jump); j.op = 0x103; if (!E.next(j) && leads(jump) && !E.always(jump)) E.around(jump); }
                next = jump.next; continue;
            }
            if (x.kind is JUMP or SWITCH or RETURN) jump = x;
        }
    }
}

/// <summary>FgCoalesceLabels 100b2c30</summary>
public static class FgCoalesceLabels { public static void run(Mem m) => FlowGraph.labels(m); }

/// <summary>FgRemoveAllDeadCodeAfterBranchOrReturn 10048c20: what stands behind a jump without condition, a return or a switch, and labels nobody uses, until nothing changes</summary>
public static class FgRemoveAllDeadCodeAfterBranchOrReturn {
    public static void run(Mem m) {
        for (bool again = true; again;) {
            again = false; var end = m.last; Tu next; for (var x = m.first.next; x != end; x = next) {
                next = x.next;
                if (x.kind is 0xf or 0x13 || E.always(x)) { if (E.dead(m, x) != 0) next = x; if (x.op is 0x54e or 0x54c) again |= pretend(x); }
                else if (x.op == 0x59f && x.kind == 0x16) throw new NotImplementedException("a mark for a part of the code");
                else if (x.kind == 0x1a && E.idle(x) && E.back(next) is { no: false } p) next = p;
            }
        }
    }
    /// <summary>FgPretendToRemoveExitGoto 10049500: could the label in front of a way out go if the jumps to it were not there?</summary>
    static bool pretend(Tu x) {
        var m = x.m; do { do x = x.prev; while (!x.no && !x.instr && x.kind != 0x1a); if (x.no) return false; } while (x.kind == 0x14 && x.op == 0x58f && m.u32(m.u32(x.p + 0x28) + 4) == 5);
        if (x.kind != 0x1a) return false; if (m.u32(x.p + 0x30) != 0) throw new NotImplementedException("FgPretendToRemoveExitGoto: a label with jumps"); return !E.kept(x) && m.u32(E.name(x) + 0x3f) == 0;
    }
}
