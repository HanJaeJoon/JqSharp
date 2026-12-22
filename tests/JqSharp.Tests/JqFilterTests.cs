namespace JqSharp.Tests;

// JqFilter against the outputs of the gojq v0.12.21 command (jq 1.8.2 for -a, which gojq does not have).
public class JqFilterTests
{
    private const string Doc = "{\"b\":[1,{}],\"a\":\"x\"}";

    // Flags are the short options of the command, plus t for --tab.
    private static JqFilterOptions Options(string flags)
    {
        return new JqFilterOptions
        {
            RawOutput = flags.Contains("r"),
            JoinOutput = flags.Contains("j"),
            AsciiOutput = flags.Contains("a"),
            CompactOutput = flags.Contains("c"),
            Tab = flags.Contains("t"),
            Slurp = flags.Contains("s"),
            NullInput = flags.Contains("n"),
            RawInput = flags.Contains("R"),
        };
    }

    [Theory]
    [InlineData("", "{\n  \"a\": \"x\",\n  \"b\": [\n    1,\n    {}\n  ]\n}")]
    [InlineData("t", "{\n\t\"a\": \"x\",\n\t\"b\": [\n\t\t1,\n\t\t{}\n\t]\n}")]
    [InlineData("c", "{\"a\":\"x\",\"b\":[1,{}]}")]
    [InlineData("ct", "{\"a\":\"x\",\"b\":[1,{}]}")]
    [InlineData("r", "{\n  \"a\": \"x\",\n  \"b\": [\n    1,\n    {}\n  ]\n}")]
    public void Should_FormatOutput_When_OutputOptionsAreSet(string flags, string expected)
    {
        Assert.Equal(expected, JqFilter.Run(".", Doc, Options(flags)));
    }

    [Theory]
    [InlineData(0, "{\n\"a\": \"x\",\n\"b\": [\n1,\n{}\n]\n}")]
    [InlineData(3, "{\n   \"a\": \"x\",\n   \"b\": [\n      1,\n      {}\n   ]\n}")]
    [InlineData(9, "{\n         \"a\": \"x\",\n         \"b\": [\n                  1,\n                  {}\n         ]\n}")]
    public void Should_IndentWithSpaces_When_IndentIsSet(int indent, string expected)
    {
        Assert.Equal(expected, JqFilter.Run(".", Doc, new JqFilterOptions { Indent = indent }));
    }

    [Fact]
    public void Should_IgnoreIndent_When_TabOrCompactIsSet()
    {
        Assert.Equal("[\n\t1\n]", JqFilter.Run(".", "[1]", new JqFilterOptions { Indent = 3, Tab = true }));
        Assert.Equal("[1]", JqFilter.Run(".", "[1]", new JqFilterOptions { Indent = 0, CompactOutput = true }));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void Should_Throw_When_IndentIsOutOfRange(int indent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new JqFilterOptions { Indent = indent });
    }

    [Theory]
    [InlineData("c", "\"a\\n\"\n[1,\"x\"]\n\"\"\nnull")]
    [InlineData("rc", "a\n\n[1,\"x\"]\n\nnull")]
    [InlineData("jc", "a\n[1,\"x\"]null")]
    [InlineData("rjc", "a\n[1,\"x\"]null")]
    [InlineData("j", "a\n[\n  1,\n  \"x\"\n]null")]
    public void Should_WriteStrings_When_RawOrJoinIsSet(string flags, string expected)
    {
        Assert.Equal(expected, JqFilter.Run(".", "\"a\\n\" [1,\"x\"] \"\" null", Options(flags)));
    }

    [Theory]
    [InlineData("ac")]
    [InlineData("arc")]
    public void Should_EscapeNonAscii_When_AsciiIsSet(string flags)
    {
        const string input = "\"\\u007fa\\\"\\n\\u0001\u00e9\U0001f600\ud55c\ufffd\" {\"\u00e9\":\"\u20ac\"} \"ab\"";

        Assert.Equal(
            "\"\\u007fa\\\"\\n\\u0001\\u00e9\\ud83d\\ude00\\ud55c\\ufffd\"\n{\"\\u00e9\":\"\\u20ac\"}\n\"ab\"",
            JqFilter.Run(".", input, Options(flags)));
    }

    [Fact]
    public void Should_JoinEscapedStrings_When_AsciiAndJoinAreSet()
    {
        Assert.Equal("\"\\u00e9\"\"b\"[\n  \"\\u00e9\"\n]", JqFilter.Run(".", "\"\u00e9\" \"b\" [\"\u00e9\"]", Options("aj")));
        Assert.Equal("\u00e9b", JqFilter.Run(".", "\"\u00e9\" \"b\"", Options("j")));
    }

    [Theory]
    // JSON inputs
    [InlineData("", ".", "1\n2\n3", "1|2|3")]
    [InlineData("", ".", "1 {\"a\":1}{\"b\":2}[]\"x\"3", "1|{\"a\":1}|{\"b\":2}|[]|\"x\"|3")]
    [InlineData("", ".a", "{\n  \"a\": 1\n}\n{\n  \"a\": 2\n}\n", "1|2")]
    [InlineData("", ".", "", "")]
    [InlineData("", ".", " \r\n\t", "")]
    [InlineData("", ".", "1.10 100000000000000000000001", "1.10|100000000000000000000001")]
    [InlineData("", ".[]", "[1,2] [] [3]", "1|2|3")]
    // -s, -n
    [InlineData("s", ".", "1 2 3", "[1,2,3]")]
    [InlineData("s", ".", "", "[]")]
    [InlineData("n", ".", "1 2 3", "null")]
    [InlineData("n", "1", "", "1")]
    [InlineData("n", ".", "invalid", "null")]
    [InlineData("n", "[inputs]", "1 2 3", "[1,2,3]")]
    [InlineData("n", "[inputs]", "", "[]")]
    [InlineData("n", "input, [.,input]", "1 2 3", "1|[null,2]")]
    [InlineData("sn", "[inputs]", "1 2 3", "[[1,2,3]]")]
    [InlineData("sn", "[inputs]", "", "[[]]")]
    [InlineData("sn", ".", "1 2 3", "null")]
    // the main loop and input/0 share the inputs
    [InlineData("", "[.,input]", "1 2 3 4", "[1,2]|[3,4]")]
    [InlineData("", "[.,inputs]", "1 2 3", "[1,2,3]")]
    [InlineData("", "[., (input | input)]", "1 2 3 4 5 6", "[1,3]|[4,6]")]
    [InlineData("s", "[.,inputs]", "1 2 3", "[[1,2,3]]")]
    // -R
    [InlineData("R", ".", "a\nb\r\n\nc", "\"a\"|\"b\\r\"|\"\"|\"c\"")]
    [InlineData("R", ".", "a\nb\n", "\"a\"|\"b\"")]
    [InlineData("R", ".", "\n", "\"\"")]
    [InlineData("R", ".", "", "")]
    [InlineData("R", "[.,input]", "a\nb\nc\nd\n", "[\"a\",\"b\"]|[\"c\",\"d\"]")]
    [InlineData("Rs", ".", "a\nb\n", "\"a\\nb\\n\"")]
    [InlineData("Rs", ".", "", "\"\"")]
    [InlineData("Rn", "[inputs]", "a\nb\n", "[\"a\",\"b\"]")]
    [InlineData("Rsn", "[inputs]", "a\nb\n", "[\"a\\nb\\n\"]")]
    public void Should_ReadInputs_When_InputOptionsAreSet(string flags, string filter, string input, string expected)
    {
        JqFilter f = new(filter, Options(flags + "c"));

        Assert.Equal(expected, string.Join("|", f.Enumerate(input)));
        Assert.Equal(expected.Replace('|', '\n'), f.Run(input));
    }

    [Fact]
    public void Should_BindVariables_When_ArgsAreSet()
    {
        JqFilterOptions options = Options("c");
        options.Args["s"] = "1";
        options.JsonArgs["j"] = " {\"a\": 1.10} ";

        Assert.Equal(
            "[\"1\",{\"a\":1.10},{\"named\":{\"j\":{\"a\":1.10},\"s\":\"1\"},\"positional\":[]}]",
            JqFilter.Run("[$s, $j, $ARGS]", "0", options));
        Assert.Equal("{\"named\":{},\"positional\":[]}", JqFilter.Run("$ARGS", "0", Options("c")));
    }

    [Fact]
    public void Should_UseJsonArg_When_NameIsInBoth()
    {
        JqFilterOptions options = Options("c");
        options.Args["x"] = "s";
        options.JsonArgs["x"] = "2";

        Assert.Equal("[2,2]", JqFilter.Run("[$x, $ARGS.named.x]", "0", options));
    }

    [Theory]
    [InlineData("ARGS", "$ARGS", "{\"named\":{\"ARGS\":\"s\"},\"positional\":[]}")]
    [InlineData("ENV", "$ENV", "\"s\"")]
    public void Should_FollowGojq_When_ArgHasSpecialName(string name, string filter, string expected)
    {
        JqFilterOptions options = Options("c");
        options.Args[name] = "s";

        Assert.Equal(expected, JqFilter.Run(filter, "0", options));
    }

    [Theory]
    [InlineData("{ foo }", "invalid json: $foo: invalid character 'f' looking for beginning of object key string")]
    [InlineData("1 2", "invalid json: $foo: invalid character '2' after top-level value")]
    [InlineData("", "invalid json: $foo: unexpected EOF")]
    public void Should_NameArgument_When_JsonArgIsInvalid(string json, string message)
    {
        JqFilterOptions options = new() { JsonArgs = new Dictionary<string, string> { ["foo"] = json } };

        Assert.Equal(message, Assert.ThrowsAny<JqException>(() => new JqFilter(".", options)).Message);
    }

    [Fact]
    public void Should_Throw_When_ArgumentsAreInvalid()
    {
        JqFilter filter = new(".");

        Assert.Throws<ArgumentNullException>(() => new JqFilter(null!));
        Assert.Throws<ArgumentNullException>(() => filter.Run(null!));
        Assert.Throws<ArgumentNullException>(() => filter.Enumerate((string)null!));
        Assert.Throws<ArgumentNullException>(() => new JqFilterOptions { Args = null! });
        Assert.Throws<ArgumentNullException>(() => new JqFilterOptions { JsonArgs = null! });
        Assert.Throws<ArgumentException>(() => new JqFilter(".", new JqFilterOptions { Args = { ["x"] = null! } }));
        Assert.Throws<ArgumentException>(() => new JqFilter(".", new JqFilterOptions { JsonArgs = { ["x"] = null! } }));
        Assert.Equal("invalid variable name: $0x", Assert.ThrowsAny<JqException>(() => new JqFilter(".", new JqFilterOptions { Args = { ["0x"] = "" } })).Message);
        Assert.Throws<JqParseException>(() => new JqFilter(".["));
        Assert.Equal("function not defined: f/0", Assert.ThrowsAny<JqException>(() => new JqFilter("f")).Message);
    }

    [Fact]
    public void Should_GiveOutputsBeforeError_When_LaterInputIsInvalid()
    {
        List<string> outputs = new();
        JqException err = Assert.ThrowsAny<JqException>(() =>
        {
            foreach (string s in new JqFilter(".").Enumerate("1 2 x 3"))
            {
                outputs.Add(s);
            }
        });

        Assert.Equal(new[] { "1", "2" }, outputs);
        Assert.Equal("invalid JSON at offset 4: invalid character 'x' looking for beginning of value", err.Message);
        Assert.Equal(err.Message, Assert.ThrowsAny<JqException>(() => JqFilter.Run(".", "1 2 x 3", Options("s"))).Message);
        Assert.Equal("invalid JSON at offset 5: unexpected EOF", Assert.ThrowsAny<JqException>(() => JqFilter.Run(".", "1 [2,")).Message);
    }

    [Fact]
    public void Should_EndInputs_When_InputErrorIsCaught()
    {
        const string message = "\"invalid JSON at offset 4: invalid character 'x' looking for beginning of value\"";
        JqFilter filter = new("(1,2,3,4) as $_ | try input catch .", Options("n"));

        Assert.Equal(new[] { "1", "2", message, "\"break\"" }, filter.Enumerate("1 2 x 3"));
        Assert.Equal("error: invalid JSON at offset 4: invalid character 'x' looking for beginning of value",
            Assert.ThrowsAny<JqException>(() => JqFilter.Run("[inputs]", "1 2 x 3", Options("n"))).Message);
    }

    [Theory]
    [InlineData("1/.", "1 0 2", "cannot divide number (1) by: number (0)")]
    [InlineData("[.,input] | .[0]", "1 2 3", "break")]
    public void Should_StopAtFirstError_When_FilterFails(string src, string input, string message)
    {
        IEnumerator<string> outputs = new JqFilter(src).Enumerate(input).GetEnumerator();

        Assert.True(outputs.MoveNext());
        Assert.Equal("1", outputs.Current);
        Assert.Equal(message, Assert.ThrowsAny<JqException>(() => outputs.MoveNext()).Message);
        Assert.False(outputs.MoveNext());
    }

    [Fact]
    public void Should_ThrowJqHaltException_When_FilterHalts()
    {
        Assert.Null(Assert.Throws<JqHaltException>(() => JqFilter.Run("null | halt_error(1)", "1")).Value);
        JqHaltException err = Assert.Throws<JqHaltException>(() => JqFilter.Run("halt_error(3)", "\"x\""));
        Assert.Equal("x", err.Value);
        Assert.Equal(3, err.ExitCode);
    }

    [Fact]
    public void Should_StopRunawayFilter_When_TokenIsCanceled()
    {
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(100));

        Assert.ThrowsAny<OperationCanceledException>(() => JqFilter.Run("def f: 1 + f; f", "1", null, cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => new JqFilter(".").Run("", cts.Token));
    }

    [Fact]
    public void Should_StopBetweenInputs_When_TokenIsCanceled()
    {
        using CancellationTokenSource cts = new();
        IEnumerator<string> outputs = new JqFilter(".").Enumerate("1 2 x", cts.Token).GetEnumerator();

        Assert.True(outputs.MoveNext());
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => outputs.MoveNext());
    }

    [Fact]
    public void Should_KeepInputsApart_When_FilterRunsConcurrently()
    {
        JqFilter filter = new("[., inputs]", Options("c"));

        Parallel.For(0, 200, i =>
        {
            string values = string.Join(",", Enumerable.Range(i * 1000, 100));
            Assert.Equal("[" + values + "]", filter.Run(values.Replace(',', '\n')));
        });
    }

    [Fact]
    public void Should_KeepInputsApart_When_EnumerationsInterleave()
    {
        IEnumerable<string> results = new JqFilter("input", Options("")).Enumerate("1 2 3 4");
        using IEnumerator<string> x = results.GetEnumerator();
        using IEnumerator<string> y = results.GetEnumerator();

        Assert.True(x.MoveNext() && y.MoveNext());
        Assert.Equal(("2", "2"), (x.Current, y.Current));
        Assert.True(x.MoveNext() && y.MoveNext());
        Assert.Equal(("4", "4"), (x.Current, y.Current));
    }

    [Fact]
    public void Should_IgnoreLaterChanges_When_OptionsAreReused()
    {
        JqFilterOptions options = Options("c");
        options.Args["x"] = "old";
        JqFilter filter = new("[., $x]", options);
        options.Args["x"] = "new";
        options.CompactOutput = false;
        options.Slurp = true;
        options.NullInput = true;
        options.RawInput = true;

        Assert.Equal("[1,\"old\"]", filter.Run("1"));
    }

    [Fact]
    public void Should_ShowEnvironment_When_EnvironLoaderIsSet()
    {
        Assert.Equal("{}", JqFilter.Run("$ENV", "0"));
        Assert.Equal("\"1\"", JqFilter.Run("env.A", "0", new JqFilterOptions { EnvironLoader = static () => new[] { "A=1" } }));
    }

    [Fact]
    public void Should_LoadModules_When_ModuleLoaderIsSet()
    {
        const string filter = "import \"m\" as m; m::f";

        Assert.Equal("[1,2]", JqFilter.Run(filter, "1 2", new JqFilterOptions { ModuleLoader = new InputModule(), CompactOutput = true }));
        Assert.ThrowsAny<JqException>(() => new JqFilter(filter));
    }

    [Fact]
    public void Should_ThrowArgumentException_When_InputTypeIsUnsupported()
    {
        JqCode code = JqQuery.Parse(".").Compile();

        Assert.Throws<ArgumentException>(() => code.Run(new Uri("http://localhost")));
        Assert.Throws<ArgumentException>(() => code.Run(new List<object?> { new[] { 1 } }));
    }

    private sealed class InputModule : IJqModuleLoader
    {
        public IEnumerable<JqQuery> LoadInitModules() => Array.Empty<JqQuery>();

        public JqQuery LoadModule(string name, Dictionary<string, object?>? meta) => JqQuery.Parse("def f: [., inputs];");

        public object? LoadJson(string name, Dictionary<string, object?>? meta) => null;
    }

    [Fact]
    public void Should_EndWithoutError_When_FilterCallsHalt()
    {
        // gojq prints 1 and exits with 0, without reading the second input
        Assert.Equal("1", JqFilter.Run("1, halt, 2", "0 0", new JqFilterOptions { CompactOutput = true }));
        Assert.Equal("", JqFilter.Run("halt", "1"));
        Assert.Equal("1", JqFilter.Run("1, halt", "null", new JqFilterOptions { NullInput = true }));
    }

    [Fact]
    public void Should_ThrowJqJsonExceptionWithOffset_When_InputIsInvalid()
    {
        JqJsonException err = Assert.Throws<JqJsonException>(() => JqFilter.Run(".", "{\"a\":1}\n{\"a\":,}\n"));
        Assert.Equal(13, err.Offset);
        Assert.Equal(1, Assert.Throws<JqJsonException>(() => JqValue.FromJson("[}")).Offset);
    }

    [Theory]
    [InlineData("\ud55c", "'\ud55c'")]
    [InlineData("\ufeff1", "'\\ufeff'")]
    [InlineData("\u00a0", "'\\u00a0'")]
    [InlineData("\u00e9", "'\u00e9'")]
    [InlineData("\ud83d\ude00", "'\ud83d\ude00'")]
    [InlineData("\u0001", "'\\x01'")]
    public void Should_QuoteInvalidCharacterLikeGojq_When_ItIsNotAscii(string json, string quoted)
    {
        Assert.Equal("invalid JSON at offset 0: invalid character " + quoted + " looking for beginning of value",
            Assert.Throws<JqJsonException>(() => JqFilter.Run(".", json)).Message);
    }

    [Fact]
    public void Should_AcceptDictionaryInitializers_When_SettingArgs()
    {
        JqFilterOptions options = new() { Args = new() { ["a"] = "1" }, JsonArgs = { ["b"] = "2" }, CompactOutput = true };
        Assert.Equal("[\"1\",2]", JqFilter.Run("[$a, $b]", "null", options));
    }
}
