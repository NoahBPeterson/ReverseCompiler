public static partial class rclow {
    public partial class Lift {
        /// <summary>what the registers know of a frame cell: how often it is written and read, how often it is loaded into a register that holds its value already on every way (again), and how often a register that holds its value is read by something else
        /// (beside).  A value the allocator put on the stack has neither: NColSpillGlobreg 10186460 and its like give every place that names it a life of its own from the definition to the store or from the load to the use, while a variable whose address
        /// is known elsewhere is stored behind each definition (CmdInsertExit 10186800), stays in its register, and is loaded again where a call or a store through a pointer may have changed it (Enterloads 100cd7a0)</summary>
        public sealed class Mirror { public long w, stores, loads, other, again, beside; }
        /// <summary>frame offset -> what its registers know; only cells that are read and written whole, with one width, and whose address is not taken</summary>
        public Dict<long, Mirror> mirrors() {
            var R = new Dict<long, Mirror>(); var bad = new Set<long>(); var here = new Dictionary<long, Dictionary<string, long>>(); var todo = new Queue<long>();
            Dictionary<string, long> walk(rcfn.Block b, Dictionary<string, long> st, bool count) {
                st = new(st); for (long k = b.start; k < b.end; k++) {
                    var x = ins[k]; long? cell = null, w = null; int at = -1; for (int i = 0; i < x.ops.Count; i++) if (x.ops[i].k == "m" && soff(x.ops[i], k) is long o) { if (x.mn == "lea" || Py.on(x.ops[i].index)) { if (count) bad.Add(o); continue; } (cell, w, at) = (o, fdiv(x.ops[i].w, 8), i); }
                    bool store = at == 0 && x.mn.StartsWith("mov") && x.ops.Count == 2 && x.ops[1].k == "r", load = at == 1 && x.mn.StartsWith("mov") && x.ops[0].k == "r"; string? r = store ? x.ops[1].reg : load ? x.ops[0].reg : null;
                    if (count) {
                        if (cell is long c) { var m = R.SetDefault(c, () => new Mirror()); if (m.w != 0 && m.w != w) bad.Add(c); m.w = w!.Value; if (store || at == 0 && x.mn.StartsWith("mov")) m.stores++; else if (load) { m.loads++; if (st.TryGetValue(r!, out long q) && q == c) m.again++; } else m.other++; }
                        foreach (var (i, o) in enumerate(x.ops)) {
                            if (o.k == "m") { foreach (string? z in new[] { o.@base, o.index }) if (z is not null && st.TryGetValue(z, out long q)) R.SetDefault(q, () => new Mirror()).beside++; }
                            else if (o.k == "r" && !(i == 0 && (x.mn.StartsWith("mov") || x.mn is "lea" or "pop")) && st.TryGetValue(o.reg!, out long q) && !(store && cell == q)) R.SetDefault(q, () => new Mirror()).beside++;
                        }
                    }
                    foreach (string z in written(x)) st.Remove(z);
                    if (cell is long d && at == 0 && !(x.mn is "cmp" or "test" or "call" or "jmp" or "push" || x.mn.StartsWith("comis", "ucomis"))) foreach (string z in st.Where(q => q.Value == d).Select(q => q.Key).ToList()) st.Remove(z);
                    if (r is not null && cell is long e) st[r] = e;
                }
                return st;
            }
            var first = fn.blocks[0L]; here[first.idx] = []; todo.Enqueue(first.idx);
            while (todo.Count > 0) {
                long i = todo.Dequeue(); var o = walk(fn.blocks[i], here[i], false);
                foreach (long n in fn.blocks[i].succ) {
                    if (!here.TryGetValue(n, out var h)) { here[n] = new(o); todo.Enqueue(n); continue; }
                    var gone = h.Where(q => !o.TryGetValue(q.Key, out long v) || v != q.Value).Select(q => q.Key).ToList(); if (gone.Count == 0) continue; foreach (string z in gone) h.Remove(z); todo.Enqueue(n);
                }
            }
            foreach (var b in fn.blocks) if (here.TryGetValue(b.idx, out var h)) walk(b, h, true);
            foreach (long o in R.Keys.ToList()) if (bad.Has(o) || saves.Has(o) || R[o].w == 0) R.Del(o); return R;
        }
    }
}
