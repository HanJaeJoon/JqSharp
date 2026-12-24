#if NET8_0_OR_GREATER
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JqSharp.Tests;

public class SystemTextJsonTests
{
    private static JsonElement Element(string json, JsonDocumentOptions options = default)
    {
        using JsonDocument document = JsonDocument.Parse(json, options);
        return document.RootElement.Clone();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("1.10")]
    [InlineData("1e1000")]
    [InlineData("-0.0")]
    [InlineData("100000000000000000000001")]
    [InlineData("{\"a\":[1,2.50,null,false],\"b\":{\"c\":\"\u00e9\U0001f600\\n<&\"}}")]
    public void Should_KeepJson_When_ConvertedBothWays(string json)
    {
        JsonNode? node = JsonNode.Parse(json);

        Assert.Equal(json, JqValue.ToJson(JqValue.FromJsonElement(Element(json))));
        Assert.Equal(json, JqValue.ToJson(JqValue.FromJsonNode(node)));
        Assert.Equal(json, JqValue.ToJsonElement(JqValue.FromJson(json)).GetRawText());
        Assert.True(JsonNode.DeepEquals(node, JqValue.ToJsonNode(JqValue.FromJson(json))));
    }

    [Fact]
    public void Should_GiveJsonNumbers_When_ResultsAreConverted()
    {
        JsonElement big = JqValue.ToJsonElement(BigInteger.Parse("100000000000000000000001"));
        Assert.Equal(JsonValueKind.Number, big.ValueKind);
        Assert.False(big.TryGetInt64(out _));
        Assert.Equal(100000000000000000000001m, big.GetDecimal());
        Assert.Equal(BigInteger.Parse("100000000000000000000001"), BigInteger.Parse(big.GetRawText()));

        JsonElement[] results = new JqFilter("nan, infinite, -infinite, .a").Enumerate(Element("{\"a\":1.10}")).ToArray();
        Assert.Equal(JsonValueKind.Null, results[0].ValueKind);
        Assert.Equal(double.MaxValue, results[1].GetDouble());
        Assert.Equal(-double.MaxValue, results[2].GetDouble());
        Assert.Equal("1.10", results[3].GetRawText());
        Assert.Null(JqValue.ToJsonNode(double.NaN));
        Assert.Null(JqValue.ToJsonNode(null));
        Assert.Equal(double.MaxValue, JqValue.ToJsonNode(double.PositiveInfinity)!.GetValue<double>());
    }

    [Fact]
    public void Should_Convert_When_ValueIsNestedDeeply()
    {
        // 200 levels is over the default limit of System.Text.Json; build the node by hand to go through its writer too.
        string json = new string('[', 200) + new string(']', 200);
        JsonNode node = new JsonArray();
        for (int i = 1; i < 200; i++)
        {
            node = new JsonArray((JsonNode?)node);
        }

        JsonElement element = JqValue.ToJsonElement(JqValue.FromJson(json));
        Assert.Equal(json, element.GetRawText());
        Assert.Equal(json, JqValue.ToJson(element));
        Assert.Equal(json, JqValue.ToJson(node));
        Assert.Equal(json, JqValue.ToJson(JqValue.ToJsonNode(node)));
    }

    [Fact]
    public void Should_ThrowJqException_When_NodeIsTooDeep()
    {
        // Without a limit JsonNode.WriteTo overflows the stack and kills the process.
        JsonNode node = new JsonArray();
        for (int i = 0; i < 20000; i++)
        {
            node = new JsonArray((JsonNode?)node);
        }

        Assert.Equal("exceeded max depth", Assert.ThrowsAny<JqException>(() => JqValue.FromJsonNode(node)).Message);
    }

    [Fact]
    public void Should_ThrowArgumentException_When_ValueHasNoJson()
    {
        Assert.Throws<ArgumentException>(() => JqValue.FromJsonElement(default));
        Assert.Throws<ArgumentException>(() => JqValue.ToJson(default(JsonElement)));
        Assert.Throws<ArgumentException>(() => new JqFilter(".").Enumerate(default(JsonElement)));
        Assert.Throws<ArgumentException>(() => JqValue.FromJsonNode(JsonValue.Create(double.NaN)));
        Assert.Throws<ArgumentException>(() => JqValue.ToJsonElement(new[] { 1 }));
        Assert.Throws<ArgumentException>(() => JqValue.ToJsonNode(new[] { 1 }));
    }

    [Fact]
    public void Should_DropCommentsAndTrailingCommas_When_DocumentAllowedThem()
    {
        JsonDocumentOptions options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

        Assert.Equal("{\"a\":[1.10,2]}", JqValue.ToJson(Element("{\"a\":[1.10,/* c */2,],}", options)));
    }

    [Fact]
    public void Should_NormalizeValues_When_PassedToRun()
    {
        using JsonDocument document = JsonDocument.Parse("{\"a\":[1,null]}");
        List<object?> input = new()
        {
            document,
            document.RootElement,
            JsonNode.Parse("{\"a\":2}"),
            new Dictionary<string, object?> { ["n"] = JsonValue.Create(1.10m), ["z"] = Element("null") },
            1,
        };
        JqCode code = JqQuery.Parse("., $x").Compile(new JqCompilerOptions { Variables = new[] { "$x" } });

        Assert.Equal(
            new[] { "[{\"a\":[1,null]},{\"a\":[1,null]},{\"a\":2},{\"n\":1.10,\"z\":null},1]", "\"v\"" },
            code.Run(input, Element("\"v\"")).Select(JqValue.ToJson));
        Assert.Same(document, input[0]);
        Assert.Equal("{\"a\":[1,null]}", JqValue.ToJson(document));
    }

    [Fact]
    public void Should_NotDependOnInputDocument_When_DocumentIsDisposed()
    {
        IEnumerable<JsonElement> results;
        using (JsonDocument document = JsonDocument.Parse("{\"a\":[1,2]}"))
        {
            results = new JqFilter(".a, .a[]").Enumerate(document.RootElement);
        }

        Assert.Equal(new[] { "[1,2]", "1", "2" }, results.Select(static e => e.GetRawText()));
        Assert.Equal(new[] { "[1,2]", "1", "2" }, results.Select(static e => e.GetRawText()));
    }

    [Theory]
    [InlineData(false, false, ".", "\"a\\nb\"")]
    [InlineData(true, false, ".", "[\"a\\nb\"]")]
    [InlineData(false, true, "[., input]", "[null,\"a\\nb\"]")]
    [InlineData(true, true, "[., inputs]", "[null,[\"a\\nb\"]]")]
    public void Should_UseValueAsOnlyInput_When_ElementOrNodeIsGiven(bool slurp, bool nullInput, string src, string expected)
    {
        JqFilter filter = new(src, new JqFilterOptions { Slurp = slurp, NullInput = nullInput, RawInput = true, RawOutput = true, Tab = true });

        Assert.Equal(new[] { expected }, filter.Enumerate(Element("\"a\\nb\"")).Select(static e => e.GetRawText()));
        Assert.Equal(new[] { expected }, filter.Enumerate(JsonValue.Create("a\nb")).Select(static n => n!.ToJsonString()));
    }

    [Fact]
    public void Should_UseNull_When_NodeIsNull()
    {
        Assert.Equal(new JsonNode?[] { null }, new JqFilter(".").Enumerate((JsonNode?)null));
    }

    [Fact]
    public void Should_RunOnRootElement_When_InputIsDocument()
    {
        JqFilter filter = new(".a[]");
        JsonDocument document = JsonDocument.Parse("{\"a\":[1.10,\"x\"]}");
        IEnumerable<JsonElement> results = filter.Enumerate(document);
        document.Dispose();

        // the document was read before Enumerate returned
        Assert.Equal(new[] { "1.10", "\"x\"" }, results.Select(static e => e.GetRawText()));
        Assert.Throws<ArgumentNullException>(() => filter.Enumerate((JsonDocument)null!));
        Assert.Throws<ObjectDisposedException>(() => filter.Enumerate(document));
        // as in 0.2.0, a null named input is the JsonNode overload
        Assert.Null(new JqFilter(".").Enumerate(input: null).Single());
    }

    [Fact]
    public void Should_LeaveInputAttached_When_NodeHasParent()
    {
        JsonNode parent = JsonNode.Parse("{\"a\":{\"b\":1}}")!;
        JsonNode result = new JqFilter(".").Enumerate(parent["a"]).Single()!;
        result["b"] = 2;

        Assert.Null(result.Parent);
        Assert.Equal("{\"a\":{\"b\":1}}", parent.ToJsonString());
    }

    [Fact]
    public void Should_StopRunawayFilter_When_TokenIsCanceled()
    {
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));

        Assert.ThrowsAny<OperationCanceledException>(() => new JqFilter("def f: 1 + f; f").Enumerate(Element("1"), cts.Token).ToList());
        Assert.ThrowsAny<OperationCanceledException>(() => new JqFilter(".").Enumerate(JsonNode.Parse("1"), cts.Token).ToList());
    }
}
#endif
