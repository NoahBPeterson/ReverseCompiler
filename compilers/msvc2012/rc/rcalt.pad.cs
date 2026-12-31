using System; using System.Linq; using System.Collections.Generic;

/// <summary>How many symbols the function had made before a value got its own.  A commutative operation puts the side with the larger key first (FactCanonSort 100ac2c0, OptLeftWeightTree 100abf60), and for two sides of the same rank and size the key is a hash
/// of the symbol's number (OptHashNode 100ac8c0): 32 times the number of a variable, 64 times the number modulo 1024 of a temporary.  All classes of symbols take their numbers from one counter in blocks of 32 (SymAlloc 100a8c60, SymAllocPool 10093a80),
/// so every 32 variables more push the blocks behind them on.  The variables of the callees that were expanded count too and leave nothing else behind: their number is not in the bytes, only its effect on the sides.
/// The step gives the function 32 variables more, k times: named once in front, they make no code</summary>
public static partial class rcalt {
    const string PADS = "pad";
    static bool mine(string l) => l.StartsWith("    int " + PADS) || l.StartsWith("    (void)(" + PADS);
    /// <summary>the text with k blocks of unused variables in place of those it has</summary>
    public static rcread.Src? padded(rcread.Src s, int k) {
        var r = s.copy(); r.decl = new(s.decl.Where(l => !mine(l))); r.body = new(s.body.Where(l => !mine(l))); if (k == 0 && r.decl.Count == s.decl.Count && r.body.Count == s.body.Count) return null;
        for (int i = 0; i < k; i++) { var N = range(32).Select(j => $"{PADS}{i}_{j}"); r.decl.Add("    int " + string.Join(", ", N) + ";"); r.body.Insert(i, "    (void)(" + string.Join(", ", N) + ");"); }
        return r;
    }
}
