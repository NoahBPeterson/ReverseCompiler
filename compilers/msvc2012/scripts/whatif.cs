namespace scripts;
using model;

/// <summary>whatif ADDR .. [skip=N]: known functions whose first list is printed back as C++: the list of the true source and that of the printed text stand behind the inliner side by side (GlobalOptimize 1009c270).  Kind by kind the text's
/// list gets the values of the true one, and the model of the whole back end  says whether the bytes are right then: what the text has to get right, and what does not matter</summary>
public static class whatif {
    const long FRONT = 0x1009c270;
    sealed record Cell(char what, long p, long kind, long op);
    static List<Cell> cells(Mem m) {
        var L = new List<Cell>(); void leaf(Tu o) { if (o.no) return; L.Add(new('o', o.p, o.kind, o.op)); if (o.kind is 5 or 6) { leaf(o.@base); leaf(o.index); } }
        foreach (var x in m.list()) { if (x.kind == 0x16) continue; L.Add(new(x.instr ? 'x' : 'm', x.p, x.kind, x.op)); if (x.instr) { foreach (var o in x.srcs()) leaf(o); foreach (var o in x.dsts()) leaf(o); } } return L;
    }
    /// <summary>every instruction as text without the numbers of variables</summary>
    static List<string> shape(Mem m) {
        string leaf(Tu o) => o.no ? "" : o.kind switch { 1 => $"t{o.size}", 2 => $"{(o.sym.cls is 7 or 8 ? "g" : o.sym.cls == 3 ? "t" : "v")}{o.size}", 3 => "&" + (o.sym.cls is 7 or 8 ? "g" : "v") + o.sym.off, 7 => "#" + o.val + ":" + o.size + ((o.cc & 0x1f) == 0x1e ? "m" : ""), 5 or 6 => $"[{(o.msym.no ? "" : (o.msym.cls is 7 or 8 ? "g" : "v"))}+{leaf(o.@base)}+{leaf(o.index)}+{o.disp}]{o.size}", _ => $"k{o.kind:x}" };
        return m.list().Where(x => x.kind != 0x16).Select(x => x.instr ? $"{x.op:x} {x.size}/{x.cls} {string.Join(",", x.dsts().Select(leaf))} <- {string.Join(",", x.srcs().Select(leaf))}" : $"{x.op:x}").ToList();
    }
    static long pas(Mem m, Cell c) => c.what == 'o' ? c.kind == 6 ? m.u32(c.p + 0x28) : c.kind == 0xb ? m.u32(c.p + 0x24) : 0 : 0;
    static HashSet<long> touches(Mem m, long k) { long s = m.u32(m.T(0xebc8) + k * 4); return s == 0 ? [] : m.members(s).ToHashSet(); }
    static readonly bool NAMES = env("WI_NAMES") == "1"; static readonly HashSet<string> told = [];
    /// <summary>WI_NAMES=1: every variable that has a name on one side only: how often it is set and read, and by what it is set</summary>
    static void named(Mem m, long sym, bool want) {
        int sets = 0, reads = 0, at = 0, i = 0; string by = ""; long root = m.sy(sym).@base.p; bool mine(Tu o) => !o.no && (o.kind is 1 or 2 or 3 && o.sym.@base.p == root); 
        int count(Tu o) => o.no ? 0 : mine(o) ? 1 : o.kind is 5 or 6 ? count(o.@base) + count(o.index) : 0;
        foreach (var x in m.list()) { i++; if (!x.instr) continue; foreach (var o in x.srcs()) reads += count(o); foreach (var o in x.dsts()) if (mine(o)) { sets++; at = i; by = $"{x.op:x} <- " + string.Join(",", x.srcs().Select(o => o.kind switch { 1 => "tree", 2 => "variable", 3 => "address", 5 or 6 => "memory", 7 => "constant", _ => "k" + o.kind })); } else reads += count(o); }
        var y = m.sy(sym); string line = $"    {(want ? "named in the source, nameless in the text" : "nameless in the source, named in the text")}: {y.cls} size {y.size}, set {sets} read {reads}, {by}"; if (told.Add(line + sym)) print(line);
    }
    static long symbol(Mem m, Cell c) => c.what == 'o' ? c.kind is 1 or 2 or 3 ? m.u32(c.p + 0x24) : c.kind is 5 or 6 ? m.u32(c.p + 0x2c) : 0 : 0;
    /// <summary>which bytes of a record belong to a kind of fact</summary>
    static readonly (string name, char what, int[] at)[] KINDS = [
        ("mark of a constant", 'o', [0xf]), ("flags of an operand", 'o', [0x1c, 0x1d, 0x1e, 0x1f]), ("type of an operand", 'o', [0x10, 0x11, 0x12, 0x13]), ("alignment of a place", 'a', [0x3c, 0x3d]),
        ("type of an operation", 'x', [0x10, 0x11, 0x12, 0x13]), ("bits of an operation", 'x', [0xd, 0xe, 0xf]),
        ("type of a variable", 's', [0, 1, 2, 3, 0x24, 0x25, 0x26, 0x27]), ("flags of a variable", 's', [9, 0xa, 0xb]), ("alignment of a variable", 's', [0x30, 0x31]),
        ("front end: flags", 'f', [0x20, 0x21, 0x22, 0x23]), ("front end: type", 'f', [0x3b, 0x3c, 0x3d, 0x3e, 0x1c, 0x1d, 0x1e, 0x1f]), ("front end: storage", 'f', [0x3f, 0x40, 0x41, 0x42, 0x43]),
        ("front end: kind and scope", 'f', [0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3a]), ("front end: has a name", 'n', [4]), ("front end: last word", 'f', [0x5c, 0x5d, 0x5e, 0x5f]), ("front end: order", 'f', [0x2c, 0x2d, 0x2e, 0x2f]), ("operand: sort key", 'o', [0x18, 0x19, 0x1a, 0x1b]), ("line of an instruction", 'x', [0x20, 0x21, 0x22, 0x23]),
    ];
    static byte[] raw(Mem m, long p, int n) { var b = new byte[n]; for (int i = 0; i < n; i++) try { b[i] = (byte)m.u8(p + i); } catch (MemoryError) { } return b; }
    /// <summary>the numbers of the symbols that are free, in the order in which SymMakeSym takes them again (+0x2c temporaries, +0x30 locals)</summary>
    static List<long> frees(Mem m, long at) { var L = new List<long>(); for (long x = m.u32(m.T(0x11534) + at); x != 0 && L.Count < 100000; x = m.u32(x + 0x2c)) L.Add(m.u32(x + 0x20)); return L; }
    sealed class Facts { public List<long>[] free = []; public long next; public List<(string at, List<string> L)> trail = []; public List<long> reads = []; public HashSet<long> paged = []; public HashSet<(int, int)> meet = []; public List<(int i, string what, long n)> places = []; public Alias4? alias;  public byte[] own = [], fn = []; public Dictionary<int, byte[]> callee = []; public List<string> graph = []; public List<Cell> cells = []; public Dictionary<int, byte[]> cell = [], sym = [], fe = []; public Dictionary<int, long> number = [], whole = [], mine = []; public List<int>? bytes; public Dictionary<int, long> pas = []; public Dictionary<long, HashSet<long>> touch = [], kept = []; public string err = "", marks = ""; public List<string> shape = []; }
    /// <summary>the tables of the alias pass: thresholds, for every number its places (variables by number, the common set variables by the TLS field that holds them), the variables' bits, the numbers it touches; rows of the pieces</summary>
    sealed class Alias4 { public Dictionary<long, long> word = []; public List<List<(int what, long id)>> places = []; public List<HashSet<long>> bits = [], touch = []; public List<long[]> rows = []; public Dictionary<int, long> at = []; public Dictionary<long, HashSet<long>> sets = []; public List<byte> floats = [], pointers = []; }
    static readonly long[] WORDS = [0xebc4, 0xec2c, 0xec3c, 0xec40, 0xec48, 0xec60, 0xec68, 0xec6c, 0xec7c, 0xec9c, 0xebcc, 0xebdc, 0xebe0, 0xeca4, 0xeca8, 0xecac, 0xecb0], NUMBERS = [0xebf8, 0xebfc, 0xec00, 0xec24], COMMON = [0xec30, 0xec34, 0xec38];
    static Alias4 tables(Mem m, List<Cell> C) {
        var A = new Alias4(); foreach (long w in WORDS) A.word[w] = m.T(w); long n = m.T(0xec48), top = m.T(0xebc4);
        for (long k = 0; k < n; k++) {
            var L = new List<(int, long)>(); for (long c = m.u32(m.T(0xebf0) + k * 4); c != 0; c = m.u32(c)) { long y = m.u32(c + 4); int f = Array.FindIndex(COMMON, z => m.T(z) == y); if (f >= 0) L.Add((f, 0)); else if (m.u8(y + 8) == 0xc) { for (long e = m.u32(y + 0x38); e != 0; e = m.u32(e)) L.Add((-1, m.u32(m.u32(e + 4) + 0x20))); } else L.Add((-1, m.u32(y + 0x20))); } A.places.Add(L);
            var B = new HashSet<long>(); long x = m.u32(m.T(0xebf4) + k * 4); if (x != 0 && m.u32(x) is var words && words != 0) for (long i = 0; i < m.u32(x + 4) >> 8; i++) if ((m.u8(words + (i >> 3)) >> (int)(i & 7) & 1) != 0) B.Add(i); A.bits.Add(B); A.floats.Add((byte)m.u8(m.T(0xec0c) + k)); A.pointers.Add((byte)m.u8(m.T(0xec10) + k));
        }
        for (long k = 0; k <= top; k++) A.touch.Add(touches(m, k)); for (long k = n; k <= top; k++) A.rows.Add([.. Enumerable.Range(0, 4).Select(j => m.u32(m.T(0xec1c) + (k - n) * 0x10 + j * 4))]);
        foreach (long f in NUMBERS) if (m.T(f) != 0) A.sets[f] = [.. m.members(m.T(f))]; for (int i = 0; i < C.Count; i++) if (pas(m, C[i]) is var z && z != 0) A.at[i] = z; return A;
    }
    /// <summary>puts them in the place of the text's own tables</summary>
    static void put(Mem m, List<Cell> C, Alias4 A, Dictionary<long, long> id) {              // id: number of a variable there -> its record here
        long n = A.word[0xec48], top = A.word[0xebc4], size = m.T(0xec50), many = top + 64; foreach (var (w, v) in A.word) m.w32(m.tls + w, v); long table(long w, long bytes) { long t = m.alloc(bytes); m.w32(m.tls + w, t); return t; }
        long lists = table(0xebf0, many * 4), bits = table(0xebf4, many * 4), touch = table(0xebc8, many * 4), rows = table(0xec1c, many * 16), fl = table(0xec0c, many), pt = table(0xec10, many); m.w32(m.tls + 0xebd0, many); m.w32(m.tls + 0xec20, many);
        for (int k = 0; k < n; k++) {
            long last = 0; foreach (var (what, i) in A.places[k]) { long y = what >= 0 ? m.T(COMMON[what]) : id.GetValueOrDefault(i); if (y == 0) continue; long c = m.alloc(8); m.w32(c + 4, y); if (last == 0) m.w32(lists + k * 4, c); else m.w32(last, c); last = c; }
            long x = m.alloc(8), words = m.alloc(size / 8 + 16); m.w32(x, words); m.w32(x + 4, size << 8); m.w32(bits + k * 4, x); foreach (long i in A.bits[k]) if (id.TryGetValue(i, out long s) && m.u32(s + 0x20) is var j && j < size) m.w8(words + (j >> 3), m.u8(words + (j >> 3)) | 1L << (int)(j & 7)); m.w8(fl + k, A.floats[k]); m.w8(pt + k, A.pointers[k]);
        }
        for (int k = 0; k <= top; k++) { long s = m.emptySet(0); foreach (long j in A.touch[k]) m.put(s, j); m.w32(touch + k * 4, s); } for (int k = 0; k < A.rows.Count; k++) for (int j = 0; j < 4; j++) m.w32(rows + k * 16 + j * 4, A.rows[k][j]);
        foreach (long f in NUMBERS) if (A.sets.TryGetValue(f, out var H)) { long s = m.emptySet(0); foreach (long j in H) m.put(s, j); m.w32(m.tls + f, s); } else m.w32(m.tls + f, 0); foreach (var (i, z) in A.at) if (i < C.Count) m.w32(C[i].p + (C[i].kind == 6 ? 0x28 : 0x24), z);
    }
    /// <summary>where the alias number of a variable stands: its cell in the thread's table of front-end symbols</summary>
    static long home(Mem m, long v) { long f = m.u32(m.u32(v + 0xc) + 4); if (f != 0) for (long e = m.T(0x858 + (m.u32(f + 0x28) & 0x3ff) * 4); e != 0; e = m.u32(e)) if (m.u32(e + 4) == f) return e + 0xc; return 0; }
    /// <summary>everything that reads or writes memory: number in the list, a name for it, its alias number</summary>
    static List<(int i, string what, long n)> accesses(Mem m) {
        var L = new List<(int, string, long)>(); int at = 0; string show(Tu o) => o.kind == 0xb ? "set" : o.@base.no ? "?" : "*"; var X = m.list().Where(x => x.kind != 0x16).ToList();
        foreach (var x in X) { if (x.instr) foreach (var (o, way) in x.srcs().Select(o => (o, "reads")).Concat(x.dsts().Select(o => (o, "writes")))) {
                if (o.kind is 5 or 6 && o.kind == 6) L.Add((at, $"{(x.op == 0x545 ? "argument" : "access")} {way} *p", o.aset)); else if (o.kind == 0xb) L.Add((at, $"{(x.kind == 0xe ? "call" : $"op {x.op:x}")} {way}", m.u32(o.p + 0x24))); else if (o.kind == 2 && home(m, o.sym.p) is var h && h != 0) L.Add((at, $"{(o.sym.cls is 7 or 8 ? "global" : "local")} {way}", m.u32(h))); }
            at++; } return L;
    }
    static HashSet<(int, int)> meeting(Mem m, List<(int i, string what, long n)> P) { var S = new HashSet<(int, int)>(); var known = new Dictionary<(long, long), bool>(); for (int a = 0; a < P.Count; a++) for (int b = a + 1; b < P.Count; b++) { var k = (P[a].n, P[b].n); if (k.Item1 == 0 || k.Item2 == 0) continue; if (!known.TryGetValue(k, out bool y)) known[k] = y = m.meets(k.Item1, k.Item2); if (y) S.Add((a, b)); } return S; }
    static long target(Mem m, Cell c) => m.u32(c.p + 0x24);
    /// <summary>blocks: flags, ways, loop depth; loops</summary>
    static List<string> graph(Mem m) { var B = m.blocks().ToList(); var at = new Dictionary<long, int>(); foreach (var b in B) at[b.p] = at.Count; return B.Select(b => $"{at[b.p]} fl {m.u32(b.p + 0x18):x} depth {m.u16(b.p + 0xbe)} try {m.u8(b.p + 0xc0)} to {string.Join(",", b.to().Select(t => at.GetValueOrDefault(t.p, -1)))} from {string.Join(",", b.from().Select(t => at.GetValueOrDefault(t.p, -1)))}").ToList(); }
    /// <summary>the scope marks and other marks, with the number of variables of each scope</summary>
    static string marks(Mem m) { int at = 0; var L = new List<string>(); foreach (var x in m.list()) if (x.kind != 0x16) at++; else { int v = 0; if (x.op is 0x598 or 0x599) for (long t = m.u32(x.p + 0x28); t != 0 && v < 99; t = m.u32(t)) v++; L.Add($"{at}:{x.op:x}{(v > 0 ? "/" + v : "")}"); } return string.Join(" ", L); }
    static List<int>? go(Mem m, out string err) { err = ""; try { GlobalOptimize.run(m); Between.behind(m); Between.run(m); ToBytes.from(m, 0); return EncodeFunction.bytes(m); } catch (Exception e) { err = (e.InnerException ?? e).Message.Cut(0, 90); if (env("PV_STACK") == "1") print(string.Join(" <- ", (e.StackTrace ?? "").Split('\n').Take(14).Select(l => l.Trim()[3..].Split('(')[0] + ":" + l.Split(':')[^1].Replace("line ", "")))); return null; } }
    /// <summary>the list as text, variables and labels numbered in the order they appear, and the model's routines on the way</summary>
    /// <summary>the numbers of the variables at every stop (t = temporary)</summary>
    static readonly Dictionary<List<string>, SortedDictionary<int, string>> Told = [];
    static (string at, List<string> L) stop(Mem m, string w) {
        var K = new SortedDictionary<int, string>(); int named(Sy v) { int n = nr(0, v.@base.p); K[n] = "#" + v.@base.id + (v.@base.cls == 3 ? "t" : ""); return n; }
        var id = new Dictionary<(long, long), int>(); int nr(long k, long p) { if (!id.TryGetValue((k, p), out int n)) id[(k, p)] = n = id.Count(z => z.Key.Item1 == k); return n; }
        string leaf(Tu o) => o.no ? "" : (o.kind switch { 1 or 2 or 3 => $"{(o.kind == 3 ? "&" : "")}{(o.sym.cls == 1 ? "r" + o.sym.id : "v" + named(o.sym) + (o.sym.off != 0 ? "+" + o.sym.off : ""))}", 7 => "#" + o.val, 5 or 6 => $"[{leaf(o.@base)}+{leaf(o.index)}*{o.fl & 15}+{o.disp}{(o.msym.no ? "" : " v" + nr(0, o.msym.@base.p) + "+" + o.msym.off)}]", 4 => "L" + nr(1, m.u32(o.p + 0x24)), _ => "k" + o.kind.ToString("x") }) + ":" + (o.type & 0x1ffff).ToString("x");
        var L = new List<string>(); foreach (var x in m.list()) L.Add(x.instr && x.kind != 0x17 ? $"{x.op:x}{(x.kind == 0x11 ? "." + (x.cc & 0x1f).ToString("x") : "")} {string.Join(",", x.dsts().Select(leaf))} <- {string.Join(",", x.srcs().Select(leaf))}" : $"-- {x.op:x}");
        var S = w != "" ? w : string.Join(" < ", new System.Diagnostics.StackTrace(3, false).GetFrames().Select(f => f.GetMethod()).Where(q => q?.DeclaringType?.Namespace == "model").Select(q => q!.DeclaringType!.Name + "." + q.Name).Take(3)); Told[L] = K; return (S, L);
    }
    /// <summary>no instruction without a line: a line of 0 would look like the end of a step</summary>
    static void lined(Mem m) { foreach (var x in m.list()) if (x.line == 0) m.w16(x.p + 0x20, 1); }
    /// <summary>a stop in the middle of a pass: how many there are depends on what the pass finds</summary>
    static bool inside(string at) => at.StartsWith("Expr.") || at.StartsWith("Load.") || at.StartsWith("Late.") || at.StartsWith("<>c__DisplayClass") && at.Contains("Expr");
    static IEnumerable<string> plain(List<string> X) => X.Where(z => z is not ("-- 590" or "-- 591")).Select(x => System.Text.RegularExpressions.Regex.Replace(x, @":[1-4]0([0-9a-f]{2})\b", ":$1"));
    /// <summary>two lists side by side: lines that only one has, and lines whose variables do not go together with those of the lines before (~)</summary>
    static void beside(List<string> X, List<string> Y) {
        static string bare(string x) => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(x, @":[1-4]0([0-9a-f]{2})\b", ":$1"), @"[vL]\d+", "v");       // names and signs left out
        X = [.. X.Where(z => z is not ("-- 590" or "-- 591"))]; Y = [.. Y.Where(z => z is not ("-- 590" or "-- 591"))];
        static List<string> names(string x) => System.Text.RegularExpressions.Regex.Matches(x, @"[vL]\d+").Select(q => q.Value).ToList();
        var to = new Dictionary<string, string>(); var fro = new Dictionary<string, string>(); int shown = 0;
        var x = new Lst<string>(X.Select(bare)); var y = new Lst<string>(Y.Select(bare));
        void say(string t) { if (shown++ < 40) print("    " + t.Cut(0, 150)); }
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(x, y, false).get_opcodes()) {
            if (tag != "equal") { for (long i = i1; i < i2; i++) say($"- {i,4} {X[(int)i]}"); for (long j = j1; j < j2; j++) say($"+ {j,4} {Y[(int)j]}"); continue; }
            for (long i = i1; i < i2; i++) {
                var (a, b) = (names(X[(int)i]), names(Y[(int)(i - i1 + j1)])); bool odd = false;
                for (int k = 0; k < a.Count; k++) { if (to.TryGetValue(a[k], out var t) && t != b[k] || fro.TryGetValue(b[k], out var f) && f != a[k]) odd = true; to[a[k]] = b[k]; fro[b[k]] = a[k]; }
                if (odd) { say($"~ {i,4} {X[(int)i]}"); say($"       {Y[(int)(i - i1 + j1)]}"); }
            }
        }
        print($"    {X.Count} / {Y.Count} lines, {shown} shown or cut");
    }
    static bool same(List<int>? a, List<int>? b) => a is not null && b is not null && a.Count == b.Count && a.Zip(b).All(z => z.First < 0 || z.Second < 0 || z.First == z.Second);
    static void at(string text, IEnumerable<string> flags, string? name, Action<rctrace.Tracer, rctrace.Ctx> act) {
        var t = new rctrace.Tracer(); bool done = false;
        t.on(FRONT, (q, c) => { if (done) return 1; var m = new Mem(q, c); string nm = q.cstr(q.u32(q.u32(m.func) + 4), 400); if (name is not null && nm != name && !(name == "rt_fn" && nm.Contains(name))) return 1; done = true; try { act(q, c); } catch (Exception e) { print("  " + e.GetType().Name + ": " + e.Message.Cut(0, 200) + (env("PV_STACK") == "1" ? e.StackTrace : "")); } return 1; }, (q, c, s) => { });
        t.run(text, flags, timeout: 600); if (!done) print("  the function was not met: " + name);
    }
    public static void main(Lst<string> argv) {
        if (argv.FirstOrDefault(x => x.StartsWith("file=")) is { } file) {         // file=FILE.cpp NAME..: operands with their marks and flags (u = union access 0x40000)
            var T0 = file[5..].StartsWith("0x") ? rcprint.truth_cap(file[5..]) : null; foreach (var name in T0 is not null ? [T0.name!] : argv.Where(x => !x.Contains('='))) { print("== " + name); at(T0?.text ?? File.ReadAllText(file[5..]), T0?.flags ?? (IEnumerable<string>)["/O2"], name, (q, c) => { var m = new Mem(q, c); string leaf(Tu o) => o.no ? "" : $"{(o.kind is 1 or 2 ? "v" + o.sym.id : o.kind == 7 ? "#" + o.val : o.kind is 5 or 6 ? $"[{leaf(o.@base)}+{o.disp}]a{o.aset}" : "k" + o.kind.ToString("x"))}{((o.cc & 0x1f) == 0x1e ? "m" : (o.cc & 0x1f) == 0x1f ? "x" : "")}{((o.fl & 0x40000) != 0 ? "u" : "")}"; foreach (var x in m.list()) if (x.instr && x.kind != 0x17) print($"  {x.op:x} {string.Join(",", x.dsts().Select(leaf))} <- {string.Join(",", x.srcs().Select(leaf))}"); }); }
            return;
        }
        if (argv.FirstOrDefault(x => x.StartsWith("read=") || x == "fix") is { } read) {     // read=FILE.jsonl (the reader's text) or fix (the text of the optimizer's undone list) 0xADDR.. [at=NAME]: against the source, the lists behind the optimizer
            var want = argv.Where(x => x.StartsWith("0x")).ToHashSet(); string stage = argv.FirstOrDefault(x => x.StartsWith("at="))?[3..] ?? "optimizer"; var texts = new Dictionary<string, string>();
            if (read == "fix") { foreach (var a in want) if (rcfix.trip(a)?.Get("text").As<string>() is { } z) texts[a] = z; }
            else foreach (string l in File.ReadLines(read[5..])) { var j = System.Text.Json.JsonDocument.Parse(l).RootElement; string ad = j.GetProperty("addr").GetString()!; if (want.Contains(ad) && j.TryGetProperty("text", out var tx) && tx.GetString() is { } z) texts[ad] = z; }
            foreach (var (ad, text) in texts) {
                if (rcprint.truth_cap(ad) is not { } T) continue;
                List<(string at, List<string> L)> lists(string t, string? name) {
                    var Z = new List<(string, List<string>)>(); at(t, T.flags!, name, (q, c) => { var m = new Mem(q, c); m.watch = w => { if (w.StartsWith("behind ")) Z.Add((w.Replace("behind ", "").Replace("the ", ""), stop(m, w).L)); };
                        try { GlobalOptimize.run(m); Between.behind(m); Between.run(m); m.watch("behind optimizer"); ToBytes.from(m, 0); } catch (Exception e) { print("  refused: " + (e.InnerException ?? e).Message.Cut(0, 90)); } }); return Z; }
                var (X, Y) = (lists(T.text, T.name), lists(text, "rt_fn")); int k = stage == "first" ? Enumerable.Range(0, Math.Min(X.Count, Y.Count)).FirstOrDefault(n => !plain(X[n].L).SequenceEqual(plain(Y[n].L)), -1) : Math.Min(X.FindIndex(z => z.at == stage), Y.FindIndex(z => z.at == stage));
                print($"== {ad} {(k < 0 ? "no difference" : "behind " + X[k].at)}"); if (k < 0) continue; if (argv.FirstOrDefault(x => x.StartsWith("dump=")) is { } dir) { File.WriteAllLines($"{dir[5..]}/{ad}.s", X[k].L); File.WriteAllLines($"{dir[5..]}/{ad}.r", Y[k].L); } else beside(X[k].L, Y[k].L);
            }
            return;
        }
        int from = argv.FirstOrDefault(x => x.StartsWith("reads=")) is { } rd ? int.Parse(rd[6..]) : 0;
        foreach (var a in argv.Where(x => x.StartsWith("0x"))) {
            if (rcprint.truth_cap(a) is not { } T) { print("== " + a + " no source"); continue; } var r = rcprint.roundtrip(a); if (r is null) { print("== " + a + " no text"); continue; }
            print($"== {a} stm {r.Get("stm")} ops {r.Get("ops")} al {r.Get("al")} code {r.Get("code")}"); var F = new Facts();
            at(T.text, T.flags, T.name, (q, c) => {
                var m = new Mem(q, c); F.cells = cells(m); for (int i = 0; i < F.cells.Count; i++) { var k = F.cells[i]; F.cell[i] = raw(m, k.p, 0x50); if (symbol(m, k) is var s && s != 0) { F.sym[i] = raw(m, s, 100); F.number[i] = m.u32(s + 0x20); F.whole[i] = m.u32(m.u32(s + 0xc) + 0x20); if (home(m, s) is var h && h != 0) F.mine[i] = m.u32(h); if (m.u32(m.u32(s + 0xc) + 4) is var f && f != 0) F.fe[i] = raw(m, f, 0x60); } }
                (F.own, F.fn) = (raw(m, m.func, 0x140), raw(m, m.u32(m.func), 0x90)); F.free = [frees(m, 0x2c), frees(m, 0x30)]; F.next = m.u32(m.T(0x11534)); F.graph = graph(m); for (int i = 0; i < F.cells.Count; i++) if (F.cells[i].what == 'o' && F.cells[i].kind == 4 && F.cells[i].op != 0x506 && target(m, F.cells[i]) is var t0 && t0 != 0) F.callee[i] = raw(m, t0, 0x60);
                F.places = accesses(m); if (argv.Contains("pairs")) F.meet = meeting(m, F.places);
                F.alias = tables(m, F.cells);
                F.marks = marks(m); for (int i = 0; i < F.cells.Count; i++) if (pas(m, F.cells[i]) is var z && z != 0) { F.pas[i] = z; if (!F.touch.ContainsKey(z)) { F.touch[z] = touches(m, z); F.kept[z] = []; } }
                for (int i = 0; i < F.cells.Count; i++) if (symbol(m, F.cells[i]) is var v && v != 0) foreach (long z in F.touch.Keys) if (m.member(m.sy(v), z)) F.kept[z].Add(i); F.shape = shape(m); if (argv.Contains("lists")) F.bytes = []; else { if (argv.Contains("trail")) { lined(m); m.watch = w => { var old = m.log; m.log = null; var z = stop(m, w); m.log = old; if (inside(z.at)) return; F.trail.Add(z); if (F.trail.Count == from) m.log = F.reads; else if (F.trail.Count == from + 1) { m.log = null; F.paged = F.reads.Distinct().Where(m.known).ToHashSet(); } }; } F.bytes = go(m, out F.err); m.watch = null; if (argv.Contains("self")) { var k = new Mem(q, c); var C1 = cells(k); var id = new Dictionary<long, long>(); if (argv.Contains("few")) { foreach (var o in C1) if (symbol(k, o) is var v && v != 0) id.TryAdd(k.u32(v + 0x20), v); } else foreach (var v in k.symbols()) id.TryAdd(v.id, v.p); put(k, C1, F.alias!, id); var B1 = go(k, out string e1); print("  the own tables put back: " + (same(B1, F.bytes) ? "right" : B1 is null ? e1 : $"WRONG, {B1.Count} bytes, true {F.bytes?.Count}")); } }
            });
            if (F.bytes is null) { print("  the model refuses the true list: " + F.err); continue; }
            at((string)r.Get("text")!, T.flags, "rt_fn", (q, c) => {
                Mem anew() => new(q, c); var m0 = anew(); var C = cells(m0); int n = 0; while (n < C.Count && n < F.cells.Count && C[n].kind == F.cells[n].kind && C[n].op == F.cells[n].op && C[n].what == F.cells[n].what) n++;
                if (n < C.Count || n < F.cells.Count) { print($"  the lists part at {n} of {F.cells.Count} / {C.Count}"); foreach (var l in difflib.unified_diff(new Lst<string>(F.shape), new Lst<string>(shape(m0)), lineterm: "", n: 1).Skip(2).Take((int)(argv.FirstOrDefault(x => x.StartsWith("show=")) is { } sh ? long.Parse(sh[5..]) : 14))) print("    " + l.Cut(0, 150)); return; }
                bool nums = false; { for (int i = 0; i < n; i++) if (F.number.TryGetValue(i, out long w) && symbol(m0, C[i]) is var s && s != 0 && m0.u32(s + 0x20) != w) nums = true; }
                if (argv.Contains("lists")) { print("  equal lists"); return; } var B0 = go(m0, out string e0); var pages = m0.pages; if (B0 is null) { print("  the model refuses the text's list: " + e0); return; } print($"  the text as it is: {(same(B0, F.bytes) ? "right" : $"wrong, {B0.Count} bytes, true {F.bytes.Count}")}");
                if (argv.Contains("raw")) { var mr = anew();                                  // every byte that differs, and whether the variables stand for each other one to one
                    var D = new Dictionary<string, (int n, string first)>(); void note(string w, int i, string z) { D.TryGetValue(w, out var y); D[w] = (y.n + 1, y.n == 0 ? $"@{i} {C[i].op:x} {z}" : y.first); }
                    var there = new Dictionary<long, long>(); var back = new Dictionary<long, long>(); var ids = new Dictionary<int, long>(F.number); var seenS = new HashSet<long>();
                    for (int i = 0; i < n; i++) {
                        long len = C[i].what == 'o' ? 0x40 : 0x4c; for (int b = 0; b < len; b++) if (!(b is >= 4 and < 8 || b is >= 0x14 and < 0x1c || b is >= 0x20 and < 0x24 || b is >= 0x2c and < 0x38) && mr.u8(C[i].p + b) != F.cell[i][b]) { note($"{(C[i].what == 'o' ? "operand" : "tuple")} kind {C[i].kind:x} +{b:x}", i, $"{F.cell[i][b]:x} -> {mr.u8(C[i].p + b):x}"); }
                        long s = symbol(mr, C[i]); if (s == 0 != !F.sym.ContainsKey(i)) note("a variable only on one side", i, ""); if (s == 0 || !F.sym.TryGetValue(i, out var w)) continue; long id = mr.u32(s + 0x20), was = ids[i];
                        if (there.TryGetValue(was, out long z1) && z1 != id || back.TryGetValue(id, out long z2) && z2 != was) note("variables not one to one", i, $"true {was} text {id}"); there.TryAdd(was, id); back.TryAdd(id, was); if (!seenS.Add(s)) continue;
                        for (int b = 0; b < 0x60; b++) if (!(b is >= 4 and < 8 || b is >= 0xc and < 0x24 || b is >= 0x2c and < 0x30 || b is >= 0x34 and < 0x44) && mr.u8(s + b) != w[b]) note($"variable class {w[8]:x} +{b:x}", i, $"{w[b]:x} -> {mr.u8(s + b):x}");
                        if (F.fe.TryGetValue(i, out var fw) && mr.u32(mr.u32(s + 0xc) + 4) is var f2 && f2 != 0) for (int b = 0x18; b < 0x48; b++) if (b is not (>= 0x28 and < 0x2c) && mr.u8(f2 + b) != fw[b]) note($"front end +{b:x}", i, $"{fw[b]:x} -> {mr.u8(f2 + b):x}");
                    }
                    var own = raw(mr, mr.func, 0x140); var fn = raw(mr, mr.u32(mr.func), 0x90); string words(byte[] a, byte[] b) { var L = new List<string>(); for (int i = 0; i + 4 <= a.Length; i += 4) { uint x = BitConverter.ToUInt32(a, i), y = BitConverter.ToUInt32(b, i); if (x != y && (x < 0x10000 || y < 0x10000 || (x & 0xfff00000) == (y & 0xfff00000) || i is 0x20 or 0xe4 or 0xe8)) L.Add($"+{i:x} {x:x} -> {y:x}"); } return string.Join("; ", L); }
                    print("  function: " + words(F.own, own)); print("  its symbol: " + words(F.fn, fn)); foreach (var (i, w) in F.callee) if (target(mr, C[i]) is var t0 && t0 != 0 && words(w, raw(mr, t0, 0x60)) is var z && z != "") note("callee " + z, i, "");
                    foreach (var l in difflib.unified_diff(new Lst<string>(F.graph), new Lst<string>(graph(mr)), lineterm: "", n: 0).Skip(2).Take(12)) print("    " + l);
                    foreach (var (k, v) in D) print($"  {v.n,4} {k}: {v.first}"); return;
                }
                var differs = KINDS.Where(k => { var m = anew(); return copy(m, k, false) > 0; }).ToList(); int copy(Mem m, (string name, char what, int[] at) k, bool write) {
                    int d = 0; var seen = new HashSet<long>(); for (int i = 0; i < n; i++) {
                        var c = C[i]; long p; byte[]? w; if (k.what is 'o' or 'x') { if (c.what != k.what) continue; p = c.p; w = F.cell[i]; } else if (k.what == 'a') { if (c.what != 'o' || c.kind is not (5 or 6)) continue; p = c.p; w = F.cell[i]; }
                        else { long s = symbol(m, c); if (s == 0 || !F.sym.ContainsKey(i)) continue; if (k.what == 's') { p = s; w = F.sym[i]; } else { p = m.u32(m.u32(s + 0xc) + 4); if (p == 0 || !F.fe.TryGetValue(i, out w)) continue; } if (!seen.Add(p)) continue; }
                        if (k.what == 'n') { bool want = BitConverter.ToUInt32(w!, 4) != 0; if (want != (m.u32(p + 4) != 0)) { d++; if (!write && NAMES) named(m, symbol(m, c), want); if (write) m.w32(p + 4, want ? m.u32(m.u32(m.func) + 4) : 0); } continue; }       // any name will do
                        foreach (int b in k.at) if (m.u8(p + b) != w![b]) { d++; if (write) m.w8(p + b, w[b]); } } return d; }
                void number(Mem m, bool exact) {
                    foreach (long k in pages) try { m.u8(k << 12); } catch (MemoryError) { } var by = m.symbols().ToDictionary(s => s.id, s => s.p); long group(long p) => m.u8(p + 8) switch { 4 or 5 or 13 => 1, 7 or 8 => 2, _ => 3 }; var want = new Dictionary<long, long>();
                    for (int i = 0; i < n; i++) if (F.number.TryGetValue(i, out long w) && symbol(m, C[i]) is var s && s != 0) want.TryAdd(s, w); var place = m.symbols().ToDictionary(s => s.p, s => s.p);           // record -> where it goes
                    if (exact) { var at = place.Keys.ToDictionary(p => p, p => p); foreach (var (s, w) in want) if (by.TryGetValue(w, out long goal) && at[goal] is var other && place[s] is var from && from != goal) { place[s] = goal; place[other] = from; at[goal] = s; at[from] = other; } }
                    else foreach (var G in want.GroupBy(z => group(z.Key))) { var slots = G.Select(z => z.Key).OrderBy(p => m.u32(p + 0x20)).ToList(); int j = 0; foreach (var z in G.OrderBy(z => z.Value)) place[z.Key] = slots[j++]; }
                    var moved = place.Where(z => z.Key != z.Value).ToDictionary(z => z.Key, z => z.Value); sets(m, moved.ToDictionary(z => m.u32(z.Key + 0x20), z => m.u32(z.Value + 0x20))); m.exchange(moved, m.pages);
                }
                void sets(Mem m, Dictionary<long, long> to2) {               // everything that is kept by number: the pool's sets, the alias pass's sets and bits
                    long pool = m.T(0x11534); var gone = to2.Keys.Except(to2.Values).ToList(); foreach (long f in new[] { 0x40L, 0x44, 0x48 }) { long set = m.u32(pool + f); if (set == 0) continue; var H = m.members(set).ToHashSet(); foreach (var (id, to) in to2) if (H.Contains(id)) m.put(set, to); else m.take(set, to); foreach (long id in gone) m.take(set, id); }
                    if (m.T(0xec14) is var aliased && aliased != 0) { var H = m.members(aliased).ToHashSet(); foreach (var (id, to) in to2) if (H.Contains(id)) m.put(aliased, to); else m.take(aliased, to); foreach (long id in gone) m.take(aliased, id); }
                    if (m.T(0xebf4) != 0) for (long k = 0; k < m.T(0xec48); k++) if (m.u32(m.T(0xebf4) + k * 4) is var x && x != 0 && m.u32(x) is var words && words != 0) {
                            long size = m.u32(x + 4) >> 8; bool bit(long i) => (m.u8(words + (i >> 3)) >> (int)(i & 7) & 1) != 0; var old = to2.Keys.Where(i => i < size).ToDictionary(i => i, bit);
                            foreach (var (id, to) in to2) if (to < size) { bool on = id < size && old[id]; long a = words + (to >> 3); m.w8(a, on ? m.u8(a) | 1L << (int)(to & 7) : m.u8(a) & ~(1L << (int)(to & 7))); }
                            foreach (long id in gone) if (id < size) m.w8(words + (id >> 3), m.u8(words + (id >> 3)) & ~(1L << (int)(id & 7)));
                        }
                }
                int relation(Mem m, bool write) {                       // may two places touch each other: asked for every pair of numbers that occur
                    var to = new Dictionary<long, long>(); int d = 0; for (int i = 0; i < n; i++) if (F.pas.TryGetValue(i, out long w) && pas(m, C[i]) is var z && z != 0) to.TryAdd(z, w); foreach (var (a, A) in to) { var S = touches(m, a); foreach (var (b, B) in to) if (S.Contains(b) != F.touch[A].Contains(B)) { d++; if (write) { long set = m.u32(m.T(0xebc8) + a * 4); if (set == 0) m.w32(m.T(0xebc8) + a * 4, set = m.emptySet(0)); if (S.Contains(b)) m.take(set, b); else m.put(set, b); } } } return d; }
                int lives(Mem m) { int d = 0; var seen = new HashSet<(long, long)>(); for (int i = 0; i < n; i++) if (F.pas.TryGetValue(i, out long w) && pas(m, C[i]) is var z && z != 0) for (int j = 0; j < n; j++) if (F.sym.ContainsKey(j) && symbol(m, C[j]) is var v && v != 0 && seen.Add((z, v)) && m.member(m.sy(v), z) != F.kept[w].Contains(j)) d++; return d; }
                void into(Mem m) {                                          // the same variables in the sets as in the true source
                    var seen = new HashSet<(long, long)>(); for (int i = 0; i < n; i++) if (F.pas.TryGetValue(i, out long w) && pas(m, C[i]) is var z && z != 0) for (int j = 0; j < n; j++) if (F.sym.ContainsKey(j) && symbol(m, C[j]) is var v && v != 0 && seen.Add((z, v))) {
                        var V = m.sy(v); bool want = F.kept[w].Contains(j); if (m.member(V, z) == want) continue; long b = V.@base.p, k = m.root(z), at = m.T(0xebf0) + k * 4, id = m.u32(b + 0x20), x = m.u32(m.T(0xebf4) + k * 4);
                        if (want) { long c = m.alloc(8); m.w32(c, m.u32(at)); m.w32(c + 4, b); m.w32(at, c); if (m.u8(b + 8) is 4 or 5) m.w8(b + 9, m.u8(b + 9) | 6); }
                        else { var keep = new List<long>(); for (long c = m.u32(at); c != 0; c = m.u32(c)) { long y = m.u32(c + 4); if (y == b) continue; if (m.u8(y + 8) == 0xc && m.u32(y + 0x38) != 0) { for (long e = m.u32(y + 0x38); e != 0; e = m.u32(e)) if (m.u32(e + 4) != b) keep.Add(m.u32(e + 4)); } else keep.Add(y); } m.w32(at, 0); foreach (long y in keep) { long c = m.alloc(8); m.w32(c, m.u32(at)); m.w32(c + 4, y); m.w32(at, c); } }
                        if (x != 0 && m.u32(x) is var words && words != 0 && id < m.u32(x + 4) >> 8) { long a = words + (id >> 3); m.w8(a, want ? m.u8(a) | 1L << (int)(id & 7) : m.u8(a) & ~(1L << (int)(id & 7))); }
                    } }
                int callees(Mem m, bool write) { int d = 0; foreach (var (i, w) in F.callee) if (i < n && target(m, C[i]) is var f && f != 0) for (int b = 0x20; b < 0x24; b++) if (m.u8(f + b) != w[b]) { d++; if (write) m.w8(f + b, w[b]); } return d; }
                var tests = differs.Select(k => (k.name, act: (Action<Mem>)(m => copy(m, k, true)))).ToList(); tests.Add(("the alias pass's tables", m => { var id = new Dictionary<long, long>(); for (int i = 0; i < n; i++) if (F.number.TryGetValue(i, out long w) && symbol(m, C[i]) is var v && v != 0) { id.TryAdd(w, v); id.TryAdd(F.whole[i], m.u32(v + 0xc)); if (F.mine.TryGetValue(i, out long u) && home(m, v) is var h && h != 0) m.w32(h, u); } put(m, C, F.alias!, id); })); if (callees(anew(), false) > 0) tests.Add(("flags of a callee", m => callees(m, true))); if (anew() is var mfl && mfl.u32(mfl.func + 0xe4) != BitConverter.ToUInt32(F.own, 0xe4)) tests.Add(($"function flags true {BitConverter.ToUInt32(F.own, 0xe4):x} text {mfl.u32(mfl.func + 0xe4):x}", m => m.w32(m.func + 0xe4, BitConverter.ToUInt32(F.own, 0xe4)))); foreach (int w in new[] { 0x20, 0x38, 0x3c, 0x40, 0x5c, 0x60, 0x64, 0x68 }) if (anew() is var mfn && mfn.u32(mfn.u32(mfn.func) + w) is var have && BitConverter.ToUInt32(F.fn, w) is var want1 && have != want1 && have < 0x10000000 == want1 < 0x10000000) tests.Add(($"record of the function +{w:x} true {want1:x} text {have:x}", m => m.w32(m.u32(m.func) + w, want1)));
                foreach (int w in Enumerable.Range(2, 0x4e).Select(k => 4 * k)) if (w != 0xe4 && anew() is var mfo && mfo.u32(mfo.func + w) is var have && BitConverter.ToUInt32(F.own, w) is var want1 && have != want1 && have < 0x10000 && want1 < 0x10000) tests.Add(($"function +{w:x} true {want1:x} text {have:x}", m => m.w32(m.func + w, want1)));
                if (nums) { tests.Add(("numbers of the variables", m => number(m, true))); tests.Add(("order of the variables' numbers", m => number(m, false))); }
                string verdict(IEnumerable<Action<Mem>> A0) { var A = A0.ToList(); var m = anew(); var T = tests.FirstOrDefault(z => z.name.StartsWith("the alias")).act; foreach (var act in A) if (act != T) act(m); if (T is not null && A.Contains(T)) T(m); var B = go(m, out string e); return B is null ? "refused: " + e : same(B, F.bytes) ? "RIGHT" : $"wrong, {B.Count} bytes"; }
                if (marks(anew()) is var M && M != F.marks) print($"  marks true {F.marks.Cut(0, 230)}\n        text {M.Cut(0, 230)}"); print("  different: " + string.Join("; ", differs.Select(k => $"{k.name} {copy(anew(), k, false)}")) + (relation(anew(), false) is var rel && rel > 0 ? $"; touch {rel}" : "") + (lives(anew()) is var liv && liv > 0 ? $"; variables in sets {liv}" : "") + (nums ? "; numbers" : "")); var all = tests.Where(z => !z.name.StartsWith("order of")).ToList();
                if (argv.Contains("code")) {                                 // the machine code with every fact copied, against the true one
                    var md = anew(); foreach (var z in all) z.act(md); var got = go(md, out _); Lst<string> lines(List<int>? B) => B is null ? [] : rcprint.dis(new rcprint.Code { code = new Bytes(B.Select(b => (byte)Math.Max(b, 0)).ToArray()) });
                    foreach (var l in difflib.unified_diff(lines(F.bytes), lines(got), lineterm: "", n: 1).Skip(2).Take(60)) print("    " + l.Cut(0, 110));
                }
                int clash = 0; void exact(Mem m, long at, List<long> want) { long pool = m.T(0x11534); var L = new List<long>(); for (long x = m.u32(pool + at); x != 0 && L.Count < 100000; x = m.u32(x + 0x2c)) L.Add(x); while (L.Count < want.Count) L.Add(m.alloc(100)); long p = pool + at; for (int i = 0; i < want.Count; i++) { m.w32(L[i] + 0x20, want[i]); m.w32(p, L[i]); p = L[i] + 0x2c; } m.w32(p, 0); }
                void all3(Mem m) {                    // a variable of the text that nothing in the list mentions may hold such a number: it moves behind all others
                    var want = F.free[0].Concat(F.free[1]).ToHashSet(); long top = Math.Max(m.u32(m.T(0x11534)), F.next); var to = new Dictionary<long, long>(); var used = m.symbols().Where(v => v.cls != 0x10).Select(v => v.id).ToHashSet(); long gap = 1; long number() { while (gap < F.next && (want.Contains(gap) || used.Contains(gap))) gap++; return gap < F.next ? gap++ : top++; }
                    foreach (var v in m.symbols().Where(v => v.cls != 0x10).ToList()) if (want.Contains(v.id)) { clash++; long z = number(); to[v.id] = z; m.w32(v.p + 0x20, z); } sets(m, to);
                    m.w32(m.T(0x11534), top); exact(m, 0x2c, F.free[0]); exact(m, 0x30, F.free[1]); }
                if (argv.Contains("trail")) {                                // the first step of the chain behind which the lists differ, every fact copied
                    var mt = anew(); if (argv.Contains("facts")) foreach (var z in all) z.act(mt); if (argv.Contains("freed")) all3(mt); lined(mt); var W2 = new List<(string at, List<string> L)>(); mt.watch = w => { var z = stop(mt, w); if (!inside(z.at)) W2.Add(z); }; go(mt, out _); int k = 0; while (k < F.trail.Count && k < W2.Count && F.trail[k].L.SequenceEqual(W2[k].L)) k++; if (argv.Contains("where")) for (int g = 0; g < Math.Min(Math.Min(F.trail.Count, W2.Count), k + 3); g++) if (F.trail[g].at != W2[g].at) { print($"    stop {g}: {F.trail[g].at} / {W2[g].at}"); break; }
                    print($"  trail: {F.trail.Count} / {W2.Count} stops, equal up to {k}"); if (k < F.trail.Count && k < W2.Count) { print($"    true: {F.trail[k].at}"); print($"    text: {W2[k].at}"); if (k > 0) print($"    last equal: {W2[k - 1].at}"); var (X, Y) = (F.trail[k].L, W2[k].L); int d0 = 0; while (d0 < X.Count && d0 < Y.Count && X[d0] == Y[d0]) d0++; if (argv.Contains("ids")) foreach (var (sign, Z) in new[] { ("true", X), ("text", Y) }) print($"    numbers {sign}: " + string.Join(" ", System.Text.RegularExpressions.Regex.Matches(string.Join(" ", Z.Skip(Math.Max(0, d0 - 8)).Take(14)), @"v(\d+)").Select(q => int.Parse(q.Groups[1].Value)).Distinct().Where(Told[Z].ContainsKey).Select(q => $"v{q}={Told[Z][q]}"))); if (k > 0) { var P0 = F.trail[k - 1].L; print($"    in front: {P0.Count} lines, now true {X.Count}, text {Y.Count}; first difference in line {d0}"); foreach (var l in P0.Skip(Math.Max(0, d0 - 2)).Take(5)) print("    = " + l.Cut(0, 120)); } foreach (var l in X.Skip(Math.Max(0, d0 - 1)).Take(4)) print("    - " + l.Cut(0, 120)); foreach (var l in Y.Skip(Math.Max(0, d0 - 1)).Take(4)) print("    + " + l.Cut(0, 120)); }
                }
                if (from > 0) {                                              // reads=K: everything the model reads between the stops K and K + 1, every fact copied: where the two differ, until they go different ways
                    (List<long> L, HashSet<long> paged, Dictionary<int, (long, string)>? told) record(Dictionary<int, (long, string)>? tell) {
                        var mr = anew(); if (argv.Contains("facts")) foreach (var z in all) z.act(mr); if (argv.Contains("freed")) all3(mr); lined(mr); var L = new List<long>(); var P = new HashSet<long>(); int k = 0; mr.tell = tell;
                        mr.watch = w => { var old = mr.log; mr.log = null; var z = stop(mr, w); mr.log = old; if (inside(z.at)) return; if (++k == from) mr.log = L; else if (k == from + 1) { mr.log = null; P = L.Distinct().Where(mr.known).ToHashSet(); } }; go(mr, out _); return (L, P, tell);
                    }
                    var (A, B) = (F.reads, record(null)); var ab = new Dictionary<long, long>(); var ba = new Dictionary<long, long>(); var bad = new List<int>();
                    for (int i = 0; i < Math.Min(A.Count, B.L.Count) && bad.Count < 4000; i++) { long x = A[i], y = B.L[i]; if (F.paged.Contains(x) && B.paged.Contains(y)) { if (!ab.TryAdd(x, y) && ab[x] != y | !ba.TryAdd(y, x) && ba[y] != x) { bad.Add(i); ab[x] = y; ba[y] = x; } } else if (x != y) bad.Add(i); }
                    print($"  reads between stop {from} and {from + 1}: {A.Count} / {B.L.Count}, different {bad.Count}, the first at {(bad.Count > 0 ? bad[0] : -1)}"); var told = record(bad.Take(400).ToDictionary(i => i, _ => (0L, ""))).told!; var S = new Dictionary<string, int>();
                    foreach (int i in bad.Take(400)) { string who = told[i].Item2; S.TryGetValue(who, out int c0); S[who] = c0 + 1; if (c0 == 0 && S.Count <= 25) print($"    {i,7} true {A[i]:x} text {B.L[i]:x} {who}".Cut(0, 330)); }
                }
                if (argv.Contains("free")) {                                 // the symbols the inliner freed: new ones take their numbers from these lists (SymMakeSym), and numbers break ties
                    void relist(Mem m, long at, Func<List<long>, List<long>> to) { long pool = m.T(0x11534); var L = new List<long>(); for (long x = m.u32(pool + at); x != 0 && L.Count < 100000; x = m.u32(x + 0x2c)) L.Add(x); L = to(L); long p = pool + at; foreach (long x in L) { m.w32(p, x); p = x + 0x2c; } m.w32(p, 0); }
                    var mf = anew(); int count(long at) { int k = 0; for (long x = mf.u32(mf.T(0x11534) + at); x != 0; x = mf.u32(x + 0x2c)) k++; return k; } print($"    free symbols of the text: {count(0x2c)} temporaries, {count(0x30)} locals; first numbers {string.Join(" ", Enumerable.Range(0, 1).Select(_ => mf.u32(mf.u32(mf.T(0x11534) + 0x2c) + 0x20)))}; next new {mf.u32(mf.T(0x11534))}");
                    print($"    free symbols of the truth: {F.free[0].Count} temporaries, {F.free[1].Count} locals; next new {F.next}");
                    print($"  as in the truth, and its own free numbers: {verdict(all.Select(z => z.act).Append(all3))}, {clash} moved");
                    foreach (var (nm, f) in new (string, Func<List<long>, List<long>>)[] { ("none", L => []), ("reversed", L => { L.Reverse(); return L; }), ("ascending", L => L.OrderBy(x => x).ToList()), ("descending", L => L.OrderByDescending(x => x).ToList()) })
                        print($"  as in the truth, free symbols {nm}: {verdict(all.Select(z => z.act).Append(m => { relist(m, 0x2c, f); relist(m, 0x30, f); }))}");
                }
                if (argv.Contains("pairs")) {
                    var mp = anew(); var P = accesses(mp); if (P.Count == F.places.Count) { var S = meeting(mp, P); var W = new Dictionary<string, (int n, string at)>(); for (int a = 0; a < P.Count; a++) for (int b = a + 1; b < P.Count; b++) if (S.Contains((a, b)) is var y && y != F.meet.Contains((a, b))) { string k = $"{(y ? "touch only in the text" : "touch only in the truth")}: {P[a].what} / {P[b].what}"; W.TryGetValue(k, out var z); W[k] = (z.n + 1, z.n == 0 ? $"@{P[a].i} {P[b].i} numbers true {F.places[a].n} {F.places[b].n} text {P[a].n} {P[b].n}" : z.at); }
                        foreach (var (k, z) in W.OrderByDescending(z => z.Value.n).Take(9)) print($"    {z.n,4} {k}  {z.at}"); print($"    pairs that touch: true {F.meet.Count}, text {S.Count}"); } else print($"    accesses {F.places.Count} / {P.Count}");
                }
                if (argv.Contains("min")) {                                  // the smallest set of facts that makes the bytes right: one after the other is left out as long as they stay right
                    bool right(IEnumerable<(string name, Action<Mem> act)> Z) => verdict(Z.Select(z => z.act)) == "RIGHT";
                    if (right([])) { print("  needs: nothing"); return; }
                    if (tests.FirstOrDefault(z => right([z])) is { name: not null } one) { print("  needs: " + one.name); return; }
                    var keep = all.ToList(); if (!right(keep)) { var less = all.Select(z => all.Where(y => y.name != z.name).ToList()).FirstOrDefault(right); if (less is null) { print("  needs: something that is not copied"); return; } keep = less; }
                    foreach (var z in keep.ToList()) if (keep.Where(y => y.name != z.name).ToList() is var L && right(L)) keep = L;
                    print("  needs: " + string.Join(" + ", keep.Select(z => z.name))); return;
                }
                print("  everything as in the truth: " + verdict(all.Select(z => z.act))); foreach (var z in tests) if (!argv.Contains("quick") || z.name.StartsWith("the alias")) print($"  only {z.name}: {verdict([z.act])}"); foreach (var y in tests) if (argv.Contains("pairs") && !y.name.StartsWith("the alias")) print($"  the tables and {y.name}: {verdict([tests.First(z => z.name.StartsWith("the alias")).act, y.act])}"); if (all.Count > 1 && !argv.Contains("quick")) foreach (var z in all) print($"  all but {z.name}: {verdict(all.Where(y => y.name != z.name).Select(y => y.act))}");
            });
        }
    }
}
