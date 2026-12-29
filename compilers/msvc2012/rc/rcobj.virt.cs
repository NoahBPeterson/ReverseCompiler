using Fail = rcdtor.Fail;
using Flag = rcdtor.Flag;
using Made = (string? w, (string k, string name, Lst<string> A, string target, string f) c, long p, Lst<string> T);
using Out = rcdtor.Out;
using Parts = (Lst<string> head, string ret, Lst<string> par, Lst<string> decl, Lst<string> body);
using Region = rcdtor.Region;
using State = rcobj.State;
public static partial class rcobj {
    // The constructor of a class with a virtual base.  The front end gives it one more parameter behind the last (int: is this the constructor of the complete object) and puts in front of the other
    // bases (ConstructorPrologProcessor::InitializeVirtualBases, c1xx 1013e400):
    //     if (complete) { this->vbptr = vbtable; build the virtual base; state; done |= 1 }
    // with the clean-up `if (done & 1) { done &= ~1; destroy this + offset; }`.  None of it is written in the source: `struct T : A, virtual V`.
    public partial class Raise {
        /// <summary>places of the pointer to the table of virtual bases and of the virtual base, its destructor, the statements that build it</summary>
        (long vbptr, long at, string call, Lst<string> make)? vb;

        static readonly Rx VBPTR = re.compile(@"^\*\(s8\*\)(?:\(s8\)a0|\(\(s8\)a0 \+ (\d+)i64\)) = \(s8\)&?DAT_[0-9a-f]+;$"), CONST = re.compile(@"^(v\d+) = (?:\(\w+\))?-?\d+(?:u?i64)?;$"), DONE = re.compile(@"^(?:x\d+_)?FUN_e8[0-9a-f]{2}\(\);$");

        /// <summary>the body without the block of the virtual base, its state and the hidden parameter; unchanged when it is another form (option RCOBJ_vbase)</summary>
        Lst<string> virtuals(Lst<string> B) {
            long kv = next(range(S.Count).Where(i => S[i].kind == "vbase"), -1);
            if (kv < 0 || !rcdtor.on("vbase") || S.Count(s => s.kind == "vbase") != 1 || S[kv].to != -1 || S[kv].cell != 8 || par.Count < 2) return B;
            string f = NAME.findall(par[-1])[-1];
            long i = next(range(B.Count).Where(j => B[j].Strip() == $"if ({f} != 0) {{"), -1);
            if (i < 0) return B;
            long e = i + 1, depth = 1;
            for (; e < B.Count; e++) {
                string t = B[e].Strip();
                if (t.StartsWith("}")) depth--;
                if (depth == 0) break;
                if (t.EndsWith("{")) depth++;
            }
            if (e >= B.Count || B[e].Strip() != "}") return B;
            var C = B.Cut(i + 1, e).Select(x => x.Strip()).ToLst();
            if (C.Count < 3 || VBPTR.match(C[0]) is not { } p || !DONE.Is(C[-1]) || mark(new Nd(C[-2])) != kv) return B;
            var rest = B.Cut(e + 1); Lst<string> front = [], late = [];
            foreach (string x in B.Cut(null, i)) (CONST.Is(x.Strip()) ? late : front).Add(x);              // a constant the compiler moved in front of the test
            if (any(front, x => mark(new Nd(x.Strip())) is null && !PIN.Is(x.Strip()))) return B;
            foreach (string x in reversed(late)) {
                string v = CONST.match(x.Strip())!.g(1); long at = 0, d = 0; bool found = false;
                foreach (var (j, y) in enumerate(rest)) {
                    string t = y.Strip();
                    if (t.StartsWith("}")) d--;
                    if (d == 0 && !t.StartsWith("}")) at = j;
                    if (re.search($@"\b{v}\b", t) is not null) { found = true; break; }
                    if (t.EndsWith("{")) d++;
                }
                if (found) rest.Insert((int)at, x);
            }
            if (any(rest, x => re.search($@"\b{f}\b", x) is not null)) return B;
            vb = (p[1] is { } o ? int64(o) : 0, S[kv].add, S[kv].call!, C.Cut(1, -2));
            S[kv].kind = "none";
            Set<long> gone = [kv];
            foreach (var (k, s) in enumerate(S)) if (gone.Contains(s.to)) { s.to = -1; if (s.kind == "none" && k != kv && !tries.Has(k)) gone.Add(k); }        // a state without an action: the place of the same virtual base in a class around which this one lies
            par = par.Cut(null, -1);
            head = head.Where(h => h != "// result").ToLst();
            return (front + rest).Select(x => mark(new Nd(x.Strip())) is long k && gone.Contains(k) ? "FUN_e000();" : x).ToLst();
        }

        static readonly Rx OWN = re.compile(@"^struct rt_fn(?: : (\w+))? \{ (.*?)\brt_fn\((.*)\); \};$"), PART = re.compile(@"(\w+) (\w+)(?:\[(\d+)\])?;");
        /// <summary>the constructor without the virtual base, then its class with one</summary>
        Lst<Nd> virtualbase(Lst<Nd> L) {
            var (vbptr, at, call, make) = vb!.Value;
            string later = flat(L), g;
            Lst<Nd> own;
            var R = L.OfType<Region>().ToLst();
            if (!regs(L).Any()) {
                if (L.Count > 0 && L[-1].line && ENDS0.Is(L[-1].h)) L = L.Cut(null, -1);
                structs.Add(F("struct rt_fn { %srt_fn(%s); };", vbptr > 0 ? $"char b[{vbptr}]; " : "", ", ".Join(par.Cut(1))));
                sig = F("rt_fn::rt_fn(%s)", ", ".Join(par.Cut(1)));
                own = L.Select(me).ToLst();
            }
            else if (R.Count == 1 && S[R[0].k].kind == "ptr" && S[R[0].k].cell == 8 && CASTS.sub("", on(R[0].at) ? R[0].at! : "a0") == "a0") own = method(L);
            else throw new Fail("form vbase");
            if (OWN.match(structs[-1]) is not { } m || sig is null || !sig.StartsWith("rt_fn::rt_fn(")) throw new Fail("form vbase");
            Lst<string> bases = []; if (m[1] is { } b0) bases.Add(b0);
            structs.Pop();
            foreach (var q in PART.finditer(m.g(2))) {
                if (q[3] is { } z) {                                                                       // a stretch without a class of its own
                    n += 1; g = $"G{n}"; structs.Add(F("struct %s { char b[%s]; };", g, z)); bases.Add(g);
                    continue;
                }
                if (bases.Contains(q.g(1))) throw new Fail("the same base twice");
                bases.Add(q.g(1));
                sig = re.sub($@"\b{q[2]}\(", $"{q[1]}(", sig);
            }
            long pad = at - vbptr - 8;
            if (pad < 0) throw new Fail("place of a virtual base");
            n += 1; g = $"V{n}_D{call.Cut(2)}";
            var K = make.Select(x => re.sub(@"\(s8\)a0 \+ (\d+)i64", w => int64(w.g(1)) is var k && k == at ? "(s8)a92" : k > at ? $"(s8)a92 + {k - at}i64" : w.g(0), x)).ToLst();
            if (any(K, x => re.search(@"\ba0\b", x) is not null)) throw new Fail("a virtual base built from others");
            var (bp, ba, tx) = body(rcalt.parse(K), "a92", 0, later);
            structs.Add(F("struct %s { char b[8]; __forceinline %s(%s) { %s } ~%s(); };", g, g, ", ".Join(bp), tx, g));
            if (ba.Count > 0) sig = sig.Contains(") : ") ? sig.Replace(") : ", $") : {g}({", ".Join(ba)}), ") : sig + $" : {g}({", ".Join(ba)})";
            structs.Add(F("struct rt_fn : %s { %srt_fn(%s); };", ", ".Join(bases + new Lst<string> { "virtual " + g }), pad > 0 ? $"char q[{pad}]; " : "", m[3]));
            return own;
        }
    }
}
