using System;
using System.Collections.Generic;
using System.Linq;
namespace model;

/// <summary>Everything a pass leaves behind in symbols, instructions and operands, word by word (PV_STATE=1): numbers have to be equal, of addresses only whether there is one. For the state a later pass reads and no list shows</summary>
static class State {
    static bool number(long v) => v < 0x10000 || v > 0xffff0000;
    static string? word(Mem a, long p, Mem b, long q, long off) { long x = a.u32(p + off), y = b.u32(q + off); return x == y || !number(x) && !number(y) ? null : $"+{off:x}: model {(number(x) ? x.ToString("x") : "address")}, real {(number(y) ? y.ToString("x") : "address")}"; }
    static string tuple(Tu x) => $"{x.op:x} {string.Join(",", x.dsts().Select(o => Expr.show(o)))} <- {string.Join(",", x.srcs().Select(o => Expr.show(o)))}";
    static readonly bool on = Environment.GetEnvironmentVariable("PV_STATE") == "1";
    internal static IEnumerable<string> compare(Mem a, Mem b) {
        if (!on) yield break; var B = b.symbols().Where(v => v.cls != 0x10).ToDictionary(v => v.id); var seen = new HashSet<string>();
        foreach (var w in B.Values.Where(w => w.cls == 7 && w.@base == w && a.symbols().First(z => z.id == w.id) is { } z && a.u32(z.p + 4) == 0 && b.u32(w.p + 4) != 0).Take(1)) yield return $"state: front end record of {w.id} {b.u32(w.p + 8):x}: " + string.Join(" ", Enumerable.Range(0, 0x20).Select(i => b.u32(b.u32(w.p + 4) + i * 4).ToString("x")));
        foreach (var v in a.symbols()) if (v.cls != 0x10 && B.TryGetValue(v.id, out var w)) for (long o = 0; o < 0x64; o += 4) if (word(a, v.p, b, w.p, o) is { } s && seen.Add($"sym {v.cls} {o}")) yield return $"state: symbol {v.id} class {v.cls} {s}" + (o != 0x18 ? "" : v.def.no ? " | real " + tuple(w.def) : " | model " + tuple(v.def) + (v.@base == v ? "" : " (a part)") + " used by " + string.Join(";", a.list().Where(x => x.instr && x.srcs().Any(c => c.kind == 1 && c.sym == v)).Take(2).Select(tuple)));
        foreach (var (x, y) in a.list().Zip(b.list())) {
            foreach (long o in new long[] { 0xc, 0x14, 0x18, 0x1c, 0x24, 0x28, 0x2c, 0x38, 0x3c, 0x40, 0x48 }) if ((o < 0x30 || x.instr && (x.kind == 0xe || o < 0x40)) && word(a, x.p, b, y.p, o) is { } s && seen.Add($"ins {x.kind} {o}")) yield return $"state: instruction {x.op:x} kind {x.kind:x} {s}";
            if (x.kind == 0x1a) foreach (long o in new long[] { 0x34, 0x35, 0x3f, 0x47 }) if (a.u8(a.u32(x.p + 0x2c) + o) is var p && b.u8(b.u32(y.p + 0x2c) + o) is var q && p != q) yield return $"state: a label, symbol +{o:x}: model {p:x}, real {q:x}";
            if (!x.instr) continue;
            foreach (var (c, d) in x.dsts().Concat(x.srcs()).Zip(y.dsts().Concat(y.srcs()))) if (c.op != d.op && seen.Add($"code {c.op} {d.op}")) yield return $"state: opcode of an operand of {x.op:x}: model {c.op:x}, real {d.op:x}, {Expr.show(d)}";
            foreach (var (c, d) in x.dsts().Concat(x.srcs()).Zip(y.dsts().Concat(y.srcs()))) foreach (long o in new long[] { 0xc, 0x14, 0x18, 0x1c, 0x24, 0x28, 0x2c, 0x38, 0x3c }) if ((o < 0x2c || c.kind is 5 or 6) && word(a, c.p, b, d.p, o) is { } s && seen.Add($"op {c.kind} {o}")) yield return $"state: operand {c.op:x} kind {c.kind:x} of {x.op:x} {s}";
        }
        foreach (var (x, y) in a.blocks().Zip(b.blocks())) for (long o = 0; o < 0xc8; o += 4) if (word(a, x.p, b, y.p, o) is { } s && seen.Add($"blk {o}")) yield return $"state: block {x.id} {s}";
        for (long o = 0; o < 0x100; o += 4) if (word(a, a.func, b, b.func, o) is { } s) yield return $"state: function {s}";
        for (long o = 0xd000; o < 0x12600; o += 4) if (word(a, a.tls, b, b.tls, o) is { } s) yield return $"state: thread {s}";
    }
}
