/// <summary>rcil: the compiler's own instruction list (tuples) of the function being compiled, read at pass boundaries.
/// 
/// Built on rctrace (own tracer).  Layout as read in the decompile (Tuple::CmpLeafs, CmpMemRefFields, FindSrcSym,
/// FindDstSym, NColInitializeSyms):
///   current function   thread data +0xdccc; first tuple = *(*(*(func + 8)) + 0x1c); next tuple +4
///   tuple              +8 opcode, +0xc kind, +0xd flags (bit 0: instruction), +0x10 type word (size &amp; 0xfff, class
///                      >> 12 &amp; 0x1f), +0x20 line (16 bit), +0x30 source operands, +0x34 destination operands
///   non-instructions   kind 0x16 pragma, 0x17 entry, 0x18 exit, 0x19 block, 0x1a label
///   operand (leaf)     +4 next, +0xc kind, +0x10 type word
///      1 register      +0x24 symbol (virtual or physical register), +0x28 physical register once assigned
///      2, 3 symbol     +0x24 symbol
///      4 code address  +0x24 label / function
///      5, 6 memory     +0x38 displacement, +0x1c bits 0..3 scale (logarithm), +0x2c symbol, +0x30 base leaf, +0x34 index leaf
///      7 integer       +0x28 (64 bit)
///      8 float         +0x24..
///      0xa symbol set, 0xb id
///   symbol (100 bytes) +0 type word, +4 front-end record (its +4: name), +8 flags, +0xc base symbol, +0x20 id
///                      (register number for a physical register), +0x24 size, +0x28 offset; physical registers
///                      are the table at thread data +0x113f4 (0x16c entries)
/// 
///     il = IL(tracer)                       # inside a hook:
///     rows = il.read()                      # [{"i", "p", "op", "kind", "fl", "line", "dst": [...], "src": [...]}]
///     text = il.text(rows)                  # one line per tuple, canonical names (diffable between two builds)
/// 
///     stages(text, flags, points) -> {"rc", "funcs", "stages": [(point, function ordinal, [lines])]}
/// CLI:  rcil FILE.cpp [--flags "/O2 .."] [--at NAME:enter|leave ...] [--fn N] [--name SUBSTR] [--brief]
///       [--defs]   (--defs: ' after a symbol that has a definition link; --brief: no block / entry / exit lines)
///       default points: the pass boundaries from the IL as read in to the emitter.</summary>
public static partial class rcil {
    const string DOC = """
        rcil: the compiler's own instruction list (tuples) of the function being compiled, read at pass boundaries.

        Built on rctrace (own tracer).  Layout as read in the decompile (Tuple::CmpLeafs, CmpMemRefFields, FindSrcSym,
        FindDstSym, NColInitializeSyms):
          current function   thread data +0xdccc; first tuple = *(*(*(func + 8)) + 0x1c); next tuple +4
          tuple              +8 opcode, +0xc kind, +0xd flags (bit 0: instruction), +0x10 type word (size & 0xfff, class
                             >> 12 & 0x1f), +0x20 line (16 bit), +0x30 source operands, +0x34 destination operands
          non-instructions   kind 0x16 pragma, 0x17 entry, 0x18 exit, 0x19 block, 0x1a label
          operand (leaf)     +4 next, +0xc kind, +0x10 type word
             1 register      +0x24 symbol (virtual or physical register), +0x28 physical register once assigned
             2, 3 symbol     +0x24 symbol
             4 code address  +0x24 label / function
             5, 6 memory     +0x38 displacement, +0x1c bits 0..3 scale (logarithm), +0x2c symbol, +0x30 base leaf, +0x34 index leaf
             7 integer       +0x28 (64 bit)
             8 float         +0x24..
             0xa symbol set, 0xb id
          symbol (100 bytes) +0 type word, +4 front-end record (its +4: name), +8 flags, +0xc base symbol, +0x20 id
                             (register number for a physical register), +0x24 size, +0x28 offset; physical registers
                             are the table at thread data +0x113f4 (0x16c entries)

            il = IL(tracer)                       # inside a hook:
            rows = il.read()                      # [{"i", "p", "op", "kind", "fl", "line", "dst": [...], "src": [...]}]
            text = il.text(rows)                  # one line per tuple, canonical names (diffable between two builds)

            stages(text, flags, points) -> {"rc", "funcs", "stages": [(point, function ordinal, [lines])]}
        CLI:  rcil FILE.cpp [--flags "/O2 .."] [--at NAME:enter|leave ...] [--fn N] [--name SUBSTR] [--brief]
              [--defs]   (--defs: ' after a symbol that has a definition link; --brief: no block / entry / exit lines)
              default points: the pass boundaries from the IL as read in to the emitter.

        """;
    public static readonly Lst<string> R64 = ["rax", "rcx", "rdx", "rbx", "rsp", "rbp", "rsi", "rdi", "r8", "r9", "r10", "r11", "r12", "r13", "r14",
        "r15"];
    public static readonly Lst<string> R32 = ["eax", "ecx", "edx", "ebx", "esp", "ebp", "esi", "edi", .. range(8, 16).Select(i => $"r{i}d")];
    public static readonly Lst<string> R16 = ["ax", "cx", "dx", "bx", "sp", "bp", "si", "di", .. range(8, 16).Select(i => $"r{i}w")];
    public static readonly Lst<string> R8 = ["al", "cl", "dl", "bl", "spl", "bpl", "sil", "dil", .. range(8, 16).Select(i => $"r{i}b")];
    public static readonly Dict<long, string> REGNAME = new(range(16).SelectMany(i => new[] { (1 + i, R64[i]), (17 + i, R32[i]), (33 + i, R16[i]), (49 + i, R8[i]) }));
    public static readonly Dict<long, string> NONINSTR = new([(0x16, "pragma"), (0x17, "entry"), (0x18, "exit"), (0x19, "block"), (0x1a, "label")]);
    // opcode names learnt from probes (machine level after Lower unless noted); unknown ones print as op_xxx
    public static readonly Dict<long, string> OPNAME = new();

    public static bool SHOWDEF = false;
    public static readonly Lst<string> DEFAULT_POINTS = ["GlobalOptimize:enter", "GlobalOptimize:leave", "Lower:enter", "Lower:leave", "Peeps:leave",
        "NColor:enter", "NColor:leave", "Schedule:enter", "Schedule:leave", "EncEmitFunc:enter"];

    // rcil.py:57
    public static string regname(long i) => REGNAME.TryGet(i, out var n) ? n : $"reg{i}";

    /// <summary>is a text a name: not empty, and nothing but visible characters</summary>
    internal static bool visible(string nm) => nm != "" && nm.All(ch => 32 < ch && ch < 127);

    // rcil.py:61
    public class IL {
        public readonly rctrace.Tracer t;
        /// <summary>per thread: c2 compiles functions on several threads at once.  syms: the symbols read so far, pb: the table of the physical registers</summary>
        public sealed class State { public Dict<long, Sym> syms = new(); public long? pb; }
        public readonly Dict<long, State> _st = new();

        // rcil.py:62
        public IL(rctrace.Tracer t) { this.t = t; }

        // rcil.py:66
        public State _S() => _st.SetDefault(t.tid, () => new());

        public Dict<long, Sym> _syms => _S().syms;
        public long? _pb { get => _S().pb; set => _S().pb = value; }

        // rcil.py:72
        public void reset() => _st.Pop(t.tid, null!);

        // rcil.py:75
        public long func() => t.u32(t.tls() + 0xdccc);

        // rcil.py:78
        public Sym sym(long s) {
            if (_syms.TryGet(s, out var known)) return known;
            _pb ??= t.u32(t.tls() + 0x113f4);
            Bytes b; Sym d;
            try {
                b = t.mem(s, 0x48);
            } catch (MemoryError) {
                d = new Sym { p = s, id = -1, phys = 0, name = "?" + x(s), size = 0, fl = 0, type = 0, lt = 0 };
                _syms[s] = d;
                return d;
            }
            long fe = b.U32(4);
            bool phys = _pb <= s && s < _pb + 0x16c * 100;
            d = new Sym { p = s, id = b.U32(0x20), type = b.U32(0), fl = b.U32(8), @base = b.U32(0xc), size = b.U32(0x24), off = b.U32(0x28), lt = b.U32(0x38),
                phys = phys ? 1 : 0, name = null };
            if (fe != 0 && !phys)
                try {
                    string nm = t.cstr(t.u32(fe + 4), 120);
                    if (visible(nm)) d.name = nm;
                } catch (MemoryError) {
                }
            _syms[s] = d;
            return d;
        }

        // rcil.py:105
        public string symtext(long s) {
            var d = sym(s);
            if (on(d.phys)) return regname(d.id!.Value);
            return on(d.name) ? d.name : $"t{d.id}";
        }

        // rcil.py:111
        public Leaf leaf(long p, long depth = 0) {
            var b = t.mem(p, 0x40);
            long kind = b[0xc];
            long g(long o) => b.U32(o);
            long ty = g(0x10);
            var o = new Leaf { p = p, k = kind, next = g(4), size = ty & 0xfff, cls = ty >> 12 & 0x1f };
            if (kind == 1) {
                o.sym = g(0x24);
                long ph = g(0x28);
                if (ph != 0)
                    try {
                        o.phys = t.u32(ph + 0x20);
                    } catch (MemoryError) {
                    }
            } else if (kind is 2 or 3) {
                o.sym = g(0x24);
            } else if (kind == 4) {
                o.target = g(0x24);
            } else if (kind is 5 or 6) {
                o.disp = b.I32(0x38);
                o.scale = g(0x1c) & 0xf;
                o.msym = g(0x2c);
                o.@base = g(0x30);
                o.index = g(0x34);
            } else if (kind == 7) {
                o.val = b.I64(0x28);
            } else if (kind == 8) {
                o.fbytes = b.Cut(0x24, 0x34).Hex();
            } else if (kind == 0xb) {
                o.val = g(0x24);
            }
            return o;
        }

        // rcil.py:144
        public Lst<Leaf> leaves(long p) {
            var @out = new Lst<Leaf>(); long guard = 0;
            while (p != 0 && guard < 200) {
                var o = leaf(p);
                @out.Add(o);
                p = o.next!.Value;
                guard += 1;
            }
            return @out;
        }

        /// <summary>every tuple of the current function, in list order</summary>
        // rcil.py:153
        public Lst<Row> read(long? func = null) {
            long f = func is long q && q != 0 ? q : this.func();
            long p = t.u32(t.u32(t.u32(f + 8)) + 0x1c);
            var rows = new Lst<Row>(); long i = 0;
            while (p != 0 && i < 200000) {
                i += 1;
                var b = t.mem(p, 0x38);
                long kind = b[0xc], fl = b[0xd];
                var r = new Row { i = i, p = p, kind = kind, fl = fl, op = b.U32(8) & 0xffff,
                    line = b.U16(0x20), ty = b.U32(0x10),
                    cc = b[0xf], e = b[0xe],                 // +0xf: condition code of a branch / setcc / cmov
                    sz = b.U32(0x24) };                      // +0x24: encoded size once EncEmitFunc ran
                if ((fl & 1) != 0) {
                    r.src = leaves(b.U32(0x30));
                    r.dst = leaves(b.U32(0x34));
                } else if (kind == 0x1a) {
                    r.label = b.U32(0x28);
                }
                rows.Add(r);
                p = b.U32(4);
            }
            return rows;
        }

        // ---- text
        /// <summary>' after a symbol that has a definition link (symbol +0x18: the one tuple that defines it; the address
        /// builder and the copy passes follow it).  Read fresh: the link changes from pass to pass.  Only with
        /// SHOWDEF (CLI --defs), so stored snapshots keep their old text.</summary>
        // rcil.py:178
        public string _defmark(long s) {
            if (!SHOWDEF || on(sym(s).phys)) return "";
            try {
                return t.u32(s + 0x18) != 0 ? "'" : "";
            } catch (MemoryError) {
                return "";
            }
        }

        // rcil.py:189
        public string leaftext(Leaf o, Dict<long, Leaf> by_p, Dict<long, string> names) {
            long k = o.k;
            if (k == 1) {
                long y = o.sym!.Value;
                string s = symtext(y) + _defmark(y);
                if (o.phys is long ph && !on(sym(y).phys)) s += "=" + regname(ph);
                return s;
            }
            if (k is 2 or 3) return (k == 3 ? "&" : "") + symtext(o.sym!.Value) + _defmark(o.sym.Value) + "." + o.size;
            if (k == 4) return "@" + (names.TryGet(o.target!.Value, out var to) ? to : x(o.target.Value));
            if (k is 5 or 6) {
                var parts = new Lst<string>();
                if (on(o.msym)) parts.Add(symtext(o.msym!.Value));
                if (on(o.@base)) parts.Add(leaftext(by_p.Get(o.@base!.Value) ?? leaf(o.@base.Value), by_p, names));
                if (on(o.index)) parts.Add(leaftext(by_p.Get(o.index!.Value) ?? leaf(o.index.Value), by_p, names) + "*" + (1L << (int)o.scale!.Value));
                if (on(o.disp) || parts.Count == 0) parts.Add(str(o.disp!.Value));
                return (k == 5 ? "lea" : "") + "[" + "+".Join(parts) + "]." + o.size;
            }
            if (k == 7) return "#" + str(o.val!.Value);
            if (k == 8) return "#f" + o.fbytes!.Cut(0, 16);
            if (k == 0xa) return "{set}";
            return $"k{k}";
        }

        /// <summary>canonical lines: tuple pointers replaced by ordinals, so two builds can be diffed</summary>
        // rcil.py:220
        public Lst<string> text(IEnumerable<Row> rows, bool addr = false) {
            var names = new Dict<long, string>();
            foreach (var r in rows) if (r.kind == 0x1a) names[r.p!.Value] = $"L{names.Count + 1}";
            var @out = new Lst<string>();
            foreach (var r in rows) {
                if ((r.fl & 1) == 0) {
                    string kd = NONINSTR.TryGet(r.kind, out var kn) ? kn : F("kind%#x", r.kind);
                    if (r.kind == 0x1a) @out.Add(names[r.p!.Value] + ":");
                    else if (r.kind is 0x17 or 0x18) @out.Add("  -- " + kd);
                    else if (r.kind == 0x19) @out.Add("  -- block");
                    continue;
                }
                var all = r.src! + r.dst!;
                var by_p = new Dict<long, Leaf>(all.Select(o => (o.p!.Value, o)));
                var inner = new Set<long?>();
                foreach (var o in all)
                    if (o.k is 5 or 6) {
                        inner.Add(o.@base);
                        inner.Add(o.index);
                    }
                Lst<string> d = new(r.dst!.Where(o => !inner.Has(o.p) && o.k != 0xa).Select(o => leaftext(o, by_p, names)));
                Lst<string> s = new(r.src!.Where(o => !inner.Has(o.p) && o.k != 0xa).Select(o => leaftext(o, by_p, names)));
                string op = OPNAME.TryGet(r.op, out var on_) ? on_ : F("op_%03x", r.op);
                @out.Add(F("  %-8s %s%s%s    ; line %d", op, ", ".Join(d), d.Count > 0 || s.Count > 0 ? " <- " : "", ", ".Join(s),
                    r.line));
            }
            return @out;
        }
    }

    /// <summary>-> (result of the run, [(point, function ordinal, [lines], rows)], {function ordinal: decorated name})</summary>
    // rcil.py:251
    public static (Obj r, Lst<(string point, long fn, Lst<string> lines, Lst<Row> rows)> stages, Dict<long, string> fnames) stages(
        string text, IEnumerable<string> flags, IEnumerable<string>? points = null, string? patch = null) {
        var t = new rctrace.Tracer(patch: patch);
        var il = new IL(t);
        var got = new Lst<(string, long, Lst<string>, Lst<Row>)>();
        // (function record, name) -> ordinal; thread -> function last shown; ordinal -> name
        var seen = new Dict<(long, string), long>(); var last = new Dict<long, (long, string)>(); var fnames = new Dict<long, string>();

        void snap(string point) {
            long f; string nm;
            try {
                f = il.func();
            } catch (MemoryError) {
                return;
            }
            try {
                nm = t.cstr(t.u32(t.u32(f) + 4), 400);         // decorated name: a function record is reused, its
            } catch (MemoryError) {                            // address alone does not identify the function
                nm = "";
            }
            long fn = seen.SetDefault((f, nm), seen.Count);
            fnames[fn] = nm;
            if (!last.TryGet(t.tid, out var was) || was != (f, nm)) {
                last[t.tid] = (f, nm);
                il.reset();
            }
            try {
                var rows = il.read(f);
                got.Add((point, fn, il.text(rows), rows));
            } catch (MemoryError e) {
                got.Add((point, fn, ["  !! " + e.Message], []));
            }
        }

        Lst<string> P = new(points ?? []);
        foreach (string pt in P.Count > 0 ? P : DEFAULT_POINTS) {
            var w = pt.SplitBy(":");
            if (w.Count != 2) throw new ValueError(w.Count < 2 ? $"not enough values to unpack (expected 2, got {w.Count})" : "too many values to unpack (expected 2)");
            long name = w[0].StartsWith("0x") ? int64(w[0], 16) : t.addr(w[0]);      // an address, for names that are not unique
            if (w[1] == "enter") t.on(name, enter: (t, c) => { snap(pt); });
            else t.on(name, enter: (t, c) => 1, leave: (t, c, saved) => snap(pt));
        }
        var r = t.run(text, flags);
        return (r, got, fnames);
    }

    // rcil.py:294
    public static void main(Lst<string> argv) {
        if (argv.Count == 0) {
            print(DOC);
            throw new SystemExit(2);
        }
        Lst<string> flags = ["/O2"], points = []; long? fn = null; string? name = null; bool brief = false;
        long i = 1;
        while (i < argv.Count) {
            if (argv[i] == "--flags") {
                flags = argv[i + 1].Words();
                i += 1;
            } else if (argv[i] == "--at") {
                points.Add(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--fn") {
                fn = int64(argv[i + 1]);
                i += 1;
            } else if (argv[i] == "--defs") {
                SHOWDEF = true;
            } else if (argv[i] == "--name") {
                name = argv[i + 1];
                i += 1;
            } else if (argv[i] == "--brief") {
                brief = true;
            }
            i += 1;
        }
        var (r, L, fnames) = stages(read(argv[0]), flags, points.Count > 0 ? points : null);
        print("rc", r["rc"], "snapshots", L.Count);
        if (r["rc"].Truth) print(r.Str("out").Cut(0, 500));
        var prev = new Dict<long, Lst<string>>();
        foreach (var (pt, k, lines0, _) in L) {
            string nm = fnames.Get(k, "");
            if (fn is not null && k != fn) continue;
            if (name is not null && !nm.Contains(name)) continue;
            var lines = brief ? new(lines0.Where(ln => !ln.StartsWith("  -- "))) : lines0;
            if (lines == prev.Get(k)) {
                print(F("== %s (%d %s): unchanged", pt, k, nm));
                continue;
            }
            print(F("== %s (%d %s): %d lines", pt, k, nm, lines.Count));
            foreach (string ln in lines) print(ln);
            prev[k] = lines;
        }
    }
}
