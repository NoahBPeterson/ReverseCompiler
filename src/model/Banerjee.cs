using System;
using System.Collections.Generic;
using System.Linq;
namespace model;
/// <summary>Can two subscripts with several counters name the same place, and in which rounds? The test of the vectorizer (DataDependence::DD_Test_MIV 100e9050) on plain numbers</summary>
/// <remarks>Checked against the machine code of the routines themselves with random numbers: runs/low/main/banerjee.py</remarks>
public sealed class Banerjee(IReadOnlyList<Banerjee.Term> from, IReadOnlyList<Banerjee.Term> to, int depth, Banerjee.Limit bound) {
    /// <summary>counter * factor + add; `open`: with something that is no number</summary>
    public readonly record struct Term(int level, long? factor, bool minus, long? add, bool open);
    /// <summary>the first or last value of the counter of a loop: its constant (index 0) or the factor of the counter `index` in it; `second`: seen from the second place</summary>
    public delegate int Limit(int level, int index, bool upper, bool second);
    /// <summary>which round comes first at a level: nothing known, the first place's, the second place's, or the same</summary>
    const uint ANY = 0, BEFORE = 1, BEHIND = 2, SAME = 3;
    bool over;                                                              // T+f5d6: a sum did not fit into an int
    int fit(Int128 v) { if (v > int.MaxValue || v < int.MinValue) { over = true; return 0; } return (int)v; }
    static int plus(int v) => v >= 0 ? v : 0; int minus(int v) => v >= 0 ? 0 : fit(-(long)v);

    /// <summary>DD_Try 100eafd0: every combination of directions that is still possible. The levels in rising order (DD_SortLoopLevels 100e90c0)</summary>
    public List<uint> vectors(IEnumerable<int> levels) { var L = levels.Order().ToList(); var R = new List<uint>(); attempt(L, 0, (uint)(L.LastOrDefault() & 7) << 28, R); return R; }
    void attempt(List<int> L, int k, uint v, List<uint> R) {
        for (; possible(v); k++) {
            if (k >= L.Count) { R.Add(v); return; } uint with(uint way) => v & ~(3u << 2 * L[k]) | way << 2 * L[k];
            attempt(L, k + 1, v = with(BEFORE), R); attempt(L, k + 1, v = with(SAME), R); v = with(BEHIND);
        }
    }

    /// <summary>DD_Trapezoidal_Banerjee 100ec300: the smallest and the largest difference the two subscripts can have; from the innermost loop to the outermost</summary>
    public bool possible(uint v) {
        over = false; int[] a = new int[8], b = new int[8]; int c = 0, d = 0; if (load(from, a, ref c) || load(to, b, ref d)) return true; int apart = fit((long)d - c); if (over) return true;
        var low = new Side(a, b) { sum = 0, worst = int.MinValue }; var high = new Side((int[])a.Clone(), (int[])b.Clone()) { sum = 0, worst = int.MaxValue };
        for (int n = (int)(v >> 28 & 7); n >= 1; n--) switch (v >> 2 * n & 3) {
            case ANY: any(n, low, high); break;
            case BEFORE: before(n, low, high); break;
            case BEHIND: behind(n, low, high); break;
            default: same(n, v, low, high); break;
        }
        return low.sum <= apart && apart <= high.sum;
    }
    /// <summary>the factors of the counters by level; at 0 the number of terms. The answer: something in it is no number</summary>
    bool load(IReadOnlyList<Term> S, int[] f, ref int constant) {
        foreach (var t in S) { int k = fit(t.factor ?? (t.level > 0 ? 1 : 0)); f[t.level] = t.minus ? fit(-(long)k) : k; if (t.add is { } n) constant = fit((Int128)constant + n); if (t.open) return true; } f[0] = S.Count; return false;
    }
    /// <summary>one side of the estimate: the sum so far, and what the counters further out still add to the first and to the second place</summary>
    sealed class Side(int[] a, int[] b) { public int[] a = a, b = b; public int sum, worst; }
    /// <summary>start + f1 * x1 - f2 * x2 .., from left to right; when one step does not fit the answer is `lost`</summary>
    int total(int start, int lost, params (int sign, int f, int x)[] parts) { int s = start; foreach (var (sign, f, x) in parts) s = fit(s + (long)sign * fit((long)f * x)); int r = over ? lost : s; over = false; return r; }

    /// <summary>DD_ExtractLoopBoundCoeff 100eaea0: only for loops around both places</summary>
    int shared(int n, int i, bool upper) => n > depth ? upper ? int.MaxValue : int.MinValue : bound(n, i, upper, false);

    /// <summary>DD_ComputePositionAny 100e9930</summary>
    void any(int n, Side low, Side high) {
        int a0 = bound(n, 0, false, false), a1 = bound(n, 0, true, false), b0 = bound(n, 0, false, true), b1 = bound(n, 0, true, true); over = false; int a = low.a[n], b = low.b[n], c = high.a[n], d = high.b[n];
        low.sum = total(low.sum, low.worst, (-1, minus(a), a1), (1, plus(a), a0), (-1, plus(b), b1), (1, minus(b), b0)); high.sum = total(high.sum, high.worst, (1, plus(c), a1), (-1, minus(c), a0), (1, minus(d), b1), (-1, plus(d), b0));
        for (int i = 1; i < n; i++) {
            a0 = bound(n, i, false, false); a1 = bound(n, i, true, false); b0 = bound(n, i, false, true); b1 = bound(n, i, true, true);
            low.a[i] = total(low.a[i], int.MaxValue, (-1, minus(a), a1), (1, plus(a), a0)); low.b[i] = total(low.b[i], int.MaxValue, (1, plus(b), b1), (-1, minus(b), b0));
            high.a[i] = total(high.a[i], int.MaxValue, (1, plus(c), a1), (-1, minus(c), a0)); high.b[i] = total(high.b[i], int.MaxValue, (-1, minus(d), b1), (1, plus(d), b0));
        }
    }
    /// <summary>DD_ComputePositionLessThan 100e9200</summary>
    void before(int n, Side low, Side high) {
        int x1 = shared(n, 0, true), x0 = shared(n, 0, false); over = false; int a = low.a[n], b = low.b[n], c = high.a[n], d = high.b[n];
        int p() => fit((long)minus(a) + b); int q() => fit((long)plus(c) - d); int last() => fit((long)x1 - 1);
        low.sum = total(low.sum, low.worst, (-1, plus(p()), last()), (1, fit((long)minus(p()) + plus(a)), x0), (-1, b, 1)); high.sum = total(high.sum, high.worst, (1, plus(q()), last()), (-1, fit((long)minus(q()) + minus(c)), x0), (-1, d, 1));
        for (int i = 1; i < n; i++) {
            x0 = shared(n, i, false); x1 = shared(n, i, true);
            low.a[i] = total(low.a[i], int.MaxValue, (1, plus(a), x0)); low.b[i] = total(low.b[i], int.MaxValue, (1, plus(p()), x1), (-1, minus(p()), x0));
            high.a[i] = total(high.a[i], int.MaxValue, (-1, minus(c), x0)); high.b[i] = total(high.b[i], int.MaxValue, (-1, plus(q()), x1), (1, minus(q()), x0));
        }
    }
    /// <summary>DD_ComputePositionGreaterThan 100e9f20. Not the mirror of the other one: one sum has the wrong sign, and the last step takes the first place's factor. Kept as the compiler has it</summary>
    void behind(int n, Side low, Side high) {
        int x1 = shared(n, 0, true), x0 = shared(n, 0, false); over = false; int a = low.a[n], b = low.b[n], c = high.a[n], d = high.b[n];
        int p() => fit((long)a - plus(b)); int wrong() => fit((long)a + plus(b)); int q() => fit((long)c + minus(d)); int r() => fit((long)c - minus(d)); int next() => fit((long)x1 + 1);
        low.sum = total(low.sum, low.worst, (-1, minus(p()), next()), (1, fit((long)plus(wrong()) + minus(b)), x0), (-1, b, 1)); high.sum = total(high.sum, high.worst, (1, plus(q()), next()), (-1, fit((long)minus(q()) + plus(d)), x0), (-1, a, 1));
        for (int i = 1; i < n; i++) {
            x0 = shared(n, i, false); x1 = shared(n, i, true);
            low.b[i] = total(low.b[i], int.MaxValue, (1, minus(b), x0)); low.a[i] = total(low.a[i], int.MaxValue, (-1, minus(p()), x1), (1, plus(p()), x0));
            high.b[i] = total(high.b[i], int.MaxValue, (1, plus(d), x0)); high.a[i] = total(high.a[i], int.MaxValue, (1, plus(r()), x1), (-1, minus(r()), x0));
        }
    }
    /// <summary>DD_ComputePositionEqual 100ea6e0</summary>
    void same(int n, uint v, Side low, Side high) {
        int x0 = shared(n, 0, false), x1 = shared(n, 0, true); over = false; int p() => fit((long)low.a[n] - low.b[n]); int q() => fit((long)high.a[n] - high.b[n]);
        low.sum = total(low.sum, low.worst, (-1, minus(p()), x1), (1, plus(p()), x0)); high.sum = total(high.sum, high.worst, (1, plus(q()), x1), (-1, minus(q()), x0)); int first = 0, last = 0;
        for (int i = 1; i < n; i++) { int way = (v >> 2 * i & 3) switch { BEFORE => -1, SAME => 0, _ => 1 }; first = total(first, int.MaxValue, (1, shared(n, i, false), way)); last = total(last, int.MaxValue, (1, shared(n, i, true), way)); }
        for (int i = 1; i < n; i++) {
            int x = shared(n, i, false); if (first > 0) { low.a[i] = total(low.a[i], int.MaxValue, (1, plus(p()), x)); high.a[i] = total(high.a[i], int.MaxValue, (-1, minus(q()), x)); }
            else { low.b[i] = total(low.b[i], int.MaxValue, (-1, plus(p()), x)); high.b[i] = total(high.b[i], int.MaxValue, (1, minus(q()), x)); }
        }
        for (int i = 1; i < n; i++) {
            int x = shared(n, i, true); if (last > 0) { low.b[i] = total(low.b[i], int.MaxValue, (1, minus(p()), x)); high.b[i] = total(high.b[i], int.MaxValue, (-1, plus(q()), x)); }
            else { low.a[i] = total(low.a[i], int.MaxValue, (-1, minus(p()), x)); high.a[i] = total(high.a[i], int.MaxValue, (1, plus(q()), x)); }
        }
    }
}
