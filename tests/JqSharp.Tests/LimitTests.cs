namespace JqSharp.Tests;

// MaxSteps, RegexMatchTimeout and cancellation inside a regular expression match.
public class LimitTests
{
    // Backtracks for practically forever: without a limit these tests do not end.
    private const string SlowRegex = "test(\"(a*)*b\")";
    private static readonly string SlowInput = "\"" + new string('a', 60) + "\"";

    [Theory]
    [InlineData("def f: 1 + f; f")]
    [InlineData("def f: f; f")]
    [InlineData("[range(infinite)]")]
    [InlineData("try (def f: 1 + f; f) catch 0")]
    [InlineData("def f: try (def g: 1 + g; g) catch f; f")]
    public void Should_StopRunawayQuery_When_MaxStepsIsSet(string src)
    {
        JqCode code = JqQuery.Parse(src).Compile(new JqCompilerOptions { MaxSteps = 100000 });

        JqLimitException err = Assert.Throws<JqLimitException>(() => code.Run(null).ToList());
        Assert.Equal("exceeded the limit of 100000 steps", err.Message);
    }

    [Fact]
    public void Should_KeepOutputsBeforeLimit_When_Enumerating()
    {
        JqCode code = JqQuery.Parse("1, 2, (def f: f; f)").Compile(new JqCompilerOptions { MaxSteps = 1000 });
        using IEnumerator<object?> outputs = code.Run(null).GetEnumerator();

        Assert.True(outputs.MoveNext());
        Assert.True(outputs.MoveNext());
        Assert.Equal(2L, outputs.Current);
        Assert.Throws<JqLimitException>(() => outputs.MoveNext());
    }

    [Fact]
    public void Should_CountStepsForEachRun_When_CodeIsReused()
    {
        JqCode code = JqQuery.Parse("[range(.)] | length").Compile(new JqCompilerOptions { MaxSteps = 1000 });

        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(new object?[] { 50L }, code.Run(50L));
        }
        Assert.Throws<JqLimitException>(() => code.Run(5000L).ToList());
    }

    [Fact]
    public void Should_CountStepsForEachInput_When_FilterHasManyInputs()
    {
        JqFilter filter = new("[range(.)] | length", new JqFilterOptions { MaxSteps = 1000 });

        Assert.Equal(200, filter.Enumerate(string.Join("\n", Enumerable.Repeat("50", 200))).Count());
        Assert.Throws<JqLimitException>(() => filter.Run("50 5000"));
    }

    [Fact]
    public void Should_StopRegex_When_MatchTimeoutIsSet()
    {
        JqFilterOptions options = new() { RegexMatchTimeout = TimeSpan.FromMilliseconds(50) };

        JqLimitException err = Assert.Throws<JqLimitException>(() => JqFilter.Run(SlowRegex, SlowInput, options));
        Assert.Equal("regular expression match timed out after 50 ms", err.Message);
        Assert.Throws<JqLimitException>(() => JqFilter.Run("try " + SlowRegex + " catch 0", SlowInput, options));
        Assert.Throws<JqLimitException>(() => JqFilter.Run("[match(\"(a*)*b\"; \"g\")]", SlowInput, options));
        Assert.Throws<JqLimitException>(() => JqFilter.Run("gsub(\"(a*)*b\"; \"\")", SlowInput, options));
    }

    [Fact]
    public void Should_StopRegex_When_TokenIsCanceled()
    {
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(150));
        JqCode code = JqQuery.Parse(SlowRegex).Compile();

        Assert.ThrowsAny<OperationCanceledException>(() => code.Run(new string('a', 60), cts.Token).ToList());
    }

    [Fact]
    public void Should_StopRegexAtTimeout_When_TokenAndTimeoutAreSet()
    {
        using CancellationTokenSource cts = new(TimeSpan.FromMinutes(10));
        JqFilterOptions options = new() { RegexMatchTimeout = TimeSpan.FromMilliseconds(50) };

        Assert.Throws<JqLimitException>(() => JqFilter.Run(SlowRegex, SlowInput, options, cts.Token));
    }

    [Theory]
    [InlineData("test(\"b+\")", "true")]
    [InlineData("test(\"c\")", "false")]
    [InlineData("[match(\"a|b\"; \"g\").string]", "[\"a\",\"b\",\"b\"]")]
    [InlineData("gsub(\"(?<x>b)\"; \"<\\(.x)>\")", "\"a<b><b>\"")]
    [InlineData("split(\"b\"; null)", "[\"a\",\"\",\"\"]")]
    [InlineData("capture(\"(?<x>b+)\")", "{\"x\":\"bb\"}")]
    public void Should_GiveSameResults_When_LimitsAndTokenAreSet(string src, string expected)
    {
        using CancellationTokenSource cts = new();
        JqFilterOptions limited = new() { CompactOutput = true, MaxSteps = 100000, RegexMatchTimeout = TimeSpan.FromSeconds(30) };

        Assert.Equal(expected, JqFilter.Run(src, "\"abb\"", new JqFilterOptions { CompactOutput = true }));
        Assert.Equal(expected, JqFilter.Run(src, "\"abb\"", new JqFilterOptions { CompactOutput = true }, cts.Token));
        Assert.Equal(expected, JqFilter.Run(src, "\"abb\"", limited, cts.Token));
    }

    [Fact]
    public void Should_Throw_When_LimitIsOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new JqCompilerOptions { MaxSteps = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new JqFilterOptions { MaxSteps = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new JqCompilerOptions { RegexMatchTimeout = TimeSpan.Zero });
        Assert.Throws<ArgumentOutOfRangeException>(() => new JqFilterOptions { RegexMatchTimeout = TimeSpan.FromDays(30) });
        Assert.Null(new JqFilterOptions { MaxSteps = null, RegexMatchTimeout = null }.MaxSteps);
    }
}
