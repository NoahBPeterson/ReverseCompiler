// the base library against results of Python: rc basetest CASES.jsonl (one [operation, arguments, result] per line)
public static class basetest {
    static Val Dbl(double d) => BitConverter.ToString(BitConverter.GetBytes(d)).Replace("-", "").ToLowerInvariant();
    static object? A(Val v) {
        if (v.As<Obj>() is Obj o) { if (o.TryGet("i", out var i)) return Num((string)i); if (o.TryGet("f", out var f)) return Bytes.FromHex((string)f).F64(0); }
        return v.Obj;
    }
    static object Num(string s) { var x = Int.Parse(s); return x >= long.MinValue && x <= long.MaxValue ? (long)x : x; }
    static Int I(Val v) => A(v) switch { long l => l, Int i => i, _ => throw new TypeError("no int") };
    static double D(Val v) => (double)A(v)!;
    static Lst<Val> L(params object?[] x) => new(x.Select(Val.Of));
    static Val LL(Lst<Val> x) => Val.Of(x);
    static Lst<string> S(Val v) => new(v.As<Lst<Val>>()!.Select(x => (string)x));
    static Val V(IEnumerable<string?> s) => Val.Of(new Lst<Val>(s.Select(x => (Val)x)));
    static Val N(IEnumerable<long> s) => Val.Of(new Lst<Val>(s.Select(x => (Val)x)));
    static Val Rec(M? m, Rx r) { if (m is null) return default; var l = L(LL(L(m.start(), m.end())), m[0]); foreach (string? g in m.groups()) l.Add(g); l.Add(m.lastindex); foreach (string k in r.names.Keys) l.Add(m[k]); return LL(l); }
    static readonly Cs md = new();
    static Val Do(string op, Lst<Val> a) {
        string s = a.Count > 0 && a[0].IsStr ? (string)a[0] : ""; long? O(int i) => a[i].IsNone ? null : (long)a[i];
        switch (op) {
            case "repr": return repr(A(a[0]));
            case "F": return F(s, A(a[1]));
            case "Fs": return LL(L(F("%s|%-5s|%5s|%r|%.2s", s, s, s, s, s)));
            case "round": { double d = D(a[0]); return Math.Abs(d) < 9e18 ? round(d) : 0; }
            case "roundn": return Dbl(round(D(a[0]), (long)a[1]));
            case "float": return Dbl(float64(s));
            case "hex": return hex(I(a[0])); case "bin": return bin(I(a[0])); case "str": return str(A(a[0])); case "bitlen": return bitlen(I(a[0])); case "popcount": return popcount(I(a[0]));
            case "fdiv": return str(fdiv(I(a[0]), I(a[1]))); case "mod": return str(mod(I(a[0]), I(a[1]))); case "fdivL": return str(fdiv((long)I(a[0]), (long)I(a[1]))); case "modL": return str(mod((long)I(a[0]), (long)I(a[1])));
            case "shr": return str(shr(I(a[0]), (long)a[1])); case "shl": return str(shl(I(a[0]), (long)a[1]));
            case "words": return V(s.Words()); case "words2": return V(s.Words(2)); case "lines": return V(s.Lines()); case "linesk": return V(s.Lines(true));
            case "strip": return V([s.Strip(), s.LStrip(), s.RStrip(), s.Strip("ab "), s.LStrip("a "), s.RStrip("b\n")]);
            case "is": return LL(L(s.IsDigit(), s.IsAlpha(), s.IsIdentifier())); case "cap": return V([s.Capitalize(), s.ToUpperInvariant(), s.ToLowerInvariant()]);
            case "enc": return s.Encode().Hex(); case "reprb": return repr(Bytes.FromHex(s)); case "sha1": return sha1(s); case "md5": return md5(s);
            case "int": return str(bigint(s, (int)(long)a[1]));
            case "find": { string t = (string)a[1]; return LL(L(s.Find(t), s.RFind(t), s.CountOf(t), s.Find(t, 2), s.Find(t, -3), s.RFind(t, 1, 4), s.StartsWith(t), s.EndsWith(t), s.StartsAt(t, 1), s.Contains(t))); }
            case "split": { string t = (string)a[1]; var (p, q, r) = s.Partition(t); var (x, y, z) = s.RPartition(t); return LL(L(V(s.SplitBy(t)), V(s.SplitBy(t, 1)), V(s.SplitBy(t, 2)), V(s.RSplitBy(t, 1)), V(s.RSplitBy(t, 2)), V([p, q, r]), V([x, y, z]))); }
            case "replace": { string t = (string)a[1]; return V([s.Replace(t, "-"), s.ReplaceN(t, "--", 1), s.ReplaceN(t, "", 2), s.ReplaceN(t, "xy", 0)]); }
            case "index": return s.Index((string)a[1]); case "rindex": return s.RIndex((string)a[1]); case "at": return s.At((long)a[1]).ToString();
            case "cut": return s.Cut(O(1), O(2)); case "step": return s.Step(O(1), O(2), (long)a[3]); case "ljust": return V([s.LJust(6), s.RJust(6), s.Times(3), s.Times(0)]);
            case "cmp": return Math.Sign(cmp(s, (string)a[1]));
            case "sorted": {
                var x = new Lst<(long, string, long)>(a[0].As<Lst<Val>>()!.Select(v => ((long)v[0], (string)v[1], (long)v[2])));
                Val P(IEnumerable<(long, string, long)> l) => LL(new(l.Select(v => LL(L(v.Item1, v.Item2, v.Item3)))));
                var c = x.Copy(); c.Sort(); if (!c.Equals(sorted(x))) throw new Exception("Sort"); c = x.Copy(); c.Sort(v => v.Item2, true); if (!c.Equals(sorted(x, v => v.Item2, true))) throw new Exception("Sort key");
                return LL(L(P(sorted(x)), P(sorted(x, v => v.Item1)), P(sorted(x, v => v.Item2, true)), P(sorted(x, v => (v.Item3, v.Item2)))));
            }
            case "max": {
                var x = new Lst<(long, string, long)>(a[0].As<Lst<Val>>()!.Select(v => ((long)v[0], (string)v[1], (long)v[2]))); Val P((long, string, long) v) => LL(L(v.Item1, v.Item2, v.Item3));
                return LL(L(P(max(x, v => v.Item1)), P(min(x, v => v.Item3)), P(max(x)), P(min(x))));
            }
            case "median": return Dbl(median(a[0].As<Lst<Val>>()!.Select(D))); case "bisect": { var x = new Lst<long>(a[0].As<Lst<Val>>()!.Select(v => (long)v)); return LL(L(bisect_left(x, (long)a[1]), bisect_right(x, (long)a[1]))); }
            case "product": return LL(new(product<long>([1, 2], [3, 4, 5], [6]).Select(x => N(x)))); case "perm": return LL(new(permutations<long>([1, 2, 3]).Select(x => N(x)))); case "comb": return LL(new(combinations<long>([1, 2, 3, 4], 2).Select(x => N(x))));
            case "rand": {
                var r = a[0].IsStr ? new Rand(s) : new Rand((long)a[0]); var l = range(50).ToLst(); r.shuffle(l); var q0 = r.sample(range(1000).ToLst(), 20); var q1 = r.sample(range(30).ToLst(), 7); var q2 = r.sample(range(100000).ToLst(), 400);
                return LL(L(N(l), N(q0), N(q1), N(q2), N(new long[] { 1, 2, 10, 1000, 1L << 40 }.Select(k => r.randrange(k)).ToArray()), N(range(9).Select(_ => r.randint(-3, 9)).ToArray()), V(range(9).Select(_ => r.choice("abcdefg").ToString()).ToArray()), LL(new(range(5).Select(_ => Dbl(r.random())))),
                    str(r.getrandbits(100)), N(range(5).Select(_ => r.randrange(3, 50, 7)).ToArray()), V(r.choices(["x", "y", "z"], [1, 5, 2.5], 12)), N(r.choices([1L, 2, 3], k: 5)), Dbl(r.uniform(-1, 5))));
            }
            case "diff": { var m = new SequenceMatcher<string>(S(a[0]), S(a[1])); return LL(L(LL(new(m.get_opcodes().Select(o => LL(L(o.tag, o.i1, o.i2, o.j1, o.j2))))), LL(new(m.get_matching_blocks().Select(o => LL(L(o.a, o.b, o.size))))), Dbl(m.ratio()))); }
            case "udiff": return V(difflib.unified_diff(S(a[0]), S(a[1]), "x", "y", (long)a[2], ""));
            case "json": { var v = Json.loads(s); return V([Json.dumps(v), Json.dumps(v, 1), Json.dumps(v, 2, true), Json.dumps(v, ascii: false), Json.dumps(v, sep: (",", ":")), repr(v)]); }
            case "re": {
                var r = re.compile(s, (long)a[1] switch { 8 => re.M, 16 => re.S, _ => 0 }); string t = (string)a[2];
                return LL(L(Rec(r.match(t), r), Rec(r.search(t), r), Rec(r.fullmatch(t), r), LL(new(r.finditer(t).Select(m => Rec(m, r)))), r.sub(@"<\g<0>>", t), r.sub("#", t, 2), V(r.split(t)), V(r.split(t, 1)), Rec(r.match(t, 4), r), Rec(r.search(t, 3), r)));
            }
            case "sub": return re.sub(s, (string)a[1], (string)a[2]); case "escape": return re.escape(s);
            case "dis": return LL(new(md.disasm(Bytes.FromHex(s), (long)a[1]).Select(i => LL(L(i.id, i.address, i.size, i.bytes.Hex(), i.mnemonic, i.op_str, N(i.groups.Select(x => (long)x)), N(i.prefix.Select(x => (long)x)), i.rex,
                LL(new(i.operands.Select(o => N([o.type, o.reg, o.imm, o.size, o.access, o.mem.segment, o.mem.@base, o.mem.index, o.mem.scale, o.mem.disp])))), LL(L(N(i.regs_access().Item1), N(i.regs_access().Item2))), V(i.operands.Where(o => o.type == 1).Select(o => i.reg_name(o.reg))))))));
        }
        throw new Exception("no such operation " + op);
    }
    public static void main(Lst<string> a) {
        var all = new Counter<string>(); var bad = new Counter<string>(); var said = new Counter<string>();
        foreach (string l in File.ReadLines(a[0])) {
            var c = Json.loads(l); string op = (string)c[0], got, want = Json.dumps(c[2]); all[op]++;
            try { got = Json.dumps(Do(op, c[1].As<Lst<Val>>()!)); } catch (Exception e) { got = Json.dumps(new Obj([("!", errname(e))])); if (e is not PyError && got != want) got += " " + e; }
            if (got == want) continue;
            bad[op]++; string key = op + (op == "F" ? (string)c[1][0] : ""); if (said[key]++ < 4) print($"{op} {Json.dumps(c[1]).Cut(0, 300)}\n   want {want.Cut(0, 400)}\n   got  {got.Cut(0, 400)}");
        }
        print(string.Join(", ", all.Items.Select(x => $"{x.k} {x.v}" + (bad[x.k] > 0 ? $" ({bad[x.k]} WRONG)" : "")))); print(all.Values.Sum(), "cases,", bad.Values.Sum(), "different");
    }
}

/// <summary>rc bigtest FILE.json CASES.jsonl: values read out of a large table (Big) against [key, value] lines of Python</summary>
public static class bigtest {
    public static void main(Lst<string> a) {
        double t = time(); var B = new Big(a[0]); double t1 = time(); long n = 0, bad = 0;
        foreach (string l in lines(a[1])) { var c = Json.loads(l).As<Lst<Val>>()!; n++; if (B.Get((string)c[0]) != c[1]) { if (bad++ < 5) print("different:", c[0]); } }
        print(F("%d keys, opened in %.2f s; %d values compared in %.2f s, %d different; %d MB of own memory", B.Count, t1 - t, n, time() - t1, bad, System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 >> 20));
    }
}
