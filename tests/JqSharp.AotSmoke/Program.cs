using System.Text.Json;
using System.Text.Json.Nodes;
using JqSharp;

// Each check runs a part of the library that trimming or Native AOT could break: the embedded builtins, regular
// expressions, the System.Text.Json conversions, delegates of custom functions and the date functions.
int failures = 0;

void Check(string name, string expected, Func<string> run)
{
    string actual;
    try
    {
        actual = run();
    }
    catch (Exception e)
    {
        actual = e.GetType().Name + ": " + e.Message;
    }
    if (actual != expected)
    {
        failures++;
        Console.WriteLine("FAIL " + name + ": expected " + expected + ", got " + actual);
    }
}

JqFilterOptions compact = new() { CompactOutput = true };
const string Doc = "{\"items\":[{\"name\":\"a\",\"price\":5},{\"name\":\"b\",\"price\":20.50}]}";

Check("text", "\"b\"", () => JqFilter.Run(".items[] | select(.price > 10) | .name", Doc));
Check("builtins in jq", "[[\"a\",5],[\"b\",20.50]]", () => JqFilter.Run("[.items[] | to_entries | map(.value)]", Doc, compact));
Check("group_by", "[[1,1],[2]]", () => JqFilter.Run("group_by(.)", "[2,1,1]", compact));
Check("regex", "[\"a1\",\"b22\"]", () => JqFilter.Run("[scan(\"[a-z]\\\\d+\")]", "\"a1 b22\"", compact));
Check("named capture", "{\"k\":\"x\",\"v\":\"1\"}", () => JqFilter.Run("capture(\"(?<k>\\\\w)=(?<v>\\\\d)\")", "\"x=1\"", compact));
Check("dates", "\"2015-03-05T23:51:47Z\"", () => JqFilter.Run("todate", "1425599507"));
Check("strptime", "1425599507", () => JqFilter.Run("strptime(\"%Y-%m-%dT%H:%M:%SZ\") | mktime", "\"2015-03-05T23:51:47Z\""));
Check("formats", "\"YSBi\"", () => JqFilter.Run("@base64", "\"a b\""));
Check("math", "1024", () => JqFilter.Run("pow(2; 10)", "null"));
Check("big integers", "100000000000000000000002", () => JqFilter.Run(". + 1", "100000000000000000000001"));
Check("error", "JqValueException: error: boom", () => JqFilter.Run("error(\"boom\")", "null"));
Check("parse error", "JqParseException", () =>
{
    try
    {
        return JqFilter.Run(".[", "null");
    }
    catch (JqParseException)
    {
        return "JqParseException";
    }
});
Check("args", "\"v\"", () => JqFilter.Run("$x", "null", new JqFilterOptions { Args = { ["x"] = "v" } }));

Check("JsonElement", "20.50", () =>
{
    using JsonDocument document = JsonDocument.Parse(Doc);
    return new JqFilter(".items[1].price").Enumerate(document.RootElement).Single().GetRawText();
});
Check("JsonDocument", "2", () =>
{
    using JsonDocument document = JsonDocument.Parse(Doc);
    return new JqFilter(".items | length").Enumerate(document).Single().GetRawText();
});
Check("JsonNode", "[\"a\",\"b\"]", () => new JqFilter("[.items[].name]").Enumerate(JsonNode.Parse(Doc)).Single()!.ToJsonString());

Check("values", "6", () =>
{
    JqCode code = JqQuery.Parse(". + $n").Compile(new JqCompilerOptions { Variables = ["$n"] });
    return JqValue.ToJson(code.Run(1, 5).Single());
});
Check("modules", "3", () =>
{
    JqCode code = JqQuery.Parse("import \"m\" as m; m::inc").Compile(new JqCompilerOptions { ModuleLoader = new Modules() });
    return JqValue.ToJson(code.Run(2).Single());
});

Check("custom function", "[\"A\",0,1,2]", () =>
{
    JqFilterOptions options = new() { CompactOutput = true };
    options.AddFunction("upper", 0, 0, (v, args) => ((string)v!).ToUpperInvariant());
    options.AddIterFunction("upto", 1, 1, (v, args) => Enumerable.Range(0, (int)(long)args[0]!).Cast<object?>());
    return JqFilter.Run("[upper, upto(3)]", "\"a\"", options);
});
Check("step limit", "JqLimitException: exceeded the limit of 1000 steps", () =>
    JqFilter.Run("def f: 1 + f; f", "null", new JqFilterOptions { MaxSteps = 1000 }));
Check("regex timeout", "JqLimitException: regular expression match timed out after 50 ms", () =>
    JqFilter.Run("test(\"(a*)*b\")", "\"" + new string('a', 60) + "\"", new JqFilterOptions { RegexMatchTimeout = TimeSpan.FromMilliseconds(50) }));
Check("cancellation in a regex", "OperationCanceledException", () =>
{
    using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(150));
    try
    {
        return JqFilter.Run("test(\"(a*)*b\")", "\"" + new string('a', 60) + "\"", null, cts.Token);
    }
    catch (OperationCanceledException)
    {
        return "OperationCanceledException";
    }
});

Console.WriteLine(failures == 0 ? "all checks passed" : failures + " checks failed");
return failures;

internal sealed class Modules : IJqModuleLoader
{
    public IEnumerable<JqQuery> LoadInitModules() => [];

    public JqQuery LoadModule(string name, Dictionary<string, object?>? meta) => JqQuery.Parse("def inc: . + 1;");

    public object? LoadJson(string name, Dictionary<string, object?>? meta) => null;
}
