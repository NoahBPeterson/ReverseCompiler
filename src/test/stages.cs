using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

/// <summary>the C# half of stages.py: the state of the reader after every stage as text, the same text as in Python.
/// rc stages OUT PROCS [n=N]: the functions of OUT.lst to OUT.cs.jsonl;  rc stages show ADDR STAGE[#n] [axis=value ..];  rc stages one OUT PROCS [n=N] [texts=60]: the whole reader, OUT.one.cs.jsonl
/// The passes of the constructor of rclow.Lift are seen only in the program that `stages.py tap` builds (calls of Lift.Tap put behind each pass in a copy of rclow.cs)</summary>
public static class stages {
    static readonly HashSet<string> DEEP = ["Ins", "Op", "Block"], MARK = ["handler_rva", "ts", "targets", "args"], SKIP = ["dec", "fn", "ins", "B", "S", "order", "B0", "opts", "sem", "opt", "L"];

    static object? Un(object? x) { while (x is Val v) x = v.Obj; return x; }

    /// <summary>a value as text, as P in stages.py</summary>
    static void P(StringBuilder b, object? x, int deep = 0) {
        x = Un(x);
        switch (x) {
            case null: b.Append("None"); return;
            case bool t: b.Append(t ? '1' : '0'); return;
            case long or int or Int or System.Numerics.BigInteger or ulong: b.Append(x.ToString()); return;
            case double d: b.Append(repr(d)); return;
            case string s: b.Append('\'').Append(s).Append('\''); return;
            case Bytes y: b.Append('b').Append(y.Hex()); return;
            case rclow.Ty T: b.Append($"[{T.c}, {T.n}]"); return;
            case rclow.Mem m: List(b, [m.s, m.d, m.va, m.so], deep); return;
            case rclow.Def q: b.Append('D').Append(q.id).Append(':'); P(b, q.loc); return;
            case rcsem.V v: b.Append($"V{v.id}:{v.op}:{v.w}{v.t}"); return;
            case rclow.N: b.Append('N'); return;
            case rclow.St: b.Append("St"); return;
            case rclow.Blk: b.Append("Blk"); return;
            case rcil.Leaf or rcil.Row or rcil.Sym: Rec(b, x); return;
            case rcdec.Sig or rcsem.CallX or rcsem.RetX: Marked(b, Fields(x), deep); return;
            case ISet s: { var L = s.All().Select(y => Text(y, deep)).ToList(); L.Sort(StringComparer.Ordinal); b.Append('{').AppendJoin(", ", L).Append('}'); return; }
            case IDict d when d.Pairs().Any(q => Un(q.Item1) is string k && MARK.Contains(k)): Marked(b, d.Pairs().Select(q => ((string)Un(q.Item1)!, q.Item2)).OrderBy(q => q.Item1, StringComparer.Ordinal), deep); return;
            case IDict d: { b.Append('{'); bool more = false; foreach (var (k, v) in d.Pairs()) { if (more) b.Append(", "); more = true; P(b, k, deep); b.Append(": "); P(b, v, deep); } b.Append('}'); return; }
            case ITuple t: { var L = new List<object?>(); for (int i = 0; i < t.Length; i++) L.Add(t[i]); List(b, L, deep); return; }
            case Tup t: List(b, t.Cast<object?>(), deep); return;
            case System.Collections.IEnumerable e: List(b, e.Cast<object?>(), deep); return;
        }
        string n = x.GetType().Name;
        if (!DEEP.Contains(n) && deep < 6 && x.GetType().GetMethod("<Clone>$") is not null) { Marked(b, Fields(x), deep); return; }       // a record: a dictionary with fixed keys in Python
        if (!DEEP.Contains(n) || deep >= 6) { b.Append('?'); return; }
        b.Append(n).Append('('); bool sep = false;
        foreach (var (k, v) in Fields(x)) if (!Empty(v)) { if (sep) b.Append(", "); sep = true; b.Append(k).Append('='); P(b, v, deep + 1); }
        b.Append(')');
    }
    /// <summary>a dictionary with fixed keys: by name, without empty values</summary>
    static void Marked(StringBuilder b, IEnumerable<(string, object?)> F, int deep) { b.Append('{'); bool more = false; foreach (var (k, v) in F) if (!Empty(v)) { if (more) b.Append(", "); more = true; b.Append(k).Append(": "); P(b, v, deep + 1); } b.Append('}'); }
    static string Text(object? x, int deep = 0) { var b = new StringBuilder(); P(b, x, deep); return b.ToString(); }
    static void List(StringBuilder b, IEnumerable<object?> L, int deep) { b.Append('['); bool more = false; foreach (var y in L) { if (more) b.Append(", "); more = true; P(b, y, deep); } b.Append(']'); }

    static bool Empty(object? v) => Un(v) switch { null => true, bool t => !t, long n => n == 0, Int n => n == 0, double d => d == 0, string s => s.Length == 0, ICount c => c.Count == 0, Delegate => true, _ => false };

    static readonly Dictionary<Type, FieldInfo[]> _f = [];
    static string Name(FieldInfo f) => f.Name.StartsWith('<') ? f.Name[1..f.Name.IndexOf('>')] : f.Name;
    /// <summary>fields and simple properties of an object by name</summary>
    static IEnumerable<(string, object?)> Fields(object o) {
        if (!_f.TryGetValue(o.GetType(), out var F))
            _f[o.GetType()] = F = o.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Where(f => !f.IsDefined(typeof(SkipAttribute))).OrderBy(Name, StringComparer.Ordinal).ToArray();
        return F.Select(f => (Name(f), f.GetValue(o)));
    }

    static void Ser(StringBuilder b, rclow.N? n) {
        if (n is null) { b.Append("None"); return; }
        b.Append('(').Append(n.op).Append(' '); P(b, n.T); b.Append(' '); P(b, n.x); b.Append(" [");
        for (int i = 0; i < n.a.Count; i++) { if (i > 0) b.Append(' '); Ser(b, n.a[i]); }
        b.Append(']'); if (n.d is not null) b.Append(" {").AppendJoin(",", n.d.Select(q => q.id).Order()).Append('}');
        b.Append(')');
    }

    public static string Lift(rclow.Lift L) {
        var b = new StringBuilder();
        if (L.order is not null) foreach (var i in L.order) {
            var k = L.B[i]; b.Append($"B{i} succ="); P(b, k.succ); b.Append(" pred="); P(b, k.pred); b.Append(" term="); P(b, k.term); b.Append(" next="); P(b, k.next); b.Append('\n');
            foreach (var s in k.S) {
                b.Append("  ").Append(s.kind).Append(' '); if (Un(s.d) is rclow.N p) Ser(b, p); else P(b, s.d);
                b.Append(" k=").Append(s.k).Append(" x="); P(b, s.x); b.Append(" alt="); P(b, s.alt); b.Append(" | "); Ser(b, s.e); b.Append('\n');
            }
        }
        b.Append(Plain(L)); return b.ToString().TrimEnd('\n');
    }
    static string Plain(object o) => string.Join("\n", Fields(o).Where(f => !SKIP.Contains(f.Item1) && !Empty(f.Item2)).Select(f => (f.Item1, Text(f.Item2))).Where(f => f.Item2 != "{}").Select(f => $"{f.Item1} = {f.Item2}"));

    static void Rec(StringBuilder b, object r) {
        b.Append('{'); bool more = false;
        foreach (var (k, v) in Fields(r)) {
            if (Un(v) is null) continue;
            if (more) b.Append(", "); more = true; b.Append(k).Append(": "); P(b, v);
        }
        b.Append('}');
    }
    static string Fun(rcil.Fun F) {
        var L = F.rows.Select(r => Text(r)).ToList();
        L.AddRange(F.syms.Items.Select(q => $"{q.Item1} {Text(q.Item2)}"));
        L.AddRange(Fields(F).Where(f => f.Item1 is not ("rows" or "syms" or "formals") && !Empty(f.Item2)).Select(f => $"{f.Item1} = {Text(f.Item2)}"));
        if (F.formals is not null) L.AddRange(F.formals.Select(o => Text(o)));
        return string.Join("\n", L);
    }

    static string Fn(rcfn.Fn f) => string.Join("\n", f.blocks.Select(x => Text(x))) + "\n" + string.Join("\n", f.ins.Select(x => Text(x))) + "\n" + Plain(f);

    static readonly FieldInfo? tap = typeof(rclow.Lift).GetField("tap", BindingFlags.Public | BindingFlags.Static);

    /// <summary>calls put(stage, text) for every stage of one function</summary>
    static void Stages(string addr, Obj opts, Action<string, string> put, long size) {
        rclow.Def._n = 0; rcsem.V._n = 0; rclow.Lift.RESULT?.Clear();                 // lifts of called functions happen in every run, not only when no function before asked for them
        put("fn0", Fn(new rcfn.Fn(int64(addr, 16), size)));
        var D = new rcdec.Dec(addr, new Obj([("join", 1), ("xleft", opts.Get("xleft", ""))]));
        put("fn", Fn(D.fn));
        put("dec", Plain(D));
        tap?.SetValue(null, (Action<string, rclow.Lift>)((n, l) => put(n, Lift(l))));
        rclow.Lift L;
        try { L = new rclow.Lift(addr, Opts(opts), D); } finally { tap?.SetValue(null, null); }
        if (tap is null) put("squeezed", "");                                      // no pass is seen in the main program: only a mark that is never compared
        var R = new rclow.Rows(L);
        put("rows", Fun(R.F));
        var F = R.F.deepcopy(); rcun.undo(F);
        put("undo", Fun(F));
        put("text", rclow.text(addr, Texts(opts), L));
    }
    static Obj Opts(Obj o) => new(o.Items);
    static Dict<string, string> Texts(Obj o) { var r = new Dict<string, string>(); foreach (var (k, v) in o.Items) r[k] = (string)v; return r; }

    /// <summary>stage alts: every alternative of the first text with the hash of the text it makes; then the same for three of these texts</summary>
    static void Alts(string text, Action<string, string> put, bool full = false) {
        List<rcread.Src> One(rcread.Src s) {
            var A = new List<(string kind, string name, string h, rcread.Src? o, string? t)>();
            foreach (var (kind, name, f) in rcread.alternatives(s)) {
                rcread.Src? o = null; string? t;
                try { o = f(s); t = o?.text(); } catch (Exception e) { o = null; t = errname(e) + (errname(e) is "IndexError" or "KeyError" ? "" : ": " + e.Message); }
                A.Add((kind, name, t is null ? "-" : md5(t), o, t));
            }
            put("alts", string.Join("\n", A.Select(a => $"{a.kind} | {a.name} | {a.h}" + (full && !string.IsNullOrEmpty(a.t) ? "\n" + a.t : ""))));
            return A.Where(a => a.o is not null).OrderBy(a => a.h, StringComparer.Ordinal).Take(3).Select(a => a.o!).ToList();
        }
        if (env("RC_ALTS") == "0") return;
        foreach (var o in One(new rcread.Src(text)).Take(env("RC_ALTS") == "1" ? 0 : 3)) One(o);
    }

    public static object? Job(Val a) {
        string addr = (string)a[0]; var R = new Lst<string>();
        foreach (var o in a[1].As<Lst<Val>>()!) {
            var S = new Lst<Val>(); var r = new Obj([("a", addr), ("o", o), ("s", Val.Of(S))]); var opts = o.As<Obj>()!;
            void Put(string n, string t) { if (tap is not null || n != "squeezed") S.Add(Val.Of(new Lst<string>([n, md5(t)]))); }
            try {
                Stages(addr, opts, Put, (long)a[2]);
                if (opts.Count == 0) { var t = rcread.start(addr); Put("start", t ?? ""); if (on(t)) Alts(t!, Put); }
            }
            catch (Exception e) { r["x"] = $"{errname(e)}: {e.Message.Cut(0, 200)}"; r["at"] = (e.StackTrace ?? "").Split('\n')[0].Trim(); }
            R.Add(Json.dumps(r));
        }
        return Val.Of(R);
    }
    static string md5(string t) => Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(t)))[..12];

    /// <summary>the whole reader on one function, without what depends on the clock</summary>
    public static object? Whole(Val a) {
        var r = rcread.one(((string)a[0], a[1].As<Obj>()!)); r.Pop("sec", default); r.Pop("tb", default); return Json.dumps(r);
    }

    sealed class Done : Exception;

    public static void main(Lst<string> a) {
        var o = new Dict<string, string>(); foreach (var s in a) if (s.Contains('=')) { var (k, _, v) = s.Partition("="); o[k] = v; }
        if (a[0] == "show") {
            a = [.. a.Where(s => !s.Contains('='))]; var (n, _, q) = a[2].Partition("#"); long k = q == "" ? 1 : int64(q); var got = new Lst<string>(); var opts = new Obj(); foreach (var (x, v) in o.Items) if (x is not ("width" or "size" or "full")) opts[x] = v;
            try {
                void Put(string s, string t) { if (s == n) { got.Add(t); if (got.Count >= k) throw new Done(); } }
                if (n is "start" or "alts") { var t = rcread.start(a[1]); Put("start", t ?? "None"); if (on(t)) Alts(t!, Put, o.Has("full")); }
                else Stages(a[1], opts, Put, int64(o.Get("size", "0")));
            }
            catch (Done) { }
            catch (Exception e) { got.Add($"{errname(e)}: {e.Message}"); warn(e.StackTrace ?? ""); }
            print(got.Count > 0 ? got[-1] : ""); return;
        }
        if (a[0] == "one") {
            var Y = Json.loads(File.ReadAllText(a[1] + ".lst")).As<Lst<Val>>()!.ToList(); if (o.TryGet("n", out var c)) Y = Y.Take((int)int64(c)).ToList();
            var q = new Obj([("texts", "60"), ("secs", "100000")]); foreach (var (x, v) in o.Items) if (x != "n") q[x] = v;
            using var w = new StreamWriter(a[1] + ".one.cs.jsonl", false, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
            foreach (var l in Pool.map("stages.Whole", Y.Select(x => (object?)Val.Of(new Lst<Val>([x[0], Val.Of(q)]))), int64(a[2]))) w.WriteLine((string)l);
            print(Y.Count, "functions"); return;
        }
        var X = Json.loads(File.ReadAllText(a[0] + ".lst")).As<Lst<Val>>()!.ToList(); if (o.TryGet("n", out var m)) X = X.Take((int)int64(m)).ToList();
        using var f = new StreamWriter(a[0] + ".cs.jsonl", false, new UTF8Encoding(false)) { NewLine = "\n" };
        foreach (var L in Pool.map("stages.Job", X.Select(x => (object?)x), int64(a[1]))) foreach (var l in L.As<Lst<Val>>()!) f.WriteLine((string)l);
        print(X.Count, "functions");
    }
}
