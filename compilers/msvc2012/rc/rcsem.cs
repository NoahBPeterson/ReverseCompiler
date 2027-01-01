/// <summary>Own semantics of the instruction subset cl 17.00 emits, as an SSA VALUE graph (no third-party lifter).
///
/// Each basic block is executed symbolically over locations (16 general registers, 16 xmm registers, the flags, scalar
/// stack slots). A register-to-register mov, a spill store and its reload create NO value: the location is bound to
/// the value it copies, so the compiler's transfers (parameter entry transfer, argument setup, return setup,
/// two-address copies, spills, callee-saved saves) disappear by construction and only values remain. Values that
/// differ at a join become phi nodes (the only place where a source-level variable with several assignments shows).
///
/// An instruction this module cannot model raises rcfn.Unsupported("&lt;mnemonic>"): reported, never guessed.</summary>
public static partial class rcsem {
    /// <summary>set by rcdec for the lifter: an unknown instruction leaves an unknown value instead of ending the reading</summary>
    public static bool LAX;

    /// <summary>a value (or an effect: eff=True) of the graph.
    /// op    const init undef ent phi part rd rdx stk ga ea load trunc zext sext add sub mul and or xor shl shr sar
    ///       rol ror neg not flags cond select call ret store jcc retn ilock intrin fadd fsub fmul fdiv fsqrt fmin fmax
    ///       fneg fabs i2f f2i f2f fconst movd fbits div mod udiv umod ...
    /// a     argument values;  w  width in bits;  t  'i' integer, 'f' float (w 32/64), 'v' 128-bit, 'fl' flags
    /// x     op-specific data;  ins  index of the defining instruction (position)</summary>
    // rcsem.py:23
    public partial class V : IRepr {
        /// <summary>number of values made so far in this process: the ids go on over all functions</summary>
        public static long _n;
        public string op, t; public Lst<V> a; public long w;
        /// <summary>const: long or Int, unsigned; stk (offset), ga (address), movd (width): long; ent, phi: Tup (block, location); ea: Tup (has a base, has an index, scale, displacement);
        /// fconst: Tup (Bytes, address or None); vop: Tup (intrinsic, immediate or None, kinds of the operands, domain of the operands, of the result); vint: Tup of 3; repstr: Tup of 2;
        /// call: CallX; retn: RetX; switch: rcfn.Switch; undef: Tup, string or None; all others: string or None</summary>
        [As(typeof(CallX), typeof(RetX), typeof(rcfn.Switch))] public Val x;
        public long? ins; public bool eff; public long? blk;
        /// <summary>scalar written to the low element of an xmm register: ["lo", register value before]
        /// or ["mask", value before, intrinsic, 16 mask bytes, address] (whole-register operation)</summary>
        public Lst<Val>? up;
        public long id;

        // rcsem.py:33
        public V(string op, Lst<V>? a = null, long w = 64, string t = "i", Val x = default, long? ins = null, bool eff = false, long? blk = null) {
            (this.op, this.a, this.w, this.t, this.x, this.ins, this.eff, this.blk) = (op, a is null ? [] : a.Copy(), w, t, x, ins, eff, blk);
            _n += 1;
            id = _n;
        }
        // rcsem.py:39
        public string Repr() => F("%s#%d%s:%s%d", op, id, !x.IsNone && op is "const" or "init" or "ent" or "stk" or "ga" or "cond" or "flags" or "ret" or "ilock" or "intrin" or "phi" ? F("(%s)", x) : "", t, w);
        public override string ToString() => Repr();
        public static implicit operator Val(V? v) => Val.Of(v);
        // the kinds of x under their own names
        public CallX call => x.As<CallX>()!;
        public RetX retn => x.As<RetX>()!;
        public rcfn.Switch sw => x.As<rcfn.Switch>()!;
    }
    // rcsem.py:44
    public static Int mask(long w) => w < 0 ? throw new ValueError("negative shift count") : Py.mask(w);
    // rcsem.py:48
    public static V @const(Int val, long w, long? ins = null, string t = "i") => new("const", null, w, t, t == "i" ? val & mask(w) : val, ins);
    public static V @const(Val val, long w, long? ins = null, string t = "i") => t == "i" ? @const((Int)val, w, ins) : new("const", null, w, t, val, ins);
    /// <summary>signed value of an integer constant node</summary>
    // rcsem.py:52
    public static long sval(V v) {
        var x = (Int)v.x;
        return (long)(shr(x, v.w - 1) != 0 ? x - shl(1, v.w) : x);
    }
    // rcsem.py:58
    public static bool is_const(V v, Int? val = null) => v.op == "const" && v.t == "i" && (val is not Int z || (Int)v.x == (z & mask(v.w)));

    /// <summary>`a, b = o` of a list of operands: ValueError when there are not two</summary>
    static (rcfn.Op, rcfn.Op) two(Lst<rcfn.Op> o) => o.Count == 2 ? (o[0], o[1]) : throw new ValueError(o.Count > 2 ? "too many values to unpack (expected 2)" : $"not enough values to unpack (expected 2, got {o.Count})");
    static (rcfn.Op, rcfn.Op, rcfn.Op) three(Lst<rcfn.Op> o) => o.Count == 3 ? (o[0], o[1], o[2]) : throw new ValueError(o.Count > 3 ? "too many values to unpack (expected 3)" : $"not enough values to unpack (expected 3, got {o.Count})");
    /// <summary>is the register an xmm register (`str(o.reg).startswith("xmm")`)</summary>
    static bool isxmm(string? reg) => reg is not null && reg.StartsWith("xmm");
    /// <summary>a location in the frame as a key of Sem.st: ("s", offset from the stack pointer at the entry)</summary>
    static Val slot(long off) => new Tup("s", off);

    /// <summary>order of the entries [from, to, name or None, type or None] of Sem.objs: the first elements that differ decide, a missing text has no order against a text</summary>
    sealed class Entry(Lst<Val> o) : IComparable<Entry> {
        readonly Lst<Val> o = o;
        public int CompareTo(Entry? e) {
            for (long i = 0; i < o.Count && i < e!.o.Count; i++) if (o[i] != e.o[i]) return o[i].CompareTo(e.o[i]);
            return o.Count.CompareTo(e!.o.Count);
        }
    }

    // rcsem.py:62
    public partial class Sem {
        /// <summary>agent 6 (site fglob): read-only float addresses read as global variables</summary>
        public Set<long> fglob;
        /// <summary>read-only float address -> instructions that read it (site fglob)</summary>
        public Dict<long, Set<long>> fconst_reads = new();
        /// <summary>frame offsets the caller wants read as plain scalars (see vol_seen)</summary>
        public Set<long> novol;
        /// <summary>frame offset -> (bytes, store ins, load ins): slots kept in memory</summary>
        public Dict<long, (long, long, long)> vol_seen = new();
        /// <summary>the ones read as volatile objects</summary>
        public Set<long> volslots = [];
        /// <summary>(register value, width, instruction) of every `mov reg, reg`: rcdec._widths</summary>
        public Lst<(V, long, long)> copies = [];
        /// <summary>instruction of a `movzx reg, reg` -> the source register's value before it</summary>
        public Dict<long, V> zxsrc = new();
        public rcfn.Fn fn;
        /// <summary>the record of the function in the debug file, empty when there is none</summary>
        [As(typeof(Obj))] public Obj sk;
        /// <summary>frame offset -> size the caller wants for the object there</summary>
        public Dict<long, long> objsize;
        /// <summary>frame offset -> (size taken, other sizes worth trying, instruction indexes)</summary>
        public Dict<long, (long, Lst<long>, Lst<Val>)> obj_alt = new();
        /// <summary>block idx -> state at exit</summary>
        public Dict<long, Dict<Val, V>> @out = new();
        /// <summary>(block idx, loc) -> the 'ent' placeholder</summary>
        public Dict<(long, Val), V> entry = new();
        /// <summary>block idx -> effects in instruction order</summary>
        public Dict<long, Lst<V>> eff = new();
        public Lst<(long, long)> rdata;
        public Lst<string> notes = [];
        public Dict<long, V> sw_idx = new();
        /// <summary>id of a slot read node -> instruction that wrote the slot in its block</summary>
        public Dict<long, long?> slot_w = new();
        /// <summary>instruction -> registers that hold a stack address in front of it and their offsets (_aliases)</summary>
        public Dict<long, Dict<string, long>> alias_at = null!;
        public long? fp;
        /// <summary>accesses to the frame: (offset, bytes, kind r w lea idx, instruction)</summary>
        public Lst<(long, long, string, long)> acc = null!;
        /// <summary>home slot -> number of the parameter stored there</summary>
        public Dict<long, long> homes = null!;
        /// <summary>locals of the debug file: (offset, size, name, type)</summary>
        public Lst<(long, long, string?, string?)> pdb_locals = null!;
        /// <summary>slots of saved registers</summary>
        public Set<long> saves = null!;
        /// <summary>objects in the frame: [from, to, name or None, type or None]</summary>
        public Lst<Lst<Val>> objs = null!;
        /// <summary>outgoing argument slots: scalar slots above the callee home area that are only written</summary>
        public Lst<long> argslots = null!;
        // the block being run
        public rcfn.Block b = null!;
        /// <summary>location (register, "fl", ("s", offset)) -> value</summary>
        public Dict<Val, V> st = null!;
        /// <summary>location -> index of the instruction that wrote it last in this block</summary>
        public Dict<Val, long> wr = null!;
        /// <summary>xmm registers whose upper elements are zero (scalar load in this block)</summary>
        public Set<string> xclean = null!;
        /// <summary>the stack pointer relative to the entry, None: unknown</summary>
        public long? cur_rsp;
        /// <summary>(load node, register, instruction, block) of every `mov reg, [mem]`; None in front of the first block</summary>
        public Lst<(V, string, long, long)> movloads = null!;
        /// <summary>the instruction being run</summary>
        public long k;
        /// <summary>block idx -> wr at its end</summary>
        public Dict<long, Dict<Val, long>> writers = null!;

        // rcsem.py:63
        public Sem(rcfn.Fn fn, [As(typeof(Obj))] Obj? sk = null, Dict<long, long>? objsize = null, Set<long>? novol = null, Set<long>? fglob = null) {
            this.fglob = new(fglob ?? []);
            this.novol = new(novol ?? []);
            this.fn = fn;
            this.sk = on(sk) ? sk : new();
            this.objsize = on(objsize) ? objsize : new();
            rdata = new(fn.im.secs.Where(s => s.Item1 == ".rdata").Select(s => { var (_, r, v, _, z) = s; return (r, r + max(v, z)); }));
            _prepass();
            foreach (var b in fn.blocks) _run(b);
        }

        // ------------------------------------------------------------------ frame
        /// <summary>registers that hold a stack address (a frame register, `mov r11, rsp` of a prologue, the epilogue's
        /// `lea r11, [rsp+k]`): forward dataflow over the blocks, reg -> offset relative to the entry rsp, kept per
        /// instruction in self.alias_at</summary>
        // rcsem.py:87
        public void _aliases() {
            var ins = fn.ins;
            var B = fn.blocks.ToDict(b => b.idx, b => b);
            long first = fn.blocks[0].idx;
            Dict<long, Dict<string, long>> IN = new() { [first] = new() };
            Lst<long> work = [first];
            Dict<long, Dict<string, long>> at = new();
            while (on(work)) {
                long bi = work.Pop();
                var b = B[bi];
                var st = IN[bi].Copy();
                foreach (long k in range(b.start, b.end)) {
                    var x = ins[k];
                    at[k] = st.Copy();
                    long? r = fn.rsp.Get(k);
                    var o = x.ops;
                    string mn = x.mn;
                    if (mn == "mov" && o.Count == 2 && o[0].k == "r" && o[0].w == 64 && o[1].k == "r") {
                        if (o[0].reg == "rsp") { }
                        else if (o[1].reg == "rsp" && r is not null) st[o[0].reg!] = r.Value;
                        else if (st.Has(o[1].reg!)) st[o[0].reg!] = st[o[1].reg!];
                        else st.Pop(o[0].reg!, 0);
                    } else if (mn == "lea" && o[0].w == 64 && o[1].index is null && o[1].@base == "rsp" && r is not null) {
                        if (o[0].reg != "rsp") st[o[0].reg!] = r.Value + o[1].disp;
                    } else if (mn == "lea" && o[0].w == 64 && o[1].index is null && st.Has(o[1].@base!)) {
                        if (o[0].reg != "rsp") st[o[0].reg!] = st[o[1].@base!] + o[1].disp;
                    } else if (mn == "call") {
                        var KP = rcfn.kept(fn.ins, k, o.Count == 1 && o[0].k == "i" ? o[0].val : null);
                        foreach (var v in rcfn.VOLATILE) if (KP is null || !KP.Contains(v)) st.Pop(v, 0);
                    } else if (mn == "pop") {
                        st.Pop(o[0].reg!, 0);
                    } else if (mn is "mul" or "imul" or "div" or "idiv" or "cdq" or "cqo" or "cmpxchg" or "xadd" or "xchg" or "rdtsc") {
                        st.Pop("rax", 0);
                        st.Pop("rdx", 0);
                        foreach (var q in o) if (q.k == "r") st.Pop(q.reg!, 0);
                    } else if (on(o) && o[0].k == "r" && mn is not ("cmp" or "test" or "push" or "comiss" or "ucomiss" or "comisd" or "ucomisd" or "bt")) {
                        st.Pop(o[0].reg!, 0);
                    }
                }
                foreach (long sidx in b.succ) {
                    if (!IN.Has(sidx)) {
                        IN[sidx] = st.Copy();
                        work.Add(sidx);
                    } else {
                        Dict<string, long> @new = new(IN[sidx].Items.Where(q => st.TryGet(q.k, out long v) && v == q.v));
                        if (@new != IN[sidx]) {
                            IN[sidx] = @new;
                            work.Add(sidx);
                        }
                    }
                }
            }
            alias_at = at;
        }

        /// <summary>self.alias_at.get(k, {}).get(reg)</summary>
        long? alias(long k, string? reg) => alias_at.TryGet(k, out var d) && d.TryGet(reg!, out long v) ? v : null;

        /// <summary>entry-relative offset of memory operand o's base at instruction k when it is a stack address</summary>
        // rcsem.py:148
        public long? _base_off(long k, rcfn.Op o) {
            if (o.@base == "rsp") return fn.rsp.Get(k);
            return alias(k, o.@base);
        }

        static bool compares(string mn) => mn is "cmp" or "test" or "push" or "comiss" or "ucomiss" or "comisd" or "ucomisd";
        static bool moves(string mn) => mn is "mov" or "movss" or "movsd" or "movaps" or "movups" or "movdqa" or "movdqu" or "movq" or "movd" or "movapd" or "movupd";

        // rcsem.py:155
        public void _prepass() {
            var ins = fn.ins;
            long body = fn.body_rsp();
            _aliases();
            var b0 = fn.blocks[0];
            fp = null;
            // accesses
            Lst<(long, long, string, long)> acc = [];      // (off, bytes, kind, ins)
            Set<long> taken = [], reach = [];
            foreach (var b in fn.blocks) reach.Update(range(b.start, b.end));
            var order = sorted(reach);
            foreach (long k in order) {
                var x = ins[k];
                foreach (var (n, o) in enumerate(x.ops)) {
                    if (o.k != "m" || o.@base is null or "rip") continue;
                    if (_base_off(k, o) is not long sb) continue;
                    long off = sb + o.disp;
                    if (x.mn == "lea") {
                        string? d = x.ops[0].reg;
                        if (d == "rsp" || o.index is null && _frame_alias(k, d)) continue;
                        taken.Add(off);
                        acc.Add((off, 0, "lea", k));
                    } else if (on(o.index)) {
                        taken.Add(off);
                        acc.Add((off, fdiv(o.w, 8), "idx", k));
                    } else {
                        bool wr = n == 0 && moves(x.mn) || x.mn.StartsWith("set");
                        acc.Add((off, fdiv(o.w, 8), wr ? "w" : "r", k));
                    }
                }
                if (x.mn == "mov" && x.ops.Count == 2 && x.ops[1].k == "r" && x.ops[0].k == "r" && x.ops[0].reg != "rsp") {
                    // a stack address copied into a register that is not a frame alias escapes too
                    string? src = x.ops[1].reg;
                    long? sb = src == "rsp" ? fn.rsp.Get(k) : alias(k, src);
                    if (sb is long s && !_frame_alias(k, x.ops[0].reg)) {
                        taken.Add(s);
                        acc.Add((s, 0, "lea", k));
                    }
                }
            }
            this.acc = acc;
            // PDB locals (dev build; frame offsets hold when the function is instruction-identical: tier high)
            Lst<(long, long, string?, string?)> pl = [];
            if (sk.Get("tier") == "high")
                foreach (var l_ in sk.Get("locals").As<Lst<Val>>() ?? []) {
                    var l = l_.As<Obj>()!;
                    string fr = l.StrOr("frame") ?? "";
                    long off;
                    try {
                        if (fr.StartsWith("rsp")) off = body + int64(on(fr.Cut(3)) ? fr.Cut(3) : "0", 16);
                        else continue;
                    }
                    catch (Exception e) when (isValue(e)) { continue; }
                    pl.Add((off, l.Long("size", 0), l.StrOr("name"), l.StrOr("type")));
                }
            // parameter homes: the incoming register of parameter i stored to its own home slot before the first call
            Dict<long, long> homes = new();
            Set<string> written = [];                      // registers that no longer hold their incoming value
            foreach (long k in range(b0.start, b0.end)) {
                var x = ins[k];
                if (x.mn == "call") {
                    if (fn.chkstk.Has(k)) continue;
                    break;
                }
                if (on(x.ops) && x.ops[0].k == "r" && !compares(x.mn)) {
                    written.Add(x.ops[0].reg!);
                    continue;
                }
                if (x.ops.Count != 2 || x.ops[0].k != "m" || x.ops[1].k != "r" || on(x.ops[0].index)) continue;
                if (written.Has(x.ops[1].reg!)) continue;
                if (_base_off(k, x.ops[0]) is not long sb) continue;
                long off = sb + x.ops[0].disp;
                string? reg = x.ops[1].reg;
                if (off >= 8 && mod(off - 8, 8) == 0 && fdiv(off - 8, 8) < 4) {
                    long i = fdiv(off - 8, 8);
                    // the compiler homes a parameter in the prologue, before it sets the frame up. The same store
                    // behind the prologue is an assignment to a local that it put into the parameter's unused home
                    // slot (`T copy = a1; f(&copy);`, a class passed on by value)
                    if (fn.prolog_end > fn.va && x.addr >= fn.prolog_end) continue;
                    if (x.mn == "mov" && reg == rcfn.ARG_G[i] || x.mn is "movss" or "movsd" && reg == rcfn.ARG_X[i]) homes[off] = i;
                }
            }
            this.homes = homes;
            // the leading PDB entries at entry+8, +0x10 ... are the parameters' homes: locals only when really homed
            long lead = 0;
            while (lead < pl.Count && pl[lead].Item1 == 8 + 8 * lead) lead += 1;
            pl = new(enumerate(pl).Where(q => q.i >= lead || homes.Has(q.x.Item1)).Select(q => q.x));
            pdb_locals = pl;
            // save slots: a callee-saved register stored to a slot in the prologue, or stored and loaded back
            Set<long> saves = [];
            Set<(long, string)> st = [], ld = [], pro = [];
            foreach (long k in order) {
                var x = ins[k];
                if (x.ops.Count != 2 || x.mn is not ("mov" or "movaps" or "movdqa")) continue;
                var (d, sr) = (x.ops[0], x.ops[1]);
                if (d.k == "m" && sr.k == "r" && !on(d.index) && rcfn.SAVED.Contains(sr.reg!)) {
                    if (_base_off(k, d) is long sb) {
                        st.Add((sb + d.disp, sr.reg!));
                        if (x.addr < fn.prolog_end) pro.Add((sb + d.disp, sr.reg!));
                    }
                } else if (d.k == "r" && sr.k == "m" && !on(sr.index) && rcfn.SAVED.Contains(d.reg!)) {
                    if (_base_off(k, sr) is long sb) ld.Add((sb + sr.disp, d.reg!));
                }
            }
            foreach (var (off, reg) in st) if (ld.Has((off, reg)) || pro.Has((off, reg))) saves.Add(off);
            this.saves = saves;
            // scalars that end an address-only object: slots that are read back (a frame slot that is only written
            // is no temporary of the compiler, it emits no dead stores: it lies inside an escaped object)
            var scal = sorted(new Set<long>(acc.Where(a => a.Item3 == "r" || a.Item3 == "w" && a.Item1 >= 0).Select(a => a.Item1)));
            Set<long> pushed = new(order.Where(k => ins[k].mn == "push" && ins[k].addr < fn.prolog_end && fn.rsp.Get(k) is not null)
                                        .Select(k => fn.rsp[k]!.Value - 8));      // the slots of pushed registers end the locals area
            var bounds = sorted(new Set<long>(taken) | new Set<long>(pl.Select(p => p.Item1)) | saves | pushed | new Set<long>([0]));
            Lst<Lst<Val>> objs = [];
            foreach (long t in sorted(taken)) {
                Lst<Val>? hit = null;
                foreach (var (off, size, name, typ) in pl)
                    if (size != 0 && off <= t && t < off + size) {
                        hit = [off, off + size, name, typ];
                        break;
                    }
                if (hit is null) {
                    Lst<long> nxt = new(bounds.Where(bnd => bnd > t));
                    long lim = on(nxt) ? nxt[0] : t + 8;
                    if (homes.Has(t)) lim = t + 8;         // a homed parameter: one 8-byte object
                    else if (t >= 8) lim = min(lim, 0x28); // a local in the home area
                    // an object without a PDB record (a compiler temporary): the accesses that continue from its start
                    long end = t;
                    bool grew = true;
                    while (grew) {
                        grew = false;
                        foreach (var (off, n, kind, _) in acc)
                            if (kind is "r" or "w" or "idx" && t <= off && off <= end && off + n > end && off + n <= lim) {
                                end = off + n;
                                grew = true;
                            }
                    }
                    long ext = end - t;
                    Lst<long> alts;
                    if (end == t) {
                        // only its address is used: up to the next thing known in the frame
                        Lst<long> above = new(scal.Where(q => q > t));
                        end = min(new Lst<long> { lim } + above.Cut(null, 1));
                        end = min(lim, mod(end - t, 8) != 0 ? (end + 7) & ~7L : end);
                        alts = end - t == 8 ? [1, 4] : [];
                    } else {
                        // a directly accessed object is as large as its accesses reach. Measured on 3,897 such objects
                        // with a debug record: 59.6 % have exactly that size, 4.2 % that size rounded up to 8 bytes
                        // (the rest are larger objects of which only a part is accessed). The rounded size stays an
                        // alternative.
                        long r8 = min(lim, (end + 7) & ~7L);
                        alts = r8 != end ? [r8 - t] : [];
                    }
                    if (objsize.TryGet(t, out long want) && max(ext, 1) <= want && want <= lim - t) end = t + want;
                    obj_alt[t] = (end - t, alts, new(sorted(new Set<long>(acc.Where(a => t <= a.Item1 && a.Item1 < max(end, t + 1)).Select(a => a.Item4))).Select(q => (Val)q)));
                    hit = [t, max(end, t + 1), default, default];
                }
                objs.Add(hit);
            }
            // scalar accesses that overlap without the same start (a value read in parts): memory too
            var sc = sorted(acc.Where(a => a.Item3 is "r" or "w" && !any(objs, o => (long)o[0] <= a.Item1 && a.Item1 < (long)o[1])), a => (a.Item1, -a.Item2));
            (long, long, bool)? cur = null;
            foreach (var (off, n, kind, k) in sc) {
                if (cur is (long, long, bool) c && off < c.Item2 && off != c.Item1) cur = (c.Item1, max(c.Item2, off + n), true);
                else if (cur is (long, long, bool) c1 && off == c1.Item1) cur = (c1.Item1, max(c1.Item2, off + n), c1.Item3);
                else {
                    if (cur is (long, long, true) c2) objs.Add([c2.Item1, c2.Item2, default, default]);
                    cur = (off, off + n, false);
                }
            }
            if (cur is (long, long, true) c3) objs.Add([c3.Item1, c3.Item2, default, default]);
            // scalars the function keeps in memory: a slot that is written and read back inside one block while the
            // register that was stored (or the constant) is still at hand. The compiler never reloads what it still
            // holds, so the source accessed the variable as volatile: a volatile local, or a local handed to an
            // inlined helper by volatile reference (compiled probes t_ref / t_vol / t_c: the same instructions).
            foreach (var b in fn.blocks) {
                Dict<long, (long, string?, long, string)> last = new();        // slot -> (ins, stored register or None, bytes, class)
                foreach (long k in range(b.start, b.end)) {
                    var x = ins[k];
                    if (x.mn == "call" || x.rep || x.mn is "mul" or "div" or "idiv" or "cdq" or "cqo" or "cdqe" or "cwde" or "cbw" or "cmpxchg" or "xchg" or "xadd" or "cpuid" or "rdtsc" ||
                        x.mn == "imul" && x.ops.Count == 1) {
                        last.Clear();
                        continue;
                    }
                    string xcls = any(x.ops, o => o.k == "r" && isxmm(o.reg)) ? "x" : "g";
                    foreach (var (n, o) in enumerate(x.ops)) {
                        if (o.k != "m" || o.@base is null or "rip" || on(o.index) || x.mn == "lea") continue;
                        if (_base_off(k, o) is not long sb) continue;
                        if (n == 0 && (moves(x.mn) || x.mn.StartsWith("set"))) continue;       // the write itself
                        if (last.TryGet(sb + o.disp, out var e) && e.Item3 == fdiv(o.w, 8) && e.Item4 == xcls) vol_seen.SetDefault(sb + o.disp, (e.Item3, e.Item1, k));
                    }
                    if (on(x.ops) && x.ops[0].k == "r" && !compares(x.mn))
                        foreach (long off in last.Items.Where(q => q.v.Item2 == x.ops[0].reg).Select(q => q.k).ToLst()) last.Del(off);
                    if (x.ops.Count == 2 && x.ops[0].k == "m" && !on(x.ops[0].index) && x.mn is "mov" or "movss" or "movsd") {
                        if (_base_off(k, x.ops[0]) is long sb) {
                            var s = x.ops[1];
                            if (s.k == "r") last[sb + x.ops[0].disp] = (k, s.reg, fdiv(x.ops[0].w, 8), isxmm(s.reg) ? "x" : "g");
                            else if (s.k == "i") last[sb + x.ops[0].disp] = (k, null, fdiv(x.ops[0].w, 8), "g");
                            else last.Pop(sb + x.ops[0].disp, default);
                        }
                    }
                }
            }
            // agent 6 (form deadvol, probe a6/pr4.cpp): a slot of the home area (above the return address) that is
            // written behind the prologue and never read, never address-taken, never part of a larger access: the
            // compiler removes a dead store to a scalar and to an unescaped aggregate alike, so the source kept the
            // variable in memory (a volatile member / local, compiled probe: the same store at the same place)
            foreach (var (off, n, kind, k) in acc) {
                if (kind != "w" || off < 8 || homes.Has(off) || saves.Has(off) || vol_seen.Has(off) || ins[k].addr < fn.prolog_end || ins[k].mn != "mov" || n is not (1 or 2 or 4 or 8)) continue;
                if (any(acc, a => a.Item1 < off + n && off < a.Item1 + max(a.Item2, 1) && (a.Item3 != "w" || a.Item1 != off || a.Item2 != n)) || any(taken, t => off - t < 0x40 && t <= off)) continue;
                vol_seen[off] = (n, k, k);
            }
            foreach (long off in sorted(vol_seen)) {
                long n = vol_seen[off].Item1;
                if (saves.Has(off) || homes.Has(off) || pushed.Has(off) || any(objs, o => (long)o[0] < off + n && off < (long)o[1])) vol_seen.Del(off);
                else if (!novol.Has(off)) {
                    objs.Add([off, off + n, default, default]);
                    volslots.Add(off);
                }
            }
            objs.Sort(o => new Entry(o));
            Lst<Lst<Val>> merged = [];
            foreach (var o in objs) {
                if (on(merged) && (long)o[0] < (long)merged[-1][1]) {
                    merged[-1][1] = max((long)merged[-1][1], (long)o[1]);
                    merged[-1][2] = on(merged[-1][2]) ? merged[-1][2] : o[2];
                    merged[-1][3] = on(merged[-1][3]) ? merged[-1][3] : o[3];
                } else merged.Add(o.Copy());
            }
            this.objs = merged;
            // outgoing argument slots: scalar slots above the callee home area that are only written
            Set<long> rd = new(acc.Where(a => a.Item3 == "r").Select(a => a.Item1));
            argslots = sorted(new Set<long>(acc.Where(a => a.Item3 == "w" && a.Item1 >= body + 0x20 && a.Item1 < 0 && mod(a.Item1 - body, 8) == 0 && !rd.Has(a.Item1) && !is_mem(a.Item1, 8)).Select(a => a.Item1)));
            // keep only the run that starts at rsp+0x20
            Lst<long> run = [];
            long next = body + 0x20;
            foreach (long s_ in argslots)
                if (s_ == next) {
                    run.Add(s_);
                    next += 8;
                }
            argslots = run;
            // a frame slot that is written and never read back, and is neither an outgoing argument nor a save, is a
            // field of an aggregate that lives in memory: the compiler removes a dead store to a scalar, not the store
            // to a member of a memory-resident object. It belongs to the PDB local that covers it, else to the unnamed
            // escaped object below it (the callee reads it through the object's address), else it is an aggregate of
            // its own together with the unnamed objects that touch it.
            bool read_back(long off, long n) => any(acc, a => a.Item3 == "r" && a.Item1 < off + n && off < a.Item1 + a.Item2);
            Lst<Lst<Val>> fresh = [];
            foreach (var (off, n, kind, k) in sorted(acc)) {
                if (kind != "w" || off >= 0 || run.Contains(off) || saves.Has(off) || is_mem(off, n) || read_back(off, n)) continue;
                Lst<Val>? hit = null;
                foreach (var (poff, size, name, typ) in pl)
                    if (size != 0 && poff <= off && off < poff + size) {
                        hit = [poff, poff + size, name, typ];
                        break;
                    }
                if (hit is null) {
                    Lst<Lst<Val>> below = new(this.objs.Where(o => (long)o[1] <= off));
                    if (on(below) && below[-1][2].IsNone && !any(acc, a => a.Item3 == "r" && (long)below[-1][1] <= a.Item1 && a.Item1 < off) && !fresh.Contains(below[-1])) {
                        below[-1][1] = off + n;
                        continue;
                    }
                    hit = [off, off + n, default, default];
                    fresh.Add(hit);
                }
                this.objs.Add(hit);
                this.objs.Sort(o => ((long)o[0], (long)o[1]));
            }
            if (on(fresh)) {
                merged = [];
                foreach (var o in sorted(this.objs, o => ((long)o[0], (long)o[1]))) {
                    var last = on(merged) ? merged[-1] : null;
                    if (last is not null && ((long)o[0] < (long)last[1] || (long)o[0] == (long)last[1] && last[2].IsNone && o[2].IsNone && (fresh.Contains(last) || fresh.Contains(o)))) {
                        last[1] = max((long)last[1], (long)o[1]);
                        last[2] = on(last[2]) ? last[2] : o[2];
                        last[3] = on(last[3]) ? last[3] : o[3];
                        if (fresh.Contains(o)) fresh.Add(last);
                    } else merged.Add(o);
                }
                this.objs = merged;
            }
        }

        /// <summary>True when register d, given a stack address at instruction k, is only a frame base: every later use up
        /// to its next write is a memory-operand base without index, or `mov rsp, d`</summary>
        // rcsem.py:461
        public bool _frame_alias(long k, string? d) {
            var ins = fn.ins;
            if (d == "rbp" && ins[k].addr < fn.prolog_end) return true;
            Set<long> seen = [];
            Lst<long> work = [k + 1];
            Dict<long, rcfn.Block> blk = new();
            foreach (var b in fn.blocks) foreach (long j in range(b.start, b.end)) blk[j] = b;
            long n = 0;
            bool based = false;
            while (on(work)) {
                long j = work.Pop();
                while (j < ins.Count && !seen.Has(j) && blk.Has(j)) {
                    seen.Add(j);
                    n += 1;
                    if (n > 400) return false;
                    var y = ins[j];
                    bool uses_val = false;
                    foreach (var (q, op) in enumerate(y.ops)) {
                        if (op.k == "r" && op.reg == d && !(q == 0 && y.mn is "mov" or "lea" or "pop" or "movzx" or "movsx" or "movsxd" && y.ops.Count == 2)) {
                            if (y.mn == "mov" && y.ops[0].k == "r" && y.ops[0].reg == "rsp") continue;
                            uses_val = true;
                        }
                        if (op.k == "m" && op.index == d) uses_val = true;
                    }
                    if (uses_val) return false;
                    if (any(y.ops, op => op.k == "m" && op.@base == d) || y.mn == "mov" && y.ops[0].k == "r" && y.ops[0].reg == "rsp") based = true;
                    if (y.mn is "call" or "jmp" && blk[j].term is not ("jmp" or "switch") || y.mn == "call") {
                        if (rcfn.ARG_G.Contains(d!)) return false;             // the address is an argument
                        if (rcfn.VOLATILE.Contains(d!)) break;
                    }
                    if (on(y.ops) && y.ops[0].k == "r" && y.ops[0].reg == d && y.mn is "mov" or "lea" or "pop" or "movzx" or "movsx" or "movsxd" or "xor") break;
                    var b = blk[j];
                    if (j == b.end - 1) {
                        foreach (long sidx in b.succ) work.Add(fn.all_blocks[sidx].start);
                        break;
                    }
                    j += 1;
                }
            }
            return based;
        }

        // rcsem.py:513
        public bool is_mem(long off, long n = 1) {
            foreach (var o in objs) if ((long)o[0] <= off && off < (long)o[1]) return true;
            return false;
        }

        // ------------------------------------------------------------------ state
        // rcsem.py:520
        public V get(Val loc) {
            var v = st.Get(loc);
            if (v is null) {
                v = entry.Get((b.idx, loc));
                if (v is null) {
                    v = new V("ent", null, 64, "i", new Tup(b.idx, loc), null, blk: b.idx);
                    entry[(b.idx, loc)] = v;
                }
                st[loc] = v;
            }
            return v;
        }

        /// <summary>the value read at w bits from a general register / slot value</summary>
        // rcsem.py:531
        public V rd(V v, long w) {
            if (v.op is "ent" or "part" or "phi" or "init" or "ret" or "undef" || v.t != "i") return new("rd", [v], w, "i", default, k);
            if (v.w == w) return v;
            if (w < v.w) return trunc(v, w, k);
            if (v.w == 32) return zext(v, w, k, true);
            return new("rd", [v], w, "i", default, k);
        }

        // rcsem.py:543
        public V rg(string? reg, long w) => rd(get(reg), w);

        // rcsem.py:546
        public void wg(string? reg, long w, V v) {
            if (w >= 32) st[reg] = v;
            else st[reg] = new("part", [v, get(reg)], 64, "i", default, k);
            wr[reg] = k;
        }

        /// <summary>an xmm register read as 'f32' / 'f64' / 'v' (all 128 bits)</summary>
        // rcsem.py:553
        public V rx(string? reg, string kind) {
            var v = get(reg);
            return asx(v, kind);
        }

        // rcsem.py:558
        public V asx(V v, string kind) {
            if (kind == "v") return v;
            long w = kind == "f32" ? 32 : 64;
            if (v.t == "f" && v.w == w && v.op is not ("ent" or "phi" or "init" or "ret" or "undef")) return v;
            return new("rdx", [v], w, "f", kind, k);
        }

        // rcsem.py:566
        public void wx(string? reg, V v) {
            st[reg] = v;
            wr[reg] = k;
            xclean.Discard(reg!);
        }

        /// <summary>where the upper elements of xmm register reg come from when an instruction replaces only its low
        /// element: the register's value before (None when that is known to be zero: a scalar load, xorps r, r)</summary>
        // rcsem.py:571
        public Lst<Val>? _up(string? reg) {
            if (xclean.Has(reg!)) return null;
            var prev = st.Get(reg);
            if (prev is null) prev = get(reg);
            if (prev.op == "fconst" && prev.x[0].As<Bytes>()! is var raw && raw == zeros(raw.Count)) return null;
            return ["lo", prev];
        }

        /// <summary>a scalar result written to the low element of an xmm register (the other elements stay)</summary>
        // rcsem.py:583
        public void wxs(string? reg, V v) {
            bool clean = xclean.Has(reg!);
            v.up = _up(reg);
            wx(reg, v);
            if (clean) xclean.Add(reg!);
        }

        // rcsem.py:591
        public bool in_rdata(long va) {
            long rva = va - fn.im.@base;
            return any(rdata, q => q.Item1 <= rva && rva < q.Item2);
        }

        // ------------------------------------------------------------------ memory operands
        /// <summary>entry-relative offset of the operand's base when it is a stack address, else None</summary>
        // rcsem.py:596
        public long? stack_base(rcfn.Op o) {
            if (o.@base == "rsp") {
                if (cur_rsp is null) throw new rcfn.Unsupported("rsp unknown");
                return cur_rsp;
            }
            if (on(o.@base) && o.@base != "rip") {
                long? a = alias(k, o.@base);
                if (a is not null) return a;
                var bv = st.Get(o.@base);
                if (bv is not null && bv.op == "stk") return offset(bv.x);
            }
            return null;
        }

        /// <summary>x of a stk value: an offset in the frame, None when the stack pointer was not known</summary>
        static long? offset(Val x) => x.IsNone ? null : (long)x;

        /// <summary>the address of a memory operand as a value: ('slot', off) for a scalar stack slot, else a node</summary>
        // rcsem.py:611
        public Val ea(rcfn.Op o, long w = 64) {
            if (on(o.seg)) {
                if (o.seg == "gs" && !on(o.@base) && !on(o.index) && o.disp == 0x58) return new V("tlsarr", null, 64, "i", default, k);      // TEB.ThreadLocalStoragePointer
                throw new rcfn.Unsupported(F("segment %s", o.seg));
            }
            if (o.@base == "rip") return new V("ga", null, 64, "i", o.target, k);
            if (stack_base(o) is long sb) {
                long off = sb + o.disp;
                if (o.index is null) {
                    if (!is_mem(off, max(1, fdiv(o.w, 8)))) return new Tup("slot", off);
                    return new V("stk", null, 64, "i", off, k);
                }
                var @base = new V("stk", null, 64, "i", off, k);
                return new V("ea", [@base, rg(o.index, 64)], 64, "i", new Tup(true, true, o.scale, 0), k);
            }
            Lst<V> a = [];
            if (on(o.@base)) a.Add(rg(o.@base, 64));
            if (on(o.index)) a.Add(rg(o.index, 64));
            if (!on(a)) return new V("const", null, 64, "i", o.disp & mask(64), k);
            return new V("ea", a, 64, "i", new Tup(on(o.@base), on(o.index), o.scale, o.disp), k);
        }

        /// <summary>value of a memory operand; kind 'i' (integer of o.w bits), 'f32', 'f64', 'v'</summary>
        // rcsem.py:637
        public V load(rcfn.Op o, string kind = "i") {
            var a_ = ea(o);
            long w = o.w;
            if (a_.IsTup) {
                var v = get(new Tup("s", a_[1]));
                var r = kind == "i" ? rd(v, w) : asx(v, kind);
                if (r.op is "rd" or "rdx") slot_w[r.id] = wr.TryGet(new Tup("s", a_[1]), out long q) ? q : null;       // where the slot was written (for a read in another type)
                return r;
            }
            var a = a_.As<V>()!;
            string t = kind == "i" ? "i" : kind == "v" ? "v" : "f";
            if (a.op == "tlsarr" && (kind != "i" || w != 64)) throw new rcfn.Unsupported("segment gs");
            if (a.op == "ga" && kind != "i" && in_rdata((long)a.x)) {
                if (kind is "f32" or "f64") fconst_reads.SetDefault((long)a.x, () => []).Add(k);
                if (kind is not ("f32" or "f64") || !fglob.Has((long)a.x)) {
                    long n = kind switch { "f32" => 4, "f64" => 8, "v" => 16, _ => throw new KeyError(repr(kind)) };
                    var raw = fn.im.read((long)a.x, n);
                    return new("fconst", null, n * 8, t, new Tup(Val.Of(raw), a.x), k);
                }
            }
            return new("load", [a], kind == "i" ? w : kind switch { "f32" => 32, "f64" => 64, "v" => 128, _ => throw new KeyError(repr(kind)) }, t, default, k);
        }

        // rcsem.py:660
        public void store(rcfn.Op o, V v, string kind = "i", long? w = null) {
            var a = ea(o);
            if (a.IsTup) {
                st[new Tup("s", a[1])] = v;
                wr[new Tup("s", a[1])] = k;
                return;
            }
            string t = kind == "i" ? "i" : kind == "v" ? "v" : "f";
            effect(new("store", [a.As<V>()!, v], on(w) ? w.Value : o.w, t, kind, k, true));
        }

        // rcsem.py:671
        public V effect(V v) {
            v.blk = b.idx;
            eff[b.idx].Add(v);
            return v;
        }

        // ------------------------------------------------------------------ run one block
        // rcsem.py:677
        public void _run(rcfn.Block b) {
            this.b = b;
            st = new();
            movloads ??= [];
            wr = new();
            xclean = [];
            eff[b.idx] = [];
            cur_rsp = fn.rsp.Get(b.start);
            foreach (long k in range(b.start, b.end)) {
                var x = fn.ins[k];
                this.k = k;
                if (fn.sw_at.TryGet(k, out long j)) sw_idx[j] = rg(fn.switches[j].reg, 64);        // the value a jump table is entered with
                var h = _H.Get(x.mn);
                if (h is null) {
                    if (x.mn[0] == 'j' && rcfn.CC.Has(x.mn.Cut(1))) h = (s, x) => s.i_jcc(x);
                    else if (x.mn.StartsWith("set") && rcfn.CC.Has(x.mn.Cut(3))) h = (s, x) => s.i_setcc(x);
                    else if (x.mn.StartsWith("cmov") && rcfn.CC.Has(x.mn.Cut(4))) h = (s, x) => s.i_cmov(x);
                    else if (LAX) h = (s, x) => s.i_unknown(x);
                    else throw new rcfn.Unsupported((x.@lock ? "lock " : "") + x.mn);
                }
                h(this, x);
            }
            @out[b.idx] = st;
            writers ??= new();
            writers[b.idx] = wr;
        }

        // ------------------------------------------------------------------ operands
        // rcsem.py:712
        public V val(rcfn.Op o, long? w = null) {
            if (o.k == "r") {
                if (o.hi) throw new rcfn.Unsupported("high byte register");
                return rg(o.reg, o.w);
            }
            if (o.k == "i") return @const(o.val, on(w) ? w.Value : o.w, k);
            return load(o);
        }

        // rcsem.py:721
        public void setop(rcfn.Op o, V v) {
            if (o.k == "r") {
                if (o.hi) throw new rcfn.Unsupported("high byte register");
                wg(o.reg, o.w, v);
            } else store(o, v);
        }

        // rcsem.py:729
        public void flags(string kind, Lst<V> a, long w) => st["fl"] = new("flags", a, w, "fl", kind, k);

        /// <summary>the stack pointer for a calculation: TypeError when it is not known</summary>
        long rsp(string op) => cur_rsp ?? throw new TypeError($"unsupported operand type(s) for {op}: 'NoneType' and 'int'");

        // ------------------------------------------------------------------ integer instructions
        // rcsem.py:733
        public void i_nop(rcfn.Ins x) { }

        // rcsem.py:736
        public void i_mov(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (d.k == "r" && d.reg == "rsp") {
                var sv = s.k == "r" ? st.Get(s.reg) : null;
                if (sv is null || sv.op != "stk") throw new rcfn.Unsupported("mov rsp");
                cur_rsp = offset(sv.x);
                return;
            }
            if (s.k == "r" && s.reg == "rsp") {
                if (d.k == "r") wg(d.reg, 64, new("stk", null, 64, "i", cur_rsp, k)); else _bad(x);
                return;
            }
            V v;
            if (s.k == "i") v = @const(s.val, d.w, k);
            else if (s.k == "r") {
                if (s.hi) throw new rcfn.Unsupported("high byte register");
                if (d.k == "m" && d.w == 64) {
                    v = get(s.reg);                        // a full register goes to memory as it is (spill, save)
                    var a = ea(d);
                    if (a.IsTup) {
                        st[new Tup("s", a[1])] = v;
                        wr[new Tup("s", a[1])] = k;
                        return;
                    }
                    v = rd(v, 64);
                    effect(new("store", [a.As<V>()!, v], 64, "i", "i", k, true));
                    return;
                }
                if (d.k == "r" && s.w is 32 or 64) copies.Add((get(s.reg), s.w, k));
                v = rg(s.reg, s.w);
            } else {
                if (d.k == "r" && d.w == 64) {
                    var a = ea(s);
                    if (a.IsTup) {                         // reload of a full register
                        st[d.reg] = get(new Tup("s", a[1]));
                        wr[d.reg] = k;
                        return;
                    }
                }
                v = load(s);
                if (d.k == "r" && v.op == "load") movloads.Add((v, d.reg!, k, b.idx));
            }
            setop(d, v);
        }

        // rcsem.py:777
        public void _bad(rcfn.Ins x) {
            if (LAX) { i_unknown(x); return; }
            throw new rcfn.Unsupported(x.mn);
        }

        /// <summary>an instruction only the lifter knows: what it leaves in its register is unknown here</summary>
        // rcsem.py:782
        public void i_unknown(rcfn.Ins x) {
            var d = on(x.ops) ? x.ops[0] : null;
            if (d is not null && d.k == "r") {
                if (isxmm(d.reg)) wx(d.reg, new("undef", null, 128, "v", default, k));
                else setop(d, new("undef", null, d.w, "i", default, k));
            }
        }

        // rcsem.py:791
        public void i_movzx(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (s.k == "r" && !s.hi) zxsrc[k] = get(s.reg);
            wg(d.reg, d.w, zext(val(s), d.w, k));
        }

        // rcsem.py:797
        public void i_movsx(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            wg(d.reg, d.w, sext(val(s), d.w, k));
        }

        // rcsem.py:801
        public void i_cdqe(rcfn.Ins x) => wg("rax", 64, sext(rg("rax", 32), 64, k));

        // rcsem.py:804
        public void i_cwde(rcfn.Ins x) => wg("rax", 32, sext(rg("rax", 16), 32, k));

        // rcsem.py:807
        public void i_cdq(rcfn.Ins x) => wg("rdx", 32, new("signof", [rg("rax", 32)], 32, "i", default, k));

        // rcsem.py:810
        public void i_cqo(rcfn.Ins x) => wg("rdx", 64, new("signof", [rg("rax", 64)], 64, "i", default, k));

        // rcsem.py:813
        public void i_lea(rcfn.Ins x) {
            var (d, o) = two(x.ops);
            if (on(o.seg)) throw new rcfn.Unsupported(F("segment %s", o.seg));
            if (d.reg == "rsp") {
                long? s0 = stack_base(o);
                if (s0 is null || on(o.index)) throw new rcfn.Unsupported("lea rsp");
                cur_rsp = s0.Value + o.disp;
                return;
            }
            if (o.@base == "rip") {
                var v = new V("ga", null, 64, "i", o.target, k);
                if (d.w != 64) v = trunc(v, d.w, k);
                wg(d.reg, d.w, v);
                return;
            }
            long? sb = d.w == 64 ? stack_base(o) : null;
            if (sb is not null) {
                var @base = new V("stk", null, 64, "i", sb.Value + o.disp, k);
                if (o.index is null) wg(d.reg, 64, @base);
                else wg(d.reg, 64, new("ea", [@base, rg(o.index, 64)], 64, "i", new Tup(true, true, o.scale, 0), k));
                return;
            }
            Lst<V> a = [];
            var (hb, hi, disp) = (on(o.@base), on(o.index), (Int)o.disp);
            if (on(o.@base)) {
                var bv = rg(o.@base, d.w);
                if (is_const(bv)) {                        // a register known to hold a constant (the zero register)
                    disp += sval(bv);
                    hb = false;
                } else a.Add(bv);
            }
            if (on(o.index)) {
                var iv = rg(o.index, d.w);
                if (is_const(iv)) {
                    disp += (Int)sval(iv) * o.scale;
                    hi = false;
                } else a.Add(iv);
            }
            if (!on(a)) {
                wg(d.reg, d.w, @const(disp, d.w, k));
                return;
            }
            wg(d.reg, d.w, new("ea", a, d.w, "i", new Tup(hb, hi, o.scale, disp), k));
        }

        // rcsem.py:858
        public void _bin(rcfn.Ins x, string op) {
            var (d, s) = (x.ops[0], x.ops[1]);
            if (d.k == "r" && d.reg == "rsp") {
                if (s.k != "i") {
                    if (!fn.chkstk.Has(k)) throw new rcfn.Unsupported("dynamic stack");
                    cur_rsp = rsp("-=") - fn.chkstk[k];
                    return;
                }
                cur_rsp = rsp("+=") + (op == "add" ? s.val : -s.val);
                return;
            }
            long w = d.w;
            if (op is "xor" or "sub" && d.k == "r" && s.k == "r" && d.reg == s.reg && !d.hi) {
                var zero = new V("const", null, w, "i", 0, k);      // the zero idiom (a 32-bit write clears all 64 bits)
                wg(d.reg, w, zero);
                flags("res", [zero], w);
                return;
            }
            if (d.k == "r" && s.k == "i" && !d.hi && (op == "or" && (s.val & mask(w)) == mask(w) || op == "and" && (s.val & mask(w)) == 0)) {
                // `or r, -1` / `and r, 0`: the short encodings of r = -1 / r = 0, the old value is not read
                var c = @const(op == "or" ? -1 : 0, w, k);
                wg(d.reg, w, c);
                flags("res", [c], w);
                return;
            }
            if (x.@lock) {
                if (d.k != "m") throw new rcfn.Unsupported("lock " + x.mn);
                var m = ea(d);
                if (m.IsTup) throw new rcfn.Unsupported("lock on a stack slot");
                var n = effect(new("ilock", [m.As<V>()!, val(s, w)], w, "i", op, k, true));
                flags("res", [n], w);
                return;
            }
            var a = val(d);
            var bv = val(s, w);
            if (op == "or" && w == 64) {
                var n = _whole64(a, bv);
                if (n is not null) {
                    // `rdtsc; shl rdx, 32; or rax, rdx` is the compiler's own expansion of __rdtsc() (probe
                    // 2026-12-22, agent 4: also when only the low 32 bits are used): the value is the intrinsic's
                    setop(d, n);
                    flags("res", [n], w);
                    return;
                }
            }
            if (op is "shl" or "shr" or "sar" or "rol" or "ror") {
                if (s.k == "r") {
                    bv = rg("rcx", 8);
                    var cv = get("rcx");
                    if (cv.op == "load" && cv.t == "i" && cv.w == 32)
                        // agent 6 (form shiftcnt, probe a6/pr6.cpp): a count read as a dword (`mov ecx, [m]`) is an int
                        // count; written `(unsigned char)*(int *)m` the compiler narrows the read to `movzx ecx, byte`
                        bv = cv;
                } else bv = @const(s.val, 8, k);
            }
            if (op == "shr" && w == 64 && s.k == "i" && (s.val & 63) < 32 && a.op == "zext" && a.x == "imp" && on(a.a) && a.a[0].op == "load" && a.a[0].w == 32 && a.a[0].t == "i" && _sole_read(a.a[0].ins, d)) {
                // agent 6 (form wideld, probe a6/pr3.cpp): `mov r32, dword [m]; shr r64, k` is a 64-bit field read the
                // compiler narrowed (only bits below 32 are used) while it kept the 64-bit shift; a 32-bit read
                // extended to 64 bits compiles to a 32-bit shift
                var ld = a.a[0];
                a = new("load", ld.a, 64, "i", ld.x, ld.ins);
            }
            if (op == "sar" && s.k == "i") {
                var q = _pow2div(a, s.val & 63, w);
                if (q is not null) {
                    setop(d, q);
                    flags("res", [q], w);
                    return;
                }
            }
            var r = new V(op, [a, bv], w, "i", default, k);
            setop(d, r);
            if (op == "sub") st["fl"] = new("flags", [a, bv, r], w, "fl", "cmp", k);
            else flags("res", [r], w);
        }

        /// <summary>agent 6 (form wideld): instruction j loaded register operand d's register in the current block and no
        /// instruction between j and the current one reads or copies that register (the load has this one use)</summary>
        // rcsem.py:930
        public bool _sole_read(long? j, rcfn.Op d) {
            var ins = fn.ins;
            if (j is not long j0 || d.k != "r" || !(0 <= j0 && j0 < k)) return false;
            var x = ins[j0];
            if (!on(x.ops) || x.ops[0].k != "r" || x.ops[0].reg != d.reg) return false;
            foreach (long q in range(j0 + 1, k)) {
                var y = ins[q];
                if (y.mn is "call" or "ret" or "jmp" || y.mn.StartsWith("j")) return false;
                foreach (var o in y.ops) if (o.k == "r" && o.reg == d.reg || o.k == "m" && (d.reg == o.@base || d.reg == o.index)) return false;
            }
            return true;
        }

        /// <summary>agent 5 (census 0x1419e7890, probe scratch a5/d1.cpp): a signed division by 2^k is compiled as
        /// `cdq; sub eax, edx; sar eax, 1` (k = 1) or `cdq; and edx, 2^k - 1; add / lea; sar k`; the sign may also come
        /// from `sar x, w - 1`. -> the division node x / 2^k, or None</summary>
        // rcsem.py:948
        public V? _pow2div(V a, long k, long w) {
            V bare(V v) {
                while (v.op is "trunc" or "zext" or "rd" && on(v.a)) v = v.a[0];
                return v;
            }
            bool sign_of(V sg, V x) {
                sg = bare(sg);
                if (sg.op == "signof") return ReferenceEquals(bare(sg.a[0]), bare(x));
                return sg.op == "sar" && sg.a[1].op == "const" && (sg.a[1].x == 31 || sg.a[1].x == 63) && ReferenceEquals(bare(sg.a[0]), bare(x));
            }
            if (k < 1 || k >= w - 1 || w is not (32 or 64)) return null;
            V? x = null;
            if (k == 1 && a.op == "sub" && sign_of(a.a[1], a.a[0])) x = a.a[0];
            else if (a.op == "add")
                foreach (var (u, t_) in new[] { (a.a[0], a.a[1]), (a.a[1], a.a[0]) }) {
                    var t = bare(t_);
                    if (t.op == "and" && t.a[1].op == "const" && ((Int)t.a[1].x & mask(w)) == mask(k) && sign_of(t.a[0], u)) {
                        x = u;
                        break;
                    }
                }
            if (x is null) return null;
            return new("div", [x, @const(shl(1, k), w, this.k), new("signof", [x], w, "i", default, this.k)], w, "i", default, this.k);
        }

        /// <summary>a | b rebuilds the 64-bit value n of an instruction pair edx:eax from its halves</summary>
        // rcsem.py:979
        public static V? _whole64(V a, V b) {
            static V nz(V v) => v.op == "zext" ? v.a[0] : v;
            foreach (var (lo, hi) in new[] { (a, b), (b, a) }) {
                if (hi.op != "shl" || hi.a[1].op != "const" || hi.a[1].x != 32) continue;
                var (h, l) = (nz(hi.a[0]), nz(lo));
                if (h.op == "hi32" && l.op == "trunc" && l.w == 32 && ReferenceEquals(l.a[0], h.a[0]) && h.a[0].op == "intrin") return h.a[0];
            }
            return null;
        }

        // rcsem.py:991
        public void i_add(rcfn.Ins x) => _bin(x, "add");

        // rcsem.py:994
        public void i_sub(rcfn.Ins x) => _bin(x, "sub");

        // rcsem.py:997
        public void i_and(rcfn.Ins x) => _bin(x, "and");

        // rcsem.py:1000
        public void i_or(rcfn.Ins x) => _bin(x, "or");

        // rcsem.py:1003
        public void i_xor(rcfn.Ins x) => _bin(x, "xor");

        // rcsem.py:1006
        public void i_shl(rcfn.Ins x) {
            if (x.ops.Count == 1) x.ops.Add(_imm1());
            _bin(x, "shl");
        }

        // rcsem.py:1011
        public void i_shr(rcfn.Ins x) {
            if (x.ops.Count == 1) x.ops.Add(_imm1());
            _bin(x, "shr");
        }

        // rcsem.py:1016
        public void i_sar(rcfn.Ins x) {
            if (x.ops.Count == 1) x.ops.Add(_imm1());
            _bin(x, "sar");
        }

        // rcsem.py:1021
        public void i_rol(rcfn.Ins x) {
            if (x.ops.Count == 1) x.ops.Add(_imm1());
            _bin(x, "rol");
        }

        // rcsem.py:1026
        public void i_ror(rcfn.Ins x) {
            if (x.ops.Count == 1) x.ops.Add(_imm1());
            _bin(x, "ror");
        }

        public void i_bswap(rcfn.Ins x) => wg(x.ops[0].reg, x.ops[0].w, new("bswap", [rg(x.ops[0].reg, x.ops[0].w)], x.ops[0].w, "i", default, k));

        // rcsem.py:1031
        public void i_imul(rcfn.Ins x) {
            var o = x.ops;
            V a, bv;
            if (o.Count == 1) {
                (a, bv) = (rg("rax", o[0].w), val(o[0]));
                long w = o[0].w;
                wg("rdx", w, new("mulhi", [a, bv], w, "i", "s", k));
                wg("rax", w, new("mul", [a, bv], w, "i", default, k));
                st["fl"] = new("undef", null, 64, "fl", "imul", k);
                return;
            }
            if (o.Count == 2) (a, bv) = (val(o[0]), val(o[1], o[0].w));
            else (a, bv) = (val(o[1]), @const(o[2].val, o[0].w, k));
            var r = new V("mul", [a, bv], o[0].w, "i", default, k);
            wg(o[0].reg, o[0].w, r);
            flags("res", [r], o[0].w);
        }

        // rcsem.py:1048
        public void i_mul(rcfn.Ins x) {
            var o = x.ops;
            var (a, bv) = (rg("rax", o[0].w), val(o[0]));
            long w = o[0].w;
            wg("rdx", w, new("mulhi", [a, bv], w, "i", "u", k));
            wg("rax", w, new("mul", [a, bv], w, "i", default, k));
            st["fl"] = new("undef", null, 64, "fl", "mul", k);
        }

        // rcsem.py:1056
        public void _div(rcfn.Ins x, bool signed) {
            var o = x.ops[0];
            long w = o.w;
            var (lo, hi, dv) = (rg("rax", w), rg("rdx", w), val(o));
            var q = new V(signed ? "div" : "udiv", [lo, dv, hi], w, "i", default, k);
            var r = new V(signed ? "mod" : "umod", [lo, dv, hi], w, "i", default, k);
            wg("rax", w, q);
            wg("rdx", w, r);
            st["fl"] = new("undef", null, 64, "fl", "div", k);
        }

        // rcsem.py:1066
        public void i_idiv(rcfn.Ins x) => _div(x, true);

        // rcsem.py:1069
        public void i_div(rcfn.Ins x) => _div(x, false);

        // rcsem.py:1072
        public void _un(rcfn.Ins x, string op) {
            var d = x.ops[0];
            long w = d.w;
            if (x.@lock) {
                if (d.k != "m") throw new rcfn.Unsupported("lock " + x.mn);
                var m = ea(d);
                if (m.IsTup) throw new rcfn.Unsupported("lock on a stack slot");
                var n = effect(new("ilock", [m.As<V>()!], w, "i", op, k, true));
                flags("res", [n], w);
                return;
            }
            var a = val(d);
            V r;
            if (op is "inc" or "dec") {
                r = new(op == "inc" ? "add" : "sub", [a, @const(1, w, k)], w, "i", default, k);
                setop(d, r);
                if (op == "dec") st["fl"] = new("flags", [a, @const(1, w, k), r], w, "fl", "cmp", k);
                else flags("res", [r], w);
            } else if (op == "neg") {
                r = new("neg", [a], w, "i", default, k);
                setop(d, r);
                st["fl"] = new("flags", [r, a], w, "fl", "neg", k);
            } else {
                r = new("not", [a], w, "i", default, k);
                setop(d, r);
            }
        }

        // rcsem.py:1100
        public void i_inc(rcfn.Ins x) => _un(x, "inc");

        // rcsem.py:1103
        public void i_dec(rcfn.Ins x) => _un(x, "dec");

        // rcsem.py:1106
        public void i_neg(rcfn.Ins x) => _un(x, "neg");

        // rcsem.py:1109
        public void i_not(rcfn.Ins x) => _un(x, "not");

        // rcsem.py:1112
        public void i_cmp(rcfn.Ins x) {
            var (a, s) = two(x.ops);
            var av = val(a);
            st["fl"] = new("flags", [av, val(s, a.w)], a.w, "fl", "cmp", k);
        }

        // rcsem.py:1117
        public void i_test(rcfn.Ins x) {
            var (a, s) = two(x.ops);
            var av = val(a);
            if (s.k == "r" && a.k == "r" && a.reg == s.reg) st["fl"] = new("flags", [av, av], a.w, "fl", "test", k);
            else st["fl"] = new("flags", [av, val(s, a.w)], a.w, "fl", "test", k);
        }

        // rcsem.py:1125
        public void i_bt(rcfn.Ins x) {
            var (a, s) = two(x.ops);
            st["fl"] = new("flags", [val(a), val(s, 8)], a.w, "fl", "bt", k);
        }

        // rcsem.py:1129
        public void _btx(rcfn.Ins x, string op) {
            var (a, s) = two(x.ops);
            if (s.k != "i") throw new rcfn.Unsupported(x.mn + " reg");
            if (x.@lock) {
                var ad = ea(a);
                if (ad.IsTup) throw new rcfn.Unsupported("lock on a stack slot");
                var n = effect(new("ilock", [ad.As<V>()!, @const(s.val, 8, k)], a.w, "i", x.mn, k, true));
                st["fl"] = new("flags", [n], 8, "fl", "carry", k);
                return;
            }
            var av = val(a);
            Int m = shl(1, s.val & a.w - 1);
            V r;
            if (op == "and") r = new("and", [av, @const(~m, a.w, k)], a.w, "i", default, k);
            else r = new(op, [av, @const(m, a.w, k)], a.w, "i", default, k);
            setop(a, r);
            st["fl"] = new("flags", [av, @const(s.val, 8, k)], a.w, "fl", "bt", k);
        }

        // rcsem.py:1149
        public void i_btr(rcfn.Ins x) => _btx(x, "and");

        // rcsem.py:1152
        public void i_bts(rcfn.Ins x) => _btx(x, "or");

        // rcsem.py:1155
        public void i_btc(rcfn.Ins x) => _btx(x, "xor");

        // rcsem.py:1158
        public void i_setcc(rcfn.Ins x) {
            string cc = rcfn.CC[x.mn.Cut(3)];
            var c = new V("cond", [get("fl")], 8, "i", cc, k);
            var d = x.ops[0];
            if (d.k == "r" && d.w == 8 && !d.hi) {
                var z = get(d.reg);
                if (z.op == "const" && z.x == 0 && wr.TryGet(d.reg, out long j) && 0 <= j && j < k && fn.ins[j].mn == "xor" && fn.ins[j].ops[0].w == 32) {
                    // agent 6 (form setint, probe a6/pr13.cpp): `xor r32, r32` before the compare and `setcc r8` is a
                    // comparison kept in an int variable (`int r = a > b;`); a byte variable gets no xor (`cmp al, 1`),
                    // a bool `test al, al`
                    wg(d.reg, 32, zext(c, 32, k));
                    return;
                }
            }
            setop(d, c);
        }

        // rcsem.py:1174
        public void i_cmov(rcfn.Ins x) {
            string cc = rcfn.CC[x.mn.Cut(4)];
            var (d, s) = two(x.ops);
            var c = new V("cond", [get("fl")], 8, "i", cc, k);
            wg(d.reg, d.w, new("select", [c, val(s), val(d)], d.w, "i", default, k));
        }

        // rcsem.py:1180
        public void i_sbb(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (d.k == "r" && s.k == "r" && d.reg == s.reg) {
                var c = new V("cond", [get("fl")], 8, "i", "b", k);
                var r = new V("neg", [zext(c, d.w, k)], d.w, "i", default, k);
                wg(d.reg, d.w, r);
                flags("res", [r], d.w);
                return;
            }
            throw new rcfn.Unsupported("sbb");
        }

        // rcsem.py:1190
        public void i_push(rcfn.Ins x) {
            var o = x.ops[0];
            if (o.k != "r") throw new rcfn.Unsupported(F("push %s", o.k));
            cur_rsp = rsp("-=") - 8;
            st[slot(cur_rsp.Value)] = get(o.reg);
        }

        // rcsem.py:1197
        public void i_pop(rcfn.Ins x) {
            var o = x.ops[0];
            if (cur_rsp is null) throw new rcfn.Unsupported("pop with unknown rsp");
            st[o.reg] = get(slot(cur_rsp.Value));
            cur_rsp += 8;
        }

        // rcsem.py:1204
        public void i_xchg(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (d.k == "m" && s.k == "r") {
                var a = ea(d);
                if (a.IsTup) throw new rcfn.Unsupported("xchg on a stack slot");
                var n = effect(new("ilock", [a.As<V>()!, rg(s.reg, s.w)], s.w, "i", "xchg", k, true));
                wg(s.reg, s.w, n);
                return;
            }
            if (d.k == "r" && s.k == "r" && d.reg == s.reg) return;
            throw new rcfn.Unsupported("xchg");
        }

        // rcsem.py:1217
        public void i_xadd(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (!x.@lock || d.k != "m") throw new rcfn.Unsupported("xadd");
            var a = ea(d);
            if (a.IsTup) throw new rcfn.Unsupported("lock on a stack slot");
            var n = effect(new("ilock", [a.As<V>()!, rg(s.reg, s.w)], s.w, "i", "xadd", k, true));
            wg(s.reg, s.w, n);
            st["fl"] = new("undef", null, 64, "fl", "xadd", k);
        }

        // rcsem.py:1228
        public void i_cmpxchg(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (!x.@lock || d.k != "m") throw new rcfn.Unsupported("cmpxchg");
            var a = ea(d);
            if (a.IsTup) throw new rcfn.Unsupported("lock on a stack slot");
            var cmpv = rg("rax", s.w);
            var n = effect(new("ilock", [a.As<V>()!, rg(s.reg, s.w), cmpv], s.w, "i", "cmpxchg", k, true));
            wg("rax", s.w, n);
            st["fl"] = new("flags", [n, cmpv], s.w, "fl", "cmp", k);
        }

        // rcsem.py:1240
        public void i_intrin0(rcfn.Ins x) =>
            effect(new("intrin", null, 0, "i", x.mn switch { "mfence" => "_mm_mfence", "pause" => "_mm_pause", "lfence" => "_mm_lfence", "sfence" => "_mm_sfence", _ => throw new KeyError(repr(x.mn)) }, k, true));

        // rcsem.py:1244
        public void i_prefetchw(rcfn.Ins x) {
            // CgiAddPrefetchWForLockCmpXchg (called from CgiLockCmpXchg): the compiler adds `prefetchw [m]` itself in
            // front of a loop around `lock cmpxchg [m]`; with a lock cmpxchg of the same address ahead it is not source
            var o = x.ops[0];
            foreach (long j in range(k + 1, min(k + 40, fn.ins.Count))) {
                var y = fn.ins[j];
                if (y.mn == "cmpxchg" && y.@lock && y.ops[0].@base == o.@base && y.ops[0].disp == o.disp) return;
            }
            var a = ea(o);
            if (a.IsTup) throw new rcfn.Unsupported("prefetchw of a slot");
            effect(new("intrin", [a.As<V>()!], 0, "i", "_m_prefetchw", k, true));
        }

        // rcsem.py:1257
        public void i_rdtsc(rcfn.Ins x) {
            var n = effect(new("intrin", null, 64, "i", "__rdtsc", k, true));
            wg("rax", 32, trunc(n, 32, k));
            wg("rdx", 32, new("hi32", [n], 32, "i", default, k));
        }

        // ------------------------------------------------------------------ control
        // rcsem.py:1263
        public void i_jcc(rcfn.Ins x) {
            string cc = rcfn.CC[x.mn.Cut(1)];
            var c = new V("cond", [get("fl")], 8, "i", cc, k);
            effect(new("jcc", [c], 0, "e", default, k, true));
        }

        // rcsem.py:1268
        public void i_jmp(rcfn.Ins x) {
            if (b.term == "jmp") return;
            if (b.term == "switch") {
                effect(new("switch", [sw_idx[k]], 0, "e", Val.Of(fn.switches[k]), k, true));
                return;
            }
            _call(x, tail: true);
        }

        // rcsem.py:1277
        public void i_call(rcfn.Ins x) {
            if (fn.chkstk.Has(k)) return;                  // the stack probe of the prologue: no source statement
            _call(x, tail: false);
        }

        // rcsem.py:1282
        public void _call(rcfn.Ins x, bool tail) {
            var o = x.ops[0];
            long? tgt = null;
            V? fnv = null;
            if (o.k == "i") tgt = (long)(o.val & mask(64));
            else if (o.k == "r") fnv = rg(o.reg, 64);
            else fnv = load(o);
            Dict<Val, V> argv = new();
            foreach (var r in rcfn.ARG_G + rcfn.ARG_X) argv[r] = get(r);
            long? rsp = cur_rsp;
            if (tail) {
                // the epilogue has run: a tail jump's stack arguments lie in the caller's own parameter slots.  LoCheckCallRetToJmp 1016cfe0 (20.45 step 2) asks for a store of each one into
                // its slot, and the caller's own parameter handed on in its own place leaves no instruction (probe runs/low/claude/leafold/t5.cpp tf1): the cells as they stand at the jump
                if (rsp is long r0 && env("RC_TAILARGS") != "0") foreach (long i in range(4, 12)) argv[new Tup("t", i)] = get(slot(r0 + 0x28 + 8 * (i - 4)));
            } else
                foreach (long s in argslots) {
                    var v = st.Get(slot(s));
                    if (v is not null) argv[slot(s)] = v;
                }
            var c = new V("call", fnv is not null ? [fnv] : [], 64, "i", new CallX { target = tgt, argv = argv, tail = tail, wr = wr.Copy(), rsp = rsp }, k, true);
            effect(c);
            // a callee of the same binary changes only the scratch registers its code writes (LoAddCallScratchRegs 100be5f0, 13.53: the compiler keeps values in the others when it knew the callee)
            var KP = !tail ? rcfn.kept(fn.ins, k, tgt) : null;
            foreach (var r in rcfn.VOLATILE) {
                wr.Pop(r, 0);                                   // written for this call: a register the callee leaves standing is still no argument of the next call
                if (KP is not null && KP.Contains(r)) continue;
                st[r] = new("undef", null, 64, "i", new Tup("call", k), k);
            }
            if (KP is null || !KP.Contains("rax")) st["rax"] = new("ret", [c], 64, "i", "rax", k);      // a callee that writes neither has no result: rax keeps its value (review 13)
            if (KP is null || !KP.Contains("xmm0")) st["xmm0"] = new("ret", [c], 128, "v", "xmm0", k);
            st["fl"] = new("undef", null, 64, "fl", "call", k);
            if (!tail) {
                foreach (long s in argslots) st[slot(s)] = new("undef", null, 64, "i", new Tup("call", k), k);
                long from = this.rsp("+");
                foreach (long s in range(from, from + 0x20, 8)) if (st.Has(slot(s))) st[slot(s)] = new("undef", null, 64, "i", new Tup("call", k), k);
            } else effect(new("retn", null, 0, "e", new RetX { rax = st["rax"], xmm0 = st["xmm0"], tail = c }, k, true));
        }

        // rcsem.py:1322
        public void i_ret(rcfn.Ins x) => effect(new("retn", null, 0, "e", new RetX { rax = get("rax"), xmm0 = get("xmm0"), tail = null }, k, true));

        // rcsem.py:1325
        public void i_stop(rcfn.Ins x) { }

        // ------------------------------------------------------------------ SSE scalar
        // rcsem.py:1329
        public string _fk(rcfn.Ins x) => x.mn.EndsWith("sd") || x.mn.EndsWith("pd") ? "f64" : "f32";

        // rcsem.py:1332
        public void i_movss(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            string kind = x.mn == "movsd" ? "f64" : "f32";
            if (d.k == "r") {
                if (s.k == "r") {
                    // movss xmm, xmm replaces the low element only (the compiler copies scalars with movaps)
                    var v = rx(s.reg, kind);
                    var up = _up(d.reg);
                    if (up is null) {
                        wx(d.reg, v);
                        xclean.Add(d.reg!);
                    } else wx(d.reg, new("vlo", [up[1].As<V>()!, v], 128, "v", kind, k));
                    return;
                }
                wx(d.reg, load(s, kind));
                xclean.Add(d.reg!);
            } else {
                var a = ea(d);
                var v = rx(s.reg, kind);
                if (a.IsTup) {
                    st[new Tup("s", a[1])] = v;
                    wr[new Tup("s", a[1])] = k;
                    return;
                }
                effect(new("store", [a.As<V>()!, v], kind == "f32" ? 32 : 64, "f", kind, k, true));
            }
        }

        // rcsem.py:1357
        public void i_movaps(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (d.k == "r") {
                if (s.k == "r") {
                    bool clean = xclean.Has(s.reg!);
                    wx(d.reg, get(s.reg));
                    if (clean) xclean.Add(d.reg!);
                } else {
                    var a = ea(s);
                    if (a.IsTup) wx(d.reg, get(new Tup("s", a[1])));
                    else if (a.As<V>()! is { op: "ga" } g && in_rdata((long)g.x)) wx(d.reg, new("fconst", null, 128, "v", new Tup(Val.Of(fn.im.read((long)g.x, 16)), g.x), k));
                    else wx(d.reg, new("load", [a.As<V>()!], 128, "v", x.mn, k));
                }
            } else {
                var a = ea(d);
                var v = get(s.reg);
                if (a.IsTup) {
                    st[new Tup("s", a[1])] = v;
                    wr[new Tup("s", a[1])] = k;
                    return;
                }
                effect(new("store", [a.As<V>()!, v], 128, "v", x.mn, k, true));
            }
        }

        // rcsem.py:1382
        public void _fbin(rcfn.Ins x, string op) {
            var (d, s) = two(x.ops);
            string kind = _fk(x);
            var a = rx(d.reg, kind);
            var bv = s.k == "r" ? rx(s.reg, kind) : load(s, kind);
            wxs(d.reg, new(op, [a, bv], kind == "f32" ? 32 : 64, "f", default, k));
        }

        // rcsem.py:1389
        public void i_fadd(rcfn.Ins x) => _fbin(x, "fadd");

        // rcsem.py:1392
        public void i_fsub(rcfn.Ins x) => _fbin(x, "fsub");

        // rcsem.py:1395
        public void i_fmul(rcfn.Ins x) => _fbin(x, "fmul");

        // rcsem.py:1398
        public void i_fdiv(rcfn.Ins x) => _fbin(x, "fdiv");

        // rcsem.py:1401
        public void i_fmin(rcfn.Ins x) => _fbin(x, "fmin");

        // rcsem.py:1404
        public void i_fmax(rcfn.Ins x) => _fbin(x, "fmax");

        // rcsem.py:1407
        public void i_fsqrt(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            string kind = _fk(x);
            var bv = s.k == "r" ? rx(s.reg, kind) : load(s, kind);
            wxs(d.reg, new("fsqrt", [bv], kind == "f32" ? 32 : 64, "f", default, k));
        }

        // rcsem.py:1413
        public void i_comiss(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            string kind = x.mn.EndsWith("sd") ? "f64" : "f32";
            var a = rx(d.reg, kind);
            var bv = s.k == "r" ? rx(s.reg, kind) : load(s, kind);
            st["fl"] = new("flags", [a, bv], kind == "f32" ? 32 : 64, "fl", "fcmp", k);
        }

        /// <summary>True when the register holds a computed 128-bit value in this block (not a scalar, not unknown)</summary>
        // rcsem.py:1420
        public bool _vector_now(string? reg) => st.Get(reg) is { t: "v", op: "vop" or "vlo" or "vss" or "load" or "movd" };

        /// <summary>xorps / andps with a sign / magnitude mask: the negation / absolute value of the scalar in the low
        /// element; when all elements are masked the node remembers the whole-register operation, so a reader of
        /// all 128 bits gets _mm_xor_ps / _mm_and_ps of the value before</summary>
        // rcsem.py:1425
        public void _masked(rcfn.Ins x, string intrin, string op, string kind) {
            var (d, s) = two(x.ops);
            var m = _mask(s)!;
            long w = kind == "f32" ? 32 : 64;
            var prev = st.Get(d.reg);
            if (prev is null) prev = get(d.reg);
            bool clean = xclean.Has(d.reg!);
            var n = new V(op, [rx(d.reg, kind)], w, "f", default, k);
            bool whole = m.Cut(fdiv(w, 8)) != zeros(16 - fdiv(w, 8));
            if (whole) n.up = ["mask", prev, intrin, Val.Of(m), s.k == "m" ? s.target : st[s.reg].x[1]];
            else if (!clean) n.up = _up(d.reg);
            wx(d.reg, n);
            if (clean && !whole) xclean.Add(d.reg!);
        }

        /// <summary>struct.pack of the masks: the sign bit of all four floats, of the first one, of both doubles, of the first one; all bits but the sign bits</summary>
        static readonly Bytes SIGN4 = Bytes.FromHex("00000080".Times(4)), SIGN1 = Bytes.FromHex("00000080" + "00".Times(12)), SIGN2 = Bytes.FromHex("0000000000000080".Times(2)),
            SIGN1D = Bytes.FromHex("0000000000000080" + "00".Times(8)), ABS4 = Bytes.FromHex("ffffff7f".Times(4)), ABS2 = Bytes.FromHex("ffffffffffffff7f".Times(2));
        static Bytes zeros(long n) => new(new byte[max(n, 0)]);

        // rcsem.py:1446
        public void i_xorps(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            if (s.k == "r" && s.reg == d.reg) {
                var z = new V("fconst", null, 128, "v", new Tup(Val.Of(zeros(16)), Val.None), k);
                wx(d.reg, z);
                return;
            }
            var m = _mask(s);
            if (m is not null && !_vector_now(d.reg) && x.mn != "pxor") {
                if (m == SIGN4 || m == SIGN1) { _masked(x, "_mm_xor_ps", "fneg", "f32"); return; }
                if (m == SIGN2 || m == SIGN1D) { _masked(x, "_mm_xor_ps", "fneg", "f64"); return; }
            }
            i_vbin(x);
        }

        // rcsem.py:1462
        public void i_andps(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            var m = _mask(s);
            if (m is not null && !_vector_now(d.reg)) {
                if (m == ABS4) { _masked(x, "_mm_and_ps", "fabs", "f32"); return; }
                if (m == ABS2) { _masked(x, "_mm_and_ps", "fabs", "f64"); return; }
            }
            i_vbin(x);
        }

        // rcsem.py:1472
        public Bytes? _mask(rcfn.Op s) {
            if (s.k == "m" && s.@base == "rip" && in_rdata(s.target!.Value)) return fn.im.read(s.target.Value, 16);
            if (s.k == "r") {
                var v = st.Get(s.reg);
                if (v is not null && v.op == "fconst" && v.w == 128 && !v.x[1].IsNone) return v.x[0].As<Bytes>();
            }
            return null;
        }

        // ------------------------------------------------------------------ SSE packed
        /// <summary>an xmm register as a 128-bit operand (a scalar is wrapped later, when all values are resolved)</summary>
        // rcsem.py:1482
        public V rv(string? reg) {
            var v = get(reg);
            if (v.t == "f" && xclean.Has(reg!)) return new("vss", [v], 128, "v", default, k);
            return v;
        }

        // rcsem.py:1489
        public V vsrc(rcfn.Op o) {
            if (o.k == "r") return rv(o.reg);
            var a_ = ea(o);
            if (a_.IsTup) return get(new Tup("s", a_[1]));
            var a = a_.As<V>()!;
            if (a.op == "ga" && in_rdata((long)a.x)) return new("fconst", null, 128, "v", new Tup(Val.Of(fn.im.read((long)a.x, 16)), a.x), k);
            return new("load", [a], 128, "v", "movaps", k);
        }

        // rcsem.py:1499
        public void i_vbin(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            var (name, dom) = VBIN[x.mn];
            wx(d.reg, new("vop", [rv(d.reg), vsrc(s)], 128, "v", new Tup(name, Val.None, "vv", dom, dom), k));
        }

        // rcsem.py:1504
        public void i_vun(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            var (name, din, dout) = VUN[x.mn];
            wx(d.reg, new("vop", [vsrc(s)], 128, "v", new Tup(name, Val.None, "v", din, dout), k));
        }

        // rcsem.py:1509
        public void i_shufps(rcfn.Ins x) {
            var (d, s, i) = three(x.ops);
            var a = rv(d.reg);
            var b = s.k == "r" && s.reg == d.reg ? a : vsrc(s);
            wx(d.reg, new("vop", [a, b], 128, "v", new Tup("_mm_shuffle_ps", i.val & 0xff, "vv", "f", "f"), k));
        }

        // rcsem.py:1515
        public void i_pshuf(rcfn.Ins x) {
            var (d, s, i) = three(x.ops);
            string name = x.mn switch { "pshufd" => "_mm_shuffle_epi32", "pshuflw" => "_mm_shufflelo_epi16", "pshufhw" => "_mm_shufflehi_epi16", _ => throw new KeyError(repr(x.mn)) };
            wx(d.reg, new("vop", [vsrc(s)], 128, "v", new Tup(name, i.val & 0xff, "v", "i", "i"), k));
        }

        // rcsem.py:1520
        public void i_vshift(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            var (_, imm, cnt) = VSHIFT[x.mn];
            if (s.k == "i") wx(d.reg, new("vop", [rv(d.reg)], 128, "v", new Tup(imm, s.val & 0xff, "v", "i", "i"), k));
            else if (cnt is null) throw new rcfn.Unsupported(x.mn);
            else wx(d.reg, new("vop", [rv(d.reg), vsrc(s)], 128, "v", new Tup(cnt, Val.None, "vv", "i", "i"), k));
        }

        // rcsem.py:1530
        public void i_pinsrw(rcfn.Ins x) {
            var (d, s, i) = three(x.ops);
            var v = s.k == "r" ? rg(s.reg, 32) : zext(load(s), 32, k);
            wx(d.reg, new("vop", [rv(d.reg), v], 128, "v", new Tup("_mm_insert_epi16", i.val & 7, "vi", "i", "i"), k));
        }

        // rcsem.py:1536
        public void i_pextrw(rcfn.Ins x) {
            var (d, s, i) = three(x.ops);
            var n = new V("vint", [rv(s.reg)], 32, "i", new Tup("_mm_extract_epi16", i.val & 7, "i"), k);
            wg(d.reg, 32, n);
        }

        // rcsem.py:1541
        public void i_movmsk(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            var (name, dom) = x.mn switch { "movmskps" => ("_mm_movemask_ps", "f"), "movmskpd" => ("_mm_movemask_pd", "d"), "pmovmskb" => ("_mm_movemask_epi8", "i"), _ => throw new KeyError(repr(x.mn)) };
            wg(d.reg, 32, new("vint", [rv(s.reg)], 32, "i", new Tup(name, Val.None, dom), k));
        }

        // rcsem.py:1547
        public void i_prefetch(rcfn.Ins x) {
            string hint = x.mn switch { "prefetchnta" => "_MM_HINT_NTA", "prefetcht0" => "_MM_HINT_T0", "prefetcht1" => "_MM_HINT_T1", "prefetcht2" => "_MM_HINT_T2", _ => throw new KeyError(repr(x.mn)) };
            var o = x.ops[0];
            var a = ea(o);
            if (a.IsTup) throw new rcfn.Unsupported("prefetch of a stack slot");
            effect(new("intrin", [a.As<V>()!], 0, "i", "_mm_prefetch|" + hint, k, true));
        }

        /// <summary>rep stos / rep movs: the __stos* / __movs* intrinsics (count in rcx, destination rdi, source rsi)</summary>
        // rcsem.py:1556
        public void i_repstr(rcfn.Ins x) {
            string mn = x.mn.Words()[-1];
            long n = mn.At(-1) switch { 'b' => 8, 'w' => 16, 'd' => 32, 'q' => 64, _ => throw new KeyError(repr(mn.At(-1))) };
            if (!x.text.StartsWith("rep ") || mn.Cut(null, -1) is not ("stos" or "movs")) throw new rcfn.Unsupported(x.text.Strip());
            var (dst, cnt) = (rg("rdi", 64), rg("rcx", 64));
            var size = @const(fdiv(n, 8), 64, k);
            if (mn.Cut(null, -1) == "stos") {
                var val = rg("rax", n);
                effect(new("repstr", [dst, val, cnt], 0, "i", new Tup("__stos" + mn.At(-1), n), k, true));
            } else {
                var src = rg("rsi", 64);
                effect(new("repstr", [dst, src, cnt], 0, "i", new Tup("__movs" + mn.At(-1), n), k, true));
                wg("rsi", 64, new("add", [src, new("mul", [cnt, size], 64, "i", default, k)], 64, "i", default, k));
            }
            wg("rdi", 64, new("add", [dst, new("mul", [cnt, size], 64, "i", default, k)], 64, "i", default, k));
            wg("rcx", 64, @const(0, 64, k));
        }

        // rcsem.py:1574
        public void i_cvt(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            string mn = x.mn;
            if (mn is "cvtsi2ss" or "cvtsi2sd") {
                var v = val(s);
                wxs(d.reg, new("i2f", [v], mn == "cvtsi2ss" ? 32 : 64, "f", "s", k));
            } else if (mn is "cvttss2si" or "cvttsd2si" or "cvtss2si" or "cvtsd2si") {
                string kind = mn.Contains("ss") ? "f32" : "f64";
                var sv = s.k == "r" ? rx(s.reg, kind) : load(s, kind);
                wg(d.reg, d.w, new("f2i", [sv], d.w, "i", mn.StartsWith("cvtt") ? "t" : "r", k));
            } else if (mn is "cvtss2sd" or "cvtps2pd") {
                var sv = s.k == "r" ? rx(s.reg, "f32") : load(s, "f32");
                wx(d.reg, new("f2f", [sv], 64, "f", mn, k));
            } else if (mn is "cvtsd2ss" or "cvtpd2ps") {
                var sv = s.k == "r" ? rx(s.reg, "f64") : load(s, "f64");
                wx(d.reg, new("f2f", [sv], 32, "f", mn, k));
            } else if (mn == "cvtdq2ps") {
                var sv = s.k == "r" ? get(s.reg) : null;
                if (sv is not null && sv.op == "movd") wx(d.reg, new("i2f", [sv.a[0]], 32, "f", "s", k));
                else i_vun(x);
            } else if (mn == "cvtdq2pd") {
                var sv = s.k == "r" ? get(s.reg) : null;
                if (sv is not null && sv.op == "movd") wx(d.reg, new("i2f", [sv.a[0]], 64, "f", "s", k));
                else throw new rcfn.Unsupported("cvtdq2pd (packed)");
            } else throw new rcfn.Unsupported(mn);
        }

        // rcsem.py:1606
        public void i_movd(rcfn.Ins x) {
            var (d, s) = two(x.ops);
            long w = x.mn == "movq" ? 64 : 32;
            if (d.k == "r" && isxmm(d.reg)) {
                if (s.k == "r" && isxmm(s.reg)) {
                    wx(d.reg, get(s.reg));
                    return;
                }
                var v = s.k == "r" ? val(s) : load(s);
                wx(d.reg, new("movd", [v], 128, "v", w, k));
            } else if (s.k == "r" && isxmm(s.reg)) {
                var v = new V("fbits", [get(s.reg)], w, "i", "movd", k);
                if (d.k == "r") wg(d.reg, w, v);
                else {
                    var a = ea(d);
                    if (a.IsTup) {
                        st[new Tup("s", a[1])] = v;
                        wr[new Tup("s", a[1])] = k;
                    } else effect(new("store", [a.As<V>()!, v], w, "i", "i", k, true));
                }
            } else throw new rcfn.Unsupported(x.mn);
        }
    }

    // rcsem.py:1630
    public static rcfn.Op _imm1() => new("i") { val = 1, w = 8 };

    // rcsem.py:1636
    public static V trunc(V v, long w, long? ins = null) {
        if (v.w == w && v.t == "i") return v;
        if (v.op is "zext" or "sext" && v.a[0].w >= w) return trunc(v.a[0], w, ins);
        if (v.op == "const" && v.t == "i") {
            var c = @const(v.x, w, v.ins);
            c.blk = v.blk;
            return c;
        }
        if (v.op == "trunc") return trunc(v.a[0], w, ins);
        return new("trunc", [v], w, "i", default, ins ?? v.ins);
    }

    /// <summary>imp: the implicit zero extension of a 32-bit register write read at 64 bits (no instruction)</summary>
    // rcsem.py:1650
    public static V zext(V v, long w, long? ins = null, bool imp = false) {
        if (v.w == w) return v;
        if (v.op == "const" && v.t == "i") return @const(v.x, w, v.ins);
        if (v.op == "zext") {
            if (imp && v.x != "imp")
                // the 64-bit read of a register a movzx wrote: the 32-bit value keeps its identity (every use reads
                // the same variable; collapsed into a fresh 64-bit extension of the narrow load, each read became a
                // variable of its own), and the upper half costs no instruction
                return new("zext", [v], w, "i", "imp", ins ?? v.ins);
            return zext(v.a[0], w, ins, imp && v.x == "imp");
        }
        return new("zext", [v], w, "i", imp ? "imp" : null, ins ?? v.ins);
    }

    // rcsem.py:1666
    public static V sext(V v, long w, long? ins = null) {
        if (v.w == w) return v;
        if (v.op == "const" && v.t == "i") return @const(sval(v), w, v.ins);
        if (v.op == "sext") return sext(v.a[0], w, ins);
        return new("sext", [v], w, "i", default, ins ?? v.ins);
    }

    /// <summary>packed operations `d = op(d, s)`: intrinsic, domain (f: __m128, i: __m128i, d: __m128d)</summary>
    // rcsem.py:1708
    public static readonly Dict<string, (string, string)> VBIN = new([
        ("addps", ("_mm_add_ps", "f")), ("subps", ("_mm_sub_ps", "f")), ("mulps", ("_mm_mul_ps", "f")),
        ("divps", ("_mm_div_ps", "f")), ("minps", ("_mm_min_ps", "f")), ("maxps", ("_mm_max_ps", "f")),
        ("andps", ("_mm_and_ps", "f")), ("andnps", ("_mm_andnot_ps", "f")), ("orps", ("_mm_or_ps", "f")),
        ("xorps", ("_mm_xor_ps", "f")), ("unpcklps", ("_mm_unpacklo_ps", "f")), ("unpckhps", ("_mm_unpackhi_ps", "f")),
        ("movlhps", ("_mm_movelh_ps", "f")), ("movhlps", ("_mm_movehl_ps", "f")),
        ("cmpeqps", ("_mm_cmpeq_ps", "f")), ("cmpltps", ("_mm_cmplt_ps", "f")), ("cmpleps", ("_mm_cmple_ps", "f")),
        ("cmpunordps", ("_mm_cmpunord_ps", "f")), ("cmpneqps", ("_mm_cmpneq_ps", "f")), ("cmpnltps", ("_mm_cmpnlt_ps", "f")),
        ("cmpnleps", ("_mm_cmpnle_ps", "f")), ("cmpordps", ("_mm_cmpord_ps", "f")),
        ("cmpeqss", ("_mm_cmpeq_ss", "f")), ("cmpltss", ("_mm_cmplt_ss", "f")), ("cmpless", ("_mm_cmple_ss", "f")),
        ("cmpunordss", ("_mm_cmpunord_ss", "f")), ("cmpneqss", ("_mm_cmpneq_ss", "f")), ("cmpnltss", ("_mm_cmpnlt_ss", "f")),
        ("cmpnless", ("_mm_cmpnle_ss", "f")), ("cmpordss", ("_mm_cmpord_ss", "f")),
        ("rsqrtss", ("_mm_rsqrt_ss", "f")), ("rcpss", ("_mm_rcp_ss", "f")),
        ("addpd", ("_mm_add_pd", "d")), ("subpd", ("_mm_sub_pd", "d")), ("mulpd", ("_mm_mul_pd", "d")),
        ("divpd", ("_mm_div_pd", "d")), ("andpd", ("_mm_and_pd", "d")), ("andnpd", ("_mm_andnot_pd", "d")),
        ("orpd", ("_mm_or_pd", "d")), ("xorpd", ("_mm_xor_pd", "d")), ("unpcklpd", ("_mm_unpacklo_pd", "d")),
        ("unpckhpd", ("_mm_unpackhi_pd", "d")),
        ("pand", ("_mm_and_si128", "i")), ("pandn", ("_mm_andnot_si128", "i")), ("por", ("_mm_or_si128", "i")),
        ("pxor", ("_mm_xor_si128", "i")),
        ("paddb", ("_mm_add_epi8", "i")), ("paddw", ("_mm_add_epi16", "i")), ("paddd", ("_mm_add_epi32", "i")),
        ("paddq", ("_mm_add_epi64", "i")), ("psubb", ("_mm_sub_epi8", "i")), ("psubw", ("_mm_sub_epi16", "i")),
        ("psubd", ("_mm_sub_epi32", "i")), ("psubq", ("_mm_sub_epi64", "i")),
        ("pcmpeqb", ("_mm_cmpeq_epi8", "i")), ("pcmpeqw", ("_mm_cmpeq_epi16", "i")), ("pcmpeqd", ("_mm_cmpeq_epi32", "i")),
        ("pcmpgtb", ("_mm_cmpgt_epi8", "i")), ("pcmpgtw", ("_mm_cmpgt_epi16", "i")), ("pcmpgtd", ("_mm_cmpgt_epi32", "i")),
        ("punpcklbw", ("_mm_unpacklo_epi8", "i")), ("punpcklwd", ("_mm_unpacklo_epi16", "i")),
        ("punpckldq", ("_mm_unpacklo_epi32", "i")), ("punpcklqdq", ("_mm_unpacklo_epi64", "i")),
        ("punpckhbw", ("_mm_unpackhi_epi8", "i")), ("punpckhwd", ("_mm_unpackhi_epi16", "i")),
        ("punpckhdq", ("_mm_unpackhi_epi32", "i")), ("punpckhqdq", ("_mm_unpackhi_epi64", "i")),
        ("packssdw", ("_mm_packs_epi32", "i")), ("packsswb", ("_mm_packs_epi16", "i")), ("packuswb", ("_mm_packus_epi16", "i")),
        ("pmullw", ("_mm_mullo_epi16", "i")), ("pmulhw", ("_mm_mulhi_epi16", "i")), ("pmuludq", ("_mm_mul_epu32", "i")),
        ("pmaddwd", ("_mm_madd_epi16", "i")), ("pminsw", ("_mm_min_epi16", "i")), ("pmaxsw", ("_mm_max_epi16", "i")),
        ("pminub", ("_mm_min_epu8", "i")), ("pmaxub", ("_mm_max_epu8", "i"))
    ]);
    /// <summary>packed operations `d = op(s)`: intrinsic, operand domain, result domain</summary>
    // rcsem.py:1742
    public static readonly Dict<string, (string, string, string)> VUN = new([
        ("sqrtps", ("_mm_sqrt_ps", "f", "f")), ("rsqrtps", ("_mm_rsqrt_ps", "f", "f")), ("rcpps", ("_mm_rcp_ps", "f", "f")),
        ("cvtdq2ps", ("_mm_cvtepi32_ps", "i", "f")), ("cvttps2dq", ("_mm_cvttps_epi32", "f", "i")),
        ("cvtps2dq", ("_mm_cvtps_epi32", "f", "i")), ("sqrtpd", ("_mm_sqrt_pd", "d", "d"))
    ]);
    /// <summary>shifts: (operation, intrinsic with an immediate count, intrinsic with the count in an xmm register)</summary>
    // rcsem.py:1748
    public static readonly Dict<string, (string?, string, string?)> VSHIFT = new(new (string, (string?, string, string?))[] {
        ("pslld", (null, "_mm_slli_epi32", "_mm_sll_epi32")), ("psrld", (null, "_mm_srli_epi32", "_mm_srl_epi32")),
        ("psrad", (null, "_mm_srai_epi32", "_mm_sra_epi32")), ("psllw", (null, "_mm_slli_epi16", "_mm_sll_epi16")),
        ("psrlw", (null, "_mm_srli_epi16", "_mm_srl_epi16")), ("psraw", (null, "_mm_srai_epi16", "_mm_sra_epi16")),
        ("psllq", (null, "_mm_slli_epi64", "_mm_sll_epi64")), ("psrlq", (null, "_mm_srli_epi64", "_mm_srl_epi64")),
        ("pslldq", (null, "_mm_slli_si128", null)), ("psrldq", (null, "_mm_srli_si128", null))
    });

    /// <summary>mnemonic -> the method of Sem that runs the instruction; jcc, setcc and cmovcc are found by their beginning (Sem._run)</summary>
    // rcsem.py:1676
    public static readonly Dict<string, Action<Sem, rcfn.Ins>> _H = handlers();
    static Dict<string, Action<Sem, rcfn.Ins>> handlers() {
        Dict<string, Action<Sem, rcfn.Ins>> H = new();
        void put(Action<Sem, rcfn.Ins> f, params string[] mn) { foreach (var m in mn) H[m] = f; }
        put((s, x) => s.i_nop(x), "nop"); put((s, x) => s.i_mov(x), "mov", "movabs"); put((s, x) => s.i_movzx(x), "movzx"); put((s, x) => s.i_movsx(x), "movsx", "movsxd");
        put((s, x) => s.i_cdqe(x), "cdqe"); put((s, x) => s.i_cwde(x), "cwde"); put((s, x) => s.i_cdq(x), "cdq"); put((s, x) => s.i_cqo(x), "cqo");
        put((s, x) => s.i_lea(x), "lea"); put((s, x) => s.i_add(x), "add"); put((s, x) => s.i_sub(x), "sub"); put((s, x) => s.i_and(x), "and"); put((s, x) => s.i_or(x), "or"); put((s, x) => s.i_xor(x), "xor");
        put((s, x) => s.i_shl(x), "shl", "sal"); put((s, x) => s.i_shr(x), "shr"); put((s, x) => s.i_sar(x), "sar"); put((s, x) => s.i_rol(x), "rol"); put((s, x) => s.i_ror(x), "ror"); put((s, x) => s.i_bswap(x), "bswap");
        put((s, x) => s.i_imul(x), "imul"); put((s, x) => s.i_mul(x), "mul"); put((s, x) => s.i_idiv(x), "idiv"); put((s, x) => s.i_div(x), "div"); put((s, x) => s.i_inc(x), "inc"); put((s, x) => s.i_dec(x), "dec");
        put((s, x) => s.i_neg(x), "neg"); put((s, x) => s.i_not(x), "not"); put((s, x) => s.i_cmp(x), "cmp"); put((s, x) => s.i_test(x), "test"); put((s, x) => s.i_bt(x), "bt"); put((s, x) => s.i_btr(x), "btr");
        put((s, x) => s.i_bts(x), "bts"); put((s, x) => s.i_btc(x), "btc"); put((s, x) => s.i_sbb(x), "sbb"); put((s, x) => s.i_push(x), "push"); put((s, x) => s.i_pop(x), "pop");
        put((s, x) => s.i_xchg(x), "xchg"); put((s, x) => s.i_xadd(x), "xadd"); put((s, x) => s.i_cmpxchg(x), "cmpxchg"); put((s, x) => s.i_intrin0(x), "mfence", "pause", "lfence", "sfence");
        put((s, x) => s.i_prefetchw(x), "prefetchw"); put((s, x) => s.i_rdtsc(x), "rdtsc"); put((s, x) => s.i_jmp(x), "jmp"); put((s, x) => s.i_call(x), "call"); put((s, x) => s.i_ret(x), "ret");
        put((s, x) => s.i_stop(x), "int3", "ud2");
        put((s, x) => s.i_movss(x), "movss", "movsd"); put((s, x) => s.i_movaps(x), "movaps", "movups", "movdqa", "movdqu", "movapd", "movupd");
        put((s, x) => s.i_fadd(x), "addss", "addsd"); put((s, x) => s.i_fsub(x), "subss", "subsd"); put((s, x) => s.i_fmul(x), "mulss", "mulsd"); put((s, x) => s.i_fdiv(x), "divss", "divsd");
        put((s, x) => s.i_fmin(x), "minss", "minsd"); put((s, x) => s.i_fmax(x), "maxss", "maxsd"); put((s, x) => s.i_fsqrt(x), "sqrtss", "sqrtsd");
        put((s, x) => s.i_comiss(x), "comiss", "ucomiss", "comisd", "ucomisd"); put((s, x) => s.i_xorps(x), "xorps", "xorpd", "pxor"); put((s, x) => s.i_andps(x), "andps", "andpd");
        put((s, x) => s.i_cvt(x), "cvtsi2ss", "cvtsi2sd", "cvttss2si", "cvttsd2si", "cvtss2si", "cvtsd2si", "cvtss2sd", "cvtps2pd", "cvtsd2ss", "cvtpd2ps", "cvtdq2ps", "cvtdq2pd");
        put((s, x) => s.i_movd(x), "movd", "movq");
        put((s, x) => s.i_shufps(x), "shufps"); put((s, x) => s.i_pshuf(x), "pshufd", "pshuflw", "pshufhw"); put((s, x) => s.i_pinsrw(x), "pinsrw"); put((s, x) => s.i_pextrw(x), "pextrw");
        put((s, x) => s.i_movmsk(x), "movmskps", "movmskpd", "pmovmskb"); put((s, x) => s.i_prefetch(x), "prefetchnta", "prefetcht0", "prefetcht1", "prefetcht2");
        put((s, x) => s.i_repstr(x), "rep stosb", "rep stosw", "rep stosd", "rep stosq", "rep movsb", "rep movsw", "rep movsd", "rep movsq");
        foreach (var _mn in VBIN) H.SetDefault(_mn, (Action<Sem, rcfn.Ins>)((s, x) => s.i_vbin(x)));
        foreach (var _mn in VUN) H.SetDefault(_mn, (Action<Sem, rcfn.Ins>)((s, x) => s.i_vun(x)));
        foreach (var _mn in VSHIFT) H[_mn] = (s, x) => s.i_vshift(x);
        return H;
    }
}
