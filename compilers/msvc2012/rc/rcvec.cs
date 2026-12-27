/// <summary>rcvec: which instruction the compiler makes of each _mm_* intrinsic, asked of the compiler itself.
///
/// rcvec make        one small function per intrinsic of data/intrin.json is compiled; an intrinsic that becomes
///                      one instruction goes into data/vecops.json:
///                      mnemonic -> [{name, ret, args, order, imm}]   order: argument k is operand order[k]
/// rcvec show MN..   entries of a mnemonic</summary>
public static partial class rcvec {
    const string DOC = """
        rcvec: which instruction the compiler makes of each _mm_* intrinsic, asked of the compiler itself.

            rcvec make        one small function per intrinsic of data/intrin.json is compiled; an intrinsic that becomes
                                 one instruction goes into data/vecops.json:
                                 mnemonic -> [{name, ret, args, order, imm}]   order: argument k is operand order[k]
            rcvec show MN..   entries of a mnemonic

        """;
    /// <summary>the table that `make` writes</summary>
    public static string OUT = rcpath.in_compiler("data/vecops.json");
    public static readonly Lst<string> VEC = ["__m128", "__m128d", "__m128i"];
    public static readonly Set<string> MOVES = ["movaps", "movapd", "movdqa", "movups", "movupd", "movdqu", "ret", "mov", "lea"];
    public static readonly Lst<string> FLAGS = ["/O2", "/GS-", "/MD", "/EHsc", "/GR"];
    public const long IMM = 3;

    static Lst<string> texts(Val v) => new(v.As<Lst<Val>>()!.Select(t => (string)t));
    static Lst<long> consts(Obj d) => new(d.List("const").Select(i => (long)i));

    /// <summary>text of the function for one intrinsic</summary>
    // rcvec.py:24
    public static string func(long k, Obj d) {
        Lst<string> P = [], A = [];
        foreach (var (i, t) in enumerate(texts(d["args"]))) {
            if (consts(d).Contains(i)) {
                A.Add(str(IMM));
                continue;
            }
            P.Add(F("%s a%d", t, i));
            A.Add(F("a%d", i));
        }
        string r = d["ret"] == "void" ? "" : "return ";
        return F("extern \"C\" __declspec(noinline) %s q%d(%s) { %s%s(%s); }\n", d.Str("ret"), k, ", ".Join(P), r, d.Str("name"), ", ".Join(A));
    }

    /// <summary>{number: instructions}; functions the compiler refuses are left out</summary>
    // rcvec.py:37
    public static Dict<long, Lst<string>> compiled(Lst<(long k, string t)> L) {
        Dict<long, Lst<string>> @out = new(); Lst<Lst<(long k, string t)>> todo = [L];
        while (on(todo)) {
            var G = todo.Pop();
            if (!on(G)) continue;
            var r = rccl.compile_text("#include <intrin.h>\n#include <immintrin.h>\n" + "".Join(G.Select(g => g.t)), FLAGS);
            if (r.rc == 0)
                foreach (var (k, _) in G) {
                    var f = r.funcs.Get(F("q%d", k));
                    if (f is not null) @out[k] = new(f.ins.Select(x => re.sub(@"\s+", " ", x.text).Strip()));
                }
            else if (G.Count > 1) {
                var bad = set(re.findall(@"c\.cpp\((\d+)\) : (?:fatal )?error", r.@out!).Select(n => int64(n) - 3)) & set(range(G.Count));
                if (on(bad)) todo.Add(new(enumerate(G).Where(q => !bad.Has(q.i)).Select(q => q.x)));
                else todo.Extend([G.Cut(null, G.Count / 2), G.Cut(G.Count / 2)]);
            }
        }
        return @out;
    }

    static readonly Rx MEM = re.compile(@"\[(\w+)\]");

    /// <summary>how the one instruction of an intrinsic takes its arguments</summary>
    // rcvec.py:59
    public static (string, Obj)? entry(Obj d, Lst<string> L) {
        Dict<string, long> where = new();                                // register -> argument number
        Lst<Lst<string>> regs = [["rcx", "ecx", "xmm0"], ["rdx", "edx", "xmm1"], ["r8", "r8d", "xmm2"], ["r9", "r9d", "xmm3"]];
        var args = texts(d["args"]); var @const = consts(d);
        Lst<long> var = new(range(args.Count).Where(i => !@const.Contains(i)));
        foreach (var (n, i) in enumerate(var))
            if (n < 4)
                foreach (string r in regs[n]) where[r] = i;
        long? at(string o) {
            var s = MEM.search(o);
            return where.TryGet(s is not null ? s.g(1) : o, out long a) ? a : null;
        }
        Lst<(string, Lst<string>)> real = [];
        foreach (string t in L) {
            var (m, _, ops) = t.Partition(" ");
            Lst<string> o = on(ops) ? new(ops.SplitBy(",").Select(q => q.Strip())) : [];
            if (MOVES.Has(m)) {
                if (o.Count == 2) {
                    long? a = at(o[1]);
                    if (o[0].Contains('[')) {
                        if (a is not null && d["ret"] == "void") real.Add((m, o));
                    } else if (a is not null) where[o[0]] = a.Value;
                }
                continue;
            }
            real.Add((m, o));
        }
        if (real.Count != 1) return null;
        var (mn, O) = real[0];
        Lst<long?> pos = new(O.Select(at));
        Lst<long?> order = new(range(args.Count).Select(_ => (long?)null));
        foreach (long i in var) {
            if (!pos.Contains(i)) return null;
            order[i] = pos.Index(i);
        }
        foreach (long i in @const) {
            order[i] = O.Count - 1;
            Int imm;
            try {
                imm = int128(O[-1], O[-1].EndsWith("H") ? 16 : 0);
            } catch (Exception e) when (isValue(e)) {
                return null;
            }
            if (imm != IMM) return null;
        }
        if (var.Count == 1 && O.Count > 1 && !on(@const) || var.Count == 1 && O.Count > 2) order[var[0]] = 1;      // one source: operand 0 is only written
        return (mn, new([("name", d["name"]), ("ret", d["ret"]), ("args", d["args"]), ("order", Val.Of(new Lst<Val>(order.Select(q => (Val)q)))), ("imm", d["const"])]));
    }

    // rcvec.py:107
    public static void make() {
        var D = Json.obj(rcpath.in_compiler("data/intrin.json"));
        Lst<(long, string)> L = []; Dict<long, Obj> by = new();
        foreach (var v in D.Values)
            foreach (var q in v.As<Lst<Val>>()!) {
                var d = q.As<Obj>()!;
                var types = texts(d["args"]) + [d.Str("ret")];
                if (d.Str("name").StartsWith("_mm_") && types.Any(t => VEC.Contains(t)) && !" ".Join(types).Contains("__m64")) {
                    Lst<Obj> V = [d];
                    if (texts(d["args"]).Contains("int") && !on(d["const"]))                 // shift by a constant
                        V.Add(new(d.Items) { ["const"] = Val.Of(new Lst<Val>(enumerate(texts(d["args"])).Where(p => p.x == "int").Select(p => (Val)p.i))) });
                    foreach (var x in V) {
                        by[L.Count] = x;
                        L.Add((L.Count, func(L.Count, x)));
                    }
                }
            }
        var R = compiled(L);
        Obj T = new(), more = new();
        foreach (var (k, ins) in R.Items) {
            var e = entry(by[k], ins);
            if (e is (string mn, Obj how)) T.SetDefault(mn, () => Val.Of(new Lst<Val>())).As<Lst<Val>>()!.Add(Val.Of(how));
            else more[by[k].Str("name")] = Val.Of(new Lst<Val>(ins.Select(t => (Val)t)));
        }
        save(OUT, Json.dumps(new Obj([("one", Val.Of(T)), ("more", Val.Of(more))]), indent: 0));
        print(F("intrinsics %d, compiled %d, one instruction %d in %d mnemonics, more %d",
            L.Count, R.Count, sum(T.Values, v => v.As<Lst<Val>>()!.Count), T.Count, more.Count));
    }

    // rcvec.py:133
    public static void main(Lst<string> argv) {
        if (on(argv) && argv[0] == "make") make();
        else if (on(argv) && argv[0] == "show") {
            var T = Json.obj(OUT);
            foreach (string m in argv.Cut(1)) {
                var one = T.Sub("one").Get(m);
                print(m, on(one) ? one : T.Sub("more").Get(m));
            }
        } else print(DOC);
    }
}
