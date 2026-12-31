/// <summary>A constant that waits in a register for a later join.  CmdIdentifyImmedCandidates 10067bc0 makes a constant with several readers a candidate of its own; the copy `v = 0` at the end of a way
/// is joined with it (NColSubsumption 1009ab40), so the bytes show one `xor r,r` far in front, read as a number in between (Lift.consts), and nothing at the join.  Written at that far place the variable has ONE definition
/// the later passes know: CleanSsaMdSubstConst 1013f7e0 then writes the register for every later 1- and 2-byte constant.  With the assignment at the join the candidate is defined per branch where both need it,
/// a phi joins the two (CleanSsaCollectLocalInfo 100671c0 knows nothing about a phi), and FgTryHeadMerge 100b4540 pulls the two equal `xor` in front of the branch.  Probe: runs/low/claude/nw/b.cpp; record: the list in front of CleanSsa.
/// The place: behind everything that does not name the variable, into the ways of an `if` when one of them gives it another value</summary>
public static partial class rcalt {
    static readonly Rx CONSTANT0 = re.compile(@"^(?:\((?:[su]\d|P|f\d)\))*-?(?:0x)?[\d.]+(?:e[+-]?\d+)?(?:u?i64|u|f)?$"), SPOT0 = re.compile(@"^L\w*:"), OUTOF = re.compile(@"^(?:goto|break|continue)\b");
    /// <summary>s with every waiting constant of the variables V moved to where it is needed; s itself when there is none.  wide: also in front of a loop or another reader, not only into a join</summary>
    public static Src sunk(Src s, IEnumerable<string> V, bool wide) {
        var t = tree(s); bool any = false; foreach (string v in V.Distinct()) any |= settle(t, v, wide); return any ? made(s, t) : s;
    }
    /// <summary>the assignments of a constant that could stand at a later join as well: [(name, step)].  Without the proof of Lift.plainagain the bytes allow both places</summary>
    public static IEnumerable<(string, Alt)> sinks(Src s) {
        var had = new Dictionary<string, int>();
        foreach (var (L, i, _) in walk(tree(s)).ToLst()) {
            if (!L[i].line || DEF.match(L[i].h) is not { } m || L[i].h.StartsWith("auto ") || !CONSTANT0.Is(m.g(2))) continue; string v = m.g(1); int n = had[v] = had.GetValueOrDefault(v, -1) + 1;
            var R = L.Cut(i + 1).Select(x => x.deepcopy()).ToLst(); int join = 0, over = 0; down(R, L[i], word(v), ref join, ref over); if (join == 0 || i + 1 < L.Count && isif(L[i + 1]) && over == 1) continue;
            yield return ($"later {v}{(n > 0 ? $" #{n}" : "")}", q => {
                var t = tree(q); int k = -1;
                foreach (var (P, j, _) in walk(t).ToLst()) {
                    if (!P[j].line || DEF.match(P[j].h) is not { } a || a.g(1) != v || P[j].h.StartsWith("auto ") || !CONSTANT0.Is(a.g(2)) || ++k != n) continue;
                    var S = P.Cut(j + 1); int x = 0, y = 0; down(S, P[j], word(v), ref x, ref y); if (x == 0) return null; P.SetCut(j, null, S); return made(q, t);
                }
                return null;
            });
        }
    }
    static bool names(Nd n, Rx v) => n.line ? v.Has(n.h) : lines([n]).Any(l => v.Has(l));
    static bool closed(Nd n) => lines([n]).Any(l => SPOT0.Is(l) || OUTOF.Is(l));
    static bool settle(Lst<Nd> L, string v, bool wide) {
        bool some = false; var w = word(v);
        for (long i = 0; i < L.Count; i++) {
            var n = L[i]; if (n.block) { some |= settle(n.b!, v, wide); if (n.e is not null) some |= settle(n.e, v, wide); continue; }
            if (DEF.match(n.h) is not { } m || m.g(1) != v || n.h.StartsWith("auto ") || !CONSTANT0.Is(m.g(2))) continue;
            var R = L.Cut(i + 1).Select(x => x.deepcopy()).ToLst(); int join = 0, over = 0; if (!down(R, n, w, ref join, ref over)) continue;
            if (join == 0 && !(wide && over > 0)) continue;
            L.SetCut(i, null, R); some = true; i--;
        }
        return some;
    }
    /// <summary>puts d into the list where v is needed first; join = ways on which another value takes its place, over = blocks passed</summary>
    static bool down(Lst<Nd> L, Nd d, Rx v, ref int join, ref int over) {
        for (long j = 0; j < L.Count; j++) {
            var n = L[j];
            if (!names(n, v)) {
                if (n.line && LEAVE.Is(n.h) && !OUTOF.Is(n.h)) return true;                       // the function ends here without a look at v
                if (n.line ? SPOT0.Is(n.h) || OUTOF.Is(n.h) : closed(n)) { L.Insert(j, d); return true; }
                if (n.block) over++; continue;
            }
            if (n.line) { if (DEF.match(n.h) is { } m && v.Has(m.g(1)) && !v.Has(m.g(2))) { join++; return true; } L.Insert(j, d); return true; }
            if (!isif(n) || v.Has(cond(n)) || closed(n)) { L.Insert(j, d); return true; }
            int had = join; Lst<Nd> b = new(n.b!.Select(x => x.deepcopy())), e = new((n.e ?? []).Select(x => x.deepcopy())); down(b, d, v, ref join, ref over); down(e, d, v, ref join, ref over);
            if (join == had) { L.Insert(j, d); return true; }
            L[j] = new Nd(n.h, b, e.Count > 0 ? e : null, "}"); over++; return true;
        }
        L.Add(d); return true;
    }
}
