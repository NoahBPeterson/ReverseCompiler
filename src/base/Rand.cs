// random.Random of Python 3.11 (Mersenne Twister): the samples of the scripts depend on the same sequence.
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

public sealed class Rand {
    readonly uint[] mt = new uint[624]; int at;
    /// <summary>random.Random(seed)</summary>
    public Rand(long seed) => Key(new BigInteger(seed));
    /// <summary>random.Random("text")</summary>
    public Rand(string seed) { byte[] a = Encoding.UTF8.GetBytes(seed); Key(new BigInteger([.. a, .. SHA512.HashData(a)], true, true)); }
    void Key(BigInteger n) {
        byte[] b = BigInteger.Abs(n).ToByteArray(true); var key = new List<uint>();
        for (int i = 0; i < b.Length; i += 4) { uint v = 0; for (int k = 0; k < 4 && i + k < b.Length; k++) v |= (uint)b[i + k] << 8 * k; key.Add(v); }
        while (key.Count > 1 && key[^1] == 0) key.RemoveAt(key.Count - 1);
        if (key.Count == 0) key.Add(0);
        unchecked {
            mt[0] = 19650218; for (uint i = 1; i < 624; i++) mt[i] = 1812433253 * (mt[i - 1] ^ mt[i - 1] >> 30) + i;
            int p = 1, j = 0;
            for (int k = Math.Max(624, key.Count); k > 0; k--) { mt[p] = (mt[p] ^ (mt[p - 1] ^ mt[p - 1] >> 30) * 1664525) + key[j] + (uint)j; p++; j++; if (p >= 624) { mt[0] = mt[623]; p = 1; } if (j >= key.Count) j = 0; }
            for (int k = 623; k > 0; k--) { mt[p] = (mt[p] ^ (mt[p - 1] ^ mt[p - 1] >> 30) * 1566083941) - (uint)p; p++; if (p >= 624) { mt[0] = mt[623]; p = 1; } }
            mt[0] = 0x80000000;
        }
        at = 624;
    }
    uint Next() {
        if (at >= 624) {
            for (int k = 0; k < 624; k++) { uint y = mt[k] & 0x80000000 | mt[(k + 1) % 624] & 0x7fffffff; mt[k] = mt[(k + 397) % 624] ^ y >> 1 ^ ((y & 1) != 0 ? 0x9908b0df : 0); }
            at = 0;
        }
        uint z = mt[at++]; z ^= z >> 11; z ^= z << 7 & 0x9d2c5680; z ^= z << 15 & 0xefc60000; return z ^ z >> 18;
    }
    /// <summary>a float in [0, 1)</summary>
    public double random() { ulong a = Next() >> 5, b = Next() >> 6; return (a * 67108864.0 + b) * (1.0 / 9007199254740992.0); }
    public BigInteger getrandbits(int k) {
        if (k <= 32) return k == 0 ? 0 : Next() >> 32 - k;
        BigInteger r = 0; int s = 0; for (; k > 0; k -= 32, s += 32) { uint x = Next(); if (k < 32) x >>= 32 - k; r |= new BigInteger(x) << s; }
        return r;
    }
    long Below(long n) { if (n <= 0) return 0; int k = 64 - BitOperations.LeadingZeroCount((ulong)n); long r; do r = (long)getrandbits(k); while (r >= n); return r; }
    public long randrange(long n) => n <= 0 ? throw new ValueError("empty range for randrange()") : Below(n);
    public long randrange(long a, long b, long step = 1) { long w = b - a, n = step > 0 ? (w + step - 1) / step : (w + step + 1) / step; return n <= 0 ? throw new ValueError("empty range for randrange()") : a + step * Below(n); }
    public long randint(long a, long b) => randrange(a, b + 1);
    public double uniform(double a, double b) => a + (b - a) * random();
    public T choice<T>(IList<T> s) => s.Count == 0 ? throw new IndexError("Cannot choose from an empty sequence") : s[(int)Below(s.Count)];
    public char choice(string s) => s[(int)Below(s.Length)];
    public void shuffle<T>(IList<T> x) { for (int i = x.Count - 1; i > 0; i--) { int j = (int)Below(i + 1); (x[i], x[j]) = (x[j], x[i]); } }
    public Lst<T> sample<T>(IList<T> p, long k) {
        int n = p.Count; if (k < 0 || k > n) throw new ValueError("Sample larger than population or is negative");
        var r = new Lst<T>(); double size = 21; if (k > 5) size += Math.Pow(4, Math.Ceiling(Math.Log(k * 3) / Math.Log(4)));
        if (n <= size) { var pool = p.ToArray(); for (int i = 0; i < k; i++) { int j = (int)Below(n - i); r.Add(pool[j]); pool[j] = pool[n - i - 1]; } }
        else { var had = new HashSet<int>(); for (int i = 0; i < k; i++) { int j; do j = (int)Below(n); while (!had.Add(j)); r.Add(p[j]); } }
        return r;
    }
    /// <summary>choices(s, weights, k=k)</summary>
    public Lst<T> choices<T>(IList<T> s, IEnumerable<double>? w = null, long k = 1) {
        var r = new Lst<T>(); if (w is null) { for (long i = 0; i < k; i++) r.Add(s[(int)Math.Floor(random() * s.Count)]); return r; }
        var c = new List<double>(); double t = 0; foreach (double x in w) c.Add(t += x);
        for (long i = 0; i < k; i++) { double v = random() * t; int a = 0, b = c.Count - 1; while (a < b) { int m = (a + b) / 2; if (v < c[m]) b = m; else a = m + 1; } r.Add(s[a]); }
        return r;
    }
}
