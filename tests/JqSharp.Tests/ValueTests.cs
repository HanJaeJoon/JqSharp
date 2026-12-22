using System.Numerics;

namespace JqSharp.Tests;

// Ported from gojq compare_test.go, encoder_test.go and preview_test.go (the cases added since 0.1.0).
public class ValueTests
{
    // Exact powers of two (math.Ldexp in gojq)
    private const double TwoTo63 = 9223372036854775808d;
    private const double TwoTo100 = 1267650600228229401496703205376d;

    [Fact]
    public void Should_CompareExactly_When_ComparingBigIntegersAndFloats()
    {
        BigInteger big = BigInteger.One << 1100;
        (object? L, object? R, int Expected)[] testCases =
        {
            (big, double.PositiveInfinity, -1),
            (double.PositiveInfinity, big, 1),
            (-big, double.NegativeInfinity, 1),
            (double.NegativeInfinity, -big, -1),
            (BigInteger.One << 100, TwoTo100, 0),
            ((BigInteger.One << 100) + 1, TwoTo100, 1),
            (BigInteger.One, double.NaN, 1),
            (double.NaN, BigInteger.One, -1),
        };

        Assert.Equal(testCases.Select(static tc => tc.Expected), testCases.Select(static tc => Jq.Compare(tc.L, tc.R)));
    }

    [Fact]
    public void Should_CompareExactly_When_ComparingLargeIntegersAndFloats()
    {
        const long x = 1L << 53;
        (object? L, object? R, int Expected)[] testCases =
        {
            (x, (double)x, 0),
            ((double)x, x, 0),
            (x + 1, (double)x, 1),
            ((double)x, x + 1, -1),
            (-x - 1, (double)-x, -1),
            ((double)-x, -x - 1, 1),
            (x + 1, double.NaN, 1),
            (double.NaN, x + 1, -1),
            (long.MaxValue, TwoTo63, -1),
            (TwoTo63, long.MaxValue, 1),
            (long.MinValue, -TwoTo63, 0),
            (long.MaxValue, double.PositiveInfinity, -1),
            (long.MinValue, double.NegativeInfinity, 1),
        };

        Assert.Equal(testCases.Select(static tc => tc.Expected), testCases.Select(static tc => Jq.Compare(tc.L, tc.R)));
    }

    [Fact]
    public void Should_SortKeys_When_MarshalingObjectWithManyKeys()
    {
        Dictionary<string, object?> v = new()
        {
            ["i"] = 9L, ["h"] = 8L, ["g"] = 7L, ["f"] = 6L, ["e"] = 5L, ["d"] = 4L, ["c"] = 3L, ["b"] = 2L,
            ["a"] = new Dictionary<string, object?> { ["y"] = 1L, ["x"] = 0L },
        };

        Assert.Equal("{\"a\":{\"x\":0,\"y\":1},\"b\":2,\"c\":3,\"d\":4,\"e\":5,\"f\":6,\"g\":7,\"h\":8,\"i\":9}", Encoder.Marshal(v));
    }

    [Fact]
    public void Should_Throw_When_PreviewingInvalidType()
    {
        foreach (object? v in new object?[] { new[] { 0 }, new List<object?> { 1L, new[] { 0 } } })
        {
            InvalidOperationException err = Assert.Throws<InvalidOperationException>(() => Jq.Preview(v));

            Assert.StartsWith("invalid type: System.Int32[]", err.Message);
        }
    }
}
