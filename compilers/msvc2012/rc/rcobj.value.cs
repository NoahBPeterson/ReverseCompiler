using System.Text;
/// <summary>rcobj, objects of a class type handed over by value.
///
/// On x64 the called function destroys such a parameter.  The caller builds the object in its frame, keeps its address in a cell for the cleanup code, works out the other arguments, and the state ends directly in
/// front of the call (probe runs/low/claude/bv/p1.cpp, t1 to t4).  Arguments of a class type come first, from the last one to the first, then the other ones with calls.  All of it is one expression in the source.
/// The state is only in the tables when one of the other arguments holds a call (EhSyncCleanDtor 10098b90, see haunt).  Where the order of the arguments is decided: front end, not verified in the code</summary>
public static partial class rcobj {
    public partial class Raise {
        static readonly Rx ATVAR = re.compile(@"^\(s8\)&(v\d+)$"), BUILDS = re.compile(@"^(?:(v\d+) = (?:\(\w+\))*)?(?:x\d+_)?FUN_([0-9a-f]+)\("), VALUE = re.compile(@"^(v\d+) = (.*);$"),
            PROTO = re.compile(@"^extern ""C"" ((?:__declspec\(\w+\) )*)(\w+) FUN_([0-9a-f]+)\((.*)\);$"), TARGET = re.compile(@"(?:x\d+_)?FUN_([0-9a-f]+)$"), CASTED = re.compile(@"\(\((\w+)\(\*\)\(([^()]*)\)\)(.*)\)$");
        long values;

        /// <summary>the list with every such call written as one expression (option RCOBJ_byval)</summary>
        Lst<Nd> valued(Lst<Nd> L) {
            for (int i = 0; i < L.Count; i++) {
                if (L[i] is rcdtor.Region r) {
                    if (i > 0 && i + 1 < L.Count && byvalue(L, i) is { } N) { L = N; i--; continue; }
                    r.L = valued(r.L);
                }
                else if (L[i].block) L[i] = new Nd(L[i].h, valued(L[i].b!), L[i].e is null ? null : valued(L[i].e!), L[i].z!);
            }
            return L;
        }

        /// <summary>the objects built from L[i - 1] on, one region inside the other, and the values worked out in between; false: another form</summary>
        bool gather(Lst<Nd> L, int i, Lst<(string v, string? r, string make)> objs, Lst<(string v, string e)> vals) {
            var r = (rcdtor.Region)L[i]; var s = S[r.k];
            if (s.kind != "ptr" || s.add != 0 || s.call is null || ATVAR.match(r.at ?? "") is not { } m || !L[i - 1].line || BUILDS.match(L[i - 1].h) is not { } b || !L[i - 1].h.EndsWith(");")) return false;
            string v = m.g(1), h = L[i - 1].h; long z = rcalt.match(h, b.end() - 1); if (z != h.Length - 2) return false;
            var A = rcdtor.split(h.Cut(b.end(), z)); long at = A.Index("(s8)&" + v); if (at is < 0 or > 1) return false;
            if (PROTO_of(b.g(2)) is not { } p || p.args.Count != A.Count) return false;
            string T = classof(v, s), c = $"Q{++values}_"; var rest = A.Cut(at + 1); var types = p.args.Cut(at + 1);
            structs.Add($"struct {c} {{ {(at == 0 ? "static " : "")}{p.spec}{T} FUN_{b.g(2)}({", ".Join(types)}); }};");
            objs.Add((v, b[1], at == 0 ? $"{c}::FUN_{b.g(2)}({", ".Join(rest)})" : $"(({c}*)({A[0]}))->FUN_{b.g(2)}({", ".Join(rest)})"));
            for (int k = 0; k < r.L.Count; k++) {
                if (r.L[k] is rcdtor.Region) return k == r.L.Count - 1 && k > 0 && gather(r.L, k, objs, vals) && vals.Count > 0 && take(vals, objs[-1L].make);
                if (!r.L[k].line) return false;
                if (k + 1 < r.L.Count && r.L[k + 1] is rcdtor.Region) continue;                 // builds the next object
                if (VALUE.match(r.L[k].h) is not { } w) return false; vals.Add((w.g(1), w.g(2)));
            }
            return true;
        }
        static bool take(Lst<(string v, string e)> vals, string make) => true;

        (string spec, string ret, Lst<string> args)? PROTO_of(string f) {
            foreach (string x in head) if (PROTO.match(x) is { } m && m.g(3) == f && !m.g(4).Contains("...") && !m.g(1).Contains("noreturn")) return (m.g(1), m.g(2), m.g(4).Strip() is "" or "void" ? [] : rcdtor.split(m.g(4)));
            return null;
        }

        readonly Dict<string, string> valueclass = new();
        /// <summary>the class of the object in the variable v with the destructor of state s</summary>
        string classof(string v, State s) {
            string t = type.Get(v, "s8"), key = t + " " + s.call;
            if (valueclass.TryGet(key, out var T)) return T;
            T = $"V{valueclass.Count}_D{s.call!.Cut(2)}"; declare(s.call.Cut(2));
            structs.Add($"struct {T} {{ {t} q; {T}(const {T}&); __forceinline ~{T}() {{ FUN_{s.call.Cut(2)}((s8)this); }} }};");
            return valueclass[key] = T;
        }

        Lst<Nd>? byvalue(Lst<Nd> L, int i) {
            var n0 = structs.Count; long v0 = values; var keep = valueclass.Items.Select(q => q.k).ToHashSet();
            Lst<Nd>? no() { structs = structs.Cut(null, n0); values = v0; foreach (var k in valueclass.Keys.Where(k => !keep.Contains(k)).ToLst()) valueclass.Del(k); return null; }
            Lst<(string v, string? r, string make)> objs = []; Lst<(string v, string e)> vals = [];
            var to = L[i + 1]; if (to is rcdtor.Region or rcdtor.Out or rcdtor.Flag || !gather(L, i, objs, vals)) return no();
            string h = to.h; long lo = -1, hi = -1;
            foreach (var o in objs) {
                if (o.r is null) { if (h.IndexOf($"(s8)&{o.v}", StringComparison.Ordinal) < 0) return no(); }
                string x = o.r is not null && rcscope.word(o.r, h) ? o.r : "&" + o.v; var hits = re.finditer($@"(?<![\w.]){re.escape(x)}\b", h).ToList(); if (hits.Count != 1) return no();
                // the call around the first one: every other object has to be an argument of the same call
                if (lo < 0) { long d = 0; for (long k = hits[0].start() - 1; k >= 0; k--) { if (h[(int)k] == ')') d++; else if (h[(int)k] == '(' && d-- == 0) { if (k > 0 && (char.IsLetterOrDigit(h[(int)k - 1]) || h[(int)k - 1] == ')') && !re.search(@"\((?:s8|P|u8)\)$", h.Cut(null, k)).isa()) { lo = k; break; } d = 0; } } if (lo < 0) return no(); hi = rcalt.match(h, lo); }
                else if (hits[0].start() < lo || hits[0].start() > hi) return no();
            }
            var A = rcdtor.split(h.Cut(lo + 1, hi)); string f = h.Cut(null, lo), ret; Lst<string> types; string callee;
            if (TARGET.search(f) is { } nm && PROTO_of(nm.g(1)) is { } p) { (ret, types, callee) = (p.ret, p.args, "FUN_" + nm.g(1)); f = f.Cut(null, nm.start()); }
            else if (CASTED.search(f) is { } cs) { (ret, types, callee) = (cs.g(1), rcdtor.split(cs.g(2)), cs.g(3)); f = f.Cut(null, cs.start()); }
            else return no();
            if (types.Count != A.Count) return no();
            types = types.Copy(); var free = new Lst<int>();
            for (int k = 0; k < A.Count; k++) {
                string a = CASTS.sub("", A[k]); var o = objs.FirstOrDefault(o => a == o.r || a == "&" + o.v);
                if (o.make is null) { free.Add(k); continue; }
                A[k] = o.make; types[k] = classof(o.v, S[((rcdtor.Region)L[i]).k]);
            }
            if (free.Count != A.Count - objs.Count) return no();
            // the values between: each is read once, by an argument (or by the next value)
            string rest = "\n".Join(L.Cut(i + 2).Select(q => flat([q]))) + (to.block ? flat(to.b!) + (to.e is null ? "" : flat(to.e)) : "") + h.Cut(null, lo) + h.Cut(hi);
            foreach (var (v, e) in vals.AsEnumerable().Reverse()) {
                var rx = re.compile($@"(?<![\w.]){v}\b"); int hit = -1; foreach (int k in range(A.Count).Select(k => (int)k)) { int c = rx.findall(A[k]).Count; if (c > 1 || c == 1 && hit >= 0) return no(); if (c == 1) hit = k; }
                if (hit < 0 || type.Get(v) is not { } t || t.StartsWith("volatile")) return no();
                if (re.search($@"(?<![\w.]){v}\b(?! = )", rest) is not null && tree_reads(L, i + 2, v)) return no();
                A[hit] = rx.sub(($"(({t})({e}))").Replace("\\", "\\\\"), A[hit]);
            }
            string made = $"{f}(({ret}(*)({", ".Join(types)})){callee})({", ".Join(A)}){h.Cut(hi + 1)}";
            var node = to.line ? new Nd(made) : new Nd(made, to.b!, to.e, to.z!);
            return L.Cut(null, i - 1) + new Lst<Nd> { node } + L.Cut(i + 2);
        }
        /// <summary>does something behind L[i ..) read the variable before it is set again?</summary>
        bool tree_reads(Lst<Nd> L, int i, string v) {
            foreach (var n in L.Cut(i)) { string x = flat([n]); if (!rcscope.word(v, x)) continue; return !(n.line && n.h.StartsWith(v + " = ") && !rcscope.word(v, n.h.Cut(v.Length + 3))); }
            return false;
        }
    }
    static bool isa(this M? m) => m is not null;
}
