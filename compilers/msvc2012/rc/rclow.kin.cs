/// <summary>rclow: the type of a place from its neighbours</summary>
public static partial class rclow {
    public partial class Lift {
        /// <summary>how many stores and copies floatkin() made floats</summary>
        public long kins;
        /// <summary>`p->x = a; p->y = b; p->z = 0.0f;`: the zero is stored as whole number (LoTurnFloatIntoInt 1014dfb0 through a pointer, GrgAvoidFpConstantLoads 1016ad10 into an object of the frame), as every float copied from memory to memory.
        /// Up to there it is the float 0: the optimizer has one value for it and every other 0.0f of the function, so a comparison behind it reads the register that was set in front of the store.
        /// The bytes show the type at the neighbours: two places 4 and 8 bytes away in the same object, or one on each side, that the function reads or writes as floats.  The place itself proves nothing: variables of disjoint blocks share it (StackPack).
        /// Option fkin: "0" off, "1" zeros (default), "2" copies from memory to memory as well</summary>
        // probe: 0x140ce5ee0 (8 rows with `= 0`, 0 with `= 0.0f`)
        void floatkin() {
            kins = 0; string how = opts.Get("fkin") is { IsNone: false } f ? (string)f : env("RC_FKIN") ?? "1"; if (how == "0") return;
            var F = new Dictionary<string, HashSet<long>>();
            (string where, long at)? kin(N n) {
                if (n.T.n != 4 || n.op != "m") return null; if (n.a[1] is not null) return null; var (w, at) = spot(n);
                if (n.mem.so is long so) return n.a[0] is null && atobj(so + n.mem.d) is long o ? ("frame " + o, at) : null; return n.a[0] is null && n.mem.va is null ? null : (w, at);
            }
            foreach (var s in sts()) foreach (var n in s.nodes()) if (n is { op: "m", T: { c: 5, n: 4 } } && kin(n) is var (w, at)) { if (!F.TryGetValue(w, out var H)) F[w] = H = []; H.Add(at); }
            if (F.Count == 0) return;
            bool near(N n) => kin(n) is var (w, at) && F.TryGetValue(w, out var H) && (H.Contains(at - 4) || H.Contains(at + 4)) && (H.Contains(at - 8) || H.Contains(at + 8) || H.Contains(at - 4) && H.Contains(at + 4));
            foreach (var s in sts()) {
                if (s.kind != "store" || s.x == "vol" || s.dn is not { op: "m", T: { n: 4 } } m || m.T.c == 5) continue;
                if (s.e is { op: "c" } c && c.x.IsInt && (Int)c.x == 0 && near(m)) { m.T = (5, 4); s.e = new N("f", null, (5, 4), 0.0); kins++; }
                else if (how == "2" && s.e is { op: "m", T: { n: 4 } } q && q.T.c != 5 && (near(m) || near(q))) { m.T = (5, 4); q.T = (5, 4); kins++; }
            }
        }
    }
}
