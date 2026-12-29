/// <summary>rcread, parameters of a class type that the bytes show</summary>
public static partial class rcread {
    /// <summary>`_Uninit_copy(_First, _Last, _Dest, _Al, _Ptr_cat(_First, _Dest))` of the library.  The byte of the unset tag object is read from the home place of parameter p, and p itself was stored there at the
    /// entry although nobody reads it back.  Read in the code: ColorStackElements 100e1b40 gives a small object the place of the first parameter it shares no life with, MdmFlagUnsafeForStackPackParams 10072750 forbids that
    /// for a parameter that no instruction but an argument reads: so p was copied into a variable, and the variable took the parameter's place.  Its store stays only for an aggregate (a scalar is a register candidate):
    /// p has a class type.  The next argument is the other end of the range, of the same type: the allocator serves aggregates before integers (NColPrioritizeCandidates 10184d70, classes 0 and 1), which is
    /// what gives the third pointer the callee-saved register.  Option tagi</summary>
    public static string iterated(string t, rclow.Lift L) {
        var ins = L.fn.ins; if (ins.Count == 0) return t;
        long p = -1;
        for (int q = 0; q < 4; q++) {
            long at = 8 + 8 * q; int stored = 0, bytes = 0; bool other = false;
            for (int k = 0; k < ins.Count; k++) {
                if (!L.blk.Has(k)) continue;                      // padding nothing leads to
                var x = ins[k];
                for (int z = 0; z < x.ops.Count; z++) {
                    var o = x.ops[z]; if (o.k != "m" || L.soff(o, k) is not long e) continue;
                    if (x.mn == "lea") { if (e == at) other = true; continue; }
                    if (e > at || e + fdiv(o.w, 8) <= at) continue;
                    if (z == 0 && x.mn == "mov" && e == at && o.w == 64 && x.ops[1].k == "r" && x.ops[1].reg == rcfn.ARG_G[q]) stored++;
                    else if (x.mn == "movzx" && z == 1 && o.w == 8 && e == at) bytes++;
                    else other = true;
                }
            }
            if (stored == 1 && bytes > 0 && !other) { p = q; break; }
        }
        if (p < 0) return t;
        var s = new Src(t); var F = s.formals(); string v = "a" + p, w = "a" + (p + 1);
        if (!F.Has(v)) return t;
        if (F.Has(w) && any(s.body, x => x.Contains("tgu()") && re.search($@"\b{v}\b[^,]*, {w}\b", x) is not null) && iterators(v, w)(s) is { } o2) return o2.text();
        return copiedarg(v)(wrappedarg(v)(s) ?? s)?.text() ?? t;
    }

    static readonly Rx CELL = re.compile(@"(?:x\d+_)?FUN_eb0([0-3])\(");
    /// <summary>the marks of rclow.cells become assignments to a parameter of a class type; what its register goes through is a variable of its own, set from it at the start</summary>
    public static string celled(string t) {
        var s = new Src(t); var P = new Set<string>(); 
        for (int i = 0; i < s.body.Count; i++)
            while (CELL.search(s.body[i]) is { } m) {
                string ln = s.body[i]; long z = rcalt.match(ln, m.end() - 1); string v = "a" + m.g(1);
                s.body[i] = ln.Cut(0, m.start()) + $"@{m.g(1)} = {ln.Cut(m.end(), z)}" + ln.Cut(z + 1); P.Add(v);
            }
        foreach (string v in P) {
            string h = s.head[-1L]; if (re.search($@"\b(\w+) {v}\b", h) is not { } m) return t;
            string T = m.g(1), w = s.@new(); var rx = word(v);
            s.head = s.head.Cut(0, -1) + [$"struct W_{v} {{ {T} o; }};", re.compile($@"\b\w+ {v}\b").sub($"W_{v} {v}", h)];
            s.decl.Add($"{T} {w};");
            s.body = new Lst<string> { $"{w} = {v}.o;" } + new Lst<string>(s.body.Select(x => rx.sub(w, x).Replace($"@{v[1]} = ", $"{v}.o = ({T})")));
        }
        return s.text();
    }

    static readonly Rx DEADLOOP = re.compile(@"(?:x\d+_)?FUN_ec00\(\)");
    /// <summary>the marks of rclow.pads become a loop over a new variable that is 0: the front end does not see that it never runs, the back end does behind LgFindLoops 10072360.  A mark inside an expression has no place for
    /// a loop and goes</summary>
    public static string deadloop(string t) {
        var s = new Src(t); var B = new Lst<string>();
        foreach (string x in s.body) {
            if (DEADLOOP.search(x) is null) { B.Add(x); continue; }
            if (re.search(@"^(?:x\d+_)?FUN_ec00\(\);$", x) is not null) { string z = s.@new(); s.decl.Add($"s4 {z};"); B.Add($"{z} = 0;"); B.Add($"while ({z} != 0) {{"); B.Add($"{z} = {z} - 1;"); B.Add("}"); }
            else B.Add(re.compile(@"(?:x\d+_)?FUN_ec00\(\), |, (?:x\d+_)?FUN_ec00\(\)").sub("", x));
        }
        s.body = B; return s.text();
    }
}
