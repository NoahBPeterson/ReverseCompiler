using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace model;

/// <summary>The optimizer asked backwards for a value kept or read again (GoptOptimizeBlock 1005a0d0,
/// GoptRehashValue 101568c0, GoptRehashExpr 10156b40, GoptCanCopyValue 1010f280, GoptSingleUseCopyProp 1010c770).
///
/// Sweep 2 (TLS+0xde58) shares every pure expression whose result is still known (`Sweep.shared`:
/// `d.kind is 1 or 2`, `entry(d.sym) != 0`, `known(d.sym)`, `mark(x) != CHEAP`), and sweeps 1 and 2
/// re-name values behind copies (`Sweep.names` / `Sweep.copies`).  Which of those decisions fired depends
/// on source forms that the bytes no longer show: a variable of its own or the expression written again,
/// a value kept across several uses, or a copy that is too cheap to share.
///
/// Given the reader's candidate C++ text, its compiled instructions and the target instructions, this
/// module maps remaining row differences to source lines and proposes the text changes that flip those
/// gates.  Every proposal is compiled with the real compiler and scored against the target; only
/// improvements are returned, ranked by row gain.
///
///   - share_expr   : two identical pure expressions -> one variable used at both places (Sweep.shared)
///   - unshare_expr : a named local `v = E` used once -> the expression E repeated at its use
///                    (GoptSingleUseCopyProp 1010c770 / Sweep.names)
///   - kept         : a value read again after a call or store -> address taken so it must be reloaded
///                    (GoptOptimizeBlock 1005a0d0 / MscConvertVolatileOps)
///   - join_var     : two variables with the same definition -> one variable (Sweep.copies)
/// </summary>
public sealed class OptWhy {
    public sealed record Proposal(string name, string gate, long rows, string text);

    static readonly Regex DEF = new(@"^(\s*)([av]\d+) = (.+);\s*$", RegexOptions.Compiled);
    static readonly Regex VAR = new(@"(?<![\w.&])([av]\d+)\b(?!\.)", RegexOptions.Compiled);
    static readonly Regex PURE_EXPR = new(@"^[+\-*/%&|^<>~]?[\w\s+\-*/%&|^<>~().]+$", RegexOptions.Compiled);

    static bool filler(rccmp.GI g) => g.mn == "int3" || g.mn.StartsWith("nop");

    static bool pure(string rhs) =>
        PURE_EXPR.IsMatch(rhs) && !rhs.Contains('(') && !rhs.Contains('=') &&
        !Regex.IsMatch(rhs, @"\b(?:volatile|__asm|new|delete)\b");

    /// <summary>Line numbers of the candidate text that appear in a differing stretch.</summary>
    static HashSet<long> diffLines(Lst<rccmp.GI> want, rccmp.Res r) {
        var D = new HashSet<long>();
        if (r.G is null || r.O is null) return D;
        var G = new Lst<rccmp.GI>(want.Where(g => !filler(g)));
        var O = new Lst<rccmp.GI>(r.O.Where(g => !filler(g)));
        foreach (var (tag, i1, i2, j1, j2) in rccmp.align(G, O)) {
            if (tag == "equal") continue;
            for (long j = Math.Max(0, j1 - 2); j < Math.Min(O.Count, j2 + 2); j++)
                if (O[(int)j].line is long ln && ln > 0) D.Add(ln);
        }
        return D;
    }

    /// <summary>Text-level mutations that undo one optimizer decision, at lines that differ from the target.</summary>
    public static List<(string name, string gate, string text)> alternatives(string text, rccmp.Res r) {
        var A = new List<(string, string, string)>();
        if (r.G is null || r.ok != true) return A;
        var D = diffLines(r.G, r);
        if (D.Count == 0) return A;
        string[] ln = text.Split('\n');
        bool near(long line) => D.Any(d => Math.Abs(d - line) <= 2);

        var defs = new List<(int i, string indent, string v, string rhs)>();
        for (int i = 0; i < ln.Length; i++) {
            var m = DEF.Match(ln[i]);
            if (m.Success) defs.Add((i, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value.Trim()));
        }

        // 1. share_expr: the same pure expression appears in two lines near a difference
        var byRhs = new Dictionary<string, int>();
        foreach (var (i, indent, v, rhs) in defs) {
            if (!pure(rhs) || !near(i + 1)) continue;
            if (byRhs.TryGetValue(rhs, out int j)) {
                var res = new List<string>(ln);
                string nv = "vS" + i;
                string lhsI = DEF.Match(ln[i]).Groups[2].Value;
                string lhsJ = DEF.Match(ln[j]).Groups[2].Value;
                res[j] = $"{DEF.Match(ln[j]).Groups[1].Value}{lhsJ} = {nv};";
                res[i] = $"{indent}{lhsI} = {nv};";
                res.Insert(Math.Min(i, j), $"{indent}{nv} = {rhs};");
                A.Add(($"share_expr {rhs.Cut(0, 40)}", "GoptOptimizeBlock 1005a0d0 (Sweep.shared)", string.Join("\n", res)));
            } else byRhs[rhs] = i;
        }

        // 2. unshare_expr: a named local defined by a pure expression and used a few times near a difference
        foreach (var (i, indent, v, rhs) in defs) {
            if (!pure(rhs) || !near(i + 1)) continue;
            var uses = new List<int>();
            for (int k = i + 1; k < ln.Length; k++)
                if (VAR.IsMatch(ln[k]) && VAR.Matches(ln[k]).Any(m => m.Groups[1].Value == v)) uses.Add(k);
            if (uses.Count is < 1 or > 3) continue;
            int u = uses[0];
            if (DEF.Match(ln[u]) is { Success: true } du && du.Groups[3].Value.Contains(v)) continue;
            var res = new List<string>(ln);
            res[u] = VAR.Replace(ln[u], m => m.Groups[1].Value == v ? $"({rhs})" : m.Value);
            res.RemoveAt(i);
            A.Add(($"unshare_expr {v}", "GoptSingleUseCopyProp 1010c770 (Sweep.names)", string.Join("\n", res)));
        }

        // 3. kept: take the address of a named local so the sweep cannot propagate or delete it
        foreach (var (i, indent, v, rhs) in defs) {
            if (!near(i + 1) || rhs.Length > 60) continue;
            var res = new List<string>(ln);
            res.Insert(i + 1, $"{indent}(void)&{v};");
            A.Add(($"kept {v}", "GoptOptimizeBlock 1005a0d0 (Sweep.shared / GoptCanCopyValue 1010f280)", string.Join("\n", res)));
        }

        // 4. join_var: two variables defined from the same RHS within a few lines
        for (int k = 0; k < defs.Count; k++)
            for (int h = k + 1; h < Math.Min(defs.Count, k + 5); h++) {
                var (i, _, v1, r1) = defs[k];
                var (j, _, v2, r2) = defs[h];
                if (r1 != r2 || !pure(r1) || !near(i + 1) || !near(j + 1)) continue;
                var res = ln.Select(x => Regex.Replace(x, $@"\b{v2}\b", v1)).ToList();
                res.RemoveAt(j);
                A.Add(($"join_var {v1} {v2}", "Sweep.copies / GoptCanCopyValue 1010f280", string.Join("\n", res)));
            }
        return A;
    }

    /// <summary>Up to `budget` proposals, taking turns between the gates so one kind cannot crowd out the others.</summary>
    static List<(string name, string gate, string text)> choose(List<(string name, string gate, string text)> A, long budget) {
        if (A.Count <= budget) return A;
        var by = A.GroupBy(x => x.name.Split(' ')[0]).Select(g => g.ToList()).ToList();
        var pick = new List<(string, string, string)>();
        for (int i = 0; pick.Count < budget; i++) {
            bool any = false;
            foreach (var g in by) if (i < g.Count) { pick.Add(g[i]); any = true; if (pick.Count >= budget) break; }
            if (!any) break;
        }
        return pick;
    }

    /// <summary>Compile up to `budget` proposals with the real compiler and return those that move closer, ranked.</summary>
    public static List<Proposal> ask(string text, Lst<string> flags, long va, long size, rccmp.Res r, long budget = 40) {
        var A = choose(alternatives(text, r), Math.Max(0, budget));
        if (A.Count == 0) return [];
        var items = new Lst<(Val, string, long, long)>(A.Select((x, k) => ((Val)(long)k, x.text, va, size)));
        var done = rcbatch.run(items, flags);
        long top = rcread.dist(r);
        var P = new List<Proposal>();
        for (int k = 0; k < A.Count; k++) {
            if (!done.TryGet((Val)(long)k, out var q) || q is null || rcread.dist(q) >= top) continue;
            P.Add(new Proposal(A[k].name, A[k].gate, q.rows, A[k].text));
        }
        return P.OrderBy(p => p.rows).ToList();
    }

    /// <summary>When the optimizer has nothing to say (`RC_OPTWHY=0`), or when the text already matches, ask nothing.</summary>
    static readonly bool ON = env("RC_OPTWHY") != "0";
    /// <summary>Texts compiled in one question to the optimizer (`RC_OPTWHY_BUDGET`).</summary>
    static readonly long BUDGET = long.Parse(env("RC_OPTWHY_BUDGET") ?? "24");

    /// <summary>[(name, text)]: the best texts that undo one optimizer decision, empty when the text already matches.
    /// Called by the reader's search next to `rcobjs.texts` and `rcback.steps`, with the same shape:
    /// every proposal is compiled against the target and only strict improvements are returned.</summary>
    public static Lst<(string name, string text)> texts(string t, Lst<string> flags, long va, long size, rccmp.Res r, long budget = 0) {
        var o = new Lst<(string, string)>();
        if (!ON || r.ok != true || r.G is null || r.rows <= 0 || r.rows >= (1 << 20)) return o;
        try {
            var seen = new HashSet<string>();
            // only clear gains: a one-row wobble costs more in search diversity than it gives
            foreach (var p in ask(t, flags, va, size, r, budget > 0 ? budget : BUDGET).Where(p => p.rows <= r.rows - 2).Take(2))
                if (seen.Add(p.text)) o.Add(("optwhy " + p.name, p.text));
        } catch (Exception) { return []; }
        return o;
    }
}
