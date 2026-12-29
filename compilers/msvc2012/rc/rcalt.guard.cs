/// <summary>rcalt, code the source wrote several times and the late flow optimizer joined whole.
///
/// FgDoCommonTailMerge 100b4e10 (equal whole blocks, any size) and FgTryTailMerge 100b6d60 run behind the register allocator, so the bytes show one copy.  The allocator still saw all of them:
/// NColPrioritizeCandidates 10184d70 (step 3a, NColAddRegPrefRange 101850c0) keeps the register of a parameter or of a call's result free for 15 tuples behind the copy out of it, counted in the list with every
/// copy, and each copy of a use adds to the priority.  A value that starts behind the guard's `return 0` can take `rcx` or `xmm0` where the same value without the guard in front of it cannot.</summary>
public static partial class rcalt {
    /// <summary>a condition cut at its outermost `op` ("&&" or "||"); one part when there is none</summary>
    public static Lst<string> tops(string c, string op) {
        while (c.StartsWith('(') && match(c, 0) == c.Length - 1) c = c.Cut(1, -1);
        Lst<string> R = []; long d = 0; int a = 0;
        for (int i = 0; i + 1 < c.Length; i++) {
            char x = c[i];
            if (x is '(' or '[') d++;
            else if (x is ')' or ']') d--;
            else if (d == 0 && (x == ',' || x == '?')) return [c];
            else if (d == 0 && c.AsSpan(i).StartsWith(op)) { R.Add(c[a..i].Trim()); a = i + 2; i++; }
            else if (d == 0 && op == "&&" && c.AsSpan(i).StartsWith("||")) return [c];
        }
        R.Add(c[a..].Trim());
        return R;
    }

    static bool labelled(Lst<Nd> L) => any(lines(L), x => LABELLED.Is(x));
    static readonly Rx LABELLED = re.compile(@"^L\d+:");

    /// <summary>is `if (C) { B } return X;` a test that could have been the guard `if (!C) return X;`</summary>
    public static bool canguard(Lst<Nd> L, long i, Nd? up) {
        var n = L[i]; var y = i + 1 < L.Count ? L[i + 1] : up;
        return isif(n) && n.e is null && y is { line: true } && LEAVE.Is(y.h) && n.b!.Count > 0 && !(n.b.Count == 1 && n.b[0].line && JUMP.Is(n.b[0].h));
    }
    static void guarded(Lst<Nd> L, long i, Nd? up, bool each) {
        var n = L[i]; var y = i + 1 < L.Count ? L[i + 1] : up!; Lst<Nd> A = [];
        foreach (string c in each ? tops(cond(n), "&&") : [cond(n)]) A.Add(new Nd(iff(deny(c)), [new Nd(y.h)], null, "}"));
        A.Extend(n.b!);
        if (i + 1 >= L.Count && !jumps(n.b!)) A.Add(new Nd(y.h));
        L.SetCut(i, i + 1, A);
    }
    /// <summary>`if (C) { B } return X;` -> `if (!C) return X; B return X;`; each: one guard for every part of `A && B`</summary>
    public static Alt guard((string, long) k, bool each) => placed(k, canguard, (s, w) => {
        guarded(w.L, w.i, w.up, each);
        return made(s, w.t);
    });
    /// <summary>every such test, from the outside in</summary>
    public static Src? guards(Src s) {
        var t = tree(s); bool hit = false;
        foreach (long _ in range(12)) {
            var w = walk(t).Where(q => !q.L[q.i].line && canguard(q.L, q.i, q.up)).Select(q => ((Lst<Nd>, long, Nd?)?)q).FirstOrDefault();
            if (w is not var (L, i, up)) break;
            guarded(L, i, up, true); hit = true;
        }
        return hit ? made(s, t) : null;
    }

    /// <summary>is `if (A || B) S` short enough to have been two tests with the same arm</summary>
    public static bool cantwice(Lst<Nd> L, long i, Nd? up) => isif(L[i]) && L[i].b!.Count > 0 && lines(L[i].b!).Count <= 12 && !labelled(L[i].b!) && tops(cond(L[i]), "||").Count > 1;
    /// <summary>`if (A || B) S else E` -> `if (A) S else if (B) S else E`: the allocator sees two arms, the bytes show one (FgDoCommonTailMerge 100b4e10)</summary>
    public static Alt twice((string, long) k) => placed(k, cantwice, (s, w) => {
        var (t, L, i, _) = w; var n = L[i]; var C = tops(cond(n), "||"); var E = n.e;
        for (long j = C.Count - 1; j >= 0; j--) {
            var q = new Nd(iff(C[j]), new(n.b!.Select(x => x.deepcopy())), E, "}");
            if (j == 0) L[i] = q; else E = [q];
        }
        return made(s, t);
    });
}
