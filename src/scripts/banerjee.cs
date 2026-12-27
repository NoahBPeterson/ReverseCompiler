namespace scripts;
using model;

/// <summary>banerjee FILE: runs model.Banerjee on the cases of a file, for the comparison with the compiler's own routine (runs/low/main/banerjee.py). A line: [levels, terms, terms, depth, limits[second][level][index][upper]], a term [level, factor or null, minus, add or null, open]</summary>
public static class banerjee {
    public static void main(Lst<string> argv) {
        foreach (var l in File.ReadLines(argv[0])) {
            var h = System.Text.Json.JsonDocument.Parse(l).RootElement; long? maybe(System.Text.Json.JsonElement e) => e.ValueKind == System.Text.Json.JsonValueKind.Null ? null : e.GetInt64();
            List<Banerjee.Term> terms(int k) => h[k].EnumerateArray().Select(t => new Banerjee.Term(t[0].GetInt32(), maybe(t[1]), t[2].GetInt32() != 0, maybe(t[3]), t[4].GetInt32() != 0)).ToList(); var B = h[4];
            var b = new Banerjee(terms(1), terms(2), h[3].GetInt32(), (n, i, up, second) => B[second ? 1 : 0][n][i][up ? 1 : 0].GetInt32()); Console.WriteLine(string.Join(" ", b.vectors(h[0].EnumerateArray().Select(x => x.GetInt32())).Select(v => v.ToString("x"))));
        }
    }
}
