namespace scripts;
using model;

/// <summary>prove PASS[,PASS] SAMPLE.. | 0xADDR.. | @LISTFILE | FILE.cpp [out=NAME] [show=N] [deep=1] [cover=1] [flags=/O2,/fp:fast]: is a pass of the compiler understood?  A model of the pass (class model.PASS with `static void run(Mem M)`) gets the data of the stopped compiler when
/// the real pass begins; its list is compared with the list the real pass leaves.  Counted: calls that change the list and how many of them the model gets right, calls that change nothing and how many it leaves alone.
/// A file FILE.cpp may name its switches in the first line: `// cl /O2 /fp:fast`.
/// deep=1 compares flags, marks and alias sets too; PV_IDS=1 the numbers of the symbols; PV_STEPS=N the expressions of OptFuncExpr after every sort, N of them on both sides of the first difference; PV_LINE=1 prints the source line of every instruction; PV_SYMS=1 shows where the order of the new symbols goes apart for the first time; show=N prints the differences of the first N calls.  runs/low/NAME.json: the wrong ones by function</summary>
public static class prove {
    /// <summary>a list as text. Symbols of the list in front of the pass keep one name on both sides, new ones are numbered in the order of their appearance; labels are numbered in the order of the list</summary>
    /// <summary>chain: the byte at +0x24 of an instruction is left out, a scratch mark of the SSA rounds (SsaPrunePhis 1007b2e0, SsaValidateCmovBlock 1009bef0) that later passes clear before they use it</summary>
    sealed class Names { public string func = ""; public bool chain; public long head; public Dictionary<long, string> sym = new(); }
    /// <summary>The way back through the list, and the instruction that every variable names as its definition, by place in the list</summary>
    static IEnumerable<string> links(Mem a, Mem b, long head = 0) {
        static List<Tu> allOf(Mem m, long h) { if (h == 0) return m.list().ToList(); var L = new List<Tu>(); for (var x = m.tu(h); !x.no; x = x.next) L.Add(x); return L; }
        var A = allOf(a, head); var B = allOf(b, head); if (A.Count != B.Count) yield break; var I = new Dictionary<long, int>(); var J = new Dictionary<long, int>(); for (int i = 0; i < A.Count; i++) { I[A[i].p] = i; J[B[i].p] = i; }
        for (int i = 1; i < A.Count; i++) if (A[i].prev.p != A[i - 1].p && B[i].prev.p == B[i - 1].p) yield return $"instruction {i} ({A[i].op:x}): the way back leads to {(I.TryGetValue(A[i].prev.p, out int w) ? "instruction " + w : "one that is gone")}";
        static IEnumerable<Tu> all(Tu x) => x.instr ? x.srcs().Concat(x.dsts()) : [];
        for (int i = 0; i < A.Count; i++) foreach (var (o, r) in all(A[i]).Zip(all(B[i]))) if (o.kind is 1 or 2 && r.kind == o.kind && !o.sym.no && !r.sym.no && !o.sym.def.no && !r.sym.def.no) {
            int x = I.GetValueOrDefault(o.sym.def.p, -1), y = J.GetValueOrDefault(r.sym.def.p, -1); if (x != y) yield return $"instruction {i} ({A[i].op:x}): the variable's definition is instruction {x}, real {y}";
        }
    }
    static readonly bool ids = env("PV_IDS") == "1", kinds = env("PV_KINDS") == "1";
    static Lst<string> text(Mem m, Names old, bool first, bool deep, bool canon = true) {
        var o = new Lst<string>(); Dictionary<long, string> ns = new(), nl = new();
        string label(long p) => nl.TryGetValue(p, out var y) ? y : nl[p] = "L" + (nl.Count + 1);          // by its place in the list: a new label can stand in the memory of a freed one
        string name(Sy s) {
            if (s.no) return "-"; var b = s.@base.no ? s : s.@base; if (ids && b.cls is 3 or 4) return "#" + s.id + (b == s ? "" : $"@{b.id}+{s.off - b.off}:{s.type:x}");
            if (canon && b.cls == 3) { if (!ns.TryGetValue(b.p, out var z)) z = ns[b.p] = "n" + (ns.Count + 1); return b == s ? z : $"{z}+{s.off - b.off}:{s.type:x}/{s.size}"; }      // the compiler reuses the memory of freed temporaries: they are numbered as they appear
            if (first) return old.sym.TryGetValue(s.p, out var x) ? x : old.sym[s.p] = (s.cls switch { 3 => "t", 4 => "v", 5 => "p", 7 or 8 => "g", 1 => "r", _ => "s" }) + s.id;
            if (old.sym.TryGetValue(s.p, out var y) || ns.TryGetValue(s.p, out y)) return y;
            if (s.@base != s && !s.@base.no) return ns[s.p] = name(s.@base) + "+" + (s.off - s.@base.off) + ":" + s.type.ToString("x") + "/" + s.size;      // a part of an object: by its place, new or not
            return ns[s.p] = "new" + (ns.Count + 1) + (s.cls == 3 ? "" : "c" + s.cls);
        }
        string leaf(Tu a) {
            string ty = $":{a.size}/{a.cls}", more = deep ? "{" + (a.fl & ~0xc0L).ToString("x") + (a.kind == 6 ? " a" + a.aset : "") + (a.kind == 7 ? " m" + (a.cc & 0x1f).ToString("x") : "") + "}" : "";
            switch (a.kind) {
                case 1: return name(a.sym) + ty + (a.phys.no || a.phys == a.sym ? "" : "=" + name(a.phys)) + more;
                case 2: return name(a.sym) + "." + ty + more;
                case 3: return "&" + name(a.sym) + ty + more;
                case 4: { long to = a.m.u32(a.p + 0x24), l = a.m.u8(to + 0x34) == 3 ? a.m.u32(to + 0x37) : to; return nl.ContainsKey(l) ? "@" + label(l) : a.m.u8(to + 0x34) == 4 ? "@" + a.m.text(a.m.u32(to + 4)) : "@" + to.ToString("x"); }      // a label by its place in the list
                case 5 or 6: return (a.kind == 5 ? "lea" : "") + "[" + (a.msym.no ? "" : name(a.msym)) + (a.@base.no ? "" : "+" + leaf(a.@base)) + (a.index.no ? "" : "+" + leaf(a.index) + "*" + (1 << (int)a.scale)) + (a.disp != 0 ? "+" + a.disp : "") + "]" + ty + more;
                case 7: return "#" + a.val + ty + more;
                case 8: return $"#f{BitConverter.Int64BitsToDouble(a.m.i64(a.p + 0x24)):R}/{a.m.u16(a.p + 0x2e)}" + ty;      // the two bytes at +0x2c are what happened to be on the stack
                case 0xa: return deep ? "regs{" + string.Join(" ", a.m.members(a.m.u32(a.p + 0x24)).Select(k => k.ToString("x"))) + "}" : "";          // registers by their place in the compiler's table
                case 0xb: return deep ? "set" + a.m.u32(a.p + 0x24) : "";
            }
            return "k" + a.kind.ToString("x");
        }
        string cases(Tu x) { string t(long l) => l == 0 ? "-" : nl.ContainsKey(l) ? label(l) : "?"; var c = new List<string>(); for (long r = x.m.u32(x.p + 0x40); r != 0 && c.Count < 2000; r = x.m.u32(r + 4)) c.Add($"{x.m.i32(r + 0x10)}..{x.m.i32(r + 0x14)}:{t(x.m.u32(r + 0x18))}"); return $" else {t(x.m.u32(x.p + 0x3c))} marks {x.m.u8(x.p + 0x50) & 3} [{string.Join(" ", c)}]"; }
        static string kind(Tu a) => a.kind.ToString("x");          // the order of all operands, the registers of an address too
        IEnumerable<Tu> all() { if (old.head == 0) return Rgn.lists(m); var L = new List<Tu>(); for (var x = m.tu(old.head); !x.no; x = x.next) L.Add(x); return L; }          // `over` of a model: the list that begins at a tuple, not that of the current function
        foreach (var x in all()) if (!x.instr && x.kind == 0x1a) label(x.p);
        var place = new Dictionary<long, int>(); if (kinds) { int k = 0; foreach (var x in all()) if (x.instr) place[x.p] = k++; }
        // the formal parameters at the entry, the hidden address of a returned object
        // the region of an instruction (+0x1c) is a record that a step may have made anew: named by its first appearance in the list
        var places = new Dictionary<long, string>(); string home(long r) => r < 0x10000 ? r.ToString("x") : places.TryGetValue(r, out var t) ? t : places[r] = "R" + (places.Count + 1);
        string scope(long l) { string r = ""; int k = 0; for (; l != 0 && k++ < 60; l = m.u32(l)) r += " " + one(m.u32(l + 4)); return " (" + r.Trim() + ")";
            string one(long f) { if (f < 0x1000) return "?" + f.ToString("x"); long key = m.u32(f + 0x28), e = m.u32(m.tls + 0x858 + (key & 0x3ff) * 4); while (e != 0 && m.u32(e + 4) != f) e = m.u32(e); var v = e == 0 ? 0 : m.u32(e + 8); return v == 0 ? "-" : ids ? "v" + m.sy(v).id : name(m.sy(v)); } }          // the variables of a scope by their keys
        string formals(Tu x) { var l = new List<string>(); for (var a = m.tu(m.u32(x.p + 0x2c)); !a.no; a = a.next) l.Add(leaf(a) + "'" + (a.sym.b9 & 1)); long h = m.func == 0 ? 0 : m.u32(m.func + 4); return " (" + ", ".Join(l) + ")" + (h != 0 ? $" result {m.u8(h + 0x34)} {m.u16(h + 0x3b):x} {m.u32(h + 0x1c):x} {m.u32(h + 0x20):x} {m.u8(h + 0x63)}" : ""); }
        // which jumps lead to a label, which instructions set the condition of a jump: by their place in the list
        string chain(long c) { var l = new List<string>(); for (; c != 0 && l.Count < 500; c = m.u32(c + 4)) l.Add(place.TryGetValue(m.u32(c + 0x10), out var k) ? k.ToString() : "?"); return " <" + " ".Join(l) + ">"; }
        void show(Tu x, string at) {
            if (!x.instr) { o.Add(at + x.kind switch { 0x1a => label(x.p) + ":" + (kinds ? chain(m.u32(x.p + 0x30)) : ""), 0x17 => "entry" + (kinds ? formals(x) : ""), 0x18 => "exit", 0x19 => "block", _ => "mark " + x.op.ToString("x") + (kinds && x.op is 0x598 or 0x599 && kinds ? scope(m.u32(x.p + 0x28)) : "") }); return; }
            var inner = new HashSet<long>(); foreach (var a in x.srcs().Concat(x.dsts())) if (a.kind is 5 or 6) { inner.Add(a.@base.p); inner.Add(a.index.p); }
            string ops(IEnumerable<Tu> L) => ", ".Join(L.Where(a => !inner.Contains(a.p)).Select(leaf).Where(a => a != ""));
            o.Add($"{at}{(kinds ? x.kind.ToString("x") + ":" : "")}{x.op:x3}{(x.kind == 0x12 ? $"<{x.m.u16(x.p + 0x48):x}>" : "")} {x.size}/{x.cls} c{x.cc & 0x1f:x}{(x.kind == 0x10 ? $"?{x.m.u8(x.p + 0x3c):x}.{x.m.u8(x.p + 0x3d):x}" : "")} {ops(x.dsts())} <- {ops(x.srcs())}" + (deep ? $" {{{home(x.fl)}}}" + (inner.Count > 0 ? " " + string.Concat(x.srcs().Select(kind)) + "/" + string.Concat(x.dsts().Select(kind)) : "") + ((old.chain ? x.m.u16(x.p + 0x24) & 0xff00 : x.m.u16(x.p + 0x24)) is var mk && mk != 0 && env("PV_NOMARK") != "1" ? $" ~{mk:x}" : "") : "") + (env("PV_LINE") == "1" ? $" L{x.line}" : "") + (x.kind == 0x13 ? cases(x) : "") + (kinds && x.kind == 0x11 ? chain(m.u32(x.p + 0x3c)) : ""));
            // the private list of an assume and of a state with its destructor call
            if (deep && at.Length < 8 && x.op is 0x58d or 0x579 && m.u32(x.p + 0x3c) is var l && l != 0) for (var y = m.tu(x.op == 0x58d ? l : m.u32(l)); !y.no; y = y.next) show(y, at + " . ");
        }
        foreach (var x in all()) show(x, "");
        return o;
    }
    /// <summary>the last places inside the model an error went through, the innermost first</summary>
    static string where(Exception z) => " <- ".Join((new System.Diagnostics.StackTrace(z, true).GetFrames() ?? []).Where(x => x.GetMethod()?.DeclaringType?.Namespace == "model" && x.GetMethod()!.DeclaringType!.Name != "Mem").Take(7).Select(x => x.GetMethod()!.Name + ":" + x.GetFileLineNumber()));
    static Lst<(long va, string name)>? table;
    /// <summary>who called: the return addresses on the stack that stand behind a call, as names</summary>
    static string callers(rctrace.Tracer q, long esp) {
        table ??= new(System.IO.File.ReadLines(rcpath.in_project("local/c2decomp/functions.tsv")).Select(l => l.Split('\t')).Where(p => p.Length > 2 && p[0].Length == 8).Select(p => (Convert.ToInt64(p[0], 16), p[2])).OrderBy(p => p.Item1));
        var o = new Lst<string>();
        for (long i = 0; i < 90 && o.Count < 6; i++) {
            long v = q.u32(esp + 4 * i) - q.delta; if (v < 0x10001000 || v >= 0x102e2000) continue; try { if (q.u8(v + q.delta - 5) != 0xe8) continue; } catch (MemoryError) { continue; }
            int lo = 0, hi = table.Count - 1; while (lo < hi) { int mid = (lo + hi + 1) / 2; if (table[mid].va <= v) lo = mid; else hi = mid - 1; } o.Add(table[lo].name + "+" + (v - table[lo].va).ToString("x"));
        }
        return " < ".Join(o);
    }
    /// <summary>PV_TWICE=1: the model works on its own result once more. Right = the pass leaves its own output alone, so the output is a list that could have stood in front of it (the way back needs no more)</summary>
    static readonly bool twice = env("PV_TWICE") == "1";
    static System.Reflection.MethodInfo modelOf(string pass) => Type.GetType("model." + pass)?.GetMethod("run") ?? throw new Exception("no model for " + pass);

    public static object? f(Val a) {
        string A = (string)a; bool deep = env("PV_DEEP") == "1"; var P = env("PV_PASS")!.Split(',');
        try {
            string txt; Lst<string> fl; string? want;
            if (A.EndsWith(".cpp")) { txt = read(A); fl = txt.StartsWith("// cl ") ? new(txt.Split('\n')[0][6..].Split()) : new((env("PV_FLAGS") ?? "/O2").Split(',')); want = null; } else { var d = rcprint.truth_cap(A); if (d is null || d.F is null) return new Tup(a, d is null ? "no source" : "no list"); (txt, fl, want) = (d.text, d.flags, d.name); }
            var plan = new Dictionary<long, List<(long id, System.Diagnostics.StackTrace by)>>(); var t = new rctrace.Tracer(); var got = new Lst<object?>(); var stacks = new Dictionary<long, Stack<(string p, Lst<string> A, Lst<string>? M, string err, Names n, Mem? m)>>(); long k = 0;
            bool syms = env("PV_SYMS") == "1"; var real = new Dictionary<long, List<(long id, string by)>>();
            if (syms) t.on(0x100a8c60, (q, c) => real.ContainsKey(q.tid) ? callers(q, c.esp) : "", (q, c, by) => { if (real.TryGetValue(q.tid, out var l)) l.Add((q.u32(c.eax + 0x20), (string)by!)); });       // SymAlloc
            int back = int.TryParse(env("PV_STEPS"), out var bk) ? bk : 0; bool walk = back > 0; var way = new Dictionary<long, List<string>>(); var want2 = new Dictionary<long, List<string>>();
            if (walk) t.on(0x100ac2c0, (q, c) => { long r = q.u32(c.esp) - q.delta; return r is >= 0x100ab090 and < 0x100abf60 or >= 0x100ae5e0 and < 0x100ae870 ? c.ecx : 0L; },
                (q, c, x) => { if ((long)x! != 0 && way.TryGetValue(q.tid, out var l)) l.Add(Expr.show(new Mem(q).tu((long)x!), true)); });
            var begins = new HashSet<long>(); const string NONE = "no code";
            t.on(0x100f3900, (q, c) => 1, (q, c, s) => {                // MscGlobalCtorOpt: a function without code; the chains that are open for it end here
                if (c.eax == 0 || !stacks.TryGetValue(q.tid, out var open)) return; bool ends(string p) => Type.GetType("model." + p)!.GetField("chain")?.GetRawConstantValue() is true && Type.GetType("model." + p)!.GetField("until") is not null; var all = open.ToList(); all.Reverse(); open.Clear();
                foreach (var z in all) { if (!ends(z.p)) { open.Push(z); continue; } if (z.err is "other" or "done") continue; bool good = z.M is { Count: 1 } && z.M[0] == NONE; got.Add(new Lst<object?> { z.p, k++, 1L, good ? 1L : 0L, z.err, good || z.err != "" ? "" : "  data   no code, the model makes some", z.n.func }); }
            });
            foreach (string p in P) {
                var run = modelOf(p); bool chain = Type.GetType("model." + p)!.GetField("chain")?.GetRawConstantValue() is true; long va = (long?)Type.GetType("model." + p)!.GetField("at")?.GetRawConstantValue() ?? t.addr(p); bool whole = Type.GetType("model." + p)!.GetField("until") is null;          // whole: a chain that ends where the routine itself returns
                if (!begins.Add(va)) throw new Exception($"{p}: another pass of this call begins at {va:x} too, run it alone");
                t.on(va, (q, c) => {
                    if (!stacks.TryGetValue(q.tid, out var open)) open = stacks[q.tid] = new();          // the compiler works on several functions at once, each in its own thread
                    if (chain && !whole && open.Any(e => e.p == p)) {          // a chain of another function that never came to its end makes room
                        if (open.Any(e => e.p == p && e.err != "other")) return 1;
                        var kept = open.Where(e => e.p != p).Reverse().ToList(); open.Clear(); foreach (var e in kept) open.Push(e); }
                    try {
                        var m = new Mem(q, c); long sym = Type.GetType("model." + p)!.GetMethod("who") is { } who ? (long)who.Invoke(null, [m])! : q.u32(m.func); string nm = q.cstr(q.u32(sym + 4), 400);
                        if (want is not null && nm != want) { open.Push((p, [], null, "other", new(), null)); return 1; }
                        bool asks = run.ReturnType == typeof(long);         // a question: only the answer is compared
                        var n = new Names { func = want is null ? nm : "", chain = chain, head = Type.GetType("model." + p)!.GetMethod("over") is { } over ? (long)over.Invoke(null, [m])! : 0 }; var B = asks ? new Lst<string>() : text(m, n, true, deep); Lst<string>? M = null; string err = "";
                        if (syms) Mem.made = []; if (walk) Expr.steps = [];
                        try { var r = run.Invoke(null, [m]); if (twice) run.Invoke(null, [m]); if (asks) m.answer = (long)r!; M = asks ? new() : text(m, n, false, deep); } catch (System.Reflection.TargetInvocationException e) when (e.InnerException is NoCode) { M = [NONE]; } catch (Exception e) { var z = e.InnerException ?? e; if (env("PV_STACK") == "1") Console.Error.WriteLine(z); err = errname(z) + ": " + z.Message.Cut(0, 160) + " " + where(z); }
                        if (syms) { plan[q.tid] = Mem.made!; Mem.made = null; real[q.tid] = []; }
                        if (walk) { want2[q.tid] = Expr.steps!; Expr.steps = null; way[q.tid] = []; }
                        open.Push((p, B, M, err, n, m));
                    } catch (MemoryError) { open.Push((p, [], null, "other", new(), null)); }
                    return 1;
                }, (q, c, s) => { if ((!chain || whole) && stacks.TryGetValue(q.tid, out var open) && open.Count > 0) compare(q, open.Pop(), c.eax); });
                if (Type.GetType("model." + p)!.GetField("until")?.GetRawConstantValue() is string stop) {          // the pass ends in a routine with a model of its own: compared where that one begins, with ":leave" where it returns
                    void ends(rctrace.Tracer q) {
                        if (chain && stacks.TryGetValue(q.tid, out var all) && all.Any(e => e.p == p)) { var others = all.TakeWhile(e => e.p != p).ToList(); for (int i = 0; i < others.Count; i++) all.Pop(); var mine = all.Pop(); for (int i = others.Count; i-- > 0;) all.Push(others[i]); compare(q, mine); return; }          // several chains may be open at once
                        if (stacks.TryGetValue(q.tid, out var open) && open.Count > 0 && open.Peek() is var z && z.err != "done") { open.Pop(); compare(q, z); if (!chain) open.Push((p, [], null, z.err == "other" ? "other" : "done", z.n, null)); } }
                    if (stop.EndsWith(":leave")) t.on(t.addr(stop[..^6]), (q, c) => 1, (q, c, s) => ends(q)); else t.on(t.addr(stop), (q, c) => { ends(q); return 1; });
                }
                void compare(rctrace.Tracer q, (string p, Lst<string> A, Lst<string>? M, string err, Names n, Mem? m) z, long eax = 0) {
                    if (z.err is "other" or "done") return;
                    if (run.ReturnType == typeof(long)) { bool right = z.M is not null && z.m!.answer == eax; got.Add(new Lst<object?> { p, k++, eax != 0 ? 1L : 0L, right ? 1L : 0L, z.err, right || z.M is null ? "" : $"  data   answer: model {z.m!.answer:x}, real {eax:x}; {string.Join(" ", z.m.arg.Take(2).Select(a => { try { return Expr.show(z.m.tu(a), true); } catch (Exception) { return a.ToString("x"); } }))}", z.n.func }); return; }
                    if (walk && way.Remove(q.tid, out var W1)) {
                        var W2 = want2[q.tid]; int i = 0; while (i < W1.Count && i < W2.Count && W1[i] == W2[i]) i++;
                        if (i < W1.Count || i < W2.Count) { Console.Error.WriteLine($"STEP {A} {k} {z.n.func}: {i} equal, then of {W1.Count} and {W2.Count}"); for (int j = Math.Max(0, i - back); j < i + back; j++) Console.Error.WriteLine($"{(j < i ? " " : ">")} real  {(j < W1.Count ? W1[j] : "-")}\n  model {(j < W2.Count ? W2[j] : "-")}"); }
                    }
                    if (syms && real.Remove(q.tid, out var R)) {
                        var L = plan[q.tid]; int i = 0; while (i < R.Count && i < L.Count && R[i].id == L[i].id) i++;
                        string at((long id, System.Diagnostics.StackTrace by) y) => y.id + " " + " < ".Join((y.by.GetFrames() ?? []).Where(x => x.GetMethod()?.DeclaringType?.Namespace == "model").Take(6).Select(x => x.GetMethod()!.Name));
                        Console.Error.WriteLine(i == R.Count && i == L.Count ? $"SYMS {A} {k} same, {i}" : $"SYMS {A} {k} apart at {i} of real {R.Count}, model {L.Count}");
                        if (i < R.Count || i < L.Count) for (int j = Math.Max(0, i - (int.TryParse(env("PV_BACK"), out var far) ? far : 3)); j < i + 3; j++) Console.Error.WriteLine($"   {(j < i ? " " : ">")} {j} real {(j < R.Count ? R[j].id + " " + R[j].by : "-")} | model {(j < L.Count ? at(L[j]) : "-")}");
                    }
                    var now = new Mem(q) { answer = eax }; if (z.m is not null) now.func = z.m.func; var C = text(now, z.n, false, deep); bool change = !C.SequenceEqual(z.A), only = Type.GetType("model." + p)!.GetField("only") is not null, good = z.M is not null && (only || C.SequenceEqual(z.M));          // only: what `check` says counts, the list has gone on
                    string diff = ""; if (!good && z.err == "") { var (x, y) = (new HashSet<string>(C), new HashSet<string>(z.M!)); diff = "\n".Join(z.M!.Where(l => !x.Contains(l)).Take(8).Select(l => "  model  " + l).Concat(C.Where(l => !y.Contains(l)).Take(8).Select(l => "  real   " + l))); if (diff == "") diff = "  same lines, other order"; }
                    if (good && deep && Type.GetType("model." + p)!.GetMethod("check") is { } check && check.Invoke(null, [z.m, now]) is IEnumerable<string> found && found.Take(env("PV_STATE") == "1" ? 200 : 12).ToList() is { Count: > 0 } other) { good = false; diff = "  data   " + "\n  data   ".Join(other); }      // what the pass leaves behind besides the list
                    if (good && deep && !only && z.m is not null && links(z.m, now, z.n.head).Take(6).ToList() is { Count: > 0 } broken) { good = false; diff = "  data   " + "\n  data   ".Join(broken); }      // where the addresses lead: the comparisons by lines only see that there is one
                    if (env("PV_LIST") is { } to) foreach (var (e, l) in new[] { ("in", z.A), ("model", z.M ?? []), ("real", C) }) System.IO.File.WriteAllText($"{to}/{System.IO.Path.GetFileNameWithoutExtension(A)}_{p}_{k}.{e}", "\n".Join(l) + "\n");
                    got.Add(new Lst<object?> { p, k++, change ? 1L : 0L, good ? 1L : 0L, z.err, diff, z.n.func });
                }
            }
            Mem.hits.Clear(); var r = t.run(txt, fl, timeout: 25); if (env("PV_COVER") == "1") foreach (var (h, n) in Mem.hits) got.Add(new Lst<object?> { "hit " + h, n, 0L, 1L, "", "", "" }); if ((long)r["rc"] != 0) return new Tup(a, "compiler: " + " | ".Join((r.StrOr("out", "") ?? "").Split('\n').Where(l => l.Contains(" error ") || l.Contains("fatal")).Take(3)).Cut(0, 400));
            return new Tup(a, Val.Of(got));
        } catch (Exception e) { if (env("PV_STACK") == "1") Console.Error.WriteLine(e); return new Tup(a, errname(e) + ": " + e.Message.Cut(0, 200)); }
    }
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.FirstOrDefault(x => x.StartsWith(k + "="))?[(k.Length + 1)..];
        var W = new Lst<string>(argv.Where(x => !x.Contains('='))); System.Environment.SetEnvironmentVariable("PV_PASS", W[0]); if (opt("deep") == "1") System.Environment.SetEnvironmentVariable("PV_DEEP", "1"); if (opt("flags") is string ff) System.Environment.SetEnvironmentVariable("PV_FLAGS", ff);
        foreach (string p in W[0].Split(',')) modelOf(p);
        var A = new Lst<string>(W.Skip(1).SelectMany<string, string>(x => x.StartsWith('@') ? read(x[1..]).Split() : x.StartsWith("0x") || x.EndsWith(".cpp") ? [x] : rcprint.sample(x))); long show = int64(opt("show") ?? "0"), n = 0; double t0 = time();
        if (opt("cover") == "1") System.Environment.SetEnvironmentVariable("PV_COVER", "1"); var cover = new Dict<string, long>();
        var S = new Dict<string, long[]>(); var bad = new Obj(); var none = new Dict<string, Lst<string>>();
        foreach (var r in Pool.map("scripts.prove.f", A.Select(a => (object?)a), game.procs, opt("limit") is { } most ? float64(most) : 60)) {
            if (r.As<Lst<Val>>() is not { } q) continue;
            if (q[1].As<Lst<Val>>() is not { } h) { string why = (string)q[1]; none.SetDefault(why is "no source" or "no list" ? why : "stopped", () => []).Add((string)q[0]); if (why is not ("no source" or "no list")) print(q[0], q[1]); continue; }
            n += 1; var wrong = new HashSet<string>();
            foreach (var x in h) {
                if (((string)x[0]).StartsWith("hit ")) { cover[((string)x[0])[4..]] = cover.Get(((string)x[0])[4..], 0L) + (long)x[1]; continue; }
                var z = S.SetDefault((string)x[0], () => new long[7]); bool ch = (long)x[2] == 1, ok = (long)x[3] == 1; string err = (string)x[4];
                z[0] += 1; if (ch) { z[1] += 1; if (ok) z[2] += 1; } else { z[3] += 1; if (ok) z[4] += 1; } if (err != "") z[5] += 1;
                if (!ok) { wrong.Add((string)x[0]); bad[$"{q[0]} {x[0]} {x[1]} {x[6]}".Trim()] = err != "" ? err : (string)x[5]; if (show-- > 0) print($"== {q[0]} {x[0]} call {x[1]} {x[6]}{(ch ? "" : " (the real pass changes nothing)")}\n{(err != "" ? err : (string)x[5])}"); }
            }
            foreach (string p in wrong) S[p][6] += 1;
        }
        foreach (var (p, z) in S.Items) print($"{p}: {n} functions, {z[0]} calls; calls that change the list {z[1]}, model right {z[2]}{(z[1] > 0 ? F(" (%.1f %%)", 100.0 * z[2] / z[1]) : "")}; calls that change nothing {z[3]}, model right {z[4]}; model failed {z[5]}; functions with a difference {z[6]}");
        if (none.Count > 0) print("without a result: " + "; ".Join(none.Items.Select(x => $"{x.Item1} {x.Item2.Count} ({" ".Join(x.Item2.Take(x.Item1 == "stopped" ? 40 : 3))})")));
        if (cover.Count > 0) print("branches taken: " + ", ".Join(cover.Items.OrderBy(x => x.Item1, StringComparer.Ordinal).Select(x => $"{x.Item1} {x.Item2}")));
        Json.dump(bad, rcpath.in_project($"runs/low/{opt("out") ?? "prove_" + W[0].Split(',')[0]}.json")); print(F("%.0f s", time() - t0));
    }
}
