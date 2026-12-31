using model;

/// <summary>Block order, shared ends and jump-free choices asked backwards for a text that is compiled already (model/FlowWhy.cs).  Given: our text and the machine code wanted.  The forward model runs from FgSimpleFoldCmps 100b31b0 to the bytes, once for every change of the
/// flow next to a jump that is wrong: the arms of an `if` turned (FgDFOReorderLoopRecogEx 10107f20), an end shared or written twice (FgTryTailMerge 100b6d60, FgEarlyTailDup 1016b3f0, FgDoCommonTailMerge 100b4e10, FgTryHeadMerge 100b4540), `?:` for a branch and back
/// (MscBuildQuestion 1004e330, QuesTryCMovPattern 100468b0).  What moves the bytes towards the wanted ones is written into the text and compiled.  From the bytes alone</summary>
public static class rcflow2 {
    public static readonly bool ON = env("RC_FLOWW") != "0";
    static readonly double SECS = env("RC_FLOWW_S") is { Length: > 0 } s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : 6;
    static bool given(Exception e) => e is NotImplementedException or InvalidOperationException or MemoryError or KeyNotFoundException or IndexOutOfRangeException or ArgumentException or NullReferenceException or TimeoutException or KeyError or ValueError or IndexError or OverflowException or FormatException;
    /// <summary>[(change, lines the model gains, routine)], best first</summary>
    public static List<(string name, int gain, string gate)> ask(long at, string text, Lst<string> fl, double secs, Func<Mem, Func<Mem>, List<(string, int, string)>> why) {
        var t = new rctrace.Tracer(); bool done = false; List<(string, int, string)> N = [];
        t.on(at, (q, c) => {
            if (done) return 1; var m = new Mem(q, c); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) != "rt_fn") return 1; done = true;
            N = why(m, () => new Mem(q, c)); return 1;
        }, (q, c, s) => { });
        t.run(rcname.expand(text), new Lst<string>(fl), timeout: 60 + secs); return N;
    }
    static readonly Dictionary<string, Lst<(string, string, Alt)>> had = [], hadA = [];
    static Lst<(string kind, string name, Alt f)> made(Dictionary<string, Lst<(string, string, Alt)>> had, bool on, string kind, string t, rccmp.Res r, Func<List<(string name, int gain, string gate)>> ask, Func<string, rcread.Src, Alt?> step) {
        if (had.TryGetValue(t, out var h)) return h; var o = new Lst<(string, string, Alt)>();
        if (on && r.ok == true && r.G is not null && r.rows != 0) try { var b = new rcread.Src(t); foreach (var (n, _, _) in ask()) if (step(n, b) is { } f) o.Append((kind, kind + " " + n, f)); } catch (Exception e) when (given(e)) { }
        if (had.Count > 60) had.Clear(); return had[t] = o;
    }
    /// <summary>the answers as steps of the search; a result variable (exit_result) only together with the place it is set in: alone it was wrong once in two</summary>
    public static Lst<(string kind, string name, Alt f)> steps(string t, Lst<string> flags, rccmp.Res r) =>
        made(had, ON, "flow", t, r, () => ask(FlowWhy.at, t, flags, SECS, (m, fresh) => FlowWhy.ask(m, t, r.G!, budgetSec: SECS, freshMem: fresh)), (n, b) => n == "exit_result" ? null : FlowWhy.step(n, b));
    /// <summary>the address of a member kept in a variable (the `this` of an expanded function) or written out at every use, asked backwards (model/AddrWhy.cs): BuildAddr 10062950 takes a sum into the address, GoptOptimizeInstr 1005a7a0 and GoptCanCopyValue 1010f280 keep or drop
    /// the variable, NColor 10066390 gives it a register</summary>
    public static readonly bool ADDR = env("RC_ADDRW") != "0";
    public static Lst<(string kind, string name, Alt f)> addresses(string t, Lst<string> flags, rccmp.Res r) =>
        made(hadA, ADDR, "address", t, r, () => ask(AddrWhy.at, t, flags, SECS, (m, fresh) => AddrWhy.ask(m, t, r.G!, budgetSec: SECS, freshMem: fresh)), AddrWhy.step);
}
