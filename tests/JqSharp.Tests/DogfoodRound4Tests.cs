using System.Numerics;

namespace JqSharp.Tests;

// Regressions for what dogfooding round 4 found (docs/dogfooding/round4.md).
public class DogfoodRound4Tests
{
    private static readonly JqFilterOptions Compact = new() { CompactOutput = true };

    [Theory]
    [InlineData(".n//=12", "{\"a\":7,\"n\":12}")]
    [InlineData(".n//=-5", "{\"a\":7,\"n\":-5}")]
    [InlineData(".n//=1.5", "{\"a\":7,\"n\":1.5}")]
    [InlineData(".a//=1", "{\"a\":7}")]
    [InlineData(".n//=.a", "{\"a\":7,\"n\":7}")]
    [InlineData(".n//=[.a,2]", "{\"a\":7,\"n\":[7,2]}")]
    [InlineData(".n//=\"xy\"", "{\"a\":7,\"n\":\"xy\"}")]
    [InlineData(".n//= 12", "{\"a\":7,\"n\":12}")]
    [InlineData(".n//.a", "7")]
    public void Should_KeepCharacterAfterOperator_When_AlternativeUpdateHasNoSpace(string src, string expected)
    {
        Assert.Equal(expected, JqFilter.Run(src, "{\"a\":7}", Compact));
    }

    [Theory]
    [InlineData("[1,2,3]", "[[\"a\"],[0]]", "delpaths([[\"a\"],[0]]) cannot be applied to [1,2,3]: expected an object but got: array ([2,3])")]
    [InlineData("[1,2,3]", "[[0],[\"a\"]]", "delpaths([[0],[\"a\"]]) cannot be applied to [1,2,3]: expected an object but got: array ([2,3])")]
    [InlineData("[[1]]", "[[0,\"x\"],[0,0]]", "delpaths([[0,\"x\"],[0,0]]) cannot be applied to [[1]]: expected an object but got: array ([])")]
    public void Should_GiveMessage_When_DelpathsFailsAfterDeletingAPath(string input, string paths, string expected)
    {
        // gojq ends the preview at the placeholder of the deleted value: "array ([)"
        JqFilter filter = new("delpaths(" + paths + ")", Compact);
        for (int i = 0; i < 2; i++)
        {
            JqException err = Assert.ThrowsAny<JqException>(() => filter.Run(input));
            Assert.Equal(expected, err.Message);
        }
        Assert.Equal(JqValue.ToJson(expected), JqFilter.Run("try delpaths(" + paths + ") catch .", input, Compact));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a-b")]
    [InlineData("1a")]
    [InlineData("$x")]
    [InlineData(" f")]
    [InlineData("a::b")]
    [InlineData("and")]
    [InlineData("null")]
    [InlineData("\uD568\uC218")]
    public void Should_Throw_When_FunctionNameCannotBeCalled(string name)
    {
        Assert.Throws<ArgumentException>(() => new JqFilterOptions().AddFunction(name, 0, 0, (v, args) => v));
        Assert.Throws<ArgumentException>(() => new JqCompilerOptions().AddIterFunction(name, 0, 0, (v, args) => new[] { v }));
    }

    [Fact]
    public void Should_AcceptName_When_ItIsAnIdentifier()
    {
        JqFilterOptions options = new();
        options.AddFunction("_f1", 0, 0, (v, args) => 1);
        options.AddFunction("Andy", 0, 0, (v, args) => 2);

        Assert.Equal("3", JqFilter.Run("_f1 + Andy", "null", options));
    }

    [Fact]
    public void Should_NameFunction_When_ReturnValueIsUnsupported()
    {
        JqFilterOptions options = new();
        options.AddFunction("d", 0, 0, (v, args) => DateTime.MinValue);
        options.AddIterFunction("ds", 0, 0, (v, args) => new object?[] { 1, new[] { 1 } });

        ArgumentException err = Assert.Throws<ArgumentException>(() => JqFilter.Run("try d catch 0", "1", options));
        Assert.StartsWith("the function d returned an unsupported value: invalid type: System.DateTime", err.Message);
        err = Assert.Throws<ArgumentException>(() => JqFilter.Run("[ds]", "1", options));
        Assert.StartsWith("the function ds returned an unsupported value: invalid type: System.Int32[]", err.Message);
    }

    [Fact]
    public void Should_KeepCause_When_JqExceptionHasInnerException()
    {
        InvalidOperationException cause = new("db");
        JqFilterOptions options = new();
        options.AddFunction("lookup", 0, 0, (v, args) => throw new JqException("lookup failed", cause));

        JqException err = Assert.ThrowsAny<JqException>(() => JqFilter.Run("lookup", "1", options));
        Assert.Equal("lookup failed", err.Message);
        Assert.Same(cause, err.InnerException);
        Assert.Equal("\"lookup failed\"", JqFilter.Run("try lookup catch .", "1", options));
    }

    [Fact]
    public void Should_ConvertLiteral_When_ToNumberIsCalled()
    {
        Assert.Equal(12L, new JsonNumber("12").ToNumber());
        Assert.Equal(1.5, new JsonNumber("1.5").ToNumber());
        Assert.Equal(1.0, new JsonNumber("1.0").ToNumber());
        Assert.Equal(BigInteger.Parse("100000000000000000000"), new JsonNumber("100000000000000000000").ToNumber());

        // numbers inside an array from JSON text are JsonNumbers
        JqFilterOptions options = new();
        options.AddFunction("mysum", 0, 0, (v, args) =>
            ((List<object?>)v!).Sum(static x => Convert.ToDouble(x is JsonNumber n ? n.ToNumber() : x)));
        Assert.Equal("3", JqFilter.Run("mysum", "[1,2]", options));
        Assert.Equal("3", JqFilter.Run("[1,2] | mysum", "null", options));
    }
}
