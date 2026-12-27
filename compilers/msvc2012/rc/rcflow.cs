using static rcfn;
using static rcsem;
using V = rcsem.V;
using Ex = (string, Tup, long);

/// <summary>Statements, structured control flow and the final text for rcdec.
///
/// Blocks are taken in the game's layout order (the compiler lays blocks out in source order; a rotated loop is a
/// do-while under a guard). A forward conditional jump over a region that nothing else enters is `if`, with `else`
/// when the region ends in a jump over the next closed region; a backward jump closes a loop; whatever does not fit
/// stays a goto, so every control flow graph has an emission.</summary>
public static partial class rcflow {

}
public static partial class rcdec {
    /// <summary>where a region of the layout stands (ctx of Dec.seq).  follow: the position control reaches after the region; loop: the enclosing loop as (first position, last position, "exit": a jump
    /// behind it is `break`, "inner": a `break` would leave the switch in between, block a `continue` goes to); skip: loops that are being printed; latch: position of the block whose branch the
    /// loop statement prints; nolabel: position whose label stands in front of the loop</summary>
    public sealed record Ctx {
        public long follow, depth;
        public (long k, long m, string kind, long? cont)? loop;
        public Set<(long, long)> skip = [];
        public long? latch, nolabel;
    }

    /// <summary>condition tree of a branch (conds=compound).  op "leaf": the branch of a block, "not": the opposite of a, "&amp;&amp;" and "||": a and b</summary>
    public sealed record Cond(string op, long block = 0, Cond? a = null, Cond? b = null);

    // rcflow.py:20
    public partial class Dec {
        /// <summary>instruction indices of the zero stores the source keeps apart (_unmerged_zeros); null: not asked yet</summary>
        public Set<long>? _uz;
        /// <summary>frame offset -> the 4-byte object there is declared float</summary>
        public Dict<long, bool> _flocal = new();
        /// <summary>returns=merged: the synthetic exit block (rcdec)</summary>
        public long? _xret;
        /// <summary>empty blocks that only go on to it, left out of order</summary>
        public Set<long> _xthru = [];
        /// <summary>the blocks in the order of the text; block idx -> position in it</summary>
        public Lst<Block> order = null!; public Dict<long, long> pos = null!;
        /// <summary>start of a frame object -> its name; numbers of the parameters that live in memory</summary>
        public Dict<long, string> lname = null!; public Set<long> param_mem = null!;
        /// <summary>blocks whose first statement was printed on the paths into it (site splitcall), return blocks that stand behind an `if`</summary>
        public Set<long> _skip_first = null!, _need_ret = null!;
        /// <summary>block idx -> condition tree of its branch</summary>
        public Dict<long, Cond> _sc = new();
        public long? n_sc;
        public long? n_returns;
        public Tup? ret_cty;
        public static readonly Rx _LIT = re.compile(@"^(-?(0x[0-9a-fA-F]+|\d+)(u|i64|ui64)?|\(__int64\)""[^""]*""|""[^""]*"")$");

        /// <summary>the signedness an integer type asks for, null for other types</summary>
        static bool? signof(Tup ty) => ty[0] == "i" && !ty[2].IsNone ? on(ty[2]) : null;

        // ================================================================== statements
        // rcflow.py:22
        public string? stmt(Item it) {
            string k = it.k;
            if (k == "eff") {
                var e = it.e!;
                if (e.op == "store") return _store(e);
                if (e.op == "call") {
                    var r = _ret_node(e);
                    if (r is not null && !vname.Has(r.id))
                        if ((uses.Get(r.id)?.Count ?? 0) == 1) return null;                // folded into its one user
                    var t = call_text(e);
                    if (r is not null && vname.Has(r.id)) {
                        var (name, ty) = (vname[r.id], vty[r.id]);
                        if (t.Item2[0] != ty[0]) throw new Unsupported("call result kind mismatch");
                        return $"{name} = {t.Item1};";
                    }
                    return $"{t.Item1};";
                }
                if (e.op == "ilock") {
                    if (live.Has(e.id) && !vname.Has(e.id) && (uses.Get(e.id)?.Count ?? 0) == 1) return null;
                    var t = ilock_text(e);
                    if (vname.Has(e.id)) return $"{vname[e.id]} = {t.Item1};";
                    return $"{t.Item1};";
                }
                if (e.op == "vread") {
                    var ld = e.a[0];
                    var lv = lval(ld.a[0], ld.w, "i");
                    return $"(void)*(volatile {tname(lv.Item2)} *)&{lv.Item1};";
                }
                if (e.op == "repstr") {
                    // rep stos / rep movs: the string intrinsics (they compile back to the rep instruction)
                    need_intrin = true;
                    var (name, n) = ((string)e.x[0], (long)e.x[1]);
                    string et = n switch { 8 => "unsigned char", 16 => "unsigned short", 32 => "unsigned long", 64 => "unsigned __int64", _ => throw new KeyError(repr(n)) };
                    var cnt = ex(e.a[2], false);
                    string dst = $"({et} *){_ptr_of(e.a[0])}";
                    if (name.StartsWith("__stos")) {
                        var val = cast(ex(e.a[1], false), new("i", n, false));
                        return $"{name}({dst}, {val.Item1}, {cnt.Item1});";
                    }
                    return $"{name}({dst}, (const {et} *){_ptr_of(e.a[1])}, {cnt.Item1});";
                }
                if (e.op == "intrin" && e.x.IsStr && ((string)e.x).Contains('|')) {
                    need_xmm = true;
                    var q = ((string)e.x).SplitBy("|");
                    if (q.Count != 2) throw new ValueError("too many values to unpack (expected 2)");
                    var (name, hint) = (q[0], q[1]);
                    return $"{name}((char *){_ptr_of(e.a[0])}, {hint});";
                }
                if (e.op == "intrin") {
                    need_intrin = true;
                    if (e.w != 0 && !vname.Has(e.id) && (uses.Get(e.id)?.Count ?? 0) == 1) return null;
                    if (on(e.a)) return Fmt.F("%s((char *)%s);", e.x, _ptr_of(e.a[0]));
                    if (vname.Has(e.id)) return Fmt.F("%s = %s();", vname[e.id], e.x);
                    return Fmt.F("%s();", e.x);
                }
                throw new Unsupported($"statement {e.op}");
            }
            if (k == "def") {
                var v = it.v!;
                var (name, ty) = (vname[v.id], vty[v.id]);
                var s = _cond_assign(v, name, ty);
                if (s is not null) return s;
                var t = ex(v, signof(ty), true, top: true);
                return $"{name} = {_conv(t, ty).Item1};";
            }
            if (k == "asg") {
                long web = it.web!.Value;
                var (name, ty) = (webname[web], webty[web]);
                if (pweb_asg.Has(web)) {                         // site parmweb: the edge assigns the parameter
                    long i = pweb_asg[web];
                    (name, ty) = (pname[i], pty[i]);
                }
                var s = _cond_assign(it.v!, name, ty);
                if (s is not null) return s;
                var t = ex(it.v!, signof(ty), true);
                string rhs = _conv(t, ty).Item1;
                if (rhs == name && pname.Values.Contains(name)) return null;               // a parameter that keeps its value (site parmweb)
                return $"{name} = {rhs};";
            }
            throw new Unsupported($"item {k}");
        }

        /// <summary>`x = c ? y : x` (a cmov that keeps the old value) is the conditional assignment `if (c) x = y;`.
        /// Written as a conditional expression the compiler adds `or reg, reg` ahead of the compare (compiled probes
        /// selfsel / ifsel). Site ("condasg", ins): the flip keeps the conditional expression.</summary>
        // rcflow.py:99
        public string? _cond_assign(V v, string name, Tup ty) {
            if (v.op != "select" || v.ins is null) return null;
            bool? want = signof(ty);
            Ex a = ex(v.a[1], want, true), b = ex(v.a[2], want, true);
            var c = v.a[0];
            Ex ct, val;
            if (b.Item1 == name && a.Item1 != name) (ct, val) = (ex(c), a);
            else if (a.Item1 == name && b.Item1 != name && c.op == "cond") (ct, val) = (cond(c.a[0], (string)c.x, true), b);
            else return null;
            (string, Val) key = ("condasg", v.ins);
            sites[key] = $"cmov at ins {v.ins} keeps the old value: conditional assignment or conditional expression";
            if (flip.Has(key)) return null;
            return $"if ({ct.Item1}) {name} = {_conv(val, ty).Item1};";
        }

        /// <summary>(text of the switch value, first case value, last - first, condition code) when the branch of block b
        /// is the bound check of a switch whose cases are one run of values: `add reg, -c ; cmp reg, n ; ja / jbe`.
        /// The subtraction written out (`x - c > n`, `x &lt; c || x > c + n`) compiles to `sub reg, c` instead (compiled
        /// probes sw_range / sw_hi against if_range / if_rng2 / if_rng3); for c = 1 both give `dec`, so that stays
        /// an `if`. Site ("caserange", ins): the flip keeps the `if`.</summary>
        // rcflow.py:120
        public (string xt, long first, long n, string cc)? _case_range(Block b) {
            foreach (var e in sem.eff[b.idx]) {
                if (e.op != "jcc") continue;
                var c = e.a[0];
                var f = c.a[0];
                if (!(c.x == "a" || c.x == "be") || f.op != "flags" || f.x != "cmp" || f.a.Count != 2) return null;
                var (s, lim) = (f.a[0], f.a[1]);
                if (s.op is not ("add" or "sub") || s.ins is null || lim.op != "const" || !(0 < (Int)lim.x && (Int)lim.x <= 63)) return null;
                var x = fn.ins[s.ins.Value];
                if (x.mn != "add" || x.ops.Count != 2 || x.ops[1].k != "i" || s.w is not (32 or 64)) return null;
                Int m = rcsem.mask(s.w);
                Int iv = x.ops[1].val & m;
                Int first = -iv & m;
                if (shr(iv, s.w - 1) == 0 || first < 2 || first + (Int)lim.x >= 1L << 31) return null;
                if (any(_users.Get(s.id) ?? [], u => !ReferenceEquals(u, f))) return null;
                (string, Val) key = ("caserange", s.ins);
                sites[key] = $"add of -{first} and bound {(long)lim.x} at ins {s.ins}: switch with a run of cases or a range test";
                if (flip.Has(key)) return null;
                var t = ex(s.a[0], null, true);
                if (t.Item2[0] != "i") return null;
                if (on(t.Item2[2])) t = cast(t, new("i", t.Item2[1], false));
                return (t.Item1, (long)first, (long)lim.x, (string)c.x);
            }
            return null;
        }

        /// <summary>the switch statement for a case run: `inside` are the statements of the cases, `outside` those of the
        /// default (None: nothing); the part the game falls into comes first</summary>
        // rcflow.py:160
        public static Lst<string> _case_switch((string xt, long first, long n, string cc) cr, Lst<string> inside, Lst<string>? outside) {
            var (xt, first, n, cc) = cr;
            string lab = " ".Join(range(first, first + n + 1).Select(v => $"case {(v < 4096 ? $"{v}" : hex(v))}:"));
            Lst<string> body(Lst<string> given) {
                var lines = list(given);
                if (!on(lines) || !lines[-1].LStrip().StartsWith("return", "goto ", "continue;") || lines[-1].StartsWith(" ")) lines.Add("break;");
                return new(lines.Select(s => "    " + s));
            }
            Lst<string> cases = [lab, .. body(inside)];
            Lst<string> dflt = outside is not null ? ["default:", .. body(outside)] : [];
            Lst<string> @out = [$"switch ({xt})", "{"];
            @out.Extend(cc == "a" ? cases + dflt : dflt + cases);                          // ja: the cases are the fall-through part
            @out.Add("}");
            return @out;
        }

        /// <summary>an expression assigned to a variable of type ty: the kinds must agree, a narrower integer is extended
        /// by its own signedness in C, so make the extension explicit when the signs differ</summary>
        // rcflow.py:178
        public Ex _conv(Ex t, Tup ty) {
            if (t.Item2[0] != ty[0]) throw new Unsupported("assignment between float and integer");
            if (ty[0] == "i" && t.Item2[1] > ty[1]) return cast(t, ty);
            if (ty[0] == "f" && t.Item2[1] != ty[1]) throw new Unsupported("assignment between float and double");
            return t;
        }

        // rcflow.py:189
        public V? _ret_node(V c) {
            foreach (var u in _users.Get(c.id) ?? [])
                if (u.op == "ret" && live.Has(u.id) && (vname.Has(u.id) || on(uses.Get(u.id)))) return u;
            return null;
        }

        // rcflow.py:195
        public string? _store(V e) {
            if (e.a.Count != 2) throw new ValueError("a store has an address and a value");
            var (a, val) = (e.a[0], e.a[1]);
            // a parameter stored to its own home slot in the prologue is the parameter itself
            if (a.op == "stk" && sem.homes.Has((long)a.x) && core(val).op == "init") {
                local((long)a.x);
                return null;
            }
            if (e.t == "v") {
                need_xmm = true;
                var rv0 = ex(val);
                if (rv0.Item2[0] != "v") throw new Unsupported("128-bit store of a scalar");
                if (e.x == "movups" || e.x == "movdqu" || e.x == "movupd") return $"_mm_storeu_ps((float *){_ptr_of(a)}, {rv0.Item1});";
                var lv0 = lval(a, 128, "v");
                return $"{lv0.Item1} = {rv0.Item1};";
            }
            if (e.t == "i" && e.w == 32 && a.op == "stk" && core(val).op == "const" && !sem.volslots.Has((long)a.x) && fn.ins[e.ins!.Value].ops[1].k == "i" && _float_local((long)a.x))
                // a float constant stored to memory is an integer immediate of its bits; the compiler keeps float
                // zeros as immediates while int zeros share a zero register (probe 2026-12-22, agent 4): an
                // immediate store into a float local is the float assignment
                return $"{local((long)a.x).Item2} = {rcemit.fnum(U32((long)((Int)core(val).x & 0xffffffff)))};";
            bool? want = null;
            if (val.t == "i" && vty.Has(core(val).id) && vty[core(val).id][0] == "i" && vty[core(val).id][1] == e.w) want = signof(vty[core(val).id]);
            if (want is null && e.w == 16 && e.t == "i" && core(val).op is "add" or "sub" && votes.Has(core(val).id)) want = _load_sign(core(val));  // the store of a 16-bit +-1 has the sign its form shows
            if (e.w == 16 && e.t == "i" && val.op == "const" && fn.ins[e.ins!.Value].ops[1].k == "i") {
                // A 16-bit constant operand is moved to a 32-bit register by the compiler (SmdWidenImmediate), so a
                // `mov word ptr [m], imm16` in the game was made later: two adjacent byte stores merged into one.
                (string, Val) site = ("imm16", e.ins);
                sites[site] = $"16-bit immediate store at ins {e.ins}: two byte stores or one word store";
                if (opt["imm16"] == "bytes" != flip.Has(site)) {
                    Lst<string> @out = [];
                    for (long n = 0; n < 2; n++) {
                        var an = _addr_plus(a, n);
                        var lb = memform(lval(an, 8, "i", null), an, e.ins);
                        @out.Add($"{lb.Item1} = {(long)(shr((Int)val.x, 8 * n) & 0xff)};");
                    }
                    return " ".Join(@out);
                }
            }
            var lv = memform(lval(a, e.w, e.t, want), a, e.ins);
            if (e.ins is long ei && _unmerged_zeros().Has(ei)) lv = _volatile_lv(lv);
            var rv = ex(val, signof(lv.Item2), true);
            if (rv.Item2[0] != lv.Item2[0]) throw new Unsupported("store between float and integer");
            if (lv.Item2[0] == "f" && rv.Item2[1] != lv.Item2[1]) throw new Unsupported("store between float and double");
            return $"{lv.Item1} = {rv.Item1};";
        }

        /// <summary>A register parameter whose home slot's address escapes is re-read from that slot after the escape
        /// (the callee may write it); a later use of the entry register value (kept in a callee-saved register)
        /// means the source read a copy made before the escape (probe 2026-12-22, agent 4: `o = x; g(&amp;x); use(o)`
        /// keeps o in rbx, `g(&amp;x); use(x)` reloads x; uses before the escape are the same either way).
        /// -> [(param index, copy name)]; the entry value of such a parameter prints as the copy.</summary>
        // rcflow.py:245
        public Lst<(long, string)> _param_copies() {
            Lst<(long, string)> @out = [];
            Dict<long, long> homes = new(sem.homes.Items.Where(q => q.v < 4));
            if (!on(homes)) return @out;
            Set<long> esc = [];

            void look(V a, V user, bool addr_ok) {
                var c = core(a);
                if (c.op == "stk" && homes.Has((long)c.x) && !addr_ok) esc.Add(homes[(long)c.x]);
            }
            foreach (var v in live.Values) {
                foreach (var (k, a) in enumerate(v.a)) look(a, v, v.op is "load" or "store" && k == 0);
                if (v.op == "call")
                    foreach (var arg in v.call.args ?? []) look(arg[0].As<V>()!, v, false);
            }
            foreach (long i in sorted(esc)) {
                if (i >= @params.Count) continue;
                var kind = @params[i][0];
                var v = _inits.Get(kind == "r" ? ARG_G[i] : ARG_X[i]);
                if (v is null || !live.Has(v.id) || vname.Get(v.id) != pname[i]) continue;
                if (!any((_users.Get(v.id) ?? []).Where(u => live.Has(u.id)), u => u.op != "store" || core(u.a[0]).op != "stk" || !homes.Has((long)core(u.a[0]).x))) continue;
                string name = $"{pname[i]}_c";
                vname[v.id] = name;
                decl_order.Add((-1, name, vty[v.id], false));
                @out.Add((i, name));
            }
            return @out;
        }

        /// <summary>Two adjacent 4-byte zero stores to one base, both from one zero register and with no other memory
        /// effect between them, are merged by the compiler into one 8-byte store; a volatile access to either one
        /// prevents it, as does a store in between (probe 2026-12-22, agent 4; constants other than zero are not
        /// merged). Such a pair in the bytes is a pair of volatile accesses. -> instruction indices of those stores</summary>
        // rcflow.py:283
        public Set<long> _unmerged_zeros() {
            if (_uz is not null) return _uz;
            Set<long> @out = [];
            foreach (var b in fn.blocks) {
                (long root, long disp, string? reg, long ins)? prev = null;
                foreach (var e in sem.eff[b.idx]) {
                    if (e.op != "store") {
                        prev = null;
                        continue;
                    }
                    (long root, long disp, string? reg, long ins)? cur = null;
                    var (a, val) = (e.a[0], e.a[1]);
                    var x = fn.ins[e.ins!.Value];
                    if (e.w == 32 && e.t == "i" && core(val).op == "const" && core(val).x == 0 && x.ops.Count == 2 && x.ops[1].k == "r" && a.op == "ea" && on(a.x[0]) && !on(a.x[1]))
                        cur = (core(a.a[0]).id, (long)a.x[3], x.ops[1].reg, e.ins.Value);
                    if (prev is var (r0, d0, g0, i0) && cur is var (r1, d1, g1, i1) && r0 == r1 && g0 == g1 && abs(d0 - d1) == 4) {
                        @out.Add(i0);
                        @out.Add(i1);
                    }
                    prev = cur;
                }
            }
            _uz = @out;
            return @out;
        }

        // rcflow.py:312
        public static Ex _volatile_lv(Ex lv) {
            string t = lv.Item1;
            if (t.StartsWith("*(") && !t.StartsWith("*(volatile")) return ("*(volatile " + t.Cut(2), lv.Item2, lv.Item3);
            if (t.StartsWith("((") && !t.StartsWith("((volatile")) return ("((volatile " + t.Cut(2), lv.Item2, lv.Item3);
            return lv;
        }

        /// <summary>the 4-byte frame object starting at off is declared float</summary>
        // rcflow.py:320
        public bool _float_local(long off) {
            var fc = _flocal;
            if (!fc.Has(off)) {
                var o = _obj(off);
                bool ok = o is not null && o[0] == off && (long)o[1] - (long)o[0] == 4 && !(sem.homes.Has(off) || off >= 0x28);
                if (ok) {
                    local(off);
                    ok = _local_decl(off).StartsWith("float ");
                }
                fc[off] = ok;
            }
            return fc[off];
        }

        /// <summary>the address value a + n bytes</summary>
        // rcflow.py:333
        public static V _addr_plus(V a, long n) {
            if (n == 0) return a;
            if (a.op is "stk" or "ga") return new(a.op, null, 64, "i", (long)a.x + n, a.ins);
            if (a.op == "ea") {
                var (hb, hi, sc, disp) = (a.x[0], a.x[1], a.x[2], (long)a.x[3]);
                return new("ea", list(a.a), 64, "i", new Tup(hb, hi, sc, disp + n), a.ins);
            }
            return new("ea", [a], 64, "i", new Tup(true, false, 1, n), a.ins);
        }

        /// <summary>Two readings of `X = A; if (c) { X = B; }` (the then part only assigns joined variables) that the
        /// compiler merges into one branch (agent 4):
        /// site "sel2" (census 0x140bfca20): every assignment as a select, `X = c ? B : A;`, defaults A constant;
        /// site "splitcall" (census 0x140b80020): X is read once, by the call that starts the join block: the
        /// compiler merged two calls of the paths into one with the chosen argument (late tail merge), so the call
        /// is printed on both paths, `if (c) f(.., B, ..); else f(.., A, ..);`.
        /// -> the new `out` lines, or None</summary>
        // rcflow.py:346
        public Lst<string>? _sel_form(Block b, Lst<string> @out, long bstart, Lst<string> then, Block T, Lst<long>? inner = null) {
            Lst<M?> found = new(then.Select(s => re.match(@"^(\w+) = (.+);$", s)));
            if (!on(then) || !all(found, m => m is not null)) return null;
            Lst<M> ms = new(found.Select(m => m!));
            Lst<string> names = new(ms.Select(m => m.g(1)));
            Dict<string, long> webn = new(webname.Items.Select(q => (q.v, q.k)));
            if (names.ToSet().Count != names.Count || any(names, n => !webn.Has(n))) return null;
            Rx word(string n) => re.compile($"(?<![A-Za-z0-9_.]){re.escape(n)}(?![A-Za-z0-9_])");
            // agent 5 (census 0x141c10940, probe scratch a5/t1.cpp): `x = A; if (c) x = K;` (K constant, 32 / 64-bit)
            // compiles to a cmov; `if (!c) x = A; else x = K;` and `x = c ? K : A` keep the branch over `mov r, K`.
            // A then part that is one constant assignment whose computed default is the statement right before the
            // `if` is therefore printed as if / else. Site "selelse" (key = the if's jcc): the default + if form.
            if (names.Count == 1 && _LIT.Is(ms[0].g(2))) {
                string n0 = names[0];
                Lst<long> hit0 = new(range(bstart, @out.Count).Where(j => word(n0).Has(@out[j])));
                var m0 = on(hit0) ? re.match($"^{re.escape(n0)} = (.+);$", @out[hit0[-1]]) : null;
                var ty0 = webty.Get(webn[n0]);
                if (m0 is not null && hit0.Count == 1 && hit0[-1] == @out.Count - 1 && !_LIT.Is(m0.g(1))
                        && !word(n0).Has(m0.g(1)) && !word(n0).Has(jcond(b, true).Item1) &&
                        ty0 is not null && (ty0[0] == "i" || ty0[0] == "p") && (ty0[0] == "p" || ty0[1] == 32 || ty0[1] == 64) &&
                        !m0.g(1).Replace("(__int64", "").Replace("(unsigned", "").Replace("(int", "").Contains('(')) {
                    (string, Val) key0 = ("selelse", b.end - 1);
                    sites[key0] = $"if at ins {b.end - 1} over one constant assignment: if / else, or default + if";
                    site_pos[key0] = [b.end - 1];
                    if (!flip.Has(key0)) return [.. @out.Cut(null, -1), $"if ({jcond(b).Item1})", "{", $"    {n0} = {m0.g(1)};", "}", "else", "{", "    " + then[0], "}"];
                }
            }
            Dict<string, (long, string)> dflt = new();
            foreach (var nm in names) {
                var pat = word(nm);
                Lst<long> hit = new(range(bstart, @out.Count).Where(j => pat.Has(@out[j])));
                if (!on(hit)) return null;
                var m = re.match($"^{re.escape(nm)} = (.+);$", @out[hit[-1]]);
                if (m is null || hit.Count != 1 || !_LIT.Is(m.g(1))) return null;
                dflt[nm] = (hit[-1], m.g(1));
            }
            string cond = jcond(b, true).Item1;
            if (any(names, nm => word(nm).Has(cond))) return null;
            (string, Val) key = ("sel2", b.end - 1);
            sites[key] = $"if at ins {b.end - 1} that only assigns {names.Count} variable(s): one branch or selects";
            site_pos[key] = [b.end - 1];
            var gone = dflt.Values.Select(d => d.Item1).ToSet();
            Lst<string> keep = new(enumerate(@out).Where(q => !gone.Has(q.i)).Select(q => q.x));
            if (flip.Has(key)) return _sel_texts(b, @out, bstart, names, ms, dflt, inner ?? [], word);
            if (names.Count != 1 || !on(items.Get(T.idx))) return null;
            string n = names[0];
            long r = webn[n];
            Lst<V> us = new((webs.Get(r) ?? []).SelectMany(p => _users.Get(p.id) ?? []).Where(u => live.Has(u.id) && u.op != "phi"));
            var it0 = items[T.idx][0];
            if (us.Count != 1 || it0.k != "eff" || it0.e!.op != "call" || !ReferenceEquals(us[0], it0.e)) return null;
            var call = stmt(it0);
            if (call is null || word(n).findall(call).Count != 1) return null;
            key = ("splitcall", b.end - 1);
            sites[key] = $"call at ins {it0.e.ins} with an argument chosen by the if at ins {b.end - 1}: one call or one per path";
            site_pos[key] = [b.end - 1, it0.e.ins];
            if (!flip.Has(key)) return null;
            _skip_first.Add(T.idx);
            // the path that keeps the default first (the census source: `if (a) f(.., A, ..); else f(.., B, ..);`)
            return [.. keep, $"if ({jcond(b).Item1})", "{", "    " + word(n).sub(_ => dflt[n].Item2, call), "}",
                    "else", "{", "    " + word(n).sub(_ => ms[0].g(2), call), "}"];
        }

        /// <summary>sel2: `X = c ? A : B` per variable, the condition that keeps the default first (`empty ? 0 : p`).
        /// Values named in this block only for the if (read nowhere outside it and only by the selects) are written
        /// out in them, and a later select repeats an earlier variable's expression (the census source recomputes
        /// both: `c ? 0 : p` / `c ? 0 : p + n`)</summary>
        // rcflow.py:423
        public Lst<string> _sel_texts(Block b, Lst<string> @out, long bstart, Lst<string> names, Lst<M> ms, Dict<string, (long, string)> dflt, Lst<long> inner, Func<string, Rx> word) {
            Set<long> region = [b.idx, .. inner];
            Dict<string, Set<long>> inv = new();
            foreach (var (vid, nm) in vname.Items) inv.SetDefault(nm, () => []).Add(vid);
            var drop = dflt.Values.Select(d => d.Item1).ToSet();
            Dict<string, (long, string)> sub = new();
            string jc0 = jcond(b).Item1;
            foreach (long j in range(bstart, @out.Count)) {
                var m = re.match(@"^(\w+) = (.+);$", @out[j]);
                if (m is null || names.Contains(m.g(1)) || drop.Has(j) || !word(m.g(1)).Has(jc0)) continue;
                var vids = inv.Get(m.g(1)) ?? [];
                if (vids.Count != 1 || !all(vids, v => named.Has(v))) continue;
                var us = uses.Get(next(vids));
                if (!on(us) || any(us, u => !(u.Item2 is long ub && region.Has(ub)))) continue;
                sub[m.g(1)] = (j, re.match(@"^[\w.]+$", m.g(2)) is not null ? m.g(2) : $"({m.g(2)})");
            }
            while (true) {                                       // a name still read by a kept line keeps its definition
                Lst<string> kept = new(enumerate(@out.Cut(bstart), bstart).Where(q => !drop.Has(q.i) && !any(sub.Values, t => q.i == t.Item1)).Select(q => q.x));
                Lst<string> bad = new(sub.Keys.Where(n => any(kept, s => word(n).Has(s))));
                if (!on(bad)) break;
                foreach (var n in bad) sub.Del(n);
            }

            // a kept named address `p = a + i * 8;` is the base of the selects' accesses `*(T *)(a + i * 8 + c)`
            Lst<(string, string)> bases = [];
            foreach (long j in range(bstart, @out.Count)) {
                var m = re.match(@"^(\w+) = ([^=;?]+ \+ [^=;?]+);$", @out[j]);
                if (m is not null && !drop.Has(j) && !sub.Has(m.g(1)) && !names.Contains(m.g(1))) bases.Add((m.g(2) + " + ", m.g(1) + " + "));
            }

            string expand(string t) {
                foreach (var _ in range(6)) {
                    string t2 = t;
                    foreach (var (n, (_, x)) in sub.Items) t2 = word(n).sub(_ => x, t2);
                    if (t2 == t) break;
                    t = t2;
                }
                foreach (var (e, nm) in bases) t = t.Replace("(" + e, "(" + nm);
                return t;
            }
            string jc = expand(jcond(b).Item1);
            jc = jc.Contains('?') ? $"({jc})" : jc;
            Lst<string> lines = []; Dict<string, string> thenx = new();
            foreach (var (n, m) in zip(names, ms)) {
                string e = expand(m.g(2));
                foreach (var (n0, x0) in thenx.Items) e = word(n0).sub(_ => x0, e);
                thenx[n] = re.match(@"^[\w.]+$", e) is null ? $"({e})" : e;
                lines.Add($"{n} = {jc} ? {dflt[n].Item2} : {e};");
            }
            var gone = drop | sub.Values.Select(t => t.Item1).ToSet();
            return new Lst<string>(enumerate(@out).Where(q => !gone.Has(q.i)).Select(q => q.x)) + lines;
        }

        // rcflow.py:485
        public Lst<string> block_stmts(Block b) {
            // site parmweb: the joined variables take the (possibly swapped) parameters at the join
            Lst<string> @out = new((pweb_join.Get(b.idx) ?? []).Select(q => $"{webname[q.Item1]} = {pname[q.Item2]};"));
            bool skip = _skip_first.Has(b.idx);
            foreach (var it in items[b.idx]) {
                if (skip) {
                    skip = false;
                    continue;
                }
                var s = stmt(it);
                if (on(s)) @out.Add(s);
            }
            // parameters bound to joined variables (site parmweb) that trade values on one edge: `a = b; b = a;`
            // is a swap through a temporary
            var pn = pname.Values.ToSet();
            foreach (long k in range(@out.Count - 1)) {
                var m1 = re.match(@"^(\w+) = (\w+);$", @out[k]);
                var m2 = re.match(@"^(\w+) = (\w+);$", @out[k + 1]);
                if (m1 is not null && m2 is not null && pn.Has(m1.g(1)) && pn.Has(m1.g(2)) && m2.g(1) == m1.g(2) && m2.g(2) == m1.g(1)) {
                    var (x, y) = (m1.g(1), m1.g(2));
                    long i = new Lst<long>(pname.Items.Where(q => q.v == x).Select(q => q.k))[0];
                    if (!any(decl_order, d => d.Item2 == "rc_swap")) decl_order.Add((-1, "rc_swap", pty[i], false));
                    @out.SetCut(k, k + 2, [$"rc_swap = {x};", $"{x} = {y};", $"{y} = rc_swap;"]);
                    break;
                }
            }
            return @out;
        }

        // ================================================================== returns
        // rcflow.py:513
        public bool is_pure_ret(Block b) =>
            // the synthetic exit of returns=merged is a join (the code after an `if`), not a return at each jump
            b.term == "ret" && b.idx != xret && sem.eff[b.idx] is { Count: 1 } E && E[0].op == "retn";

        // rcflow.py:518
        public V? _retn(Block b) {
            foreach (var e in sem.eff[b.idx])
                if (e.op == "retn") return e;
            return null;
        }

        /// <summary>`return ...;` of return block b reached from block pred (None: by its own flow)</summary>
        // rcflow.py:524
        public string ret_text(Block b, Block? pred = null) {
            var e = _retn(b)!;
            var val = e.retn.val;
            if (val is null || ret_ty is null) return "return;";
            if (pred is not null && retphi.Has(b.idx)) {
                var p = retphi[b.idx];
                val = p.t == "i" ? fit(p.a[b.pred.Index(pred.idx)], val.w) : p.a[b.pred.Index(pred.idx)];
            }
            var t = ex(val, signof(ret_cty!), true);
            if (t.Item2[0] != ret_cty![0]) throw new Unsupported("return kind mismatch");
            if (t.Item2[0] == "i" && t.Item2[1] > ret_cty[1]) t = cast(t, ret_cty);
            var acc = _ret_accum(val, e);
            if (acc is not null) return $"{acc} = {t.Item1}; return (&{acc})[0];";
            return $"return {t.Item1};";
        }

        /// <summary>site "retelem" (agent 4, census 0x141fc1080): a returned `x op y` whose x is a named accumulator read
        /// nowhere else is the accumulator's last update, returned through an element access `(&amp;sum)[0]` (it decides
        /// the operand order of the last operation), against the folded `return x op y;`</summary>
        // rcflow.py:543
        public string? _ret_accum(V val, V e) {
            var v = core(val);
            if (vname.Has(v.id) || !_ACC.Contains(v.op) || v.a.Count != 2 || v.ins is null) return null;
            var x = core(v.a[0]);
            var n = vname.Get(x.id);
            if (n is null || n.EndsWith(".v") || !named.Has(x.id) || vty.Get(x.id) != ty_of(v)) return null;
            var us = uses.Get(x.id) ?? [];
            if (us.Count != 1 || us[0].Item1.id != v.id) return null;
            (string, Val) key = ("retelem", v.ins);
            sites[key] = $"returned value at ins {v.ins}: the accumulator's last update returned through (&x)[0]";
            return flip.Has(key) ? n : null;
        }

        // ================================================================== structure
        /// <summary>nothing outside order[lo:hi] enters it except through order[lo] from position `entry`</summary>
        // rcflow.py:562
        public bool closed(long lo, long hi, long entry) {
            foreach (long k in range(lo, hi)) {
                var b = order[k];
                if (is_pure_ret(b)) continue;
                foreach (long p in b.pred) {
                    long pp = pos[p];
                    if (lo <= pp && pp < hi) continue;
                    if (k == lo && pp == entry) continue;
                    return false;
                }
            }
            return true;
        }

        /// <summary>the last block of the outermost loop headed by order[k] inside [k, hi), or None</summary>
        // rcflow.py:577
        public long? loop_end(long k, long hi, Set<(long, long)> skip) {
            var head = order[k];
            long? best = null;
            if (head.idx == _xret) return null;                  // the synthetic exit heads no loop
            foreach (long p in head.pred) {
                long pp = pos[p];
                if (k <= pp && pp < hi && !skip.Has((k, pp)))
                    if (best is null || pp > best) best = pp;
            }
            while (best is not null) {
                bool ok = true;
                foreach (long j in range(k + 1, best.Value + 1)) {
                    var b = order[j];
                    if (is_pure_ret(b)) continue;
                    foreach (long p in b.pred)
                        if (!(k <= pos[p] && pos[p] <= best)) ok = false;
                }
                if (ok) return best;
                Lst<long> cands = new(head.pred.Where(p => k <= pos[p] && pos[p] < best && !skip.Has((k, pos[p]))).Select(p => pos[p]));
                best = on(cands) ? max(cands) : null;
            }
            return null;
        }

        // rcflow.py:603
        public Ex jcond(Block b, bool neg = false) {
            var t = _sc.Get(b.idx);
            if (t is not null) {                                 // conds=compound: `a && b`, `a || b`
                var (s, pr) = _sc_text(t, neg);
                return (s, new("i", 8, false), pr);
            }
            return _jcond1(b, neg);
        }

        // rcflow.py:610
        public Ex _jcond1(Block b, bool neg = false) {
            foreach (var e in sem.eff[b.idx])
                if (e.op == "jcc") {
                    var c = e.a[0];
                    return cond(c.a[0], (string)c.x, neg);
                }
            throw new Unsupported("block without its condition");
        }

        // ================================================================== compound conditions (conds=compound)
        /// <summary>(text, precedence) of a condition tree: ("leaf", block) | (op, left, right); neg by De Morgan</summary>
        // rcflow.py:620
        public (string, long) _sc_text(Cond t, bool neg) {
            if (t.op == "leaf") {
                var c = _jcond1(B[t.block], neg);
                return (c.Item1, c.Item3);
            }
            if (t.op == "not") return _sc_text(t.a!, !neg);
            string op = t.op;
            if (neg) op = op == "||" ? "&&" : "||";
            long mine = op == "&&" ? 10 : 11;
            Lst<string> parts = [];
            foreach (var k in new[] { t.a!, t.b! }) {
                var (s, pr) = _sc_text(k, neg);
                if (pr > 9 && pr != mine) s = $"({s})";
                parts.Add(s);
            }
            return ($" {op} ".Join(parts), mine);
        }

        /// <summary>(Y, new successors of X, tree) when X's branch and the branch of Y (entered only from X, no statement of
        /// its own) share a target: one compound condition. Forward edges only; no switch bound checks or case runs.</summary>
        // rcflow.py:639
        public (Block Y, Lst<long> succ, Cond tree)? _sc_pair(Block X) {
            var (pos, B) = (this.pos, this.B);
            if (X.term != "jcc" || X.succ[0] == X.succ[1] || sw_guard.Has(X.idx) || _xthru.Has(X.idx)) return null;
            if (any(X.succ, s => pos.Get(s, -1) <= pos[X.idx])) return null;
            foreach (long i in new long[] { 1, 0 }) {
                var Y = B[X.succ[i]];
                long S = X.succ[1 - i];
                if (Y.term != "jcc" || Y.pred != (Lst<long>)[X.idx] || Y.succ[0] == Y.succ[1] || sw_guard.Has(Y.idx) ||
                        Y.idx == _xret || _xthru.Has(Y.idx) || !Y.succ.Contains(S)) continue;
                if (any(Y.succ, s => pos.Get(s, -1) <= pos[Y.idx] || pos.Get(s, -1) <= pos[X.idx])) continue;
                if (i == 1 && pos[Y.idx] != pos[X.idx] + 1) continue;
                if (_case_range(X) is not null || _case_range(Y) is not null) continue;
                if (on(block_stmts(Y))) continue;
                // a return block reached from both with its own value per edge stays two tests
                if (retphi is not null && retphi.Has(S)) continue;
                var lx = _sc.Get(X.idx) ?? new Cond("leaf", X.idx);
                var ly = _sc.Get(Y.idx) ?? new Cond("leaf", Y.idx);
                var nx = new Cond("not", a: lx);
                var ny = new Cond("not", a: ly);
                if (i == 1) {                                    // X falls into Y; X jumps to S
                    if (S == Y.succ[0]) return (Y, [S, Y.succ[1]], new Cond("||", a: lx, b: ly));
                    return (Y, [Y.succ[0], S], new Cond("&&", a: nx, b: ly));
                }
                if (S == Y.succ[1]) return (Y, [Y.succ[0], S], new Cond("&&", a: lx, b: ly));                          // X jumps to Y; X falls into S
                return (Y, [Y.succ[1], S], new Cond("&&", a: lx, b: ny));
            }
            return null;
        }

        /// <summary>conds=compound: condition chains become one branch with a compound condition (repeated until no pair
        /// is left). apply False: only count the pairs (rcdec._plans offers conds=compound when there is one)</summary>
        // rcflow.py:677
        public long _sc_collapse(bool apply) {
            long n = 0;
            while (true) {
                (Block X, (Block Y, Lst<long> succ, Cond tree) r)? hit = null;
                foreach (var X0 in order) {
                    var r = _sc_pair(X0);
                    if (r is not null) {
                        hit = (X0, r.Value);
                        break;
                    }
                }
                if (hit is null) return n;
                n += 1;
                if (!apply) return n;
                var (X, (Y, succ, tree)) = hit.Value;
                foreach (long s in Y.succ) {
                    var sb = B[s];
                    if (sb.pred.Contains(X.idx)) sb.pred = new(sb.pred.Where(q => q != Y.idx));
                    else sb.pred = new(sb.pred.Select(q => q == Y.idx ? X.idx : q));
                }
                foreach (long s in X.succ)
                    if (s != Y.idx && !succ.Contains(s)) B[s].pred = new(B[s].pred.Where(q => q != X.idx));
                X.succ = list(succ);
                _sc[X.idx] = tree;
                order = new(order.Where(b => b.idx != Y.idx));
                pos = new(enumerate(order).Select(q => (q.x.idx, q.i)));
                foreach (long i in _xthru) pos[i] = pos[_xret!.Value];
            }
        }

        /// <summary>returns=merged: blocks with no statements whose only way on is the exit. They leave the layout order and
        /// jumps to them count as jumps to the exit (then early exits nest as `if` bodies). A block that is entered by
        /// falling into it may go only when nothing but such blocks stands between it and the exit</summary>
        // rcflow.py:713
        public Set<long> _exit_thru() {
            long X = _xret!.Value;
            var blocks = fn.blocks;
            if (blocks[-1].idx != X) return [];
            long first = blocks[0].idx;

            bool empty(Block b) => !(b.idx == first || b.idx == X) && b.term == "jmp" && b.succ == (Lst<long>)[X] && !on(items.Get(b.idx));

            bool falls_in(Block b) {
                foreach (long q in b.pred) {
                    var p = B[q];
                    if (p.term == "fall" && on(p.succ) && p.succ[0] == b.idx || p.term == "jcc" && p.succ[1] == b.idx) return true;
                }
                return false;
            }
            Set<long> @out = [];
            long j = blocks.Count - 2;
            while (j > 0 && empty(blocks[j])) {
                @out.Add(blocks[j].idx);
                j -= 1;
            }
            foreach (var b in blocks.Cut(1, -1))
                if (!@out.Has(b.idx) && empty(b) && !falls_in(b)) @out.Add(b.idx);
            return @out;
        }

        /// <summary>a block without statements whose only way on is a return block: a jump to it is that return (the source
        /// returned there; the compiler put the value's register move in a block of its own)</summary>
        // rcflow.py:742
        public Block? _ret_tail(Block t) {
            if (t.term is not ("fall" or "jmp") || t.succ.Count != 1 || on(block_stmts(t))) return null;
            var r = B.Get(t.succ[0]);
            if (r is null || !is_pure_ret(r)) return null;
            return r;
        }

        /// <summary>returns=merged: an empty block that only goes on to the exit stands for the exit</summary>
        // rcflow.py:752
        public Block _thru(Block t) => _xthru.Has(t.idx) ? B[_xret!.Value] : t;

        /// <summary>the statement for control leaving block b to block t when it is not the natural flow</summary>
        // rcflow.py:756
        public string jump(Block b, Block t, Ctx ctx) {
            t = _thru(t);
            if (is_pure_ret(t)) return ret_text(t, b);
            var r = opt["flow"] != "goto" ? _ret_tail(t) : null;
            if (r is not null) return ret_text(r, t);
            if (ctx.loop is var (_, m, kind, cont)) {
                if (pos[t.idx] == m + 1 && kind == "exit") return "break;";
                if (cont is not null && t.idx == cont) return "continue;";
            }
            labels.Add(t.idx);
            return Fmt.F("goto L_%x;", t.addr);
        }

        /// <summary>statements of order[lo:hi]; ctx: follow (position control reaches after the region), loop, skip</summary>
        // rcflow.py:773
        public Lst<string> seq(long lo, long hi, Ctx ctx) {
            Lst<string> @out = [];
            var order = this.order;
            long n = order.Count;
            long k = lo;
            bool goto_mode = opt["flow"] == "goto";
            while (k < hi) {
                var b = order[k];
                if (!goto_mode) {
                    if (loop_end(k, hi, ctx.skip) is long m) {
                        @out.Extend(loop(k, m, ctx));
                        k = m + 1;
                        continue;
                    }
                }
                if (labels.Has(b.idx) && k != ctx.nolabel) @out.Add(Fmt.F("L_%x:;", b.addr));
                if (is_pure_ret(b)) {
                    // reached by falling in from the block before it (jumps to it became returns at their source)
                    var prev = k > 0 ? order[k - 1] : null;
                    bool falls = prev is not null && prev.succ.Contains(b.idx) && (prev.term == "fall" || prev.term == "jcc" && prev.succ[1] == b.idx);
                    // the function's first block is reached by the call itself (a function that is only a return)
                    bool first = b.idx == fn.blocks[0].idx;
                    if (falls || first || labels.Has(b.idx) || _need_ret.Has(b.idx))
                        if (!(k == n - 1 && ret_ty is null)) @out.Add(ret_text(b, falls ? prev : null));
                    k += 1;
                    continue;
                }
                long bstart = @out.Count;
                @out.Extend(block_stmts(b));
                if (k == ctx.latch) {
                    k += 1;
                    continue;                                    // the loop statement prints this block's branch
                }
                string t = b.term;
                if (t == "jcc" && sw_guard.Has(b.idx)) {
                    k += 1;                                      // the bound check of the switch in the next block
                    continue;
                }
                if (t == "switch") @out.Extend(switch_text(b, ctx));
                else if (t == "jcc") {
                    var T = _thru(B[b.succ[0]]);
                    long tp = pos[T.idx];
                    bool done = false;
                    var lp = ctx.loop;
                    // a jump to the block behind the enclosing loop leaves the loop: the blocks up to there include
                    // the latch, so they are no `if` body (the jump is a `break`)
                    bool leaves = lp is not null && tp == lp.Value.m + 1;
                    long? tfol = null;
                    if (tp == ctx.follow && tp > hi && k + 1 < hi && !leaves && (T.idx == _xret || !_latch_in(ctx, k + 1, hi)))
                        // a jump to where control goes after this region anyway (the synthetic exit of returns=merged,
                        // or the code after the enclosing if / else): the rest of the region is the `if` body
                        (tp, tfol) = (hi, tp);
                    if (!goto_mode && !leaves && k + 1 < tp && tp <= hi && closed(k + 1, tp, k) && !_ret_differs(T, b, k + 1, tp)) {
                        var last = order[tp - 1];
                        long? e = null;
                        long? fol = null;
                        if (last.term == "jmp" && tp < hi) {
                            var E = _thru(B[last.succ[0]]);
                            long ep = pos[E.idx];
                            if (tp < ep && ep <= hi && !is_pure_ret(E) && closed(tp, ep, k) && !_enters(tp, ep, k + 1, tp)) e = fol = ep;
                            else if (ep == ctx.follow && ep >= hi && hi > tp && (E.idx == _xret || !(lp is not null && ep == lp.Value.m + 1)) &&
                                    closed(tp, hi, k) && !_enters(tp, hi, k + 1, tp))
                                // a `then` part that leaves for where control goes after the region anyway (the exit of
                                // returns=merged, or the code after the enclosing if / else) makes the rest of the
                                // region the `else`
                                (e, fol) = (hi, ep);
                        }
                        var sub = ctx with { latch = null, nolabel = null };
                        var cr = _case_range(b);
                        if (cr is not null && lp is not null) sub.loop = (lp.Value.k, lp.Value.m, "inner", lp.Value.cont);    // `break` would leave the switch
                        if (e is not null) {
                            sub.follow = fol!.Value;
                            var then = seq(k + 1, tp, sub);
                            var els = seq(tp, e.Value, sub);
                            if (cr is not null)
                                // the fall-through part (then) holds the cases after `ja`, the default after `jbe`
                                @out.Extend(cr.Value.cc == "a" ? _case_switch(cr.Value, then, els) : _case_switch(cr.Value, els, then));
                            else {
                                // site "asgjoin" (agent 5, census t41e 326-byte template): both arms end with the same
                                // constant assignment to one variable: written once after the if / else
                                string? tail = null;
                                if (on(then) && on(els) && then[-1] == els[-1] && re.match(@"^\w+ = [-\w.]+;$", then[-1]) is not null &&
                                        _LIT.Is(then[-1].SplitBy(" = ", 1)[1].Cut(null, -1)) && webname.Values.Contains(then[-1].SplitBy(" = ")[0])) {
                                    (string, Val) key = ("asgjoin", b.end - 1);
                                    sites[key] = $"if / else at ins {b.end - 1} whose arms end with `{then[-1]}`: once after the join";
                                    site_pos[key] = [b.end - 1];
                                    if (flip.Has(key)) {
                                        tail = then[-1];
                                        (then, els) = (then.Cut(null, -1), els.Cut(null, -1));
                                    }
                                }
                                @out.Add($"if ({jcond(b, true).Item1})");
                                @out.Add("{");
                                @out.Extend(then.Select(s => "    " + s));
                                @out.Add("}");
                                @out.Add("else");
                                @out.Add("{");
                                @out.Extend(els.Select(s => "    " + s));
                                @out.Add("}");
                                if (tail is not null) @out.Add(tail);
                            }
                            k = e.Value;
                        } else {
                            sub.follow = tfol is null ? tp : tfol.Value;
                            if (is_pure_ret(T)) _need_ret.Add(T.idx);              // the code after the `if` is this return
                            var then = seq(k + 1, tp, sub);
                            var sel = cr is null && !goto_mode ? _sel_form(b, @out, bstart, then, T, new(order.Cut(k + 1, tp).Select(x => x.idx))) : null;
                            if (sel is not null) @out = sel;
                            else if (cr is not null) @out.Extend(cr.Value.cc == "a" ? _case_switch(cr.Value, then, null) : _case_switch(cr.Value, [], then));
                            else {
                                @out.Add($"if ({jcond(b, true).Item1})");
                                @out.Add("{");
                                @out.Extend(then.Select(s => "    " + s));
                                @out.Add("}");
                            }
                            k = tp;
                        }
                        done = true;
                    }
                    if (done) continue;
                    if (tp != k + 1) {
                        var cr = goto_mode ? null : _case_range(b);
                        if (cr is not null) {
                            var sub = ctx with { };
                            if (lp is not null) sub.loop = (lp.Value.k, lp.Value.m, "inner", lp.Value.cont);
                            Lst<string> j = [jump(b, T, sub)];
                            // ja: the jump leaves for the default; jbe: the jump is what the cases do
                            @out.Extend(cr.Value.cc == "a" ? _case_switch(cr.Value, [], j) : _case_switch(cr.Value, j, null));
                        } else {
                            @out.Add($"if ({jcond(b).Item1})");
                            @out.Add("    " + jump(b, T, ctx));
                        }
                    }
                    // the fall-through successor is the next block in layout
                } else if (t == "jmp") {
                    var T = _thru(B[b.succ[0]]);
                    long tp = pos[T.idx];
                    if (is_pure_ret(T)) @out.Add(jump(b, T, ctx));
                    else if (tp == k + 1 || tp == ctx.follow && k == hi - 1) { }           // the natural flow
                    else @out.Add(jump(b, T, ctx));
                } else if (t is "ret" or "tail") {               // "tail": the block ends in a jump out of the function
                    var e = _retn(b)!;
                    if (e.retn.tail is not null && ret_ty is null) {
                        if (k != n - 1) @out.Add("return;");
                    } else if (!(k == n - 1 && ret_ty is null)) @out.Add(ret_text(b));
                }
                k += 1;
            }
            return @out;
        }

        /// <summary>the jump table dispatch at the end of block b as a switch statement: every case leaves with a jump (the
        /// case bodies follow in layout order under their labels), holes of the table go to the default</summary>
        // rcflow.py:937
        public Lst<string> switch_text(Block b, Ctx ctx) {
            V? e = null;
            foreach (var q in sem.eff[b.idx])
                if (q.op == "switch") e = q;
            if (e is null) throw new Unsupported("block without its switch");
            var sw = e.sw;
            var sub = ctx with { };
            if (ctx.loop is var (lk, lm, _, cont)) sub.loop = (lk, lm, "inner", cont);     // `break` would leave the switch, not the loop
            var idx = e.a[0];
            while (idx.op is "zext" or "sext" && idx.a[0].w == 32) idx = idx.a[0];         // the table is indexed with the widened switch value
            var t = ex(idx, null, true);
            if (t.Item2[0] != "i") throw new Unsupported("switch on a float");
            long? guard = sw_fold.TryGet(b.idx, out long g) ? g : null;
            long? dflt = guard is not null ? sw.@default : null;
            Dict<long, Lst<long>> groups = new();
            foreach (var (v, tgt) in enumerate(sw.targets)) {
                if (dflt is not null && tgt == dflt) continue;
                groups.SetDefault(tgt, () => []).Add(v);
            }
            Lst<string> @out = [$"switch ({t.Item1})", "{"];
            foreach (var (tgt, vals) in groups.Items) {
                @out.Add(" ".Join(vals.Select(v => $"case {v}:")));
                @out.Add("    " + jump(b, B[fn.first[tgt]], sub));
            }
            @out.Add("default:");
            if (dflt is not null) @out.Add("    " + jump(B[guard!.Value], B[fn.first[dflt.Value]], sub));
            else @out.Add("    __assume(0);");                   // no bound check in the game: the default is unreachable
            @out.Add("}");
            return @out;
        }

        /// <summary>True when T is a return block that returns another value from b's jump than from the region's fall into
        /// it: then `if (c) return x;` is the only form</summary>
        // rcflow.py:976
        public bool _ret_differs(Block T, Block b, long lo, long hi) {
            if (!is_pure_ret(T) || !retphi.Has(T.idx)) return false;
            return true;
        }

        /// <summary>does order[lo:hi] hold the latch of the enclosing loop (its branch is printed by the loop statement)</summary>
        // rcflow.py:984
        public static bool _latch_in(Ctx ctx, long lo, long hi) {
            var lt = ctx.latch;
            var lp = ctx.loop;
            return lt is not null && lo <= lt && lt < hi || lp is not null && lo <= lp.Value.m && lp.Value.m < hi;
        }

        /// <summary>does a block of order[a:e] other than its last one jump into order[lo:hi]</summary>
        // rcflow.py:990
        public bool _enters(long lo, long hi, long a, long e) {
            foreach (long k in range(a, e - 1))
                foreach (long s in order[k].succ)
                    if (lo <= pos[s] && pos[s] < hi) return true;
            return false;
        }

        // rcflow.py:998
        public Lst<string> loop(long k, long m, Ctx ctx) {
            var order = this.order;
            var (head, latch) = (order[k], order[m]);
            var sub = ctx with { skip = ctx.skip | new Set<(long, long)> { (k, m) }, follow = m + 1, latch = m, depth = ctx.depth + 1, nolabel = k };
            Lst<string> @out = [];
            if (labels.Has(head.idx)) @out.Add(Fmt.F("L_%x:;", head.addr));
            if (latch.term == "jcc" && latch.succ[0] == head.idx) {
                bool only_cond = !on(items[latch.idx]);
                sub.loop = (k, m, "exit", only_cond && m != k ? latch.idx : null);
                var body = seq(k, m + 1, sub);
                @out.Add("do");
                @out.Add("{");
                @out.Extend(body.Select(s => "    " + s));
                @out.Add($"}} while ({jcond(latch).Item1});");
                return @out;
            }
            if (latch.term == "jmp" && latch.succ[0] == head.idx) {
                sub.loop = (k, m, "exit", head.idx);
                var body = seq(k, m + 1, sub);
                @out.Add("for (;;)");
                @out.Add("{");
                @out.Extend(body.Select(s => "    " + s));
                @out.Add("}");
                return @out;
            }
            throw new Unsupported($"loop latch {latch.term}");
        }

        // ================================================================== text
        // rcflow.py:1030
        public string text() {
            var fn = this.fn;
            _xret = xret;
            _xthru = _xret is not null ? _exit_thru() : [];
            var ri = ret_init_blocks;
            if (on(ri) && !all(ri.Keys, q => _xthru.Has(q))) {
                // the initial value helps only where all the paths that leave it drop out of the structure
                foreach (var (q, its) in ri.Items) items[q] = its;
                ret_init = null;
                ret_init_blocks = null;
                _xthru = _exit_thru();
            }
            order = new(fn.blocks.Where(b => !_xthru.Has(b.idx)));
            pos = new(enumerate(order).Select(q => (q.x.idx, q.i)));
            foreach (long i in _xthru) pos[i] = pos[_xret!.Value];                         // a jump to an empty exit block is a jump to the exit
            lname = new();
            param_mem = [];
            _skip_first = [];
            _need_ret = [];
            _setup_names();
            var pcopy = _param_copies();
            _ret_ctype();
            _sc = new();
            n_sc = _sc_collapse(opt.Get("conds") == "compound");
            var ctx = new Ctx { follow = order.Count, loop = null, skip = [], latch = null, depth = 0 };
            var notes0 = list(notes);
            // returns=merged: the result variable starts with the constant most return paths leave (rcdec._merge_init)
            var init = ret_init is not null ? stmt(ret_init) : null;
            seq(0, order.Count, ctx);                            // first pass: labels, declarations
            notes = notes0;
            var body = seq(0, order.Count, ctx);
            if (opt["tails"] == "merge") body = _merge_tails(body, true);
            if (on(init)) body = [init, .. body];
            body = [.. pcopy.Select(q => $"{q.Item2} = {pname[q.Item1]};"), .. body];
            // return statements printed (rcdec._plans offers returns=merged only where there are two or more)
            n_returns = sum(body, s => re.findall(@"\breturn\b", s).Count);
            Lst<string> L = ["#include \"f4_common.h\""];
            if (need_intrin) L.Add("#include <intrin.h>");
            if (need_xmm) L.Add(need_xmm2 ? "#include <emmintrin.h>" : "#include <xmmintrin.h>");
            if (need_math) L.Add("#include <math.h>");
            L.Add("");
            foreach (long va in sorted(globals.Keys)) {
                var g = globals[va];
                L.Add($"extern {(tls_vars.Has(g.va) ? "__declspec(thread) " : "")}{(g.ty is not null ? tname(g.ty) : "char")} {g.name};");
            }
            foreach (long va in sorted(callees.Keys)) {
                var c = callees[va];
                L.Add($"extern \"C\" {(c.noreturn ? "__declspec(noreturn) " : "")}{(c.ret is not null ? tname(c.ret) : "void")} {c.name}({", ".Join(c.@params.Select(p => tname(p)))});");
            }
            L.Add("");
            string ps = ", ".Join(range(@params.Count).Select(i => $"{tname(pty[i])} {pname[i]}"));
            L.Add($"{(ret_ty is not null ? tname(ret_cty!) : "void")} FUN_{x(this.va)}({ps})");
            L.Add("{");
            (body, var inner) = _scope_objects(body);
            foreach (long off in sorted(lname.Keys))
                if (!lname[off].StartsWith("a") && !inner.Has(off)) L.Add($"    {_local_decl(off)};");
            foreach (var (_, name, ty, wrapped) in sorted(decl_order, d => (d.Item1, d.Item2))) {
                string T = boolvars.Has(name) ? "bool" : tname(ty);
                L.Add(wrapped ? $"    struct {{ {T} v; }} {name};" : $"    {T} {name};");
            }
            if (undef_used) L.Add("    __int64 rc_undef;");
            L.Extend(body.Select(s => "    " + s));
            L.Add("}");
            return "\n".Join(L) + "\n";
        }

        /// <summary>[start, end) line ranges of the statements at the outer level of body (a compound statement with its
        /// header, its block and its `else` parts is one range)</summary>
        // rcflow.py:1103
        public static Lst<(long, long)> _stmt_groups(Lst<string> body) {
            long n = body.Count;
            Lst<(long, long)> groups = [];
            long i = 0;

            long block(long i) {
                long depth = 0;
                while (i < n) {
                    if (body[i] == "{") depth += 1;
                    else if (body[i].StartsWith("}")) depth -= 1;
                    i += 1;
                    if (depth == 0) break;
                }
                return i;
            }

            while (i < n) {
                long start = i;
                while (true) {
                    if (i + 1 < n && body[i] != "{" && body[i + 1] == "{") i = block(i + 1);
                    else if (body[i] == "{") i = block(i);
                    else if (i + 1 < n && body[i + 1].StartsWith("    ") && !body[i].EndsWith(";")) i += 2;                 // a header with one indented statement
                    else i += 1;
                    if (i < n && body[i] == "else") {
                        i += 1;
                        continue;
                    }
                    break;
                }
                groups.Add((start, min(i, n)));
            }
            return groups;
        }

        /// <summary>The compiler makes no tail jump (a call in return position turned into `jmp`) while a frame object whose
        /// address was handed out is still in scope; an object declared in a block that has closed does not count
        /// (compiled probes t_open / t_closed / t_branch / t_branch2). So when the game leaves through a tail jump,
        /// every frame object is declared in a block around the statements that use it.
        /// -> (body, {frame offset: True} of the objects declared in such a block)</summary>
        // rcflow.py:1140
        public (Lst<string>, Dict<long, bool>) _scope_objects(Lst<string> body) {
            if (opt["scope"] != "block" || !any(fn.blocks, b => b.term == "tail")) return (body, new());
            Lst<(long, string)> objs = new(sorted(lname.Keys).Where(off => !lname[off].StartsWith("a")).Select(off => (off, lname[off])));
            if (!on(objs)) return (body, new());
            var groups = _stmt_groups(body);
            Lst<(long, long, Lst<long>)> spans = [];
            foreach (var (off, name) in objs) {
                var pat = re.compile($"(?<![A-Za-z0-9_]){re.escape(name)}(?![A-Za-z0-9_])");
                Lst<long> hit = new(enumerate(groups).Where(q => any(body.Cut(q.x.Item1, q.x.Item2), s => pat.Has(s))).Select(q => q.i));
                if (on(hit)) spans.Add((hit[0], hit[-1], [off]));
            }
            if (!on(spans)) return (body, new());
            spans.Sort();
            Lst<(long, long, Lst<long>)> merged = [spans[0]];
            foreach (var s in spans.Cut(1)) {
                var top = merged[-1];
                if (s.Item1 <= top.Item2) merged[-1] = (top.Item1, max(top.Item2, s.Item2), top.Item3 + s.Item3);
                else merged.Add(s);
            }
            merged = new(merged.Where(m => m.Item2 < groups.Count - 1));                   // something must follow the block
            if (!on(merged)) return (body, new());
            Lst<string> @out = []; Dict<long, bool> inner = new(); long g = 0;
            foreach (var (first, last, offs) in merged) {
                if (first > g) @out.Extend(body.Cut(groups[g].Item1, groups[first].Item1));
                @out.Add("{");
                foreach (long off in sorted(offs)) {
                    @out.Add($"    {_local_decl(off)};");
                    inner[off] = true;
                }
                @out.Extend(body.Cut(groups[first].Item1, groups[last].Item2).Select(s => "    " + s));
                @out.Add("}");
                g = last + 1;
            }
            if (g < groups.Count) @out.Extend(body.Cut(groups[g].Item1));
            notes.Add($"frame objects declared in {merged.Count} closed block(s): the function leaves through a tail jump");
            return (@out, inner);
        }

        /// <summary>The compiler copies the tail of the function (one or two IR instructions ahead of the exit) into the
        /// blocks that jump to it. It does so behind the global optimizer and ahead of the register allocator
        /// (FgEarlyTailDup in the decompiled c2: at most 2 counted tuples, predecessors x tuples &lt;= 8). Read back as
        /// two source statements the copies are optimized apart (a constant known from the branch condition goes
        /// into one of them), so equal tails of an `if` arm and of the code behind the `if` are written once.</summary>
        // rcflow.py:1187
        public Lst<string> _merge_tails(Lst<string> lines, bool top) {
            var @out = list(lines);
            long i = 0;
            while (i < @out.Count) {
                if (@out[i] == "{") {
                    long j = i + 1;
                    while (j < @out.Count && @out[j] != "}") j += 1;
                    if (j < @out.Count && all(@out.Cut(i + 1, j), s => s.StartsWith("    "))) {
                        var inner = _merge_tails(new(@out.Cut(i + 1, j).Select(s => s.Cut(4))), false);
                        @out.SetCut(i + 1, j, inner.Select(s => "    " + s));
                        j = i + 1 + inner.Count;
                    }
                    i = j + 1;
                    continue;
                }
                i += 1;
            }
            bool changed = true;
            while (changed) {
                changed = false;
                foreach (long i1 in range(@out.Count - 2)) {
                    if (!(@out[i1].StartsWith("if (") && @out[i1 + 1] == "{")) continue;
                    long j = i1 + 2;
                    while (j < @out.Count && @out[j] != "}") j += 1;
                    if (j >= @out.Count || j + 1 < @out.Count && @out[j + 1] == "else") continue;
                    Lst<string> then = new(@out.Cut(i1 + 2, j).Select(s => s.Cut(4)));
                    long n = _common_tail(then, @out.Cut(j + 1), top);
                    if (n != 0) {
                        @out.SetCut(i1 + 2, j, then.Cut(null, then.Count - n).Select(s => "    " + s));
                        notes.Add($"tail merged behind the if at line {i1} ({n} lines)");
                        changed = true;
                        break;
                    }
                }
            }
            return @out;
        }

        // rcflow.py:1228
        public static bool _small_tail(Lst<string> lines) {
            Lst<string> body = new(lines.Where(s => !s.StartsWith("return")));
            // a bare `return x;` counts too: written twice, the copy in the arm takes the constant its branch
            // condition gives x (`or eax, -1` for the game's `mov eax, edi`); 3 functions exact with it, none without
            return body.Count <= 2 && all(body, s => s.EndsWith(";") && !s.StartsWith(
                "{", "}", "if ", "L_", "goto ", "for ", "while ", "do", "switch ", "else", "case ", "break", "continue",
                " "));
        }

        /// <summary>number of lines at the end of the arm that repeat all the code behind the `if` (0: none)</summary>
        // rcflow.py:1236
        public long _common_tail(Lst<string> then, Lst<string> rest, bool top) {
            if (!on(then) || !then[-1].StartsWith("return")) return 0;
            long m = rest.Count;
            if (m != 0 && rest[-1].StartsWith("return")) return m < then.Count && then.Cut(-m) == rest && _small_tail(rest) ? m : 0;
            if (top && m != 0 && then[-1] == "return;" && then.Count > m + 1 && then.Cut(-(m + 1), -1) == rest && _small_tail(rest))
                return m + 1;                                    // a void function: the code behind the `if` ends it
            return 0;
        }

        // rcflow.py:1248
        public void _ret_ctype() {
            var rt = ret_ty;
            if (rt is null) ret_cty = null;
            else if (rt[0] == "f") ret_cty = new("f", rt[1]);
            else if (rt[0] == "p") ret_cty = new("i", 64, true);
            else {
                long w = rt[1].IsNone ? 0 : (long)rt[1];
                if (w == 0) {
                    foreach (var e in rets) {
                        var v = e.retn.val;
                        if (v is not null && v.t == "i") w = max(w, v.w);
                    }
                    w = w != 0 ? w : 64;
                }
                var s = rt[2];
                if (s.IsNone) s = w != 8;
                ret_cty = new("i", w, s);
            }
        }

        // rcflow.py:1270
        public string _local_decl(long off) {
            var o = _obj(off)!;
            var (lo, hi) = ((long)o[0], (long)o[1]);
            string name = lname[off];
            long size = hi - lo;
            // element type from the accesses inside the object
            long ew = 1; bool? fl = null; bool vec = false;
            foreach (var v in live.Values) {
                if (v.op is not ("load" or "store")) continue;
                var a = v.a[0];
                var @base = a.op == "stk" ? a : a.op == "ea" && on(a.x[0]) ? core(a.a[0]) : null;
                if (@base is null || @base.op != "stk" || !(lo <= (long)@base.x && (long)@base.x < hi)) continue;
                ew = max(ew, fdiv(v.w, 8));
                fl = fl is null ? v.t == "f" : fl.Value && v.t == "f";
                vec = vec || v.t == "v";
            }
            var pt = on(o[3]) ? rcsig.parse_type(" ".Join(((string)o[3]).Words().Cut(null, -1))) : new Tup("?");
            if (pt is not null && (pt[0] == "i" || pt[0] == "f") && fdiv((long)pt[1], 8) == size) return $"{tname(pt[0] == "f" ? pt : new("i", pt[1], pt[2]))} {name}";
            if (pt is not null && pt[0] == "p" && size == 8) return $"__int64 {name}";
            string et;
            if (vec || ew == 16) {
                need_xmm = true;
                (et, ew) = ("__m128", 16);
            } else if (fl == true && ew == 4) et = "float";
            else if (fl == true && ew == 8) et = "double";
            else {
                if (ew is not (1 or 2 or 4 or 8)) ew = 8;
                et = ew != 1 ? rcemit.ITYPE[(ew * 8, ew != 1)] : "char";
            }
            long n = max(1, -fdiv(-size, ew));
            return $"{et} {name}{(n > 1 ? $"[{n}]" : "")}";
        }
    }
}
