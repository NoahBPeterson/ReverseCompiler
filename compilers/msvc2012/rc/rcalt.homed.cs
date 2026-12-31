/// <summary>A variable of the source with a place in the frame that also sits in a register.  RewriteAsGlobregs 100e1f70 gives every read the register until something may have written the place (a call or a store through a pointer when its address is known),
/// and CmdInsertExit 10186800 puts a store (0x519) directly behind each definition whose place is read later on.  The bytes show `mov [rsp+n],eax` and eax used on, and a text with a second variable for the register (`slot = v; if (v)`) calculates the same:
/// but it has one life more in front of the allocator (NColor 10066390), and its store is an ordinary one for the scheduler.  Here the reads of v that see nothing but this store become reads of the place</summary>
public static partial class rcalt {
    /// <summary>whatever may write a place whose address is known: calls, locked instructions, packed stores</summary>
    static readonly Rx EFFECT = re.compile(@"\bFUN_[0-9a-f]+\)?\(|->v\(|\(\*\)\(|\b_(?!mm_)[A-Z_a-z]\w+\(|\b_mm_(?:store|stream|maskmove|prefetch|pause|[lsm]fence|[sg]etcsr|clflush)\w*\(|\bx\d+_\w*\(|\bh\d+\(|\bmem\w+\("), STEPPED = re.compile(@"\+\+|--|[-+*/&|^%]= ");
    /// <summary>is v read in front of everything the statement itself can write?  Without a call yes; with exactly one only as one of its arguments; else the order of the two is open</summary>
    static bool ahead(string x, Rx v) {
        var C = EFFECT.finditer(x).ToList(); if (C.Count == 0) return true; if (C.Count > 1 || x.Contains("(*)(")) return false; int at = (int)C[0].end() - 1, d = 0, end = at;
        for (; end < x.Length; end++) if (x[end] == '(') d++; else if (x[end] == ')' && --d == 0) break; return !v.Has(x[..at]) && !v.Has(x[Math.Min(end + 1, x.Length)..]);
    }
    static readonly Rx HOMED = re.compile(@"^(v\d+)(\.o\d*|\.m(\d+)_\d+_(\d+)\.f)? = ((?:\((?:s8|u8|s4|u4|s2|u2|s1|u1|P|f4|f8)\))*)([av]\d+);$"), CASTS0 = re.compile(@"\((\w+)\)");
    /// <summary>whole: only values that nobody needs any more afterwards (one variable in the source, not two); one: only the place of this name (`v5.o8`)</summary>
    public static Src? homed(Src s, bool whole, string? one = null) {
        var o = s; bool any = false; var been = new HashSet<string>();
        for (int round = 0; round < 80; round++) {
            string? at = o.body.FirstOrDefault(x => !been.Contains(x) && HOMED.match(x) is M m && m.g(1) != m.g(6) && (one is null || m.g(1) + m[2] == one)); if (at is null) break; been.Add(at);
            var q = HOMED.match(at)!; string root = q.g(1), S = root + (q[2] ?? ""), v = q.g(6); if (count(o.body, x => x == at) != 1) continue; string B = "\n".Join(o.body); bool taken = B.Takes(root) || word("&" + root).Has(B) || B.Contains("&" + S); if (B.Takes(v)) continue;
            if (q[2] is null or "" && !taken) continue;                                                                                                          // two plain variables: newest()
            string? U = v[0] == 'v' ? o.type(v) is (string a, false) ? a : null : o.formals().Get(v); if (U is null || !rctype.SIZE.Has(U)) continue; long size = rctype.SIZE[U];
            if (q[4] is { Length: > 0 } z && long.Parse(z) != size || CASTS0.findall(q.g(5) ?? "").Any(c => !rctype.SIZE.Has((string)c) || rctype.SIZE[(string)c] != size)) continue; if (q[2] is null or "" && (o.type(S) is not (string b, false) || !rctype.SIZE.Has(b) || rctype.SIZE[b] != size)) continue;
            var t = tree(o); var fl = new Flow(t); int d = fl.text.FindIndex(x => x == at); if (d < 0) continue; if (sets(v).findall(B).Count != count(o.body, x => defines(x, v)) || o.body.Any(x => STEPPED.Has(x) && re.compile($@"(?:\+\+|--){v}\b|\b{v}(?:\+\+|--| (?:[-+*/&|^%]|<<|>>)= )").Has(x))) continue;      // written inside a condition, or by v++
            var named = word(root); bool kills(string x) => taken && (EFFECT.Has(x) || STORE.Is(x)) || named.Has(x) && System.Text.RegularExpressions.Regex.IsMatch(x, @"(?<![\w&])" + root + @"[\w.]* = (?!=)") && !apart(x, root, q);
            var de = fl.text.Select(x => defines(x, v)).ToLst(); var inn = fl.text.Select(_ => new Set<long>()).ToLst(); Lst<long> todo = [fl.first]; inn[fl.first].Add(-1);
            while (todo.Count > 0) { long k = todo.Pop(); var e = k == d ? new Set<long>([k]) : de[k] || kills(fl.text[k]) ? new Set<long>([-1]) : inn[k]; foreach (long n in fl.succ[k]) if (!(e <= inn[n])) { inn[n].Update(e); todo.Add(n); } }
            var rx = word(v); string to = $"(({U}){S})"; int did = 0, left = 0; for (int k = 0; k < fl.text.Count; k++) {
                if (k == d || fl.@ref[k] is not var (L, i, part)) continue; int j = (int)i; string h = part is 1 ? L[j].z ?? "" : L[j].h; bool def = L[j].line && defines(h, v); string rest = def ? DEF.match(h)!.g(2) : h; if (!rx.Has(rest)) continue; if (!only(inn[k], d) || taken && !ahead(rest, rx)) { left++; continue; }
                if (def) L[j] = new Nd($"{v} = {rx.sub(to, rest)};"); else if (L[j].line) L[j] = new Nd(rx.sub(to, h)); else if (part is 1) L[j].z = rx.sub(to, h); else L[j].h = rx.sub(to, h); did++;
            }
            if (did == 0 || whole && left > 0) continue; if (left == 0 && v[0] == 'v') folded(t, at, v, S, named); if (made(o, t, []) is { } n1) { o = n1; any = true; }
        }
        return any ? o : null;
    }
    /// <summary>One form for a whole text (option placed=1, RC_PLACED=1; off: with it as the default no function more was exact, 2 were nearer and 9 further of 398): a value calculated in the statement in front of its store, whose readers all come before anything can change the place, is the frame variable itself: `S = E; .. S ..` for `v = E; S = v; .. v ..`.  In a register the two calculate the same,
    /// but v is one life more in front of NColor 10066390 and its store no exit store (CmdInsertExit 10186800).  Which of the two the source has is not in the bytes.
    /// The way back is a step of the search (parted)</summary>
    public static Src placed(Src s) {
        var o = s; var been = new HashSet<string>(); for (int n = 0; n < 60; n++) {
            int i = o.body.FindIndex(x => !been.Contains(x) && HOMED.match(x) is M m && m.g(1) != m.g(6) && m.g(6)[0] == 'v'); if (i < 0) return o; string at = o.body[i]; been.Add(at); var q = HOMED.match(at)!; string v = q.g(6);
            if (i == 0 || !o.body[i - 1].StartsWith(v + " = ") || count(o.body, x => x.StartsWith(v + " = ")) != 1) continue; if (homed(o, true, q.g(1) + (q[2] ?? "")) is { } u) o = u;
        }
        return o;
    }
    static readonly Rx FILLED = re.compile(@"^(v\d+(?:\.o\d*|\.m\d+_\d+_\d+\.f)?) = (.*);$");
    /// <summary>the type of a frame variable or of a member of one, as the text declares it</summary>
    static string? kindof(Src s, string S) {
        if (!S.Contains('.')) return s.type(S) is (string a, false) && rctype.SIZE.Has(a) ? a : null; if (re.match(@"^v\d+\.m\d+_([125])_([1248])\.f$", S) is { } m) return (m.g(1) switch { "1" => "s", "2" => "u", _ => "f" }) + m.g(2);
        string root = S[..S.IndexOf('.')], o = S[(S.IndexOf('.') + 1)..]; return s.decl.FirstOrDefault(d => d.EndsWith($" {root};") && d.StartsWith("struct {")) is { } d1 && re.search(@"[{;] (\w+) " + o + ";", d1) is { } k ? k.g(1) : null;
    }
    /// <summary>the other way: what is stored in S gets a variable of its own, and the readers that see only this store read the variable</summary>
    public static Src? parted(Src s, string S) {
        var o = s; if (kindof(s, S) is not { } U) return null; string root = S.Split('.')[0]; string B0 = "\n".Join(s.body); if (!(B0.Takes(root) || B0.Contains("&" + S))) return null; bool any = false; var been = new HashSet<string>(); var place = new Rx(@"(?<![\w&.])(?<!&\()" + re.escape(S) + @"(?![\w.])");
        for (int n = 0; n < 20; n++) {
            string? at = o.body.FirstOrDefault(x => !been.Contains(x) && FILLED.match(x) is M m && m.g(1) == S && !re.compile(@"^(?:\(\w+\))*(?:[av]\d+|-?\d+(?:u?i64|u)?)$").Is(m.g(2))); if (at is null) break; been.Add(at); if (count(o.body, x => x == at) != 1) continue;
            var t = tree(o); var fl = new Flow(t); int d = fl.text.FindIndex(x => x == at); if (d < 0) continue; var named = word(root); bool kills(string x) => EFFECT.Has(x) || STORE.Is(x) || named.Has(x) && System.Text.RegularExpressions.Regex.IsMatch(x, @"(?<![\w&])" + root + @"[\w.]* = (?!=)");
            var inn = fl.text.Select(_ => new Set<long>()).ToLst(); Lst<long> todo = [fl.first]; inn[fl.first].Add(-1); while (todo.Count > 0) { long k = todo.Pop(); var e = k == d ? new Set<long>([k]) : kills(fl.text[k]) ? new Set<long>([-1]) : inn[k]; foreach (long x in fl.succ[k]) if (!(e <= inn[x])) { inn[x].Update(e); todo.Add(x); } }
            string v = o.@new(); int did = 0; for (int k = 0; k < fl.text.Count; k++) {
                if (k == d || fl.@ref[k] is not var (L, i, part) || !only(inn[k], d)) continue; int j = (int)i; string h = part is 1 ? L[j].z ?? "" : L[j].h; string left = L[j].line && FILLED.match(h) is M f ? f.g(1) + " = " : "", rest = h[left.Length..]; if (!place.Has(rest) || !ahead(rest, place)) continue; string to = left + place.sub(v, rest);
                if (L[j].line) L[j] = new Nd(to); else if (part is 1) L[j].z = to; else L[j].h = to; did++;
            }
            if (did == 0) continue; foreach (var (L, i, _) in walk(t).ToLst()) if (L[i].line && L[i].h == at) { L[i] = new Nd($"{v} = ({U})({FILLED.match(at)!.g(2)});"); L.Insert(i + 1, new Nd($"{S} = {v};")); break; }
            o = made(o, t, [$"{U} {v};"]); any = true;
        }
        return any ? o : null;
    }
    /// <summary>steps for the search: every place that is written from a variable, by name, and the forms of `new` and of 16-byte loads for the whole text</summary>
    public static IEnumerable<(string, Alt)> homes(Src s) {
        foreach (string S in s.body.Select(x => HOMED.match(x) is M m && m.g(1) != m.g(6) ? m.g(1) + m[2] : null).OfType<string>().Distinct().Take(60)) { yield return ($"home {S}", q => homed(q, false, S)); yield return ($"home {S}, whole", q => homed(q, true, S)); }
        foreach (string S in s.body.Select(x => FILLED.match(x)?.g(1)).OfType<string>().Distinct().Take(60)) yield return ($"home {S} apart", q => parted(q, S));
        yield return ("home fresh", q => fresh(q) is var u && u.text() != q.text() ? u : null); foreach (string how in new[] { "v", "l", "s", "ls" }) yield return ($"home load16 {how}", q => load16(q, how) is var u && u.text() != q.text() ? u : null);
    }
    /// <summary>a write of another member than this one</summary>
    static bool apart(string x, string root, M q) {
        var w = re.match(@"^" + root + @"(\.o\d*|\.m(\d+)_\d+_(\d+)\.f)? = ", x); if (w is null || w[1] is null or "" || q[2] is null or "") return false; if (q[3] is not { Length: > 0 } a || w[2] is not { Length: > 0 } b) return q[2] != w[1];
        long p = long.Parse(a), n = long.Parse(q[4]), r = long.Parse(b), l = long.Parse(w[3]); return n > 0 && l > 0 && (p + n <= r || r + l <= p);
    }
    /// <summary>`v = X; .. S = v;` with no other reader of v: S = X; at the place of the first</summary>
    static void folded(Lst<Nd> t, string at, string v, string S, Rx named) {
        var rx = word(v); foreach (var (L, i, _) in walk(t).ToLst()) {
            if (!L[i].line || L[i].h != at) continue; for (long k = i - 1; k >= 0; k--) {
                if (L[k].line && defines(L[k].h, v)) { string X = DEF.match(L[k].h)!.g(2); if (rx.Has(X) || lines(t).Count(l => rx.Has(l)) != 2) return; L[k] = new Nd($"{S} = {HOMED.match(at)!.g(5)}({X});"); L.SetCut(i, i + 1, []); return; }
                if (!L[k].line || named.Has(L[k].h) || EFFECT.Has(L[k].h) || STORE.Is(L[k].h)) return;
            }
            return;
        }
    }
}
