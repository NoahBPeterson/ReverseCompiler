/// <summary>texts with a local object whose address was taken</summary>
public static partial class rcalt {
    static readonly Rx VOLCELL = re.compile(@"^volatile s8 (v\d+);$"), LOCKLINE = re.compile(@"_Interlocked|\bvolatile\b");
    /// <summary>`volatile s8 c; .. c = v;` with v kept in its register over all of it: an object of a class with one member (an iterator) whose address was taken.  ComputeAddressTaken 1010be60 sees the address as an operand;
    /// ComputeReachesAndAliases 101ca080 lets a volatile access (a locked instruction) read every symbol whose address was taken, whether the address leaves the function or not; so GdfRemoveDeadStores 1009ea20 and RewriteAsGlobregs
    /// 100e1f70 leave the last stores, and the readers get the value from the register.  Each of these objects has a cell of its own, and the allocator serves them before the whole numbers (NColPrioritizeCandidates 10184d70).
    /// (`_mm_mfence` has only the ordinary globals in its set, so it is no such instruction.)  Condition: every store into the cell takes the same v, a locked instruction can follow, the first store stands on every way to the readers and steps behind it.  What v was in front of it is another value (`i = begin()`).
    /// names gets the variables that are objects now.  Option itr: "0" off</summary>
    // probe: runs/low/claude/pr/f10.txt (0x14045a220: struct with its address taken 0 rows, a plain variable with its address taken 78, volatile 109)
    public static Src byref(Src s, Set<string> names) {
        foreach (string d in s.decl.ToLst()) {
            if (VOLCELL.match(d) is not M m) continue;
            string c = m.g(1); var rc = word(c); var K = s.body.Where(y => rc.Has(y)).ToLst(); string? v = null; bool ok = K.Count > 0;
            foreach (string y in K) if (re.match($@"^{c} = (?:\(s8\))?(v\d+);$", y) is M q && (v is null || v == q.g(1))) v = q.g(1); else ok = false;
            if (!ok || v is null || s.type(v) is not (string T, false) || T is not ("P" or "s8" or "u8") || s.body.Any(y => y.Takes(v)) || s.decl.Count(y => word(v).Has(y)) != 1) continue;
            var tree = parse(s.body); var fl = new Flow(tree); var rv = word(v); long n = fl.text.Count; string set = $"{v} = ";
            Set<long> walk(IEnumerable<long> from, long stop) { var seen = new Set<long>(); var todo = new Lst<long>(from); while (todo.Count > 0) { long k = todo.Pop(); if (k == stop || seen.Has(k)) continue; seen.Add(k); foreach (long z in fl.succ[k]) todo.Add(z); } return seen; }
            var S = range(n).Where(k => fl.@ref[k] is not null && rc.Has(fl.text[k])).ToLst();
            long s0 = next(S.Where(k => walk([fl.first], k) is var w && !S.Any(z => z != k && w.Has(z))), -1L); if (s0 < 0) continue;
            var front = walk([fl.first], s0); var behind = walk(fl.succ[s0], -1); if (!behind.Any(k => LOCKLINE.Has(fl.text[k]) && !rc.Has(fl.text[k]))) continue;
            // a round that comes back to the front may only set v anew there
            if (range(n).Any(k => front.Has(k) && behind.Has(k) && rv.Has(fl.text[k]) && !(fl.text[k].StartsWith(set) && !rv.Has(fl.text[k].Cut(set.Length, null))))) continue;
            // the cell holds what the register holds: every step of v behind the first store is stored before the locked instruction
            var steps = range(n).Where(k => !front.Has(k) && fl.@ref[k] is not null && fl.text[k].StartsWith(set)).ToLst(); if (steps.Any(k => !walk(fl.succ[k], -1).Any(z => S.Contains(z)))) continue;
            bool cut = range(n).Any(k => front.Has(k) && rv.Has(fl.text[k])); if (!cut) continue;
            string o = s.@new(); foreach (long k in range(n)) {
                if (fl.@ref[k] is null) continue; string x = fl.text[k];
                if (k == s0) fl.write(k, $"{o}.o = {v}; {o}p = &{o};"); else if (rc.Has(x)) fl.write(k, ""); else if (!front.Has(k) && rv.Has(x)) fl.write(k, rv.sub(_ => o + ".o", x));
            }
            var t = s.copy(); t.body = new(lines(tree).Where(y => y != "")); t.decl[t.decl.Index(d)] = $"struct {{ {T} o; }} {o};"; t.decl.Add($"void* {o}p;"); names.Add(v); names.Add(o); s = t;
        }
        return s;
    }

    static readonly Set<string> SCALARS = new(["s8", "u8", "P", "s4", "u4", "s2", "u2", "s1", "u1"]);
    static readonly Rx SIMPLESET = re.compile(@"^v\d+(?:\.\w+)* = ");
    /// <summary>the locals with their address taken that x is a copy of: `x = (P)c;`</summary>
    public static Lst<string> cellsof(Src s, string x) {
        var L = new Lst<string>(); foreach (string y in s.body) if (re.match($@"^{x} = (?:\(\w+\))?(v\d+);$", y) is M m && !L.Contains(m.g(1)) && s.body.Any(z => re.search($@"&{m.g(1)}\b(?!\.)", z) is not null)) L.Add(m.g(1)); return L;
    }
    /// <summary>local c, whose address is taken, is a class object with one member (a smart pointer: `T* p` filled by a call and released at the end).  Its values keep the type of the class, and the allocator serves a type class outside
    /// 1..4 before every whole number (NColPrioritizeCandidates 10184d70); with a plain local the value loaded from it comes behind the address made from it and takes that one's register (NColDeterminePhysregUseable 10068d50):
    /// `mov rcx,[c]; test; add rcx,32` against `mov rax,[c]; test; lea rcx,[rax+32]`.  A copy `x = c` that is read before anything can change c is c itself: the optimizer reads c for it, whatever type x has</summary>
    // probes: runs/low/claude/pa/pa5.cpp to pa8.cpp
    public static Alt celled(string c) => s => {
        var dx = re.compile($@"^\w+ {c};$"); if (next(s.decl.Where(x => dx.Is(x.Strip())).Select(x => (string?)x), null) is var d0 && d0 is null && !s.body.Any(x => dx.Is(x.Strip()))) return null; string d = d0 ?? s.body.First(x => dx.Is(x.Strip())), T = d.Words()[0]; if (!SCALARS.Contains(T)) return null; var rc = word(c);
        var tree = parse(s.body); var fl = new Flow(tree); long n = fl.text.Count; var cp = re.compile($@"^(v\d+) = (?:\((\w+)\))?{c};$");
        foreach (long k in range(n)) {
            if (fl.@ref[k] is null || cp.match(fl.text[k]) is not M q || (string?)q[1] is not { } x || x == c || s.body.Any(y => re.search($@"&{x}\b", y) is not null)) continue; var rx = word(x); string set = x + " = ";
            Set<long> walk(long from, Func<long, bool> stop) { var seen = new Set<long>(); var todo = new Lst<long>(fl.succ[from]); while (todo.Count > 0) { long z = todo.Pop(); if (seen.Has(z)) continue; seen.Add(z); if (!stop(z)) foreach (long y in fl.succ[z]) todo.Add(y); } return seen; }
            bool sets(long z) => fl.@ref[z] is not null && fl.text[z].StartsWith(set); bool reads(long z) => fl.@ref[z] is not null && rx.Has(sets(z) ? fl.text[z].Cut(set.Length, null) : fl.text[z]); bool writes(long z) => fl.@ref[z] is not null && (rcread.CALL.Has(fl.text[z]) || re.search(@"^\S.* = ", fl.text[z]) is not null && (!SIMPLESET.Has(fl.text[z]) || rc.match(fl.text[z]) is not null));
            var W = walk(k, sets); var R = W.Where(reads).ToLst(); if (R.Count == 0 || W.Has(k) && !sets(k)) continue;
            if (range(n).Any(z => z != k && sets(z) && walk(z, sets) is var V && R.Any(r => V.Has(r))) || W.Any(z => writes(z) && walk(z, sets) is var V && R.Any(r => V.Has(r)))) continue;
            string cast = (string?)q[2] ?? ""; foreach (long r in R) { string y = fl.text[r], lead = sets(r) ? set : ""; y = y.Cut(lead.Length, null); y = y.Replace($"({T}){x}", c); y = rx.sub(_ => cast == "" ? c : $"(({cast}){c})", y); fl.write(r, lead + y); }
            fl.write(k, "");
        }
        var o = s.copy(); var own = re.compile($@"(?<!&)\b{c}\b(?!\.)"); string made = $"struct {{ {T} o; }} {c};"; o.body = new(lines(tree).Where(y => y != "").Select(y => dx.Is(y.Strip()) ? made : own.sub(c + ".o", y))); if (d0 is not null) o.decl[o.decl.Index(d)] = made; return o;
    };
}
