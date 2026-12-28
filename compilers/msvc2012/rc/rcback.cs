using model;

/// <summary>rcback: the text after the answer of a pass that was asked backwards.  model.ScheduleWhy says which facts in front of the scheduler (Schedule 100bf7e0) make the order of the machine code; here they go into the text:
///   own     accesses that need an order against the other places of the same pointer were made through a pointer of their own (GetShapeAndOffset 10055b00 stops at a named variable: the access gets a base number of its own)
///   moved   of two independent instructions with one weight the earlier one wins (SchAddToReadyList 100e5ea0): its statement stands in front</summary>
public static class rcback {
    /// <summary>an instruction of the list as the text knows it: line (1 = the one with the function's name), distance from the pointer, written or read; line 0: none</summary>
    public sealed record At(long line, long disp, bool write, bool memory);
    /// <summary>one change: what, the two instructions it names, the accesses it is about</summary>
    public sealed record Change(string what, At a, At b, Lst<At> group);
    /// <summary>one stretch of the scheduler: the changes of which each is enough; or those that are needed together</summary>
    public sealed class Stretch { public Lst<Change> any = [], all = []; public long size; }

    /// <summary>the scheduler asked backwards for a text that has the instructions of the function in another order; null = nothing can be said (other instructions), empty = the order is right</summary>
    public static Lst<Stretch>? order(string text, IEnumerable<string> flags, rccmp.Res r) {
        static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop"); var O = r.O!.Where(g => !filler(g)).ToList(); var G = r.G!.Where(g => !filler(g)).ToList(); if (O.Count != G.Count) return null;
        var where = new Dictionary<string, Queue<int>>(); for (int i = 0; i < G.Count; i++) { if (!where.TryGetValue(G[i].key, out var q)) where[G[i].key] = q = new(); q.Enqueue(i); }
        var to = O.Select(g => where.TryGetValue(g.key, out var q) && q.Count > 0 ? q.Dequeue() : -1).ToList(); if (to.Contains(-1)) return null; Lst<Stretch>? found = null;
        var t = new rctrace.Tracer(); bool done = false;
        t.on(0x100bf7e0, (q, c) => {
            if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true;
            try {
                var keep = m.mark(); Schedule.run(m); LoFinalRunAtEnd.run(m); var L = m.list().Where(x => x.instr).Select(x => x.p).ToList(); m.reset(keep); if (L.Count != O.Count) return 1;
                var rank = new Dictionary<long, long>(); for (int i = 0; i < L.Count; i++) rank[L[i]] = to[i]; var w = new ScheduleWhy(m, rank); w.run(); found = [];
                At at(long p) { var x = m.tu(p); var o = x.dsts().Where(z => z.kind == 6).Cast<Tu?>().FirstOrDefault(); bool st = o is not null; o ??= x.srcs().Where(z => z.kind == 6).Cast<Tu?>().FirstOrDefault(); return new(x.line, o?.disp ?? 0, st, o is not null); }
                Change of(ScheduleWhy.Fact f) => new(f.what, at(f.a), at(f.b), new(f.group.Select(at)));
                foreach (var z in w.answers) found.Add(new Stretch { any = new(z.alone.Select(of)), all = z.solved ? new(z.facts.Select(of)) : [], size = z.size });
            } catch (Exception e) when (e is NotImplementedException or MemoryError) { }
            return 1;
        }, (q, c, s) => { });
        t.run(text, new Lst<string>(flags), timeout: 60); return found;
    }

    static long row(Src s, long line) => line - 2 - s.decl.Count is var i && i >= 0 && i < s.body.Count ? i : -1;
    /// <summary>the accesses of the group go through a new pointer</summary>
    static Src? own(Src s, Lst<At> group) {
        var A = rcsched.accesses(s); var J = new Lst<long>(); string? v = null;
        foreach (var g in group) {
            long i = row(s, g.line); if (i < 0) return null; var C = range(A.Count).Where(k => A[k].Item1 == i && !J.Contains(k)).ToLst(); var E = C.Where(k => A[k].Item6 == g.disp && A[k].Item4 == g.write).ToLst(); if (E.Count == 0) E = C.Where(k => A[k].Item6 == g.disp).ToLst();
            if (E.Count == 0 && C.Count(k => A[k].Item4 == g.write) == 1) E = C.Where(k => A[k].Item4 == g.write).ToLst(); if (E.Count == 0) return null; long j = E[0]; if (A[j].Item7 is null || v is not null && A[j].Item7 != v) return null; v = A[j].Item7; J.Add(j);
        }
        long c = J.Min(j => A[j].Item6), first = J.Min(j => A[j].Item1), end = J.Max(j => A[j].Item1); if (c == 0 || range(first, end).Any(i => s.body[i].StartsWith(v + " = ")) || s.body[first].StartsWith("} else")) return null;
        var o = s.copy(); string w = o.@new(); o.decl.Add($"P {w};"); foreach (long j in sorted(J, j => (-A[j].Item1, -A[j].Item2))) { var a = A[j]; string b = o.body[a.Item1]; o.body[a.Item1] = b.Cut(null, a.Item2) + (a.Item6 != c ? $"((s8){w} + {a.Item6 - c}i64)" : "(s8)" + w) + b.Cut(a.Item3); }
        o.body.Insert(first, $"{w} = (P)((s8){v} + {c}i64);"); return o;
    }
    public static Src? write(Src s, Change c) => c.what switch {
        "own" => own(s, c.group), "tied" => own(s, [c.b]) ?? own(s, [c.a]),
        "moved" => row(s, c.a.line) is var i && row(s, c.b.line) is var j && i >= 0 && j >= 0 && i != j ? rcsched.moved(i, j)(s) : null, _ => null };

    /// <summary>texts made after the answers: in each every stretch gets one of the changes that are enough for it (the last stretch first, so that the lines of the others stay)</summary>
    public static Lst<string> texts(string text, Lst<Stretch> S, long most = 12) {
        Lst<string> T = []; var s0 = new rcread.Src(text); long widest = S.Select(z => z.any.Count).DefaultIfEmpty(0).Max();
        // every change as a text of its own first: only those that can be written count
        var U = S.Select(z => new Lst<Change>((z.any.Count > 0 ? z.any : z.all).Where(c => write(s0, c) is not null))).ToList(); if (U.All(u => u.Count == 0)) return T;
        for (long n = 0; n < Math.Max(1, widest) && T.Count < most; n++) {
            var s = s0; foreach (var (z, u) in S.Zip(U).OrderByDescending(q => q.Second.Count == 0 ? 0 : Math.Max(q.Second[0].a.line, q.Second[0].b.line))) { if (u.Count == 0) continue; foreach (var c in z.any.Count > 0 ? [u[Math.Min(n, u.Count - 1)]] : u) { var before = s; s = shifted(s0, s, c) ?? before; } }
            string t = s.text(); if (t != text && !T.Contains(t)) T.Add(t);
        }
        return T;
    }
    /// <summary>a change written against the first text, put into one that has changed below it: declarations moved the lines</summary>
    static Src? shifted(Src s0, Src s, Change c) { long d = s.decl.Count - s0.decl.Count; At up(At a) => a.line == 0 ? a : a with { line = a.line + d }; return write(s, new Change(c.what, up(c.a), up(c.b), new(c.group.Select(up)))); }
}
