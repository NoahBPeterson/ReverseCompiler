namespace scripts;

/// <summary>ablate LIST OUT NAME:VA=HEX+VA=HEX ..: what a pass of the compiler costs the way back. The true source of a known function is compiled with the pass switched off (bytes put over its routine, `none:` = nothing),
/// that machine code takes the function's place in memory, the reader reads it, and its text is compiled by the unchanged compiler and compared with the real bytes. More exact texts than without the switch = what a perfect
/// way back through this pass would bring. A test only: it ranks which routine to read back next. LIST = a sample name or a .json with addresses</summary>
public static class ablate {
    /// <summary>name -> address (or the bare number for a section relative place) from the unchanged object and the function's real bytes; null when these are not the same code</summary>
    static Dict<string, long>? places(rccoff.Obj o, rccoff.Sec s, long f, long va, Bytes g, long b0) {
        var P = new Dict<string, long>(); var same = new HashSet<long>();
        foreach (var (at, si, typ) in s.relocs) {
            long i = at - f; int w = typ == 1 ? 8 : 4; if (i < 0 || i + w > g.Count) continue;
            for (int k = 0; k < w; k++) same.Add(i + k);
            var y = o.syms[si]; if (y.sec == s.index && y.value >= f) continue;
            P[y.name] = typ switch { 1 => (long)g.U64(i) - (long)s.data.U64(at), 3 => b0 + g.U32(i) - s.data.U32(at), >= 4 and <= 9 => va + i + 4 + (typ - 4) + unchecked((int)g.U32(i)) - unchecked((int)s.data.U32(at)), _ => (long)g.U32(i) - s.data.U32(at) };
        }
        for (long i = 0; i < g.Count && f + i < s.data.Count; i++) if (!same.Contains(i) && g.b[i] != s.data.b[f + i]) return null;
        return P;
    }
    static byte[] put(rccoff.Obj o, rccoff.Sec s, long f, long va, long b0, Dict<string, long> P) {
        long end = s.data.Count; while (end > f + 1 && s.data.b[end - 1] == 0xcc) end--;
        var c = s.data.b[(int)f..(int)end];
        foreach (var (at, si, typ) in s.relocs) {
            long i = at - f; if (i < 0 || i >= c.Length) continue;
            var y = o.syms[si]; long a = y.sec == s.index && y.value >= f && !P.Has(y.name) ? va + y.value - f : P.TryGet(y.name, out long p) ? p : throw new KeyError("no place for " + y.name);
            if (typ == 1) BitConverter.TryWriteBytes(c.AsSpan((int)i), a + (long)s.data.U64(at));
            else BitConverter.TryWriteBytes(c.AsSpan((int)i), unchecked((int)(typ switch { 3 => a - b0 + s.data.U32(at), >= 4 and <= 9 => a + unchecked((int)s.data.U32(at)) - (va + i + 4 + (typ - 4)), _ => a + s.data.U32(at) })));
        }
        return c;
    }
    static Lst<(long, Bytes)> edits(string s) => new(s.Split('+', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).Select(x => (int64(x[0], 16), Bytes.FromHex(x[1]))));

    public static object? f(Val q) {
        string a = (string)q[0]; long va = int64(a, 16); var res = new Obj([("addr", a)]);
        try {
            var d = rcprint.truth_cap(a); if (d?.name is null) { res["err"] = "no source"; return res; }
            var im = rcpe.image(); long size = rcdec._kit_size(a) ?? 0; res["size"] = size; var g = im.read(va, size); var fl = game.flags(a); var u = im.unwind(va);
            if (u?.handler_rva is not null) { res["err"] = "handler"; return res; }
            (rccoff.Obj, rccoff.Sec, long)? made(Lst<(long, Bytes)> e) {
                var r = rccl.compile_text(d.text, d.flags, extra: e.Count == 0 ? null : e, want_obj: true, timeout: e.Count == 0 ? 60 : 10); if (r.rc != 0 || r.obj is null) return null;
                var o = new rccoff.Obj(r.obj); return o.func(d.name) is var (s, at) ? (o, s, at) : null;
            }
            if (made([]) is not var (o0, s0, f0) || places(o0, s0, f0, va, g, im.@base) is not { } P) { res["err"] = "source does not give the bytes"; return res; }
            foreach (var w in q[1].As<Lst<Val>>()!.Select(x => (string)x)) {
                string n = w.Split(':')[0]; var e = edits(w[(n.Length + 1)..]);
                try {
                    if (made(e) is not var (o, s, at)) { res[n] = "compiler stops"; continue; }
                    var c = put(o, s, at, va, im.@base, P); res[n + "_same"] = c.AsSpan().SequenceEqual(g.b.AsSpan(0, Math.Min(c.Length, g.Count))) ? 1 : 0;
                    if (e.Count > 0 && (long)res[n + "_same"] == 1 && res.Has("none")) { res[n] = res["none"]; continue; }
                    long x = im.off(va - im.@base); var keep = im.b.b.AsSpan((int)x, c.Length).ToArray(); string t;
                    c.CopyTo(im.b.b, x); rcdec._KIT_SIZE[a.ToLowerInvariant()] = c.Length;
                    try { t = rcread.start(a); } finally { keep.CopyTo(im.b.b, x); rcdec._KIT_SIZE[a.ToLowerInvariant()] = size; }
                    var r = rccmp.compile_and_compare(t, fl, va, size, "rt_fn"); res[n] = r.ok == true ? rcread.dist(r) : "text does not compile"; if (env("AB_TEXT") == "1") res[n + "_text"] = t;
                } catch (Exception ex) { res[n] = errname(ex) + ": " + ex.Message.Cut(0, 90); }
            }
        } catch (Exception ex) { res["err"] = errname(ex) + ": " + ex.Message.Cut(0, 120); if (env("PV_STACK") is { Length: > 0 }) print(ex.ToString()); }
        return res;
    }

    /// <summary>one ADDR SPEC SECS: the whole reader (options and search) in a world without the routines of SPEC: it reads the code made without them and compares its texts with it through
    /// the compiler without them. Then the text goes through the unchanged compiler against the real bytes. One process per call: the reader keeps what it knows of a function.</summary>
    static void one(string a, string w, double secs) {
        long va = int64(a, 16); string n = w.Split(':')[0]; var res = new Obj([("addr", a), ("spec", n)]);
        try {
            var d = rcprint.truth_cap(a); if (d?.name is null) { res["err"] = "no source"; print(Json.dumps(res)); return; }
            var im = rcpe.image(); long size = rcdec._kit_size(a) ?? 0; res["size"] = size; var g = im.read(va, size); var fl = game.flags(a); var e = edits(w[(n.Length + 1)..]);
            (rccoff.Obj, rccoff.Sec, long)? made(Lst<(long, Bytes)> x) {
                var r = rccl.compile_text(d.text, d.flags, extra: x.Count == 0 ? null : x, want_obj: true, timeout: x.Count == 0 ? 60 : 10); if (r.rc != 0 || r.obj is null) return null;
                var o = new rccoff.Obj(r.obj); return o.func(d.name) is var (s, at) ? (o, s, at) : null;
            }
            if (made([]) is not var (o0, s0, f0) || places(o0, s0, f0, va, g, im.@base) is not { } P) { res["err"] = "source does not give the bytes"; print(Json.dumps(res)); return; }
            if (made(e) is not var (o1, s1, at)) { res["err"] = "compiler stops"; print(Json.dumps(res)); return; }
            var c = put(o1, s1, at, va, im.@base, P); res["same"] = c.AsSpan().SequenceEqual(g.b.AsSpan(0, Math.Min(c.Length, g.Count))) ? 1 : 0;
            long x = im.off(va - im.@base); c.CopyTo(im.b.b, x); rcdec._KIT_SIZE[a.ToLowerInvariant()] = c.Length;
            if (e.Count > 0) rcbatch.compiler = (t, f) => { var r = rccl.compile_text(t, f, extra: e, want_obj: true, timeout: 20); return (r.rc, r.@out ?? "", r.obj); };
            var q = rcread.one((a, new Obj([("secs", secs), ("tops", 2)]))); rcbatch.compiler = null;
            g.b.AsSpan(0, (int)size).CopyTo(im.b.b.AsSpan((int)x)); rcdec._KIT_SIZE[a.ToLowerInvariant()] = size;
            res["low"] = q.Get("low"); res["rows"] = q.Get("rows"); if (q.Has("err") || q.Has("bug") || q.Has("unsup")) res["err"] = q.Get("err").IsNone ? q.Get("bug").IsNone ? q["unsup"] : q["bug"] : q["err"];
            if (q.Get("text") is { IsStr: true } t0) { var r = rccmp.compile_and_compare((string)t0, fl, va, size, "rt_fn"); res["real"] = r.ok == true ? rcread.dist(r) : "text does not compile"; res["text"] = t0; }
        } catch (Exception ex) { res["err"] = errname(ex) + ": " + ex.Message.Cut(0, 120); if (env("PV_STACK") is { Length: > 0 }) print(ex.ToString()); }
        print(Json.dumps(res));
    }

    public static void main(Lst<string> argv) {
        if (argv[0] == "one") { one(argv[1], argv[2], argv.Count > 3 ? float64(argv[3]) : 12); return; }
        var A = argv[0].StartsWith("0x") ? argv[0].Split(',').ToLst() : argv[0].EndsWith(".json") ? new Lst<string>(Json.load(argv[0]).As<Lst<Val>>()!.Select(x => (string)x)) : new Lst<string>(argv[0].Split(',').SelectMany(rcprint.sample));
        var V = argv.Count > 2 && argv[2].EndsWith(".json") ? new Lst<string>(Json.load(argv[2]).As<Lst<Val>>()!.Select(x => (string)x)) : argv.Cut(2); using var w = writer(rcpath.in_project($"runs/low/{argv[1]}.jsonl"), crlf: false); var ok = new Counter<string>(); long n = 0;
        foreach (var z in Pool.map("scripts.ablate.f", A.Select(a => (object?)new Tup(a, Val.Of(new Lst<Val>(V.Select(v => (Val)v))))), game.procs)) {
            var r = z.As<Obj>()!; w.WriteLine(Json.dumps(r)); w.Flush(); if (r.Has("err")) { ok[r.Str("err")]++; continue; }
            n++; foreach (var v in V.Select(x => x.Split(':')[0])) if (r[v].IsInt && (long)r[v] == 0) ok["= " + v]++; else if (!r[v].IsInt) ok["! " + v]++;
        }
        print(n, "functions,", string.Join(", ", ok.Items.Select(x => $"{x.k} {x.v}")));
    }
}
