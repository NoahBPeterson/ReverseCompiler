using static rcfn;
using static rcsem;
using V = rcsem.V;

public static partial class rcdec {
    public partial class Dec {
        /// <summary>the call of result x has no known integer / pointer / float return type</summary>
        // rcdec.py:1986
        public static bool _ret_unknown(V x) {
            var c = on(x.a) ? x.a[0] : null;
            var sig = c?.x.As<CallX>()?.sig;
            var rt = sig is not null ? sig.ret : new Tup("?");
            return !on(rt) || !(rt![0] == "i" || rt[0] == "p" || rt[0] == "f");
        }

        /// <summary>is the value of register loc at the end of block b written by `mov r32, r32`, `mov r32, imm` or
        /// `lea r32, [..]` (the last write on the way, through blocks with one predecessor)</summary>
        // rcdec.py:1993
        public bool _w32_def(long b, string loc) {
            var seen = new Set<long>();
            while (!seen.Has(b)) {
                seen.Add(b);
                if (!sem.writers.TryGet(b, out var wr) || !wr.TryGet(loc, out long k)) {
                    var blk = B.Get(b);
                    if (blk is null || blk.pred.Count != 1) return false;
                    b = blk.pred[0];
                    continue;
                }
                if (k >= fn.ins.Count) return false;
                var x = fn.ins[k];
                if (!on(x.ops) || x.ops[0].k != "r" || x.ops[0].w != 32) return false;
                if (x.mn == "mov" && x.ops.Count == 2 && x.ops[1].k is "r" or "i" && !(x.ops[1].k == "r" && x.ops[1].w != 32)) return true;
                return x.mn == "lea";
            }
            return false;
        }

        /// <summary>A second `test r, r` on a loaded value, where the first test has already settled the outcome, is in the
        /// game only when the source read the memory again into another variable and an interlocked operation or a
        /// call lies between the two tests (compiled probes t_reload / t_expr / t_field / t_call keep both tests;
        /// a copy of the variable, no write between, or a plain store between fold the second one). Read back as
        /// two tests of one variable the compiler folds the second. So the second test gets its own read of the
        /// same address at the head of its block.  site ("reread", ins of the second test): keep the one variable.</summary>
        // rcdec.py:2017
        public void _reread_tests() {
            _force_named = new();
            var B = fn.blocks.ToDict(b => b.idx, b => b);

            (V, V)? test_of(Block b) {
                if (b.term != "jcc") return null;
                var e = sem.eff[b.idx].FirstOrDefault(e => e.op == "jcc");
                var c = e?.a[0];
                if (c is null || c.op != "cond" || !(c.x == "e" || c.x == "ne")) return null;
                var f = c.a[0];
                if (f.op != "flags" || f.x != "test" || f.a.Count != 2 || !ReferenceEquals(f.a[0], f.a[1])) return null;
                return (c, f);
            }

            foreach (var b in fn.blocks) {
                if (test_of(b) is not var (c1, f1)) continue;
                var v = f1.a[0];
                if (v.op != "load" || v.t != "i" || v.w != 64 || v.a[0].op != "ea") continue;
                var b2 = B[c1.x == "e" ? b.succ[1] : b.succ[0]];         // where the value is not zero
                if (b2.pred.Count != 1 || b2.idx == b.idx) continue;
                if (test_of(b2) is not var (_, f2) || !ReferenceEquals(f2.a[0], v)) continue;
                if (!any(sem.eff[b2.idx], e => e.op is "ilock" or "call")) continue;
                (string, Val) key = ("reread", f2.ins);
                sites[key] = Fmt.F("second test of the value loaded at ins %s", v.ins);
                if (flip.Has(key)) continue;
                var a = v.a[0];
                var a2 = new V("ea", a.a, a.w, a.t, a.x, b2.start);
                var n = new V("load", [a2], v.w, v.t, v.x, b2.start);
                f2.a = [n, n];
                _force_named.Add(n.id);
                notes.Add(Fmt.F("second test at ins %s reads the memory again (the game keeps a test the first one settles)", f2.ins));
            }
        }

        // rcdec.py:2066
        public Tup? _param_type(Val loc) {
            long i;
            if (loc.IsTup) i = 4 + fdiv((long)loc[1] - 0x28, 8);
            else if (loc.As<string>() is string g && ARG_G.Contains(g)) i = ARG_G.Index(g);
            else if (loc.As<string>() is string x && ARG_X.Contains(x)) i = ARG_X.Index(x);
            else return null;
            return i < @params.Count ? @params[i][1].As<Tup>() : null;
        }

        /// <summary>a raw location value (phi operand, argument, return value) as a value of w bits</summary>
        // rcdec.py:2077
        public V fit(V v, long w) {
            if (v.op == "pw") v = v.a[0];
            if (v.op == "part") {
                V small = v.a[0], old = v.a[1];
                small = F(small);
                if (w <= small.w) return trunc(small, w);
                if (is_const(old, 0)) return zext(small, w);
                return small;                                   // the upper bits are not part of the value
            }
            if (v.t != "i") return v;
            if (v.w == w) return v;
            if (v.w > w) return trunc(v, w);
            if (v.op == "const") return @const(v.x, w, v.ins);
            if (v.w == 32) return zext(v, w, null, true);
            return v;
        }

        /// <summary>the first w bits of a float constant's bytes: x of the narrower constant</summary>
        static Tup low(V v, long w) => new(Val.Of(v.x[0].As<Bytes>()!.Cut(null, fdiv(w, 8))), v.x[1]);

        // rcdec.py:2101
        public V _fit_arg(V v, Lst<Val> a) {
            Val kind = a[1]; var pt = a[2].As<Tup>();
            if (kind == "x") {
                if (v.t == "v" && v.op == "fconst") {
                    long w = on(pt) && pt![0] == "f" ? (long)pt[1] : 32;
                    return new V("fconst", null, w, "f", low(v, w), v.ins);
                }
                if (v.t == "v" && v.op is "vlo" or "vss" or "vop" or "movd" or "vset1") return scalar_of(v, on(pt) && pt![0] == "f" && pt[1] == 64 ? "f64" : "f32");
                return v;
            }
            if (v.op == "part") {
                var v2 = fit(v, v.a[0].w);
                return v2;
            }
            if (on(pt) && pt![0] == "i" && v.t == "i") {
                if (v.w >= (long)pt[1]) return fit(v, (long)pt[1]);
                return v;
            }
            if (on(pt) && pt![0] == "p" && v.t == "i") return fit(v, 64);
            return v;
        }

        // rcdec.py:2121
        public V _fit_ret(V v) {
            var rt = ret_ty!;
            v = v.op != "part" ? F(v) : v;
            if (rt[0] == "f") {
                if (v.op == "fconst" && v.t == "v") return new V("fconst", null, (long)rt[1], "f", low(v, (long)rt[1]), v.ins);
                if (v.t == "v" && v.op is "vlo" or "vss" or "vop" or "movd" or "vset1") return scalar_of(v, rt[1] == 32 ? "f32" : "f64");
                return v;
            }
            if (rt[0] == "p") return fit(v, 64);
            if (on(rt[1])) return fit(v, (long)rt[1]);
            if (v.op == "part") return fit(v, v.a[0].w);
            return v;
        }

        static readonly Bytes ZERO16 = new(new byte[16]);

        // rcdec.py:2138
        public V F(V v) {
            if (_f.Get(v.id) is V done) return done;
            _f[v.id] = v;
            string op = v.op;
            var r = v;
            if (op == "phi") {
                v.a = list(v.a.Select(a => v.t == "i" ? _fiti(a.op != "part" ? F(a) : a, v) : _fitx(F(a), v)));
            } else if (op == "trunc") {
                var x = F(v.a[0]);
                if (x.t != "i") r = refuse("integer read of a float value", v.w, "i", v);
                else if (x.w == v.w) r = x;
                else if (x.w > v.w) r = trunc(x, v.w);
                else if (x.w == 32) r = zext(x, v.w, null, true);
                else r = x;
            } else if (op == "asf") {
                var x = F(v.a[0]);
                if (x.t == "f" && x.w == v.w) r = x;
                else if (x.op == "fconst") r = new V("fconst", null, v.w, "f", low(x, v.w), x.ins);
                else if (x.t == "v") r = vlow(x, (string)v.x);                      // a value used as a whole register and as its low float
                else r = refuse("xmm value read as float and as something else", v.w, "f", v);
            } else if (op == "part") {
                v.a = list(v.a.Cut(null, 1).Select(a => a.op != "part" ? F(a) : a)) + v.a.Cut(1);
            } else if (op == "pw") {
                r = refuse("partial register value read wider", v.w, "i", v);
            } else {
                v.a = list(v.a.Select(a => a.op != "part" ? F(a) : fit(a, a.a[0].w)));
                if (op is "vop" or "vint") {
                    string sig = op == "vop" ? (string)v.x[2] : "v";
                    var raw = list(v.a);
                    v.a = list(zip(v.a, sig).Select(q => q.b == 'v' ? vec(q.a) : q.a));
                    if (op == "vop" && v.x[0] == "_mm_shuffle_ps" && v.x[1] == 0 && ReferenceEquals(raw[0], raw[1])) {
                        // one float in all four elements. Measured with the compiler: _mm_set1_ps(x) is `movss d, x;
                        // shufps d, d, 0` for x in memory or in a register; _mm_set_ss(x) + shuffle of a register x
                        // is `movaps d, x; shufps d, d, 0`
                        var x0 = raw[0];
                        if (x0.op == "vlo" && x0.a[1].t == "f" && x0.a[1].w == 32) r = new V("vset1", [x0.a[1]], 128, "v", default, v.ins);
                        else if (x0.op == "vss" && x0.a[0].op is "load" or "ibits" && x0.a[0].w == 32) r = new V("vset1", [x0.a[0]], 128, "v", default, v.ins);
                    }
                } else if (op == "store" && v.t == "v") {
                    v.a[1] = vec(v.a[1]);
                } else if (op == "vlo") {
                    var c = vec(v.a[0]);
                    if (c.op is "vss" or "undef" || c.op == "fconst" && c.x[0].As<Bytes>() == ZERO16) r = new V("vss", [v.a[1]], 128, "v", v.x, v.ins);
                    else v.a[0] = c.op == "vlo" ? c.a[0] : c;
                } else if (op == "vlow") {
                    if (v.a[0].t == "f") r = v.a[0];
                }
                if (op == "zext") {
                    var x = v.a[0];
                    if (x.op == "zext" && v.x == "imp" && x.x != "imp") r = v;                                  // the 64-bit read of a movzx result stays one value
                    else r = x.w == v.w ? x : x.op is "const" or "zext" ? zext(x, v.w, v.ins, v.x == "imp") : v;
                } else if (op == "sext") {
                    var x = v.a[0];
                    r = x.w == v.w ? x : x.op is "const" or "sext" ? sext(x, v.w, v.ins) : v;
                }
            }
            _f[v.id] = r;
            return r;
        }

        // rcdec.py:2212
        public V _fitx(V a, V phi) {
            if (a.op == "fconst" && phi.t == "f" && (a.t != "f" || a.w != phi.w)) return new V("fconst", null, phi.w, "f", low(a, phi.w), a.ins);
            if (phi.t == "f" && a.t == "v") return scalar_of(a, phi.w == 32 ? "f32" : "f64");
            if (phi.t == "f" && a.t == "i" && !NOMINAL.Contains(a.op) && a.op != "part") {
                // the variable's memory was written through an integer pointer on this path (`mov [f], eax` on one
                // path, `movss [f], xmm` on the other, `movss xmm, [f]` after the join): the same cell as a read of
                // the integer in the block of the store
                var x = a.w > phi.w ? trunc(a, phi.w) : a;
                if (x.w != phi.w) return refuse("integer read as a wider float", phi.w, "f", a);
                return new V("ibits", [cell(x, null)], phi.w, "f", default, a.ins);
            }
            if (phi.t == "v" && a.t == "f") return vec(a);
            return a;
        }

        // rcdec.py:2229
        public V _fiti(V a, V phi) {
            if (a.t == "f" && !NOMINAL.Contains(a.op) && a.w == phi.w) return new V("fbits", [cell(a, null)], phi.w, "i", "mem", a.ins);      // the reverse of _fitx
            return fit(a, phi.w);
        }

        // ================================================================== analysis: uses, symbols, statements
        /// <summary>index of the block of instruction ins (blk_of.get)</summary>
        long? bof(long? ins) => ins is long i && blk_of.TryGet(i, out long b) ? b : null;
        /// <summary>is value vid bound to web r</summary>
        bool isbound(long vid, long r) => bound.TryGet(vid, out long w) && w == r;
        /// <summary>the instruction index of an effect or a value that has one</summary>
        static long at(V v) => v.ins!.Value;
        /// <summary>int(pos) of a statement position</summary>
        static long whole(Val pos) => pos.IsFloat ? int64((double)pos) : (long)pos;

        // rcdec.py:2235
        public bool nameable(V v) => !LEAF.Contains(v.op) && !(v.op is "flags" or "store" or "jcc" or "switch" or "retn" or "call" or "part" or "trunc" or "asf" or "vlow" or "repstr")
            && !(v.op == "zext" && v.x == "imp") && v.t != "fl" && !(v.op == "intrin" && v.w == 0);

        /// <summary>core values an expression node reads (flags are transparent: a condition reads the compared values)</summary>
        // rcdec.py:2240
        public Lst<V> ckids(V u) {
            var @out = new Lst<V>();
            foreach (var k in kids(u)) {
                if (k.op == "flags") @out.Extend(_flag_args(k).Select(core));
                else @out.Add(core(k));
            }
            return @out;
        }

        // rcdec.py:2250
        public Lst<V> _flag_args(V f) {
            if (f.x == "cmp" && f.a.Count == 3) return !_res_live(f) ? f.a.Cut(null, 2) : [f.a[2]];
            return f.a;
        }

        /// <summary>True when the result of the sub / dec that set these flags is used as a value too (then the test reads
        /// that value); decided once per flags node</summary>
        // rcdec.py:2255
        public bool _res_live(V f) {
            if (!_resl.TryGet(f.id, out bool r)) {
                r = false;
                var res = f.a[2];
                foreach (var u in _users.Get(res.id) ?? [])
                    if (!ReferenceEquals(u, f) && u.op != "flags") r = true;
                _resl[f.id] = r;
            }
            return r;
        }

        // rcdec.py:2268
        public void _analyze() {
            var fn = this.fn;
            var live = this.live;
            _resl = new();
            _users = new(() => []);
            foreach (var u in live.Values)
                foreach (var k in kids(u)) _users[k.id].Add(u);
            // a return block that only returns: its merged value is one `return x;` per path, not a variable
            retphi = new();
            if (opt["returns"] == "multi" && ret_ty is not null)
                foreach (var b in fn.blocks) {
                    if (!is_pure_ret(b)) continue;
                    var e = _retn(b)!;
                    var val = e.retn.val;
                    var c = val is not null ? core(val) : null;
                    if (c is not null && c.op == "phi" && c.x[0] == b.idx) {
                        var us = list((_users.Get(c.id) ?? []).Where(u => live.Has(u.id)));
                        if (all(us, u => ReferenceEquals(u, e) || u.op is "trunc" or "zext" or "asf" && all((_users.Get(u.id) ?? []).Where(w => live.Has(w.id)), w => ReferenceEquals(w, e))))
                            retphi[b.idx] = c;
                    }
                }
            var rp = retphi.Values.Select(p => p.id).ToSet();
            // webs: phis linked directly are one variable
            web = new();
            var webs = new Dict<long, Lst<V>>();
            foreach (var p in sorted(live.Values.Where(v => v.op == "phi" && !rp.Has(v.id)), v => (B[(long)v.x[0]].start, str(v.x[1])))) {
                long r = _webroot(p.id);
                webs.SetDefault(r, () => []).Add(p);
                web[p.id] = r;
            }
            this.webs = webs;
            foreach (var p in live.Values) {
                if (p.op == "phi" && p.t == "fl") throw new Unsupported("flags through a join");
                if (p.op is "tlsarr" or "tlsptr" or "tlsblk") throw new Unsupported("thread-local block used as a value");
            }
            _lcopy = _lost_copies();
            xrep = new();                    // ids of values written out at each use across blocks (site xrepeat)
            named = new();                   // ids of values that get their own local
            bound = new();                   // value id -> web root: the value's definition is an assignment to the web
            temp_phi = new();
            named.Update(_ghost_named());
            named.Update(_force_named);
            named.Update(live.Values.Where(v => v.op == "cell").Select(v => v.id));
            named.Update(_addneg_names());
            named.Update(_ringmask_names());
            _nulltest = _nulltest_vals();
            named.Update(_lcopy);
            _lpos = _early_loads();
            bool settled = false;
            for (long _it = 0; _it < 40 && !settled; _it++) {
                _build_items();
                if (!_validate()) settled = true;
            }
            if (!settled) throw new Unsupported("naming did not settle");
            foreach (long d in sw_fold)                               // evaluated ahead of the bound check in our text
                foreach (var it in items[d])
                    if (it.k != "asg" && _reads_memory(_root_value(it), 0)) throw new Unsupported("load between a switch bound check and its jump");
            _reorder();
            (ret_init, ret_init_blocks) = (null, null);
            if (xret is not null) _merge_init();
        }

        /// <summary>agent 5 (census 0x141d4ecc0): a joined variable (web) holds the value of its phi p only until the web is
        /// assigned again; a use of p in a block that every path reaches through another join q of the same web (q
        /// dominated by p's block) sees the new value in the printed text, while the bytes still read p's value (a copy
        /// the compiler kept, `mov rcx, rax` at the loop top). Printing the web there computes another program. Such
        /// uses read a copy of p made where p is defined (`t = v;` at the top of p's block). Site "lostcopy" (key = the
        /// first ins of p's block): no copy. -> ids of the copies (named)</summary>
        // rcdec.py:2333
        public Set<long> _lost_copies() {
            var @out = new Set<long>();
            var idom = _idoms();
            foreach (var (r, ps) in webs.Items) {
                if (ps.Count < 2) continue;
                foreach (var p in ps) {
                    long bp = (long)p.x[0];
                    var qs = list(ps.Where(q => !ReferenceEquals(q, p) && q.x[0] != bp && _dominates(idom, bp, (long)q.x[0])).Select(q => (long)q.x[0]));
                    if (!on(qs)) continue;

                    bool late(long blk) => blk != bp && any(qs, qb => _dominates(idom, qb, blk));
                    var hits = new Lst<(V, Lst<long>?)>();
                    foreach (var u in list(_users.Get(p.id) ?? [])) {
                        if (!live.Has(u.id) || any(hits, h => ReferenceEquals(h.Item1, u))) continue;
                        if (u.op == "phi") {
                            if (web.TryGet(u.id, out long wu) && wu == r) continue;
                            var js = list(enumerate(u.a).Where(q => ReferenceEquals(q.x, p) && late(B[(long)u.x[0]].pred[q.i])).Select(q => q.i));
                            if (on(js)) hits.Add((u, js));
                        } else {
                            var ub = bof(u.ins);
                            if (ub is not null && late(ub.Value) && any(u.a, a => ReferenceEquals(a, p))) hits.Add((u, null));
                        }
                    }
                    if (!on(hits)) continue;
                    (string, Val) key = ("lostcopy", B[bp].start);
                    sites[key] = Fmt.F("uses of a joined variable's old value behind a later join: a copy made at ins %d", B[bp].start);
                    if (flip.Has(key)) continue;
                    var c = new V("cell", [p], p.w, p.t, default, B[bp].start);
                    live[c.id] = c;
                    _users[p.id].Add(c);
                    foreach (var (u, js) in hits) {
                        if (js is null) u.a = list(u.a.Select(a => ReferenceEquals(a, p) ? c : a));
                        else foreach (long j in js) u.a[j] = c;
                        _users[c.id].Add(u);
                        if (!any(u.a, a => ReferenceEquals(a, p))) _users[p.id] = list(_users[p.id].Where(w => !ReferenceEquals(w, u)));
                    }
                    @out.Add(c.id);
                }
            }
            return @out;
        }

        /// <summary>agent 5 (census t41c / m41b, probes scratch a5/m1-m3.cpp): the compiler writes `v - C` (C > 0, integer)
        /// as `add r, -C` when v is a variable (a named local or a parameter) and as `sub r, C` when v is an
        /// expression temporary (pointer arithmetic and its own range tests are `sub` either way). So the computed
        /// operand of a two-address `add r, imm` with a negative immediate was held in a variable: it is named.
        /// Site "addneg" (key = ins of the add): the operand written inline.</summary>
        // rcdec.py:2389
        public Set<long> _addneg_names() {
            var @out = new Set<long>();
            foreach (var v in list(live.Values)) {
                if (v.op != "add" || v.ins is null || v.a.Count != 2 || core(v.a[1]).op != "const" || !(v.t is "i" or "p")) continue;
                var x = fn.ins[at(v)];
                if (x.mn != "add" || x.ops.Count != 2 || x.ops[0].k != "r" || x.ops[1].k != "i" || !(x.ops[0].w is 32 or 64)) continue;
                long w = x.ops[0].w;
                var iv = x.ops[1].val & Py.mask(w);
                if ((shr(iv, w - 1) & 1) == 0) continue;
                var u = core(v.a[0]);
                if (LEAF.Contains(u.op) || !live.Has(u.id) || !nameable(u) || _force_named.Has(u.id)) continue;
                (string, Val) key = ("addneg", v.ins);
                sites[key] = Fmt.F("add of a negative immediate at ins %d: its operand is a variable (or inline)", v.ins);
                if (!flip.Has(key)) @out.Add(u.id);
            }
            return @out;
        }

        /// <summary>agent 6 (form nulltest, probe a6/pr12.cpp): the compiler drops `if (p != 0)` when p is a variable it has
        /// already dereferenced (`v = a + 8; *(T *)v = 1; if (v != 0)` loses the test), and keeps it when the
        /// dereference wrote the address out (`*(T *)(a + 8) = 1`) or went through an inlined helper. So a
        /// `test r, r; je / jne` of a computed pointer that an earlier load or store used as its address means the
        /// source's dereferences did not go through the tested variable: those addresses are printed as the
        /// pointer's expression (rcemit.lval). -> value ids</summary>
        // rcdec.py:2415
        public Set<long> _nulltest_vals() {
            var tests = new Lst<(V, long?)>();
            foreach (var b in fn.blocks)
                foreach (var e in sem.eff[b.idx]) {
                    if (e.op != "jcc" || !on(e.a)) continue;
                    var c = e.a[0];
                    var f = on(c.a) ? c.a[0] : null;
                    if (!(c.x == "e" || c.x == "ne") || f is null || f.op != "flags" || f.x != "test" || f.a.Count != 2 || !ReferenceEquals(f.a[0], f.a[1])) continue;
                    var p = core(f.a[0]);
                    if (p.op is "add" or "ea" && p.w == 64 && p.t == "i" && live.Has(p.id)) tests.Add((p, f.ins));
                }
            if (!on(tests)) return new();
            var acc = new Dict<long, Lst<long>>(() => []);

            static V base_of(V a) {
                a = core(a);
                if (a.op == "ea" && on(a.x[0]) && on(a.a)) return core(a.a[0]);
                return a;
            }
            foreach (var b in fn.blocks)
                foreach (var e in sem.eff[b.idx])
                    if (e.op == "store" && on(e.a) && e.ins is not null) acc[base_of(e.a[0]).id].Add(at(e));
            foreach (var v in live.Values)
                if (v.op == "load" && on(v.a) && v.ins is not null) acc[base_of(v.a[0]).id].Add(at(v));
            var @out = new Set<long>();
            foreach (var (p, k) in tests) {
                if (k is null || !any(acc.Get(p.id) ?? [], i => i < k)) continue;
                (string, Val) key = ("nulltest", k);
                sites[key] = Fmt.F("null test at ins %d of a pointer dereferenced before: addresses written out, or the variable", k);
                site_pos[key] = [k, .. (acc.Get(p.id) ?? []).Where(i => i < k)];
                if (!flip.Has(key)) @out.Add(p.id);
            }
            return @out;
        }

        /// <summary>agent 6 (form ringmask, probes a6/pr1.cpp pr2.cpp pr9.cpp): `(x + C) &amp; M` with M = 2^k - 1 and
        /// (M + 1) / 2 &lt;= C &lt;= M is rewritten by the compiler as `(x - (M + 1 - C)) &amp; M` (`dec`, `sub`), through a
        /// named variable and an inlined helper alike; only a select of the variable hides the add from the mask:
        /// `t = x + C; (t &amp; M ? t : t) &amp; M` keeps `add r, C; and r, M`. So `add r32, C` followed by `and r32, M` in the
        /// bytes is that form: the add is named and the and is printed with the select (rcemit.ex).</summary>
        // rcdec.py:2462
        public Set<long> _ringmask_names() {
            var @out = new Set<long>();
            _ringmask = new();
            foreach (var v in list(live.Values)) {
                if (v.op != "and" || v.a.Count != 2 || core(v.a[1]).op != "const" || v.w != 32) continue;
                var m = (Int)core(v.a[1]).x & 0xffffffff;
                if (m < 3 || (m & (m + 1)) != 0) continue;
                var u = core(v.a[0]);
                if (u.op != "add" || u.a.Count != 2 || core(u.a[1]).op != "const" || u.ins is null || !live.Has(u.id) || !nameable(u)) continue;
                var c = (Int)core(u.a[1]).x & 0xffffffff;
                var x = fn.ins[at(u)];
                if (x.mn != "add" || x.ops.Count != 2 || x.ops[1].k != "i" || !((m + 1) / 2 <= c && c <= m)) continue;
                @out.Add(u.id);
                _ringmask.Add(v.id);
            }
            return @out;
        }

        /// <summary>instruction x reads register reg (explicit operands; the destination of a plain move / lea excluded)</summary>
        // rcdec.py:2491
        public static bool _rd(Ins x, string? reg) {
            foreach (var (j, o) in enumerate(x.ops)) {
                if (o.k == "m" && (reg == o.@base || reg == o.index)) return true;
                if (o.k == "r" && o.reg == reg && !(j == 0 && x.mn is "mov" or "lea" or "movzx" or "movsx" or "movsxd")) return true;
            }
            return false;
        }

        /// <summary>agent 5 (census t41c / m41b template A; probes scratch a5/h1.cpp S1, h2.cpp): registers are given in the
        /// statement order of the source, the scheduler moves instructions afterwards. A load through the parameter
        /// register P (its last read) followed by a load of a global into another volatile register R2 whose value
        /// later moves into P (`lea P, [R2+c]` / `mov P, R2`, no call between): had the source read the global after
        /// the dereference, P would have been free and the global would sit in P itself. So the global's load is the
        /// earlier statement. -> {value id of the global load: statement position}. Site "ldorder" (key = ins of
        /// the global load): the byte order.</summary>
        // rcdec.py:2500
        public Dict<long, double> _early_loads() {
            var @out = new Dict<long, double>();
            var ins = fn.ins;
            var loads = dict(live.Values.Where(v => v.op == "load" && v.ins is not null).Select(v => (at(v), v)));
            foreach (var b in fn.blocks)
                foreach (long k1 in range(b.start, b.end - 1)) {
                    long k2 = k1 + 1;
                    Ins x1 = ins[k1], x2 = ins[k2];
                    if (x1.mn != "mov" || x2.mn != "mov" || x1.ops.Count != 2 || x2.ops.Count != 2) continue;
                    if (x1.ops[0].k != "r" || x1.ops[1].k != "m" || x2.ops[0].k != "r" || x2.ops[1].k != "m") continue;
                    var p = x1.ops[1].@base;
                    if (p is null || p is "rsp" or "rip" or "rbp" || x1.ops[1].index is not null) continue;
                    var r2 = x2.ops[0].reg;
                    if (!(x2.ops[1].@base is null or "rip") || x2.ops[1].index is not null || r2 == p || r2 == x1.ops[0].reg || !_VOLATILE.Contains(r2!) || x2.ops[0].w != 64 || !loads.Has(k2)) continue;
                    bool ok = false;
                    foreach (long k in range(k2 + 1, ins.Count)) {
                        var x = ins[k];
                        if (x.mn.StartsWith("call", "ret", "jmp") && k != k2)
                            if (!x.mn.StartsWith("jmp") || on(x.ops) && x.ops[0].k != "i") break;
                        var w0 = on(x.ops) ? x.ops[0] : null;
                        if (w0 is not null && w0.k == "r" && w0.reg == p && x.mn is "mov" or "lea") {
                            ok = _rd(x, r2) && !_rd(x, p);
                            break;
                        }
                        if (_rd(x, p) || w0 is not null && w0.k == "r" && (w0.reg == p || w0.reg == r2)) break;
                    }
                    if (!ok) continue;
                    (string, Val) key = ("ldorder", k2);
                    sites[key] = Fmt.F("global load at ins %d after a load through %s: earlier statement (or byte order)", k2, p);
                    if (!flip.Has(key)) @out[loads[k2].id] = k1 - 0.5;
                }
            return @out;
        }

        /// <summary>returns=merged: `T r = c0; ... return r;`. The return paths that only set the result to one constant
        /// (a block whose one statement is `r = c0;` and that goes on to the exit) lose that statement; r is set to
        /// c0 once at the top instead, and the emptied blocks drop out of the structure (rcflow._exit_thru), so the
        /// early exits nest as `if` bodies. c0 is the constant most such paths leave. Only when no other write of r
        /// can reach one of those blocks (r still holds c0 there)</summary>
        // rcdec.py:2547
        public void _merge_init() {
            var X = B[xret!.Value];
            var e = _retn(X);
            var val = e?.retn.val;
            var p = val is not null ? core(val) : null;
            if (p is null || p.op != "phi" || p.x[0] != X.idx) return;
            if (!web.TryGet(p.id, out long r)) return;
            var cands = new Dict<(string, long, Val), Lst<long>>();
            foreach (long q in X.pred) {
                var its = items.Get(q);
                if (!on(its) || its!.Count != 1) continue;
                var it = its[0];
                var c = it.k == "asg" ? core(it.v!) : null;
                if (c is null || it.web != r || !ReferenceEquals(it.phi, p) || c.op != "const" || q == fn.blocks[0].idx) continue;
                cands.SetDefault((c.t, c.w, c.x), () => []).Add(q);
            }
            if (!on(cands)) return;
            var key = max(cands, k => cands[k].Count);       // ties: the first in layout order
            var chosen = cands[key].ToSet();
            var writers = new Set<long>();
            foreach (var (bi, its) in items.Items)
                foreach (var it in its) {
                    if (it.k == "asg" && it.web == r && !chosen.Has(bi)) writers.Add(bi);
                    else if (it.k == "def" && isbound(it.v!.id, r)) writers.Add(bi);
                    else if (it.k == "eff" && it.lhs is not null && isbound(it.lhs.id, r)) writers.Add(bi);
                }
            var seen = new Set<long>(); var work = list(writers);
            while (on(work)) {                                          // does another write of r reach a chosen block?
                long bi = work.Pop();
                foreach (long s in B[bi].succ) {
                    if (chosen.Has(s)) return;
                    if (!seen.Has(s)) {
                        seen.Add(s);
                        work.Add(s);
                    }
                }
            }
            ret_init = items[min(chosen, q => B[q].start)][0];
            ret_init_blocks = chosen.ToDict(q => q, q => items[q]);   // rcflow.text restores them when one of the
            foreach (long q in chosen)                                // emptied blocks cannot leave the structure
                items[q] = [];
        }

        // rcdec.py:2599
        public bool _reads_memory(V? v, long depth) {
            if (v is null || depth > 40) return v is not null;
            if (v.op is "load" or "call" or "ret" or "ilock" or "store") return true;
            return any(kids(v).Where(k => !named.Has(k.id)), k => _reads_memory(k, depth + 1));
        }

        // ---- ghost locals: a named local that no instruction references still takes a parameter home slot
        /// <summary>number of home slots that the game leaves unused although it uses space that comes later in the
        /// compiler's allocation order: a local that no instruction references sits there.
        /// Measured with the oracle (rc_plan, Rules): locals go to the home slots beyond the declared parameters
        /// first, then to the frame; a local that is stored before its address escapes may be overlaid on the home
        /// of a declared parameter that is large enough (StackPack::ColorStackElements); MdmCalculateFrameInfo /
        /// SavePushCallees then give the free home slots to the register saves in ascending order.</summary>
        // rcdec.py:2607
        public long _ghost_slots() {
            var sem = this.sem;
            var used = new Set<long>();
            var spans = list(sem.acc.Select(a => (a.Item1, a.Item1 + max(a.Item2, 1)))) + list(sem.objs.Select(o => ((long)o[0], (long)o[1])));
            spans.Extend((list(sem.saves) + list(sem.homes)).Select(off => (off, off + 8)));
            foreach (var (lo, hi) in spans)
                foreach (long s in range(4))
                    if (lo < 16 + 8 * s && hi > 8 + 8 * s) used.Add(s);
            var save_slots = sem.saves.Where(off => 8 <= off && off < 40).Select(off => fdiv(off - 8, 8)).ToSet();
            var psize = new Lst<long>();
            foreach (var q in @params.Cut(null, 4)) {
                var ty = q[1].As<Tup>();
                bool wide = ty is null || ty[0] == "p" || ty[0] == "?" || ty.Count > 1 && ty[1] == 64;
                psize.Add(wide ? 8 : 4);
            }
            Lst<long> frame_any = [], frame_def = [];          // sizes of small locals in the frame / outside the parameter homes
            foreach (var o in sem.objs) {
                long o0 = (long)o[0], o1 = (long)o[1];
                if (o1 - o0 > 8 || o0 >= 8 && fdiv(o0 - 8, 8) < psize.Count) continue;
                if (o1 <= 0) frame_any.Add(o1 - o0);
                var first = list(sem.acc.Where(a => o0 <= a.Item1 && a.Item1 < o1));
                if (on(first) && min(first, a => a.Item4).Item3 == "w") frame_def.Add(o1 - o0);
            }
            long n = 0;
            foreach (long s in range(4)) {
                if (used.Has(s)) continue;
                if (any(save_slots, j => j > s)) n += 1;
                else if (s >= psize.Count && on(frame_any)) n += 1;
                else if (s < psize.Count && any(frame_def, sz => sz <= psize[s])) n += 1;
            }
            return n;
        }

        /// <summary>ids of the flag-only interlocked increments / decrements whose result the source kept in a named local:
        /// `long c = _InterlockedDecrement(p); if (c == 0)`. The code is the same `lock dec; jne` as for the direct
        /// test, but the local keeps a stack home (see _ghost_slots). Site dimension "ilockname".</summary>
        // rcdec.py:2648
        public Set<long> _ghost_named() {
            var cand = new Lst<V>();
            foreach (var b in fn.blocks)
                foreach (var e in sem.eff[b.idx])
                    if (e.op == "ilock" && (e.x == "dec" || e.x == "inc") && live.Has(e.id)) {
                        var us = list((_users.Get(e.id) ?? []).Where(u => live.Has(u.id)));
                        if (on(us) && all(us, u => u.op == "flags")) cand.Add(e);
                    }
            if (!on(cand)) return new();
            long n = opt["ilockname"] == "never" ? 0 : _ghost_slots();
            if (on(n)) notes.Add(Fmt.F("%d unreferenced parameter home slot(s): named interlocked result", n));
            var @out = new Set<long>();
            foreach (var (i, e) in enumerate(cand)) {
                (string, Val) key = ("ilockname", e.ins);
                sites[key] = Fmt.F("result of the interlocked %s at ins %d: named local or direct test", e.x, e.ins);
                bool on = i < n;
                if (flip.Has(key)) on = !on;
                if (on) @out.Add(e.id);
            }
            return @out;
        }

        // rcdec.py:2675
        public (long, long)? find_writer(long b, Val loc, Set<long>? seen = null) {
            seen = on(seen) ? seen! : new();
            while (!seen.Has(b)) {
                seen.Add(b);
                long? w = sem.writers[b].TryGet(loc, out long k) ? k : null;
                if (w is null && (loc == "rax" || loc == "xmm0")) {
                    // a call writes its result register: the table drops rax / xmm0 at every call (clobbered), so
                    // without this the search ran past the call to an older write further up (2026-12-22: the value
                    // `x = f();` of a single-exit function was assigned above the call)
                    var cs = list(sem.eff[b].Where(e => e.op == "call" && !e.call.tail).Select(at));
                    if (on(cs)) w = max(cs);
                }
                if (w is not null) return (b, w.Value);
                var blk = B[b];
                if (b == fn.blocks[0].idx || blk.pred.Count != 1) return null;
                b = blk.pred[0];
            }
            return null;
        }

        /// <summary>use sites of core values: value id -> [(user node, block idx, position)]</summary>
        // rcdec.py:2695
        public Dict<long, Lst<(V, long?, Val)>> _uses() {
            var uses = new Dict<long, Lst<(V, long?, Val)>>(() => []);
            foreach (var u in live.Values) {
                if (u.op is "trunc" or "asf" or "flags" or "part" || u.op == "zext" && u.x == "imp") continue;
                if (u.op == "phi") continue;                                   // phi operands are assignment statements (below)
                var blk = bof(u.ins);
                foreach (var k in ckids(u)) uses[k.id].Add((u, blk, u.ins));
            }
            return uses;
        }

        /// <summary>an assignment of a phi operand before it becomes a statement: block, position, web, operand, phi, predecessor, writer located</summary>
        public sealed record Asg(long bw, Val pos, long r, V o, V p, long pj, bool loc);

        // rcdec.py:2708
        public void _build_items() {
            var fn = this.fn;
            var uses = _uses();
            // assignments of phi operands
            var asg = new Dict<long, Lst<(Val, long, V, V, long)>>(() => []);
            bound = new();
            var raw = new Lst<Asg>();                                           // (block, pos, web, operand, phi, pred, writer located)
            foreach (var (r, ps) in webs.Items)
                foreach (var p in ps) {
                    var blk = B[(long)p.x[0]];
                    foreach (var (j, o) in enumerate(p.a)) {
                        if (o.op == "phi" && web.TryGet(o.id, out long wo) && wo == r && !temp_phi.Has(o.id)) continue;
                        if (o.op == "undef") continue;
                        long pj = blk.pred[j];
                        var wr = find_writer(pj, p.x[1]);
                        var c = core(o);
                        if (isbound(c.id, r)) continue;
                        var (bw, iw) = wr is var (b0, i0) ? (b0, i0) : (pj, (long?)null);
                        if (ReferenceEquals(c, o) && nameable(c) && c.ins is not null && c.ins == iw && !bound.Has(c.id)) {
                            bound[c.id] = r;
                            continue;
                        }
                        Val pos = iw is not null ? iw : B[bw].end - 0.5;
                        raw.Add(new(bw, pos, r, o, p, pj, iw is not null));
                    }
                }
            // one constant reaching a variable over several edges is assigned once: the game has one instruction for
            // it (`xor ebx, ebx` at the top), not one per path into the join. The edges whose writer was not found
            // (the path runs through a join) carry the very same value node: where the located assignment dominates
            // them the variable still holds it (a write in between would have made another node)
            var located = new Dict<(long, long?, Val), (long, Val)>();

            static (long, long?, Val)? ckey(long r, V c) => c.op == "const" && c.ins is not null ? (r, c.ins, c.x) : null;       // one constant of one instruction, whatever node carries it
            foreach (var (bw, pos, r, o, p, pj, loc) in raw)
                if (loc && ckey(r, core(o)) is not null) located.SetDefault(ckey(r, core(o))!.Value, (bw, pos));
            var idom = _idoms();

            bool dominated(long a, long b) {
                long n = 0;
                while (b != a && idom.Get(b, b) != b && n < 10000) {
                    b = idom[b];
                    n += 1;
                }
                return b == a;
            }
            var once = new Set<((long, long?, Val)?, Val)>();
            raw = _asg_top(raw, idom);
            foreach (var (bw, pos0, r, o, p, pj, loc) in raw) {
                var pos = pos0;
                var c = core(o);
                var ck = ckey(r, c);
                if (ck is not null && located.TryGet(ck.Value, out var at)) {
                    (string, Val) key = ("asgonce", whole(at.Item2));
                    sites[key] = Fmt.F("constant %s reaching variable over several edges at ins %d: one assignment", c.x, whole(at.Item2));
                    if (ASG_ONCE != flip.Has(key)) {
                        if (loc) {
                            if (once.Has((ck, pos))) continue;
                            once.Add((ck, pos));
                        } else if (dominated(at.Item1, pj)) {
                            continue;
                        }
                    }
                }
                if (c.op == "const" && loc && pos < B[bw].end - 1) {
                    // site "asglate" (agent 4, census 0x141dbcc70): a constant the compiler scheduled early is the
                    // block's last statement in the source (`u = n++; i = 0;`)
                    (string, Val) key = ("asglate", whole(pos));
                    sites[key] = Fmt.F("constant assignment at ins %d: where it stands, or at the end of its block", whole(pos));
                    if (flip.Has(key)) pos = B[bw].end - 0.5;
                }
                asg[bw].Add((pos, r, o, p, pj));
                uses[c.id].Add((p, bw, pos));
            }
            foreach (var (bi, p) in retphi.Items) {                   // a returned value is used at the end of its path
                var blk = B[bi];
                foreach (var (j, o) in enumerate(p.a))
                    if (o.op != "undef") uses[core(o).id].Add((_retn(blk)!, blk.pred[j], B[blk.pred[j]].end - 0.25));
            }
            this.uses = uses;
            // named values
            foreach (var (vid, us) in uses.Items) {
                var v = live.Get(vid);
                if (v is null || !nameable(v) || bound.Has(vid)) continue;
                if (named.Has(vid)) continue;
                var vb = bof(v.ins);
                if (us.Count >= 2 || any(us, q => q.Item2 != vb)) {
                    if (us.Count >= 2 && _repeatable(v, us)) continue;
                    if (any(us, q => q.Item2 != vb) && (us.Count >= 2 || _reads_memory(v, 0)) && _xrepeat(v, us)) continue;
                    named.Add(vid);
                }
            }
            // values that continue the variable they are computed from (`x = x & m`), in instruction order
            var phi_ops = webs.Values.SelectMany(ps => ps).SelectMany(p => p.a).Select(o => core(o).id).ToSet();
            foreach (long vid in sorted(named.Where(i => live.Has(i)), i => (live[i].ins ?? 0, i))) {
                var r = _inplace_web(live[vid], uses, phi_ops);
                if (r is not null) {
                    named.Discard(vid);
                    bound[vid] = r.Value;
                }
            }
            // statement items per block
            var items = new Dict<long, Lst<Item>>();
            var order = new Dict<string, long>([("def", 0), ("eff", 1), ("asg", 2)]);
            foreach (var b in fn.blocks) {
                var its = new Lst<Item>();
                var seen_def = new Set<long>();
                foreach (var e in sem.eff[b.idx]) {
                    if (e.op is "jcc" or "retn" or "switch") continue;
                    its.Add(new Item { pos = e.ins, k = "eff", e = e });
                }
                foreach (long vid in list(named) + list(bound)) {
                    var v = live.Get(vid);
                    if (v is null || bof(v.ins) != b.idx || seen_def.Has(vid)) continue;
                    seen_def.Add(vid);
                    if (v.op == "ret") {
                        foreach (var it in its)
                            if (it.k == "eff" && ReferenceEquals(it.e, v.a[0])) it.lhs = v;
                        continue;
                    }
                    if (v.op is "ilock" or "intrin") {
                        foreach (var it in its)
                            if (it.k == "eff" && ReferenceEquals(it.e, v)) it.lhs = v;
                        continue;
                    }
                    its.Add(new Item { pos = _lpos.TryGet(v.id, out double lp) ? lp : v.ins, k = "def", v = v });
                }
                foreach (var (pos, r, o, p, pj) in asg.Get(b.idx) ?? []) its.Add(new Item { pos = pos, k = "asg", web = r, v = o, phi = p });
                its.Sort(it => (it.pos, order[it.k], it.k == "def" ? _def_rank(it.v!) : 0, it.k == "def" ? it.v!.id : 0));
                items[b.idx] = its;
            }
            this.items = items;
        }

        /// <summary>site "asgtop" (agent 4, census 0x141dbcc70): a constant that reaches a variable's single join over
        /// one or more edges is the variable's default, assigned once ahead of the branches (in the nearest block
        /// that dominates every assignment of the variable) instead of on each path that keeps it; the paths that
        /// set another value overwrite it. Offered where no other assignment can reach a default edge; one site per
        /// dominating block (all defaults assigned there flip together). -> raw with the flipped defaults moved</summary>
        // rcdec.py:2848
        public Lst<Asg> _asg_top(Lst<Asg> raw, Dict<long, long> idom) {
            var B = this.B;
            var byweb = new Dict<long, Lst<Asg>>(() => []);
            foreach (var t in raw) byweb[t.r].Add(t);
            var moved = new Lst<Asg>();
            var drop = new Set<Id>();
            foreach (var (r, ents) in byweb.Items) {
                var ps = webs.Get(r) ?? [];
                if (ps.Count != 1) continue;
                long J = (long)ps[0].x[0];
                if (any(B[J].pred, q => _dominates(idom, J, q))) continue;                                   // a loop header
                var consts = new Dict<Val, Lst<Asg>>(() => []);
                foreach (var t in ents) {
                    var c = core(t.o);
                    if (c.op == "const") consts[c.x].Add(t);
                }
                if (!on(consts) || consts.Count == ents.Count && consts.Count == 1) continue;
                var blocks = ents.Select(t => t.bw).ToSet();
                long? D = null;
                foreach (long bk in blocks) D = D is null ? bk : _common_dom(idom, D.Value, bk);
                if (D is not long d || d == J) continue;
                foreach (var (cx, cents) in sorted(consts.Items, kv => (-kv.v.Count, str(kv.k)))) {
                    var others = list(ents.Where(t => !cents.Contains(t)));
                    // blocks from which a default edge is reached without passing the join
                    var reach = new Set<long>(); var stack = list(cents.Select(t => t.pj));
                    while (on(stack)) {
                        long q = stack.Pop();
                        if (reach.Has(q) || q == J) continue;
                        reach.Add(q);
                        stack.Extend(B[q].pred.Where(x => B.Has(x)));
                    }
                    if (any(others, t => reach.Has(t.bw) || t.bw == d)) continue;
                    if (!all(cents, t => _dominates(idom, d, t.bw))) continue;
                    (string, Val) key = ("asgtop", B[d].end - 1);
                    sites[key] = Fmt.F("default %s of a variable assigned once in block at ins %d", cx, B[d].end - 1);
                    site_pos[key] = [B[d].end - 1, .. cents.Select(t => whole(t.pos))];
                    if (flip.Has(key)) {
                        drop.Update(cents.Select(t => new Id(t)));
                        var t0 = cents[0];
                        moved.Add(new(d, B[d].end - 0.5, r, t0.o, t0.p, t0.pj, false));
                    }
                    break;                                      // one default per variable
                }
            }
            if (!on(drop)) return raw;
            return list(raw.Where(t => !drop.Has(new Id(t)))) + moved;
        }

        /// <summary>site "callinline" (agent 4, census 0x141fc1080): the call src whose result a statement reads is crossed
        /// only by other calls folded into the same statement, and the compiler evaluates the statement's calls in
        /// the bytes' order: binary operators left operand first unless the right holds more calls, call arguments
        /// last first, a store's value before its address (compiled probes 2026-12-22). Then the result can stay in
        /// the expression instead of a named local.</summary>
        // rcdec.py:2906
        public bool _call_order_ok(V root, V src, double pos, Lst<V> clob, long b) {
            var cross = list(clob.Where(c => at(src) < at(c) && at(c) < pos && !ReferenceEquals(c, src)));
            if (!on(cross) || any(cross, c => c.op != "call") || _reads_between(b, at(src), pos, root)) return false;
            var seq = new Lst<long>();
            _eval_calls(root, root, seq, 0);
            if (!seq.Contains(at(src))) return false;
            long k = seq.Index(at(src));
            return all(cross, c => seq.Contains(at(c)) && seq.Index(at(c)) > k);
        }

        /// <summary>site "callinline" (one per function): a call result that later calls of its statement cross and that no
        /// enclosing value computed ahead of them can carry stays in the expression when the compiler's evaluation
        /// order keeps the bytes' call order (flipped), against a named local (canonical). A result inside a value
        /// named in this pass waits for the next pass (it is checked in that value's own statement then).</summary>
        // rcdec.py:2922
        public bool _keep_call(V root, V src, double pos, Lst<V> clob, long b, Lst<V>? path = null) {
            (string, Val) key = ("callinline", 0);
            if (flip.Has(key) && any(path ?? [], p => named.Has(p.id) || bound.Has(p.id))) return true;
            if (!_call_order_ok(root, src, pos, clob, b)) return false;
            sites[key] = "call results left in their statements where the evaluation order keeps the call order";
            site_pos.SetDefault(key, () => []).Add(at(src));
            return flip.Has(key);
        }

        // rcdec.py:2936
        public long _ncalls(V v, V root, long depth) {
            if (depth > 30 || !ReferenceEquals(v, root) && (LEAF.Contains(v.op) || named.Has(v.id) || bound.Has(v.id))) return 0;
            long n = v.op == "ret" ? 1 : 0;
            return n + sum(ckids(v), k => _ncalls(k, root, depth + 1));
        }

        /// <summary>instruction indexes of the calls folded into root, in the compiler's evaluation order</summary>
        // rcdec.py:2942
        public void _eval_calls(V v, V root, Lst<long> @out, long depth) {
            if (depth > 30 || !ReferenceEquals(v, root) && (LEAF.Contains(v.op) || named.Has(v.id) || bound.Has(v.id))) return;
            if (v.op is "ret" or "call") {
                var c = v.op == "ret" ? v.a[0] : v;
                if (c.op != "call") return;
                foreach (var a in reversed(c.call.args ?? [])) _eval_calls(core(a[0].As<V>()!), root, @out, depth + 1);
                @out.Add(at(c));
                return;
            }
            var kids = ckids(v);
            if (v.op == "store" && kids.Count == 2) {
                kids = [kids[1], kids[0]];
            } else if (kids.Count == 2) {
                V a = kids[0], c = kids[1];
                if (v.op is "add" or "mul" or "and" or "or" or "xor" && (opt["commute"] == "swap") != flip.Has(("commute", v.ins))) (a, c) = (c, a);
                kids = _ncalls(a, root, depth + 1) >= _ncalls(c, root, depth + 1) ? [a, c] : [c, a];
            }
            foreach (var k in kids) _eval_calls(k, root, @out, depth + 1);
        }

        /// <summary>block a dominates block b</summary>
        // rcdec.py:2967
        public static bool _dominates(Dict<long, long> idom, long a, long b) {
            long n = 0;
            while (b != a && idom.Get(b, b) != b && n < 10000) {
                b = idom[b];
                n += 1;
            }
            return b == a;
        }

        // rcdec.py:2976
        public static long? _common_dom(Dict<long, long> idom, long a, long b) {
            var seen = new Set<long>();
            long x = a, n = 0;
            while (n < 10000) {
                seen.Add(x);
                if (idom.Get(x, x) == x) break;
                x = idom[x];
                n += 1;
            }
            (x, n) = (b, 0);
            while (!seen.Has(x) && n < 10000) {
                if (idom.Get(x, x) == x) return seen.Has(x) ? x : null;
                x = idom[x];
                n += 1;
            }
            return seen.Has(x) ? x : null;
        }

        /// <summary>order among the values named at one instruction: a value computed from another of them comes behind
        /// it (a narrow load and its extension share the instruction; the set they are collected from has no order,
        /// so the extension could be printed ahead of the load it reads)</summary>
        // rcdec.py:2993
        public long _def_rank(V v, long depth = 0) {
            if (depth > 8) return 0;
            long best = 0; var stack = list(v.a); var seen = new Set<long>();
            while (on(stack)) {
                var k = stack.Pop();
                if (seen.Has(k.id) || k.op == "phi" || k.ins != v.ins) continue;
                seen.Add(k.id);
                if (named.Has(k.id) || bound.Has(k.id)) best = max(best, 1 + _def_rank(k, depth + 1));
                else stack.Extend(k.a);
            }
            return best;
        }

        /// <summary>v is computed by a two-address instruction in the register of a variable with several assignments
        /// (a phi web), and that is the only read of the variable's value: the source updated the variable in place
        /// (`cur &amp;= 0x7fffffff`). A new variable for the result is another lifetime for the register allocator: on
        /// the spin-lock loop (compiled probes t_T / t_R / t_R2) the new variable gave other registers and merged
        /// two call tails, the in-place form gave the game's instructions.
        /// -> the web root, or None.  site ("inplace", ins): the flip keeps the new variable.</summary>
        // rcdec.py:3014
        public long? _inplace_web(V v, Dict<long, Lst<(V, long?, Val)>> uses, Set<long> phi_ops) {
            if (v.ins is null || !on(v.a) || v.op is "phi" or "load" or "ret" or "ilock" or "intrin" or "select" or "cond" or "cell") return null;
            var x = fn.ins[at(v)];
            if (!_INPLACE.Contains(x.mn) || !on(x.ops) || x.ops[0].k != "r" || x.mn == "imul" && x.ops.Count != 2) return null;
            var u = core(v.a[0]);
            if (!(u.op == "phi" ? web : bound).TryGet(u.id, out long r) || phi_ops.Has(u.id) || (uses.Get(u.id) ?? []).Count != 1) return null;
            var p0 = webs[r][0];
            if (p0.x[1] != x.ops[0].reg || v.w != p0.w || v.t != p0.t) return null;
            (string, Val) key = ("inplace", v.ins);
            sites[key] = Fmt.F("value at ins %s (%s): the variable updated in place, or a new variable", v.ins, x.mn);
            site_pos[key] = [v.ins];
            if (flip.Has(key)) return null;
            return r;
        }

        /// <summary>opt multiuse=repeat: a pure expression (no call / interlocked) may be written out at every use</summary>
        // rcdec.py:3040
        public bool _repeatable(V v, Lst<(V, long?, Val)> us) {
            var mode = opt["multiuse"];
            (string, Val) key = ("multiuse", v.ins);
            if (v.op is "ret" or "ilock" or "intrin" or "select" or "cond") return false;
            sites[key] = Fmt.F("value at ins %s (%s) used %d times", v.ins, v.op, us.Count);
            if (mode == "named" && _rmw_load(v)) mode = "repeat";                       // the read of a read-modify-write statement: see _rmw_load
            if (flip.Has(key)) mode = mode == "named" ? "repeat" : "named";
            if (mode != "repeat") return false;
            var vb = bof(v.ins);
            if (any(us, q => q.Item2 != vb)) return false;
            // every load inside must stay valid up to the last use: checked by _validate (it names what fails)
            return _pure(v, 0);
        }

        /// <summary>site "xrepeat" (agent 4, census 0x141dbcc70): a pure value (a masked load) used in several blocks is
        /// written out at every use (`if ((m &amp; 7) == 0) .. else if ((m &amp; 7) == 1) ..`, the compiler keeps one
        /// register) against one named local; offered when every use block is dominated by the definition and no call
        /// or store lies on any path from the definition to a use</summary>
        // rcdec.py:3059
        public bool _xrepeat(V v, Lst<(V, long?, Val)> us) {
            if (v.op is "ret" or "ilock" or "intrin" or "select" or "cond" or "phi" or "cell" || v.ins is null || !_pure(v, 0)) return false;
            var D = bof(v.ins);
            var idom = _idoms();
            static bool clob(V e) => e.op is "call" or "store" or "ilock" or "vread" or "repstr" or "intrin";
            foreach (var (_, ub, upos) in us) {
                if (ub is null || D is null || !_dominates(idom, D.Value, ub.Value)) return false;
                if (ub == D) {
                    if (any(sem.eff[D.Value], e => clob(e) && at(v) < at(e) && at(e) < upos)) return false;
                    continue;
                }
                var seen = new Set<long>(); Lst<long> stack = [ub.Value];
                while (on(stack)) {
                    long q = stack.Pop();
                    if (seen.Has(q) || q == D) continue;
                    seen.Add(q);
                    stack.Extend(B[q].pred.Where(p => B.Has(p)));
                }
                foreach (long q in seen)
                    if (any(sem.eff[q], e => clob(e) && (q != ub || at(e) < upos))) return false;
                if (any(sem.eff[D.Value], e => clob(e) && at(e) > at(v))) return false;
            }
            (string, Val) key = ("xrepeat", v.ins);
            sites[key] = Fmt.F("value at ins %d used in %d blocks: written out at each use", v.ins, us.Count);
            if (flip.Has(key)) {
                xrep.Add(v.id);
                return true;
            }
            return false;
        }

        /// <summary>v is a load whose register is changed in place and stored back to where it was read
        /// (`movsxd rcx, [M]` ... `inc ecx` / `mov [M], ecx`): the read of a read-modify-write statement (`M++`,
        /// `M += c`, `M |= c`). The other uses of that register are other reads of M in the source, which the
        /// compiler merged into the one load; a local that holds M gives `lea eax, [rdx + 1]` and the store ahead
        /// of the other uses instead (measured with the compiler on 8 source forms of an array append).</summary>
        // rcdec.py:3098
        public bool _rmw_load(V v) {
            if (v.op != "load" || v.ins is null || v.t != "i") return false;
            var b = bof(v.ins);
            var ka = _addr_key(v.a[0]);
            var x0 = fn.ins[at(v)];
            if (ka is null || x0.ops.Count != 2 || x0.ops[0].k != "r" || x0.ops[1].k != "m") return false;
            var reg = x0.ops[0].reg;
            foreach (var e in sem.eff[b!.Value]) {
                if (e.op != "store" || at(e) <= at(v) || e.w != v.w || _addr_key(e.a[0]) != ka) continue;
                var val = core(e.a[1]);
                if (val.ins is null || !(at(v) < at(val) && at(val) < at(e)) || !on(val.a) || !ReferenceEquals(core(val.a[0]), v)) continue;
                var x = fn.ins[at(val)];
                if (_RMW_MN.Contains(x.mn) && on(x.ops) && x.ops[0].k == "r" && x.ops[0].reg == reg) return true;
            }
            return false;
        }

        /// <summary>The load / call result v cannot be folded into its statement: the store or call c lies in between.
        /// Named in its place: the largest expression around v that the code had finished ahead of c, i.e. the
        /// statement as it stood in front of c (`r = base + n; n++; return r;`). None: v itself gets the name.</summary>
        // rcdec.py:3123
        public V? _hoist(V v, Lst<V> path, V? c, long b) {
            if (c is null || v.ins is null) return null;
            foreach (var q in path) {                                     // outermost first
                if (q.ins is null || bof(q.ins) != b || !(at(v) < at(q) && at(q) < at(c))) continue;
                if (!nameable(q) || named.Has(q.id) || bound.Has(q.id) || q.op is "cond" or "select") continue;
                (string, Val) key = ("hoist", q.ins);
                sites[key] = Fmt.F("expression at ins %s was finished ahead of the store / call at ins %s", q.ins, c.ins);
                if (flip.Has(key)) return null;
                return q;
            }
            return null;
        }

        // rcdec.py:3141
        public bool _pure(V v, long depth) {
            if (depth > 6) return false;
            if (v.op is "ret" or "ilock" or "intrin" or "call") return false;
            foreach (var k in ckids(v)) {
                if (LEAF.Contains(k.op) || named.Has(k.id) || bound.Has(k.id)) continue;
                if (!_pure(k, depth + 1)) return false;
            }
            return true;
        }

        // ---- fold validation: a load / call folded into a later statement must not cross a clobber
        // rcdec.py:3154
        public Lst<V> _clobbers(long b) => list(sem.eff[b].Where(e => e.op is "store" or "call" or "ilock" or "intrin" or "repstr"));

        /// <summary>may the store effect st change what the load node ld reads</summary>
        // rcdec.py:3157
        public bool may_alias(V st, V ld) {
            if (st.op != "store") return true;
            V a = st.a[0], bq = ld.a[0];
            long wa = fdiv(st.w, 8), wb = fdiv(ld.w, 8);
            var ka = _addr_key(a); var kb = _addr_key(bq);
            if (ka is not var (ia, oa) || kb is not var (ib, ob)) return true;
            if (ia != ib) {
                // different globals never overlap; a local whose address is known and a global never overlap
                if (ia.Item1 is "g" or "s" && ib.Item1 is "g" or "s") return false;
                // a local and an access through a pointer: only once the local's address has been taken
                foreach (var (k1, k2) in new[] { (ia, ib), (ib, ia) })
                    if (k1.Item1 == "s" && k2.Item1 == "v" && !_escaped_before(k1.Item2, max(at(st), at(ld)))) return false;
                return true;
            }
            return oa < ob + wb && ob < oa + wa;
        }

        /// <summary>True when the address of the stack object at objstart is taken by an instruction before ins</summary>
        // rcdec.py:3177
        public bool _escaped_before(long objstart, long ins) {
            var o = _obj(objstart);
            var (lo, hi) = on(o) ? ((long)o![0], (long)o[1]) : (objstart, objstart + 1);
            return any(sem.acc, a => a.Item3 is "lea" or "idx" && lo <= a.Item1 && a.Item1 < hi && a.Item4 < ins);
        }

        /// <summary>opt order=offset: a run of adjacent stores to one object is written in ascending offset order (the order
        /// of a member-wise copy or initialisation). In a scheduled function the game's order of such stores is the
        /// scheduler's, not the source's (rc_passes, section 2). Kept only where no load inside the run changes side
        /// with a store it may alias.</summary>
        // rcdec.py:3183
        public void _reorder() {
            foreach (var b in fn.blocks) {
                var its = items[b.idx];
                var @out = new Lst<Item>(); long i = 0;
                while (i < its.Count) {
                    long j = i;
                    var key0 = _store_key(its[i]);
                    while (key0 is not null && j < its.Count && _store_key(its[j]) is not null && _store_key(its[j])!.Value.Item1 == key0.Value.Item1) j += 1;
                    if (j == i) {                                  // not a store with a known address
                        @out.Add(its[i]);
                        i += 1;
                        continue;
                    }
                    var run = its.Cut(i, j);
                    if (run.Count >= 2) {
                        var @new = sorted(run, it => _store_key(it)!.Value.Item2);
                        (string, Val) site = ("order", run[0].pos);
                        sites.SetDefault(site, Fmt.F("%d stores at ins %s: game order or ascending offsets", run.Count, run[0].pos));
                        bool want = (opt["order"] == "offset") != flip.Has(site);
                        if (want && @new != run && _order_ok(run, @new)) run = @new;
                    }
                    @out.Extend(run);
                    i = max(j, i + 1);
                }
                items[b.idx] = @out;
            }
        }

        // rcdec.py:3214
        public ((string, long), long, long)? _store_key(Item it) {
            if (it.k != "eff" || it.e!.op != "store") return null;
            var e = it.e;
            if (_addr_key(e.a[0]) is not var (b, o)) return null;
            return (b, o, fdiv(e.w, 8));
        }

        // rcdec.py:3223
        public void _run_loads(V v, Lst<V> @out, long depth = 0) {
            if (LEAF.Contains(v.op) || named.Has(v.id) || bound.Has(v.id) || depth > 8) return;
            if (v.op == "load") @out.Add(v);
            foreach (var k in ckids(v)) _run_loads(k, @out, depth + 1);
        }

        // rcdec.py:3231
        public bool _order_ok(Lst<Item> run, Lst<Item> @new) {
            var keys = list(run.Select(it => _store_key(it)!.Value));
            foreach (long a in range(keys.Count))                        // the stores must not overlap each other
                foreach (long c in range(a + 1, keys.Count))
                    if (keys[a].Item2 < keys[c].Item2 + keys[c].Item3 && keys[c].Item2 < keys[a].Item2 + keys[a].Item3) return false;
            var npos = dict(enumerate(@new).Select(q => (new Id(q.x), q.i)));
            foreach (var it in run) {
                var loads = new Lst<V>();
                _run_loads(it.e!.a[1], loads);
                _run_loads(it.e.a[0], loads);
                foreach (var ld in loads)
                    foreach (var other in run) {
                        if (ReferenceEquals(other, it)) continue;
                        var st = other.e!;
                        if (may_alias(st, ld) && (at(st) < at(ld)) != (npos[new Id(other)] < npos[new Id(it)])) return false;
                    }
            }
            return true;
        }

        /// <summary>(base identity, constant offset) of an address, or None when it has a variable part</summary>
        // rcdec.py:3251
        public ((string, long), long)? _addr_key(V a) {
            if (a.op == "ga") return (("g", (long)a.x), 0);
            if (a.op == "stk") {
                long x = (long)a.x;
                var o = _obj(x);
                return (("s", on(o) ? (long)o![0] : x), x - (on(o) ? (long)o![0] : x));
            }
            if (a.op == "ea") {
                var (hi, disp) = (a.x[1], (long)a.x[3]);
                if (on(hi)) return null;
                var @base = core(a.a[0]);
                if (@base.op == "stk") {
                    long x = (long)@base.x;
                    var o = _obj(x);
                    return (("s", on(o) ? (long)o![0] : x), x + disp - (on(o) ? (long)o![0] : x));
                }
                if (@base.op == "ga") return (("g", (long)@base.x + disp), 0);
                return (("v", @base.id), disp);
            }
            return (("v", core(a).id), 0);
        }

        // rcdec.py:3271
        public Lst<Val>? _obj(long off) {
            foreach (var o in sem.objs)
                if ((long)o[0] <= off && off < (long)o[1]) return o;
            return null;
        }

        /// <summary>name the folded values whose evaluation would move across something that can change them.
        /// True when a value was newly named (the items are rebuilt then).</summary>
        // rcdec.py:3277
        public bool _validate() {
            bool changed = false;
            foreach (var b in fn.blocks) {
                var clob = _clobbers(b.idx);
                foreach (var it in items[b.idx]) changed |= _check_root(_root_value(it), (double)it.pos, b.idx, clob, it);
                // the branch condition and the return value are evaluated at the end of the block
                foreach (var e in sem.eff[b.idx]) {
                    if (e.op is "jcc" or "switch") changed |= _check_root(e, at(e), b.idx, clob, null);
                    else if (e.op == "retn" && e.retn.val is not null && !retphi.Has(b.idx)) changed |= _check_root(e, at(e), b.idx, clob, null);
                }
            }
            foreach (var (bi, p) in retphi.Items) {
                var blk = B[bi];
                foreach (var (j, o) in enumerate(p.a))
                    if (o.op != "undef") {
                        long pj = blk.pred[j];
                        changed |= _check_root(o, B[pj].end - 0.25, pj, _clobbers(pj), new Item { k = "asg" });
                    }
            }
            return changed;
        }

        /// <summary>a statement or branch condition of block b, evaluated behind instruction lo and ahead of position hi,
        /// reads memory: a call folded into a statement at hi would run after that read instead of before it (the
        /// callee may write what is read: `ok = f(&amp;x); if (x) ...`)</summary>
        // rcdec.py:3299
        public bool _reads_between(long b, long lo, double hi, V root) {
            var roots = list(items[b].Select(it => (it.pos, _root_value(it))));
            roots.Extend(sem.eff[b].Where(e => e.op is "jcc" or "switch").Select(e => ((Val)e.ins, e)));
            foreach (var (pos, r) in roots) {
                if (ReferenceEquals(r, root) || pos.IsNone || !(lo < pos && pos < hi)) continue;
                Lst<V> stack = [r]; var seen = new Set<long>();
                while (on(stack)) {
                    var v = stack.Pop();
                    if (seen.Has(v.id)) continue;
                    seen.Add(v.id);
                    if (v.op == "load") return true;
                    if (!ReferenceEquals(v, r) && (LEAF.Contains(v.op) || named.Has(v.id) || bound.Has(v.id))) continue;
                    stack.Extend(ckids(v));
                }
            }
            return false;
        }

        // rcdec.py:3321
        public V _root_value(Item it) {
            if (it.k == "eff") return it.e!;
            return it.v!;
        }

        // rcdec.py:3326
        public bool _check_root(V root, double pos, long b, Lst<V> clob, Item? it) {
            bool changed = false;
            var stack = !LEAF.Contains(root.op) ? list(ckids(root).Select(k => (k, new Lst<V>()))) : [];
            if (it is not null && it.k == "asg") stack = [(core(root), [])];
            var seen = new Set<long>();
            while (on(stack)) {
                var (v, path) = stack.Pop();
                if (seen.Has(v.id)) continue;
                seen.Add(v.id);
                if (LEAF.Contains(v.op) || named.Has(v.id) || bound.Has(v.id) && !ReferenceEquals(v, root)) continue;
                if (v.op == "flags" || xrep.Has(v.id)) continue;
                var vb = bof(v.ins);
                if (v.ins is not null && vb == b && at(v) < pos) {
                    bool bad = false;
                    V? first = null;
                    if (v.op == "load") {
                        foreach (var c in clob)
                            if (at(v) < at(c) && at(c) < pos)
                                if (may_alias(c, v)) {
                                    bad = true;
                                    first = c;
                                    break;
                                }
                    } else if (v.op is "ret" or "ilock" or "intrin") {
                        var src = v.op == "ret" ? v.a[0] : v;
                        foreach (var c in clob)
                            if (at(src) < at(c) && at(c) < pos && !ReferenceEquals(c, src)) {
                                bad = true;
                                first = c;
                                break;
                            }
                        if (!bad && _reads_between(b, at(src), pos, root)) bad = true;
                        // (site callinline: _keep_call below)
                    }
                    if (bad && nameable(v)) {
                        var h = _hoist(v, path, first, b);
                        if (!(h is null && v.op == "ret" && _keep_call(root, v.a[0], pos, clob, b, path))) {
                            named.Add((h ?? v).id);
                            changed = true;
                            continue;
                        }
                    }
                } else if (v.ins is not null && vb != b && nameable(v) && v.op != "cond") {
                    // a value of another block folded here: it gets a name (its use is cross-block)
                    if (!named.Has(v.id) && !bound.Has(v.id)) {
                        named.Add(v.id);
                        changed = true;
                    }
                    continue;
                }
                foreach (var k in ckids(v)) stack.Add((k, path + [v]));
            }
            return changed;
        }
    }
}
