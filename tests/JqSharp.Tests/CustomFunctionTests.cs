using System.Numerics;

namespace JqSharp.Tests;

// AddFunction and AddIterFunction (gojq's WithFunction and WithIterFunction, option_test.go).
public class CustomFunctionTests
{
    private static string Run(string src, string json, Action<JqFilterOptions> configure)
    {
        JqFilterOptions options = new() { CompactOutput = true };
        configure(options);
        return JqFilter.Run(src, json, options);
    }

    private static object? Double(object? v, IReadOnlyList<object?> args)
    {
        return v is long n ? n * 2 : throw new JqException("f cannot be applied to: " + JqValue.ToJson(v));
    }

    [Fact]
    public void Should_CallFunction_When_QueryUsesIt()
    {
        Assert.Equal("[0,2,4]", Run("[.[] | f]", "[0,1,2]", o => o.AddFunction("f", 0, 0, Double)));
    }

    [Fact]
    public void Should_PassArguments_When_FunctionHasArities()
    {
        void Configure(JqFilterOptions o) => o.AddFunction("f", 0, 2, (v, args) => new List<object?> { v, args.Count, args.ToList() });

        Assert.Equal("[1,0,[]]", Run("f", "1", Configure));
        Assert.Equal("[1,1,[2]]", Run("f(2)", "1", Configure));
        Assert.Equal("[1,2,[2,\"x\"]]", Run("f(2; \"x\")", "1", Configure));
        // once for each combination of the argument outputs, in the order of a builtin like range(0, 1; 3, 4)
        Assert.Equal("[[1,3],[2,3],[1,4],[2,4]]", Run("[f(1, 2; 3, 4)]", "0", o =>
            o.AddFunction("f", 2, 2, (v, args) => new List<object?> { args[0], args[1] })));
        JqException err = Assert.ThrowsAny<JqException>(() => Run("f(1; 2; 3)", "1", Configure));
        Assert.Equal("function not defined: f/3", err.Message);
    }

    [Fact]
    public void Should_KeepBothArities_When_NameIsAddedTwice()
    {
        void Configure(JqFilterOptions o)
        {
            o.AddFunction("f", 0, 1, (v, args) => "first/" + args.Count);
            o.AddFunction("f", 1, 2, (v, args) => "second/" + args.Count);
        }

        Assert.Equal("[\"first/0\",\"second/1\",\"second/2\"]", Run("[f, f(1), f(1; 2)]", "null", Configure));
    }

    [Fact]
    public void Should_ConvertReturnValue_When_FunctionReturnsOtherNumberTypes()
    {
        Assert.Equal("[3,1.5,18446744073709551615,[4]]", Run("[f(0), f(1), f(2), f(3)]", "null", o => o.AddFunction("f", 1, 1, (v, args) => args[0] switch
        {
            0L => 3,
            1L => 1.5f,
            2L => ulong.MaxValue,
            _ => new List<object?> { (byte)4 },
        })));
    }

    [Fact]
    public void Should_PassJqValues_When_FunctionIsCalled()
    {
        List<object?> seen = new();
        Run(".[0] as $n | .[0] | f(1; 1.5; 100000000000000000000; \"s\"; [1]; {a: 1}; null; true; $n; [$n])", "[1.10]", o => o.AddFunction("f", 10, 10, (v, args) =>
        {
            seen.Add(v);
            seen.AddRange(args);
            return null;
        }));

        // a number from the input text is a JsonNumber only inside a container
        Assert.Equal(1.1, seen[0]);
        Assert.Equal(new[] { typeof(long), typeof(double), typeof(BigInteger), typeof(string), typeof(List<object?>), typeof(Dictionary<string, object?>) },
            seen.Skip(1).Take(6).Select(x => x!.GetType()));
        Assert.Null(seen[7]);
        Assert.Equal(true, seen[8]);
        Assert.Equal(1.1, seen[9]);
        Assert.Equal(new JsonNumber("1.10"), Assert.Single((List<object?>)seen[10]!));
    }

    [Fact]
    public void Should_RaiseCatchableError_When_FunctionThrowsJqException()
    {
        Assert.Equal("\"f cannot be applied to: \\\"x\\\"\"", Run("try f catch .", "\"x\"", o => o.AddFunction("f", 0, 0, Double)));
        Assert.Equal("{\"code\":7}", Run("try f catch .", "null", o =>
            o.AddFunction("f", 0, 0, (v, args) => throw new JqValueException(new Dictionary<string, object?> { ["code"] = 7 }))));
        Assert.Equal("[2]", Run("[.[] | (. + 0)? | f?]", "[\"x\",1,\"y\"]", o => o.AddFunction("f", 0, 0, Double)));

        JqException err = Assert.ThrowsAny<JqException>(() => Run("f", "\"x\"", o => o.AddFunction("f", 0, 0, Double)));
        Assert.Equal("f cannot be applied to: \"x\"", err.Message);
        JqValueException valueErr = Assert.Throws<JqValueException>(() => Run("f", "null", o =>
            o.AddFunction("f", 0, 0, (v, args) => throw new JqValueException(3))));
        Assert.Equal(3L, valueErr.Value);
        Assert.Equal("error: 3", valueErr.Message);
    }

    [Fact]
    public void Should_EndRun_When_FunctionThrowsOtherException()
    {
        Assert.Throws<InvalidOperationException>(() => Run("try f catch 0", "null", o =>
            o.AddFunction("f", 0, 0, (v, args) => throw new InvalidOperationException("bug"))));
        Assert.Throws<ArgumentException>(() => Run("try f catch 0", "null", o => o.AddFunction("f", 0, 0, (v, args) => new object())));
    }

    [Fact]
    public void Should_PreferBuiltinsAndDefinitions_When_NamesCollide()
    {
        void Configure(JqFilterOptions o)
        {
            o.AddFunction("length", 0, 1, (v, args) => "custom/" + args.Count);
            o.AddFunction("f", 0, 0, (v, args) => "custom");
            o.AddFunction("input", 1, 1, (v, args) => "custom");
            o.AddFunction("getpath", 2, 2, (v, args) => "custom");
        }

        Assert.Equal("[1,\"custom/1\"]", Run("[length, length(0)]", "[0]", Configure));
        Assert.Equal("[\"custom\",\"defined\"]", Run("[f, (def f: \"defined\"; f)]", "null", Configure));
        Assert.Equal("[\"custom\",2]", Run("[input(0), input]", "1 2", Configure));
        Assert.Equal("\"custom\"", Run("try path(getpath(0; 1)) catch \"custom\"", "null", Configure));
        // as in gojq, builtins lists the custom functions too, also with an arity a builtin shadows (length/0)
        Assert.Equal("[\"f/0\",\"getpath/1\",\"getpath/2\",\"input/0\",\"input/1\",\"length/0\",\"length/0\",\"length/1\"]",
            Run("[builtins[] | select(test(\"^(f|getpath|input|length)/\"))] | sort", "null", Configure));
    }

    [Fact]
    public void Should_OutputEachValue_When_IterFunctionIsCalled()
    {
        static IEnumerable<object?> Range(object? v, IReadOnlyList<object?> args)
        {
            for (long i = 0; i < (long)args[0]!; i++)
            {
                yield return i;
            }
        }

        void Configure(JqFilterOptions o) => o.AddIterFunction("f", 1, 1, Range);

        Assert.Equal("[0,1,2]", Run("[f(3)]", "null", Configure));
        Assert.Equal("[]", Run("[f(0)]", "null", Configure));
        Assert.Equal("[0,0,1]", Run("[f(1, 2)]", "null", Configure));
        Assert.Equal("[0,1]", Run("[limit(2; f(1000000000000))]", "null", Configure));
        Assert.Equal("3", Run("reduce f(3) as $x (0; . + $x)", "null", Configure));
        Assert.Equal("[]", Run("[g]", "null", o => o.AddIterFunction("g", 0, 0, (v, args) => null!)));
    }

    [Fact]
    public void Should_RaiseCatchableError_When_IterFunctionThrows()
    {
        static IEnumerable<object?> Fail(object? v, IReadOnlyList<object?> args)
        {
            yield return 1;
            throw new JqException("no more");
        }

        Assert.Equal("[1,\"no more\"]", Run("[try f catch .]", "null", o => o.AddIterFunction("f", 0, 0, Fail)));
        Assert.Equal("[1]", Run("[f?]", "null", o => o.AddIterFunction("f", 0, 0, Fail)));
        Assert.Equal("\"early\"", Run("try f catch .", "null", o => o.AddIterFunction("f", 0, 0, (v, args) => throw new JqException("early"))));
    }

    // gojq option_test.go: TestWithIterFunctionPathIndexing, PathInputValue, PathEmpty, InvalidPathError, PathError
    [Fact]
    public void Should_TrackPaths_When_FunctionsAreUsedInPathExpressions()
    {
        Assert.Equal("[1,1,1]", Run(".[f] = 1", "[0,0,0]", o => o.AddIterFunction("f", 0, 0, (v, args) => new object?[] { 0, 1, 2 })));
        Assert.Equal("{\"x\":1}", Run("{x: 0} | (f | .x) = 1", "null", o => o.AddIterFunction("f", 0, 0, (v, args) => new[] { v, v, v })));
        Assert.Equal("{\"x\":0}", Run("{x: 0} | (f | .x) = 1", "null", o => o.AddIterFunction("f", 0, 0, (v, args) => Array.Empty<object?>())));
        JqException err = Assert.ThrowsAny<JqException>(() => Run("{x: 0} | (f | .x) = 1", "null", o =>
            o.AddIterFunction("f", 0, 0, (v, args) => new object?[] { new Dictionary<string, object?> { ["x"] = 1 } })));
        Assert.Equal("invalid path against: object ({\"x\":1})", err.Message);
        err = Assert.ThrowsAny<JqException>(() => Run("{x: 0} | (f | .x) = 1", "null", o =>
            o.AddIterFunction("f", 0, 0, (v, args) => throw new JqException("error"))));
        Assert.Equal("error", err.Message);

        // a function that returns its input keeps the value, so the path and the number literal survive
        Assert.Equal("[[],[\"a\"]]", Run("[path(f), path(.a | f)]", "{\"a\":1.10}", o => o.AddFunction("f", 0, 0, (v, args) => v)));
        Assert.Equal("[1.10,1.1]", Run("[f, g]", "1.10", o =>
        {
            o.AddFunction("f", 0, 0, (v, args) => v);
            o.AddFunction("g", 0, 0, (v, args) => (double)v! * 1);
        }));
    }

    // gojq option_test.go: TestWithFunctionWithModuleLoader, TestWithFunctionCompileArgsError
    [Fact]
    public void Should_ResolveFunction_When_ModuleCallsIt()
    {
        JqFilterOptions options = new() { CompactOutput = true, ModuleLoader = new ModuleWithG() };
        options.AddFunction("f", 0, 1, (v, args) => (long)v! * 2);

        Assert.Equal("[0,24,48]", JqFilter.Run("include \"module1\"; [.[] | g]", "[0,1,2]", options));
        JqException err = Assert.ThrowsAny<JqException>(() => new JqFilter("f(g)", options));
        Assert.Equal("function not defined: g/0", err.Message);
    }

    private sealed class ModuleWithG : IJqModuleLoader
    {
        public IEnumerable<JqQuery> LoadInitModules() => Array.Empty<JqQuery>();

        public JqQuery LoadModule(string name, Dictionary<string, object?>? meta) => JqQuery.Parse("def g: def h: f * 3; h * 4;");

        public object? LoadJson(string name, Dictionary<string, object?>? meta) => null;
    }

    [Fact]
    public void Should_PrintWhatReadmeSays_When_ExamplesRun()
    {
        Dictionary<string, string> countries = new() { ["KR"] = "Korea", ["JP"] = "Japan" };
        JqFilterOptions options = new() { RawOutput = true };
        options.AddFunction("country", 0, 0, (input, args) =>
            input is string code && countries.TryGetValue(code, out string? name)
                ? name
                : throw new JqException("unknown country: " + JqValue.ToJson(input)));
        options.AddFunction("round", 1, 1, (input, args) =>
            input is long or double && args[0] is long or double
                ? Math.Round(Convert.ToDouble(input), (int)Math.Max(0, Math.Min(15, Convert.ToDouble(args[0]))))
                : throw new JqException("round cannot be applied to " + JqValue.ToJson(input)));
        options.AddIterFunction("words", 0, 0, (input, args) => ((string)input!).Split(' '));

        Assert.Equal("kim: Korea", JqFilter.Run(".users[] | \"\\(.name): \\(.country | country)\"", "{\"users\":[{\"name\":\"kim\",\"country\":\"KR\"}]}", options));
        Assert.Equal("3.1", JqFilter.Run(".price | round(1)", "{\"price\": 3.14159}", options));
        Assert.Equal("3.1", JqFilter.Run(".price | round(1.0, (1 | floor))", "{\"price\": 3.14159}", options).Split('\n').Distinct().Single());
        Assert.Equal("3.14159", JqFilter.Run(".price | round(1e300)", "{\"price\": 3.14159}", options));
        Assert.Equal("3", JqFilter.Run(".price | round(-1)", "{\"price\": 3.14159}", options));
        Assert.Equal("round cannot be applied to 100000000000000000000", JqFilter.Run("try round(1) catch .", "100000000000000000000", options));
        Assert.Equal("round cannot be applied to \"abc\"", JqFilter.Run("try round(1) catch .", "\"abc\"", options));
        Assert.Equal("unknown country: \"??\"", JqFilter.Run("try (.x | country) catch .", "{\"x\": \"??\"}", options));
        Assert.Equal("ERROR", JqFilter.Run("first(words | select(startswith(\"E\")))", "\"INFO ERROR EXIT\"", options));
    }

    [Fact]
    public void Should_CallCustomDebug_When_CommandFunctionsAreAdded()
    {
        List<string> log = new();
        JqFilterOptions options = new() { CompactOutput = true };
        options.AddFunction("debug", 0, 0, (v, args) =>
        {
            log.Add("DEBUG:" + JqValue.ToJson(v));
            return v;
        });
        options.AddFunction("stderr", 0, 0, (v, args) =>
        {
            log.Add("STDERR:" + JqValue.ToJson(v));
            return v;
        });
        options.AddFunction("input_filename", 0, 0, (v, args) => "data.json");

        Assert.Equal("[1,1,1,\"data.json\"]", JqFilter.Run("[debug, debug(\"msg \\(.)\"), stderr, input_filename]", "1", options));
        Assert.Equal(new[] { "DEBUG:1", "DEBUG:\"msg 1\"", "STDERR:1" }, log);
        JqException err = Assert.ThrowsAny<JqException>(() => JqFilter.Run("debug(1)", "1"));
        Assert.Equal("function not defined: debug/1", err.Message);
    }

    [Fact]
    public void Should_Throw_When_FunctionDefinitionIsInvalid()
    {
        JqCompilerOptions options = new();

        Assert.Throws<ArgumentNullException>(() => options.AddFunction(null!, 0, 0, Double));
        Assert.Throws<ArgumentNullException>(() => options.AddFunction("f", 0, 0, null!));
        Assert.Throws<ArgumentNullException>(() => options.AddIterFunction("f", 0, 0, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => options.AddFunction("f", -1, 0, Double));
        Assert.Throws<ArgumentOutOfRangeException>(() => options.AddFunction("f", 2, 1, Double));
        Assert.Throws<ArgumentOutOfRangeException>(() => options.AddFunction("f", 0, 31, Double));
        options.AddFunction("f", 30, 30, Double);
        Assert.Throws<ArgumentException>(() => options.AddIterFunction("f", 0, 0, (v, args) => new object?[] { 1 }));
    }

    [Fact]
    public void Should_UseFunctionsOfCompileTime_When_OptionsChangeLater()
    {
        JqCompilerOptions options = new();
        options.AddFunction("f", 0, 0, (v, args) => "old");
        JqCode code = JqQuery.Parse("f").Compile(options);
        JqFilterOptions filterOptions = new();
        filterOptions.AddFunction("f", 0, 0, (v, args) => "old");
        JqFilter filter = new("f", filterOptions);

        options.AddFunction("f", 0, 0, (v, args) => "new");
        filterOptions.AddFunction("f", 0, 0, (v, args) => "new");

        Assert.Equal(new object?[] { "old" }, code.Run(null));
        Assert.Equal("\"old\"", filter.Run("null"));
        Assert.Equal(new object?[] { "new" }, JqQuery.Parse("f").Compile(options).Run(null));
    }

    [Fact]
    public void Should_RunInParallel_When_FunctionIsShared()
    {
        JqFilterOptions options = new() { CompactOutput = true };
        options.AddFunction("f", 1, 1, (v, args) => (long)v! + (long)args[0]!);
        options.AddIterFunction("g", 0, 0, (v, args) => Enumerable.Range(0, 3).Cast<object?>());
        JqFilter filter = new("(. + 0) as $i | [g | f($i)]", options);

        Parallel.For(0, 2000, i => Assert.Equal("[" + i + "," + (i + 1) + "," + (i + 2) + "]", filter.Run(i.ToString())));
    }
}
