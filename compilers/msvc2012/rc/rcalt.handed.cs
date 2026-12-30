/// <summary>A variable that takes over the value of an expanded function.  Source: `int r = inner(x); if (p) r = p->f(r);` with `inner` expanded.  The inliner gives the value a place of its own (ActualsToFormals 10060930), set in every arm of `inner`, and
/// copies it into r.  The allocator joins the two again (NColCombineLifetimes 101475b0), so the bytes show one register; but a joined value keeps the wish of the variable it is joined into (NColBuildInfo: the copy from a fixed register that is found first, and a
/// joined one only gives its own when there is none).  The wish keeps its register free for 15 instructions (NColAddRegPrefRange 101850c0), so with one variable the window lies at the first call and with two at the second, and values in between get
/// another register.  The lifter sees one register and writes one variable; here it becomes two again</summary>
public static partial class rcalt {
    /// <summary>the places where the settings of v so far could have been those of another variable: behind a branch (or a choice of arms) that sets v on every way, when v is set again later in the same list</summary>
    public static Lst<(string name, Alt f)> handed(Src s, string v) {
        var o = new Lst<(string, Alt)>(); var root = parse(s.body); int k = 0; Spans(root, v, (_, _, _) => { int n = k++; o.Add(($"value handed to {v} {n + 1}", s0 => split(s0, v, n))); return false; }); return o;
    }
    static Src? split(Src s0, string v, int n) {
        var s = s0.copy(); int d = s.decl.ToList().FindIndex(x => x.EndsWith($" {v};")); if (d < 0) return null; var root = parse(s.body); int k = 0; bool done = false;
        string w = "v" + (maxOr(re.findall(@"\bv(\d+)\b", "\n".Join(s.body) + "\n" + "\n".Join(s.decl)).Select(x => int64(x)), 0) + 1); var rx = word(v);
        Spans(root, v, (L, from, to) => {
            if (k++ != n) return false; void turn(Lst<Nd> Z) { foreach (var z in Z) { z.h = rx.sub(w, z.h); if (z.b is not null) turn(z.b); if (z.e is not null) turn(z.e); } }
            turn(new Lst<Nd>(L.Skip(from).Take(to - from + 1))); L.Insert(to + 1, new Nd($"{v} = {w};")); return done = true;
        });
        if (!done) return null; s.decl.Insert(d + 1, s.decl[d][..^(v.Length + 1)] + w + ";"); s.body = lines(root); return s;
    }
    /// <summary>calls f for every list and stretch of it that sets v on every way before it reads it, ends with a branch, has no jump, and is followed in the same list by another setting of v; ends when f says true</summary>
    static bool Spans(Lst<Nd> L, string v, Func<Lst<Nd>, int, int, bool> f) {
        var rx = word(v); var set = re.compile($@"^{v} = "); bool has(Nd n) => lines([n]).Any(l => rx.Has(l)); bool sets(Nd n) => lines([n]).Any(l => set.Is(l) || set.match(l) is not null);
        bool full(Nd n) => n.line ? set.match(n.h) is not null && !rx.Has(n.h[(v.Length + 3)..]) || n.h.StartsWith("return") : n.e is not null && n.h.StartsWith("if") && !rx.Has(n.h) && all(n.b!) && all(n.e);
        bool all(Lst<Nd> Z) { foreach (var z in Z) { if (full(z)) return true; if (has(z)) return false; } return false; }
        for (int i = 0; i < L.Count; i++) {
            var n = L[i]; if (!n.block) continue; if (n.b is not null && Spans(n.b, v, f)) return true; if (n.e is not null && Spans(n.e, v, f)) return true;
            if (!n.h.StartsWith("if") || !sets(n)) continue; int from = i; if (!full(n)) { from = -1; for (int j = i - 1; j >= 0; j--) if (has(L[j])) { if (full(L[j])) from = j; break; } if (from < 0) continue; }
            bool again = false; for (int j = i + 1; j < L.Count && !again; j++) again = sets(L[j]); if (!again) continue;
            if (lines(new Lst<Nd>(L.Skip(from).Take(i - from + 1))).Any(l => l.StartsWith("goto ") || l.StartsWith("break;") || l.StartsWith("continue;") || LABLINE.Is(l) || l.Contains("&" + v))) continue; if (f(L, from, i)) return true;
        }
        return false;
    }
}
