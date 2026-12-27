namespace scripts;

/// <summary>fparent: every function with C++ exception tables -> the cleanup pieces and catch pieces it owns; how many functions of the index they are (writes data/ehparent.json)</summary>
public static class fparent {
    public static void main(Lst<string> argv) {
        var A = Json.obj(rcpath.in_project("local/f4check/function_index.json")).List("functions").Select(f => f.As<Obj>()!).ToDict(f => f["address"].IsStr ? int64(f.Str("address"), 16) : f.Long("address"), f => f);
        double t0 = time(); Dict<long, Lst<(long size, long va, string kind, long k)>> P = new(); var C = new Counter<string>(); Dict<long, rceh.Info> par = new();
        foreach (var (va, f) in A.Items) {
            rceh.Info? i;
            try { i = rceh.info(va); } catch (Exception e) { C["bug " + errname(e)] += 1; continue; }
            if (i is null) continue;
            par[va] = i;
            foreach (var (k, (_, act)) in enumerate(i.states))
                if (act != 0) P.SetDefault(act, () => []).Add((f.Long("size"), va, "cleanup", k));
            foreach (var (q, (_, _, _, hs)) in enumerate(i.tries))
                foreach (var h in hs) P.SetDefault(h.Item4, () => []).Add((f.Long("size"), va, "catch", q));
        }
        var (K, S, kinds) = (new Counter<(string, string)>(), new Counter<(string, bool)>(), new Counter<string>());
        foreach (var (v, L) in P.Items) {
            string k = L[0].kind; K[(k, A.Has(v) ? "in the index" : "not in the index")] += 1; S[(k, L.Count > 1)] += 1;
            if (A.Has(v)) kinds[A[v].Str("kind")] += 1;
        }
        print(F("%d functions, %d with tables, %.0f s", A.Count, par.Count, time() - t0)); print(dict(C.Items)); print(dict(K.Items)); print("used by several parents:", dict(S.Items));
        print(kinds.Count > 0 ? "Counter(" + repr(dict(kinds.MostCommon())) + ")" : "Counter()");
        long n = 0; Lst<string> other = [];
        foreach (var (va, f) in A.Items) {
            if (P.Has(va) || f.Long("size") > 200) continue;
            Bytes b;
            try { b = rcpe.image().read(va, 9); } catch (Exception) { continue; }
            if (b.Cut(null, 2) == new Bytes([0x40, 0x55]) && b.Cut(2, 5) == new Bytes([0x48, 0x83, 0xec]) && b.Cut(6, 9) == new Bytes([0x48, 0x8b, 0xea])) { n += 1; other.Add(hex(va)); }
        }
        print("functions that look like a piece but have no parent:", n, other.Cut(null, 6));
        Json.dump(new Obj(P.Items.Select(q => { var m = min(q.v); return (F("0x%x", q.k), Val.Of(new Tup(F("0x%x", m.va), m.kind, m.k, (long)q.v.Count))); })), rcpath.in_project("data/ehparent.json"));
    }
}
