using Ty = (Val c, long n);
using X = (string t, (Val c, long n) T, long p);

/// <summary>rcil2c, switches: the inverse of the routines that turn a written `switch` into the rows of the first list.
///
/// RdrGetTuples 10129be0 (front-end operation 0x3b) puts the value into a fresh compiler temporary, reads the body and lets SwGenSwitch 101655d0
/// put the dispatch between the two; the case labels stand in the body, the list of values is sorted (SwMakeCaseList 10048120).
/// SwJumpTable 101662b0 adds `x = x - smallest value` (cases shifted) and the bounds test `(unsigned)x > range` in front of a jump table.
/// SwLinearSearch 10164fd0 writes compares in ascending order when a subtract chain does not pay (SwMdDoCmpAsSub 10165bb0).
/// A printed `switch` goes through all of them again, so none of these rows may stay in the text.</summary>
public static partial class rcil2c {
    /// <summary>rules of the printer switched off by the environment (RC_PRINT=name,name): for `rcprint rt` and `rcfix rt`, which hand over no options</summary>
    static readonly Set<string> OFF = set(env("RC_PRINT", "").SplitBy(",").Where(x => x != ""));

    public partial class Printer {
        /// <summary>options of the reader; a rule of the printer is switched off with "0"</summary>
        public Obj opts = new();
        bool off(string k) => OFF.Has(k) || opts.Get(k) == "0";

        /// <summary>switch row -> row that computes its value, -> what the cases were shifted by; rows made by the dispatch</summary>
        Dict<long, rcil.Row> swval = new();
        Dict<long, Int> swoff = new();
        /// <summary>label -> `case v:` texts that stand there</summary>
        Dict<long, Lst<string>> swat = new();

        /// <summary>the value a statement `t = value` puts into the variable t, or None</summary>
        rcil.Row? sets(rcil.Row? r, long t) {
            if (r is null || r.op == 0x511 || on(r.keep)) return null;
            var d = S.tops(r).Item2;
            return d.Count == 1 && d[0].k == 2 && on(d[0].sym) && @base(d[0].sym!.Value) == t ? r : null;
        }
        /// <summary>the operation that computes the value of a row: the row itself or the one behind its expression temporary</summary>
        rcil.Row oper(rcil.Row r) {
            while (r.op == 0x510 && S.tops(r).Item1 is { Count: 1 } s && defrow(s[0]) is { } q) r = q;
            return r;
        }
        /// <summary>is the leaf the variable t itself?</summary>
        bool isvar(rcil.Leaf o, long t) => o.k == 2 && on(o.sym) && @base(o.sym!.Value) == t;

        /// <summary>rows of the dispatch in front of every switch row: bounds test, `x = x - smallest value`, `x = value`</summary>
        public void switches() {
            (swval, swoff, swat) = (new(), new(), new());
            if (off("swval")) return;
            var st = S.@out;
            var seen = new Dict<long, long>();                                        // variable -> number of places it is named at
            foreach (var r in F.rows)
                if ((r.fl & 1) != 0)
                    foreach (var o in r.src! + r.dst!)
                        if ((o.k is 2 or 3 ? o.sym : o.k is 5 or 6 ? o.msym : null) is long s && s != 0) seen[@base(s)] = seen.Get(@base(s), 0) + 1;
            foreach (var (i, (kind, _, r)) in enumerate(st)) {
                if (kind != "switch") continue;
                var o = S.tops(r).Item1[0];
                if (o.k != 2 || !on(o.sym) || syms.Get(@base(o.sym!.Value))?.kind != 3) continue;
                long t = @base(o.sym.Value), j = i - 1, n = 1; var gone = new Lst<long>(); Int add = 0;
                rcil.Row? row(long q, string k) => q >= 0 && st[q].Item1 == k ? st[q].Item3 : null;
                if (r.table == 0) {
                    if (row(j, "if") is { } b && r.@default is not null && target(b) == r.@default && (b.cc!.Value & 0x1f) == 4 &&
                        b.src!.FirstOrDefault(x => x.k != 4) is { } c && defrow(c) is { op: 0x53d } q && rty(q).c == 2 &&
                        S.tops(q).Item1 is { Count: 2 } s && isvar(s[0], t) && constval(s[1]) is Int last && r.cases is { Count: > 0 } C && C[-1].Item2 == last) {
                        gone.Add(b.i!.Value);
                        (j, n) = (j - 1, n + 1);
                    }
                    if (sets(row(j, "asg"), t) is { } a && oper(a) is { op: 0x52d } m && S.tops(m).Item1 is { Count: 2 } w && isvar(w[0], t) && constval(w[1]) is Int low) {
                        gone.Add(a.i!.Value);
                        (j, n, add) = (j - 1, n + 2, low);
                    }
                }
                swoff[r.i!.Value] = add;
                foreach (long g in gone) skip.Add(g);
                if (sets(row(j, "asg"), t) is { } v && seen[t] == n + 1) {
                    swval[r.i.Value] = v;
                    skip.Add(v.i!.Value);
                }
            }
        }

        /// <summary>the value of a switch as text. A constant there came out of a parameter the inliner has put in (the front end folds the others)</summary>
        string swhead(rcil.Leaf o, Dict<long, rcil.Leaf> by_p) {
            var x = leaf(o, by_p);
            if (moved!.Count == 0 || constval(defval(o) ?? o) is not Int c || !x.T.c.IsInt) return x.t;
            need.Add("kk");
            return $"kk<{tn(x.T)}, {c}>()";
        }

        /// <summary>results of vector intrinsics written into the statement that reads them.  `__m128` is a class: a function that gives one back
        /// writes it into a slot of its own, so every `_mm_..` call and every cast between the three classes has a variable with one definition and
        /// one reading, and a named variable gets it by a copy (`T = in(..); x = T`).  Printed as a variable the slot would get a second copy.
        /// Arguments are computed from the last to the first; the rows have to stand in that order directly in front of the reader</summary>
        void slots(Dict<long, Lst<long>> occ) {
            if (off("vecnest")) return;
            long slot(rcil.Row r) {
                if ((r.fl & 1) == 0 || r.dst!.Count != 1 || r.dst[0].k != 2 || !on(r.dst[0].sym)) return 0;
                var q = oper(r);
                if (!(q.op == 0x553 || q.op == 0x514 && S.tops(q).Item1 is { Count: 1 } w && VCAST.Has((w[0].cls, rty(q).c)))) return 0;
                long b = @base(r.dst[0].sym!.Value);
                var d = syms.Get(b);
                return d is not null && (d.kind == 4 && d.cls is 12 or 13 or 14 && !on(d.name) || d.kind == 3) && d.tsize == r.dst[0].size && occ[b].Count == 2 && occ[b][0] == r.i ? b : 0;
            }
            var st = S.@out;
            for (long u = 0; u < st.Count; u++) {
                if (st[u].Item1 == "label" || slot(st[u].Item3) != 0 && u + 1 < st.Count && slot(st[u + 1].Item3) != 0) continue;
                var run = new Lst<(long b, rcil.Row r)>();
                for (long j = u - 1; j >= 0 && st[j].Item1 != "label" && slot(st[j].Item3) is long b && b != 0; j--) run.Insert(0, (b, st[j].Item3));
                while (run.Count > 0) {
                    var M = run.ToDict(x => x.b, x => x.r); var seq = new Lst<long>();
                    void visit(rcil.Leaf o, Dict<long, rcil.Leaf> by_p) {
                        if (o.k == 1 && defrow(o) is { } q) walk(q);
                        else if (o.k == 2 && on(o.sym) && M.TryGet(@base(o.sym!.Value), out var d)) {
                            walk(d);
                            seq.Add(@base(o.sym.Value));
                        } else if (o.k is 5 or 6) foreach (long? p in new[] { o.@base, o.index }) if (on(p) && by_p.TryGet(p!.Value, out var y)) visit(y, by_p);
                    }
                    void walk(rcil.Row r) {
                        var (src, dst, by_p) = S.tops(r);
                        foreach (var o in r.op is 0x553 or 0x545 ? src.AsEnumerable().Reverse() : src) visit(o, by_p);
                        foreach (var o in dst) if (o.k == 6) visit(o, by_p);
                    }
                    walk(st[u].Item3);
                    if (seq == new Lst<long>(run.Select(x => x.b))) break;
                    run.RemoveAt(0);
                }
                foreach (var (_, r) in run) moved!.Add(r.i!.Value);
            }
        }

        /// <summary>item of a switch: ["switch", one-line text, targets, `switch (value)`, [case text, label] ..]</summary>
        Lst<Val> dispatch(rcil.Row r, Lst<rcil.Leaf> src, Dict<long, rcil.Leaf> by_p) {
            Int d = swoff.Get(r.i!.Value, 0);
            string v = swval.TryGet(r.i.Value, out var q) ? cast(expr(q), (src[0].cls, src[0].size)).t : swhead(src[0], by_p);
            var C = new Lst<Val>(); var to = new Lst<Val>();
            foreach (var (lo, hi, lb) in r.cases ?? []) {
                if (hi - lo > 300 || lb is null) throw new Unsupported("switch case");
                string w = " ".Join(range((long)(hi - lo) + 1).Select(k => $"case {lo + d + k}:"));
                C.Add(Val.Of(list(w, lb.Value)));
                to.Add(lb.Value);
            }
            if (r.@default is long e) {
                C.Add(Val.Of(list("default:", e)));
                to.Add(e);
            }
            return list("switch", "", Val.Of(to), $"switch ({v})", Val.Of(C));
        }
        /// <summary>a switch in one line: every case a jump.  SwNoDefault 10165830: a dispatch without a default was written `default: __assume(0)`</summary>
        string jumps(Lst<Val> x) {
            var C = sub(x[4]);
            string way = " ".Join(C.Select(c => $"{(string)c[0]} {@goto((long)c[1])}"));
            return $"{(string)x[3]} {{ {way}{(C.Any(c => c[0] == "default:") ? "" : " default: __assume(0);")} }}";
        }

        /// <summary>end of the body of a switch whose rows are L[lo:hi], p = the place of its last case label: the place its `break`s go to, that is
        /// where the jump in front of a later case label goes; without one the end of the block</summary>
        long bodyend(Lst<Lst<Val>> L, long lo, long hi, long p, Lst<long> own) {
            var to = new Counter<long>();
            foreach (long q in own)
                if (q > lo && L[q - 1][0] == "goto" && at.Get((long)L[q - 1][1], -1) is long e && p <= e && e <= hi && e > q) to[e] += 1;
            return to.Count > 0 ? to.MostCommon(1)[0].Item1 : hi;
        }

        /// <summary>a switch as it was written: the case labels stand in the body.  Labels outside of it (the place behind an enclosing block or
        /// loop) get a jump in front of the body; the body ends in front of the next case label of a switch around it.  A case that stands at
        /// the place of the default keeps a jump too: written there it would be the default's own label, which SwTidyCases 10165660 drops.
        /// -1: no case label stands in this block, the switch has no body; else the place behind the body</summary>
        long bodied(Lst<Lst<Val>> L, Lst<Val> x, long lo, long hi, Lst<Val> @out, Set<long> cont, Set<long> after) {
            if (off("swbody")) return -1;
            var C = sub(x[4]);
            foreach (long l in swat.Keys) if (at.Get(l, -1) is long q && lo <= q && q < hi) hi = q;
            bool inside(Val c) => at.Get((long)c[1], -1) is long p && lo <= p && p < hi;
            var own = new Lst<long>(C.Where(inside).Select(c => at[(long)c[1]]));
            if (own.Count == 0) return -1;
            long end = bodyend(L, lo, hi, max(own), own);
            @out.Add((string)x[3] + " {");
            long home = C.Where(c => c[0] == "default:").Select(c => at.Get((long)c[1], -1)).FirstOrDefault(-1);
            var behind = run(L, end);
            if (end == hi) behind.Update(after);
            bool none = home == end || C.Any(c => c[0] == "default:" && behind.Has((long)c[1]));   // no default: the label behind the switch
            // SwTidyCases 10165660 drops a case whose first instruction is a plain jump to where the default's own jump leads.  A case block that holds only such a jump in the
            // first list, apart from the default's block, began with something else in the source that left nothing behind (a call of an empty inline function, made empty by
            // the inliner after the reader): written `case k: nop_();`.  Option RCPR_casenop, "0" = off
            long lead(long lab) {                                                         // the place a block that holds nothing but a jump leads to, -1 for any other block
                long k = at.Get(lab, -1); if (k < 0) return -1;
                while (k < L.Count && L[k][0] == "lab") k += 1;
                return k < L.Count && L[k][0] == "goto" ? at.Get((long)L[k][1], -2) : -1;
            }
            long dlead = on_("casenop") && home >= 0 ? lead((long)C.First(c => c[0] == "default:")[1]) : -1;
            bool kept(Val c) => dlead >= 0 && c[0] != "default:" && at.Get((long)c[1], -1) != home && lead((long)c[1]) == dlead;
            var late = new Lst<Val>();
            foreach (var c in C) {
                long to = (long)c[1], p = at.Get(to, -1);
                if (none && c[0] == "default:") continue;
                if (c[0] != "default:" && p >= 0 && p == home) @out.Add($"{(string)c[0]} {@goto(to)}");
                else if (p == end) late.Add(c);
                else if (lo <= p && p < end) {
                    if (kept(c)) need.Add("nop_");
                    swat.SetDefault(to, () => []).Add(kept(c) ? (string)c[0] + " nop_()" : (string)c[0]);
                }
                else @out.Add($"{(string)c[0]} {jump(to, [], cont)}");
            }
            if (!C.Any(c => c[0] == "default:")) @out.Add("default: __assume(0);");
            block(L, lo, end, @out, behind, cont, behind);
            foreach (var c in late) @out.Add($"{(string)c[0]} ;");
            @out.Add("}");
            return end;
        }

        // ---- alignment
        static readonly Rx MTYPE = re.compile(@"\b(?:[suf]([1248])|(__m128[di]?)|B(\d+)(?:a(\d+))?|(P|PC))\b"), WHOLE = re.compile(@"^B\d+$"), NAMED = re.compile(@"^\w+$");
        /// <summary>the 32-bit field at an offset of a record, 0 when the list was not read from the compiler</summary>
        static long word(string? hex, int at) => on(hex) && hex!.Length >= 2 * at + 8 ? Bytes.FromHex(hex.Cut(2 * at, 2 * at + 8)).U32(0) : 0;
        /// <summary>log2 + 1, as the records keep an alignment</summary>
        static long lg(long n) { long k = 0; while (n > 0) { n >>= 1; k += 1; } return k; }
        /// <summary>alignment (log2 + 1) of a printed type: the largest one of its members</summary>
        static long natural(string ty) {
            long al = 1;
            foreach (var m in MTYPE.finditer(ty))
                al = max(al, m[1] is { } z ? lg(int64(z)) : m[2] is not null ? 5 : m[5] is not null ? 4 : m[4] is { } a ? lg(int64(a)) : int64(m[3]!) is var n && n % 8 == 0 ? 4 : n % 4 == 0 ? 3 : n % 2 == 0 ? 2 : 1);
            return al;
        }

        /// <summary>type of a block of n bytes with the alignment al (log2 + 1).  A block is copied by LoIsXmmMbMove 100464e0 / the block intrinsic
        /// (CgiGetBlockIntrinArgAlign 101536c0) in pieces of the known alignment of its two sides: `movaps` + `movdqa` at 16, 8-byte moves at 8, 4-byte
        /// moves at 4.  The front end takes that number from the type; an alignment on a typedef does not count, only one on the struct itself</summary>
        string block(long n, long al) {
            long z = n % 8 == 0 ? 8 : n % 4 == 0 ? 4 : n % 2 == 0 ? 2 : 1, a = al is >= 1 and <= 8 ? 1L << (int)(al - 1) : z, e = min(a, 8);
            if (n == 0 || a == z || n % a != 0) return tn((6, n));
            string nm = $"B{n}a{a}";
            tdecl[nm] = $"struct {(a > 8 ? $"__declspec(align({a})) " : "")}{nm} {{ {(e == 1 ? "char" : "s" + e)} q[{n / e}]; }};";
            return nm;
        }

        /// <summary>symal: an object with more alignment than its printed type gives gets it by a declspec (symbol +0x30).  Classes with a vector member that
        /// is never named, and parameters of functions put in line: ActualsToFormals 10060930 gives their symbols the alignment of the 8-byte
        /// parameter slot.  The frame layout and the choice of aligned moves read it</summary>
        string aligned(long b, string ty) {
            var d = syms.Get(b); long al = word(d?.hex, 0x30), n = d?.tsize ?? 0;
            if (off("symal") || al < 1 || al > 8) return ty;
            // +0xb & 0x10 = the alignment was written in the source (SymMakeUserVar 100a8210): then it is written here too, also when the type gives the same, because it keeps LoIsXmmMbMove 100464e0 from raising the object to 16 for a
            // copy between two whole objects.  Without it a declaration of the same size gets the alignment of the size table again (getsym 10123ee0, MdmSizeBasedAlignment 10197f60)
            bool own = d!.kind == 4 && (word(d.hex, 8) >> 28 & 1) != 0;
            if (!own && (al <= natural(ty) || d.kind is 3 or 4 && al == lg(bysize(n)) && !off("symsize"))) return ty;
            string a = $"__declspec(align({1L << (int)(al - 1)}))";
            if (!ty.Contains('{')) return a + " " + ty;
            if (n % (1L << (int)(al - 1)) != 0) return ty;
            long i = ty.IndexOf(' ');
            return ty.Cut(0, i) + " " + a + ty.Cut(i);
        }
        static readonly Rx DECLSPEC = re.compile(@"__declspec\(align\(\d+\)\) ");
        /// <summary>the declaration without the alignment: for parameters and results</summary>
        static string unaligned(string t) => t.StartsWith("__declspec(align(") ? DECLSPEC.sub("", t, 1) : t;

        /// <summary>alignment (log2 + 1) the compiler knows for a place in memory: +0x3c of an indirect operand, +0x30 of a named object</summary>
        long known(rcil.Leaf o) => o.k == 6 || on(F.low) && o.k == 2 && on(o.hex) ? word(o.hex, 0x3c) : o.k == 2 ? word(syms.Get(@base(o.sym!.Value))?.hex, 0x30) : 0;

        /// <summary>copy of a block: both sides are written with the type that has the alignment of the operands (None: the plain text is right)</summary>
        string? copied(rcil.Row r, rcil.Leaf d, string l, string v) {
            if (off("symal")) return null;
            var q = S.tops(oper(r)).Item1; string B = tn((6, d.size)), pre = $"*({B}*)";
            if (q.Count != 1 || q[0].cls != 6 || q[0].size != d.size || q[0].k is not (2 or 6)) return null;
            var K = new Lst<rcil.Leaf> { d, q[0] }.Where(o => o.k == 6 || on(F.low) && on(o.hex)).Select(known).ToLst();
            string T = block(d.size, K.Count > 0 ? max(K) : max(known(d), known(q[0])));
            if (T == B) return null;
            string? side(string t) => t.StartsWith(pre) ? $"*({T}*)" + t.Cut(pre.Length) : NAMED.match(t) is not null ? $"*({T}*)&{t}" : null;
            return side(l) is { } x && side(v) is { } y ? $"{x} = {y};" : null;
        }
    }
}
