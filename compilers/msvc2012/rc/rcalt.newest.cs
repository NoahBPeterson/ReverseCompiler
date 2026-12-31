/// <summary>Which of two variables with the same value is read.  Behind `w = v;` both hold the same value until one of them is written, so the calculated values do not tell which one the source reads there.  The register does not always tell either: NColSubsumption 1009ab40 joins
/// w with v when their lives do not meet.  But they meet when v is read behind a later write of w, and stay apart then; a text that goes on reading v next to w makes two lives where the source has one (counted on 245 known functions of 120 to 900 bytes, a test set:
/// a copy whose source is read again stands in 27 % of the wrong texts and in 5 % of the exact ones).  Not verified in the code beyond the routines named</summary>
public static partial class rcalt {
    static readonly Rx SAMEAS = re.compile(@"^(v\d+) = ((?:\((?:s8|u8|s4|u4|s2|u2|s1|u1|P)\))*)([av]\d+);$");
    /// <summary>the reads of v behind a copy `w = v` that see nothing but this copy become reads of w. merge 0: only that; 1: a parameter that nobody reads any more behind its copy is the variable itself; 2: every such v</summary>
    public static Src? newest(Src s, int merge, string? one = null) {
        var o = s; bool any = false; var been = new HashSet<string>();
        for (int round = 0; round < 60; round++) {
            string? at = o.body.FirstOrDefault(x => SAMEAS.match(x) is M m && m.g(1) != m.g(3) && (one is null || m.g(1) == one) && !been.Contains(x)); if (at is null) break; been.Add(at);
            var q = SAMEAS.match(at)!; string w = q.g(1), v = q.g(3); if (count(o.body, x => x == at) != 1) continue; string B = "\n".Join(o.body); if (B.Takes(w) || B.Takes(v)) continue;
            string? U = v[0] == 'v' ? o.type(v) is (string a, false) ? a : null : o.formals().Get(v), T = o.type(w) is (string b, false) ? b : null; if (U is null || T is null || !rctype.SIZE.Has(U) || !rctype.SIZE.Has(T) || rctype.SIZE[U] != rctype.SIZE[T]) continue;
            var t = tree(o); var fl = new Flow(t); int d = fl.text.FindIndex(x => x == at); if (d < 0) continue; if (sets(v).findall(B).Count != count(o.body, x => defines(x, v)) || sets(w).findall(B).Count != count(o.body, x => defines(x, w))) continue;       // written inside a condition
            // what reaches: this copy, or another write of one of the two
            var de = fl.text.Select(x => defines(x, v) || defines(x, w)).ToLst(); var inn = fl.text.Select(_ => new Set<long>()).ToLst(); Lst<long> todo = [fl.first]; inn[fl.first].Add(-1);
            while (todo.Count > 0) { long k = todo.Pop(); var e = de[k] ? new Set<long>([k]) : inn[k]; foreach (long n in fl.succ[k]) if (!(e <= inn[n])) { inn[n].Update(e); todo.Add(n); } }
            var rx = word(v); string to = T == U ? w : $"(({U}){w})"; bool did = false; for (int k = 0; k < fl.text.Count; k++) {
                if (k == d || !only(inn[k], d) || fl.@ref[k] is not var (L, i, part)) continue; int j = (int)i;
                if (L[j].line) { string h = L[j].h; if (SAMEAS.Is(h)) continue; if (defines(h, v) || defines(h, w)) { var m = DEF.match(h); if (m is null || !rx.Has(m.g(2))) continue; L[j] = new Nd($"{m.g(1)} = {rx.sub(to, m.g(2))};"); did = true; } else if (rx.Has(h)) { L[j] = new Nd(rx.sub(to, h)); did = true; } }
                else if (part is null or 0) { if (rx.Has(L[j].h)) { L[j].h = rx.sub(to, L[j].h); did = true; } } else if (L[j].z is string z && rx.Has(z)) { L[j].z = rx.sub(to, z); did = true; }
            }
            var n1 = did ? made(o, t, []) : o; if (n1 is null) continue; if (did) { o = n1; any = true; }
            if (merge > (v[0] == 'a' ? 0 : 1) && count(o.body, x => rx.Has(x)) == (v[0] == 'a' ? 1 : 2) && own(w, v)(o) is { } z1) { o = z1; any = true; }
        }
        return any ? o : null;
    }
}
