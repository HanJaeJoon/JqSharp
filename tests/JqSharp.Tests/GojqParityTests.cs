namespace JqSharp.Tests;

// Divergences from gojq found by differential testing; expected values come from the gojq v0.12.21 binary.
public class GojqParityTests
{
    private static string Run(string src)
    {
        return string.Join("\n", JqQuery.Parse(src).Run(null).Select(JqValue.ToJson));
    }

    [Theory]
    [InlineData("[(-1996, 13, 1991) / 137, (-497, 53) / 499, -0, 1e300] | map(sin)", "[-0.9080564353969662,0.09474817271298683,0.9227347684593301,-0.8392986915348545,0.10601283899749911,0,-0.8178819121159087]")]
    [InlineData("[(-1995, 9, 1983) / 137, (-494, 6) / 499, -0, 1e300] | map(cos)", "[-0.41220858826639395,0.9978429624990913,-0.33092686628362744,0.5487066144990356,0.9999277120046328,1,-0.5753861119575491]")]
    [InlineData("[(-1999, 101, 1994) / 137, (-499, 105) / 499, -0, 1e300] | map(tan)", "[2.048804335906304,0.9080161042028311,-2.253926607143811,-1.557407724654902,0.21358244427173212,0,1.4214488238747243]")]
    [InlineData("[(-498, 1, 498) / 499, -0, 1, 1.5] | map(asin)", "[-1.50747685561399,0.002004009357399928,1.50747685561399,0,1.5707963267948966,null]")]
    [InlineData("[(-498, 114, 498) / 499, -0, -1, 1.5] | map(acos)", "[3.0782731824088865,1.340303942596383,0.06331947118090664,1.5707963267948966,3.141592653589793,null]")]
    [InlineData("[(-1999, 33, 1998) / 137, (-487, 118) / 499, -0, -infinite] | map(atan)", "[-1.5023690588598875,0.23637302358985177,1.5023349178635668,-0.7732283788340351,0.23220736131575345,0,-1.5707963267948966]")]
    [InlineData("[[-20, -18], [-1, -2], [19, 17], [0, -1], [1, -infinite], [-1, -infinite], [infinite, -infinite], [-infinite, infinite]] | map(atan2(.[0] / 7; .[1] / 3))", "[-2.697173443688694,-2.9304993203670464,0.44670007919440124,3.141592653589793,3.141592653589793,-3.141592653589793,2.356194490192345,-0.7853981633974483]")]
    [InlineData("[(-244, 1, 244) / 499, -0, 0.5] | map(sinh)", "[-0.5086979638076411,0.002004009357397774,0.5086979638076411,0,0.5210953054937474]")]
    [InlineData("[(-306, 99, 306) / 499, -0, 0.6] | map(tanh)", "[-0.5463942938190716,0.19583408357335494,0.5463942938190716,0,0.5370495669980353]")]
    [InlineData("[(16, 741, 1995) / 137, (20, 283) / 499, -0] | map(log)", "[-2.1473922035883435,1.688019699467962,2.678418403495839,-3.2168738221975275,-0.5671591981082811,-1.7976931348623157e+308]")]
    [InlineData("[(16, 736, 1918) / 137, (51, 284) / 499, 1000] | map(log10)", "[-0.9326005845004819,0.730157247181092,1.1461280356782382,-0.9905303695254534,-0.2447822055763522,3]")]
    [InlineData("[(138, 139, 140, 179) / 137, (328, 411) / 499, 0.5, 1024] | map(log2)", "[0.010492373817642564,0.020908989762980612,0.0312509339844399,0.38578369430372983,-0.6053440007191768,-0.2799014216555776,-1,10]")]
    public void Should_MatchGoMath_When_MathFunctionIsApplied(string src, string expected)
    {
        Assert.Equal(expected, Run(src));
    }

    [Fact]
    public void Should_KeepNanSignBitClear_When_NanIsProduced()
    {
        Assert.Equal("[1,-1,1,-1,1]", Run("[copysign(1; nan), copysign(1; -nan), copysign(1; -1 | log), copysign(1; nan | -.), copysign(1; [nan] | .[0])]"));
    }

    [Theory]
    [InlineData("\"8J+Y\" | @base64d | explode", "[65533,65533,65533]")]
    [InlineData("[\"wA==\", \"7aCA\", \"9JCAgA==\", \"4oKs\", \"8J+YgA==\"] | map(@base64d | explode)", "[[65533],[65533,65533,65533],[65533,65533,65533,65533],[8364],[128512]]")]
    [InlineData("\"%E2%82x\" | @urid | explode", "[65533,65533,120]")]
    [InlineData("\"%C0%AFa%ED%A0%80b%F4%90%80%80c%F0%9F\" | @urid | explode", "[65533,65533,97,65533,65533,65533,98,65533,65533,65533,65533,99,65533,65533]")]
    public void Should_ReplaceEachInvalidByte_When_DecodedBytesAreNotUtf8(string src, string expected)
    {
        Assert.Equal(expected, Run(src));
    }

    [Theory]
    [InlineData("\"😀😀\" | test(\"^😀+$\"), (\"x\" | test(\"x😀?$\"))", "true\ntrue")]
    [InlineData("\"😀😀x\" | sub(\"😀{2}\"; \"-\")", "\"-x\"")]
    [InlineData("\"😀😀\" | [match(\"😀*\"; \"g\") | [.offset, .length]]", "[[0,2],[2,0]]")]
    [InlineData("\"😀x😀\" | [match(\"(?<e>😀)x(😀)\") | .captures[] | [.name, .offset, .string]]", "[[\"e\",0,\"😀\"],[null,2,\"😀\"]]")]
    public void Should_QuantifyWholeCodePoint_When_AstralLiteralIsQuantified(string src, string expected)
    {
        Assert.Equal(expected, Run(src));
    }

    [Theory]
    [InlineData("\"😀\" | [match(\"[😀]\"; \"g\") | .string]", "[\"😀\"]")]
    [InlineData("\"😀😁😃\" | [match(\"[😀-😂]\"; \"g\") | .string]", "[\"😀\",\"😁\"]")]
    [InlineData("\"a😀b😃c\" | [match(\"[a-c😀]+\"; \"g\") | .string]", "[\"a😀b\",\"c\"]")]
    [InlineData("\"z😀𝟘^\" | [match(\"[😀^a-𝟘]\"; \"g\") | .string]", "[\"z\",\"😀\",\"𝟘\",\"^\"]")]
    [InlineData("\"x😀y\" | [match(\"(x)[😀](y)\") | .captures[] | .string]", "[\"x\",\"y\"]")]
    public void Should_MatchAstralCodePoint_When_PositiveClassContainsIt(string src, string expected)
    {
        Assert.Equal(expected, Run(src));
    }

    // Dogfooding round 2: 0.1.0 gave gojq's output here and the native splits of 0.1.1 did not.
    [Theory]
    [InlineData("\"hi \ud83d\ude00 there \ud842\udfb7!\" | gsub(\"[^a-z ]\"; \"\")", "\"hi  there \"")]
    [InlineData("\"caf\u00e9 \ud83d\ude00 ok\" | gsub(\"[^\\\\x00-\\\\x7f]\"; \"\")", "\"caf  ok\"")]
    [InlineData("\"\ud83d\ude00a\" | split(\"\\\\W\"; \"g\")", "[\"\",\"a\"]")]
    [InlineData("\"a\ud83d\ude00b\" | [splits(\"\\\\W\")]", "[\"a\",\"b\"]")]
    [InlineData("\"a\ud83d\ude00b\" | sub(\"[^ab]\"; \"-\")", "\"a-b\"")]
    public void Should_RemoveWholeCodePoint_When_NegatedClassSplitsString(string src, string expected)
    {
        Assert.Equal(expected, Run(src));
    }

    [Theory]
    [InlineData("\"a \ud83d\ude00\ud83d\ude01\ud840\udc00\" | gsub(\"[ -\ud83d\ude00]\"; \"\")", "\"\ud83d\ude01\ud840\udc00\"")]
    [InlineData("\"\ud83d\ude01\" | [match(\"[a-\ud83d\ude00]\"; \"g\") | .string]", "[]")]
    [InlineData("\"z\ud83d\ude00\" | [match(\"[a-\ud83d\ude00]\"; \"g\") | .string]", "[\"z\",\"\ud83d\ude00\"]")]
    public void Should_NotMatchAboveRange_When_ClassRangeStartsInBmp(string src, string expected)
    {
        Assert.Equal(expected, Run(src));
    }

    [Theory]
    [InlineData("\"5\" | test(\"[\ud83d\ude00-\\\\d]\")")]
    [InlineData("\"5\" | test(\"[\ud83d\ude00-\\\\w]\")")]
    public void Should_RejectPattern_When_AstralRangeEndsWithClassEscape(string src)
    {
        Assert.ThrowsAny<JqException>(() => Run(src));
    }

    [Fact]
    public void Should_QuoteOriginalPattern_When_TranslatedPatternIsInvalid()
    {
        JqException err = Assert.ThrowsAny<JqException>(() => Run("\"x\" | test(\"[\ud83d\ude00\ud83d\ude01]\\\\k<a>\")"));

        Assert.DoesNotContain("(?:", err.Message);
        Assert.Equal(-1, err.Message.IndexOf('\ufffd'));
    }
}
