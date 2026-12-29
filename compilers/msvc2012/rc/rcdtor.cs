using Call = (string kind, string name, Lst<string> args, string target);

/// <summary>rcdtor: the expansion of a destructor taken out of the main path
///
/// The cleanup code of a state calls the destructor out of line; at the end of the object's scope the inliner has put a copy of its
/// body into the main path.  So the body does not have to be guessed: it is the function the cleanup calls.  Here its text is matched
/// against the statements behind the state: calls, branches, loops and stores outside the object have to come in the same order (the
/// optimizer moves none of them over a call); a test may have been folded, because the main path knows the value the object holds;
/// stores into the dying object and values in between are left-overs of the expansion.
///
///   body(call)            the lifted body of a destructor: class Body
///   Body.match(L, v, ..)  statements of L (at its start) that are the copy for the object v -> Found or None</summary>
public static partial class rcdtor {
    public static readonly Dict<string, long> SIZE = new([("s1", 1), ("u1", 1), ("s2", 2), ("u2", 2), ("s4", 4), ("u4", 4), ("f4", 4), ("s8", 8), ("u8", 8), ("f8", 8), ("P", 8), ("PR", 8)]);
    public static readonly Rx FUN = re.compile(@"(FUN_[0-9a-f]+)$");
    public static readonly Rx NAME = re.compile(@"\b[av]\d+\b");
    public static readonly Rx NUM = re.compile(@"^(?:\(\w+\))*\(?(-?(?:0x[0-9a-f]+|\d+))(?:u?i64|u)?\)?$");

    // rcdtor.py:23
    public class Fail(string m = "", string? v = null) : PyError(m) {
        /// <summary>the variable it is about</summary>
        public readonly string? name = v;
    }
    /// <summary>a text that is no expression (Python's eval)</summary>
    public class SyntaxError(string m = "invalid syntax (<string>, line 1)") : PyError(m);

    /// <summary>a rule can be switched off for a measurement: environment RCOBJ_&lt;rule>=0</summary>
    // rcdtor.py:27
    public static bool on(string rule) => env("RCOBJ_" + rule) != "0";

    /// <summary>+1 for a bracket that opens, -1 for one that closes</summary>
    static long depth(char c) => c is '(' or '[' or '{' ? 1 : c is ')' or ']' or '}' ? -1 : 0;
    /// <summary>the place of the bracket that closes the one at i</summary>
    // rcdtor.py:50
    public static long close(string tx, long i) {
        long d = 0;
        for (long j = i; j < tx.Length; j++) {
            d += depth(tx.At(j));
            if (d == 0) return j;
        }
        throw new ValueError("bracket");
    }

    /// <summary>the parts of an argument list</summary>
    // rcdtor.py:61
    public static Lst<string> split(string tx) {
        Lst<string> @out = []; long d = 0, k = 0;             // k: where the part begins
        for (long j = 0; j < tx.Length; j++) {
            char ch = tx.At(j);
            if (ch == ',' && d == 0) {
                @out.Add(tx.Cut(k, j).Strip());
                k = j + 1;
                continue;
            }
            d += depth(ch);
        }
        string c = tx.Cut(k).Strip();
        if (c != "") @out.Add(c);
        return @out;
    }

    static readonly Rx CAST = re.compile(@"^\((?:[suf][1248]|P|PC|long|int|\w+ ?\*)\)(?=[\w(*&-])");
    /// <summary>without casts and brackets around</summary>
    // rcdtor.py:75
    public static string bare(string tx) {
        tx = tx.Strip();
        while (true) {
            var m = CAST.match(tx);
            if (m is not null) tx = tx.Cut(m.end());
            else if (tx.StartsWith('(') && close(tx, 0) == tx.Length - 1) tx = tx.Cut(1, -1).Strip();
            else return tx;
        }
    }

    static readonly Rx THROUGH = re.compile(@"\(\((?:(\w*VC\d+)\*\)|[\w ]+?(?: ?\*)?\(\*\)(?:\([^()]*\))?\))"), CELL = re.compile(@"^(DAT_[0-9a-f]+)$"), WORD = re.compile(@"^\w+$"),
        INTRINSIC = re.compile(@"^_(?:Interlocked|mm_[msl]fence|ReadWrite)|^__\w+$");
    /// <summary>the word that ends in front of p, "" when there is none (the group of `(\w+)$` in the text up to p)</summary>
    static string word(string tx, long p) {
        int e = (int)p;
        if (e > 0 && tx[e - 1] == '\n') e--;                  // `$` holds in front of a last line end too
        int b = e;
        while (b > 0 && (char.IsLetterOrDigit(tx[b - 1]) || tx[b - 1] == '_')) b--;
        return tx[b..e];
    }
    /// <summary>the calls of an expression in the order they are made: [(kind, name, arguments, target)]; kind c = function, i = through a
    /// pointer (name: the cell it is read from, when that is a global), v = virtual (name: number of the slot), x = intrinsic</summary>
    // rcdtor.py:88
    public static Lst<Call> calls(string tx, Dict<string, string> slot) {
        var at = new Dict<long, (string, string, string)>();
        foreach (var m in THROUGH.finditer(tx)) {
            long j = close(tx, m.start());
            if (Py.on(m[1])) {
                if (tx.StartsAt("->v(", j + 1)) at[j + 4] = ("v", slot.Get(m.g(1), m.g(1)), tx.Cut(m.end(), j));
            }
            else if (tx.StartsAt("(", j + 1)) {
                string t = bare(tx.Cut(m.end(), j));
                var f = FUN.search(t);
                var g = CELL.match(t);
                at[j + 1] = f is not null && WORD.Is(t) ? ("c", f.g(1), t) : ("i", g is not null ? g.g(1) : "", t);
            }
        }
        Lst<Call> @out = []; var st = new Lst<((string, string, string)?, long)>();
        var U = tx.Contains("*(volatile ") ? updates(tx) : [];
        for (long p = 0; p < tx.Length; p++) {
            char ch = tx.At(p);
            if (U.TryGetValue(p, out var u)) @out.Add(u);
            if (ch == '(') {
                (string, string, string)? e = at.TryGet(p, out var known) ? known : null;
                if (e is null) {
                    string w = word(tx, p);
                    var f = FUN.search(w);
                    if (f is not null) e = ("c", f.g(1), w);
                    else if (INTRINSIC.Is(w)) e = ("x", w, w);
                }
                st.Add((e, p));
            }
            else if (ch == ')' && st.Count > 0) {
                var (e, q) = st.Pop();
                if (e is var (kind, name, target)) @out.Add((kind, name, split(tx.Cut(q + 1, p)), target));
            }
        }
        return @out;
    }
    static readonly Rx UPDATE = re.compile(@"(\+\+|--|\()\*\(volatile (\w+)\*\)((?:\([suf][1248]\))*)(\(|[\w.]+)");
    /// <summary>updates of volatile places inside an expression (rclow.Lift.volup), `--*(volatile s4*)(p)` and `(*(volatile s4*)(p) -= y)`: {last character: the event}; kind x, name: operation and type, arguments: address and value</summary>
    static Dictionary<long, Call> updates(string tx) {
        var R = new Dictionary<long, Call>();
        foreach (var m in UPDATE.finditer(tx)) {
            long e = m.g(4) == "(" ? close(tx, m.end() - 1) : m.end() - 1, a = m.end() - m.g(4).Length - m.g(3).Length; string at = tx.Cut(a, e + 1);
            if (m.g(1) != "(") { R[e] = ("x", m.g(1) + m.g(2), [at], m.g(1)); continue; }
            long z = close(tx, m.start()); int q = tx.IndexOf("= ", (int)e); if (q < 0 || q > z || q - e > 5) continue;
            R[z] = ("x", tx.Cut(e + 1, q).Strip() + "=" + m.g(2), [at, tx.Cut(q + 2, z)], "=");
        }
        return R;
    }
    static readonly Dict<string, string> NONE = new();
    /// <summary>does the expression call something (calls(tx, {}))</summary>
    static bool called(string tx) => calls(tx, NONE).Count > 0;

    /// <summary>kind: E = one call or store, I = branch, L = loop, R = return, J = other jump, P = nothing the optimizer has to keep, O = mark</summary>
    // rcdtor.py:122
    public class Node : IRepr {
        public string kind, tx; public long top;
        public Call? ev;
        public Lst<Node> A, B;

        // rcdtor.py:124
        public Node(string kind, long top, string tx = "", Call? ev = null, Lst<Node>? A = null, Lst<Node>? B = null) {
            (this.kind, this.top, this.tx, this.ev) = (kind, top, tx, ev);
            this.A = A?.Copy() ?? [];
            this.B = B?.Copy() ?? [];
        }
        // rcdtor.py:127
        public string Repr() => F("%s%d %s", kind, top, tx.Cut(null, 40));
    }

    public static readonly Rx STORE = re.compile(@"^(\*\((?:volatile )?(\w+)\*\)(.*?)|(\w+)((?:\.\w+)*)) = (.*);$");
    static readonly Rx RETURN = re.compile(@"^return\b ?(.*?);$"), JUMP = re.compile(@"^(?:goto|break|continue)\b|^L\d+:");

    /// <summary>the parts of a condition at its top level, split at op (" && " or " || ")</summary>
    static Lst<string> parts(string c, string op) {
        Lst<string> @out = []; long d = 0, k = 0;
        for (long j = 0; j < c.Length; j++) {
            d += depth(c.At(j));
            if (d == 0 && c.StartsAt(op, j)) {
                @out.Add(c.Cut(k, j));
                k = j + op.Length;
            }
        }
        return @out + new Lst<string> { c.Cut(k) };
    }
    /// <summary>the tests of a condition with their calls in the order RdrShortCircuit makes them: a call behind && or || runs only when the parts in front of it let it, so
    /// `if (p && p->v()) X` and `if (p) { c = p->v(); if (c) X }` give the same nodes</summary>
    static Lst<Node> tests(string c, Lst<Node> A, Lst<Node> B, Dict<string, string> slot, long t, string h) {
        c = c.Strip();
        while (c.StartsWith('(') && close(c, 0) == c.Length - 1) c = c.Cut(1, -1).Strip();
        var P = parts(c, " || ");
        bool or = P.Count > 1;
        if (!or) P = parts(c, " && ");
        if (P.Count == 1 || !on("short") || !P.Cut(1).Any(x => calls(x, slot).Count > 0))
            return calls(c, slot).Select(e => new Node("E", t, h, e)).ToLst() + new Lst<Node> { new Node("I", t, c, null, A, B) };
        var rest = tests((or ? " || " : " && ").Join(P.Cut(1)), A, B, slot, t, h);
        return or ? tests(P[0], A, rest, slot, t, h) : tests(P[0], rest, B, slot, t, h);
    }

    /// <summary>statements -> nodes; mine(address text) = a store there hits the object</summary>
    // rcdtor.py:134
    public static Lst<Node> nodes(Lst<Nd> L, Func<string, bool> mine, Dict<string, string> slot, long? top = null) {
        Lst<Node> @out = [];
        foreach (var (i, n) in enumerate(L)) {
            long t = top ?? i;
            if (n is { line: true }) {
                string tx = n.h;
                bool r = RETURN.Is(tx);
                var C = calls(tx, slot);
                foreach (var c in C) @out.Add(new Node("E", t, tx, c));
                if (r) @out.Add(new Node("R", t, tx));
                else if (JUMP.Is(tx)) @out.Add(new Node("J", t, tx));
                else {
                    var m = STORE.match(tx);
                    if (m is not null && Py.on(m[2]) && !mine(m.g(3))) @out.Add(new Node("E", t, tx, ("s", m.g(2).Cut(1), [m.g(6)], m.g(3))));
                    else if (m is not null && Py.on(m[4]) && NAME.fullmatch(m.g(4)) is null) @out.Add(new Node("E", t, tx, ("s", m.g(4), [m.g(6)], m.g(4))));
                    else if (C.Count == 0) @out.Add(new Node("P", t, tx));
                }
            }
            else if (n is { block: true }) {
                string h = n.h;
                if (h.StartsWith("if (") && h.EndsWith(") {")) {
                    var (A, B) = (nodes(n.b!, mine, slot, t), nodes(n.e ?? [], mine, slot, t));
                    if (h.Contains("&&") || h.Contains("||")) @out.Extend(tests(h.Cut(4, -3), A, B, slot, t, h));
                    else {
                        foreach (var c in calls(h.Cut(3, -1), slot)) @out.Add(new Node("E", t, h, c));
                        @out.Add(new Node("I", t, h.Cut(4, -3), null, A, B));
                    }
                }
                else {
                    var b = nodes(n.b!, mine, slot, t);
                    var x = calls(h, slot).Select(c => new Node("E", t, h, c)).ToLst() + b + calls(n.z!, slot).Select(c => new Node("E", t, n.z!, c)).ToLst();
                    @out.Add(new Node("L", t, h + " " + n.z, null, x));
                }
            }
            else if (n is Region g) @out.Extend(nodes(g.L, mine, slot, t));      // a state inside the expansion
            else @out.Add(new Node("O", t));
        }
        return @out;
    }

    // rcdtor.py:174
    public static bool leaves(Lst<Node> M) => M.Count > 0 && M[-1].kind is "R" or "J";

    // rcdtor.py:178
    public static bool same(Call a, Call b) {
        if (a.kind != b.kind) return false;
        if (a.kind == "i") return !(Py.on(a.name) && Py.on(b.name)) || a.name == b.name;
        return a.name == b.name;
    }

    // a step of a trace: (node of the destructor, its node in the main path) for a call, store or loop, (test, branch, arms the other way round), (test, value it
    // was folded to), ("left", the return behind an arm)
    static Tup step(Node t, Node m) => new(Val.Of(t), Val.Of(m));
    static Tup step(Node t, Node m, bool flip) => new(Val.Of(t), Val.Of(m), flip);
    static Tup step(Node t, bool known) => new(Val.Of(t), known);
    static bool isnode(Val x) => x.Is<Node>();
    static Node node(Val x) => x.As<Node>()!;

    /// <summary>nothing the optimizer has to keep: a plain assignment, or a test with nothing else in its arms (Body.prune leaves both out of the destructor)</summary>
    static bool idle(Node n) => n.kind is "P" or "O" || n.kind == "I" && on("idle") && n.A.All(idle) && n.B.All(idle);

    /// <summary>T (the destructor) against M from i on: yields (index behind the copy, trace)</summary>
    // rcdtor.py:186
    public static IEnumerable<(long, Lst<Tup>)> seq(Lst<Node> T, Lst<Node> M, long i, Lst<Tup> tr, long depth = 0) {
        if (depth > 60) yield break;
        if (T.Count == 0) {
            yield return (i, tr);
            yield break;
        }
        long j = i;
        while (j < M.Count && idle(M[j])) j++;
        var t = T[0]; var m = j < M.Count ? M[j] : null;
        if (t.kind == "E") {
            if (m is not null && m.kind == "E" && same(t.ev!.Value, m.ev!.Value))
                foreach (var x in seq(T.Cut(1), M, j + 1, tr + [step(t, m)], depth + 1)) yield return x;
        }
        else if (t.kind == "I") {
            if (m is not null && m.kind == "I")
                foreach (bool flip in new[] { false, true }) {
                    var (A, B) = flip ? (m.B, m.A) : (m.A, m.B);
                    foreach (var x in arms(t, A, B, T.Cut(1), M, j, tr + [step(t, m, flip)], depth + 1)) yield return x;
                }
            foreach (var x in seq(t.A + T.Cut(1), M, i, tr + [step(t, true)], depth + 1)) yield return x;      // the test is folded
            foreach (var x in seq(t.B + T.Cut(1), M, i, tr + [step(t, false)], depth + 1)) yield return x;
        }
        else if (t.kind == "L" && m is not null && m.kind == "L")
            foreach (var x in full(t.A, m.A, tr + [step(t, m)], depth + 1))
                foreach (var y in seq(T.Cut(1), M, j + 1, x, depth + 1)) yield return y;
    }

    /// <summary>T against all of M; a return behind it is noted</summary>
    // rcdtor.py:212
    public static IEnumerable<Lst<Tup>> full(Lst<Node> T, Lst<Node> M, Lst<Tup> tr, long depth) {
        foreach (var (i, x) in seq(T, M, 0, tr, depth)) {
            var R = M.Cut(i).Where(n => !idle(n)).ToLst();
            if (R.Count == 0 || R.Count == 1 && R[0].kind is "R" or "J") yield return x + R.Cut(null, 1).Select(q => new Tup("left", q.tx)).ToLst();
        }
    }

    // rcdtor.py:220
    public static IEnumerable<(long, Lst<Tup>)> arms(Node t, Lst<Node> A, Lst<Node> B, Lst<Node> rest, Lst<Node> M, long j, Lst<Tup> tr, long depth) {
        bool a = leaves(A), b = leaves(B);
        foreach (var x in full(t.A + (a ? rest : []), A, tr, depth))                                           // an arm that leaves has the rest of the copy inside
            foreach (var y in full(t.B + (b ? rest : []), B, x, depth)) {
                if (a && b) yield return (j + 1, y);
                else foreach (var z in seq(rest, M, j + 1, y, depth)) yield return z;
            }
    }

    static readonly Rx CASTS = re.compile(@"^(?:\((?:[suf][1248]|P)\))+");
    /// <summary>the body of a function without a value: what its returns give back is left over in the register</summary>
    // rcdtor.py:230
    public static Lst<Nd> voided(Lst<Nd> L, bool tail = true) {
        Lst<Nd> @out = [];
        foreach (var (i, n) in enumerate(L)) {
            bool last = tail && i == L.Count - 1;
            if (n is { line: true }) {
                var m = RETURN.match(n.h);
                if (m is not null) {
                    if (called(m.g(1))) @out.Add(CASTS.sub("", m.g(1)) + ";");
                    if (!last) @out.Add("return;");
                    break;
                }
                @out.Add(n);
            }
            else if (n is { block: true } && n.h.StartsWith("if (")) @out.Add(new Nd(n.h, voided(n.b!, last), n.e is null ? null : voided(n.e, last), n.z!));
            else if (n is { block: true }) @out.Add(new Nd(n.h, voided(n.b!, false), n.e is null ? null : voided(n.e, false), n.z!));
            else {
                if (n is Region r) r.L = voided(r.L, last);
                @out.Add(n);
            }
        }
        return @out;
    }

    /// <summary>is the last statement a plain return</summary>
    static bool returns(Lst<Nd> L) => L.Count > 0 && L[-1] is { line: true, h: "return;" };
    /// <summary>`if (c) { ..; return; } rest` -> `if (c) { .. } else { rest }`: returns of a destructor end only the copy</summary>
    // rcdtor.py:255
    public static Lst<Nd> nojump(Lst<Nd> L) {
        Lst<Nd> @out = [];
        foreach (var (i, n) in enumerate(L)) {
            if (n is { block: true } && n.h.StartsWith("if (")) {
                Lst<Nd> a = nojump(n.b!), b = nojump(n.e ?? []);
                if (returns(a)) return @out + [new Nd(n.h, a.Cut(null, -1), b + nojump(L.Cut(i + 1)), n.z!)];
                if (returns(b)) return @out + [new Nd(n.h, a + nojump(L.Cut(i + 1)), b.Cut(null, -1), n.z!)];
                @out.Add(new Nd(n.h, a, b.Count > 0 ? b : null, n.z!));
            }
            else @out.Add(n);
        }
        return @out;
    }

    static readonly Rx POINTERS = re.compile(@"\(P\)|\(\w+ ?\*\)"), PLAIN = re.compile(@"\((?:[suf][1248]|P)\)"), I64 = re.compile(@"u?i64\b"), SUM = re.compile(@"[-+() \d]+");
    /// <summary>is there a `*` besides those of casts</summary>
    static bool reads(string tx) => POINTERS.sub("", tx).Contains('*');
    /// <summary>(variable, offset) of an address made of one variable and constants, else None</summary>
    // rcdtor.py:271
    public static (string, long)? place(string tx) {
        if (reads(tx)) return null;
        string q = PLAIN.sub("", tx);
        var V = NAME.findall(q);
        q = NAME.sub("0", I64.sub("", q));
        if (V.Count != 1 || SUM.fullmatch(q) is null) return null;
        return (V[0], eval(q));                               // digits, signs and brackets only
    }

    /// <summary>the value of a text of digits, signs, brackets and blanks.  Errors as in Python: SyntaxError when it is no expression, TypeError when a bracket
    /// stands behind a number or another bracket (a call) or when an empty one is counted with</summary>
    public static long eval(string q) {
        int i = 0; string? wrong = null;                      // wrong: an error of the evaluation: the text is read to its end first
        char next() {
            while (i < q.Length && q[i] == ' ') i++;
            return i < q.Length ? q[i] : '\0';
        }
        Int sum() {
            var v = signed();
            while (next() is '+' or '-') {
                char op = q[i++];
                var w = signed();
                v = op == '+' ? v + w : v - w;
            }
            return v;
        }
        Int signed() {
            if (next() is '+' or '-') return q[i++] == '-' ? -signed() : signed();
            Int v;
            if (next() == '(') v = bracket("unsupported operand type(s) for +: 'int' and 'tuple'");
            else {
                int b = i;
                while (i < q.Length && char.IsAsciiDigit(q[i])) i++;
                string s = q[b..i];
                if (s == "" || s[0] == '0' && s.Strip("0") != "") throw new SyntaxError();
                v = int128(s);
            }
            while (next() == '(') {
                bracket(null);
                wrong ??= "'int' object is not callable";
            }
            return v;
        }
        Int bracket(string? empty) {                          // empty: the error when nothing stands in it
            i++;
            Int v = 0;
            if (next() == ')') wrong ??= empty;
            else v = sum();
            if (next() != ')') throw new SyntaxError();
            i++;
            return v;
        }
        var r = sum();
        if (next() != '\0') throw new SyntaxError();
        return wrong is null ? checked((long)r) : throw new TypeError(wrong);
    }

    static readonly Rx SLOT = re.compile(@"struct (\w*VC\d+) : \w*VB<(\d+)>");
    /// <summary>{class of the reader's virtual calls: slot number}</summary>
    // rcdtor.py:283
    public static Dict<string, string> slots(Lst<string> head) => dict(head.SelectMany(h => SLOT.finditer(h)).Select(m => (m.g(1), m.g(2))));

    /// <summary>rest = statements behind the copy; put = [(offset, type, value)] stores that have to stand at the end of the scope;
    /// void = a return belongs to the copy, so that the function has no value</summary>
    // rcdtor.py:288
    public class Found {
        public Lst<Nd> rest; public Lst<(long, string, string)> put; public bool @void;

        // rcdtor.py:291
        public Found(Lst<Nd> rest, Lst<(long, string, string)> put, bool @void) => (this.rest, this.put, this.@void) = (rest, put, @void);
    }

    // rcdtor.py:295
    public class Body {
        public string call; public Lst<string> head, par, decl; public Lst<Nd> tree, flat; public string why;
        public Dict<string, string> slot;
        public Dict<string, string> env = new();
        public Lst<Node> T;
        /// <summary>the class rcobj wrote for a destructor with bases and members of its own, None: it has none</summary>
        public string? cls;

        // rcdtor.py:296
        public Body(string call, Lst<string> head, Lst<string> par, Lst<string> decl, Lst<Nd> tree, Lst<Nd> flat, string why = "") {
            (this.call, this.head, this.par, this.decl, this.tree, this.flat, this.why) = (call, head, par, decl, tree, flat, why);
            slot = slots(head);
            env = new();
            fix(flat);
            T = prune(nodes(nojump(flat), mine, slot));
        }

        static readonly Rx SET = re.compile(@"^(v\d+) = (.*);$");
        /// <summary>values of the variables that are set once</summary>
        // rcdtor.py:303
        public void fix(Lst<Nd> L) {
            Dict<string, long> n = new(); Dict<string, string> D = new();

            void go(Lst<Nd> L) {
                foreach (var x in L) {
                    if (x.line) {
                        var m = SET.match(x.h);
                        if (m is not null) {
                            n[m.g(1)] = n.Get(m.g(1), 0) + 1;
                            D[m.g(1)] = m.g(2);
                        }
                    }
                    else if (x.block) {
                        go(x.b!);
                        go(x.e ?? []);
                    }
                }
            }
            go(L);
            env = dict(D.Items.Where(x => n[x.k] == 1 && calls(x.v, slot).Count == 0));
        }

        // rcdtor.py:320
        public string value(string tx, Dict<string, string>? env = null) {
            env ??= this.env;
            foreach (long _ in range(6)) {
                string q = NAME.sub(m => env.TryGet(m.g(), out var e) ? $"({e})" : m.g(), tx);
                if (q == tx) break;
                tx = q;
            }
            return tx;
        }

        static readonly Rx A0 = re.compile(@"\ba0\b");
        /// <summary>distance from the object for an address made of it and constants, else None</summary>
        // rcdtor.py:329
        public long? offset(string addr) {
            string tx = value(addr);
            if (!A0.Has(tx) || reads(tx)) return null;
            string q = PLAIN.sub("", tx);
            q = I64.sub("", q).Replace("a0", "0");
            return SUM.fullmatch(q) is not null ? eval(q) : null;                                              // digits, signs and brackets only
        }

        // rcdtor.py:338
        public bool mine(string addr) => offset(addr) is not null;

        /// <summary>only what the optimizer has to keep</summary>
        // rcdtor.py:341
        public Lst<Node> prune(Lst<Node> N) {
            Lst<Node> @out = [];
            foreach (var n in N) {
                if (n.kind is "P" or "O" or "R" or "J") continue;
                if (n.kind == "I") {
                    (n.A, n.B) = (prune(n.A), prune(n.B));
                    if (n.A.Count == 0 && n.B.Count == 0) continue;
                }
                else if (n.kind == "L") {
                    n.A = prune(n.A);
                    if (n.A.Count == 0) continue;
                }
                @out.Add(n);
            }
            return @out;
        }

        static readonly Rx READ = re.compile(@"^\*\((?:volatile )?(\w+)\*\)(.*)$");
        /// <summary>(offset, type) when the value is read from the object</summary>
        // rcdtor.py:358
        public (long, string)? field(string tx) {
            var m = READ.match(bare(value(tx)));
            if (m is null) return null;
            return offset(m.g(2)) is long o ? (o, m.g(1)) : null;
        }

        static readonly Rx IMPORTED = re.compile(@"(?m)^extern ""C"" __declspec\(dllimport\) void (\w+)\(\);$");
        /// <summary>this body without the calls of imported functions that have neither arguments nor a value: std::_Container_base0::_Orphan_all
        /// is inline and empty in the header and exported by the library, so that one copy calls it and another one has nothing;
        /// None when there is no such call</summary>
        // rcdtor.py:366
        public Body? drop() {
            var E = set(IMPORTED.findall("\n".Join(head)));
            if (E.Count == 0 || Py.on(cls)) return null;

            Lst<Nd> go(Lst<Nd> L) {
                Lst<Nd> @out = [];
                foreach (var n in L) {
                    if (n.line && n.h.EndsWith("();") && E.Has(n.h.Cut(null, -3))) continue;
                    @out.Add(n.block ? new Nd(n.h, go(n.b!), n.e is null ? null : go(n.e), n.z!) : n);
                }
                return @out;
            }
            var z = go(flat);
            if (text(z) == text(flat)) return null;
            return new Body(call, head, par, decl, z, z) { cls = null };
        }

        /// <summary>the inliner went one level deeper in the out-of-line destructor than in the main path: this body with the copy of F
        /// (a function of one parameter) written as the call again, None when there is none in it</summary>
        // rcdtor.py:388
        public Body? back(Body F) {
            if (F.T.Count == 0 || Py.on(F.why) || Py.on(F.cls) || F.par.Count != 1) return null;
            string name = "FUN_" + F.call.Cut(2);

            Lst<Nd>? go(Lst<Nd> L) {
                var M = nodes(L, mine, slot);
                foreach (long j in range(M.Count)) {
                    if (j != 0 && M[j].top == M[j - 1].top) continue;
                    foreach (var (i, tr) in seq(F.T, M, j, [])) {
                        if (i == j || any(tr, x => x.Count < 2 || !isnode(x[1])) || i < M.Count && M[i].top == M[i - 1].top) continue;
                        var A = new Set<string>();
                        foreach (var (t, m) in tr.Select(x => (node(x[0]), node(x[1]))))
                            if (t.kind == "E")
                                foreach (var (a, b) in zip(t.ev!.Value.args, m.ev!.Value.args)) if (bare(F.value(a)) == "a0") A.Add(bare(b));
                        if (A.Count == 1) {
                            long t = min(tr.Select(x => node(x[1]).top));
                            return L.Cut(null, t) + [new Nd($"{name}((s8){A.Pop()});")] + L.Cut(M[i - 1].top + 1);
                        }
                    }
                }
                foreach (var (k, n) in enumerate(L))
                    if (n.block) {
                        var z = n.b!.Count > 0 ? go(n.b) : null;
                        if (z is not null) return L.Cut(null, k) + [new Nd(n.h, z, n.e, n.z!)] + L.Cut(k + 1);
                        z = n.e is { Count: > 0 } ? go(n.e) : null;
                        if (z is not null) return L.Cut(null, k) + [new Nd(n.h, n.b, z, n.z!)] + L.Cut(k + 1);
                    }
                return null;
            }
            var z = go(flat);
            if (z is null) return null;
            string declared = $"extern \"C\" void {name}(s8);";
            return new Body(call, head + (re.search($@"\b{name}\(", "\n".Join(head)) is not null ? [] : [declared]), par, decl, z, z) { cls = null };
        }

        // ---- the copy in the main path
        /// <summary>the copy of this destructor for the object v at the start of L; last = {offset: value stored last}; later = text of what
        /// runs behind L -> Found or None</summary>
        // rcdtor.py:425
        public Found? match(Lst<Nd> L, string v, Lst<string> head, Dict<long, string> last, string later = "", bool loose = false) {
            var me = re.compile($@"\b{v}\b");
            Dict<string, string> env = new(); Set<string> two = new();

            bool mine(string addr) {
                string q = value(addr, env);
                return me.Has(q) && !reads(q);
            }
            foreach (var n in L) {
                var m = n.line ? SET.match(n.h) : null;
                if (m is not null && env.Has(m.g(1))) two.Add(m.g(1));
                else if (m is not null && !called(m.g(2))) env[m.g(1)] = m.g(2);
            }
            foreach (string x in two) env.Del(x);             // set twice: its value depends on the place
            var M = nodes(L, mine, slots(head));
            foreach (var (i, tr) in seq(T, M, 0, [])) {
                var f = found(L, M, i, tr, v, env, last, later);
                if (f is not null) return f;
            }
            return null;
        }

        /// <summary>the copy for an object at the address `at` = (variable, offset), not in the frame: here its stores stay
        /// -> number of statements of L, None when L does not begin with it</summary>
        // rcdtor.py:449
        public long? placed(Lst<Nd> L, (string, long) at, Func<string, (string, long)?> where, Lst<string> head) {
            var T = prune(nodes(nojump(flat), _ => false, slot));
            var M = nodes(L, _ => false, slots(head));
            if (T.Count == 0) return null;

            bool mine(string a, string b) {                   // an address in the object: the same place in both
                return offset(a) is not long x || where(b) is var (v, o) && v == at.Item1 && o == at.Item2 + x;
            }
            foreach (var (i, tr) in seq(T, M, 0, [])) {
                var used = tr.Where(x => x.Count >= 2 && isnode(x[1])).ToLst();
                if (used.Count == 0 || i < M.Count && M[i].top == M[i - 1].top && M[i].kind != "R") continue;
                if (any(tr, x => x.Count == 2 && x[1].IsBool) && used.Count < 2 || any(tr, x => x[0] == "left")) continue;
                if (all(used.Select(x => (t: node(x[0]), m: node(x[1]))).Where(x => x.t.kind == "E").SelectMany(x => pairs(x.t.ev!.Value, x.m.ev!.Value)), x => mine(x.a, x.b)))
                    return M[i - 1].top + 1;
            }
            return null;
        }
        /// <summary>the texts of a call or store that belong together: arguments, or the address stored to</summary>
        static IEnumerable<(string a, string b)> pairs(Call t, Call m) => t.kind != "s" ? zip(t.args, m.args) : [(t.target, m.target)];

        static readonly Rx SETS = re.compile(@"^(v\d+) = ");
        /// <summary>`n in S` of a statement and a set of texts</summary>
        static bool within(Nd n, Set<string> S) => n.block ? throw new TypeError("unhashable type: 'list'") : n.line && S.Has(n.h);
        // rcdtor.py:471
        public Found? found(Lst<Nd> L, Lst<Node> M, long i, Lst<Tup> tr, string v, Dict<string, string> env, Dict<long, string> last, string later) {
            var used = tr.Where(x => x.Count >= 2 && isnode(x[1])).ToLst();
            if (used.Count == 0 && any(L.Cut(null, 1), n => n.line && re.search($@"&{v}\b|\b{v}\.", n.h) is not null && called(n.h)))
                return null;                                  // nothing left of it, but a call with the object follows
            long n = i != 0 ? M[i - 1].top + 1 : 0;
            if (i != 0 && i < M.Count && M[i].top == M[i - 1].top && M[i].kind != "R") return null;           // a statement only half used
            bool @void = false;
            if (i != 0 && i < M.Count && M[i].top == M[i - 1].top) @void = true;                               // `return f(x);` whose call is the last one of the copy
            if (any(used, x => node(x[1]).kind == "E" && node(x[1]).tx.StartsWith("return"))) @void = true;
            // left-overs behind the last kept part
            Lst<Nd> cut = L.Cut(null, n), rest = L.Cut(n);
            var left = set(tr.Where(x => x[0] == "left" && !called((string)x[1])).Select(x => (string)x[1]));
            if (left.Count > 0 && !@void) {                   // an arm of the copy that leaves: with the same statement as the end
                if (left.Count > 1 || rest.Count > 0 && !within(rest[0], left)) return null;
                if (rest.Count == 0) rest = left.Select(x => new Nd(x)).ToLst();
            }
            long k = 0;
            while (k < rest.Count && rest[k].line) {
                var m = STORE.match(rest[k].h);
                if (m is not null && (m[4] == v || Py.on(m[2]) && re.search($@"&{v}\b", m.g(3)) is not null) && !called(rest[k].h)) {
                    k++;
                    continue;
                }
                break;
            }
            rest = rest.Cut(k);
            string tail = text(rest) + "\n" + later;
            var W = set(text(cut).SplitBy("\n").Where(x => SETS.Is(x) && called(x)).Select(x => SETS.match(x)!.g(1)));
            foreach (string w in W) {                         // a value of the copy: left over in the return register, or no copy
                string z = re.sub($@"(?m)^return (?:\((?:[suf][1248]|P)\))*{w};$", "return;", tail);
                if (re.search($@"\b{w}\b", z) is not null) return null;
                @void = @void || z != tail;
            }
            Lst<Nd> keep = [];
            foreach (var x in reversed(cut)) {                // values the code behind uses
                var m = x.line ? SET.match(x.h) : null;
                if (m is not null && re.search($@"\b{m[1]}\b", tail + "\n" + "\n".Join(keep.Select(y => y.h))) is not null) {
                    if (called(x.h)) {
                        if (@void || re.search($@"\b{m[1]}\b", tail) is null) continue;
                        return null;                          // a value of the copy is used behind it
                    }
                    keep.Insert(0, x);
                }
            }
            var put = values(tr, env, v, last);
            return put is null ? null : new Found(keep + rest, put, @void);
        }

        static readonly Rx TEST = re.compile(@"^(.*?) (!=|==|>=|<|>|<=) (.*)$"), ADDRESS = re.compile(@"^\(?(?:\(s8\))?&?(?:FUN|DAT)_");
        /// <summary>what the object must hold at the end of its scope for this copy to come out</summary>
        // rcdtor.py:517
        public Lst<(long, string, string)>? values(Lst<Tup> tr, Dict<string, string> env, string v, Dict<long, string> last) {
            var put = new Dict<long, (string, string)>();

            void want(string t, string m) {
                if (field(t) is not var (o, ty)) return;
                string q = bare(value(m, env));
                if (re.search($@"\b{v}\b", q) is not null) return;
                if (last.Get(o) is string l && bare(value(l, env)) == q) return;
                if (NUM.Is(q)) put[o] = (ty, q);
            }
            foreach (var x in tr) {
                if (x[0] == "left") continue;
                var t = node(x[0]);
                if (x[1].IsBool) {
                    bool m = (bool)x[1];
                    var q = TEST.match(t.tx);
                    if ((q is not null ? field(q.g(1)) : null) is not var (o, ty)) return null;                // a test of something else is never folded
                    string op = q!.g(2); var d = NUM.match(q.g(3));
                    if (d is null) return null;
                    Int c = int128(d.g(1), 0);
                    string? held = put.TryGet(o, out var p) ? p.Item2 : last.Get(o);
                    var e = held is not null ? NUM.match(bare(held)) : null;
                    if (e is not null) {
                        Int z = int128(e.g(1), 0);
                        if (op switch { "!=" => z != c, "==" => z == c, ">=" => z >= c, "<" => z < c, ">" => z > c, _ => z <= c } == m) continue;
                    }
                    if (op == "!=" && !m || op == "==" && m) put[o] = (ty, str(c));
                    else if (Py.on(last.Get(o)) && ADDRESS.Is(last[o]) && c == 0) continue;                    // the address of something is not null
                    else return null;
                }
                else if (isnode(x[1])) {
                    var m = node(x[1]);
                    if (t.kind == "E") {
                        var (te, me) = (t.ev!.Value, m.ev!.Value);
                        foreach (var (a, b) in zip(te.args, me.args)) want(a, b);
                        if (te.kind == "i") want(te.target, me.target);
                    }
                }
            }
            return sorted(put.Items, x => x.k).Select(x => (x.k, x.v.Item1, x.v.Item2)).ToLst();
        }
    }

    // rcdtor.py:566
    public static string text(Lst<Nd> L) {
        Lst<string> @out = [];
        foreach (var n in L) {
            if (n is { line: true }) @out.Add(n.h);
            else if (n is { block: true }) @out.Extend([n.h, text(n.b!), text(n.e ?? []), n.z!]);
            else if (n is Region r) @out.Add(text(r.L));
        }
        return "\n".Join(@out);
    }

    public static readonly Dict<string, Body?> _BODY = new();
    public static readonly Lst<string> _OPEN = [];
    public static readonly Lst<long> _LOW = [1 << 30];
    static readonly Rx JUMPS = re.compile(@"\bgoto\b|^\s*L\d+:", re.M);

    static readonly Rx BARE = re.compile(@"\brt_fn\(\)\s*\{\s*(return )?(\w*FUN_[0-9a-f]+)\(\);\s*\}"), PROTO = re.compile(@"(\w*FUN_[0-9a-f]+)\(\);");
    /// <summary>a destructor that is one jump to another function hands its object on, also when that function never reads it (then the text has no argument): the body is the destructor of a base or
    /// of the first member, expanded (option dthis)</summary>
    static string handed(string t) {
        if (!on("dthis") || BARE.search(t) is not { } m) return t;
        string f = m.g(2);
        return t.Replace(m[0]!, $"rt_fn(s8 a0)\n{{\n{m[1]}{f}(a0);\n}}").Replace(f + "();", f + "(s8);");
    }

    /// <summary>the lifted body of the destructor at an address (text), None when it cannot be used</summary>
    // rcdtor.py:581
    public static Body? body(string call) => body(call, false);
    /// <summary>bare: the text as it is, without the argument `handed` puts in</summary>
    public static Body? body(string call, bool bare) {
        string key = bare ? call + "!" : call;
        if (_BODY.TryGet(key, out var known)) return known;
        if (_OPEN.Contains(call)) {                           // a destructor that calls itself; what was worked out with this answer is not kept
            _LOW[0] = min(_LOW[0], _OPEN.Index(call));
            return null;
        }
        long low = _LOW[0];
        _LOW[0] = 1 << 30;
        _OPEN.Add(call);
        Body? @out = null;
        try {
            string t = bare ? rcread.start(call) : handed(rcread.start(call));
            if (rcobj.split(rcobj.flat(t)) is var (head, _, par, decl, B) && par.Count <= 1 && !JUMPS.Has(t)) {
                var tree = voided(rcalt.parse(B));
                @out = new Body(call, head, par, decl, tree, tree) { cls = null };
                if (t.Contains("FUN_e001") || t.Contains("FUN_e000")) {                                        // bases and members: the class as rcobj writes it
                    string u = rcobj.raised(t, int64(call, 16));
                    @out.cls = rcobj.WHY.Get(int64(call, 16)) is null && u.Contains("rt_fn::~rt_fn()") ? u : null;
                    if (@out.cls is null) @out.why = "tables of the destructor";
                }
            }
        }
        catch (Exception e) when (e is not SystemExit) {      // not liftable: no body
            @out = null;
            WHY[call] = F("%s %s", errname(e), e.Message.Cut(null, 80));
        }
        _OPEN.Pop();
        if (_LOW[0] >= _OPEN.Count) {                         // it asked for nothing that is still being worked out further up
            _BODY[key] = @out;
            _LOW[0] = low;
        }
        else _LOW[0] = min(low, _LOW[0]);
        return @out;
    }

    public static readonly Dict<string, string> WHY = new();
}
