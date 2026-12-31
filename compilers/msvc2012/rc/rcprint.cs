using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

/// <summary>rcprint: stage A of the reverse compiler: the compiler's first instruction list (IL0, rcil0.capture) -> flat C++.
///
/// IL0 is what c2 works on after inline expansion and the setup phase's block reorder, before any optimization.  When every
/// IL0 can be printed as C++ that compiles back to the same IL0, the reverse compiler's target is IL0 and not source text:
/// the passes behind it are what has to be inverted.
///
///   rcprint cap SAMPLE...           capture IL0 + instruction texts of the true sources (runs/il0cap/&lt;addr>.il0)
///   rcprint ops SAMPLE...           which opcodes / leaf kinds / symbol kinds occur (functions, occurrences)
///   rcprint show ADDR [--stmts]     statements, printed C++ and the round-trip difference
///   rcprint rt SAMPLE... [--n N]    round trip: printed C++ -> IL0' and machine code, compared with the true source
///   rcprint table SAMPLE...         summary of the stored round trips (runs/il0rt/&lt;addr>.json)
///   rcprint fields SAMPLE...        record fields that differ where the statements agree, ranked (needs a fresh rt)</summary>
public static partial class rcprint {
    const string DOC = """
        rcprint: stage A of the reverse compiler: the compiler's first instruction list (IL0, rcil0.capture) -> flat C++.

        IL0 is what c2 works on after inline expansion and the setup phase's block reorder, before any optimization.  When every
        IL0 can be printed as C++ that compiles back to the same IL0, the reverse compiler's target is IL0 and not source text:
        the passes behind it are what has to be inverted.

          rcprint cap SAMPLE...           capture IL0 + instruction texts of the true sources (runs/il0cap/<addr>.il0)
          rcprint ops SAMPLE...           which opcodes / leaf kinds / symbol kinds occur (functions, occurrences)
          rcprint show ADDR [--stmts]     statements, printed C++ and the round-trip difference
          rcprint rt SAMPLE... [--n N]    round trip: printed C++ -> IL0' and machine code, compared with the true source
          rcprint table SAMPLE...         summary of the stored round trips (runs/il0rt/<addr>.json)
          rcprint fields SAMPLE...        record fields that differ where the statements agree, ranked (needs a fresh rt)

        """;
    public static readonly string CAP = rcpath.in_project("runs/il0cap");
    public static readonly string RT = rcpath.in_project("runs/il0rt");

    /// <summary>machine code of a function with the relocated fields zeroed, and its relocations: offset, type, addend, what it refers to
    /// ("self", own offset) or ("sym", name)</summary>
    public sealed record Code { public Bytes code = Bytes.Empty; public Lst<(long o, long typ, long add, (string kind, Val at) y)> rel = []; }

    /// <summary>the true source of a function, compiled: its first list and its instructions (truth_cap, rcext.truth_cap); err says why ins is missing</summary>
    public sealed class Cap {
        public string addr = "", text = "", err = "";
        public string? name;
        public Lst<string> flags = [];
        public rcil.Fun? F;
        public Lst<string>? ins;
        /// <summary>its machine code (objcode), when it was asked for already (coded)</summary>
        public Code? code;
        public bool coded;
    }

    // ---- records in files: JSON with the fields that are set, compressed
    static object? plain(object o) {
        if (o is Bytes b) return b.Hex();
        var r = new Obj();
        foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)) if (!f.IsDefined(typeof(SkipAttribute)) && f.GetValue(o) is { } v) r[f.Name] = Val.Of(v);
        return r;
    }
    static object? made(Type t, Val v) {
        if (t == typeof(Val)) return v;
        if (v.IsNone) return null;
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(long)) return (long)v;
        if (t == typeof(Int)) return (Int)v;
        if (t == typeof(bool)) return (bool)v;
        if (t == typeof(string)) return (string)v;
        if (t == typeof(Bytes)) return Bytes.FromHex((string)v);
        if (typeof(ITuple).IsAssignableFrom(t)) return Activator.CreateInstance(t, t.GetGenericArguments().Select((e, i) => made(e, v[i])).ToArray());
        var c = Activator.CreateInstance(t)!;
        if (c is IList L) {
            var e = t.GetGenericArguments()[0];
            foreach (var x in v.As<Lst<Val>>()!) L.Add(made(e, x));
            return L;
        }
        if (c is IDict) {
            var (k, e) = (t.GetGenericArguments()[0], t.GetGenericArguments()[1]); var put = t.GetMethod("Add", [k, e])!;
            foreach (var (n, x) in v.As<Obj>()!.Items) put.Invoke(c, [k == typeof(long) ? int64(n) : n, made(e, x)]);
            return c;
        }
        foreach (var (n, x) in v.As<Obj>()!.Items) if (t.GetField(n) is { } f) f.SetValue(c, made(f.FieldType, x));
        return c;
    }
    /// <summary>writes a record (Cap, rcil.Fun ..) into a file</summary>
    public static void store(string p, object x) {
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        string tmp = $"{p}.{Environment.ProcessId}";
        File.WriteAllBytes(tmp, compress(Json.dumps(x, dflt: plain).Encode()).b);
        File.Move(tmp, p, true);
    }
    /// <summary>the record of a file written by store, None when there is no such file</summary>
    public static T? stored<T>(string p) where T : class => File.Exists(p) ? (T?)made(typeof(T), Json.loads(decompress(readBytes(p)))) : null;
    static string file(string addr) => $"{CAP}/{addr}.il0";
    /// <summary>a list of texts, as it was made or as it was read from a file</summary>
    public static Lst<string> texts(Val v) => v.As<Lst<string>>() ?? new(v.As<Lst<Val>>()!.Select(x => (string)x));

    // rcprint.py:28
    public static Lst<string> sample(string name) => rcbench.sample(name);

    // rcprint.py:33
    public static (Lst<string>?, string) instrs(string text, Lst<string> flags, string name) {
        var r = rccl.compile_text(text, flags);
        var f = r.funcs.Get(name);
        if (f is null) return (null, (r.@out ?? "").Cut(0, 600));
        return (new(f.ins.Select(i => " ".Join(i.text.Words()))), "");
    }

    /// <summary>IL0 and instruction texts of a function's true source (cached)</summary>
    // rcprint.py:41
    public static Cap? truth_cap(string addr, bool force = false) {
        if (rcpe.EXT is not null) return rcext.truth_cap(addr);
        string p = file(addr);
        var old = !force ? stored<Cap>(p) : null;
        if (old is not null && (old.F is null || old.F.scopes is not null && old.F.cfg is not null)) return old;
        var v = Val.Of(rctruth.verified(addr)).As<Obj>();
        if (!on(v) && rctruth.whole(addr) is { } W) v = new([("text", File.ReadAllText(W.file)), ("name", W.name), ("flags", Val.Of(W.flags))]);      // a whole source file with headers of its own
        if (!on(v)) return null;
        Lst<string> fl = [.. texts(v!["flags"]).Where(x => x != "/w"), "/w"];
        var c = rcil0.capture(v.Str("text"), fl, only: n => n == v.Str("name"));
        var F = c.funcs.Get(v.Str("name"));
        var (ins, err) = instrs(v.Str("text"), fl, v.Str("name"));
        var d = new Cap { addr = addr, flags = fl, name = v.Str("name"), F = F, ins = ins, text = v.Str("text"), err = ins is null ? err : "" };
        store(p, d);
        return d;
    }

    // rcprint.py:66
    public static void cmd_cap(Lst<string> names) {
        foreach (var nm in names) {
            long n = 0, ok = 0;
            double t0 = time();
            foreach (var a in sample(nm)) {
                n += 1;
                var d = truth_cap(a);
                if (d is not null && d.F is not null && on(d.ins)) ok += 1;
                else if (d is not null) print(a, "F", d.F is not null, "ins", on(d.ins), d.err.Cut(0, 100).Replace("\n", " "));
            }
            print(F("%s: %d functions, %d captured, %.0f s", nm, n, ok, time() - t0));
            flush();
        }
    }

    // rcprint.py:80
    public static IEnumerable<Cap> caps(Lst<string> names) {
        foreach (var nm in names)
            foreach (var a in sample(nm))
                if (stored<Cap>(file(a)) is { F: not null } d && on(d.ins)) yield return d;
    }

    // rcprint.py:90
    public static void cmd_ops(Lst<string> names) {
        Counter<string> fn = new(), oc = new(); Dict<string, string> ex = new();
        long tot = 0;
        foreach (var d in caps(names)) {
            tot += 1;
            Set<string> seen = [];
            var F = d.F!;
            foreach (var r in F.rows) {
                Lst<string> ks = [];
                if ((r.fl & 1) != 0) ks.Add(Fmt.F("op %03x kind %x cls %d size %d", r.op, r.kind, r.ty >> 12 & 0x1f, r.ty & 0xfff));
                else ks.Add(Fmt.F("noninstr kind %x op %03x", r.kind, r.op));
                foreach (var o in (r.src ?? []) + (r.dst ?? [])) {
                    ks.Add(Fmt.F("leaf %x cls %d%s", o.k, o.cls, o.cls is not (1 or 2) ? Fmt.F(" size %d", o.size) : ""));
                    if (o.k is 1 or 2 or 3 && on(o.sym)) {
                        var s = F.syms.Get(o.sym!.Value);
                        ks.Add(Fmt.F("sym kind %s cls %s%s", s?.kind, s?.cls, on(s?.name) ? " named" : ""));
                    }
                }
                foreach (var k in ks) {
                    oc[k] += 1;
                    if (!seen.Has(k)) {
                        seen.Add(k);
                        fn[k] += 1;
                        ex.SetDefault(k, d.addr);
                    }
                }
            }
        }
        print("functions", tot);
        foreach (var (k, n) in fn.MostCommon()) print(F("%5d fns %6d  %-40s %s", n, oc[k], k, ex[k]));
    }

    // ---------------------------------------------------------------------------------------------------- comparison
    /// <summary>statement texts for comparing two lists: objects numbered by first use (locals and compiler temporaries alike),
    /// callees and globals numbered, the inversion bit kept only for float compares (it changes nothing for integers)</summary>
    // rcprint.py:120
    public partial class Canon : rcil0.Stmts {
        public Dict<string?, long> fnn = new();
        public Dict<long, long> lb = new();
        public Lst<string> lines;

        // rcprint.py:124
        public Canon(rcil.Fun F) : base(F) {
            lines = [];
            foreach (var (k, x0, _) in @out) {
                string x = x0;
                if (k == "if" && x.StartsWith("ifN") && !x.Contains("cmpf")) x = "if" + x.Cut(3);
                else if (k == "goto") x = x.Replace(" (jmp)", "");
                else if (k == "label") x = $"L{lb.SetDefault(int64(x.Cut(1, -1)), lb.Count + 1)}:";
                lines.Add(x);
            }
        }

        static readonly Dict<long, string> KIND = new([(3, "V"), (4, "V"), (5, "H")]);
        // rcprint.py:137
        public override string symname(rcil.Leaf o) {
            long s = o.sym!.Value;
            var d = syms.Get(s);
            long k = key(s);
            if (!names.Has(k)) {
                string c = KIND.Get(d?.kind ?? -1, "G");
                cnt[c] = cnt.Get(c, 0) + 1;
                names[k] = c + cnt[c];
            }
            long off = k != s ? d?.off ?? 0 : 0;
            return names[k] + (off != 0 ? "+" + off : "");
        }

        // rcprint.py:148
        public override string leaf(rcil.Leaf o, Dict<long, rcil.Leaf> by_p, long depth = 0) {
            if (o.k == 4) {
                if (o.label is long l) return "L" + lb.SetDefault(l, lb.Count + 1);
                return "@" + fnn.SetDefault(o.callee, fnn.Count + 1);
            }
            string t = base.leaf(o, by_p, depth);
            return o.k == 1 && ((o.lfl ?? 0) & rcil2c.FLAG) != 0 ? "!" + t : t;      // member access that may be a union's
        }

        // rcprint.py:156
        public override string expr(rcil.Row r, long depth = 0) {
            string t = base.expr(r, depth);
            return r.op == 0x553 ? t.ReplaceN("op_553(", "in_" + x(r.intr ?? 0) + "(", 1) : t;
        }
    }

    /// <summary>machine code of a function's own section with relocated fields zeroed, and its relocations as
    /// (offset, type, addend, symbol name or own offset)</summary>
    // rcprint.py:161
    public static Code? codebytes(rccoff.Obj obj, string name) {
        var loc = obj.func(name);
        if (loc is null) return null;
        var (sec, @base) = loc.Value;
        var b = sec.data.Cut(@base).b;
        Lst<(long o, long typ, long add, (string kind, Val at) y)> rel = [];
        foreach (var (rva, sidx, typ) in sorted(sec.relocs)) {
            long o = rva - @base;
            long n = typ == 1 ? 8 : 4;
            if (o < 0 || o + n > b.Length) continue;
            var field = b.AsSpan((int)o, (int)n);
            long add = (long)new Bytes(field).ToInt(signed: true);
            field.Clear();
            var y = obj.syms.Get(sidx);
            (string, Val) at = y is not null && y.sec == sec.index ? ("self", y.value - @base) : ("sym", y is not null ? y.name : "?");
            rel.Add((o, typ, add, at));
        }
        return new Code { code = new Bytes(b), rel = rel };
    }

    /// <summary>byte equality with a one-to-one mapping of the referenced symbols</summary>
    // rcprint.py:182
    public static bool same_code(Code? a, Code? b) {
        if (a is null || b is null || a.code != b.code || a.rel.Count != b.rel.Count) return false;
        Dict<Val, Val> m = new(), w = new();
        foreach (var (x, y) in zip(a.rel, b.rel)) {
            if ((x.o, x.typ, x.add) != (y.o, y.typ, y.add) || x.y.kind != y.y.kind) return false;
            if (x.y.kind == "self") {
                if (x.y.at != y.y.at) return false;
            } else if (m.SetDefault(x.y.at, y.y.at) != y.y.at || w.SetDefault(y.y.at, x.y.at) != x.y.at) return false;
        }
        return true;
    }

    static readonly Cs md = new(64);
    /// <summary>instruction lines for a diff: branch targets and relocated names numbered</summary>
    // rcprint.py:198
    public static Lst<string> dis(Code cb) {
        Dict<(string, Val), string> names = new(); Lst<string> @out = [];
        Dict<long, (string kind, Val at)> rl = new(cb.rel.Select(q => (q.o, q.y)));
        foreach (var i in md.disasm(cb.code, 0)) {
            string t = (i.mnemonic + " " + i.op_str).Strip();
            if (i.mnemonic.StartsWith('j') && i.op_str.StartsWith("0x")) t = i.mnemonic + " L";
            foreach (var k in range(i.size))
                if (rl.TryGet(i.address + k, out var y)) t += $" {{{(y.kind == "sym" ? names.SetDefault(y, "S" + (names.Count + 1)) : "L")}}}";
            @out.Add(t);
        }
        return @out;
    }

    // rcprint.py:217
    public static (Code?, string) objcode(string text, Lst<string> flags, string name) {
        text = rcname.expand(text);
        var r = rccl.compile_text(text, flags, want_obj: true);
        if (!on(r.obj)) return (null, (r.@out ?? "").Cut(-900));
        return (codebytes(new rccoff.Obj(r.obj!), name), "");
    }

    // rcprint.py:225
    public static Lst<(long, long)> oplist(rcil.Fun F) => new(F.rows.Where(r => (r.fl & 1) != 0).Select(r => (r.op != 0x103 ? r.op : 0x547, r.ty)));

    /// <summary>alias classes of the memory operands, numbered by first occurrence</summary>
    // rcprint.py:229
    public static Lst<long> aliaspat(rcil.Fun F) {
        Dict<Val, long> n = new(); Lst<long> @out = [];
        foreach (var r in F.rows)
            if ((r.fl & 1) != 0)
                foreach (var o in r.src! + r.dst!) if (o.k == 6) @out.Add(n.SetDefault(o.al, n.Count));
        return @out;
    }

    // rcprint.py:235
    public static Lst<long> words(string h) {
        var b = Bytes.FromHex(h);
        return new(range(fdiv(b.Count, 4)).Select(i => b.U32(4 * i)));
    }

    /// <summary>differing words of two records; words that hold addresses in both are left out</summary>
    // rcprint.py:240
    public static Lst<string> worddiff(string a, string b, params long[] skip) {
        static bool p(long x) => 0x10000 < x && x < 0xf0000000;
        return new(enumerate(zip(words(a), words(b))).Where(q => q.x.a != q.x.b && !skip.Contains(q.i * 4) && !(!(q.i == 3 && (q.x.a & 0xff) == (q.x.b & 0xff) && (q.x.a & 0xff) is > 0 and < 0x1b) && p(q.x.a) && p(q.x.b))).Select(q => F("+%x %x|%x", q.i * 4, q.x.a, q.x.b)));
    }

    /// <summary>everything that differs between two lists beyond the statement texts: Counter of descriptions</summary>
    // rcprint.py:247
    public static Counter<string> fielddiff(rcil.Fun F1, rcil.Fun F2) {
        Counter<string> @out = new();
        static Lst<rcil.Row> ins(rcil.Fun F) => new(F.rows.Where(r => (r.fl & 1) != 0));
        static Counter<string> non(rcil.Fun F) => new(F.rows.Where(r => (r.fl & 1) == 0 && r.kind != 0x19).Select(r => Fmt.F("%x/%x", r.kind, r.op)));
        var (ia, ib) = (ins(F1), ins(F2));
        var (ka, kb) = (non(F1), non(F2));
        foreach (var k in set(ka.Keys) | set(kb.Keys))
            if (ka[k] != kb[k]) @out[F("count of non-instruction %s %+d", k, max(-3, min(3, kb[k] - ka[k])))] += 1;
        if (ia.Count != ib.Count) {
            @out["instruction count"] += 1;
            return @out;
        }
        Dict<long, long> pair = new(), back = new();
        foreach (var (x, y) in zip(ia, ib)) {
            foreach (var z in worddiff(x.hex!, y.hex!, 0x20, 0x34, 0x38)) @out[F("tuple %03x %s", x.op, z)] += 1;
            foreach (var (la, lb) in new[] { (x.src!, y.src!), (x.dst!, y.dst!) })
                foreach (var (m, n) in zip(la, lb)) {
                    if (m.hex is not null && n.hex is not null) {
                        var (a, b) = m.k is 5 or 6 ? (m.hex, n.hex) : (m.hex.Cut(0, 0x58), n.hex.Cut(0, 0x58));
                        foreach (var z in worddiff(a, b, m.k == 6 ? [0x28] : [])) @out[F("leaf kind %x %s", m.k, z)] += 1;             // other leaves end at +0x2c
                    }
                    foreach (var (f, g) in new[] { (m.sym, n.sym), (m.msym, n.msym) })
                        if (on(f) && on(g)) {
                            pair.SetDefault(f!.Value, g!.Value);
                            back.SetDefault(g.Value, f.Value);
                        }
                }
        }
        foreach (var (u, v) in pair.Items) {
            var (a, b) = (F1.syms.Get(u), F2.syms.Get(v));
            if (on(a?.hex) && on(b?.hex)) {
                foreach (var z in worddiff(a!.hex!, b!.hex!, 0x20, 0x34, 0x38, 0x3c, 0x40)) @out[F("symbol kind %s %s", a.kind, z)] += 1;
                if (a.kind != b.kind) @out[F("symbol kind %s|%s", a.kind, b.kind)] += 1;
            }
        }
        foreach (var k in new long[] { 3, 4, 5 }) {                                                                       // order of the ids of the same objects
            var l = sorted(pair.Items.Where(q => F1.syms.Get(q.k)?.kind == k && F2.syms.Has(q.v) && (F1.syms[q.k].@base is null or 0 || F1.syms[q.k].@base == q.k)).Select(q => (F1.syms[q.k].id!.Value, F2.syms[q.v].id!.Value)));
            Lst<long> ids = new(l.Select(x => x.Item2));
            if (ids != sorted(ids)) @out[F("order of kind %d ids", k)] += 1;
        }
        return @out;
    }

    /// <summary>which record fields differ, functions with equal statements only: different code against equal code</summary>
    // rcprint.py:289
    public static void cmd_fields(Lst<string> names) {
        Dict<bool, long> n = new([(true, 0), (false, 0)]);
        Dict<bool, Counter<string>> c = new([(true, new()), (false, new())]);
        Dict<string, string> ex = new();
        foreach (var nm in names)
            foreach (var a in sample(nm)) {
                string p = $"{RT}/{a}.json", q = $"{RT}/{a}.il0";
                if (!File.Exists(p) || !File.Exists(q)) continue;
                var r = Json.obj(p);
                if (!on(r.Get("stm"))) continue;
                bool k = on(r.Get("code"));
                n[k] += 1;
                foreach (var w in fielddiff(truth_cap(a)!.F!, stored<rcil.Fun>(q)!)) {
                    c[k][w] += 1;
                    if (!k) ex.SetDefault(w, a);
                }
            }
        print(F("functions with equal statements: code differs %d, code equal %d", n[false], n[true]));
        var rank = sorted(c[false], w => (-((double)c[false][w] / max(1, n[false]) - (double)c[true][w] / max(1, n[true])), w));
        foreach (var w in rank.Cut(0, 60)) print(F("%4d of differing %4d of equal  %-62s %s", c[false][w], c[true][w], w.Cut(0, 62), ex[w]));
    }

    /// <summary>the lines of a difference without its head lines</summary>
    static Lst<string> changes(Lst<string> a, Lst<string> b) => new(difflib.unified_diff(a, b, lineterm: "", n: 0).Where(x => !x.StartsWith("---", "+++", "@@")));

    /// <summary>printed text against the true source's list and machine code -> result fields</summary>
    // rcprint.py:314
    public static Obj compare(Cap d, string text, string name = "rt_fn") {
        Obj res = new();
        var c = rcil0.capture(text, d.flags);
        var F2 = c.funcs.Get(name);
        if (F2 is null) {
            Lst<string> @out = new((c.@out ?? "").Lines().Where(x => x.Contains("error")));
            res["err"] = (on(@out) ? @out[0] : (c.@out ?? "").Cut(-200)).Cut(-200);
            return res;
        }
        store($"{RT}/{d.addr}.il0", F2);
        var (A, B) = (new Canon(d.F!).lines, new Canon(F2).lines);
        res["stm"] = A == B;
        if (A != B) res["diff"] = Val.Of(changes(A, B).Cut(0, 40));
        res["ops"] = oplist(d.F!) == oplist(F2);
        res["al"] = aliaspat(d.F!) == aliaspat(F2);
        static Lst<(Lst<long>, Lst<long>)> arcs(rcil.Fun F) => new((F.cfg ?? []).Select(g => (g.to, g.from)));
        res["cfg"] = arcs(d.F!) == arcs(F2);
        var (code, _) = objcode(text, d.flags, name);
        res["code"] = same_code(d.code, code);
        if (!on(res["code"]) && code is not null && d.code is not null) {
            var dl = changes(dis(d.code), dis(code));
            (res["rows"], res["asm"]) = (dl.Count, Val.Of(dl.Cut(0, 24)));
        }
        return res;
    }

    // rcprint.py:340
    public static Obj? roundtrip(string addr) {
        var d = truth_cap(addr);
        if (d is null || d.F is null || !on(d.ins)) return null;
        if (!d.coded) {
            (d.code, _) = objcode(d.text, d.flags, d.name!);
            d.coded = true;
            if (rcpe.EXT is null) store(file(addr), d);          // the folder belongs to the game: another project has functions at the same addresses
        }
        Obj res = new([("addr", addr), ("nstm", new Canon(d.F).lines.Count), ("nins", d.ins!.Count)]);
        string text;
        try {
            text = new rcil2c.Printer(d.F).text();
        } catch (rcil2c.Unsupported e) {
            res["unsup"] = e.Message;
            return res;
        }
        res["text"] = text;
        res.Update(compare(d, text));
        return res;
    }

    // rcprint.py:358
    public static Obj? one(Val a) {
        try {
            return roundtrip((string)a);
        } catch (Exception e) {                                                                                          // a printer bug must not stop the run
            return new([("addr", a), ("bug", F("%s: %s", errname(e), e.Message.Cut(0, 160)))]);
        }
    }

    public static readonly string HIST = rcpath.in_project("runs/rt_hist.jsonl");

    // rcprint.py:368
    public static void cmd_rt(Lst<string> a) {
        long? n = a.Contains("--n") ? int64(a[a.Index("--n") + 1]) : null;
        Lst<string> names = new(enumerate(a).Where(q => !q.x.StartsWith("--") && (q.i == 0 || a[q.i - 1] != "--n")).Select(q => q.x));
        Directory.CreateDirectory(RT);
        var (run, t0) = (strftime("%m-%d %H:%M:%S"), time());
        using (var h = writer(HIST, more: true))
            foreach (var nm in names)
                foreach (var v in Pool.map("rcprint.one", sample(nm).Cut(null, n), scripts.game.procs))
                    if (v.As<Obj>() is { } r) {
                        save($"{RT}/{r.Str("addr")}.json", Json.dumps(r));
                        h.WriteLine(Json.dumps(new Obj([("run", run), ("s", nm), ("a", r["addr"]), ("r", "".Join(new[] { "stm", "ops", "al", "code", "cfg" }.Select(k => on(r.Get(k)) ? k.Cut(0, 1) : "-")))])));
                    }
        print(F("done, %.0f s", time() - t0));
        flush();
        cmd_table(names);
        cmd_cmp(names);
    }

    /// <summary>functions that changed between the last two runs of the samples (s list, o operation order, a alias, c code)</summary>
    // rcprint.py:385
    public static void cmd_cmp(Lst<string> names) {
        Dict<string, Dict<string, string>> runs = new();
        foreach (var l in lines(HIST)) {
            var d = Json.loads(l).As<Obj>()!;
            if (names.Contains(d.Str("s"))) runs.SetDefault(d.Str("run"), () => new())[d.Str("a")] = d.Str("r");
        }
        if (runs.Count < 2) return;
        var y = runs.PopItem().Item2;
        Dict<string, string> x = new();
        foreach (var d in runs.Values) x.Update(d);                                                                      // the newest earlier result of each function
        foreach (var (k, w) in new[] { (3L, "code"), (0L, "list"), (4L, "flow") })
            foreach (var (nm, f) in new (string, Func<char, char, bool>)[] { ("lost", (p, q) => p != '-' && q == '-'), ("gained", (p, q) => p == '-' && q != '-') }) {
                Lst<string> z = new(y.Where(a => x.Has(a) && min(x[a].Length, y[a].Length) > k && f(x[a].At(k), y[a].At(k))));
                print(F("%s %s %d: %s", w, nm, z.Count, " ".Join(z.Cut(0, 14))));
            }
    }

    static readonly Rx ERR = re.compile(@"^.*?error");
    // rcprint.py:404
    public static void cmd_table(Lst<string> names) {
        Counter<string> tot = new(), why = new(); Dict<string, string> ex = new();
        foreach (var nm in names) {
            Counter<string> c = new();
            foreach (var a in sample(nm)) {
                string p = $"{RT}/{a}.json";
                if (!File.Exists(p)) continue;
                var r = Json.obj(p);
                c["n"] += 1;
                foreach (var k in new[] { "unsup", "err", "bug" })
                    if (on(r.Get(k))) {
                        c[k] += 1;
                        string w = k + ": " + ERR.sub("error", r.Str(k)).Cut(0, 110);
                        why[w] += 1;
                        ex.SetDefault(w, a);
                    }
                foreach (var k in new[] { "stm", "ops", "al", "cfg", "code" }) c[k] += int64(on(r.Get(k)));
                c["stm_not_code"] += int64(on(r.Get("stm")) && !on(r.Get("code")));
                c["code_not_stm"] += int64(on(r.Get("code")) && !on(r.Get("stm")));
            }
            foreach (var (k, m) in c.Items) tot[k] += m;
            print(nm, new Dict<string, long>(c));
        }
        print("total", new Dict<string, long>(tot));
        foreach (var (w, n) in why.MostCommon(30)) print(F("%4d  %s  e.g. %s", n, w, ex[w]));
    }

    // rcprint.py:431
    public static void cmd_show(Lst<string> a) {
        var d = truth_cap(a[0]);
        if (a.Contains("--stmts")) print("\n".Join(new rcil0.Stmts(d!.F!).text()));
        var r = roundtrip(a[0])!;
        print(r.Get("text", ""));
        foreach (var k in new[] { "unsup", "err", "stm", "ops", "al", "cfg", "code", "rows" }) if (r.Has(k)) print(k, "=", r[k]);
        print("\n".Join(r.TryGet("diff", out var q) ? texts(q) : []));
        print("\n".Join(r.TryGet("asm", out q) ? texts(q) : []));
    }

    public static void main(Lst<string> argv) {
        if (!on(argv)) print(DOC);
        else new Dict<string, Action<Lst<string>>>([("cap", cmd_cap), ("ops", cmd_ops), ("rt", cmd_rt), ("table", cmd_table), ("show", cmd_show), ("fields", cmd_fields), ("cmp", cmd_cmp)])[argv[0]](argv.Cut(1));
    }
}
