using System; using System.Linq; using System.Collections.Generic; using model;
namespace scripts;
/// <summary>reloads NAME 0xADDR.. | @FILE: known functions in which PpSsaIndirLoad 10073630 turns the second read of a place into a copy of the register that holds it already
/// (`mov r2,[P]` -> `mov r2,r1`): the traces of a place that is read twice in the source although nothing stands between the reads in the bytes -> runs/low/NAME.jsonl</summary>
public static class reloads {
    public static object? f(Val H) => new Lst<object?>(H.As<Lst<Val>>()!.Select(h => (object?)one((string)h!)));
    static Obj one(string a) {
        var R = new Lst<Val>(); string err = "";
        try {
            var c = rcprint.truth_cap(a); if (c is null) return new([("addr", a), ("err", "no source")]);
            var t = new rctrace.Tracer(); var had = new Dictionary<long, long>();
            t.on(0x10073630, (q, x) => { var m = new Mem(q, x); if (q.cstr(q.u32(q.u32(m.func) + 4), 400) is var nm && nm != c.name && !(c.name is { } w && nm.Contains(w))) { had[q.tid] = 0; return; } var i = m.tu(m.arg[0]); had[q.tid] = i.src.kind == 6 && Peep.move(i) ? i.p : 0; },
                (q, x, s) => { if (!had.TryGetValue(q.tid, out long p) || p == 0) return; var m = new Mem(q, x); var i = m.tu(p); if (i.src.no || i.src.kind != 1) return; R.Add($"{Expr.show(i, true)} line {i.line}"); });
            t.run(c.text, c.flags, timeout: 60);
        } catch (Exception e) { err = $"{errname(e)}: {e.Message.Cut(0, 90)}"; }
        return new([("addr", a), ("copies", Val.Of(R)), ("err", err)]);
    }
    public static void main(Lst<string> argv) {
        var A = argv.Skip(1).SelectMany(x => x.StartsWith('@') ? System.IO.File.ReadAllText(x[1..]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) : new[] { x }).Distinct().ToList();
        using var w = new System.IO.StreamWriter(rcpath.in_project($"runs/low/{argv[0]}.jsonl")); long n = 0, hit = 0, bad = 0;
        foreach (var Z in Pool.map("scripts.reloads.f", new Lst<object?>(A.Chunk(6).Select(z => (object?)new Lst<Val>(z.Select(x => (Val)x)))), game.procs)) foreach (var z in Z.As<Lst<Val>>()!) {
            var o = z.As<Obj>()!; w.WriteLine(Json.dumps(o)); if (o.Str("err") != "") { bad++; continue; } n++; if (o.Get("copies").As<Lst<Val>>() is { Count: > 0 }) hit++; }
        print($"{n} functions, {hit} with a second read that became a copy, {bad} failed");
    }
}
