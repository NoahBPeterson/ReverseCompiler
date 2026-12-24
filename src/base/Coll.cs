// Lists, dictionaries and sets with Python's rules: negative indices, cut slices, stable sort, order of insertion (also after a removal), equality by content.
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

/// <summary>list.  `==` compares the content; `a is b` of Python is ReferenceEquals(a, b)</summary>
public class Lst<T> : List<T>, IEquatable<Lst<T>>, IComparable<Lst<T>>, ICount {
    public Lst() { }
    public Lst(int capacity) : base(capacity) { }
    public Lst(IEnumerable<T> s) : base(s) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int At(long i) { int n = Count; if (i >= 0 && i < n) return (int)i; if (i < 0 && i >= -n) return (int)(i + n); throw new IndexError($"list index {i} of {n}"); }
    public new T this[int i] { get => base[At(i)]; set => base[At(i)] = value; }
    public T this[long i] { get => base[At(i)]; set => base[At(i)] = value; }

    /// <summary>L[from:to] as a new list; bounds outside are cut, negative ones count from the end</summary>
    public Lst<T> Cut(long? from = null, long? to = null) { var (a, b) = Py.clip(from, to, Count); var r = new Lst<T>(b - a); for (int i = a; i < b; i++) r.Add(base[i]); return r; }
    /// <summary>L[from:to:step] with any step but 0</summary>
    public Lst<T> Step(long? from, long? to, long step) { var r = new Lst<T>(); foreach (long i in Py.steps(from, to, step, Count)) r.Add(base[(int)i]); return r; }
    /// <summary>L[from:to] = items</summary>
    public void SetCut(long? from, long? to, IEnumerable<T> items) { var v = items.ToArray(); var (a, b) = Py.clip(from, to, Count); RemoveRange(a, b - a); InsertRange(a, v); }
    /// <summary>del L[from:to]</summary>
    public void DelCut(long? from = null, long? to = null) { var (a, b) = Py.clip(from, to, Count); RemoveRange(a, b - a); }
    /// <summary>del L[i]</summary>
    public void Del(long i) => RemoveAt(At(i));
    public T Pop(long i = -1) { if (Count == 0) throw new IndexError("pop from empty list"); int k = At(i); var x = base[k]; RemoveAt(k); return x; }
    public void Extend(IEnumerable<T> s) { if (ReferenceEquals(s, this)) s = ToArray(); AddRange(s); }
    public void Insert(long i, T x) { int n = Count; base.Insert((int)(i < 0 ? Math.Max(0, i + n) : Math.Min(i, n)), x); }
    /// <summary>position of the first equal element, ValueError when there is none</summary>
    public long Index(T x) { int i = IndexOf(x); return i < 0 ? throw new ValueError($"{Py.repr(x)} is not in list") : i; }
    public long CountOf(T x) { long n = 0; foreach (var y in this) if (EqualityComparer<T>.Default.Equals(x, y)) n++; return n; }
    /// <summary>takes out the first equal element, ValueError when there is none</summary>
    public new void Remove(T x) => RemoveAt((int)Index(x));
    public Lst<T> Copy() => new(this);
    // stable, as in Python (List.Sort is not)
    public new void Sort() => Take(Py.sorted(this));
    public void Sort<K>(Func<T, K> key, bool reverse = false) => Take(Py.sorted(this, key, reverse));
    [Obsolete("not stable: use Sort(key)", true)] public new void Sort(Comparison<T> c) { }
    [Obsolete("not stable: use Sort(key)", true)] public new void Sort(IComparer<T>? c) { }
    [Obsolete("use Cut: it cuts bounds outside the list as Python does", true)] public new Lst<T> Slice(int a, int n) => this;
    void Take(Lst<T> s) { for (int i = 0; i < s.Count; i++) base[i] = s[i]; }

    public static Lst<T> operator +(Lst<T> a, Lst<T> b) { var r = new Lst<T>(a.Count + b.Count); r.AddRange(a); r.AddRange(b); return r; }
    public static Lst<T> operator *(Lst<T> a, long n) { var r = new Lst<T>(); for (long i = 0; i < n; i++) r.AddRange(a); return r; }
    public bool Equals(Lst<T>? o) {
        if (o is null || o.Count != Count) return false;
        if (ReferenceEquals(o, this)) return true;
        for (int i = 0; i < Count; i++) if (!EqualityComparer<T>.Default.Equals(base[i], ((List<T>)o)[i])) return false;
        return true;
    }
    public override bool Equals(object? o) => o is Lst<T> l && Equals(l);
    public static bool operator ==(Lst<T>? a, Lst<T>? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(Lst<T>? a, Lst<T>? b) => !(a == b);
    public override int GetHashCode() => throw new TypeError("unhashable type: 'list' (key by Id(L), or by a text or a tuple)");
    public int CompareTo(Lst<T>? o) {
        for (int i = 0; i < Count && i < o!.Count; i++) { int c = Py.cmp(base[i], ((List<T>)o)[i]); if (c != 0) return c; }
        return Count.CompareTo(o!.Count);
    }
    public override string ToString() => Py.repr(this);
}

/// <summary>hash of a key as Dict and Set keep it: the same for both, so that one can take over what the other has worked out</summary>
static class Hashed<K> {
    static readonly EqualityComparer<K> Q = EqualityComparer<K>.Default;
    public static int Of(K k) { int h = k is null ? 0 : typeof(K).IsValueType ? EqualityComparer<K>.Default.GetHashCode(k) : Q.GetHashCode(k); return h ^ (h >>> 15) ^ (h >>> 7); }
    public static bool Same(K a, K b) => typeof(K).IsValueType ? EqualityComparer<K>.Default.Equals(a, b) : Q.Equals(a, b);
}
/// <summary>something whose keys come with their hashes</summary>
interface IHashed<T> { void Into(Set<T> s); }

/// <summary>dict: the keys keep the order in which they came in, a key taken out and put in again goes to the end; None is allowed as a key.
/// With a factory (defaultdict) d[k] makes the missing value.  `foreach (var k in d)` gives the keys, d.Items gives (k, v).</summary>
public class Dict<K, V> : IEnumerable<K>, IEquatable<Dict<K, V>>, ICount, IDict, IHashed<K> {
    struct E { public int hash, next; public K k; public V v; }                    // next = -2: taken out
    static readonly int[] NONE = [-1]; static readonly E[] EMPTY = [];             // an empty one has no tables of its own
    int[] heads = NONE; E[] es = EMPTY; int used, live;                            // as many heads as entries, a power of 2
    readonly Func<V>? make;

    public Dict() { }
    public Dict(Func<V> make) => this.make = make;
    public Dict(IEnumerable<(K, V)> s) { if (s is ItemView w) Take(w.d ?? NOTHING); else foreach (var (k, v) in s) this[k] = v; }
    public Dict(Dict<K, V> d) { make = d.make; Take(d); }
    /// <summary>an empty one gets the content of d</summary>
    void Take(Dict<K, V> d) {
        if (d.live == 0) return;
        if (d.live == d.used) { heads = (int[])d.heads.Clone(); es = new E[d.es.Length]; Array.Copy(d.es, es, d.used); used = d.used; }
        else { int n = 4; while (n < d.live) n *= 2; Room(n); for (int i = 0; i < d.used; i++) if (d.es[i].next != -2) Put(d.es[i].k, d.es[i].v, d.es[i].hash); }
        live = d.live;
    }

    public int Count => live;
    int Find(K k, int h) {
        var e = es;
        for (int i = heads[h & (heads.Length - 1)]; i >= 0; i = e[i].next) if (e[i].hash == h && Hashed<K>.Same(e[i].k, k)) return i;
        return -1;
    }
    void Room(int n) { es = new E[n]; heads = new int[n]; Array.Fill(heads, -1); used = 0; }
    void Grow() {
        var o = es; int u = used;
        Room(o.Length == 0 ? 4 : live * 2 >= o.Length ? o.Length * 2 : o.Length);
        for (int i = 0; i < u; i++) if (o[i].next != -2) Put(o[i].k, o[i].v, o[i].hash);
    }
    void Put(K k, V v, int h) { ref int b = ref heads[h & (heads.Length - 1)]; ref E e = ref es[used]; (e.hash, e.next, e.k, e.v) = (h, b, k, v); b = used++; }
    /// <summary>the value; without a factory a KeyError when the key is missing</summary>
    public V this[K k] {
        get {
            int i = Find(k, Hashed<K>.Of(k));
            if (i >= 0) return es[i].v;
            if (make is null) return Missing(k);
            var v = make(); this[k] = v; return v;
        }
        set {
            int h = Hashed<K>.Of(k), i = Find(k, h);
            if (i >= 0) { es[i].v = value; return; }
            if (used == es.Length) Grow();
            Put(k, value, h); live++;
        }
    }
    protected virtual V Missing(K k) => throw new KeyError(Py.repr(k));
    /// <summary>`k in d`</summary>
    public bool Has(K k) => live > 0 && Find(k, Hashed<K>.Of(k)) >= 0;
    public bool TryGet(K k, [MaybeNullWhen(false)] out V v) { int i = live > 0 ? Find(k, Hashed<K>.Of(k)) : -1; if (i >= 0) { v = es[i].v; return true; } v = default; return false; }
    /// <summary>d.get(k, dflt): never makes an entry</summary>
    public V Get(K k, V dflt) { int i = live > 0 ? Find(k, Hashed<K>.Of(k)) : -1; return i >= 0 ? es[i].v : dflt; }
    /// <summary>d.get(k) for values that can be null.  For long and other plain values use Get(k, dflt), Opt(k) or TryGet: default(long) is 0, not None</summary>
    public V? Get(K k) { int i = Find(k, Hashed<K>.Of(k)); return i >= 0 ? es[i].v : typeof(V).IsValueType && Nullable.GetUnderlyingType(typeof(V)) is null && typeof(V) != typeof(Val) ? throw new TypeError("Get(k) of a plain value: say what a missing key gives") : default; }
    public V SetDefault(K k, V v) { int i = Find(k, Hashed<K>.Of(k)); if (i >= 0) return es[i].v; this[k] = v; return v; }
    /// <summary>setdefault with a value that is made only when it is needed</summary>
    public V SetDefault(K k, Func<V> v) { int i = Find(k, Hashed<K>.Of(k)); if (i >= 0) return es[i].v; var x = v(); this[k] = x; return x; }
    bool Out(K k, [MaybeNullWhen(false)] out V v) {
        int h = Hashed<K>.Of(k), i = Find(k, h); if (i < 0) { v = default; return false; }
        v = es[i].v; ref int b = ref heads[h & (heads.Length - 1)];
        if (b == i) b = es[i].next; else { int j = b; while (es[j].next != i) j = es[j].next; es[j].next = es[i].next; }
        es[i] = new E { next = -2 }; live--; return true;
    }
    /// <summary>del d[k]: KeyError when it is missing</summary>
    public void Del(K k) { if (!Out(k, out _)) throw new KeyError(Py.repr(k)); }
    public V Pop(K k) => Out(k, out var v) ? v : throw new KeyError(Py.repr(k));
    public V Pop(K k, V dflt) => Out(k, out var v) ? v : dflt;
    /// <summary>popitem(): the last one</summary>
    public (K, V) PopItem() { for (int i = used - 1; i >= 0; i--) if (es[i].next != -2) { var r = (es[i].k, es[i].v); Del(r.k); return r; } throw new KeyError("popitem(): dictionary is empty"); }
    public void Clear() { heads = NONE; es = EMPTY; used = live = 0; }
    public void Update(Dict<K, V> d) { foreach (var (k, v) in d.Items) this[k] = v; }
    public void Update(IEnumerable<(K, V)> s) { foreach (var (k, v) in s) this[k] = v; }
    public Dict<K, V> Copy() => new(this);
    public void Add(K k, V v) => this[k] = v;                                       // for { { k, v }, .. } and { [k] = v }

    // changing the number of keys while walking is an error, as in Python; setting the value of a key that is there is not
    static readonly Dict<K, V> NOTHING = new();                                    // behind a view that was never given a dictionary: `x?.Items ?? []`
    struct Place {
        readonly Dict<K, V> d; readonly int live, used; int i;
        public Place(Dict<K, V>? d) { this.d = d ??= NOTHING; (live, used, i) = (d.live, d.used, -1); }
        public bool Next() {
            if (d.live != live || d.used != used) throw new RuntimeError("dictionary changed size during iteration");
            var e = d.es;
            while (++i < used) if (e[i].next != -2) return true;
            i = used; return false;
        }
        public readonly K Key => d.es[i].k;
        public readonly V Val => d.es[i].v;
    }
    public struct KeyWalk : IEnumerator<K> {
        Place p; internal KeyWalk(Dict<K, V> d) => p = new(d);
        public bool MoveNext() => p.Next();
        public readonly K Current => p.Key;
        readonly object? IEnumerator.Current => Current; void IEnumerator.Reset() => throw new NotSupportedException(); public readonly void Dispose() { }
    }
    public struct ValueWalk : IEnumerator<V> {
        Place p; internal ValueWalk(Dict<K, V> d) => p = new(d);
        public bool MoveNext() => p.Next();
        public readonly V Current => p.Val;
        readonly object? IEnumerator.Current => Current; void IEnumerator.Reset() => throw new NotSupportedException(); public readonly void Dispose() { }
    }
    public struct ItemWalk : IEnumerator<(K k, V v)> {
        Place p; internal ItemWalk(Dict<K, V> d) => p = new(d);
        public bool MoveNext() => p.Next();
        public readonly (K k, V v) Current => (p.Key, p.Val);
        readonly object IEnumerator.Current => Current; void IEnumerator.Reset() => throw new NotSupportedException(); public readonly void Dispose() { }
    }
    /// <summary>d.keys(), d.values(), d.items(): walk without copying</summary>
    public readonly struct KeyView : IEnumerable<K>, IHashed<K> {
        readonly Dict<K, V> d; internal KeyView(Dict<K, V> d) => this.d = d;
        public KeyWalk GetEnumerator() => new(d);
        IEnumerator<K> IEnumerable<K>.GetEnumerator() => GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        void IHashed<K>.Into(Set<K> s) => d?.Into(s);
    }
    public readonly struct ValueView : IEnumerable<V> {
        readonly Dict<K, V> d; internal ValueView(Dict<K, V> d) => this.d = d;
        public ValueWalk GetEnumerator() => new(d);
        IEnumerator<V> IEnumerable<V>.GetEnumerator() => GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public readonly struct ItemView : IEnumerable<(K k, V v)> {
        internal readonly Dict<K, V> d; internal ItemView(Dict<K, V> d) => this.d = d;
        public ItemWalk GetEnumerator() => new(d);
        IEnumerator<(K k, V v)> IEnumerable<(K k, V v)>.GetEnumerator() => GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public ItemView Items => new(this);
    public KeyView Keys => new(this);
    public ValueView Values => new(this);
    public KeyWalk GetEnumerator() => new(this);
    IEnumerator<K> IEnumerable<K>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    IEnumerable<(object?, object?)> IDict.Pairs() { foreach (var (k, v) in Items) yield return (k, v); }
    void Into(Set<K> s) { for (int i = 0; i < used; i++) if (es[i].next != -2) s.Put(es[i].k, es[i].hash); }
    void IHashed<K>.Into(Set<K> s) => Into(s);

    public bool Equals(Dict<K, V>? o) {
        if (o is null || o.live != live) return false;
        if (ReferenceEquals(o, this) && typeof(V) != typeof(double)) return true;
        for (int i = 0; i < used; i++)
            if (es[i].next != -2) { int j = o.Find(es[i].k, es[i].hash); if (j < 0 || !EqualityComparer<V>.Default.Equals(es[i].v, o.es[j].v)) return false; }
        return true;
    }
    public override bool Equals(object? o) => o is Dict<K, V> d && Equals(d);
    public static bool operator ==(Dict<K, V>? a, Dict<K, V>? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(Dict<K, V>? a, Dict<K, V>? b) => !(a == b);
    public override int GetHashCode() => throw new TypeError("unhashable type: 'dict'");
    public override string ToString() => Py.repr(this);
}
public interface IDict { IEnumerable<(object?, object?)> Pairs(); }

/// <summary>collections.Counter: a missing key counts 0 (and is not put in by asking)</summary>
public class Counter<K> : Dict<K, long> {
    public Counter() { }
    public Counter(IEnumerable<K> s) => Add(s);
    protected override long Missing(K k) => 0;
    public void Add(IEnumerable<K> s) { foreach (var k in s) this[k]++; }
    /// <summary>most_common(n): by count, ties in order of insertion</summary>
    public Lst<(K k, long n)> MostCommon(long? n = null) { var L = Py.sorted(Items, x => x.v, true); return new(L.Take((int)(n ?? L.Count)).Select(x => (x.k, x.v))); }
    /// <summary>a - b: only what is left over 0</summary>
    public static Counter<K> operator -(Counter<K> a, Counter<K> b) { var r = new Counter<K>(); foreach (var (k, v) in a.Items) if (v - b[k] > 0) r[k] = v - b[k]; foreach (var (k, v) in b.Items) if (!a.Has(k) && v < 0) r[k] = -v; return r; }
    public static Counter<K> operator +(Counter<K> a, Counter<K> b) { var r = new Counter<K>(); foreach (var (k, v) in a.Items) if (v + b[k] > 0) r[k] = v + b[k]; foreach (var (k, v) in b.Items) if (!a.Has(k) && v > 0) r[k] = v; return r; }
}

/// <summary>set and frozenset.  Walks in order of insertion; Python's own order is another one, so no result may depend on it (the reference sorts where it did).
/// `&lt;=` is "part of", `==` compares the content; as a key only as long as it does not change</summary>
public class Set<T> : IEnumerable<T>, IEquatable<Set<T>>, ICount, ISet {
    struct E { public int hash, next; public T k; }                                // next = -2: taken out
    static readonly int[] NONE = [-1]; static readonly E[] EMPTY = [];
    int[] heads = NONE; E[] es = EMPTY; int used, live, lo;                        // lo: nothing is left in front of this place
    public Set() { }
    public Set(IEnumerable<T> s) {
        if (s is not Set<T> o) { Update(s); return; }
        if (o.live == 0) return;
        if (o.live == o.used) { heads = (int[])o.heads.Clone(); es = new E[o.es.Length]; Array.Copy(o.es, es, o.used); used = live = o.used; }
        else { int n = 4; while (n < o.live) n *= 2; Room(n); for (int i = o.lo; i < o.used; i++) if (o.es[i].next != -2) New(o.es[i].k, o.es[i].hash); }
    }
    public int Count => live;
    int Find(T k, int h) {
        var e = es;
        for (int i = heads[h & (heads.Length - 1)]; i >= 0; i = e[i].next) if (e[i].hash == h && Hashed<T>.Same(e[i].k, k)) return i;
        return -1;
    }
    void Room(int n) { es = new E[n]; heads = new int[n]; Array.Fill(heads, -1); used = live = lo = 0; }
    /// <summary>puts in one that is not there</summary>
    void New(T k, int h) {
        if (used == es.Length) {
            var o = es; int u = used;
            Room(o.Length == 0 ? 4 : live * 2 >= o.Length ? o.Length * 2 : o.Length);
            for (int i = 0; i < u; i++) if (o[i].next != -2) New(o[i].k, o[i].hash);
        }
        ref int b = ref heads[h & (heads.Length - 1)]; ref E e = ref es[used]; (e.hash, e.next, e.k) = (h, b, k); b = used++; live++;
    }
    void Out(int i) {
        ref int b = ref heads[es[i].hash & (heads.Length - 1)];
        if (b == i) b = es[i].next; else { int j = b; while (es[j].next != i) j = es[j].next; es[j].next = es[i].next; }
        es[i] = new E { next = -2 }; live--;
    }
    internal bool Put(T x, int h) { if (Find(x, h) >= 0) return false; New(x, h); return true; }
    /// <summary>puts it in; true when it was not there</summary>
    public bool Add(T x) => Put(x, Hashed<T>.Of(x));
    public bool Has(T x) => live > 0 && Find(x, Hashed<T>.Of(x)) >= 0;
    public bool Contains(T x) => Has(x);
    public void Discard(T x) { int i = live > 0 ? Find(x, Hashed<T>.Of(x)) : -1; if (i >= 0) Out(i); }
    /// <summary>KeyError when it is not there</summary>
    public void Remove(T x) { int i = Find(x, Hashed<T>.Of(x)); if (i < 0) throw new KeyError(Py.repr(x)); Out(i); }
    /// <summary>the first one (Python: any)</summary>
    public T Pop() { for (; lo < used; lo++) if (es[lo].next != -2) { var x = es[lo].k; Out(lo); return x; } throw new KeyError("pop from an empty set"); }
    public void Clear() { heads = NONE; es = EMPTY; used = live = lo = 0; }
    public void Update(IEnumerable<T> s) {
        if (ReferenceEquals(s, this)) return;
        if (s is Set<T> o) { for (int i = o.lo; i < o.used; i++) if (o.es[i].next != -2) Put(o.es[i].k, o.es[i].hash); }
        else if (s is IHashed<T> d) d.Into(this);
        else foreach (var x in s) Put(x, Hashed<T>.Of(x));
    }
    public Set<T> Copy() => new(this);
    /// <summary>S &amp;= o in place</summary>
    public void Keep(Set<T> o) { for (int i = lo; i < used; i++) if (es[i].next != -2 && o.Find(es[i].k, es[i].hash) < 0) Out(i); }
    /// <summary>S -= o in place</summary>
    public void Drop(IEnumerable<T> o) {
        if (o is Set<T> s && !ReferenceEquals(s, this)) { for (int i = s.lo; i < s.used && live > 0; i++) if (s.es[i].next != -2) { int j = Find(s.es[i].k, s.es[i].hash); if (j >= 0) Out(j); } }
        else foreach (var x in o.ToArray()) Discard(x);
    }
    public static Set<T> operator |(Set<T> a, Set<T> b) { var r = new Set<T>(a); r.Update(b); return r; }
    public static Set<T> operator &(Set<T> a, Set<T> b) { var r = new Set<T>(); for (int i = a.lo; i < a.used; i++) if (a.es[i].next != -2 && b.Find(a.es[i].k, a.es[i].hash) >= 0) r.New(a.es[i].k, a.es[i].hash); return r; }
    public static Set<T> operator -(Set<T> a, Set<T> b) { var r = new Set<T>(); for (int i = a.lo; i < a.used; i++) if (a.es[i].next != -2 && b.Find(a.es[i].k, a.es[i].hash) < 0) r.New(a.es[i].k, a.es[i].hash); return r; }
    public static Set<T> operator ^(Set<T> a, Set<T> b) => a - b | b - a;
    public static bool operator <=(Set<T> a, Set<T> b) { if (a.live > b.live) return false; for (int i = a.lo; i < a.used; i++) if (a.es[i].next != -2 && b.Find(a.es[i].k, a.es[i].hash) < 0) return false; return true; }
    public static bool operator >=(Set<T> a, Set<T> b) => b <= a;
    public static bool operator <(Set<T> a, Set<T> b) => a.live < b.live && a <= b;
    public static bool operator >(Set<T> a, Set<T> b) => b < a;
    public bool IsDisjoint(IEnumerable<T> o) { foreach (var x in o) if (Has(x)) return false; return true; }
    public struct Walk : IEnumerator<T> {
        readonly Set<T> s; readonly int live, used; int i;
        internal Walk(Set<T> s) => (this.s, live, used, i) = (s, s.live, s.used, -1);
        public bool MoveNext() {
            if (s.live != live || s.used != used) throw new RuntimeError("Set changed size during iteration");
            var e = s.es;
            while (++i < used) if (e[i].next != -2) return true;
            i = used; return false;
        }
        public readonly T Current => s.es[i].k;
        readonly object? IEnumerator.Current => Current; void IEnumerator.Reset() => throw new NotSupportedException(); public readonly void Dispose() { }
    }
    public Walk GetEnumerator() => new(this);
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    IEnumerable<object?> ISet.All() { foreach (var x in this) yield return x; }
    public bool Equals(Set<T>? o) => o is not null && o.live == live && (ReferenceEquals(o, this) || this <= o);
    public override bool Equals(object? o) => o is Set<T> s && Equals(s);
    public static bool operator ==(Set<T>? a, Set<T>? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(Set<T>? a, Set<T>? b) => !(a == b);
    public override int GetHashCode() { unchecked { int h = live; for (int i = lo; i < used; i++) if (es[i].next != -2) h ^= es[i].hash * 31 + 7; return h; } }
    public override string ToString() => Py.repr(this);
}
public interface ISet { IEnumerable<object?> All(); }

/// <summary>range(a, b, step)</summary>
public readonly struct Numbers : IEnumerable<long> {
    readonly long a, b, step;
    internal Numbers(long a, long b, long step) => (this.a, this.b, this.step) = (a, b, step);
    public struct Walk : IEnumerator<long> {
        long i; readonly long b, step; bool on;
        internal Walk(long a, long b, long step) => (i, this.b, this.step, on) = (a, b, step, false);
        public bool MoveNext() { if (on) i += step; else on = true; return step > 0 ? i < b : i > b; }
        public readonly long Current => i;
        readonly object IEnumerator.Current => i; void IEnumerator.Reset() => throw new NotSupportedException(); public readonly void Dispose() { }
    }
    public Walk GetEnumerator() => new(a, b, step);
    IEnumerator<long> IEnumerable<long>.GetEnumerator() => GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
/// <summary>enumerate(list): number and element</summary>
public readonly struct Numbered<T> : IEnumerable<(long i, T x)> {
    readonly Lst<T> s; readonly long start;
    internal Numbered(Lst<T> s, long start) => (this.s, this.start) = (s, start);
    public struct Walk : IEnumerator<(long i, T x)> {
        List<T>.Enumerator e; long i;
        internal Walk(Lst<T> s, long start) => (e, i) = (((List<T>)s ?? []).GetEnumerator(), start - 1);
        public bool MoveNext() { if (!e.MoveNext()) return false; i++; return true; }
        public readonly (long i, T x) Current => (i, e.Current);
        readonly object IEnumerator.Current => Current; void IEnumerator.Reset() => throw new NotSupportedException(); public readonly void Dispose() { }
    }
    public Walk GetEnumerator() => new(s, start);
    IEnumerator<(long i, T x)> IEnumerable<(long i, T x)>.GetEnumerator() => GetEnumerator(); IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
