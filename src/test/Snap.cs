using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

/// <summary>the classes a Val field, parameter or element can hold besides plain values: the replay turns tuples and dictionaries of Python into them
/// ([As(typeof(Mem), typeof(Call))] public Val x;)</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class AsAttribute(params Type[] types) : Attribute { public readonly Type[] types = types; }
/// <summary>a field the Python class does not have (a cache of the port): left out of the comparison</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class SkipAttribute : Attribute;

/// <summary>object graphs of the Python reference (snap.py) as C# objects, and the comparison of C# objects with such a graph</summary>
public static class Snap {
    public sealed class LoadError(string m) : Exception(m);
    public static readonly Dictionary<string, string> MERGE = new() { ["rcszo.Rules"] = "rclow.Lift", ["rcvar.Rules"] = "rclow.Lift", ["rcemit.Emit"] = "rcdec.Dec", ["rcflow.Flow"] = "rcdec.Dec", ["rcscope.Scope"] = "rcobj.Raise", ["rclow.Any"] = "rclow.Ty", ["rcbatch.X"] = "rccl.Ins" };
    const BindingFlags ALL = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static readonly Dictionary<string, Type?> types = [];
    static readonly Dictionary<Type, Dictionary<string, MemberInfo>> members = [];

    /// <summary>module.Class -> the C# class</summary>
    public static Type? Class(string q) {
        if (types.TryGetValue(q, out var t)) return t;
        var p = (MERGE.TryGetValue(q, out var z) ? z : q).Split('.'); t = typeof(Snap).Assembly.GetType(p[0]);
        for (int i = 1; i < p.Length && t is not null; i++) t = t.GetNestedType(p[i], BindingFlags.Public | BindingFlags.NonPublic);
        return types[q] = t;
    }
    /// <summary>fields and settable properties of a class with those of the classes it derives from (up to the collections)</summary>
    public static Dictionary<string, MemberInfo> Members(Type t) {
        if (members.TryGetValue(t, out var d)) return d;
        d = [];
        for (var c = t; c is not null && c != typeof(object) && !(c.IsGenericType && c.Assembly == typeof(Snap).Assembly && c.Namespace is null && c.DeclaringType is null) && c.Assembly == typeof(Snap).Assembly; c = c.BaseType)
            foreach (var m in c.GetMembers(ALL)) {
                if (m is FieldInfo f && !f.IsStatic && !f.Name.StartsWith('<')) d.TryAdd(m.Name, m);
                else if (m is PropertyInfo q && q.GetIndexParameters().Length == 0 && q.CanWrite && q.GetMethod?.IsStatic == false) d.TryAdd(m.Name, m);
            }
        return members[t] = d;
    }
    static Type TypeOf(MemberInfo m) => m is FieldInfo f ? f.FieldType : ((PropertyInfo)m).PropertyType;
    public static object? Get(MemberInfo m, object o) => m is FieldInfo f ? f.GetValue(o) : ((PropertyInfo)m).GetValue(o);
    static void Put(MemberInfo m, object o, object? v) { if (m is FieldInfo f) f.SetValue(o, v); else ((PropertyInfo)m).SetValue(o, v); }
    static bool Gen(Type t, Type g, out Type e) {
        for (var c = t; c is not null; c = c.BaseType) if (c.IsGenericType && c.GetGenericTypeDefinition() == g) { e = c.GetGenericArguments()[0]; return true; }
        e = typeof(object); return false;
    }
    static bool Gen2(Type t, Type g, out Type a, out Type b) {
        for (var c = t; c is not null; c = c.BaseType) if (c.IsGenericType && c.GetGenericTypeDefinition() == g) { var x = c.GetGenericArguments(); (a, b) = (x[0], x[1]); return true; }
        a = b = typeof(object); return false;
    }
    /// <summary>a class of the port that stands for a dictionary with fixed keys, or for a tuple</summary>
    static bool IsRecord(Type t) => t.Assembly == typeof(Snap).Assembly && !t.IsGenericType && t.BaseType?.IsGenericType != true && t != typeof(Val) && t != typeof(Tup) && t != typeof(Bytes) && t != typeof(Rx) && t != typeof(Id) && t != typeof(Obj) && (t.IsClass || t.IsValueType);
    /// <summary>classes of the Python program: recorded as objects, never made from a tuple</summary>
    static readonly HashSet<Type> Classes = [typeof(rcsem.V), typeof(rclow.N), typeof(rclow.Def), typeof(rclow.St), typeof(rclow.Blk), typeof(rcfn.Ins), typeof(rcfn.Op), typeof(rcfn.Block), typeof(rcread.Src)];
    static string First(JsonElement x) { foreach (var p in x.EnumerateObject()) return p.Name; return ""; }
    public static double Float(string s) => s switch { "nan" => double.NaN, "inf" => double.PositiveInfinity, "-inf" => double.NegativeInfinity, _ => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) };

    // ------------------------------------------------------------------ reading a graph
    public sealed class Loader(Dictionary<int, JsonElement> T) {
        public readonly Dictionary<int, JsonElement> T = T;
        public readonly Dictionary<int, object> O = [];
        /// <summary>fields of the Python objects that the C# class does not have</summary>
        public readonly HashSet<string> missing = [];
        readonly Queue<(int, object, Type[]?, string)> todo = new(); readonly Stack<Action> late = new(); readonly Dictionary<int, string> at = []; readonly List<object> loaded = [];

        public void Finish() {
            while (todo.Count + late.Count > 0) { if (todo.Count > 0) { var (k, o, c, p) = todo.Dequeue(); Fill(k, o, c, p); } else late.Pop()(); }
            foreach (var o in loaded) o.GetType().GetMethod("Loaded", ALL)!.Invoke(o, null);
            loaded.Clear();
        }
        static LoadError Bad(Type t, JsonElement x, string p) => new($"{p}: {Name(t)} cannot hold {x.GetRawText()[..Math.Min(80, x.GetRawText().Length)]}");

        public object? Make(Type t, JsonElement x, string p, Type[]? cand = null) {
            if (Nullable.GetUnderlyingType(t) is Type u) { if (x.ValueKind == JsonValueKind.Null) return null; t = u; }
            if (t == typeof(Val)) return Any(x, p, cand);
            switch (x.ValueKind) {
                case JsonValueKind.Null: return !t.IsValueType ? null : throw Bad(t, x, p);
                case JsonValueKind.True: case JsonValueKind.False:
                    bool b = x.ValueKind == JsonValueKind.True; return t == typeof(bool) || t == typeof(object) ? (object)b : t == typeof(long) ? (object)(b ? 1L : 0L) : t == typeof(Int) ? (object)(Int)(b ? 1 : 0) : throw Bad(t, x, p);
                case JsonValueKind.Number: long n = x.GetInt64(); return t == typeof(long) || t == typeof(object) ? (object)n : t == typeof(Int) ? (object)(Int)n : t == typeof(BigInteger) ? (object)(BigInteger)n : t == typeof(double) ? (object)(double)n : t == typeof(bool) && n is 0 or 1 ? (object)(n == 1) : throw Bad(t, x, p);
                case JsonValueKind.String: var s = x.GetString()!; return t == typeof(string) || t == typeof(object) ? (object)s : t == typeof(rcalt.Nd) ? (object)new rcalt.Nd(s) : throw Bad(t, x, p);
            }
            var v = x.EnumerateObject().First().Value;
            switch (First(x)) {
                case "i": var B = BigInteger.Parse(v.GetString()!); return t == typeof(Int) ? (object)(Int)B : t == typeof(BigInteger) ? (object)B : t == typeof(long) && B >= long.MinValue && B <= long.MaxValue ? (object)(long)B : t == typeof(double) ? (object)(double)B : throw Bad(t, x, p);
                case "f": return t == typeof(double) ? Float(v.GetString()!) : throw Bad(t, x, p);
                case "b": return t == typeof(Bytes) ? Bytes.FromHex(v.GetString()!) : throw Bad(t, x, p);
                case "rx": return t == typeof(Rx) ? re.compile(v.GetString()!) : throw Bad(t, x, p);
                case "g": return rcpe.image();
                case "fn": return null;
                case "id": int i = v.GetInt32(); return t == typeof(Id) ? new Id(Ref(typeof(object), i, p, null)) : throw Bad(t, x, p);
                case "t": return Tuple(t, [.. v.EnumerateArray()], p, x, cand);
                case "r": return Ref(t, v.GetInt32(), p, cand);
            }
            throw Bad(t, x, p);
        }
        /// <summary>a value for a slot of type Val</summary>
        Val Any(JsonElement x, string p, Type[]? cand) {
            switch (x.ValueKind) {
                case JsonValueKind.Null: return default;
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                case JsonValueKind.Number: return x.GetInt64();
                case JsonValueKind.String: return x.GetString()!;
            }
            var v = x.EnumerateObject().First().Value;
            switch (First(x)) {
                case "i": return (Int)BigInteger.Parse(v.GetString()!);
                case "f": return Float(v.GetString()!);
                case "t":
                    var L = v.EnumerateArray().ToArray();
                    foreach (var c in cand ?? []) try { if (!c.IsGenericType || typeof(ITuple).IsAssignableFrom(c)) return Val.Of(Tuple(c, L, p, x, null)); } catch (LoadError) { }
                    return new Tup(L.Select((y, i) => Any(y, $"{p}.{i}", cand)).ToArray());
                case "r": return Val.Of(Ref(typeof(object), v.GetInt32(), p, cand));
                case "b": return Val.Of(Make(typeof(Bytes), x, p)); case "rx": return Val.Of(Make(typeof(Rx), x, p)); case "id": return Val.Of(Make(typeof(Id), x, p)); case "g": return Val.Of(rcpe.image());
            }
            return default;
        }
        object Tuple(Type t, JsonElement[] L, string p, JsonElement x, Type[]? cand) {
            if (t == typeof(object) || t == typeof(Tup)) return new Tup(L.Select((y, i) => Any(y, $"{p}.{i}", cand)).ToArray());
            if (L.Length == 0 && Gen(t, typeof(Set<>), out _)) return Activator.CreateInstance(t)!;                              // `x or ()`: an empty set in C#
            if (t.IsGenericType && typeof(ITuple).IsAssignableFrom(t)) {
                var g = t.GetGenericArguments();
                if (g.Length < 8 && L.Length != g.Length || g.Length == 8 && L.Length < 8) throw Bad(t, x, p);
                var a = g.Take(7).Select((e, i) => Make(e, L[i], $"{p}.{i}", cand)).ToList();
                if (g.Length == 8) a.Add(Tuple(g[7], L[7..], p, x, cand));
                return Activator.CreateInstance(t, [.. a])!;
            }
            if (t.IsArray) { var r = Array.CreateInstance(t.GetElementType()!, L.Length); for (int i = 0; i < L.Length; i++) r.SetValue(Make(t.GetElementType()!, L[i], $"{p}.{i}", cand), i); return r; }
            var lt = ListType(t);
            if (lt is not null) { var r = (IList)Activator.CreateInstance(lt)!; Gen(lt, typeof(Lst<>), out var e); for (int i = 0; i < L.Length; i++) r.Add(Make(e, L[i], $"{p}.{i}", cand)); return r; }
            if (IsRecord(t) && !Classes.Contains(t)) foreach (var c in t.GetConstructors().OrderBy(c => c.GetParameters().Length)) {
                var q = c.GetParameters(); if (q.Length < L.Length || q.Skip(L.Length).Any(z => !z.HasDefaultValue) || q.Length == 1 && q[0].ParameterType == t) continue;
                var r = c.Invoke(q.Select((z, i) => i < L.Length ? Make(z.ParameterType, L[i], $"{p}.{i}", cand) : z.DefaultValue).ToArray());
                return r is rclow.Ty y && x.TryGetProperty("any", out _) ? y with { any = true } : r;                // class Any of Python
            }
            throw Bad(t, x, p);
        }
        /// <summary>the list class for a slot: itself, or Lst for IEnumerable, ICollection ..; null: no list</summary>
        static Type? ListType(Type t) {
            if (Gen(t, typeof(Lst<>), out _)) return t;
            if (t.IsGenericType && t.IsInterface && t.GetGenericArguments().Length == 1 && typeof(IEnumerable).IsAssignableFrom(t)) return typeof(Lst<>).MakeGenericType(t.GetGenericArguments());
            return null;
        }
        object Ref(Type t, int k, string p, Type[]? cand) {
            if (O.TryGetValue(k, out var o)) {
                if (t.IsInstanceOfType(o)) return o;
                if (T[k][0].GetString() == "l" && t.IsValueType) return Tuple(t, [.. T[k][1].EnumerateArray()], p, T[k], cand);
                throw new LoadError($"{p}: {Name(t)} here, but {Name(o.GetType())} at {at.GetValueOrDefault(k)}");
            }
            var e = T[k]; string kind = e[0].GetString()!;
            if (kind == "o") {
                string q = e[1].GetString()!; var c = Class(q) ?? throw new LoadError($"{p}: no class {q}");
                if (!t.IsAssignableFrom(c)) throw new LoadError($"{p}: {q} in a slot for {Name(t)}");
                return New(k, c, cand, p);
            }
            if (kind == "l") {
                if (t == typeof(object)) {
                    if (e.GetArrayLength() > 2) return New(k, e[2].TryGetProperty("tables", out _) ? typeof(rccmp.IL) : typeof(rcalt.Tree), cand, p);
                    foreach (var c in cand ?? []) if (ListType(c) is not null || c == typeof(rcalt.Nd)) return New(k, c, cand, p);
                    return New(k, typeof(Lst<Val>), cand, p);
                }
                if (t == typeof(rcalt.Nd)) return New(k, t, cand, p);
                if (t.IsValueType || t == typeof(Tup) || t.IsArray) return Tuple(t, [.. e[1].EnumerateArray()], p, e, cand);
                if (Gen(t, typeof(Set<>), out _)) return New(k, t, cand, p);                                        // a list of different elements held as a set in that order (rclow.N.d)
                return New(k, ListType(t) ?? throw Bad(t, e, p), cand, p);
            }
            if (kind == "s") {
                if (t == typeof(object)) { foreach (var c in cand ?? []) if (Gen(c, typeof(Set<>), out _)) return New(k, c, cand, p); return New(k, typeof(Set<Val>), cand, p); }
                if (Gen(t, typeof(Set<>), out _)) return New(k, t, cand, p);
                if (t.IsInterface && t.IsGenericType) return New(k, typeof(Set<>).MakeGenericType(t.GetGenericArguments()), cand, p);
                throw Bad(t, e, p);
            }
            if (t == typeof(object)) {
                var K = e[1].EnumerateArray().Select(z => z[0]).ToArray();
                if (K.Length > 0 && K.All(z => z.ValueKind == JsonValueKind.String)) foreach (var c in cand ?? []) if (IsRecord(c) && K.All(z => Members(c).ContainsKey(z.GetString()!))) return New(k, c, cand, p);
                foreach (var c in cand ?? []) if (Gen2(c, typeof(Dict<,>), out _, out _)) return New(k, c, cand, p);
                return New(k, typeof(Dict<Val, Val>), cand, p);
            }
            if (Gen2(t, typeof(Dict<,>), out _, out _) || IsRecord(t)) return New(k, t, cand, p);
            throw Bad(t, e, p);
        }
        object New(int k, Type t, Type[]? cand, string p) {
            bool bare = Gen(t, typeof(Lst<>), out _) || Gen(t, typeof(Set<>), out _) || Gen2(t, typeof(Dict<,>), out _, out _);
            object o = bare && t.GetConstructor(Type.EmptyTypes) is not null ? Activator.CreateInstance(t)! : RuntimeHelpers.GetUninitializedObject(t);
            O[k] = o; at[k] = p; todo.Enqueue((k, o, cand, p)); return o;
        }
        void Fill(int k, object o, Type[]? cand, string p) {
            var e = T[k]; var t = o.GetType(); string kind = e[0].GetString()!;
            if (kind == "o") { Fields(o, t, e[2], $"{e[1].GetString()}#{k}"); return; }
            if (kind == "l") {
                if (o is rcalt.Nd n) {
                    if (e[1].GetArrayLength() != 4) throw new LoadError($"{p}: a list of {e[1].GetArrayLength()} is no node");
                    n.h = (string)Make(typeof(string), e[1][0], p)!; n.b = (Lst<rcalt.Nd>?)Make(typeof(Lst<rcalt.Nd>), e[1][1], p); n.e = (Lst<rcalt.Nd>?)Make(typeof(Lst<rcalt.Nd>), e[1][2], p); n.z = (string?)Make(typeof(string), e[1][3], p); return;
                }
                if (Gen(t, typeof(Set<>), out var U)) { var put = t.GetMethod("Add", [U])!; int j = 0; foreach (var x in e[1].EnumerateArray()) put.Invoke(o, [Make(U, x, $"{p}{{{j++}}}", cand)]); return; }
                Gen(t, typeof(Lst<>), out var E); var L = (IList)o; int i = 0;
                foreach (var x in e[1].EnumerateArray()) L.Add(Make(E, x, $"{p}[{i++}]", cand));
                if (e.GetArrayLength() > 2) Fields(o, t, e[2], p);
                return;
            }
            if (kind == "s") {
                Gen(t, typeof(Set<>), out var E); var add = t.GetMethod("Add", [E])!;
                var a = e[1].EnumerateArray().Select((x, i) => Make(E, x, $"{p}{{{i}}}", cand)).ToArray();
                void go() { foreach (var x in a) add.Invoke(o, [x]); }
                if (Deep(E)) late.Push(go); else go();
                return;
            }
            if (Gen2(t, typeof(Dict<,>), out var K, out var V)) {
                var set = t.GetProperty("Item", V, [K]) ?? t.BaseType!.GetProperty("Item", V, [K])!;
                var a = e[1].EnumerateArray().Select((x, i) => (Make(K, x[0], $"{p} key {i}", cand), Make(V, x[1], $"{p}[{Short(x[0])}]", cand))).ToArray();
                void go() { foreach (var (x, y) in a) set.SetValue(o, y, [x]); }
                if (Deep(K)) late.Push(go); else go();
                return;
            }
            var M = Members(t);
            foreach (var x in e[1].EnumerateArray()) {
                string f = x[0].GetString()!;
                if (M.TryGetValue(f, out var m)) Put(m, o, Make(TypeOf(m), x[1], $"{Name(t)}.{f}", m.GetCustomAttribute<AsAttribute>()?.types)); else missing.Add($"{Name(t)}.{f}");
            }
        }
        /// <summary>is the hash of a key its content, which may not be there yet</summary>
        static bool Deep(Type t) => t == typeof(Val) || t == typeof(Tup) || t == typeof(rcalt.Nd) || Gen(t, typeof(Lst<>), out _) || Gen(t, typeof(Set<>), out _) || t.IsGenericType && typeof(ITuple).IsAssignableFrom(t) && t.GetGenericArguments().Any(Deep);
        void Fields(object o, Type t, JsonElement F, string p) {
            var M = Members(t);
            foreach (var f in F.EnumerateObject()) {
                if (!M.TryGetValue(f.Name, out var m)) { missing.Add($"{Name(t)}.{f.Name}"); continue; }
                if (typeof(Delegate).IsAssignableFrom(TypeOf(m))) continue;
                Put(m, o, Make(TypeOf(m), f.Value, $"{p}.{f.Name}", m.GetCustomAttribute<AsAttribute>()?.types));
            }
            if (t.GetMethod("Loaded", ALL) is not null) loaded.Add(o);
        }
    }
    static string Short(JsonElement x) { var s = x.GetRawText(); return s.Length > 40 ? s[..40] + ".." : s; }
    public static string Name(Type t) => t.IsGenericType ? t.Name.Split('`')[0] + "<" + string.Join(", ", t.GetGenericArguments().Select(Name)) + ">" : t.DeclaringType is null ? t == typeof(long) ? "long" : t == typeof(string) ? "string" : t.Name : Name(t.DeclaringType) + "." + t.Name;

    // ------------------------------------------------------------------ comparing
    /// <summary>compares C# objects with the graph T; O: which object stands for which number from the start</summary>
    public sealed class Same(Dictionary<int, JsonElement> T, Dictionary<int, object> O) {
        public readonly List<string> diff = [], soft = [];
        readonly Dictionary<int, object> to = new(O); readonly Dictionary<object, int> back = Back(O); readonly HashSet<(int, object)> done = new(new Pair());
        readonly Queue<(JsonElement, object?, string)> todo = new();
        static Dictionary<object, int> Back(Dictionary<int, object> O) { var d = new Dictionary<object, int>(ReferenceEqualityComparer.Instance); foreach (var (k, o) in O) d[o] = k; return d; }
        sealed class Pair : IEqualityComparer<(int, object)> { public bool Equals((int, object) a, (int, object) b) => a.Item1 == b.Item1 && ReferenceEquals(a.Item2, b.Item2); public int GetHashCode((int, object) a) => a.Item1; }
        void No(string p, string want, object? got) { if (diff.Count < 12) { string g; try { g = Py.repr(got); } catch (Exception e) { g = e.GetType().Name; } diff.Add($"{p}: Python {want}, C# {(g.Length > 160 ? g[..160] + ".." : g)}"); } }

        public void Go(JsonElement x, object? o, string p) { todo.Enqueue((x, o, p)); while (todo.Count > 0 && diff.Count < 12) { var (a, b, c) = todo.Dequeue(); One(a, b, c); } }

        static object? Bare(object? o) => o is Val v ? v.Obj : o;
        static bool Num(object? o, out BigInteger n) { switch (o) { case long a: n = a; return true; case bool b: n = b ? 1 : 0; return true; case Int c: n = (BigInteger)c; return true; case BigInteger d: n = d; return true; case int e: n = e; return true; case double f when f == Math.Floor(f) && Math.Abs(f) < 1e300: n = new BigInteger(f); return true; } n = 0; return false; }
        static object?[]? Items(object? o) {
            if (o is ITuple t) { var r = new object?[t.Length]; for (int i = 0; i < r.Length; i++) r[i] = t[i]; return r; }
            if (o is Tup u) return u.Select(v => (object?)v).ToArray();
            if (o is IList L) return L.Cast<object?>().ToArray();
            if (o is not null && o is not string && o is IEnumerable E && o is not IDict && o is not ISet) return E.Cast<object?>().ToArray();
            if (o is not null && IsRecord(o.GetType())) {                                                       // a class that stands for a tuple: the parameters of its constructor
                var t0 = o.GetType(); var c = t0.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault(); if (c is null) return null;
                var M = Members(t0); var r = new List<object?>();
                foreach (var q in c.GetParameters()) { if (!M.TryGetValue(q.Name!, out var m)) { var g = t0.GetProperty(q.Name!); if (g is null) return null; r.Add(g.GetValue(o)); } else r.Add(Get(m, o)); }
                return [.. r];
            }
            return null;
        }
        static bool Empty(object? o) { o = Bare(o); return o is null || o is ICount { Count: 0 } || o is ICollection { Count: 0 } || o is string { Length: 0 } || Num(o, out var n) && n == 0 || o is Delegate; }

        void One(JsonElement x, object? o, string p) {
            o = Bare(o);
            switch (x.ValueKind) {
                case JsonValueKind.Null: if (o is not null) No(p, "None", o); return;
                case JsonValueKind.True: case JsonValueKind.False: { if (!Num(o, out var n) || n != (x.ValueKind == JsonValueKind.True ? 1 : 0)) No(p, x.GetRawText(), o); return; }
                case JsonValueKind.Number: { if (!Num(o, out var n) || n != x.GetInt64()) No(p, x.GetRawText(), o); return; }
                case JsonValueKind.String: { var s = o as string ?? (o is rcalt.Nd { line: true } d ? d.h : null); if (s != x.GetString()) No(p, Py.repr(x.GetString()), o); return; }
            }
            var v = x.EnumerateObject().First().Value;
            switch (First(x)) {
                case "i": { if (!Num(o, out var n) || n != BigInteger.Parse(v.GetString()!)) No(p, v.GetString()!, o); return; }
                case "f": { double f = Float(v.GetString()!); if (!(o is double g && (BitConverter.DoubleToInt64Bits(f) == BitConverter.DoubleToInt64Bits(g) || double.IsNaN(f) && double.IsNaN(g)) || o is long l && l == f)) No(p, v.GetString()!, o); return; }
                case "b": if (o is not Bytes b || b.Hex() != v.GetString()) No(p, "bytes " + v.GetString(), o); return;
                case "rx": if (o is not Rx r || r.pattern != v.GetString()) No(p, "pattern " + v.GetString(), o); return;
                case "g": case "fn": return;
                case "id": { int k = v.GetInt32(); if (o is not Id q) No(p, $"id of object {k}", o); else if (to.TryGetValue(k, out var z) && !ReferenceEquals(z, q.o)) No(p, $"id of object {k}", q.o); return; }
                case "t": {
                    if (o is rclow.Ty ty && ty.any != x.TryGetProperty("any", out _)) { No(p + ".any", ty.any ? "False" : "True", ty.any); return; }
                    if (v.GetArrayLength() == 0 && o is ICount { Count: 0 }) return;
                    var a = Items(o); if (a is null || a.Length != v.GetArrayLength()) { No(p, Text(x), o); return; }
                    int i = 0; foreach (var y in v.EnumerateArray()) { todo.Enqueue((y, a[i], $"{p}.{i}")); i++; }
                    return;
                }
                case "r": Object(v.GetInt32(), o, p); return;
            }
        }
        void Object(int k, object? o, string p) {
            var e = T[k]; string kind = e[0].GetString()!;
            if (o is null) { No(p, Text(e), o); return; }
            if (kind == "o") {
                if (to.TryGetValue(k, out var z)) { if (!ReferenceEquals(z, o)) { No(p, $"the same object as before ({Text(e)})", o); return; } }
                else if (back.TryGetValue(o, out int h)) { No(p, $"a new object ({Text(e)})", $"object {h}"); return; }
            } else if (to.TryGetValue(k, out var z) && !ReferenceEquals(z, o) && o is not ITuple && !o.GetType().IsValueType && soft.Count < 5) soft.Add($"{p}: another {kind} object than in Python (a copy, or the original instead of a copy)");
            if (!done.Add((k, o))) return;
            if (!o.GetType().IsValueType && !to.ContainsKey(k)) { to[k] = o; back[o] = k; }
            if (kind == "o") {
                var c = Class(e[1].GetString()!); if (c != o.GetType()) { No(p, e[1].GetString()!, o); return; }
                Fields(e[2], o, p); return;
            }
            if (kind == "l") {
                if (o is rcalt.Nd { block: true } n) { todo.Enqueue((e[1][0], n.h, p + ".h")); todo.Enqueue((e[1][1], n.b, p + ".b")); todo.Enqueue((e[1][2], n.e, p + ".e")); todo.Enqueue((e[1][3], n.z, p + ".z")); return; }
                var a = o is ISet S0 ? [.. S0.All()] : Items(o); if (a is null) { No(p, Text(e), o); return; }
                if (a.Length != e[1].GetArrayLength()) { No(p, $"{e[1].GetArrayLength()} elements {Text(e)}", o); }
                int i = 0; foreach (var y in e[1].EnumerateArray()) { if (i >= a.Length) break; todo.Enqueue((y, a[i], $"{p}[{i}]")); i++; }
                if (e.GetArrayLength() > 2) Fields(e[2], o, p, false);
                return;
            }
            if (kind == "s") {
                if (o is not ISet S) { No(p, Text(e), o); return; }
                var have = S.All().Select(Bare).ToList(); var L = e[1].EnumerateArray().ToList();
                if (have.Count != L.Count) { No(p, $"{L.Count} elements {Text(e)}", o); return; }
                var keys = have.GroupBy(Key).ToDictionary(g => g.Key, g => g.Count());
                foreach (var y in L) { var q = Key(y); if (!keys.TryGetValue(q, out int n) || n == 0) { if (q.Contains('?')) { if (soft.Count < 5) soft.Add($"{p}: set of new objects, not compared"); return; } No(p, "with " + Text(y), o); return; } keys[q] = n - 1; }
                return;
            }
            if (o is IDict D) {
                var a = D.Pairs().ToList(); int i = 0;
                if (a.Count != e[1].GetArrayLength()) { No(p, $"{e[1].GetArrayLength()} keys {Text(e)}", o); return; }
                foreach (var y in e[1].EnumerateArray()) { todo.Enqueue((y[0], a[i].Item1, $"{p} key {i}")); todo.Enqueue((y[1], a[i].Item2, $"{p}[{Short(y[0])}]")); i++; }
                return;
            }
            var R = Members(o.GetType()); var had = new HashSet<string>();
            foreach (var y in e[1].EnumerateArray()) {
                if (y[0].ValueKind != JsonValueKind.String || !R.TryGetValue(y[0].GetString()!, out var m)) { No(p, $"with the key {y[0].GetRawText()}", o); return; }
                had.Add(m.Name); todo.Enqueue((y[1], Get(m, o), $"{p}.{m.Name}"));
            }
            foreach (var (n0, m) in R) if (!had.Contains(n0) && m.GetCustomAttribute<SkipAttribute>() is null && !Empty(Get(m, o))) No($"{p}.{n0}", "no such key", Get(m, o));
        }
        /// <summary>elements of sets are found by their text; objects by their number, new ones by their field id</summary>
        string Key(object? o) {
            o = Bare(o);
            if (o is JsonElement x) {
                switch (x.ValueKind) { case JsonValueKind.Null: return "None"; case JsonValueKind.True: return "1"; case JsonValueKind.False: return "0"; case JsonValueKind.Number: return x.GetRawText(); case JsonValueKind.String: return "'" + x.GetString(); }
                var v = x.EnumerateObject().First().Value;
                switch (First(x)) { case "i": return v.GetString()!; case "f": return Py.repr(Float(v.GetString()!)); case "b": return "b" + v.GetString(); case "t": return "(" + string.Join(",", v.EnumerateArray().Select(y => Key(y))) + ")"; }
                int k = v.GetInt32(); var e = T[k];
                if (e[0].GetString() is "l") return "(" + string.Join(",", e[1].EnumerateArray().Select(y => Key(y))) + ")";
                if (e[0].GetString() is "s") return "{" + string.Join(",", e[1].EnumerateArray().Select(y => Key(y)).Order(StringComparer.Ordinal)) + "}";
                return to.ContainsKey(k) ? "@" + k : e[0].GetString() == "o" && e[2].TryGetProperty("id", out var i) ? "id" + i.GetRawText() : "?";
            }
            if (o is null) return "None"; if (Num(o, out var n) && o is not double) return n.ToString(); if (o is string s) return "'" + s; if (o is double d) return Py.repr(d); if (o is Bytes b) return "b" + b.Hex();
            if (o is Id q) return back.TryGetValue(q.o!, out int h) ? "@" + h : "?";
            if (o is ISet S) return "{" + string.Join(",", S.All().Select(Key).Order(StringComparer.Ordinal)) + "}";
            if (back.TryGetValue(o, out int g) && o is not IList) return "@" + g;
            if (Items(o) is object?[] a) return "(" + string.Join(",", a.Select(Key)) + ")";
            return Members(o.GetType()).TryGetValue("id", out var m) ? "id" + Get(m, o) : "?";
        }
        void Fields(JsonElement F, object o, string p, bool extra = true) {
            var M = Members(o.GetType()); var had = new HashSet<string>();
            foreach (var f in F.EnumerateObject()) {
                if (!M.TryGetValue(f.Name, out var m)) { if (soft.Count < 5 && f.Value.ValueKind != JsonValueKind.Null) soft.Add($"{Name(o.GetType())} has no field {f.Name}"); continue; }
                had.Add(f.Name); if (m.GetCustomAttribute<SkipAttribute>() is null) todo.Enqueue((f.Value, Get(m, o), $"{p}.{f.Name}"));
            }
            if (extra) foreach (var (n, m) in M) if (!had.Contains(n) && m.GetCustomAttribute<SkipAttribute>() is null && !Empty(Get(m, o))) No($"{p}.{n}", "no such field yet", Get(m, o));
        }
        /// <summary>a value of the graph in Python's notation, short</summary>
        public string Text(JsonElement x, int deep = 3) {
            string s;
            if (x.ValueKind == JsonValueKind.Null) return "None"; if (x.ValueKind is JsonValueKind.True) return "True"; if (x.ValueKind is JsonValueKind.False) return "False";
            if (x.ValueKind == JsonValueKind.Number) return x.GetRawText(); if (x.ValueKind == JsonValueKind.String) return Py.repr(x.GetString());
            if (x.ValueKind == JsonValueKind.Object) {
                var v = x.EnumerateObject().First().Value; string f = First(x);
                s = f == "t" ? "(" + string.Join(", ", v.EnumerateArray().Select(y => Text(y, deep - 1))) + ")" : f is "r" ? deep < 1 ? "@" + v.GetRawText() : Text(T[v.GetInt32()], deep - 1) : f == "id" ? "id@" + v.GetRawText() : v.GetString() ?? "";
            } else {
                string k = x[0].GetString()!;
                s = k == "o" ? x[1].GetString() + "(" + string.Join(", ", x[2].EnumerateObject().Select(f => f.Name + "=" + Text(f.Value, deep - 1))) + ")"
                    : k == "d" ? "{" + string.Join(", ", x[1].EnumerateArray().Select(y => Text(y[0], deep - 1) + ": " + Text(y[1], deep - 1))) + "}" : (k == "l" ? "[" : "{") + string.Join(", ", x[1].EnumerateArray().Select(y => Text(y, deep - 1))) + (k == "l" ? "]" : "}");
            }
            return s.Length > 400 ? s[..400] + ".." : s;
        }
    }
    public static Dictionary<int, JsonElement> Table(JsonElement T, Dictionary<int, JsonElement>? under = null) {
        var d = under is null ? [] : new Dictionary<int, JsonElement>(under); foreach (var p in T.EnumerateObject()) d[int.Parse(p.Name)] = p.Value; return d;
    }
}
