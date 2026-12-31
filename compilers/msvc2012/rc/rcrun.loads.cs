using System; using System.Linq; using System.Collections.Generic;

/// <summary>rcrun: a load only one of the two codes has: what stands between it and the last access to the same place, and does the other code have the value?  GoptOptimizeBlock takes a second load away when nothing in between can write the place
/// (ItfCSE 10.18 to 10.21, kill sets by alias number), so what stands in between says which store or call the source must have had there, or that the first value lives in a variable of its own</summary>
public static partial class rcrun {
    public sealed partial class Against {
        /// <summary>the address an instruction used, as the signs of the values of its registers (over all runs that met it) and the distance: equal signs are equal values</summary>
        static (ulong, ulong, long, long)? place(Seen q, rcfn.Op m) {
            ulong? one(string? r) { if (r is null) return 0; int k = Array.IndexOf(q.regs, r); return k < 0 ? null : q.was[k]; }
            return m.@base is "rip" ? null : one(m.@base) is { } b && one(m.index) is { } i ? (b, i, m.index is null ? 0 : m.scale, m.disp) : null;
        }
        /// <summary>the instruction only one code has; for a value cut differently the first two on each side</summary>
        public string shown(Cut c) {
            static string text(rcfn.Ins? i) => i is null ? "" : i.mn + " " + string.Join(", ", i.ops.Select(o => o.k == "r" ? o.reg : o.k == "i" ? o.val.ToString() : $"[{o.@base}{(o.index is null ? "" : "+" + o.index + "*" + o.scale)}{o.disp:+0;-0;+0}]:{o.w / 8}")); var x = lastmine!.Value.code;
            string A = string.Join("; ", c.at.Take(2).Select(a => text(x.get(a + x.at).ins))), B = string.Join("; ", c.there.Take(2).Select(a => text(code.get(a).ins))); return A + (B != "" ? " | " + B : "");
        }
        /// <summary>what stands between the load and the last access to its place; "" for anything else</summary>
        public string loadwhy(Cut c) {
            if (c.what is not ("ours" or "theirs")) return ""; bool mine = c.what == "ours"; var x = mine ? lastmine!.Value.code : code; ulong a = mine ? c.at[0] + x.at : c.there[0]; if (x.get(a).ins is not { } i) return "";
            var m = i.ops.FirstOrDefault(o => o.k == "m"); if (m is null || i.mn == "lea" || i.ops[0] == m && i.mn.StartsWith("mov")) return ""; var S = mine ? ourseen! : theirs!; theirvalues ??= valuesof(theirs!); if (valuesfor != ourseen) (valuesfor, ourvalues) = (ourseen, valuesof(ourseen!)); var other = mine ? theirvalues : ourvalues!;
            string has = S.TryGetValue(a, out var q) && q.fresh >= 0 ? other.Contains(q.then[q.fresh]) ? "other has the value" : "other lacks the value" : "folded in an operation";
            (ulong, ulong, long, long)? where = S.TryGetValue(a, out var self) ? place(self, m) : null;
            // the instructions in front of it, in the order of the code
            var L = new List<(ulong at, rcfn.Ins ins)>(); for (ulong pc = x.at; pc < a;) { rcfn.Ins? n; try { n = x.get(pc).ins; } catch (Exception e) when (e is rcfn.Unsupported or Unknown) { n = null; } if (n is null) { pc++; continue; } L.Add((pc, n)); pc += (ulong)n.size; }
            var jumps = new HashSet<ulong>(); foreach (var (_, n) in L) if (n.mn[0] == 'j' && n.ops.Count > 0 && n.ops[0].k == "i") jumps.Add((ulong)n.ops[0].val); int calls = 0, stores = 0; bool label = jumps.Contains(a);
            for (int k = L.Count - 1; k >= 0 && k > L.Count - 400; k--) {
                var n = L[k].ins; if (n.ops.FirstOrDefault(o => o.k == "m") is { } p && n.mn != "lea" && (where is { } to && S.TryGetValue(L[k].at, out var e) && place(e, p) == to || p.disp == m.disp && p.@base == m.@base && p.index == m.index && p.scale == m.scale && m.@base is "rip" or "rsp" or "rbp")) {
                    bool st = n.ops[0] == p && n.mn.StartsWith("mov"); return $"{(st ? "written before" : "read before")}{(p.w != m.w ? " in another width" : "")}, between: {(calls > 0 ? "call" : stores > 0 ? "store" : label ? "label" : "nothing")}; {has}"; }
                if (n.mn == "call") calls++; else if (n.ops.Count > 0 && n.ops[0].k == "m" && n.mn is not ("cmp" or "test") && !n.mn.StartsWith("ucom") && !n.mn.StartsWith("com") && n.ops[0].@base is not ("rsp" or "rbp")) stores++;
                if (jumps.Contains(L[k].at)) label = true;
            }
            // nothing in front of it: is the place read again behind it (the other load of the pair is the one with a partner)?
            calls = stores = 0; label = false; ulong z = a + (ulong)i.size; for (int k = 0; k < 400 && x.inside(z); k++) {
                rcfn.Ins? n; try { n = x.get(z).ins; } catch (Exception e) when (e is rcfn.Unsupported or Unknown) { n = null; } if (n is null) break; if (jumps.Contains(z)) label = true;
                if (n.ops.FirstOrDefault(o => o.k == "m") is { } p && n.mn != "lea" && where is { } to && S.TryGetValue(z, out var e2) && place(e2, p) == to) return $"{(n.ops[0] == p && n.mn.StartsWith("mov") ? "written" : "read")} later, between: {(calls > 0 ? "call" : stores > 0 ? "store" : label ? "label" : "nothing")}; {has}";
                if (n.mn == "call") calls++; else if (n.ops.Count > 0 && n.ops[0].k == "m" && n.mn is not ("cmp" or "test") && !n.mn.StartsWith("ucom") && !n.mn.StartsWith("com") && n.ops[0].@base is not ("rsp" or "rbp")) stores++; if (n.mn[0] == 'j' && n.ops.Count > 0 && n.ops[0].k == "i") jumps.Add((ulong)n.ops[0].val); z += (ulong)n.size;
            }
            return where is null ? "place not known; " + has : "only one; " + has;
        }
    }
}
