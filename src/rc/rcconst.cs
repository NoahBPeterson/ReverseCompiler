/// <summary>rcconst: corpus scan of the game for callee-saved xmm registers that hold nothing but a constant.
///
/// The allocator keeps a constant in a callee-saved register only when that pays (rc_passes.md section 12): one load
/// and fewer than 4 uses outside loops is given up, unless the candidate cannot be folded. This scan lists the game's
/// functions by (loads, uses, uses inside a loop) per constant register, so the rule can be checked against the whole
/// game and the exceptions can be read in their solved sources.
///
///   rc rcconst scan [--target 0x142c48f30]      -> runs/const/scan.jsonl + summary
///   rc rcconst show [--target 0xVA] [--loads 1] [--uses 2] [--solved] [--n 30]</summary>
public static partial class rcconst {
    const string DOC = """
        rcconst: corpus scan of the game for callee-saved xmm registers that hold nothing but a constant.

        The allocator keeps a constant in a callee-saved register only when that pays (rc_passes.md section 12): one load
        and fewer than 4 uses outside loops is given up, unless the candidate cannot be folded. This scan lists the game's
        functions by (loads, uses, uses inside a loop) per constant register, so the rule can be checked against the whole
        game and the exceptions can be read in their solved sources.

          rc rcconst scan [--target 0x142c48f30]      -> runs/const/scan.jsonl + summary
          rc rcconst show [--target 0xVA] [--loads 1] [--uses 2] [--solved] [--n 30]

        """;
    public static readonly string OUT = rcpath.in_project("runs/const");

    static readonly Rx _XMM = re.compile(@"xmm(\d+)");
    static readonly Rx _RIP = re.compile(@"\[rip ([+-]) (0x[0-9a-f]+)\]");
    static readonly Set<string> _MOVS = ["movss", "movsd", "movaps", "movups", "movdqa", "movdqu", "movapd", "movupd"];

    /// <summary>places of `movss xmm6 .. xmm15, [rip + ..]`: f3 0f 10 [35 3d] or f3 44 0f 10 [05 0d 15 1d 25 2d 35 3d]</summary>
    static IEnumerable<long> _LOAD(Bytes tb) {
        var b = tb.b;
        for (int i = 0; i + 4 <= b.Length; i++) {
            if (b[i] != 0xf3) continue;
            if (b[i + 1] == 0x0f && b[i + 2] == 0x10 && b[i + 3] is 0x35 or 0x3d) {
                yield return i;
                i += 3;
            } else if (i + 5 <= b.Length && b[i + 1] == 0x44 && b[i + 2] == 0x0f && b[i + 3] == 0x10 && (b[i + 4] & 0xc7) == 5) {
                yield return i;
                i += 4;
            }
        }
    }

    // rcconst.py:33
    static (long, Bytes) _text(rcpe.Image img) {
        foreach (var (name, rva, vsz, raw, rsz) in img.secs)
            if (name == ".text") return (img.@base + rva, img.b.Cut(raw, raw + rsz));
        throw new SystemExit(1, "no .text");
    }

    /// <summary>the primary runtime-function record of the function a chunk belongs to (chained unwind info followed)</summary>
    // rcconst.py:40
    static (long, long, long) _root(rcpe.Image img, (long, long, long) rf, Dict<(long, long, long), (long, long, long)> memo) {
        Lst<(long, long, long)> path = [];
        var cur = rf;
        while (!memo.Has(cur)) {
            path.Add(cur);
            long o = img.off(cur.Item3 & ~1L);
            var (vf, ncodes) = (img.b.U8(o), img.b.U8(o + 2));
            if ((vf >> 3 & 4) == 0) {
                memo[cur] = cur;
                break;
            }
            long q = o + 4 + (ncodes + 1 & ~1L) * 2;
            var nxt = (img.b.U32(q), img.b.U32(q + 4), img.b.U32(q + 8));
            if (nxt == cur || path.Count > 64) {
                memo[cur] = cur;
                break;
            }
            cur = nxt;
        }
        var root = memo[cur];
        foreach (var c in path) memo[c] = root;
        return root;
    }

    /// <summary>{root record: [chunk records]} for the whole image</summary>
    // rcconst.py:63
    static Dict<(long, long, long), Lst<(long, long, long)>> _functions(rcpe.Image img) {
        Dict<(long, long, long), (long, long, long)> memo = new();
        Dict<(long, long, long), Lst<(long, long, long)>> @out = new(() => []);
        foreach (var rf in img.rf) @out[_root(img, rf, memo)].Add(rf);
        return @out;
    }

    // rcconst.py:72
    static Set<(long, long, long)> _hits(rcpe.Image img) {
        var (tva, tb) = _text(img);
        Set<(long, long, long)> @out = [];
        foreach (long m in _LOAD(tb)) {
            long va = tva + m;
            if (img.runtime_function(va) is (long, long, long) rf) @out.Add(rf);
        }
        return @out;
    }

    sealed class Reg { public Lst<(long a, long t)> loads = []; public long writes, saves, restores; public Lst<long> uses = []; }

    // rcconst.py:83
    static (long begin, long end, Lst<(long t, long a)> back, Dict<long, Reg> regs) _fn(rcpe.Image img, Cs md, Lst<(long, long, long)> chunks) {
        Lst<(long, long, string, string)> ins = [];
        foreach (var rf in sorted(chunks)) {
            long b = img.@base + rf.Item1, e = img.@base + rf.Item2;
            foreach (var i in md.disasm(img.read(b, e - b), b)) ins.Add((i.address, i.size, i.mnemonic, i.op_str));
        }
        long begin = ins[0].Item1, end = ins[-1].Item1 + ins[-1].Item2;
        Lst<(long b, long e)> spans = new(chunks.Select(rf => (img.@base + rf.Item1, img.@base + rf.Item2)));
        Lst<(long, long)> back = [];
        foreach (var (a, sz, mn, ops) in ins)
            if (mn.StartsWith("j") && ops.StartsWith("0x")) {
                long t = int64(ops, 16);
                if (t <= a && spans.Any(s => s.b <= t && t < s.e)) back.Add((t, a));
            }
        Dict<long, Reg> regs = new();
        foreach (var (a, sz, mn, ops) in ins) {
            Lst<string> parts = new(ops.SplitBy(",").Select(p => p.Strip()));
            foreach (var (k, p) in enumerate(parts))
                foreach (var m in _XMM.finditer(p)) {
                    long n = int64(m.g(1));
                    if (n < 6) continue;
                    var d = regs.SetDefault(n, () => new());
                    bool mem = p.Contains('[');
                    if (k == 0 && !mem) {
                        string src = parts.Count > 1 ? parts[1] : "";
                        var r = _RIP.search(src);
                        if (_MOVS.Has(mn) && r is not null) {
                            long tgt = a + sz + (r[1] == "+" ? int64(r.g(2), 16) : -int64(r.g(2), 16));
                            d.loads.Add((a, tgt));
                        } else if (_MOVS.Has(mn) && src.Contains("[rsp") || _MOVS.Has(mn) && src.Contains("[r11") || _MOVS.Has(mn) && src.Contains("[rbp")) d.restores += 1;
                        else {
                            d.writes += 1;
                            if (!_MOVS.Has(mn) && !mn.StartsWith("cvt") && !mn.StartsWith("xor")) d.uses.Add(a);      // two-address form: the destination is read too
                        }
                    } else if (k == 0 && mem) {
                    } else {
                        if (parts.Count > 1 && parts[0].Contains('[') && mn is "movaps" or "movdqa" && (parts[0].Contains("rsp") || parts[0].Contains("rbp") || parts[0].Contains("r11") || parts[0].Contains("rax")))
                            d.saves += 1;                          // callee-saved save: always the aligned 16-byte store
                        else d.uses.Add(a);
                    }
                }
        }
        return (begin, end, back, regs);
    }

    // rcconst.py:129
    public static (string, Lst<Obj>) scan(long? target = null) {
        var img = rcpe.image();
        var md = new Cs(64);
        var fns = _functions(img);
        Dict<(long, long, long), (long, long, long)> memo = new();
        var roots = set(_hits(img).Select(rf => _root(img, rf, memo)));
        Directory.CreateDirectory(OUT);
        Lst<Obj> rows = [];
        foreach (var root in roots) {
            var chunks = fns[root];
            var (_, _, back, regs) = _fn(img, md, chunks);
            foreach (var (n, d) in regs.Items) {
                if (!on(d.loads) || d.writes != 0) continue;        // not a register that only ever holds constants
                var tg = sorted(set(d.loads.Select(q => q.t)));
                if (target is long w && !tg.Contains(w)) continue;
                long inloop = count(d.uses, u => back.Any(q => q.t <= u && u <= q.a));
                Val hexes(IEnumerable<long> s) => Val.Of(new Lst<Val>(s.Select(q => (Val)F("0x%x", q))));
                rows.Add(new([("fn", F("0x%x", img.@base + root.Item1)), ("chunks", chunks.Count), ("reg", n),
                    ("targets", hexes(tg)), ("sec", _sec(img, tg[0])),
                    ("loads", d.loads.Count), ("uses", d.uses.Count), ("inloop", inloop), ("back", back.Count),
                    ("load_at", hexes(d.loads.Select(q => q.a))), ("use_at", hexes(d.uses))]));
            }
        }
        string p = path(OUT, on(target) ? F("scan_%x.jsonl", target!.Value) : "scan.jsonl");
        using (var f = writer(p))
            foreach (var r in rows) f.WriteLine(Json.dumps(r));
        return (p, rows);
    }

    // rcconst.py:158
    static string _sec(rcpe.Image img, long va) {
        long rva = va - img.@base;
        foreach (var (name, r, vsz, _, rsz) in img.secs)
            if (r <= rva && rva < r + max(vsz, rsz)) return name;
        return "?";
    }

    // rcconst.py:166
    static Dict<string, string?> _solved() {
        using var c = new Sql(rcpath.in_project("local/truth/ours.sqlite"), ro: true);
        return new(c.execute("select addr, state from items where state in ('submitted','taken')").Select(r => (((string)r[0]).ToLowerInvariant(), (string?)(string)r[1])));
    }

    // rcconst.py:171
    public static void summary(Lst<Obj> rows) {
        Counter<(string, long, long, string)> c = [];
        foreach (var r in rows) {
            if (r.List("targets").Count != 1 || r.Get("sec") != ".rdata") continue;
            string kind = on(r["back"]) ? "loops" : "noloop";
            c[(kind, min(r.Long("loads"), 3), min(r.Long("uses"), 6), on(r["inloop"]) ? "inloop" : "flat")] += 1;
        }
        print(F("registers holding one constant: %d", sum(c.Values)));
        print(F("%-7s %-5s %-5s %-7s %s", "fn", "loads", "uses", "where", "count"));
        foreach (var k in sorted(c)) print(F("%-7s %-5s %-5s %-7s %d", k.Item1, str(k.Item2) + (k.Item2 == 3 ? "+" : ""), str(k.Item3) + (k.Item3 == 6 ? "+" : ""), k.Item4, c[k]));
    }

    // rcconst.py:184
    public static void main(Lst<string> argv) {
        if (!on(argv)) {
            print(DOC);
            throw new SystemExit(1);
        }
        long? number(string k, long b = 10) => argv.Contains(k) ? int64(argv[argv.Index(k) + 1], (int)b) : null;
        long? tgt = number("--target", 16);
        if (argv[0] == "scan") {
            var (p, rows) = scan(tgt);
            print("wrote", p.Replace('/', '\\'), rows.Count, "rows");
            summary(rows);
            return;
        }
        if (argv[0] == "show") {
            string p = path(OUT, on(tgt) ? F("scan_%x.jsonl", tgt!.Value) : "scan.jsonl");
            Lst<Obj> rows = new(lines(p).Select(l => Json.loads(l).As<Obj>()!));
            long? loads = number("--loads"), uses = number("--uses");
            long n = number("--n") ?? 30;
            var sv = _solved();
            long k = 0;
            foreach (var r in rows) {
                if (loads is not null && r.Long("loads") != loads) continue;
                if (uses is not null && r.Long("uses") != uses) continue;
                if (argv.Contains("--flat") && on(r["inloop"])) continue;
                if (argv.Contains("--loops") && !on(r["back"])) continue;
                string? st = sv.Get(r.Str("fn"));
                if (argv.Contains("--solved") && !on(st)) continue;
                string some(string key, long? m = null) => ",".Join(r.List(key).Cut(null, m).Select(q => (string)q));
                print(F("%s xmm%-2d loads %d uses %d inloop %d back %d %s %s load %s use %s",
                    r.Str("fn"), r.Long("reg"), r.Long("loads"), r.Long("uses"), r.Long("inloop"), r.Long("back"), on(st) ? st : "-", some("targets"),
                    some("load_at", 2), some("use_at", 4)));
                k += 1;
                if (k >= n) break;
            }
            return;
        }
        print(DOC);
        throw new SystemExit(1);
    }
}
