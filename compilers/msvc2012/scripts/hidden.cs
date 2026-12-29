namespace scripts;
using model;

/// <summary>hidden OUT PROJECT:ADDR|PROJECT@FILE ..: what the printed text does not carry.  The compiler is stopped in front of the optimizer (GlobalOptimize 1009c270) once with the function's own source and once with the text the printer (rcil2c) makes of that source's
/// first list.  Where both lists have the same instructions, every field of every instruction, operand, variable, front-end record and callee is laid side by side.  A field that differs is information the text loses.
/// runs/low/OUT.json: [[project:address, size, instructions of the source's list, of the text's, {record+offset: {"value of the source > value of the text": how often}}, [examples]]]</summary>
public static class hidden {
    /// <summary>the records behind a list, in the order of the list: (place, record, raw words)</summary>
    static List<(string at, string rec, uint[] w)> dump(Mem m) {
        var o = new List<(string, string, uint[])>(); var had = new HashSet<long>();
        uint[] raw(long p, long n) { var w = new uint[n / 4]; for (int i = 0; i < w.Length; i++) try { w[i] = (uint)m.u32(p + 4 * i); } catch (MemoryError) { w[i] = 0xdeadbeef; } return w; }
        void fe(string at, long f) { if (f < 0x10000 || !had.Add(f)) return; o.Add((at, "fe" + m.u8(f + 0x34), raw(f, 0x60))); }
        void sym(string at, Sy s) { if (s.no || !had.Add(s.p)) return; o.Add((at, "sym" + s.cls, raw(s.p, 0x64))); fe(at + " fe", m.u32(s.p + 4)); if (s.@base != s) sym(at + " base", s.@base); }
        void leaf(string at, Tu a) {
            if (a.no) return; o.Add((at, "opr" + a.kind.ToString("x"), raw(a.p, m.sizeOf(a.kind))));
            if (a.kind is 1 or 2 or 3) { sym(at + " sym", a.sym); } else if (a.kind == 4) fe(at + " fe", m.u32(a.p + 0x24)); else if (a.kind is 5 or 6) { sym(at + " msym", a.msym); leaf(at + " base", a.@base); leaf(at + " index", a.index); }
        }
        o.Add(("function", "func", raw(m.func, 0x140))); fe("function", m.u32(m.func)); int k = 0;
        foreach (var x in m.list()) {
            string at = $"{k++}:{x.op:x3}"; o.Add((at, x.instr ? "ins" + x.kind.ToString("x") : "mark" + x.kind.ToString("x"), raw(x.p, x.instr ? 0x40 : 0x20))); if (!x.instr) { if (x.kind == 0x17) { int n = 0; for (var a = m.tu(m.u32(x.p + 0x2c)); !a.no && n < 40; a = a.next) leaf($"{at} par{n++}", a); } continue; }
            int i = 0; foreach (var a in x.dsts()) leaf($"{at} d{i++}", a); i = 0; foreach (var a in x.srcs()) leaf($"{at} s{i++}", a);
        }
        return o;
    }
    static List<(string at, string rec, uint[] w)>? stop(string text, Lst<string> flags, string name) {
        List<(string, string, uint[])>? got = null; var t = new rctrace.Tracer();
        t.on(0x1009c270, (q, c) => { var m = new Mem(q, c); if (got is null && q.cstr(q.u32(q.u32(m.func) + 4), 400) == name) got = dump(m); return 1; }, (q, c, s) => { });
        t.run(text, flags, timeout: 25); return got;
    }
    public static object? f(Val a) {
        var p = ((string)a).SplitBy(":"); long x = int64(p[1], 16); levels.turn(p[0]); var d = new Obj(); var ex = new Lst<Val>();
        try {
            var t = levels.truths(p[0], [(Val)x])[x]; if (t.first is null) return new Tup(a, 0L, 0L, 0L, Val.Of(d), "no list");
            var fl = t.flags! + ["/w"]; var A = stop(t.text!, fl, t.name!); var B = stop(new rcil2c.Printer(t.first).text(), fl, "rt_fn"); if (A is null || B is null) return new Tup(a, 0L, 0L, 0L, Val.Of(d), "not stopped " + (A is null) + (B is null));
            int i = 0, j = 0; while (i < A.Count && j < B.Count) {          // the two run side by side as long as the places have the same names; a record seen before on one side only is stepped over
                if (A[i].at == B[j].at && A[i].rec == B[j].rec) {
                    for (int k = 0; k < A[i].w.Length; k++) if (A[i].w[k] is var u && B[j].w[k] is var v && u != v) {
                        var z = d.SetDefault($"{A[i].rec}+{4 * k:x2}", () => Val.Of(new Obj())).As<Obj>()!; bool word = 4 * k is 0x08 or 0x0c or 0x10 && A[i].rec[0] is 'o' or 'i' || 4 * k == 0x1c && A[i].rec[0] == 'o' || 4 * k is 0x08 or 0x1c && A[i].rec[0] == 's' || 4 * k is 0x20 or 0x34 or 0x38 or 0x3c or 0x5c && A[i].rec[0] == 'f'; string s(uint q) => !word && q is > 0x40000 and < 0x80000000 ? "ptr" : q.ToString("x"); string key = s(u) + " > " + s(v); if (key == "ptr > ptr") continue; z[key] = z.Has(key) ? (long)z[key] + 1 : 1L; if (ex.Count < 60) ex.Add($"{A[i].at} {A[i].rec}+{4 * k:x2} {key}");
                    }
                    i++; j++; continue;
                }
                int g = -1, h = -1; for (int s = 1; s < 12 && g < 0; s++) for (int e = 0; e <= s; e++) if (i + e < A.Count && j + s - e < B.Count && A[i + e].at == B[j + s - e].at && A[i + e].rec == B[j + s - e].rec) { g = e; h = s - e; break; }
                if (g < 0) { ex.Add($"apart at {A[i].at} {A[i].rec} / {B[j].at} {B[j].rec}"); break; } i += g; j += h;
            }
            return new Tup(a, levels.size(p[0], x), A.Count(q => q.rec.StartsWith("ins")), B.Count(q => q.rec.StartsWith("ins")), Val.Of(d), Val.Of(ex));
        } catch (Exception e) { return new Tup(a, 0L, 0L, 0L, Val.Of(d), errname(e) + " " + e.Message.Cut(0, 200)); }
    }
    public static void main(Lst<string> argv) {
        var W = argv.Cut(1).SelectMany(x => x.Contains('@') ? System.IO.File.ReadLines(x.SplitBy("@", 1)[1]).Where(l => l.Trim() != "").Select(l => x.SplitBy("@", 1)[0] + ":" + l.Trim().SplitBy(" ")[0]) : [x]).ToLst();
        heavy.turn(); double t0 = time(); var R = Pool.map("scripts.hidden.f", W.Select(x => (object?)x), game.procs).ToLst(); Json.dump(R, rcpath.in_project($"runs/low/{argv[0]}.json"));
        print($"{R.Count} functions, {R.Count(r => r[4].As<Obj>()!.Count > 0)} compared, {time() - t0:0} s");
    }
}
