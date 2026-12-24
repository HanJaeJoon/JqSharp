namespace JqSharp.Tests;

// .[] keeps one cursor for each iteration and advances it when the interpreter backtracks; these cases resume,
// nest and abandon iterations. The expected outputs were checked against jq 1.8.2, except where gojq differs from
// it: sorted object keys, exact integers beyond 2^53 and the error messages.
public class IterationTests
{
    [Theory]
    [InlineData("[.[] as $x | .[] as $y | [$x, $y]]", "[1,2]", "[[1,1],[1,2],[2,1],[2,2]]")]
    [InlineData("[.[] | (., .)]", "[1,2]", "[1,1,2,2]")]
    [InlineData("[.[][]]", "[[1,2],[],[3]]", "[1,2,3]")]
    [InlineData("[limit(3; .[] | .[]?)]", "[[1,2],3,[4,5],[6]]", "[1,2,4]")]
    [InlineData("first(.[] | select(. > 1))", "[1,2,3]", "2")]
    [InlineData("[label $out | .[] | if . == 2 then break $out else . end]", "[1,2,3]", "[1]")]
    [InlineData("[foreach .[] as $x (0; . + $x; [$x, .])]", "[1,2,3]", "[[1,1],[2,3],[3,6]]")]
    [InlineData("reduce .[] as [$a, $b] (0; . + $a * $b)", "[[1,2],[3,4]]", "14")]
    [InlineData(".[] |= . + 1", "[1,2,3]", "[2,3,4]")]
    [InlineData(".[] |= empty", "[1,2,3]", "[]")]
    [InlineData("[.[]]", "{\"b\":2,\"a\":1,\"c\":[3]}", "[1,2,[3]]")]
    [InlineData("[path(.[])]", "{\"b\":2,\"a\":1}", "[[\"a\"],[\"b\"]]")]
    [InlineData("[path(.[][]?)]", "[[1,2],3,{\"a\":4}]", "[[0,0],[0,1],[2,\"a\"]]")]
    [InlineData("[paths]", "{\"a\":[1,{\"b\":2}]}", "[[\"a\"],[\"a\",0],[\"a\",1],[\"a\",1,\"b\"]]")]
    [InlineData("[..]", "[[1],{\"a\":2}]", "[[[1],{\"a\":2}],[1],1,{\"a\":2},2]")]
    [InlineData("[.[] | .[]?] | length", "[1,[2,3],\"x\",null,{\"a\":4}]", "3")]
    [InlineData("[.[] as $x | (.[] | select(. > $x)) as $y | [$x, $y]] | length", "[1,2,3,4]", "6")]
    [InlineData("[range(0; 10; 3)], [range(5; 0; -2)], [range(1; 0)], [range(0; 1; 0.5)]", "null", "[0,3,6,9]\n[5,3,1]\n[]\n[0,0.5]")]
    [InlineData("[range(9223372036854775806; 9223372036854775809)]", "null", "[9223372036854775806,9223372036854775807,9223372036854775808]")]
    [InlineData("[limit(3; range(0; 10; 0))]", "null", "[]")]
    [InlineData("[range(9223372036854775800; 9223372036854775807; 5)]", "null", "[9223372036854775800,9223372036854775805]")]
    [InlineData("[range(-9223372036854775800; -9223372036854775807; -5)]", "null", "[-9223372036854775800,-9223372036854775805]")]
    [InlineData("[.[]?, .a?, (.. | numbers)]", "5", "[5]")]
    [InlineData("[.[] | try .a catch .]", "[1,{\"a\":2}]", "[\"expected an object but got: number (1)\",2]")]
    public void Should_IterateLikeJq_When_IterationsNestAndStop(string src, string input, string expected)
    {
        Assert.Equal(expected, JqFilter.Run(src, input, new JqFilterOptions { CompactOutput = true }));
    }
}
