public static partial class rcdec {
    /// <summary>signature of a called function (rcdec.Dec.callsig): args [(kind "r", "x", "?" or "s", parsed type)], ret the parsed return type (None: void), src where it comes from
    /// ("dev", "pdb", "va", "live", "live-" for an incomplete scan), var: declared with `...`, pt the pointees of the arguments (devcalls pointees)</summary>
    public sealed class Sig { public Lst<(string, Tup)> args = []; public Tup? ret; public string? src; public bool? var; public Lst<(long, bool)?>? pt; }

    /// <summary>a statement of a block (rcdec.Dec._build_items).  k = "eff": e is the effect, lhs the value its result is bound to; "def": v is the value that gets a local;
    /// "asg": v (a phi operand) is assigned to the variable web, phi is the join it feeds.  pos: instruction index, or a place between two instructions (float)</summary>
    public sealed class Item { public Val pos; public string k = ""; public rcsem.V? e, lhs, v, phi; public long? web; }

    /// <summary>result of a search (rcdec.search, msearch): rows of the first text that compiled at once (None: it did not) and of the best one, how it was reached, its text and options, number of
    /// compiles and of those that failed; msearch: the winning start and [(start, best rows, compiles)]</summary>
    public sealed class Found {
        public long? first, best; public string? label, text; public long tried, errors; public Obj opts = new();
        public string? start; public Lst<(string name, long? best, long tried)>? starts;
    }
}
