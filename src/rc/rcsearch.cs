/// <summary>rcsearch: the candidate search of the reverse compiler (rcdec) with a two-level score.
///
/// Why: on 120 matched functions (120-900 B) 70 of the 75 failing readings already differ from the game in the
/// INSTRUCTION STREAM (other instructions, or the same ones elsewhere), and of the readings whose stream is right 40 of
/// 45 are exact.  Register rows are mostly consequences: one changed statement renames registers all over the function.
/// A search that scores by the total of differing rows (rcdec.search) therefore rejects a change that repairs the stream
/// when it shuffles registers somewhere else.
///
/// Score of a candidate = (stream, rows), compared in that order:
///     stream   rows that differ when registers, stack offsets and jump targets are blanked and the prologue / epilogue
///              saves and padding are left out (the code the source makes the compiler emit)
///     rows     the exact comparison (rccmp.compare)
///
/// Search: the canonical reading, then single changes (rcdec._plans: the per-site alternatives nearest to the differing
/// stream places first, then the global dimensions, then the other sites); a change that lowers the score is kept.  When
/// no single change helps, the pairs of the least harmful single changes are tried (two forms that only help together).
///
///     rc rcsearch ADDR [--cap 120] [--show]</summary>
public static partial class rcsearch {
    const string CALLEE = @"(?:rbx|rbp|rsi|rdi|r1[2-5]|xmm(?:[6-9]|1[0-5]))";
    static readonly Rx SAVE = re.compile(
        @"^(?:push \w+|pop \w+|(?:sub|add) rsp, \S+|mov (?:rax|r11), rsp|mov rsp, r11|lea (?:rsp|r11|rbp), .*|" +
        @"(?:mov|movaps|movups|movdqa|movsd|movss) \w+ ptr \[(?:rsp|rax|r11|rbp)[^\]]*\], " + CALLEE + "|" +
        @"(?:mov|movaps|movups|movdqa|movsd|movss) " + CALLEE + @", \w+ ptr \[(?:rsp|rax|r11|rbp)[^\]]*\])$");

    /// <summary>score of a candidate: differing rows, differing rows of the instruction stream, game addresses to look at first</summary>
    public readonly record struct Score(long rows, long stream, Lst<long> hint);
    /// <summary>result of search: rows and stream rows of the first text and of the best one, how it was reached, its text and options, number of compiles and of those that failed</summary>
    public sealed class Found { public long? first, best, stream, first_stream; public string? label, text; public long tried, errors; public Obj opts = new(); }

    /// <summary>'save' (prologue / epilogue: which callee-saved registers the function uses and where it keeps them - a
    /// consequence of register allocation), 'pad' (alignment), or 'code'</summary>
    // rcsearch.py:38
    public static string rowclass(rccmp.GI g) {
        if (g.mn is "nop" or "int3") return "pad";
        if (SAVE.match($"{g.mn} {g.ops}") is not null) return "save";
        return "code";
    }

    /// <summary>-> (stream rows, [game addresses at them]): the code rows of both sides aligned with registers, stack offsets
    /// and jump targets blanked</summary>
    // rcsearch.py:48
    public static (long, Lst<long>) stream(Lst<rccmp.GI> G, Lst<rccmp.GI> O) {
        var g = new Lst<rccmp.GI>(G.Where(q => rowclass(q) == "code"));
        var o = new Lst<rccmp.GI>(O.Where(q => rowclass(q) == "code"));
        var a = new Lst<string>(g.Select(q => rcwhy.shape(q)));
        var b = new Lst<string>(o.Select(q => rcwhy.shape(q)));
        long n = 0; var at = new Set<long>();
        foreach (var (tag, i1, i2, j1, j2) in new SequenceMatcher<string>(a, b).get_opcodes()) {
            if (tag == "equal") continue;
            n += max(i2 - i1, j2 - j1);
            foreach (var q in g.Cut(i1, i2) is var s && s.Count > 0 ? s : g.Cut(max(0, i1 - 1), i1 + 1)) at.Add(q.addr);
        }
        return (n, sorted(at));
    }

    /// <summary>res = rccmp.compile_and_compare result (ok) -> {"rows", "stream", "hint"}; hint = game addresses of the
    /// stream places, or of all differing rows once the stream is right</summary>
    // rcsearch.py:65
    public static Score score(rccmp.Res res) {
        var (s, at) = stream(res.G!, res.O!);
        return new(res.rows, s, s != 0 ? at : res.gaddr);
    }

    /// <summary>the site flips of an option set as tuples</summary>
    static Lst<Val> flips(Obj o) => new((o.Get("flip").Obj as IEnumerable<Val> ?? []).Select(f => f.As<Lst<Val>>() is Lst<Val> l ? new Tup([.. l]) : f));

    /// <summary>the change that turns the option set base into o: ({dimension: choice}, [site flips to toggle])</summary>
    // rcsearch.py:72
    public static (Obj, Lst<Val>) _delta(Obj @base, Obj o) {
        var dims = new Obj(o.Items.Where(q => q.k != "flip" && @base.Get(q.k) != q.v));
        var (fa, fb) = (flips(@base), flips(o));
        return (dims, new((fa + fb).Where(f => fa.Contains(f) != fb.Contains(f))));
    }

    // rcsearch.py:79
    public static Obj _apply(Obj o, (Obj, Lst<Val>) delta) {
        var (dims, toggled) = delta;
        var n = new Obj(o.Items);
        n.Update(dims);
        var fl = flips(o);
        foreach (var f in toggled) {
            if (fl.Contains(f)) fl = new(fl.Where(q => q != f));
            else fl = fl + (Lst<Val>)[f];
        }
        n["flip"] = Val.Of(fl);
        if (fl.Count == 0) n.Del("flip");
        return n;
    }

    /// <summary>check(text) -> None (does not compile) or {"rows", "stream", "hint"}.
    /// -> {"first", "best", "stream", "first_stream", "label", "text", "tried", "errors", "opts"}</summary>
    // rcsearch.py:95
    public static Found search(string addr, Func<string, Score?> check, long cap = 40, long pairs = 6) {
        var res = new Found();
        Obj opts = new();
        var (text, dec) = rcdec.decompile(addr, opts);
        var idx = dict(enumerate(dec.fn.ins).Select(q => (q.x.addr, q.i)));
        var seen = new Set<string> { text };

        (long, long) key(Score r) => (r.stream, r.rows);
        Lst<long> hint_of(Score r) => new(r.hint.Where(a => idx.Has(a)).Select(a => idx[a]));
        var r = check(text);
        res.tried = 1;
        (long, long)? cur = null;
        Lst<long>? hint = null;
        if (r is null) res.errors += 1;
        else {
            (cur, hint) = (key(r.Value), hint_of(r.Value));
            (res.first, res.best, res.stream, res.first_stream, res.label, res.text) = (r.Value.rows, r.Value.rows, r.Value.stream, r.Value.stream, "canonical", text);
        }
        var failed = new Set<string>();
        var labels = new Lst<string>();

        // -> (key or None, text, dec) of the candidate, None when it adds nothing new
        ((long, long) k, string t, rcdec.Dec d, Score r)? attempt(string label, Obj o) {
            string t2; rcdec.Dec d2;
            try { (t2, d2) = rcdec.decompile(addr, o); }
            catch (Exception) { return null; }                       // (Unsupported and internal faults)
            if (seen.Has(t2)) return null;
            seen.Add(t2);
            var r2 = check(t2);
            res.tried += 1;
            if (r2 is null) {
                res.errors += 1;
                return null;
            }
            return (key(r2.Value), t2, d2, r2.Value);
        }

        void accept(string label, Obj o, ((long, long) k, string t, rcdec.Dec d, Score r) got) {
            (cur, hint, opts, dec) = (got.k, hint_of(got.r), o, got.d);
            labels.Add(label);
            (res.best, res.stream, res.label, res.text, res.opts) = (got.r.rows, got.r.stream, " + ".Join(labels), got.t, o);
        }
        while (res.tried < cap && cur != (0, 0)) {
            bool progress = false;
            var singles = new Lst<((long, long) k, string label, (Obj, Lst<Val>) delta)>();
            foreach (var (label, o) in rcdec._plans(dec, opts, failed, hint)) {
                if (res.tried >= cap) break;
                var got = attempt(label, o);
                if (got is null) {
                    failed.Add(label);
                    continue;
                }
                if (cur is null || lt(got.Value.k, cur.Value)) {
                    accept(label, o, got.Value);
                    progress = true;
                    break;
                }
                failed.Add(label);
                singles.Add((got.Value.k, label, _delta(opts, o)));
            }
            if (progress) continue;
            // no single change helps: pairs of the least harmful ones
            singles.Sort(s => s.k);
            var top = singles.Cut(null, pairs);
            foreach (long i in range(top.Count)) {
                foreach (long j in range(i + 1, top.Count)) {
                    if (res.tried >= cap || progress) break;
                    string label = $"{top[i].label} & {top[j].label}";
                    var o = _apply(_apply(opts, top[i].delta), top[j].delta);
                    var got = attempt(label, o);
                    if (got is not null && lt(got.Value.k, cur!.Value)) {
                        accept(label, o, got.Value);
                        progress = true;
                    }
                }
                if (progress) break;
            }
            if (!progress) break;
        }
        return res;
    }

    // rcsearch.py:183
    public static void main(Lst<string> argv) {
        string addr = "0x" + x(int128(argv[0], 16));
        long cap = argv.Contains("--cap") ? int64(argv[argv.Index("--cap") + 1]) : 120;
        long size = rctruth.size(addr);
        var fl = rcbase.flags_for(addr);
        var last = new Dict<string, rccmp.Res>();

        Score? check(string text) {
            var r = rccmp.compile_and_compare(text, fl, int64(addr, 16), size);
            if (r.ok != true) return null;
            last[text] = r;
            return score(r);
        }
        var res = search(addr, check, cap);
        print(F("%s first %s (stream %s) -> best %s (stream %s) with %s; tried %d, compile errors %d",
            addr, res.first, res.first_stream, res.best, res.stream, res.label, res.tried,
            res.errors));
        if (argv.Contains("--show") && on(res.text)) {
            print(res.text);
            print(rccmp.show(last[res.text!], 200));
        }
    }
}
