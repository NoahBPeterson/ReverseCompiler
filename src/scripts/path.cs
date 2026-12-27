namespace scripts;

/// <summary>path FILE.cpp ROUTINE [name=FUNCTION] [op=52c] [full=1] [max=20]: the way the real compiler takes through one of its routines, call by call: the tuple handed over in ecx (opcode, kinds of the sources), then the
/// jumps with their condition, `+` taken, `-` not taken; a jump out of the routine names its address (cold parts lie elsewhere).  Calls with the same way are counted together.  For the question
/// which branch of a routine was taken, without guessing from the outcome</summary>
public static class path {
    static readonly Rx LINE = re.compile(@"^([0-9a-f]{8})\s+(\S+)\s*(.*)$");
    public static void main(Lst<string> argv) {
        string? opt(string k) => argv.FirstOrDefault(x => x.StartsWith(k + "="))?[(k.Length + 1)..];
        var P = new Lst<string>(argv.Where(x => !x.Contains('='))); string text = read(P[0]), rout = P[1]; string? fn = opt("name"); long? op = opt("op") is { } o ? int64(o, 16) : null; long most = int64(opt("max") ?? "20");
        var (va, size, L) = c2asm.disasm(rout);
        var I = new Lst<(long a, string m, string x)>(L.Select(z => LINE.match(z)).Where(m => m is not null).Select(m => (int64(m![1]!, 16), m[2]!, m[3]!)));
        var at = new Dict<long, int>(); for (int i = 0; i < I.Count; i++) at[I[i].a] = i;
        var heads = new Set<long>(); var jump = new Dict<long, (string cond, long to)>();           // block starts; the conditional jumps
        for (int i = 0; i < I.Count; i++) {
            if (!I[i].m.StartsWith('j')) continue;
            long to = I[i].x.StartsWith("0x") ? int64(I[i].x.Split(' ')[0], 16) : 0;
            if (at.Has(to)) heads.Add(to);
            if (i + 1 < I.Count) heads.Add(I[i + 1].a);
            if (I[i].m != "jmp") {
                int c = i - 1; while (c > 0 && I[c].m is not ("cmp" or "test" or "bt" or "sub" or "and" or "or" or "add" or "dec" or "inc" or "sete" or "setne")) c--;
                jump[I[i].a] = ($"{I[c].m} {I[c].x} {I[i].m}", to);
            }
        }
        var W = new Dict<string, (long n, string first)>(); var S = new Lst<(string head, Lst<long> way)>();
        var t = new rctrace.Tracer(); var il = new rcil.IL(t);
        bool mine() => fn is null || t.cstr(t.u32(t.u32(il.func()) + 4), 400).Contains(fn);
        t.on(rout, (Func<rctrace.Tracer, rctrace.Ctx, Val>)((q, c) => {
            string h = "";
            try {
                long x = c.ecx, k = q.u32(x + 8); h = F("%x(", k);
                for (long s = q.u32(x + 0x30); s != 0 && h.Length < 60; s = q.u32(s + 4)) h += F("%x ", q.u8(s + 0xc));
                h += ")";
                if (op is not null && k != op) h = "";
            } catch (Exception) { h = "?"; }
            S.Add((mine() ? h : "", []));
            return default;
        }), (Action<rctrace.Tracer, rctrace.Ctx, Val>)((q, c, s) => {
            if (S.Count == 0) return;
            var (h, w) = S[^1]; S.Pop();
            if (h == "") return;
            var T = new Lst<string>(); w.Insert(0, va);
            for (int b = 0; b < w.Count; b++) {                                         // the end of every block it went through: which way
                int i = at[w[b]];
                while (i + 1 < I.Count && !I[i].m.StartsWith('j') && I[i].m != "ret" && !heads.Has(I[i + 1].a)) i++;
                if (!jump.TryGet(I[i].a, out var j)) continue;
                long next = b + 1 < w.Count ? w[b + 1] : 0;
                T.Add($"{I[i].a:x} {j.cond}: " + (next == j.to ? "+" : next != 0 && i + 1 < I.Count && next == I[i + 1].a ? "-" : $"leaves the routine ({j.to:x})?"));
            }
            if (opt("raw") is not null) print("   " + string.Join(" ", w.Select(z => $"{z:x}")));
            string key = opt("full") is not null ? string.Join("\n      ", T) : string.Join(" ", T.Select(z => z.Split(' ')[0][3..] + z[^1]));
            var (n, f) = W.Get(key, (0, h)); W[key] = (n + 1, f);
        }));
        foreach (long a in heads) if (a != va) t.on(a, (Action<rctrace.Tracer, rctrace.Ctx>)((q, c) => { if (S.Count > 0) S[^1].way.Add(a); }));
        var r = t.run(text, ((string)text).StartsWith("// cl ") ? ((string)text).Split((char)10)[0][6..].Split() : ["/O2"]);
        print("rc", r["rc"], "ways", W.Count);
        foreach (var (k, v) in W.Items.OrderByDescending(z => z.v.n).Take((int)most)) print($"  {v.n,4} x {v.first}\n      {k}");
    }
}
