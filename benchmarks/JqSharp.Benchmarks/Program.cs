using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using JqSharp;

// Run from the repository root, on both runtimes:
//   dotnet run -c Release -f net10.0 --project benchmarks/JqSharp.Benchmarks -- --filter * --runtimes net10.0 net48
// Add "--job short" for a quick, less precise run, or a name instead of * (like *GroupBy*) for one benchmark.
BenchmarkSwitcher.FromAssembly(typeof(FilterBenchmarks).Assembly).Run(args);

/// <summary>
/// The paths a consumer pays for: compiling a filter, text in and text out, and the interpreter and the builtins on
/// 10,000 records.
/// </summary>
[MemoryDiagnoser]
public class FilterBenchmarks
{
    private const int Records = 10000;
    private const string SelectFilter = ".[] | select(.price > 500) | {name, total: (.price * .qty)}";

    private string _array = "";
    private string _ndjson = "";
    private object? _value;
    private JqFilter _identityText = null!;
    private JqFilter _selectNdjson = null!;
    private Dictionary<string, JqCode> _codes = null!;

    [GlobalSetup]
    public void Setup()
    {
        Random random = new(42);
        StringBuilder array = new("[");
        StringBuilder ndjson = new();
        for (int i = 0; i < Records; i++)
        {
            string record = "{\"id\":" + i
                + ",\"name\":\"item-" + random.Next(100000)
                + "\",\"category\":\"cat-" + random.Next(50)
                + "\",\"price\":" + random.Next(100000) / 100 + "." + random.Next(10, 100)
                + ",\"qty\":" + random.Next(1, 20)
                + ",\"tags\":[\"a\",\"b\",\"c\"],\"nested\":{\"x\":" + i + ",\"y\":[1,2,3],\"z\":null}}";
            array.Append(i == 0 ? "" : ",").Append(record);
            ndjson.Append(record).Append('\n');
        }
        _array = array.Append(']').ToString();
        _ndjson = ndjson.ToString();
        _value = JqValue.FromJson(_array);
        _identityText = new JqFilter(".", new JqFilterOptions { CompactOutput = true });
        _selectNdjson = new JqFilter(SelectFilter.Substring(".[] | ".Length), new JqFilterOptions { CompactOutput = true });
        _codes = new Dictionary<string, string>
        {
            ["select"] = "[" + SelectFilter + "]",
            ["sort"] = "map(.name) | sort",
            ["sort_by"] = "sort_by(.price)",
            ["group_by"] = "group_by(.category) | map({category: .[0].category, count: length})",
            ["unique_by"] = "unique_by(.name) | length",
            ["reduce"] = "reduce range(100000) as $i (0; . + $i)",
            ["regex"] = "map(select(.name | test(\"^item-[0-9]*7$\"))) | length",
            ["strings"] = "map(.name | ascii_upcase | split(\"-\") | join(\"_\"))",
            ["entries"] = "map(with_entries(select(.value != null)))",
            ["paths"] = "[paths] | length",
            ["update"] = "map(.nested.x += 1 | del(.tags))",
        }.ToDictionary(static kv => kv.Key, static kv => JqQuery.Parse(kv.Value).Compile());
    }

    private int Run(string name)
    {
        int count = 0;
        foreach (object? unused in _codes[name].Run(_value))
        {
            count++;
        }
        return count;
    }

    [Benchmark]
    public JqFilter Compile() => new(SelectFilter);

    [Benchmark]
    public string TextIdentity() => _identityText.Run(_array);

    [Benchmark]
    public string TextSelectNdjson() => _selectNdjson.Run(_ndjson);

    [Benchmark]
    public int Select() => Run("select");

    [Benchmark]
    public int Sort() => Run("sort");

    [Benchmark]
    public int SortBy() => Run("sort_by");

    [Benchmark]
    public int GroupBy() => Run("group_by");

    [Benchmark]
    public int UniqueBy() => Run("unique_by");

    [Benchmark]
    public int Reduce() => Run("reduce");

    [Benchmark]
    public int Regex() => Run("regex");

    [Benchmark]
    public int Strings() => Run("strings");

    [Benchmark]
    public int Entries() => Run("entries");

    [Benchmark]
    public int Paths() => Run("paths");

    [Benchmark]
    public int Update() => Run("update");
}
