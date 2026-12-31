using System;
using System.Collections.Generic;
using System.Linq;

namespace model;

/// <summary>Two lists in front of the register allocator (NColor 10066390) side by side: the one of a known source and the one of our text.  Each value (life) is found by the registers it has in the finished instructions; with the instructions paired by what they calculate (rcrun.partners) one sees which
/// values of ours are one in the source, which one of ours is several there, and in what the ones that belong together differ.  A test with a known answer, never part of the reader</summary>
public sealed partial class ColorWhy {
    bool keepSeats;
    /// <summary>for each finished instruction: register and whether it is written -> the value; and all values</summary>
    public List<long> lineof = [];
    public (List<Dictionary<(string, bool), long>> at, List<One> lives) seats() {
        keepSeats = true; try {
            var L = trial(null, true, out _); var no = finished.Select((p, i) => (p, i)).ToDictionary(q => q.p, q => q.i); var A = finished.Select(_ => new Dictionary<(string, bool), long>()).ToList();
            foreach (var o in L) foreach (var p in o.parts) foreach (long t in p.at) if (tuple.TryGetValue(t, out long x) && no.TryGetValue(x, out int i)) { if (o.writes.Contains(t)) A[i][(p.got, true)] = o.no; if (o.reads.Contains(t)) A[i][(p.got, false)] = o.no; }
            lineof = [.. finished.Select(p => m.tu(p).line)]; return (A, L);
        } finally { keepSeats = false; }
    }
    /// <summary>which variables of the source a value belongs to: name (with the number of the live range), t for a temporary of the compiler</summary>
    string tagged(Life l, Dictionary<long, long> T) {
        var N = new SortedSet<string>(StringComparer.Ordinal); foreach (long t in l.defs.Concat(l.seen).Distinct()) { if (!T.TryGetValue(t, out long at)) continue; var x = m.tu(at); foreach (var o in x.dsts().Concat(x.srcs())) {
            if (o.no || o.kind != 1 || o.sym.no || (o.phys.no ? o.sym.p : o.phys.p) != l.sym.p) continue; if (o.sym.@base is not { no: false } b) { N.Add("t"); continue; } string n = ""; if (b.cls is 4 or 5) try { long fe = m.u32(b.p + 4), w = fe == 0 ? 0 : m.u32(fe + 4); for (int i = 0; w != 0 && i < 60 && m.u8(w + i) is not 0 and var c; i++) n += (char)c; } catch (MemoryError) { } N.Add(n == "" ? "t" + b.cls : (b.cls == 5 ? "arg " : "") + n); } }
        return string.Join(" ", N);
    }
}
