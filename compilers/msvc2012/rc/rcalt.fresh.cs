/// <summary>`new T(args)`.  The front end writes it as a choice: p = operator new(n); r = p ? T::T(p, args) : 0.  The arm with the 0 leaves nothing in the finished code: behind the test p is known to be 0, CleanSsa 1007c5b0 takes the copy away or NColSubsumption 1009ab40 joins it, and a test of r behind the choice is led past
/// itself.  The bytes show `if (p) r = f(p);` with a 0 that r got long before, or `if (p) { r = f(p); if (r) .. }`; in front of the register allocator (NColor 10066390) the source has a jump, two block marks and a copy more, and r begins at another place.  Proof in the bytes: the result of a call,
/// compared with 0 at once and handed to the next call as its first argument</summary>
public static partial class rcalt {
    static readonly Rx MADEBY = re.compile(@"^(v\d+) = (?:\(\w+\))*(?:FUN_\w+|g_\w+|imp_\w+)\("), NOTNULL = re.compile(@"^if \((?:\((?:s8|u8|P)\))*(v\d+) != (?:\(\w+\))*0(?:u?i64)?\) \{$"), BUILT = re.compile(@"^(v\d+) = (?:\(\w+\))*FUN_\w+\((?:\((?:s8|u8|P)\))*(v\d+)[,)]");
    /// <summary>far: a statement or more may stand between the call and the test.  That r is 0 in front of the test is not checked here: where it is not, the text calculates something else and the search does not take it (rcplace.Work.sound)</summary>
    public static Src fresh(Src s, bool far = false) {
        var t = tree(s); bool any = false; var sink = new List<string>();
        foreach (var (L, i0, _) in walk(t).ToLst()) {
            long i = i0; if (i < 0 || i >= L.Count || L[i].line || L[i].e is { Count: > 0 } || L[i].b is not { Count: > 0 } b || NOTNULL.match(L[i].h) is not { } c || !b[0].line || BUILT.match(b[0].h) is not { } f || f.g(2) != c.g(1) || f.g(1) == c.g(1)) continue; string p = c.g(1), r = f.g(1);
            long j = i - 1; while (far && j > 0 && L[j].line && !word(p).Has(L[j].h) && i - j < 4) j--; if (j < 0 || !L[j].line || MADEBY.match(L[j].h) is not { } q || q.g(1) != p) continue; string? T = s.type(r).Item1; if (T is null || !rctype.SIZE.Has(T) || rctype.SIZE[T] != 8) continue;
            string zero = T.StartsWith("P") ? "(P)0i64" : "0i64"; var other = new Lst<Nd>([new Nd($"{r} = {zero};")]);
            if (b.Count == 1) { sink.Add(r); L[i] = new Nd(L[i].h, b, other, "}"); any = true; continue; }
            if (b.Count != 2 || b[1].line || b[1].e is { Count: > 0 } || NOTNULL.match(b[1].h) is not { } d || d.g(1) != r) continue;
            var inner = b[1]; L[i] = new Nd(L[i].h, new Lst<Nd>([b[0]]), other, "}"); L.Insert(i + 1, inner); any = true;
        }
        if (!any) return s; var o = made(s, t); return sink.Count > 0 ? lastzero(o, sink) : o;
    }
    /// <summary>a constant given to v that no reader sees any more is not written</summary>
    static Src lastzero(Src s, List<string> V) {
        foreach (string v in V.Distinct()) {
            var t = tree(s); var fl = new Flow(t); var rx = word(v); var gone = new List<int>();
            for (int k = 0; k < fl.text.Count; k++) {
                if (DEF.match(fl.text[k]) is not { } m || m.g(1) != v || !CONSTANT0.Is(m.g(2)) || fl.@ref[k] is null) continue; bool seen = false; var todo = new Stack<long>(fl.succ[k]); var been = new HashSet<long>();
                while (todo.Count > 0 && !seen) { long n = todo.Pop(); if (!been.Add(n)) continue; string x = fl.text[n]; if (DEF.match(x) is { } a && a.g(1) == v) { if (rx.Has(a.g(2))) seen = true; continue; } if (rx.Has(x)) { seen = true; break; } foreach (long z in fl.succ[n]) todo.Push(z); }
                if (!seen) gone.Add(k);
            }
            if (gone.Count == 0) continue; foreach (int k in gone) { var (L, i, _) = fl.@ref[k]!.Value; L[i] = new Nd("@gone;"); } foreach (var (L, i, _) in walk(t).ToLst().AsEnumerable().Reverse()) if (i < L.Count && L[i].line && L[i].h == "@gone;") L.SetCut(i, i + 1, []); s = made(s, t);
        }
        return s;
    }
}
