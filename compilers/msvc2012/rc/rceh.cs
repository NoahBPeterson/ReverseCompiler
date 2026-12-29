/// <summary>rceh: the C++ exception tables of the game's functions (FuncInfo of __CxxFrameHandler3): states, what unwinding a state
/// does (funclet: destructor of a frame object, delete of a new block, inlined body), and where the states hold in the code
/// 
///   rceh show ADDR          tables of one function with its funclets
///   rceh survey             forms of the funclets over the whole game</summary>
public static partial class rceh {
    /// <summary>tables of the function at va, or None: {"states": [(to, action va or 0)], "ip": [(va, state)], "tries": n, "help": offset}</summary>
    // rceh.py:18
    public static Info? info(long va) {
        var im = rcpe.image();
        var u = im.unwind(va);
        if (u is null || u.handler_rva is null || !rcpe.cxx_handlers().Has(u.handler_rva.Value)) return null;
        long b = im.@base;
        long rva = im.read(b + u.lsda_rva!.Value, 4).U32(0);
        var q = im.read(b + rva, 32);
        var (magic, n, um, nt, tm, ni, ipm, help_) = (q.U32(0), q.I32(4), q.U32(8), q.U32(12), q.U32(16), q.U32(20), q.U32(24), q.I32(28));
        if (!((magic & 0x1fffffff) is 0x19930520 or 0x19930521 or 0x19930522) || n > 4000 || ni > 100000) return null;
        Lst<(long to, long act)> st = [];
        foreach (var i in range(n)) {
            q = im.read(b + um + 8 * i, 8);
            var (to, act) = (q.I32(0), q.U32(4));
            st.Add((to, act != 0 ? b + act : 0));
        }
        Lst<(long va, long st)> ip = [];
        foreach (var i in range(ni)) {
            q = im.read(b + ipm + 8 * i, 8);
            var (a, s) = (q.U32(0), q.I32(4));
            ip.Add((b + a, s));
        }
        Lst<(long, long, long, Lst<(long, long, long, long, long)>)> tr = [];
        foreach (var i in range(nt)) {
            q = im.read(b + tm + 20 * i, 20);
            var (lo, hi, chi, nc, ca) = (q.I32(0), q.I32(4), q.I32(8), q.I32(12), q.U32(16));
            Lst<(long, long, long, long, long)> hs = [];
            foreach (var j in range(nc)) {
                q = im.read(b + ca + 20 * j, 20);
                var (adj, ty, off, h, fr) = (q.U32(0), q.U32(4), q.I32(8), q.U32(12), q.I32(16));
                hs.Add((adj, ty != 0 ? b + ty : 0, off, b + h, fr));
            }
            tr.Add((lo, hi, chi, hs));
        }
        return new Info { states = st, ip = ip, tries = tr, help = help_, magic = magic, prolog = u.prolog, frame_reg = u.frame_reg };
    }

    public static readonly string PARENTS = path(rcpath.ROOT, "data", "exc_ehparent.json");
    public static readonly Dict<long, (long, string, long, long)> _PAR = new();

    /// <summary>{piece va: (parent va, "cleanup" | "catch", state | try block, number of the catch)} for the whole game.  A catch piece
    /// carries the tables of its parent in its own unwind record: it is no parent itself.</summary>
    // rceh.py:52
    public static Dict<long, (long, string, long, long)> pieces() {
        if (!on(_PAR)) {
            if (rcpe.EXT is not null) {                       // another program: from its own exception directory
                var im = rcpe.image();
                foreach (var (a, p) in owned(im.rf.Where(f => f.Item1 != 0).Select(f => im.@base + f.Item1)).Items) _PAR[a] = p;
                if (!on(_PAR)) _PAR[0] = (0, "none", 0, 0);
                return _PAR;
            }
            if (!File.Exists(PARENTS)) {
                var @out = owned(index().Where(f => (string)f["kind"] == "pdata").Select(f => int64((string)f["address"], 16)));
                Json.dump(new Obj(@out.Items.Select(e => (hex(e.k), Val.Of(new Lst<Val> { hex(e.v.Item1), e.v.Item2, e.v.Item3, e.v.Item4 })))), PARENTS);
            }
            foreach (var (a, p) in Json.obj(PARENTS).Items) _PAR[int64(a, 16)] = (int64((string)p[0], 16), (string)p[1], (long)p[2], (long)p[3]);
        }
        return _PAR;
    }
    /// <summary>the pieces that the exception tables of these functions call</summary>
    static Dict<long, (long, string, long, long)> owned(IEnumerable<long> F) {
        Dict<long, (long, string, long, long)> @out = new();
        foreach (long va in F) {
            Info? x;
            try { x = info(va); } catch (Exception e) when (unread(e)) { x = null; }
            if (x is null || any(x.tries, t => any(t.Item4, h => h.Item4 == va))) continue;
            foreach (var (k, (_, act)) in enumerate(x.states))
                if (act != 0) @out.SetDefault(act, (va, "cleanup", k, 0));
            foreach (var (k, t) in enumerate(x.tries))
                foreach (var (j, h) in enumerate(t.Item4)) @out.SetDefault(h.Item4, (va, "catch", k, j));
        }
        return @out;
    }
    static IEnumerable<Obj> index() => Json.obj(path(rcpath.ROOT, "local", "f4check", "function_index.json")).List("functions").Select(f => f.As<Obj>()!);
    /// <summary>the tables lead out of the image or are none</summary>
    static bool unread(Exception e) => e is StructError or TypeError || isIndex(e) || isValue(e);

    /// <summary>the function a cleanup or catch piece belongs to: (its va, kind, state or try block, number of the catch), or None</summary>
    // rceh.py:78
    public static (long, string, long, long)? parent(long va) => pieces().TryGet(va, out var p) ? p : null;

    /// <summary>the address (text) of the function whose source text holds the code at addr: the parent of a piece, else addr itself</summary>
    // rceh.py:83
    public static string owner(string addr) {
        var p = parent(int64(addr, 16));
        return p is null ? addr : hex(p.Value.Item1);
    }

    public static readonly Dict<long, (string, long?, Val, Lst<rccmp.GI>)> _ROWS = new();

    /// <summary>an instruction without its address</summary>
    static string text(rccmp.GI r) => str(r).Words(1)[1];

    /// <summary>(kind, frame offset, callee va, rows) of a cleanup funclet; kind: obj = destructor of the object at the frame offset,
    /// ptr = call with a pointer kept in the frame, body = anything else</summary>
    // rceh.py:92
    public static (string, long?, Val, Lst<rccmp.GI>) funclet(long va) {
        if (_ROWS.TryGet(va, out var known)) return known;
        var im = rcpe.image();
        var rf = im.runtime_function(va);
        long size = rf is not null && im.@base + rf.Value.Item1 == va ? rf.Value.Item2 - rf.Value.Item1 : 64;
        Lst<rccmp.GI> rows = rccmp.game(va, size);
        Lst<(string, string)> T = [];
        foreach (var r in rows) {
            T.Add((r.mn, r.ops));
            if (r.mn is "ret" or "jmp" && rf is null) break;
        }
        rows = rows.Cut(null, T.Count);                                                                                // small ones have no record of their own: up to the jump
        Lst<(string, string, rccmp.GI)> core = new(zip(T, rows).Select(q => (q.a.Item1, q.a.Item2, q.b)));
        Lst<(string, string, rccmp.GI)> calls = new(core.Where(x => x.Item1 is "call" or "jmp"));
        var (kind, off, cal) = classify(core, calls);
        var @out = (kind, off, cal, rows);
        _ROWS[va] = @out;
        return @out;
    }

    static readonly Rx IMPORTED = re.compile(@"^(?:call|jmp) qword ptr \[rip ([+-]) (0x[0-9a-f]+)\]$");

    /// <summary>address of the function a call or jump goes to; for an imported one that of its place in the import table</summary>
    static string callee(string t, rccmp.GI r) => IMPORTED.match(t) is { } m ? hex(r.addr + r.raw.Count + int64(m.g(2), 16) * (m[1] == "+" ? 1 : -1)) : t.Words()[-1];

    // rceh.py:117
    public static (string, long?, Val) classify(Lst<(string, string, rccmp.GI)> core, Lst<(string, string, rccmp.GI)> calls) {
        Lst<(string, string, rccmp.GI)> P = [];
        foreach (var (m, o, r) in core) {
            string t = text(r);
            if (t.StartsWith("push ", "pop ", "sub rsp", "add rsp", "mov rbp, rdx", "ret", "nop", "mov qword ptr [rsp + 0x10], rdx")) continue;
            P.Add((m, t, r));
        }
        if (P.Count == 2 && P[1].Item1 is "call" or "jmp" && P[0].Item2.StartsWith("lea rcx, [rbp", "mov rcx, qword ptr [rbp", "lea rcx, [rdx", "mov rcx, qword ptr [rdx")) {
            string x = P[0].Item2;
            string o = x.Cut(x.Index("[") + 1, x.Index("]")).Replace(" ", "");
            long off = on(o.Cut(3)) ? int64(o.Cut(3), 16) : 0;
            return (P[0].Item1 == "lea" ? "obj" : "ptr", off, callee(P[1].Item2, P[1].Item3));
        }
        if (P.Count == 3 && P[2].Item1 is "call" or "jmp" && P[0].Item2.StartsWith("mov rcx, qword ptr [r") && P[1].Item2.StartsWith("add rcx")) {
            string x = P[0].Item2;
            string o = x.Cut(x.Index("[") + 4, x.Index("]")).Replace(" ", "");
            long off = int64(on(o) ? o : "0", 16);
            return ("member", off, callee(P[2].Item2, P[2].Item3));
        }
        if (!on(P)) return ("empty", null, default);
        return ("body", null, P.Count);
    }

    // ---- the frame the funclets see
    /// <summary>bytes between the frame base the funclets use and the place of the return address</summary>
    // rceh.py:143
    public static long depth(long va) {
        var im = rcpe.image();
        var rf = im.runtime_function(va) ?? throw new TypeError("'NoneType' object is not subscriptable");
        long o = im.off(rf.Item3);
        long n = im.b.U8(o + 2);
        long p = o + 4, i = 0, t = 0;
        while (i < n) {
            long x = im.b.U8(p + 2 * i + 1);
            var (op, inf) = (x & 15, x >> 4);
            i += 1;
            if (op == 0) t += 8;
            else if (op == 1 && inf == 0) {
                t += 8 * im.b.U16(p + 2 * i);
                i += 1;
            } else if (op == 1) {
                t += im.b.U32(p + 2 * i);
                i += 2;
            } else if (op == 2) t += 8 * inf + 8;
            else if (op is 4 or 8) i += 1;
            else if (op is 5 or 9) i += 2;
        }
        return t;
    }

    public static readonly Dict<long, (Dict<long, bool>, Dict<long, bool>)> _CELLS = new();
    public static readonly Rx CELL = re.compile(@"\[r(?:bp|dx)(?: ([+-]) (0x[0-9a-f]+|\d+))?\]");
    static readonly Rx SETS_DX = re.compile(@"\w+ [re]dx,");

    /// <summary>the displacement of a frame cell</summary>
    static long place(M m) => int64(on(m[2]) ? m.g(2) : "0", 0) * (m[1] == "-" ? -1 : 1);

    /// <summary>frame cells the funclets of the function use: ({entry offset: read}, {entry offset: address taken})</summary>
    // rceh.py:175
    public static (Dict<long, bool>, Dict<long, bool>) cells(long va) {
        if (_CELLS.TryGet(va, out var known)) return known;
        var x = info(va);
        Dict<long, bool> R = new(), A = new();
        if (x is not null) {
            long t = depth(va);
            foreach (var act in new Lst<long>(x.states.Where(s => s.act != 0).Select(s => s.act)) + new Lst<long>(x.tries.SelectMany(q => q.Item4).Select(h => h.Item4))) {
                bool rdx = true;                                                                                       // the second argument is the frame of the parent
                foreach (var r in funclet(act).Item4) {
                    string u = text(r);
                    var m = CELL.search(u);
                    if (m is not null && (m.g(0).StartsWith("[rbp") || rdx)) {
                        long o = place(m) - t;
                        (u.StartsWith("lea ") ? A : R)[o] = true;
                    }
                    if (SETS_DX.Is(u)) rdx = false;
                }
            }
        }
        _CELLS[va] = (R, A);
        return (R, A);
    }

    static readonly Rx FLAG = re.compile(@"mov eax, dword ptr (\[.*\])$");

    /// <summary>{entry offset of a flag cell: states whose piece tests it}: an object returned by value (or built under a condition) is
    /// destroyed by the cleanup code only when its bit in the flag is set</summary>
    // rceh.py:197
    public static Dict<long, Lst<long>> flagcells(long va) {
        var x = info(va);
        Dict<long, Lst<long>> @out = new();
        if (x is null) return @out;
        long t = depth(va);
        foreach (var (k, (_, act)) in enumerate(x.states)) {
            Lst<string> T = act != 0 ? new(funclet(act).Item4.Select(text)) : [];
            T = new(T.Where(u => !u.StartsWith("push ", "sub rsp", "mov rbp, rdx", "mov qword ptr [rsp + 0x10], rdx")));
            var m = on(T) && T.Contains("test eax, eax") ? FLAG.match(T[0]) : null;
            m = m is not null ? CELL.search(m.g(1)) : null;
            if (m is not null) @out.SetDefault(place(m) - t, () => []).Add(k);
        }
        return @out;
    }

    /// <summary>the frame cells (entry offsets) in which the cleanup code finds the address of an object it destroys, sorted</summary>
    // rceh.py:215
    public static Lst<long> pins(long va) {
        var x = info(va);
        Set<long> @out = new(); var H = x is not null ? homes(va) : new();
        if (x is not null)
            foreach (var (_, act) in x.states) {
                if (act == 0) continue;
                var (k, off, _, rows) = funclet(act);
                if (k is "ptr" or "member") @out.Add(off!.Value - depth(va));
                else if (k == "body") @out.Update(used(rows, depth(va)).Item1.Where(o => H.Has(o)));
            }
        if (x is not null)
            foreach (var t in x.tries)
                foreach (var h in t.Item4) @out.Update(used(funclet(h.Item4).Item4, depth(va)).Item1);
        return sorted(@out);
    }

    /// <summary>the frame cells (entry offsets) of 8 bytes the cleanup code of `new` hands to `operator delete`: the place, and the copy of it</summary>
    public static Set<long> newcells(long va) {
        Set<long> @out = new(); var x = info(va);
        if (x is not null)
            foreach (var (_, act) in x.states) {
                if (act == 0 || funclet(act) is not { Item1: "body" } f || flagcells(va).Count > 0) continue;
                @out.Update(used(f.Item4, depth(va)).Item1.Where(o => o % 8 == 0));
            }
        return @out;
    }

    /// <summary>the frame cells (entry offsets) the catch pieces read</summary>
    // rceh.py:231
    public static Set<long> caught(long va) {
        var x = info(va);
        return x is not null ? new(x.tries.SelectMany(t => t.Item4).SelectMany(h => used(funclet(h.Item4).Item4, depth(va)).Item1)) : new();
    }

    static readonly Rx HOME = re.compile(@"^mov qword ptr \[(rsp|rax|r11) \+ (0x[0-9a-f]+|\d+)\], (rcx|rdx|r8|r9)$");
    static readonly Dict<long, string> OWN = new([(8, "rcx"), (16, "rdx"), (24, "r8"), (32, "r9")]);

    /// <summary>{home cell (entry offset): register} of the parameters the function stores there in front of its prologue</summary>
    // rceh.py:237
    public static Dict<long, string> homes(long va) {
        Dict<long, string> @out = new(); long up = 0; Set<string> ax = new();
        foreach (var r in rccmp.game(va, 64).Cut(null, 9)) {
            string t = text(r);
            var m = HOME.match(t);
            if (m is not null && (m[1] == "rsp" || ax.Has(m.g(1)))) {
                long o = int64(m.g(2), 0) - (m[1] == "rsp" ? up : 0);
                if (OWN.Get(o) == m.g(3)) @out[o] = m.g(3);
            } else if (t.StartsWith("push ")) up += 8;
            else if (t is "mov rax, rsp" or "mov r11, rsp" && up == 0) ax.Add(t.Cut(4, 7).Strip(","));
            else if (t.StartsWith("sub rsp") || t.StartsWith("call", "j", "ret")) break;
        }
        return @out;
    }

    static readonly Rx SAVE = re.compile(@"^mov qword ptr \[rsp \+ (0x[0-9a-f]+|\d+)\], (?:rbx|rsi|rdi|rbp|r1[2-5])$");

    /// <summary>home cells in use: registers saved there by the prologue, cells the pieces read or take the address of, parameters stored there</summary>
    // rceh.py:257
    public static Set<long> taken(long va) {
        var @out = new Set<long>(cells(va).Item1) | new Set<long>(cells(va).Item2) | new Set<long>(homes(va)); long t = depth(va);
        long up = 0;
        foreach (var r in rccmp.game(va, 96).Cut(null, 18)) {
            string u = text(r);
            var m = SAVE.match(u);
            if (m is not null) @out.Add(int64(m.g(1), 0) - up);
            else if (u.StartsWith("push ")) up += 8;
            else if (u.StartsWith("sub rsp")) up = t;
            else if (u.StartsWith("call", "j", "ret")) break;
        }
        return new(@out.Where(c => c is 8 or 16 or 24 or 32));
    }

    /// <summary>frame cells the code of a piece uses: ({entry offset: read}, {entry offset: address taken})</summary>
    // rceh.py:276
    public static (Dict<long, bool>, Dict<long, bool>) used(Lst<rccmp.GI> rows, long t) {
        Dict<long, bool> R = new(), A = new(); bool rdx = true;                                                        // the second argument is the frame of the parent
        foreach (var r in rows) {
            string u = text(r);
            var m = CELL.search(u);
            if (m is not null && (m.g(0).StartsWith("[rbp") || rdx)) {
                long o = place(m) - t;
                (u.StartsWith("lea ") ? A : R)[o] = true;
            }
            if (SETS_DX.Is(u)) rdx = false;
        }
        return (R, A);
    }

    /// <summary>the constant a funclet adds to the pointer it loads</summary>
    // rceh.py:290
    public static long added(Lst<rccmp.GI> rows) {
        foreach (var r in rows) {
            string t = text(r);
            if (t.StartsWith("add rcx, ")) return int64(t.Cut(9), 0);
        }
        return 0;
    }

    /// <summary>an adjustor thunk `sub rcx, N; jmp F`: the compiler writes it for the vtable of the second base (at N) of a class that
    /// overrides a virtual function both bases have (the body takes the first base's this) -> the text of such a class, or None</summary>
    // rceh.py:299
    public static string? thunk(long va) {
        var b = rcpe.image().read(va, 12); long n, at;
        if (b.StartsWith([0x48, 0x83, 0xe9]) && b[4] == 0xe9) (n, at) = ((long)b.Cut(3, 4).ToInt(signed: true), 4);
        else if (b.StartsWith([0x48, 0x81, 0xe9]) && b[7] == 0xe9) (n, at) = (b.I32(3), 7);
        else return null;
        if (n < 8 || n % 8 != 0) return null;
        string f = F("FUN_%x", va + at + 5 + b.I32(at + 1));
        return F("struct A_ { virtual void %s();%s };\nstruct B_ { virtual void %s(); };\n" +
                 "struct rt_fn : A_, B_ { rt_fn(); virtual void %s(); };\nrt_fn::rt_fn() { }\nvoid rt_fn::%s() { }\n",
            f, n > 8 ? F(" char b[%d];", n - 8) : "", f, f, f);
    }

    // rceh.py:317
    public static void survey() {
        long n = 0, tries = 0; Counter<string> kinds = new(), shapes = new(); Counter<long> states = new();
        Obj rec = new();
        foreach (var f in index()) {
            if ((string)f["kind"] != "pdata") continue;
            long va = int64((string)f["address"], 16);
            Info? x;
            try { x = info(va); } catch (Exception e) when (unread(e)) { x = null; }
            if (x is null) continue;
            n += 1;
            states[min(x.states.Count, 9)] += 1;
            tries += on(x.tries) ? 1 : 0;
            Lst<string> ks = [];
            foreach (var (to, act) in x.states) {
                if (act == 0) {
                    ks.Add("none");
                    continue;
                }
                var k = funclet(act);
                ks.Add(k.Item1);
                kinds[k.Item1] += 1;
            }
            var t = sorted(new Counter<string>(ks).Items);
            shapes[string.Join(" ", t.Select(q => F("%s%d", q.k, min(q.v, 3))))] += 1;
            rec[F("0x%x", va)] = Val.Of(new Obj { ["size"] = f["size"], ["kinds"] = Val.Of(ks), ["tries"] = x.tries.Count, ["ip"] = x.ip.Count, ["help"] = x.help });
        }
        Json.dump(rec, path(rcpath.ROOT, "data", "eh.json"));
        print(n, "functions with C++ exception tables,", tries, "with a try block");
        print("states", sorted(states.Items));
        print("funclets", kinds.MostCommon());
        print("shapes", shapes.MostCommon(25));
    }

    // rceh.py:352
    public static void show(string a) {
        var x = info(int64(a, 16));
        if (x is null) {
            print("no C++ exception tables");
            return;
        }
        print(F("help slot %#x prolog %d frame register %d tries %s", x.help, x.prolog, x.frame_reg, x.tries));
        foreach (var (i, (to, act)) in enumerate(x.states)) {
            var k = act != 0 ? funclet(act) : ("none", null, default, []);
            print(F("state %d -> %d  %x %s %s %s", i, to, act, k.Item1, k.Item2 is not null ? F("%#x", k.Item2) : "", k.Item3));
            if (k.Item1 == "body")
                foreach (var r in k.Item4) print("        ", str(r));
        }
        print("ip", new Lst<string>(x.ip.Select(y => F("%x:%d", y.va, y.st))));
    }

    public static void main(Lst<string> argv) {
        if (argv[0] == "survey") survey();
        else
            foreach (var q in argv.Cut(1)) show(q);
    }
}
