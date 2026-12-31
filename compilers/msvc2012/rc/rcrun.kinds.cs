using System; using System.Linq; using System.Collections.Generic;

/// <summary>rcrun: what the bytes show at a place where two codes differ (rcrun.cuts): the kind of the instruction only one of them has, and for a value that is cut differently what gives it its values.  A count over many functions says which decisions in front of the allocator are met most</summary>
public static partial class rcrun {
    static string kindof(rcfn.Ins i, Seen? s, Side d) {
        string mn = i.mn; bool sse = i.ops.Any(o => o.k == "r" && o.reg!.StartsWith("xmm")); var m = i.ops.FirstOrDefault(o => o.k == "m"); bool store = m is not null && i.ops[0] == m && !(mn is "cmp" or "test" || mn.StartsWith("ucom") || mn.StartsWith("com"));
        string where = m is null || mn == "lea" ? "" : m.@base == "rip" || m.@base is null && m.index is null ? "global" : s is { at: not 0 } ? m.@base is "rsp" or "rbp" ? "frame" : "frame through a register" : "memory";
        if (mn == "lea") return s is { takes: not 0 } ? "address of a frame object" : m!.@base == "rip" ? "address of a global" : m.index is null ? "address base+number" : "address base+index";
        if (mn is "xor" or "xorps" or "pxor" && i.ops.Count == 2 && i.ops[1].k == "r" && i.ops[1].reg == i.ops[0].reg) return "constant 0";
        if (mn.StartsWith("mov") && i.ops.Count == 2 && i.ops[1].k == "i") return where != "" ? "store of a constant, " + where : "constant";
        if (mn == "call") return "call"; if (mn[0] == 'j') return "jump"; if (mn.StartsWith("set") || mn.StartsWith("cmov")) return mn.StartsWith("set") ? "setcc" : "cmov"; if (mn is "cmp" or "test" || mn.StartsWith("ucom") || mn.StartsWith("com")) return "compare" + (where != "" ? ", " + where : "");
        if (store) return (mn.StartsWith("mov") ? "store, " : "change in place, ") + where; if (mn.StartsWith("cvt")) return "conversion"; if (mn.StartsWith("movzx") || mn.StartsWith("movsx")) return where != "" ? "load wider, " + where : "extension";
        if (mn.StartsWith("mov") && i.ops.Count == 2) return where != "" ? "load, " + where : "copy"; if (sse) return mn.StartsWith("shuf") || mn.StartsWith("unpck") || mn.StartsWith("movhl") || mn.StartsWith("movlh") || mn.StartsWith("pshuf") ? "shuffle" : "float arithmetic" + (where != "" ? " with " + where : ""); return "arithmetic" + (where != "" ? " with " + where : "");
    }
    public sealed partial class Against {
        static HashSet<ulong> valuesof(Dictionary<ulong, Seen> S) { var H = new HashSet<ulong>(); foreach (var q in S.Values) for (int k = 0; k < q.regs.Length; k++) if (q.regs[k][0] != '#') { if (k != q.fresh) H.Add(q.was[k]); H.Add(q.then[k]); } return H; }
        List<Cut> lastsingle = []; HashSet<(bool, ulong)>? alone;
        HashSet<ulong>? theirvalues, ourvalues; Dictionary<ulong, Seen>? valuesfor;
        /// <summary>does an instruction only one code has start a difference (the other code has everything it reads), or does it follow from one in front of it?</summary>
        public bool starts(Cut c) {
            // a value that is cut differently: does an instruction only one code has work on it?  Then that one is the cause
            if (c.what is not ("ours" or "theirs")) { var (code1, webs1, _) = lastmine!.Value; alone ??= lastsingle.Select(q => (q.what == "ours", q.what == "ours" ? q.at[0] + code1.at : q.there[0])).ToHashSet(); return !webs1.Any(q => c.mine!.Contains(q.Value) && alone.Contains((true, q.Key.pc))) && !theirwebs!.Any(q => c.them!.Contains(q.Value) && alone.Contains((false, q.Key.pc))); }
            theirvalues ??= valuesof(theirs!); if (valuesfor != ourseen) (valuesfor, ourvalues) = (ourseen, valuesof(ourseen!)); bool mine = c.what == "ours"; ulong a = mine ? c.at[0] + lastmine!.Value.code.at : c.there[0]; if (!(mine ? ourseen! : theirs!).TryGetValue(a, out var q)) return true; var other = mine ? theirvalues : ourvalues!;
            if (q.jump) return false; for (int k = 0; k < q.regs.Length; k++) if (k != q.fresh && q.regs[k][0] is not ('#' or '$') && !q.only.Contains(k) && !other.Contains(q.was[k])) return false; return true;
        }
        /// <summary>what the instruction of a place reads and makes, as numbers that are the same in both codes for the same value</summary>
        public string operands(Cut c) {
            if (c.what is not ("ours" or "theirs")) return ""; bool mine = c.what == "ours"; ulong a = mine ? c.at[0] + lastmine!.Value.code.at : c.there[0]; if (!(mine ? ourseen! : theirs!).TryGetValue(a, out var q)) return "";
            return string.Join(" ", q.regs.Select((_, k) => k).Where(k => k != q.fresh && !q.only.Contains(k)).Select(k => q.was[k].ToString("x"))) + " > " + string.Join(" ", q.regs.Select((_, k) => k).Where(k => changes(q, k)).Select(k => q.then[k].ToString("x")));
        }
        /// <summary>the kind of a place of the text asked about last</summary>
        public string kind(Cut c) {
            var (code1, webs1, side1) = lastmine!.Value; if (c.what is "ours") { ulong a = c.at[0] + code1.at; return "ours: " + kindof(code1.get(a).ins!, ourseen!.GetValueOrDefault(a), side1); } if (c.what is "theirs") return "theirs: " + kindof(code.get(c.there[0]).ins!, theirs!.GetValueOrDefault(c.there[0]), side!);
            string from(Code x, Dictionary<(ulong pc, string reg, bool write), int> W, Dictionary<ulong, Seen> S, Side d, int v) { var D = W.Where(q => q.Value == v && q.Key.write).Select(q => q.Key.pc).Distinct().ToList(); if (D.Count == 0) return "parameter"; var K = D.Select(a => x.get(a).ins is { } i ? kindof(i, S.GetValueOrDefault(a), d) : "?").Distinct().Order().ToList(); return (D.Count > 1 ? $"[{Math.Min(D.Count, 3)}{(D.Count > 3 ? "+" : "")}] " : "") + string.Join(" / ", K.Take(3)); }
            string A = string.Join(" & ", c.mine!.Select(v => from(code1, webs1, ourseen!, side1, v)).Order().Take(3)), B = string.Join(" & ", c.them!.Select(v => from(code, theirwebs!, theirs!, side!, v)).Order().Take(3)); return $"{c.what}: ours {A} | theirs {B}";
        }
    }
}
